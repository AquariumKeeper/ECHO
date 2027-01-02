using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Weapons' mod sockets and The Sleigher's own stats (WEAPON_SOCKETS_HANDOFF.md), and seven missing items with six corrections to gear (MISSING_ITEMS_HANDOFF.md),
/// on ShadeTech's figures. Neither was requested; the owner took both on 2027-01-01.
/// </summary>
public sealed class SocketsAndItemsRowsTests : FightTests
{
    private static BuildSnapshot Weapon(string weapon) => FixedBuild($"primary_weapon_{weapon}");

    private static double Total(BuildSnapshot build, string target, string slot = "primary_weapon", int fights = 200, bool every = false) =>
        Math.Round(DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Settings(slot, every).Add("enemy_target", target).Add("enemy_difficulty", "4"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = fights, Seed = 1, DriveSimpleBuffs = true, Distance = 10 },
            cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean);

    private static ImmutableDictionary<string, string> Settings(string slot, bool every)
    {
        var context = Context.SetItem("weapon_slot", slot);
        return every ? context.SetItem("practical_hit_rate", "100").SetItem("practical_headshot_share", "25") : context;
    }

    private static double Output(BuildSnapshot build, string id, params (string Key, string Value)[] settings) =>
        BuildResolver.Resolve(CommittedPack(), build, settings.Aggregate(Settings("primary_weapon", false), (next, entry) => next.SetItem(entry.Key, entry.Value))).BuildOutputs.Single(output => output.Id == id).Value;

    /// <summary>Total DPS before the rows and after: two locked muzzles, and The Sleigher with its own stats rather than Grown Great's.</summary>
    [Theory]
    [InlineData("big_alejandro", "1", 401_803, 410_617)]
    [InlineData("big_alejandro", "6", 489_664, 503_780)]
    [InlineData("sheriff", "1", 443_118, 455_754)]
    [InlineData("sheriff", "6", 609_005, 631_499)]
    [InlineData("the_sleigher", "1", 392_764, 275_790)]
    [InlineData("the_sleigher", "6", 491_511, 308_527)]
    public void EachWeaponIsAsShadeTechFound(string weapon, string target, double before, double after)
    {
        Assert.Equal(after, Total(Weapon(weapon), target));
        Assert.NotEqual(before, after);
    }

    [Theory]
    [InlineData("big_alejandro", 492_096, 507_970)]
    [InlineData("sheriff", 567_310, 586_433)]
    [InlineData("the_sleigher", 492_360, 308_194)]
    public void EachWeaponsBuildDpsIsAsShadeTechFound(string weapon, double before, double after)
    {
        Assert.Equal(after, Math.Round(Output(Weapon(weapon), "build_dps")));
        Assert.NotEqual(before, after);
    }

    /// <summary>A mod that fits since the rows: the Handstop on a weapon that had no underbarrel. Without a mod nothing moved.</summary>
    [Theory]
    [InlineData("vector_sbr_45_acp", 275_857, 300_365)]
    [InlineData("honey_badger", 326_555, 350_614)]
    public void AnUnderbarrelIsWorthWhatShadeTechFound(string weapon, double without, double with)
    {
        Assert.Equal(without, Total(Weapon(weapon), "6"));
        Assert.Equal(with, Total(Weapon(weapon).WithModSelection("primary_weapon", "underbarrel", "weapon_mod_underbarrel_handstop"), "6"));
    }

    /// <summary>The new weapons beside the ones they're compared with, every shot landing.</summary>
    [Theory]
    [InlineData("primary_weapon_ruthless", "primary_weapon_merciless", "6", 200, 991_994, 991_994)]
    [InlineData("primary_weapon_lullaby", "primary_weapon_sweet_dreams", "6", 200, 682_397, 682_397)]
    [InlineData("primary_weapon_inconspicuous", "primary_weapon_sasg_12", "6", 200, 631_047, 631_047)]
    [InlineData("primary_weapon_the_quartermaster", "primary_weapon_uic15_mod2", "6", 200, 672_111, 674_428)]
    [InlineData("primary_weapon_lichtenberg", "primary_weapon_classic_m1a", "6", 200, 559_784, 529_525)]
    [InlineData("sidearm_the_crooked_strap", "sidearm_officer_s_m9_a1", "6", 200, 461_831, 461_831)]
    [InlineData("sidearm_the_crooked_strap", "sidearm_officer_s_m9_a1", "1", 100, 387_803, 377_339)]
    [InlineData("sidearm_the_crooked_strap", "sidearm_officer_s_m9_a1", "3", 100, 418_468, 404_672)]
    public void EachNewWeaponIsAsShadeTechFound(string weapon, string other, string target, int fights, double total, double others)
    {
        var slot = weapon.StartsWith("sidearm", StringComparison.Ordinal) ? "sidearm" : "primary_weapon";
        Assert.Equal(others, Total(FixedBuild(other), target, slot, fights, true));
        Assert.Equal(total, Total(FixedBuild(weapon), target, slot, fights, true));
    }

    /// <summary>Run and Gun: how much more Lichtenberg deals than a Classic M1A, in percent, standing still and moving. ShadeTech's script gives the bonus one hit sooner.</summary>
    [Theory]
    [InlineData("0", 0, 3.9)]
    [InlineData("25", 5.9, 11.2)]
    [InlineData("50", 12.2, 17.0)]
    [InlineData("100", 23.5, 27.5)]
    public void RunAndGunIsWorthWhatShadeTechFound(string headshots, double still, double moving)
    {
        double Of(string weapon, bool moves)
        {
            var context = Settings("primary_weapon", true).SetItem("practical_headshot_share", headshots).SetItem("enemy_difficulty", "4");
            return DummyWeaponSimulator.Run(CommittedPack(), FixedBuild("primary_weapon_" + weapon), moves ? context.Add("run_and_gun_moving", "true") : context,
                new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 400, Seed = 1, DriveSimpleBuffs = true, Distance = 10 }, TestContext.Current.CancellationToken).TotalDps!.Mean;
        }
        var plain = Of("classic_m1a", false);
        Assert.Equal((still, moving), (Math.Round(((Of("lichtenberg", false) / plain) - 1) * 100, 1), Math.Round(((Of("lichtenberg", true) / plain) - 1) * 100, 1)));
    }

    /// <summary>Cloak's and Turmoil's cores count as weapon cores, which Memento and Core Strength read. They can be other cores now.</summary>
    [Theory]
    [InlineData("cloak", 510_937, 527_313)]
    [InlineData("turmoil", 531_980, 549_713)]
    public void ANamedKneepadsCoreCountsAsAWeaponCore(string knees, double before, double after)
    {
        BuildSnapshot With(params string[] items) => FixedBuild(["primary_weapon_classic_m1a", $"knees_{knees}", .. items]).WithAttributeRoll("knees", "core_1", new($"weapon_damage_{knees}", .15));
        Assert.Equal(after, Math.Round(Output(With("backpack_memento"), "build_dps", ("memento_short_buff_active", "true"))));
        Assert.True(before < after);
        var strength = BuildResolver.Resolve(CommittedPack(), With("mask_core_strength_mask", "chest_core_strength_chest", "gloves_core_strength_gloves", "holster_core_strength_holster"), Context);
        Assert.Equal(.17, strength.Calculation.Stats["skill_efficiency"], 9);
        var armor = BuildResolver.Resolve(CommittedPack(), With().WithAttributeRoll("knees", "core_1", new("armor_gear_core", 170_000)), Context);
        Assert.DoesNotContain(armor.Diagnostics, entry => entry.Severity == "error");
    }

    /// <summary>Ember Engine's gloves, holster and kneepads have no mod socket. What a build saved there can be taken off (OperationApplier), and until then it's refused.</summary>
    [Fact]
    public void EmberEnginesGlovesHolsterAndKneepadsTakeNoMod()
    {
        string[] slots = ["gloves", "holster", "knees"];
        var plain = FixedBuild("primary_weapon_classic_m1a", "gloves_ember_engine_gloves", "holster_ember_engine_holster", "knees_ember_engine_kneepads");
        var modded = slots.Aggregate(plain, (next, slot) => next.WithModSelection(slot, "mod_1", "critical_hit_chance_gear_mod").WithModRoll(slot, "mod_1", .06));
        Assert.Equal(376_652, Math.Round(Output(plain, "build_dps")));
        // The three mods were worth 409,986.
        Assert.Equal(["unknown-mod-slot", "unknown-mod-slot", "unknown-mod-slot"],
            BuildResolver.Resolve(CommittedPack(), modded, Context).Diagnostics.Where(entry => entry.Severity == "error").Select(entry => entry.Code));
    }

    /// <summary>Bulldog is a backpack only, and Specter's Gloves are Walker, Harris &amp; Co.'s with 8% Damage to Armor fixed.</summary>
    [Fact]
    public void TheBulldogHolsterIsGoneAndSpectersGlovesAreThere()
    {
        var pack = CommittedPack().Pack;
        Assert.DoesNotContain(pack.Items, item => item.ID == "holster_bulldog");
        Assert.Contains(pack.Items, item => item.ID == "backpack_bulldog");
        var gloves = BuildResolver.Resolve(CommittedPack(), FixedBuild("primary_weapon_acr", "gloves_specter_s_gloves"), Context);
        Assert.Equal(.08, gloves.Calculation.Stats["damage_to_armor"], 9);
        Assert.Contains(gloves.ActiveSets, set => set.SetId == "brand_walker_harris_co");
    }
}
