using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0038: Heartstopper's stacks for each pellet, on the committed pack's rows (SCORPIO_EAGLE_HANDOFF.md).</summary>
public sealed class HeartstopperRowsTests : FightTests
{
    [Theory]
    // Total DPS, mean stacks and kills. With a stack for each shot, the M870 against the elite had 476,390.50, 0.39 and 6.20; the others were the same.
    [InlineData("primary_weapon_m870_express", "6", 652386.83, 45.19, 8.94)]
    [InlineData("primary_weapon_m870_express", "1", 282444.59, 0.07, 63.76)]
    [InlineData("primary_weapon_police_m4", "6", 526951.75, 47.06, 7.02)]
    [InlineData("primary_weapon_police_m4", "1", 251950.21, 23.03, 56.70)]
    public void HeartstopperGainsAStackForEachPellet(string weapon, string target, double total, double stacks, double kills)
    {
        var shotgun = weapon == "primary_weapon_m870_express";
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", weapon)
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll(shotgun ? "shotgun_damage_weapon_core" : "assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", shotgun ? new AttributeRoll("damage_to_armor_weapon_core", 0.12) : new AttributeRoll("health_damage_weapon_core", 0.21))
            .WithEquipment("gloves", "gloves_heartbreaker_gloves").WithEquipment("holster", "holster_heartbreaker_holster")
            .WithEquipment("knees", "knees_heartbreaker_kneepads").WithEquipment("mask", "mask_heartbreaker_mask");
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            Context.Add("weapon_slot", "primary_weapon").Add("enemy_target", target).Add("enemy_difficulty", "1"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 100, Seed = 1, DriveSimpleBuffs = true },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((total, stacks, kills), (Math.Round(fight.TotalDps!.Mean, 2),
            Math.Round(fight.TimedTriggerUptime["heartbreaker_stacks"].MeanStacks!.Value, 2), Math.Round(fight.Kills, 2)));
    }
}
