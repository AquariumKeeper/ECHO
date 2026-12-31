using System.Collections.Immutable;
using CharacterPlanner.Core.Expressions;

namespace CharacterPlanner.Core.Packs;

// The in-memory Division 2 pack (schema v2, docs/PACK_SCHEMA_V2.md). These records
// are independent of any file format: the v2 loader and the legacy v1 converter both
// produce them. Shared templates are already expanded here.

public static class ModifierOps
{
    public const string Flat = "flat";
    public const string Mult = "mult";
    public const string Override = "override";

    public static bool IsKnown(string op) => op is Flat or Mult or Override;
}

public static class StatFormats
{
    public const string Integer = "integer";
    public const string Decimal = "decimal";
    public const string Percent = "percent";

    public static bool IsKnown(string format) => format is Integer or Decimal or Percent;
}

/// <summary>What a skill preview output is, when it is one a view picks out: a damage estimate, a rate, a shield's health or its regeneration.</summary>
public static class PreviewOutputKinds
{
    public const string Damage = "damage";
    public const string Rate = "rate";
    public const string Shield = "shield";
    public const string Regeneration = "regeneration";

    public static bool IsKnown(string kind) => kind is "" or Damage or Rate or Shield or Regeneration;
}

public sealed record StatModifier
{
    public string Stat { get; init; } = "";
    public string Op { get; init; } = "";
    public ModifierValue Value { get; init; }
    /// <summary>An optional expression; it may use functions and context values but no stats.</summary>
    public string When { get; init; } = "";
    /// <summary>Selector id to required value. Every entry must match the current assumptions.</summary>
    public ImmutableDictionary<string, string>? RequiresContext { get; init; }
    /// <summary>Applies only while the owning weapon is holstered (talents on weapons only).</summary>
    public bool WhileHolstered { get; init; }
}

public sealed record StatDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string ShortName { get; init; } = "";
    public string Description { get; init; } = "";
    public string Format { get; init; } = StatFormats.Integer;
    public double? Min { get; init; }
    public double? Max { get; init; }
    public string Formula { get; init; } = "";
}

/// <summary>A declared on/off or choice assumption that modifier gates may read.</summary>
public sealed record SelectorDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Section { get; init; } = "";
    public ImmutableArray<string> Values { get; init; } = [];
    /// <summary>
    /// The value an unset selector reads, one of <see cref="Values"/>; empty for none, so an unset selector matches no
    /// <c>requires</c>. Versatile's bands (ADR 0019): "any", the weapon's own band, keeps its bonus where no distance is known.
    /// </summary>
    public string Default { get; init; } = "";
}

public sealed record NumericContextInputDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public double Min { get; init; }
    public double Max { get; init; }
    public double Step { get; init; } = 1;
    public double Default { get; init; }
    public bool Global { get; init; }
    /// <summary>Empty when the input has no labelled options.</summary>
    public ImmutableArray<NumericContextOption> Options { get; init; } = [];
    public string Group { get; init; } = "";
    public string GroupName { get; init; } = "";
    public string Section { get; init; } = "";

    /// <summary>Finite, within bounds and on a step; the resolver falls back to the default otherwise.</summary>
    public bool Accepts(double value) => double.IsFinite(value) && value >= Min && value <= Max && IsAligned(value, Min, Step);

    /// <summary>A value's option label, or the value itself as invariant text when it has none.</summary>
    public string Shown(double value) => Options.IsDefaultOrEmpty || Options.FirstOrDefault(option => option.Value == value) is not { } option
        ? value.ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture) : option.Label;

    internal static bool IsAligned(double value, double min, double step) => Math.Abs((value - min) / step - Math.Round((value - min) / step)) <= StepTolerance.NumericInput;

    /// <summary>An accepted value moved exactly onto its step, so a 0/1 toggle stores exactly 0 or 1.</summary>
    public double Snap(double value) => Accepts(value)
        ? Math.Clamp(Math.Round(Min + Math.Round((value - Min) / Step) * Step, 12), Min, Max)
        : value;
}

public sealed record NumericContextOption(double Value, string Label);

public sealed record BuildOutputDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Format { get; init; } = "";
    public string Formula { get; init; } = "";
}

public sealed record AttributeDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>The stat the rolled value is added to (attributes are always flat).</summary>
    public string Stat { get; init; } = "";
    public double Min { get; init; }
    public double Max { get; init; }
    public double Step { get; init; }
    public string Format { get; init; } = StatFormats.Decimal;
    public string Category { get; init; } = "";
    public bool Core { get; init; }
    public double? PrototypeMin { get; init; }
    public double? PrototypeMax { get; init; }
    public string CountStat { get; init; } = "";
}

public sealed record ItemAttributeChoice
{
    public string AttributeID { get; init; } = "";
    public double? Min { get; init; }
    public double? Max { get; init; }
    public double? Step { get; init; }
    /// <summary>
    /// A stat a valid configured roll of this choice adds 1 to, beside the attribute's own count stat. Being on the slot
    /// choice, it counts only rolls on the items using that slot template (Slotted's colour counts on the Investor mask).
    /// </summary>
    public string CountStat { get; init; } = "";
}

public sealed record ItemAttributeSlotDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public ImmutableArray<ItemAttributeChoice> Choices { get; init; } = [];
}

public sealed record ItemModSlotDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public ImmutableArray<string> Choices { get; init; } = [];
}

public sealed record ItemTalentSlotDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public ImmutableArray<string> Choices { get; init; } = [];
}

public sealed record ItemUpgradeDefinition
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public long MaxRank { get; init; }
    public ImmutableArray<StatModifier> ModifiersPerRank { get; init; } = [];
}

public sealed record WeaponBaseStat(string Stat, double Value);

public sealed record SlotDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public ImmutableArray<string> Accepts { get; init; } = [];
    /// <summary>The slot can hold the active weapon, selected by the weapon_slot assumption.</summary>
    public bool Weapon { get; init; }
}

public sealed record ItemDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Slot { get; init; } = "";
    public ImmutableArray<string> Tags { get; init; } = [];
    /// <summary>Base stats overridden while this weapon is active, in authored order. Empty for non-weapons.</summary>
    public ImmutableArray<WeaponBaseStat> Weapon { get; init; } = [];
    public ImmutableArray<StatModifier> Modifiers { get; init; } = [];
    public ImmutableArray<ItemAttributeSlotDefinition> AttributeSlots { get; init; } = [];
    public ImmutableArray<ItemModSlotDefinition> ModSlots { get; init; } = [];
    public ImmutableArray<ItemTalentSlotDefinition> TalentSlots { get; init; } = [];
    public ItemUpgradeDefinition? Upgrade { get; init; }
}

public sealed record ModDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public ImmutableArray<StatModifier> Modifiers { get; init; } = [];
    public string RollAttributeID { get; init; } = "";
}

public sealed record TalentCopyDefinition
{
    public string From { get; init; } = "";
    public string To { get; init; } = "";
    public string SameTagPrefix { get; init; } = "";
    public ImmutableArray<string> ExcludeTags { get; init; } = [];
    public ImmutableArray<string> ExcludeTalents { get; init; } = [];
}

public sealed record AllyEffect
{
    public string ID { get; init; } = "";
    public string Stack { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public ImmutableArray<StatModifier> Modifiers { get; init; } = [];
}

/// <summary>
/// An ally effect with the name of what gives it, a talent or a node's specialization, and its path in the pack, under which
/// its formulas are compiled.
/// </summary>
public sealed record AllyEffectSource(AllyEffect Effect, string Source, string Path)
{
    public static IEnumerable<AllyEffectSource> Of(TalentDefinition talent)
    {
        ArgumentNullException.ThrowIfNull(talent);
        return talent.AllyEffects.Select(effect => new AllyEffectSource(effect, talent.Name, $"talents.{talent.ID}.allyEffects.{effect.ID}"));
    }

    public static IEnumerable<AllyEffectSource> Of(SpecializationDefinition specialization, SpecializationNodeDefinition node)
    {
        ArgumentNullException.ThrowIfNull(specialization);
        ArgumentNullException.ThrowIfNull(node);
        return node.AllyEffects.Select(effect => new AllyEffectSource(effect, specialization.Name, $"specializations.{specialization.ID}.nodes.{node.ID}.allyEffects.{effect.ID}"));
    }

    /// <summary>Every ally effect of a pack: the talents' first, then the nodes'.</summary>
    public static IEnumerable<AllyEffectSource> In(GamePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        return pack.Talents.SelectMany(Of).Concat(pack.Specializations.SelectMany(specialization => specialization.Nodes.SelectMany(node => Of(specialization, node))));
    }
}

public sealed record TalentDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public ImmutableArray<StatModifier> Modifiers { get; init; } = [];
    public ImmutableArray<string> ModeledBySets { get; init; } = [];
    public long SetPieceCredit { get; init; }
    public TalentCopyDefinition? CopiesTalent { get; init; }
    public ImmutableArray<AllyEffect> AllyEffects { get; init; } = [];
    /// <summary>The producer's source audit of how much of the talent's mechanic the pack models (R35); null when not audited.</summary>
    public TalentCoverage? Coverage { get; init; }
}

/// <summary>
/// A producer's comparison of a talent's source mechanic with what the pack models: <c>complete</c>, <c>partial</c>,
/// <c>utility</c> (nothing to model for damage, armor or skill stats), <c>unmodeled</c> or <c>unknown</c>.
/// <see cref="Omits"/> names what is left out (partial, unmodeled, unknown); <see cref="SettleBy"/> names the reading that
/// would decide an unknown.
/// </summary>
public sealed record TalentCoverage
{
    public static readonly ImmutableArray<string> Statuses = ["complete", "partial", "utility", "unmodeled", "unknown"];
    public string Status { get; init; } = "";
    public ImmutableArray<string> Omits { get; init; } = [];
    public string Evidence { get; init; } = "";
    public string SettleBy { get; init; } = "";
}

public sealed record SetBonus
{
    public long Pieces { get; init; }
    public ImmutableArray<StatModifier> Modifiers { get; init; } = [];
}

public sealed record SetDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public ImmutableArray<string> Items { get; init; } = [];
    public ImmutableArray<SetBonus> Bonuses { get; init; } = [];
}

public sealed record AugmentDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Stat { get; init; } = "";
    public double Base { get; init; }
    public double PerLevel { get; init; }
    public long Levels { get; init; }
}

public sealed record PrototypeDefinition
{
    public ImmutableArray<string> Slots { get; init; } = [];
    public ImmutableArray<string> ExcludeTags { get; init; } = [];
    public string CountStat { get; init; } = "";
    public string NormalizeInput { get; init; } = "";
    public ImmutableArray<AugmentDefinition> Augments { get; init; } = [];
}

public sealed record AccountUpgradeDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public long MaxRank { get; init; }
    public long? EffectCap { get; init; }
    public ImmutableArray<StatModifier> ModifiersPerRank { get; init; } = [];
}

public sealed record ActiveSkillSlotDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public ImmutableArray<string> Choices { get; init; } = [];
}

public sealed record SkillUpgradeDefinition
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public long MaxRank { get; init; }
}

public sealed record ActiveSkillPreviewOutputDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Format { get; init; } = StatFormats.Decimal;
    public string Formula { get; init; } = "";
    public string When { get; init; } = "";
    public string Kind { get; init; } = "";
    public bool Headline { get; init; }
}

public sealed record ActiveSkillModDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Input { get; init; } = "";
    public double Min { get; init; }
    public double Max { get; init; }
    public double? Step { get; init; }
    public string Format { get; init; } = StatFormats.Decimal;
    public string StatName { get; init; } = "";
}

public sealed record ActiveSkillModSlotDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public ImmutableArray<ActiveSkillModDefinition> Choices { get; init; } = [];
}

public sealed record ActiveSkillDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Family { get; init; } = "";
    public ImmutableArray<StatModifier> Modifiers { get; init; } = [];
    public ImmutableArray<ActiveSkillPreviewOutputDefinition> PreviewOutputs { get; init; } = [];
    public SkillUpgradeDefinition? Upgrade { get; init; }
    public ImmutableArray<ActiveSkillModSlotDefinition> ModSlots { get; init; } = [];
}

public sealed record SpecializationBudgetDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public long Points { get; init; }
    public string ParentID { get; init; } = "";
}

public sealed record SpecializationNodeDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string BudgetID { get; init; } = "";
    public long Cost { get; init; }
    public long Tier { get; init; }
    public ImmutableArray<string> Prerequisites { get; init; } = [];
    public ImmutableArray<StatModifier> Modifiers { get; init; } = [];
    /// <summary>What the node gives the other members of a party (the tactical links), as a talent's.</summary>
    public ImmutableArray<AllyEffect> AllyEffects { get; init; } = [];
}

public sealed record SpecializationDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public ImmutableArray<StatModifier> Modifiers { get; init; } = [];
    public ImmutableArray<SpecializationBudgetDefinition> Budgets { get; init; } = [];
    public ImmutableArray<SpecializationNodeDefinition> Nodes { get; init; } = [];
}

/// <summary>A stat a rule waits on, and the value it has to reach.</summary>
public sealed record SimStatGate
{
    public string Stat { get; init; } = "";
    public double Value { get; init; }
}

public sealed record SimGain
{
    public string On { get; init; } = "";
    public long Gain { get; init; }
    public long Count { get; init; }
}

public sealed record SimPhase
{
    public double Until { get; init; }
    public string Value { get; init; } = "";
}

public sealed record SimTriggerDefinition
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public string On { get; init; } = "";
    public string Kind { get; init; } = "";
    public double Duration { get; init; }
    public long Max { get; init; }
    public bool Refresh { get; init; }
    /// <summary>
    /// On a stacks rule with a duration: one timer, started by the gain that takes the count from 0, ends every stack together; later
    /// gains don't move it (Cover Shooter, R112). <see cref="RefreshOn"/> may restart it.
    /// </summary>
    public bool FromFirstGain { get; init; }
    /// <summary>
    /// On a <c>skill_out</c> buff (ADR 0033: the Precision Smart Cover): while it's on, each weapon swap refills the weapon put away to a
    /// full magazine, with no reload event. On a stacks rule with weapon tags (ADR 0040: On Point): each swap from a weapon carrying one of
    /// them does, whatever the count, for a talent active with the weapon put away in hand.
    /// </summary>
    public bool RefillOnSwap { get; init; }
    /// <summary>
    /// On a timed buff with an event (ADR 0040: On Point): the buff starts only with a live stack of this key, which its talent's stacks
    /// rule holds, and not while it's on. The stacks stay as they are while it's on, gaining none, and go as it ends, by its time or a reset.
    /// </summary>
    public string SpendsStacks { get; init; } = "";
    /// <summary>
    /// With <see cref="SpendsStacks"/> (ADR 0062: Adaptive Instincts): the buff waits for the stacks' cap, read after each event's gains, so
    /// its event is the stacks' own: it starts on the event that fills them, or, if its own gates shut it out then, on the first of its
    /// events after. The stacks may gain on more events by <see cref="Also"/>, uncounted (ADR 0074, the owner's call of 2026-12-19); the buff
    /// hears those too, so it starts on whichever fills them. It starts from off, for its fixed duration; the stacks then stay and go with it, as for any spending buff.
    /// </summary>
    public bool SpendsFull { get; init; }
    /// <summary>
    /// ADR 0074 (the owner's call, 2026-12-19): on a stacks rule whose events are all a shot's hit-location events (<see cref="PelletEvents"/>),
    /// each of its events gains once for every landed pellet behind it, not once a shot. <c>body_hit</c> shares its pellets with the part
    /// events, so a rule names it or parts, never both, and no pellet counts twice. No count, chance, cooldown or firing gains.
    /// </summary>
    public bool PerPellet { get; init; }
    /// <summary>The events a <see cref="PerPellet"/> rule may hear: a shot's hit locations, each sent once a shot for its pellets.</summary>
    public static readonly ImmutableHashSet<string> PelletEvents = ImmutableHashSet.Create(StringComparer.Ordinal, "headshot", "body_hit", "torso_hit", "arm_hit", "leg_hit");
    /// <summary>Whether <see cref="PerPellet"/> fits: unset, or as it says. The validator and the fight both ask this.</summary>
    public bool PerPelletFits
    {
        get
        {
            if (!PerPellet) { return true; }
            var events = Also.Select(gain => gain.On).Append(On).ToArray();
            return Kind == "stacks" && On.Length > 0 && events.All(PelletEvents.Contains) && events.Distinct(StringComparer.Ordinal).Count() == events.Length &&
                !(events.Contains("body_hit") && events.Any(name => name is "torso_hit" or "arm_hit" or "leg_hit")) && Count == 0 && Also.All(gain => gain.Count == 0) &&
                Chance >= 1 && Every == 0 && EveryStat.Length == 0 && EveryGroup.Length == 0 && FiringEvery == 0;
        }
    }
    /// <summary>
    /// ADR 0076: the rule also hears its <c>status_applied</c>, <c>skill_kill</c> and <c>kill</c> events where fights otherwise send it none: a status
    /// newly on any enemy, a skill's impact killing any enemy, and, for a weapon's talent, a kill by a blast, a detonation, a redirected share or a
    /// status tick, on any enemy. Each is heard once for each enemy, at that enemy's distance. A skill's or a grenade's hit on another enemy
    /// (<c>skill_hit</c>, <c>grenade_hit</c>, ADR 0077; <c>grenade_effect</c>, ADR 0078) is heard there too.
    /// </summary>
    public bool AnyEnemy { get; init; }
    /// <summary>The events <see cref="AnyEnemy"/> widens.</summary>
    public static readonly ImmutableHashSet<string> AnyEnemyEvents = ImmutableHashSet.Create(StringComparer.Ordinal, "status_applied", "skill_kill", "kill", "skill_hit", "grenade_hit", "grenade_effect");
    /// <summary>Whether <see cref="AnyEnemy"/> fits: unset, or on a buff, stacks or status rule on one of its events (a status rule on status_applied only
    /// with <see cref="ApplyNow"/>, ADR 0076 stage 2, and never on a hit) that heeds only the bullet's own statuses, or is cleared, cancelled or
    /// refreshed by one of them; held on each enemy (a target_death reset or consume, and no other target_death) only on a hit, skill_hit, grenade_hit or grenade_effect
    /// (stage 3: Veer Override's mark; ADR 0077: Sledgehammer's).</summary>
    public bool AnyEnemyFits => !AnyEnemy || Kind is "buff" or "stacks" or "status" && AnyEnemyEvents.Contains(On) &&
        !(Kind == "status" && (On == "status_applied" && !ApplyNow || On is "skill_hit" or "grenade_hit" or "grenade_effect")) &&
        WhileNewlyOn.Length == 0 && !StateEvents.Any(AnyEnemyEvents.Contains) &&
        !(On is "skill_hit" or "grenade_hit" or "grenade_effect" ? AlsoResetOn == "target_death" || CancelOn == "target_death" || RefreshOn == "target_death" : StateEvents.Contains("target_death"));
    /// <summary>
    /// ADR 0076 stage 3 (Chemical Agent): on a stacks rule on <c>second</c> with <see cref="WhileStatus"/>, the rule gains its gain once for each
    /// living enemy no farther than this, in metres, up to 50, with a status its <see cref="WhileStatus"/> and <see cref="AnyStatusExcept"/> take,
    /// rather than once while the enemy being shot has one. An enemy of unknown distance counts. 0 is none.
    /// </summary>
    public double PerEnemyWithin { get; init; }
    /// <summary>Whether <see cref="PerEnemyWithin"/> fits: unset, or as it says. The validator and the fight both ask this.</summary>
    public bool PerEnemyWithinFits => PerEnemyWithin == 0 || double.IsFinite(PerEnemyWithin) && PerEnemyWithin > 0 && PerEnemyWithin <= SimBlastDefinition.MaximumWithin &&
        Kind == "stacks" && On == "second" && Also.IsDefaultOrEmpty && WhileStatus.Length > 0 && Within == 0 && Beyond == 0 && !PerPellet && !AnyEnemy && Count == 0 &&
        Chance >= 1;
    /// <summary>
    /// On a buff spent by an event (<see cref="ConsumeOn"/>; ADR 0062: Binary Trigger's empowered shot): the key of a stacks rule of its talent
    /// that is emptied as the buff is spent while on. Empty for none.
    /// </summary>
    public string ClearsOnConsume { get; init; } = "";
    /// <summary>With <see cref="ClearsOnConsume"/>: for this many seconds after the spending, those stacks gain nothing (Binary Trigger's 0.5 s
    /// of lost pairs); 0 for none.</summary>
    public double ClearPause { get; init; }
    /// <summary>The longest <see cref="ClearPause"/>, in seconds.</summary>
    public const double MaximumClearPause = 60;
    /// <summary>
    /// On a stacks rule with no time of its own (ADR 0064: First Blood's armed shot): the fight starts with the stacks at their cap.
    /// </summary>
    public bool StartFull { get; init; }
    /// <summary>
    /// On a stacks rule with <see cref="ConsumeOn"/> (ADR 0064: Perfect First Blood's two shots): its event spends one stack, the soonest to
    /// expire, not all of them. A reset still clears them all.
    /// </summary>
    public bool ConsumeOne { get; init; }
    /// <summary>
    /// On a timed buff with an event (ADR 0040: On Point): as its time runs out, not as a reset ends it, the magazine of the weapon in hand
    /// is filled. A reload already running runs on.
    /// </summary>
    public bool RefillAtEnd { get; init; }

    private bool EndsWithAnEnemy => ResetOn == "target_death" || AlsoResetOn == "target_death" || ConsumeOn == "target_death";

    /// <summary>Whether <see cref="SpendsStacks"/> fits this rule: unset, or a timed buff gaining on an event plainly. The validator and the fight both ask this.</summary>
    public bool SpendsStacksFits => SpendsStacks.Length == 0 || Kind == "buff" && On.Length > 0 && On is not ("skill_out" or "skill_charge") && Also.IsDefaultOrEmpty &&
        (Duration > 0 || DurationStat.Length > 0) && SpendsStacks != Key && WhileKey.Length == 0 && RefreshOn.Length == 0 && CancelOn.Length == 0 && ConsumeOn.Length == 0 &&
        Every == 0 && EveryStat.Length == 0 && EveryGroup.Length == 0 && Count == 0 && Chance >= 1 && RequiresContext is null && !CooldownFromEnd && ActiveAfter == 0 && !ShareCopies && !EndsWithAnEnemy;

    /// <summary>Whether this buff's <see cref="SpendsStacks"/> can be that stacks rule's: plain stacks of its talent, with no time of their own and
    /// nothing but their resets to take them, which end the buff too, and gained by none of the buff's events, or, with <see cref="SpendsFull"/>,
    /// by the buff's event alone, held by every weapon type. Either may have a range (ADR 0059:
    /// Precision Strike), and both step aside without a distance or neither does.</summary>
    public bool CanSpend(SimTriggerDefinition stacks) => (!SpendsFull || stacks.On == On && stacks.Also.All(gain => gain.Count == 0) && !stacks.DifferentTypes && !stacks.EveryPerType) && stacks.Kind == "stacks" && stacks.Key == SpendsStacks && stacks.Talent == Talent && stacks.On.Length > 0 &&
        stacks.Duration == 0 && stacks.DurationStat.Length == 0 && !stacks.Refresh && stacks.Decay == 0 && !stacks.FromFirstGain && stacks.RefreshOn.Length == 0 &&
        stacks.Pool.Length == 0 && stacks.Bank.Length == 0 && stacks.Loss.IsDefaultOrEmpty && stacks.GainWhileHolstered == 0 && !stacks.Purge && stacks.ConsumeOn.Length == 0 &&
        !stacks.StartFull && stacks.ClearGrant.Length == 0 && stacks.Count == 0 && stacks.RequiresContext is null && stacks.AssumeWithoutDistance == AssumeWithoutDistance && !stacks.ShareCopies && !stacks.EndsWithAnEnemy &&
        new[] { stacks.ResetOn, stacks.AlsoResetOn }.All(name => name.Length == 0 || name == ResetOn || name == AlsoResetOn) &&
        stacks.Also.Select(gain => gain.On).Append(stacks.On).All(name => (SpendsFull || name != On) && name != ResetOn && name != AlsoResetOn);

    /// <summary>Whether <see cref="SpendsFull"/> fits: unset, or on a buff spending stacks for a fixed time, with no grant, refill, limit or
    /// scheduled gain of its own. The validator and the fight both ask this.</summary>
    public bool SpendsFullFits => !SpendsFull || SpendsStacks.Length > 0 && Duration > 0 && DurationStat.Length == 0 && !DurationFromStatus && Grant.Length == 0 &&
        !Refill && LimitStat.Length == 0 && !GainAtLockoutEnd;

    /// <summary>Whether <see cref="StartFull"/> fits: unset, or a stacks rule with no duration, held per player, with nothing else that
    /// sets its count (a pool, bank, holstered gain, decay, magazine or raised cap, loss or firing gains). The validator and the fight both ask this.</summary>
    public bool StartFullFits => !StartFull || Kind == "stacks" && Duration == 0 && DurationStat.Length == 0 && !EndsWithAnEnemy && Pool.Length == 0 &&
        Bank.Length == 0 && GainWhileHolstered == 0 && Decay == 0 && MaxMagazine == 0 && MaxWith is null && Loss.IsDefaultOrEmpty && FiringEvery == 0;

    /// <summary>Whether <see cref="ConsumeOne"/> fits: unset, or a stacks rule with a consumeOn event, held per player, with no clear grant,
    /// count or also gains. The validator and the fight both ask this.</summary>
    public bool ConsumeOneFits => !ConsumeOne || Kind == "stacks" && ConsumeOn.Length > 0 && !EndsWithAnEnemy && ClearGrant.Length == 0 && Count == 0 &&
        Also.IsDefaultOrEmpty;

    /// <summary>Whether <see cref="ClearsOnConsume"/> fits: unset with no pause, or on a buff with an event that an event spends, not held per
    /// enemy, naming another key, with a pause of 0 up to the maximum. The validator and the fight both ask this.</summary>
    public bool ClearsOnConsumeFits => ClearsOnConsume.Length == 0 ? ClearPause == 0 :
        Kind == "buff" && On.Length > 0 && ConsumeOn.Length > 0 && !EndsWithAnEnemy && ClearsOnConsume != Key && SpendsStacks.Length == 0 &&
        double.IsFinite(ClearPause) && ClearPause is >= 0 and <= MaximumClearPause;

    /// <summary>Whether this buff's <see cref="ClearsOnConsume"/> can be that rule's: a stacks rule of its talent, not held per enemy, with no pool,
    /// bank or clear grant.</summary>
    public bool CanClear(SimTriggerDefinition stacks) => stacks.Kind == "stacks" && stacks.Key == ClearsOnConsume && stacks.Talent == Talent &&
        stacks.Pool.Length == 0 && stacks.Bank.Length == 0 && stacks.ClearGrant.Length == 0 && !stacks.EndsWithAnEnemy;

    /// <summary>Whether <see cref="RefillAtEnd"/> fits: unset, or a timed buff with an event whose end is its time's or a reset's. The validator and the fight both ask this.</summary>
    public bool RefillAtEndFits => !RefillAtEnd || Kind == "buff" && On.Length > 0 && On is not ("skill_out" or "skill_charge") && (Duration > 0 || DurationStat.Length > 0) &&
        CancelOn.Length == 0 && !LockoutAlways && !GainAtLockoutEnd && !EndsWithAnEnemy;

    /// <summary>Whether <see cref="RefillOnSwap"/> fits this rule's shape: unset, a skill_out buff, or a stacks rule with an event and weapon tags.</summary>
    public bool RefillOnSwapFits => !RefillOnSwap || On == "skill_out" || Kind == "stacks" && On.Length > 0 && !WeaponTags.IsDefaultOrEmpty && RequiresContext is null && !AssumeWithoutDistance;
    public double Every { get; init; }
    /// <summary>
    /// On a buff, stacks or ready rule with an <see cref="Every"/>: rules naming the same group share their cooldown, so one fires only if
    /// no rule in its group fired within its own every (Future Perfect and Future Perfection grant one Overcharge per player, R72).
    /// </summary>
    public string EveryGroup { get; init; } = "";
    /// <summary>
    /// On a buff or ready rule with an event: the share of the events that pass its gates which fire it (Skilled's 25%), drawn from
    /// the fight's own seeded chance stream; a failed draw neither counts nor fires. 1, the default, always fires (P13).
    /// A status rule with <see cref="ApplyOnHit"/> takes one too (Dragon's Breath's 40% a shot), from a stream of its own.
    /// </summary>
    public double Chance { get; init; } = 1;
    /// <summary>
    /// On a buff or ready rule with an event: selector values the fight's context must hold for the rule to take part, as a
    /// modifier's <c>requires</c> (Calculated: <c>in_cover</c> true, which a cover cycle sets for the whole fight). The
    /// selectors can't be keys a rule drives, so the fight decides once, at its start (P13).
    /// </summary>
    public ImmutableDictionary<string, string>? RequiresContext { get; init; }
    /// <summary>Counts <see cref="Every"/> from the buff being spent by its consumeOn event, not from the gain, and holds it from regaining while it's up.</summary>
    public bool CooldownFromEnd { get; init; }
    public string ResetOn { get; init; } = "";
    /// <summary>A second event that resets a rule as <see cref="ResetOn"/> does, for one with two ways to clear besides consumeOn (R55).</summary>
    public string AlsoResetOn { get; init; } = "";
    public string ConsumeOn { get; init; } = "";
    public ImmutableArray<SimPhase> Phases { get; init; } = [];
    public bool Percent { get; init; }
    public double Within { get; init; }
    /// <summary>
    /// On a buff or stacks rule with an event, without <see cref="Within"/> (ADR 0059: Precision Strike's kills beyond 20 m): the rule gains
    /// only when the event's enemy is farther than this, in metres, up to 50. With no fight distance the range is never met, unless the rule
    /// steps aside (<see cref="AssumeWithoutDistance"/>). 0 is none.
    /// </summary>
    public double Beyond { get; init; }
    public long Count { get; init; }
    public bool Refill { get; init; }
    /// <summary>
    /// With <see cref="Refill"/> (the pack's <c>refill: "both"</c>, ADR 0019: Faster Than Reloading): the holstered weapon of a rotation
    /// is refilled too, not only the weapon in hand.
    /// </summary>
    public bool RefillBoth { get; init; }
    public long Gain { get; init; }
    public ImmutableArray<SimGain> Also { get; init; } = [];
    public double Decay { get; init; }
    public long AtLeast { get; init; }
    public bool Purge { get; init; }
    public string Status { get; init; } = "";
    /// <summary>
    /// On a status rule whose event is a hit: the status lands on the hit that triggers it (Trauma) instead of the next
    /// hit (Ignited, Sadist, Eyeless).
    /// </summary>
    public bool ApplyOnHit { get; init; }
    /// <summary>Whether <see cref="Chance"/> fits the rule: a share above 0 up to 1, under 1 on a buff, ready or rounds rule with an event or a
    /// status rule with <see cref="ApplyOnHit"/>.</summary>
    public bool ChanceFits => double.IsFinite(Chance) && Chance is > 0 and <= 1 && (Chance == 1 || On.Length > 0 && (Kind is "buff" or "ready" or "rounds" || StatusOnHit));
    private bool StatusOnHit => Kind == "status" && ApplyOnHit;
    /// <summary>
    /// On a status rule on <c>status_applied</c> with <see cref="ApplyNow"/> (ADR 0046: Ember Engine's Spontaneous Combustion): the statuses it hears. Each one
    /// newly on from the player (a talent's or weapon's, not a skill's) on the enemy shot draws once; never the rule's own status.
    /// </summary>
    public ImmutableArray<string> OnStatuses { get; init; } = [];
    /// <summary>On such a rule: its chance per draw, read from this stat at the fight's start (Flashpoint moves it). Without one every draw succeeds.</summary>
    public string ChanceStat { get; init; } = "";
    /// <summary>
    /// On such a rule: a successful draw puts its status on that enemy at once, for its duration scaled as the player's statuses are; where the status is
    /// already on, or a skill's rate is its damage, it does nothing (neither extended nor restarted).
    /// </summary>
    public bool ApplyNow { get; init; }
    /// <summary>
    /// On such a rule (ADR 0046): each draw holds a flag, set by a successful one, until this many seconds after the latest status the rule heard (each
    /// restarts it); a buff naming the rule's talent in <see cref="BlockedBy"/> doesn't start while it's up. 0 holds none.
    /// </summary>
    public double BlockFor { get; init; }
    /// <summary>
    /// On a buff on <c>status_applied</c> (ADR 0046: Ember Engine's debuff): it fires only when this status is among those the player's bullet or second
    /// newly put on the enemy shot, not one an applyNow rule put on, nor a skill's.
    /// </summary>
    public string WhileNewlyOn { get; init; } = "";
    /// <summary>
    /// On a buff on <c>status_applied</c> (ADR 0055: Galvanize): it fires only when one of these statuses is among those the application newly put on
    /// the enemy shot, from any source: the player's bullet or second, an applyNow rule's roll, a skill's control status or its own burn, bleed or poison.
    /// </summary>
    public ImmutableArray<string> WhileAnyNewlyOn { get; init; } = [];
    /// <summary>
    /// On a status observer (no event; ADR 0047: Ortiz: Exuro's Heatstroke): its key is on only while the enemy shot holds this skill's own status,
    /// the skill that put it on there first, dealing: not while a talent's runs there and the skill's waits, and not a talent's, a copy's or
    /// another skill's.
    /// </summary>
    public string FromSkill { get; init; } = "";
    /// <summary>With <see cref="WhileNewlyOn"/>, in place of a duration: the buff lasts as long as that status's run on the enemy, from the event.</summary>
    public bool DurationFromStatus { get; init; }
    /// <summary>With <see cref="DurationFromStatus"/>: that length times one plus this stat at the fight's start (White Hot's 50%).</summary>
    public string DurationBonusStat { get; init; } = "";
    /// <summary>With <see cref="WhileNewlyOn"/>: the talent of an applyNow rule whose flag (<see cref="BlockFor"/>) keeps the buff from starting.</summary>
    public string BlockedBy { get; init; } = "";

    /// <summary>Whether <see cref="WhileNewlyOn"/>, <see cref="DurationFromStatus"/>, <see cref="DurationBonusStat"/> and <see cref="BlockedBy"/> fit: all unset,
    /// or a buff on status_applied with no other gains, whose length is its duration or durationStat, or, with durationFromStatus and neither, the status's
    /// run, scaled only by a durationBonusStat.</summary>
    public bool NewlyOnFits => WhileNewlyOn.Length == 0 && !DurationFromStatus && DurationBonusStat.Length == 0 && BlockedBy.Length == 0 ||
        WhileNewlyOn.Length > 0 && WhileNewlyOn != "any" && Kind == "buff" && On == "status_applied" && Also.IsDefaultOrEmpty && WhileStatus.Length == 0 && !CooldownFromEnd &&
        (DurationFromStatus ? Duration == 0 && DurationStat.Length == 0 : DurationBonusStat.Length == 0 && (Duration > 0 || DurationStat.Length > 0));

    /// <summary>Whether <see cref="WhileAnyNewlyOn"/> fits: unset, or distinct statuses other than any on a buff on status_applied with no other gains,
    /// no whileStatus and no <see cref="WhileNewlyOn"/>.</summary>
    public bool AnyNewlyOnFits => WhileAnyNewlyOn.IsDefaultOrEmpty ||
        Kind == "buff" && On == "status_applied" && Also.IsDefaultOrEmpty && WhileStatus.Length == 0 && WhileNewlyOn.Length == 0 &&
        !WhileAnyNewlyOn.Contains("any") && WhileAnyNewlyOn.Distinct(StringComparer.Ordinal).Count() == WhileAnyNewlyOn.Length;

    /// <summary>Whether <see cref="ApplyNow"/>, <see cref="OnStatuses"/> and <see cref="ChanceStat"/> fit: all unset, or a status rule on status_applied
    /// with all three but the chance set, distinct statuses without its own or any, a duration, and no count, interval, range, gate or other gains.</summary>
    public bool ApplyNowFits => !ApplyNow && OnStatuses.IsDefaultOrEmpty && ChanceStat.Length == 0 && BlockFor == 0 ||
        ApplyNow && Kind == "status" && On == "status_applied" && !OnStatuses.IsDefaultOrEmpty && Duration > 0 && Status.Length > 0 && Status != "any" &&
        !OnStatuses.Contains(Status) && !OnStatuses.Contains("any") && OnStatuses.Distinct(StringComparer.Ordinal).Count() == OnStatuses.Length &&
        Count == 0 && Every == 0 && Within == 0 && WhileKey.Length == 0 && !WhileFull && Also.IsDefaultOrEmpty && !ApplyOnHit &&
        double.IsFinite(BlockFor) && BlockFor is >= 0 and <= 600;
    /// <summary>
    /// On a stacks rule with weapon tags: while the weapon in hand carries none of them, the rule gains 1 stack on every
    /// tick of a free-running clock with this period, up to its cap (Quick Draw: 0.3 s while no pistol is in hand).
    /// </summary>
    public double GainWhileHolstered { get; init; }
    /// <summary>
    /// On a ready rule without an event (ADR 0019: Perturb, Faster Than Reloading): the key is ready once the rule's talent's weapon
    /// has been put away this many seconds without a break, and drawing the weapon spends it. Rules on the draw (swapped) read it as
    /// it stood before, with whileKey.
    /// </summary>
    public double PrimeHolstered { get; init; }
    /// <summary>
    /// On a buff or stacks rule with an event (ADR 0019: Unwavering, Back and Forth): with the talent on both rotated weapons, the
    /// rule isn't copied per weapon. It drives one key from whichever weapon is in hand, so a swap's cancel on the weapon leaving
    /// holds for the one drawn, and a gain on the draw replaces the other copy's.
    /// </summary>
    public bool ShareCopies { get; init; }
    /// <summary>
    /// The item tags that name weapon types (ADR 0019: Versatile), for <see cref="DifferentTypes"/> and <see cref="EveryPerType"/>. A
    /// weapon's type is the first of these it carries.
    /// </summary>
    public ImmutableArray<string> WeaponTypes { get; init; } = [];
    /// <summary>On a buff or stacks rule: it gains only when the event's weapon and the other rotated weapon are both typed, by
    /// <see cref="WeaponTypes"/>, and of different types.</summary>
    public bool DifferentTypes { get; init; }
    /// <summary>On a buff or stacks rule with <see cref="Every"/>: the cooldown runs for each type of the event's weapon apart, and a
    /// weapon without a type gains nothing.</summary>
    public bool EveryPerType { get; init; }
    /// <summary>On a distance rule with bands or a range, or a buff or stacks rule with an event and a range (<see cref="Within"/>): in a fight
    /// without a distance the rule steps aside and its key reads the user's setting, and the result says so (ADR 0019: Versatile keeps its
    /// assumption; ADR 0039: Hunter's Fury). Otherwise a distance rule refuses such a fight and an event's range counts as met.</summary>
    public bool AssumeWithoutDistance { get; init; }
    /// <summary>On a buff with <see cref="CancelOn"/> and <see cref="CancelFor"/> (ADR 0019: Unwavering): the event starts the lockout
    /// whether the buff is on or not.</summary>
    public bool LockoutAlways { get; init; }
    /// <summary>On such a buff: when the lockout ends with the rule's talent's weapon in hand, the buff gains for its duration (Unwavering's
    /// bonus after a lockout). A draw during the lockout gains nothing then.</summary>
    public bool GainAtLockoutEnd { get; init; }
    /// <summary>
    /// Whether this stacks rule and another can write one key (Chemical Agent's enemy and player parts): one talent's, with the same
    /// cap, duration, refresh and decay. Neither may clear, purge, force a headshot or keep state of its own beside the stacks (a pool,
    /// bank, clear grant, refreshOn, holstered gain, shared timer, magazine or raised cap, or loss), so the two gaining in one event come out as one gain
    /// of their sum, in either order. Each gains its own way into the one count.
    /// </summary>
    public bool SharesStacksWith(SimTriggerDefinition other) => FitsSharedStacks(this) && FitsSharedStacks(other) && Talent == other.Talent &&
        Max == other.Max && Duration == other.Duration && DurationStat == other.DurationStat && Refresh == other.Refresh && Decay == other.Decay;

    /// <summary>What <see cref="SharesStacksWith"/> asks, for the validator's and the fight's refusals.</summary>
    public const string SharedStacksRule = "Stacks rules on one key must be one talent's, with the same max, duration, refresh and decay, and none may " +
        "reset, consume, purge, force a headshot, start full, or have a pool, bank, clear grant, refreshOn, gainWhileHolstered, fromFirstGain, maxMagazine, maxWith or loss";

    // Plain timed stacks on the key, gained and expiring only.
    private static bool FitsSharedStacks(SimTriggerDefinition rule) => rule.Kind == "stacks" && rule.Pool.Length == 0 && rule.Bank.Length == 0 &&
        rule.ClearGrant.Length == 0 && rule.RefreshOn.Length == 0 && rule.GainWhileHolstered == 0 && !rule.FromFirstGain && rule.MaxMagazine == 0 &&
        rule.MaxWith is null && rule.Loss.IsDefaultOrEmpty &&
        rule.ResetOn.Length == 0 && rule.AlsoResetOn.Length == 0 && rule.ConsumeOn.Length == 0 && !rule.Purge && !rule.ForceHeadshot && !rule.StartFull;

    /// <summary>
    /// Whether <see cref="LockoutAlways"/> and <see cref="GainAtLockoutEnd"/> sit on a rule they suit: a timed buff with a lockout and
    /// nothing that consumes, resets, counts or cools it down. The gain at a lockout's end passes no gate, chance or activation delay
    /// and gives no grant or refill, so a rule with one of those can't take it. The validator and the fight both ask this.
    /// </summary>
    public bool LockoutFieldsFit => !(LockoutAlways || GainAtLockoutEnd) ||
        Kind == "buff" && CancelOn.Length > 0 && CancelFor > 0 && Duration > 0 && ConsumeOn.Length == 0 && ResetOn.Length == 0 &&
        !CooldownFromEnd && Count == 0 && Every == 0 && EveryStat.Length == 0 &&
        (!GainAtLockoutEnd || WhileKey.Length == 0 && WhileStatus.Length == 0 && WhilePlayerStatus.Length == 0 && WhileArmorBelow == 0 &&
            !HasStatGate && Chance >= 1 && Grant.Length == 0 && !Refill && ActiveAfter == 0);
    /// <summary>The longest a weapon must be put away to prime a rule.</summary>
    public const double MaximumPrimeHolstered = 600;
    public string WhileStatus { get; init; } = "";
    /// <summary>
    /// On a buff or stacks rule: it gains only while this status (or with "any", some status) is on the player, from an enemy's hit
    /// (ADR 0018). A fight without statuses on the player never opens it.
    /// </summary>
    public string WhilePlayerStatus { get; init; } = "";
    /// <summary>
    /// With <see cref="WhileStatus"/> or <see cref="WhilePlayerStatus"/> "any": statuses that don't count toward it, so "any" means any
    /// other status (Chemical Agent's check leaves out ensnared, R122).
    /// </summary>
    public ImmutableArray<string> AnyStatusExcept { get; init; } = [];

    /// <summary>
    /// Whether <see cref="AnyStatusExcept"/> fits: unset, or with "any" on either gate, distinct statuses that <paramref name="known"/>
    /// accepts, leaving at least one of the <paramref name="count"/> known statuses to count. The validator and the fight both ask this.
    /// </summary>
    public bool AnyStatusExceptFits(Func<string, bool> known, int count) => AnyStatusExcept.IsDefaultOrEmpty ||
        (WhileStatus == "any" || WhilePlayerStatus == "any") && AnyStatusExcept.All(known) &&
        AnyStatusExcept.Distinct(StringComparer.Ordinal).Count() == AnyStatusExcept.Length && AnyStatusExcept.Length < count;
    public string Pool { get; init; } = "";
    public long PoolMax { get; init; }
    /// <summary>A buff ends when this event fires while it is active, and can't be gained again for <see cref="CancelFor"/> seconds.</summary>
    public string CancelOn { get; init; } = "";
    public double CancelFor { get; init; }
    /// <summary>
    /// A buff that is on restarts its duration when this event fires, and the event gains nothing while it's off (ADR 0019:
    /// Unwavering's kills).
    /// </summary>
    public string RefreshOn { get; init; } = "";

    /// <summary>
    /// On a timed buff with a cooldown longer than it (<see cref="Every"/>; ADR 0077: Over the top): this event, while the buff is off and cooling
    /// down, ends the cooldown and starts nothing, and no event starts the buff for <see cref="CutGap"/> seconds after. While the buff is on it does
    /// nothing. It may be the rule's own event, and with <see cref="AnyEnemy"/> one of <see cref="AnyEnemyEvents"/> is heard on any enemy.
    /// </summary>
    public string CutOn { get; init; } = "";
    /// <summary>With <see cref="CutOn"/>: how many seconds after a cut the buff can't start, from 0 (Over the top's hits count once a second).</summary>
    public double CutGap { get; init; }
    /// <summary>The longest <see cref="CutGap"/>, in seconds.</summary>
    public const double MaximumCutGap = 600;
    /// <summary>Whether <see cref="CutOn"/> and <see cref="CutGap"/> fit: unset, or on a buff with an event, a duration and a longer cooldown of its
    /// own, that no event clears, cancels or refreshes and no gate, range, count or chance holds, since a cut passes none. The validator and the
    /// fight both ask this.</summary>
    public bool CutFits => CutOn.Length == 0 ? CutGap == 0 :
        Kind == "buff" && On.Length > 0 && On is not ("skill_out" or "skill_charge") && Duration > 0 && Every > Duration && double.IsFinite(CutGap) && CutGap is >= 0 and <= MaximumCutGap &&
        EveryGroup.Length == 0 && EveryStat.Length == 0 && !EveryPerType && !DifferentTypes && !CooldownFromEnd && Count == 0 && Chance >= 1 && ActiveAfter == 0 && !ShareCopies && !ForSkillUsed &&
        ResetOn.Length == 0 && AlsoResetOn.Length == 0 && ConsumeOn.Length == 0 && CancelOn.Length == 0 && RefreshOn.Length == 0 && SpendsStacks.Length == 0 &&
        Within == 0 && Beyond == 0 && WhileKey.Length == 0 && WhileStatus.Length == 0 && WhilePlayerStatus.Length == 0 && WhileAnyNewlyOn.IsDefaultOrEmpty && WhileNewlyOn.Length == 0 &&
        WhileArmorBelow == 0 && !HasStatGate && !WhileOtherSkillCooling;

    /// <summary>The events that clear, spend, cancel, refresh or cut the cooldown of the rule, set or not; its gains are <see cref="On"/> and
    /// <see cref="Also"/>.</summary>
    public IEnumerable<string> OtherEvents => [.. StateEvents, CutOn];
    // Those that change a buff or stacks held, as a cut, which touches only the player's cooldown, doesn't.
    private IEnumerable<string> StateEvents => [ResetOn, AlsoResetOn, ConsumeOn, CancelOn, RefreshOn];
    /// <summary>A pooled stacks rule's lasting key: when the pool reaches its cap, the rule's live stacks move here, replacing the previous value.</summary>
    public string Bank { get; init; } = "";
    /// <summary>
    /// What a stacks rule grants when its reset or consume event clears live stacks: "temporary_armor" (a share of max armor
    /// per stack, lasting <see cref="ClearDuration"/> seconds) or "shield_repair" (a share of the shield's health per stack).
    /// </summary>
    public string ClearGrant { get; init; } = "";
    public double ClearAmount { get; init; }
    public double ClearDuration { get; init; }
    /// <summary>
    /// When set, the rule reacts to a weapon event (shot, hit, kill, reload, swap…) only when the weapon producing it carries
    /// one of these item tags; events with no weapon behind them are unaffected.
    /// </summary>
    public ImmutableArray<string> WeaponTags { get; init; } = [];
    /// <summary>
    /// On a ready rule triggered by hit or shot: while it is ready, the next landed hit from an eligible weapon resolves as a
    /// headshot, and that shot's own event spends the rule.
    /// </summary>
    public bool ForceHeadshot { get; init; }
    /// <summary>With <see cref="ForceHeadshot"/>: the forced hit is also a critical hit (ADR 0023: Perfect Determined).</summary>
    public bool ForceCritical { get; init; }
    /// <summary>
    /// With <see cref="ForceHeadshot"/>: every landed pellet of the forced shot is forced, not only the first (ADR 0023: Determined, by
    /// the owner's call).
    /// </summary>
    public bool ForceWholeShot { get; init; }
    /// <summary>
    /// What a buff or ready rule grants each time it fires: "temporary_armor" (<see cref="GrantAmount"/> of max armor as
    /// bonus armor for <see cref="GrantDuration"/> seconds), "shield_repair" (that share of the shield's health),
    /// "armor_repair" (that share of max armor, at once or spread evenly over <see cref="GrantDuration"/>) or
    /// "missing_armor_repair" (that share of the armor missing at the event, at once). R41: Preservation, Clutch, Doctor Home.
    /// "skill_cooldown" takes that share of each skill's own cooldown off every running one, the shield's included (1 is a
    /// reset), and "skill_cooldown_seconds" takes <see cref="GrantAmount"/> seconds (up to 600) off them; both are instant (P13).
    /// "armor_kit_refund", only on the armor_kit event, gives back the kit just spent (<see cref="GrantAmount"/> 1), so the use
    /// that fired it costs none (Efficient, P13). "magazine_round", only on a buff on hit or crit, gives the shot's round back to its
    /// weapon's magazine (<see cref="GrantAmount"/> 1) before the fight decides on a reload, never above the magazine as loaded (ADR 0065:
    /// Boomerang). "magazine_share", only on a weapon talent's buff that <see cref="MagazineShareFits"/>, puts that share of the magazine's
    /// rounds, in whole rounds, back the same way (ADR 0069: Incessant Chatter).
    /// </summary>
    public string Grant { get; init; } = "";
    /// <summary>
    /// Whether a "magazine_share" grant has its shape: a buff on a kill of the weapon's own (kill, headshot_kill or crit_kill), with no also,
    /// and a share of its own with no stat, duration or instances. The validator and the fight both ask this.
    /// </summary>
    public bool MagazineShareFits => Grant != "magazine_share" || Kind == "buff" && On is "kill" or "headshot_kill" or "crit_kill" && Also.IsDefaultOrEmpty &&
        double.IsFinite(GrantAmount) && GrantAmount is > 0 and <= 1 && GrantAmountStat.Length == 0 && GrantDuration == 0 && GrantInstances.Length == 0;
    public double GrantAmount { get; init; }
    public double GrantDuration { get; init; }
    /// <summary>
    /// On a "skill_cooldown" or "skill_cooldown_seconds" grant: when the rule fires with no skill cooldown running, the shield's
    /// included, the grant is held instead, and applies this many seconds after a skill cooldown next starts (Skilled's banked
    /// reset, 1 s). Firing again while the same grant is held adds nothing. 0, the default, applies it at once whatever is running (P13).
    /// </summary>
    public double GrantHoldDelay { get; init; }
    /// <summary>
    /// On a "skill_cooldown" or "skill_cooldown_seconds" grant: the one skill whose cooldown it reaches (ADR 0053: In Plain Sight's
    /// Decoy reset), a skill a simulation skill rule makes that isn't a shield. With that skill's cooldown running the grant cuts it at
    /// once; otherwise (the skill out, or ready) it's held, and applies <see cref="GrantHoldDelay"/> seconds (0 here: at once) after that
    /// skill's cooldown next starts. Firing again while it's held adds nothing, and under a weapon rotation it's dropped when the weapon
    /// whose talent fired it leaves the hand. Empty, the default, reaches every skill's cooldown and the shield's.
    /// </summary>
    public string GrantSkill { get; init; } = "";
    /// <summary>The largest <see cref="GrantAmount"/> a grant kind takes: seconds for "skill_cooldown_seconds", a share for the rest.</summary>
    public static double MaximumGrantAmount(string grant) => grant == "skill_cooldown_seconds" ? 600 : 1;
    /// <summary>The longest <see cref="GrantHoldDelay"/>, in seconds.</summary>
    public const double MaximumGrantHoldDelay = 60;
    /// <summary>
    /// In place of <see cref="GrantAmount"/>: the grant's amount is this stat's value at the fight's start, within the grant's own
    /// limits (a specialization kit bonus scaled by Efficient's factor, R82). Not for "armor_kit_refund".
    /// </summary>
    public string GrantAmountStat { get; init; } = "";
    /// <summary>
    /// On a buff or ready rule with an event: the rule takes no part until this many seconds into the fight, so an event before then
    /// neither counts nor fires (Efficient's 10 s activation delay, R82). 0, the default, is active from the start.
    /// </summary>
    public double ActiveAfter { get; init; }
    /// <summary>
    /// Whether a status rule's <see cref="Also"/> is well formed: none, or on a counted rule armed by an event other than a whole
    /// second and without applyOnHit, each entry another distinct event that adds one (gain left out or 1, no count). A whole second,
    /// a target's death and a status going on can't count: the first applies at once, the second has no status rule, and the last
    /// would let a rule count its own applications. Event names are the validator's to check.
    /// </summary>
    public static bool StatusAlsoAllowed(SimTriggerDefinition rule) => rule.Also.IsEmpty ||
        rule.Count > 0 && !rule.ApplyOnHit && rule.On.Length > 0 && rule.On != "second" &&
        rule.Also.All(gain => gain.On.Length > 0 && gain.On is not ("second" or "target_death" or "status_applied") && gain.On != rule.On && gain.Gain is 0 or 1 && gain.Count == 0) &&
        rule.Also.Select(gain => gain.On).Distinct(StringComparer.Ordinal).Count() == rule.Also.Length;
    /// <summary>The latest <see cref="ActiveAfter"/>, in seconds.</summary>
    public const double MaximumActiveAfter = 600;
    /// <summary>
    /// For an "armor_repair" spread over time: "independent", so each firing starts its own repair beside any running one
    /// (Preservation, R41). Required then; other modes are not defined.
    /// </summary>
    public string GrantInstances { get; init; } = "";
    /// <summary>
    /// On a counted buff or stacks rule: the partial count clears when no counted event arrives within this many seconds of
    /// the last one (Pummel's 20 s drop-off). Completing the count clears it as before.
    /// </summary>
    public double CountWindow { get; init; }
    /// <summary>On a counted buff or stacks rule without <see cref="CountWindow"/> (ADR 0080: Apex Engine): what the partial count loses with time.</summary>
    public SimCountLoss? CountLoss { get; init; }
    /// <summary>
    /// On a stacks rule: the cap is this share of the owning weapon's magazine, rounded down, from 1 up to <see cref="Max"/>
    /// (Ardent's heat meter holds half the magazine).
    /// </summary>
    public double MaxMagazine { get; init; }
    /// <summary>
    /// On a stacks rule (ADR 0038: Striker's Gamble): the cap is <see cref="SimStackMax.Max"/> instead, above <see cref="Max"/>, in a fight
    /// whose build has this gear talent as the fight starts (Press the Advantage).
    /// </summary>
    public SimStackMax? MaxWith { get; init; }
    /// <summary>
    /// On a stacks rule (ADR 0038: Striker's Gamble): every <see cref="LossEvery"/> seconds of the fight, gains or not, the stacks lose the
    /// amount of the last row whose <see cref="SimStackLoss.Above"/> is below their count then. The stacks have no time of their own.
    /// </summary>
    public ImmutableArray<SimStackLoss> Loss { get; init; } = [];
    public double LossEvery { get; init; }
    /// <summary>
    /// On a losing stacks rule without <see cref="FiringEvery"/> (ADR 0052: Camaraderie's stacks): the loss's ticks run from the gain that
    /// raised the stacks from 0, not from the fight's start. Later gains don't move them; once the stacks are back at 0, the next gain
    /// starts them again.
    /// </summary>
    public bool LossFromRise { get; init; }
    /// <summary>
    /// On a losing stacks rule on shot (ADR 0038: Throttle Control): the gain comes by time of firing, not by shots. Shots no further apart
    /// than this many seconds, or the weapon's fire interval if that's longer, are one stretch of firing, which gains at its first shot and at each multiple of this after it, counted at
    /// the shot that reaches it. The loss's ticks run from the last shot, the first not before that interval is over.
    /// </summary>
    public double FiringEvery { get; init; }

    /// <summary>
    /// Whether <see cref="FiringEvery"/> fits: unset, or on a losing stacks rule on shot whose loss can't come within a stretch, gained no
    /// other way, with no event gate, and cleared by nothing. The validator and the fight both ask this.
    /// </summary>
    public bool FiringFits => FiringEvery == 0 || double.IsFinite(FiringEvery) && FiringEvery is >= 0.1 and <= 600 && Kind == "stacks" && On == "shot" && Also.IsDefaultOrEmpty &&
        !Loss.IsDefaultOrEmpty && LossEvery >= FiringEvery && Every == 0 && Count == 0 && WhileStatus.Length == 0 && WhilePlayerStatus.Length == 0 && WhileKey.Length == 0 && WeaponTags.IsDefaultOrEmpty &&
        !DifferentTypes && !EveryPerType && Within == 0 && Beyond == 0 && ResetOn.Length == 0 && AlsoResetOn.Length == 0 && ConsumeOn.Length == 0 && !Purge && !Refill;

    /// <summary>Whether this is a buff held on each enemy apart, which ends with its enemy, so a zone mark's key may be its too (ADR 0038).</summary>
    public bool MarksEnemy => Kind == "buff" && (ResetOn == "target_death" || ConsumeOn == "target_death");

    /// <summary>
    /// Whether a <c>rounds</c> rule (ADR 0043: Hollow-Point) has its shape: an event, and nothing but the gates and cooldown a gain reads
    /// (whileKey, whileOff, whileStatus, anyStatusExcept, every, count, chance). Each firing adds the weapon in hand's full magazine, less
    /// <see cref="LessRounds"/>, to that weapon's rounds, apart from its magazine, at once or at the next completed reload
    /// (<see cref="AtReloadEnd"/>); while the weapon in hand fires them, its key is on, and each shot spends one in place of a magazine round.
    /// Reloads, swaps and refills leave them.
    /// </summary>
    public bool RoundsFits => Kind != "rounds" || On.Length > 0 && MaxMagazines is >= 0 and <= 100 && LessRounds is >= 0 and <= MaximumLessRounds && Count >= 0 &&
        GrantRounds is >= 0 and <= MaximumGrantRounds && (GrantRounds == 0 || MaxMagazines == 0 && LessRounds == 0 && !AtReloadEnd) &&
        (ToSlot.Length == 0 || GrantRounds > 0) && OneOfFits &&
        this with { Talent = "", Key = "", On = "", Kind = "", WhileKey = "", WhileOff = "", WhileStatus = "", AnyStatusExcept = [], Every = 0, Count = 0, Chance = 1, MaxMagazines = 0, LessRounds = 0, AtReloadEnd = false, GrantRounds = 0, ToSlot = "", OneOf = [] } ==
        new SimTriggerDefinition();

    /// <summary>The keys the rule drives in fights: its own, and a rounds rule's other kinds (ADR 0072).</summary>
    public IEnumerable<string> DrivenKeys => OneOf.IsDefaultOrEmpty ? [Key] : OneOf.Prepend(Key);

    /// <summary>Whether the rule drives <paramref name="key"/> in fights: its own key, or one of a rounds rule's other kinds (ADR 0072).</summary>
    public bool Drives(string key) => Key == key || !OneOf.IsDefaultOrEmpty && OneOf.Contains(key);

    /// <summary>Whether <see cref="OneOf"/> fits: none, or up to <see cref="MaximumOneOf"/> distinct keys, none the rule's own.</summary>
    public bool OneOfFits => OneOf.IsDefaultOrEmpty || OneOf.Length <= MaximumOneOf && OneOf.Distinct(StringComparer.Ordinal).Count() == OneOf.Length && !OneOf.Contains(Key);

    /// <summary>
    /// On a <c>rounds</c> rule (ADR 0072: Reassigned's 1 round): a firing grants this many rounds in place of a magazine; 0 grants the magazine.
    /// Not with <see cref="LessRounds"/>, <see cref="MaxMagazines"/> or <see cref="AtReloadEnd"/>.
    /// </summary>
    public long GrantRounds { get; init; }
    /// <summary>The most <see cref="GrantRounds"/>.</summary>
    public const long MaximumGrantRounds = 100;

    /// <summary>
    /// On a <c>rounds</c> rule with <see cref="GrantRounds"/> (ADR 0072: Reassigned's sidearm): the weapon slot whose weapon gets the rounds,
    /// whatever is in hand; empty for the weapon in hand. A fight that never holds that slot's weapon never fires them.
    /// </summary>
    public string ToSlot { get; init; } = "";

    /// <summary>
    /// On a <c>rounds</c> rule (ADR 0072: Reassigned's random kind): more rounds keys. Each firing grants the rounds of one of the rule's own
    /// key and these, picked at random, each equally likely. Each is a rounds key as the rule's own is.
    /// </summary>
    public ImmutableArray<string> OneOf { get; init; } = [];
    /// <summary>The most <see cref="OneOf"/> keys.</summary>
    public const int MaximumOneOf = 10;

    /// <summary>
    /// On a <c>rounds</c> rule (ADR 0069: St. Elmo's Engine): a rounds key of the pack, which shuts the rule's gate while it's on. The rule
    /// hears nothing while the weapon in hand fires those rounds (the shock rounds' hits add no stacks), and such an event doesn't count.
    /// </summary>
    public string WhileOff { get; init; } = "";

    /// <summary>
    /// On a <c>rounds</c> rule (ADR 0069): a firing's rounds wait for the next completed reload, and go to the weapon in hand then, unless
    /// the magazine is empty as it fires (the shot's own round spent), when they come at once. A firing while some wait is lost.
    /// </summary>
    public bool AtReloadEnd { get; init; }

    /// <summary>On a <c>rounds</c> rule (ADR 0069): rounds fewer than the full magazine that a firing grants (St. Elmo's Engine's 29 of 30).</summary>
    public long LessRounds { get; init; }
    /// <summary>The most <see cref="LessRounds"/>.</summary>
    public const long MaximumLessRounds = 100;

    /// <summary>
    /// On a <c>rounds</c> rule (the owner's call of 2026-11-28 on Hollow-Point): the most rounds a weapon holds, in its full magazines as the grant resolves
    /// them. A grant tops the rounds up to that many, never past it, and never takes any away; 0 leaves them uncapped.
    /// </summary>
    public long MaxMagazines { get; init; }

    /// <summary>The cap of a build with these gear talents, before a magazine's.</summary>
    public long MaxIn(IReadOnlySet<string>? gearTalents) => MaxWith is { } raised && gearTalents?.Contains(raised.Talent) == true ? raised.Max : Max;
    /// <summary>The most stacks any fight can give this rule, which its key must have room for.</summary>
    public long HighestMax => MaxWith is { } raised ? Math.Max(Max, raised.Max) : Max;

    /// <summary>
    /// Whether <see cref="Loss"/> and <see cref="LossEvery"/> fit: both unset, or on a stacks rule that nothing else times, spreads or
    /// pools, with rows from above 0 up in order. The validator and the fight both ask this.
    /// </summary>
    public bool LossFits => Loss.IsDefaultOrEmpty ? LossEvery == 0 && !LossFromRise : (!LossFromRise || FiringEvery == 0) &&
        Kind == "stacks" && double.IsFinite(LossEvery) && LossEvery is >= 0.1 and <= 600 && Duration == 0 && DurationStat.Length == 0 && !Refresh && Decay == 0 &&
        !FromFirstGain && RefreshOn.Length == 0 && Pool.Length == 0 && GainWhileHolstered == 0 && ResetOn != "target_death" && AlsoResetOn != "target_death" && ConsumeOn != "target_death" &&
        Loss[0].Above == 0 && Loss.All(row => row.Amount is >= 1 and <= 10000) && Loss.Zip(Loss.Skip(1)).All(pair => pair.First.Above < pair.Second.Above);

    /// <summary>Whether <see cref="MaxWith"/> fits: unset, or on a stacks rule with a fixed cap below its own. The validator and the fight both ask this.</summary>
    public bool MaxWithFits => MaxWith is not { } raised || Kind == "stacks" && raised.Talent.Length > 0 && raised.Max > Max && raised.Max <= 10000 && MaxMagazine == 0 && Pool.Length == 0;
    /// <summary>
    /// On a status, buff, ready or stacks rule with an event: the rule counts, arms, applies, gains or fires only while this buff, ready or
    /// stacks key is active, or with <see cref="WhileFull"/> while the stacks key is at its cap. A status rule's bullet
    /// events read the key as it stood when the bullet was fired (Ardent burns only from a meter that was already full); a
    /// buff, ready or stacks rule reads it as it stood before the event. With <see cref="WhileArmorBelow"/> either gate opens it.
    /// </summary>
    public string WhileKey { get; init; } = "";
    /// <summary>
    /// With <see cref="WhileKey"/> naming a <c>cycle</c> rule's key (ADR 0041: True Patriot's clock), on a buff, ready or stacks rule: it gains
    /// only while the cycle shows this value at the event.
    /// </summary>
    public string WhileValue { get; init; } = "";
    /// <summary>
    /// On a <c>cycle</c> rule (ADR 0041: Waving the Flag): its phases' boundaries are multiples of this stat's value as the fight starts, which
    /// must be above 0, so phases of 1, 2 and 3 with a stat of 2 change every 2 s.
    /// </summary>
    public string ScaleStat { get; init; } = "";
    /// <summary>On a timed buff with an event (ADR 0041: True Patriot's colours, and White's once a second): a gain while it's on changes nothing, so
    /// its time runs from the gain that turned it on. On a status rule with <see cref="ApplyOnHit"/> (Dragon's Breath): a hit on an enemy that already
    /// has the status, from a talent or a skill, does nothing, so it runs out before the rule puts it on again.</summary>
    public bool NoRenew { get; init; }
    /// <summary>
    /// On a buff held on each enemy (ADR 0042: Hostile Negotiations' marks): at most this stat's value (read as the fight starts, rounded) of
    /// enemies hold it at once; a gain on another enemy when that many do takes it off the one that gained it first. A renewal keeps its place.
    /// </summary>
    public string LimitStat { get; init; } = "";
    /// <summary>
    /// On a <see cref="LimitStat"/> buff (ADR 0052: Camaraderie's marks): at the limit, a gain on an enemy not holding it is refused and
    /// the enemies holding it keep it, where otherwise the one that gained it first loses it.
    /// </summary>
    public bool LimitBlocks { get; init; }
    /// <summary>
    /// On a <see cref="LimitStat"/> buff (ADR 0061: Ostracize's mark): this true-only selector is on in the player's state while any enemy holds
    /// the buff, so all the player's damage reads it (Ostracize's 30% while a mark exists). No other rule's key, and nothing gates on it.
    /// </summary>
    public string AnyKey { get; init; } = "";
    /// <summary>
    /// On a <see cref="LimitStat"/> buff whose <see cref="WhileKey"/> is a count's condition (ADR 0061: Ostracize's mark): the buff ends at once on
    /// every enemy holding it when the count fails (fewer than two enemies left).
    /// </summary>
    public bool EndsWithGate { get; init; }
    /// <summary>Whether <see cref="NoRenew"/> fits: unset, a status rule with <see cref="ApplyOnHit"/>, or a timed buff with an event and no refreshOn or cooldownFromEnd.</summary>
    public bool NoRenewFits => !NoRenew || StatusOnHit || Kind == "buff" && On.Length > 0 && On is not ("skill_out" or "skill_charge") && (Duration > 0 || DurationStat.Length > 0 || DurationFromStatus) &&
        RefreshOn.Length == 0 && !CooldownFromEnd && !GainAtLockoutEnd;
    public bool WhileFull { get; init; }
    /// <summary>
    /// On a buff or ready rule with an event: the rule fires only while the player's armor is below this share of max armor
    /// (strictly), read at the event. With <see cref="WhileKey"/>, either gate opens it (Clutch: low armor, or its post-kill
    /// flag). Only fights with incoming fire track armor; elsewhere armor is full.
    /// </summary>
    public double WhileArmorBelow { get; init; }
    /// <summary>
    /// On a buff or ready rule with an event and no other gate: the rule fires only while this stat is at the value or above,
    /// resolved as the build stood before the event, so an event doesn't open its own gate (Future Perfect's kill at tier 6).
    /// </summary>
    public SimStatGate? WhileStatAtLeast { get; init; }
    /// <summary>
    /// The complement of <see cref="WhileStatAtLeast"/> (ADR 0058: Combat Medic's +1 skill tier below tier 6): the rule fires only while
    /// this stat is below the value, resolved the same way, before the event. Never with <see cref="WhileStatAtLeast"/>.
    /// </summary>
    public SimStatGate? WhileStatBelow { get; init; }
    /// <summary>Whether the rule has a stat gate, at least or below.</summary>
    public bool HasStatGate => WhileStatAtLeast is not null || WhileStatBelow is not null;
    /// <summary>
    /// On a buff or ready rule, or a stacks rule with an event, with no <see cref="Duration"/>: the duration is this stat's value at the fight's start
    /// (Clutch's post-kill window, 4 s plus 1 s per offensive core).
    /// </summary>
    public string DurationStat { get; init; } = "";
    /// <summary>
    /// On a buff or ready rule with an event, in place of <see cref="Every"/>: the cooldown is this stat's value at the fight's start (ADR 0044: Feedback
    /// Loop's 10 s, 5 s with Short Circuit). Never with every, everyGroup, everyPerType or cooldownFromEnd.
    /// </summary>
    public string EveryStat { get; init; } = "";
    /// <summary>
    /// On a buff or ready rule on <c>skill_use</c> (ADR 0044: Feedback Loop): it fires only while another slot's skill, or the shield, has a running cooldown at
    /// the use. A skill out whose cooldown starts at its end isn't cooling, and a stocked skill is while a charge is coming back.
    /// </summary>
    public bool WhileOtherSkillCooling { get; init; }
    /// <summary>
    /// On a stacks rule on <c>target_death</c> gated by a mark's key (ADR 0052: Camaraderie): its gain, at a marked death, is its own plus
    /// one for each of these skills whose damage reached the dying enemy since its mark's run began (with noRenew, the mark's gain): its
    /// impacts and continuous damage on the enemy being shot, its own status ticks there, and its area or extra targets' hits.
    /// </summary>
    public ImmutableArray<string> GainPerSkill { get; init; } = [];
    /// <summary>
    /// Skills whose kills and hits the rule doesn't hear, on a buff, stacks, ready or status rule with <c>skill_kill</c> or <c>skill_hit</c> as its
    /// event or one of its <see cref="Also"/>: skills that damage through an agent of their own (a turret, a drone), for a talent that leaves out
    /// kills by agents the player owns (Outsider, Preservation, Ignited), or whose damage no skill script deals (the Oxidizer's cloud, for Spark).
    /// The rule passes over such an event whole.
    /// </summary>
    public ImmutableArray<string> NotSkills { get; init; } = [];
    /// <summary>
    /// Skills whose kills by a tick of their own burn, bleed or poison the rule doesn't hear, on a rule of those kinds hearing <c>skill_kill</c>: for a talent that
    /// counts only what a skill's script or agent does itself (Skilled, Tech Support). Their other kills still count.
    /// </summary>
    public ImmutableArray<string> NotTicksOf { get; init; } = [];
    /// <summary>
    /// The skills whose uses the rule hears, on a buff, stacks or ready rule with <c>skill_use</c> as its event or one of its <see cref="Also"/>; empty, the
    /// default, hears every skill's. For a talent that counts only some skills (Subjugate's Guardian skills). The rule passes over any other
    /// skill's use whole, as with <see cref="NotSkills"/>; its other events are unchanged.
    /// </summary>
    public ImmutableArray<string> OnlySkills { get; init; } = [];
    /// <summary>
    /// The kind of armor kit a buff, stacks or ready rule hearing <c>armor_kit</c> reacts to: "normal", "instant", or empty, the default, for either.
    /// For talents the game fires only for a kit used in full (R45: Hardened Armor Kits). The rule passes over the other kind's use whole.
    /// </summary>
    public string KitKind { get; init; } = "";
    /// <summary>Whether <see cref="KitKind"/> fits: unset, or a known kind on a buff, stacks or ready rule hearing <c>armor_kit</c>.</summary>
    public bool KitKindFits => KitKind.Length == 0 || KitKind is NormalKit or InstantKit && Kind != "status" && HearsFromSkills("armor_kit");
    public const string NormalKit = "normal", InstantKit = "instant";
    private bool HearsFromSkills(string name) => Kind is "buff" or "stacks" or "ready" or "status" &&
        (On == name || !Also.IsDefaultOrEmpty && Also.Any(gain => gain.On == name));
    /// <summary>Whether <see cref="NotSkills"/> fits: unset, or on a rule of those kinds hearing <c>skill_kill</c> or <c>skill_hit</c>.</summary>
    public bool NotSkillsFits => NotSkills.IsDefaultOrEmpty || HearsFromSkills("skill_kill") || HearsFromSkills("skill_hit");
    /// <summary>Whether <see cref="NotTicksOf"/> fits: unset, or on a rule of those kinds hearing <c>skill_kill</c>, as a tick is no hit.</summary>
    public bool NotTicksOfFits => NotTicksOf.IsDefaultOrEmpty || HearsFromSkills("skill_kill");
    /// <summary>Whether <see cref="OnlySkills"/> fits: unset, or on a buff, stacks or ready rule hearing <c>skill_use</c>.</summary>
    public bool OnlySkillsFits => OnlySkills.IsDefaultOrEmpty || Kind != "status" && HearsFromSkills("skill_use");
    /// <summary>Whether the rule passes over this skill's <c>skill_use</c>.</summary>
    public bool PassesOverUse(string skill) => !OnlySkills.IsDefaultOrEmpty && !OnlySkills.Contains(skill);
    /// <summary>Whether the rule passes over a <c>skill_kill</c> or <c>skill_hit</c> this skill made, by a tick of its own status or not.</summary>
    public bool PassesOver(string skill, bool byTick) => !NotSkills.IsDefaultOrEmpty && NotSkills.Contains(skill) ||
        byTick && !NotTicksOf.IsDefaultOrEmpty && NotTicksOf.Contains(skill);
    /// <summary>
    /// On a timed buff on <c>skill_use</c> (ADR 0045: Rigger's Tend and Befriend): the bonus is the used skill's. Fights hold it for each skill slot apart, gained
    /// by that slot's use before its damage is read; its key is off in the player's state and on only in that slot's skill read, and as it ends that slot's
    /// running use is read again without it.
    /// </summary>
    public bool ForSkillUsed { get; init; }

    /// <summary>Whether <see cref="ForSkillUsed"/> fits: unset, or a timed buff on skill_use with no other gains or other-skill gate.</summary>
    public bool ForSkillUsedFits => !ForSkillUsed || Kind == "buff" && On == "skill_use" && Also.IsDefaultOrEmpty && !WhileOtherSkillCooling && (Duration > 0 || DurationStat.Length > 0);
}

/// <summary>A stacks rule's higher cap with a gear talent on.</summary>
public sealed record SimStackMax
{
    public string Talent { get; init; } = "";
    public long Max { get; init; }
}

/// <summary>
/// What a counted rule's partial count loses (ADR 0080: Apex Engine): <see cref="Amount"/> every <see cref="Every"/> seconds of the fight, gains or
/// not, down to 0; <see cref="WithTwo"/> instead in a build with two of <see cref="Skills"/>; and nothing for <see cref="Pause"/> seconds
/// after each use of one of them. The stacks or buff it earned keep their own time.
/// </summary>
public sealed record SimCountLoss
{
    public long Amount { get; init; }
    public double Every { get; init; }
    public ImmutableArray<string> Skills { get; init; } = [];
    public long? WithTwo { get; init; }
    public double Pause { get; init; }

    /// <summary>Whether the amounts and times fit. The validator and the fight both ask this; the validator also knows the skills.</summary>
    public bool Fits => Amount is >= 1 and <= 10000 && double.IsFinite(Every) && Every is >= 0.1 and <= 600 && !Skills.IsDefault &&
        (WithTwo is null || WithTwo >= 0 && WithTwo <= Amount && Skills.Length > 1) && double.IsFinite(Pause) && Pause is >= 0 and <= 600 && (Pause == 0 || Skills.Length > 0) &&
        (Skills.Length == 0 || WithTwo is not null || Pause > 0) && Skills.Distinct(StringComparer.Ordinal).Count() == Skills.Length;
}

/// <summary>What a stacks rule loses at each tick of its loss while it has more than <see cref="Above"/> stacks.</summary>
public sealed record SimStackLoss
{
    public long Above { get; init; }
    public long Amount { get; init; }
}

public sealed record SimSkillDefinition
{
    public string Skill { get; init; } = "";
    public string Rate { get; init; } = "";
    public string Window { get; init; } = "";
    public string Cooldown { get; init; } = "";
    public string Impact { get; init; } = "";
    public bool CooldownFromEnd { get; init; }
    public string Impacts { get; init; } = "";
    /// <summary>The output with the seconds between a use's impacts. Without it they land together, as the use deploys.</summary>
    public string ImpactInterval { get; init; } = "";
    /// <summary>
    /// The output with the radius, in metres, of each impact's area (ADR 0016): an impact lands on every living enemy within it of the
    /// enemy being shot, with the burn or bleed it puts on. Empty for one enemy.
    /// </summary>
    public string Area { get; init; } = "";
    /// <summary>
    /// The output with the radius, in metres, within which an area's impact deals full damage (R107). Beyond it the damage falls in a
    /// straight line to <see cref="AreaEdge"/> of it at the area's radius. Empty for full damage throughout.
    /// </summary>
    public string AreaFull { get; init; } = "";
    /// <summary>The share of an area's impact an enemy at its radius takes, above 0 up to 1, with <see cref="AreaFull"/>.</summary>
    public double AreaEdge { get; init; }
    /// <summary>The widest skill area, in metres.</summary>
    public const double MaximumArea = 50;
    /// <summary>
    /// The output with the metres between a use's spaced impacts along the enemy line (ADR 0070: the Bombardier Drone's bombs). The run
    /// is centred on the enemy being shot as its first impact lands, its middle impact (the earlier of two) on that enemy's place, and
    /// each impact reaches the enemy being shot and others by their distance from where it lands, within the <see cref="Area"/>. Empty
    /// for impacts landing on the enemy being shot.
    /// </summary>
    public string ImpactSpacing { get; init; } = "";
    /// <summary>
    /// The output with a radius in metres (ADR 0070: the Shrapnel Trap's stuck mines): a use's impacts land, whole, on each other living
    /// enemy within it of the enemy being shot too, each with its own <see cref="Area"/>. Empty for the enemy being shot alone.
    /// </summary>
    public string ImpactsWithin { get; init; } = "";
    /// <summary>
    /// The output with the seconds a use stays out after it, with a cooldown from its end (ADR 0070: a trap's duration): the use ends
    /// <see cref="EndDelay"/> after the later of this and its last impact, so its cooldown starts then. Empty for a use that ends with
    /// its last impact or its window.
    /// </summary>
    public string Lasts { get; init; } = "";
    /// <summary>
    /// The output with a use's capacity (ADR 0070: the Shrapnel Trap's mines), with <see cref="ImpactsWithin"/> and <see cref="Lasts"/>:
    /// when a use's impacts, counted on each enemy they land on, reach it, the use ends <see cref="FullEnd"/> seconds after it instead,
    /// if that's sooner. Empty for none.
    /// </summary>
    public string Capacity { get; init; } = "";
    /// <summary>Seconds from a use to its end when its <see cref="Capacity"/> is taken (ADR 0070: about 2.6 s for the Shrapnel Trap).</summary>
    public double FullEnd { get; init; }
    /// <summary>
    /// Whether a control skill's <see cref="Status"/> (shocked, disoriented, ensnared, blinded or disrupted) goes on the enemy being shot as the
    /// skill is used, for the duration its <see cref="Window"/> output gives, and with an <see cref="Area"/> on those in it (ADR 0017).
    /// </summary>
    public bool ControlStatus { get; init; }
    /// <summary>
    /// A control status's <see cref="Area"/> measured from the player rather than the enemy being shot (ADR 0035: the Jammer Pulse):
    /// an enemy is reached when its own distance from the player is within it.
    /// </summary>
    public bool AreaFromPlayer { get; init; }
    public string Shield { get; init; } = "";
    public string Regeneration { get; init; } = "";
    public ImmutableArray<string> Weapons { get; init; } = [];
    public ImmutableArray<string> ExcludeTags { get; init; } = [];
    public string Status { get; init; } = "";
    /// <summary>A stat that adds to the armor factor of this skill's rate, so armor takes the bonus and health doesn't (R20).</summary>
    public string RateArmorBonus { get; init; } = "";
    /// <summary>"live" for a rate that follows the player's state while the skill runs; empty for one held from deployment.</summary>
    public string RateRead { get; init; } = "";
    /// <summary>The output counting charges a full skill holds. It starts full, and one comes back each cooldown.</summary>
    public string Stock { get; init; } = "";
    /// <summary>The seconds between uses while charges are held.</summary>
    public double StockInterval { get; init; }
    /// <summary>The output with the status's own damage per second. Its presence says the status deals damage of its own, apart from the rate (R65).</summary>
    public string StatusRate { get; init; } = "";
    /// <summary>The output with how long the status lasts after its last application.</summary>
    public string StatusWindow { get; init; } = "";
    /// <summary>A stat that adds to the armor factor of the status's damage, as <see cref="RateArmorBonus"/> does for the rate.</summary>
    public string StatusArmorBonus { get; init; } = "";
    /// <summary>
    /// Selector values the fight's context must hold for the skill to act (ADR 0027: the Demolisher Firefly's weakpoint). Read once for
    /// the whole fight; when they aren't held, the skill steps aside as a <see cref="SimSkillAside"/> skill does.
    /// </summary>
    public ImmutableDictionary<string, string>? RequiresContext { get; init; }
    /// <summary>
    /// The output with the most distinct enemies a use's impact strikes, one each, as it's used (ADR 0027: the Demolisher Firefly's
    /// targets): the enemy being shot, then the nearest others. Empty for the enemy being shot alone.
    /// </summary>
    public string Targets { get; init; } = "";
    /// <summary>
    /// The output with the armor each landed impact repairs on the player, under enemy fire, capped at the maximum, whether or not
    /// it's needed (ADR 0028: the Leech Hive). Empty for none.
    /// </summary>
    public string ImpactRepair { get; init; } = "";
    /// <summary>The seconds between a use's last impact and its end, which a cooldown from the end waits out (ADR 0028: 2 s).</summary>
    public double EndDelay { get; init; }
    /// <summary>The longest <see cref="EndDelay"/>, in seconds.</summary>
    public const double MaximumEndDelay = 60;
    /// <summary>
    /// Seconds from each landed impact to its <see cref="ImpactRepair"/> (ADR 0030: the Leech Hive's travel time plus 0.8 s); 0 for a
    /// repair with the impact. A repair due at or after the fight's end lands nothing.
    /// </summary>
    public double RepairDelay { get; init; }
    /// <summary>
    /// The share of the player's maximum armor their armor must be below for the skill to be used (ADR 0030: 1, below full, for the
    /// repair skills); 0 for no such wait. A ready skill waits until it holds. Without enemy fire it never does, so the skill steps aside.
    /// </summary>
    public double UseArmorBelow { get; init; }
    /// <summary>
    /// A repair skill's (ADR 0030): the output with the armor each repair restores on the player, capped, or with a
    /// <see cref="RepairCloud"/> the armor a second. Empty for a skill that repairs nothing this way. Through the use's window,
    /// every <see cref="RepairEvery"/> seconds from the use, the skill checks the player's armor: below <see cref="RepairBelow"/>
    /// of the maximum (below full when 0), and with the last repair landed and its cloud over, it repairs, landing
    /// <see cref="RepairLag"/> seconds later. Each repair spends one of <see cref="RepairCount"/>'s, if it has one; with all spent the
    /// use ends, <see cref="EndDelay"/> after the last landed.
    /// </summary>
    public string Repair { get; init; } = "";
    public double RepairEvery { get; init; }
    public double RepairLag { get; init; }
    public double RepairBelow { get; init; }
    /// <summary>The output with how many repairs a use holds (charges, mines); empty for as many as its window allows.</summary>
    public string RepairCount { get; init; } = "";
    /// <summary>
    /// The output with the seconds each repair lasts as a cloud, restoring half of <see cref="Repair"/> every 0.5 s from 0.5 s after it
    /// lands, whatever the player's armor; empty for a repair that lands at once.
    /// </summary>
    public string RepairCloud { get; init; } = "";
    /// <summary>
    /// A buff hive's (ADR 0031): the output with the seconds each charge's buff lasts. Its charges are timed as a repair skill's
    /// (<see cref="RepairEvery"/>, <see cref="RepairLag"/>, <see cref="RepairCount"/>), with no armor test: each lands as a
    /// <c>skill_charge</c> event that only the skill's own trigger rules hear, and the next waits until this long after it. Empty for none.
    /// </summary>
    public string ChargeFor { get; init; } = "";
    /// <summary>
    /// Whether a buff hive's charges go to the build's other skills (ADR 0031: the Artificer), not the player: each to a use of another
    /// slot's skill whose window runs, and the same use again only <see cref="ChargeFor"/> after the last one landed on it.
    /// </summary>
    public bool ChargeSkills { get; init; }
    /// <summary>The output with the seconds each charge adds to the running use it lands on (ADR 0031); empty for none.</summary>
    public string Refresh { get; init; } = "";
    /// <summary>
    /// A skill that draws enemy fire (ADR 0034: the Decoy): the output with its health. While its use runs and its health lasts, enemy
    /// hits land on it instead of the player, each spending the stat <c>decoy_damage_share</c> of its raw damage; spent, the use ends.
    /// Empty for none.
    /// </summary>
    public string DecoyHealth { get; init; } = "";
    /// <summary>A skill marking zones on the enemy being shot (ADR 0036: the Achilles Pulse); null for none.</summary>
    public SimSkillZones? Zones { get; init; }
    /// <summary>A skill reviving its user once a use, when enemy fire downs them while it's out (ADR 0037: the Reviver Hive); null for none.</summary>
    public SimSkillRevive? Revive { get; init; }
    /// <summary>
    /// A hive charging skills while holstered (ADR 0031 stage 2c): the seconds between its pulses whenever it isn't out, each sending a
    /// charge to every running use that may take one without spending any, and the seconds from a pulse to its landing (the distance read
    /// as seconds), after which the target takes the next only as long again. 0 for no pulses.
    /// </summary>
    public double HolsteredEvery { get; init; }
    public double HolsteredLag { get; init; }
    /// <summary>The shortest <see cref="HolsteredEvery"/>, in seconds.</summary>
    public const double MinimumHolsteredEvery = 0.05;
    /// <summary>The longest <see cref="RepairEvery"/>, in seconds.</summary>
    public const double MaximumRepairEvery = 10;
    /// <summary>Whether the impact stops at the enemy's armor and never reaches health (ADR 0029: The Howl).</summary>
    public bool ArmorOnly { get; init; }
    /// <summary>
    /// Seconds from a use to its effects (ADR 0029: The Howl's wind-up and wave), or <see cref="FarImpactDelay"/> in a fight whose
    /// enemy distance is beyond <see cref="FarFrom"/> metres. The cooldown still counts from the use.
    /// </summary>
    public double ImpactDelay { get; init; }
    public double FarImpactDelay { get; init; }
    public double FarFrom { get; init; }
    /// <summary>Seconds after a use that its cooldown starts, for a cooldown not from the use's end (ADR 0029: 1.2 s).</summary>
    public double CooldownAfter { get; init; }
    /// <summary>The longest <see cref="ImpactDelay"/>, <see cref="FarImpactDelay"/>, <see cref="CooldownAfter"/> or <see cref="KillDelay"/>, in seconds.</summary>
    public const double MaximumUseDelay = 10;
    /// <summary>
    /// The output with the chance (0 to 1) that a landed impact kills an enemy outright (ADR 0029: The Howl), rolled once per enemy it
    /// reaches whose profile is in <see cref="KillProfiles"/> and whose health is below full. The enemy dies <see cref="KillDelay"/> later,
    /// with no kill repair or kill event for talents. Empty for none.
    /// </summary>
    public string KillChance { get; init; } = "";
    /// <summary>
    /// The output with the factor the enemy hit puts on the skill's own hits, its <see cref="Impact"/> and <see cref="Rate"/>, read with that enemy as the
    /// target: half on an enemy that takes half of explosive damage. The status's <see cref="StatusRate"/>, another kind of damage, doesn't take it. The
    /// skill's shown damage doesn't either. Above 0; empty for none.
    /// </summary>
    public string TargetFactor { get; init; } = "";
    /// <summary>The <c>enemy_target</c> profiles an outright kill can reach (ADR 0029: Normal and Veteran).</summary>
    public ImmutableArray<int> KillProfiles { get; init; } = [];
    public double KillDelay { get; init; }
    /// <summary>
    /// Whether the <see cref="Area"/> is a cloud's (ADR 0024): a status window's with no impact, putting its status on everyone in it
    /// while the use applies. An impact's area puts its status on once per impact instead.
    /// </summary>
    public bool IsCloud => Area.Length > 0 && Impact.Length == 0 && StatusRate.Length > 0;
}

/// <summary>Damage a target takes while a status is on it: a tick of the resolved stat every period.</summary>
public sealed record SimStatusDamageDefinition
{
    public string Status { get; init; } = "";
    public string Tick { get; init; } = "";
    public double Period { get; init; }
    public bool TickOnApply { get; init; }
    /// <summary>A stat that adds to the armor factor of these ticks, read at each tick, so armor takes the bonus and health doesn't (R20).</summary>
    public string ArmorBonus { get; init; } = "";
    /// <summary>
    /// A stat added inside this status's duration factor, <c>(1 + status effects + bonus)</c>, for every talent's, weapon's, blast's and
    /// spread's application that scales, as the source's <c>Bleed_Duration_Final</c> reads (ADR 0043: Trauma Specialist). Skills' own
    /// statuses don't read it: their durations are stats of their own.
    /// </summary>
    public string DurationBonus { get; init; } = "";
    /// <summary>
    /// ADR 0046 (Ember Engine's debuff): a factor on every tick of this status an enemy takes while a buff held on that enemy has its key on, the skills' own
    /// rates included. Fights keep the key off in the player's state, so a tick's amount and a skill's rate are read without it.
    /// </summary>
    public SimTakenFactor? TakenFactor { get; init; }
}

/// <summary>A factor while an enemy holds a key (ADR 0046: a status's; ADR 0061: all the player's damage): the key, and the stat read with it on as the fight starts.</summary>
public sealed record SimTakenFactor
{
    public string Key { get; init; } = "";
    public string Stat { get; init; } = "";
    /// <summary>The factor multiplies only what the enemy's armor takes, not its health (Mosquito Song, Sledgehammer); a <see cref="SimulationRules.TakenFactors"/> row's only.</summary>
    public bool ArmorOnly { get; init; }
}

/// <summary>
/// An enemy target profile's tier (ADR 0063): 1 ranks highest. A profile of one tier has one share of 1; a mixed profile lists each tier's
/// share of its declarations. Random fights draw each enemy's tier from the shares as it arrives; average fights take the largest share,
/// the higher tier on a tie.
/// </summary>
public sealed record SimTargetTier
{
    public int Profile { get; init; }
    public ImmutableArray<SimTierShare> Tiers { get; init; } = [];
}

/// <summary>One tier of a target profile and its share (ADR 0063).</summary>
public sealed record SimTierShare
{
    public int Tier { get; init; }
    public double Share { get; init; }
}

/// <summary>
/// A talent's key held on the enemies of the highest or lowest tier among the living enemies of a driven fight (ADR 0063: High Priority
/// Target, Weakest Link); ties all hold it. One enemy at a time, or the dummy, the one enemy holds it throughout. The key moves at each
/// arrival and death. The player's shots read it as the enemy shot holds it; a key a taken factor names (<see cref="SimulationRules.TakenFactors"/>)
/// is kept off in the player's state and read by the factor instead. Other fights, static and preview results leave the key to the user's
/// setting.
/// </summary>
public sealed record SimTierKey
{
    public const string Highest = "highest";
    public const string Lowest = "lowest";
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    /// <summary><see cref="Highest"/> (tier 1 first) or <see cref="Lowest"/>.</summary>
    public string Pick { get; init; } = "";
}

/// <summary>
/// A mark a talent puts on an enemy in reach (ADR 0061 stage 3c: Agonizing Bite). The fight searches from its start: two or more living enemies
/// within <see cref="Near"/> metres give a random pick among them (another than the last marked, where there is one), else the closest within
/// <see cref="Far"/>; the last marked alone waits <see cref="SameDelay"/> seconds, and nobody in reach waits <see cref="Retry"/>. The player's
/// next bullet hit on the marked enemy consumes it: that hit is a forced critical hit (head or body as rolled) times <see cref="Factor"/>, read
/// with <see cref="Key"/> on as the fight starts, and every bullet hit after it for <see cref="CritSeconds"/> is a forced critical hit, past
/// the cap, while <see cref="CritKey"/> is on. The search runs again as they end. A reload starting, the marked enemy's death to anything else
/// and the player going down take the mark off, and the search runs <see cref="RemoveDelay"/> later (after a down, once up again).
/// </summary>
public sealed record SimRoamingMark
{
    public string Talent { get; init; } = "";
    /// <summary>A true-only selector: a hit on the marked enemy, held off in fights, where only the factor reads it.</summary>
    public string Key { get; init; } = "";
    public string Factor { get; init; } = "";
    /// <summary>A true-only selector, on in fights while the critical hits run.</summary>
    public string CritKey { get; init; } = "";
    public double Near { get; init; }
    public double Far { get; init; }
    public double CritSeconds { get; init; }
    public double SameDelay { get; init; }
    public double RemoveDelay { get; init; }
    public double Retry { get; init; }
    public const double MaximumSeconds = 600;
}

/// <summary>
/// Damage a talent deals over time on its own (Toxic Delivery): its event starts a debuff on the current target that spreads
/// the resolved <see cref="Total"/> stat over one tick per <see cref="Period"/> for <see cref="Duration"/> seconds. The event
/// starts another only while fewer than <see cref="MaxStacks"/> run on the target; at the cap it does nothing.
/// </summary>
public sealed record SimTalentDamageDefinition
{
    public string Talent { get; init; } = "";
    public string On { get; init; } = "";
    public string Total { get; init; } = "";
    public double Duration { get; init; }
    public double Period { get; init; }
    /// <summary>How many of this debuff can run on one target at once, each on its own schedule (Plague of the Outcasts' 50); 1 by default.</summary>
    public int MaxStacks { get; init; } = 1;
    /// <summary>
    /// ADR 0076 stage 3 (Afterburn): the event also starts the debuff on every other living enemy holding stacks of the talent's rule held on
    /// each enemy that the event resets, its total read from that enemy's stacks, and those stacks go, as the enemy being shot's do. No range.
    /// </summary>
    public bool EveryEnemy { get; init; }
}

/// <summary>
/// A talent's blast (ADR 0013): on its event, <see cref="Amount"/> damage to each enemy in the group within <see cref="Within"/>
/// metres of the enemy the event is about (a kill's victim, a hit's target), on that enemy's own pools. Enemies are placed by the
/// fight's enemySpacing; without it, or with one enemy at a time, a blast finds nobody (Regicide's 400% within 5 m).
/// </summary>
public sealed record SimBlastDefinition
{
    public string Talent { get; init; } = "";
    public string On { get; init; } = "";
    /// <summary>The stat giving each enemy's damage, read as the fight's talent damage totals are; empty for a blast that only marks.</summary>
    public string Amount { get; init; } = "";
    /// <summary>
    /// A stacks rule of the same talent held per enemy (cleared at <c>target_death</c>), which gains a stack on each enemy reached and
    /// left alive (Unnerve's marks). Empty for none.
    /// </summary>
    public string Mark { get; init; } = "";
    public double Within { get; init; }
    /// <summary>A stat giving the reach in metres at the fight's start, in place of <see cref="Within"/> (ADR 0039: Overwhelming Force's 10 m). Empty for none.</summary>
    public string WithinStat { get; init; } = "";
    /// <summary>
    /// A status the blast puts on each enemy it reaches and leaves alive (Regicide's bleed), for <see cref="StatusDuration"/> seconds
    /// scaled as the player's own statuses are; it ticks there as any status does. Empty for none.
    /// </summary>
    public string Status { get; init; } = "";
    public double StatusDuration { get; init; }
    /// <summary>Whether <see cref="StatusDuration"/> stands as it is, whatever the player's Status Effects (ADR 0039: Apex Predator's 3 s).</summary>
    public bool FixedDuration { get; init; }
    /// <summary>
    /// How near the player the enemy the event is about must be, by the fight's distance (Apex Predator's 15 m); 0 for any. In a fight
    /// without a distance such a blast never goes off, and the result says so.
    /// </summary>
    public double TargetWithin { get; init; }
    /// <summary>Whether only an event with a weapon behind it sets the blast off: no skill's, status's or talent's kill.</summary>
    public bool WeaponOnly { get; init; }
    /// <summary>
    /// Keys of trigger rules that must all be on as the event comes, for its enemy (ADR 0041: Full Flag needs Red, White and Blue on the dead
    /// enemy); empty for none. In a fight that doesn't drive one of them, the blast never goes off.
    /// </summary>
    public ImmutableArray<string> WhileKeys { get; init; } = [];
    /// <summary>
    /// In place of <see cref="Amount"/> (ADR 0041: Full Flag): each enemy reached takes the event's enemy's maximum health and armor, its armor
    /// times <see cref="VictimArmorShare"/>.
    /// </summary>
    public bool AmountFromVictim { get; init; }
    /// <summary>With <see cref="AmountFromVictim"/>: a stat giving the share of the dead enemy's armor, read for its own target profile as the fight
    /// starts (named enemies' 0.3); empty for all of it.</summary>
    public string VictimArmorShare { get; init; } = "";
    /// <summary>
    /// A stat multiplying the blast's damage on each enemy it reaches, read in that enemy's state as the blast lands, with the keys held on it
    /// (ADR 0041: Red's damage taken on Full Flag); empty for none. It must be 0 or more.
    /// </summary>
    public string ReceiverFactor { get; init; } = "";
    /// <summary>
    /// Whether the blast's damage also lands on the event's own enemy (ADR 0062: Binary Trigger's explosion), on the dummy too, and with no
    /// spacing or one enemy at a time; its status and mark still go only to the others. A kill it makes is not the weapon's: it counts as a
    /// status kill, after the event's other rules.
    /// </summary>
    public bool OnTarget { get; init; }
    /// <summary>The widest blast, in metres.</summary>
    public const double MaximumWithin = 50;
}

/// <summary>
/// A talent's pass-on (ADR 0013): when an enemy dies with that talent's debuff stacks on it (its talentDamage row), they move to the
/// nearest living enemy in the group within <see cref="Within"/> metres, keeping their schedules, up to the receiver's stack cap
/// (Plague of the Outcasts, 25 m). A receiver dying passes them on again.
/// </summary>
public sealed record SimPassOnDefinition
{
    public string Talent { get; init; } = "";
    public double Within { get; init; }
    /// <summary>A stat giving the reach in metres at the fight's start, in place of <see cref="Within"/> (Proliferation's 15 m). Empty for none.</summary>
    public string WithinStat { get; init; } = "";
    /// <summary>
    /// For a status pass-on (Indirect Transmission): the status on the dying enemy that passes on, or "any" for each one on it, in
    /// place of a debuff. Empty for the talent's debuff.
    /// </summary>
    public string Status { get; init; } = "";
    /// <summary>A status pass-on's share of the status's duration as it went on the dying enemy (Indirect Transmission's 50%).</summary>
    public double Share { get; init; }
    /// <summary>A stat giving a status pass-on's share at the fight's start, in place of <see cref="Share"/> (Proliferation's 75%). Empty for none.</summary>
    public string ShareStat { get; init; } = "";
    /// <summary>
    /// Whether a status pass-on also takes a skill's own burn or bleed on the dying enemy (ADR 0015), as the player's status, for its
    /// share of one application.
    /// </summary>
    public bool SkillStatuses { get; init; }
    /// <summary>"nearest" (the default) or, for a status, "all" the living enemies in reach.</summary>
    public string To { get; init; } = "";
    /// <summary>The farthest pass-on, in metres.</summary>
    public const double MaximumWithin = 50;
}

/// <summary>
/// A talent's spread (ADR 0013): when a status newly goes on the enemy being shot, the same status goes on each enemy in the group
/// within <see cref="Within"/> metres of it, for what's left of its duration, at most every <see cref="Every"/> seconds (Creeping
/// Death's 8 m and 15 s). A refresh isn't an application, and a spread status sets off no other.
/// </summary>
public sealed record SimSpreadDefinition
{
    public string Talent { get; init; } = "";
    public double Within { get; init; }
    public double Every { get; init; }
    /// <summary>
    /// Whether a skill's own burn or bleed newly on the enemy being shot spreads too (ADR 0015), as the player's status, for what's left
    /// of it up to one application.
    /// </summary>
    public bool SkillStatuses { get; init; }
    /// <summary>
    /// A chain from one skill's own burn or bleed (ADR 0047: Ortiz: Exuro's Chain Combustion), in place of the talent's statuses: while the enemy
    /// shot holds this skill's own status (as a <c>fromSkill</c> observer reads it), every <see cref="Repeat"/> seconds, and as it newly goes on,
    /// each living enemy in reach not already carrying the status takes it as the player's, for one full application at the skill's rate. The
    /// copies set nothing off. It takes no cooldown and no skillStatuses.
    /// </summary>
    public string FromSkill { get; init; } = "";
    /// <summary>With <see cref="FromSkill"/>, a stat read as the fight starts for the reach, in metres, in place of <see cref="Within"/>.</summary>
    public string WithinStat { get; init; } = "";
    /// <summary>With <see cref="FromSkill"/>, how often it reaches again while the skill's status holds, in seconds.</summary>
    public double Repeat { get; init; }
    /// <summary>The widest spread, in metres.</summary>
    public const double MaximumWithin = 50;
}

/// <summary>
/// A talent's trap (ADR 0013, The Trap): with its weapon in hand, an enemy the player has hit for <see cref="TagAfter"/> seconds is
/// tagged, up to <see cref="MaxTags"/>, the oldest dropped. A headshot kill while the trap is ready, with another enemy tagged, puts
/// <see cref="Status"/> on every other tagged enemy for <see cref="StatusDuration"/> seconds, at any distance, clears the tags and
/// starts a cooldown of <see cref="Every"/> seconds, which each later headshot kill cuts by <see cref="Cut"/>.
/// </summary>
public sealed record SimTrapDefinition
{
    public string Talent { get; init; } = "";
    public double TagAfter { get; init; }
    public int MaxTags { get; init; }
    public string Status { get; init; } = "";
    public double StatusDuration { get; init; }
    public double Every { get; init; }
    public double Cut { get; init; }
    /// <summary>The most enemies a trap can tag.</summary>
    public const int MaximumTags = 10;
}

/// <summary>
/// A talent's redirect (ADR 0013, Bewildered): each weapon hit on a living enemy moves <see cref="Share"/> of its damage to another
/// living enemy within <see cref="Within"/> metres of it, chosen at random, which takes that share as a fixed amount. With nobody
/// in reach the hit lands whole.
/// </summary>
/// <summary>
/// A talent's share of a pellet's damage to other enemies (ADR 0042: Hostile Negotiations): on each <see cref="On"/> pellet, if the enemy shot
/// holds <see cref="Key"/> (a buff held on each enemy) after the event's rules, every other enemy of the group holding it takes <see cref="Share"/>'s
/// value (a stat, read as the fight starts) times the pellet's dealt damage, at any distance, whole.
/// </summary>
public sealed record SimShareDefinition
{
    public string Talent { get; init; } = "";
    public string On { get; init; } = "";
    public string Key { get; init; } = "";
    public string Share { get; init; } = "";
}

public sealed record SimRedirectDefinition
{
    public string Talent { get; init; } = "";
    public double Share { get; init; }
    public double Within { get; init; }
    /// <summary>The widest redirect, in metres.</summary>
    public const double MaximumWithin = 50;
}

/// <summary>
/// A numeric assumption whose default follows the distance (the enemy hit rate, P12): in a fight with a set distance, or for
/// each target with target distances, an input the user hasn't set takes the value of the first band whose <see cref="SimDistanceBand.UpTo"/> reaches the
/// distance, or the last band's beyond them all.
/// </summary>
public sealed record SimDistanceDefault
{
    public string Input { get; init; } = "";
    public ImmutableArray<SimDistanceBand> Bands { get; init; } = [];
}

/// <summary>
/// An input's default in fights with enemy fire (owner, 2026-11-14): an input the user hasn't set takes <see cref="Value"/> there, and keeps
/// its ordinary default elsewhere. The enemy that fires is the enemy shot, so a target default sets both. Only the target takes one for now.
/// </summary>
public sealed record SimIncomingDefault
{
    public string Input { get; init; } = "";
    public double Value { get; init; }
}

/// <summary>
/// A status an enemy's hit puts on the player (ADR 0018): in a fight with enemy fire, each hit that lands from an enemy of profile
/// <see cref="Target"/> puts <see cref="Status"/> on the player for <see cref="Duration"/> seconds, to the later end if it's on. With
/// <see cref="Tick"/>, the resolved stat is dealt every <see cref="Period"/> through bonus armor, armor then health, as a hit is. The
/// <see cref="Resistances"/> stats, summed and capped at 1, shorten the duration by that share, not below <see cref="MinDuration"/>;
/// at 1 the status doesn't go on. A control status goes on with no effect on the player yet.
/// </summary>
public sealed record SimEnemyStatusDefinition
{
    public int Target { get; init; }
    public string Status { get; init; } = "";
    public double Duration { get; init; }
    public string Tick { get; init; } = "";
    public double Period { get; init; }
    public bool TickOnApply { get; init; }
    public ImmutableArray<string> Resistances { get; init; } = [];
    public double MinDuration { get; init; }
}

/// <summary>One band: up to and including <see cref="UpTo"/> metres, or beyond every earlier band when it has none.</summary>
public sealed record SimDistanceBand
{
    public double? UpTo { get; init; }
    public double Value { get; init; }
}

/// <summary>
/// The parts of an enemy's body a body pellet lands on (ADR 0074): four stats, read from the weapon in hand. <see cref="ArmShare"/>
/// and <see cref="LegShare"/> are the shares of body pellets landing on the arms and the legs, each 0 to 1 and together at most 1;
/// the torso takes the rest. <see cref="ArmDamage"/> and <see cref="LegDamage"/> are the weapon's arms and legs multipliers of body
/// damage. Without the row every body pellet lands on the torso.
/// </summary>
public sealed record SimBodyParts
{
    public required string ArmShare { get; init; }
    public required string LegShare { get; init; }
    public required string ArmDamage { get; init; }
    public required string LegDamage { get; init; }
}

/// <summary>
/// An enemy's resistance to a status the player puts on it (ADR 0075): a stat, read with that enemy's target profile. With the row,
/// a status lasts its length × (1 − resistance) on that enemy: 1 or more is immunity, and below 0 lengthens it. A status named by no
/// row resists nothing. Either way, with any row a status that would last under <see cref="MinimumSeconds"/> isn't put on.
/// </summary>
public sealed record SimStatusResistance
{
    /// <summary>The source's floor: a status shorter than this isn't put on (R267).</summary>
    public const double MinimumSeconds = 0.5;
    /// <summary>A fight status (<see cref="GamePack.FightStatuses"/>).</summary>
    public required string Status { get; init; }
    public required string Stat { get; init; }
}

/// <summary>
/// The armor kit a fight can use (ADR 0010): it repairs <see cref="Repair"/> of max armor when its use ends. Each hit during use
/// adds <see cref="ExtendSeconds"/>, at most once per that long, up to <see cref="MaxUseSeconds"/> in all. A build with one of
/// the replacing specializations or talents has a different kit: fights model it only for a talent in <see cref="Abilities"/>.
/// </summary>
public sealed record SimArmorKit
{
    /// <summary>
    /// Talents whose ability is the build's kit (ADR 0021: Hackstep Protocol). In a fight with kits, the ability is used, as a kit is,
    /// when armor is below the kit threshold at the weapon's next decision, but at once, with no use time, on its own cooldown and
    /// with no count; it fires <c>kit_ability</c>, whose rules grant its repair and bonus armor. While it cools, an
    /// <see cref="Instant"/> kit from the carried count is used instead.
    /// </summary>
    public ImmutableArray<SimKitAbility> Abilities { get; init; } = [];
    /// <summary>The instant kit (a double press): used in fights that choose it, and in those with a kit ability while the ability cools.</summary>
    public SimInstantKit? Instant { get; init; }
    public double Repair { get; init; }
    public double UseSeconds { get; init; }
    public double ExtendSeconds { get; init; }
    public double MaxUseSeconds { get; init; }
    public ImmutableArray<string> ReplacedBySpecializations { get; init; } = [];
    public ImmutableArray<string> ReplacedByTalents { get; init; } = [];
    /// <summary>Specialization nodes whose repair over time takes the place of the kit's own (ADR 0010 stage 4), one a specialization.</summary>
    public ImmutableArray<SimKitRepair> OverTime { get; init; } = [];
}

/// <summary>
/// An armor kit's repair over time with <see cref="Node"/> active (ADR 0010 stage 4: Survivalist's Distributed Repair and Firewall's
/// Extracellular Matrix Mesh). The kit is used as any other, but repairs nothing itself: from the end of its use,
/// <see cref="Armor"/> of maximum armor and <see cref="Health"/> of maximum health are repaired over <see cref="Seconds"/>, in equal parts
/// every <see cref="Period"/>, the first one period in. Each part is times 1 plus <see cref="Bonus"/>, a stat read as the fight starts.
/// Going down ends it, and no other kit is used while it runs.
/// </summary>
public sealed record SimKitRepair
{
    public const double MaximumShare = 10, MaximumSeconds = 60, MinimumPeriod = 0.1;
    public string Node { get; init; } = "";
    public double Armor { get; init; }
    public double Health { get; init; }
    public double Seconds { get; init; }
    public double Period { get; init; }
    public string Bonus { get; init; } = "";
    /// <summary>How many parts it lands in.</summary>
    public int Parts => (int)Math.Round(Seconds / Period);
}

/// <summary>
/// A talent's cycle of consecutive headshots with weapons carrying <see cref="WeaponTag"/> (ADR 0021: Headache, R126). Each shot with
/// such a weapon counts: a headshot adds 1, and from <see cref="KillFrom"/> on only a headshot that kills does. Any other shot (a body
/// hit, a shot that lands nothing, or a headshot that doesn't kill from <see cref="KillFrom"/>) is a miss: the count goes back to 0,
/// unless the <see cref="Allowance"/> stat's misses per cycle forgive it. Swapping weapons resets the cycle. On the new count: at 1,
/// <see cref="Key"/> goes on until the next headshot with any weapon has landed; at 2, <see cref="Repair"/> of max armor is repaired, or
/// at full armor added as lasting bonus armor while bonus armor is below <see cref="BonusArmorCap"/> of max armor; at 3, the magazine
/// is refilled; past 3, all three. Stats are read as the fight starts.
/// </summary>
public sealed record SimHeadshotCycle
{
    public string Talent { get; init; } = "";
    public string WeaponTag { get; init; } = "";
    public string Key { get; init; } = "";
    public string Repair { get; init; } = "";
    public string BonusArmorCap { get; init; } = "";
    public string Allowance { get; init; } = "";
    public int KillFrom { get; init; }
}

/// <summary>
/// A talent's pool of empowered hits on the player (ADR 0048: Aces &amp; Eights' Dead Man's Hand), in driven fights. Each landed hit with a weapon
/// carrying one of <see cref="WeaponTags"/> counts one, a headshot two; the count reaching <see cref="Count"/> rolls one of <see cref="Rolls"/> by
/// its weight from the fight's own stream and adds that stat's shots (read as the fight starts) to the pool, up to <see cref="Max"/>, restarting
/// one <see cref="Duration"/> timer whose end empties the pool. With <see cref="SkipAfterGrant"/> the first count after a grant clears the count
/// without counting. While the pool holds, <see cref="Key"/> is on; each landed hit with those weapons spends one, after the shot's damage and
/// before its own count. The count and the pool hold through swaps, reloads, kills and enemies; each fight starts empty.
/// </summary>
public sealed record SimPool
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public ImmutableArray<string> WeaponTags { get; init; } = [];
    public int Count { get; init; }
    public bool SkipAfterGrant { get; init; }
    public ImmutableArray<SimPoolRoll> Rolls { get; init; } = [];
    public int Max { get; init; }
    public double Duration { get; init; }
}

/// <summary>
/// A talent's count stepping with the open cover cycle's phases (ADR 0049: Umbra Initiative's two branches), in driven fights with that cycle. Once a
/// second from each phase's start (the first step at 1 s, none in a shorter stay, a step due at the phase's end included), in its
/// <see cref="GainIn"/> phase (<c>cover</c> or <c>open</c>) the count gains <see cref="Gain"/>, up to <see cref="Max"/>; in the other it loses
/// <see cref="Loss"/>, or spends up to <see cref="Spend"/>, each stack spent repairing <see cref="RepairPerStack"/> of max armor at once under enemy
/// fire. The stats are read as the fight starts. The count is <see cref="Key"/>, a numeric input; <see cref="OpenKey"/>, a true-only selector, is on
/// while the player is in the open. The count starts at 0 and holds through swaps, reloads and kills; nothing steps while the player is down. Other
/// fights leave the keys to the user's settings.
/// </summary>
public sealed record SimCoverStacks
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public string GainIn { get; init; } = "";
    public string Gain { get; init; } = "";
    public string Max { get; init; } = "";
    public string Loss { get; init; } = "";
    public string Spend { get; init; } = "";
    public string RepairPerStack { get; init; } = "";
    public string OpenKey { get; init; } = "";

    /// <summary>The phases a count can gain in.</summary>
    public const string Cover = "cover", Open = "open";
}

/// <summary>
/// A talent's key passed on at fixed intervals while armor is full (ADR 0050: Future Initiative's Ground Control). In driven fights under enemy
/// fire, <see cref="Key"/>, a true-only selector, comes on at the first pass (every <see cref="Every"/> seconds from the fight's start) that
/// finds armor at its maximum, bonus armor aside, and goes at once on any damage to the player: a hit on bonus armor, armor or health, or a
/// status tick, not a hit a raised shield takes whole. A pass at a hit's time doesn't restore what the hit took off. Without enemy fire it's
/// on throughout; fights under fire without talent triggers, static and preview results leave it to the user's settings.
/// </summary>
public sealed record SimArmorPass
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public double Every { get; init; }
}

/// <summary>
/// A talent's count of the enemies targeting the player (ADR 0051: Aegis's Stoic). In driven fights under enemy fire the fight writes, every
/// <see cref="Every"/> seconds from its start, the living enemies within <see cref="Radius"/> metres of the player, at most <see cref="Max"/>,
/// to <see cref="Key"/>, a numeric input: with several at once those in the group, one at a time the attackers. While a Decoy draws the fire
/// they go to <see cref="DecoyKey"/> instead, if the row has one, and the player's count is 0. A read takes the count as at the last
/// recount at or before it, and a recount at an event's own time counts after it. Fights under fire without talent triggers set the
/// attackers, at most <see cref="Max"/>, once at the start; fights without enemy fire, static and preview results leave the keys to the
/// user's settings.
/// </summary>
public sealed record SimTargetCount
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public string DecoyKey { get; init; } = "";
    public double Every { get; init; }
    public int Max { get; init; }
    public double Radius { get; init; }
}

/// <summary>
/// A talent's count for one skill slot, built while that slot isn't cooling (ADR 0054: Kinetic Momentum). In driven fights with skills,
/// <see cref="Key"/>, a numeric input, starts at 0 and gains 1 at each tick, every <see cref="Every"/> seconds from the fight's start, at
/// which <see cref="Slot"/> isn't cooling, up to <see cref="Max"/>. A slot is cooling while its skill's cooldown runs or starts at that tick,
/// or, for a shield the fight runs, while it's broken; a slot with no skill the fight runs never cools. The count goes to 0 as the slot's
/// cooldown starts, after the read of a use deploying then. A tick comes after every other event at its time but the weapon's decision, as
/// the cover clock's does; while the player is down nothing steps, a clear still lands, and the ticks keep their times. Rows of different
/// talents may share a key and slot (a talent and its Perfect, which can't be worn together). Other fights, static and preview results leave
/// the key to the user's settings.
/// </summary>
public sealed record SimSkillStacks
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public string Slot { get; init; } = "";
    public double Every { get; init; }
    public int Max { get; init; }
}

/// <summary>
/// A talent's count built while the player has bonus armor (ADR 0059: Intimidate). In driven fights under enemy fire, <see cref="Key"/>, a
/// numeric input, starts at 0, and at each tick, every <see cref="Every"/> seconds from the fight's start, gains 1, up to <see cref="Max"/>, if
/// the player has bonus armor then; otherwise, or while the player is down, it goes to 0. A tick comes after every other event at its time
/// but the weapon's decision, as the cover clock's does. Rows of different talents may share a key (a talent and its Perfect, which can't be
/// worn together). Other fights, static and preview results leave the key to the user's settings.
/// </summary>
public sealed record SimBonusArmorStacks
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public double Every { get; init; }
    public int Max { get; init; }
}

/// <summary>
/// A talent's count spent by hits taken, each repairing its hit (ADR 0059: Prima Donna). In driven fights under enemy fire,
/// <see cref="Key"/>, a numeric input, starts at <see cref="Start"/> and gains 1 at each tick, every <see cref="Every"/> seconds from the
/// fight's start, up to <see cref="Max"/>; nothing gains while the player is down. Each hit taken (an enemy's or a status tick) with damage,
/// with the talent in hand and the count at 1 or more, spends 1, and the hit is given back after its own events: what it took from armor
/// and from health, each to its own pool (not what it took from bonus armor), as a talent's repair. A hit that downs the player spends 1
/// but isn't undone. One row a talent, each its own key. Other fights, static and preview results leave the key to the user's settings.
/// </summary>
public sealed record SimRepairStacks
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public int Start { get; init; }
    public double Every { get; init; }
    public int Max { get; init; }
}

/// <summary>
/// A talent's armor repair from the damage the player's skills deal (ADR 0066: Refactor's Return to Sender). In a fight with skills under
/// enemy fire, the damage skills deal as they hit (impacts, on every enemy they reach, and continuous damage, each cut to what the enemy has
/// left) gathers, but a status's ticks and the damage of a skill in <see cref="Except"/> don't. At each tick, every <see cref="Every"/>
/// seconds from the fight's start, what gathered repairs <see cref="Share"/>, a stat, of itself to armor, and is cleared. With
/// <see cref="BonusArmorCap"/>, a stat, above 0 and armor full after that repair, the whole repair becomes bonus armor with no end too, up to
/// that share of max armor in all the player's bonus armor. Nothing is repaired while the player is down. One row a talent.
/// </summary>
public sealed record SimSkillDamageRepair
{
    public string Talent { get; init; } = "";
    public string Share { get; init; } = "";
    public double Every { get; init; }
    public string BonusArmorCap { get; init; } = "";
    public ImmutableArray<string> Except { get; init; } = [];
}

/// <summary>
/// A talent's count cashed in at a swap away (ADR 0059: Busy Little Bee). In driven fights with a weapon rotation, the fight counts the
/// enemies the talent's weapon hits that it hasn't hit since its list last cleared, up to <see cref="Max"/>, while the bonus isn't running.
/// A swap away from that weapon with a count starts the bonus: <see cref="Key"/>, a numeric input, holds the count for
/// <see cref="Duration"/> seconds and is 0 otherwise, and the count and list clear; nothing counts while it runs, and a swap then does
/// nothing. One row a talent, each its own key. Other fights, static and preview results leave the key to the user's settings.
/// </summary>
public sealed record SimSwapStacks
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public int Max { get; init; }
    public double Duration { get; init; }
}

/// <summary>
/// A talent's groups stepped through at swaps (ADR 0060: Counter). In driven fights with a weapon rotation, each swap whose drawn weapon is
/// in one of <see cref="Slots"/> steps <see cref="Key"/>, a selector, to the next of <see cref="Values"/> in order, from the first; a step
/// holds for <see cref="Duration"/> seconds or until the next step, and one running out leaves the key unset with the cycle's place kept,
/// downs included. Entering <see cref="Refill"/>, if set, fills the drawn weapon to its magazine then. A swap into another slot neither
/// steps nor ends anything. One row a talent, each its own key. Other fights, static and preview results leave the key to the user's
/// settings.
/// </summary>
public sealed record SimSwapCycle
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public ImmutableArray<string> Values { get; init; } = [];
    public ImmutableArray<string> Slots { get; init; } = [];
    public double Duration { get; init; }
    public string Refill { get; init; } = "";
}

/// <summary>
/// A talent's key for "the target isn't targeting you" (ADR 0053: Behind You, In Plain Sight), a selector whose only value is true. In
/// driven fights under enemy fire each hit reads it on while a Decoy draws the fire (every enemy turns to it) and off otherwise, as every
/// enemy targets the player. Fights under fire without talent triggers set it off at the start, a Decoy not followed. Fights without enemy
/// fire, static and preview results leave it to the user's setting.
/// </summary>
public sealed record SimDecoyDraw
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
}

/// <summary>
/// A talent's key for time in cover (ADR 0057: Overwatch), a selector whose only value is true: in driven fights, on once the player has
/// been in cover for <see cref="After"/> seconds and off <see cref="Linger"/> seconds after leaving it, returning within the linger keeping
/// the timer running. The open cover cycle's stays start it from 0; the peek cycle (peeking is in cover) and fights without a cycle with the
/// user's in-cover setting on are in cover throughout, so it's on from <see cref="After"/> seconds; without cover it's off (an empty value).
/// Fights without talent triggers, static and preview results leave it to the user's setting.
/// </summary>
public sealed record SimCoverTimer
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public double After { get; init; }
    public double Linger { get; init; }
}

/// <summary>
/// A talent's count for each of two skill slots on a fixed clock from the fight's start (ADR 0056: Alternating Current). The first of
/// <see cref="Slots"/> gains 1 every <see cref="Every"/> seconds up to <see cref="Max"/>, holds it for <see cref="Hold"/> seconds from reaching
/// it, then loses 1 every <see cref="Every"/> seconds to 0 and stays there; the period is twice (max x every + hold - every), and the second slot
/// runs half a period behind, from 0 until then. With only one of the two slots holding a skill, it keeps <see cref="Max"/> once reached. In
/// driven fights with skills a slot's skill reads its own count as <see cref="Key"/> at its reads (each use's deploy, or a live rate's batch);
/// the player's state reads 0. Driven fights without skills, other fights, static and preview results leave the key to the user's setting.
/// </summary>
public sealed record SimSkillClock
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public double Every { get; init; }
    public int Max { get; init; }
    public double Hold { get; init; }
    public ImmutableArray<string> Slots { get; init; } = [];

    /// <summary>The clock's period: twice (max x every + hold - every).</summary>
    public double Period => 2 * (Max * Every + Hold - Every);
}

/// <summary>
/// A talent's key for "no skill deployed or on cooldown" (ADR 0056: Streamline), a selector whose only value is true. In driven fights with
/// skills each read takes it on while no skill slot is out or cooling and no shield the fight runs is up, and off (an empty value) otherwise:
/// an empty slot, or one whose skill steps aside, never blocks it. Driven fights without skills, other fights, static and preview results
/// leave it to the user's setting.
/// </summary>
public sealed record SimSkillsIdle
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
}

/// <summary>
/// A talent's skill agents (ADR 0056: Overclock): the skills whose uses set an agent, and what an agent running does. In driven fights with
/// skills each read takes <see cref="Key"/> on (a selector whose only value is true) while any of the build's agents runs and for
/// <see cref="Linger"/> seconds after the last ends, and off (an empty value) otherwise; and at each whole second an agent runs,
/// <see cref="Cut"/> seconds, if the row has any, come off each skill cooldown that's running, never one that hasn't started (an out turret's). Driven fights
/// without skills, other fights, static and preview results leave the key to the user's setting.
/// </summary>
public sealed record SimSkillAgents
{
    public string Talent { get; init; } = "";
    public string Key { get; init; } = "";
    public double Linger { get; init; }
    public double? Cut { get; init; }
    public ImmutableArray<SimSkillAgent> Agents { get; init; } = [];
}

/// <summary>
/// A skill whose uses set an agent (ADR 0056). The agent runs from the use's effects' start for <see cref="Seconds"/>, where the fight
/// can't time it, or, without, for the use's window (a turret's time out), or to the use's end for one with no window whose cooldown
/// runs from its end (ADR 0070: the Bombardier Drone's run).
/// </summary>
public sealed record SimSkillAgent
{
    public string Skill { get; init; } = "";
    public double? Seconds { get; init; }
}

/// <summary>
/// A Prototype augment's second hit (ADR 0068: Echo). In driven fights, each pellet that lands on a living enemy, or the dummy, draws once on its
/// own stream against <see cref="ChanceStat"/>, read from the weapon in hand's state; a success deals what the pellet dealt again to the same
/// enemy, as the player's talent damage, not a bullet: it fires no hit, and its kill is a kill elsewhere, as a blast's (ADR 0013). One row an
/// augment.
/// </summary>
public sealed record SimHitEcho
{
    public string Augment { get; init; } = "";
    public string ChanceStat { get; init; } = "";
}

/// <summary>
/// A Prototype augment's rounds back (ADR 0068: Paradox). In driven fights, each shot fired, hit or miss, draws once on its own stream against
/// <see cref="ChanceStat"/>, read from the weapon in hand's state; a success puts <see cref="Rounds"/> back as Boomerang's round comes back (ADR
/// 0065): before a reload is decided, never above the magazine as loaded. One row an augment.
/// </summary>
public sealed record SimShotRefill
{
    public string Augment { get; init; } = "";
    public string ChanceStat { get; init; } = "";
    public int Rounds { get; init; }
    public const int MaximumRounds = 100;
}

/// <summary>
/// A Prototype augment's cooldown cut on a hit (ADR 0068: Synesthesia). In driven fights, each pellet that lands on a living enemy, or the dummy,
/// draws once on its own stream against <see cref="ChanceStat"/>, read from the weapon in hand's state; a success takes <see cref="Seconds"/> off
/// every skill cooldown running, the shield's included, as a <c>skill_cooldown_seconds</c> grant does. One row an augment.
/// </summary>
public sealed record SimHitCooldownCut
{
    public string Augment { get; init; } = "";
    public string ChanceStat { get; init; } = "";
    public double Seconds { get; init; }
    public const double MaximumSeconds = 60;
}

/// <summary>
/// A Prototype augment's status on a hit (ADR 0068: Amalgam). In driven fights, each pellet that lands on a living enemy, or the dummy, while
/// the row's cooldown isn't running draws once on its own stream against <see cref="ChanceStat"/>, read from the weapon in hand's state. A
/// success starts <see cref="Every"/> seconds without draws and puts one of <see cref="Statuses"/>, picked evenly, on the enemy as the player's
/// status, for its duration scaled as the player's statuses are; burn and bleed tick the pack's status damage. One row an augment.
/// </summary>
public sealed record SimHitStatus
{
    public string Augment { get; init; } = "";
    public string ChanceStat { get; init; } = "";
    public double Every { get; init; }
    public ImmutableArray<SimHitStatusEntry> Statuses { get; init; } = [];
    public const double MaximumEvery = 60;
    public const double MaximumDuration = 60;
}

/// <summary>
/// A Prototype augment's heal from skill damage (ADR 0068: Anomaly). In driven fights with skills under enemy fire, the damage the player's
/// skills deal as they hit (an impact's on every enemy it reaches, and continuous damage, each cut to what the enemy has left) heals the player
/// at once by <see cref="Share"/>, a stat read from the weapon in hand's state then: armor first, then health, and what's past full is lost. A
/// status's ticks don't heal, nor does the damage of a skill in <see cref="Except"/>. A skill in <see cref="Agents"/> heals only from
/// <see cref="AgentDelay"/> seconds after a use of either skill made while its agent is out or up to that long before it came out. Nothing
/// heals a downed player. One row an augment.
/// </summary>
public sealed record SimSkillDamageHeal
{
    public string Augment { get; init; } = "";
    public string Share { get; init; } = "";
    public ImmutableArray<string> Except { get; init; } = [];
    public ImmutableArray<string> Agents { get; init; } = [];
    public double AgentDelay { get; init; }
    public const double MaximumAgentDelay = 60;
}

/// <summary>
/// A Prototype augment's cut to the damage the player takes (ADR 0068: Quantum). In driven fights under enemy fire, each enemy hit or status
/// tick on the player that isn't down draws once, after it lands, on its own stream against <see cref="ChanceStat"/>, read from the weapon in
/// hand's state, unless the row drew less than <see cref="Every"/> seconds before, or its cut is on or ended less than <see cref="Lockout"/>
/// seconds before. A success multiplies the damage the player takes by <see cref="Factor"/> for <see cref="Duration"/> seconds, after the
/// player's other factors; the damage that drew it lands in full. With <see cref="FactorStat"/> the factor is that stat instead, read from
/// the weapon in hand's state at the draw (Quantum's resistance by armor core since build 6691917). One row an augment.
/// </summary>
public sealed record SimTakenCut
{
    public string Augment { get; init; } = "";
    public string ChanceStat { get; init; } = "";
    public double Factor { get; init; }
    public string FactorStat { get; init; } = "";
    public double Duration { get; init; }
    public double Every { get; init; }
    public double Lockout { get; init; }
    public const double MaximumSeconds = 60;
}

/// <summary>One status an augment's hit (<see cref="SimHitStatus"/>) or a grenade's burst (<see cref="SimGrenade"/>) can put on, and its unscaled duration.</summary>
public sealed record SimHitStatusEntry
{
    public string Status { get; init; } = "";
    public double Duration { get; init; }
}

/// <summary>
/// A talent's explosion from the skills the player throws (ADR 0067: Explosive Delivery). In driven fights with skills, each use of a skill in
/// <see cref="Agents"/> explodes <see cref="Delay"/> seconds later around the enemy being shot then, for <see cref="Amount"/>, a stat read as
/// the skill is used, as the player's own damage: in full on that enemy and within <see cref="Full"/> metres of it, then falling in a straight
/// line to <see cref="Edge"/> of it at <see cref="Within"/>. A use with that enemy no more than <see cref="Beyond"/> metres from the player sets
/// off nothing, nor does one of <see cref="LockoutSkills"/> within <see cref="Lockout"/> seconds of the last that did. With
/// <see cref="Every"/> it explodes again that often, at the same amount, while the use's agent runs. One row a talent.
/// </summary>
public sealed record SimSkillExplosion
{
    public string Talent { get; init; } = "";
    public ImmutableArray<SimSkillAgent> Agents { get; init; } = [];
    public string Amount { get; init; } = "";
    public double Delay { get; init; }
    public double Within { get; init; }
    public double Full { get; init; }
    public double Edge { get; init; } = 1;
    public double Beyond { get; init; }
    public double Every { get; init; }
    public ImmutableArray<string> LockoutSkills { get; init; } = [];
    public double Lockout { get; init; }
    /// <summary>A stat multiplying the damage on each enemy the explosion hits, read in that enemy's state as a blast's is; empty for none.</summary>
    public string ReceiverFactor { get; init; } = "";

    /// <summary>The share of the damage an enemy this far from the explosion takes.</summary>
    public double Share(double distance) => distance <= Full || Within <= Full ? 1 : Math.Max(Edge, 1 - (1 - Edge) * (distance - Full) / (Within - Full));
}

/// <summary>
/// A grenade the player can throw (ADR 0077). In driven fights that choose it, a throw takes the weapon out of action for <see cref="Throw"/>
/// seconds, and <see cref="Fuse"/> seconds after the throw ends the grenade bursts around the enemy it was thrown at, for <see cref="Damage"/>,
/// a stat read as the throw ends, as the player's own damage: in full within <see cref="Full"/> metres, then falling in a straight line to
/// <see cref="Edge"/> of it at <see cref="Within"/> metres, which <see cref="RadiusStat"/> widens by (1 + its value). <see cref="ArmorStat"/>
/// adds to the burst's armor factor. A throw starts no sooner than <see cref="Ready"/> seconds after the last one started, while any of the
/// <see cref="Capacity"/> grenades, plus <see cref="CapacityStat"/>'s, are left. Each of <see cref="Statuses"/> goes on every living enemy the
/// burst reaches, whole at any distance, as the player's own status (ADR 0078); a grenade with statuses may have no damage, and then its burst
/// is no hit. With <see cref="Scatter"/> it bursts as several mini grenades instead, each with this damage and reach. <see cref="LeavesOut"/> names what the row leaves out of fights, for the result. One row a grenade.
/// </summary>
public sealed record SimGrenade
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Damage { get; init; } = "";
    public string ArmorStat { get; init; } = "";
    public double Within { get; init; }
    public double Full { get; init; }
    public double Edge { get; init; } = 1;
    public string RadiusStat { get; init; } = "";
    public double Fuse { get; init; }
    public double Throw { get; init; }
    public double Ready { get; init; }
    public int Capacity { get; init; }
    public string CapacityStat { get; init; } = "";
    public ImmutableArray<SimHitStatusEntry> Statuses { get; init; } = [];
    public string LeavesOut { get; init; } = "";
    public SimGrenadeScatter? Scatter { get; init; }
    /// <summary>
    /// A stat multiplying the grenade's damage on each enemy it hits, read in that enemy's state as a blast's is; empty for none. Its mini
    /// grenades, second hits and fireworks take it too, and its statuses don't.
    /// </summary>
    public string ReceiverFactor { get; init; } = "";

    /// <summary>The most grenades a row or a fight holds.</summary>
    public const int MaximumCapacity = 20;
    /// <summary>The longest throw, in seconds.</summary>
    public const double MaximumThrow = 10;

    /// <summary>The share of the damage an enemy this far from the burst takes, with the burst reaching this far.</summary>
    public double Share(double distance, double within) =>
        distance <= Full || within <= Full ? 1 : Math.Max(Edge, 1 - (1 - Edge) * (distance - Full) / (within - Full));
}

/// <summary>
/// The mini grenades a grenade bursts into (ADR 0078 stage 7: the cluster grenade). It lands <see cref="Off"/> metres from the enemy it was
/// thrown at, square to the enemies' line. Each of <see cref="Pieces"/> comes down at a spot drawn from its ranges around there, the whole pattern
/// turned at random, and bursts one of <see cref="Delays"/> seconds after the fuse, dealt out at random: the grenade's damage, by its falloff, on
/// every living enemy it reaches. The minis are the player's own damage, no grenade's hit or effect, and a kill by
/// one is a kill but no grenade's.
/// </summary>
public sealed record SimGrenadeScatter
{
    public double Off { get; init; }
    public ImmutableArray<SimGrenadePiece> Pieces { get; init; } = [];
    public ImmutableArray<double> Delays { get; init; } = [];
    public const int MaximumPieces = 20;
    /// <summary>The longest delay, in seconds.</summary>
    public const double MaximumDelay = 10;
}

/// <summary>Where one mini grenade comes down around the landing point, in metres: a spot even over each range.</summary>
public sealed record SimGrenadePiece(double XFrom, double XTo, double YFrom, double YTo);

/// <summary>
/// A talent's grenades back in a fight (ADR 0077 stage 3: Hoarder, Mad Bomber, One in the Hand). In driven fights throwing a grenade, with the
/// talent selected, one grenade comes back, up to the fight's capacity: on <see cref="Time"/>, <see cref="Every"/> seconds after the count
/// falls below <see cref="Below"/>, again each <see cref="Every"/> seconds while it stays below; on <see cref="Throw"/>, as each throw ends
/// (its own grenade back); on <see cref="Kill"/>, for each enemy a grenade kills. With <see cref="Lockout"/>, a throw's or a kill's comes
/// no sooner than that many seconds after the last did. One row a talent.
/// </summary>
public sealed record SimGrenadeRefill
{
    public string Talent { get; init; } = "";
    public string On { get; init; } = "";
    public double Every { get; init; }
    public int Below { get; init; }
    public double Lockout { get; init; }

    public const string Time = "time", Throw = "grenade_throw", Kill = "grenade_kill";
    /// <summary>The longest wait, in seconds.</summary>
    public const double MaximumSeconds = 600;
    /// <summary>The shortest time between refills on time, in seconds.</summary>
    public const double MinimumEvery = 0.1;
}

/// <summary>
/// A talent's second hit from each grenade burst damaging several enemies (ADR 0077 stage 3: Hoarder). In driven fights throwing a grenade,
/// with the talent selected, <see cref="Delay"/> seconds after a burst that hit more than one enemy, each enemy it hit that's still alive takes
/// <see cref="Share"/> of what the burst brought it (before armor and the enemy's damage-taken factors) for each other enemy it hit, up to
/// <see cref="Most"/> of them (0: no limit), as the grenade's damage. It's no grenade hit, nor its kill a grenade's. With <see cref="Key"/>, the setting it takes the
/// place of reads 0 in those fights. One row a talent.
/// </summary>
public sealed record SimGrenadeExtraHit
{
    public string Talent { get; init; } = "";
    public double Share { get; init; }
    public double Delay { get; init; }
    public int Most { get; init; }
    public string Key { get; init; } = "";

    /// <summary>The largest share for each other enemy.</summary>
    public const double MaximumShare = 10;
    /// <summary>The longest delay, in seconds.</summary>
    public const double MaximumDelay = 10;
}

/// <summary>
/// A talent's blasts around other enemies from a grenade's burst (ADR 0077 stage 4: Fireworks Show). In driven fights throwing one of
/// <see cref="Grenades"/>, with the talent selected and several enemies along a line, for each of the first <see cref="Hits"/> enemies a
/// burst catches, up to <see cref="Others"/> living enemies within <see cref="Within"/> metres of it that the burst didn't catch, drawn at
/// random and none twice, each explode from <see cref="DelayFrom"/> to <see cref="DelayTo"/> seconds later (drawn), and not if
/// dead by then: a blast of the grenade's own damage and reach where they stand, on every enemy near, with its damage-taken factors then. It's no
/// grenade hit, nor a grenade's kill, and sets off no blast of its own. One row a talent.
/// </summary>
public sealed record SimGrenadeFireworks
{
    public string Talent { get; init; } = "";
    public ImmutableArray<string> Grenades { get; init; } = [];
    public int Hits { get; init; }
    public int Others { get; init; }
    public double Within { get; init; }
    public double DelayFrom { get; init; }
    public double DelayTo { get; init; }

    /// <summary>The most enemies caught, and others around each, a row counts.</summary>
    public const int MaximumHits = 20, MaximumOthers = 10;
    /// <summary>The longest delay, in seconds.</summary>
    public const double MaximumDelay = 10;
}

/// <summary>One outcome of a pool's roll: its weight, from 0 to 1, and the stat of shots it adds.</summary>
public sealed record SimPoolRoll
{
    public double Weight { get; init; }
    public string Shots { get; init; } = "";
}

/// <summary>
/// A talent's kills alternating between two ranges (ADR 0039: Virtuoso's Symphony). Each of the player's kills the talent hears fires
/// <see cref="NearKill"/> or <see cref="FarKill"/>, by whether the enemy is more than <see cref="Range"/> metres away. A kill on the other
/// side from the last adds one to a count, and the kill bringing it to the <see cref="Threshold"/> stat (read as the fight starts) fires
/// <see cref="Full"/> instead and empties it; for <see cref="Lockout"/> seconds then kills do nothing. The last side starts as near. The talent's
/// buff rules on these events do the rest. A fight without a distance has none of them, and such rules step aside.
/// </summary>
public sealed record SimAlternation
{
    public string Talent { get; init; } = "";
    public double Range { get; init; }
    public string Threshold { get; init; } = "";
    public double Lockout { get; init; }
    public const string NearKill = "kill_near", FarKill = "kill_far", Full = "alternation";
    /// <summary>The events, which only a talent with an alternation hears.</summary>
    public static bool IsEvent(string name) => name is NearKill or FarKill or Full;
    public const double MaximumRange = 100;
}

/// <summary>
/// A talent's cut to its enemies' resistance to a status, on a hit (ADR 0071: Primer Rounds). In driven fights, each pellet that lands on a
/// living enemy, or the dummy, with the weapon in hand's <see cref="Cut"/> stat above 0, puts the cut on that enemy for <see cref="Seconds"/>
/// from then, or renews it, after the bullet's own statuses. While it's on, a <see cref="Status"/> the player starts on that enemy lasts
/// (1 + cut) times as long, and so do its refreshes (R61): fights give enemies no resistance of their own (ADR 0068), so the cut takes it
/// below 0. A status already running isn't lengthened, nor is a copy of one spread from another enemy, nor a skill's own. One row a talent,
/// and one a status.
/// </summary>
public sealed record SimHitResistanceCut
{
    public string Talent { get; init; } = "";
    public string Status { get; init; } = "";
    public string Cut { get; init; } = "";
    public double Seconds { get; init; }
    public const double MaximumSeconds = 60;
    public const double MaximumCut = 10;
}

/// <summary>
/// A talent's stacks from hits, spent by a skill's deploy (ADR 0071: Disruptor Rounds). In driven fights, each bullet from a weapon whose
/// <see cref="Active"/> stat is above 0 landing on a living enemy adds a stack, up to <see cref="Max"/>, and marks that enemy. Each deploy of a
/// skill the fight plays spends them: every marked living enemy takes each tier's status whose <see cref="SimMarkStackTier.From"/> the stacks
/// reach, for <see cref="Seconds"/>, and from <see cref="ReachAt"/> stacks so does every living enemy within <see cref="Within"/> metres of a
/// marked one on the spacing line. A marked enemy's death spends them only from <see cref="ReachAt"/>. Spending clears the stacks and marks.
/// One row a talent.
/// </summary>
public sealed record SimMarkStack
{
    public string Talent { get; init; } = "";
    public string Active { get; init; } = "";
    public int Max { get; init; }
    public double Seconds { get; init; }
    public ImmutableArray<SimMarkStackTier> Tiers { get; init; } = [];
    /// <summary>The stacks from which a spend reaches the enemies near a marked one, and a marked enemy's death spends them; 0 for never.</summary>
    public int ReachAt { get; init; }
    public double Within { get; init; }
    public const int MaximumMax = 1000;
    public const double MaximumSeconds = 60, MaximumWithin = 100;
}

/// <summary>A tier of a talent's stacks (ADR 0071): a spend of at least <see cref="From"/> stacks puts <see cref="Status"/> on.</summary>
public sealed record SimMarkStackTier
{
    public int From { get; init; }
    public string Status { get; init; } = "";
}

/// <summary>
/// A talent's cycle of statuses on each enemy (ADR 0079: Septic Shock). In driven fights, each shot of the talent's weapon landing at least one
/// pellet on a living enemy, or the dummy, counts one on that enemy. The count reaching a step's <see cref="SimStatusCycleStep.Hit"/> puts its
/// status on, as the player's, for its base plus its scaled seconds times the share of <see cref="Pellets"/> that the cycle's first counted shot
/// landed. From <see cref="KeyHit"/> the enemy holds <see cref="Key"/>, which a taken factor reads. Each count up to <see cref="LastHit"/> puts the
/// cycle's end <see cref="Seconds"/> after it; later shots change nothing, and the first after the end starts a new cycle. A swap doesn't end it.
/// One row a talent.
/// </summary>
public sealed record SimStatusCycle
{
    public string Talent { get; init; } = "";
    /// <summary>The pellets that count as all of a shot's.</summary>
    public int Pellets { get; init; }
    public ImmutableArray<SimStatusCycleStep> Steps { get; init; } = [];
    /// <summary>A true-only selector a taken factor names (<see cref="SimulationRules.TakenFactors"/>), kept off in the player's state.</summary>
    public string Key { get; init; } = "";
    public int KeyHit { get; init; }
    public int LastHit { get; init; }
    public double Seconds { get; init; }
    public const int MaximumHits = 1000, MaximumPellets = 100;
    public const double MaximumSeconds = 60;
}

/// <summary>
/// A status a talent puts on the player as its weapon finishes a reload (ADR 0080: Payment in Kind). In driven fights under enemy fire, a finished
/// reload with stacks on <see cref="Stacks"/>, unless as many as at the last one that did this, takes <see cref="Status"/> off the player, and
/// <see cref="Delay"/> later puts it on for <see cref="Seconds"/>, ticking at once and every <see cref="Period"/> for <see cref="Share"/> of maximum
/// armor a stack. The number is forgotten once the stacks run out. Of rules on damage taken, only lockouts hear its ticks. One row a talent.
/// </summary>
public sealed record SimSelfStatus
{
    public string Talent { get; init; } = "";
    /// <summary>The key of a stacks rule of the same talent.</summary>
    public string Stacks { get; init; } = "";
    public string Status { get; init; } = "";
    public double Delay { get; init; }
    public double Seconds { get; init; }
    public double Period { get; init; }
    /// <summary>The share of maximum armor one tick takes for each stack.</summary>
    public double Share { get; init; }
    public const double MaximumSeconds = 60;
}

/// <summary>
/// A talent that holds back part of the damage the player takes (ADR 0079: Tenacity). In driven fights under enemy fire, a headshot kill with the
/// talent's weapon starts <see cref="Seconds"/>, unless it's running. While it runs, the current share of each enemy hit's and status tick's damage
/// is held back. The share starts at <see cref="Base"/>, gains with each of the weapon's bullets landing on a living enemy, up to
/// <see cref="Max"/>, running or not, and loses <see cref="ReloadCut"/> of itself as the weapon's reload starts, down to the base. As the time ends,
/// what was held, less 1 / <see cref="Kills"/> of it for each kill meanwhile, lands at once, and the share is the base again. One row a talent.
/// </summary>
public sealed record SimDamageDelay
{
    public string Talent { get; init; } = "";
    public double Seconds { get; init; }
    public double Base { get; init; }
    public double BodyShot { get; init; }
    public double Headshot { get; init; }
    public double Max { get; init; }
    public int Kills { get; init; }
    public double ReloadCut { get; init; }
    public const int MaximumKills = 100;
    public const double MaximumSeconds = 60;
}

/// <summary>
/// A talent that keeps a raised shield from taking damage (Vanguard). In driven fights with a shield, each time it's raised, the start included, it
/// takes nothing for <see cref="Duration"/> seconds, unless the last raise that gave them was under <see cref="Every"/> seconds ago. One row a talent.
/// </summary>
public sealed record SimShieldImmunity
{
    public string Talent { get; init; } = "";
    public double Duration { get; init; }
    /// <summary>Counted from the raise that gave the last one.</summary>
    public double Every { get; init; }
    public const double MaximumSeconds = 600;
}

/// <summary>One status of a talent's cycle (ADR 0079): the count that puts it on, and its seconds at no pellets and added at all of them.</summary>
public sealed record SimStatusCycleStep
{
    public int Hit { get; init; }
    public string Status { get; init; } = "";
    public double Base { get; init; }
    public double Scaled { get; init; }
}

/// <summary>
/// A talent's primers (ADR 0071: Geri and Freki). In driven fights, a weapon whose <see cref="Damage"/> stat is above 0 fires its first
/// magazine from the offensive shoulder, and each of its reloads swaps the shoulder (the owner's call). Each of its bullets landing on a living
/// enemy adds a primer of the magazine's shoulder to that enemy, up to <see cref="Max"/>; one of the other shoulder first detonates the
/// primers there. Offensive primers deal the damage stat each, as talent damage; defensive ones give the player bonus armor of
/// <see cref="ArmorShare"/> of their armor each, and raise the player's bullet damage to armor by <see cref="ArmorDamage"/> each, for
/// <see cref="Seconds"/>. Either doubles at <see cref="DoubleAt"/> primers or more. Primers last until detonated. One row a talent.
/// </summary>
public sealed record SimPrimer
{
    public string Talent { get; init; } = "";
    public string Damage { get; init; } = "";
    public string ArmorShare { get; init; } = "";
    public string ArmorDamage { get; init; } = "";
    public int Max { get; init; }
    public int DoubleAt { get; init; }
    public double Seconds { get; init; }
    public const int MaximumMax = 100;
    public const double MaximumSeconds = 60;
}

/// <summary>
/// A talent's copy of a status on the player to its next magazine (ADR 0071: Rule Them All). In driven fights under enemy fire, one of
/// <see cref="Statuses"/> that an enemy's hit newly puts on the player is kept, the latest winning. The next reload of a weapon whose
/// <see cref="Share"/> stat is above 0 arms its magazine with it and clears it; a reload with nothing kept ends an armed magazine. The
/// magazine's first floor(magazine x share) rounds, counted as they leave, hit or miss, each put the status on the living enemy they land on
/// for <see cref="Seconds"/>, as the player's own. One row a talent.
/// </summary>
public sealed record SimStatusCopy
{
    public string Talent { get; init; } = "";
    public string Share { get; init; } = "";
    public double Seconds { get; init; }
    public ImmutableArray<string> Statuses { get; init; } = [];
    public const double MaximumSeconds = 60;
}

/// <summary>
/// A talent's charged shot (ADR 0071: Electromagnetic Accelerator). In driven fights, a weapon whose <see cref="Bonus"/> stat is above 0 holds
/// each shot's charge for <see cref="Seconds"/> after its own cycle, so its shots come that much further apart, and each deals (1 + bonus)
/// times its damage: the full charge every time (the owner's call, 2026-12-16). One row a talent.
/// </summary>
public sealed record SimChargedShot
{
    public string Talent { get; init; } = "";
    public string Bonus { get; init; } = "";
    public double Seconds { get; init; }
    /// <summary>The longest hold: the source fires the weapon by itself after 20 s (R254).</summary>
    public const double MaximumSeconds = 20;
    public const double MaximumBonus = 10;
}

/// <summary>
/// A talent's bonus on the hit after a headshot kill (ADR 0023: Headhunter). A headshot kill with any weapon arms it: <see cref="Share"/>
/// of the killing pellet's damage as dealt (the player's own bonuses, before the dead enemy's armor and the health it had left), up to
/// the <see cref="Cap"/> stat of the weapon in hand. The next pellet to land on a living enemy, any weapon and body shots included, adds
/// it and spends it, and meets that enemy's armor like the rest of the hit. A new headshot kill replaces it, sized without the bonus it
/// carried; it lapses after <see cref="Window"/> seconds. The cap is read for each weapon as the fight starts.
/// </summary>
public sealed record SimNextHitBonus
{
    public string Talent { get; init; } = "";
    public double Share { get; init; }
    public string Cap { get; init; } = "";
    public double Window { get; init; }
}

/// <summary>A talent's kit ability: its <see cref="Cooldown"/> stat, in seconds, read as the fight starts.</summary>
public sealed record SimKitAbility
{
    public string Talent { get; init; } = "";
    public string Cooldown { get; init; } = "";
}

/// <summary>
/// A skill that plays no part in a fight (ADR 0022): a fight with skills on runs without it, never using it, rather than refusing the
/// build. <see cref="Why"/> says what it does that fights don't model, for the result's note.
/// </summary>
public sealed record SimSkillAside
{
    public string Skill { get; init; } = "";
    public string Why { get; init; } = "";
}

/// <summary>
/// Zones a skill's use marks on the enemy being shot for the use's window (ADR 0036: the Achilles Pulse). While it's marked and the
/// zones' health lasts, <see cref="Share"/> of the weapon's body hits on it land on a zone: each deals the body hit's damage with the
/// zone multiplier, <see cref="Multiplier"/> × <see cref="Factor"/> (at least 1), added to critical damage as a headshot's is, and
/// spends that much of the zones' health. It stays a body hit for every event and talent.
/// </summary>
public sealed record SimSkillZones
{
    /// <summary>The output with how many zones a use marks.</summary>
    public string Count { get; init; } = "";
    /// <summary>The output with each zone's health.</summary>
    public string Health { get; init; } = "";
    /// <summary>The output multiplying the stat's multiplier (Expertise), read as the use deploys; empty for 1.</summary>
    public string Factor { get; init; } = "";
    /// <summary>The stat with the share of body hits landing on a zone, held to 0 to 1, read at each shot.</summary>
    public string Share { get; init; } = "";
    /// <summary>The stat with the multiplier a zone hit takes in place of a body hit's 1, read at each shot.</summary>
    public string Multiplier { get; init; } = "";
    /// <summary>The selector that reads "true" on the marked enemy in fights driving keys, over the user's own setting; empty for none.</summary>
    public string Key { get; init; } = "";
}

/// <summary>
/// A skill's self-revive (ADR 0037: the Reviver Hive). The user going down while a use runs spends it: they're out of the fight for
/// <see cref="Seconds"/>, fire landing on a downed pool, then back at full health and <see cref="Armor"/> of maximum armor.
/// </summary>
public sealed record SimSkillRevive
{
    /// <summary>The output with the share of maximum armor restored, read as the use deploys; over 1 counts as 1.</summary>
    public string Armor { get; init; } = "";
    /// <summary>The output with the seconds from going down to the revive, read as the use deploys.</summary>
    public string Seconds { get; init; } = "";
    /// <summary>The downed pool, as a share of maximum health.</summary>
    public double PoolShare { get; init; }
    /// <summary>The share of damage a downed player takes.</summary>
    public double DamageTaken { get; init; }
    /// <summary>The seconds an untouched downed pool lasts, bleeding out at a steady rate.</summary>
    public double BleedSeconds { get; init; }
    /// <summary>The seconds after the revive in which nothing hurts the player; 0 for none.</summary>
    public double ImmuneSeconds { get; init; }
    /// <summary>The seconds from the revive to the use's end, where its cooldown starts.</summary>
    public double EndAfter { get; init; }
}

/// <summary>The instant kit: <see cref="Repair"/> of max armor at once, a kit spent, on its own <see cref="Cooldown"/> in seconds.</summary>
public sealed record SimInstantKit
{
    public double Repair { get; init; }
    public double Cooldown { get; init; }
}

public sealed record SimulationRules
{
    public ImmutableArray<SimTriggerDefinition> Triggers { get; init; } = [];
    public ImmutableArray<SimSkillDefinition> Skills { get; init; } = [];
    /// <summary>Skills that step aside in fights (ADR 0022).</summary>
    public ImmutableArray<SimSkillAside> SkillsAside { get; init; } = [];
    public ImmutableArray<SimStatusDamageDefinition> StatusDamage { get; init; } = [];
    public ImmutableArray<SimTalentDamageDefinition> TalentDamage { get; init; } = [];
    /// <summary>Talents' blasts on other enemies (ADR 0013).</summary>
    public ImmutableArray<SimBlastDefinition> Blasts { get; init; } = [];
    /// <summary>Talents' status spreads to other enemies (ADR 0013).</summary>
    public ImmutableArray<SimSpreadDefinition> Spreads { get; init; } = [];
    public ImmutableArray<SimRedirectDefinition> Redirects { get; init; } = [];
    /// <summary>Talents' shares of a pellet's damage to other enemies holding a key (ADR 0042).</summary>
    public ImmutableArray<SimShareDefinition> Shares { get; init; } = [];
    public ImmutableArray<SimTrapDefinition> Traps { get; init; } = [];
    /// <summary>Talents' consecutive-headshot cycles (ADR 0021: Hotshot's Headache).</summary>
    public ImmutableArray<SimHeadshotCycle> HeadshotCycles { get; init; } = [];
    public ImmutableArray<SimPool> Pools { get; init; } = [];
    /// <summary>Talents' counts stepping with the open cover cycle (ADR 0049: Umbra Initiative).</summary>
    public ImmutableArray<SimCoverStacks> CoverStacks { get; init; } = [];
    /// <summary>Talents' keys passed on while armor is full (ADR 0050: Ground Control).</summary>
    public ImmutableArray<SimArmorPass> ArmorPasses { get; init; } = [];
    /// <summary>Talents' counts of the enemies targeting the player (ADR 0051: Aegis's Stoic).</summary>
    public ImmutableArray<SimTargetCount> TargetCounts { get; init; } = [];
    /// <summary>Talents' counts for each skill slot, built while it isn't cooling (ADR 0054: Kinetic Momentum).</summary>
    public ImmutableArray<SimSkillStacks> SkillStacks { get; init; } = [];
    /// <summary>Talents' counts built while the player has bonus armor (ADR 0059: Intimidate).</summary>
    public ImmutableArray<SimBonusArmorStacks> BonusArmorStacks { get; init; } = [];
    /// <summary>Talents' counts spent by hits taken, each repairing its hit (ADR 0059: Prima Donna).</summary>
    public ImmutableArray<SimRepairStacks> RepairStacks { get; init; } = [];
    /// <summary>Talents' armor repairs from the damage skills deal (ADR 0066: Refactor's Return to Sender).</summary>
    public ImmutableArray<SimSkillDamageRepair> SkillDamageRepairs { get; init; } = [];
    /// <summary>Talents' counts of enemies hit, cashed in at a swap away (ADR 0059: Busy Little Bee).</summary>
    public ImmutableArray<SimSwapStacks> SwapStacks { get; init; } = [];
    /// <summary>Talents' groups stepped through at swaps into listed slots (ADR 0060: Counter).</summary>
    public ImmutableArray<SimSwapCycle> SwapCycles { get; init; } = [];
    /// <summary>
    /// Factors on all the player's damage an enemy takes while it holds a key (ADR 0061 stage 3a: Opportunistic, Veer Override): a key a buff
    /// held on each enemy turns on, and the stat read with it on as the fight starts.
    /// </summary>
    public ImmutableArray<SimTakenFactor> TakenFactors { get; init; } = [];
    /// <summary>Marks a talent puts on an enemy in reach, consumed by a bullet hit for critical hits (ADR 0061: Agonizing Bite).</summary>
    public ImmutableArray<SimRoamingMark> RoamingMarks { get; init; } = [];
    /// <summary>Each enemy target profile's tier, or its tiers' shares (ADR 0063).</summary>
    public ImmutableArray<SimTargetTier> TargetTiers { get; init; } = [];
    /// <summary>Talents' keys held on the highest or lowest tier of enemy present (ADR 0063: High Priority Target, Weakest Link).</summary>
    public ImmutableArray<SimTierKey> TierKeys { get; init; } = [];

    /// <summary>Talents' keys for an enemy that isn't targeting the player, set from a Decoy's draw (ADR 0053: Behind You, In Plain Sight).</summary>
    public ImmutableArray<SimDecoyDraw> DecoyDraws { get; init; } = [];
    /// <summary>Talents' keys on while no skill is deployed or on cooldown (ADR 0056: Streamline).</summary>
    public ImmutableArray<SimSkillsIdle> SkillsIdle { get; init; } = [];
    /// <summary>Talents' counts for each of two skill slots on a fixed clock (ADR 0056: Alternating Current).</summary>
    public ImmutableArray<SimSkillClock> SkillClocks { get; init; } = [];
    /// <summary>Talents' keys on after time in cover (ADR 0057: Overwatch).</summary>
    public ImmutableArray<SimCoverTimer> CoverTimers { get; init; } = [];
    /// <summary>Talents' skill agents: a key while one runs and a cut to running cooldowns (ADR 0056: Overclock).</summary>
    public ImmutableArray<SimSkillAgents> SkillAgents { get; init; } = [];
    /// <summary>Talents' explosions from the skills the player throws (ADR 0067: Explosive Delivery).</summary>
    public ImmutableArray<SimSkillExplosion> SkillExplosions { get; init; } = [];
    /// <summary>The grenades the player can throw in fights (ADR 0077).</summary>
    public ImmutableArray<SimGrenade> Grenades { get; init; } = [];
    /// <summary>Talents' grenades back in fights (ADR 0077 stage 3: Hoarder, Mad Bomber, One in the Hand).</summary>
    public ImmutableArray<SimGrenadeRefill> GrenadeRefills { get; init; } = [];
    /// <summary>Talents' second hits from grenade bursts on several enemies (ADR 0077 stage 3: Hoarder).</summary>
    public ImmutableArray<SimGrenadeExtraHit> GrenadeExtraHits { get; init; } = [];
    /// <summary>Talents' blasts around other enemies from grenade bursts (ADR 0077 stage 4: Fireworks Show).</summary>
    public ImmutableArray<SimGrenadeFireworks> GrenadeFireworks { get; init; } = [];
    /// <summary>Prototype augments' second hits (ADR 0068: Echo).</summary>
    public ImmutableArray<SimHitEcho> HitEchoes { get; init; } = [];
    /// <summary>Prototype augments' rounds back on a shot (ADR 0068: Paradox).</summary>
    public ImmutableArray<SimShotRefill> ShotRefills { get; init; } = [];
    /// <summary>Prototype augments' cooldown cuts on a hit (ADR 0068: Synesthesia).</summary>
    public ImmutableArray<SimHitCooldownCut> HitCooldownCuts { get; init; } = [];
    /// <summary>Prototype augments' statuses on a hit (ADR 0068: Amalgam).</summary>
    public ImmutableArray<SimHitStatus> HitStatuses { get; init; } = [];
    /// <summary>Prototype augments' cuts to damage taken (ADR 0068: Quantum).</summary>
    public ImmutableArray<SimTakenCut> TakenCuts { get; init; } = [];
    /// <summary>Prototype augments' heals from skill damage (ADR 0068: Anomaly).</summary>
    public ImmutableArray<SimSkillDamageHeal> SkillDamageHeals { get; init; } = [];
    public ImmutableArray<SimNextHitBonus> NextHitBonuses { get; init; } = [];
    /// <summary>Talents' cuts to their enemies' resistance to a status, on a hit (ADR 0071: Primer Rounds).</summary>
    public ImmutableArray<SimHitResistanceCut> HitResistanceCuts { get; init; } = [];
    /// <summary>Talents' charged shots (ADR 0071: Electromagnetic Accelerator).</summary>
    public ImmutableArray<SimChargedShot> ChargedShots { get; init; } = [];
    /// <summary>Talents' copies of a status on the player to their next magazine (ADR 0071: Rule Them All).</summary>
    public ImmutableArray<SimStatusCopy> StatusCopies { get; init; } = [];
    /// <summary>Talents' primers (ADR 0071: Geri and Freki).</summary>
    public ImmutableArray<SimPrimer> Primers { get; init; } = [];
    /// <summary>Talents' stacks from hits, spent by a skill's deploy (ADR 0071: Disruptor Rounds).</summary>
    public ImmutableArray<SimMarkStack> MarkStacks { get; init; } = [];
    /// <summary>Talents' cycles of statuses on each enemy (ADR 0079: Septic Shock).</summary>
    public ImmutableArray<SimStatusCycle> StatusCycles { get; init; } = [];
    /// <summary>Talents holding back part of the damage the player takes (ADR 0079: Tenacity).</summary>
    public ImmutableArray<SimDamageDelay> DamageDelays { get; init; } = [];
    /// <summary>Talents keeping a raised shield from taking damage for a time (Vanguard).</summary>
    public ImmutableArray<SimShieldImmunity> ShieldImmunities { get; init; } = [];
    /// <summary>Statuses talents put on the player as a reload finishes (ADR 0080: Payment in Kind).</summary>
    public ImmutableArray<SimSelfStatus> SelfStatuses { get; init; } = [];
    /// <summary>Talents' kills alternating between two ranges (ADR 0039: Virtuoso's Symphony).</summary>
    public ImmutableArray<SimAlternation> Alternations { get; init; } = [];
    /// <summary>Talents' debuffs passing on at a death (ADR 0013).</summary>
    public ImmutableArray<SimPassOnDefinition> PassOns { get; init; } = [];
    public ImmutableArray<SimDistanceDefault> DistanceDefaults { get; init; } = [];
    public ImmutableArray<SimIncomingDefault> IncomingDefaults { get; init; } = [];
    /// <summary>Statuses enemies' hits put on the player (ADR 0018).</summary>
    public ImmutableArray<SimEnemyStatusDefinition> EnemyStatuses { get; init; } = [];
    public SimArmorKit? ArmorKit { get; init; }
    /// <summary>The parts of an enemy's body a body pellet lands on, and their damage (ADR 0074).</summary>
    public SimBodyParts? BodyParts { get; init; }
    /// <summary>Enemies' resistances to the statuses the player puts on them (ADR 0075).</summary>
    public ImmutableArray<SimStatusResistance> StatusResistance { get; init; } = [];

    /// <summary>
    /// Every talent a fight rule names, in any of the lists above: one place, so a new kind of rule isn't left out of the set talents
    /// that run at their set's top bonus (R127).
    /// </summary>
    public IEnumerable<string> RuleTalents => Triggers.Select(rule => rule.Talent).Concat(TalentDamage.Select(rule => rule.Talent))
        .Concat(Blasts.Select(rule => rule.Talent)).Concat(Spreads.Select(rule => rule.Talent)).Concat(PassOns.Select(rule => rule.Talent))
        .Concat(Redirects.Select(rule => rule.Talent)).Concat(Traps.Select(rule => rule.Talent)).Concat(HeadshotCycles.Select(rule => rule.Talent)).Concat(Pools.Select(rule => rule.Talent)).Concat(CoverStacks.Select(rule => rule.Talent)).Concat(ArmorPasses.Select(rule => rule.Talent)).Concat(TargetCounts.Select(rule => rule.Talent)).Concat(SkillStacks.Select(rule => rule.Talent)).Concat(BonusArmorStacks.Select(rule => rule.Talent)).Concat(RepairStacks.Select(rule => rule.Talent)).Concat(SwapStacks.Select(rule => rule.Talent)).Concat(SwapCycles.Select(rule => rule.Talent)).Concat(DecoyDraws.Select(rule => rule.Talent)).Concat(SkillsIdle.Select(rule => rule.Talent)).Concat(SkillClocks.Select(rule => rule.Talent)).Concat(CoverTimers.Select(rule => rule.Talent)).Concat(SkillAgents.Select(rule => rule.Talent)).Concat(NextHitBonuses.Select(rule => rule.Talent)).Concat(HitResistanceCuts.Select(rule => rule.Talent)).Concat(ChargedShots.Select(rule => rule.Talent)).Concat(StatusCopies.Select(rule => rule.Talent)).Concat(Primers.Select(rule => rule.Talent)).Concat(MarkStacks.Select(rule => rule.Talent)).Concat(StatusCycles.Select(rule => rule.Talent)).Concat(DamageDelays.Select(rule => rule.Talent)).Concat(ShieldImmunities.Select(rule => rule.Talent)).Concat(SelfStatuses.Select(rule => rule.Talent)).Concat(Alternations.Select(rule => rule.Talent)).Concat(TierKeys.Select(rule => rule.Talent))
        .Concat(Shares.Select(rule => rule.Talent)).Concat(SkillDamageRepairs.Select(rule => rule.Talent)).Concat(SkillExplosions.Select(rule => rule.Talent)).Concat(ArmorKit?.Abilities.Select(ability => ability.Talent) ?? []);
}

public sealed record Theme
{
    public string Primary { get; init; } = "";
    public string Background { get; init; } = "";
    public string Variant { get; init; } = "";
    public ImmutableDictionary<string, string> Colors { get; init; } = ImmutableDictionary<string, string>.Empty;
}

public sealed record LayoutSlotGroup
{
    public string Name { get; init; } = "";
    public ImmutableArray<string> Slots { get; init; } = [];
    public bool CountAttributes { get; init; }
    public long Columns { get; init; }
    public ImmutableArray<string> CompareStats { get; init; } = [];
}

public sealed record LayoutHeadlineStat
{
    public string Stat { get; init; } = "";
    public string BuildOutput { get; init; } = "";
    public bool SkillRates { get; init; }
    public string Label { get; init; } = "";
    public bool Conditional { get; init; }
    public string Unavailable { get; init; } = "";
    public bool LowerIsBetter { get; init; }
}

public sealed record LayoutSummaryGroup
{
    public string Name { get; init; } = "";
    public ImmutableArray<string> Stats { get; init; } = [];
    public ImmutableArray<string> Conditional { get; init; } = [];
}

public sealed record LayoutAssumptionSection(string Name, bool Default);
public sealed record LayoutAttributeCategory(string ID, string Name, string Color);

public sealed record LayoutRarity
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Color { get; init; } = "";
    public ImmutableArray<string> Tags { get; init; } = [];
    public ImmutableArray<string> TagPrefixes { get; init; } = [];
}

public sealed record PackLayout
{
    public ImmutableArray<LayoutSlotGroup> SlotGroups { get; init; } = [];
    public ImmutableArray<LayoutSummaryGroup> Summary { get; init; } = [];
    public ImmutableArray<LayoutHeadlineStat> Headline { get; init; } = [];
    public ImmutableArray<LayoutAttributeCategory> AttributeCategories { get; init; } = [];
    public ImmutableArray<LayoutRarity> Rarities { get; init; } = [];
    public ImmutableArray<LayoutAssumptionSection> AssumptionSections { get; init; } = [];
    /// <summary>How a Prototype item shows, beside the rarities (R74): a build choice, not an item tag, so it has no tags.</summary>
    public LayoutPrototype? Prototype { get; init; }
}

/// <summary>Prototype quality's name and colour, as the game's loot quality table gives them (R74).</summary>
public sealed record LayoutPrototype
{
    public string Name { get; init; } = "";
    public string Color { get; init; } = "";
}

public sealed record ArtworkSource
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string URL { get; init; } = "";
    public string Attribution { get; init; } = "";
    public string License { get; init; } = "";
    public string Notes { get; init; } = "";
}

public sealed record ArtworkAsset
{
    public string ID { get; init; } = "";
    public string Path { get; init; } = "";
    public string Kind { get; init; } = "";
    public string SHA256 { get; init; } = "";
    public string SourceID { get; init; } = "";
}

public sealed record ItemArtwork(string Image, string Icon);

/// <summary>Read by the desktop app only; never by the calculation engine.</summary>
public sealed record PackPresentation
{
    public Theme? Theme { get; init; }
    public PackLayout? Layout { get; init; }
    /// <summary>Icon asset ids keyed by group ("slots", "talents", "skills", "specializations", "nodes") then object id.</summary>
    public ImmutableDictionary<string, ImmutableDictionary<string, string>> Icons { get; init; } = ImmutableDictionary<string, ImmutableDictionary<string, string>>.Empty;
    /// <summary>Specialization artwork (large images) keyed by specialization id.</summary>
    public ImmutableDictionary<string, string> SpecializationImages { get; init; } = ImmutableDictionary<string, string>.Empty;
    public ImmutableDictionary<string, ItemArtwork> ItemArt { get; init; } = ImmutableDictionary<string, ItemArtwork>.Empty;
    public ImmutableArray<ArtworkSource> ArtworkSources { get; init; } = [];
    public ImmutableArray<ArtworkAsset> ArtworkAssets { get; init; } = [];
}

/// <summary>Fixed v1 orders needed to decode legacy (v1–v12) share codes.</summary>
public sealed record LegacyShareOrder
{
    public ImmutableArray<string> Slots { get; init; } = [];
    public ImmutableArray<string> Stats { get; init; } = [];
    public ImmutableArray<string> Scenarios { get; init; } = [];
    public ImmutableArray<string> PassiveSkills { get; init; } = [];
}

/// <summary>A pack-owned limit on items with one tag across explicitly named equipment slots.</summary>
public sealed record EquipmentLimitDefinition
{
    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Tag { get; init; } = "";
    public ImmutableArray<string> Slots { get; init; } = [];
    public long Maximum { get; init; }
}

public sealed record GamePack
{
    public const string WeaponSlotSelector = "weapon_slot";
    /// <summary>A skill's own Expertise grade, for its previews and its modifiers' values alone.</summary>
    public const string SkillUpgradeRankInput = "skill_upgrade_rank";
    /// <summary>The statuses fights know, in order (poison from ADR 0024).</summary>
    // ADR 0035: disrupted (the Jammer Pulse's and EMP Sticky Bomb's) last, so the others keep their order.
    public static readonly ImmutableArray<string> FightStatuses = ["burning", "bleeding", "poisoned", "shocked", "ensnared", "blinded", "disoriented", "disrupted"];
    /// <summary>The fight statuses that deal damage over time, by a <c>statusDamage</c> row or a skill's own rate.</summary>
    public static readonly ImmutableHashSet<string> DamagingStatuses = ImmutableHashSet.Create(StringComparer.Ordinal, "burning", "bleeding", "poisoned");
    /// <summary>
    /// Built in (ADR 0023): "fight" in fights with talent triggers, "static" everywhere else, unset included. A modifier that requires
    /// "static" holds only outside those fights, so the pack can set a static expected value aside where a fight rule plays it.
    /// </summary>
    public const string FightContextSelector = "fight_context";
    public const string FightContextStatic = "static";
    public const string FightContextFight = "fight";

    /// <summary>A selector's value as a requires gate reads it: <see cref="FightContextSelector"/> is "static" while unset.</summary>
    public static string GateValue(IReadOnlyDictionary<string, string> context, string key) =>
        context.TryGetValue(key, out var value) ? value : key == FightContextSelector ? FightContextStatic : "";

    public string ID { get; init; } = "";
    public string Name { get; init; } = "";
    public string Version { get; init; } = "";
    public string GameVersion { get; init; } = "";
    public string Description { get; init; } = "";
    public ImmutableArray<string> Capabilities { get; init; } = [];
    /// <summary>The fixed character level (40 for Division 2), visible to skill previews as "level".</summary>
    public long Level { get; init; }
    public ImmutableArray<StatDefinition> Stats { get; init; } = [];
    public ImmutableDictionary<string, ImmutableArray<CurvePoint>> Curves { get; init; } = ImmutableDictionary<string, ImmutableArray<CurvePoint>>.Empty;
    public ImmutableArray<SelectorDefinition> Selectors { get; init; } = [];
    public ImmutableArray<NumericContextInputDefinition> NumericContextInputs { get; init; } = [];
    public ImmutableArray<BuildOutputDefinition> BuildOutputs { get; init; } = [];
    public ImmutableArray<AttributeDefinition> Attributes { get; init; } = [];
    public ImmutableArray<SlotDefinition> Slots { get; init; } = [];
    public ImmutableArray<EquipmentLimitDefinition> EquipmentLimits { get; init; } = [];
    public ImmutableArray<ItemDefinition> Items { get; init; } = [];
    public ImmutableArray<ModDefinition> Mods { get; init; } = [];
    public ImmutableArray<TalentDefinition> Talents { get; init; } = [];
    public ImmutableArray<SetDefinition> Sets { get; init; } = [];
    public PrototypeDefinition? Prototype { get; init; }
    public ImmutableArray<AccountUpgradeDefinition> AccountUpgrades { get; init; } = [];
    public ImmutableArray<ActiveSkillSlotDefinition> ActiveSkillSlots { get; init; } = [];
    public ImmutableArray<ActiveSkillDefinition> ActiveSkills { get; init; } = [];
    public ImmutableArray<SpecializationDefinition> Specializations { get; init; } = [];
    /// <summary>Collection name ("item", "talent", ...) to old id to current id.</summary>
    public ImmutableDictionary<string, ImmutableDictionary<string, string>> RenamedIds { get; init; } = ImmutableDictionary<string, ImmutableDictionary<string, string>>.Empty;
    public SimulationRules Simulation { get; init; } = new();
    public PackPresentation Presentation { get; init; } = new();
    public LegacyShareOrder LegacyShareOrder { get; init; } = new();
}
