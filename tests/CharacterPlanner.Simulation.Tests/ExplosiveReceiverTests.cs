using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// A receiverFactor on grenades, skills' explosions and a blast landing on its own enemy: half of explosive damage on Hunters, on the committed rows (R288).
/// </summary>
public sealed class ExplosiveReceiverTests : FightTests
{
    private const string Factor = "enemy_target_explosive_damage_factor";
    private static readonly string[] Explosive = ["concussion_grenade_damage", "fragmentation_grenade_damage", "cluster_grenade_damage", "explosive_delivery_damage",
        "regicide_blast_damage", "binary_trigger_explosion_damage"];

    private static CompiledPackExpressions Compile(GamePack pack)
    {
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    // The committed rows that explode, each with this factor (none: hitting everyone in full).
    private static GamePack With(string factor)
    {
        var pack = CommittedPack().Pack;
        return pack with
        {
            Simulation = pack.Simulation with
            {
                Grenades = [.. pack.Simulation.Grenades.Select(row => Explosive.Contains(row.Damage) ? row with { ReceiverFactor = factor } : row)],
                SkillExplosions = [.. pack.Simulation.SkillExplosions.Select(row => row with { ReceiverFactor = factor })],
                Blasts = [.. pack.Simulation.Blasts.Select(row => Explosive.Contains(row.Amount) ? row with { ReceiverFactor = factor } : row)]
            }
        };
    }

    private static readonly Lazy<CompiledPackExpressions> Full = new(() => Compile(With(""))), Factored = new(() => CommittedPack()), Halved = new(() =>
    {
        // The same half taken off every enemy, in the amounts themselves.
        var pack = With("");
        return Compile(pack with { Stats = [.. pack.Stats.Select(stat => Explosive.Contains(stat.ID) ? stat with { Formula = $"0.5 * ({stat.Formula})" } : stat)] });
    });

    private static BuildSnapshot Build(string which)
    {
        static BuildSnapshot Wearing(string item, string slot, string talent, string skill = "")
        {
            var build = R266M4Bare().WithEquipment(slot, item);
            if (talent.Length > 0) { build = build.WithTalentSelection(slot, "talent", talent); }
            return skill.Length > 0 ? build.WithActiveSkillSelection("skill_slot_1", skill) : build;
        }
        return which switch
        {
            "hoarder" => Wearing("chest_collector", "chest", "gear_talent_hoarder").WithAttributeRoll("chest", "core_1", new AttributeRoll("weapon_damage_gear_core", 0.15))
                .WithAttributeRoll("chest", "minor_1", new AttributeRoll("critical_hit_chance_gear_minor", 0.06)).WithAttributeRoll("chest", "minor_2", new AttributeRoll("critical_hit_damage_gear_minor", 0.12)),
            "fireworks" => Wearing("backpack_festive_delivery", "backpack", "gear_talent_fireworks_show"),
            "delivery" => Wearing("chest_n_5_11_tactical_chest", "chest", "gear_talent_explosive_delivery", "skill_assault_turret"),
            "perfect_delivery" => Wearing("chest_combustor", "chest", "gear_talent_perfect_explosive_delivery", "skill_assault_turret"),
            "regicide" => R227Build("sidearm_regulus"),
            "binary" => R227Build("primary_weapon_merciless"),
            _ => R266M4Bare()
        };
    }

    private static ImmutableDictionary<string, string> Assumptions(string which, string target) => Context.Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0")
        .SetItem("weapon_slot", which == "regicide" ? "sidearm" : "primary_weapon");

    private static DummyFightResult Fight(CompiledPackExpressions pack, string which, string grenade, string target = "6", int iterations = 20, ulong seed = 1) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, Build(which), Assumptions(which, target),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = seed,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = Build(which).ActiveSkillSelections.Count > 0,
                EnemiesAtOnce = 3,
                EnemySpacing = 4,
                Grenade = grenade.Length == 0 ? null : grenade,
                GrenadeUse = grenade.Length == 0 ? null : new() { When = SkillUseCondition.Ready }
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void TheCommittedPackCarriesR288sRows()
    {
        var rows = CommittedPack().Pack.Simulation;
        Assert.Equal(["grenade_cluster", "grenade_concussion", "grenade_fragmentation"], rows.Grenades.Where(row => row.ReceiverFactor == Factor).Select(row => row.Id).Order(StringComparer.Ordinal));
        // The Incendiary Grenade has fire's factor instead (FireDamageRowsTests).
        Assert.All(rows.Grenades, row => Assert.True(row.ReceiverFactor is "" or Factor || (row.Id, row.ReceiverFactor) == ("grenade_incendiary", "enemy_target_fire_damage_factor")));
        Assert.Equal(2, rows.SkillExplosions.Length);
        Assert.All(rows.SkillExplosions, row => Assert.Equal(Factor, row.ReceiverFactor));
        Assert.Equal(["weapon_talent_binary_trigger", "weapon_talent_regicide"], rows.Blasts.Where(row => row.ReceiverFactor == Factor).Select(row => row.Talent).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("none", "grenade_concussion")]
    [InlineData("none", "grenade_fragmentation")]
    [InlineData("none", "grenade_cluster")]
    [InlineData("hoarder", "grenade_concussion")]
    [InlineData("fireworks", "grenade_concussion")]
    [InlineData("delivery", "")]
    [InlineData("perfect_delivery", "")]
    [InlineData("regicide", "")]
    [InlineData("binary", "")]
    public void HuntersTakeHalfOfEveryExplosionAndOthersAllOfIt(string which, string grenade)
    {
        double Total(CompiledPackExpressions pack, string target) => Fight(pack, which, grenade, target, 20).TotalDps!.Mean;
        var (full, factored) = (Total(Full.Value, "6"), Total(Factored.Value, "6"));
        Assert.True(factored < full);
        Assert.Equal(Total(Halved.Value, "6"), factored, 6);
        Assert.Equal(Total(Full.Value, "5"), Total(Factored.Value, "5"));
    }

    [Fact]
    public void EachEnemyInABurstTakesItsOwn()
    {
        // The first burst on three enemies 1 m apart, elites (5) and Hunters (6) in turn, none dying: what each takes of what it would.
        double[] First(CompiledPackExpressions pack, int[] sequence)
        {
            var fight = DummyWeaponSimulator.RunAgainstTargets(pack, Build("none"), Assumptions("none", "6").SetItem("enemy_difficulty", "6").SetItem("practical_hit_rate", "0"),
                new()
                {
                    Duration = 10,
                    Mode = SimulationMode.Random,
                    Iterations = 1,
                    Seed = 1,
                    DriveSimpleBuffs = true,
                    IncludeIncoming = true,
                    EnemiesAtOnce = 3,
                    EnemySpacing = 1,
                    TargetSequence = [.. sequence],
                    Grenade = "grenade_concussion",
                    CaptureFirstFightEvents = true
                }, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(0, fight.Kills);
            return [.. GrenadeHits(fight).Take(3)];
        }
        double[] Shares(params int[] sequence) => [.. First(Factored.Value, sequence).Zip(First(Full.Value, sequence), (taken, full) => Math.Round(taken / full, 6))];
        Assert.Equal([1, 0.5, 1], Shares(5, 6));
        Assert.Equal([0.5, 1, 0.5], Shares(6, 5));
    }

    [Theory]
    [InlineData("none", "grenade_concussion")]
    [InlineData("none", "grenade_cluster")]
    [InlineData("delivery", "")]
    [InlineData("binary", "")]
    public void OneEnemyAtATimeTakesItToo(string which, string grenade)
    {
        double Total(CompiledPackExpressions pack) => DummyWeaponSimulator.RunAgainstTargets(pack, Build(which), Assumptions(which, "6"),
            new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 10,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = Build(which).ActiveSkillSelections.Count > 0,
                Grenade = grenade.Length == 0 ? null : grenade
            }, cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean;
        Assert.True(Total(Factored.Value) < Total(Full.Value));
        Assert.Equal(Total(Halved.Value), Total(Factored.Value), 6);
    }

    [Theory]
    // STICKY_BLAST_HANDOFF.md, which halved the amounts: the mean of seeds 1 and 2, 100 fights each, on Hunters (6) and Rogue Agents (11).
    // Regicide's are the planner's since the Regulus reloads in 2.54 s, not 2.78 s (weapon-bases.candidate.1); the handoff's were 376,123, 362,903, 365,496 and 355,782.
    [InlineData("hoarder", "grenade_concussion", 648_560, 491_984, 640_736, 473_807)]
    [InlineData("fireworks", "grenade_concussion", 400_511, 349_554, 395_547, 345_649)]
    [InlineData("perfect_delivery", "", 504_584, 446_770, 503_444, 444_083)]
    [InlineData("binary", "", 724_657, 647_376, 743_515, 668_211)]
    [InlineData("none", "grenade_concussion", 330_982, 313_716, 327_892, 310_275)]
    [InlineData("regicide", "", 391_405, 377_861, 381_022, 370_707)]
    [InlineData("none", "grenade_fragmentation", 323_247, 315_191, 318_576, 310_625)]
    [InlineData("none", "grenade_cluster", 312_275, 307_358, 304_445, 299_574)]
    [InlineData("delivery", "", 391_920, 389_496, 385_290, 382_740)]
    public void TheFactorGivesShadeTechsFigures(string which, string grenade, double hunters, double hunted, double rogues, double halvedRogues)
    {
        double Mean(CompiledPackExpressions pack, string target) =>
            (Fight(pack, which, grenade, target, 100, 1).TotalDps!.Mean + Fight(pack, which, grenade, target, 100, 2).TotalDps!.Mean) / 2;
        Assert.Equal(hunters, Mean(Full.Value, "6"), 0.51);
        Assert.Equal(hunted, Mean(Factored.Value, "6"), 0.51);
        Assert.Equal(rogues, Mean(Full.Value, "11"), 0.51);
        Assert.Equal(halvedRogues, Mean(Factored.Value, "11"), 0.51);
    }

    [Fact]
    public void ADummyIsNoHunterButTakesAFactorThatHoldsForAll()
    {
        double Grenades(CompiledPackExpressions pack, string target) => DummyWeaponSimulator.Run(pack, Build("none"), Context.Add("enemy_target", target),
            new() { Duration = 20, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, Grenade = "grenade_concussion" }, cancellationToken: TestContext.Current.CancellationToken).GrenadeDps!.Mean;
        Assert.True(Grenades(Full.Value, "6") > 0);
        Assert.Equal(Grenades(Full.Value, "6"), Grenades(Factored.Value, "6"));
        var quarter = With("test_quarter");
        Assert.Equal(Grenades(Full.Value, "6") / 4,
            Grenades(Compile(quarter with { Stats = [.. quarter.Stats, new() { ID = "test_quarter", Name = "Quarter", Formula = "0.25" }] }), "6"), 6);
    }

    [Fact]
    public void ItValidatesAndRoundTrips()
    {
        var read = Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(With(Factor))).Pack).Simulation;
        Assert.Equal(3, read.Grenades.Count(row => row.ReceiverFactor == Factor));
        Assert.All(read.SkillExplosions, row => Assert.Equal(Factor, row.ReceiverFactor));
        Assert.Equal(2, read.Blasts.Count(row => row.ReceiverFactor == Factor));
        var unknown = PackValidator.Validate(With("nowhere")).Diagnostics;
        foreach (var path in new[] { "simulation.grenades[0].receiverFactor", "simulation.skillExplosions[0].receiverFactor" })
        { Assert.Contains(unknown, diagnostic => diagnostic.Code == "unknown-stat" && diagnostic.Path == path); }
        // A grenade with no damage has nothing to multiply.
        var pack = CommittedPack().Pack;
        var bare = pack with { Simulation = pack.Simulation with { Grenades = [.. pack.Simulation.Grenades.Select(row => row.Damage.Length == 0 ? row with { ReceiverFactor = Factor } : row)] } };
        Assert.Contains(PackValidator.Validate(bare).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-grenade" && diagnostic.Path.EndsWith(".damage", StringComparison.Ordinal));
    }
}
