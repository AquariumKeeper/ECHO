using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static bool Taken(DummyEvent e) => e.Kind is DummyEventKind.EnemyHit or DummyEventKind.PlayerStatusTick && e.Damage > 0;

    // Whether a hit was given back: repairs at its time, to armor and health, of its whole damage (there's no bonus armor in these fights,
    // and nothing else repairs).
    private protected static bool GivenBack(DummyFightResult result, DummyEvent hit) =>
        Math.Abs(result.FirstFightEvents.Where(e => e.Kind is DummyEventKind.ArmorRepaired or DummyEventKind.HealthRepaired && e.Time == hit.Time).Sum(e => e.Damage) - hit.Damage) <= 1e-6;

    // The count as each hit came, replayed from the fight's own events: from 5, one back every 5 s (a tick after the hits at its time),
    // one spent by each hit given back.
    private protected static IEnumerable<(DummyEvent Hit, int Count)> Counted(DummyFightResult result)
    {
        var (count, nextTick) = (5, 5d);
        foreach (var hit in result.FirstFightEvents.Where(Taken))
        {
            while (nextTick < hit.Time) { (count, nextTick) = (Math.Min(count + 1, 5), nextTick + 5); }
            yield return (hit, count);
            if (GivenBack(result, hit)) { count--; }
        }
    }
}

/// <summary>
/// ADR 0059 stage 3c: Prima Donna's count (<see cref="SimRepairStacks"/>). In driven fights under enemy fire the key starts at 5 and gains
/// 1 every 5 s from the fight's start, up to 5; each hit taken with the talent in hand while it's above 0 spends 1, and the hit is given back.
/// Other fights keep the user's setting.
/// </summary>
public sealed class PrimaDonnaEngineTests : FightTests
{
    private const string PrimaDonnaKey = "prima_donna_stacks", PrimaDonnaTalent = "weapon_talent_you_can_look_but_you_can_t_touch";

    private static readonly SimRepairStacks PrimaDonnaRow = new() { Talent = PrimaDonnaTalent, Key = PrimaDonnaKey, Start = 5, Every = 5, Max = 5 };

    [Fact]
    public void ARepairingCountStartsFullIsSpentByHitsAndComesBackOnAClock()
    {
        var state = new RepairStacksState([PrimaDonnaRow]);
        Assert.Equal(5, state.Count(0));
        Assert.Equal(5, state.Due);
        // Three hits with the talent in hand spend three; one with it holstered spends nothing.
        HashSet<string> holding = [PrimaDonnaTalent], holstered = ["other"];
        Assert.True(state.Spend(1, holding) & state.Spend(2, holding) & state.Spend(3, null));
        Assert.False(state.Spend(4, holstered));
        Assert.Equal(2, state.Count(0));
        // The clock runs from the fight's start, not from the spends: one back at 5 s and at 10 s.
        state.Advance(9.9, downed: false);
        Assert.Equal(3, state.Count(0));
        state.Advance(10, downed: false);
        Assert.Equal(4, state.Count(0));
        // A tick while down gains nothing, and the next keeps its time; the cap holds.
        state.Advance(15, downed: true);
        Assert.Equal(4, state.Count(0));
        Assert.Equal(20, state.Due);
        state.Advance(40, downed: false);
        Assert.Equal(5, state.Count(0));
        // Spent to 0, a hit spends nothing.
        for (var hit = 0; hit < 5; hit++) { Assert.True(state.Spend(41, holding)); }
        Assert.False(state.Spend(42, holding));
        Assert.Equal("0", state.Context(ImmutableDictionary<string, string>.Empty)[PrimaDonnaKey]);
        // 5, 4 and 3 for a second each, 2 to 5 s, 3 to 10 s, 4 to 20 s, 5 to 41 s, then 0.
        var (key, seconds, stacked) = Assert.Single(state.Measure(50));
        Assert.Equal((PrimaDonnaKey, 41d), (key, seconds));
        Assert.Equal(5 + 4 + 3 + 2 * 2 + 3 * 5 + 4 * 10 + 5 * 21, stacked, 9);
    }

    private static CompiledPackExpressions PrimaDonnaPack(bool rows = true)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with { Simulation = pack.Simulation with { RepairStacks = rows ? [PrimaDonnaRow] : [] } };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult PrimaDonnaFight(CompiledPackExpressions pack, string setting = "0", string hitRate = "10", bool incoming = true,
        bool driven = true, bool rotate = false, double duration = 60, string target = "11")
    {
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_prima_donna")
            .WithTalentSelection("primary_weapon", "talent", PrimaDonnaTalent);
        // 5.11 gear in every slot, for armor.
        foreach (var item in new[] { "mask_n_5_11_tactical_mask", "chest_n_5_11_tactical_chest", "backpack_n_5_11_tactical_backpack", "gloves_n_5_11_tactical_gloves",
            "holster_n_5_11_tactical_holster", "knees_n_5_11_tactical_kneepads" })
        { build = build.WithEquipment(item[..item.IndexOf('_', StringComparison.Ordinal)], item); }
        if (rotate) { build = build.WithEquipment("secondary_weapon", "secondary_weapon_converted_smg_9"); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", hitRate).Add(PrimaDonnaKey, setting), new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = driven,
                IncludeIncoming = incoming,
                Rotation = rotate ? new("secondary_weapon", WeaponSwapMode.AfterKill) : null,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void InAFightHitsSpendTheCountAndAreGivenBack()
    {
        var result = PrimaDonnaFight(PrimaDonnaPack());
        Assert.DoesNotContain(result.FirstFightEvents, e => e.Kind == DummyEventKind.Downed);
        // Replay the fight's own hits: from 5, one back every 5 s (a tick after the hits at its time), each hit with a stack spends one
        // and is given back; one without isn't.
        var (count, nextTick, last, stacked, spent) = (5, 5d, 0d, 0d, 0);
        foreach (var hit in result.FirstFightEvents.Where(Taken))
        {
            while (nextTick < hit.Time) { stacked += count * (nextTick - last); (last, count, nextTick) = (nextTick, Math.Min(count + 1, 5), nextTick + 5); }
            stacked += count * (hit.Time - last);
            last = hit.Time;
            Assert.Equal(count > 0, GivenBack(result, hit));
            if (count > 0) { count--; spent++; }
        }
        while (nextTick < 60) { stacked += count * (nextTick - last); (last, count, nextTick) = (nextTick, Math.Min(count + 1, 5), nextTick + 5); }
        stacked += count * (60 - last);
        Assert.True(spent > 10, $"only {spent} hits were given back");
        Assert.True(result.FirstFightEvents.Where(Taken).Count() > spent, "every hit was given back");
        Assert.Equal(stacked / 60, result.TimedTriggerUptime[PrimaDonnaKey].MeanStacks!.Value, 6);
        Assert.Contains(result.Limitations, note => note.StartsWith("You can look...but you can't touch's prima_donna_stacks starts at 5 and gains 1 every 5 s", StringComparison.Ordinal));
        Assert.Contains("Set from hits taken, not chosen: Prima Donna Stacks.", result.Coverage.InputBasis, StringComparison.Ordinal);
        // Without the rows no hit is given back, and the player takes the hits' whole damage.
        var plain = PrimaDonnaFight(PrimaDonnaPack(rows: false));
        Assert.DoesNotContain(plain.FirstFightEvents.Where(Taken), hit => GivenBack(plain, hit));
    }

    [Fact]
    public void AHitTakenWithTheOtherWeaponInHandSpendsNothing()
    {
        // Against target 1 the rotation swaps after each kill.
        var result = PrimaDonnaFight(PrimaDonnaPack(), rotate: true, target: "1");
        var events = result.FirstFightEvents;
        // The SMG is in hand from a swap's end until the next swap's start.
        var smgSpans = events.Where(e => e.Kind == DummyEventKind.SwapCompleted && e.WeaponSlot == "secondary_weapon")
            .Select(e => (From: e.Time, To: events.FirstOrDefault(next => next.Kind == DummyEventKind.SwapStarted && next.Time >= e.Time)?.Time ?? 60)).ToArray();
        var smgHits = events.Where(Taken).Where(hit => smgSpans.Any(span => hit.Time > span.From && hit.Time < span.To)).ToArray();
        // Some came with a stack to spend, and none was given back; with the Prima Donna in hand some were.
        Assert.Contains(Counted(result), entry => entry.Count > 0 && smgHits.Contains(entry.Hit));
        Assert.DoesNotContain(smgHits, hit => GivenBack(result, hit));
        Assert.Contains(events.Where(Taken), hit => GivenBack(result, hit));
    }

    [Fact]
    public void HealthIsGivenBackButADowningHitIsNot()
    {
        // Against target 5 hits reach health, and are given back there; the hit that downs the player isn't, though it came with stacks
        // (it spends one, but a downed player takes no repair).
        var result = PrimaDonnaFight(PrimaDonnaPack(), hitRate: "30", target: "5");
        var events = result.FirstFightEvents;
        Assert.Contains(events.Where(Taken), hit => GivenBack(result, hit) && events.Any(e => e.Kind == DummyEventKind.HealthRepaired && e.Time == hit.Time));
        var down = events.First(e => e.Kind == DummyEventKind.Downed);
        var (downing, count) = Counted(result).Last(entry => entry.Hit.Time == down.Time);
        Assert.True(count > 0, "the downing hit came with no stack");
        Assert.DoesNotContain(events, e => e.Kind is DummyEventKind.ArmorRepaired or DummyEventKind.HealthRepaired && e.Time == downing.Time);
    }

    [Fact]
    public void OtherFightsKeepTheirPrimaDonnaSetting()
    {
        var pack = PrimaDonnaPack();
        foreach (var (incoming, driven) in new[] { (false, true), (true, false) })
        {
            var result = PrimaDonnaFight(pack, setting: "3", incoming: incoming, driven: driven);
            Assert.DoesNotContain(PrimaDonnaKey, result.TimedTriggerUptime.Keys);
            Assert.Contains(result.Limitations, note => note == "You can look...but you can't touch's prima_donna_stacks follows hits taken only in driven fights under enemy fire; here the user's settings stand");
            Assert.Equal(PrimaDonnaFight(PrimaDonnaPack(rows: false), setting: "3", incoming: incoming, driven: driven).WeaponDps.Mean, result.WeaponDps.Mean);
            if (incoming) { Assert.DoesNotContain(result.FirstFightEvents.Where(Taken), hit => GivenBack(result, hit)); }
        }
    }

    [Fact]
    public void TheDamageReadsTheLiveCount()
    {
        // With no hits landing nothing is spent, so the count stays 5 and the damage is the setting 5's; with hits landing it lies below
        // the setting 5's in the same fight and above the setting 0's.
        var quiet = PrimaDonnaFight(PrimaDonnaPack(), hitRate: "0");
        Assert.Equal(5, quiet.TimedTriggerUptime[PrimaDonnaKey].MeanStacks!.Value, 9);
        Assert.Equal(PrimaDonnaFight(PrimaDonnaPack(rows: false), setting: "5", hitRate: "0").WeaponDps.Mean, quiet.WeaponDps.Mean, 6);
        Assert.InRange(PrimaDonnaFight(PrimaDonnaPack()).WeaponDps.Mean, PrimaDonnaFight(PrimaDonnaPack(rows: false), setting: "0").WeaponDps.Mean + 1,
            PrimaDonnaFight(PrimaDonnaPack(rows: false), setting: "5").WeaponDps.Mean - 1);
    }
}
