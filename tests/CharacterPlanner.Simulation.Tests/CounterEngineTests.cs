using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string CounterKey = "counter_buff_group", CounterTalent = "gear_talent_counter";

    private protected static readonly SimSwapCycle CounterRow = new()
    {
        Talent = CounterTalent,
        Key = CounterKey,
        Values = ["offense", "handling"],
        Slots = ["primary_weapon", "secondary_weapon"],
        Duration = 12,
        Refill = "handling"
    };
}

/// <summary>
/// ADR 0060 stages 3a and 3b: Counter's groups (<see cref="SimSwapCycle"/>). In driven fights with a weapon rotation each swap drawing the
/// primary or secondary steps offense, handling, offense, ..., each held 12 s or until the next step, none before the first; a swap to the
/// sidearm does nothing; entering handling refills the drawn weapon. Other fights keep the user's setting.
/// </summary>
public sealed class CounterEngineTests : FightTests
{
    [Fact]
    public void ASwapCycleStepsAtSwapsIntoItsSlotsAndKeepsItsPlace()
    {
        var state = new SwapCycleState([CounterRow]);
        Assert.Equal(("", double.PositiveInfinity), (state.Value(0), state.Due));
        // A swap to the sidearm steps nothing; one to the secondary gives offense for 12 s.
        Assert.False(state.Swap(1, "sidearm"));
        Assert.Equal("", state.Value(0));
        Assert.False(state.Swap(2, "secondary_weapon"));
        Assert.Equal(("offense", 14d), (state.Value(0), state.Due));
        // The sidearm again ends nothing; the primary gives handling, which refills.
        Assert.False(state.Swap(3, "sidearm"));
        Assert.Equal(("offense", 14d), (state.Value(0), state.Due));
        Assert.True(state.Swap(5, "primary_weapon"));
        Assert.Equal(("handling", 17d), (state.Value(0), state.Due));
        // It runs out at 17 s; the order is kept, so the next step is offense.
        state.Advance(16.9);
        Assert.Equal("handling", state.Value(0));
        state.Advance(17);
        Assert.Equal(("", double.PositiveInfinity), (state.Value(0), state.Due));
        Assert.False(state.Swap(20, "secondary_weapon"));
        Assert.Equal("offense", state.Context(ImmutableDictionary<string, string>.Empty)[CounterKey]);
        var (key, values) = Assert.Single(state.Measure(25));
        Assert.Equal(CounterKey, key);
        Assert.Equal((8d, 12d), (values["offense"], values["handling"]));
    }

    private static CompiledPackExpressions CounterPack(SimSwapCycle? row = null, bool rows = true)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with { Simulation = pack.Simulation with { SwapCycles = rows ? [row ?? CounterRow] : [] } };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult CounterFight(CompiledPackExpressions pack, string setting = "", bool rotate = true, bool driven = true,
        string second = "secondary_weapon", WeaponSwapMode mode = WeaponSwapMode.WhenEmpty, int iterations = 1)
    {
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_acr").WithEquipment("secondary_weapon", "secondary_weapon_acr")
            .WithEquipment("sidearm", "sidearm_m1911").WithEquipment("holster", "holster_centurion_scabbard").WithTalentSelection("holster", "talent", CounterTalent);
        var context = ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1")
            .Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add(CounterKey, setting);
        DummyFightOptions options = new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = iterations,
            Seed = 1,
            DriveSimpleBuffs = driven,
            Rotation = rotate ? new(second, mode) : null,
            CaptureFirstFightEvents = true
        };
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken);
    }

    // The groups' seconds replayed from a fight's swaps: each swap drawing a listed slot steps the cycle, held 12 s or until the next step.
    private static (double Offense, double Handling, int Steps) CounterReplay(DummyFightResult result, string second)
    {
        var swaps = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SwapStarted).OrderBy(e => e.Time)
            .Select(e => (e.Time, Drawn: e.WeaponSlot == "primary_weapon" ? second : "primary_weapon"))
            .Where(swap => swap.Drawn is "primary_weapon" or "secondary_weapon").Select(swap => swap.Time).ToArray();
        var (offense, handling) = (0d, 0d);
        for (var step = 0; step < swaps.Length; step++)
        {
            var end = Math.Min(Math.Min(swaps[step] + 12, step + 1 < swaps.Length ? swaps[step + 1] : double.PositiveInfinity), 60);
            if (step % 2 == 0) { offense += end - swaps[step]; } else { handling += end - swaps[step]; }
        }
        return (offense, handling, swaps.Length);
    }

    [Theory]
    [InlineData(WeaponSwapMode.WhenEmpty)]
    [InlineData(WeaponSwapMode.AfterKill)]
    public void InAFightEachSwapToThePrimaryOrSecondaryStepsTheGroups(WeaponSwapMode mode)
    {
        var result = CounterFight(CounterPack(), mode: mode);
        var (offense, handling, steps) = CounterReplay(result, "secondary_weapon");
        Assert.True(steps > 3, $"only {steps} steps");
        var uptime = result.CyclePhaseUptime[CounterKey];
        Assert.Equal(offense, uptime["offense"].Seconds, 6);
        Assert.Equal(handling, uptime["handling"].Seconds, 6);
        Assert.Equal(offense + handling, result.TimedTriggerUptime[CounterKey].Seconds, 6);
        Assert.Contains(result.Limitations, note => note.StartsWith("Counter's counter_buff_group steps through offense, handling in turn at each swap to Primary Weapon or Secondary Weapon", StringComparison.Ordinal));
        Assert.Contains("Set from the swaps, not chosen: Counter bonus group.", result.Coverage.InputBasis, StringComparison.Ordinal);
        // The groups raise the damage over none.
        Assert.True(result.WeaponDps.Mean > CounterFight(CounterPack(rows: false), mode: mode).WeaponDps.Mean);
        // The refill never adds reloads: swapping after kills, the drawn weapon may not be empty, and is topped up all the same.
        var plain = CounterFight(CounterPack(CounterRow with { Refill = "" }), mode: mode);
        Assert.True(result.FirstFightEvents.Count(e => e.Kind == DummyEventKind.ReloadStarted) <= plain.FirstFightEvents.Count(e => e.Kind == DummyEventKind.ReloadStarted));
    }

    [Fact]
    public void SeveralFightsAverageTheGroupsTime()
    {
        // Three fights: each value's time is the fights' mean, its fraction that over the duration, and the key's time on their sum.
        var result = CounterFight(CounterPack(), iterations: 3);
        var uptime = result.CyclePhaseUptime[CounterKey];
        Assert.True(uptime["offense"].Seconds > 0 && uptime["handling"].Seconds > 0);
        Assert.Equal(uptime["offense"].Seconds / 60, uptime["offense"].Fraction, 9);
        Assert.Equal(uptime["offense"].Seconds + uptime["handling"].Seconds, result.TimedTriggerUptime[CounterKey].Seconds, 6);
        // The captured events are the first fight's, which is the one-fight run's.
        var first = CounterReplay(result, "secondary_weapon");
        var single = CounterFight(CounterPack()).CyclePhaseUptime[CounterKey];
        Assert.Equal(first.Offense, single["offense"].Seconds, 6);
    }

    [Fact]
    public void ASwapToTheSidearmStepsNothingAndTheGroupRunsOn()
    {
        var result = CounterFight(CounterPack(), second: "sidearm");
        var (offense, handling, steps) = CounterReplay(result, "sidearm");
        // Only the swaps back to the primary step, so there are about half as many steps as swaps.
        var swaps = result.FirstFightEvents.Count(e => e.Kind == DummyEventKind.SwapStarted);
        Assert.True(steps > 1 && steps < swaps, $"{steps} steps of {swaps} swaps");
        var uptime = result.CyclePhaseUptime[CounterKey];
        Assert.Equal(offense, uptime["offense"].Seconds, 6);
        Assert.Equal(handling, uptime["handling"].Seconds, 6);
    }

    [Fact]
    public void EnteringHandlingRefillsTheDrawnWeaponAtItsRaisedSize()
    {
        // Swapping when empty, the weapon drawn on handling's steps (the primary, emptied before) is refilled at once, not reloaded on
        // arrival, and holds half as many rounds again as the secondary drawn full on offense's.
        int ShotsAfter(DummyFightResult fight, int swap)
        {
            var events = fight.FirstFightEvents.OrderBy(e => e.Time).ToArray();
            var starts = events.Select((e, index) => (e, index)).Where(pair => pair.e.Kind == DummyEventKind.SwapStarted).Select(pair => pair.index).ToArray();
            return events.Skip(starts[swap]).TakeWhile((e, index) => index == 0 || e.Kind != DummyEventKind.SwapStarted).Count(e => e.Kind == DummyEventKind.Shot);
        }
        int ArrivalReloads(DummyFightResult fight) => fight.FirstFightEvents.Count(e => e.Kind == DummyEventKind.ReloadStarted);
        var refilled = CounterFight(CounterPack());
        Assert.Equal(ShotsAfter(refilled, 0) * 3 / 2, ShotsAfter(refilled, 1));
        var plain = CounterFight(CounterPack(CounterRow with { Refill = "" }));
        Assert.True(ArrivalReloads(refilled) < ArrivalReloads(plain), $"{ArrivalReloads(refilled)} reloads against {ArrivalReloads(plain)}");
        // Without the refill the reload on arrival loads the raised magazine too, a reload later.
        Assert.Equal(ShotsAfter(plain, 0) * 3 / 2, ShotsAfter(plain, 1));
        Assert.True(refilled.WeaponDps.Mean > plain.WeaponDps.Mean);
    }

    [Fact]
    public void OtherFightsKeepTheirCounterSetting()
    {
        foreach (var (rotate, driven) in new[] { (false, true), (true, false) })
        {
            var result = CounterFight(CounterPack(), setting: "offense", rotate: rotate, driven: driven);
            Assert.DoesNotContain(CounterKey, result.TimedTriggerUptime.Keys);
            Assert.DoesNotContain(CounterKey, result.CyclePhaseUptime.Keys);
            if (driven) { Assert.Contains(result.Limitations, note => note == "Counter's counter_buff_group follows the swaps only in driven fights with a weapon rotation; here the user's settings stand"); }
            Assert.Equal(CounterFight(CounterPack(rows: false), setting: "offense", rotate: rotate, driven: driven).WeaponDps.Mean, result.WeaponDps.Mean);
        }
    }

    [Fact]
    public void ASkillUseCantWaitOnASwapCycle()
    {
        var pack = CounterPack();
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_acr").WithEquipment("secondary_weapon", "secondary_weapon_acr")
            .WithEquipment("holster", "holster_centurion_scabbard").WithTalentSelection("holster", "talent", CounterTalent).WithActiveSkillSelection("skill_slot_1", "skill_assault_turret");
        var error = Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(pack, build,
            ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1"), new()
            {
                Duration = 10,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeSkills = true,
                IncludeIncoming = true,
                Rotation = new("secondary_weapon"),
                SkillUse = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = CounterKey })
            }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("skill-use-unsupported", error.Code);
        Assert.EndsWith(CounterKey, error.Message, StringComparison.Ordinal);
    }
}
