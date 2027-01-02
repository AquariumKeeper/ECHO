namespace CharacterPlanner.Simulation.Tests;

/// <summary>Weapons whose base stats now come from the current game files, on ShadeTech's figures (WEAPON_BASES_HANDOFF.md).</summary>
public sealed class WeaponBasesRowsTests : FightTests
{
    [Theory]
    [InlineData("primary_weapon_froth", 10, "4", 259_200)]
    [InlineData("primary_weapon_froth", 10, "6", 279_400)]
    // 475,723 and 607,789 in ShadeTech's table, before Sheriff had its locked muzzle (weapon-sockets.candidate.1).
    [InlineData("primary_weapon_sheriff", 10, "4", 488_047)]
    [InlineData("primary_weapon_sheriff", 10, "6", 629_376)]
    [InlineData("primary_weapon_achilles", 10, "4", 290_800)]
    [InlineData("primary_weapon_achilles", 10, "6", 333_003)]
    [InlineData("primary_weapon_bittersweet", 10, "4", 433_460)]
    [InlineData("sidearm_regulus", 10, "4", 315_416)]
    [InlineData("primary_weapon_baker_s_dozen", 10, "4", 346_394)]
    [InlineData("primary_weapon_baker_s_dozen", 10, "6", 401_126)]
    [InlineData("primary_weapon_dread_edict", 10, "4", 581_605)]
    [InlineData("primary_weapon_bluescreen", 10, "4", 493_135)]
    [InlineData("primary_weapon_police_ump_45", 19, "4", 306_869)]
    [InlineData("primary_weapon_sweet_dreams", 12, "4", 378_769)]
    public void TheWeaponsAreAsShadeTechFound(string weapon, double distance, string target, double expected) =>
        Assert.Equal(expected, Math.Round(DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), FixedBuild(weapon),
            Context.SetItem("weapon_slot", weapon.StartsWith("sidearm", StringComparison.Ordinal) ? "sidearm" : "primary_weapon").Add("enemy_target", target)
                .Add("enemy_difficulty", "1").Add("practical_headshot_share", "30"), new()
                {
                    Duration = 60,
                    Mode = SimulationMode.Random,
                    Iterations = 40,
                    Seed = 1,
                    DriveSimpleBuffs = true,
                    Distance = distance
                }, cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean));
}
