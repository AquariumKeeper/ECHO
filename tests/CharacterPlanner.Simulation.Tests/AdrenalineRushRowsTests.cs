using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Adrenaline Rush's committed rows, on ShadeTech's figures (ADRENALINE_RUSH_HANDOFF.md): its bonus armor is granted every 5 s while enemies are within 10 m.</summary>
public sealed class AdrenalineRushRowsTests : FightTests
{
    private const string Rush = "gear_talent_adrenaline_rush", Perfect = "gear_talent_perfect_adrenaline_rush", Active = "adrenaline_rush_active", Stacks = "adrenaline_rush_stacks";

    // The committed pack with the bonus on for as long as an enemy is near, as before these rows: one grant.
    private static readonly Lazy<CompiledPackExpressions> Before = new(() =>
    {
        var pack = CommittedPack().Pack;
        var rows = pack.Simulation.Triggers;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with
            { Triggers = [.. rows.Select(row => row.Key == Active ? rows.Single(count => count.Talent == row.Talent && count.Key == Stacks) with { Key = Active, Max = 0, AtLeast = 1 } : row)] }
        }).Compiled);
    });

    // An ACR, five Gila Guard pieces and a backpack, with armor cores: 1.764 million armor.
    private static BuildSnapshot Armored(string talent)
    {
        var pack = CommittedPack().Pack;
        var build = Equip(pack, "primary_weapon_acr");
        var backpack = talent == Perfect ? pack.Items.First(item => item.Slot == "backpack" && item.TalentSlots.Any(slot => slot.Choices.Contains(Perfect))).ID : "backpack_gila_guard_backpack";
        foreach (var (slot, item) in new[] { ("mask", "mask_gila_guard_mask"), ("backpack", backpack), ("chest", "chest_gila_guard_chest"), ("gloves", "gloves_gila_guard_gloves"),
            ("holster", "holster_gila_guard_holster"), ("knees", "knees_gila_guard_kneepads") })
        { build = build.WithEquipment(slot, item).WithAttributeRoll(slot, "core_1", new AttributeRoll("armor_gear_core", 170_000)); }
        return talent.Length > 0 ? build.WithTalentSelection("backpack", "talent", talent) : build;
    }

    private static DummyFightResult Fight(CompiledPackExpressions pack, string talent, string difficulty, string hits, int enemies, double distance, int iterations = 200) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, Armored(talent), Context.Add("enemy_target", "1").Add("enemy_difficulty", difficulty).Add("enemy_hit_rate", hits),
            new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                EnemiesAtOnce = enemies,
                Distance = distance,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    // Seconds until the player goes down: without the talent, with the one grant, and with these rows.
    [InlineData(Rush, "4", "50", 3, 6, 5.0, 7.3, 10.5)]
    [InlineData(Perfect, "4", "50", 3, 6, 5.0, 7.7, 12.1)]
    [InlineData(Rush, "4", "25", 5, 6, 6.1, 8.9, 16.3)]
    [InlineData(Perfect, "4", "25", 5, 6, 6.1, 9.4, 21.7)]
    [InlineData(Rush, "4", "50", 2, 6, 7.8, 10.2, 17.1)]
    [InlineData(Perfect, "4", "50", 2, 6, 7.8, 10.5, 20.4)]
    [InlineData(Rush, "4", "25", 3, 20, 11.0, 11.0, 11.0)]
    public void ItKeepsThePlayerUpAsLongAsShadeTechFound(string talent, string difficulty, string hits, int enemies, double distance, double none, double once, double again)
    {
        double Down(CompiledPackExpressions pack, string worn)
        {
            var incoming = Fight(pack, worn, difficulty, hits, enemies, distance).Incoming!;
            Assert.Equal(1, incoming.DownedFraction);
            return Math.Round(incoming.TimeToDown!.Mean, 1);
        }
        Assert.Equal((none, once, again), (Down(CommittedPack(), ""), Down(Before.Value, talent), Down(CommittedPack(), talent)));
    }

    [Theory]
    [InlineData(Rush, "1", "50", 24.1)]
    [InlineData(Perfect, "1", "50", 25.1)]
    [InlineData(Rush, "4", "25", 15.6)]
    [InlineData(Perfect, "4", "25", 16.4)]
    public void FireBelowTheGrantsNoLongerDownsThePlayer(string talent, string difficulty, string hits, double once)
    {
        Assert.Equal(once, Math.Round(Fight(Before.Value, talent, difficulty, hits, 3, 6).Incoming!.TimeToDown!.Mean, 1));
        var now = Fight(CommittedPack(), talent, difficulty, hits, 3, 6, iterations: 40);
        Assert.Equal(0, now.Incoming!.DownedFraction);
        // 60% of maximum armor (Perfect 69%) on every fifth second from the first, whatever is left of the last; the kills in between give none.
        var grants = now.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.BonusArmorGranted).ToArray();
        Assert.Equal(Enumerable.Range(0, 12).Select(index => 1d + 5 * index), grants.Select(entry => entry.Time));
        var armor = BuildResolver.Resolve(CommittedPack(), Armored(talent), Context).Calculation.Stats["character_armor"];
        Assert.All(grants, entry => Assert.Equal(armor * 3 * (talent == Perfect ? 0.23 : 0.2), entry.Damage, 1d));
        Assert.Contains(now.FirstFightEvents, entry => entry.Kind == DummyEventKind.Kill);
    }

    [Fact]
    public void WithoutFireNothingChanges()
    {
        DummyFightResult Run(CompiledPackExpressions pack) => DummyWeaponSimulator.RunAgainstTargets(pack, Armored(Rush), Context.Add("enemy_target", "1").Add("enemy_difficulty", "4"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 20, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(Run(Before.Value).TotalDps!.Mean, Run(CommittedPack()).TotalDps!.Mean);
    }
}
