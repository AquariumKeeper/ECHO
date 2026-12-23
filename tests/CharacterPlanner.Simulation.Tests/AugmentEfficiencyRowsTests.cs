using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Augment Efficiency, from r249.candidate.1 (R249): each augment's stat as (1 + Augment Efficiency) times the sum its Prototype items add to.
/// Since r254.candidate.1 (R254, ADR 0068 call 19) Efficiency is the sum of four inputs, one a source, in place of R249's single total. The
/// fights reproduce ShadeTech's figures: the M4 and 5.11 Tactical's six pieces, random mode, seed 1, 120 s, driven, at Normal, every shot of
/// the player's hitting, no headshots, normal enemies one at a time under enemy fire.
/// </summary>
public sealed class AugmentEfficiencyRowsTests : FightTests
{
    private static readonly string[] AugmentNames = ["echo", "paradox", "synesthesia", "amalgam", "anomaly", "quantum", "atomize", "trapper", "entropy"];

    /// <summary>R249's totals, in percent, set through R254's inputs: none of them adds Critical Hit Damage but the Optimizer's 6%.</summary>
    private static ImmutableDictionary<string, string> WithEfficiency(ImmutableDictionary<string, string> context, string percent) => percent switch
    {
        "0" => context,
        "4" => context.Add("augment_core_stage5_percent", "4"),
        "6" => context.Add("augment_optimizer_count", "1"),
        "12" => context.Add("augment_tuner_layout", "1"),
        "20" => context.Add("augment_core_stage5_percent", "20"),
        "26" => context.Add("augment_core_stage5_percent", "20").Add("augment_track_v", "1"),
        _ => throw new ArgumentOutOfRangeException(nameof(percent), percent, null)
    };

    private static DummyFightResult R249Fight(BuildSnapshot build, string hits, string efficiency, bool skills = false, int iterations = 1) =>
        DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, WithEfficiency(Context.Add("enemy_difficulty", "1").Add("practical_hit_rate", "100")
            .Add("practical_headshot_share", "0").Add("prototype_activity", "0").Add("enemy_target", "3").Add("enemy_hit_rate", hits), efficiency),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeSkills = skills,
                IncludeIncoming = true
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void TheCommittedPackCarriesR249AndR254sRows()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal("0.06 * context_value('augment_optimizer_count') + 0.12 * context_value('augment_tuner_layout') + "
            + "context_value('augment_core_stage5_percent') / 100 * (1 + 0.3 * context_value('augment_track_v'))",
            pack.Stats.Single(stat => stat.ID == "augment_efficiency").Formula);
        Assert.Equal("0.035 * context_value('augment_optimizer_count')", pack.Stats.Single(stat => stat.ID == "critical_hit_damage").Formula);
        Assert.DoesNotContain(pack.NumericContextInputs, input => input.ID == "augment_efficiency_percent");
        Assert.Equal([("augment_optimizer_count", 0d, 6d, 1d), ("augment_tuner_layout", 0d, 1d, 1d), ("augment_core_stage5_percent", 0d, 20d, 1d), ("augment_track_v", 0d, 1d, 1d)],
            pack.NumericContextInputs.Where(input => input.ID is "augment_optimizer_count" or "augment_tuner_layout" or "augment_core_stage5_percent" or "augment_track_v")
                .Select(input => (input.ID, input.Min, input.Max, input.Step)));
        Assert.Equal(AugmentNames.Select(name => $"augment_{name}_sum").Order(StringComparer.Ordinal),
            pack.Prototype!.Augments.Select(augment => augment.Stat).Order(StringComparer.Ordinal));
        foreach (var name in AugmentNames)
        {
            Assert.Equal($"(1 + augment_efficiency) * augment_{name}_sum", pack.Stats.Single(stat => stat.ID == $"augment_{name}").Formula);
            Assert.Equal("0", pack.Stats.Single(stat => stat.ID == $"augment_{name}_sum").Formula);
        }
    }

    [Theory]
    [InlineData("augment_echo", 1, 1, new[] { 1.2, 1.248, 1.272, 1.344, 1.44, 1.512 })]
    [InlineData("augment_paradox", 10, 7, new[] { 42.0, 43.68, 44.52, 47.04, 50.4, 52.92 })]
    [InlineData("augment_synesthesia", 10, 1, new[] { 14.0, 14.56, 14.84, 15.68, 16.8, 17.64 })]
    [InlineData("augment_quantum", 10, 7, new[] { 30.1, 31.304, 31.906, 33.712, 36.12, 37.926 })]
    [InlineData("augment_anomaly", 10, 1, new[] { 8.5, 8.84, 9.01, 9.52, 10.2, 10.71 })]
    [InlineData("augment_atomize", 10, 7, new[] { 150.5, 156.52, 159.53, 168.56, 180.6, 189.63 })]
    [InlineData("augment_trapper", 1, 1, new[] { 5.0, 5.2, 5.3, 5.6, 6.0, 6.3 })]
    public void EachAugmentStatScalesAsShadeTechFound(string augment, long level, int copies, double[] percents)
    {
        var pack = CommittedPack();
        var build = R227Build("primary_weapon_police_m4");
        build = AugmentSlots.Take(copies).Aggregate(build, (next, slot) => next.WithPrototype(slot, new(next.Equipment[slot], augment, level)));
        string[] efficiencies = ["0", "4", "6", "12", "20", "26"];
        var values = efficiencies.Select(efficiency => BuildResolver.Resolve(pack, build, WithEfficiency(Context.Add("prototype_activity", "0"), efficiency))
            .Calculation.Stats[augment]);
        Assert.Equal(percents, values.Select(value => Math.Round(value * 100, 6)));
    }

    /// <summary>R254's table: Echo at level 10 on the mask or all seven slots, with each source, and the Optimizer's Critical Hit Damage.</summary>
    [Theory]
    [InlineData(0, 0, 0, 0, 0, 0.03, 0.21, 0, 0.25)]
    [InlineData(2, 0, 0, 0, 0.12, 0.0336, 0.2352, 0.07, 0.32)]
    [InlineData(0, 1, 0, 0, 0.12, 0.0336, 0.2352, 0, 0.25)]
    [InlineData(0, 0, 20, 0, 0.20, 0.036, 0.252, 0, 0.25)]
    [InlineData(0, 0, 20, 1, 0.26, 0.0378, 0.2646, 0, 0.25)]
    [InlineData(5, 1, 20, 1, 0.68, 0.0504, 0.3528, 0.175, 0.425)]
    public void EfficiencyBySourceAsShadeTechFound(int optimizers, int tuner, int segment, int trackV, double efficiency, double mask, double seven,
        double critical, double weaponCritical)
    {
        var pack = CommittedPack();
        var context = Context.Add("enemy_target", "3").Add("enemy_difficulty", "1").Add("practical_headshot_share", "0").Add("practical_hit_rate", "100")
            .Add("augment_optimizer_count", optimizers.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Add("augment_tuner_layout", tuner.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Add("augment_core_stage5_percent", segment.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Add("augment_track_v", trackV.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var build = R227Build("primary_weapon_police_m4");
        var onMask = BuildResolver.Resolve(pack, WithAugment(build, "augment_echo", "mask"), context).Calculation.Stats;
        var onSeven = BuildResolver.Resolve(pack, WithAugment(build, "augment_echo", AugmentSlots), context).Calculation.Stats;
        Assert.Equal((efficiency, mask, seven, critical, weaponCritical),
            (Math.Round(onMask["augment_efficiency"], 6), Math.Round(onMask["augment_echo"], 6), Math.Round(onSeven["augment_echo"], 6),
                Math.Round(onMask["critical_hit_damage"], 6), Math.Round(onMask["weapon_total_critical_hit_damage"], 6)));
    }

    [Theory]
    [InlineData("0", 44056, 321259)]
    [InlineData("12", 49060, 320715)]
    [InlineData("26", 57550, 327895)]
    public void EchoRisesWithEfficiencyAsShadeTechFound(string efficiency, double talent, double total)
    {
        var build = WithAugment(R227Build("primary_weapon_police_m4"), "augment_echo", AugmentSlots);
        var fight = R249Fight(build, "3", efficiency);
        Assert.Equal((talent, total), (Math.Round(fight.TalentDps!.Mean), Math.Round(fight.TotalDps!.Mean)));
    }

    [Theory]
    [InlineData("0", 26.68, 66362)]
    [InlineData("12", 29.08, 72998)]
    [InlineData("26", 29.08, 72998)]
    public void QuantumRisesWithEfficiencyAsShadeTechFound(string efficiency, double down, double total)
    {
        var fight = R249Fight(R248Quantum("seven"), "50", efficiency);
        Assert.Equal((down, total), (Math.Round(fight.Incoming!.TimeToDown!.Mean, 2), Math.Round(fight.TotalDps!.Mean)));
    }

    [Theory]
    [InlineData(false, "0", 81042, 20.89, 15167, 63645, null)]
    [InlineData(true, "0", 81851, 20.89, 15247, 63684, 18.09)]
    [InlineData(false, "26", 104956, 21.18, 15375, 66030, null)]
    [InlineData(true, "26", 106003, 21.18, 15457, 66093, 18.38)]
    public void AnomalyWithEmpathicResolveAsShadeTechFound(bool empathic, string efficiency, double armor, double down, double skill, double total, double? on)
    {
        var build = R247Build("mask");
        if (empathic) { build = build.WithTalentSelection("chest", "talent", "gear_talent_empathic_resolve"); }
        var fight = R249Fight(build, "50", efficiency, skills: true);
        var incoming = fight.Incoming!;
        Assert.Equal((armor, down, skill, total), (Math.Round(incoming.ArmorRepaired), Math.Round(incoming.TimeToDown!.Mean, 2),
            Math.Round(fight.SkillDps!.Total.Mean), Math.Round(fight.TotalDps!.Mean)));
        Assert.Equal(on, fight.TimedTriggerUptime.TryGetValue("empathic_resolve_self_repair", out var uptime) ? Math.Round(uptime.Seconds, 2) : null);
    }
}
