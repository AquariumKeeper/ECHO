using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// R296: the Defender Drone's cut and the Fortified Smart Cover's bonus armor with their mod rolls and Expertise (the owner's call of 2026-12-30,
/// ADR 0032). The figures without a roll or grade are the same as before the change.
/// </summary>
public sealed class HoldingSkillRollsTests : FightTests
{
    private const string Defender = "skill_defender_drone", Fortified = "skill_fortified_smart_cover";
    private static readonly string[] Gear = ["primary_weapon_acr", "mask_badger_tuff_mask", "chest_badger_tuff_chest", "backpack_badger_tuff_backpack", "gloves_badger_tuff_gloves",
        "holster_badger_tuff_holster", "knees_badger_tuff_kneepads"];

    /// <summary>The committed pack with the two skills' bonuses as they were: the base and the tier's step alone.</summary>
    private static CompiledPackExpressions Before()
    {
        var pack = CommittedPack().Pack;
        var validated = PackValidator.Validate(pack with
        {
            ActiveSkills = [.. pack.ActiveSkills.Select(skill => skill.ID switch
            {
                Defender => skill with { Modifiers = [skill.Modifiers.Single() with { Value = new("min(1, 0.2 + curve('skill_defender_drone_damage_reduction_reference_tiers', overcharged_skill_tier))") }] },
                Fortified => skill with { Modifiers = [skill.Modifiers.Single() with { Value = new("0.5 + curve('skill_fortified_smart_cover_bonus_armor_reference_tiers', overcharged_skill_tier)") }] },
                _ => skill
            })]
        });
        Assert.Empty(validated.Diagnostics);
        return validated.Compiled!;
    }

    /// <summary>The ACR and six Badger Tuff pieces, at Skill Tier 6 with <paramref name="cores"/>, and the skill at <paramref name="grade"/> with its highest roll.</summary>
    private static BuildSnapshot Build(string skill, bool cores, long grade, bool roll)
    {
        var build = FixedBuild(Gear).WithActiveSkillSelection("skill_slot_1", skill).WithSkillUpgrade("skill_slot_1", skill, grade);
        if (cores) { build = SixCoreSlots.Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1))); }
        if (!roll) { return build; }
        return skill == Defender ? build.WithSkillMod("skill_slot_1", skill, "feed", new("feed_damage_reduction", .06))
            : build.WithSkillMod("skill_slot_1", skill, "projectile", new("projectile_bonus_armor", .05));
    }

    private static DummyFightResult Fight(BuildSnapshot build, string difficulty, string hitRate, int fights = 200, CompiledPackExpressions? pack = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack ?? CommittedPack(), build, Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", difficulty)
            .Add("enemy_hit_rate", hitRate).SetItem("in_cover", "true"), new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = fights,
                Seed = 1,
                DriveSimpleBuffs = true,
                Distance = 10,
                IncludeSkills = true,
                IncludeIncoming = true,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>With its key on, each bonus is the base, the tier's step, the roll and the grade: the Defender's scale the cut, the Fortified's add to it.</summary>
    [Theory]
    [InlineData(Defender, false, 0, false, .2)]
    [InlineData(Defender, false, 0, true, .212)]
    [InlineData(Defender, false, 30, true, .272)]
    [InlineData(Defender, true, 0, false, .5)]
    [InlineData(Defender, true, 30, true, .68)]
    [InlineData(Fortified, false, 0, false, .5)]
    [InlineData(Fortified, false, 0, true, .55)]
    [InlineData(Fortified, false, 30, true, .85)]
    [InlineData(Fortified, true, 0, false, 1.1)]
    [InlineData(Fortified, true, 30, true, 1.45)]
    public void EachBonusCountsItsRollAndGrade(string skill, bool cores, long grade, bool roll, double expected)
    {
        var (key, stat, tile) = skill == Defender ? ("defender_drone_active", "defender_drone_cut", "damage_reduction_reference") : ("fortified_cover_active", "bonus_armor_percent", "bonus_armor_reference");
        var context = Context.SetItem("weapon_slot", "primary_weapon").SetItem("in_cover", "true");
        var build = Build(skill, cores, grade, roll);
        var (off, on) = (BuildResolver.Resolve(CommittedPack(), build, context), BuildResolver.Resolve(CommittedPack(), build, context.Add(key, "true")));
        Assert.Equal(expected, on.Calculation.Stats[stat] - off.Calculation.Stats[stat], 9);
        // The two tiles, base and tier bonus, add up to it.
        Assert.Equal(expected, on.ActiveSkillPreviews["skill_slot_1"].Outputs.Where(output => output.Id == tile + "_base" || output.Id == tile + "_tier_bonus").Sum(output => output.Value), 9);
    }

    /// <summary>Without a roll or grade a fight is what it was, event for event; the rolls and grades were what fights didn't read.</summary>
    [Theory]
    [InlineData(Defender)]
    [InlineData(Fortified)]
    public void WithoutARollOrGradeAFightIsAsBefore(string skill)
    {
        var before = Before();
        var (old, now) = (Fight(Build(skill, false, 0, false), "1", "20", 20, before), Fight(Build(skill, false, 0, false), "1", "20", 20));
        Assert.Equal(old.FirstFightEvents, now.FirstFightEvents);
        Assert.Equal(old.TotalDps, now.TotalDps);
        Assert.Equal(old.TotalDps, Fight(Build(skill, false, 30, true), "1", "20", 20, before).TotalDps);
    }

    /// <summary>The Defender cuts every hit by its share, and the Fortified grants its share of the 759,000 maximum armor once.</summary>
    [Fact]
    public void AFightPlaysTheRollAndGrade()
    {
        static double[] Hits(DummyFightResult fight) => [.. fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyHit).Select(entry => entry.Damage)];
        var (plain, better) = (Hits(Fight(Build(Defender, false, 0, false), "1", "20", 1)), Hits(Fight(Build(Defender, false, 30, true), "1", "20", 1)));
        Assert.Equal(plain[0] / .8 * (1 - .272), better[0], 6);
        var granted = Assert.Single(Fight(Build(Fortified, false, 30, true), "1", "20", 1).FirstFightEvents, entry => entry.Kind == DummyEventKind.BonusArmorGranted);
        Assert.Equal(759_000 * .85, granted.Damage, 3);
    }

    /// <summary>Total DPS with neither, the roll, grade 30 and both.</summary>
    [Theory]
    [InlineData(Defender, false, "1", "20", 297_326, 299_287, 310_443, 314_054)]
    [InlineData(Defender, true, "1", "20", 351_387, 352_902, 355_306, 355_306)]
    [InlineData(Defender, false, "4", "10", 191_146, 194_037, 198_558, 200_889)]
    [InlineData(Defender, true, "4", "10", 231_684, 238_257, 261_958, 269_506)]
    [InlineData(Fortified, false, "1", "20", 337_327, 342_785, 352_376, 353_059)]
    [InlineData(Fortified, true, "1", "20", 355_026, 355_074, 355_183, 355_183)]
    [InlineData(Fortified, false, "4", "10", 224_213, 234_839, 255_717, 265_875)]
    [InlineData(Fortified, true, "4", "10", 295_090, 295_090, 312_874, 312_874)]
    public void WhatTheyAreWorth(string skill, bool cores, string difficulty, string hitRate, double neither, double roll, double grade, double both)
    {
        double Total(long rank, bool mod) => Math.Round(Fight(Build(skill, cores, rank, mod), difficulty, hitRate).TotalDps!.Mean);
        Assert.Equal((neither, roll, grade, both), (Total(0, false), Total(0, true), Total(30, false), Total(30, true)));
    }
}
