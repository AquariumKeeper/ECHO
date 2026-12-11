using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0062 stage 3c: a buff spent by an event that empties a stacks rule as it goes (<c>clearsOnConsume</c>), whose gains then pause for a
/// moment (<c>clearPause</c>): Binary Trigger's empowered shot, armed by a hit at full pairs and spent by the next.
/// </summary>
public sealed class ClearsOnConsumeStateTests
{
    private static readonly SimTriggerDefinition Pairs = new() { Talent = "test", Key = "pairs", On = "pair_hit", Kind = "stacks", Max = 3 };
    private static readonly SimTriggerDefinition Armed = new()
    {
        Talent = "test",
        Key = "armed",
        On = "hit",
        Kind = "buff",
        WhileKey = "pairs",
        WhileFull = true,
        ConsumeOn = "hit",
        Every = 2,
        CooldownFromEnd = true,
        ClearsOnConsume = "pairs",
        ClearPause = 0.5
    };

    private static (bool Armed, int Pairs) Read(TimedBuffState state, double time)
    {
        var context = state.Context(ImmutableDictionary<string, string>.Empty, time);
        return (context.GetValueOrDefault("armed") == "true", int.Parse(context.GetValueOrDefault("pairs", "0"), System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SpendingTheBuffEmptiesItsStacksAndPausesThem(bool buffFirst)
    {
        var state = new TimedBuffState(buffFirst ? [Armed, Pairs] : [Pairs, Armed]);
        // Hits short of full stacks don't arm it.
        state.Fire("pair_hit", 0);
        state.Fire("pair_hit", 0.1);
        state.Fire("hit", 0.15);
        Assert.Equal((false, 2), Read(state, 0.15));
        state.Fire("pair_hit", 0.2);
        Assert.Equal((false, 3), Read(state, 0.2));
        // At full stacks the next hit arms it, and the hit after spends it, emptying the stacks.
        state.Fire("hit", 0.3);
        Assert.Equal((true, 3), Read(state, 0.3));
        state.Fire("hit", 0.4);
        Assert.Equal((false, 0), Read(state, 0.4));
        // For the pause the stacks gain nothing; after it they gain again.
        state.Fire("pair_hit", 0.4);
        state.Fire("pair_hit", 0.8);
        Assert.Equal((false, 0), Read(state, 0.8));
        state.Fire("pair_hit", 0.9);
        state.Fire("pair_hit", 1.0);
        state.Fire("pair_hit", 1.1);
        Assert.Equal((false, 3), Read(state, 1.1));
        // The cooldown runs from the spending: no arming until 2 s after it.
        state.Fire("hit", 2.3);
        Assert.Equal((false, 3), Read(state, 2.3));
        state.Fire("hit", 2.4);
        Assert.Equal((true, 3), Read(state, 2.4));
        Assert.Equal(0.1, state.Measure(2.4)["armed"].Seconds, 9);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSpendingEventsOwnGainsGoEvenWithNoPause(bool buffFirst)
    {
        // Stacks gaining on the spending event itself: whichever rule comes first, the spending leaves none.
        var pairs = Pairs with { On = "hit" };
        var armed = Armed with { ClearPause = 0 };
        var state = new TimedBuffState(buffFirst ? [armed, pairs] : [pairs, armed]);
        foreach (var time in new[] { 0.0, 0.1, 0.2 }) { state.Fire("hit", time); }
        state.Fire("hit", 0.3);
        Assert.Equal((true, 3), Read(state, 0.3));
        state.Fire("hit", 0.4);
        Assert.Equal((false, 0), Read(state, 0.4));
        state.Fire("hit", 0.5);
        Assert.Equal((false, 1), Read(state, 0.5));
    }

    [Fact]
    public void AResetDoesNotClear()
    {
        // Only spending clears: a reset ending the buff leaves the stacks.
        var state = new TimedBuffState([Pairs, Armed with { ResetOn = "swap" }]);
        foreach (var time in new[] { 0.0, 0.1, 0.2 }) { state.Fire("pair_hit", time); }
        state.Fire("hit", 0.3);
        state.Fire("swap", 0.4);
        Assert.Equal((false, 3), Read(state, 0.4));
    }

    [Fact]
    public void TheFieldFitsItsBuffAlone()
    {
        static void Refused(params SimTriggerDefinition[] rules) =>
            Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState(rules)).Code);
        // The fight's own refusals, past the fields' fit: the stacks must be there, plain, and the key the buff's own.
        static void Unclearable(params SimTriggerDefinition[] rules) =>
            Assert.StartsWith("A buff clearing stacks", Assert.Throws<SimulationException>(() => new TimedBuffState(rules)).Message, StringComparison.Ordinal);
        Unclearable(Armed);
        Unclearable(Pairs with { Pool = "pool", PoolMax = 3 }, Armed);
        Unclearable(Pairs, Armed, new() { Talent = "test", Key = "armed", On = "kill", Kind = "buff", Duration = 1 });
        Refused(Pairs, Armed with { ConsumeOn = "" });
        Refused(Pairs, Armed with { ClearsOnConsume = "" });
        Refused(Pairs, Armed with { ClearPause = -1 });
        Refused(Pairs, Armed with { ClearPause = SimTriggerDefinition.MaximumClearPause + 1 });
        Refused(Pairs, Armed with { ClearsOnConsume = "armed" });
        Refused(Pairs with { Talent = "other" }, Armed);
    }
}

public sealed partial class DummyWeaponSimulatorTests
{
    private const string BinaryAmount = "test_binary_blast", BinaryPairs = "test_binary_pairs", BinaryArmed = "binary_trigger_empowered_shot", BinaryWeaponKills = "test_weapon_kills";

    // The committed pack with test rows for Binary Trigger: pairs to 7, the armed shot (the pack's 500% amplified on the key, x6), and the explosion on the
    // enemy hit; a rule counts the weapon's kills in stacks that each live 0.001 s.
    private static CompiledPackExpressions BinarySpendPack(bool rows = true, bool onTarget = true, bool bonus = true)
    {
        var pack = CommittedPack().Pack;
        if (!bonus) { pack = pack with { Talents = [.. pack.Talents.Select(talent => talent.ID == BinaryTalent ? talent with { Modifiers = [] } : talent)] }; }
        SimTriggerDefinition[] added = rows
            ? [new() { Talent = BinaryTalent, Key = BinaryPairs, On = "pair_hit", Kind = "stacks", Max = 7 },
               new()
               {
                   Talent = BinaryTalent,
                   Key = BinaryArmed,
                   On = "hit",
                   Kind = "buff",
                   WhileKey = BinaryPairs,
                   WhileFull = true,
                   ConsumeOn = "hit",
                   Every = 2,
                   CooldownFromEnd = true,
                   ClearsOnConsume = BinaryPairs,
                   ClearPause = 0.5
               },
               new() { Talent = BinaryTalent, Key = BinaryWeaponKills, On = "kill", Kind = "stacks", Max = 1000, Duration = 0.001, WeaponTags = ["weapon_type_rifle"] }]
            : [];
        var changed = pack with
        {
            // A test amount big enough that an explosion finishes off some enemies the spending shot left alive.
            Stats = [.. pack.Stats, new() { ID = BinaryAmount, Name = "Test explosion", Formula = "equipped_weapon_damage * 20" }],
            NumericContextInputs = [.. pack.NumericContextInputs, new() { ID = BinaryPairs, Name = "Pairs", Min = 0, Max = 7, Step = 1 },
                new() { ID = BinaryWeaponKills, Name = "Weapon kills", Min = 0, Max = 1000, Step = 1 }],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != BinaryTalent), .. added],
                Blasts = [.. pack.Simulation.Blasts.Where(rule => rule.Talent != BinaryTalent),
                    .. rows ? [new SimBlastDefinition { Talent = BinaryTalent, On = "hit", Amount = BinaryAmount, Within = 7, OnTarget = onTarget, WhileKeys = [BinaryArmed] }] : Array.Empty<SimBlastDefinition>()]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult BinaryFight(CompiledPackExpressions pack, int hitRate, bool targets, string difficulty = "1", int? enemiesAtOnce = null)
    {
        var context = Context.Add("enemy_target", "1").Add("enemy_difficulty", difficulty).Add("practical_hit_rate", hitRate.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Add("practical_headshot_share", "0").Add("enemy_hit_rate", "0");
        DummyFightOptions options = new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 3,
            DriveSimpleBuffs = true,
            CaptureFirstFightEvents = true,
            EnemiesAtOnce = enemiesAtOnce,
            EnemySpacing = enemiesAtOnce is null ? null : 3,
            IncludeIncoming = enemiesAtOnce is not null
        };
        var build = CliEquip(BuildSnapshot.Create(pack.Pack), "primary_weapon_merciless");
        return targets ? DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken);
    }

    // The shots spending the armed shot, by the rules: pairs (a landed release after a landed pull that killed nothing) to 7; at 7 a hit arms
    // it, 2 s after the last spending; the next hit spends it, empties the pairs, and pairs are lost for 0.5 s.
    private static List<int> SpendingShots(DummyFightResult fight)
    {
        var shots = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).OrderBy(e => e.Time).ToArray();
        // A kill at a pull, the shot's or an explosion's, leaves its release to the next enemy.
        var kills = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Kill).Select(e => e.Time).ToHashSet();
        var (pairs, armed, last, paused) = (0, false, double.NegativeInfinity, double.NegativeInfinity);
        List<int> spent = [];
        for (var i = 0; i < shots.Length; i++)
        {
            var (time, hit) = (shots[i].Time, shots[i].Damage > 0);
            if (hit && armed) { (armed, pairs, paused, last) = (false, 0, time + 0.5, time); spent.Add(i); }
            else if (hit && pairs == 7 && time - last >= 2) { (armed, last) = (true, time); }
            if (i % 2 == 1 && hit && shots[i - 1].Damage > 0 && !kills.Contains(shots[i - 1].Time) && !(time < paused)) { pairs = Math.Min(7, pairs + 1); }
        }
        return spent;
    }

    [Theory]
    [InlineData(100)]
    [InlineData(70)]
    public void TheArmedShotTakesItsBonusAndSetsOffTheExplosionOnTheDummy(int hitRate)
    {
        var fight = BinaryFight(BinarySpendPack(), hitRate, targets: false);
        var plain = TakenShots(BinaryFight(BinarySpendPack(rows: false), hitRate, targets: false));
        var shots = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).OrderBy(e => e.Time).ToArray();
        Assert.Equal(plain.Length, shots.Length);
        var spent = SpendingShots(fight);
        Assert.True(spent.Count >= 3, $"{spent.Count} spent");
        // Each spending shot alone takes the key's bonus (the pack's 500% amplified, x6); the explosion lands on the dummy with it, each the same.
        for (var i = 0; i < shots.Length; i++)
        { Assert.Equal(spent.Contains(i) ? 6 : 1, plain[i] == 0 ? (spent.Contains(i) ? 6 : 1) : shots[i].Damage / plain[i], 6); }
        var blasts = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.TalentBlast).ToArray();
        Assert.Equal(spent.Select(i => shots[i].Time), blasts.Select(e => e.Time));
        Assert.All(blasts, blast => Assert.Equal(blasts[0].Damage, blast.Damage, 6));
        Assert.True(blasts[0].Damage > 0);
        Assert.Equal(blasts.Sum(e => e.Damage) / 60, fight.TalentDps!.Mean, 6);
        // Its amount is read after the hit's rules, so without the x6: the same as with no bonus on the key.
        var unboosted = BinaryFight(BinarySpendPack(bonus: false), hitRate, targets: false).FirstFightEvents.Where(e => e.Kind == DummyEventKind.TalentBlast).ToArray();
        Assert.Equal(blasts.Length, unboosted.Length);
        Assert.Equal(unboosted[0].Damage, blasts[0].Damage, 6);
        // With every hit landing, the 16th bullet spends the first, and one bullet in 18 after while no reload gets in the way.
        if (hitRate == 100)
        {
            Assert.Equal(15, spent[0]);
            var reloads = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ReloadStarted).Select(e => e.Time).ToArray();
            var spans = spent.Zip(spent.Skip(1)).Where(pair => !reloads.Any(time => shots[pair.First].Time < time && time < shots[pair.Second].Time)).ToArray();
            Assert.NotEmpty(spans);
            Assert.All(spans, pair => Assert.Equal(18, pair.Second - pair.First));
        }
    }

    [Fact]
    public void WithoutOnTargetTheExplosionFindsNobodyOnTheDummy()
    {
        var fight = BinaryFight(BinarySpendPack(onTarget: false), 100, targets: false);
        Assert.DoesNotContain(fight.FirstFightEvents, e => e.Kind == DummyEventKind.TalentBlast);
        Assert.True(SpendingShots(fight).Count >= 3);
    }

    [Fact]
    public void AnExplosionKillIsNotTheWeapons()
    {
        // Against targets, the explosion lands on the enemy the spending shot left alive: at each spending shot, either the shot killed or the
        // explosion went off. Its kills are status kills, settled after the shot, so the weapon's kill rule doesn't hear them.
        var fight = BinaryFight(BinarySpendPack(), 100, targets: true, difficulty: "4");
        var shots = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).OrderBy(e => e.Time).ToArray();
        var blasts = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.TalentBlast).Select(e => e.Time).ToArray();
        var kills = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Kill).Select(e => e.Time).ToArray();
        var spent = SpendingShots(fight);
        Assert.True(spent.Count >= 3, $"{spent.Count} spent");
        // Each spending shot either killed or set the explosion off (a kill at a blast's time is the explosion's: the weapon's rule below
        // counts only the others).
        Assert.All(spent, i => Assert.True(blasts.Contains(shots[i].Time) || kills.Contains(shots[i].Time)));
        Assert.Equal(spent.Select(i => shots[i].Time).Where(time => blasts.Contains(time)), blasts);
        var blastKills = kills.Count(blasts.Contains);
        Assert.InRange(blastKills, 1, kills.Length - 1);
        Assert.Equal(spent.Count, blasts.Length + spent.Count(i => kills.Contains(shots[i].Time) && !blasts.Contains(shots[i].Time)));
        Assert.Equal(fight.Kills, kills.Length);
        Assert.Equal((kills.Length - blastKills) * 0.001, fight.TimedTriggerUptime[BinaryWeaponKills].Seconds, 6);
    }

    [Fact]
    public void AnExplosionKillIsSettledBeforeAReloadItsShotStarts()
    {
        // Without enemy fire an empty magazine reloads at once, unless a kill is waiting: a spending shot on the last round whose explosion
        // kills settles that kill first, at the shot's time. Many fights, so some spend on a last round.
        var pack = BinarySpendPack();
        var fight = DummyWeaponSimulator.RunAgainstTargets(pack, CliEquip(BuildSnapshot.Create(pack.Pack), "primary_weapon_merciless"),
            Context.Add("enemy_target", "1").Add("enemy_difficulty", "4").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 40, Seed = 5, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(fight.Kills > 0);
    }

    [Fact]
    public void InAGroupTheExplosionLandsOnTheEnemyHitAndThoseNear()
    {
        // Three enemies 3 m apart: each explosion hits the enemy shot and those within 7 m, so more than one blast lands at a time.
        var fight = BinaryFight(BinarySpendPack(), 100, targets: true, difficulty: "4", enemiesAtOnce: 3);
        var shots = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).OrderBy(e => e.Time).ToArray();
        var blasts = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.TalentBlast).GroupBy(e => e.Time).ToArray();
        var spent = SpendingShots(fight).Select(i => shots[i].Time).ToHashSet();
        Assert.NotEmpty(blasts);
        Assert.All(blasts, group => Assert.Contains(group.Key, spent));
        Assert.Contains(blasts, group => group.Count() > 1);
        Assert.Equal(fight.Kills, fight.FirstFightEvents.Count(e => e.Kind == DummyEventKind.Kill));
    }

    [Fact]
    public void ClearsOnConsumeAndOnTargetRoundTripAndAreValidated()
    {
        var pack = BinarySpendPack().Pack;
        var loaded = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(pack)).Compiled).Pack.Simulation;
        var armed = loaded.Triggers.Single(rule => rule.Key == BinaryArmed);
        Assert.Equal((BinaryPairs, 0.5), (armed.ClearsOnConsume, armed.ClearPause));
        Assert.True(loaded.Blasts.Single(rule => rule.Talent == BinaryTalent).OnTarget);
        static GamePack Triggers(GamePack pack, Func<SimTriggerDefinition, SimTriggerDefinition> change) =>
            pack with { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Key == BinaryArmed ? change(rule) : rule)] } };
        foreach (var refused in new[]
        {
            Triggers(pack, rule => rule with { ConsumeOn = "", CooldownFromEnd = false, Duration = 1 }),
            Triggers(pack, rule => rule with { ClearsOnConsume = "weapon_damage" }),
            Triggers(pack, rule => rule with { ClearsOnConsume = "", ClearPause = 0.5 }),
            Triggers(pack, rule => rule with { ClearPause = 61 }),
            pack with { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers, new() { Talent = BinaryTalent, Key = BinaryArmed, On = "kill", Kind = "buff", Duration = 1 }] } },
        })
        { Assert.Contains(PackValidator.Validate(refused).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path.EndsWith(".clearsOnConsume", StringComparison.Ordinal)); }
        var onKill = pack with
        {
            Simulation = pack.Simulation with { Blasts = [.. pack.Simulation.Blasts.Select(rule => rule.Talent == BinaryTalent ? rule with { On = "kill" } : rule)] }
        };
        Assert.Contains(PackValidator.Validate(onKill).Diagnostics, d => d.Code == "bad-sim-blast" && d.Path.EndsWith(".onTarget", StringComparison.Ordinal));
        var factored = pack with
        {
            Simulation = pack.Simulation with { Blasts = [.. pack.Simulation.Blasts.Select(rule => rule.Talent == BinaryTalent ? rule with { ReceiverFactor = "weapon_damage" } : rule)] }
        };
        Assert.Contains(PackValidator.Validate(factored).Diagnostics, d => d.Code == "bad-sim-blast" && d.Path.EndsWith(".onTarget", StringComparison.Ordinal));
    }
}
