namespace CharacterPlanner.Simulation.Tests;

public sealed partial class IncomingDamageStateTests
{
    [Fact]
    public void RegenerationUsesElapsedTimeAndActualPoolUpdates()
    {
        var state = new IncomingDamageState(20, 5, 30);
        Assert.Equal(new IncomingRepair(0, 0), state.Regenerate(2, 1));
        state.Apply(15, 1);
        Assert.Equal(new IncomingRepair(3, 0), state.Regenerate(2, 2.5));
        state.Repair(2, 0, 2.5);
        Assert.Equal(new IncomingRepair(5, 0), state.Regenerate(double.MaxValue, 3));
        Assert.Equal(0, state.BonusArmor);
        Assert.Equal(new IncomingRepair(0, 0), state.Regenerate(2, 3));
        state.Apply(100, 4);
        Assert.Equal(new IncomingRepair(0, 0), state.Regenerate(2, 5));
    }

    [Fact]
    public void TheStatesBonusArmorAddsARiseAndCapsAFall()
    {
        // ADR 0020: 5 at the start, spent to 2, then the state gives 15: the rise of 10 joins what's left.
        var state = new IncomingDamageState(20, 5, 30);
        state.Apply(3, 1);
        Assert.Equal(10, state.FollowStateBonusArmor(15));
        Assert.Equal(12, state.BonusArmor);
        // A fall to 8 keeps no more than 8, a rise back to 15 adds 7, and 0 takes it all.
        Assert.Equal(0, state.FollowStateBonusArmor(8));
        Assert.Equal(8, state.BonusArmor);
        Assert.Equal(7, state.FollowStateBonusArmor(15));
        Assert.Equal(15, state.BonusArmor);
        Assert.Equal(0, state.FollowStateBonusArmor(0));
        Assert.Equal(0, state.BonusArmor);
        // A fall below what's left of a spent amount changes nothing: 10, spent to 4, then 6.
        state.FollowStateBonusArmor(10);
        state.Apply(6, 2);
        state.FollowStateBonusArmor(6);
        Assert.Equal(4, state.BonusArmor);
        // Spent before armor, after any timed grant.
        state.GrantBonusArmor(1, 2, 5);
        var hit = state.Apply(3, 3);
        Assert.Equal((3.0, 0.0), (hit.BonusArmorDamage, hit.ArmorDamage));
        Assert.Equal(2, state.BonusArmor);
        Assert.Throws<ArgumentOutOfRangeException>(() => state.FollowStateBonusArmor(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.FollowStateBonusArmor(double.NaN));
    }

    [Fact]
    public void AFallThatTakesSharesTakesTheDifference()
    {
        // ADR 0038: 10 from ten stacks, spent to 4; two lost stacks take 2, and two gained add 2, so nothing spent comes back.
        var state = new IncomingDamageState(20, 0, 30) { FallsTakeShares = true };
        state.FollowStateBonusArmor(10);
        state.Apply(6, 1);
        foreach (var (amount, left) in new[] { (8.0, 2.0), (10, 4), (7, 1), (5, 0), (6, 1), (0, 0), (10, 10), (8, 8) })
        {
            state.FollowStateBonusArmor(amount);
            Assert.Equal(left, state.BonusArmor, 9);
        }
    }

    [Fact]
    public void LastingBonusArmorIsSpentAfterGrantsAndBeforeTheStates()
    {
        // ADR 0021: Headache's bonus armor at full armor has no expiry.
        var state = new IncomingDamageState(20, 5, 30);
        Assert.Equal(4, state.AddLastingBonusArmor(4));
        state.GrantBonusArmor(2, 0, 10);
        Assert.Equal(11, state.BonusArmorAt(0.5));
        // A hit of 5: the grant's 2, then 3 of the lasting 4; the state's 5 untouched.
        Assert.Equal(5, state.Apply(5, 1).BonusArmorDamage);
        Assert.Equal(6, state.BonusArmor);
        Assert.Equal(6, state.BonusArmorAt(1000));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.AddLastingBonusArmor(-1));
    }

    [Fact]
    public void ADownedPlayerGainsNoStateBonusArmor()
    {
        var state = new IncomingDamageState(0, 0, 10);
        Assert.True(state.Apply(10, 1).Downed);
        Assert.Equal(0, state.FollowStateBonusArmor(20));
        Assert.Equal(0, state.BonusArmor);
    }

    [Fact]
    public void InvalidRegenerationLeavesClockAndPoolsUnchanged()
    {
        var state = new IncomingDamageState(20, 0, 30);
        state.Apply(10, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Regenerate(-1, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Regenerate(double.PositiveInfinity, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Regenerate(1, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Regenerate(1, 0));
        Assert.Equal(new IncomingRepair(1, 0), state.Regenerate(2, 1.5));
    }

    [Fact]
    public void RepairsClampToMissingPoolsWithoutGrantingBonusArmor()
    {
        var state = new IncomingDamageState(20, 5, 30);
        state.Apply(35, 1);
        Assert.Equal(new IncomingRepair(20, 10), state.Repair(100, 100, 2));
        Assert.Equal(0, state.BonusArmor);
        Assert.Equal(new IncomingRepair(0, 0), state.Repair(100, 100, 2));
        Assert.True(state.Apply(20, 3).ArmorBroken);
        Assert.Equal(1, state.FirstArmorBreak);
    }

    [Fact]
    public void DepletionRepairDoesNotAbsorbTheCurrentHitsOverflow()
    {
        var state = new IncomingDamageState(20, 0, 30);
        var hit = state.Apply(25, 1, 10);
        Assert.True(hit.ArmorBroken);
        Assert.Equal(10, hit.ArmorRepaired);
        Assert.Equal(5, hit.HealthDamage);
        Assert.Equal(10, state.Armor);
        Assert.Equal(25, state.Health);
        Assert.True(state.Apply(15, 2, 100).ArmorBroken);
        Assert.Equal(20, state.Armor);
        Assert.Equal(20, state.Health);
        Assert.Equal(1, state.FirstArmorBreak);
    }

    [Fact]
    public void ImmediateRecoveryCannotReviveADownedPlayer()
    {
        var state = new IncomingDamageState(20, 0, 5);
        var hit = state.Apply(100, 1, 20);
        Assert.True(hit.Downed);
        Assert.True(hit.ArmorBroken);
        // The depletion repair of the downing hit is not applied or reported.
        Assert.Equal(0, hit.ArmorRepaired);
        Assert.Equal(0, state.Armor);
        Assert.Equal(new IncomingRepair(0, 0), state.Repair(100, 100, 2));
        Assert.True(state.Downed);
        Assert.Equal(1, state.DownAt);
    }

    [Fact]
    public void InvalidRepairsDoNotMutatePoolsOrClock()
    {
        var state = new IncomingDamageState(20, 0, 30);
        state.Apply(5, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Repair(-1, 0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Repair(0, double.NaN, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Repair(5, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Apply(1, 2, double.PositiveInfinity));
        Assert.Equal(new IncomingRepair(3, 0), state.Repair(3, 2, 1.5));
        Assert.Equal(18, state.Armor);
    }
    [Fact]
    public void HitsSpendBonusArmorThenArmorThenHealthAndDiscardOverkill()
    {
        var state = new IncomingDamageState(100, 50, 100);
        Assert.Equal(new IncomingHit(40, 40, 0, 0, false, false), state.Apply(40, 0));
        Assert.Equal(new IncomingHit(60, 10, 50, 0, false, false), state.Apply(60, 1));
        Assert.Equal(new IncomingHit(70, 0, 50, 20, true, false), state.Apply(70, 2));
        Assert.Equal(2, state.FirstArmorBreak);
        Assert.Equal(new IncomingHit(80, 0, 0, 80, false, true), state.Apply(500, 3));
        Assert.True(state.Downed);
        Assert.Equal(3, state.DownAt);
        Assert.Equal(new IncomingHit(0, 0, 0, 0, false, false), state.Apply(10, 4));
        Assert.Equal(2, state.FirstArmorBreak);
        Assert.Equal(3, state.DownAt);
    }

    [Fact]
    public void ExactDepletionBreaksArmorAndZeroInitialArmorDoesNot()
    {
        var armored = new IncomingDamageState(20, 10, 30);
        Assert.Equal(new IncomingHit(30, 10, 20, 0, true, false), armored.Apply(30, 1));
        Assert.Equal(30, armored.Health);
        var unarmored = new IncomingDamageState(0, 10, 30);
        Assert.False(unarmored.Apply(40, 1).ArmorBroken);
        Assert.Null(unarmored.FirstArmorBreak);
        Assert.Equal(1, unarmored.DownAt);
    }

    [Fact]
    public void ZeroDamageChangesNoPoolsOrEvents()
    {
        var state = new IncomingDamageState(20, 10, 30);
        Assert.Equal(new IncomingHit(0, 0, 0, 0, false, false), state.Apply(0, 0));
        Assert.Equal(20, state.Armor);
        Assert.Equal(10, state.BonusArmor);
        Assert.Equal(30, state.Health);
        Assert.Null(state.FirstArmorBreak);
        Assert.Null(state.DownAt);
    }

    [Fact]
    public void InvalidHitsDoNotMutatePoolsOrAdvanceTheClock()
    {
        var state = new IncomingDamageState(20, 10, 30);
        state.Apply(5, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Apply(double.NaN, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Apply(-1, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Apply(5, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Apply(5, 0));
        Assert.Equal(5, state.BonusArmor);
        Assert.Equal(5, state.Apply(5, 1.5).DamageTaken);
        Assert.Equal(20, state.Armor);
    }

    [Theory]
    [InlineData(-1, 0, 1)]
    [InlineData(0, -1, 1)]
    [InlineData(0, 0, 0)]
    [InlineData(double.NaN, 0, 1)]
    [InlineData(0, double.PositiveInfinity, 1)]
    [InlineData(0, 0, double.PositiveInfinity)]
    public void InvalidInitialPoolsAreRefused(double armor, double bonus, double health) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new IncomingDamageState(armor, bonus, health));

    [Fact]
    public void LargeFinitePoolsDoNotRequireAnOverflowingCombinedTotal()
    {
        var state = new IncomingDamageState(double.MaxValue, double.MaxValue, double.MaxValue);
        Assert.Equal(double.MaxValue, state.Apply(double.MaxValue, 0).BonusArmorDamage);
        Assert.True(state.Apply(double.MaxValue, 1).ArmorBroken);
        Assert.True(state.Apply(double.MaxValue, 2).Downed);
        Assert.Equal(0, state.Health);
    }

    [Fact]
    public void TemporaryArmorIsSpentFirstSoonestToLapseFirstAndExpires()
    {
        var state = new IncomingDamageState(20, 5, 30);
        Assert.Equal(20, state.MaxArmor);
        Assert.Equal(10, state.GrantBonusArmor(10, 0, 10));
        Assert.Equal(4, state.GrantBonusArmor(4, 1, 5));
        Assert.Equal(19, state.BonusArmor);
        // Grants go first, the one lapsing at 5 before the one at 10; the static bonus never lapses, so it goes last.
        var hit = state.Apply(12, 2);
        Assert.Equal((12.0, 0.0), (hit.BonusArmorDamage, hit.ArmorDamage));
        Assert.Equal(7, state.BonusArmor);
        // A repair at 10 updates the pools, and the remaining grant (2) has lapsed: only the static 5 is left.
        state.Repair(0, 0, 10);
        Assert.Equal(5, state.BonusArmor);
        hit = state.Apply(6, 10);
        Assert.Equal((5.0, 1.0), (hit.BonusArmorDamage, hit.ArmorDamage));
        Assert.Equal(0, state.BonusArmor);
    }

    [Fact]
    public void TemporaryArmorNeedsALaterExpiryAndIsNotGrantedWhileDowned()
    {
        var state = new IncomingDamageState(20, 0, 30);
        Assert.Throws<SimulationException>(() => state.GrantBonusArmor(5, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.GrantBonusArmor(-1, 1, 2));
        state.Apply(100, 2);
        Assert.True(state.Downed);
        Assert.Equal(0, state.GrantBonusArmor(5, 2, 10));
        Assert.Equal(0, state.BonusArmor);
    }

    [Fact]
    public void ArmorKnowsWhenItLastFilled()
    {
        // ADR 0050: full from the start; a hit on bonus armor alone leaves it full since 0; one on armor empties the time; regeneration that
        // fills it between updates fills it when it got there (missing 4 at 2 a second from 1 s: at 3 s, read at 5 s); a repair fills it at
        // once.
        var state = new IncomingDamageState(20, 5, 30);
        Assert.Equal(0, state.FullSince);
        state.Apply(3, 0.5);
        Assert.Equal(0, state.FullSince);
        state.Apply(6, 1);
        Assert.Null(state.FullSince);
        state.Regenerate(2, 2);
        Assert.Null(state.FullSince);
        state.Regenerate(2, 5);
        Assert.Equal(3, state.FullSince);
        state.Apply(10, 6);
        state.Repair(10, 0, 7);
        Assert.Equal(7, state.FullSince);
        // A revive gives back a share: full only at all of it.
        state.Apply(100, 8);
        Assert.True(state.Downed);
        state.Revive(0.5, 9);
        Assert.Null(state.FullSince);
        state.Apply(100, 10);
        state.Revive(1, 11);
        Assert.Equal(11, state.FullSince);
    }

    [Fact]
    public void AnArmorPassComesAfterTheFillAndTheLastDamage()
    {
        // ADR 0050, every 0.5 s: full from the start with no damage, on from 0. Filled at 1.2 s: on from the pass at 1.5 s. A hit on bonus armor
        // alone at 2.1 s leaves armor full since 1.2 s, but takes the key off until the pass at 2.5 s; one at 3 s, on a pass, waits for 3.5 s.
        Assert.True(ArmorPass.On(0, null, 0.5, 0));
        Assert.False(ArmorPass.On(null, null, 0.5, 10));
        Assert.False(ArmorPass.On(1.2, 1, 0.5, 1.49));
        Assert.True(ArmorPass.On(1.2, 1, 0.5, 1.5));
        Assert.False(ArmorPass.On(1.2, 2.1, 0.5, 2.4));
        Assert.True(ArmorPass.On(1.2, 2.1, 0.5, 2.5));
        Assert.False(ArmorPass.On(1.2, 3, 0.5, 3.4));
        Assert.True(ArmorPass.On(1.2, 3, 0.5, 3.5));
    }
}
