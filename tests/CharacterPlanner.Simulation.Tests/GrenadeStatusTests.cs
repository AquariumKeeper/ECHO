using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static SimGrenade StatusGrenade(string status, double seconds) => GrenadeRow() with
    {
        Capacity = 1,
        Statuses = [new SimHitStatusEntry { Status = status, Duration = seconds }]
    };

    // The riot foam's shape: no damage, so no hit.
    private protected static SimGrenade HarmlessGrenade(string status, double seconds) => StatusGrenade(status, seconds) with { Damage = "", Full = 0, Edge = 1 };

    // The event tests' pack, throwing this grenade.
    private protected static CompiledPackExpressions StatusGrenadePack(SimGrenade row, string damage, params SimTriggerDefinition[] rules)
    {
        var pack = GrenadeEventPack(damage, rules).Pack;
        pack = pack with { Simulation = pack.Simulation with { Grenades = [row] } };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    private protected static SimTriggerDefinition EffectCount(string on, bool anyEnemy = true) =>
        new() { Talent = OverTheTop, Key = "test_effects", On = on, Kind = "stacks", Duration = 60, Max = 20, AnyEnemy = anyEnemy };
}

/// <summary>ADR 0078 stage 5: the statuses a grenade's burst puts on, and grenade_effect, a grenade's damage or status on an enemy.</summary>
public sealed class GrenadeStatusTests : FightTests
{
    // The mean of one stack held from the burst, at 2.75 s, to the 20 s fight's end.
    private const double OneFromTheBurst = (20 - 2.75) / 20;

    [Fact]
    public void ABurstPutsItsStatusOnEachEnemyItReachesAsThePlayersOwn()
    {
        // One grenade bursting at 2.75 s on enemies without bleed resistance: 10 s of bleed, a tick at once and each 0.5 s.
        var pack = StatusGrenadePack(StatusGrenade("bleeding", 10), "1");
        var result = GrenadeEventFight(pack, [], target: "1");
        double[] ticks = [.. Enumerable.Range(0, 20).Select(tick => 2.75 + 0.5 * tick)];
        Assert.Equal(ticks, GrenadeTimes(result, DummyEventKind.BleedTick));
        Assert.Equal([2.75], GrenadeTimes(result, DummyEventKind.GrenadeStatus));
        Assert.True(result.StatusDps!.Mean > 0);
        Assert.Contains(result.Limitations, note => note.Contains("Each enemy it reaches takes bleeding for 10 s, before Status Effects", StringComparison.Ordinal));
        // Five enemies 1 m apart: those within 3 m, four of them, bleed whole; the one 4 m off doesn't.
        var group = GrenadeEventFight(pack, [], enemies: 5, target: "1");
        Assert.Equal(4, GrenadeTimes(group, DummyEventKind.GrenadeStatus).Length);
        Assert.Equal(4, GrenadeTimes(group, DummyEventKind.BleedTick).Count(at => at == 2.75));
        Assert.Single(group.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.BleedTick && entry.Time < 3).Select(entry => entry.Damage).Distinct());
        // The burn and bleed the row doesn't name never tick, and a grenade without statuses puts on none.
        Assert.Empty(GrenadeTimes(result, DummyEventKind.BurnTick));
        Assert.Empty(GrenadeTimes(GrenadeEventFight(GrenadeEventPack("1"), [], target: "1"), DummyEventKind.GrenadeStatus));
    }

    [Fact]
    public void AnEnemyTheBurstKillsTakesNoStatus()
    {
        var result = GrenadeEventFight(StatusGrenadePack(StatusGrenade("bleeding", 10), "1000000000", EffectCount("grenade_effect")), [OverTheTop], enemies: 3, target: "1");
        Assert.True(result.Kills >= 3);
        Assert.Empty(GrenadeTimes(result, DummyEventKind.GrenadeStatus));
        Assert.Empty(GrenadeTimes(result, DummyEventKind.BleedTick));
        // Its damage still was an effect on each.
        Assert.Equal(3 * OneFromTheBurst, result.TimedTriggerUptime["test_effects"].MeanStacks!.Value, 9);
    }

    [Fact]
    public void AGrenadeWithNoDamagePutsItsStatusOnWithoutAHit()
    {
        var foam = HarmlessGrenade("ensnared", 7);
        double Stacks(string on, bool anyEnemy = true, SimGrenade? row = null) =>
            GrenadeEventFight(StatusGrenadePack(row ?? foam, "1", EffectCount(on, anyEnemy)), [OverTheTop], enemies: 3, target: "1").TimedTriggerUptime["test_effects"].MeanStacks!.Value;
        var result = GrenadeEventFight(StatusGrenadePack(foam, "1"), ["gear_talent_wicked"], enemies: 3, target: "1");
        Assert.Empty(GrenadeTimes(result, DummyEventKind.GrenadeHit));
        Assert.Equal([2.75, 2.75, 2.75], GrenadeTimes(result, DummyEventKind.GrenadeStatus));
        Assert.Equal(0, result.GrenadeDps!.Mean);
        // Wicked hears the status; nothing hears a hit, but every enemy's is an effect, the enemy being shot's alone without anyEnemy.
        Assert.Equal(17.25, result.TimedTriggerUptime["wicked_active"].Seconds, 9);
        Assert.Equal(0, Stacks("grenade_hit"));
        Assert.Equal(3 * OneFromTheBurst, Stacks("grenade_effect"), 9);
        Assert.Equal(OneFromTheBurst, Stacks("grenade_effect", anyEnemy: false), 9);
        // Damage and a status from one burst are one effect on each enemy.
        Assert.Equal(3 * OneFromTheBurst, Stacks("grenade_effect", row: StatusGrenade("bleeding", 10)), 9);
        Assert.Equal(OneFromTheBurst, Stacks("grenade_effect", anyEnemy: false, row: StatusGrenade("bleeding", 10)), 9);
        Assert.Equal(3 * OneFromTheBurst, Stacks("status_applied"), 9);
        Assert.Contains(result.Limitations, note => note.Contains("It deals no damage and is no hit", StringComparison.Ordinal));
    }

    [Fact]
    public void AnImmuneEnemyTakesNoStatusAndFeelsNoEffect()
    {
        // Target 2's machines are immune to bleeds (ADR 0075): with no damage either, the burst does nothing to it.
        var pack = StatusGrenadePack(HarmlessGrenade("bleeding", 10), "1", EffectCount("grenade_effect"));
        var immune = GrenadeEventFight(pack, [OverTheTop], target: "2");
        Assert.Empty(GrenadeTimes(immune, DummyEventKind.GrenadeStatus));
        Assert.Equal(0, immune.TimedTriggerUptime["test_effects"].Seconds);
        Assert.Equal(OneFromTheBurst, GrenadeEventFight(pack, [OverTheTop], target: "1").TimedTriggerUptime["test_effects"].MeanStacks!.Value, 9);
        // Three machines in the burst are immune alike, those not being shot too.
        var machines = GrenadeEventFight(pack, [OverTheTop], enemies: 3, target: "2");
        Assert.Empty(GrenadeTimes(machines, DummyEventKind.GrenadeStatus));
        Assert.Equal(0, machines.TimedTriggerUptime["test_effects"].Seconds);
    }

    [Fact]
    public void AStatusOnTheEnemyBeingShotSpreadsAsATalentsDoes()
    {
        // Seven enemies 1 m apart: the burst reaches the four within 3 m, and Creeping Death the rest of those within 8 m of the enemy being shot.
        var pack = StatusGrenadePack(StatusGrenade("bleeding", 10), "1");
        int FirstTicks(params string[] talents) => GrenadeTimes(GrenadeEventFight(pack, talents, enemies: 7, target: "1"), DummyEventKind.BleedTick).Count(at => at == 2.75);
        Assert.Equal(4, FirstTicks());
        Assert.Equal(7, FirstTicks("gear_talent_creeping_death"));
        // Two statuses from one burst spread together: the bleed isn't lost to the cooldown the first starts.
        pack = StatusGrenadePack(HarmlessGrenade("blinded", 7) with
        { Statuses = [new SimHitStatusEntry { Status = "blinded", Duration = 7 }, new SimHitStatusEntry { Status = "bleeding", Duration = 10 }] }, "1");
        Assert.Equal(4, FirstTicks());
        Assert.Equal(7, FirstTicks("gear_talent_creeping_death"));
    }

    [Fact]
    public void AStatusReadsThePlayersStateAsTheBurstFindsIt()
    {
        // Perpetuation's shape: the throw earns +50% Status Effects, which the status going on spends. The bleed keeps both its longer life and
        // its bigger ticks, on the enemy being shot and on another alike.
        DummyFightResult Fight(string effects)
        {
            var next = new SimTriggerDefinition { Talent = OverTheTop, Key = "test_next", On = "grenade_throw", Kind = "stacks", Duration = 60, Max = 1, ResetOn = "status_applied" };
            var pack = StatusGrenadePack(StatusGrenade("bleeding", 6), "1", next).Pack;
            pack = pack with { Stats = [.. pack.Stats.Select(stat => stat.ID == "status_effects" ? stat with { Formula = effects } : stat)] };
            return GrenadeEventFight(Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled), [OverTheTop], enemies: 2, target: "1");
        }
        var plain = Fight("0");
        var raised = Fight("0.5 * context_value('test_next')");
        // The stack is on from the throw's start to the burst alone.
        Assert.Equal(2.75, raised.TimedTriggerUptime["test_next"].Seconds, 9);
        double[] Ticks(DummyFightResult result) => [.. result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.BleedTick).Select(entry => entry.Damage)];
        Assert.Equal(2 * 12, Ticks(plain).Length);
        Assert.Equal(2 * 18, Ticks(raised).Length);
        var tick = Assert.Single(Ticks(plain).Distinct());
        Assert.All(Ticks(raised), amount => Assert.Equal(1.5 * tick, amount, 6));
    }

    [Fact]
    public void AnotherBurstRenewsARunningStatusWithoutANewOne()
    {
        var row = StatusGrenade("bleeding", 10) with { Capacity = 2 };
        double Stacks(string on) => GrenadeEventFight(StatusGrenadePack(row with { Damage = "", Full = 0, Edge = 1 }, "1", EffectCount(on)), [OverTheTop], enemies: 2, target: "1")
            .TimedTriggerUptime["test_effects"].MeanStacks!.Value;
        var result = GrenadeEventFight(StatusGrenadePack(row, "1"), [], target: "1");
        var bursts = GrenadeTimes(result, DummyEventKind.GrenadeStatus);
        Assert.Equal(2, bursts.Length);
        // Its ticks keep their rhythm to 10 s after the second burst.
        var ticks = GrenadeTimes(result, DummyEventKind.BleedTick);
        Assert.All(ticks.Zip(ticks.Skip(1)), pair => Assert.Equal(0.5, pair.Second - pair.First, 6));
        Assert.InRange(ticks[^1], bursts[1] + 9.5 - 1e-6, bursts[1] + 10);
        // Each burst is an effect on both enemies; only the first puts a status newly on.
        Assert.Equal(2 * OneFromTheBurst, Stacks("status_applied"), 9);
        Assert.Equal(2 * (OneFromTheBurst + (20 - bursts[1]) / 20), Stacks("grenade_effect"), 6);
    }

    [Fact]
    public void AGrenadeWithNoDamageStartsNoSecondHitOrBlast()
    {
        // A fireworks row can't name it.
        var pack = GrenadePack(HarmlessGrenade("ensnared", 7)).Pack;
        var fireworks = new SimGrenadeFireworks { Talent = "gear_talent_fireworks_show", Grenades = ["test_concussion"], Hits = 6, Others = 2, Within = 20, DelayFrom = 0.5, DelayTo = 1.5 };
        Assert.Contains(PackValidator.Validate(pack with { Simulation = pack.Simulation with { GrenadeFireworks = [fireworks] } }).Diagnostics,
            d => d.Code == "bad-sim-grenade-fireworks" && d.Path.EndsWith(".grenades", StringComparison.Ordinal));
        // Hoarder's second hit doesn't come, nor does the result speak of it.
        pack = StatusGrenadePack(HarmlessGrenade("ensnared", 7), "1").Pack;
        var hoarder = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with { GrenadeExtraHits = [new SimGrenadeExtraHit { Talent = "gear_talent_hoarder", Share = 0.25, Delay = 0.1, Most = 10 }] }
        }).Compiled);
        var result = GrenadeEventFight(hoarder, ["gear_talent_hoarder"], enemies: 3, target: "1");
        Assert.Empty(GrenadeTimes(result, DummyEventKind.GrenadeHit));
        Assert.DoesNotContain(result.Limitations, note => note.Contains("after a burst catching several enemies", StringComparison.Ordinal));
    }

    [Fact]
    public void ADummyTakesTheStatusToo()
    {
        var pack = StatusGrenadePack(StatusGrenade("bleeding", 10), "1", EffectCount("grenade_effect"));
        var result = DummyWeaponSimulator.Run(pack, WithTalent(pack.Pack, Equip(pack.Pack, "primary_weapon_acr"), OverTheTop), Context.Add("practical_hit_rate", "0"),
            new() { DriveSimpleBuffs = true, Duration = 20, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, CaptureFirstFightEvents = true, Grenade = "test_concussion" },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(20, GrenadeTimes(result, DummyEventKind.BleedTick).Length);
        Assert.Equal(OneFromTheBurst, result.TimedTriggerUptime["test_effects"].MeanStacks!.Value, 9);
    }

    [Fact]
    public void GrenadeStatusesValidateAndRoundTrip()
    {
        var row = StatusGrenade("bleeding", 10) with { LeavesOut = "its fire pool" };
        var foam = HarmlessGrenade("ensnared", 7);
        var pack = GrenadePack(row).Pack;
        Assert.Equivalent(row, Assert.Single(PackValidator.Load(PackWriter.Write(pack)).Compiled!.Pack.Simulation.Grenades), strict: true);
        Assert.Equivalent(foam, Assert.Single(PackValidator.Load(PackWriter.Write(GrenadePack(foam).Pack)).Compiled!.Pack.Simulation.Grenades), strict: true);
        Assert.Contains(GrenadeFight(GrenadePack(row)).Limitations, note => note.Contains(". Left out: its fire pool", StringComparison.Ordinal));
        string[] Errors(SimGrenade changed) => [.. PackValidator.Validate(pack with { Simulation = pack.Simulation with { Grenades = [changed] } }).Diagnostics
            .Where(d => d.Severity == "error").Select(d => d.Path.Replace("simulation.grenades", "", StringComparison.Ordinal))];
        SimHitStatusEntry Entry(string status, double seconds) => new() { Status = status, Duration = seconds };
        Assert.Empty(Errors(row with { Statuses = [Entry("bleeding", 10), Entry("blinded", 7)] }));
        Assert.Equal(["[0].damage"], Errors(foam with { Statuses = [] }));
        Assert.Equal(["[0].damage"], Errors(foam with { Edge = 0.6 }));
        Assert.Equal(["[0].damage"], Errors(foam with { Full = 1 }));
        Assert.Equal(["[0].damage"], Errors(foam with { ArmorStat = "test_grenade" }));
        Assert.Equal(["[0].statuses[0].status"], Errors(row with { Statuses = [Entry("frozen", 10)] }));
        Assert.Equal(["[0].statuses[1].status"], Errors(row with { Statuses = [Entry("bleeding", 10), Entry("bleeding", 5)] }));
        Assert.Equal(["[0].statuses[0].duration"], Errors(row with { Statuses = [Entry("bleeding", 0)] }));
        Assert.Equal(["[0].statuses[0].duration"], Errors(row with { Statuses = [Entry("bleeding", 61)] }));
        // grenade_effect is heard as grenade_hit is.
        Assert.True(new SimTriggerDefinition { Kind = "buff", On = "grenade_effect", AnyEnemy = true, ResetOn = "target_death" }.AnyEnemyFits);
        Assert.False(new SimTriggerDefinition { Kind = "buff", On = "grenade_effect", AnyEnemy = true, CancelOn = "target_death" }.AnyEnemyFits);
        Assert.False(new SimTriggerDefinition { Kind = "status", On = "grenade_effect", AnyEnemy = true, ApplyNow = true }.AnyEnemyFits);
        _ = GrenadeEventPack("1", false, new SimTriggerDefinition { Talent = OverTheTop, Key = "test_status", On = "grenade_effect", Kind = "status", Status = "burning", Duration = 5 });
    }
}
