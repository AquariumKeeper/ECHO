using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    // A pack whose skills hit every enemy in full, as before R286's half of explosive damage on Hunters.
    private protected static CompiledPackExpressions WithoutTargetFactors(CompiledPackExpressions? pack = null) => pack is null ? FullHits.Value : FullHitsOf(pack);

    private static readonly Lazy<CompiledPackExpressions> FullHits = new(() => FullHitsOf(CommittedPack()));

    private static CompiledPackExpressions FullHitsOf(CompiledPackExpressions pack) => Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
    { Simulation = pack.Pack.Simulation with { Skills = [.. pack.Pack.Simulation.Skills.Select(rule => rule with { TargetFactor = "" })] } }).Compiled);
}

/// <summary>R286's committed rows, on ShadeTech's figures (R286_HANDOFF.md): half of ten skills' explosive hits on Hunters (the Explosive Sticky Bomb's from
/// STICKY_BLAST_HANDOFF.md), and Tag Team's mark as a buff.</summary>
public sealed class ExplosiveAndTagTeamRowsTests : FightTests
{
    [Fact]
    public void TenSkillsHitHuntersRogueAgentsAndKeenerForHalf()
    {
        var pack = CommittedPack();
        var rules = pack.Pack.Simulation.Skills.Where(rule => rule.TargetFactor == "explosive_damage_taken_factor").ToArray();
        Assert.Equal(["skill_artillery_turret", "skill_blackout_seeker", "skill_bombardier_drone", "skill_burster_firefly", "skill_cluster_seeker_mine", "skill_explosive_seeker_mine",
            "skill_explosive_sticky_bomb", "skill_leech_hive", "skill_shrapnel_trap", "skill_stinger_hive"], rules.Select(rule => rule.Skill).Order(StringComparer.Ordinal));
        var build = R266M4Bare().WithActiveSkillSelection("skill_slot_1", "skill_artillery_turret");
        var targets = pack.Pack.Selectors.SingleOrDefault(entry => entry.ID == "enemy_target")?.Values ?? [.. Enumerable.Range(1, 20).Select(target => $"{target}")];
        foreach (var target in targets)
        {
            var outputs = BuildResolver.Resolve(pack, build, Context.SetItem("enemy_target", target)).ActiveSkillPreviews["skill_slot_1"].Outputs;
            Assert.Equal(target is "6" or "11" or "14" ? 0.5 : 1, outputs.Single(output => output.Id == "explosive_damage_taken_factor").Value);
        }
    }

    [Theory]
    // ShadeTech's 405,496 and 367,182 had a shell's bleed on enemies no shell had hit yet.
    [InlineData("skill_artillery_turret", 404_914, 367_178)]
    [InlineData("skill_cluster_seeker_mine", 357_793, 325_457)]
    [InlineData("skill_bombardier_drone", 351_217, 324_041)]
    [InlineData("skill_explosive_seeker_mine", 342_177, 325_075)]
    [InlineData("skill_stinger_hive", 346_029, 329_528)]
    [InlineData("skill_leech_hive", 334_028, 317_964)]
    [InlineData("skill_burster_firefly", 323_647, 312_430)]
    [InlineData("skill_blackout_seeker", 316_273, 309_142)]
    [InlineData("skill_shrapnel_trap", 306_833, 304_098)]
    public void ExplosiveSkillsDoLessAgainstHuntersAsShadeTechFound(string skill, double full, double half)
    {
        double Total(CompiledPackExpressions pack) => DummyWeaponSimulator.RunAgainstTargets(pack, R266M4Bare().WithActiveSkillSelection("skill_slot_1", skill),
            Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 200, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true },
            cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean;
        Assert.Equal(full, Total(WithoutTargetFactors()), 0.5);
        Assert.Equal(half, Total(CommittedPack()), 0.5);
    }

    [Theory]
    [InlineData("1", 218_055, 218_055)]
    [InlineData("5", 318_463, 318_463)]
    [InlineData("6", 323_663, 312_353)]
    [InlineData("11", 314_362, 304_605)]
    [InlineData("14", 315_666, 304_830)]
    public void TheExplosiveStickyBombDoesLessAgainstHuntersAsShadeTechFound(string target, double full, double half)
    {
        double Total(CompiledPackExpressions pack) => DummyWeaponSimulator.RunAgainstTargets(pack, R266M4Bare().WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb"),
            Context.Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 200, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, EnemiesAtOnce = 3, EnemySpacing = 4 },
            cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean;
        Assert.Equal(full, Total(WithoutTargetFactors()), 0.51);
        Assert.Equal(half, Total(CommittedPack()), 0.51);
    }

    [Theory]
    // The Artillery Turret since skill-ends.candidate.1 (2026-12-30); before it, 714,976 and 936,247: its last shell cut a cooldown that starts 2 s later.
    // With the mark on until a skill hit: 816,401, 468,914, 399,294, 390,672, 362,499 and 357,010.
    // ShadeTech's 628,652 had a shell's bleed on enemies no shell had hit yet.
    [InlineData("tag_team", "skill_artillery_turret", 628_637)]
    [InlineData("tag_team", "skill_explosive_seeker_mine", 401_425)]
    [InlineData("tag_team", "skill_stinger_hive", 361_039)]
    [InlineData("tag_team", "skill_leech_hive", 360_213)]
    [InlineData("tag_team", "skill_explosive_sticky_bomb", 342_358)]
    [InlineData("tag_team", "skill_oxidizer_chem_launcher", 333_016)]
    // On Rushdown: 959,848 and 589,911.
    // ShadeTech's 820,951 had a shell's bleed on enemies no shell had hit yet.
    [InlineData("perfect_tag_team", "skill_artillery_turret", 820_763)]
    [InlineData("perfect_tag_team", "skill_explosive_seeker_mine", 431_937)]
    public void TagTeamCutsAfterASkillsHitAsShadeTechFound(string talent, string skill, double total)
    {
        var chest = CommittedPack().Pack.Items.Single(item => item.ID == (talent == "tag_team" ? "chest_n_5_11_tactical_chest" : "chest_rushdown"));
        var build = R266M4Bare().WithEquipment("chest", chest.ID)
            .WithTalentSelection("chest", chest.TalentSlots.Single(slot => slot.Choices.Contains($"gear_talent_{talent}")).ID, $"gear_talent_{talent}").WithActiveSkillSelection("skill_slot_1", skill);
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Context.Add("enemy_target", "5").Add("enemy_difficulty", "4").Add("enemy_hit_rate", "0"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 100, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, EnemiesAtOnce = 3, EnemySpacing = 4 },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(total, fight.TotalDps!.Mean, 0.5);
    }

    [Theory]
    // A cut reaching a turret still out: 796,705 and 555,548. ShadeTech's trial gave 713,742 for the first, where a rounding let a cut at the moment
    // of the last shell count the cooldown it starts as running. It was 713,188 until skill-ends.candidate.1 kept the turret out 2 s after that shell.
    // ShadeTech's 679,444 had a shell's bleed on enemies no shell had hit yet.
    [InlineData("skill_artillery_turret", 120, 679_293)]
    [InlineData("skill_assault_turret", 300, 544_831)]
    public void ATurretStillOutKeepsItsCooldownAsShadeTechFound(string turret, double seconds, double total)
    {
        var build = R266M4Bare().WithEquipment("chest", "chest_n_5_11_tactical_chest").WithTalentSelection("chest", "talent", "gear_talent_tag_team")
            .WithActiveSkillSelection("skill_slot_1", turret).WithActiveSkillSelection("skill_slot_2", "skill_explosive_seeker_mine");
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Context.Add("enemy_target", "5").Add("enemy_difficulty", "4").Add("enemy_hit_rate", "0"),
            new() { Duration = seconds, Mode = SimulationMode.Random, Iterations = 50, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, EnemiesAtOnce = 3, EnemySpacing = 4 },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(total, fight.TotalDps!.Mean, 0.51);
    }
}
