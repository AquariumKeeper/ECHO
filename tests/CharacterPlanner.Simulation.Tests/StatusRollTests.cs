using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0046 (Ember Engine's Spontaneous Combustion): a status rule on status_applied with applyNow hears the statuses the player newly put on
/// the enemy shot, draws its chance once for each it lists, and puts its own status on that enemy at once; where that's already on it does
/// nothing. Shots are a second apart; a hit blinds every 3 s for 2 s, so blind goes newly on at 0, 3, 6 s.
/// </summary>
public sealed class StatusRollTests
{
    private static ImmutableDictionary<string, string> Context => ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon");
    private static DummyFightOptions Options => new() { Duration = 7, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true };

    private static SimTriggerDefinition Roll => new()
    {
        Talent = "test",
        Key = "target_burning",
        Kind = "status",
        Status = "burning",
        On = "status_applied",
        Duration = 2,
        ApplyNow = true,
        OnStatuses = ["blinded"]
    };

    private static (CompiledPackExpressions Pack, BuildSnapshot Build) Fixture(SimTriggerDefinition roll, string chance = "1", params SimTriggerDefinition[] more) =>
        Fixture("100000000", roll, chance, more);

    private static (CompiledPackExpressions Pack, BuildSnapshot Build) Fixture(string health, SimTriggerDefinition roll, string chance, params SimTriggerDefinition[] more)
    {
        var values = new Dictionary<string, string>
        {
            ["equipped_weapon_rpm"] = "60",
            ["equipped_weapon_magazine_size"] = "1000",
            ["equipped_weapon_reload_time"] = "2",
            ["equipped_weapon_pellets"] = "1",
            ["practical_hit_fraction"] = "1",
            ["practical_headshot_fraction"] = "0",
            ["effective_critical_hit_chance"] = "0",
            ["equipped_weapon_damage"] = "10",
            ["equipped_weapon_critical_damage"] = "10",
            ["equipped_weapon_headshot_damage"] = "10",
            ["equipped_weapon_critical_headshot_damage"] = "10",
            ["equipped_weapon_practical_shot_damage"] = "10",
            ["enemy_target_armor"] = "0",
            ["enemy_target_health"] = health,
            ["out_of_cover_damage_factor"] = "1",
            ["damage_to_armor"] = "0",
            ["health_damage"] = "0",
            ["status_effects"] = "0",
            ["burn_tick"] = "100 * (1 + status_effects)",
            ["burn_chance"] = chance,
            ["debuff_bonus"] = "0.5",
            ["debuff_double"] = "1"
        };
        var rules = new GamePack
        {
            ID = "status-roll",
            Name = "Status roll",
            Version = "1",
            Slots = [new() { ID = "primary_weapon", Name = "Weapon", Weapon = true }],
            Items = [new() { ID = "gun", Name = "Gun", Slot = "primary_weapon", TalentSlots = [new() { ID = "talent", Choices = ["test"] }] }],
            Selectors = [new() { ID = "target_blinded", Name = "Blinded", Values = ["true"] }, new() { ID = "target_burning", Name = "Burning", Values = ["true"] },
                new() { ID = "heard", Name = "Heard", Values = ["true"] }, new() { ID = "target_shocked", Name = "Shocked", Values = ["true"] },
                new() { ID = "target_bleeding", Name = "Bleeding", Values = ["true"] }, new() { ID = "combustion", Name = "Combustion", Values = ["true"] }],
            Stats = [.. values.Select(pair => new StatDefinition { ID = pair.Key, Formula = pair.Value })],
            Talents = [new() { ID = "test", Name = "Test" }],
            Simulation = new()
            {
                Triggers = [new() { Talent = "test", Key = "target_blinded", Kind = "status", Status = "blinded", On = "hit", Duration = 2, Every = 3, ApplyOnHit = true }, roll, .. more],
                StatusDamage = [new() { Status = "burning", Tick = "burn_tick", Period = .5 }]
            }
        };
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        return (pack, BuildSnapshot.Create(rules).WithEquipment("primary_weapon", "gun").WithTalentSelection("primary_weapon", "talent", "test"));
    }

    private static DummyFightResult Run((CompiledPackExpressions Pack, BuildSnapshot Build) fixture, DummyFightOptions? options = null) =>
        DummyWeaponSimulator.RunAgainstTargets(fixture.Pack, fixture.Build, Context, options ?? Options, 0, TestContext.Current.CancellationToken);

    private static double[] Ticks(DummyFightResult result) => [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.BurnTick).Select(e => e.Time)];

    [Fact]
    public void EachBlindPutsABurnOnAtOnce()
    {
        // Blind newly on at 0, 3 and 6 s: each burns for 2 s from then, ticking every half second strictly before its end.
        var result = Run(Fixture(Roll));
        Assert.Equal(new[] { 0.5, 1, 1.5, 3.5, 4, 4.5, 6.5 }, Ticks(result));
        Assert.Equal(5, result.TargetStatusUptime["burning"].Seconds, 9);
        // With the chance read from a stat of 1, the same.
        Assert.Equal(Ticks(result), Ticks(Run(Fixture(Roll with { ChanceStat = "burn_chance" }))));
    }

    [Fact]
    public void ABurnAlreadyOnIsLeftAsItWas()
    {
        // A 5 s burn from 0 s is still on at 3 s: that blind's draw puts nothing on, and the burn isn't extended. At 6 s a new one starts.
        var result = Run(Fixture(Roll with { Duration = 5 }));
        Assert.Equal(new[] { 0.5, 1, 1.5, 2, 2.5, 3, 3.5, 4, 4.5, 6.5 }, Ticks(result));
    }

    [Fact]
    public void TheChanceIsDrawnForEachBlind()
    {
        // Never with a chance of 0.
        Assert.Empty(Ticks(Run(Fixture(Roll with { ChanceStat = "burn_chance" }, "0"))));
        // About half the blinds burn with a chance of 0.5: 100 blinds over 300 s.
        var half = Run(Fixture(Roll with { ChanceStat = "burn_chance" }, "0.5"), Options with { Duration = 300 });
        Assert.InRange(half.TargetStatusUptime["burning"].Seconds, 2 * 30, 2 * 70);
        // The same seed draws the same.
        Assert.Equal(half.TargetStatusUptime["burning"].Seconds, Run(Fixture(Roll with { ChanceStat = "burn_chance" }, "0.5"), Options with { Duration = 300 }).TargetStatusUptime["burning"].Seconds);
    }

    [Fact]
    public void AStatusItDoesntListDrawsNothing()
    {
        var result = Run(Fixture(Roll with { OnStatuses = ["shocked"] }));
        Assert.Empty(Ticks(result));
    }

    [Fact]
    public void TheBurnIsAStatusAppliedToOtherRules()
    {
        // A buff on status_applied while burning: the blind's own event comes before its draw, with nothing burning, so only the burn's
        // own status_applied, fired after the draw, gains it.
        var heard = new SimTriggerDefinition { Talent = "test", Key = "heard", Kind = "buff", On = "status_applied", WhileStatus = "burning", Duration = 0.25 };
        var result = Run(Fixture(Roll, "1", heard));
        Assert.Equal(3 * 0.25, result.TimedTriggerUptime["heard"].Seconds, 9);
        Assert.Equal(0, Run(Fixture(Roll with { OnStatuses = ["shocked"] }, "1", heard)).TimedTriggerUptime["heard"].Seconds);
    }

    [Fact]
    public void AStatusOnAWholeSecondDrawsToo()
    {
        // A shock on the second every 3 s, from 1 s: each burns from then.
        var shock = new SimTriggerDefinition { Talent = "test", Key = "target_shocked", Kind = "status", Status = "shocked", On = "second", Duration = 2, Every = 3 };
        var result = Run(Fixture(Roll with { OnStatuses = ["shocked"] }, "1", shock));
        Assert.Equal(new[] { 1.5, 2, 2.5, 4.5, 5, 5.5 }, Ticks(result));
    }

    [Fact]
    public void TheDummyWithoutTargetsRollsToo()
    {
        var fixture = Fixture(Roll);
        var result = DummyWeaponSimulator.Run(fixture.Pack, fixture.Build, Context, Options, TestContext.Current.CancellationToken);
        Assert.Equal(5, result.TargetStatusUptime["burning"].Seconds, 9);
    }

    [Fact]
    public void AChanceAboveOneIsRefused()
    {
        var error = Assert.Throws<SimulationException>(() => Run(Fixture(Roll with { ChanceStat = "burn_chance" }, "1.5")));
        Assert.Equal("trigger-chance-unsupported", error.Code);
    }

    // ADR 0046's debuff: held on each enemy, started by a burn the player newly put on, lasting that burn's run.
    private static SimTriggerDefinition Debuff => new()
    {
        Talent = "test",
        Key = "combustion",
        Kind = "buff",
        On = "status_applied",
        WhileNewlyOn = "burning",
        DurationFromStatus = true,
        ResetOn = "target_death",
        NoRenew = true
    };

    // A talent's own burn on a hit every 3 s, for 2 s: newly on at 0, 3 and 6 s.
    private static SimTriggerDefinition HitBurn => new()
    {
        Talent = "test",
        Key = "target_burning",
        Kind = "status",
        Status = "burning",
        On = "hit",
        Duration = 2,
        Every = 3,
        ApplyOnHit = true
    };

    private static double DebuffSeconds(DummyFightResult result) => result.TimedTriggerUptime["combustion"].Seconds;

    [Fact]
    public void ATalentsBurnStartsTheDebuffForItsRun()
    {
        // No roll: the blind rule's rule and roll stay, but the roll hears nothing it lists. Each burn's 2 s: 0-2, 3-5, 6-7.
        var none = Roll with { OnStatuses = ["shocked"] };
        Assert.Equal(5, DebuffSeconds(Run(Fixture(none, "1", HitBurn, Debuff))), 9);
        // White Hot's 50%: 3 s each, 0-3, 3-6, 6-7.
        Assert.Equal(7, DebuffSeconds(Run(Fixture(none, "1", HitBurn, Debuff with { DurationBonusStat = "debuff_bonus" }))), 9);
    }

    [Fact]
    public void ARunningDebuffIsntRenewed()
    {
        // Twice as long, 4 s from each burn at 0, 3 and 6 s: the burn at 3 s finds it on, so it ends at 4 s; the next runs from 6 s.
        var none = Roll with { OnStatuses = ["shocked"] };
        var longer = Debuff with { DurationBonusStat = "debuff_double" };
        Assert.Equal(5, DebuffSeconds(Run(Fixture(none, "1", HitBurn, longer))), 9);
        Assert.Equal(7, DebuffSeconds(Run(Fixture(none, "1", HitBurn, longer with { NoRenew = false }))), 9);
    }

    [Fact]
    public void ItsHeldOnEachEnemy()
    {
        // 35 health: a burn's first tick kills its enemy half a second after it went on. Each new enemy starts the debuff afresh, and it goes with
        // the enemy that dies; held by the player it would run on.
        var none = Roll with { OnStatuses = ["shocked"] };
        var each = DebuffSeconds(Run(Fixture("35", none, "1", HitBurn, Debuff)));
        var player = DebuffSeconds(Run(Fixture("35", none, "1", HitBurn, Debuff with { ResetOn = "" })));
        // Burns at 0, 3 and 6 s, each enemy dying 0.5 s later: 1.5 s; held by the player, each burn's full 2 s, to the fight's end at 7 s.
        Assert.Equal(1.5, each, 9);
        Assert.Equal(5, player, 9);
    }

    [Fact]
    public void TheBulletsOwnBurnIsHeardBeforeItsDraw()
    {
        // A bullet at 0, 3 and 6 s blinds and burns: its burn starts the debuff before its blind's draw sets the flag, held 4 s here. At 3 s the flag
        // from 0 s is up, and at 6 s the one from 3 s, so only the first starts it.
        var bleed = Roll with { Key = "target_bleeding", Status = "bleeding", BlockFor = 4 };
        Assert.Equal(2, DebuffSeconds(Run(Fixture(bleed, "1", HitBurn, Debuff with { BlockedBy = "test" }))), 9);
    }

    [Fact]
    public void TheRollsOwnBurnDoesntStartIt()
    {
        // Each blind's burn is the roll's: the debuff hears only the bullet's own status_applied.
        Assert.Equal(0, DebuffSeconds(Run(Fixture(Roll, "1", Debuff))), 9);
    }

    [Fact]
    public void ARollsFlagHoldsItOff()
    {
        // Blind on the hits at 0, 3 and 6 s rolls a bleed, which sets the flag; a talent's burn on whole seconds every 3 s goes on at 1 and 4 s.
        var bleed = Roll with { Key = "target_bleeding", Status = "bleeding", BlockFor = 0.5 };
        var secondBurn = new SimTriggerDefinition { Talent = "test", Key = "target_burning", Kind = "status", Status = "burning", On = "second", Duration = 2, Every = 3 };
        var blocked = Debuff with { BlockedBy = "test" };
        // Half a second after each blind the flag has cleared: the burns at 1 and 4 s start the debuff, 1-3 and 4-6.
        Assert.Equal(4, DebuffSeconds(Run(Fixture(bleed, "1", secondBurn, blocked))), 9);
        // Held 2 s, it's up at 1 and 4 s.
        Assert.Equal(0, DebuffSeconds(Run(Fixture(bleed with { BlockFor = 2 }, "1", secondBurn, blocked))), 9);
        // A failed draw sets nothing.
        Assert.Equal(4, DebuffSeconds(Run(Fixture(bleed with { BlockFor = 2, ChanceStat = "burn_chance" }, "0", secondBurn, blocked))), 9);
    }

    // ADR 0046's factor: burns tick 100 times burn_factor, which the debuff's key raises to 1.25, as the pack's burn_tick_damage would read it.
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) Factored((CompiledPackExpressions Pack, BuildSnapshot Build) fixture)
    {
        var rules = fixture.Pack.Pack with
        {
            Stats = [.. fixture.Pack.Pack.Stats.Where(stat => stat.ID != "burn_tick"), new() { ID = "burn_tick", Formula = "100 * burn_factor" }, new() { ID = "burn_factor", Formula = "1" }],
            Talents = [new() { ID = "test", Name = "Test", Modifiers = [new() { Stat = "burn_factor", Op = "flat", Value = new(0.25), RequiresContext = ImmutableDictionary<string, string>.Empty.Add("combustion", "true") }] }],
            Simulation = fixture.Pack.Pack.Simulation with
            {
                StatusDamage = [new() { Status = "burning", Tick = "burn_tick", Period = .5, TakenFactor = new() { Key = "combustion", Stat = "burn_factor" } }]
            }
        };
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        return (pack, BuildSnapshot.Create(rules).WithEquipment("primary_weapon", "gun").WithTalentSelection("primary_weapon", "talent", "test"));
    }

    private static (double Time, double Damage)[] TickDamage(DummyFightResult result) =>
        [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.BurnTick).Select(e => (e.Time, e.Damage))];

    [Fact]
    public void TicksTakeTheFactorWhileTheEnemyHoldsTheDebuff()
    {
        // The debuff runs 4 s from the burns at 0 and 6 s, not renewed at 3 s. The burn from 3 s starts while it's on: its amount is read with the key
        // off (100), and its ticks take 1.25 while the debuff lasts, to 4 s.
        var none = Roll with { OnStatuses = ["shocked"] };
        var result = Run(Factored(Fixture(none, "1", HitBurn, Debuff with { DurationBonusStat = "debuff_double" })));
        Assert.Equal(new (double, double)[] { (0.5, 125), (1, 125), (1.5, 125), (3.5, 125), (4, 100), (4.5, 100), (6.5, 125) }, TickDamage(result));
        // Without the debuff's rule nothing drives the key: every tick is 100.
        Assert.All(TickDamage(Run(Factored(Fixture(none, "1", HitBurn)))), tick => Assert.Equal(100, tick.Damage));
    }

    [Fact]
    public void TheFightReplacesTheUsersSetting()
    {
        var none = Roll with { OnStatuses = ["shocked"] };
        var setting = Context.Add("combustion", "true");
        // Undriven, the setting reaches every tick.
        var undriven = Factored(Fixture(none, "1", HitBurn));
        Assert.All(TickDamage(DummyWeaponSimulator.RunAgainstTargets(undriven.Pack, undriven.Build, setting, Options, 0, TestContext.Current.CancellationToken)),
            tick => Assert.Equal(125, tick.Damage));
        // Driven, the debuff alone decides, as without the setting.
        var driven = Factored(Fixture(none, "1", HitBurn, Debuff with { DurationBonusStat = "debuff_double" }));
        Assert.Equal(TickDamage(Run(driven)),
            TickDamage(DummyWeaponSimulator.RunAgainstTargets(driven.Pack, driven.Build, setting, Options, 0, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [InlineData("hit")]
    [InlineData("")]
    public void ARuleThatDoesntFitIsRefused(string on)
    {
        // applyNow needs status_applied, statuses that aren't its own, and no count or arming.
        Assert.False((Roll with { On = on }).ApplyNowFits);
        Assert.False((Roll with { OnStatuses = ["burning"] }).ApplyNowFits);
        Assert.False((Roll with { OnStatuses = [] }).ApplyNowFits);
        Assert.False((Roll with { Count = 2 }).ApplyNowFits);
        Assert.False((Roll with { ApplyNow = false }).ApplyNowFits);
        Assert.True(Roll.ApplyNowFits);
        var fixture = Fixture(Roll);
        var error = Assert.Throws<SimulationException>(() => new StatusTriggerState(fixture.Pack, [Roll with { OnStatuses = ["burning"] }]));
        Assert.Equal("trigger-unsupported", error.Code);
    }

    // ADR 0055: a buff on any of several statuses hears every source; here the bullet's blind and the roll's burn, three of each.
    private static SimTriggerDefinition HeardAny(params string[] statuses) => new()
    {
        Talent = "test",
        Key = "heard",
        Kind = "buff",
        On = "status_applied",
        WhileAnyNewlyOn = [.. statuses],
        Duration = 0.25
    };

    [Fact]
    public void AListOfStatusesHearsTheBulletAndItsRoll()
    {
        double Heard(params SimTriggerDefinition[] more) => Run(Fixture(Roll, "1", more)).TimedTriggerUptime.TryGetValue("heard", out var uptime) ? uptime.Seconds : 0;
        Assert.Equal(3 * 0.25, Heard(HeardAny("blinded")), 9);
        Assert.Equal(3 * 0.25, Heard(HeardAny("burning")), 9);
        Assert.Equal(0, Heard(HeardAny("shocked")));
        // ADR 0046's single status still hears only the bullet's own, not the roll's.
        Assert.Equal(0, Heard(new SimTriggerDefinition { Talent = "test", Key = "heard", Kind = "buff", On = "status_applied", WhileNewlyOn = "burning", Duration = 0.25 }));
    }

    [Fact]
    public void AListOfStatusesHearsTheSecondAndItsRoll()
    {
        // A shock on the second every 3 s, which the roll hears in place of the blind.
        var shock = new SimTriggerDefinition { Talent = "test", Key = "target_shocked", Kind = "status", Status = "shocked", On = "second", Duration = 2, Every = 3 };
        double Heard(SimTriggerDefinition heard) =>
            Run(Fixture(Roll with { OnStatuses = ["shocked"] }, "1", shock, heard)).TimedTriggerUptime.TryGetValue("heard", out var uptime) ? uptime.Seconds : 0;
        Assert.True(Heard(HeardAny("shocked")) > 0);
        Assert.True(Heard(HeardAny("burning")) > 0);
        Assert.Equal(Heard(HeardAny("shocked")), Heard(HeardAny("burning")), 9);
    }
}
