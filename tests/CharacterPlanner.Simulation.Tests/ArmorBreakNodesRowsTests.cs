using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Crisis Response and Fiery Response, which act as the player's armor breaks, on ShadeTech's figures (ARMOR_BREAK_NODES_HANDOFF.md).</summary>
public sealed class ArmorBreakNodesRowsTests : FightTests
{
    private const string Acr = "primary_weapon_acr", Stoner = "primary_weapon_stoner_lamg", Crisis = "demolitionist_crisis_response_tier_1", Fiery = "firewall_fiery_response_tier_1";

    // The build with the node's prerequisite, and the node itself if asked.
    private static BuildSnapshot Specialized(string node, bool taken, string weapon)
    {
        var tree = node[..node.IndexOf('_', StringComparison.Ordinal)];
        return FixedBuild(weapon, "mask_gila_guard_mask", "chest_gila_guard_chest", "backpack_gila_guard_backpack", "gloves_gila_guard_gloves", "holster_gila_guard_holster", "knees_gila_guard_kneepads")
            .WithSpecialization(tree).WithSpecializationNode($"{tree}_{tree}_tactical_link_tier_1", true).WithSpecializationNode(node, taken);
    }

    private static DummyFightResult Fight(BuildSnapshot build, double distance, string target, string hitRate, int fights = 40, ulong seed = 1) =>
        DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Context.SetItem("weapon_slot", "primary_weapon").Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", hitRate), new()
        {
            Duration = 120,
            Mode = SimulationMode.Random,
            Iterations = fights,
            Seed = seed,
            DriveSimpleBuffs = true,
            Distance = distance,
            IncludeIncoming = true,
            CaptureFirstFightEvents = fights == 1
        }, cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(Crisis, Stoner, 10, "4", "10", 388_445, 388_445)]
    [InlineData(Crisis, Stoner, 10, "4", "20", 236_050, 241_611)]
    [InlineData(Crisis, Stoner, 10, "6", "30", 154_433, 156_582)]
    [InlineData(Crisis, Acr, 10, "4", "20", 187_132, 188_708)]
    [InlineData(Crisis, Acr, 10, "6", "30", 111_405, 113_308)]
    [InlineData(Fiery, Acr, 4, "4", "20", 187_132, 228_032)]
    [InlineData(Fiery, Acr, 4, "6", "30", 111_405, 113_490)]
    [InlineData(Fiery, Acr, 10, "4", "20", 187_132, 187_132)]
    public void TheNodesAreAsShadeTechFound(string node, string weapon, double distance, string target, string hitRate, double without, double with)
    {
        double Total(bool taken) => Math.Round(Fight(Specialized(node, taken, weapon), distance, target, hitRate).TotalDps!.Mean);
        Assert.Equal((without, with), (Total(false), Total(true)));
    }

    /// <summary>
    /// A magazine armor breaks partway through has all its rounds again: 30 follow, whatever it had fired. A break during a reload (30 fired) changes nothing.
    /// </summary>
    [Theory]
    [InlineData(1, 30, 30)]
    [InlineData(4, 10, 20)]
    [InlineData(5, 14, 16)]
    [InlineData(6, 28, 2)]
    public void CrisisResponseRefillsTheMagazineAsArmorBreaks(ulong seed, int fired, int left)
    {
        (int Before, int After) Rounds(bool taken)
        {
            var events = Fight(Specialized(Crisis, taken, Acr), 10, "4", "20", 1, seed).FirstFightEvents;
            var broken = events.First(entry => entry.Kind == DummyEventKind.ArmorBreak).Time;
            var start = events.Where(entry => entry.Kind == DummyEventKind.ReloadCompleted && entry.Time <= broken).Select(entry => entry.Time).DefaultIfEmpty(0).Last();
            var end = events.First(entry => entry.Kind == DummyEventKind.ReloadStarted && entry.Time > broken).Time;
            var shots = events.Where(entry => entry.Kind == DummyEventKind.Shot && entry.Time >= start && entry.Time <= end).ToArray();
            return (shots.Count(entry => entry.Time <= broken), shots.Count(entry => entry.Time > broken));
        }
        Assert.Equal(((fired, left), (fired, 30)), (Rounds(false), Rounds(true)));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(5.5, false)]
    public void FieryResponseBurnsWithinFiveMetersOfABreak(double distance, bool burns)
    {
        var events = Fight(Specialized(Fiery, true, Acr), distance, "4", "20", 1).FirstFightEvents;
        var breaks = events.Where(entry => entry.Kind == DummyEventKind.ArmorBreak).Select(entry => entry.Time).ToArray();
        var ticks = events.Where(entry => entry.Kind == DummyEventKind.BurnTick).Select(entry => entry.Time).ToArray();
        Assert.NotEmpty(breaks);
        Assert.Equal(burns, ticks.Length > 0);
        Assert.All(ticks, tick => Assert.Contains(breaks, broken => tick > broken && tick <= broken + 7 + 1e-9));
    }
}
