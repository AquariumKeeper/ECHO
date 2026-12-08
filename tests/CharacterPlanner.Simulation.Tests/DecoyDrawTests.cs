using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0053: keys for an enemy that isn't targeting the player (Behind You, In Plain Sight), on in driven fights under enemy fire
/// while a Decoy draws the fire and off otherwise, off from the start without talent triggers, and left to the settings without enemy fire.</summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string BehindYou = "weapon_talent_behind_you", NotTargeting = "target_not_targeting_player";

    // The committed pack with a Decoy draw for Behind You alone (the committed pack has three rows since R208), or without one. The Decoy's health is set as
    // TargetCountTests' is (three enemies at full fire spend it within a second), or past spending, and its length if asked.
    private static CompiledPackExpressions DrawPack(bool drawn, string health = "100000", string? length = null)
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            ActiveSkills = [.. pack.ActiveSkills.Select(entry => entry.ID != "skill_decoy" ? entry : entry with
            {
                PreviewOutputs = [.. entry.PreviewOutputs.Select(output => output.ID == "skill_health" ? output with { Formula = health }
                    : output.ID == "duration_seconds" && length is not null ? output with { Formula = length } : output)]
            })],
            Simulation = pack.Simulation with { DecoyDraws = drawn ? [new() { Talent = BehindYou, Key = NotTargeting }] : [] }
        }).Compiled);
    }

    private static DummyFightResult BehindYouFight(CompiledPackExpressions pack, string setting, bool driven = true, bool fire = true, bool decoy = true,
        Func<DummyFightOptions, DummyFightOptions>? with = null, string? second = null, string difficulty = "1")
    {
        var context = Context.Add("enemy_target", "6").Add("enemy_difficulty", difficulty).Add("enemy_hit_rate", fire ? "100" : "0")
            .SetItem(DummyFightOptions.AttackersInput, "3").SetItem(NotTargeting, setting);
        var build = WithTalent(pack.Pack, BuildSnapshot.Create(pack.Pack), BehindYou);
        if (decoy) { build = build.WithActiveSkillSelection("skill_slot_1", "skill_decoy"); }
        if (second is not null) { build = build.WithActiveSkillSelection("skill_slot_2", second); }
        var options = new DummyFightOptions
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            IncludeIncoming = fire,
            IncludeSkills = fire,
            DriveSimpleBuffs = driven,
            CaptureFirstFightEvents = true
        };
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, context, with?.Invoke(options) ?? options, cancellationToken: TestContext.Current.CancellationToken);
    }

    // The fight's shots up to its first kill, by time: later ones may differ as kills come sooner.
    private static ImmutableSortedDictionary<double, double> ShotsBeforeAKill(DummyFightResult result)
    {
        var kill = result.FirstFightEvents.Where(entry => entry.Kind is DummyEventKind.Kill or DummyEventKind.OutrightKill).Select(entry => entry.Time).DefaultIfEmpty(double.MaxValue).Min();
        return result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot && entry.Time < kill)
            .GroupBy(entry => entry.Time).ToImmutableSortedDictionary(group => group.Key, group => group.Sum(entry => entry.Damage));
    }

    private static string DrawName() => CommittedPack().Pack.Selectors.Single(selector => selector.ID == NotTargeting).Name;

    [Fact]
    public void TheCommittedPackDrawsForTheThreeTalents()
    {
        // R208's rows: both Behind Yous on their setting, In Plain Sight on the Mantis's, each a selector whose only value is true.
        Assert.Equal(
            [(BehindYou, NotTargeting), ("weapon_talent_perfect_behind_you", NotTargeting), ("weapon_talent_in_plain_sight", "mantis_target_not_targeting_you")],
            CommittedPack().Pack.Simulation.DecoyDraws.Select(row => (row.Talent, row.Key)));
        foreach (var key in new[] { NotTargeting, "mantis_target_not_targeting_you" })
        {
            Assert.Contains(CommittedPack().Pack.Selectors, selector => selector.ID == key && selector.Values.SequenceEqual(["true"]));
        }
    }

    [Fact]
    public void BehindYouTakesItsBonusOnlyWhileTheDecoyDraws()
    {
        // Under fire with talent triggers, the user's setting on: every shot while the Decoy's use runs takes Behind You, as the setting on
        // gives without the draw, and every shot outside it doesn't, as the setting off gives.
        var drawn = BehindYouFight(DrawPack(true), "true");
        var (on, off) = (ShotsBeforeAKill(BehindYouFight(DrawPack(false), "true")), ShotsBeforeAKill(BehindYouFight(DrawPack(false), "")));
        var drawnTimes = drawn.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyShotDrawn).Select(entry => entry.Time).ToArray();
        Assert.NotEmpty(drawnTimes);
        // The Decoy is spent by the first hit on the player after its last drawn shot, at the latest.
        var spent = drawn.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.EnemyHit && entry.Time > drawnTimes[^1]).Time;
        var shots = ShotsBeforeAKill(drawn);
        var (taken, without) = (0, 0);
        foreach (var (time, damage) in shots)
        {
            // A miss deals nothing either way.
            if (!on.TryGetValue(time, out var full) || !off.TryGetValue(time, out var plain) || full == plain) { continue; }
            if (time >= drawnTimes[0] && time <= drawnTimes[^1]) { Assert.Equal(full, damage, 9); taken++; }
            else if (time >= spent) { Assert.Equal(plain, damage, 9); without++; }
        }
        Assert.True(taken > 0, "no shot while the Decoy drew");
        Assert.True(without > 0, "no shot after the Decoy");
        Assert.Contains($"Set from a Decoy's draw, not chosen: {DrawName()}.", drawn.Coverage.InputBasis, StringComparison.Ordinal);
        Assert.Contains(drawn.Limitations, note => note == "Behind You reads an enemy as not targeting you only while a Decoy draws the fire. Otherwise every enemy targets you, those that can't fire too");
    }

    [Fact]
    public void ADecoyRunningItsLengthDrawsFromItsUseToItsEnd()
    {
        // A Decoy that isn't spent, used at 0 and lasting 3 s: the shot at its use and every one before its end take Behind You; every
        // one after it doesn't.
        const string Health = "1000000000000";
        var drawn = BehindYouFight(DrawPack(true, Health, "3"), "true");
        var (on, off) = (ShotsBeforeAKill(BehindYouFight(DrawPack(false, Health, "3"), "true")), ShotsBeforeAKill(BehindYouFight(DrawPack(false, Health, "3"), "")));
        var (taken, without) = (0, 0);
        foreach (var (time, damage) in ShotsBeforeAKill(drawn))
        {
            if (!on.TryGetValue(time, out var full) || !off.TryGetValue(time, out var plain) || full == plain || Math.Abs(time - 3) < 1e-6) { continue; }
            Assert.Equal(time < 3 ? full : plain, damage, 9);
            if (time < 3) { taken++; } else { without++; }
        }
        Assert.Equal(on[0], ShotsBeforeAKill(drawn)[0], 9);
        Assert.NotEqual(off[0], on[0]);
        Assert.True(taken > 5, "too few shots while the Decoy drew");
        Assert.True(without > 0, "no shot after the Decoy");
    }

    [Fact]
    public void WithoutADecoyEveryEnemyTargetsYou()
    {
        // No Decoy in a driven fight under fire: the setting on gives nothing.
        var drawn = BehindYouFight(DrawPack(true), "true", decoy: false);
        var off = BehindYouFight(DrawPack(false), "", decoy: false);
        Assert.NotEmpty(ShotsBeforeAKill(drawn));
        Assert.Equal(ShotsBeforeAKill(off), ShotsBeforeAKill(drawn));
        Assert.Contains(drawn.Limitations, note => note == "Behind You reads an enemy as not targeting you only while a Decoy draws the fire; with no Decoy in the fight, never: every enemy targets you, those that can't fire too");
    }

    [Fact]
    public void WithoutTriggersTheKeyIsOffThroughout()
    {
        // Without talent triggers the key is set off at the start; the Decoy's draw isn't followed.
        var drawn = BehindYouFight(DrawPack(true), "true", driven: false);
        Assert.NotEmpty(ShotsBeforeAKill(drawn));
        Assert.Equal(ShotsBeforeAKill(BehindYouFight(DrawPack(false), "", driven: false)), ShotsBeforeAKill(drawn));
        Assert.Contains($"Set off, as every enemy targets the player, not chosen: {DrawName()}.", drawn.Coverage.InputBasis, StringComparison.Ordinal);
        Assert.Contains(drawn.Limitations, note => note == "Without talent triggers, Behind You reads every enemy as targeting you for the whole fight; a Decoy drawing the fire isn't followed");
    }

    [Fact]
    public void WithoutEnemyFireTheSettingStands()
    {
        foreach (var driven in new[] { true, false })
        {
            var drawn = BehindYouFight(DrawPack(true), "true", driven: driven, fire: false);
            Assert.NotEmpty(ShotsBeforeAKill(drawn));
            Assert.Equal(ShotsBeforeAKill(BehindYouFight(DrawPack(false), "true", driven: driven, fire: false)), ShotsBeforeAKill(drawn));
            Assert.DoesNotContain("Decoy's draw", drawn.Coverage.InputBasis, StringComparison.Ordinal);
            Assert.DoesNotContain(drawn.Limitations, note => note.Contains("not targeting you", StringComparison.Ordinal) || note.Contains("targeting you for the whole fight", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void ASkillUseCantWaitForADecoyDraw()
    {
        // A Decoy spent by its health ends at once, with no event, so nothing would release a skill waiting on the key.
        var refused = Assert.Throws<SimulationException>(() => BehindYouFight(DrawPack(true), "", second: "skill_explosive_sticky_bomb",
            with: options => options with
            {
                SkillUse = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_2", new() { When = SkillUseCondition.KeyOn, Key = NotTargeting })
            }));
        Assert.Equal(("skill-use-unsupported", $"A skill use can wait only for a key the build's rules drive, with talent triggers on: {NotTargeting}"), (refused.Code, refused.Message));
    }
}
