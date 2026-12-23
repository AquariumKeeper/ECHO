using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Vicious Cycle's healing cloud on the committed pack's rows (CATHARSIS_APEX_HANDOFF.md).</summary>
public sealed class CatharsisRowsTests : FightTests
{
    [Theory]
    // The enemy, its hit rate, how many at once 3 m apart, then total DPS, the share of fights ending in a down, and when.
    // Before the cloud: 67,035 and 24.4 s; 241,507 and 89.2 s; 79,232 and 26.1 s; 19,848 and 6.2 s; 39,338 and 13.9 s.
    [InlineData("4", "50", null, 316434, 0, null)]
    [InlineData("4", "25", null, 315662, 0, null)]
    [InlineData("6", "50", null, 359132, 0.01, 102.1)]
    [InlineData("4", "50", 3, 20292, 1, 6.6)]
    [InlineData("4", "25", 3, 61007, 1, 22.3)]
    public void ViciousCyclesCloudRepairsItsWearer(string target, string hitRate, int? enemies, double total, double downed, double? down)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_police_m4")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21))
            .WithEquipment("backpack", "backpack_gila_guard_backpack").WithEquipment("chest", "chest_gila_guard_chest")
            .WithEquipment("gloves", "gloves_gila_guard_gloves").WithEquipment("holster", "holster_gila_guard_holster")
            .WithEquipment("knees", "knees_gila_guard_kneepads").WithEquipment("mask", "mask_catharsis")
            .WithAttributeRoll("mask", "core_1", new AttributeRoll("armor_gear_core", 170000))
            .WithAttributeRoll("mask", "minor_1", new AttributeRoll("incoming_repairs_gear_minor", 0.2))
            .WithAttributeRoll("mask", "minor_2", new AttributeRoll("armor_regeneration_gear_minor", 4925))
            .WithTalentSelection("mask", "talent", "gear_talent_vicious_cycle");
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            Context.Add("weapon_slot", "primary_weapon").Add("enemy_target", target).Add("enemy_difficulty", "1").SetItem("enemy_hit_rate", hitRate),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = 100,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                EnemiesAtOnce = enemies,
                EnemySpacing = enemies is null ? null : 3
            }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((total, downed, down), (Math.Round(fight.TotalDps!.Mean), Math.Round(fight.Incoming!.DownedFraction, 2),
            fight.Incoming.TimeToDown is { } ended ? Math.Round(ended.Mean, 1) : null));
    }
}
