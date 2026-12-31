using System.Collections.Immutable;
using System.Text;
using CharacterPlanner.Core.Packs.Wire;

namespace CharacterPlanner.Core.Packs;

public sealed record PackWriteOptions
{
    /// <summary>provenance.md content; when set it is written and hashed into the manifest.</summary>
    public ReadOnlyMemory<byte>? Provenance { get; init; }
    /// <summary>The assets directory digest (<see cref="PackFiles.DirectoryDigest"/>); omitted when empty.</summary>
    public string AssetsSha256 { get; init; } = "";
}

/// <summary>
/// Writes a domain pack as v2 files: UTF-8, LF, two-space indentation and stable ordering, so equal
/// packs give identical bytes. Repeated item slot lists and upgrades become shared templates.
/// </summary>
public static class PackWriter
{
    public static ImmutableSortedDictionary<string, ReadOnlyMemory<byte>> Write(GamePack pack, PackWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(pack);
        options ??= new();
        var files = ImmutableSortedDictionary.CreateBuilder<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        files[PackFiles.Rules] = WireJson.Serialize(Rules(pack));
        files[PackFiles.Simulation] = WireJson.Serialize(Simulation(pack.Simulation));
        files[PackFiles.Presentation] = WireJson.Serialize(Presentation(pack.Presentation));
        files[PackFiles.ShareCodes] = WireJson.Serialize(new ShareCodesWire
        {
            LegacyOrder = new()
            {
                Slots = [.. pack.LegacyShareOrder.Slots],
                Stats = Optional(pack.LegacyShareOrder.Stats),
                Scenarios = Optional(pack.LegacyShareOrder.Scenarios),
                PassiveSkills = Optional(pack.LegacyShareOrder.PassiveSkills)
            }
        });
        if (options.Provenance is { } provenance) { files[PackFiles.Provenance] = provenance.ToArray(); }
        var hashes = new Dictionary<string, FileHashWire>(StringComparer.Ordinal);
        foreach (var (name, bytes) in files) { hashes[name] = new() { Sha256 = PackFiles.Sha256(bytes.Span), Bytes = bytes.Length }; }
        files[PackFiles.Manifest] = WireJson.Serialize(new ManifestWire
        {
            SchemaVersion = PackManifest.CurrentSchemaVersion,
            Id = pack.ID,
            Name = pack.Name,
            Version = pack.Version,
            GameVersion = pack.GameVersion,
            Description = Optional(pack.Description),
            Capabilities = [.. pack.Capabilities],
            Files = hashes,
            AssetsSha256 = Optional(options.AssetsSha256)
        });
        return files.ToImmutable();
    }

    private static string? Optional(string value) => value.Length == 0 ? null : value;
    private static bool? Optional(bool value) => value ? true : null;
    private static long? Optional(long value) => value == 0 ? null : value;
    private static double? Optional(double value) => value == 0 ? null : value;
    private static List<string>? Optional(ImmutableArray<string> values) => values.IsDefaultOrEmpty ? null : [.. values];

    // Maps are written in ordinal key order so output never depends on hash order.
    private static Dictionary<string, TValue>? Sorted<TSource, TValue>(IEnumerable<KeyValuePair<string, TSource>>? values, Func<TSource, TValue> map)
    {
        if (values is null || !values.Any()) { return null; }
        var result = new Dictionary<string, TValue>(StringComparer.Ordinal);
        foreach (var (key, value) in values.OrderBy(pair => pair.Key, StringComparer.Ordinal)) { result[key] = map(value); }
        return result;
    }

    private static List<ModifierWire> Modifiers(ImmutableArray<StatModifier> values) => [.. values.Select(modifier => new ModifierWire
    {
        Stat = modifier.Stat,
        Op = modifier.Op,
        Value = modifier.Value,
        When = Optional(modifier.When),
        // An empty map is kept (and rejected by validation) rather than silently dropped.
        Requires = modifier.RequiresContext is null ? null : Sorted(modifier.RequiresContext, value => value) ?? new Dictionary<string, string>(StringComparer.Ordinal),
        WhileHolstered = Optional(modifier.WhileHolstered)
    })];

    private static List<ModifierWire>? OptionalModifiers(ImmutableArray<StatModifier> values) => values.IsDefaultOrEmpty ? null : Modifiers(values);

    private static RulesWire Rules(GamePack pack)
    {
        var templates = new TemplateNamer();
        var items = pack.Items.Select(item => new ItemWire
        {
            Id = item.ID,
            Name = item.Name,
            Description = Optional(item.Description),
            Slot = item.Slot,
            Tags = Optional(item.Tags),
            Weapon = item.Weapon.IsDefaultOrEmpty ? null : [.. item.Weapon.Select(stat => new KeyValuePair<string, double>(stat.Stat, stat.Value))],
            Modifiers = OptionalModifiers(item.Modifiers),
            AttributeSlots = item.AttributeSlots.IsDefaultOrEmpty ? null : templates.AttributeSlots.Name(item.Slot, [.. item.AttributeSlots.Select(slot => new AttributeSlotWire
            {
                Id = slot.ID,
                Name = slot.Name,
                Choices = [.. slot.Choices.Select(choice => new AttributeChoiceWire { Attribute = choice.AttributeID, Min = choice.Min, Max = choice.Max, Step = choice.Step, CountStat = Optional(choice.CountStat) })]
            })]),
            ModSlots = item.ModSlots.IsDefaultOrEmpty ? null : templates.ModSlots.Name(item.Slot, [.. item.ModSlots.Select(slot => new ChoiceSlotWire
            { Id = slot.ID, Name = slot.Name, Choices = [.. slot.Choices] })]),
            TalentSlots = item.TalentSlots.IsDefaultOrEmpty ? null : templates.TalentSlots.Name(item.Slot, [.. item.TalentSlots.Select(slot => new ChoiceSlotWire
            { Id = slot.ID, Name = slot.Name, Choices = [.. slot.Choices] })]),
            Upgrade = item.Upgrade is not { } upgrade ? null : templates.Upgrades.Name(item.Slot, new UpgradeWire
            { Name = upgrade.Name, Description = Optional(upgrade.Description), MaxRank = upgrade.MaxRank, ModifiersPerRank = Modifiers(upgrade.ModifiersPerRank) })
        }).ToList();
        return new()
        {
            Level = pack.Level,
            Stats = [.. pack.Stats.Select(stat => new StatWire
            {
                Id = stat.ID, Name = stat.Name, ShortName = Optional(stat.ShortName), Description = Optional(stat.Description),
                Format = stat.Format, Formula = stat.Formula, Min = stat.Min, Max = stat.Max
            })],
            Curves = Sorted(pack.Curves, points => points.Select(point => new[] { point.X, point.Y }).ToList()),
            Selectors = NullIfEmpty(pack.Selectors.Select(selector => new SelectorWire
            {
                Id = selector.ID,
                Name = selector.Name,
                Values = [.. selector.Values],
                Section = Optional(selector.Section),
                Description = Optional(selector.Description),
                Default = Optional(selector.Default)
            })),
            NumericInputs = NullIfEmpty(pack.NumericContextInputs.Select(input => new NumericInputWire
            {
                Id = input.ID,
                Name = input.Name,
                Description = Optional(input.Description),
                Min = input.Min,
                Max = input.Max,
                Step = input.Step == 1 ? null : input.Step,
                Default = input.Default,
                Global = Optional(input.Global),
                Options = input.Options.IsDefaultOrEmpty ? null : [.. input.Options.Select(option => new NumericOptionWire { Value = option.Value, Label = option.Label })],
                Group = Optional(input.Group),
                GroupName = Optional(input.GroupName),
                Section = Optional(input.Section)
            })),
            BuildOutputs = NullIfEmpty(pack.BuildOutputs.Select(output => new BuildOutputWire
            { Id = output.ID, Name = output.Name, Description = Optional(output.Description), Format = output.Format, Formula = output.Formula })),
            Attributes = NullIfEmpty(pack.Attributes.Select(attribute => new AttributeWire
            {
                Id = attribute.ID,
                Name = attribute.Name,
                Stat = attribute.Stat,
                Min = attribute.Min,
                Max = attribute.Max,
                Step = attribute.Step,
                Format = attribute.Format,
                Category = Optional(attribute.Category),
                Core = Optional(attribute.Core),
                Prototype = attribute.PrototypeMax is { } max ? new AttributePrototypeWire { Max = max, Min = attribute.PrototypeMin } : null,
                CountStat = Optional(attribute.CountStat)
            })),
            Templates = templates.Wire(),
            Slots = [.. pack.Slots.Select(slot => new SlotWire { Id = slot.ID, Name = slot.Name, Accepts = Optional(slot.Accepts), Weapon = Optional(slot.Weapon) })],
            EquipmentLimits = NullIfEmpty(pack.EquipmentLimits.Select(limit => new EquipmentLimitWire
            { Id = limit.ID, Name = limit.Name, Tag = limit.Tag, Slots = [.. limit.Slots], Maximum = limit.Maximum })),
            Items = items,
            Mods = NullIfEmpty(pack.Mods.Select(mod => new ModWire
            {
                Id = mod.ID,
                Name = mod.Name,
                Description = Optional(mod.Description),
                Modifiers = OptionalModifiers(mod.Modifiers),
                RollAttribute = Optional(mod.RollAttributeID)
            })),
            Talents = NullIfEmpty(pack.Talents.Select(talent => new TalentWire
            {
                Id = talent.ID,
                Name = talent.Name,
                Description = Optional(talent.Description),
                Modifiers = OptionalModifiers(talent.Modifiers),
                ModeledBySets = Optional(talent.ModeledBySets),
                SetPieceCredit = Optional(talent.SetPieceCredit),
                CopiesTalent = talent.CopiesTalent is { } copy ? new TalentCopyWire
                {
                    From = copy.From,
                    To = copy.To,
                    SameTagPrefix = Optional(copy.SameTagPrefix),
                    ExcludeTags = Optional(copy.ExcludeTags),
                    ExcludeTalents = Optional(copy.ExcludeTalents)
                } : null,
                AllyEffects = AllyEffects(talent.AllyEffects),
                Coverage = talent.Coverage is { } coverage ? new TalentCoverageWire
                { Status = coverage.Status, Omits = Optional(coverage.Omits), Evidence = coverage.Evidence, SettleBy = Optional(coverage.SettleBy) } : null
            })),
            Sets = NullIfEmpty(pack.Sets.Select(set => new SetWire
            {
                Id = set.ID,
                Name = set.Name,
                Description = Optional(set.Description),
                Items = [.. set.Items],
                Bonuses = [.. set.Bonuses.Select(bonus => new SetBonusWire { Pieces = bonus.Pieces, Modifiers = Modifiers(bonus.Modifiers) })]
            })),
            Prototype = pack.Prototype is { } prototype ? new PrototypeWire
            {
                Slots = [.. prototype.Slots],
                ExcludeTags = Optional(prototype.ExcludeTags),
                CountStat = Optional(prototype.CountStat),
                NormalizeInput = Optional(prototype.NormalizeInput),
                Augments = NullIfEmpty(prototype.Augments.Select(augment => new AugmentWire
                {
                    Id = augment.ID,
                    Name = augment.Name,
                    Description = Optional(augment.Description),
                    Stat = augment.Stat,
                    Base = augment.Base,
                    PerLevel = augment.PerLevel,
                    Levels = augment.Levels
                }))
            } : null,
            AccountUpgrades = NullIfEmpty(pack.AccountUpgrades.Select(upgrade => new AccountUpgradeWire
            {
                Id = upgrade.ID,
                Name = upgrade.Name,
                Description = Optional(upgrade.Description),
                MaxRank = upgrade.MaxRank,
                EffectCap = upgrade.EffectCap,
                ModifiersPerRank = Modifiers(upgrade.ModifiersPerRank)
            })),
            SkillSlots = NullIfEmpty(pack.ActiveSkillSlots.Select(slot => new SkillSlotWire { Id = slot.ID, Name = slot.Name, Choices = [.. slot.Choices] })),
            Skills = NullIfEmpty(pack.ActiveSkills.Select(Skill)),
            Specializations = NullIfEmpty(pack.Specializations.Select(Specialization)),
            RenamedIds = Sorted(pack.RenamedIds, ids => Sorted(ids, id => id) ?? new Dictionary<string, string>(StringComparer.Ordinal))
        };
    }

    private static List<T>? NullIfEmpty<T>(IEnumerable<T> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : list;
    }

    private static SkillWire Skill(ActiveSkillDefinition skill) => new()
    {
        Id = skill.ID,
        Name = skill.Name,
        Description = Optional(skill.Description),
        Family = Optional(skill.Family),
        Modifiers = OptionalModifiers(skill.Modifiers),
        Upgrade = skill.Upgrade is { } upgrade ? new SkillUpgradeWire { Name = upgrade.Name, Description = Optional(upgrade.Description), MaxRank = upgrade.MaxRank } : null,
        ModSlots = NullIfEmpty(skill.ModSlots.Select(slot => new SkillModSlotWire
        {
            Id = slot.ID,
            Name = slot.Name,
            Choices = [.. slot.Choices.Select(choice => new SkillModWire
            {
                Id = choice.ID, Name = choice.Name, Description = Optional(choice.Description), Input = choice.Input, Min = choice.Min, Max = choice.Max,
                Step = choice.Step, Format = choice.Format, StatName = Optional(choice.StatName)
            })]
        })),
        PreviewOutputs = NullIfEmpty(skill.PreviewOutputs.Select(output => new PreviewOutputWire
        {
            Id = output.ID,
            Name = output.Name,
            Description = Optional(output.Description),
            Format = output.Format,
            Formula = output.Formula,
            When = Optional(output.When),
            Kind = Optional(output.Kind),
            Headline = Optional(output.Headline)
        }))
    };

    private static SpecializationWire Specialization(SpecializationDefinition specialization) => new()
    {
        Id = specialization.ID,
        Name = specialization.Name,
        Description = Optional(specialization.Description),
        Modifiers = OptionalModifiers(specialization.Modifiers),
        Budgets = NullIfEmpty(specialization.Budgets.Select(budget => new BudgetWire
        { Id = budget.ID, Name = budget.Name, Points = budget.Points, ParentId = Optional(budget.ParentID) })),
        Nodes = NullIfEmpty(specialization.Nodes.Select(node => new NodeWire
        {
            Id = node.ID,
            Name = node.Name,
            Description = Optional(node.Description),
            BudgetId = node.BudgetID,
            Cost = Optional(node.Cost),
            Tier = Optional(node.Tier),
            Prerequisites = Optional(node.Prerequisites),
            Modifiers = OptionalModifiers(node.Modifiers),
            AllyEffects = AllyEffects(node.AllyEffects)
        }))
    };

    private static List<AllyEffectWire>? AllyEffects(ImmutableArray<AllyEffect> effects) => NullIfEmpty(effects.Select(effect => new AllyEffectWire
    { Id = effect.ID, Stack = effect.Stack, Name = effect.Name, Description = Optional(effect.Description), Modifiers = Modifiers(effect.Modifiers) }));

    private static SimulationWire Simulation(SimulationRules simulation) => new()
    {
        Triggers = NullIfEmpty(simulation.Triggers.Select(trigger => new TriggerWire
        {
            Talent = trigger.Talent,
            Key = trigger.Key,
            On = Optional(trigger.On),
            Kind = trigger.Kind,
            Duration = Optional(trigger.Duration),
            Max = Optional(trigger.Max),
            Refresh = Optional(trigger.Refresh),
            FromFirstGain = Optional(trigger.FromFirstGain),
            RefillOnSwap = Optional(trigger.RefillOnSwap),
            SpendsStacks = Optional(trigger.SpendsStacks),
            SpendsFull = Optional(trigger.SpendsFull),
            PerPellet = Optional(trigger.PerPellet),
            AnyEnemy = Optional(trigger.AnyEnemy),
            PerEnemyWithin = Optional(trigger.PerEnemyWithin),
            ClearsOnConsume = Optional(trigger.ClearsOnConsume),
            ClearPause = Optional(trigger.ClearPause),
            StartFull = Optional(trigger.StartFull),
            ConsumeOne = Optional(trigger.ConsumeOne),
            RefillAtEnd = Optional(trigger.RefillAtEnd),
            Every = Optional(trigger.Every),
            EveryGroup = Optional(trigger.EveryGroup),
            Chance = trigger.Chance == 1 ? null : trigger.Chance,
            Requires = trigger.RequiresContext is null ? null : Sorted(trigger.RequiresContext, value => value) ?? new Dictionary<string, string>(StringComparer.Ordinal),
            CooldownFromEnd = Optional(trigger.CooldownFromEnd),
            ResetOn = Optional(trigger.ResetOn),
            AlsoResetOn = Optional(trigger.AlsoResetOn),
            ConsumeOn = Optional(trigger.ConsumeOn),
            Phases = NullIfEmpty(trigger.Phases.Select(phase => new PhaseWire { Until = phase.Until, Value = phase.Value })),
            Percent = Optional(trigger.Percent),
            Within = Optional(trigger.Within),
            Beyond = Optional(trigger.Beyond),
            Count = Optional(trigger.Count),
            Refill = trigger.Refill ? new RefillWire(true, trigger.RefillBoth) : null,
            Gain = Optional(trigger.Gain),
            Also = NullIfEmpty(trigger.Also.Select(gain => new GainWire { On = gain.On, Gain = Optional(gain.Gain), Count = Optional(gain.Count) })),
            Decay = Optional(trigger.Decay),
            AtLeast = Optional(trigger.AtLeast),
            Purge = Optional(trigger.Purge),
            Status = Optional(trigger.Status),
            ApplyOnHit = Optional(trigger.ApplyOnHit),
            OnStatuses = Optional(trigger.OnStatuses),
            ChanceStat = Optional(trigger.ChanceStat),
            ApplyNow = Optional(trigger.ApplyNow),
            BlockFor = trigger.BlockFor == 0 ? null : trigger.BlockFor,
            WhileNewlyOn = Optional(trigger.WhileNewlyOn),
            WhileAnyNewlyOn = Optional(trigger.WhileAnyNewlyOn),
            FromSkill = Optional(trigger.FromSkill),
            DurationFromStatus = Optional(trigger.DurationFromStatus),
            DurationBonusStat = Optional(trigger.DurationBonusStat),
            BlockedBy = Optional(trigger.BlockedBy),
            GainWhileHolstered = Optional(trigger.GainWhileHolstered),
            WhileStatus = Optional(trigger.WhileStatus),
            PrimeHolstered = Optional(trigger.PrimeHolstered),
            ShareCopies = Optional(trigger.ShareCopies),
            WeaponTypes = Optional(trigger.WeaponTypes),
            DifferentTypes = Optional(trigger.DifferentTypes),
            EveryPerType = Optional(trigger.EveryPerType),
            AssumeWithoutDistance = Optional(trigger.AssumeWithoutDistance),
            LockoutAlways = Optional(trigger.LockoutAlways),
            GainAtLockoutEnd = Optional(trigger.GainAtLockoutEnd),
            WhilePlayerStatus = Optional(trigger.WhilePlayerStatus),
            AnyStatusExcept = Optional(trigger.AnyStatusExcept),
            Pool = Optional(trigger.Pool),
            PoolMax = Optional(trigger.PoolMax),
            CancelOn = Optional(trigger.CancelOn),
            CancelFor = Optional(trigger.CancelFor),
            RefreshOn = Optional(trigger.RefreshOn),
            CutOn = Optional(trigger.CutOn),
            CutGap = Optional(trigger.CutGap),
            Bank = Optional(trigger.Bank),
            ClearGrant = Optional(trigger.ClearGrant),
            ClearAmount = Optional(trigger.ClearAmount),
            ClearDuration = Optional(trigger.ClearDuration),
            WeaponTags = Optional(trigger.WeaponTags),
            ForceHeadshot = Optional(trigger.ForceHeadshot),
            ForceCritical = Optional(trigger.ForceCritical),
            ForceWholeShot = Optional(trigger.ForceWholeShot),
            Grant = Optional(trigger.Grant),
            GrantAmount = Optional(trigger.GrantAmount),
            GrantDuration = Optional(trigger.GrantDuration),
            GrantInstances = Optional(trigger.GrantInstances),
            GrantHoldDelay = Optional(trigger.GrantHoldDelay),
            GrantSkill = Optional(trigger.GrantSkill),
            GrantAmountStat = Optional(trigger.GrantAmountStat),
            ActiveAfter = Optional(trigger.ActiveAfter),
            CountWindow = Optional(trigger.CountWindow),
            CountLoss = trigger.CountLoss is { } lost ? new CountLossWire { Amount = lost.Amount, Every = lost.Every, Skills = NullIfEmpty(lost.Skills), WithTwo = lost.WithTwo, Pause = Optional(lost.Pause) } : null,
            MaxMagazine = Optional(trigger.MaxMagazine),
            MaxWith = trigger.MaxWith is { } raised ? new StackMaxWire { Talent = raised.Talent, Max = raised.Max } : null,
            Loss = NullIfEmpty(trigger.Loss.Select(row => new StackLossWire { Above = row.Above, Amount = row.Amount })),
            LossEvery = Optional(trigger.LossEvery),
            FiringEvery = Optional(trigger.FiringEvery),
            MaxMagazines = Optional(trigger.MaxMagazines),
            WhileOff = Optional(trigger.WhileOff),
            AtReloadEnd = Optional(trigger.AtReloadEnd),
            LessRounds = Optional(trigger.LessRounds),
            GrantRounds = Optional(trigger.GrantRounds),
            ToSlot = Optional(trigger.ToSlot),
            OneOf = Optional(trigger.OneOf),
            WhileKey = Optional(trigger.WhileKey),
            WhileFull = Optional(trigger.WhileFull),
            WhileValue = Optional(trigger.WhileValue),
            ScaleStat = Optional(trigger.ScaleStat),
            NoRenew = Optional(trigger.NoRenew),
            LimitStat = Optional(trigger.LimitStat),
            LimitBlocks = Optional(trigger.LimitBlocks),
            AnyKey = Optional(trigger.AnyKey),
            EndsWithGate = Optional(trigger.EndsWithGate),
            LossFromRise = Optional(trigger.LossFromRise),
            WhileArmorBelow = Optional(trigger.WhileArmorBelow),
            WhileStatAtLeast = trigger.WhileStatAtLeast is { } gate ? new StatGateWire { Stat = gate.Stat, Value = gate.Value } : null,
            WhileStatBelow = trigger.WhileStatBelow is { } below ? new StatGateWire { Stat = below.Stat, Value = below.Value } : null,
            DurationStat = Optional(trigger.DurationStat),
            EveryStat = Optional(trigger.EveryStat),
            WhileOtherSkillCooling = Optional(trigger.WhileOtherSkillCooling),
            GainPerSkill = Optional(trigger.GainPerSkill),
            NotSkills = Optional(trigger.NotSkills),
            NotTicksOf = Optional(trigger.NotTicksOf),
            OnlySkills = Optional(trigger.OnlySkills),
            KitKind = Optional(trigger.KitKind),
            ForSkillUsed = Optional(trigger.ForSkillUsed)
        })),
        Skills = NullIfEmpty(simulation.Skills.Select(skill => new SimSkillWire
        {
            Skill = skill.Skill,
            Rate = Optional(skill.Rate),
            Window = Optional(skill.Window),
            Cooldown = Optional(skill.Cooldown),
            Impact = Optional(skill.Impact),
            CooldownFromEnd = Optional(skill.CooldownFromEnd),
            Impacts = Optional(skill.Impacts),
            ImpactInterval = Optional(skill.ImpactInterval),
            Area = Optional(skill.Area),
            AreaFull = Optional(skill.AreaFull),
            AreaEdge = Optional(skill.AreaEdge),
            ImpactSpacing = Optional(skill.ImpactSpacing),
            ImpactsWithin = Optional(skill.ImpactsWithin),
            Lasts = Optional(skill.Lasts),
            Capacity = Optional(skill.Capacity),
            FullEnd = Optional(skill.FullEnd),
            ControlStatus = Optional(skill.ControlStatus),
            AreaFromPlayer = Optional(skill.AreaFromPlayer),
            Shield = Optional(skill.Shield),
            Regeneration = Optional(skill.Regeneration),
            Weapons = Optional(skill.Weapons),
            ExcludeTags = Optional(skill.ExcludeTags),
            Status = Optional(skill.Status),
            RateArmorBonus = Optional(skill.RateArmorBonus),
            RateRead = Optional(skill.RateRead),
            Stock = Optional(skill.Stock),
            StockInterval = Optional(skill.StockInterval),
            StatusRate = Optional(skill.StatusRate),
            StatusWindow = Optional(skill.StatusWindow),
            StatusArmorBonus = Optional(skill.StatusArmorBonus),
            Requires = skill.RequiresContext is null ? null : Sorted(skill.RequiresContext, value => value) ?? new Dictionary<string, string>(StringComparer.Ordinal),
            Targets = Optional(skill.Targets),
            ImpactRepair = Optional(skill.ImpactRepair),
            EndDelay = Optional(skill.EndDelay),
            RepairDelay = Optional(skill.RepairDelay),
            UseArmorBelow = Optional(skill.UseArmorBelow),
            Repair = Optional(skill.Repair),
            RepairEvery = Optional(skill.RepairEvery),
            RepairLag = Optional(skill.RepairLag),
            RepairBelow = Optional(skill.RepairBelow),
            RepairCount = Optional(skill.RepairCount),
            RepairCloud = Optional(skill.RepairCloud),
            ChargeFor = Optional(skill.ChargeFor),
            ChargeSkills = Optional(skill.ChargeSkills),
            Refresh = Optional(skill.Refresh),
            DecoyHealth = Optional(skill.DecoyHealth),
            Zones = skill.Zones is { } zones
                ? new SkillZonesWire { Count = Optional(zones.Count), Health = Optional(zones.Health), Factor = Optional(zones.Factor), Share = Optional(zones.Share), Multiplier = Optional(zones.Multiplier), Key = Optional(zones.Key) }
                : null,
            Revive = skill.Revive is { } revive
                ? new SkillReviveWire
                {
                    Armor = Optional(revive.Armor),
                    Seconds = Optional(revive.Seconds),
                    PoolShare = Optional(revive.PoolShare),
                    DamageTaken = Optional(revive.DamageTaken),
                    BleedSeconds = Optional(revive.BleedSeconds),
                    ImmuneSeconds = Optional(revive.ImmuneSeconds),
                    EndAfter = Optional(revive.EndAfter)
                }
                : null,
            HolsteredEvery = Optional(skill.HolsteredEvery),
            HolsteredLag = Optional(skill.HolsteredLag),
            ArmorOnly = Optional(skill.ArmorOnly),
            ImpactDelay = Optional(skill.ImpactDelay),
            FarImpactDelay = Optional(skill.FarImpactDelay),
            FarFrom = Optional(skill.FarFrom),
            CooldownAfter = Optional(skill.CooldownAfter),
            KillChance = Optional(skill.KillChance),
            KillProfiles = skill.KillProfiles.IsDefaultOrEmpty ? null : [.. skill.KillProfiles],
            KillDelay = Optional(skill.KillDelay),
            TargetFactor = Optional(skill.TargetFactor)
        })),
        StatusDamage = NullIfEmpty(simulation.StatusDamage.Select(damage => new StatusDamageWire
        {
            Status = damage.Status,
            Tick = damage.Tick,
            Period = damage.Period,
            TickOnApply = Optional(damage.TickOnApply),
            ArmorBonus = Optional(damage.ArmorBonus),
            DurationBonus = Optional(damage.DurationBonus),
            TakenFactor = damage.TakenFactor is { } factor ? new TakenFactorWire { Key = factor.Key, Stat = factor.Stat, ArmorOnly = factor.ArmorOnly ? true : null } : null
        })),
        TalentDamage = NullIfEmpty(simulation.TalentDamage.Select(damage => new TalentDamageWire
        {
            Talent = damage.Talent,
            On = damage.On,
            Total = damage.Total,
            Duration = damage.Duration,
            Period = damage.Period,
            MaxStacks = damage.MaxStacks == 1 ? null : damage.MaxStacks,
            EveryEnemy = Optional(damage.EveryEnemy)
        })),
        PassOns = NullIfEmpty(simulation.PassOns.Select(passOn => new PassOnWire { Talent = passOn.Talent, Within = Optional(passOn.Within), WithinStat = Optional(passOn.WithinStat), Status = Optional(passOn.Status), Share = Optional(passOn.Share), ShareStat = Optional(passOn.ShareStat), To = Optional(passOn.To), SkillStatuses = Optional(passOn.SkillStatuses) })),
        Spreads = NullIfEmpty(simulation.Spreads.Select(spread => new SpreadWire
        {
            Talent = spread.Talent,
            Within = spread.Within,
            Every = Optional(spread.Every),
            SkillStatuses = Optional(spread.SkillStatuses),
            FromSkill = Optional(spread.FromSkill),
            WithinStat = Optional(spread.WithinStat),
            Repeat = Optional(spread.Repeat)
        })),
        Shares = NullIfEmpty(simulation.Shares.Select(share => new ShareWire { Talent = share.Talent, On = share.On, Key = share.Key, Share = share.Share })),
        Redirects = NullIfEmpty(simulation.Redirects.Select(redirect => new RedirectWire { Talent = redirect.Talent, Share = redirect.Share, Within = redirect.Within })),
        SkillsAside = NullIfEmpty(simulation.SkillsAside.Select(aside => new SkillAsideWire { Skill = aside.Skill, Why = aside.Why })),
        ChargedShots = NullIfEmpty(simulation.ChargedShots.Select(row => new ChargedShotWire { Talent = row.Talent, Bonus = row.Bonus, Seconds = row.Seconds })),
        MarkStacks = NullIfEmpty(simulation.MarkStacks.Select(row => new MarkStackWire
        {
            Talent = row.Talent,
            Active = row.Active,
            Max = row.Max,
            Seconds = row.Seconds,
            Tiers = [.. row.Tiers.Select(tier => new MarkStackTierWire { From = tier.From, Status = tier.Status })],
            ReachAt = row.ReachAt == 0 ? null : row.ReachAt,
            Within = Optional(row.Within)
        })),
        SelfStatuses = NullIfEmpty(simulation.SelfStatuses.Select(row => new SelfStatusWire
        {
            Talent = row.Talent,
            Stacks = row.Stacks,
            Status = row.Status,
            Delay = row.Delay,
            Seconds = row.Seconds,
            Period = row.Period,
            Share = row.Share
        })),
        ShieldImmunities = NullIfEmpty(simulation.ShieldImmunities.Select(row => new ShieldImmunityWire { Talent = row.Talent, Duration = row.Duration, Every = row.Every })),
        DamageDelays = NullIfEmpty(simulation.DamageDelays.Select(row => new DamageDelayWire
        {
            Talent = row.Talent,
            Seconds = row.Seconds,
            Base = row.Base,
            BodyShot = row.BodyShot,
            Headshot = row.Headshot,
            Max = row.Max,
            Kills = row.Kills,
            ReloadCut = row.ReloadCut
        })),
        StatusCycles = NullIfEmpty(simulation.StatusCycles.Select(row => new StatusCycleWire
        {
            Talent = row.Talent,
            Pellets = row.Pellets,
            Steps = [.. row.Steps.Select(step => new StatusCycleStepWire { Hit = step.Hit, Status = step.Status, Base = step.Base, Scaled = step.Scaled })],
            Key = row.Key,
            KeyHit = row.KeyHit,
            LastHit = row.LastHit,
            Seconds = row.Seconds
        })),
        Primers = NullIfEmpty(simulation.Primers.Select(row => new PrimerWire
        {
            Talent = row.Talent,
            Damage = row.Damage,
            ArmorShare = row.ArmorShare,
            ArmorDamage = row.ArmorDamage,
            Max = row.Max,
            DoubleAt = row.DoubleAt,
            Seconds = row.Seconds
        })),
        StatusCopies = NullIfEmpty(simulation.StatusCopies.Select(row => new StatusCopyWire { Talent = row.Talent, Share = row.Share, Seconds = row.Seconds, Statuses = [.. row.Statuses] })),
        HitResistanceCuts = NullIfEmpty(simulation.HitResistanceCuts.Select(row => new HitResistanceCutWire
        {
            Talent = row.Talent,
            Status = row.Status,
            Cut = row.Cut,
            Seconds = row.Seconds
        })),
        NextHitBonuses = NullIfEmpty(simulation.NextHitBonuses.Select(bonus => new NextHitBonusWire
        {
            Talent = bonus.Talent,
            Share = bonus.Share,
            Cap = bonus.Cap,
            Window = bonus.Window
        })),
        Alternations = NullIfEmpty(simulation.Alternations.Select(entry => new AlternationWire { Talent = entry.Talent, Range = entry.Range, Threshold = entry.Threshold, Lockout = entry.Lockout })),
        HeadshotCycles = NullIfEmpty(simulation.HeadshotCycles.Select(cycle => new HeadshotCycleWire
        {
            Talent = cycle.Talent,
            WeaponTag = cycle.WeaponTag,
            Key = cycle.Key,
            Repair = cycle.Repair,
            BonusArmorCap = cycle.BonusArmorCap,
            Allowance = cycle.Allowance,
            KillFrom = cycle.KillFrom
        })),
        Pools = NullIfEmpty(simulation.Pools.Select(pool => new PoolWire
        {
            Talent = pool.Talent,
            Key = pool.Key,
            WeaponTags = [.. pool.WeaponTags],
            Count = pool.Count,
            SkipAfterGrant = Optional(pool.SkipAfterGrant),
            Rolls = [.. pool.Rolls.Select(roll => new PoolRollWire { Weight = roll.Weight, Shots = roll.Shots })],
            Max = pool.Max,
            Duration = pool.Duration
        })),
        CoverStacks = NullIfEmpty(simulation.CoverStacks.Select(row => new CoverStacksWire
        {
            Talent = row.Talent,
            Key = row.Key,
            GainIn = row.GainIn,
            Gain = row.Gain,
            Max = row.Max,
            Loss = Optional(row.Loss),
            Spend = Optional(row.Spend),
            RepairPerStack = Optional(row.RepairPerStack),
            OpenKey = Optional(row.OpenKey)
        })),
        ArmorPasses = NullIfEmpty(simulation.ArmorPasses.Select(row => new ArmorPassWire { Talent = row.Talent, Key = row.Key, Every = row.Every })),
        TargetCounts = NullIfEmpty(simulation.TargetCounts.Select(row => new TargetCountWire { Talent = row.Talent, Key = row.Key, DecoyKey = row.DecoyKey.Length == 0 ? null : row.DecoyKey, Every = row.Every, Max = row.Max, Radius = row.Radius })),
        SkillStacks = NullIfEmpty(simulation.SkillStacks.Select(row => new SkillStacksWire { Talent = row.Talent, Key = row.Key, Slot = row.Slot, Every = row.Every, Max = row.Max })),
        BonusArmorStacks = NullIfEmpty(simulation.BonusArmorStacks.Select(row => new BonusArmorStacksWire { Talent = row.Talent, Key = row.Key, Every = row.Every, Max = row.Max })),
        RepairStacks = NullIfEmpty(simulation.RepairStacks.Select(row => new RepairStacksWire { Talent = row.Talent, Key = row.Key, Start = row.Start, Every = row.Every, Max = row.Max })),
        SkillDamageRepairs = NullIfEmpty(simulation.SkillDamageRepairs.Select(row => new SkillDamageRepairWire
        {
            Talent = row.Talent,
            Share = row.Share,
            Every = row.Every,
            BonusArmorCap = row.BonusArmorCap.Length == 0 ? null : row.BonusArmorCap,
            Except = NullIfEmpty(row.Except)
        })),
        SwapStacks = NullIfEmpty(simulation.SwapStacks.Select(row => new SwapStacksWire { Talent = row.Talent, Key = row.Key, Max = row.Max, Duration = row.Duration })),
        TakenFactors = NullIfEmpty(simulation.TakenFactors.Select(row => new TakenFactorWire { Key = row.Key, Stat = row.Stat, ArmorOnly = row.ArmorOnly ? true : null })),
        TargetTiers = NullIfEmpty(simulation.TargetTiers.Select(row => new TargetTierWire
        {
            Profile = row.Profile,
            Tiers = [.. row.Tiers.Select(share => new TierShareWire { Tier = share.Tier, Share = share.Share })]
        })),
        TierKeys = NullIfEmpty(simulation.TierKeys.Select(row => new TierKeyWire { Talent = row.Talent, Key = row.Key, Pick = row.Pick })),
        RoamingMarks = NullIfEmpty(simulation.RoamingMarks.Select(row => new RoamingMarkWire
        {
            Talent = row.Talent,
            Key = row.Key,
            Factor = row.Factor,
            CritKey = row.CritKey,
            Near = row.Near,
            Far = row.Far,
            CritSeconds = row.CritSeconds,
            SameDelay = row.SameDelay,
            RemoveDelay = row.RemoveDelay,
            Retry = row.Retry
        })),
        SwapCycles = NullIfEmpty(simulation.SwapCycles.Select(row => new SwapCycleWire { Talent = row.Talent, Key = row.Key, Values = [.. row.Values], Slots = [.. row.Slots], Duration = row.Duration, Refill = row.Refill.Length > 0 ? row.Refill : null })),
        DecoyDraws = NullIfEmpty(simulation.DecoyDraws.Select(row => new DecoyDrawWire { Talent = row.Talent, Key = row.Key })),
        SkillsIdle = NullIfEmpty(simulation.SkillsIdle.Select(row => new SkillsIdleWire { Talent = row.Talent, Key = row.Key })),
        CoverTimers = NullIfEmpty(simulation.CoverTimers.Select(row => new CoverTimerWire { Talent = row.Talent, Key = row.Key, After = row.After, Linger = row.Linger })),
        SkillAgents = NullIfEmpty(simulation.SkillAgents.Select(row => new SkillAgentsWire
        {
            Talent = row.Talent,
            Key = row.Key,
            Linger = row.Linger,
            Cut = row.Cut,
            Agents = [.. row.Agents.Select(agent => new SkillAgentWire { Skill = agent.Skill, Seconds = agent.Seconds })]
        })),
        SkillExplosions = NullIfEmpty(simulation.SkillExplosions.Select(row => new SkillExplosionWire
        {
            Talent = row.Talent,
            Agents = [.. row.Agents.Select(agent => new SkillAgentWire { Skill = agent.Skill, Seconds = agent.Seconds })],
            Amount = row.Amount,
            Delay = row.Delay,
            Within = row.Within,
            Full = row.Full == 0 ? null : row.Full,
            Edge = row.Edge == 1 ? null : row.Edge,
            Beyond = row.Beyond == 0 ? null : row.Beyond,
            Every = row.Every == 0 ? null : row.Every,
            LockoutSkills = NullIfEmpty(row.LockoutSkills),
            Lockout = row.Lockout == 0 ? null : row.Lockout,
            ReceiverFactor = Optional(row.ReceiverFactor)
        })),
        Grenades = NullIfEmpty(simulation.Grenades.Select(row => new GrenadeWire
        {
            Id = row.Id,
            Name = row.Name,
            Damage = Optional(row.Damage),
            ReceiverFactor = Optional(row.ReceiverFactor),
            ArmorStat = row.ArmorStat.Length == 0 ? null : row.ArmorStat,
            Within = row.Within,
            Full = row.Full == 0 ? null : row.Full,
            Edge = row.Edge == 1 ? null : row.Edge,
            RadiusStat = row.RadiusStat.Length == 0 ? null : row.RadiusStat,
            Fuse = row.Fuse,
            Throw = row.Throw,
            Ready = row.Ready,
            Capacity = row.Capacity,
            CapacityStat = row.CapacityStat.Length == 0 ? null : row.CapacityStat,
            Statuses = NullIfEmpty(row.Statuses.Select(entry => new HitStatusEntryWire { Status = entry.Status, Duration = entry.Duration })),
            LeavesOut = Optional(row.LeavesOut),
            Scatter = row.Scatter is { } scatter ? new GrenadeScatterWire
            {
                Off = scatter.Off == 0 ? null : scatter.Off,
                Pieces = [.. scatter.Pieces.Select(piece => new GrenadePieceWire { XFrom = piece.XFrom, XTo = piece.XTo, YFrom = piece.YFrom, YTo = piece.YTo })],
                Delays = [.. scatter.Delays]
            } : null
        })),
        GrenadeRefills = NullIfEmpty(simulation.GrenadeRefills.Select(row => new GrenadeRefillWire
        {
            Talent = row.Talent,
            On = row.On,
            Every = row.Every == 0 ? null : row.Every,
            Below = row.Below == 0 ? null : row.Below,
            Lockout = row.Lockout == 0 ? null : row.Lockout
        })),
        GrenadeFireworks = NullIfEmpty(simulation.GrenadeFireworks.Select(row => new GrenadeFireworksWire
        {
            Talent = row.Talent,
            Grenades = [.. row.Grenades],
            Hits = row.Hits,
            Others = row.Others,
            Within = row.Within,
            DelayFrom = row.DelayFrom,
            DelayTo = row.DelayTo
        })),
        GrenadeExtraHits = NullIfEmpty(simulation.GrenadeExtraHits.Select(row => new GrenadeExtraHitWire
        {
            Talent = row.Talent,
            Share = row.Share,
            Delay = row.Delay,
            Most = row.Most == 0 ? null : row.Most,
            Key = row.Key.Length == 0 ? null : row.Key
        })),
        HitEchoes = NullIfEmpty(simulation.HitEchoes.Select(row => new HitEchoWire { Augment = row.Augment, ChanceStat = row.ChanceStat })),
        ShotRefills = NullIfEmpty(simulation.ShotRefills.Select(row => new ShotRefillWire { Augment = row.Augment, ChanceStat = row.ChanceStat, Rounds = row.Rounds })),
        HitCooldownCuts = NullIfEmpty(simulation.HitCooldownCuts.Select(row => new HitCooldownCutWire { Augment = row.Augment, ChanceStat = row.ChanceStat, Seconds = row.Seconds })),
        HitStatuses = NullIfEmpty(simulation.HitStatuses.Select(row => new HitStatusWire
        {
            Augment = row.Augment,
            ChanceStat = row.ChanceStat,
            Every = row.Every,
            Statuses = [.. row.Statuses.Select(entry => new HitStatusEntryWire { Status = entry.Status, Duration = entry.Duration })]
        })),
        TakenCuts = NullIfEmpty(simulation.TakenCuts.Select(row => new TakenCutWire
        {
            Augment = row.Augment,
            ChanceStat = row.ChanceStat,
            Factor = row.Factor,
            FactorStat = Optional(row.FactorStat),
            Duration = row.Duration,
            Every = row.Every == 0 ? null : row.Every,
            Lockout = row.Lockout == 0 ? null : row.Lockout
        })),
        SkillDamageHeals = NullIfEmpty(simulation.SkillDamageHeals.Select(row => new SkillDamageHealWire
        {
            Augment = row.Augment,
            Share = row.Share,
            Except = NullIfEmpty(row.Except),
            Agents = NullIfEmpty(row.Agents),
            AgentDelay = row.AgentDelay == 0 ? null : row.AgentDelay
        })),
        SkillClocks = NullIfEmpty(simulation.SkillClocks.Select(row => new SkillClockWire { Talent = row.Talent, Key = row.Key, Every = row.Every, Max = row.Max, Hold = row.Hold, Slots = [.. row.Slots] })),
        Traps = NullIfEmpty(simulation.Traps.Select(trap => new TrapWire
        {
            Talent = trap.Talent,
            TagAfter = trap.TagAfter,
            MaxTags = trap.MaxTags,
            Status = trap.Status,
            StatusDuration = trap.StatusDuration,
            Every = Optional(trap.Every),
            Cut = Optional(trap.Cut)
        })),
        Blasts = NullIfEmpty(simulation.Blasts.Select(blast => new BlastWire { Talent = blast.Talent, On = blast.On, Amount = Optional(blast.Amount), Mark = Optional(blast.Mark), Within = Optional(blast.Within), WithinStat = Optional(blast.WithinStat), Status = Optional(blast.Status), StatusDuration = Optional(blast.StatusDuration), FixedDuration = Optional(blast.FixedDuration), TargetWithin = Optional(blast.TargetWithin), WeaponOnly = Optional(blast.WeaponOnly), WhileKeys = Optional(blast.WhileKeys), AmountFromVictim = Optional(blast.AmountFromVictim), VictimArmorShare = Optional(blast.VictimArmorShare), ReceiverFactor = Optional(blast.ReceiverFactor), OnTarget = Optional(blast.OnTarget) })),
        DistanceDefaults = NullIfEmpty(simulation.DistanceDefaults.Select(entry => new DistanceDefaultWire
        {
            Input = entry.Input,
            Bands = [.. entry.Bands.Select(band => new DistanceBandWire { UpTo = band.UpTo, Value = band.Value })]
        })),
        IncomingDefaults = NullIfEmpty(simulation.IncomingDefaults.Select(entry => new IncomingDefaultWire { Input = entry.Input, Value = entry.Value })),
        EnemyStatuses = NullIfEmpty(simulation.EnemyStatuses.Select(entry => new EnemyStatusWire
        {
            Target = entry.Target,
            Status = entry.Status,
            Duration = entry.Duration,
            Tick = Optional(entry.Tick),
            Period = Optional(entry.Period),
            TickOnApply = Optional(entry.TickOnApply),
            Resistances = Optional(entry.Resistances),
            MinDuration = Optional(entry.MinDuration)
        })),
        ArmorKit = simulation.ArmorKit is { } kit ? new ArmorKitWire
        {
            Repair = kit.Repair,
            UseSeconds = kit.UseSeconds,
            ExtendSeconds = kit.ExtendSeconds,
            MaxUseSeconds = kit.MaxUseSeconds,
            ReplacedBySpecializations = Optional(kit.ReplacedBySpecializations),
            ReplacedByTalents = Optional(kit.ReplacedByTalents),
            Abilities = kit.Abilities.IsDefaultOrEmpty ? null : [.. kit.Abilities.Select(ability => new KitAbilityWire { Talent = ability.Talent, Cooldown = ability.Cooldown })],
            Instant = kit.Instant is { } instant ? new InstantKitWire { Repair = instant.Repair, Cooldown = instant.Cooldown } : null,
            OverTime = NullIfEmpty(kit.OverTime.Select(row => new KitRepairWire
            { Node = row.Node, Armor = Optional(row.Armor), Health = Optional(row.Health), Seconds = row.Seconds, Period = row.Period, Bonus = Optional(row.Bonus) }))
        } : null,
        BodyParts = simulation.BodyParts is { } parts
            ? new BodyPartsWire { ArmShare = parts.ArmShare, LegShare = parts.LegShare, ArmDamage = parts.ArmDamage, LegDamage = parts.LegDamage }
            : null,
        StatusResistance = NullIfEmpty(simulation.StatusResistance.Select(row => new StatusResistanceWire { Status = row.Status, Stat = row.Stat }))
    };

    // Icon groups outside PresentationIcons.Groups have no place in the file; validation rejects them.
    private static PresentationWire Presentation(PackPresentation presentation)
    {
        Dictionary<string, string>? Icons(string group) => Sorted(presentation.Icons.GetValueOrDefault(group), id => id);
        var icons = new IconsWire
        {
            Slots = Icons(PresentationIcons.Slots),
            Talents = Icons(PresentationIcons.Talents),
            Skills = Icons(PresentationIcons.Skills),
            Specializations = Icons(PresentationIcons.Specializations),
            Nodes = Icons(PresentationIcons.Nodes)
        };
        var hasIcons = icons.Slots is not null || icons.Talents is not null || icons.Skills is not null || icons.Specializations is not null || icons.Nodes is not null;
        var artwork = new ArtworkWire
        {
            Sources = NullIfEmpty(presentation.ArtworkSources.Select(source => new ArtworkSourceWire
            {
                Id = source.ID,
                Name = source.Name,
                Url = Optional(source.URL),
                Attribution = Optional(source.Attribution),
                License = Optional(source.License),
                Notes = Optional(source.Notes)
            })),
            Assets = NullIfEmpty(presentation.ArtworkAssets.Select(asset => new ArtworkAssetWire
            { Id = asset.ID, Path = asset.Path, Kind = asset.Kind, Sha256 = asset.SHA256, SourceId = asset.SourceID }))
        };
        return new()
        {
            Theme = presentation.Theme is { } theme ? new ThemeWire
            {
                Primary = Optional(theme.Primary),
                Background = Optional(theme.Background),
                Variant = Optional(theme.Variant),
                Colors = Sorted(theme.Colors, color => color)
            } : null,
            Layout = presentation.Layout is { } layout ? new LayoutWire
            {
                SlotGroups = NullIfEmpty(layout.SlotGroups.Select(group => new SlotGroupWire
                {
                    Name = group.Name,
                    Slots = [.. group.Slots],
                    CountAttributes = Optional(group.CountAttributes),
                    Columns = Optional(group.Columns),
                    CompareStats = Optional(group.CompareStats)
                })),
                Headline = NullIfEmpty(layout.Headline.Select(entry => new HeadlineWire
                {
                    Stat = Optional(entry.Stat),
                    BuildOutput = Optional(entry.BuildOutput),
                    SkillRates = Optional(entry.SkillRates),
                    Label = Optional(entry.Label),
                    Conditional = Optional(entry.Conditional),
                    Unavailable = Optional(entry.Unavailable),
                    LowerIsBetter = Optional(entry.LowerIsBetter)
                })),
                Summary = NullIfEmpty(layout.Summary.Select(group => new SummaryGroupWire
                { Name = group.Name, Stats = Optional(group.Stats), Conditional = Optional(group.Conditional) })),
                AssumptionSections = NullIfEmpty(layout.AssumptionSections.Select(section => new AssumptionSectionWire { Name = section.Name, Default = Optional(section.Default) })),
                AttributeCategories = NullIfEmpty(layout.AttributeCategories.Select(category => new AttributeCategoryWire { Id = category.ID, Name = category.Name, Color = category.Color })),
                Rarities = NullIfEmpty(layout.Rarities.Select(rarity => new RarityWire
                { Id = rarity.ID, Name = rarity.Name, Color = rarity.Color, Tags = Optional(rarity.Tags), TagPrefixes = Optional(rarity.TagPrefixes) })),
                Prototype = layout.Prototype is { } prototype ? new PrototypeLayoutWire { Name = prototype.Name, Color = prototype.Color } : null
            } : null,
            Icons = hasIcons ? icons : null,
            SpecializationImages = Sorted(presentation.SpecializationImages, image => image),
            ItemArt = Sorted(presentation.ItemArt, art => new ItemArtWire { Image = Optional(art.Image), Icon = Optional(art.Icon) }),
            Artwork = artwork.Sources is null && artwork.Assets is null ? null : artwork
        };
    }

    /// <summary>
    /// Deduplicates by structural equality (the template's own JSON). A new template is named
    /// "&lt;slot of the first item using it&gt;_&lt;n&gt;", numbered per slot and kind in item order.
    /// </summary>
    private sealed class TemplateNamer
    {
        public Kind<List<AttributeSlotWire>> AttributeSlots { get; } = new();
        public Kind<List<ChoiceSlotWire>> ModSlots { get; } = new();
        public Kind<List<ChoiceSlotWire>> TalentSlots { get; } = new();
        public Kind<UpgradeWire> Upgrades { get; } = new();

        public TemplatesWire? Wire()
        {
            var templates = new TemplatesWire
            {
                AttributeSlots = AttributeSlots.Definitions(),
                ModSlots = ModSlots.Definitions(),
                TalentSlots = TalentSlots.Definitions(),
                Upgrades = Upgrades.Definitions()
            };
            return templates.AttributeSlots is null && templates.ModSlots is null && templates.TalentSlots is null && templates.Upgrades is null ? null : templates;
        }

        public sealed class Kind<T>
        {
            private readonly Dictionary<string, string> byContent = new(StringComparer.Ordinal);
            private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);
            private readonly List<KeyValuePair<string, T>> definitions = [];

            public string Name(string slot, T definition)
            {
                var content = Encoding.UTF8.GetString(WireJson.Serialize(definition));
                if (byContent.TryGetValue(content, out var name)) { return name; }
                var prefix = PackIds.IsSlug(slot) ? slot : "template";
                var count = counts[prefix] = counts.GetValueOrDefault(prefix) + 1;
                name = $"{prefix}_{count}";
                byContent[content] = name;
                definitions.Add(new(name, definition));
                return name;
            }

            // First-use order, which is deterministic and keeps related templates together.
            public Dictionary<string, T>? Definitions() => definitions.Count == 0 ? null : definitions.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        }
    }
}
