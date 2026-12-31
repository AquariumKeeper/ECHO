using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>The Cooldown mod rolls of the Sniper Turret and the Mender Seeker, on ShadeTech's figures (SKILL_ROLLS_HANDOFF.md).</summary>
public sealed class SkillRollsRowsTests : FightTests
{
    private static readonly string[] GearSlots = ["mask", "chest", "backpack", "gloves", "holster", "knees"];
    private static readonly string[] GilaGuard = ["mask_gila_guard_mask", "chest_gila_guard_chest", "backpack_gila_guard_backpack", "gloves_gila_guard_gloves", "holster_gila_guard_holster", "knees_gila_guard_kneepads"];

    private static DummyFightResult Fight(string skill, (string Slot, string Choice, double Roll)[] mods, bool tierSix, double duration, string difficulty, string hitRate)
    {
        var build = FixedBuild(["primary_weapon_acr", .. GilaGuard]).WithActiveSkillSelection("skill_slot_1", skill);
        build = mods.Aggregate(build, (next, mod) => next.WithSkillMod("skill_slot_1", skill, mod.Slot, new(mod.Choice, mod.Roll)));
        if (tierSix) { build = GearSlots.Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1))); }
        return DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Context.SetItem("weapon_slot", "primary_weapon")
            .Add("enemy_target", "6").Add("enemy_difficulty", difficulty).Add("enemy_hit_rate", hitRate), new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 40,
                Seed = 1,
                DriveSimpleBuffs = true,
                Distance = 10,
                IncludeSkills = true,
                IncludeIncoming = true
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>A shorter cycle pays when another turret fits before the fight ends: a lot in 60 s at tier 0, nothing at tier 6.</summary>
    [Theory]
    [InlineData(false, 60, 0, 94_294, 445_182)]
    [InlineData(false, 60, .075, 106_685, 461_150)]
    [InlineData(true, 60, 0, 325_262, 666_916)]
    [InlineData(true, 60, .075, 325_262, 666_916)]
    [InlineData(false, 180, 0, 82_481, 429_892)]
    [InlineData(false, 180, .075, 83_267, 430_830)]
    [InlineData(true, 180, 0, 317_711, 659_293)]
    [InlineData(true, 180, .075, 320_130, 660_762)]
    public void TheSniperTurretIsAsShadeTechFound(bool tierSix, double duration, double roll, double skillDps, double total)
    {
        var result = Fight("skill_sniper_turret", roll > 0 ? [("targeting", "targeting_cooldown", roll)] : [], tierSix, duration, "1", "10");
        Assert.Equal((skillDps, total), (Math.Round(result.SkillDps!.Total.Mean), Math.Round(result.TotalDps!.Mean)));
    }

    /// <summary>The Mender's cooldown starts when its mine ends, and the mine can last 180 s, so both rolls at their highest change none of these fights.</summary>
    [Theory]
    [InlineData(false, 60, "4", "10")]
    [InlineData(true, 60, "4", "20")]
    [InlineData(false, 180, "1", "30")]
    [InlineData(true, 180, "1", "30")]
    public void TheMendersRollsChangeNoneOfTheseFights(bool tierSix, double duration, string difficulty, string hitRate)
    {
        var (plain, rolled) = (Fight("skill_mender_seeker_mine", [], tierSix, duration, difficulty, hitRate),
            Fight("skill_mender_seeker_mine", [("payload", "payload_cooldown", .06), ("drive", "drive_cooldown", .06)], tierSix, duration, difficulty, hitRate));
        Assert.Equal((plain.TotalDps!.Mean, plain.Incoming!.ArmorBreaks, plain.Incoming.DownedFraction), (rolled.TotalDps!.Mean, rolled.Incoming!.ArmorBreaks, rolled.Incoming.DownedFraction));
    }
}
