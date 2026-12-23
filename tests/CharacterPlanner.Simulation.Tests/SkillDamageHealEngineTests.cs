using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0068: the heals from skill damage waiting to land, and when an agent's damage starts to heal (<c>simulation.skillDamageHeals</c>).</summary>
public sealed class SkillDamageHealStateTests
{
    private static SkillDamageHealState State(double delay = 2, params string[] except) =>
        new([new SimSkillDamageHeal { Augment = "anomaly", Share = "share", Except = [.. except], Agents = ["turret"], AgentDelay = delay }]);

    [Fact]
    public void AHealLandsAHairAfterItsDamage()
    {
        var state = State();
        Assert.Equal(double.PositiveInfinity, state.Due);
        state.Add(5, 1);
        state.Add(0, 1.5);
        state.Add(3, 2);
        Assert.InRange(state.Due, 1, 1 + 1e-6);
        Assert.Equal(0, state.Take(1));
        Assert.Equal(5, state.Take(state.Due));
        Assert.Equal(3, state.Take(state.Due));
        Assert.Equal(double.PositiveInfinity, state.Due);
    }

    [Fact]
    public void ASkillLeftOutHealsNothingAndAnotherHealsAll()
    {
        var state = State(2, "oxidizer");
        Assert.Equal(0, state.Counted(0, "oxidizer", 1, 1, 1));
        Assert.Equal(1, state.Counted(0, "sticky", 0, 0, 0));
        Assert.Equal(1, state.Counted(0, "sticky", 0, 0, 3));
    }

    [Fact]
    public void AnAgentHealsFromItsDelayAfterAUse()
    {
        var state = State();
        state.Used(1);
        // Out at 1 s, it heals from 3 s: none of an impact before, all at or after, and half of a stretch from 2 s to 4 s.
        Assert.Equal(0, state.Counted(0, "turret", 1, 2.9, 2.9));
        Assert.Equal(1, state.Counted(0, "turret", 1, 3, 3));
        Assert.Equal(0.5, state.Counted(0, "turret", 1, 2, 4), 9);
        // Another use while it's out changes nothing.
        state.Used(5);
        Assert.Equal(1, state.Counted(0, "turret", 1, 5, 6));
        // Out again at 10 s, after the other skill's use at 9 s: that use reaches it from 11 s, before its own would at 12 s.
        state.Used(9);
        state.Used(10);
        Assert.Equal(0, state.Counted(0, "turret", 10, 10, 10.9));
        Assert.Equal(1, state.Counted(0, "turret", 10, 11, 11));
        // The agent out since 1 s, still dealing damage, still heals.
        Assert.Equal(1, state.Counted(0, "turret", 1, 10, 10.5));
        // A use more than the delay before it came out doesn't reach it.
        var late = State();
        late.Used(0);
        late.Used(2.5);
        Assert.Equal(0, late.Counted(0, "turret", 2.5, 4, 4));
        Assert.Equal(1, late.Counted(0, "turret", 2.5, 4.5, 4.5));
    }
}

public sealed class SkillDamageHealEngineTests : FightTests
{
    // The committed pack with a heal row on a test stat for a fixed share, or the augment's own, and the agents given.
    private static CompiledPackExpressions HealPack(string share, string shareStat = "test_heal_share", double delay = 0, params string[] agents)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Stats = [.. pack.Stats, new() { ID = "test_heal_share", Name = "Test heal share", Formula = share }],
            Simulation = pack.Simulation with
            {
                SkillDamageHeals = [new() { Augment = "augment_anomaly", Share = shareStat, Except = ["skill_oxidizer_chem_launcher"], Agents = [.. agents], AgentDelay = delay }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, d => d.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult HealFight(CompiledPackExpressions pack, BuildSnapshot build, string hits = "20", bool driven = true, bool skills = true) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("practical_hit_rate", "100")
            .Add("practical_headshot_share", "0").Add("enemy_hit_rate", hits).SetItem("prototype_activity", "0"),
            new() { Duration = 30, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = driven, IncludeSkills = skills, IncludeIncoming = skills, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);

    private static BuildSnapshot HealBuild(string skill) => R227Build("primary_weapon_m16a2").WithActiveSkillSelection("skill_slot_1", skill);

    private static double Healed(DummyFightResult result) =>
        result.FirstFightEvents.Where(e => e.Kind is DummyEventKind.ArmorRepaired or DummyEventKind.HealthRepaired).Sum(e => e.Damage);

    private static DummyEvent[] SkillHits(DummyFightResult result) =>
        [.. result.FirstFightEvents.Where(e => e.Kind is DummyEventKind.SkillTick or DummyEventKind.SkillImpact or DummyEventKind.SkillAreaHit && e.Damage > 0)];

    [Fact]
    public void ASkillsHitHealsItsShareAtOnceArmorFirst()
    {
        // An Assault Turret under fire: each stretch of its damage heals a tenth of what it dealt a hair later, up to what's missing; nothing else
        // heals this build.
        var build = HealBuild("skill_assault_turret");
        Assert.Equal(0, Healed(HealFight(HealPack("0"), build)));
        var result = HealFight(HealPack("0.1"), build);
        var hits = SkillHits(result);
        Assert.NotEmpty(hits);
        var exact = 0;
        // Continuous damage's times are sums of tenths, so stretches ending together can differ by a hair.
        foreach (var hit in hits.GroupBy(e => Math.Round(e.Time, 6)))
        {
            var healed = result.FirstFightEvents.Where(e => e.Kind is DummyEventKind.ArmorRepaired or DummyEventKind.HealthRepaired && Math.Abs(e.Time - hit.Key) < 1e-6).Sum(e => e.Damage);
            Assert.True(healed <= 0.1 * hit.Sum(e => e.Damage) + 1e-6, $"{hit.Key}: {healed}");
            exact += Math.Abs(healed - 0.1 * hit.Sum(e => e.Damage)) < 1e-6 && healed > 0 ? 1 : 0;
        }
        // Wherever there's room, the heal is the whole share.
        Assert.True(exact > 20, $"{exact}");
        // As an agent's that heals from 10 s, after enemy fire has broken armor and taken health, a thousand times the damage fills armor and
        // heals health with the rest, at the same moment.
        var big = HealFight(HealPack("1000", delay: 10, agents: "skill_assault_turret"), build);
        Assert.Contains(big.FirstFightEvents, e => e.Kind == DummyEventKind.ArmorBreak && e.Time < 10);
        Assert.Contains(big.FirstFightEvents, e => e.Kind == DummyEventKind.HealthRepaired &&
            big.FirstFightEvents.Any(other => other.Kind == DummyEventKind.ArmorRepaired && other.Time == e.Time));
    }

    [Fact]
    public void AnAgentsDamageHealsFromItsDelayAfterAUse()
    {
        // An Assault Turret out at the start: as an agent with a 2 s delay, its first 2 s heal nothing; without, they do.
        var build = HealBuild("skill_assault_turret");
        var agent = HealFight(HealPack("0.1", delay: 2, agents: "skill_assault_turret"), build);
        var plain = HealFight(HealPack("0.1"), build);
        // Its first stretch of damage ends a tenth of a second after the use, at the fight's start.
        Assert.Equal(0.1, SkillHits(agent).Min(e => e.Time), 9);
        static double FirstHeal(DummyFightResult result) => result.FirstFightEvents.Where(e => e.Kind is DummyEventKind.ArmorRepaired or DummyEventKind.HealthRepaired).Min(e => e.Time);
        Assert.True(FirstHeal(plain) < 2, $"{FirstHeal(plain)}");
        // The stretch across 2 s heals its part after it, as it ends.
        Assert.InRange(FirstHeal(agent), 2, 2.2);
        Assert.True(Healed(agent) < Healed(plain));
    }

    [Fact]
    public void StatusTicksASkillLeftOutAndOtherFightsHealNothing()
    {
        // The Incinerator deals its damage as a burn's ticks in fights, and the Oxidizer is left out.
        Assert.Equal(0, Healed(HealFight(HealPack("0.5"), HealBuild("skill_incinerator_turret"))));
        Assert.Equal(0, Healed(HealFight(HealPack("0.5"), HealBuild("skill_oxidizer_chem_launcher"))));
        // Without talent triggers, nothing heals.
        Assert.Equal(0, Healed(HealFight(HealPack("0.5"), HealBuild("skill_explosive_sticky_bomb"), driven: false)));
    }

    [Fact]
    public void AnomalyIsPlayedOnlyWhereItCanHeal()
    {
        var pack = HealPack("0", "augment_anomaly", 2, "skill_assault_turret");
        var build = Augmented(pack.Pack, "primary_weapon_acr", ("mask", "augment_anomaly")).WithActiveSkillSelection("skill_slot_1", "skill_assault_turret");
        static bool Silent(DummyFightResult result) => result.Limitations.Any(note => note.StartsWith("These Prototype augments do nothing in fights", StringComparison.Ordinal) &&
            note.Contains("Anomaly", StringComparison.Ordinal));
        static bool Described(DummyFightResult result) => result.Limitations.Any(note => note.StartsWith("The Anomaly augment heals the player at once", StringComparison.Ordinal) &&
            note.Contains("Oxidizer", StringComparison.Ordinal) && note.Contains("Assault Turret", StringComparison.Ordinal));
        var played = HealFight(pack, build);
        Assert.False(Silent(played));
        Assert.True(Described(played));
        Assert.True(Healed(played) > 0);
        // Without talent triggers, without skills under enemy fire, or without the row, it does nothing, and the fight says so.
        Assert.True(Silent(HealFight(pack, build, driven: false)));
        Assert.True(Silent(HealFight(pack, build, skills: false)));
        var committed = CommittedPack().Pack;
        var rowless = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(committed with
        { Simulation = committed.Simulation with { SkillDamageHeals = [] } }).Compiled);
        Assert.True(Silent(HealFight(rowless, build)));
        Assert.False(Described(HealFight(rowless, build)));
    }

    [Fact]
    public void SkillDamageHealRowsValidateAndRoundTrip()
    {
        var pack = HealPack("0.1", delay: 2, agents: "skill_assault_turret").Pack;
        var loaded = PackValidator.Load(PackWriter.Write(pack));
        var row = pack.Simulation.SkillDamageHeals[0];
        var read = Assert.Single(loaded.Compiled!.Pack.Simulation.SkillDamageHeals);
        Assert.Equal((row.Augment, row.Share, row.AgentDelay), (read.Augment, read.Share, read.AgentDelay));
        Assert.Equal(row.Except, read.Except);
        Assert.Equal(row.Agents, read.Agents);
        string[] Errors(params SimSkillDamageHeal[] rows) => [.. PackValidator.Validate(pack with { Simulation = pack.Simulation with { SkillDamageHeals = [.. rows] } }).Diagnostics
            .Where(d => d.Severity == "error").Select(d => d.Path)];
        Assert.Empty(Errors(row with { Except = [], Agents = [], AgentDelay = 0 }));
        Assert.Equal(["simulation.skillDamageHeals[0].augment"], Errors(row with { Augment = "augment_nothing" }));
        Assert.Equal(["simulation.skillDamageHeals[1].augment"], Errors(row, row));
        Assert.Equal(["simulation.skillDamageHeals[0].share"], Errors(row with { Share = "" }));
        Assert.Equal(["simulation.skillDamageHeals[0].except[0]"], Errors(row with { Except = ["nothing"] }));
        Assert.Equal(["simulation.skillDamageHeals[0].agents[1]"], Errors(row with { Agents = ["skill_assault_turret", "skill_assault_turret"] }));
        Assert.Equal(["simulation.skillDamageHeals[0].agents[0]"], Errors(row with { Except = ["skill_assault_turret"] }));
        Assert.Equal(["simulation.skillDamageHeals[0].agentDelay"], Errors(row with { AgentDelay = 61 }));
        Assert.Equal(["simulation.skillDamageHeals[0].agentDelay"], Errors(row with { AgentDelay = double.NaN }));
        Assert.Equal(["simulation.skillDamageHeals[0].agentDelay"], Errors(row with { Agents = [] }));
    }
}
