using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0063: each enemy's tier (<c>simulation.targetTiers</c>) and keys held on the highest or lowest tier of enemy present
/// (<c>simulation.tierKeys</c>): High Priority Target's and Weakest Link's.
/// </summary>
public sealed class TargetTierStateTests
{
    private static readonly SimTierKey Top = new() { Talent = "hpt", Key = "top", Pick = SimTierKey.Highest };
    private static readonly SimTierKey Bottom = new() { Talent = "wl", Key = "bottom", Pick = SimTierKey.Lowest };

    private static SimTargetTier Tier(int profile, params (int Tier, double Share)[] shares) =>
        new() { Profile = profile, Tiers = [.. shares.Select(share => new SimTierShare { Tier = share.Tier, Share = share.Share })] };

    private static readonly ImmutableArray<SimTargetTier> Table = [Tier(5, (1, 1)), Tier(1, (3, 1)), Tier(7, (2, 1)), Tier(3, (3, 0.674), (1, 0.207), (2, 0.12)), Tier(4, (1, 0.458), (2, 0.458), (3, 0.084))];

    private static TargetTierState State(int[] profiles, Func<double>? roll = null) => new([Top, Bottom], Table, place => profiles[place % profiles.Length], roll);

    [Fact]
    public void TheHighestAndLowestTiersPresentHoldTheKeysAndTiesAllHold()
    {
        // Places 0 to 2: tiers 1, 3 and 2.
        var state = State([5, 1, 7]);
        Assert.True(state.Holds("top", 0, [0, 1, 2]));
        Assert.False(state.Holds("top", 1, [0, 1, 2]));
        Assert.False(state.Holds("top", 2, [0, 1, 2]));
        Assert.True(state.Holds("bottom", 1, [0, 1, 2]));
        Assert.False(state.Holds("bottom", 0, [0, 1, 2]));
        // Once the tier 1 enemy dies, the tier 2 one ranks highest; the tier 3 one alone holds both.
        Assert.True(state.Holds("top", 2, [1, 2]));
        Assert.True(state.Holds("top", 1, [1]));
        Assert.True(state.Holds("bottom", 1, [1]));
        // Two of one tier both hold.
        var ties = State([5, 5, 1]);
        Assert.True(ties.Holds("top", 0, [0, 1, 2]));
        Assert.True(ties.Holds("top", 1, [0, 1, 2]));
    }

    [Fact]
    public void AMixedProfileDrawsFromItsSharesInTheFightsOrder()
    {
        // Rolls 0.1, 0.7 and 0.9 on profile 3 (Tier 3 67.4%, then Tier 1 20.7%, then Tier 2 12.0%), whatever order the places are asked in.
        var rolls = new Queue<double>([0.1, 0.7, 0.9]);
        var state = State([3], () => rolls.Dequeue());
        Assert.Equal(2, state.Tier(2));
        Assert.Equal(3, state.Tier(0));
        Assert.Equal(1, state.Tier(1));
        Assert.Empty(rolls);
    }

    [Fact]
    public void WithoutARollAMixedProfileTakesItsLargestShareTheHigherTierOnATie()
    {
        Assert.Equal(3, State([3]).Tier(0));
        // Profile 4: Tier 1 and Tier 2 at 45.8% each.
        Assert.Equal(1, State([4]).Tier(0));
    }

    [Fact]
    public void AnEnemyOfNoProfileTiesAndOneOfAnUntieredProfileIsRefused()
    {
        var none = State([-1]);
        Assert.True(none.Holds("top", 0, [0, 1]));
        Assert.True(none.Holds("bottom", 1, [0, 1]));
        // Alone it needs no tier.
        var untiered = State([2]);
        Assert.True(untiered.Holds("top", 0, [0]));
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => untiered.Holds("top", 0, [0, 1])).Code);
    }
}

public abstract partial class FightTests
{
    private protected const string TopKey = "high_priority_target_active", TopTalent = "weapon_talent_high_priority_target";
    private protected const string BottomKey = "weakest_link_target_active", BottomTalent = "gear_talent_weakest_link", BottomStat = "weakest_link_damage_taken_factor";
}

public sealed class TargetTierEngineTests : FightTests
{
    // The committed pack with a table of these tests' own in place of its tiers (5 Tier 1, 7 Tier 2, 3 mixed, the rest Tier 3), High Priority
    // Target's key on the highest and Weakest Link's on the lowest, with Weakest Link's x1.3 as a factor on what its enemy takes. Without
    // rows, the pack with none of these, as it was before r236. Enemies are too strong to die, but profile 5's with frail set, which one
    // shot kills.
    private static CompiledPackExpressions TierPack(bool rows = true, bool frail = false)
    {
        var pack = CommittedPack().Pack;
        static SimTargetTier One(int profile, int tier) => new() { Profile = profile, Tiers = [new() { Tier = tier, Share = 1 }] };
        var table = Enumerable.Range(1, 20).Select(profile => profile switch
        {
            5 => One(5, 1),
            7 => One(7, 2),
            3 => new SimTargetTier { Profile = 3, Tiers = [new() { Tier = 3, Share = 0.674 }, new() { Tier = 1, Share = 0.207 }, new() { Tier = 2, Share = 0.119 }] },
            _ => One(profile, 3)
        }).ToImmutableArray();
        var others = pack.Simulation.TakenFactors.Where(row => row.Key != BottomKey).ToImmutableArray();
        var changed = pack with
        {
            Stats = [.. pack.Stats.Select(stat => stat.ID is "enemy_target_health" or "enemy_target_armor" ? stat with { Formula = frail ? "context_value('enemy_target') == 5 ? 1 : 1000000000" : "1000000000" } : stat)],
            Simulation = pack.Simulation with
            {
                TargetTiers = rows ? table : [],
                TierKeys = rows ? [new() { Talent = TopTalent, Key = TopKey, Pick = SimTierKey.Highest }, new() { Talent = BottomTalent, Key = BottomKey, Pick = SimTierKey.Lowest }] : [],
                TakenFactors = rows ? [.. others, new SimTakenFactor { Key = BottomKey, Stat = BottomStat }] : others
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static double[] TierShots(CompiledPackExpressions pack, string talent, int[] sequence, int? enemies = null, string setting = "",
        bool driven = true) => [.. TierEvents(pack, talent, sequence, enemies, setting, driven).Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage)];

    private static DummyEvent[] TierEvents(CompiledPackExpressions pack, string talent, int[] sequence, int? enemies = null, string setting = "",
        bool driven = true, bool sequenced = true, ulong seed = 1)
    {
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_shroud");
        var key = TopKey;
        if (talent == TopTalent) { build = build.WithTalentSelection("primary_weapon", "talent", TopTalent); }
        else { (build, key) = (build.WithEquipment("gloves", "gloves_overdogs").WithTalentSelection("gloves", "talent", BottomTalent), BottomKey); }
        var context = ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", sequence[0].ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0").Add("enemy_hit_rate", "0").Add(key, setting);
        DummyFightOptions options = new()
        {
            Duration = 20,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = seed,
            DriveSimpleBuffs = driven,
            IncludeIncoming = enemies is not null,
            EnemiesAtOnce = enemies,
            FocusSeconds = enemies is null ? null : 1,
            // Without talent triggers a fight has no sequence: the chosen target, the first, stands.
            TargetSequence = driven && sequenced ? [.. sequence] : default,
            CaptureFirstFightEvents = true
        };
        var result = DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken);
        return [.. result.FirstFightEvents.OrderBy(e => e.Time)];
    }

    private static double[] Ratios(double[] marked, double[] plain)
    {
        Assert.True(plain.Length > 5, $"only {plain.Length} shots");
        Assert.Equal(plain.Length, marked.Length);
        return [.. marked.Zip(plain, (a, b) => Math.Round(a / b, 6))];
    }

    [Theory]
    [InlineData(TopTalent, 2.25)]
    [InlineData(BottomTalent, 1.3)]
    public void OneEnemyAtATimeHoldsBothKeysWhateverTheSetting(string talent, double factor)
    {
        // A Tier 1 enemy, then Tier 3 ones: alone, each holds both keys, so every shot takes the bonus, the setting off or on.
        var plain = TierShots(TierPack(rows: false), talent, [5, 1]);
        Assert.All(Ratios(TierShots(TierPack(), talent, [5, 1]), plain), ratio => Assert.Equal(factor, ratio));
        Assert.All(Ratios(TierShots(TierPack(), talent, [5, 1], setting: "true"), plain), ratio => Assert.Equal(factor, ratio));
        // Without talent triggers (one profile: mixed targets need them) the setting stands.
        Assert.All(Ratios(TierShots(TierPack(), talent, [5], driven: false), TierShots(TierPack(rows: false), talent, [5], driven: false)), ratio => Assert.Equal(1, ratio));
    }

    [Theory]
    [InlineData(TopTalent, 2.25)]
    [InlineData(BottomTalent, 1.3)]
    public void SeveralAtOnceOnlyTheirTierHoldsTheKey(string talent, double factor)
    {
        // A Tier 1 enemy and a Tier 3 one at once, the player moving between them each second: High Priority Target raises the shots at the
        // first, Weakest Link those at the second, and the shots at the other aren't raised. Two of one tier both hold it.
        var mixed = Ratios(TierShots(TierPack(), talent, [5, 1], enemies: 2), TierShots(TierPack(rows: false), talent, [5, 1], enemies: 2));
        Assert.Contains(factor, mixed);
        Assert.Contains(1, mixed);
        Assert.All(mixed, ratio => Assert.True(ratio == factor || ratio == 1, $"ratio {ratio}"));
        var same = talent == TopTalent ? new[] { 5, 5 } : [1, 1];
        Assert.All(Ratios(TierShots(TierPack(), talent, same, enemies: 2), TierShots(TierPack(rows: false), talent, same, enemies: 2)), ratio => Assert.Equal(factor, ratio));
    }

    [Theory]
    [InlineData(TopTalent, 2.25)]
    [InlineData(BottomTalent, 1.3)]
    public void ADeathMovesTheKeyToThoseLeft(string talent, double factor)
    {
        // A Tier 2 enemy and a frail Tier 1 one at once, Tier 2 ones joining after it. High Priority Target passes the first by until the Tier 1
        // enemy dies, and then each of those left, all of one tier, holds the key. Weakest Link's holder, the Tier 2 one, holds it throughout.
        int[] sequence = [7, 5, 7, 7, 7, 7, 7, 7];
        var marked = TierEvents(TierPack(frail: true), talent, sequence, enemies: 2);
        var plain = TierEvents(TierPack(rows: false, frail: true), talent, sequence, enemies: 2);
        var kill = Assert.Single(plain, e => e.Kind == DummyEventKind.Kill).Time;
        Assert.Equal(kill, Assert.Single(marked, e => e.Kind == DummyEventKind.Kill).Time);
        double[] Shots(DummyEvent[] events, Func<double, bool> when) => [.. events.Where(e => e.Kind == DummyEventKind.Shot && when(e.Time)).Select(e => e.Damage)];
        var before = Shots(marked, time => time < kill).Zip(Shots(plain, time => time < kill), (a, b) => Math.Round(a / b, 6)).ToArray();
        Assert.NotEmpty(before);
        Assert.All(before, ratio => Assert.Equal(talent == TopTalent ? 1 : factor, ratio));
        Assert.All(Ratios(Shots(marked, time => time > kill), Shots(plain, time => time > kill)), ratio => Assert.Equal(factor, ratio));
    }

    [Fact]
    public void WithoutASequenceEachEnemyOfAMixedChosenTargetDrawsItsTier()
    {
        // Two of profile 3 at once, the chosen target: where their draws differ only one holds High Priority Target's key, where they tie both do.
        var (tiered, bare) = (TierPack(), TierPack(rows: false));
        var seen = new HashSet<string>();
        for (var seed = 1UL; seed <= 20 && seen.Count < 2; seed++)
        {
            double[] Shots(CompiledPackExpressions pack) => [.. TierEvents(pack, TopTalent, [3], enemies: 2, sequenced: false, seed: seed)
                .Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage)];
            var ratios = Ratios(Shots(tiered), Shots(bare));
            Assert.Contains(2.25, ratios);
            Assert.All(ratios, ratio => Assert.True(ratio is 1 or 2.25, $"ratio {ratio}"));
            seen.Add(ratios.Contains(1) ? "one" : "both");
        }
        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public void SeveralAtOnceAnUntieredProfileIsRefusedAndTheSettingGivesWay()
    {
        var pack = TierPack().Pack;
        var untiered = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with { TargetTiers = [.. pack.Simulation.TargetTiers.Where(row => row.Profile != 2)] }
        }).Compiled);
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => TierShots(untiered, TopTalent, [2, 1], enemies: 2)).Code);
        // Weakest Link's setting on doesn't leak into the shots at the Tier 1 enemy, nor raise those at the Tier 3 one twice.
        Assert.Equal(TierShots(TierPack(), BottomTalent, [5, 1], enemies: 2), TierShots(TierPack(), BottomTalent, [5, 1], enemies: 2, setting: "true"));
    }

    [Fact]
    public void TierRowsValidateAndRoundTrip()
    {
        var pack = TierPack().Pack;
        var loaded = PackValidator.Load(PackWriter.Write(pack));
        Assert.DoesNotContain(loaded.Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        Assert.Equal(pack.Simulation.TargetTiers.Length, loaded.Compiled!.Pack.Simulation.TargetTiers.Length);
        Assert.Equal(0.207, loaded.Compiled.Pack.Simulation.TargetTiers.Single(row => row.Profile == 3).Tiers[1].Share);
        Assert.Equal(pack.Simulation.TierKeys, loaded.Compiled.Pack.Simulation.TierKeys);
        int Errors(GamePack changed, string code) => PackValidator.Validate(changed).Diagnostics.Count(d => d.Code == code);
        GamePack Tiers(params SimTargetTier[] rows) => pack with { Simulation = pack.Simulation with { TargetTiers = [.. rows] } };
        GamePack Keys(params SimTierKey[] rows) => pack with { Simulation = pack.Simulation with { TierKeys = [.. rows] } };
        var top = pack.Simulation.TierKeys[0];
        SimTargetTier Row(int profile, params (int Tier, double Share)[] shares) => new() { Profile = profile, Tiers = [.. shares.Select(s => new SimTierShare { Tier = s.Tier, Share = s.Share })] };
        Assert.Equal(1, Errors(Tiers(Row(0, (1, 1))), "bad-sim-target-tier"));
        Assert.Equal(1, Errors(Tiers(Row(21, (1, 1))), "bad-sim-target-tier"));
        Assert.Equal(1, Errors(Tiers(Row(1, (1, 1)), Row(1, (2, 1))), "bad-sim-target-tier"));
        Assert.Equal(1, Errors(Tiers(Row(1, (4, 1))), "bad-sim-target-tier"));
        Assert.Equal(1, Errors(Tiers(Row(1, (1, 0.5), (2, 0.4))), "bad-sim-target-tier"));
        Assert.Equal(0, Errors(Tiers(Row(3, (3, 0.674), (1, 0.207), (2, 0.12))), "bad-sim-target-tier"));
        Assert.Equal(1, Errors(Tiers(Row(1, (1, 0.5), (1, 0.5))), "bad-sim-target-tier"));
        Assert.Equal(1, Errors(Keys(top with { Talent = "nobody" }), "bad-sim-tier-key"));
        Assert.Equal(1, Errors(Keys(top, top), "bad-sim-tier-key"));
        Assert.Equal(1, Errors(Keys(top with { Pick = "middle" }), "bad-sim-tier-key"));
        Assert.Equal(1, Errors(Keys(top with { Key = "enemy_difficulty" }), "bad-sim-tier-key"));
        Assert.Equal(1, Errors(Keys(top, top with { Talent = BottomTalent, Pick = SimTierKey.Lowest }), "bad-sim-tier-key"));
        Assert.True(Errors(pack with { Simulation = pack.Simulation with { TargetTiers = [] } }, "bad-sim-tier-key") >= 1);
        // A factor may name a tier key, but not one a trigger holds.
        var held = pack with { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers, new SimTriggerDefinition { Talent = BottomTalent, Key = BottomKey, On = "hit", Kind = "buff", Duration = 1, ResetOn = "target_death" }] } };
        Assert.True(Errors(held, "bad-sim-tier-key") >= 1);
        // Nor may a tier key gate a rule or a skill, whose requires is read once.
        var gate = ImmutableDictionary<string, string>.Empty.Add(TopKey, "true");
        var buff = pack.Simulation.Triggers.First(rule => rule.Kind == "buff" && rule.On.Length > 0 && rule.RequiresContext is null);
        var skill = pack.Simulation.Skills.First(rule => rule.RequiresContext is null && rule.Shield.Length == 0);
        bool Refused(GamePack changed, string code) => PackValidator.Validate(changed).Diagnostics.Any(d => d.Code == code && d.Path.EndsWith(".requires." + TopKey, StringComparison.Ordinal));
        Assert.True(Refused(pack with { Simulation = pack.Simulation with { Triggers = pack.Simulation.Triggers.Replace(buff, buff with { RequiresContext = gate }) } }, "bad-sim-trigger"));
        Assert.True(Refused(pack with { Simulation = pack.Simulation with { Skills = pack.Simulation.Skills.Replace(skill, skill with { RequiresContext = gate }) } }, "bad-sim-skill"));
    }
}
