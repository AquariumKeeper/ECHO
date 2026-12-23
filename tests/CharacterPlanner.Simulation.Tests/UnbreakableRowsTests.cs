using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Unbreakable and Perfect Unbreakable, from r264.candidate.1 (R264, ADR 0073): the ready rules gain on depletion_repair, so the repair
/// also lands as its cooldown ends with armor still at 0. The fights reproduce ShadeTech's figures: the Police M4 with its fixed cores and
/// a chest with its armor core, nothing else, 100 fights of 120 s under enemy fire, random, seed 1, driven, target 1 at Normal.
/// </summary>
public sealed class UnbreakableRowsTests : FightTests
{
    private static BuildSnapshot R264Build(string chest, string talent) =>
        BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_police_m4")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21))
            .WithEquipment("chest", chest).WithAttributeRoll("chest", "core_1", new AttributeRoll("armor_gear_core", 170000))
            .WithTalentSelection("chest", "talent", talent);

    [Fact]
    public void TheCommittedPackCarriesR264sRows()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal([("gear_talent_unbreakable", 60d), ("gear_talent_perfect_unbreakable", 55d)], pack.Simulation.Triggers
            .Where(rule => rule.Key == "unbreakable_ready").Select(rule => (rule.Talent, rule.Duration)));
        Assert.All(pack.Simulation.Triggers.Where(rule => rule.Key == "unbreakable_ready"), rule => Assert.Equal(("ready", "depletion_repair"), (rule.Kind, rule.On)));
        Assert.All(new[] { "gear_talent_unbreakable", "gear_talent_perfect_unbreakable" },
            id => Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == id).Coverage!.Status));
    }

    [Theory]
    [InlineData("chest_n_5_11_tactical_chest", "gear_talent_unbreakable", "10", 173531.60, 430008, 2.09, 0.65, 68.19)]
    [InlineData("chest_zero_f_s", "gear_talent_perfect_unbreakable", "10", 188265.31, 541200, 2.3, 0.46, 74.03)]
    [InlineData("chest_n_5_11_tactical_chest", "gear_talent_unbreakable", "5", 212795.33, 398848, 1.41, 0, 42.78)]
    [InlineData("chest_zero_f_s", "gear_talent_perfect_unbreakable", "5", 212795.33, 426400, 1.34, 0, 42.78)]
    public void UnbreakableRepairsAtZeroArmorAsShadeTechFound(string chest, string talent, string hitRate, double total, double repaired,
        double breaks, double downed, double hits)
    {
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), R264Build(chest, talent),
            Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", hitRate),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 100, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true },
            cancellationToken: TestContext.Current.CancellationToken);
        var incoming = fight.Incoming!;
        Assert.Equal((total, repaired, breaks, downed, hits), (Math.Round(fight.TotalDps!.Mean, 2), Math.Round(incoming.ArmorRepaired, 0),
            Math.Round(incoming.ArmorBreaks, 2), Math.Round(incoming.DownedFraction, 2), Math.Round(incoming.Hits, 2)));
    }
}
