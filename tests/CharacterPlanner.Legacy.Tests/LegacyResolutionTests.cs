using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;
using CharacterPlanner.Legacy.Documents;
using Xunit.Sdk;
using V1 = CharacterPlanner.Legacy.PackV1;

namespace CharacterPlanner.Legacy.Tests;

/// <summary>
/// Runs the frozen v1 resolution corpora against converted v2 packs. Calculated results are the
/// contract: stats, breakdowns with provenance and order, sets, previews and build outputs.
/// Diagnostics compare by severity, code, subject and target; their wording is the app's own.
/// The Division fixtures' per-weapon stats are compared by <see cref="WeaponStatsMatchFrozenCli"/>.
/// Response fields that are not compared, and why:
/// <list type="bullet">
/// <item>apiVersion, command, ok, pack and error: the v1 CLI envelope; the CLI contract is the app's own (ADR 0002). ok and error follow from the compared exit code.</item>
/// <item>document and context: echoes of the inputs.</item>
/// <item>diagnostics[].message: wording is the app's own.</item>
/// <item>result.primary, points and skillPoints: outputs of removed features (primary stats, allocation and passive skills).</item>
/// <item>result.names: a display-name lookup over the pack, not a calculated result.</item>
/// <item>result.assumptions: the CLI's description of the assumption inputs, which v2 replaces with typed assumptions read from the pack.</item>
/// <item>result.unconditional: the CLI's what-if view, the stats re-resolved with the assumptions in reset cleared; not a resolver output.</item>
/// </list>
/// </summary>
public sealed class LegacyResolutionTests
{
    // The Division 2 cases run on the committed v2 pack through the strict reader; the converter
    // tests preserve the conversion reference; producer delivery tests guard accepted metadata differences.
    private static readonly CompiledPackExpressions Division = LegacyPacks.LoadV2(Path.Combine("packs", "division-2"));
    // R30 (adopted 2026-11-01 with the Rebalance cap candidate): weapon-talent burn and bleed tick damage.
    // Toxic Delivery's total-damage stat (2026-11-02) is likewise new since the frozen fixtures, and nothing reads it yet.
    // Slotted's colour counts, the weapon falloff floor (R42, read only by distance fights) and Doctor Home's kit preview (R43)
    // came later the same day.
    private static readonly ImmutableArray<string> AddedStats = ["status_tick_skill_curve", "burn_tick_damage", "bleed_tick_damage", "toxic_delivery_total_damage",
        "slotted_offensive_count", "slotted_defensive_count", "slotted_skill_count", "weapon_falloff_floor", "doctor_home_kit_repair_percent", "afterburn_detonation_damage", "apex_protocol_four_piece", "skill_overcharge", "overcharged_skill_tier", "overcharged_shield_tier",
        // Plague of the Outcasts' debuff total (R75, 2026-11-08), read only by fights.
        "plague_of_the_outcasts_debuff_damage",
        // The specialization kit bonus and the three kit values that read it (R85, 2026-11-08); without Efficient they're the old constants.
        "specialization_kit_bonus", "gunner_hardened_armor_kits_bonus_armor", "demolitionist_stimulant_patch_duration", "sharpshooter_emergency_cleanse_duration",
        // Regicide's blast damage (R88, 2026-11-09), read only by fights with an enemy spacing.
        "regicide_blast_damage",
        // The nail gun's bleed tick on the player (R115, 2026-11-14), read only by fights with enemy fire.
        "npc_bleed_tick_damage",
        // Headhunter's next-hit cap (R133, 2026-11-19), and the unamplified weapon damage it reads (R135, 2026-11-19), which
        // equipped_weapon_damage also reads, so every build resolves it.
        "headhunter_bonus_cap", "weapon_damage_unamplified",
        // Symbiosis's shield drain (R141, 2026-11-20), read only by fights with a shield under fire.
        "shield_health_loss_share",
        // Poison's default tick (R136, 2026-11-19), read only by fights, and Gas Bomber's (R137, 2026-11-20), read by its previews.
        "poison_tick_damage", "gas_bomber_poison_tick_damage",
        // The Booster's stim seconds (5 s at tier 0, read only by fights) and the Artificer's skill bonus (0 unless its key is on), both
        // R151, 2026-11-21; checked below for the frozen builds.
        "booster_stim_seconds", "artificer_skill_bonus",
        // The Defender Drone's cut (R154, 2026-11-22), 0 unless its key is on; enemy_damage_taken_factor reads it, unchanged at 0.
        "defender_drone_cut",
        // The Trophy System Drone's share of hits removed (0 unless its key is on) and the Decoy's damage share (0.4 an elite's, 0.2
        // others'), both R159, 2026-11-22, read only by fights with enemy fire.
        "enemy_hit_removed_share", "decoy_damage_share",
        // Whether disrupt stops the enemy's fire (R161, 2026-11-22), 1 for target 2 alone, read only by fights with enemy fire.
        "enemy_disrupt_stops_fire",
        // The Achilles Pulse's zones (R163, 2026-11-23), read only by fights marking them: the share's setting (0 by default), the zone's
        // multiplier (the weapon in hand's headshot multiplier) and the talents' bonus on its factor (0 here).
        "practical_zone_fraction", "zone_hit_multiplier", "achilles_pulse_damage_bonus",
        // Combat Medic's bonus to the Reviver Hive (R166, 2026-11-24), 0 without it.
        "reviver_hive_efficiency",
        // The bullets-only multiplier (R174, 2026-11-25), which equipped_weapon_damage now multiplies by: 1 in every frozen build, as their
        // sets' stacks are off (its breakdown is compared with weapon_damage_multiplier's). Symphony's big bonus (R176, 2026-11-25), 0 unless its key is on.
        "projectile_weapon_damage_multiplier", "symphony_big_bonus",
        // Full Flag's share of a named enemy's armor and its raise by Red (R180, 2026-11-26), read only by fights with an enemy spacing.
        "true_patriot_full_flag_armor_share", "true_patriot_full_flag_receiver_factor",
        // Rigger's bonus in its readers' first bracket (R191, 2026-11-27), 0 unless its key is on, which no frozen build sets.
        "rigger_skill_bonus",
        // Stoic's own damage-taken factor (R204, 2026-12-03), 1 without Aegis's four pieces, which no frozen build has;
        // enemy_damage_taken_factor and effective_hp read it, unchanged at 1.
        "stoic_damage_taken_factor",
        // The marks' factors (R225 to R227, 2026-12-08), read only by driven fights: Opportunistic's, Veer Override's, Ostracize's on the
        // marked enemy and that enemy's own on its fire (enemy_damage_taken_factor reads it, unchanged at 1), and Agonizing Bite's, each
        // 1 unless its key is on, which no frozen build sets; and Ostracize's one mark at a time.
        "opportunistic_damage_taken_factor", "veer_override_damage_taken_factor", "ostracize_mark_limit", "ostracize_marked_damage_factor",
        "ostracize_marked_enemy_damage_factor", "agonizing_bite_mark_factor",
        // Binary Trigger's explosion (R229, 2026-12-09), read only by driven fights: Regicide's stat with 5 for 4, for any weapon.
        "binary_trigger_explosion_damage",
        // Weakest Link's factor (R236, 2026-12-10), read only by driven fights.
        "weakest_link_damage_taken_factor",
        // Explosive Delivery's explosion (R242, 2026-12-11), read only by fights with skills and talent triggers.
        "explosive_delivery_damage",
        // Augment Efficiency and the sums its augments scale (R249, 2026-12-13); at 0% each augment equals its sum, as before.
        "augment_efficiency", "augment_echo_sum", "augment_paradox_sum", "augment_synesthesia_sum", "augment_amalgam_sum", "augment_anomaly_sum",
        "augment_quantum_sum", "augment_atomize_sum", "augment_trapper_sum", "augment_entropy_sum",
        // Primer Rounds' cut to burn resistance (R255, 2026-12-16), 0 but with the Firestarter in hand, read only by driven fights.
        "primer_rounds_burn_cut",
        // The other four ADR 0071 talents' stats (R256 to R259, 2026-12-17), 0 but on their own weapons, read only by driven fights; Geri and
        // Freki's primer damage reads its per-primer share, so it is 0 there too.
        "electromagnetic_accelerator_charge_bonus", "rule_them_all_magazine_share", "geri_and_freki_damage_per_primer", "geri_and_freki_bonus_armor_per_primer",
        "geri_and_freki_armor_damage_per_primer", "geri_and_freki_primer_damage", "disruptor_rounds_active",
        // Quantum's factor from the armor cores (R260, 2026-12-17), read only by driven fights with the augment.
        "quantum_taken_factor", "reassigned_explosive_round_damage",
        // Body parts (R266, 2026-12-18): the arms and legs shares (0 by default), the weapon's multipliers (1 but on the MDR and 1886
        // families) and their blend (1 at the default shares), so no frozen value moves.
        "body_hit_arm_share", "body_hit_leg_share", "weapon_arm_damage_multiplier", "weapon_leg_damage_multiplier", "body_hit_part_damage_factor",
        // The target's status resistances by profile (R269, 2026-12-21), read only by fights.
        "enemy_target_burn_resistance", "enemy_target_bleed_resistance", "enemy_target_poison_resistance", "enemy_target_shock_resistance",
        "enemy_target_ensnare_resistance", "enemy_target_blind_resistance", "enemy_target_disorient_resistance", "enemy_target_disrupt_resistance",
        // The concussion grenade's damage (R273, 2026-12-22), read only by fights that throw it.
        "concussion_grenade_damage",
        // The specialization grenades' damage and the statuses that stop enemy fire (R276, 2026-12-22), read only by fights.
        "fragmentation_grenade_damage", "cluster_grenade_damage", "flashbang_grenade_damage", "incendiary_grenade_damage",
        "enemy_blind_stops_fire", "enemy_disorient_stops_fire", "enemy_burn_stops_fire",
        // Septic Shock's debuff as a factor (R277, 2026-12-22), 1 but with its setting on, read only by driven fights with the Scorpio.
        "septic_shock_damage_taken_factor",
        // The share of an explosive hit the target takes (R286, 2026-12-23), read only by fights and nine skills' tiles.
        "enemy_target_explosive_damage_factor",
        // The share of a fire hit the target takes (fire-damage.candidate.1, 2026-12-23), read only by fights and three skills' tiles.
        "enemy_target_fire_damage_factor",
        // The enemies Adrenaline Rush counts (adrenaline-rush.candidate.1, 2026-12-24): its stacks input as a stat, which a trigger can test.
        "adrenaline_rush_enemies",
        // What Precision Strike takes back from the skills that are their own agent (proxy-bonus.candidate.1, 2026-12-24); 1 otherwise.
        "own_agent_skill_factor",
        // The hits Boiling Point forces critical (boiling-point.candidate.1, 2026-12-28); 0 otherwise.
        "forced_critical_hit_share",
        // Mosquito Song's and Sledgehammer's marks on what an enemy's armor takes (R289, 2026-12-28), read only by fights that drive the talents.
        "mosquito_song_armor_taken_factor", "sledgehammer_armor_taken_factor",
        // Field General's armor kit interval and Strike Order's mark as a factor (y8s4-gear.candidate.1, 2026-12-28).
        "helping_hand_kit_interval", "strike_order_damage_taken_factor",
        // Convergent's stacks from both its counts (y8s4-weapons.candidate.1, 2026-12-28); 0 without August.
        "convergent_total_stacks",
        // The equipped Guardian skills and Subjugate's own stacks (sentinel-blizzard.candidate.1, 2026-12-29), read only with Sentinel.
        "guardian_skills_equipped", "subjugate_stacks",
        // The highest Coupler tier taken (specialization-nodes.candidate.1, 2026-12-29), 0 without the Gunner's Coupler.
        "coupler_tier",
        // Whether Companion's and Bond's settings for an ally are on (R291, 2026-12-30); the bonus for your own skill gives way to them.
        "companion_setting_on", "bond_setting_on",
        // A party member's Survivalist and Firewall links (R292, 2026-12-30), which the two damage multipliers start from.
        "party_survivalist_link", "party_firewall_link",
        // Run and Gun's stacks from both its counts (missing-items.candidate.1, 2027-01-01); 0 without Lichtenberg.
        "run_and_gun_total_stacks"];
    // Build 6644249 (Y8S4, adopted 2026-11-26 as update-6644249.candidate.2) changes these frozen values on purpose (FEATURE_LEDGER.md): Foundry Bulwark's Makeshift
    // Repairs with both its talents (35% to 50% with Process Refinery, 5 s to 3 s with Improved Materials), and the Scorpio's Starlight Receptors. Each is the frozen value,
    // checked, and the new one; a weapon's stat is named by its slot.
    private static readonly ImmutableDictionary<(string Fixture, string Stat), (double Frozen, double Now)> UpdatedValues = new Dictionary<(string, string), (double, double)>
    {
        [("foundry-shield", "makeshift_repairs_duration")] = (5, 3),
        [("foundry-shield", "makeshift_repairs_share")] = (0.35, 0.5),
        // Two pieces give +150% Increased Threat (sheet-dps.candidate.1, 2027-01-01).
        [("foundry-shield", "increased_threat")] = (0, 1.5),
        // The Scorpio's Starlight Receptors (critical hit chance 10% to 15%) raise its average body shot, and what follows from it.
        [("hard-wired-skills", "primary_weapon/equipped_weapon_average_bodyshot_damage")] = (503973.424, 509860.964),
        [("hard-wired-skills", "primary_weapon/equipped_weapon_bodyshot_dps")] = (1091942.4186666666, 1104698.7553333333),
        [("hard-wired-skills", "primary_weapon/equipped_weapon_magazine_damage")] = (3527813.968, 3569026.7479999997),
        [("hard-wired-skills", "primary_weapon/equipped_weapon_practical_firing_dps")] = (844724.6140666666, 853654.0497333332),
        [("hard-wired-skills", "primary_weapon/equipped_weapon_practical_reload_cycle_dps")] = (544028.5575807228, 549779.3879991237),
        [("hard-wired-skills", "primary_weapon/equipped_weapon_practical_shot_damage")] = (389872.89879999997, 393994.1767999999),
        [("hard-wired-skills", "primary_weapon/equipped_weapon_reload_cycle_dps")] = (703244.4054501642, 711459.8774764512),
        // Against the default target (resolve); the context's target holds out the same.
        [("hard-wired-skills/resolve", "primary_weapon/equipped_weapon_target_bodyshots")] = (53, 52),
        [("hard-wired-skills/resolve", "primary_weapon/equipped_weapon_target_magazines")] = (7.571428571428571, 7.428571428571429),
        [("hard-wired-skills/resolve", "primary_weapon/equipped_weapon_target_time_to_kill")] = (36.5, 36.03846153846154),
    }.ToImmutableDictionary();

    private static string Fixture(string id) => id.StartsWith("division-fixtures/", StringComparison.Ordinal) ? id.Split('/')[1] : "";

    // The value a frozen stat now has: the frozen one, but where the update moves it.
    private static double Expected(string id, string stat, double frozen)
    {
        // A key may name the fixture's mode too ("hard-wired-skills/resolve-context").
        if (!UpdatedValues.TryGetValue((Fixture(id) + "/" + id.Split('/')[^1], stat), out var moved) && !UpdatedValues.TryGetValue((Fixture(id), stat), out moved)) { return frozen; }
        Assert.True(Near(moved.Frozen, frozen), $"{id} {stat}: the frozen value is {frozen:R}, not {moved.Frozen:R}");
        return moved.Now;
    }

    private sealed record Suite(byte[] PackBytes, int Count);
    private static readonly Dictionary<string, Suite> Suites = new(StringComparer.Ordinal)
    {
        ["resolution"] = LoadSuite("resolution", 14, Path.Combine("packs", "ashen-vale.json")),
        ["equipment-resolution"] = LoadSuite("equipment-resolution", 21),
        ["upgrade-resolution"] = LoadSuite("upgrade-resolution", 21),
        ["prototype-resolution"] = LoadSuite("prototype-resolution", 23),
        ["talent-copy-resolution"] = LoadSuite("talent-copy-resolution", 19),
        ["specialization-resolution"] = LoadSuite("specialization-resolution", 18),
        ["active-skill-resolution"] = LoadSuite("active-skill-resolution", 20),
        ["skill-mod-resolution"] = LoadSuite("skill-mod-resolution", 20),
        ["build-output-resolution"] = LoadSuite("build-output-resolution", 10),
        ["party-resolution"] = LoadSuite("party-resolution", 14)
    };

    private const string AshenVale = "Ashen Vale golden corpus (F07) retires: the pack depends on primary stats, allocations, level ranges, requirements and scenarios (ADR 0001)";
    private const string Requirements = "item requirements are removed; the requirement-gated item is dropped from the converted pack";

    /// <summary>A retired case's reason, and the comparisons it fails. Every other comparison must still match.</summary>
    private sealed record Retirement(string Reason, ImmutableArray<string> Fails);

    /// <summary>Cases that exercise removed features. Exactly these must fail, and only on their listed comparisons; anything else must pass.</summary>
    private static readonly ImmutableDictionary<string, Retirement> Retired = new Dictionary<string, Retirement>(StringComparer.Ordinal)
    {
        ["resolution/new"] = new(AshenVale, ["conversion"]),
        ["resolution/golden"] = new(AshenVale, ["conversion"]),
        ["resolution/inactive-requirements"] = new(AshenVale, ["conversion"]),
        ["resolution/inactive-slot-conflict"] = new(AshenVale, ["conversion"]),
        ["resolution/active-slot-conflict"] = new(AshenVale, ["conversion"]),
        ["resolution/unknown-item"] = new(AshenVale, ["conversion"]),
        ["resolution/wrong-slot"] = new(AshenVale, ["conversion"]),
        ["resolution/overspend-and-clamp"] = new(AshenVale, ["conversion"]),
        ["resolution/above-max-level"] = new(AshenVale, ["conversion"]),
        ["resolution/scenario-tags"] = new(AshenVale, ["conversion"]),
        ["resolution/unknown-scenarios-and-skills"] = new(AshenVale, ["conversion"]),
        ["resolution/active-weapon"] = new(AshenVale, ["conversion"]),
        ["resolution/two-piece-set"] = new(AshenVale, ["conversion"]),
        ["resolution/four-piece-buffed"] = new(AshenVale, ["conversion"]),
        ["upgrade-resolution/account-increased-bonus"] = new("uses the removed inc operation", ["stats", "breakdowns"]),
        ["upgrade-resolution/inactive-item"] = new(Requirements + " (it also occupied two slots)", ["diagnostics"]),
        ["upgrade-resolution/inactive-invalid-rank"] = new(Requirements + " (it also occupied two slots)", ["diagnostics"]),
        ["prototype-resolution/inactive-item"] = new(Requirements, ["diagnostics"]),
        ["talent-copy-resolution/inactive-source"] = new(Requirements, ["diagnostics"]),
        ["talent-copy-resolution/inactive-copier"] = new(Requirements, ["diagnostics"]),
        ["talent-copy-resolution/copier-gated"] = new("item effect gates on context keys other than the active weapon are removed", ["stats", "breakdowns"]),
        ["talent-copy-resolution/source-selected-target-gated"] = new("v2 has no weapon_slot gates on talent modifiers; the gated modifier is dropped", ["stats", "breakdowns"]),
        ["active-skill-resolution/clamped-preview-level"] = new("the level is fixed by the pack; level-out-of-range is removed", ["diagnostics"])
    }.ToImmutableDictionary(StringComparer.Ordinal);

    // Null when the converter rejects the suite's pack.
    private static readonly ConcurrentDictionary<(string Suite, long Level), CompiledPackExpressions?> Converted = new();

    private static Suite LoadSuite(string name, int count, string? packPath = null) =>
        new(LegacyPacks.Bytes(packPath ?? Path.Combine(name, "pack.json")), count);

    // Declared before Rows: static initializers run in textual order.
    private static readonly string[] DivisionFixtures = ["foundry-shield", "hard-wired-skills", "party-buffs", "prototype-gear", "shotgun-close", "striker-rifle"];

    private static readonly Dictionary<string, JsonElement> Rows = LoadCases().ToDictionary(row => (string)row[0], row => (JsonElement)row[1], StringComparer.Ordinal);

    public static IEnumerable<object[]> Cases() => Rows.Keys.Select(id => new object[] { id });
    public static IEnumerable<object[]> DivisionCases() => Rows.Keys.Where(id => id.StartsWith("division-fixtures/", StringComparison.Ordinal)).Select(id => new object[] { id });

    private const string FoldedSuite = "specialization-resolution";

    private static IEnumerable<object[]> LoadCases()
    {
        foreach (var suite in Suites.Keys)
        {
            using var corpus = JsonDocument.Parse(LegacyPacks.Bytes(Path.Combine(suite, "legacy-v1.json")));
            foreach (var row in corpus.RootElement.GetProperty("cases").EnumerateArray())
            { yield return [suite + "/" + row.GetProperty("id").GetString()!, suite == FoldedSuite ? FoldPassiveExpected(row) : row.Clone()]; }
        }
        foreach (var name in DivisionFixtures)
        {
            foreach (var mode in new[] { "resolve", "resolve-context" })
            {
                using var fixture = JsonDocument.Parse(LegacyPacks.Bytes(Path.Combine("c0-builds", name, mode + ".json")));
                var response = fixture.RootElement.GetProperty("response");
                var context = mode == "resolve" ? new Dictionary<string, string>()
                    : JsonSerializer.Deserialize<Dictionary<string, string>>(LegacyPacks.Bytes(Path.Combine("c0-builds", "context.json")))!;
                var row = JsonSerializer.SerializeToElement(new { document = response.GetProperty("document"), context, response, exitCode = fixture.RootElement.GetProperty("exitCode").GetInt32() });
                yield return ["division-fixtures/" + name + "/" + mode, row];
            }
        }
    }

    // The specialization corpus allocates the removed passive skill node "passive" (cost 0, flat +4
    // damage) in every case, and its contribution is always damage's last. The test pack folds it into
    // damage's formula (100 becomes 104); the expected side moves the same 4 from that contribution to
    // damage's base. Every final stat, including ehp = damage * 2 plus child's damage * 0.1, and every
    // other contribution and its order are unchanged. The removed unknown-scenario diagnostic is dropped.
    private const double Passive = 4;

    private static V1.GamePack FoldPassivePack(V1.GamePack pack)
    {
        var damage = pack.Stats.Single(stat => stat.ID == "damage");
        if (damage.Formula != "100" || pack.Skills is not [{ ID: "passive", Cost: 0, Modifiers: [{ Stat: "damage", Op: "flat", When: "", Value.Number: Passive, Value.Formula: null }] }])
        { throw new InvalidOperationException("The specialization pack's damage formula or passive skill changed; revisit the passive fold."); }
        return pack with { Stats = pack.Stats.Select(stat => stat.ID == "damage" ? stat with { Formula = "104" } : stat).ToImmutableArray() };
    }

    private static JsonElement FoldPassiveExpected(JsonElement row)
    {
        if (!row.GetProperty("document").GetProperty("build").GetProperty("allocatedSkills").TryGetProperty("passive", out _))
        { throw new InvalidOperationException($"Specialization case {row.GetProperty("id")} no longer allocates the passive; revisit the passive fold."); }
        var node = JsonNode.Parse(row.GetRawText())!;
        var response = node["response"]!;
        var diagnostics = response["diagnostics"]!.AsArray();
        foreach (var removed in diagnostics.Where(diagnostic => (string?)diagnostic!["code"] == "unknown-scenario").ToArray()) { diagnostics.Remove(removed); }
        if (response["result"]?["breakdowns"]?["damage"] is { } damage)
        {
            var contributions = damage["contributions"]!.AsArray();
            if (contributions[^1] is not { } last || (string?)last["source"]!["kind"] != "skill" || (string?)last["source"]!["id"] != "passive" || (double)last["value"]! != Passive
                || contributions.Count(contribution => (string?)contribution!["source"]!["kind"] == "skill") != 1)
            { throw new InvalidOperationException($"Specialization case {row.GetProperty("id")} has no single trailing passive contribution; revisit the passive fold."); }
            contributions.Remove(last);
            damage["base"] = (double)damage["base"]! + Passive;
        }
        return JsonSerializer.SerializeToElement(node);
    }

    [Fact]
    public void CorpusKeepsAcceptedReleasePackAndInputHashes()
    {
        using var manifest = JsonDocument.Parse(LegacyPacks.Bytes(Path.Combine("pack-validation", "manifest.json")));
        foreach (var (suite, fixture) in Suites)
        {
            using var corpus = JsonDocument.Parse(LegacyPacks.Bytes(Path.Combine(suite, "legacy-v1.json")));
            var reference = corpus.RootElement.GetProperty("reference");
            Assert.Equal(manifest.RootElement.GetProperty("commit").GetString(), reference.GetProperty("commit").GetString());
            Assert.Equal(manifest.RootElement.GetProperty("zip").GetProperty("sha256").GetString(), reference.GetProperty("zipSha256").GetString());
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(fixture.PackBytes)), reference.GetProperty("packSha256").GetString());
            var inputBytes = LegacyPacks.Bytes(Path.Combine(suite, "inputs.json"));
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(inputBytes)), reference.GetProperty("inputsSha256").GetString());
            Assert.Equal(fixture.Count, corpus.RootElement.GetProperty("cases").GetArrayLength());
        }
    }

    [Fact]
    public void EachUpdatedValueIsAFrozenOne()
    {
        // Each allowance names a stat its fixture holds at the frozen value, in its mode or in either, so none sits unused.
        foreach (var ((fixture, stat), moved) in UpdatedValues)
        {
            var parts = fixture.Split('/');
            var modes = parts.Length > 1 ? [parts[1]] : new[] { "resolve", "resolve-context" };
            var found = modes.Select(mode => Rows["division-fixtures/" + parts[0] + "/" + mode].GetProperty("response").GetProperty("result")).Select(result =>
            {
                if (!stat.Contains('/')) { return result.GetProperty("stats").TryGetProperty(stat, out var value) ? value.GetDouble() : double.NaN; }
                var (slot, name) = (stat.Split('/')[0], stat.Split('/')[1]);
                var weapon = result.GetProperty("weapons").EnumerateArray().Single(entry => entry.GetProperty("slot").GetString() == slot);
                return weapon.GetProperty("stats").TryGetProperty(name, out var weaponValue) ? weaponValue.GetDouble() : double.NaN;
            }).ToArray();
            Assert.True(found.Any(value => Near(moved.Frozen, value)), $"{fixture} {stat} isn't frozen at {moved.Frozen:R}: {string.Join(", ", found)}");
        }
    }

    [Fact]
    public void RetiredCasesExistAndNoDivisionCaseIsRetired()
    {
        Assert.All(Retired.Keys, id => Assert.True(Rows.ContainsKey(id), $"Retired case {id} is not in the corpus"));
        Assert.DoesNotContain(Retired.Keys, id => id.StartsWith("division-fixtures/", StringComparison.Ordinal));
        Assert.DoesNotContain(Retired.Keys, id => id.StartsWith(FoldedSuite + "/", StringComparison.Ordinal));
        Assert.All(Retired.Values, retirement => Assert.NotEmpty(retirement.Fails));
        Assert.Equal(12, Rows.Keys.Count(id => id.StartsWith("division-fixtures/", StringComparison.Ordinal)));
    }

    [Fact]
    public void AshenValeIsRejectedByTheConverter()
    {
        var conversion = V1.PackV1Converter.Convert(LegacyPacks.Read(Suites["resolution"].PackBytes));
        Assert.Null(conversion.Pack);
        Assert.Contains(conversion.Problems, problem => problem.Path.EndsWith(".kind", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void BuildResolutionMatchesFrozenCli(string id)
    {
        var comparisons = Comparisons(id);
        if (!Retired.TryGetValue(id, out var retirement))
        {
            foreach (var (_, compare) in comparisons) { compare(); }
            return;
        }
        // A retired case may fail only on a comparison, never by crashing, and only where it says.
        var failures = comparisons.Select(comparison => (comparison.Part, Error: Record.Exception(comparison.Compare))).Where(result => result.Error is not null).ToArray();
        Assert.True(failures.Length > 0, $"Retired case {id} ({retirement.Reason}) now matches; remove it from the retired table");
        foreach (var (part, error) in failures)
        { Assert.True(error is IAssertionException, $"Retired case {id} {part} failed with {error!.GetType().Name} rather than a mismatch: {error}"); }
        Assert.True(retirement.Fails.SequenceEqual(failures.Select(failure => failure.Part)),
            $"Retired case {id} fails [{string.Join(", ", failures.Select(failure => failure.Part))}], expected [{string.Join(", ", retirement.Fails)}]");
    }

    /// <summary>
    /// The frozen per-weapon stats resolve each equipped weapon as if it were the active one. Each is
    /// re-resolved with weapon_slot set to that weapon's slot, keeping the fixture's other context.
    /// </summary>
    [Theory]
    [MemberData(nameof(DivisionCases))]
    public void WeaponStatsMatchFrozenCli(string id)
    {
        var row = Rows[id];
        var import = BuildDocumentJson.Decode(Encoding.UTF8.GetBytes(row.GetProperty("document").GetRawText()));
        var context = Context(row);
        var weapons = row.GetProperty("response").GetProperty("result").GetProperty("weapons").EnumerateArray().ToArray();
        Assert.Equal(Division.Pack.Slots.Where(slot => slot.Weapon && import.Build.Equipment.GetValueOrDefault(slot.ID, "").Length > 0).Select(slot => slot.ID),
            weapons.Select(weapon => weapon.GetProperty("slot").GetString()));
        foreach (var weapon in weapons)
        {
            var slot = weapon.GetProperty("slot").GetString()!;
            var itemId = weapon.GetProperty("itemId").GetString()!;
            Assert.Equal(itemId, import.Build.Equipment[slot]);
            Assert.Equal(weapon.GetProperty("name").GetString(), Division.Pack.Items.Single(item => item.ID == itemId).Name);
            Assert.Equal(weapon.GetProperty("active").GetBoolean(), context.GetValueOrDefault(GamePack.WeaponSlotSelector) == slot);
            var actual = BuildResolver.Resolve(Division, import.Build, context.SetItem(GamePack.WeaponSlotSelector, slot));
            Assert.DoesNotContain(actual.Diagnostics, diagnostic => diagnostic.Severity == "error");
            var stats = weapon.GetProperty("stats").EnumerateObject().ToArray();
            Assert.NotEmpty(stats);
            var differing = new List<string>();
            foreach (var stat in stats)
            {
                Assert.True(actual.Calculation.Stats.TryGetValue(stat.Name, out var value), $"{slot} has no {stat.Name}");
                var expected = Expected(id, slot + "/" + stat.Name, stat.Value.GetDouble());
                if (!Near(expected, value)) { differing.Add($"{slot} {stat.Name}: expected {expected:R}, actual {value:R}"); }
            }
            Assert.True(differing.Count == 0, string.Join("; ", differing));
        }
    }

    private static ImmutableDictionary<string, string> Context(JsonElement row) =>
        row.GetProperty("context").EnumerateObject().ToImmutableDictionary(pair => pair.Name, pair => pair.Value.GetString()!);

    /// <summary>
    /// The case's comparisons in order, each named for the retired table. Decoding, conversion and
    /// resolution run first, so a crash there fails the test whether or not the case is retired.
    /// </summary>
    private static List<(string Part, Action Compare)> Comparisons(string id)
    {
        var row = Rows[id];
        var import = BuildDocumentJson.Decode(Encoding.UTF8.GetBytes(row.GetProperty("document").GetRawText()));
        var suite = id.Split('/')[0];
        var division = suite == "division-fixtures";
        var compiled = division ? Division : Converted.GetOrAdd((suite, import.Level), key => ConvertSuite(key.Suite, key.Level));
        if (compiled is null)
        { return [("conversion", () => Assert.Fail($"The converter rejects the {suite} pack"))]; }
        ImmutableHashSet<string> constants = division ? [] : SyntheticV1.PrimaryStats(LegacyPacks.Read(Suites[suite].PackBytes));
        var actual = BuildResolver.Resolve(compiled, import.Build, Context(row));
        var response = row.GetProperty("response");
        var comparisons = new List<(string Part, Action Compare)>();
        void Add(string part, Action compare) => comparisons.Add((part, compare));
        Add("diagnostics", () =>
        {
            var expectedDiagnostics = response.GetProperty("diagnostics").EnumerateArray().Select(diagnostic => (
                diagnostic.GetProperty("severity").GetString()!, diagnostic.GetProperty("code").GetString()!,
                OptionalString(diagnostic, "subject"), OptionalString(diagnostic, "target"))).ToArray();
            Assert.Equal(expectedDiagnostics, actual.Diagnostics.Select(diagnostic => diagnostic.Key()));
            Assert.Equal(actual.Diagnostics.Any(diagnostic => diagnostic.Severity == "error") ? 3 : 0, row.GetProperty("exitCode").GetInt32());
        });
        // The CLI intentionally withholds computed results for invalid builds.
        if (!response.TryGetProperty("result", out var result)) { return comparisons; }
        var stats = result.GetProperty("stats");
        Add("stats", () =>
        {
            // Stats added to the committed pack after the freeze on purpose (ADR 0002, ledger P01) must be present and are
            // compared by their own tests; every frozen stat still matches exactly.
            if (division) { Assert.All(AddedStats, id => Assert.True(actual.Calculation.Stats.ContainsKey(id), $"Missing added stat {id}")); }
            // R151's two and R154's hold their defaults in every frozen build: no hive or Defender key is on there, and no frozen build
            // overcharges.
            if (division)
            {
                Assert.Equal(0, actual.Calculation.Stats["artificer_skill_bonus"]);
                Assert.Equal(0, actual.Calculation.Stats["rigger_skill_bonus"]);
                Assert.Equal(5, actual.Calculation.Stats["booster_stim_seconds"], 12);
                Assert.Equal(0, actual.Calculation.Stats["defender_drone_cut"]);
                Assert.Equal(0, actual.Calculation.Stats["enemy_hit_removed_share"]);
                Assert.Contains(actual.Calculation.Stats["decoy_damage_share"], new[] { 0.2, 0.4 });
                Assert.Contains(actual.Calculation.Stats["enemy_disrupt_stops_fire"], new[] { 0.0, 1.0 });
                Assert.Equal(0, actual.Calculation.Stats["practical_zone_fraction"]);
                Assert.Equal(1 + actual.Calculation.Stats["weapon_total_headshot_damage"], actual.Calculation.Stats["zone_hit_multiplier"], 12);
                Assert.Equal(0, actual.Calculation.Stats["achilles_pulse_damage_bonus"]);
                Assert.Equal(0, actual.Calculation.Stats["reviver_hive_efficiency"]);
                Assert.Equal(1, actual.Calculation.Stats["projectile_weapon_damage_multiplier"]);
                Assert.Equal(0, actual.Calculation.Stats["symphony_big_bonus"]);
                Assert.Contains(actual.Calculation.Stats["true_patriot_full_flag_armor_share"], new[] { 0.3, 1.0 });
                Assert.Equal(1, actual.Calculation.Stats["true_patriot_full_flag_receiver_factor"]);
                Assert.Equal(1, actual.Calculation.Stats["stoic_damage_taken_factor"]);
                Assert.All(new[] { "opportunistic_damage_taken_factor", "veer_override_damage_taken_factor", "ostracize_mark_limit", "ostracize_marked_damage_factor",
                    "ostracize_marked_enemy_damage_factor", "agonizing_bite_mark_factor" }, stat => Assert.Equal(1, actual.Calculation.Stats[stat]));
                Assert.Equal(1.25 * actual.Calculation.Stats["regicide_blast_damage"], actual.Calculation.Stats["binary_trigger_explosion_damage"], 6);
                Assert.Equal(1, actual.Calculation.Stats["weakest_link_damage_taken_factor"]);
                Assert.True(actual.Calculation.Stats["explosive_delivery_damage"] > 0);
            }
            CheckValues(stats, division ? actual.Calculation.Stats.RemoveRange(AddedStats) : actual.Calculation.Stats, id);
        });
        Add("buildOutputs", () =>
        {
            var buildOutputs = result.TryGetProperty("buildOutputs", out var expectedBuildOutputs) ? expectedBuildOutputs.EnumerateArray().ToArray() : [];
            Assert.Equal(buildOutputs.Length, actual.BuildOutputs.Length);
            for (var index = 0; index < buildOutputs.Length; index++)
            {
                var expected = buildOutputs[index];
                var output = actual.BuildOutputs[index];
                Assert.Equal(expected.GetProperty("id").GetString(), output.Id);
                Assert.Equal(expected.GetProperty("name").GetString(), output.Name);
                Assert.Equal(OptionalString(expected, "description"), output.Description);
                Assert.Equal(expected.GetProperty("format").GetString(), output.Format);
                var shift = division && output.Id is "build_dps" or "build_time_to_kill" ? SkillModDelta.BuildDpsShift(result.GetProperty("activeSkillPreviews"), actual.ActiveSkillPreviews) : 0;
                if (output.Id == "build_dps") { Assert.Equal(expected.GetProperty("value").GetDouble() + shift, output.Value, 6); }
                // Time to kill divides by that same total, so a shift can't be added to it. The formula has its own tests.
                else if (shift == 0) { Close(expected.GetProperty("value").GetDouble(), output.Value); }
            }
        });
        Add("previews", () =>
        {
            var previews = result.GetProperty("activeSkillPreviews");
            Assert.Equal(previews.EnumerateObject().Count(), actual.ActiveSkillPreviews.Count);
            foreach (var (slot, preview) in actual.ActiveSkillPreviews)
            {
                var expected = previews.GetProperty(slot);
                Assert.Equal(expected.GetProperty("skillId").GetString(), preview.SkillId);
                var outputs = expected.GetProperty("outputs").EnumerateArray().ToArray();
                var compared = division ? [.. preview.Outputs.Where(output => !SkillModDelta.IsAdded(preview.SkillId, output.Id))] : preview.Outputs;
                Assert.Equal(outputs.Length, compared.Length);
                for (var index = 0; index < outputs.Length; index++)
                {
                    var output = outputs[index];
                    var value = division ? ShieldModDelta.Revert(preview.SkillId, ExpertiseDelta.Revert(preview.SkillId, compared[index])) : compared[index];
                    Assert.Equal(output.GetProperty("id").GetString(), value.Id);
                    Assert.Equal(output.GetProperty("name").GetString(), value.Name);
                    var reviewed = division && SkillModDelta.Covers(preview.SkillId);
                    if (!division || !SkillModDelta.Reworded(preview.SkillId)) { Assert.Equal(OptionalString(output, "description"), value.Description); }
                    Assert.Equal(output.GetProperty("format").GetString(), value.Format);
                    if (!reviewed) { Assert.Equal(division ? output.GetProperty("formula").GetString() : SyntheticV1.Expression(output.GetProperty("formula").GetString()!), division ? SkillModDelta.FrozenTier(value.Formula) : value.Formula); }
                    Assert.Equal(division ? OptionalString(output, "when") : SyntheticV1.Expression(OptionalString(output, "when")), value.When);
                    Assert.Equal(OptionalString(output, "kind"), value.Kind);
                    var inputs = division ? SkillModDelta.FrozenTierInputs(value.Inputs, actual.Calculation.Stats) : value.Inputs;
                    CheckValues(output.GetProperty("inputs"), reviewed ? SkillModDelta.FrozenInputs(output.GetProperty("inputs"), inputs) : inputs);
                    if (!(division && SkillModDelta.Moved(preview.SkillId, value.Id))) { Close(output.GetProperty("value").GetDouble(), value.Value); }
                }
            }
        });
        Add("breakdowns", () =>
        {
            var breakdowns = result.GetProperty("breakdowns");
            foreach (var (stat, breakdown) in actual.Calculation.Breakdowns)
            {
                if (division && AddedStats.Contains(stat)) { continue; }
                if (!breakdowns.TryGetProperty(stat, out var expected))
                {
                    // v1 primary stats had no breakdown; their converted constants must be trivial.
                    Assert.Contains(stat, constants);
                    Close(stats.GetProperty(stat).GetDouble(), breakdown.Base);
                    Close(breakdown.Base, breakdown.Final);
                    Assert.Empty(breakdown.Contributions);
                    continue;
                }
                // R249: the Prototype items add to an augment's sum, which its stat scales by Augment Efficiency (by 1 here, at 0%). The frozen
                // base and contributions are the sum's; the stat's base is the scaled sum, and its final is unchanged.
                var sum = division && AddedStats.Contains(stat + "_sum") ? actual.Calculation.Breakdowns[stat + "_sum"] : null;
                Close(expected.GetProperty("base").GetDouble(), sum?.Base ?? breakdown.Base);
                Close(Expected(id, stat, expected.GetProperty("final").GetDouble()), breakdown.Final);
                Assert.Equal(expected.GetProperty("clamped").GetBoolean(), breakdown.Clamped);
                var contributions = expected.GetProperty("contributions").EnumerateArray().ToArray();
                // R174 moved Striker's, Heartbreaker's and Hunter's Fury's four-piece rows from the weapon damage multiplier to the bullets-only
                // one, unchanged: here Striker's alone, in striker-rifle, with no stacks. The owner's calls of 2026-11-28 moved R174's first batch of
                // talents the same way: here Ranger, in shotgun-close, and Perfect Ranger, in foundry-shield, where the context gives a distance.
                var actualContributions = sum?.Contributions ?? breakdown.Contributions;
                if (sum is not null) { Close(sum.Final, breakdown.Base); Assert.Empty(breakdown.Contributions); }
                if (division && stat == "weapon_damage_multiplier")
                {
                    var moved = actual.Calculation.Breakdowns["projectile_weapon_damage_multiplier"].Contributions;
                    string[] want = id switch
                    {
                        _ when id.StartsWith("division-fixtures/striker-rifle/", StringComparison.Ordinal) => ["gear_set_striker_s_battlegear"],
                        "division-fixtures/shotgun-close/resolve-context" => ["weapon_talent_ranger"],
                        "division-fixtures/foundry-shield/resolve-context" => ["weapon_talent_perfect_ranger"],
                        _ => [],
                    };
                    Assert.Equal(want, moved.Select(contribution => contribution.Source.Id));
                    actualContributions = [.. actualContributions, .. moved];
                }
                // Foundry Bulwark's two pieces give Increased Threat since sheet-dps.candidate.1 (2027-01-01). No frozen build had any.
                if (stat == "increased_threat" && Fixture(id) == "foundry-shield")
                {
                    Assert.Equal("gear_set_foundry_bulwark", Assert.Single(actualContributions).Source.Id);
                    actualContributions = [];
                }
                Assert.Equal(contributions.Length, actualContributions.Length);
                for (var index = 0; index < contributions.Length; index++)
                {
                    var contribution = contributions[index];
                    var value = actualContributions[index];
                    var owner = contribution.GetProperty("source");
                    Assert.Equal(new ModifierSource(owner.GetProperty("kind").GetString()!, owner.GetProperty("id").GetString()!, owner.GetProperty("name").GetString()!,
                        owner.TryGetProperty("rank", out var rank) ? rank.GetInt32() : 0, OptionalString(owner, "slotId")), value.Source);
                    Assert.Equal(contribution.GetProperty("op").GetString(), value.Op);
                    // Buckets are removed; a bucketed contribution must not hide here.
                    Assert.Equal("", OptionalString(contribution, "bucket"));
                    // A value the update moves is its set's one contribution.
                    var frozenValue = contribution.GetProperty("value").GetDouble();
                    Close(contributions.Length == 1 && UpdatedValues.ContainsKey((Fixture(id), stat)) ? Expected(id, stat, frozenValue) : frozenValue, value.Value);
                }
            }
            Assert.Equal(breakdowns.EnumerateObject().Count(), actual.Calculation.Breakdowns.Keys.Count(stat => !constants.Contains(stat) && !(division && AddedStats.Contains(stat))));
        });
        Add("sets", () =>
        {
            var sets = result.TryGetProperty("sets", out var expectedSets) ? expectedSets.EnumerateArray().ToArray() : [];
            Assert.Equal(sets.Length, actual.ActiveSets.Length);
            for (var index = 0; index < sets.Length; index++)
            {
                var expected = sets[index];
                var set = actual.ActiveSets[index];
                Assert.Equal(expected.GetProperty("id").GetString(), set.SetId);
                Assert.Equal(expected.GetProperty("name").GetString(), set.Name);
                Assert.Equal(expected.GetProperty("pieces").GetInt64(), set.Pieces);
                // v1 omitted a zero bonusPieces.
                Assert.Equal(expected.TryGetProperty("bonusPieces", out var bonusPieces) ? bonusPieces.GetInt64() : 0, set.BonusPieces);
                // The thresholds are the set's bonus piece counts, in pack order.
                Assert.Equal(expected.GetProperty("thresholds").EnumerateArray().Select(value => value.GetInt64()),
                    compiled.Pack.Sets.Single(definition => definition.ID == set.SetId).Bonuses.Select(bonus => bonus.Pieces));
                Assert.Equal(expected.GetProperty("activeBonuses").EnumerateArray().Select(value => value.GetInt64()), set.AppliedBonuses);
            }
        });
        return comparisons;
    }

    private static CompiledPackExpressions? ConvertSuite(string suite, long level)
    {
        var source = LegacyPacks.Read(Suites[suite].PackBytes);
        var pack = SyntheticV1.Simplify(suite == FoldedSuite ? FoldPassivePack(source) : source, level);
        var conversion = V1.PackV1Converter.Convert(pack);
        return conversion.Pack is null ? null : LegacyPacks.Compile(conversion.Pack);
    }

    private static string OptionalString(JsonElement value, string name) => value.TryGetProperty(name, out var property) ? property.GetString()! : "";
    private static void CheckValues(JsonElement expected, ImmutableDictionary<string, double> actual, string id = "")
    {
        Assert.Equal(expected.EnumerateObject().Count(), actual.Count);
        var differing = expected.EnumerateObject().Select(pair => (pair.Name, Value: Expected(id, pair.Name, pair.Value.GetDouble()))).Where(pair => !Near(pair.Value, actual[pair.Name]))
            .Select(pair => $"{pair.Name}: expected {pair.Value:R}, actual {actual[pair.Name]:R}").ToArray();
        Assert.True(differing.Length == 0, string.Join("; ", differing));
    }
    // Raw double comparison for calculated stats, formula bases and contributions:
    // absolute 1e-12 plus relative 1e-12. IDs, order, bounds and diagnostics are exact.
    private static void Close(double expected, double actual) => Assert.True(Near(expected, actual), $"Expected {expected:R}, actual {actual:R}");
    private static bool Near(double expected, double actual) => Math.Abs(expected - actual) <= 1e-12 + Math.Abs(expected) * 1e-12;
}
