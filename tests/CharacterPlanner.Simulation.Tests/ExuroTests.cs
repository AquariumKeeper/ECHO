using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0047: Heatstroke's key from the Incinerator Turret's own burn (a status observer with fromSkill) and Chain Combustion's chain from it, R196's
/// rows on the committed pack against the same pack without them: four Ortiz: Exuro pieces, the ACR and the turret.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private static readonly SimTriggerDefinition HeatstrokeRow = new()
    { Talent = "gear_talent_heatstroke", Key = "exuro_target_ignited_by_prototype", Kind = "status", Status = "burning", FromSkill = "skill_incinerator_turret" };

    private static readonly SimSpreadDefinition ChainRow = new()
    { Talent = "gear_talent_chain_combustion", WithinStat = "exuro_chain_ignite_radius", FromSkill = "skill_incinerator_turret", Repeat = 0.5 };

    // The committed pack without R196's two fight rows, as r195 fought (its formulas aside).
    private static CompiledPackExpressions WithoutExuroRows()
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != HeatstrokeRow.Talent)],
                Spreads = [.. pack.Simulation.Spreads.Where(rule => rule.Talent != ChainRow.Talent)]
            }
        }).Compiled);
    }

    [Fact]
    public void TheCommittedExuroRowsAreR196s()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal([HeatstrokeRow], pack.Simulation.Triggers.Where(rule => rule.Talent == HeatstrokeRow.Talent));
        Assert.Equal([ChainRow], pack.Simulation.Spreads.Where(rule => rule.Talent == ChainRow.Talent));
        var heatstroke = pack.Sets.Single(set => set.ID == "gear_set_ortiz_exuro").Bonuses.Single(row => row.Pieces == 4).Modifiers
            .Single(modifier => modifier.RequiresContext?.ContainsKey(HeatstrokeRow.Key) == true);
        Assert.Equal("projectile_weapon_damage_multiplier", heatstroke.Stat);
        Assert.Contains("burn_damage", pack.Stats.Single(stat => stat.ID == "burn_tick_damage").Formula, StringComparison.Ordinal);
        Assert.All(new[] { "gear_talent_heatstroke", "gear_talent_chain_combustion", "gear_talent_ortiz_incinerator_turret_prototype" },
            id => Assert.Equal("partial", pack.Talents.Single(entry => entry.ID == id).Coverage!.Status));
    }

    [Fact]
    public void ChainCombustionLightsOthersInReachFromTheTurretsBurn()
    {
        // Four Ortiz: Exuro pieces with Chain Combustion and the turret, three enemies at once: with the chain the others in 10 m catch the
        // turret's burn as the player's, so status damage rises; spaced 20 m apart nobody is in reach; the sticky bomb's burn starts no chain.
        var (committed, pack) = (WithoutExuroRows(), CommittedPack());
        var build = SetBuild(committed.Pack, "gear_set_ortiz_exuro", 4).WithTalentSelection("chest", "talent", "gear_talent_chain_combustion");
        // No enemy hits, so the player stays up for the whole fight.
        var context = Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("practical_hit_rate", "90").Add("enemy_hit_rate", "0");
        DummyFightResult Fight(CompiledPackExpressions rules, double spacing, string skill = "skill_incinerator_turret", string difficulty = "1") => DummyWeaponSimulator.RunAgainstTargets(rules,
            build.WithActiveSkillSelection("skill_slot_1", skill), context.SetItem("enemy_difficulty", difficulty),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 3, Seed = 1, DriveSimpleBuffs = true, IncludeSkills = true, IncludeIncoming = true, EnemiesAtOnce = 3, EnemySpacing = spacing },
            cancellationToken: TestContext.Current.CancellationToken);
        var (plain, chained) = (Fight(committed, 4), Fight(pack, 4));
        Assert.True(chained.StatusDps!.Mean > (plain.StatusDps?.Mean ?? 0) * 1.05, $"{chained.StatusDps.Mean} against {plain.StatusDps?.Mean}");
        // Reaching again every 0.5 s lights again the others whose copies ran out (4.8 s) while the turret still burns a Legendary enemy; once a
        // minute, only as each burn goes on.
        var once = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(committed.Pack with
        {
            Simulation = committed.Pack.Simulation with { Spreads = [.. committed.Pack.Simulation.Spreads, ChainRow with { Repeat = 60 }] }
        }).Compiled);
        Assert.True(Fight(pack, 4, difficulty: "4").StatusDps!.Mean > Fight(once, 4, difficulty: "4").StatusDps!.Mean * 1.05);
        Assert.Equal(Fight(committed, 20).TotalDps!.Mean, Fight(pack, 20).TotalDps!.Mean, 9);
        Assert.Equal(Fight(committed, 4, "skill_burn_sticky_bomb").TotalDps!.Mean, Fight(pack, 4, "skill_burn_sticky_bomb").TotalDps!.Mean, 9);
    }

    [Fact]
    public void HeatstrokeReachesShotsOnlyWhileTheTurretsBurnIsOn()
    {
        var (committed, pack) = (WithoutExuroRows(), CommittedPack());
        var build = SetBuild(committed.Pack, "gear_set_ortiz_exuro", 4).WithTalentSelection("backpack", "talent", "gear_talent_heatstroke")
            .WithActiveSkillSelection("skill_slot_1", "skill_incinerator_turret");
        var context = Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("practical_hit_rate", "90").Add("enemy_hit_rate", "0");
        double Weapon(CompiledPackExpressions rules, bool setting, string skill = "skill_incinerator_turret") => DummyWeaponSimulator.RunAgainstTargets(rules,
            build.WithActiveSkillSelection("skill_slot_1", skill), setting ? context.Add("exuro_target_ignited_by_prototype", "true") : context,
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 5, Seed = 1, DriveSimpleBuffs = true, IncludeSkills = true, IncludeIncoming = true },
            cancellationToken: TestContext.Current.CancellationToken).WeaponDps!.Mean;
        var (off, on) = (Weapon(committed, false), Weapon(committed, true));
        // The setting raises every shot ×1.4; kills come sooner, so the gaps between enemies take a little of it.
        Assert.InRange(on / off, 1.3, 1.4 + 1e-9);
        // With the row the fight holds the key while the turret's own burn is on the enemy shot: part of the fight, not all of it, and the setting
        // changes nothing.
        var driven = Weapon(pack, false);
        Assert.InRange(driven, off * 1.001, on * 0.999);
        Assert.Equal(driven, Weapon(pack, true), 9);
        // Another skill's burn (the Burn Sticky Bomb's) isn't the turret's: no key, whatever the setting.
        Assert.Equal(Weapon(committed, false, "skill_burn_sticky_bomb"), Weapon(pack, true, "skill_burn_sticky_bomb"), 9);
    }
}
