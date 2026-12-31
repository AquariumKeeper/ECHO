using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// What clearing stacks or a rule's firing grants at <paramref name="Time"/>: <paramref name="Kind"/> is the pack's grant kind, with
/// <paramref name="Share"/> its amount and <paramref name="Duration"/> its time, for example "temporary_armor" (a share of max armor
/// for that long) or "skill_cooldown" (a share of each cooldown). A cooldown grant with a <paramref name="HoldDelay"/> is held while
/// no cooldown runs, and lands that long after one starts (Skilled).
/// </summary>
public sealed record TriggerGrant(string Kind, double Share, double Duration, double Time, double HoldDelay = 0)
{
    /// <summary>For a <c>rounds</c> grant (ADR 0043), the rule's key, whose rounds the fight adds to the weapon in hand.</summary>
    public string Key { get; init; } = "";
    /// <summary>For a <c>rounds</c> grant, the rule's cap in full magazines (0: none).</summary>
    public long MaxMagazines { get; init; }
    /// <summary>For a <c>rounds</c> grant (ADR 0069), the rounds fewer than a full magazine it adds.</summary>
    public long LessRounds { get; init; }
    /// <summary>For a <c>rounds</c> grant (ADR 0069), whether it waits for the next completed reload unless the magazine is empty.</summary>
    public bool AtReloadEnd { get; init; }
    /// <summary>For a <c>rounds</c> grant (ADR 0072), how many rounds it adds in place of a magazine; 0 for the magazine.</summary>
    public long Rounds { get; init; }
    /// <summary>For a <c>rounds</c> grant (ADR 0072), the weapon slot whose weapon gets them; empty for the weapon in hand.</summary>
    public string Slot { get; init; } = "";
    /// <summary>For a cooldown grant naming one skill (ADR 0053), that skill; empty for every skill's.</summary>
    public string Skill { get; init; } = "";
    /// <summary>The talent whose rule made the grant, so a hold can follow its weapon (ADR 0053).</summary>
    public string Talent { get; init; } = "";
}

/// <summary>What made a <c>skill_kill</c> or <c>skill_hit</c>: the skill, and whether by a tick of its own burn, bleed or poison.</summary>
internal readonly record struct BySkill(string Skill, bool ByTick);

/// <summary>Integrated true/nonzero seconds and, for stack keys, the integral of the live stack count.</summary>
public sealed record TimedTriggerDuration(double Seconds, double? StackSeconds);

/// <summary>
/// Which driven keys were active, and which stack keys were at their cap, at one time: what a gated status rule reads.
/// </summary>
public sealed class TriggerGates
{
    private readonly ImmutableHashSet<string> active;
    private readonly ImmutableHashSet<string> full;

    internal TriggerGates(ImmutableHashSet<string> active, ImmutableHashSet<string> full)
    {
        this.active = active;
        this.full = full;
    }

    public bool Open(string key, bool whileFull) => whileFull ? full.Contains(key) : active.Contains(key);
}

/// <summary>What rules cleared by target_death hold on one enemy while the player is on another.</summary>
public sealed class EnemyMarks
{
    internal Dictionary<int, double> Deadlines { get; } = [];
    // When each buff's run now on this enemy started (ADR 0046), for the share of a stretch it covers.
    internal Dictionary<int, double> Since { get; } = [];
    internal Dictionary<string, List<double>> Stacks { get; } = new(StringComparer.Ordinal);
}

/// <summary>Timed boolean trigger and stack state. The caller supplies rules selected for the current equipped talent ownership.</summary>
public sealed class TimedBuffState
{
    private readonly ImmutableArray<SimTriggerDefinition> rules;
    // Each rule's stack cap: its max, a gear talent's higher one (maxWith), or a share of its weapon's magazine (maxMagazine).
    private readonly long[] caps;
    // Whether any rule reads another key's state (whileKey), so each event takes a snapshot first.
    private readonly bool gated;
    private readonly Dictionary<string, List<int>> booleanOwners = new(StringComparer.Ordinal);
    private readonly double[] deadlines;
    // When a buff's window opens: -Infinity once gained; the lockout's end for a gain scheduled there (gainAtLockoutEnd, ADR 0019).
    // A buff is on from its start to its deadline.
    private readonly double[] starts;
    // The rules with a gain at their lockout's end, and the talents of the weapon in hand (null: all), as the last Prime gave them.
    private readonly int[] unlockGains;
    private IReadOnlySet<string>? heldNow;
    private readonly double[] lastTriggered;
    // When each buff's run started, from off: the held enemy's, for one held on each enemy (ADR 0046).
    private readonly double[] onSince;
    // When each forcing stacks rule was last spent by its consumeOn: a forced shot's own hit spends it, and that shot's headshot_kill
    // doesn't arm it again, as the source's kill path only disarms a talent it finds armed (Determined, R135). A shot's events share
    // its time and no two shots do, so the time names the shot. Null without such a rule, so other fights copy nothing per event.
    private readonly double[]? spentForcing;
    // A cooldown per weapon type (everyPerType, ADR 0019): each rule's last firing for each type of the event's weapon.
    private readonly Dictionary<(int Rule, string Type), double> lastByType = [];
    // The rules sharing each grouped rule's cooldown, itself included, one array per group (everyGroup); null for the rest.
    private readonly int[]?[] cooldownGroups;
    // A cancelled buff can't be gained again before this time.
    private readonly double[] lockedUntil;
    // ADR 0062: until when each stacks rule gains nothing after a buff clearing it was spent, and each clearing buff's stacks rule.
    private readonly double[] pausedUntil;
    private readonly Dictionary<int, int> clearing = [];
    // Each pooled rule's banked stacks (its bank key), replaced whenever the pool reaches its cap.
    private readonly Dictionary<string, long> banks = new(StringComparer.Ordinal);
    // Grants from cleared stacks, waiting for the caller to apply them.
    private readonly List<TriggerGrant> grants = [];
    private readonly long[] counted;
    // ADR 0080: for each counted rule whose count loses with time, the loss's ticks taken so far, and until when it's paused.
    private readonly long[] lossTicks;
    private readonly double[] lossPaused;
    // When each counted rule last counted an event; a count with countWindow clears once that long has passed.
    private readonly double[] lastCounted;
    // When each holstered-gain rule last accrued while its weapons were away; NaN while one is in hand.
    private readonly double[] holsteredSince;
    // The primed rules (ADR 0019), which Prime alone moves: a deadline of +Infinity while the weapon is in hand, its readiness time while away.
    private readonly int[] primed;
    // The buff that spends each stacks key (ADR 0040), by the key.
    private readonly Dictionary<string, int> spenders = new(StringComparer.Ordinal);
    // ADR 0062: each buff waiting for full stacks, and the index of the stacks rule it spends.
    private readonly Dictionary<int, int> fullSpent = [];
    // The buffs refilling as their time runs out (ADR 0040), and the deadline each last did at.
    private readonly int[] ending;
    private readonly int[] limits;
    // ADR 0061: the limited buffs whose anyKey is on while any enemy holds them, and those ending everywhere when their count gate shuts.
    private readonly int[] anyRules;
    private readonly int[] shutRules;
    // Each limited buff's holders, the first to gain it first.
    private readonly Dictionary<int, List<EnemyMarks>> holders = [];
    private readonly double[] endsTaken;
    // Each firing rule's stretch (ADR 0038): its first and latest shots, and the gains it has had. Null without such a rule.
    private readonly Stretch[]? firing;
    private readonly long[][] alsoCounted;
    private readonly Dictionary<string, List<double>> stacks = new(StringComparer.Ordinal);
    // ADR 0052: where each losing key's loss ticks run from, for a rule whose clock starts as its stacks rise from 0.
    private readonly Dictionary<string, double> lossOrigins = new(StringComparer.Ordinal);
    // ADR 0043: each rounds key and since when it's been on (NaN while off). The fight counts the rounds and says when the weapon in hand has some.
    private readonly Dictionary<string, double> roundsSince = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> pools = new(StringComparer.Ordinal);
    // Every event some rule gains, resets or consumes on; any other event changes nothing.
    private readonly HashSet<string> events = new(StringComparer.Ordinal);
    private readonly HashSet<string> statEvents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> activeSeconds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> stackSeconds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> measuredAt = new(StringComparer.Ordinal);
    private double clock;
    // The latest time read since the last event, so NextExpiry skips deadlines a read already passed.
    private double observed;
    // Buffs and stacks cleared by target_death mean one enemy (ADR 0011): Doctor Home's mark, Afterburn's and Shakedown's stacks. They go with it.
    // A ready or lockout rule's deadline is the player's cooldown, so it stays.
    private readonly ImmutableArray<int> onEnemy;
    private EnemyMarks held = new();

    /// <param name="magazines">Each weapon talent's magazine size, for maxMagazine caps. Without it those caps are the rule's
    /// max, which only suits a read before any event.</param>
    /// <param name="durations">Stat values at the fight's start, for durationStat and grantAmountStat. Without them such a rule
    /// has no expiry or no amount, which likewise only suits a read before any event.</param>
    /// <summary>The fight's chance stream, a draw in [0, 1) each call, for rules with a <see cref="SimTriggerDefinition.Chance"/>.</summary>
    internal Func<double>? Roll { get; set; }

    /// <param name="gearTalents">The build's gear talents as the fight starts, which raise a maxWith cap. Without them every cap is
    /// the rule's max, which only suits a read before any event.</param>
    public TimedBuffState(IEnumerable<SimTriggerDefinition> rules, IReadOnlyDictionary<string, double>? magazines = null,
        IReadOnlyDictionary<string, double>? durations = null, IReadOnlySet<string>? gearTalents = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        this.rules = [.. rules.Select(rule => rule.DurationStat.Length == 0 || durations is null ? rule : rule with { Duration = StatDuration(rule, durations), DurationStat = "" })
            .Select(rule => rule.GrantAmountStat.Length == 0 || durations is null ? rule : rule with { GrantAmount = StatGrant(rule, durations), GrantAmountStat = "" })
            .Select(rule => rule.EveryStat.Length == 0 || durations is null ? rule : rule with { Every = StatEvery(rule, durations), EveryStat = "" })];
        gated = this.rules.Any(rule => rule.WhileKey.Length > 0 || rule.WhileOff.Length > 0);
        statusLengthFactors = [.. this.rules.Select(rule => rule.DurationBonusStat.Length == 0 ? 1 : durations is null ? double.NaN : StatusLengthFactor(rule, durations))];
        onEnemy = [.. Enumerable.Range(0, this.rules.Length).Where(index => (this.rules[index].ConsumeOn == "target_death" || this.rules[index].ResetOn == "target_death") && this.rules[index].Kind is "buff" or "stacks")];
        caps = new long[this.rules.Length];
        deadlines = new double[this.rules.Length];
        starts = Enumerable.Repeat(double.NegativeInfinity, this.rules.Length).ToArray();
        unlockGains = [.. Enumerable.Range(0, this.rules.Length).Where(index => this.rules[index].GainAtLockoutEnd)];
        lastTriggered = Enumerable.Repeat(double.NegativeInfinity, this.rules.Length).ToArray();
        onSince = new double[this.rules.Length];
        spentForcing = this.rules.Any(rule => rule.Kind == "stacks" && rule.ForceHeadshot && rule.ConsumeOn.Length > 0)
            ? Enumerable.Repeat(double.NegativeInfinity, this.rules.Length).ToArray() : null;
        var groups = this.rules.Select((rule, index) => (rule, index)).Where(pair => pair.rule.EveryGroup.Length > 0)
            .GroupBy(pair => pair.rule.EveryGroup, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Select(pair => pair.index).ToArray(), StringComparer.Ordinal);
        // One cooldown: every member has the same, gained not spent. A fight holds only the build's rules, so a group here may have one
        // member (one of Future Perfect's two talents, R73); the pack's validator catches a misspelling across the whole pack.
        if (groups.Values.Any(members => members.Any(member => this.rules[member].Every != this.rules[members[0]].Every || this.rules[member].CooldownFromEnd)))
        { throw new SimulationException("trigger-unsupported", "An everyGroup's rules need one every, none running from its end"); }
        cooldownGroups = [.. this.rules.Select(rule => rule.EveryGroup.Length == 0 ? null : groups[rule.EveryGroup])];
        lockedUntil = new double[this.rules.Length];
        pausedUntil = Enumerable.Repeat(double.NegativeInfinity, this.rules.Length).ToArray();
        counted = new long[this.rules.Length];
        lossTicks = new long[this.rules.Length];
        lossPaused = new double[this.rules.Length];
        lastCounted = Enumerable.Repeat(double.NegativeInfinity, this.rules.Length).ToArray();
        holsteredSince = Enumerable.Repeat(double.NaN, this.rules.Length).ToArray();
        primed = [.. Enumerable.Range(0, this.rules.Length).Where(index => this.rules[index].PrimeHolstered > 0)];
        firing = this.rules.Any(rule => rule.FiringEvery > 0) ? Enumerable.Repeat(new Stretch(double.NegativeInfinity, double.NegativeInfinity, 0, 0), this.rules.Length).ToArray() : null;
        alsoCounted = this.rules.Select(rule => new long[rule.Also.Length]).ToArray();
        for (var index = 0; index < this.rules.Length; index++)
        {
            var rule = this.rules[index];
            var isStack = rule.Kind == "stacks";
            var isBuff = rule.Kind == "buff";
            var isRounds = rule.Kind == "rounds";
            var rest = rule with
            {
                Talent = "",
                Key = "",
                On = "",
                Kind = "",
                Duration = 0,
                Also = [],
                Phases = [],
                Max = isStack ? 0 : rule.Max,
                Gain = isStack ? 0 : rule.Gain,
                Refresh = isStack ? false : rule.Refresh,
                FromFirstGain = isStack ? false : rule.FromFirstGain,
                ResetOn = "",
                AlsoResetOn = "",
                ConsumeOn = "",
                Every = 0,
                EveryGroup = "",
                CooldownFromEnd = rule.Kind == "buff" ? false : rule.CooldownFromEnd,
                Count = 0,
                Refill = false,
                // A skill_out buff's refill on swaps (ADR 0033) is the fight's to apply.
                RefillOnSwap = false,
                SpendsStacks = isBuff ? "" : rule.SpendsStacks,
                SpendsFull = isBuff ? false : rule.SpendsFull,
                PerPellet = isStack && rule.PerPelletFits ? false : rule.PerPellet,
                AnyEnemy = (isBuff || isStack) && rule.AnyEnemyFits ? false : rule.AnyEnemy,
                PerEnemyWithin = isStack && rule.PerEnemyWithinFits ? 0 : rule.PerEnemyWithin,
                ClearsOnConsume = isBuff ? "" : rule.ClearsOnConsume,
                ClearPause = isBuff ? 0 : rule.ClearPause,
                // ADR 0064: stacks that start at their cap, and an event spending one of them.
                StartFull = rule.StartFullFits ? false : rule.StartFull,
                ConsumeOne = rule.ConsumeOneFits ? false : rule.ConsumeOne,
                RefillAtEnd = isBuff ? false : rule.RefillAtEnd,
                RefillBoth = false,
                // The fight decides what sharing copies means; here a shared rule is an ordinary rule.
                ShareCopies = false,
                Decay = isStack ? 0 : rule.Decay,
                Purge = isStack ? false : rule.Purge,
                Pool = isStack ? "" : rule.Pool,
                PoolMax = isStack ? 0 : rule.PoolMax,
                WhileStatus = "",
                WhilePlayerStatus = rule.Kind is "buff" or "stacks" && rule.On.Length > 0 ? "" : rule.WhilePlayerStatus,
                AnyStatusExcept = [],
                CancelOn = isBuff ? "" : rule.CancelOn,
                LockoutAlways = isBuff ? false : rule.LockoutAlways,
                GainAtLockoutEnd = isBuff ? false : rule.GainAtLockoutEnd,
                RefreshOn = isBuff || isStack ? "" : rule.RefreshOn,
                CancelFor = isBuff ? 0 : rule.CancelFor,
                // ADR 0077: an event cutting the cooldown.
                CutOn = isBuff ? "" : rule.CutOn,
                CutGap = isBuff ? 0 : rule.CutGap,
                Bank = isStack && rule.Pool.Length > 0 ? "" : rule.Bank,
                ClearGrant = isStack ? "" : rule.ClearGrant,
                ClearAmount = isStack ? 0 : rule.ClearAmount,
                ClearDuration = isStack ? 0 : rule.ClearDuration,
                CountWindow = isStack || isBuff ? 0 : rule.CountWindow,
                CountLoss = isStack || isBuff ? null : rule.CountLoss,
                WeaponTags = [],
                WeaponTypes = [],
                DifferentTypes = false,
                EveryPerType = false,
                // A forced headshot is spent by the forcing shot's own event, so only ready rules on hit or shot take it.
                ForceHeadshot = rule.Kind == "ready" && rule.On is "hit" or "shot" || isStack && rule.ConsumeOn is "hit" or "shot" ? false : rule.ForceHeadshot,
                ForceCritical = rule.ForceHeadshot ? false : rule.ForceCritical,
                ForceWholeShot = rule.ForceHeadshot ? false : rule.ForceWholeShot,
                GainWhileHolstered = isStack && !rule.WeaponTags.IsDefaultOrEmpty ? 0 : rule.GainWhileHolstered,
                // A primed rule's readiness comes from Prime alone: nothing else may move its deadline or act when it fires.
                PrimeHolstered = rule.Kind == "ready" && rule.On.Length == 0 && rule.Also.IsDefaultOrEmpty && rule.Every == 0 && rule.Duration == 0 &&
                    rule.DurationStat.Length == 0 && rule.ResetOn.Length == 0 && rule.AlsoResetOn.Length == 0 && rule.ConsumeOn.Length == 0 && rule.CancelOn.Length == 0 &&
                    rule.Grant.Length == 0 && !rule.Refill && rule.Count == 0 && rule.WhileKey.Length == 0 && rule.WhileArmorBelow == 0 && !rule.HasStatGate ? 0 : rule.PrimeHolstered,
                // Only buff and ready rules grant on firing; stacks grant on clearing (clearGrant).
                Grant = rule.Kind is "buff" or "ready" ? "" : rule.Grant,
                GrantAmount = rule.Kind is "buff" or "ready" ? 0 : rule.GrantAmount,
                GrantDuration = rule.Kind is "buff" or "ready" ? 0 : rule.GrantDuration,
                GrantInstances = rule.Kind is "buff" or "ready" ? "" : rule.GrantInstances,
                GrantHoldDelay = rule.Kind is "buff" or "ready" ? 0 : rule.GrantHoldDelay,
                // A cooldown grant may name its skill (ADR 0053); the fight finds the skill's slots.
                GrantSkill = rule.Kind is "buff" or "ready" && rule.Grant is "skill_cooldown" or "skill_cooldown_seconds" ? "" : rule.GrantSkill,
                // Buff and ready rules may be gated by another key or the player's armor (Clutch), and take a stat's duration.
                WhileKey = rule.Kind is "buff" or "ready" or "rounds" || isStack && rule.GainWhileHolstered == 0 ? "" : rule.WhileKey,
                WhileValue = rule.WhileKey.Length > 0 && rule.On.Length > 0 && !rule.WhileFull && (rule.Kind is "buff" or "ready" || isStack && rule.GainWhileHolstered == 0) ? "" : rule.WhileValue,
                NoRenew = isBuff ? false : rule.NoRenew,
                LimitStat = rule.MarksEnemy ? "" : rule.LimitStat,
                LimitBlocks = rule.MarksEnemy && rule.LimitStat.Length > 0 ? false : rule.LimitBlocks,
                WhileFull = rule.Kind is "buff" or "ready" || isStack && rule.GainWhileHolstered == 0 ? false : rule.WhileFull,
                WhileArmorBelow = rule.Kind is "buff" or "ready" ? 0 : rule.WhileArmorBelow,
                WhileStatAtLeast = rule.Kind is "buff" or "ready" ? null : rule.WhileStatAtLeast,
                WhileStatBelow = rule.Kind is "buff" or "ready" ? null : rule.WhileStatBelow,
                DurationStat = (rule.Kind is "buff" or "ready" || isStack && rule.On.Length > 0 && rule.GainWhileHolstered == 0) && rule.Duration == 0 ? "" : rule.DurationStat,
                // ADR 0044: read as the fight starts; until then its cooldown is unset.
                EveryStat = rule.Kind is "buff" or "ready" && rule.On.Length > 0 && rule.Every == 0 && rule.EveryGroup.Length == 0 && !rule.EveryPerType && !rule.CooldownFromEnd ? "" : rule.EveryStat,
                WhileOtherSkillCooling = rule.Kind is "buff" or "ready" && rule.On == "skill_use" && rule.Also.IsDefaultOrEmpty ? false : rule.WhileOtherSkillCooling,
                NotSkills = rule.NotSkillsFits ? [] : rule.NotSkills,
                NotTicksOf = rule.NotTicksOfFits ? [] : rule.NotTicksOf,
                OnlySkills = rule.OnlySkillsFits ? [] : rule.OnlySkills,
                KitKind = rule.KitKindFits ? "" : rule.KitKind,
                // ADR 0052: a marked death's gain per skill, read from the fight through SkillsReached.
                GainPerSkill = isStack && rule.On == "target_death" && rule.WhileKey.Length > 0 && rule.WhileValue.Length == 0 ? [] : rule.GainPerSkill,
                ForSkillUsed = rule.ForSkillUsedFits ? false : rule.ForSkillUsed,
                // ADR 0046: read from the event's newly-on statuses, the roll's flag and the status's run.
                WhileNewlyOn = isBuff && rule.NewlyOnFits ? "" : rule.WhileNewlyOn,
                // ADR 0055: read from the event's applied statuses, whatever put them on.
                WhileAnyNewlyOn = isBuff && rule.AnyNewlyOnFits ? [] : rule.WhileAnyNewlyOn,
                DurationFromStatus = isBuff && rule.NewlyOnFits ? false : rule.DurationFromStatus,
                DurationBonusStat = isBuff && rule.NewlyOnFits ? "" : rule.DurationBonusStat,
                BlockedBy = isBuff && rule.NewlyOnFits ? "" : rule.BlockedBy,
                // A grant's stat is read as the fight starts; until then its amount is unset.
                GrantAmountStat = rule.Kind is "buff" or "ready" && rule.Grant is not ("" or "armor_kit_refund") && rule.GrantAmount == 0 ? "" : rule.GrantAmountStat,
                ActiveAfter = rule.Kind is "buff" or "ready" && rule.On.Length > 0 && double.IsFinite(rule.ActiveAfter) && rule.ActiveAfter is >= 0 and <= SimTriggerDefinition.MaximumActiveAfter ? 0 : rule.ActiveAfter,
                MaxMagazine = isStack ? 0 : rule.MaxMagazine,
                MaxWith = isStack ? null : rule.MaxWith,
                Loss = [],
                LossEvery = isStack ? 0 : rule.LossEvery,
                LossFromRise = isStack ? false : rule.LossFromRise,
                FiringEvery = isStack ? 0 : rule.FiringEvery,
                // A rounds rule's cap goes with its grant.
                MaxMagazines = rule.Kind == "rounds" ? 0 : rule.MaxMagazines,
                // ADR 0069: its gate shut while rounds are fired, and its grant's timing and size.
                WhileOff = isRounds ? "" : rule.WhileOff,
                AtReloadEnd = isRounds ? false : rule.AtReloadEnd,
                LessRounds = isRounds ? 0 : rule.LessRounds,
                // ADR 0072: its grant's size, slot and kinds.
                GrantRounds = isRounds ? 0 : rule.GrantRounds,
                ToSlot = isRounds ? "" : rule.ToSlot,
                OneOf = isRounds ? [] : rule.OneOf,
                // A buff or stacks rule on an event may need the enemy within a range (Close & Personal's kill within 7 m).
                // Up to 50 m, as a blast's or a spread's reach. Every gain of the rule, an also's included, reads the event's enemy.
                Within = rule.Kind is "buff" or "stacks" && rule.On.Length > 0 && double.IsFinite(rule.Within) && rule.Within is >= 0 and <= SimBlastDefinition.MaximumWithin ? 0 : rule.Within,
                // ADR 0059: or farther than a range (Precision Strike's kills beyond 20 m), never with within.
                Beyond = rule.Kind is "buff" or "stacks" && rule.On.Length > 0 && double.IsFinite(rule.Beyond) && rule.Beyond is >= 0 and <= SimBlastDefinition.MaximumWithin &&
                    (rule.Beyond == 0 || rule.Within == 0) ? 0 : rule.Beyond,
                // Without a distance the fight has dropped such a rule already (ADR 0039).
                AssumeWithoutDistance = rule.Kind is "buff" or "stacks" && rule.On.Length > 0 && (rule.Within > 0 || rule.Beyond > 0) ? false : rule.AssumeWithoutDistance,
                Chance = rule.Kind is "buff" or "ready" or "rounds" && rule.On.Length > 0 ? 1 : rule.Chance,
                // The fight has already dropped a rule whose requirements its context doesn't meet.
                RequiresContext = rule.Kind is "buff" or "ready" or "stacks" or "rounds" && rule.On.Length > 0 ? null : rule.RequiresContext,
                // ADR 0061: a limited buff held on each enemy may show on the player while any enemy holds it, and end everywhere as its count gate shuts.
                AnyKey = rule.MarksEnemy && rule.LimitStat.Length > 0 && rule.AnyKey != rule.Key ? "" : rule.AnyKey,
                EndsWithGate = rule.MarksEnemy && rule.LimitStat.Length > 0 && rule.On.Length > 0 && rule.WhileKey.Length > 0 && !rule.WhileFull ? false : rule.EndsWithGate
            };
            if (rule.Kind is not ("buff" or "stacks" or "ready" or "lockout" or "rounds") || rule.Key.Length == 0 || rule.Talent.Length == 0 || !rule.RoundsFits ||
                rule.On.Length == 0 && rule.GainWhileHolstered == 0 && rule.PrimeHolstered == 0 && !(isStack && (rule.ResetOn == "target_death" || rule.ConsumeOn == "target_death")) ||
                !double.IsFinite(rule.PrimeHolstered) || rule.PrimeHolstered < 0 || rule.PrimeHolstered > SimTriggerDefinition.MaximumPrimeHolstered ||
                !double.IsFinite(rule.GainWhileHolstered) || rule.GainWhileHolstered < 0 ||
                !double.IsFinite(rule.Duration) || rule.Duration < 0 || !rule.Phases.IsEmpty || rest != new SimTriggerDefinition() ||
                !double.IsFinite(rule.Every) || rule.Every < 0 || rule.Count < 0 || rule.EveryGroup.Length > 0 && (rule.Every <= 0 || rule.Kind == "lockout") ||
                !rule.LockoutFieldsFit || !rule.CutFits || !rule.LossFits || !rule.FiringFits || !rule.MaxWithFits || !rule.SpendsStacksFits || !rule.SpendsFullFits || !rule.PerPelletFits || !rule.PerEnemyWithinFits || !rule.ClearsOnConsumeFits || !rule.RefillAtEndFits || !rule.NoRenewFits || rule.WhileValue.Length > 0 && rule.WhileArmorBelow > 0 ||
                (rule.DifferentTypes || rule.EveryPerType) && (rule.Kind is not ("buff" or "stacks") || rule.On.Length == 0 || rule.WeaponTypes.IsDefaultOrEmpty) ||
                rule.EveryPerType && (rule.Every <= 0 || rule.EveryGroup.Length > 0 || rule.CooldownFromEnd) ||
                rule.WhileStatus.Length > 0 && rule.WhileStatus != "any" && !StatusTriggerState.Names.Contains(rule.WhileStatus) ||
                rule.WhilePlayerStatus.Length > 0 && (rule.WhilePlayerStatus != "any" && !StatusTriggerState.Names.Contains(rule.WhilePlayerStatus) || rule.WhileStatus.Length > 0 ||
                    rule.GainWhileHolstered > 0) ||
                !rule.AnyStatusExceptFits(StatusTriggerState.Names.Contains, StatusTriggerState.Names.Count) ||
                rule.Also.Any(gain => gain.On.Length == 0 || gain.Gain is < 1 or > 10000 || gain.Count < 0) ||
                !double.IsFinite(rule.Decay) || rule.Decay < 0 || rule.Decay > 0 && (!isStack || !rule.Refresh || rule.Duration == 0) ||
                (rule.Pool.Length == 0 ? rule.PoolMax != 0 : rule.PoolMax <= 0) ||
                !double.IsFinite(rule.CancelFor) || rule.CancelFor < 0 || rule.CancelFor > 0 && rule.CancelOn.Length == 0 ||
                // A refresh restarts a duration, so it needs one here: a durationStat read without the build's durations leaves none.
                rule.RefreshOn.Length > 0 && rule.Duration <= 0 ||
                rule.FromFirstGain && (rule.Duration <= 0 || rule.Refresh || rule.Decay > 0 || rule.Pool.Length > 0 || rule.GainWhileHolstered > 0) ||
                isStack && rule.RefreshOn.Length > 0 && (rule.Pool.Length > 0 || rule.GainWhileHolstered > 0 || rule.Decay > 0 || rule.ResetOn == "target_death" || rule.ConsumeOn == "target_death") ||
                rule.ClearGrant.Length > 0 && !(rule.ClearGrant is "temporary_armor" or "shield_repair" && double.IsFinite(rule.ClearAmount) && rule.ClearAmount is > 0 and <= 1 &&
                    double.IsFinite(rule.ClearDuration) && (rule.ClearGrant == "temporary_armor" ? rule.ClearDuration is > 0 and <= 600 : rule.ClearDuration == 0)) ||
                rule.ClearGrant.Length == 0 && (rule.ClearAmount != 0 || rule.ClearDuration != 0) ||
                rule.Grant.Length > 0 && !((rule.GrantAmountStat.Length > 0 ? rule.GrantAmount == 0 : double.IsFinite(rule.GrantAmount) && rule.GrantAmount > 0 && rule.GrantAmount <= SimTriggerDefinition.MaximumGrantAmount(rule.Grant)) && double.IsFinite(rule.GrantDuration) && rule.Grant switch
                {
                    "temporary_armor" => rule.GrantDuration is > 0 and <= 600 && rule.GrantInstances.Length == 0,
                    "shield_repair" or "missing_armor_repair" or "skill_cooldown" or "skill_cooldown_seconds" => rule.GrantDuration == 0 && rule.GrantInstances.Length == 0,
                    "armor_kit_refund" => rule.On == "armor_kit" && rule.GrantAmount == 1 && rule.GrantDuration == 0 && rule.GrantInstances.Length == 0,
                    // ADR 0065: one round back to the shooting weapon's magazine, heard at the shot's own hit or crit.
                    "magazine_round" => rule.Kind == "buff" && rule.On is "hit" or "crit" && rule.Also.IsDefaultOrEmpty && rule.GrantAmount == 1 && rule.GrantDuration == 0 &&
                        rule.GrantInstances.Length == 0,
                    // ADR 0069: a share of the magazine back to the shooting weapon, heard at the shot's own kill.
                    "magazine_share" => rule.MagazineShareFits,
                    "armor_repair" => rule.GrantDuration == 0 ? rule.GrantInstances.Length == 0 : rule.GrantDuration <= 600 && rule.GrantInstances == "independent",
                    _ => false
                }) ||
                rule.Grant.Length == 0 && (rule.GrantAmount != 0 || rule.GrantDuration != 0 || rule.GrantInstances.Length > 0) ||
                rule.GrantHoldDelay != 0 && !(rule.Grant is "skill_cooldown" or "skill_cooldown_seconds" && double.IsFinite(rule.GrantHoldDelay) && rule.GrantHoldDelay is > 0 and <= SimTriggerDefinition.MaximumGrantHoldDelay) ||
                !double.IsFinite(rule.CountWindow) || rule.CountWindow < 0 || rule.CountWindow > 0 && rule.Count == 0 ||
                rule.CountLoss is { } countLoss && (!countLoss.Fits || rule.Count == 0 || rule.CountWindow > 0) ||
                // A counted reset only restarts the count, so only a consume clears a counted rule's stacks.
                rule.ClearGrant.Length > 0 && (rule.ResetOn.Length == 0 || rule.Count > 0) && rule.ConsumeOn.Length == 0 ||
                isStack && (rule.Max is < 1 or > 10000 || rule.Gain is < 0 or > 10000) ||
                !double.IsFinite(rule.MaxMagazine) || rule.MaxMagazine is < 0 or > 1 ||
                !double.IsFinite(rule.WhileArmorBelow) || rule.WhileArmorBelow is < 0 or > 1 || rule.WhileFull && rule.WhileKey.Length == 0 ||
                (rule.WhileKey.Length > 0 || rule.WhileArmorBelow > 0) && rule.On.Length == 0 || rule.WhileKey.Length > 0 && rule.WhileKey == rule.Key ||
                rule.WhileStatAtLeast is { } statGate && (rule.On.Length == 0 || statGate.Stat.Length == 0 || !double.IsFinite(statGate.Value) || rule.WhileKey.Length > 0 || rule.WhileArmorBelow > 0) ||
                rule.WhileStatBelow is { } belowGate && (rule.On.Length == 0 || belowGate.Stat.Length == 0 || !double.IsFinite(belowGate.Value) || rule.WhileKey.Length > 0 || rule.WhileArmorBelow > 0 ||
                    rule.WhileStatAtLeast is not null))
            { throw new SimulationException("trigger-unsupported", "Only buffs, ready/lockout booleans and bounded stacks are supported"); }
            caps[index] = rule.MaxIn(gearTalents);
            if (rule.PrimeHolstered > 0) { deadlines[index] = double.PositiveInfinity; }
            if (rule.MaxMagazine > 0 && magazines is not null)
            {
                if (!magazines.TryGetValue(rule.Talent, out var magazine) || !(magazine > 0))
                { throw new SimulationException("trigger-unsupported", "A magazine-sized stack cap needs its talent on a weapon with a magazine"); }
                var share = Math.Floor(magazine * rule.MaxMagazine);
                caps[index] = share >= rule.Max ? rule.Max : Math.Max(1, (long)share);
            }
            events.UnionWith(rule.Also.Select(gain => gain.On).Append(rule.On).Concat(rule.OtherEvents).Where(name => name.Length > 0));
            if (rule.HasStatGate) { statEvents.UnionWith(rule.Also.Select(gain => gain.On).Append(rule.On)); }
            if (isRounds)
            {
                foreach (var key in rule.OneOf.Prepend(rule.Key))
                {
                    if (booleanOwners.ContainsKey(key) || stacks.ContainsKey(key))
                    { throw new SimulationException("trigger-key-conflict", "A rounds key cannot also be another rule's"); }
                    roundsSince.TryAdd(key, double.NaN);
                }
            }
            else if (isStack)
            {
                // Several stacks rules may gain into one key when they shape the stacks alike (Chemical Agent's enemy and player parts):
                // an event's gains then add up in one count.
                if (booleanOwners.ContainsKey(rule.Key)) { throw new SimulationException("trigger-key-conflict", "A key cannot be both boolean and stack state"); }
                if (!stacks.TryAdd(rule.Key, []) && !this.rules.Take(index).First(other => other.Kind == "stacks" && other.Key == rule.Key).SharesStacksWith(rule))
                { throw new SimulationException("trigger-key-conflict", SimTriggerDefinition.SharedStacksRule); }
                if (rule.Pool.Length > 0)
                {
                    if (!pools.TryGetValue(rule.Pool, out var members)) { pools[rule.Pool] = members = []; }
                    if (members.Count > 0 && this.rules[members[0]].PoolMax != rule.PoolMax)
                    { throw new SimulationException("trigger-pool-conflict", "Rules in a shared pool must declare the same cap"); }
                    members.Add(index);
                    if (rule.Bank.Length > 0 && !banks.TryAdd(rule.Bank, 0)) { throw new SimulationException("trigger-key-conflict", "Bank keys must have one owner rule"); }
                }
            }
            else
            {
                if (stacks.ContainsKey(rule.Key) || roundsSince.ContainsKey(rule.Key)) { throw new SimulationException("trigger-key-conflict", "A key cannot be both boolean and stack state"); }
                if (!booleanOwners.TryGetValue(rule.Key, out var owners)) { booleanOwners[rule.Key] = owners = []; }
                if (owners.Count > 0 && this.rules[owners[0]].Kind != rule.Kind)
                { throw new SimulationException("trigger-key-conflict", "Shared boolean keys must use the same rule kind"); }
                owners.Add(index);
            }
        }
        if (banks.Keys.Any(key => stacks.ContainsKey(key) || booleanOwners.ContainsKey(key)))
        { throw new SimulationException("trigger-key-conflict", "A bank key cannot also be a rule's key"); }
        for (var index = 0; index < this.rules.Length; index++)
        {
            var rule = this.rules[index];
            if (rule.SpendsStacks.Length == 0) { continue; }
            if (!spenders.TryAdd(rule.SpendsStacks, index) || booleanOwners[rule.Key].Count > 1 || !this.rules.Where(other => other.Key == rule.SpendsStacks).All(rule.CanSpend))
            { throw new SimulationException("trigger-unsupported", "A buff spending stacks needs a key of its own, and plain stacks of its talent that no other rule spends"); }
            if (!rule.SpendsFull) { continue; }
            fullSpent[index] = Enumerable.Range(0, this.rules.Length).FirstOrDefault(other => this.rules[other].Key == rule.SpendsStacks, -1);
            // Its stacks must be there to fill (a fight's step-asides take a rule's own events with it).
            if (fullSpent[index] < 0) { throw new SimulationException("trigger-unsupported", "A buff waiting for full stacks needs its stacks rule"); }
        }
        for (var index = 0; index < this.rules.Length; index++)
        {
            var rule = this.rules[index];
            if (rule.ClearsOnConsume.Length == 0) { continue; }
            // Its stacks must be there to clear, one plain rule's, that nothing spends (a fight's step-asides take a rule's own events with it).
            var cleared = Enumerable.Range(0, this.rules.Length).Where(other => this.rules[other].Key == rule.ClearsOnConsume).ToArray();
            if (cleared is not [var stacksIndex] || !rule.CanClear(this.rules[stacksIndex]) || spenders.ContainsKey(rule.ClearsOnConsume) ||
                clearing.ContainsValue(stacksIndex) || booleanOwners[rule.Key].Count > 1)
            { throw new SimulationException("trigger-unsupported", "A buff clearing stacks as it's spent needs a key of its own, and plain stacks of its talent that nothing else spends or clears"); }
            clearing[index] = stacksIndex;
        }
        // ADR 0064: stacks with no time of their own start at their cap. A shared key refuses one (SharesStacksWith), and so does a buff
        // spending them (CanSpend), so the rule owns them. ConsumeOne needs a consumeOn, which no spent stacks have.
        for (var index = 0; index < this.rules.Length; index++)
        {
            if (this.rules[index].StartFull) { stacks[this.rules[index].Key] = [.. Enumerable.Repeat(double.PositiveInfinity, (int)caps[index])]; }
        }
        ending = [.. Enumerable.Range(0, this.rules.Length).Where(index => this.rules[index].RefillAtEnd)];
        // ADR 0042: each limited buff's cap across enemies, and the enemies holding it in the order they gained it.
        limits = new int[this.rules.Length];
        for (var index = 0; index < this.rules.Length; index++)
        {
            var stat = this.rules[index].LimitStat;
            if (stat.Length == 0 || durations is null) { limits[index] = int.MaxValue; continue; }
            if (!durations.TryGetValue(stat, out var cap) || !double.IsFinite(cap) || Math.Round(cap, MidpointRounding.AwayFromZero) is < 1 or > 1000)
            { throw new SimulationException("trigger-unsupported", $"limitStat {stat} needs a value from 1 to 1000"); }
            limits[index] = (int)Math.Round(cap, MidpointRounding.AwayFromZero);
        }
        endsTaken = new double[this.rules.Length];
        anyRules = [.. Enumerable.Range(0, this.rules.Length).Where(index => this.rules[index].AnyKey.Length > 0)];
        shutRules = [.. Enumerable.Range(0, this.rules.Length).Where(index => this.rules[index].EndsWithGate)];
        var anyKeys = anyRules.Select(index => this.rules[index].AnyKey).ToArray();
        if (anyKeys.Distinct(StringComparer.Ordinal).Count() != anyKeys.Length ||
            anyKeys.Any(key => booleanOwners.ContainsKey(key) || stacks.ContainsKey(key) || roundsSince.ContainsKey(key) || banks.ContainsKey(key)))
        { throw new SimulationException("trigger-key-conflict", "An anyKey must be one rule's, and no rule's own key"); }
    }

    /// <summary>When the next buff that refills at its end (ADR 0040) runs out of time; one a reset ended first has none.</summary>
    public double? NextEnd => ending.Where(index => deadlines[index] > 0 && deadlines[index] != endsTaken[index] && double.IsFinite(deadlines[index])).Select(index => (double?)deadlines[index]).Min();

    /// <summary>Takes the ends due by <paramref name="time"/>; true when there were any.</summary>
    public bool TakeEnds(double time)
    {
        CheckTime(time);
        var taken = false;
        foreach (var index in ending)
        {
            if (deadlines[index] == endsTaken[index] || deadlines[index] > time) { continue; }
            endsTaken[index] = deadlines[index];
            taken |= deadlines[index] > 0;
        }
        return taken;
    }

    /// <summary>
    /// ADR 0032: a skill's skill_out buff, on, now lasts until <paramref name="until"/>: its use's end, set as it deploys and moved when
    /// a charge lengthens it. A rule that isn't on is untouched.
    /// </summary>
    public void HoldUntil(string skill, double time, double until)
    {
        CheckTime(time);
        if (!(until >= time)) { throw new SimulationException("trigger-time-invalid", "A held buff cannot end before now"); }
        for (var index = 0; index < rules.Length; index++)
        {
            var rule = rules[index];
            if (rule.Talent != skill || rule.On != "skill_out" || !(starts[index] <= time && time < deadlines[index]) || deadlines[index] == until) { continue; }
            activeSeconds[rule.Key] = activeSeconds.GetValueOrDefault(rule.Key) + BooleanInterval(rule.Key, booleanOwners[rule.Key], time);
            measuredAt[rule.Key] = time;
            deadlines[index] = until;
        }
        Advance(time);
    }

    /// <summary>
    /// The weapon in hand changed (or the fight starts): holstered-gain rules whose weapon tags it lacks gain from now on,
    /// and the others stop, keeping what they accrued.
    /// </summary>
    public void Hold(double time, IReadOnlySet<string> weaponTags)
    {
        ArgumentNullException.ThrowIfNull(weaponTags);
        CheckTime(time);
        AccrueHolstered(time);
        for (var index = 0; index < rules.Length; index++)
        {
            var rule = rules[index];
            if (rule.GainWhileHolstered == 0) { continue; }
            var holstered = !rule.WeaponTags.Any(weaponTags.Contains);
            holsteredSince[index] = !holstered ? double.NaN : double.IsNaN(holsteredSince[index]) ? time : holsteredSince[index];
        }
        Advance(time);
    }

    /// <summary>
    /// The talents of the weapon in hand, after a swap's events (or as the fight starts, before any): a primed rule (ADR 0019) whose
    /// talent is in hand is spent and waits; one just put away starts its time, ready once it has been away its seconds. Null means
    /// every talent is in hand, as in a fight without a rotation, where nothing primes.
    /// </summary>
    public void Prime(double time, IReadOnlySet<string>? heldTalents)
    {
        CheckTime(time);
        heldNow = heldTalents;
        // A gain scheduled at a lockout's end needs its weapon in hand then: one put away loses it, one drawn back during the lockout
        // has it again (Unwavering, ADR 0019).
        foreach (var index in unlockGains)
        {
            var rule = rules[index];
            var pending = starts[index] > time;
            var held = Held(rule);
            var (start, deadline) = pending && !held ? (double.NegativeInfinity, time) :
                !pending && held && lockedUntil[index] > time && deadlines[index] <= time ? (lockedUntil[index], lockedUntil[index] + rule.Duration) :
                (starts[index], deadlines[index]);
            if (start == starts[index] && deadline == deadlines[index]) { continue; }
            activeSeconds[rule.Key] = activeSeconds.GetValueOrDefault(rule.Key) + BooleanInterval(rule.Key, booleanOwners[rule.Key], time);
            measuredAt[rule.Key] = time;
            (starts[index], deadlines[index]) = (start, deadline);
        }
        foreach (var index in primed)
        {
            var rule = rules[index];
            var deadline = heldTalents is null || heldTalents.Contains(rule.Talent) ? double.PositiveInfinity :
                double.IsPositiveInfinity(deadlines[index]) ? time + rule.PrimeHolstered : deadlines[index];
            if (deadline == deadlines[index]) { continue; }
            activeSeconds[rule.Key] = activeSeconds.GetValueOrDefault(rule.Key) + BooleanInterval(rule.Key, booleanOwners[rule.Key], time);
            measuredAt[rule.Key] = time;
            deadlines[index] = deadline;
        }
        Advance(time);
    }

    private bool Held(SimTriggerDefinition rule) => heldNow is null || heldNow.Contains(rule.Talent);

    // A buff is on from its window's start to its deadline; a ready or lockout rule from its deadline on.
    private bool On(int index, double time) => rules[index].Kind == "buff" ? starts[index] <= time && time < deadlines[index] : time >= deadlines[index];

    // Each tick of a holstered-gain rule's free-running clock after it was put away, up to this time, adds a stack, as the
    // source's periodic timer does; uptime is integrated up to each tick before its stack is added.
    private void AccrueHolstered(double time)
    {
        for (var index = 0; index < rules.Length; index++)
        {
            var since = holsteredSince[index];
            if (double.IsNaN(since)) { continue; }
            var rule = rules[index];
            // Ticks are whole multiples of the period, computed from their index so they don't drift.
            for (var count = Math.Floor(since / rule.GainWhileHolstered) + 1; count * rule.GainWhileHolstered <= time; count++)
            {
                var tick = count * rule.GainWhileHolstered;
                var live = stacks[rule.Key].Where(expiry => expiry > tick).ToList();
                if (live.Count >= caps[index]) { break; }
                activeSeconds[rule.Key] = activeSeconds.GetValueOrDefault(rule.Key) + StackActiveInterval(rule.Key, stacks[rule.Key], tick);
                stackSeconds[rule.Key] = stackSeconds.GetValueOrDefault(rule.Key) + StackInterval(rule.Key, stacks[rule.Key], tick);
                measuredAt[rule.Key] = tick;
                live.Add(rule.Duration == 0 ? double.PositiveInfinity : tick + rule.Duration);
                stacks[rule.Key] = live;
            }
            holsteredSince[index] = time;
        }
    }

    // ADR 0076 stage 3 (Afterburn): the stacks rules of a talent held on each enemy that an event resets.
    private IEnumerable<int> ResetStacks(string talent, string eventName) => onEnemy.Where(index => rules[index].Kind == "stacks" && rules[index].Talent == talent &&
        (rules[index].ResetOn == eventName || rules[index].AlsoResetOn == eventName));

    /// <summary>
    /// The live stacks an enemy not held holds of a talent's rules held on each enemy that the event resets, by key, as the context reads them
    /// (ADR 0076 stage 3: Afterburn); empty where it holds none. A read.
    /// </summary>
    public IReadOnlyList<(string Key, int Count)> ResetStackCounts(EnemyMarks marks, string talent, string eventName, double time)
    {
        ArgumentNullException.ThrowIfNull(marks);
        if (ReferenceEquals(marks, held)) { throw new SimulationException("trigger-unsupported", "The enemy held reads its own stacks"); }
        var counts = ResetStacks(talent, eventName).Select(index => rules[index].Key).Distinct(StringComparer.Ordinal)
            .Select(key => (Key: key, Count: marks.Stacks.GetValueOrDefault(key, []).Count(expiry => time < expiry))).ToArray();
        return counts.Any(entry => entry.Count > 0) ? counts : [];
    }

    /// <summary>Empties those stacks on an enemy not held, as the event's reset does on the enemy being shot (ADR 0076 stage 3: Afterburn).</summary>
    public void ResetStacksOn(EnemyMarks marks, string talent, string eventName)
    {
        ArgumentNullException.ThrowIfNull(marks);
        if (ReferenceEquals(marks, held)) { throw new SimulationException("trigger-unsupported", "The enemy held resets its own stacks"); }
        foreach (var index in ResetStacks(talent, eventName)) { marks.Stacks[rules[index].Key] = []; }
    }

    /// <summary>
    /// A blast's mark (ADR 0013, Unnerve): the rule's gain of a rule held per enemy goes on <paramref name="marks"/>' enemy, as the rule's
    /// own gains do (purged, decayed, refreshed, capped); then <paramref name="shot"/>'s enemy is held again, whatever happens. False when
    /// this fight has no such rule (its context gate is closed), so nothing is marked.
    /// </summary>
    public bool Mark(EnemyMarks marks, EnemyMarks shot, string key, double time)
    {
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(shot);
        var index = onEnemy.FirstOrDefault(entry => rules[entry].Key == key && rules[entry].Kind == "stacks", -1);
        if (index < 0) { return false; }
        var rule = rules[index];
        if (rule.Pool.Length > 0) { throw new SimulationException("trigger-unsupported", $"A blast's mark {key} can't be a pooled rule"); }
        HoldEnemy(marks, time);
        try
        {
            // Only the enemy being shot counts toward uptime, so the marked enemy's time before now isn't measured.
            measuredAt[key] = Math.Max(time, clock);
            var until = rule.Duration == 0 ? double.PositiveInfinity : time + rule.Duration;
            if (!(until > time)) { throw new SimulationException("trigger-time-invalid", "A mark's expiry cannot advance time"); }
            var origins = new Dictionary<string, double>(StringComparer.Ordinal);
            stacks[key] = Gained(rule, [.. stacks[key].Where(expiry => expiry > time)], caps[index], Math.Max(1, rule.Gain), time, until, out _, LossOrigin(rule, stacks[key], time, origins));
            foreach (var (originKey, origin) in origins) { lossOrigins[originKey] = origin; }
        }
        finally { HoldEnemy(shot, time); }
        return true;
    }

    // Where a losing rule's ticks run from at a gain on these stacks: the fight's start, or (ADR 0052) the gain that raised them from 0,
    // this one if none is live, which later gains keep. A new origin goes in the event's staged updates, committed with its stacks.
    private double LossOrigin(SimTriggerDefinition rule, List<double> values, double time, Dictionary<string, double> staged)
    {
        if (!rule.LossFromRise) { return 0; }
        if (!values.Any(expiry => expiry > time)) { return staged[rule.Key] = time; }
        // Nothing else gains a losing key's stacks, so live ones came from a rise this clock saw.
        return staged.TryGetValue(rule.Key, out var origin) ? origin : lossOrigins[rule.Key];
    }

    // A stacks rule's gain on live stacks: emptied when a purging rule is full, else lost by the second (from the loss's origin), decayed,
    // or refreshed and capped.
    private static List<double> Gained(SimTriggerDefinition rule, List<double> values, long cap, long gain, double time, double until, out bool purged, double lossOrigin = 0)
    {
        purged = rule.Purge && values.Count >= cap;
        if (purged) { return []; }
        var gained = (int)Math.Min(cap, gain);
        if (!rule.Loss.IsDefaultOrEmpty) { return Losing(rule, (int)Math.Min(cap, values.Count + gained), time, lossOrigin); }
        if (rule.Decay > 0)
        {
            var count = Math.Min((int)cap, values.Count + gained);
            values = [];
            for (var stack = 1; stack <= count; stack++)
            {
                var expiry = until + stack / rule.Decay;
                if (!double.IsFinite(expiry) || expiry <= (values.Count == 0 ? until : values[^1]))
                { throw new SimulationException("trigger-time-invalid", "Stack decay deadlines cannot advance time"); }
                values.Add(expiry);
            }
            return values;
        }
        if (rule.Refresh) { values = [.. values.Select(_ => until)]; }
        // One timer from the first gain: live stacks share it, so new ones take theirs (Cover Shooter, R112).
        if (rule.FromFirstGain && values.Count > 0) { until = values[0]; }
        var remove = Math.Max(0, values.Count + gained - (int)cap);
        if (remove > 0) { values.RemoveRange(0, remove); }
        values.AddRange(Enumerable.Repeat(until, gained));
        return values;
    }

    // Shot times are sums of intervals, so a gap of a period, or a shot due right at one, can come out a hair off it. A firing rule's losses
    // come this much after their ticks, so a shot at a tick reads the stacks, and keeps them, as it stops the loss.
    private const double FiringSlack = 1e-9;

    // Gap is how long after its latest shot the stretch goes on: the period, or the weapon's fire interval if that's longer.
    private readonly record struct Stretch(double First, double Last, long Gains, double Gap);

    /// <summary>
    /// The weapon that just fired can't fire again for this long (ADR 0038): a firing rule's stretch goes on through it, and its loss waits
    /// for it, where it's longer than the rule's period (a weapon under 60 RPM). A shot that moved no firing rule changes nothing.
    /// </summary>
    public void KeepFiring(double time, double interval)
    {
        if (firing is null) { return; }
        if (!double.IsFinite(interval) || interval < 0) { throw new ArgumentOutOfRangeException(nameof(interval)); }
        CheckTime(time);
        for (var index = 0; index < rules.Length; index++)
        {
            var rule = rules[index];
            if (rule.FiringEvery == 0 || firing[index].Last != time || interval <= rule.FiringEvery) { continue; }
            firing[index] = firing[index] with { Gap = interval };
            // The shot's event measured the key up to now, and its stacks are all live.
            if (interval > rule.LossEvery) { stacks[rule.Key] = Losing(rule, stacks[rule.Key].Count, time, time + interval - rule.LossEvery); }
        }
    }

    // Each of a losing rule's stacks (ADR 0038) goes at one of the loss's ticks, whole multiples of its period from the origin (the fight's
    // start, or a firing rule's last shot), unless a gain comes first, which lays them all out again. The amount a tick takes is read from
    // the count it finds.
    private static List<double> Losing(SimTriggerDefinition rule, int count, double time, double origin)
    {
        var tick = Math.Floor((time - origin) / rule.LossEvery);
        if (!(origin + (tick + count + 1) * rule.LossEvery > origin + (tick + count) * rule.LossEvery)) { throw new SimulationException("trigger-time-invalid", "A stack loss cannot advance time"); }
        while (tick < 1 || origin + tick * rule.LossEvery <= time) { tick++; }
        var late = rule.FiringEvery > 0 ? FiringSlack : 0;
        var values = new List<double>(count);
        for (; values.Count < count; tick++)
        {
            var left = count - values.Count;
            var amount = rule.Loss.Last(row => row.Above < left).Amount;
            values.AddRange(Enumerable.Repeat(origin + tick * rule.LossEvery + late, (int)Math.Min(amount, left)));
        }
        return values;
    }

    /// <summary>Whether a key of a buff held on each enemy is on for <paramref name="marks"/>' enemy at this time (ADR 0042); a read.</summary>
    public bool HoldsOn(EnemyMarks marks, string key, double time)
    {
        ArgumentNullException.ThrowIfNull(marks);
        return onEnemy.Any(index => rules[index].Key == key && rules[index].Kind == "buff" &&
            (ReferenceEquals(marks, held) ? starts[index] <= time && time < deadlines[index] : marks.Deadlines.GetValueOrDefault(index) > time));
    }

    /// <summary>Whether a key of a buff held on each enemy is on at this time for the enemy held now (ADR 0046); a read.</summary>
    public bool HoldsOnHeld(string key, double time) => HoldsOn(held, key, time);

    /// <summary>
    /// How much of [<paramref name="from"/>, <paramref name="to"/>) a key of a buff held on each enemy is on for the enemy held now, from its current run
    /// (ADR 0046: a skill's burn rate taking the debuff over part of a stretch). A read.
    /// </summary>
    public double OnSpan(string key, double from, double to)
    {
        var span = 0d;
        foreach (var index in onEnemy)
        {
            if (rules[index].Key != key || rules[index].Kind != "buff") { continue; }
            // A window opening later than the run's gain (a lockout's end) starts there.
            span = Math.Max(span, Math.Min(to, deadlines[index]) - Math.Max(from, Math.Max(onSince[index], starts[index])));
        }
        return Math.Max(0, span);
    }

    /// <summary>Whether any rule is held on each enemy, so another enemy's state can differ from the one being shot.</summary>
    public bool HoldsEnemies => !onEnemy.IsEmpty;

    /// <summary>
    /// ADR 0041: the keys of rules held on each enemy as they stand on <paramref name="marks"/>' enemy at this time (null: an enemy nothing has
    /// marked), over <paramref name="context"/>, the state of the enemy being shot. A key another rule holds for the player stays on. A read.
    /// </summary>
    public ImmutableDictionary<string, string> OnEnemy(ImmutableDictionary<string, string> context, EnemyMarks? marks, double time)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (ReferenceEquals(marks, held)) { return context; }
        var result = context.ToBuilder();
        foreach (var key in onEnemy.Select(index => rules[index].Key).Distinct(StringComparer.Ordinal))
        {
            if (HiddenKeys.Contains(key)) { result.Remove(key); continue; }
            if (stacks.ContainsKey(key))
            {
                result[key] = (marks?.Stacks.GetValueOrDefault(key) ?? []).Count(expiry => time < expiry).ToString(CultureInfo.InvariantCulture);
                continue;
            }
            var owners = booleanOwners[key];
            var on = owners.Any(index => onEnemy.Contains(index) ? marks?.Deadlines.GetValueOrDefault(index) > time : On(index, time));
            if (on) { result[key] = "true"; } else { result.Remove(key); }
        }
        return result.ToImmutable();
    }

    /// <summary>
    /// ADR 0061: what an enemy's own fire at the player reads: its keys as <see cref="OnEnemy"/> gives them, with the hidden factor keys it holds on
    /// too (Ostracize's x7 from its mark), as only its fire reads them. <paramref name="marks"/> may be the enemy held now. A read.
    /// </summary>
    public ImmutableDictionary<string, string> Firing(ImmutableDictionary<string, string> context, EnemyMarks? marks, double time)
    {
        var read = OnEnemy(context, marks, time);
        if (marks is null) { return read; }
        foreach (var key in HiddenKeys.Order(StringComparer.Ordinal)) { if (HoldsOn(marks, key, time)) { read = read.SetItem(key, "true"); } }
        return read;
    }

    /// <summary>The enemy whose marks these rules now read and write. Uptime is settled here, so it counts the enemy being shot.</summary>
    public void HoldEnemy(EnemyMarks marks, double time)
    {
        ArgumentNullException.ThrowIfNull(marks);
        // The enemy held already: its stored marks are stale until it's let go, so reading them back would undo what it gained or lost since.
        if (ReferenceEquals(marks, held)) { return; }
        var at = Math.Max(time, clock);
        foreach (var index in onEnemy)
        {
            var key = rules[index].Key;
            if (rules[index].Kind == "stacks")
            {
                var next = marks.Stacks.GetValueOrDefault(key, []);
                if (stacks[key].Count > 0 || next.Count > 0)
                {
                    activeSeconds[key] = activeSeconds.GetValueOrDefault(key) + StackActiveInterval(key, stacks[key], at);
                    stackSeconds[key] = stackSeconds.GetValueOrDefault(key) + StackInterval(key, stacks[key], at);
                    measuredAt[key] = at;
                }
                // Always written back: a reload may have emptied what this enemy held.
                held.Stacks[key] = stacks[key];
                stacks[key] = next;
                continue;
            }
            var deadline = marks.Deadlines.GetValueOrDefault(index);
            if (deadlines[index] != 0 || deadline != 0)
            {
                activeSeconds[key] = activeSeconds.GetValueOrDefault(key) + BooleanInterval(key, booleanOwners[key], at);
                measuredAt[key] = at;
            }
            held.Deadlines[index] = deadlines[index];
            deadlines[index] = deadline;
            held.Since[index] = onSince[index];
            onSince[index] = marks.Since.GetValueOrDefault(index);
        }
        held = marks;
    }

    /// <summary>
    /// Whether a ready rule with forceHeadshot is ready at this time for a weapon with these item tags, so that weapon's next
    /// landed hit is a headshot. Null eligibility means every rule's talent reacts, as in <see cref="Fire"/>.
    /// </summary>
    /// <summary>
    /// How the next landed hit is forced, or null: a headshot, and with any armed rule's <see cref="SimTriggerDefinition.ForceCritical"/>
    /// a critical one, and with any armed rule's <see cref="SimTriggerDefinition.ForceWholeShot"/> every landed pellet of the shot.
    /// Every armed rule forcing a shot is spent by that shot's event, so the shot takes the shape of all of them.
    /// </summary>
    public ForcedShot? Forcing(double time, IReadOnlySet<string>? eligibleTalents, IReadOnlySet<string> weaponTags)
    {
        ArgumentNullException.ThrowIfNull(weaponTags);
        ForcedShot? forced = null;
        for (var index = 0; index < rules.Length; index++)
        {
            var rule = rules[index];
            // Every shot asks, so the cheap checks come first.
            if (!rule.ForceHeadshot || eligibleTalents is not null && !eligibleTalents.Contains(rule.Talent) ||
                !rule.WeaponTags.IsDefaultOrEmpty && !rule.WeaponTags.Any(weaponTags.Contains)) { continue; }
            // A ready rule forces while ready; a stacks rule (Quick Draw) while it holds stacks.
            var armed = rule.Kind == "stacks" ? stacks[rule.Key].Any(expiry => expiry > time) : time >= deadlines[index];
            if (armed) { forced = new(forced?.Critical == true || rule.ForceCritical, forced?.WholeShot == true || rule.ForceWholeShot); }
        }
        return forced;
    }

    /// <summary>The next effective boolean transition or stack expiry; ready/lockout keys recover at their exact deadline.</summary>
    public double? NextExpiry => booleanOwners.Values.SelectMany(owners => rules[owners[0]].Kind != "buff" ? new[] { owners.Min(index => deadlines[index]) } :
            // With a window still to start, a key can go off at an owner's deadline before it, so every owner's deadline counts.
            owners.Any(index => starts[index] > clock) ? [.. owners.Select(index => deadlines[index])] : new[] { owners.Max(index => deadlines[index]) })
        .Concat(stacks.Values.SelectMany(values => values)).Concat(unlockGains.Select(index => starts[index]))
        .Concat(anyRules.SelectMany(index => HolderWindows(index).Select(window => window.To))).Where(until => double.IsFinite(until) && until > Math.Max(clock, observed)).Select(until => (double?)until).Min();

    /// <summary>Applies one event atomically and returns whether an activated rule requests a magazine refill.
    /// eligibleTalents limits gains/cancellation; eventOwners also scopes resets/consumption to the weapon in hand
    /// and gear. With no owner scope, skill kills retain the existing agent-wide reset behavior.</summary>
    /// <summary>Whether a rule on this event is gated on a stat, which is worth resolving for only then.</summary>
    public bool ReadsStats(string eventName) => statEvents.Contains(eventName);

    /// <summary>Damage the player deals themselves (ADR 0080: Payment in Kind's bleed). It reaches the lockout rules on <c>damaged</c> alone: Vigilance's
    /// script counts it, and the scripts of the talents counting damage taken (Vicious Cycle, Rebalance) leave it out (R279).</summary>
    internal const string OwnDamage = "own_damaged";

    /// <summary>Events a weapon can produce; a rule with weapon tags reacts to them only from a tagged weapon.</summary>
    internal static readonly ImmutableHashSet<string> WeaponEvents = ImmutableHashSet.Create(StringComparer.Ordinal, "shot", "hit", "hit_pellet", "crit", "crit_pellet", "headshot",
        "body_hit", "torso_hit", "arm_hit", "leg_hit", "pair_hit", "unarmored_hit", "kill", "crit_kill", "headshot_kill", "reload", "reload_empty", "reload_end", "reload_empty_end", "swap", "swapped", "swap_after_kill", "status_applied");

    /// <summary>
    /// Whether a status (or with "any", some status) is on the player at a time (ADR 0018), for rules gated on one; null when the fight
    /// puts none on, which leaves those rules closed. The simulator sets it as the fight starts.
    /// </summary>
    public Func<string, double, bool>? PlayerStatusOn { get; set; }

    /// <summary>
    /// A key something outside these rules holds on for the enemy being shot (a zone mark's, ADR 0036), or null for none: a gate reads it
    /// on beside the rules' own (ADR 0038). The simulator sets it as the fight starts.
    /// </summary>
    public Func<double, string?>? MarkedKey { get; set; }

    /// <summary>
    /// Whether a count's condition holds at a time (ADR 0061: Ostracize's two or more living enemies), or null for a key that isn't one; a gate on
    /// such a key reads it here, as it stands before the event. Unset, every such gate is shut. The simulator sets it as the fight starts.
    /// </summary>
    public Func<string, double, bool?>? CountGate { get; set; }

    /// <summary>The value a cycle's key shows at a time (ADR 0041), or null when no cycle drives it; the simulator sets it as the fight starts.</summary>
    public Func<string, double, string?>? CycleValue { get; set; }

    /// <summary>Whether another slot's skill, or the shield, has a running cooldown at this time (ADR 0044), for whileOtherSkillCooling; unset, none has.</summary>
    public Func<double, bool>? OtherSkillCooling { get; set; }
    /// <summary>
    /// How many of these skills' damage reached the enemy held now at or after a time (ADR 0052: Camaraderie's contributors); unset, none.
    /// </summary>
    public Func<ImmutableArray<string>, double, int>? SkillsReached { get; set; }

    /// <summary>
    /// Keys a factor reads on each enemy (ADR 0046: a status's takenFactor; ADR 0061: takenFactors on all the player's damage): they stay off in <see cref="Context"/>, <see cref="Gates"/> and
    /// <see cref="OnEnemy"/>, so the player's state, and the ticks and skill rates read from it, never take them; <see cref="HoldsOn"/> and
    /// <see cref="OnSpan"/> read them. The simulator sets them as the fight starts.
    /// </summary>
    public IReadOnlySet<string> HiddenKeys { get; set; } = ImmutableHashSet<string>.Empty;

    /// <summary>
    /// The statuses the player's bullet or second newly put on the enemy shot, for the status_applied the simulator fires for them (ADR 0046:
    /// whileNewlyOn); null for any other status_applied, which such a rule doesn't hear.
    /// </summary>
    public IReadOnlyList<string>? NewlyOnStatuses { get; set; }
    /// <summary>
    /// The statuses a status_applied event newly put on the enemy shot, from any source (ADR 0055): the bullet's or second's, a roll's, a skill's
    /// control status or its own status. Rules with whileAnyNewlyOn hear only events that set it.
    /// </summary>
    public IReadOnlyList<string>? AppliedStatuses { get; set; }
    /// <summary>
    /// The landed pellets behind a shot's hit-location event (ADR 0074), which a perPellet stacks rule gains once each for; 1 for every
    /// other event. The simulator sets it for the event.
    /// </summary>
    public long EventPellets { get; set; } = 1;

    /// <summary>
    /// ADR 0076 stage 3: how many living enemies in a <see cref="SimTriggerDefinition.PerEnemyWithin"/> rule's range have a status it takes, at a time
    /// (Chemical Agent). The simulator sets it for several enemies at once; without it the enemy being shot counts alone, if in range.
    /// </summary>
    public Func<SimTriggerDefinition, double, int>? AffectedEnemies { get; set; }

    /// <summary>Whether these statuses on an enemy open a rule's <see cref="SimTriggerDefinition.WhileStatus"/>, less its
    /// <see cref="SimTriggerDefinition.AnyStatusExcept"/>.</summary>
    internal static bool StatusOpens(SimTriggerDefinition rule, IReadOnlySet<string>? on) => on is not null &&
        (rule.WhileStatus != "any" ? on.Contains(rule.WhileStatus) :
            rule.AnyStatusExcept.IsDefaultOrEmpty ? on.Count > 0 : on.Any(status => !rule.AnyStatusExcept.Contains(status)));
    /// <summary>
    /// The event is one only <see cref="SimTriggerDefinition.AnyEnemy"/> rules hear (ADR 0076); every other rule is passed over whole. The
    /// simulator sets it for the event.
    /// </summary>
    public bool AnyEnemyOnly { get; set; }

    /// <summary>What made the <c>skill_kill</c> or <c>skill_hit</c> being sent, for <see cref="SimTriggerDefinition.PassesOver"/>. The simulator sets it for the event.</summary>
    internal BySkill? BySkill { get; set; }

    /// <summary>The skill whose <c>skill_use</c> is being sent, for <see cref="SimTriggerDefinition.PassesOverUse"/>. The simulator sets it for the event.</summary>
    internal string? UsedSkill { get; set; }

    /// <summary>The kind of kit whose <c>armor_kit</c> is being sent, for <see cref="SimTriggerDefinition.KitKind"/>. The simulator sets it for the event.</summary>
    internal string? UsedKit { get; set; }

    /// <summary>Whether an applyNow rule of this talent holds its flag at this time (ADR 0046: blockedBy); unset, none does.</summary>
    public Func<string, double, bool>? RollBlocked { get; set; }

    /// <summary>How long a status has left to run on the enemy shot at this time, or null when it isn't on (ADR 0046: durationFromStatus).</summary>
    public Func<string, double, double?>? StatusLeft { get; set; }

    // ADR 0046: one plus each durationFromStatus rule's durationBonusStat at the fight's start; NaN without the build's stats.
    private readonly double[] statusLengthFactors;

    // A rule's status on the player: the one it names, or with "any" one not in its exceptions (R122).
    private bool PlayerStatusCounts(SimTriggerDefinition rule, double time) => PlayerStatusOn is { } on &&
        (rule.WhilePlayerStatus != "any" || rule.AnyStatusExcept.IsDefaultOrEmpty ? on(rule.WhilePlayerStatus, time) :
            StatusTriggerState.Names.Any(status => !rule.AnyStatusExcept.Contains(status) && on(status, time)));

    // A weapon's type for a rule, the first of its weaponTypes the weapon carries; none without a weapon or a typed tag.
    private static string? TypeOf(SimTriggerDefinition rule, IReadOnlySet<string>? tags) =>
        tags is null ? null : rule.WeaponTypes.FirstOrDefault(tags.Contains);

    /// <summary>Whether the last <see cref="Fire"/> that asked for a refill asked for both rotated weapons' (refill "both", ADR 0019).</summary>
    public bool RefillsBoth { get; private set; }

    /// <param name="armorShare">The player's armor as a share of max armor at the event, for whileArmorBelow; without it
    /// armor is taken as full.</param>
    /// <param name="stats">The build's stats as they stood before the event, for whileStatAtLeast; without them its rules stay
    /// closed. Only an event in <see cref="ReadsStats"/> needs them.</param>
    /// <param name="distance">How far the enemy the event is about is, for a rule with a range (within); without one the range is
    /// taken as met, as a status rule's is.</param>
    public bool Fire(string eventName, double time, IReadOnlySet<string>? activeStatuses = null, IReadOnlySet<string>? eligibleTalents = null,
        IReadOnlySet<string>? eventOwners = null, IReadOnlySet<string>? weaponTags = null, double? armorShare = null, IReadOnlyDictionary<string, double>? stats = null,
        IReadOnlySet<string>? otherWeaponTags = null, double? distance = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(eventName);
        CheckTime(time);
        AccrueHolstered(time);
        LoseCounts(time);
        RefillsBoth = false;
        var ownDamage = eventName == OwnDamage;
        if (ownDamage) { eventName = "damaged"; }
        if (!events.Contains(eventName)) { Advance(time); return false; }
        // A gated rule reads the keys as they stood before this event.
        var gates = gated ? Gates(time) : null;
        // Stage all per-rule changes so failed expiry validation cannot commit counts or clears.
        var nextDeadlines = (double[])deadlines.Clone();
        // ADR 0042: the limited buffs this event gains on the enemy held, and whether each was on for it just before (a renewal).
        List<(int Index, bool Renewal)>? limitedGains = null;
        var nextStarts = unlockGains.Length == 0 ? starts : (double[])starts.Clone();
        double[]? nextSince = null;
        var nextLast = (double[])lastTriggered.Clone();
        var nextSpent = (double[]?)spentForcing?.Clone();
        var nextFiring = (Stretch[]?)firing?.Clone();
        var nextLocked = (double[])lockedUntil.Clone();
        var nextPaused = clearing.Count == 0 ? pausedUntil : (double[])pausedUntil.Clone();
        var bankUpdates = new Dictionary<string, long>(StringComparer.Ordinal);
        var granted = new List<TriggerGrant>();
        var nextCounted = (long[])counted.Clone();
        var nextLastCounted = (double[])lastCounted.Clone();
        var nextAlso = alsoCounted.Select(values => (long[])values.Clone()).ToArray();
        var refill = false;
        var refillBoth = false;
        // Staged like the rest, so a failed event leaves the cooldowns as they were; a rule fires at most once an event.
        List<((int Rule, string Type) Key, double At)>? typeUpdates = null;
        var stackUpdates = new Dictionary<string, List<double>>(StringComparer.Ordinal);
        var originUpdates = new Dictionary<string, double>(StringComparer.Ordinal);
        List<int>? fullCandidates = null;
        HashSet<int>? clearedNow = null;
        for (var index = 0; index < rules.Length; index++)
        {
            var rule = rules[index];
            if (eventOwners is not null && !eventOwners.Contains(rule.Talent) || AnyEnemyOnly && !rule.AnyEnemy) { continue; }
            if (eventName is "skill_kill" or "skill_hit" && BySkill is { } made && rule.PassesOver(made.Skill, made.ByTick)) { continue; }
            if (eventName == "skill_use" && UsedSkill is { } used && rule.PassesOverUse(used)) { continue; }
            if (eventName == "armor_kit" && rule.KitKind.Length > 0 && rule.KitKind != UsedKit) { continue; }
            if (ownDamage && rule.Kind != "lockout") { continue; }
            // A skill slot's copy of a rule for the skill used (ADR 0045) hears only its own slot's use, which names it.
            if (rule.ForSkillUsed && eventOwners?.Contains(rule.Talent) != true) { continue; }
            // Not yet active (Efficient's activation delay): no event gains, counts, clears or cancels it.
            if (time < rule.ActiveAfter) { continue; }
            // A weapon event from a weapon without one of the rule's tags, or with no weapon behind it (a skill or status kill),
            // neither gains nor clears it; events that are never a weapon's (second, damaged…) are not filtered.
            if (!rule.WeaponTags.IsDefaultOrEmpty && WeaponEvents.Contains(eventName) && (weaponTags is null || !rule.WeaponTags.Any(weaponTags.Contains))) { continue; }
            // Counted resets preserve earned activity; consumption preserves a partial count.
            var resets = rule.ResetOn == eventName || rule.AlsoResetOn == eventName;
            if (resets && rule.Count > 0) { nextCounted[index] = 0; }
            // A status landing on the bullet that earned a bonus doesn't spend it: the bonus is for the next one.
            else if (eventName == "status_applied" && !resets && rule.ConsumeOn == eventName && nextLast[index] == time) { }
            else if (resets || rule.ConsumeOn == eventName)
            {
                // The cooldown starts as the bonus goes, only if one was up to spend.
                if (rule.CooldownFromEnd && rule.ConsumeOn == eventName && time < nextDeadlines[index]) { nextLast[index] = time; }
                // ADR 0062: spending it empties its stacks, which then gain nothing for the pause.
                if (rule.ConsumeOn == eventName && nextStarts[index] <= time && time < nextDeadlines[index] && clearing.TryGetValue(index, out var clears))
                {
                    stackUpdates[rule.ClearsOnConsume] = [];
                    (clearedNow ??= []).Add(clears);
                    var resumes = time + rule.ClearPause;
                    if (!double.IsFinite(resumes)) { throw new SimulationException("trigger-time-invalid", "A pause after clearing stacks cannot advance time"); }
                    nextPaused[clears] = Math.Max(nextPaused[clears], resumes);
                }
                // A reset that ends a buff spending stacks takes them with it (ADR 0040).
                if (rule.SpendsStacks.Length > 0 && time < deadlines[index] && stacks.ContainsKey(rule.SpendsStacks)) { stackUpdates[rule.SpendsStacks] = []; }
                nextDeadlines[index] = 0;
                Array.Clear(nextAlso[index]);
                if (rule.Kind == "stacks")
                {
                    // Clearing live stacks grants per stack removed (Full Stop's temporary armor, Liberty or Death's shield repair).
                    List<double> live = [.. stackUpdates.GetValueOrDefault(rule.Key, stacks[rule.Key]).Where(expiry => expiry > time)];
                    var removed = live.Count;
                    if (removed > 0 && rule.ClearGrant.Length > 0) { granted.Add(new(rule.ClearGrant, removed * rule.ClearAmount, rule.ClearDuration, time)); }
                    if (removed > 0 && rule.ForceHeadshot && rule.ConsumeOn == eventName) { nextSpent![index] = time; }
                    // ADR 0064: a consume spends one, the soonest to expire; a reset still clears them all.
                    if (rule.ConsumeOne && !resets && removed > 0)
                    {
                        live.Sort();
                        live.RemoveAt(0);
                        stackUpdates[rule.Key] = live;
                    }
                    else { stackUpdates[rule.Key] = []; }
                }
            }
            if (eligibleTalents is not null && !eligibleTalents.Contains(rule.Talent)) { continue; }
            // Cancelling takes the event: an active buff ends and locks out; it does not also regain. Only an event
            // credited to the rule's talent cancels it (a status kill is credited to gear talents only).
            // With lockoutAlways it locks out whether the buff is on or not, and with gainAtLockoutEnd the buff is scheduled for the lockout's
            // end while its weapon is in hand (Unwavering, ADR 0019).
            if (rule.CancelOn == eventName && (nextStarts[index] <= time && time < nextDeadlines[index] || rule.LockoutAlways))
            {
                // A swap away during a running lockout sets it again from then, as the source sets its 5 s lockout on each switch (R116).
                var locked = time + rule.CancelFor;
                if (!double.IsFinite(locked)) { throw new SimulationException("trigger-time-invalid", "Trigger lockout cannot advance time"); }
                nextDeadlines[index] = Math.Min(nextDeadlines[index], time);
                // The weapon in hand is the one the event leaves, as a swap's events come before the fight's Prime for the draw.
                if (rule.GainAtLockoutEnd)
                {
                    (nextStarts[index], nextDeadlines[index]) = Held(rule) ? (locked, locked + rule.Duration) : (double.NegativeInfinity, nextDeadlines[index]);
                }
                nextLocked[index] = locked;
                continue;
            }
            // A cut takes the event (ADR 0077: Over the top): with the buff off and cooling down it ends the cooldown and starts nothing, and nothing
            // starts it for the gap after, so one burst's hits on several enemies are one.
            if (rule.CutOn == eventName && time >= nextDeadlines[index] && time - nextLast[index] < rule.Every)
            {
                nextLast[index] = double.NegativeInfinity;
                nextLocked[index] = time + rule.CutGap;
                continue;
            }
            // A refresh takes the event: the rule's own buff, if on, runs its full duration again from now, and one that is off gains
            // nothing (Unwavering's kills, ADR 0019). Another rule holding the same key on doesn't count as this one being on. On stacks,
            // every live stack runs its full duration again from now, the count kept, and none gains nothing (Cover Shooter's kills, R112).
            if (rule.RefreshOn == eventName)
            {
                if (rule.Kind == "stacks")
                {
                    List<double> live = [.. stackUpdates.GetValueOrDefault(rule.Key, stacks[rule.Key]).Where(expiry => expiry > time)];
                    var restarted = time + rule.Duration;
                    if (!(restarted > time)) { throw new SimulationException("trigger-time-invalid", "A stack refresh cannot advance time"); }
                    if (live.Count > 0) { stackUpdates[rule.Key] = [.. live.Select(expiry => Math.Max(expiry, restarted))]; }
                }
                else if (nextStarts[index] <= time && time < nextDeadlines[index]) { nextDeadlines[index] = Math.Max(nextDeadlines[index], time + rule.Duration); }
                continue;
            }
            // A ready rule cannot retrigger or request side effects during its cooldown, nor a bonus waiting to be spent.
            if ((rule.Kind == "ready" || rule.CooldownFromEnd) && time < nextDeadlines[index]) { continue; }
            // Nor a buff that isn't renewed while on (ADR 0041).
            if (rule.NoRenew && nextStarts[index] <= time && time < nextDeadlines[index]) { continue; }
            // ADR 0052: at a blocking limit an enemy not holding the buff gains nothing while that many others hold it.
            if (rule.LimitBlocks && limits[index] != int.MaxValue && !(nextStarts[index] <= time && time < nextDeadlines[index]) &&
                holders.TryGetValue(index, out var holding) && holding.Count(marks => !ReferenceEquals(marks, this.held) && marks.Deadlines.GetValueOrDefault(index) > time) >= limits[index])
            { continue; }
            // The forced shot that spent it can't arm it again: a forced headshot kill ends disarmed (R135).
            if (nextSpent is not null && nextSpent[index] == time) { continue; }
            // Stacks being spent gain nothing while the buff spending them is on, and it starts only from off and with some (ADR 0040).
            if (rule.Kind == "stacks" && spenders.TryGetValue(rule.Key, out var spender) && time < deadlines[spender]) { continue; }
            // Nor stacks just cleared by a spending, at it (a rule before it in order has its gain cleared) and for its pause (ADR 0062).
            if (time < nextPaused[index] || clearedNow?.Contains(index) == true) { continue; }
            if (rule.SpendsStacks.Length > 0 && (time < deadlines[index] || !rule.SpendsFull && !stacks.GetValueOrDefault(rule.SpendsStacks, []).Any(expiry => expiry > time))) { continue; }
            // An enemy out of the rule's range gains it nothing (Close & Personal); a range of 0 is none.
            if (rule.Within > 0 && distance > rule.Within) { continue; }
            // Nor one no farther than a rule's beyond, or of unknown distance (ADR 0059).
            if (rule.Beyond > 0 && !(distance > rule.Beyond)) { continue; }
            var gain = rule.On == eventName ? Math.Max(1, rule.Gain) : 0;
            var alternate = -1;
            if (rule.On != eventName)
            {
                for (var candidate = 0; candidate < rule.Also.Length; candidate++)
                {
                    if (rule.Also[candidate].On != eventName) { continue; }
                    gain = rule.Also[candidate].Gain;
                    alternate = candidate;
                    break;
                }
            }
            // ADR 0074: a buff waiting for full stacks hears its stacks' also events too, so it starts on whichever fills them.
            if (gain == 0 && rule.SpendsFull && rules[fullSpent[index]].Also.Any(also => also.On == eventName)) { gain = 1; }
            // ADR 0074: a perPellet rule gains for each pellet behind the event.
            if (rule.PerPellet) { gain *= EventPellets; }
            // A shared cooldown runs from the group's latest firing, this event's included; one per type runs for the event weapon's type,
            // and a weapon without a type gains nothing.
            var type = gain != 0 && (rule.EveryPerType || rule.DifferentTypes) ? TypeOf(rule, weaponTags) : null;
            var last = nextLast[index];
            foreach (var member in cooldownGroups[index] ?? []) { last = Math.Max(last, nextLast[member]); }
            if (rule.EveryPerType) { last = type is null ? double.PositiveInfinity : lastByType.GetValueOrDefault((index, type), double.NegativeInfinity); }
            if (gain == 0 || time - last < rule.Every || time < nextLocked[index]) { continue; }
            // Versatile's swap between different weapon types: both weapons typed, and not alike.
            if (rule.DifferentTypes && (type is null || TypeOf(rule, otherWeaponTags) is not { } other || other == type)) { continue; }
            // ADR 0076 stage 3: a perEnemyWithin rule gains for each living enemy in its range with a status it takes (Chemical Agent).
            if (rule.PerEnemyWithin > 0)
            {
                var affected = AffectedEnemies?.Invoke(rule, time) ?? (!(distance > rule.PerEnemyWithin) && StatusOpens(rule, activeStatuses) ? 1 : 0);
                if (affected == 0) { continue; }
                gain *= affected;
            }
            else if (rule.WhileStatus.Length > 0 && !StatusOpens(rule, activeStatuses)) { continue; }
            if (rule.WhilePlayerStatus.Length > 0 && !PlayerStatusCounts(rule, time)) { continue; }
            // ADR 0046: only the player's own status_applied for statuses newly on, with this one among them, while no roll's flag is up.
            if (rule.WhileNewlyOn.Length > 0 && (rule.On != eventName || NewlyOnStatuses?.Contains(rule.WhileNewlyOn) != true ||
                rule.BlockedBy.Length > 0 && RollBlocked?.Invoke(rule.BlockedBy, time) == true)) { continue; }
            // ADR 0055: any of the rule's statuses among those this application newly put on, whatever its source.
            if (!rule.WhileAnyNewlyOn.IsDefaultOrEmpty && (rule.On != eventName || AppliedStatuses?.Any(rule.WhileAnyNewlyOn.Contains) != true)) { continue; }
            // Either gate opens a rule that has both (Clutch: low armor, or the post-kill flag); a closed rule neither counts nor fires.
            // A cycle's value (ADR 0041) is read at the event; with no cycle driving the key, the gate is shut.
            if (rule.WhileValue.Length > 0) { if (CycleValue?.Invoke(rule.WhileKey, time) != rule.WhileValue) { continue; } }
            else if ((rule.WhileKey.Length > 0 || rule.WhileArmorBelow > 0) &&
                !(rule.WhileKey.Length > 0 && (CountGate?.Invoke(rule.WhileKey, time) ?? gates!.Open(rule.WhileKey, rule.WhileFull)) || rule.WhileArmorBelow > 0 && (armorShare ?? 1) < rule.WhileArmorBelow))
            { continue; }
            // ADR 0069: a rounds rule hears nothing while the weapon in hand fires the rounds its whileOff names.
            if (rule.WhileOff.Length > 0 && gates?.Open(rule.WhileOff, false) == true) { continue; }
            if (rule.WhileStatAtLeast is { } statGate && !(stats?.GetValueOrDefault(statGate.Stat) >= statGate.Value)) { continue; }
            if (rule.WhileStatBelow is { } belowGate && !(stats?.GetValueOrDefault(belowGate.Stat) < belowGate.Value)) { continue; }
            // ADR 0044: another skill must be cooling at the use; without the fight's skills to ask, none is.
            if (rule.WhileOtherSkillCooling && OtherSkillCooling?.Invoke(time) != true) { continue; }
            // A chance is drawn only for an event that passes the gates; a failed draw neither counts nor fires.
            if (rule.Chance < 1 && (Roll ?? throw new SimulationException("trigger-chance-unsupported", "A rule with a chance needs the fight's chance stream"))() >= rule.Chance) { continue; }
            if (alternate >= 0 && rule.Also[alternate].Count > 0)
            {
                if (++nextAlso[index][alternate] < rule.Also[alternate].Count) { continue; }
                nextAlso[index][alternate] = 0;
            }
            // ADR 0052: a marked death gains one more for each listed skill whose damage reached the enemy since its mark's run began. The
            // validator lets only one buff held on each enemy hold the key; a mark that isn't on adds nothing.
            if (!rule.GainPerSkill.IsDefaultOrEmpty && rule.On == eventName)
            {
                var mark = onEnemy.FirstOrDefault(entry => rules[entry].Key == rule.WhileKey && rules[entry].Kind == "buff", -1);
                if (mark >= 0 && On(mark, time) && SkillsReached is { } reached) { gain += reached(rule.GainPerSkill, onSince[mark]); }
            }
            if (rule.Count > 0)
            {
                // A partial count left longer than its window has dropped off (Pummel's drop-off timer finished first).
                if (rule.CountWindow > 0 && nextCounted[index] > 0 && time - nextLastCounted[index] >= rule.CountWindow) { nextCounted[index] = 0; }
                nextLastCounted[index] = time;
                if (++nextCounted[index] < rule.Count) { continue; }
            }
            nextCounted[index] = 0;
            // ADR 0062: one waiting for full stacks starts, if they are, after all this event's gains.
            if (rule.SpendsFull) { (fullCandidates ??= []).Add(index); continue; }
            var until = rule.DurationFromStatus ? time + StatusLength(index, time) : rule.Duration == 0 ? double.PositiveInfinity : time + rule.Duration;
            if ((rule.Duration > 0 || rule.DurationFromStatus) && (!double.IsFinite(until) || until <= time))
            { throw new SimulationException("trigger-time-invalid", "Trigger expiry cannot advance time"); }
            nextLast[index] = time;
            if (rule.EveryPerType) { (typeUpdates ??= []).Add(((index, type!), time)); }
            // A rounds rule's firing is a grant the fight applies to the weapon in hand (ADR 0043), or to its slot's (ADR 0072); it holds no
            // state here. One with oneOf grants one of its kinds, each equally likely, drawn on the chance stream after the event's gates.
            if (rule.Kind == "rounds")
            {
                var kind = rule.Key;
                if (!rule.OneOf.IsDefaultOrEmpty)
                {
                    var draw = (Roll ?? throw new SimulationException("trigger-chance-unsupported", "A rule with oneOf needs the fight's chance stream"))();
                    var pick = Math.Min((int)Math.Floor(draw * (rule.OneOf.Length + 1)), rule.OneOf.Length);
                    kind = pick == 0 ? rule.Key : rule.OneOf[pick - 1];
                }
                granted.Add(new("rounds", 1, 0, time)
                {
                    Key = kind,
                    MaxMagazines = rule.MaxMagazines,
                    LessRounds = rule.LessRounds,
                    AtReloadEnd = rule.AtReloadEnd,
                    Rounds = rule.GrantRounds,
                    Slot = rule.ToSlot
                });
                continue;
            }
            refill |= rule.Refill;
            refillBoth |= rule.Refill && rule.RefillBoth;
            // A buff or ready rule's grant comes with each firing (a ready rule on cooldown never gets here).
            if (rule.Grant.Length > 0) { granted.Add(new(rule.Grant, rule.GrantAmount, rule.GrantDuration, time, rule.GrantHoldDelay) { Skill = rule.GrantSkill, Talent = rule.Talent }); }
            if (rule.Kind != "stacks")
            {
                // A run from off starts here (ADR 0046); a renewal keeps its start.
                if (!(nextStarts[index] <= time && time < nextDeadlines[index])) { (nextSince ??= (double[])onSince.Clone())[index] = time; }
                if (limits[index] != int.MaxValue) { (limitedGains ??= []).Add((index, nextStarts[index] <= time && time < nextDeadlines[index])); }
                nextDeadlines[index] = until;
                // The stacks it spends stay for its time, and go with it.
                if (rule.SpendsStacks.Length > 0) { stackUpdates[rule.SpendsStacks] = [.. stacks[rule.SpendsStacks].Where(expiry => expiry > time).Select(_ => until)]; }
                if (rule.GainAtLockoutEnd) { nextStarts[index] = double.NegativeInfinity; }
                continue;
            }
            var held = stackUpdates.GetValueOrDefault(rule.Key, stacks[rule.Key]);
            if (rule.FiringEvery > 0)
            {
                // A stretch of firing gains by its time.
                var stretch = nextFiring![index];
                var continues = time - stretch.Last <= stretch.Gap + FiringSlack;
                var due = continues ? (long)Math.Floor((time - stretch.First + FiringSlack) / rule.FiringEvery) + 1 : 1;
                var live = held.Count(expiry => expiry > time);
                nextFiring[index] = continues ? new(stretch.First, time, due, rule.FiringEvery) : new(time, time, 1, rule.FiringEvery);
                stackUpdates[rule.Key] = Losing(rule, (int)Math.Min(caps[index], live + gain * (continues ? due - stretch.Gains : 1)), time, time);
                continue;
            }
            stackUpdates[rule.Key] = Gained(rule, [.. held.Where(expiry => expiry > time)], caps[index], gain, time, until, out var purged, LossOrigin(rule, held, time, originUpdates));
            if (purged) { Array.Clear(nextAlso[index]); }
        }
        // Pool caps apply after all gains from this event, using only live stacks.
        foreach (var members in pools.Values)
        {
            var total = members.Sum(index => (long)stackUpdates.GetValueOrDefault(rules[index].Key, stacks[rules[index].Key]).Count(expiry => expiry > time));
            if (total < rules[members[0]].PoolMax) { continue; }
            foreach (var index in members)
            {
                if (rules[index].Bank.Length > 0)
                { bankUpdates[rules[index].Bank] = stackUpdates.GetValueOrDefault(rules[index].Key, stacks[rules[index].Key]).Count(expiry => expiry > time); }
                stackUpdates[rules[index].Key] = [];
                nextCounted[index] = 0;
                Array.Clear(nextAlso[index]);
            }
        }
        // ADR 0062: a buff waiting for full stacks starts on the event that fills them (its gates passed above), and holds them for its time.
        foreach (var index in fullCandidates ?? [])
        {
            var rule = rules[index];
            List<double> live = [.. stackUpdates.GetValueOrDefault(rule.SpendsStacks, stacks[rule.SpendsStacks]).Where(expiry => expiry > time)];
            if (live.Count < caps[fullSpent[index]]) { continue; }
            var until = time + rule.Duration;
            if (!double.IsFinite(until) || until <= time) { throw new SimulationException("trigger-time-invalid", "Trigger expiry cannot advance time"); }
            nextLast[index] = time;
            (nextSince ??= (double[])onSince.Clone())[index] = time;
            nextDeadlines[index] = until;
            stackUpdates[rule.SpendsStacks] = [.. live.Select(_ => until)];
        }
        // Integrate only keys whose deadlines change; ordinary events do not scan live stack lists.
        var changedBooleans = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < rules.Length; index++)
        { if ((nextDeadlines[index] != deadlines[index] || nextStarts[index] != starts[index]) && rules[index].Kind != "stacks") { changedBooleans.Add(rules[index].Key); } }
        foreach (var key in changedBooleans)
        {
            activeSeconds[key] = activeSeconds.GetValueOrDefault(key) + BooleanInterval(key, booleanOwners[key], time);
            measuredAt[key] = time;
        }
        foreach (var key in stackUpdates.Keys)
        {
            activeSeconds[key] = activeSeconds.GetValueOrDefault(key) + StackActiveInterval(key, stacks[key], time);
            stackSeconds[key] = stackSeconds.GetValueOrDefault(key) + StackInterval(key, stacks[key], time);
            measuredAt[key] = time;
        }
        MeasureAny(time);
        Advance(time);
        nextDeadlines.CopyTo(deadlines, 0);
        if (!ReferenceEquals(nextStarts, starts)) { nextStarts.CopyTo(starts, 0); }
        nextSince?.CopyTo(onSince, 0);
        nextLast.CopyTo(lastTriggered, 0);
        nextSpent?.CopyTo(spentForcing!, 0);
        nextFiring?.CopyTo(firing!, 0);
        nextLocked.CopyTo(lockedUntil, 0);
        if (!ReferenceEquals(nextPaused, pausedUntil)) { nextPaused.CopyTo(pausedUntil, 0); }
        foreach (var (key, value) in bankUpdates) { banks[key] = value; }
        grants.AddRange(granted);
        nextCounted.CopyTo(counted, 0);
        nextLastCounted.CopyTo(lastCounted, 0);
        for (var index = 0; index < nextAlso.Length; index++) { nextAlso[index].CopyTo(alsoCounted[index], 0); }
        foreach (var (key, values) in stackUpdates) { stacks[key] = values; }
        foreach (var (key, origin) in originUpdates) { lossOrigins[key] = origin; }
        RefillsBoth = refillBoth;
        foreach (var (key, at) in typeUpdates ?? []) { lastByType[key] = at; }
        // ADR 0042: a limited buff gained on an enemy not holding it takes it off the one that gained it first when the cap is reached (R181). A
        // renewal keeps its place; a gain after the enemy's own ran out, or after another took it off, is a new one.
        foreach (var (index, renewal) in limitedGains ?? [])
        {
            if (!holders.TryGetValue(index, out var list)) { holders[index] = list = []; }
            list.RemoveAll(marks => !ReferenceEquals(marks, held) && !(marks.Deadlines.GetValueOrDefault(index) > time));
            var at = list.FindIndex(marks => ReferenceEquals(marks, held));
            if (at >= 0 && renewal) { continue; }
            if (at >= 0) { list.RemoveAt(at); }
            while (list.Count >= limits[index])
            {
                list[0].Deadlines[index] = 0;
                list.RemoveAt(0);
            }
            list.Add(held);
        }
        return refill;
    }

    // A skill slot's copy of a rule for the skill used is keyed "key@slot" (ADR 0045); its key in a skill's read is the part before.
    private static string SkillBase(string key) => key.IndexOf('@', StringComparison.Ordinal) is var at and >= 0 ? key[..at] : key;

    /// <summary>
    /// A skill slot's read (ADR 0045): the state with each bonus for the skill used that this slot holds now on, as its plain key. A read.
    /// </summary>
    public ImmutableDictionary<string, string> SkillContext(ImmutableDictionary<string, string> state, string skillSlot, double time)
    {
        ArgumentNullException.ThrowIfNull(state);
        foreach (var (key, owners) in booleanOwners)
        {
            if (!rules[owners[0]].ForSkillUsed || !key.EndsWith("@" + skillSlot, StringComparison.Ordinal)) { continue; }
            if (owners.Any(index => On(index, time))) { state = state.SetItem(SkillBase(key), "true"); }
        }
        return state;
    }

    /// <summary>When a key's buff now on ends, or null when it's off. A read.</summary>
    public double? EndOf(string key, double time) =>
        booleanOwners.TryGetValue(key, out var owners) && owners.Any(index => On(index, time)) ? owners.Max(index => deadlines[index]) : null;

    /// <summary>The rounds keys (ADR 0043), which the fight turns on and off.</summary>
    public IEnumerable<string> RoundsKeys => roundsSince.Keys;

    /// <summary>
    /// Whether the weapon in hand has rounds of this key from now (ADR 0043): its key is on while it does, in <see cref="Context"/>,
    /// <see cref="Gates"/> and <see cref="Measure"/>. A read's clock: it doesn't move the event clock.
    /// </summary>
    public void SetRounds(string key, bool on, double time)
    {
        CheckTime(time);
        if (!roundsSince.TryGetValue(key, out var since)) { throw new ArgumentException("Unknown rounds key", nameof(key)); }
        if (on == !double.IsNaN(since)) { return; }
        if (on) { roundsSince[key] = time; return; }
        activeSeconds[key] = activeSeconds.GetValueOrDefault(key) + Math.Max(0, time - since);
        roundsSince[key] = double.NaN;
    }

    /// <summary>Grants from stacks cleared since the last call, in event order; the caller applies them to the player or shield.</summary>
    public ImmutableArray<TriggerGrant> TakeGrants()
    {
        if (grants.Count == 0) { return []; }
        var taken = grants.ToImmutableArray();
        grants.Clear();
        return taken;
    }

    /// <summary>
    /// Driven keys override supplied assumptions both before activation and after expiration.
    /// A read: it never moves the event clock, so a later event may still fire at an earlier time.
    /// </summary>
    public ImmutableDictionary<string, string> Context(ImmutableDictionary<string, string> assumptions, double time)
    {
        ArgumentNullException.ThrowIfNull(assumptions);
        CheckTime(time);
        observed = Math.Max(observed, time);
        var result = assumptions.ToBuilder();
        foreach (var (key, owners) in booleanOwners)
        {
            // A bonus for the skill used (ADR 0045) is off in the player's state, the user's setting too; only its slot's skill read has it.
            if (rules[owners[0]].ForSkillUsed)
            {
                result.Remove(key);
                result.Remove(SkillBase(key));
                continue;
            }
            // A factor reads it on each enemy (ADR 0046: a status's; ADR 0061: all the player's damage), never the player's state.
            if (HiddenKeys.Contains(key))
            {
                result.Remove(key);
                continue;
            }
            if (owners.Any(index => On(index, time))) { result[key] = "true"; }
            else { result.Remove(key); }
        }
        foreach (var (key, values) in stacks)
        { result[key] = values.Count(expiry => time < expiry).ToString(CultureInfo.InvariantCulture); }
        foreach (var (key, value) in banks) { result[key] = value.ToString(CultureInfo.InvariantCulture); }
        // ADR 0061: on in the player's state while any enemy holds the mark, whichever is being shot.
        foreach (var index in anyRules)
        {
            if (HolderWindows(index).Any(window => window.From <= time && time < window.To)) { result[rules[index].AnyKey] = "true"; }
            else { result.Remove(rules[index].AnyKey); }
        }
        foreach (var (key, since) in roundsSince)
        {
            if (double.IsNaN(since)) { result.Remove(key); }
            else { result[key] = "true"; }
        }
        return result.ToImmutable();
    }

    private static double StatGrant(SimTriggerDefinition rule, IReadOnlyDictionary<string, double> stats)
    {
        var most = SimTriggerDefinition.MaximumGrantAmount(rule.Grant);
        if (rule.Grant is "" or "armor_kit_refund" || rule.GrantAmount != 0 || !stats.TryGetValue(rule.GrantAmountStat, out var amount) || !double.IsFinite(amount) || amount <= 0 || amount > most)
        { throw new SimulationException("trigger-unsupported", $"grantAmountStat {rule.GrantAmountStat} needs a rule without a grantAmount and a value above 0 up to {most}"); }
        return amount;
    }

    // ADR 0046: a durationFromStatus rule lasts its status's run on the enemy shot, times one plus its bonus.
    private double StatusLength(int index, double time)
    {
        var rule = rules[index];
        var left = StatusLeft?.Invoke(rule.WhileNewlyOn, time) ??
            throw new SimulationException("trigger-time-invalid", $"durationFromStatus needs {rule.WhileNewlyOn} running on the enemy");
        if (double.IsNaN(statusLengthFactors[index])) { throw new SimulationException("trigger-unsupported", $"durationBonusStat {rule.DurationBonusStat} needs the build's stats"); }
        return left * statusLengthFactors[index];
    }

    private static double StatusLengthFactor(SimTriggerDefinition rule, IReadOnlyDictionary<string, double> stats)
    {
        if (!stats.TryGetValue(rule.DurationBonusStat, out var bonus) || !double.IsFinite(bonus) || bonus < 0 || bonus > 10)
        { throw new SimulationException("trigger-unsupported", $"durationBonusStat {rule.DurationBonusStat} needs a value from 0 to 10"); }
        return 1 + bonus;
    }

    private static double StatEvery(SimTriggerDefinition rule, IReadOnlyDictionary<string, double> stats)
    {
        if (rule.Every != 0 || !stats.TryGetValue(rule.EveryStat, out var every) || !double.IsFinite(every) || every <= 0 || every > 600)
        { throw new SimulationException("trigger-unsupported", $"everyStat {rule.EveryStat} needs a rule without an every and a value above 0 up to 600"); }
        return every;
    }

    private static double StatDuration(SimTriggerDefinition rule, IReadOnlyDictionary<string, double> durations)
    {
        if (rule.Duration != 0 || !durations.TryGetValue(rule.DurationStat, out var duration) || !double.IsFinite(duration) || duration <= 0 || duration > 600)
        { throw new SimulationException("trigger-unsupported", $"durationStat {rule.DurationStat} needs a rule without a duration and a value above 0 up to 600"); }
        return duration;
    }

    // ADR 0080: the ticks of counts' losses up to this time. Between events a count only falls, so taking them late changes nothing.
    private void LoseCounts(double time)
    {
        for (var index = 0; index < rules.Length; index++)
        {
            if (rules[index].CountLoss is not { } loss) { continue; }
            var due = (long)Math.Floor(time / loss.Every + 1e-9);
            if (due <= lossTicks[index]) { continue; }
            // The ticks before the pause's end are lost with it, from the first not yet taken: a use settles those before it.
            var spared = Math.Clamp((long)Math.Ceiling(lossPaused[index] / loss.Every - 1e-9) - 1 - lossTicks[index], 0, due - lossTicks[index]);
            counted[index] = Math.Max(0, counted[index] - Math.Min(counted[index], checked((due - lossTicks[index] - spared) * loss.Amount)));
            lossTicks[index] = due;
        }
    }

    /// <summary>A skill was used: a count whose loss names it stops losing for its pause (ADR 0080: Apex Engine).</summary>
    public void SkillUsed(string skill, double time)
    {
        if (!rules.Any(rule => rule.CountLoss is { Pause: > 0 } loss && loss.Skills.Contains(skill))) { return; }
        LoseCounts(time);
        for (var index = 0; index < rules.Length; index++)
        {
            if (rules[index].CountLoss is { Pause: > 0 } loss && loss.Skills.Contains(skill)) { lossPaused[index] = Math.Max(lossPaused[index], time + loss.Pause); }
        }
    }

    /// <summary>The live stacks of a stacks rule's key.</summary>
    public int StacksOn(string key, double time) => stacks.TryGetValue(key, out var values) ? values.Count(expiry => time < expiry) : 0;

    /// <summary>The keys active at this time, as <see cref="Context"/> reads them, and the stack keys at their cap. A read.</summary>
    public TriggerGates Gates(double time)
    {
        CheckTime(time);
        observed = Math.Max(observed, time);
        var active = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        var full = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        foreach (var (key, owners) in booleanOwners)
        { if (!rules[owners[0]].ForSkillUsed && !HiddenKeys.Contains(key) && owners.Any(index => On(index, time))) { active.Add(key); } }
        for (var index = 0; index < rules.Length; index++)
        {
            if (rules[index].Kind != "stacks") { continue; }
            var live = stacks[rules[index].Key].Count(expiry => time < expiry);
            if (live > 0) { active.Add(rules[index].Key); }
            if (live >= caps[index]) { full.Add(rules[index].Key); }
        }
        if (MarkedKey?.Invoke(time) is { Length: > 0 } marked) { active.Add(marked); }
        foreach (var (key, since) in roundsSince) { if (!double.IsNaN(since)) { active.Add(key); } }
        return new(active.ToImmutable(), full.ToImmutable());
    }

    public ResolvedBuild Resolve(CompiledPackExpressions pack, BuildSnapshot build,
        ImmutableDictionary<string, string> assumptions, double time)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(build);
        if (build.PackId != pack.Pack.ID) { throw new SimulationException("pack-mismatch", "The build belongs to another pack"); }
        ValidatePack(pack);
        return BuildResolver.Resolve(pack, build, Context(assumptions, time));
    }

    /// <summary>Rules and the inputs they drive never change during a run, so callers check them once.</summary>
    public void ValidatePack(CompiledPackExpressions pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        foreach (var rule in rules)
        {
            if (!pack.Pack.Simulation.Triggers.Contains(rule) || !(rule.Kind != "stacks" ? TriggerInputs.IsTrueOnly(pack.Pack.Selectors.FirstOrDefault(selector => selector.ID == rule.Key))
                : pack.Pack.NumericContextInputs.Any(input => input.ID == rule.Key && input.Min == 0 && input.Step == 1 && input.Max >= rule.HighestMax)))
            { throw new SimulationException("trigger-pack-mismatch", "Rules and driven boolean/numeric inputs must belong to the resolved pack"); }
            // A bank holds the rule's live stacks at the cap, which can be up to the rule's own max.
            if (rule.Bank.Length > 0 && !pack.Pack.NumericContextInputs.Any(input => input.ID == rule.Bank && input.Min == 0 && input.Step == 1 && input.Max >= rule.Max))
            { throw new SimulationException("trigger-pack-mismatch", "A bank key must be a whole-number input that holds the rule's max stacks"); }
        }
    }

    /// <summary>Measures each driven key through time without committing the read.
    /// Boolean seconds follow Context (including ready/lockout polarity); stack seconds integrate live counts.</summary>
    public ImmutableDictionary<string, TimedTriggerDuration> Measure(double time)
    {
        CheckTime(time);
        var result = ImmutableDictionary.CreateBuilder<string, TimedTriggerDuration>(StringComparer.Ordinal);
        foreach (var (key, owners) in booleanOwners)
        { result[key] = new(activeSeconds.GetValueOrDefault(key) + BooleanInterval(key, owners, time), null); }
        foreach (var (key, values) in stacks)
        {
            result[key] = new(activeSeconds.GetValueOrDefault(key) + StackActiveInterval(key, values, time),
                stackSeconds.GetValueOrDefault(key) + StackInterval(key, values, time));
        }
        foreach (var (key, since) in roundsSince)
        { result[key] = new(activeSeconds.GetValueOrDefault(key) + (double.IsNaN(since) ? 0 : Math.Max(0, time - since)), null); }
        foreach (var index in anyRules) { result[rules[index].AnyKey] = new(activeSeconds.GetValueOrDefault(rules[index].AnyKey) + AnyInterval(index, time), null); }
        return result.ToImmutable();
    }

    // ADR 0061: the windows the enemies holding a limited buff hold it in; the enemy held now is read live, as its stored marks are stale.
    private IEnumerable<(double From, double To)> HolderWindows(int index)
    {
        if (!holders.TryGetValue(index, out var list)) { yield break; }
        foreach (var marks in list)
        {
            yield return ReferenceEquals(marks, held) ? (Math.Max(onSince[index], starts[index]), deadlines[index]) :
                (marks.Since.GetValueOrDefault(index), marks.Deadlines.GetValueOrDefault(index));
        }
    }

    // How long since its last measure an anyKey has been on: the holders' windows, joined.
    private double AnyInterval(int index, double time)
    {
        var since = measuredAt.GetValueOrDefault(rules[index].AnyKey);
        var total = 0.0;
        var reach = double.NegativeInfinity;
        foreach (var (from, to) in HolderWindows(index).Select(window => (From: Math.Max(since, window.From), To: Math.Min(time, window.To)))
            .Where(window => window.To > window.From).OrderBy(window => window.From))
        {
            var begin = Math.Max(from, reach);
            if (to > begin) { total += to - begin; }
            reach = Math.Max(reach, to);
        }
        return total;
    }

    // Settles each anyKey's time on up to now, before its holders change.
    private void MeasureAny(double time)
    {
        foreach (var index in anyRules)
        {
            var key = rules[index].AnyKey;
            activeSeconds[key] = activeSeconds.GetValueOrDefault(key) + AnyInterval(index, time);
            measuredAt[key] = time;
        }
    }

    /// <summary>
    /// The fight's group has changed (ADR 0061): a limited buff with endsWithGate whose count gate is now shut ends at once on every enemy holding
    /// it (Ostracize's mark with one enemy left). An event's clock.
    /// </summary>
    public void EndShut(double time)
    {
        if (shutRules.Length == 0) { return; }
        CheckTime(time);
        var shut = shutRules.Where(index => CountGate?.Invoke(rules[index].WhileKey, time) == false).ToArray();
        if (shut.Length == 0) { return; }
        MeasureAny(time);
        foreach (var index in shut)
        {
            var key = rules[index].Key;
            if (On(index, time))
            {
                activeSeconds[key] = activeSeconds.GetValueOrDefault(key) + BooleanInterval(key, booleanOwners[key], time);
                measuredAt[key] = time;
                deadlines[index] = time;
            }
            if (!holders.TryGetValue(index, out var list)) { continue; }
            foreach (var marks in list.Where(marks => !ReferenceEquals(marks, held) && marks.Deadlines.GetValueOrDefault(index) > time)) { marks.Deadlines[index] = time; }
            list.Clear();
        }
        Advance(time);
    }

    private double BooleanInterval(string key, List<int> owners, double time)
    {
        var since = measuredAt.GetValueOrDefault(key);
        if (rules[owners[0]].Kind == "buff")
        {
            // With every window started by the last measure (the common case), the latest deadline since then, computed as before.
            if (owners.All(index => starts[index] <= since)) { return Math.Max(0, Math.Min(time, owners.Max(index => deadlines[index])) - since); }
            // Otherwise the owners' windows, joined (a gain scheduled at a lockout's end, ADR 0019).
            var windows = owners.Select(index => (From: Math.Max(since, starts[index]), To: Math.Min(time, deadlines[index]))).Where(window => window.To > window.From)
                .OrderBy(window => window.From).ToArray();
            var total = 0.0;
            var reach = double.NegativeInfinity;
            foreach (var (from, to) in windows)
            {
                var begin = Math.Max(from, reach);
                if (to > begin) { total += to - begin; }
                reach = Math.Max(reach, to);
            }
            return total;
        }
        return Math.Max(0, time - Math.Max(since, owners.Min(index => deadlines[index])));
    }

    private double StackActiveInterval(string key, List<double> values, double time) =>
        Math.Max(0, Math.Min(time, values.DefaultIfEmpty(0).Max()) - measuredAt.GetValueOrDefault(key));

    private double StackInterval(string key, List<double> values, double time) =>
        values.Sum(until => Math.Max(0, Math.Min(time, until) - measuredAt.GetValueOrDefault(key)));

    // An event may land before an earlier read's time, so it restarts the read watermark at the event.
    private void Advance(double time)
    {
        clock = time;
        observed = time;
    }

    private void CheckTime(double time)
    {
        if (!double.IsFinite(time) || time < clock) { throw new ArgumentOutOfRangeException(nameof(time), "Trigger time must be finite and monotonic"); }
    }
}

/// <summary>A forced hit (ADR 0023): always a headshot, maybe critical, and maybe every landed pellet of the shot.</summary>
public readonly record struct ForcedShot(bool Critical, bool WholeShot);
