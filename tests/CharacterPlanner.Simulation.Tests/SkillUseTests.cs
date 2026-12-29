using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0044's fields for Hard Wired's Feedback Loop: a skill_use event at each deploy, a gate on another skill cooling, and a cooldown from a stat.
/// Two impact skills, A on a 10 s cooldown and B on a 30 s one, each impact 100, doubled while "tag" is on. The rule: 20 s of "tag" on a use while the
/// other skill cools, at most every "loop_cooldown" seconds, taking 30 s off the other skill's cooldown.
/// </summary>
public sealed class SkillUseTests
{
    private static ImmutableDictionary<string, string> Context => ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, "primary_weapon");

    private static readonly SimTriggerDefinition Loop = new()
    {
        Talent = "test",
        Key = "tag",
        Kind = "buff",
        On = "skill_use",
        Duration = 20,
        WhileOtherSkillCooling = true,
        EveryStat = "loop_cooldown",
        Grant = "skill_cooldown_seconds",
        GrantAmount = 30
    };

    private static (CompiledPackExpressions Pack, BuildSnapshot Build) Fixture(SimTriggerDefinition[] rules, double loopCooldown = 5, bool stockedB = false, string health = "100000000", bool spacedB = false, bool rateB = false, bool liveB = false)
    {
        var values = new Dictionary<string, string>
        {
            ["equipped_weapon_rpm"] = "60",
            ["equipped_weapon_magazine_size"] = "100",
            ["equipped_weapon_reload_time"] = "2",
            ["equipped_weapon_pellets"] = "1",
            ["practical_hit_fraction"] = "1",
            ["practical_headshot_fraction"] = "0",
            ["effective_critical_hit_chance"] = "0",
            ["equipped_weapon_damage"] = "1 + skill_bonus",
            ["equipped_weapon_critical_damage"] = "1",
            ["equipped_weapon_headshot_damage"] = "1",
            ["equipped_weapon_critical_headshot_damage"] = "1",
            ["equipped_weapon_practical_shot_damage"] = "1",
            ["enemy_target_armor"] = "0",
            ["enemy_target_health"] = health,
            ["out_of_cover_damage_factor"] = "1",
            ["damage_to_armor"] = "0",
            ["health_damage"] = "0",
            ["status_effects"] = "0",
            ["character_armor"] = "1000000",
            ["estimated_bonus_armor"] = "0",
            ["character_health"] = "1000000",
            ["enemy_target_hit_damage"] = "1",
            ["enemy_damage_taken_factor"] = "1",
            ["enemy_target_incoming_dps"] = "enemy_target_hit_damage * context_value('enemy_hit_rate') / 100",
            ["skill_bonus"] = "0",
            ["loop_cooldown"] = loopCooldown.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        var pack = new GamePack
        {
            ID = "skill-use",
            Name = "Skill use",
            Version = "1",
            Slots = [new() { ID = "primary_weapon", Name = "Weapon", Weapon = true }],
            Items = [new() { ID = "gun", Name = "Gun", Slot = "primary_weapon", TalentSlots = [new() { ID = "talent", Choices = ["test"] }] }],
            Selectors = [new() { ID = "tag", Name = "Tag", Values = ["true"] }],
            NumericContextInputs = [new() { ID = "enemy_hit_rate", Name = "Enemy hit rate", Min = 0, Max = 100, Step = 1, Default = 0 }],
            Stats = [.. values.Select(pair => new StatDefinition { ID = pair.Key, Formula = pair.Value })],
            Talents = [new()
            {
                ID = "test",
                Name = "Test",
                Modifiers = [new() { Stat = "skill_bonus", Op = ModifierOps.Flat, Value = new(1), RequiresContext = ImmutableDictionary<string, string>.Empty.Add("tag", "true") }]
            }],
            ActiveSkillSlots = [new() { ID = "skill_slot_1", Name = "Skill 1", Choices = ["skill_a"] }, new() { ID = "skill_slot_2", Name = "Skill 2", Choices = ["skill_b"] }],
            ActiveSkills =
            [
                new() { ID = "skill_a", Name = "A", Family = "a", PreviewOutputs = [new() { ID = "impact", Formula = "100 * (1 + skill_bonus)" }, new() { ID = "cooldown", Formula = "10" }] },
                new() { ID = "skill_b", Name = "B", Family = "b", PreviewOutputs = [new() { ID = "impact", Formula = "100 * (1 + skill_bonus)" }, new() { ID = "cooldown", Formula = "30" }, new() { ID = "stock", Formula = "2" },
                    new() { ID = "shots", Formula = "3" }, new() { ID = "spacing", Formula = "0.25" }, new() { ID = "rate", Formula = "10 * (1 + skill_bonus)" },
                    new() { ID = "window", Formula = "30" }] }
            ],
            Simulation = new()
            {
                Triggers = [.. rules],
                Skills = [new() { Skill = "skill_a", Impact = "impact", Cooldown = "cooldown" },
                    stockedB ? new() { Skill = "skill_b", Impact = "impact", Cooldown = "cooldown", Stock = "stock", StockInterval = 2 }
                    : spacedB ? new() { Skill = "skill_b", Impact = "impact", Cooldown = "cooldown", Impacts = "shots", ImpactInterval = "spacing" }
                    : rateB ? new() { Skill = "skill_b", Rate = "rate", Window = "window", Cooldown = "cooldown", RateRead = liveB ? "live" : "" }
                    : new() { Skill = "skill_b", Impact = "impact", Cooldown = "cooldown" }]
            }
        };
        var compiled = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
        return (compiled, BuildSnapshot.Create(pack).WithEquipment("primary_weapon", "gun").WithTalentSelection("primary_weapon", "talent", "test")
            .WithActiveSkillSelection("skill_slot_1", "skill_a").WithActiveSkillSelection("skill_slot_2", "skill_b"));
    }

    private static DummyFightResult Run((CompiledPackExpressions Pack, BuildSnapshot Build) fixture, double duration, bool skills = true, double retarget = 0) =>
        DummyWeaponSimulator.RunAgainstTargets(fixture.Pack, fixture.Build, Context, new()
        {
            Duration = duration,
            Mode = SimulationMode.Random,
            Iterations = 1,
            DriveSimpleBuffs = true,
            IncludeSkills = skills,
            IncludeIncoming = true,
            CaptureFirstFightEvents = true
        }, retarget, TestContext.Current.CancellationToken);

    [Fact]
    public void AnImpactLandingInAKillsGapLandsAsTheNextEnemyArrives()
    {
        // Enemies of 100 health and a 1 s retarget. Both skills deploy at 0: A's impact kills the first enemy, and B's, at the same moment, finds it dead with
        // the next not arrived. It lands as that one arrives, at 1 s, and kills it, where it was dropped.
        var result = Run(Fixture([], health: "100"), 5, retarget: 1);
        var b = Impacts(result).Where(impact => impact.Slot == "skill_slot_2").ToArray();
        Assert.Equal((1d, "skill_slot_2", 100d), b[0]);
        Assert.Contains(1d, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Kill).Select(e => e.Time));
        // Each moved impact keeps its hit, so a rule on skill_hit hears every one: over 40 s B's impacts at 0 and 30 both land in a gap and move.
        var heard = Run(Fixture([new() { Talent = "test", Key = "tag", Kind = "buff", On = "skill_hit", Duration = 0.5 }], health: "100"), 40, retarget: 1);
        var hits = Impacts(heard).Select(impact => impact.Time).Distinct().Count();
        Assert.Equal(0.5 * hits, heard.TimedTriggerUptime["tag"].Seconds, 9);
        Assert.Contains(31d, Impacts(heard).Where(impact => impact.Slot == "skill_slot_2").Select(impact => impact.Time));
    }

    [Fact]
    public void ASeriesOfImpactsInAGapKeepsOneForTheArrival()
    {
        // B lands three impacts 0.25 s apart from 0, all while A's kill leaves the first enemy dead and the next 1 s away: one lands as it arrives, the others
        // are dropped as before rather than piling onto the arrival.
        var result = Run(Fixture([], health: "100", spacedB: true), 5, retarget: 1);
        // Over the fight B lands that one alone: the others would otherwise follow it from arrival to arrival, each killing the next enemy as it comes.
        Assert.Equal([1d], Impacts(result).Where(impact => impact.Slot == "skill_slot_2").Select(impact => impact.Time));
    }

    private static (double Time, string Slot, double Damage)[] Impacts(DummyFightResult result) =>
        [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.SkillImpact).Select(e => (e.Time, e.WeaponSlot, e.Damage))];

    [Fact]
    public void AUseWhileTheOtherSkillCoolsTriggersAndCutsTheOther()
    {
        // Both deploy at 0, each with the other ready, so nothing triggers. At 10 A comes back while B cools (to 30): the bonus starts and B's cooldown
        // loses 30 s, so B deploys at once, reading the bonus (200), where A's own impact at 10 was read before its trigger (100). At 20 the same again.
        var result = Run(Fixture([Loop]), 25);
        Assert.Equal([(0, "skill_slot_1", 100), (0, "skill_slot_2", 100), (10, "skill_slot_1", 100), (10, "skill_slot_2", 200), (20, "skill_slot_1", 200), (20, "skill_slot_2", 200)],
            Impacts(result));
        // On from 10 to the end, renewed at 20.
        Assert.Equal(15, result.TimedTriggerUptime["tag"].Seconds, 9);
        // Without the rule B waits its 30 s.
        Assert.Equal([0d, 10, 20], Impacts(Run(Fixture([]), 25)).Where(impact => impact.Slot == "skill_slot_1").Select(impact => impact.Time));
        Assert.Equal([0d], Impacts(Run(Fixture([]), 25)).Where(impact => impact.Slot == "skill_slot_2").Select(impact => impact.Time));
        // Without the gate the first use triggers already, with nothing to cut (B is ready): the bonus is on from 0.
        var ungated = Run(Fixture([Loop with { WhileOtherSkillCooling = false }]), 25);
        Assert.Equal(25, ungated.TimedTriggerUptime["tag"].Seconds, 9);
    }

    [Fact]
    public void AStockedSkillCoolsWhileAChargeIsComingBack()
    {
        // B holds two charges, 2 s apart: both go at 0 and 2, and none is back before 30 s. At 10 A's use finds B cooling (a charge coming back), so the cut
        // brings a charge back long before 30. Without the rule nothing comes back before 30.
        var stocked = Impacts(Run(Fixture([Loop], stockedB: true), 15)).Where(impact => impact.Slot == "skill_slot_2").Select(impact => impact.Time).ToArray();
        Assert.Equal([0d, 2], stocked[..2]);
        Assert.Equal(3, stocked.Length);
        Assert.InRange(stocked[2], 10, 12);
        Assert.Equal([0d, 2], Impacts(Run(Fixture([], stockedB: true), 15)).Where(impact => impact.Slot == "skill_slot_2").Select(impact => impact.Time));
    }

    [Fact]
    public void ACooldownFromAStatHoldsTheNextTrigger()
    {
        // A 15 s cooldown: A's use at 10 triggers and brings B in at once; at 20 it's held (10 s since), so B waits to 40, less nothing; at 30 it triggers
        // again (20 s since) and B, cooling to 40, comes at once.
        var result = Run(Fixture([Loop], loopCooldown: 15), 35);
        Assert.Equal([0d, 10, 30], Impacts(result).Where(impact => impact.Slot == "skill_slot_2").Select(impact => impact.Time));
        // A stat that leaves no cooldown is refused.
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => Run(Fixture([Loop], loopCooldown: 0), 5)).Code);
    }

    [Fact]
    public void WithoutSkillsTheRuleNeverFiresAndItsTalentIsNamed()
    {
        var result = Run(Fixture([Loop]), 10, skills: false);
        Assert.Equal(0, result.TimedTriggerUptime.GetValueOrDefault("tag")?.Seconds ?? 0);
        Assert.Contains("This fight has no skills, so these never react to a skill's use, hit or kill: Test", result.Limitations);
    }

    [Fact]
    public void TheStateTakesTheFieldsOnlyWhereTheyFit()
    {
        Assert.Throws<SimulationException>(() => new TimedBuffState([Loop with { On = "hit" }]));
        Assert.Throws<SimulationException>(() => new TimedBuffState([Loop with { Every = 5 }], durations: new Dictionary<string, double> { ["loop_cooldown"] = 5 }));
        // Read as the fight starts, the stat stands in for every: with another skill cooling, a use at 0 turns the key on for 20 s, and one at 2, inside
        // the 5 s, doesn't renew it, so it's off by 21.
        var state = new TimedBuffState([Loop], durations: new Dictionary<string, double> { ["loop_cooldown"] = 5 }) { OtherSkillCooling = _ => true };
        state.Fire("skill_use", 0);
        Assert.True(state.Gates(1).Open("tag", false));
        state.Fire("skill_use", 2);
        Assert.False(state.Gates(21).Open("tag", false));
        // With none cooling, a use gains nothing.
        var none = new TimedBuffState([Loop], durations: new Dictionary<string, double> { ["loop_cooldown"] = 5 }) { OtherSkillCooling = _ => false };
        none.Fire("skill_use", 0);
        Assert.False(none.Gates(1).Open("tag", false));
    }

    // ADR 0045's shape: 10 s of the skill's own bonus on its use, not renewed while on.
    private static readonly SimTriggerDefinition Tend = new() { Talent = "test", Key = "tag", Kind = "buff", On = "skill_use", Duration = 10, NoRenew = true, ForSkillUsed = true };

    private static double DamageBetween(DummyFightResult result, string slot, double from, double to) =>
        result.FirstFightEvents.Where(e => e.Kind is DummyEventKind.SkillImpact or DummyEventKind.SkillTick && e.WeaponSlot == slot && e.Time > from && e.Time <= to).Sum(e => e.Damage);

    [Fact]
    public void ABonusForTheSkillUsedIsThatSkillsAloneFromItsUseForTenSeconds()
    {
        // A (impacts, 10 s cooldown) and B (10 a second for 30 s, read as it deploys) both deploy at 0, each gaining its own bonus first, so A's impact is
        // 200 and B ticks at 20 a second. B's ends at 10 and it's read again: 10 a second from then, though A's use at 10 gains A's bonus again (200), which B
        // never sees. The weapon, the player's state, never has it.
        var result = Run(Fixture([Tend], rateB: true), 25);
        Assert.All(Impacts(result).Where(impact => impact.Slot == "skill_slot_1"), impact => Assert.Equal(200, impact.Damage));
        Assert.Equal(200, DamageBetween(result, "skill_slot_2", 0, 10), 6);
        Assert.Equal(100, DamageBetween(result, "skill_slot_2", 10, 20), 6);
        Assert.All(result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot), shot => Assert.Equal(1, shot.Damage));
        // Each slot's copy: B's from 0 to 10 alone, A's renewed by its uses at 0, 10 and 20.
        Assert.Equal(10, result.TimedTriggerUptime["tag@skill_slot_2"].Seconds, 9);
        Assert.Equal(25, result.TimedTriggerUptime["tag@skill_slot_1"].Seconds, 9);
        // B read live sees its own bonus to 10 s and never A's, which comes on again at 10 and 20.
        var live = Run(Fixture([Tend], rateB: true, liveB: true), 25);
        Assert.Equal(200, DamageBetween(live, "skill_slot_2", 0, 10), 6);
        Assert.Equal(100, DamageBetween(live, "skill_slot_2", 10, 20), 6);
        // Several enemies at once: the weapon still never has it.
        var group = DummyWeaponSimulator.RunAgainstTargets(Fixture([Tend], rateB: true).Pack, Fixture([Tend], rateB: true).Build, Context, new()
        {
            Duration = 25,
            Mode = SimulationMode.Random,
            Iterations = 1,
            DriveSimpleBuffs = true,
            IncludeSkills = true,
            IncludeIncoming = true,
            CaptureFirstFightEvents = true,
            EnemiesAtOnce = 3,
            EnemySpacing = 4
        }, 0, TestContext.Current.CancellationToken);
        Assert.All(group.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot), shot => Assert.Equal(1, shot.Damage));
        // The user's setting is no setting there: on, the weapon stays at 1 and B's ticks after 10 s at 10 a second.
        var set = DummyWeaponSimulator.RunAgainstTargets(Fixture([Tend], rateB: true).Pack, Fixture([Tend], rateB: true).Build, Context.Add("tag", "true"), new()
        {
            Duration = 25,
            Mode = SimulationMode.Random,
            Iterations = 1,
            DriveSimpleBuffs = true,
            IncludeSkills = true,
            IncludeIncoming = true,
            CaptureFirstFightEvents = true
        }, 0, TestContext.Current.CancellationToken);
        Assert.All(set.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot), shot => Assert.Equal(1, shot.Damage));
        Assert.Equal(100, DamageBetween(set, "skill_slot_2", 10, 20), 6);
        // Without the rule nothing is doubled.
        var plain = Run(Fixture([], rateB: true), 25);
        Assert.Equal(100, DamageBetween(plain, "skill_slot_2", 0, 10), 6);
        Assert.All(Impacts(plain).Where(impact => impact.Slot == "skill_slot_1"), impact => Assert.Equal(100, impact.Damage));
    }

    [Fact]
    public void ABonusForTheSkillUsedIsChecked()
    {
        var (pack, _) = Fixture([Tend]);
        var read = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(pack.Pack)).Compiled ?? pack).Pack.Simulation.Triggers.Single();
        Assert.True(read.ForSkillUsed);
        Assert.False((Tend with { On = "hit" }).ForSkillUsedFits);
        Assert.False((Tend with { WhileOtherSkillCooling = true }).ForSkillUsedFits);
        Assert.False((Tend with { Duration = 0 }).ForSkillUsedFits);
        Assert.Throws<SimulationException>(() => new TimedBuffState([Tend with { On = "hit" }]));
        // A skill use can't wait for its key, which no player state holds.
        var error = Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(pack, Fixture([Tend]).Build, Context, new()
        {
            Duration = 5,
            Mode = SimulationMode.Random,
            Iterations = 1,
            DriveSimpleBuffs = true,
            IncludeSkills = true,
            IncludeIncoming = true,
            SkillUse = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = "tag" })
        }, 0, TestContext.Current.CancellationToken));
        Assert.Equal("skill-use-unsupported", error.Code);
    }

    [Fact]
    public void ARuleNamingSkillsHearsOnlyTheirUses()
    {
        // A is used at 0, 10 and 20, and B at 0 alone, so B's use holds a 5 s bonus to 5 s, and A's hold one from each of theirs.
        var plain = Loop with { WhileOtherSkillCooling = false, EveryStat = "", Grant = "", GrantAmount = 0, Duration = 5 };
        double Seconds(params string[] only) => Run(Fixture([plain with { OnlySkills = [.. only] }]), 25).TimedTriggerUptime["tag"].Seconds;
        Assert.Equal((15d, 15d, 5d, 15d), (Seconds(), Seconds("skill_a"), Seconds("skill_b"), Seconds("skill_a", "skill_b")));
        // Stacks count the same uses, each held for the fight.
        double Stacks(params string[] only)
        {
            var (pack, build) = Fixture([plain with { Kind = "stacks", Key = "count", Max = 9, Duration = 60, OnlySkills = [.. only] }]);
            var counted = pack.Pack with { NumericContextInputs = [.. pack.Pack.NumericContextInputs, new() { ID = "count", Name = "Count", Min = 0, Max = 9, Step = 1, Default = 0 }] };
            return Run((Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(counted).Compiled), build), 25).TimedTriggerUptime["count"].MeanStacks!.Value;
        }
        // B's one stack throughout; A's one, two and three, for 10, 10 and 5 s.
        Assert.Equal(1, Stacks("skill_b"), 9);
        Assert.Equal(1.8, Stacks("skill_a"), 9);
        Assert.Equal(2.8, Stacks(), 9);
    }

    [Fact]
    public void AUsePassedOverStartsNoCooldown()
    {
        // B's use at 1 is passed over whole, so it doesn't start the rule's 5 s cooldown and A's at 2 counts. The rule's other events still reach it.
        var state = new TimedBuffState([Loop with { WhileOtherSkillCooling = false, EveryStat = "", Every = 5, Duration = 2, OnlySkills = ["skill_a"], Also = [new() { On = "reload", Gain = 1 }] }]) { UsedSkill = "skill_b" };
        state.Fire("skill_use", 1);
        Assert.False(state.Gates(1.5).Open("tag", false));
        state.UsedSkill = "skill_a";
        state.Fire("skill_use", 2);
        Assert.True(state.Gates(2.5).Open("tag", false));
        state.UsedSkill = null;
        state.Fire("reload", 10);
        Assert.True(state.Gates(11).Open("tag", false));
    }

    [Fact]
    public void ABonusForTheSkillUsedCanNameItsSkills()
    {
        // Rigger's shape, for B alone: A's impacts stay at 100 and B ticks at 20 a second to 10 s.
        var result = Run(Fixture([Tend with { OnlySkills = ["skill_b"] }], rateB: true), 25);
        Assert.All(Impacts(result).Where(impact => impact.Slot == "skill_slot_1"), impact => Assert.Equal(100, impact.Damage));
        Assert.Equal(200, DamageBetween(result, "skill_slot_2", 0, 10), 6);
        Assert.Equal(100, DamageBetween(result, "skill_slot_2", 10, 20), 6);
    }

    [Fact]
    public void ASkillListIsChecked()
    {
        var pack = Fixture([Loop with { OnlySkills = ["skill_a", "skill_b"] }]).Pack.Pack;
        Assert.Equal(["skill_a", "skill_b"], Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(pack)).Pack).Simulation.Triggers.Single().OnlySkills);
        GamePack With(SimTriggerDefinition rule) => pack with { Simulation = pack.Simulation with { Triggers = [rule], Skills = [.. pack.Simulation.Skills, new() { Skill = "skill_shield", Shield = "capacity" }] } };
        bool Refused(SimTriggerDefinition rule) => PackValidator.Validate(With(rule)).Diagnostics.Any(entry => entry.Path == "simulation.triggers[0].onlySkills");
        var row = Loop with { WhileOtherSkillCooling = false, OnlySkills = ["skill_a"] };
        Assert.False(Refused(row));
        Assert.False(Refused(row with { Kind = "ready" }));
        Assert.False(Refused(row with { Kind = "stacks" }));
        Assert.False(Refused(row with { On = "kill", Also = [new() { On = "skill_use", Gain = 1 }] }));
        // An unknown skill, one named twice, a shield, a rule on another event or only reset by a use, and a kind that can't take a list.
        foreach (var bad in new[]
        {
            row with { OnlySkills = ["nope"] }, row with { OnlySkills = ["skill_a", "skill_a"] }, row with { OnlySkills = ["skill_shield"] }, row with { On = "skill_kill" },
            row with { On = "kill", ResetOn = "skill_use" }, row with { Kind = "lockout" }
        })
        { Assert.True(Refused(bad), bad.ToString()); }
        // A rounds rule's whole shape is checked first, and it takes no list.
        var rounds = new SimTriggerDefinition { Talent = "test", Key = "tag", Kind = "rounds", On = "skill_use" };
        Assert.DoesNotContain(PackValidator.Validate(With(rounds)).Diagnostics, entry => entry.Path == "simulation.triggers[0]");
        Assert.Contains(PackValidator.Validate(With(rounds with { OnlySkills = ["skill_a"] })).Diagnostics, entry => entry.Path == "simulation.triggers[0]");
        Assert.Throws<SimulationException>(() => new TimedBuffState([row with { On = "hit" }]));
    }
}
