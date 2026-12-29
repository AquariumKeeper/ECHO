using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using static CharacterPlanner.Core.Tests.GameMaths.Division;

namespace CharacterPlanner.Core.Tests.GameMaths;

/// <summary>Y8S4's gear on ShadeTech's figures: Field General and Forward Observer (Y8S4_GEAR_HANDOFF.md), and Thrive, Hearty, Siphon, Magnet and Wizard's Vest (Y8S4_NAMED_GEAR_HANDOFF.md).</summary>
public sealed class Y8S4GearTests
{
    private const string Mark = "helping_hand_mark_active";
    private static readonly string[] MarkedDamage =
        ["weapon_damage_multiplier", "skill_damage_multiplier", "burn_tick_damage", "bleed_tick_damage", "poison_tick_damage", "toxic_delivery_total_damage"];

    // Equips items, with the attributes and talents that have one choice.
    private static BuildSnapshot Wear(params string[] items)
    {
        var build = Build();
        foreach (var item in items.Select(id => Compiled.Pack.Items.Single(item => item.ID == id)))
        {
            build = build.WithEquipment(item.Slot, item.ID);
            foreach (var slot in item.TalentSlots.Where(slot => slot.Choices.Length == 1)) { build = build.WithTalentSelection(item.Slot, slot.ID, slot.Choices[0]); }
            foreach (var slot in item.AttributeSlots.Where(slot => slot.Choices.Length == 1))
            {
                var roll = Compiled.Pack.Attributes.Single(attribute => attribute.ID == slot.Choices[0].AttributeID);
                build = build.WithAttributeRoll(item.Slot, slot.ID, new(roll.ID, slot.Choices[0].Max ?? roll.Max));
            }
        }
        return build;
    }

    // The set's pieces without its chest and backpack first, so four pieces have neither upgrade.
    private static BuildSnapshot FieldGeneral(int pieces) => Wear([.. new[]
    {
        "mask_hail_mary_visor", "gloves_touchdown_gloves", "holster_leg_whip_holster", "knees_end_zone_kneepads", "chest_tackle_chest_guard", "backpack_pack_six"
    }.Take(pieces)]);

    [Theory]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(1, 0, 0, 0, 0)]
    [InlineData(2, 0.15, 0, 0, 0)]
    [InlineData(3, 0.15, 0.1, 1, 0)]
    [InlineData(4, 0.15, 0.1, 1, 60)]
    [InlineData(5, 0.15, 0.1, 1, 60)]
    [InlineData(6, 0.15, 0.1, 1, 30)]
    public void FieldGeneralByPieces(int pieces, double handling, double armor, double tier, double kits)
    {
        var (bare, build) = (Stats(Build()), FieldGeneral(pieces));
        var (plain, marked) = (Stats(build), Stats(build, Context((Mark, "true"))));
        CloseTo(plain.Of("weapon_handling") - bare.Of("weapon_handling"), handling, 1e-12);
        CloseTo(plain.Of("total_armor") - bare.Of("total_armor"), armor, 1e-12);
        CloseTo(plain.Of("skill_tier") - bare.Of("skill_tier"), tier, 1e-12);
        CloseTo(plain.Of("helping_hand_kit_interval"), kits, 1e-12);
        foreach (var stat in MarkedDamage)
        {
            Assert.True(plain.Of(stat) > 0, stat);
            CloseTo(marked.Of(stat) / plain.Of(stat), pieces >= 4 ? 1.4 : 1, 1e-12);
        }
    }

    /// <summary>Helping Hand is in no slot: four pieces offer it to allies, and the chest's Blitz beside it.</summary>
    [Fact]
    public void HelpingHandAndBlitzReachAnAlly()
    {
        Assert.Empty(PartyEffectSelection.EffectsOf(Compiled, FieldGeneral(3), Context()));
        Assert.Equal(["helping_hand"], PartyEffectSelection.EffectsOf(Compiled, FieldGeneral(4), Context()).Select(effect => effect.Id));

        var giver = FieldGeneral(5);
        var stats = Stats(giver);
        CloseTo(stats.Of("skill_tier"), 1, 1e-12);
        var effects = PartyEffectSelection.EffectsOf(Compiled, giver, Context()).OrderBy(effect => effect.Id, StringComparer.Ordinal).ToArray();
        Assert.Equal(["blitz", "helping_hand"], effects.Select(effect => effect.Id));

        var plain = Stats(Build());
        var ally = Stats(Build().WithParty([new("Giver", "", 0, [.. effects.Select(effect =>
            new PartyEffect(effect.Id, effect.Modifiers.ToImmutableDictionary(modifier => modifier.Stat, modifier => modifier.Value), true))])]));
        CloseTo(ally.Of("party_bonus_armor") - plain.Of("party_bonus_armor"), 2 * stats.Of("character_armor"), 1e-6);
        CloseTo(ally.Of("skill_efficiency") - plain.Of("skill_efficiency"), 0.1, 1e-12);
        CloseTo(ally.Of("dtoc") - plain.Of("dtoc"), 0.45, 1e-12);
    }

    [Fact]
    public void StrikeOrdersSettingAmplifiesDamage()
    {
        var build = Wear("mask_forward_observer");
        var (plain, marked) = (Stats(build), Stats(build, Context(("strike_order_mark_active", "true"))));
        foreach (var stat in new[] { "weapon_damage_multiplier", "skill_damage_multiplier", "strike_order_damage_taken_factor" }) { CloseTo(marked.Of(stat) / plain.Of(stat), 1.1, 1e-12); }
        // A second exotic beside it is refused, as for any other.
        Assert.DoesNotContain(Resolve(build).Diagnostics, diagnostic => diagnostic.Code == "equipment-limit-exceeded");
        Assert.Contains(Resolve(Wear("mask_forward_observer", "backpack_sarru")).Diagnostics, diagnostic => diagnostic.Code == "equipment-limit-exceeded");
    }

    [Theory]
    [InlineData("gloves_thrive", "holster_hearty", "character_health", 270_000, 405_000, 540_000)]
    [InlineData("holster_siphon", "knees_magnet", "incoming_repairs", 0, 0.297, 0.594)]
    public void TheNamedPiecesFixedAttributes(string first, string second, string stat, double none, double one, double both)
    {
        CloseTo(Stats(Build()).Of(stat), none, 1e-6);
        CloseTo(Stats(Wear(first)).Of(stat), one, 1e-6);
        CloseTo(Stats(Wear(second)).Of(stat), one, 1e-6);
        CloseTo(Stats(Wear(first, second)).Of(stat), both, 1e-6);
    }

    [Theory]
    [InlineData("gloves_thrive", "health_percent_named_gear", 0.5, 0.75)]
    [InlineData("holster_hearty", "health_percent_named_gear", 0.5, 0.75)]
    [InlineData("holster_siphon", "incoming_repairs_named_gear", 0.297, 0.439)]
    [InlineData("knees_magnet", "incoming_repairs_named_gear", 0.297, 0.439)]
    public void TheirPrototypeMaximums(string id, string attribute, double high, double prototype)
    {
        var slot = Compiled.Pack.Items.Single(item => item.ID == id).Slot;
        bool Accepts(double value, bool upgraded)
        {
            var build = Build().WithEquipment(slot, id).WithAttributeRoll(slot, "minor_1", new(attribute, value));
            return !Resolve(upgraded ? build.WithPrototype(slot, new(id, "", 0)) : build).Diagnostics.Any(diagnostic => diagnostic.Code == "attribute-roll-invalid");
        }
        Assert.Equal((true, false, true, false), (Accepts(high, false), Accepts(prototype, false), Accepts(prototype, true), Accepts(prototype + 0.001, true)));
    }

    /// <summary>A brand counts the pieces in its own list, and Wizard's Vest is in Hana-U's.</summary>
    [Fact]
    public void EachNamedPieceCountsForItsBrand()
    {
        foreach (var id in new[] { "gloves_thrive", "holster_hearty", "holster_siphon", "knees_magnet", "chest_wizard_s_vest" })
        {
            Assert.Equal(1, Assert.Single(Resolve(Wear(id)).ActiveSets).Pieces);
        }
        var gloves = Compiled.Pack.Sets.Single(set => set.Items.Contains("chest_wizard_s_vest")).Items.Single(id => id.StartsWith("gloves_", StringComparison.Ordinal));
        var (one, two) = (Stats(Build().WithEquipment("gloves", gloves)), Stats(Build().WithEquipment("gloves", gloves).WithEquipment("chest", "chest_wizard_s_vest")));
        Assert.Equal((0.1, 0d), (one.Of("skill_haste"), one.Of("skill_damage")));
        CloseTo(two.Of("skill_haste"), 0.1, 1e-12);
        CloseTo(two.Of("skill_damage"), 0.13, 1e-12);
    }
}
