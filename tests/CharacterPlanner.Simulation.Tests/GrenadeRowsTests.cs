using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADRs 0077 and 0078: the grenades and their talents on the committed pack's rows (R273, R275 and R276).</summary>
public sealed class GrenadeRowsTests : FightTests
{
    // An M4 at the CLI's default rolls, with one item at its own, and a talent on it (or on the M4).
    private static BuildSnapshot R273Build(string slot = "", string item = "", string talent = "", params (string Slot, string Id, double Value)[] rolls)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_police_m4")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21));
        if (item.Length > 0) { build = build.WithEquipment(slot, item); }
        foreach (var (place, id, value) in rolls) { build = build.WithAttributeRoll(slot, place, new AttributeRoll(id, value)); }
        return talent.Length > 0 ? build.WithTalentSelection(slot, "talent", talent) : build;
    }

    private static readonly (string, string, double)[] RedRolls =
        [("core_1", "weapon_damage_gear_core", 0.15), ("minor_1", "critical_hit_chance_gear_minor", 0.06), ("minor_2", "critical_hit_damage_gear_minor", 0.12)];

    private static BuildSnapshot R273Build(string which) => which switch
    {
        "hoarder" => R273Build("chest", "chest_collector", "gear_talent_hoarder", RedRolls),
        "mad_bomber" => R273Build("chest", "chest_n_5_11_tactical_chest", "gear_talent_mad_bomber"),
        "one_in_the_hand" => R273Build("backpack", "backpack_acosta_s_go_bag", "gear_talent_one_in_the_hand_two_in_the_bag",
            ("core_1", "skill_tier_gear_core", 1), ("minor_1", "skill_damage_gear_minor", 0.1), ("minor_2", "skill_haste_gear_minor", 0.12)),
        "fireworks" => R273Build("backpack", "backpack_festive_delivery", "gear_talent_fireworks_show"),
        "sledgehammer" => R273Build("primary_weapon", "", "weapon_talent_sledgehammer"),
        "over_the_top" => R273Build("gloves", "gloves_bloody_knuckles", "gear_talent_over_the_top", RedRolls),
        "over_the_top_mad_bomber" => R273Build("over_the_top").WithEquipment("chest", "chest_n_5_11_tactical_chest").WithTalentSelection("chest", "talent", "gear_talent_mad_bomber"),
        "unstoppable" => R273Build("backpack", "backpack_backbone", "gear_talent_perfect_unstoppable_force"),
        _ => R273Build()
    };

    private static DummyFightResult R273Fight(BuildSnapshot build, int? enemies, double? spacing, string? grenade = "grenade_concussion", int iterations = 100, string target = "4",
        bool underFire = false) =>
        DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            (underFire ? Context : Context.Add("enemy_hit_rate", "0")).Add("weapon_slot", "primary_weapon").Add("enemy_target", target).Add("enemy_difficulty", "1"),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = enemies is not null || underFire,
                IncludeSkills = build.ActiveSkillSelections.Count > 0,
                EnemiesAtOnce = enemies,
                EnemySpacing = spacing,
                Grenade = grenade,
                GrenadeUse = grenade is null ? null : new() { When = SkillUseCondition.Ready }
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    // R273_HANDOFF.md: total, weapon and grenade DPS, throws a fight, and the uptime it names.
    [InlineData("none", null, null, 286330.55, 267384.33, 18946.23, 3, "", 0)]
    [InlineData("none", 3, 3d, 318034.63, 262149.61, 55885.02, 3, "", 0)]
    [InlineData("hoarder", 3, 3d, 520382.96, 287503.67, 232879.29, 9, "", 0)]
    [InlineData("mad_bomber", 3, 3d, 873789.10, 159048.09, 714741.01, 40.91, "mad_bomber_aiming", 0.2557)]
    [InlineData("one_in_the_hand", 3, 3d, 364783.59, 255583.80, 109199.79, 7, "acosta_skill_tier_active", 0.125)]
    [InlineData("none", 5, 5d, 296483.96, 265813.73, 30670.23, 3, "", 0)]
    [InlineData("fireworks", 5, 5d, 344643.57, 262198.62, 82444.95, 3, "", 0)]
    [InlineData("sledgehammer", 3, 3d, 318034.63, 262254.85, 55779.78, 3, "sledgehammer_target_marked", 0.0345)]
    [InlineData("over_the_top", 3, 3d, 359028.96, 304633.10, 54395.86, 3, "seeing_red_active", 0.1667)]
    [InlineData("unstoppable", 3, 3d, 408350.71, 352615.87, 55734.83, 3, "unstoppable_force_stacks", 0.9771)]
    public void TheGrenadeRowsReproduceShadeTechsFigures(string which, int? enemies, double? spacing, double total, double weapon, double thrown, double throws, string key, double uptime)
    {
        var fight = R273Fight(R273Build(which), enemies, spacing);
        Assert.Equal((total, weapon, thrown, throws), (Math.Round(fight.TotalDps!.Mean, 2), Math.Round(fight.WeaponDps.Mean, 2),
            Math.Round(fight.GrenadeDps!.Mean, 2), Math.Round(fight.GrenadeThrows!.Value, 2)));
        if (key.Length > 0) { Assert.Equal(uptime, Math.Round(fight.TimedTriggerUptime[key].Fraction, 4)); }
    }

    [Theory]
    // R275_HANDOFF.md: Over the top's cooldown cut, and Fireworks Show drawing no enemy twice (its scratch engine's figures).
    [InlineData("over_the_top_mad_bomber", 3, 3d, 933286.08, 738263.59, 0.7444)]
    [InlineData("fireworks", 3, 3d, 339884.45, 77533.63, null)]
    [InlineData("fireworks", 5, 3d, 454213.53, 193419.25, null)]
    [InlineData("fireworks", 8, 3d, 525110.61, 264949.09, null)]
    public void TheGrenadeCorrectionsReproduceShadeTechsFigures(string which, int enemies, double spacing, double total, double thrown, double? seeingRed)
    {
        var fight = R273Fight(R273Build(which), enemies, spacing);
        Assert.Equal((total, thrown), (Math.Round(fight.TotalDps!.Mean, 2), Math.Round(fight.GrenadeDps!.Mean, 2)));
        if (seeingRed is { } uptime) { Assert.Equal(uptime, Math.Round(fight.TimedTriggerUptime["seeing_red_active"].Fraction, 4)); }
    }

    [Theory]
    // R276_HANDOFF.md, three enemies 3 m apart: total and grenade DPS and throws a fight, then the total and Seeing Red's uptime with Over the top.
    [InlineData("fragmentation", 297415.21, 19160.98, 3, 338039.83, 0.1667)]
    [InlineData("cluster", 283247.41, 9560.45, 1, 317185.59, 0)]
    [InlineData("riot_foam", 273089.68, 0, 1, 317019.43, 0.1667)]
    [InlineData("flashbang", 270217.27, 1.21, 3, 311988.03, 0.1667)]
    [InlineData("incendiary", 280671.01, 0.90, 3, 323895.53, 0.1667)]
    [InlineData("emp", 270217.27, 0, 3, 311988.03, 0.1667)]
    public void TheSpecializationGrenadesReproduceShadeTechsFigures(string grenade, double total, double thrown, double throws, double overTheTop, double seeingRed)
    {
        var fight = R273Fight(R273Build(), 3, 3, "grenade_" + grenade);
        Assert.Equal((total, thrown, throws), (Math.Round(fight.TotalDps!.Mean, 2), Math.Round(fight.GrenadeDps!.Mean, 2), Math.Round(fight.GrenadeThrows!.Value, 2)));
        var red = R273Fight(R273Build("over_the_top"), 3, 3, "grenade_" + grenade);
        Assert.Equal((overTheTop, seeingRed), (Math.Round(red.TotalDps!.Mean, 2), Math.Round(red.TimedTriggerUptime["seeing_red_active"].Fraction, 4)));
    }

    [Theory]
    // R276_HANDOFF.md, one enemy at a time firing back: blocked shots and the time to down. Before the stats, nothing was blocked and it was 3.93 s.
    [InlineData("", "", "4", 0d, 3.93)]
    [InlineData("grenade_flashbang", "", "4", 29.98, 8.07)]
    [InlineData("grenade_incendiary", "", "4", 24.80, 7.36)]
    [InlineData("", "skill_blinder_firefly", "4", 28.00, 7.99)]
    [InlineData("", "skill_banshee_pulse", "4", 22.00, 7.16)]
    [InlineData("", "skill_firestarter_chem_launcher", "4", 12.45, 5.79)]
    // An elite keeps firing while it burns, but not blind.
    [InlineData("grenade_incendiary", "", "6", 0d, 4.33)]
    [InlineData("grenade_flashbang", "", "6", null, 12.95)]
    public void StatusesThatStopEnemyFireReproduceShadeTechsFigures(string grenade, string skill, string target, double? blocked, double down)
    {
        var build = skill.Length > 0 ? R273Build().WithActiveSkillSelection("skill_slot_1", skill) : R273Build();
        var fight = R273Fight(build, null, null, grenade.Length > 0 ? grenade : null, target: target, underFire: true);
        if (blocked is { } shots) { Assert.Equal(shots, Math.Round(fight.Incoming!.BlockedShots, 2)); }
        Assert.Equal(down, Math.Round(fight.Incoming!.TimeToDown!.Mean, 2));
    }

    [Fact]
    public void WhichEnemiesEachStatusStopsIsThePacks()
    {
        // R276: blind and disorient stop everyone but machines (2) and the raid bosses (15, 16 and 18); burn normal and veteran enemies (1, 3
        // and 4) and Mayhem (19).
        var pack = CommittedPack();
        var build = R273Build();
        int[] targets = [.. Enumerable.Range(0, (int)pack.Pack.NumericContextInputs.Single(input => input.ID == "enemy_target").Max + 1)];
        int[] Stopping(string stat) => [.. targets.Where(target => BuildResolver.Resolve(pack, build,
            Context.Add("weapon_slot", "primary_weapon").Add("enemy_target", $"{target}")).Calculation.Stats[stat] == 1)];
        int[] everyone = [.. targets.Except([0, 2, 15, 16, 18])];
        Assert.Equal(everyone, Stopping("enemy_blind_stops_fire"));
        Assert.Equal(everyone, Stopping("enemy_disorient_stops_fire"));
        Assert.Equal([1, 3, 4, 19], Stopping("enemy_burn_stops_fire"));
    }

    [Fact]
    public void TheCommittedPackCarriesItsGrenadeRows()
    {
        var rows = CommittedPack().Pack.Simulation;
        Assert.Equal(["concussion", "fragmentation", "cluster", "riot_foam", "flashbang", "incendiary", "emp"], rows.Grenades.Select(row => row.Id["grenade_".Length..]));
        // R276: Hoarder's setting is gone, and its second hit reads none.
        Assert.DoesNotContain(CommittedPack().Pack.NumericContextInputs, input => input.ID == "hoarder_extra_enemies");
        Assert.Empty(Assert.Single(rows.GrenadeExtraHits).Key);
        var grenade = rows.Grenades[0];
        Assert.Equal(("grenade_concussion", "concussion_grenade_damage", "damage_to_armor", 3d, 1d, 0.6), (grenade.Id, grenade.Damage, grenade.ArmorStat, grenade.Within, grenade.Full, grenade.Edge));
        Assert.Equal(["gear_talent_hoarder", "gear_talent_mad_bomber", "gear_talent_one_in_the_hand_two_in_the_bag", "gear_talent_perfect_mad_bomber"],
            rows.GrenadeRefills.Select(row => row.Talent).Order(StringComparer.Ordinal));
        Assert.Equal("gear_talent_hoarder", Assert.Single(rows.GrenadeExtraHits).Talent);
        Assert.Equal("gear_talent_fireworks_show", Assert.Single(rows.GrenadeFireworks).Talent);
        // R272's offer, taken in R273's addendum: a skill's kill of any enemy counts for these.
        var skillKills = rows.Triggers.Where(rule => rule.On == "skill_kill" && rule.Talent.StartsWith("weapon_talent_", StringComparison.Ordinal)).ToArray();
        foreach (var talent in new[] { "outsider", "preservation", "salvage" })
        {
            Assert.All(new[] { "", "perfect_" }, variant =>
                Assert.True(Assert.Single(skillKills, rule => rule.Talent == $"weapon_talent_{variant}{talent}").AnyEnemy));
        }
    }

    [Theory]
    // The grenade's damage reads Atomize, so only a fight that throws none leaves the augment idle.
    [InlineData(null, true)]
    [InlineData("grenade_concussion", false)]
    public void AtomizeIsNamedAsDoingNothingUnlessAGrenadeIsThrown(string? grenade, bool named)
    {
        var build = WithAugment(R273Build(), "augment_atomize", "primary_weapon");
        var notes = R273Fight(build, 3, 3, grenade, iterations: 1).Limitations;
        Assert.Equal(named, notes.Contains("These Prototype augments do nothing in fights: Atomize"));
    }
}
