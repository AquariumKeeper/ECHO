using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Glass Cannon's +50% damage taken (Perfect 60%) on the committed pack's formulas, with GLASS_CANNON_HANDOFF.md's figures.</summary>
public sealed class GlassCannonRowsTests : FightTests
{
    private const string Plain = "gear_talent_glass_cannon", Perfect = "gear_talent_perfect_glass_cannon";

    private static BuildSnapshot Build(string talent)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_acr")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21))
            .WithEquipment("backpack", "backpack_gila_guard_backpack").WithEquipment("gloves", "gloves_gila_guard_gloves").WithEquipment("holster", "holster_gila_guard_holster")
            .WithEquipment("knees", "knees_gila_guard_kneepads").WithEquipment("mask", "mask_gila_guard_mask")
            .WithEquipment("chest", talent == Perfect ? "chest_the_sacrifice" : "chest_gila_guard_chest");
        return talent.Length > 0 ? build.WithTalentSelection("chest", "talent", talent) : build;
    }

    [Theory]
    // Before: 58,654 and 61,716 down at 17.6 s, and 72,223 and 76,620 at 18.7 s. Without the talent nothing moves.
    [InlineData("", "4", 49146, 17.6)]
    [InlineData("", "6", 58206, 18.7)]
    [InlineData(Plain, "4", 37699, 10.9)]
    [InlineData(Plain, "6", 45245, 11.5)]
    [InlineData(Perfect, "4", 37531, 10.1)]
    [InlineData(Perfect, "6", 45149, 10.7)]
    // Before: 74,179 at 22.5 s and 88,994 at 23.7 s.
    [InlineData(Plain, "4", 48488, 14.2, "skill_defender_drone")]
    [InlineData(Plain, "6", 58687, 15.0, "skill_defender_drone")]
    public void ItsDamageTakenDownsThePlayerSooner(string talent, string target, double total, double down, string skill = "")
    {
        var build = skill.Length > 0 ? Build(talent).WithActiveSkillSelection("skill_slot_1", skill) : Build(talent);
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            Context.Add("weapon_slot", "primary_weapon").Add("enemy_target", target).Add("enemy_difficulty", "1"), new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = 100,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeSkills = skill.Length > 0,
                IncludeIncoming = true
            }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((total, down), (Math.Round(fight.TotalDps!.Mean), Math.Round(fight.Incoming!.TimeToDown!.Mean, 1)));
    }

    [Theory]
    [InlineData("", 1, 963000)]
    [InlineData(Plain, 1.5, 642000)]
    [InlineData(Perfect, 1.6, 601875)]
    public void ItDividesEffectiveHpAndMultipliesTheDamageAnEnemyDeals(string talent, double factor, double pool)
    {
        var context = Context.Add("weapon_slot", "primary_weapon");
        double Of(string id, string stat) => BuildResolver.Resolve(CommittedPack(), Build(id), context).Calculation.Stats[stat];
        Assert.Equal(pool, Of(talent, "effective_hp"), 6);
        Assert.Equal(factor * Of("", "enemy_damage_taken_factor"), Of(talent, "enemy_damage_taken_factor"), 12);
    }
}
