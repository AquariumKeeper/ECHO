using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static readonly string[] FiveElevenSix =
        ["mask_n_5_11_tactical_mask", "chest_n_5_11_tactical_chest", "backpack_n_5_11_tactical_backpack", "gloves_n_5_11_tactical_gloves",
         "holster_n_5_11_tactical_holster", "knees_n_5_11_tactical_kneepads"];

    // The ACR and the six 5.11 Tactical pieces, with one piece swapped and its talent picked where named, skill-tier cores on the first pieces.
    private protected static BuildSnapshot R220Build(string? swap = null, string? talent = null, int cores = 0, params string[] skills)
    {
        var pack = CommittedPack().Pack;
        var items = FiveElevenSix.Select(id => swap is not null && pack.Items.Single(item => item.ID == swap).Slot == pack.Items.Single(item => item.ID == id).Slot ? swap : id);
        // As a new build in the CLI gets them: the ACR's two cores, and a named item's own talent (the Keeper's, Birdie's); no other talent
        // but the one named.
        var build = items.Select(id => pack.Items.Single(item => item.ID == id)).Aggregate(BuildSnapshot.Create(pack).WithEquipment("primary_weapon", "primary_weapon_acr"),
                (next, item) => item.TalentSlots.Where(slot => slot.Choices.Length == 1)
                    .Aggregate(next.WithEquipment(item.Slot, item.ID), (held, slot) => held.WithTalentSelection(item.Slot, slot.ID, slot.Choices[0])))
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21));
        // Birdie's Quick Fix Pack's own attributes, a skill-tier core among them.
        if (items.Contains("backpack_birdie_s_quick_fix_pack"))
        {
            build = build.WithAttributeRoll("backpack", "core_1", new AttributeRoll("skill_tier_gear_core", 1))
                .WithAttributeRoll("backpack", "minor_1", new AttributeRoll("skill_haste_gear_minor", 0.12))
                .WithAttributeRoll("backpack", "minor_2", new AttributeRoll("repair_skills_gear_minor", 0.2));
        }
        foreach (var id in items.Take(cores)) { build = build.WithAttributeRoll(pack.Items.Single(item => item.ID == id).Slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1)); }
        if (talent is not null)
        {
            var slot = pack.Items.Single(item => item.ID == (swap ?? FiveElevenSix.Single(id => id.Contains(talent.Split('|')[0], StringComparison.Ordinal)))).Slot;
            build = build.WithTalentSelection(slot, "talent", talent.Split('|')[1]);
        }
        for (var i = 0; i < skills.Length; i++) { build = build.WithActiveSkillSelection($"skill_slot_{i + 1}", skills[i]); }
        return build;
    }
}

/// <summary>
/// ADR 0058's rows, from r220.candidate.1 (R220): Protector on the shield's hits, Empathic Resolve on the player's own repairs below full
/// armor, and Combat Medic around the Reviver Hive's self-revive. The fights reproduce ShadeTech's R220 figures.
/// </summary>
public sealed class HealingStateRowsTests : FightTests
{
    [Fact]
    public void TheCommittedPackCarriesR220sRows()
    {
        var rows = CommittedPack().Pack.Simulation.Triggers
            .Where(row => row.Talent.Contains("protector", StringComparison.Ordinal) || row.Talent.Contains("empathic_resolve", StringComparison.Ordinal) ||
                row.Talent.Contains("combat_medic", StringComparison.Ordinal))
            .Select(row => $"{row.Talent} {row.Key} {row.On} {row.Kind} {row.Duration} renew:{!row.NoRenew} below:{row.WhileArmorBelow} cancel:{row.CancelOn} " +
                $"atLeast:{row.WhileStatAtLeast?.Stat}{row.WhileStatAtLeast?.Value} under:{row.WhileStatBelow?.Stat}{row.WhileStatBelow?.Value}")
            .ToArray();
        string Empathic(string talent, string on) => $"{talent} empathic_resolve_self_repair {on} buff 20 renew:True below:1 cancel: atLeast: under:";
        Assert.Equal(
        [
            "gear_talent_protector protector_active shield_hit buff 3 renew:False below:0 cancel: atLeast: under:",
            "gear_talent_perfect_protector protector_active shield_hit buff 3 renew:False below:0 cancel: atLeast: under:",
            Empathic("gear_talent_empathic_resolve", "skill_repair"), Empathic("gear_talent_empathic_resolve", "talent_repair"), Empathic("gear_talent_empathic_resolve", "armor_kit"),
            Empathic("gear_talent_perfect_empathic_resolve", "skill_repair"), Empathic("gear_talent_perfect_empathic_resolve", "talent_repair"),
            Empathic("gear_talent_perfect_empathic_resolve", "armor_kit"),
            "gear_talent_combat_medic combat_medic_reviving downed buff 45 renew:True below:0 cancel:revive atLeast: under:",
            "gear_talent_combat_medic combat_medic_reviving revive buff 5 renew:True below:0 cancel: atLeast: under:",
            "gear_talent_combat_medic combat_medic_skill_tier_active revive buff 30 renew:True below:0 cancel: atLeast: under:overcharged_skill_tier6",
            "gear_talent_combat_medic combat_medic_overcharge_active revive buff 15 renew:True below:0 cancel: atLeast:overcharged_skill_tier6 under:",
        ], rows);
    }

    private static DummyFightResult R220Fight(BuildSnapshot build, int hitRate, double duration, bool shield = false, int armorKits = 0) =>
        DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            Context.Add("enemy_target", "11").Add("enemy_difficulty", "1").Add("enemy_hit_rate", hitRate.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Add("practical_headshot_share", "0"),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = armorKits == 0,
                IncludeShield = shield,
                CaptureFirstFightEvents = true,
                ArmorKits = armorKits > 0 ? armorKits : null,
                ArmorKitAtPercent = armorKits > 0 ? 50 : null
            },
            cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void ProtectorFollowsTheShieldsHits()
    {
        // R220: the Crusader Shield at a 50% hit rate. Each 3 s grant ignores the hits within it, so 9 grants make 27 s, each adding 33,000
        // bonus armor (165,000 for the Perfect, on the Keeper).
        var result = R220Fight(R220Build(talent: "backpack|gear_talent_protector", skills: "skill_crusader_shield"), 50, 60, shield: true);
        Assert.Equal(27, result.TimedTriggerUptime["protector_active"].Seconds, 6);
        Assert.Equal(67, result.FirstFightEvents.Count(e => e.Kind == DummyEventKind.ShieldHit));
        Assert.Equal(Enumerable.Repeat(33000d, 9), result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.BonusArmorGranted).Select(e => Math.Round(e.Damage, 6)));
        var perfect = R220Fight(R220Build("backpack_keeper", skills: "skill_crusader_shield"), 50, 60, shield: true);
        Assert.Equal(Enumerable.Repeat(165000d, 9), perfect.FirstFightEvents.Where(e => e.Kind == DummyEventKind.BonusArmorGranted).Select(e => Math.Round(e.Damage, 6)));
        // No shield: the key holds off, and the result names the talent.
        var bare = R220Fight(R220Build(talent: "backpack|gear_talent_protector"), 50, 60);
        Assert.Equal(0, bare.TimedTriggerUptime["protector_active"].Seconds);
        Assert.Contains(bare.Limitations, note => note == "This fight has no shield, so these never react to one being raised, hit or breaking: Protector");
    }

    [Fact]
    public void EmpathicResolveFollowsTheRepairsBelowFullArmor()
    {
        // R220: the Restorer Hive, and three armor kits at 50% without skills, at a 50% hit rate.
        var hive = R220Fight(R220Build(talent: "chest|gear_talent_empathic_resolve", skills: "skill_restorer_hive"), 50, 60);
        Assert.Equal(16.65, Math.Round(hive.TimedTriggerUptime["empathic_resolve_self_repair"].Seconds, 2));
        Assert.Equal(95568, Math.Round(hive.WeaponDps.Mean));
        var kits = R220Fight(R220Build(talent: "chest|gear_talent_empathic_resolve"), 50, 60, armorKits: 3);
        Assert.Equal(28.52, Math.Round(kits.TimedTriggerUptime["empathic_resolve_self_repair"].Seconds, 2));
        Assert.Equal(130845, Math.Round(kits.WeaponDps.Mean));
        // The Perfect, on the Benefactor (its self base 0.02333): 17.25 s and 101,182.
        var perfect = R220Fight(R220Build("chest_benefactor", skills: "skill_restorer_hive"), 50, 60);
        Assert.Equal(17.25, Math.Round(perfect.TimedTriggerUptime["empathic_resolve_self_repair"].Seconds, 2));
        Assert.Equal(101182, Math.Round(perfect.WeaponDps.Mean));
        // At a 0% hit rate nothing hits or repairs the player, so the key stays off. (The rows' armor gate is pinned above, and
        // RepairEventTests runs it.)
        Assert.Equal(0, R220Fight(R220Build(talent: "chest|gear_talent_empathic_resolve", skills: "skill_restorer_hive"), 0, 60).TimedTriggerUptime["empathic_resolve_self_repair"].Seconds);
    }

    [Theory]
    [InlineData(0, 22.4, 12.71, 7.91, 9.69, 0)] // tier 1: Birdie's own core
    [InlineData(5, 27, 12.56, 7.76, 14.44, 0)]
    [InlineData(6, 27.4, 12.53, 7.72, 0, 14.88)]
    public void CombatMedicFollowsTheHivesRevive(int cores, double secondDown, double revive, double resisting, double tier, double overcharge)
    {
        // R220: Birdie's Quick Fix Pack and the Reviver Hive at a 60% hit rate, 120 s. The down at 9.8 s, the revive, and a second down
        // with the hive cooling that ends the fight. Below tier 6 the +1 tier comes at the revive; at tier 6 Overcharge comes instead. The
        // cores go on the first pieces, Birdie's own among them, so 0 cores is tier 1, 5 is tier 5 and 6 is tier 6.
        var result = R220Fight(R220Build("backpack_birdie_s_quick_fix_pack", cores: cores, skills: "skill_reviver_hive"), 60, 120);
        // The bonuses' times run from the revive to the second down, which ends the fight.
        Assert.Equal(new[] { 9.8, secondDown }, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Downed).Select(e => Math.Round(e.Time, 6)));
        // R220 gives two places (12.525 s at tier 6 shows as 12.53).
        Assert.Equal(revive, Assert.Single(result.FirstFightEvents, e => e.Kind == DummyEventKind.Revived).Time, 0.0051);
        Assert.Equal(resisting, result.TimedTriggerUptime["combat_medic_reviving"].Seconds, 0.0051);
        Assert.Equal(tier, result.TimedTriggerUptime["combat_medic_skill_tier_active"].Seconds, 0.0051);
        Assert.Equal(overcharge, result.TimedTriggerUptime["combat_medic_overcharge_active"].Seconds, 0.0051);
    }

    [Fact]
    public void WithoutCombatMedicTheDownedPoolRunsOut()
    {
        // R220: with the 5.11 backpack in Birdie's place (no resistance, and none of the pack's own attributes), the same down at 9.8 s,
        // and the downed pool runs out at 12.43 s, before the hive's revive.
        var result = R220Fight(R220Build(skills: "skill_reviver_hive"), 60, 120);
        Assert.Equal(9.8, result.FirstFightEvents.First(e => e.Kind == DummyEventKind.Downed).Time, 6);
        Assert.Equal(12.43, Math.Round(Assert.Single(result.FirstFightEvents, e => e.Kind == DummyEventKind.Died).Time, 2));
        Assert.DoesNotContain(result.FirstFightEvents, e => e.Kind == DummyEventKind.Revived);
    }

    [Fact]
    public void WithoutAReviveCombatMedicsKeysHoldOff()
    {
        // R220: an Assault Turret in the hive's place. The keys stay off, and the result names the talent.
        var result = R220Fight(R220Build("backpack_birdie_s_quick_fix_pack", skills: "skill_assault_turret"), 60, 120);
        Assert.All(new[] { "combat_medic_reviving", "combat_medic_skill_tier_active", "combat_medic_overcharge_active" },
            key => Assert.Equal(0, result.TimedTriggerUptime[key].Seconds));
        Assert.Contains(result.Limitations, note => note == "No skill in this fight revives the player, so these never react to a down or a revive: Combat Medic");
    }
}
