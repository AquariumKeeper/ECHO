using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string Hoarder = "gear_talent_hoarder", MadBomber = "gear_talent_mad_bomber", OneInTheHand = "gear_talent_one_in_the_hand_two_in_the_bag";
}

/// <summary>ADR 0077 stage 3: talents' grenades back (Hoarder, Mad Bomber, One in the Hand) and Hoarder's second hit.</summary>
public sealed class GrenadeRefillTests : FightTests
{
    // The test grenade's pack with these refills and second hits, and these rules.
    private static CompiledPackExpressions RefillPack(string damage, SimGrenadeRefill[] refills, SimGrenadeExtraHit[] extraHits, params SimTriggerDefinition[] rules)
    {
        var pack = GrenadeEventPack(damage, rules).Pack;
        pack = pack with { Simulation = pack.Simulation with { GrenadeRefills = [.. refills], GrenadeExtraHits = [.. extraHits] } };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    // The ACR whose shots all miss, with these gear talents, throwing the test grenade for this long.
    private static DummyFightResult RefillFight(CompiledPackExpressions pack, string[] talents, double duration = 20, int? enemies = null, string extraEnemies = "0",
        string? grenade = "test_concussion")
    {
        var build = Equip(pack.Pack, "primary_weapon_acr");
        foreach (var talent in talents) { build = WithTalent(pack.Pack, build, talent); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("practical_hit_rate", "0").Add("enemy_hit_rate", "0").Add("test_extra_enemies", extraEnemies),
            new()
            {
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                CaptureFirstFightEvents = true,
                Grenade = grenade,
                EnemiesAtOnce = enemies,
                EnemySpacing = enemies is null ? null : 1
            },
            cancellationToken: TestContext.Current.CancellationToken);
    }

    private static SimGrenadeRefill OnTime(string talent = Hoarder, double every = 10, int below = 2) => new() { Talent = talent, On = SimGrenadeRefill.Time, Every = every, Below = below };

    [Fact]
    public void GrenadeStateGivesGrenadesBackAsItsRowsSay()
    {
        SimGrenadeRefill[] rows = [OnTime(every: 30), new() { Talent = OneInTheHand, On = SimGrenadeRefill.Throw, Lockout = 60 }, new() { Talent = MadBomber, On = SimGrenadeRefill.Kill }];
        var state = new GrenadeState(GrenadeRow(), 3, [.. rows]);
        Assert.Equal(double.PositiveInfinity, state.Due);
        // The first throw's own grenade comes back; the next one's lockout hasn't passed.
        state.Start(0, 0, 0);
        Assert.Equal(1, state.Finish(0.75, 1));
        Assert.Equal(3, state.Left);
        state.Start(2, 0, 0);
        Assert.Equal(0, state.Finish(2.75, 1));
        state.Start(4, 0, 0);
        Assert.Equal(0, state.Finish(4.75, 1));
        // Below 2 from the third throw's end, the time refill runs; a kill gives one back, the count back at 2 stops it, and a kill at full gives none.
        Assert.Equal(1, state.Left);
        Assert.Equal(34.75, state.RefillDue, 9);
        Assert.Equal(1, state.Killed(10));
        Assert.Equal(double.PositiveInfinity, state.RefillDue);
        Assert.Equal(1, state.Killed(11));
        Assert.Equal(0, state.Killed(12));
        Assert.Equal(3, state.Left);
        // Spent to 1 again, the time refill gives one back each 30 s while below 2, and stops at 2.
        for (var at = 20.0; at < 26; at += 2) { state.Start(at, 0, 0); state.Finish(at + 0.75, 1); }
        Assert.Equal(0, state.Left);
        Assert.Equal(52.75, state.RefillDue, 9);
        Assert.Equal(1, state.Refill(52.75));
        Assert.Equal(82.75, state.RefillDue, 9);
        Assert.Equal(1, state.Refill(82.75));
        Assert.Equal(double.PositiveInfinity, state.RefillDue);
        // A throw 60 s or more after the last that gave one back gives one again.
        state.Start(90, 0, 0);
        Assert.Equal(1, state.Finish(90.75, 1));
        Assert.Equal(2, state.Left);
        Assert.Equal(1 + 2 + 2 + 1, state.Refilled);
        // A kill refill lost at full capacity starts no lockout.
        var full = new GrenadeState(GrenadeRow(), 3, [new() { Talent = MadBomber, On = SimGrenadeRefill.Kill, Lockout = 30 }]);
        Assert.Equal(0, full.Killed(1));
        full.Start(2, 0, 0);
        full.Finish(2.75, 1);
        Assert.Equal(1, full.Killed(3));
        full.Start(5, 0, 0);
        full.Finish(5.75, 1);
        Assert.Equal(0, full.Killed(6));
        Assert.Equal(1, full.Killed(33));
    }

    [Fact]
    public void AThrowRefillGivesItsGrenadeBackOnceALockout()
    {
        var pack = RefillPack("100000", [new() { Talent = OneInTheHand, On = SimGrenadeRefill.Throw, Lockout = 10 }], []);
        var result = RefillFight(pack, [OneInTheHand]);
        var thrown = GrenadeTimes(result, DummyEventKind.GrenadeThrown);
        var back = GrenadeTimes(result, DummyEventKind.GrenadeRefilled);
        // The first throw's comes back as it ends, so four are thrown; the fourth is 10 s from the first too late to come back.
        Assert.Equal(4, thrown.Length);
        Assert.Equal([thrown[0] + 0.75], back);
        Assert.Contains(result.Limitations, note => note.StartsWith("Test Grenade: 3 carried, each thrown", StringComparison.Ordinal) &&
            note.Contains(". One in the Hand... / ...Two in the Bag gives one back as each throw ends, no sooner than 10 s after the last, up to 3", StringComparison.Ordinal));
        // Without the talent, nothing comes back.
        var plain = RefillFight(pack, []);
        Assert.Equal(3, GrenadeTimes(plain, DummyEventKind.GrenadeThrown).Length);
        Assert.Empty(GrenadeTimes(plain, DummyEventKind.GrenadeRefilled));
        Assert.Contains(plain.Limitations, note => note.StartsWith("Test Grenade: 3 carried and not refilled", StringComparison.Ordinal));
    }

    [Fact]
    public void ATimeRefillRunsWhileFewerThanItsLineAreLeft()
    {
        var pack = RefillPack("100000", [OnTime()], []);
        var result = RefillFight(pack, [Hoarder], duration: 30);
        var thrown = GrenadeTimes(result, DummyEventKind.GrenadeThrown);
        var back = GrenadeTimes(result, DummyEventKind.GrenadeRefilled);
        // The second throw's end leaves 1, so one comes 10 s on and another 10 s after; each is thrown at once.
        var below = thrown[1] + 0.75;
        Assert.Equal([Math.Round(below + 10, 6), Math.Round(below + 20, 6)], back);
        Assert.Equal(5, thrown.Length);
        Assert.InRange(thrown[3] - back[0], 0, 0.2);
        Assert.Contains(result.Limitations, note => note.Contains(". Hoarder gives one back every 10 s while fewer than 2 are left, up to 3", StringComparison.Ordinal));
    }

    [Fact]
    public void AKillRefillGivesOneBackForEachEnemyAGrenadeKills()
    {
        var refills = new SimGrenadeRefill[] { new() { Talent = MadBomber, On = SimGrenadeRefill.Kill } };
        var lethal = RefillFight(RefillPack("1000000000", refills, []), [MadBomber], enemies: 3);
        var thrown = GrenadeTimes(lethal, DummyEventKind.GrenadeThrown);
        var back = GrenadeTimes(lethal, DummyEventKind.GrenadeRefilled);
        Assert.NotEmpty(back);
        // Each comes as a kill by a burst is settled, and keeps the throws coming past the three carried.
        var bursts = GrenadeTimes(lethal, DummyEventKind.GrenadeHit).ToHashSet();
        Assert.All(back, at => Assert.Contains(at, bursts));
        Assert.True(thrown.Length > 3);
        Assert.True(thrown.Length <= 3 + back.Length);
        // The first burst kills all three with two spent: one comes back for each kill there is room for, not one a burst.
        Assert.Equal(2, back.Count(at => at == back[0]));
        // With a lockout, one comes and the rest wait it out.
        var locked = RefillFight(RefillPack("1000000000", [refills[0] with { Lockout = 100 }], []), [MadBomber], enemies: 3);
        Assert.Single(GrenadeTimes(locked, DummyEventKind.GrenadeRefilled));
        // A grenade that kills nobody gives nothing back.
        var mild = RefillFight(RefillPack("1", refills, []), [MadBomber], enemies: 3);
        Assert.Empty(GrenadeTimes(mild, DummyEventKind.GrenadeRefilled));
        Assert.Equal(3, GrenadeTimes(mild, DummyEventKind.GrenadeThrown).Length);
    }

    [Fact]
    public void ABurstCatchingSeveralEnemiesBringsEachASecondHit()
    {
        // The damage reads the second hit's key, which a fight throwing the grenade sets to 0 whatever the user's setting.
        var extra = new SimGrenadeExtraHit { Talent = Hoarder, Share = 0.25, Delay = 0.1, Key = "test_extra_enemies" };
        const string Damage = "100000 * (1 + context_value('test_extra_enemies'))";
        var result = RefillFight(RefillPack(Damage, [], [extra]), [Hoarder], enemies: 3, extraEnemies: "10");
        var hits = result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.GrenadeHit).ToArray();
        // Three bursts each hit all three, then each takes 25% for each of the two others, 0.1 s later.
        Assert.Equal(18, hits.Length);
        for (var burst = 0; burst < 3; burst++)
        {
            var first = hits.Skip(burst * 6).Take(3).ToArray();
            var second = hits.Skip(burst * 6 + 3).Take(3).ToArray();
            Assert.All(first, hit => Assert.Equal(first[0].Time, hit.Time));
            Assert.All(second, hit => Assert.Equal(first[0].Time + 0.1, hit.Time, 9));
            for (var i = 0; i < 3; i++) { Assert.Equal(0.5 * first[i].Damage, second[i].Damage, 6); }
        }
        // The setting read 0: the first hits are what they are without the talent.
        var plain = RefillFight(RefillPack(Damage, [], [extra]), [], enemies: 3);
        Assert.Equal(plain.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.GrenadeHit).Damage, hits[0].Damage, 6);
        Assert.Equal(9, plain.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.GrenadeHit));
        Assert.True(result.GrenadeDps!.Mean > plain.GrenadeDps!.Mean);
        Assert.Contains(result.Limitations, note => note.Contains(". Hoarder: 0.1 s after a burst catching several enemies, each still alive takes 25% of what the burst brought it for each other enemy caught, as the grenade's damage, no grenade hit nor a grenade's kill; its setting test_extra_enemies reads 0", StringComparison.Ordinal));
        // Counting one other at most, each takes 25%; alone, none comes.
        var most = RefillFight(RefillPack(Damage, [], [extra with { Most = 1 }]), [Hoarder], enemies: 3);
        var mostHits = most.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.GrenadeHit).ToArray();
        Assert.Equal(0.25 * mostHits[0].Damage, mostHits[3].Damage, 6);
        var alone = RefillFight(RefillPack(Damage, [], [extra]), [Hoarder]);
        Assert.Equal(3, alone.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.GrenadeHit));
        // Without a grenade the setting stands: talent damage reading it on each shot follows the user's setting.
        var reading = RefillPack(Damage, [], [extra]).Pack;
        reading = reading with
        {
            Simulation = reading.Simulation with
            {
                TalentDamage = [.. reading.Simulation.TalentDamage, new SimTalentDamageDefinition { Talent = Hoarder, On = "shot", Total = "test_grenade", Duration = 1, Period = 1 }]
            }
        };
        var readingPack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(reading).Compiled);
        var kept = RefillFight(readingPack, [Hoarder], extraEnemies: "10", grenade: null).TalentDps!.Mean;
        var zero = RefillFight(readingPack, [Hoarder], extraEnemies: "0", grenade: null).TalentDps!.Mean;
        Assert.True(zero > 0);
        Assert.Equal(11 * zero, kept, 3);
        // Throwing it, the setting reads 0 there too.
        Assert.Equal(RefillFight(readingPack, [Hoarder], extraEnemies: "0").TalentDps!.Mean, RefillFight(readingPack, [Hoarder], extraEnemies: "10").TalentDps!.Mean, 6);
    }

    [Fact]
    public void ASecondHitIsNoGrenadeHitNorIsItsKillTheGrenades()
    {
        // A rule on grenade_hit hears the bursts alone; a lethal second hit's kill is a kill, but no grenade's, and gives none back.
        var extra = new SimGrenadeExtraHit { Talent = Hoarder, Share = 0.25, Delay = 0.1 };
        var counted = new SimTriggerDefinition { Talent = Hoarder, Key = "test_hits", On = "grenade_hit", Kind = "stacks", Duration = 60, Max = 20, AnyEnemy = true };
        var with = RefillFight(RefillPack("100000", [], [extra], counted), [Hoarder], enemies: 3);
        var without = RefillFight(RefillPack("100000", [], [], counted), [Hoarder], enemies: 3);
        Assert.Equal(18, GrenadeTimes(with, DummyEventKind.GrenadeHit).Length);
        Assert.Equal(without.TimedTriggerUptime["test_hits"].MeanStacks!.Value, with.TimedTriggerUptime["test_hits"].MeanStacks!.Value, 9);
        // A second hit that kills: each burst leaves its enemies with four fifths of its pool, and a second hit ten times as large finishes them.
        var pool = RefillFight(RefillPack("1000000000", [], []), [], enemies: 3).FirstFightEvents.First(entry => entry.Kind == DummyEventKind.GrenadeHit).Damage;
        var part = (pool / 5).ToString("R", CultureInfo.InvariantCulture);
        SimGrenadeRefill[] onKill = [new() { Talent = Hoarder, On = SimGrenadeRefill.Kill }];
        SimTriggerDefinition Killed(string on) => new() { Talent = Hoarder, Key = "test_" + on, On = on, Kind = "buff", Duration = 0.5 };
        var finishing = RefillFight(RefillPack(part, onKill, [extra with { Share = 10 }], Killed("kill"), Killed("grenade_kill")), [Hoarder], enemies: 3);
        var hits = finishing.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.GrenadeHit).ToArray();
        Assert.InRange(hits[0].Damage, 0.99 * pool / 5, 1.01 * pool / 5);
        var seconds = hits.Where(hit => Math.Abs(hit.Time - hits[0].Time - 0.1) < 1e-9).Select(hit => Math.Round(hit.Time, 6)).ToArray();
        Assert.Equal(3, seconds.Length);
        Assert.True(finishing.Kills >= 3);
        Assert.Empty(GrenadeTimes(finishing, DummyEventKind.GrenadeRefilled));
        Assert.True(finishing.TimedTriggerUptime["test_kill"].Seconds > 0);
        Assert.Equal(0, finishing.TimedTriggerUptime["test_grenade_kill"].Seconds);
        // Without the second hit nobody dies.
        var unfinished = RefillFight(RefillPack(part, onKill, []), [Hoarder], enemies: 3);
        Assert.Equal(0, unfinished.Kills);
        var unit = new GrenadeState(GrenadeRow(), 3, [new() { Talent = MadBomber, On = SimGrenadeRefill.Kill }]);
        unit.Echo(1, null, 5);
        Assert.Equal(1.0, unit.ExtraDue);
        Assert.Equal(double.PositiveInfinity, unit.BurstDue);
        Assert.Equal(5, unit.TakeExtra(1)!.Amount);
        Assert.Null(unit.TakeExtra(2));
    }

    [Fact]
    public void GrenadeTalentRowsAreCheckedAndWritten()
    {
        var pack = GrenadePack(GrenadeRow()).Pack;
        SimGrenadeRefill[] refills = [OnTime(), new() { Talent = OneInTheHand, On = SimGrenadeRefill.Throw, Lockout = 60 }, new() { Talent = MadBomber, On = SimGrenadeRefill.Kill }];
        SimGrenadeExtraHit[] hits = [new() { Talent = Hoarder, Share = 0.25, Delay = 0.1, Most = 10, Key = "test_extra_enemies" }];
        var good = pack with { Simulation = pack.Simulation with { GrenadeRefills = [.. refills], GrenadeExtraHits = [.. hits] } };
        var loaded = PackValidator.Load(PackWriter.Write(good)).Compiled!.Pack.Simulation;
        Assert.Equivalent(refills, loaded.GrenadeRefills, strict: true);
        Assert.Equivalent(hits, loaded.GrenadeExtraHits, strict: true);
        string[] Errors(SimGrenadeRefill[] rows, params SimGrenadeExtraHit[] extra) => [.. PackValidator.Validate(pack with
        {
            Simulation = pack.Simulation with { GrenadeRefills = [.. rows], GrenadeExtraHits = [.. extra] }
        }).Diagnostics.Where(d => d.Severity == "error").Select(d => d.Path)];
        Assert.Empty(Errors(refills, hits));
        Assert.Equal(["simulation.grenadeRefills[0].talent"], Errors([OnTime(talent: "nobody")]));
        Assert.Equal(["simulation.grenadeRefills[1].talent"], Errors([OnTime(), OnTime()]));
        Assert.Equal(["simulation.grenadeRefills[0].every"], Errors([OnTime(every: 0)]));
        Assert.Equal(["simulation.grenadeRefills[0].every"], Errors([OnTime(every: 0.05)]));
        Assert.Equal(["simulation.grenadeRefills[0].below"], Errors([OnTime(below: 0)]));
        Assert.Equal(["simulation.grenadeRefills[0].lockout"], Errors([OnTime() with { Lockout = 5 }]));
        Assert.Equal(["simulation.grenadeRefills[0].on"], Errors([new() { Talent = MadBomber, On = "kill" }]));
        Assert.Equal(["simulation.grenadeRefills[0].on"], Errors([new() { Talent = MadBomber, On = SimGrenadeRefill.Kill, Every = 5 }]));
        Assert.Equal(["simulation.grenadeRefills[0].lockout"], Errors([new() { Talent = MadBomber, On = SimGrenadeRefill.Kill, Lockout = -1 }]));
        Assert.Equal(["simulation.grenadeExtraHits[0].talent"], Errors([], hits[0] with { Talent = "nobody" }));
        Assert.Equal(["simulation.grenadeExtraHits[0].share"], Errors([], hits[0] with { Share = 0 }));
        Assert.Equal(["simulation.grenadeExtraHits[0].delay"], Errors([], hits[0] with { Delay = 11 }));
        Assert.Equal(["simulation.grenadeExtraHits[0].most"], Errors([], hits[0] with { Most = 51 }));
        Assert.Equal(["simulation.grenadeExtraHits[0].key"], Errors([], hits[0] with { Key = "nothing_here" }));
        Assert.Equal(["simulation.grenadeExtraHits[1].talent", "simulation.grenadeExtraHits[1].key"], Errors([], hits[0], hits[0]));
    }
}
