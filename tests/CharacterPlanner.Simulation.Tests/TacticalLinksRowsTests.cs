using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Expressions;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>R292: what a party member's tactical link gives the build, on ShadeTech's figures (TACTICAL_LINKS_HANDOFF.md).</summary>
public sealed class TacticalLinksRowsTests : FightTests
{
    private const string Acr = "primary_weapon_acr", Carbon = "primary_weapon_m700_carbon";
    private const string Demolitionist = "demolitionist_tactical_link", Sharpshooter = "sharpshooter_tactical_link", Survivalist = "survivalist_tactical_link", Firewall = "firewall_tactical_link";
    private static readonly ImmutableArray<string> All = [Demolitionist, Sharpshooter, Survivalist, Firewall];

    /// <summary>The weapon and six Gila Guard pieces, beside <paramref name="members"/> members entered by hand who each have <paramref name="links"/> ticked.</summary>
    private static BuildSnapshot Beside(string weapon, bool turret, int members, params ImmutableArray<string> links)
    {
        var build = FixedBuild(weapon, "mask_gila_guard_mask", "chest_gila_guard_chest", "backpack_gila_guard_backpack", "gloves_gila_guard_gloves", "holster_gila_guard_holster", "knees_gila_guard_kneepads");
        if (turret) { build = build.WithActiveSkillSelection("skill_slot_1", "skill_assault_turret"); }
        var pack = CommittedPack();
        var effects = links.Select(link =>
        {
            var values = PartyEffectSelection.Evaluate(pack, PartyEffectSelection.Definitions(pack.Pack)[link], new EvaluationScope { Curves = pack.Pack.Curves });
            return new PartyEffect(link, values.ToImmutableDictionary(value => value.Stat, value => value.Value), true);
        }).ToImmutableArray();
        return build.WithParty([.. Enumerable.Range(1, members).Select(member => new PartyMember($"Ally {member}", "", 0, effects))]);
    }

    private static DummyFightResult Fight(BuildSnapshot build, string outOfCover) => DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
        Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "10").SetItem("enemy_out_of_cover", outOfCover), new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 30,
            Seed = 1,
            DriveSimpleBuffs = true,
            Distance = 10,
            IncludeSkills = true,
            IncludeIncoming = true
        }, cancellationToken: TestContext.Current.CancellationToken);

    private static double Total(BuildSnapshot build, string outOfCover = "1") => Math.Round(Fight(build, outOfCover).TotalDps!.Mean);

    [Theory]
    [InlineData(Acr, false, 357_239)]
    [InlineData(Acr, true, 438_249)]
    [InlineData(Carbon, false, 253_543)]
    public void WithoutATickNothingMoves(string weapon, bool turret, double expected)
    {
        var build = Beside(weapon, turret, 1);
        Assert.Equal((expected, expected), (Total(build), Total(build, "0")));
    }

    [Theory]
    [InlineData(Acr, false, Demolitionist, 374_543)]
    [InlineData(Acr, false, Sharpshooter, 363_262)]
    [InlineData(Acr, false, Survivalist, 392_762)]
    [InlineData(Acr, false, Firewall, 392_762)]
    [InlineData(Acr, true, Demolitionist, 452_996)]
    [InlineData(Acr, true, Sharpshooter, 443_008)]
    [InlineData(Acr, true, Survivalist, 477_045)]
    [InlineData(Acr, true, Firewall, 477_045)]
    [InlineData(Carbon, false, Demolitionist, 264_664)]
    [InlineData(Carbon, false, Sharpshooter, 260_477)]
    [InlineData(Carbon, false, Survivalist, 281_649)]
    [InlineData(Carbon, false, Firewall, 281_649)]
    public void ATickedLinkGivesWhatShadeTechFound(string weapon, bool turret, string link, double expected) =>
        Assert.Equal((expected, expected), (Total(Beside(weapon, turret, 1, link)), Total(Beside(weapon, turret, 2, link))));

    [Fact]
    public void AllFourWorkTogether() => Assert.Equal((555_066, 555_066), (Total(Beside(Acr, true, 1, All)), Total(Beside(Acr, true, 2, All))));

    /// <summary>The Demolitionist's counts only against a target out of cover.</summary>
    [Fact]
    public void TheDemolitionistsNeedsATargetOutOfCover() => Assert.Equal(357_239, Total(Beside(Acr, false, 1, Demolitionist), "0"));

    /// <summary>Survivalist's and Firewall's raise the turret's own damage.</summary>
    [Fact]
    public void TheTurretGainsFromTheTwoFactors()
    {
        double Skill(params ImmutableArray<string> links) => Math.Round(Fight(Beside(Acr, true, 1, links), "1").SkillDps!.Total.Mean);
        Assert.Equal((83_901, 92_264, 92_264), (Skill(), Skill(Survivalist), Skill(Firewall)));
    }

    /// <summary>The two are factors of their own, beside each other and Glass Cannon's 1.25.</summary>
    [Fact]
    public void TheTwoFactorsMultiply()
    {
        (double Weapon, double Skill) Factors(BuildSnapshot build)
        {
            var stats = BuildResolver.Resolve(CommittedPack(), build, Context.SetItem("weapon_slot", "primary_weapon")).Calculation.Stats;
            return (Math.Round(stats["weapon_damage_multiplier"], 9), Math.Round(stats["skill_damage_multiplier"], 9));
        }
        BuildSnapshot Glass(BuildSnapshot build) => build.WithTalentSelection("chest", "talent", "gear_talent_glass_cannon");
        Assert.Equal((1, 1), Factors(Beside(Acr, true, 1)));
        Assert.Equal((1.21, 1.21), Factors(Beside(Acr, true, 1, All)));
        Assert.Equal((1.25, 1.25), Factors(Glass(Beside(Acr, true, 1))));
        Assert.Equal((1.5125, 1.5125), Factors(Glass(Beside(Acr, true, 1, All))));
    }

    /// <summary>A member's own build offers its link while the node is allocated, at no gain to that member.</summary>
    [Theory]
    [InlineData("demolitionist", "demolitionist_demolitionist_tactical_link_tier_1", Demolitionist, "dtoc", .05)]
    [InlineData("sharpshooter", "sharpshooter_sharpshooter_tactical_link_tier_1", Sharpshooter, "headshot_damage", .1)]
    [InlineData("survivalist", "survivalist_survivalist_tactical_link_tier_1", Survivalist, "party_survivalist_link", .1)]
    [InlineData("firewall", "firewall_firewall_tactical_link_tier_1", Firewall, "party_firewall_link", .1)]
    public void AMembersBuildOffersItsLink(string specialization, string node, string link, string stat, double value)
    {
        var without = FixedBuild(Acr).WithSpecialization(specialization);
        var with = without.WithSpecializationNode(node, true);
        Assert.Empty(PartyEffectSelection.EffectsOf(CommittedPack(), without));
        var offered = Assert.Single(PartyEffectSelection.EffectsOf(CommittedPack(), with));
        Assert.Equal((link, new AllyModifier(stat, value)), (offered.Id, Assert.Single(offered.Modifiers)));
        Assert.Equal(BuildResolver.Resolve(CommittedPack(), without, Context).Calculation.Stats[stat], BuildResolver.Resolve(CommittedPack(), with, Context).Calculation.Stats[stat]);
    }
}
