using System.Collections.Immutable;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0046: Ember Engine's rows (R193, on R192's readings and the owner's calls): Spontaneous Combustion's roll on the player's statuses, its debuff held on
/// each enemy for the triggering burn's run, and the burning row's factor, with burn_tick_damage reading it.
/// </summary>
public sealed class EmberEnginePackTests : FightTests
{
    [Fact]
    public void TheCommittedEmberEngineRowsAreR193s()
    {
        var pack = CommittedPack().Pack;
        const string talent = "gear_talent_spontaneous_combustion";
        Assert.Equal([
            new SimTriggerDefinition { Talent = talent, Key = "target_burning", On = "status_applied", Kind = "status", Status = "burning", Duration = 7, ApplyNow = true,
                OnStatuses = ["bleeding", "blinded", "disoriented", "ensnared", "poisoned", "shocked", "disrupted"], ChanceStat = "combustion_burn_chance", BlockFor = 0.5,
                AnyEnemy = true },
            new SimTriggerDefinition { Talent = talent, Key = "combustion_initial_burn_debuff", On = "status_applied", Kind = "buff", WhileNewlyOn = "burning", DurationFromStatus = true,
                DurationBonusStat = "combustion_debuff_duration_bonus", BlockedBy = talent, ResetOn = "target_death", NoRenew = true }],
            pack.Simulation.Triggers.Where(rule => rule.Talent == talent), new TriggerComparer());
        var burning = pack.Simulation.StatusDamage.Single(row => row.Status == "burning");
        Assert.Equal(new SimTakenFactor { Key = "combustion_initial_burn_debuff", Stat = "combustion_burn_damage_factor" }, burning.TakenFactor);
        Assert.Contains("combustion_burn_damage_factor", pack.Stats.Single(stat => stat.ID == "burn_tick_damage").Formula, StringComparison.Ordinal);
        Assert.All(new[] { talent, "gear_talent_flashpoint", "gear_talent_white_hot" },
            id => Assert.Equal("partial", pack.Talents.Single(entry => entry.ID == id).Coverage!.Status));
    }

    [Fact]
    public void IgnitedsBurnsTakeTheDebuffOnTheCommittedPack()
    {
        // ShadeTech's R193 build in short: the ACR with Ignited and four Ember Engine pieces, the Elite profile on Normal, 90% hits, no enemy fire. Ignited's
        // burns never roll, and each starts the debuff for at least its own run, so every tick takes 1.25: status DPS rises by exactly that, against the
        // same pack without Spontaneous Combustion's rules (R193's figures: 7,250 to 9,063).
        var pack = CommittedPack();
        var build = SetBuild(pack.Pack, "gear_set_ember_engine", 4).WithTalentSelection("primary_weapon", "talent", "weapon_talent_ignited");
        var context = Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("practical_hit_rate", "90");
        DummyFightResult Fight(CompiledPackExpressions rules) => DummyWeaponSimulator.RunAgainstTargets(rules, build, context,
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 10, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken);
        var without = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        {
            Simulation = pack.Pack.Simulation with { Triggers = [.. pack.Pack.Simulation.Triggers.Where(rule => rule.Talent != "gear_talent_spontaneous_combustion")] }
        }).Compiled);
        var (driven, plain) = (Fight(pack), Fight(without));
        Assert.True(plain.StatusDps!.Mean > 0);
        Assert.Equal(1.25, driven.StatusDps!.Mean / plain.StatusDps.Mean, 9);
        Assert.True(driven.TimedTriggerUptime["combustion_initial_burn_debuff"].Seconds > 0);
        // The user's setting changes nothing in the driven fight.
        Assert.Equal(driven.TotalDps!.Mean, DummyWeaponSimulator.RunAgainstTargets(pack, build, context.Add("combustion_initial_burn_debuff", "true"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 10, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean, 9);
    }

    [Fact]
    public void TheSettingRaisesEveryBurnStatically()
    {
        // R193: burn_tick_damage takes the factor, 1.25 with four pieces and the setting on (ShadeTech's build: 45,790 to 57,237).
        var pack = CommittedPack();
        var build = SetBuild(pack.Pack, "gear_set_ember_engine", 4);
        double Tick(ImmutableDictionary<string, string> context) => BuildResolver.Resolve(pack, build, context).Calculation.Stats["burn_tick_damage"];
        Assert.Equal(1.25, Tick(Context.Add("combustion_initial_burn_debuff", "true")) / Tick(Context), 9);
        // At three pieces the setting does nothing.
        var three = SetBuild(pack.Pack, "gear_set_ember_engine", 3);
        Assert.Equal(BuildResolver.Resolve(pack, three, Context).Calculation.Stats["burn_tick_damage"],
            BuildResolver.Resolve(pack, three, Context.Add("combustion_initial_burn_debuff", "true")).Calculation.Stats["burn_tick_damage"], 9);
    }

    // Records compare their lists by reference; this compares the roll's statuses by value.
    private sealed class TriggerComparer : IEqualityComparer<SimTriggerDefinition>
    {
        public bool Equals(SimTriggerDefinition? x, SimTriggerDefinition? y) =>
            x is not null && y is not null && x with { OnStatuses = [] } == y with { OnStatuses = [] } && x.OnStatuses.SequenceEqual(y.OnStatuses);

        public int GetHashCode(SimTriggerDefinition obj) => obj.Key.GetHashCode(StringComparison.Ordinal);
    }
}
