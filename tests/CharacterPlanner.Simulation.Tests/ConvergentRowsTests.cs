using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>August's Convergent and Technophobia in fights, on ShadeTech's figures (Y8S4_WEAPONS_HANDOFF.md).</summary>
public sealed class ConvergentRowsTests : FightTests
{
    private const string August = "primary_weapon_august";
    private static readonly string[] GilaGuard =
        ["mask_gila_guard_mask", "chest_gila_guard_chest", "backpack_gila_guard_backpack", "gloves_gila_guard_gloves", "holster_gila_guard_holster", "knees_gila_guard_kneepads"];

    private static DummyFightResult Fight(string weapon, string talent, string target, int iterations, string hitRate = "70", string headshots = "25", bool three = false, bool mechanical = false, bool turret = false, string enemyHits = "0")
    {
        var build = FixedBuild([weapon, .. three ? GilaGuard : []]).WithTalentSelection("primary_weapon", "talent", talent);
        if (turret) { build = build.WithActiveSkillSelection("skill_slot_1", "skill_assault_turret"); }
        var context = Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_difficulty", "1").Add("enemy_hit_rate", enemyHits)
            .SetItem("practical_hit_rate", hitRate).SetItem("practical_headshot_share", headshots);
        if (mechanical) { context = context.Add("target_mechanical", "true"); }
        DummyFightOptions options = new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = iterations,
            Seed = 1,
            DriveSimpleBuffs = true,
            Distance = 10,
            IncludeSkills = turret,
            IncludeIncoming = three || turret,
            EnemiesAtOnce = three ? 3 : null
        };
        return target.Length == 0
            ? DummyWeaponSimulator.Run(CommittedPack(), build, context, options, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, context.Add("enemy_target", target), options, cancellationToken: TestContext.Current.CancellationToken);
    }

    // Three at once wear six Gila Guard pieces, and the enemies hit 10% of the time; elsewhere they don't hit.
    [Theory]
    [InlineData("", "70", "25", false, 40, 436_319, 510_671, 0.49)]
    [InlineData("", "100", "25", false, 40, 625_409, 784_351, 0.72)]
    [InlineData("1", "70", "25", false, 40, 264_229, 274_376, 0.32)]
    [InlineData("4", "70", "25", false, 60, 376_723, 412_191, 0.38)]
    [InlineData("4", "70", "60", false, 40, 453_714, 512_352, 0.40)]
    [InlineData("4", "70", "25", true, 40, 226_218, 244_104, 0.19)]
    [InlineData("5", "70", "25", false, 40, 423_294, 470_011, 0.40)]
    [InlineData("6", "100", "60", false, 40, 757_985, 1_034_804, 0.67)]
    public void ConvergentIsAsShadeTechFound(string target, string hitRate, string headshots, bool three, int iterations, double without, double with, double up)
    {
        DummyFightResult Run(string talent) => Fight(August, talent, target, iterations, hitRate, headshots, three, enemyHits: three ? "10" : "0");
        var result = Run("weapon_talent_convergent");
        Assert.Equal((without, with, up), (Math.Round(Run("").TotalDps!.Mean), Math.Round(result.TotalDps!.Mean), Math.Round(result.TimedTriggerUptime["convergent_active"].Fraction, 2)));
    }

    // Its share of a fight against enemies that die is less than its 30%: the time between them doesn't shrink.
    [Theory]
    [InlineData("", false, 1.3)]
    [InlineData("4", false, 1.25)]
    [InlineData("4", true, 1.22)]
    public void TechnophobiaRaisesDamageToMachines(string target, bool turret, double gain)
    {
        double Total(string talent, bool mechanical) => Fight("primary_weapon_acr", talent, target, 40, mechanical: mechanical, turret: turret).TotalDps!.Mean;
        var plain = Total("", false);
        Assert.Equal((plain, plain), (Total("weapon_talent_technophobia", false), Total("", true)));
        Assert.Equal(gain, Math.Round(Total("weapon_talent_technophobia", true) / plain, 2));
    }
}
