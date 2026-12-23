using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static readonly string[] AugmentSlots = ["primary_weapon", "mask", "chest", "backpack", "gloves", "holster", "knees"];

    // The weapon and 5.11 Tactical's six pieces, with the augment on the weapon or on all seven.
    private protected static BuildSnapshot R244Build(string weapon, string augment, bool allSeven, string? skill = null)
    {
        var build = R227Build(weapon);
        foreach (var slot in augment.Length == 0 ? [] : allSeven ? AugmentSlots : AugmentSlots[..1])
        { build = build.WithPrototype(slot, new(build.Equipment[slot], augment, 10)); }
        return skill is null ? build : build.WithActiveSkillSelection("skill_slot_1", skill);
    }

    private protected static DummyFightResult R244Fight(BuildSnapshot build, bool enemies, string target = "3", CompiledPackExpressions? pack = null)
    {
        var context = Context.Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0").Add("prototype_activity", "0");
        DummyFightOptions options = new()
        {
            Duration = 120,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = enemies,
            IncludeSkills = build.ActiveSkillSelections.Count > 0,
            CaptureFirstFightEvents = true
        };
        return enemies
            ? DummyWeaponSimulator.RunAgainstTargets(pack ?? CommittedPack(), build, context.Add("enemy_target", target).Add("enemy_hit_rate", "3"), options,
                cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(pack ?? CommittedPack(), build, context, options, cancellationToken: TestContext.Current.CancellationToken);
    }

    private protected static double Over120(FightSummary? summary) => Math.Round(summary!.Mean * 120);
}

/// <summary>
/// ADR 0068's rows, from r244.candidate.1 (R244): Echo's copies, Paradox's rounds back and Synesthesia's cooldown cut. The fights reproduce
/// ShadeTech's figures (random mode, seed 1, 120 s, driven, at Normal, every shot hitting, no headshots, a level-10 augment), on 5.11 Tactical's
/// six pieces, without other talents: against one normal enemy at a time with enemy fire at a 3% hit rate, or on the dummy.
/// </summary>
public sealed class PrototypeAugmentRowsTests : FightTests
{
    [Fact]
    public void TheCommittedPackCarriesR244sRows()
    {
        var simulation = CommittedPack().Pack.Simulation;
        Assert.Equal(("augment_echo", "augment_echo"), (Assert.Single(simulation.HitEchoes).Augment, simulation.HitEchoes[0].ChanceStat));
        Assert.Equal(("augment_paradox", 2L), (Assert.Single(simulation.ShotRefills).Augment, simulation.ShotRefills[0].Rounds));
        Assert.Equal(("augment_synesthesia", 0.2), (Assert.Single(simulation.HitCooldownCuts).Augment, simulation.HitCooldownCuts[0].Seconds));
    }

    [Theory]
    [InlineData(true, "", false, 570, 19, 43, 0, 0, 34961065)]
    // ShadeTech's kills with Echo (45 and 58) counted an echo's kill twice; the rest is theirs.
    [InlineData(true, "augment_echo", false, 565, 18, 44, 7, 404633, 35039270)]
    [InlineData(true, "augment_echo", true, 540, 18, 48, 89, 5286757, 38551086)]
    [InlineData(false, "", false, 840, 28, 0, 0, 0, 45322305)]
    [InlineData(false, "augment_echo", false, 840, 28, 0, 16, 863282, 46185587)]
    [InlineData(false, "augment_echo", true, 840, 28, 0, 152, 8201179, 53523484)]
    public void EchoReproducesShadeTechsFigures(bool enemies, string augment, bool allSeven, double shots, double reloads, double kills, int echoes, double talent, double total)
    {
        var fight = R244Fight(R244Build("primary_weapon_police_m4", augment, allSeven), enemies);
        Assert.Equal((shots, reloads, kills, echoes, total), (fight.ShotsFired, fight.Reloads, fight.Kills,
            fight.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.TalentBlast), Over120(fight.TotalDps)));
        Assert.Equal(talent, fight.TalentDps is null ? 0 : Over120(fight.TalentDps));
    }

    [Theory]
    [InlineData(true, false, 585, 17, 45, 35835617)]
    [InlineData(true, true, 802, 3, 61, 49164740)]
    [InlineData(false, false, 887, 26, 0, 47858196)]
    [InlineData(false, true, 1478, 7, 0, 79745675)]
    public void ParadoxReproducesShadeTechsFigures(bool enemies, bool allSeven, double shots, double reloads, double kills, double total)
    {
        var fight = R244Fight(R244Build("primary_weapon_police_m4", "augment_paradox", allSeven), enemies);
        Assert.Equal((shots, reloads, kills, total), (fight.ShotsFired, fight.Reloads, fight.Kills, Over120(fight.TotalDps)));
    }

    [Theory]
    [InlineData("3", false, 1100967, 516, 17, 53, 42206393)]
    [InlineData("3", true, 2143178, 540, 18, 56, 45169115)]
    [InlineData("5", false, 2378528, 703, 23, 15, 53753425)]
    [InlineData("5", true, 3787727, 690, 23, 15, 54227542)]
    public void SynesthesiaReproducesShadeTechsFigures(string target, bool rows, double skill, double shots, double reloads, double kills, double total)
    {
        var committed = CommittedPack();
        var pack = rows ? committed : Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(committed.Pack with
        { Simulation = committed.Pack.Simulation with { HitCooldownCuts = [] } }).Compiled);
        var fight = R244Fight(R244Build("primary_weapon_acr", "augment_synesthesia", false, "skill_explosive_sticky_bomb"), true, target, pack);
        Assert.Equal((skill, shots, reloads, kills, total), (Over120(fight.SkillDps!.Total), fight.ShotsFired, fight.Reloads, fight.Kills, Over120(fight.TotalDps)));
    }
}
