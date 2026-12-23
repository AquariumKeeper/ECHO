using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string OverTheTop = "gear_talent_over_the_top";

    // The test grenade's pack with these rules added; a talent of the build owns each.
    private protected static CompiledPackExpressions GrenadeEventPack(string damage, params SimTriggerDefinition[] rules) => GrenadeEventPack(damage, true, rules);

    private protected static CompiledPackExpressions GrenadeEventPack(string damage, bool valid, params SimTriggerDefinition[] rules)
    {
        var pack = GrenadePack(GrenadeRow(), damage: damage).Pack;
        // A stacks rule's key is a numeric input; any other's, a selector.
        var declared = rules.Where(rule => pack.Selectors.All(selector => selector.ID != rule.Key) && pack.NumericContextInputs.All(input => input.ID != rule.Key)).ToArray();
        pack = pack with
        {
            Selectors = [.. pack.Selectors, .. declared.Where(rule => rule.Kind != "stacks").Select(rule => new SelectorDefinition { ID = rule.Key, Name = rule.Key, Values = ["true"] })],
            NumericContextInputs = [.. pack.NumericContextInputs, .. declared.Where(rule => rule.Kind == "stacks")
                .Select(rule => new NumericContextInputDefinition { ID = rule.Key, Name = rule.Key, Min = 0, Max = rule.Max, Step = 1 })],
            Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers, .. rules] }
        };
        if (valid) { Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Severity == "error"); }
        else { Assert.Contains(PackValidator.Validate(pack).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Message.StartsWith("grenade_throw, grenade_hit, grenade_effect and grenade_kill", StringComparison.Ordinal)); }
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    // The ACR whose shots all miss, with these gear talents, throwing the test grenade (or none).
    private protected static DummyFightResult GrenadeEventFight(CompiledPackExpressions pack, string[] talents, int? enemies = null, string? grenade = "test_concussion",
        string? skill = null, string target = "6", string difficulty = "4")
    {
        var build = Equip(pack.Pack, "primary_weapon_acr");
        foreach (var talent in talents) { build = WithTalent(pack.Pack, build, talent); }
        if (skill is not null) { build = build.WithActiveSkillSelection("skill_slot_1", skill); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.Add("enemy_target", target).Add("enemy_difficulty", difficulty).Add("practical_hit_rate", "0").Add("enemy_hit_rate", "0"),
            new()
            {
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = skill is not null,
                Duration = 20,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                CaptureFirstFightEvents = true,
                Grenade = grenade,
                EnemiesAtOnce = enemies,
                EnemySpacing = enemies is null ? null : 1
            },
            cancellationToken: TestContext.Current.CancellationToken);
    }
}

/// <summary>ADR 0077 stage 2: a grenade's throw, hit and kill as events for buff-type rules (grenade_throw, grenade_hit, grenade_kill).</summary>
public sealed class GrenadeEventTests : FightTests
{
    private static SimTriggerDefinition GrenadeBuff(string on, string key = "test_grenade_buff", bool anyEnemy = false) =>
        new() { Talent = OverTheTop, Key = key, On = on, Kind = "buff", Duration = 1, AnyEnemy = anyEnemy };

    [Fact]
    public void AThrowAndAHitAreHeardAsTheyHappen()
    {
        var pack = GrenadeEventPack("100000", GrenadeBuff("grenade_throw", "test_thrown"), GrenadeBuff("grenade_hit", "test_hit"));
        var result = GrenadeEventFight(pack, [OverTheTop]);
        var thrown = GrenadeTimes(result, DummyEventKind.GrenadeThrown);
        var hits = GrenadeTimes(result, DummyEventKind.GrenadeHit);
        Assert.Equal(3, thrown.Length);
        Assert.Equal(3, hits.Length);
        // Each 1 s buff starts at the throw's start, and at the burst; none overlaps the next.
        Assert.Equal(3, result.TimedTriggerUptime["test_thrown"].Seconds, 9);
        Assert.Equal(3, result.TimedTriggerUptime["test_hit"].Seconds, 9);
        // Without a grenade neither comes, the keys stay off, and the result names the talent.
        var none = GrenadeEventFight(pack, [OverTheTop], grenade: null);
        Assert.Equal(0, none.TimedTriggerUptime["test_thrown"].Seconds);
        Assert.Equal(0, none.TimedTriggerUptime["test_hit"].Seconds);
        Assert.Contains("This fight throws no grenade, so these never react to a grenade's throw, hit or kill: Over the top", none.Limitations);
        Assert.DoesNotContain(result.Limitations, note => note.StartsWith("This fight throws no grenade", StringComparison.Ordinal));
    }

    [Fact]
    public void AHitOnAnotherEnemyIsHeardThereByARuleHearingAnyEnemy()
    {
        // Three enemies 1 m apart, all in each 3 m blast: a rule hearing any enemy gains on all three hits, a plain one on the enemy being shot's.
        SimTriggerDefinition Counted(bool anyEnemy) => new()
        {
            Talent = OverTheTop,
            Key = "test_hits",
            On = "grenade_hit",
            Kind = "stacks",
            Duration = 60,
            Max = 20,
            AnyEnemy = anyEnemy
        };
        var plain = GrenadeEventFight(GrenadeEventPack("100000", Counted(false)), [OverTheTop], enemies: 3);
        var every = GrenadeEventFight(GrenadeEventPack("100000", Counted(true)), [OverTheTop], enemies: 3);
        Assert.Equal(9, GrenadeTimes(every, DummyEventKind.GrenadeHit).Length);
        var once = plain.TimedTriggerUptime["test_hits"].MeanStacks!.Value;
        Assert.True(once > 0);
        Assert.Equal(3 * once, every.TimedTriggerUptime["test_hits"].MeanStacks!.Value, 9);
        // One enemy at a time: nobody else is hit, so the two agree.
        var alone = GrenadeEventFight(GrenadeEventPack("100000", Counted(true)), [OverTheTop]);
        Assert.Equal(once, alone.TimedTriggerUptime["test_hits"].MeanStacks!.Value, 9);
    }

    [Fact]
    public void AGrenadesKillIsAGrenadeKillOnEveryEnemy()
    {
        // A lethal grenade kills all three at each burst. Unstoppable Force's kill stacks and a twin on grenade_kill count the same kills.
        var twin = new SimTriggerDefinition
        {
            Talent = "gear_talent_unstoppable_force",
            Key = "test_grenade_kills",
            On = "grenade_kill",
            Kind = "stacks",
            Duration = 15,
            Max = 5,
            Refresh = true
        };
        var pack = GrenadeEventPack("1000000000", twin, GrenadeBuff("grenade_hit", "test_hit"));
        var result = GrenadeEventFight(pack, ["gear_talent_unstoppable_force", OverTheTop], enemies: 3);
        Assert.True(result.Kills >= 3);
        var kills = result.TimedTriggerUptime["unstoppable_force_stacks"].MeanStacks!.Value;
        Assert.True(kills > 0);
        Assert.Equal(kills, result.TimedTriggerUptime["test_grenade_kills"].MeanStacks!.Value, 9);
        // The burst that kills the enemy being shot hits it first.
        Assert.True(result.TimedTriggerUptime["test_hit"].Seconds >= 1);
        // A skill's kill, by a burst too, is no grenade's: with a grenade that kills nobody, the kills come and grenade_kill doesn't.
        var mild = GrenadeEventFight(GrenadeEventPack("1", twin), ["gear_talent_unstoppable_force"], enemies: 3, skill: "skill_explosive_sticky_bomb", target: "1", difficulty: "1");
        Assert.True(mild.Kills > 0);
        Assert.True(mild.TimedTriggerUptime["unstoppable_force_stacks"].Seconds > 0);
        Assert.Equal(0, mild.TimedTriggerUptime["test_grenade_kills"].Seconds);
    }

    [Fact]
    public void GrenadeEventsAreForBuffTypeRules()
    {
        // A status or count rule on one is refused, as an event the fight doesn't send to them.
        var status = new SimTriggerDefinition { Talent = OverTheTop, Key = "test_status", On = "grenade_hit", Kind = "status", Status = "burning", Duration = 5 };
        var pack = GrenadeEventPack("100000", false, status);
        var error = Assert.Throws<SimulationException>(() => GrenadeEventFight(pack, [OverTheTop]));
        Assert.Equal("trigger-event-unsupported", error.Code);
        _ = GrenadeEventPack("100000", false, new SimTriggerDefinition
        {
            Talent = OverTheTop,
            Key = "test_count",
            On = "kill",
            Kind = "status",
            Status = "burning",
            Duration = 5,
            Count = 3,
            Also = [new SimGain { On = "grenade_kill", Gain = 1 }]
        });
        // Talent damage doesn't start on one.
        var plain = GrenadePack(GrenadeRow()).Pack;
        var damage = plain with
        {
            Simulation = plain.Simulation with
            {
                TalentDamage = [.. plain.Simulation.TalentDamage, new SimTalentDamageDefinition { Talent = OverTheTop, On = "grenade_hit", Total = "test_grenade", Duration = 1, Period = 1 }]
            }
        };
        Assert.Contains(PackValidator.Validate(damage).Diagnostics, d => d.Code == "bad-sim-talent-damage" && d.Path.EndsWith(".on", StringComparison.Ordinal));
        // anyEnemy takes grenade_hit, held on each enemy as on skill_hit, but never on a status rule.
        Assert.True(new SimTriggerDefinition { Kind = "buff", On = "grenade_hit", AnyEnemy = true, ResetOn = "target_death" }.AnyEnemyFits);
        Assert.False(new SimTriggerDefinition { Kind = "buff", On = "grenade_hit", AnyEnemy = true, CancelOn = "target_death" }.AnyEnemyFits);
        Assert.False(new SimTriggerDefinition { Kind = "status", On = "grenade_hit", AnyEnemy = true, ApplyNow = true }.AnyEnemyFits);
        Assert.False(new SimTriggerDefinition { Kind = "buff", On = "grenade_throw", AnyEnemy = true }.AnyEnemyFits);
        Assert.False(new SimTriggerDefinition { Kind = "buff", On = "grenade_kill", AnyEnemy = true }.AnyEnemyFits);
    }
}
