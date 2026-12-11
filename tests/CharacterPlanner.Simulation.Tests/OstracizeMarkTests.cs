using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0061 stage 3b: Ostracize's shapes on the trigger state. A mark held on each enemy, one at a time (limitStat 1, limitBlocks, noRenew),
/// gained only while a count of the living group holds (a whileKey on a count's condition, read through <see cref="TimedBuffState.CountGate"/>),
/// ending everywhere when it fails (endsWithGate), and shown on the player while any enemy holds it (anyKey).
/// </summary>
public sealed class OstracizeMarkTests
{
    private static readonly ImmutableDictionary<string, string> Empty = ImmutableDictionary<string, string>.Empty;
    private const string MarkKey = "mark", AnyKey = "mark_exists", CrowdKey = "crowd";

    private static SimTriggerDefinition Mark => new()
    {
        Talent = "test",
        Key = MarkKey,
        On = "hit",
        Kind = "buff",
        Duration = 15,
        NoRenew = true,
        ResetOn = "target_death",
        LimitStat = "mark_limit",
        LimitBlocks = true,
        WhileKey = CrowdKey,
        EndsWithGate = true,
        AnyKey = AnyKey
    };

    private static TimedBuffState State(Func<int> living, bool hidden = false)
    {
        var state = new TimedBuffState([Mark], durations: new Dictionary<string, double> { ["mark_limit"] = 1 })
        {
            CountGate = (key, _) => key == CrowdKey ? living() >= 2 : null
        };
        if (hidden) { state.HiddenKeys = ImmutableHashSet.Create(StringComparer.Ordinal, MarkKey); }
        return state;
    }

    private static void Hit(TimedBuffState state, EnemyMarks marks, double time)
    {
        state.HoldEnemy(marks, time);
        state.Fire("hit", time);
    }

    private static bool Any(TimedBuffState state, double time) => state.Context(Empty, time).ContainsKey(AnyKey);

    [Fact]
    public void OneEnemyMarksNothing()
    {
        var state = State(() => 1);
        var a = new EnemyMarks();
        Hit(state, a, 0);
        Hit(state, a, 1);
        Assert.False(state.HoldsOn(a, MarkKey, 1));
        Assert.False(Any(state, 1));
        Assert.Equal(0, state.Measure(10).GetValueOrDefault(AnyKey)?.Seconds);
    }

    [Fact]
    public void WithoutTheFightsCountTheGateIsShut()
    {
        var state = new TimedBuffState([Mark], durations: new Dictionary<string, double> { ["mark_limit"] = 1 });
        var a = new EnemyMarks();
        Hit(state, a, 0);
        Assert.False(state.HoldsOn(a, MarkKey, 0.5));
    }

    [Fact]
    public void TheFirstHitMarksOneEnemyAndTheMarkShowsOnThePlayerWhoeverIsShot()
    {
        var state = State(() => 3);
        var (a, b) = (new EnemyMarks(), new EnemyMarks());
        Hit(state, a, 0);
        // Shooting another enemy marks nothing more, and a hit on the marked one doesn't renew it.
        Hit(state, b, 2);
        Hit(state, a, 4);
        Assert.Equal((true, false), (state.HoldsOn(a, MarkKey, 4), state.HoldsOn(b, MarkKey, 4)));
        state.HoldEnemy(b, 5);
        Assert.True(Any(state, 5));
        // The mark held elsewhere ends at 15 s, so the player's key does too, and the state says when.
        Assert.Equal(15, state.NextExpiry);
        Assert.False(Any(state, 15));
        // Then the next hit marks the enemy it lands on.
        Hit(state, b, 16);
        Assert.Equal((false, true), (state.HoldsOn(a, MarkKey, 16), state.HoldsOn(b, MarkKey, 16)));
        // On from 0 to 15 and from 16.
        Assert.Equal(19, state.Measure(20)[AnyKey].Seconds, 9);
    }

    [Fact]
    public void TheMarkEndsEverywhereWhenTheCountFails()
    {
        var living = 2;
        var state = State(() => living);
        var (a, b) = (new EnemyMarks(), new EnemyMarks());
        Hit(state, b, 1);
        Hit(state, a, 2);
        // a dies: the group is down to b, the marked one, and its mark goes at once.
        state.HoldEnemy(a, 6);
        state.Fire("target_death", 6);
        living = 1;
        state.EndShut(6);
        Assert.False(state.HoldsOn(b, MarkKey, 6));
        Assert.False(Any(state, 6));
        // Nor is it gained again with one enemy left.
        Hit(state, b, 7);
        Assert.False(state.HoldsOn(b, MarkKey, 7));
        Assert.Equal(5, state.Measure(10)[AnyKey].Seconds, 9);
    }

    [Fact]
    public void TheMarkEndsOnTheEnemyHeldToo()
    {
        var living = 2;
        var state = State(() => living);
        var a = new EnemyMarks();
        Hit(state, a, 1);
        living = 1;
        state.EndShut(3);
        Assert.False(state.HoldsOnHeld(MarkKey, 3));
        Assert.Equal(2, state.Measure(10)[MarkKey].Seconds, 9);
        Assert.Equal(2, state.Measure(10)[AnyKey].Seconds, 9);
        // While the count holds, nothing ends.
        var kept = State(() => 2);
        Hit(kept, a = new EnemyMarks(), 1);
        kept.EndShut(3);
        Assert.True(kept.HoldsOnHeld(MarkKey, 3));
    }

    [Fact]
    public void AHiddenMarkIsReadOnlyByTheMarkedEnemysFire()
    {
        // Ostracize's x7: the mark's key stays off in the player's state and on another enemy's read, but the marked enemy's own fire has it.
        var state = State(() => 3, hidden: true);
        var (a, b) = (new EnemyMarks(), new EnemyMarks());
        Hit(state, a, 0);
        state.HoldEnemy(b, 1);
        var player = state.Context(Empty, 1);
        Assert.False(player.ContainsKey(MarkKey));
        Assert.True(player.ContainsKey(AnyKey));
        Assert.False(state.OnEnemy(player, a, 1).ContainsKey(MarkKey));
        Assert.True(state.Firing(player, a, 1).ContainsKey(MarkKey));
        Assert.False(state.Firing(player, b, 1).ContainsKey(MarkKey));
        // The enemy held now reads its own.
        state.HoldEnemy(a, 2);
        Assert.True(state.Firing(state.Context(Empty, 2), a, 2).ContainsKey(MarkKey));
    }

    [Fact]
    public void AnAnyKeyCantBeARulesOwnKey()
    {
        var error = Assert.Throws<SimulationException>(() => new TimedBuffState([Mark, new SimTriggerDefinition { Talent = "test", Key = AnyKey, On = "hit", Kind = "buff", Duration = 1 }],
            durations: new Dictionary<string, double> { ["mark_limit"] = 1 }));
        Assert.Equal("trigger-key-conflict", error.Code);
    }
}
