using CharacterPlanner.Core.Builds;
using static CharacterPlanner.Core.Tests.GameMaths.Division;

namespace CharacterPlanner.Core.Tests.GameMaths;

/// <summary>The fifteen specialization nodes that did nothing before, in previews (SPECIALIZATION_NODES_HANDOFF.md).</summary>
public sealed class SpecializationNodeTests
{
    // A node's first tiers with what they need, which stays with none of them: a node without it does nothing.
    private static BuildSnapshot Take(string node, int tiers, string weapon = "primary_weapon_acr")
    {
        string[] needed = node switch
        {
            "gunner_coupler" => ["gunner_incessant_tier_1"],
            "gunner_barrage" or "gunner_emplacement" => ["gunner_supply_line_tier_1"],
            "survivalist_crunch_time" => ["survivalist_survivalist_tactical_link_tier_1"],
            "technician_dismantling" => ["technician_amped_tier_1"],
            _ => []
        };
        return needed.Concat(Enumerable.Range(1, tiers).Select(tier => $"{node}_tier_{tier}"))
            .Aggregate(Build().WithEquipment(Slot(weapon), weapon).WithSpecialization(node[..node.IndexOf('_', StringComparison.Ordinal)]), (build, id) => build.WithSpecializationNode(id, true));
    }

    private static string Slot(string weapon) => weapon.StartsWith("sidearm", StringComparison.Ordinal) ? "sidearm" : "primary_weapon";

    [Theory]
    [InlineData("primary_weapon_uic15_mod2", 0.03)]
    [InlineData("primary_weapon_m700_carbon", 0.03)]
    [InlineData("primary_weapon_acr", 0)]
    [InlineData("primary_weapon_mp5a2", 0)]
    [InlineData("primary_weapon_stoner_lamg", 0)]
    [InlineData("primary_weapon_spas_12", 0)]
    [InlineData("sidearm_d50", 0)]
    public void OneInTheHeadIsForRiflesAndMarksmanRifles(string weapon, double tier)
    {
        double Headshot(int tiers) => Stats(Take("sharpshooter_one_in_the_head", tiers, weapon), Weapon(Slot(weapon))).Of("headshot_damage");
        for (var tiers = 1; tiers <= 5; tiers++) { CloseTo(Headshot(tiers) - Headshot(0), tier * tiers, 1e-12); }
    }

    [Theory]
    [InlineData(1, 1.03)]
    [InlineData(2, 1.06)]
    [InlineData(3, 1.09)]
    [InlineData(4, 1.12)]
    public void DismantlingRaisesDamageToMachines(int tiers, double factor)
    {
        var (none, build, machine) = (Take("technician_dismantling", 0), Take("technician_dismantling", tiers), Weapon("primary_weapon").Add("target_mechanical", "true"));
        BuildSnapshot Phobia(BuildSnapshot on) => on.WithTalentSelection("primary_weapon", "talent", "weapon_talent_technophobia");
        foreach (var stat in new[] { "weapon_damage_multiplier", "skill_damage_multiplier" })
        {
            CloseTo(Stats(build, Weapon("primary_weapon")).Of(stat), Stats(none, Weapon("primary_weapon")).Of(stat), 1e-12);
            CloseTo(Stats(build, machine).Of(stat) / Stats(none, machine).Of(stat), factor, 1e-12);
            CloseTo(Stats(Phobia(build), machine).Of(stat) / Stats(none, machine).Of(stat), 1.3 * factor, 1e-12);
        }
    }

    [Theory]
    [InlineData("gunner_coupler", 1, "coupler_active", "reload_speed", 0.5)]
    [InlineData("gunner_coupler", 3, "coupler_active", "reload_speed", 0.5)]
    [InlineData("gunner_barrage", 1, "barrage_active", "rate_of_fire", 0.05)]
    [InlineData("gunner_emplacement", 1, "emplacement_active", "weapon_handling", 0.1)]
    [InlineData("survivalist_crunch_time", 1, "in_cover", "skill_haste", 0.1)]
    public void ASettingTurnsTheOthersOn(string node, int tiers, string setting, string stat, double bonus)
    {
        var context = Weapon("primary_weapon");
        double Value(int taken, bool on) => Stats(Take(node, taken), on ? context.Add(setting, "true") : context).Of(stat);
        CloseTo(Value(tiers, false), Value(0, false), 1e-12);
        CloseTo(Value(tiers, true) - Value(0, true), bonus, 1e-12);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void CouplersTierIsTheHighestTaken(int tiers) => Assert.Equal(tiers, Stats(Take("gunner_coupler", tiers)).Of("coupler_tier"));
}
