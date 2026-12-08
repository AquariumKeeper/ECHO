using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0057: a key on after so many seconds in cover and off a linger after leaving it (Overwatch), in driven fights: the open cycle's
/// stays each start it from 0; the peek cycle (peeking is in cover) and fights without a cycle with the user's in_cover on are in cover
/// throughout; without a cycle and with in_cover off it's never on. The committed pack carries Overwatch's rows since r216.candidate.1
/// (R216); these tests put them in or take them out.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string Overwatch = "gear_talent_overwatch", OverwatchKey = "overwatch_active";

    private static readonly SimCoverTimer OverwatchRow = new() { Talent = Overwatch, Key = OverwatchKey, After = 10, Linger = 1 };

    [Fact]
    public void TheCommittedPackCarriesOverwatchsRows() => Assert.Equal(
        [OverwatchRow, OverwatchRow with { Talent = "gear_talent_perfect_overwatch", After = 8 }], CommittedPack().Pack.Simulation.CoverTimers);

    [Theory]
    [InlineData(9.9, false)]
    [InlineData(10, true)]
    [InlineData(14.9, true)] // behind cover, 14.9 s into the first stay
    [InlineData(15.5, true)] // in the open, within the linger
    [InlineData(16, false)] // a full second in the open
    [InlineData(29.9, false)] // the next stay, 9.9 s in
    [InlineData(30, true)]
    [InlineData(35.99, true)]
    public void TheOpenCycleRestartsTheTimerEachStay(double time, bool on)
    {
        // Five seconds in the open and fifteen behind cover, the fight starting behind cover.
        var cycle = new CoverCycle(5, 15, open: true);
        Assert.Equal(on, CoverTimer.On(OverwatchRow, cycle, covered: true, time));
    }

    [Fact]
    public void TheTimersSecondsMatchItsStateOverTheFight()
    {
        // Each stay's time on runs from 10 s into it to 1 s into the open: 6 s a stay, the third cut by the fight's end at 55 s.
        var open = new CoverCycle(5, 15, open: true);
        Assert.Equal(18, CoverTimer.Seconds(OverwatchRow, open, true, 60), 9);
        Assert.Equal(17, CoverTimer.Seconds(OverwatchRow, open, true, 55), 9);
        foreach (var (cycle, covered) in new (CoverCycle?, bool)[]
        {
            (open, true), (new CoverCycle(3, 1), true), (new CoverCycle(4, 12.5, open: true), true), (new CoverCycle(0.5, 9, open: true), true),
            (new CoverCycle(2, 8, open: true), true), (new CoverCycle(1, 12, open: true), true), (new CoverCycle(5, 10, open: true), true), (null, true), (null, false)
        })
        {
            foreach (var end in new[] { 7.0, 33.3, 60, 121.7 })
            {
                // The state sampled finely over the fight sums to the seconds worked out.
                const double step = 0.001;
                var sampled = 0d;
                for (var time = step / 2; time < end; time += step) { if (CoverTimer.On(OverwatchRow, cycle, covered, time)) { sampled += step; } }
                Assert.True(Math.Abs(sampled - CoverTimer.Seconds(OverwatchRow, cycle, covered, end)) < 0.01,
                    $"{cycle?.Peek}/{cycle?.Cover} {covered} to {end}: {sampled} against {CoverTimer.Seconds(OverwatchRow, cycle, covered, end)}");
            }
        }
    }

    [Fact]
    public void StaysShorterThanTheTimerNeverTurnItOnAndShortTimesInTheOpenDontResetIt()
    {
        // Eight seconds behind cover is less than ten: never on.
        Assert.Equal(0, CoverTimer.Seconds(OverwatchRow, new CoverCycle(2, 8, open: true), true, 120), 9);
        // Half a second in the open is under the linger: the timer runs on from the fight's start, as in cover throughout.
        var brief = new CoverCycle(0.5, 9, open: true);
        Assert.False(CoverTimer.On(OverwatchRow, brief, true, 9.9));
        Assert.True(CoverTimer.On(OverwatchRow, brief, true, 18.7)); // in the open, from 18.5 s to 19 s
        Assert.Equal(50, CoverTimer.Seconds(OverwatchRow, brief, true, 60), 9);
        // The peek cycle is in cover throughout; without a cycle, as the user set in_cover.
        Assert.Equal(50, CoverTimer.Seconds(OverwatchRow, new CoverCycle(3, 1), true, 60), 9);
        Assert.Equal(50, CoverTimer.Seconds(OverwatchRow, null, true, 60), 9);
        Assert.Equal(0, CoverTimer.Seconds(OverwatchRow, null, false, 60), 9);
        Assert.False(CoverTimer.On(OverwatchRow, null, false, 30));
    }

    [Fact]
    public void GettingUpStartsTheTimerAgain()
    {
        // A player up since 30 s: in cover throughout, on from 40 s; in the open variant, from 10 s into what's left of the stay they got
        // up in; up in the open, not from the stay before.
        Assert.False(CoverTimer.On(OverwatchRow, null, true, 39.9, since: 30));
        Assert.True(CoverTimer.On(OverwatchRow, null, true, 40, since: 30));
        var open = new CoverCycle(5, 15, open: true);
        Assert.False(CoverTimer.On(OverwatchRow, open, true, 51.9, since: 42));
        Assert.True(CoverTimer.On(OverwatchRow, open, true, 52, since: 42));
        Assert.True(CoverTimer.On(OverwatchRow, open, true, 55.5, since: 42));
        Assert.False(CoverTimer.On(OverwatchRow, open, true, 55.5, since: 46)); // up 9 s before the stay's end
        Assert.False(CoverTimer.On(OverwatchRow, open, true, 35.5, since: 35.2)); // up in the open
        // Down from 12 s to 15 s and from 50 s on: in cover throughout, on from 10 s to 12 s and from 25 s to 50 s.
        (double, double)[] downs = [(12, 15), (50, double.PositiveInfinity)];
        Assert.Equal(2 + 25, CoverTimer.Seconds(OverwatchRow, null, true, 60, downs), 9);
        // In the open variant, the first stay's time on ends at 12 s; the next two stays are whole; the third ends at the down.
        Assert.Equal(2 + 6 + 0, CoverTimer.Seconds(OverwatchRow, open, true, 60, downs), 9);
        // The sampled state agrees.
        foreach (var cycle in new CoverCycle?[] { null, open, new CoverCycle(3, 1) })
        {
            (double, double)[] spells = [(13.4, 16.1), (37, 41.5)];
            var (since, sampled) = (0d, 0d);
            const double step = 0.001;
            for (var time = step / 2; time < 60; time += step)
            {
                var down = spells.Any(spell => time >= spell.Item1 && time < spell.Item2);
                foreach (var spell in spells) { if (time >= spell.Item2) { since = Math.Max(since, spell.Item2); } }
                if (!down && CoverTimer.On(OverwatchRow, cycle, true, time, since)) { sampled += step; }
            }
            Assert.True(Math.Abs(sampled - CoverTimer.Seconds(OverwatchRow, cycle, true, 60, spells)) < 0.01, $"{cycle?.Peek}: {sampled}");
        }
    }

    [Fact]
    public void ADownTurnsTheTimerOffAndAReviveStartsItAgain()
    {
        // The Reviver Hive's fight (ADR 0037) in the peek cycle: down, back 2.9 s later, then down for good. With a 3 s timer, it's on
        // from 3 s to the first down and from 3 s after the revive to the second.
        var revive = RevivePack();
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(revive.Pack with
        {
            Simulation = revive.Pack.Simulation with { CoverTimers = [OverwatchRow with { After = 3 }] }
        }).Compiled);
        var result = ReviveFight(pack, duration: 120, change: build => WithTalent(pack.Pack, build, Overwatch),
            with: options => options with { PeekSeconds = 3, CoverSeconds = 1, PeekHitShare = 1 });
        var downs = EventTimes(result, DummyEventKind.Downed);
        var revived = Assert.Single(EventTimes(result, DummyEventKind.Revived));
        Assert.Equal(2, downs.Length);
        Assert.True(downs[0] > 3 && downs[1] - revived > 3, $"{downs[0]} {revived} {downs[1]}");
        var expected = downs[0] - 3 + (downs[1] - revived - 3);
        Assert.Equal(expected, TimerSeconds(result), 6);
    }

    private static CompiledPackExpressions TimerPack(bool timed)
    {
        var pack = CommittedPack().Pack;
        pack = pack with { Simulation = pack.Simulation with { CoverTimers = timed ? [OverwatchRow, OverwatchRow with { Talent = "gear_talent_perfect_overwatch", After = 8 }] : [] } };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    private static DummyFightResult OverwatchFight(CompiledPackExpressions pack, string setting, string inCover = "", double? peek = null, double? open = null,
        double? cover = null, bool driven = true, string? skill = null, string talent = Overwatch)
    {
        var build = WithTalent(pack.Pack, Equip(pack.Pack, "primary_weapon_acr"), talent);
        if (skill is not null) { build = build.WithActiveSkillSelection("skill_slot_1", skill); }
        var context = Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").SetItem(OverwatchKey, setting).SetItem(DummyFightOptions.CoverInput, inCover);
        var options = new DummyFightOptions
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = driven,
            IncludeIncoming = skill is not null,
            IncludeSkills = skill is not null,
            PeekSeconds = peek,
            OpenSeconds = open,
            CoverSeconds = cover,
            CaptureFirstFightEvents = true
        };
        // Weapon fights against the dummy, which never dies: each kind of hit deals a fixed amount. Damaging skills need enemy fire, so
        // targets: an elite with armor, lasting.
        return skill is null ? DummyWeaponSimulator.Run(pack, build, context, options, TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.RunAgainstTargets(pack, build, context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"), options,
                cancellationToken: TestContext.Current.CancellationToken);
    }

    private static double TimerSeconds(DummyFightResult result) => result.TimedTriggerUptime.TryGetValue(OverwatchKey, out var uptime) ? uptime.Seconds : -1;

    [Fact]
    public void WithoutACycleOverwatchFollowsTheUsersCover()
    {
        // In cover as set: on from 10 s, whatever the user set Overwatch's own key to.
        var covered = OverwatchFight(TimerPack(true), "", inCover: "true");
        Assert.Equal(50, TimerSeconds(covered), 6);
        ShotsTakeTheBonusOnlyWhile(covered, OverwatchFight(TimerPack(false), "", inCover: "true"), OverwatchFight(TimerPack(false), "true", inCover: "true"), time => time >= 10);
        Assert.Contains(covered.Limitations, note => note.Contains("Overwatch is on after 10 s in cover and off 1 s after leaving it: the fight is in cover throughout, as set", StringComparison.Ordinal));
        Assert.Contains("Set from time in cover, not chosen", covered.Coverage.InputBasis, StringComparison.Ordinal);
        // Out of cover as set: never on, though the user set the key on.
        var open = OverwatchFight(TimerPack(true), "true");
        Assert.Equal(0, TimerSeconds(open), 6);
        Assert.Equal(OverwatchFight(TimerPack(false), "").FirstFightEvents, open.FirstFightEvents);
        Assert.Contains(open.Limitations, note => note.Contains("the fight isn't in cover, as set, so never", StringComparison.Ordinal));
    }

    [Fact]
    public void ThePerfectTimerIsShorter()
    {
        var perfect = OverwatchFight(TimerPack(true), "", inCover: "true", talent: "gear_talent_perfect_overwatch");
        Assert.Equal(52, TimerSeconds(perfect), 6);
        Assert.Contains(perfect.Limitations, note => note.Contains("Perfect Overwatch is on after 8 s in cover", StringComparison.Ordinal));
    }

    [Fact]
    public void ThePeekCycleIsInCoverThroughout()
    {
        var peeking = OverwatchFight(TimerPack(true), "", peek: 3, cover: 1);
        Assert.Equal(50, TimerSeconds(peeking), 6);
        Assert.Contains(peeking.Limitations, note => note.Contains("the cover cycle is in cover throughout, peeking included", StringComparison.Ordinal));
        // The shots from 10 s on take the bonus, and none before.
        ShotsTakeTheBonusOnlyWhile(peeking, OverwatchFight(TimerPack(false), "", peek: 3, cover: 1), OverwatchFight(TimerPack(false), "true", peek: 3, cover: 1),
            time => time >= 10);
    }

    // Each kind of hit deals a fixed amount, with the bonus or without it: each shot deals one of the amounts with the key on when it should
    // be on, and one of those with it off otherwise; both kinds of shot happen.
    private static void ShotsTakeTheBonusOnlyWhile(DummyFightResult result, DummyFightResult off, DummyFightResult on, Func<double, bool> bonused)
    {
        static DummyEvent[] Hits(DummyFightResult fight) => [.. fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot && entry.Damage > 0)];
        static HashSet<double> Amounts(DummyFightResult fight) => [.. Hits(fight).Select(entry => Math.Round(entry.Damage, 3))];
        var (plain, raised) = (Amounts(off), Amounts(on));
        Assert.Empty(plain.Intersect(raised));
        var shots = Hits(result);
        foreach (var shot in shots)
        { Assert.True((bonused(shot.Time) ? raised : plain).Contains(Math.Round(shot.Damage, 3)), $"{shot.Time}: {shot.Damage}"); }
        Assert.Contains(shots, shot => bonused(shot.Time));
        Assert.Contains(shots, shot => !bonused(shot.Time));
    }

    [Fact]
    public void TheOpenCycleTakesTheBonusOnlyInTheLinger()
    {
        // Five seconds in the open and fifteen behind cover: on 10 s into each stay, so the weapon fires with it only in the first second of
        // each time in the open.
        var result = OverwatchFight(TimerPack(true), "true", open: 5, cover: 15);
        Assert.Equal(18, TimerSeconds(result), 6);
        Assert.Contains(result.Limitations, note => note.Contains("each stay behind cover starts it from 0", StringComparison.Ordinal));
        ShotsTakeTheBonusOnlyWhile(result, OverwatchFight(TimerPack(false), "", open: 5, cover: 15), OverwatchFight(TimerPack(false), "true", open: 5, cover: 15),
            time => time % 20 is >= 15 and < 16 - 1e-9);
        // Stays too short for the timer: never on.
        var brief = OverwatchFight(TimerPack(true), "true", open: 5, cover: 8);
        Assert.Equal(0, TimerSeconds(brief), 6);
        Assert.Contains(brief.Limitations, note => note.Contains("the stays are too short for it", StringComparison.Ordinal));
        // Half a second in the open, under the linger: in cover throughout, on from 10 s, the shots then taking the bonus.
        var quick = OverwatchFight(TimerPack(true), "", open: 0.5, cover: 8);
        Assert.Equal(50, TimerSeconds(quick), 6);
        Assert.Contains(quick.Limitations, note => note.Contains("each time in the open is shorter than that, so the fight is in cover throughout", StringComparison.Ordinal));
        ShotsTakeTheBonusOnlyWhile(quick, OverwatchFight(TimerPack(false), "", open: 0.5, cover: 8), OverwatchFight(TimerPack(false), "true", open: 0.5, cover: 8),
            time => time >= 10);
    }

    [Fact]
    public void ASkillHittingBehindCoverTakesTheBonus()
    {
        // The Assault Turret fires through the stays: from 10 s into each to 1 s into the open it deals more than with the key off.
        static double Turret(DummyFightResult result) => result.SkillDps?.Total.Mean ?? 0;
        var timed = Turret(OverwatchFight(TimerPack(true), "true", open: 5, cover: 15, skill: "skill_assault_turret"));
        var off = Turret(OverwatchFight(TimerPack(false), "", open: 5, cover: 15, skill: "skill_assault_turret"));
        var on = Turret(OverwatchFight(TimerPack(false), "true", open: 5, cover: 15, skill: "skill_assault_turret"));
        Assert.True(timed > off * 1.01 && timed < on / 1.01, $"{off} < {timed} < {on}");
    }

    [Fact]
    public void FightsWithoutTalentTriggersKeepTheSetting()
    {
        var set = OverwatchFight(TimerPack(true), "true", driven: false);
        Assert.False(set.TimedTriggerUptime.ContainsKey(OverwatchKey));
        Assert.Equal(OverwatchFight(TimerPack(false), "true", driven: false).WeaponDps.Mean, set.WeaponDps.Mean, 6);
        Assert.DoesNotContain(set.Limitations, note => note.Contains("Overwatch is on after", StringComparison.Ordinal));
    }

    [Fact]
    public void ASkillUseCantWaitOnTheTimer()
    {
        var pack = TimerPack(true);
        var build = WithTalent(pack.Pack, Equip(pack.Pack, "primary_weapon_acr"), Overwatch).WithActiveSkillSelection("skill_slot_1", "skill_assault_turret");
        var options = new DummyFightOptions
        {
            Duration = 10,
            Mode = SimulationMode.Random,
            Iterations = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = true,
            IncludeSkills = true,
            SkillUse = System.Collections.Immutable.ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = OverwatchKey })
        };
        Assert.Equal("skill-use-unsupported", Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"), options,
            cancellationToken: TestContext.Current.CancellationToken)).Code);
    }
}
