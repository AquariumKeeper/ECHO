using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0048's pool (Dead Man's Hand): the count, the uncounted reset, the scripted hands, the cap, the spend and the one timer.</summary>
public sealed class CardPoolStateTests
{
    private static readonly SimPool Pool = new()
    {
        Talent = "talent",
        Key = "empowered",
        WeaponTags = ["rifle"],
        Count = 5,
        SkipAfterGrant = true,
        Max = 6,
        Duration = 60,
        Rolls = [new() { Weight = 0.33, Shots = "full_house" }, new() { Weight = 0.33, Shots = "four_kind" }, new() { Weight = 0.34, Shots = "aces" }]
    };

    // Full House 3, Four of a Kind 4, Aces & Eights 2; the draws given in order.
    private static CardPoolState State(params double[] draws)
    {
        var next = new Queue<double>(draws);
        return new(Pool, [(0.33, 3), (0.33, 4), (0.34, 2)], () => next.Dequeue());
    }

    [Fact]
    public void TheFirstRevealTakesFiveHitsAndEachLaterOneSix()
    {
        var state = State(0.1, 0.4, 0.9);
        for (var hit = 1; hit <= 4; hit++) { state.Hit(hit, headshot: false); }
        Assert.False(state.On(4.5));
        // The fifth reveals a Full House (0.1): three shots, the hit itself not raised (it was resolved with the pool empty).
        state.Hit(5, headshot: false);
        Assert.Equal(3, state.Shots);
        Assert.True(state.On(5.5));
        // The next three spend them; the first of them is the uncounted reset, so after them the count is 2.
        for (var hit = 6; hit <= 8; hit++) { state.Hit(hit, headshot: false); }
        Assert.Equal((0, 2), (state.Shots, state.Count));
        Assert.False(state.On(8.5));
        // Three more reach 5 at the 11th hit: six hits from the first reveal. Four of a Kind (0.4).
        state.Hit(9, headshot: false);
        state.Hit(10, headshot: false);
        Assert.Equal(0, state.Shots);
        state.Hit(11, headshot: false);
        Assert.Equal(4, state.Shots);
    }

    [Fact]
    public void AHeadshotCountsTwiceAndAtFourRevealsThenResets()
    {
        var state = State(0.9, 0.9);
        state.Hit(1, headshot: true);
        state.Hit(2, headshot: true);
        Assert.Equal(4, state.Count);
        // At four cards a headshot's first run reveals (Aces & Eights, 2 shots) and its second is the reset: the next hit counts the first card.
        state.Hit(3, headshot: true);
        Assert.Equal((2, 0), (state.Shots, state.Count));
        state.Hit(4, headshot: false);
        Assert.Equal((1, 1), (state.Shots, state.Count));
    }

    [Fact]
    public void ARevealingHitWithShotsLeftSpendsFirstAndTheCapHolds()
    {
        // Four of a Kind each time. Headshots make a reveal every three hits (the reset and five counts), each spending one.
        var state = State(0.4, 0.4, 0.4, 0.4);
        for (var hit = 1; hit <= 5; hit++) { state.Hit(hit, headshot: false); }
        Assert.Equal(4, state.Shots);
        // A headshot spends once and counts twice: the reset and one card.
        state.Hit(6, headshot: true);
        Assert.Equal((3, 1), (state.Shots, state.Count));
        state.Hit(7, headshot: true);
        // The 8th spends one (1 left) before its two counts bring the fifth card: 1 + 4.
        state.Hit(8, headshot: true);
        Assert.Equal((5, 0), (state.Shots, state.Count));
        for (var hit = 9; hit <= 11; hit++) { state.Hit(hit, headshot: true); }
        Assert.Equal(6, state.Shots);
        // 3 left at the next reveal, plus 4, would be 7: the cap keeps 6.
        for (var hit = 12; hit <= 14; hit++) { state.Hit(hit, headshot: true); }
        Assert.Equal(6, state.Shots);
    }

    [Fact]
    public void OneTimerRestartedByEachRevealEmptiesThePool()
    {
        var state = State(0.4, 0.9);
        for (var hit = 1; hit <= 5; hit++) { state.Hit(hit, headshot: false); }
        Assert.True(state.On(64.9));
        Assert.False(state.On(65));
        // The next hit, after the timer, spends nothing: the pool is gone.
        state.Hit(70, headshot: false);
        Assert.Equal(0, state.Shots);
        // The key was on from 5 s to 65 s.
        Assert.Equal(60, state.Seconds(70), 9);
        // A reveal 30 s into a pool, with shots left, restarts the timer for all of it: three headshots after the first reveal (4 shots) reveal
        // again with one left. Timers per grant would end the first's shots at 65 s.
        state = State(0.4, 0.4);
        for (var hit = 1; hit <= 5; hit++) { state.Hit(hit, headshot: false); }
        for (var hit = 30; hit <= 32; hit++) { state.Hit(hit, headshot: true); }
        Assert.Equal(5, state.Shots);
        Assert.True(state.On(65));
        Assert.True(state.On(91.9));
        Assert.False(state.On(92));
    }
}
