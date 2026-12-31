using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;
using static CharacterPlanner.Core.Tests.TestPacks;

namespace CharacterPlanner.Core.Tests;

/// <summary>A skill's own bonuses read its mod rolls and Expertise grade, as its tiles do.</summary>
public sealed class SkillBonusInputTests
{
    private const string Reads = "0.1 * (1 + skill_mod_damage + skill_upgrade_rank * 0.01)";
    /// <summary>The same with a stat, so it's evaluated once that stat is known.</summary>
    private const string ReadsAStat = "0.1 * (1 + skill_tier + skill_mod_damage + skill_upgrade_rank * 0.01)";

    /// <summary>The test pack with a bonus on weapon damage from its turret, and a second skill whose bonus has the same formula.</summary>
    private static GamePack Boosting(string formula)
    {
        ActiveSkillDefinition Give(string id, string family) => Tiny.ActiveSkills[0] with
        { ID = id, Name = id, Family = family, Modifiers = [new() { Stat = "weapon_damage", Op = ModifierOps.Flat, Value = new(formula) }] };
        return Tiny with
        {
            ActiveSkills = [Give("turret", "turret"), Give("drone", "drone")],
            ActiveSkillSlots = [new() { ID = "skill_1", Name = "Skill 1", Choices = ["turret"] }, new() { ID = "skill_2", Name = "Skill 2", Choices = ["drone"] }]
        };
    }

    private static CompiledPackExpressions Compile(GamePack pack)
    {
        var result = PackValidator.Validate(pack);
        Assert.Empty(result.Diagnostics);
        return Assert.IsType<CompiledPackExpressions>(result.Compiled);
    }

    private static ResolvedBuild Resolve(CompiledPackExpressions compiled, Func<BuildSnapshot, BuildSnapshot> edit) => BuildResolver.Resolve(compiled, edit(BuildSnapshot.Create(compiled.Pack, "Build")));

    private static double[] FromSkills(ResolvedBuild build) =>
        [.. build.Calculation.Breakdowns["weapon_damage"].Contributions.Where(entry => entry.Source.Kind == "active-skill").Select(entry => Math.Round(entry.Value, 9))];

    [Theory]
    [InlineData(Reads)]
    [InlineData(ReadsAStat)]
    public void ABonusReadsItsSkillsRollAndGrade(string formula)
    {
        var compiled = Compile(Boosting(formula));
        Assert.Equal([.1], FromSkills(Resolve(compiled, build => build.WithActiveSkillSelection("skill_1", "turret"))));
        var graded = Resolve(compiled, build => build.WithActiveSkillSelection("skill_1", "turret").WithSkillUpgrade("skill_1", "turret", 30).WithSkillMod("skill_1", "turret", "mod", new("damage", .2)));
        Assert.Equal([.15], FromSkills(graded));
        Assert.Empty(graded.Diagnostics.Where(entry => entry.Severity == "error"));
        // The inputs are the skill's own: no stat, and nothing in the breakdowns.
        Assert.DoesNotContain(graded.Calculation.Stats.Keys, id => id == "skill_upgrade_rank" || id.StartsWith("skill_mod_", StringComparison.Ordinal));
        Assert.Equal(graded.Calculation.Stats.Keys.Order(), graded.Calculation.Breakdowns.Keys.Order());
    }

    /// <summary>Two skills with the same input names each read their own.</summary>
    [Theory]
    [InlineData(Reads)]
    [InlineData(ReadsAStat)]
    public void EachSkillReadsOnlyItsOwn(string formula)
    {
        var compiled = Compile(Boosting(formula));
        BuildSnapshot Both(BuildSnapshot build) => build.WithActiveSkillSelection("skill_1", "turret").WithActiveSkillSelection("skill_2", "drone");
        Assert.Equal([.13, .12], FromSkills(Resolve(compiled, build => Both(build).WithSkillUpgrade("skill_1", "turret", 30).WithSkillMod("skill_2", "drone", "mod", new("damage", .2)))));
        Assert.Equal([.1, .13], FromSkills(Resolve(compiled, build => Both(build).WithSkillUpgrade("skill_2", "drone", 30))));
    }

    /// <summary>A grade or roll that doesn't fit counts as 0, as in the tiles, and is reported once.</summary>
    [Fact]
    public void AGradeOrRollThatDoesntFitCountsAsNone()
    {
        var compiled = Compile(Boosting(Reads));
        var bad = Resolve(compiled, build => build.WithActiveSkillSelection("skill_1", "turret").WithSkillUpgrade("skill_1", "turret", 31).WithSkillMod("skill_1", "turret", "mod", new("damage", .3)));
        Assert.Equal([.1], FromSkills(bad));
        Assert.Equal(["invalid-skill-upgrade", "invalid-skill-mod"], bad.Diagnostics.Where(entry => entry.Severity == "error").Select(entry => entry.Code));
    }

    /// <summary>A bonus that can't be evaluated is left out and reported ahead of its skill's bad grade, and its inputs still stay out of the stats.</summary>
    [Fact]
    public void ABonusThatFailsLeavesNothingBehind()
    {
        // Too large to hold without a grade.
        var compiled = Compile(Boosting($"skill_upgrade_rank > 0 ? skill_tier + 0.1 : skill_tier + {new string('9', 308)} * 100"));
        var failed = Resolve(compiled, build => build.WithActiveSkillSelection("skill_1", "turret").WithSkillUpgrade("skill_1", "turret", 31));
        Assert.Empty(FromSkills(failed));
        Assert.Equal(["modifier-eval", "invalid-skill-upgrade"], failed.Diagnostics.Where(entry => entry.Severity == "error").Select(entry => entry.Code));
        Assert.DoesNotContain(failed.Calculation.Stats.Keys, id => id.StartsWith("skill_upgrade_", StringComparison.Ordinal) || id.StartsWith("skill_mod_", StringComparison.Ordinal));
        Assert.Equal([.1], FromSkills(Resolve(compiled, build => build.WithActiveSkillSelection("skill_1", "turret").WithSkillUpgrade("skill_1", "turret", 10))));
    }

    /// <summary>Only a skill's own values may read them: not a condition, another skill's input, a skill without a grade, or anything else in the pack.</summary>
    [Fact]
    public void NothingElseMayReadThem()
    {
        static string Refused(GamePack pack)
        {
            var result = PackValidator.Validate(pack);
            Assert.Null(result.Compiled);
            // Without a grade the test pack's simulated skill is refused too; only the bonus matters here.
            return Assert.Single(result.Diagnostics.Where(entry => entry.Code == "unknown-stat")).Path;
        }
        GamePack Skill(Func<ActiveSkillDefinition, ActiveSkillDefinition> edit) => Tiny with { ActiveSkills = [edit(Boosting(Reads).ActiveSkills[0])] };
        Assert.Equal("skills.turret.modifiers[0].when", Refused(Skill(skill => skill with { Modifiers = [skill.Modifiers[0] with { When = "skill_upgrade_rank > 0" }] })));
        // The drone alone has a mod with this input: its own bonus may read it, the turret's may not.
        GamePack Other(string reader)
        {
            var pack = Boosting(Reads);
            var slot = pack.ActiveSkills[1].ModSlots[0];
            return pack with
            {
                ActiveSkills = [.. pack.ActiveSkills.Select(skill => skill with
                {
                    ModSlots = skill.ID == "drone" ? [.. skill.ModSlots, slot with { ID = "other", Choices = [slot.Choices[0] with { ID = "other", Input = "skill_mod_other" }] }] : skill.ModSlots,
                    Modifiers = skill.ID == reader ? [skill.Modifiers[0] with { Value = new("skill_mod_other") }] : skill.Modifiers
                })]
            };
        }
        Compile(Other("drone"));
        Assert.Equal("skills.turret.modifiers[0].value", Refused(Other("turret")));
        Assert.Equal("skills.turret.modifiers[0].value", Refused(Skill(skill => skill with { Upgrade = null, PreviewOutputs = [skill.PreviewOutputs[0]] })));
        Assert.Equal("talents.talent_killer.modifiers[0].value", Refused(Tiny with
        { Talents = [.. Tiny.Talents.Select(talent => talent.ID == "talent_killer" ? talent with { Modifiers = [talent.Modifiers[0] with { Value = new("skill_upgrade_rank") }] } : talent)] }));
    }
}
