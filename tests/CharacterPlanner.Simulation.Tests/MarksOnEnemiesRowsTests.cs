using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    // As the CLI equips an item: each slot with one choice takes it, an attribute at its highest roll.
    private protected static BuildSnapshot CliEquip(BuildSnapshot build, string itemId)
    {
        var pack = CommittedPack().Pack;
        var item = pack.Items.Single(candidate => candidate.ID == itemId);
        build = build.WithEquipment(item.Slot, item.ID);
        foreach (var slot in item.AttributeSlots.Where(slot => slot.Choices.Length == 1))
        {
            var attribute = pack.Attributes.Single(candidate => candidate.ID == slot.Choices[0].AttributeID);
            build = build.WithAttributeRoll(item.Slot, slot.ID, new(attribute.ID, PrototypeRules.RollBounds(attribute, slot.Choices[0], false).Highest()));
        }
        foreach (var slot in item.ModSlots.Where(slot => slot.Choices.Length == 1))
        {
            var mod = pack.Mods.Single(candidate => candidate.ID == slot.Choices[0]);
            build = build.WithModSelection(item.Slot, slot.ID, mod.ID);
            if (pack.Attributes.SingleOrDefault(candidate => candidate.ID == mod.RollAttributeID) is { } roll)
            {
                build = build.WithModRoll(item.Slot, slot.ID, new AttributeRollBounds(roll.Min, roll.Max, roll.Step).Highest());
            }
        }
        return item.TalentSlots.Where(slot => slot.Choices.Length == 1).Aggregate(build, (next, slot) => next.WithTalentSelection(item.Slot, slot.ID, slot.Choices[0]));
    }

    // The named items, and 5.11 Tactical in the gear slots they leave.
    private protected static BuildSnapshot R227Build(params string[] items)
    {
        var pack = CommittedPack().Pack;
        string Slot(string id) => pack.Items.Single(item => item.ID == id).Slot;
        var slots = items.Select(Slot).ToHashSet(StringComparer.Ordinal);
        return items.Concat(FiveElevenSix.Where(id => !slots.Contains(Slot(id)))).Aggregate(BuildSnapshot.Create(pack), CliEquip);
    }

    private protected static double On(DummyFightResult result, string key) => Math.Round(result.TimedTriggerUptime[key].Seconds, 2);

    private protected static (double Dps, double Kills) Dps(DummyFightResult result) => (Math.Round(result.WeaponDps.Mean), result.Kills);
}

/// <summary>
/// ADR 0061's rows, from r227.candidate.1 (R225 to R227, on r223.candidate.1): Opportunistic's and Veer Override's marks as damage-taken
/// factors, Ostracize's one mark among two or more enemies, and Agonizing Bite's roaming mark. The fights reproduce ShadeTech's figures (120 s,
/// seed 1, target 5 at Normal, no headshots; enemy fire at a hit rate of 0 in R226's fights, and where several enemies or skills need it
/// in R225's and R227's), on builds as the CLI
/// makes them: 5.11 Tactical in every gear slot not named, and each named item's fixed attributes, mods and talents.
/// </summary>
public sealed class MarksOnEnemiesRowsTests : FightTests
{
    private static readonly DummyFightOptions ThreeAtOnce = new() { EnemiesAtOnce = 3, FocusSeconds = 2, IncludeIncoming = true };

    [Fact]
    public void TheCommittedPackCarriesR225ToR227sRows()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal([("mosquito_song_active", "mosquito_song_armor_taken_factor"), ("opportunistic_target_active", "opportunistic_damage_taken_factor"), ("ostracize_marked", "ostracize_marked_damage_factor"),
            ("septic_shock_nine_stacks", "septic_shock_damage_taken_factor"), ("sledgehammer_target_marked", "sledgehammer_armor_taken_factor"), ("strike_order_mark_active", "strike_order_damage_taken_factor"), ("veer_override_mark_active", "veer_override_damage_taken_factor"),
            ("weakest_link_target_active", "weakest_link_damage_taken_factor")], pack.Simulation.TakenFactors.Select(row => (row.Key, row.Stat)).Order());
        // Only Mosquito Song's and Sledgehammer's (R289) are on armor alone.
        Assert.Equal(["mosquito_song_active", "sledgehammer_target_marked"], pack.Simulation.TakenFactors.Where(row => row.ArmorOnly).Select(row => row.Key).Order(StringComparer.Ordinal));
        // The rules that place the marks: Opportunistic's two on each pellet, Veer Override's on skill hits, Ostracize's count and mark.
        string[] talents = ["gear_talent_opportunistic", "gear_talent_perfect_opportunistic", "gear_talent_veer_override", "gear_talent_ostracize"];
        Assert.Equal([("gear_talent_opportunistic", "opportunistic_target_active", "hit_pellet", "buff"),
            ("gear_talent_ostracize", "ostracize_enemies_present", "", "count"), ("gear_talent_ostracize", "ostracize_marked", "hit", "buff"),
            ("gear_talent_perfect_opportunistic", "opportunistic_target_active", "hit_pellet", "buff"),
            ("gear_talent_veer_override", "veer_override_mark_active", "skill_hit", "buff")],
            pack.Simulation.Triggers.Where(rule => talents.Contains(rule.Talent)).Select(rule => (rule.Talent, rule.Key, rule.On, rule.Kind)).Order());
        var bite = Assert.Single(pack.Simulation.RoamingMarks);
        Assert.Equal(("weapon_talent_agonizing_bite", "agonizing_bite_marked_shot", "agonizing_bite_mark_factor", "agonizing_bite_crits"),
            (bite.Talent, bite.Key, bite.Factor, bite.CritKey));
        Assert.Equal((20d, 40d, 5d, 3d, 0.2, 0.5), (bite.Near, bite.Far, bite.CritSeconds, bite.SameDelay, bite.RemoveDelay, bite.Retry));
        // Ostracize's old setting is gone; the count, the mark and its either-mark key stand in its place.
        Assert.DoesNotContain(pack.Selectors, selector => selector.ID == "ostracize_target_unmarked");
        Assert.All(new[] { "ostracize_enemies_present", "ostracize_marked", "ostracize_mark_active", "agonizing_bite_crits" },
            id => Assert.Contains(pack.Selectors, selector => selector.ID == id));
        Assert.All(new[] { "gear_talent_opportunistic", "gear_talent_perfect_opportunistic", "gear_talent_veer_override", "gear_talent_ostracize", "weapon_talent_agonizing_bite" },
            id => Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == id).Coverage!.Status));
    }

    [Fact]
    public void OpportunisticMarksEachEnemyItsShotgunOrMarksmanRifleHits()
    {
        // R225: the G28 with Opportunistic on the backpack, or the M870 with the Setup's Perfect. One at a time each fresh enemy's first shot
        // lands before its mark; three at once, moving every 2 s, the player meets enemies whose mark has run out.
        var g28 = R227Build("primary_weapon_g28").WithTalentSelection("backpack", "talent", "gear_talent_opportunistic");
        var one = R221Fight(g28, 5, new());
        Assert.Equal((104.73, (343528d, 11d)), (On(one, "opportunistic_target_active"), Dps(one)));
        var three = R221Fight(g28, 5, ThreeAtOnce);
        Assert.Equal((74.8, (257904d, 7d)), (On(three, "opportunistic_target_active"), Dps(three)));
        var m870 = R221Fight(R227Build("primary_weapon_m870_express").WithTalentSelection("backpack", "talent", "gear_talent_opportunistic"), 5, new());
        Assert.Equal((103.85, (416549d, 13d)), (On(m870, "opportunistic_target_active"), Dps(m870)));
        var perfect = R221Fight(R227Build("primary_weapon_m870_express", "backpack_the_setup"), 5, new());
        Assert.Equal((96.56, (430261d, 14d)), (On(perfect, "opportunistic_target_active"), Dps(perfect)));
        // The turret's shots read the mark on the enemy being shot.
        var turret = R221Fight(g28.WithActiveSkillSelection("skill_slot_1", "skill_assault_turret"), 5, new() { IncludeSkills = true, IncludeIncoming = true });
        Assert.Equal((103.03, (329790d, 13d), 85997d), (On(turret, "opportunistic_target_active"), Dps(turret), Math.Round(turret.SkillDps!.Total.Mean)));
    }

    [Fact]
    public void VeerOverrideMarksWhatItsSkillsHitAtFullStacks()
    {
        // R225: the ACR, Apex Protocol's mask, chest, gloves and holster (four pieces and the chest's Veer Override), 5.11 Tactical's kneepads and
        // backpack.
        var build = R227Build("primary_weapon_acr", "mask_zenith_mask", "chest_apogee_chest_plate", "gloves_pinnacle_gloves", "holster_acme_holster");
        var turret = R221Fight(build.WithActiveSkillSelection("skill_slot_1", "skill_assault_turret"), 5, new() { IncludeSkills = true, IncludeIncoming = true });
        // On 59.88 s, 30 kills and 895,890 before Apex Engine's count lost hits with time (R279); without skills 702,555 and 23 kills.
        Assert.Equal((35.99, 25d, 776170d), (On(turret, "veer_override_mark_active"), turret.Kills, Math.Round(turret.WeaponDps.Mean + turret.SkillDps!.Total.Mean)));
        // Without skills nothing marks, and the note names the talent.
        var none = R221Fight(build, 5, new());
        Assert.Equal((627123d, 21d), Dps(none));
        Assert.Contains(none.Limitations, note => note.StartsWith("This fight has no skills", StringComparison.Ordinal) && note.Contains("Veer Override", StringComparison.Ordinal));
    }

    [Fact]
    public void OstracizeMarksOneOfSeveralEnemies()
    {
        // R226: the ACR, the Blacklisters, 5.11 Tactical in the other five gear slots.
        var build = R227Build("primary_weapon_acr", "knees_blacklisters");
        var three = R221Fight(build, 5, ThreeAtOnce);
        Assert.Equal((112.21, 36.17, (315409d, 9d)), (On(three, "ostracize_mark_active"), On(three, "ostracize_marked"), Dps(three)));
        Assert.Equal((227847d, 6d), Dps(R221Fight(R227Build("primary_weapon_acr"), 5, ThreeAtOnce)));
        // Under fire at 2%, the marked enemy's hits at x7 down the player sooner.
        var fire = R221Fight(build, 5, ThreeAtOnce, hitRate: 2);
        Assert.Equal((44.11, 13.73, 3d, 199d, (122800d, 3d)),
            (On(fire, "ostracize_mark_active"), On(fire, "ostracize_marked"), fire.Incoming!.Hits, fire.Incoming.Attempts, Dps(fire)));
        Assert.Equal(44, Math.Round(fire.Incoming.TimeToDown!.Mean));
        // One at a time the count is that one enemy: nothing marks, and the note says so.
        var one = R221Fight(build, 5, new() { IncludeIncoming = true });
        Assert.Equal((0, 0, (349228d, 11d)), (On(one, "ostracize_mark_active"), On(one, "ostracize_marked"), Dps(one)));
        Assert.Contains(one.Limitations, note => note.StartsWith("With one enemy at a time these count that one enemy", StringComparison.Ordinal)
            && note.Contains("ostracize_enemies_present", StringComparison.Ordinal));
        // Two in all, moving every 2 s: the mark clears at the first kill, as one enemy is left.
        var two = R221Fight(build, 5, new() { EnemiesAtOnce = 2, EnemiesShrink = true, ClearKills = 2, FocusSeconds = 2, IncludeIncoming = true });
        Assert.Equal((20.02, 6.07), (On(two, "ostracize_mark_active"), On(two, "ostracize_marked")));
        Assert.Equal([20.13, 23.16], two.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Kill).Select(e => Math.Round(e.Time, 2)));
        Assert.Equal(23.16, Math.Round(two.TimeToClear!.Mean, 2));
    }

    [Fact]
    public void AgonizingBitesMarkRoamsAmongTheEnemies()
    {
        // R227: the Diamondback, 5.11 Tactical in the six gear slots.
        var build = R227Build("primary_weapon_diamondback");
        DummyFightResult At(DummyFightOptions options) => R221Fight(build, 5, options);
        (double Waiting, double Run, (double, double) Dps) Figures(DummyFightResult result) =>
            (On(result, "agonizing_bite_marked_shot"), On(result, "agonizing_bite_crits"), Dps(result));
        // One at a time: 30 m gives the same as 10 m, the enemy being the closest within 40 m either way.
        Assert.Equal((28.59, 74.11, (498836d, 16d)), Figures(At(new() { Distance = 10 })));
        Assert.Equal((28.59, 74.11, (498836d, 16d)), Figures(At(new() { Distance = 30 })));
        // No distance: the talent steps aside to its setting, unset here.
        var none = At(new());
        Assert.Equal((279893d, 9d), Dps(none));
        Assert.Contains(none.Limitations, note => note.StartsWith("This fight has no distance", StringComparison.Ordinal) && note.Contains("Agonizing Bite", StringComparison.Ordinal));
        // Three at once: a random pick among three within 20 m, often not the enemy being shot; the closest when only one is.
        Assert.Equal((88.2, 30, (263855d, 7d)), Figures(At(ThreeAtOnce with { Distance = 10 })));
        Assert.Equal((88.2, 30, (263855d, 7d)), Figures(At(ThreeAtOnce with { TargetDistances = [10, 15, 18] })));
        Assert.Equal((59.39, 60.01, (355040d, 11d)), Figures(At(ThreeAtOnce with { TargetDistances = [10, 30, 35] })));
    }

    [Fact]
    public void AgonizingBitesRunReachesThePrimary()
    {
        // R227: the ACR primary and the Diamondback second, one at a time at 10 m, 1 s swaps.
        var build = CliEquip(R227Build("primary_weapon_acr"), "secondary_weapon_diamondback");
        (double Waiting, double Run, (double, double) Dps, double Swaps, int Reloads) Figures(WeaponSwapMode mode)
        {
            var result = R221Fight(build, 5, new() { Distance = 10, Rotation = new("secondary_weapon", mode) });
            return (On(result, "agonizing_bite_marked_shot"), On(result, "agonizing_bite_crits"), Dps(result), result.Swaps,
                result.FirstFightEvents.Count(e => e.Kind == DummyEventKind.ReloadStarted));
        }
        Assert.Equal((13.7, 75.2, (358356d, 12d), 16d, 15), Figures(WeaponSwapMode.WhenEmpty));
        // After each kill swaps stop once a weapon is holstered empty: nothing reloads a holstered weapon (ADR 0005), so the rotation stays.
        Assert.Equal((9.2, 81.9, (374724d, 12d), 2d, 22), Figures(WeaponSwapMode.AfterKill));
    }
}
