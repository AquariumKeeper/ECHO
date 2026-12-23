using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0072's engine (Reassigned): a rounds rule granting so many rounds, not a magazine, to a named slot's weapon whatever is in hand,
/// of one kind picked at random out of several. A shot a second, a magazine of 3, a 2 s reload, 10 damage a hit: 20 with a hollow round,
/// 15 with a shock round. Enemies of 30 health, so every third hit kills.
/// </summary>
public sealed class RoundsGrantTests
{
    private static ImmutableDictionary<string, string> Context => ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon");
    private static DummyFightOptions Options(double duration) => new()
    { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true };

    private static GamePack Rules(params SimTriggerDefinition[] triggers)
    {
        const string damage = "10 * (1 + hollow_bonus + shock_bonus)";
        var values = new Dictionary<string, string>
        {
            ["equipped_weapon_rpm"] = "60",
            ["equipped_weapon_magazine_size"] = "3",
            ["equipped_weapon_reload_time"] = "2",
            ["equipped_weapon_pellets"] = "1",
            ["practical_hit_fraction"] = "1",
            ["practical_headshot_fraction"] = "0",
            ["effective_critical_hit_chance"] = "0",
            ["hollow_bonus"] = "0",
            ["shock_bonus"] = "0",
            ["equipped_weapon_damage"] = damage,
            ["equipped_weapon_critical_damage"] = damage,
            ["equipped_weapon_headshot_damage"] = damage,
            ["equipped_weapon_critical_headshot_damage"] = damage,
            ["equipped_weapon_practical_shot_damage"] = damage,
            ["enemy_target_armor"] = "0",
            ["enemy_target_health"] = "30",
            ["out_of_cover_damage_factor"] = "1",
            ["damage_to_armor"] = "0",
            ["health_damage"] = "0",
            ["status_effects"] = "0",
        };
        static StatModifier While(string stat, double value, string key) =>
            new() { Stat = stat, Op = ModifierOps.Flat, Value = new(value), RequiresContext = ImmutableDictionary<string, string>.Empty.Add(key, "true") };
        return new GamePack
        {
            ID = "grant",
            Name = "Grant",
            Version = "1",
            Slots = [new() { ID = "primary_weapon", Name = "Weapon", Weapon = true }, new() { ID = "secondary_weapon", Name = "Second", Weapon = true },
                new() { ID = "chest", Name = "Chest" }],
            Items = [new() { ID = "gun", Name = "Gun", Slot = "primary_weapon" }, new() { ID = "gun2", Name = "Gun 2", Slot = "secondary_weapon" },
                new() { ID = "vest", Name = "Vest", Slot = "chest", TalentSlots = [new() { ID = "talent", Choices = ["test"] }] }],
            Selectors = [new() { ID = "hollow", Name = "Hollow", Values = ["true"] }, new() { ID = "shock", Name = "Shock", Values = ["true"] }],
            Stats = [.. values.Select(pair => new StatDefinition { ID = pair.Key, Formula = pair.Value })],
            Talents = [new() { ID = "test", Name = "Test", Modifiers = [While("hollow_bonus", 1, "hollow"), While("shock_bonus", .5, "shock")] }],
            Simulation = new() { Triggers = [.. triggers] }
        };
    }

    // One round at each kill, to the slot named, or to the weapon in hand.
    private static SimTriggerDefinition Grant(string slot = "", double every = 0, params string[] oneOf) =>
        new() { Talent = "test", Key = "hollow", On = "kill", Kind = "rounds", GrantRounds = 1, ToSlot = slot, Every = every, OneOf = [.. oneOf] };

    private static DummyFightResult Run(GamePack rules, double duration, RotationOptions? rotation = null, ulong seed = 0)
    {
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        var build = BuildSnapshot.Create(rules).WithEquipment("primary_weapon", "gun").WithEquipment("chest", "vest").WithTalentSelection("chest", "talent", "test");
        if (rotation is not null) { build = build.WithEquipment("secondary_weapon", "gun2"); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, Context, Options(duration) with { Rotation = rotation, Seed = seed }, 0, TestContext.Current.CancellationToken);
    }

    private static (double Time, string Slot, double Damage)[] Shots(DummyFightResult result) =>
        [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => (e.Time, e.WeaponSlot, e.Damage))];

    [Fact]
    public void AFixedGrantAddsOneRoundToTheWeaponInHand()
    {
        // The kill at 2 s grants one hollow round, fired at 3 s before the empty magazine reloads; with the next hit (6 s) it kills the
        // second enemy, so the round at 7 s is hollow again.
        var result = Run(Rules(Grant()), 8.5);
        Assert.Equal([10, 10, 10, 20, 10, 20, 10], Shots(result).Select(shot => shot.Damage));
        Assert.Contains(result.Limitations, note => note == "Test grants 1 round of hollow at each kill to the weapon in hand");
    }

    [Fact]
    public void RoundsForAWeaponTheFightNeverHoldsGoUnused()
    {
        var result = Run(Rules(Grant("secondary_weapon")), 8.5);
        Assert.All(Shots(result), shot => Assert.Equal(10, shot.Damage));
        Assert.Equal(0, result.TimedTriggerUptime["hollow"].Seconds, 9);
        Assert.Contains(result.Limitations, note => note == "Test grants 1 round of hollow at each kill to the Second weapon, whatever is in hand. " +
            "This fight never holds that weapon, so they go unused: a weapon rotation with it fires them");
    }

    [Fact]
    public void RoundsGoToTheirSlotsWeaponWhateverIsInHand()
    {
        // Swapping when empty, 1 s a swap. The primary's kill at 2 s grants a round to the secondary, which fires it first when drawn.
        var result = Run(Rules(Grant("secondary_weapon")), 12.5, new("secondary_weapon"));
        var shots = Shots(result);
        Assert.All(shots.Where(shot => shot.Slot == "primary_weapon"), shot => Assert.Equal(10, shot.Damage));
        Assert.Equal(20, shots.First(shot => shot.Slot == "secondary_weapon").Damage);
        Assert.DoesNotContain(result.Limitations, note => note.Contains("go unused", StringComparison.Ordinal));
    }

    [Fact]
    public void OneOfPicksAKindAtRandom()
    {
        // Each kill grants a hollow or a shock round; over many kills both come, the same ones for a seed.
        var rules = Rules(Grant("", 0, "shock"));
        var result = Run(rules, 120);
        var damages = Shots(result).Select(shot => shot.Damage).ToArray();
        Assert.Contains(20, damages);
        Assert.Contains(15, damages);
        Assert.Equal(damages, Shots(Run(rules, 120)).Select(shot => shot.Damage));
        Assert.NotEqual(damages, Shots(Run(rules, 120, seed: 7)).Select(shot => shot.Damage));
        Assert.Contains(result.Limitations, note => note == "Test grants 1 round of hollow or shock, picked at random, at each kill to the weapon in hand");
    }

    [Fact]
    public void ABlastOnARoundsKeyLandsOnTheEnemyHitOnlyWithThoseRounds()
    {
        // Reassigned's explosive rounds: 5 more on the enemy hit by each hollow round, nobody else (within 0), with or without reach.
        var rules = Rules(Grant());
        rules = rules with
        {
            Stats = [.. rules.Stats, new StatDefinition { ID = "blast_amount", Formula = "5" }],
            Simulation = rules.Simulation with
            {
                Blasts = [new() { Talent = "test", On = "hit", Amount = "blast_amount", OnTarget = true, Within = 0, WhileKeys = ["hollow"] }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, d => d.Path.StartsWith("simulation.blasts", StringComparison.Ordinal));
        var result = Run(rules, 8.5);
        var hollow = Shots(result).Where(shot => shot.Damage == 20).Select(shot => shot.Time).ToArray();
        Assert.NotEmpty(hollow);
        Assert.Equal(hollow, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.TalentBlast).Select(e => e.Time));
        Assert.All(result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.TalentBlast), e => Assert.Equal(5, e.Damage));
        // It reaches nobody else, so the fight doesn't name it among effects on other enemies.
        Assert.DoesNotContain(result.Limitations, note => note.Contains("find nobody", StringComparison.Ordinal));
        // Without onTarget, no reach is refused, and so is a status or mark for the others it can't reach.
        GamePack Blast(SimBlastDefinition change) => rules with { Simulation = rules.Simulation with { Blasts = [change] } };
        var blast = rules.Simulation.Blasts[0];
        Assert.Contains(PackValidator.Validate(Blast(blast with { OnTarget = false })).Diagnostics, d => d.Path == "simulation.blasts[0].within");
        Assert.Contains(PackValidator.Validate(Blast(blast with { Status = "burning", StatusDuration = 5 })).Diagnostics, d => d.Path == "simulation.blasts[0].status");
    }

    [Fact]
    public void AGrantsCooldownStartsAtTheGrantAndKillsDuringItAreLost()
    {
        // A 5 s cooldown: kills every 3 s or so, so only every other kill grants.
        var free = Shots(Run(Rules(Grant()), 30)).Count(shot => shot.Damage == 20);
        var cooled = Shots(Run(Rules(Grant(every: 5)), 30)).Count(shot => shot.Damage == 20);
        Assert.True(cooled < free, $"{cooled} rounds with a cooldown, {free} without");
        Assert.True(cooled > 0);
    }
}
