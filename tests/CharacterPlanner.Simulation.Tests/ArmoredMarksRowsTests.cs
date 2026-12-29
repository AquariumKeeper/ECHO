using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Sledgehammer's and Mosquito Song's marks as multipliers, and Bond's other wearers: the committed rows, on ShadeTech's figures (ARMORED_MARKS_HANDOFF.md).</summary>
public sealed class ArmoredMarksRowsTests : FightTests
{
    private const string Song = "weapon_talent_mosquito_song", SongKey = "mosquito_song_active", Sledgehammer = "weapon_talent_sledgehammer", PerfectSledgehammer = "weapon_talent_perfect_sledgehammer";

    // The committed pack as before these rows: the marks add to Damage to Armor, Mosquito Song's only with the pistol in hand and through a kill.
    private static readonly Lazy<CompiledPackExpressions> Before = new(() =>
    {
        var pack = CommittedPack().Pack;
        StatModifier Added(TalentDefinition talent, double value) => talent.Modifiers.First(modifier => modifier.Stat == "damage_to_armor") with { Op = ModifierOps.Flat, Value = new(value) };
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Talents = [.. pack.Talents.Select(talent => talent.ID switch
            {
                Song => talent with { Modifiers = [Added(talent, 0.25)] },
                Sledgehammer => talent with { Modifiers = [Added(talent, 0.15)] },
                PerfectSledgehammer => talent with { Modifiers = [Added(talent, 0.2)] },
                _ => talent
            })],
            // The marks' own factors on armor, and Sledgehammer's mark not renewed, came later (R289).
            Simulation = pack.Simulation with
            {
                TakenFactors = [.. pack.Simulation.TakenFactors.Where(row => !row.ArmorOnly)],
                Triggers = [.. pack.Simulation.Triggers.Select(row => row.Key == SongKey ? row with { ResetOn = "" } : row.Key == "sledgehammer_target_marked" ? row with { NoRenew = false } : row)]
            }
        }).Compiled);
    });

    private static BuildSnapshot Build(bool gloves = false)
    {
        var build = R266M4Bare().WithEquipment("sidearm", "sidearm_mosquito").WithTalentSelection("sidearm", "talent", Song).WithAttributeRoll("sidearm", "core_1", new AttributeRoll("pistol_damage_weapon_core", 0.15))
            .WithModSelection("sidearm", "magazine", "weapon_mod_magazine_mosquito_magazine").WithModSelection("sidearm", "muzzle", "weapon_mod_muzzle_mosquito_muzzle");
        return gloves ? build.WithEquipment("gloves", "gloves_contractor_s_gloves").WithAttributeRoll("gloves", "minor_1", new AttributeRoll("damage_to_armor_contractors_gloves", 0.08)) : build;
    }

    private static DummyFightResult Fight(CompiledPackExpressions pack, BuildSnapshot build, string first, string second, string target, string difficulty, string? grenade = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.SetItem("weapon_slot", first).Add("enemy_target", target).Add("enemy_difficulty", difficulty),
            new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 100,
                Seed = 1,
                DriveSimpleBuffs = true,
                Distance = 15,
                Rotation = second.Length > 0 ? new(second) : null,
                Grenade = grenade
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("primary_weapon", "sidearm", false, "4", "1", 273_984, 269_290)]
    [InlineData("primary_weapon", "sidearm", false, "4", "4", 312_192, 316_212)]
    [InlineData("primary_weapon", "sidearm", false, "6", "4", 327_332, 348_189)]
    [InlineData("sidearm", "primary_weapon", false, "6", "4", 337_891, 361_127)]
    [InlineData("sidearm", "", false, "4", "1", 345_413, 334_275)]
    [InlineData("sidearm", "", false, "4", "4", 410_101, 405_390)]
    [InlineData("sidearm", "", true, "4", "1", 358_224, 342_545)]
    [InlineData("sidearm", "", true, "6", "4", 465_625, 469_328)]
    public void MosquitoSongsMarkIsTheEnemysAsShadeTechFound(string first, string second, bool gloves, string target, string difficulty, double before, double now)
    {
        double Total(CompiledPackExpressions pack) => Math.Round(Fight(pack, Build(gloves), first, second, target, difficulty).TotalDps!.Mean);
        Assert.Equal((before, now), (Total(Before.Value), Total(CommittedPack())));
    }

    [Fact]
    public void ItsUptimeFallsWithEachKill()
    {
        double Share(CompiledPackExpressions pack) => Math.Round(Fight(pack, Build(), "sidearm", "", "4", "1").TimedTriggerUptime[SongKey].Fraction, 2);
        Assert.Equal((0.99, 0.82), (Share(Before.Value), Share(CommittedPack())));
    }

    [Theory]
    [InlineData("sidearm", SongKey, "", 0.33, 0.35)]
    // With another weapon in hand the setting counts for nothing again since R289: the enemy's mark is a factor in fights, not the build's.
    [InlineData("primary_weapon", SongKey, "", 0.08, 0.08)]
    [InlineData("primary_weapon", "sledgehammer_target_marked", Sledgehammer, 0.23, 0.242)]
    public void AMarkMultipliesDamageToArmor(string hand, string key, string talent, double before, double now)
    {
        var build = Build(gloves: true);
        if (talent.Length > 0) { build = build.WithTalentSelection("primary_weapon", "talent", talent); }
        double Armor(CompiledPackExpressions pack) => BuildResolver.Resolve(pack, build, Context.SetItem("weapon_slot", hand).Add(key, "true")).Calculation.Stats["damage_to_armor"];
        Assert.Equal(before, Armor(Before.Value), 1e-9);
        Assert.Equal(now, Armor(CommittedPack()), 1e-9);
    }

    [Fact]
    public void SledgehammersMarkBarelyMovesAFight()
    {
        var build = Build(gloves: true).WithTalentSelection("primary_weapon", "talent", Sledgehammer);
        double Total(CompiledPackExpressions pack) => Math.Round(Fight(pack, build, "primary_weapon", "", "4", "4", "grenade_concussion").TotalDps!.Mean);
        Assert.Equal((369_508, 369_517), (Total(Before.Value), Total(CommittedPack())));
    }

    [Theory]
    [InlineData("ally", "0", 0.3, 0.15, 0.02)]
    [InlineData("ally", "1", 0.3, 0.15, 0.02)]
    [InlineData("ally", "2", 0.6, 0.3, 0.04)]
    [InlineData("ally", "3", 0.9, 0.45, 0.06)]
    [InlineData("", "3", 0, 0, 0)]
    public void BondGrowsWithTheOthersWhoWearIt(string near, string wearers, double critDamage, double efficiency, double regeneration)
    {
        var build = R266M4Bare().WithEquipment("chest", "chest_beacon").WithTalentSelection("chest", "talent", "gear_talent_bond");
        double[] Read(string proximity)
        {
            var stats = BuildResolver.Resolve(CommittedPack(), build, (proximity.Length > 0 ? Context.Add("bond_proximity_buff", proximity) : Context).Add("bond_wearers_nearby", wearers)).Calculation.Stats;
            return [stats["critical_hit_damage"], stats["skill_efficiency"], stats["armor_regeneration_percent"]];
        }
        var (on, off) = (Read(near), Read(""));
        foreach (var (want, got) in new[] { critDamage, efficiency, regeneration }.Zip(on.Zip(off, (with, without) => with - without))) { Assert.Equal(want, got, 1e-9); }
    }
}
