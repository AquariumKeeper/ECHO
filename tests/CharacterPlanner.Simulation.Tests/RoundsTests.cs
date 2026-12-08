using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0043's rounds apart from the magazine (Ongoing Directive's Hollow-Point). A shot a second, a magazine of 3, a 2 s reload, 10 damage a
/// hit, doubled while the weapon in hand has rounds; enemies of 30 health, the next arriving at once. A kill grants a magazine of rounds.
/// </summary>
public sealed class RoundsTests
{
    private static ImmutableDictionary<string, string> Context => ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon");
    private static DummyFightOptions Options(double duration) => new()
    { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true };

    private static GamePack Rules(SimTriggerDefinition[] triggers, params (string Id, string Formula)[] changes)
    {
        const string damage = "10 * (1 + hollow_bonus)";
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
            ["bleed_tick"] = "1",
            ["character_armor"] = "1000000",
            ["estimated_bonus_armor"] = "0",
            ["character_health"] = "1000000",
            ["enemy_target_hit_damage"] = "1",
            ["enemy_damage_taken_factor"] = "1",
            ["enemy_target_incoming_dps"] = "enemy_target_hit_damage * context_value('enemy_hit_rate') / 100"
        };
        foreach (var (id, formula) in changes) { values[id] = formula; }
        return new GamePack
        {
            ID = "rounds",
            Name = "Rounds",
            Version = "1",
            Slots = [new() { ID = "primary_weapon", Name = "Weapon", Weapon = true }, new() { ID = "secondary_weapon", Name = "Second", Weapon = true }],
            Items = [new() { ID = "gun", Name = "Gun", Slot = "primary_weapon", TalentSlots = [new() { ID = "talent", Choices = ["test"] }] },
                new() { ID = "gun2", Name = "Gun 2", Slot = "secondary_weapon" }],
            Selectors = [new() { ID = "hollow", Name = "Hollow", Values = ["true"] }, new() { ID = "marked", Name = "Marked", Values = ["true"] }, new() { ID = "target_bleeding", Name = "Bleeding", Values = ["true"] }],
            NumericContextInputs = [new() { ID = "enemy_hit_rate", Name = "Enemy hit rate", Min = 0, Max = 100, Step = 1, Default = 0 }],
            Stats = [.. values.Select(pair => new StatDefinition { ID = pair.Key, Formula = pair.Value })],
            Talents = [new()
            {
                ID = "test",
                Name = "Test",
                Modifiers = [new() { Stat = "hollow_bonus", Op = ModifierOps.Flat, Value = new(1), RequiresContext = ImmutableDictionary<string, string>.Empty.Add("hollow", "true") }]
            }],
            Simulation = new() { Triggers = [.. triggers], StatusDamage = [new() { Status = "bleeding", Tick = "bleed_tick", Period = .5 }] }
        };
    }

    private static readonly SimTriggerDefinition OnKill = new() { Talent = "test", Key = "hollow", On = "kill", Kind = "rounds" };

    private static DummyFightResult Run(GamePack rules, DummyFightOptions options)
    {
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        var build = BuildSnapshot.Create(rules).WithEquipment("primary_weapon", "gun").WithEquipment("secondary_weapon", "gun2")
            .WithTalentSelection("primary_weapon", "talent", "test");
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, Context, options, 0, TestContext.Current.CancellationToken);
    }

    private static double[] Times(DummyFightResult result, DummyEventKind kind) => [.. result.FirstFightEvents.Where(e => e.Kind == kind).Select(e => e.Time)];
    private static double[] Damages(DummyFightResult result) => [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage)];

    [Fact]
    public void AKillsRoundsAreFiredBeforeTheMagazineAndWithTheirKeyOn()
    {
        // The third shot kills: three rounds. The magazine is empty, but the weapon fires its rounds rather than reload, each doubled; the
        // second of them kills again (dealing the 10 left), adding three to what's left, so it never reloads.
        var result = Run(Rules([OnKill]), Options(6));
        Assert.Equal([0, 1, 2, 3, 4, 5], Times(result, DummyEventKind.Shot));
        Assert.Equal([10, 10, 10, 20, 10, 20], Damages(result));
        Assert.Empty(Times(result, DummyEventKind.ReloadStarted));
        // On from the grant at 2 s to the fight's end.
        Assert.Equal(4, result.TimedTriggerUptime["hollow"].Seconds, 9);
        // Without the rule, the magazine runs out and reloads from 3 s: no shot at 3 or 4 s.
        var plain = Run(Rules([]), Options(6));
        Assert.Equal([0, 1, 2, 5], Times(plain, DummyEventKind.Shot));
    }

    [Fact]
    public void ACapTopsTheRoundsUpToAMagazine()
    {
        // Enemies of 10 health, so every shot kills. One rule grants once, on the first kill; another once, on a kill while a buff the first kill
        // starts is on (from the next kill: the buff goes on after the first kill's rules are read).
        GamePack Enemies(long cap) => Rules([OnKill with { Every = 100, MaxMagazines = cap }, new() { Talent = "test", Key = "marked", On = "kill", Kind = "buff", Duration = 100, Every = 100 },
            OnKill with { Every = 100, WhileKey = "marked", MaxMagazines = cap }],
            ("enemy_target_health", "10"));
        double Off(long cap) => Run(Enemies(cap), Options(8.5)).TimedTriggerUptime["hollow"].Seconds;
        // The first kill (0 s, a magazine shot) grants three, the key on from then; the kill at 1 s, by a round, grants again with three held, the
        // one it fires among them. Uncapped: six, five after that shot, fired at 1 to 6 s, so the key goes off at 6 s.
        Assert.Equal(6, Off(0), 9);
        // Capped at one magazine the shot leaves three, as its own round is already gone, fired at 2, 3 and 4 s: off at 4 s (counting the round
        // in flight would leave two, off at 3 s).
        Assert.Equal(4, Off(1), 9);
        // Two magazines hold what uncapped does.
        Assert.Equal(6, Off(2), 9);
    }

    [Fact]
    public void TheMagazineIsSpentOnceTheRoundsAreGone()
    {
        // One grant only (a long cooldown): three rounds at 2 s, fired at 3, 4 and 5 s; the key goes off as the last is fired. The empty
        // magazine then reloads for 2 s, from 6 s, and the next shots, from 8 s, are plain (the first finishing the third enemy's 10 left).
        var result = Run(Rules([OnKill with { Every = 100 }]), Options(9.5));
        Assert.Equal([0, 1, 2, 3, 4, 5, 8, 9], Times(result, DummyEventKind.Shot));
        Assert.Equal([10, 10, 10, 20, 10, 20, 10, 10], Damages(result));
        Assert.Equal([6], Times(result, DummyEventKind.ReloadStarted));
        Assert.Equal(3, result.TimedTriggerUptime["hollow"].Seconds, 9);
    }

    [Fact]
    public void RoundsAreKeptThroughAReload()
    {
        // With a magazine of 4 the third shot kills and grants four rounds with one round left in the magazine. The four are fired first (3 to
        // 6 s, doubled; the killing ones deal the 10 left), then the magazine's last at 7 s, and only then does it reload.
        var result = Run(Rules([OnKill with { Every = 100 }], ("equipped_weapon_magazine_size", "4")), Options(8.5));
        Assert.Equal([10, 10, 10, 20, 10, 20, 10, 10], Damages(result));
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7], Times(result, DummyEventKind.Shot));
        Assert.Equal([8], Times(result, DummyEventKind.ReloadStarted));
    }

    [Fact]
    public void RoundsStayWithTheirWeaponThroughSwaps()
    {
        // Swapping after each kill, 1 s a swap: the primary's third shot kills and grants it three rounds, and the swap comes. The secondary's
        // shots (4 to 6 s) are plain: it holds none. Back on the primary at 8 s its empty magazine isn't reloaded on the draw, as it holds rounds:
        // its shots are doubled at once, and its rounds outlast the secondary's turn.
        var result = Run(Rules([OnKill with { Every = 100 }]), Options(10.5) with { Rotation = new("secondary_weapon", WeaponSwapMode.AfterKill) });
        var shots = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => (e.Time, e.WeaponSlot, e.Damage)).ToArray();
        Assert.Equal([(0, "primary_weapon", 10), (1, "primary_weapon", 10), (2, "primary_weapon", 10), (4, "secondary_weapon", 10), (5, "secondary_weapon", 10),
            (6, "secondary_weapon", 10), (8, "primary_weapon", 20), (9, "primary_weapon", 10)], shots[..8]);
        Assert.DoesNotContain(result.FirstFightEvents, e => e.Kind == DummyEventKind.ReloadStarted && e.Time < 10);
        // The key follows the hand: on from the grant at 2 s to the swap at 3 s, off for the secondary's turn, on again from the swap back
        // at 7 s until the swap away at 10 s.
        Assert.Equal(4, result.TimedTriggerUptime["hollow"].Seconds, 9);
        // So it does in a fight with kits, enemy fire and a distance, where nothing steps aside.
        var kitted = Run(Rules([OnKill with { Every = 100 }]) is var rules ? rules with { Simulation = rules.Simulation with { ArmorKit = new() { Repair = 1, UseSeconds = 2.5, ExtendSeconds = 0.3, MaxUseSeconds = 4.9 } } } : null!,
            Options(10.5) with { Rotation = new("secondary_weapon", WeaponSwapMode.AfterKill), IncludeIncoming = true, ArmorKits = 1, ArmorKitAtPercent = 50, Distance = 10 });
        Assert.Contains(kitted.FirstFightEvents, e => e.Kind == DummyEventKind.Shot && e.WeaponSlot == "primary_weapon" && e.Damage == 20);
        // In a rotation swapping when empty, a weapon with rounds keeps firing them instead of swapping.
        var empty = Run(Rules([OnKill with { Every = 100 }]), Options(6) with { Rotation = new("secondary_weapon") });
        Assert.Equal([10, 10, 10, 20, 10, 20], Damages(empty));
        Assert.All(empty.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot), e => Assert.Equal("primary_weapon", e.WeaponSlot));
    }

    [Fact]
    public void AMarkedDeathGrantsAndSoDoesTheKillingPelletsOwnMark()
    {
        // ADR 0043's shape: a mark on hit_pellet held on each enemy while the enemy has a status, and the grant on target_death gated on the mark.
        // Here a bleed from every hit is the status, landing before the mark reads statuses, so the very first kill grants.
        SimTriggerDefinition[] rules =
        [
            new() { Talent = "test", Key = "target_bleeding", On = "hit", Kind = "status", Status = "bleeding", Duration = 5, ApplyOnHit = true },
            new() { Talent = "test", Key = "marked", On = "hit_pellet", Kind = "buff", Duration = 10, ResetOn = "target_death", WhileStatus = "any" },
            new() { Talent = "test", Key = "hollow", On = "target_death", Kind = "rounds", WhileKey = "marked", Every = 100 }
        ];
        var result = Run(Rules(rules), Options(6));
        Assert.Equal(20, Damages(result)[3]);
        // Without a status nothing is marked, and nothing grants.
        var unmarked = Run(Rules(rules[1..]), Options(6));
        Assert.DoesNotContain(20, Damages(unmarked));
    }

    [Fact]
    public void RoundsGrantedWhileAReloadWaitsAreFiredFirst()
    {
        // 35 health and a bleed from every hit: three shots leave 5, and the bleed's ticks kill at 2.5 s, after the magazine emptied at 2 s and
        // while its reload waits for the next decision. The death grants, so at 3 s the weapon fires a round rather than reload.
        SimTriggerDefinition[] rules =
        [
            new() { Talent = "test", Key = "target_bleeding", On = "hit", Kind = "status", Status = "bleeding", Duration = 5, ApplyOnHit = true },
            OnKill with { On = "target_death", Every = 100 }
        ];
        var result = Run(Rules(rules, ("enemy_target_health", "35")), Options(4.5));
        Assert.Contains(2.5, Times(result, DummyEventKind.Kill));
        Assert.Contains(result.FirstFightEvents, e => e.Kind == DummyEventKind.Shot && e.Time == 3 && e.Damage == 20);
        Assert.DoesNotContain(result.FirstFightEvents, e => e.Kind == DummyEventKind.ReloadStarted && e.Time < 4);
    }

    [Fact]
    public void ATalentGrantingRoundsOnBothWeaponsIsRefused()
    {
        var rules = Rules([OnKill]);
        rules = rules with { Items = [rules.Items[0], rules.Items[1] with { TalentSlots = [new() { ID = "talent", Choices = ["test"] }] }] };
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        var build = BuildSnapshot.Create(rules).WithEquipment("primary_weapon", "gun").WithEquipment("secondary_weapon", "gun2")
            .WithTalentSelection("primary_weapon", "talent", "test").WithTalentSelection("secondary_weapon", "talent", "test");
        var error = Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(pack, build, Context,
            Options(3) with { Rotation = new("secondary_weapon", WeaponSwapMode.AfterKill) }, 0, TestContext.Current.CancellationToken));
        Assert.Equal("rotation-shared-talent-unsupported", error.Code);
    }

    [Fact]
    public void AWeaponWithoutAMagazineIsRefused()
    {
        var error = Assert.Throws<SimulationException>(() => Run(Rules([OnKill], ("weapon_no_reload", "1")), Options(3)));
        Assert.Equal("trigger-unsupported", error.Code);
    }

    [Fact]
    public void TheStateHoldsARoundsKeyOnlyAsTheFightSays()
    {
        var state = new TimedBuffState([OnKill with { WhileKey = "gate" }, new() { Talent = "test", Key = "gate", On = "shot", Kind = "buff", Duration = 1 }]);
        // Closed gate: no grant.
        Assert.False(state.Fire("kill", 0));
        Assert.Empty(state.TakeGrants());
        state.Fire("shot", 1);
        state.Fire("kill", 1.5);
        var grant = Assert.Single(state.TakeGrants());
        Assert.Equal(("rounds", "hollow", 1.5), (grant.Kind, grant.Key, grant.Time));
        // The key is the fight's to turn on and off.
        Assert.False(state.Context(ImmutableDictionary<string, string>.Empty.Add("hollow", "true"), 1.5).ContainsKey("hollow"));
        state.SetRounds("hollow", true, 2);
        Assert.Equal("true", state.Context(ImmutableDictionary<string, string>.Empty, 2.5)["hollow"]);
        Assert.True(state.Gates(2.5).Open("hollow", false));
        state.SetRounds("hollow", false, 4);
        Assert.False(state.Gates(4).Open("hollow", false));
        state.SetRounds("hollow", true, 5);
        Assert.Equal(3, state.Measure(6).GetValueOrDefault("hollow")!.Seconds, 9);
        Assert.Throws<ArgumentException>(() => state.SetRounds("gate", true, 6));
        // A rounds rule takes nothing but its gates and cooldown, and its key is its own.
        Assert.Throws<SimulationException>(() => new TimedBuffState([OnKill with { Duration = 5 }]));
        Assert.Throws<SimulationException>(() => new TimedBuffState([OnKill, new() { Talent = "test", Key = "hollow", On = "shot", Kind = "buff", Duration = 1 }]));
    }
}
