using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>R291: your own turrets, hives, drones and other skills near you turn on Companion and Bond in fights, on ShadeTech's figures (NEARBY_SKILLS_HANDOFF.md).</summary>
public sealed class NearbySkillsRowsTests : FightTests
{
    private const string Companion = "gear_talent_companion", Perfect = "gear_talent_perfect_companion", Bond = "gear_talent_bond";
    private static readonly string[] GearSlots = ["mask", "chest", "backpack", "gloves", "holster", "knees"];

    /// <summary>An ACR and six Gila Guard pieces, with Companion on the backpack, or Henri's or the Beacon chest in place of the Gila Guard one.</summary>
    private static BuildSnapshot Wearing(string talent)
    {
        var build = FixedBuild("primary_weapon_acr", "mask_gila_guard_mask", talent switch { Perfect => "chest_henri", Bond => "chest_beacon", _ => "chest_gila_guard_chest" }, "backpack_gila_guard_backpack",
            "gloves_gila_guard_gloves", "holster_gila_guard_holster", "knees_gila_guard_kneepads");
        return talent == Companion ? build.WithTalentSelection("backpack", "talent", Companion) : build;
    }

    private static DummyFightResult Fight(string talent, string skill, bool tierSix, (string Key, string Value)? setting, bool withSkills = true)
    {
        var build = Wearing(talent);
        if (skill.Length > 0) { build = build.WithActiveSkillSelection("skill_slot_1", skill); }
        if (tierSix) { build = GearSlots.Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1))); }
        var context = Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "10");
        return DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, setting is { } chosen ? context.Add(chosen.Key, chosen.Value) : context, new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 30,
            Seed = 1,
            DriveSimpleBuffs = true,
            Distance = 10,
            IncludeSkills = withSkills,
            IncludeIncoming = true
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static double Total(string talent, string skill, bool tierSix, (string, string)? setting = null) => Math.Round(Fight(talent, skill, tierSix, setting).TotalDps!.Mean);

    /// <summary>With the setting off a fight follows the skill; with an ally set as near it gives what it always did, whatever the skill.</summary>
    [Theory]
    [InlineData("skill_sniper_turret", false, 446_016, 460_481, 497_076)]
    [InlineData("skill_sniper_turret", true, 666_451, 699_967, 711_059)]
    [InlineData("skill_assault_turret", false, 438_249, 484_905, 484_905)]
    [InlineData("skill_assault_turret", true, 534_085, 581_402, 581_402)]
    [InlineData("skill_defender_drone", false, 357_239, 392_262, 410_782)]
    [InlineData("skill_defender_drone", true, 357_239, 392_262, 410_782)]
    [InlineData("skill_restorer_hive", false, 357_239, 380_738, 410_782)]
    [InlineData("skill_restorer_hive", true, 357_239, 408_444, 410_782)]
    [InlineData("skill_incinerator_turret", false, 412_596, 430_720, 452_806)]
    [InlineData("skill_incinerator_turret", true, 439_758, 466_573, 494_857)]
    // ShadeTech's 442,970 and 477,231, and 611,905 and 630,712, had a shell's bleed on enemies no shell had hit yet.
    [InlineData("skill_artillery_turret", false, 429_387, 442_844, 476_882)]
    [InlineData("skill_artillery_turret", true, 577_616, 609_780, 629_812)]
    [InlineData("skill_striker_drone", false, 567_550, 567_550, 613_107)]
    [InlineData("skill_striker_drone", true, 803_908, 803_908, 863_621)]
    [InlineData("", false, 357_239, 357_239, 410_782)]
    public void CompanionIsAsShadeTechFound(string skill, bool tierSix, double before, double after, double ally)
    {
        Assert.Equal((after, ally), (Total(Companion, skill, tierSix), Total(Companion, skill, tierSix, ("companion_active", "true"))));
        Assert.True(before <= after);
    }

    [Theory]
    [InlineData("skill_assault_turret", 438_249, 502_562, 502_562)]
    [InlineData("skill_incinerator_turret", 416_981, 440_804, 473_442)]
    [InlineData("skill_sniper_turret", 446_016, 467_239, 513_163)]
    [InlineData("", 357_239, 357_239, 423_561)]
    public void PerfectCompanionIsAsShadeTechFound(string skill, double before, double after, double ally)
    {
        Assert.Equal((after, ally), (Total(Perfect, skill, false), Total(Perfect, skill, false, ("companion_active", "true"))));
        Assert.True(before <= after);
    }

    [Theory]
    [InlineData("skill_assault_turret", 486_048, 497_029, 497_040, 505_755)]
    [InlineData("skill_incinerator_turret", 454_531, 457_455, 469_178, 489_033)]
    [InlineData("skill_sniper_turret", 498_974, 499_365, 523_663, 535_151)]
    [InlineData("", 411_836, 411_836, 414_284, 417_554)]
    public void BondIsAsShadeTechFound(string skill, double before, double after, double set, double ally)
    {
        Assert.Equal((after, set, ally), (Total(Bond, skill, false), Total(Bond, skill, false, ("bond_proximity_buff", "skill")), Total(Bond, skill, false, ("bond_proximity_buff", "ally"))));
        Assert.True(before <= after);
    }

    private static readonly string[] Near = ["skill_assault_turret", "skill_incinerator_turret", "skill_sniper_turret", "skill_artillery_turret", "skill_restorer_hive", "skill_stinger_hive", "skill_reviver_hive",
        "skill_booster_hive", "skill_artificer_hive", "skill_leech_hive", "skill_repair_trap", "skill_fortified_smart_cover", "skill_precision_smart_cover", "skill_remote_pulse", "skill_defender_drone",
        "skill_fixer_drone", "skill_tactician_drone", "skill_trophy_system_drone", "skill_mender_seeker_mine"];

    /// <summary>One list for the three talents, on a key of its own for each kind, and with nothing cut from cooldowns.</summary>
    [Fact]
    public void TheThreeRowsShareOneListOfSkills()
    {
        var rows = CommittedPack().Pack.Simulation.SkillAgents.Where(row => row.Talent is Companion or Perfect or Bond).ToArray();
        Assert.Equal([(Companion, "companion_skill_near"), (Perfect, "companion_skill_near"), (Bond, "bond_skill_near")], rows.Select(row => (row.Talent, row.Key)));
        Assert.All(rows, row =>
        {
            Assert.Equal((0d, null), (row.Linger, row.Cut));
            Assert.Equal(Near, row.Agents.Select(agent => agent.Skill));
            // Each counts to the end of its own use; three had a fixed life until skill-ends.candidate.1.
            Assert.All(row.Agents, agent => Assert.Null(agent.Seconds));
        });
    }

    /// <summary>Outside a fight each bonus is given once, by either setting or both, and Bond's larger bonus beats its smaller one.</summary>
    [Theory]
    [InlineData(Companion, "companion_active", "true", "companion_skill_near", "total_weapon_damage", .15, .15)]
    [InlineData(Perfect, "companion_active", "true", "companion_skill_near", "total_weapon_damage", .2, .2)]
    [InlineData(Bond, "bond_proximity_buff", "skill", "bond_skill_near", "critical_hit_damage", .15, .15)]
    [InlineData(Bond, "bond_proximity_buff", "ally", "bond_skill_near", "critical_hit_damage", .3, .15)]
    [InlineData(Bond, "bond_proximity_buff", "ally", "bond_skill_near", "skill_efficiency", .15, .075)]
    [InlineData(Bond, "bond_proximity_buff", "ally", "bond_skill_near", "armor_regeneration_percent", .02, .01)]
    public void EachBonusIsGivenOnce(string talent, string setting, string value, string near, string stat, double set, double own)
    {
        double Stat(params (string Key, string Value)[] chosen) => BuildResolver.Resolve(CommittedPack(), Wearing(talent),
            chosen.Aggregate(Context.SetItem("weapon_slot", "primary_weapon"), (context, pair) => context.SetItem(pair.Key, pair.Value))).Calculation.Stats[stat];
        var none = Stat();
        Assert.Equal((set, own, set), (Math.Round(Stat((setting, value)) - none, 9), Math.Round(Stat((near, "true")) - none, 9), Math.Round(Stat((setting, value), (near, "true")) - none, 9)));
    }

    /// <summary>The Decoy and the traps are placed too, but usually at the enemy, so they don't count (ShadeTech's handoff, section 3).</summary>
    [Theory]
    [InlineData("skill_decoy", 357_239)]
    [InlineData("skill_shock_trap", 357_239)]
    [InlineData("skill_shrapnel_trap", 361_735)]
    [InlineData("skill_corrosive_trap", 359_732)]
    public void TheDecoyAndTheTrapsDontCount(string skill, double total)
    {
        var result = Fight(Companion, skill, false, null);
        Assert.Equal((total, 0d), (Math.Round(result.TotalDps!.Mean), result.TimedTriggerUptime["companion_skill_near"].Seconds));
    }

    /// <summary>A fight without skills can't follow one, so it keeps either setting.</summary>
    [Fact]
    public void AFightWithoutSkillsKeepsTheSettings()
    {
        double Weapon((string, string)? setting) => Fight(Companion, "skill_assault_turret", false, setting, withSkills: false).WeaponDps.Mean;
        var (none, near, ally) = (Weapon(null), Weapon(("companion_skill_near", "true")), Weapon(("companion_active", "true")));
        Assert.True(none < near);
        Assert.Equal(near, ally);
    }
}
