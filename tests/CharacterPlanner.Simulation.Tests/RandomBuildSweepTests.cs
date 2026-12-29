using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    // Most fights with these refuse, so a build picking them freely would seldom fight.
    private protected static readonly ImmutableHashSet<string> Refused = ["augment_echo", "augment_paradox"];
}

/// <summary>
/// Random whole builds in random fights, on the committed pack: whatever the build and options, a fight gives a sane result or refuses,
/// and never ends with any other error. Each case is its seed's alone, so a failure names the seed to run again. RANDOM_SWEEP_FROM and
/// RANDOM_SWEEP_COUNT choose other seeds, for a longer sweep.
/// </summary>
public sealed class RandomBuildSweepTests : FightTests
{
    private sealed class Draw(int seed)
    {
        private readonly Random random = new(seed);
        public bool Chance(double chance) => random.NextDouble() < chance;
        public T Of<T>(params ReadOnlySpan<T> choices) => choices[random.Next(choices.Length)];
        public T From<T>(IReadOnlyList<T> choices) => choices[random.Next(choices.Count)];
        public int Whole(int from, int below) => random.Next(from, below);
        public double Fraction() => random.NextDouble();
    }

    private static BuildSnapshot RandomBuild(GamePack game, Draw draw)
    {
        var build = BuildSnapshot.Create(game);
        var set = draw.Chance(0.6) ? draw.From(game.Sets).ID : "";
        var exotics = new HashSet<bool>();
        foreach (var slot in game.Slots)
        {
            if (slot.ID != "primary_weapon" && draw.Chance(0.1)) { continue; }
            var choices = game.Items.Where(item => item.Slot == slot.ID).ToArray();
            // A set's own pieces, or a weapon with a name, come up often enough to meet their rules.
            var liked = choices.Where(item => slot.Weapon ? item.Tags.Contains("named") || item.Tags.Contains("exotic") : item.Tags.Any(tag => set.Length > 0 && tag.EndsWith(set, StringComparison.Ordinal))).ToArray();
            var item = draw.From(liked.Length > 0 && draw.Chance(slot.Weapon ? 0.4 : 0.75) ? liked : choices);
            // One exotic weapon and one exotic piece of gear.
            if (item.Tags.Contains("exotic") && !exotics.Add(slot.Weapon)) { item = draw.From(choices.Where(other => !other.Tags.Contains("exotic")).ToArray()); }
            build = build.WithEquipment(slot.ID, item.ID);
            var prototype = PrototypeRules.Eligible(game, item, slot.ID) && draw.Chance(0.2);
            if (prototype)
            {
                var augment = draw.From(game.Prototype!.Augments.Where(entry => !Refused.Contains(entry.ID)).ToArray());
                build = build.WithPrototype(slot.ID, new(item.ID, augment.ID, draw.Whole(1, (int)augment.Levels + 1)));
            }
            if (item.Upgrade is { } upgrade && draw.Chance(0.4)) { build = build.WithEquipmentUpgrade(slot.ID, item.ID, upgrade.MaxRank); }
            foreach (var roll in item.AttributeSlots.Where(entry => !entry.Choices.IsEmpty && draw.Chance(0.9)))
            {
                var choice = draw.From(roll.Choices);
                var bounds = PrototypeRules.RollBounds(game.Attributes.Single(entry => entry.ID == choice.AttributeID), choice, prototype);
                build = build.WithAttributeRoll(slot.ID, roll.ID, new(choice.AttributeID, bounds.Highest()));
            }
            foreach (var talent in item.TalentSlots.Where(entry => !entry.Choices.IsEmpty)) { build = build.WithTalentSelection(slot.ID, talent.ID, draw.From(talent.Choices)); }
            foreach (var mod in item.ModSlots.Where(entry => entry.Choices.Any(choice => !Refused.Contains(choice)) && draw.Chance(0.6)))
            {
                var id = draw.From(mod.Choices.Where(entry => !Refused.Contains(entry)).ToArray());
                build = build.WithModSelection(slot.ID, mod.ID, id);
                if (game.Mods.Single(entry => entry.ID == id).RollAttributeID is { Length: > 0 } rolled) { build = build.WithModRoll(slot.ID, mod.ID, game.Attributes.Single(entry => entry.ID == rolled).Max); }
            }
        }
        var family = "";
        foreach (var slot in game.ActiveSkillSlots.Where(_ => draw.Chance(0.9)))
        {
            var skill = draw.From(game.ActiveSkills.Where(entry => slot.Choices.Contains(entry.ID) && entry.Family != family).ToArray());
            family = skill.Family;
            build = build.WithActiveSkillSelection(slot.ID, skill.ID);
            if (skill.Upgrade is { } upgrade && draw.Chance(0.4)) { build = build.WithSkillUpgrade(slot.ID, skill.ID, upgrade.MaxRank); }
            foreach (var mod in skill.ModSlots.Where(entry => !entry.Choices.IsEmpty && draw.Chance(0.5)))
            {
                var choice = draw.From(mod.Choices);
                build = build.WithSkillMod(slot.ID, skill.ID, mod.ID, new(choice.ID, choice.Max));
            }
        }
        if (draw.Chance(0.4)) { foreach (var upgrade in game.AccountUpgrades) { build = build.WithAccountUpgrade(upgrade.ID, Math.Min(upgrade.MaxRank, 50)); } }
        if (draw.Chance(0.2))
        {
            var allies = game.Talents.SelectMany(talent => talent.AllyEffects).ToArray();
            PartyEffect Ally(AllyEffect effect) => new(effect.ID, effect.Modifiers.ToImmutableDictionary(modifier => modifier.Stat, _ => 0.1), true);
            build = build.WithParty([new("Ally", "", 1_000_000, [Ally(draw.From(allies))])]);
        }
        if (!draw.Chance(0.8)) { return build; }
        var specialization = draw.From(game.Specializations);
        build = build.WithSpecialization(specialization.ID);
        // As many nodes as the points buy, in no order but that each comes after those it needs.
        var spent = new Dictionary<string, long>();
        if (draw.Chance(0.6))
        {
            foreach (var node in specialization.Nodes.Where(_ => draw.Chance(0.7)))
            {
                var budgets = new List<SpecializationBudgetDefinition>();
                for (var id = node.BudgetID; id.Length > 0; id = budgets[^1].ParentID) { budgets.Add(specialization.Budgets.Single(budget => budget.ID == id)); }
                if (!node.Prerequisites.All(build.SpecializationNodeSelections.Contains) || budgets.Any(budget => spent.GetValueOrDefault(budget.ID) + node.Cost > budget.Points)) { continue; }
                foreach (var budget in budgets) { spent[budget.ID] = spent.GetValueOrDefault(budget.ID) + node.Cost; }
                build = build.WithSpecializationNode(node.ID, true);
            }
        }
        return build;
    }

    private static ImmutableDictionary<string, string> RandomAssumptions(GamePack game, Draw draw)
    {
        string Text(double value) => value.ToString(CultureInfo.InvariantCulture);
        var context = Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").SetItem("enemy_target", Text(draw.Whole(1, 9))).SetItem("enemy_difficulty", Text(draw.Whole(1, 5)))
            .SetItem("practical_hit_rate", draw.Of("50", "90", "100")).SetItem("practical_headshot_share", draw.Of("0", "30", "100"));
        // Half the cases keep the defaults otherwise; the rest set some of the settings, or most of them.
        var share = draw.Of(0, 0, 0.2, 0.8);
        foreach (var selector in game.Selectors.Where(entry => entry.ID != "fight_context" && !entry.Values.IsEmpty && !context.ContainsKey(entry.ID)))
        { if (draw.Chance(share)) { context = context.SetItem(selector.ID, draw.From(selector.Values)); } }
        foreach (var input in game.NumericContextInputs.Where(entry => entry.ID != DummyFightOptions.AttackersInput && !context.ContainsKey(entry.ID)))
        {
            if (!draw.Chance(share)) { continue; }
            var value = input.Snap(input.Min + Math.Floor(draw.Fraction() * Math.Floor((input.Max - input.Min) / input.Step)) * input.Step);
            if (input.Accepts(value)) { context = context.SetItem(input.ID, Text(value)); }
        }
        return context;
    }

    private static DummyFightOptions RandomOptions(GamePack game, BuildSnapshot build, Draw draw, int seed)
    {
        var driven = draw.Chance(0.85);
        var skills = draw.Chance(0.75);
        var fire = draw.Chance(0.65) || driven && skills;
        var several = fire && driven && draw.Chance(0.4);
        var cover = driven ? draw.Whole(0, 4) : 3;
        var second = draw.Of("secondary_weapon", "secondary_weapon", "sidearm");
        var options = new DummyFightOptions
        {
            Duration = draw.Chance(0.5) ? Math.Round(0.5 + draw.Fraction() * 40, 2) : draw.Of(20.0, 45, 90),
            Iterations = draw.Of(1, 3),
            Seed = (ulong)seed,
            Mode = driven || fire || draw.Chance(0.5) ? SimulationMode.Random : SimulationMode.Average,
            CaptureFirstFightEvents = draw.Chance(0.5),
            IncludeSkills = skills,
            DriveSimpleBuffs = driven,
            IncludeIncoming = fire,
            IncludeShield = fire && game.ActiveSkills.Any(skill => skill.Family == "shield" && build.ActiveSkillSelections.ContainsValue(skill.ID)),
            Distance = driven && draw.Chance(0.9) ? draw.Of(3.0, 8, 14, 22, 40) : null,
            Rotation = (driven || !fire) && draw.Chance(0.4) && build.Equipment.GetValueOrDefault(second, "").Length > 0 ? new(second, draw.Of(Enum.GetValues<WeaponSwapMode>()), draw.Of(0.5, 1)) : null,
            TargetSequence = driven && draw.Chance(0.2) ? [5, 6, 4] : [],
            TargetDistances = driven && draw.Chance(0.2) ? [8, 20, 35] : [],
            PeekSeconds = cover == 0 ? draw.Of(0.1, 0.7, 3, 11) : null,
            OpenSeconds = cover == 1 ? draw.Of(0.1, 0.7, 3, 11) : null,
            CoverSeconds = cover < 2 ? draw.Of(0.1, 0.4, 2, 7) : null,
            PeekHitShare = cover == 0 ? 0.5 : null,
            ClearKills = several || draw.Chance(0.2) ? draw.Whole(5, 9) : null,
            EnemiesAtOnce = several ? draw.Whole(2, 6) : null,
            EnemiesShrink = several && draw.Chance(0.3),
            FocusSeconds = several && draw.Chance(0.4) ? 2 : null,
            EnemySpacing = several && draw.Chance(0.7) ? draw.Of(1.0, 4, 10) : null
        };
        if (fire && driven && draw.Chance(0.2)) { options = options with { ArmorKits = 3, ArmorKitAtPercent = 30 }; }
        // In the same order in every run.
        foreach (var slot in skills && draw.Chance(0.3) ? build.ActiveSkillSelections.Keys.Order(StringComparer.Ordinal) : Enumerable.Empty<string>())
        {
            options = options with
            {
                SkillUse = options.SkillUse.SetItem(slot, draw.Of(new() { When = SkillUseCondition.AfterSeconds, Seconds = draw.Whole(1, 15) },
                    new() { When = SkillUseCondition.EnemiesAtLeast, Count = 2 }, new SkillUseCondition()))
            };
        }
        // Drawn last, so the other choices stay as they were.
        if (cover < 2 && draw.Chance(0.4)) { options = options with { HoldReload = true }; }
        return options;
    }

    // The committed pack with more grenades beside its own (ADR 0078): one of each status, one with no damage and two statuses, and a cluster
    // that carries 3; and Septic Shock's cycle (ADR 0079).
    private static CompiledPackExpressions SweepGrenadePack()
    {
        var pack = SepticPack(resistance: true).Pack;
        var bursts = GrenadeRow() with { Damage = pack.Simulation.Grenades[0].Damage };
        SimHitStatusEntry Status(string status) => new() { Status = status, Duration = 6 };
        SimGrenade[] rows =
        [
            .. new[] { "burning", "bleeding", "shocked", "disoriented", "ensnared", "blinded" }.Select(status => bursts with { Id = $"sweep_{status}", Statuses = [Status(status)] }),
            HarmlessGrenade("blinded", 7) with { Id = "sweep_harmless", Statuses = [Status("blinded"), Status("burning")] },
            ClusterRow(3.5) with { Id = "sweep_cluster", Damage = bursts.Damage, Capacity = 3 }
        ];
        pack = pack with
        {
            Simulation = pack.Simulation with
            {
                Grenades = [.. pack.Simulation.Grenades, .. rows],
                DamageDelays = [TenacityRow],
                ShieldImmunities = [new() { Talent = "gear_talent_vanguard", Duration = 5, Every = 25 }, new() { Talent = "gear_talent_perfect_vanguard", Duration = 5, Every = 25 }],
                SelfStatuses = [PaymentRow],
                Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Key == ApexKey ? rule with { CountLoss = ApexLoss } : rule)]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    // What's wrong with a fight's result, or null.
    private static string? Insane(DummyFightResult result, double duration)
    {
        foreach (var (name, summary) in new[] { ("weapon", result.WeaponDps), ("skill", result.SkillDps?.Total), ("status", result.StatusDps), ("talent", result.TalentDps), ("grenade", result.GrenadeDps), ("total", result.TotalDps),
            ("time to kill", result.TimeToKill), ("time to clear", result.TimeToClear), ("time to down", result.Incoming?.TimeToDown) })
        {
            if (summary is null) { continue; }
            var slack = 1e-6 * Math.Max(1, Math.Abs(summary.Max));
            if (!(summary.Min >= -slack && summary.Mean >= summary.Min - slack && summary.Mean <= summary.Max + slack)) { return $"{name}: {summary}"; }
        }
        foreach (var (key, uptime) in result.TimedTriggerUptime) { if (uptime.Fraction is < -1e-9 or > 1 + 1e-9 || uptime.MeanStacks < 0) { return $"{key}: {uptime}"; } }
        foreach (var (key, uptime) in result.TargetStatusUptime) { if (uptime.Fraction is < -1e-9 or > 1 + 1e-9) { return $"{key}: {uptime}"; } }
        if (result.Incoming is { } incoming && (incoming.DownedFraction is < 0 or > 1 || incoming.DamageTaken < 0 || incoming.ArmorRepaired < 0 || incoming.HealthRepaired < 0 || incoming.ShieldAbsorbed < 0))
        { return $"{incoming}"; }
        // What kills removed and what landed were held first (ADR 0079).
        if (result.Incoming?.Delayed is { } delayed && !(delayed.Seconds >= 0 && delayed.Seconds <= duration + 1e-9 && delayed.Removed >= 0 && delayed.Landed >= 0 &&
            delayed.Removed + delayed.Landed <= delayed.Held + 1e-6 * Math.Max(1, delayed.Held) && delayed.Landed <= result.Incoming.DamageTaken * (1 + 1e-9) + 1e-6))
        { return $"{delayed}"; }
        for (var index = 0; index < result.FirstFightEvents.Length; index++)
        {
            var entry = result.FirstFightEvents[index];
            if (entry.Damage < -1e-6 || entry.Time > duration + 1e-9 || index > 0 && entry.Time < result.FirstFightEvents[index - 1].Time - 1e-9) { return $"event {index}: {entry}"; }
        }
        return null;
    }

    [Fact]
    public void RandomBuildsFightOrRefuse()
    {
        int Setting(string name, int otherwise) => int.TryParse(Environment.GetEnvironmentVariable(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : otherwise;
        var (from, count) = (Setting("RANDOM_SWEEP_FROM", 0), Setting("RANDOM_SWEEP_COUNT", 500));
        var (committed, throwing) = (CommittedPack(), SweepGrenadePack());
        var wrong = new ConcurrentBag<string>();
        var refused = new ConcurrentBag<string>();
        var (ran, threw, cycled, delayed, bled) = (0, 0, 0, 0, 0);
        Parallel.For(from, from + count, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var draw = new Draw(seed);
            var build = RandomBuild(committed.Pack, draw);
            var context = RandomAssumptions(committed.Pack, draw);
            var options = RandomOptions(committed.Pack, build, draw, seed);
            var retarget = draw.Of(0, 1, 3.3);
            // Drawn last, so a seed's fight is otherwise the same with a grenade as without. None is thrown with a shield out.
            var pack = committed;
            if (options is { DriveSimpleBuffs: true, IncludeShield: false } && draw.Chance(0.5))
            {
                pack = throwing;
                options = options with
                {
                    Grenade = draw.From(pack.Pack.Simulation.Grenades).Id,
                    GrenadeUse = draw.Of(null, new SkillUseCondition { When = SkillUseCondition.AfterSeconds, Seconds = 5 },
                        options.EnemiesAtOnce is null ? null : new SkillUseCondition { When = SkillUseCondition.EnemiesAtLeast, Count = 2 })
                };
                // Now and then with the Scorpio in hand, for its cycle (ADR 0079); a build that can't have it is refused.
                if (draw.Chance(0.15))
                {
                    build = build.WithEquipment("primary_weapon", "primary_weapon_scorpio").WithTalentSelection("primary_weapon", "talent", SepticTalent);
                    context = context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon");
                }
                // Or the Eagle Bearer under enemy fire, for its delayed damage.
                else if (draw.Chance(0.4))
                {
                    options = options with { IncludeIncoming = true };
                    build = build.WithEquipment("primary_weapon", "primary_weapon_eagle_bearer").WithTalentSelection("primary_weapon", "talent", TenacityTalent);
                    context = context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon");
                }
                // Or the Backfire, for the bleed its reloads put on the player.
                else if (draw.Chance(0.5))
                {
                    options = options with { IncludeIncoming = true };
                    build = build.WithEquipment("primary_weapon", "primary_weapon_backfire").WithTalentSelection("primary_weapon", "talent", PaymentTalent);
                    context = context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon");
                }
            }
            try
            {
                var result = DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, retarget);
                Interlocked.Increment(ref ran);
                if (result.GrenadeThrows > 0) { Interlocked.Increment(ref threw); }
                if (result.TimedTriggerUptime.ContainsKey(SepticKey) && pack == throwing) { Interlocked.Increment(ref cycled); }
                if (result.Incoming?.Delayed is { Held: > 0 }) { Interlocked.Increment(ref delayed); }
                if (result.Incoming?.StatusDamageTaken > 0 && result.Limitations.Any(note => note.StartsWith("Payment in Kind puts", StringComparison.Ordinal))) { Interlocked.Increment(ref bled); }
                if (Insane(result, options.Duration) is { } problem) { wrong.Add($"seed {seed}: {problem}"); }
                // Any number that isn't finite fails to write, and the same seed gives the same fight.
                var written = JsonSerializer.Serialize(result);
                if (seed % 10 == 0 && JsonSerializer.Serialize(DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, retarget)) != written) { wrong.Add($"seed {seed}: two runs differ"); }
            }
            catch (SimulationException exception) { refused.Add($"{exception.Code}: {exception.Message}"); }
            catch (Exception exception) when (exception is not OperationCanceledException) { wrong.Add($"seed {seed}: {exception}"); }
        });
        Assert.True(wrong.IsEmpty, string.Join(Environment.NewLine, wrong.Take(10)));
        // Most of them fight, so the sweep sees something.
        Assert.True(ran > count / 2, $"{ran} of {count} ran; {string.Join("; ", refused.CountBy(reason => reason).OrderByDescending(pair => pair.Value).Take(8))}");
        Assert.True(threw > count / 10, $"{threw} of {count} threw a grenade");
        Assert.True(cycled > count / 100, $"{cycled} of {count} ran Septic Shock's cycle");
        Assert.True(delayed > count / 200, $"{delayed} of {count} held damage back");
        Assert.True(bled > count / 200, $"{bled} of {count} bled from Payment in Kind");
        TestContext.Current.SendDiagnosticMessage($"{ran} of {count} ran, {threw} threw a grenade, {cycled} ran a status cycle, {delayed} held damage back, {bled} bled from their own reloads; refused: {string.Join("; ", refused.CountBy(reason => reason).OrderByDescending(pair => pair.Value).Take(20))}");
    }
    [Fact]
    public void RandomBuildsSurviveSavingAndSharing()
    {
        var pack = CommittedPack();
        Parallel.For(0, 500, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var draw = new Draw(seed);
            var build = RandomBuild(pack.Pack, draw);
            var context = RandomAssumptions(pack.Pack, draw);
            var stats = BuildResolver.Resolve(pack, build, context).Calculation.Stats;
            // A share code leaves the party out.
            foreach (var (name, back) in new[] { ("saved", BuildDocument.Decode(BuildDocument.Encode(build))), ("shared", ShareCode.Decode(ShareCode.Encode(build)) with { Party = build.Party }) })
            {
                var other = BuildResolver.Resolve(pack, back, context).Calculation.Stats;
                foreach (var (stat, value) in stats) { Assert.True(double.IsFinite(value) && other[stat] == value, $"seed {seed}, {name}: {stat} {value} against {other[stat]}"); }
            }
        });
    }

    [Fact]
    public void RandomFightsAverageOutToTheAverageMode()
    {
        // Fights without targets, skills or triggers, where the two modes model the same thing.
        var pack = CommittedPack();
        var ran = 0;
        Parallel.For(0, 200, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var draw = new Draw(seed);
            var build = RandomBuild(pack.Pack, draw);
            var context = RandomAssumptions(pack.Pack, draw);
            DummyFightResult Fight(SimulationMode mode, int fights) => DummyWeaponSimulator.Run(pack, build, context, new() { Duration = 60, Iterations = fights, Mode = mode });
            DummyFightResult average;
            try { average = Fight(SimulationMode.Average, 1); }
            catch (SimulationException) { return; }
            Interlocked.Increment(ref ran);
            const int Fights = 400;
            var random = Fight(SimulationMode.Random, Fights).WeaponDps;
            var (expected, error) = (average.WeaponDps.Mean, random.StdDev / Math.Sqrt(Fights));
            Assert.True(Math.Abs(random.Mean - expected) <= 5 * error + 1e-9 * expected, $"seed {seed}: {random.Mean} +- {error} against {expected}");
        });
        Assert.True(ran > 100, $"{ran} ran");
    }
}
