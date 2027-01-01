using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Talents that multiply by the Skill Tier count Overcharge as a seventh tier and Prototype cores' half tiers, on ShadeTech's figures (TIER_READS_HANDOFF.md,
/// not requested). That a talent reads a half tier is an inference.
/// </summary>
public sealed class TierReadsRowsTests : FightTests
{
    private const string Capacitor = "primary_weapon_capacitor", Acr = "primary_weapon_acr", GoBag = "backpack_acosta_s_go_bag", BadgerBag = "backpack_badger_tuff_backpack";

    /// <summary>The weapon and six Badger Tuff pieces, with <paramref name="ordinary"/> Skill Tier cores of 1 or <paramref name="prototypes"/> Prototype ones of 1.5,
    /// each on a piece with Quantum at level 1, as in ShadeTech's fights.</summary>
    private static BuildSnapshot Build(string weapon, int ordinary, int prototypes, string backpack = BadgerBag, string talent = "")
    {
        var build = FixedBuild(weapon, "mask_badger_tuff_mask", "chest_badger_tuff_chest", backpack, "gloves_badger_tuff_gloves", "holster_badger_tuff_holster", "knees_badger_tuff_kneepads");
        build = SixCoreSlots.Take(ordinary).Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1)));
        build = SixCoreSlots.Take(prototypes).Aggregate(build, (next, slot) => next.WithPrototype(slot, new(next.Equipment[slot], "augment_quantum", 1)).WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1.5)));
        return talent switch
        {
            "energize" => build.WithTalentSelection("backpack", "talent", "gear_talent_energize"),
            "explosive_delivery" => build.WithTalentSelection("chest", "talent", "gear_talent_explosive_delivery").WithActiveSkillSelection("skill_slot_1", "skill_assault_turret"),
            _ => build
        };
    }

    private static double Total(BuildSnapshot build, bool heroic, bool kits, bool grenades) =>
        Math.Round(DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_target", "6")
            .Add("enemy_difficulty", heroic ? "4" : "1").Add("enemy_hit_rate", heroic ? "10" : "20"), new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 200,
                Seed = 1,
                DriveSimpleBuffs = true,
                Distance = 10,
                IncludeSkills = build.ActiveSkillSelections.Count > 0,
                IncludeIncoming = true,
                ArmorKits = kits ? 10 : null,
                ArmorKitAtPercent = kits ? 30 : null,
                Grenade = grenades ? "grenade_concussion" : null
            }, cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean);

    /// <summary>Total DPS on Normal and on Heroic, before the rows and after.</summary>
    [Theory]
    [InlineData(Capacitor, 6, 0, "energize", 551_223, 557_366, 552_569, 559_932)]
    [InlineData(Capacitor, 6, 0, "go_bag", 517_755, 524_181, 359_904, 365_222)]
    [InlineData(Capacitor, 0, 1, "", 372_469, 385_764, 252_937, 260_582)]
    [InlineData(Capacitor, 0, 3, "", 462_087, 475_335, 303_451, 311_097)]
    [InlineData(Acr, 0, 1, "explosive_delivery", 355_517, 356_294, 228_050, 228_787)]
    [InlineData(Acr, 0, 3, "explosive_delivery", 414_505, 415_548, 262_249, 262_991)]
    public void EachFightIsAsShadeTechFound(string weapon, int ordinary, int prototypes, string with, double before, double after, double heroicBefore, double heroicAfter)
    {
        var build = Build(weapon, ordinary, prototypes, with == "go_bag" ? GoBag : BadgerBag, with);
        double Of(bool heroic) => Total(build, heroic, with == "energize", with == "go_bag");
        Assert.Equal((after, heroicAfter), (Of(false), Of(true)));
        Assert.NotEqual((before, heroicBefore), (after, heroicAfter));
    }

    /// <summary>Each value on the sheet. With whole tiers and no Overcharge nothing changes.</summary>
    [Theory]
    [InlineData(1, 0, false, .075, .075, 0, 0)]
    [InlineData(6, 0, false, .45, .45, 0, 0)]
    [InlineData(6, 0, true, .45, .525, 0, 0)]
    [InlineData(0, 1, false, .075, .1125, 527_580, 615_510)]
    [InlineData(0, 3, false, .3, .3375, 1_055_160, 1_143_090)]
    public void EachValueIsAsShadeTechFound(int ordinary, int prototypes, bool overcharged, double before, double after, double blastBefore, double blastAfter)
    {
        var context = Context.SetItem("weapon_slot", "primary_weapon");
        if (overcharged) { context = context.Add("energize_skill_tier_active", "true"); }
        double Weapon(string talent)
        {
            var build = Build(Capacitor, ordinary, prototypes, talent: "energize");
            return BuildResolver.Resolve(CommittedPack(), talent.Length == 0 ? build.WithTalentSelection("primary_weapon", "talent", "") : build, context).Calculation.Stats["weapon_damage"];
        }
        Assert.Equal(after, Weapon("capacitance") - Weapon(""), 9);
        Assert.True(before <= after && blastBefore <= blastAfter);
        if (blastAfter > 0) { Assert.Equal(blastAfter, BuildResolver.Resolve(CommittedPack(), Build(Acr, ordinary, prototypes, talent: "explosive_delivery"), context).Calculation.Stats["explosive_delivery_damage"], 0); }
    }
}
