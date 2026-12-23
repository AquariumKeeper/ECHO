using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static double[] Hits(DummyFightResult result) =>
        [.. result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyHit && entry.Damage > 0).Select(entry => entry.Damage)];
}

/// <summary>ADR 0051: counts of the enemies targeting the player (Aegis's Stoic), recounted in driven fights under enemy fire, set at the start
/// without talent triggers, and left to the settings without enemy fire.</summary>
public sealed class TargetCountTests : FightTests
{
    private const string Aegis = "gear_set_aegis";
    private const string StoicTargets = "stoic_player_targets", StoicDecoyTargets = "stoic_decoy_targets";

    private static SimTargetCount StoicRow(double radius = 100) =>
        new() { Talent = "gear_talent_stoic", Key = StoicTargets, DecoyKey = StoicDecoyTargets, Every = 1, Max = 8, Radius = radius };

    // The committed pack with Stoic's count (r204.candidate.1's row, the radius changed if asked), or without it, where fights keep the
    // user's counts.
    private static CompiledPackExpressions StoicCounted(double radius = 100)
    {
        var pack = CommittedPack().Pack;
        Assert.Equal(StoicRow(), Assert.Single(pack.Simulation.TargetCounts));
        return radius == 100 ? CommittedPack()
            : Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with { Simulation = pack.Simulation with { TargetCounts = [StoicRow(radius)] } }).Compiled);
    }

    private static CompiledPackExpressions Uncounted()
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with { Simulation = pack.Simulation with { TargetCounts = [] } }).Compiled);
    }

    private static DummyFightResult AegisFight(CompiledPackExpressions pack, bool driven = true, bool fire = true, int? targets = null, int attackers = 3,
        Func<DummyFightOptions, DummyFightOptions>? with = null, string target = "6", string difficulty = "4")
    {
        var context = Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", target).Add("enemy_difficulty", difficulty)
            .Add("enemy_hit_rate", fire ? "50" : "0").SetItem(DummyFightOptions.AttackersInput, attackers.ToString(CultureInfo.InvariantCulture));
        if (targets is { } count) { context = context.SetItem(StoicTargets, count.ToString(CultureInfo.InvariantCulture)); }
        var options = new DummyFightOptions
        {
            Duration = 30,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = driven,
            IncludeIncoming = fire,
            CaptureFirstFightEvents = true
        };
        return DummyWeaponSimulator.RunAgainstTargets(pack, SetBuild(pack.Pack, Aegis, 4), context, with?.Invoke(options) ?? options,
            cancellationToken: TestContext.Current.CancellationToken);
    }

    private static string TargetNames()
    {
        var inputs = CommittedPack().Pack.NumericContextInputs;
        return $"{inputs.Single(input => input.ID == StoicTargets).Name}, {inputs.Single(input => input.ID == StoicDecoyTargets).Name}";
    }

    [Fact]
    public void OneAtATimeTheAttackersCountThroughout()
    {
        // Under fire with talent triggers, one enemy at a time: the three attacking target the player all fight, whatever the user set, so
        // every hit is the one the setting 3 gives without the count. Ten attacking hold at eight.
        var counted = AegisFight(StoicCounted(), targets: 8);
        Assert.NotEmpty(Hits(counted));
        Assert.Equal(Hits(AegisFight(Uncounted(), targets: 3)), Hits(counted));
        Assert.NotEqual(Hits(AegisFight(Uncounted(), targets: 8)), Hits(counted));
        Assert.Equal(Hits(AegisFight(Uncounted(), targets: 8, attackers: 10)), Hits(AegisFight(StoicCounted(), attackers: 10)));
        Assert.Contains($"Set from the enemies targeting the player, not chosen: {TargetNames()}.", counted.Coverage.InputBasis, StringComparison.Ordinal);
        Assert.Contains(counted.Limitations, note => note.StartsWith("Stoic counts the enemies targeting you: those alive within 100 m, recounted every 1 s", StringComparison.Ordinal) &&
            note.EndsWith("With no fight distance, every enemy counts", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutTriggersTheAttackersAreSetAtTheStart()
    {
        // Without talent triggers the state never refreshes: the attackers are set once, at the start, in place of the setting.
        var counted = AegisFight(StoicCounted(), driven: false, targets: 0);
        Assert.NotEmpty(Hits(counted));
        Assert.Equal(Hits(AegisFight(Uncounted(), driven: false, targets: 3)), Hits(counted));
        Assert.Contains($"Set from the enemies attacking, at the start, not chosen: {TargetNames()}.", counted.Coverage.InputBasis, StringComparison.Ordinal);
        Assert.Contains(counted.Limitations, note => note.StartsWith("Without talent triggers, Stoic counts the 3 enemies attacking for the whole fight", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutEnemyFireTheSettingsStand()
    {
        foreach (var driven in new[] { true, false })
        {
            var counted = AegisFight(StoicCounted(), driven: driven, fire: false, targets: 2);
            Assert.DoesNotContain("enemies targeting the player", counted.Coverage.InputBasis, StringComparison.Ordinal);
            Assert.DoesNotContain("enemies attacking, at the start", counted.Coverage.InputBasis, StringComparison.Ordinal);
            Assert.DoesNotContain(counted.Limitations, note => note.Contains("counts the enemies", StringComparison.Ordinal));
        }
        // A driven fight without enemy fire names the user's setting among the set's; one under fire doesn't.
        var name = CommittedPack().Pack.NumericContextInputs.Single(input => input.ID == StoicTargets).Name;
        var build = SetBuild(CommittedPack().Pack, Aegis, 4);
        Assert.Contains(name, SetNoteOf(StoicCounted(), build, settings: [(StoicTargets, "2")]), StringComparison.Ordinal);
        Assert.DoesNotContain(name, SetNoteOf(StoicCounted(), build, fire: true, settings: [(StoicTargets, "2")]) ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void ASkillUseCantWaitForACount()
    {
        // Recounts aren't events, so nothing would release a skill waiting on the count (as for full armor, ADR 0050).
        var pack = StoicCounted();
        var context = Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "50");
        foreach (var key in new[] { StoicTargets, StoicDecoyTargets })
        {
            Assert.Equal("skill-use-unsupported", Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(pack,
                SetBuild(pack.Pack, Aegis, 4).WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb"), context, new()
                {
                    Duration = 30,
                    Mode = SimulationMode.Random,
                    Iterations = 1,
                    Seed = 1,
                    IncludeIncoming = true,
                    IncludeSkills = true,
                    DriveSimpleBuffs = true,
                    SkillUse = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = key })
                }, cancellationToken: TestContext.Current.CancellationToken)).Code);
        }
    }

    [Fact]
    public void EnemiesBeyondTheRadiusDontCount()
    {
        // At 150 m nobody is within Stoic's 100 m, so the count is 0; at 50 m the three attacking count.
        static DummyFightOptions At(DummyFightOptions options, double meters) => options with { Distance = meters };
        Assert.Equal(Hits(AegisFight(Uncounted(), targets: 0, with: options => At(options, 150))), Hits(AegisFight(StoicCounted(), targets: 5, with: options => At(options, 150))));
        Assert.Equal(Hits(AegisFight(Uncounted(), targets: 3, with: options => At(options, 50))), Hits(AegisFight(StoicCounted(), targets: 5, with: options => At(options, 50))));
        Assert.Equal(Hits(AegisFight(Uncounted(), targets: 0, with: options => At(options, 50))), Hits(AegisFight(StoicCounted(radius: 40), targets: 5, with: options => At(options, 50))));
    }

    [Fact]
    public void SeveralAtOnceTheCountFallsAsTheyDieAtTheNextRecount()
    {
        // Three at once, shrinking as they die: each hit takes the count of the living at the last whole second, the one the setting with that
        // many gives.
        static DummyFightOptions Group(DummyFightOptions options) => options with { EnemiesAtOnce = 3, ClearKills = 3, EnemiesShrink = true, Duration = 60 };
        var counted = AegisFight(StoicCounted(), targets: 8, attackers: 1, with: Group, target: "1", difficulty: "1");
        var kills = counted.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Kill).Select(entry => entry.Time).ToArray();
        Assert.True(kills.Length >= 2, $"{kills.Length} kills");
        var damage = Enumerable.Range(0, 4).ToDictionary(count => count,
            count => Hits(AegisFight(Uncounted(), targets: count, attackers: 1, with: Group, target: "1", difficulty: "1"))[0]);
        Assert.Equal(4, damage.Values.Distinct().Count());
        var hits = counted.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyHit && entry.Damage > 0).ToArray();
        Assert.Contains(hits, hit => hit.Time > kills[0] + 1);
        foreach (var hit in hits)
        {
            var recount = Math.Floor(hit.Time + 1e-9);
            Assert.Equal(damage[3 - kills.Count(kill => kill <= recount + 1e-9)], hit.Damage, 9);
        }
    }

    [Fact]
    public void ACountReadsItsLastRecount()
    {
        // Recounts every second from 0: a death at 2.5 s shows at 3 s, one at 4 s exactly shows at once; the cap holds.
        var state = new TargetCountState([StoicRow() with { Max = 2 }], _ => 3);
        string Read(double at, string key = StoicTargets) => state.Context(ImmutableDictionary<string, string>.Empty, at)[key];
        Assert.Equal("2", Read(0));
        state.Living(2.5, _ => 1);
        Assert.Equal("2", Read(2.9));
        Assert.Equal("1", Read(3));
        state.Living(4, _ => 0);
        Assert.Equal("0", Read(4));
        Assert.Equal("1", Read(3.99));
        Assert.Equal("0", Read(4, StoicDecoyTargets));
    }

    [Fact]
    public void WhileADecoyDrawsTheCountGoesToIt()
    {
        // A Decoy drawing from 1.5 s to 4.2 s: the recounts at 2, 3 and 4 s find the enemies on it; spent at 3.5 s, the one at 4 s finds them
        // back on the player.
        var state = new TargetCountState([StoicRow()], _ => 2);
        (string Player, string Decoy) Read(double at) =>
            (state.Context(ImmutableDictionary<string, string>.Empty, at)[StoicTargets], state.Context(ImmutableDictionary<string, string>.Empty, at)[StoicDecoyTargets]);
        state.Drawing(0, 1.4, 1.5, 4.2);
        Assert.Equal(("2", "0"), Read(1.9));
        Assert.Equal(("0", "2"), Read(2));
        Assert.Equal(("0", "2"), Read(4.1));
        Assert.Equal(("2", "0"), Read(5));
        state.Spent(0, 1.4, 1.5, 3.5);
        Assert.Equal(("0", "2"), Read(3.9));
        Assert.Equal(("2", "0"), Read(4));
        // A use first seen as it's spent draws from its start.
        state.Spent(0, 10, 10, 11.5);
        Assert.Equal(("0", "2"), Read(11));
        // Without a Decoy key, the player's count is still 0 while it draws.
        var bare = new TargetCountState([StoicRow() with { DecoyKey = "" }], _ => 2);
        bare.Drawing(0, 0, 0, 2);
        Assert.Equal("0", bare.Context(ImmutableDictionary<string, string>.Empty, 1)[StoicTargets]);
        Assert.False(bare.Context(ImmutableDictionary<string, string>.Empty, 1).ContainsKey(StoicDecoyTargets));
    }

    // An Aegis fight with a Decoy whose health is set, so it's spent after a few hits, on the counted pack or the committed one.
    private static DummyFightResult DecoyFight(CompiledPackExpressions pack, int? targets)
    {
        var context = Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "1")
            .Add("enemy_hit_rate", "100").SetItem(DummyFightOptions.AttackersInput, "3");
        if (targets is { } count) { context = context.SetItem(StoicTargets, count.ToString(CultureInfo.InvariantCulture)); }
        var decoy = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        {
            ActiveSkills = [.. pack.Pack.ActiveSkills.Select(entry => entry.ID != "skill_decoy" ? entry : entry with
            {
                PreviewOutputs = [.. entry.PreviewOutputs.Select(output => output.ID == "skill_health" ? output with { Formula = "100000" } : output)]
            })]
        }).Compiled);
        return DummyWeaponSimulator.RunAgainstTargets(decoy, SetBuild(decoy.Pack, Aegis, 4).WithActiveSkillSelection("skill_slot_1", "skill_decoy"), context, new()
        {
            Duration = 30,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            IncludeIncoming = true,
            IncludeSkills = true,
            DriveSimpleBuffs = true,
            CaptureFirstFightEvents = true
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void AfterADecoyIsSpentTheCountComesBackAtTheNextRecount()
    {
        // The Decoy draws the first hits and is spent; until the next whole second the recount that found the enemies on it stands, so
        // hits take no Stoic, then the three attacking count again.
        var counted = DecoyFight(StoicCounted(), targets: 8);
        var spent = counted.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyShotDrawn).Select(entry => entry.Time).ToArray();
        Assert.NotEmpty(spent);
        var (none, three) = (DecoyFight(Uncounted(), 0).FirstFightEvents.First(entry => entry.Kind == DummyEventKind.EnemyHit && entry.Damage > 0).Damage,
            DecoyFight(Uncounted(), 3).FirstFightEvents.First(entry => entry.Kind == DummyEventKind.EnemyHit && entry.Damage > 0).Damage);
        var after = counted.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyHit && entry.Damage > 0 && entry.Time > spent[^1] && entry.Time < spent[^1] + 3).ToArray();
        Assert.Contains(after, hit => Math.Floor(hit.Time + 1e-9) <= spent[^1]);
        Assert.Contains(after, hit => Math.Floor(hit.Time + 1e-9) > spent[^1]);
        foreach (var hit in after) { Assert.Equal(Math.Floor(hit.Time + 1e-9) <= spent[^1] ? none : three, hit.Damage, 9); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachEnemyCountsAtItsOwnDistance(bool group)
    {
        // Target distances of 50 and 150 m: one at a time, the three attacking count while the target in play (the arriving one's after a
        // kill) is within 100 m; three at once at 50, 150 and 50 m, shrinking, only those within it count, as they die in order.
        DummyFightOptions With(DummyFightOptions options) => group
            ? options with { TargetDistances = [50, 150, 50], EnemiesAtOnce = 3, ClearKills = 3, EnemiesShrink = true, Duration = 60 }
            : options with { TargetDistances = [50, 150] };
        var attackers = group ? 1 : 3;
        var counted = AegisFight(StoicCounted(), targets: 8, attackers: attackers, with: With, target: "1", difficulty: "1");
        var kills = counted.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Kill).Select(entry => entry.Time).ToArray();
        // The first kill is enough to move the count (the target at 150 m outlasts the player here).
        Assert.NotEmpty(kills);
        var damage = Enumerable.Range(0, 4).ToDictionary(count => count,
            count => Hits(AegisFight(Uncounted(), targets: count, attackers: attackers, with: With, target: "1", difficulty: "1"))[0]);
        int Expected(int dead) => group ? new[] { 2, 1, 1, 0 }[Math.Min(dead, 3)] : dead % 2 == 0 ? 3 : 0;
        // The hit that downs the player takes only what's left, so hits count until then.
        var downed = counted.FirstFightEvents.FirstOrDefault(entry => entry.Kind == DummyEventKind.Downed)?.Time ?? double.PositiveInfinity;
        var hits = counted.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyHit && entry.Damage > 0 && entry.Time < downed).ToArray();
        Assert.Contains(hits, hit => Expected(kills.Count(kill => kill <= Math.Floor(hit.Time + 1e-9) + 1e-9)) != Expected(0));
        foreach (var hit in hits) { Assert.Equal(damage[Expected(kills.Count(kill => kill <= Math.Floor(hit.Time + 1e-9) + 1e-9))], hit.Damage, 9); }
    }

    [Fact]
    public void RecountsFollowTheirInterval()
    {
        // Every 0.3 s: a death at 0.5 s shows at 0.6 s.
        var state = new TargetCountState([StoicRow() with { Every = 0.3 }], _ => 3);
        state.Living(0.5, _ => 2);
        Assert.Equal("3", state.Context(ImmutableDictionary<string, string>.Empty, 0.59)[StoicTargets]);
        Assert.Equal("2", state.Context(ImmutableDictionary<string, string>.Empty, 0.6)[StoicTargets]);
    }
}
