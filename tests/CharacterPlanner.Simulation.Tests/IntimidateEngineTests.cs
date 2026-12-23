using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0059 stage 3b: Intimidate's count (<see cref="SimBonusArmorStacks"/>). In driven fights under enemy fire the key gains 1 every
/// 0.3 s from the fight's start while the player has bonus armor, up to the cap, and goes to 0 at a tick without it, or while the player is
/// down. Other fights keep the user's setting.
/// </summary>
public sealed class IntimidateEngineTests : FightTests
{
    private const string IntimidateKey = "intimidate_stacks";

    // The rows the plan names: each talent its own cap, one key.
    private static readonly SimBonusArmorStacks[] IntimidateRows =
    [
        new() { Talent = "gear_talent_intimidate", Key = IntimidateKey, Every = 0.3, Max = 9 },
        new() { Talent = "gear_talent_perfect_intimidate", Key = IntimidateKey, Every = 0.3, Max = 10 },
    ];

    [Fact]
    public void ABonusArmorCountBuildsWhileThereIsBonusArmorAndGoesWithout()
    {
        // Bonus armor up to 2 s, and again from 3 s.
        var state = new BonusArmorStacksState([IntimidateRows[0]], at => at < 2 || at >= 3);
        Assert.Equal(0.3, state.Due, 9);
        // Ticks at 0.3 to 1.8 s: 6.
        state.Advance(1.9, downed: false);
        Assert.Equal(6, state.Count(0));
        // The tick at 2.1 s finds none: all go. From 3 s it builds again, from the first tick then.
        state.Advance(2.2, downed: false);
        Assert.Equal(0, state.Count(0));
        state.Advance(3.05, downed: false);
        Assert.Equal(1, state.Count(0));
        state.Advance(30, downed: false);
        Assert.Equal(9, state.Count(0));
        // A tick while down takes them all, with bonus armor still there.
        state.Advance(30.35, downed: true);
        Assert.Equal(0, state.Count(0));
        Assert.Equal("0", state.Context(ImmutableDictionary<string, string>.Empty)[IntimidateKey]);
    }

    [Fact]
    public void RowsSharingTheKeyWriteTheHigherCount()
    {
        var state = new BonusArmorStacksState([.. IntimidateRows], _ => true);
        state.Advance(10, downed: false);
        Assert.Equal("10", state.Context(ImmutableDictionary<string, string>.Empty)[IntimidateKey]);
        // The measure gives the row with more stack-seconds.
        var (key, seconds, stacked) = Assert.Single(state.Measure(10));
        Assert.Equal((IntimidateKey, 9.7), (key, Math.Round(seconds, 9)));
        Assert.Equal(Enumerable.Range(1, 9).Sum() * 0.3 + 10 * (10 - 3), stacked, 9);
    }

    // The committed pack with the rows, and with the test talent's bonus armor (a share of max armor) when asked.
    private static CompiledPackExpressions IntimidatePack(bool rows = true, double bonusArmor = 0)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Talents = [.. pack.Talents.Select(talent => talent.ID != "gear_talent_intimidate" || bonusArmor == 0 ? talent : talent with
            {
                Modifiers = [.. talent.Modifiers, new() { Stat = "bonus_armor_percent", Op = ModifierOps.Flat, Value = new(bonusArmor.ToString(System.Globalization.CultureInfo.InvariantCulture)) }]
            })],
            Simulation = pack.Simulation with { BonusArmorStacks = rows ? [.. IntimidateRows] : [] }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult IntimidateFight(CompiledPackExpressions pack, string setting = "0", string hitRate = "0", bool incoming = true,
        bool driven = true, double duration = 30, ImmutableDictionary<string, SkillUseCondition>? use = null)
    {
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_acr")
            .WithEquipment("chest", "chest_n_5_11_tactical_chest").WithTalentSelection("chest", "talent", "gear_talent_intimidate");
        if (use is not null) { build = build.WithActiveSkillSelection("skill_slot_1", "skill_assault_turret"); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.Add("enemy_target", "11").Add("enemy_difficulty", "1").Add("enemy_hit_rate", hitRate).Add("intimidate_active", "true").Add(IntimidateKey, setting), new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = driven,
                IncludeIncoming = incoming,
                IncludeSkills = use is not null,
                SkillUse = use ?? ImmutableDictionary<string, SkillUseCondition>.Empty,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void InAFightTheCountFollowsBonusArmor()
    {
        // Bonus armor the whole fight (no enemy hits): 1 at 0.3 s to 9 at 2.7 s, then 9.
        var held = IntimidateFight(IntimidatePack(bonusArmor: 0.5));
        Assert.Equal(29.7, held.TimedTriggerUptime[IntimidateKey].Seconds, 6);
        Assert.Equal((Enumerable.Range(1, 8).Sum() * 0.3 + 9 * (30 - 2.7)) / 30, held.TimedTriggerUptime[IntimidateKey].MeanStacks!.Value, 6);
        Assert.Contains(held.Limitations, note => note == "Intimidate's intimidate_stacks follows bonus armor: from 0, it gains 1 every 0.3 s from the fight's start while the player has bonus armor, up to 9, and goes to 0 at a tick without it or while the player is down");
        Assert.Contains("Set from the player's bonus armor, not chosen: Intimidate Stacks.", held.Coverage.InputBasis, StringComparison.Ordinal);
        // The damage reads it: between the settings 0 and 9 with the rows gone.
        var none = IntimidateFight(IntimidatePack(rows: false, bonusArmor: 0.5));
        var full = IntimidateFight(IntimidatePack(rows: false, bonusArmor: 0.5), setting: "9");
        Assert.InRange(held.WeaponDps.Mean, none.WeaponDps.Mean + 1, full.WeaponDps.Mean - 1);
        // Without bonus armor it holds 0, whatever the setting.
        var bare = IntimidateFight(IntimidatePack(), setting: "9");
        Assert.Equal(0, bare.TimedTriggerUptime[IntimidateKey].Seconds);
        Assert.Equal(bare.WeaponDps.Mean, IntimidateFight(IntimidatePack(rows: false), setting: "0").WeaponDps.Mean);
    }

    [Fact]
    public void EnemyHitsThatTakeTheBonusArmorTakeTheCount()
    {
        // Under fire the bonus armor goes, and with it the count, at the first tick after.
        var hit = IntimidateFight(IntimidatePack(bonusArmor: 1), hitRate: "20", duration: 60);
        var uptime = hit.TimedTriggerUptime[IntimidateKey];
        // It goes at a tick, the first after an enemy hit that took the last of the bonus armor, before armor breaks; it doesn't come back.
        var off = Math.Round(uptime.Seconds + 0.3, 6);
        Assert.InRange(off, 3, 59);
        Assert.Equal(off, Math.Round(Math.Round(off / 0.3) * 0.3, 6));
        Assert.Contains(hit.FirstFightEvents, e => e.Kind == DummyEventKind.EnemyHit && e.Time > off - 0.3 - 1e-9 && e.Time <= off + 1e-9);
        Assert.True(hit.FirstFightEvents.First(e => e.Kind == DummyEventKind.ArmorBreak).Time > off - 0.3);
        // So 1 to 8 for a tick each, then 9 until it goes.
        Assert.Equal((Enumerable.Range(1, 8).Sum() * 0.3 + 9 * (off - 2.7)) / 60, uptime.MeanStacks!.Value, 6);
    }

    [Fact]
    public void OtherFightsKeepTheSetting()
    {
        var pack = IntimidatePack(bonusArmor: 0.5);
        // Without enemy fire, or without talent triggers, the user's 9 stands, with a note.
        foreach (var (incoming, driven) in new[] { (false, true), (true, false) })
        {
            var result = IntimidateFight(pack, setting: "9", incoming: incoming, driven: driven);
            Assert.DoesNotContain(IntimidateKey, result.TimedTriggerUptime.Keys);
            Assert.Contains(result.Limitations, note => note == "Intimidate's intimidate_stacks follows bonus armor only in driven fights under enemy fire; here the user's settings stand");
            Assert.Equal(IntimidateFight(IntimidatePack(rows: false, bonusArmor: 0.5), setting: "9", incoming: incoming, driven: driven).WeaponDps.Mean, result.WeaponDps.Mean);
        }
    }

    [Fact]
    public void ASkillUseCantWaitOnACount()
    {
        var use = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = IntimidateKey });
        var error = Assert.Throws<SimulationException>(() => IntimidateFight(IntimidatePack(bonusArmor: 0.5), use: use));
        Assert.Equal("skill-use-unsupported", error.Code);
        Assert.EndsWith(IntimidateKey, error.Message, StringComparison.Ordinal);
    }
}
