using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static BuildSnapshot R266M4Bare() =>
        BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_police_m4")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21));

    private protected static BuildSnapshot R266M4(string slot, string talent)
    {
        var build = R266M4Bare();
        if (slot == "chest") { build = build.WithEquipment("chest", "chest_n_5_11_tactical_chest"); }
        return build.WithTalentSelection(slot, "talent", talent);
    }

    private protected static ImmutableDictionary<string, string> Shares(string arms, string legs) =>
        Context.Add("practical_arm_share", arms).Add("practical_leg_share", legs);
}

/// <summary>
/// Body parts, from r266.candidate.1 (R266, ADR 0074): the arms and legs shares as settings, the MDR and 1886 families' 0.85
/// multipliers, the bodyParts row, the blend in the expected shot, and Trauma's, Breadbasket's and Adaptive Instincts' rules on the
/// part events. The fights reproduce ShadeTech's figures: 100 fights of 120 s, random unless named, seed 1, driven, target 1 at Normal
/// unless without targets, at shares of 0/0 and 30%/20%. The per-pellet stacks and Adaptive Instincts' body counter are
/// r268.candidate.1's (R268), with its figures but the shotgun's.
/// </summary>
public sealed class BodyPartsRowsTests : FightTests
{
    private static BuildSnapshot R266Mdr() =>
        BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_urban_mdr")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("critical_hit_damage_weapon_core", 0.34));

    private static DummyFightResult R266Fight(BuildSnapshot build, ImmutableDictionary<string, string> context, bool targets = true,
        SimulationMode mode = SimulationMode.Random)
    {
        var options = new DummyFightOptions { Duration = 120, Mode = mode, Iterations = 100, Seed = 1, DriveSimpleBuffs = mode == SimulationMode.Random };
        return targets
            ? DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, context.Add("enemy_target", "1").Add("enemy_difficulty", "1"), options,
                cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(CommittedPack(), build, context, options, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TheCommittedPackCarriesR266sRows()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal(new() { ArmShare = "body_hit_arm_share", LegShare = "body_hit_leg_share", ArmDamage = "weapon_arm_damage_multiplier", LegDamage = "weapon_leg_damage_multiplier" },
            pack.Simulation.BodyParts);
        var triggers = pack.Simulation.Triggers;
        Assert.All(triggers.Where(rule => rule.Key == "target_bleeding" && rule.Talent.Contains("trauma", StringComparison.Ordinal)), rule => Assert.Equal("torso_hit", rule.On));
        Assert.All(triggers.Where(rule => rule.Key == "breadbasket_stacks"), rule =>
        {
            Assert.Equal("torso_hit", rule.On);
            Assert.Equal("arm_hit", Assert.Single(rule.Also).On);
        });
        Assert.Equal(["leg_hit", "leg_hit"], triggers.Where(rule => rule.Key.StartsWith("chameleon_legshot", StringComparison.Ordinal)).Select(rule => rule.On));
        // The MDR and 1886 families, primary and secondary, take 0.85 on the arms and legs.
        Assert.Equal(12, pack.Items.Count(item => item.ID.EndsWith("urban_mdr", StringComparison.Ordinal) || item.ID.EndsWith("brain_break", StringComparison.Ordinal)
            || item.ID.EndsWith("vindicator", StringComparison.Ordinal) || item.ID.EndsWith("n_1886", StringComparison.Ordinal)
            || item.ID.EndsWith("the_virginian", StringComparison.Ordinal) || item.ID.EndsWith("diamondback", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("chest", "gear_talent_trauma", "0", "0", 214558.33)]
    [InlineData("chest", "gear_talent_trauma", "30", "20", 214454.61)]
    [InlineData("primary_weapon", "weapon_talent_breadbasket", "0", "0", 236703.42)]
    [InlineData("primary_weapon", "weapon_talent_breadbasket", "30", "20", 234300.41)]
    public void TheTalentsFollowTheirPartsAsShadeTechFound(string slot, string talent, string arms, string legs, double total)
    {
        Assert.Equal(total, Math.Round(R266Fight(R266M4(slot, talent), Shares(arms, legs)).TotalDps!.Mean, 2));
    }

    [Fact]
    public void TheCommittedPackCarriesR268sRows()
    {
        var triggers = CommittedPack().Pack.Simulation.Triggers;
        // Every stacks rule that gains on a hit location counts its pellets, and nothing else does.
        string[] locations = ["headshot", "body_hit", "torso_hit", "arm_hit", "leg_hit"];
        Assert.Equal(
            ["breadbasket_stacks", "breadbasket_stacks", "chameleon_bodyshot_count", "chameleon_headshot_count", "chameleon_legshot_count",
                "full_stop_stacks", "rifleman_stacks", "rifleman_stacks", "run_and_gun_stacks", "shakedown_stacks"],
            triggers.Where(rule => rule.PerPellet).Select(rule => rule.Key).Order(StringComparer.Ordinal));
        Assert.All(triggers.Where(rule => rule.Kind == "stacks" && (locations.Contains(rule.On) || rule.Also.Any(also => locations.Contains(also.On)))), rule => Assert.True(rule.PerPellet, rule.Key));
        var body = triggers.Single(rule => rule.Key == "chameleon_bodyshot_count");
        var arm = Assert.Single(body.Also);
        Assert.Equal(("torso_hit", "arm_hit", 1), (body.On, arm.On, arm.Gain));
        Assert.Equal("torso_hit", triggers.Single(rule => rule.Key == "chameleon_bodyshot_buff_active").On);
    }

    // The M870 Express with its cores, as the CLI's equipment operation fills them.
    private static BuildSnapshot R268M870() =>
        BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_m870_express")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("shotgun_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("damage_to_armor_weapon_core", 0.12))
            .WithTalentSelection("primary_weapon", "talent", "weapon_talent_breadbasket");

    [Theory]
    // ShadeTech's figures were 279,424.86 (54.23%, 1.399) and 278,461.67 (52.37%, 1.231), before a killing shot's later pellets stopped
    // sending the headshot that spends the stacks (2026-12-21).
    [InlineData("0", "0", 279690.31, 0.5415, 1.45)]
    [InlineData("30", "20", 278870.37, 0.5284, 1.285)]
    public void BreadbasketOnAShotgunStacksForEachPelletOnALivingEnemy(string arms, string legs, double total, double uptime, double stacks)
    {
        var fight = R266Fight(R268M870(), Shares(arms, legs));
        Assert.Equal(total, Math.Round(fight.TotalDps!.Mean, 2));
        var read = fight.TimedTriggerUptime["breadbasket_stacks"];
        Assert.Equal((uptime, stacks), (Math.Round(read.Fraction, 4), Math.Round(read.MeanStacks!.Value, 3)));
    }

    // The Chameleon with its fixed cores, mods and talent, as the CLI's equipment operation fills them.
    private static BuildSnapshot R266Chameleon() =>
        BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_chameleon")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21))
            .WithModSelection("primary_weapon", "magazine", "weapon_mod_magazine_chameleon_activcamo")
            .WithModSelection("primary_weapon", "muzzle", "weapon_mod_muzzle_chameleon_dampener")
            .WithModSelection("primary_weapon", "optics", "weapon_mod_optics_chameleon_optics")
            .WithModSelection("primary_weapon", "underbarrel", "weapon_mod_underbarrel_chameleon_grip")
            .WithTalentSelection("primary_weapon", "talent", "weapon_talent_adaptive_instincts");

    [Theory]
    [InlineData("0", "0", 297062.12, 0.6025, 0)]
    [InlineData("30", "20", 306064.30, 0.5165, 0.4085)]
    public void AdaptiveInstinctsEarnsItsBodyAndLegBonusesAsShadeTechFound(string arms, string legs, double total, double bodyUptime, double legUptime)
    {
        var fight = R266Fight(R266Chameleon(), Shares(arms, legs));
        Assert.Equal(total, Math.Round(fight.TotalDps!.Mean, 2));
        Assert.Equal(bodyUptime, Math.Round(fight.TimedTriggerUptime["chameleon_bodyshot_buff_active"].Fraction, 4));
        Assert.Equal(legUptime, Math.Round(fight.TimedTriggerUptime.TryGetValue("chameleon_legshot_buff_active", out var uptime) ? uptime.Fraction : 0, 4));
    }

    [Theory]
    [InlineData("0", "0", false, SimulationMode.Random, 329453.63)]
    [InlineData("30", "20", false, SimulationMode.Random, 313967.84)]
    [InlineData("0", "0", false, SimulationMode.Average, 331563.40)]
    [InlineData("30", "20", false, SimulationMode.Average, 316021.37)]
    [InlineData("0", "0", true, SimulationMode.Random, 208080.94)]
    [InlineData("30", "20", true, SimulationMode.Random, 202058.83)]
    [InlineData("0", "0", true, SimulationMode.Average, 207935.06)]
    [InlineData("30", "20", true, SimulationMode.Average, 207935.06)]
    public void TheMdrsLimbsTakeItsMultiplierAsShadeTechFound(string arms, string legs, bool targets, SimulationMode mode, double total)
    {
        Assert.Equal(total, Math.Round(R266Fight(R266Mdr(), Shares(arms, legs), targets, mode).TotalDps!.Mean, 2));
    }
}
