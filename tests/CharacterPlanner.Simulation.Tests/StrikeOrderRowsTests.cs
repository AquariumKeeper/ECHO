using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Forward Observer's Strike Order: its mark and its repair in fights, on ShadeTech's figures (Y8S4_GEAR_HANDOFF.md).</summary>
public sealed class StrikeOrderRowsTests : FightTests
{
    private const string Talent = "gear_talent_strike_order", Mark = "strike_order_mark_active", Mask = "mask_forward_observer";

    // The same pack, with the mask's talent left to the player's settings.
    private static readonly Lazy<CompiledPackExpressions> Without = new(() =>
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != Talent)],
                TakenFactors = [.. pack.Simulation.TakenFactors.Where(row => row.Key != Mark)]
            }
        }).Compiled);
    });

    private static DummyFightResult Fight(CompiledPackExpressions pack, string setup, string target, int iterations, bool marked = false)
    {
        var build = FixedBuild(["primary_weapon_acr", Mask, .. setup == "fire" ? new[] { "chest_wizard_s_vest", "gloves_touchdown_gloves" } : []]);
        if (setup == "ignited") { build = build.WithTalentSelection("primary_weapon", "talent", "weapon_talent_ignited"); }
        if (setup == "turret") { build = build.WithActiveSkillSelection("skill_slot_1", "skill_assault_turret"); }
        var context = Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_difficulty", "1").Add("enemy_hit_rate", setup == "fire" ? "30" : "0");
        if (marked) { context = context.Add(Mark, "true"); }
        DummyFightOptions options = new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = iterations,
            Seed = 1,
            DriveSimpleBuffs = true,
            Distance = 10,
            IncludeSkills = setup == "turret",
            IncludeIncoming = setup is "fire" or "three" or "turret",
            EnemiesAtOnce = setup == "three" ? 3 : null,
            EnemySpacing = setup == "three" ? 3 : null
        };
        return target.Length == 0
            ? DummyWeaponSimulator.Run(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.RunAgainstTargets(pack, build, context.Add("enemy_target", target), options, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("", "", 20, 406_210, 444_597)]
    [InlineData("", "1", 60, 258_443, 262_765)]
    [InlineData("", "4", 60, 358_183, 379_663)]
    [InlineData("three", "4", 40, 358_873, 380_912)]
    [InlineData("ignited", "4", 40, 377_720, 399_061)]
    [InlineData("turret", "4", 40, 416_051, 438_222)]
    [InlineData("fire", "4", 60, 93_380, 109_558)]
    public void TheMarkAndRepairAreAsShadeTechFound(string setup, string target, int iterations, double without, double with)
    {
        double Total(CompiledPackExpressions pack, bool marked = false) => Math.Round(Fight(pack, setup, target, iterations, marked).TotalDps!.Mean);
        // With the rules, the setting changes nothing.
        Assert.Equal((without, with, with), (Total(Without.Value), Total(CommittedPack()), Total(CommittedPack(), marked: true)));
    }
}
