using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Mosquito Song's and Sledgehammer's marks on all damage to an enemy's armor: the committed rows, on ShadeTech's figures (R289_HANDOFF.md).</summary>
public sealed class ArmorMarkRowsTests : FightTests
{
    private const string Song = "weapon_talent_mosquito_song", Sledgehammer = "weapon_talent_sledgehammer", SledgeKey = "sledgehammer_target_marked";

    // The committed pack as before these rows: the marks as Damage to Armor alone, Mosquito Song's with another weapon in hand too, and Sledgehammer's renewed by each grenade.
    private static readonly Lazy<CompiledPackExpressions> Before = new(() => Undo(rows: false, renews: true));

    // The same rows, but with Sledgehammer's mark renewed: ShadeTech's other choice.
    private static readonly Lazy<CompiledPackExpressions> Renewing = new(() => Undo(rows: true, renews: true));

    private static CompiledPackExpressions Undo(bool rows, bool renews)
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Talents = rows ? pack.Talents : [.. pack.Talents.Select(talent => talent.ID == Song
                ? talent with { Modifiers = [.. talent.Modifiers.Where(modifier => modifier.Stat == "damage_to_armor").SelectMany(modifier => new[] { modifier, modifier with { WhileHolstered = true } })] }
                : talent)],
            Simulation = pack.Simulation with
            {
                TakenFactors = rows ? pack.Simulation.TakenFactors : [.. pack.Simulation.TakenFactors.Where(row => !row.ArmorOnly)],
                Triggers = [.. pack.Simulation.Triggers.Select(row => renews && row.Key == SledgeKey ? row with { NoRenew = false } : row)]
            }
        }).Compiled);
    }

    // The M4 and a pistol (Mosquito Song's with both its mods), and an Assault Turret and a Striker Drone where asked for.
    private static BuildSnapshot Build(string sidearm, bool skills)
    {
        var build = R266M4Bare();
        if (sidearm.Length > 0)
        {
            build = build.WithEquipment("sidearm", sidearm).WithAttributeRoll("sidearm", "core_1", new AttributeRoll("pistol_damage_weapon_core", 0.15));
            if (sidearm == "sidearm_mosquito")
            {
                build = build.WithTalentSelection("sidearm", "talent", Song).WithModSelection("sidearm", "magazine", "weapon_mod_magazine_mosquito_magazine")
                    .WithModSelection("sidearm", "muzzle", "weapon_mod_muzzle_mosquito_muzzle");
            }
        }
        return skills ? build.WithActiveSkillSelection("skill_slot_1", "skill_assault_turret").WithActiveSkillSelection("skill_slot_2", "skill_striker_drone") : build;
    }

    private static DummyFightResult Fight(CompiledPackExpressions pack, BuildSnapshot build, string first, string second, string target, string difficulty, bool skills, string? grenade = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.SetItem("weapon_slot", first).Add("enemy_target", target).Add("enemy_difficulty", difficulty).Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 100,
                Seed = 1,
                DriveSimpleBuffs = true,
                Distance = 15,
                IncludeSkills = skills,
                IncludeIncoming = skills,
                Rotation = second.Length > 0 ? new(second) : null,
                Grenade = grenade
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("sidearm", "", "4", "1", 225_722, 232_896, 526_095, 530_631)]
    [InlineData("sidearm", "", "4", "4", 288_779, 318_797, 671_626, 703_968)]
    [InlineData("sidearm", "", "6", "4", 316_642, 377_186, 758_160, 818_777)]
    [InlineData("primary_weapon", "sidearm", "4", "1", 233_931, 236_585, 482_929, 484_653)]
    [InlineData("primary_weapon", "sidearm", "4", "4", 294_068, 299_893, 592_273, 595_412)]
    [InlineData("primary_weapon", "sidearm", "6", "4", 316_633, 357_484, 647_946, 693_326)]
    public void SkillsGainFromMosquitoSongsMark(string first, string second, string target, string difficulty, double skillsBefore, double skillsNow, double before, double now)
    {
        (double, double) Read(CompiledPackExpressions pack)
        {
            var result = Fight(pack, Build("sidearm_mosquito", skills: true), first, second, target, difficulty, skills: true);
            return (Math.Round(result.SkillDps!.Total.Mean), Math.Round(result.TotalDps!.Mean));
        }
        Assert.Equal((skillsBefore, before), Read(Before.Value));
        Assert.Equal((skillsNow, now), Read(CommittedPack()));
    }

    [Theory]
    [InlineData("sidearm", "", "4", "1")]
    [InlineData("sidearm", "", "6", "4")]
    [InlineData("primary_weapon", "sidearm", "4", "4")]
    [InlineData("sidearm", "primary_weapon", "6", "4")]
    public void WeaponsAloneDoAsTheyDid(string first, string second, string target, string difficulty)
    {
        double Total(CompiledPackExpressions pack) => Fight(pack, Build("sidearm_mosquito", skills: false), first, second, target, difficulty, skills: false).TotalDps!.Mean;
        // The row does for weapons what the pair on Damage to Armor did, swaps included.
        Assert.Equal(1, Total(CommittedPack()) / Total(Before.Value), 1e-9);
    }

    [Theory]
    [InlineData("alone", 338_805, 335_038, 338_805)]
    [InlineData("gloves", 367_294, 362_883, 367_294)]
    [InlineData("skills", 659_582, 663_449, 673_005)]
    [InlineData("d50", 312_634, 319_888, 319_888)]
    [InlineData("twice", 292_948, 292_734, 294_810)]
    public void SledgehammersMarkIsAsShadeTechFound(string setup, double before, double now, double renewing)
    {
        var skills = setup == "skills";
        var build = Build(setup == "d50" ? "sidearm_d50" : "", skills).WithTalentSelection("primary_weapon", "talent", Sledgehammer);
        if (setup == "gloves") { build = build.WithEquipment("gloves", "gloves_contractor_s_gloves").WithAttributeRoll("gloves", "minor_1", new AttributeRoll("damage_to_armor_contractors_gloves", 0.08)); }
        if (setup == "twice")
        {
            build = build.WithEquipment("secondary_weapon", "secondary_weapon_police_m4").WithTalentSelection("secondary_weapon", "talent", Sledgehammer)
                .WithAttributeRoll("secondary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15)).WithAttributeRoll("secondary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21));
        }
        double Total(CompiledPackExpressions pack) =>
            Math.Round(Fight(pack, build, "primary_weapon", setup switch { "d50" => "sidearm", "twice" => "secondary_weapon", _ => "" }, "6", "4", skills, "grenade_concussion").TotalDps!.Mean);
        Assert.Equal((before, now, renewing), (Total(Before.Value), Total(CommittedPack()), Total(Renewing.Value)));
    }
}
