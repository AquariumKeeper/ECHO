using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    // R271's concussion grenade, for 100,000 a burst. These packs hold only the rows a test gives them: the committed pack's own
    // (r273.candidate.1) are GrenadeRowsTests's.
    private protected static SimGrenade GrenadeRow() => new()
    {
        Id = "test_concussion",
        Name = "Test Grenade",
        Damage = "test_grenade",
        Within = 3,
        Full = 1,
        Edge = 0.6,
        Fuse = 2,
        Throw = 0.75,
        Ready = 1.9,
        Capacity = 3
    };

    private protected static CompiledPackExpressions GrenadePack(SimGrenade? row, string radius = "0", string capacity = "0", string damage = "100000")
    {
        var pack = CommittedPack().Pack;
        pack = pack with
        {
            Stats = [.. pack.Stats, new StatDefinition { ID = "test_grenade", Name = "Test Grenade", Formula = damage },
                new StatDefinition { ID = "test_grenade_radius", Name = "Test Grenade Radius", Formula = radius },
                new StatDefinition { ID = "test_grenade_capacity", Name = "Test Grenade Capacity", Formula = capacity }],
            // A setting for a second hit's key, as Hoarder's was until R276.
            NumericContextInputs = [.. pack.NumericContextInputs, new NumericContextInputDefinition { ID = "test_extra_enemies", Name = "Test Extra Enemies", Min = 0, Max = 10, Step = 1 }],
            Simulation = pack.Simulation with
            {
                Grenades = row is null ? [] : [row],
                GrenadeRefills = [],
                GrenadeExtraHits = [],
                GrenadeFireworks = [],
                Triggers = [.. pack.Simulation.Triggers.Where(rule => !rule.On.StartsWith("grenade_", StringComparison.Ordinal))],
                // Sledgehammer's factor needs its grenade rule.
                TakenFactors = [.. pack.Simulation.TakenFactors.Where(taken => taken.Key != "sledgehammer_target_marked")]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    // An ACR whose shots all miss, against an enemy that lasts, throwing the pack's grenade unless told otherwise.
    private protected static DummyFightResult GrenadeFight(CompiledPackExpressions pack, DummyFightOptions? options = null, string? grenade = "test_concussion", string target = "6") =>
        DummyWeaponSimulator.RunAgainstTargets(pack, Equip(pack.Pack, "primary_weapon_acr"),
            Context.Add("enemy_target", target).Add("enemy_difficulty", "4").Add("practical_hit_rate", "0").Add("enemy_hit_rate", "0"),
            (options ?? new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 20 }) with
            { Mode = SimulationMode.Random, Iterations = 1, Seed = 1, CaptureFirstFightEvents = true, Grenade = grenade },
            cancellationToken: TestContext.Current.CancellationToken);

    private protected static double[] GrenadeTimes(DummyFightResult result, DummyEventKind kind) =>
        [.. result.FirstFightEvents.Where(entry => entry.Kind == kind).Select(entry => Math.Round(entry.Time, 6))];

    private protected static double[] GrenadeHits(DummyFightResult result) =>
        [.. result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.GrenadeHit).Select(entry => Math.Round(entry.Damage, 3))];
}

/// <summary>ADR 0077 stage 1: a grenade the player throws, in driven fights that choose one, on a row of its own.</summary>
public sealed class GrenadeTests : FightTests
{
    [Fact]
    public void AThrowStopsTheGunAndItsGrenadeBurstsAfterItsFuse()
    {
        var result = GrenadeFight(GrenadePack(GrenadeRow()));
        var thrown = GrenadeTimes(result, DummyEventKind.GrenadeThrown);
        // Three carried, the first at once, each at the first decision 1.9 s or more after the last.
        Assert.Equal(3, thrown.Length);
        Assert.Equal(0, thrown[0]);
        Assert.All(thrown.Zip(thrown.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, 1.9, 2.1));
        // Each bursts 2 s after its 0.75 s throw ends, whole on the enemy it was thrown at.
        Assert.Equal(thrown.Select(at => Math.Round(at + 2.75, 6)), GrenadeTimes(result, DummyEventKind.GrenadeHit));
        Assert.Equal([100000d, 100000, 100000], GrenadeHits(result));
        // No shot is fired while a throw is under way.
        var shots = GrenadeTimes(result, DummyEventKind.Shot);
        Assert.All(thrown, at => Assert.DoesNotContain(shots, shot => shot >= at && shot < at + 0.75 - 1e-9));
        Assert.Equal(0.75, shots[0]);
        Assert.Equal(3, result.GrenadeThrows);
        Assert.Equal(300000d / 20, result.GrenadeDps!.Mean, 6);
        Assert.Contains(result.Limitations, note => note.StartsWith("Test Grenade: 3 carried and not refilled, each thrown at the enemy being shot when ready", StringComparison.Ordinal));
        // Without a grenade chosen the row changes nothing.
        var plain = GrenadeFight(GrenadePack(GrenadeRow()), grenade: null);
        var none = GrenadeFight(GrenadePack(null), grenade: null);
        Assert.Null(plain.GrenadeDps);
        Assert.Null(plain.GrenadeThrows);
        Assert.Empty(GrenadeTimes(plain, DummyEventKind.GrenadeThrown));
        Assert.Equal(none.TotalDps!.Mean, plain.TotalDps!.Mean);
        Assert.Equal(GrenadeTimes(none, DummyEventKind.Shot), GrenadeTimes(plain, DummyEventKind.Shot));
        Assert.DoesNotContain(plain.Limitations, note => note.StartsWith("Test Grenade", StringComparison.Ordinal));
    }

    [Fact]
    public void AGrenadeReachesTheOthersNearItForLess()
    {
        DummyFightOptions Group(double? spacing) => new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 3, EnemiesAtOnce = 4, EnemySpacing = spacing };
        // Neighbours 2 m apart: the one thrown at in full, then 80% at 2 m (full to 1 m, 60% at 3 m); the one 4 m away is out of reach.
        Assert.Equal([100000d, 80000], GrenadeHits(GrenadeFight(GrenadePack(GrenadeRow()), Group(2))));
        // Grenade Radius widens the reach to 6 m: 92% at 2 m, 76% at 4 m and 60% at its edge, 6 m.
        Assert.Equal([100000d, 92000, 76000, 60000], GrenadeHits(GrenadeFight(GrenadePack(GrenadeRow() with { RadiusStat = "test_grenade_radius" }, radius: "1"), Group(2))));
        // Without a spacing it reaches nobody else.
        var alone = GrenadeFight(GrenadePack(GrenadeRow()), Group(null));
        Assert.Equal([100000d], GrenadeHits(alone));
        Assert.Contains(alone.Limitations, note => note.Contains("on that enemy alone", StringComparison.Ordinal));
    }

    [Fact]
    public void ABurstLandsWhereItsEnemyStoodThoughThatEnemyDied()
    {
        // The second grenade is thrown at the enemy the first kills before the second bursts; it still lands on the spot, reaching whoever
        // is near it then.
        var result = GrenadeFight(GrenadePack(GrenadeRow(), damage: "1000000000"),
            new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 8, EnemiesAtOnce = 4, EnemySpacing = 2 }, target: "1");
        var thrown = GrenadeTimes(result, DummyEventKind.GrenadeThrown);
        var bursts = GrenadeTimes(result, DummyEventKind.GrenadeHit).Distinct().ToArray();
        Assert.True(thrown.Length >= 2);
        Assert.Equal(thrown.Select(at => Math.Round(at + 2.75, 6)), bursts);
    }

    [Fact]
    public void ThrowsWaitForTheirConditionAndTheirCount()
    {
        DummyFightOptions Throwing(SkillUseCondition? use) => new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 20, GrenadeUse = use };
        // After 5 s, then on its wait.
        var late = GrenadeTimes(GrenadeFight(GrenadePack(GrenadeRow()), Throwing(new() { When = SkillUseCondition.AfterSeconds, Seconds = 5 })), DummyEventKind.GrenadeThrown);
        Assert.Equal(3, late.Length);
        Assert.InRange(late[0], 5, 5.2);
        // Capacity adds the stat's whole grenades.
        Assert.Equal(5, GrenadeFight(GrenadePack(GrenadeRow() with { CapacityStat = "test_grenade_capacity" }, capacity: "2.5")).GrenadeThrows);
        // With at least as many enemies as the count.
        var waiting = new DummyFightOptions { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 5, EnemiesAtOnce = 2, GrenadeUse = new() { When = SkillUseCondition.EnemiesAtLeast, Count = 2 } };
        Assert.Equal(0, GrenadeTimes(GrenadeFight(GrenadePack(GrenadeRow()), waiting), DummyEventKind.GrenadeThrown)[0]);
    }

    [Fact]
    public void ABurstsKillIsSettledAsABlasts()
    {
        // With every shot missing, only the bursts kill: each enemy dies to one, as it lands, and the next comes on.
        var result = GrenadeFight(GrenadePack(GrenadeRow(), damage: "1000000000"), target: "1");
        var bursts = GrenadeTimes(result, DummyEventKind.GrenadeHit);
        Assert.NotEmpty(bursts);
        Assert.Equal(bursts, GrenadeTimes(result, DummyEventKind.Kill));
        Assert.Equal(bursts.Length, result.Kills);
    }

    [Fact]
    public void AFightRefusesAGrenadeItCantThrow()
    {
        var pack = GrenadePack(GrenadeRow());
        string Refused(DummyFightOptions options, string? grenade = "test_concussion") => Assert.Throws<SimulationException>(() => GrenadeFight(pack, options, grenade)).Code;
        Assert.Equal("grenade-unsupported", Refused(new() { Duration = 5 }));
        Assert.Equal("grenade-unsupported", Refused(new() { DriveSimpleBuffs = true, Duration = 5 }, "no_such_grenade"));
        Assert.Equal("grenade-unsupported", Refused(new() { DriveSimpleBuffs = true, Duration = 5, GrenadeUse = new() { When = SkillUseCondition.KeyOn, Key = "galvanize_active" } }));
        Assert.Equal("grenade-unsupported", Refused(new() { DriveSimpleBuffs = true, Duration = 5, GrenadeUse = new() { When = SkillUseCondition.EnemiesAtLeast, Count = 2 } }));
        Assert.Throws<ArgumentException>(() => GrenadeFight(pack, new() { DriveSimpleBuffs = true, Duration = 5, GrenadeUse = new() }, grenade: null));
        Assert.Throws<ArgumentException>(() => GrenadeFight(pack, new() { DriveSimpleBuffs = true, Duration = 5, GrenadeUse = new() { When = SkillUseCondition.AfterSeconds } }));
    }

    [Fact]
    public void GrenadeRowsValidateAndRoundTrip()
    {
        var row = GrenadeRow() with { ArmorStat = "test_grenade", RadiusStat = "test_grenade_radius", CapacityStat = "test_grenade_capacity" };
        var pack = GrenadePack(row).Pack;
        Assert.Equivalent(row, Assert.Single(PackValidator.Load(PackWriter.Write(pack)).Compiled!.Pack.Simulation.Grenades), strict: true);
        var bare = GrenadeRow() with { Full = 0, Edge = 1 };
        Assert.Equivalent(bare, Assert.Single(PackValidator.Load(PackWriter.Write(GrenadePack(bare).Pack)).Compiled!.Pack.Simulation.Grenades), strict: true);
        string[] Errors(params SimGrenade[] rows) => [.. PackValidator.Validate(pack with { Simulation = pack.Simulation with { Grenades = [.. rows] } }).Diagnostics
            .Where(d => d.Severity == "error").Select(d => d.Path.Replace("simulation.grenades", "", StringComparison.Ordinal))];
        Assert.Empty(Errors(row, row with { Id = "other" }));
        Assert.Equal(["[1].id"], Errors(row, row));
        Assert.Equal(["[0].id"], Errors(row with { Id = "" }));
        Assert.Equal(["[0].name"], Errors(row with { Name = " " }));
        Assert.Equal(["[0].damage"], Errors(row with { Damage = "nothing" }));
        Assert.Equal(["[0].armorStat"], Errors(row with { ArmorStat = "nothing" }));
        Assert.Equal(["[0].within"], Errors(row with { Within = 0, Full = 0 }));
        Assert.Equal(["[0].full"], Errors(row with { Full = 4 }));
        Assert.Equal(["[0].edge"], Errors(row with { Edge = 1.5 }));
        Assert.Equal(["[0].fuse"], Errors(row with { Fuse = -1 }));
        Assert.Equal(["[0].throw", "[0].ready"], Errors(row with { Throw = 0, Ready = -1 }));
        Assert.Equal(["[0].ready"], Errors(row with { Ready = 0.5 }));
        Assert.Equal(["[0].capacity"], Errors(row with { Capacity = 0 }));
    }
}
