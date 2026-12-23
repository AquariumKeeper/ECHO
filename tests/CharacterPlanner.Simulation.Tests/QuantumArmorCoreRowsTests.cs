using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Quantum's factor from the armor cores, from r260.candidate.1 (R260): the cut leaves 35% less 5% for each armor core, so 30% with one and
/// 5% with six. The fights reproduce ShadeTech's figures: the Firestarter in hand; the 5.11 Tactical mask, or all six 5.11 pieces, each with
/// a 170,000 armor core and nothing else; one level-10 Quantum on the mask or none; 300 fights of 180 s, random mode, seed 1, driven, at
/// Normal, the enemy hitting half its shots.
/// </summary>
public sealed class QuantumArmorCoreRowsTests : FightTests
{
    private static BuildSnapshot R260Build(int cores, bool quantum)
    {
        var pack = CommittedPack().Pack;
        var build = BuildSnapshot.Create(pack).WithEquipment("sidearm", "sidearm_firestarter");
        foreach (var item in FiveElevenSix.Take(cores).Select(id => pack.Items.Single(candidate => candidate.ID == id)))
        { build = build.WithEquipment(item.Slot, item.ID).WithAttributeRoll(item.Slot, "core_1", new AttributeRoll("armor_gear_core", 170000)); }
        return quantum ? WithAugment(build, "augment_quantum", "mask") : build;
    }

    [Fact]
    public void TheCommittedPackCarriesR260sFactorStat()
    {
        var compiled = CommittedPack();
        var row = Assert.Single(compiled.Pack.Simulation.TakenCuts);
        Assert.Equal(("quantum_taken_factor", 0.3), (row.FactorStat, row.Factor));
        double Factor(int cores) => Math.Round(BuildResolver.Resolve(compiled, R260Build(cores, false), Context).Calculation.Stats["quantum_taken_factor"], 6);
        Assert.Equal((0.35, 0.3, 0.05), (Factor(0), Factor(1), Factor(6)));
    }

    [Theory]
    [InlineData(1, false, 10.16, 8.47, 12.00, 36)]
    [InlineData(1, true, 10.95, 8.61, 13.69, 38.78)]
    [InlineData(6, false, 38.22, 34.45, 42.07, 135)]
    [InlineData(6, true, 42.52, 37.13, 48.57, 150.31)]
    public void QuantumFollowsTheArmorCoresAsShadeTechFound(int cores, bool quantum, double down, double p5, double p95, double hits)
    {
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), R260Build(cores, quantum), Context.SetItem(GamePack.WeaponSlotSelector, "sidearm")
            .Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "50"),
            new() { Duration = 180, Mode = SimulationMode.Random, Iterations = 300, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true },
            cancellationToken: TestContext.Current.CancellationToken);
        var incoming = fight.Incoming!;
        var at = incoming.TimeToDown!;
        // R260's handoff rounded the CLI's three places to two (48.5647 showed as 48.565, given as 48.57); the same rounding is kept.
        static double Two(double value) => Math.Round(Math.Round(value, 3), 2, MidpointRounding.AwayFromZero);
        Assert.Equal((down, p5, p95, hits), (Two(at.Mean), Two(at.P5), Two(at.P95), Two(incoming.Hits)));
    }
}
