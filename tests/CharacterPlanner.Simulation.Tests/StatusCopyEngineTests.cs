using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0071's copy of a status on the player to the next magazine (<c>statusCopies</c>, Rule Them All), on the bleed fixture: profile 1 hits
/// each second from 1 s and puts a 2 s bleed on the player, which each hit after extends; the gun fires a shot a second from a 10-round
/// magazine and reloads in 2 s. Every shot hits, and the target doesn't die.
/// </summary>
public sealed partial class IncomingFightTests
{
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) MagazineCopyFixture(string share = "0.5", string[]? statuses = null, bool burning = false, double seconds = 2,
        string hits = "1", bool ticking = false)
    {
        var (original, build) = BleedFixture(changes: [("enemy_target_health", "1000000"), ("test_copy_share", share), ("practical_hit_fraction", hits)]);
        var bleed = original.Pack.Simulation.EnemyStatuses[0];
        var rules = original.Pack with
        {
            Stats = ticking ? [.. original.Pack.Stats, new StatDefinition { ID = "copy_bleed_tick", Formula = "1" }] : original.Pack.Stats,
            Simulation = original.Pack.Simulation with
            {
                // The copied bleed's damage, a tick a second.
                StatusDamage = ticking ? [.. original.Pack.Simulation.StatusDamage, new() { Status = "bleeding", Tick = "copy_bleed_tick", Period = 1 }] : original.Pack.Simulation.StatusDamage,
                // A second status from the same hits, after the bleed.
                EnemyStatuses = burning ? [bleed, bleed with { Status = "burning" }] : [bleed],
                StatusCopies = [new() { Talent = "test", Share = "test_copy_share", Seconds = seconds, Statuses = [.. statuses ?? ["bleeding", "burning"]] }]
            }
        };
        // The fixture is no whole pack, so only the new row's checks are read.
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, diagnostic => diagnostic.Path.StartsWith("simulation.statusCopies", StringComparison.Ordinal));
        return (Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled), build.WithTalentSelection("primary_weapon", "talent", "test"));
    }

    private static DummyFightResult MagazineCopyFight((CompiledPackExpressions Pack, BuildSnapshot Build) fixture, bool driven = true, bool incoming = true) =>
        Run(fixture, Options with { Duration = 30, DriveSimpleBuffs = driven, IncludeIncoming = incoming }, Context.Add("enemy_target", "1"));

    private static double MagazineCopyUptime(DummyFightResult result, string status) => Math.Round(result.TargetStatusUptime.GetValueOrDefault(status)?.Seconds ?? 0, 3);

    [Fact]
    public void AStatusOnThePlayerArmsTheNextMagazinesFirstHalf()
    {
        // The bleed goes on the player at 1 s, newly once: each hit after extends it. The reload at 10 s arms the next magazine, whose first
        // five rounds (12 to 16 s) put a 2 s bleed on the target, on until 18 s. Nothing new is kept by the reload at 22 s, so it ends the copy.
        var result = MagazineCopyFight(MagazineCopyFixture());
        Assert.Equal(6, MagazineCopyUptime(result, "bleeding"));
        Assert.Contains(result.Limitations, note => note.Contains("Test keeps the latest of bleeding, burning that an enemy's hit newly puts on the player", StringComparison.Ordinal));
        // The whole magazine, for 1 s each: 12 to 22 s, the last round's second ending at the reload.
        Assert.Equal(10, MagazineCopyUptime(MagazineCopyFight(MagazineCopyFixture("1", seconds: 1)), "bleeding"));
    }

    [Fact]
    public void ACopiedStatusTicksOnTheEnemy()
    {
        // R257: the copied bleed, on the target from 12 to 18 s, ticks the pack's status damage there, as a talent's own status does.
        var ticks = MagazineCopyFight(MagazineCopyFixture(ticking: true)).FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.BleedTick).Select(entry => entry.Time).ToArray();
        Assert.Equal([13d, 14d, 15d, 16d, 17d], ticks);
    }

    [Fact]
    public void TheLatestStatusOnThePlayerWins()
    {
        // Each hit puts the bleed on, then the burn: the burn is the latest, so the magazine carries it alone.
        var result = MagazineCopyFight(MagazineCopyFixture(burning: true));
        Assert.Equal(6, MagazineCopyUptime(result, "burning"));
        Assert.Equal(0, MagazineCopyUptime(result, "bleeding"));
        // A status the row doesn't list isn't kept: with only the bleed listed, the burn after it leaves the bleed kept.
        var listed = MagazineCopyFight(MagazineCopyFixture(statuses: ["bleeding"], burning: true));
        Assert.Equal(6, MagazineCopyUptime(listed, "bleeding"));
        Assert.Equal(0, MagazineCopyUptime(listed, "burning"));
    }

    [Fact]
    public void NoShareNoDriveOrNoStatusFireCopiesNothing()
    {
        var none = MagazineCopyFight(MagazineCopyFixture("0"));
        Assert.Equal(0, MagazineCopyUptime(none, "bleeding"));
        Assert.DoesNotContain(none.Limitations, note => note.Contains("Test keeps", StringComparison.Ordinal));
        var undriven = MagazineCopyFight(MagazineCopyFixture(), driven: false);
        Assert.Equal(0, MagazineCopyUptime(undriven, "bleeding"));
        Assert.DoesNotContain(undriven.Limitations, note => note.Contains("Test keeps", StringComparison.Ordinal));
        // Without enemy fire nothing goes on the player, and the note says nothing arms.
        var quiet = MagazineCopyFight(MagazineCopyFixture(), incoming: false);
        Assert.Equal(0, MagazineCopyUptime(quiet, "bleeding"));
        Assert.Contains(quiet.Limitations, note => note.Contains("none it lists goes on in this fight, so nothing arms", StringComparison.Ordinal));
        // Nor when enemy fire puts on no status the row lists.
        var unlisted = MagazineCopyFight(MagazineCopyFixture(statuses: ["burning"]));
        Assert.Equal(0, MagazineCopyUptime(unlisted, "burning"));
        Assert.Contains(unlisted.Limitations, note => note.Contains("none it lists goes on in this fight, so nothing arms", StringComparison.Ordinal));
        Assert.DoesNotContain(MagazineCopyFight(MagazineCopyFixture()).Limitations, note => note.Contains("nothing arms", StringComparison.Ordinal));
    }

    [Fact]
    public void AMissUsesUpACopiedRound()
    {
        // Half the shots land: the five armed rounds are the magazine's first five, landed or not, so fewer bleeds go on than with every shot landing.
        var all = MagazineCopyUptime(MagazineCopyFight(MagazineCopyFixture(seconds: 0.5)), "bleeding");
        var half = MagazineCopyFight(MagazineCopyFixture(seconds: 0.5, hits: "0.5"));
        var landed = half.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot && entry.Time is >= 12 and < 17 && entry.Damage > 0).Count();
        Assert.Equal(2.5, all);
        Assert.Equal(0.5 * landed, MagazineCopyUptime(half, "bleeding"));
        Assert.InRange(landed, 1, 4);
    }

    [Fact]
    public void AReloadWithNothingKeptEndsAnArmedMagazineUnlessItStartsOver()
    {
        var rows = System.Collections.Immutable.ImmutableArray.Create(new SimStatusCopy { Talent = "test", Share = "s", Seconds = 2, Statuses = ["bleeding", "burning"] });
        var state = new StatusCopyState(rows);
        System.Collections.Immutable.ImmutableArray<(int Row, double Share)> half = [(0, 0.5)];
        state.Heard("bleeding");
        state.Heard("shocked");
        state.Reload("a", 10, half);
        // The reload starts over, as after a revive, with no round fired: the magazine stays armed.
        state.Reload("a", 10, half);
        Assert.Equal("bleeding", Assert.Single(state.Shot("a")!).Status);
        Assert.Null(state.Shot("b"));
        // A reload with nothing kept, a round having left, ends it with four armed rounds unused.
        state.Reload("a", 10, half);
        Assert.Null(state.Shot("a"));
        // A weapon reading no share reloads without taking what's kept; the talent's next reload arms with it, five rounds of ten.
        state.Heard("burning");
        state.Reload("b", 10, []);
        state.Reload("a", 10, half);
        Assert.Equal(5, Enumerable.Range(0, 10).Count(_ => state.Shot("a") is not null));
    }

    [Fact]
    public void AShareOutsideItsRangeIsRefused()
    {
        Assert.Equal("weapon-stat-invalid", Assert.Throws<SimulationException>(() => MagazineCopyFight(MagazineCopyFixture("1.5"))).Code);
        Assert.Equal("weapon-stat-invalid", Assert.Throws<SimulationException>(() => MagazineCopyFight(MagazineCopyFixture("-0.5"))).Code);
    }
}
