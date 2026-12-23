using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0043: Rules of Engagement's rows (R186, on R184's readings and the owner's calls): a mark on each pellet on an enemy with any status, held on each enemy for
/// 10 s; a magazine of Hollow-Point rounds at each marked death; and a 7 s bleed on each pellet while the weapon in hand has rounds. The bonus is bullets only.
/// </summary>
public sealed class OngoingDirectivePackTests : FightTests
{
    private const string DirectiveSet = "gear_set_ongoing_directive", DirectiveTalent = "gear_talent_rules_of_engagement", DirectiveMark = "rules_of_engagement_marked";

    private static readonly SimTriggerDefinition[] DirectiveRules =
    [
        new() { Talent = DirectiveTalent, Key = DirectiveMark, On = "hit_pellet", Kind = "buff", Duration = 10, ResetOn = "target_death", WhileStatus = "any" },
        // R195: capped at one magazine, the owner's call of 2026-11-28.
        new() { Talent = DirectiveTalent, Key = "hollow_point_ammo_active", On = "target_death", Kind = "rounds", WhileKey = DirectiveMark, MaxMagazines = 1 },
        new() { Talent = DirectiveTalent, Key = "target_bleeding", On = "hit_pellet", Kind = "status", Status = "bleeding", Duration = 7, ApplyOnHit = true, WhileKey = "hollow_point_ammo_active" }
    ];

    [Fact]
    public void TheCommittedDirectiveRowsAreR186s()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal(DirectiveRules, pack.Simulation.Triggers.Where(rule => rule.Talent == DirectiveTalent));
        Assert.Equal("trauma_bleed_duration_bonus", pack.Simulation.StatusDamage.Single(row => row.Status == "bleeding").DurationBonus);
        Assert.Equal(["true"], pack.Selectors.Single(selector => selector.ID == DirectiveMark).Values);
        var bonus = pack.Sets.Single(set => set.ID == DirectiveSet).Bonuses.Single(row => row.Pieces == 4).Modifiers.Single(modifier => modifier.RequiresContext?.ContainsKey("hollow_point_ammo_active") == true);
        Assert.Equal("projectile_weapon_damage_multiplier", bonus.Stat);
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == DirectiveTalent).Coverage!.Status);
        Assert.Contains(pack.Talents.Single(talent => talent.ID == DirectiveTalent).Coverage!.Omits, omit => omit.Contains("maxMagazines 1", StringComparison.Ordinal));
        Assert.Contains("trauma_bleed_damage_bonus", pack.Stats.Single(stat => stat.ID == "bleed_tick_damage").Formula, StringComparison.Ordinal);
    }

    [Fact]
    public void RulesOfEngagementGrantsRoundsOnlyWithAStatusOnTheEnemy()
    {
        // The set's four pieces on the committed pack, one enemy at a time. Nothing in the build applies a status, so nothing is marked and the set never
        // starts: the key stays off. With a test-only burn on every hit as the status, marked deaths grant rounds, the key is on most of the fight, and the
        // weapon reloads less.
        var pack = CommittedPack();
        var build = SetBuild(pack.Pack, DirectiveSet, 4);
        DummyFightResult Fight(CompiledPackExpressions rules) => DummyWeaponSimulator.RunAgainstTargets(rules, build,
            Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100"), new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 2,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);
        var bare = Fight(pack);
        Assert.Equal(0, bare.TimedTriggerUptime.GetValueOrDefault("hollow_point_ammo_active")?.Seconds ?? 0);
        var burning = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        {
            Simulation = pack.Pack.Simulation with
            {
                Triggers = [.. pack.Pack.Simulation.Triggers,
                    new() { Talent = DirectiveTalent, Key = "target_burning", On = "hit", Kind = "status", Status = "burning", Duration = 5, ApplyOnHit = true }]
            }
        }).Compiled);
        var driven = Fight(burning);
        Assert.True(driven.TimedTriggerUptime["hollow_point_ammo_active"].Seconds > 30);
        Assert.True(driven.TimedTriggerUptime[DirectiveMark].Seconds > 0);
        Assert.Contains(driven.FirstFightEvents, entry => entry.Kind == DummyEventKind.BleedTick);
        Assert.True(driven.Reloads < bare.Reloads);
        Assert.True(driven.TotalDps!.Mean > bare.TotalDps!.Mean);
    }
}
