using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Septic Shock's cycle, Atomize on grenades and Tenacity on the committed pack's rows (R278_HANDOFF.md's figures).</summary>
public sealed class SepticTenacityRowsTests : FightTests
{
    private static DummyFightResult R278Fight(BuildSnapshot build, string target, string? enemyHits = "0", double? spacing = null)
    {
        var context = Context.Add("weapon_slot", "primary_weapon").Add("enemy_target", target).Add("enemy_difficulty", "1");
        if (enemyHits is not null) { context = context.SetItem("enemy_hit_rate", enemyHits); }
        return DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, context, new()
        {
            Duration = 120,
            Mode = SimulationMode.Random,
            Iterations = 100,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = true,
            EnemiesAtOnce = spacing is null ? null : 3,
            EnemySpacing = spacing,
            Grenade = spacing is null ? null : "grenade_fragmentation",
            GrenadeUse = spacing is null ? null : new()
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    // Before the cycle: 410,628 and 550,372.
    [InlineData("4", 427297)]
    [InlineData("6", 542729)]
    public void TheScorpiosCycleMovesItsDamage(string target, double total)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_scorpio").WithTalentSelection("primary_weapon", "talent", SepticTalent)
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("shotgun_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("damage_to_armor_weapon_core", 0.12))
            .WithModSelection("primary_weapon", "magazine", "weapon_mod_magazine_venom_glands").WithModSelection("primary_weapon", "muzzle", "weapon_mod_muzzle_aculeus")
            .WithModSelection("primary_weapon", "optics", "weapon_mod_optics_starlight_receptors").WithModSelection("primary_weapon", "underbarrel", "weapon_mod_underbarrel_chelae_grip");
        var fight = R278Fight(build, target);
        Assert.Equal(total, Math.Round(fight.TotalDps!.Mean));
        // The enemy holds the debuff, so the player's state has its key off, and the coverage says so.
        Assert.Contains(fight.Coverage.Talents.SelectMany(talent => talent.Channels), channel => channel.Note.Contains("Septic Shock nine-stack debuff (needs true, now unset)", StringComparison.Ordinal));
    }

    [Theory]
    // Atomize's damage was there before; its reach, 4.86 m in place of 4, takes in enemies 4.5 m away.
    [InlineData(6, 11500)]
    [InlineData(4.5, 21977)]
    public void AtomizeWidensAThrownGrenade(double spacing, double grenades)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_police_m4")
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21))
            .WithEquipment("backpack", "backpack_gila_guard_backpack");
        Assert.Equal(grenades, Math.Round(R278Fight(WithAugment(build, "augment_atomize", "backpack"), "4", spacing: spacing).GrenadeDps!.Mean));
    }

    [Theory]
    // Before: down at 25.8, 17.6 and 18.7 s.
    [InlineData("1", 84.4, 0.85, 67.4, 2429611, 2426749, 0)]
    [InlineData("4", 28.1, 1, 14.1, 673766, 569267, 71035)]
    [InlineData("6", 21.4, 1, 3.6, 168539, 0, 21338)]
    public void TenacityKeepsTheEagleBearersPlayerUp(string target, double down, double downed, double seconds, double held, double removed, double landed)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", "primary_weapon_eagle_bearer").WithTalentSelection("primary_weapon", "talent", TenacityTalent)
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21))
            .WithModSelection("primary_weapon", "magazine", "weapon_mod_magazine_bullet_eyrie").WithModSelection("primary_weapon", "muzzle", "weapon_mod_muzzle_jagged_beak")
            .WithModSelection("primary_weapon", "optics", "weapon_mod_optics_eagle_eye_sight").WithModSelection("primary_weapon", "underbarrel", "weapon_mod_underbarrel_talon_grip")
            .WithEquipment("backpack", "backpack_gila_guard_backpack").WithEquipment("chest", "chest_gila_guard_chest").WithEquipment("gloves", "gloves_gila_guard_gloves")
            .WithEquipment("holster", "holster_gila_guard_holster").WithEquipment("knees", "knees_gila_guard_kneepads").WithEquipment("mask", "mask_gila_guard_mask");
        var incoming = R278Fight(build, target, enemyHits: null).Incoming!;
        var delayed = incoming.Delayed!;
        Assert.Equal((down, downed), (Math.Round(incoming.TimeToDown!.Mean, 1), Math.Round(incoming.DownedFraction, 2)));
        Assert.Equal((seconds, held, removed, landed), (Math.Round(delayed.Seconds, 1), Math.Round(delayed.Held), Math.Round(delayed.Removed), Math.Round(delayed.Landed)));
    }
}
