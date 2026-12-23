using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0061 stage 3c in fights, on a test row for Agonizing Bite on the Diamondback: the mark from 0.2 s, the next bullet hit on it a forced
/// critical hit x1.2 (the factor read with the mark's key on), 5 s of forced critical hits after it, the mark again after the run (3 s later for
/// the same enemy alone), off at a reload. The mark's key stays off in the player's state, so the user's setting doesn't stand in a fight.
/// </summary>
public sealed class AgonizingBiteEngineTests : FightTests
{
    private const string BiteTalent = "weapon_talent_agonizing_bite", BiteKey = "agonizing_bite_marked_shot", BiteCrits = "test_bite_crits",
        BiteFactor = "test_bite_factor";

    private static CompiledPackExpressions BitePack(bool rows = true, Func<SimRoamingMark, SimRoamingMark>? change = null, bool hugePools = true)
    {
        var pack = CommittedPack().Pack;
        SimRoamingMark row = new()
        {
            Talent = BiteTalent,
            Key = BiteKey,
            Factor = BiteFactor,
            CritKey = BiteCrits,
            Near = 20,
            Far = 50,
            CritSeconds = 5,
            SameDelay = 3,
            RemoveDelay = 0.2,
            Retry = 0.5
        };
        var changed = pack with
        {
            Selectors = [.. pack.Selectors, new() { ID = BiteCrits, Name = "Critical hits running", Values = ["true"] }],
            Stats = [.. pack.Stats.Select(stat => hugePools && stat.ID is "enemy_target_health" or "enemy_target_armor" ? stat with { Formula = "1000000000" } : stat),
                new StatDefinition { ID = BiteFactor, Name = BiteFactor, Format = StatFormats.Percent, Formula = "1" }],
            Talents = [.. pack.Talents.Select(talent => talent.ID != BiteTalent ? talent : talent with
            {
                Modifiers = [.. talent.Modifiers, new StatModifier { Stat = BiteFactor, Op = ModifierOps.Mult, Value = new(0.2), RequiresContext = Requires(BiteKey) }]
            })],
            Simulation = pack.Simulation with { RoamingMarks = rows ? [(change ?? (same => same))(row)] : [] }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult BiteFight(CompiledPackExpressions pack, double? distance = 10, int? enemies = null, string setting = "", double duration = 20,
        bool targets = false, bool second = false)
    {
        // The Diamondback in hand, or second in a rotation from a G28 when it empties.
        var build = second
            ? BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_g28").WithEquipment("secondary_weapon", "secondary_weapon_diamondback")
                .WithTalentSelection("secondary_weapon", "talent", BiteTalent)
            : BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_diamondback").WithTalentSelection("primary_weapon", "talent", BiteTalent);
        var context = ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1")
            .Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0").Add("enemy_hit_rate", "0").Add(BiteKey, setting);
        DummyFightOptions options = new()
        {
            Duration = duration,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = enemies is not null,
            EnemiesAtOnce = enemies,
            FocusSeconds = enemies is null ? null : 1,
            Distance = distance,
            Rotation = second ? new("secondary_weapon") : null,
            CaptureFirstFightEvents = true
        };
        return enemies is null && !targets ? DummyWeaponSimulator.Run(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken);
    }

    // Each shot's time and its damage over the plain fight's: the same seed draws the same shots, none critical without the mark.
    private static (double Time, double Ratio)[] BiteShots(DummyFightResult fight, DummyFightResult plain)
    {
        var shots = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).OrderBy(e => e.Time).ToArray();
        var plainShots = TakenShots(plain);
        Assert.Equal(plainShots.Length, shots.Length);
        return [.. shots.Select((shot, i) => (shot.Time, shot.Damage / plainShots[i]))];
    }

    // The critical hit's ratio, from the bitten shots (the largest, x1.2 on it); every other shot is critical or plain.
    private static (double Critical, double[] Bitten) Classify((double Time, double Ratio)[] shots, double runSeconds = 5)
    {
        var top = shots.Max(shot => shot.Ratio);
        var critical = top / 1.2;
        Assert.True(critical > 1.01, $"critical {critical}");
        double[] bitten = [.. shots.Where(shot => Math.Abs(shot.Ratio - top) < 1e-9).Select(shot => shot.Time)];
        foreach (var (time, ratio) in shots.Where(shot => !bitten.Contains(shot.Time)))
        {
            var expected = bitten.Any(at => at < time && time < at + runSeconds) ? critical : 1;
            Assert.True(Math.Abs(ratio - expected) < 1e-9, $"shot at {time}: {ratio}, expected {expected}");
        }
        return (critical, bitten);
    }

    [Fact]
    public void AgonizingBiteMarksBitesAndRunsCriticalHits()
    {
        var fight = BiteFight(BitePack());
        var shots = BiteShots(fight, BiteFight(BitePack(rows: false)));
        var (_, bitten) = Classify(shots);
        // The first shot after the mark at 0.2 s consumes it.
        Assert.Equal(shots.First(shot => shot.Time >= 0.2).Time, bitten[0]);
        Assert.True(bitten.Length >= 2, $"{bitten.Length} bites");
        // The dummy alone: after a run of 5 s the search finds it again and waits 3 s.
        Assert.All(bitten.Zip(bitten.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 8 - 1e-9, $"{pair.First} then {pair.Second}"));
        Assert.Equal(bitten.Sum(at => Math.Min(5, 20 - at)), fight.TimedTriggerUptime[BiteCrits].Seconds, 6);
        Assert.Contains(fight.Limitations, note => note.StartsWith("Agonizing Bite marks an enemy from the fight's start", StringComparison.Ordinal));
        // The user's setting for the marked shot doesn't stand in the fight: the mark drives its key.
        Assert.Equal(TakenShots(fight), TakenShots(BiteFight(BitePack(), setting: "true")), new ToleranceComparer(1e-9));
    }

    [Fact]
    public void AReloadTakesTheMarkOffInAFight()
    {
        // Short runs and no wait for the same enemy: every shot after the first mark bites, until a reload takes the mark off for 6 s. (The
        // first search comes 6 s in too, in the first reload, which has no mark to take.)
        var pack = BitePack(change: row => row with { CritSeconds = 0.1, SameDelay = 0, RemoveDelay = 6 });
        var fight = BiteFight(pack, duration: 30);
        var shots = BiteShots(fight, BiteFight(BitePack(rows: false), duration: 30));
        var (_, bitten) = Classify(shots, 0.1);
        var reloads = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ReloadStarted && e.Time > bitten[0] && e.Time < 24).Select(e => e.Time).ToArray();
        Assert.NotEmpty(reloads);
        foreach (var reload in reloads)
        {
            Assert.DoesNotContain(bitten, at => at > reload && at < reload + 6);
            // Shots come back before the mark does, and the first after it bites.
            Assert.Contains(shots, shot => shot.Time > reload && shot.Time < reload + 6);
            if (shots.FirstOrDefault(shot => shot.Time >= reload + 6) is { Time: > 0 } next && reloads.All(other => other <= reload || other > next.Time))
            { Assert.Contains(next.Time, bitten); }
        }
    }

    [Fact]
    public void WithoutADistanceAgonizingBiteStepsAside()
    {
        // Its reaches need the enemies' distances: it reads the user's setting instead, and the result names it.
        var fight = BiteFight(BitePack(), distance: null, setting: "true");
        Assert.Equal(TakenShots(BiteFight(BitePack(rows: false), distance: null, setting: "true")), TakenShots(fight), new ToleranceComparer(1e-9));
        Assert.Contains(fight.Limitations, note => note.StartsWith("This fight has no distance", StringComparison.Ordinal) && note.Contains("Agonizing Bite", StringComparison.Ordinal));
        Assert.False(fight.TimedTriggerUptime.ContainsKey(BiteCrits));
    }

    [Fact]
    public void SeveralEnemiesTakeTheMarkInTurn()
    {
        // Three enemies at 10 m, the player moving on each second: the mark goes on a random one of them, and only a hit on it bites.
        var fight = BiteFight(BitePack(), enemies: 3);
        var shots = BiteShots(fight, BiteFight(BitePack(rows: false), enemies: 3));
        var (_, bitten) = Classify(shots);
        Assert.True(bitten.Length >= 2, $"{bitten.Length} bites");
        Assert.All(bitten.Zip(bitten.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 5 - 1e-9));
        // Only a hit on the marked enemy bites: were any hit to, each mark would be gone by the next shot (0.6 s), or by a reload.
        var removals = bitten.Length + fight.FirstFightEvents.Count(e => e.Kind == DummyEventKind.ReloadStarted);
        Assert.True(fight.TimedTriggerUptime[BiteKey].Seconds > 0.6 * removals, $"{fight.TimedTriggerUptime[BiteKey].Seconds} s over {removals}");
    }

    [Theory]
    [InlineData(BiteKey)]
    [InlineData(BiteCrits)]
    public void ASkillUseCantWaitForTheMarksKeys(string key)
    {
        // The mark's key is off in the player's state, and the run's end isn't an event, so neither could release a held skill.
        var pack = BitePack();
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_diamondback").WithTalentSelection("primary_weapon", "talent", BiteTalent)
            .WithActiveSkillSelection("skill_slot_1", "skill_assault_turret");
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
                Distance = 10,
                SkillUse = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = key })
            }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("skill-use-unsupported", error.Code);
        Assert.EndsWith(key, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ASearchBetweenAKillAndTheNextArrivalFindsNobody()
    {
        // One at a time, enemies that die, 1 s between a kill and the next arrival. With short runs and no wait every shot from 0.2 s bites,
        // the killing one too; the search 0.1 s after it finds nobody, and the next comes 100 s later, so nothing bites after that kill.
        var pack = BitePack(change: row => row with { CritSeconds = 0.1, SameDelay = 0, Retry = 100 }, hugePools: false);
        var fight = BiteFight(pack, targets: true);
        var kill = fight.FirstFightEvents.First(e => e.Kind == DummyEventKind.Kill).Time;
        Assert.Contains(fight.FirstFightEvents, e => e.Kind == DummyEventKind.TargetArrived && e.Time > kill + 0.5);
        var bites = fight.FirstFightEvents.Count(e => e.Kind == DummyEventKind.Shot && e.Time >= 0.2 && e.Time <= kill);
        Assert.True(bites >= 1, $"{bites} bites");
        Assert.True(fight.FirstFightEvents.Count(e => e.Kind == DummyEventKind.Shot && e.Time > kill) > 2);
        Assert.Equal(0.1 * bites, fight.TimedTriggerUptime[BiteCrits].Seconds, 6);
    }

    [Fact]
    public void TheDiamondbackSecondInARotationStillBites()
    {
        // The factor is read with the Diamondback in hand, where its modifiers apply; the mark and its run reach the G28 too.
        var fight = BiteFight(BitePack(), second: true, duration: 30);
        var plain = BiteFight(BitePack(rows: false), second: true, duration: 30);
        var shots = BiteShots(fight, plain);
        var (_, bitten) = Classify(shots);
        Assert.True(bitten.Length >= 2, $"{bitten.Length} bites");
        var g28 = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot && e.WeaponSlot == "primary_weapon").Select(e => e.Time).ToHashSet();
        Assert.Contains(shots, shot => g28.Contains(shot.Time) && shot.Ratio > 1.01);
    }
}
