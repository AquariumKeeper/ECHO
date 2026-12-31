using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// R293: the Booster Hive's, the Artificer Hive's and the Precision Smart Cover's bonuses with their mod rolls and Expertise, on ShadeTech's figures
/// (SKILL_BONUSES_HANDOFF.md). The figures without a roll or grade are the same as before the change.
/// </summary>
public sealed class SkillBonusRowsTests : FightTests
{
    private const string Booster = "skill_booster_hive", Artificer = "skill_artificer_hive", Cover = "skill_precision_smart_cover";
    private const string Handling = "projectile_weapon_handling", OutOfCover = "projectile_out_of_cover";
    private static readonly string[] Gear = ["primary_weapon_acr", "mask_gila_guard_mask", "chest_gila_guard_chest", "backpack_gila_guard_backpack", "gloves_gila_guard_gloves",
        "holster_gila_guard_holster", "knees_gila_guard_kneepads"];

    /// <summary>The ACR and six Gila Guard pieces, at Skill Tier 6 with <paramref name="cores"/>, and the skill at <paramref name="grade"/>.</summary>
    private static BuildSnapshot Build(string skill, bool cores, long grade)
    {
        var build = FixedBuild(Gear).WithActiveSkillSelection("skill_slot_1", skill).WithSkillUpgrade("skill_slot_1", skill, grade);
        return cores ? SixCoreSlots.Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1))) : build;
    }

    private static BuildSnapshot Stims(bool cores, long grade, bool roll) => roll ? Build(Booster, cores, grade).WithSkillMod("skill_slot_1", Booster, "drones", new("drones_buff_amount", .1)) : Build(Booster, cores, grade);

    private static BuildSnapshot InCover(bool cores, long grade, string mod) => mod switch
    {
        Handling => Build(Cover, cores, grade).WithSkillMod("skill_slot_1", Cover, "projectile", new(mod, .05)),
        OutOfCover => Build(Cover, cores, grade).WithSkillMod("skill_slot_1", Cover, "projectile", new(mod, .04)),
        _ => Build(Cover, cores, grade)
    };

    private static DummyFightResult Fight(BuildSnapshot build, double seconds = 60, bool cover = false, CompiledPackExpressions? pack = null)
    {
        var context = Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "10");
        return DummyWeaponSimulator.RunAgainstTargets(pack ?? CommittedPack(), build, cover ? context.SetItem("in_cover", "true").SetItem("enemy_out_of_cover", "1") : context, new()
        {
            Duration = seconds,
            Mode = SimulationMode.Random,
            Iterations = 30,
            Seed = 1,
            DriveSimpleBuffs = true,
            Distance = 10,
            IncludeSkills = true,
            IncludeIncoming = true
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>The committed pack with the three skills' bonuses as they were: without the rolls and grades.</summary>
    private static CompiledPackExpressions Before()
    {
        var pack = CommittedPack().Pack;
        var changed = 0;
        string Strip(string formula)
        {
            var plain = formula.Replace(" + skill_mod_buff_amount", "", StringComparison.Ordinal).Replace(" + skill_upgrade_rank * 0.01", "", StringComparison.Ordinal)
                .Replace(" + skill_mod_weapon_handling", "", StringComparison.Ordinal).Replace(" + skill_mod_out_of_cover", "", StringComparison.Ordinal);
            changed += plain == formula ? 0 : 1;
            return plain;
        }
        var validated = PackValidator.Validate(pack with
        {
            ActiveSkills = [.. pack.ActiveSkills.Select(skill => skill.ID is not (Booster or Artificer or Cover) ? skill
                : skill with { Modifiers = [.. skill.Modifiers.Select(modifier => modifier with { Value = new(Strip(modifier.Value.Formula!)) })] })]
        });
        Assert.Equal(4, changed);
        Assert.Empty(validated.Diagnostics);
        return validated.Compiled!;
    }

    /// <summary>Outside a fight, with its key on, each bonus is the base, the tier's step, the roll and the grade.</summary>
    [Theory]
    [InlineData(Booster, false, 0, false, .2)]
    [InlineData(Booster, false, 30, true, .28)]
    [InlineData(Booster, true, 0, false, .6)]
    [InlineData(Booster, true, 30, true, .68)]
    [InlineData(Artificer, false, 0, false, .1)]
    [InlineData(Artificer, false, 30, false, .13)]
    [InlineData(Artificer, true, 0, false, .7)]
    [InlineData(Artificer, true, 30, false, .73)]
    public void AHivesBonusIsItsTiles(string hive, bool cores, long grade, bool roll, double expected)
    {
        var (key, stat) = hive == Booster ? ("booster_stim_active", "weapon_handling") : ("artificer_bonus_active", "artificer_skill_bonus");
        var context = Context.SetItem("weapon_slot", "primary_weapon");
        var build = hive == Booster ? Stims(cores, grade, roll) : Build(hive, cores, grade);
        var (off, on) = (BuildResolver.Resolve(CommittedPack(), build, context), BuildResolver.Resolve(CommittedPack(), build, context.Add(key, "true")));
        Assert.Equal(expected, on.Calculation.Stats[stat] - off.Calculation.Stats[stat], 9);
        Assert.Equal(expected, on.ActiveSkillPreviews["skill_slot_1"].Outputs.Single(output => output.Id == "buff_amount_reference").Value, 9);
    }

    /// <summary>Without a roll or grade a fight is what it was, event for event.</summary>
    [Fact]
    public void WithoutARollOrGradeAFightIsAsBefore()
    {
        var before = Before();
        foreach (var (build, cover) in new[] { (Stims(false, 0, false), false), (Build(Artificer, false, 0).WithActiveSkillSelection("skill_slot_2", "skill_assault_turret"), false), (InCover(false, 0, ""), true) })
        {
            var (old, now) = (Fight(build, cover: cover, pack: before), Fight(build, cover: cover));
            Assert.Equal(old.FirstFightEvents, now.FirstFightEvents);
            Assert.Equal(old.TotalDps, now.TotalDps);
        }
        // The rolls and grades were what fights didn't read.
        Assert.Equal(Fight(Stims(false, 0, false)).TotalDps, Fight(Stims(false, 30, true), pack: before).TotalDps);
    }

    [Theory]
    [InlineData(false, 0, false, 367_946, 360_249)]
    [InlineData(true, 0, false, 413_025, 407_785)]
    [InlineData(false, 0, true, 370_008, 361_327)]
    [InlineData(true, 0, true, 414_445, 408_765)]
    [InlineData(false, 30, false, 371_502, 361_517)]
    [InlineData(true, 30, false, 417_193, 409_480)]
    [InlineData(false, 30, true, 373_658, 362_385)]
    [InlineData(true, 30, true, 413_645, 409_954)]
    public void TheBoostersStims(bool cores, long grade, bool roll, double minute, double two)
    {
        var build = Stims(cores, grade, roll);
        Assert.Equal((minute, two), (Math.Round(Fight(build).TotalDps!.Mean), Math.Round(Fight(build, 120).TotalDps!.Mean)));
    }

    [Theory]
    [InlineData("skill_assault_turret", false, 0, 92_106, 444_167)]
    [InlineData("skill_assault_turret", false, 30, 94_562, 446_436)]
    [InlineData("skill_assault_turret", true, 0, 238_056, 588_510)]
    [InlineData("skill_assault_turret", true, 30, 240_470, 590_465)]
    [InlineData("skill_striker_drone", false, 0, 238_882, 589_445)]
    [InlineData("skill_striker_drone", false, 30, 245_296, 594_587)]
    public void TheArtificersBonus(string other, bool cores, long grade, double skill, double total)
    {
        var fight = Fight(Build(Artificer, cores, grade).WithActiveSkillSelection("skill_slot_2", other));
        Assert.Equal((skill, total), (Math.Round(fight.SkillDps!.Total.Mean), Math.Round(fight.TotalDps!.Mean)));
    }

    /// <summary>The cover's grade raises only how long it stands, which fights already counted.</summary>
    [Theory]
    [InlineData(0, "", 375_258, 430_125)]
    [InlineData(30, "", 379_251, 454_866)]
    [InlineData(0, Handling, 375_547, 431_168)]
    [InlineData(0, OutOfCover, 380_588, 435_324)]
    public void ThePrecisionCoversTwoBonuses(long grade, string mod, double tier0, double tier6) =>
        Assert.Equal((tier0, tier6), (Math.Round(Fight(InCover(false, grade, mod), cover: true).TotalDps!.Mean), Math.Round(Fight(InCover(true, grade, mod), cover: true).TotalDps!.Mean)));
}
