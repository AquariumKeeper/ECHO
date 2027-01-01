using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0052, stage 3a and 3c: Camaraderie's gain at a marked death, its own plus one for each listed skill whose damage reached the
/// enemy since its mark began, and the note that a dummy never dies.</summary>
public sealed class MarkContributorTests : FightTests
{
    private const string Camaraderie = "gear_talent_camaraderie", CamaraderieStacks = "camaraderie_stacks", CamaraderieMark = "camaraderie_marked";

    private static SimTriggerDefinition CamaraderieMarkRule => new()
    {
        Talent = Camaraderie,
        Key = CamaraderieMark,
        On = "hit_pellet",
        Kind = "buff",
        Duration = 10,
        NoRenew = true,
        ResetOn = "target_death",
        LimitStat = "camaraderie_mark_limit",
        LimitBlocks = true
    };

    private static SimTriggerDefinition CamaraderieStackRule(params string[] skills) => new()
    {
        Talent = Camaraderie,
        Key = CamaraderieStacks,
        On = "target_death",
        Kind = "stacks",
        Max = 35,
        Gain = 1,
        WhileKey = CamaraderieMark,
        GainPerSkill = [.. skills],
        LossEvery = 10,
        Loss = [new() { Above = 0, Amount = 1 }],
        LossFromRise = true
    };

    private static DummyFightResult CamaraderieFight(CompiledPackExpressions pack, string skill, bool targets = true)
    {
        var build = SetBuild(pack.Pack, "gear_set_concentrated_company", 4).WithActiveSkillSelection("skill_slot_1", skill);
        var context = Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0");
        var options = new DummyFightOptions
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            IncludeIncoming = targets,
            IncludeSkills = true,
            DriveSimpleBuffs = true
        };
        return targets ? DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(pack, build, context, options with { IncludeSkills = false }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void AMarkedDeathGainsOnePlusEachListedSkillThatReachedItSinceItsMark()
    {
        var reached = new Dictionary<EnemyMarks, Dictionary<string, double>>();
        var held = new EnemyMarks();
        var state = new TimedBuffState([CamaraderieMarkRule with { LimitStat = "", LimitBlocks = false }, CamaraderieStackRule("turret", "drone") with { LossEvery = 600 }])
        {
            SkillsReached = (skills, since) => skills.Count(skill => reached.GetValueOrDefault(held)?.GetValueOrDefault(skill, double.NegativeInfinity) >= since)
        };
        int Stacks(double time) => int.Parse(state.Context(ImmutableDictionary<string, string>.Empty, time)[CamaraderieStacks], CultureInfo.InvariantCulture);
        void Hold(EnemyMarks marks, double time)
        {
            held = marks;
            state.HoldEnemy(marks, time);
        }
        var (a, b, c) = (new EnemyMarks(), new EnemyMarks(), new EnemyMarks());
        // a marked at 1 s; the turret and the drone reach it after, a hive (not listed) too: its death gains 1 + 2.
        Hold(a, 1);
        state.Fire("hit_pellet", 1);
        reached[a] = new() { ["turret"] = 1.5, ["drone"] = 2, ["hive"] = 2 };
        state.Fire("target_death", 3);
        Assert.Equal(3, Stacks(3));
        // b reached by the turret before its mark: only the wearer counts, 1.
        Hold(b, 4);
        reached[b] = new() { ["turret"] = 3.5 };
        state.Fire("hit_pellet", 4);
        state.Fire("target_death", 5);
        Assert.Equal(4, Stacks(5));
        // c never marked: its death gains nothing, whatever reached it.
        Hold(c, 6);
        reached[c] = new() { ["turret"] = 6, ["drone"] = 6 };
        state.Fire("target_death", 6);
        Assert.Equal(4, Stacks(6));
    }

    [Fact]
    public void TheCommittedPackMarksAndCountsTheDeployedAgents()
    {
        // R207's rows: the mark at weapon pellets, 10 s, not renewed, new enemies unmarked at the limit; the stacks at marked deaths, one more
        // for each listed skill, losing one every 10 s from their rise. The nine deal their damage as their own agent; the six that deal it as the
        // player came off on the owner's call (R287).
        var triggers = CommittedPack().Pack.Simulation.Triggers;
        var mark = Assert.Single(triggers, rule => rule.Key == CamaraderieMark);
        Assert.Equal(CamaraderieMarkRule, mark);
        var stacks = Assert.Single(triggers, rule => rule.Key == CamaraderieStacks);
        Assert.Equal(
            ["skill_assault_turret", "skill_incinerator_turret", "skill_sniper_turret", "skill_striker_drone", "skill_bombardier_drone",
             "skill_explosive_seeker_mine", "skill_airburst_seeker_mine", "skill_cluster_seeker_mine", "skill_blackout_seeker"],
            stacks.GainPerSkill);
        Assert.Equal(CamaraderieStackRule([.. stacks.GainPerSkill]) with { Loss = stacks.Loss, GainPerSkill = stacks.GainPerSkill }, stacks);
        Assert.Equal([(0, 1)], stacks.Loss.Select(step => (step.Above, step.Amount)));
        Assert.Contains(CommittedPack().Pack.Selectors, selector => selector.ID == CamaraderieMark && selector.Values.SequenceEqual(["true"]));
    }

    [Fact]
    public void ATurretThatReachesTheMarkedEnemiesGainsMore()
    {
        // The same turret fight gains more with the committed list than with none, the wearer's 1 alone; a sticky bomb, not listed, gains the
        // same either way.
        var unlisted = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(CommittedPack().Pack with
        {
            Simulation = CommittedPack().Pack.Simulation with
            {
                Triggers = [.. CommittedPack().Pack.Simulation.Triggers.Select(rule => rule.Key == CamaraderieStacks ? rule with { GainPerSkill = [] } : rule)]
            }
        }).Compiled);
        double? Stacks(CompiledPackExpressions pack, string skill) => CamaraderieFight(pack, skill).TimedTriggerUptime[CamaraderieStacks].MeanStacks;
        Assert.True(Stacks(unlisted, "skill_assault_turret") > 0);
        Assert.True(Stacks(CommittedPack(), "skill_assault_turret") > Stacks(unlisted, "skill_assault_turret"));
        Assert.Equal(Stacks(unlisted, "skill_explosive_sticky_bomb"), Stacks(CommittedPack(), "skill_explosive_sticky_bomb"));
    }

    [Theory]
    // SKILL_LISTS_HANDOFF.md: unlisted, 363,882 and 25.9 stacks.
    [InlineData("skill_striker_drone", "1", "1", 372_443, 30.8)]
    // R287, the six skills off the list. On it: 425,153, 336,182, 332,459, 334,431 and 322,821.
    // ShadeTech's 419,374 had a shell's bleed on enemies no shell had hit yet.
    [InlineData("skill_artillery_turret", "1", "1", 419_940, 22.8)]
    [InlineData("skill_stinger_hive", "1", "1", 327_425, 24.5)]
    [InlineData("skill_leech_hive", "1", "1", 327_850, 24.5)]
    [InlineData("skill_gas_bomber_drone", "1", "1", 324_258, 24.2)]
    [InlineData("skill_burster_firefly", "1", "1", 322_683, 23.2)]
    [InlineData("skill_demolisher_firefly", "1", "1", 316_206, 23.6)]
    // R287_HANDOFF.md, a Hunter, which takes half of the explosions too (R286).
    // ShadeTech's 521,537 had a shell's bleed on enemies no shell had hit yet.
    [InlineData("skill_artillery_turret", "6", "1", 521_507, 0.5)]
    public void TheSkillsCountAsShadeTechFound(string skill, string target, string difficulty, double total, double stacks)
    {
        // Four pieces of Concentrated Company, three enemies 4 m apart.
        var pack = CommittedPack();
        var build = R266M4Bare();
        var items = pack.Pack.Sets.Single(entry => entry.ID == "gear_set_concentrated_company").Items;
        foreach (var group in pack.Pack.Items.Where(item => items.Contains(item.ID)).GroupBy(item => item.Slot).Take(4)) { build = build.WithEquipment(group.Key, group.First().ID); }
        var fight = DummyWeaponSimulator.RunAgainstTargets(pack, build.WithActiveSkillSelection("skill_slot_1", skill),
            Context.Add("enemy_target", target).Add("enemy_difficulty", difficulty).Add("enemy_hit_rate", "0"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 100, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, EnemiesAtOnce = 3, EnemySpacing = 4 },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(total, fight.TotalDps!.Mean, 0.5);
        Assert.Equal(stacks, fight.TimedTriggerUptime[CamaraderieStacks].MeanStacks!.Value, 0.05);
    }

    [Fact]
    public void ADummyNeverDiesSoTheStacksStayAtZero()
    {
        var dummy = CamaraderieFight(CommittedPack(), "skill_assault_turret", targets: false);
        Assert.Contains("Camaraderie gains only from marked deaths, and a dummy never dies, so its stacks stay at 0", dummy.Limitations);
        Assert.Equal(0, dummy.TimedTriggerUptime[CamaraderieStacks].MeanStacks);
        Assert.DoesNotContain(CamaraderieFight(CommittedPack(), "skill_assault_turret").Limitations, note => note.Contains("a dummy never dies", StringComparison.Ordinal));
    }
}
