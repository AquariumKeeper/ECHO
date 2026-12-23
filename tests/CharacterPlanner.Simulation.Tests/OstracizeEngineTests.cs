using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static ImmutableDictionary<string, string> Requires(string key) => ImmutableDictionary<string, string>.Empty.Add(key, "true");
}

/// <summary>
/// ADR 0061 stage 3b in fights, on Ostracize's likely rows: with two or more living enemies, the first hit while nobody is marked marks that
/// enemy for 15 s, not renewed; while a mark exists the player's damage is x1.3 (a key on the player, <c>anyKey</c>), x1/1.3 on the marked
/// enemy (a 3a factor), and the marked enemy's fire is x7 (its hidden key, which only its own fire reads). With one enemy at a time nothing marks.
/// </summary>
public sealed class OstracizeEngineTests : FightTests
{
    private const string OstracizeTalent = "gear_talent_ostracize", OstracizeMark = "test_ostracize_marked", OstracizeAny = "test_ostracize_mark_exists",
        OstracizeCrowd = "test_ostracize_crowd", OstracizeFactor = "test_ostracize_marked_factor", OstracizeLimit = "test_ostracize_limit";

    // The committed pack with Ostracize's 30% keyed on a mark existing, and with rows driving it, or without them (the key then the user's).
    // The committed rows and modifiers (r226) give way to these: the weapon 30% alone, as the pack had it before.
    private static CompiledPackExpressions OstracizePack(bool rows = true, bool sevenfold = true, bool hugePools = true, double markedFactor = 1 / 1.3)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Selectors = [.. pack.Selectors, new() { ID = OstracizeMark, Name = "Marked", Values = ["true"] }, new() { ID = OstracizeAny, Name = "A mark exists", Values = ["true"] },
                new() { ID = OstracizeCrowd, Name = "Two or more enemies", Values = ["true"] }],
            Stats = [.. pack.Stats.Select(stat => hugePools && stat.ID is "enemy_target_health" or "enemy_target_armor" ? stat with { Formula = "1000000000" } : stat),
                new StatDefinition { ID = OstracizeFactor, Name = OstracizeFactor, Format = StatFormats.Percent, Formula = "1" },
                new StatDefinition { ID = OstracizeLimit, Name = OstracizeLimit, Format = StatFormats.Integer, Formula = "1" }],
            Talents = [.. pack.Talents.Select(talent => talent.ID != OstracizeTalent ? talent : talent with
            {
                Modifiers = [new StatModifier { Stat = "weapon_damage_multiplier", Op = ModifierOps.Mult, Value = new(0.3), RequiresContext = Requires(OstracizeAny) },
                    new StatModifier { Stat = OstracizeFactor, Op = ModifierOps.Mult, Value = new(markedFactor - 1), RequiresContext = Requires(OstracizeMark) },
                    .. sevenfold ? [new StatModifier { Stat = "enemy_damage_taken_factor", Op = ModifierOps.Mult, Value = new(6), RequiresContext = Requires(OstracizeMark) }] : Array.Empty<StatModifier>()]
            })],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != OstracizeTalent), .. rows ? [
                    new SimTriggerDefinition { Talent = OstracizeTalent, Key = OstracizeCrowd, Kind = "count", AtLeast = 2 },
                    new SimTriggerDefinition { Talent = OstracizeTalent, Key = OstracizeMark, On = "hit", Kind = "buff", Duration = 15, NoRenew = true, ResetOn = "target_death",
                        LimitStat = OstracizeLimit, LimitBlocks = true, WhileKey = OstracizeCrowd, EndsWithGate = true, AnyKey = OstracizeAny }] : Array.Empty<SimTriggerDefinition>()],
                TakenFactors = rows ? [new SimTakenFactor { Key = OstracizeMark, Stat = OstracizeFactor }] : [],
                StatusCycles = []
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult OstracizeFight(CompiledPackExpressions pack, int? enemies = 3, bool targets = true, string setting = "", double duration = 12,
        int hitRate = 0, int? clear = null)
    {
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_g28")
            .WithEquipment("knees", "knees_blacklisters").WithTalentSelection("knees", "talent", OstracizeTalent);
        var context = ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1")
            .Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0")
            .Add("enemy_hit_rate", hitRate.ToString(System.Globalization.CultureInfo.InvariantCulture)).Add(OstracizeAny, setting).Add(OstracizeMark, setting);
        DummyFightOptions options = new()
        {
            Duration = duration,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = enemies is not null || hitRate > 0,
            EnemiesAtOnce = enemies,
            FocusSeconds = enemies is null ? null : 1,
            EnemiesShrink = clear is not null,
            ClearKills = clear,
            CaptureFirstFightEvents = true
        };
        return targets ? DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void OstracizeMarksOneEnemyAndRaisesTheOthers()
    {
        // Three enemies, the player moving on each second. The first hit marks the first enemy unraised; then hits on it take x1.3 x 1/1.3,
        // and hits on the other two x1.3, for the mark's 15 s, not renewed.
        var marked = OstracizeFight(OstracizePack());
        var plainShots = TakenShots(OstracizeFight(OstracizePack(rows: false)));
        var shots = marked.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).OrderBy(e => e.Time).ToArray();
        Assert.Equal(plainShots.Length, shots.Length);
        var ratios = shots.Select((shot, i) => shot.Damage / plainShots[i]).ToArray();
        Assert.All(ratios, ratio => Assert.True(Math.Abs(ratio - 1) < 1e-9 || Math.Abs(ratio - 1.3) < 1e-9, $"ratio {ratio}"));
        // The first second is on the marked enemy: no shot raised.
        Assert.All(Enumerable.Range(0, shots.Length).Where(i => shots[i].Time < 1), i => Assert.Equal(1, ratios[i], 9));
        // Hits on the others, raised, and back on the marked one, not, through to the end: one mark, never moved.
        Assert.Contains(Enumerable.Range(0, shots.Length), i => shots[i].Time is > 1 and < 3 && Math.Abs(ratios[i] - 1.3) < 1e-9);
        Assert.Contains(Enumerable.Range(0, shots.Length), i => shots[i].Time > 9 && Math.Abs(ratios[i] - 1.3) < 1e-9);
        Assert.Contains(Enumerable.Range(0, shots.Length), i => shots[i].Time > 3 && Math.Abs(ratios[i] - 1) < 1e-9);
        // The mark exists from the first hit to the end.
        Assert.Equal(12 - shots[0].Time, marked.TimedTriggerUptime[OstracizeAny].Seconds, 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OneEnemyAtATimeNeverMarks(bool targets)
    {
        // The owner's call: one enemy at a time, Ostracize gives nothing, whatever the setting says; the result says why.
        var alone = OstracizeFight(OstracizePack(), enemies: null, targets: targets, setting: "true");
        var plain = TakenShots(OstracizeFight(OstracizePack(rows: false), enemies: null, targets: targets));
        Assert.Equal(plain, TakenShots(alone), new ToleranceComparer(1e-9));
        Assert.Equal(0, alone.TimedTriggerUptime[OstracizeAny].Seconds);
        Assert.Contains($"With one enemy at a time these count that one enemy: {OstracizeCrowd}, so what waits on more never comes", alone.Limitations);
        Assert.DoesNotContain(alone.Limitations, note => note.StartsWith("With one enemy at a time these stay as set", StringComparison.Ordinal));
        // Without the rows the setting stands: every shot is raised.
        var set = TakenShots(OstracizeFight(OstracizePack(rows: false), enemies: null, targets: targets, setting: "true"));
        Assert.All(Enumerable.Range(0, set.Length), i => Assert.Equal(plain[i] * 1.3, set[i], 6));
    }

    [Fact]
    public void TheMarkClearsAsTheGroupFallsToOne()
    {
        // Two enemies in all, the marked one taking a tenth here (x0.13) so the other dies first. Until the first kill both fights shoot alike,
        // so each shot's ratio to the plain fight's says which enemy it hit: 0.13 the marked one, 1.3 the other. The killing shot was a 1.3,
        // so the enemy left holds the mark, and it goes at that kill. Without endsWithGate it would hold its 15 s.
        var fight = OstracizeFight(OstracizePack(hugePools: false, markedFactor: 0.1), enemies: 2, clear: 2, duration: 30);
        var plain = TakenShots(OstracizeFight(OstracizePack(rows: false, hugePools: false), enemies: 2, clear: 2, duration: 30));
        var kill = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Kill).Min(e => e.Time);
        var shots = fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot && e.Time <= kill).OrderBy(e => e.Time).ToArray();
        // The killing shot deals only what was left, so it's at most 1.3, and far above the marked enemy's 0.13.
        Assert.InRange(shots[^1].Damage / plain[shots.Length - 1], 0.5, 1.3 + 1e-9);
        Assert.True(kill - shots[0].Time < 15, "the mark ran out before the kill");
        // On from the first shot to the kill, and never again with one enemy left.
        Assert.Equal(kill - shots[0].Time, fight.TimedTriggerUptime[OstracizeAny].Seconds, 6);
    }

    [Fact]
    public void TheMarkedEnemysFireIsSevenfold()
    {
        // Three enemies firing at every attempt: hits from the marked one are x7, the others' as they were.
        var sevenfold = OstracizeFight(OstracizePack(), hitRate: 100, duration: 6);
        var plain = OstracizeFight(OstracizePack(sevenfold: false), hitRate: 100, duration: 6);
        // The hit that downs the player takes only what's left, so it's left out.
        DummyEvent[] HitEvents(DummyFightResult result)
        {
            var downs = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Downed).Select(e => e.Time).ToHashSet();
            return [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.EnemyHit && !downs.Contains(e.Time))];
        }
        double[] Hits(DummyFightResult result) => [.. HitEvents(result).Select(e => e.Damage)];
        var hits = Hits(sevenfold);
        var low = Hits(plain).Min();
        // In the first second the player is on the marked enemy, so the x7 there is the enemy being shot's own fire.
        Assert.Contains(HitEvents(sevenfold), hit => hit.Time < 1 && Math.Abs(hit.Damage - 7 * low) < 1e-6 * low);
        Assert.All(Hits(plain), hit => Assert.Equal(low, hit, 6));
        Assert.Contains(hits, hit => Math.Abs(hit - 7 * low) < 1e-6 * low);
        Assert.Contains(hits, hit => Math.Abs(hit - low) < 1e-6 * low);
        Assert.All(hits, hit => Assert.True(Math.Abs(hit - low) < 1e-6 * low || Math.Abs(hit - 7 * low) < 1e-6 * low, $"hit {hit}"));
    }
}
