using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Fire damage's committed rows (FIRE_DAMAGE_HANDOFF.md): Jasinski takes nothing from three skills' direct hits and the Incendiary Grenade's.</summary>
public sealed class FireDamageRowsTests : FightTests
{
    private const string Stat = "enemy_target_fire_damage_factor", Output = "fire_damage_taken_factor", CompanySet = "gear_set_concentrated_company";

    // The committed pack with fire landing on everyone, as before these rows; explosive damage keeps its factor.
    private static readonly Lazy<CompiledPackExpressions> Before = new(() =>
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with
            {
                Skills = [.. pack.Simulation.Skills.Select(rule => rule.TargetFactor == Output ? rule with { TargetFactor = "" } : rule)],
                Grenades = [.. pack.Simulation.Grenades.Select(row => row.ReceiverFactor == Stat ? row with { ReceiverFactor = "" } : row)]
            }
        }).Compiled);
    });

    private static DummyFightResult Fight(CompiledPackExpressions pack, BuildSnapshot build, string target, string grenade = "") =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = 100,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = grenade.Length == 0,
                EnemiesAtOnce = 3,
                EnemySpacing = 4,
                Grenade = grenade.Length == 0 ? null : grenade,
                GrenadeUse = grenade.Length == 0 ? null : new() { When = SkillUseCondition.Ready }
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void ThreeSkillsAndOneGrenadeCarryIt()
    {
        var pack = CommittedPack();
        var rules = pack.Pack.Simulation.Skills.Where(rule => rule.TargetFactor == Output).Select(rule => rule.Skill).Order(StringComparer.Ordinal);
        Assert.Equal(["skill_airburst_seeker_mine", "skill_burn_sticky_bomb", "skill_firestarter_chem_launcher"], rules);
        Assert.Equal("grenade_incendiary", Assert.Single(pack.Pack.Simulation.Grenades, row => row.ReceiverFactor == Stat).Id);
        var build = R266M4Bare().WithActiveSkillSelection("skill_slot_1", "skill_burn_sticky_bomb");
        foreach (var target in Enumerable.Range(1, 20))
        {
            var outputs = BuildResolver.Resolve(pack, build, Context.SetItem("enemy_target", $"{target}")).ActiveSkillPreviews["skill_slot_1"].Outputs;
            Assert.Equal(target == 15 ? 0 : 1, outputs.Single(output => output.Id == Output).Value);
        }
    }

    [Theory]
    [InlineData("skill_burn_sticky_bomb", "", 317_533)]
    [InlineData("skill_firestarter_chem_launcher", "", 309_644)]
    [InlineData("skill_airburst_seeker_mine", "", 311_787)]
    [InlineData("skill_burn_sticky_bomb", "gear_talent_spark", 329_329)]
    [InlineData("skill_firestarter_chem_launcher", "gear_talent_spark", 332_394)]
    [InlineData("skill_airburst_seeker_mine", "gear_talent_spark", 334_560)]
    [InlineData("skill_burn_sticky_bomb", "gear_talent_tag_team", 324_678)]
    [InlineData("skill_firestarter_chem_launcher", "gear_talent_tag_team", 311_787)]
    [InlineData("skill_airburst_seeker_mine", "gear_talent_tag_team", 314_556)]
    [InlineData("skill_burn_sticky_bomb", CompanySet, 382_328, 365_711)]
    [InlineData("skill_firestarter_chem_launcher", CompanySet, 374_182, 365_711)]
    [InlineData("skill_airburst_seeker_mine", CompanySet, 376_774, 365_711)]
    public void JasinskiTakesNoneOfTheirHitsAsShadeTechFound(string skill, string wearing, double before, double after = 300_871)
    {
        var pack = CommittedPack().Pack;
        var build = R266M4Bare();
        if (wearing == CompanySet)
        {
            var items = pack.Sets.Single(entry => entry.ID == CompanySet).Items;
            foreach (var group in pack.Items.Where(item => items.Contains(item.ID)).GroupBy(item => item.Slot).Take(4)) { build = build.WithEquipment(group.Key, group.First().ID); }
        }
        else if (wearing.Length > 0) { build = WithTalent(pack, build, wearing); }
        build = build.WithActiveSkillSelection("skill_slot_1", skill);
        var (old, now) = (Fight(Before.Value, build, "15"), Fight(CommittedPack(), build, "15"));
        // What's left is the M4's own damage: the same with either talent, idle, and the set's with four pieces.
        Assert.Equal((before, after), (Math.Round(old.TotalDps!.Mean), Math.Round(now.TotalDps!.Mean)));
        Assert.Equal(0, now.SkillDps!.Total.Mean);
    }

    [Fact]
    public void TheIncendiaryGrenadeDealsHimNothingAndIsStillThrown()
    {
        var (old, now) = (Fight(Before.Value, R266M4Bare(), "15", "grenade_incendiary"), Fight(CommittedPack(), R266M4Bare(), "15", "grenade_incendiary"));
        // Three throws of 20 damage: the row is there so that fire is fire, not for its size.
        Assert.True(old.GrenadeDps!.Mean > 0);
        Assert.Equal(0, now.GrenadeDps!.Mean);
        Assert.True(now.GrenadeThrows > 0);
        Assert.Equal(old.GrenadeThrows, now.GrenadeThrows);
        // A bullet that kills deals a little of what the grenade no longer has.
        Assert.InRange(now.TotalDps!.Mean, old.TotalDps!.Mean - old.GrenadeDps.Mean, old.TotalDps.Mean);
    }

    [Theory]
    // The grenade's 20 damage was what these two heard on an enemy no burn lands on. Over the top's source doesn't count it; Sledgehammer's may (inference), and a grenade
    // hasn't renewed its mark since R289 (298,809 when it did).
    [InlineData("primary_weapon", "", "weapon_talent_sledgehammer", "sledgehammer_target_marked", 296_928)]
    [InlineData("gloves", "gloves_bloody_knuckles", "gear_talent_over_the_top", "seeing_red_active", 305_060)]
    public void AGrenadeHitThatDealsNothingStartsNoTalent(string slot, string item, string talent, string key, double before)
    {
        var build = (item.Length > 0 ? R266M4Bare().WithEquipment(slot, item) : R266M4Bare()).WithTalentSelection(slot, "talent", talent);
        var (old, now) = (Fight(Before.Value, build, "15", "grenade_incendiary"), Fight(CommittedPack(), build, "15", "grenade_incendiary"));
        Assert.Equal((before, 293_289), (Math.Round(old.TotalDps!.Mean), Math.Round(now.TotalDps!.Mean)));
        Assert.True(old.TimedTriggerUptime[key].Seconds > 0);
        Assert.Equal(0, now.TimedTriggerUptime[key].Seconds);
    }

    [Theory]
    [InlineData("skill_burn_sticky_bomb")]
    [InlineData("skill_firestarter_chem_launcher")]
    [InlineData("skill_airburst_seeker_mine")]
    public void AHunterTakesThemAsBefore(string skill)
    {
        var build = R266M4Bare().WithActiveSkillSelection("skill_slot_1", skill);
        Assert.Equal(Fight(Before.Value, build, "6").TotalDps!.Mean, Fight(CommittedPack(), build, "6").TotalDps!.Mean);
    }
}
