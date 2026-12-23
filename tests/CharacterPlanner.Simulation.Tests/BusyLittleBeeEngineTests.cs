using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string BeeKey = "busy_little_bee_stacks", BeeTalent = "weapon_talent_busy_little_bee";
}

/// <summary>
/// ADR 0059 stage 3d: Busy Little Bee's count (<see cref="SimSwapStacks"/>). In driven fights with a weapon rotation the Bee counts the
/// enemies it hits, each once until the count clears, up to 10; a swap away from it cashes the count in as a 10 s bonus holding it, and
/// clears it. Other fights keep the user's setting.
/// </summary>
public sealed class BusyLittleBeeEngineTests : FightTests
{
    private static readonly SimSwapStacks BeeRow = new() { Talent = BeeTalent, Key = BeeKey, Max = 10, Duration = 10 };

    [Fact]
    public void ASwapCountCountsEnemiesOnceAndCashesInAtASwapAway()
    {
        var state = new SwapStacksState([BeeRow with { Max = 3 }]);
        HashSet<string> bee = [BeeTalent], other = ["other"];
        // A, B, A: two enemies. Another weapon's hit on C counts nothing.
        state.Hit((0, 0), bee);
        state.Hit((1, 0), bee);
        state.Hit((0, 0), bee);
        state.Hit((2, 0), other);
        Assert.Equal(2, state.Count(0));
        // The same place with a later arrival is another enemy; the cap holds.
        state.Hit((0, 5), bee);
        state.Hit((3, 0), bee);
        Assert.Equal(3, state.Count(0));
        // A swap away from another weapon does nothing; one away from the Bee cashes in.
        Assert.False(state.Swap(6, other));
        Assert.Equal(0, state.Value(0));
        Assert.True(state.Swap(7, bee));
        Assert.Equal((0, 3, 17d), (state.Count(0), state.Value(0), state.Due));
        Assert.Equal("3", state.Context(ImmutableDictionary<string, string>.Empty)[BeeKey]);
        // While it runs nothing counts, and a swap does nothing.
        state.Hit((4, 0), bee);
        Assert.False(state.Swap(8, bee));
        Assert.Equal((0, 3), (state.Count(0), state.Value(0)));
        // It ends at 17 s; the enemies hit before count again.
        state.Advance(16.9);
        Assert.Equal(3, state.Value(0));
        state.Advance(17);
        Assert.Equal((0, double.PositiveInfinity), (state.Value(0), state.Due));
        state.Hit((0, 0), bee);
        Assert.Equal(1, state.Count(0));
        // With no count a swap starts nothing.
        Assert.False(new SwapStacksState([BeeRow]).Swap(1, bee));
        var (key, seconds, stacked) = Assert.Single(state.Measure(20));
        Assert.Equal((BeeKey, 10d, 30d), (key, seconds, stacked));
    }

    private static CompiledPackExpressions BeePack(bool rows = true)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with { Simulation = pack.Simulation with { SwapStacks = rows ? [BeeRow] : [] } };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult BeeFight(CompiledPackExpressions pack, string setting = "0", bool rotate = true, bool driven = true,
        WeaponSwapMode mode = WeaponSwapMode.WhenEmpty, bool beeFirst = true, bool dummy = false)
    {
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_acr").WithEquipment("sidearm", "sidearm_busy_little_bee")
            .WithTalentSelection("sidearm", "talent", BeeTalent);
        var context = ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, beeFirst ? "sidearm" : "primary_weapon").Add("enemy_target", "1")
            .Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add(BeeKey, setting);
        DummyFightOptions options = new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = driven,
            Rotation = rotate ? new(beeFirst ? "primary_weapon" : "sidearm", mode) : null,
            CaptureFirstFightEvents = true
        };
        return dummy ? DummyWeaponSimulator.Run(pack, build, context, options, TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // the ACR first: its hits, with no bonus running, count nothing
    public void InAFightTheBeesHitsBuildAndASwapAwayCashesIn(bool beeFirst)
    {
        var result = BeeFight(BeePack(), beeFirst: beeFirst);
        // Events are recorded as they're scheduled, so in time order (stable) first.
        var events = result.FirstFightEvents.OrderBy(e => e.Time).ToArray();
        // Replay from the fight's own events. Enemies come one at a time, so each arrival is a new enemy: the Bee's landed shots count
        // the enemy then in front of it, once, while no bonus runs; a swap away from the Bee with a count starts a 10 s bonus holding it.
        var (enemy, count, value, until, stacked, bonuses) = (0, 0, 0, double.NegativeInfinity, 0d, 0);
        var counted = new HashSet<int>();
        foreach (var e in events)
        {
            if (value > 0 && until < e.Time) { stacked += value * 10; (value, count) = (0, 0); counted.Clear(); }
            if (e.Kind == DummyEventKind.TargetArrived) { enemy++; }
            else if (e.Kind == DummyEventKind.Shot && e.WeaponSlot == "sidearm" && e.Damage > 0 && value == 0 && count < 10 && counted.Add(enemy)) { count++; }
            else if (e.Kind == DummyEventKind.SwapStarted && e.WeaponSlot == "sidearm" && value == 0 && count > 0)
            { (value, until, count, bonuses) = (count, e.Time + 10, 0, bonuses + 1); counted.Clear(); }
        }
        if (value > 0) { stacked += value * (Math.Min(until, 60) - (until - 10)); }
        Assert.True(bonuses > 1, $"only {bonuses} bonuses");
        Assert.True(stacked / 60 > 0.5, $"a mean of {stacked / 60}");
        Assert.Equal(stacked / 60, result.TimedTriggerUptime[BeeKey].MeanStacks!.Value, 6);
        Assert.Contains(result.Limitations, note => note.StartsWith("Busy Little Bee counts the enemies its weapon hits, each once until the count clears, up to 10", StringComparison.Ordinal));
        Assert.Contains("Set from a weapon's hits and swaps, not chosen: Busy Little Bee Stacks.", result.Coverage.InputBasis, StringComparison.Ordinal);
        // The bonus raises the damage over the setting 0's.
        Assert.True(result.WeaponDps.Mean > BeeFight(BeePack(rows: false), beeFirst: beeFirst).WeaponDps.Mean);
    }

    [Fact]
    public void OtherFightsKeepTheirBeeSetting()
    {
        foreach (var (rotate, driven) in new[] { (false, true), (true, false) })
        {
            var result = BeeFight(BeePack(), setting: "4", rotate: rotate, driven: driven);
            Assert.DoesNotContain(BeeKey, result.TimedTriggerUptime.Keys);
            // A driven fight without a rotation names the talent; fights not driven keep every assumption, and say so once.
            if (driven) { Assert.Contains(result.Limitations, note => note == "Busy Little Bee's busy_little_bee_stacks follows the weapon's hits and swaps only in driven fights with a weapon rotation; here the user's settings stand"); }
            Assert.Equal(BeeFight(BeePack(rows: false), setting: "4", rotate: rotate, driven: driven).WeaponDps.Mean, result.WeaponDps.Mean);
        }
        // Against the dummy, one enemy that never goes, the setting stands too, with a note.
        var dummy = BeeFight(BeePack(), setting: "4", dummy: true);
        Assert.DoesNotContain(BeeKey, dummy.TimedTriggerUptime.Keys);
        Assert.Contains(dummy.Limitations, note => note == "Busy Little Bee's busy_little_bee_stacks counts enemies only in fights against targets; against the dummy the user's settings stand");
        Assert.Equal(BeeFight(BeePack(rows: false), setting: "4", dummy: true).WeaponDps.Mean, dummy.WeaponDps.Mean);
    }

    [Fact]
    public void ASkillUseCantWaitOnASwapCount()
    {
        var pack = BeePack();
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_acr").WithEquipment("sidearm", "sidearm_busy_little_bee")
            .WithTalentSelection("sidearm", "talent", BeeTalent).WithActiveSkillSelection("skill_slot_1", "skill_assault_turret");
        var error = Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(pack, build,
            ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "sidearm").Add("enemy_target", "1").Add("enemy_difficulty", "1"), new()
            {
                Duration = 10,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeSkills = true,
                IncludeIncoming = true,
                Rotation = new("primary_weapon"),
                SkillUse = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = BeeKey })
            }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("skill-use-unsupported", error.Code);
        Assert.EndsWith(BeeKey, error.Message, StringComparison.Ordinal);
    }
}
