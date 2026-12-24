using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>A raised shield taking no damage for a time (<c>simulation.shieldImmunities</c>, Vanguard), as VANGUARD_SOURCE_REVIEW.md reads it.</summary>
public sealed class ShieldImmunityTests : FightTests
{
    private const string Vanguard = "gear_talent_vanguard", PerfectVanguard = "gear_talent_perfect_vanguard";
    private static readonly SimShieldImmunity Row = new() { Talent = Vanguard, Duration = 5, Every = 25 };

    private static CompiledPackExpressions PackWith(params SimShieldImmunity[] rows)
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with { Simulation = pack.Simulation with { ShieldImmunities = [.. rows] } }).Compiled);
    }

    private static DummyFightResult Fight(CompiledPackExpressions pack, string target, string difficulty, int iterations = 200, bool driven = true, bool shield = true, string talent = Vanguard)
    {
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_acr").WithActiveSkillSelection("skill_slot_1", "skill_crusader_shield")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21));
        foreach (var (slot, piece) in new[] { ("backpack", "backpack"), ("chest", "chest"), ("gloves", "gloves"), ("holster", "holster"), ("knees", "kneepads"), ("mask", "mask") })
        { build = build.WithEquipment(slot, $"{slot}_gila_guard_{piece}"); }
        if (talent == PerfectVanguard) { build = build.WithEquipment("chest", "chest_pointman"); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build.WithTalentSelection("chest", "talent", talent), Context.Add("enemy_target", target).Add("enemy_difficulty", difficulty),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = iterations, Seed = 1, DriveSimpleBuffs = driven, IncludeIncoming = true, IncludeShield = shield, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("4", "1", 180677, 63.7, 190702, 67.3)]
    [InlineData("6", "1", 233507, 68.9, 246836, 72.7)]
    [InlineData("4", "4", 44374, 13.6, 57895, 18.6)]
    [InlineData("6", "4", 43959, 14.3, 58515, 19.5)]
    public void VanguardGivesTheReviewsFigures(string target, string difficulty, double before, double downBefore, double after, double downAfter)
    {
        (double, double) Read(DummyFightResult fight) => (Math.Round(fight.TotalDps!.Mean), Math.Round(fight.Incoming!.TimeToDown!.Mean, 1));
        Assert.Equal((before, downBefore), Read(Fight(PackWith(), target, difficulty)));
        Assert.Equal((after, downAfter), Read(Fight(CommittedPack(), target, difficulty)));
    }

    [Fact]
    public void TheCommittedPackHasTheRowForBothTalents() =>
        Assert.Equal([Row, Row with { Talent = PerfectVanguard }], CommittedPack().Pack.Simulation.ShieldImmunities);

    [Theory]
    [InlineData("4", "1", 190702, 67.3)]
    [InlineData("6", "4", 58515, 19.5)]
    public void PerfectVanguardOnPointmanGivesTheSame(string target, string difficulty, double total, double down)
    {
        var fight = Fight(CommittedPack(), target, difficulty, talent: PerfectVanguard);
        Assert.Equal((total, down), (Math.Round(fight.TotalDps!.Mean), Math.Round(fight.Incoming!.TimeToDown!.Mean, 1)));
    }

    [Fact]
    public void OnlyADrivenFightWithAShieldAndTheTalentReadsIt()
    {
        double Dps(CompiledPackExpressions pack, bool driven, bool shield, string talent) => Fight(pack, "4", "4", 10, driven, shield, talent).TotalDps!.Mean;
        foreach (var (driven, shield, talent) in new[] { (false, true, Vanguard), (true, false, Vanguard), (true, true, "gear_talent_glass_cannon") })
        { Assert.Equal(Dps(PackWith(), driven, shield, talent), Dps(PackWith(Row), driven, shield, talent)); }
        Assert.Contains(Fight(PackWith(Row), "4", "4", 1).Limitations, note => note.StartsWith("Vanguard: the shield takes no damage for 5 s", StringComparison.Ordinal));
        Assert.Contains(Fight(PackWith(Row), "4", "4", 1, shield: false).Limitations, note => note.StartsWith("This fight has no shield", StringComparison.Ordinal) && note.Contains("Vanguard", StringComparison.Ordinal));
    }
}
