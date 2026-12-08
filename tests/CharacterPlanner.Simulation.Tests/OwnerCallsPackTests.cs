using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// The owner's calls of 2026-11-28 (owner-calls.candidate.1): R174's first batch of bullets-only talents and sets moved to
/// projectile_weapon_damage_multiplier, so Afterburn's and Regicide's blasts no longer take them while shots do; Rigger's term out of the
/// overcharge previews; and R194's text fix to Spontaneous Combustion's debuff.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    [Fact]
    public void TheFirstBatchOfBulletsOnlyTalentsRaisesShotsNotBlasts()
    {
        var pack = CommittedPack();
        ImmutableDictionary<string, double> Stats(BuildSnapshot build, ImmutableDictionary<string, string> context) =>
            BuildResolver.Resolve(pack, build, context).Calculation.Stats;

        // Ignited on the ACR against a burning enemy, with 20 Afterburn stacks (ShadeTech's second row: Afterburn 1,627,016 to 1,301,613).
        var acr = Equip(pack.Pack, "primary_weapon_acr");
        var burning = Context.SetItem("weapon_slot", "primary_weapon").Add("target_burning", "true").Add("afterburn_stacks", "20");
        var (plain, ignited) = (Stats(acr, burning), Stats(acr.WithTalentSelection("primary_weapon", "talent", "weapon_talent_ignited"), burning));
        Assert.Equal(1.25, ignited["projectile_weapon_damage_multiplier"], 12);
        Assert.Equal(1, ignited["weapon_damage_multiplier"], 12);
        Assert.Equal(1.25, ignited["equipped_weapon_damage"] / plain["equipped_weapon_damage"], 9);
        Assert.Equal(plain["afterburn_detonation_damage"], ignited["afterburn_detonation_damage"], 6);

        // Intimidate at 9 stacks with the Regulus's Regicide (ShadeTech: 1,764,642 to 1,297,531, R174's figure with no bullets-only bonus).
        var regulus = Equip(pack.Pack, "sidearm_regulus");
        var intimidate = regulus.WithEquipment("chest", "chest_gila_guard_chest").WithTalentSelection("chest", "talent", "gear_talent_intimidate");
        var stacks = Context.SetItem("weapon_slot", "sidearm").Add("intimidate_active", "true").Add("intimidate_stacks", "9");
        var (without, with) = (Stats(regulus.WithEquipment("chest", "chest_gila_guard_chest"), stacks), Stats(intimidate, stacks));
        Assert.Equal(1.36, with["projectile_weapon_damage_multiplier"], 12);
        Assert.Equal(1.36, with["equipped_weapon_damage"] / without["equipped_weapon_damage"], 9);
        Assert.Equal(without["regicide_blast_damage"], with["regicide_blast_damage"], 6);
    }

    [Fact]
    public void TheFirstBatchOfBulletsOnlyModifiersAreAllMoved()
    {
        // R174's first batch: 13 talents with their Perfect versions, Aces & Eights' four-piece and Signature Moves, each now only in the bullets-only stat.
        var pack = CommittedPack().Pack;
        string[] gear = ["intimidate", "versatile"];
        string[] weapons = ["sadist", "eyeless", "ignited", "ranger", "flatline", "thunder_strike", "pressure_point", "immobilize", "behind_you", "brazen", "head_scratcher"];
        var moved = gear.SelectMany(name => new[] { $"gear_talent_{name}", $"gear_talent_perfect_{name}" })
            .Concat(weapons.SelectMany(name => new[] { $"weapon_talent_{name}", $"weapon_talent_perfect_{name}" })).ToArray();
        Assert.Equal(26, moved.Length);
        foreach (var id in moved)
        {
            var stats = pack.Talents.Single(talent => talent.ID == id).Modifiers.Select(modifier => modifier.Stat).ToArray();
            Assert.Contains("projectile_weapon_damage_multiplier", stats);
            Assert.DoesNotContain("weapon_damage_multiplier", stats);
        }
        foreach (var (set, key) in new[] { ("gear_set_aces_eights", "aces_eights_empowered_shot"), ("gear_set_tip_of_the_spear", "signature_moves_active") })
        {
            var gated = pack.Sets.Single(entry => entry.ID == set).Bonuses.SelectMany(bonus => bonus.Modifiers)
                .Where(modifier => modifier.RequiresContext?.ContainsKey(key) == true).Select(modifier => modifier.Stat).ToArray();
            Assert.Contains("projectile_weapon_damage_multiplier", gated);
            Assert.DoesNotContain("weapon_damage_multiplier", gated);
        }
    }

    [Fact]
    public void TheOverchargePreviewsLeaveOutRiggersTerm()
    {
        // The overcharge previews leave out the player's other bonuses, and now Rigger's too; base outputs keep it, the two traps' among them.
        var pack = CommittedPack().Pack;
        var outputs = pack.ActiveSkills.SelectMany(skill => skill.PreviewOutputs.Select(output => (Skill: skill.ID, Output: output))).ToArray();
        Assert.DoesNotContain(outputs, entry => entry.Output.ID.StartsWith("overcharge_", StringComparison.Ordinal)
            && entry.Output.Formula.Contains("rigger_skill_bonus", StringComparison.Ordinal));
        foreach (var skill in new[] { "skill_shrapnel_trap", "skill_corrosive_trap", "skill_assault_turret" })
        {
            Assert.Contains("rigger_skill_bonus", outputs.Single(entry => entry.Skill == skill && entry.Output.ID == "damage").Output.Formula, StringComparison.Ordinal);
        }
        Assert.Contains("the overcharge previews leave it out", pack.Stats.Single(stat => stat.ID == "rigger_skill_bonus").Description, StringComparison.Ordinal);
        // R194's text fix: the block runs until 0.5 s after the latest listed status heard, as the engine holds it.
        Assert.Contains("until 0.5 s after the latest listed status heard",
            pack.Selectors.Single(selector => selector.ID == "combustion_initial_burn_debuff").Description, StringComparison.Ordinal);
    }
}
