using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    // Two rows' fields, JSON for their lists (an ImmutableArray compares by reference).
    private protected static void SameRow<T>(T want, T got) =>
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(want), System.Text.Json.JsonSerializer.Serialize(got));
}

/// <summary>
/// ADR 0056: counts for two skill slots on a fixed clock (Alternating Current), R213's schedule: the first slot 1 a second to 10, holding it
/// about 11 s, then 1 a second down to 0 and there to the period's end; the second half a period (20 s) behind; a lone skill keeps 10. In
/// driven fights with skills each slot's skill reads its own count at its reads. The committed pack carries the row since r216.candidate.1
/// (R216); these tests put it in or take it out.
/// </summary>
public sealed class SkillClockTests : FightTests
{
    private const string AlternatingCurrent = "gear_talent_alternating_current", AlternatingKey = "alternating_current_stacks";

    private static readonly SimSkillClock AlternatingRow = new()
    {
        Talent = AlternatingCurrent,
        Key = AlternatingKey,
        Every = 1,
        Max = 10,
        Hold = 11,
        Slots = ["skill_slot_1", "skill_slot_2"]
    };

    [Fact]
    public void TheCommittedPackCarriesAlternatingCurrentsRow()
    {
        var rows = CommittedPack().Pack.Simulation.SkillClocks;
        Assert.Single(rows);
        SameRow(AlternatingRow, rows[0]);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 1, 0)]
    [InlineData(9.5, 9, 0)]
    [InlineData(10, 10, 0)]
    [InlineData(20.9, 10, 0)]
    [InlineData(21, 9, 1)]
    [InlineData(25, 5, 5)]
    [InlineData(29, 1, 9)]
    [InlineData(30, 0, 10)]
    [InlineData(40.5, 0, 10)]
    [InlineData(41, 1, 9)]
    [InlineData(50, 10, 0)]
    [InlineData(61, 9, 1)]
    public void TheClockFollowsR213sSchedule(double time, int first, int second)
    {
        Assert.Equal(40, AlternatingRow.Period, 9);
        Assert.Equal(first, SkillClock.Count(AlternatingRow, 0, false, time));
        Assert.Equal(second, SkillClock.Count(AlternatingRow, 1, false, time));
    }

    [Fact]
    public void TheTwoSlotsHoldTenFromTenSecondsOnAndAFiveMeanEach()
    {
        for (var time = 10.0; time < 400; time += 0.25)
        { Assert.Equal(10, SkillClock.Count(AlternatingRow, 0, false, time) + SkillClock.Count(AlternatingRow, 1, false, time)); }
        // Over whole periods from 0, the first slot's mean is 5; the second, starting at 0, has its first half period at 0.
        var (_, first) = SkillClock.Measure(AlternatingRow, 0, false, 400);
        Assert.Equal(5, first / 400, 9);
        var (_, second) = SkillClock.Measure(AlternatingRow, 1, false, 420);
        Assert.Equal(5, second / 400, 9);
    }

    [Fact]
    public void ALoneSkillKeepsTheCapOnceReached()
    {
        Assert.Equal(0, SkillClock.Count(AlternatingRow, 1, true, 0));
        Assert.Equal(5, SkillClock.Count(AlternatingRow, 1, true, 5.5));
        Assert.Equal(10, SkillClock.Count(AlternatingRow, 1, true, 10));
        Assert.Equal(10, SkillClock.Count(AlternatingRow, 0, true, 300));
    }

    private static CompiledPackExpressions ClockPack(bool clocked)
    {
        var pack = CommittedPack().Pack;
        pack = pack with { Simulation = pack.Simulation with { SkillClocks = clocked ? [AlternatingRow] : [] } };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    private static DummyFightResult AlternatingFight(CompiledPackExpressions pack, string setting, string first, string? second = null, bool withSkills = true,
        double? firstAfter = null)
    {
        var build = WithTalent(pack.Pack, Equip(pack.Pack, "primary_weapon_acr"), AlternatingCurrent).WithActiveSkillSelection("skill_slot_1", first);
        if (second is not null) { build = build.WithActiveSkillSelection("skill_slot_2", second); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0")
                .SetItem(AlternatingKey, setting),
            new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = withSkills,
                CaptureFirstFightEvents = true,
                SkillUse = firstAfter is { } seconds
                    ? System.Collections.Immutable.ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.AfterSeconds, Seconds = seconds })
                    : System.Collections.Immutable.ImmutableDictionary<string, SkillUseCondition>.Empty
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static double SkillDamage(DummyFightResult result) => result.SkillDps?.Total.Mean ?? 0;

    [Fact]
    public void ALiveRateReadsItsSlotsCountAtEachBatch()
    {
        // The Assault Turret reads at each batch: with the clock, between no stacks and ten throughout.
        var clocked = AlternatingFight(ClockPack(true), "10", "skill_assault_turret", "skill_explosive_sticky_bomb");
        var none = AlternatingFight(ClockPack(false), "0", "skill_assault_turret", "skill_explosive_sticky_bomb");
        var full = AlternatingFight(ClockPack(false), "10", "skill_assault_turret", "skill_explosive_sticky_bomb");
        Assert.True(SkillDamage(clocked) > SkillDamage(none) && SkillDamage(clocked) < SkillDamage(full), $"{SkillDamage(none)} < {SkillDamage(clocked)} < {SkillDamage(full)}");
        // Each slot holding a skill reports its count: over 60 s, slot 1 has stacks from 1 s to 30 s and from 41 s; slot 2 from 21 s to 50 s.
        var first = clocked.TimedTriggerUptime[AlternatingKey + "@skill_slot_1"];
        var second = clocked.TimedTriggerUptime[AlternatingKey + "@skill_slot_2"];
        Assert.Equal(29 + 19, first.Seconds, 6);
        Assert.Equal(29, second.Seconds, 6);
        Assert.Contains(clocked.Limitations, note => note.Contains("Alternating Current's stacks follow a fixed clock", StringComparison.Ordinal));
        Assert.Contains("Set for each skill slot from a clock, not chosen", clocked.Coverage.InputBasis, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "0")] // the first slot's count at 0 s
    [InlineData(15, "10")] // and at 15 s, held at its cap
    public void ASkillReadsItsSlotsCountAsItDeploys(double after, string asSet)
    {
        // A sticky bomb used once, in the first slot: it takes its slot's count as it deploys, as with the setting at that count, whatever
        // the user set.
        static double Bomb(DummyFightResult result) => result.FirstFightEvents.Where(entry => entry.WeaponSlot == "skill_slot_1" && entry.Damage > 0).Sum(entry => entry.Damage);
        // The second slot holds the Scanner Pulse, which steps aside: the clock alternates, and nothing else hits the target.
        var clocked = AlternatingFight(ClockPack(true), after == 0 ? "10" : "0", "skill_explosive_sticky_bomb", "skill_scanner_pulse", firstAfter: after == 0 ? null : after);
        var set = AlternatingFight(ClockPack(false), asSet, "skill_explosive_sticky_bomb", "skill_scanner_pulse", firstAfter: after == 0 ? null : after);
        Assert.True(Bomb(clocked) > 0);
        Assert.Equal(Bomb(set), Bomb(clocked), 6);
    }

    [Fact]
    public void EachSlotReadsItsOwnCount()
    {
        // Over 60 s the first slot holds more stacks than the second (it starts at once, the second 20 s later): the turret deals more there.
        var first = AlternatingFight(ClockPack(true), "0", "skill_assault_turret", "skill_explosive_sticky_bomb");
        var second = AlternatingFight(ClockPack(true), "0", "skill_explosive_sticky_bomb", "skill_assault_turret");
        static double Turret(DummyFightResult result, string slot) => result.FirstFightEvents.Where(entry => entry.WeaponSlot == slot && entry.Damage > 0).Sum(entry => entry.Damage);
        Assert.True(Turret(first, "skill_slot_1") > Turret(second, "skill_slot_2"), $"{Turret(first, "skill_slot_1")} > {Turret(second, "skill_slot_2")}");
    }

    [Fact]
    public void ASkillSteppingAsideStillHoldsItsSlot()
    {
        // The Scanner Pulse steps aside in fights but holds its slot: the turret alternates as with two skills, not as a lone skill.
        var result = AlternatingFight(ClockPack(true), "0", "skill_assault_turret", "skill_scanner_pulse");
        Assert.Equal(29 + 19, result.TimedTriggerUptime[AlternatingKey + "@skill_slot_1"].Seconds, 6);
        Assert.True(result.TimedTriggerUptime.ContainsKey(AlternatingKey + "@skill_slot_2"));
        Assert.Contains(result.Limitations, note => note.Contains("Alternating Current's stacks", StringComparison.Ordinal) && note.Contains("20 s behind", StringComparison.Ordinal));
    }

    [Fact]
    public void ASkillUseCantWaitOnTheClock()
    {
        var pack = ClockPack(true);
        var build = WithTalent(pack.Pack, Equip(pack.Pack, "primary_weapon_acr"), AlternatingCurrent).WithActiveSkillSelection("skill_slot_1", "skill_assault_turret");
        var options = new DummyFightOptions
        {
            Duration = 10,
            Mode = SimulationMode.Random,
            Iterations = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = true,
            IncludeSkills = true,
            SkillUse = System.Collections.Immutable.ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = AlternatingKey })
        };
        Assert.Equal("skill-use-unsupported", Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"), options,
            cancellationToken: TestContext.Current.CancellationToken)).Code);
    }

    [Fact]
    public void ALoneSkillKeepsTenAndFightsWithoutSkillsKeepTheSetting()
    {
        var lone = AlternatingFight(ClockPack(true), "0", "skill_assault_turret");
        Assert.Equal(10 * 50 + 45, lone.TimedTriggerUptime[AlternatingKey + "@skill_slot_1"].MeanStacks!.Value * 60, 6);
        Assert.False(lone.TimedTriggerUptime.ContainsKey(AlternatingKey + "@skill_slot_2"));
        Assert.Contains(lone.Limitations, note => note.Contains("with one skill it keeps 10 from 10 s on", StringComparison.Ordinal));
        var without = AlternatingFight(ClockPack(true), "10", "skill_assault_turret", withSkills: false);
        Assert.DoesNotContain(without.TimedTriggerUptime.Keys, key => key.StartsWith(AlternatingKey, StringComparison.Ordinal));
        Assert.Contains(without.Limitations, note => note.Contains("Without skills in the fight, Alternating Current keeps its setting", StringComparison.Ordinal));
    }
}
