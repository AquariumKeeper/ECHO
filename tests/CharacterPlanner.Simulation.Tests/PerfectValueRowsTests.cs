using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Four Perfect talents at the source's values on the committed pack (PERFECT_VALUES_HANDOFF.md's figures).</summary>
public sealed class PerfectValueRowsTests : FightTests
{
    private static BuildSnapshot Holding(BuildSnapshot build, string slot, string weapon)
    {
        var item = CommittedPack().Pack.Items.Single(entry => entry.ID == $"{slot}_{weapon}");
        build = build.WithEquipment(slot, item.ID);
        foreach (var core in item.AttributeSlots.Where(place => place.ID.StartsWith("core_", StringComparison.Ordinal)))
        {
            var id = core.Choices[0].AttributeID;
            build = build.WithAttributeRoll(slot, core.ID, new AttributeRoll(id, CommittedPack().Pack.Attributes.Single(entry => entry.ID == id).Max));
        }
        return build;
    }

    [Theory]
    // Before: 421,307 and 515,300; 304,314 and 353,311; 367,169 and 441,804; 330,350 and 390,435; 288,981 and 337,642.
    [InlineData("rock_n_roll", null, 437666, 538792)]
    [InlineData("new_reliable", null, 324491, 375219)]
    [InlineData("the_send_off", 20.0, 367169, 441804)]
    [InlineData("the_send_off", 30.0, 367169, 441804)]
    [InlineData("the_send_off", 40.0, 345878, 415686)]
    public void TheirWeaponsDealTheHandoffsFigures(string weapon, double? distance, double veteran, double elite)
    {
        var build = Holding(BuildSnapshot.Create(CommittedPack().Pack), "primary_weapon", weapon);
        foreach (var place in CommittedPack().Pack.Items.Single(entry => entry.ID == "primary_weapon_" + weapon).TalentSlots) { build = build.WithTalentSelection("primary_weapon", place.ID, place.Choices.Single()); }
        foreach (var (slot, piece) in new[] { ("backpack", "backpack"), ("chest", "chest"), ("gloves", "gloves"), ("holster", "holster"), ("knees", "kneepads"), ("mask", "mask") })
        { build = build.WithEquipment(slot, $"{slot}_gila_guard_{piece}"); }
        double Fight(string target) => Math.Round(DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Context.Add("enemy_target", target).Add("enemy_difficulty", "1"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 200, Seed = 1, DriveSimpleBuffs = true, Distance = distance },
            cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean);
        Assert.Equal((veteran, elite), (Fight("4"), Fight("6")));
    }
}
