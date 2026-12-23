using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string StrikerKey = "striker_stacks";
    private protected const string ThrottleKey = "tipping_scales_stacks";

    // The committed pack without the set rules a driven fight now has, as fights were before them.
    private protected static CompiledPackExpressions UndrivenSetsPack()
    {
        var committed = CommittedPack();
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(committed.Pack with
        {
            Simulation = committed.Pack.Simulation with
            { Triggers = [.. committed.Pack.Simulation.Triggers.Where(rule => rule.Key is not (StrikerKey or ThrottleKey) && rule.Talent is not ("gear_talent_symptom_aggravator" or "gear_talent_heartstopper" or "gear_talent_on_point"))] }
        }).Compiled);
    }
}

/// <summary>
/// ADR 0038: gear sets' stacks in fights, from R169's readings, on the committed rules: Striker's Gamble and Symptom Aggravator (R170),
/// Throttle Control (R171) and Heartstopper (R172).
/// </summary>
public sealed class SetStackTests : FightTests
{
    private const string StrikerSet = "gear_set_striker_s_battlegear";

    private static CompiledPackExpressions WithSetRule(SimTriggerDefinition rule)
    {
        var committed = CommittedPack();
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(committed.Pack with
        { Simulation = committed.Pack.Simulation with { Triggers = [.. committed.Pack.Simulation.Triggers.Where(entry => entry.Key != rule.Key), rule] } }).Compiled);
    }

    [Fact]
    public void TheCommittedStrikersRuleIsR169s()
    {
        var rule = Assert.Single(CommittedPack().Pack.Simulation.Triggers, entry => entry.Key == StrikerKey);
        Assert.Equal(("gear_talent_striker_s_gamble", "hit_pellet", "stacks", 100L, 1d), (rule.Talent, rule.On, rule.Kind, rule.Max, rule.LossEvery));
        Assert.Equal(new SimStackMax { Talent = "gear_talent_press_the_advantage", Max = 200 }, rule.MaxWith);
        Assert.Equal([(0, 1), (50, 2), (100, 3)], rule.Loss.Select(row => (row.Above, row.Amount)));
    }

    [Fact]
    public void SymptomAggravatorReadsTheTargetsStatuses()
    {
        // The user's setting no longer matters; without a status on the target there's no bonus, and with Trauma's there's some of it.
        var pack = CommittedPack();
        var rule = Assert.Single(pack.Pack.Simulation.Triggers, entry => entry.Talent == "gear_talent_symptom_aggravator");
        Assert.Equal(("target_status_affected", "status", "any", ""), (rule.Key, rule.Kind, rule.Status, rule.On));
        double Fight(CompiledPackExpressions fought, BuildSnapshot build, string setting) => DummyWeaponSimulator.RunAgainstTargets(fought, build,
            Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("target_status_affected", setting),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 5, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken).WeaponDps.Mean;
        var eclipse = WithTalent(pack.Pack, SetBuild(pack.Pack, "gear_set_eclipse_protocol", 6), "gear_talent_symptom_aggravator");
        var plain = Fight(UndrivenSetsPack(), eclipse, "false");
        Assert.Equal((plain, plain), (Fight(pack, eclipse, "false"), Fight(pack, eclipse, "true")));
        var trauma = WithTalent(pack.Pack, eclipse, "gear_talent_trauma");
        Assert.InRange(Fight(pack, trauma, "false"), Fight(UndrivenSetsPack(), trauma, "false") * 1.02, Fight(UndrivenSetsPack(), trauma, "true"));
        // With Pressure Point, whose row holds the same key, the fight is as it was before the rule.
        var both = WithTalent(pack.Pack, trauma, "weapon_talent_pressure_point");
        Assert.Equal(Fight(UndrivenSetsPack(), both, "false"), Fight(pack, both, "false"));
    }

    [Fact]
    public void SymptomAggravatorRaisesASkillDeployedOnAnAffectedTarget()
    {
        var pack = CommittedPack();
        var build = WithTalent(pack.Pack, WithTalent(pack.Pack, SetBuild(pack.Pack, "gear_set_eclipse_protocol", 6), "gear_talent_symptom_aggravator"), "gear_talent_trauma")
            .WithActiveSkillSelection("skill_slot_1", "skill_burn_sticky_bomb");
        // The skill's largest tick: used once the target has a status, with the rule, or as soon, with the rule taken off.
        double Tick(CompiledPackExpressions fought, SkillUseCondition use) => DummyWeaponSimulator.RunAgainstTargets(fought, build,
            Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = 40,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeSkills = true,
                IncludeIncoming = true,
                CaptureFirstFightEvents = true,
                SkillUse = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", use)
            }, cancellationToken: TestContext.Current.CancellationToken).FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.SkillTick).Max(entry => entry.Damage);
        Assert.Equal(1.3, Tick(pack, new() { When = SkillUseCondition.KeyOn, Key = "target_status_affected" }) / Tick(UndrivenSetsPack(), new() { When = SkillUseCondition.AfterSeconds, Seconds = 1 }), 9);
    }

    private static DummyFightResult StrikerFight(CompiledPackExpressions pack, BuildSnapshot build, int stacks = 0, RotationOptions? rotation = null, double duration = 60, int hits = 100) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("practical_hit_rate", $"{hits}").Add(StrikerKey, $"{stacks}"),
            new() { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, Rotation = rotation, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);

    // The mean stacks by a count kept apart from the engine: +1 a shot that landed (one bullet a shot), and at every whole second 1, 2 or 3 off by the count then.
    private static double Replayed(DummyFightResult fight, int cap)
    {
        Assert.False(fight.TraceTruncated);
        var gains = new Queue<double>(fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot && entry.Damage > 0).Select(entry => entry.Time));
        double area = 0, at = 0;
        var count = 0;
        for (var tick = 1; tick <= fight.Duration; tick++)
        {
            while (gains.TryPeek(out var gain) && gain < tick)
            {
                area += count * (gain - at);
                (count, at) = (Math.Min(cap, count + 1), gains.Dequeue());
            }
            area += count * (tick - at);
            (count, at) = (Math.Max(0, count - (count > 100 ? 3 : count > 50 ? 2 : 1)), tick);
        }
        return area / fight.Duration;
    }

    [Fact]
    public void StrikersStacksComeFromHitsAndGoByTheSecond()
    {
        var pack = CommittedPack();
        var striker = SetBuild(pack.Pack, StrikerSet, 4);
        var press = WithTalent(pack.Pack, SetBuild(pack.Pack, StrikerSet, 6), "gear_talent_press_the_advantage");
        foreach (var (build, cap, rotation) in new (BuildSnapshot, int, RotationOptions?)[] { (striker, 100, null), (press, 200, null),
            (striker.WithEquipment("sidearm", "sidearm_d50"), 100, new("sidearm")) })
        {
            var fight = StrikerFight(pack, build, rotation: rotation, duration: cap == 200 ? 200 : 60);
            var mean = Assert.Contains(StrikerKey, fight.TimedTriggerUptime).MeanStacks!.Value;
            Assert.Equal(Replayed(fight, cap), mean, 6);
            Assert.True(cap == 100 || mean > 100, $"{mean}");
        }
        // A shotgun's pellets each add one: far more stacks than its shots alone could hold.
        var shotgun = StrikerFight(pack, SetBuild(pack.Pack, StrikerSet, 4, pack.Pack.Items.First(item => item.Slot == "primary_weapon" && item.Tags.Contains("weapon_type_shotgun")).ID));
        Assert.True(shotgun.TimedTriggerUptime[StrikerKey].MeanStacks > 2 * Replayed(shotgun, 100));
    }

    // The mean stacks by a count kept apart from the engine, on the fight's shots, missed or not. A gap of a second, or of a
    // slower weapon's fire interval, within rounding is one.
    private static double ReplayedFiring(DummyFightResult fight, int cap, Func<string, double>? interval = null)
    {
        Assert.False(fight.TraceTruncated);
        var shots = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot).ToArray();
        double Gap(DummyEvent shot) => Math.Max(1, interval?.Invoke(shot.WeaponSlot) ?? 1);
        double area = 0;
        var count = 0;
        void Pass(double from, double to, double gap)
        {
            // From one shot to the next (or the end): the loss comes at the gap after it, and each second on.
            for (var lost = from + gap; lost < to - 1e-9; lost++)
            {
                area += count * (lost - from);
                (from, count) = (lost, Math.Max(0, count - 4));
            }
            area += count * (to - from);
        }
        var first = double.NaN;
        var given = 0;
        for (var index = 0; index < shots.Length; index++)
        {
            if (index > 0) { Pass(shots[index - 1].Time, shots[index].Time, Gap(shots[index - 1])); }
            if (index == 0 || shots[index].Time - shots[index - 1].Time > Gap(shots[index - 1]) + 1e-9) { (first, given) = (shots[index].Time, 0); }
            while (first + given <= shots[index].Time + 1e-9)
            {
                count = Math.Min(cap, count + 5);
                given++;
            }
        }
        Pass(shots[^1].Time, fight.Duration, Gap(shots[^1]));
        return area / fight.Duration;
    }

    [Fact]
    public void TheCommittedThrottleControlRuleIsR169sWithBuild6644249sLoss()
    {
        // R169's shape; build 6644249 loses 4 stacks a second (6 before).
        var rule = Assert.Single(CommittedPack().Pack.Simulation.Triggers, entry => entry.Key == ThrottleKey);
        Assert.Equal(("gear_talent_throttle_control", "shot", "stacks", 50L, 5L, 1d, 1d), (rule.Talent, rule.On, rule.Kind, rule.Max, rule.Gain, rule.FiringEvery, rule.LossEvery));
        Assert.Equal(new SimStackMax { Talent = "gear_talent_sustainability", Max = 75 }, rule.MaxWith);
        Assert.Equal([(0, 4)], rule.Loss.Select(row => (row.Above, row.Amount)));
    }

    [Fact]
    public void ThrottleControlsStacksComeFromTimeFiringAndGoAfterIt()
    {
        var pack = CommittedPack();
        var tipping = SetBuild(pack.Pack, "gear_set_tipping_scales", 4);
        var chest = WithTalent(pack.Pack, SetBuild(pack.Pack, "gear_set_tipping_scales", 6), "gear_talent_sustainability");
        // One weapon fires once a second, so each shot comes just as a loss would. With half the shots missing the stacks come alike.
        var slow = SetBuild(pack.Pack, "gear_set_tipping_scales", 4, "primary_weapon_srs_a1");
        foreach (var (build, cap, rotation, hits) in new (BuildSnapshot, int, RotationOptions?, int)[] { (tipping, 50, null, 100), (tipping, 50, null, 50), (chest, 75, null, 100), (slow, 50, null, 100),
            (tipping.WithEquipment("sidearm", "sidearm_d50"), 50, new("sidearm"), 100) })
        {
            var fight = StrikerFight(pack, build, rotation: rotation, duration: 120, hits: hits);
            Assert.Equal(ReplayedFiring(fight, cap), Assert.Contains(ThrottleKey, fight.TimedTriggerUptime).MeanStacks!.Value, 6);
            Assert.DoesNotContain(fight.Limitations, note => note.StartsWith(SetNote, StringComparison.Ordinal));
        }
        // A weapon under 60 RPM: its shots are further apart than a second, and one stretch all the same (the owner's call). It holds stacks.
        var bolt = SetBuild(pack.Pack, "gear_set_tipping_scales", 4, "primary_weapon_m700_tactical");
        var slower = StrikerFight(pack, bolt, duration: 120);
        var times = slower.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot).Select(entry => entry.Time).ToArray();
        var interval = times.Zip(times.Skip(1), (first, second) => second - first).Min();
        Assert.Equal(60.0 / 55, interval, 6);
        var held = slower.TimedTriggerUptime[ThrottleKey].MeanStacks!.Value;
        Assert.Equal(ReplayedFiring(slower, 50, _ => interval), held, 6);
        // With build 6644249's loss of 4 a second (40.856 with 6).
        Assert.Equal(44.175, held, 3);
        // In a rotation the interval is the weapon's that fired.
        var rotated = StrikerFight(pack, bolt.WithEquipment("sidearm", "sidearm_d50"), rotation: new("sidearm"), duration: 120);
        Assert.Contains(rotated.FirstFightEvents, entry => entry.Kind == DummyEventKind.Shot && entry.WeaponSlot == "sidearm");
        Assert.Equal(ReplayedFiring(rotated, 50, slot => slot == "primary_weapon" ? interval : 0), rotated.TimedTriggerUptime[ThrottleKey].MeanStacks!.Value, 6);
        // The bonuses show: more than none, and no more than all 50.
        DummyFightResult Still(int stacks) => DummyWeaponSimulator.RunAgainstTargets(UndrivenSetsPack(), tipping, Context.Add("enemy_target", "1").Add("enemy_difficulty", "1")
            .Add("practical_hit_rate", "100").Add(ThrottleKey, $"{stacks}"), new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 20, Seed = 1, DriveSimpleBuffs = true },
            cancellationToken: TestContext.Current.CancellationToken);
        var driven = DummyWeaponSimulator.RunAgainstTargets(pack, tipping, Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("practical_hit_rate", "100"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 20, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.InRange(driven.WeaponDps.Mean, Still(0).WeaponDps.Mean * 1.02, Still(50).WeaponDps.Mean);
        // A shot just as a loss would come reads every stack, so a loss a hair later changes nothing.
        DummyFightResult Slow(double every) => StrikerFight(WithSetRule(pack.Pack.Simulation.Triggers.Single(rule => rule.Key == ThrottleKey) with { LossEvery = every }), slow, duration: 120);
        Assert.Equal(Slow(1.000001).WeaponDps.Mean, Slow(1).WeaponDps.Mean, 9);
    }

    private const string HeartKey = "heartbreaker_stacks";

    private static DummyFightResult HeartFight(CompiledPackExpressions pack, BuildSnapshot build, int heads, bool pulsed = false, double duration = 60, int enemyHits = -1, bool skills = false, string target = "6") =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, (enemyHits < 0 ? Context : Context.Add("enemy_hit_rate", $"{enemyHits}")).Add("enemy_target", target).Add("enemy_difficulty", "1").Add("practical_hit_rate", "100")
            .Add("practical_headshot_share", $"{heads}").Add("target_pulsed", pulsed ? "true" : "false"), new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = enemyHits >= 0,
                IncludeSkills = skills,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);

    // Stacks by a count kept apart from the engine, with every shot a headshot: a shot gains where an earlier one pulsed its target in the
    // last 5 s, and 1 goes at every whole second (build 6644249; 2 before). Yields each change: its time and the count after it.
    private static List<(double Time, int Count)> ReplayedHeart(DummyFightResult fight, int cap)
    {
        var changes = new List<(double, int)>();
        var (count, tick, pulsed) = (0, 1, double.NegativeInfinity);
        void To(double time)
        {
            for (; tick <= time; tick++)
            {
                if (count > 0) { changes.Add((tick, count = Math.Max(0, count - 1))); }
            }
        }
        foreach (var entry in fight.FirstFightEvents.Where(entry => entry.Kind is DummyEventKind.Shot or DummyEventKind.TargetArrived))
        {
            To(entry.Time);
            if (entry.Kind == DummyEventKind.TargetArrived) { pulsed = double.NegativeInfinity; continue; }
            if (entry.Time < pulsed && count < cap) { changes.Add((entry.Time, ++count)); }
            pulsed = entry.Time + 5;
        }
        To(fight.Duration);
        return changes;
    }

    [Fact]
    public void TheCommittedHeartstopperRulesAreR169sWithBuild6644249sLoss()
    {
        // R169's shape; build 6644249 loses 1 stack a second (2 before), and a stack comes with each pellet (scorpio-eagle.candidate.1).
        var rules = CommittedPack().Pack.Simulation.Triggers.Where(rule => rule.Talent == "gear_talent_heartstopper").ToDictionary(rule => rule.Kind);
        Assert.Equal(["buff", "stacks"], rules.Keys.Order());
        Assert.Equal(("target_pulsed", "headshot", 5d, "target_death"), (rules["buff"].Key, rules["buff"].On, rules["buff"].Duration, rules["buff"].ResetOn));
        var stacks = rules["stacks"];
        Assert.Equal((HeartKey, "hit_pellet", 50L, "target_pulsed", 1d), (stacks.Key, stacks.On, stacks.Max, stacks.WhileKey, stacks.LossEvery));
        Assert.Equal(new SimStackMax { Talent = "gear_talent_max_bpm", Max = 100 }, stacks.MaxWith);
        Assert.Equal([(0, 1)], stacks.Loss.Select(row => (row.Above, row.Amount)));
        // The Achilles Pulse's zones hold the same key.
        Assert.Contains(CommittedPack().Pack.Simulation.Skills, rule => rule.Zones?.Key == "target_pulsed");
    }

    [Fact]
    public void HeartstoppersStacksComeFromHitsOnAPulsedEnemy()
    {
        var pack = CommittedPack();
        var heart = SetBuild(pack.Pack, "gear_set_heartbreaker", 4);
        var chest = WithTalent(pack.Pack, SetBuild(pack.Pack, "gear_set_heartbreaker", 6), "gear_talent_max_bpm");
        foreach (var (build, cap, target) in new[] { (heart, 50, "6"), (chest, 100, "6"), (heart, 50, "3") })
        {
            var fight = HeartFight(pack, build, 100, target: target);
            Assert.False(fight.TraceTruncated);
            double area = 0;
            var (at, count) = (0d, 0);
            foreach (var change in ReplayedHeart(fight, cap)) { (area, at, count) = (area + count * (change.Time - at), change.Time, change.Count); }
            Assert.Equal((area + count * (fight.Duration - at)) / fight.Duration, Assert.Contains(HeartKey, fight.TimedTriggerUptime).MeanStacks!.Value, 6);
            Assert.DoesNotContain(fight.Limitations, note => note.StartsWith(SetNote, StringComparison.Ordinal));
        }
        // No headshot, no pulse and no stacks; the user's pulse (an ally's) opens no gain either.
        Assert.Equal(0, HeartFight(pack, heart, 0).TimedTriggerUptime[HeartKey].MeanStacks);
        Assert.Equal(0, HeartFight(pack, heart, 0, pulsed: true).TimedTriggerUptime[HeartKey].MeanStacks);
        // It does keep the enemy pulsed for what reads the pulse, such as Spotter.
        var spotter = WithTalent(pack.Pack, SetBuild(pack.Pack, "gear_set_heartbreaker", 6), "gear_talent_spotter");
        Assert.Equal(1.15, HeartFight(pack, spotter, 0, pulsed: true).WeaponDps.Mean / HeartFight(pack, spotter, 0).WeaponDps.Mean, 2);
        Assert.True(HeartFight(pack, heart, 100).WeaponDps.Mean > HeartFight(UndrivenSetsPack(), heart, 100).WeaponDps.Mean * 1.2);
    }

    [Fact]
    public void AnAchillesPulseOpensHeartstoppersGain()
    {
        // The player's own mark pulses its enemy with no headshot at all, for as long as it lasts; both hold one key.
        var pack = CommittedPack();
        var heart = SetBuild(pack.Pack, "gear_set_heartbreaker", 4).WithActiveSkillSelection("skill_slot_1", "skill_achilles_pulse");
        Assert.True(HeartFight(pack, heart, 0, enemyHits: 0, skills: true).TimedTriggerUptime[HeartKey].MeanStacks > 1);
        Assert.Equal(0, HeartFight(pack, heart, 0, enemyHits: 0).TimedTriggerUptime[HeartKey].MeanStacks);
        Assert.True(HeartFight(pack, heart, 100, enemyHits: 0, skills: true).TimedTriggerUptime[HeartKey].MeanStacks > 10);
        // Beside it the user's pulse still opens no gain: the same stacks as without it. The result says it was set on.
        var allied = HeartFight(pack, heart, 0, pulsed: true, enemyHits: 0, skills: true, duration: 8);
        Assert.Equal(HeartFight(pack, heart, 0, enemyHits: 0, skills: true, duration: 8).TimedTriggerUptime[HeartKey].MeanStacks, allied.TimedTriggerUptime[HeartKey].MeanStacks);
        Assert.Contains(allied.Limitations, note => note.StartsWith("Target is pulsed is set on,", StringComparison.Ordinal));
        Assert.DoesNotContain(HeartFight(pack, heart, 0, enemyHits: 0, skills: true).Limitations, note => note.Contains("is set on, so it holds", StringComparison.Ordinal));
        // Every hit of the mark's time gains, the killing one too: a gain is a rise of bonus armor.
        var kill = HeartFight(pack, heart, 0, enemyHits: 0, skills: true, target: "1", duration: 5);
        var died = kill.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.Kill).Time;
        Assert.Contains(kill.FirstFightEvents, entry => entry.Kind == DummyEventKind.BonusArmorGranted && entry.Time == died);
    }

    [Fact]
    public void HeartstoppersBonusArmorGoesByTheStack()
    {
        // Under fire: each gain adds its share of max armor, each lost stack takes its own from what's left, and hits spend it before armor.
        // Replayed on the fight's hits and the stacks' changes, the armor breaks when the fight's does.
        var pack = CommittedPack();
        var fight = HeartFight(pack, SetBuild(pack.Pack, "gear_set_heartbreaker", 4), 100, enemyHits: 60, duration: 120);
        var granted = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.BonusArmorGranted).ToArray();
        Assert.NotEmpty(granted);
        var share = granted[0].Damage;
        var broken = fight.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.ArmorBreak).Time;
        double? Broken(bool shares)
        {
            // A stack is 1.25% of max armor (build 6644249; 1% before).
            double bonus = 0, armor = share / 0.0125;
            var steps = ReplayedHeart(fight, 50).Select(change => (change.Time, Count: (int?)change.Count, Damage: 0d))
                .Concat(fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyHit).Select(entry => (entry.Time, Count: (int?)null, entry.Damage))).OrderBy(step => step.Time);
            var count = 0;
            foreach (var step in steps)
            {
                if (step.Count is { } next)
                {
                    bonus = next > count ? bonus + (next - count) * share : shares ? Math.Max(0, bonus - (count - next) * share) : Math.Min(bonus, next * share);
                    count = next;
                    continue;
                }
                var absorbed = Math.Min(bonus, step.Damage);
                bonus -= absorbed;
                armor -= step.Damage - absorbed;
                if (armor <= 1e-6) { return step.Time; }
            }
            return null;
        }
        Assert.Equal(broken, Broken(shares: true));
        Assert.NotEqual(broken, Broken(shares: false));
    }

    [Fact]
    public void OtherFightsKeepTheirBonusArmorsFalls()
    {
        // Stacks with a time of their own, not lost by the second, that carry bonus armor fall by ADR 0020: what's left stays up to the new
        // amount. Under fire the player lasts 128.1 enemy shots on average, where 109.05 if each fall took its share.
        var pack = CommittedPack();
        CompiledPackExpressions Stacks(bool losing) => Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        {
            Sets = [.. pack.Pack.Sets.Select(set => set.ID != StrikerSet ? set : set with
            {
                Bonuses = [.. set.Bonuses.Select(bonus => bonus.Pieces != 4 ? bonus : bonus with
                { Modifiers = [new() { Stat = "bonus_armor_percent", Op = ModifierOps.Flat, Value = new($"0.01 * context_value('{StrikerKey}')") }] })]
            })],
            Simulation = pack.Pack.Simulation with
            {
                Triggers = [.. pack.Pack.Simulation.Triggers.Where(entry => entry.Key != StrikerKey),
                    new() { Talent = "gear_talent_striker_s_gamble", Key = StrikerKey, On = "hit", Kind = "stacks", Max = 100, Duration = 2 },
                    // Another losing rule, with no bonus armor of its own.
                    .. losing ? pack.Pack.Simulation.Triggers.Where(entry => entry.Key == StrikerKey).Select(entry => entry with { Key = ThrottleKey, Max = 50, MaxWith = null }) : []]
            }
        }).Compiled);
        var build = SetBuild(pack.Pack, StrikerSet, 4);
        DummyFightResult Fight(bool losing) => DummyWeaponSimulator.RunAgainstTargets(Stacks(losing), build,
            Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("practical_hit_rate", "60").Add("enemy_hit_rate", "40"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 20, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(128.1, Fight(false).Incoming!.Attempts, 9);
        Assert.Equal(Fight(false).Incoming!.Attempts, Fight(true).Incoming!.Attempts);
    }

    [Fact]
    public void AFightIsCheckedAtTheCapItsBuildCanReach()
    {
        // A set bonus that changed the shield only above 100 stacks would refuse a fight with a shield, but only one that can pass 100.
        var striker = CommittedPack();
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(striker.Pack with
        {
            Sets = [.. striker.Pack.Sets.Select(set => set.ID != StrikerSet ? set : set with
            {
                Bonuses = [.. set.Bonuses.Select(bonus => bonus.Pieces != 4 ? bonus : bonus with
                { Modifiers = bonus.Modifiers.Add(new() { Stat = "shield_health", Op = ModifierOps.Flat, Value = new($"max(0, context_value('{StrikerKey}') - 100)") }) })]
            })]
        }).Compiled);
        var context = Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0");
        var shielded = SetBuild(pack.Pack, StrikerSet, 4).WithActiveSkillSelection("skill_slot_1", "skill_striker_shield");
        void Fight(BuildSnapshot build) => DummyWeaponSimulator.RunAgainstTargets(pack, build, context, new()
        {
            Duration = 3,
            Mode = SimulationMode.Random,
            Iterations = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = true,
            IncludeShield = true
        }, cancellationToken: TestContext.Current.CancellationToken);
        Fight(shielded);
        Assert.Equal("shield-state-unsupported", Assert.Throws<SimulationException>(() => Fight(WithTalent(pack.Pack, shielded, "gear_talent_press_the_advantage"))).Code);
    }

    [Fact]
    public void DrivenStrikersStacksReplaceTheSetting()
    {
        var pack = CommittedPack();
        var striker = SetBuild(pack.Pack, StrikerSet, 4);
        var driven = StrikerFight(pack, striker);
        // The user's stacks don't matter, the damage lies between none and a full 100, and the set's setting is no longer named as left alone.
        Assert.Equal(driven.WeaponDps.Mean, StrikerFight(pack, striker, stacks: 100).WeaponDps.Mean);
        Assert.InRange(driven.WeaponDps.Mean, StrikerFight(UndrivenSetsPack(), striker).WeaponDps.Mean * 1.1, StrikerFight(UndrivenSetsPack(), striker, stacks: 100).WeaponDps.Mean);
        Assert.DoesNotContain(driven.Limitations, note => note.StartsWith(SetNote, StringComparison.Ordinal));
        // Three pieces give no bonus, so nothing drives the key and no hit gains.
        Assert.DoesNotContain(StrikerKey, StrikerFight(pack, SetBuild(pack.Pack, StrikerSet, 3)).TimedTriggerUptime.Keys);
    }
}
