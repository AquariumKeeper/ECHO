using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0039: Virtuoso's Symphony in fights, on the committed rows (R176): kills by the distance to them, each side's bonus for 15 s, and after
/// enough alternating kills both at once, with kills ignored meanwhile.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string VirtuosoSet = "gear_set_virtuoso";
    private const string SymphonyTalent = "gear_talent_symphony";
    private const string NearKey = "symphony_within_active", FarKey = "symphony_beyond_active", BothKey = "symphony_big_bonus_active";

    // The committed pack, with the threshold another stat's.
    private static CompiledPackExpressions VirtuosoPack(string threshold = "symphony_trigger_stacks")
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        { Simulation = pack.Simulation with { Alternations = [.. pack.Simulation.Alternations.Select(rule => rule with { Threshold = threshold })] } }).Compiled);
    }

    // The committed pack without Symphony's rules: its keys the user's settings.
    private static CompiledPackExpressions UndrivenVirtuosoPack()
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        { Simulation = pack.Simulation with { Alternations = [], Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != SymphonyTalent)] } }).Compiled);
    }

    [Fact]
    public void TheCommittedVirtuosoRowsAreR176s()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal(new SimAlternation { Talent = SymphonyTalent, Range = 25, Threshold = "symphony_trigger_stacks", Lockout = 15 }, Assert.Single(pack.Simulation.Alternations));
        Assert.Equal([
            new SimTriggerDefinition { Talent = SymphonyTalent, Key = NearKey, Kind = "buff", On = SimAlternation.NearKill, Duration = 15, ResetOn = SimAlternation.Full },
            new SimTriggerDefinition { Talent = SymphonyTalent, Key = FarKey, Kind = "buff", On = SimAlternation.FarKill, Duration = 15, ResetOn = SimAlternation.Full },
            new SimTriggerDefinition { Talent = SymphonyTalent, Key = BothKey, Kind = "buff", On = SimAlternation.Full, Duration = 15 }],
            pack.Simulation.Triggers.Where(rule => rule.Talent == SymphonyTalent));
        Assert.DoesNotContain(pack.Selectors, selector => selector.ID == "symphony_range_buff");
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == SymphonyTalent).Coverage!.Status);
    }

    [Fact]
    public void SymphonysBigBonusReplacesTheOrdinaryOnes()
    {
        // Set together by the user, the big one alone counts; the two ordinary ones add.
        var pack = CommittedPack();
        var set = SetBuild(pack.Pack, VirtuosoSet, 4);
        double Dps(params string[] keys) => VirtuosoFight(pack, set, null, settings: [.. keys.Select(key => (key, "true"))]).WeaponDps.Mean;
        Assert.Equal(Dps(BothKey), Dps(BothKey, NearKey, FarKey));
        Assert.True(Dps(NearKey, FarKey) > Dps(NearKey));
        Assert.True(Dps(BothKey) > Dps(NearKey, FarKey));
    }

    private static DummyFightResult VirtuosoFight(CompiledPackExpressions pack, BuildSnapshot build, double[]? distances, string target = "1", int hits = 100, bool skills = false, bool fire = false, params (string Key, string Value)[] settings) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, settings.Aggregate(Context.Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", fire ? "20" : "0").Add("practical_hit_rate", $"{hits}"),
            (next, setting) => next.SetItem(setting.Key, setting.Value)), new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = skills || fire,
                IncludeSkills = skills,
                TargetDistances = distances is null ? [] : [.. distances],
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);

    // Each key's seconds by a count kept apart from the engine, on the fight's own kills.
    private static Dictionary<string, double> ReplayedSymphony(DummyFightResult fight, double[] distances, int threshold)
    {
        var until = new Dictionary<string, double> { [NearKey] = 0, [FarKey] = 0, [BothKey] = 0 };
        var held = until.Keys.ToDictionary(key => key, _ => 0.0);
        var (at, count, lastFar, index) = (0.0, 0, false, 0);
        void To(double time)
        {
            foreach (var key in until.Keys) { held[key] += Math.Max(0, Math.Min(time, until[key]) - at); }
            at = time;
        }
        foreach (var kill in fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Kill))
        {
            To(kill.Time);
            var far = distances[index++ % distances.Length] > 25;
            if (kill.Time < until[BothKey]) { continue; }
            count += far != lastFar ? 1 : 0;
            lastFar = far;
            if (count >= threshold) { (count, until[NearKey], until[FarKey], until[BothKey]) = (0, kill.Time, kill.Time, kill.Time + 15); }
            else { until[far ? FarKey : NearKey] = kill.Time + 15; }
        }
        To(fight.Duration);
        return held;
    }

    [Fact]
    public void AnAlternationCountsChangesOfSide()
    {
        var rule = new SimAlternation { Talent = "set", Range = 25, Threshold = "stat", Lockout = 15 };
        var state = new AlternationState(rule, 4);
        // Fresh: the last side is near, so a near kill counts nothing, and exactly 25 m is near.
        Assert.Equal(["kill_near", "kill_near", "kill_far", "kill_far", "kill_near"], new[] { 10, 25, 25.1, 40, 5 }.Select((distance, index) => state.Kill(distance, index)));
        Assert.Equal(2, state.Count);
        // A wait changes nothing; the fourth change fills it, and the kills of the next 15 s do nothing, not even move the last side.
        Assert.Equal("kill_far", state.Kill(30, 200));
        Assert.Equal("alternation", state.Kill(10, 201));
        Assert.Equal(0, state.Count);
        foreach (var distance in new[] { 30, 10, 30.0 }) { Assert.Null(state.Kill(distance, 215.9)); }
        // Then the last side is the filling kill's, near.
        Assert.Equal("kill_near", state.Kill(10, 216));
        Assert.Equal(0, state.Count);
        Assert.Equal("kill_far", state.Kill(30, 217));
        Assert.Equal(1, state.Count);
        // A first far kill counts.
        var far = new AlternationState(rule, 1);
        Assert.Equal("alternation", far.Kill(30, 0));
        foreach (var threshold in new[] { 0, 101, 2.5, double.NaN }) { Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new AlternationState(rule, threshold)).Code); }
    }

    [Fact]
    public void SymphonysBonusesComeFromKillsByTheirDistance()
    {
        var pack = VirtuosoPack();
        Assert.Empty(PackValidator.Validate(pack.Pack).Diagnostics);
        var set = SetBuild(pack.Pack, VirtuosoSet, 4);
        var accelerando = WithTalent(pack.Pack, SetBuild(pack.Pack, VirtuosoSet, 6), "gear_talent_accelerando");
        foreach (var (build, distances, threshold) in new (BuildSnapshot, double[], int)[] { (set, [10, 30], 4), (set, [30, 10], 4), (set, [10, 10, 30], 4), (accelerando, [10, 30], 3), (set, [10], 4), (set, [30], 4) })
        {
            var fight = VirtuosoFight(pack, build, distances);
            Assert.True(fight.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.Kill) > 15);
            var expected = ReplayedSymphony(fight, distances, threshold);
            foreach (var key in expected.Keys) { Assert.Equal(expected[key], fight.TimedTriggerUptime[key].Seconds, 6); }
            Assert.Equal(distances.Length > 1, expected[BothKey] > 0);
        }
        // The bonuses show: an assault rifle takes a side's 20%, and the big bonus's 60%.
        double Dps(CompiledPackExpressions fought, params double[] distances) => VirtuosoFight(fought, set, distances).WeaponDps.Mean;
        Assert.True(Dps(pack, 10) > Dps(UndrivenVirtuosoPack(), 10));
        Assert.True(Dps(pack, 10, 30) > Dps(UndrivenVirtuosoPack(), 10, 30));
    }

    [Fact]
    public void WithoutADistanceSymphonysKeysAreTheUsers()
    {
        var pack = VirtuosoPack();
        var set = SetBuild(pack.Pack, VirtuosoSet, 4);
        var unset = VirtuosoFight(pack, set, null);
        Assert.Contains(unset.Limitations, note => note.StartsWith("This fight has no distance", StringComparison.Ordinal) && note.EndsWith(": Symphony", StringComparison.Ordinal));
        Assert.DoesNotContain(NearKey, unset.TimedTriggerUptime.Keys);
        Assert.True(VirtuosoFight(pack, set, null, settings: (NearKey, "true")).WeaponDps.Mean > unset.WeaponDps.Mean);
        // At a distance they aren't.
        var placed = VirtuosoFight(pack, set, [10]);
        Assert.Equal(placed.WeaponDps.Mean, VirtuosoFight(pack, set, [10], settings: (BothKey, "true")).WeaponDps.Mean);
        Assert.DoesNotContain(placed.Limitations, note => note.StartsWith("This fight has no distance", StringComparison.Ordinal));
        // Three pieces hear nothing.
        Assert.DoesNotContain(NearKey, VirtuosoFight(pack, SetBuild(pack.Pack, VirtuosoSet, 3), [10]).TimedTriggerUptime.Keys);
        // A threshold that isn't a count refuses the fight, where it plays a part.
        var bad = VirtuosoPack("weapon_handling");
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => VirtuosoFight(bad, set, [10])).Code);
        Assert.True(VirtuosoFight(bad, set, null).WeaponDps.Mean > 0);
    }

    [Fact]
    public void ASkillsKillCountsForSymphony()
    {
        // No shot lands, so a sticky bomb makes every kill: any of the player's kills counts (the owner's call).
        var pack = VirtuosoPack();
        var bomb = SetBuild(pack.Pack, VirtuosoSet, 4).WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb");
        var fight = VirtuosoFight(pack, bomb, [10, 30], hits: 0, skills: true);
        Assert.Contains(fight.FirstFightEvents, entry => entry.Kind == DummyEventKind.Kill);
        var expected = ReplayedSymphony(fight, [10, 30], 4);
        Assert.True(expected[NearKey] > 0);
        foreach (var key in expected.Keys) { Assert.Equal(expected[key], fight.TimedTriggerUptime[key].Seconds, 6); }
    }

    [Fact]
    public void ABlastsKillElsewhereCountsForSymphony()
    {
        // Three enemies 4 m apart at 10 m, 30 m and 10 m: a headshot kill of the first, and Regicide's blast, made deadly, kills the second, whose
        // own distance it's counted by: near, then far, whose bonus runs its 15 s.
        var pack = VirtuosoPack().Pack;
        var deadly = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        { Stats = [.. pack.Stats.Select(stat => stat.ID == "regicide_blast_damage" ? stat with { Formula = "1000000000" } : stat)] }).Compiled);
        var build = WithTalent(pack, SetBuild(pack, VirtuosoSet, 4), "weapon_talent_regicide");
        var fight = DummyWeaponSimulator.RunAgainstTargets(deadly, build, Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100")
            .Add("practical_headshot_share", "100").SetItem(GamePack.WeaponSlotSelector, pack.Items.First(item => item.TalentSlots.Any(slot => slot.Choices.Contains("weapon_talent_regicide"))).Slot), new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                EnemiesAtOnce = 3,
                EnemySpacing = 4,
                EnemiesShrink = true,
                ClearKills = 3,
                TargetDistances = [10, 30, 10],
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);
        var kills = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Kill).ToArray();
        Assert.Equal(kills[0].Time, kills[1].Time);
        Assert.Equal(15, fight.TimedTriggerUptime[FarKey].Seconds, 6);
    }

    [Fact]
    public void ARefillOnAnAlternationsEventFillsTheMagazine()
    {
        var pack = VirtuosoPack();
        var refilling = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        { Simulation = pack.Pack.Simulation with { Triggers = [.. pack.Pack.Simulation.Triggers.Select(rule => rule.Key == NearKey ? rule with { Refill = true } : rule)] } }).Compiled);
        var set = SetBuild(pack.Pack, VirtuosoSet, 4);
        Assert.True(VirtuosoFight(refilling, set, [10]).Reloads < VirtuosoFight(pack, set, [10]).Reloads);
    }

    [Fact]
    public void SymphonysBonusArmorFollowsItsState()
    {
        // ADR 0020: beyond gives 25% of max armor, a repeat adds nothing, the big bonus adds the half more, and what ends takes it off.
        var pack = VirtuosoPack();
        var fight = VirtuosoFight(pack, SetBuild(pack.Pack, VirtuosoSet, 4), [30, 10], fire: true);
        var granted = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.BonusArmorGranted).Select(entry => entry.Damage).ToArray();
        Assert.Contains(granted, amount => Math.Abs(amount - granted[0] / 2) < 1e-6 * granted[0]);
        Assert.All(granted, amount => Assert.True(new[] { 0.5, 1, 1.5 }.Any(share => Math.Abs(amount - share * granted[0]) < 1e-6 * granted[0]), $"{amount} of {granted[0]}"));
    }
}
