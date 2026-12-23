using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string TenacityTalent = "weapon_talent_eagle_s_strike_tenacity";

    private protected static readonly SimDamageDelay TenacityRow = new()
    {
        Talent = TenacityTalent,
        Seconds = 15,
        Base = 0.4,
        BodyShot = 0.01,
        Headshot = 0.05,
        Max = 0.8,
        Kills = 3,
        ReloadCut = 0.3333
    };
}

/// <summary>
/// ADR 0079 stage 2: part of the damage taken held back after a headshot kill (<c>simulation.damageDelays</c>, Tenacity), on the committed pack with
/// the row added. The expected damage is replayed here from the same fight without the row.
/// </summary>
public sealed class DelayedDamageEngineTests : FightTests
{
    private static CompiledPackExpressions TenacityPack(SimDamageDelay? row)
    {
        // The Reviver Hive's downed pool outlasts the fight's fire, for the test that has one.
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Simulation = pack.Simulation with
            {
                DamageDelays = row is null ? [] : [row],
                Skills = [.. pack.Simulation.Skills.Select(rule => rule.Revive is null ? rule : rule with { Revive = SoftRevive })]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult TenacityFight(SimDamageDelay? row, string target = "4", string heads = "100", string enemyHits = "10", double duration = 60, bool driven = true, bool incoming = true,
        bool rotated = false, int iterations = 1, string? grenade = null, bool armored = true, int? enemies = null, string? skill = null)
    {
        var pack = TenacityPack(row);
        var build = BuildSnapshot.Create(pack.Pack);
        build = rotated ? build.WithEquipment("primary_weapon", "primary_weapon_police_m4").WithEquipment("secondary_weapon", "secondary_weapon_eagle_bearer").WithTalentSelection("secondary_weapon", "talent", TenacityTalent)
            : build.WithEquipment("primary_weapon", "primary_weapon_eagle_bearer").WithTalentSelection("primary_weapon", "talent", TenacityTalent);
        // Armor enough to outlast the fight.
        foreach (var (slot, item) in armored ? [("backpack", "backpack"), ("chest", "chest"), ("gloves", "gloves"), ("holster", "holster"), ("knees", "kneepads"), ("mask", "mask")] : Array.Empty<(string, string)>())
        { build = build.WithEquipment(slot, $"{slot}_gila_guard_{item}").WithAttributeRoll(slot, "core_1", new AttributeRoll("armor_gear_core", 170000)); }
        if (skill is not null) { build = build.WithActiveSkillSelection("skill_slot_1", skill); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon").Add("practical_hit_rate", "100").Add("practical_headshot_share", heads)
                .Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", enemyHits),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = driven,
                IncludeIncoming = incoming,
                IncludeSkills = skill is not null,
                Grenade = grenade,
                GrenadeUse = grenade is null ? null : new() { When = SkillUseCondition.AfterSeconds, Seconds = 5 },
                EnemiesAtOnce = enemies,
                EnemySpacing = enemies is null ? null : 2,
                Rotation = rotated ? new("secondary_weapon") : null,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static DummyEvent[] TenacityEvents(DummyFightResult fight, params DummyEventKind[] kinds) => [.. fight.FirstFightEvents.Where(entry => kinds.Contains(entry.Kind))];

    // Without a rotation, events name no weapon. What each enemy hit and landing of a fight with every shot a headshot should be, from the same fight without the row.
    private static (List<(double At, double Damage)> Hits, List<(double At, double Damage)> Landings, double Held, double Removed, double Seconds) TenacityReplay(DummyFightResult plain, double duration,
        string weapon = "")
    {
        var (hits, landings) = (new List<(double, double)>(), new List<(double, double)>());
        var (share, end, held, kills) = (0.4, double.PositiveInfinity, 0d, 0);
        var (total, removed, seconds, on) = (0d, 0d, 0d, false);
        void Settle(double at)
        {
            if (!on || at < end || end >= duration) { return; }
            if (kills < 3 && held > 0) { landings.Add((end, held * (3 - kills) / 3)); }
            (removed, seconds, on, share) = (removed + held * kills / 3, seconds + 15, false, 0.4);
        }
        // At one time a hit comes before what the weapon does.
        foreach (var entry in plain.FirstFightEvents.Where(entry => entry.Time < duration).OrderBy(entry => entry.Time).ThenBy(entry => entry.Kind == DummyEventKind.EnemyHit ? 0 : 1))
        {
            if (entry.Kind != DummyEventKind.EnemyHit || entry.Time > end) { Settle(entry.Time); }
            var own = entry.WeaponSlot == weapon;
            switch (entry.Kind)
            {
                case DummyEventKind.EnemyHit:
                    var kept = on && entry.Time < end ? entry.Damage * share : 0;
                    (held, total) = (held + kept, total + kept);
                    hits.Add((entry.Time, entry.Damage - kept));
                    break;
                case DummyEventKind.Shot when own: share = Math.Min(0.8, share + 0.05); break;
                case DummyEventKind.ReloadStarted when own: share = Math.Max(0.4, share * (1 - 0.3333)); break;
                case DummyEventKind.Kill:
                    if (on) { kills = Math.Min(3, kills + 1); }
                    else if (own) { (on, end, held, kills) = (true, entry.Time + 15, 0, 0); }
                    break;
            }
        }
        Settle(duration);
        if (on) { (removed, seconds) = (removed + held * kills / 3, seconds + duration - (end - 15)); }
        return (hits, landings, total, removed, seconds);
    }

    private static void TenacityMatches(DummyFightResult fight, DummyFightResult plain, double duration, string weapon = "")
    {
        var (hits, landings, held, removed, seconds) = TenacityReplay(plain, duration, weapon);
        (double, double)[] Seen(DummyEventKind kind) => [.. TenacityEvents(fight, kind).Select(entry => (Math.Round(entry.Time, 6), Math.Round(entry.Damage, 3)))];
        (double, double)[] Rounded(List<(double At, double Damage)> list) => [.. list.Select(entry => (Math.Round(entry.At, 6), Math.Round(entry.Damage, 3)))];
        Assert.Equal(Rounded(hits), Seen(DummyEventKind.EnemyHit));
        Assert.Equal(Rounded(landings), Seen(DummyEventKind.DelayedDamage));
        var delayed = fight.Incoming!.Delayed!;
        Assert.Equal((Math.Round(seconds, 6), Math.Round(held, 3), Math.Round(removed, 3), Math.Round(landings.Sum(entry => entry.Damage), 3)),
            (Math.Round(delayed.Seconds, 6), Math.Round(delayed.Held, 3), Math.Round(delayed.Removed, 3), Math.Round(delayed.Landed, 3)));
        Assert.Equal(hits.Sum(entry => entry.Damage) + landings.Sum(entry => entry.Damage), fight.Incoming.DamageTaken, 3);
    }

    [Theory]
    // Normal enemies die three or more to a run, so kills remove all of it; veterans two, so a third lands; elites none, so all of it does.
    [InlineData("1", true, false)]
    [InlineData("4", true, true)]
    [InlineData("6", false, true)]
    public void AHeadshotKillHoldsBackDamageAndKillsRemoveIt(string target, bool removed, bool landed)
    {
        var (fight, plain) = (TenacityFight(TenacityRow, target), TenacityFight(null, target));
        Assert.Equal(0, plain.Incoming!.DownedFraction);
        Assert.Null(plain.Incoming.Delayed);
        TenacityMatches(fight, plain, 60);
        Assert.Equal((true, removed, landed), (fight.Incoming!.Delayed!.Held > 0, fight.Incoming.Delayed.Removed > 0, fight.Incoming.Delayed.Landed > 0));
        // Its own fire is the same: it only moves what the player takes.
        Assert.Equal(plain.TotalDps!.Mean, fight.TotalDps!.Mean);
        Assert.Contains(fight.Limitations, note => note.StartsWith("Eagle's Strike / Tenacity: a headshot kill with its weapon holds back 40% of the damage you take for 15 s, 1% more", StringComparison.Ordinal));
    }

    [Fact]
    public void BodyShotKillsNeverStartIt()
    {
        var fight = TenacityFight(TenacityRow, heads: "0");
        Assert.True(fight.Kills > 3);
        Assert.Equal(new DelayedDamageResult(0, 0, 0, 0), fight.Incoming!.Delayed);
    }

    [Fact]
    public void WhatIsHeldCanDownThePlayerAsItLands()
    {
        // Nothing removes it and all of it is held: the player outlasts hits that would have downed them, until it lands.
        var row = TenacityRow with { Base = 1, Max = 1, Kills = 100, Seconds = 12 };
        var (fight, plain) = (TenacityFight(row, "6", enemyHits: "100"), TenacityFight(null, "6", enemyHits: "100"));
        var start = TenacityEvents(plain, DummyEventKind.Kill).Select(entry => entry.Time).DefaultIfEmpty(double.NaN).First();
        var landing = Assert.Single(TenacityEvents(fight, DummyEventKind.DelayedDamage));
        Assert.Equal(start + 12, landing.Time, 6);
        Assert.Equal((1, landing.Time), (fight.Incoming!.DownedFraction, fight.Incoming.TimeToDown!.Mean));
        Assert.True(landing.Time > plain.Incoming!.TimeToDown!.Mean);
        Assert.DoesNotContain(TenacityEvents(fight, DummyEventKind.EnemyHit), hit => hit.Time > start && hit.Time < landing.Time && hit.Damage > 0);
    }

    [Fact]
    public void OnlyItsOwnWeaponBuildsAndStartsItAndASwapDoesntEndIt()
    {
        var (fight, plain) = (TenacityFight(TenacityRow, rotated: true, duration: 90), TenacityFight(null, rotated: true, duration: 90));
        TenacityMatches(fight, plain, 90, "secondary_weapon");
        var kills = TenacityEvents(plain, DummyEventKind.Kill);
        Assert.Contains(kills, kill => kill.WeaponSlot == "primary_weapon");
        Assert.True(fight.Incoming!.Delayed!.Held > 0);
    }

    [Fact]
    public void AnyKillWithTalentCreditRemovesItsPart()
    {
        // A grenade's kill, which no weapon makes, counts as well. With 100 kills to remove it all, each takes a hundredth.
        var row = TenacityRow with { Seconds = 60, Kills = 100, Base = 0.5, BodyShot = 0, Headshot = 0, ReloadCut = 0 };
        var fight = TenacityFight(row, "1", duration: 120, grenade: "grenade_concussion", enemies: 3);
        var shots = TenacityEvents(fight, DummyEventKind.Shot).Select(entry => entry.Time).ToHashSet();
        var start = TenacityEvents(fight, DummyEventKind.Kill).First(entry => shots.Contains(entry.Time)).Time;
        var meanwhile = TenacityEvents(fight, DummyEventKind.Kill).Where(entry => entry.Time > start && entry.Time < start + 60).ToArray();
        Assert.Contains(meanwhile, kill => !shots.Contains(kill.Time));
        // Half of each hit is held, so what was held is what the hits did.
        var held = TenacityEvents(fight, DummyEventKind.EnemyHit).Where(entry => entry.Time > start && entry.Time < start + 60).Sum(entry => entry.Damage);
        Assert.Equal(held * (100 - meanwhile.Length) / 100, TenacityEvents(fight, DummyEventKind.DelayedDamage)[0].Damage, 3);
    }

    [Fact]
    public void BodyShotsAndHeadshotsEachAddTheirOwn()
    {
        // Half the shots are headshots. Only body shots add here, then only headshots: either way hits soon land at the least.
        double Least(SimDamageDelay row) => TenacityEvents(TenacityFight(row, "4", heads: "50"), DummyEventKind.EnemyHit).Min(entry => entry.Damage);
        var none = Least(TenacityRow with { BodyShot = 0, Headshot = 0 });
        Assert.Equal(none / 3, Least(TenacityRow with { BodyShot = 0.05, Headshot = 0 }), 6);
        Assert.Equal(none / 3, Least(TenacityRow with { BodyShot = 0, Headshot = 0.05 }), 6);
        var state = new DamageDelayState(TenacityRow);
        state.Landed(3, 2);
        state.Start(1);
        Assert.Equal(100 * (1 - 0.4 - 3 * 0.01 - 2 * 0.05), state.Take(100, 2), 9);
    }

    [Theory]
    // The shotgun Rusher's hits also bleed the player, and those ticks are held back too.
    [InlineData("5", null)]
    [InlineData("1", 3)]
    public void NothingIsLostOverSeveralFights(string target, int? enemies)
    {
        var (fight, plain) = (TenacityFight(TenacityRow, target, iterations: 4, enemies: enemies).Incoming!, TenacityFight(null, target, iterations: 4, enemies: enemies).Incoming!);
        Assert.Equal((0, 0), (plain.DownedFraction, fight.DownedFraction));
        Assert.True(fight.Delayed!.Held > 0);
        // What didn't land when it would have was held.
        Assert.Equal(plain.DamageTaken, fight.DamageTaken - fight.Delayed.Landed + fight.Delayed.Held, 3);
        if (target == "5") { Assert.InRange(fight.StatusDamageTaken!.Value, 1, plain.StatusDamageTaken!.Value - 1); }
    }

    [Fact]
    public void GoingDownDropsWhatIsHeld()
    {
        // The Reviver Hive brings the player back: what was held before the down never lands. No kill removes much of it here.
        var fight = TenacityFight(TenacityRow with { Base = 0.1, Max = 0.1, Kills = 100 }, "4", enemyHits: "100", skill: "skill_reviver_hive", armored: true);
        double[] Times(DummyEventKind kind) => [.. TenacityEvents(fight, kind).Select(entry => entry.Time)];
        var (kills, downs) = (Times(DummyEventKind.Kill), Times(DummyEventKind.Downed));
        Assert.Single(Times(DummyEventKind.Revived));
        // Each headshot kill with nothing running starts 15 s, which a down cuts short.
        var expected = new List<double>();
        var cut = 0;
        for (var start = kills[0]; ;)
        {
            var end = start + 15;
            if (downs.Any(at => at > start && at <= end)) { (end, cut) = (downs.First(at => at > start), cut + 1); }
            else if (end < 60) { expected.Add(Math.Round(end, 6)); }
            if (kills.FirstOrDefault(at => at >= end) is not (> 0 and var next)) { break; }
            start = next;
        }
        Assert.True(cut > 0 && downs[0] < kills[^1]);
        Assert.Equal(expected, Times(DummyEventKind.DelayedDamage).Select(at => Math.Round(at, 6)));
    }

    [Fact]
    public void KillsCountEvenWhereTheTimeIsCutShort()
    {
        // Three kills had removed all of it before the fight ended, or the player went down.
        var state = new DamageDelayState(TenacityRow);
        state.Start(1);
        state.Take(100, 2);
        for (var kill = 0; kill < 4; kill++) { state.Kill(3); }
        state.Stop(5);
        Assert.Equal((4, 40, 40), (state.Seconds, state.Held, state.Removed));
        Assert.Null(state.Due);
    }

    [Fact]
    public void TwoSuchTalentsAreRefused()
    {
        const string Other = "gear_talent_vigilance";
        var pack = TenacityPack(TenacityRow).Pack;
        var both = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with { Simulation = pack.Simulation with { DamageDelays = [TenacityRow, TenacityRow with { Talent = Other }] } }).Compiled);
        var build = BuildSnapshot.Create(pack).WithEquipment("primary_weapon", "primary_weapon_eagle_bearer").WithTalentSelection("primary_weapon", "talent", TenacityTalent)
            .WithEquipment("backpack", "backpack_gila_guard_backpack").WithTalentSelection("backpack", "talent", Other);
        var refused = Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(both, build, Context.Add("enemy_target", "4").Add("enemy_difficulty", "1"),
            new() { Mode = SimulationMode.Random, DriveSimpleBuffs = true, IncludeIncoming = true }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("damage-delay-conflict", refused.Code);
    }

    [Fact]
    public void ItPlaysOnlyInDrivenFightsUnderEnemyFire()
    {
        Assert.Null(TenacityFight(TenacityRow, incoming: false).Incoming);
        Assert.DoesNotContain(TenacityFight(TenacityRow, incoming: false).Limitations, note => note.Contains("Tenacity: a headshot kill", StringComparison.Ordinal));
        var undriven = TenacityFight(TenacityRow, driven: false);
        Assert.Null(undriven.Incoming!.Delayed);
        Assert.Empty(TenacityEvents(undriven, DummyEventKind.DelayedDamage));
    }
}
