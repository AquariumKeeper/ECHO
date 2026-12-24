using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

// A skill rule's targetFactor: enemies that take half of a skill's hits (explosive damage on Hunters), not of its burn or bleed.
public sealed class SkillTargetFactorTests : FightTests
{
    private const string HalfOnHunters = "context_value('enemy_target') == 6 ? 0.5 : 1";

    // The committed pack with this skill's hits taking a factor by the enemy, or without one.
    private static CompiledPackExpressions Pack(string skill, string? formula)
    {
        var pack = CommittedPack().Pack;
        if (formula is null)
        {
            return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
            { Simulation = pack.Simulation with { Skills = [.. pack.Simulation.Skills.Select(rule => rule.Skill == skill ? rule with { TargetFactor = "" } : rule)] } }).Compiled);
        }
        var changed = pack with
        {
            ActiveSkills = [.. pack.ActiveSkills.Select(entry => entry.ID == skill
                ? entry with { PreviewOutputs = [.. entry.PreviewOutputs, new() { ID = "test_taken", Name = "Taken", Formula = formula, Format = "percent" }] } : entry)],
            Simulation = pack.Simulation with { Skills = [.. pack.Simulation.Skills.Select(rule => rule.Skill == skill ? rule with { TargetFactor = "test_taken" } : rule)] }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult Fight(string skill, string? formula, string target, double duration = 60, params int[] sequence) =>
        DummyWeaponSimulator.RunAgainstTargets(Pack(skill, formula), R266M4Bare().WithActiveSkillSelection("skill_slot_1", skill),
            // Heroic enemies, which outlast these fights, so no hit is cut short by a kill.
            Context.Add("enemy_target", target).Add("enemy_difficulty", "4").Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 2,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = true,
                TargetSequence = [.. sequence]
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    // Impacts alone, a rate alone, and each with a bleed.
    [InlineData("skill_cluster_seeker_mine", false)]
    [InlineData("skill_assault_turret", false)]
    [InlineData("skill_stinger_hive", true)]
    [InlineData("skill_explosive_seeker_mine", true)]
    public void ItHalvesTheHitsAndLeavesTheStatus(string skill, bool bleeds)
    {
        var (plain, halved) = (Fight(skill, null, "6", 20), Fight(skill, HalfOnHunters, "6", 20));
        Assert.Equal(0, plain.Kills);
        Assert.Equal(plain.WeaponDps.Mean, halved.WeaponDps.Mean, 6);
        // The skill deals hits + status. A half and a quarter of the hits give each part, and the whole must agree.
        var (whole, half) = (plain.SkillDps!.Total.Mean, halved.SkillDps!.Total.Mean);
        var quarter = Fight(skill, HalfOnHunters.Replace("0.5", "0.25", StringComparison.Ordinal), "6", 20).SkillDps!.Total.Mean;
        var hits = 4 * (half - quarter);
        Assert.True(hits > 0);
        Assert.Equal(1, (half + hits / 2) / whole, 6);
        var status = (whole - hits) / whole;
        if (bleeds) { Assert.InRange(status, 0.05, 0.95); } else { Assert.Equal(0, status, 6); }
        // Another enemy takes it all.
        Assert.Equal(Fight(skill, null, "5", 20).TotalDps!.Mean, Fight(skill, HalfOnHunters, "5", 20).TotalDps!.Mean);
    }

    [Fact]
    public void EachEnemyOfAMixedFightHasItsOwn()
    {
        const string skill = "skill_cluster_seeker_mine";
        double Skill(string? formula, params int[] sequence) => Fight(skill, formula, "6", 60, sequence).SkillDps!.Total.Mean;
        Assert.Equal(Skill(null, 1), Skill(HalfOnHunters, 1));
        Assert.True(Skill(HalfOnHunters, 6) < Skill(null, 6));
        // A normal enemy first, then Hunters: only the Hunters' share is halved.
        var (plain, mixed) = (Skill(null, 1, 6), Skill(HalfOnHunters, 1, 6));
        Assert.InRange(mixed, plain * 0.5 + 1, plain - 1);
    }

    [Theory]
    [InlineData("skill_cluster_seeker_mine", false)]
    [InlineData("skill_assault_turret", false)]
    [InlineData("skill_stinger_hive", true)]
    [InlineData("skill_explosive_seeker_mine", true)]
    public void AFactorOfNothingTakesTheHitsAndLeavesTheStatus(string skill, bool bleeds)
    {
        const string none = "context_value('enemy_target') == 6 ? 0 : 1";
        double Skill(string formula, params int[] sequence) => Fight(skill, formula, "6", 20, sequence).SkillDps!.Total.Mean;
        // What's left at 0 is what a half and a quarter of the hits leave: the status's own damage.
        var status = 2 * Skill(HalfOnHunters.Replace("0.5", "0.25", StringComparison.Ordinal)) - Skill(HalfOnHunters);
        Assert.Equal(status, Skill(none), 6);
        if (bleeds) { Assert.True(status > 0); } else { Assert.Equal(0, status, 6); }
        // Hunters who take nothing and an elite who takes it all, whichever comes first: the elite's hits still come.
        Assert.True(Skill(none, 5, 6) > Skill(none, 6));
        Assert.True(Skill(none, 6, 5) >= Skill(none, 6));
    }

    [Fact]
    public void AHitThatDealsNothingIsNoSkillHit()
    {
        // Spark's bonus starts on a skill's hit; at 0 the seekers still land, on nobody's armor.
        const string skill = "skill_cluster_seeker_mine";
        DummyFightResult Spark(string formula)
        {
            var pack = Pack(skill, formula);
            return DummyWeaponSimulator.RunAgainstTargets(pack, WithTalent(pack.Pack, R266M4Bare(), "gear_talent_spark").WithActiveSkillSelection("skill_slot_1", skill),
                Context.Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("enemy_hit_rate", "0"),
                new()
                {
                    Duration = 20,
                    Mode = SimulationMode.Random,
                    Iterations = 1,
                    Seed = 1,
                    DriveSimpleBuffs = true,
                    IncludeIncoming = true,
                    IncludeSkills = true,
                    CaptureFirstFightEvents = true
                }, cancellationToken: TestContext.Current.CancellationToken);
        }
        static double On(DummyFightResult fight) => fight.TimedTriggerUptime.Where(pair => pair.Key.StartsWith("spark", StringComparison.Ordinal)).Sum(pair => pair.Value.Seconds);
        static double[] Hits(DummyFightResult fight) => [.. fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.SkillImpact).Select(entry => entry.Time)];
        var (half, nothing) = (Spark("0.5"), Spark("0"));
        Assert.True(On(half) > 0);
        Assert.Equal(0, On(nothing));
        Assert.NotEmpty(Hits(nothing));
        Assert.Equal(Hits(half), Hits(nothing));
        Assert.All(nothing.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.SkillImpact), entry => Assert.Equal(0, entry.Damage));
        Assert.Equal("skill-output-invalid", Assert.Throws<SimulationException>(() => Spark("-1")).Code);
    }

    [Theory]
    // STICKY_BLAST_HANDOFF.md: what Jasinski (15) takes of these skills' direct hits today, of the total, where the source gives none.
    [InlineData("skill_burn_sticky_bomb", 317_192, 16_591)]
    [InlineData("skill_airburst_seeker_mine", 311_718, 11_060)]
    [InlineData("skill_firestarter_chem_launcher", 309_318, 8_848)]
    public void JasinskiCanBeSparedFiresHits(string skill, double total, double hits)
    {
        DummyFightResult On(string? formula) => DummyWeaponSimulator.RunAgainstTargets(Pack(skill, formula), R266M4Bare().WithActiveSkillSelection("skill_slot_1", skill),
            Context.Add("enemy_target", "15").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 40, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, EnemiesAtOnce = 3, EnemySpacing = 4 },
            cancellationToken: TestContext.Current.CancellationToken);
        var (full, spared) = (On(null), On("context_value('enemy_target') == 15 ? 0 : 1"));
        Assert.Equal((total, hits), (Math.Round(full.TotalDps!.Mean), Math.Round(full.SkillDps!.Impact.Mean)));
        Assert.Equal(0, spared.SkillDps!.Impact.Mean);
        Assert.True(spared.TotalDps!.Mean < full.TotalDps!.Mean);
    }

    [Fact]
    public void ItValidatesAndRoundTrips()
    {
        var pack = CommittedPack().Pack;
        var index = pack.Simulation.Skills.IndexOf(pack.Simulation.Skills.Single(rule => rule.Skill == "skill_cluster_seeker_mine"));
        GamePack With(int at, string output) => pack with { Simulation = pack.Simulation with { Skills = pack.Simulation.Skills.SetItem(at, pack.Simulation.Skills[at] with { TargetFactor = output }) } };
        var written = With(index, "damage");
        Assert.DoesNotContain(PackValidator.Validate(written).Diagnostics, entry => entry.Severity == "error");
        Assert.Equal("damage", Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(written)).Pack).Simulation.Skills[index].TargetFactor);
        Assert.Contains(PackValidator.Validate(With(index, "nope")).Diagnostics, entry => entry.Path.StartsWith($"simulation.skills[{index}]", StringComparison.Ordinal));
        var shield = pack.Simulation.Skills.IndexOf(pack.Simulation.Skills.First(rule => rule.Shield.Length > 0));
        Assert.Contains(PackValidator.Validate(With(shield, pack.Simulation.Skills[shield].Shield)).Diagnostics, entry => entry.Path == $"simulation.skills[{shield}].targetFactor");
    }
}
