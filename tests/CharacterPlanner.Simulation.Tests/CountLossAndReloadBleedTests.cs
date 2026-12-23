using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string ApexKey = "apex_engine_bonus_stacks", PaymentTalent = "weapon_talent_payment_in_kind", PaymentKey = "payment_in_kind_stacks";

    private protected static readonly SimCountLoss ApexLoss = new()
    {
        Amount = 2,
        Every = 1,
        WithTwo = 1,
        Pause = 10,
        Skills = ["skill_leech_hive", "skill_corrosive_trap", "skill_blackout_seeker", "skill_the_howl", "skill_trophy_system_drone", "skill_gas_bomber_drone"]
    };

    private protected static readonly SimSelfStatus PaymentRow = new() { Talent = PaymentTalent, Stacks = PaymentKey, Status = "bleeding", Delay = 0.6, Seconds = 10, Period = 0.5, Share = 0.00025 };
}

/// <summary>
/// ADR 0080: a count that loses hits with time (<c>countLoss</c>, Apex Engine), and a status a talent puts on the player after a reload
/// (<c>simulation.selfStatuses</c>, Payment in Kind), on the committed pack with its rows changed. Expected values are replayed here from the shots.
/// </summary>
public sealed class CountLossAndReloadBleedTests : FightTests
{
    private static CompiledPackExpressions Adr80Pack(SimCountLoss? loss = null, bool cut = false, SimSelfStatus? bleed = null)
    {
        var pack = CommittedPack().Pack;
        var apex = pack.Simulation.Triggers.Single(rule => rule.Key == ApexKey);
        ImmutableArray<SimTriggerDefinition> cuts = cut ? [new() { Talent = apex.Talent, Key = "apex_engine_cooldown_cut", On = "hit_pellet", Kind = "buff", Count = 50, Duration = 0.1, Grant = "skill_cooldown_seconds", GrantAmount = 10, CountLoss = loss }] : [];
        var changed = pack with
        {
            Simulation = pack.Simulation with
            {
                SelfStatuses = bleed is null ? [] : [bleed],
                Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Key != "apex_engine_cooldown_cut").Select(rule => rule == apex ? rule with { CountLoss = loss } : rule), .. cuts],
                Skills = [.. pack.Simulation.Skills.Select(rule => rule.Revive is null ? rule : rule with { Revive = SoftRevive })]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult ApexFight(SimCountLoss? loss, string[]? skills = null, bool playSkills = false, bool cut = false, double duration = 60)
    {
        var pack = Adr80Pack(loss, cut);
        var build = Equip(pack.Pack, [.. ApexPieces(4), "primary_weapon_acr"]);
        foreach (var (skill, index) in (skills ?? []).Select((skill, index) => (skill, index))) { build = build.WithActiveSkillSelection($"skill_slot_{index + 1}", skill); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("practical_hit_rate", "100").Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("enemy_hit_rate", "0"), new()
        {
            Duration = duration,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeSkills = playSkills,
            IncludeIncoming = playSkills,
            CaptureFirstFightEvents = true
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    // The time from the first stack to the fight's end: each shot is one hit, and the stacks outlast every gap here.
    private static double ApexSeconds(DummyFightResult fight, long lost, double pausedUntil = 0, double duration = 60)
    {
        var (count, ticks) = (0L, 0);
        foreach (var shot in fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot))
        {
            for (; ticks + 1 <= shot.Time + 1e-9; ticks++) { if (ticks + 1 >= pausedUntil) { count = Math.Max(0, count - lost); } }
            if (++count == 50) { return duration - shot.Time; }
        }
        return 0;
    }

    [Fact]
    public void ApexEnginesCountLosesHitsWithTime()
    {
        var (plain, losing) = (ApexFight(null), ApexFight(ApexLoss));
        var seconds = ApexSeconds(losing, 2);
        Assert.Equal(ApexSeconds(plain, 0), plain.TimedTriggerUptime[ApexKey].Seconds, 6);
        Assert.Equal(seconds, losing.TimedTriggerUptime[ApexKey].Seconds, 6);
        Assert.InRange(seconds, 1, ApexSeconds(plain, 0) - 0.5);
        Assert.Contains(losing.Limitations, note => note.EndsWith("'s count toward 50 hits loses 2 every 1 s, while you fire too. Skills that pause the loss aren't used in this fight", StringComparison.Ordinal));
        Assert.DoesNotContain(plain.Limitations, note => note.Contains("count toward", StringComparison.Ordinal));
    }

    [Fact]
    public void TwoOfItsSkillsEquippedLowerTheLossUsedOrNot()
    {
        var two = ApexFight(ApexLoss, ["skill_leech_hive", "skill_the_howl"]);
        Assert.Equal(ApexSeconds(two, 1), two.TimedTriggerUptime[ApexKey].Seconds, 6);
        var one = ApexFight(ApexLoss, ["skill_leech_hive", "skill_explosive_sticky_bomb"]);
        Assert.Equal(ApexSeconds(one, 2), one.TimedTriggerUptime[ApexKey].Seconds, 6);
        Assert.True(ApexSeconds(two, 1) > ApexSeconds(one, 2));
        // One that takes the loss to nothing leaves the count as it was.
        var none = ApexFight(ApexLoss with { WithTwo = 0 }, ["skill_leech_hive", "skill_the_howl"]);
        Assert.Equal(ApexSeconds(none, 0), none.TimedTriggerUptime[ApexKey].Seconds, 6);
    }

    [Fact]
    public void UsingOneOfItsSkillsPausesTheLoss()
    {
        // Used as the fight starts, so the first 10 s lose nothing; a skill off the list changes nothing.
        var paused = ApexFight(ApexLoss, ["skill_leech_hive"], playSkills: true);
        Assert.Equal(ApexSeconds(paused, 2, pausedUntil: 10), paused.TimedTriggerUptime[ApexKey].Seconds, 6);
        Assert.Contains(paused.Limitations, note => note.Contains("but not for 10 s after you use Leech Hive, ", StringComparison.Ordinal));
        var other = ApexFight(ApexLoss, ["skill_explosive_sticky_bomb"], playSkills: true);
        Assert.Equal(ApexSeconds(other, 2), other.TimedTriggerUptime[ApexKey].Seconds, 6);
        Assert.True(ApexSeconds(paused, 2, pausedUntil: 10) > ApexSeconds(other, 2));
    }

    [Fact]
    public void ACooldownCutOnTheSameCountComesWithEveryStackAndAfter()
    {
        string[] skills = ["skill_explosive_sticky_bomb"];
        int Uses(SimCountLoss? loss, bool cut) => ApexFight(loss, skills, playSkills: true, cut: cut, duration: 180).FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.SkillImpact);
        var (without, with, faster) = (Uses(ApexLoss, false), Uses(ApexLoss, true), Uses(null, true));
        Assert.True(with > without && faster >= with, $"{without}, {with}, {faster}");
    }

    [Fact]
    public void ACountsLossFollowsItsClock()
    {
        static TimedBuffState State(SimCountLoss loss) => new([new() { Talent = "engine", Key = "stacks", On = "hit", Kind = "stacks", Count = 5, Max = 9, Duration = 600, CountLoss = loss }]);
        static string? On(TimedBuffState state, double at) => state.Context(Empty80, at).GetValueOrDefault("stacks");
        var loss = new SimCountLoss { Amount = 2, Every = 1, Skills = ["hive"], Pause = 3 };
        // Four hits, less 2 at 1 s: the next three complete it. It never goes below 0, and a full count starts again from 0.
        var state = State(loss);
        for (var hit = 0; hit < 4; hit++) { state.Fire("hit", 0.5); }
        state.Fire("hit", 1);
        state.Fire("hit", 1.5);
        Assert.Contains(On(state, 1.5), new[] { null, "0" });
        state.Fire("hit", 1.6);
        Assert.Equal("1", On(state, 1.6));
        for (var hit = 0; hit < 4; hit++) { state.Fire("hit", 30); }
        Assert.Equal("1", On(state, 30));
        state.Fire("hit", 30.5);
        Assert.Equal("2", On(state, 30.5));
        // A use at 0.9 s spares the ticks before 3.9 s; the one at 4 s takes 2. Another skill's use spares none.
        foreach (var (skill, completes) in new[] { ("hive", true), ("bomb", false) })
        {
            state = State(loss);
            for (var hit = 0; hit < 4; hit++) { state.Fire("hit", 0.5); }
            state.SkillUsed(skill, 0.9);
            state.Fire("hit", 3.8);
            Assert.Equal(completes, On(state, 3.8) == "1");
        }
        state = State(loss);
        for (var hit = 0; hit < 4; hit++) { state.Fire("hit", 0.5); }
        state.SkillUsed("hive", 0.9);
        state.Fire("hit", 4);
        Assert.NotEqual("1", On(state, 4));
        // A tick exactly as the pause ends counts, and a use after ticks nothing has settled yet doesn't spare them.
        state = State(loss);
        for (var hit = 0; hit < 4; hit++) { state.Fire("hit", 0.5); }
        state.SkillUsed("hive", 2.5);
        state.Fire("hit", 5.4);
        for (var hit = 0; hit < 3; hit++) { state.Fire("hit", 5.4); }
        Assert.NotEqual("1", On(state, 5.4));
        state.Fire("hit", 5.4);
        Assert.Equal("1", On(state, 5.4));
    }

    private static readonly ImmutableDictionary<string, string> Empty80 = ImmutableDictionary<string, string>.Empty;

    [Theory]
    [InlineData("buff", 5, 0, 1)]
    [InlineData("buff", 0, 2, 1)]
    [InlineData("ready", 5, 2, 1)]
    [InlineData("buff", 5, 2, 0)]
    [InlineData("buff", 5, 2, double.NaN)]
    public void AWrongCountLossIsRefused(string kind, long count, long amount, double every)
    {
        var rule = new SimTriggerDefinition { Talent = "engine", Key = "on", On = "hit", Kind = kind, Duration = 10, Count = count, CountLoss = new() { Amount = amount, Every = every } };
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([rule])).Code);
    }

    private static DummyFightResult PaymentFight(SimSelfStatus? row, string target = "4", string enemyHits = "10", double duration = 60, bool driven = true, bool incoming = true, bool rotated = false,
        string hits = "100", bool armored = true, string? skill = null, string? backpackTalent = null, int iterations = 1,
        Func<BuildSnapshot, BuildSnapshot>? edit = null, CompiledPackExpressions? on = null)
    {
        var pack = on ?? Adr80Pack(bleed: row);
        var build = BuildSnapshot.Create(pack.Pack);
        build = rotated ? build.WithEquipment("primary_weapon", "primary_weapon_police_m4").WithEquipment("secondary_weapon", "secondary_weapon_backfire").WithTalentSelection("secondary_weapon", "talent", PaymentTalent)
            : build.WithEquipment("primary_weapon", "primary_weapon_backfire").WithTalentSelection("primary_weapon", "talent", PaymentTalent);
        foreach (var (slot, item) in armored ? [("backpack", "backpack"), ("chest", "chest"), ("gloves", "gloves"), ("holster", "holster"), ("knees", "kneepads"), ("mask", "mask")] : Array.Empty<(string, string)>())
        { build = build.WithEquipment(slot, $"{slot}_gila_guard_{item}").WithAttributeRoll(slot, "core_1", new AttributeRoll("armor_gear_core", 170000)); }
        if (backpackTalent is not null) { build = build.WithTalentSelection("backpack", "talent", backpackTalent); }
        if (skill is not null) { build = build.WithActiveSkillSelection("skill_slot_1", skill); }
        build = edit?.Invoke(build) ?? build;
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Empty80.Add(GamePack.WeaponSlotSelector, "primary_weapon").Add("practical_hit_rate", hits).Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", enemyHits),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = driven,
                IncludeIncoming = incoming,
                IncludeSkills = skill is not null,
                Rotation = rotated ? new("secondary_weapon") : null,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    // Every tick, in units of one stack's, from the fight's own shots and reloads: each shot hits.
    private static (List<(double At, int Stacks)> Ticks, List<double> Reloads) PaymentReplay(DummyFightResult fight, double duration, string weapon = "")
    {
        var (bleeds, reloads) = (new List<(double At, int Stacks)>(), new List<double>());
        var (stacks, until, last) = (0, 0d, 0);
        // It's sized by the stacks as it goes on, 0.6 s after the reload.
        double? due = null;
        void Land(double before)
        {
            if (due is not { } at || at > before) { return; }
            bleeds.Add((at, at < until ? stacks : 0));
            due = null;
        }
        foreach (var entry in fight.FirstFightEvents)
        {
            Land(entry.Time);
            if (entry.Time >= until) { stacks = 0; }
            if (entry.WeaponSlot != weapon) { continue; }
            if (entry.Kind == DummyEventKind.Shot)
            {
                if (stacks == 0) { last = 0; }
                (stacks, until) = (Math.Min(100, stacks + 1), entry.Time + 10);
            }
            else if (entry.Kind == DummyEventKind.ReloadCompleted && stacks > 0 && stacks != last)
            {
                last = stacks;
                reloads.Add(entry.Time);
                due = entry.Time + 0.6;
            }
        }
        Land(duration);
        var ticks = new List<(double, int)>();
        for (var index = 0; index < bleeds.Count; index++)
        {
            // The next one's reload takes it off, before its 10 s are up or not.
            var end = Math.Min(Math.Min(bleeds[index].At + 10, duration), index + 1 < reloads.Count ? reloads[index + 1] : double.PositiveInfinity);
            for (var tick = 0; bleeds[index].At + tick * 0.5 is var at && at < end - 1e-9; tick++) { ticks.Add((Math.Round(at, 6), bleeds[index].Stacks)); }
        }
        return (ticks, reloads);
    }

    private static DummyEvent[] PaymentTicks(DummyFightResult fight) => [.. fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.PlayerStatusTick)];

    private static void PaymentMatches(DummyFightResult fight, double duration, string weapon = "")
    {
        var (expected, _) = PaymentReplay(fight, duration, weapon);
        var seen = PaymentTicks(fight);
        Assert.Equal(expected.Select(tick => tick.At), seen.Select(tick => Math.Round(tick.Time, 6)));
        var one = seen[0].Damage / expected[0].Stacks;
        Assert.All(seen.Zip(expected), pair => Assert.Equal(pair.Second.Stacks * one, pair.First.Damage, 4));
        Assert.Equal(seen.Sum(tick => tick.Damage), fight.Incoming!.StatusDamageTaken!.Value, 3);
    }

    [Fact]
    public void AReloadWithStacksPutsABleedOnThePlayer()
    {
        var (fight, plain) = (PaymentFight(PaymentRow, "6"), PaymentFight(null, "6"));
        PaymentMatches(fight, 60);
        // From 30 stacks and the hits before it goes on, up to 100, and the second reload at 100 puts on none.
        var (ticks, reloads) = PaymentReplay(fight, 60);
        Assert.Equal([39, 69, 99, 100], ticks.Select(tick => tick.Stacks).Distinct());
        Assert.True(fight.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.ReloadCompleted) > reloads.Count);
        // The last runs its whole 10 s: 20 ticks, half the maximum armor in all.
        Assert.Equal(20, ticks.Count(tick => tick.Stacks == 100));
        var stats = BuildResolver.Resolve(Adr80Pack(), PaymentBuildForArmor(), Empty80.Add(GamePack.WeaponSlotSelector, "primary_weapon")).Calculation.Stats;
        Assert.Equal(stats["character_armor"] / 2, PaymentTicks(fight).TakeLast(20).Sum(tick => tick.Damage), 1);
        Assert.InRange(fight.Incoming!.PlayerStatusUptime!["bleeding"].Seconds, 10, 30);
        // Its fire is the same, and so are the enemy's hits.
        Assert.Equal(plain.TotalDps!.Mean, fight.TotalDps!.Mean);
        Assert.Equal(plain.Incoming!.DamageTaken + fight.Incoming.StatusDamageTaken!.Value, fight.Incoming.DamageTaken, 2);
        Assert.Contains(fight.Limitations, note => note.StartsWith("Payment in Kind puts bleeding on you 0.6 s after its weapon finishes a reload, for 10 s: 0.025% of your maximum armor a stack you have then, at once and every 0.5 s", StringComparison.Ordinal));
        Assert.DoesNotContain(plain.Limitations, note => note.StartsWith("Payment in Kind puts", StringComparison.Ordinal));
    }

    private static BuildSnapshot PaymentBuildForArmor()
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_backfire").WithTalentSelection("primary_weapon", "talent", PaymentTalent);
        foreach (var (slot, item) in new[] { ("backpack", "backpack"), ("chest", "chest"), ("gloves", "gloves"), ("holster", "holster"), ("knees", "kneepads"), ("mask", "mask") })
        { build = build.WithEquipment(slot, $"{slot}_gila_guard_{item}").WithAttributeRoll(slot, "core_1", new AttributeRoll("armor_gear_core", 170000)); }
        return build;
    }

    [Fact]
    public void OnlyItsOwnWeaponsReloadBringsIt()
    {
        var fight = PaymentFight(PaymentRow, "6", rotated: true, duration: 90);
        PaymentMatches(fight, 90, "secondary_weapon");
        Assert.Contains(fight.FirstFightEvents, entry => entry.Kind == DummyEventKind.ReloadCompleted && entry.WeaponSlot == "primary_weapon");
    }

    [Fact]
    public void AReloadWithNoStacksPutsNoneOn()
    {
        var fight = PaymentFight(PaymentRow, "6", hits: "0");
        Assert.Contains(fight.FirstFightEvents, entry => entry.Kind == DummyEventKind.ReloadCompleted);
        Assert.Empty(PaymentTicks(fight));
        Assert.Equal((0, 0), (fight.Incoming!.StatusDamageTaken, fight.Incoming.PlayerStatusUptime!.Values.Sum(status => status.Seconds)));
    }

    [Fact]
    public void VigilanceHearsItsTicksAsDamageTaken()
    {
        // No enemy hit lands. Each tick keeps Vigilance off for 4 s from then (R279).
        var row = PaymentRow with { Share = 0.0001 };
        var fight = PaymentFight(row, "6", enemyHits: "0", backpackTalent: "gear_talent_vigilance");
        var (off, until) = (0d, 0d);
        foreach (var tick in PaymentTicks(fight))
        {
            off += Math.Min(60, tick.Time + 4) - Math.Clamp(until, tick.Time, 60);
            until = Math.Min(60, tick.Time + 4);
        }
        Assert.InRange(off, 14, 50);
        Assert.Equal(60 - off, fight.TimedTriggerUptime["vigilance_active"].Seconds, 6);
        Assert.Contains(fight.Limitations, note => note.EndsWith("Talents that count hits taken leave its ticks out, but Vigilance takes them for damage taken. It can down you", StringComparison.Ordinal));
        Assert.Equal(60, PaymentFight(null, "6", enemyHits: "0", backpackTalent: "gear_talent_vigilance").TimedTriggerUptime["vigilance_active"].Seconds, 6);
    }

    [Fact]
    public void TalentsCountingDamageTakenLeaveItsTicksOut()
    {
        // Vicious Cycle's and Rebalance's scripts leave out damage you deal yourself.
        BuildSnapshot Catharsis(BuildSnapshot build) => build.WithEquipment("mask", "mask_catharsis").WithTalentSelection("mask", "talent", "gear_talent_vicious_cycle");
        BuildSnapshot Rebalance(BuildSnapshot build) => build.WithEquipment("backpack", "backpack_harrier_pride").WithTalentSelection("backpack", "talent", "gear_talent_rebalance");
        foreach (var (edit, key) in new (Func<BuildSnapshot, BuildSnapshot>, string)[] { (Catharsis, "vicious_cycle_stacks"), (Rebalance, "rebalance_blue_stacks") })
        {
            var bled = PaymentFight(PaymentRow, "6", enemyHits: "0", edit: edit);
            Assert.True(bled.Incoming!.StatusDamageTaken > 0);
            Assert.Equal(0, bled.TimedTriggerUptime[key].Seconds);
            Assert.Contains(bled.Limitations, note => note.EndsWith("Talents that count hits taken leave its ticks out. It can down you", StringComparison.Ordinal));
            Assert.True(PaymentFight(PaymentRow, "6", enemyHits: "30", edit: edit).TimedTriggerUptime[key].Seconds > 0);
        }
    }

    [Fact]
    public void DamageYouDealYourselfReachesOnlyLockoutRules()
    {
        var rules = new[] { "lockout", "stacks", "buff", "ready" }.Select(kind => new SimTriggerDefinition { Talent = kind, Key = kind, On = "damaged", Kind = kind, Duration = 4, Max = kind == "stacks" ? 5 : 0 });
        foreach (var rule in rules)
        {
            var state = new TimedBuffState([rule]);
            var before = state.Context(Empty80, 1).GetValueOrDefault(rule.Key);
            state.Fire(TimedBuffState.OwnDamage, 1);
            Assert.Equal(rule.Kind == "lockout", before != state.Context(Empty80, 1).GetValueOrDefault(rule.Key));
            state.Fire("damaged", 1);
            Assert.NotEqual(before, state.Context(Empty80, 1).GetValueOrDefault(rule.Key));
        }
    }

    [Fact]
    public void NothingLowersItOrGivesItBack()
    {
        // Quantum's cut takes from enemies' hits, never from the bleed.
        var plain = PaymentFight(PaymentRow, "6", enemyHits: "20");
        var quantum = PaymentFight(PaymentRow, "6", enemyHits: "20", edit: build => WithAugment(build, "augment_quantum", "mask", "chest", "gloves", "holster", "knees", "backpack"));
        Assert.True(quantum.Incoming!.DamageTaken < plain.Incoming!.DamageTaken);
        Assert.Equal(PaymentTicks(plain).Select(tick => tick.Damage), PaymentTicks(quantum).Select(tick => tick.Damage));
        // With no hit landing, Makeshift Repairs has nothing to give back: the repairs are the armor regeneration alone.
        var bled = Adr80Pack(bleed: PaymentRow);
        var idle = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(bled.Pack with
        {
            Stats = [.. bled.Pack.Stats.Select(stat => stat.ID == "makeshift_repairs_share" ? stat with { Max = 0 } : stat)]
        }).Compiled);
        double Repaired(CompiledPackExpressions pack, string hits) => PaymentFight(PaymentRow, "6", enemyHits: hits, edit: WithFoundry, on: pack).Incoming!.ArmorRepaired;
        Assert.Equal(Repaired(idle, "0"), Repaired(bled, "0"), 6);
        Assert.True(Repaired(bled, "10") > Repaired(idle, "10"));
        // Nor does Tenacity hold it back, on a build with both.
        var pack = Adr80Pack(bleed: PaymentRow).Pack;
        var both = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with { Simulation = pack.Simulation with { DamageDelays = [TenacityRow with { Talent = "gear_talent_vigilance" }] } }).Compiled);
        var held = PaymentFight(PaymentRow, "1", enemyHits: "0", backpackTalent: "gear_talent_vigilance", on: both);
        Assert.NotEmpty(PaymentTicks(held));
        Assert.Equal(0, held.Incoming!.Delayed!.Held);
    }

    private static BuildSnapshot WithFoundry(BuildSnapshot build) => build.WithEquipment("mask", "mask_foundry_bulwark_mask").WithEquipment("gloves", "gloves_foundry_bulwark_gloves")
        .WithEquipment("holster", "holster_foundry_bulwark_holster").WithEquipment("knees", "knees_foundry_bulwark_kneepads");

    [Fact]
    public void ItsTickReleasesASkillWaitingForLowArmor()
    {
        // The Restorer Hive waits for armor to repair, and nothing hits the player. It's used at the first tick, whether that comes while the
        // weapon fires (0.6 s after the reload) or during the next reload (2.5 s after), when no shot would bring it.
        double Wait(double delay)
        {
            var fight = PaymentFight(PaymentRow with { Delay = delay }, "6", enemyHits: "0", skill: "skill_restorer_hive");
            return fight.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.SkillRepair).Time - PaymentTicks(fight)[0].Time;
        }
        Assert.Equal(Wait(0.6), Wait(2.5), 6);
    }

    [Fact]
    public void ATalentReadingAStatusOnThePlayerGainsFromIt()
    {
        // Chemical Agent's Catalysis gains each second any status is on its wearer. Nothing hits this one.
        DummyFightResult Fight(SimSelfStatus? row) => PaymentFight(row, "6", enemyHits: "0", edit: build => build.WithEquipment("mask", "mask_catalyst").WithTalentSelection("mask", "talent", "gear_talent_chemical_agent"));
        Assert.Equal(0, Fight(null).TimedTriggerUptime["catalysis_stacks"].Seconds);
        Assert.InRange(Fight(PaymentRow).TimedTriggerUptime["catalysis_stacks"].Seconds, 5, 60);
    }

    // The stacks come from the reload's end alone, one each, so there is none before the first.
    private static CompiledPackExpressions StackOnReloadPack(double seconds)
    {
        var pack = Adr80Pack(bleed: PaymentRow).Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Key == PaymentKey ? rule with { On = "reload_end", Duration = seconds } : rule)] }
        }).Compiled);
    }

    [Fact]
    public void TheReloadsOwnEventsComeFirst()
    {
        // The first reload finds the stack its own end gave, so its bleed is on its way, for that stack.
        var fight = PaymentFight(null, "6", enemyHits: "0", on: StackOnReloadPack(10));
        var reload = fight.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.ReloadCompleted).Time;
        Assert.Equal(reload + 0.6, PaymentTicks(fight)[0].Time, 6);
        Assert.Equal(PaymentTicks(PaymentFight(PaymentRow, "6", enemyHits: "0"))[0].Damage / 39, PaymentTicks(fight)[0].Damage, 4);
    }

    [Fact]
    public void NoneGoesOnOnceTheStacksHaveRunOut()
    {
        // The stack is gone 0.3 s after the reload, before the bleed is due.
        var fight = PaymentFight(null, "6", enemyHits: "0", on: StackOnReloadPack(0.3));
        Assert.True(fight.TimedTriggerUptime[PaymentKey].Seconds > 0);
        Assert.Empty(PaymentTicks(fight));
        Assert.False(fight.Incoming!.PlayerStatusUptime!.ContainsKey("bleeding"));
    }

    [Fact]
    public void EveryFightStartsWithoutIt()
    {
        var (one, three) = (PaymentFight(PaymentRow, "6", enemyHits: "0").Incoming!, PaymentFight(PaymentRow, "6", enemyHits: "0", iterations: 3).Incoming!);
        Assert.Equal(one.StatusDamageTaken!.Value, three.StatusDamageTaken!.Value, 3);
        Assert.Equal(one.PlayerStatusUptime!["bleeding"].Seconds, three.PlayerStatusUptime!["bleeding"].Seconds, 6);
    }

    [Fact]
    public void AReloadTakesAnEnemysBleedOffFirst()
    {
        // The shotgun Rusher's hits bleed the player. Between a reload and the talent's own bleed, only a new hit brings one, and then until the
        // talent's ends no tick is the enemy's.
        var fight = PaymentFight(PaymentRow, "5", enemyHits: "100");
        var (own, _) = PaymentReplay(fight, 60);
        Assert.NotEmpty(own);
        var max = BuildResolver.Resolve(Adr80Pack(), PaymentBuildForArmor(), Empty80.Add(GamePack.WeaponSlotSelector, "primary_weapon")).Calculation.Stats["character_armor"];
        var down = fight.Incoming!.TimeToDown?.Mean ?? 60;
        var ticks = PaymentTicks(fight);
        foreach (var bleed in own.Where(tick => tick.At < down))
        { Assert.Contains(ticks, tick => Math.Abs(tick.Time - bleed.At) < 1e-6 && (Math.Abs(tick.Damage - bleed.Stacks * 0.00025 * max) < 1 || tick.Time >= down - 1e-6)); }
        var first = own[0].At;
        var others = ticks.Where(tick => tick.Time < first).ToArray();
        Assert.NotEmpty(others);
        Assert.Equal(own.Count(tick => tick.At < Math.Min(down, first + 10)), ticks.Count(tick => tick.Time >= first && tick.Time < Math.Min(down, first + 10)));
    }

    [Fact]
    public void ItCanDownThePlayer()
    {
        var fight = PaymentFight(PaymentRow with { Share = 0.01 }, "6", enemyHits: "0");
        Assert.Equal(1, fight.Incoming!.DownedFraction);
        Assert.Equal(PaymentTicks(fight)[^1].Time, fight.Incoming.TimeToDown!.Mean, 6);
    }

    [Fact]
    public void ADownDropsTheOneOnItsWay()
    {
        // The last reload's is still on its way when the player goes down, and the Reviver Hive brings them back before it was due.
        var fight = PaymentFight(PaymentRow with { Delay = 7 }, "4", enemyHits: "100", skill: "skill_reviver_hive", duration: 60);
        double[] Times(DummyEventKind kind) => [.. fight.FirstFightEvents.Where(entry => entry.Kind == kind).Select(entry => entry.Time)];
        var (reloads, down, revived) = (Times(DummyEventKind.ReloadCompleted), Times(DummyEventKind.Downed)[0], Times(DummyEventKind.Revived)[0]);
        var (last, next) = (reloads.Last(at => at < down), reloads.First(at => at > down));
        Assert.True(PaymentReplay(fight, 60).Reloads.Contains(last) && revived < last + 7 && last + 7 < next, $"{string.Join(" ", reloads)}; {down}; {revived}");
        // Revived, the player can't be hurt for a while, but one from before would tick on after that. The next reload's isn't due until 7 s after it.
        Assert.DoesNotContain(PaymentTicks(fight), tick => tick.Time > down && tick.Time < next + 7);
        var state = new SelfStatusState(PaymentRow);
        Assert.True(state.Reloaded(PaymentKey, 30, 10));
        Assert.Equal(10.6, state.Due!.Value, 9);
        state.Stop();
        Assert.Null(state.Due);
    }

    [Fact]
    public void ItsMemoryOfTheStacksClearsOnceTheyRunOut()
    {
        var state = new SelfStatusState(PaymentRow);
        Assert.False(state.Reloaded("a", 0, 1));
        Assert.True(state.Reloaded("a", 100, 2));
        // It's sized by its own weapon's stacks as it goes on; the reload's 100 are what the next reload is held against.
        Assert.Equal(0.02, state.Land(key => key == "a" ? 80 : 0), 9);
        Assert.Null(state.Due);
        Assert.False(state.Reloaded("a", 100, 8));
        Assert.True(state.Reloaded("a", 40, 10));
        Assert.True(state.Reloaded("a", 100, 12));
        // The other weapon's copy has its own.
        Assert.True(state.Reloaded("b", 100, 13));
        state.RanOut("b");
        Assert.False(state.Reloaded("a", 100, 14));
        state.RanOut("a");
        Assert.True(state.Reloaded("a", 100, 30));
        // A reload that finds none clears it too.
        Assert.False(state.Reloaded("a", 0, 50));
        Assert.True(state.Reloaded("a", 100, 60));
    }

    [Fact]
    public void AnEnemysStatusOfTheKindNeitherExtendsNorStartsWhileItsOwnRuns()
    {
        var state = new PlayerStatusState();
        Assert.True(state.Apply("bleeding", 0, 5, 7, 0.5, tickOnApply: true));
        // The talent's takes its place at once, with its own amount and end.
        state.PutOwn("bleeding", 2, 10, 3, 0.5);
        Assert.Equal(2, state.NextTick);
        Assert.Equal(("bleeding", 3d, true), state.Take(2));
        Assert.False(state.Apply("bleeding", 11, 5, 7, 0.5, tickOnApply: true));
        Assert.True(state.IsOn("bleeding", 11.9));
        Assert.False(state.IsOn("bleeding", 12));
        Assert.True(state.Apply("bleeding", 12.5, 5, 7, 0.5, tickOnApply: true));
        Assert.Equal(("bleeding", 7d, false), state.Take(12.5));
        state.Remove("bleeding", 13);
        Assert.Null(state.NextTick);
        state.Close(60);
        Assert.Equal(12.5, state.Seconds["bleeding"], 9);
    }

    [Fact]
    public void ABleedPlaysOnlyInDrivenFightsUnderEnemyFire()
    {
        foreach (var fight in new[] { PaymentFight(PaymentRow, "6", incoming: false), PaymentFight(PaymentRow, "6", driven: false) })
        {
            Assert.Empty(PaymentTicks(fight));
            Assert.DoesNotContain(fight.Limitations, note => note.StartsWith("Payment in Kind puts", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TwoTalentsPuttingAStatusOnYouAreRefused()
    {
        var pack = Adr80Pack(bleed: PaymentRow).Pack;
        var both = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with { Simulation = pack.Simulation with { SelfStatuses = [PaymentRow, PaymentRow with { Talent = "gear_talent_vigilance" }] } }).Compiled);
        var refused = Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(both, PaymentBuildForArmor().WithTalentSelection("backpack", "talent", "gear_talent_vigilance"),
            Context.Add("enemy_target", "4").Add("enemy_difficulty", "1"),
            new() { Mode = SimulationMode.Random, DriveSimpleBuffs = true, IncludeIncoming = true }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("self-status-conflict", refused.Code);
    }
}
