using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Corrections to named weapons, and Run and Gun through a weapon swap (missing-items.candidate.2, MISSING_ITEMS_HANDOFF.md sections 2 and 4), on ShadeTech's figures.</summary>
public sealed class NamedWeaponsRowsTests : FightTests
{
    private static ImmutableDictionary<string, string> Settings(params (string Key, string Value)[] settings) =>
        settings.Aggregate(Context.SetItem("enemy_difficulty", "4"), (next, entry) => next.SetItem(entry.Key, entry.Value));

    /// <summary>Lichtenberg's stacks last through a swap to a Classic M60 and back, and moving goes on adding to them. They were emptied before.</summary>
    [Theory]
    [InlineData("25", false, 610_717, 616_576)]
    [InlineData("50", false, 699_297, 714_879)]
    [InlineData("25", true, 611_432, 631_852)]
    [InlineData("50", true, 709_844, 721_827)]
    public void RunAndGunsStacksLastThroughASwap(string headshots, bool moving, double before, double after)
    {
        var settings = Settings(("practical_hit_rate", "100"), ("practical_headshot_share", headshots));
        var dealt = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), FixedBuild("primary_weapon_lichtenberg", "secondary_weapon_classic_m60"), moving ? settings.Add("run_and_gun_moving", "true") : settings,
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 200, Seed = 1, DriveSimpleBuffs = true, Distance = 10, Rotation = new("secondary_weapon") }, cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean;
        Assert.Equal(after, Math.Round(dealt));
        Assert.NotEqual(before, after);
    }

    /// <summary>The Send-Off's second talent, Perfectly Rooted: +30% skill damage in cover, 15 s in every 60. Out of cover nothing moved.</summary>
    [Theory]
    [InlineData(true, 604_048, 251_448, 618_831, 267_947)]
    [InlineData(false, 604_048, 251_448, 604_048, 251_448)]
    public void PerfectlyRootedRaisesSkillDamageInCover(bool cover, double before, double skillsBefore, double after, double skillsAfter)
    {
        var build = FixedBuild("primary_weapon_the_send_off").WithActiveSkillSelection("skill_slot_1", "skill_assault_turret").WithActiveSkillSelection("skill_slot_2", "skill_striker_drone");
        Assert.Equal(["weapon_talent_perfect_distance", "weapon_talent_perfectly_rooted"], build.TalentSelections["primary_weapon"].OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value));
        var result = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Settings(("enemy_hit_rate", "0"), ("in_cover", cover ? "true" : "false")),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 200, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, Distance = 10 }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((after, skillsAfter), (Math.Round(result.TotalDps!.Mean), Math.Round(result.SkillDps!.Total.Mean)));
        Assert.Equal(cover, before < after && skillsBefore < skillsAfter);
    }

    private static ResolvedBuild Resolve(BuildSnapshot build) => BuildResolver.Resolve(CommittedPack(), build, Context.SetItem("weapon_slot", "sidearm"));

    private static double BuildDps(BuildSnapshot build) => Math.Round(Resolve(build).BuildOutputs.Single(output => output.Id == "build_dps").Value);

    private static string[] Errors(BuildSnapshot build) => [.. Resolve(build).Diagnostics.Where(entry => entry.Severity == "error").Select(entry => entry.Code).Order(StringComparer.Ordinal)];

    /// <summary>Diceros Special's attributes are fixed (Build DPS was 331,807 with both free), and a TDI "Kard" Custom has two: what a build saved in the third is refused until it's removed.</summary>
    [Fact]
    public void TwoPistolsHaveTheirOwnAttributes()
    {
        var diceros = FixedBuild("sidearm_diceros_special");
        Assert.Equal([("core_1", "pistol_damage_diceros_special", .116), ("minor_1", "stability_diceros_special", .093)],
            diceros.AttributeRolls["sidearm"].OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => (pair.Key, pair.Value.AttributeId, Math.Round(pair.Value.Value, 9))));
        Assert.Equal(321_997, BuildDps(diceros));

        var kard = FixedBuild("sidearm_tdi_kard_custom");
        Assert.Equal(315_407, BuildDps(kard));
        // The third attribute made it 321,400.
        Assert.Equal(["unknown-attribute-slot"], Errors(kard.WithAttributeRoll("sidearm", "minor_1", new("critical_hit_chance_weapon_minor", .095))));
    }

    /// <summary>Oh Carol has only its own talent, which changes no number, and an ordinary pistol can't have Back and Forth.</summary>
    [Fact]
    public void TalentsThatAWeaponCantHaveAreRefused()
    {
        foreach (var slot in new[] { "primary_weapon", "secondary_weapon" })
        {
            var carol = CommittedPack().Pack.Items.Single(item => item.ID == slot + "_oh_carol");
            Assert.Equal(["weapon_talent_twinkling_lights"], Assert.Single(carol.TalentSlots).Choices);
        }
        Assert.Empty(CommittedPack().Pack.Talents.Single(talent => talent.ID == "weapon_talent_twinkling_lights").Modifiers);
        // The sawed-off shotguns, which are sidearms too, can.
        Assert.DoesNotContain(CommittedPack().Pack.Items.Where(item => item.Tags.Contains("weapon_type_pistol")), item => item.TalentSlots.Any(slot => slot.Choices.Contains("weapon_talent_back_and_forth")));
        Assert.Equal(["talent-not-allowed"], Errors(FixedBuild("sidearm_officer_s_m9_a1").WithTalentSelection("sidearm", "talent", "weapon_talent_back_and_forth")));
    }
}
