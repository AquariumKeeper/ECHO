using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0073 (Unbreakable): a repair at depletion sends <c>depletion_repair</c> and <c>talent_repair</c>. With a rule hearing
/// <c>depletion_repair</c> to hold its cooldown, it also lands after damage at 0 armor, and as it becomes ready with armor still at 0.
/// Without one, only a breaking hit repairs, as before.
/// </summary>
public sealed partial class IncomingFightTests
{
    // Armor 100 and health 1,000; the enemy hits for 60 each second from 1 s. The talent's key, when on, gives a repair of 50 at
    // depletion, so a ready rule on it is Unbreakable's shape. A second rule of the talent hears talent_repair for 0.5 s.
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) DepletionFixture(string on, double cooldown = 2.5)
    {
        var (original, build) = Fixture(new() { Talent = "test", Key = "buff", Kind = "ready", On = on, Duration = cooldown },
            modifier: "estimated_armor_repair_on_depletion", bonus: 50,
            changes: [("estimated_armor_repair_on_depletion", "0"), ("character_armor", "100"), ("character_health", "1000"), ("enemy_target_hit_damage", "60")]);
        var heard = new SimTriggerDefinition { Talent = "test", Key = "heard", Kind = "buff", On = "talent_repair", Duration = 0.5 };
        var pack = Recompile(original.Pack with
        {
            Selectors = [.. original.Pack.Selectors, new() { ID = "heard", Name = "Heard", Values = ["true"] }],
            Simulation = original.Pack.Simulation with { Triggers = [.. original.Pack.Simulation.Triggers, heard] }
        }).Pack;
        return (pack, build);
    }

    private static double[] Repairs(DummyFightResult result) =>
        [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ArmorRepaired).Select(e => e.Time)];

    [Fact]
    public void OnArmorBreakOnlyABreakingHitRepairs()
    {
        // The hit at 2 s breaks the armor (100, 40, then 0) and repairs 50; the cooldown runs to 4.5 s. The hit at 3 s breaks it again
        // within the cooldown. From 4.5 s it's ready, but armor stays at 0 and no hit breaks it again, so nothing more repairs.
        var result = Run(DepletionFixture("armor_break"), Options with { Duration = 6, DriveSimpleBuffs = true });
        Assert.Equal([2], Repairs(result));
        Assert.Equal(50, result.Incoming!.ArmorRepaired);
        // The repair is a talent's (the owner's call), heard for 0.5 s.
        Assert.Equal(0.5, result.TimedTriggerUptime["heard"].Seconds, 9);
    }

    [Fact]
    public void OnDepletionRepairACooldownEndingAtZeroArmorRepairsAtOnce()
    {
        // As above to 4.5 s, when it's ready with armor at 0: it repairs then, and its cooldown runs from there. The hit at 5 s breaks the
        // 50 again within it.
        var result = Run(DepletionFixture("depletion_repair"), Options with { Duration = 6, DriveSimpleBuffs = true });
        Assert.Equal([2, 4.5], Repairs(result));
        Assert.Equal(100, result.Incoming!.ArmorRepaired);
        Assert.Equal(1, result.TimedTriggerUptime["heard"].Seconds, 9);
        Assert.Equal(new[] { 2.0, 3, 5 }, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ArmorBreak).Select(e => e.Time));
    }

    [Fact]
    public void OnDepletionRepairTheCooldownStartsAtTheRepair()
    {
        // A 3.5 s cooldown from the repair at 2 s ends at 5.5 s, between hits, with armor at 0: it repairs then, not at the next hit.
        var result = Run(DepletionFixture("depletion_repair", cooldown: 3.5), Options with { Duration = 9, DriveSimpleBuffs = true });
        Assert.Equal([2, 5.5], Repairs(result));
    }

    [Fact]
    public void OnlyAReadyRuleOnADepletionRepairRepairsAtZero()
    {
        // The cooldown stays on armor_break; another rule hears depletion_repair, which doesn't hold the cooldown, so the repair stays at
        // breaks, as with no such rule. That rule hears the repair at 2 s.
        var (fixture, build) = DepletionFixture("armor_break");
        var other = new SimTriggerDefinition { Talent = "test", Key = "other", Kind = "buff", On = "depletion_repair", Duration = 0.5 };
        var pack = Recompile(fixture.Pack with
        {
            Selectors = [.. fixture.Pack.Selectors, new() { ID = "other", Name = "Other", Values = ["true"] }],
            Simulation = fixture.Pack.Simulation with { Triggers = [.. fixture.Pack.Simulation.Triggers, other] }
        }).Pack;
        var result = Run((pack, build), Options with { Duration = 6, DriveSimpleBuffs = true });
        Assert.Equal([2], Repairs(result));
        Assert.Equal(0.5, result.TimedTriggerUptime["other"].Seconds, 9);
    }

    [Fact]
    public void WithoutEnemyFireARuleOnADepletionRepairNeverFires()
    {
        var result = Run(DepletionFixture("depletion_repair"), Options with { IncludeIncoming = false, DriveSimpleBuffs = true });
        Assert.True(result.ShotsFired > 0);
        Assert.Contains(result.Limitations, note => note.StartsWith("This fight has no enemy fire, so you're never hit", StringComparison.Ordinal));
    }

    [Fact]
    public void ARuleOnADepletionRepairValidates()
    {
        var (fixture, _) = DepletionFixture("depletion_repair");
        Assert.DoesNotContain(PackValidator.Validate(fixture.Pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        var (misspelt, _) = DepletionFixture("depletion_repairs");
        Assert.Contains(PackValidator.Validate(misspelt.Pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
    }
}

public sealed partial class IncomingDamageStateTests
{
    [Fact]
    public void ARepairAtZeroComesAfterAnyDamageLeavingArmorAtZero()
    {
        // Broken first, with no repair: armor 0, health 25.
        var state = new IncomingDamageState(10, 0, 30);
        Assert.Equal(0, state.Apply(15, 1).ArmorRepaired);
        // Damage at 0 armor repairs only with repairAtZero.
        Assert.Equal(0, state.Apply(1, 2, 8).ArmorRepaired);
        Assert.Equal(0, state.Armor);
        Assert.Equal(8, state.Apply(1, 3, 8, repairAtZero: true).ArmorRepaired);
        Assert.Equal((8, 23), (state.Armor, state.Health));
        // No damage, no repair; a hit that downs repairs nothing.
        var spent = new IncomingDamageState(10, 0, 30);
        spent.Apply(10, 1);
        Assert.Equal(0, spent.Apply(0, 2, 8, repairAtZero: true).ArmorRepaired);
        Assert.Equal(0, spent.Apply(30, 3, 8, repairAtZero: true).ArmorRepaired);
        Assert.True(spent.Downed);
    }
}
