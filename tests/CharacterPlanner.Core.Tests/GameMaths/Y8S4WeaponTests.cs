using CharacterPlanner.Core.Builds;
using static CharacterPlanner.Core.Tests.GameMaths.Division;

namespace CharacterPlanner.Core.Tests.GameMaths;

/// <summary>
/// Y8S4's weapons on ShadeTech's figures: August, Blackout, Power Spike and Technophobia (Y8S4_WEAPONS_HANDOFF.md), and Sentinel and Blizzard
/// (SENTINEL_BLIZZARD_HANDOFF.md).
/// </summary>
public sealed class Y8S4WeaponTests
{
    // A weapon with its only talent and mods, where it has just one.
    private static BuildSnapshot Hold(string id)
    {
        var item = Compiled.Pack.Items.Single(item => item.ID == id);
        var build = Build().WithEquipment(item.Slot, id);
        foreach (var slot in item.TalentSlots.Where(slot => slot.Choices.Length == 1)) { build = build.WithTalentSelection(item.Slot, slot.ID, slot.Choices[0]); }
        foreach (var slot in item.ModSlots.Where(slot => slot.Choices.Length == 1)) { build = build.WithModSelection(item.Slot, slot.ID, slot.Choices[0]); }
        return build;
    }

    [Theory]
    [InlineData("primary_weapon")]
    [InlineData("secondary_weapon")]
    public void AugustsModsAndConvergent(string slot)
    {
        var bare = Stats(Build().WithEquipment(slot, $"{slot}_august"), Weapon(slot));
        var build = Hold($"{slot}_august");
        var stats = Stats(build, Weapon(slot));
        foreach (var (stat, value) in new[] { ("headshot_damage", 0.4), ("magazine_size", 20), ("critical_hit_chance", 0.15), ("accuracy", 0.2) }) { CloseTo(stats.Of(stat) - bare.Of(stat), value, 1e-12); }

        var active = Stats(build, Weapon(slot).Add("convergent_active", "true"));
        CloseTo(active.Of("accuracy") - stats.Of("accuracy"), 1, 1e-12);
        CloseTo(active.Of("headshot_damage") - stats.Of("headshot_damage"), 1.5, 1e-12);
        // Its two counts add up, to 25; stacks alone give nothing.
        double Stacks(string plain, string bonus) => Stats(build, Weapon(slot).Add("convergent_stacks", plain).Add("convergent_bonus_stacks", bonus)).Of("convergent_total_stacks");
        Assert.Equal((0d, 17d, 25d), (Stacks("0", "0"), Stacks("10", "7"), Stacks("20", "20")));
    }

    [Theory]
    [InlineData("primary_weapon")]
    [InlineData("secondary_weapon")]
    public void SentinelsModsAndSubjugate(string slot)
    {
        var bare = Stats(Build().WithEquipment(slot, $"{slot}_sentinel"), Weapon(slot));
        var build = Hold($"{slot}_sentinel");
        var stats = Stats(build, Weapon(slot));
        foreach (var (stat, value) in new[] { ("headshot_damage", 0.2), ("magazine_size", 20), ("critical_hit_chance", 0.15), ("critical_hit_damage", 0.1) }) { CloseTo(stats.Of(stat) - bare.Of(stat), value, 1e-12); }

        // The setting and the fight's own count don't add up: the higher stands. The second stack needs the first.
        foreach (var (assumed, one, two, factor) in new[] { ("0", false, false, 1), ("1", false, false, 1.15), ("1.5", false, false, 1.225), ("2", false, false, 1.3), ("0", true, false, 1.15), ("0", true, true, 1.3), ("0", false, true, 1), ("2", true, false, 1.3) })
        {
            var context = Weapon(slot).Add("subjugate_assumed_stacks", assumed);
            if (one) { context = context.Add("subjugate_one_stack", "true"); }
            if (two) { context = context.Add("subjugate_two_stacks", "true"); }
            var now = Stats(build, context);
            foreach (var stat in new[] { "weapon_damage_multiplier", "skill_damage_multiplier" }) { CloseTo(now.Of(stat) / stats.Of(stat), factor, 1e-12); }
        }
    }

    /// <summary>The same six skills Apex Engine counts are Guardian skills, and no others.</summary>
    [Fact]
    public void SixSkillsAreGuardianSkills()
    {
        string[] guardians = [.. Compiled.Pack.ActiveSkills.Where(skill => Stats(Build().WithActiveSkillSelection("skill_slot_1", skill.ID)).Of("guardian_skills_equipped") == 1).Select(skill => skill.ID).Order(StringComparer.Ordinal)];
        Assert.Equal(["skill_blackout_seeker", "skill_corrosive_trap", "skill_gas_bomber_drone", "skill_leech_hive", "skill_the_howl", "skill_trophy_system_drone"], guardians);
        Assert.Equal(2, Stats(Build().WithActiveSkillSelection("skill_slot_1", guardians[0]).WithActiveSkillSelection("skill_slot_2", guardians[1])).Of("guardian_skills_equipped"));
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("2", 1.1)]
    [InlineData("5", 1.4)]
    public void OnMyMarkIsTheTotalOverEveryMarkedEnemy(string marked, double factor)
    {
        var build = Hold("primary_weapon_blizzard");
        var (plain, now) = (Stats(build, Weapon("primary_weapon")), Stats(build, Weapon("primary_weapon").Add("on_my_mark_enemies", marked)));
        CloseTo(now.Of("projectile_weapon_damage_multiplier") / plain.Of("projectile_weapon_damage_multiplier"), factor, 1e-12);
        CloseTo(now.Of("weapon_damage_multiplier"), plain.Of("weapon_damage_multiplier"), 1e-12);
    }

    [Theory]
    [InlineData("primary_weapon_august")]
    [InlineData("primary_weapon_sentinel")]
    public void AugustAndSentinelAreExotics(string id)
    {
        bool Refused(BuildSnapshot build) => Resolve(build).Diagnostics.Any(diagnostic => diagnostic.Code == "equipment-limit-exceeded");
        Assert.False(Refused(Hold(id)));
        Assert.True(Refused(Hold(id).WithEquipment("sidearm", "sidearm_regulus")));
    }

    [Theory]
    [InlineData("sidearm_blackout")]
    [InlineData("primary_weapon_power_spike")]
    [InlineData("secondary_weapon_power_spike")]
    public void PerfectTechnophobiaIsHalfMoreToMachines(string id) => Amplifies(Hold(id), 1.5);

    /// <summary>Technophobia goes on every weapon with an ordinary talent, whose list then differs by it alone from what Killer, say, goes on.</summary>
    [Fact]
    public void TechnophobiaGoesWhereOrdinaryTalentsDo()
    {
        string[] Hosts(string talent) => [.. Compiled.Pack.Items.Where(item => item.TalentSlots.Any(slot => slot.Choices.Contains(talent))).Select(item => item.ID)];
        var hosts = Hosts("weapon_talent_technophobia");
        Assert.NotEmpty(hosts);
        Assert.Equal(Hosts("weapon_talent_killer"), hosts);
        foreach (var id in new[] { "primary_weapon_acr", "sidearm_d50" }) { Amplifies(Hold(id).WithTalentSelection(id.StartsWith("sidearm", StringComparison.Ordinal) ? "sidearm" : "primary_weapon", "talent", "weapon_talent_technophobia"), 1.3); }
    }

    private static void Amplifies(BuildSnapshot build, double factor)
    {
        var context = Weapon(build.Equipment.Single(entry => entry.Value.Length > 0).Key);
        var (plain, machine) = (Stats(build, context), Stats(build, context.Add("target_mechanical", "true")));
        foreach (var stat in new[] { "weapon_damage_multiplier", "skill_damage_multiplier" }) { CloseTo(machine.Of(stat) / plain.Of(stat), factor, 1e-12); }
    }
}
