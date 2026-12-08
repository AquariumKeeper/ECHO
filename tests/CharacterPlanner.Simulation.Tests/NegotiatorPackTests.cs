using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0042: Hostile Negotiations' rows (R183, on R181's readings): a mark on each critical pellet held on each enemy, limited by crowd_control_mark_limit; a share
/// of crowd_control_transfer_percent to the other marked enemies; and a stack of negotiator_chd_stacks for each marked death.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string NegotiatorSet = "gear_set_negotiator_s_dilemma", NegotiatorTalent = "gear_talent_crowd_control", NegotiatorMark = "hostile_negotiations_marked";

    private static readonly SimTriggerDefinition[] NegotiatorRules =
    [
        new() { Talent = NegotiatorTalent, Key = NegotiatorMark, On = "crit_pellet", Kind = "buff", Duration = 20, ResetOn = "target_death", LimitStat = "crowd_control_mark_limit" },
        new() { Talent = NegotiatorTalent, Key = "negotiator_chd_stacks", On = "target_death", Kind = "stacks", Max = 10, WhileKey = NegotiatorMark }
    ];

    // The committed pack, with Hostile Negotiations' rules or share changed if asked.
    private static GamePack NegotiatorRows(Func<SimTriggerDefinition, SimTriggerDefinition>? change = null, Func<SimShareDefinition, SimShareDefinition>? share = null)
    {
        var pack = CommittedPack().Pack;
        return pack with
        {
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Talent == NegotiatorTalent && change is not null ? change(rule) : rule)],
                Shares = [.. pack.Simulation.Shares.Select(row => share?.Invoke(row) ?? row)]
            }
        };
    }

    [Fact]
    public void TheCommittedNegotiatorRowsAreR183s()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal(NegotiatorRules, pack.Simulation.Triggers.Where(rule => rule.Talent == NegotiatorTalent));
        Assert.Equal([new SimShareDefinition { Talent = NegotiatorTalent, On = "crit_pellet", Key = NegotiatorMark, Share = "crowd_control_transfer_percent" }], pack.Simulation.Shares);
        Assert.Equal(["true"], pack.Selectors.Single(selector => selector.ID == NegotiatorMark).Values);
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == NegotiatorTalent).Coverage!.Status);
    }

    [Fact]
    public void TheShareAndMarkLimitFieldsAreChecked()
    {
        var pack = NegotiatorRows();
        Assert.Empty(PackValidator.Validate(pack).Diagnostics);
        var loaded = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(pack)).Compiled).Pack.Simulation;
        Assert.Equal("crowd_control_mark_limit", loaded.Triggers.Single(rule => rule.Key == NegotiatorMark).LimitStat);
        Assert.Equal(pack.Simulation.Shares, loaded.Shares);
        Assert.Contains(NegotiatorTalent, loaded.RuleTalents);
        // Its coverage names the share among the talent's channels.
        var coverage = Core.Engine.EffectCoverage.Describe(pack, SetBuild(pack, NegotiatorSet, 4), Context).Talents.Single(talent => talent.Talent == NegotiatorTalent);
        Assert.Equal([NegotiatorTalent], coverage.Channels.Single(channel => channel.Kind == Core.Engine.EffectCoverage.TalentShare).Sources);
        void Refused(string code, string field, GamePack changed) =>
            Assert.Contains(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Path.EndsWith("." + field, StringComparison.Ordinal));
        // A limit needs a buff held on each enemy, and a declared stat.
        Refused("bad-sim-trigger", "limitStat", NegotiatorRows(rule => rule.Key == NegotiatorMark ? rule with { ResetOn = "" } : rule));
        Refused("bad-sim-trigger", "limitStat", NegotiatorRows(rule => rule.Key == NegotiatorMark ? rule with { LimitStat = "nowhere" } : rule));
        Refused("bad-sim-trigger", "limitStat", NegotiatorRows(rule => rule.Key == "negotiator_chd_stacks" ? rule with { LimitStat = "crowd_control_mark_limit" } : rule));
        // A share goes on crit_pellet, on its talent's own buff held on each enemy, sized by a declared stat, one to a talent.
        Refused("bad-sim-share", "on", NegotiatorRows(share: row => row with { On = "crit" }));
        Refused("bad-sim-share", "key", NegotiatorRows(share: row => row with { Key = "negotiator_chd_stacks" }));
        Refused("bad-sim-share", "key", NegotiatorRows(rule => rule.Key == NegotiatorMark ? rule with { ResetOn = "" } : rule));
        Refused("bad-sim-share", "key", NegotiatorRows(rule => rule.Key == NegotiatorMark ? rule with { Talent = "gear_talent_red_white_and_blue" } : rule));
        Refused("bad-sim-share", "talent", NegotiatorRows(share: row => row with { Talent = "nobody" }));
        Refused("unknown-stat", "share", NegotiatorRows(share: row => row with { Share = "nowhere" }));
        var twice = NegotiatorRows();
        Refused("bad-sim-share", "talent", twice with { Simulation = twice.Simulation with { Shares = [.. twice.Simulation.Shares, .. twice.Simulation.Shares] } });
    }

    [Fact]
    public void HostileNegotiationsSharesAndStacksInAGroup()
    {
        // The set's four pieces against three enemies, 3 s on each: crits share 65% of what they dealt to the other marked enemies, which outlive the
        // visit here, and Critical Measures' 122% shares more. Where enemies die, marked deaths drive the stacks the set reads.
        var pack = CommittedPack();
        var lasting = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        { Stats = [.. pack.Pack.Stats.Select(stat => stat.ID == "enemy_target_health" ? stat with { Formula = "1000000000" } : stat)] }).Compiled);
        var build = SetBuild(pack.Pack, NegotiatorSet, 4);
        DummyFightResult Fight(Core.Builds.BuildSnapshot snapshot, int? enemies, bool tough = false) => DummyWeaponSimulator.RunAgainstTargets(tough ? lasting : pack, snapshot,
            Context.Add("enemy_target", "3").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100"), new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 2,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                EnemiesAtOnce = enemies,
                FocusSeconds = enemies is null ? null : 3,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);
        var group = Fight(build, 3, tough: true);
        Assert.True(group.TalentDps!.Mean > 0);
        Assert.True(group.TimedTriggerUptime[NegotiatorMark].Seconds > 0);
        // Nobody dies, so no stacks.
        Assert.Equal(0, group.TimedTriggerUptime["negotiator_chd_stacks"].MeanStacks);
        var measures = Fight(WithTalent(pack.Pack, build, "gear_talent_critical_measures"), 3, tough: true);
        Assert.True(measures.TalentDps!.Mean > group.TalentDps.Mean);
        // Enemies that die drive the stacks.
        Assert.True(Fight(build, 3).TimedTriggerUptime["negotiator_chd_stacks"].MeanStacks > 5);
        // One enemy at a time, nothing is shared, but every crit kill still gives a stack.
        var alone = Fight(build, null);
        Assert.Null(alone.TalentDps);
        Assert.True(alone.TimedTriggerUptime["negotiator_chd_stacks"].MeanStacks > 0);
    }
}
