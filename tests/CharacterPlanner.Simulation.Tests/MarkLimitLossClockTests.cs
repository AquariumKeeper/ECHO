using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0052, stage 3b: Camaraderie's shapes. A blocking mark limit (limitBlocks), where a new enemy goes unmarked at the limit, and a
/// loss clock from the stacks' rise (lossFromRise), not restarted by gains, stopping at 0.</summary>
public sealed class MarkLimitLossClockTests
{
    private static readonly ImmutableDictionary<string, string> Empty = ImmutableDictionary<string, string>.Empty;

    private static SimTriggerDefinition Mark(bool blocks) => new()
    {
        Talent = "test",
        Key = "mark",
        On = "hit_pellet",
        Kind = "buff",
        Duration = 10,
        NoRenew = true,
        ResetOn = "target_death",
        LimitStat = "mark_limit",
        LimitBlocks = blocks
    };

    private static SimTriggerDefinition Camaraderie(bool fromRise) => new()
    {
        Talent = "test",
        Key = "stacks",
        On = "hit",
        Kind = "stacks",
        Max = 35,
        Gain = 5,
        LossEvery = 10,
        Loss = [new() { Above = 0, Amount = 1 }],
        LossFromRise = fromRise
    };

    private static int Stacks(TimedBuffState state, double time) => int.Parse(state.Context(Empty, time)["stacks"], CultureInfo.InvariantCulture);

    [Fact]
    public void ABlockingLimitLeavesANewEnemyUnmarked()
    {
        var state = new TimedBuffState([Mark(blocks: true)], durations: new Dictionary<string, double> { ["mark_limit"] = 2 });
        var (a, b, c) = (new EnemyMarks(), new EnemyMarks(), new EnemyMarks());
        void Hit(EnemyMarks marks, double time)
        {
            state.HoldEnemy(marks, time);
            state.Fire("hit_pellet", time);
        }
        Hit(a, 0);
        Hit(b, 1);
        // At the limit, c gains nothing and a and b keep theirs; a hit on a marked enemy doesn't renew it (noRenew).
        Hit(c, 2);
        Hit(a, 3);
        Assert.Equal((true, true, false), (state.HoldsOn(a, "mark", 3), state.HoldsOn(b, "mark", 3), state.HoldsOn(c, "mark", 3)));
        // a's runs out at 10 s, freeing its place: c is marked then, and a, hit again, isn't.
        Hit(c, 10.5);
        Hit(a, 10.6);
        Assert.Equal((false, true, true), (state.HoldsOn(a, "mark", 10.6), state.HoldsOn(b, "mark", 10.6), state.HoldsOn(c, "mark", 10.6)));
        // A death frees one too: b's enemy dies, and a is marked.
        state.HoldEnemy(b, 10.7);
        state.Fire("target_death", 10.7);
        Hit(a, 10.8);
        Assert.Equal((true, false, true), (state.HoldsOn(a, "mark", 10.8), state.HoldsOn(b, "mark", 10.8), state.HoldsOn(c, "mark", 10.8)));

        // A death elsewhere, its enemy held for it and then the one shot again, frees its place too.
        state.HoldEnemy(c, 10.9);
        state.Fire("target_death", 10.9);
        state.HoldEnemy(b, 10.9);
        state.Fire("hit_pellet", 10.9);
        Assert.Equal((true, true, false), (state.HoldsOn(a, "mark", 10.9), state.HoldsOn(b, "mark", 10.9), state.HoldsOn(c, "mark", 10.9)));

        // A renewal at the limit (a mark that's renewed) keeps its place, and the new enemy is still refused.
        state = new TimedBuffState([Mark(blocks: true) with { NoRenew = false }], durations: new Dictionary<string, double> { ["mark_limit"] = 2 });
        (a, b, c) = (new EnemyMarks(), new EnemyMarks(), new EnemyMarks());
        Hit(a, 0);
        Hit(b, 1);
        Hit(a, 5);
        Hit(c, 6);
        Assert.Equal((true, true, false), (state.HoldsOn(a, "mark", 12), state.HoldsOn(b, "mark", 10.5), state.HoldsOn(c, "mark", 6)));

        // Without blocking the first to gain it loses it, as Negotiator's does (ADR 0042).
        state = new TimedBuffState([Mark(blocks: false)], durations: new Dictionary<string, double> { ["mark_limit"] = 2 });
        (a, b, c) = (new EnemyMarks(), new EnemyMarks(), new EnemyMarks());
        Hit(a, 0);
        Hit(b, 1);
        Hit(c, 2);
        Assert.Equal((false, true, true), (state.HoldsOn(a, "mark", 2), state.HoldsOn(b, "mark", 2), state.HoldsOn(c, "mark", 2)));
    }

    [Fact]
    public void TheLossClockStartsAsTheStacksRiseAndGainsDontMoveIt()
    {
        var state = new TimedBuffState([Camaraderie(fromRise: true)]);
        // Rising from 0 at 3 s: the losses come at 13, 23, 33 s and on, not at the fight's whole tens.
        state.Fire("hit", 3);
        Assert.Equal([5, 5, 4], new[] { 3, 12.99, 13 }.Select(time => Stacks(state, time)));
        // A gain at 15 s doesn't move the next loss from 23 s.
        state.Fire("hit", 15);
        Assert.Equal([9, 9, 8], new[] { 15, 22.99, 23 }.Select(time => Stacks(state, time)));
        // Eight more losses take them to 0 at 103 s; the next gain starts the clock again.
        Assert.Equal([1, 0], new[] { 102.99, 103 }.Select(time => Stacks(state, time)));
        state.Fire("hit", 105.5);
        Assert.Equal([5, 5, 4], new[] { 105.5, 115.49, 115.5 }.Select(time => Stacks(state, time)));

        // From the fight's start, the same gains lose at 10, 20 s and on.
        var plain = new TimedBuffState([Camaraderie(fromRise: false)]);
        plain.Fire("hit", 3);
        Assert.Equal([5, 4], new[] { 9.99, 10 }.Select(time => Stacks(plain, time)));
    }

    [Fact]
    public void TheShapesFitOnlyWhereTheyMean()
    {
        var rule = Camaraderie(fromRise: true);
        Assert.True(rule.LossFits);
        Assert.False((rule with { Loss = [], LossEvery = 0 }).LossFits);
        Assert.False((rule with { On = "shot", FiringEvery = 1 }).LossFits);
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([rule with { Loss = [], LossEvery = 0 }])).Code);
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([Mark(blocks: true) with { LimitStat = "" }])).Code);
    }
}
