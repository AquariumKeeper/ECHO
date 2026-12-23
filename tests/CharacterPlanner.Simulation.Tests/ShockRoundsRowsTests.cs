using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0069's second row, from r245.candidate.1 (R245): St. Elmo's Engine's shock rounds. The fights reproduce ShadeTech's figures (random
/// mode, seed 1, 120 s, driven, at Normal, every shot hitting, no headshots, enemy fire at a 3% hit rate), with one enemy at a time, on St.
/// Elmo's Engine and 5.11 Tactical's six pieces, or with Ongoing Directive's mask, chest, backpack and gloves in place of 5.11 Tactical's.
/// </summary>
public sealed class ShockRoundsRowsTests : FightTests
{
    private const string ActumEst = "weapon_talent_actum_est";

    private static BuildSnapshot R245Build(bool directive) => directive
        ? R227Build("primary_weapon_st_elmo_s_engine", "mask_ongoing_directive_mask", "chest_ongoing_directive_chest", "backpack_ongoing_directive_backpack",
            "gloves_ongoing_directive_gloves")
        : R227Build("primary_weapon_st_elmo_s_engine");

    private static CompiledPackExpressions WithoutShockRounds()
    {
        var pack = CommittedPack().Pack;
        var changed = pack with { Simulation = pack.Simulation with { Triggers = pack.Simulation.Triggers.RemoveAll(row => row.Talent == ActumEst) } };
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    [Fact]
    public void TheCommittedPackCarriesR245sRows()
    {
        var pack = CommittedPack().Pack;
        var rows = pack.Simulation.Triggers.Where(row => row.Talent == ActumEst).OrderBy(row => row.Key, StringComparer.Ordinal).ToArray();
        Assert.Equal(2, rows.Length);
        Assert.Equal(("shock_ammo_active", "hit_pellet", "rounds", 100L, "shock_ammo_active", 1L, true),
            (rows[0].Key, rows[0].On, rows[0].Kind, rows[0].Count, rows[0].WhileOff, rows[0].LessRounds, rows[0].AtReloadEnd));
        Assert.Equal(("target_shocked", "status", "shocked", 3.0, true, "shock_ammo_active"),
            (rows[1].Key, rows[1].Kind, rows[1].Status, rows[1].Duration, rows[1].ApplyOnHit, rows[1].WhileKey));
        Assert.Contains(pack.Selectors, selector => selector.ID == "shock_ammo_active");
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == ActumEst).Coverage!.Status);
    }

    [Theory]
    // Alone: a grant of 69 at the reload after each 100th hit, fired before the magazine; 4 grants against normal enemies, 7 against elites.
    [InlineData("3", false, false, 698, 9, 58, 46188128, 46188128)]
    [InlineData("3", false, true, 735, 6, 61, 48577169, 48577169)]
    [InlineData("5", false, false, 1050, 15, 17, 63897322, 63897322)]
    [InlineData("5", false, true, 1178, 9, 20, 71908636, 71908636)]
    // With Ongoing Directive: the shock is the first status, so Rules of Engagement marks and Hollow-Point follows; its kills keep the
    // magazine full, no reload completes after the second, and the next grant never comes.
    [InlineData("3", true, false, 710, 10, 59, 46984475, 46984475)]
    [InlineData("3", true, true, 647, 2, 77, 57466393, 61318722)]
    [InlineData("5", true, false, 1116, 15, 19, 68087671, 68087671)]
    [InlineData("5", true, true, 1221, 2, 33, 111197833, 120957066)]
    public void ShockRoundsReproduceShadeTechsFigures(string target, bool directive, bool rows, double shots, double reloads, double kills, double weapon, double total)
    {
        var fight = R244Fight(R245Build(directive), true, target, rows ? null : WithoutShockRounds());
        Assert.Equal((shots, reloads, kills, weapon, total), (fight.ShotsFired, fight.Reloads, fight.Kills, Over120(fight.WeaponDps), Over120(fight.TotalDps)));
    }

    [Theory]
    [InlineData("3", false, 19.6, 40.6)]
    [InlineData("5", false, 41.4, 40.8)]
    [InlineData("3", true, 4.7, 10.4)]
    [InlineData("5", true, 5.9, 5.7)]
    public void ShockRoundsTimesReproduceShadeTechsFigures(string target, bool directive, double shocked, double held)
    {
        // The figures are from before enemies resisted statuses (R269).
        var fight = R244Fight(R245Build(directive), true, target, UnresistedPack.Value);
        Assert.Equal((shocked, held), (Math.Round(fight.TargetStatusUptime["shocked"].Seconds, 1), Math.Round(fight.TimedTriggerUptime["shock_ammo_active"].Seconds, 1)));
    }
}
