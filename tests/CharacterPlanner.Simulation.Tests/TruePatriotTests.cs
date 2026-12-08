using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0041: True Patriot on the committed rows (R180) and changes of them: a clock of colours sized by a stat, colours put on each enemy by a hit
/// while the clock shows them and not renewed, White's repair once a second for each enemy, Blue in each enemy's fire, and Full Flag.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string PatriotSet = "gear_set_true_patriot", PatriotTalent = "gear_talent_red_white_and_blue";
    private const string PatriotClock = "true_patriot_colour", PatriotWhite = "true_patriot_white_target";
    private const string PatriotRed = "true_patriot_red_active", PatriotBlue = "true_patriot_blue_target", PatriotRepair = "true_patriot_white_ready";

    private static SimTriggerDefinition Colour(string key, string value) => new()
    {
        Talent = PatriotTalent,
        Key = key,
        On = "hit_pellet",
        Kind = "buff",
        Duration = 60,
        ResetOn = "target_death",
        NoRenew = true,
        WhileKey = PatriotClock,
        WhileValue = value
    };

    private static SimTriggerDefinition PatriotClockRule => new()
    {
        Talent = PatriotTalent,
        Key = PatriotClock,
        Kind = "cycle",
        Phases = [new() { Until = 1, Value = "red" }, new() { Until = 2, Value = "white" }, new() { Until = 3, Value = "blue" }],
        ScaleStat = "true_patriot_rotation_interval"
    };

    // White's repair: once a second for each enemy, while it has White, of the wearer's maximum armor.
    private static SimTriggerDefinition PatriotRepairRule => new()
    {
        Talent = PatriotTalent,
        Key = PatriotRepair,
        On = "hit_pellet",
        Kind = "buff",
        Duration = 1,
        ResetOn = "target_death",
        NoRenew = true,
        WhileKey = PatriotWhite,
        Grant = "armor_repair",
        GrantAmountStat = "true_patriot_white_repair_percent"
    };

    // The committed pack, with True Patriot's rules changed if asked.
    private static CompiledPackExpressions PatriotPack(Func<SimTriggerDefinition, SimTriggerDefinition>? change = null)
    {
        if (change is null) { return CommittedPack(); }
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Talent == PatriotTalent ? change(rule) : rule)] } }).Compiled);
    }

    [Fact]
    public void TheCommittedTruePatriotRowsAreR180s()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal([PatriotClockRule with { Phases = [] }, Colour(PatriotRed, "red"), Colour(PatriotWhite, "white"), Colour(PatriotBlue, "blue"), PatriotRepairRule],
            pack.Simulation.Triggers.Where(rule => rule.Talent == PatriotTalent).Select(rule => rule with { Phases = [] }));
        Assert.Equal(PatriotClockRule.Phases, pack.Simulation.Triggers.Single(rule => rule.Key == PatriotClock).Phases);
        var flag = pack.Simulation.Blasts.Single(blast => blast.Talent == PatriotTalent);
        Assert.Equal([PatriotRed, PatriotWhite, PatriotBlue], flag.WhileKeys);
        Assert.Equal(("kill", 5.0, true, "true_patriot_full_flag_armor_share", "true_patriot_full_flag_receiver_factor"), (flag.On, flag.Within, flag.AmountFromVictim, flag.VictimArmorShare, flag.ReceiverFactor));
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == PatriotTalent).Coverage!.Status);
    }

    private static DummyFightResult PatriotFight(CompiledPackExpressions pack, BuildSnapshot build, string target = "6", bool fire = false, double duration = 120) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", fire ? "50" : "0").Add("practical_hit_rate", "100"), new()
        {
            Duration = duration,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = fire,
            CaptureFirstFightEvents = true
        }, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void ACycleCanTakeItsPeriodFromAStat()
    {
        var rule = PatriotPack().Pack.Simulation.Triggers.Single(entry => entry.Key == PatriotClock);
        var state = new PhaseTriggerState([rule]);
        // Unscaled, the rule's own boundaries; at 2 s, every 2 s, Red first; at 1 s (Waving the Flag), every second.
        Assert.Equal(["red", "white", "blue", "red"], new[] { 0, 1, 2, 3.5 }.Select(time => state.CycleValue(PatriotClock, time)));
        state.Scale(new Dictionary<string, double> { ["true_patriot_rotation_interval"] = 2 });
        Assert.Equal(["red", "red", "white", "blue", "red"], new[] { 0, 1.9, 2, 5.9, 6 }.Select(time => state.CycleValue(PatriotClock, time)));
        Assert.Equal(8, state.NextTransition(6.5));
        Assert.Equal(40, state.MeasureCycles(120, TestContext.Current.CancellationToken)[PatriotClock]["white"], 9);
        // Over 7.5 s, not a whole cycle: red 0-2 and 6-7.5, white 2-4, blue 4-6.
        Assert.Equal((3.5, 2.0, 2.0), state.MeasureCycles(7.5, TestContext.Current.CancellationToken)[PatriotClock] is var seconds ? (seconds["red"], seconds["white"], seconds["blue"]) : default);
        Assert.Equal("blue", state.Context(Empty0, 5.5, 1, 1)[PatriotClock]);
        Assert.Null(state.CycleValue("other", 1));
        foreach (var bad in new[] { 0, -1, double.NaN, 201 })
        { Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new PhaseTriggerState([rule]).Scale(new Dictionary<string, double> { ["true_patriot_rotation_interval"] = bad })).Code); }
        Assert.Throws<SimulationException>(() => new PhaseTriggerState([rule]).Scale(new Dictionary<string, double>()));
    }

    [Fact]
    public void ABuffThatIsntRenewedRunsFromItsFirstGainAndAGateReadsTheCycle()
    {
        var clock = "red";
        var state = new TimedBuffState([Colour(PatriotRed, "red") with { ResetOn = "" }]) { CycleValue = (key, _) => key == PatriotClock ? clock : null };
        string? Red(double time) => state.Context(Empty0, time).GetValueOrDefault(PatriotRed);
        state.Fire("hit_pellet", 1);
        clock = "white";
        state.Fire("hit_pellet", 2);
        clock = "red";
        state.Fire("hit_pellet", 30);
        // On from the first hit for 60 s, not renewed by the one at 30 s.
        Assert.Equal(("true", null), (Red(60.9), Red(61)));
        // A hit while the clock shows another colour puts nothing on.
        clock = "blue";
        state.Fire("hit_pellet", 62);
        Assert.Null(Red(62));
        clock = "red";
        state.Fire("hit_pellet", 63);
        Assert.Equal("true", Red(122.9));
        // With no cycle behind the gate, it's shut.
        var shut = new TimedBuffState([Colour(PatriotRed, "red")]);
        shut.Fire("hit_pellet", 1);
        Assert.Null(shut.Context(Empty0, 1).GetValueOrDefault(PatriotRed));
    }

    [Theory]
    [InlineData(false, "3")]
    [InlineData(true, "3")]
    [InlineData(false, "lasting")]
    public void EachEnemyTakesEachColourFromItsFirstHitWhileTheClockShowsIt(bool waving, string target)
    {
        // A count kept apart from the engine on the fight's own shots: each enemy takes a colour at its first hit while the clock shows it, for 60 s or
        // until it dies. The clock changes every 2 s, or every second with Waving the Flag.
        var pack = PatriotPack();
        var build = waving ? WithTalent(pack.Pack, SetBuild(pack.Pack, PatriotSet, 6), "gear_talent_waving_the_flag") : SetBuild(pack.Pack, PatriotSet, 4);
        // An enemy that outlives a colour's 60 s takes it again only once it's gone.
        if (target == "lasting")
        {
            pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
            { Stats = [.. pack.Pack.Stats.Select(stat => stat.ID == "enemy_target_health" ? stat with { Formula = "1000000000" } : stat)] }).Compiled);
        }
        var fight = PatriotFight(pack, build, target: target == "lasting" ? "6" : target, duration: target == "lasting" ? 150 : 120);
        var period = waving ? 1.0 : 2;
        string ColourAt(double time) => new[] { "red", "white", "blue" }[(int)Math.Floor(time / period + 1e-9) % 3];
        var held = new Dictionary<string, double> { [PatriotRed] = 0, [PatriotWhite] = 0, [PatriotBlue] = 0 };
        var keys = new Dictionary<string, string> { ["red"] = PatriotRed, ["white"] = PatriotWhite, ["blue"] = PatriotBlue };
        var since = new Dictionary<string, double>();
        void Settle(double end)
        {
            foreach (var (key, start) in since) { held[key] += Math.Min(start + 60, end) - start; }
            since.Clear();
        }
        foreach (var entry in fight.FirstFightEvents.OrderBy(entry => entry.Time))
        {
            if (entry.Kind == DummyEventKind.Kill) { Settle(entry.Time); }
            if (entry.Kind != DummyEventKind.Shot) { continue; }
            var key = keys[ColourAt(entry.Time)];
            if (!since.TryGetValue(key, out var start) || entry.Time >= start + 60)
            {
                if (since.ContainsKey(key)) { held[key] += 60; }
                since[key] = entry.Time;
            }
        }
        Settle(fight.Duration);
        Assert.True(target == "lasting" ? !fight.FirstFightEvents.Any(entry => entry.Kind == DummyEventKind.Kill) : fight.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.Kill) > 5);
        foreach (var (key, seconds) in held) { Assert.Equal(seconds, fight.TimedTriggerUptime[key].Seconds, 6); }
        Assert.True(held[PatriotBlue] > 0);
    }

    [Fact]
    public void WhitesRepairComesOnceASecondFromAnEnemyWithWhite()
    {
        // Under fire, a hit on an enemy with White repairs 2% of max armor (5% with Patriotic Boost), at most once a second; the hit that puts White on
        // doesn't, as a gate reads the state before the event.
        var pack = PatriotPack();
        var build = SetBuild(pack.Pack, PatriotSet, 4);
        var fight = PatriotFight(pack, build, fire: true, duration: 60);
        // The repair's key is on a second from each gain, and only while the enemy has White.
        var on = fight.TimedTriggerUptime[PatriotRepair].Seconds;
        Assert.InRange(on, 5, fight.TimedTriggerUptime[PatriotWhite].Seconds + 1);
        // Without the repair's rule, and the share back on its setting (off), nothing repairs.
        var ungranted = PatriotPack().Pack;
        ungranted = ungranted with
        {
            Simulation = ungranted.Simulation with { Triggers = [.. ungranted.Simulation.Triggers.Where(rule => rule.Key != PatriotRepair)] },
            Sets = [.. ungranted.Sets.Select(set => set.ID != PatriotSet ? set : set with
            {
                Bonuses = [.. set.Bonuses.Select(bonus => bonus with
                {
                    Modifiers = [.. bonus.Modifiers.Select(modifier => modifier.Stat == "true_patriot_white_repair_percent"
                        ? modifier with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add(PatriotRepair, "true") } : modifier)]
                })]
            })]
        };
        var without = PatriotFight(Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(ungranted).Compiled), build, fire: true, duration: 60);
        Assert.True(fight.Incoming!.ArmorRepaired > without.Incoming!.ArmorRepaired);
        // At most a second's gain each second, so no more than 2% of max armor a second.
        var armor = Core.Engine.BuildResolver.Resolve(pack, build, Context).Calculation.Stats["character_armor"];
        Assert.True(fight.Incoming.ArmorRepaired - without.Incoming.ArmorRepaired <= 0.02 * armor * (on + 1) + 1e-6);
    }

    [Fact]
    public void TheNewPatriotFieldsAreChecked()
    {
        var pack = PatriotPack().Pack;
        Assert.Empty(PackValidator.Validate(pack).Diagnostics);
        var loaded = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(pack)).Compiled).Pack.Simulation.Triggers;
        Assert.Equal("true_patriot_rotation_interval", loaded.Single(rule => rule.Key == PatriotClock).ScaleStat);
        Assert.Equal((PatriotClock, "red", true), loaded.Where(rule => rule.Key == PatriotRed).Select(rule => (rule.WhileKey, rule.WhileValue, rule.NoRenew)).Single());
        void Refused(string field, Func<SimTriggerDefinition, SimTriggerDefinition> change) =>
            Assert.Contains(PackValidator.Validate(PatriotPack(change).Pack).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-trigger" && diagnostic.Path.EndsWith("." + field, StringComparison.Ordinal));
        Refused("whileValue", rule => rule.Key == PatriotRed ? rule with { WhileValue = "green" } : rule);
        Refused("whileValue", rule => rule.Key == PatriotRepair ? rule with { WhileValue = "true" } : rule);
        Refused("whileValue", rule => rule.Key == PatriotRed ? rule with { WhileFull = true } : rule);
        Refused("whileValue", rule => rule.Key == PatriotRed ? rule with { WhileArmorBelow = 0.5 } : rule);
        Refused("whileValue", rule => rule.Key == PatriotClock ? rule with { Talent = "gear_talent_waving_the_flag" } : rule);
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([Colour(PatriotRed, "red") with { WhileArmorBelow = 0.5 }])).Code);
        Refused("scaleStat", rule => rule.Key == PatriotClock ? rule with { ScaleStat = "nowhere" } : rule);
        Refused("scaleStat", rule => rule.Key == PatriotRed ? rule with { ScaleStat = "true_patriot_rotation_interval" } : rule);
        Refused("noRenew", rule => rule.Key == PatriotRed ? rule with { Duration = 0, ConsumeOn = "kill" } : rule);
        foreach (var bad in new[] { Colour(PatriotRed, "red") with { Duration = 0, ConsumeOn = "kill" }, Colour(PatriotRed, "red") with { Kind = "stacks", Max = 1 } })
        { Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([bad])).Code); }
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new PhaseTriggerState([Colour(PatriotRed, "red") with { Kind = "cycle", Phases = [new() { Until = 1, Value = "true" }] }])).Code);
    }

    [Fact]
    public void EachEnemyHoldsItsOwnColoursAndWhitesSecond()
    {
        // Two enemies in turn: each takes its own colour and repair, neither renewed while on, and a hit on one doesn't touch the other's.
        var rules = PatriotPack().Pack.Simulation.Triggers.Where(rule => rule.Talent == PatriotTalent && rule.Kind == "buff").ToArray();
        var clock = "white";
        var state = new TimedBuffState(rules, durations: new Dictionary<string, double> { ["true_patriot_white_repair_percent"] = 0.02 }) { CycleValue = (key, _) => key == PatriotClock ? clock : null };
        var (first, second) = (new EnemyMarks(), new EnemyMarks());
        string? Key(string key, double time) => state.Context(Empty0, time).GetValueOrDefault(key);
        state.HoldEnemy(first, 0);
        state.Fire("hit_pellet", 0);
        state.Fire("hit_pellet", 0.5);
        Assert.Equal(("true", "true"), (Key(PatriotWhite, 0.5), Key(PatriotRepair, 0.5)));
        Assert.Single(state.TakeGrants());
        state.HoldEnemy(second, 0.6);
        Assert.Equal((null, null), (Key(PatriotWhite, 0.6), Key(PatriotRepair, 0.6)));
        state.Fire("hit_pellet", 0.7);
        state.Fire("hit_pellet", 0.8);
        // The second's repair comes within the first's second, as its own.
        Assert.Single(state.TakeGrants());
        // Back on the first, its second from 0.5 s still runs: a hit gives nothing until it's out.
        state.HoldEnemy(first, 1.2);
        Assert.Equal(("true", "true"), (Key(PatriotWhite, 1.2), Key(PatriotRepair, 1.2)));
        state.Fire("hit_pellet", 1.3);
        Assert.Empty(state.TakeGrants());
        state.Fire("hit_pellet", 1.5);
        Assert.Single(state.TakeGrants());
        // The first's White still ends 60 s from its first hit.
        Assert.Equal(("true", null), (Key(PatriotWhite, 59.9), Key(PatriotWhite, 60)));
    }

    [Fact]
    public void BlueLowersTheFireOfTheEnemyItsOn()
    {
        // Three enemies at once, all firing; Blue cuts its enemy's damage by 10%. While the one being shot has Blue, the others' hits still land in full,
        // and those of an enemy left with Blue on keep the cut.
        var pack = CommittedPack();
        var fight = DummyWeaponSimulator.RunAgainstTargets(pack, SetBuild(pack.Pack, PatriotSet, 4), Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "15").Add("practical_hit_rate", "100"),
            new() { Duration = 30, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, EnemiesAtOnce = 3, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);
        var hits = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyHit).ToArray();
        var full = hits.Max(entry => entry.Damage);
        bool Near(double value, double want) => Math.Abs(value - want) <= 1e-6 * want;
        // The first enemy takes Blue at the first shot of 4 to 6 s, and keeps it till it dies.
        var from = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot && entry.Time >= 4).Min(entry => entry.Time);
        var until = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Kill).Select(entry => entry.Time).DefaultIfEmpty(fight.Duration).Min();
        var during = hits.Where(entry => entry.Time > from && entry.Time < until).ToArray();
        Assert.Contains(during, entry => Near(entry.Damage, full));
        Assert.Contains(during, entry => Near(entry.Damage, 0.9 * full));
        Assert.All(hits.Where(entry => entry.Time <= from), entry => Assert.True(!Near(entry.Damage, 0.9 * full), $"{entry.Time}"));
    }

    [Fact]
    public void AnotherEnemysKeysAreReadFromItsMarks()
    {
        // Blue on one enemy, a stack on another, and a key a player's rule holds: each enemy's own, the player's for all; one never marked holds none.
        var clock = "blue";
        var state = new TimedBuffState([Colour(PatriotBlue, "blue"),
            new() { Talent = PatriotTalent, Key = "afterburn_stacks", On = "kill", Kind = "stacks", Max = 5, ResetOn = "target_death" },
            new() { Talent = PatriotTalent, Key = "player_buff", On = "reload", Kind = "buff", Duration = 100 }])
        { CycleValue = (_, _) => clock };
        Assert.True(state.HoldsEnemies);
        var (first, second) = (new EnemyMarks(), new EnemyMarks());
        state.HoldEnemy(first, 0);
        state.Fire("hit_pellet", 0);
        state.Fire("reload", 0.5);
        state.HoldEnemy(second, 1);
        state.Fire("kill", 1);
        var context = state.Context(Empty0, 2);
        Assert.Same(context, state.OnEnemy(context, second, 2));
        var onFirst = state.OnEnemy(context, first, 2);
        Assert.Equal(("true", "0", "true"), (onFirst.GetValueOrDefault(PatriotBlue), onFirst["afterburn_stacks"], onFirst.GetValueOrDefault("player_buff")));
        var none = state.OnEnemy(context, null, 2);
        Assert.Equal((null, "0", "true"), (none.GetValueOrDefault(PatriotBlue), none["afterburn_stacks"], none.GetValueOrDefault("player_buff")));
        Assert.Equal("1", context["afterburn_stacks"]);
        Assert.Null(context.GetValueOrDefault(PatriotBlue));
        // Its 60 s run out on the first too.
        Assert.Null(state.OnEnemy(state.Context(Empty0, 60), first, 60).GetValueOrDefault(PatriotBlue));
    }

    // Full Flag on the colours' test rows: a blast on a kill with all three colours on, of the dead enemy's own pools. Enemies hold 1,000 armor and 1,000
    // health and a shot deals 30, so each lives long enough to take all three.
    private static CompiledPackExpressions FullFlagPack(double share = 1, bool blue = true, Func<SimBlastDefinition, SimBlastDefinition>? change = null,
        Func<SimTriggerDefinition, SimTriggerDefinition>? rules = null, string? shareFormula = null, string? healthFormula = null)
    {
        var pack = PatriotPack(rules).Pack;
        var flag = new SimBlastDefinition
        {
            Talent = PatriotTalent,
            On = "kill",
            Within = 5,
            WhileKeys = [PatriotRed, PatriotWhite, PatriotBlue],
            AmountFromVictim = true,
            VictimArmorShare = "test_fullflag_armor_share"
        };
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Stats = [.. pack.Stats.Select(stat => stat.ID switch
            {
                "enemy_target_health" => stat with { Formula = healthFormula ?? "1000" },
                "enemy_target_armor" => stat with { Formula = "1000" },
                "equipped_weapon_damage" => stat with { Formula = "30" },
                _ => stat
            }), new() { ID = "test_fullflag_armor_share", Name = "Full Flag armor share", Formula = shareFormula ?? share.ToString(System.Globalization.CultureInfo.InvariantCulture) }],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Where(rule => blue || rule.Key != PatriotBlue)],
                // The committed Full Flag, replaced by this one.
                Blasts = [.. pack.Simulation.Blasts.Where(blast => blast.Talent != PatriotTalent), change?.Invoke(flag) ?? flag]
            }
        }).Compiled);
    }

    private static DummyFightResult FlagFight(CompiledPackExpressions pack, double spacing = 4, double? focus = null, int[]? sequence = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, SetBuild(pack.Pack, PatriotSet, 4), Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100"), new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = true,
            EnemiesAtOnce = 3,
            EnemySpacing = spacing,
            FocusSeconds = focus,
            TargetSequence = sequence is null ? [] : [.. sequence],
            CaptureFirstFightEvents = true
        }, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void AFullFlagKillWithAllThreeGoesOffInTurn()
    {
        // Moving between enemies every 6 s, each takes all three colours before any dies; the first death's blast kills the next, which goes off too.
        var fight = FlagFight(FullFlagPack(), focus: 6);
        // A chain: three deaths at one moment, so a blast's kill blasted too.
        var deaths = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Kill).GroupBy(entry => entry.Time).Select(group => group.Count()).DefaultIfEmpty(0).Max();
        Assert.True(deaths >= 3, $"{deaths}");
    }

    [Fact]
    public void FullFlagHitsTheOthersWithTheDeadEnemysPools()
    {
        var pack = FullFlagPack(share: 0.5);
        Assert.Empty(PackValidator.Validate(pack.Pack).Diagnostics);
        // The first kill has all three colours: the next enemy, 4 m on (the third is 8 m off), takes 1,000 health and half its 1,000 armor, 1,500, and lives.
        var fight = FlagFight(pack);
        var blasts = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast).ToArray();
        var firstKill = fight.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.Kill).Time;
        Assert.True(firstKill > 4);
        Assert.Equal([1500], blasts.Where(entry => entry.Time == firstKill).Select(entry => entry.Damage));
        // At the whole of its armor, 2,000 kills the next enemy, which, never shot, has no colours, so nothing goes on.
        var whole = FlagFight(FullFlagPack());
        var wholeFirst = whole.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.Kill).Time;
        Assert.Equal([2000], whole.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast && entry.Time == wholeFirst).Select(entry => entry.Damage));
        Assert.Equal(2, whole.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.Kill && entry.Time == wholeFirst));
        // Without Blue on, or beyond its reach, nothing goes off.
        Assert.DoesNotContain(FlagFight(FullFlagPack(share: 0.5, blue: false)).FirstFightEvents, entry => entry.Kind == DummyEventKind.TalentBlast);
        Assert.DoesNotContain(FlagFight(pack, spacing: 6).FirstFightEvents, entry => entry.Kind == DummyEventKind.TalentBlast);
    }

    [Fact]
    public void FullFlagsNewFieldsAreChecked()
    {
        var loaded = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(FullFlagPack().Pack)).Compiled).Pack.Simulation.Blasts.Single(blast => blast.Talent == PatriotTalent);
        Assert.Equal([PatriotRed, PatriotWhite, PatriotBlue], loaded.WhileKeys);
        Assert.Equal((true, "test_fullflag_armor_share"), (loaded.AmountFromVictim, loaded.VictimArmorShare));
        void Refused(string field, Func<SimBlastDefinition, SimBlastDefinition> change) =>
            Assert.Contains(PackValidator.Validate(FullFlagPack(change: change).Pack).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-blast" && diagnostic.Path.EndsWith("." + field, StringComparison.Ordinal));
        Refused("whileKeys", rule => rule with { WhileKeys = ["nowhere"] });
        Refused("whileKeys", rule => rule with { WhileKeys = [PatriotRed, PatriotRed] });
        Refused("whileKeys", rule => rule with { WhileKeys = [PatriotClock] });
        Refused("amountFromVictim", rule => rule with { Amount = "regicide_blast_damage" });
        Refused("amountFromVictim", rule => rule with { On = "hit" });
        Refused("victimArmorShare", rule => rule with { AmountFromVictim = false, Status = "bleeding", StatusDuration = 1 });
        Assert.Contains(PackValidator.Validate(FullFlagPack(change: rule => rule with { VictimArmorShare = "nowhere" }).Pack).Diagnostics,
            diagnostic => diagnostic.Code == "unknown-stat" && diagnostic.Path.EndsWith(".victimArmorShare", StringComparison.Ordinal));
        // A share out of 0 to 1 refuses the fight as it starts, whatever its rolls.
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => FlagFight(FullFlagPack(share: 2))).Code);
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => FlagFight(FullFlagPack(share: 2, blue: false))).Code);
        // Its size is as big as its dead enemy, so a fresh enemy must be safe from it: keys held on each enemy, which ends a chain.
        Refused("whileKeys", rule => rule with { WhileKeys = [] });
        Assert.Contains(PackValidator.Validate(FullFlagPack(rules: rule => rule.Key == PatriotBlue ? rule with { ResetOn = "" } : rule).Pack).Diagnostics,
            diagnostic => diagnostic.Path.EndsWith(".whileKeys", StringComparison.Ordinal));
    }

    [Fact]
    public void FullFlagsSizeIsTheDeadEnemysOwnProfiles()
    {
        // Two profiles in turn: target 6 with 1,000 health at half its armor, target 3 with 3,000 at a tenth. Each death's blast is its own profile's size.
        var pack = FullFlagPack(shareFormula: "enemy_target_role_index >= 2.5 ? 0.5 : 0.1", healthFormula: "enemy_target_role_index >= 2.5 ? 1000 : 3000");
        var roles = new[] { 6, 3 }.ToDictionary(profile => profile, profile => Core.Engine.BuildResolver.Resolve(pack, SetBuild(pack.Pack, PatriotSet, 4),
            Context.Add("enemy_target", $"{profile}")).Calculation.Stats["enemy_target_role_index"]);
        Assert.True(roles[6] >= 2.5 && roles[3] < 2.5, string.Join(",", roles));
        // The fight's own target is 6, so target 3's share is read for its own profile.
        foreach (var order in new[] { new[] { 6, 3 }, new[] { 3, 3 } })
        {
            var fight = FlagFight(pack, sequence: order);
            var first = fight.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.Kill).Time;
            var blast = fight.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.TalentBlast && entry.Time == first);
            // The next enemy takes the first's size, or what it had.
            var size = order[0] == 6 ? 1500 : 3100;
            Assert.Equal(Math.Min(size, order[1] == 6 ? 2000 : 4000), blast.Damage, 6);
        }
    }

    [Fact]
    public void AKillsOwnRulesDontOpenFullFlag()
    {
        // Blue only from a kill: the kill that puts it on reads the keys as they stood before, so no enemy ever has all three as it dies.
        var pack = FullFlagPack(rules: rule => rule.Key == PatriotBlue ? rule with { On = "kill", WhileKey = "", WhileValue = "" } : rule);
        var fight = FlagFight(pack);
        Assert.Contains(fight.FirstFightEvents, entry => entry.Kind == DummyEventKind.Kill);
        Assert.DoesNotContain(fight.FirstFightEvents, entry => entry.Kind == DummyEventKind.TalentBlast);
    }

    [Fact]
    public void RedRaisesFullFlagOnTheEnemiesItReaches()
    {
        // A stat of 1, times 1.3 while the enemy reached has Red: the blast's damage on it is read with that enemy's own keys.
        CompiledPackExpressions Red(double red)
        {
            // Target 6 dies at 2,000 and blasts 1,500; the targets 3 after it hold 100,000 health, so a blast never runs out of them.
            var pack = FullFlagPack(change: rule => rule with { ReceiverFactor = "test_red_factor" }, shareFormula: "enemy_target_role_index >= 2.5 ? 0.5 : 0.1",
                healthFormula: "enemy_target_role_index >= 2.5 ? 1000 : 100000").Pack;
            return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
            {
                Stats = [.. pack.Stats, new() { ID = "test_red_factor", Name = "Red factor", Formula = "1" }],
                Sets = [.. pack.Sets.Select(set => set.ID != PatriotSet ? set : set with
                {
                    Bonuses = [.. set.Bonuses.Select(bonus => bonus.Pieces != 4 ? bonus : bonus with
                    { Modifiers = bonus.Modifiers.Add(new() { Stat = "test_red_factor", Op = ModifierOps.Mult, Value = new(red), RequiresContext = ImmutableDictionary<string, string>.Empty.Add(PatriotRed, "true") }) })]
                })]
            }).Compiled);
        }
        Assert.Empty(PackValidator.Validate(Red(0.3).Pack).Diagnostics);
        // Moving between them every 1.5 s, each takes colours in turn; the first, target 6, dies with all three, and those it reaches have Red or not.
        var sequence = new[] { 6, 3, 3 };
        var (plain, red) = (FlagFight(Red(0), focus: 1.5, sequence: sequence), FlagFight(Red(0.3), focus: 1.5, sequence: sequence));
        double[] Blasts(DummyFightResult fight) => [.. fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast).Select(entry => entry.Damage)];
        Assert.All(Blasts(plain), damage => Assert.Equal(1500, damage, 6));
        Assert.NotEmpty(Blasts(red));
        Assert.All(Blasts(red), damage => Assert.True(Math.Abs(damage - 1500) < 1e-6 || Math.Abs(damage - 1950) < 1e-6, $"{damage}"));
        Assert.Contains(Blasts(red), damage => Math.Abs(damage - 1950) < 1e-6);
        // Each reached enemy reads its own: shooting one at a time, the first's neighbour, never shot, has no Red, though the dead one had.
        Assert.Equal(1500, Blasts(FlagFight(Red(0.3), sequence: sequence))[0], 6);
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => FlagFight(Red(-2), focus: 1.5, sequence: sequence)).Code);
        Assert.Contains(PackValidator.Validate(FullFlagPack(change: rule => rule with { ReceiverFactor = "nowhere" }).Pack).Diagnostics, diagnostic => diagnostic.Path.EndsWith(".receiverFactor", StringComparison.Ordinal));
        // Only a blast that deals damage takes one, and it round-trips.
        Assert.Contains(PackValidator.Validate(FullFlagPack(change: rule => rule with { ReceiverFactor = "test_fullflag_armor_share", AmountFromVictim = false, VictimArmorShare = "", Status = "bleeding", StatusDuration = 1 }).Pack).Diagnostics,
            diagnostic => diagnostic.Code == "bad-sim-blast" && diagnostic.Path.EndsWith(".receiverFactor", StringComparison.Ordinal));
        Assert.Equal("test_red_factor", Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(Red(0.3).Pack)).Compiled).Pack.Simulation.Blasts.Single(blast => blast.Talent == PatriotTalent).ReceiverFactor);
        // A factor of 0 deals nothing, and refuses nothing.
        Assert.All(Blasts(FlagFight(Red(-1), focus: 1.5, sequence: sequence)), damage => Assert.Equal(0, damage, 6));
        // The receiver's own profile: a factor of 2 for target 6, 1 for target 3, gives the targets 3 reached 1,500.
        var byProfile = FullFlagPack(change: rule => rule with { ReceiverFactor = "test_profile_factor" }, shareFormula: "enemy_target_role_index >= 2.5 ? 0.5 : 0.1",
            healthFormula: "enemy_target_role_index >= 2.5 ? 1000 : 100000").Pack;
        byProfile = byProfile with { Stats = [.. byProfile.Stats, new() { ID = "test_profile_factor", Name = "Profile factor", Formula = "enemy_target_role_index >= 2.5 ? 2 : 1" }] };
        Assert.Equal(1500, Blasts(FlagFight(Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(byProfile).Compiled), sequence: sequence))[0], 6);
    }

    [Fact]
    public void AFightWithoutTriggersLeavesWhitesRepairOutAndSaysSo()
    {
        // R180 gives White's share without its setting, so the estimate reads it; a fight that plays no trigger rules runs under fire without the repair.
        var pack = CommittedPack();
        var fight = DummyWeaponSimulator.RunAgainstTargets(pack, SetBuild(pack.Pack, PatriotSet, 4), Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "5"),
            new() { Duration = 30, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, IncludeIncoming = true }, cancellationToken: TestContext.Current.CancellationToken);
        const string Note = "Red, White and Blue's repair is a talent trigger rule, which this fight leaves out: it needs talent triggers";
        Assert.Contains(Note, fight.Limitations);
        Assert.Equal(0, fight.Incoming!.ArmorRepaired);
        // Driven, it repairs, and says nothing of it.
        var driven = PatriotFight(pack, SetBuild(pack.Pack, PatriotSet, 4), fire: true, duration: 30);
        Assert.DoesNotContain(Note, driven.Limitations);
        Assert.True(driven.Incoming!.ArmorRepaired > 0);
        // A repair left out for a reason of its own isn't named so: System Corruption's Hackstep, the kit, with no kits.
        var corruption = DummyWeaponSimulator.RunAgainstTargets(pack, SetBuild(pack.Pack, "gear_set_system_corruption", 4), Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "5"),
            new() { Duration = 30, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, IncludeIncoming = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.DoesNotContain(corruption.Limitations, note => note.Contains("is a talent trigger rule", StringComparison.Ordinal));
    }

    [Fact]
    public void TheCommittedFullFlagIsTheDeadEnemysPoolsAndRed()
    {
        // Three named target 7s, 4 m apart, moving between them every 2 s: a blast is health and 0.3 of armor, and 1.15 times that on an enemy with Red (R180's figures).
        var pack = CommittedPack();
        var fight = DummyWeaponSimulator.RunAgainstTargets(pack, SetBuild(pack.Pack, PatriotSet, 4), Context.Add("enemy_target", "7").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "90"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, EnemiesAtOnce = 3, EnemySpacing = 4, FocusSeconds = 2, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);
        var stats = Core.Engine.BuildResolver.Resolve(pack, SetBuild(pack.Pack, PatriotSet, 4), Context.Add("enemy_target", "7").Add("enemy_difficulty", "1")).Calculation.Stats;
        var size = stats["enemy_target_health"] + 0.3 * stats["enemy_target_armor"];
        var blasts = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast).Select(entry => entry.Damage).ToArray();
        Assert.NotEmpty(blasts);
        Assert.All(blasts, damage => Assert.True(damage <= 1.15 * size + 1e-6, $"{damage} of {size}"));
        Assert.Contains(blasts, damage => Math.Abs(damage - size) < 1e-6 || Math.Abs(damage - 1.15 * size) < 1e-6);
    }

    [Fact]
    public void ASkillCantWaitForTheColourClock()
    {
        // The clock's key is never off, so a hold on it would hold nothing; on a colour it waits.
        var pack = CommittedPack();
        var build = SetBuild(pack.Pack, PatriotSet, 4).WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb");
        DummyFightResult Hold(string key) => DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100"),
            new()
            {
                Duration = 20,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = true,
                SkillUse = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = key })
            }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("skill-use-unsupported", Assert.Throws<SimulationException>(() => Hold(PatriotClock)).Code);
        Assert.True(Hold(PatriotRed).SkillDps!.Total.Mean > 0);
    }
}
