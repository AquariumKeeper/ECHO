using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0041 stage 3b: with several enemies at once, each enemy's fire reads what rules hold on that enemy. A buff held on each enemy here cuts its
/// hits from 10 to 5; enemies are moved off every few seconds (focus), so enemies left with the buff go on firing while another is shot.
/// </summary>
public sealed partial class IncomingFightTests
{
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) OwnKeys(bool rotate, double duration)
    {
        var rule = new SimTriggerDefinition { Talent = "test", Key = "buff", Kind = "buff", On = "hit", Duration = duration, ResetOn = "target_death" };
        var (original, build) = Fixture(rule, "enemy_target_hit_damage", -5, ("character_armor", "0"), ("character_health", "1000000000"), ("enemy_target_health", "1000000000"));
        if (!rotate) { return (original, build); }
        var rules = original.Pack with
        {
            Slots = [.. original.Pack.Slots, new() { ID = "secondary_weapon", Name = "Second", Weapon = true }],
            Items = [original.Pack.Items[0], new() { ID = "other", Name = "Other", Slot = "secondary_weapon", TalentSlots = original.Pack.Items[0].TalentSlots }],
        };
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        var rotated = BuildSnapshot.Create(rules).WithEquipment("primary_weapon", "gun").WithEquipment("secondary_weapon", "other")
            .WithTalentSelection("primary_weapon", "talent", "test").WithTalentSelection("secondary_weapon", "talent", "test");
        return (pack, rotated);
    }

    private static double Taken(DummyFightResult result) => result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyHit).Sum(entry => entry.Damage);

    [Fact]
    public void AnEnemyLeftWithABuffKeepsItsCutUntilItEnds()
    {
        // Three enemies, 3 s on each: the one left keeps its 5 s buff from its last hit, so its fire stays cut that long, and one never shot fires in full.
        var held = Run(OwnKeys(false, 5), Group(20, 3) with { FocusSeconds = 3 });
        Assert.Equal(400, Taken(held), 9);
        // With the buff held for the whole fight, every enemy once shot stays cut.
        Assert.True(Taken(Run(OwnKeys(false, 100), Group(20, 3) with { FocusSeconds = 3 })) < Taken(held));
    }

    [Fact]
    public void AnEnemysTimedStacksAreReadAsTheyRunOut()
    {
        // Each hit adds a stack (4 s each, up to 5) that cuts that enemy's hits by 1 apiece; those left behind lose theirs as their times end.
        var rule = new SimTriggerDefinition { Talent = "test", Key = "marks", Kind = "stacks", On = "hit", Max = 5, Duration = 4, ResetOn = "target_death" };
        var (original, build) = Fixture(rule, "enemy_target_hit_damage", -1, ("character_armor", "0"), ("character_health", "1000000000"), ("enemy_target_health", "1000000000"));
        var rules = original.Pack with
        {
            NumericContextInputs = [.. original.Pack.NumericContextInputs, new() { ID = "marks", Name = "Marks", Min = 0, Max = 5, Step = 1 }],
            Talents = [original.Pack.Talents[0] with { Modifiers = [new() { Stat = "enemy_target_hit_damage", Op = ModifierOps.Flat, Value = new("0 - context_value('marks')") }] }]
        };
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        Assert.Equal(530, Taken(Run((pack, build), Group(20, 3) with { FocusSeconds = 3 })), 9);
    }

    [Fact]
    public void ACopiedTalentsKeyOnAnotherEnemyIsTheCopyInHands()
    {
        // The same talent on both rotated weapons: an enemy's fire reads the copy in hand's buff on that enemy, so one never shot fires in full.
        var rotated = Run(OwnKeys(true, 100), Group(40, 3) with { FocusSeconds = 4, Rotation = new("secondary_weapon") });
        // In the first 4 s, while the enemy being shot has the buff, hits of 10 come from the two not yet shot, and of 5 from the first.
        Assert.Contains(rotated.FirstFightEvents, entry => entry.Kind == DummyEventKind.EnemyHit && entry.Damage == 10 && entry.Time > 1 && entry.Time < 4);
        Assert.Contains(rotated.FirstFightEvents, entry => entry.Kind == DummyEventKind.EnemyHit && entry.Damage == 5);
    }
}
