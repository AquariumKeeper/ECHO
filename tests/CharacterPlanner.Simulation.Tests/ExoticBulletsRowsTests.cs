using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    /// <summary>Items as the command line's new build has them: every attribute, mod and talent that has one choice, and nothing in the free slots.</summary>
    private protected static BuildSnapshot FixedBuild(params string[] items)
    {
        var pack = CommittedPack().Pack;
        var build = BuildSnapshot.Create(pack);
        foreach (var id in items)
        {
            var item = pack.Items.Single(entry => entry.ID == id);
            build = build.WithEquipment(item.Slot, id);
            foreach (var slot in item.TalentSlots.Where(slot => slot.Choices.Length == 1)) { build = build.WithTalentSelection(item.Slot, slot.ID, slot.Choices[0]); }
            foreach (var slot in item.ModSlots.Where(slot => slot.Choices.Length == 1)) { build = build.WithModSelection(item.Slot, slot.ID, slot.Choices[0]); }
            foreach (var slot in item.AttributeSlots.Where(slot => slot.Choices.Length == 1))
            {
                var roll = pack.Attributes.Single(attribute => attribute.ID == slot.Choices[0].AttributeID);
                build = build.WithAttributeRoll(item.Slot, slot.ID, new AttributeRoll(roll.ID, slot.Choices[0].Max ?? roll.Max));
            }
        }
        return build;
    }
}

/// <summary>R174's second batch: thirteen exotic and named talents' bullets-only bonuses off talents' blasts, on ShadeTech's figures (EXOTIC_BULLETS_HANDOFF.md).</summary>
public sealed class ExoticBulletsRowsTests : FightTests
{
    private const string Bullets = "projectile_weapon_damage_multiplier", Weapon = "weapon_damage_multiplier";
    private static readonly string[] Moved =
        ["gear_talent_decoy_king", "weapon_talent_agonizing_bite", "weapon_talent_binary_trigger", "weapon_talent_blossom_harvest", "weapon_talent_breathe_free", "weapon_talent_busy_little_bee",
         "weapon_talent_dragon_s_breath", "weapon_talent_foam_at_the_mouth", "weapon_talent_gangland_hit", "weapon_talent_ortiz_assault_interface", "weapon_talent_shakedown", "weapon_talent_voracious",
         "weapon_talent_you_can_look_but_you_can_t_touch"];

    // The committed pack as before these rows: the thirteen on every kind of weapon damage.
    private static readonly Lazy<CompiledPackExpressions> Before = new(() =>
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Talents = [.. pack.Talents.Select(talent => Moved.Contains(talent.ID)
                ? talent with { Modifiers = [.. talent.Modifiers.Select(modifier => modifier.Stat == Bullets ? modifier with { Stat = Weapon } : modifier)] } : talent)]
        }).Compiled);
    });

    private static DummyFightResult Fight(CompiledPackExpressions pack, string weapon, string second, string gear, string setting, string value, int enemies, double spacing, int iterations)
    {
        var build = FixedBuild([weapon, .. second.Length > 0 ? new[] { second } : [], gear]);
        string Slot(string id) => id[..(id.StartsWith("primary", StringComparison.Ordinal) ? "primary_weapon".Length : "sidearm".Length)];
        var context = Context.SetItem("weapon_slot", Slot(weapon)).Add("enemy_target", "4").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0");
        if (setting.Length > 0) { context = context.Add(setting, value); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, context, new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = iterations,
            Seed = 1,
            DriveSimpleBuffs = true,
            Distance = 10,
            EnemiesAtOnce = enemies > 1 ? enemies : null,
            EnemySpacing = spacing > 0 ? spacing : null,
            IncludeIncoming = enemies > 1,
            Rotation = second.Length > 0 ? new(Slot(second)) : null
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("primary_weapon_lady_death", "gloves_loaded_for_bear", 652_360, 605_081, 78_723, 39_652, "lady_death_next_shot_active", "true")]
    [InlineData("primary_weapon_first_bloom", "gloves_loaded_for_bear", 467_892, 460_261, 62_245, 55_150)]
    [InlineData("primary_weapon_underboss", "gloves_loaded_for_bear", 604_000, 595_551, 40_254, 35_251)]
    [InlineData("primary_weapon_steel_sons_acr", "gloves_loaded_for_bear", 526_903, 522_189, 33_206, 30_985)]
    [InlineData("primary_weapon_vindicator", "gloves_loaded_for_bear", 641_000, 636_276, 25_306, 18_393, "ortiz_highlighted_hit", "true")]
    [InlineData("primary_weapon_merciless", "backpack_sarru", 550_800, 547_798, 18_672, 16_982)]
    [InlineData("primary_weapon_merciless", "gloves_loaded_for_bear", 575_356, 572_403, 59_505, 57_378)]
    [InlineData("primary_weapon_the_ratel", "gloves_loaded_for_bear", 544_887, 542_918, 53_761, 52_462)]
    [InlineData("sidearm_rabid_d50", "gloves_loaded_for_bear", 399_900, 399_132, 55_626, 53_533)]
    [InlineData("primary_weapon_the_ravenous", "backpack_sarru", 458_751, 458_120, 12_891, 11_681)]
    [InlineData("primary_weapon_prima_donna", "gloves_loaded_for_bear", 470_841, 434_372, 23_067, 15_960, "prima_donna_stacks", "5", "", 1, 0, 60)]
    // The last two are the planner's since the Bee and the Regulus reload faster (weapon-bases.candidate.1). The handoff had 400,766 to 394,630 and 591,216 to 590,622.
    [InlineData("sidearm_busy_little_bee", "gloves_loaded_for_bear", 401_215, 395_130, 61_644, 54_672, "", "", "primary_weapon_acr", 3, 0, 60)]
    [InlineData("sidearm_regulus", "backpack_sarru", 608_740, 611_835, 294_341, 281_064, "", "", "", 3, 2, 60)]
    public void BlastsLoseTheBonusAsShadeTechFound(string weapon, string gear, double before, double now, double talentBefore, double talentNow,
        string setting = "", string value = "", string second = "", int enemies = 1, double spacing = 0, int iterations = 40)
    {
        (double, double) Read(CompiledPackExpressions pack)
        {
            var result = Fight(pack, weapon, second, gear, setting, value, enemies, spacing, iterations);
            return (Math.Round(result.TotalDps!.Mean), Math.Round(result.TalentDps!.Mean));
        }
        Assert.Equal(((before, talentBefore), (now, talentNow)), (Read(Before.Value), Read(CommittedPack())));
    }

    [Theory]
    [InlineData("primary_weapon_prima_donna", "gloves_loaded_for_bear", "afterburn_detonation_damage", 19_385_086, 9_230_993, "prima_donna_stacks", "5")]
    [InlineData("primary_weapon_merciless", "gloves_loaded_for_bear", "afterburn_detonation_damage", 13_560_936, 2_260_156, "binary_trigger_empowered_shot", "true")]
    [InlineData("primary_weapon_diamondback", "gloves_loaded_for_bear", "afterburn_detonation_damage", 10_262_935, 8_552_446, "agonizing_bite_marked_shot", "true")]
    [InlineData("sidearm_busy_little_bee", "gloves_loaded_for_bear", "afterburn_detonation_damage", 6_229_714, 2_076_571, "busy_little_bee_stacks", "10")]
    [InlineData("primary_weapon_acr", "gloves_loaded_for_bear", "afterburn_detonation_damage", 3_904_838, 1_301_613, "busy_little_bee_stacks", "10", "sidearm_busy_little_bee")]
    [InlineData("primary_weapon_lady_death", "gloves_loaded_for_bear", "afterburn_detonation_damage", 1_721_586, 782_539, "lady_death_next_shot_active", "true")]
    [InlineData("primary_weapon_merciless", "gloves_loaded_for_bear", "binary_trigger_explosion_damage", 3_988_511, 664_752, "binary_trigger_empowered_shot", "true")]
    [InlineData("sidearm_regulus", "backpack_sarru", "regicide_blast_damage", 1_833_468, 1_466_774, "decoy_king_amplification_percent", "25")]
    [InlineData("primary_weapon_the_ravenous", "backpack_sarru", "geri_and_freki_primer_damage", 109_168, 87_334, "decoy_king_amplification_percent", "25")]
    public void PreviewsLoseItOnTheBlastAlone(string weapon, string gear, string blast, double before, double now, string setting, string value, string holstered = "")
    {
        var build = FixedBuild([.. new[] { weapon, gear, holstered }.Where(id => id.Length > 0)]);
        var context = Context.SetItem("weapon_slot", weapon.StartsWith("sidearm", StringComparison.Ordinal) ? "sidearm" : "primary_weapon").Add("enemy_target", "4").Add("enemy_difficulty", "1")
            .Add("afterburn_stacks", "20").Add(setting, value);
        var (old, current) = (BuildResolver.Resolve(Before.Value, build, context).Calculation.Stats, BuildResolver.Resolve(CommittedPack(), build, context).Calculation.Stats);
        Assert.Equal(before, old[blast], 0.51);
        Assert.Equal(now, current[blast], 0.51);
        // The weapon's own numbers stay.
        foreach (var stat in new[] { "equipped_weapon_damage", "equipped_weapon_average_bodyshot_damage" }) { Assert.True(current[stat] > 0); Assert.Equal(1, current[stat] / old[stat], 1e-12); }
    }
}
