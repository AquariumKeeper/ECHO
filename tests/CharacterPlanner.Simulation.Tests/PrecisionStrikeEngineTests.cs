using System.Collections.Immutable;
using CharacterPlanner.Core.Diagnostics;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0059 stage 3a: Precision Strike's shape. Kills of an enemy farther than a range (<c>beyond</c>, strictly) add stacks; the first hit
/// within a range (20 m included) with stacks starts a buff that spends them (<c>spendsStacks</c> with <c>within</c>), and no kill adds one
/// while it runs. With no distance a <c>beyond</c> is never met; with <c>assumeWithoutDistance</c> both rules step aside.
/// </summary>
public sealed class PrecisionStrikeEngineTests
{
    private static ImmutableDictionary<string, string> Empty => ImmutableDictionary<string, string>.Empty;

    private static readonly SimTriggerDefinition Gain = new() { Talent = "t", Key = "ps_stacks", On = "kill", Kind = "stacks", Max = 3, Beyond = 20 };
    private static readonly SimTriggerDefinition Bonus = new() { Talent = "t", Key = "ps_active", On = "hit", Kind = "buff", Duration = 5, Within = 20, SpendsStacks = "ps_stacks" };

    [Fact]
    public void KillsBeyondTheRangeAddStacksAndAHitWithinItSpendsThem()
    {
        var state = new TimedBuffState([Gain, Bonus]);
        // At 20 m exactly, or at an unknown distance, a kill adds nothing; at 25 m it adds one.
        state.Fire("kill", 1, distance: 20);
        state.Fire("kill", 2, distance: 25);
        state.Fire("kill", 3);
        Assert.Equal("1", state.Context(Empty, 3.5)["ps_stacks"]);
        // A hit beyond 20 m doesn't start the bonus; one at 20 m does, and the stacks hold while it runs.
        state.Fire("hit", 4, distance: 25);
        Assert.False(state.Context(Empty, 4.5).ContainsKey("ps_active"));
        state.Fire("hit", 5, distance: 20);
        Assert.Equal("true", state.Context(Empty, 5.5)["ps_active"]);
        // A far kill while it runs adds nothing.
        state.Fire("kill", 6, distance: 30);
        Assert.Equal("1", state.Context(Empty, 6.5)["ps_stacks"]);
        // At its end, 10 s, both are gone; a far kill then adds one again.
        Assert.False(state.Context(Empty, 10.5).ContainsKey("ps_active"));
        Assert.Equal("0", state.Context(Empty, 10.5)["ps_stacks"]);
        state.Fire("kill", 11, distance: 30);
        Assert.Equal("1", state.Context(Empty, 11.5)["ps_stacks"]);
    }

    [Fact]
    public void WithoutStacksAHitWithinTheRangeStartsNothing()
    {
        var state = new TimedBuffState([Gain, Bonus]);
        state.Fire("hit", 1, distance: 5);
        Assert.False(state.Context(Empty, 1.5).ContainsKey("ps_active"));
    }

    [Fact]
    public void ABeyondIsABuffsOrStacksRulesOnAnEventAlone()
    {
        Assert.Throws<SimulationException>(() => new TimedBuffState([Gain with { Beyond = -1 }]));
        Assert.Throws<SimulationException>(() => new TimedBuffState([Gain with { Beyond = 51 }]));
        Assert.Throws<SimulationException>(() => new TimedBuffState([Gain with { Within = 10 }]));
        Assert.Throws<SimulationException>(() => new TimedBuffState([Gain with { Kind = "ready", Max = 0 }]));
    }

    // A pack of the committed one's shape: the test talent's two rules on keys of their own.
    private static GamePack Pack(SimTriggerDefinition gain, SimTriggerDefinition bonus)
    {
        var files = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "packs", "division-2"))
            .ToDictionary(path => Path.GetFileName(path), path => (ReadOnlyMemory<byte>)File.ReadAllBytes(path));
        var pack = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(files).Compiled).Pack;
        return pack with
        {
            Selectors = [.. pack.Selectors, new() { ID = "ps_active", Name = "Active", Values = ["true"] }],
            NumericContextInputs = [.. pack.NumericContextInputs, new() { ID = "ps_stacks", Name = "Stacks", Min = 0, Max = 3, Step = 1 }],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers, gain with { Talent = "weapon_talent_precision_strike" }, bonus with { Talent = "weapon_talent_precision_strike" }]
            }
        };
    }

    private static IEnumerable<PackDiagnostic> Trigger(GamePack pack) => PackValidator.Validate(pack).Diagnostics.Where(d => d.Code == "bad-sim-trigger");

    [Fact]
    public void TheValidatorTakesTheShapeAndRoundTripsIt()
    {
        var pack = Pack(Gain with { AssumeWithoutDistance = true }, Bonus with { AssumeWithoutDistance = true });
        Assert.Empty(Trigger(pack));
        var loaded = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(pack)).Compiled).Pack.Simulation.Triggers;
        Assert.Equal(20, loaded.Single(rule => rule.Key == "ps_stacks").Beyond);
        Assert.Equal((20d, "ps_stacks"), loaded.Where(rule => rule.Key == "ps_active").Select(rule => (rule.Within, rule.SpendsStacks)).Single());
    }

    private static DummyFightResult Fight(GamePack pack, double? distance, double[]? distances = null)
    {
        var compiled = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
        var build = Core.Builds.BuildSnapshot.Create(pack).WithEquipment("primary_weapon", "primary_weapon_acr")
            .WithTalentSelection("primary_weapon", "talent", "weapon_talent_precision_strike");
        var context = Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1")
            .Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100");
        return DummyWeaponSimulator.RunAgainstTargets(compiled, build, context, new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            Distance = distance,
            TargetDistances = distances is null ? [] : [.. distances],
            CaptureFirstFightEvents = true
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void InAFightFarKillsBuildAndANearHitSpends()
    {
        var pack = Pack(Gain with { AssumeWithoutDistance = true }, Bonus with { AssumeWithoutDistance = true });
        // Enemies at 30 m then 10 m by turns: each far kill adds a stack, and the next enemy's first hit spends it.
        var mixed = Fight(pack, null, [30, 10]);
        Assert.Contains(mixed.FirstFightEvents, e => e.Kind == DummyEventKind.Kill);
        Assert.True(mixed.TimedTriggerUptime["ps_active"].Seconds > 0);
        // All near: no stack, so no bonus. All far: stacks, but no hit near enough to spend them.
        var near = Fight(pack, 10);
        Assert.Equal(0, near.TimedTriggerUptime["ps_active"].Seconds);
        Assert.Equal(0, near.TimedTriggerUptime["ps_stacks"].MeanStacks);
        var far = Fight(pack, 30);
        Assert.Equal(0, far.TimedTriggerUptime["ps_active"].Seconds);
        Assert.True(far.TimedTriggerUptime["ps_stacks"].MeanStacks > 0);
        // Without a distance both step aside: neither is driven, and the result names the talent.
        var unset = Fight(pack, null);
        Assert.DoesNotContain("ps_active", unset.TimedTriggerUptime.Keys);
        Assert.DoesNotContain("ps_stacks", unset.TimedTriggerUptime.Keys);
        Assert.Contains(unset.Limitations, note => note.StartsWith("This fight has no distance, so these read your setting", StringComparison.Ordinal) &&
            note.EndsWith("Precision Strike", StringComparison.Ordinal));
        // Without assuming, a beyond is never met there, and the result says so.
        var strict = Fight(Pack(Gain, Bonus), null);
        Assert.Equal(0, strict.TimedTriggerUptime["ps_stacks"].MeanStacks);
        Assert.Contains(strict.Limitations, note => note == "With no fight distance, a talent rule's range beyond so many metres is never met");
    }

    [Fact]
    public void TheValidatorRefusesABeyondOutOfPlace()
    {
        Assert.Contains(Trigger(Pack(Gain with { Within = 10 }, Bonus)), d => d.Message.StartsWith("beyond needs", StringComparison.Ordinal));
        Assert.Contains(Trigger(Pack(Gain with { Beyond = 60 }, Bonus)), d => d.Message.StartsWith("beyond needs", StringComparison.Ordinal));
        Assert.Contains(Trigger(Pack(Gain with { On = "" }, Bonus)), d => d.Message.StartsWith("beyond needs", StringComparison.Ordinal));
        // A skill_out buff is turned on by each deployment alone, so it takes no range.
        var outPack = Pack(Gain, Bonus);
        var skillOut = outPack.Simulation.Triggers.First(rule => rule.On == "skill_out");
        outPack = outPack with { Simulation = outPack.Simulation with { Triggers = outPack.Simulation.Triggers.Replace(skillOut, skillOut with { Beyond = 20 }) } };
        Assert.Contains(PackValidator.Validate(outPack).Diagnostics, d => d.Message.StartsWith("A skill_out buff is held", StringComparison.Ordinal));
        // The spender and its stacks step aside together or not at all.
        Assert.Contains(Trigger(Pack(Gain with { AssumeWithoutDistance = true }, Bonus)), d => d.Path.EndsWith(".spendsStacks", StringComparison.Ordinal));
    }
}
