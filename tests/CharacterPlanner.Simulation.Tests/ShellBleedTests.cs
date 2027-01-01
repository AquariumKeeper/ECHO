using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Each Artillery Turret shell puts its bleed on the enemy it lands on, for one application from there. The bleed used to run on from the
/// first shell to the last, so it dealt on after lapsing when the shells were set further apart, and on an enemy no shell had hit.
/// </summary>
public sealed class ShellBleedTests : FightTests
{
    // The named enemy of the highest difficulty, never shot, outlives the fight.
    private const string Lasting = "7";

    private static DummyFightResult Fight(double interval, string target = Lasting, double retarget = 1, string? talent = null)
    {
        var compiled = UnresistedPack.Value;
        var build = Equip(compiled.Pack, ["primary_weapon_acr"]).WithActiveSkillSelection("skill_slot_1", "skill_artillery_turret");
        if (talent is not null)
        {
            var item = compiled.Pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains(talent)));
            build = build.WithEquipment(item.Slot, item.ID).WithTalentSelection(item.Slot, item.TalentSlots.First(slot => slot.Choices.Contains(talent)).ID, talent);
        }
        var context = Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").SetItem("artillery_shell_interval_seconds", interval.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .SetItem("practical_hit_rate", target == Lasting ? "0" : "100")
            .Add("enemy_target", target).Add("enemy_difficulty", target == Lasting ? "6" : "1").Add("enemy_hit_rate", "0");
        var options = new DummyFightOptions
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = true,
            IncludeSkills = true,
            CaptureFirstFightEvents = true
        };
        return DummyWeaponSimulator.RunAgainstTargets(compiled, build, context, options, retarget, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(2, 11)]
    [InlineData(7, 21)]
    [InlineData(10, 21)]
    [InlineData(10.3, 21)]
    [InlineData(25, 21)]
    public void ABleedLapsesBetweenShellsFurtherApartThanItLasts(double interval, double seconds)
    {
        // Three shells, whose bleed lasts 7 s. The next use is due 22 s after the last shell, so the first use's ticks are those before it.
        var result = Fight(interval);
        var shells = Times(result, DummyEventKind.SkillImpact)[..3];
        Assert.Equal([0, interval, 2 * interval], shells);
        var ticks = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillTick && e.Time < 2 * interval + 21).ToArray();
        Assert.All(ticks, tick => Assert.Contains(shells, shell => tick.Time > shell && tick.Time <= shell + 7 + 1e-9));
        Assert.Equal(shells[^1] + 7, ticks[^1].Time, 9);
        // The plan's rate: the bleed's 29,863 at Skill Tier 0 every half second.
        var one = Fight(2).FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillTick && e.Time <= 1 + 1e-9).Sum(e => e.Damage);
        Assert.Equal(one * seconds, ticks.Sum(e => e.Damage), 4);
    }

    [Fact]
    public void AnEnemyArrivingBetweenShellsBleedsFromTheNextOne()
    {
        var checkedArrivals = 0;
        foreach (var retarget in new[] { 0.3, 0.7, 1.1 })
        {
            var result = Fight(2, "5", retarget);
            var shells = Times(result, DummyEventKind.SkillImpact);
            var kills = Times(result, DummyEventKind.Kill);
            var ticks = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillTick && e.Damage > 0).Select(e => e.Time).ToArray();
            foreach (var arrival in Times(result, DummyEventKind.TargetArrived))
            {
                var dies = kills.Where(time => time >= arrival).DefaultIfEmpty(60).Min();
                var hit = shells.Where(time => time >= arrival && time <= dies).DefaultIfEmpty(double.PositiveInfinity).Min();
                Assert.DoesNotContain(ticks, time => time > arrival + 1e-9 && time < Math.Min(dies, hit) + 1e-9);
                if (hit > arrival && shells.Any(time => time < arrival && time > arrival - 2)) { checkedArrivals++; }
                if (hit < dies - 0.1) { Assert.Contains(ticks, time => time > hit && time <= hit + 0.1 + 1e-9); }
            }
        }
        Assert.True(checkedArrivals > 1, $"{checkedArrivals} enemies arrived between two shells");
    }

    [Fact]
    public void AShellAfterItsBleedLapsedIsANewApplication()
    {
        // Shock and Awe holds 20 s from a status going on: shells at 0, 25 and 50 s each put the bleed on anew, 20 + 20 + 9.9 s (the fight hears it as the first 0.1 s of bleed is dealt); at 2 s apart
        // the first use's three are one, and so are the second's from 26 s and the third's from 52 s.
        Assert.Equal(49.9, Fight(25, talent: "gear_talent_shock_and_awe").TimedTriggerUptime["shock_and_awe_active"].Seconds, 6);
        Assert.Equal(47.9, Fight(2, talent: "gear_talent_shock_and_awe").TimedTriggerUptime["shock_and_awe_active"].Seconds, 6);
    }
}
