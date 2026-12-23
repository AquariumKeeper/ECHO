using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static readonly string[] SixCoreSlots = ["mask", "chest", "backpack", "gloves", "holster", "knees"];

    private protected static BuildSnapshot R242Build(string chest, string talent, bool cores, string skill = "skill_assault_turret")
    {
        var build = R227Build("primary_weapon_acr", chest).WithActiveSkillSelection("skill_slot_1", skill);
        if (talent.Length > 0) { build = build.WithTalentSelection("chest", "talent", talent); }
        return cores ? SixCoreSlots.Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1))) : build;
    }

    private protected static BuildSnapshot R242Build(string which, bool cores, string skill = "skill_assault_turret") => which switch
    {
        "none" => R242Build("chest_n_5_11_tactical_chest", "", cores, skill),
        "talent" => R242Build("chest_n_5_11_tactical_chest", "gear_talent_explosive_delivery", cores, skill),
        // "perfect": the Combustor, whose one talent is the Perfect. Without the rows (WithoutExplosions) it fights as on r238.
        _ => R242Build("chest_combustor", "", cores, skill),
    };

    private protected static DummyFightResult R242Fight(BuildSnapshot build, string hits = "3", int? enemies = null, double? spacing = null, double? distance = null, CompiledPackExpressions? pack = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack ?? CommittedPack(), build,
            Context.Add("enemy_target", "5").Add("enemy_difficulty", "1").Add("enemy_hit_rate", hits).Add("practical_hit_rate", "100").Add("practical_headshot_share", "0"),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeSkills = true,
                IncludeIncoming = true,
                EnemiesAtOnce = enemies,
                EnemySpacing = spacing,
                Distance = distance,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);
}

/// <summary>
/// ADR 0067's rows, from r242.candidate.1 (R242): Explosive Delivery's explosion 1.5 s after a thrown skill lands, and the Perfect's every 5 s
/// after while the skill's agent lives. The fights reproduce ShadeTech's figures (random mode, seed 1, 120 s, driven, with skills and enemy
/// fire, at Normal, against Elites, every shot of the player's hitting, no headshots), on the ACR and 5.11 Tactical's six pieces, the
/// Perfect on the Combustor's chest, with a Skill Tier core in all six for tier 6.
/// </summary>
public sealed class ExplosiveDeliveryRowsTests : FightTests
{
    private static CompiledPackExpressions WithoutExplosions()
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with { Simulation = pack.Simulation with { SkillExplosions = [] } }).Compiled);
    }

    private static (double Total, int Explosions, double Damage, double Kills) R242Explosions(DummyFightResult fight)
    {
        var blasts = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast).ToArray();
        return (Math.Round(fight.TotalDps!.Mean), blasts.Length, Math.Round(blasts.Sum(entry => entry.Damage)), fight.Kills);
    }

    [Fact]
    public void TheCommittedPackCarriesR242sRows()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal(["gear_talent_explosive_delivery", "gear_talent_perfect_explosive_delivery"], pack.Simulation.SkillExplosions.Select(row => row.Talent));
        foreach (var row in pack.Simulation.SkillExplosions)
        {
            Assert.Equal(("explosive_delivery_damage", 1.5, 5d, 1d, 0.5, 3d, 5d, 19), (row.Amount, row.Delay, row.Within, row.Full, row.Edge, row.Beyond, row.Lockout, row.Agents.Length));
            Assert.Equal(["skill_shock_trap", "skill_shrapnel_trap", "skill_repair_trap", "skill_corrosive_trap"], row.LockoutSkills);
            Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == row.Talent).Coverage!.Status);
        }
        Assert.Equal([0d, 5d], pack.Simulation.SkillExplosions.Select(row => row.Every));
    }

    [Theory]
    [InlineData("none", false, 495460, 0, 0, 16)]
    [InlineData("talent", false, 498624, 1, 351720, 16)]
    [InlineData("perfect", false, 546800, 20, 6557137, 18)]
    [InlineData("none", true, 575889, 0, 0, 19)]
    [InlineData("talent", true, 590614, 1, 1406880, 19)]
    [InlineData("perfect", true, 737122, 24, 19276914, 24)]
    public void ExplosiveDeliveryOneAtATimeReproducesShadeTechsFigures(string which, bool cores, double total, int explosions, double damage, double kills) =>
        Assert.Equal((total, explosions, damage, kills), R242Explosions(R242Fight(R242Build(which, cores))));

    [Fact]
    public void ThePerfectsRepeatsComeEvery5SecondsFromTheFirst()
    {
        var times = R242Fight(R242Build("perfect", cores: true)).FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast).Select(entry => Math.Round(entry.Time, 6));
        Assert.Equal(Enumerable.Range(0, 24).Select(index => 1.5 + 5 * index), times);
        // Without its rows the Combustor fights as r238's did: the chest, not the talent, gives the rest.
        Assert.Equal((575925d, 0, 0d, 19d), R242Explosions(R242Fight(R242Build("perfect", cores: true), "1", 3, 2, pack: WithoutExplosions())));
    }

    [Theory]
    [InlineData("none", 2, 358182, 0, 0, 11, 1)]
    [InlineData("talent", 2, 386585, 3, 3517199, 12, 1)]
    [InlineData("perfect", 2, 1095531, 63, 70415852, 36, 0)]
    [InlineData("none", 5, 358182, 0, 0, 11, 1)]
    [InlineData("talent", 5, 372601, 2, 2110320, 12, 1)]
    [InlineData("perfect", 5, 886887, 52, 42312331, 29, 0)]
    public void ExplosiveDeliveryThreeAtOnceReproducesShadeTechsFigures(string which, double spacing, double total, int explosions, double damage, double kills, double down)
    {
        var fight = R242Fight(R242Build(which, cores: true), "1", 3, spacing);
        Assert.Equal(((total, explosions, damage, kills), down), (R242Explosions(fight), fight.Incoming!.DownedFraction));
    }

    [Fact]
    public void ExplosiveDeliveryReachesItsNeighboursOnTheLine()
    {
        // At 2 m the neighbour takes 87.5% (100% to 1 m, falling to 50% at 5 m) and the one at 4 m 62.5%; at 5 m the neighbour takes 50% and the third is out of reach.
        double[] First(double spacing) => [.. R242Fight(R242Build("talent", cores: true), "1", 3, spacing).FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast)
            .Select(entry => Math.Round(entry.Damage))];
        Assert.Equal([1406880, 1231020, 879300], First(2));
        Assert.Equal([1406880, 703440], First(5));
    }

    [Theory]
    [InlineData("talent", 575889, 358182)]
    [InlineData("perfect", 575889, 575925)]
    public void NothingExplodesWithin3M(string which, double alone, double group)
    {
        // Each fight is r238's to the unit; the Perfect's repeats follow a first explosion, so it has none either.
        var one = R242Explosions(R242Fight(R242Build(which, cores: true), distance: 3));
        var three = R242Explosions(R242Fight(R242Build(which, cores: true), "1", 3, 5, 3));
        Assert.Equal((alone, 0, group, 0), (one.Total, one.Explosions, three.Total, three.Explosions));
    }

    [Theory]
    [InlineData("talent", 590614, 1, 1406880, 372601, 2, 2110320)]
    [InlineData("perfect", 737122, 24, 19276914, 886887, 52, 42312331)]
    public void At10MTheFightsAreTheSameAsWithNoDistance(string which, double alone, int aloneCount, double aloneDamage, double group, int groupCount, double groupDamage)
    {
        var one = R242Explosions(R242Fight(R242Build(which, cores: true), distance: 10));
        var three = R242Explosions(R242Fight(R242Build(which, cores: true), "1", 3, 5, 10));
        Assert.Equal((alone, aloneCount, aloneDamage, group, groupCount, groupDamage), (one.Total, one.Explosions, one.Damage, three.Total, three.Explosions, three.Damage));
    }

    [Theory]
    [InlineData("none")]
    [InlineData("talent")]
    [InlineData("perfect")]
    public void AStickyBombThrowsNoExplosion(string which) =>
        Assert.Equal((479501d, 0, 0d, 16d), R242Explosions(R242Fight(R242Build(which, cores: true, "skill_explosive_sticky_bomb"))));
}
