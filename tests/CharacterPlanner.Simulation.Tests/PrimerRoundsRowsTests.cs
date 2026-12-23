using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Primer Rounds, from r255.candidate.1 (R255, ADR 0071): the Firestarter's talent cuts the burn resistance of each enemy it hits for 5 s, so a
/// burn put on meanwhile lasts 1.5 times as long. The fights reproduce ShadeTech's figures: the Firestarter and the Imperial Dynasty holster
/// (Dragon's Glare, 10% Status Effects), nothing else, on the dummy, random mode, seed 1, 180 s, driven, every shot hitting, no headshots.
/// </summary>
public sealed class PrimerRoundsRowsTests : FightTests
{
    private static DummyFightResult R255Fight(BuildSnapshot build, string inHand) =>
        DummyWeaponSimulator.Run(CommittedPack(), build, Context.SetItem(GamePack.WeaponSlotSelector, inHand).Add("enemy_target", "1")
            .Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_headshot_share", "0").Add("practical_hit_rate", "100"),
            new() { Duration = 180, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true },
            cancellationToken: TestContext.Current.CancellationToken);

    private static BuildSnapshot R255Build(bool talent = true)
    {
        // The CLI's default rolls, as ShadeTech's build carried them.
        var build = new[] { "sidearm_firestarter", "holster_imperial_dynasty" }.Aggregate(BuildSnapshot.Create(CommittedPack().Pack), CliEquip);
        return talent ? build : build.WithTalentSelection("sidearm", "talent", "");
    }

    [Fact]
    public void TheCommittedPackCarriesR255sRows()
    {
        var compiled = CommittedPack();
        var pack = compiled.Pack;
        var row = Assert.Single(pack.Simulation.HitResistanceCuts);
        Assert.Equal(new SimHitResistanceCut { Talent = "weapon_talent_primer_rounds", Status = "burning", Cut = "primer_rounds_burn_cut", Seconds = 5 }, row);
        Assert.Equal("0", pack.Stats.Single(stat => stat.ID == "primer_rounds_burn_cut").Formula);
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == "weapon_talent_primer_rounds").Coverage!.Status);
        // The stat reads 0.5 with the Firestarter in hand, 0 with another weapon.
        var build = Equip(pack, "sidearm_firestarter", "primary_weapon_police_m4");
        double Cut(string inHand) => BuildResolver.Resolve(compiled, build, Context.SetItem(GamePack.WeaponSlotSelector, inHand)).Calculation.Stats["primer_rounds_burn_cut"];
        Assert.Equal((0.5, 0.0), (Cut("sidearm"), Cut("primary_weapon")));
    }

    [Theory]
    [InlineData(true, "sidearm", 61.75, 25955.0, 483158.0)]
    [InlineData(false, "sidearm", 42.5, 17844.1, 475047.1)]
    public void PrimerRoundsLengthensDragonsGlareAsShadeTechFound(bool talent, string inHand, double burning, double status, double total)
    {
        var fight = R255Fight(R255Build(talent), inHand);
        Assert.Equal((burning, status, total), (Math.Round(fight.TargetStatusUptime["burning"].Seconds, 3), Math.Round(fight.StatusDps!.Mean, 1),
            Math.Round(fight.TotalDps!.Mean, 1)));
        Assert.Equal(talent, fight.Limitations.Any(note => note.StartsWith("Primer Rounds cuts the resistance to burning", StringComparison.Ordinal)));
    }

    [Fact]
    public void AnotherWeaponInHandCutsNothingAsShadeTechFound()
    {
        var build = CliEquip(R255Build(), "primary_weapon_police_m4");
        var fight = R255Fight(build, "primary_weapon");
        Assert.Equal((42.5, 17844.1, 392232.7), (Math.Round(fight.TargetStatusUptime["burning"].Seconds, 3), Math.Round(fight.StatusDps!.Mean, 1),
            Math.Round(fight.TotalDps!.Mean, 1)));
    }
}
