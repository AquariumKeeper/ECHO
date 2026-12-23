using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0077: a buff whose cooldown an event ends without starting it (<c>cutOn</c>, <c>cutGap</c>: Over the top).</summary>
public sealed class CooldownCutTests : FightTests
{
    // Seeing Red's shape: 20 s on, then a 60 s cooldown a hit ends, hits counting once a second.
    private static SimTriggerDefinition SeeingRed(string cutOn = "grenade_hit", double gap = 1) => new()
    {
        Talent = OverTheTop,
        Key = "test_red",
        On = "grenade_hit",
        Kind = "buff",
        Duration = 20,
        Every = 80,
        CutOn = cutOn,
        CutGap = cutOn.Length > 0 ? gap : 0,
        AnyEnemy = true
    };

    [Fact]
    public void ACutEndsTheCooldownAndStartsNothing()
    {
        static bool On(TimedBuffState state, double at) => state.Context(System.Collections.Immutable.ImmutableDictionary<string, string>.Empty, at).GetValueOrDefault("test_red") == "true";
        var state = new TimedBuffState([SeeingRed()]);
        state.Fire("grenade_hit", 10);
        Assert.True(On(state, 10));
        // While it's on a hit does nothing: no renewal, and no cut of the cooldown to come.
        state.Fire("grenade_hit", 15);
        Assert.True(On(state, 29.9));
        Assert.False(On(state, 30));
        // In the cooldown a hit ends it and starts nothing, nor does another within the second (the same burst's on other enemies); the next does.
        state.Fire("grenade_hit", 40);
        state.Fire("grenade_hit", 40);
        state.Fire("grenade_hit", 40.9);
        Assert.False(On(state, 40.9));
        state.Fire("grenade_hit", 41);
        Assert.True(On(state, 41));
        Assert.False(On(state, 61));
        // A hit once the cooldown has run starts it, with no cut to spend.
        state.Fire("grenade_hit", 121);
        Assert.True(On(state, 121));
        // The buff's own end is the cooldown's start.
        state.Fire("grenade_hit", 141);
        Assert.False(On(state, 141));
        state.Fire("grenade_hit", 142);
        Assert.True(On(state, 142));
        // Without the field the cooldown runs whole.
        var whole = new TimedBuffState([SeeingRed(cutOn: "")]);
        foreach (var at in new[] { 10d, 40, 41, 89.9 }) { whole.Fire("grenade_hit", at); }
        Assert.False(On(whole, 89.9));
        whole.Fire("grenade_hit", 90);
        Assert.True(On(whole, 90));
        // Another event may cut it too, and that one starts nothing outside a cooldown.
        var other = new TimedBuffState([SeeingRed(cutOn: "crit", gap: 0)]);
        other.Fire("crit", 1);
        Assert.False(On(other, 1));
        other.Fire("grenade_hit", 2);
        other.Fire("crit", 30);
        Assert.False(On(other, 30));
        other.Fire("grenade_hit", 30);
        Assert.True(On(other, 30));
    }

    [Fact]
    public void ABurstOnSeveralEnemiesCutsTheCooldownOnce()
    {
        // Three bursts about 1.9 s apart, each on three enemies: the first starts a 1 s buff, the second cuts its cooldown, the third starts it again.
        static double Seconds(SimTriggerDefinition rule) =>
            GrenadeEventFight(GrenadeEventPack("100000", rule), [OverTheTop], enemies: 3).TimedTriggerUptime["test_red"].Seconds;
        var rule = SeeingRed() with { Duration = 1 };
        Assert.Equal(2, Seconds(rule), 9);
        Assert.Equal(1, Seconds(rule with { CutOn = "", CutGap = 0 }), 9);
        // Without the gap the second burst's next enemy would start it in the same moment.
        Assert.Equal(3, Seconds(rule with { CutGap = 0 }), 9);
    }

    [Fact]
    public void CutsAreCheckedAndWritten()
    {
        var pack = GrenadeEventPack("100000", SeeingRed());
        var written = PackValidator.Load(PackWriter.Write(pack.Pack)).Compiled!.Pack.Simulation.Triggers.Single(rule => rule.Key == "test_red");
        Assert.Equal(("grenade_hit", 1d), (written.CutOn, written.CutGap));
        string[] Errors(SimTriggerDefinition rule) => [.. PackValidator.Validate(pack.Pack with
        {
            Simulation = pack.Pack.Simulation with { Triggers = [.. pack.Pack.Simulation.Triggers.Select(old => old.Key == "test_red" ? rule : old)] }
        }).Diagnostics.Where(d => d.Severity == "error" && d.Path.EndsWith(".cutOn", StringComparison.Ordinal)).Select(d => d.Code)];
        Assert.Empty(Errors(SeeingRed()));
        Assert.Empty(Errors(SeeingRed(gap: 0)));
        // An enemy's death may cut it, on a rule hearing any enemy too: nothing is held on an enemy.
        Assert.True((SeeingRed(cutOn: "target_death") with { On = "kill" }).AnyEnemyFits);
        Assert.False((SeeingRed(cutOn: "") with { On = "kill", ResetOn = "target_death" }).AnyEnemyFits);
        SimTriggerDefinition[] wrong =
        [
            SeeingRed(cutOn: "nothing"),
            SeeingRed(cutOn: "") with { CutGap = 1 },
            SeeingRed(gap: -1),
            SeeingRed(gap: 601),
            SeeingRed(gap: double.NaN),
            // No cooldown to cut: none, one no longer than the buff, or one that isn't its own.
            SeeingRed() with { Every = 0 },
            SeeingRed() with { Every = 20 },
            SeeingRed() with { EveryGroup = "shared" },
            // A cut passes no gate, and nothing else ends the buff.
            SeeingRed() with { WhileArmorBelow = 0.5 },
            SeeingRed() with { Within = 10 },
            SeeingRed() with { Chance = 0.5 },
            SeeingRed() with { Count = 2 },
            SeeingRed() with { CancelOn = "swap" },
            SeeingRed() with { Kind = "ready", AnyEnemy = false }
        ];
        Assert.All(wrong, rule => Assert.Equal(["bad-sim-trigger"], Errors(rule)));
        // One without a duration is refused before that, as any buff is.
        Assert.False((SeeingRed() with { Duration = 0 }).CutFits);
        Assert.Throws<SimulationException>(() => new TimedBuffState([SeeingRed() with { Every = 20 }]));
    }
}
