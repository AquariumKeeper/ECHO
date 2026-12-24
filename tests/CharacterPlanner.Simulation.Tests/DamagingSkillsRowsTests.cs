using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0070's rows, from r251.candidate.1 (R251), r252.candidate.1 (R252: the traps' cooldowns) and r253.candidate.1 (R253: the Shrapnel's
/// early end, the Bombardier's agent following its run): the Striker
/// Drone, Bombardier Drone, Shrapnel Trap and Corrosive Trap. The fights reproduce ShadeTech's figures: the Police M4 and 5.11 Tactical's six
/// pieces, a Skill Tier core in each (tier 6), one skill, random mode, seed 1, 60 s unless given, driven,
/// with skills, under enemy fire at a 0% hit rate, at Normal, against Elite Hunters, every shot hitting, no headshots. They came before R286's
/// half of explosive damage on Hunters, so these fights leave it out; ExplosiveAndTagTeamRowsTests has it.
/// </summary>
public sealed class DamagingSkillsRowsTests : FightTests
{
    private static BuildSnapshot R251Build(string skill) =>
        SixCoreSlots.Aggregate(R227Build("primary_weapon_police_m4").WithActiveSkillSelection("skill_slot_1", skill),
            (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1)));

    // R252's Overclock build: the same, the 5.11 backpack's talent Overclock.
    private static BuildSnapshot R252Overclock(string skill)
    {
        var backpack = CommittedPack().Pack.Items.Single(item => item.ID == "backpack_n_5_11_tactical_backpack");
        return R251Build(skill).WithTalentSelection(backpack.Slot, backpack.TalentSlots.Single(slot => slot.Choices.Contains(Overclock)).ID, Overclock);
    }

    private static DummyFightResult R251Fight(string skill, int? enemies = null, double? spacing = null, double duration = 60, BuildSnapshot? build = null) =>
        DummyWeaponSimulator.RunAgainstTargets(WithoutTargetFactors(), build ?? R251Build(skill),
            Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0"),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = true,
                CaptureFirstFightEvents = true,
                EnemiesAtOnce = enemies,
                EnemySpacing = spacing
            },
            cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void TheCommittedPackCarriesR251ToR253sRows()
    {
        var rules = CommittedPack().Pack.Simulation.Skills.ToDictionary(rule => rule.Skill, StringComparer.Ordinal);
        var striker = rules["skill_striker_drone"];
        Assert.Equal(("assumed_firing_dps", "duration_seconds", "cooldown_seconds", true, "live"), (striker.Rate, striker.Window, striker.Cooldown, striker.CooldownFromEnd, striker.RateRead));
        var bombardier = rules["skill_bombardier_drone"];
        Assert.Equal(("explosion_damage", "deployable_capacity", "assumed_bomb_interval_seconds", "assumed_bomb_spacing_meters"),
            (bombardier.Impact, bombardier.Impacts, bombardier.ImpactInterval, bombardier.ImpactSpacing));
        Assert.Equal(("radius_meters", "area_full_meters", 0.5, 0.5, true, 0.75), (bombardier.Area, bombardier.AreaFull, bombardier.AreaEdge, bombardier.ImpactDelay, bombardier.CooldownFromEnd, bombardier.EndDelay));
        var shrapnel = rules["skill_shrapnel_trap"];
        Assert.Equal(("damage", "assumed_stuck_mines_per_enemy", "assumed_stick_radius_meters", "assumed_stuck_mine_radius_meters", 1.75),
            (shrapnel.Impact, shrapnel.Impacts, shrapnel.ImpactsWithin, shrapnel.Area, shrapnel.ImpactDelay));
        var corrosive = rules["skill_corrosive_trap"];
        Assert.Equal(("damage", "assumed_cloud_ticks", "assumed_cloud_tick_seconds", "radius_meters", false, ""),
            (corrosive.Impact, corrosive.Impacts, corrosive.ImpactInterval, corrosive.Area, corrosive.ArmorOnly, corrosive.AreaFull));
        // R252: each trap's cooldown starts at its end, its duration plus 2 s.
        foreach (var trap in new[] { shrapnel, corrosive })
        { Assert.Equal((true, "duration_seconds", 2d), (trap.CooldownFromEnd, trap.Lasts, trap.EndDelay)); }
        // R253: the Shrapnel ends 2.6 s after landing when its stuck mines take its capacity.
        Assert.Equal(("deployable_capacity", 2.6), (shrapnel.Capacity, shrapnel.FullEnd));
        Assert.Equal(("", 0d), (corrosive.Capacity, corrosive.FullEnd));
    }

    [Theory]
    [InlineData("skill_striker_drone", "assumed_firing_dps", 514348.65)]
    [InlineData("skill_striker_drone", "duration_seconds", 180)]
    [InlineData("skill_bombardier_drone", "explosion_damage", 902526.4)]
    [InlineData("skill_bombardier_drone", "deployable_capacity", 9)]
    [InlineData("skill_bombardier_drone", "area_full_meters", 2.25)]
    [InlineData("skill_shrapnel_trap", "damage", 1061796.8)]
    [InlineData("skill_shrapnel_trap", "assumed_stuck_mines_per_enemy", 6)]
    [InlineData("skill_corrosive_trap", "damage", 127416)]
    [InlineData("skill_corrosive_trap", "assumed_cloud_ticks", 12)]
    public void TheFourSkillsOutputsAreShadeTechs(string skill, string output, double value)
    {
        var resolved = BuildResolver.Resolve(CommittedPack(), R251Build(skill), Context);
        var preview = resolved.ActiveSkillPreviews["skill_slot_1"];
        Assert.Equal(value, Math.Round(preview.Outputs.Single(entry => entry.Id == output).Value, 2), 2);
    }

    [Theory]
    [InlineData("skill_striker_drone", null, 465436.5)]
    [InlineData("skill_bombardier_drone", null, 90252.6)]
    [InlineData("skill_bombardier_drone", 3, 196623.0)]
    [InlineData("skill_shrapnel_trap", null, 106179.7)]
    [InlineData("skill_shrapnel_trap", 3, 212359.4)]
    [InlineData("skill_corrosive_trap", null, 25483.2)]
    public void TheFourSkillsFightAsShadeTechFound(string skill, int? enemies, double dps)
    {
        var fight = R251Fight(skill, enemies, enemies is null ? null : 3);
        Assert.Equal(dps, Math.Round(fight.SkillDps!.Total.Mean, 1));
    }

    [Theory]
    [InlineData("skill_shrapnel_trap", 68957.5, new[] { 1.75, 123.75 })]
    [InlineData("skill_corrosive_trap", 16988.8, new[] { 0d, 152 })]
    public void EachTrapsCooldownStartsAtItsEndAsShadeTechFound(string skill, double dps, double[] first)
    {
        // R252's 180 s figures: a trap's next use comes its duration, 2 s and its cooldown after the last (r251: 73,446.0 and 25,483.2).
        var fight = R251Fight(skill, duration: 180);
        Assert.Equal(dps, Math.Round(fight.SkillDps!.Total.Mean, 1));
        Assert.Equal(first, UseStarts(fight, "skill_slot_1").Select(time => Math.Round(time, 6)));
    }

    [Theory]
    [InlineData(2, 318539.0, new[] { 1.75, 64.35, 126.95 })]
    [InlineData(3, 176966.1, new[] { 1.75, 123.75 })]
    public void AShrapnelTrapEndsEarlyWhenItsMinesTakeItsCapacityAsShadeTechFound(double spacing, double dps, double[] mines)
    {
        // R253: 3 enemies at once, 180 s. 2 m apart all three are in reach: 18 mines take the 15, the trap ends 2.6 s after landing, a use
        // every 62.6 s (r252: 186,501.2). 3 m apart the first use reaches 2 (12 mines), so it lasts; the next, at 122 s, reaches all three.
        var fight = R251Fight("skill_shrapnel_trap", 3, spacing, duration: 180);
        Assert.Equal(dps, Math.Round(fight.SkillDps!.Total.Mean, 1));
        Assert.Equal(mines, fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact).Select(e => Math.Round(e.Time, 6)));
    }

    [Fact]
    public void TheBombardiersAgentHoldsOverclocksKeyAsShadeTechFound()
    {
        // R253: Overclock on the 5.11 backpack, the Bombardier's agent from each first landing to the drone's death (3.25 s at tier 6) and
        // the 5 s linger: 8.25 + 8.25 + 2 s over 60 s (r252: 14 s, r251: 0 s), its uses at 0, 28.75 and 57.5 s. Each run's damage starts with
        // its fourth bomb, 1.625 s in: the three before land out of reach.
        var fight = R251Fight("skill_bombardier_drone", build: R252Overclock("skill_bombardier_drone"));
        Assert.Equal(18.5, AgentSeconds(fight), 6);
        Assert.Equal([1.625, 30.375, 59.125], UseStarts(fight, "skill_slot_1").Select(time => Math.Round(time, 6)));
    }

    [Fact]
    public void ABombardierRunReachesTwoBombsWorthOfOneEnemy()
    {
        // R251's trace: the middle bomb of nine lands whole on the enemy being shot, its two neighbours 4.5 m away at the edge's half.
        var impacts = R251Fight("skill_bombardier_drone").FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact && e.Time < 4).Select(e => Math.Round(e.Damage)).ToArray();
        Assert.Equal([0d, 0, 0, 451263, 902526, 451263, 0, 0, 0], impacts);
    }
}
