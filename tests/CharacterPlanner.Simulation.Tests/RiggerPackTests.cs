using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0045: Tend and Befriend's row (R191, on R190's readings and the owner's calls): 10 s of the skill's own bonus on its use, held per slot, not renewed, in a new
/// rigger_skill_bonus that R190's reader formulas take in their first bracket, not Skill Damage.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    [Fact]
    public void TheCommittedTendAndBefriendRowIsR191s()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal([new SimTriggerDefinition { Talent = "gear_talent_tend_and_befriend", Key = "rigger_skill_buff_active", On = "skill_use", Kind = "buff", Duration = 10, NoRenew = true, ForSkillUsed = true }],
            pack.Simulation.Triggers.Where(rule => rule.Talent == "gear_talent_tend_and_befriend"));
        var bonus = pack.Sets.Single(set => set.ID == "gear_set_rigger").Bonuses.Single(row => row.Pieces == 4).Modifiers
            .Where(modifier => modifier.RequiresContext?.ContainsKey("rigger_skill_buff_active") == true).Select(modifier => modifier.Stat).Order(StringComparer.Ordinal);
        Assert.Equal(["achilles_pulse_damage_bonus", "rigger_skill_bonus"], bonus);
        // The Explosive Seeker Mine reads it; no repair does.
        var seeker = pack.ActiveSkills.Single(skill => skill.ID == "skill_explosive_seeker_mine").PreviewOutputs.Single(output => output.ID == "damage");
        Assert.Contains("rigger_skill_bonus", seeker.Formula, StringComparison.Ordinal);
        Assert.DoesNotContain(pack.ActiveSkills.SelectMany(skill => skill.PreviewOutputs).Where(output => output.ID.Contains("repair", StringComparison.Ordinal)),
            output => output.Formula.Contains("rigger_skill_bonus", StringComparison.Ordinal));
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == "gear_talent_tend_and_befriend").Coverage!.Status);
    }
}
