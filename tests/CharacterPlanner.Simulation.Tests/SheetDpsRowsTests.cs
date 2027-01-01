using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Each skill's average DPS on the sheet, which Build DPS and Build Time to Kill add up, on ShadeTech's figures (SHEET_DPS_HANDOFF.md, R297), and against
/// the damage a fight deals. Seven skills had no average before, and the owner chose to count them (2027-01-01).
/// </summary>
public sealed class SheetDpsRowsTests : FightTests
{
    private const string Acr = "primary_weapon_acr";

    private static BuildSnapshot Alone(string skill, bool tierSix)
    {
        var build = FixedBuild(Acr, "mask_badger_tuff_mask", "chest_badger_tuff_chest", "backpack_badger_tuff_backpack", "gloves_badger_tuff_gloves",
            "holster_badger_tuff_holster", "knees_badger_tuff_kneepads").WithActiveSkillSelection("skill_slot_1", skill);
        return tierSix ? SixCoreSlots.Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1))) : build;
    }

    private static System.Collections.Immutable.ImmutableDictionary<string, string> Settings(double shellInterval = 2) => Context.SetItem("weapon_slot", "primary_weapon")
        .SetItem("artillery_shell_interval_seconds", shellInterval.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static Dictionary<string, double> Outputs(string skill, bool tierSix, double shellInterval = 2) =>
        BuildResolver.Resolve(CommittedPack(), Alone(skill, tierSix), Settings(shellInterval)).ActiveSkillPreviews["skill_slot_1"].Outputs.ToDictionary(output => output.Id, output => output.Value);

    /// <summary>The average at tier 0 and tier 6, before the rows (0 where there was none) and after.</summary>
    [Theory]
    [InlineData("skill_artillery_turret", 109_498, 109_498, -1, -1)]
    [InlineData("skill_incinerator_turret", 35_393, 44_832, 75_506, 95_641)]
    [InlineData("skill_stinger_hive", 24_132, 34_312, 86_977, 100_320)]
    [InlineData("skill_striker_drone", 0, 205_283, 0, 451_623)]
    [InlineData("skill_gas_bomber_drone", 0, 43_820, 0, 53_932)]
    [InlineData("skill_bombardier_drone", 0, 42_572, 0, 62_784)]
    [InlineData("skill_leech_hive", 0, 31_107, 0, 155_832)]
    [InlineData("skill_blackout_seeker", 0, 16_591, 0, 33_181)]
    [InlineData("skill_shrapnel_trap", 0, 5_440, 0, 52_220)]
    [InlineData("skill_corrosive_trap", 0, 1_397, 0, 10_059)]
    public void EachAverageIsAsShadeTechFound(string skill, double before, double after, double sixBefore, double sixAfter)
    {
        double Of(bool six) => Math.Round(Outputs(skill, six).GetValueOrDefault("assumed_cycle_dps"));
        Assert.Equal(after, Of(false));
        if (sixAfter >= 0) { Assert.Equal(sixAfter, Of(true)); }
        Assert.True(before <= after && sixBefore <= sixAfter);
    }

    /// <summary>R297: a shell's bleed counts until it ends or the next shell lands.</summary>
    [Theory]
    [InlineData(2, 109_498, 109_498)]
    [InlineData(7, 95_672, 95_672)]
    [InlineData(10, 90_537, 82_005)]
    [InlineData(15, 84_612, 66_235)]
    public void ArtilleryShellsFurtherApartThanTheirBleedAreAsShadeTechFound(double interval, double before, double after)
    {
        Assert.Equal(after, Math.Round(Outputs("skill_artillery_turret", false, interval)["assumed_cycle_dps"]));
        Assert.True(before >= after);
    }

    /// <summary>The sheet's average is what the skill deals a second in a fight, over whole uses after the first. A use's length is the one its fight rule gives.</summary>
    [Theory]
    [InlineData("skill_artillery_turret", 2)]
    [InlineData("skill_artillery_turret", 10)]
    [InlineData("skill_incinerator_turret")]
    [InlineData("skill_stinger_hive")]
    [InlineData("skill_striker_drone")]
    [InlineData("skill_gas_bomber_drone")]
    [InlineData("skill_bombardier_drone")]
    [InlineData("skill_leech_hive")]
    [InlineData("skill_blackout_seeker")]
    [InlineData("skill_shrapnel_trap")]
    [InlineData("skill_corrosive_trap")]
    public void EachAverageIsWhatAFightDeals(string skill, double interval = 2)
    {
        foreach (var six in new[] { false, true })
        {
            var of = Outputs(skill, six, interval);
            var use = skill switch
            {
                "skill_artillery_turret" => ((of["charge_capacity"] - 1) * interval) + 2,
                "skill_stinger_hive" => of["sting_window_seconds"],
                "skill_gas_bomber_drone" => 1.5,
                "skill_bombardier_drone" => ((of["deployable_capacity"] - 1) * .375) + .75,
                "skill_leech_hive" => ((of["charge_capacity"] - 1) * .5) + 2,
                "skill_shrapnel_trap" or "skill_corrosive_trap" => of["duration_seconds"] + 2,
                "skill_blackout_seeker" => 0,
                _ => of["duration_seconds"]
            };
            var cycle = use + of["cooldown_seconds"];
            var uses = Math.Floor(600 / cycle);
            var fight = DummyWeaponSimulator.Run(CommittedPack(), Alone(skill, six), Settings(interval),
                new() { Duration = uses * cycle, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, IncludeSkills = true, CaptureFirstFightEvents = true }, TestContext.Current.CancellationToken);
            Assert.True(uses >= 2);
            var dealt = fight.FirstFightEvents.Where(entry => entry.Kind is DummyEventKind.SkillImpact or DummyEventKind.SkillTick && entry.Time >= cycle - 1e-6 && entry.Time < (uses * cycle) - 1e-6).Sum(entry => entry.Damage);
            Assert.Equal(of["assumed_cycle_dps"], dealt / ((uses - 1) * cycle), of["assumed_cycle_dps"] * 1e-4);
        }
    }

    /// <summary>Six Aegis pieces, an ACR and a Striker Drone: Build DPS was 345,767 and Build Time to Kill 81.6 s. Increased Threat comes with two pieces.</summary>
    [Fact]
    public void ABuildWithAStrikerDroneIsAsShadeTechFound()
    {
        foreach (var (set, name) in new[] { ("aegis", "Aegis"), ("foundry_bulwark", "Foundry Bulwark") })
        {
            var pieces = CommittedPack().Pack.Sets.Single(entry => entry.ID == "gear_set_" + set).Items;
            var build = FixedBuild([Acr, .. pieces]).WithActiveSkillSelection("skill_slot_1", "skill_striker_drone");
            var resolved = BuildResolver.Resolve(CommittedPack(), build, Settings().SetItem("enemy_difficulty", "4").SetItem("enemy_target", "6"));
            Assert.Equal(1.5, resolved.Calculation.Stats["increased_threat"], 9);
            if (set != "aegis") { continue; }
            double Of(string id) => resolved.BuildOutputs.Single(output => output.Id == id).Value;
            Assert.Equal(551_050, Of("build_dps"), 0);
            Assert.Equal(52.1, Of("build_time_to_kill"), 1);
        }
    }
}
