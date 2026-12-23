using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    // R274's placement: one mini on each side 4 m out, one in each corner, two bursting at each of four times.
    private protected static SimGrenade ClusterRow(double off, double within = 2) => GrenadeRow() with
    {
        Capacity = 1,
        Within = within,
        Scatter = new SimGrenadeScatter
        {
            Off = off,
            Pieces = [new(4, 4, -1, 1), new(-4, -4, -1, 1), new(-1, 1, 4, 4), new(-1, 1, -4, -4),
                new(1.5, 3.5, 1.5, 3.5), new(-3.5, -1.5, 1.5, 3.5), new(1.5, 3.5, -3.5, -1.5), new(-3.5, -1.5, -3.5, -1.5)],
            Delays = [0.08, 0.08, 0.16, 0.16, 0.24, 0.24, 0.32, 0.32]
        }
    };
}

/// <summary>ADR 0078 stage 7: a grenade that bursts as mini grenades around a spot off its enemy (the cluster grenade).</summary>
public sealed class GrenadeScatterTests : FightTests
{
    // One mini, always at the landing point, bursting with the fuse.
    private static SimGrenade OneMini(double off) => ClusterRow(off) with
    { Scatter = new SimGrenadeScatter { Off = off, Pieces = [new(0, 0, 0, 0)], Delays = [0] } };

    private static DummyFightResult ClusterFight(SimGrenade row, int? enemies = null, double spacing = 1, int iterations = 1, string damage = "1000", params string[] talents) =>
        ClusterFight(StatusGrenadePack(row, damage), enemies, spacing, iterations, talents);

    private static DummyFightResult ClusterFight(CompiledPackExpressions pack, int? enemies, double spacing, int iterations, params string[] talents)
    {
        var build = Equip(pack.Pack, "primary_weapon_acr");
        foreach (var talent in talents) { build = WithTalent(pack.Pack, build, talent); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("practical_hit_rate", "0").Add("enemy_hit_rate", "0"),
            new()
            {
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                Duration = 4,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                CaptureFirstFightEvents = true,
                Grenade = "test_concussion",
                EnemiesAtOnce = enemies,
                EnemySpacing = enemies is null ? null : spacing
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    // R274's own simulation of the placement: the damage taken at each distance, in one mini grenade's full damage, at 2 m and at 3 m of radius.
    [InlineData(0, 2, 0)]
    [InlineData(1, 2, 0.10)]
    [InlineData(2, 2, 0.41)]
    [InlineData(3, 2, 1.16)]
    [InlineData(4, 2, 1.13)]
    [InlineData(5, 2, 0.71)]
    [InlineData(6, 2, 0.10)]
    [InlineData(7, 2, 0)]
    [InlineData(0, 3, 0.48)]
    [InlineData(3, 3, 1.88)]
    [InlineData(5, 3, 1.30)]
    [InlineData(7, 3, 0.11)]
    public void TheClusterDoesWhatItsSourcesPlacementDoesAtEachDistance(double off, double within, double blasts)
    {
        var result = ClusterFight(ClusterRow(off, within), iterations: 4000);
        Assert.Equal(blasts, result.GrenadeDps!.Mean * 4 / 1000, 0.03);
        Assert.Equal(1, result.GrenadeThrows);
    }

    [Fact]
    public void EachMiniBurstsInItsTurnByItsDistanceFromEachEnemy()
    {
        // Everyone in reach of every mini, so all eight show: two at each of the four times after the 2.75 s burst.
        var result = ClusterFight(ClusterRow(3.5, within: 50));
        Assert.Equal([2.83, 2.83, 2.91, 2.91, 2.99, 2.99, 3.07, 3.07], GrenadeTimes(result, DummyEventKind.GrenadeHit));
        // One mini where the grenade lands, 1.2 m off: the falloff is by the straight distance to each enemy on the line, 1.2 m, then 1.56 m.
        double Share(double along) => Math.Round(1000 * (1 - 0.4 * (Math.Sqrt(along * along + 1.44) - 1)), 3);
        Assert.Equal([Share(0), Share(1)], GrenadeHits(ClusterFight(OneMini(1.2), enemies: 4)));
        Assert.Equal([Share(0)], GrenadeHits(ClusterFight(OneMini(1.2))));
        Assert.Equal([Share(0)], GrenadeHits(ClusterFight(OneMini(1.2), enemies: 4, spacing: 1.7)));
        // Out of its reach of the line, it hits nobody.
        Assert.Empty(GrenadeHits(ClusterFight(OneMini(2.1), enemies: 4)));
        Assert.Empty(GrenadeHits(ClusterFight(OneMini(2.1))));
        Assert.Contains(result.Limitations, note => note.Contains("assumed to land 3.5 m from that enemy, off the enemies' line, as 8 mini grenades around that spot", StringComparison.Ordinal));
        // A dummy takes it as one enemy does.
        var pack = StatusGrenadePack(OneMini(1.2), "1000");
        var dummy = DummyWeaponSimulator.Run(pack, Equip(pack.Pack, "primary_weapon_acr"), Context.Add("practical_hit_rate", "0"),
            new() { DriveSimpleBuffs = true, Duration = 4, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, CaptureFirstFightEvents = true, Grenade = "test_concussion" },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([Share(0)], GrenadeHits(dummy));
    }

    [Fact]
    public void AMiniGrenadesHitAndKillAreNoGrenades()
    {
        // Lethal minis on every enemy: kills, but no grenade hit, effect or kill, and Hoarder brings no second hit. The throw is heard, and so is
        // each kill as an ordinary one (Unstoppable Force's stacks).
        Assert.True(ClusterFight(OneMini(1), 3, 1, 1, "1000000000", "gear_talent_unstoppable_force").TimedTriggerUptime["unstoppable_force_stacks"].MeanStacks > 0);
        double Uptime(string on, string damage = "1000000000") => ClusterFight(StatusGrenadePack(OneMini(1), damage, EffectCount(on, anyEnemy: on is "grenade_hit" or "grenade_effect")), 3, 1, 1, OverTheTop)
            .TimedTriggerUptime["test_effects"].Seconds;
        Assert.True(ClusterFight(OneMini(1), enemies: 3, damage: "1000000000").Kills >= 2);
        foreach (var on in new[] { "grenade_hit", "grenade_effect", "grenade_kill" }) { Assert.Equal(0, Uptime(on)); }
        Assert.Equal(0, Uptime("grenade_hit", "1"));
        Assert.True(Uptime("grenade_throw") > 0);
        var pack = StatusGrenadePack(OneMini(1), "1000").Pack;
        var hoarder = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with { GrenadeExtraHits = [new SimGrenadeExtraHit { Talent = "gear_talent_hoarder", Share = 0.25, Delay = 0.1, Most = 10 }] }
        }).Compiled);
        Assert.Equal(GrenadeHits(ClusterFight(OneMini(1), enemies: 3)), GrenadeHits(ClusterFight(hoarder, 3, 1, 1, "gear_talent_hoarder")));
    }

    [Fact]
    public void MinisReachTheOthersByWhereTheyComeDown()
    {
        // Landing at the enemy thrown at, the first of three 2 m apart: the source's damage at 0, 2 and 4 m, together.
        var group = ClusterFight(ClusterRow(0), enemies: 3, spacing: 2, iterations: 4000);
        Assert.Equal(0 + 0.41 + 1.13, group.GrenadeDps!.Mean * 4 / 1000, 0.05);
        // Grenade Radius widens each mini's reach, not the pattern: +50% is the 3 m column.
        var pack = StatusGrenadePack(ClusterRow(3) with { RadiusStat = "test_grenade_radius" }, "1000").Pack;
        pack = pack with { Stats = [.. pack.Stats.Select(stat => stat.ID == "test_grenade_radius" ? stat with { Formula = "0.5" } : stat)] };
        var wide = ClusterFight(Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled), null, 1, 4000);
        Assert.Equal(1.88, wide.GrenadeDps!.Mean * 4 / 1000, 0.03);
    }

    [Fact]
    public void AGrenadeScattersWhereItsEnemyStood()
    {
        // Moving to the second of three enemies 1 m apart before throwing: the mini lands off that one, with a neighbour on each side.
        var pack = StatusGrenadePack(OneMini(1.2), "1000");
        var result = DummyWeaponSimulator.RunAgainstTargets(pack, Equip(pack.Pack, "primary_weapon_acr"),
            Context.Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("practical_hit_rate", "0").Add("enemy_hit_rate", "0"),
            new()
            {
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                Duration = 6,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                CaptureFirstFightEvents = true,
                Grenade = "test_concussion",
                GrenadeUse = new() { When = SkillUseCondition.AfterSeconds, Seconds = 1.6 },
                EnemiesAtOnce = 3,
                EnemySpacing = 1,
                FocusSeconds = 1.5
            }, cancellationToken: TestContext.Current.CancellationToken);
        double Share(double along) => Math.Round(1000 * (1 - 0.4 * (Math.Sqrt(along * along + 1.44) - 1)), 3);
        Assert.Equal([Share(0), Share(1), Share(1)], GrenadeHits(result));
    }

    [Fact]
    public void MinisDrawTheirDelaysAndPassAnEnemyAlreadyDead()
    {
        // One mini on the enemy and one far off: which comes first changes with the seed.
        var row = OneMini(0) with { Scatter = new SimGrenadeScatter { Pieces = [new(0, 0, 0, 0), new(40, 40, 0, 0)], Delays = [0.1, 0.3] } };
        var pack = StatusGrenadePack(row, "1000");
        double At(ulong seed) => Assert.Single(GrenadeTimes(DummyWeaponSimulator.RunAgainstTargets(pack, Equip(pack.Pack, "primary_weapon_acr"),
            Context.Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("practical_hit_rate", "0").Add("enemy_hit_rate", "0"),
            new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 4, Mode = SimulationMode.Random, Iterations = 1, Seed = seed, CaptureFirstFightEvents = true, Grenade = "test_concussion" },
            cancellationToken: TestContext.Current.CancellationToken), DummyEventKind.GrenadeHit));
        Assert.Equal([2.85, 3.05], Enumerable.Range(1, 12).Select(seed => At((ulong)seed)).Distinct().Order());
        // Two on one enemy, the first lethal: the second hits nobody.
        var twice = OneMini(0) with { Scatter = new SimGrenadeScatter { Pieces = [new(0, 0, 0, 0), new(0, 0, 0, 0)], Delays = [0, 0.1] } };
        Assert.Equal([2.75], GrenadeTimes(ClusterFight(twice, damage: "1000000000"), DummyEventKind.GrenadeHit));
        Assert.Equal(2, GrenadeTimes(ClusterFight(twice), DummyEventKind.GrenadeHit).Length);
        // One due past the fight's end never comes.
        Assert.Equal([2.75], GrenadeTimes(ClusterFight(twice with { Scatter = twice.Scatter! with { Delays = [0, 1.25] } }), DummyEventKind.GrenadeHit));
    }

    [Fact]
    public void ScattersValidateAndRoundTrip()
    {
        var row = ClusterRow(3.5);
        var pack = GrenadePack(row).Pack;
        Assert.Equivalent(row, Assert.Single(PackValidator.Load(PackWriter.Write(pack)).Compiled!.Pack.Simulation.Grenades), strict: true);
        string[] Errors(Func<SimGrenadeScatter, SimGrenadeScatter> change, SimGrenade? from = null) =>
            [.. PackValidator.Validate(pack with { Simulation = pack.Simulation with { Grenades = [(from ?? row) with { Scatter = change(row.Scatter!) }] } }).Diagnostics
                .Where(d => d.Severity == "error").Select(d => d.Path.Replace("simulation.grenades[0].", "", StringComparison.Ordinal))];
        Assert.Empty(Errors(scatter => scatter));
        Assert.Equal(["scatter.off"], Errors(scatter => scatter with { Off = -1 }));
        Assert.Equal(["scatter.pieces", "scatter.delays"], Errors(scatter => scatter with { Pieces = [] }));
        Assert.Equal(["scatter.pieces"], Errors(scatter => scatter with { Pieces = scatter.Pieces.SetItem(0, new(4, 3, 0, 0)) }));
        Assert.Equal(["scatter.pieces"], Errors(scatter => scatter with { Pieces = scatter.Pieces.SetItem(0, new(0, 0, -51, 0)) }));
        Assert.Equal(["scatter.delays"], Errors(scatter => scatter with { Delays = scatter.Delays.RemoveAt(0) }));
        Assert.Equal(["scatter.delays"], Errors(scatter => scatter with { Delays = scatter.Delays.SetItem(0, 11) }));
        Assert.Equal(["scatter"], Errors(scatter => scatter, StatusGrenade("bleeding", 10)));
        Assert.Equal(["scatter"], Errors(scatter => scatter, HarmlessGrenade("ensnared", 7)));
        // Fireworks can't come from it.
        var fireworks = new SimGrenadeFireworks { Talent = "gear_talent_fireworks_show", Grenades = [row.Id], Hits = 6, Others = 2, Within = 20, DelayFrom = 0.5, DelayTo = 1.5 };
        Assert.Contains(PackValidator.Validate(pack with { Simulation = pack.Simulation with { GrenadeFireworks = [fireworks] } }).Diagnostics,
            d => d.Code == "bad-sim-grenade-fireworks" && d.Path.EndsWith(".grenades", StringComparison.Ordinal));
    }
}
