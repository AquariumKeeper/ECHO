using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0062 stage 3a: a buff spending its stacks that waits for their cap (<c>spendsFull</c>) starts on the event that fills them, after that
/// event's gains, holds them for its time without gaining, and they go with it (Adaptive Instincts' counts).
/// </summary>
public sealed class SpendsFullStateTests
{
    private static readonly SimTriggerDefinition Count = new() { Talent = "test", Key = "count", On = "headshot", Kind = "stacks", Max = 3 };
    private static readonly SimTriggerDefinition Spender = new() { Talent = "test", Key = "buff", On = "headshot", Kind = "buff", Duration = 5, SpendsStacks = "count", SpendsFull = true };

    private static (bool On, int Count) Read(TimedBuffState state, double time)
    {
        var context = state.Context(ImmutableDictionary<string, string>.Empty, time);
        return (context.GetValueOrDefault("buff") == "true", int.Parse(context.GetValueOrDefault("count", "0"), System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheBuffStartsOnTheEventThatFillsTheStacks(bool spenderFirst)
    {
        // Either order of the rules: the start is read after all the event's gains.
        var state = new TimedBuffState(spenderFirst ? [Spender, Count] : [Count, Spender]);
        state.Fire("headshot", 0);
        state.Fire("headshot", 1);
        Assert.Equal((false, 2), Read(state, 1.5));
        state.Fire("headshot", 2);
        Assert.Equal((true, 3), Read(state, 2));
        // While it runs the stacks gain nothing and it isn't renewed.
        state.Fire("headshot", 3);
        state.Fire("headshot", 4);
        Assert.Equal((true, 3), Read(state, 6.9));
        // They go with it, and counting starts again from 0.
        Assert.Equal((false, 0), Read(state, 7));
        state.Fire("headshot", 8);
        Assert.Equal((false, 1), Read(state, 8));
        Assert.Equal(5, state.Measure(9)["buff"].Seconds, 9);
    }

    [Fact]
    public void ACapOfOneStartsOnTheFirstEvent()
    {
        // A plain spender needs a live stack before the event; one waiting for full stacks reads them after it.
        var state = new TimedBuffState([Count with { Max = 1 }, Spender]);
        state.Fire("headshot", 0);
        Assert.Equal((true, 1), Read(state, 0));
    }

    [Fact]
    public void ResetsEndItAndTakeTheStacks()
    {
        // The buff's reset alone takes the stacks: the stacks rule has none of its own.
        var state = new TimedBuffState([Count, Spender with { ResetOn = "swap" }]);
        foreach (var time in new[] { 0.0, 1, 2 }) { state.Fire("headshot", time); }
        Assert.Equal((true, 3), Read(state, 2.5));
        state.Fire("swap", 3);
        Assert.Equal((false, 0), Read(state, 3));
        state.Fire("headshot", 4);
        Assert.Equal((false, 1), Read(state, 4));
    }

    [Fact]
    public void TheFieldFitsItsBuffAlone()
    {
        static void Refused(params SimTriggerDefinition[] rules) =>
            Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => new TimedBuffState(rules)).Code);
        Refused(Count, Spender with { SpendsStacks = "", Key = "buff" });
        Refused(Count, Spender with { Grant = "temporary_armor", GrantAmount = 1, GrantDuration = 5 });
        Refused(Count, Spender with { Refill = true });
        // Its event must be the stacks' only one, for every weapon type, and the stacks must be there.
        Refused(Count, Spender with { On = "body_hit" });
        Refused(Count with { On = "body_hit", Also = [new() { On = "headshot", Gain = 1 }] }, Spender);
        Refused(Count with { DifferentTypes = true, WeaponTypes = ["weapon_type_rifle"] }, Spender);
        Refused(Spender);
        // Without the field the buff can't share the stacks' event.
        Refused(Count, Spender with { SpendsFull = false });
    }
}

public sealed partial class DummyWeaponSimulatorTests
{
    private const string InstinctsTalent = "weapon_talent_adaptive_instincts", InstinctsBody = "chameleon_bodyshot_buff_active", InstinctsBodyCount = "test_body_count";

    // The committed pack with test rows for Adaptive Instincts' body buff: 65 body hits fill the count, which a 45 s buff spends.
    private static CompiledPackExpressions InstinctsPack(bool rows = true)
    {
        var pack = CommittedPack().Pack;
        SimTriggerDefinition[] added = rows
            ? [new() { Talent = InstinctsTalent, Key = InstinctsBodyCount, On = "body_hit", Kind = "stacks", Max = 65 },
               new() { Talent = InstinctsTalent, Key = InstinctsBody, On = "body_hit", Kind = "buff", Duration = 45, SpendsStacks = InstinctsBodyCount, SpendsFull = true }]
            : [];
        var changed = pack with
        {
            NumericContextInputs = [.. pack.NumericContextInputs, new() { ID = InstinctsBodyCount, Name = "Body hits counted", Min = 0, Max = 65, Step = 1 }],
            Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != InstinctsTalent), .. added] }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult InstinctsFight(CompiledPackExpressions pack, string setting = "") =>
        DummyWeaponSimulator.Run(pack, CliEquip(BuildSnapshot.Create(pack.Pack), "primary_weapon_chameleon"),
            Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0").Add(InstinctsBody, setting),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void AdaptiveInstinctsBodyBuffStartsOnTheSixtyFifthBodyHit()
    {
        var fight = InstinctsFight(InstinctsPack());
        var shots = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).OrderBy(e => e.Time).ToArray();
        var plain = TakenShots(InstinctsFight(InstinctsPack(rows: false)));
        Assert.Equal(plain.Length, shots.Length);
        // Every shot is a body hit: the count fills on every 65th hit outside a buff, which runs 45 s from that hit, and counting starts again
        // as it ends.
        var (count, end, on) = (0, double.NegativeInfinity, 0.0);
        List<double> starts = [];
        for (var i = 0; i < shots.Length; i++)
        {
            var time = shots[i].Time;
            var running = time < end;
            // The hit that fills the count isn't raised; those while the buff runs are, by the same factor each.
            Assert.True(running == shots[i].Damage / plain[i] > 1.01, $"shot {i} at {time}: {shots[i].Damage / plain[i]}");
            if (running) { continue; }
            if (++count < 65) { continue; }
            (count, end) = (0, time + 45);
            starts.Add(time);
            on += Math.Min(45, 120 - time);
        }
        Assert.Equal(3, starts.Count);
        Assert.Equal(on, fight.TimedTriggerUptime[InstinctsBody].Seconds, 6);
        // The setting doesn't stand in the fight: the rules drive the key.
        Assert.Equal(TakenShots(fight), TakenShots(InstinctsFight(InstinctsPack(), setting: "true")), new ToleranceComparer(1e-9));
    }

    [Fact]
    public void SpendsFullRoundTripsAndIsValidated()
    {
        var pack = InstinctsPack().Pack;
        var loaded = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(pack)).Compiled).Pack.Simulation.Triggers;
        Assert.True(loaded.Single(rule => rule.Key == InstinctsBody).SpendsFull);
        var refused = pack with
        {
            Simulation = pack.Simulation with
            { Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Key == InstinctsBody ? rule with { Duration = 0, DurationStat = "weapon_damage" } : rule)] }
        };
        Assert.Contains(PackValidator.Validate(refused).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path.EndsWith(".spendsFull", StringComparison.Ordinal));
        var elsewhere = pack with
        {
            Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Key == InstinctsBody ? rule with { On = "headshot" } : rule)] }
        };
        Assert.Contains(PackValidator.Validate(elsewhere).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path.EndsWith(".spendsStacks", StringComparison.Ordinal));
    }
}
