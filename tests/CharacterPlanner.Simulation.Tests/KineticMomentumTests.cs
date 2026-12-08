using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0054: Kinetic Momentum's counts for each skill slot (<see cref="SimSkillStacks"/>), on R209's readings and the owner's calls: in driven
/// fights with skills each slot's key gains 1 a second from the fight's start while the slot isn't cooling, up to the cap, and goes to 0 as
/// its cooldown starts; an empty slot or one stepping aside never cools. The committed pack carries the rows since r211.candidate.1.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string KineticSlot1 = "kinetic_momentum_skill_1_stacks", KineticSlot2 = "kinetic_momentum_skill_2_stacks";

    // The rows ADR 0054's plan names, adopted from r211.candidate.1 (R211): each talent, each slot, a 1 s tick, each talent's own cap.
    private static readonly SimSkillStacks[] KineticRows =
    [
        new() { Talent = "gear_talent_kinetic_momentum", Key = KineticSlot1, Slot = "skill_slot_1", Every = 1, Max = 15 },
        new() { Talent = "gear_talent_kinetic_momentum", Key = KineticSlot2, Slot = "skill_slot_2", Every = 1, Max = 15 },
        new() { Talent = "gear_talent_perfect_kinetic_momentum", Key = KineticSlot1, Slot = "skill_slot_1", Every = 1, Max = 18 },
        new() { Talent = "gear_talent_perfect_kinetic_momentum", Key = KineticSlot2, Slot = "skill_slot_2", Every = 1, Max = 18 },
    ];

    private static CompiledPackExpressions KineticPack(bool rows = true)
    {
        var committed = CommittedPack();
        if (rows) { return committed; }
        var pack = committed.Pack;
        var changed = pack with { Simulation = pack.Simulation with { SkillStacks = [] } };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult KineticFight(CompiledPackExpressions pack, string? first, string? second, string setting = "0", bool skills = true,
        bool driven = true, double duration = 30, ImmutableDictionary<string, SkillUseCondition>? use = null, bool shield = false, string hitRate = "0")
    {
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_acr")
            .WithEquipment("chest", "chest_n_5_11_tactical_chest").WithTalentSelection("chest", "talent", "gear_talent_kinetic_momentum");
        if (first is not null) { build = build.WithActiveSkillSelection("skill_slot_1", first); }
        if (second is not null) { build = build.WithActiveSkillSelection("skill_slot_2", second); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.Add("enemy_target", "11").Add("enemy_difficulty", "1").Add("enemy_hit_rate", hitRate).Add(KineticSlot1, setting).Add(KineticSlot2, setting), new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = driven,
                IncludeIncoming = true,
                IncludeSkills = skills,
                IncludeShield = shield,
                SkillUse = use ?? ImmutableDictionary<string, SkillUseCondition>.Empty,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    // The mean count over a 30 s fight of a slot that builds from the start without cooling: 1 to 14 for a second each, then the cap.
    private static double BuildsFromTheStart(int max, double duration = 30) => (Enumerable.Range(1, max - 1).Sum() + max * (duration - max)) / duration;

    [Fact]
    public void TheCommittedPackCarriesThePlansRows() => Assert.Equal(KineticRows, CommittedPack().Pack.Simulation.SkillStacks);

    [Fact]
    public void ASlotCountBuildsToItsCapAndClearsAtEachCooldownStart()
    {
        var state = new SkillStacksState([KineticRows[0], KineticRows[1]],
            (slot, at) => slot == "skill_slot_1" && at >= 5 && at < 10,
            (slot, since) => slot == "skill_slot_1" && since <= 5 ? 5 : double.PositiveInfinity);
        Assert.Equal(1, state.Due);
        state.Advance(4.5, downed: false);
        Assert.Equal([4, 4], new[] { state.Count(0), state.Count(1) });
        // The cooldown starts at 5: slot 1's count goes, and its ticks while cooling gain nothing; slot 2's keeps building.
        state.Advance(9, downed: false);
        Assert.Equal([0, 9], new[] { state.Count(0), state.Count(1) });
        // It builds again from the first tick after its cooldown ends, and slot 2 stops at its cap.
        state.Advance(13, downed: false);
        Assert.Equal([4, 13], new[] { state.Count(0), state.Count(1) });
        state.Advance(40, downed: false);
        Assert.Equal([15, 15], new[] { state.Count(0), state.Count(1) });
        Assert.Equal("15", state.Context(ImmutableDictionary<string, string>.Empty)[KineticSlot1]);
    }

    [Fact]
    public void ATickAtACooldownStartGainsNothingAndAClearLandsWhileDown()
    {
        // A start at exactly a tick: the slot is cooling there, so the tick gains nothing.
        var tie = new SkillStacksState([KineticRows[0]], (_, at) => at >= 3, (_, since) => since <= 3 ? 3 : double.PositiveInfinity);
        tie.Advance(3, downed: false);
        Assert.Equal(0, tie.Count(0));
        // While down nothing steps, but the ticks keep their times and a clear still lands.
        var down = new SkillStacksState([KineticRows[0]], (_, _) => false, (_, since) => since <= 6.5 ? 6.5 : double.PositiveInfinity);
        down.Advance(4, downed: false);
        down.Advance(6, downed: true);
        Assert.Equal(4, down.Count(0));
        down.Advance(7, downed: true);
        Assert.Equal(0, down.Count(0));
        Assert.Equal(8, down.Due);
        down.Advance(8, downed: false);
        Assert.Equal(1, down.Count(0));
    }

    [Fact]
    public void RowsSharingAKeyWriteTheHigherCountAndMeasureTheirTime()
    {
        var state = new SkillStacksState([KineticRows[0], KineticRows[2]], (_, _) => false, (_, _) => double.PositiveInfinity);
        state.Advance(20, downed: false);
        Assert.Equal("18", state.Context(ImmutableDictionary<string, string>.Empty)[KineticSlot1]);
        var (key, seconds, stacked) = Assert.Single(state.Measure(30));
        Assert.Equal(KineticSlot1, key);
        Assert.Equal(29, seconds, 9);
        Assert.Equal(Enumerable.Range(1, 17).Sum() + 18 * 12, stacked, 9);
    }

    [Fact]
    public void AnEmptySlotAndOneSteppingAsideBuildToTheCap()
    {
        // The Scanner Pulse steps aside in fights; slot 2 is empty. Both build from the start, whatever the setting.
        var pack = KineticPack();
        var result = KineticFight(pack, "skill_scanner_pulse", null, setting: "7");
        Assert.Equal(BuildsFromTheStart(15), result.TimedTriggerUptime[KineticSlot1].MeanStacks!.Value, 9);
        Assert.Equal(BuildsFromTheStart(15), result.TimedTriggerUptime[KineticSlot2].MeanStacks!.Value, 9);
        Assert.Contains(result.Limitations, note => note.Contains("kinetic_momentum_skill_1_stacks counts Skill 1", StringComparison.Ordinal));
    }

    [Fact]
    public void ASkillCoolingFromItsUseNeverBuildsAndOneCoolingFromItsEndBuildsWhileOut()
    {
        // The Explosive Sticky Bomb cools from each throw and is thrown again as it's ready, so its slot never builds. The Assault Turret's
        // cooldown starts at its end, so its slot builds while it's out and goes as it ends.
        var pack = KineticPack();
        var result = KineticFight(pack, "skill_explosive_sticky_bomb", "skill_assault_turret", duration: 60);
        Assert.Equal(0, result.TimedTriggerUptime[KineticSlot1].MeanStacks!.Value, 9);
        Assert.True(result.TimedTriggerUptime[KineticSlot2].MeanStacks > 5);
        // The turret's damage rises with its own stacks (its rate is read live) and the setting no longer counts.
        var without = KineticFight(KineticPack(rows: false), "skill_explosive_sticky_bomb", "skill_assault_turret", duration: 60);
        Assert.True(result.SkillDps!.Total.Mean > without.SkillDps!.Total.Mean);
        Assert.Equal(result.TotalDps!.Mean, KineticFight(pack, "skill_explosive_sticky_bomb", "skill_assault_turret", setting: "18", duration: 60).TotalDps!.Mean);
    }

    [Fact]
    public void AHeldSlotBuildsUntilItsUseClearsIt()
    {
        // Held to 10 s, the sticky bomb's slot builds 1 to 9 at 1 to 9 s. Its throw at 10 s starts its cooldown: that tick gains nothing, and
        // the count goes to 0 after the throw reads it.
        var pack = KineticPack();
        var use = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.AfterSeconds, Seconds = 10 });
        var held = KineticFight(pack, "skill_explosive_sticky_bomb", null, use: use);
        Assert.Equal(Enumerable.Range(1, 9).Sum() / 30d, held.TimedTriggerUptime[KineticSlot1].MeanStacks!.Value, 9);
        // The throw reads its own 9 stacks before they go, and the empty slot 2's 9: 27% skill damage more than without the rows.
        var plain = KineticFight(KineticPack(rows: false), "skill_explosive_sticky_bomb", null, use: use);
        var throwDamage = (DummyFightResult result) => result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact && e.WeaponSlot == "skill_slot_1").First().Damage;
        Assert.Equal(1 + 18 * 0.015, throwDamage(held) / throwDamage(plain), 6);
    }

    [Fact]
    public void FightsWithoutSkillsOrTriggersKeepTheSettingsAndSaySo()
    {
        var pack = KineticPack();
        foreach (var (skills, driven) in new[] { (false, true), (true, false) })
        {
            var result = KineticFight(pack, "skill_assault_turret", null, skills: skills, driven: driven);
            Assert.DoesNotContain(KineticSlot1, result.TimedTriggerUptime.Keys);
            if (driven) { Assert.Contains(result.Limitations, note => note.Contains("kinetic_momentum_skill_1_stacks follows Skill 1's cooling only in driven fights with skills; here the user's settings stand", StringComparison.Ordinal)); }
        }
        // Without triggers the setting stands: a turret takes it.
        Assert.True(KineticFight(pack, "skill_assault_turret", null, setting: "15", driven: false).SkillDps!.Total.Mean >
            KineticFight(pack, "skill_assault_turret", null, setting: "0", driven: false).SkillDps!.Total.Mean);
    }

    [Fact]
    public void AShieldsSlotBuildsUntilItBreaksAndClearsThere()
    {
        // Raised from the start and never hit, the shield's slot builds to the cap.
        var pack = KineticPack();
        var whole = KineticFight(pack, "skill_crusader_shield", null, shield: true);
        Assert.Equal(BuildsFromTheStart(15), whole.TimedTriggerUptime[KineticSlot1].MeanStacks!.Value, 9);
        // Under heavy fire it breaks: the count goes to 0 at each break, gains nothing until the shield is back, then builds again. The
        // mean follows exactly from the fight's own breaks and raises.
        var broken = KineticFight(pack, "skill_crusader_shield", null, shield: true, hitRate: "100");
        var events = broken.FirstFightEvents;
        var breaks = events.Where(e => e.Kind == DummyEventKind.ShieldBreak).Select(e => e.Time).ToArray();
        var raises = events.Where(e => e.Kind == DummyEventKind.ShieldRaised && e.Time > 0).Select(e => e.Time).ToArray();
        Assert.NotEmpty(breaks);
        var end = events.FirstOrDefault(e => e.Kind == DummyEventKind.Downed)?.Time ?? 30;
        bool Cooling(double at) => breaks.Any(start => start <= at && at < (raises.FirstOrDefault(raise => raise > start) is var back && back > 0 ? back : double.PositiveInfinity));
        var (count, last, stacked) = (0, 0d, 0d);
        foreach (var (at, isBreak) in breaks.Select(at => (at, true)).Concat(Enumerable.Range(1, 29).Select(tick => ((double)tick, false))).Where(pair => pair.Item1 <= end)
            .OrderBy(pair => pair.Item1).ThenBy(pair => pair.Item2 ? 0 : 1))
        {
            stacked += count * (at - last);
            last = at;
            count = isBreak ? 0 : Cooling(at) ? count : Math.Min(count + 1, 15);
        }
        stacked += count * (end - last);
        Assert.Equal(stacked / 30, broken.TimedTriggerUptime[KineticSlot1].MeanStacks!.Value, 6);
        // Had the break only frozen the count, the mean would be higher.
        Assert.True(broken.TimedTriggerUptime[KineticSlot1].MeanStacks < BuildsFromTheStart(15) - 1);
    }

    [Fact]
    public void AStockedSkillClearsAtEachUse()
    {
        // A chem launcher cools while a charge comes back, and each use starts a cooldown: its slot never builds while charges are used as
        // they come back.
        var pack = KineticPack();
        var result = KineticFight(pack, "skill_firestarter_chem_launcher", null);
        Assert.NotEmpty(result.FirstFightEvents.Where(e => e.WeaponSlot == "skill_slot_1"));
        Assert.Equal(0, result.TimedTriggerUptime[KineticSlot1].MeanStacks!.Value, 9);
        Assert.Equal(BuildsFromTheStart(15), result.TimedTriggerUptime[KineticSlot2].MeanStacks!.Value, 9);
    }

    [Fact]
    public void SlotTicksWaitForPlayerStatusTicksAtTheirOwnTimes()
    {
        // Target 5's hits put a bleed on the player, ticking on its own clock: a slot tick due before one comes first (a fight that once threw
        // as the tick ran back in time). With no skills the slots build to the cap but for downs.
        var pack = KineticPack();
        foreach (var rate in new[] { "20", "50" })
        {
            var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_acr")
                .WithEquipment("chest", "chest_n_5_11_tactical_chest").WithTalentSelection("chest", "talent", "gear_talent_kinetic_momentum");
            var result = DummyWeaponSimulator.RunAgainstTargets(pack, build,
                Context.Add("enemy_target", "5").Add("enemy_difficulty", "1").Add("enemy_hit_rate", rate), new()
                {
                    Duration = 30,
                    Mode = SimulationMode.Random,
                    Iterations = 3,
                    Seed = 1,
                    DriveSimpleBuffs = true,
                    IncludeIncoming = true,
                    IncludeSkills = true
                }, cancellationToken: TestContext.Current.CancellationToken);
            Assert.InRange(result.TimedTriggerUptime[KineticSlot1].MeanStacks!.Value, 0.1, BuildsFromTheStart(15) + 1e-9);
            Assert.True(result.Incoming!.PlayerStatusUptime!["bleeding"].Seconds > 0);
        }
    }
}
