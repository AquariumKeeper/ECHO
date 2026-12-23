using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Enemy status resistance from r269.candidate.1 (R269, ADR 0075): eight resistance stats by target profile and the rows naming them. The
/// fights reproduce ShadeTech's figures: 100 random fights of 120 s, seed 1, driven, at Normal.
/// </summary>
public sealed class StatusResistanceRowsTests : FightTests
{
    [Fact]
    public void TheCommittedPackCarriesR269sRows()
    {
        var compiled = CommittedPack();
        string[] stats = ["burn", "bleed", "poison", "shock", "ensnare", "blind", "disorient", "disrupt"];
        Assert.Equal(["burning", "bleeding", "poisoned", "shocked", "ensnared", "blinded", "disoriented", "disrupted"],
            compiled.Pack.Simulation.StatusResistance.Select(row => row.Status));
        Assert.Equal(stats.Select(name => $"enemy_target_{name}_resistance"), compiled.Pack.Simulation.StatusResistance.Select(row => row.Stat));
        // ADR 0075's table, each profile's most common values, in that order; an immunity keeps the source's sum, 1 or 1.35.
        var build = BuildSnapshot.Create(compiled.Pack);
        double[] Resistances(int profile)
        {
            var context = Context.Add("enemy_target", profile.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var values = BuildResolver.Resolve(compiled, build, context).Calculation.Stats;
            return [.. stats.Select(name => Math.Round(values[$"enemy_target_{name}_resistance"], 9))];
        }
        double[] Every(double value) => [.. Enumerable.Repeat(value, 8)];
        foreach (var (profiles, expected) in new (int[], double[])[]
        {
            ([0, 1, 3], Every(0)), ([2], [1, 1, 1, 0, 1, 1, 1, 0]), ([4], Every(0.2)), ([5], [0.25, 0.25, 0.25, 0.6, 0.75, 0.25, 0.25, 0.25]), ([6], Every(0.5)),
            ([7, 8, 9, 10, 16, 17, 19], Every(0.35)), ([11], Every(0.6)), ([12], [0.35, 0.35, 0.35, 0.85, 0.85, 0.35, 0.35, 0.35]),
            ([13], [0.35, 0.35, 0.35, 0.7, 0.85, 0.35, 0.35, 0.35]), ([14], [0.6, 0.6, 0.6, 0.6, 0.6, 0.6, 0.6, 1.35]),
            ([15], [1.35, 0.35, 0.35, 0.7, 0.85, 0.35, 0.35, 0.35]), ([18], [1.35, 0.35, 0.35, 1.35, 0.35, 0.35, 0.35, 0.35]),
            ([20], [0.35, 0.35, 0.35, 0.85, 0.35, 0.35, 0.35, 0.35])
        })
        { Assert.All(profiles, profile => Assert.Equal(expected, Resistances(profile))); }
    }

    private static DummyFightResult R269Fight(BuildSnapshot build, string target, string slot = "primary_weapon", bool skills = false)
    {
        var context = Context.SetItem(GamePack.WeaponSlotSelector, slot).Add("enemy_target", target).Add("enemy_difficulty", "1");
        return DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, skills ? context.Add("enemy_hit_rate", "0") : context,
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 100, Seed = 1, DriveSimpleBuffs = true, IncludeSkills = skills, IncludeIncoming = skills },
            cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("1", 214558.33, 1785.61, 0.0230)]
    [InlineData("4", 279181.28, 5683.24, 0.0873)]
    [InlineData("6", 311617.79, 9984.20, 0.1667)]
    public void TraumasBleedMeetsTheEnemysResistanceAsShadeTechFound(string target, double total, double status, double uptime)
    {
        var fight = R269Fight(R266M4("chest", "gear_talent_trauma"), target);
        Assert.Equal((total, status, uptime), (Math.Round(fight.TotalDps!.Mean, 2), Math.Round(fight.StatusDps!.Mean, 2),
            Math.Round(fight.TargetStatusUptime["bleeding"].Fraction, 4)));
    }

    // The Firestarter in hand, with Dragon's Glare's 7.7 s burns: Primer Rounds' cut comes off an immune enemy's resistance too.
    [Theory]
    [InlineData("1", 221326.00, 2805.95, 0.0284)]
    [InlineData("2", 281503.96, 3086.17, 0.0351)]
    [InlineData("5", 342577.36, 11360.67, 0.1460)]
    [InlineData("6", 364656.19, 17366.53, 0.2282)]
    [InlineData("15", 360219.43, 3649.92, 0.0385)]
    public void PrimerRoundsCutsTheEnemysResistanceAsShadeTechFound(string target, double total, double status, double uptime)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("holster", "holster_imperial_dynasty")
            .WithAttributeRoll("holster", "core_1", new AttributeRoll("skill_tier_gear_core", 1))
            .WithAttributeRoll("holster", "minor_1", new AttributeRoll("status_effects_gear_minor", 0.1))
            .WithAttributeRoll("holster", "minor_2", new AttributeRoll("hazard_protection_gear_minor", 0.1))
            .WithTalentSelection("holster", "talent", "gear_talent_dragon_s_glare")
            .WithEquipment("sidearm", "sidearm_firestarter")
            .WithAttributeRoll("sidearm", "core_1", new AttributeRoll("shotgun_damage_firestarter", 0.11599999999999999))
            .WithAttributeRoll("sidearm", "minor_1", new AttributeRoll("health_damage_firestarter", 0.075))
            .WithTalentSelection("sidearm", "talent", "weapon_talent_primer_rounds");
        var fight = R269Fight(build, target, "sidearm");
        Assert.Equal((total, status, uptime), (Math.Round(fight.TotalDps!.Mean, 2), Math.Round(fight.StatusDps!.Mean, 2),
            Math.Round(fight.TargetStatusUptime["burning"].Fraction, 4)));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("6")]
    [InlineData("18")]
    public void AShockTrapsShockMeetsTheEnemysResistance(string target)
    {
        // Normal enemies resist no shock, Hunters half and Steel is immune, so nothing is said of immunity not being modeled.
        var build = R266M4Bare().WithActiveSkillSelection("skill_slot_1", "skill_shock_trap");
        var fight = R269Fight(build, target, skills: true);
        Assert.Equal(target != "18", fight.TargetStatusUptime["shocked"].Fraction > 0);
        Assert.Contains(fight.Limitations, note => note.StartsWith("Control skills put their status on", StringComparison.Ordinal));
        Assert.DoesNotContain(fight.Limitations, note => note.Contains("no immunity is modeled", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("1", 218047.65, 7140.81, 0)]
    [InlineData("2", 275248.47, 14772.98, 0)]
    [InlineData("6", 323720.50, 16590.57, 5309.00)]
    public void ABurnStickysBurnMeetsTheEnemysResistanceAsShadeTechFound(string target, double total, double impact, double burn)
    {
        var build = R266M4Bare().WithActiveSkillSelection("skill_slot_1", "skill_burn_sticky_bomb");
        var fight = R269Fight(build, target, skills: true);
        Assert.Equal((total, impact, burn), (Math.Round(fight.TotalDps!.Mean, 2), Math.Round(fight.SkillDps!.Impact.Mean, 2),
            Math.Round(fight.SkillDps.ContinuousWindow.Mean, 2)));
    }
}
