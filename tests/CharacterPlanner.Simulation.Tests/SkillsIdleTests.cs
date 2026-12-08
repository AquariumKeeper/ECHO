using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0056: a key on while no skill is deployed or on cooldown (Streamline), in driven fights with skills: off while a slot's use is out or
/// its cooldown runs, and throughout with a shield; on with no skills, or while a held skill waits. Driven fights without skills keep the
/// setting. The committed pack carries Streamline's rows since r216.candidate.1 (R216); these tests put the ordinary one in or take them out.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string Streamline = "weapon_talent_streamline", StreamlineKey = "streamline_active";

    [Fact]
    public void TheCommittedPackCarriesStreamlinesRows() => Assert.Equal(
        [new SimSkillsIdle { Talent = Streamline, Key = StreamlineKey }, new SimSkillsIdle { Talent = "weapon_talent_perfect_streamline", Key = StreamlineKey }],
        CommittedPack().Pack.Simulation.SkillsIdle);

    private static CompiledPackExpressions IdlePack(bool idle, SimTriggerDefinition? rule = null)
    {
        var pack = CommittedPack().Pack;
        pack = pack with
        {
            Simulation = pack.Simulation with
            {
                SkillsIdle = idle ? [new() { Talent = Streamline, Key = StreamlineKey }] : [],
                Triggers = rule is null ? pack.Simulation.Triggers : [.. pack.Simulation.Triggers, rule]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    private static DummyFightResult StreamlineFight(CompiledPackExpressions pack, string setting, string? skill = null, bool withSkills = true, double? heldFor = null,
        string? heldForKey = null)
    {
        var build = Equip(pack.Pack, ["primary_weapon_acr"]).WithTalentSelection("primary_weapon", "talent", Streamline);
        if (skill is not null) { build = build.WithActiveSkillSelection("skill_slot_1", skill); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0")
                .SetItem(StreamlineKey, setting),
            new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = withSkills,
                IncludeShield = withSkills && skill?.EndsWith("_shield", StringComparison.Ordinal) == true,
                SkillUse = heldFor is { } seconds
                    ? ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.AfterSeconds, Seconds = seconds })
                    : heldForKey is not null
                    ? ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = heldForKey })
                    : ImmutableDictionary<string, SkillUseCondition>.Empty
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static double IdleSeconds(DummyFightResult result) =>
        result.TimedTriggerUptime.TryGetValue(StreamlineKey, out var uptime) ? uptime.Seconds : 0;

    [Fact]
    public void WithNoSkillEquippedStreamlineIsOnThroughout()
    {
        var driven = StreamlineFight(IdlePack(true), "");
        Assert.Equal(60, IdleSeconds(driven), 6);
        // As the setting on throughout, whatever the user set.
        Assert.Equal(StreamlineFight(IdlePack(false), "true").WeaponDps.Mean, driven.WeaponDps.Mean, 6);
        Assert.Contains(driven.Limitations, note => note.Contains("Streamline is on only while no skill is out or cooling", StringComparison.Ordinal));
        Assert.Contains("Set from the skills' uses and cooldowns, not chosen", driven.Coverage.InputBasis, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("skill_assault_turret")] // out for the whole fight
    [InlineData("skill_explosive_sticky_bomb")] // cooling from each throw
    [InlineData("skill_crusader_shield")] // a shield is up or cooling throughout
    public void ASkillOutOrCoolingHoldsStreamlineOff(string skill)
    {
        var driven = StreamlineFight(IdlePack(true), "true", skill);
        Assert.True(IdleSeconds(driven) < 0.5, $"{skill}: {IdleSeconds(driven)}");
        // The weapon deals what it does with the setting off.
        Assert.Equal(StreamlineFight(IdlePack(false), "", skill).WeaponDps.Mean, driven.WeaponDps.Mean, 6);
    }

    [Fact]
    public void AHeldSkillLeavesStreamlineOnUntilItsUse()
    {
        // A turret held for 20 s: nothing out or cooling until it deploys, then out to the fight's end. The time on is measured at the
        // fight's reads, so it runs to the first read after the deploy.
        var held = StreamlineFight(IdlePack(true), "", "skill_assault_turret", heldFor: 20);
        Assert.InRange(IdleSeconds(held), 19.9, 20.1);
        var off = StreamlineFight(IdlePack(true), "", "skill_assault_turret");
        Assert.True(held.WeaponDps.Mean > off.WeaponDps.Mean);
    }

    [Fact]
    public void StreamlineComesBackOnWhileAReadySkillIsHeld()
    {
        // A Sniper Turret (a 20 s cooldown from its use) used only while a key some reload turns on for 0.5 s holds: each use's cooldown
        // runs, then the turret is ready and held until the next reload, and Streamline is on meanwhile; off again from the next use.
        var reloaded = new SimTriggerDefinition { Talent = Streamline, Key = "galvanize_active", On = "reload", Kind = "buff", Duration = 0.5 };
        var pack = IdlePack(true, reloaded);
        var held = StreamlineFight(pack, "", "skill_sniper_turret", heldForKey: "galvanize_active");
        Assert.True(held.SkillUses["skill_slot_1"].Uses >= 2, $"uses: {held.SkillUses["skill_slot_1"].Uses}");
        Assert.InRange(IdleSeconds(held), 1, 59);
        // The weapon deals more than with the setting off throughout, and less than with it on.
        var off = StreamlineFight(IdlePack(false, reloaded), "", "skill_sniper_turret", heldForKey: "galvanize_active");
        var on = StreamlineFight(IdlePack(false, reloaded), "true", "skill_sniper_turret", heldForKey: "galvanize_active");
        Assert.True(held.WeaponDps.Mean > off.WeaponDps.Mean && held.WeaponDps.Mean < on.WeaponDps.Mean, $"{off.WeaponDps.Mean} < {held.WeaponDps.Mean} < {on.WeaponDps.Mean}");
    }

    [Fact]
    public void FightsWithoutSkillsKeepStreamlinesSetting()
    {
        var on = StreamlineFight(IdlePack(true), "true", "skill_assault_turret", withSkills: false);
        Assert.False(on.TimedTriggerUptime.ContainsKey(StreamlineKey));
        Assert.Equal(StreamlineFight(IdlePack(false), "true", "skill_assault_turret", withSkills: false).WeaponDps.Mean, on.WeaponDps.Mean, 6);
        Assert.True(on.WeaponDps.Mean > StreamlineFight(IdlePack(true), "", "skill_assault_turret", withSkills: false).WeaponDps.Mean);
        Assert.Contains(on.Limitations, note => note.Contains("Without skills in the fight, Streamline keeps its setting", StringComparison.Ordinal));
    }
}
