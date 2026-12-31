using System.Text.RegularExpressions;
using CharacterPlanner.Core.Engine;

namespace CharacterPlanner.Legacy.Tests;

/// <summary>
/// The adoption of skill-formulas.candidate.1 after the frozen Division captures (ledger "Skill Expertise, the Blackout Seeker and the
/// Leech Hive"): a grade adds 0.01 to the tier bracket of 31 more skills. Reverting exactly that term must reproduce the frozen shield
/// regeneration and Shock Trap duration. The frozen shields carry no grade; the frozen Shock Trap is at grade 5 and Skill Tier 0.
/// </summary>
internal static class ExpertiseDelta
{
    private const string Term = " + skill_upgrade_rank * 0.01)";
    private static readonly Regex Note = new(@" Installed Expertise adds 0\.01 a grade inside the tier bracket \(\w+, build 6691917\)\.$", RegexOptions.Compiled);

    public static SkillPreviewOutput Revert(string skill, SkillPreviewOutput output)
    {
        var shield = output.Id == "active_regeneration_reference" && skill is "skill_bulwark_shield" or "skill_crusader_shield" or "skill_deflector_shield" or "skill_striker_shield";
        if (!shield && (skill, output.Id) != ("skill_shock_trap", "shock_duration_seconds")) { return output; }
        Assert.Matches(Note, output.Description);
        Assert.Equal(2, output.Formula.Split(Term).Length);
        var rank = output.Inputs.GetValueOrDefault("skill_upgrade_rank");
        if (shield) { Assert.Equal(0, rank); }
        else { Assert.Equal(0, output.Inputs["overcharged_skill_tier"]); }
        return output with
        {
            Description = Note.Replace(output.Description, ""),
            Formula = output.Formula.Replace(Term, ")", StringComparison.Ordinal),
            Inputs = output.Inputs.Remove("skill_upgrade_rank"),
            // At tier 0 the bracket is 1 plus the grade alone.
            Value = output.Value / (1 + (rank * 0.01))
        };
    }
}
