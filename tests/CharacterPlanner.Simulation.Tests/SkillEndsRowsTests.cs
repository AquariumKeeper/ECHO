using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>When a skill's use ends: the Sniper and Artillery Turrets, the Leech Hive and the Gas Bomber, on ShadeTech's figures (SKILL_ENDS_HANDOFF.md, not requested).</summary>
public sealed class SkillEndsRowsTests : FightTests
{
    private const string Sniper = "skill_sniper_turret", Artillery = "skill_artillery_turret", Leech = "skill_leech_hive", Gas = "skill_gas_bomber_drone";

    /// <summary>An ACR and six Badger Tuff pieces, one of them replaced where the talent needs its own piece, with Skill Tier cores where <paramref name="cores"/> asks (five with the Beacon, whose core is fixed).</summary>
    private static BuildSnapshot Build(string skill, string talent, bool cores)
    {
        var (chest, backpack) = talent switch
        {
            "perfect_overclock" => ("chest_badger_tuff_chest", "backpack_hermano"),
            "bond" => ("chest_beacon", "backpack_badger_tuff_backpack"),
            "perfect_explosive_delivery" => ("chest_combustor", "backpack_badger_tuff_backpack"),
            _ => ("chest_badger_tuff_chest", "backpack_badger_tuff_backpack")
        };
        var build = FixedBuild("primary_weapon_acr", "mask_badger_tuff_mask", chest, backpack, "gloves_badger_tuff_gloves", "holster_badger_tuff_holster", "knees_badger_tuff_kneepads")
            .WithActiveSkillSelection("skill_slot_1", skill);
        if (cores) { build = SixCoreSlots.Where(slot => talent != "bond" || slot != "chest").Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1))); }
        return talent switch
        {
            "tag_team" or "skilled" => build.WithTalentSelection("chest", "talent", "gear_talent_" + talent),
            "companion" or "overclock" => build.WithTalentSelection("backpack", "talent", "gear_talent_" + talent),
            _ => build
        };
    }

    private static double Total(string skill, string talent, bool cores, bool heroic) =>
        Math.Round(DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), Build(skill, talent, cores), Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_target", "6")
            .Add("enemy_difficulty", heroic ? "4" : "1").Add("enemy_hit_rate", heroic ? "10" : "20"), new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 200,
                Seed = 1,
                DriveSimpleBuffs = true,
                Distance = 10,
                IncludeSkills = true,
                IncludeIncoming = true
            }, cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean);

    /// <summary>Total DPS on Normal and on Heroic, before the rows and after.</summary>
    [Theory]
    [InlineData(Sniper, "tag_team", false, 381_884, 360_518, 248_694, 233_386)]
    [InlineData(Sniper, "tag_team", true, 788_514, 610_292, 448_307, 412_267)]
    [InlineData(Sniper, "skilled", true, 758_052, 631_347, 412_614, 412_152)]
    [InlineData(Sniper, "perfect_overclock", false, 378_019, 357_209, 244_641, 233_132)]
    [InlineData(Sniper, "perfect_overclock", true, 617_729, 635_930, 420_567, 429_680)]
    [InlineData(Sniper, "overclock", true, 615_737, 620_338, 419_560, 427_571)]
    [InlineData(Sniper, "companion", true, 612_259, 645_222, 421_357, 438_610)]
    [InlineData(Sniper, "bond", true, 608_622, 658_866, 434_691, 487_702)]
    [InlineData(Sniper, "perfect_explosive_delivery", true, 678_173, 749_603, 441_484, 494_777)]
    // ShadeTech's figures for it had a shell's bleed on enemies no shell had hit yet: 338,841, 485,120, 496,146, 563,996 and 642,547, and on
    // Heroic 311,418, 316,989, 331,995 and 350,700.
    [InlineData(Artillery, "tag_team", false, 356_976, 338_687, 232_064, 218_891)]
    [InlineData(Artillery, "overclock", true, 475_349, 484_035, 304_838, 311_398)]
    [InlineData(Artillery, "companion", true, 475_958, 494_918, 306_514, 316_973)]
    [InlineData(Artillery, "bond", true, 525_953, 562_849, 312_244, 331_969)]
    [InlineData(Artillery, "perfect_explosive_delivery", true, 576_129, 641_437, 313_544, 350_687)]
    [InlineData(Leech, "overclock", true, 399_855, 402_415, 314_552, 316_709)]
    [InlineData(Leech, "companion", true, 396_304, 400_040, 314_225, 318_694)]
    [InlineData(Leech, "perfect_explosive_delivery", true, 421_158, 426_595, 322_209, 334_570)]
    [InlineData(Gas, "", false, 299_998, 297_903, 193_259, 192_525)]
    [InlineData(Gas, "", true, 303_624, 301_151, 196_070, 195_292)]
    [InlineData(Gas, "overclock", false, 299_998, 302_961, 193_259, 195_182)]
    [InlineData(Gas, "perfect_overclock", false, 302_784, 307_708, 195_068, 198_027)]
    public void EachFightIsAsShadeTechFound(string skill, string talent, bool cores, double before, double after, double heroicBefore, double heroicAfter)
    {
        Assert.Equal((after, heroicAfter), (Total(skill, talent, cores, false), Total(skill, talent, cores, true)));
        Assert.NotEqual((before, heroicBefore), (after, heroicAfter));
    }
}
