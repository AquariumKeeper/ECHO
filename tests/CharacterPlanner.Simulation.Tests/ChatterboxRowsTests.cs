using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0069's first row, from r243.candidate.1 (R243): The Chatterbox's kill refills half its magazine. The fights reproduce ShadeTech's
/// figures (random mode, seed 1, 120 s, driven, with talent triggers and enemy fire that never lands, at Normal, every shot hitting, no
/// headshots), on The Chatterbox and 5.11 Tactical's six pieces, without skills.
/// </summary>
public sealed class ChatterboxRowsTests : FightTests
{
    private const string IncessantChatter = "weapon_talent_incessant_chatter";

    private static CompiledPackExpressions WithoutChatterboxRefill()
    {
        var pack = CommittedPack().Pack;
        var changed = pack with { Simulation = pack.Simulation with { Triggers = pack.Simulation.Triggers.RemoveAll(row => row.Talent == IncessantChatter && row.Grant == "magazine_share") } };
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult R243Fight(string target, bool three, CompiledPackExpressions? pack = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack ?? CommittedPack(), R227Build("primary_weapon_the_chatterbox"),
            Context.Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0"),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                EnemiesAtOnce = three ? 3 : null,
                EnemySpacing = three ? 2 : null,
                Distance = three ? 10 : null
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void TheCommittedPackCarriesR243sRow()
    {
        var pack = CommittedPack().Pack;
        var row = Assert.Single(pack.Simulation.Triggers, row => row.Talent == IncessantChatter && row.Grant == "magazine_share");
        Assert.Equal(("chatterbox_refill_event", "kill", "buff", 0.001, 0.5), (row.Key, row.On, row.Kind, row.Duration, row.GrantAmount));
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == IncessantChatter).Coverage!.Status);
    }

    [Theory]
    // Normal enemies take about 11 shots and each kill puts 25 back, so the magazine never empties; Incessant Chatter's stacks, counted as a
    // reload ends, never come, and three at once fight as one at a time does.
    [InlineData("1", false, false, 283146, 692, 11, 64)]
    [InlineData("1", false, true, 314115, 767, 0, 71)]
    [InlineData("1", true, false, 336235, 820, 13, 76)]
    [InlineData("1", true, true, 314115, 767, 0, 71)]
    // Elites take about 70 shots, so reloads go on and each kill saves part of one.
    [InlineData("5", false, false, 482573, 1126, 18, 16)]
    [InlineData("5", false, true, 499210, 1166, 16, 16)]
    [InlineData("5", true, false, 686849, 1603, 26, 23)]
    [InlineData("5", true, true, 712865, 1663, 24, 23)]
    public void TheChatterboxsRefillReproducesShadeTechsFigures(string target, bool three, bool refill, double dps, double shots, double reloads, double kills)
    {
        var fight = R243Fight(target, three, refill ? null : WithoutChatterboxRefill());
        Assert.Equal((dps, shots, reloads, kills), (Math.Round(fight.WeaponDps.Mean), fight.ShotsFired, fight.Reloads, fight.Kills));
    }
}
