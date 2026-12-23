using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static BuildSnapshot Augmented(GamePack pack, string weapon, params (string Slot, string Augment)[] augments)
    {
        var build = Equip(pack, "primary_weapon_acr");
        foreach (var (slot, augment) in augments)
        {
            var item = slot == "primary_weapon" ? pack.Items.Single(entry => entry.ID == weapon)
                : pack.Items.First(entry => entry.Slot == slot && !entry.Tags.Contains("exotic"));
            build = build.WithEquipment(slot, item.ID).WithPrototype(slot, new(item.ID, augment, 10));
        }
        return build;
    }
}

/// <summary>What fights say of Prototype augments (ADR 0068).</summary>
public sealed class PrototypeAugmentTests : FightTests
{
    private static DummyFightResult AugmentedFight(string activity, RotationOptions? rotation, params (string Slot, string Augment)[] augments) =>
        AugmentedFight(activity, rotation, true, augments);

    private static DummyFightResult AugmentedFight(string activity, RotationOptions? rotation, bool driven, params (string Slot, string Augment)[] augments)
    {
        var pack = CommittedPack();
        return DummyWeaponSimulator.RunAgainstTargets(pack, Augmented(pack.Pack, "primary_weapon_acr", augments),
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").SetItem("prototype_activity", activity),
            new() { Duration = 10, Iterations = 1, Mode = SimulationMode.Random, DriveSimpleBuffs = driven, Rotation = rotation }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("augment_echo", "This fight can't play the Echo augment")]
    [InlineData("augment_paradox", "This fight can't play Rounds Returned per Shot, from the Paradox augment")]
    public void AnAugmentAFightCannotPlayIsNamed(string augment, string message)
    {
        // Without talent triggers; with them, the pack's rows play it (r244.candidate.1).
        var refusal = Assert.Throws<SimulationException>(() => AugmentedFight("0", null, false, ("mask", augment)));
        Assert.Equal(("shot-mechanic-unsupported", message), (refusal.Code, refusal.Message));
        Assert.True(AugmentedFight("0", null, ("mask", augment)).ShotsFired > 0);
        // A normalized activity turns augments off.
        Assert.True(AugmentedFight("1", null, false, ("mask", augment)).ShotsFired > 0);
    }

    [Fact]
    public void AnAugmentNothingReadsIsNoted()
    {
        const string Start = "These Prototype augments do nothing in fights: ";
        static string[] Notes(DummyFightResult result) => [.. result.Limitations.Where(note => note.StartsWith(Start, StringComparison.Ordinal))];
        // Trapper's status duration and Entropy's health are read; Amalgam's row plays it in driven fights (r246.candidate.1), and only there.
        Assert.Equal([Start + "Anomaly"], Notes(AugmentedFight("0", null, ("mask", "augment_anomaly"), ("chest", "augment_trapper"), ("primary_weapon", "augment_amalgam"), ("gloves", "augment_entropy"))));
        Assert.Equal([Start + "Amalgam, Anomaly"], Notes(AugmentedFight("0", null, false, ("mask", "augment_anomaly"), ("chest", "augment_trapper"), ("primary_weapon", "augment_amalgam"), ("gloves", "augment_entropy"))));
        // Synesthesia's row plays it in driven fights (r244.candidate.1), and only there. Atomize is read only by Toxic Delivery's and
        // Explosive Delivery's rows (r248.candidate.1), which a build without those talents doesn't have.
        Assert.Equal([Start + "Quantum, Atomize"], Notes(AugmentedFight("0", new("secondary_weapon", WeaponSwapMode.WhenEmpty, 0.5),
            ("mask", "augment_quantum"), ("knees", "augment_synesthesia"), ("secondary_weapon", "augment_atomize"))));
        Assert.Equal([Start + "Quantum, Synesthesia, Atomize"], Notes(AugmentedFight("0", new("secondary_weapon", WeaponSwapMode.WhenEmpty, 0.5), false,
            ("mask", "augment_quantum"), ("knees", "augment_synesthesia"), ("secondary_weapon", "augment_atomize"))));
        Assert.Empty(Notes(AugmentedFight("1", null, ("mask", "augment_anomaly"))));
        Assert.Empty(Notes(AugmentedFight("0", null)));
    }
}
