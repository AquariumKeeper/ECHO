using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Expressions;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Core.Engine;

public sealed record EffectChannel(string Kind, ImmutableArray<string> Sources, string Note);
public sealed record TalentEffectCoverage(string Slot, string Talent, string Name, bool Active,
    ImmutableArray<EffectChannel> Channels)
{
    /// <summary>Whether the pack gives the talent any modeled channel; a source audit alone models nothing.</summary>
    public bool Modeled => Channels.Any(channel => channel.Kind != EffectCoverage.SourceAudit);
    /// <summary>The producer's source-audit status, or "" when the talent is not audited.</summary>
    public string AuditStatus => Channels.FirstOrDefault(channel => channel.Kind == EffectCoverage.SourceAudit)?.Sources[0] ?? "";
    public string Description => (Active ? "" : "Weapon effects are inactive in this context; explicitly authored holstered modifiers may still apply. ")
        + (Modeled ? "" : EffectCoverage.NoModel + (Channels.IsEmpty ? "" : " "))
        + string.Join(" ", Channels.Select(channel => channel.Note));
}

/// <summary>Authored-channel evidence, not a certification of complete talent mechanics or combat uptime.</summary>
public sealed record EffectCoverageReport(ImmutableArray<TalentEffectCoverage> Talents, ImmutableDictionary<string, string> Inputs)
{
    public static EffectCoverageReport Empty { get; } = new([], ImmutableDictionary<string, string>.Empty);
    public ImmutableArray<PartyBuff> Party { get; init; } = [];
    public string Note => "Coverage inventories authored effect channels; it does not certify complete talent support or actual contribution.";
    public string InputBasis { get; init; } = "Fixed preview assumptions, not measured combat uptime.";
    public string Summary => Note + EffectCoverage.Omissions(Talents);
}

/// <summary>Pure, on-demand coverage projection shared by presentation and exported reports; never changes calculations.</summary>
public static class EffectCoverage
{
    public const string ComparisonNote = "Comparisons use fixed assumptions, not measured combat uptime. A zero change can mean unmet conditions, utility, or missing mechanics. Listed channels do not establish complete talent support.";
    public const string NoModel = "No modeled effect found in pack data; a zero change does not evaluate this talent's described mechanics.";

    public static string ComparisonDisclosure(IEnumerable<EffectCoverageReport> reports)
    {
        var talents = reports.SelectMany(report => report.Talents).ToArray();
        // Static comparisons use every condition as chosen, including ones a talent-trigger simulation would drive.
        var assumed = talents.Where(talent => talent.Channels.Any(channel => channel.Kind is AssumptionConditions or DrivenConditions))
            .Select(talent => talent.Name).Distinct(StringComparer.Ordinal).ToArray();
        return ComparisonNote + Omissions(talents)
            + (assumed.Length == 0 ? "" : " Depends on chosen assumptions, a scenario rather than measured uptime (talent-trigger simulations drive some): " + string.Join(", ", assumed) + ".");
    }

    /// <summary>Talents with no modeled channel (unless the source audit calls them utility) and those the audit marks as
    /// leaving something out.</summary>
    internal static string Omissions(IEnumerable<TalentEffectCoverage> talents)
    {
        var rows = talents.ToArray();
        string Names(Func<TalentEffectCoverage, bool> where) => string.Join(", ", rows.Where(where).Select(talent => talent.Name).Distinct(StringComparer.Ordinal));
        var missing = Names(talent => !talent.Modeled && talent.AuditStatus != "utility");
        var parts = new (string Label, string Status)[] { ("partial", "partial"), ("not modeled", "unmodeled"), ("unknown", "unknown") }
            .Select(part => (part.Label, Names: Names(talent => talent.AuditStatus == part.Status))).Where(part => part.Names.Length > 0)
            .Select(part => $"{part.Label}: {part.Names}").ToArray();
        return (missing.Length == 0 ? "" : " No modeled pack channel: " + missing + ".")
            + (parts.Length == 0 ? "" : " Source audit, " + string.Join("; ", parts) + ".");
    }

    /// <summary>A talent's own damage over time (pack <c>simulation.talentDamage</c>, Toxic Delivery).</summary>
    public const string TalentDamage = "talent-damage";
    public const string TalentBlast = "talent-blast";
    public const string TalentExplosion = "talent-explosion";
    public const string TalentSpread = "talent-spread";
    public const string TalentRedirect = "talent-redirect";
    public const string TalentShare = "talent-share";
    public const string TalentTrap = "talent-trap";
    public const string TalentPassOn = "talent-pass-on";
    public const string TalentHeadshotCycle = "talent-headshot-cycle";
    public const string TalentStatusCycle = "talent-status-cycle";
    public const string TalentDamageDelay = "talent-damage-delay";
    public const string TalentShieldImmunity = "talent-shield-immunity";
    public const string TalentSelfStatus = "talent-self-status";
    public const string TalentNextHitBonus = "talent-next-hit-bonus";

    /// <summary>The producer's source audit of the talent's mechanic (pack <c>coverage</c>, R35).</summary>
    public const string SourceAudit = "source-audit";

    /// <summary>Channel kinds for a talent's stat modifiers, by what decides whether they apply.</summary>
    public const string StaticModifiers = "static-modifiers";
    public const string BuildConditionedModifiers = "build-conditioned-modifiers";
    public const string DrivenConditions = "driven-conditions";
    public const string AssumptionConditions = "assumption-conditions";
    public const string ExpectedValueModifiers = "expected-value-modifiers";

    public static EffectCoverageReport Describe(GamePack pack, BuildSnapshot build, ImmutableDictionary<string, string> context)
    {
        var loadout = LoadoutResolver.Resolve(pack, build);
        var assumptions = ResolveAssumptions.Resolve(pack, context);
        var inputs = assumptions.Effective.SetItems(assumptions.Numeric.Select(pair =>
            KeyValuePair.Create(pair.Key, pair.Value.ToString("R", CultureInfo.InvariantCulture))));
        var talents = PackIndex.Of(pack).Talents;
        var copies = TalentCopySelection.Sources(pack, build, loadout, assumptions.Effective);
        var rows = ImmutableArray.CreateBuilder<TalentEffectCoverage>();
        foreach (var entry in loadout.Equipped)
        {
            foreach (var slot in entry.Item.TalentSlots)
            {
                var id = build.TalentSelections.GetValueOrDefault(entry.SlotId)?.GetValueOrDefault(slot.ID) ?? "";
                if (!slot.Choices.Contains(id) || !talents.TryGetValue(id, out var talent)) { continue; }
                rows.Add(DescribeTalent(pack, talent, entry.SlotId, entry.EffectsActive(assumptions.Effective), copies, inputs));
            }
        }
        // Some set talents (e.g. Dead Man's Hand) are inherent and have no selectable item talent slot.
        var equipped = loadout.Equipped.Select(entry => entry.Item.ID).ToHashSet(StringComparer.Ordinal);
        var representedSets = pack.Sets.Where(set => set.Items.Any(equipped.Contains)).Select(set => set.ID).ToHashSet(StringComparer.Ordinal);
        var selected = rows.Select(row => row.Talent).ToHashSet(StringComparer.Ordinal);
        var unselected = pack.Talents.Where(talent => !selected.Contains(talent.ID) && talent.ModeledBySets.Any(representedSets.Contains)).ToArray();
        // A set talent with a fight rule is only live once its set's top bonus applies; the rest are set-bonus models with any piece.
        var fullSetTalents = unselected.Any(talent => SetBonusSelection.RunsAtTopBonus(pack, talent))
            ? SetBonusSelection.FullSetTalents(pack, SetBonusSelection.Resolve(pack, equipped, selected).ActiveSets).ToHashSet(StringComparer.Ordinal) : [];
        foreach (var talent in unselected)
        { rows.Add(DescribeTalent(pack, talent, "", !SetBonusSelection.RunsAtTopBonus(pack, talent) || fullSetTalents.Contains(talent.ID), copies, inputs)); }
        // Fights set the fight context; it's no input (ADR 0023).
        return new(rows.ToImmutable(), inputs.Remove(GamePack.FightContextSelector)) { Party = PartyEffectSelection.Select(pack, build) };
    }

    private static TalentEffectCoverage DescribeTalent(GamePack pack, TalentDefinition talent, string slot, bool active,
        ImmutableArray<SelectedTalentCopy> copies, ImmutableDictionary<string, string> inputs)
    {
        var channels = ImmutableArray.CreateBuilder<EffectChannel>();
        if (talent.Coverage is { } audit) { channels.Add(new(SourceAudit, [audit.Status], AuditNote(audit))); }
        channels.AddRange(DescribeModifiers(pack, talent, inputs));
        if (!talent.ModeledBySets.IsEmpty)
        {
            channels.Add(new("set-bonuses", talent.ModeledBySets, SetBonusSelection.RunsAtTopBonus(pack, talent)
            ? "Set-bonus model; equipment thresholds and selected assumptions apply. A fight runs this talent's rules once the set's top bonus applies."
            : "Static set-bonus model; equipment thresholds and selected assumptions apply. Card, cooldown and event behavior is not established by a set link."));
        }
        if (talent.SetPieceCredit != 0)
        { channels.Add(new("set-piece-credit", [talent.ID], $"Adds {talent.SetPieceCredit} set-piece credit to other equipped sets; stats change only when a bonus threshold changes.")); }
        if (talent.CopiesTalent is { } rule)
        {
            var selected = copies.Where(copy => copy.CopierSlot == slot && copy.Copier.ID == talent.ID).ToArray();
            var names = selected.Length == 0 ? "No eligible source talent is selected in this configuration."
                : "Eligible source: " + string.Join(", ", selected.Select(copy => copy.Talent.Name)) + ".";
            channels.Add(new("talent-copy", [.. selected.Select(copy => copy.Talent.ID)],
                $"Copies ordinary stat effects from {pack.Slots.FirstOrDefault(definition => definition.ID == rule.From)?.Name ?? rule.From} to {pack.Slots.FirstOrDefault(definition => definition.ID == rule.To)?.Name ?? rule.To}, subject to weapon/category exclusions. {names} Copied combat-trigger ownership is not modeled."));
        }
        if (!talent.AllyEffects.IsEmpty)
        { channels.Add(new("party-projection", [.. talent.AllyEffects.Select(effect => effect.ID)], "Party projection uses giver snapshots for other recipients; automatic triggers, recipient cooldowns and self-effects are not established by this projection.")); }
        var triggers = pack.Simulation.Triggers.Where(trigger => trigger.Talent == talent.ID).Select(trigger => trigger.Key).Distinct(StringComparer.Ordinal).ToImmutableArray();
        if (!triggers.IsEmpty)
        { channels.Add(new("authored-combat-rules", triggers, "Pack combat rules exist; simulation mode and handler restrictions still apply. Static comparisons do not run these events.")); }
        // A talent's own damage over time (Toxic Delivery) runs only in driven simulations.
        var damage = pack.Simulation.TalentDamage.Where(rule => rule.Talent == talent.ID).Select(rule => rule.Total).ToImmutableArray();
        if (!damage.IsEmpty)
        { channels.Add(new(TalentDamage, damage, "Pack talent damage over time exists; driven simulations tick it on the current target. Static comparisons don't include it.")); }
        // A blast on other enemies (ADR 0013) runs only in driven simulations with several enemies and a spacing.
        var blast = pack.Simulation.Blasts.Where(rule => rule.Talent == talent.ID)
            .SelectMany(rule => new[] { rule.Amount, rule.AmountFromVictim ? "amountFromVictim" : "", rule.Status, rule.Mark }.Where(value => value.Length > 0)).ToImmutableArray();
        if (!blast.IsEmpty)
        { channels.Add(new(TalentBlast, blast, "Pack blast on other enemies exists; driven simulations with several enemies and an enemy spacing apply it. Static comparisons don't include it.")); }
        // An explosion from a thrown skill (ADR 0067, Explosive Delivery), in driven fights with skills.
        var explosion = pack.Simulation.SkillExplosions.Where(rule => rule.Talent == talent.ID).Select(rule => rule.Amount).ToImmutableArray();
        if (!explosion.IsEmpty)
        { channels.Add(new(TalentExplosion, explosion, "Pack explosion from thrown skills exists; driven simulations with skills apply it. Static comparisons don't include it.")); }
        // A trap on the enemies the player tagged (ADR 0013, The Trap), in fights with several enemies.
        if (pack.Simulation.Traps.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentTrap, [talent.ID], "Pack trap on tagged enemies exists; driven simulations with several enemies apply it. Static comparisons don't include it.")); }
        // A share of each weapon hit moved to another enemy (ADR 0013, Bewildered), in the same fights.
        if (pack.Simulation.Redirects.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentRedirect, [talent.ID], "Pack redirect of weapon damage to another enemy exists; driven simulations with several enemies and an enemy spacing apply it. Static comparisons don't include it.")); }
        // A share of a critical pellet's damage to other marked enemies (ADR 0042), in fights with several enemies.
        if (pack.Simulation.Shares.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentShare, [talent.ID], "Pack share of critical damage to other marked enemies exists; driven simulations with several enemies apply it. Static comparisons don't include it.")); }
        // A status spread to other enemies (ADR 0013), in the same fights.
        if (pack.Simulation.Spreads.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentSpread, [talent.ID], "Pack status spread to other enemies exists; driven simulations with several enemies and an enemy spacing apply it. Static comparisons don't include it.")); }
        // A debuff passing on at a death (ADR 0013), in the same fights.
        if (pack.Simulation.PassOns.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentPassOn, [talent.ID], "Pack pass-on at a death exists (a debuff's stacks or a status); driven simulations with several enemies and an enemy spacing apply it. Static comparisons don't include it.")); }
        // A consecutive-headshot cycle (ADR 0021, Headache), in driven fights.
        if (pack.Simulation.HeadshotCycles.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentHeadshotCycle, [talent.ID], "Pack consecutive-headshot cycle exists; driven simulations count the weapon's headshots and apply its next-headshot bonus, repair and refill. Static comparisons don't include it.")); }
        // A cycle of statuses on each enemy (ADR 0079, Septic Shock), in driven fights.
        if (pack.Simulation.StatusCycles.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentStatusCycle, [talent.ID], "Pack cycle of statuses on each enemy exists; driven simulations count the weapon's shots landing on it, put the statuses on and multiply the damage it takes. Static comparisons don't include it.")); }
        // Damage taken held back after a headshot kill (ADR 0079, Tenacity), in driven fights under enemy fire.
        if (pack.Simulation.DamageDelays.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentDamageDelay, [talent.ID], "Pack delay of part of the damage taken exists; driven simulations with enemy fire hold it back after a headshot kill, take off what kills remove, and land the rest. Static comparisons don't include it.")); }
        // A raised shield taking no damage for a time (Vanguard), in driven fights with a shield.
        if (pack.Simulation.ShieldImmunities.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentShieldImmunity, [talent.ID], "Pack time without damage to a raised shield exists; driven simulations with a shield give it as the shield is raised. Static comparisons don't include it.")); }
        // A status it puts on the player (ADR 0080, Payment in Kind), in driven fights under enemy fire.
        if (pack.Simulation.SelfStatuses.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentSelfStatus, [talent.ID], "Pack status on yourself after a reload exists; driven simulations with enemy fire put it on you for its stacks. Static comparisons don't include it.")); }
        // A bonus on the hit after a headshot kill (ADR 0023, Headhunter), in driven fights.
        if (pack.Simulation.NextHitBonuses.Any(rule => rule.Talent == talent.ID))
        { channels.Add(new(TalentNextHitBonus, [talent.ID], "Pack next-hit bonus exists; driven simulations add a share of a headshot kill's damage to the next landed hit. Static comparisons use the talent's own estimate.")); }
        return new(slot, talent.ID, talent.Name, active, channels.ToImmutable());
    }

    /// <summary>
    /// Splits a talent's stat modifiers by what decides whether they apply: nothing (static), the build (a when
    /// condition without assumption reads), keys the talent's own combat rules drive, or assumptions nothing simulates.
    /// Assumption reads are the modifier's required context and the context values its condition and formula read.
    /// </summary>
    private static IEnumerable<EffectChannel> DescribeModifiers(GamePack pack, TalentDefinition talent, ImmutableDictionary<string, string> inputs)
    {
        if (talent.Modifiers.IsEmpty) { yield break; }
        // A set talent's rule drives its key for the talents reading it (Veer Override reads Apex Engine's stacks).
        var rules = pack.Simulation.Triggers.Where(rule => rule.Talent == talent.ID || PackIndex.Of(pack).RuledSetTalents.Any(ruled => ruled.ID == rule.Talent)).ToArray();
        var driven = rules.SelectMany(rule => new[] { rule.Key, rule.Bank }).Where(key => key.Length > 0).ToHashSet(StringComparer.Ordinal);
        // A headshot cycle drives its key as a rule does (ADR 0021).
        driven.UnionWith(pack.Simulation.HeadshotCycles.Where(rule => rule.Talent == talent.ID || PackIndex.Of(pack).RuledSetTalents.Any(ruled => ruled.ID == rule.Talent))
            .Select(rule => rule.Key));
        // So does a status cycle (ADR 0079).
        driven.UnionWith(pack.Simulation.StatusCycles.Where(rule => rule.Talent == talent.ID).Select(rule => rule.Key));
        var required = new Dictionary<string, string>(StringComparer.Ordinal);
        var read = new HashSet<string>(StringComparer.Ordinal);
        var unconditional = 0;
        var buildConditioned = 0;
        var expected = 0;
        var fightContext = GamePack.GateValue(inputs, GamePack.FightContextSelector);
        foreach (var modifier in talent.Modifiers)
        {
            // A modifier the fight context sets aside here (a static value in a driven fight, ADR 0023) isn't part of this result; the
            // context isn't an assumption either, since fights set it.
            if (modifier.RequiresContext?.TryGetValue(GamePack.FightContextSelector, out var wanted) == true && wanted != fightContext) { continue; }
            var gates = modifier.RequiresContext?.Remove(GamePack.FightContextSelector) ?? ImmutableDictionary<string, string>.Empty;
            // The pack's practical_* stats are per-shot rates (hits, headshots, kills); formulas over them average events.
            if (Identifiers(modifier.When).Union(modifier.Value.Formula is { } source ? Identifiers(source) : []).Any(id => id.StartsWith("practical_", StringComparison.Ordinal)))
            { expected++; }
            var reads = Reads(modifier.When).Union(modifier.Value.Formula is { } formula ? Reads(formula) : []).ToHashSet(StringComparer.Ordinal);
            foreach (var (key, value) in gates) { required[key] = value; }
            read.UnionWith(reads);
            if (gates.Count == 0 && reads.Count == 0)
            {
                if (modifier.When.Length == 0) { unconditional++; } else { buildConditioned++; }
            }
        }
        if (unconditional > 0)
        { yield return new(StaticModifiers, [talent.ID], "Static stat modifiers apply whenever the talent is active."); }
        if (buildConditioned > 0)
        { yield return new(BuildConditionedModifiers, [talent.ID], "Some stat modifiers apply only while their build condition holds (equipped items, sets or tags)."); }
        if (expected > 0)
        { yield return new(ExpectedValueModifiers, [talent.ID], "Some stat modifiers average an event-driven effect over practical hit, headshot or kill rates: an expected value, not event timing."); }
        var keys = required.Keys.Union(read).Order(StringComparer.Ordinal).ToArray();
        // A count needs several enemies at once, so elsewhere its key stays the assumption.
        var counted = rules.Where(rule => rule.Kind == "count" && !rules.Any(other => other.Kind != "count" && other.Key == rule.Key)).Select(rule => rule.Key).ToHashSet(StringComparer.Ordinal);
        var countedKeys = keys.Where(counted.Contains).ToImmutableArray();
        // A bonus armor reading needs the player's pools, so only fights under enemy fire read it (ADR 0021).
        var pooled = rules.Where(rule => rule.Kind == "bonus_armor" && !rules.Any(other => other.Kind != "bonus_armor" && other.Key == rule.Key)).Select(rule => rule.Key).ToHashSet(StringComparer.Ordinal);
        var pooledKeys = keys.Where(pooled.Contains).ToImmutableArray();
        var drivenKeys = keys.Where(key => driven.Contains(key) && !counted.Contains(key) && !pooled.Contains(key)).ToImmutableArray();
        var assumedKeys = keys.Where(key => !driven.Contains(key)).ToImmutableArray();
        if (!drivenKeys.IsEmpty)
        {
            yield return new(DrivenConditions, drivenKeys,
                $"Conditional on {State(drivenKeys)}, which this talent's combat rules drive in talent-trigger simulations; static comparisons use the assumption as chosen, not proc uptime.");
        }
        if (!pooledKeys.IsEmpty)
        {
            yield return new(DrivenConditions, pooledKeys,
                $"Conditional on {State(pooledKeys)}, which this talent's combat rules read from the player's bonus armor in fights under enemy fire; any other fight and static comparisons use the assumption as chosen.");
        }
        if (!countedKeys.IsEmpty)
        {
            yield return new(DrivenConditions, countedKeys,
                $"Conditional on {State(countedKeys)}, which this talent's combat rules count in fights with several enemies at once; any other fight and static comparisons use the assumption as chosen.");
        }
        if (!assumedKeys.IsEmpty)
        {
            yield return new(AssumptionConditions, assumedKeys,
                $"Conditional on {State(assumedKeys)}, an assumption no combat rule of this talent drives; results hold only as far as that assumption is realistic.");
        }

        string State(IEnumerable<string> names) => string.Join(", ", names.Select(key =>
        {
            var name = pack.Selectors.FirstOrDefault(input => input.ID == key)?.Name ?? pack.NumericContextInputs.FirstOrDefault(input => input.ID == key)?.Name ?? key;
            var now = inputs.GetValueOrDefault(key) is { Length: > 0 } value ? value : "unset";
            return required.TryGetValue(key, out var needed) ? $"{name} (needs {needed}, now {now})" : $"{name} (now {now})";
        }));
    }

    private static string AuditNote(TalentCoverage audit)
    {
        var omits = audit.Omits.IsDefaultOrEmpty ? "" : " Leaves out: " + string.Join("; ", audit.Omits) + ".";
        var verdict = audit.Status switch
        {
            "complete" => "the pack models the whole PvE mechanic.",
            "partial" => "the pack models part of the mechanic.",
            "utility" => "a utility effect with nothing to model for damage, armor or skills.",
            "unmodeled" => "the pack does not model the mechanic.",
            _ => "the source can't settle how much the pack models."
        };
        var settle = audit.SettleBy.Length == 0 ? "" : $" Settled by: {audit.SettleBy}.";
        return $"Source audit: {verdict}{omits}{settle} Evidence: {audit.Evidence}.";
    }

    // Coverage runs for every compared candidate, so each distinct pack expression is parsed once.
    private static readonly ConcurrentDictionary<string, Expression?> Parsed = new(StringComparer.Ordinal);
    private const string UnreadableCondition = "an unreadable condition";

    private static Expression? Parse(string expression) => expression.Length == 0 ? null : Parsed.GetOrAdd(expression, static source =>
    {
        try { return ExpressionParser.Parse(source); }
        catch (ExpressionException) { return null; }
    });

    /// <summary>The context keys a modifier reads: its gates', its condition's and its formula's.</summary>
    public static ImmutableHashSet<string> ContextReads(StatModifier modifier)
    {
        ArgumentNullException.ThrowIfNull(modifier);
        return Reads(modifier.When).Union(modifier.Value.Formula is { } formula ? Reads(formula) : []).Union(modifier.RequiresContext?.Keys ?? []);
    }

    // Loaded packs are validated; an unparsable expression is still reported conservatively as an assumption read.
    private static ImmutableHashSet<string> Reads(string expression) =>
        expression.Length == 0 ? [] : Parse(expression)?.ContextReads ?? [UnreadableCondition];

    private static ImmutableHashSet<string> Identifiers(string expression) => Parse(expression)?.Identifiers ?? [];
}
