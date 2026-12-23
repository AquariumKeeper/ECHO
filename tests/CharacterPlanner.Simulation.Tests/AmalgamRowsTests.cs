namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0068's Amalgam row, from r246.candidate.1 (R246). The fights reproduce ShadeTech's figures, set up as R244's (random mode, seed 1, 120 s,
/// driven, at Normal, every shot hitting, no headshots, a level-10 augment, the M4 and 5.11 Tactical's six pieces): against one normal or elite
/// enemy at a time with enemy fire at a 3% hit rate, or on the dummy.
/// </summary>
public sealed class AmalgamRowsTests : FightTests
{
    private static readonly string[] AmalgamStatuses = ["bleeding", "blinded", "burning", "disoriented", "disrupted", "shocked", "any"];

    [Fact]
    public void TheCommittedPackCarriesR246sRow()
    {
        var row = Assert.Single(CommittedPack().Pack.Simulation.HitStatuses);
        Assert.Equal(("augment_amalgam", "augment_amalgam", 5d), (row.Augment, row.ChanceStat, row.Every));
        Assert.Equal(AmalgamSix, row.Statuses.Select(entry => (entry.Status, entry.Duration)));
    }

    [Theory]
    [InlineData("3", false, 569, 18, 44, 129406, 35039270, 0.4, 0.4, 1.1, 3.3, 3.7, 1.1, 9.9)]
    [InlineData("3", true, 571, 19, 44, 168870, 35300412, 1.0, 3.0, 0.6, 1.1, 1.3, 1.5, 8.5)]
    [InlineData("5", false, 750, 25, 12, 889254, 44135798, 1.0, 7.4, 12.1, 12.9, 13.3, 17.5, 63.1)]
    [InlineData("5", true, 750, 25, 12, 1751963, 45000229, 15.9, 23.7, 11.6, 5.7, 17.6, 5.5, 75.8)]
    [InlineData("", false, 840, 28, 0, 1526332, 46848637, 10.0, 14.0, 14.0, 20.0, 30.0, 25.0, 89.1)]
    [InlineData("", true, 840, 28, 0, 2720852, 48043157, 30.0, 39.8, 14.0, 21.0, 42.2, 15.0, 116.7)]
    public void AmalgamReproducesShadeTechsFigures(string target, bool allSeven, double shots, double reloads, double kills, double status, double total, params double[] uptimes)
    {
        var build = R244Build("primary_weapon_police_m4", "augment_amalgam", allSeven);
        // The figures are from before enemies resisted statuses (R269).
        var fight = target.Length == 0 ? R244Fight(build, false) : R244Fight(build, true, target, UnresistedPack.Value);
        Assert.Equal((shots, reloads, kills, status, total), (fight.ShotsFired, fight.Reloads, fight.Kills, Over120(fight.StatusDps), Over120(fight.TotalDps)));
        Assert.Equal(uptimes, AmalgamStatuses.Select(name => Math.Round(fight.TargetStatusUptime.GetValueOrDefault(name)?.Seconds ?? 0, 1)));
        Assert.DoesNotContain(fight.Limitations, note => note.StartsWith("These Prototype augments do nothing in fights", StringComparison.Ordinal));
    }
}
