using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0050: full armor in fights, on throughout without enemy fire and following the player's armor under it, and Ground Control's
/// armor pass (r202.candidate.1).</summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string FutureInitiative = "gear_set_future_initiative";
    private const string PassKey = "ground_control_full_armor_pass";

    // The committed pack with Ground Control's bonus always on (its full-armor and pass gates taken off), or never on (the bonus taken off).
    private static CompiledPackExpressions GroundControl(bool? always)
    {
        var pack = CommittedPack().Pack;
        static bool Gated(StatModifier modifier) => modifier.RequiresContext?.ContainsKey(DummyFightOptions.FullArmorInput) == true;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Sets = [.. pack.Sets.Select(set => set.ID != FutureInitiative ? set : set with
            {
                Bonuses = [.. set.Bonuses.Select(bonus => bonus with
                {
                    Modifiers = always == true
                        ? [.. bonus.Modifiers.Select(modifier => Gated(modifier) ? modifier with { RequiresContext = modifier.RequiresContext!.Remove(DummyFightOptions.FullArmorInput).Remove(PassKey) is { Count: > 0 } rest ? rest : null } : modifier)]
                        : [.. bonus.Modifiers.Where(modifier => !Gated(modifier))]
                })]
            })]
        }).Compiled);
    }

    // The committed pack without Ground Control's armor pass, as r200.candidate.1 had it: the pass key isn't driven and reads on (its
    // default), so the bonus follows full armor alone.
    private static CompiledPackExpressions WithoutPasses()
    {
        var pack = CommittedPack().Pack;
        Assert.Contains(pack.Simulation.ArmorPasses, row => row.Key == PassKey);
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with { Simulation = pack.Simulation with { ArmorPasses = [] } }).Compiled);
    }

    private static DummyFightResult FutureFight(CompiledPackExpressions pack, bool fire, bool driven = true, string? full = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, SetBuild(pack.Pack, FutureInitiative, 4),
            (full is null ? Context : Context.SetItem(DummyFightOptions.FullArmorInput, full)).SetItem(GamePack.WeaponSlotSelector, "primary_weapon")
                .Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("enemy_hit_rate", fire ? "50" : "0"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 3, Seed = 1, DriveSimpleBuffs = driven, IncludeIncoming = fire },
            cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void WithoutEnemyFireArmorIsFullThroughout()
    {
        // Four Future Initiative pieces and the ACR: nothing lowers armor, so Ground Control's bonus is on for the whole fight, whatever the
        // user's "At full armor", with talent triggers or without. The result says the input was set, and the set's note doesn't name it.
        var name = CommittedPack().Pack.Selectors.Single(selector => selector.ID == DummyFightOptions.FullArmorInput).Name;
        var pass = CommittedPack().Pack.Selectors.Single(selector => selector.ID == PassKey).Name;
        foreach (var driven in new[] { true, false })
        {
            var (unset, on, always, never) = (FutureFight(CommittedPack(), false, driven), FutureFight(CommittedPack(), false, driven, "true"),
                FutureFight(GroundControl(always: true), false, driven), FutureFight(GroundControl(always: false), false, driven));
            Assert.Equal(always.TotalDps!.Mean, unset.TotalDps!.Mean, 9);
            Assert.Equal(always.TotalDps.Mean, on.TotalDps!.Mean, 9);
            Assert.True(unset.TotalDps.Mean > never.TotalDps!.Mean * 1.1, $"{unset.TotalDps.Mean} against {never.TotalDps.Mean}");
            Assert.Contains($"Set on, since nothing lowers armor without enemy fire, not chosen: {name}, {pass}.", unset.Coverage.InputBasis, StringComparison.Ordinal);
        }
        var note = SetNoteOf(CommittedPack(), SetBuild(CommittedPack().Pack, FutureInitiative, 4));
        Assert.True(note is null || !note.Contains(name, StringComparison.Ordinal), note);
    }

    [Fact]
    public void UnderEnemyFireADrivenFightFollowsTheArmor()
    {
        // Under fire with talent triggers the bonus follows the player's armor and the passes: on from the start, off once a hit takes armor,
        // so between never and always, and the same whatever the user set.
        var (unset, on, always, never) = (FutureFight(CommittedPack(), true), FutureFight(CommittedPack(), true, full: "true"),
            FutureFight(GroundControl(always: true), true), FutureFight(GroundControl(always: false), true));
        Assert.Equal(unset.TotalDps!.Mean, on.TotalDps!.Mean, 9);
        Assert.True(unset.TotalDps.Mean > never.TotalDps!.Mean && unset.TotalDps.Mean < always.TotalDps!.Mean,
            $"{unset.TotalDps.Mean} between {never.TotalDps.Mean} and {always.TotalDps.Mean}");
        var name = CommittedPack().Pack.Selectors.Single(selector => selector.ID == DummyFightOptions.FullArmorInput).Name;
        var pass = CommittedPack().Pack.Selectors.Single(selector => selector.ID == PassKey).Name;
        Assert.Contains($"Set from the player's armor, not chosen: {name}, {pass}.", unset.Coverage.InputBasis, StringComparison.Ordinal);
        // Without talent triggers the state never refreshes, so the user's setting stands.
        var (undriven, undrivenOn) = (FutureFight(CommittedPack(), true, driven: false), FutureFight(CommittedPack(), true, driven: false, full: "true"));
        Assert.Equal(FutureFight(GroundControl(always: false), true, driven: false).TotalDps!.Mean, undriven.TotalDps!.Mean, 9);
        Assert.Equal(FutureFight(GroundControl(always: true), true, driven: false).TotalDps!.Mean, undrivenOn.TotalDps!.Mean, 9);
        Assert.DoesNotContain(name, undriven.Coverage.InputBasis, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBonusComesBackOnceArmorIsFullAgain()
    {
        // A shot's damage says whether Ground Control's bonus (+15%) was on: the shots before the first hit have it, a shot after a hit on armor
        // deals one of those amounts over 1.15, and once a kit has filled armor again shots deal them again (ADR 0050), with the pass or
        // without it. One of two kits at 99%, each repairing more than a hit takes, fills it; once they run out, armor stays down.
        foreach (var pack in new[] { CommittedPack(), WithoutPasses() })
        {
            var (events, bonused, firstHit, kit, _) = KitFight(pack);
            var shots = events.Where(e => e.Kind == DummyEventKind.Shot).ToArray();
            Assert.Contains(shots, shot => shot.Time > firstHit && Among(shot.Damage * 1.15, bonused));
            Assert.Contains(shots, shot => shot.Time > kit && Among(shot.Damage, bonused));
        }
    }

    private static bool Among(double amount, double[] amounts) => amounts.Any(damage => Math.Abs(amount - damage) < 1e-9 * damage);

    // A fight under light fire with two kits at 99%: its events, the damage of shots with Ground Control's bonus (those before the first hit), the
    // first hit, the first kit's fill after it, and the next hit after that.
    private static (ImmutableArray<DummyEvent> Events, double[] Bonused, double FirstHit, double Kit, double NextHit) KitFight(CompiledPackExpressions pack)
    {
        var events = DummyWeaponSimulator.RunAgainstTargets(pack, SetBuild(pack.Pack, FutureInitiative, 4),
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "5"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, CaptureFirstFightEvents = true, ArmorKits = 2, ArmorKitAtPercent = 99 },
            cancellationToken: TestContext.Current.CancellationToken).FirstFightEvents;
        var firstHit = events.First(e => e.Kind == DummyEventKind.EnemyHit && e.Damage > 0).Time;
        var bonused = events.Where(e => e.Kind == DummyEventKind.Shot && e.Time < firstHit).Select(shot => shot.Damage).ToArray();
        Assert.NotEmpty(bonused);
        var kit = events.First(e => e.Kind == DummyEventKind.ArmorKitUsed && e.Time > firstHit).Time;
        return (events, bonused, firstHit, kit, events.First(e => e.Kind == DummyEventKind.EnemyHit && e.Damage > 0 && e.Time > kit).Time);
    }

    [Fact]
    public void GroundControlsBonusComesBackAtTheNextPass()
    {
        // With the pack's pass (R202), the bonus is back at the first half second after a kit fills armor, not at once: shots between the fill
        // and that pass (or the next hit, if sooner) lack it, where with full armor alone they have it.
        var (events, bonused, _, kit, nextHit) = KitFight(CommittedPack());
        var pass = Math.Ceiling(kit / 0.5 - 1e-9) * 0.5;
        var waiting = events.Where(e => e.Kind == DummyEventKind.Shot && e.Damage > 0 && e.Time > kit + 1e-9 && e.Time < Math.Min(pass, nextHit) - 1e-9).ToArray();
        Assert.NotEmpty(waiting);
        Assert.All(waiting, shot => Assert.True(Among(shot.Damage * 1.15, bonused), $"{shot.Time}: {shot.Damage}"));
        Assert.Contains(events, e => e.Kind == DummyEventKind.Shot && e.Time >= pass && e.Time < nextHit && Among(e.Damage, bonused));
        var (plain, plainBonused, _, plainKit, plainNext) = KitFight(WithoutPasses());
        var plainPass = Math.Ceiling(plainKit / 0.5 - 1e-9) * 0.5;
        Assert.Contains(plain, e => e.Kind == DummyEventKind.Shot && e.Time > plainKit + 1e-9 && e.Time < Math.Min(plainPass, plainNext) && Among(e.Damage, plainBonused));
    }

    [Fact]
    public void AnArmorPassIsOnThroughoutWithoutEnemyFireAndSaysSo()
    {
        // Without enemy fire the key is on throughout, so Ground Control's bonus is too; under fire the result says how it's driven.
        var passes = CommittedPack();
        var name = passes.Pack.Selectors.Single(selector => selector.ID == PassKey).Name;
        Assert.Equal(FutureFight(GroundControl(always: true), false).TotalDps!.Mean, FutureFight(passes, false).TotalDps!.Mean, 9);
        Assert.Contains(name, FutureFight(passes, false).Coverage.InputBasis, StringComparison.Ordinal);
        var driven = FutureFight(passes, true);
        Assert.Contains($"Set from the player's armor, not chosen: At full armor, {name}.", driven.Coverage.InputBasis, StringComparison.Ordinal);
        Assert.Contains(driven.Limitations, note => note.Contains($"{PassKey} comes on at a pass every 0.5 s from the fight's start that finds armor full", StringComparison.Ordinal));
        // Without talent triggers under fire the user's settings stand: with "At full armor" on, the pass key, unset, reads on, so the bonus is
        // on throughout, as without the pass.
        var undriven = FutureFight(passes, true, driven: false, full: "true").TotalDps!.Mean;
        Assert.Equal(FutureFight(WithoutPasses(), true, driven: false, full: "true").TotalDps!.Mean, undriven, 9);
        Assert.Equal(FutureFight(GroundControl(always: true), true, driven: false).TotalDps!.Mean, undriven, 9);
    }
}
