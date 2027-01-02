using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// The owner's call (2026-12-06, after R214): an impact held in a kill's gap until the next enemy arrives (2026-11-26) brings its use's own
/// status with it, run as the use would from the arrival, where the use stopped applying it in the gap.
/// </summary>
public sealed class HeldImpactStatusTests : FightTests
{
    private static DummyFightResult FirestarterFight(double retarget, string? talent = null, double first = 4)
    {
        // Enemies resist nothing here, so the burn runs its full 4 s (R269's rows shorten it on these).
        var compiled = UnresistedPack.Value;
        var build = Equip(compiled.Pack, ["primary_weapon_acr"]).WithActiveSkillSelection("skill_slot_1", "skill_firestarter_chem_launcher");
        if (talent is not null)
        {
            var item = compiled.Pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains(talent)));
            build = build.WithEquipment(item.Slot, item.ID).WithTalentSelection(item.Slot, item.TalentSlots.First(slot => slot.Choices.Contains(talent)).ID, talent);
        }
        return DummyWeaponSimulator.RunAgainstTargets(compiled, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "11").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0")
                .Add("practical_headshot_share", "0"),
            new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = true,
                CaptureFirstFightEvents = true,
                SkillUse = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.AfterSeconds, Seconds = first })
            }, retarget, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void AnImpactHeldInAKillsGapBringsItsBurn()
    {
        // The Firestarter's first use waits to 4 s, so its second deploys at 34 s, just after a kill at 33.95 s. With a 1 s retarget the next
        // enemy comes at 34.95 s: the impact waits for it, and the burn runs its 4 s from there. That's the same burn as with a 0.01 s
        // retarget, whose enemy is there before the use.
        var held = FirestarterFight(1);
        var arrival = held.FirstFightEvents.Single(e => e.Kind == DummyEventKind.TargetArrived).Time;
        var kill = held.FirstFightEvents.Single(e => e.Kind == DummyEventKind.Kill).Time;
        Assert.InRange(34, kill, arrival);
        Assert.Contains(arrival, held.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact).Select(e => e.Time));
        var ticks = held.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillTick && e.Time > 30).ToArray();
        Assert.NotEmpty(ticks);
        // Its first batch ends 0.1 s after the arrival, or at a whole second before that, where batches are cut.
        Assert.InRange(ticks.Min(e => e.Time), arrival + 1e-9, arrival + 0.1 + 1e-9);
        Assert.Equal(arrival + 4, ticks.Max(e => e.Time), 9);
        var inTime = FirestarterFight(0.01);
        Assert.True(inTime.FirstFightEvents.Single(e => e.Kind == DummyEventKind.TargetArrived).Time < 34);
        var inTimeTicks = inTime.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillTick && e.Time > 30).ToArray();
        Assert.Equal(inTimeTicks.Sum(e => e.Damage), ticks.Sum(e => e.Damage), 6);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ASpacedImpactHeldInAGapAppliesItsStatusOnceFromTheArrival(double retarget)
    {
        // The Artillery Turret's shells, each putting its bleed on, against enemies of target 1 that die fast: several shells land in gaps and
        // are held. Each held shell's bleed is one application from the arrival, never earlier, so the fight runs through and no bleed tick
        // lands while an enemy is dead.
        var compiled = CommittedPack();
        var build = Equip(compiled.Pack, ["primary_weapon_acr"]).WithActiveSkillSelection("skill_slot_1", "skill_artillery_turret");
        var result = DummyWeaponSimulator.RunAgainstTargets(compiled, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, CaptureFirstFightEvents = true },
            retarget, TestContext.Current.CancellationToken);
        var events = result.FirstFightEvents;
        var arrivals = events.Where(e => e.Kind == DummyEventKind.TargetArrived).Select(e => e.Time).ToArray();
        Assert.Contains(events, e => e.Kind == DummyEventKind.SkillImpact && arrivals.Contains(e.Time));
        foreach (var kill in events.Where(e => e.Kind == DummyEventKind.Kill).Select(e => e.Time))
        {
            var next = arrivals.Where(time => time > kill).DefaultIfEmpty(double.PositiveInfinity).Min();
            Assert.DoesNotContain(events, e => e.Kind == DummyEventKind.SkillTick && e.Damage > 0 && e.Time > kill + 1e-9 && e.Time < next - 1e-9);
        }
    }

    /// <summary>A held shell's bleed is cut into the same ticks whether or not the fight has time for another shell. A random sweep found it (seed 931158).</summary>
    [Fact]
    public void AHeldShellsTicksAreTheSameHoweverLongTheFight()
    {
        var compiled = CommittedPack();
        var build = Equip(compiled.Pack, ["primary_weapon_acr"]).WithActiveSkillSelection("skill_slot_1", "skill_artillery_turret");
        (double, double)[] Ticks(double duration, double until) =>
        [
            .. DummyWeaponSimulator.RunAgainstTargets(compiled, build,
                Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "4").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
                new() { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, CaptureFirstFightEvents = true },
                1.5, TestContext.Current.CancellationToken).FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillTick && e.Time < until - 1e-6).Select(e => (Math.Round(e.Time, 6), Math.Round(e.Damage, 3)))
        ];
        for (var duration = 2.5; duration < 40; duration += 0.5) { Assert.Equal(Ticks(60, duration), Ticks(duration, duration)); }
    }

    [Fact]
    public void AHeldBurnIsAnApplicationRulesHear()
    {
        // Shock and Awe's 20 s from each use's burn: the held use's burn is an application too, so the key holds 40 s, not the first use's 20.
        // (The 30 s cooldown puts the third use past the fight's end.)
        var result = FirestarterFight(1, "gear_talent_shock_and_awe");
        Assert.Equal(40, result.TimedTriggerUptime["shock_and_awe_active"].Seconds, 9);
    }
}
