using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0069's stage 2 (St. Elmo's Engine): rounds every so many hits, not counting hits with those rounds, a magazine less one, waiting for
/// the next completed reload unless the magazine is empty; and two kinds of rounds, fired in the order granted. A shot a second, a magazine of
/// 3, a 2 s reload, 10 damage a hit: 15 with a shock round, 20 with a hollow one.
/// </summary>
public sealed class ShockRoundsTests
{
    private static ImmutableDictionary<string, string> Context => ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon");
    private static DummyFightOptions Options(double duration) => new()
    { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true };

    private static GamePack Rules(SimTriggerDefinition[] triggers, double health)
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
            ["enemy_target_health"] = health.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["out_of_cover_damage_factor"] = "1",
            ["damage_to_armor"] = "0",
            ["health_damage"] = "0",
            ["status_effects"] = "0",
        };
        static StatModifier While(string stat, double value, string key) =>
            new() { Stat = stat, Op = ModifierOps.Flat, Value = new(value), RequiresContext = ImmutableDictionary<string, string>.Empty.Add(key, "true") };
        return new GamePack
        {
            ID = "shock",
            Name = "Shock",
            Version = "1",
            Slots = [new() { ID = "primary_weapon", Name = "Weapon", Weapon = true }, new() { ID = "secondary_weapon", Name = "Second", Weapon = true }],
            Items = [new() { ID = "gun", Name = "Gun", Slot = "primary_weapon", TalentSlots = [new() { ID = "talent", Choices = ["test"] }] },
                new() { ID = "gun2", Name = "Gun 2", Slot = "secondary_weapon" }],
            Selectors = [new() { ID = "hollow", Name = "Hollow", Values = ["true"] }, new() { ID = "shock", Name = "Shock", Values = ["true"] }],
            Stats = [.. values.Select(pair => new StatDefinition { ID = pair.Key, Formula = pair.Value })],
            Talents = [new() { ID = "test", Name = "Test", Modifiers = [While("hollow_bonus", 1, "hollow"), While("shock_bonus", .5, "shock")] }],
            Simulation = new() { Triggers = [.. triggers] }
        };
    }

    // Every so many hits not made with its own rounds, the magazine less one.
    private static SimTriggerDefinition Shock(long hits, bool atReloadEnd = true) =>
        new() { Talent = "test", Key = "shock", On = "hit", Kind = "rounds", Count = hits, WhileOff = "shock", AtReloadEnd = atReloadEnd, LessRounds = 1 };
    private static readonly SimTriggerDefinition Hollow = new() { Talent = "test", Key = "hollow", On = "kill", Kind = "rounds" };

    private static DummyFightResult Run(GamePack rules, double duration, RotationOptions? rotation = null)
    {
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        var build = BuildSnapshot.Create(rules).WithEquipment("primary_weapon", "gun").WithTalentSelection("primary_weapon", "talent", "test");
        if (rotation is not null) { build = build.WithEquipment("secondary_weapon", "gun2"); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, Context, Options(duration) with { Rotation = rotation }, 0, TestContext.Current.CancellationToken);
    }

    private static double[] Times(DummyFightResult result, DummyEventKind kind) => [.. result.FirstFightEvents.Where(e => e.Kind == kind).Select(e => e.Time)];
    private static double[] Damages(DummyFightResult result) => [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage)];

    [Fact]
    public void RoundsWaitForTheReloadAndTheirHitsDontCount()
    {
        // Every second hit. The hit at 1 s fires it with a round left, so two rounds (three less one) wait for the reload, 3 to 5 s, and are
        // fired at 5 and 6 s, their hits not counted. The hit at 2 s counted one, the one at 7 s a second (firing, with rounds left: waiting).
        // The one at 9 s fires again with the magazine empty, so two come at once, fired at 10 and 11 s; the reload from 12 s then gives the
        // two waiting, fired from 14 s.
        var result = Run(Rules([Shock(2)], 1e9), 15.5);
        Assert.Equal([0, 1, 2, 5, 6, 7, 8, 9, 10, 11, 14, 15], Times(result, DummyEventKind.Shot));
        Assert.Equal([10, 10, 10, 15, 15, 10, 10, 10, 15, 15, 15, 15], Damages(result));
        Assert.Equal([3, 12], Times(result, DummyEventKind.ReloadStarted));
        // On from 5 to 6 s, 9 to 11 s and 14 to 15 s.
        Assert.Equal(4, result.TimedTriggerUptime["shock"].Seconds, 9);
        // Every hit: the first's rounds wait, the second's are lost while they do, and the third's (the magazine's last round) come at once.
        var lost = Run(Rules([Shock(0)], 1e9), 8.5);
        Assert.Equal([0, 1, 2, 3, 4, 7, 8], Times(lost, DummyEventKind.Shot));
        Assert.Equal([10, 10, 10, 15, 15, 15, 15], Damages(lost));
        Assert.Equal([5], Times(lost, DummyEventKind.ReloadStarted));
    }

    [Fact]
    public void AnEmptyMagazineTakesTheRoundsAtOnce()
    {
        // The third hit fires it with the magazine's last round: the two rounds come at once and are fired before the empty magazine reloads.
        var result = Run(Rules([Shock(3)], 1e9), 7.5);
        Assert.Equal([0, 1, 2, 3, 4, 7], Times(result, DummyEventKind.Shot));
        Assert.Equal([10, 10, 10, 15, 15, 10], Damages(result));
        Assert.Equal([5], Times(result, DummyEventKind.ReloadStarted));
        // The same rule granting at once with rounds in the magazine does too: no reload until both kinds are spent.
        var atOnce = Run(Rules([Shock(2, atReloadEnd: false)], 1e9), 4.5);
        Assert.Equal([10, 10, 15, 15, 10], Damages(atOnce));
    }

    [Fact]
    public void TwoKindsAreFiredInTheOrderGranted()
    {
        // Enemies of 30 health. The hit at 1 s grants two shock rounds at once; the first of them (2 s) kills, granting three hollow ones behind
        // them. The second shock round (3 s) is fired before them; then the hollow ones, whose hits count: the one at 5 s is the second,
        // granting two shock rounds behind the hollow ones left.
        var result = Run(Rules([Shock(2, atReloadEnd: false), Hollow], 30), 5.5);
        Assert.Equal([10, 10, 10, 15, 15, 20], Damages(result));
        // Each key is on only while its kind is fired: shock from 1 to 3 s, hollow from 3 s to the end.
        Assert.Equal(2, result.TimedTriggerUptime["shock"].Seconds, 9);
        Assert.Equal(2.5, result.TimedTriggerUptime["hollow"].Seconds, 9);
    }

    [Fact]
    public void RoundsWaitingThroughASwapGoToTheWeaponReloaded()
    {
        // Swapping when empty, 1 s a swap: the primary's hit at 1 s fires with a round left, so its rounds wait. The secondary's turn (4 to
        // 6 s) reloads nothing; the primary's reload on its draw, 8 to 10 s, does, and gives it the two, fired at 10 and 11 s.
        var result = Run(Rules([Shock(2)], 1e9), 12.5, new("secondary_weapon"));
        var shots = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => (e.Time, e.WeaponSlot, e.Damage)).ToArray();
        Assert.Equal([(0, "primary_weapon", 10), (1, "primary_weapon", 10), (2, "primary_weapon", 10), (4, "secondary_weapon", 10), (5, "secondary_weapon", 10),
            (6, "secondary_weapon", 10), (10, "primary_weapon", 15), (11, "primary_weapon", 15), (12, "primary_weapon", 10)], shots);
        Assert.Equal([8], Times(result, DummyEventKind.ReloadStarted));
    }
}
