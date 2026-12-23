using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static double[] ShotsOf(DummyFightResult result) => [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage)];
}

/// <summary>
/// ADR 0065's rows, from r235.candidate.1 (R235, adopted with r236.candidate.1): a critical hit's chance to give Boomerang's round back and
/// raise the next shot. The fights reproduce ShadeTech's figures (random mode, 60 s, no enemy fire, every shot hitting, no headshots; the
/// dummy, or an Elite one at a time, at Normal), on builds as the CLI makes them: 5.11 Tactical in the six gear slots, and for 30% critical
/// hit chance a 6% roll on the mask, chest, gloves, holster and kneepads.
/// </summary>
public sealed class BoomerangRowsTests : FightTests
{
    private const string BoomerangKey = "boomerang_bonus_shot", M16 = "primary_weapon_m16a2", Virginian = "primary_weapon_the_virginian";

    private static BuildSnapshot R235Build(string weapon, bool crits, params string[] others)
    {
        var build = R227Build([weapon, .. others]);
        if (weapon == M16) { build = build.WithTalentSelection("primary_weapon", "talent", "weapon_talent_boomerang"); }
        return crits ? new[] { "mask", "chest", "gloves", "holster", "knees" }.Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "minor_1", new("critical_hit_chance_gear_minor", 0.06))) : build;
    }

    private static DummyFightResult R235Fight(BuildSnapshot build, bool targets = false, int iterations = 1, ulong seed = 1, DummyFightOptions? options = null, string setting = "")
    {
        var context = Context.Add("enemy_target", "5").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100")
            .Add("practical_headshot_share", "0").Add(BoomerangKey, setting);
        var fight = (options ?? new()) with { Duration = 60, Mode = SimulationMode.Random, Iterations = iterations, Seed = seed, DriveSimpleBuffs = true, CaptureFirstFightEvents = true };
        return targets ? DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, context, fight, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(CommittedPack(), build, context, fight, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TheCommittedPackCarriesR235sRows()
    {
        var pack = CommittedPack().Pack;
        string[] talents = ["weapon_talent_boomerang", "weapon_talent_perfect_boomerang"];
        Assert.Equal(
        [
            "weapon_talent_boomerang boomerang_bonus_shot crit buff 0.5 consume:shot reset:reload,swap grant:magazine_round 1",
            "weapon_talent_perfect_boomerang boomerang_bonus_shot crit buff 0.75 consume:shot reset:reload,swap grant:magazine_round 1",
        ],
            pack.Simulation.Triggers.Where(rule => talents.Contains(rule.Talent)).Select(rule => FormattableString.Invariant(
                $"{rule.Talent} {rule.Key} {rule.On} {rule.Kind} {rule.Chance} consume:{rule.ConsumeOn} reset:{rule.ResetOn},{rule.AlsoResetOn} grant:{rule.Grant} {rule.GrantAmount}"))
                .Order(StringComparer.Ordinal));
        // The averages stand in static results only, the bonus shot's multiplier in fights only.
        foreach (var id in talents)
        {
            var talent = pack.Talents.Single(candidate => candidate.ID == id);
            Assert.Equal("partial", talent.Coverage!.Status);
            Assert.Equal([("practical_rounds_returned_per_shot", "static"), ("practical_shot_damage_bonus", "static"), ("projectile_weapon_damage_multiplier", "fight")],
                talent.Modifiers.Select(modifier => (modifier.Stat, modifier.RequiresContext!["fight_context"])));
        }
    }

    // R235's table: 200 fights, the mean of each.
    [Theory]
    [InlineData(M16, false, false, 553575, 270, 8, 0, 0)]
    [InlineData(M16, false, true, 718737, 281.0, 7.75, 0, 6.30)]
    [InlineData(M16, true, false, 537534, 270, 8, 9, 0)]
    [InlineData(M16, true, true, 611901, 244.2, 6.52, 9.78, 7.16)]
    [InlineData(Virginian, false, false, 445037, 60, 7, 0, 0)]
    [InlineData(Virginian, false, true, 635732, 66.1, 6.08, 0, 8.48)]
    [InlineData(Virginian, true, false, 373191, 56, 7, 6, 0)]
    [InlineData(Virginian, true, true, 559921, 62.4, 5.86, 8.94, 9.02)]
    public void BoomerangsFightsReproduceR235(string weapon, bool targets, bool crits, double dps, double shots, double reloads, double kills, double waiting)
    {
        var result = R235Fight(R235Build(weapon, crits), targets, iterations: 200);
        Assert.Equal((dps, shots, reloads, kills, waiting), (Math.Round(result.WeaponDps.Mean), Math.Round(result.ShotsFired, 1), Math.Round(result.Reloads, 2),
            Math.Round(result.Kills, 2), Math.Round(result.TimedTriggerUptime[BoomerangKey].Seconds, 2)));
    }

    [Theory]
    [InlineData(M16, 1.4, 798, 401)]
    [InlineData(Virginian, 1.5, 192, 140)]
    public void TheShareOfCritsThatReturnReproducesR235(string weapon, double bonus, int expectedCrits, int expectedBonuses)
    {
        // Over seeds 1 to 10 on the dummy: a shot at the bonus times its body or critical damage is a bonus shot. The setting doesn't stand.
        var build = R235Build(weapon, crits: true);
        var (crits, bonuses) = (0, 0);
        var body = ShotsOf(R235Fight(R235Build(weapon, crits: false)))[0];
        var critical = double.NaN;
        for (var seed = 1UL; seed <= 10; seed++)
        {
            var shots = ShotsOf(R235Fight(build, seed: seed));
            if (seed == 1) { Assert.Equal(shots, ShotsOf(R235Fight(build, seed: seed, setting: "true"))); }
            // The first shot that isn't a body shot is a critical hit without the bonus, which only a critical hit before it turns on.
            if (double.IsNaN(critical)) { critical = shots.First(amount => Math.Abs(amount / body - 1) > 1e-9); }
            foreach (var amount in shots)
            {
                var kind = new[] { body, critical, body * bonus, critical * bonus }.ToList().FindIndex(known => Math.Abs(amount / known - 1) < 1e-9);
                Assert.NotEqual(-1, kind);
                if (kind is 1 or 3) { crits++; }
                if (kind >= 2) { bonuses++; }
            }
        }
        Assert.Equal((expectedCrits, expectedBonuses), (crits, bonuses));
    }

    [Fact]
    public void ACritOnTheLastRoundPutsOffTheReload()
    {
        // R235: The Virginian, seed 8. The first magazine's eighth and last round is a critical hit at 4.2 s; its return fires a ninth, with
        // the bonus, before the reload starts at 5.4 s.
        var events = R235Fight(R235Build(Virginian, crits: true), seed: 8).FirstFightEvents;
        var reload = events.First(e => e.Kind == DummyEventKind.ReloadStarted).Time;
        Assert.Equal(5.4, reload, 2);
        var shots = events.Where(e => e.Kind == DummyEventKind.Shot && e.Time <= reload).ToArray();
        Assert.Equal(9, shots.Length);
        Assert.Equal((4.2, 707608d), (Math.Round(shots[7].Time, 2), Math.Round(shots[7].Damage)));
        Assert.Equal((4.8, 667555d), (Math.Round(shots[8].Time, 2), Math.Round(shots[8].Damage)));
    }
}
