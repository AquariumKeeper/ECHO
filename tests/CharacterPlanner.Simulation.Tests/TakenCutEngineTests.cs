using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0068: a Prototype augment's cut to the damage the player takes (<c>simulation.takenCuts</c>, Quantum), in driven fights under fire.</summary>
public sealed class TakenCutEngineTests : FightTests
{
    // The committed pack with Quantum's row (R241: 0.3 for 2 s, a draw at most once a second, none for 0.1 s after), or other times, on a test
    // stat for a fixed chance or the augment's own.
    // With a factor formula, the row reads its factor from a test stat instead, its own factor set to 1.
    private static CompiledPackExpressions TakenCutPack(string chance, string chanceStat = "test_cut_taken_chance", double duration = 2, double every = 1, double lockout = 0.1,
        string? factor = null)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Stats = [.. pack.Stats, new() { ID = "test_cut_taken_chance", Name = "Test taken cut chance", Formula = chance },
                new() { ID = "test_cut_taken_factor", Name = "Test taken cut factor", Formula = factor ?? "1" }],
            Simulation = pack.Simulation with
            {
                TakenCuts = [new()
                {
                    Augment = "augment_quantum",
                    ChanceStat = chanceStat,
                    Factor = factor is null ? 0.3 : 1,
                    FactorStat = factor is null ? "" : "test_cut_taken_factor",
                    Duration = duration,
                    Every = every,
                    Lockout = lockout
                }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult TakenCutFight(CompiledPackExpressions pack, BuildSnapshot? build = null, string target = "6", string hits = "20", bool driven = true, bool incoming = true, double duration = 30) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build ?? R227Build("primary_weapon_m16a2"), Context.Add("enemy_target", target).Add("enemy_difficulty", "4")
            .Add("practical_hit_rate", "100").Add("practical_headshot_share", "0").Add("enemy_hit_rate", hits).SetItem("prototype_activity", "0"),
            new() { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = driven, IncludeIncoming = incoming, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);

    // The player's damage events up to the first down, after which a hit's damage is the downed pool's.
    private static DummyEvent[] DamageTaken(DummyFightResult result, DummyEventKind kind)
    {
        var downed = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Downed).Select(e => e.Time).DefaultIfEmpty(double.PositiveInfinity).Min();
        return [.. result.FirstFightEvents.Where(e => e.Kind == kind && e.Time < downed)];
    }

    [Theory]
    // Quantum's times: with every draw a success, the next waits for the cut's end and 0.1 s more.
    [InlineData("6", 2, 1, 0.1)]
    // A short cut and a long wait: the wait decides when the next draw comes.
    [InlineData("6", 0.5, 3, 0)]
    // A long lockout after a short cut: the lockout decides.
    [InlineData("6", 0.5, 0, 1.5)]
    // Target 5's nail guns bleed the player: the ticks are cut as the hits are, and with no waits, they draw too.
    [InlineData("5", 2, 1, 0.1)]
    [InlineData("5", 0.05, 0, 0)]
    public void EachDamageTakenDrawsAndASuccessCutsTheNext(string target, double duration, double every, double lockout)
    {
        // Each hit and tick on the player who isn't down, in order, against a model of the row: one cut lands at 0.3 of its kind's full damage,
        // the rest in full, the one that draws included. One that downs the player draws, but takes only what was left.
        static (DummyEvent Damage, bool Downs)[] Taken(DummyFightResult result)
        {
            var events = result.FirstFightEvents;
            var downs = events.Where(e => e.Kind == DummyEventKind.Downed).Select(e => e.Time).ToArray();
            var backs = events.Where(e => e.Kind is DummyEventKind.Revived or DummyEventKind.Died).Select(e => e.Time).ToArray();
            var damage = events.Where(e => e.Kind is DummyEventKind.EnemyHit or DummyEventKind.PlayerStatusTick).ToList();
            // The hit that downs the player comes just before its Downed event; while down, damage is the downed pool's.
            var downing = downs.Select(at => damage.Last(e => e.Time <= at)).ToHashSet();
            return [.. damage.Where(e => downing.Contains(e) || !downs.Any(from => from <= e.Time && !backs.Any(to => to > from && to <= e.Time)))
                .Select(e => (e, downing.Contains(e)))];
        }
        var plain = Taken(TakenCutFight(TakenCutPack("0"), target: target, duration: 60));
        var full = plain.Where(e => !e.Downs).GroupBy(e => e.Damage.Kind).ToDictionary(group => group.Key, group => group.Max(e => e.Damage.Damage));
        var taken = Taken(TakenCutFight(TakenCutPack("1", duration: duration, every: every, lockout: lockout), target: target, duration: 60));
        Assert.True(taken.Length > 5, $"{taken.Length}");
        var (until, ready) = (double.NegativeInfinity, 0d);
        var (cut, cutTicks, waited, lockedOut) = (0, 0, 0, 0);
        var drew = new HashSet<DummyEventKind>();
        foreach (var (damage, downs) in taken)
        {
            var expected = damage.Time < until ? 0.3 * full[damage.Kind] : full[damage.Kind];
            if (downs) { Assert.True(damage.Damage <= expected + 1e-6); }
            else { Assert.Equal(expected, damage.Damage, 6); }
            cut += damage.Time < until ? 1 : 0;
            cutTicks += damage.Time < until && damage.Kind == DummyEventKind.PlayerStatusTick ? 1 : 0;
            waited += damage.Time >= until + lockout && damage.Time < ready ? 1 : 0;
            lockedOut += damage.Time >= until && damage.Time < until + lockout && damage.Time >= ready ? 1 : 0;
            if (damage.Time >= ready && damage.Time >= until + lockout)
            {
                (ready, until) = (damage.Time + every, damage.Time + duration);
                drew.Add(damage.Kind);
            }
        }
        if (duration >= 0.5) { Assert.True(cut > 1, $"{cut}"); }
        if (every > duration + lockout) { Assert.True(waited > 0); }
        if (lockout > every) { Assert.True(lockedOut > 0); }
        if (target == "5" && duration >= 0.5) { Assert.True(cutTicks > 0); }
        if (target == "5" && every == 0) { Assert.Contains(DummyEventKind.PlayerStatusTick, drew); }
    }

    [Fact]
    public void DrawsThatFailChangeNothing()
    {
        // A chance that never succeeds draws on its own stream, so the fight is the one without the row; so is one without talent triggers.
        var none = TakenCutFight(CommittedPack());
        Assert.Equal(none.FirstFightEvents, TakenCutFight(TakenCutPack("0.000000000001")).FirstFightEvents);
        Assert.Equal(TakenCutFight(CommittedPack(), driven: false).FirstFightEvents, TakenCutFight(TakenCutPack("1"), driven: false).FirstFightEvents);
    }

    [Fact]
    public void QuantumIsPlayedOnlyUnderFire()
    {
        var pack = TakenCutPack("0", "augment_quantum");
        var build = Augmented(pack.Pack, "primary_weapon_acr", ("mask", "augment_quantum"));
        static bool Silent(DummyFightResult result) => result.Limitations.Any(note => note.StartsWith("These Prototype augments do nothing in fights", StringComparison.Ordinal) &&
            note.Contains("Quantum", StringComparison.Ordinal));
        static bool Described(DummyFightResult result) => result.Limitations.Any(note => note.StartsWith("The Quantum augment draws its chance", StringComparison.Ordinal) &&
            note.Contains("by 0.3 for 2 s", StringComparison.Ordinal));
        var played = TakenCutFight(pack, build);
        Assert.False(Silent(played));
        Assert.True(Described(played));
        // Without talent triggers, without enemy fire, or without the row, it does nothing, and the fight says so.
        Assert.True(Silent(TakenCutFight(pack, build, driven: false)));
        Assert.True(Silent(TakenCutFight(pack, build, incoming: false)));
        var committed = CommittedPack().Pack;
        var rowless = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(committed with
        { Simulation = committed.Simulation with { TakenCuts = [] } }).Compiled);
        Assert.True(Silent(TakenCutFight(rowless, build)));
        Assert.False(Described(TakenCutFight(rowless, build)));
    }

    [Fact]
    public void AFactorStatCutsAsItsValue()
    {
        // The stat's 0.3 cuts as the row's own 0.3 did: the same hits, at the same damage. Build 6691917's Quantum follows the armor cores so.
        DummyEvent[] Hits(CompiledPackExpressions pack) => DamageTaken(TakenCutFight(pack), DummyEventKind.EnemyHit);
        var fixedCut = Hits(TakenCutPack("1"));
        Assert.Equal(fixedCut.Select(e => (e.Time, Math.Round(e.Damage, 6))), Hits(TakenCutPack("1", factor: "0.3")).Select(e => (e.Time, Math.Round(e.Damage, 6))));
        // At 0.5 the first cut hit takes more (the player may go down sooner after, so the totals don't compare).
        var (atFixed, atHalf) = fixedCut.Zip(Hits(TakenCutPack("1", factor: "0.5"))).First(pair => Math.Abs(pair.First.Damage - pair.Second.Damage) > 1e-6);
        Assert.True(atHalf.Damage > atFixed.Damage);
        var statted = TakenCutPack("1", factor: "0.3");
        var augmented = Augmented(statted.Pack, "primary_weapon_acr", ("mask", "augment_quantum"));
        Assert.Contains(TakenCutFight(statted, augmented).Limitations, note => note.Contains("by test_cut_taken_factor, read with the weapon in hand as it draws,", StringComparison.Ordinal));
        Assert.Equal("weapon-stat-invalid", Assert.Throws<SimulationException>(() => TakenCutFight(TakenCutPack("1", factor: "1.5"))).Code);
    }

    [Fact]
    public void TakenCutRowsValidateAndRoundTrip()
    {
        var pack = TakenCutPack("0.5").Pack;
        var loaded = PackValidator.Load(PackWriter.Write(pack));
        var row = pack.Simulation.TakenCuts[0];
        Assert.Equal(row, Assert.Single(loaded.Compiled!.Pack.Simulation.TakenCuts));
        string[] Errors(params SimTakenCut[] rows) => [.. PackValidator.Validate(pack with { Simulation = pack.Simulation with { TakenCuts = [.. rows] } }).Diagnostics
            .Where(d => d.Severity == "error").Select(d => d.Path)];
        Assert.Empty(Errors(row with { Every = 0, Lockout = 0, Factor = 0 }));
        Assert.Equal(["simulation.takenCuts[0].augment"], Errors(row with { Augment = "augment_nothing" }));
        Assert.Equal(["simulation.takenCuts[1].augment"], Errors(row, row));
        Assert.Equal(["simulation.takenCuts[0].chanceStat"], Errors(row with { ChanceStat = "" }));
        Assert.Equal(["simulation.takenCuts[0].factor"], Errors(row with { Factor = 1.5 }));
        Assert.Equal(["simulation.takenCuts[0].factor"], Errors(row with { Factor = double.NaN }));
        Assert.Equal(["simulation.takenCuts[0].duration"], Errors(row with { Duration = 0 }));
        Assert.Equal(["simulation.takenCuts[0].duration"], Errors(row with { Duration = 61 }));
        Assert.Equal(["simulation.takenCuts[0].every"], Errors(row with { Every = -1 }));
        Assert.Equal(["simulation.takenCuts[0].lockout"], Errors(row with { Lockout = 61 }));
        Assert.Equal(["simulation.takenCuts[0].factorStat"], Errors(row with { FactorStat = "nothing" }));
        var statted = TakenCutPack("0.5", factor: "0.3").Pack;
        Assert.Equal(statted.Simulation.TakenCuts[0], Assert.Single(PackValidator.Load(PackWriter.Write(statted)).Compiled!.Pack.Simulation.TakenCuts));
        Assert.DoesNotContain("factorStat", System.Text.Encoding.UTF8.GetString(PackWriter.Write(pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
    }
}
