using System.Collections.Immutable;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Sentinel's Subjugate and Blizzard's On My Mark in fights, on ShadeTech's figures (SENTINEL_BLIZZARD_HANDOFF.md).</summary>
public sealed class SubjugateRowsTests : FightTests
{
    private const string Seeker = "skill_blackout_seeker", Howl = "skill_the_howl", Leech = "skill_leech_hive", Gas = "skill_gas_bomber_drone", Trophy = "skill_trophy_system_drone", Trap = "skill_corrosive_trap",
        Turret = "skill_assault_turret";
    private static readonly string[] GilaGuard =
        ["mask_gila_guard_mask", "chest_gila_guard_chest", "backpack_gila_guard_backpack", "gloves_gila_guard_gloves", "holster_gila_guard_holster", "knees_gila_guard_kneepads"];

    private static DummyFightResult Skills(string first, string second, string target, string talent, int iterations, string setting = "0", double duration = 120, CompiledPackExpressions? pack = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack ?? CommittedPack(),
            FixedBuild(["primary_weapon_sentinel", .. GilaGuard]).WithTalentSelection("primary_weapon", "talent", talent)
                .WithActiveSkillSelection("skill_slot_1", first).WithActiveSkillSelection("skill_slot_2", second),
            Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", "10").Add("subjugate_assumed_stacks", setting),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = true,
                Distance = 10,
                IncludeSkills = true,
                IncludeIncoming = true,
                SkillUse = second.Length == 0 ? ImmutableDictionary<string, SkillUseCondition>.Empty : ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_2", new())
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(Seeker, Howl, "4", "0", 464_734, 558_514, 0.91, 0.90)]
    [InlineData(Seeker, Howl, "6", "0", 554_836, 701_411, 0.91, 0.90)]
    [InlineData(Leech, Gas, "4", "0", 488_743, 559_692, 0.80, 0.47)]
    [InlineData(Howl, Trophy, "4", "0", 454_733, 514_805, 0.70, 0.60)]
    [InlineData(Seeker, Trap, "4", "0", 461_566, 502_586, 0.83, 0.17)]
    // The setting at 1 holds a stack all fight, above the 60% the fight counts.
    [InlineData(Howl, Turret, "4", "1", 500_865, 552_050, 0.60, 0)]
    public void SubjugateIsAsShadeTechFound(string first, string second, string target, string setting, double without, double with, double one, double two)
    {
        var result = Skills(first, second, target, "weapon_talent_subjugate", 40, setting);
        double Up(string key) => Math.Round(result.TimedTriggerUptime[key].Fraction, 2);
        Assert.Equal((without, with, one, two), (Math.Round(Skills(first, second, target, "", 40, setting).TotalDps!.Mean), Math.Round(result.TotalDps!.Mean), Up("subjugate_one_stack"), Up("subjugate_two_stacks")));
    }

    /// <summary>Using the Seeker takes 12 s off The Howl's cooldown, so its second use comes 24.2 s in and not 36.2 s.</summary>
    [Theory]
    [InlineData(24, 1, 1)]
    [InlineData(25, 1, 2)]
    [InlineData(36, 1, 2)]
    [InlineData(37, 2, 2)]
    public void ADeployShortensTheOtherCooldown(double duration, double without, double with)
    {
        double Uses(string talent) => Skills(Seeker, Howl, "4", talent, 1, duration: duration).SkillUses["skill_slot_2"].Uses;
        Assert.Equal((without, with), (Uses(""), Uses("weapon_talent_subjugate")));
    }

    /// <summary>Marks add 10% each beyond the first, on every shot. Against enemies that die, a total above what kills one is lost.</summary>
    [Theory]
    [InlineData("", "3", 1.2)]
    [InlineData("4", "2", 1.004)]
    [InlineData("4", "3", 1.009)]
    [InlineData("4", "5", 1.312)]
    public void OnMyMarkAddsForEachMarkedEnemy(string target, string marked, double gain)
    {
        double Total(string enemies)
        {
            var context = Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("on_my_mark_enemies", enemies);
            DummyFightOptions options = new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 40, Seed = 1, DriveSimpleBuffs = true, Distance = 10 };
            var build = FixedBuild("primary_weapon_blizzard");
            return (target.Length == 0
                ? DummyWeaponSimulator.Run(CommittedPack(), build, context, options, cancellationToken: TestContext.Current.CancellationToken)
                : DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, context.Add("enemy_target", target), options, cancellationToken: TestContext.Current.CancellationToken)).TotalDps!.Mean;
        }
        Assert.Equal(gain, Math.Round(Total(marked) / Total("1"), 3));
    }

    // The committed pack as before R290: Subjugate's stack rules hear every skill, and the first needs two Guardian skills.
    private static CompiledPackExpressions Gated()
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Key switch
                {
                    "subjugate_one_stack" => rule with { OnlySkills = [], WhileStatAtLeast = new() { Stat = "guardian_skills_equipped", Value = 2 } },
                    "subjugate_two_stacks" => rule with { OnlySkills = [] },
                    _ => rule
                })]
            }
        }).Compiled);
    }

    /// <summary>One Guardian skill counts its stack in fights since R290, two count as before, and none counts nothing (R290_HANDOFF.md).</summary>
    [Theory]
    [InlineData(Howl, Turret, 500_865, 530_829, 0.60)]
    [InlineData(Seeker, Turret, 507_671, 550_743, 0.83)]
    [InlineData(Gas, Turret, 514_676, 545_984, 0.67)]
    [InlineData(Trophy, Turret, 497_633, 515_057, 0.33)]
    [InlineData(Leech, Turret, 517_698, 533_408, 0.33)]
    [InlineData(Trap, Turret, 498_084, 506_898, 0.17)]
    [InlineData(Howl, "", 454_733, 477_720, 0.60)]
    [InlineData(Turret, "skill_striker_drone", 610_486, 610_486, 0)]
    [InlineData(Seeker, Howl, 558_514, 558_514, 0.91)]
    public void OneGuardianSkillCountsItsStack(string first, string second, double before, double after, double one)
    {
        var result = Skills(first, second, "4", "weapon_talent_subjugate", 40);
        Assert.Equal((before, after, one), (Math.Round(Skills(first, second, "4", "weapon_talent_subjugate", 40, pack: Gated()).TotalDps!.Mean), Math.Round(result.TotalDps!.Mean),
            Math.Round(result.TimedTriggerUptime["subjugate_one_stack"].Fraction, 2)));
    }
}
