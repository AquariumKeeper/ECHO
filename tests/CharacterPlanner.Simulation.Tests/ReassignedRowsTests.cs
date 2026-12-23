using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Reassigned and Perfect Reassigned, from r262.candidate.1 (R262, ADR 0072): a kill grants 1 round of a random special ammo to the
/// sidearm. The fights reproduce ShadeTech's figures: the Police M4 and the M1911 with only their fixed cores (as the CLI's equipment step sets them), swapping to the sidearm when empty
/// (1 s a swap), a chest and nothing else, 100 fights of 120 s, random mode, seed 1, driven, target 3 at Normal.
/// </summary>
public sealed class ReassignedRowsTests : FightTests
{
    private static BuildSnapshot R262Build(string chest, string talent)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_police_m4")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21))
            .WithEquipment("sidearm", "sidearm_m1911").WithAttributeRoll("sidearm", "core_1", new AttributeRoll("pistol_damage_weapon_core", 0.15))
            .WithEquipment("chest", chest);
        return build.WithTalentSelection("chest", "talent", talent);
    }

    private static DummyFightResult R262Fight(BuildSnapshot build, bool rotation = true, int iterations = 100) =>
        DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Context.Add("enemy_target", "3").Add("enemy_difficulty", "1"),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = true,
                Rotation = rotation ? new("sidearm") : null
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void TheCommittedPackCarriesR262sRows()
    {
        var pack = CommittedPack().Pack;
        var grants = pack.Simulation.Triggers.Where(rule => rule.Kind == "rounds" && rule.Talent.EndsWith("reassigned", StringComparison.Ordinal)).ToArray();
        Assert.Equal([("gear_talent_reassigned", "reassigned_incendiary_rounds", 15d), ("gear_talent_perfect_reassigned", "reassigned_incendiary_rounds", 8d),
            ("gear_talent_perfect_reassigned", "reassigned_high_velocity_rounds", 8d)], grants.Select(rule => (rule.Talent, rule.Key, rule.Every)));
        Assert.All(grants, rule => Assert.Equal((1L, "sidearm", "kill"), (rule.GrantRounds, rule.ToSlot, rule.On)));
        Assert.Equal("120 * status_tick_skill_curve * (1 + explosive_damage)", pack.Stats.Single(stat => stat.ID == "reassigned_explosive_round_damage").Formula);
        Assert.All(new[] { "gear_talent_reassigned", "gear_talent_perfect_reassigned" },
            id => Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == id).Coverage!.Status));
    }

    [Theory]
    [InlineData("chest_n_5_11_tactical_chest", "", 198281.5, 0, 0, 29.53, 390.97)]
    [InlineData("chest_n_5_11_tactical_chest", "gear_talent_reassigned", 206735.6, 895.8, 3975.6, 30.78, 413.42)]
    [InlineData("chest_imminence_armaments_chest", "", 205022.8, 0, 0, 30.62, 385.55)]
    [InlineData("chest_imminence_armaments_chest", "gear_talent_reassigned", 212835.4, 861.2, 3470.5, 31.68, 406.31)]
    [InlineData("chest_trick_shot", "gear_talent_perfect_reassigned", 232056.1, 3213.1, 9433.0, 34.63, 432.66)]
    public void ReassignedGrantsSidearmRoundsAsShadeTechFound(string chest, string talent, double total, double talentDps, double status, double kills, double shots)
    {
        var fight = R262Fight(R262Build(chest, talent));
        Assert.Equal((total, talentDps, status, kills, shots), (Math.Round(fight.TotalDps!.Mean, 1), Math.Round(fight.TalentDps?.Mean ?? 0, 1),
            Math.Round(fight.StatusDps?.Mean ?? 0, 1), Math.Round(fight.Kills, 2), Math.Round(fight.ShotsFired, 2)));
    }

    [Fact]
    public void WithoutTheRotationTheRoundsGoUnusedAsShadeTechFound()
    {
        var fight = R262Fight(R262Build("chest_n_5_11_tactical_chest", "gear_talent_reassigned"), rotation: false, iterations: 1);
        Assert.Equal((255196.0, 38d), (Math.Round(fight.TotalDps!.Mean, 1), fight.Kills));
        Assert.Contains(fight.Limitations, note => note == "Reassigned grants 1 round of reassigned_incendiary_rounds, reassigned_explosive_rounds or " +
            "reassigned_taser_rounds, picked at random, at each kill, at most every 15 s to the Sidearm weapon, whatever is in hand. This fight never holds that " +
            "weapon, so they go unused: a weapon rotation with it fires them");
    }
}
