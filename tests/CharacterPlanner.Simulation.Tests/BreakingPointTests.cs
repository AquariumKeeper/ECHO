using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0040: Breaking Point's On Point in fights, from R177's readings and the owner's calls, on the committed rows (R178) and changes of them: hits
/// with rifles and marksman rifles add stacks, a finished reload spends them on a timed bonus, its end refills, and a swap takes it all and refills
/// the weapon put away.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string PointSet = "gear_set_breaking_point", PointTalent = "gear_talent_on_point";
    private const string PointStacks = "on_point_stacks", PointKey = "on_point_active";

    private static readonly SimTriggerDefinition PointGain = new()
    {
        Talent = PointTalent,
        Key = PointStacks,
        On = "hit_pellet",
        Kind = "stacks",
        Max = 200,
        WeaponTags = ["weapon_type_rifle", "weapon_type_marksman_rifle"],
        ResetOn = "swap",
        RefillOnSwap = true
    };

    private static readonly SimTriggerDefinition PointBonus = new()
    {
        Talent = PointTalent,
        Key = PointKey,
        On = "reload_end",
        Kind = "buff",
        DurationStat = "on_point_buff_duration",
        ResetOn = "swap",
        SpendsStacks = PointStacks,
        RefillAtEnd = true
    };

    // The committed pack, with On Point's rules changed if asked.
    private static CompiledPackExpressions PointPack(Func<SimTriggerDefinition, SimTriggerDefinition>? change = null)
    {
        if (change is null) { return CommittedPack(); }
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with
            { Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != PointTalent), .. new[] { PointGain, PointBonus }.Select(rule => change?.Invoke(rule) ?? rule)] }
        }).Compiled);
    }

    private static DummyFightResult PointFight(CompiledPackExpressions pack, BuildSnapshot build, double duration = 120, string? second = null, bool fire = false, WeaponSwapMode mode = WeaponSwapMode.WhenEmpty, string target = "6", params (string Key, string Value)[] settings) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, settings.Aggregate(Context.Add("enemy_target", target).Add("enemy_difficulty", "4").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100"),
            (next, setting) => next.SetItem(setting.Key, setting.Value)), new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = fire,
                Rotation = second is null ? null : new RotationOptions(second, mode),
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);

    private static BuildSnapshot PointBuild(GamePack pack, string weapon = "primary_weapon_classic_m1a") => SetBuild(pack, PointSet, 4, weapon);

    private static double Magazine(CompiledPackExpressions pack, BuildSnapshot build) =>
        Core.Engine.BuildResolver.Resolve(pack, build, Context).Calculation.Stats["equipped_weapon_magazine_size"];

    [Fact]
    public void TheCommittedOnPointRowsAreR178s()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal([PointGain with { WeaponTags = [] }, PointBonus], pack.Simulation.Triggers.Where(rule => rule.Talent == PointTalent).Select(rule => rule with { WeaponTags = [] }));
        Assert.Equal(PointGain.WeaponTags, pack.Simulation.Triggers.Single(rule => rule.Key == PointStacks).WeaponTags);
        // The cap is the magazine + 1 (the owner's call), and the talent is partial.
        var rows = pack.Sets.Single(set => set.ID == PointSet).Bonuses.Single(bonus => bonus.Pieces == 4).Modifiers.Where(modifier => modifier.Stat is "weapon_damage" or "weapon_handling").ToArray();
        Assert.Equal(2, rows.Length);
        Assert.All(rows, modifier => Assert.Contains("min(context_value('on_point_stacks'), equipped_weapon_magazine_size + 1)", modifier.Value.Formula, StringComparison.Ordinal));
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == PointTalent).Coverage!.Status);
    }

    [Fact]
    public void OnPointsRowsValidateAndRoundTrip()
    {
        var pack = PointPack().Pack;
        Assert.Empty(PackValidator.Validate(pack).Diagnostics);
        var loaded = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(pack)).Compiled).Pack.Simulation.Triggers;
        Assert.True(loaded.Single(rule => rule.Key == PointStacks).RefillOnSwap);
        Assert.Equal((PointStacks, true), loaded.Where(rule => rule.Key == PointKey).Select(rule => (rule.SpendsStacks, rule.RefillAtEnd)).Single());
    }

    [Fact]
    public void TheNewFieldsFitTheirRulesAlone()
    {
        static void Refused(string field, Func<SimTriggerDefinition, SimTriggerDefinition> change)
        {
            var pack = PointPack(change).Pack;
            Assert.Contains(PackValidator.Validate(pack).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-trigger" && diagnostic.Path.EndsWith("." + field, StringComparison.Ordinal));
        }
        void Bonus(string field, Func<SimTriggerDefinition, SimTriggerDefinition> change)
        {
            Refused(field, rule => rule.Key == PointKey ? change(rule) : rule);
            Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([PointGain, change(PointBonus)])).Code);
        }
        void Stacks(Func<SimTriggerDefinition, SimTriggerDefinition> change)
        {
            Refused("spendsStacks", rule => rule.Key == PointStacks ? change(rule) : rule);
            Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([change(PointGain), PointBonus])).Code);
        }
        Bonus("spendsStacks", rule => rule with { Every = 5 });
        Bonus("spendsStacks", rule => rule with { WhileKey = PointStacks });
        Bonus("spendsStacks", rule => rule with { RefreshOn = "kill", Duration = 20, DurationStat = "" });
        Bonus("spendsStacks", rule => rule with { ConsumeOn = "kill" });
        Bonus("spendsStacks", rule => rule with { Count = 2 });
        Bonus("spendsStacks", rule => rule with { On = "hit_pellet" });
        Bonus("spendsStacks", rule => rule with { ResetOn = "reload" });
        Bonus("refillAtEnd", rule => rule with { SpendsStacks = "", CancelOn = "kill" });
        Bonus("refillAtEnd", rule => rule with { SpendsStacks = "", ResetOn = "target_death" });
        Refused("spendsStacks", rule => rule.Key == PointKey ? rule with { SpendsStacks = "nowhere" } : rule);
        Refused("spendsStacks", rule => rule.Key == PointKey ? rule with { SpendsStacks = "tipping_scales_stacks" } : rule);
        Refused("refillOnSwap", rule => rule.Key == PointStacks ? rule with { WeaponTags = [] } : rule);
        Refused("refillOnSwap", rule => rule.Key == PointKey ? rule with { RefillOnSwap = true } : rule);
        Refused("refillOnSwap", rule => rule.Key == PointStacks ? rule with { AssumeWithoutDistance = true, Within = 15 } : rule);
        Refused("refillOnSwap", rule => rule.Key == PointStacks ? rule with { RequiresContext = System.Collections.Immutable.ImmutableDictionary<string, string>.Empty.Add("in_cover", "true") } : rule);
        // One buff spends a key.
        var twice = PointPack().Pack;
        twice = twice with
        {
            Selectors = [.. twice.Selectors, new() { ID = "test_point_twice", Name = "Twice", Values = ["true"] }],
            Simulation = twice.Simulation with { Triggers = [.. twice.Simulation.Triggers, PointBonus with { Key = "test_point_twice" }] }
        };
        Assert.Contains(PackValidator.Validate(twice).Diagnostics, diagnostic => diagnostic.Path.EndsWith(".spendsStacks", StringComparison.Ordinal));
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([PointGain, PointBonus, PointBonus with { Key = "test_point_twice" }])).Code);
        Stacks(rule => rule with { Duration = 5 });
        Stacks(rule => rule with { Count = 2 });
        Stacks(rule => rule with { Purge = true });
        Stacks(rule => rule with { ConsumeOn = "kill" });
        Stacks(rule => rule with { AlsoResetOn = "kill" });
        Stacks(rule => rule with { Talent = "gear_talent_heartstopper" });
        Stacks(rule => rule with { Also = [new() { On = "reload_end", Gain = 1 }] });
        // Neither field goes on another kind.
        foreach (var rule in new[] { PointGain with { SpendsStacks = PointKey }, PointGain with { RefillAtEnd = true } })
        { Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState([rule])).Code); }
    }

    [Theory]
    [InlineData("primary_weapon_classic_m1a", false, false, false)]
    [InlineData("primary_weapon_classic_m1a", true, false, false)]
    [InlineData("primary_weapon_classic_m1a", false, true, false)]
    [InlineData("primary_weapon_acr_ss", false, false, true)]
    [InlineData("primary_weapon_acr_ss", true, false, true)]
    [InlineData("primary_weapon_acr_ss", false, true, true)]
    public void AReloadSpendsTheStacksOnATimedBonusThatRefillsAtItsEnd(string weapon, bool longer, bool fire, bool refilled)
    {
        // A count kept apart from the engine, on the fight's own events: a stack a hit while the bonus is off, the bonus from a finished reload with
        // stacks for 20 s (40 with Point of no Return), its end filling the magazine, unless a reload is running, and taking the stacks.
        var pack = PointPack();
        var build = longer ? WithTalent(pack.Pack, SetBuild(pack.Pack, PointSet, 6, weapon), "gear_talent_point_of_no_return") : PointBuild(pack.Pack, weapon);
        var seconds = longer ? 40.0 : 20;
        var fight = PointFight(pack, build, fire: fire);
        var magazine = Magazine(pack, build);
        var (count, until, rounds, held, stackSeconds, at, reloading, reloadOver) = (0, 0.0, magazine, 0.0, 0.0, 0.0, false, false);
        var refills = 0;
        void To(double time)
        {
            if (until > at)
            {
                var end = Math.Min(time, until);
                held += end - at;
                stackSeconds += count * (end - at);
                at = end;
                // A bonus that has run out.
                if (time > until)
                {
                    (count, until) = (0, 0);
                    if (!reloading) { (rounds, refills) = (magazine, refills + 1); }
                    else { reloadOver = true; }
                }
            }
            if (until <= at) { stackSeconds += count * (time - at); }
            at = time;
        }
        foreach (var entry in fight.FirstFightEvents.OrderBy(entry => entry.Time))
        {
            To(entry.Time);
            switch (entry.Kind)
            {
                case DummyEventKind.Shot:
                    Assert.True(rounds >= 1);
                    rounds--;
                    if (until <= entry.Time) { count++; }
                    break;
                case DummyEventKind.ReloadStarted:
                    Assert.Equal(0, rounds);
                    reloading = true;
                    break;
                case DummyEventKind.ReloadCompleted:
                    (reloading, rounds) = (false, magazine);
                    if (count > 0 && until <= entry.Time) { until = entry.Time + seconds; }
                    break;
                default: break;
            }
        }
        To(fight.Duration);
        // One weapon's ends fall on reloads, which run on; the other's as it fires.
        Assert.Equal((refilled, !refilled), (refills > 0, reloadOver));
        Assert.Equal(held, fight.TimedTriggerUptime[PointKey].Seconds, 6);
        Assert.Equal(stackSeconds / fight.Duration, fight.TimedTriggerUptime[PointStacks].MeanStacks!.Value, 6);
        // The bonus shows, and the user's settings don't.
        var undriven = PointPack(rule => rule with { WeaponTags = ["weapon_type_pistol"], RefillOnSwap = false });
        Assert.True(fight.WeaponDps.Mean > PointFight(undriven, build, fire: fire).WeaponDps.Mean);
        Assert.Equal(fight.WeaponDps.Mean, PointFight(pack, build, fire: fire, settings: [(PointKey, "true"), (PointStacks, "50")]).WeaponDps.Mean);
        // The end's refill saves reloads.
        var without = PointFight(PointPack(rule => rule with { RefillAtEnd = false }), build, fire: fire);
        Assert.True(refilled ? fight.Reloads < without.Reloads : fight.Reloads == without.Reloads);
    }

    [Fact]
    public void TheBonusKeepsItsStacksAndABuffSpendsOnlyFromOff()
    {
        var rules = new[] { PointGain, PointBonus with { Duration = 20, DurationStat = "" } };
        IReadOnlySet<string> rifle = new HashSet<string> { "weapon_type_rifle" }, smg = new HashSet<string> { "weapon_type_smg" };
        var state = new TimedBuffState(rules);
        (string? Active, string Stacks) At(double time) => state.Context(Empty0, time) is var context ? (context.GetValueOrDefault(PointKey), context[PointStacks]) : default;
        // A reload without stacks does nothing; another class gains none.
        Assert.False(state.Fire("reload_end", 0, weaponTags: rifle));
        Assert.Null(state.NextEnd);
        state.Fire("hit_pellet", 1, weaponTags: smg);
        Assert.Equal((null, "0"), At(1));
        for (var shot = 0; shot < 3; shot++) { state.Fire("hit_pellet", 2 + shot, weaponTags: rifle); }
        Assert.Equal((null, "3"), At(4));
        state.Fire("reload_end", 5, weaponTags: rifle);
        // On: the stacks stay, hits add none, and another reload neither restarts it nor moves its end.
        state.Fire("hit_pellet", 6, weaponTags: rifle);
        state.Fire("reload_end", 10, weaponTags: rifle);
        Assert.Equal(("true", "3"), At(24.9));
        Assert.Equal(25, state.NextEnd);
        // At its end the stacks go, a hit then starts a new count, and the end is taken once.
        Assert.Equal((null, "0"), At(25));
        Assert.True(state.TakeEnds(25));
        Assert.False(state.TakeEnds(25));
        Assert.Null(state.NextEnd);
        state.Fire("hit_pellet", 25, weaponTags: rifle);
        Assert.Equal((null, "1"), At(25));
        state.Fire("reload_end", 26, weaponTags: rifle);
        Assert.Equal(46, state.NextEnd);
        // A swap ends it and takes the stacks, with no end to refill, though it's from another class.
        state.Fire("swap", 30, weaponTags: smg);
        Assert.Equal((null, "0"), At(30));
        Assert.Null(state.NextEnd);
        state.Fire("hit_pellet", 31, weaponTags: rifle);
        state.Fire("reload_end", 32, weaponTags: rifle);
        Assert.Equal(("true", "1"), At(32));
        Assert.Equal(52, state.NextEnd);
        // A swap with the bonus off clears the count.
        state = new TimedBuffState(rules);
        state.Fire("hit_pellet", 1, weaponTags: rifle);
        state.Fire("swap", 2, weaponTags: rifle);
        Assert.Equal((null, "0"), At(2));
    }

    [Fact]
    public void ASwapRefillsTheRiflePutAway()
    {
        // Swapping when a magazine empties, a rifle and a pistol: the rifle comes back full, so it's never reloaded, and the pistol is, as without the
        // refill both are. Nothing starts the bonus, as every swap clears the stacks and a reload is only the pistol's.
        var pack = PointPack();
        var build = PointBuild(pack.Pack).WithEquipment("sidearm", "sidearm_d50");
        var fight = PointFight(pack, build, second: "sidearm");
        var held = PointFight(PointPack(rule => rule with { RefillOnSwap = false }), build, second: "sidearm");
        string[] Reloaded(DummyFightResult result) => [.. result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.ReloadStarted).Select(entry => entry.WeaponSlot).Distinct()];
        Assert.Equal(["sidearm"], Reloaded(fight));
        Assert.Equal(["primary_weapon", "sidearm"], Reloaded(held).Order(StringComparer.Ordinal));
        Assert.Equal(0, fight.TimedTriggerUptime[PointKey].Seconds);
        Assert.True(fight.TimedTriggerUptime[PointStacks].MeanStacks > 0);
        // Without the set nothing is refilled.
        Assert.Contains("primary_weapon", Reloaded(PointFight(pack, SetBuild(pack.Pack, PointSet, 3, "primary_weapon_classic_m1a").WithEquipment("sidearm", "sidearm_d50"), second: "sidearm")));
    }

    [Fact]
    public void AMarksmanRifleGainsAndIsRefilledToo()
    {
        // The G28: its hits add stacks, a reload spends them, and swapping when empty with a pistol it comes back full and never reloads.
        var pack = PointPack();
        var alone = PointFight(pack, PointBuild(pack.Pack, "primary_weapon_g28"));
        Assert.True(alone.TimedTriggerUptime[PointStacks].MeanStacks > 1);
        Assert.True(alone.TimedTriggerUptime[PointKey].Seconds > 20);
        var swapping = PointFight(pack, PointBuild(pack.Pack, "primary_weapon_g28").WithEquipment("sidearm", "sidearm_d50"), second: "sidearm");
        Assert.DoesNotContain(swapping.FirstFightEvents, entry => entry.Kind == DummyEventKind.ReloadStarted && entry.WeaponSlot == "primary_weapon");
    }

    [Fact]
    public void UnderARotationTheBonusRunsBetweenSwapsAndItsEndRefillsTheWeaponInHand()
    {
        // Swapping after kills, on a target that outlives the fight: the rifle reloads, the bonus runs, and its end refills the rifle.
        static CompiledPackExpressions Lasting(CompiledPackExpressions fought) => Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(fought.Pack with
        { Stats = [.. fought.Pack.Stats.Select(stat => stat.ID == "enemy_target_health" ? stat with { Formula = "1000000000" } : stat)] }).Compiled);
        var pack = PointPack();
        var build = PointBuild(pack.Pack, "primary_weapon_acr_ss").WithEquipment("sidearm", "sidearm_d50");
        DummyFightResult Fight(CompiledPackExpressions fought) => PointFight(Lasting(fought), build, second: "sidearm", mode: WeaponSwapMode.AfterKill);
        var fight = Fight(pack);
        Assert.DoesNotContain(fight.FirstFightEvents, entry => entry.Kind == DummyEventKind.SwapStarted);
        var alone = PointFight(Lasting(pack), build);
        Assert.Equal((alone.Reloads, alone.TimedTriggerUptime[PointKey].Seconds), (fight.Reloads, fight.TimedTriggerUptime[PointKey].Seconds));
        Assert.True(fight.Reloads < Fight(PointPack(rule => rule with { RefillAtEnd = false })).Reloads);
        // Two rifles swapping when empty: each comes back full, so neither reloads and no bonus starts.
        var rifles = build.WithEquipment("secondary_weapon", "secondary_weapon_classic_m1a");
        var both = PointFight(pack, rifles, second: "secondary_weapon");
        Assert.Equal((0, 0.0), (both.Reloads, both.TimedTriggerUptime[PointKey].Seconds));
        // With kills to swap on, no bonus lasts past a swap: it's on no longer than from each finished reload of the rifle to the next swap.
        var swaps = PointFight(pack, build, second: "sidearm", mode: WeaponSwapMode.AfterKill, target: "3");
        var (on, since) = (0.0, double.NaN);
        foreach (var entry in swaps.FirstFightEvents.OrderBy(entry => entry.Time))
        {
            if (entry.Kind == DummyEventKind.ReloadCompleted && entry.WeaponSlot == "primary_weapon" && double.IsNaN(since)) { since = entry.Time; }
            if (entry.Kind != DummyEventKind.SwapStarted || double.IsNaN(since)) { continue; }
            on += entry.Time - since;
            since = double.NaN;
        }
        if (!double.IsNaN(since)) { on += swaps.Duration - since; }
        Assert.True(swaps.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.SwapStarted) > 5);
        Assert.InRange(swaps.TimedTriggerUptime[PointKey].Seconds, double.Epsilon, on);
    }

    [Fact]
    public void ABonusEndingBeforeAPlayersStatusTickLandsFirst()
    {
        // The nail gun's hits bleed the player (target 5): ticks on the player and its damaged events fall around the bonus's ends, which still land in order.
        var pack = PointPack();
        var (ticks, on) = (0, 0.0);
        foreach (var (weapon, rate, seed) in new[] { "primary_weapon_classic_m1a", "primary_weapon_acr_ss" }.SelectMany(weapon => new[] { "20", "50" }
            .SelectMany(rate => Enumerable.Range(1, 10).Select(seed => (weapon, rate, (ulong)seed)))))
        {
            var fight = DummyWeaponSimulator.RunAgainstTargets(pack, PointBuild(pack.Pack, weapon),
                Context.Add("enemy_target", "5").Add("enemy_difficulty", "1").Add("enemy_hit_rate", rate).Add("practical_hit_rate", "100"),
                new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 5, Seed = seed, DriveSimpleBuffs = true, IncludeIncoming = true, CaptureFirstFightEvents = true },
                cancellationToken: TestContext.Current.CancellationToken);
            ticks += fight.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.PlayerStatusTick);
            on += fight.TimedTriggerUptime[PointKey].Seconds;
        }
        Assert.True(ticks > 0 && on > 0);
    }
}
