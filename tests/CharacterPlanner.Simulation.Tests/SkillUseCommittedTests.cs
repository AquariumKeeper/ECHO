using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0044's skill_use on the committed pack, with a test-only rule of Feedback Loop's shape.</summary>
public sealed class SkillUseCommittedTests : FightTests
{
    [Fact]
    public void ASkillUseAtADeployComesAfterTheFightHasCaughtUpToIt()
    {
        // A rotation swapping after kills, three enemies 3 m apart, a 15% hit rate, the Decoy and the Sniper Turret, and a rule of Feedback Loop's shape
        // on skill_use. Two deploys at one moment once moved the buffs' clock past an arrival the fight hadn't reached, which a later read then landed
        // before. Each deploy's events now come after recovery and arrivals up to it.
        var pack = CommittedPack().Pack;
        var probed = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Selectors = [.. pack.Selectors, new() { ID = "probe_loop", Name = "Probe", Values = ["true"], Section = pack.Selectors[0].Section, Description = "Test only" }],
            Stats = [.. pack.Stats, new() { ID = "probe_loop_cooldown", Formula = "10" }],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers, new()
                {
                    Talent = "gear_talent_skilled", Key = "probe_loop", Kind = "buff", On = "skill_use", Duration = 20, WhileOtherSkillCooling = true,
                    EveryStat = "probe_loop_cooldown", Grant = "skill_cooldown_seconds", GrantAmount = 30
                }]
            }
        }).Compiled);
        // The ACR and Hard Wired's pieces with their first talents, Skilled's chest in place of the set's, and a second ACR to swap to.
        var pieces = probed.Pack.Sets.Single(set => set.ID == "gear_set_hard_wired").Items;
        var build = WithTalent(probed.Pack, Equip(probed.Pack, ["primary_weapon_acr", .. pieces]), "gear_talent_skilled")
            .WithEquipment("secondary_weapon", "secondary_weapon_acr")
            .WithActiveSkillSelection("skill_slot_1", "skill_decoy").WithActiveSkillSelection("skill_slot_2", "skill_sniper_turret");
        var context = Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "15").Add("practical_hit_rate", "100");
        // None throws, and the rule fires in some of them.
        var uptime = 0.0;
        for (var seed = 1UL; seed <= 8; seed++)
        {
            var result = DummyWeaponSimulator.RunAgainstTargets(probed, build, context, new()
            {
                Duration = 90,
                Mode = SimulationMode.Random,
                Iterations = 3,
                Seed = seed,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = true,
                Rotation = new("secondary_weapon", WeaponSwapMode.AfterKill),
                EnemiesAtOnce = 3,
                EnemySpacing = 3,
                Distance = 15
            }, cancellationToken: TestContext.Current.CancellationToken);
            uptime += result.TimedTriggerUptime["probe_loop"].Seconds;
        }
        Assert.True(uptime > 0);
    }
}
