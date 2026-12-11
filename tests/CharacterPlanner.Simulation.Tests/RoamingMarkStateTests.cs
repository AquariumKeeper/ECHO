using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0061 stage 3c: Agonizing Bite's mark on its own. A search 0.2 s from the start marks a random one of two or more living enemies within the
/// near reach (another than the last marked), else the closest within the far reach; a bullet hit on it consumes it and starts 5 s of critical
/// hits after that shot; the search runs again as they end, or 0.2 s after a reload or the mark's death, or once the player is up again.
/// </summary>
public sealed class RoamingMarkStateTests
{
    private static readonly SimRoamingMark Row = new()
    {
        Talent = "test",
        Key = "marked",
        Factor = "factor",
        CritKey = "crits",
        Near = 20,
        Far = 50,
        CritSeconds = 5,
        SameDelay = 3,
        RemoveDelay = 0.2,
        Retry = 0.5
    };

    private static RoamingMarkState State(Func<double, IEnumerable<(int, double)>> candidates, Func<double>? roll = null) =>
        new(Row, roll ?? (() => 0)) { Candidates = candidates };

    private static RoamingMarkState Alone(double distance = 10) => State(_ => [(0, distance)]);

    [Fact]
    public void TheFirstSearchComesAfterTheRemovalDelay()
    {
        var state = Alone();
        state.Advance(0.19);
        Assert.Null(state.Marked);
        state.Advance(0.2);
        Assert.Equal(0, state.Marked);
    }

    [Fact]
    public void AHitOnTheMarkStartsTheCriticalHitsAfterItsShot()
    {
        var state = Alone();
        Assert.False(state.Consume(0, 0.1));
        Assert.True(state.Consume(0, 1));
        // The consuming shot is critical as the mark's hit, not as one of the run; the run covers the next 5 s, and its key with it.
        Assert.False(state.Crits(1));
        Assert.Empty(state.Context(ImmutableDictionary<string, string>.Empty, 1));
        Assert.True(state.Crits(1.01));
        Assert.True(state.Crits(5.99));
        Assert.False(state.Crits(6));
        // No mark while the run lasts.
        Assert.False(state.Consume(0, 2));
        var keys = state.Context(ImmutableDictionary<string, string>.Empty.Add("marked", "true"), 3);
        Assert.Equal(new[] { "crits" }, keys.Keys);
        Assert.Empty(state.Context(ImmutableDictionary<string, string>.Empty, 6));
    }

    [Fact]
    public void TheLastMarkedAloneIsMarkedAgainAfterAWait()
    {
        var state = Alone();
        Assert.True(state.Consume(0, 1));
        // The run ends at 6; the search finds only the enemy just marked, so it waits 3 s.
        state.Advance(8.99);
        Assert.Null(state.Marked);
        state.Advance(9);
        Assert.Equal(0, state.Marked);
    }

    [Fact]
    public void AReloadTakesTheMarkOff()
    {
        var state = Alone();
        state.Advance(0.2);
        Assert.Equal(0, state.Marked);
        state.Reload(1);
        Assert.Null(state.Marked);
        // 0.2 s later the search finds only the enemy just marked: the wait, then it again (3.2 s in all).
        state.Advance(1.2);
        Assert.Null(state.Marked);
        state.Advance(4.19);
        Assert.Null(state.Marked);
        state.Advance(4.2);
        Assert.Equal(0, state.Marked);
        // A reload while the run lasts changes nothing.
        Assert.True(state.Consume(0, 5));
        state.Reload(6);
        Assert.True(state.Crits(7));
        state.Advance(10);
        Assert.Null(state.Marked);
    }

    [Fact]
    public void TheClosestSkipsTheLastMarkedWhileAnotherIsInReach()
    {
        // One near, another in the far reach: the near one, then the far one, then the near one again; never a wait.
        var state = State(_ => [(0, 15), (1, 30), (2, 60)]);
        state.Advance(0.2);
        Assert.Equal(0, state.Marked);
        state.Reload(1);
        state.Advance(1.2);
        Assert.Equal(1, state.Marked);
        state.Reload(2);
        state.Advance(2.2);
        Assert.Equal(0, state.Marked);
    }

    [Fact]
    public void AfterTheWaitAnotherInReachStillComesFirst()
    {
        // The last marked alone waits 3 s; if another has come into reach by then, the mark goes to it.
        var living = new List<(int, double)> { (0, 10) };
        var state = State(_ => living);
        Assert.True(state.Consume(0, 1));
        state.Advance(6);
        living = [(0, 10), (1, 12)];
        state.Advance(9);
        Assert.Equal(1, state.Marked);
    }

    [Fact]
    public void SettlingRunsOnlyTheSearchesBefore()
    {
        // An arrival at 0.7 settles the searches due before it against nobody (0.2), and leaves the one due at it (0.7) to see the arrival.
        var living = new List<(int, double)>();
        var state = State(_ => living);
        state.Settle(0.7);
        Assert.Null(state.Marked);
        living = [(3, 10)];
        state.Advance(0.69);
        Assert.Null(state.Marked);
        state.Advance(0.7);
        Assert.Equal(3, state.Marked);
    }

    [Fact]
    public void TwoOrMoreNearGiveARandomPickNeverTheLastTwiceRunning()
    {
        var rolls = new Queue<double>([0, 0.99]);
        var state = State(_ => [(0, 5), (1, 10), (2, 15)], () => rolls.Dequeue());
        state.Advance(0.2);
        Assert.Equal(0, state.Marked);
        Assert.True(state.Consume(0, 1));
        // At 6: the pick is among the other two: 0.99 of them is 2.
        state.Advance(6);
        Assert.Equal(2, state.Marked);
        Assert.Empty(rolls);
    }

    [Fact]
    public void OneNearGivesTheClosestInTheFarReach()
    {
        var state = State(_ => [(0, 45), (1, 30), (2, 60)]);
        state.Advance(0.2);
        Assert.Equal(1, state.Marked);
        var one = State(_ => [(0, 25), (1, 10)]);
        one.Advance(0.2);
        Assert.Equal(1, one.Marked);
    }

    [Fact]
    public void NobodyInReachRetries()
    {
        var distance = 60d;
        var state = State(_ => [(0, distance)]);
        state.Advance(0.2);
        Assert.Null(state.Marked);
        distance = 40;
        state.Advance(0.69);
        Assert.Null(state.Marked);
        state.Advance(0.7);
        Assert.Equal(0, state.Marked);
        // Nobody living: the same.
        var empty = State(_ => []);
        empty.Advance(10);
        Assert.Null(empty.Marked);
    }

    [Fact]
    public void TheMarksDeathTakesItOffAndAnothersDoesnt()
    {
        var living = new List<(int, double)> { (0, 10), (1, 40) };
        var state = State(_ => living);
        state.Advance(0.2);
        Assert.Equal(0, state.Marked);
        state.Died(1, 1);
        Assert.Equal(0, state.Marked);
        living = [(1, 40), (2, 30)];
        state.Died(0, 2);
        Assert.Null(state.Marked);
        state.Advance(2.2);
        Assert.Equal(2, state.Marked);
        // Killed by the consuming hit: the run goes on.
        Assert.True(state.Consume(2, 3));
        state.Died(2, 3);
        Assert.True(state.Crits(4));
    }

    [Fact]
    public void ADownTakesTheMarkOffUntilUp()
    {
        var living = new List<(int, double)> { (0, 10) };
        var state = State(_ => living);
        state.Advance(0.2);
        state.Down(1);
        Assert.Null(state.Marked);
        state.Advance(20);
        Assert.Null(state.Marked);
        living = [(1, 10)];
        state.Up(20);
        Assert.Equal(1, state.Marked);
        // Down during the run: the search waits for its end, once up.
        Assert.True(state.Consume(1, 21));
        state.Down(22);
        state.Up(23);
        state.Advance(25.9);
        Assert.Null(state.Marked);
        living = [(0, 10)];
        state.Advance(26);
        Assert.Equal(0, state.Marked);
    }

    [Fact]
    public void AnEarlierTimeCountsAsNow()
    {
        // A rotation books its reload at the reload's start, which can come before the last time the state saw.
        var state = Alone();
        state.Advance(0.5);
        state.Reload(0.3);
        Assert.Null(state.Marked);
        state.Advance(0.69);
        Assert.Null(state.Marked);
        state.Advance(3.7);
        Assert.Equal(0, state.Marked);
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Advance(double.NaN));
    }

    [Fact]
    public void SecondsCountTheMarkAndTheRunToTheEnd()
    {
        var state = Alone();
        Assert.True(state.Consume(0, 1));
        Assert.Equal((0.8, 2), state.Seconds(3), new SecondsComparer());
        // A mark still on at the end counts up to it.
        state.Advance(9.5);
        Assert.Equal((1.3, 5), state.Seconds(9.5), new SecondsComparer());
        // The searches due by the end run first: the mark from 9 counts to 30.
        var later = Alone();
        Assert.True(later.Consume(0, 1));
        Assert.Equal((21.8, 5), later.Seconds(30), new SecondsComparer());
    }

    private sealed class SecondsComparer : IEqualityComparer<(double, double)>
    {
        public bool Equals((double, double) x, (double, double) y) => Math.Abs(x.Item1 - y.Item1) < 1e-9 && Math.Abs(x.Item2 - y.Item2) < 1e-9;
        public int GetHashCode((double, double) obj) => 0;
    }
}
