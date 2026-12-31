using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;
using static CharacterPlanner.Core.Tests.TestPacks;

namespace CharacterPlanner.Core.Tests;

public sealed class PackValidatorTests
{
    private static readonly GamePack Pack = Tiny;
    // Tiny with a numeric input no rule drives, for defaults in fights with enemy fire.
    private static readonly GamePack Rated = Tiny with { NumericContextInputs = [.. Tiny.NumericContextInputs, new() { ID = "enemy_target", Name = "Enemy target", Min = 0, Max = 2, Step = 1, Default = 2, Options = [new(0, "No target"), new(1, "Normal"), new(2, "Elite")] }, new() { ID = "rate", Name = "Rate", Min = 0, Max = 100, Step = 1, Default = 50 }] };

    private static GamePack Item(string id, Func<ItemDefinition, ItemDefinition> edit) => Pack with { Items = [.. Pack.Items.Select(item => item.ID == id ? edit(item) : item)] };
    private static GamePack Talent(string id, Func<TalentDefinition, TalentDefinition> edit) => Pack with { Talents = [.. Pack.Talents.Select(talent => talent.ID == id ? edit(talent) : talent)] };
    private static GamePack Stat(string id, Func<StatDefinition, StatDefinition> edit) => Pack with { Stats = [.. Pack.Stats.Select(stat => stat.ID == id ? edit(stat) : stat)] };
    private static GamePack Skill(Func<ActiveSkillDefinition, ActiveSkillDefinition> edit) => Pack with { ActiveSkills = [edit(Pack.ActiveSkills[0])] };
    private static GamePack Mod(Func<StatModifier, StatModifier> edit) => Pack with { Mods = [Pack.Mods[0] with { Modifiers = [edit(Pack.Mods[0].Modifiers[0])] }] };
    private static GamePack Gate(ImmutableDictionary<string, string> requires) => Item("mask_a", item => item with { Modifiers = [item.Modifiers[0] with { RequiresContext = requires }] });
    private static GamePack Ally(Func<StatModifier, StatModifier> edit) => Talent("talent_party", talent => talent with
    { AllyEffects = [talent.AllyEffects[0] with { Modifiers = [edit(talent.AllyEffects[0].Modifiers[0])] }] });
    private static GamePack Layout(Func<PackLayout, PackLayout> edit) => Pack with { Presentation = Pack.Presentation with { Layout = edit(Pack.Presentation.Layout!) } };
    [Fact]
    public void ARuleMayBelongToASpecializationNode()
    {
        var node = Pack.Specializations[0].Nodes[0].ID;
        var rules = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Talent = node }] } };
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-trigger");
        // Another tree with the same node makes the name ambiguous.
        var ambiguous = rules with { Specializations = [.. rules.Specializations, rules.Specializations[0] with { ID = "other_tree" }] };
        Assert.Contains(PackValidator.Validate(ambiguous).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-trigger");
    }

    private static GamePack Specialization(Func<SpecializationDefinition, SpecializationDefinition> edit) => Pack with { Specializations = [edit(Pack.Specializations[0])] };
    private static ImmutableDictionary<string, string> Map(string key, string value) => ImmutableDictionary<string, string>.Empty.Add(key, value);
    private static GamePack Formula(string formula) => Stat("total_damage", stat => stat with { Formula = formula });
    private static GamePack StatusDamage(params SimStatusDamageDefinition[] rules) => Pack with { Simulation = Pack.Simulation with { StatusDamage = [.. rules] } };
    private static GamePack When(string when) => Talent("talent_killer", talent => talent with { Modifiers = [talent.Modifiers[0] with { When = when }] });

    private static readonly Dictionary<string, (Func<GamePack> Pack, string Code, string Path)> Cases = new()
    {
        // Identity and ids
        ["unknown capability"] = (() => Pack with { Capabilities = ["weapons", "teleport"] }, "unknown-capability", "manifest.capabilities"),
        ["level"] = (() => Pack with { Level = 0 }, "invalid-integer", "level"),
        ["id pattern"] = (() => Pack with { Selectors = [Pack.Selectors[0] with { ID = "Headshot" }, Pack.Selectors[1]] }, "invalid-id", "selectors.Headshot"),
        ["id with trailing newline"] = (() => Pack with { Mods = [Pack.Mods[0] with { ID = "mod_crit\n" }] }, "invalid-id", "mods.mod_crit\n"),
        ["duplicate id"] = (() => Pack with { Mods = [Pack.Mods[0], Pack.Mods[0]] }, "duplicate-id", "mods"),
        ["blank name"] = (() => Pack with { Mods = [Pack.Mods[0] with { Name = " " }] }, "empty-name", "mods.mod_crit.name"),
        // Stats, curves, selectors, outputs, attributes
        ["stat format"] = (() => Stat("weapon_damage", stat => stat with { Format = "percentage" }), "invalid-format", "stats.weapon_damage.format"),
        ["stat range"] = (() => Stat("armor", stat => stat with { Min = 10, Max = 0 }), "bad-range", "stats.armor"),
        ["curve unsorted"] = (() => Pack with { Curves = Pack.Curves.SetItem("tiers", [new(6, 0), new(0, 1)]) }, "curve-unsorted", "curves.tiers[1]"),
        ["curve empty"] = (() => Pack with { Curves = Pack.Curves.SetItem("tiers", []) }, "curve-empty", "curves.tiers"),
        ["reserved selector"] = (() => Pack with { Selectors = [.. Pack.Selectors, new() { ID = "weapon_slot", Name = "Weapon", Values = ["primary_weapon"] }] }, "reserved-selector", "selectors.weapon_slot"),
        ["reserved fight context"] = (() => Pack with { Selectors = [.. Pack.Selectors, new() { ID = "fight_context", Name = "Fight", Values = ["static", "fight"] }] }, "reserved-selector", "selectors.fight_context"),
        ["selector without values"] = (() => Pack with { Selectors = [Pack.Selectors[0] with { Values = [] }, Pack.Selectors[1]] }, "selector-values", "selectors.headshot_mode.values"),
        ["selector and input share an id"] = (() => Pack with { Selectors = [.. Pack.Selectors, new() { ID = "stacks", Name = "Stacks", Values = ["1"] }] }, "context-id-conflict", "selectors.stacks"),
        ["build output id"] = (() => Pack with { BuildOutputs = [Pack.BuildOutputs[0] with { ID = "Bad" }] }, "invalid-build-output", "buildOutputs.Bad"),
        ["build output format"] = (() => Pack with { BuildOutputs = [Pack.BuildOutputs[0] with { Format = "" }] }, "invalid-format", "buildOutputs.dps.format"),
        ["attribute format"] = (() => Pack with { Attributes = [Pack.Attributes[0] with { Format = "ratio" }, Pack.Attributes[1]] }, "invalid-format", "attributes.weapon_damage_core.format"),
        ["attribute stat"] = (() => Pack with { Attributes = [Pack.Attributes[0] with { Stat = "missing" }, Pack.Attributes[1]] }, "unknown-stat", "attributes.weapon_damage_core.stat"),
        ["attribute step"] = (() => Pack with { Attributes = [Pack.Attributes[0] with { Step = 0 }, Pack.Attributes[1]] }, "bad-step", "attributes.weapon_damage_core.step"),
        ["attribute prototype range"] = (() => Pack with { Attributes = [Pack.Attributes[0] with { PrototypeMax = 0.1 }, Pack.Attributes[1]] }, "bad-range", "attributes.weapon_damage_core.prototype"),
        ["numeric input default"] = (() => Pack with { NumericContextInputs = [Pack.NumericContextInputs[0] with { Default = 9 }] }, "numeric-context-default-invalid", "numericInputs[0]"),
        // Modifiers
        ["modifier op"] = (() => Mod(modifier => modifier with { Op = "inc" }), "invalid-modifier-op", "mods.mod_crit.modifiers[0].op"),
        ["modifier value"] = (() => Mod(modifier => modifier with { Value = new(double.NaN) }), "invalid-number", "mods.mod_crit.modifiers[0].value"),
        ["modifier stat"] = (() => Mod(modifier => modifier with { Stat = "missing" }), "unknown-stat", "mods.mod_crit.modifiers[0].stat"),
        ["undeclared selector"] = (() => Gate(Map("overwatch", "true")), "unknown-selector", "items.mask_a.modifiers[0].requires.overwatch"),
        ["undeclared selector value"] = (() => Gate(Map("overwatch_active", "yes")), "unknown-selector-value", "items.mask_a.modifiers[0].requires.overwatch_active"),
        ["weapon_slot gate"] = (() => Gate(Map("weapon_slot", "primary_weapon")), "weapon-slot-gate", "items.mask_a.modifiers[0].requires.weapon_slot"),
        ["empty requires"] = (() => Gate(ImmutableDictionary<string, string>.Empty), "empty-requires", "items.mask_a.modifiers[0].requires"),
        ["whileHolstered on a mod"] = (() => Mod(modifier => modifier with { WhileHolstered = true }), "invalid-while-holstered", "mods.mod_crit.modifiers[0].whileHolstered"),
        ["whileHolstered on a gear talent"] = (() => Talent("talent_copier", talent => talent with { Modifiers = [new() { Stat = "armor", Op = "flat", Value = new(1), WhileHolstered = true }] }),
            "invalid-while-holstered", "talents.talent_copier.modifiers[0].whileHolstered"),
        ["ranked expression"] = (() => Pack with { AccountUpgrades = [Pack.AccountUpgrades[0] with { ModifiersPerRank = [new() { Stat = "armor", Op = "flat", Value = new("1") }] }] },
            "invalid-upgrade-modifier", "accountUpgrades.shd_level.modifiersPerRank[0].value"),
        ["ranked override"] = (() => Item("rifle_a", item => item with { Upgrade = item.Upgrade! with { ModifiersPerRank = [item.Upgrade.ModifiersPerRank[0] with { Op = "override" }] } }),
            "invalid-upgrade-modifier", "items.rifle_a.upgrade.modifiersPerRank[0].op"),
        ["ranked when"] = (() => Item("rifle_a", item => item with { Upgrade = item.Upgrade! with { ModifiersPerRank = [item.Upgrade.ModifiersPerRank[0] with { When = "1" }] } }),
            "invalid-upgrade-modifier", "items.rifle_a.upgrade.modifiersPerRank[0].when"),
        ["effect cap"] = (() => Pack with { AccountUpgrades = [Pack.AccountUpgrades[0] with { EffectCap = 101 }] }, "bad-upgrade-effect-cap", "accountUpgrades.shd_level.effectCap"),
        ["negative rank"] = (() => Pack with { AccountUpgrades = [Pack.AccountUpgrades[0] with { MaxRank = -1, EffectCap = null }] }, "invalid-integer", "accountUpgrades.shd_level.maxRank"),
        // Expressions
        ["parse error"] = (() => Formula("1 +"), "parse-error", "stats.total_damage.formula"),
        ["unknown identifier"] = (() => Formula("missing + 1"), "unknown-stat", "stats.total_damage.formula"),
        ["cycle"] = (() => Stat("weapon_damage", stat => stat with { Formula = "total_damage" }), "cycle", "stats"),
        ["curve name not literal"] = (() => Formula("curve(armor, 1)"), "literal-argument-required", "stats.total_damage.formula"),
        ["has_tag not literal"] = (() => When("has_tag(1)"), "literal-argument-required", "talents.talent_killer.modifiers[0].when"),
        ["has_selected_tag not literal"] = (() => When("has_selected_tag(1 + 1)"), "literal-argument-required", "talents.talent_killer.modifiers[0].when"),
        ["has_talent not literal"] = (() => When("has_talent(1)"), "literal-argument-required", "talents.talent_killer.modifiers[0].when"),
        ["context_value not literal"] = (() => When("context_value(1) > 0"), "literal-argument-required", "talents.talent_killer.modifiers[0].when"),
        ["curve arity"] = (() => Formula("curve('tiers')"), "function-arity", "stats.total_damage.formula"),
        ["clamp arity"] = (() => Formula("clamp(1, 2)"), "function-arity", "stats.total_damage.formula"),
        ["unknown curve"] = (() => Formula("curve('nope', 1)"), "unknown-curve", "stats.total_damage.formula"),
        ["unknown function"] = (() => Formula("pow(1, 2)"), "unknown-function", "stats.total_damage.formula"),
        ["unknown numeric input"] = (() => When("context_value('nope') > 0"), "unknown-numeric-input", "talents.talent_killer.modifiers[0].when"),
        ["unknown talent"] = (() => When("has_talent('nope')"), "unknown-talent", "talents.talent_killer.modifiers[0].when"),
        ["stat in when"] = (() => When("armor > 0"), "unknown-stat", "talents.talent_killer.modifiers[0].when"),
        // Ally effects
        ["ally op"] = (() => Ally(modifier => modifier with { Op = "mult" }), "bad-ally-effect", "talents.talent_party.allyEffects.party_boost.modifiers[0]"),
        ["ally requires"] = (() => Ally(modifier => modifier with { RequiresContext = Map("overwatch_active", "true") }), "bad-ally-effect", "talents.talent_party.allyEffects.party_boost.modifiers[0]"),
        ["ally stat"] = (() => Ally(modifier => modifier with { Stat = "missing" }), "unknown-stat", "talents.talent_party.allyEffects.party_boost.modifiers[0].stat"),
        ["ally identifier"] = (() => Ally(modifier => modifier with { Value = new("missing * 2") }), "unknown-stat", "talents.talent_party.allyEffects.party_boost.modifiers[0].value"),
        ["ally curve"] = (() => Ally(modifier => modifier with { Value = new("curve('nope', 1)") }), "unknown-curve", "talents.talent_party.allyEffects.party_boost.modifiers[0].value"),
        ["ally function"] = (() => Ally(modifier => modifier with { Value = new("context_value('stacks')") }), "function-unavailable", "talents.talent_party.allyEffects.party_boost.modifiers[0].value"),
        ["ally parse"] = (() => Ally(modifier => modifier with { Value = new("(") }), "parse-error", "talents.talent_party.allyEffects.party_boost.modifiers[0].value"),
        ["ally stack"] = (() => Talent("talent_party", talent => talent with { AllyEffects = [talent.AllyEffects[0] with { Stack = "" }] }), "invalid-id", "talents.talent_party.allyEffects.party_boost.stack"),
        // Slots and items
        ["item slot"] = (() => Item("mask_a", item => item with { Slot = "hat" }), "unknown-slot", "items.mask_a.slot"),
        ["slot accepts"] = (() => Item("mask_a", item => item with { Tags = ["brand_x"] }), "tag-mismatch", "items.mask_a.tags"),
        ["weapon block outside weapon slot"] = (() => Item("mask_a", item => item with { Weapon = [new("armor", 1)] }), "weapon-block-slot", "items.mask_a.weapon"),
        ["weapon block stat"] = (() => Item("rifle_a", item => item with { Weapon = [new("missing", 1)] }), "unknown-stat", "items.rifle_a.weapon.missing"),
        ["weapon block duplicate"] = (() => Item("rifle_a", item => item with { Weapon = [new("weapon_rpm", 1), new("weapon_rpm", 2)] }), "duplicate-weapon-stat", "items.rifle_a.weapon.weapon_rpm"),
        ["no attribute choices"] = (() => Item("mask_a", item => item with { AttributeSlots = [item.AttributeSlots[0] with { Choices = [] }] }), "no-attribute-choices", "items.mask_a.attributeSlots.core.choices"),
        ["attribute choice"] = (() => Item("mask_a", item => item with { AttributeSlots = [item.AttributeSlots[0] with { Choices = [new() { AttributeID = "missing" }] }] }),
            "unknown-attribute", "items.mask_a.attributeSlots.core.choices[0].attribute"),
        ["attribute choice range"] = (() => Item("mask_a", item => item with { AttributeSlots = [item.AttributeSlots[0] with { Choices = [new() { AttributeID = "armor_core", Min = 5, Max = 1 }] }] }),
            "bad-range", "items.mask_a.attributeSlots.core.choices[0]"),
        ["mod choice"] = (() => Item("mask_a", item => item with { ModSlots = [item.ModSlots[0] with { Choices = ["missing"] }] }), "unknown-mod", "items.mask_a.modSlots.mod.choices"),
        ["no mod choices"] = (() => Item("mask_a", item => item with { ModSlots = [item.ModSlots[0] with { Choices = [] }] }), "no-mod-choices", "items.mask_a.modSlots.mod.choices"),
        ["talent choice"] = (() => Item("mask_a", item => item with { TalentSlots = [item.TalentSlots[0] with { Choices = ["missing"] }] }), "unknown-talent", "items.mask_a.talentSlots.talent.choices"),
        ["roll attribute"] = (() => Pack with { Mods = [Pack.Mods[0] with { RollAttributeID = "missing" }] }, "unknown-attribute", "mods.mod_crit.rollAttribute"),
        // Talents, sets, prototype
        ["modeled by sets"] = (() => Talent("talent_party", talent => talent with { ModeledBySets = ["missing"] }), "unknown-set", "talents.talent_party.modeledBySets"),
        ["set piece credit"] = (() => Talent("talent_party", talent => talent with { SetPieceCredit = -1 }), "invalid-integer", "talents.talent_party.setPieceCredit"),
        ["copy slot"] = (() => Talent("talent_copier", talent => talent with { CopiesTalent = talent.CopiesTalent! with { From = "hat" } }), "unknown-slot", "talents.talent_copier.copiesTalent.from"),
        ["copy exclusion"] = (() => Talent("talent_copier", talent => talent with { CopiesTalent = talent.CopiesTalent! with { ExcludeTalents = ["missing"] } }), "unknown-talent", "talents.talent_copier.copiesTalent.excludeTalents"),
        ["set item"] = (() => Pack with { Sets = [Pack.Sets[0] with { Items = ["missing"] }] }, "unknown-item", "sets.set_x.items"),
        ["set pieces"] = (() => Pack with { Sets = [Pack.Sets[0] with { Bonuses = [Pack.Sets[0].Bonuses[0] with { Pieces = 0 }] }] }, "invalid-integer", "sets.set_x.bonuses[0].pieces"),
        ["prototype slot"] = (() => Pack with { Prototype = Pack.Prototype! with { Slots = ["hat"] } }, "unknown-slot", "prototype.slots[0]"),
        ["prototype input"] = (() => Pack with { Prototype = Pack.Prototype! with { NormalizeInput = "missing" } }, "unknown-numeric-input", "prototype.normalizeInput"),
        ["augment levels"] = (() => Pack with { Prototype = Pack.Prototype! with { Augments = [Pack.Prototype.Augments[0] with { Levels = 0 }] } }, "invalid-integer", "prototype.augments.augment_echo.levels"),
        // Skills and specializations
        ["skill slot choice"] = (() => Pack with { ActiveSkillSlots = [Pack.ActiveSkillSlots[0] with { Choices = ["missing"] }] }, "unknown-skill", "skillSlots.skill_1.choices"),
        ["skill family"] = (() => Skill(skill => skill with { Family = "Turret" }), "invalid-id", "skills.turret.family"),
        ["preview kind"] = (() => Skill(skill => skill with { PreviewOutputs = [skill.PreviewOutputs[0] with { Kind = "burst" }, .. skill.PreviewOutputs[1..]] }), "invalid-preview-kind", "skills.turret.previewOutputs.damage.kind"),
        ["preview headline"] = (() => Skill(skill => skill with { PreviewOutputs = [skill.PreviewOutputs[0] with { Headline = true }, .. skill.PreviewOutputs[1..]] }), "invalid-preview-headline", "skills.turret.previewOutputs.damage.headline"),
        ["preview format"] = (() => Skill(skill => skill with { PreviewOutputs = [skill.PreviewOutputs[0] with { Format = "" }, .. skill.PreviewOutputs[1..]] }), "invalid-format", "skills.turret.previewOutputs.damage.format"),
        ["preview scope"] = (() => Skill(skill => skill with { PreviewOutputs = [skill.PreviewOutputs[0] with { Formula = "skill_mod_other" }, .. skill.PreviewOutputs[1..]] }), "unknown-stat", "skills.turret.previewOutputs.damage"),
        ["skill mod input"] = (() => Skill(skill => skill with { ModSlots = [skill.ModSlots[0] with { Choices = [skill.ModSlots[0].Choices[0] with { Input = "damage" }] }] }),
            "invalid-skill-mod-input", "skills.turret.modSlots.mod.choices.damage.input"),
        ["budget cycle"] = (() => Specialization(spec => spec with { Budgets = [spec.Budgets[0] with { ParentID = "hub" }, spec.Budgets[1]] }), "budget-cycle", "specializations.gunner.budgets"),
        ["node budget"] = (() => Specialization(spec => spec with { Nodes = [spec.Nodes[0] with { BudgetID = "missing" }, spec.Nodes[1]] }), "unknown-budget", "specializations.gunner.nodes.node_a.budgetId"),
        ["node prerequisite"] = (() => Specialization(spec => spec with { Nodes = [spec.Nodes[0], spec.Nodes[1] with { Prerequisites = ["missing"] }] }), "unknown-node", "specializations.gunner.nodes.node_b.prerequisites"),
        ["node cycle"] = (() => Specialization(spec => spec with { Nodes = [spec.Nodes[0] with { Prerequisites = ["node_b"] }, spec.Nodes[1]] }), "node-cycle", "specializations.gunner.nodes"),
        // Renamed ids
        ["rename collection"] = (() => Pack with { RenamedIds = Pack.RenamedIds.Add("weapon", Map("a", "b")) }, "unknown-rename-collection", "renamedIds.weapon"),
        ["rename existing"] = (() => Pack with { RenamedIds = Pack.RenamedIds.SetItem("item", Map("rifle_b", "rifle_a")) }, "renamed-id-exists", "renamedIds.item.rifle_b"),
        ["rename target"] = (() => Pack with { RenamedIds = Pack.RenamedIds.SetItem("item", Map("old_rifle", "missing")) }, "unknown-rename-target", "renamedIds.item.old_rifle"),
        // Simulation
        ["trigger talent"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Talent = "missing" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["cooldown from end with a cancel"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { CooldownFromEnd = true, Every = 5, ConsumeOn = "kill", Duration = 0, CancelOn = "swapped" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["cooldown from end with a duration"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { CooldownFromEnd = true, Every = 5, ConsumeOn = "kill", Duration = 3 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["cooldown from end on one enemy"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { CooldownFromEnd = true, Every = 5, ConsumeOn = "target_death", Duration = 0 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["cooldown from end without an event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { CooldownFromEnd = true, Every = 5, ConsumeOn = "" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["trigger kind"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "aura" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["stacks key"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { Key = "overwatch_active" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["cancel on stacks"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { CancelOn = "swapped" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status observer interval"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", On = "", Duration = 0, Every = 5 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status negative interval"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", On = "second", Duration = 7, Every = -1 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["weapon tags kind"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", On = "hit", Duration = 2, WeaponTags = ["weapon"] }] } }, "bad-sim-trigger", "simulation.triggers[0].weaponTags"),
        ["weapon tags unknown"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WeaponTags = ["no_such_tag"] }] } }, "bad-sim-trigger", "simulation.triggers[0].weaponTags"),
        ["weapon tags repeated"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WeaponTags = ["weapon", "weapon"] }] } }, "bad-sim-trigger", "simulation.triggers[0].weaponTags"),
        ["force headshot kind"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { On = "hit", ForceHeadshot = true }] } }, "bad-sim-trigger", "simulation.triggers[0].forceHeadshot"),
        ["force headshot event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready", On = "kill", ForceHeadshot = true }] } }, "bad-sim-trigger", "simulation.triggers[0].forceHeadshot"),
        ["grant kind"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "healing", GrantAmount = 0.5, GrantDuration = 10 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["grant amount"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "temporary_armor", GrantAmount = 1.5, GrantDuration = 10 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["armor repair over time without instances"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "armor_repair", GrantAmount = 0.1, GrantDuration = 5 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["instant armor repair with instances"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "armor_repair", GrantAmount = 0.5, GrantInstances = "independent" }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["armor repair unknown instances"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "armor_repair", GrantAmount = 0.1, GrantDuration = 5, GrantInstances = "refresh" }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["missing armor repair over time"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "missing_armor_repair", GrantAmount = 0.025, GrantDuration = 5 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["temporary armor with instances"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "temporary_armor", GrantAmount = 0.5, GrantDuration = 10, GrantInstances = "independent" }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["instances without grant"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { GrantInstances = "independent" }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["skill cooldown share above one"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "skill_cooldown", GrantAmount = 1.5 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["skill cooldown seconds above 600"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "skill_cooldown_seconds", GrantAmount = 601 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["armor kit refund of half a kit"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "armor_kit_refund", GrantAmount = 0.5 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["grant amount stat with an amount"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "temporary_armor", GrantAmount = 0.3, GrantAmountStat = Pack.Stats[0].ID, GrantDuration = 10 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["grant amount stat on a kit refund"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { On = "armor_kit", Grant = "armor_kit_refund", GrantAmountStat = Pack.Stats[0].ID }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["grant amount stat unknown"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "temporary_armor", GrantAmountStat = "nowhere", GrantDuration = 10 }] } }, "unknown-stat", "simulation.triggers[0].grantAmountStat"),
        ["active after on stacks"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { ActiveAfter = 10 }] } }, "bad-sim-trigger", "simulation.triggers[0].activeAfter"),
        ["active after above 600"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { ActiveAfter = 601 }] } }, "bad-sim-trigger", "simulation.triggers[0].activeAfter"),
        ["status also without a count"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, Also = [new() { On = "skill_kill" }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status also on its own event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, Count = 4, Also = [new() { On = Pack.Simulation.Triggers[0].On }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status also gaining two"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, Count = 4, Also = [new() { On = "skill_kill", Gain = 2 }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status also with applyOnHit"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, On = "hit", Count = 4, ApplyOnHit = true, Also = [new() { On = "skill_kill" }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status also with its own count"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, Count = 4, Also = [new() { On = "skill_kill", Count = 2 }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status also twice"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, Count = 4, Also = [new() { On = "skill_kill" }, new() { On = "skill_kill" }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status also on a whole second"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, Count = 4, Also = [new() { On = "second" }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status also on status applied"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, Count = 4, Also = [new() { On = "status_applied" }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status also on an unknown event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, Count = 4, Also = [new() { On = "nowhere" }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["status also counted on a whole second"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, On = "second", Count = 4, Also = [new() { On = "kill" }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["pass-on twice for a talent"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "hit", Total = Pack.Stats[0].ID, Duration = 10, Period = 1 }], PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 25 }, new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 10 }] } }, "bad-sim-pass-on", "simulation.passOns[1].talent"),
        ["pass-on beyond 50 m"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "hit", Total = Pack.Stats[0].ID, Duration = 10, Period = 1 }], PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 51 }] } }, "bad-sim-pass-on", "simulation.passOns[0].within"),
        ["pass-on reaching nowhere"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "hit", Total = Pack.Stats[0].ID, Duration = 10, Period = 1 }], PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 0 }] } }, "bad-sim-pass-on", "simulation.passOns[0].within"),
        ["status pass-on of a burn without a tick row"] = (() => Pack with { Simulation = Pack.Simulation with { StatusDamage = [], PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 10, Status = "burning", Share = 0.5 }] } }, "bad-sim-pass-on", "simulation.passOns[0].status"),
        ["blast with nothing to do"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Within = 10 }] } }, "bad-sim-blast", "simulation.blasts[0].amount"),
        ["blast marking a gated rule"] = (() => Pack with
        {
            Simulation = Pack.Simulation with
            {
                Blasts = [new() { Talent = Pack.Simulation.Triggers[1].Talent, On = "kill", Within = 10, Mark = Pack.Simulation.Triggers[1].Key }],
                Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { ResetOn = "target_death", WhileKey = "overwatch_active" }]
            }
        }, "bad-sim-blast", "simulation.blasts[0].mark"),
        ["blast marking a rule not held per enemy"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Within = 10, Mark = Pack.Simulation.Triggers[0].Key }] } }, "bad-sim-blast", "simulation.blasts[0].mark"),
        ["per-enemy stacks with no event and no blast marking them"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Key = "marks", Kind = "stacks", Max = 5, ResetOn = "target_death" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["trap of an unknown talent"] = (() => Pack with { Simulation = Pack.Simulation with { Traps = [new() { Talent = "nobody", TagAfter = 0.5, MaxTags = 10, Status = "shocked", StatusDuration = 10 }] } }, "bad-sim-trap", "simulation.traps[0].talent"),
        ["trap tagging eleven"] = (() => Pack with { Simulation = Pack.Simulation with { Traps = [new() { Talent = Pack.Simulation.Triggers[0].Talent, TagAfter = 0.5, MaxTags = 11, Status = "shocked", StatusDuration = 10 }] } }, "bad-sim-trap", "simulation.traps[0].maxTags"),
        ["trap with an unknown status"] = (() => Pack with { Simulation = Pack.Simulation with { Traps = [new() { Talent = Pack.Simulation.Triggers[0].Talent, TagAfter = 0.5, MaxTags = 10, Status = "frozen", StatusDuration = 10 }] } }, "bad-sim-trap", "simulation.traps[0].status"),
        ["trap burning without a tick row"] = (() => Pack with { Simulation = Pack.Simulation with { StatusDamage = [], Traps = [new() { Talent = Pack.Simulation.Triggers[0].Talent, TagAfter = 0.5, MaxTags = 10, Status = "burning", StatusDuration = 10 }] } }, "bad-sim-trap", "simulation.traps[0].status"),
        ["trap status without a duration"] = (() => Pack with { Simulation = Pack.Simulation with { Traps = [new() { Talent = Pack.Simulation.Triggers[0].Talent, TagAfter = 0.5, MaxTags = 10, Status = "shocked" }] } }, "bad-sim-trap", "simulation.traps[0].statusDuration"),
        ["trap with a negative cut"] = (() => Pack with { Simulation = Pack.Simulation with { Traps = [new() { Talent = Pack.Simulation.Triggers[0].Talent, TagAfter = 0.5, MaxTags = 10, Status = "shocked", StatusDuration = 10, Cut = -1 }] } }, "bad-sim-trap", "simulation.traps[0].cut"),
        ["redirect of an unknown talent"] = (() => Pack with { Simulation = Pack.Simulation with { Redirects = [new() { Talent = "nobody", Share = 0.5, Within = 30 }] } }, "bad-sim-redirect", "simulation.redirects[0].talent"),
        ["redirect of all of a hit"] = (() => Pack with { Simulation = Pack.Simulation with { Redirects = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Share = 1, Within = 30 }] } }, "bad-sim-redirect", "simulation.redirects[0].share"),
        ["redirect beyond 50 m"] = (() => Pack with { Simulation = Pack.Simulation with { Redirects = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Share = 0.5, Within = 51 }] } }, "bad-sim-redirect", "simulation.redirects[0].within"),
        ["two redirects for a talent"] = (() => Pack with { Simulation = Pack.Simulation with { Redirects = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Share = 0.5, Within = 30 }, new() { Talent = Pack.Simulation.Triggers[0].Talent, Share = 0.5, Within = 30 }] } }, "bad-sim-redirect", "simulation.redirects[1].talent"),
        ["status pass-on without a share"] = (() => Pack with { Simulation = Pack.Simulation with { PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 10, Status = "bleeding" }] } }, "bad-sim-pass-on", "simulation.passOns[0].status"),
        ["status pass-on to some"] = (() => Pack with { Simulation = Pack.Simulation with { PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 10, Status = "any", Share = 0.5, To = "some" }] } }, "bad-sim-pass-on", "simulation.passOns[0].status"),
        ["debuff pass-on to all"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "hit", Total = Pack.Stats[0].ID, Duration = 10, Period = 1 }], PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 25, To = "all" }] } }, "bad-sim-pass-on", "simulation.passOns[0].status"),
        ["pass-on without a debuff"] = (() => Pack with { Simulation = Pack.Simulation with { PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 25 }] } }, "bad-sim-pass-on", "simulation.passOns[0].talent"),
        ["pass-on with within and withinStat"] = (() => Pack with { Simulation = Pack.Simulation with { PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 10, WithinStat = Pack.Stats[0].ID, Status = "any", Share = 0.5 }] } }, "bad-sim-pass-on", "simulation.passOns[0].within"),
        ["pass-on with an unknown withinStat"] = (() => Pack with { Simulation = Pack.Simulation with { PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, WithinStat = "missing", Status = "any", Share = 0.5 }] } }, "unknown-stat", "simulation.passOns[0].withinStat"),
        ["status pass-on with share and shareStat"] = (() => Pack with { Simulation = Pack.Simulation with { PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 10, Status = "any", Share = 0.5, ShareStat = Pack.Stats[0].ID }] } }, "bad-sim-pass-on", "simulation.passOns[0].status"),
        ["status pass-on with an unknown shareStat"] = (() => Pack with { Simulation = Pack.Simulation with { PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 10, Status = "any", ShareStat = "missing" }] } }, "unknown-stat", "simulation.passOns[0].shareStat"),
        ["control status on a shield"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Status = "shocked", ControlStatus = true, Shield = Pack.Simulation.Skills[0].Cooldown }] } }, "bad-sim-skill", "simulation.skills[0].controlStatus"),
        ["falloff on a control area"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Rate = "", Impact = "", Status = "shocked", ControlStatus = true, Area = Pack.Simulation.Skills[0].Window, AreaFull = Pack.Simulation.Skills[0].Window, AreaEdge = 0.5 }] } }, "bad-sim-skill", "simulation.skills[0].areaFull"),
        ["control status on a burn"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Status = "burning", ControlStatus = true }] } }, "bad-sim-skill", "simulation.skills[0].controlStatus"),
        ["control status without a window"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Rate = "", Window = "", Status = "shocked", ControlStatus = true }] } }, "bad-sim-skill", "simulation.skills[0].controlStatus"),
        ["skill area falloff without an edge"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Area = Pack.Simulation.Skills[0].Cooldown, AreaFull = Pack.Simulation.Skills[0].Cooldown }] } }, "bad-sim-skill", "simulation.skills[0].areaEdge"),
        ["skill area edge over 1"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Area = Pack.Simulation.Skills[0].Cooldown, AreaFull = Pack.Simulation.Skills[0].Cooldown, AreaEdge = 1.5 }] } }, "bad-sim-skill", "simulation.skills[0].areaEdge"),
        ["skill area edge without a full radius"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Area = Pack.Simulation.Skills[0].Cooldown, AreaEdge = 0.5 }] } }, "bad-sim-skill", "simulation.skills[0].areaFull"),
        ["skill area falloff without an area"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { AreaFull = Pack.Simulation.Skills[0].Cooldown, AreaEdge = 0.5 }] } }, "bad-sim-skill", "simulation.skills[0].areaFull"),
        ["skill area on a shield"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Shield = Pack.Simulation.Skills[0].Cooldown, Area = Pack.Simulation.Skills[0].Cooldown }] } }, "bad-sim-skill", "simulation.skills[0].area"),
        ["skill area without an impact"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Impact = "", Area = Pack.Simulation.Skills[0].Cooldown }] } }, "bad-sim-skill", "simulation.skills[0].area"),
        ["shock pass-on with skillStatuses"] = (() => Pack with { Simulation = Pack.Simulation with { PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 10, Status = "shocked", Share = 0.5, SkillStatuses = true }] } }, "bad-sim-pass-on", "simulation.passOns[0].skillStatuses"),
        ["skill status spread without tick rows"] = (() => Pack with { Simulation = Pack.Simulation with { StatusDamage = [], Spreads = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 8, SkillStatuses = true }] } }, "bad-sim-spread", "simulation.spreads[0].skillStatuses"),
        ["debuff pass-on with skillStatuses"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "hit", Total = Pack.Stats[0].ID, Duration = 10, Period = 1 }], PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 25, SkillStatuses = true }] } }, "bad-sim-pass-on", "simulation.passOns[0].skillStatuses"),
        ["debuff pass-on with a shareStat"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "hit", Total = Pack.Stats[0].ID, Duration = 10, Period = 1 }], PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 25, ShareStat = Pack.Stats[0].ID }] } }, "bad-sim-pass-on", "simulation.passOns[0].status"),
        ["spread unknown talent"] = (() => Pack with { Simulation = Pack.Simulation with { Spreads = [new() { Talent = "nobody", Within = 8, Every = 15 }] } }, "bad-sim-spread", "simulation.spreads[0].talent"),
        ["spread twice for a talent"] = (() => Pack with { Simulation = Pack.Simulation with { Spreads = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 8 }, new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 10 }] } }, "bad-sim-spread", "simulation.spreads[1].talent"),
        ["spread reaching nowhere"] = (() => Pack with { Simulation = Pack.Simulation with { Spreads = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 0 }] } }, "bad-sim-spread", "simulation.spreads[0].within"),
        ["spread cooldown negative"] = (() => Pack with { Simulation = Pack.Simulation with { Spreads = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 8, Every = -1 }] } }, "bad-sim-spread", "simulation.spreads[0].every"),
        ["spread beyond 50 m"] = (() => Pack with { Simulation = Pack.Simulation with { Spreads = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 51 }] } }, "bad-sim-spread", "simulation.spreads[0].within"),
        ["spread cooldown above 600"] = (() => Pack with { Simulation = Pack.Simulation with { Spreads = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 8, Every = 601 }] } }, "bad-sim-spread", "simulation.spreads[0].every"),
        ["blast unknown talent"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = "nobody", On = "kill", Amount = Pack.Stats[0].ID, Within = 5 }] } }, "bad-sim-blast", "simulation.blasts[0].talent"),
        ["blast on a whole second"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "second", Amount = Pack.Stats[0].ID, Within = 5 }] } }, "bad-sim-blast", "simulation.blasts[0].on"),
        ["blast on a reload"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "reload", Amount = Pack.Stats[0].ID, Within = 5 }] } }, "bad-sim-blast", "simulation.blasts[0].on"),
        ["blast burn without a tick row"] = (() => Pack with { Simulation = Pack.Simulation with { StatusDamage = [], Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID, Within = 5, Status = "burning", StatusDuration = 5 }] } }, "bad-sim-blast", "simulation.blasts[0].status"),
        ["blast status unknown"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID, Within = 5, Status = "glowing", StatusDuration = 5 }] } }, "bad-sim-blast", "simulation.blasts[0].status"),
        ["blast status without a duration"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID, Within = 5, Status = "bleeding" }] } }, "bad-sim-blast", "simulation.blasts[0].status"),
        ["blast duration without a status"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID, Within = 5, StatusDuration = 5 }] } }, "bad-sim-blast", "simulation.blasts[0].status"),
        ["blast beyond 50 m"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID, Within = 51 }] } }, "bad-sim-blast", "simulation.blasts[0].within"),
        ["hold delay on temporary armor"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "temporary_armor", GrantAmount = 0.5, GrantDuration = 10, GrantHoldDelay = 1 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["hold delay above 60"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "skill_cooldown", GrantAmount = 1, GrantHoldDelay = 61 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["limitBlocks without a limit"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { LimitBlocks = true }] } }, "bad-sim-trigger", "simulation.triggers[0].limitBlocks"),
        ["lossFromRise without a loss"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { LossFromRise = true }] } }, "bad-sim-trigger", "simulation.triggers[0].loss"),
        ["hold delay without a grant"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { GrantHoldDelay = 1 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["armor kit refund on a kill"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { On = "kill", Grant = "armor_kit_refund", GrantAmount = 1 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["armor kit refund over time"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "armor_kit_refund", GrantAmount = 1, GrantDuration = 5 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["skill cooldown over time"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "skill_cooldown", GrantAmount = 0.1, GrantDuration = 5 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["refreshOn on untimed stacks"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { RefreshOn = "kill", Duration = 0 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["primeHolstered on a buff"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { PrimeHolstered = 5 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["primeHolstered with an event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready", Duration = 0, PrimeHolstered = 5 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["primeHolstered with a grant"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready", On = "", Duration = 0, PrimeHolstered = 5, Grant = "skill_cooldown", GrantAmount = 0.5 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["primeHolstered with a refill"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready", On = "", Duration = 0, PrimeHolstered = 5, Refill = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["shareCopies on a ready rule"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready", ShareCopies = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["weaponTypes alone"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WeaponTypes = ["rifle"] }] } }, "bad-sim-trigger", "simulation.triggers[0].weaponTypes"),
        ["differentTypes without weaponTypes"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { DifferentTypes = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["everyPerType without every"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { EveryPerType = true, WeaponTypes = ["rifle"] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["assumeWithoutDistance without bands or a range"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "distance", On = "", Duration = 0, AssumeWithoutDistance = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["assumeWithoutDistance on a status"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", On = "hit", Status = "burning", Within = 10, AssumeWithoutDistance = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["assumeWithoutDistance on one rule of a key"] = (() => Assumed(rule => rule, rule => rule with { Within = 0, AssumeWithoutDistance = false }), "bad-sim-trigger", "simulation.triggers[1].assumeWithoutDistance"),
        ["assumeWithoutDistance on a gate's key"] = (() => Assumed(rule => rule, rule => rule with { Key = "overwatch_active", Kind = "buff", Max = 0, Duration = 5, Within = 0, AssumeWithoutDistance = false, WhileKey = "stacks" }), "bad-sim-trigger", "simulation.triggers[2].whileKey"),
        ["assumeWithoutDistance without a range"] = (() => Assumed(rule => rule with { Within = 0 }, rule => rule), "bad-sim-trigger", "simulation.triggers[1]"),
        ["duration stat on stacks with no event"] = (() => Pack with
        {
            Simulation = Pack.Simulation with
            {
                Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { On = "", ResetOn = "target_death", Duration = 0, DurationStat = "armor" }],
                Blasts = [new() { Talent = Pack.Simulation.Triggers[1].Talent, On = "kill", Within = 10, Mark = Pack.Simulation.Triggers[1].Key }]
            }
        }, "bad-sim-trigger", "simulation.triggers[1].durationStat"),
        ["blast with a fixed duration and no status"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID, Within = 5, FixedDuration = true }] } }, "bad-sim-blast", "simulation.blasts[0].fixedDuration"),
        ["blast with a negative target range"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID, Within = 5, TargetWithin = -1 }] } }, "bad-sim-blast", "simulation.blasts[0].targetWithin"),
        ["blast with too far a target range"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID, Within = 5, TargetWithin = 51 }] } }, "bad-sim-blast", "simulation.blasts[0].targetWithin"),
        ["marking blast around a near enemy"] = (() => Pack with
        {
            Simulation = Pack.Simulation with
            {
                Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { ResetOn = "target_death" }],
                Blasts = [new() { Talent = Pack.Simulation.Triggers[1].Talent, On = "kill", Within = 5, Mark = Pack.Simulation.Triggers[1].Key, TargetWithin = 15 }]
            }
        }, "bad-sim-blast", "simulation.blasts[0].targetWithin"),
        ["weapon blast on a skill's kill"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "skill_kill", Amount = Pack.Stats[0].ID, Within = 5, WeaponOnly = true }] } }, "bad-sim-blast", "simulation.blasts[0].weaponOnly"),
        ["alternation of an unknown talent"] = (() => Alternating(entry => entry with { Talent = "nobody" }), "bad-sim-alternation", "simulation.alternations[0].talent"),
        ["alternation of a weapon talent"] = (() => Alternating(entry => entry with { Talent = "talent_killer" }), "bad-sim-alternation", "simulation.alternations[0].talent"),
        ["alternation with no range"] = (() => Alternating(entry => entry with { Range = 0 }), "bad-sim-alternation", "simulation.alternations[0].range"),
        ["alternation with too long a range"] = (() => Alternating(entry => entry with { Range = 101 }), "bad-sim-alternation", "simulation.alternations[0].range"),
        ["alternation with an unknown threshold"] = (() => Alternating(entry => entry with { Threshold = "nowhere" }), "unknown-stat", "simulation.alternations[0].threshold"),
        ["alternation with a negative lockout"] = (() => Alternating(entry => entry with { Lockout = -1 }), "bad-sim-alternation", "simulation.alternations[0].lockout"),
        ["two alternations"] = (() => Alternating(entry => entry) is var pack ? pack with { Simulation = pack.Simulation with { Alternations = [pack.Simulation.Alternations[0], pack.Simulation.Alternations[0]] } } : throw new InvalidOperationException(), "bad-sim-alternation", "simulation.alternations[1]"),
        ["alternation event of another talent"] = (() => Alternating(entry => entry, rule => rule with { Talent = "talent_copier" }), "bad-sim-trigger", "simulation.triggers[2]"),
        ["alternation event on stacks"] = (() => Alternating(entry => entry, rule => rule with { Key = "stacks", Kind = "stacks", Max = 5 }), "bad-sim-trigger", "simulation.triggers[2]"),
        ["alternation event beside another"] = (() => Alternating(entry => entry, rule => rule with { On = "kill", Also = [new() { On = SimAlternation.FarKill, Gain = 1 }] }), "bad-sim-trigger", "simulation.triggers[2]"),
        ["alternation event only as a reset"] = (() => Alternating(entry => entry, rule => rule with { On = "kill" }), "bad-sim-trigger", "simulation.triggers[2]"),
        ["alternation event with weapon tags"] = (() => Alternating(entry => entry, rule => rule with { WeaponTags = ["weapon_type_rifle"] }), "bad-sim-trigger", "simulation.triggers[2]"),
        ["alternation event with requires"] = (() => Alternating(entry => entry, rule => rule with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("overwatch_active", "true") }), "bad-sim-trigger", "simulation.triggers[2]"),
        ["alternation event on a shared key"] = (() => Alternating(entry => entry, rule => rule with { Key = "overwatch_active" }), "bad-sim-trigger", "simulation.triggers[2]"),
        ["alternation key as a gate"] = (() => Alternating(entry => entry) is var pack ? pack with { Simulation = pack.Simulation with { Triggers = [pack.Simulation.Triggers[0] with { WhileKey = "headshot_mode" }, .. pack.Simulation.Triggers.Skip(1)] } } : throw new InvalidOperationException(), "bad-sim-trigger", "simulation.triggers[0].whileKey"),
        ["alternation event on talent damage"] = (() => Alternating(entry => entry) is var pack ? pack with { Simulation = pack.Simulation with { TalentDamage = [new() { Talent = "talent_party", On = SimAlternation.Full, Duration = 5, Period = 1, Total = "armor" }] } } : throw new InvalidOperationException(), "bad-sim-talent-damage", "simulation.talentDamage[0].on"),
        ["alternation of a talent nothing carries"] = (() => Alternating(entry => entry) is var pack ? pack with
        {
            Talents = [.. pack.Talents.Select(talent => talent.ID == "talent_party" ? talent with { ModeledBySets = [] } : talent)],
            Items = [.. pack.Items.Select(item => item with { TalentSlots = [.. item.TalentSlots.Select(slot => slot with { Choices = [.. slot.Choices.Where(id => id != "talent_party")] })] })]
        } : throw new InvalidOperationException(), "bad-sim-alternation", "simulation.alternations[0].talent"),
        ["alternation event of no alternation"] = (() => Alternating(entry => entry) is var pack ? pack with { Simulation = pack.Simulation with { Alternations = [] } } : throw new InvalidOperationException(), "bad-sim-trigger", "simulation.triggers[2]"),
        ["blast with two reaches"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID, Within = 5, WithinStat = "armor" }] } }, "bad-sim-blast", "simulation.blasts[0].within"),
        ["blast with an unknown reach stat"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID, WithinStat = "nowhere" }] } }, "unknown-stat", "simulation.blasts[0].withinStat"),
        ["blast with no reach"] = (() => Pack with { Simulation = Pack.Simulation with { Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "kill", Amount = Pack.Stats[0].ID }] } }, "bad-sim-blast", "simulation.blasts[0].within"),
        ["assumeWithoutDistance on a buff"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { AssumeWithoutDistance = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["a selector default outside its values"] = (() => Pack with { Selectors = [.. Pack.Selectors.Select(selector => selector with { Default = "nowhere" })] }, "selector-default", $"selectors.{Pack.Selectors[0].ID}.default"),
        ["lockoutAlways without a lockout"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { LockoutAlways = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["gainAtLockoutEnd with a consume"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { CancelOn = "swap", CancelFor = 5, GainAtLockoutEnd = true, ConsumeOn = "reload" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["gainAtLockoutEnd with a chance"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { CancelOn = "swap", CancelFor = 5, GainAtLockoutEnd = true, Chance = 0.5 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["one talent's stacks on a key shaped two ways"] = (() => Pack with
        {
            Simulation = Pack.Simulation with
            {
                Triggers = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Key = "stacks", Kind = "stacks", On = "hit", Max = 5, Duration = 5 },
                    new() { Talent = Pack.Simulation.Triggers[0].Talent, Key = "stacks", Kind = "stacks", On = "kill", Max = 4, Duration = 5 }]
            }
        }, "bad-sim-trigger", "simulation.triggers[1]"),
        ["refillBoth without refill"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RefillBoth = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["primeHolstered too long"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready", On = "", Duration = 0, PrimeHolstered = 601 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["fromFirstGain on a buff"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { FromFirstGain = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["fromFirstGain untimed"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { FromFirstGain = true, Duration = 0 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn on decaying stacks"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { RefreshOn = "kill", Refresh = true, Decay = 1 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn on stacks on each enemy"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { RefreshOn = "kill", ResetOn = "target_death" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["fromFirstGain on a shared key"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { FromFirstGain = true }, Pack.Simulation.Triggers[1] with { Talent = Pack.Simulation.Triggers[0].Talent }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["fromFirstGain with refresh"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { FromFirstGain = true, Refresh = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn its own on"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RefreshOn = "kill" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn an unknown event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RefreshOn = "sneeze" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn on an untimed buff"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Duration = 0, ConsumeOn = "shot", RefreshOn = "hit" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn with cooldownFromEnd"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RefreshOn = "hit", CooldownFromEnd = true, Every = 5 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn an also event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RefreshOn = "hit", Also = [new() { On = "hit" }] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn its resetOn"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RefreshOn = "reload", ResetOn = "reload" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn on a gated rule"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RefreshOn = "hit", WhileStatus = "burning" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn its cancelOn"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RefreshOn = "swap", CancelOn = "swap" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["whilePlayerStatus unknown status"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhilePlayerStatus = "sneezing" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["whilePlayerStatus with whileStatus"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhilePlayerStatus = "bleeding", WhileStatus = "burning" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["whilePlayerStatus on a ready rule"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready", WhilePlayerStatus = "bleeding" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["bonus_armor with another field"] = (() => Rated with { Simulation = Rated.Simulation with { Triggers = [new() { Talent = "test", Key = "rate", Kind = "bonus_armor", Duration = 5 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["bonus_armor on a selector"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "bonus_armor", On = "", Duration = 0 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["anyStatusExcept without any"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhileStatus = "burning", AnyStatusExcept = ["ensnared"] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["anyStatusExcept unknown status"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhileStatus = "any", AnyStatusExcept = ["sneezing"] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["anyStatusExcept every status"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhileStatus = "any", AnyStatusExcept = ["burning", "bleeding", "poisoned", "shocked", "ensnared", "blinded", "disoriented", "disrupted"] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["anyStatusExcept repeated"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhilePlayerStatus = "any", AnyStatusExcept = ["ensnared", "ensnared"] }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["refreshOn with whilePlayerStatus"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RefreshOn = "hit", WhilePlayerStatus = "bleeding" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["enemy status unlisted target"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 3, Status = "bleeding", Duration = 2 }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].target"),
        ["enemy status no target"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 0, Status = "bleeding", Duration = 2 }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].target"),
        ["enemy status unknown status"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 1, Status = "sneezing", Duration = 2 }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].status"),
        ["enemy status twice"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 1, Status = "bleeding", Duration = 2 }, new() { Target = 1, Status = "bleeding", Duration = 3 }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[1]"),
        ["enemy status no duration"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 1, Status = "bleeding", Duration = 0 }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].duration"),
        ["enemy status control tick"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 1, Status = "shocked", Duration = 2, Tick = "armor", Period = 0.5 }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].tick"),
        ["enemy status unknown tick"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 1, Status = "bleeding", Duration = 2, Tick = "missing", Period = 0.5 }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].tick"),
        ["enemy status tick without period"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 1, Status = "bleeding", Duration = 2, Tick = "armor" }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].period"),
        ["enemy status period without tick"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 1, Status = "bleeding", Duration = 2, Period = 0.5 }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].tick"),
        ["enemy status unknown resistance"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 1, Status = "bleeding", Duration = 2, Resistances = ["missing"] }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].resistances"),
        ["enemy status floor without resistance"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 1, Status = "bleeding", Duration = 2, MinDuration = 0.5 }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].minDuration"),
        ["enemy status floor above duration"] = (() => Rated with { Simulation = Rated.Simulation with { EnemyStatuses = [new() { Target = 1, Status = "bleeding", Duration = 2, Resistances = ["armor"], MinDuration = 3 }] } }, "bad-sim-enemy-status", "simulation.enemyStatuses[0].minDuration"),
        ["incoming default on a driven key"] = (() => Pack with { Simulation = Pack.Simulation with { IncomingDefaults = [new() { Input = "stacks", Value = 1 }] } }, "bad-sim-incoming-default", "simulation.incomingDefaults[0].input"),
        ["incoming default unknown input"] = (() => Pack with { Simulation = Pack.Simulation with { IncomingDefaults = [new() { Input = "missing", Value = 1 }] } }, "bad-sim-incoming-default", "simulation.incomingDefaults[0].input"),
        ["incoming default twice"] = (() => Rated with { Simulation = Rated.Simulation with { IncomingDefaults = [new() { Input = Rated.NumericContextInputs[1].ID, Value = 1 }, new() { Input = Rated.NumericContextInputs[1].ID, Value = 1 }] } }, "bad-sim-incoming-default", "simulation.incomingDefaults[1].input"),
        ["incoming default off its range"] = (() => Rated with { Simulation = Rated.Simulation with { IncomingDefaults = [new() { Input = Rated.NumericContextInputs[1].ID, Value = Rated.NumericContextInputs[1].Max + 1 }] } }, "bad-sim-incoming-default", "simulation.incomingDefaults[0].value"),
        ["incoming default not the target"] = (() => Rated with { Simulation = Rated.Simulation with { IncomingDefaults = [new() { Input = "rate", Value = 1 }] } }, "bad-sim-incoming-default", "simulation.incomingDefaults[0].input"),
        ["incoming default no target"] = (() => Rated with { Simulation = Rated.Simulation with { IncomingDefaults = [new() { Input = "enemy_target", Value = 0 }] } }, "bad-sim-incoming-default", "simulation.incomingDefaults[0].value"),
        ["incoming default not a listed profile"] = (() => Rated with { Simulation = Rated.Simulation with { IncomingDefaults = [new() { Input = "enemy_target", Value = 3 }] } }, "bad-sim-incoming-default", "simulation.incomingDefaults[0].value"),
        ["incoming default by distance too"] = (() => Rated with { Simulation = Rated.Simulation with { IncomingDefaults = [new() { Input = Rated.NumericContextInputs[1].ID, Value = 1 }], DistanceDefaults = [new() { Input = Rated.NumericContextInputs[1].ID, Bands = [new() { Value = 1 }] }] } }, "bad-sim-incoming-default", "simulation.incomingDefaults[0].input"),
        ["requires on stacks with no event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { On = "", GainWhileHolstered = 1, RequiresContext = ImmutableDictionary<string, string>.Empty.Add("overwatch_active", "true") }] } }, "bad-sim-trigger", "simulation.triggers[0].requires"),
        ["requires unknown selector"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("nowhere", "true") }] } }, "unknown-selector", "simulation.triggers[0].requires.nowhere"),
        ["requires a driven key"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add(Pack.Simulation.Triggers[0].Key, "true") }] } }, "bad-sim-trigger", "simulation.triggers[0].requires." + Pack.Simulation.Triggers[0].Key),
        ["chance zero"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Chance = 0 }] } }, "bad-sim-trigger", "simulation.triggers[0].chance"),
        ["chance above one"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Chance = 1.5 }] } }, "bad-sim-trigger", "simulation.triggers[0].chance"),
        ["chance on a status that arms the next hit"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", On = "hit", Duration = 7, Chance = 0.4 }] } }, "bad-sim-trigger", "simulation.triggers[0].chance"),
        ["noRenew on a status that arms the next hit"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", On = "hit", Duration = 7, NoRenew = true }] } }, "bad-sim-trigger", "simulation.triggers[0].noRenew"),
        ["chance on stacks"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { Chance = 0.25 }] } }, "bad-sim-trigger", "simulation.triggers[0].chance"),
        ["grant without kind"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { GrantAmount = 0.5 }] } }, "bad-sim-trigger", "simulation.triggers[0].grant"),
        ["count window without count"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { CountWindow = 20 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["count window negative"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Count = 3, CountWindow = -1 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["max magazine kind"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { MaxMagazine = 0.5 }] } }, "bad-sim-trigger", "simulation.triggers[0].maxMagazine"),
        ["max magazine share"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { MaxMagazine = 1.5 }] } }, "bad-sim-trigger", "simulation.triggers[0].maxMagazine"),
        ["loss with a duration"] = (() => WithLoss(rule => rule with { Duration = 5 }), "bad-sim-trigger", "simulation.triggers[1].loss"),
        ["loss without a period"] = (() => WithLoss(rule => rule with { LossEvery = 0 }), "bad-sim-trigger", "simulation.triggers[1].loss"),
        ["loss period without rows"] = (() => WithLoss(rule => rule with { Loss = [] }), "bad-sim-trigger", "simulation.triggers[1].loss"),
        ["loss out of order"] = (() => WithLoss(rule => rule with { Loss = [new() { Amount = 1 }, new() { Amount = 2 }] }), "bad-sim-trigger", "simulation.triggers[1].loss"),
        ["firing on a hit"] = (() => WithLoss(rule => rule with { FiringEvery = 1 }), "bad-sim-trigger", "simulation.triggers[1].firingEvery"),
        ["firing with a reset"] = (() => WithLoss(rule => rule with { On = "shot", FiringEvery = 1, ResetOn = "reload" }), "bad-sim-trigger", "simulation.triggers[1].firingEvery"),
        ["max with no higher"] = (() => WithLoss(rule => rule with { MaxWith = new() { Talent = "talent_party", Max = rule.Max } }), "bad-sim-trigger", "simulation.triggers[1].maxWith"),
        ["max with no room"] = (() => WithLoss(rule => rule with { MaxWith = new() { Talent = "talent_party", Max = 9000 } }), "bad-sim-trigger", "simulation.triggers[1].maxWith.max"),
        ["max with unknown talent"] = (() => WithLoss(rule => rule with { MaxWith = new() { Talent = "nowhere", Max = rule.Max + 1 } }), "bad-sim-trigger", "simulation.triggers[1].maxWith.talent"),
        ["max with a weapon talent"] = (() => WithLoss(rule => rule with { MaxWith = new() { Talent = "talent_killer", Max = rule.Max + 1 } }), "bad-sim-trigger", "simulation.triggers[1].maxWith.talent"),
        ["max with a talent weapons carry too"] = (() => WithLoss(rule => rule with { MaxWith = new() { Talent = "talent_party", Max = rule.Max + 1 } }) is var pack
            ? pack with { Items = [.. pack.Items.Select(item => item.TalentSlots.Any(slot => slot.Choices.Contains("talent_killer")) ? item with { TalentSlots = [item.TalentSlots[0] with { Choices = [.. item.TalentSlots[0].Choices, "talent_party"] }] } : item)] }
            : throw new InvalidOperationException(), "bad-sim-trigger", "simulation.triggers[1].maxWith.talent"),
        ["while key kind"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1], Pack.Simulation.Triggers[0] with { Key = "headshot_mode", Kind = "lockout", WhileKey = "stacks" }] } }, "bad-sim-trigger", "simulation.triggers[2].whileKey"),
        ["while key on holstered gains"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { WhileKey = "overwatch_active", GainWhileHolstered = 1, WeaponTags = ["weapon_type_rifle"] }] } }, "bad-sim-trigger", "simulation.triggers[1].whileKey"),
        ["target death on a status rule"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", On = "target_death" }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].on"),
        ["distance input unknown"] = (() => DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "luck", Bands = [new() { Value = 1 }] }] } }, "bad-sim-distance-default", "simulation.distanceDefaults[0].input"),
        ["distance on a driven key"] = (() => DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "stacks", Bands = [new() { Value = 1 }] }] } }, "bad-sim-distance-default", "simulation.distanceDefaults[0].input"),
        ["distance value off step"] = (() => DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "hit_rate", Bands = [new() { UpTo = 15, Value = 72 }, new() { Value = 30 }] }] } }, "bad-sim-distance-default", "simulation.distanceDefaults[0].bands[0].value"),
        ["distance bad band keeps the baseline"] = (() => DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "hit_rate", Bands = [new() { UpTo = 30, Value = 70 }, new() { UpTo = 2000, Value = 50 }, new() { UpTo = 20, Value = 40 }, new() { Value = 30 }] }] } }, "bad-sim-distance-default", "simulation.distanceDefaults[0].bands[2].upTo"),
        ["distance input twice"] = (() => DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "hit_rate", Bands = [new() { Value = 1 }] }, new() { Input = "hit_rate", Bands = [new() { Value = 2 }] }] } }, "bad-sim-distance-default", "simulation.distanceDefaults[1].input"),
        ["distance without bands"] = (() => DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "hit_rate" }] } }, "bad-sim-distance-default", "simulation.distanceDefaults[0].bands"),
        ["distance last band bounded"] = (() => DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "hit_rate", Bands = [new() { UpTo = 15, Value = 1 }] }] } }, "bad-sim-distance-default", "simulation.distanceDefaults[0].bands[0].upTo"),
        ["distance band unbounded early"] = (() => DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "hit_rate", Bands = [new() { Value = 1 }, new() { Value = 2 }] }] } }, "bad-sim-distance-default", "simulation.distanceDefaults[0].bands[0].upTo"),
        ["distance bands out of order"] = (() => DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "hit_rate", Bands = [new() { UpTo = 30, Value = 1 }, new() { UpTo = 15, Value = 2 }, new() { Value = 3 }] }] } }, "bad-sim-distance-default", "simulation.distanceDefaults[0].bands[1].upTo"),
        ["distance value out of range"] = (() => DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "hit_rate", Bands = [new() { UpTo = 15, Value = 101 }, new() { Value = 3 }] }] } }, "bad-sim-distance-default", "simulation.distanceDefaults[0].bands[0].value"),
        ["while key own"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhileKey = "overwatch_active" }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].whileKey"),
        ["while armor on stacks"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { WhileArmorBelow = 0.15 }] } }, "bad-sim-trigger", "simulation.triggers[1].whileArmorBelow"),
        ["while armor share"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhileArmorBelow = 1.5 }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].whileArmorBelow"),
        ["every group without every"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Every = 0, EveryGroup = "g" }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].everyGroup"),
        ["every group of one"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Every = 90, EveryGroup = "g" }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].everyGroup"),
        ["every group of one talent"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Every = 90, EveryGroup = "g" }, Pack.Simulation.Triggers[0] with { Every = 90, EveryGroup = "g", On = "hit" }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].everyGroup"),
        ["every group mixed"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Every = 90, EveryGroup = "g" }, Pack.Simulation.Triggers[1] with { Every = 10, EveryGroup = "g" }] } }, "bad-sim-trigger", "simulation.triggers[0].everyGroup"),
        ["stat gate unknown stat"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhileStatAtLeast = new() { Stat = "luck", Value = 6 } }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].whileStatAtLeast"),
        ["stat gate value"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhileStatAtLeast = new() { Stat = "armor", Value = double.NaN } }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].whileStatAtLeast"),
        ["stat gate on stacks"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { WhileStatAtLeast = new() { Stat = "armor", Value = 6 } }] } }, "bad-sim-trigger", "simulation.triggers[1].whileStatAtLeast"),
        ["stat gate with another gate"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhileStatAtLeast = new() { Stat = "armor", Value = 6 } } with { WhileArmorBelow = 0.5 }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].whileStatAtLeast"),
        ["stat below unknown stat"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhileStatBelow = new() { Stat = "luck", Value = 6 } }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].whileStatBelow"),
        ["stat below on stacks"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { WhileStatBelow = new() { Stat = "armor", Value = 6 } }] } }, "bad-sim-trigger", "simulation.triggers[1].whileStatBelow"),
        ["stat below with at least"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhileStatBelow = new() { Stat = "armor", Value = 6 }, WhileStatAtLeast = new() { Stat = "armor", Value = 2 } }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].whileStatBelow"),
        ["duration stat with duration"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { DurationStat = "armor" }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].durationStat"),
        ["duration stat unknown"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Duration = 0, DurationStat = "luck" }, Pack.Simulation.Triggers[1]] } }, "bad-sim-trigger", "simulation.triggers[0].durationStat"),
        ["duration stat on holstered stacks"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { Duration = 0, DurationStat = "armor", GainWhileHolstered = 1, WeaponTags = ["weapon_type_rifle"] }] } }, "bad-sim-trigger", "simulation.triggers[1].durationStat"),
        ["duration stat and duration on stacks"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { DurationStat = "armor" }] } }, "bad-sim-trigger", "simulation.triggers[1].durationStat"),
        ["while key unknown"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [.. Pack.Simulation.Triggers, Gated with { WhileKey = "headshot_mode" }] } }, "bad-sim-trigger", "simulation.triggers[2].whileKey"),
        ["while full on a buff"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [.. Pack.Simulation.Triggers, Gated with { WhileKey = "overwatch_active" }] } }, "bad-sim-trigger", "simulation.triggers[2].whileKey"),
        ["while full without key"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [.. Pack.Simulation.Triggers, Gated with { WhileKey = "" }] } }, "bad-sim-trigger", "simulation.triggers[2].whileFull"),
        ["apply on hit event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", On = "kill", Duration = 7, ApplyOnHit = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["apply on hit kind"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { On = "hit", ApplyOnHit = true }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["holstered gain kind"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { GainWhileHolstered = 0.3, WeaponTags = ["weapon"] }] } }, "bad-sim-trigger", "simulation.triggers[0].gainWhileHolstered"),
        ["holstered gain tags"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { GainWhileHolstered = 0.3 }] } }, "bad-sim-trigger", "simulation.triggers[0].gainWhileHolstered"),
        ["talent damage talent"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = "missing", On = "status_applied", Total = "armor", Duration = 10, Period = 0.5 }] } }, "bad-sim-talent-damage", "simulation.talentDamage[0].talent"),
        ["talent damage event"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = "talent_killer", On = "teleport", Total = "armor", Duration = 10, Period = 0.5 }] } }, "bad-sim-talent-damage", "simulation.talentDamage[0].on"),
        ["talent damage period"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = "talent_killer", On = "status_applied", Total = "armor", Duration = 10, Period = 0.3 }] } }, "bad-sim-talent-damage", "simulation.talentDamage[0].period"),
        ["talent damage no stacks"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = "talent_killer", On = "hit", Total = "armor", Duration = 10, Period = 0.5, MaxStacks = 0 }] } }, "bad-sim-talent-damage", "simulation.talentDamage[0].maxStacks"),
        ["talent damage too many stacks"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = "talent_killer", On = "hit", Total = "armor", Duration = 10, Period = 0.5, MaxStacks = 101 }] } }, "bad-sim-talent-damage", "simulation.talentDamage[0].maxStacks"),
        ["talent damage total"] = (() => Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = "talent_killer", On = "status_applied", Total = "missing", Duration = 10, Period = 0.5 }] } }, "unknown-stat", "simulation.talentDamage[0].total"),
        ["cancel event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { CancelOn = "teleport" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["cancelFor without cancelOn"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { CancelFor = 5 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["negative cancelFor"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { CancelOn = "swapped", CancelFor = -1 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["bank without pool"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { Bank = "stacks" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["bank not a numeric input"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { Pool = "shared", PoolMax = 5, Bank = "overwatch_active" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["clear grant kind"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { ResetOn = "reload", ClearGrant = "heal", ClearAmount = 0.05 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["clear grant without a clear"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { ClearGrant = "shield_repair", ClearAmount = 0.03 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["clear grant on a buff"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { ResetOn = "reload", ClearGrant = "shield_repair", ClearAmount = 0.03 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["temporary armor without duration"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { ResetOn = "reload", ClearGrant = "temporary_armor", ClearAmount = 0.05 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["clear amount above 1"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { ConsumeOn = "headshot", ClearGrant = "shield_repair", ClearAmount = 2 }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["trigger key not a selector"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Key = "no_such_selector" }] } }, "unknown-selector", "simulation.triggers[0].key"),
        ["trigger integer range"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { Max = 9007199254740993 }] } }, "invalid-integer", "simulation.triggers[1].max"),
        ["phase value not a selector value"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [new() { Talent = "talent_killer", Key = "headshot_mode", Kind = "cycle", Phases = [new() { Until = 1, Value = "body" }, new() { Until = 2, Value = "torso" }] }] } },
            "unknown-selector-value", "simulation.triggers[0].phases[1].value"),
        ["count with no max"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count" }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count with max and atLeast"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, AtLeast = 2 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count on a condition with no atLeast"] = (() => CountRule(new() { Talent = "talent_killer", Key = "armed", Kind = "count" }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count on a condition with a max"] = (() => CountRule(new() { Talent = "talent_killer", Key = "armed", Kind = "count", AtLeast = 2, Max = 5 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count with an unknown event"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, On = "sneeze" }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count on target_death"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, On = "target_death" }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count above its input"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 6 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count on a choice"] = (() => CountRule(new() { Talent = "talent_killer", Key = "choice", Kind = "count", AtLeast = 2 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count sharing its key"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5 }, new() { Talent = "talent_killer", Key = "foes", Kind = "stacks", On = "hit", Max = 5, Duration = 5 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count twice for a talent"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5 }, new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count sharing its key with a reading"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5 }, new() { Talent = "talent_party", Key = "foes", Kind = "pellets", Max = 5 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["counts differing in range"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5 }, new() { Talent = "talent_party", Key = "foes", Kind = "count", Max = 5, Within = 10 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["counts differing in event"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5 }, new() { Talent = "talent_party", Key = "foes", Kind = "count", Max = 5, On = "reload_end" }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["counts differing in max"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5 }, new() { Talent = "talent_party", Key = "foes", Kind = "count", Max = 4 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["counts differing in atLeast"] = (() => CountRule(new() { Talent = "talent_killer", Key = "armed", Kind = "count", AtLeast = 2 }, new() { Talent = "talent_party", Key = "armed", Kind = "count", AtLeast = 3 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count of an unknown status"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, On = "second", Status = "sleepy" }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count of a status with no event"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, Status = "bleeding" }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["counts differing in status"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, On = "second", Status = "bleeding" }, new() { Talent = "talent_party", Key = "foes", Kind = "count", Max = 5, On = "second", Status = "burning" }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count on another talent's reading"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, On = "second", Status = "bleeding" }, new() { Talent = "talent_party", Key = "foes", Kind = "status", Status = "bleeding" }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["count on a reading of another status"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, On = "second", Status = "bleeding" }, new() { Talent = "talent_killer", Key = "foes", Kind = "status", Status = "burning" }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["also reset with no reset"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { AlsoResetOn = "kill" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["also reset the same event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { ResetOn = "kill", AlsoResetOn = "kill" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["also reset an unknown event"] = (() => Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { ResetOn = "kill", AlsoResetOn = "sneeze" }] } }, "bad-sim-trigger", "simulation.triggers[0]"),
        ["count with another field"] = (() => CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, Duration = 3 }), "bad-sim-trigger", "simulation.triggers[0]"),
        ["sim skill stock without an interval"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Stock = Pack.Simulation.Skills[0].Cooldown }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["sim skill interval without a stock"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { StockInterval = 1 }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["sim skill rate read"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { RateRead = "sometimes" }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["sim skill output"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Rate = "missing" }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["sim skill with no damage"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Rate = "", Impact = "" }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["sim skill rate without a window"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Window = "" }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["sim skill rate without a cycle"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Cooldown = "" }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["sim skill impact without a cooldown"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Rate = "", Window = "", Cooldown = "" }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["sim skill impact with a window and no rate"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Rate = "" }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["status damage status"] = (() => StatusDamage(new SimStatusDamageDefinition { Status = "shocked", Tick = "armor", Period = .5 }), "bad-sim-status-damage", "simulation.statusDamage[0].status"),
        ["status damage twice"] = (() => StatusDamage(new SimStatusDamageDefinition { Status = "burning", Tick = "armor", Period = .5 }, new SimStatusDamageDefinition { Status = "burning", Tick = "armor", Period = 1 }),
            "bad-sim-status-damage", "simulation.statusDamage[1].status"),
        ["status damage tick"] = (() => StatusDamage(new SimStatusDamageDefinition { Status = "bleeding", Tick = "missing", Period = .5 }), "unknown-stat", "simulation.statusDamage[0].tick"),
        ["status damage armor bonus"] = (() => StatusDamage(new SimStatusDamageDefinition { Status = "burning", Tick = "armor", Period = .5, ArmorBonus = "missing" }), "unknown-stat", "simulation.statusDamage[0].armorBonus"),
        ["status damage duration bonus"] = (() => StatusDamage(new SimStatusDamageDefinition { Status = "burning", Tick = "armor", Period = .5, DurationBonus = "missing" }), "unknown-stat", "simulation.statusDamage[0].durationBonus"),
        ["impact interval with no impacts"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { ImpactInterval = Pack.Simulation.Skills[0].Rate }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["impact interval output"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Impact = Pack.Simulation.Skills[0].Rate, Impacts = Pack.Simulation.Skills[0].Rate, ImpactInterval = "missing" }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["status rate with no window"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { StatusRate = Pack.Simulation.Skills[0].Rate }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["status rate on no burn"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { StatusRate = Pack.Simulation.Skills[0].Rate, StatusWindow = Pack.Simulation.Skills[0].Rate, Status = "shocked" }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["status armor bonus stat"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { StatusRate = Pack.Simulation.Skills[0].Rate, StatusWindow = Pack.Simulation.Skills[0].Rate, Status = "burning", StatusArmorBonus = "nope" }] } }, "unknown-stat", "simulation.skills[0].statusArmorBonus"),
        ["rate armor bonus stat"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { RateArmorBonus = "missing" }] } }, "unknown-stat", "simulation.skills[0].rateArmorBonus"),
        ["rate armor bonus with no rate"] = (() => Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Rate = "", Window = "", RateArmorBonus = "armor" }] } }, "bad-sim-skill", "simulation.skills[0]"),
        ["status damage period"] = (() => StatusDamage(new SimStatusDamageDefinition { Status = "burning", Tick = "armor", Period = 0 }), "bad-sim-status-damage", "simulation.statusDamage[0].period"),
        ["status damage period NaN"] = (() => StatusDamage(new SimStatusDamageDefinition { Status = "burning", Tick = "armor", Period = double.NaN }), "bad-sim-status-damage", "simulation.statusDamage[0].period"),
        // Presentation
        ["theme variant"] = (() => Pack with { Presentation = Pack.Presentation with { Theme = Pack.Presentation.Theme! with { Variant = "dim" } } }, "bad-theme-variant", "presentation.theme.variant"),
        ["theme color"] = (() => Pack with { Presentation = Pack.Presentation with { Theme = Pack.Presentation.Theme! with { Colors = Map("background", "black") } } }, "bad-color", "presentation.theme.colors.background"),
        ["color with trailing newline"] = (() => Pack with { Presentation = Pack.Presentation with { Theme = Pack.Presentation.Theme! with { Colors = Map("background", "#000000\n") } } }, "bad-color", "presentation.theme.colors.background"),
        ["theme color name"] = (() => Pack with { Presentation = Pack.Presentation with { Theme = Pack.Presentation.Theme! with { Colors = Map("typo", "#000000") } } }, "unknown-theme-color", "presentation.theme.colors.typo"),
        ["layout slot"] = (() => Layout(layout => layout with { SlotGroups = [layout.SlotGroups[0] with { Slots = ["hat"] }] }), "unknown-slot", "presentation.layout.slotGroups[0].slots[0]"),
        ["layout slot twice"] = (() => Layout(layout => layout with { SlotGroups = [layout.SlotGroups[0], layout.SlotGroups[1] with { Slots = ["primary_weapon"] }] }), "duplicate-layout-slot", "presentation.layout.slotGroups[1].slots[0]"),
        ["headline"] = (() => Layout(layout => layout with { Headline = [new() { Stat = "armor", SkillRates = true }] }), "invalid-layout-headline", "presentation.layout.headline[0]"),
        ["prototype colour"] = (() => Layout(layout => layout with { Prototype = new() { Name = "Prototype", Color = "purple" } }), "bad-color", "presentation.layout.prototype.color"),
        ["prototype name"] = (() => Layout(layout => layout with { Prototype = new() { Name = " ", Color = "#AD78F1" } }), "empty-name", "presentation.layout.prototype.name"),
        ["headline output"] = (() => Layout(layout => layout with { Headline = [new() { BuildOutput = "missing", Label = "X" }] }), "unknown-build-output", "presentation.layout.headline[0].buildOutput"),
        ["summary stat"] = (() => Layout(layout => layout with { Summary = [new() { Name = "S", Stats = ["missing"] }] }), "unknown-stat", "presentation.layout.summary[0].stats[0]"),
        ["default section"] = (() => Layout(layout => layout with { AssumptionSections = [new("Weapon", false), new("Talents", false)] }), "invalid-assumption-sections", "presentation.layout.assumptionSections"),
        ["selector section"] = (() => Pack with { Selectors = [Pack.Selectors[0] with { Section = "Nope" }, Pack.Selectors[1]] }, "unknown-assumption-section", "selectors.headshot_mode.section"),
        ["section without a layout"] = (() => Pack with { Selectors = [Pack.Selectors[0] with { Section = "Nope" }, Pack.Selectors[1]], Presentation = Pack.Presentation with { Layout = null } },
            "unknown-assumption-section", "selectors.headshot_mode.section"),
        ["input section"] = (() => Pack with { NumericContextInputs = [Pack.NumericContextInputs[0] with { Section = "Nope" }] }, "unknown-assumption-section", "numericInputs.stacks.section"),
        ["attribute category"] = (() => Pack with { Attributes = [Pack.Attributes[0] with { Category = "utility" }, Pack.Attributes[1]] }, "unknown-attribute-category", "attributes.weapon_damage_core.category"),
        ["category color"] = (() => Layout(layout => layout with { AttributeCategories = [new("offensive", "Offensive", "red"), layout.AttributeCategories[1]] }), "bad-color", "presentation.layout.attributeCategories[0].color"),
        ["artwork path"] = (() => Pack with { Presentation = Pack.Presentation with { ArtworkAssets = [Pack.Presentation.ArtworkAssets[0] with { Path = "assets/../secret" }] } }, "bad-artwork-path", "presentation.artwork.assets[0].path"),
        ["artwork hash"] = (() => Pack with { Presentation = Pack.Presentation with { ArtworkAssets = [Pack.Presentation.ArtworkAssets[0] with { SHA256 = "ABC" }] } }, "bad-artwork-checksum", "presentation.artwork.assets[0].sha256"),
        ["artwork source"] = (() => Pack with { Presentation = Pack.Presentation with { ArtworkAssets = [Pack.Presentation.ArtworkAssets[0] with { SourceID = "missing" }] } }, "unknown-artwork-source", "presentation.artwork.assets[0].sourceId"),
        ["icon asset"] = (() => Pack with { Presentation = Pack.Presentation with { Icons = Pack.Presentation.Icons.SetItem("slots", Map("mask", "missing")) } }, "unknown-artwork-asset", "presentation.icons.slots.mask"),
        ["icon owner"] = (() => Pack with { Presentation = Pack.Presentation with { Icons = Pack.Presentation.Icons.SetItem("slots", Map("hat", "icon_mask")) } }, "unknown-icon-owner", "presentation.icons.slots.hat"),
        ["icon group"] = (() => Pack with { Presentation = Pack.Presentation with { Icons = Pack.Presentation.Icons.SetItem("weapons", Map("mask", "icon_mask")) } }, "unknown-icon-group", "presentation.icons.weapons"),
        ["item art"] = (() => Pack with { Presentation = Pack.Presentation with { ItemArt = Pack.Presentation.ItemArt.SetItem("rifle_a", new("missing", "")) } }, "unknown-artwork-asset", "presentation.itemArt.rifle_a.image"),
        // Share codes
        ["legacy slot"] = (() => Pack with { LegacyShareOrder = Pack.LegacyShareOrder with { Slots = ["hat"] } }, "unknown-slot", "shareCodes.legacyOrder.slots[0]"),
    };

    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    [Fact]
    public void ADisruptedControlStatusIsAccepted()
    {
        // ADR 0035: disrupted is a fight status, and a control skill may put it on.
        var pack = Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Status = "disrupted", ControlStatus = true }] } };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, diagnostic => diagnostic.Path == "simulation.skills[0].controlStatus");
        Assert.Contains("disrupted", GamePack.FightStatuses);
    }

    [Fact]
    public void TheTestPackIsValidAndCompilesAllyEffects()
    {
        var result = PackValidator.Validate(Pack);
        Assert.Empty(result.Diagnostics);
        var compiled = Assert.IsType<CompiledPackExpressions>(result.Compiled);
        Assert.Contains("talents.talent_party.allyEffects.party_boost.modifiers[0].value", compiled.AllyEffectExpressions.Keys);
        Assert.Contains("items.mask_a.modifiers[0].requires", PackValidator.Validate(Gate(ImmutableDictionary<string, string>.Empty)).Diagnostics.Select(diagnostic => diagnostic.Path));
    }

    [Theory]
    [InlineData("second", 7, 35, "")]
    [InlineData("", 0, 5, "Only a status rule with an event takes a count, a duration or an interval")]
    [InlineData("second", 7, -1, "The trigger interval can't be negative")]
    public void StatusRulesTakeAnIntervalOnlyWithAnEvent(string on, double duration, double every, string message)
    {
        // Dragon's Glare's draft shape (R36) applies on whole seconds at most every 35 s.
        var pack = Pack with
        {
            Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", On = on, Duration = duration, Every = every }] }
        };
        var errors = PackValidator.Validate(pack).Diagnostics.Where(diagnostic => diagnostic.Code == "bad-sim-trigger").Select(diagnostic => diagnostic.Message);
        if (message.Length == 0) { Assert.Empty(errors); }
        else { Assert.Equal([message], errors); }
    }

    // Ardent's shape (R39): a burn on hit while the stacks meter is full.
    private static SimTriggerDefinition Gated => new()
    { Talent = "talent_holster", Key = "headshot_mode", On = "hit", Kind = "status", Status = "burning", Duration = 7, ApplyOnHit = true, WhileKey = "stacks", WhileFull = true };

    [Fact]
    public void GatedStatusesAndMagazineCapsValidateAndRoundTrip()
    {
        var pack = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0], Pack.Simulation.Triggers[1] with { MaxMagazine = 0.5 }, Gated] } };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        var triggers = result.Compiled!.Pack.Simulation.Triggers;
        Assert.Equal(0.5, triggers[1].MaxMagazine);
        Assert.Equal(("stacks", true), (triggers[2].WhileKey, triggers[2].WhileFull));
        // A buff key gates without whileFull.
        Assert.Empty(PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { Triggers = [.. Pack.Simulation.Triggers, Gated with { WhileKey = "overwatch_active", WhileFull = false }] } }).Diagnostics);
        var written = System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span);
        Assert.DoesNotContain("maxMagazine", written, StringComparison.Ordinal);
        Assert.DoesNotContain("whileKey", written, StringComparison.Ordinal);
    }

    // ADR 0047's observer of one skill's own status (Ortiz: Exuro's Heatstroke).
    private static GamePack WithFromSkill(Func<SimTriggerDefinition, SimTriggerDefinition> change) => Pack with
    {
        Selectors = [.. Pack.Selectors, new() { ID = "skill_burning", Name = "Skill burning", Values = ["true"], Section = "Talents", Description = "The skill's burn" }],
        Simulation = Pack.Simulation with
        {
            Skills = [Pack.Simulation.Skills[0] with { Status = "burning" }, .. Pack.Simulation.Skills[1..]],
            Triggers = [.. Pack.Simulation.Triggers, change(new() { Talent = "talent_killer", Key = "skill_burning", Kind = "status", Status = "burning", FromSkill = Pack.Simulation.Skills[0].Skill })]
        }
    };

    [Fact]
    public void FromSkillObserversValidateAndRoundTrip()
    {
        var result = PackValidator.Load(PackWriter.Write(WithFromSkill(rule => rule)));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(Pack.Simulation.Skills[0].Skill, result.Compiled!.Pack.Simulation.Triggers[2].FromSkill);
        Assert.DoesNotContain("fromSkill", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        // An observer of burning or bleeding, of a skill whose row applies it; no event, and no other kind of rule.
        foreach (var bad in new Func<SimTriggerDefinition, SimTriggerDefinition>[]
        {
            rule => rule with { Status = "any" }, rule => rule with { FromSkill = "skill_nope" }, rule => rule with { On = "hit", Duration = 5 },
            rule => rule with { Status = "bleeding" }, rule => rule with { Status = "shocked" },
            rule => rule with { Kind = "buff", Status = "", Duration = 5, On = "kill" }
        })
        { Assert.Contains(PackValidator.Validate(WithFromSkill(bad)).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2]"); }
    }

    // ADR 0047's chain from one skill's own burn (Chain Combustion).
    private static GamePack WithChain(Func<SimSpreadDefinition, SimSpreadDefinition> change) => Pack with
    {
        Simulation = Pack.Simulation with
        {
            Skills = [Pack.Simulation.Skills[0] with { Status = "burning", StatusRate = Pack.Simulation.Skills[0].Rate, StatusWindow = Pack.Simulation.Skills[0].Rate },
                .. Pack.Simulation.Skills[1..]],
            StatusDamage = [.. Pack.Simulation.StatusDamage.Where(row => row.Status != "burning"), new() { Status = "burning", Tick = Pack.Stats[0].ID, Period = 0.5 }],
            Spreads = [change(new() { Talent = "talent_killer", WithinStat = Pack.Stats[0].ID, FromSkill = Pack.Simulation.Skills[0].Skill, Repeat = 0.5 })]
        }
    };

    [Fact]
    public void ChainsFromASkillValidateAndRoundTrip()
    {
        var result = PackValidator.Load(PackWriter.Write(WithChain(spread => spread)));
        Assert.Empty(result.Diagnostics);
        var read = result.Compiled!.Pack.Simulation.Spreads.Single();
        Assert.Equal((Pack.Stats[0].ID, Pack.Simulation.Skills[0].Skill, 0.5, 0.0), (read.WithinStat, read.FromSkill, read.Repeat, read.Within));
        Assert.Empty(PackValidator.Validate(WithChain(spread => spread with { WithinStat = "", Within = 10 })).Diagnostics);
        foreach (var (bad, field) in new (Func<SimSpreadDefinition, SimSpreadDefinition>, string)[]
        {
            (spread => spread with { FromSkill = "" }, "fromSkill"), (spread => spread with { FromSkill = "skill_nope" }, "fromSkill"), (spread => spread with { Repeat = 0 }, "repeat"),
            (spread => spread with { Repeat = 61 }, "repeat"), (spread => spread with { SkillStatuses = true }, "fromSkill"), (spread => spread with { Every = 5 }, "fromSkill"),
            (spread => spread with { Within = 10 }, "within"), (spread => spread with { WithinStat = "nope" }, "withinStat"), (spread => spread with { WithinStat = "", Within = 0 }, "within")
        })
        { Assert.Contains(PackValidator.Validate(WithChain(bad)).Diagnostics, d => d.Code == "bad-sim-spread" && d.Path == "simulation.spreads[0]." + field); }
        // The chain reads the skill's own status rate, and its copies tick by the status's row.
        var carried = WithChain(spread => spread);
        Assert.Contains(PackValidator.Validate(carried with { Simulation = carried.Simulation with { Skills = [carried.Simulation.Skills[0] with { StatusRate = "", StatusWindow = "" }, .. carried.Simulation.Skills[1..]] } }).Diagnostics,
            d => d.Code == "bad-sim-spread" && d.Path == "simulation.spreads[0].fromSkill");
        Assert.Contains(PackValidator.Validate(carried with { Simulation = carried.Simulation with { StatusDamage = [] } }).Diagnostics,
            d => d.Code == "bad-sim-spread" && d.Path == "simulation.spreads[0].fromSkill");
    }

    [Fact]
    public void NoRuleHoldsFullArmor()
    {
        // ADR 0050: fights set full armor from the player's armor, so no rule's key, bank or requires, and no pool's or count's key, holds it.
        SelectorDefinition full = new() { ID = "full_armor", Name = "At full armor", Values = ["true"] };
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "overwatch_active", On = "kill", Kind = "buff", Duration = 5 };
        IEnumerable<CharacterPlanner.Core.Diagnostics.PackDiagnostic> Rule(SimTriggerDefinition row) => PackValidator.Validate(Pack with
        {
            Selectors = [.. Pack.Selectors, full],
            Simulation = Pack.Simulation with { Triggers = [row] }
        }).Diagnostics;
        Assert.DoesNotContain(Rule(rule), d => d.Path.StartsWith("simulation.triggers[0]", StringComparison.Ordinal));
        Assert.Contains(Rule(rule with { Key = "full_armor" }), d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(Rule(rule with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("full_armor", "true") }),
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.full_armor");
        var pool = WithPool(row => row with { Key = "full_armor" });
        Assert.Contains(PackValidator.Validate(pool with { Selectors = [.. pool.Selectors, full] }).Diagnostics, d => d.Code == "bad-sim-pool" && d.Path == "simulation.pools[0].key");
        var count = WithCoverStacks(row => row with { OpenKey = "full_armor" });
        Assert.Contains(PackValidator.Validate(count with { Selectors = [.. count.Selectors, full] }).Diagnostics, d => d.Code == "bad-sim-cover-stacks" && d.Path == "simulation.coverStacks[0].openKey");
    }

    [Fact]
    public void ArmorPassesValidateAndRoundTrip()
    {
        // ADR 0050: a known talent's own true-only key, passed every so many seconds; nothing else may hold the key.
        SelectorDefinition passed = new() { ID = "passed", Name = "Passed", Values = ["true"] };
        GamePack With(SimArmorPass row) => Pack with
        {
            Selectors = [.. Pack.Selectors, passed, new() { ID = "full_armor", Name = "At full armor", Values = ["true"] }],
            Simulation = Pack.Simulation with { ArmorPasses = [row] }
        };
        var row = new SimArmorPass { Talent = "talent_killer", Key = "passed", Every = 0.5 };
        var result = PackValidator.Load(PackWriter.Write(With(row)));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(row, Assert.Single(result.Compiled!.Pack.Simulation.ArmorPasses));
        Assert.DoesNotContain("armorPasses", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimArmorPass, string)[]
        {
            (row with { Talent = "nope" }, "talent"), (row with { Key = "nope" }, "key"), (row with { Key = "full_armor" }, "key"),
            (row with { Every = 0 }, "every"), (row with { Every = 61 }, "every"), (row with { Every = double.NaN }, "every")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics,
                d => d.Code == "bad-sim-armor-pass" && d.Path == "simulation.armorPasses[0]." + field);
        }
        // Two rows for one talent, and a rule holding the key or gated on it, are refused.
        var two = With(row);
        Assert.Contains(PackValidator.Validate(two with { Simulation = two.Simulation with { ArmorPasses = [row, row with { Key = "passed_too" }] }, Selectors = [.. two.Selectors, passed with { ID = "passed_too" }] }).Diagnostics,
            d => d.Code == "bad-sim-armor-pass" && d.Path == "simulation.armorPasses[1].talent");
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "passed", On = "kill", Kind = "buff", Duration = 5 };
        Assert.Contains(PackValidator.Validate(two with { Simulation = two.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(PackValidator.Validate(two with { Simulation = two.Simulation with { Triggers = [rule with { Key = "overwatch_active", RequiresContext = ImmutableDictionary<string, string>.Empty.Add("passed", "true") }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.passed");
        // Nor may a pool or a cover count hold it, and the passes need the full_armor selector.
        var pool = WithPool(entry => entry with { Key = "passed" });
        Assert.Contains(PackValidator.Validate(pool with { Selectors = [.. pool.Selectors, passed], Simulation = pool.Simulation with { ArmorPasses = [row] } }).Diagnostics,
            d => d.Code == "bad-sim-pool" && d.Path == "simulation.pools[0].key");
        var count = WithCoverStacks(entry => entry with { OpenKey = "passed" });
        Assert.Contains(PackValidator.Validate(count with { Selectors = [.. count.Selectors, passed], Simulation = count.Simulation with { ArmorPasses = [row] } }).Diagnostics,
            d => d.Code == "bad-sim-cover-stacks" && d.Path == "simulation.coverStacks[0].openKey");
        Assert.Contains(PackValidator.Validate(With(row) with { Selectors = [.. Pack.Selectors, passed] }).Diagnostics, d => d.Code == "bad-sim-armor-pass" && d.Path == "simulation.armorPasses");
    }

    [Fact]
    public void TargetCountsValidateAndRoundTrip()
    {
        // ADR 0051: a known talent's own numeric keys, from 0 in whole numbers up to at least the cap, recounted every so many seconds within a
        // radius; nothing else may hold the keys.
        NumericContextInputDefinition Input(string id, double max = 8, double step = 1) => new() { ID = id, Name = id, Min = 0, Max = max, Step = step, Default = 0 };
        GamePack With(SimTargetCount row) => Pack with
        {
            NumericContextInputs = [.. Pack.NumericContextInputs, Input("targets"), Input("decoy_targets"), Input("short", max: 4), Input("halves", step: 0.5), Input("thirds", step: 0.4)],
            Simulation = Pack.Simulation with { TargetCounts = [row] }
        };
        var row = new SimTargetCount { Talent = "talent_killer", Key = "targets", DecoyKey = "decoy_targets", Every = 1, Max = 8, Radius = 100 };
        foreach (var good in new[] { row, row with { DecoyKey = "" }, row with { Key = "halves" } })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            Assert.Equal(good, Assert.Single(result.Compiled!.Pack.Simulation.TargetCounts));
        }
        Assert.DoesNotContain("targetCounts", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimTargetCount, string)[]
        {
            (row with { Talent = "nope" }, "talent"), (row with { Key = "nope" }, "key"), (row with { Key = "short" }, "key"), (row with { Key = "thirds" }, "key"),
            (row with { DecoyKey = "targets" }, "decoyKey"), (row with { DecoyKey = "nope" }, "decoyKey"),
            (row with { Every = 0 }, "every"), (row with { Every = 61 }, "every"), (row with { Every = double.NaN }, "every"),
            (row with { Max = 0 }, "max"), (row with { Max = 101 }, "max"), (row with { Radius = 0 }, "radius"), (row with { Radius = 1001 }, "radius"),
            (row with { Radius = double.PositiveInfinity }, "radius")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics,
                d => d.Code == "bad-sim-target-count" && d.Path == "simulation.targetCounts[0]." + field);
        }
        // Two rows for one talent, a rule holding or banking on a key, and a cover count on one, are refused.
        var two = With(row);
        Assert.Contains(PackValidator.Validate(two with { Simulation = two.Simulation with { TargetCounts = [row, row with { Key = "short", DecoyKey = "", Max = 4 }] } }).Diagnostics,
            d => d.Code == "bad-sim-target-count" && d.Path == "simulation.targetCounts[1].talent");
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "targets", On = "kill", Kind = "stacks", Duration = 5, Max = 8 };
        Assert.Contains(PackValidator.Validate(two with { Simulation = two.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(PackValidator.Validate(two with { Simulation = two.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-target-count" && d.Path == "simulation.targetCounts[0].key");
        // Nor may a distance default set one.
        Assert.Contains(PackValidator.Validate(two with { Simulation = two.Simulation with { DistanceDefaults = [new() { Input = "targets", Bands = [new() { Value = 1 }] }] } }).Diagnostics,
            d => d.Code == "bad-sim-distance-default" && d.Path == "simulation.distanceDefaults[0].input");
        Assert.Contains(PackValidator.Validate(two with { Simulation = two.Simulation with { Triggers = [rule with { Key = "short", Max = 4, Pool = "shared", PoolMax = 5, Bank = "decoy_targets" }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].bank");
        var count = WithCoverStacks(entry => entry with { Key = "targets" });
        Assert.Contains(PackValidator.Validate(count with { NumericContextInputs = [.. count.NumericContextInputs, Input("targets"), Input("decoy_targets")], Simulation = count.Simulation with { TargetCounts = [row] } }).Diagnostics,
            d => d.Code == "bad-sim-cover-stacks" && d.Path == "simulation.coverStacks[0].key");
    }

    [Fact]
    public void SkillStacksValidateAndRoundTrip()
    {
        // ADR 0054: a known talent's count for a known skill slot, one row a slot within a talent, its key a numeric input from 0 in whole
        // numbers up to at least the cap that nothing else drives; talents may share a key for the same slot (Kinetic Momentum and its Perfect).
        NumericContextInputDefinition Input(string id, double max = 18, double step = 1) => new() { ID = id, Name = id, Min = 0, Max = max, Step = step, Default = 0 };
        GamePack With(params SimSkillStacks[] rows) => Pack with
        {
            ActiveSkillSlots = [.. Pack.ActiveSkillSlots, new() { ID = "skill_2", Name = "Skill 2", Choices = ["turret"] }],
            NumericContextInputs = [.. Pack.NumericContextInputs, Input("stacks_1"), Input("stacks_2"), Input("short", max: 10), Input("thirds", step: 0.4)],
            Simulation = Pack.Simulation with { SkillStacks = [.. rows] }
        };
        var row = new SimSkillStacks { Talent = "talent_killer", Key = "stacks_1", Slot = "skill_1", Every = 1, Max = 15 };
        var other = row with { Key = "stacks_2", Slot = "skill_2" };
        var perfect = row with { Talent = "talent_holster", Max = 18 };
        foreach (var good in new[] { new[] { row }, [row, other], [row, other, perfect, other with { Talent = "talent_holster", Max = 18 }] })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            Assert.Equal(good, result.Compiled!.Pack.Simulation.SkillStacks);
        }
        Assert.DoesNotContain("skillStacks", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimSkillStacks, string)[]
        {
            (row with { Talent = "nope" }, "talent"), (row with { Slot = "nope" }, "slot"), (row with { Slot = "primary_weapon" }, "slot"),
            (row with { Key = "nope" }, "key"), (row with { Key = "short" }, "key"), (row with { Key = "thirds" }, "key"),
            (row with { Every = 0 }, "every"), (row with { Every = 0.05 }, "every"), (row with { Every = 61 }, "every"), (row with { Every = double.NaN }, "every"),
            (row with { Max = 0 }, "max"), (row with { Max = 1001 }, "max")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics,
                d => d.Code == "bad-sim-skill-stacks" && d.Path == "simulation.skillStacks[0]." + field);
        }
        // Within a talent: two rows for a slot, or one key for two slots, are refused; across talents a shared key counts one slot.
        Assert.Contains(PackValidator.Validate(With(row, row with { Key = "stacks_2" })).Diagnostics,
            d => d.Code == "bad-sim-skill-stacks" && d.Path == "simulation.skillStacks[1].slot");
        Assert.Contains(PackValidator.Validate(With(row, other with { Key = "stacks_1" })).Diagnostics,
            d => d.Code == "bad-sim-skill-stacks" && d.Path == "simulation.skillStacks[1].key");
        Assert.Contains(PackValidator.Validate(With(row, perfect with { Slot = "skill_2" })).Diagnostics,
            d => d.Code == "bad-sim-skill-stacks" && d.Path == "simulation.skillStacks[1].key");
        // A rule may not hold, bank on or be gated on the key, nor a distance default set it, nor a cover count or target count use it.
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "stacks_1", On = "kill", Kind = "stacks", Duration = 5, Max = 15 };
        var one = With(row);
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-skill-stacks" && d.Path == "simulation.skillStacks[0].key");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule with { Key = "short", Max = 10, Pool = "shared", PoolMax = 5, Bank = "stacks_1" }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].bank");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule with { Key = "short", Max = 10, RequiresContext = ImmutableDictionary<string, string>.Empty.Add("stacks_1", "3") }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.stacks_1");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { DistanceDefaults = [new() { Input = "stacks_1", Bands = [new() { Value = 1 }] }] } }).Diagnostics,
            d => d.Code == "bad-sim-distance-default" && d.Path == "simulation.distanceDefaults[0].input");
        var count = WithCoverStacks(entry => entry with { Key = "stacks_1" });
        Assert.Contains(PackValidator.Validate(count with { NumericContextInputs = [.. count.NumericContextInputs, Input("stacks_1")], Simulation = count.Simulation with { SkillStacks = [row] } }).Diagnostics,
            d => d.Code == "bad-sim-cover-stacks" && d.Path == "simulation.coverStacks[0].key");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { TargetCounts = [new() { Talent = "talent_holster", Key = "stacks_1", Every = 1, Max = 8, Radius = 100 }] } }).Diagnostics,
            d => d.Code == "bad-sim-skill-stacks" && d.Path == "simulation.skillStacks[0].key");
    }

    [Fact]
    public void BonusArmorStacksValidateAndRoundTrip()
    {
        // ADR 0059: a known talent's count, one row a talent, its key a numeric input from 0 in whole numbers up to at least the cap that
        // nothing else drives; talents may share a key (Intimidate and its Perfect).
        NumericContextInputDefinition Input(string id, double max = 10, double step = 1) => new() { ID = id, Name = id, Min = 0, Max = max, Step = step, Default = 0 };
        GamePack With(params SimBonusArmorStacks[] rows) => Pack with
        {
            NumericContextInputs = [.. Pack.NumericContextInputs, Input("stacks_1"), Input("stacks_2"), Input("short", max: 5), Input("thirds", step: 0.4)],
            Simulation = Pack.Simulation with { BonusArmorStacks = [.. rows] }
        };
        var row = new SimBonusArmorStacks { Talent = "talent_killer", Key = "stacks_1", Every = 0.3, Max = 9 };
        var perfect = row with { Talent = "talent_holster", Max = 10 };
        foreach (var good in new[] { new[] { row }, [row, perfect], [row, perfect with { Key = "stacks_2" }] })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            Assert.Equal(good, result.Compiled!.Pack.Simulation.BonusArmorStacks);
        }
        Assert.DoesNotContain("bonusArmorStacks", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimBonusArmorStacks, string)[]
        {
            (row with { Talent = "nope" }, "talent"),
            (row with { Key = "nope" }, "key"), (row with { Key = "short" }, "key"), (row with { Key = "thirds" }, "key"),
            (row with { Every = 0 }, "every"), (row with { Every = 0.05 }, "every"), (row with { Every = 61 }, "every"), (row with { Every = double.NaN }, "every"),
            (row with { Max = 0 }, "max"), (row with { Max = 1001 }, "max")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics,
                d => d.Code == "bad-sim-bonus-armor-stacks" && d.Path == "simulation.bonusArmorStacks[0]." + field);
        }
        // Two rows of a talent are refused.
        Assert.Contains(PackValidator.Validate(With(row, row with { Key = "stacks_2" })).Diagnostics,
            d => d.Code == "bad-sim-bonus-armor-stacks" && d.Path == "simulation.bonusArmorStacks[1].talent");
        // A rule may not hold, bank on or be gated on the key, nor a distance default set it, nor a slot count use it.
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "stacks_1", On = "kill", Kind = "stacks", Duration = 5, Max = 9 };
        var one = With(row);
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-bonus-armor-stacks" && d.Path == "simulation.bonusArmorStacks[0].key");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule with { Key = "short", Max = 5, Pool = "shared", PoolMax = 5, Bank = "stacks_1" }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].bank");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule with { Key = "short", Max = 5, RequiresContext = ImmutableDictionary<string, string>.Empty.Add("stacks_1", "3") }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.stacks_1");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { DistanceDefaults = [new() { Input = "stacks_1", Bands = [new() { Value = 1 }] }] } }).Diagnostics,
            d => d.Code == "bad-sim-distance-default" && d.Path == "simulation.distanceDefaults[0].input");
        var slotted = one with { Simulation = one.Simulation with { SkillStacks = [new() { Talent = "talent_holster", Key = "stacks_1", Slot = "skill_1", Every = 1, Max = 9 }] } };
        Assert.Contains(PackValidator.Validate(slotted).Diagnostics, d => d.Code == "bad-sim-skill-stacks" && d.Path == "simulation.skillStacks[0].key");
        Assert.Contains(PackValidator.Validate(slotted).Diagnostics, d => d.Code == "bad-sim-bonus-armor-stacks" && d.Path == "simulation.bonusArmorStacks[0].key");
    }

    [Fact]
    public void RepairStacksValidateAndRoundTrip()
    {
        // ADR 0059: a known talent's count, one row a talent, each its own key, a numeric input from 0 in whole numbers up to at least the
        // cap that nothing else drives; a start up to the cap.
        NumericContextInputDefinition Input(string id, double max = 5, double step = 1) => new() { ID = id, Name = id, Min = 0, Max = max, Step = step, Default = 0 };
        GamePack With(params SimRepairStacks[] rows) => Pack with
        {
            NumericContextInputs = [.. Pack.NumericContextInputs, Input("stacks_1"), Input("stacks_2"), Input("short", max: 3), Input("thirds", step: 0.4)],
            Simulation = Pack.Simulation with { RepairStacks = [.. rows] }
        };
        var row = new SimRepairStacks { Talent = "talent_killer", Key = "stacks_1", Start = 5, Every = 5, Max = 5 };
        foreach (var good in new[] { new[] { row }, [row with { Start = 0 }, row with { Talent = "talent_holster", Key = "stacks_2" }] })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            Assert.Equal(good, result.Compiled!.Pack.Simulation.RepairStacks);
        }
        Assert.DoesNotContain("repairStacks", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimRepairStacks, string)[]
        {
            (row with { Talent = "nope" }, "talent"),
            (row with { Key = "nope" }, "key"), (row with { Key = "short" }, "key"), (row with { Key = "thirds" }, "key"),
            (row with { Start = -1 }, "start"), (row with { Start = 6 }, "start"),
            (row with { Every = 0.05 }, "every"), (row with { Every = 61 }, "every"), (row with { Every = double.NaN }, "every"),
            (row with { Max = 0 }, "max"), (row with { Max = 1001, Start = 0 }, "max")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics,
                d => d.Code == "bad-sim-repair-stacks" && d.Path == "simulation.repairStacks[0]." + field);
        }
        // Two rows of a talent, or two rows on a key, are refused.
        Assert.Contains(PackValidator.Validate(With(row, row with { Key = "stacks_2" })).Diagnostics,
            d => d.Code == "bad-sim-repair-stacks" && d.Path == "simulation.repairStacks[1].talent");
        Assert.Contains(PackValidator.Validate(With(row, row with { Talent = "talent_holster" })).Diagnostics,
            d => d.Code == "bad-sim-repair-stacks" && d.Path == "simulation.repairStacks[1].key");
        // A rule may not hold, bank on or be gated on the key, nor a distance default set it, nor a bonus armor count use it.
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "stacks_1", On = "kill", Kind = "stacks", Duration = 5, Max = 5 };
        var one = With(row);
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-repair-stacks" && d.Path == "simulation.repairStacks[0].key");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule with { Key = "short", Max = 3, Pool = "shared", PoolMax = 3, Bank = "stacks_1" }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].bank");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule with { Key = "short", Max = 3, RequiresContext = ImmutableDictionary<string, string>.Empty.Add("stacks_1", "3") }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.stacks_1");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { DistanceDefaults = [new() { Input = "stacks_1", Bands = [new() { Value = 1 }] }] } }).Diagnostics,
            d => d.Code == "bad-sim-distance-default" && d.Path == "simulation.distanceDefaults[0].input");
        var armored = one with { Simulation = one.Simulation with { BonusArmorStacks = [new() { Talent = "talent_holster", Key = "stacks_1", Every = 1, Max = 5 }] } };
        Assert.Contains(PackValidator.Validate(armored).Diagnostics, d => d.Code == "bad-sim-bonus-armor-stacks" && d.Path == "simulation.bonusArmorStacks[0].key");
        Assert.Contains(PackValidator.Validate(armored).Diagnostics, d => d.Code == "bad-sim-repair-stacks" && d.Path == "simulation.repairStacks[0].key");
    }

    [Fact]
    public void SwapStacksValidateAndRoundTrip()
    {
        // ADR 0059: a known talent's count, one row a talent, each its own key, a numeric input from 0 in whole numbers up to at least the
        // cap that nothing else drives; a bonus from 0.1 up to 600 seconds.
        NumericContextInputDefinition Input(string id, double max = 10, double step = 1) => new() { ID = id, Name = id, Min = 0, Max = max, Step = step, Default = 0 };
        GamePack With(params SimSwapStacks[] rows) => Pack with
        {
            NumericContextInputs = [.. Pack.NumericContextInputs, Input("stacks_1"), Input("stacks_2"), Input("short", max: 5), Input("thirds", step: 0.4)],
            Simulation = Pack.Simulation with { SwapStacks = [.. rows] }
        };
        var row = new SimSwapStacks { Talent = "talent_killer", Key = "stacks_1", Max = 10, Duration = 10 };
        foreach (var good in new[] { new[] { row }, [row with { Duration = 0.1 }, row with { Talent = "talent_holster", Key = "stacks_2", Duration = 600 }] })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            Assert.Equal(good, result.Compiled!.Pack.Simulation.SwapStacks);
        }
        Assert.DoesNotContain("swapStacks", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimSwapStacks, string)[]
        {
            (row with { Talent = "nope" }, "talent"),
            (row with { Key = "nope" }, "key"), (row with { Key = "short" }, "key"), (row with { Key = "thirds" }, "key"),
            (row with { Max = 0 }, "max"), (row with { Max = 1001 }, "max"),
            (row with { Duration = 0.05 }, "duration"), (row with { Duration = 601 }, "duration"), (row with { Duration = double.NaN }, "duration")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics,
                d => d.Code == "bad-sim-swap-stacks" && d.Path == "simulation.swapStacks[0]." + field);
        }
        // Two rows of a talent, or two rows on a key, are refused.
        Assert.Contains(PackValidator.Validate(With(row, row with { Key = "stacks_2" })).Diagnostics,
            d => d.Code == "bad-sim-swap-stacks" && d.Path == "simulation.swapStacks[1].talent");
        Assert.Contains(PackValidator.Validate(With(row, row with { Talent = "talent_holster" })).Diagnostics,
            d => d.Code == "bad-sim-swap-stacks" && d.Path == "simulation.swapStacks[1].key");
        // A rule may not hold, bank on or be gated on the key, nor a distance default set it, nor a repairing count use it.
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "stacks_1", On = "kill", Kind = "stacks", Duration = 5, Max = 10 };
        var one = With(row);
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-swap-stacks" && d.Path == "simulation.swapStacks[0].key");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule with { Key = "short", Max = 5, Pool = "shared", PoolMax = 5, Bank = "stacks_1" }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].bank");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule with { Key = "short", Max = 5, RequiresContext = ImmutableDictionary<string, string>.Empty.Add("stacks_1", "3") }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.stacks_1");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { DistanceDefaults = [new() { Input = "stacks_1", Bands = [new() { Value = 1 }] }] } }).Diagnostics,
            d => d.Code == "bad-sim-distance-default" && d.Path == "simulation.distanceDefaults[0].input");
        var repaired = one with { Simulation = one.Simulation with { RepairStacks = [new() { Talent = "talent_holster", Key = "stacks_1", Start = 5, Every = 5, Max = 5 }] } };
        Assert.Contains(PackValidator.Validate(repaired).Diagnostics, d => d.Code == "bad-sim-repair-stacks" && d.Path == "simulation.repairStacks[0].key");
        Assert.Contains(PackValidator.Validate(repaired).Diagnostics, d => d.Code == "bad-sim-swap-stacks" && d.Path == "simulation.swapStacks[0].key");
    }

    [Fact]
    public void SwapCyclesValidateAndRoundTrip()
    {
        // ADR 0060: a known talent's cycle, one row a talent, each its own key, a selector nothing else drives; 2 to 10 of its values, each
        // once (one left out is never stepped to); 1 to 3 weapon slots, each once; a step from 0.1 up to 600 seconds; a refill on one of the
        // values, or none.
        string[] eleven = [.. Enumerable.Range(0, 11).Select(n => $"v{n}")];
        GamePack With(params SimSwapCycle[] rows) => Pack with
        {
            Selectors = [.. Pack.Selectors, new() { ID = "group", Name = "Group", Values = ["handling", "offense", "spare", .. eleven] },
                new() { ID = "group_2", Name = "Group 2", Values = ["handling", "offense"] }],
            NumericContextInputs = [.. Pack.NumericContextInputs, new() { ID = "count", Name = "Count", Min = 0, Max = 10, Step = 1, Default = 0 }],
            Simulation = Pack.Simulation with { SwapCycles = [.. rows] }
        };
        var row = new SimSwapCycle { Talent = "talent_holster", Key = "group", Values = ["offense", "handling"], Slots = ["primary_weapon", "secondary_weapon"], Duration = 12, Refill = "handling" };
        foreach (var good in new[] { new[] { row }, [row with { Refill = "", Duration = 0.1, Slots = ["secondary_weapon"] },
            row with { Talent = "talent_killer", Key = "group_2", Values = ["handling", "offense"], Duration = 600 }] })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            var read = result.Compiled!.Pack.Simulation.SwapCycles;
            Assert.Equal(good.Length, read.Length);
            for (var i = 0; i < good.Length; i++)
            {
                Assert.Equal((good[i].Talent, good[i].Key, good[i].Duration, good[i].Refill), (read[i].Talent, read[i].Key, read[i].Duration, read[i].Refill));
                Assert.Equal(good[i].Values, read[i].Values);
                Assert.Equal(good[i].Slots, read[i].Slots);
            }
        }
        Assert.DoesNotContain("swapCycles", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimSwapCycle, string)[]
        {
            (row with { Talent = "nope" }, "talent"),
            (row with { Key = "nope" }, "key"), (row with { Key = "count" }, "key"),
            (row with { Values = ["offense"] }, "values"), (row with { Values = ["offense", "offense"] }, "values"),
            (row with { Values = ["offense", "nope"], Refill = "" }, "values"), (row with { Values = [.. eleven], Refill = "" }, "values"),
            (row with { Slots = [] }, "slots"), (row with { Slots = ["mask"] }, "slots"), (row with { Slots = ["primary_weapon", "primary_weapon"] }, "slots"),
            (row with { Duration = 0.05 }, "duration"), (row with { Duration = 601 }, "duration"), (row with { Duration = double.NaN }, "duration"),
            (row with { Refill = "spare" }, "refill")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics,
                d => d.Code == "bad-sim-swap-cycle" && d.Path == "simulation.swapCycles[0]." + field);
        }
        // Two rows of a talent, or two rows on a key, are refused.
        Assert.Contains(PackValidator.Validate(With(row, row with { Key = "group_2" })).Diagnostics,
            d => d.Code == "bad-sim-swap-cycle" && d.Path == "simulation.swapCycles[1].talent");
        Assert.Contains(PackValidator.Validate(With(row, row with { Talent = "talent_killer" })).Diagnostics,
            d => d.Code == "bad-sim-swap-cycle" && d.Path == "simulation.swapCycles[1].key");
        // Ten distinct values are allowed.
        Assert.DoesNotContain(PackValidator.Validate(With(row with { Values = [.. eleven[..10]], Refill = "" })).Diagnostics, d => d.Code == "bad-sim-swap-cycle");
        // A rule may not hold the key, nor be gated on it, nor a skill require it.
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "group", On = "kill", Kind = "buff", Duration = 5 };
        var one = With(row);
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule] } }).Diagnostics,
            d => d.Code == "bad-sim-swap-cycle" && d.Path == "simulation.swapCycles[0].key");
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Triggers = [rule with { Key = "group_2", RequiresContext = ImmutableDictionary<string, string>.Empty.Add("group", "offense") }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.group");
        var gated = Pack.Simulation.Skills.Single() with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("group", "offense") };
        Assert.Contains(PackValidator.Validate(one with { Simulation = one.Simulation with { Skills = [gated] } }).Diagnostics,
            d => d.Code == "bad-sim-skill" && d.Path == "simulation.skills[0].requires.group");
    }

    [Fact]
    public void DecoyDrawsValidateAndRoundTrip()
    {
        // ADR 0053: a known talent's key, one row a talent, a selector with only the value true that nothing else drives; talents may share
        // a key (Behind You and its Perfect).
        SelectorDefinition Selector(string id, params string[] values) => new() { ID = id, Name = id, Values = [.. values], Section = "Talents", Description = id };
        GamePack With(params SimDecoyDraw[] rows) => Pack with
        {
            Selectors = [.. Pack.Selectors, Selector("unseen", "true"), Selector("unseen_too", "true"), Selector("either", "true", "false")],
            Simulation = Pack.Simulation with { DecoyDraws = [.. rows] }
        };
        var row = new SimDecoyDraw { Talent = "talent_killer", Key = "unseen" };
        foreach (var good in new[] { new[] { row }, [row, row with { Talent = "talent_holster" }], [row, row with { Talent = "talent_holster", Key = "unseen_too" }] })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            Assert.Equal(good, result.Compiled!.Pack.Simulation.DecoyDraws);
        }
        Assert.DoesNotContain("decoyDraws", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimDecoyDraw, string)[]
        {
            (row with { Talent = "nope" }, "talent"), (row with { Key = "nope" }, "key"), (row with { Key = "either" }, "key"), (row with { Key = "" }, "key")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics, d => d.Code == "bad-sim-decoy-draw" && d.Path == "simulation.decoyDraws[0]." + field);
        }
        Assert.Contains(PackValidator.Validate(With(row, row with { Key = "unseen_too" })).Diagnostics,
            d => d.Code == "bad-sim-decoy-draw" && d.Path == "simulation.decoyDraws[1].talent");
        // A rule holding the key, or requiring it, is refused, and the draw too.
        var drawn = With(row);
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "unseen", On = "kill", Kind = "buff", Duration = 5 };
        var held = PackValidator.Validate(drawn with { Simulation = drawn.Simulation with { Triggers = [rule] } }).Diagnostics;
        Assert.Contains(held, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(held, d => d.Code == "bad-sim-decoy-draw" && d.Path == "simulation.decoyDraws[0].key");
        Assert.Contains(PackValidator.Validate(drawn with { Simulation = drawn.Simulation with { Triggers = [rule with { Key = "unseen_too", RequiresContext = ImmutableDictionary<string, string>.Empty.Add("unseen", "true") }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.unseen");
        // Nor may a pool, the cover or full armor be one, nor a skill's requires read it.
        var pool = WithPool(entry => entry with { Key = "empowered" });
        Assert.Contains(PackValidator.Validate(pool with { Simulation = pool.Simulation with { DecoyDraws = [row with { Key = "empowered" }] } }).Diagnostics,
            d => d.Code == "bad-sim-decoy-draw" && d.Path == "simulation.decoyDraws[0].key");
        foreach (var key in new[] { "in_cover", "full_armor" })
        {
            Assert.Contains(PackValidator.Validate(drawn with { Selectors = [.. drawn.Selectors, Selector(key, "true")], Simulation = drawn.Simulation with { DecoyDraws = [row with { Key = key }] } }).Diagnostics,
                d => d.Code == "bad-sim-decoy-draw" && d.Path == "simulation.decoyDraws[0].key");
        }
    }

    [Fact]
    public void SkillClocksValidateAndRoundTrip()
    {
        // ADR 0056: a known talent's clock for two different known skill slots, one row a talent, its key a numeric input of its own from 0 in
        // whole numbers up to at least the cap that nothing else drives; a step from 0.1 to 60 s, a cap from 1 to 1000, a hold of whole steps.
        NumericContextInputDefinition Input(string id, double max = 10, double step = 1) => new() { ID = id, Name = id, Min = 0, Max = max, Step = step, Default = 0 };
        GamePack With(params SimSkillClock[] rows) => Pack with
        {
            ActiveSkillSlots = [.. Pack.ActiveSkillSlots, new() { ID = "skill_2", Name = "Skill 2", Choices = ["turret"] }],
            NumericContextInputs = [.. Pack.NumericContextInputs, Input("clock"), Input("clock_too"), Input("short", max: 4), Input("thirds", step: 0.4)],
            Simulation = Pack.Simulation with { SkillClocks = [.. rows] }
        };
        var row = new SimSkillClock { Talent = "talent_killer", Key = "clock", Every = 1, Max = 10, Hold = 11, Slots = ["skill_1", "skill_2"] };
        foreach (var good in new[] { new[] { row }, [row, row with { Talent = "talent_holster", Key = "clock_too", Slots = ["skill_2", "skill_1"] }], [row with { Every = 0.5, Hold = 0.5 }] })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            var read = result.Compiled!.Pack.Simulation.SkillClocks;
            Assert.Equal(good.Select(entry => (entry.Talent, entry.Key, entry.Every, entry.Max, entry.Hold, string.Join(",", entry.Slots))),
                read.Select(entry => (entry.Talent, entry.Key, entry.Every, entry.Max, entry.Hold, string.Join(",", entry.Slots))));
        }
        Assert.DoesNotContain("skillClocks", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimSkillClock, string)[]
        {
            (row with { Talent = "nope" }, "talent"), (row with { Key = "nope" }, "key"), (row with { Key = "short" }, "key"), (row with { Key = "thirds" }, "key"),
            (row with { Slots = ["skill_1"] }, "slots"), (row with { Slots = ["skill_1", "skill_1"] }, "slots"), (row with { Slots = ["skill_1", "primary_weapon"] }, "slots"),
            (row with { Slots = default }, "slots"), (row with { Every = 0.05 }, "every"), (row with { Every = 61 }, "every"), (row with { Every = double.NaN }, "every"),
            (row with { Max = 0 }, "max"), (row with { Max = 1001 }, "max"), (row with { Hold = 0 }, "hold"), (row with { Hold = 1.5 }, "hold"), (row with { Hold = 601 }, "hold"),
            (row with { Hold = double.PositiveInfinity }, "hold")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics, d => d.Code == "bad-sim-skill-clock" && d.Path == "simulation.skillClocks[0]." + field);
        }
        Assert.Contains(PackValidator.Validate(With(row, row with { Key = "clock_too" })).Diagnostics,
            d => d.Code == "bad-sim-skill-clock" && d.Path == "simulation.skillClocks[1].talent");
        Assert.Contains(PackValidator.Validate(With(row, row with { Talent = "talent_holster" })).Diagnostics,
            d => d.Code == "bad-sim-skill-clock" && d.Path == "simulation.skillClocks[1].key");
        // A rule holding the key, or requiring it, is refused, and the clock too; nor may a slot count's key be one.
        var clocked = With(row);
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "clock", On = "kill", Kind = "stacks", Max = 10 };
        var held = PackValidator.Validate(clocked with { Simulation = clocked.Simulation with { Triggers = [rule] } }).Diagnostics;
        Assert.Contains(held, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(held, d => d.Code == "bad-sim-skill-clock" && d.Path == "simulation.skillClocks[0].key");
        Assert.Contains(PackValidator.Validate(clocked with { Simulation = clocked.Simulation with { SkillStacks = [new() { Talent = "talent_holster", Key = "clock", Slot = "skill_1", Every = 1, Max = 10 }] } }).Diagnostics,
            d => d.Code == "bad-sim-skill-clock" && d.Path == "simulation.skillClocks[0].key");
    }

    [Fact]
    public void SkillAgentsValidateAndRoundTrip()
    {
        // ADR 0056: a known talent's agents, one row a talent, its key a selector with only the value true that nothing else drives; talents
        // may share a key (Overclock and its Perfect); a linger from 0 up to 60, a cut above 0 up to 60 or none, and distinct known skills, each with
        // a life above 0 up to 600 seconds or none.
        SelectorDefinition Selector(string id, params string[] values) => new() { ID = id, Name = id, Values = [.. values], Section = "Talents", Description = id };
        var skill = Pack.ActiveSkills[0].ID;
        GamePack With(params SimSkillAgents[] rows) => Pack with
        {
            Selectors = [.. Pack.Selectors, Selector("agent", "true"), Selector("agent_too", "true"), Selector("either", "true", "false")],
            Simulation = Pack.Simulation with { SkillAgents = [.. rows] }
        };
        var row = new SimSkillAgents { Talent = "talent_killer", Key = "agent", Linger = 5, Cut = 0.2, Agents = [new() { Skill = skill }] };
        foreach (var good in new[] { new[] { row }, [row, row with { Talent = "talent_holster", Cut = 0.6 }], [row with { Cut = null }],
            [row with { Linger = 0, Cut = 60, Agents = [new() { Skill = skill, Seconds = 600 }] }, row with { Talent = "talent_holster", Key = "agent_too", Linger = 60, Agents = [new() { Skill = skill, Seconds = 0.5 }] }] })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            var read = result.Compiled!.Pack.Simulation.SkillAgents;
            Assert.Equal(good.Select(entry => (entry.Talent, entry.Key, entry.Linger, entry.Cut, string.Join(",", entry.Agents.Select(agent => $"{agent.Skill}:{agent.Seconds}")))),
                read.Select(entry => (entry.Talent, entry.Key, entry.Linger, entry.Cut, string.Join(",", entry.Agents.Select(agent => $"{agent.Skill}:{agent.Seconds}")))));
        }
        Assert.DoesNotContain("skillAgents", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        // No cut written for a row without one, and no life for an agent without one.
        Assert.DoesNotContain("\"cut\"", System.Text.Encoding.UTF8.GetString(PackWriter.Write(With(row with { Cut = null }))[PackFiles.Simulation].Span), StringComparison.Ordinal);
        Assert.DoesNotContain("\"seconds\"", System.Text.Encoding.UTF8.GetString(PackWriter.Write(With(row))[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimSkillAgents, string)[]
        {
            (row with { Talent = "nope" }, "talent"), (row with { Key = "nope" }, "key"), (row with { Key = "either" }, "key"), (row with { Key = "" }, "key"),
            (row with { Linger = -1 }, "linger"), (row with { Linger = 61 }, "linger"), (row with { Linger = double.NaN }, "linger"),
            (row with { Cut = 0 }, "cut"), (row with { Cut = 61 }, "cut"), (row with { Cut = -1 }, "cut"), (row with { Cut = double.PositiveInfinity }, "cut"),
            (row with { Agents = [] }, "agents"), (row with { Agents = default }, "agents"),
            (row with { Agents = [new() { Skill = "nope" }] }, "agents[0].skill"), (row with { Agents = [new() { Skill = skill }, new() { Skill = skill }] }, "agents[1].skill"),
            (row with { Agents = [new() { Skill = skill, Seconds = 0 }] }, "agents[0].seconds"), (row with { Agents = [new() { Skill = skill, Seconds = 601 }] }, "agents[0].seconds"),
            (row with { Agents = [new() { Skill = skill, Seconds = double.NaN }] }, "agents[0].seconds")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics, d => d.Code == "bad-sim-skill-agents" && d.Path == "simulation.skillAgents[0]." + field);
        }
        Assert.Contains(PackValidator.Validate(With(row, row with { Key = "agent_too" })).Diagnostics,
            d => d.Code == "bad-sim-skill-agents" && d.Path == "simulation.skillAgents[1].talent");
        // A rule holding the key, or requiring it, is refused, and the agents too; nor may a skill require it.
        var agents = With(row);
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "agent", On = "kill", Kind = "buff", Duration = 5 };
        var held = PackValidator.Validate(agents with { Simulation = agents.Simulation with { Triggers = [rule] } }).Diagnostics;
        Assert.Contains(held, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(held, d => d.Code == "bad-sim-skill-agents" && d.Path == "simulation.skillAgents[0].key");
        Assert.Contains(PackValidator.Validate(agents with { Simulation = agents.Simulation with { Triggers = [rule with { Key = "agent_too", RequiresContext = ImmutableDictionary<string, string>.Empty.Add("agent", "true") }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.agent");
        var gated = Pack.Simulation.Skills.Single() with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("agent", "true") };
        Assert.Contains(PackValidator.Validate(agents with { Simulation = agents.Simulation with { Skills = [gated] } }).Diagnostics,
            d => d.Code == "bad-sim-skill" && d.Path == "simulation.skills[0].requires.agent");
        // Nor may an idle key or a cover timer's be one, and the other way round.
        Assert.Contains(PackValidator.Validate(agents with { Simulation = agents.Simulation with { SkillsIdle = [new() { Talent = "talent_holster", Key = "agent" }] } }).Diagnostics,
            d => d.Code == "bad-sim-skill-agents" && d.Path == "simulation.skillAgents[0].key");
        Assert.Contains(PackValidator.Validate(agents with { Simulation = agents.Simulation with { CoverTimers = [new() { Talent = "talent_holster", Key = "agent", After = 10, Linger = 1 }] } }).Diagnostics,
            d => d.Code == "bad-sim-cover-timer" && d.Path == "simulation.coverTimers[0].key");
        foreach (var key in new[] { "in_cover", "full_armor" })
        {
            Assert.Contains(PackValidator.Validate(agents with { Selectors = [.. agents.Selectors, Selector(key, "true")], Simulation = agents.Simulation with { SkillAgents = [row with { Key = key }] } }).Diagnostics,
                d => d.Code == "bad-sim-skill-agents" && d.Path == "simulation.skillAgents[0].key");
        }
    }

    [Fact]
    public void CoverTimersValidateAndRoundTrip()
    {
        // ADR 0057: a known talent's timer, one row a talent, its key a selector with only the value true that nothing else drives; talents
        // may share a key (Overwatch and its Perfect); some seconds in cover above 0 up to 600, a linger from 0 up to 60.
        SelectorDefinition Selector(string id, params string[] values) => new() { ID = id, Name = id, Values = [.. values], Section = "Talents", Description = id };
        GamePack With(params SimCoverTimer[] rows) => Pack with
        {
            Selectors = [.. Pack.Selectors, Selector("watch", "true"), Selector("watch_too", "true"), Selector("either", "true", "false")],
            Simulation = Pack.Simulation with { CoverTimers = [.. rows] }
        };
        var row = new SimCoverTimer { Talent = "talent_killer", Key = "watch", After = 10, Linger = 1 };
        foreach (var good in new[] { new[] { row }, [row, row with { Talent = "talent_holster", After = 8 }], [row with { Linger = 0, After = 600 }, row with { Talent = "talent_holster", Key = "watch_too", Linger = 60 }] })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            Assert.Equal(good, result.Compiled!.Pack.Simulation.CoverTimers);
        }
        Assert.DoesNotContain("coverTimers", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimCoverTimer, string)[]
        {
            (row with { Talent = "nope" }, "talent"), (row with { Key = "nope" }, "key"), (row with { Key = "either" }, "key"), (row with { Key = "" }, "key"),
            (row with { After = 0 }, "after"), (row with { After = 601 }, "after"), (row with { After = double.NaN }, "after"), (row with { Linger = -1 }, "linger"),
            (row with { Linger = 61 }, "linger"), (row with { Linger = double.PositiveInfinity }, "linger")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics, d => d.Code == "bad-sim-cover-timer" && d.Path == "simulation.coverTimers[0]." + field);
        }
        Assert.Contains(PackValidator.Validate(With(row, row with { Key = "watch_too" })).Diagnostics,
            d => d.Code == "bad-sim-cover-timer" && d.Path == "simulation.coverTimers[1].talent");
        // Rows sharing a key share their linger.
        Assert.Contains(PackValidator.Validate(With(row, row with { Talent = "talent_holster", Linger = 2 })).Diagnostics,
            d => d.Code == "bad-sim-cover-timer" && d.Path == "simulation.coverTimers[1].linger");
        // A rule holding the key, or requiring it, is refused, and the timer too; nor may a skill require it.
        var timed = With(row);
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "watch", On = "kill", Kind = "buff", Duration = 5 };
        var held = PackValidator.Validate(timed with { Simulation = timed.Simulation with { Triggers = [rule] } }).Diagnostics;
        Assert.Contains(held, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(held, d => d.Code == "bad-sim-cover-timer" && d.Path == "simulation.coverTimers[0].key");
        Assert.Contains(PackValidator.Validate(timed with { Simulation = timed.Simulation with { Triggers = [rule with { Key = "watch_too", RequiresContext = ImmutableDictionary<string, string>.Empty.Add("watch", "true") }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.watch");
        var skill = Pack.Simulation.Skills.Single() with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("watch", "true") };
        Assert.Contains(PackValidator.Validate(timed with { Simulation = timed.Simulation with { Skills = [skill] } }).Diagnostics,
            d => d.Code == "bad-sim-skill" && d.Path == "simulation.skills[0].requires.watch");
        // Nor may an idle key, the cover or full armor be one.
        Assert.Contains(PackValidator.Validate(timed with { Simulation = timed.Simulation with { SkillsIdle = [new() { Talent = "talent_holster", Key = "watch" }] } }).Diagnostics,
            d => d.Code == "bad-sim-cover-timer" && d.Path == "simulation.coverTimers[0].key");
        foreach (var key in new[] { "in_cover", "full_armor" })
        {
            Assert.Contains(PackValidator.Validate(timed with { Selectors = [.. timed.Selectors, Selector(key, "true")], Simulation = timed.Simulation with { CoverTimers = [row with { Key = key }] } }).Diagnostics,
                d => d.Code == "bad-sim-cover-timer" && d.Path == "simulation.coverTimers[0].key");
        }
    }

    [Fact]
    public void SkillsIdleValidateAndRoundTrip()
    {
        // ADR 0056: a known talent's key, one row a talent, a selector with only the value true that nothing else drives; talents may share
        // a key (Streamline and its Perfect).
        SelectorDefinition Selector(string id, params string[] values) => new() { ID = id, Name = id, Values = [.. values], Section = "Talents", Description = id };
        GamePack With(params SimSkillsIdle[] rows) => Pack with
        {
            Selectors = [.. Pack.Selectors, Selector("idle", "true"), Selector("idle_too", "true"), Selector("either", "true", "false")],
            Simulation = Pack.Simulation with { SkillsIdle = [.. rows] }
        };
        var row = new SimSkillsIdle { Talent = "talent_killer", Key = "idle" };
        foreach (var good in new[] { new[] { row }, [row, row with { Talent = "talent_holster" }], [row, row with { Talent = "talent_holster", Key = "idle_too" }] })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            Assert.Equal(good, result.Compiled!.Pack.Simulation.SkillsIdle);
        }
        Assert.DoesNotContain("skillsIdle", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field) in new (SimSkillsIdle, string)[]
        {
            (row with { Talent = "nope" }, "talent"), (row with { Key = "nope" }, "key"), (row with { Key = "either" }, "key"), (row with { Key = "" }, "key")
        })
        {
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics, d => d.Code == "bad-sim-skills-idle" && d.Path == "simulation.skillsIdle[0]." + field);
        }
        Assert.Contains(PackValidator.Validate(With(row, row with { Key = "idle_too" })).Diagnostics,
            d => d.Code == "bad-sim-skills-idle" && d.Path == "simulation.skillsIdle[1].talent");
        // A rule holding the key, or requiring it, is refused, and the idle key too.
        var idle = With(row);
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "idle", On = "kill", Kind = "buff", Duration = 5 };
        var held = PackValidator.Validate(idle with { Simulation = idle.Simulation with { Triggers = [rule] } }).Diagnostics;
        Assert.Contains(held, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].key");
        Assert.Contains(held, d => d.Code == "bad-sim-skills-idle" && d.Path == "simulation.skillsIdle[0].key");
        Assert.Contains(PackValidator.Validate(idle with { Simulation = idle.Simulation with { Triggers = [rule with { Key = "idle_too", RequiresContext = ImmutableDictionary<string, string>.Empty.Add("idle", "true") }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.idle");
        // Nor may a Decoy draw's key, the cover or full armor be one.
        Assert.Contains(PackValidator.Validate(idle with { Simulation = idle.Simulation with { DecoyDraws = [new() { Talent = "talent_holster", Key = "idle" }] } }).Diagnostics,
            d => d.Code == "bad-sim-skills-idle" && d.Path == "simulation.skillsIdle[0].key");
        foreach (var key in new[] { "in_cover", "full_armor" })
        {
            Assert.Contains(PackValidator.Validate(idle with { Selectors = [.. idle.Selectors, Selector(key, "true")], Simulation = idle.Simulation with { SkillsIdle = [row with { Key = key }] } }).Diagnostics,
                d => d.Code == "bad-sim-skills-idle" && d.Path == "simulation.skillsIdle[0].key");
        }
    }

    // ADR 0048's pool (Dead Man's Hand): a talent's own true-only key, weapon tags, a count, rolls, a cap and a timer.
    private static GamePack WithPool(Func<SimPool, SimPool> change) => Pack with
    {
        Selectors = [.. Pack.Selectors, new() { ID = "empowered", Name = "Empowered", Values = ["true"], Section = "Talents", Description = "The pool holds" }],
        Simulation = Pack.Simulation with
        {
            Pools = [change(new()
            {
                Talent = "talent_killer", Key = "empowered", WeaponTags = ["weapon"], Count = 5, SkipAfterGrant = true, Max = 6, Duration = 60,
                Rolls = [new() { Weight = 0.5, Shots = Pack.Stats[0].ID }, new() { Weight = 0.5, Shots = Pack.Stats[0].ID }]
            })]
        }
    };

    [Fact]
    public void PoolsValidateAndRoundTrip()
    {
        var result = PackValidator.Load(PackWriter.Write(WithPool(pool => pool)));
        Assert.Empty(result.Diagnostics);
        var read = result.Compiled!.Pack.Simulation.Pools.Single();
        Assert.Equal(("talent_killer", "empowered", 5, true, 6, 60.0), (read.Talent, read.Key, read.Count, read.SkipAfterGrant, read.Max, read.Duration));
        Assert.Equal(["weapon"], read.WeaponTags);
        Assert.Equal([(0.5, Pack.Stats[0].ID), (0.5, Pack.Stats[0].ID)], read.Rolls.Select(roll => (roll.Weight, roll.Shots)));
        Assert.DoesNotContain("pools", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field, code) in new (Func<SimPool, SimPool>, string, string)[]
        {
            (pool => pool with { Talent = "nope" }, "talent", "bad-sim-pool"), (pool => pool with { Key = "nope" }, "key", "bad-sim-pool"),
            (pool => pool with { Key = "headshot_mode" }, "key", "bad-sim-pool"), (pool => pool with { WeaponTags = [] }, "weaponTags", "bad-sim-pool"),
            (pool => pool with { WeaponTags = ["no_such_tag"] }, "weaponTags", "bad-sim-pool"), (pool => pool with { Count = 0 }, "count", "bad-sim-pool"),
            (pool => pool with { Max = 101 }, "max", "bad-sim-pool"), (pool => pool with { Duration = 0 }, "duration", "bad-sim-pool"),
            (pool => pool with { Rolls = [] }, "rolls", "bad-sim-pool"), (pool => pool with { Rolls = [new() { Weight = 0.6, Shots = Pack.Stats[0].ID }, new() { Weight = 0.6, Shots = Pack.Stats[0].ID }] }, "rolls", "bad-sim-pool"),
            (pool => pool with { Rolls = [new() { Weight = 1, Shots = "nope" }] }, "rolls[0].shots", "unknown-stat")
        })
        { Assert.Contains(PackValidator.Validate(WithPool(bad)).Diagnostics, d => d.Code == code && d.Path == "simulation.pools[0]." + field); }
        // Two pools may not share a key, and a trigger may not drive one.
        var pack = WithPool(pool => pool);
        Assert.Contains(PackValidator.Validate(pack with { Simulation = pack.Simulation with { Pools = [pack.Simulation.Pools[0], pack.Simulation.Pools[0] with { Talent = Pack.Talents[^1].ID }] } }).Diagnostics,
            d => d.Code == "bad-sim-pool" && d.Path == "simulation.pools[1].key");
    }

    // ADR 0049's counts stepping with the open cover cycle (Umbra Initiative): a numeric key, an open key, stats from the pack.
    private static GamePack WithCoverStacks(Func<SimCoverStacks, SimCoverStacks> change) => Pack with
    {
        Selectors = [.. Pack.Selectors, new() { ID = "in_the_open", Name = "In the open", Values = ["true"], Section = "Talents", Description = "Out of cover" }],
        NumericContextInputs = [.. Pack.NumericContextInputs, new() { ID = "cover_count", Name = "Count", Min = 0, Max = 100, Step = 1, Default = 0 }],
        Simulation = Pack.Simulation with
        {
            CoverStacks = [change(new()
            {
                Talent = "talent_killer", Key = "cover_count", GainIn = SimCoverStacks.Cover, Gain = Pack.Stats[0].ID, Max = Pack.Stats[0].ID,
                Spend = Pack.Stats[0].ID, RepairPerStack = Pack.Stats[0].ID, OpenKey = "in_the_open"
            })]
        }
    };

    [Fact]
    public void CoverStacksValidateAndRoundTrip()
    {
        var result = PackValidator.Load(PackWriter.Write(WithCoverStacks(row => row)));
        Assert.Empty(result.Diagnostics);
        var read = result.Compiled!.Pack.Simulation.CoverStacks.Single();
        var stat = Pack.Stats[0].ID;
        Assert.Equal(("talent_killer", "cover_count", "cover", stat, stat, "", stat, stat, "in_the_open"),
            (read.Talent, read.Key, read.GainIn, read.Gain, read.Max, read.Loss, read.Spend, read.RepairPerStack, read.OpenKey));
        Assert.DoesNotContain("coverStacks", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var (bad, field, code) in new (Func<SimCoverStacks, SimCoverStacks>, string, string)[]
        {
            (row => row with { Talent = "nope" }, "talent", "bad-sim-cover-stacks"), (row => row with { Key = "nope" }, "key", "bad-sim-cover-stacks"),
            (row => row with { Key = "in_the_open" }, "key", "bad-sim-cover-stacks"), (row => row with { GainIn = "behind" }, "gainIn", "bad-sim-cover-stacks"),
            (row => row with { Gain = "" }, "gain", "bad-sim-cover-stacks"), (row => row with { Max = "nope" }, "max", "unknown-stat"),
            (row => row with { Loss = stat }, "spend", "bad-sim-cover-stacks"), (row => row with { Spend = "" }, "repairPerStack", "bad-sim-cover-stacks"),
            (row => row with { OpenKey = "cover_count" }, "openKey", "bad-sim-cover-stacks"), (row => row with { OpenKey = "in_cover" }, "openKey", "bad-sim-cover-stacks")
        })
        { Assert.Contains(PackValidator.Validate(WithCoverStacks(bad)).Diagnostics, d => d.Code == code && d.Path == "simulation.coverStacks[0]." + field); }
        // A trigger can't gate on a count's key: the fight drives it.
        var pack = WithCoverStacks(row => row);
        var gated = pack with { Simulation = pack.Simulation with { Triggers = [new() { Talent = "talent_killer", Key = "overwatch_active", On = "kill", Kind = "buff", Duration = 5, RequiresContext = ImmutableDictionary<string, string>.Empty.Add("in_the_open", "true") }] } };
        Assert.Contains(PackValidator.Validate(gated).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].requires.in_the_open");
    }

    // ADR 0043's rounds (Hollow-Point): a rule on a marked death into a selector key of its own, which a status rule may read.
    private static GamePack WithRounds(Func<SimTriggerDefinition, SimTriggerDefinition> change, params SimTriggerDefinition[] more) => Pack with
    {
        Selectors = [.. Pack.Selectors, new() { ID = "rounds_on", Name = "Rounds", Values = ["true"], Section = "Talents", Description = "On while the weapon in hand has rounds" }],
        Simulation = Pack.Simulation with
        {
            Triggers = [.. Pack.Simulation.Triggers, change(new() { Talent = "talent_killer", Key = "rounds_on", On = "target_death", Kind = "rounds", WhileKey = "overwatch_active", Every = 1 }), .. more]
        }
    };

    [Fact]
    public void RoundsRulesValidateAndRoundTrip()
    {
        var bleed = new SimTriggerDefinition { Talent = "talent_killer", Key = "bleeding_key", On = "hit", Kind = "status", Status = "bleeding", Duration = 7, ApplyOnHit = true, WhileKey = "rounds_on" };
        var rounds = WithRounds(rule => rule, bleed);
        var pack = rounds with { Selectors = [.. rounds.Selectors, new() { ID = "bleeding_key", Name = "Bleeding", Values = ["true"], Section = "Talents", Description = "Bleeding" }] };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        var read = result.Compiled!.Pack.Simulation.Triggers[2];
        Assert.Equal(("rounds", "rounds_on", "target_death", "overwatch_active", 1.0), (read.Kind, read.Key, read.On, read.WhileKey, read.Every));
        Assert.Empty(PackValidator.Validate(WithRounds(rule => rule with { WhileKey = "", WhileStatus = "any", AnyStatusExcept = ["ensnared"], Chance = .5 })).Diagnostics);
        // A cap in magazines (the owner's call on Hollow-Point) round-trips; out of range it's refused, and no other kind of rule takes one.
        var capped = PackValidator.Load(PackWriter.Write(WithRounds(rule => rule with { MaxMagazines = 1 })));
        Assert.Empty(capped.Diagnostics);
        Assert.Equal(1, capped.Compiled!.Pack.Simulation.Triggers[2].MaxMagazines);
        Assert.DoesNotContain("maxMagazines", System.Text.Encoding.UTF8.GetString(PackWriter.Write(pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        Assert.Contains(PackValidator.Validate(WithRounds(rule => rule, new SimTriggerDefinition { Talent = "talent_killer", Key = "overwatch_active", On = "kill", Kind = "buff", Duration = 2, MaxMagazines = 1 })).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[3].maxMagazines");
        // Nothing a gain doesn't read, an event, a selector key, a key of its own and not its own gate.
        foreach (var bad in new Func<SimTriggerDefinition, SimTriggerDefinition>[]
        {
            rule => rule with { Duration = 5 }, rule => rule with { Refill = true }, rule => rule with { Max = 3 }, rule => rule with { ResetOn = "reload" },
            rule => rule with { On = "" }, rule => rule with { On = "nope" }, rule => rule with { Key = "stacks" }, rule => rule with { WhileKey = "rounds_on" },
            rule => rule with { WhileStatus = "nope" }, rule => rule with { Key = "headshot_mode" }, rule => rule with { MaxMagazines = -1 }, rule => rule with { MaxMagazines = 101 }
        })
        { Assert.Contains(PackValidator.Validate(WithRounds(bad)).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2]"); }
        Assert.Contains(PackValidator.Validate(WithRounds(rule => rule, new SimTriggerDefinition { Talent = "talent_killer", Key = "rounds_on", On = "kill", Kind = "buff", Duration = 2 })).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2].key");
    }

    [Fact]
    public void ShockRoundsFieldsValidateAndRoundTrip()
    {
        // ADR 0069 (St. Elmo's Engine): every so many hits, not while its own rounds are fired, a magazine less one at the next completed reload.
        var shock = PackValidator.Load(PackWriter.Write(WithRounds(rule => rule with { On = "hit", WhileKey = "", Every = 0, Count = 100, WhileOff = "rounds_on", AtReloadEnd = true, LessRounds = 1 })));
        Assert.Empty(shock.Diagnostics);
        var read = shock.Compiled!.Pack.Simulation.Triggers[2];
        Assert.Equal((100L, "rounds_on", true, 1L), (read.Count, read.WhileOff, read.AtReloadEnd, read.LessRounds));
        // A count of one, or rounds short of the magazine out of range, is refused as the rule's shape.
        foreach (var bad in new Func<SimTriggerDefinition, SimTriggerDefinition>[]
        {
            rule => rule with { Count = 1 }, rule => rule with { LessRounds = -1 }, rule => rule with { LessRounds = SimTriggerDefinition.MaximumLessRounds + 1 }
        })
        { Assert.Contains(PackValidator.Validate(WithRounds(bad)).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2]"); }
        // whileOff names a rounds key, on a rounds rule; atReloadEnd and lessRounds go on rounds rules only.
        Assert.Contains(PackValidator.Validate(WithRounds(rule => rule with { WhileOff = "overwatch_active" })).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2].whileOff");
        var buff = new SimTriggerDefinition { Talent = "talent_killer", Key = "overwatch_active", On = "kill", Kind = "buff", Duration = 2 };
        Assert.Contains(PackValidator.Validate(WithRounds(rule => rule, buff with { WhileOff = "rounds_on" })).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[3].whileOff");
        Assert.Contains(PackValidator.Validate(WithRounds(rule => rule, buff with { AtReloadEnd = true })).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[3].atReloadEnd");
        Assert.Contains(PackValidator.Validate(WithRounds(rule => rule, buff with { LessRounds = 1 })).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[3].lessRounds");
    }

    [Fact]
    public void RoundsGrantFieldsValidateAndRoundTrip()
    {
        // ADR 0072 (Reassigned): 1 round, to the secondary's weapon, of rounds_on or rounds_two at random.
        GamePack Two(GamePack pack) => pack with { Selectors = [.. pack.Selectors, new() { ID = "rounds_two", Name = "Rounds two", Values = ["true"], Section = "Talents", Description = "Another kind" }] };
        SimTriggerDefinition Grant(SimTriggerDefinition rule) => rule with { WhileKey = "", GrantRounds = 1, ToSlot = "secondary_weapon", OneOf = ["rounds_two"] };
        var loaded = PackValidator.Load(PackWriter.Write(Two(WithRounds(Grant))));
        Assert.Empty(loaded.Diagnostics);
        var read = loaded.Compiled!.Pack.Simulation.Triggers[2];
        Assert.Equal((1L, "secondary_weapon", "rounds_two"), (read.GrantRounds, read.ToSlot, Assert.Single(read.OneOf)));
        Assert.Empty(PackValidator.Validate(Two(WithRounds(rule => rule with { GrantRounds = 100 }))).Diagnostics);
        foreach (var field in new[] { "grantRounds", "toSlot", "oneOf" })
        { Assert.DoesNotContain(field, System.Text.Encoding.UTF8.GetString(PackWriter.Write(WithRounds(rule => rule))[PackFiles.Simulation].Span), StringComparison.Ordinal); }
        // Out of range, beside a magazine's fields, a slot without a count, its own key, a repeat or its own gate is refused as the rule's shape.
        foreach (var bad in new Func<SimTriggerDefinition, SimTriggerDefinition>[]
        {
            rule => rule with { GrantRounds = -1 }, rule => rule with { GrantRounds = SimTriggerDefinition.MaximumGrantRounds + 1 },
            rule => Grant(rule) with { LessRounds = 1 }, rule => Grant(rule) with { MaxMagazines = 1 }, rule => Grant(rule) with { AtReloadEnd = true },
            rule => rule with { ToSlot = "secondary_weapon" }, rule => Grant(rule) with { OneOf = ["rounds_on"] },
            rule => Grant(rule) with { OneOf = ["rounds_two", "rounds_two"] }, rule => Grant(rule) with { WhileKey = "rounds_two" }
        })
        { Assert.Contains(PackValidator.Validate(Two(WithRounds(bad))).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2]"); }
        // The slot is a weapon slot, each other kind a true-only selector no other kind of rule holds, and none goes on another kind of rule.
        Assert.Contains(PackValidator.Validate(Two(WithRounds(rule => Grant(rule) with { ToSlot = "mask" }))).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2].toSlot");
        Assert.Contains(PackValidator.Validate(Two(WithRounds(rule => Grant(rule) with { OneOf = ["headshot_mode"] }))).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2].oneOf");
        var buff = new SimTriggerDefinition { Talent = "talent_killer", Key = "rounds_two", On = "kill", Kind = "buff", Duration = 2 };
        Assert.Contains(PackValidator.Validate(Two(WithRounds(Grant, buff))).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2].oneOf");
        var other = buff with { Key = "overwatch_active" };
        foreach (var (wrong, field) in new[] { (other with { GrantRounds = 1 }, "grantRounds"), (other with { ToSlot = "secondary_weapon" }, "toSlot"), (other with { OneOf = ["rounds_two"] }, "oneOf") })
        {
            Assert.Contains(PackValidator.Validate(Two(WithRounds(rule => rule, wrong))).Diagnostics,
                d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[3]." + field);
        }
        // A oneOf key is a rounds key like the rule's own: a status rule may gate on it and a rounds rule's whileOff name it, but a rule's requires
        // can't read it, nor can a selector default stand behind it.
        var bleed = new SimTriggerDefinition { Talent = "talent_killer", Key = "bleeding_key", On = "hit", Kind = "status", Status = "bleeding", Duration = 7, ApplyOnHit = true, WhileKey = "rounds_two" };
        var gated = Two(WithRounds(rule => Grant(rule) with { WhileOff = "rounds_two" }, bleed));
        gated = gated with { Selectors = [.. gated.Selectors, new() { ID = "bleeding_key", Name = "Bleeding", Values = ["true"], Section = "Talents", Description = "Bleeding" }] };
        Assert.Empty(PackValidator.Validate(gated).Diagnostics);
        var reading = buff with { Key = "overwatch_active", RequiresContext = ImmutableDictionary<string, string>.Empty.Add("rounds_two", "true") };
        Assert.Contains(PackValidator.Validate(Two(WithRounds(Grant, reading))).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[3].requires.rounds_two");
        var defaulted = Two(WithRounds(Grant));
        defaulted = defaulted with { Selectors = [.. defaulted.Selectors.Select(selector => selector.ID == "rounds_two" ? selector with { Default = "true" } : selector)] };
        Assert.Contains(PackValidator.Validate(defaulted).Diagnostics, d => d.Code == "selector-default" && d.Path == "selectors.rounds_two.default");
    }

    // ADR 0044's Feedback Loop shape: a buff on skill_use while another skill cools, with its cooldown from a stat.
    private static GamePack WithLoop(Func<SimTriggerDefinition, SimTriggerDefinition> change) => Pack with
    {
        Simulation = Pack.Simulation with
        {
            Triggers = [change(Pack.Simulation.Triggers[0] with { On = "skill_use", Duration = 20, EveryStat = "total_damage", WhileOtherSkillCooling = true }), Pack.Simulation.Triggers[1]]
        }
    };

    [Fact]
    public void SkillUseGatesAndStatCooldownsValidateAndRoundTrip()
    {
        var result = PackValidator.Load(PackWriter.Write(WithLoop(rule => rule)));
        Assert.Empty(result.Diagnostics);
        var read = result.Compiled!.Pack.Simulation.Triggers[0];
        Assert.Equal(("skill_use", "total_damage", true), (read.On, read.EveryStat, read.WhileOtherSkillCooling));
        var written = System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span);
        Assert.DoesNotContain("everyStat", written, StringComparison.Ordinal);
        Assert.DoesNotContain("whileOtherSkillCooling", written, StringComparison.Ordinal);
        void Refused(string field, Func<SimTriggerDefinition, SimTriggerDefinition> change) =>
            Assert.Contains(PackValidator.Validate(WithLoop(change)).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0]." + field);
        Refused("everyStat", rule => rule with { Every = 5 });
        Refused("everyStat", rule => rule with { EveryStat = "nowhere" });
        // cooldownFromEnd needs a plain every, so the rule is refused before its everyStat is looked at.
        Assert.Contains(PackValidator.Validate(WithLoop(rule => rule with { CooldownFromEnd = true, ConsumeOn = "kill", Duration = 0 })).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0]");
        Refused("whileOtherSkillCooling", rule => rule with { On = "hit" });
        // Nor on a rule whose shape takes no cooldown at all.
        Assert.False((Pack.Simulation.Triggers[0] with { SpendsStacks = "stacks", EveryStat = "total_damage" }).SpendsStacksFits);
        Assert.False((Pack.Simulation.Triggers[0] with { LockoutAlways = true, CancelOn = "swap", CancelFor = 5, EveryStat = "total_damage" }).LockoutFieldsFit);
        Assert.Contains(PackValidator.Validate(WithLoop(rule => rule with { On = "skill_out", Duration = 0, WhileOtherSkillCooling = false })).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0]");
        // Only buff-type rules hear a skill's use.
        Assert.Contains(PackValidator.Validate(Pack with
        {
            Simulation = Pack.Simulation with
            {
                Triggers = [.. Pack.Simulation.Triggers,
            new() { Talent = "talent_killer", Key = "overwatch_active", On = "skill_use", Kind = "status", Status = "burning", Duration = 2 }]
            }
        }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2].on");
    }

    // ADR 0046's Spontaneous Combustion shape: a burn put on at once when a listed status newly goes on, its chance from a stat.
    private static GamePack WithRoll(Func<SimTriggerDefinition, SimTriggerDefinition> change) => Pack with
    {
        Simulation = Pack.Simulation with
        {
            Triggers = [change(Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", On = "status_applied", Duration = 7, ApplyNow = true,
                OnStatuses = ["blinded", "shocked"], ChanceStat = "total_damage" }), Pack.Simulation.Triggers[1]]
        }
    };

    [Fact]
    public void StatusRollsValidateAndRoundTrip()
    {
        var result = PackValidator.Load(PackWriter.Write(WithRoll(rule => rule)));
        Assert.Empty(result.Diagnostics);
        var read = result.Compiled!.Pack.Simulation.Triggers[0];
        Assert.Equal((true, "total_damage"), (read.ApplyNow, read.ChanceStat));
        Assert.Equal(["blinded", "shocked"], read.OnStatuses);
        var written = System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span);
        Assert.DoesNotContain("applyNow", written, StringComparison.Ordinal);
        Assert.DoesNotContain("onStatuses", written, StringComparison.Ordinal);
        foreach (var bad in new Func<SimTriggerDefinition, SimTriggerDefinition>[]
        {
            rule => rule with { On = "hit" }, rule => rule with { OnStatuses = ["burning"] }, rule => rule with { OnStatuses = ["nope"] },
            rule => rule with { OnStatuses = ["blinded", "blinded"] }, rule => rule with { OnStatuses = ["any"] }, rule => rule with { OnStatuses = [] },
            rule => rule with { ChanceStat = "nowhere" }, rule => rule with { ApplyNow = false }, rule => rule with { Count = 2 }, rule => rule with { Kind = "buff", Status = "" }
        })
        { Assert.Contains(PackValidator.Validate(WithRoll(bad)).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].applyNow"); }
        // Without a chance stat every draw succeeds.
        Assert.Empty(PackValidator.Validate(WithRoll(rule => rule with { ChanceStat = "" })).Diagnostics);
    }

    // ADR 0055's shape: a buff on any of several statuses newly on, from any source (Galvanize's four), within a range.
    private static GamePack WithAnyNewlyOn(Func<SimTriggerDefinition, SimTriggerDefinition> change) => Pack with
    {
        Selectors = [.. Pack.Selectors, new() { ID = "galvanized", Name = "Galvanized", Values = ["true"] }],
        Simulation = Pack.Simulation with
        {
            Triggers = [.. Pack.Simulation.Triggers, change(new() { Talent = "talent_killer", Key = "galvanized", Kind = "buff", On = "status_applied", Duration = 10, Within = 20,
                WhileAnyNewlyOn = ["blinded", "ensnared", "disoriented", "shocked"] })]
        }
    };

    [Fact]
    public void AnyNewlyOnBuffsValidateAndRoundTrip()
    {
        var result = PackValidator.Load(PackWriter.Write(WithAnyNewlyOn(rule => rule)));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(["blinded", "ensnared", "disoriented", "shocked"], result.Compiled!.Pack.Simulation.Triggers[^1].WhileAnyNewlyOn);
        Assert.DoesNotContain("whileAnyNewlyOn", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        var path = $"simulation.triggers[{Pack.Simulation.Triggers.Length}].whileAnyNewlyOn";
        foreach (var bad in new Func<SimTriggerDefinition, SimTriggerDefinition>[]
        {
            rule => rule with { WhileAnyNewlyOn = ["nope"] }, rule => rule with { WhileAnyNewlyOn = ["any"] }, rule => rule with { WhileAnyNewlyOn = ["shocked", "shocked"] },
            rule => rule with { On = "hit" }, rule => rule with { WhileStatus = "burning" },
            rule => rule with { WhileNewlyOn = "burning" }
        })
        { Assert.Contains(PackValidator.Validate(WithAnyNewlyOn(bad)).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == path); }
    }

    // ADR 0046's debuff shape: a buff on a burn newly on, lasting its run times a bonus, held off by the roll's flag.
    private static GamePack WithDebuff(Func<SimTriggerDefinition, SimTriggerDefinition> change, double blockFor = 0.5) => Pack with
    {
        Selectors = [.. Pack.Selectors, new() { ID = "combustion", Name = "Combustion", Values = ["true"] }],
        Simulation = Pack.Simulation with
        {
            Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", On = "status_applied", Duration = 7, ApplyNow = true, OnStatuses = ["blinded"], BlockFor = blockFor },
                Pack.Simulation.Triggers[1], change(new() { Talent = "talent_killer", Key = "combustion", Kind = "buff", On = "status_applied", WhileNewlyOn = "burning",
                    DurationFromStatus = true, DurationBonusStat = "total_damage", BlockedBy = "talent_killer", ResetOn = "target_death", NoRenew = true })]
        }
    };

    [Fact]
    public void NewlyOnBuffsValidateAndRoundTrip()
    {
        var result = PackValidator.Load(PackWriter.Write(WithDebuff(rule => rule)));
        Assert.Empty(result.Diagnostics);
        var read = result.Compiled!.Pack.Simulation.Triggers[2];
        Assert.Equal(("burning", true, "total_damage", "talent_killer"), (read.WhileNewlyOn, read.DurationFromStatus, read.DurationBonusStat, read.BlockedBy));
        Assert.Equal(0.5, result.Compiled.Pack.Simulation.Triggers[0].BlockFor);
        var written = System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span);
        Assert.DoesNotContain("whileNewlyOn", written, StringComparison.Ordinal);
        Assert.DoesNotContain("blockFor", written, StringComparison.Ordinal);
        foreach (var bad in new Func<SimTriggerDefinition, SimTriggerDefinition>[]
        {
            rule => rule with { WhileNewlyOn = "nope" }, rule => rule with { WhileNewlyOn = "any" }, rule => rule with { On = "hit" },
            rule => rule with { Duration = 3 }, rule => rule with { DurationStat = "total_damage" }, rule => rule with { DurationBonusStat = "nowhere" },
            rule => rule with { DurationFromStatus = false, Duration = 3 }, rule => rule with { BlockedBy = "talent_holster" }, rule => rule with { WhileStatus = "burning" },
            rule => rule with { WhileNewlyOn = "", DurationFromStatus = false, DurationBonusStat = "", Duration = 3 }
        })
        { Assert.Contains(PackValidator.Validate(WithDebuff(bad)).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2].whileNewlyOn"); }
        // A cooldown from a spend needs a buff only a spend ends.
        Assert.False((WithDebuff(rule => rule).Simulation.Triggers[2] with { CooldownFromEnd = true, Every = 5, ConsumeOn = "kill" }).NewlyOnFits);
        // blockedBy needs the roll to hold a flag.
        Assert.Contains(PackValidator.Validate(WithDebuff(rule => rule, blockFor: 0)).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[2].whileNewlyOn");
        // blockFor only on an applyNow rule, from 0 to 600 s.
        Assert.False((Pack.Simulation.Triggers[0] with { BlockFor = 1 }).ApplyNowFits);
        Assert.Contains(PackValidator.Validate(WithDebuff(rule => rule, blockFor: 601)).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].applyNow");
    }

    // ADR 0046's factor: burning ticks take a stat while the enemy holds the debuff's key.
    private static GamePack WithFactor(SimTakenFactor factor, Func<SimTriggerDefinition, SimTriggerDefinition>? debuff = null)
    {
        var pack = WithDebuff(debuff ?? (rule => rule));
        return pack with { Simulation = pack.Simulation with { StatusDamage = [new() { Status = "burning", Tick = "total_damage", Period = 0.5, TakenFactor = factor }] } };
    }

    [Fact]
    public void TakenFactorsValidateAndRoundTrip()
    {
        var good = new SimTakenFactor { Key = "combustion", Stat = "total_damage" };
        var result = PackValidator.Load(PackWriter.Write(WithFactor(good)));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(good, result.Compiled!.Pack.Simulation.StatusDamage[0].TakenFactor);
        Assert.DoesNotContain("takenFactor", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        void Refused(GamePack pack, string field) =>
            Assert.Contains(PackValidator.Validate(pack).Diagnostics, d => d.Code == "bad-sim-status-damage" && d.Path == "simulation.statusDamage[0].takenFactor." + field);
        Refused(WithFactor(good with { ArmorOnly = true }), "armorOnly");
        Refused(WithFactor(good with { Key = "headshot_mode" }), "key");
        Refused(WithFactor(good with { Key = "overwatch_active" }), "key");
        Refused(WithFactor(good, rule => rule with { ResetOn = "" }), "key");
        Refused(WithFactor(good, rule => rule with { Kind = "stacks", Max = 2, DurationFromStatus = false, WhileNewlyOn = "", DurationBonusStat = "", BlockedBy = "", NoRenew = false, Duration = 2 }), "key");
        var gated = WithFactor(good);
        Refused(gated with { Simulation = gated.Simulation with { Triggers = [.. gated.Simulation.Triggers, new() { Talent = "talent_holster", Key = "overwatch_active", On = "hit", Kind = "buff", Duration = 1, WhileKey = "combustion" }] } }, "key");
        Refused(gated with { Simulation = gated.Simulation with { StatusDamage = [.. gated.Simulation.StatusDamage, new() { Status = "bleeding", Tick = "total_damage", Period = 0.5, TakenFactor = good }] } }, "key");
        Assert.Contains(PackValidator.Validate(WithFactor(good with { Stat = "nowhere" })).Diagnostics, d => d.Path == "simulation.statusDamage[0].takenFactor.stat");
    }

    [Fact]
    public void EnemyTakenFactorsValidateAndRoundTrip()
    {
        // ADR 0061 stage 3a: simulation.takenFactors, a factor on all the player's damage, with a key as a status's factor needs; each its own
        // key, which no status's factor names.
        var good = new SimTakenFactor { Key = "combustion", Stat = "total_damage" };
        GamePack With(params SimTakenFactor[] rows)
        {
            var pack = WithDebuff(rule => rule);
            return pack with { Simulation = pack.Simulation with { TakenFactors = [.. rows] } };
        }
        var result = PackValidator.Load(PackWriter.Write(With(good)));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(good, Assert.Single(result.Compiled!.Pack.Simulation.TakenFactors));
        Assert.DoesNotContain("armorOnly\":false", System.Text.Encoding.UTF8.GetString(PackWriter.Write(With(good))[PackFiles.Simulation].Span).Replace(" ", "", StringComparison.Ordinal), StringComparison.Ordinal);
        // Stage 3d: one on what the enemy's armor takes alone.
        var armor = PackValidator.Load(PackWriter.Write(With(good with { ArmorOnly = true })));
        Assert.Empty(armor.Diagnostics);
        Assert.True(Assert.Single(armor.Compiled!.Pack.Simulation.TakenFactors).ArmorOnly);
        Assert.DoesNotContain("takenFactors", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        void Refused(GamePack pack, string path) =>
            Assert.Contains(PackValidator.Validate(pack).Diagnostics, d => d.Code is "bad-sim-taken-factor" or "bad-sim-status-damage" && d.Path == path);
        Refused(With(good with { Key = "headshot_mode" }), "simulation.takenFactors[0].key");
        Refused(With(good with { Key = "overwatch_active" }), "simulation.takenFactors[0].key");
        Refused(With(good, good), "simulation.takenFactors[1].key");
        var reset = With(good);
        Refused(reset with { Simulation = reset.Simulation with { Triggers = [.. reset.Simulation.Triggers.Select(rule => rule.Key == "combustion" ? rule with { ResetOn = "" } : rule)] } },
            "simulation.takenFactors[0].key");
        Refused(reset with { Simulation = reset.Simulation with { Triggers = [.. reset.Simulation.Triggers, new() { Talent = "talent_holster", Key = "overwatch_active", On = "hit", Kind = "buff", Duration = 1, WhileKey = "combustion" }] } },
            "simulation.takenFactors[0].key");
        // A status's factor and a row may not share a key, either way round.
        var both = WithFactor(good) with { Simulation = WithFactor(good).Simulation with { TakenFactors = [good] } };
        Refused(both, "simulation.takenFactors[0].key");
        Refused(both, "simulation.statusDamage[0].takenFactor.key");
        Assert.Contains(PackValidator.Validate(With(good with { Stat = "nowhere" })).Diagnostics, d => d.Path == "simulation.takenFactors[0].stat");
    }

    [Fact]
    public void OstracizeMarkFieldsValidateAndRoundTrip()
    {
        // ADR 0061 stage 3b: a mark one enemy holds at a time, gained while a count of the living group holds, ending everywhere when it
        // fails (endsWithGate), and shown on the player while any enemy holds it (anyKey).
        GamePack With(Func<SimTriggerDefinition, SimTriggerDefinition> change, Func<SimTriggerDefinition, SimTriggerDefinition>? count = null, params SimTriggerDefinition[] more) => Pack with
        {
            Selectors = [.. Pack.Selectors, new() { ID = "ost_mark", Name = "Marked", Values = ["true"] }, new() { ID = "ost_any", Name = "A mark", Values = ["true"] },
                new() { ID = "ost_crowd", Name = "Two or more", Values = ["true"] }],
            Stats = [.. Pack.Stats, new() { ID = "mark_limit", Name = "Mark limit", Formula = "1" }],
            Simulation = Pack.Simulation with
            {
                Triggers =
                [
                    (count ?? (rule => rule))(new() { Talent = "talent_party", Key = "ost_crowd", Kind = "count", AtLeast = 2 }),
                    change(new() { Talent = "talent_party", Key = "ost_mark", On = "hit", Kind = "buff", Duration = 15, NoRenew = true, ResetOn = "target_death",
                        LimitStat = "mark_limit", LimitBlocks = true, WhileKey = "ost_crowd", EndsWithGate = true, AnyKey = "ost_any" }),
                    .. more
                ]
            }
        };
        var loaded = PackValidator.Load(PackWriter.Write(With(rule => rule)));
        Assert.Empty(loaded.Diagnostics);
        var read = loaded.Compiled!.Pack.Simulation.Triggers[1];
        Assert.Equal(("ost_any", true, "ost_crowd"), (read.AnyKey, read.EndsWithGate, read.WhileKey));
        var written = System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span);
        Assert.DoesNotContain("anyKey", written, StringComparison.Ordinal);
        Assert.DoesNotContain("endsWithGate", written, StringComparison.Ordinal);
        void Refused(GamePack pack, string field) =>
            Assert.Contains(PackValidator.Validate(pack).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[1]." + field);
        // anyKey: on a limited buff, a true-only selector of its own that no rule turns on or gates on.
        Refused(With(rule => rule with { LimitStat = "", LimitBlocks = false }), "anyKey");
        Refused(With(rule => rule with { AnyKey = "ost_mark" }), "anyKey");
        Refused(With(rule => rule with { AnyKey = "headshot_mode" }), "anyKey");
        // A weapon talent's per-weapon copies would share it; and a key another row drives is refused.
        Refused(With(rule => rule with { Talent = "talent_killer" }, count => count with { Talent = "talent_killer" }), "anyKey");
        var pooled = With(rule => rule);
        Refused(pooled with { Simulation = pooled.Simulation with { Pools = [new() { Talent = "talent_party", Key = "ost_any" }] } }, "anyKey");
        Refused(With(rule => rule, more: new SimTriggerDefinition { Talent = "talent_killer", Key = "ost_any", On = "kill", Kind = "buff", Duration = 1 }), "anyKey");
        Refused(With(rule => rule, more: new SimTriggerDefinition { Talent = "talent_killer", Key = "overwatch_active", On = "kill", Kind = "buff", Duration = 1, WhileKey = "ost_any" }), "anyKey");
        // endsWithGate: a limited buff whose gate is a count's condition.
        Refused(With(rule => rule with { WhileKey = "" }), "endsWithGate");
        Refused(With(rule => rule with { LimitStat = "", LimitBlocks = false, AnyKey = "" }), "endsWithGate");
        // A count gate follows the group: no event, range or status; and the rule reading it takes no whileFull.
        Refused(With(rule => rule, count => count with { On = "reload" }), "whileKey");
        Refused(With(rule => rule, count => count with { On = "reload" }), "endsWithGate");
        Refused(With(rule => rule with { WhileFull = true }), "whileKey");
        // The count must be the gated rule's own talent's, so it runs wherever the rule does.
        Refused(With(rule => rule, count => count with { Talent = "talent_copier" }), "whileKey");
        Refused(With(rule => rule with { Kind = "status", Status = "burning", Duration = 3, NoRenew = false, LimitStat = "", LimitBlocks = false, AnyKey = "", EndsWithGate = false, ResetOn = "" }),
            "whileKey");
    }

    [Fact]
    public void RoamingMarksValidateAndRoundTrip()
    {
        // ADR 0061 stage 3c: a talent's mark on an enemy in reach (Agonizing Bite): two true-only selectors of its own, a factor stat, reaches
        // and times in bounds.
        GamePack With(Func<SimRoamingMark, SimRoamingMark> change, params SimRoamingMark[] more) => Pack with
        {
            Selectors = [.. Pack.Selectors, new() { ID = "bite_mark", Name = "Marked", Values = ["true"] }, new() { ID = "bite_crits", Name = "Crits", Values = ["true"] }],
            Simulation = Pack.Simulation with
            {
                RoamingMarks =
                [
                    change(new() { Talent = "talent_killer", Key = "bite_mark", Factor = Pack.Stats[0].ID, CritKey = "bite_crits", Near = 40, Far = 50, CritSeconds = 5,
                        SameDelay = 3, RemoveDelay = 0.2, Retry = 0.5 }),
                    .. more
                ]
            }
        };
        var loaded = PackValidator.Load(PackWriter.Write(With(row => row)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(With(row => row).Simulation.RoamingMarks[0], loaded.Compiled!.Pack.Simulation.RoamingMarks[0]);
        var written = System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span);
        Assert.DoesNotContain("roamingMarks", written, StringComparison.Ordinal);
        void Refused(GamePack pack, string field, string code = "bad-sim-roaming-mark") =>
            Assert.Contains(PackValidator.Validate(pack).Diagnostics, d => d.Code == code && d.Path == "simulation.roamingMarks[0]." + field);
        Refused(With(row => row with { Talent = "missing" }), "talent");
        // One row a talent; and two rows can't share a key.
        var twice = PackValidator.Validate(With(row => row, With(row => row).Simulation.RoamingMarks[0])).Diagnostics;
        Assert.Contains(twice, d => d.Code == "bad-sim-roaming-mark" && d.Path == "simulation.roamingMarks[1].talent");
        Assert.Contains(twice, d => d.Code == "bad-sim-roaming-mark" && d.Path == "simulation.roamingMarks[1].key");
        Refused(With(row => row with { Key = "headshot_mode" }), "key");
        Refused(With(row => row with { CritKey = "bite_mark" }), "critKey");
        Refused(With(row => row with { Key = "missing" }), "key");
        Refused(With(row => row with { Factor = "missing" }), "factor", "unknown-stat");
        // A key another row drives is refused.
        var pooled = With(row => row);
        Refused(pooled with { Simulation = pooled.Simulation with { Pools = [new() { Talent = "talent_party", Key = "bite_crits" }] } }, "critKey");
        Refused(With(row => row with { Near = 0 }), "far");
        Refused(With(row => row with { Near = 60 }), "far");
        Refused(With(row => row with { Far = double.PositiveInfinity }), "far");
        Refused(With(row => row with { CritSeconds = 0 }), "critSeconds");
        Refused(With(row => row with { Retry = 0 }), "critSeconds");
        Refused(With(row => row with { SameDelay = -1 }), "critSeconds");
        Refused(With(row => row with { RemoveDelay = 601 }), "critSeconds");
    }

    // Striker's shape (R169): a loss by the count every second, and a cap a gear talent raises.
    private static GamePack WithLoss(Func<SimTriggerDefinition, SimTriggerDefinition> change) => Pack with
    {
        Simulation = Pack.Simulation with
        {
            Triggers = [Pack.Simulation.Triggers[0], change(Pack.Simulation.Triggers[1] with { Duration = 0, Refresh = false, Decay = 0, LossEvery = 1,
                Loss = [new() { Above = 0, Amount = 1 }, new() { Above = 2, Amount = 3 }] })]
        }
    };

    // Virtuoso's shape (ADR 0039): a talent off weapons, whose kills alternate between two ranges, and its buff on one of the events.
    private static GamePack Alternating(Func<SimAlternation, SimAlternation> change, Func<SimTriggerDefinition, SimTriggerDefinition>? rule = null)
    {
        var buff = new SimTriggerDefinition { Talent = "talent_party", Key = "headshot_mode", Kind = "buff", On = SimAlternation.FarKill, Duration = 15, ResetOn = SimAlternation.Full };
        return Pack with
        {
            Simulation = Pack.Simulation with
            {
                Triggers = [.. Pack.Simulation.Triggers, rule?.Invoke(buff) ?? buff],
                Alternations = [change(new() { Talent = "talent_party", Range = 25, Threshold = "armor", Lockout = 15 })]
            }
        };
    }

    [Fact]
    public void AlternationsValidateAndRoundTrip()
    {
        var pack = Alternating(entry => entry);
        Assert.Empty(PackValidator.Validate(pack).Diagnostics);
        var read = PackValidator.Load(PackWriter.Write(pack)).Compiled!.Pack.Simulation;
        Assert.Equal(pack.Simulation.Alternations[0], Assert.Single(read.Alternations));
        Assert.Equal((SimAlternation.FarKill, SimAlternation.Full), (read.Triggers[2].On, read.Triggers[2].ResetOn));
        Assert.Contains("talent_party", read.RuleTalents);
        Assert.DoesNotContain("alternations", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
    }

    // Two stacks rules on one key, both within a range and assuming without a distance.
    private static GamePack Assumed(Func<SimTriggerDefinition, SimTriggerDefinition> first, Func<SimTriggerDefinition, SimTriggerDefinition> second)
    {
        var rule = Pack.Simulation.Triggers[1] with { On = "kill", Within = 15, AssumeWithoutDistance = true };
        return Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0], first(rule), second(rule with { On = "skill_kill" })] } };
    }

    [Fact]
    public void DistanceFallbacksStackDurationsAndBlastReachesRoundTrip()
    {
        // Hunter's Fury's shape (ADR 0039).
        var pack = Pack with
        {
            Simulation = Pack.Simulation with
            {
                Triggers = [Pack.Simulation.Triggers[0] with { Kind = "distance", On = "", Duration = 0, Within = 15, AssumeWithoutDistance = true },
                    Pack.Simulation.Triggers[1] with { On = "kill", Within = 15, AssumeWithoutDistance = true, Duration = 0, DurationStat = "armor", Refresh = true }],
                Blasts = [new() { Talent = Pack.Simulation.Triggers[1].Talent, On = "kill", WithinStat = "armor", Status = "disoriented", StatusDuration = 3, FixedDuration = true, TargetWithin = 15, WeaponOnly = true }]
            }
        };
        Assert.Empty(PackValidator.Validate(pack).Diagnostics);
        var read = PackValidator.Load(PackWriter.Write(pack)).Compiled!.Pack.Simulation;
        Assert.Equal((15d, true), (read.Triggers[0].Within, read.Triggers[0].AssumeWithoutDistance));
        Assert.Equal((15d, true, "armor", 0d), (read.Triggers[1].Within, read.Triggers[1].AssumeWithoutDistance, read.Triggers[1].DurationStat, read.Triggers[1].Duration));
        Assert.Equal((0d, "armor"), (read.Blasts[0].Within, read.Blasts[0].WithinStat));
        Assert.Equal((true, 15d, true), (read.Blasts[0].FixedDuration, read.Blasts[0].TargetWithin, read.Blasts[0].WeaponOnly));
        // Two rules on a key may assume together, and so may a buff.
        Assert.Empty(PackValidator.Validate(Assumed(rule => rule, rule => rule)).Diagnostics);
        Assert.Empty(PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Within = 15, AssumeWithoutDistance = true }, Pack.Simulation.Triggers[1]] } }).Diagnostics);
    }

    [Fact]
    public void LossesAndRaisedCapsValidateAndRoundTrip()
    {
        var pack = WithLoss(rule => rule with { Max = 1, MaxWith = new() { Talent = "talent_party", Max = 2 } });
        Assert.Empty(PackValidator.Validate(pack).Diagnostics);
        var rule = PackValidator.Load(PackWriter.Write(pack)).Compiled!.Pack.Simulation.Triggers[1];
        Assert.Equal(1, rule.LossEvery);
        Assert.Equal([(0, 1), (2, 3)], rule.Loss.Select(row => (row.Above, row.Amount)));
        Assert.Equal(new SimStackMax { Talent = "talent_party", Max = 2 }, rule.MaxWith);
        Assert.Equal((2, 1), (rule.HighestMax, (rule with { MaxWith = null }).HighestMax));
        var firing = WithLoss(shot => shot with { On = "shot", FiringEvery = 1 });
        Assert.Empty(PackValidator.Validate(firing).Diagnostics);
        Assert.Equal(1, PackValidator.Load(PackWriter.Write(firing)).Compiled!.Pack.Simulation.Triggers[1].FiringEvery);
        var written = System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span);
        Assert.DoesNotContain("loss", written, StringComparison.Ordinal);
        Assert.DoesNotContain("maxWith", written, StringComparison.Ordinal);
        Assert.DoesNotContain("firingEvery", written, StringComparison.Ordinal);
    }

    private static GamePack CountRule(SimTriggerDefinition rule, SimTriggerDefinition? other = null) => Pack with
    {
        NumericContextInputs = [.. Pack.NumericContextInputs, new() { ID = "foes", Name = "Foes", Min = 0, Max = 5, Step = 1 }],
        Selectors = [.. Pack.Selectors, new() { ID = "armed", Name = "Armed", Values = ["true"] }, new() { ID = "choice", Name = "Choice", Values = ["left", "right"] }],
        Simulation = Pack.Simulation with { Triggers = other is null ? [rule] : [rule, other] }
    };

    // A pack with an assumption that may follow the fight distance, as the enemy hit rate does (P12).
    private static GamePack DistancePack => Pack with
    { NumericContextInputs = [.. Pack.NumericContextInputs, new() { ID = "hit_rate", Name = "Hit rate", Min = 0, Max = 100, Step = 5, Default = 50, Section = "Talents" }] };

    private static SimArmorKit Kit => new() { Repair = 1, UseSeconds = 2.5, ExtendSeconds = 0.3, MaxUseSeconds = 4.9 };

    [Fact]
    public void AnArmorKitValidatesAndRoundTrips()
    {
        var pack = Pack with { Simulation = Pack.Simulation with { ArmorKit = Kit with { ReplacedByTalents = [Pack.Talents[0].ID] } } };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(pack.Simulation.ArmorKit!.UseSeconds, result.Compiled!.Pack.Simulation.ArmorKit!.UseSeconds);
        Assert.Equal(pack.Simulation.ArmorKit.ReplacedByTalents, result.Compiled.Pack.Simulation.ArmorKit!.ReplacedByTalents);
    }

    [Fact]
    public void AKitAbilityAndInstantKitValidateAndRoundTrip()
    {
        // ADR 0021: a replacing talent's ability on a cooldown stat, and the instant kit.
        var talent = Pack.Talents[0].ID;
        var pack = Pack with
        {
            Simulation = Pack.Simulation with
            {
                ArmorKit = Kit with { ReplacedByTalents = [talent], Abilities = [new() { Talent = talent, Cooldown = Pack.Stats[0].ID }], Instant = new() { Repair = 0.25, Cooldown = 5 } }
            }
        };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        var kit = result.Compiled!.Pack.Simulation.ArmorKit!;
        Assert.Equal((talent, Pack.Stats[0].ID), (Assert.Single(kit.Abilities).Talent, kit.Abilities[0].Cooldown));
        Assert.Equal((0.25, 5d), (kit.Instant!.Repair, kit.Instant.Cooldown));
        // Unset, neither is written.
        Assert.Empty(PackValidator.Load(PackWriter.Write(Pack with { Simulation = Pack.Simulation with { ArmorKit = Kit } })).Compiled!.Pack.Simulation.ArmorKit!.Abilities);
    }

    [Fact]
    public void ABonusArmorRowReadFromAFileIsAccepted()
    {
        // R127: rows read from a file carry their own empty lists, which a record compares by reference.
        var row = new SimTriggerDefinition { Talent = Pack.Talents[0].ID, Key = "rate", Kind = "bonus_armor" };
        var read = PackValidator.Load(PackWriter.Write(Rated with { Simulation = Rated.Simulation with { Triggers = [row] } }));
        Assert.Empty(read.Diagnostics);
        // Lists that are present but empty, as a file can write them, set no field.
        var empty = row with
        {
            Phases = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(new SimPhase[0]),
            Also = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(new SimGain[0]),
            WeaponTypes = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(new string[0]),
            AnyStatusExcept = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(new string[0]),
            WeaponTags = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(new string[0])
        };
        Assert.DoesNotContain(PackValidator.Validate(Rated with { Simulation = Rated.Simulation with { Triggers = [empty] } }).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-trigger");
        // Another field is still refused from a file.
        var tagged = PackValidator.Load(PackWriter.Write(Rated with { Simulation = Rated.Simulation with { Triggers = [row with { WeaponTags = ["mmr"] }] } }));
        Assert.Contains(tagged.Diagnostics, diagnostic => diagnostic.Code == "bad-sim-trigger" && diagnostic.Path == "simulation.triggers[0]");
    }

    [Fact]
    public void SkillsAsideAreCheckedAndRoundTrip()
    {
        // ADR 0022: a known skill, once, with no fight rule, and a one-line reason.
        var skill = Pack.ActiveSkills[0];
        var aside = new SimSkillAside { Skill = skill.ID, Why = "it marks enemies" };
        var ruled = Pack.Simulation.Skills.FirstOrDefault(rule => rule.Skill == skill.ID);
        GamePack With(params SimSkillAside[] rows) => Pack with
        {
            Simulation = Pack.Simulation with { Skills = [.. Pack.Simulation.Skills.Where(rule => rule != ruled)], SkillsAside = [.. rows] }
        };
        var result = PackValidator.Load(PackWriter.Write(With(aside)));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(aside, Assert.Single(result.Compiled!.Pack.Simulation.SkillsAside));
        int Errors(GamePack pack) => PackValidator.Validate(pack).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-skill-aside");
        Assert.Equal(1, Errors(With(aside with { Skill = "nothing" })));
        Assert.Equal(1, Errors(With(aside, aside)));
        Assert.Equal(1, Errors(With(aside with { Why = "" })));
        Assert.Equal(1, Errors(With(aside with { Why = "two\nlines" })));
        Assert.Equal(1, Errors(With(aside with { Why = new string('x', 201) })));
        // A skill with a fight rule doesn't step aside.
        Assert.NotNull(ruled);
        Assert.Equal(1, Errors(Pack with { Simulation = Pack.Simulation with { SkillsAside = [aside] } }));
    }

    [Fact]
    public void ASkillRulesRequiresIsCheckedAndRoundTrips()
    {
        // ADR 0027: a skill rule gated on known selector values, read once per fight, round-trips.
        var rule = Pack.Simulation.Skills.Single();
        GamePack With(SimSkillDefinition gated) => Pack with { Simulation = Pack.Simulation with { Skills = [gated] } };
        var gated = rule with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("headshot_mode", "headshot") };
        var loaded = PackValidator.Load(PackWriter.Write(With(gated)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(gated.RequiresContext, Assert.Single(loaded.Compiled!.Pack.Simulation.Skills).RequiresContext);
        // Without a gate nothing is written, so a pack without one is unchanged.
        Assert.Null(Assert.Single(PackValidator.Load(PackWriter.Write(With(rule))).Compiled!.Pack.Simulation.Skills).RequiresContext);
        int Errors(ImmutableDictionary<string, string> requires, SimSkillDefinition? on = null) => PackValidator.Validate(With((on ?? rule) with { RequiresContext = requires }))
            .Diagnostics.Count(diagnostic => diagnostic.Path.StartsWith("simulation.skills[0].requires", StringComparison.Ordinal));
        var none = ImmutableDictionary<string, string>.Empty;
        Assert.Equal(1, Errors(none.Add("nothing", "true")));
        Assert.Equal(1, Errors(none.Add("headshot_mode", "elbow")));
        Assert.Equal(1, Errors(none));
        // The fight context gates modifiers only, and a key a rule drives changes during the fight.
        Assert.Equal(1, Errors(none.Add(GamePack.FightContextSelector, GamePack.FightContextFight)));
        Assert.Equal(1, Errors(none.Add("overwatch_active", "true")));
        // A shield is placed by the fight's own scheduler.
        Assert.Equal(1, Errors(none.Add("headshot_mode", "headshot"), rule with { Shield = "damage", Rate = "", Window = "", Impact = "" }));
        // A headshot cycle's key and the cover a cover cycle holds change during a fight too.
        ImmutableArray<SelectorDefinition> flags = [.. Pack.Selectors, new() { ID = "lit", Name = "Lit", Values = ["true"] }, new() { ID = "in_cover", Name = "In cover", Values = ["true"] },
            new() { ID = "full_armor", Name = "At full armor", Values = ["true"] }];
        int FightErrors(string key, ImmutableArray<SimHeadshotCycle> cycles) => PackValidator.Validate(Pack with
        {
            Selectors = flags,
            Simulation = Pack.Simulation with { Skills = [rule with { RequiresContext = none.Add(key, "true") }], HeadshotCycles = cycles }
        }).Diagnostics.Count(diagnostic => diagnostic.Path.StartsWith("simulation.skills[0].requires", StringComparison.Ordinal));
        Assert.Equal(0, FightErrors("lit", []));
        Assert.Equal(1, FightErrors("lit", [new() { Talent = "talent_killer", Key = "lit" }]));
        Assert.Equal(1, FightErrors("in_cover", []));
        // So does full armor (ADR 0050), and a Decoy draw's key (ADR 0053).
        Assert.Equal(1, FightErrors("full_armor", []));
        Assert.Equal(1, PackValidator.Validate(Pack with
        {
            Selectors = flags,
            Simulation = Pack.Simulation with { Skills = [rule with { RequiresContext = none.Add("lit", "true") }], DecoyDraws = [new() { Talent = "talent_killer", Key = "lit" }] }
        }).Diagnostics.Count(diagnostic => diagnostic.Path.StartsWith("simulation.skills[0].requires", StringComparison.Ordinal)));
    }

    [Fact]
    public void ASkillRulesTargetsIsCheckedAndRoundTrips()
    {
        // ADR 0027: an impact on several distinct enemies names an output, with no impacts, area, status or rate beside it.
        var rule = Pack.Simulation.Skills.Single() with { Rate = "", Window = "", Cooldown = "duration" };
        GamePack With(SimSkillDefinition row) => Pack with { Simulation = Pack.Simulation with { Skills = [row] } };
        var targeted = rule with { Targets = "damage" };
        var loaded = PackValidator.Load(PackWriter.Write(With(targeted)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal("damage", Assert.Single(loaded.Compiled!.Pack.Simulation.Skills).Targets);
        int Errors(SimSkillDefinition row) => PackValidator.Validate(With(row)).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-skill");
        Assert.Equal(1, Errors(targeted with { Targets = "nothing" }));
        Assert.Equal(1, Errors(targeted with { Impacts = "damage" }));
        Assert.Equal(1, Errors(targeted with { Status = "burning", Window = "duration" }));
        Assert.Equal(1, Errors(targeted with { Rate = "dps", Window = "duration" }));
        Assert.True(Errors(targeted with { Impact = "", Rate = "dps", Window = "duration" }) >= 1);
    }

    [Fact]
    public void ASkillRulesImpactRepairAndEndDelayAreCheckedAndRoundTrip()
    {
        // ADR 0028: a repair per impact names an output beside an impact; an end delay needs a cooldown from the use's end.
        var rule = Pack.Simulation.Skills.Single() with { CooldownFromEnd = true };
        GamePack With(SimSkillDefinition row) => Pack with { Simulation = Pack.Simulation with { Skills = [row] } };
        var leech = rule with { ImpactRepair = "damage", EndDelay = 2 };
        var loaded = PackValidator.Load(PackWriter.Write(With(leech)));
        Assert.Empty(loaded.Diagnostics);
        var back = Assert.Single(loaded.Compiled!.Pack.Simulation.Skills);
        Assert.Equal(("damage", 2d), (back.ImpactRepair, back.EndDelay));
        int Errors(SimSkillDefinition row) => PackValidator.Validate(With(row)).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-skill");
        Assert.Equal(1, Errors(leech with { ImpactRepair = "nothing" }));
        Assert.Equal(1, Errors(leech with { Impact = "" }));
        // Impacts landing together would repair once for them all.
        Assert.Equal(1, Errors(leech with { Impacts = "damage" }));
        Assert.Equal(0, Errors(leech with { Impacts = "damage", ImpactInterval = "duration" }));
        Assert.Equal(1, Errors(leech with { CooldownFromEnd = false }));
        Assert.Equal(1, Errors(leech with { EndDelay = -1 }));
        Assert.Equal(1, Errors(leech with { EndDelay = SimSkillDefinition.MaximumEndDelay + 1 }));
        Assert.Equal(1, Errors(leech with { EndDelay = double.NaN }));
    }

    [Fact]
    public void AChargingRuleAndItsSkillsTriggerAreCheckedAndRoundTrip()
    {
        // ADR 0031: a buff hive's rule times its charges as a repair skill's, with chargeFor; the skill alone owns a buff rule gaining on
        // skill_charge.
        var rule = Pack.Simulation.Skills.Single();
        var charge = new SimSkillDefinition
        {
            Skill = rule.Skill,
            ChargeFor = "duration",
            RepairEvery = 0.2,
            RepairLag = 0.35,
            RepairCount = "damage",
            Window = "duration",
            Cooldown = rule.Cooldown,
            CooldownFromEnd = true,
            EndDelay = 2
        };
        var stim = new SimTriggerDefinition { Talent = rule.Skill, Kind = "buff", Key = "stim_on", On = "skill_charge", Duration = 5 };
        GamePack With(SimSkillDefinition row, params SimTriggerDefinition[] triggers) => Pack with
        {
            Selectors = [.. Pack.Selectors, new() { ID = "stim_on", Name = "Stim", Values = ["true"] }],
            Simulation = Pack.Simulation with { Skills = [row], Triggers = [.. Pack.Simulation.Triggers, .. triggers] }
        };
        var loaded = PackValidator.Load(PackWriter.Write(With(charge, stim)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal("duration", Assert.Single(loaded.Compiled!.Pack.Simulation.Skills).ChargeFor);
        int Errors(SimSkillDefinition row, params SimTriggerDefinition[] triggers) =>
            PackValidator.Validate(With(row, triggers)).Diagnostics.Count(diagnostic => diagnostic.Code is "bad-sim-skill" or "bad-sim-trigger");
        // No armor wait is needed; a repair, an armor share or a cloud isn't a charge's.
        Assert.Contains(PackValidator.Validate(With(charge with { Repair = "damage", UseArmorBelow = 1 }, stim)).Diagnostics, diagnostic => diagnostic.Message == "A rule repairs or charges, not both");
        Assert.Equal(1, Errors(charge with { RepairBelow = 0.9 }, stim));
        Assert.Equal(1, Errors(charge with { RepairCloud = "duration" }, stim));
        Assert.Equal(1, Errors(charge with { ChargeFor = "nothing" }, stim));
        // A skill's rule must be a buff on skill_charge, of a skill that charges; only a skill's rule gains on skill_charge.
        Assert.Equal(1, Errors(charge, stim with { Kind = "stacks", Max = 2 }));
        Assert.Equal(1, Errors(charge, stim with { On = "hit" }));
        Assert.Equal(1, Errors(charge with { ChargeFor = "", RepairEvery = 0, RepairLag = 0, RepairCount = "", Impact = "damage", Window = "", CooldownFromEnd = false, EndDelay = 0 }, stim));
        var talent = Pack.Talents.First().ID;
        Assert.Equal(1, Errors(charge, stim, stim with { Talent = talent, Key = "stim_on" }));
        // Nor as another gain, or to end, reset or consume a talent's rule; and a charge doesn't wait for armor.
        Assert.Equal(1, Errors(charge, stim, stim with { Talent = talent, On = "kill", Also = [new() { On = "skill_charge" }] }));
        Assert.Equal(1, Errors(charge, stim, stim with { Talent = talent, On = "kill", ResetOn = "skill_charge" }));
        Assert.Equal(1, Errors(charge with { UseArmorBelow = 1 }, stim));
        // A hive charging skills (ADR 0031): chargeSkills needs chargeFor, and refresh needs chargeSkills; both round-trip.
        var artificer = PackValidator.Load(PackWriter.Write(With(charge with { ChargeSkills = true, Refresh = "duration" }, stim)));
        Assert.Empty(artificer.Diagnostics);
        var read = Assert.Single(artificer.Compiled!.Pack.Simulation.Skills);
        Assert.True(read.ChargeSkills);
        Assert.Equal("duration", read.Refresh);
        Assert.Equal(1, Errors(charge with { Refresh = "duration" }, stim));
        // Holstered pulses (stage 2c): holsteredEvery needs chargeSkills and a span; holsteredLag needs holsteredEvery.
        var pulsing = PackValidator.Load(PackWriter.Write(With(charge with { ChargeSkills = true, HolsteredEvery = 0.5, HolsteredLag = 5 }, stim)));
        Assert.Empty(pulsing.Diagnostics);
        Assert.Equal(5, Assert.Single(pulsing.Compiled!.Pack.Simulation.Skills).HolsteredLag);
        Assert.Equal(1, Errors(charge with { HolsteredEvery = 0.5 }, stim));
        Assert.Equal(1, Errors(charge with { ChargeSkills = true, HolsteredEvery = 11 }, stim));
        Assert.Equal(1, Errors(charge with { ChargeSkills = true, HolsteredLag = 5 }, stim));
        // A hive is holstered from its cooldown's start: one whose cooldown runs from its use, or with charges, can't pulse; nor faster
        // than every 0.05 s.
        string[] Messages(SimSkillDefinition row) => [.. PackValidator.Validate(With(row, stim)).Diagnostics.Select(diagnostic => diagnostic.Message)];
        const string pulseRule = "holsteredEvery needs chargeSkills, cooldownFromEnd and no stock, and is 0.05 up to 10 s";
        Assert.Contains(pulseRule, Messages(charge with { ChargeSkills = true, HolsteredEvery = 0.5, CooldownFromEnd = false }));
        Assert.Contains(pulseRule, Messages(charge with { ChargeSkills = true, HolsteredEvery = 0.5, Stock = "damage" }));
        Assert.Contains(pulseRule, Messages(charge with { ChargeSkills = true, HolsteredEvery = 0.01 }));
        Assert.Contains(pulseRule, Messages(charge with { ChargeSkills = true, HolsteredEvery = double.NaN }));
        Assert.Equal(1, Errors(charge with { ChargeSkills = true, HolsteredEvery = 0.5, HolsteredLag = 11 }, stim));
        Assert.Equal(1, Errors(charge with { ChargeSkills = true, Refresh = "nothing" }, stim));
        Assert.Contains(PackValidator.Validate(With(charge with { ChargeFor = "", ChargeSkills = true, RepairEvery = 0, RepairLag = 0, RepairCount = "", Impact = "damage", Window = "", CooldownFromEnd = false, EndDelay = 0 })).Diagnostics,
            diagnostic => diagnostic.Message == "chargeSkills needs chargeFor");
    }

    [Fact]
    public void ASkillOutRuleIsChecked()
    {
        // ADR 0032: a skill with a window owns a buff on skill_out, held for its use, with no duration; nothing else gains on it.
        var rule = Pack.Simulation.Skills.Single();
        var held = new SimSkillDefinition { Skill = rule.Skill, Window = "duration", Cooldown = rule.Cooldown, CooldownFromEnd = true };
        var buff = new SimTriggerDefinition { Talent = rule.Skill, Kind = "buff", Key = "out_on", On = "skill_out" };
        GamePack With(SimSkillDefinition row, params SimTriggerDefinition[] triggers) => Pack with
        {
            Selectors = [.. Pack.Selectors, new() { ID = "out_on", Name = "Out", Values = ["true"] }],
            Simulation = Pack.Simulation with { Skills = [row], Triggers = [.. Pack.Simulation.Triggers, .. triggers] }
        };
        Assert.Empty(PackValidator.Load(PackWriter.Write(With(held, buff))).Diagnostics);
        int Errors(SimSkillDefinition row, params SimTriggerDefinition[] triggers) =>
            PackValidator.Validate(With(row, triggers)).Diagnostics.Count(diagnostic => diagnostic.Code is "bad-sim-skill" or "bad-sim-trigger");
        // Without its skill_out buff, a window alone is no skill rule.
        Assert.Equal(1, Errors(held));
        Assert.Equal(1, Errors(held, buff with { Duration = 5 }));
        Assert.Equal(1, Errors(held with { Window = "", Impact = "damage" }, buff));
        var talent = Pack.Talents.First().ID;
        Assert.Equal(1, Errors(held, buff, buff with { Talent = talent, Key = "out_on", On = "kill", ResetOn = "skill_out", Duration = 5 }));
        Assert.Equal(1, Errors(held, buff, buff with { Talent = talent, Key = "out_on", On = "kill", Also = [new() { On = "skill_out" }], Duration = 5 }));
        Assert.Equal(1, Errors(held, buff with { Kind = "stacks", Max = 2, Duration = 5 }));
        // Held while out: nothing gates, spaces or ends it; not on a repair rule, nor one whose effects start late.
        Assert.Equal(1, Errors(held, buff with { ConsumeOn = "target_death" }));
        Assert.Equal(1, Errors(held, buff with { Chance = 0.5 }));
        // A refill of the weapon put away on swaps (ADR 0033) goes on a skill_out buff alone, and round-trips.
        Assert.Equal(0, Errors(held, buff with { RefillOnSwap = true }));
        Assert.True(Assert.Single(PackValidator.Load(PackWriter.Write(With(held, buff with { RefillOnSwap = true }))).Compiled!.Pack.Simulation.Triggers, rule => rule.On == "skill_out").RefillOnSwap);
        bool RefillError(params SimTriggerDefinition[] triggers) =>
            PackValidator.Validate(With(held, triggers)).Diagnostics.Any(diagnostic => diagnostic.Path.EndsWith(".refillOnSwap", StringComparison.Ordinal));
        var talentRule = new SimTriggerDefinition { Talent = talent, Kind = "buff", Key = "talent_on", On = "kill", Duration = 5 };
        Assert.Equal(0, Errors(held, buff, talentRule));
        Assert.True(RefillError(buff, talentRule with { RefillOnSwap = true }));
        // On stacks it needs weapon tags (ADR 0040).
        Assert.True(RefillError(buff, Pack.Simulation.Triggers[1] with { RefillOnSwap = true }));
        // Nor with another rule holding its key.
        Assert.True(RefillError(buff with { RefillOnSwap = true }, talentRule with { Key = "out_on" }));
        Assert.Contains(PackValidator.Validate(With(held with { ImpactDelay = 1, CooldownFromEnd = false }, buff)).Diagnostics,
            diagnostic => diagnostic.Code == "bad-sim-trigger" && diagnostic.Message.StartsWith("Only a skill owns a trigger rule", StringComparison.Ordinal));
    }

    [Fact]
    public void ADecoyRuleIsCheckedAndRoundTrips()
    {
        // ADR 0034: a skill drawing fire holds a window and a cooldown, and draws hits on its health, dealing nothing.
        var rule = Pack.Simulation.Skills.Single();
        var decoy = new SimSkillDefinition { Skill = rule.Skill, Window = "duration", Cooldown = rule.Cooldown, CooldownFromEnd = true, DecoyHealth = "damage" };
        GamePack With(SimSkillDefinition row) => Pack with { Simulation = Pack.Simulation with { Skills = [row] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(decoy)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal("damage", Assert.Single(loaded.Compiled!.Pack.Simulation.Skills).DecoyHealth);
        bool Refused(SimSkillDefinition row) => PackValidator.Validate(With(row)).Diagnostics.Any(diagnostic => diagnostic.Path.EndsWith(".decoyHealth", StringComparison.Ordinal));
        Assert.True(Refused(decoy with { Window = "" }));
        Assert.True(Refused(decoy with { Impact = "damage" }));
        Assert.True(Refused(decoy with { Stock = "damage" }));
        Assert.True(Refused(decoy with { CooldownFromEnd = false }));
        Assert.True(Refused(decoy with { Cooldown = "" }));
        Assert.True(Refused(decoy with { Rate = "damage" }));
        Assert.True(Refused(decoy with { ImpactDelay = 1 }));
        Assert.True(Refused(decoy with { Area = "duration" }));
        Assert.True(Refused(decoy with { UseArmorBelow = 1 }));
        // Its health names an output the skill has.
        Assert.Contains(PackValidator.Validate(With(decoy with { DecoyHealth = "nothing" })).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-skill");
    }

    [Fact]
    public void AZonesRuleIsCheckedAndRoundTrips()
    {
        // ADR 0036: a skill marking zones holds a window and a cooldown, and names its outputs, stats and a free selector.
        var rule = Pack.Simulation.Skills.Single();
        var zones = new SimSkillZones { Count = "duration", Health = "damage", Factor = "damage", Share = "armor", Multiplier = "total_damage", Key = "zone_marked" };
        var marking = new SimSkillDefinition { Skill = rule.Skill, Window = "duration", Cooldown = rule.Cooldown, CooldownAfter = 5, Zones = zones };
        GamePack With(SimSkillDefinition row) => Pack with
        {
            Selectors = [.. Pack.Selectors, new() { ID = "zone_marked", Name = "Marked", Values = ["true"] }],
            Simulation = Pack.Simulation with { Skills = [row] }
        };
        var loaded = PackValidator.Load(PackWriter.Write(With(marking)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(zones, Assert.Single(loaded.Compiled!.Pack.Simulation.Skills).Zones);
        // The factor and key may be left out.
        Assert.Empty(PackValidator.Validate(With(marking with { Zones = zones with { Factor = "", Key = "" } })).Diagnostics);
        bool Refused(SimSkillDefinition row, string at = ".zones") => PackValidator.Validate(With(row)).Diagnostics.Any(diagnostic => diagnostic.Path.EndsWith(at, StringComparison.Ordinal));
        Assert.True(Refused(marking with { Window = "" }));
        Assert.True(Refused(marking with { Cooldown = "" }));
        Assert.True(Refused(marking with { Impact = "damage" }));
        Assert.True(Refused(marking with { Rate = "damage" }));
        Assert.True(Refused(marking with { Stock = "damage" }));
        Assert.True(Refused(marking with { ImpactDelay = 1 }));
        Assert.True(Refused(marking with { Area = "duration" }));
        Assert.True(Refused(marking with { DecoyHealth = "damage" }));
        Assert.True(Refused(marking with { Zones = zones with { Count = "" } }));
        Assert.True(Refused(marking with { Zones = zones with { Health = "nothing" } }));
        Assert.True(Refused(marking with { Zones = zones with { Factor = "nothing" } }));
        Assert.True(Refused(marking with { Zones = zones with { Share = "nothing" } }, ".zones.share"));
        Assert.True(Refused(marking with { Zones = zones with { Multiplier = "" } }, ".zones.multiplier"));
        Assert.True(Refused(marking with { Zones = zones with { Key = "nothing" } }, ".zones.key"));
        // The key is true-only, and gates no trigger or skill, since a gate is read once and the mark sets it as it goes.
        GamePack Valued(params string[] values) => With(marking) with { Selectors = [.. Pack.Selectors, new() { ID = "zone_marked", Name = "Marked", Values = [.. values] }] };
        Assert.Contains(PackValidator.Validate(Valued("true", "off")).Diagnostics, diagnostic => diagnostic.Path.EndsWith(".zones.key", StringComparison.Ordinal));
        var gate = Map("zone_marked", "true");
        Assert.True(Refused(marking with { RequiresContext = gate }, ".requires.zone_marked"));
        var gated = With(marking) with { Simulation = With(marking).Simulation with { Triggers = [new() { Talent = "talent_killer", Key = Pack.Simulation.Triggers[0].Key, Kind = "buff", On = "kill", Duration = 5, RequiresContext = gate }] } };
        Assert.Contains(PackValidator.Validate(gated).Diagnostics, diagnostic => diagnostic.Path.EndsWith(".requires.zone_marked", StringComparison.Ordinal));
        // Nor does its use hold a skill_out buff.
        var holding = With(marking) with { Simulation = With(marking).Simulation with { Triggers = [new() { Talent = rule.Skill, Key = Pack.Simulation.Triggers[0].Key, Kind = "buff", On = "skill_out" }] } };
        Assert.Contains(PackValidator.Validate(holding).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-trigger");
        // Nor a key a trigger rule holds, but a buff on each enemy (ADR 0038).
        var pulsing = With(marking) with { Simulation = With(marking).Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Key = "zone_marked", On = "headshot", ResetOn = "target_death" }, Pack.Simulation.Triggers[1] with { WhileKey = "zone_marked" }] } };
        Assert.Empty(PackValidator.Validate(pulsing).Diagnostics);
        Assert.Equal("zone_marked", PackValidator.Load(PackWriter.Write(pulsing)).Compiled!.Pack.Simulation.Triggers[1].WhileKey);
        var triggered = With(marking) with { Simulation = With(marking).Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Key = "zone_marked" }] } };
        Assert.Contains(PackValidator.Validate(triggered).Diagnostics, diagnostic => diagnostic.Path.EndsWith(".zones.key", StringComparison.Ordinal));
        // One skill marks zones.
        var second = Pack.ActiveSkills.First(skill => skill.ID == rule.Skill) with { ID = "second_marker" };
        var both = With(marking) with
        {
            ActiveSkills = [.. Pack.ActiveSkills, second],
            Simulation = Pack.Simulation with { Skills = [marking, marking with { Skill = second.ID }] }
        };
        Assert.Contains(PackValidator.Validate(both).Diagnostics, diagnostic => diagnostic.Message == "Only one skill marks zones");
    }

    [Fact]
    public void AReviveRuleIsCheckedAndRoundTrips()
    {
        // ADR 0037: a skill reviving its user holds a window and a cooldown from its end, and names its outputs.
        var rule = Pack.Simulation.Skills.Single();
        var revive = new SimSkillRevive { Armor = "damage", Seconds = "duration", PoolShare = 0.5, DamageTaken = 0.5, BleedSeconds = 45, ImmuneSeconds = 5, EndAfter = 4 };
        var reviving = new SimSkillDefinition { Skill = rule.Skill, Window = "duration", Cooldown = rule.Cooldown, CooldownFromEnd = true, Revive = revive };
        GamePack With(SimSkillDefinition row) => Pack with { Simulation = Pack.Simulation with { Skills = [row], Triggers = [] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(reviving)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(revive, Assert.Single(loaded.Compiled!.Pack.Simulation.Skills).Revive);
        Assert.Empty(PackValidator.Validate(With(reviving with { Revive = revive with { ImmuneSeconds = 0, EndAfter = 0 } })).Diagnostics);
        bool Refused(SimSkillDefinition row) => PackValidator.Validate(With(row)).Diagnostics.Any(diagnostic => diagnostic.Path.EndsWith(".revive", StringComparison.Ordinal));
        Assert.True(Refused(reviving with { Window = "" }));
        Assert.True(Refused(reviving with { Cooldown = "" }));
        Assert.True(Refused(reviving with { CooldownFromEnd = false }));
        Assert.True(Refused(reviving with { Impact = "damage" }));
        Assert.True(Refused(reviving with { Rate = "damage" }));
        Assert.True(Refused(reviving with { Stock = "damage" }));
        Assert.True(Refused(reviving with { DecoyHealth = "damage" }));
        Assert.True(Refused(reviving with { Zones = new() }));
        Assert.True(Refused(reviving with { Revive = revive with { Armor = "" } }));
        Assert.True(Refused(reviving with { Revive = revive with { Seconds = "nothing" } }));
        Assert.True(Refused(reviving with { Revive = revive with { PoolShare = 0 } }));
        Assert.True(Refused(reviving with { Revive = revive with { PoolShare = 1.1 } }));
        Assert.True(Refused(reviving with { Revive = revive with { DamageTaken = 0 } }));
        Assert.True(Refused(reviving with { Revive = revive with { BleedSeconds = 0 } }));
        Assert.True(Refused(reviving with { Revive = revive with { ImmuneSeconds = -1 } }));
        Assert.True(Refused(reviving with { Revive = revive with { EndAfter = 61 } }));
        // Nor does its use hold a skill_out buff.
        var holding = With(reviving) with { Simulation = With(reviving).Simulation with { Triggers = [new() { Talent = rule.Skill, Key = Pack.Simulation.Triggers[0].Key, Kind = "buff", On = "skill_out" }] } };
        Assert.Contains(PackValidator.Validate(holding).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-trigger");
        // One skill revives its user.
        var second = Pack.ActiveSkills.First(skill => skill.ID == rule.Skill) with { ID = "second_reviver" };
        var both = With(reviving) with
        {
            ActiveSkills = [.. Pack.ActiveSkills, second],
            Simulation = Pack.Simulation with { Skills = [reviving, reviving with { Skill = second.ID }] }
        };
        Assert.Contains(PackValidator.Validate(both).Diagnostics, diagnostic => diagnostic.Message == "Only one skill revives its user");
    }

    [Fact]
    public void ARepairRuleIsCheckedAndRoundTrips()
    {
        // ADR 0030: a repair skill's rule repairs and deals nothing, waits for armor, and checks through a window with a cooldown.
        var rule = Pack.Simulation.Skills.Single();
        GamePack With(SimSkillDefinition row) => Pack with { Simulation = Pack.Simulation with { Skills = [row] } };
        var repair = new SimSkillDefinition
        {
            Skill = rule.Skill,
            Repair = "damage",
            RepairEvery = 0.2,
            RepairLag = 1.55,
            RepairBelow = 0.9,
            RepairCount = "damage",
            RepairCloud = "duration",
            Window = "duration",
            Cooldown = rule.Cooldown,
            CooldownFromEnd = true,
            EndDelay = 2,
            UseArmorBelow = 1
        };
        var loaded = PackValidator.Load(PackWriter.Write(With(repair)));
        Assert.Empty(loaded.Diagnostics);
        var back = Assert.Single(loaded.Compiled!.Pack.Simulation.Skills);
        Assert.Equal(("damage", 0.2, 1.55, 0.9, "damage", "duration"), (back.Repair, back.RepairEvery, back.RepairLag, back.RepairBelow, back.RepairCount, back.RepairCloud));
        int Errors(SimSkillDefinition row) => PackValidator.Validate(With(row)).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-skill");
        Assert.Equal(0, Errors(repair with { RepairLag = 0, RepairBelow = 0, RepairCount = "", RepairCloud = "" }));
        // A repair may be read live (the owner's call after R151, for the Fixer).
        Assert.Equal(0, Errors(repair with { RateRead = "live" }));
        Assert.Equal(1, Errors(repair with { RateRead = "deploy" }));
        Assert.Equal(1, Errors(repair with { Repair = "nothing" }));
        Assert.Equal(1, Errors(repair with { UseArmorBelow = 0 }));
        Assert.Equal(1, Errors(repair with { RepairEvery = 0 }));
        Assert.Equal(1, Errors(repair with { RepairEvery = SimSkillDefinition.MaximumRepairEvery + 1 }));
        Assert.Equal(1, Errors(repair with { RepairLag = -1 }));
        Assert.Equal(1, Errors(repair with { RepairBelow = 1.5 }));
        Assert.Equal(1, Errors(repair with { RepairCloud = "nothing" }));
        // Its end comes from its repairs: no delayed use or cooldown after it, and no count with charges.
        Assert.Equal(1, Errors(repair with { CooldownFromEnd = false, EndDelay = 0, CooldownAfter = 5 }));
        Assert.True(Errors(repair with { ImpactDelay = 1 }) >= 1);
        Assert.Equal(1, Errors(repair with { CooldownFromEnd = false, EndDelay = 0, Stock = "damage", StockInterval = 1 }));
        Assert.Equal(0, Errors(repair with { CooldownFromEnd = false, EndDelay = 0, RepairCount = "", Stock = "damage", StockInterval = 1 }));
        // It deals nothing, and it needs a window and a cooldown.
        Assert.True(Errors(repair with { Impact = "damage" }) >= 1);
        Assert.Equal(1, Errors(repair with { Window = "" }));
        Assert.Equal(1, Errors(repair with { Cooldown = "" }));
        // Its timing fields need it (and without it the rule deals nothing at all, which is refused too).
        Assert.Contains(PackValidator.Validate(With(repair with { Repair = "" })).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-skill" && diagnostic.Path == "simulation.skills[0].repair");
    }

    [Fact]
    public void ASkillRulesRepairDelayAndArmorWaitAreCheckedAndRoundTrip()
    {
        // ADR 0030: a repair landing after its impact needs that repair; a skill used below an armor share takes a share up to 1.
        var rule = Pack.Simulation.Skills.Single() with { CooldownFromEnd = true };
        GamePack With(SimSkillDefinition row) => Pack with { Simulation = Pack.Simulation with { Skills = [row] } };
        var leech = rule with { ImpactRepair = "damage", RepairDelay = 1.2, UseArmorBelow = 1 };
        var loaded = PackValidator.Load(PackWriter.Write(With(leech)));
        Assert.Empty(loaded.Diagnostics);
        var back = Assert.Single(loaded.Compiled!.Pack.Simulation.Skills);
        Assert.Equal((1.2, 1d), (back.RepairDelay, back.UseArmorBelow));
        int Errors(SimSkillDefinition row) => PackValidator.Validate(With(row)).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-skill");
        Assert.Equal(0, Errors(leech with { UseArmorBelow = 0.9 }));
        Assert.Equal(1, Errors(leech with { ImpactRepair = "" }));
        Assert.Equal(1, Errors(leech with { RepairDelay = -1 }));
        Assert.Equal(1, Errors(leech with { RepairDelay = SimSkillDefinition.MaximumUseDelay + 1 }));
        Assert.Equal(1, Errors(leech with { RepairDelay = double.NaN }));
        Assert.Equal(1, Errors(leech with { UseArmorBelow = -0.5 }));
        Assert.Equal(1, Errors(leech with { UseArmorBelow = 1.5 }));
        Assert.Equal(1, Errors(leech with { UseArmorBelow = double.PositiveInfinity }));
    }

    [Fact]
    public void ASkillRulesArmorOnlyDelaysAndCooldownAfterAreCheckedAndRoundTrip()
    {
        // ADR 0029: an armor-only impact, a delay from the use (longer beyond a distance), and a cooldown starting after the use.
        var rule = Pack.Simulation.Skills.Single();
        GamePack With(SimSkillDefinition row) => Pack with { Simulation = Pack.Simulation with { Skills = [row] } };
        var howl = rule with { ArmorOnly = true, ImpactDelay = 0.7, FarImpactDelay = 1.2, FarFrom = 12.5, CooldownAfter = 1.2 };
        var loaded = PackValidator.Load(PackWriter.Write(With(howl)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(howl, Assert.Single(loaded.Compiled!.Pack.Simulation.Skills));
        int Errors(SimSkillDefinition row) => PackValidator.Validate(With(row)).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-skill");
        Assert.Equal(1, Errors(howl with { Impact = "", Rate = "dps" }) - Errors(rule with { Impact = "", Rate = "dps" }));
        Assert.Equal(1, Errors(howl with { ImpactDelay = -1, FarImpactDelay = 0, FarFrom = 0 }));
        Assert.Equal(1, Errors(howl with { CooldownAfter = SimSkillDefinition.MaximumUseDelay + 1 }));
        Assert.Equal(1, Errors(howl with { FarFrom = 0 }));
        Assert.Equal(1, Errors(howl with { FarImpactDelay = 0 }));
        // cooldownAfter is for a cooldown from the use, and nothing delayed goes with one from the end: both say so.
        Assert.Equal(2, Errors(howl with { ImpactDelay = 0, FarImpactDelay = 0, FarFrom = 0, CooldownFromEnd = true }));
        // A delay with a cooldown from the use's end would start the cooldown before the effects land.
        Assert.Equal(1, Errors(howl with { CooldownAfter = 0, CooldownFromEnd = true }));
    }

    [Fact]
    public void ASkillRulesLineAndReachAreCheckedAndRoundTrip()
    {
        // ADR 0070: spaced impacts along the line, each with an area, the use ending after its delayed impacts land (the Bombardier Drone);
        // and impacts landing together on each enemy within reach (the Shrapnel Trap's stuck mines).
        var rule = Pack.Simulation.Skills.Single() with { Rate = "", Window = "" };
        GamePack With(SimSkillDefinition row) => Pack with { Simulation = Pack.Simulation with { Skills = [row] } };
        var bombs = rule with
        {
            Impacts = "damage",
            ImpactInterval = "duration",
            ImpactSpacing = "duration",
            Area = "duration",
            ImpactDelay = 0.5,
            CooldownFromEnd = true,
            EndDelay = 0.75
        };
        var mines = rule with
        {
            Impacts = "damage",
            ImpactsWithin = "duration",
            Area = "duration",
            ImpactDelay = 1.75
        };
        // A trap lasting after its mines land, its cooldown from its end.
        var trap = mines with { CooldownFromEnd = true, EndDelay = 2, Lasts = "duration" };
        // And one ending sooner when its mines take its capacity.
        var full = trap with { Capacity = "damage", FullEnd = 2.6 };
        foreach (var row in new[] { bombs, mines, trap, full })
        {
            var loaded = PackValidator.Load(PackWriter.Write(With(row)));
            Assert.Empty(loaded.Diagnostics);
            Assert.Equal(row, Assert.Single(loaded.Compiled!.Pack.Simulation.Skills));
        }
        int Errors(SimSkillDefinition row, string field) => PackValidator.Validate(With(row)).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-skill" && diagnostic.Path.EndsWith(field, StringComparison.Ordinal));
        Assert.Equal(1, Errors(bombs with { Area = "", AreaFull = "" }, ".impactSpacing"));
        Assert.Equal(1, Errors(bombs with { ImpactInterval = "" }, ".impactSpacing"));
        Assert.Equal(1, Errors(bombs with { Status = "burning" }, ".impactSpacing"));
        Assert.Equal(1, Errors(bombs with { ImpactsWithin = "duration" }, ".impactSpacing"));
        Assert.Equal(1, Errors(bombs with { ImpactSpacing = "missing" }, "]"));
        Assert.Equal(1, Errors(mines with { ImpactInterval = "duration" }, ".impactsWithin"));
        Assert.Equal(1, Errors(mines with { Rate = "dps", Window = "duration" }, ".impactsWithin"));
        Assert.Equal(1, Errors(mines with { Targets = "damage", Area = "" }, ".impactsWithin"));
        Assert.Equal(1, Errors(mines with { Lasts = "duration" }, ".lasts"));
        Assert.Equal(1, Errors(trap with { Window = "duration" }, ".lasts"));
        Assert.Equal(1, Errors(trap with { Impact = "", Impacts = "", ImpactsWithin = "", Area = "", Rate = "dps", Window = "duration", ImpactDelay = 0 }, ".lasts"));
        Assert.Equal(1, Errors(trap with { Lasts = "missing" }, "]"));
        Assert.Equal(1, Errors(full with { FullEnd = 0 }, ".capacity"));
        Assert.Equal(1, Errors(full with { FullEnd = 1.5 }, ".capacity"));
        Assert.Equal(1, Errors(trap with { FullEnd = 2.6 }, ".capacity"));
        Assert.Equal(1, Errors(full with { Lasts = "", CooldownFromEnd = false, EndDelay = 0 }, ".capacity"));
        Assert.Equal(1, Errors(full with { Capacity = "missing" }, "]"));
        // The use must end no sooner than its delayed impacts land, with no window of its own.
        Assert.Equal(1, Errors(bombs with { EndDelay = 0.25 }, "]"));
        Assert.Equal(1, Errors(bombs with { Rate = "dps", Window = "duration" }, "]"));
    }

    [Fact]
    public void ASkillRulesOutrightKillIsCheckedAndRoundTrips()
    {
        // ADR 0029: a chance output, enemy_target profiles once each, and a delay, together beside an impact.
        var rule = Pack.Simulation.Skills.Single();
        GamePack With(SimSkillDefinition row) => Rated with { Simulation = Rated.Simulation with { Skills = [row] } };
        var howl = rule with { KillChance = "damage", KillProfiles = [1], KillDelay = 1.5 };
        var loaded = PackValidator.Load(PackWriter.Write(With(howl)));
        Assert.Empty(loaded.Diagnostics);
        var back = Assert.Single(loaded.Compiled!.Pack.Simulation.Skills);
        Assert.Equal(("damage", 1.5), (back.KillChance, back.KillDelay));
        Assert.Equal([1], back.KillProfiles);
        int Errors(SimSkillDefinition row) => PackValidator.Validate(With(row)).Diagnostics.Count(diagnostic => diagnostic.Path.EndsWith(".killChance", StringComparison.Ordinal));
        Assert.Equal(1, Errors(howl with { KillProfiles = [] }));
        Assert.Equal(1, Errors(howl with { KillProfiles = [1, 1] }));
        Assert.Equal(1, Errors(howl with { KillProfiles = [0] }));
        Assert.Equal(1, Errors(howl with { KillProfiles = [7] }));
        Assert.Equal(1, Errors(howl with { KillDelay = -1 }));
        Assert.Equal(1, Errors(howl with { KillChance = "" }));
        Assert.Equal(1, Errors(howl with { Impact = "", Rate = "dps" }));
        Assert.Equal(1, Errors(rule with { KillDelay = 1 }));
        // Once per enemy per use: not with several impacts, charges or other targets.
        Assert.Equal(1, Errors(howl with { Impacts = "damage", ImpactInterval = "duration" }));
        Assert.Equal(1, Errors(howl with { Targets = "damage", Rate = "", Window = "" }));
        // A pack with no enemy_target profiles has none to name.
        Assert.Contains(PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { Skills = [howl] } }).Diagnostics,
            diagnostic => diagnostic.Path.EndsWith(".killChance", StringComparison.Ordinal));
    }

    [Fact]
    public void ANextHitBonusIsCheckedAndRoundTrips()
    {
        // ADR 0023 (Headhunter): a known talent, once, a share above 0 up to 10, a known cap stat, a window above 0 up to 600 s.
        var bonus = new SimNextHitBonus { Talent = "talent_killer", Share = 1.25, Cap = "weapon_damage", Window = 30 };
        GamePack With(params SimNextHitBonus[] rows) => Pack with { Simulation = Pack.Simulation with { NextHitBonuses = [.. rows] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(bonus)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(bonus, Assert.Single(loaded.Compiled!.Pack.Simulation.NextHitBonuses));
        Assert.Contains("talent_killer", loaded.Compiled.Pack.Simulation.RuleTalents);
        int Errors(GamePack pack, string code) => PackValidator.Validate(pack).Diagnostics.Count(diagnostic => diagnostic.Code == code);
        Assert.Equal(1, Errors(With(bonus with { Talent = "nothing" }), "bad-sim-next-hit-bonus"));
        Assert.Equal(1, Errors(With(bonus, bonus), "bad-sim-next-hit-bonus"));
        Assert.Equal(1, Errors(With(bonus with { Share = 0 }), "bad-sim-next-hit-bonus"));
        Assert.Equal(1, Errors(With(bonus with { Share = 11 }), "bad-sim-next-hit-bonus"));
        Assert.Equal(1, Errors(With(bonus with { Window = 0 }), "bad-sim-next-hit-bonus"));
        Assert.Equal(1, Errors(With(bonus with { Window = 601 }), "bad-sim-next-hit-bonus"));
        Assert.Equal(1, Errors(With(bonus with { Cap = "nothing" }), "unknown-stat"));
    }

    [Fact]
    public void AHitResistanceCutIsCheckedAndRoundTrips()
    {
        // ADR 0071 (Primer Rounds): a known talent, once, a fight status, a known cut stat, above 0 up to 60 s.
        var cut = new SimHitResistanceCut { Talent = "talent_killer", Status = "burning", Cut = "weapon_damage", Seconds = 5 };
        GamePack With(params SimHitResistanceCut[] rows) => Pack with { Simulation = Pack.Simulation with { HitResistanceCuts = [.. rows] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(cut)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(cut, Assert.Single(loaded.Compiled!.Pack.Simulation.HitResistanceCuts));
        Assert.Contains("talent_killer", loaded.Compiled.Pack.Simulation.RuleTalents);
        Assert.DoesNotContain("hitResistanceCuts", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        int Errors(GamePack pack, string code) => PackValidator.Validate(pack).Diagnostics.Count(diagnostic => diagnostic.Code == code);
        Assert.Equal(1, Errors(With(cut with { Talent = "nothing" }), "bad-sim-hit-resistance-cut"));
        Assert.Equal(1, Errors(With(cut, cut with { Status = "bleeding" }), "bad-sim-hit-resistance-cut"));
        Assert.Equal(1, Errors(With(cut with { Status = "nothing" }), "bad-sim-hit-resistance-cut"));
        // An enemy holds one cut a status: two talents can't cut the same one.
        Assert.Equal(1, Errors(With(cut, cut with { Talent = "talent_holster" }), "bad-sim-hit-resistance-cut"));
        Assert.Equal(1, Errors(With(cut with { Seconds = 0 }), "bad-sim-hit-resistance-cut"));
        Assert.Equal(1, Errors(With(cut with { Seconds = 61 }), "bad-sim-hit-resistance-cut"));
        Assert.Equal(1, Errors(With(cut with { Seconds = double.NaN }), "bad-sim-hit-resistance-cut"));
        Assert.Equal(1, Errors(With(cut with { Cut = "nothing" }), "unknown-stat"));
    }

    [Fact]
    public void APrimerRowIsCheckedAndRoundTrips()
    {
        // ADR 0071 (Geri and Freki): a known talent, once, three known stats, 1 to 100 primers, doubling at 1 up to that, above 0 up to 60 s.
        var row = new SimPrimer { Talent = "talent_killer", Damage = "weapon_damage", ArmorShare = "armor", ArmorDamage = "weapon_rpm", Max = 10, DoubleAt = 10, Seconds = 5 };
        GamePack With(params SimPrimer[] rows) => Pack with { Simulation = Pack.Simulation with { Primers = [.. rows] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(row)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(row, Assert.Single(loaded.Compiled!.Pack.Simulation.Primers));
        Assert.Contains("talent_killer", loaded.Compiled.Pack.Simulation.RuleTalents);
        Assert.DoesNotContain("\"primers\"", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        int Errors(GamePack pack, string code) => PackValidator.Validate(pack).Diagnostics.Count(diagnostic => diagnostic.Code == code);
        Assert.Equal(1, Errors(With(row with { Talent = "nothing" }), "bad-sim-primer"));
        Assert.Equal(1, Errors(With(row, row), "bad-sim-primer"));
        Assert.Equal(1, Errors(With(row with { Max = 0 }), "bad-sim-primer"));
        Assert.Equal(1, Errors(With(row with { Max = 101, DoubleAt = 1 }), "bad-sim-primer"));
        Assert.Equal(1, Errors(With(row with { DoubleAt = 0 }), "bad-sim-primer"));
        Assert.Equal(1, Errors(With(row with { DoubleAt = 11 }), "bad-sim-primer"));
        Assert.Equal(0, Errors(With(row with { DoubleAt = 1 }), "bad-sim-primer"));
        Assert.Equal(1, Errors(With(row with { Seconds = 0 }), "bad-sim-primer"));
        Assert.Equal(1, Errors(With(row with { Seconds = 61 }), "bad-sim-primer"));
        Assert.Equal(1, Errors(With(row with { Damage = "nothing" }), "unknown-stat"));
        Assert.Equal(1, Errors(With(row with { ArmorShare = "nothing" }), "unknown-stat"));
        Assert.Equal(1, Errors(With(row with { ArmorDamage = "nothing" }), "unknown-stat"));
    }

    [Fact]
    public void ASelfStatusRowIsCheckedAndRoundTrips()
    {
        // ADR 0080 (Payment in Kind): a known talent, once, the key of one of its stacks rules, a fight status, and times and a share within bounds.
        var rule = new SimTriggerDefinition { Talent = "talent_killer", Key = "stacks", Kind = "stacks", On = "hit", Max = 100, Duration = 10 };
        var row = new SimSelfStatus { Talent = "talent_killer", Stacks = "stacks", Status = "bleeding", Delay = 0.6, Seconds = 10, Period = 0.5, Share = 0.00025 };
        GamePack With(params SimSelfStatus[] rows) => Pack with { Simulation = Pack.Simulation with { Triggers = [rule], SelfStatuses = [.. rows] } };
        var loaded = PackReader.Read(PackWriter.Write(With(row)));
        Assert.Equal(row, Assert.Single(loaded.Pack!.Simulation.SelfStatuses));
        Assert.Contains("talent_killer", loaded.Pack.Simulation.RuleTalents);
        Assert.DoesNotContain("selfStatuses", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        string[] Paths(GamePack pack) => [.. PackValidator.Validate(pack).Diagnostics.Where(diagnostic => diagnostic.Code == "bad-sim-self-status").Select(diagnostic => diagnostic.Path)];
        void Wrong(string field, SimSelfStatus changed) => Assert.Equal(["simulation.selfStatuses[0]." + field], Paths(With(changed)));
        Assert.Empty(Paths(With(row)));
        Assert.Equal(["simulation.selfStatuses[0].talent", "simulation.selfStatuses[0].stacks"], Paths(With(row with { Talent = "nothing" })));
        Assert.Equal(["simulation.selfStatuses[1].talent"], Paths(With(row, row)));
        Wrong("stacks", row with { Stacks = "nothing" });
        Wrong("status", row with { Status = "nothing" });
        Wrong("delay", row with { Delay = -1 });
        Wrong("delay", row with { Delay = 61 });
        Wrong("seconds", row with { Seconds = 0 });
        Wrong("seconds", row with { Seconds = 61 });
        Wrong("period", row with { Period = 0.01 });
        Wrong("period", row with { Period = 11 });
        Wrong("period", row with { Period = double.NaN });
        Wrong("share", row with { Share = 0 });
        Wrong("share", row with { Share = 1.1 });
        Assert.Empty(Paths(With(row with { Delay = 0, Seconds = 60, Period = 60, Share = 1 })));
        // It puts its status on the player, so a rule waiting for one can gain.
        int Unapplied(GamePack pack) => PackValidator.Validate(pack with { Simulation = pack.Simulation with { EnemyStatuses = [], Triggers = [.. pack.Simulation.Triggers, Pack.Simulation.Triggers[0] with { WhilePlayerStatus = "bleeding" }] } })
            .Diagnostics.Count(diagnostic => diagnostic.Code == "sim-player-status-unapplied");
        Assert.Equal((1, 0), (Unapplied(With()), Unapplied(With(row))));
    }

    [Fact]
    public void AShieldImmunityRowIsCheckedAndRoundTrips()
    {
        // Vanguard: a known talent, once, above 0 up to 600 s, coming back no sooner than it ends.
        var row = new SimShieldImmunity { Talent = "talent_killer", Duration = 5, Every = 25 };
        GamePack With(params SimShieldImmunity[] rows) => Pack with { Simulation = Pack.Simulation with { ShieldImmunities = [.. rows] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(row)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(row, Assert.Single(loaded.Compiled!.Pack.Simulation.ShieldImmunities));
        Assert.Contains("talent_killer", loaded.Compiled.Pack.Simulation.RuleTalents);
        Assert.DoesNotContain("shieldImmunities", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        string[] Paths(GamePack pack) => [.. PackValidator.Validate(pack).Diagnostics.Where(diagnostic => diagnostic.Code == "bad-sim-shield-immunity").Select(diagnostic => diagnostic.Path)];
        void Wrong(string field, SimShieldImmunity changed) => Assert.Equal(["simulation.shieldImmunities[0]." + field], Paths(With(changed)));
        Wrong("talent", row with { Talent = "nothing" });
        Assert.Equal(["simulation.shieldImmunities[1].talent"], Paths(With(row, row)));
        Wrong("duration", row with { Duration = 0 });
        Wrong("duration", row with { Duration = double.NaN });
        Wrong("duration", row with { Duration = 601, Every = 601 });
        Wrong("every", row with { Every = 4 });
        Wrong("every", row with { Every = 601 });
        Assert.Empty(Paths(With(row with { Every = 5 })));
    }

    [Fact]
    public void ADamageDelayRowIsCheckedAndRoundTrips()
    {
        // ADR 0079 (Tenacity): a known talent, once, above 0 up to 60 s, shares from 0 to 1 with the base up to the most, and 1 to 100 kills.
        var row = new SimDamageDelay { Talent = "talent_killer", Seconds = 15, Base = 0.4, BodyShot = 0.01, Headshot = 0.05, Max = 0.8, Kills = 3, ReloadCut = 0.3333 };
        GamePack With(params SimDamageDelay[] rows) => Pack with { Simulation = Pack.Simulation with { DamageDelays = [.. rows] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(row)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(row, Assert.Single(loaded.Compiled!.Pack.Simulation.DamageDelays));
        Assert.Contains("talent_killer", loaded.Compiled.Pack.Simulation.RuleTalents);
        Assert.DoesNotContain("damageDelays", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        string[] Paths(GamePack pack) => [.. PackValidator.Validate(pack).Diagnostics.Where(diagnostic => diagnostic.Code == "bad-sim-damage-delay").Select(diagnostic => diagnostic.Path)];
        void Wrong(string field, SimDamageDelay changed) => Assert.Equal(["simulation.damageDelays[0]." + field], Paths(With(changed)));
        Wrong("talent", row with { Talent = "nothing" });
        Assert.Equal(["simulation.damageDelays[1].talent"], Paths(With(row, row)));
        Wrong("seconds", row with { Seconds = 0 });
        Wrong("seconds", row with { Seconds = 61 });
        Wrong("base", row with { Base = -0.1 });
        Wrong("base", row with { Base = 0.9 });
        Wrong("bodyShot", row with { BodyShot = double.NaN });
        Wrong("headshot", row with { Headshot = 1.1 });
        Wrong("max", row with { Max = 0 });
        Wrong("max", row with { Max = 1.1 });
        Wrong("kills", row with { Kills = 0 });
        Wrong("kills", row with { Kills = 101 });
        Wrong("reloadCut", row with { ReloadCut = 1.1 });
        Assert.Empty(Paths(With(row with { Base = 1, Max = 1, BodyShot = 0, Headshot = 0, Kills = 1, ReloadCut = 1, Seconds = 60 })));
    }

    [Fact]
    public void AStatusCycleRowIsCheckedAndRoundTrips()
    {
        // ADR 0079 (Septic Shock): a known talent, once, 1 to 100 pellets, steps rising from 1 up to the last hit with fight statuses and lengths
        // together above 0 up to 60 s, and a key of its own that a taken factor names.
        var row = new SimStatusCycle
        {
            Talent = "talent_killer",
            Pellets = 8,
            Steps = [new() { Hit = 2, Status = "poisoned", Base = 1.75, Scaled = 3.9375 }, new() { Hit = 6, Status = "shocked", Base = 0, Scaled = 5 }],
            Key = "cycle_key",
            KeyHit = 8,
            LastHit = 9,
            Seconds = 10
        };
        SelectorDefinition Flag(string id) => new() { ID = id, Name = id, Values = ["true"], Section = "Talents", Description = id };
        GamePack Keyed(params SimStatusCycle[] rows) => Pack with
        {
            Selectors = [.. Pack.Selectors, Flag("cycle_key"), Flag("other_key")],
            Simulation = Pack.Simulation with
            {
                StatusCycles = [.. rows],
                TakenFactors = [new() { Key = "cycle_key", Stat = "weapon_damage" }],
                StatusDamage = [new() { Status = "poisoned", Tick = "weapon_damage", Period = 1 }]
            }
        };
        var loaded = PackValidator.Load(PackWriter.Write(Keyed(row)));
        Assert.Empty(loaded.Diagnostics);
        var read = Assert.Single(loaded.Compiled!.Pack.Simulation.StatusCycles);
        Assert.Equal(row with { Steps = [] }, read with { Steps = [] });
        Assert.Equal(row.Steps, read.Steps);
        Assert.Contains("talent_killer", loaded.Compiled.Pack.Simulation.RuleTalents);
        Assert.DoesNotContain("statusCycles", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        string[] Paths(GamePack pack) => [.. PackValidator.Validate(pack).Diagnostics.Where(diagnostic => diagnostic.Code == "bad-sim-status-cycle").Select(diagnostic => diagnostic.Path)];
        void Wrong(string field, SimStatusCycle changed) => Assert.Equal(["simulation.statusCycles[0]." + field], Paths(Keyed(changed)));
        SimStatusCycle Step(int hit, string status, double from, double scaled) => row with { Steps = [new() { Hit = hit, Status = status, Base = from, Scaled = scaled }] };
        Wrong("talent", row with { Talent = "nothing" });
        Assert.Equal(["simulation.statusCycles[1].talent", "simulation.statusCycles[1].key"], Paths(Keyed(row, row)));
        Wrong("pellets", row with { Pellets = 0 });
        Wrong("pellets", row with { Pellets = 101 });
        Wrong("lastHit", row with { LastHit = 1001 });
        Wrong("seconds", row with { Seconds = 0 });
        Wrong("seconds", row with { Seconds = 61 });
        Wrong("steps", row with { Steps = [] });
        Wrong("steps[0].hit", Step(0, "poisoned", 1, 1));
        Wrong("steps[0].hit", Step(10, "poisoned", 1, 1));
        Wrong("steps[1].hit", row with { Steps = [row.Steps[0], row.Steps[1] with { Hit = 2 }] });
        Wrong("steps[0].status", Step(2, "nothing", 1, 1));
        // A status that ticks needs its damage row.
        Wrong("steps[0].status", Step(2, "bleeding", 1, 1));
        Wrong("steps[0].base", Step(2, "poisoned", 0, 0));
        Wrong("steps[0].base", Step(2, "poisoned", -1, 5));
        Wrong("steps[0].base", Step(2, "poisoned", 50, 11));
        Wrong("keyHit", row with { KeyHit = 0 });
        Wrong("keyHit", row with { KeyHit = 10 });
        // A key no factor names, that isn't a true-only selector, or that a rule holds or gates on.
        Wrong("key", row with { Key = "other_key" });
        Wrong("key", row with { Key = "headshot_mode" });
        var keyed = Keyed(row);
        void Clashes(SimTriggerDefinition rule) => Assert.Equal(["simulation.statusCycles[0].key"],
            Paths(keyed with { Simulation = keyed.Simulation with { Triggers = [.. keyed.Simulation.Triggers, rule] } }));
        Clashes(new() { Talent = "talent_killer", Key = "cycle_key", On = "hit", Kind = "buff", Duration = 5, ResetOn = "target_death" });
        Clashes(new() { Talent = "talent_killer", Key = "other_key", On = "hit", Kind = "buff", Duration = 5, WhileKey = "cycle_key" });
    }

    [Fact]
    public void AMarkStackRowIsCheckedAndRoundTrips()
    {
        // ADR 0071 (Disruptor Rounds): a known talent, once, a known stat, 1 to 1000 stacks, above 0 up to 60 s, tiers rising from 1 up to
        // the stacks with fight statuses, and a reach from 1 up to the stacks (or 0 for none) with metres only when it has one.
        var row = new SimMarkStack
        {
            Talent = "talent_killer",
            Active = "weapon_damage",
            Max = 50,
            Seconds = 5,
            Tiers = [new() { From = 11, Status = "bleeding" }, new() { From = 26, Status = "burning" }],
            ReachAt = 50,
            Within = 10
        };
        GamePack With(params SimMarkStack[] rows) => Pack with { Simulation = Pack.Simulation with { MarkStacks = [.. rows] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(row)));
        Assert.Empty(loaded.Diagnostics);
        var read = Assert.Single(loaded.Compiled!.Pack.Simulation.MarkStacks);
        Assert.Equal(row with { Tiers = [] }, read with { Tiers = [] });
        Assert.Equal(row.Tiers, read.Tiers);
        Assert.Contains("talent_killer", loaded.Compiled.Pack.Simulation.RuleTalents);
        var unreached = PackValidator.Load(PackWriter.Write(With(row with { ReachAt = 0, Within = 0 })));
        Assert.Empty(unreached.Diagnostics);
        Assert.Equal(0, Assert.Single(unreached.Compiled!.Pack.Simulation.MarkStacks).ReachAt);
        Assert.DoesNotContain("markStacks", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        int Errors(GamePack pack, string code) => PackValidator.Validate(pack).Diagnostics.Count(diagnostic => diagnostic.Code == code);
        Assert.Equal(1, Errors(With(row with { Talent = "nothing" }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row, row), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Active = "nothing" }), "unknown-stat"));
        Assert.Equal(1, Errors(With(row with { Max = 0, Tiers = [new() { From = 1, Status = "bleeding" }], ReachAt = 0, Within = 0 }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Max = 1001 }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Seconds = 0 }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Seconds = 61 }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Tiers = [] }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Tiers = [new() { From = 0, Status = "bleeding" }] }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Tiers = [new() { From = 11, Status = "bleeding" }, new() { From = 11, Status = "burning" }] }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Tiers = [new() { From = 51, Status = "bleeding" }] }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Tiers = [new() { From = 1, Status = "nothing" }] }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { ReachAt = 51 }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { ReachAt = -1, Within = 0 }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Within = 0 }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { Within = 101 }), "bad-sim-mark-stack"));
        Assert.Equal(1, Errors(With(row with { ReachAt = 0 }), "bad-sim-mark-stack"));
    }

    [Fact]
    public void AStatusCopyIsCheckedAndRoundTrips()
    {
        // ADR 0071 (Rule Them All): a known talent, once, a known share stat, above 0 up to 60 s, and fight statuses, each once.
        var row = new SimStatusCopy { Talent = "talent_killer", Share = "weapon_damage", Seconds = 2, Statuses = ["bleeding", "burning"] };
        GamePack With(params SimStatusCopy[] rows) => Pack with { Simulation = Pack.Simulation with { StatusCopies = [.. rows] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(row)));
        Assert.Empty(loaded.Diagnostics);
        var read = Assert.Single(loaded.Compiled!.Pack.Simulation.StatusCopies);
        Assert.Equal(row with { Statuses = [] }, read with { Statuses = [] });
        Assert.Equal(row.Statuses, read.Statuses);
        Assert.Contains("talent_killer", loaded.Compiled.Pack.Simulation.RuleTalents);
        Assert.DoesNotContain("statusCopies", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        int Errors(GamePack pack, string code) => PackValidator.Validate(pack).Diagnostics.Count(diagnostic => diagnostic.Code == code);
        Assert.Equal(1, Errors(With(row with { Talent = "nothing" }), "bad-sim-status-copy"));
        Assert.Equal(1, Errors(With(row, row), "bad-sim-status-copy"));
        Assert.Equal(0, Errors(With(row, row with { Talent = "talent_holster" }), "bad-sim-status-copy"));
        Assert.Equal(1, Errors(With(row with { Seconds = 0 }), "bad-sim-status-copy"));
        Assert.Equal(1, Errors(With(row with { Seconds = 61 }), "bad-sim-status-copy"));
        Assert.Equal(1, Errors(With(row with { Seconds = double.NaN }), "bad-sim-status-copy"));
        Assert.Equal(1, Errors(With(row with { Statuses = [] }), "bad-sim-status-copy"));
        Assert.Equal(1, Errors(With(row with { Statuses = ["bleeding", "nothing"] }), "bad-sim-status-copy"));
        Assert.Equal(1, Errors(With(row with { Statuses = ["bleeding", "bleeding"] }), "bad-sim-status-copy"));
        Assert.Equal(1, Errors(With(row with { Share = "nothing" }), "unknown-stat"));
    }

    [Fact]
    public void AChargedShotIsCheckedAndRoundTrips()
    {
        // ADR 0071 (Electromagnetic Accelerator): a known talent, once, a known bonus stat, held above 0 up to 20 s.
        var row = new SimChargedShot { Talent = "talent_killer", Bonus = "weapon_damage", Seconds = 2 };
        GamePack With(params SimChargedShot[] rows) => Pack with { Simulation = Pack.Simulation with { ChargedShots = [.. rows] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(row)));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal(row, Assert.Single(loaded.Compiled!.Pack.Simulation.ChargedShots));
        Assert.Contains("talent_killer", loaded.Compiled.Pack.Simulation.RuleTalents);
        Assert.DoesNotContain("chargedShots", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        int Errors(GamePack pack, string code) => PackValidator.Validate(pack).Diagnostics.Count(diagnostic => diagnostic.Code == code);
        Assert.Equal(1, Errors(With(row with { Talent = "nothing" }), "bad-sim-charged-shot"));
        Assert.Equal(1, Errors(With(row, row with { Bonus = "weapon_rpm" }), "bad-sim-charged-shot"));
        Assert.Empty(PackValidator.Validate(With(row, row with { Talent = "talent_holster", Bonus = "weapon_rpm" })).Diagnostics);
        // Two rows can't read one bonus stat.
        Assert.Equal(1, Errors(With(row, row with { Talent = "talent_holster" }), "bad-sim-charged-shot"));
        Assert.Equal(1, Errors(With(row with { Seconds = 0 }), "bad-sim-charged-shot"));
        Assert.Equal(0, Errors(With(row with { Seconds = 20 }), "bad-sim-charged-shot"));
        Assert.Equal(1, Errors(With(row with { Seconds = 20.5 }), "bad-sim-charged-shot"));
        Assert.Equal(1, Errors(With(row with { Seconds = double.PositiveInfinity }), "bad-sim-charged-shot"));
        Assert.Equal(1, Errors(With(row with { Bonus = "nothing" }), "unknown-stat"));
    }

    [Fact]
    public void AForcedShotsShapeIsCheckedAndRoundTrips()
    {
        // ADR 0023: forceCritical and forceWholeShot shape a forced headshot, so they need forceHeadshot.
        var forcing = new SimTriggerDefinition
        {
            Talent = "talent_killer",
            Key = "stacks",
            On = "headshot_kill",
            Kind = "stacks",
            Max = 1,
            ConsumeOn = "hit",
            ForceHeadshot = true,
            ForceCritical = true,
            ForceWholeShot = true
        };
        GamePack With(SimTriggerDefinition rule) => Pack with { Simulation = Pack.Simulation with { Triggers = [.. Pack.Simulation.Triggers.Where(entry => entry.Key != "stacks"), rule] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(forcing)));
        Assert.Empty(loaded.Diagnostics);
        var read = loaded.Compiled!.Pack.Simulation.Triggers.Single(entry => entry.Key == "stacks");
        Assert.Equal((true, true, true), (read.ForceHeadshot, read.ForceCritical, read.ForceWholeShot));
        // Each names its own field.
        var paths = PackValidator.Validate(With(forcing with { ForceHeadshot = false })).Diagnostics.Where(diagnostic => diagnostic.Code == "bad-sim-trigger")
            .Select(diagnostic => diagnostic.Path[diagnostic.Path.LastIndexOf('.')..]).Order(StringComparer.Ordinal);
        Assert.Equal([".forceCritical", ".forceWholeShot"], paths);
    }

    [Fact]
    public void StacksStartingFullAndSpentOneAtATimeAreCheckedAndRoundTrip()
    {
        // ADR 0064: First Blood's armed shots start full, fill again as a reload begun empty completes, and each shot spends one.
        var armed = new SimTriggerDefinition
        {
            Talent = "talent_killer",
            Key = "stacks",
            On = "reload_empty_end",
            Kind = "stacks",
            Max = 2,
            Gain = 2,
            StartFull = true,
            ForceHeadshot = true,
            ConsumeOn = "shot",
            ConsumeOne = true,
            ResetOn = "swap"
        };
        GamePack With(params SimTriggerDefinition[] rules) => Pack with { Simulation = Pack.Simulation with { Triggers = [.. Pack.Simulation.Triggers.Where(entry => entry.Key != "stacks"), .. rules] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(armed)));
        Assert.Empty(loaded.Diagnostics);
        var read = loaded.Compiled!.Pack.Simulation.Triggers.Single(entry => entry.Key == "stacks");
        Assert.Equal(("reload_empty_end", true, true), (read.On, read.StartFull, read.ConsumeOne));
        int Path(GamePack pack, string field) => PackValidator.Validate(pack).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-trigger" && diagnostic.Path.EndsWith(field, StringComparison.Ordinal));
        // startFull: stacks with no time of their own, held per player, owning their key.
        Assert.Equal(1, Path(With(armed with { Duration = 5 }), ".startFull"));
        Assert.Equal(1, Path(With(armed with { ResetOn = "target_death" }), ".startFull"));
        Assert.Equal(1, Path(With(armed with { Pool = "pool", PoolMax = 2 }), ".startFull"));
        Assert.Equal(2, Path(With(armed, armed with { On = "kill", ConsumeOne = false }), ".startFull"));
        // consumeOne: a consume to spend from, no clear grant or count, and no buff spending the stacks.
        Assert.Equal(1, Path(With(armed with { ConsumeOn = "", ForceHeadshot = false }), ".consumeOne"));
        Assert.Equal(1, Path(With(armed with { Count = 2 }), ".consumeOne"));
        Assert.Equal(1, Path(With(armed with { ClearGrant = "shield_repair", ClearAmount = 0.1 }), ".consumeOne"));
        // A buff can't spend stacks starting full (the spender's own check).
        var spender = new SimTriggerDefinition { Talent = "talent_killer", Key = "spender", On = "hit", Kind = "buff", Duration = 1, SpendsStacks = "stacks" };
        var plain = new SimTriggerDefinition { Talent = "talent_killer", Key = "stacks", On = "kill", Kind = "stacks", Max = 2 };
        Assert.Equal(0, Path(With(plain, spender), ".spendsStacks"));
        Assert.Equal(1, Path(With(plain with { StartFull = true }, spender), ".spendsStacks"));
    }

    [Fact]
    public void AReturnedRoundIsCheckedAndRoundTrips()
    {
        // ADR 0065: Boomerang's return is one round, granted by a buff heard at the shot's own crit (or hit).
        var returning = Pack.Simulation.Triggers.First(entry => entry.Kind == "buff") with
        {
            On = "crit",
            Duration = 0,
            Chance = 0.5,
            ConsumeOn = "shot",
            ResetOn = "reload",
            AlsoResetOn = "swap",
            Grant = "magazine_round",
            GrantAmount = 1
        };
        GamePack With(SimTriggerDefinition rule) => Pack with { Simulation = Pack.Simulation with { Triggers = [.. Pack.Simulation.Triggers.Where(entry => entry.Key != rule.Key), rule] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(returning)));
        Assert.Empty(loaded.Diagnostics);
        var read = loaded.Compiled!.Pack.Simulation.Triggers.Single(entry => entry.Key == returning.Key);
        Assert.Equal(("magazine_round", 1d, "crit"), (read.Grant, read.GrantAmount, read.On));
        int Grants(SimTriggerDefinition rule) => PackValidator.Validate(With(rule)).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-trigger" && diagnostic.Path.EndsWith(".grant", StringComparison.Ordinal));
        Assert.Equal(0, Grants(returning with { On = "hit" }));
        Assert.Equal(1, Grants(returning with { On = "kill" }));
        Assert.Equal(1, Grants(returning with { GrantAmount = 0.5 }));
        Assert.Equal(1, Grants(returning with { GrantDuration = 5 }));
        Assert.Equal(1, Grants(returning with { GrantAmount = 0, GrantAmountStat = Pack.Stats[0].ID }));
        // A buff's also is refused before its grant is read.
        Assert.Contains(PackValidator.Validate(With(returning with { Also = [new() { On = "kill", Gain = 1 }] })).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-trigger");
    }

    [Fact]
    public void AMagazineShareIsCheckedAndRoundTrips()
    {
        // ADR 0069: Incessant Chatter's half magazine, granted by a weapon talent's buff heard at the weapon's own kill.
        var weapons = Pack.Slots.Where(slot => slot.Weapon).Select(slot => slot.ID).ToHashSet(StringComparer.Ordinal);
        var weaponTalents = Pack.Items.Where(item => weapons.Contains(item.Slot)).SelectMany(item => item.TalentSlots).SelectMany(slot => slot.Choices).ToHashSet(StringComparer.Ordinal);
        var key = Pack.Simulation.Triggers.First(entry => entry.Kind == "buff").Key;
        var share = new SimTriggerDefinition { Talent = Pack.Talents.First(talent => weaponTalents.Contains(talent.ID)).ID, Key = key, On = "kill", Kind = "buff", Duration = 0.001, Grant = "magazine_share", GrantAmount = 0.5 };
        GamePack With(SimTriggerDefinition rule) => Pack with { Simulation = Pack.Simulation with { Triggers = [.. Pack.Simulation.Triggers.Where(entry => entry.Key != rule.Key), rule] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(share)));
        Assert.Empty(loaded.Diagnostics);
        var read = loaded.Compiled!.Pack.Simulation.Triggers.Single(entry => entry.Key == key);
        Assert.Equal(("magazine_share", 0.5, "kill"), (read.Grant, read.GrantAmount, read.On));
        int Grants(SimTriggerDefinition rule) => PackValidator.Validate(With(rule)).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-trigger" && diagnostic.Path.EndsWith(".grant", StringComparison.Ordinal));
        Assert.Equal(0, Grants(share with { On = "headshot_kill" }));
        Assert.Equal(0, Grants(share with { On = "crit_kill", GrantAmount = 1 }));
        Assert.Equal(1, Grants(share with { On = "hit" }));
        Assert.Equal(1, Grants(share with { On = "target_death" }));
        Assert.Equal(1, Grants(share with { Kind = "ready" }));
        Assert.Equal(1, Grants(share with { GrantAmount = 0 }));
        Assert.Equal(1, Grants(share with { GrantAmount = 1.5 }));
        Assert.Equal(1, Grants(share with { GrantDuration = 5 }));
        Assert.Equal(1, Grants(share with { GrantAmount = 0, GrantAmountStat = Pack.Stats[0].ID }));
        // Gear hears kills with no shot behind them, so a gear talent can't put rounds back.
        Assert.Equal(1, Grants(share with { Talent = Pack.Talents.First(talent => !weaponTalents.Contains(talent.ID)).ID }));
    }

    [Fact]
    public void AugmentRowsAreCheckedAndRoundTrip()
    {
        // ADR 0068: Echo's second hit and Paradox's rounds back, each a known augment's, with a known stat as its chance.
        // One augment may have a row in each.
        var (augment, other) = (Pack.Prototype!.Augments[0].ID, Pack.Prototype.Augments[0].ID);
        var stat = Pack.Stats[0].ID;
        GamePack With(ImmutableArray<SimHitEcho> echoes, ImmutableArray<SimShotRefill> refills) =>
            Pack with { Simulation = Pack.Simulation with { HitEchoes = echoes, ShotRefills = refills } };
        var good = With([new() { Augment = augment, ChanceStat = stat }], [new() { Augment = other, ChanceStat = stat, Rounds = 2 }]);
        var loaded = PackValidator.Load(PackWriter.Write(good));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal((augment, stat), (loaded.Compiled!.Pack.Simulation.HitEchoes.Single().Augment, loaded.Compiled.Pack.Simulation.HitEchoes.Single().ChanceStat));
        Assert.Equal((other, 2), (loaded.Compiled.Pack.Simulation.ShotRefills.Single().Augment, loaded.Compiled.Pack.Simulation.ShotRefills.Single().Rounds));
        string[] Codes(GamePack pack) => [.. PackValidator.Validate(pack).Diagnostics.Select(diagnostic => $"{diagnostic.Code} {diagnostic.Path}")];
        Assert.Equal(["bad-sim-hit-echo simulation.hitEchoes[0].augment"], Codes(With([new() { Augment = "talent_x", ChanceStat = stat }], [])));
        Assert.Equal(["bad-sim-hit-echo simulation.hitEchoes[1].augment"],
            Codes(With([new() { Augment = augment, ChanceStat = stat }, new() { Augment = augment, ChanceStat = stat }], [])));
        Assert.Equal(["unknown-stat simulation.hitEchoes[0].chanceStat"], Codes(With([new() { Augment = augment, ChanceStat = "missing" }], [])));
        Assert.Equal(["bad-sim-shot-refill simulation.shotRefills[0].rounds"], Codes(With([], [new() { Augment = other, ChanceStat = stat, Rounds = 0 }])));
        Assert.Equal(["bad-sim-shot-refill simulation.shotRefills[0].rounds"], Codes(With([], [new() { Augment = other, ChanceStat = stat, Rounds = SimShotRefill.MaximumRounds + 1 }])));
        Assert.Equal(["bad-sim-shot-refill simulation.shotRefills[0].augment"], Codes(With([], [new() { Augment = "talent_x", ChanceStat = stat, Rounds = 2 }])));
        // Synesthesia's cut: seconds above 0, up to the most.
        GamePack Cut(double seconds, string chance) => Pack with { Simulation = Pack.Simulation with { HitCooldownCuts = [new() { Augment = augment, ChanceStat = chance, Seconds = seconds }] } };
        var cut = PackValidator.Load(PackWriter.Write(Cut(0.2, stat)));
        Assert.Empty(cut.Diagnostics);
        Assert.Equal((augment, stat, 0.2), (cut.Compiled!.Pack.Simulation.HitCooldownCuts.Single().Augment, cut.Compiled.Pack.Simulation.HitCooldownCuts.Single().ChanceStat,
            cut.Compiled.Pack.Simulation.HitCooldownCuts.Single().Seconds));
        Assert.Equal(["bad-sim-hit-cooldown-cut simulation.hitCooldownCuts[0].seconds"], Codes(Cut(0, stat)));
        Assert.Equal(["bad-sim-hit-cooldown-cut simulation.hitCooldownCuts[0].seconds"], Codes(Cut(SimHitCooldownCut.MaximumSeconds + 1, stat)));
        Assert.Equal(["unknown-stat simulation.hitCooldownCuts[0].chanceStat"], Codes(Cut(0.2, "missing")));
        // Amalgam's statuses: a wait above 0 up to the most, one status or more, each known, once, lasting above 0 up to the most.
        GamePack Statuses(double every, params (string Status, double Duration)[] entries) => Pack with
        {
            Simulation = Pack.Simulation with
            {
                HitStatuses = [new() { Augment = augment, ChanceStat = stat, Every = every,
                    Statuses = [.. entries.Select(entry => new SimHitStatusEntry { Status = entry.Status, Duration = entry.Duration })] }]
            }
        };
        var statuses = PackValidator.Load(PackWriter.Write(Statuses(5, ("burning", 7), ("shocked", 5))));
        Assert.Empty(statuses.Diagnostics);
        var row = statuses.Compiled!.Pack.Simulation.HitStatuses.Single();
        Assert.Equal((augment, stat, 5.0, "burning:7,shocked:5"), (row.Augment, row.ChanceStat, row.Every, string.Join(',', row.Statuses.Select(entry => $"{entry.Status}:{entry.Duration}"))));
        Assert.Equal(["bad-sim-hit-status simulation.hitStatuses[0].every"], Codes(Statuses(0, ("burning", 7))));
        Assert.Equal(["bad-sim-hit-status simulation.hitStatuses[0].every"], Codes(Statuses(SimHitStatus.MaximumEvery + 1, ("burning", 7))));
        Assert.Equal(["bad-sim-hit-status simulation.hitStatuses[0].statuses"], Codes(Statuses(5)));
        Assert.Equal(["bad-sim-hit-status simulation.hitStatuses[0].statuses[1].status"], Codes(Statuses(5, ("burning", 7), ("burning", 5))));
        Assert.Equal(["bad-sim-hit-status simulation.hitStatuses[0].statuses[0].status"], Codes(Statuses(5, ("on_fire", 7))));
        Assert.Equal(["bad-sim-hit-status simulation.hitStatuses[0].statuses[0].duration"], Codes(Statuses(5, ("burning", 0))));
        Assert.Equal(["bad-sim-hit-status simulation.hitStatuses[0].statuses[0].duration"], Codes(Statuses(5, ("burning", SimHitStatus.MaximumDuration + 1))));
    }

    [Fact]
    public void AFightContextGateIsCheckedAndRoundTrips()
    {
        // ADR 0023: a modifier may require the built-in fight_context, static or fight; a static gate on a talent with no fight rule warns.
        var rules = Pack.Simulation.RuleTalents.ToHashSet(StringComparer.Ordinal);
        var ruled = Pack.Talents.First(talent => rules.Contains(talent.ID) && !talent.Modifiers.IsDefaultOrEmpty);
        GamePack Gate(TalentDefinition talent, string value) => Pack with
        {
            Talents = [.. Pack.Talents.Select(entry => entry.ID != talent.ID ? entry : entry with
            {
                Modifiers = [.. entry.Modifiers.Select((modifier, index) => index > 0 ? modifier : modifier with
                {
                    RequiresContext = (modifier.RequiresContext ?? ImmutableDictionary<string, string>.Empty).SetItem("fight_context", value)
                })]
            })]
        };
        var loaded = PackValidator.Load(PackWriter.Write(Gate(ruled, "static")));
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal("static", loaded.Compiled!.Pack.Talents.Single(talent => talent.ID == ruled.ID).Modifiers[0].RequiresContext!["fight_context"]);
        Assert.Empty(PackValidator.Validate(Gate(ruled, "fight")).Diagnostics);
        Assert.Contains(PackValidator.Validate(Gate(ruled, "never")).Diagnostics, diagnostic => diagnostic.Code == "unknown-selector-value" && diagnostic.Severity == "error");
        // Without its fight rule the same gate warns.
        var unruled = Gate(ruled, "static");
        unruled = unruled with { Simulation = unruled.Simulation with { Triggers = [.. unruled.Simulation.Triggers.Where(rule => rule.Talent != ruled.ID)] } };
        var warned = Assert.Single(PackValidator.Validate(unruled).Diagnostics);
        Assert.Equal(("warning", "static-gate-unruled"), (warned.Severity, warned.Code));
        // Only a talent's rule can play it, so a gear item's static gate warns too.
        var item = Pack.Items.First(entry => !entry.Modifiers.IsDefaultOrEmpty);
        var gated = Pack with
        {
            Items = [.. Pack.Items.Select(entry => entry.ID != item.ID ? entry : entry with
            {
                Modifiers = [.. entry.Modifiers.Select((modifier, index) => index > 0 ? modifier : modifier with
                {
                    RequiresContext = (modifier.RequiresContext ?? ImmutableDictionary<string, string>.Empty).SetItem("fight_context", "static")
                })]
            })]
        };
        Assert.Equal("static-gate-unruled", Assert.Single(PackValidator.Validate(gated).Diagnostics).Code);
        // A fight rule always runs in a fight, so it can't take the gate.
        var rule = Pack.Simulation.Triggers.First(entry => entry.Kind is "buff" && entry.On.Length > 0);
        var fightGated = Pack with
        {
            Simulation = Pack.Simulation with
            {
                Triggers = [.. Pack.Simulation.Triggers.Select(entry => entry != rule ? entry : entry with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("fight_context", "fight") })]
            }
        };
        Assert.Contains(PackValidator.Validate(fightGated).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-trigger" && diagnostic.Path.EndsWith(".requires.fight_context", StringComparison.Ordinal));
    }

    [Fact]
    public void AHeadshotCycleIsCheckedAndRoundTrips()
    {
        // ADR 0021: one cycle per talent, on a tag some weapon carries, a true-only selector, known stats and a kill threshold from 1.
        var weapon = Pack.Items.First(item => Pack.Slots.Any(slot => slot.ID == item.Slot && slot.Weapon));
        var selector = new SelectorDefinition { ID = "waiting", Name = "Waiting", Values = ["true"] };
        var stat = Pack.Stats[0].ID;
        var cycle = new SimHeadshotCycle { Talent = Pack.Talents[0].ID, WeaponTag = "mmr", Key = "waiting", Repair = stat, BonusArmorCap = stat, Allowance = stat, KillFrom = 3 };
        GamePack With(SimHeadshotCycle row) => Pack with
        {
            Items = [.. Pack.Items.Select(item => item.ID == weapon.ID ? item with { Tags = [.. item.Tags, "mmr"] } : item)],
            Selectors = [.. Pack.Selectors, selector],
            Simulation = Pack.Simulation with { HeadshotCycles = [row] }
        };
        var result = PackValidator.Load(PackWriter.Write(With(cycle)));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(cycle, Assert.Single(result.Compiled!.Pack.Simulation.HeadshotCycles));
        int Errors(SimHeadshotCycle row) => PackValidator.Validate(With(row)).Diagnostics.Count(diagnostic => diagnostic.Code is "bad-sim-headshot-cycle" or "unknown-stat");
        Assert.Equal(1, Errors(cycle with { WeaponTag = "nothing" }));
        Assert.Equal(1, Errors(cycle with { Key = "nothing" }));
        Assert.Equal(1, Errors(cycle with { Repair = "nothing" }));
        Assert.Equal(1, Errors(cycle with { KillFrom = 0 }));
        Assert.Equal(1, Errors(cycle with { Talent = "nothing" }));
    }

    [Fact]
    public void AKitAbilityAndInstantKitAreChecked()
    {
        var talent = Pack.Talents[0].ID;
        int Errors(SimArmorKit kit) => PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { ArmorKit = kit } }).Diagnostics
            .Count(diagnostic => diagnostic.Code is "bad-sim-armor-kit" or "unknown-stat");
        // Its talent must replace the kit, once; its cooldown must be a stat.
        Assert.Equal(1, Errors(Kit with { Abilities = [new() { Talent = talent, Cooldown = Pack.Stats[0].ID }] }));
        Assert.Equal(1, Errors(Kit with { ReplacedByTalents = [talent], Abilities = [new() { Talent = talent, Cooldown = Pack.Stats[0].ID }, new() { Talent = talent, Cooldown = Pack.Stats[0].ID }] }));
        Assert.Equal(1, Errors(Kit with { ReplacedByTalents = [talent], Abilities = [new() { Talent = talent, Cooldown = "nothing" }] }));
        // An instant kit needs no ability: a fight can choose it.
        Assert.Empty(PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { ArmorKit = Kit with { Instant = new() { Repair = 0.25, Cooldown = 5 } } } }).Diagnostics);
        // An instant kit's repair is a share above 0 up to 1, and its cooldown 0 to 600 s.
        Assert.Equal(1, Errors(Kit with { Instant = new() { Repair = 0, Cooldown = 5 } }));
        Assert.Equal(1, Errors(Kit with { Instant = new() { Repair = 0.25, Cooldown = 601 } }));
    }

    [Theory]
    [InlineData(0, 2.5, 0.3, 4.9)]
    [InlineData(1.5, 2.5, 0.3, 4.9)]
    [InlineData(1, 0, 0.3, 4.9)]
    [InlineData(1, 2.5, -1, 4.9)]
    [InlineData(1, 2.5, 0.3, 2)]
    public void AnArmorKitsNumbersAreChecked(double repair, double use, double extend, double longest)
    {
        var kit = new SimArmorKit { Repair = repair, UseSeconds = use, ExtendSeconds = extend, MaxUseSeconds = longest };
        Assert.Contains(PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { ArmorKit = kit } }).Diagnostics, diagnostic => diagnostic.Code == "bad-sim-armor-kit");
    }

    [Fact]
    public void AKitsRepairOverTimeIsCheckedAndRoundTrips()
    {
        // ADR 0010 stage 4: Extracellular Matrix Mesh's and Distributed Repair's shape.
        var tree = new SpecializationDefinition
        {
            ID = "medic",
            Name = "Medic",
            Budgets = [new() { ID = "total", Name = "Total", Points = 2 }],
            Nodes = [new() { ID = "slow_kit", Name = "Slow Kit", BudgetID = "total", Cost = 1, Tier = 1 }, new() { ID = "other", Name = "Other", BudgetID = "total", Cost = 1, Tier = 1 }]
        };
        var row = new SimKitRepair { Node = "slow_kit", Armor = 2, Health = 2, Seconds = 10, Period = 0.5, Bonus = Pack.Stats[0].ID };
        GamePack With(params SimKitRepair[] rows) => Pack with { Specializations = [.. Pack.Specializations, tree], Simulation = Pack.Simulation with { ArmorKit = Kit with { OverTime = [.. rows] } } };
        foreach (var good in new[] { row, row with { Health = 0, Seconds = 5, Bonus = "" }, row with { Armor = 0, Seconds = 0.3, Period = 0.1 } })
        {
            var result = PackValidator.Load(PackWriter.Write(With(good)));
            Assert.Empty(result.Diagnostics);
            Assert.Equal(good, Assert.Single(result.Compiled!.Pack.Simulation.ArmorKit!.OverTime));
        }
        Assert.Equal((20, 3), (row.Parts, (row with { Seconds = 0.3, Period = 0.1 }).Parts));
        Assert.DoesNotContain("overTime", System.Text.Encoding.UTF8.GetString(PackWriter.Write(With())[PackFiles.Simulation].Span), StringComparison.Ordinal);

        void Refused(GamePack pack, string code, string field) =>
            Assert.Equal((code, "simulation.armorKit.overTime" + field), Assert.Single(PackValidator.Validate(pack).Diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Path))));
        Refused(With(row with { Node = "nothing" }), "bad-sim-armor-kit", "[0].node");
        // One a specialization, whose kits fights must then make.
        Refused(With(row, row with { Node = "other" }), "bad-sim-armor-kit", "[1].node");
        var listed = With(row);
        Refused(listed with { Simulation = listed.Simulation with { ArmorKit = listed.Simulation.ArmorKit! with { ReplacedBySpecializations = ["medic"] } } }, "bad-sim-armor-kit", "[0].node");
        foreach (var amounts in new[] { row with { Armor = 0, Health = 0 }, row with { Armor = -1 }, row with { Health = 11 }, row with { Armor = double.NaN } }) { Refused(With(amounts), "bad-sim-armor-kit", "[0]"); }
        foreach (var times in new[] { row with { Seconds = 0 }, row with { Seconds = 61 }, row with { Period = 0 }, row with { Period = 0.3 }, row with { Period = 20 }, row with { Seconds = double.NaN } })
        { Refused(With(times), "bad-sim-armor-kit", "[0].period"); }
        Refused(With(row with { Bonus = "nothing" }), "unknown-stat", "[0].bonus");
    }

    [Fact]
    public void AnArmorKitsReplacementsMustExist()
    {
        var kit = Kit with { ReplacedBySpecializations = ["nobody"], ReplacedByTalents = ["nothing"] };
        Assert.Equal(2, PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { ArmorKit = kit } }).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-armor-kit"));
    }

    [Fact]
    public void DistanceDefaultsValidateAndRoundTrip()
    {
        // P12's shape: an input's default by fight distance, up to 15 m, then beyond.
        var pack = DistancePack with { Simulation = DistancePack.Simulation with { DistanceDefaults = [new() { Input = "hit_rate", Bands = [new() { UpTo = 15, Value = 70 }, new() { Value = 30 }] }] } };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        var entry = Assert.Single(result.Compiled!.Pack.Simulation.DistanceDefaults);
        Assert.Equal("hit_rate", entry.Input);
        Assert.Equal(new (double?, double)[] { (15, 70), (null, 30) }, entry.Bands.Select(band => (band.UpTo, band.Value)));
        // A repeated input ID is reported by the input checks without the distance check failing on it.
        var repeated = pack with { NumericContextInputs = [.. pack.NumericContextInputs, pack.NumericContextInputs[^1]] };
        Assert.Contains(PackValidator.Validate(repeated).Diagnostics, diagnostic => diagnostic.Code == "duplicate-id");
        Assert.DoesNotContain("distanceDefaults", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
    }

    [Fact]
    public void CritPelletIsAnEventAndAHitEvent()
    {
        // R43: Clutch's repair on each critical pellet; a status may also apply on it.
        var pellet = Pack.Simulation.Triggers[0] with { On = "crit_pellet" };
        Assert.Empty(PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { Triggers = [pellet, Pack.Simulation.Triggers[1]] } }).Diagnostics);
    }

    [Fact]
    public void HitPelletIsAnEventAndAHitEvent()
    {
        // Afterburn on a shotgun counts the pellets that land, not the shots; a status may also apply on one.
        var pellet = Pack.Simulation.Triggers[0] with { On = "hit_pellet" };
        Assert.Empty(PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { Triggers = [pellet, Pack.Simulation.Triggers[1]] } }).Diagnostics);
        var status = pellet with { Kind = "status", Status = "burning", ApplyOnHit = true };
        Assert.DoesNotContain(PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { Triggers = [status, Pack.Simulation.Triggers[1]] } }).Diagnostics,
            diagnostic => diagnostic.Message.Contains("applyOnHit", StringComparison.Ordinal));
    }

    [Fact]
    public void ArmorGatesAndStatDurationsValidateAndRoundTrip()
    {
        // Clutch's shape (R41): a post-kill flag lasting a stat's value, and a crit repair while armor is low or the flag holds.
        var repair = Pack.Simulation.Triggers[0] with
        {
            On = "crit",
            Duration = 1,
            Grant = "missing_armor_repair",
            GrantAmount = 0.025,
            WhileArmorBelow = 0.15,
            WhileKey = "stacks"
        };
        var gated = repair with { WhileKey = "", WhileArmorBelow = 0, WhileStatAtLeast = new() { Stat = "armor", Value = 6.5 }, Every = 90, EveryGroup = "shared" };
        var pack = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Duration = 0, DurationStat = "armor" }, Pack.Simulation.Triggers[1], repair, gated, gated with { On = "hit", Talent = Pack.Simulation.Triggers[1].Talent }] } };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        var triggers = result.Compiled!.Pack.Simulation.Triggers;
        Assert.Equal(("armor", 0.0), (triggers[0].DurationStat, triggers[0].Duration));
        Assert.Equal((0.15, "stacks"), (triggers[2].WhileArmorBelow, triggers[2].WhileKey));
        Assert.Equal(new SimStatGate { Stat = "armor", Value = 6.5 }, triggers[3].WhileStatAtLeast);
        Assert.Null(triggers[2].WhileStatAtLeast);
        var below = PackValidator.Load(PackWriter.Write(pack with { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Take(3), gated with { WhileStatAtLeast = null, WhileStatBelow = new() { Stat = "armor", Value = 6 }, EveryGroup = "" }] } }));
        Assert.Empty(below.Diagnostics);
        Assert.Equal(new SimStatGate { Stat = "armor", Value = 6 }, below.Compiled!.Pack.Simulation.Triggers[3].WhileStatBelow);
        Assert.Equal(("shared", ""), (triggers[3].EveryGroup, triggers[2].EveryGroup));
        var written = System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span);
        Assert.DoesNotContain("whileArmorBelow", written, StringComparison.Ordinal);
        Assert.DoesNotContain("whileStatAtLeast", written, StringComparison.Ordinal);
        Assert.DoesNotContain("whileStatBelow", written, StringComparison.Ordinal);
        Assert.DoesNotContain("everyGroup", written, StringComparison.Ordinal);
        Assert.DoesNotContain("durationStat", written, StringComparison.Ordinal);
    }

    [Fact]
    public void CountWindowsValidateAndRoundTrip()
    {
        // Pummel's 20 s drop-off (R38) on a counted buff.
        var pack = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Count = 3, CountWindow = 20 }] } };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(20, result.Compiled!.Pack.Simulation.Triggers[0].CountWindow);
        Assert.DoesNotContain("countWindow", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
    }

    [Fact]
    public void CountLossesValidateAndRoundTrip()
    {
        // ADR 0080: Apex Engine's count loses hits with time, less with two of its skills, and none for a while after one is used.
        var skill = Pack.ActiveSkills[0].ID;
        var loss = new SimCountLoss { Amount = 2, Every = 1, Skills = [skill], Pause = 10 };
        GamePack With(SimCountLoss? loss, Func<SimTriggerDefinition, SimTriggerDefinition>? edit = null) =>
            Pack with { Simulation = Pack.Simulation with { Triggers = [(edit ?? (rule => rule))(Pack.Simulation.Triggers[0] with { Count = 50, CountLoss = loss })] } };
        var loaded = PackValidator.Load(PackWriter.Write(With(loss)));
        Assert.Empty(loaded.Diagnostics);
        var read = loaded.Compiled!.Pack.Simulation.Triggers[0].CountLoss!;
        Assert.Equal((2, 1, 10, (long?)null), (read.Amount, read.Every, read.Pause, read.WithTwo));
        Assert.Equal([skill], read.Skills);
        Assert.DoesNotContain("countLoss", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        int Errors(GamePack pack) => PackValidator.Validate(pack).Diagnostics.Count(diagnostic => diagnostic.Code == "bad-sim-trigger");
        Assert.Equal(0, Errors(With(new() { Amount = 2, Every = 1 })));
        Assert.True(new SimCountLoss { Amount = 2, Every = 1, Skills = ["a", "b"], WithTwo = 0 }.Fits);
        foreach (var wrong in new[]
        {
            loss with { Amount = 0 }, loss with { Amount = 10001 }, loss with { Every = 0.05 }, loss with { Every = double.NaN }, loss with { Pause = -1 }, loss with { Pause = 601 },
            loss with { Skills = [] }, loss with { Pause = 0 }, loss with { Skills = [skill, skill] }, loss with { WithTwo = 1 }, loss with { Skills = ["nothing"] },
            new SimCountLoss { Amount = 2, Every = 1, Skills = ["a", "b"], WithTwo = 3 }, new SimCountLoss { Amount = 2, Every = 1, Skills = ["a", "b"], WithTwo = -1 }
        })
        { Assert.True(Errors(With(wrong)) > 0, $"{wrong}"); }
        Assert.Equal(1, Errors(With(loss, rule => rule with { Count = 0 })));
        Assert.Equal(1, Errors(With(loss, rule => rule with { CountWindow = 20 })));
    }

    [Fact]
    public void HolsteredGainsValidateAndRoundTrip()
    {
        // Quick Draw's shape (R38): a stacks rule with no event that gains while no tagged weapon is in hand, forcing a headshot
        // while it holds stacks and spent by a tagged shot.
        var stacks = Pack.Simulation.Triggers[1];
        var pack = Pack with
        {
            Simulation = Pack.Simulation with
            { Triggers = [stacks with { On = "", GainWhileHolstered = 0.3, ConsumeOn = "shot", WeaponTags = ["weapon_type_rifle"], ForceHeadshot = true }] }
        };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        var rule = result.Compiled!.Pack.Simulation.Triggers[0];
        Assert.Equal((0.3, true, ""), (rule.GainWhileHolstered, rule.ForceHeadshot, rule.On));
    }

    [Fact]
    public void TalentDamageValidatesAndRoundTrips()
    {
        // Toxic Delivery's channel (R38): a total spread over 0.5 s ticks for 10 s.
        var pack = Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = "talent_killer", On = "status_applied", Total = "armor", Duration = 10, Period = 0.5 }] } };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(pack.Simulation.TalentDamage, result.Compiled!.Pack.Simulation.TalentDamage);
        Assert.DoesNotContain("talentDamage", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        // One stack is the default, and the writer leaves it out.
        Assert.Equal(1, result.Compiled.Pack.Simulation.TalentDamage[0].MaxStacks);
        Assert.DoesNotContain("maxStacks", System.Text.Encoding.UTF8.GetString(PackWriter.Write(pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
    }

    [Fact]
    public void StackedTalentDamageValidatesAndRoundTrips()
    {
        // Plague of the Outcasts' shape: every hit starts a debuff, up to 50 on a target.
        var pack = Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = "talent_killer", On = "hit", Total = "armor", Duration = 10, Period = 0.5, MaxStacks = 50 }] } };
        var files = PackWriter.Write(pack);
        Assert.Contains("\"maxStacks\": 50", System.Text.Encoding.UTF8.GetString(files[PackFiles.Simulation].Span), StringComparison.Ordinal);
        var result = PackValidator.Load(files);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(pack.Simulation.TalentDamage, result.Compiled!.Pack.Simulation.TalentDamage);
    }

    [Fact]
    public void ARulesRequiredContextValidatesAndRoundTrips()
    {
        // Calculated's shape: a rule that takes part only in a fight whose context holds a selector value.
        var pack = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("headshot_mode", "headshot") }] } };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        Assert.Equal("headshot", result.Compiled!.Pack.Simulation.Triggers[0].RequiresContext!["headshot_mode"]);
        Assert.Null(PackValidator.Load(PackWriter.Write(Pack)).Compiled!.Pack.Simulation.Triggers[0].RequiresContext);
    }

    [Fact]
    public void AChanceAndTheSkillKillEventValidateAndRoundTrip()
    {
        // Skilled's shape: a skill kill has a 25% chance to reset skill cooldowns.
        var pack = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { On = "skill_kill", Chance = 0.25, Grant = "skill_cooldown", GrantAmount = 1 }] } };
        var files = PackWriter.Write(pack);
        Assert.Contains("\"chance\": 0.25", System.Text.Encoding.UTF8.GetString(files[PackFiles.Simulation].Span), StringComparison.Ordinal);
        var result = PackValidator.Load(files);
        Assert.Empty(result.Diagnostics);
        Assert.Equal((0.25, "skill_kill"), (result.Compiled!.Pack.Simulation.Triggers[0].Chance, result.Compiled.Pack.Simulation.Triggers[0].On));
        // 1 is the default, and the writer leaves it out.
        Assert.Equal(1, PackValidator.Load(PackWriter.Write(Pack)).Compiled!.Pack.Simulation.Triggers[0].Chance);
        Assert.DoesNotContain("\"chance\"", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
    }

    [Fact]
    public void ThePrototypeLayoutValidatesAndRoundTrips()
    {
        // R74: the game's loot quality colour for Prototype, beside the rarities.
        var pack = Layout(layout => layout with { Prototype = new() { Name = "Prototype", Color = "#AD78F1" } });
        var files = PackWriter.Write(pack);
        Assert.Contains("\"prototype\"", System.Text.Encoding.UTF8.GetString(files[PackFiles.Presentation].Span), StringComparison.Ordinal);
        var result = PackValidator.Load(files);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(new LayoutPrototype { Name = "Prototype", Color = "#AD78F1" }, result.Compiled!.Pack.Presentation.Layout!.Prototype);
        // A pack without one writes none, and reads back without one.
        Assert.DoesNotContain("\"prototype\"", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Presentation].Span), StringComparison.Ordinal);
        Assert.Null(PackValidator.Load(PackWriter.Write(Pack)).Compiled!.Pack.Presentation.Layout!.Prototype);
    }

    [Fact]
    public void GrantsValidateAndRoundTrip()
    {
        // Ablative Nano-Plating's self part (R36): temporary armor each time the rule fires.
        var pack = Pack with
        {
            Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "temporary_armor", GrantAmount = 0.8, GrantDuration = 10 }] }
        };
        var result = PackValidator.Load(PackWriter.Write(pack));
        Assert.Empty(result.Diagnostics);
        var rule = result.Compiled!.Pack.Simulation.Triggers[0];
        Assert.Equal(("temporary_armor", 0.8, 10.0), (rule.Grant, rule.GrantAmount, rule.GrantDuration));
        // R41: Preservation's repair over time, Clutch's share of missing armor and Doctor Home's instant kit.
        // P13: a reset (Skilled), a share (Calculated's 10%) and seconds (Tag Team's 6 s) off skill cooldowns, and a kit kept (Efficient).
        foreach (var (grant, amount, duration, instances) in new[] { ("armor_repair", 0.1, 5.0, "independent"), ("missing_armor_repair", 0.025, 0.0, ""), ("armor_repair", 0.5, 0.0, ""),
            ("skill_cooldown", 1.0, 0.0, ""), ("skill_cooldown", 0.1, 0.0, ""), ("skill_cooldown_seconds", 6.0, 0.0, ""), ("armor_kit_refund", 1.0, 0.0, "") })
        {
            var repaired = Pack with
            {
                Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { On = grant == "armor_kit_refund" ? "armor_kit" : Pack.Simulation.Triggers[0].On, Grant = grant, GrantAmount = amount, GrantDuration = duration, GrantInstances = instances }] }
            };
            var loaded = PackValidator.Load(PackWriter.Write(repaired));
            Assert.Empty(loaded.Diagnostics);
            var back = loaded.Compiled!.Pack.Simulation.Triggers[0];
            Assert.Equal((grant, amount, duration, instances), (back.Grant, back.GrantAmount, back.GrantDuration, back.GrantInstances));
        }
        // R85: Ignited's one count taking weapon and skill kills.
        var ignited = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "status", Status = "burning", Duration = 7, Count = 4, Also = [new() { On = "skill_kill" }] }] } };
        var loadedIgnited = PackValidator.Load(PackWriter.Write(ignited));
        Assert.Empty(loadedIgnited.Diagnostics);
        Assert.Equal("skill_kill", Assert.Single(loadedIgnited.Compiled!.Pack.Simulation.Triggers[0].Also).On);
        // R86: the pack's JSON may leave the status also's gain out, as the schema says; a stacks also without one is refused.
        var bytes = PackWriter.Write(ignited).ToDictionary(pair => pair.Key, pair => pair.Value);
        var simulation = System.Text.Encoding.UTF8.GetString(bytes[PackFiles.Simulation].Span);
        Assert.DoesNotContain("\"gain\"", simulation, StringComparison.Ordinal);
        Assert.Empty(PackValidator.Load(bytes).Diagnostics);
        var stacksWithout = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { Also = [new() { On = "headshot" }] }] } };
        Assert.Contains(PackValidator.Load(PackWriter.Write(stacksWithout)).Diagnostics, entry => entry.Code == "bad-sim-trigger" && entry.Message.Contains("positive gains", StringComparison.Ordinal));
        // ADR 0013: a pass-on, a spread and a blast keep their shapes through a write and load.
        var passingOn = Pack with { Simulation = Pack.Simulation with { TalentDamage = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "hit", Total = Pack.Stats[0].ID, Duration = 10, Period = 1 }], PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 25 }] } };
        var loadedPassOn = PackValidator.Load(PackWriter.Write(passingOn));
        Assert.Empty(loadedPassOn.Diagnostics);
        Assert.Equal(25d, Assert.Single(loadedPassOn.Compiled!.Pack.Simulation.PassOns).Within);
        var trapping = Pack with { Simulation = Pack.Simulation with { Traps = [new() { Talent = Pack.Simulation.Triggers[0].Talent, TagAfter = 0.5, MaxTags = 10, Status = "shocked", StatusDuration = 10, Every = 30, Cut = 10 }] } };
        var loadedTrap = PackValidator.Load(PackWriter.Write(trapping));
        Assert.Empty(loadedTrap.Diagnostics);
        var trap = Assert.Single(loadedTrap.Compiled!.Pack.Simulation.Traps);
        Assert.Equal((0.5, 10, "shocked", 10d, 30d, 10d), (trap.TagAfter, trap.MaxTags, trap.Status, trap.StatusDuration, trap.Every, trap.Cut));
        var redirecting = Pack with { Simulation = Pack.Simulation with { Redirects = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Share = 0.5, Within = 30 }] } };
        var loadedRedirect = PackValidator.Load(PackWriter.Write(redirecting));
        Assert.Empty(loadedRedirect.Diagnostics);
        var redirect = Assert.Single(loadedRedirect.Compiled!.Pack.Simulation.Redirects);
        Assert.Equal((0.5, 30d), (redirect.Share, redirect.Within));
        var statusPassingOn = Pack with { Simulation = Pack.Simulation with { PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 10, Status = "any", Share = 0.5, To = "all" }] } };
        var loadedStatusPassOn = PackValidator.Load(PackWriter.Write(statusPassingOn));
        Assert.Empty(loadedStatusPassOn.Diagnostics);
        var statusPassOn = Assert.Single(loadedStatusPassOn.Compiled!.Pack.Simulation.PassOns);
        Assert.Equal(("any", 0.5, "all"), (statusPassOn.Status, statusPassOn.Share, statusPassOn.To));
        // Proliferation's shape: the reach and share from stats, and neither number written.
        var statPassingOn = Pack with { Simulation = Pack.Simulation with { PassOns = [new() { Talent = Pack.Simulation.Triggers[0].Talent, WithinStat = Pack.Stats[0].ID, Status = "any", ShareStat = Pack.Stats[1].ID, To = "all" }] } };
        var statPassOnBytes = PackWriter.Write(statPassingOn);
        var loadedStatPassOn = PackValidator.Load(statPassOnBytes);
        Assert.Empty(loadedStatPassOn.Diagnostics);
        var statPassOn = Assert.Single(loadedStatPassOn.Compiled!.Pack.Simulation.PassOns);
        Assert.Equal((0d, Pack.Stats[0].ID, 0d, Pack.Stats[1].ID), (statPassOn.Within, statPassOn.WithinStat, statPassOn.Share, statPassOn.ShareStat));
        var statPassOnJson = System.Text.Encoding.UTF8.GetString(statPassOnBytes[PackFiles.Simulation].Span);
        Assert.DoesNotContain("\"within\"", statPassOnJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"share\"", statPassOnJson, StringComparison.Ordinal);
        var spreading = Pack with { Simulation = Pack.Simulation with { Spreads = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 8, Every = 15 }] } };
        var loadedSpread = PackValidator.Load(PackWriter.Write(spreading));
        Assert.Empty(loadedSpread.Diagnostics);
        Assert.Equal((8d, 15d, false), (loadedSpread.Compiled!.Pack.Simulation.Spreads[0].Within, loadedSpread.Compiled.Pack.Simulation.Spreads[0].Every, loadedSpread.Compiled.Pack.Simulation.Spreads[0].SkillStatuses));
        // ADR 0015: a spread and a status pass-on that take skills' own statuses keep the field; without it, it isn't written.
        var copying = Pack with
        {
            Simulation = Pack.Simulation with
            {
                StatusDamage = [new() { Status = "burning", Tick = Pack.Stats[0].ID, Period = 1 }, new() { Status = "bleeding", Tick = Pack.Stats[0].ID, Period = 1 }],
                Spreads = [new() { Talent = Pack.Simulation.Triggers[0].Talent, Within = 8, Every = 15, SkillStatuses = true }],
                PassOns = [new() { Talent = Pack.Simulation.Triggers[1].Talent, Within = 10, Status = "any", Share = 0.5, SkillStatuses = true }]
            }
        };
        // ADR 0016: a skill's area keeps its output through a write and load.
        var withArea = Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Area = Pack.Simulation.Skills[0].Cooldown, AreaFull = Pack.Simulation.Skills[0].Cooldown, AreaEdge = 0.5 }] } };
        var loadedArea = PackValidator.Load(PackWriter.Write(withArea));
        Assert.Empty(loadedArea.Diagnostics);
        var areaRule = loadedArea.Compiled!.Pack.Simulation.Skills[0];
        Assert.Equal((Pack.Simulation.Skills[0].Cooldown, Pack.Simulation.Skills[0].Cooldown, 0.5), (areaRule.Area, areaRule.AreaFull, areaRule.AreaEdge));
        // ADR 0017: a control skill with an area and no impact keeps its field.
        var control = Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Rate = "", Impact = "", Status = "shocked", ControlStatus = true, Area = Pack.Simulation.Skills[0].Window }] } };
        var loadedControl = PackValidator.Load(PackWriter.Write(control));
        Assert.Empty(loadedControl.Diagnostics);
        Assert.True(loadedControl.Compiled!.Pack.Simulation.Skills[0].ControlStatus);
        var copyingBytes = PackWriter.Write(copying);
        var loadedCopying = PackValidator.Load(copyingBytes);
        Assert.Empty(loadedCopying.Diagnostics);
        Assert.True(loadedCopying.Compiled!.Pack.Simulation.Spreads[0].SkillStatuses);
        Assert.True(loadedCopying.Compiled.Pack.Simulation.PassOns[0].SkillStatuses);
        Assert.Contains("\"skillStatuses\": true", System.Text.Encoding.UTF8.GetString(copyingBytes[PackFiles.Simulation].Span), StringComparison.Ordinal);
        Assert.DoesNotContain("skillStatuses", System.Text.Encoding.UTF8.GetString(PackWriter.Write(spreading)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        var blasting = Pack with { Simulation = Pack.Simulation with { StatusDamage = [new() { Status = "bleeding", Tick = Pack.Stats[0].ID, Period = 1 }], Blasts = [new() { Talent = Pack.Simulation.Triggers[0].Talent, On = "headshot_kill", Amount = Pack.Stats[0].ID, Within = 5, Status = "bleeding", StatusDuration = 8 }] } };
        var loadedBlast = PackValidator.Load(PackWriter.Write(blasting));
        Assert.Empty(loadedBlast.Diagnostics);
        var blast = loadedBlast.Compiled!.Pack.Simulation.Blasts[0];
        Assert.Equal(("headshot_kill", 5d, "bleeding", 8d), (blast.On, blast.Within, blast.Status, blast.StatusDuration));
        // R82: Efficient's activation delay, and a kit grant scaled by a stat.
        var efficient = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { ActiveAfter = 10, Grant = "temporary_armor", GrantAmountStat = Pack.Stats[0].ID, GrantDuration = 10 }] } };
        var loadedEfficient = PackValidator.Load(PackWriter.Write(efficient));
        Assert.Empty(loadedEfficient.Diagnostics);
        Assert.Equal((10d, Pack.Stats[0].ID), (loadedEfficient.Compiled!.Pack.Simulation.Triggers[0].ActiveAfter, loadedEfficient.Compiled.Pack.Simulation.Triggers[0].GrantAmountStat));
        // P13: Skilled's banked reset, held until a cooldown starts and landing 1 s after.
        var holding = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "skill_cooldown", GrantAmount = 1, GrantHoldDelay = 1 }] } };
        var held = PackValidator.Load(PackWriter.Write(holding));
        Assert.Empty(held.Diagnostics);
        Assert.Equal(1, held.Compiled!.Pack.Simulation.Triggers[0].GrantHoldDelay);
        // ADR 0052: Camaraderie's blocking mark limit and loss clock from the rise round trip, and aren't written when off.
        var camaraderie = Pack with
        {
            Stats = [.. Pack.Stats, new() { ID = "mark_limit", Name = "Mark limit", Formula = "4" }],
            NumericContextInputs = [.. Pack.NumericContextInputs, new() { ID = "camaraderie", Name = "Camaraderie", Min = 0, Max = 35, Step = 1, Default = 0 }],
            Simulation = Pack.Simulation with
            {
                Triggers = [Pack.Simulation.Triggers[0] with { Kind = "buff", Duration = 10, ResetOn = "target_death", LimitStat = "mark_limit", LimitBlocks = true },
                    Pack.Simulation.Triggers[0] with { Key = "camaraderie", Kind = "stacks", Max = 35, Duration = 0, LossEvery = 10, Loss = [new() { Above = 0, Amount = 1 }], LossFromRise = true }]
            }
        };
        var loadedCamaraderie = PackValidator.Load(PackWriter.Write(camaraderie));
        Assert.Empty(loadedCamaraderie.Diagnostics);
        var (mark, stacks) = (loadedCamaraderie.Compiled!.Pack.Simulation.Triggers[0], loadedCamaraderie.Compiled.Pack.Simulation.Triggers[1]);
        Assert.Equal(("mark_limit", true, false), (mark.LimitStat, mark.LimitBlocks, mark.LossFromRise));
        Assert.Equal((10d, true, false), (stacks.LossEvery, stacks.LossFromRise, stacks.LimitBlocks));
        // Camaraderie's gain per skill at a marked death: on target_death, gated by the mark, naming skills a fight rule makes, each once.
        GamePack PerSkill(Func<SimTriggerDefinition, SimTriggerDefinition> change, params SimTriggerDefinition[] more) => camaraderie with
        {
            Simulation = camaraderie.Simulation with
            {
                Triggers =
                [
                    camaraderie.Simulation.Triggers[0],
                    change(camaraderie.Simulation.Triggers[1] with { On = "target_death", WhileKey = camaraderie.Simulation.Triggers[0].Key, GainPerSkill = ["turret"] }),
                    .. more
                ]
            }
        };
        var loadedPerSkill = PackValidator.Load(PackWriter.Write(PerSkill(rule => rule)));
        Assert.Empty(loadedPerSkill.Diagnostics);
        Assert.Equal(["turret"], loadedPerSkill.Compiled!.Pack.Simulation.Triggers[1].GainPerSkill);
        Assert.DoesNotContain("gainPerSkill", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        foreach (var bad in new Func<SimTriggerDefinition, SimTriggerDefinition>[]
        {
            rule => rule with { GainPerSkill = ["nope"] }, rule => rule with { GainPerSkill = ["turret", "turret"] }, rule => rule with { On = "kill" },
            rule => rule with { WhileKey = "" }, rule => rule with { WhileKey = "camaraderie" }
        })
        {
            Assert.Contains(PackValidator.Validate(PerSkill(bad)).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[1].gainPerSkill");
        }
        // The mark is the only rule on its key (its run start is the one read), and the deaths are the stacks' only gains.
        var markRule = camaraderie.Simulation.Triggers[0];
        var stackRule = camaraderie.Simulation.Triggers[1];
        foreach (var bad in new[]
        {
            PerSkill(rule => rule, markRule with { On = "kill", ResetOn = "", LimitStat = "", LimitBlocks = false }),
            PerSkill(rule => rule, markRule with { On = "skill_hit" }),
            PerSkill(rule => rule, stackRule with { On = "kill", GainPerSkill = [], WhileKey = "" }),
            PerSkill(rule => rule with { Also = [new() { On = "kill", Gain = 1 }] })
        })
        {
            Assert.Contains(PackValidator.Validate(bad).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[1].gainPerSkill");
        }
        // The clock from the rise is no firing rule's: their ticks run from the last shot.
        var firing = camaraderie with { Simulation = camaraderie.Simulation with { Triggers = [camaraderie.Simulation.Triggers[0], camaraderie.Simulation.Triggers[1] with { On = "shot", FiringEvery = 1 }] } };
        Assert.Contains(PackValidator.Validate(firing).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[1].loss");
        Assert.Empty(PackValidator.Validate(firing with { Simulation = firing.Simulation with { Triggers = [firing.Simulation.Triggers[0], firing.Simulation.Triggers[1] with { LossFromRise = false }] } }).Diagnostics);
        Assert.DoesNotContain("limitBlocks", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        Assert.DoesNotContain("lossFromRise", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        // ADR 0053: a cooldown grant naming one skill a fight rule makes (In Plain Sight's Decoy reset): with a delay any, without one a
        // skill whose cooldown runs from its use's end, unstocked.
        GamePack FromEnd(SimTriggerDefinition trigger, bool fromEnd = true, string stock = "") => Pack with
        {
            Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { CooldownFromEnd = fromEnd, Stock = stock }], Triggers = [trigger] }
        };
        var reset = Pack.Simulation.Triggers[0] with { Grant = "skill_cooldown", GrantAmount = 1, GrantSkill = "turret" };
        foreach (var named in new[] { FromEnd(reset), FromEnd(reset with { Grant = "skill_cooldown_seconds", GrantAmount = 5, GrantHoldDelay = 1 }, fromEnd: false) })
        {
            var loadedNamed = PackValidator.Load(PackWriter.Write(named));
            Assert.Empty(loadedNamed.Diagnostics);
            Assert.Equal(named.Simulation.Triggers[0], loadedNamed.Compiled!.Pack.Simulation.Triggers[0]);
        }
        foreach (var atUse in new[] { FromEnd(reset, fromEnd: false), FromEnd(reset, stock: Pack.Stats[0].ID) })
        {
            Assert.Contains(PackValidator.Validate(atUse).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].grantSkill");
        }
        foreach (var bad in new[]
        {
            Pack.Simulation.Triggers[0] with { Grant = "skill_cooldown", GrantAmount = 1, GrantSkill = "nope" },
            Pack.Simulation.Triggers[0] with { Grant = "temporary_armor", GrantAmount = 0.5, GrantDuration = 10, GrantSkill = "turret" },
            Pack.Simulation.Triggers[0] with { GrantSkill = "turret" }
        })
        {
            Assert.Contains(PackValidator.Validate(Pack with { Simulation = Pack.Simulation with { Triggers = [bad] } }).Diagnostics,
                d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].grantSkill");
        }
        var shielded = Pack with { Simulation = Pack.Simulation with { Skills = [Pack.Simulation.Skills[0] with { Rate = "", Window = "", Impact = "", Shield = "damage" }] } };
        Assert.Contains(PackValidator.Validate(shielded with { Simulation = shielded.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Grant = "skill_cooldown", GrantAmount = 1, GrantSkill = "turret" }] } }).Diagnostics,
            d => d.Code == "bad-sim-trigger" && d.Path == "simulation.triggers[0].grantSkill");
        Assert.DoesNotContain("grantHoldDelay", System.Text.Encoding.UTF8.GetString(PackWriter.Write(pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        Assert.DoesNotContain("grantInstances", System.Text.Encoding.UTF8.GetString(PackWriter.Write(pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
        Assert.DoesNotContain("\"grant", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
    }

    [Fact]
    public void WeaponTagsAndForcedHeadshotsValidateAndRoundTrip()
    {
        // Resolved's and Quick Draw's shapes (R36): a rule that reacts only to events from weapons with these tags, and a ready
        // rule that forces the next hit to a headshot.
        var pack = Pack with
        {
            Simulation = Pack.Simulation with
            { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready", On = "hit", Duration = 2, ForceHeadshot = true, WeaponTags = ["weapon_type_rifle"] }] }
        };
        var files = PackWriter.Write(pack);
        var result = PackValidator.Load(files);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(["weapon_type_rifle"], result.Compiled!.Pack.Simulation.Triggers[0].WeaponTags);
        Assert.True(result.Compiled.Pack.Simulation.Triggers[0].ForceHeadshot);
        Assert.DoesNotContain("weaponTags", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack)[PackFiles.Simulation].Span), StringComparison.Ordinal);
    }

    [Fact]
    public void ASelectorWithADefaultMayBeDrivenOnlyByAPhasedDistanceRule()
    {
        // A buff rule turns its key off by removing it, which would expose the default; a phased distance rule always sets a value.
        var rule = Pack.Simulation.Triggers[0];
        var selector = Pack.Selectors.First(entry => entry.ID == rule.Key);
        var withDefault = Pack with { Selectors = [.. Pack.Selectors.Select(entry => entry.ID == rule.Key ? entry with { Default = selector.Values[0] } : entry)] };
        Assert.Contains(PackValidator.Validate(withDefault).Diagnostics, diagnostic => diagnostic.Code == "selector-default");
        var banded = withDefault with
        {
            Simulation = withDefault.Simulation with
            {
                Triggers = [rule with { Kind = "distance", On = "", Duration = 0, Phases = [new() { Until = 15, Value = selector.Values[0] }] }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(banded).Diagnostics, diagnostic => diagnostic.Code == "selector-default");
    }

    [Fact]
    public void AcceptsChemicalAgentsTwoStacksRulesOnOneKey()
    {
        // Its enemy part and its player part: one talent's, shaped alike, each gaining its own way.
        var talent = Pack.Simulation.Triggers[0].Talent;
        var enemy = new SimTriggerDefinition { Talent = talent, Key = "stacks", Kind = "stacks", On = "second", Max = 5, Duration = 5, Refresh = true, Decay = 1, WhileStatus = "any" };
        var shared = Pack with { Simulation = Pack.Simulation with { Triggers = [enemy, enemy with { Gain = 2, WhileStatus = "", WhilePlayerStatus = "any" }] } };
        Assert.DoesNotContain(PackValidator.Validate(shared).Diagnostics, diagnostic => diagnostic.Severity == "error");
    }

    [Fact]
    public void AcceptsASharedBuffRuleAndRefusesItOnlyForShareCopies()
    {
        var shared = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { ShareCopies = true }] } };
        Assert.DoesNotContain(PackValidator.Validate(shared).Diagnostics, diagnostic => diagnostic.Severity == "error");
        // The ready rule refused above is valid without shareCopies, so that refusal is shareCopies' own.
        var ready = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready" }] } };
        Assert.DoesNotContain(PackValidator.Validate(ready).Diagnostics, diagnostic => diagnostic.Severity == "error");
        var refused = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready", ShareCopies = true }] } };
        Assert.Contains(PackValidator.Validate(refused).Diagnostics, diagnostic => diagnostic.Message.Contains("shareCopies", StringComparison.Ordinal));
    }

    [Fact]
    public void AcceptsAPrimedReadyRule()
    {
        var rules = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { Kind = "ready", On = "", Duration = 0, PrimeHolstered = 10 }] } };
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, diagnostic => diagnostic.Severity == "error");
    }

    [Fact]
    public void AcceptsCoverShootersSingleTimerAndKillRefresh()
    {
        // R112: stacks per shot, one 15 s timer from the first, restarted by a kill.
        var rules = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { Duration = 15, FromFirstGain = true, RefreshOn = "kill" }] } };
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, diagnostic => diagnostic.Severity == "error");
    }

    [Fact]
    public void AcceptsARefreshOnATimedBuff()
    {
        var rules = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { On = "swapped", RefreshOn = "kill" }] } };
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, diagnostic => diagnostic.Severity == "error");
    }

    [Fact]
    public void AcceptsARuleGatedOnAStatusOnThePlayerAndWarnsWhenNothingPutsItOn()
    {
        var rules = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[0] with { WhilePlayerStatus = "any" }] } };
        var diagnostics = PackValidator.Validate(rules).Diagnostics;
        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Severity == "error");
        Assert.Contains(diagnostics, diagnostic => diagnostic.Code == "sim-player-status-unapplied" && diagnostic.Path == "simulation.triggers[0].whilePlayerStatus");
    }

    [Fact]
    public void WarnsWhenEveryStatusOnThePlayerIsLeftOut()
    {
        // R122: with ensnared left out of any, a pack whose enemies only ensnare the player never opens the rule.
        var diagnosticsFor = (string status) => PackValidator.Validate(Rated with
        {
            Simulation = Rated.Simulation with
            {
                EnemyStatuses = [new() { Target = 1, Status = status, Duration = 2 }],
                Triggers = [Pack.Simulation.Triggers[0] with { WhilePlayerStatus = "any", AnyStatusExcept = ["ensnared"] }]
            }
        }).Diagnostics;
        Assert.Contains(diagnosticsFor("ensnared"), diagnostic => diagnostic.Code == "sim-player-status-unapplied");
        Assert.DoesNotContain(diagnosticsFor("blinded"), diagnostic => diagnostic.Code == "sim-player-status-unapplied");
    }

    [Fact]
    public void AcceptsStatusesEnemiesPutOnThePlayer()
    {
        // ADR 0018: a damaging status with its tick and resistances, and a control status with a duration only.
        var rules = Rated with
        {
            Simulation = Rated.Simulation with
            {
                EnemyStatuses = [new() { Target = 1, Status = "bleeding", Duration = 2, Tick = "armor", Period = 0.5, TickOnApply = true, Resistances = ["armor", "skill_tier"], MinDuration = 0.5 },
                    new() { Target = 2, Status = "shocked", Duration = 3 }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, diagnostic => diagnostic.Severity == "error");
    }

    [Fact]
    public void AcceptsAnIncomingDefault()
    {
        var rules = Rated with { Simulation = Rated.Simulation with { IncomingDefaults = [new() { Input = "enemy_target", Value = 1 }] } };
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, diagnostic => diagnostic.Severity == "error");
    }

    // Cover Shooter's shape: a stacks rule with an event may be gated on a selector too (P13).
    [Fact]
    public void AcceptsRequiresOnAStacksRuleWithAnEvent()
    {
        var rules = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("overwatch_active", "true") }] } };
        var result = PackValidator.Validate(rules);
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == "error");
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void RejectsInvalidPacks(string name)
    {
        var (pack, code, path) = Cases[name];
        var result = PackValidator.Validate(pack());
        Assert.Null(result.Compiled);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Severity == "error" && diagnostic.Code == code && diagnostic.Path == path);
    }

    [Fact]
    public void CountRulesTakeAnInputOrACondition()
    {
        foreach (var rule in new SimTriggerDefinition[] {
            new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5 },
            new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, On = "reload_end", Within = 15 },
            new() { Talent = "talent_killer", Key = "armed", Kind = "count", AtLeast = 2, Within = 10 },
            new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, On = "second", Status = "bleeding", Within = 15 } })
        {
            Assert.DoesNotContain(PackValidator.Validate(CountRule(rule)).Diagnostics, diagnostic => diagnostic.Severity == "error");
            // A pack read from files holds its lists differently, and must pass too.
            Assert.DoesNotContain(PackValidator.Load(PackWriter.Write(CountRule(rule))).Diagnostics, diagnostic => diagnostic.Severity == "error");
            // The same rule for another talent may share the key, as a talent and its Perfect version do.
            var shared = CountRule(rule, rule with { Talent = Pack.Talents.First(talent => talent.ID != rule.Talent).ID });
            Assert.DoesNotContain(PackValidator.Load(PackWriter.Write(shared)).Diagnostics, diagnostic => diagnostic.Severity == "error");
        }
    }

    [Fact]
    public void TwoTalentsMayShareACountAndItsReading()
    {
        SimTriggerDefinition Count(string talent) => new() { Talent = talent, Key = "foes", Kind = "count", Max = 5, On = "second", Status = "bleeding" };
        SimTriggerDefinition Reading(string talent) => new() { Talent = talent, Key = "foes", Kind = "status", Status = "bleeding" };
        var pack = CountRule(Count("talent_killer"), Count("talent_party"));
        pack = pack with { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers, Reading("talent_killer"), Reading("talent_party")] } };
        Assert.DoesNotContain(PackValidator.Load(PackWriter.Write(pack)).Diagnostics, diagnostic => diagnostic.Severity == "error");
    }

    [Fact]
    public void ACountMayShareAKeyWithItsTalentsReading()
    {
        var pack = CountRule(new() { Talent = "talent_killer", Key = "foes", Kind = "count", Max = 5, On = "second", Status = "bleeding" }, new() { Talent = "talent_killer", Key = "foes", Kind = "status", Status = "bleeding" });
        Assert.DoesNotContain(PackValidator.Load(PackWriter.Write(pack)).Diagnostics, diagnostic => diagnostic.Severity == "error");
    }

    [Fact]
    public void AlsoResetOnSurvivesTheFiles()
    {
        var pack = Pack with { Simulation = Pack.Simulation with { Triggers = [Pack.Simulation.Triggers[1] with { ResetOn = "kill", AlsoResetOn = "target_changed" }] } };
        Assert.Equal("target_changed", Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(pack)).Compiled).Pack.Simulation.Triggers[0].AlsoResetOn);
    }

    [Fact]
    public void ArmorBonusesSurviveTheFiles()
    {
        var pack = Pack with
        {
            Simulation = Pack.Simulation with
            {
                Skills = [Pack.Simulation.Skills[0] with { RateArmorBonus = "armor" }],
                StatusDamage = [new() { Status = "burning", Tick = "armor", Period = .5, ArmorBonus = "armor", DurationBonus = "armor" }]
            }
        };
        var read = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(PackWriter.Write(pack)).Compiled).Pack;
        Assert.Equal("armor", read.Simulation.Skills[0].RateArmorBonus);
        Assert.Equal("armor", read.Simulation.StatusDamage[0].ArmorBonus);
        // ADR 0043's duration bonus too; a pack without one writes none.
        Assert.Equal("armor", read.Simulation.StatusDamage[0].DurationBonus);
        Assert.DoesNotContain("durationBonus", System.Text.Encoding.UTF8.GetString(PackWriter.Write(Pack with
        { Simulation = Pack.Simulation with { StatusDamage = [new() { Status = "burning", Tick = "armor", Period = .5 }] } })[PackFiles.Simulation].Span), StringComparison.Ordinal);
    }

    [Fact]
    public void ASkillRuleMayBeAnImpactOnACooldown()
    {
        var pack = Pack with { Simulation = Pack.Simulation with { Skills = [new() { Skill = "turret", Impact = "damage", Cooldown = "duration" }] } };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, diagnostic => diagnostic.Severity == "error");
        // A window may come round by its own end, with no cooldown.
        var fromEnd = Pack with { Simulation = Pack.Simulation with { Skills = [new() { Skill = "turret", Rate = "dps", Window = "duration", CooldownFromEnd = true }] } };
        Assert.DoesNotContain(PackValidator.Validate(fromEnd).Diagnostics, diagnostic => diagnostic.Severity == "error");
    }

    [Fact]
    public void AdvisoryDiagnosticsKeepTheCompiledPack()
    {
        var unreachable = PackValidator.Validate(Pack with { Sets = [Pack.Sets[0] with { Bonuses = [Pack.Sets[0].Bonuses[0] with { Pieces = 2 }] }] });
        Assert.NotNull(unreachable.Compiled);
        Assert.Equal("unreachable-bonus", Assert.Single(unreachable.Diagnostics).Code);
        var undeclared = PackValidator.Validate(Pack with { Capabilities = [] });
        Assert.NotNull(undeclared.Compiled);
        Assert.Equal(Pack.Capabilities.Length, undeclared.Diagnostics.Count(diagnostic => diagnostic.Severity == "warning" && diagnostic.Code == "capability-undeclared"));
    }

    [Fact]
    public void DiagnosticsFollowTraversalOrder()
    {
        var pack = Pack with
        {
            Stats = [Pack.Stats[0] with { Format = "bad" }, .. Pack.Stats[1..]],
            Mods = [Pack.Mods[0] with { Modifiers = [Pack.Mods[0].Modifiers[0] with { Op = "inc", Value = new("missing") }] }],
            Presentation = Pack.Presentation with { Theme = Pack.Presentation.Theme! with { Variant = "dim" } },
            LegacyShareOrder = Pack.LegacyShareOrder with { Slots = ["hat"] }
        };
        var first = PackValidator.Validate(pack).Diagnostics;
        // Rules checks, then expressions, then presentation, then share codes; never re-sorted.
        Assert.Equal(new[] { "invalid-format", "invalid-modifier-op", "unknown-stat", "bad-theme-variant", "unknown-slot" }, Codes(first));
        Assert.Equal(first, PackValidator.Validate(pack).Diagnostics);
    }

    [Fact]
    public void RejectsWeaponTalentsWhileHolsteredOnlyOutsideWeaponSlots()
    {
        // talent_holster is choosable on rifles, so whileHolstered is meaningful there.
        Assert.Empty(PackValidator.Validate(Pack).Diagnostics.Where(diagnostic => diagnostic.Code == "invalid-while-holstered"));
        var gearOnly = Pack with { Items = [.. Pack.Items.Select(item => item.Slot == "mask" ? item : item with { TalentSlots = [] })] };
        Assert.Contains(PackValidator.Validate(gearOnly).Diagnostics, diagnostic => diagnostic.Code == "invalid-while-holstered" && diagnostic.Path == "talents.talent_holster.modifiers[0].whileHolstered");
    }
}
