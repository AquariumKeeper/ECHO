using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string SepticTalent = "weapon_talent_septic_shock", SepticKey = "septic_shock_nine_stacks", SepticStat = "test_septic_taken_factor";

    private protected static readonly SimStatusCycle SepticRow = new()
    {
        Talent = SepticTalent,
        Pellets = 8,
        Steps = [new() { Hit = 2, Status = "poisoned", Base = 1.75, Scaled = 3.9375 }, new() { Hit = 4, Status = "disoriented", Base = 1.75, Scaled = 3.9375 },
            new() { Hit = 6, Status = "shocked", Base = 2.25, Scaled = 5.0625 }],
        Key = SepticKey,
        KeyHit = 8,
        LastHit = 9,
        Seconds = 10
    };

    private protected static CompiledPackExpressions SepticPack(SimStatusCycle? row = null, bool resistance = false, double bonus = 0.2, bool ownModifier = false)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Stats = [.. pack.Stats, new StatDefinition { ID = SepticStat, Name = SepticStat, Format = StatFormats.Percent, Formula = "1" }],
            Talents = [.. pack.Talents.Select(talent => talent.ID == SepticTalent ? talent with
            {
                // With its own modifier too: weapon damage on the same key, as the committed talent has.
                Modifiers = [new StatModifier { Stat = SepticStat, Op = ModifierOps.Flat, Value = new(bonus), RequiresContext = ImmutableDictionary<string, string>.Empty.Add(SepticKey, "true") },
                    .. ownModifier ? talent.Modifiers : []]
            } : talent)],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != SepticTalent)],
                TakenFactors = [.. pack.Simulation.TakenFactors.Where(row => row.Key != SepticKey), new SimTakenFactor { Key = SepticKey, Stat = SepticStat }],
                StatusCycles = [row ?? SepticRow],
                StatusResistance = resistance ? pack.Simulation.StatusResistance : []
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }
}

/// <summary>
/// ADR 0079 stage 1: a talent's cycle of statuses on each enemy (<c>simulation.statusCycles</c>, Septic Shock), on the committed pack with the row in
/// place of Septic Shock's own trigger. The expected cycles are replayed here from the fights' own shots.
/// </summary>
public sealed class StatusCycleEngineTests : FightTests
{
    private static DummyFightResult SepticFight(CompiledPackExpressions pack, double duration = 60, bool driven = true, string? target = null, int? enemies = null, double? focus = null, bool grenade = false,
        string setting = "", string? skill = null, string hits = "100", bool rotated = false)
    {
        var build = BuildSnapshot.Create(pack.Pack);
        build = rotated ? build.WithEquipment("primary_weapon", "primary_weapon_police_m4").WithEquipment("secondary_weapon", "secondary_weapon_scorpio").WithTalentSelection("secondary_weapon", "talent", SepticTalent)
            : build.WithEquipment("primary_weapon", "primary_weapon_scorpio").WithTalentSelection("primary_weapon", "talent", SepticTalent);
        if (skill is not null) { build = build.WithActiveSkillSelection("skill_slot_1", skill); }
        var context = ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon").Add("practical_hit_rate", hits)
            .Add("practical_headshot_share", "0").Add("enemy_hit_rate", "0").Add(SepticKey, setting);
        if (target is not null) { context = context.Add("enemy_target", target).Add("enemy_difficulty", "1"); }
        DummyFightOptions options = new()
        {
            Duration = duration,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = driven,
            IncludeSkills = skill is not null,
            IncludeIncoming = skill is not null || enemies is not null,
            EnemiesAtOnce = enemies,
            FocusSeconds = focus,
            EnemySpacing = grenade ? 1 : null,
            Grenade = grenade ? "grenade_concussion" : null,
            GrenadeUse = grenade ? new() { When = SkillUseCondition.AfterSeconds, Seconds = 5 } : null,
            Rotation = rotated ? new("secondary_weapon") : null,
            CaptureFirstFightEvents = true
        };
        return target is null ? DummyWeaponSimulator.Run(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken);
    }

    // The cycles of full shots at these times: each status's stretches, and the key's.
    private static (List<(double From, double To)> Poison, List<(double From, double To)> Disorient, List<(double From, double To)> Shock, List<(double From, double To)> Key) SepticReplay(
        IEnumerable<double> shots) => SepticReplay(shots.Select(at => (at, 1d)));

    // As above, each shot with the share of its pellets that landed, 0 for a miss.
    private static (List<(double From, double To)> Poison, List<(double From, double To)> Disorient, List<(double From, double To)> Shock, List<(double From, double To)> Key) SepticReplay(
        IEnumerable<(double At, double Share)> shots)
    {
        var (poison, disorient, shock, key) = (new List<(double, double)>(), new List<(double, double)>(), new List<(double, double)>(), new List<(double, double)>());
        var (count, end, since, first) = (0, double.NegativeInfinity, double.NaN, 0d);
        foreach (var (at, share) in shots)
        {
            if (share == 0) { continue; }
            if (at >= end)
            {
                if (count >= 8) { key.Add((since, end)); }
                (count, first) = (0, share);
            }
            if (count == 9) { continue; }
            (count, end) = (count + 1, at + 10);
            if (count == 2) { poison.Add((at, at + 1.75 + 3.9375 * first)); }
            if (count == 4) { disorient.Add((at, at + 1.75 + 3.9375 * first)); }
            if (count == 6) { shock.Add((at, at + 2.25 + 5.0625 * first)); }
            if (count == 8) { since = at; }
        }
        if (count >= 8) { key.Add((since, end)); }
        return (poison, disorient, shock, key);
    }

    private static double SepticSeconds(IEnumerable<(double From, double To)> stretches, double duration) => stretches.Sum(entry => Math.Max(0, Math.Min(duration, entry.To) - entry.From));

    [Fact]
    public void TheCyclePutsItsStatusesOnAtTheirShotsAndMultipliesWhatComesAfter()
    {
        var fight = SepticFight(SepticPack());
        var shots = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot).OrderBy(entry => entry.Time).ToArray();
        var (poison, disorient, shock, key) = SepticReplay(shots.Select(entry => entry.Time));
        // 60 s hold several cycles, each with every status and the key.
        Assert.True(key.Count >= 3 && poison.Count >= 3);
        double Seconds(string status) => fight.TargetStatusUptime[status].Seconds;
        Assert.Equal(SepticSeconds(poison, 60), Seconds("poisoned"), 6);
        Assert.Equal(SepticSeconds(disorient, 60), Seconds("disoriented"), 6);
        Assert.Equal(SepticSeconds(shock, 60), Seconds("shocked"), 6);
        Assert.Equal(SepticSeconds(key, 60), fight.TimedTriggerUptime[SepticKey].Seconds, 6);
        // The poison ticks, as the player's.
        Assert.True(fight.StatusDps!.Mean > 0);
        Assert.Contains(fight.Limitations, note => note.StartsWith("Septic Shock counts its weapon's shots that land on each enemy: shot 2 puts on poisoned for 1.75 to 5.69 s", StringComparison.Ordinal));
        // Against the same fight with a factor of 1, shot by shot: those after a cycle's eighth take the +20%, to its end; the eighth itself doesn't.
        var plain = SepticFight(SepticPack(bonus: 0)).FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot).OrderBy(entry => entry.Time).ToArray();
        Assert.Equal(shots.Select(entry => entry.Time), plain.Select(entry => entry.Time));
        Assert.Equal(shots.Select(shot => key.Any(entry => shot.Time > entry.From && shot.Time < entry.To) ? 1.2 : 1), shots.Select((shot, index) => Math.Round(shot.Damage / plain[index].Damage, 9)));
    }

    [Fact]
    public void AFightReadsTheLengthsFromTheFirstShotsPellets()
    {
        // At a 50% hit rate a shot's damage says how many of its 8 pellets landed. With a factor of 1 nothing else moves it.
        var pack = SepticPack(bonus: 0);
        var pellet = SepticFight(pack).FirstFightEvents.First(entry => entry.Kind == DummyEventKind.Shot).Damage / 8;
        var fight = SepticFight(pack, duration: 120, hits: "50");
        var shots = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot).OrderBy(entry => entry.Time).Select(entry => (entry.Time, Pellets: entry.Damage / pellet)).ToArray();
        Assert.All(shots, shot => Assert.Equal(Math.Round(shot.Pellets), shot.Pellets, 6));
        Assert.True(shots.Select(shot => Math.Round(shot.Pellets)).Distinct().Count() > 3);
        var (poison, disorient, shock, _) = SepticReplay(shots.Select(shot => (shot.Time, Math.Round(shot.Pellets) / 8)));
        Assert.Equal(SepticSeconds(poison, 120), fight.TargetStatusUptime["poisoned"].Seconds, 6);
        Assert.Equal(SepticSeconds(disorient, 120), fight.TargetStatusUptime["disoriented"].Seconds, 6);
        Assert.Equal(SepticSeconds(shock, 120), fight.TargetStatusUptime["shocked"].Seconds, 6);
    }

    [Fact]
    public void TheUsersSettingStandsOnlyWithoutTalentTriggers()
    {
        // Here the talent also has the committed +20% weapon damage on the key: a driven fight keeps it off, another reads it as set.
        var pack = SepticPack(ownModifier: true);
        var driven = SepticFight(pack);
        Assert.Equal(SepticFight(SepticPack()).TotalDps!.Mean, driven.TotalDps!.Mean);
        Assert.Equal(driven.TotalDps!.Mean, SepticFight(pack, setting: "true").TotalDps!.Mean);
        var undriven = SepticFight(pack, driven: false);
        Assert.True(SepticFight(pack, driven: false, setting: "true").TotalDps!.Mean > 1.1 * undriven.TotalDps!.Mean);
        Assert.False(undriven.TimedTriggerUptime.ContainsKey(SepticKey));
        Assert.Equal(0, undriven.TargetStatusUptime.GetValueOrDefault("poisoned")?.Seconds ?? 0);
    }

    [Fact]
    public void AMissedShotCountsForNothing()
    {
        var fight = SepticFight(SepticPack(), hits: "0");
        Assert.Equal(0, fight.TargetStatusUptime.GetValueOrDefault("poisoned")?.Seconds ?? 0);
        Assert.Equal(0, fight.TimedTriggerUptime[SepticKey].Seconds);
    }

    [Fact]
    public void EachEnemyHasItsOwnCount()
    {
        // Moving between two tough enemies after 2 s or more, 1 s a move: each has its own count of the shots it took. Replayed for each, what
        // the enemy being shot held adds up to the fight's.
        var fight = SepticFight(SepticPack(), duration: 90, target: "15", enemies: 2, focus: 2);
        var shots = fight.FirstFightEvents.Where(entry => entry.Kind is DummyEventKind.Shot).OrderBy(entry => entry.Time).Select(entry => entry.Time).ToArray();
        var arrivals = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TargetArrived).Select(entry => entry.Time).Order().Prepend(0).Distinct().ToArray();
        Assert.Equal(0, fight.Kills);
        Assert.True(arrivals.Length > 8);
        int Stay(double at) => arrivals.Count(arrival => arrival <= at) - 1;
        var seconds = 0d;
        foreach (var enemy in new[] { 0, 1 })
        {
            var poison = SepticReplay(shots.Where(at => Stay(at) % 2 == enemy)).Poison;
            Assert.True(poison.Count > 1);
            foreach (var (from, to) in poison)
            {
                // The part of it with this enemy the one being shot: from each arrival to 1 s before the next enemy's.
                for (var stay = enemy; stay < arrivals.Length; stay += 2)
                {
                    var end = stay + 1 < arrivals.Length ? arrivals[stay + 1] - 1 : 90;
                    seconds += Math.Max(0, Math.Min(to, end) - Math.Max(from, arrivals[stay]));
                }
            }
        }
        Assert.Equal(seconds, fight.TargetStatusUptime["poisoned"].Seconds, 6);
    }

    [Fact]
    public void AnEnemysDeathEndsItsCycle()
    {
        // Elites last past the eighth shot and die holding the key: it ends at the death, not 10 s after the shot, and the next one's starts afresh.
        var fight = SepticFight(SepticPack(), target: "6", duration: 120);
        double[] Times(DummyEventKind kind) => [.. fight.FirstFightEvents.Where(entry => entry.Kind == kind).Select(entry => entry.Time).Order()];
        var (shots, deaths) = (Times(DummyEventKind.Shot), Times(DummyEventKind.Kill));
        Assert.True(deaths.Length > 1);
        var held = 0d;
        var cutShort = 0;
        for (var enemy = 0; enemy <= deaths.Length; enemy++)
        {
            var (after, until) = (enemy == 0 ? double.NegativeInfinity : deaths[enemy - 1], enemy < deaths.Length ? deaths[enemy] : 120);
            var key = SepticReplay(shots.Where(at => at > after && at <= until)).Key;
            held += SepticSeconds(key, until);
            cutShort += key.Count(entry => enemy < deaths.Length && entry.From < until && entry.To > until + 1.5);
        }
        Assert.True(cutShort > 0);
        Assert.Equal(held, fight.TimedTriggerUptime[SepticKey].Seconds, 6);
    }

    [Fact]
    public void TheFactorIsEachEnemysOwn()
    {
        // Only the first of two enemies is shot, and holds the key from its first shot. A grenade reaches both, a metre apart: the first takes
        // the +20%, the second doesn't.
        double[] Bursts(double bonus) => [.. SepticFight(SepticPack(SepticRow with { KeyHit = 1 }, bonus: bonus), duration: 15, target: "15", enemies: 2, grenade: true)
            .FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.GrenadeHit).Select(entry => entry.Damage)];
        var (with, without) = (Bursts(0.2), Bursts(0));
        Assert.NotEmpty(with);
        Assert.All(with.Zip(without, (more, less) => Math.Round(more / less, 9)).Chunk(2), pair => Assert.Equal([1, 1.2], pair.Order()));
    }

    [Fact]
    public void TheFactorReachesSkillsToo()
    {
        var with = SepticFight(SepticPack(), target: "15", skill: "skill_assault_turret", duration: 30);
        var without = SepticFight(SepticPack(SepticRow with { Key = SepticKey, KeyHit = 9, LastHit = 9, Seconds = 0.01 }), target: "15", skill: "skill_assault_turret", duration: 30);
        Assert.True(with.TimedTriggerUptime[SepticKey].Seconds > 5);
        Assert.Equal(0, without.TimedTriggerUptime[SepticKey].Seconds);
        Assert.InRange(with.SkillDps!.Total.Mean / without.SkillDps!.Total.Mean, 1.02, 1.2);
    }

    [Fact]
    public void OnlyItsOwnWeaponCountsAndTheCycleOutlastsASwap()
    {
        // The Scorpio in the second slot: its shots alone count, and the M4's take the +20% while the cycle runs.
        var fight = SepticFight(SepticPack(SepticRow with { KeyHit = 5 }), rotated: true, duration: 60);
        var events = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot).OrderBy(entry => entry.Time).ToArray();
        var scorpio = events.Where(entry => entry.WeaponSlot == "secondary_weapon").Select(entry => entry.Time).ToArray();
        Assert.True(scorpio.Length >= 7);
        // The M4's shots do one amount, and 1.2 times it from the fifth of the Scorpio's to the cycle's end: before, between and after.
        var key = new List<(double From, double To)>();
        var (count, end) = (0, double.NegativeInfinity);
        foreach (var at in scorpio)
        {
            if (at >= end) { count = 0; }
            if (count == 9) { continue; }
            (count, end) = (count + 1, at + 10);
            if (count >= 5) { key.Add((count == 5 ? at : key[^1].From, end)); }
        }
        var rifle = events.Where(entry => entry.WeaponSlot == "primary_weapon").ToArray();
        var plain = rifle[0].Damage;
        Assert.All(rifle, shot => Assert.Equal(key.Any(entry => shot.Time > entry.From && shot.Time < entry.To) ? 1.2 : 1, shot.Damage / plain, 9));
        Assert.Contains(rifle, shot => shot.Time > key[0].To);
        Assert.Contains(rifle, shot => shot.Time < key[0].To && shot.Time > key[0].From);
    }

    private static FightEnemy CycleEnemy(int place = 0) => new(place, -1, null, 0, 1000, 0, 1, ["primary_weapon"], null);

    [Fact]
    public void TheFirstShotsPelletsSetEveryLength()
    {
        var state = new StatusCycleState([SepticRow]);
        var enemy = CycleEnemy();
        // Two of the first shot's 8 pellets, then all: the lengths stay at a quarter (the owner's call: the script's reading).
        Assert.Null(state.Hit(0, enemy, 2, 0));
        Assert.Equal(("poisoned", 1.75 + 3.9375 / 4), state.Hit(0, enemy, 8, 1));
        Assert.Null(state.Hit(0, enemy, 8, 2));
        Assert.Equal(("disoriented", 1.75 + 3.9375 / 4), state.Hit(0, enemy, 8, 3));
        Assert.Null(state.Hit(0, enemy, 8, 4));
        Assert.Equal(("shocked", 2.25 + 5.0625 / 4), state.Hit(0, enemy, 8, 5));
        // Another enemy is on its own count, and more pellets than the row's count as all.
        var other = CycleEnemy(1);
        Assert.Null(state.Hit(0, other, 9, 5.5));
        Assert.Equal(("poisoned", 5.6875), state.Hit(0, other, 1, 5.75));
        Assert.Null(state.Hit(0, enemy, 8, 6));
        Assert.False(state.Holds(SepticKey, enemy, 6.5));
        Assert.Null(state.Hit(0, enemy, 8, 7));
        Assert.True(state.Holds(SepticKey, enemy, 7));
        Assert.False(state.Holds(SepticKey, other, 7));
        // The ninth is the last to move the end: 10 s after it the cycle's over, however many land meanwhile.
        Assert.Null(state.Hit(0, enemy, 8, 8));
        Assert.Null(state.Hit(0, enemy, 8, 17));
        Assert.True(state.Holds(SepticKey, enemy, 17.999));
        Assert.False(state.Holds(SepticKey, enemy, 18));
        // The next shot starts another, with its own share, and the key's last stretch still counts back over the start.
        Assert.Null(state.Hit(0, enemy, 4, 18.5));
        Assert.False(state.Holds(SepticKey, enemy, 18.5));
        Assert.Equal(0.5, state.OnSpan(SepticKey, enemy, 17.5, 19), 9);
        Assert.Equal(("poisoned", 1.75 + 3.9375 / 2), state.Hit(0, enemy, 8, 19));
        // Short of nine, it ends 10 s after the last.
        Assert.Null(state.Hit(0, enemy, 8, 29));
        Assert.Equal(("poisoned", 5.6875), state.Hit(0, enemy, 1, 30));
    }

    [Fact]
    public void TheKeysTimeIsTheEnemyBeingShots()
    {
        var state = new StatusCycleState([SepticRow with { KeyHit = 1 }]);
        var (first, second) = (CycleEnemy(), CycleEnemy(1));
        state.Hold(first, 0);
        state.Hit(0, first, 8, 1);
        // Away from 3 to 5 s, then back, to its death at 6 s; the next arrives at 7 and is hit at 8.
        state.Hold(second, 3);
        state.Hold(first, 5);
        state.Died(6);
        Assert.False(state.Holds(SepticKey, first, 6));
        state.Hold(second, 7);
        state.Hit(0, second, 8, 8);
        Assert.Equal((SepticKey, 2d + 1 + 2), Assert.Single(state.Measure(10)));
    }
}
