using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0058 stage 3c: rules hear the Reviver Hive's revive of its user (<c>revive</c>), and <see cref="SimTriggerDefinition.WhileStatBelow"/>
/// gates a rule below a stat's value, read before the event, as <see cref="SimTriggerDefinition.WhileStatAtLeast"/> does at or above it
/// (Combat Medic's +1 skill tier below tier 6, Overcharge at it).
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string CombatMedic = "gear_talent_combat_medic";

    private static DummyFightResult CombatMedicFight(SimTriggerDefinition rule, string? skill = "skill_reviver_hive", params SimTriggerDefinition[] more)
    {
        var revive = RevivePack();
        var pack = revive.Pack with { Simulation = revive.Pack.Simulation with { Triggers = [.. revive.Pack.Simulation.Triggers.Where(row => row.Talent != CombatMedic), rule, .. more] } };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        var compiled = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
        var item = pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains(CombatMedic)));
        return ReviveFight(compiled, skill, duration: 40, change: build => build.WithEquipment(item.Slot, item.ID)
            .WithTalentSelection(item.Slot, item.TalentSlots.First(slot => slot.Choices.Contains(CombatMedic)).ID, CombatMedic));
    }

    private static SimTriggerDefinition ReviveRule(SimStatGate? below = null, SimStatGate? atLeast = null) =>
        new() { Talent = CombatMedic, Key = "combat_medic_reviving", Kind = "buff", On = "revive", Duration = 30, WhileStatBelow = below, WhileStatAtLeast = atLeast };

    [Fact]
    public void ARuleHearsTheHivesRevive()
    {
        // The player goes down with the hive out and is up 2.9 s later; a 30 s buff on the revive runs from then, to the fight's end: the
        // enemy's fire downs the player again with the hive spent, which ends it.
        var result = CombatMedicFight(ReviveRule());
        var revived = Assert.Single(result.FirstFightEvents, e => e.Kind == DummyEventKind.Revived).Time;
        var end = result.FirstFightEvents.Last(e => e.Kind == DummyEventKind.Downed).Time;
        Assert.True(end < revived + 30);
        Assert.Equal(end - revived, result.TimedTriggerUptime["combat_medic_reviving"].Seconds, 9);
    }

    [Fact]
    public void AStatBelowGateIsTheComplementOfAtLeast()
    {
        // The build's skill tier is below 6, so the rule below 6 fires and the one at 6 doesn't; below its own tier, it doesn't either.
        static double Seconds(DummyFightResult result) => result.TimedTriggerUptime["combat_medic_reviving"].Seconds;
        var tier = new SimStatGate { Stat = "skill_tier", Value = 6 };
        Assert.True(Seconds(CombatMedicFight(ReviveRule(below: tier))) > 0);
        Assert.Equal(0, Seconds(CombatMedicFight(ReviveRule(atLeast: tier))));
        Assert.Equal(0, Seconds(CombatMedicFight(ReviveRule(below: tier with { Value = -1 }))));
    }

    [Fact]
    public void TheKeyHoldsFromTheDownToAfterTheRevive()
    {
        // Combat Medic's resistance as two rules on its key: from the down until the revive cancels it, and 5 s from the revive. The key
        // holds from the down at 4.25 s to 5 s after the revive at 7.15 s, and the pack's +50% damage resistance halves the downed pool's hits.
        var whileDown = ReviveRule() with { On = "downed", Duration = 60, CancelOn = "revive" };
        var after = ReviveRule() with { Duration = 5 };
        var result = CombatMedicFight(whileDown, more: after);
        var down = result.FirstFightEvents.First(e => e.Kind == DummyEventKind.Downed).Time;
        var revived = Assert.Single(result.FirstFightEvents, e => e.Kind == DummyEventKind.Revived).Time;
        Assert.Equal(revived - down + 5, result.TimedTriggerUptime["combat_medic_reviving"].Seconds, 9);
        static double[] DownedHits(DummyFightResult fight, double from, double to) =>
            [.. fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.EnemyHit && e.Time > from && e.Time < to).Select(e => e.Damage)];
        var plain = CombatMedicFight(after);
        var held = DownedHits(result, down, revived);
        Assert.NotEmpty(held);
        Assert.Equal(DownedHits(plain, down, revived).Select(damage => damage * 0.5), held, (x, y) => Math.Abs(x - y) < 1e-9);
    }

    [Fact]
    public void WithoutARevivingSkillTheRuleIsNamed()
    {
        var result = CombatMedicFight(ReviveRule(), skill: "skill_assault_turret");
        Assert.Equal(0, result.TimedTriggerUptime["combat_medic_reviving"].Seconds);
        Assert.Contains(result.Limitations, note => note.StartsWith("No skill in this fight revives the player, so these never react to a down or a revive", StringComparison.Ordinal));
    }
}
