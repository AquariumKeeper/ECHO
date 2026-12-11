using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0063's rows, from r236.candidate.1 (R236): the enemy profiles' tiers, High Priority Target's key on the highest present and Weakest
/// Link's on the lowest. The fights reproduce ShadeTech's figures (random mode, seed 1, one iteration, 60 s, at Normal, every shot hitting, no
/// headshots), on builds as the CLI makes them: the Shroud, or the ACR and the Overdogs gloves, whose own roll is 6% critical hit chance, and
/// 5.11 Tactical in the gear slots left. Where several enemies fight at once their fire never hits.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private static BuildSnapshot R236Build(string talent) => talent == TopTalent
        ? R227Build("primary_weapon_shroud")
        : R227Build("primary_weapon_acr", "gloves_overdogs");

    private static DummyFightResult R236Fight(BuildSnapshot build, int[] sequence, int enemies = 1, ulong seed = 1, DummyFightOptions? options = null, int difficulty = 1, string setting = "")
    {
        var context = Context.Add("enemy_target", sequence[0].ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Add("enemy_difficulty", difficulty.ToString(System.Globalization.CultureInfo.InvariantCulture)).Add("enemy_hit_rate", "0")
            .Add("practical_hit_rate", "100").Add("practical_headshot_share", "0").Add(TopKey, setting).Add(BottomKey, setting);
        var fight = (options ?? new() { Duration = 60 }) with
        {
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = seed,
            DriveSimpleBuffs = true,
            TargetSequence = [.. sequence],
            CaptureFirstFightEvents = true
        };
        if (enemies > 1) { fight = fight with { IncludeIncoming = true, EnemiesAtOnce = enemies, FocusSeconds = 1 }; }
        return DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, context, fight, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TheCommittedPackCarriesR236sRows()
    {
        var pack = CommittedPack().Pack;
        static string Shares(SimTargetTier row) => string.Join(' ', row.Tiers.Select(share => FormattableString.Invariant($"{share.Tier}:{share.Share}")));
        var tiers = pack.Simulation.TargetTiers.ToDictionary(row => row.Profile, Shares);
        Assert.Equal(Enumerable.Range(1, 20), tiers.Keys.Order());
        Assert.All([1, 2, 7, 8, 16, 19], profile => Assert.Equal("3:1", tiers[profile]));
        Assert.All([5, 6, 10, 11, 12, 13, 14, 15, 17, 18, 20], profile => Assert.Equal("1:1", tiers[profile]));
        Assert.Equal(("1:0.2065 2:0.1196 3:0.6739", "1:0.4583 2:0.4583 3:0.0833", "1:0.3323 2:0.1553 3:0.5124"), (tiers[3], tiers[4], tiers[9]));
        Assert.Equal([(TopTalent, TopKey, SimTierKey.Highest), (BottomTalent, BottomKey, SimTierKey.Lowest)], pack.Simulation.TierKeys.Select(row => (row.Talent, row.Key, row.Pick)));
        Assert.Contains((BottomKey, BottomStat), pack.Simulation.TakenFactors.Select(row => (row.Key, row.Stat)));
        // High Priority Target raises bullets alone; Weakest Link's weapon modifier stands in static results, its factor in fights.
        var (top, bottom) = (pack.Talents.Single(talent => talent.ID == TopTalent), pack.Talents.Single(talent => talent.ID == BottomTalent));
        Assert.Equal("projectile_weapon_damage_multiplier", Assert.Single(top.Modifiers).Stat);
        Assert.Equal([("weapon_damage_multiplier", "static"), (BottomStat, "")], bottom.Modifiers.Select(modifier => (modifier.Stat, modifier.RequiresContext!.GetValueOrDefault("fight_context", ""))));
        Assert.Equal(("partial", "partial"), (top.Coverage!.Status, bottom.Coverage!.Status));
    }

    // R236's table: the weapon DPS and kills.
    [Theory]
    [InlineData(TopTalent, 0, 729380, 0)]
    [InlineData(TopTalent, 1, 566384, 16)]
    [InlineData(TopTalent, 2, 318725, 9)]
    [InlineData(BottomTalent, 0, 662937, 0)]
    [InlineData(BottomTalent, 1, 541754, 15)]
    [InlineData(BottomTalent, 2, 352276, 10)]
    public void TheTierKeysFightsReproduceR236(string talent, int enemies, double dps, double kills)
    {
        // The dummy (0), profiles 5 (Tier 1) and 1 (Tier 3) in turn, one at a time or two at once.
        var build = R236Build(talent);
        var result = enemies > 0 ? R236Fight(build, [5, 1], enemies)
            : DummyWeaponSimulator.Run(CommittedPack(), build, Context.Add("enemy_target", "5").Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0"),
                new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((dps, kills), (Math.Round(result.WeaponDps.Mean), result.Kills));
    }

    [Fact]
    public void HighPriorityTargetRaisesOnlyTheShotsAtTheTierOneEnemy()
    {
        // R236: of 28 shots at profiles 5 and 1 at once, the 14 at the bonus's full amount are the Tier 1's and the 5 plain the Tier 3's. The
        // other nine kill: four cut to what three bonus shots leave the Tier 1, five to what one plain shot leaves the Tier 3.
        var shots = ShotsOf(R236Fight(R236Build(TopTalent), [5, 1], 2)).Select(amount => Math.Round(amount)).ToArray();
        Assert.Equal((28, 14, 5, 4, 5), (shots.Length, shots.Count(amount => amount == 1067385), shots.Count(amount => amount == 474393),
            shots.Count(amount => amount == 381406), shots.Count(amount => amount == 56505)));
    }

    [Fact]
    public void WeakestLinkRaisesSkillDamageToo()
    {
        // R236: an Assault Turret's tick on one enemy of profile 6 at Master takes x1.3 with the gloves: 8,848 to 11,503. The setting doesn't stand.
        var build = R236Build(BottomTalent).WithActiveSkillSelection("skill_slot_1", "skill_assault_turret");
        DummyFightOptions options = new() { Duration = 20, IncludeSkills = true, IncludeIncoming = true };
        var result = R236Fight(build, [6], options: options, difficulty: 4);
        Assert.Equal(0, result.Kills);
        Assert.Equal(679775, Math.Round(result.WeaponDps.Mean));
        var ticks = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillTick).ToArray();
        var full = ticks.Where(e => e.Damage > 1e-6).ToArray();
        Assert.NotEmpty(full);
        Assert.All(full, e => Assert.Equal(11503, Math.Round(e.Damage)));
        // The rest are slivers: a batch no longer than a rounding error, at the moment another lands.
        Assert.All(ticks.Where(e => e.Damage <= 1e-6), e => Assert.Contains(full, other => Math.Abs(other.Time - e.Time) < 1e-9));
        Assert.Equal(result.WeaponDps.Mean, R236Fight(build, [6], options: options, difficulty: 4, setting: "true").WeaponDps.Mean);
    }

    // R236's draws: three at once, every enemy of one mixed profile.
    [Theory]
    [InlineData(3, 1, 366263, 27)]
    [InlineData(3, 2, 366263, 27)]
    [InlineData(3, 3, 345084, 26)]
    [InlineData(9, 1, 385455, 2)]
    [InlineData(9, 2, 316272, 2)]
    [InlineData(9, 3, 312319, 2)]
    public void AMixedProfilesDrawsReproduceR236(int profile, int seed, double dps, double kills)
    {
        var result = R236Fight(R236Build(TopTalent), [profile], 3, (ulong)seed);
        Assert.Equal((dps, kills), (Math.Round(result.WeaponDps.Mean), result.Kills));
    }
}
