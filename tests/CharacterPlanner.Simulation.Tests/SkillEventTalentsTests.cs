using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0055: a buff on any of several statuses newly on (<see cref="SimTriggerDefinition.WhileAnyNewlyOn"/>), from any source: the player's bullets and
/// second, an applyNow roll, a skill's control status and its own burn, bleed or poison. The committed pack carries Galvanize's rows since
/// r214.candidate.1 (R214, adopted with r216); these tests swap the ordinary one for the rule under test.
/// </summary>
public sealed class SkillEventTalentsTests : FightTests
{
    private const string Galvanize = "gear_talent_galvanize", GalvanizeKey = "galvanize_active";

    private static SimTriggerDefinition GalvanizeRule(double within = 0, params string[] statuses) => new()
    {
        Talent = Galvanize,
        Key = GalvanizeKey,
        On = "status_applied",
        Kind = "buff",
        Duration = 10,
        Within = within,
        WhileAnyNewlyOn = statuses.Length > 0 ? [.. statuses] : ["blinded", "ensnared", "disoriented", "shocked"]
    };

    private static DummyFightResult GalvanizeFight(SimTriggerDefinition rule, string? skill, string? weaponTalent = null, double? distance = null)
    {
        var committed = CommittedPack().Pack;
        var pack = committed with { Simulation = committed.Simulation with { Triggers = [.. committed.Simulation.Triggers.Where(row => row.Talent != Galvanize), rule] } };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        var compiled = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
        var item = pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains(Galvanize)));
        var build = Equip(pack, ["primary_weapon_acr"]).WithEquipment(item.Slot, item.ID)
            .WithTalentSelection(item.Slot, item.TalentSlots.First(slot => slot.Choices.Contains(Galvanize)).ID, Galvanize);
        if (skill is not null) { build = build.WithActiveSkillSelection("skill_slot_1", skill); }
        if (weaponTalent is not null) { build = build.WithTalentSelection("primary_weapon", "talent", weaponTalent); }
        return DummyWeaponSimulator.RunAgainstTargets(compiled, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = skill is not null,
                Distance = distance
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TheCommittedPackCarriesGalvanizesRows()
    {
        var rows = CommittedPack().Pack.Simulation.Triggers;
        // Since r272 (R272, ADR 0076) both hear a status newly on any enemy.
        SameRow(GalvanizeRule(20) with { AnyEnemy = true }, Assert.Single(rows, row => row.Talent == Galvanize));
        SameRow(GalvanizeRule(30) with { Talent = "gear_talent_perfect_galvanize", AnyEnemy = true }, Assert.Single(rows, row => row.Talent == "gear_talent_perfect_galvanize"));
    }

    private static double GalvanizeSeconds(DummyFightResult result) =>
        result.TimedTriggerUptime.TryGetValue(GalvanizeKey, out var uptime) ? uptime.Seconds : 0;

    [Fact]
    public void ASkillsControlStatusNamesItselfToAListOfStatuses()
    {
        // The Blinder Firefly's blind goes on the enemy it reaches: the list hears it, as a single whileNewlyOn doesn't (ADR 0046 keeps a skill's out).
        Assert.True(GalvanizeSeconds(GalvanizeFight(GalvanizeRule(), "skill_blinder_firefly")) > 0);
        var single = new SimTriggerDefinition { Talent = Galvanize, Key = GalvanizeKey, On = "status_applied", Kind = "buff", Duration = 10, WhileNewlyOn = "blinded" };
        Assert.Equal(0, GalvanizeSeconds(GalvanizeFight(single, "skill_blinder_firefly")));
        // The Shock Trap's shock too.
        Assert.True(GalvanizeSeconds(GalvanizeFight(GalvanizeRule(), "skill_shock_trap")) > 0);
    }

    [Fact]
    public void ASkillsOwnStatusNamesItselfAndOthersDontCount()
    {
        // The Firestarter's burn is a status newly on, but not one of Galvanize's four; a list naming burning hears it.
        Assert.Equal(0, GalvanizeSeconds(GalvanizeFight(GalvanizeRule(), "skill_firestarter_chem_launcher")));
        Assert.True(GalvanizeSeconds(GalvanizeFight(GalvanizeRule(0, "burning"), "skill_firestarter_chem_launcher")) > 0);
    }

    [Fact]
    public void ABulletsStatusNamesItself()
    {
        // Ignited's burns go on with the player's bullets: a list naming burning hears them without skills; Galvanize's four don't.
        Assert.True(GalvanizeSeconds(GalvanizeFight(GalvanizeRule(0, "burning"), null, "weapon_talent_ignited")) > 0);
        Assert.Equal(0, GalvanizeSeconds(GalvanizeFight(GalvanizeRule(), null, "weapon_talent_ignited")));
    }

    [Fact]
    public void GalvanizesRangeGatesOnTheFightsDistance()
    {
        // The owner's call: within 20 m of the enemy by the fight's distance; with no distance the range counts as met.
        Assert.Equal(0, GalvanizeSeconds(GalvanizeFight(GalvanizeRule(20), "skill_blinder_firefly", distance: 30)));
        Assert.True(GalvanizeSeconds(GalvanizeFight(GalvanizeRule(20), "skill_blinder_firefly", distance: 10)) > 0);
        Assert.True(GalvanizeSeconds(GalvanizeFight(GalvanizeRule(20), "skill_blinder_firefly")) > 0);
    }
}
