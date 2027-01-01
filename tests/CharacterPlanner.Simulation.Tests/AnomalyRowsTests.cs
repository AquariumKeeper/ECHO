using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static BuildSnapshot R247Build(string copies)
    {
        var build = R227Build("primary_weapon_police_m4").WithActiveSkillSelection("skill_slot_1", "skill_assault_turret")
            .WithActiveSkillSelection("skill_slot_2", "skill_explosive_sticky_bomb");
        foreach (var slot in copies switch { "mask" => ["mask"], "seven" => AugmentSlots, _ => Array.Empty<string>() })
        { build = build.WithPrototype(slot, new(build.Equipment[slot], "augment_anomaly", 10)); }
        return build;
    }
}

/// <summary>
/// ADR 0068's Anomaly row, from r247.candidate.1 (R247). The fights reproduce ShadeTech's figures: the M4 and 5.11 Tactical's six pieces with
/// the Assault Turret and the Explosive Sticky Bomb, a level-10 Anomaly on the mask or on all seven items, random mode, seed 1, 120 s, driven,
/// at Normal, every shot hitting, no headshots, against one normal enemy at a time under enemy fire.
/// </summary>
public sealed class AnomalyRowsTests : FightTests
{
    private static DummyFightResult R247Fight(BuildSnapshot build, string hits) =>
        DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Context.Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0")
            .Add("prototype_activity", "0").Add("enemy_target", "3").Add("enemy_hit_rate", hits),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, IncludeSkills = true, IncludeIncoming = true },
            cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void TheCommittedPackCarriesR247sRow()
    {
        var row = Assert.Single(CommittedPack().Pack.Simulation.SkillDamageHeals);
        Assert.Equal(("augment_anomaly", "augment_anomaly", 2d), (row.Augment, row.Share, row.AgentDelay));
        Assert.Equal(["skill_oxidizer_chem_launcher", "skill_corrosive_trap"], row.Except);
        Assert.Equal(["skill_assault_turret", "skill_sniper_turret", "skill_striker_drone"], row.Agents);
    }

    [Theory]
    [InlineData("3", "", 540, 50, 59250, 335952, 477807, 0, 0)]
    [InlineData("3", "mask", 540, 50, 59250, 335952, 477807, 452293, 0)]
    [InlineData("3", "seven", 540, 50, 59250, 335952, 477807, 477807, 0)]
    [InlineData("50", "", 90, 9, 13968, 59726, 930000, 0, 1)]
    [InlineData("50", "mask", 95, 9, 15167, 63645, 1011042, 81042, 14)]
    [InlineData("50", "seven", 177, 16, 22110, 112728, 1992986, 1062986, 18)]
    public void AnomalyReproducesShadeTechsFigures(string hits, string copies, double shots, double kills, double skill, double total, double taken, double armor, double breaks)
    {
        var fight = R247Fight(R247Build(copies), hits);
        var incoming = fight.Incoming!;
        Assert.Equal((shots, kills, skill, total), (fight.ShotsFired, fight.Kills, Math.Round(fight.SkillDps!.Total.Mean), Math.Round(fight.TotalDps!.Mean)));
        Assert.Equal((taken, armor, 0d, breaks), (Math.Round(incoming.DamageTaken), Math.Round(incoming.ArmorRepaired), incoming.HealthRepaired, incoming.ArmorBreaks));
    }

    [Theory]
    [InlineData("", 13.3, 19.2)]
    [InlineData("mask", 14.4, 20.9)]
    [InlineData("seven", 29.2, 37.7)]
    public void AnomalyKeepsThePlayerStandingAsShadeTechFound(string copies, double firstBreak, double down)
    {
        var incoming = R247Fight(R247Build(copies), "50").Incoming!;
        Assert.Equal((firstBreak, down), (Math.Round(incoming.TimeToFirstArmorBreak!.Mean, 1), Math.Round(incoming.TimeToDown!.Mean, 1)));
    }

    [Fact]
    public void EmpathicResolveHearsAnomalysHeals()
    {
        // The owner's call of 2026-12-13 (R247): each heal is a repair of the player's own, which Empathic Resolve hears below full armor.
        // Without Anomaly the build repairs nothing, so the buff never comes.
        DummyFightResult Fight(string copies) => R247Fight(R247Build(copies).WithTalentSelection("chest", "talent", "gear_talent_empathic_resolve"), "50");
        Assert.Equal(0, Fight("").TimedTriggerUptime["empathic_resolve_self_repair"].Seconds);
        var healed = Fight("mask");
        Assert.True(healed.Incoming!.ArmorRepaired > 0);
        Assert.True(healed.TimedTriggerUptime["empathic_resolve_self_repair"].Seconds > 5);
        Assert.Contains(healed.Limitations, note => note.StartsWith("The Anomaly augment heals", StringComparison.Ordinal) &&
            note.EndsWith("Talents on the player's repairs hear each heal (Empathic Resolve, below full armor)", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("skill_striker_drone", 230901, 23.2)]
    [InlineData("skill_corrosive_trap", 0, 14.3)]
    public void TheStrikerIsAnAgentAndTheTrapsCloudDoesntHeal(string skill, double armor, double down)
    {
        // SKILL_LISTS_HANDOFF.md: 200 fights, enemies landing 25% of their shots. Before, 250,575 and 23.9 s, and 13,246 and 14.9 s.
        var build = R266M4Bare().WithEquipment("mask", "mask_n_5_11_tactical_mask").WithActiveSkillSelection("skill_slot_1", skill);
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build.WithPrototype("mask", new(build.Equipment["mask"], "augment_anomaly", 10)),
            Context.Add("enemy_target", "3").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "25"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 200, Seed = 1, DriveSimpleBuffs = true, IncludeSkills = true, IncludeIncoming = true },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((armor, down), (Math.Round(fight.Incoming!.ArmorRepaired), Math.Round(fight.Incoming.TimeToDown!.Mean, 1)));
    }

    [Theory]
    [InlineData("skill_assault_turret", 1054409, 82635, 20.9)]
    [InlineData("skill_sniper_turret", 2125746, 118640, 21.3)]
    [InlineData("skill_stinger_hive", 1287927, 84439, 21.0)]
    // ShadeTech's 2,172,495 and 118,132 had a shell's bleed on enemies no shell had hit yet.
    [InlineData("skill_artillery_turret", 2191031, 124097, 21.3)]
    [InlineData("skill_oxidizer_chem_launcher", 308053, 0, 19.2)]
    // ShadeTech's 19.2 s was before a burn stopped the enemy's fire (R276).
    [InlineData("skill_incinerator_turret", 958017, 0, 28.1)]
    [InlineData("skill_gas_bomber_drone", 514921, 0, 19.2)]
    [InlineData("skill_explosive_seeker_mine", 796347, 0, 19.2)]
    public void EachSkillAloneHealsAsShadeTechFound(string skill, double damage, double armor, double down)
    {
        var build = R227Build("primary_weapon_police_m4").WithActiveSkillSelection("skill_slot_1", skill);
        build = build.WithPrototype("mask", new(build.Equipment["mask"], "augment_anomaly", 10));
        var fight = R247Fight(build, "50");
        var incoming = fight.Incoming!;
        Assert.Equal((damage, armor, down), (Math.Round(fight.SkillDps!.Total.Mean * 120), Math.Round(incoming.ArmorRepaired), Math.Round(incoming.TimeToDown!.Mean, 1)));
    }
}
