using System.Globalization;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0042: a buff held on each enemy with a limit across enemies (limitStat), the first to gain it dropped when it's reached, and a share of each critical
/// pellet's dealt damage to every other enemy holding it (simulation.shares). Here every pellet is critical and deals 10, so each share is 10 times the share.
/// </summary>
public sealed partial class IncomingFightTests
{
    private static SimTriggerDefinition LimitedMark(double duration) =>
        new() { Talent = "test", Key = "buff", On = "crit_pellet", Kind = "buff", Duration = duration, ResetOn = "target_death", LimitStat = "mark_limit" };

    private static (CompiledPackExpressions Pack, BuildSnapshot Build) Negotiator(double limit, double share = 0.5, double duration = 20, double health = 1000000,
        bool stacks = false, int pellets = 1, double crit = 1)
    {
        static string Text(double value) => value.ToString(CultureInfo.InvariantCulture);
        // With two pellets a shot's critical pellets deal 10 each and its others 5.
        (string, string)[] split = pellets == 1 ? [] : [("equipped_weapon_pellets", Text(pellets)), ("equipped_weapon_damage", Text(5 * pellets)), ("equipped_weapon_critical_damage", Text(10 * pellets))];
        var (original, build) = Fixture(LimitedMark(duration), bonus: 0, changes: [("effective_critical_hit_chance", Text(crit)), ("character_health", "1000000000"), ("enemy_target_health", Text(health)), .. split]);
        // A stack for each death of an enemy holding the mark, whoever killed it (R181).
        var stack = new SimTriggerDefinition { Talent = "test", Key = "kills", On = "target_death", Kind = "stacks", Max = 10, WhileKey = "buff" };
        var rules = original.Pack with
        {
            NumericContextInputs = [.. original.Pack.NumericContextInputs, new() { ID = "kills", Name = "Kills", Min = 0, Max = 10, Step = 1, Default = 0 }],
            Stats = [.. original.Pack.Stats, new() { ID = "mark_limit", Formula = Text(limit) }, new() { ID = "mark_share", Formula = Text(share) }],
            Simulation = original.Pack.Simulation with
            {
                Triggers = stacks ? [.. original.Pack.Simulation.Triggers, stack] : original.Pack.Simulation.Triggers,
                Shares = [new() { Talent = "test", On = "crit_pellet", Key = "buff", Share = "mark_share" }]
            }
        };
        return (Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled), build);
    }

    [Fact]
    public void AMarkLimitDropsTheFirstToGainIt()
    {
        var state = new TimedBuffState([LimitedMark(20)], durations: new Dictionary<string, double> { ["mark_limit"] = 2 });
        var (a, b, c) = (new EnemyMarks(), new EnemyMarks(), new EnemyMarks());
        void Crit(EnemyMarks marks, double time)
        {
            state.HoldEnemy(marks, time);
            state.Fire("crit_pellet", time);
        }
        Crit(a, 0);
        Crit(b, 1);
        // A renewal keeps its place: a gained it first, so a third enemy takes it off a.
        Crit(a, 2);
        Crit(c, 3);
        Assert.Equal((false, true, true), (state.HoldsOn(a, "buff", 3), state.HoldsOn(b, "buff", 3), state.HoldsOn(c, "buff", 3)));
        // Gained again, a takes it off b, now the first.
        Crit(a, 4);
        Assert.Equal((true, false, true), (state.HoldsOn(a, "buff", 4), state.HoldsOn(b, "buff", 4), state.HoldsOn(c, "buff", 4)));
        Assert.False(state.HoldsOn(a, "other", 4));

        // A mark that ran out and is gained again is a new one: a's from 6 s is newer than b's, so c takes b's.
        state = new TimedBuffState([LimitedMark(5)], durations: new Dictionary<string, double> { ["mark_limit"] = 2 });
        (a, b, c) = (new EnemyMarks(), new EnemyMarks(), new EnemyMarks());
        Crit(a, 0);
        Crit(b, 4);
        Crit(a, 6);
        Crit(c, 7);
        Assert.Equal((true, false, true), (state.HoldsOn(a, "buff", 7), state.HoldsOn(b, "buff", 7), state.HoldsOn(c, "buff", 7)));
        // Marks that ran out free their places: at 13 s a's (to 11 s) and c's (to 12 s) are gone, so b gains it beside nobody.
        Crit(b, 13);
        Assert.Equal((false, true, false), (state.HoldsOn(a, "buff", 13), state.HoldsOn(b, "buff", 13), state.HoldsOn(c, "buff", 13)));

        // Only a gain counts: an unmarked enemy dying at the same moment as a gain elsewhere takes no place, so it takes nobody's off.
        state = new TimedBuffState([LimitedMark(20)], durations: new Dictionary<string, double> { ["mark_limit"] = 2 });
        (a, b, c) = (new EnemyMarks(), new EnemyMarks(), new EnemyMarks());
        Crit(a, 0);
        Crit(b, 1);
        state.HoldEnemy(c, 1);
        state.Fire("kill", 1);
        state.Fire("target_death", 1);
        Assert.Equal((true, true, false), (state.HoldsOn(a, "buff", 1), state.HoldsOn(b, "buff", 1), state.HoldsOn(c, "buff", 1)));

        // A mark consumed and gained again is a new one, so c takes b's.
        state = new TimedBuffState([LimitedMark(20) with { ConsumeOn = "reload" }], durations: new Dictionary<string, double> { ["mark_limit"] = 2 });
        (a, b, c) = (new EnemyMarks(), new EnemyMarks(), new EnemyMarks());
        Crit(a, 0);
        Crit(b, 1);
        state.HoldEnemy(a, 2);
        state.Fire("reload", 2);
        // Holding the enemy held again changes nothing: its consumed mark stays off.
        state.HoldEnemy(a, 2.5);
        Assert.False(state.HoldsOn(a, "buff", 2.5));
        Crit(a, 3);
        Crit(c, 4);
        Assert.Equal((true, false, true), (state.HoldsOn(a, "buff", 4), state.HoldsOn(b, "buff", 4), state.HoldsOn(c, "buff", 4)));

        // A mark a refresh kept on past its first deadline is renewed, not gained anew, so it keeps its place and c takes a's.
        state = new TimedBuffState([LimitedMark(5) with { RefreshOn = "hit" }], durations: new Dictionary<string, double> { ["mark_limit"] = 2 });
        (a, b, c) = (new EnemyMarks(), new EnemyMarks(), new EnemyMarks());
        Crit(a, 0);
        Crit(b, 1);
        state.HoldEnemy(a, 4);
        state.Fire("hit", 4);
        Crit(a, 6);
        Crit(b, 6.5);
        Crit(c, 7);
        Assert.Equal((false, true, true), (state.HoldsOn(a, "buff", 7), state.HoldsOn(b, "buff", 7), state.HoldsOn(c, "buff", 7)));

        // One that ran out holds no place beside a renewal: b's ran out at 6 s, so c takes it beside a.
        state = new TimedBuffState([LimitedMark(5)], durations: new Dictionary<string, double> { ["mark_limit"] = 2 });
        (a, b, c) = (new EnemyMarks(), new EnemyMarks(), new EnemyMarks());
        Crit(a, 0);
        Crit(b, 1);
        Crit(a, 3);
        Crit(c, 7);
        Assert.Equal((true, false, true), (state.HoldsOn(a, "buff", 7), state.HoldsOn(b, "buff", 7), state.HoldsOn(c, "buff", 7)));

        // Without the build's stats there's no limit; a limit out of range is refused, as is one on a buff not held on each enemy.
        var unlimited = new TimedBuffState([LimitedMark(20)]);
        state = unlimited;
        var marks = Enumerable.Range(0, 5).Select(_ => new EnemyMarks()).ToArray();
        for (var index = 0; index < marks.Length; index++) { Crit(marks[index], index); }
        Assert.All(marks, entry => Assert.True(unlimited.HoldsOn(entry, "buff", 5)));
        // Rounded half away from zero: 1.5 is 2.
        state = new TimedBuffState([LimitedMark(20)], durations: new Dictionary<string, double> { ["mark_limit"] = 1.5 });
        (a, b) = (new EnemyMarks(), new EnemyMarks());
        Crit(a, 0);
        Crit(b, 1);
        Assert.True(state.HoldsOn(a, "buff", 1));
        foreach (var bad in new[] { 0, 0.4, 1000.6, double.NaN })
        { Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([LimitedMark(20)], durations: new Dictionary<string, double> { ["mark_limit"] = bad })).Code); }
        Assert.Throws<SimulationException>(() => new TimedBuffState([LimitedMark(20)], durations: new Dictionary<string, double>()));
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([LimitedMark(20) with { ResetOn = "" }])).Code);
    }

    [Theory]
    [InlineData(3, 20)]
    [InlineData(2, 20)]
    [InlineData(1, 20)]
    [InlineData(2, 4)]
    [InlineData(3, 4)]
    [InlineData(5, 2.5)]
    [InlineData(3, 20, 2)]
    [InlineData(2, 4, 2)]
    public void EachCriticalPelletSharesToTheOtherMarkedEnemies(int limit, double duration, int pellets = 1)
    {
        // Three enemies, 3 s on each in turn, none dying. A count kept apart from the engine on the fight's own shots: each critical pellet marks or renews
        // its enemy, dropping the first to gain a mark when the limit is reached, and shares 5 to every other enemy whose mark is still on. With two
        // pellets, half of them critical, a shot dealing 10 + 5 n has n critical pellets, and the others share nothing.
        var result = Run(Negotiator(limit, duration: duration, pellets: pellets, crit: pellets == 1 ? 1 : 0.5), Group(40, 3) with { FocusSeconds = 3 });
        var marks = new List<(int Enemy, double Until)>();
        var (enemy, expected) = (0, new List<double>());
        foreach (var entry in result.FirstFightEvents.OrderBy(entry => entry.Time))
        {
            if (entry.Kind == DummyEventKind.TargetArrived) { enemy = (enemy + 1) % 3; }
            if (entry.Kind != DummyEventKind.Shot) { continue; }
            var crits = pellets == 1 ? 1 : (int)Math.Round((entry.Damage - 5 * pellets) / 5);
            for (var pellet = 0; pellet < crits; pellet++)
            {
                marks.RemoveAll(mark => mark.Until <= entry.Time);
                var at = marks.FindIndex(mark => mark.Enemy == enemy);
                if (at >= 0) { marks[at] = (enemy, entry.Time + duration); }
                else
                {
                    while (marks.Count >= limit) { marks.RemoveAt(0); }
                    marks.Add((enemy, entry.Time + duration));
                }
                expected.AddRange(Enumerable.Repeat(entry.Time, marks.Count - 1));
            }
        }
        var shared = result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast).ToArray();
        Assert.Equal(expected, shared.Select(entry => entry.Time));
        Assert.All(shared, entry => Assert.Equal(5, entry.Damage, 9));
        Assert.Equal(5 * expected.Count / 40.0, result.TalentDps!.Mean, 9);
        Assert.Equal(limit == 1, expected.Count == 0);
        Assert.Contains(result.Limitations, note => note.StartsWith("Shares give every other marked enemy", StringComparison.Ordinal));
    }

    [Fact]
    public void AShareNeedsSeveralEnemiesAndItsShareIsRead()
    {
        // One enemy at a time, nobody else holds a mark, so nothing is shared; the note names the talent.
        var alone = Run(Negotiator(3), Options with { Duration = 20, DriveSimpleBuffs = true });
        Assert.DoesNotContain(alone.FirstFightEvents, entry => entry.Kind == DummyEventKind.TalentBlast);
        Assert.Contains("These shares find nobody, since the fight has no several enemies at once: Test", alone.Limitations);
        // Several enemies but no moves between them: each dies with its mark before another is marked.
        var unmoved = Run(Negotiator(3, health: 25), Group(20, 3));
        Assert.DoesNotContain(unmoved.FirstFightEvents, entry => entry.Kind == DummyEventKind.TalentBlast);
        Assert.Contains("These shares find nobody, since the fight has no moves between enemies (a shooting pattern): Test", unmoved.Limitations);
        // A share of 0 shares nothing; one out of range is refused, but only where it could reach someone.
        Assert.Equal(0, Run(Negotiator(3, share: 0), Group(20, 3) with { FocusSeconds = 3 }).TalentDps!.Mean);
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => Run(Negotiator(3, share: -1), Group(20, 3) with { FocusSeconds = 3 })).Code);
        Assert.Null(Run(Negotiator(3, share: -1), Options with { Duration = 5, DriveSimpleBuffs = true }).TalentDps);
    }

    [Fact]
    public void EveryMarkedDeathGivesAStackAndAShareCanKill()
    {
        // Every pellet is critical, so every kill is a marked enemy's: a stack each, up to 10. Health 25 dies to the third shot (10 each), or sooner
        // with shares of 10 from another enemy's crits: enemies the shares kill count too.
        var result = Run(Negotiator(3, share: 1, health: 25, stacks: true), Group(60, 3) with { FocusSeconds = 2 });
        var kills = result.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.Kill);
        // Two critical pellets of 5: an enemy the first's share kills takes nothing from the second's.
        var split = Run(Negotiator(3, share: 1, health: 25, stacks: true, pellets: 2), Group(60, 3) with { FocusSeconds = 2 });
        Assert.All(split.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast), entry => Assert.Equal(5, entry.Damage, 9));
        Assert.True(split.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.Kill) >= 10);
        Assert.True(kills >= 10, $"{kills} kills");
        Assert.Contains(result.FirstFightEvents, entry => entry.Kind == DummyEventKind.TalentBlast);
        // Ten stacks from the tenth death on: the mean over the fight is below 10 and well above 0.
        Assert.InRange(result.TimedTriggerUptime["kills"].MeanStacks!.Value, 5, 10);
        // Without the share, the kills come from shots alone, three a kill.
        var plain = Run(Negotiator(3, share: 0, health: 25, stacks: true), Group(60, 3) with { FocusSeconds = 2 });
        Assert.True(plain.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.Kill) < kills);
    }
}
