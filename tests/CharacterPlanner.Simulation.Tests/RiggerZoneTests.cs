using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0045 on the Achilles Pulse: with Tend and Befriend's committed rule (R191), a use's own zone mark takes its slot's bonus (the set's
/// achilles_pulse_damage_bonus), and as the 10 s end the mark is read again without it, while it lasts on (Rigger's three pieces lengthen it).
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    [Fact]
    public void AZoneMarkLosesItsSlotsBonusAsTheBonusEnds()
    {
        var zones = ZonePack();
        // An enemy nobody kills, so the mark lasts its time.
        GamePack WithRule(bool rule) => zones.Pack with
        {
            Stats = [.. zones.Pack.Stats.Select(stat => stat.ID == "enemy_target_health" ? stat with { Formula = "1000000000000", Max = null } : stat)],
            Simulation = zones.Pack.Simulation with
            {
                // The plain run leaves the rule out, so its setting (off) counts.
                Triggers = rule ? zones.Pack.Simulation.Triggers : [.. zones.Pack.Simulation.Triggers.Where(trigger => trigger.Talent != "gear_talent_tend_and_befriend")]
            }
        };
        var pieces = zones.Pack.Sets.Single(set => set.ID == "gear_set_rigger").Items;
        DummyEvent[] Shots(bool rule)
        {
            var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(WithRule(rule)).Compiled);
            var build = Equip(pack.Pack, ["primary_weapon_acr", .. pieces]).WithActiveSkillSelection("skill_slot_1", "skill_achilles_pulse");
            return ZoneShots(ZoneTargets(pack, build, duration: 12));
        }
        var driven = Shots(true);
        var plain = Shots(false);
        // The mark outlasts the bonus (11.5 s with the set's 15% skill duration): zone hits between 10 s and its end deal the plain run's amounts, those
        // before 10 s none of them, being more.
        var reference = plain.Where(shot => shot.Time is > 0.5 and < 10).Select(shot => Math.Round(shot.Damage, 3)).ToHashSet();
        var after = driven.Where(shot => shot.Time is > 10 and < 11.4).ToArray();
        Assert.NotEmpty(after);
        Assert.All(after, shot => Assert.Contains(Math.Round(shot.Damage, 3), reference));
        Assert.All(driven.Where(shot => shot.Time is > 0.5 and < 10), shot => Assert.DoesNotContain(Math.Round(shot.Damage, 3), reference));
    }
}
