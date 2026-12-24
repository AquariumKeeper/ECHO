using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Apex Engine's loss and cooldown cut, and Payment in Kind's bleed, on the committed pack's rows (R279_HANDOFF.md's figures, from before R286's half of
/// explosive damage on Hunters, which these fights leave out).</summary>
public sealed class ApexPaymentRowsTests : FightTests
{
    private static DummyFightResult R279Fight(BuildSnapshot build, string target, bool enemyHits, bool skills) => DummyWeaponSimulator.RunAgainstTargets(WithoutTargetFactors(), build,
        (enemyHits ? Context : Context.Add("enemy_hit_rate", "0")).Add("weapon_slot", "primary_weapon").Add("enemy_target", target).Add("enemy_difficulty", "1"), new()
        {
            Duration = 120,
            Mode = SimulationMode.Random,
            Iterations = 100,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeSkills = skills,
            IncludeIncoming = true
        }, cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    // Before the loss and the cut: 855,555, 934,371, 963,995 and 908,983. R279's figures with the hive, 931,151 (106,838) and 1,042,328
    // (173,619), cut its cooldown while it was still out too (R286).
    [InlineData(777987, 0)]
    [InlineData(932889, 107660, "skill_leech_hive")]
    [InlineData(1038670, 170649, "skill_leech_hive", "skill_the_howl")]
    [InlineData(845279, 61838, "skill_explosive_seeker_mine")]
    public void ApexEnginesLossAndCutMoveItsBuildsByTheirSkills(double total, double skillDps, params string[] skills)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_acr")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21))
            .WithEquipment("chest", "chest_apogee_chest_plate").WithTalentSelection("chest", "talent", "gear_talent_veer_override")
            .WithEquipment("gloves", "gloves_pinnacle_gloves").WithEquipment("holster", "holster_acme_holster").WithEquipment("mask", "mask_zenith_mask");
        foreach (var (skill, index) in skills.Select((skill, index) => (skill, index))) { build = build.WithActiveSkillSelection($"skill_slot_{index + 1}", skill); }
        var fight = R279Fight(build, "6", enemyHits: false, skills: true);
        Assert.Equal((total, skillDps), (Math.Round(fight.TotalDps!.Mean), Math.Round(fight.SkillDps?.Total.Mean ?? 0)));
    }

    [Theory]
    // Before the bleed: 70,062 and 94,624, down at 17.6 and 18.7 s. The handoff's figures (59,799 and 78,886; 15.5 and 15.6 s; 116,947 and
    // 162,926) counted the stacks at the reload; these count them as the bleed goes on, as it asks.
    [InlineData("4", 58900, 15.3, 127450)]
    [InlineData("6", 77379, 15.3, 177502)]
    public void TheBackfiresBleedDownsItsPlayerSooner(string target, double total, double down, double bled)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_backfire").WithTalentSelection("primary_weapon", "talent", PaymentTalent)
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("smg_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("critical_hit_chance_weapon_core", 0.21))
            .WithModSelection("primary_weapon", "magazine", "weapon_mod_magazine_barbed_grip_magazine").WithModSelection("primary_weapon", "muzzle", "weapon_mod_muzzle_jagged_muzzle")
            .WithModSelection("primary_weapon", "optics", "weapon_mod_optics_quick_sight").WithModSelection("primary_weapon", "underbarrel", "weapon_mod_underbarrel_barbed_frame")
            .WithEquipment("backpack", "backpack_gila_guard_backpack").WithEquipment("chest", "chest_gila_guard_chest").WithEquipment("gloves", "gloves_gila_guard_gloves")
            .WithEquipment("holster", "holster_gila_guard_holster").WithEquipment("knees", "knees_gila_guard_kneepads").WithEquipment("mask", "mask_gila_guard_mask");
        var fight = R279Fight(build, target, enemyHits: true, skills: false);
        Assert.Equal((total, down, bled), (Math.Round(fight.TotalDps!.Mean), Math.Round(fight.Incoming!.TimeToDown!.Mean, 1), Math.Round(fight.Incoming.StatusDamageTaken!.Value)));
    }
}
