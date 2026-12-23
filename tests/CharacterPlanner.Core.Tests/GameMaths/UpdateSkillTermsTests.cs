using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using static CharacterPlanner.Core.Tests.GameMaths.Division;
using static CharacterPlanner.Core.Tests.GameMaths.SkillProperties;

namespace CharacterPlanner.Core.Tests.GameMaths;

/// <summary>
/// Build 6691917's skill terms (update-6691917.candidate.1), as ShadeTech's figures give them: the skill in slot 1 and a 5.11 Tactical mask
/// with Skill Damage and Status Effects at their maximums (10% each), no mod rolls.
/// </summary>
public sealed class UpdateSkillTermsTests
{
    [Theory]
    [InlineData("skill_leech_hive", "damage", 437991)]
    [InlineData("skill_the_howl", "shock_duration_seconds", 3.3)]
    [InlineData("skill_blackout_seeker", "blind_duration_seconds", 6.6)]
    [InlineData("skill_gas_bomber_drone", "poison_duration_seconds", 5.5)]
    // The mask has no Skill Duration, so the trap's lifetime stays 80 s.
    [InlineData("skill_corrosive_trap", "duration_seconds", 80)]
    public void TheUpdatesSkillTermsReproduceShadeTechsFigures(string skill, string output, double expected)
    {
        var build = BuildSnapshot.Create(Compiled.Pack).WithEquipment("mask", "mask_n_5_11_tactical_mask")
            .WithAttributeRoll("mask", "minor_1", new("skill_damage_gear_minor", 0.1)).WithAttributeRoll("mask", "minor_2", new("status_effects_gear_minor", 0.1))
            .WithActiveSkillSelection("skill_slot_1", skill);
        var resolved = BuildResolver.Resolve(Compiled, build, ImmutableDictionary<string, string>.Empty);
        NoErrors(resolved, skill);
        // The handoff gives damage whole and durations to a tenth.
        Assert.Equal(expected, Math.Round(Preview(resolved, "skill_slot_1", output), expected >= 1000 ? 0 : 2));
    }
}
