using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static double[] TakenShots(DummyFightResult result) =>
        [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).OrderBy(e => e.Time).Select(e => e.Damage)];

    private protected sealed class ToleranceComparer(double tolerance) : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= tolerance * Math.Max(1, Math.Abs(x));
        public int GetHashCode(double obj) => 0;
    }
}

/// <summary>
/// ADR 0061 stage 3a: a factor on all the player's damage an enemy takes while it holds a key (<see cref="SimTakenFactor"/> in
/// <c>simulation.takenFactors</c>). Here Opportunistic's shape: a 5 s mark on each enemy a marksman rifle hits, ×1.1 on what it takes.
/// The key stays off in the player's state, so the pack's own modifiers on it don't apply in such fights and nothing counts twice.
/// </summary>
public sealed class TakenFactorEngineTests : FightTests
{
    private const string TakenKey = "opportunistic_target_active", TakenTalent = "gear_talent_opportunistic", TakenStat = "test_opportunistic_taken_factor";

    // The committed pack with Opportunistic's mark (each marksman rifle or shotgun pellet, 5 s, held on each enemy) and its factor, or
    // without either. The factor stat is 1, and 1.1 with the key on through the talent. The committed rows (r225) give way to these.
    private static CompiledPackExpressions TakenPack(bool rows = true, bool hugePools = false, double duration = 5)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Stats = [.. pack.Stats.Select(stat => hugePools && stat.ID is "enemy_target_health" or "enemy_target_armor" ? stat with { Formula = "1000000000" } : stat),
                new StatDefinition { ID = TakenStat, Name = TakenStat, Format = StatFormats.Percent, Formula = "1" }],
            Talents = [.. pack.Talents.Select(talent => talent.ID == TakenTalent ? talent with
            {
                Modifiers = [.. talent.Modifiers, new StatModifier { Stat = TakenStat, Op = ModifierOps.Flat, Value = new(0.1),
                    RequiresContext = ImmutableDictionary<string, string>.Empty.Add(TakenKey, "true") }]
            } : talent)],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != TakenTalent),
                    .. rows ? [new SimTriggerDefinition { Talent = TakenTalent, Key = TakenKey, On = "hit_pellet", Kind = "buff",
                        Duration = duration, ResetOn = "target_death", WeaponTags = ["weapon_type_marksman_rifle", "weapon_type_shotgun"] }] : Array.Empty<SimTriggerDefinition>()],
                TakenFactors = rows ? [new SimTakenFactor { Key = TakenKey, Stat = TakenStat }] : [],
                StatusCycles = []
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult TakenFight(CompiledPackExpressions pack, bool targets = true, string setting = "", bool driven = true,
        string? skill = null, double duration = 20, bool trauma = false, int? enemies = null, string weapon = "primary_weapon_g28",
        SkillUseCondition? use = null)
    {
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", weapon)
            .WithEquipment("backpack", "backpack_n_5_11_tactical_backpack").WithTalentSelection("backpack", "talent", TakenTalent);
        if (skill is not null) { build = build.WithActiveSkillSelection("skill_slot_1", skill); }
        if (trauma) { build = build.WithEquipment("chest", "chest_n_5_11_tactical_chest").WithTalentSelection("chest", "talent", "gear_talent_trauma"); }
        var context = ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1")
            .Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0").Add("enemy_hit_rate", "0").Add(TakenKey, setting);
        DummyFightOptions options = new()
        {
            Duration = duration,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = driven,
            IncludeSkills = skill is not null,
            // Damaging skills, and several enemies at once, need enemy fire, here at a 0% hit rate.
            IncludeIncoming = skill is not null || enemies is not null,
            // Several enemies: the player moves between them every second.
            EnemiesAtOnce = enemies,
            FocusSeconds = enemies is null ? null : 1,
            SkillUse = use is null ? ImmutableDictionary<string, SkillUseCondition>.Empty : ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", use),
            CaptureFirstFightEvents = true
        };
        return targets ? DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnEnemyHoldingTheKeyTakesTheFactorOnEveryLaterShot(bool targets)
    {
        // Against one enemy too strong to die, or the dummy: the first shot marks it, unraised, and each later one, within 5 s of the last,
        // takes ×1.1 of what it takes without the rows. The same seed draws the same shots.
        var marked = TakenShots(TakenFight(TakenPack(hugePools: true), targets));
        var plain = TakenShots(TakenFight(TakenPack(rows: false, hugePools: true), targets));
        Assert.True(marked.Length > 10, $"only {marked.Length} shots");
        Assert.Equal(plain.Length, marked.Length);
        Assert.Equal(plain[0], marked[0], 6);
        for (var i = 1; i < marked.Length; i++) { Assert.Equal(plain[i] * 1.1, marked[i], 6); }
        // The pack's modifiers on the key don't apply on top, and the user's setting doesn't either: the key is the fight's.
        Assert.Equal(marked, TakenShots(TakenFight(TakenPack(hugePools: true), targets, setting: "true")), new ToleranceComparer(1e-6));
    }

    [Fact]
    public void TheMarkIsEachEnemysOwn()
    {
        // Enemies that die: each new one's first shot is unraised, as nothing marks it before it's hit, and its next ones are raised.
        var result = TakenFight(TakenPack());
        var plain = TakenShots(TakenFight(TakenPack(rows: false, hugePools: true)))[0];
        var events = result.FirstFightEvents.OrderBy(e => e.Time).ToArray();
        var arrivals = 0;
        for (var i = 0; i < events.Length; i++)
        {
            if (events[i].Kind != DummyEventKind.TargetArrived) { continue; }
            var shots = events.Skip(i + 1).TakeWhile(e => e.Kind != DummyEventKind.Kill).Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage).ToArray();
            if (shots.Length < 3) { continue; }
            arrivals++;
            Assert.Equal(plain, shots[0], 6);
            Assert.Equal(plain * 1.1, shots[1], 6);
        }
        Assert.True(arrivals > 1, $"only {arrivals} enemies checked");
    }

    [Fact]
    public void TwoEnemiesHoldTheirOwnMarks()
    {
        // Two enemies at once, the player moving between them each second: each one's first shot is unraised, and a return to the other
        // within 5 s finds its mark there. A key held for the player would leave only the very first shot unraised.
        var marked = TakenShots(TakenFight(TakenPack(hugePools: true), enemies: 2, duration: 8));
        var plain = TakenShots(TakenFight(TakenPack(rows: false, hugePools: true), enemies: 2, duration: 8));
        Assert.Equal(plain.Length, marked.Length);
        var unraised = Enumerable.Range(0, marked.Length).Count(i => Math.Abs(marked[i] - plain[i]) <= 1e-6 * plain[i]);
        Assert.Equal(2, unraised);
        Assert.All(Enumerable.Range(0, marked.Length).Where(i => Math.Abs(marked[i] - plain[i]) > 1e-6 * plain[i]),
            i => Assert.Equal(plain[i] * 1.1, marked[i], 6));
    }

    [Fact]
    public void EveryPelletOfTheMarkingShotIsUnraised()
    {
        // A shotgun: its pellets' gains come after the whole shot, so the first shot is unraised and the next is raised.
        var marked = TakenShots(TakenFight(TakenPack(hugePools: true), weapon: "primary_weapon_acs_12"));
        var plain = TakenShots(TakenFight(TakenPack(rows: false, hugePools: true), weapon: "primary_weapon_acs_12"));
        Assert.Equal(plain[0], marked[0], 6);
        Assert.Equal(plain[1] * 1.1, marked[1], 6);
    }

    [Fact]
    public void ASkillUseCantWaitOnAFactorsKey()
    {
        // The key is off in the player's state, so a skill waiting for it would never be used.
        var error = Assert.Throws<SimulationException>(() => TakenFight(TakenPack(), skill: "skill_assault_turret",
            use: new() { When = SkillUseCondition.KeyOn, Key = TakenKey }));
        Assert.Equal("skill-use-unsupported", error.Code);
    }

    [Fact]
    public void TheMarkRunsOutAfterItsTime()
    {
        // A mark of 0.1 s is gone by the next shot, so no shot is raised.
        var shots = TakenShots(TakenFight(TakenPack(hugePools: true, duration: 0.1)));
        var plain = TakenShots(TakenFight(TakenPack(rows: false, hugePools: true)));
        Assert.Equal(plain, shots, new ToleranceComparer(1e-6));
    }

    [Fact]
    public void SkillDamageOnAMarkedEnemyTakesTheFactor()
    {
        // An Assault Turret's damage after the first shot lands on the marked enemy: ×1.1 of the same impact without the rows.
        static double[] Skill(DummyFightResult result, double after) =>
            [.. result.FirstFightEvents.Where(e => e.Kind is DummyEventKind.SkillImpact or DummyEventKind.SkillTick && e.Time > after).OrderBy(e => e.Time).Select(e => e.Damage)];
        var marked = TakenFight(TakenPack(hugePools: true), skill: "skill_assault_turret");
        var plain = TakenFight(TakenPack(rows: false, hugePools: true), skill: "skill_assault_turret");
        var first = marked.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Min(e => e.Time);
        var (raised, unraised) = (Skill(marked, first + 0.001), Skill(plain, first + 0.001));
        Assert.True(raised.Length > 3, $"only {raised.Length} skill hits");
        Assert.Equal(unraised.Length, raised.Length);
        for (var i = 0; i < raised.Length; i++) { Assert.Equal(unraised[i] * 1.1, raised[i], 6); }
    }

    [Fact]
    public void StatusTicksOnAMarkedEnemyTakeTheFactor()
    {
        // Trauma's bleed from a body hit: its ticks land on the marked enemy, ×1.1 of the same tick without the rows.
        static double[] Ticks(DummyFightResult result) =>
            [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.BleedTick).OrderBy(e => e.Time).Select(e => e.Damage)];
        var raised = Ticks(TakenFight(TakenPack(hugePools: true), trauma: true));
        var unraised = Ticks(TakenFight(TakenPack(rows: false, hugePools: true), trauma: true));
        Assert.True(raised.Length > 3, $"only {raised.Length} ticks");
        Assert.Equal(unraised.Length, raised.Length);
        for (var i = 0; i < raised.Length; i++) { Assert.Equal(unraised[i] * 1.1, raised[i], 6); }
    }

    [Fact]
    public void FightsThatDontDriveTheKeyReadTheSetting()
    {
        // Without talent triggers the rows step aside: the setting stands through the pack's own modifiers.
        var set = TakenShots(TakenFight(TakenPack(hugePools: true), setting: "true", driven: false));
        var unset = TakenShots(TakenFight(TakenPack(hugePools: true), driven: false));
        Assert.Equal(unset.Length, set.Length);
        for (var i = 0; i < set.Length; i++) { Assert.Equal(unset[i] * 1.1, set[i], 6); }
    }
}
