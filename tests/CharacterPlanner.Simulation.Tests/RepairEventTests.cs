using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0058 stage 3b: the player's own skills' repairs send <c>skill_repair</c> and talents' repairs <c>talent_repair</c>; at these and
/// <c>armor_kit</c>, <c>whileArmorBelow</c> reads the armor before the repair, so a gate of 1 lets through only a repair made below full
/// armor (Empathic Resolve). Without enemy fire no repair lands, and the result says so.
/// </summary>
public sealed partial class IncomingFightTests
{
    [Fact]
    public void AKitsGateReadsTheArmorBeforeItsRepair()
    {
        // The kit starts below half armor and repairs all 30 as it ends, at 5.4 s. Read after the repair, armor would be full and a gate
        // of 1 shut; read before, it passes, and the 10 s buff runs from 5.4 s to the fight's end at 9 s.
        var result = Run(KitRule(Buff("armor_kit") with { WhileArmorBelow = 1 }), Kits(9));
        var kit = Assert.Single(result.FirstFightEvents, e => e.Kind == DummyEventKind.ArmorKitUsed);
        Assert.Equal(30, kit.Damage);
        Assert.Equal(9 - kit.Time, result.TimedTriggerUptime["buff"].Seconds, 9);
    }

    private static (CompiledPackExpressions Pack, BuildSnapshot Build) TalentRepairFixture(double whileArmorBelow)
    {
        // Each shot grants a repair of a tenth of max armor; a second rule of the same talent hears the repair.
        var (original, _) = Fixture(Buff("shot") with { Duration = 0.5, Grant = "armor_repair", GrantAmount = 0.1 },
            changes: [("character_armor", "100"), ("character_health", "1000")]);
        var heard = new SimTriggerDefinition { Talent = "test", Key = "heard", Kind = "buff", On = "talent_repair", Duration = 10, WhileArmorBelow = whileArmorBelow };
        return Recompile(original.Pack with
        {
            Selectors = [.. original.Pack.Selectors, new() { ID = "heard", Name = "Heard", Values = ["true"] }],
            Simulation = original.Pack.Simulation with { Triggers = [.. original.Pack.Simulation.Triggers, heard] }
        });
    }

    [Fact]
    public void ATalentsRepairIsATalentRepair()
    {
        // The shot at 0 s repairs at full armor: an ungated rule hears it, one gated at 1 doesn't. The enemy's hit at 1 s lands before the
        // shot then, so that shot's repair is made below full and the gated rule hears it.
        var options = Options with { Duration = 5, DriveSimpleBuffs = true };
        Assert.Equal(5, Run(TalentRepairFixture(0), options).TimedTriggerUptime["heard"].Seconds, 9);
        Assert.Equal(4, Run(TalentRepairFixture(1), options).TimedTriggerUptime["heard"].Seconds, 9);
    }

    [Fact]
    public void ARuleOnATalentRepairCantGrantOne()
    {
        var (original, _) = Fixture(Buff("talent_repair") with { Grant = "armor_repair", GrantAmount = 0.1 });
        Assert.Contains(PackValidator.Validate(original.Pack).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path.EndsWith(".grant", StringComparison.Ordinal));
    }

    [Fact]
    public void ARuleOnATalentRepairCantRefill()
    {
        // The event can come in the middle of a shot, before it spends its round, so a refill there would leave the magazine a round short.
        var (original, _) = Fixture(Buff("talent_repair") with { Refill = true });
        Assert.Contains(PackValidator.Validate(original.Pack).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path.EndsWith(".grant", StringComparison.Ordinal));
    }

    [Fact]
    public void MakeshiftRepairsRepairIsATalentRepair()
    {
        // The enemy's first hit, at 1 s, starts Makeshift Repairs' repair over time, which sends talent_repair as it starts: a 3 s buff from
        // 1 s to 4 s, and again from the hit at 4 s. Without the talent's share nothing repairs and nothing is heard.
        (string, string)[] pools = [("character_armor", "100"), ("character_health", "1000")];
        var options = Options with { Duration = 4.5, DriveSimpleBuffs = true };
        var heard = Run(Fixture(Buff("talent_repair") with { Duration = 3, NoRenew = true },
            changes: [.. pools, ("makeshift_repairs_share", "0.5"), ("makeshift_repairs_duration", "2")]), options);
        Assert.Equal(3.5, heard.TimedTriggerUptime["buff"].Seconds, 9);
        Assert.Equal(0, Run(Fixture(Buff("talent_repair"), changes: pools), options).TimedTriggerUptime["buff"].Seconds);
    }

    [Fact]
    public void AHeadshotCyclesArmorStepIsATalentRepair()
    {
        // The cycle's second shot repairs 1 armor below full (the 1 s hit took all 10 first): a talent_repair, at 1 s, 5 s and 9 s. A 0.5 s
        // rule gated at 1 hears each.
        var (cycle, _) = CycleFixture();
        var heard = new SimTriggerDefinition { Talent = "test", Key = "heard", Kind = "buff", On = "talent_repair", Duration = 0.5, WhileArmorBelow = 1 };
        var result = Run(Recompile(cycle.Pack with
        {
            Selectors = [.. cycle.Pack.Selectors, new() { ID = "heard", Name = "Heard", Values = ["true"] }],
            Simulation = cycle.Pack.Simulation with { Triggers = [.. cycle.Pack.Simulation.Triggers, heard] }
        }), Options with { Duration = 12, DriveSimpleBuffs = true });
        var repairs = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ArmorRepaired && e.Damage == 1).Select(e => e.Time).ToArray();
        Assert.Equal(new double[] { 1, 5, 9 }, repairs);
        Assert.Equal(1.5, result.TimedTriggerUptime["heard"].Seconds, 9);
    }

    [Fact]
    public void WithoutSkillsASkillRepairRuleIsNamed()
    {
        var result = Run(Fixture(Buff("skill_repair")), Options with { DriveSimpleBuffs = true });
        Assert.Equal(0, result.TimedTriggerUptime["buff"].Seconds);
        Assert.Contains(result.Limitations, note => note.StartsWith("This fight has no skills, so these never react", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutEnemyFireNoRepairLandsAndTheResultSaysSo()
    {
        var result = Run(Fixture(Buff("skill_repair")), Options with { IncludeIncoming = false, DriveSimpleBuffs = true });
        Assert.Equal(0, result.TimedTriggerUptime["buff"].Seconds);
        Assert.Contains(result.Limitations, note => note.StartsWith("This fight has no enemy fire, so no repair of the player's lands", StringComparison.Ordinal));
    }
}

public sealed partial class DummyWeaponSimulatorTests
{
    private static DummyFightResult SkillRepairFight(double whileArmorBelow, int hitRate)
    {
        // A test rule on Empathic Resolve's key, on each skill's repair; the Leech Hive repairs at each landed impact, needed or not.
        const string talent = "gear_talent_empathic_resolve";
        var rule = new SimTriggerDefinition { Talent = talent, Key = "empathic_resolve_self_repair", Kind = "buff", On = "skill_repair", Duration = 20, WhileArmorBelow = whileArmorBelow };
        var committed = CommittedPack().Pack;
        var pack = committed with { Simulation = committed.Simulation with { Triggers = [.. committed.Simulation.Triggers.Where(row => row.Talent != talent), rule] } };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        var compiled = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
        var item = pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains(talent)));
        var build = Equip(pack, ["primary_weapon_acr"]).WithEquipment(item.Slot, item.ID)
            .WithTalentSelection(item.Slot, item.TalentSlots.First(slot => slot.Choices.Contains(talent)).ID, talent)
            .WithActiveSkillSelection("skill_slot_1", "skill_leech_hive");
        return DummyWeaponSimulator.RunAgainstTargets(compiled, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "11").Add("enemy_difficulty", "1")
                .Add("enemy_hit_rate", hitRate.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void IntoTheLightsCoverRepairIsATalentRepair()
    {
        // Under enemy fire Into the Light spends its stacks behind cover, each spend a repair: a test rule of the set's talent on
        // talent_repair hears them. Without the cover counts nothing else in this build repairs as a talent, so the rule never fires.
        var result = UmbraFight(CoverRepairHeard(rows: true), fire: true, duration: 18, iterations: 1);
        // The spends at 10 to 13 s (one fight, the first of the cover test's), 0.5 s each.
        Assert.Equal(2, result.TimedTriggerUptime["heard"].Seconds, 9);
        Assert.Equal(0, UmbraFight(CoverRepairHeard(rows: false), fire: true, duration: 18, iterations: 1).TimedTriggerUptime["heard"].Seconds);
    }

    private static CompiledPackExpressions CoverRepairHeard(bool rows)
    {
        var pack = WithUmbraRows(rows).Pack;
        var rule = new SimTriggerDefinition { Talent = "gear_talent_from_the_shadows_into_the_light", Key = "heard", Kind = "buff", On = "talent_repair", Duration = 0.5, NoRenew = true };
        pack = pack with
        {
            Selectors = [.. pack.Selectors, new() { ID = "heard", Name = "Heard", Values = ["true"] }],
            Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers, rule] }
        };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    [Fact]
    public void ASkillsRepairIsASkillRepairAndAGateOfOneNeedsArmorBelowFull()
    {
        // No enemy fire: armor stays full, yet the hive's repairs land, so an ungated rule hears them and one gated at 1 never does.
        var full = SkillRepairFight(0, 0);
        Assert.Contains(full.FirstFightEvents, e => e.Kind == DummyEventKind.SkillImpact);
        Assert.True(full.TimedTriggerUptime["empathic_resolve_self_repair"].Seconds > 0);
        Assert.Equal(0, SkillRepairFight(1, 0).TimedTriggerUptime["empathic_resolve_self_repair"].Seconds);
        // Under fire, armor is below full when some of them land.
        Assert.True(SkillRepairFight(1, 30).TimedTriggerUptime["empathic_resolve_self_repair"].Seconds > 0);
    }
}
