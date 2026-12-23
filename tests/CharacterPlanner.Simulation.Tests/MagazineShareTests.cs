using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0069: a weapon talent's <c>magazine_share</c> grant puts a share of the magazine's rounds back on the weapon's own kill (Incessant
/// Chatter), before the fight decides on a reload, in whole rounds and never above the magazine as loaded.
/// </summary>
public sealed class MagazineShareTests : FightTests
{
    private static SimTriggerDefinition ShareRule(double share) => new()
    {
        Talent = "test_buff",
        Key = "buff",
        On = "kill",
        Kind = "buff",
        Duration = 0.001,
        Grant = "magazine_share",
        GrantAmount = share
    };

    private static DummyFightResult ShareFight((CompiledPackExpressions Pack, Core.Builds.BuildSnapshot Build) setup, double duration, RotationOptions? rotation = null) =>
        DummyWeaponSimulator.RunAgainstTargets(setup.Pack, rotation is null ? setup.Build : setup.Build.WithEquipment("secondary_weapon", "other"), Context,
            new() { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true, Rotation = rotation }, retargetDelay: 0,
            cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    // A magazine of four, a shot of 10 a second, and enemies of 30: every third shot kills. Half a magazine is two rounds back. The sixth shot
    // fires the last round and kills, so its two rounds come back before the fight decides to reload: eight shots to the first reload.
    [InlineData(0.5, 30, 8)]
    // Whole rounds only: 2.4 rounds are two, and 0.8 of one is none.
    [InlineData(0.6, 30, 8)]
    [InlineData(0.2, 30, 4)]
    // A round back every second shot: seven shots.
    [InlineData(0.25, 20, 7)]
    public void AKillPutsAShareOfTheMagazineBack(double share, int health, int shots)
    {
        var result = ShareFight(Boomerang(ShareRule(share), critChance: 0, magazine: 4, health: health), 20);
        var times = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Time).ToArray();
        var reload = result.FirstFightEvents.First(e => e.Kind == DummyEventKind.ReloadStarted).Time;
        Assert.Equal(shots, times.Count(time => time < reload));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1)]
    public void ItNeverTakesTheMagazineAboveItsSize(double share)
    {
        // Every shot kills for five shots, so the magazine of four stays full; then an enemy that never dies takes just four more.
        var setup = Boomerang(ShareRule(share), critChance: 0, magazine: 4, health: 10);
        var result = DummyWeaponSimulator.RunAgainstTargets(setup.Pack, setup.Build, Context,
            new() { Duration = 30, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true }, retargetDelay: 0,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, result.Reloads);
        Assert.Equal(30, result.FirstFightEvents.Count(e => e.Kind == DummyEventKind.Shot));
        // The same gun against enemies of 60: a kill on the sixth shot needs a reload first, whose four rounds are the cap the share fills to.
        var slow = ShareFight(Boomerang(ShareRule(share), critChance: 0, magazine: 4, health: 60), 40);
        var starts = slow.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ReloadStarted).Select(e => e.Time).ToArray();
        var shots = slow.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Time).ToArray();
        // Four shots, a reload, two to the kill (two rounds left), then the share's: half makes four, a whole magazine no more than four.
        Assert.Equal(4, shots.Count(time => time < starts[0]));
        Assert.Equal(6, shots.Count(time => time > starts[0] && time < starts[1]));
    }

    [Theory]
    [InlineData(1, false)]
    // Half of a magazine of one is no whole round.
    [InlineData(0.5, true)]
    public void UnderRotationAKillOnTheLastRoundKeepsTheWeaponInHand(double share, bool swaps)
    {
        var result = ShareFight(Boomerang(ShareRule(share), critChance: 0, magazine: 1, health: 10), 6, new("secondary_weapon"));
        Assert.Equal(swaps, result.FirstFightEvents.Any(e => e.Kind == DummyEventKind.SwapStarted));
    }

    [Fact]
    public void AStaticFightGivesNoneBack()
    {
        // Undriven fights run no talent rules: four shots, then the reload.
        var setup = Boomerang(ShareRule(0.5), critChance: 0, magazine: 4, health: 30);
        var result = DummyWeaponSimulator.RunAgainstTargets(setup.Pack, setup.Build, Context,
            new() { Duration = 20, Mode = SimulationMode.Random, Iterations = 1, CaptureFirstFightEvents = true }, retargetDelay: 0, cancellationToken: TestContext.Current.CancellationToken);
        var reload = result.FirstFightEvents.First(e => e.Kind == DummyEventKind.ReloadStarted).Time;
        Assert.Equal(4, result.FirstFightEvents.Count(e => e.Kind == DummyEventKind.Shot && e.Time < reload));
    }
}
