using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string BinaryTalent = "weapon_talent_binary_trigger", PairCount = "test_pair_count";
}

/// <summary>
/// ADR 0062 stage 3b: the event <c>pair_hit</c>. Each weapon's bullets count from 1 in a fight, odd ones pulls and even ones releases; a release
/// landing on the enemy its pull landed on, the pull not having killed it, fires it (Binary Trigger's stacks). A test rule counts it in stacks
/// that each live 0.01 s, so the time with stacks is 0.01 s a pair (the Merciless fires every 0.15 s).
/// </summary>
public sealed class PairHitTests : FightTests
{
    private static CompiledPackExpressions PairPack(string[]? weaponTags = null)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            NumericContextInputs = [.. pack.NumericContextInputs, new() { ID = PairCount, Name = "Pairs", Min = 0, Max = 1000, Step = 1 }],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != BinaryTalent),
                    new() { Talent = BinaryTalent, Key = PairCount, On = "pair_hit", Kind = "stacks", Max = 1000, Duration = 0.01, WeaponTags = [.. weaponTags ?? []] }],
                // The committed explosion (r229) reads the empowered key the rules above leave out.
                Blasts = [.. pack.Simulation.Blasts.Where(rule => rule.Talent != BinaryTalent)]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult PairFight(CompiledPackExpressions pack, int hitRate, bool targets)
    {
        var context = Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("practical_hit_rate", hitRate.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Add("practical_headshot_share", "0").Add("enemy_hit_rate", "0");
        DummyFightOptions options = new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 1, Seed = 3, DriveSimpleBuffs = true, CaptureFirstFightEvents = true };
        var build = CliEquip(BuildSnapshot.Create(pack.Pack), "primary_weapon_merciless");
        return targets ? DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken);
    }

    // The pairs the fight's shots make: a landed release after a landed pull that killed nothing.
    private static int Pairs(DummyFightResult fight)
    {
        var shots = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).OrderBy(e => e.Time).ToArray();
        var kills = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Kill).Select(e => e.Time).ToHashSet();
        var pairs = 0;
        for (var i = 1; i < shots.Length; i += 2)
        {
            if (shots[i - 1].Damage > 0 && !kills.Contains(shots[i - 1].Time) && shots[i].Damage > 0) { pairs++; }
        }
        return pairs;
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(60, false)]
    [InlineData(100, true)]
    [InlineData(60, true)]
    public void APullAndItsReleaseOnOneEnemyMakeAPair(int hitRate, bool targets)
    {
        var fight = PairFight(PairPack(), hitRate, targets);
        var shots = fight.FirstFightEvents.Count(e => e.Kind == DummyEventKind.Shot);
        var pairs = Pairs(fight);
        // A miss loses its pair, and a pull's kill leaves the release to the next enemy.
        if (hitRate < 100 || targets) { Assert.InRange(pairs, 1, shots / 2 - 1); }
        else { Assert.Equal(shots / 2, pairs); }
        if (targets) { Assert.True(fight.Kills > 0); }
        Assert.Equal(pairs * 0.01, fight.TimedTriggerUptime[PairCount].Seconds, 6);
    }

    [Fact]
    public void EachWeaponKeepsItsOwnPullsAndReleases()
    {
        // The Merciless and a second weapon swapping when empty, against the dummy: the Merciless's own shots pair in order across the
        // other weapon's stints (its talent hears only its own).
        var pack = PairPack();
        var build = CliEquip(CliEquip(BuildSnapshot.Create(pack.Pack), "primary_weapon_merciless"), "secondary_weapon_police_m4");
        var fight = DummyWeaponSimulator.Run(pack, build, Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("practical_hit_rate", "70")
            .Add("practical_headshot_share", "0"), new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 3,
                DriveSimpleBuffs = true,
                CaptureFirstFightEvents = true,
                Rotation = new("secondary_weapon")
            }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(fight.Swaps >= 4);
        var own = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot && e.WeaponSlot == "primary_weapon").OrderBy(e => e.Time).ToArray();
        var pairs = Enumerable.Range(0, own.Length / 2).Count(i => own[2 * i].Damage > 0 && own[2 * i + 1].Damage > 0);
        Assert.Equal(pairs * 0.01, fight.TimedTriggerUptime[PairCount].Seconds, 6);
    }

    [Fact]
    public void PairHitIsAWeaponEvent()
    {
        // Weapon tags filter it: the Merciless is a rifle, not a shotgun.
        Assert.Equal(0, PairFight(PairPack(["weapon_type_shotgun"]), 100, false).TimedTriggerUptime.GetValueOrDefault(PairCount)?.Seconds ?? 0);
        Assert.True(PairFight(PairPack(["weapon_type_rifle"]), 100, false).TimedTriggerUptime[PairCount].Seconds > 0);
    }
}
