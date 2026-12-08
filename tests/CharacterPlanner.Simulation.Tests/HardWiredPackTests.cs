using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0044: Feedback Loop's row (R189, on R187's readings and the owner's calls): 20 s of feedback_loop_active on a skill's use while the other skill cools, at most every
/// feedback_loop_cooldown seconds, taking 30 s off the other skill's cooldown. The four-piece's bonus is Skill Damage and Repair Skills.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private static readonly SimTriggerDefinition FeedbackLoopRule = new()
    {
        Talent = "gear_talent_feedback_loop",
        Key = "feedback_loop_active",
        On = "skill_use",
        Kind = "buff",
        Duration = 20,
        WhileOtherSkillCooling = true,
        EveryStat = "feedback_loop_cooldown",
        Grant = "skill_cooldown_seconds",
        GrantAmount = 30
    };

    [Fact]
    public void TheCommittedFeedbackLoopRowIsR189s()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal([FeedbackLoopRule], pack.Simulation.Triggers.Where(rule => rule.Talent == "gear_talent_feedback_loop"));
        var bonuses = pack.Sets.Single(set => set.ID == "gear_set_hard_wired").Bonuses.Single(row => row.Pieces == 4).Modifiers
            .Where(modifier => modifier.RequiresContext?.ContainsKey("feedback_loop_active") == true).Select(modifier => modifier.Stat).Order(StringComparer.Ordinal);
        Assert.Equal(["repair_skills", "skill_damage"], bonuses);
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == "gear_talent_feedback_loop").Coverage!.Status);
    }

    [Fact]
    public void FeedbackLoopTriggersOnAUseWhileTheOtherSkillCools()
    {
        // A fight like ShadeTech's longer one (R189 §2): the ACR with its first talent, four pieces with Positive Reinforcement and Short Circuit (no Badger
        // Tuff pieces), the Explosive Seeker Mine and the Explosive Sticky Bomb, three target 3s at once, Normal, no enemy hits, 120 s. Uses while the other
        // skill cools turn the bonus on, and the user's setting doesn't count.
        var pack = CommittedPack();
        var pieces = pack.Pack.Sets.Single(set => set.ID == "gear_set_hard_wired").Items;
        var build = Equip(pack.Pack, ["primary_weapon_acr", .. pieces.Where(id => !id.Contains("holster", StringComparison.Ordinal) && !id.Contains("knee", StringComparison.Ordinal))])
            .WithActiveSkillSelection("skill_slot_1", "skill_explosive_seeker_mine").WithActiveSkillSelection("skill_slot_2", "skill_explosive_sticky_bomb");
        DummyFightResult Fight(string setting) => DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.Add("enemy_target", "3").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "90").Add("feedback_loop_active", setting), new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = 3,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = true,
                EnemiesAtOnce = 3,
                EnemySpacing = 4
            }, cancellationToken: TestContext.Current.CancellationToken);
        var off = Fight("false");
        Assert.True(off.TimedTriggerUptime["feedback_loop_active"].Seconds > 0);
        Assert.Equal(off.TotalDps!.Mean, Fight("true").TotalDps!.Mean);
    }
}
