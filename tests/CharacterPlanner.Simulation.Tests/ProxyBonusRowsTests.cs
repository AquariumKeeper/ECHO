using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Precision Strike's bonus off the skills that are their own agent, and Restrained's on skills: the committed rows, on ShadeTech's figures (PROXY_BONUS_HANDOFF.md).</summary>
public sealed class ProxyBonusRowsTests : FightTests
{
    private const string Strike = "weapon_talent_precision_strike", PerfectStrike = "weapon_talent_perfect_precision_strike", Restrained = "weapon_talent_restrained", Factor = "own_agent_skill_factor";
    private static readonly string[] OwnAgents =
        ["skill_assault_turret", "skill_sniper_turret", "skill_incinerator_turret", "skill_striker_drone", "skill_bombardier_drone", "skill_explosive_seeker_mine",
         "skill_airburst_seeker_mine", "skill_cluster_seeker_mine", "skill_blackout_seeker"];

    // The committed pack as before these rows: Precision Strike on every skill, Restrained on none.
    private static readonly Lazy<CompiledPackExpressions> Before = new(() =>
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Talents = [.. pack.Talents.Select(talent => talent with
            {
                Modifiers = [.. talent.Modifiers.Where(modifier => modifier.Stat != Factor && !(talent.ID == Restrained && modifier.Stat == "skill_damage_multiplier"))]
            })]
        }).Compiled);
    });

    private static BuildSnapshot Weapon(string talent, string? skill)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack);
        if (talent == Restrained)
        {
            build = R220Build().WithEquipment("sidearm", "sidearm_tempest").WithTalentSelection("sidearm", "talent", Restrained).WithAttributeRoll("sidearm", "core_1", new AttributeRoll("pistol_damage_weapon_core", 0.15))
                .WithModSelection("sidearm", "magazine", "weapon_mod_magazine_tempest_magazine").WithModSelection("sidearm", "muzzle", "weapon_mod_muzzle_tempest_muzzle");
        }
        else
        {
            build = build.WithEquipment("primary_weapon", talent == Strike ? "primary_weapon_acr" : "primary_weapon_the_drill").WithTalentSelection("primary_weapon", "talent", talent)
                .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
                .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21));
        }
        return skill is null ? build : build.WithActiveSkillSelection("skill_slot_1", skill);
    }

    private static DummyFightResult Fight(CompiledPackExpressions pack, BuildSnapshot build, string hand, string target, string difficulty, string hitRate, DummyFightOptions options, int attackers = 1) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.SetItem("weapon_slot", hand).Add("enemy_target", target).Add("enemy_difficulty", difficulty).Add("enemy_hit_rate", hitRate)
                .Add("enemy_firing_share", "50").Add("enemy_attackers", attackers.ToString(CultureInfo.InvariantCulture)),
            options with { IncludeSkills = true, IncludeIncoming = true, Duration = 120, Mode = SimulationMode.Random, Iterations = 60, Seed = 1, DriveSimpleBuffs = true },
            cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("skill_assault_turret", Strike, 434_695, 430_464)]
    [InlineData("skill_striker_drone", Strike, 552_799, 544_699)]
    [InlineData("skill_sniper_turret", Strike, 441_729, 437_625)]
    [InlineData("skill_cluster_seeker_mine", Strike, 410_463, 407_606)]
    [InlineData("skill_stinger_hive", Strike, 395_314, 395_314)]
    [InlineData("skill_assault_turret", PerfectStrike, 424_074, 417_711)]
    [InlineData("skill_striker_drone", PerfectStrike, 540_907, 526_992)]
    [InlineData("skill_sniper_turret", PerfectStrike, 432_442, 426_691)]
    [InlineData("skill_cluster_seeker_mine", PerfectStrike, 394_433, 390_482)]
    [InlineData("skill_stinger_hive", PerfectStrike, 384_796, 384_796)]
    public void PrecisionStrikeInFightsIsAsShadeTechFound(string skill, string talent, double before, double now)
    {
        double Total(CompiledPackExpressions pack) => Math.Round(Fight(pack, Weapon(talent, skill), "primary_weapon", "5", "1", "0", new() { TargetDistances = [25, 15] }).TotalDps!.Mean);
        Assert.Equal((before, now), (Total(Before.Value), Total(CommittedPack())));
    }

    [Theory]
    [InlineData("skill_assault_turret", "4", "3", "50", 1, 40_036, 41_223)]
    [InlineData("skill_assault_turret", "1", "1", "75", 2, 15_623, 16_084)]
    [InlineData("skill_assault_turret", "4", "1", "75", 1, 67_572, 68_430)]
    [InlineData("skill_stinger_hive", "4", "1", "75", 1, 32_460, 32_508)]
    public void RestrainedInFightsIsAsShadeTechFound(string skill, string target, string difficulty, string hitRate, int attackers, double before, double now)
    {
        var build = Weapon(Restrained, skill).WithActiveSkillSelection("skill_slot_2", "skill_bulwark_shield");
        double Skills(CompiledPackExpressions pack) =>
            Math.Round(Fight(pack, build, "sidearm", target, difficulty, hitRate, new() { Distance = 15, IncludeShield = true }, attackers).SkillDps!.Total.Mean);
        Assert.Equal((before, now), (Skills(Before.Value), Skills(CommittedPack())));
    }

    [Theory]
    [InlineData(Strike, "precision_strike_active", "precision_strike_stacks", "2", 1.4, 1, 1.4)]
    [InlineData(PerfectStrike, "perfect_precision_strike_active", "perfect_precision_strike_stacks", "1", 1.35, 1, 1.35)]
    [InlineData(Restrained, "restrained_active", "", "", 1, 1.25, 1.25)]
    public void EachDamagingSkillTakesTheBonusItShould(string talent, string active, string stacks, string count, double before, double ownAgents, double others)
    {
        var context = Context.SetItem("weapon_slot", talent == Restrained ? "sidearm" : "primary_weapon");
        var on = context.Add(active, "true");
        if (stacks.Length > 0) { on = on.Add(stacks, count).Add("precision_strike_target_within_20m", "true"); }
        // Every number a skill's damage formula gives, burns and rates included.
        static bool Damages(ActiveSkillPreviewOutputDefinition output) => output.Formula.Contains("skill_damage_multiplier", StringComparison.Ordinal);
        var skills = CommittedPack().Pack.ActiveSkills.Where(skill => skill.PreviewOutputs.Any(Damages)).ToArray();
        Assert.Equal(23, skills.Length);
        Assert.Equal(40, skills.Sum(skill => skill.PreviewOutputs.Count(output => output.Formula.Contains(Factor, StringComparison.Ordinal))));
        foreach (var skill in skills)
        {
            var outputs = skill.PreviewOutputs.Where(Damages).Select(output => output.ID).ToHashSet(StringComparer.Ordinal);
            double[] Read(CompiledPackExpressions pack, ImmutableDictionary<string, string> settings) =>
                [.. BuildResolver.Resolve(pack, Weapon(talent, skill.ID), settings).ActiveSkillPreviews["skill_slot_1"].Outputs.Where(output => outputs.Contains(output.Id)).Select(output => output.Value)];
            void Check(CompiledPackExpressions pack, double want)
            {
                var (with, without) = (Read(pack, on), Read(pack, context));
                Assert.NotEmpty(without);
                Assert.Contains(without, value => value > 0);
                foreach (var (raised, plain) in with.Zip(without)) { Assert.Equal(plain * want, raised, 1e-6 * Math.Max(1, plain)); }
            }
            Check(Before.Value, before);
            Check(CommittedPack(), OwnAgents.Contains(skill.ID) ? ownAgents : others);
        }
    }

    [Fact]
    public void OnlyTheNineReadTheFactor() => Assert.Equal(OwnAgents.Order(StringComparer.Ordinal),
        CommittedPack().Pack.ActiveSkills.Where(skill => skill.PreviewOutputs.Any(output => output.Formula.Contains(Factor, StringComparison.Ordinal))).Select(skill => skill.ID).Order(StringComparer.Ordinal));
}
