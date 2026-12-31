using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Expertise on skills it didn't raise before, and the Blackout Seeker's Explosive Damage, on ShadeTech's figures (SKILL_FORMULAS_HANDOFF.md).</summary>
public sealed class SkillFormulasRowsTests : FightTests
{
    private static readonly string[] GearSlots = ["mask", "chest", "backpack", "gloves", "holster", "knees"];
    private static readonly string[] GilaGuard = ["mask_gila_guard_mask", "chest_gila_guard_chest", "backpack_gila_guard_backpack", "gloves_gila_guard_gloves", "holster_gila_guard_holster", "knees_gila_guard_kneepads"];
    // 35% Explosive Damage: one China Light piece and two Grupo Sombra ones in place of three.
    private static readonly string[] Explosives = ["mask_china_light_industries_mask", "chest_grupo_sombra_s_a_chest", "backpack_grupo_sombra_s_a_backpack", .. GilaGuard[3..]];

    private static DummyFightResult Fight(string weapon, string[] gear, string skill, int grade, bool tierSix, string difficulty, string hitRate, int fights, bool shield = false)
    {
        var build = FixedBuild([weapon, .. gear]).WithActiveSkillSelection("skill_slot_1", skill).WithSkillUpgrade("skill_slot_1", skill, grade);
        if (tierSix) { build = GearSlots.Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1))); }
        return DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Context.SetItem("weapon_slot", weapon.StartsWith("sidearm", StringComparison.Ordinal) ? "sidearm" : "primary_weapon")
            .Add("enemy_target", "6").Add("enemy_difficulty", difficulty).Add("enemy_hit_rate", hitRate), new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = fights,
                Seed = 1,
                DriveSimpleBuffs = true,
                Distance = 10,
                IncludeSkills = !shield,
                IncludeShield = shield,
                IncludeIncoming = true
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("skill_corrosive_trap", 30, false, false, 4_601, 360_343)]
    [InlineData("skill_corrosive_trap", 30, true, false, 28_500, 385_257)]
    [InlineData("skill_the_howl", 30, false, false, 9_840, 365_851)]
    [InlineData("skill_the_howl", 30, true, false, 18_668, 375_327)]
    [InlineData("skill_blackout_seeker", 0, false, true, 13_306, 369_186)]
    [InlineData("skill_blackout_seeker", 0, true, true, 26_168, 383_629)]
    public void TheDamagingSkillsAreAsShadeTechFound(string skill, int grade, bool tierSix, bool explosives, double skillDps, double total)
    {
        var result = Fight("primary_weapon_acr", explosives ? Explosives : GilaGuard, skill, grade, tierSix, "1", "10", 40);
        Assert.Equal((skillDps, total), (Math.Round(result.SkillDps!.Total.Mean), Math.Round(result.TotalDps!.Mean)));
    }

    /// <summary>The graded shield regenerates faster, so at tier 0 the player stays up longer.</summary>
    [Fact]
    public void TheBulwarksRegenerationIsAsShadeTechFound() =>
        Assert.Equal(249_336, Math.Round(Fight("sidearm_tempest", GilaGuard, "skill_bulwark_shield", 30, false, "4", "50", 30, shield: true).TotalDps!.Mean));

    /// <summary>On Heroic at tier 0, with a graded Mender, armor breaks 0.85 times a fight, not 2.03, and the player goes down in 5% of fights, not 15%.</summary>
    [Fact]
    public void TheMendersRepairIsAsShadeTechFound()
    {
        var result = Fight("primary_weapon_acr", GilaGuard, "skill_mender_seeker_mine", 30, false, "4", "10", 40);
        Assert.Equal((0.85, 0.05), (Math.Round(result.Incoming!.ArmorBreaks, 2, MidpointRounding.AwayFromZero), result.Incoming.DownedFraction));
    }
}
