using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Random whole builds in random fights, on the committed pack: whatever the build and options, a fight gives a sane result or refuses,
/// and never ends with any other error. Each case is its seed's alone, so a failure names the seed to run again. RANDOM_SWEEP_FROM and
/// RANDOM_SWEEP_COUNT choose other seeds, for a longer sweep.
/// </summary>
public sealed class RandomBuildSweepTests : FightTests
{
    private static DummyFightOptions RandomOptions(GamePack game, BuildSnapshot build, RandomBuilds.Draw draw, int seed)
    {
        var driven = draw.Chance(0.85);
        var skills = draw.Chance(0.75);
        var fire = draw.Chance(0.65) || driven && skills;
        var several = fire && driven && draw.Chance(0.4);
        var cover = driven ? draw.Whole(0, 4) : 3;
        var second = draw.Of("secondary_weapon", "secondary_weapon", "sidearm");
        var options = new DummyFightOptions
        {
            Duration = draw.Chance(0.5) ? Math.Round(0.5 + draw.Fraction() * 40, 2) : draw.Of(20.0, 45, 90),
            Iterations = draw.Of(1, 3),
            Seed = (ulong)seed,
            Mode = driven || fire || draw.Chance(0.5) ? SimulationMode.Random : SimulationMode.Average,
            CaptureFirstFightEvents = draw.Chance(0.5),
            IncludeSkills = skills,
            DriveSimpleBuffs = driven,
            IncludeIncoming = fire,
            IncludeShield = fire && game.ActiveSkills.Any(skill => skill.Family == "shield" && build.ActiveSkillSelections.ContainsValue(skill.ID)),
            Distance = driven && draw.Chance(0.9) ? draw.Of(3.0, 8, 14, 22, 40) : null,
            Rotation = (driven || !fire) && draw.Chance(0.4) && build.Equipment.GetValueOrDefault(second, "").Length > 0 ? new(second, draw.Of(Enum.GetValues<WeaponSwapMode>()), draw.Of(0.5, 1)) : null,
            TargetSequence = driven && draw.Chance(0.2) ? [5, 6, 4] : [],
            TargetDistances = driven && draw.Chance(0.2) ? [8, 20, 35] : [],
            PeekSeconds = cover == 0 ? draw.Of(0.1, 0.7, 3, 11) : null,
            OpenSeconds = cover == 1 ? draw.Of(0.1, 0.7, 3, 11) : null,
            CoverSeconds = cover < 2 ? draw.Of(0.1, 0.4, 2, 7) : null,
            PeekHitShare = cover == 0 ? 0.5 : null,
            ClearKills = several || draw.Chance(0.2) ? draw.Whole(5, 9) : null,
            EnemiesAtOnce = several ? draw.Whole(2, 6) : null,
            EnemiesShrink = several && draw.Chance(0.3),
            FocusSeconds = several && draw.Chance(0.4) ? 2 : null,
            EnemySpacing = several && draw.Chance(0.7) ? draw.Of(1.0, 4, 10) : null
        };
        if (fire && driven && draw.Chance(0.2)) { options = options with { ArmorKits = 3, ArmorKitAtPercent = 30, InstantKits = draw.Chance(0.4) }; }
        // In the same order in every run.
        foreach (var slot in skills && draw.Chance(0.3) ? build.ActiveSkillSelections.Keys.Order(StringComparer.Ordinal) : Enumerable.Empty<string>())
        {
            options = options with
            {
                SkillUse = options.SkillUse.SetItem(slot, draw.Of(new() { When = SkillUseCondition.AfterSeconds, Seconds = draw.Whole(1, 15) },
                    new() { When = SkillUseCondition.EnemiesAtLeast, Count = 2 }, new SkillUseCondition()))
            };
        }
        // Drawn last, so the other choices stay as they were.
        if (cover < 2 && draw.Chance(0.4)) { options = options with { HoldReload = true }; }
        return options;
    }

    // The committed pack with more grenades beside its own (ADR 0078): one of each status, one with no damage and two statuses, and a cluster
    // that carries 3; Septic Shock's cycle (ADR 0079); and the two kits that repair over time (ADR 0010 stage 4).
    private static CompiledPackExpressions SweepGrenadePack()
    {
        var pack = SepticPack(resistance: true).Pack;
        var bursts = GrenadeRow() with { Damage = pack.Simulation.Grenades[0].Damage };
        SimHitStatusEntry Status(string status) => new() { Status = status, Duration = 6 };
        SimGrenade[] rows =
        [
            .. new[] { "burning", "bleeding", "shocked", "disoriented", "ensnared", "blinded" }.Select(status => bursts with { Id = $"sweep_{status}", Statuses = [Status(status)] }),
            HarmlessGrenade("blinded", 7) with { Id = "sweep_harmless", Statuses = [Status("blinded"), Status("burning")] },
            ClusterRow(3.5) with { Id = "sweep_cluster", Damage = bursts.Damage, Capacity = 3 }
        ];
        pack = pack with
        {
            Simulation = pack.Simulation with
            {
                Grenades = [.. pack.Simulation.Grenades, .. rows],
                DamageDelays = [TenacityRow],
                ShieldImmunities = [new() { Talent = "gear_talent_vanguard", Duration = 5, Every = 25 }, new() { Talent = "gear_talent_perfect_vanguard", Duration = 5, Every = 25 }],
                SelfStatuses = [PaymentRow],
                Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Key == ApexKey ? rule with { CountLoss = ApexLoss } : rule)]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    // A seed's build and fight.
    private static (CompiledPackExpressions Pack, BuildSnapshot Build, ImmutableDictionary<string, string> Context, DummyFightOptions Options, double Retarget) Case(int seed,
        CompiledPackExpressions committed, CompiledPackExpressions throwing)
    {
        var draw = new RandomBuilds.Draw(seed);
        var build = RandomBuilds.Build(committed.Pack, draw);
        var context = RandomBuilds.Assumptions(committed.Pack, draw);
        var options = RandomOptions(committed.Pack, build, draw, seed);
        var retarget = draw.Of(0, 1, 3.3);
        // Drawn last, so a seed's fight is otherwise the same with a grenade as without. None is thrown with a shield out.
        var pack = committed;
        if (options is { DriveSimpleBuffs: true, IncludeShield: false } && draw.Chance(0.5))
        {
            pack = throwing;
            options = options with
            {
                Grenade = draw.From(pack.Pack.Simulation.Grenades).Id,
                GrenadeUse = draw.Of(null, new SkillUseCondition { When = SkillUseCondition.AfterSeconds, Seconds = 5 },
                    options.EnemiesAtOnce is null ? null : new SkillUseCondition { When = SkillUseCondition.EnemiesAtLeast, Count = 2 })
            };
            // Now and then with the Scorpio in hand, for its cycle (ADR 0079); a build that can't have it is refused.
            if (draw.Chance(0.15))
            {
                build = build.WithEquipment("primary_weapon", "primary_weapon_scorpio").WithTalentSelection("primary_weapon", "talent", SepticTalent);
                context = context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon");
            }
            // Or the Eagle Bearer under enemy fire, for its delayed damage.
            else if (draw.Chance(0.4))
            {
                options = options with { IncludeIncoming = true };
                build = build.WithEquipment("primary_weapon", "primary_weapon_eagle_bearer").WithTalentSelection("primary_weapon", "talent", TenacityTalent);
                context = context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon");
            }
            // Or the Backfire, for the bleed its reloads put on the player.
            else if (draw.Chance(0.5))
            {
                options = options with { IncludeIncoming = true };
                build = build.WithEquipment("primary_weapon", "primary_weapon_backfire").WithTalentSelection("primary_weapon", "talent", PaymentTalent);
                context = context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon");
            }
            // Or a kit that repairs over time (ADR 0010 stage 4).
            else if (draw.Chance(0.6))
            {
                options = options with { IncludeIncoming = true, ArmorKits = 3, ArmorKitAtPercent = 80 };
                build = WithNode(pack.Pack, build with { SpecializationId = "", SpecializationNodeSelections = [] }, draw.Of(MeshNode, DistributedNode));
            }
        }
        return (pack, build, context, options, retarget);
    }

    // What's wrong with a fight's result, or null.
    private static string? Insane(DummyFightResult result, double duration)
    {
        foreach (var (name, summary) in new[] { ("weapon", result.WeaponDps), ("skill", result.SkillDps?.Total), ("status", result.StatusDps), ("talent", result.TalentDps), ("grenade", result.GrenadeDps), ("total", result.TotalDps),
            ("time to kill", result.TimeToKill), ("time to clear", result.TimeToClear), ("time to down", result.Incoming?.TimeToDown) })
        {
            if (summary is null) { continue; }
            var slack = 1e-6 * Math.Max(1, Math.Abs(summary.Max));
            if (!(summary.Min >= -slack && summary.Mean >= summary.Min - slack && summary.Mean <= summary.Max + slack)) { return $"{name}: {summary}"; }
        }
        foreach (var (key, uptime) in result.TimedTriggerUptime) { if (uptime.Fraction is < -1e-9 or > 1 + 1e-9 || uptime.MeanStacks < 0) { return $"{key}: {uptime}"; } }
        foreach (var (key, uptime) in result.TargetStatusUptime) { if (uptime.Fraction is < -1e-9 or > 1 + 1e-9) { return $"{key}: {uptime}"; } }
        if (result.Incoming is { } incoming && (incoming.DownedFraction is < 0 or > 1 || incoming.DamageTaken < 0 || incoming.ArmorRepaired < 0 || incoming.HealthRepaired < 0 || incoming.ShieldAbsorbed < 0))
        { return $"{incoming}"; }
        // What kills removed and what landed were held first (ADR 0079).
        if (result.Incoming?.Delayed is { } delayed && !(delayed.Seconds >= 0 && delayed.Seconds <= duration + 1e-9 && delayed.Removed >= 0 && delayed.Landed >= 0 &&
            delayed.Removed + delayed.Landed <= delayed.Held + 1e-6 * Math.Max(1, delayed.Held) && delayed.Landed <= result.Incoming.DamageTaken * (1 + 1e-9) + 1e-6))
        { return $"{delayed}"; }
        for (var index = 0; index < result.FirstFightEvents.Length; index++)
        {
            var entry = result.FirstFightEvents[index];
            if (entry.Damage < -1e-6 || entry.Time > duration + 1e-9 || index > 0 && entry.Time < result.FirstFightEvents[index - 1].Time - 1e-9) { return $"event {index}: {entry}"; }
        }
        return null;
    }

    private static int Setting(string name, int otherwise) => int.TryParse(Environment.GetEnvironmentVariable(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : otherwise;

    [Fact]
    public void RandomBuildsFightOrRefuse()
    {
        var (from, count) = (Setting("RANDOM_SWEEP_FROM", 0), Setting("RANDOM_SWEEP_COUNT", 500));
        var (committed, throwing) = (CommittedPack(), SweepGrenadePack());
        var wrong = new ConcurrentBag<string>();
        var refused = new ConcurrentBag<string>();
        var (ran, threw, cycled, delayed, bled, mended) = (0, 0, 0, 0, 0, 0);
        Parallel.For(from, from + count, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var (pack, build, context, options, retarget) = Case(seed, committed, throwing);
            try
            {
                var result = DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, retarget);
                Interlocked.Increment(ref ran);
                if (result.GrenadeThrows > 0) { Interlocked.Increment(ref threw); }
                if (result.TimedTriggerUptime.ContainsKey(SepticKey) && pack == throwing) { Interlocked.Increment(ref cycled); }
                if (result.Incoming?.Delayed is { Held: > 0 }) { Interlocked.Increment(ref delayed); }
                if (result.Incoming?.StatusDamageTaken > 0 && result.Limitations.Any(note => note.StartsWith("Payment in Kind puts", StringComparison.Ordinal))) { Interlocked.Increment(ref bled); }
                if (result.Incoming?.ArmorKitRepaired > 0 && result.Limitations.Any(note => note.Contains("No other kit is used until that has ended", StringComparison.Ordinal))) { Interlocked.Increment(ref mended); }
                if (Insane(result, options.Duration) is { } problem) { wrong.Add($"seed {seed}: {problem}"); }
                // Any number that isn't finite fails to write, and the same seed gives the same fight.
                var written = JsonSerializer.Serialize(result);
                if (seed % 10 == 0 && JsonSerializer.Serialize(DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, retarget)) != written) { wrong.Add($"seed {seed}: two runs differ"); }
            }
            catch (SimulationException exception) { refused.Add($"{exception.Code}: {exception.Message}"); }
            catch (Exception exception) when (exception is not OperationCanceledException) { wrong.Add($"seed {seed}: {exception}"); }
        });
        Assert.True(wrong.IsEmpty, string.Join(Environment.NewLine, wrong.Take(10)));
        // Most of them fight, so the sweep sees something.
        Assert.True(ran > count / 2, $"{ran} of {count} ran; {string.Join("; ", refused.CountBy(reason => reason).OrderByDescending(pair => pair.Value).Take(8))}");
        Assert.True(threw > count / 10, $"{threw} of {count} threw a grenade");
        Assert.True(cycled > count / 100, $"{cycled} of {count} ran Septic Shock's cycle");
        Assert.True(delayed > count / 200, $"{delayed} of {count} held damage back");
        Assert.True(bled > count / 200, $"{bled} of {count} bled from Payment in Kind");
        Assert.True(mended > count / 200, $"{mended} of {count} repaired over time from a kit");
        TestContext.Current.SendDiagnosticMessage($"{ran} of {count} ran, {threw} threw a grenade, {cycled} ran a status cycle, {delayed} held damage back, {bled} bled from their own reloads, {mended} repaired over time from a kit; refused: {string.Join("; ", refused.CountBy(reason => reason).OrderByDescending(pair => pair.Value).Take(20))}");
    }

    /// <summary>
    /// Nothing in a fight depends on how long it runs, so a longer one starts event for event as the shorter one does. And the shorter one's events
    /// add up to its totals: damage of each kind, shots, reloads, kills and what the player took and repaired.
    /// </summary>
    [Fact]
    public void ALongerFightStartsTheSameAndEventsAddUp()
    {
        var (from, count) = (Setting("RANDOM_SWEEP_FROM", 0), Setting("RANDOM_SWEEP_COUNT", 500));
        var (committed, throwing) = (CommittedPack(), SweepGrenadePack());
        var wrong = new ConcurrentBag<string>();
        var ran = 0;
        Parallel.For(from, from + count, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var (pack, build, context, options, retarget) = Case(seed, committed, throwing);
            // The Artillery Turret's bleed runs on between its shells, which is right only while they come faster than it ends.
            context = context.Remove("artillery_shell_interval_seconds");
            DummyFightResult Fight(double duration) =>
                DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options with { Duration = duration, Iterations = 1, CaptureFirstFightEvents = true }, retarget);
            DummyFightResult brief, longer;
            try { (brief, longer) = (Fight(options.Duration), Fight(options.Duration * 1.37)); }
            catch (SimulationException) { return; }
            Interlocked.Increment(ref ran);
            if ((StartsOff(brief, longer, build.ActiveSkillSelections.ContainsValue("skill_artillery_turret")) ?? DoesNotAddUp(brief)) is { } problem) { wrong.Add($"seed {seed}: {problem}"); }
        });
        Assert.True(wrong.IsEmpty, string.Join(Environment.NewLine, wrong.Take(10)));
        Assert.True(ran > count / 2, $"{ran} of {count} ran");
    }

    private static bool Off(double one, double other) => Math.Abs(one - other) > 1e-6 * Math.Max(1, Math.Abs(other));

    // Where the longer fight's events part from the shorter one's, or null.
    private static string? StartsOff(DummyFightResult brief, DummyFightResult longer, bool shells)
    {
        // A tick is cut at the fight's end, so what comes at that moment can differ.
        var end = brief.Duration - 1e-6;
        var (mine, its) = (brief.FirstFightEvents.TakeWhile(entry => entry.Time < end).ToArray(), longer.FirstFightEvents.TakeWhile(entry => entry.Time < end).ToArray());
        for (var index = 0; index < Math.Max(mine.Length, its.Length); index++)
        {
            if (brief.TraceTruncated && index == mine.Length) { return null; }
            var (one, other) = (mine.ElementAtOrDefault(index), its.ElementAtOrDefault(index));
            if (one is not null && other is not null && one with { Damage = 0 } == other with { Damage = 0 } && !Off(one.Damage, other.Damage)) { continue; }
            // No grenade is thrown that wouldn't leave the hand in time; and an enemy arriving after the fight's last shell doesn't bleed, where one
            // arriving with a shell to come does (2 s apart).
            var at = Math.Min(one?.Time ?? end, other?.Time ?? end);
            if (other?.Kind == DummyEventKind.GrenadeThrown && at > end - 0.76 || shells && at > end - 2) { return null; }
            return $"event {index} of {brief.Duration} s: {one} against {other} in the longer fight";
        }
        return null;
    }

    // Which of a fight's totals its events don't add up to, or null.
    private static string? DoesNotAddUp(DummyFightResult fight)
    {
        if (fight.TraceTruncated) { return null; }
        double Sum(params DummyEventKind[] kinds) => fight.FirstFightEvents.Where(entry => kinds.Contains(entry.Kind)).Sum(entry => entry.Damage);
        double Count(params DummyEventKind[] kinds) => fight.FirstFightEvents.Count(entry => kinds.Contains(entry.Kind));
        double Total(FightSummary? dps) => (dps?.Mean ?? 0) * fight.Duration;
        var downed = Count(DummyEventKind.Downed) > 0;
        (string What, double Events, double? Result)[] totals =
        [
            ("weapon damage", Sum(DummyEventKind.Shot, DummyEventKind.DamageRedirected), Total(fight.WeaponDps)),
            ("status damage", Sum(DummyEventKind.BurnTick, DummyEventKind.BleedTick, DummyEventKind.PoisonTick), Total(fight.StatusDps)),
            ("skill damage", Sum(DummyEventKind.SkillImpact, DummyEventKind.SkillTick, DummyEventKind.SkillAreaHit, DummyEventKind.OutrightKill), Total(fight.SkillDps?.Total)),
            ("grenade damage", Sum(DummyEventKind.GrenadeHit), Total(fight.GrenadeDps)),
            ("all damage", Total(fight.WeaponDps) + Total(fight.StatusDps) + Total(fight.SkillDps?.Total) + Total(fight.GrenadeDps) + Total(fight.TalentDps), Total(fight.TotalDps ?? fight.WeaponDps)),
            ("the timeline", fight.Timeline.Sum(), Total(fight.TotalDps ?? fight.WeaponDps)),
            ("shots", Count(DummyEventKind.Shot), fight.ShotsFired),
            ("reloads", Count(DummyEventKind.ReloadStarted), fight.Reloads),
            ("swaps", Count(DummyEventKind.SwapStarted), fight.Swaps),
            ("kills", Count(DummyEventKind.Kill), fight.Kills),
            // A throw the player goes down in the middle of isn't counted.
            ("throws", Count(DummyEventKind.GrenadeThrown), downed ? null : fight.GrenadeThrows),
            ("enemy shots", Count(DummyEventKind.EnemyShot), fight.Incoming?.Attempts),
            ("hits on the player", Count(DummyEventKind.EnemyHit, DummyEventKind.ShieldHit), fight.Incoming?.Hits),
            ("damage taken", Sum(DummyEventKind.EnemyHit, DummyEventKind.PlayerStatusTick, DummyEventKind.DelayedDamage), fight.Incoming?.DamageTaken),
            ("damage on the shield", Sum(DummyEventKind.ShieldHit), fight.Incoming?.ShieldAbsorbed),
            ("armor breaks", Count(DummyEventKind.ArmorBreak), fight.Incoming?.ArmorBreaks),
            ("armor repaired", Sum(DummyEventKind.ArmorRepaired, DummyEventKind.SkillRepair), fight.Incoming?.ArmorRepaired),
            ("health repaired", Sum(DummyEventKind.HealthRepaired), fight.Incoming?.HealthRepaired)
        ];
        foreach (var (what, events, result) in totals) { if (result is { } value && Off(events, value)) { return $"{what}: {events} from the events, {value} in the result"; } }
        return null;
    }

    [Fact]
    public void RandomBuildsSurviveSavingAndSharing()
    {
        var pack = CommittedPack();
        Parallel.For(0, 500, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var draw = new RandomBuilds.Draw(seed);
            var build = RandomBuilds.Build(pack.Pack, draw);
            var context = RandomBuilds.Assumptions(pack.Pack, draw);
            var stats = BuildResolver.Resolve(pack, build, context).Calculation.Stats;
            // A share code leaves the party out.
            foreach (var (name, back) in new[] { ("saved", BuildDocument.Decode(BuildDocument.Encode(build))), ("shared", ShareCode.Decode(ShareCode.Encode(build)) with { Party = build.Party }) })
            {
                var other = BuildResolver.Resolve(pack, back, context).Calculation.Stats;
                foreach (var (stat, value) in stats) { Assert.True(double.IsFinite(value) && other[stat] == value, $"seed {seed}, {name}: {stat} {value} against {other[stat]}"); }
            }
        });
    }

    [Fact]
    public void RandomFightsAverageOutToTheAverageMode()
    {
        // Fights without targets, skills or triggers, where the two modes model the same thing.
        var pack = CommittedPack();
        var ran = 0;
        Parallel.For(0, 200, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var draw = new RandomBuilds.Draw(seed);
            var build = RandomBuilds.Build(pack.Pack, draw);
            var context = RandomBuilds.Assumptions(pack.Pack, draw);
            DummyFightResult Fight(SimulationMode mode, int fights) => DummyWeaponSimulator.Run(pack, build, context, new() { Duration = 60, Iterations = fights, Mode = mode });
            DummyFightResult average;
            try { average = Fight(SimulationMode.Average, 1); }
            catch (SimulationException) { return; }
            Interlocked.Increment(ref ran);
            const int Fights = 400;
            var random = Fight(SimulationMode.Random, Fights).WeaponDps;
            var (expected, error) = (average.WeaponDps.Mean, random.StdDev / Math.Sqrt(Fights));
            Assert.True(Math.Abs(random.Mean - expected) <= 5 * error + 1e-9 * expected, $"seed {seed}: {random.Mean} +- {error} against {expected}");
        });
        Assert.True(ran > 100, $"{ran} ran");
    }
}
