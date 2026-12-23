using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public sealed partial class IncomingFightTests
{
    // ADR 0070: a skill whose use drops 3 impacts of 10, 0.5 s apart and 5 m apart along the line (a Bombardier Drone's run), each with a
    // 5 m area, full damage within 2.5 m and half at its edge. The run is centred on the enemy being shot: its impacts land 5 m before
    // it, on it, and 5 m beyond it.
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) LineFixture(string health = "1000000", string cooldown = "20", double delay = 0,
        double endDelay = 0, string count = "3")
    {
        var (original, build) = IncomingSkillFixture(impact: "10", cooldown: cooldown, changes: [("character_health", "100000"), ("enemy_target_health", health)]);
        var skill = original.Pack.ActiveSkills[0];
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(original.Pack with
        {
            ActiveSkills = [skill with
            {
                PreviewOutputs = [.. skill.PreviewOutputs, new() { ID = "radius", Name = "Radius", Formula = "5" }, new() { ID = "full_radius", Name = "Full", Formula = "2.5" },
                    new() { ID = "count", Name = "Count", Formula = count }, new() { ID = "interval", Name = "Interval", Formula = "0.5" },
                    new() { ID = "spacing", Name = "Spacing", Formula = "5" }]
            }],
            Simulation = original.Pack.Simulation with
            {
                Skills = [original.Pack.Simulation.Skills[0] with
                {
                    Rate = "",
                    Window = "",
                    Impacts = "count",
                    ImpactInterval = "interval",
                    ImpactSpacing = "spacing",
                    Area = "radius",
                    AreaFull = "full_radius",
                    AreaEdge = 0.5,
                    ImpactDelay = delay,
                    CooldownFromEnd = endDelay > 0,
                    EndDelay = endDelay
                }]
            }
        }).Compiled);
        return (pack, build);
    }

    // ADR 0070: a skill whose use sticks 2 mines of 5 on each enemy within 4.4 m of the enemy being shot (a Shrapnel Trap's), landing
    // together, each blast reaching 1 m.
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) WithinFixture(string health = "1000000", string cooldown = "20", double delay = 0,
        double endDelay = 0, bool lasts = false, bool capacity = false, string capacityOf = "4")
    {
        var (original, build) = IncomingSkillFixture(impact: "5", cooldown: cooldown, changes: [("character_health", "100000"), ("enemy_target_health", health)]);
        var skill = original.Pack.ActiveSkills[0];
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(original.Pack with
        {
            ActiveSkills = [skill with
            {
                PreviewOutputs = [.. skill.PreviewOutputs, new() { ID = "blast", Name = "Blast", Formula = "1" }, new() { ID = "reach", Name = "Reach", Formula = "4.4" },
                    new() { ID = "count", Name = "Count", Formula = "2" }, new() { ID = "life", Name = "Life", Formula = "6" },
                    new() { ID = "capacity", Name = "Capacity", Formula = capacityOf }]
            }],
            Simulation = original.Pack.Simulation with
            {
                Skills = [original.Pack.Simulation.Skills[0] with
                {
                    Rate = "",
                    Window = "",
                    Impacts = "count",
                    ImpactsWithin = "reach",
                    Area = "blast",
                    ImpactDelay = delay,
                    CooldownFromEnd = endDelay > 0,
                    EndDelay = endDelay,
                    Lasts = lasts ? "life" : "",
                    Capacity = capacity ? "capacity" : "",
                    FullEnd = capacity ? 2.6 : 0
                }]
            }
        }).Compiled);
        return (pack, build);
    }

    private static DummyFightResult LineFight((CompiledPackExpressions Pack, BuildSnapshot Build) fixture, double? spacing = 5, int enemies = 3, double duration = 10) =>
        Run(fixture, Group(duration, enemies) with { EnemySpacing = spacing, IncludeSkills = true }, delay: 5);

    [Fact]
    public void ARunOfImpactsReachesEachEnemyByItsDistanceFromWhereEachLands()
    {
        // The enemy being shot (at 0 m) takes half of the first impact (5 m before it), the whole of the second, and half of the third. Its
        // neighbour at 5 m takes half of the second and the whole of the third; the one at 10 m half of the third.
        var result = LineFight(LineFixture());
        Assert.Equal([5d, 10d, 5d], result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact).Select(e => e.Damage));
        Assert.Empty(HitsAt(result, DummyEventKind.SkillAreaHit, 0));
        Assert.Equal([5d], HitsAt(result, DummyEventKind.SkillAreaHit, 0.5));
        Assert.Equal([10d, 5d], HitsAt(result, DummyEventKind.SkillAreaHit, 1));
        Assert.Contains(result.Limitations, note => note.StartsWith("A run of impacts along the line (Damage) is centred on the enemy being shot", StringComparison.Ordinal) &&
            note.Contains("and every other enemy within its area", StringComparison.Ordinal));
        // Without a spacing the enemy being shot takes the same, and nobody else anything.
        var alone = LineFight(LineFixture(), spacing: null);
        Assert.Equal([5d, 10d, 5d], alone.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact).Select(e => e.Damage));
        Assert.DoesNotContain(alone.FirstFightEvents, e => e.Kind == DummyEventKind.SkillAreaHit);
        Assert.Contains(alone.Limitations, note => note.StartsWith("A run of impacts along the line (Damage)", StringComparison.Ordinal) &&
            !note.Contains("every other enemy", StringComparison.Ordinal));
        // A run of four is centred on its second impact: the fourth lands 10 m beyond the enemy being shot, out of its reach.
        Assert.Equal([5d, 10d, 5d, 0d], LineFight(LineFixture(count: "4")).FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact).Select(e => e.Damage));
    }

    [Fact]
    public void ARunStaysWhereItWasCentredWhenTheEnemyBeingShotDies()
    {
        // Enemies of 22: the gun's first shot and the first two impacts kill the enemy being shot at 0.5 s. The third impact, due in the
        // 5 s move to the next enemy, is held to its arrival, as any impact is, and lands where it was dropped, 5 m beyond the dead enemy's
        // place: the neighbour shot next, standing there, takes it whole, and the enemy joining at the dead one's place and the one at 10 m
        // half each.
        var result = LineFight(LineFixture(health: "22"));
        Assert.Contains(result.FirstFightEvents, e => e.Kind == DummyEventKind.Kill && e.Time == 0.5);
        Assert.Equal([10d], HitsAt(result, DummyEventKind.SkillImpact, 5.5));
        Assert.Equal([5d, 5d], HitsAt(result, DummyEventKind.SkillAreaHit, 5.5));
    }

    [Fact]
    public void ARunStaysWhereItWasCentredWhenAnotherUseOfItsSlotLands()
    {
        // As above with no move between enemies, on a 0.6 s cooldown: the next use's first impact, at 0.6 s, centres its own run on the
        // enemy shot by then, the neighbour at 5 m. The first use's third impact, at 1 s, still lands 5 m beyond the first enemy's place:
        // whole on that neighbour, half on the enemy joining at 0 m and on the one at 10 m.
        var result = Run(LineFixture(health: "22", cooldown: "0.6"), Group(3, 3) with { EnemySpacing = 5, IncludeSkills = true });
        Assert.Equal([10d], HitsAt(result, DummyEventKind.SkillImpact, 1));
        Assert.Equal([5d, 5d], HitsAt(result, DummyEventKind.SkillAreaHit, 1));
    }

    [Fact]
    public void ARunsDelayedImpactsLandBeforeItsCooldownStartsFromItsEnd()
    {
        // Each impact lands 0.5 s after its drop, and the use ends 0.75 s after its last drop: the cooldown of 2 s runs from 1.75 s.
        var result = LineFight(LineFixture(cooldown: "2", delay: 0.5, endDelay: 0.75), duration: 5);
        Assert.Equal([0.5, 1, 1.5, 4.25, 4.75], result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact).Select(e => Math.Round(e.Time, 6)));
    }

    [Fact]
    public void ImpactsLandOnEachEnemyWithinReach()
    {
        // 5 m apart, only the enemy being shot is within 4.4 m: it takes both mines (10), and nobody else anything.
        var apart = LineFight(WithinFixture());
        Assert.Equal([10d], HitsAt(apart, DummyEventKind.SkillImpact, 0));
        Assert.Empty(HitsAt(apart, DummyEventKind.SkillAreaHit, 0));
        // 2 m apart, the enemies at 2 and 4 m take theirs too, whole, as area hits; their 1 m blasts reach nobody else.
        var close = LineFight(WithinFixture(), spacing: 2);
        Assert.Equal([10d], HitsAt(close, DummyEventKind.SkillImpact, 0));
        Assert.Equal([10d, 10d], HitsAt(close, DummyEventKind.SkillAreaHit, 0));
        Assert.Contains(close.Limitations, note => note.StartsWith("A skill landing on each enemy near the enemy being shot (Damage)", StringComparison.Ordinal));
        // 1 m apart, each blast reaches the neighbours 1 m from it too: the enemy being shot's reaches the one at 1 m; the four others take
        // their own mines, and those at 1, 2 and 3 m blast both their neighbours, the one at 4 m its one.
        var packed = LineFight(WithinFixture(), spacing: 1, enemies: 5);
        Assert.Equal([10d], HitsAt(packed, DummyEventKind.SkillImpact, 0));
        Assert.Equal(1 + 4 + (2 + 2 + 2 + 1), HitsAt(packed, DummyEventKind.SkillAreaHit, 0).Length);
        // Without a spacing they find nobody, and the result names the skill.
        var unspaced = LineFight(WithinFixture(), spacing: null);
        Assert.Empty(HitsAt(unspaced, DummyEventKind.SkillAreaHit, 0));
        Assert.Contains(unspaced.Limitations, note => note.StartsWith("These effects on other enemies find nobody", StringComparison.Ordinal) && note.Contains("Damage", StringComparison.Ordinal));
    }

    [Fact]
    public void ATrapsCooldownStartsAtItsEndAfterItLasts()
    {
        // ADR 0070: mines landing 1.75 s after the use, from a trap lasting 6 s, which ends 2 s after that: the 2 s cooldown runs from 8 s,
        // so uses come every 10 s.
        var lasting = LineFight(WithinFixture(cooldown: "2", delay: 1.75, endDelay: 2, lasts: true), duration: 25);
        Assert.Equal([1.75, 11.75, 21.75], lasting.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact).Select(e => Math.Round(e.Time, 6)));
        // Without it the use ends 2 s after the mines' use, and the cooldown runs from 2 s: every 4 s.
        var brief = LineFight(WithinFixture(cooldown: "2", delay: 1.75, endDelay: 2), duration: 10);
        Assert.Equal([1.75, 5.75, 9.75], brief.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact).Select(e => Math.Round(e.Time, 6)));
    }

    [Fact]
    public void ATrapEndsSoonerWhenItsMinesTakeItsCapacity()
    {
        // ADR 0070: as above, with a capacity of 4 mines and a full end 2.6 s after the use. 5 m apart only the enemy being shot is in
        // reach: its 2 mines leave the trap lasting, every 10 s.
        var fixture = WithinFixture(cooldown: "2", delay: 1.75, endDelay: 2, lasts: true, capacity: true);
        static double[] Impacts(DummyFightResult result) => [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact).Select(e => Math.Round(e.Time, 6))];
        Assert.Equal([1.75, 11.75, 21.75], Impacts(LineFight(fixture, duration: 25)));
        // 2 m apart the enemies at 2 and 4 m take theirs too: 6 mines take the 4, so the trap ends at 2.6 s and its 2 s cooldown runs from
        // there, a use every 4.6 s.
        Assert.Equal([1.75, 6.35, 10.95], Impacts(LineFight(fixture, spacing: 2, duration: 12)));
        // With no spacing, or one enemy at a time, the enemy being shot takes 2 mines alone: every 10 s.
        Assert.Equal([1.75, 11.75, 21.75], Impacts(LineFight(fixture, spacing: null, duration: 25)));
        Assert.Equal([1.75, 11.75, 21.75], Impacts(Run(fixture, Options with { Duration = 25, DriveSimpleBuffs = true, IncludeSkills = true })));
        // A capacity of 2 the one enemy's mines take: every 4.6 s.
        var two = WithinFixture(cooldown: "2", delay: 1.75, endDelay: 2, lasts: true, capacity: true, capacityOf: "2");
        Assert.Equal([1.75, 6.35, 10.95], Impacts(Run(two, Options with { Duration = 12, DriveSimpleBuffs = true, IncludeSkills = true })));
        // Enemies the gun kills at once: the mines, due at 1.75 s, wait for the next arrival at 5 s, and the use ends no sooner than they
        // land, so its next comes no sooner than 7 s.
        var held = Impacts(LineFight(WithinFixture(health: "1", cooldown: "2", delay: 1.75, endDelay: 2, lasts: true, capacity: true, capacityOf: "2"), spacing: null, duration: 20));
        Assert.Equal(5, held[0]);
        Assert.True(held[1] >= 8.75, string.Join(", ", held));
    }
}
