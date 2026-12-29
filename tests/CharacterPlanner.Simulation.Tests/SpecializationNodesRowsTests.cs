using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Fifteen specialization nodes that did nothing before, in fights and previews, on ShadeTech's figures (SPECIALIZATION_NODES_HANDOFF.md).</summary>
public sealed class SpecializationNodesRowsTests : FightTests
{
    private const string Acr = "primary_weapon_acr", M700 = "primary_weapon_m700_carbon", Uic15 = "primary_weapon_uic15_mod2", Stoner = "primary_weapon_stoner_lamg", Mp5 = "primary_weapon_mp5a2";
    private static readonly string[] GilaGuard =
        ["mask_gila_guard_mask", "chest_gila_guard_chest", "backpack_gila_guard_backpack", "gloves_gila_guard_gloves", "holster_gila_guard_holster", "knees_gila_guard_kneepads"];

    // The build with a node's first tiers, and the nodes they need whatever the tiers.
    private static BuildSnapshot Specialized(string node, int tiers, params string[] items)
    {
        var tree = node[..node.IndexOf('_', StringComparison.Ordinal)];
        string[] needed = node switch
        {
            "gunner_coupler" => ["gunner_incessant_tier_1"],
            "gunner_barrage" or "gunner_emplacement" => ["gunner_supply_line_tier_1"],
            "survivalist_crunch_time" => ["survivalist_survivalist_tactical_link_tier_1"],
            "technician_dismantling" => ["technician_amped_tier_1"],
            _ => []
        };
        return needed.Concat(Enumerable.Range(1, tiers).Select(tier => $"{node}_tier_{tier}"))
            .Aggregate(FixedBuild(items).WithSpecialization(tree), (build, id) => build.WithSpecializationNode(id, true));
    }

    private static double Total(BuildSnapshot build, string target, ImmutableDictionary<string, string>? settings = null, string first = "", string second = "")
    {
        var skills = first.Length > 0;
        if (skills) { build = build.WithActiveSkillSelection("skill_slot_1", first).WithActiveSkillSelection("skill_slot_2", second); }
        var context = Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", skills ? "10" : "0").SetItems(settings ?? ImmutableDictionary<string, string>.Empty);
        return Math.Round(DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, context, new()
        {
            Duration = 120,
            Mode = SimulationMode.Random,
            Iterations = 40,
            Seed = 1,
            DriveSimpleBuffs = true,
            Distance = 10,
            IncludeSkills = skills,
            IncludeIncoming = skills
        }, cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean);
    }

    private static ImmutableDictionary<string, string> With(string key, string value) => ImmutableDictionary<string, string>.Empty.Add(key, value);

    [Theory]
    [InlineData(M700, "50", "5", 272_334, 283_839)]
    [InlineData(M700, "50", "6", 299_230, 308_185)]
    [InlineData(M700, "50", "4", 264_003, 264_106)]
    [InlineData(Uic15, "30", "6", 465_967, 482_689)]
    [InlineData(Uic15, "30", "4", 394_778, 398_769)]
    public void OneInTheHeadIsAsShadeTechFound(string weapon, string headshots, string target, double without, double with) =>
        Assert.Equal((without, with), (Total(Specialized("sharpshooter_one_in_the_head", 0, weapon), target, With("practical_headshot_share", headshots)),
            Total(Specialized("sharpshooter_one_in_the_head", 5, weapon), target, With("practical_headshot_share", headshots))));

    [Theory]
    [InlineData("gunner_coupler", 3, Acr, "", 311_302, 323_817)]
    [InlineData("gunner_coupler", 3, M700, "", 227_673, 237_554)]
    [InlineData("gunner_coupler", 3, Stoner, "", 388_445, 392_365)]
    [InlineData("gunner_barrage", 1, Acr, "", 311_302, 316_783)]
    [InlineData("gunner_barrage", 1, Mp5, "", 314_729, 322_715)]
    [InlineData("gunner_emplacement", 1, Acr, "emplacement_active", 311_302, 322_658)]
    [InlineData("gunner_emplacement", 1, Acr, "", 311_302, 311_302)]
    public void TheGunnersNodesAreAsShadeTechFound(string node, int tiers, string weapon, string setting, double without, double with)
    {
        var settings = setting.Length > 0 ? With(setting, "true") : null;
        Assert.Equal((without, with), (Total(Specialized(node, 0, weapon), "4", settings), Total(Specialized(node, tiers, weapon), "4", settings)));
    }

    // Skills, with enemies hitting 10% of the time and six Gila Guard pieces.
    [Theory]
    [InlineData("technician_dismantling", 4, "target_mechanical", "skill_assault_turret", "skill_striker_drone", 541_701, 601_340)]
    [InlineData("survivalist_crunch_time", 1, "in_cover", "skill_blackout_seeker", "skill_the_howl", 331_390, 333_986)]
    public void TheSkillNodesAreAsShadeTechFound(string node, int tiers, string setting, string first, string second, double without, double with) =>
        Assert.Equal((without, with), (Total(Specialized(node, 0, [Acr, .. GilaGuard]), "4", With(setting, "true"), first, second),
            Total(Specialized(node, tiers, [Acr, .. GilaGuard]), "4", With(setting, "true"), first, second)));

    /// <summary>Only the highest tier counts: tier 1's fast reloads are the 6th and 11th, tier 2's the 5th, 9th and 13th, tier 3's the 4th, 7th, 10th and 13th.</summary>
    [Theory]
    [InlineData(1, new[] { 6, 11 })]
    [InlineData(2, new[] { 5, 9, 13 })]
    [InlineData(3, new[] { 4, 7, 10, 13 })]
    public void CouplerSpeedsTheReloadAfterItsCount(int tiers, int[] fast)
    {
        var result = DummyWeaponSimulator.Run(CommittedPack(), Specialized("gunner_coupler", tiers, Acr), Context.SetItem("weapon_slot", "primary_weapon"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true }, cancellationToken: TestContext.Current.CancellationToken);
        double[] Times(DummyEventKind kind) => [.. result.FirstFightEvents.Where(entry => entry.Kind == kind).Select(entry => entry.Time)];
        var reloads = Times(DummyEventKind.ReloadStarted).Zip(Times(DummyEventKind.ReloadCompleted), (start, end) => Math.Round(end - start, 2)).Take(13).ToArray();
        Assert.Equal(Enumerable.Range(1, 13).Select(count => fast.Contains(count) ? 1.27 : 1.91), reloads);
    }
}
