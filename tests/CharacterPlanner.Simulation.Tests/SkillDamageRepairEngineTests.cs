using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0066: the skill damage gathered for armor repairs, given up at each tick (<c>simulation.skillDamageRepairs</c>).</summary>
public sealed class SkillDamageRepairStateTests
{
    private static SkillDamageRepairState State(params string[] except) => new([new SimSkillDamageRepair { Talent = "refactor", Share = "share", Every = 0.5, Except = [.. except] }]);

    [Fact]
    public void DamageWaitsForTheTickAtOrAfterIt()
    {
        var state = State();
        Assert.Equal(double.PositiveInfinity, state.Due);
        // The first tick is at 0.5 s, so damage as the fight starts waits for it.
        state.Add("turret", 10, 0);
        Assert.Equal(0.5, state.Due, 6);
        state.Add("turret", 5, 0.5);
        Assert.Empty(state.Take(0.49));
        Assert.Equal([(0, 15d)], state.Take(state.Due));
        Assert.Equal(double.PositiveInfinity, state.Due);
        // More at the moment of a tick already taken waits for the next.
        state.Add("turret", 7, 0.5);
        Assert.Equal(1, state.Due, 6);
        Assert.Equal([(0, 7d)], state.Take(state.Due));
        // Ticks without damage pass by.
        state.Add("turret", 3, 7.3);
        Assert.Equal(7.5, state.Due, 6);
    }

    [Fact]
    public void ATickIsNeverBeforeItsDamage()
    {
        // A batch's time is a sum of tenths: one due at 1.5 s lands a hair after it, and its tick still waits for it.
        var at = 1.0;
        for (var batch = 0; batch < 5; batch++) { at += 0.1; }
        Assert.True(at > 1.5);
        var state = State();
        state.Add("turret", 1, 1.4);
        Assert.InRange(state.Due, at, 1.5 + 1e-6);
        state.Add("turret", 1, at);
        Assert.Equal([(0, 2d)], state.Take(state.Due));
        state.Add("turret", 1, at);
        Assert.Equal(2, state.Due, 6);
        var tenths = new SkillDamageRepairState([new SimSkillDamageRepair { Every = 0.1 }]);
        for (var time = 0.0; time < 30; time += 0.0371)
        {
            tenths.Add("turret", 1, time);
            Assert.InRange(tenths.Due, time, time + 0.1 + 1e-6);
            if (tenths.Due <= time + 0.0371) { tenths.Take(tenths.Due); }
        }
    }

    [Fact]
    public void ASkillLeftOutAndNoDamageGatherNothing()
    {
        var state = State("oxidizer");
        state.Add("oxidizer", 100, 1);
        state.Add("turret", 0, 1);
        Assert.Equal(double.PositiveInfinity, state.Due);
        state.Add("turret", 4, 1);
        state.Add("oxidizer", 100, 1);
        Assert.Equal([(0, 4d)], state.Take(state.Due));
    }
}

public abstract partial class FightTests
{
    private protected const string RefactorTalent = "gear_talent_return_to_sender";
    private protected static readonly string[] RefactorFour = ["mask_refactor_mask", "gloves_refactor_gloves", "holster_refactor_holster", "knees_refactor_kneepads"];

    // The committed pack with Return to Sender's row (R237: a tick every 0.5 s, the Oxidizer's cloud left out), or none.
    private protected static CompiledPackExpressions RefactorPack(bool row = true, params string[] except)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Simulation = pack.Simulation with
            {
                SkillDamageRepairs = row ? [new() { Talent = RefactorTalent, Share = "return_to_sender_self_share", Every = 0.5, BonusArmorCap = "return_to_sender_bonus_armor_cap",
                    Except = ["skill_oxidizer_chem_launcher", .. except] }] : []
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }
}

public sealed class SkillDamageRepairEngineTests : FightTests
{
    private static BuildSnapshot RefactorBuild(string skill, params string[] more) => R227Build(["primary_weapon_m16a2", .. RefactorFour, .. more]).WithActiveSkillSelection("skill_slot_1", skill);

    private static DummyFightResult RefactorFight(CompiledPackExpressions pack, BuildSnapshot build, string hits = "20", string target = "6", DummyFightOptions? options = null)
    {
        var context = Context.Add("enemy_target", target).Add("enemy_difficulty", "4").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0").Add("enemy_hit_rate", hits);
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, context, (options ?? new() { DriveSimpleBuffs = true }) with
        {
            Duration = 30,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            IncludeSkills = true,
            IncludeIncoming = true,
            CaptureFirstFightEvents = true
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    // Each 0.5 s tick's repair and bonus armor, and the skills' hits it comes from: those after the tick before it, up to it.
    private static (double Time, double Repaired, double Bonus, double Dealt)[] RefactorTicks(DummyFightResult result, double every = 0.5)
    {
        static bool Near(double at, double time) => Math.Abs(at - time) < 1e-6;
        double Sum(Func<DummyEvent, bool> which) => result.FirstFightEvents.Where(which).Sum(e => e.Damage);
        return [.. Enumerable.Range(1, (int)(30 / every) - 1).Select(tick => tick * every).Select(time => (time,
            Sum(e => e.Kind == DummyEventKind.ArmorRepaired && Near(e.Time, time)), Sum(e => e.Kind == DummyEventKind.BonusArmorGranted && Near(e.Time, time)),
            Sum(e => e.Kind is DummyEventKind.SkillTick or DummyEventKind.SkillImpact or DummyEventKind.SkillAreaHit && e.Time > time - every + 1e-6 && e.Time < time + 1e-6)))];
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.25, "chest_refactor_chest")]
    public void SkillHitsRepairTheirShareOfDamageEveryHalfSecond(double share, params string[] more)
    {
        // An Assault Turret on one enemy that doesn't die soon, a fifth of its shots landing: each tick repairs its share of the half second's
        // damage, up to what's missing. Nothing else repairs this build.
        var build = RefactorBuild("skill_assault_turret", more);
        var plain = RefactorFight(RefactorPack(row: false), build);
        Assert.Equal(0, plain.Incoming!.ArmorRepaired);
        Assert.DoesNotContain(plain.FirstFightEvents, e => e.Kind == DummyEventKind.ArmorRepaired);
        var result = RefactorFight(RefactorPack(), build);
        var repairs = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ArmorRepaired).ToArray();
        Assert.All(repairs, e => Assert.Equal(0, Math.IEEERemainder(e.Time, 0.5), 6));
        var ticks = RefactorTicks(result);
        Assert.Equal(repairs.Sum(e => e.Damage), ticks.Sum(tick => tick.Repaired), 6);
        Assert.True(ticks.Count(tick => tick.Repaired > 0) > 10);
        Assert.All(ticks, tick => Assert.True(tick.Repaired <= share * tick.Dealt + 1e-6, $"{tick}"));
        Assert.True(ticks.Count(tick => tick.Repaired > 0 && Math.Abs(tick.Repaired - share * tick.Dealt) < 1e-6) > 10);
        // Without the backpack no bonus armor comes, and the result says what repairs.
        Assert.DoesNotContain(result.FirstFightEvents, e => e.Kind == DummyEventKind.BonusArmorGranted);
        Assert.Contains(result.Limitations, note => note.StartsWith("Return to Sender repairs armor every 0.5 s", StringComparison.Ordinal) && note.Contains("Oxidizer", StringComparison.Ordinal) &&
            !note.Contains("bonus armor", StringComparison.Ordinal));
        // A fight without talent triggers repairs as well.
        Assert.True(RefactorFight(RefactorPack(), build, options: new()).Incoming!.ArmorRepaired > 0);
    }

    [Fact]
    public void StatusTicksASkillLeftOutAndThreePiecesRepairNothing()
    {
        // The Incinerator deals its damage as a burn's ticks in fights, so it repairs nothing (the owner's call).
        static void Same(CompiledPackExpressions pack, BuildSnapshot build)
        {
            var (with, without) = (RefactorFight(pack, build), RefactorFight(RefactorPack(row: false), build));
            Assert.True(with.SkillDps!.Total.Mean > 0);
            Assert.Equal(without.FirstFightEvents, with.FirstFightEvents);
            Assert.Equal(0, with.Incoming!.ArmorRepaired);
        }
        Same(RefactorPack(), RefactorBuild("skill_incinerator_turret"));
        Same(RefactorPack(), RefactorBuild("skill_oxidizer_chem_launcher"));
        Same(RefactorPack(except: "skill_assault_turret"), RefactorBuild("skill_assault_turret"));
        Same(RefactorPack(), R227Build(["primary_weapon_m16a2", .. RefactorFour[..3]]).WithActiveSkillSelection("skill_slot_1", "skill_assault_turret"));
    }

    [Fact]
    public void ABlastRepairsForEveryEnemyItReaches()
    {
        // An Explosive Sticky Bomb on three enemies a meter apart, at full armor, with Over-engineered: the whole repair, a tenth of the impact
        // and the two area hits, shows as bonus armor.
        var result = RefactorFight(RefactorPack(), RefactorBuild("skill_explosive_sticky_bomb", "backpack_refactor_backpack"), hits: "0",
            options: new() { DriveSimpleBuffs = true, EnemiesAtOnce = 3, EnemySpacing = 1 });
        var impact = Assert.Single(result.FirstFightEvents, e => e.Kind == DummyEventKind.SkillImpact && e.Time < 0.5);
        var area = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillAreaHit && e.Time < 0.5).ToArray();
        Assert.Equal(2, area.Length);
        Assert.Equal(0.1 * (impact.Damage + area.Sum(e => e.Damage)), Assert.Single(result.FirstFightEvents, e => e.Kind == DummyEventKind.BonusArmorGranted && e.Time < 0.6).Damage, 4);
    }

    [Fact]
    public void AtFullArmorTheWholeRepairBecomesBonusArmorUpToItsCap()
    {
        // Over-engineered, with no enemy shot landing: armor is full throughout, so each tick's whole share becomes bonus armor, up to 80% of
        // max armor, and then none.
        var build = RefactorBuild("skill_assault_turret", "chest_refactor_chest", "backpack_refactor_backpack");
        var safe = RefactorFight(RefactorPack(), build, hits: "0");
        Assert.Equal(0, safe.Incoming!.ArmorRepaired);
        var cap = 0.8 * Core.Engine.BuildResolver.Resolve(CommittedPack(), build, Context).Calculation.Stats["character_armor"];
        var sum = 0d;
        var capped = false;
        foreach (var tick in RefactorTicks(safe))
        {
            Assert.Equal(Math.Min(0.25 * tick.Dealt, cap - sum), tick.Bonus, 4);
            sum += tick.Bonus;
            capped |= tick.Dealt > 0 && tick.Bonus < 1e-6;
        }
        Assert.Equal(cap, sum, 4);
        Assert.True(capped);
        Assert.Contains(safe.Limitations, note => note.StartsWith("Return to Sender repairs", StringComparison.Ordinal) && note.Contains("bonus armor", StringComparison.Ordinal));
        // Under fire, a tick that fills armor gives the whole repair again as bonus armor (the owner's call), and one that doesn't gives none.
        var hurt = RefactorTicks(RefactorFight(RefactorPack(), build, hits: "10", target: "3"));
        Assert.Contains(hurt, tick => tick.Repaired > 1 && tick.Repaired < 0.25 * tick.Dealt - 1 && Math.Abs(tick.Bonus - 0.25 * tick.Dealt) < 1e-4);
        Assert.All(hurt.Where(tick => tick.Repaired > 0 && Math.Abs(tick.Repaired - 0.25 * tick.Dealt) < 1e-6), tick => Assert.Equal(0, tick.Bonus));
    }

    [Fact]
    public void ARepairFromSkillsIsATalentsRepair()
    {
        // Empathic Resolve hears it below full armor (R237, inferred), and not at full armor.
        var build = RefactorBuild("skill_assault_turret", "chest_n_5_11_tactical_chest").WithTalentSelection("chest", "talent", "gear_talent_empathic_resolve");
        var hurt = RefactorFight(RefactorPack(), build);
        Assert.True(hurt.TimedTriggerUptime["empathic_resolve_self_repair"].Seconds > 5);
        Assert.Equal(0, RefactorFight(RefactorPack(), build, hits: "0").TimedTriggerUptime["empathic_resolve_self_repair"].Seconds);
        Assert.Equal(0, RefactorFight(RefactorPack(row: false), build).TimedTriggerUptime["empathic_resolve_self_repair"].Seconds);
    }

    [Fact]
    public void SkillDamageRepairRowsValidateAndRoundTrip()
    {
        var pack = RefactorPack().Pack;
        var loaded = PackValidator.Load(PackWriter.Write(pack));
        var row = pack.Simulation.SkillDamageRepairs[0];
        var read = Assert.Single(loaded.Compiled!.Pack.Simulation.SkillDamageRepairs);
        Assert.Equal((row.Talent, row.Share, row.Every, row.BonusArmorCap), (read.Talent, read.Share, read.Every, read.BonusArmorCap));
        Assert.Equal(row.Except, read.Except);
        string[] Errors(params SimSkillDamageRepair[] rows) => [.. PackValidator.Validate(pack with { Simulation = pack.Simulation with { SkillDamageRepairs = [.. rows] } }).Diagnostics
            .Where(d => d.Severity == "error").Select(d => d.Path)];
        Assert.Empty(Errors(row with { BonusArmorCap = "", Except = [] }));
        Assert.Equal(["simulation.skillDamageRepairs[0].talent"], Errors(row with { Talent = "nobody" }));
        Assert.Equal(["simulation.skillDamageRepairs[1].talent"], Errors(row, row));
        Assert.Equal(["simulation.skillDamageRepairs[0].share"], Errors(row with { Share = "" }));
        Assert.Equal(["simulation.skillDamageRepairs[0].bonusArmorCap"], Errors(row with { BonusArmorCap = "nothing" }));
        Assert.Equal(["simulation.skillDamageRepairs[0].every"], Errors(row with { Every = 0 }));
        Assert.Equal(["simulation.skillDamageRepairs[0].every"], Errors(row with { Every = double.NaN }));
        Assert.Equal(["simulation.skillDamageRepairs[0].except[0]"], Errors(row with { Except = ["nothing"] }));
        Assert.Equal(["simulation.skillDamageRepairs[0].except[1]"], Errors(row with { Except = ["skill_assault_turret", "skill_assault_turret"] }));
    }
}
