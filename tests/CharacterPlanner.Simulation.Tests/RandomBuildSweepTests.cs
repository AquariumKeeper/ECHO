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
            DummyFightResult Fight(double duration) =>
                DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options with { Duration = duration, Iterations = 1, CaptureFirstFightEvents = true }, retarget);
            DummyFightResult brief, longer;
            try { (brief, longer) = (Fight(options.Duration), Fight(options.Duration * 1.37)); }
            catch (SimulationException) { return; }
            Interlocked.Increment(ref ran);
            if ((StartsOff(brief, longer) ?? DoesNotAddUp(brief)) is { } problem) { wrong.Add($"seed {seed}: {problem}"); }
        });
        Assert.True(wrong.IsEmpty, string.Join(Environment.NewLine, wrong.Take(10)));
        Assert.True(ran > count / 2, $"{ran} of {count} ran");
    }

    private static bool Off(double one, double other) => Math.Abs(one - other) > 1e-6 * Math.Max(1, Math.Abs(other));

    // Where the longer fight's events part from the shorter one's, or null.
    private static string? StartsOff(DummyFightResult brief, DummyFightResult longer)
    {
        // A tick is cut at the fight's end, so what comes at that moment can differ.
        var end = brief.Duration - 1e-6;
        var (mine, its) = (brief.FirstFightEvents.TakeWhile(entry => entry.Time < end).ToArray(), longer.FirstFightEvents.TakeWhile(entry => entry.Time < end).ToArray());
        for (var index = 0; index < Math.Max(mine.Length, its.Length); index++)
        {
            if (brief.TraceTruncated && index == mine.Length) { return null; }
            var (one, other) = (mine.ElementAtOrDefault(index), its.ElementAtOrDefault(index));
            if (one is not null && other is not null && one with { Damage = 0 } == other with { Damage = 0 } && !Off(one.Damage, other.Damage)) { continue; }
            // No grenade is thrown that wouldn't leave the hand in time.
            var at = Math.Min(one?.Time ?? end, other?.Time ?? end);
            if (other?.Kind == DummyEventKind.GrenadeThrown && at > end - 0.76) { return null; }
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

    /// <summary>
    /// A fight's events come in an order that can happen: nothing is shot, reloaded or thrown while the hands are busy or the player is down, and
    /// nothing lands on an enemy that's dead.
    /// </summary>
    [Fact]
    public void AFightsEventsComeInAPossibleOrder()
    {
        var (from, count) = (Setting("RANDOM_SWEEP_FROM", 0), Setting("RANDOM_SWEEP_COUNT", 500));
        var (committed, throwing) = (CommittedPack(), SweepGrenadePack());
        var wrong = new ConcurrentBag<string>();
        var ran = 0;
        Parallel.For(from, from + count, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var (pack, build, context, options, retarget) = Case(seed, committed, throwing);
            DummyFightResult fight;
            try { fight = DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options with { Iterations = 1, CaptureFirstFightEvents = true }, retarget); }
            catch (SimulationException) { return; }
            Interlocked.Increment(ref ran);
            if (OutOfOrder(fight, options) is { } problem) { wrong.Add($"seed {seed}: {problem}"); }
        });
        Assert.True(wrong.IsEmpty, string.Join(Environment.NewLine, wrong.Take(10)));
        Assert.True(ran > count / 2, $"{ran} of {count} ran");
    }

    // Stretches from one event to the next that ends it, or to the trace's end.
    private static List<(double From, double To, string What)> Stretches(DummyFightResult fight, string what, DummyEventKind starts, params DummyEventKind[] ends)
    {
        var stretches = new List<(double From, double To, string What)>();
        double? start = null;
        foreach (var entry in fight.FirstFightEvents)
        {
            if (start is { } began && ends.Contains(entry.Kind)) { stretches.Add((began, entry.Time, what)); start = null; }
            else if (entry.Kind == starts) { start ??= entry.Time; }
        }
        if (start is { } open) { stretches.Add((open, fight.Duration, what)); }
        return stretches;
    }

    // The first event inside a stretch that rules it out, or null. Events at a stretch's own ends can come in either order.
    private static string? OutOfOrder(DummyFightResult fight, DummyFightOptions options)
    {
        const double Slack = 1e-6;
        var reloads = Stretches(fight, "a reload", DummyEventKind.ReloadStarted, DummyEventKind.ReloadCompleted, DummyEventKind.Downed);
        var swaps = Stretches(fight, "a swap", DummyEventKind.SwapStarted, DummyEventKind.SwapCompleted, DummyEventKind.Downed);
        var kits = Stretches(fight, "a kit's use", DummyEventKind.ArmorKitStarted, DummyEventKind.ArmorKitUsed, DummyEventKind.KitAbilityUsed, DummyEventKind.Downed);
        var downs = Stretches(fight, "a down", DummyEventKind.Downed, DummyEventKind.Revived);
        // A shield is down until it's first raised, and from each break to the next raise.
        var broken = Stretches(fight, "a stretch with no shield up", DummyEventKind.ShieldBreak, DummyEventKind.ShieldRaised);
        if (fight.FirstFightEvents.FirstOrDefault(entry => entry.Kind == DummyEventKind.ShieldRaised) is { } raised) { broken.Add((-1, raised.Time, "the time before the shield is raised")); }
        // Armor that broke is gone until something repairs it.
        double? bare = null;
        foreach (var entry in fight.FirstFightEvents)
        {
            if (entry.Kind == DummyEventKind.ArmorBreak)
            {
                if (bare is { } since) { return $"{entry} with nothing repaired since the break at {since} s"; }
                bare = entry.Time;
            }
            else if (entry.Kind is DummyEventKind.ArmorRepaired or DummyEventKind.SkillRepair or DummyEventKind.ArmorKitUsed or DummyEventKind.Revived) { bare = null; }
        }
        // A down no revive follows ends the fight.
        if (fight.Incoming?.DownedFraction == 1 && fight.FirstFightEvents.Last(entry => entry.Kind is DummyEventKind.Downed or DummyEventKind.Died).Time is var last &&
            fight.FirstFightEvents.FirstOrDefault(entry => entry.Time > last + Slack) is { } after) { return $"{after} after the fight ended at {last} s"; }
        var gaps = options.EnemiesAtOnce is null ? Stretches(fight, "a gap with no enemy", DummyEventKind.Kill, DummyEventKind.TargetArrived) : [];
        string? Inside(IEnumerable<(double From, double To, string What)> stretches, params DummyEventKind[] kinds)
        {
            foreach (var (from, to, what) in stretches)
            {
                if (fight.FirstFightEvents.FirstOrDefault(entry => kinds.Contains(entry.Kind) && entry.Time > from + Slack && entry.Time < to - Slack) is { } entry)
                { return $"{entry} in {what} from {from} to {to} s"; }
            }
            return null;
        }
        return Inside([.. reloads, .. swaps, .. kits], DummyEventKind.Shot, DummyEventKind.ReloadStarted, DummyEventKind.SwapStarted, DummyEventKind.GrenadeThrown)
            ?? Inside([.. reloads, .. swaps], DummyEventKind.ArmorKitStarted)
            ?? Inside(broken, DummyEventKind.ShieldHit, DummyEventKind.ShieldBreak, DummyEventKind.ShieldDrained)
            ?? Inside(downs, DummyEventKind.Shot, DummyEventKind.ReloadStarted, DummyEventKind.ReloadCompleted, DummyEventKind.SwapStarted, DummyEventKind.SwapCompleted, DummyEventKind.ArmorKitStarted,
                DummyEventKind.ArmorKitUsed, DummyEventKind.GrenadeThrown, DummyEventKind.ShieldHit, DummyEventKind.ArmorBreak, DummyEventKind.ArmorRepaired, DummyEventKind.SkillRepair)
            ?? Inside(gaps, DummyEventKind.Shot, DummyEventKind.SkillImpact, DummyEventKind.SkillTick, DummyEventKind.BurnTick, DummyEventKind.BleedTick, DummyEventKind.PoisonTick, DummyEventKind.TalentTick,
                DummyEventKind.Kill, DummyEventKind.EnemyMarked, DummyEventKind.OutrightKill);
    }

    /// <summary>
    /// Two ways to set the same fight give the same fight: a sequence of the one target, distances that are all the fight's own, each skill used when
    /// ready, a grenade due after the end, or a weapon that's never drawn left out.
    /// </summary>
    [Fact]
    public void SettingsThatMeanTheSameGiveTheSameFight()
    {
        var (from, count) = (Setting("RANDOM_SWEEP_FROM", 0), Setting("RANDOM_SWEEP_COUNT", 200));
        var (committed, throwing) = (CommittedPack(), SweepGrenadePack());
        var wrong = new ConcurrentBag<string>();
        var compared = new ConcurrentBag<string>();
        Parallel.For(from, from + count, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var (pack, build, context, options, retarget) = Case(seed, committed, throwing);
            options = options with { CaptureFirstFightEvents = true };
            DummyFightResult? Fight(BuildSnapshot built, DummyFightOptions chosen)
            {
                try { return DummyWeaponSimulator.RunAgainstTargets(pack, built, context, chosen, retarget); }
                catch (SimulationException) { return null; }
            }
            if (Fight(build, options) is not { } plain) { return; }
            foreach (var (what, built, chosen) in SameFights(pack.Pack, build, context, options))
            {
                // A sequence's fire has no one schedule, so damage over time isn't cut at its shots.
                if (!chosen.TargetSequence.SequenceEqual(options.TargetSequence) && plain.FirstFightEvents.Any(entry => entry.Kind == DummyEventKind.SkillTick)) { continue; }
                if (Fight(built, chosen) is not { } other) { continue; }
                compared.Add(what);
                if (Differs(plain, other) is { } problem) { wrong.Add($"seed {seed}, {what}: {problem}"); }
            }
        });
        Assert.True(wrong.IsEmpty, string.Join(Environment.NewLine, wrong.Order(StringComparer.Ordinal).Take(10)));
        // Each way was compared in a good share of them.
        var counts = compared.CountBy(what => what).ToDictionary();
        foreach (var what in Ways) { Assert.True(counts.GetValueOrDefault(what) > count / 10, $"{what}: {counts.GetValueOrDefault(what)} of {count} compared"); }
    }

    private static readonly string[] Ways = ["targets to clear", "a weapon never drawn left out", "one target in sequence", "its distance as every target's", "skills used when ready", "a grenade after the end"];

    // Talents that carry a bonus from the holstered weapon to the one in hand, by the user's setting.
    private static readonly string[] Carried = ["weapon_talent_back_and_forth", "weapon_talent_perfect_back_and_forth", "weapon_talent_finisher", "weapon_talent_perfect_finisher", "weapon_talent_busy_little_bee"];

    // Other ways to set this fight, each with what it is.
    private static IEnumerable<(string What, BuildSnapshot Build, DummyFightOptions Options)> SameFights(GamePack game, BuildSnapshot build,
        ImmutableDictionary<string, string> context, DummyFightOptions options)
    {
        if (options.ClearKills is null) { yield return (Ways[0], build, options with { ClearKills = 7 }); }
        if (options.Rotation is null)
        {
            var hand = context.GetValueOrDefault(GamePack.WeaponSlotSelector, "primary_weapon");
            var idle = new[] { "primary_weapon", "secondary_weapon", "sidearm" }.FirstOrDefault(slot => slot != hand && build.Equipment.GetValueOrDefault(slot, "").Length > 0 &&
                build.TalentSelections.GetValueOrDefault(slot)?.Values.Any(Carried.Contains) != true);
            if (idle is not null) { yield return (Ways[1], build.WithEquipment(idle, ""), options); }
        }
        if (!options.DriveSimpleBuffs) { yield break; }
        if (options.TargetSequence.IsEmpty && int.TryParse(context.GetValueOrDefault(DummyFightOptions.TargetProfileInput), out var profile) && profile > 0)
        { yield return (Ways[2], build, options with { TargetSequence = [profile, profile] }); }
        if (options.TargetDistances.IsEmpty && options.Distance is { } metres) { yield return (Ways[3], build, options with { TargetDistances = [metres, metres] }); }
        if (options.IncludeSkills && options.SkillUse.IsEmpty && !build.ActiveSkillSelections.IsEmpty)
        { yield return (Ways[4], build, options with { SkillUse = build.ActiveSkillSelections.Keys.ToImmutableDictionary(slot => slot, _ => new SkillUseCondition()) }); }
        if (options.Grenade is null && !options.IncludeShield)
        {
            yield return (Ways[5], build, options with
            { Grenade = game.Simulation.Grenades[0].Id, GrenadeUse = new() { When = SkillUseCondition.AfterSeconds, Seconds = options.Duration + 1 } });
        }
    }

    // Where two fights' events or totals part, or null.
    private static string? Differs(DummyFightResult one, DummyFightResult other)
    {
        for (var index = 0; index < Math.Max(one.FirstFightEvents.Length, other.FirstFightEvents.Length); index++)
        {
            var (mine, its) = (one.FirstFightEvents.ElementAtOrDefault(index), other.FirstFightEvents.ElementAtOrDefault(index));
            if (mine is null || its is null || Math.Abs(mine.Time - its.Time) > 1e-6 || mine.Kind != its.Kind || Off(mine.Damage, its.Damage)) { return $"event {index}: {mine} against {its}"; }
        }
        foreach (var (what, mine, its) in new (string, double?, double?)[]
        {
            ("total DPS", (one.TotalDps ?? one.WeaponDps).Mean, (other.TotalDps ?? other.WeaponDps).Mean), ("skill DPS", one.SkillDps?.Total.Mean ?? 0, other.SkillDps?.Total.Mean ?? 0),
            ("status DPS", one.StatusDps?.Mean ?? 0, other.StatusDps?.Mean ?? 0), ("kills", one.Kills, other.Kills), ("shots", one.ShotsFired, other.ShotsFired),
            ("damage taken", one.Incoming?.DamageTaken, other.Incoming?.DamageTaken), ("downs", one.Incoming?.DownedFraction, other.Incoming?.DownedFraction)
        }) { if (mine is null != its is null || mine is { } first && its is { } second && Off(first, second)) { return $"{what}: {mine} against {its}"; } }
        foreach (var (key, uptime) in one.TimedTriggerUptime)
        { if (!other.TimedTriggerUptime.TryGetValue(key, out var its) || Off(uptime.Seconds, its.Seconds)) { return $"{key}: {uptime} against {other.TimedTriggerUptime.GetValueOrDefault(key)}"; } }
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
