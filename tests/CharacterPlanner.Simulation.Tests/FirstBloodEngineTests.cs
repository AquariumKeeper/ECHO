using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0064: stacks that start at their cap (<c>startFull</c>) and a consume that spends one of them (<c>consumeOne</c>), First Blood's armed
/// shot and the Perfect's two.
/// </summary>
public sealed class FirstBloodStateTests
{
    private static readonly SimTriggerDefinition Armed = new()
    {
        Talent = "first_blood",
        Key = "armed",
        On = "reload_empty_end",
        Kind = "stacks",
        Max = 2,
        Gain = 2,
        StartFull = true,
        ForceHeadshot = true,
        ConsumeOn = "shot",
        ConsumeOne = true,
        ResetOn = "swap"
    };

    private static string Count(TimedBuffState state, double time) => state.Context(ImmutableDictionary<string, string>.Empty, time).GetValueOrDefault("armed", "0");

    [Fact]
    public void StacksStartFullAndEachShotSpendsOne()
    {
        var state = new TimedBuffState([Armed]);
        var none = new HashSet<string>();
        Assert.Equal("2", Count(state, 0));
        Assert.NotNull(state.Forcing(0, null, none));
        state.Fire("shot", 0);
        Assert.Equal("1", Count(state, 0.5));
        Assert.NotNull(state.Forcing(0.5, null, none));
        state.Fire("shot", 1);
        Assert.Equal("0", Count(state, 1.5));
        Assert.Null(state.Forcing(1.5, null, none));
        // A shot with none left spends nothing; a reload from empty completing fills them again.
        state.Fire("shot", 2);
        state.Fire("reload_empty_end", 4);
        Assert.Equal("2", Count(state, 4));
        // A reset clears them all, not one.
        state.Fire("swap", 5);
        Assert.Equal("0", Count(state, 5));
        Assert.Null(state.Forcing(5, null, none));
    }

    [Fact]
    public void StacksStartingFullHoldUntilSpentAndCountFromTheStart()
    {
        var state = new TimedBuffState([Armed with { Max = 1, Gain = 1 }]);
        state.Fire("shot", 10);
        // One stack held from 0 to 10 s of a 20 s measure.
        Assert.Equal(10, state.Measure(20)["armed"].StackSeconds!.Value, 9);
        Assert.Equal(10, state.Measure(20)["armed"].Seconds, 9);
    }

    [Fact]
    public void WithoutConsumeOneTheConsumeStillSpendsThemAll()
    {
        var state = new TimedBuffState([Armed with { ConsumeOne = false }]);
        state.Fire("shot", 0);
        Assert.Equal("0", Count(state, 0.5));
    }

    [Fact]
    public void TheFieldsFitTheirStacksAlone()
    {
        static void Refused(params SimTriggerDefinition[] rules) =>
            Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState(rules)).Code);
        Refused(Armed with { Duration = 5 });
        Refused(Armed with { Kind = "buff", Max = 0, Gain = 0, ForceHeadshot = false, ConsumeOne = false, Duration = 1 });
        Refused(Armed with { ConsumeOn = "", ForceHeadshot = false });
        Refused(Armed with { ClearGrant = "shield_repair", ClearAmount = 0.1 });
        Refused(Armed with { Count = 2 });
        Refused(Armed with { Pool = "pool", PoolMax = 2 });
        Refused(Armed with { ResetOn = "target_death" });
        Refused(Armed with { StartFull = false, ConsumeOn = "target_death", ForceHeadshot = false });
        // Neither shares its key, nor is a buff's to spend.
        Assert.Equal("trigger-key-conflict", Assert.Throws<SimulationException>(() => new TimedBuffState([Armed, Armed with { On = "kill" }])).Code);
        // A buff spends plain stacks, but not stacks starting full.
        SimTriggerDefinition plain = new() { Talent = "first_blood", Key = "armed", On = "kill", Kind = "stacks", Max = 2 };
        SimTriggerDefinition spending = new() { Talent = "first_blood", Key = "spending", On = "hit", Kind = "buff", Duration = 1, SpendsStacks = "armed" };
        _ = new TimedBuffState([plain, spending]);
        Refused(plain with { StartFull = true }, spending);
    }
}

public sealed class FirstBloodEngineTests : FightTests
{
    // First Blood's shape on the test gun: headshots deal triple damage, a magazine of three, a shot a second and 2 s reloads.
    private static (CompiledPackExpressions Pack, Core.Builds.BuildSnapshot Build) FirstBlood(SimTriggerDefinition armed, int magazine = 3, params SimTriggerDefinition[] extra)
    {
        var (original, build) = BuffBuild();
        SimTriggerDefinition[] triggers = [armed, .. extra];
        var rules = original.Pack with
        {
            // A stacks key is a count the fight drives, a buff's key a flag.
            Selectors = [.. original.Pack.Selectors, .. triggers.Where(rule => rule.Kind == "buff").Select(rule => new SelectorDefinition { ID = rule.Key, Name = rule.Key, Values = ["true"] })],
            NumericContextInputs = [.. original.Pack.NumericContextInputs,
                .. triggers.Where(rule => rule.Kind == "stacks").Select(rule => new NumericContextInputDefinition { ID = rule.Key, Name = rule.Key, Min = 0, Max = rule.Max, Step = 1 })],
            Stats = [.. original.Pack.Stats.Select(stat => stat.ID switch
            {
                "equipped_weapon_headshot_damage" or "equipped_weapon_critical_headshot_damage" => stat with { Formula = "3 * weapon_base_damage" },
                "equipped_weapon_magazine_size" => stat with { Formula = magazine.ToString(CultureInfo.InvariantCulture) },
                _ => stat
            })],
            Simulation = new() { Triggers = [armed, .. extra] }
        };
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return (Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled), build);
    }

    private static SimTriggerDefinition FirstBloodRule(long shots) => new()
    {
        Talent = "test_buff",
        Key = "armed",
        On = "reload_empty_end",
        Kind = "stacks",
        Max = shots,
        Gain = shots,
        StartFull = true,
        ForceHeadshot = true,
        ConsumeOn = "shot",
        ConsumeOne = true,
        ResetOn = "swap"
    };

    [Theory]
    [InlineData(1, true, new double[] { 30, 10, 10, 30, 10, 10, 30, 10, 10 })]
    [InlineData(2, true, new double[] { 30, 30, 10, 30, 30, 10, 30, 30, 10 })]
    [InlineData(1, false, new double[] { 10, 10, 10, 30, 10, 10, 30, 10, 10 })]
    public void AStackStartingFullForcesTheOpeningShotsAndAReloadFromEmptyArmsThemAgain(long shots, bool startFull, double[] expected)
    {
        // Shots at 0, 1 and 2 s, reloads 3-5 and 8-10 s, shots from 5 and 10 s.
        var (pack, build) = FirstBlood(FirstBloodRule(shots) with { StartFull = startFull });
        var result = Run(pack, build, Context, new() { Duration = 13, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true });
        Assert.Equal(expected, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage));
    }

    [Theory]
    [InlineData("reload_empty_end", new double[] { 30, 100, 30, 100, 30 })]
    [InlineData("reload_end", new double[] { 30, 100, 30, 100, 30 })]
    public void UnderRotationAReloadFromEmptyOnArrivalArmsTheShot(string on, double[] expected)
    {
        // One round a magazine: each weapon fires once and is swapped away empty; the gun reloads on arrival (4-6, 8-10, 12-14 s). The swap
        // away clears nothing left; each arrival's reload from empty arms the next shot.
        var (pack, build) = FirstBlood(FirstBloodRule(1) with { On = on }, magazine: 1);
        var result = Run(pack, build.WithEquipment("secondary_weapon", "other"), Context,
            new() { Duration = 15, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true, Rotation = new("secondary_weapon") });
        Assert.Equal(expected, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage));
    }

    [Theory]
    // The gun's opening headshot kills and spends one of two. With the swap clearing the other, the gun comes back to plain shots; without it,
    // its next shot is the second armed one.
    [InlineData("swap", new double[] { 25, 25, 10, 10 })]
    [InlineData("", new double[] { 25, 25, 25, 25 })]
    public void ASwapAwayClearsTheArmedShots(string resetOn, double[] expected)
    {
        // Enemies of 25 health: a headshot (30) kills, a plain gun shot (10) doesn't, the other weapon's (100) does. Each kill swaps, so the
        // gun goes away with rounds left and comes back with no reload.
        var (original, build) = FirstBlood(FirstBloodRule(2) with { ResetOn = resetOn });
        var rules = original.Pack with { Stats = [.. original.Pack.Stats.Select(stat => stat.ID == "enemy_target_health" ? stat with { Formula = "25" } : stat)] };
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        var result = DummyWeaponSimulator.RunAgainstTargets(pack, build.WithEquipment("secondary_weapon", "other"), Context,
            new() { Duration = 8, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true, Rotation = new("secondary_weapon", WeaponSwapMode.AfterKill) },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage));
    }

    [Fact]
    public void AReloadBegunWithRoundsLeftIsNoReloadEmptyEnd()
    {
        // Two flags of 0.01 s count completed reloads, and those begun empty. A cover cycle reloads in cover with rounds left.
        SimTriggerDefinition Flag(string key, string on) => new() { Talent = "test_buff", Key = key, On = on, Kind = "buff", Duration = 0.01 };
        var (pack, build) = FirstBlood(Flag("ends", "reload_end"), magazine: 3, Flag("empty_ends", "reload_empty_end"));
        (double Ends, double EmptyEnds) Counts(DummyFightResult result) =>
            (Math.Round(result.TimedTriggerUptime["ends"].Seconds / 0.01), Math.Round(result.TimedTriggerUptime["empty_ends"].Seconds / 0.01));
        DummyFightOptions plain = new() { Duration = 20, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true };
        // Without cover every reload begins empty: 3-5, 8-10 and 13-15 s.
        Assert.Equal((3, 3), Counts(Run(pack, build, Context, plain)));
        var covered = Counts(Run(pack, build, Context, plain with { PeekSeconds = 1.5, CoverSeconds = 1 }));
        // Peeks of 1.5 s never empty a magazine of three, so none of the seven reloads in cover begins empty.
        Assert.Equal((7, 0), covered);
    }
}
