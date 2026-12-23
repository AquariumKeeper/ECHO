using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0071's stacks from hits spent by a skill's deploy (<c>markStacks</c>, Disruptor Rounds), on the incoming fixture: the gun fires a shot a
/// second from a 10-round magazine, every shot landing for 10, and reloads in 2 s, so shots land at 0 to 9, 12 to 21 and 24 to 29 s.
/// </summary>
public sealed partial class IncomingFightTests
{
    private static GamePack WithStacks(GamePack pack, string active, int max, SimMarkStackTier[] tiers, int reachAt = 0, double within = 0, double seconds = 5) => pack with
    {
        Stats = [.. pack.Stats, new StatDefinition { ID = "test_stack_active", Formula = active }, new StatDefinition { ID = "bleed_tick", Formula = "1" }],
        Simulation = pack.Simulation with
        {
            MarkStacks = [new() { Talent = "test", Active = "test_stack_active", Max = max, Seconds = seconds, Tiers = [.. tiers], ReachAt = reachAt, Within = within }],
            StatusDamage = [.. pack.Simulation.StatusDamage, new() { Status = "bleeding", Tick = "bleed_tick", Period = 1 }]
        }
    };

    // A skill on a 14.5 s cooldown, deploying at 0, 14.5 and 29 s.
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) DeployStackFixture(string active = "1", SimMarkStackTier[]? tiers = null, int max = 50, int reachAt = 50,
        double seconds = 5)
    {
        var (original, build) = IncomingSkillFixture(impact: "0", cooldown: "14.5", changes: [("character_armor", "0"), ("character_health", "100000")]);
        var rules = WithStacks(original.Pack, active, max, tiers ?? [new() { From = 11, Status = "disrupted" }, new() { From = 26, Status = "disoriented" }], reachAt: reachAt,
            within: reachAt > 0 ? 5 : 0, seconds: seconds);
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, diagnostic => diagnostic.Path.StartsWith("simulation.markStacks", StringComparison.Ordinal));
        return (Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled), build.WithTalentSelection("primary_weapon", "talent", "test"));
    }

    private static double StackUptime(DummyFightResult result, string status) => Math.Round(result.TargetStatusUptime.GetValueOrDefault(status)?.Seconds ?? 0, 3);

    [Fact]
    public void ASkillsDeploySpendsTheStacksAsTheTiersStatuses()
    {
        // The deploy at 0 s finds no stacks. The one at 14.5 s finds 13 (0 to 9, 12 to 14): disrupted from 11, for 5 s, to 19.5 s. The one at
        // 29 s finds 12 (15 to 21, 24 to 28): disrupted to the fight's end at 30 s. Never 26, so never disoriented.
        var options = Options with { Duration = 30, IncludeSkills = true, DriveSimpleBuffs = true };
        var result = Run(DeployStackFixture(), options);
        Assert.Equal(6, StackUptime(result, "disrupted"));
        Assert.Equal(0, StackUptime(result, "disoriented"));
        Assert.Contains(result.Limitations, note => note.Contains("Test: each bullet of its weapon landing on a living enemy adds a stack, up to 50", StringComparison.Ordinal));
        // With tiers from 1 and from 13, the deploy at 14.5 s puts both on; the one at 29 s, with 12, only the first.
        var both = Run(DeployStackFixture(tiers: [new() { From = 1, Status = "disrupted" }, new() { From = 13, Status = "disoriented" }]), options);
        Assert.Equal(6, StackUptime(both, "disrupted"));
        Assert.Equal(5, StackUptime(both, "disoriented"));
        // A weapon without the stat adds nothing, and the row isn't named; without skills nothing spends, and the note says so.
        var inactive = Run(DeployStackFixture("0"), options);
        Assert.Equal(0, StackUptime(inactive, "disrupted"));
        Assert.DoesNotContain(inactive.Limitations, note => note.Contains("adds a stack", StringComparison.Ordinal));
        var noSkills = Run(DeployStackFixture(), options with { IncludeSkills = false });
        Assert.Equal(0, StackUptime(noSkills, "disrupted"));
        Assert.Contains(noSkills.Limitations, note => note.Contains("This fight has no skills, so only a marked enemy's death spends them", StringComparison.Ordinal));
        Assert.Equal("weapon-stat-invalid", Assert.Throws<SimulationException>(() => Run(DeployStackFixture("-1"), options)).Code);
    }

    [Fact]
    public void ADeployAtTheReachPutsTheStatusesOnTheMarkedEnemysNeighbours()
    {
        // Three enemies 4 m apart, nobody dying. The deploy at 14.5 s finds 13 stacks, all from the first enemy: at a reach of 13 within 5 m,
        // it and its neighbour bleed for 2.5 s, each ticking at 15.5 and 16.5 s. The third, 8 m away, doesn't. Below the reach, only the first.
        var options = Group(17, 3) with { EnemySpacing = 4, IncludeSkills = true };
        SimMarkStackTier[] bleed = [new() { From = 1, Status = "bleeding" }];
        Assert.Equal([15.5, 15.5, 16.5, 16.5], Times(Run(DeployStackFixture(tiers: bleed, max: 13, reachAt: 13, seconds: 2.5), options), DummyEventKind.BleedTick).Order());
        Assert.Equal([15.5, 16.5], Times(Run(DeployStackFixture(tiers: bleed, max: 13, reachAt: 0, seconds: 2.5), options), DummyEventKind.BleedTick).Order());
    }

    // Three enemies 4 m apart, 60 health each: the first dies to the sixth shot, at 5 s, its five earlier hits at 5 stacks of 5.
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) DeathStackFixture(int reachAt, string health = "60")
    {
        var (original, build) = Fixture(changes: [("character_armor", "0"), ("character_health", "100000"), ("enemy_target_health", health)]);
        var rules = WithStacks(original.Pack, "1", 5, [new() { From = 1, Status = "bleeding" }], reachAt: reachAt, within: reachAt > 0 ? 5 : 0, seconds: 2.5);
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, diagnostic => diagnostic.Path.StartsWith("simulation.markStacks", StringComparison.Ordinal));
        return (Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled), build.WithTalentSelection("primary_weapon", "talent", "test"));
    }

    [Fact]
    public void AMarkedEnemysDeathSpendsTheStacksOnlyFromTheReach()
    {
        // At 5 stacks of a reach of 5, the first enemy's death at 5 s spends them: its neighbour 4 m away bleeds for 2.5 s, ticking at 6 and 7 s.
        var options = Group(9, 3) with { EnemySpacing = 4 };
        Assert.Equal([6d, 7d], Times(Run(DeathStackFixture(5), options), DummyEventKind.BleedTick));
        // Without a reach a death spends nothing; nor does one below the reach (50 health: it dies at 4 s, at 4 stacks).
        Assert.Empty(Times(Run(DeathStackFixture(0), options), DummyEventKind.BleedTick));
        Assert.Empty(Times(Run(DeathStackFixture(5, health: "50"), options), DummyEventKind.BleedTick));
        // Without spacing a reach finds nobody, and the dying enemy was the only one marked.
        Assert.Empty(Times(Run(DeathStackFixture(5), Group(9, 3)), DummyEventKind.BleedTick));
    }

    [Fact]
    public void TakingStacksClearsThemAndTheMarks()
    {
        var state = new MarkStackState(1);
        var first = new FightEnemy(0, 1, null, 100, 100, 0, 1, [], null);
        var second = new FightEnemy(1, 1, null, 100, 100, 0, 1, [], null);
        state.Hit(0, first, 3, 4);
        state.Hit(0, second, 3, 4);
        Assert.Equal(4, state.Stacks(0));
        Assert.True(state.Marked(0, second));
        var (stacks, marked) = state.Take(0);
        Assert.Equal(4, stacks);
        Assert.Equal([first, second], marked);
        Assert.Equal(0, state.Stacks(0));
        Assert.False(state.Marked(0, first));
    }
}
