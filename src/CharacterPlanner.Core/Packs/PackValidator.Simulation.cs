using System.Collections.Immutable;

namespace CharacterPlanner.Core.Packs;

public static partial class PackValidator
{
    private sealed partial class Checker
    {
        // The selector a fight's cover cycle holds on (ADR 0009; the simulator's DummyFightOptions.CoverInput).
        private const string CoverSelector = "in_cover";
        // Full armor follows the player's armor in fights under enemy fire, and is on without it (ADR 0050).
        private const string FullArmorSelector = "full_armor";
        private static readonly HashSet<string> Events = ["", "shot", "hit", "body_hit", "torso_hit", "arm_hit", "leg_hit", "pair_hit", "headshot", "crit", "kill", "crit_kill", "headshot_kill", "reload", "reload_empty", "reload_end",
            "reload_empty_end", "unarmored_hit", "swap", "swap_after_kill", "armor_break", "depletion_repair", "damaged", "swapped", "skill_hit", "status_applied", "shield_break", "shield_hit", "skill_repair", "talent_repair", "revive", "downed", "second", "pickup", "target_death", "crit_pellet", "hit_pellet", "target_changed", "armor_kit", "kit_ability", "skill_kill", "skill_charge", "skill_out", "skill_use",
            "grenade_throw", "grenade_hit", "grenade_effect", "grenade_kill", SimAlternation.NearKill, SimAlternation.FarKill, SimAlternation.Full];
        // ADR 0077 stage 2: a grenade's events, heard by buff-type rules alone.
        private static readonly HashSet<string> GrenadeEvents = ["grenade_throw", "grenade_hit", "grenade_effect", "grenade_kill"];
        // Poison is a damage status beside burn and bleed from 2026-11-19 (ADR 0024).
        private static readonly HashSet<string> Statuses = [.. GamePack.FightStatuses];
        private static readonly HashSet<string> TriggerKinds = ["buff", "stacks", "status", "magazine", "distance", "pellets", "ready", "lockout", "cycle", "target", "count", "bonus_armor", "rounds"];

        public void Simulation()
        {
            DistanceDefaults();
            IncomingDefaults();
            EnemyStatuses();
            SharedStackTimers();
            PlayerStatusGates();
            ArmorKit();
            BodyParts();
            StatusResistance();
            HeadshotCycles();
            Pools();
            CoverStacks();
            ArmorPasses();
            TargetCounts();
            SkillStacks();
            BonusArmorStacks();
            RepairStacks();
            SkillDamageRepairs();
            SwapStacks();
            SwapCycles();
            TakenFactors();
            RoamingMarks();
            TargetTiers();
            TierKeys();
            DecoyDraws();
            SkillsIdle();
            SkillClocks();
            CoverTimers();
            SkillAgents();
            SkillExplosions();
            Grenades();
            GrenadeTalents();
            GrenadeFireworks();
            AugmentRows();
            SkillDamageHeals();
            Alternations();
            NextHitBonuses();
            HitResistanceCuts();
            ChargedShots();
            StatusCopies();
            Primers();
            MarkStacks();
            StatusCycles();
            DamageDelays();
            ShieldImmunities();
            SelfStatuses();
            SkillsAside();
            var talents = pack.Talents.Select(talent => talent.ID).ToHashSet(StringComparer.Ordinal);
            // A rule belongs to a talent, or to a specialization node (R56). Node ids are unique only within their tree, so a rule
            // may only name one that's unique across trees and isn't also a talent.
            var nodes = pack.Specializations.SelectMany(specialization => specialization.Nodes).GroupBy(node => node.ID, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
            var owners = talents.Concat(nodes.Where(node => node.Value == 1 && !talents.Contains(node.Key)).Select(node => node.Key)).ToHashSet(StringComparer.Ordinal);
            // ADR 0031: a buff hive owns the buff its charges turn on, so an active skill may own a buff rule gaining on its own charges.
            var chargingSkills = pack.Simulation.Skills.Where(rule => rule.ChargeFor.Length > 0).Select(rule => rule.Skill).ToHashSet(StringComparer.Ordinal);
            // ADR 0032: and a skill with a window, not charging, may own a buff rule on skill_out, held while its use runs. Not a repair
            // rule, whose use can end before its window, nor one whose effects start after its deployment.
            var windowSkills = pack.Simulation.Skills.Where(rule => rule.Window.Length > 0 && rule.ChargeFor.Length == 0 && rule.Zones is null && rule.Revive is null && !rule.ControlStatus && rule.Shield.Length == 0 &&
                    rule.Repair.Length == 0 && rule.ImpactDelay == 0 && rule.FarImpactDelay == 0)
                .Select(rule => rule.Skill).ToHashSet(StringComparer.Ordinal);
            owners.UnionWith(pack.ActiveSkills.Select(skill => skill.ID).Where(id => !owners.Contains(id)));
            var skillIds = pack.ActiveSkills.Select(skill => skill.ID).ToHashSet(StringComparer.Ordinal);
            var weaponSlots = pack.Slots.Where(slot => slot.Weapon).Select(slot => slot.ID).ToHashSet(StringComparer.Ordinal);
            var weaponTags = pack.Items.Where(item => weaponSlots.Contains(item.Slot)).SelectMany(item => item.Tags).ToHashSet(StringComparer.Ordinal);
            // Talents some gear carries and no weapon does: worn for a whole fight, whichever weapon is in hand.
            var offered = pack.Items.ToLookup(item => weaponSlots.Contains(item.Slot), item => item.TalentSlots.SelectMany(slot => slot.Choices));
            var gearTalents = offered[false].SelectMany(choices => choices).Except(offered[true].SelectMany(choices => choices), StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
            var triggers = pack.Simulation.Triggers;
            var stats = pack.Stats.Select(stat => stat.ID).ToHashSet(StringComparer.Ordinal);
            // Keys a gated status rule may read: driven buff, ready and stacks state.
            // ADR 0072: a rounds rule's other kinds are rounds keys too.
            var gateKinds = triggers.Where(rule => rule.Kind is "buff" or "ready" or "stacks" or "rounds").SelectMany(rule => rule.DrivenKeys.Select(key => (Key: key, rule.Kind)))
                .GroupBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First().Kind, StringComparer.Ordinal);
            // ADR 0061: a count's condition a buff, ready or stacks rule may gate on: counts of the living group alone, with no event, range or status,
            // one of them the gated rule's own talent's, so the count runs wherever the rule does.
            bool CountGate(string key, string talent) => triggers.Where(other => other.Key == key).ToArray() is { Length: > 0 } counts &&
                counts.All(count => count.Kind == "count" && count.On.Length == 0 && count.AtLeast > 0 && count.Within == 0 && count.Status.Length == 0) &&
                counts.Any(count => count.Talent == talent);
            for (var i = 0; i < triggers.Length; i++)
            {
                var rule = triggers[i];
                var path = $"simulation.triggers[{i}]";
                if (TriggerError(rule, owners) is { } message) { Error("bad-sim-trigger", path, message); continue; }
                var skillOwned = skillIds.Contains(rule.Talent) && !talents.Contains(rule.Talent) && !nodes.ContainsKey(rule.Talent);
                static bool SkillEvent(string name) => name is "skill_charge" or "skill_out";
                if (skillOwned != SkillEvent(rule.On) || skillOwned && (rule.Kind != "buff" || !rule.Also.IsDefaultOrEmpty ||
                        !(rule.On == "skill_charge" ? chargingSkills : windowSkills).Contains(rule.Talent)) ||
                    !skillOwned && (rule.Also.Any(gain => SkillEvent(gain.On)) || rule.OtherEvents.Any(SkillEvent)))
                {
                    Error("bad-sim-trigger", path, "Only a skill owns a trigger rule: a buff gaining on skill_charge alone, of a skill whose rule has chargeFor, or on " +
                        "skill_out alone, of a skill whose rule has a window; no other rule gains on either");
                    continue;
                }
                // ADR 0033: a refill of the weapon put away on each swap belongs to a skill_out buff, whose key is its own, so nothing else turns
                // the refill on; or, whatever the count (ADR 0040), to stacks of tagged weapons.
                if (!rule.RefillOnSwapFits || rule.RefillOnSwap && rule.On == "skill_out" && triggers.Count(other => other.Key == rule.Key) > 1)
                {
                    Error("bad-sim-trigger", path + ".refillOnSwap", "refillOnSwap goes on a skill_out buff alone, whose key no other rule holds, or on a stacks rule with an event and weaponTags, " +
                        "and no requires or assumeWithoutDistance");
                }
                // ADR 0040: On Point's bonus spends its stacks, which are one rule's.
                if (rule.SpendsStacks.Length > 0 && (!rule.SpendsStacksFits || triggers.Count(other => other.Key == rule.Key) > 1 ||
                    triggers.Count(other => other.SpendsStacks == rule.SpendsStacks) > 1 ||
                    triggers.Where(other => other.Key == rule.SpendsStacks).ToArray() is not [var spent] || !rule.CanSpend(spent)))
                {
                    Error("bad-sim-trigger", path + ".spendsStacks", "spendsStacks needs a timed buff on an event with a key of its own and no also, gate, count, every, chance, refresh, cancel, consume, " +
                        "target_death, activeAfter or shareCopies, and the key of one stacks rule of its talent with no time, loss, pool, bank, count, requires, purge, consume or startFull, gained on none of its events (with spendsFull, on its event, and any uncounted also, for every weapon type), " +
                        "whose resets are its own, that no other rule spends; both assume without a distance or neither");
                }
                // ADR 0074: a stacks rule gaining for each pellet behind a shot's hit-location events.
                if (!rule.PerPelletFits)
                {
                    Error("bad-sim-trigger", path + ".perPellet", "perPellet goes on a stacks rule whose events are distinct hit-location events (headshot, body_hit, torso_hit, " +
                        "arm_hit, leg_hit), not body_hit with a part's, with no count, chance or cooldown and no firing gains");
                }
                // ADR 0076: a rule hearing its statuses and kills on every enemy.
                if (!rule.AnyEnemyFits)
                {
                    Error("bad-sim-trigger", path + ".anyEnemy", "anyEnemy goes on a buff, stacks or status rule on status_applied, skill_kill, kill, skill_hit, grenade_hit or grenade_effect (a status rule on status_applied " +
                        "only with applyNow, and not on a hit), with no whileNewlyOn, and not reset, consumed, cancelled or refreshed by one of those, or by target_death but on a hit");
                }
                // ADR 0076 stage 3: Chemical Agent's stacks a second for each affected enemy in range.
                if (!rule.PerEnemyWithinFits)
                {
                    Error("bad-sim-trigger", path + ".perEnemyWithin", "perEnemyWithin goes on a stacks rule on second with whileStatus and no also, within, beyond, perPellet, anyEnemy, " +
                        $"count or chance, above 0 up to {SimBlastDefinition.MaximumWithin:G} metres");
                }
                // ADR 0062: Adaptive Instincts' buffs wait for full stacks and start on the event that fills them.
                if (!rule.SpendsFullFits)
                {
                    Error("bad-sim-trigger", path + ".spendsFull", "spendsFull goes on a buff with spendsStacks and a fixed duration, and no durationStat, status duration, grant, " +
                        "refill, limitStat or gainAtLockoutEnd");
                }
                // ADR 0062: Binary Trigger's empowered shot empties its stacks as it's spent, and drops their gains for a moment.
                if (!rule.ClearsOnConsumeFits || rule.ClearsOnConsume.Length > 0 && (triggers.Count(other => other.Key == rule.Key) > 1 || triggers.Where(other => other.Key == rule.ClearsOnConsume).ToArray() is not [var cleared] ||
                    !rule.CanClear(cleared) || triggers.Any(other => other.SpendsStacks == rule.ClearsOnConsume) || triggers.Count(other => other.ClearsOnConsume == rule.ClearsOnConsume) > 1))
                {
                    Error("bad-sim-trigger", path + ".clearsOnConsume", "clearsOnConsume goes on a buff with an event and consumeOn and a key of its own, not held per enemy, with no spendsStacks, and names the key of one stacks rule of its talent " +
                        $"with no pool, bank or clearGrant, held per player, that no other rule spends or clears; clearPause, 0 up to {SimTriggerDefinition.MaximumClearPause:G} s, needs it");
                }
                // ADR 0064: First Blood's armed shot is there as the fight starts, and each shot spends one of the Perfect's two.
                if (!rule.StartFullFits || rule.StartFull && triggers.Count(other => other.Key == rule.Key) > 1)
                {
                    Error("bad-sim-trigger", path + ".startFull", "startFull goes on a stacks rule with a key of its own, no duration or durationStat, held per player, and no pool, bank, " +
                        "gainWhileHolstered, decay, maxMagazine, maxWith, loss or firingEvery");
                }
                // A buff can't spend either (CanSpend): stacks it spends have no consumeOn, and don't start full.
                if (!rule.ConsumeOneFits)
                { Error("bad-sim-trigger", path + ".consumeOne", "consumeOne goes on a stacks rule with consumeOn, held per player, with no clearGrant, count or also"); }
                if (rule.ScaleStat.Length > 0 && (rule.Kind != "cycle" || !stats.Contains(rule.ScaleStat)))
                { Error("bad-sim-trigger", path + ".scaleStat", "scaleStat needs a cycle rule and a declared stat"); }
                if (rule.LimitStat.Length > 0 && (!rule.MarksEnemy || !stats.Contains(rule.LimitStat)))
                { Error("bad-sim-trigger", path + ".limitStat", "limitStat needs a buff held on each enemy (a target_death reset or consume) and a declared stat"); }
                // ADR 0052: a marked death's gain per skill that reached the enemy, on a stacks rule on target_death gated by a mark held on each
                // enemy (the only rule holding that key, so its run start is the mark's), naming skills a simulation skill rule makes, each
                // once. Its gains come only from those deaths: no alternating grants, and no other rule gains its key.
                if (!rule.GainPerSkill.IsDefaultOrEmpty && (rule.Kind != "stacks" || rule.On != "target_death" || rule.WhileValue.Length > 0 ||
                    triggers.Count(mark => mark.Key == rule.WhileKey) != 1 ||
                    !triggers.Any(mark => mark.Key == rule.WhileKey && mark.Kind == "buff" && mark.MarksEnemy) ||
                    !rule.Also.IsDefaultOrEmpty || triggers.Count(other => other.Key == rule.Key) != 1 ||
                    rule.GainPerSkill.Any(skill => !pack.Simulation.Skills.Any(entry => entry.Skill == skill)) ||
                    rule.GainPerSkill.Distinct(StringComparer.Ordinal).Count() != rule.GainPerSkill.Length))
                { Error("bad-sim-trigger", path + ".gainPerSkill", "gainPerSkill needs a stacks rule on target_death whose whileKey is the one buff held on each enemy on that key, gaining its key alone, and distinct skills a simulation skill rule makes"); }
                if (!rule.NotSkillsFits || !rule.NotSkills.IsDefaultOrEmpty && (rule.NotSkills.Any(skill => !pack.Simulation.Skills.Any(entry => entry.Skill == skill)) ||
                    rule.NotSkills.Distinct(StringComparer.Ordinal).Count() != rule.NotSkills.Length))
                { Error("bad-sim-trigger", path + ".notSkills", "notSkills needs a buff, stacks, ready or status rule hearing skill_kill or skill_hit, and distinct skills a simulation skill rule makes"); }
                if (!rule.NotTicksOfFits || !rule.NotTicksOf.IsDefaultOrEmpty && (rule.NotTicksOf.Distinct(StringComparer.Ordinal).Count() != rule.NotTicksOf.Length ||
                    rule.NotTicksOf.Any(skill => rule.NotSkills.Contains(skill) || !pack.Simulation.Skills.Any(entry => entry.Skill == skill && entry.StatusRate.Length > 0))))
                { Error("bad-sim-trigger", path + ".notTicksOf", "notTicksOf needs a buff, stacks, ready or status rule hearing skill_kill, and distinct skills whose simulation rule has a statusRate, none in notSkills"); }
                // A shield's use is never a skill_use, so naming one would hear nothing.
                if (!rule.OnlySkillsFits || !rule.OnlySkills.IsDefaultOrEmpty && (rule.OnlySkills.Distinct(StringComparer.Ordinal).Count() != rule.OnlySkills.Length ||
                    rule.OnlySkills.Any(skill => !pack.Simulation.Skills.Any(entry => entry.Skill == skill && entry.Shield.Length == 0))))
                { Error("bad-sim-trigger", path + ".onlySkills", "onlySkills needs a buff, stacks or ready rule hearing skill_use, and distinct skills a simulation skill rule makes, none a shield"); }
                if (!rule.KitKindFits)
                { Error("bad-sim-trigger", path + ".kitKind", "kitKind is \"normal\" or \"instant\", on a buff, stacks or ready rule hearing armor_kit"); }
                if (rule.LimitBlocks && rule.LimitStat.Length == 0)
                { Error("bad-sim-trigger", path + ".limitBlocks", "limitBlocks shapes a limitStat, so it needs one"); }
                // ADR 0061: a limited mark's key on the player while any enemy holds it (Ostracize's 30%), which only that rule turns on.
                // A gear talent's, as a weapon talent's per-weapon copies would share it; and no key another row drives.
                if (rule.AnyKey.Length > 0 && (rule.Kind != "buff" || rule.LimitStat.Length == 0 || rule.AnyKey == rule.Key || !gearTalents.Contains(rule.Talent) ||
                    pack.Simulation.HeadshotCycles.Any(cycle => cycle.Key == rule.AnyKey) || pack.Simulation.Pools.Any(pool => pool.Key == rule.AnyKey) || rule.AnyKey == CoverSelector ||
                    CoverStacksKey(rule.AnyKey) || ArmorKey(rule.AnyKey) || TargetCountKey(rule.AnyKey) || DrawKey(rule.AnyKey) || IdleKey(rule.AnyKey) || TimerKey(rule.AnyKey) ||
                    AgentKey(rule.AnyKey) || SkillStacksKey(rule.AnyKey) || ArmorStacksKey(rule.AnyKey) || RepairStacksKey(rule.AnyKey) || SwapStacksKey(rule.AnyKey) ||
                    SwapCycleKey(rule.AnyKey) || ClockKey(rule.AnyKey) ||
                    pack.Selectors.FirstOrDefault(selector => selector.ID == rule.AnyKey) is not { Values: ["true"] } ||
                    triggers.Any(other => other.Drives(rule.AnyKey) || other.WhileKey == rule.AnyKey || other.RequiresContext?.ContainsKey(rule.AnyKey) == true) ||
                    triggers.Count(other => other.AnyKey == rule.AnyKey) > 1 || pack.Simulation.Blasts.Any(blast => blast.WhileKeys.Contains(rule.AnyKey)) ||
                    pack.Simulation.Skills.Any(skill => skill.Zones?.Key == rule.AnyKey) || pack.Simulation.TakenFactors.Any(row => row.Key == rule.AnyKey) ||
                    pack.Simulation.StatusDamage.Any(damage => damage.TakenFactor?.Key == rule.AnyKey)))
                {
                    Error("bad-sim-trigger", path + ".anyKey", "anyKey needs a gear talent's buff with a limitStat, and a true-only selector of its own that no other rule or row " +
                        "drives or gates on, no blast, requires or zone mark names, and no factor holds");
                }
                if (rule.EndsWithGate && (rule.Kind != "buff" || rule.LimitStat.Length == 0 || rule.WhileKey.Length == 0 || !CountGate(rule.WhileKey, rule.Talent)))
                { Error("bad-sim-trigger", path + ".endsWithGate", "endsWithGate needs a buff with a limitStat whose whileKey is a count's condition"); }
                if (!rule.NoRenewFits)
                { Error("bad-sim-trigger", path + ".noRenew", "noRenew needs a buff with an event and a duration, and no refreshOn, cooldownFromEnd or gainAtLockoutEnd, or a status rule with applyOnHit"); }
                // ADR 0077: a hit during the cooldown cuts it (Over the top).
                if (!rule.CutFits || rule.CutOn.Length > 0 && !Events.Contains(rule.CutOn))
                {
                    Error("bad-sim-trigger", path + ".cutOn", $"cutOn is a simulator event on a buff with an event, a duration, a longer every of its own and no gate, range, count, chance " +
                        $"or event that clears, cancels or refreshes it, and cutGap is 0 up to {SimTriggerDefinition.MaximumCutGap:G} seconds with it");
                }
                if (!rule.RefillAtEndFits)
                { Error("bad-sim-trigger", path + ".refillAtEnd", "refillAtEnd needs a buff with an event and a duration, and no cancelOn, lockout or target_death"); }
                // ADR 0032: a skill_out buff is held for the use, so it takes no duration of its own.
                if (rule.On == "skill_out" && (rule.Duration != 0 || rule.DurationStat.Length > 0))
                { Error("bad-sim-trigger", path + ".duration", "A skill_out buff lasts as long as its skill's use, so it takes no duration"); }
                // Held while out, it's turned on by each deployment alone: no gate, count, chance or spacing, and nothing ends it early.
                if (rule.On == "skill_out" && (rule.ConsumeOn.Length > 0 || rule.ResetOn.Length > 0 || rule.AlsoResetOn.Length > 0 || rule.CancelOn.Length > 0 ||
                    rule.RefreshOn.Length > 0 || rule.Every != 0 || rule.EveryStat.Length > 0 || rule.Chance != 1 || rule.Count != 0 || rule.Within != 0 || rule.Beyond != 0 || rule.WhileKey.Length > 0 ||
                    rule.WhileStatus.Length > 0 || rule.WhilePlayerStatus.Length > 0 || rule.WhileArmorBelow != 0 || rule.HasStatGate ||
                    rule.GainAtLockoutEnd || rule.FromFirstGain))
                { Error("bad-sim-trigger", path, "A skill_out buff is held while its skill is out: no gate, count, chance, spacing, consume, reset, cancel or refresh"); }
                if (rule.ForceHeadshot && !(rule.Kind == "ready" && rule.On is "hit" or "shot" || rule.Kind == "stacks" && rule.ConsumeOn is "hit" or "shot"))
                { Error("bad-sim-trigger", path + ".forceHeadshot", "forceHeadshot needs a ready rule on hit or shot, or a stacks rule consumed on hit or shot, so the forced shot spends it"); }
                if (rule.ForceCritical && !rule.ForceHeadshot)
                { Error("bad-sim-trigger", path + ".forceCritical", "forceCritical shapes a forced headshot, so it needs forceHeadshot"); }
                if (rule.ForceWholeShot && !rule.ForceHeadshot)
                { Error("bad-sim-trigger", path + ".forceWholeShot", "forceWholeShot shapes a forced headshot, so it needs forceHeadshot"); }
                if (!double.IsFinite(rule.GainWhileHolstered) || rule.GainWhileHolstered < 0 ||
                    rule.GainWhileHolstered > 0 && (rule.Kind != "stacks" || rule.WeaponTags.IsDefaultOrEmpty))
                { Error("bad-sim-trigger", path + ".gainWhileHolstered", "gainWhileHolstered needs a stacks rule with weaponTags and a period above 0"); }
                if (rule.CountLoss is { Skills.IsDefaultOrEmpty: false } countLoss && countLoss.Skills.FirstOrDefault(id => !skillIds.Contains(id)) is { } unknown)
                { Error("bad-sim-trigger", path + ".countLoss", $"Unknown skill {Q(unknown)}"); }
                if (GrantError(rule) is { } grantError) { Error("bad-sim-trigger", path + ".grant", grantError); }
                // ADR 0053: a cooldown grant naming one skill (In Plain Sight's Decoy reset), one a fight rule makes, not a shield. Held
                // with no delay it lands as the skill's cooldown starts, which must come after its use (from its end, unstocked): a
                // cooldown starting at a use isn't cut at that moment, so the grant would be spent for nothing.
                if (rule.GrantSkill.Length > 0 && (rule.Grant is not ("skill_cooldown" or "skill_cooldown_seconds") ||
                    !pack.Simulation.Skills.Any(skill => skill.Skill == rule.GrantSkill && skill.Shield.Length == 0 &&
                        (rule.GrantHoldDelay > 0 || skill.CooldownFromEnd && skill.Stock.Length == 0))))
                { Error("bad-sim-trigger", path + ".grantSkill", "grantSkill needs a skill_cooldown or skill_cooldown_seconds grant and a skill a simulation skill rule makes, not a shield; without grantHoldDelay, one whose cooldown runs from its use's end, unstocked"); }
                if (!double.IsFinite(rule.MaxMagazine) || rule.MaxMagazine < 0 || rule.MaxMagazine > 1 || rule.MaxMagazine > 0 && rule.Kind != "stacks")
                { Error("bad-sim-trigger", path + ".maxMagazine", "maxMagazine needs a stacks rule and a share of the magazine above 0 up to 1"); }
                if (!rule.LossFits)
                {
                    Error("bad-sim-trigger", path + ".loss", "loss and lossEvery go together on a stacks rule without a duration, refresh, decay, fromFirstGain, refreshOn, pool, gainWhileHolstered or " +
                        "target_death: rows in order of above, the first 0, with amounts of 1 or more, every 0.1 to 600 seconds; lossFromRise needs them, and no firingEvery");
                }
                if (!rule.FiringFits)
                {
                    Error("bad-sim-trigger", path + ".firingEvery", "firingEvery needs a stacks rule on shot alone with a loss no more often, every 0.1 to 600 seconds, and no every, count, status gate, " +
                        "weapon tags or types, reset, consume, purge or refill");
                }
                if (!rule.MaxWithFits)
                { Error("bad-sim-trigger", path + ".maxWith", "maxWith needs a stacks rule without a maxMagazine or pool, and a max above its own, up to 10000"); }
                else if (rule.MaxWith is { } raised)
                {
                    if (!gearTalents.Contains(raised.Talent)) { Error("bad-sim-trigger", path + ".maxWith.talent", $"{Q(raised.Talent)} isn't a talent that only gear can carry"); }
                    if (pack.NumericContextInputs.FirstOrDefault(input => input.ID == rule.Key) is { } raisedInput && raisedInput.Max < raised.Max)
                    { Error("bad-sim-trigger", path + ".maxWith.max", $"{Q(rule.Key)} has no room for {raised.Max} stacks"); }
                }
                // ADR 0041: a buff, ready or stacks rule may read a cycle's value instead.
                var cycleGate = rule.WhileValue.Length > 0;
                if (cycleGate && (rule.Kind is not ("buff" or "ready" or "stacks") || rule.On.Length == 0 || rule.WhileFull || rule.GainWhileHolstered > 0 || rule.WhileArmorBelow > 0 ||
                    triggers.Where(other => other.Key == rule.WhileKey).ToArray() is not [{ Kind: "cycle" } cycle] || cycle.Talent != rule.Talent || !cycle.Phases.Any(phase => phase.Value == rule.WhileValue)))
                {
                    Error("bad-sim-trigger", path + ".whileValue", "whileValue needs a buff, ready or stacks rule with an event and no whileFull, whileArmorBelow or gainWhileHolstered, whose whileKey is " +
                        "one cycle rule's key, of its own talent, with that value among its phases");
                }
                else if (!cycleGate && rule.WhileKey.Length > 0 && CountGate(rule.WhileKey, rule.Talent))
                {
                    if (rule.Kind is not ("buff" or "ready" or "stacks") || rule.On.Length == 0 || rule.GainWhileHolstered > 0 || rule.WhileFull || rule.WhileArmorBelow > 0)
                    {
                        Error("bad-sim-trigger", path + ".whileKey", "A whileKey on a count's condition needs a buff, ready or stacks rule with an event, and no gainWhileHolstered, whileFull " +
                            "or whileArmorBelow");
                    }
                }
                else if (!cycleGate && rule.WhileKey.Length > 0 && (rule.Kind is not ("status" or "buff" or "ready" or "stacks" or "rounds") || rule.On.Length == 0 || rule.GainWhileHolstered > 0 || rule.WhileKey == rule.Key ||
                    !gateKinds.TryGetValue(rule.WhileKey, out var gate) || rule.WhileFull && gate != "stacks"))
                { Error("bad-sim-trigger", path + ".whileKey", "whileKey needs a status, buff, ready, stacks or rounds rule with an event, and no gainWhileHolstered, and another buff, ready, stacks or rounds rule's key; whileFull needs a stacks key"); }
                else if (rule.WhileFull && rule.WhileKey.Length == 0) { Error("bad-sim-trigger", path + ".whileFull", "whileFull needs a whileKey"); }
                if (!double.IsFinite(rule.WhileArmorBelow) || rule.WhileArmorBelow < 0 || rule.WhileArmorBelow > 1 ||
                    rule.WhileArmorBelow > 0 && (rule.Kind is not ("buff" or "ready") || rule.On.Length == 0))
                { Error("bad-sim-trigger", path + ".whileArmorBelow", "whileArmorBelow needs a buff or ready rule with an event and a share of max armor above 0 up to 1"); }
                if (rule.EveryGroup.Length > 0 && (rule.Kind is not ("buff" or "stacks" or "ready") || rule.Every <= 0 || rule.CooldownFromEnd))
                { Error("bad-sim-trigger", path + ".everyGroup", "everyGroup needs a buff, stacks or ready rule with an every above 0, not from its end"); }
                else if (rule.EveryGroup.Length > 0 && triggers.Where(other => other.EveryGroup == rule.EveryGroup) is var members &&
                    (members.Select(other => other.Talent).Distinct(StringComparer.Ordinal).Count() < 2 || members.Any(other => other.Every != rule.Every)))
                { Error("bad-sim-trigger", path + ".everyGroup", "everyGroup needs rules from two or more talents, all with the same every"); }
                if (!rule.ChanceFits)
                { Error("bad-sim-trigger", path + ".chance", "chance needs a buff, ready or rounds rule with an event, or a status rule with applyOnHit, and a share above 0 up to 1"); }
                if (rule.RequiresContext is not null)
                {
                    if (rule.Kind is not ("buff" or "ready" or "stacks") || rule.On.Length == 0)
                    { Error("bad-sim-trigger", path + ".requires", "requires needs a buff, stacks or ready rule with an event"); }
                    Requires(rule.RequiresContext, path + ".requires");
                    // A fight rule always runs in a fight, so the fight context would gate nothing (ADR 0023).
                    if (rule.RequiresContext.ContainsKey(GamePack.FightContextSelector))
                    { Error("bad-sim-trigger", path + ".requires." + GamePack.FightContextSelector, "A fight rule always runs in a fight; fight_context gates modifiers only"); }
                    // The fight decides once, at its start, so a key some rule changes during it can't gate a rule.
                    // Nor full armor, always full at the start, which the fight then follows (ADR 0050).
                    foreach (var key in rule.RequiresContext.Keys.Where(ArmorKey).Order(StringComparer.Ordinal))
                    { Error("bad-sim-trigger", path + ".requires." + key, $"{Q(key)} follows the player's armor in fights, and a rule's requires is decided at the start, where armor is full"); }
                    // Nor a Decoy draw's key (ADR 0053), off at the start, before any Decoy is out.
                    foreach (var key in rule.RequiresContext.Keys.Where(DrawKey).Order(StringComparer.Ordinal))
                    { Error("bad-sim-trigger", path + ".requires." + key, $"{Q(key)} follows a Decoy's draw in fights, and a rule's requires is decided at the start, before any Decoy is out"); }
                    // Nor a cover timer's key (ADR 0057), which follows time in cover.
                    foreach (var key in rule.RequiresContext.Keys.Where(TimerKey).Order(StringComparer.Ordinal))
                    { Error("bad-sim-trigger", path + ".requires." + key, $"{Q(key)} follows time in cover in fights, and a rule's requires is decided at the start"); }
                    // Nor a tier key (ADR 0063), which follows the enemies present.
                    foreach (var key in rule.RequiresContext.Keys.Where(TierKey).Order(StringComparer.Ordinal))
                    { Error("bad-sim-trigger", path + ".requires." + key, $"{Q(key)} follows the tiers of the enemies present in fights, and a rule's requires is decided at the start"); }
                    // Nor an idle key (ADR 0056), which follows the skills' uses and cooldowns.
                    foreach (var key in rule.RequiresContext.Keys.Where(key => IdleKey(key) || AgentKey(key)).Order(StringComparer.Ordinal))
                    { Error("bad-sim-trigger", path + ".requires." + key, $"{Q(key)} follows the skills' uses and cooldowns in fights, and a rule's requires is decided at the start"); }
                    foreach (var key in rule.RequiresContext.Keys.Where(key => triggers.Any(other => other.Drives(key)) ||
                        pack.Simulation.Skills.Any(skill => skill.Zones?.Key == key) || CoverStacksKey(key) || SkillStacksKey(key) || ArmorStacksKey(key) || RepairStacksKey(key) || SwapStacksKey(key) || SwapCycleKey(key) || ClockKey(key)).Order(StringComparer.Ordinal))
                    { Error("bad-sim-trigger", $"{path}.requires.{key}", $"{Q(key)} is driven by a rule, so it can't gate one; use whileKey"); }
                }
                if (rule.WhileStatAtLeast is { } statGate && (rule.Kind is not ("buff" or "ready") || rule.On.Length == 0 || !stats.Contains(statGate.Stat) ||
                    !double.IsFinite(statGate.Value) || rule.WhileKey.Length > 0 || rule.WhileArmorBelow > 0))
                { Error("bad-sim-trigger", path + ".whileStatAtLeast", "whileStatAtLeast needs a buff or ready rule with an event, a known stat, a finite value and no other gate"); }
                // ADR 0058: its complement, below a value; one stat gate a rule.
                if (rule.WhileStatBelow is { } belowGate && (rule.Kind is not ("buff" or "ready") || rule.On.Length == 0 || !stats.Contains(belowGate.Stat) ||
                    !double.IsFinite(belowGate.Value) || rule.WhileKey.Length > 0 || rule.WhileArmorBelow > 0 || rule.WhileStatAtLeast is not null))
                { Error("bad-sim-trigger", path + ".whileStatBelow", "whileStatBelow needs a buff or ready rule with an event, a known stat, a finite value and no other gate"); }
                if ((rule.On == "target_death" || rule.Also.Any(gain => gain.On == "target_death")) && rule.Kind is not ("buff" or "stacks" or "ready" or "lockout" or "rounds"))
                { Error("bad-sim-trigger", path + ".on", "target_death reaches buff, stacks, ready, lockout and rounds rules only"); }
                if ((rule.On == "skill_use" || rule.Also.Any(gain => gain.On == "skill_use") || rule.OtherEvents.Contains("skill_use")) && rule.Kind is not ("buff" or "stacks" or "ready" or "lockout" or "rounds"))
                { Error("bad-sim-trigger", path + ".on", "skill_use reaches buff, stacks, ready, lockout and rounds rules only (ADR 0044)"); }
                // ADR 0077 stage 2: a grenade's throw, hit, effect (ADR 0078) and kill reach the same kinds only.
                if (new[] { rule.On }.Concat(rule.Also.Select(gain => gain.On)).Concat(rule.OtherEvents).Any(GrenadeEvents.Contains) &&
                    rule.Kind is not ("buff" or "stacks" or "ready" or "lockout" or "rounds"))
                { Error("bad-sim-trigger", path + ".on", "grenade_throw, grenade_hit, grenade_effect and grenade_kill reach buff, stacks, ready, lockout and rounds rules only (ADR 0077)"); }
                // A rounds key (ADR 0043) is the rounds' own: on while the weapon in hand has some, so no other kind of rule may drive it.
                if (rule.MaxMagazines != 0 && rule.Kind != "rounds")
                { Error("bad-sim-trigger", path + ".maxMagazines", "maxMagazines caps a rounds rule's rounds only"); }
                if (rule.Kind == "rounds" && triggers.Any(other => other.Key == rule.Key && other.Kind != "rounds"))
                { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is a rounds key, so only rounds rules may hold it"); }
                // ADR 0072: a fixed grant, to a weapon slot, of one kind out of several.
                if ((rule.GrantRounds != 0 || rule.ToSlot.Length > 0 || !rule.OneOf.IsDefaultOrEmpty) && rule.Kind != "rounds")
                { Error("bad-sim-trigger", path + (rule.GrantRounds != 0 ? ".grantRounds" : rule.ToSlot.Length > 0 ? ".toSlot" : ".oneOf"), "grantRounds, toSlot and oneOf go on rounds rules only"); }
                if (rule.Kind == "rounds" && rule.ToSlot.Length > 0 && !pack.Slots.Any(slot => slot.Weapon && slot.ID == rule.ToSlot))
                { Error("bad-sim-trigger", path + ".toSlot", $"{Q(rule.ToSlot)} is not a weapon slot"); }
                if (rule.Kind == "rounds" && rule.OneOf.Any(key => !(selectors.TryGetValue(key, out var kind) && kind.Values is ["true"]) ||
                    triggers.Any(other => other.Key == key && other.Kind != "rounds")))
                { Error("bad-sim-trigger", path + ".oneOf", "Each oneOf key is a true-only selector that only rounds rules may hold"); }
                // ADR 0069: a gate shut while rounds are fired, a grant waiting for the reload, and a grant short of the magazine, on rounds rules.
                if (rule.WhileOff.Length > 0 && (rule.Kind != "rounds" || !triggers.Any(other => other.Kind == "rounds" && other.Drives(rule.WhileOff))))
                { Error("bad-sim-trigger", path + ".whileOff", "whileOff goes on a rounds rule, and names a rounds key"); }
                if ((rule.AtReloadEnd || rule.LessRounds != 0) && rule.Kind != "rounds")
                { Error("bad-sim-trigger", path + (rule.AtReloadEnd ? ".atReloadEnd" : ".lessRounds"), "atReloadEnd and lessRounds go on rounds rules only"); }
                // ADR 0044: a cooldown from a stat, in place of every; and a gate on another skill cooling, on a skill's use.
                if (rule.EveryStat.Length > 0 && (rule.Kind is not ("buff" or "ready") || rule.On.Length == 0 || rule.Every != 0 || rule.EveryGroup.Length > 0 || rule.EveryPerType ||
                    rule.CooldownFromEnd || !stats.Contains(rule.EveryStat)))
                { Error("bad-sim-trigger", path + ".everyStat", "everyStat needs a buff or ready rule with an event, without every, everyGroup, everyPerType or cooldownFromEnd, and a declared stat"); }
                if (rule.WhileOtherSkillCooling && (rule.Kind is not ("buff" or "ready") || rule.On != "skill_use" || rule.Also.Length > 0))
                { Error("bad-sim-trigger", path + ".whileOtherSkillCooling", "whileOtherSkillCooling needs a buff or ready rule on skill_use, with no other gains"); }
                // ADR 0058: a talent's repair sends talent_repair, so a rule hearing it can't grant one, or it would feed itself; nor refill,
                // as the event can come in the middle of a shot, before it spends its round.
                if ((rule.Grant is "armor_repair" or "missing_armor_repair" || rule.Refill) && (rule.On == "talent_repair" || rule.Also.Any(gain => gain.On == "talent_repair")))
                { Error("bad-sim-trigger", path + ".grant", "A rule gaining on talent_repair can't grant an armor repair or refill"); }
                // ADR 0069: gear hears a status's or a blast's kill too, with no shot behind it to put rounds back.
                if (rule.Grant == "magazine_share" && !weaponTalents.Contains(rule.Talent))
                { Error("bad-sim-trigger", path + ".grant", $"A magazine_share grant needs a weapon's talent, and {Q(rule.Talent)} isn't one"); }
                // ADR 0046: a status put on at once when the player's statuses newly go on, each drawing its chance.
                if (!rule.ApplyNowFits || rule.OnStatuses.Any(status => !Statuses.Contains(status)) || rule.ChanceStat.Length > 0 && !stats.Contains(rule.ChanceStat))
                { Error("bad-sim-trigger", path + ".applyNow", "applyNow, onStatuses and chanceStat go on a status rule on status_applied with a duration: distinct known statuses, not its own, and a declared stat; no count, every, within, whileKey, also or applyOnHit"); }
                // ADR 0046: a buff on a status newly on from the player (Ember Engine's debuff), lasting that status's run, held off by a roll's flag.
                if (!rule.NewlyOnFits || rule.WhileNewlyOn.Length > 0 && !Statuses.Contains(rule.WhileNewlyOn) ||
                    rule.DurationBonusStat.Length > 0 && (!rule.DurationFromStatus || !stats.Contains(rule.DurationBonusStat)) ||
                    rule.BlockedBy.Length > 0 && !triggers.Any(other => other.Talent == rule.BlockedBy && other.ApplyNow && other.BlockFor > 0))
                { Error("bad-sim-trigger", path + ".whileNewlyOn", "whileNewlyOn needs a known status on a buff on status_applied with no other gains or whileStatus; durationFromStatus stands for its duration, durationBonusStat (a declared stat) needs it, and blockedBy names the talent of an applyNow rule with a blockFor"); }
                // ADR 0055: a buff on any of several statuses newly on, from any source (Galvanize's four).
                if (!rule.AnyNewlyOnFits || rule.WhileAnyNewlyOn.Any(status => !Statuses.Contains(status)))
                { Error("bad-sim-trigger", path + ".whileAnyNewlyOn", "whileAnyNewlyOn needs distinct known statuses on a buff on status_applied with no other gains, whileStatus or whileNewlyOn"); }
                // ADR 0045: a bonus for the skill used, held per skill slot, so its key is that rule's alone and nothing in the player's state reads it.
                if (!rule.ForSkillUsedFits || rule.ForSkillUsed && (triggers.Any(other => other.Key == rule.Key && !other.ForSkillUsed) ||
                    triggers.Any(other => other.WhileKey == rule.Key)))
                { Error("bad-sim-trigger", path + ".forSkillUsed", "forSkillUsed needs a timed buff on skill_use, with no also or whileOtherSkillCooling, on a key no other kind of rule holds and no rule gates on"); }
                // A rule that steps aside without a distance leaves its key to the user, so every rule holding the key must, and no gate may read it.
                if (rule.AssumeWithoutDistance && rule.Kind is "buff" or "stacks" && triggers.Any(other => other.Key == rule.Key && !other.AssumeWithoutDistance))
                { Error("bad-sim-trigger", path + ".assumeWithoutDistance", $"Every rule on {Q(rule.Key)} assumes without a distance, or none"); }
                if (rule.WhileKey.Length > 0 && triggers.Any(other => other.Key == rule.WhileKey && other.AssumeWithoutDistance))
                { Error("bad-sim-trigger", path + ".whileKey", $"{Q(rule.WhileKey)} is the user's setting in a fight without a distance, so it can't gate a rule"); }
                if (rule.DurationStat.Length > 0 && (!(rule.Kind is "buff" or "ready" || rule.Kind == "stacks" && rule.On.Length > 0 && rule.GainWhileHolstered == 0) || rule.Duration != 0 || !stats.Contains(rule.DurationStat)))
                { Error("bad-sim-trigger", path + ".durationStat", "durationStat needs a buff or ready rule, or a stacks rule with an event and no gainWhileHolstered, without a duration and a declared stat"); }
                if (rule.GrantAmountStat.Length > 0 && !stats.Contains(rule.GrantAmountStat))
                { Error("unknown-stat", path + ".grantAmountStat", $"Unknown stat {Q(rule.GrantAmountStat)}"); }
                if (rule.ActiveAfter != 0 && (rule.Kind is not ("buff" or "ready") || rule.On.Length == 0 || !double.IsFinite(rule.ActiveAfter) ||
                    rule.ActiveAfter is <= 0 or > SimTriggerDefinition.MaximumActiveAfter))
                { Error("bad-sim-trigger", path + ".activeAfter", "activeAfter needs a buff or ready rule with an event and a time above 0 up to 600"); }
                // Versatile's weapon types (ADR 0019): tags some weapon carries, for a type gate or a cooldown per type.
                if (!rule.WeaponTypes.IsDefaultOrEmpty && (!rule.DifferentTypes && !rule.EveryPerType ||
                    rule.WeaponTypes.Distinct(StringComparer.Ordinal).Count() != rule.WeaponTypes.Length || rule.WeaponTypes.Any(tag => !weaponTags.Contains(tag))))
                { Error("bad-sim-trigger", path + ".weaponTypes", "weaponTypes must be distinct tags carried by some weapon item, for differentTypes or everyPerType"); }
                if (!rule.WeaponTags.IsDefaultOrEmpty)
                {
                    if (rule.Kind is not ("buff" or "stacks" or "ready" or "lockout"))
                    { Error("bad-sim-trigger", path + ".weaponTags", "Only buff, stacks, ready and lockout rules take weaponTags"); }
                    else if (rule.WeaponTags.Distinct(StringComparer.Ordinal).Count() != rule.WeaponTags.Length || rule.WeaponTags.Any(tag => !weaponTags.Contains(tag)))
                    { Error("bad-sim-trigger", path + ".weaponTags", "weaponTags must be distinct tags carried by some weapon item"); }
                }
                Integer(rule.Max, path + ".max", "A trigger max");
                Integer(rule.MaxWith?.Max ?? 0, path + ".maxWith.max", "A trigger's raised max");
                Integer(rule.Count, path + ".count", "A trigger count");
                Integer(rule.Gain, path + ".gain", "A trigger gain");
                Integer(rule.AtLeast, path + ".atLeast", "A trigger atLeast");
                Integer(rule.PoolMax, path + ".poolMax", "A trigger poolMax");
                for (var also = 0; also < rule.Also.Length; also++)
                {
                    Integer(rule.Also[also].Gain, $"{path}.also[{also}].gain", "An also gain");
                    Integer(rule.Also[also].Count, $"{path}.also[{also}].count", "An also count");
                }
                // A key that is not a numeric input is a condition the simulator sets: it must be a
                // declared selector, and phase values must be among that selector's values.
                selectors.TryGetValue(rule.Key, out var condition);
                if (!numericInputs.Contains(rule.Key) && condition is null)
                { Error("unknown-selector", path + ".key", $"Trigger key {Q(rule.Key)} is neither a numeric input nor a declared selector"); }
                // Full armor and the armor passes' keys follow the player's armor (ADR 0050), so no rule holds them.
                if (ArmorKey(rule.Key)) { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is set from the player's armor in fights, so no rule may hold it"); }
                // A Decoy draw's key follows the Decoy (ADR 0053), so no rule holds it either.
                if (DrawKey(rule.Key)) { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is set from a Decoy's draw in fights, so no rule may hold it"); }
                if (TimerKey(rule.Key)) { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is set from time in cover in fights, so no rule may hold it"); }
                if (IdleKey(rule.Key) || AgentKey(rule.Key)) { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is set from the skills' uses and cooldowns in fights, so no rule may hold it"); }
                if (ArmorKey(rule.Bank)) { Error("bad-sim-trigger", path + ".bank", $"{Q(rule.Bank)} is set from the player's armor in fights, so no rule may bank on it"); }
                // A target count's keys follow the enemies targeting the player (ADR 0051), so no rule holds them either.
                if (TargetCountKey(rule.Key)) { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is set from the enemies targeting the player in fights, so no rule may hold it"); }
                if (TargetCountKey(rule.Bank)) { Error("bad-sim-trigger", path + ".bank", $"{Q(rule.Bank)} is set from the enemies targeting the player in fights, so no rule may bank on it"); }
                // A slot count's key follows its skill slot's cooling (ADR 0054), so no rule holds it either.
                if (SkillStacksKey(rule.Key)) { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is set from a skill slot's cooling in fights, so no rule may hold it"); }
                if (SkillStacksKey(rule.Bank)) { Error("bad-sim-trigger", path + ".bank", $"{Q(rule.Bank)} is set from a skill slot's cooling in fights, so no rule may bank on it"); }
                // So does a bonus armor count's (ADR 0059), from the player's bonus armor.
                if (ArmorStacksKey(rule.Key)) { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is set from the player's bonus armor in fights, so no rule may hold it"); }
                if (ArmorStacksKey(rule.Bank)) { Error("bad-sim-trigger", path + ".bank", $"{Q(rule.Bank)} is set from the player's bonus armor in fights, so no rule may bank on it"); }
                // And a repairing count's (ADR 0059), from hits taken.
                if (RepairStacksKey(rule.Key)) { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is set from hits taken in fights, so no rule may hold it"); }
                if (RepairStacksKey(rule.Bank)) { Error("bad-sim-trigger", path + ".bank", $"{Q(rule.Bank)} is set from hits taken in fights, so no rule may bank on it"); }
                // And a swap count's (ADR 0059), from the weapon's hits and swaps.
                if (SwapStacksKey(rule.Key)) { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is set from a weapon's hits and swaps in fights, so no rule may hold it"); }
                if (SwapStacksKey(rule.Bank)) { Error("bad-sim-trigger", path + ".bank", $"{Q(rule.Bank)} is set from a weapon's hits and swaps in fights, so no rule may bank on it"); }
                if (ClockKey(rule.Key)) { Error("bad-sim-trigger", path + ".key", $"{Q(rule.Key)} is set from a skill clock in fights, so no rule may hold it"); }
                if (ClockKey(rule.Bank)) { Error("bad-sim-trigger", path + ".bank", $"{Q(rule.Bank)} is set from a skill clock in fights, so no rule may bank on it"); }
                if (rule.Kind is not ("cycle" or "distance" or "magazine")) { continue; }
                for (var phase = 0; phase < rule.Phases.Length; phase++)
                {
                    if (condition is not null && rule.Phases[phase].Value.Length > 0 && !condition.Values.Contains(rule.Phases[phase].Value))
                    { Error("unknown-selector-value", $"{path}.phases[{phase}].value", $"{Q(rule.Phases[phase].Value)} is not a value of selector {Q(rule.Key)}"); }
                }
                for (var phase = 0; phase < rule.Phases.Length; phase++)
                {
                    var value = rule.Phases[phase];
                    if (value.Value.Length == 0 || !(value.Until > 0) || phase > 0 && value.Until <= rule.Phases[phase - 1].Until || rule.Kind == "magazine" && value.Until > 1)
                    {
                        Error("bad-sim-trigger", $"{path}.phases[{phase}]", rule.Kind switch
                        {
                            "distance" => "Distance phases need values and rising distances",
                            "cycle" => "Cycle phases need values and rising end times",
                            _ => "Magazine phases need values and rising shares of the magazine up to 1"
                        });
                    }
                }
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var skills = pack.Simulation.Skills;
            for (var i = 0; i < skills.Length; i++)
            {
                var rule = skills[i];
                var path = $"simulation.skills[{i}]";
                var skill = pack.ActiveSkills.FirstOrDefault(skill => skill.ID == rule.Skill);
                if (skill is null) { Error("bad-sim-skill", path, $"Unknown skill {Q(rule.Skill)}"); continue; }
                if (!seen.Add(rule.Skill)) { Error("bad-sim-skill", path, $"Skill {Q(rule.Skill)} has two rules"); continue; }
                foreach (var id in new[] { rule.Rate, rule.Window, rule.Cooldown, rule.Impact, rule.Impacts, rule.Shield, rule.Regeneration, rule.Stock, rule.StatusRate, rule.StatusWindow, rule.ImpactInterval, rule.Area, rule.AreaFull, rule.ImpactSpacing, rule.ImpactsWithin, rule.Lasts, rule.Capacity, rule.Targets, rule.ImpactRepair, rule.KillChance, rule.Repair, rule.RepairCount, rule.RepairCloud, rule.ChargeFor, rule.Refresh, rule.DecoyHealth, rule.TargetFactor })
                {
                    if (id.Length > 0 && !skill.PreviewOutputs.Any(output => output.ID == id))
                    { Error("bad-sim-skill", path, $"Skill {Q(rule.Skill)} has no preview output {Q(id)}"); }
                }
                if (rule.Shield.Length > 0)
                {
                    if (rule.Cooldown.Length == 0 || rule.Rate.Length > 0 || rule.Window.Length > 0 || rule.Impact.Length > 0 || rule.Status.Length > 0)
                    { Error("bad-sim-skill", path, "A shield rule takes its health and a cooldown only"); }
                    foreach (var slot in rule.Weapons.Where(slot => !weaponSlots.Contains(slot)))
                    { Error("bad-sim-skill", path, $"Unknown weapon slot {Q(slot)}"); }
                }
                else if (rule.Weapons.Length > 0 || rule.ExcludeTags.Length > 0 || rule.Regeneration.Length > 0)
                { Error("bad-sim-skill", path, "Only shield rules take weapons, excludeTags or regeneration"); }
                // ADR 0032: a skill whose use holds a buff (skill_out) needs only its window and cooldown.
                else if (!CompleteSkillRule(rule) && !(rule.Window.Length > 0 && rule.Cooldown.Length > 0 &&
                    (rule.DecoyHealth.Length > 0 || rule.Zones is not null || rule.Revive is not null || triggers.Any(trigger => trigger.Talent == rule.Skill && trigger.On == "skill_out"))))
                { Error("bad-sim-skill", path, "A skill rule needs a window with a rate or a status and a cycle, or an impact and a cooldown"); }
                if (rule.Impacts.Length > 0 && rule.Impact.Length == 0) { Error("bad-sim-skill", path, "impacts needs an impact"); }
                if (rule.ImpactInterval.Length > 0 && rule.Impacts.Length == 0) { Error("bad-sim-skill", path, "impactInterval needs impacts"); }
                // ADR 0027: one impact on each of several enemies, the Firefly's alone; an area, repeated impacts or a status don't go with it.
                if (rule.Targets.Length > 0 && (rule.Impact.Length == 0 || rule.Impacts.Length > 0 || rule.Area.Length > 0 || rule.Status.Length > 0 || rule.Rate.Length > 0))
                { Error("bad-sim-skill", path + ".targets", "targets needs an impact, with no impacts, area, status or rate"); }
                // ADR 0070: spaced impacts along the line (the Bombardier Drone), and impacts landing on each enemy near the enemy being shot
                // (the Shrapnel Trap's stuck mines). Each reaches by distance alone, so it carries no status, rate, targets or kill; a stock
                // or a shield doesn't go with it.
                if (rule.ImpactSpacing.Length > 0 && (rule.ImpactInterval.Length == 0 || rule.Area.Length == 0 || rule.Status.Length > 0 || rule.Rate.Length > 0 ||
                    rule.Targets.Length > 0 || rule.KillChance.Length > 0 || rule.Stock.Length > 0 || rule.ImpactsWithin.Length > 0))
                { Error("bad-sim-skill", path + ".impactSpacing", "impactSpacing needs impacts with an impactInterval and an area, with no status, rate, targets, kill, stock or impactsWithin"); }
                if (rule.ImpactsWithin.Length > 0 && (rule.Impact.Length == 0 || rule.ImpactInterval.Length > 0 || rule.Status.Length > 0 || rule.Rate.Length > 0 ||
                    rule.Targets.Length > 0 || rule.KillChance.Length > 0 || rule.Stock.Length > 0))
                { Error("bad-sim-skill", path + ".impactsWithin", "impactsWithin needs an impact, landing together, with no status, rate, targets, kill or stock"); }
                // ADR 0070: a use that stays out after its impacts (a trap's duration), its cooldown starting at its end.
                if (rule.Lasts.Length > 0 && (!rule.CooldownFromEnd || rule.Impact.Length == 0 || rule.Window.Length > 0 || rule.Rate.Length > 0 || rule.Shield.Length > 0))
                { Error("bad-sim-skill", path + ".lasts", "lasts needs an impact and a cooldown from the use's end, with no window, rate or shield"); }
                // ADR 0070: a use ending sooner when its impacts on the enemies in reach take its capacity (the Shrapnel Trap's stuck mines).
                if ((rule.Capacity.Length > 0 || rule.FullEnd != 0) && (rule.Capacity.Length == 0 || rule.ImpactsWithin.Length == 0 || rule.Lasts.Length == 0 ||
                    !double.IsFinite(rule.FullEnd) || rule.FullEnd <= 0 || rule.FullEnd < rule.ImpactDelay || rule.FullEnd > SimSkillDefinition.MaximumUseDelay))
                { Error("bad-sim-skill", path + ".capacity", $"capacity and fullEnd go together, beside impactsWithin and lasts; fullEnd is above 0, no sooner than the impactDelay, up to {SimSkillDefinition.MaximumUseDelay:G} s"); }
                // ADR 0028: a repair to the player at each impact, and the time from a use's last impact to its end.
                // Impacts without an interval land together as one, which would repair once for them all.
                if (rule.ImpactRepair.Length > 0 && (rule.Impact.Length == 0 || rule.Impacts.Length > 0 && rule.ImpactInterval.Length == 0))
                { Error("bad-sim-skill", path + ".impactRepair", "impactRepair needs an impact, and impacts with an impactInterval"); }
                // ADR 0030: a repair landing after its impact; a skill used only once the player's armor is below a share of its maximum.
                if (rule.RepairDelay != 0 && (rule.ImpactRepair.Length == 0 || !double.IsFinite(rule.RepairDelay) || rule.RepairDelay < 0 || rule.RepairDelay > SimSkillDefinition.MaximumUseDelay))
                { Error("bad-sim-skill", path + ".repairDelay", $"repairDelay needs an impactRepair, and is above 0 up to {SimSkillDefinition.MaximumUseDelay:G} s"); }
                if (rule.UseArmorBelow != 0 && (!double.IsFinite(rule.UseArmorBelow) || rule.UseArmorBelow <= 0 || rule.UseArmorBelow > 1 || rule.Shield.Length > 0))
                { Error("bad-sim-skill", path + ".useArmorBelow", "useArmorBelow is a share of maximum armor above 0 up to 1, and not on a shield"); }
                // ADR 0030: a repair skill repairs and deals nothing, is used only once the player's armor falls, and checks through its window.
                // ADR 0031: a buff hive's charges are timed the same way, with no armor test, each lasting chargeFor.
                if (rule.Repair.Length > 0 && rule.ChargeFor.Length > 0) { Error("bad-sim-skill", path + ".chargeFor", "A rule repairs or charges, not both"); }
                if (rule.ChargeFor.Length > 0 && (rule.RepairBelow != 0 || rule.RepairCloud.Length > 0 || rule.UseArmorBelow != 0))
                { Error("bad-sim-skill", path + ".chargeFor", "A charging rule takes no repairBelow, repairCloud or useArmorBelow"); }
                // ADR 0031: the Artificer's charges go to other skills' running uses, each adding its refresh seconds to the use.
                if (rule.ChargeSkills && rule.ChargeFor.Length == 0) { Error("bad-sim-skill", path + ".chargeSkills", "chargeSkills needs chargeFor"); }
                if (rule.Refresh.Length > 0 && !rule.ChargeSkills) { Error("bad-sim-skill", path + ".refresh", "refresh needs chargeSkills"); }
                // ADR 0034: a skill drawing fire holds a window, draws hits on its health, and deals, repairs or charges nothing; with charges
                // several decoys would be out at once, and a delay would leave it out before its effects.
                // Its cooldown runs from its end, so a decoy spent early comes back no later than one that lasts.
                if (rule.DecoyHealth.Length > 0 && (rule.Window.Length == 0 || rule.Cooldown.Length == 0 || !rule.CooldownFromEnd || rule.CooldownAfter != 0 ||
                    rule.Impact.Length > 0 || rule.Rate.Length > 0 || rule.Status.Length > 0 || rule.Repair.Length > 0 || rule.ChargeFor.Length > 0 ||
                    rule.Shield.Length > 0 || rule.Stock.Length > 0 || rule.ImpactDelay != 0 || rule.FarImpactDelay != 0 || rule.Area.Length > 0 ||
                    rule.Targets.Length > 0 || rule.KillChance.Length > 0 || rule.UseArmorBelow != 0 || rule.HolsteredEvery != 0))
                {
                    Error("bad-sim-skill", path + ".decoyHealth",
                        "decoyHealth needs a window and a cooldown from its end, and no damage, status, repair, charges, shield, stock, delay, area, targets, kill or armor wait");
                }
                // ADR 0036: a skill marking zones marks one enemy for its window and does nothing else. Its key is set in the fight, so it
                // must be a selector with only the value "true" that nothing else sets. Its use holds no skill_out buff.
                if (rule.Zones is { } zones)
                {
                    if (rule.Window.Length == 0 || rule.Cooldown.Length == 0 || rule.Impact.Length > 0 || rule.Rate.Length > 0 || rule.Status.Length > 0 ||
                        rule.Repair.Length > 0 || rule.ChargeFor.Length > 0 || rule.Shield.Length > 0 || rule.Stock.Length > 0 || rule.ImpactDelay != 0 ||
                        rule.FarImpactDelay != 0 || rule.Area.Length > 0 || rule.Targets.Length > 0 || rule.KillChance.Length > 0 || rule.UseArmorBelow != 0 ||
                        rule.HolsteredEvery != 0 || rule.DecoyHealth.Length > 0)
                    {
                        Error("bad-sim-skill", path + ".zones",
                            "zones needs a window and a cooldown, and no damage, status, repair, charges, shield, stock, delay, area, targets, kill, armor wait or decoy");
                    }
                    if (skills.Take(i).Any(other => other.Zones is not null)) { Error("bad-sim-skill", path + ".zones", "Only one skill marks zones"); }
                    if (zones.Count.Length == 0 || zones.Health.Length == 0 ||
                        new[] { zones.Count, zones.Health, zones.Factor }.Any(id => id.Length > 0 && !skill.PreviewOutputs.Any(output => output.ID == id)))
                    { Error("bad-sim-skill", path + ".zones", $"zones needs a count and a health, and these and its factor are preview outputs of {Q(rule.Skill)}"); }
                    Stat(zones.Share, path + ".zones.share");
                    Stat(zones.Multiplier, path + ".zones.multiplier");
                    if (zones.Key.Length > 0 && (!selectors.TryGetValue(zones.Key, out var marked) || marked.Values is not ["true"] || zones.Key == CoverSelector || ArmorKey(zones.Key) || triggers.Any(trigger => trigger.Drives(zones.Key) && !trigger.MarksEnemy || trigger.Bank == zones.Key) ||
                        pack.Simulation.HeadshotCycles.Any(cycle => cycle.Key == zones.Key) || pack.Simulation.Pools.Any(pool => pool.Key == zones.Key) || CoverStacksKey(zones.Key)))
                    { Error("bad-sim-skill", path + ".zones.key", "A zones key is a selector with only the value true, not the cover, that no headshot cycle and no trigger holds, but a buff on each enemy (target_death)"); }
                }
                // ADR 0037: a skill reviving its user does nothing else, and its cooldown runs from its end, which a revive brings forward.
                if (rule.Revive is { } revive)
                {
                    if (rule.Window.Length == 0 || rule.Cooldown.Length == 0 || !rule.CooldownFromEnd || rule.Impact.Length > 0 || rule.Rate.Length > 0 ||
                        rule.Status.Length > 0 || rule.Repair.Length > 0 || rule.ChargeFor.Length > 0 || rule.Shield.Length > 0 || rule.Stock.Length > 0 ||
                        rule.ImpactDelay != 0 || rule.FarImpactDelay != 0 || rule.Area.Length > 0 || rule.Targets.Length > 0 || rule.KillChance.Length > 0 ||
                        rule.UseArmorBelow != 0 || rule.HolsteredEvery != 0 || rule.DecoyHealth.Length > 0 || rule.Zones is not null)
                    {
                        Error("bad-sim-skill", path + ".revive",
                            "revive needs a window and a cooldown from its end, and no damage, status, repair, charges, shield, stock, delay, area, targets, kill, armor wait, decoy or zones");
                    }
                    if (skills.Take(i).Any(other => other.Revive is not null)) { Error("bad-sim-skill", path + ".revive", "Only one skill revives its user"); }
                    if (new[] { revive.Armor, revive.Seconds }.Any(id => !skill.PreviewOutputs.Any(output => output.ID == id)))
                    { Error("bad-sim-skill", path + ".revive", $"revive's armor and seconds are preview outputs of {Q(rule.Skill)}"); }
                    if (!(revive.PoolShare is > 0 and <= 1) || !(revive.DamageTaken is > 0 and <= 1) || !(revive.BleedSeconds is > 0 and <= 600) ||
                        !(revive.ImmuneSeconds is >= 0 and <= 60) || !(revive.EndAfter is >= 0 and <= 60))
                    { Error("bad-sim-skill", path + ".revive", "revive's poolShare and damageTaken are above 0 up to 1, its bleedSeconds above 0 up to 600, and its immuneSeconds and endAfter 0 to 60"); }
                }
                // Stage 2c: its pulses while holstered, each landing a lag later.
                // A hive is holstered from its cooldown's start, so one whose cooldown runs from its use, or one with charges, has no holstered
                // time to tell.
                if (rule.HolsteredEvery != 0 && (!rule.ChargeSkills || !rule.CooldownFromEnd || rule.Stock.Length > 0 || !double.IsFinite(rule.HolsteredEvery) ||
                    rule.HolsteredEvery < SimSkillDefinition.MinimumHolsteredEvery || rule.HolsteredEvery > SimSkillDefinition.MaximumRepairEvery))
                {
                    Error("bad-sim-skill", path + ".holsteredEvery",
                        $"holsteredEvery needs chargeSkills, cooldownFromEnd and no stock, and is {SimSkillDefinition.MinimumHolsteredEvery:G} up to {SimSkillDefinition.MaximumRepairEvery:G} s");
                }
                if (rule.HolsteredLag != 0 && (rule.HolsteredEvery == 0 || !double.IsFinite(rule.HolsteredLag) || rule.HolsteredLag < 0 || rule.HolsteredLag > SimSkillDefinition.MaximumUseDelay))
                { Error("bad-sim-skill", path + ".holsteredLag", $"holsteredLag needs holsteredEvery, and is 0 up to {SimSkillDefinition.MaximumUseDelay:G} s"); }
                if (rule.Repair.Length > 0 || rule.ChargeFor.Length > 0)
                {
                    if (rule.Impact.Length > 0 || rule.Rate.Length > 0 || rule.Status.Length > 0 || rule.StatusRate.Length > 0 || rule.Area.Length > 0 || rule.Targets.Length > 0 ||
                        rule.KillChance.Length > 0 || rule.Shield.Length > 0)
                    { Error("bad-sim-skill", path + ".repair", "A repair or charging rule deals no damage: no impact, rate, status, area, targets, kill or shield"); }
                    if (rule.Repair.Length > 0 && rule.UseArmorBelow <= 0) { Error("bad-sim-skill", path + ".repair", "A repair rule is used only once the player's armor falls (useArmorBelow)"); }
                    // Its use's end, and so a cooldown from it, comes from its repairs; a delayed use or a cooldown after it don't go with that.
                    if (rule.ImpactDelay != 0 || rule.FarImpactDelay != 0 || rule.CooldownAfter != 0)
                    { Error("bad-sim-skill", path + ".repair", "A repair rule takes no impactDelay, farImpactDelay or cooldownAfter"); }
                    // A count ends a use; with charges, uses overlap, and a count would end none.
                    if (rule.RepairCount.Length > 0 && rule.Stock.Length > 0) { Error("bad-sim-skill", path + ".repairCount", "repairCount doesn't go with stock"); }
                    if (!double.IsFinite(rule.RepairEvery) || rule.RepairEvery <= 0 || rule.RepairEvery > SimSkillDefinition.MaximumRepairEvery)
                    { Error("bad-sim-skill", path + ".repairEvery", $"repairEvery is above 0 up to {SimSkillDefinition.MaximumRepairEvery:G} s"); }
                    if (!double.IsFinite(rule.RepairLag) || rule.RepairLag < 0 || rule.RepairLag > SimSkillDefinition.MaximumUseDelay)
                    { Error("bad-sim-skill", path + ".repairLag", $"repairLag is 0 up to {SimSkillDefinition.MaximumUseDelay:G} s"); }
                    if (!double.IsFinite(rule.RepairBelow) || rule.RepairBelow < 0 || rule.RepairBelow > 1)
                    { Error("bad-sim-skill", path + ".repairBelow", "repairBelow is a share of maximum armor up to 1 (0 for below full)"); }
                }
                else if (rule.RepairEvery != 0 || rule.RepairLag != 0 || rule.RepairBelow != 0 || rule.RepairCount.Length > 0 || rule.RepairCloud.Length > 0)
                { Error("bad-sim-skill", path + ".repair", "repairEvery, repairLag, repairBelow, repairCount and repairCloud need a repair or chargeFor"); }
                // ADR 0029: an armor-only impact; a delay from a use to its effects, longer beyond a distance; a cooldown starting after the use.
                if (rule.ArmorOnly && (rule.Impact.Length == 0 || rule.Shield.Length > 0)) { Error("bad-sim-skill", path + ".armorOnly", "armorOnly needs an impact"); }
                static bool UseDelay(double value) => double.IsFinite(value) && value >= 0 && value <= SimSkillDefinition.MaximumUseDelay;
                if (!UseDelay(rule.ImpactDelay) || !UseDelay(rule.FarImpactDelay) || !UseDelay(rule.CooldownAfter))
                { Error("bad-sim-skill", path, $"impactDelay, farImpactDelay and cooldownAfter are 0 up to {SimSkillDefinition.MaximumUseDelay:G} s"); }
                if ((rule.FarImpactDelay != 0 || rule.FarFrom != 0) && (rule.ImpactDelay == 0 || rule.FarImpactDelay == 0 || !double.IsFinite(rule.FarFrom) || rule.FarFrom <= 0 || rule.FarFrom > 100))
                { Error("bad-sim-skill", path + ".farFrom", "farImpactDelay and farFrom (above 0 up to 100 m) go together, beside an impactDelay"); }
                // A cooldown from the use's end would start before a delayed use's effects land, unless the use ends at least that long after
                // its last impact, with no window of its own (ADR 0070: the Bombardier Drone dies after its last bomb lands).
                if ((rule.ImpactDelay != 0 || rule.CooldownAfter != 0) && (rule.Shield.Length > 0 || rule.Stock.Length > 0 ||
                    rule.CooldownFromEnd && (rule.CooldownAfter != 0 || rule.FarImpactDelay != 0 || rule.Window.Length > 0 || rule.Impact.Length == 0 || rule.EndDelay < rule.ImpactDelay)))
                { Error("bad-sim-skill", path, "impactDelay and cooldownAfter don't go on a shield, a stocked skill or a cooldown from the use's end, but for an impactDelay on impacts with no window whose endDelay is no shorter"); }
                // ADR 0029: an outright kill names its chance, the enemy profiles it reaches, once each, and its delay, beside an impact.
                var targetProfiles = pack.NumericContextInputs.FirstOrDefault(input => input.ID == "enemy_target")?.Options.Select(option => (int)option.Value).ToHashSet() ?? [];
                if ((rule.KillChance.Length > 0 || !rule.KillProfiles.IsDefaultOrEmpty || rule.KillDelay != 0) &&
                    (rule.KillChance.Length == 0 || rule.Impact.Length == 0 || rule.KillProfiles.IsDefaultOrEmpty || rule.KillProfiles.Distinct().Count() != rule.KillProfiles.Length ||
                     rule.KillProfiles.Any(profile => profile <= 0 || !targetProfiles.Contains(profile)) || !double.IsFinite(rule.KillDelay) || rule.KillDelay < 0 ||
                     rule.KillDelay > SimSkillDefinition.MaximumUseDelay ||
                     // Once per enemy per use: one impact a use, on the enemy being shot and its area alone.
                     rule.Impacts.Length > 0 || rule.Stock.Length > 0 || rule.Targets.Length > 0))
                { Error("bad-sim-skill", path + ".killChance", $"killChance, killProfiles (enemy_target profiles, once each) and killDelay (0 up to {SimSkillDefinition.MaximumUseDelay:G} s) go together, beside one impact a use (no impacts, stock or targets)"); }
                if (rule.TargetFactor.Length > 0 && (rule.Impact.Length == 0 && rule.Rate.Length == 0 || rule.Shield.Length > 0))
                { Error("bad-sim-skill", path + ".targetFactor", "targetFactor needs an impact or a rate, and isn't a shield's"); }
                if (rule.CooldownAfter != 0 && rule.CooldownFromEnd) { Error("bad-sim-skill", path + ".cooldownAfter", "cooldownAfter is for a cooldown from the use; use endDelay from its end"); }
                if (rule.EndDelay != 0 && (!rule.CooldownFromEnd || !double.IsFinite(rule.EndDelay) || rule.EndDelay < 0 || rule.EndDelay > SimSkillDefinition.MaximumEndDelay))
                { Error("bad-sim-skill", path + ".endDelay", $"endDelay needs a cooldown from the use's end, and is above 0 up to {SimSkillDefinition.MaximumEndDelay:G} s"); }
                // An area is an impact's (ADR 0016), a control status's (ADR 0017) or a status window's (a cloud, ADR 0024); a rate or a
                // shield stays on one enemy.
                if (rule.Area.Length > 0 && rule.Impact.Length == 0 && !rule.ControlStatus && rule.StatusRate.Length == 0)
                { Error("bad-sim-skill", path + ".area", "An area needs an impact, a control status or a status window (statusRate)"); }
                else if (rule.Area.Length > 0 && rule.Shield.Length > 0) { Error("bad-sim-skill", path + ".area", "A shield takes no area"); }
                // An area's falloff (R107): the full-damage radius and the share at the edge go together, on a rule with an area.
                if ((rule.AreaFull.Length > 0 || rule.AreaEdge != 0) && (rule.Area.Length == 0 || rule.AreaFull.Length == 0))
                { Error("bad-sim-skill", path + ".areaFull", "areaFull and areaEdge go together, on a rule with an area"); }
                else if (rule.AreaFull.Length > 0 && rule.Impact.Length == 0)
                { Error("bad-sim-skill", path + ".areaFull", "A falloff is an impact's: a control status goes on whole"); }
                else if (rule.AreaFull.Length > 0 && (!double.IsFinite(rule.AreaEdge) || rule.AreaEdge is <= 0 or > 1))
                { Error("bad-sim-skill", path + ".areaEdge", "areaEdge is the share at the area's edge, above 0 up to 1"); }
                if (rule.Status.Length > 0 && !Statuses.Contains(rule.Status)) { Error("bad-sim-skill", path, $"Unknown status {Q(rule.Status)}"); }
                // A control status goes on for the window's duration (ADR 0017), so it needs a control status and a window.
                if (rule.ControlStatus && (rule.Status is not ("shocked" or "disoriented" or "ensnared" or "blinded" or "disrupted") || rule.Window.Length == 0))
                { Error("bad-sim-skill", path + ".controlStatus", "controlStatus needs a control status (shocked, disoriented, ensnared, blinded or disrupted) and a window"); }
                else if (rule.ControlStatus && rule.Shield.Length > 0) { Error("bad-sim-skill", path + ".controlStatus", "A shield takes no controlStatus"); }
                // ADR 0035: an area measured from the player is a control status's alone; an impact's or a cloud's stays the enemy being shot's.
                if (rule.AreaFromPlayer && (!rule.ControlStatus || rule.Area.Length == 0 || rule.Impact.Length > 0 || rule.Rate.Length > 0 || rule.StatusRate.Length > 0))
                { Error("bad-sim-skill", path + ".areaFromPlayer", "areaFromPlayer goes on a control status with an area, and no impact, rate or status damage"); }
                if (rule.Stock.Length > 0 ? rule.Cooldown.Length == 0 || rule.CooldownFromEnd || rule.Shield.Length > 0 || !double.IsFinite(rule.StockInterval) || rule.StockInterval <= 0 : rule.StockInterval != 0)
                { Error("bad-sim-skill", path, "stock needs a cooldown that doesn't run from a use's end, and a positive stockInterval"); }
                if ((rule.StatusRate.Length > 0 || rule.StatusWindow.Length > 0 || rule.StatusArmorBonus.Length > 0) &&
                    (rule.StatusRate.Length == 0 || rule.StatusWindow.Length == 0 || !DamagingStatuses.Contains(rule.Status)))
                { Error("bad-sim-skill", path, "statusRate and statusWindow go together, on a rule with a burn, bleed or poison"); }
                if (rule.StatusArmorBonus.Length > 0) { Stat(rule.StatusArmorBonus, path + ".statusArmorBonus"); }
                // A skill's poison on other enemies (an area, a spread, a pass-on) ticks by its statusDamage row, so a poison skill needs one;
                // burn and bleed rows are already required wherever copies tick.
                if (rule.Status == "poisoned" && !pack.Simulation.StatusDamage.Any(damage => damage.Status == "poisoned"))
                { Error("bad-sim-skill", path + ".status", "A skill's poison needs a statusDamage row for poisoned, for its copies on other enemies to tick"); }
                // A repair rule's amount may be read live too (ADR 0031, the owner's call after R151: the Fixer's), each check reading it.
                if (rule.RateRead.Length > 0 && (rule.RateRead != "live" || rule.Rate.Length == 0 && rule.Repair.Length == 0))
                { Error("bad-sim-skill", path, "rateRead is live, and needs a rate or a repair"); }
                if (rule.RateArmorBonus.Length > 0)
                {
                    if (rule.Rate.Length == 0) { Error("bad-sim-skill", path, "rateArmorBonus needs a rate"); }
                    Stat(rule.RateArmorBonus, path + ".rateArmorBonus");
                }
                // ADR 0027: a gate on the user's settings, read once for the fight. A shield is placed by the fight's own scheduler.
                if (rule.RequiresContext is not null)
                {
                    Requires(rule.RequiresContext, path + ".requires");
                    if (rule.Shield.Length > 0) { Error("bad-sim-skill", path + ".requires", "A shield takes no requires"); }
                    if (rule.RequiresContext.ContainsKey(GamePack.FightContextSelector))
                    { Error("bad-sim-skill", path + ".requires." + GamePack.FightContextSelector, "A fight rule always runs in a fight; fight_context gates modifiers only"); }
                    // The gate is read once, so a key the fight sets as it goes can't be one: a trigger's, a headshot cycle's (ADR 0021),
                    // a pool's (ADR 0048), a cover count's (ADR 0049), a zone mark's (ADR 0036), the cover a cover cycle holds, full armor
                    // (ADR 0050), a target count's (ADR 0051), a Decoy draw's (ADR 0053), a slot count's (ADR 0054), an idle key (ADR 0056), a tier
                    // key (ADR 0063) or a status cycle's (ADR 0079).
                    foreach (var key in rule.RequiresContext.Keys.Where(key => pack.Simulation.Triggers.Any(other => other.Drives(key)) ||
                        pack.Simulation.HeadshotCycles.Any(cycle => cycle.Key == key) || pack.Simulation.Pools.Any(pool => pool.Key == key) || CoverStacksKey(key) || skills.Any(other => other.Zones?.Key == key) || key == CoverSelector || ArmorKey(key) ||
                        TargetCountKey(key) || DrawKey(key) || IdleKey(key) || TimerKey(key) || AgentKey(key) || SkillStacksKey(key) || ArmorStacksKey(key) || RepairStacksKey(key) || SwapStacksKey(key) || SwapCycleKey(key) || ClockKey(key) || TierKey(key) || StatusCycleKey(key)).Order(StringComparer.Ordinal))
                    { Error("bad-sim-skill", $"{path}.requires.{key}", $"{Q(key)} is driven in fights, so it can't gate a skill"); }
                }
            }
            var damaged = new HashSet<string>(StringComparer.Ordinal);
            var statusDamage = pack.Simulation.StatusDamage;
            for (var i = 0; i < statusDamage.Length; i++)
            {
                var rule = statusDamage[i];
                var path = $"simulation.statusDamage[{i}]";
                if (!DamagingStatuses.Contains(rule.Status)) { Error("bad-sim-status-damage", path + ".status", $"Status {Q(rule.Status)} deals no damage over time"); }
                else if (!damaged.Add(rule.Status)) { Error("bad-sim-status-damage", path + ".status", $"Status {Q(rule.Status)} has two damage rules"); }
                Stat(rule.Tick, path + ".tick");
                if (rule.ArmorBonus.Length > 0) { Stat(rule.ArmorBonus, path + ".armorBonus"); }
                if (rule.DurationBonus.Length > 0) { Stat(rule.DurationBonus, path + ".durationBonus"); }
                // ADR 0046: the key is a true-only selector that only buffs held on each enemy turn on, and no rule gates on.
                if (rule.TakenFactor is { } factor)
                {
                    Stat(factor.Stat, path + ".takenFactor.stat");
                    if (!HiddenFactorKey(factor.Key) || statusDamage.Count(other => other.TakenFactor?.Key == factor.Key) > 1 ||
                        pack.Simulation.TakenFactors.Any(row => row.Key == factor.Key))
                    { Error("bad-sim-status-damage", path + ".takenFactor.key", "takenFactor's key needs a true-only selector held only by buffs reset on target_death (not forSkillUsed), that no rule, blast or requires gates on, no zone mark sets and no other factor names"); }
                    if (factor.ArmorOnly) { Error("bad-sim-status-damage", path + ".takenFactor.armorOnly", "armorOnly applies only to a simulation.takenFactors row"); }
                }
                if (!(rule.Period >= MinimumTickPeriod && rule.Period <= MaximumTickPeriod))
                { Error("bad-sim-status-damage", path + ".period", $"A tick period must be from {MinimumTickPeriod} to {MaximumTickPeriod} seconds"); }
            }
            // A talent's own damage over time (Toxic Delivery): the total splits into equal ticks, one per period.
            var damagingTalents = new HashSet<string>(StringComparer.Ordinal);
            var talentDamage = pack.Simulation.TalentDamage;
            for (var i = 0; i < talentDamage.Length; i++)
            {
                var rule = talentDamage[i];
                var path = $"simulation.talentDamage[{i}]";
                if (!talents.Contains(rule.Talent)) { Error("bad-sim-talent-damage", path + ".talent", $"Unknown talent {Q(rule.Talent)}"); }
                else if (!damagingTalents.Add(rule.Talent)) { Error("bad-sim-talent-damage", path + ".talent", $"Talent {Q(rule.Talent)} has two damage rules"); }
                if (rule.On.Length == 0 || !Events.Contains(rule.On)) { Error("bad-sim-talent-damage", path + ".on", "Talent damage needs a simulator event"); }
                else if (GrenadeEvents.Contains(rule.On)) { Error("bad-sim-talent-damage", path + ".on", "Talent damage doesn't start on a grenade's event (ADR 0077)"); }
                Stat(rule.Total, path + ".total");
                var ticks = rule.Duration / rule.Period;
                if (!(rule.Period >= MinimumTickPeriod && rule.Period <= MaximumTickPeriod) || !(rule.Duration > 0 && rule.Duration <= 600) ||
                    Math.Abs(ticks - Math.Round(ticks)) > 1e-9)
                { Error("bad-sim-talent-damage", path + ".period", $"A talent damage period must be from {MinimumTickPeriod} to {MaximumTickPeriod} seconds and divide a duration up to 600"); }
                if (rule.MaxStacks is < 1 or > MaximumTalentDamageStacks)
                { Error("bad-sim-talent-damage", path + ".maxStacks", $"A talent debuff's stacks must be from 1 to {MaximumTalentDamageStacks}"); }
                // ADR 0076 stage 3 (Afterburn): the stacks it detonates on every enemy are held on each enemy and reset by its event.
                if (rule.EveryEnemy && !pack.Simulation.Triggers.Any(trigger => trigger.Talent == rule.Talent && trigger.Kind == "stacks" &&
                        (trigger.ResetOn == "target_death" || trigger.ConsumeOn == "target_death") && (trigger.ResetOn == rule.On || trigger.AlsoResetOn == rule.On)))
                {
                    Error("bad-sim-talent-damage", path + ".everyEnemy", "everyEnemy needs a stacks rule of the talent held on each enemy (a target_death reset or consume) " +
                        "that the row's event resets");
                }
            }
            // A copy of a skill's own burn or bleed ticks as the player's (ADR 0015), so both need their statusDamage rows.
            bool SkillCopiesTick() => pack.Simulation.StatusDamage.Any(damage => damage.Status == "burning") && pack.Simulation.StatusDamage.Any(damage => damage.Status == "bleeding");
            const string SkillCopiesTickMessage = "skillStatuses needs statusDamage rows for burning and bleeding, for the copies to tick";
            // A talent's debuff or status passing on at a death (ADR 0013): one per talent. A debuff needs the talent's talentDamage row
            // and goes to the nearest enemy; a status needs a share of its duration, and may go to all in reach.
            var passing = new HashSet<string>(StringComparer.Ordinal);
            var passOns = pack.Simulation.PassOns;
            for (var i = 0; i < passOns.Length; i++)
            {
                var rule = passOns[i];
                var path = $"simulation.passOns[{i}]";
                if (rule.Status.Length == 0 ? !talentDamage.Any(damage => damage.Talent == rule.Talent) : !talents.Contains(rule.Talent))
                { Error("bad-sim-pass-on", path + ".talent", rule.Status.Length == 0 ? $"Talent {Q(rule.Talent)} has no talentDamage debuff to pass on" : $"Unknown talent {Q(rule.Talent)}"); }
                else if (!passing.Add(rule.Talent)) { Error("bad-sim-pass-on", path + ".talent", $"Talent {Q(rule.Talent)} has two pass-ons"); }
                // The share may come from a stat instead (Proliferation's 75%), read when a fight starts.
                if (rule.Status.Length == 0 ? rule.Share != 0 || rule.ShareStat.Length > 0 || rule.To is not ("" or "nearest")
                    : !(Statuses.Contains(rule.Status) || rule.Status == "any") || (rule.ShareStat.Length > 0 ? rule.Share != 0 : !double.IsFinite(rule.Share) || rule.Share is <= 0 or > 1) ||
                        rule.To is not ("" or "nearest" or "all"))
                { Error("bad-sim-pass-on", path + ".status", "A status pass-on needs a known status or any, a share above 0 up to 1 or a shareStat in its place, and to nearest or all; a debuff's takes neither a share nor all"); }
                else if (DamagingStatuses.Contains(rule.Status) && !pack.Simulation.StatusDamage.Any(damage => damage.Status == rule.Status))
                { Error("bad-sim-pass-on", path + ".status", $"A pass-on's {Q(rule.Status)} needs a statusDamage row to tick"); }
                // A debuff's shareStat is refused above, whatever it names.
                if (rule.Status.Length > 0 && rule.ShareStat.Length > 0) { Stat(rule.ShareStat, path + ".shareStat"); }
                // A skill has no debuff stacks, so only a status pass-on takes its statuses (ADR 0015).
                if (rule.SkillStatuses && rule.Status is not ("any" or "burning" or "bleeding"))
                { Error("bad-sim-pass-on", path + ".skillStatuses", "Only a pass-on of any status, burning or bleeding takes skillStatuses (a skill's poison passes on with any), and a skill has no debuff stacks"); }
                else if (rule.SkillStatuses && !SkillCopiesTick()) { Error("bad-sim-pass-on", path + ".skillStatuses", SkillCopiesTickMessage); }
                // The reach likewise (Proliferation's 15 m).
                if (rule.WithinStat.Length > 0)
                {
                    if (rule.Within != 0) { Error("bad-sim-pass-on", path + ".within", "A pass-on takes within or withinStat, not both"); }
                    Stat(rule.WithinStat, path + ".withinStat");
                }
                else if (!double.IsFinite(rule.Within) || rule.Within <= 0 || rule.Within > SimPassOnDefinition.MaximumWithin)
                { Error("bad-sim-pass-on", path + ".within", $"A pass-on reaches above 0 up to {SimPassOnDefinition.MaximumWithin:G} metres"); }
            }
            // A talent's status spread to other enemies (ADR 0013): one per talent.
            var spreading = new HashSet<string>(StringComparer.Ordinal);
            var spreads = pack.Simulation.Spreads;
            for (var i = 0; i < spreads.Length; i++)
            {
                var rule = spreads[i];
                var path = $"simulation.spreads[{i}]";
                if (!talents.Contains(rule.Talent)) { Error("bad-sim-spread", path + ".talent", $"Unknown talent {Q(rule.Talent)}"); }
                else if (!spreading.Add(rule.Talent)) { Error("bad-sim-spread", path + ".talent", $"Talent {Q(rule.Talent)} has two spreads"); }
                // ADR 0047: a chain from one skill's own burn or bleed, its reach from a stat or its within, repeating while that status holds.
                if (rule.FromSkill.Length > 0)
                {
                    // Its own status's rate (statusRate) is what the chain reads, at the skill's ticks; the copies tick by the status's row.
                    if (pack.Simulation.Skills.FirstOrDefault(skill => skill.Skill == rule.FromSkill) is not { Status: "burning" or "bleeding", StatusRate.Length: > 0 } row)
                    { Error("bad-sim-spread", path + ".fromSkill", "fromSkill needs a skill whose fight row applies burning or bleeding with a statusRate"); }
                    else if (!pack.Simulation.StatusDamage.Any(damage => damage.Status == row.Status))
                    { Error("bad-sim-spread", path + ".fromSkill", $"A chain of {Q(row.Status)} needs its statusDamage row, for the copies to tick"); }
                    if (rule.SkillStatuses || rule.Every != 0) { Error("bad-sim-spread", path + ".fromSkill", "A chain from a skill takes no skillStatuses and no every"); }
                    if (!double.IsFinite(rule.Repeat) || rule.Repeat is < 0.1 or > 60) { Error("bad-sim-spread", path + ".repeat", "A chain from a skill repeats every 0.1 to 60 seconds"); }
                }
                else if (rule.WithinStat.Length > 0 || rule.Repeat != 0) { Error("bad-sim-spread", path + ".fromSkill", "withinStat and repeat need fromSkill"); }
                if (rule.WithinStat.Length > 0)
                {
                    if (!stats.Contains(rule.WithinStat)) { Error("bad-sim-spread", path + ".withinStat", $"Unknown stat {Q(rule.WithinStat)}"); }
                    if (rule.Within != 0) { Error("bad-sim-spread", path + ".within", "A spread takes within or withinStat, not both"); }
                }
                else if (!double.IsFinite(rule.Within) || rule.Within <= 0 || rule.Within > SimSpreadDefinition.MaximumWithin)
                { Error("bad-sim-spread", path + ".within", $"A spread reaches above 0 up to {SimSpreadDefinition.MaximumWithin:G} metres"); }
                if (!double.IsFinite(rule.Every) || rule.Every is < 0 or > 600) { Error("bad-sim-spread", path + ".every", "A spread's cooldown is from 0 to 600 seconds"); }
                if (rule.SkillStatuses && !SkillCopiesTick()) { Error("bad-sim-spread", path + ".skillStatuses", SkillCopiesTickMessage); }
            }
            // A talent's trap on the enemies it tagged (ADR 0013, The Trap): one per talent.
            var trapping = new HashSet<string>(StringComparer.Ordinal);
            var traps = pack.Simulation.Traps;
            for (var i = 0; i < traps.Length; i++)
            {
                var rule = traps[i];
                var path = $"simulation.traps[{i}]";
                if (!talents.Contains(rule.Talent)) { Error("bad-sim-trap", path + ".talent", $"Unknown talent {Q(rule.Talent)}"); }
                else if (!trapping.Add(rule.Talent)) { Error("bad-sim-trap", path + ".talent", $"Talent {Q(rule.Talent)} has two traps"); }
                if (!double.IsFinite(rule.TagAfter) || rule.TagAfter is < 0 or > 10) { Error("bad-sim-trap", path + ".tagAfter", "A tag takes from 0 to 10 seconds of hits"); }
                if (rule.MaxTags is < 1 or > SimTrapDefinition.MaximumTags) { Error("bad-sim-trap", path + ".maxTags", $"A trap tags from 1 to {SimTrapDefinition.MaximumTags} enemies"); }
                if (!Statuses.Contains(rule.Status)) { Error("bad-sim-trap", path + ".status", $"Unknown status {Q(rule.Status)}"); }
                else if (DamagingStatuses.Contains(rule.Status) && !pack.Simulation.StatusDamage.Any(damage => damage.Status == rule.Status))
                { Error("bad-sim-trap", path + ".status", $"A trap's {Q(rule.Status)} needs a statusDamage row to tick"); }
                if (!double.IsFinite(rule.StatusDuration) || rule.StatusDuration is <= 0 or > 600) { Error("bad-sim-trap", path + ".statusDuration", "A trap's status lasts above 0 up to 600 seconds"); }
                if (!double.IsFinite(rule.Every) || rule.Every is < 0 or > 600) { Error("bad-sim-trap", path + ".every", "A trap's cooldown is from 0 to 600 seconds"); }
                if (!double.IsFinite(rule.Cut) || rule.Cut is < 0 or > 600) { Error("bad-sim-trap", path + ".cut", "A trap's cut is from 0 to 600 seconds"); }
            }
            // A talent's share of a pellet's damage to others holding its key (ADR 0042): one per talent, on a crit pellet, on its own buff held per enemy.
            var sharing = new HashSet<string>(StringComparer.Ordinal);
            var shares = pack.Simulation.Shares;
            for (var i = 0; i < shares.Length; i++)
            {
                var rule = shares[i];
                var path = $"simulation.shares[{i}]";
                if (!talents.Contains(rule.Talent)) { Error("bad-sim-share", path + ".talent", $"Unknown talent {Q(rule.Talent)}"); }
                else if (!sharing.Add(rule.Talent)) { Error("bad-sim-share", path + ".talent", $"Talent {Q(rule.Talent)} has two shares"); }
                if (rule.On != "crit_pellet") { Error("bad-sim-share", path + ".on", "A share goes on crit_pellet"); }
                if (!pack.Simulation.Triggers.Any(trigger => trigger.Talent == rule.Talent && trigger.Key == rule.Key && trigger.MarksEnemy) ||
                    pack.Simulation.Triggers.Any(trigger => trigger.Drives(rule.Key) && !trigger.MarksEnemy))
                { Error("bad-sim-share", path + ".key", "A share's key is its talent's buff held on each enemy, and only such buffs hold it"); }
                Stat(rule.Share, path + ".share");
            }
            // A talent's redirect of weapon damage to another enemy (ADR 0013, Bewildered): one per talent.
            var redirecting = new HashSet<string>(StringComparer.Ordinal);
            var redirects = pack.Simulation.Redirects;
            for (var i = 0; i < redirects.Length; i++)
            {
                var rule = redirects[i];
                var path = $"simulation.redirects[{i}]";
                if (!talents.Contains(rule.Talent)) { Error("bad-sim-redirect", path + ".talent", $"Unknown talent {Q(rule.Talent)}"); }
                else if (!redirecting.Add(rule.Talent)) { Error("bad-sim-redirect", path + ".talent", $"Talent {Q(rule.Talent)} has two redirects"); }
                if (!double.IsFinite(rule.Share) || rule.Share is <= 0 or >= 1) { Error("bad-sim-redirect", path + ".share", "A redirect moves a share above 0 and below 1 of each hit"); }
                if (!double.IsFinite(rule.Within) || rule.Within <= 0 || rule.Within > SimRedirectDefinition.MaximumWithin)
                { Error("bad-sim-redirect", path + ".within", $"A redirect reaches above 0 up to {SimRedirectDefinition.MaximumWithin:G} metres"); }
            }
            // A talent's blast on other enemies (ADR 0013): one per talent and event.
            var blasting = new HashSet<(string, string)>();
            var blasts = pack.Simulation.Blasts;
            for (var i = 0; i < blasts.Length; i++)
            {
                var rule = blasts[i];
                var path = $"simulation.blasts[{i}]";
                if (!talents.Contains(rule.Talent)) { Error("bad-sim-blast", path + ".talent", $"Unknown talent {Q(rule.Talent)}"); }
                if (!BlastEvents.Contains(rule.On))
                { Error("bad-sim-blast", path + ".on", "A blast needs an event about an enemy: a hit or a kill, by the weapon or a skill"); }
                else if (!blasting.Add((rule.Talent, rule.On))) { Error("bad-sim-blast", path + ".on", $"Talent {Q(rule.Talent)} has two blasts on {Q(rule.On)}"); }
                if (rule.Amount.Length > 0) { Stat(rule.Amount, path + ".amount"); }
                // ADR 0041: Full Flag's gate on the dead enemy's keys, and its size from the dead enemy's pools. ADR 0072: or a rounds key, on while
                // the weapon in hand fires those rounds (Reassigned's explosive rounds).
                if (rule.WhileKeys.Distinct(StringComparer.Ordinal).Count() != rule.WhileKeys.Length ||
                    rule.WhileKeys.Any(key => !pack.Simulation.Triggers.Any(trigger => trigger.Key == key && trigger.Kind is "buff" or "ready" or "stacks" or "rounds" ||
                        trigger.Kind == "rounds" && trigger.OneOf.Contains(key))))
                { Error("bad-sim-blast", path + ".whileKeys", "whileKeys are distinct keys of buff, ready, stacks or rounds rules"); }
                if (rule.AmountFromVictim && rule.Amount.Length > 0) { Error("bad-sim-blast", path + ".amountFromVictim", "A blast takes amount or amountFromVictim, not both"); }
                if (rule.VictimArmorShare.Length > 0)
                {
                    if (!rule.AmountFromVictim) { Error("bad-sim-blast", path + ".victimArmorShare", "victimArmorShare needs amountFromVictim"); }
                    Stat(rule.VictimArmorShare, path + ".victimArmorShare");
                }
                // A blast as big as its dead enemy can kill a fresh one, so it needs keys held on each enemy, which a fresh one hasn't: the chain ends.
                if (rule.AmountFromVictim && (rule.WhileKeys.IsDefaultOrEmpty || rule.WhileKeys.Any(key => !pack.Simulation.Triggers.Where(trigger => trigger.Key == key)
                        .All(trigger => trigger.ResetOn == "target_death" || trigger.AlsoResetOn == "target_death" || trigger.ConsumeOn == "target_death"))))
                { Error("bad-sim-blast", path + ".whileKeys", "amountFromVictim needs whileKeys, each held on each enemy (every rule on it cleared at target_death)"); }
                if (rule.ReceiverFactor.Length > 0)
                {
                    if (rule.Amount.Length == 0 && !rule.AmountFromVictim) { Error("bad-sim-blast", path + ".receiverFactor", "receiverFactor needs a blast that deals damage"); }
                    Stat(rule.ReceiverFactor, path + ".receiverFactor");
                }
                if (rule.AmountFromVictim && rule.On is not ("kill" or "headshot_kill" or "skill_kill"))
                { Error("bad-sim-blast", path + ".amountFromVictim", "amountFromVictim needs a kill, whose enemy's pools it reads"); }
                if (rule.Amount.Length == 0 && !rule.AmountFromVictim && rule.Status.Length == 0 && rule.Mark.Length == 0)
                { Error("bad-sim-blast", path + ".amount", "A blast needs an amount, a status or a mark"); }
                if (rule.Mark.Length > 0 && !pack.Simulation.Triggers.Any(trigger => trigger.Talent == rule.Talent && trigger.Key == rule.Mark && trigger.Kind == "stacks" &&
                    (trigger.ResetOn == "target_death" || trigger.ConsumeOn == "target_death") && trigger.Pool.Length == 0 && trigger.Bank.Length == 0 && trigger.WhileKey.Length == 0))
                { Error("bad-sim-blast", path + ".mark", $"A blast's mark names a stacks rule of {Q(rule.Talent)} cleared at target_death, held per enemy, with no pool, bank or whileKey"); }
                if (rule.WithinStat.Length > 0)
                {
                    if (rule.Within != 0) { Error("bad-sim-blast", path + ".within", "A blast takes within or withinStat, not both"); }
                    Stat(rule.WithinStat, path + ".withinStat");
                }
                // ADR 0072: one landing on its own enemy may reach nobody else (Reassigned's explosive rounds).
                else if (!double.IsFinite(rule.Within) || rule.Within < 0 || rule.Within == 0 && !rule.OnTarget || rule.Within > SimBlastDefinition.MaximumWithin)
                { Error("bad-sim-blast", path + ".within", $"A blast reaches above 0 up to {SimBlastDefinition.MaximumWithin:G} metres, or 0 with onTarget for its own enemy only"); }
                if (rule.Status.Length > 0 ? !Statuses.Contains(rule.Status) || !double.IsFinite(rule.StatusDuration) || rule.StatusDuration is <= 0 or > 600 : rule.StatusDuration != 0)
                { Error("bad-sim-blast", path + ".status", "A blast's status needs a known status and a duration above 0 up to 600; without one, no duration"); }
                else if (DamagingStatuses.Contains(rule.Status) && !pack.Simulation.StatusDamage.Any(damage => damage.Status == rule.Status))
                { Error("bad-sim-blast", path + ".status", $"A blast's {Q(rule.Status)} needs a statusDamage row to tick"); }
                if (rule.FixedDuration && rule.Status.Length == 0) { Error("bad-sim-blast", path + ".fixedDuration", "fixedDuration needs a status"); }
                // ADR 0072: one with no reach lands on its own enemy only, and its status and mark go only to others.
                if (rule.Within == 0 && rule.WithinStat.Length == 0 && (rule.Status.Length > 0 || rule.Mark.Length > 0))
                { Error("bad-sim-blast", path + (rule.Status.Length > 0 ? ".status" : ".mark"), "A blast with no reach puts no status or mark on others"); }
                if (!double.IsFinite(rule.TargetWithin) || rule.TargetWithin < 0 || rule.TargetWithin > SimBlastDefinition.MaximumWithin)
                { Error("bad-sim-blast", path + ".targetWithin", $"targetWithin is up to {SimBlastDefinition.MaximumWithin:G} metres, or 0 for any"); }
                // A marked rule's key would read 0 where the blast can't go off, not the user's setting.
                if (rule.TargetWithin > 0 && rule.Mark.Length > 0) { Error("bad-sim-blast", path + ".targetWithin", "A blast that marks takes no targetWithin"); }
                if (rule.WeaponOnly && rule.On is "skill_hit" or "skill_kill") { Error("bad-sim-blast", path + ".weaponOnly", "A skill's event has no weapon behind it"); }
                // ADR 0062: Binary Trigger's explosion lands on the enemy hit too, by its amount.
                if (rule.OnTarget && (rule.Amount.Length == 0 || rule.On is "kill" or "crit_kill" or "headshot_kill" or "skill_kill" or "skill_hit"))
                { Error("bad-sim-blast", path + ".onTarget", "onTarget needs an amount and a weapon's hit event, whose enemy is still there to take it"); }
            }
        }

        // Consecutive-headshot cycles (ADR 0021): one per talent, on a tag some weapon carries, a true-only selector no trigger drives,
        // known stats, and a kill threshold from 1.
        private void HeadshotCycles()
        {
            var cycles = pack.Simulation.HeadshotCycles;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var stats = pack.Stats.Select(stat => stat.ID).ToHashSet(StringComparer.Ordinal);
            var weaponTags = pack.Items.Where(item => pack.Slots.Any(slot => slot.ID == item.Slot && slot.Weapon)).SelectMany(item => item.Tags).ToHashSet(StringComparer.Ordinal);
            var driven = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < cycles.Length; i++)
            {
                var cycle = cycles[i];
                var path = $"simulation.headshotCycles[{i}]";
                if (pack.Talents.All(talent => talent.ID != cycle.Talent)) { Error("bad-sim-headshot-cycle", path + ".talent", $"Unknown talent {Q(cycle.Talent)}"); }
                else if (!seen.Add(cycle.Talent)) { Error("bad-sim-headshot-cycle", path + ".talent", $"Talent {Q(cycle.Talent)} has two cycles"); }
                if (!weaponTags.Contains(cycle.WeaponTag)) { Error("bad-sim-headshot-cycle", path + ".weaponTag", $"No weapon carries the tag {Q(cycle.WeaponTag)}"); }
                var selector = pack.Selectors.FirstOrDefault(entry => entry.ID == cycle.Key);
                if (selector is null || selector.Values.Length != 1 || selector.Values[0] != "true" || driven.Contains(cycle.Key) || ArmorKey(cycle.Key))
                { Error("bad-sim-headshot-cycle", path + ".key", "A cycle's key needs a selector with only the value true that no trigger drives"); }
                foreach (var (stat, field) in new[] { (cycle.Repair, "repair"), (cycle.BonusArmorCap, "bonusArmorCap"), (cycle.Allowance, "allowance") })
                {
                    if (!stats.Contains(stat)) { Error("unknown-stat", $"{path}.{field}", $"Unknown stat {Q(stat)}"); }
                }
                if (cycle.KillFrom is < 1 or > 100) { Error("bad-sim-headshot-cycle", path + ".killFrom", "A cycle's kill threshold is from 1 to 100"); }
            }
        }

        // A talent's pool of empowered hits (ADR 0048): one a talent, its own true-only key, weapon tags some weapon carries, a count, rolls whose
        // weights sum to at most 1 on known stats, a cap and a timer.
        private void Pools()
        {
            var pools = pack.Simulation.Pools;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var stats = pack.Stats.Select(stat => stat.ID).ToHashSet(StringComparer.Ordinal);
            var weaponTags = pack.Items.Where(item => pack.Slots.Any(slot => slot.ID == item.Slot && slot.Weapon)).SelectMany(item => item.Tags).ToHashSet(StringComparer.Ordinal);
            // Keys the fight already drives: triggers' and their banks, headshot cycles', zone marks', the cover and full armor.
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Append(CoverSelector).Append(FullArmorSelector).Concat(pack.Simulation.ArmorPasses.Select(row => row.Key)).ToHashSet(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < pools.Length; i++)
            {
                var pool = pools[i];
                var path = $"simulation.pools[{i}]";
                if (pack.Talents.All(talent => talent.ID != pool.Talent)) { Error("bad-sim-pool", path + ".talent", $"Unknown talent {Q(pool.Talent)}"); }
                else if (!seen.Add(pool.Talent)) { Error("bad-sim-pool", path + ".talent", $"Talent {Q(pool.Talent)} has two pools"); }
                var selector = pack.Selectors.FirstOrDefault(entry => entry.ID == pool.Key);
                if (selector is null || selector.Values is not ["true"] || taken.Contains(pool.Key) || !keys.Add(pool.Key))
                { Error("bad-sim-pool", path + ".key", "A pool's key needs a selector with only the value true that no trigger, cycle or other pool drives"); }
                if (pool.WeaponTags.IsDefaultOrEmpty || pool.WeaponTags.Any(tag => !weaponTags.Contains(tag)) || pool.WeaponTags.Distinct(StringComparer.Ordinal).Count() != pool.WeaponTags.Length)
                { Error("bad-sim-pool", path + ".weaponTags", "A pool needs distinct weapon tags that some weapon carries"); }
                if (pool.Count is < 1 or > 100) { Error("bad-sim-pool", path + ".count", "A pool's count is from 1 to 100"); }
                if (pool.Max is < 1 or > 100) { Error("bad-sim-pool", path + ".max", "A pool's cap is from 1 to 100"); }
                if (!double.IsFinite(pool.Duration) || pool.Duration is <= 0 or > 600) { Error("bad-sim-pool", path + ".duration", "A pool's timer is above 0 up to 600 seconds"); }
                if (pool.Rolls.IsDefaultOrEmpty || pool.Rolls.Any(roll => !double.IsFinite(roll.Weight) || roll.Weight is <= 0 or > 1) || pool.Rolls.Sum(roll => roll.Weight) > 1 + 1e-9)
                { Error("bad-sim-pool", path + ".rolls", "A pool needs rolls weighted above 0 up to 1, summing to at most 1"); }
                for (var j = 0; j < (pool.Rolls.IsDefault ? 0 : pool.Rolls.Length); j++)
                {
                    if (!stats.Contains(pool.Rolls[j].Shots)) { Error("unknown-stat", $"{path}.rolls[{j}].shots", $"Unknown stat {Q(pool.Rolls[j].Shots)}"); }
                }
            }
        }

        // A count's key or open key (ADR 0049): the open cover cycle drives both.
        private bool CoverStacksKey(string key) => key.Length > 0 && pack.Simulation.CoverStacks.Any(row => row.Key == key || row.OpenKey == key);

        // Counts stepping with the open cover cycle (ADR 0049): a known talent's, each on its own numeric key, gaining in one phase from known
        // stats, and in the other losing or spending (a repair a stack only with a spend); an open key a true-only selector. No trigger, cycle,
        // pool or zone mark drives either key, and neither is the cover.
        private void CoverStacks()
        {
            var rows = pack.Simulation.CoverStacks;
            var stats = pack.Stats.Select(stat => stat.ID).ToHashSet(StringComparer.Ordinal);
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0)).Append(CoverSelector).Append(FullArmorSelector).Concat(pack.Simulation.ArmorPasses.Select(row => row.Key)).ToHashSet(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.coverStacks[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-cover-stacks", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                if (pack.NumericContextInputs.All(input => input.ID != row.Key) || taken.Contains(row.Key) || TargetCountKey(row.Key) || SkillStacksKey(row.Key) || ArmorStacksKey(row.Key) || RepairStacksKey(row.Key) || SwapStacksKey(row.Key) || ClockKey(row.Key) || !keys.Add(row.Key))
                { Error("bad-sim-cover-stacks", path + ".key", "A count's key needs a numeric input that no trigger, cycle, pool, zone mark, target count or other count drives"); }
                if (row.GainIn is not (SimCoverStacks.Cover or SimCoverStacks.Open))
                { Error("bad-sim-cover-stacks", path + ".gainIn", $"A count gains in {SimCoverStacks.Cover} or {SimCoverStacks.Open}"); }
                foreach (var (field, id) in new[] { ("gain", row.Gain), ("max", row.Max), ("loss", row.Loss), ("spend", row.Spend), ("repairPerStack", row.RepairPerStack) })
                {
                    if (id.Length == 0 && field is "gain" or "max") { Error("bad-sim-cover-stacks", $"{path}.{field}", $"A count needs its {field} stat"); }
                    else if (id.Length > 0 && !stats.Contains(id)) { Error("unknown-stat", $"{path}.{field}", $"Unknown stat {Q(id)}"); }
                }
                if (row.Loss.Length > 0 && row.Spend.Length > 0) { Error("bad-sim-cover-stacks", path + ".spend", "A count loses or spends in its other phase, not both"); }
                if (row.RepairPerStack.Length > 0 && row.Spend.Length == 0) { Error("bad-sim-cover-stacks", path + ".repairPerStack", "A repair a stack needs a spend"); }
                if (row.OpenKey.Length > 0 && (pack.Selectors.FirstOrDefault(entry => entry.ID == row.OpenKey) is not { Values: ["true"] } || taken.Contains(row.OpenKey) || !keys.Add(row.OpenKey)))
                { Error("bad-sim-cover-stacks", path + ".openKey", "An open key needs a selector with only the value true that nothing else drives"); }
            }
        }

        // Full armor, or an armor pass's key (ADR 0050): the fight sets them from the player's armor.
        private bool ArmorKey(string key) => key.Length > 0 && (key == FullArmorSelector || pack.Simulation.ArmorPasses.Any(row => row.Key == key));

        // Keys passed on while armor is full (ADR 0050): a known talent's, one row a talent, each a true-only selector of its own that nothing
        // else drives (not the cover or full armor), passed every so many seconds, above 0 and up to 60.
        private void ArmorPasses()
        {
            var rows = pack.Simulation.ArmorPasses;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0)).Append(CoverSelector).Append(FullArmorSelector).ToHashSet(StringComparer.Ordinal);
            var (keys, talents) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
            // The passes follow the armor the fight sets full_armor from, so a pack with them declares it.
            if (rows.Length > 0 && pack.Selectors.FirstOrDefault(entry => entry.ID == FullArmorSelector) is not { Values: ["true"] })
            { Error("bad-sim-armor-pass", "simulation.armorPasses", "Armor passes need the full_armor selector, with only the value true"); }
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.armorPasses[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-armor-pass", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-armor-pass", path + ".talent", $"Talent {Q(row.Talent)} has two armor passes"); }
                if (pack.Selectors.FirstOrDefault(entry => entry.ID == row.Key) is not { Values: ["true"] } || taken.Contains(row.Key) || !keys.Add(row.Key))
                { Error("bad-sim-armor-pass", path + ".key", "An armor pass's key needs a selector with only the value true that nothing else drives"); }
                if (!double.IsFinite(row.Every) || row.Every <= 0 || row.Every > 60)
                { Error("bad-sim-armor-pass", path + ".every", "An armor pass comes every so many seconds, above 0 and up to 60"); }
            }
        }

        // A Decoy draw's key (ADR 0053): the fight sets it from a Decoy's draw.
        private bool DrawKey(string key) => key.Length > 0 && pack.Simulation.DecoyDraws.Any(row => row.Key == key);

        // Keys for an enemy that isn't targeting the player (ADR 0053): a known talent's, one row a talent, each a selector with only the value
        // true that no trigger, bank, cycle, pool, count, zone mark or armor key drives, and that isn't the cover. Talents may share a key
        // (Behind You and its Perfect read one setting), so the fight drives it once.
        private void DecoyDraws()
        {
            var rows = pack.Simulation.DecoyDraws;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0))
                .Append(CoverSelector).Append(FullArmorSelector).Concat(pack.Simulation.ArmorPasses.Select(row => row.Key)).ToHashSet(StringComparer.Ordinal);
            var talents = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.decoyDraws[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-decoy-draw", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-decoy-draw", path + ".talent", $"Talent {Q(row.Talent)} has two Decoy draws"); }
                if (pack.Selectors.FirstOrDefault(entry => entry.ID == row.Key) is not { Values: ["true"] } || taken.Contains(row.Key))
                { Error("bad-sim-decoy-draw", path + ".key", "A Decoy draw's key needs a selector with only the value true that nothing else drives"); }
            }
        }

        // A skill clock's key (ADR 0056): the fight sets it for each skill slot from its clock.
        private bool ClockKey(string key) => key.Length > 0 && pack.Simulation.SkillClocks.Any(row => row.Key == key);

        // Counts for two skill slots on a fixed clock (ADR 0056: Alternating Current): a known talent's, one row a talent, its key a numeric
        // input from 0, in whole numbers, up to at least the cap, of its own, that no trigger, bank, cycle, pool, cover count, target count or
        // slot count drives; two different known skill slots; a step from 0.1 up to 60 seconds; a cap from 1 to 1000; a hold from one step up
        // to 600 seconds, in whole steps.
        private void SkillClocks()
        {
            var rows = pack.Simulation.SkillClocks;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.TargetCounts.SelectMany(row => new[] { row.Key, row.DecoyKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.SkillStacks.Select(row => row.Key)).Concat(pack.Simulation.BonusArmorStacks.Select(row => row.Key)).Concat(pack.Simulation.RepairStacks.Select(row => row.Key)).Concat(pack.Simulation.SwapStacks.Select(row => row.Key)).ToHashSet(StringComparer.Ordinal);
            var (talents, keys) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.skillClocks[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-skill-clock", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-skill-clock", path + ".talent", $"Talent {Q(row.Talent)} has two skill clocks"); }
                var input = pack.NumericContextInputs.FirstOrDefault(entry => entry.ID == row.Key);
                var whole = input is not null && (input.Step <= 0 || Math.Abs(1 / input.Step - Math.Round(1 / input.Step)) <= 1e-8);
                if (input is null || input.Min != 0 || input.Max < row.Max || !whole || taken.Contains(row.Key) || !keys.Add(row.Key))
                { Error("bad-sim-skill-clock", path + ".key", "A skill clock's key needs a numeric input from 0, in whole numbers, up to at least its cap, that nothing else drives"); }
                if (row.Slots.IsDefault || row.Slots.Length != 2 || row.Slots[0] == row.Slots[1] || row.Slots.Any(slot => pack.ActiveSkillSlots.All(known => known.ID != slot)))
                { Error("bad-sim-skill-clock", path + ".slots", "A skill clock names two different known skill slots, the first starting"); }
                var stepped = double.IsFinite(row.Every) && row.Every is >= 0.1 and <= 60;
                if (!stepped) { Error("bad-sim-skill-clock", path + ".every", "A skill clock steps every so many seconds, from 0.1 up to 60"); }
                if (row.Max is < 1 or > 1000) { Error("bad-sim-skill-clock", path + ".max", "A skill clock's cap is from 1 to 1000"); }
                if (!double.IsFinite(row.Hold) || row.Hold > 600 || stepped && (row.Hold < row.Every - 1e-9 || Math.Abs(row.Hold / row.Every - Math.Round(row.Hold / row.Every)) > 1e-9))
                { Error("bad-sim-skill-clock", path + ".hold", "A skill clock holds its cap for whole steps, at least one, up to 600 seconds"); }
            }
        }

        // A cover timer's key (ADR 0057): the fight sets it from time in cover.
        private bool TimerKey(string key) => key.Length > 0 && pack.Simulation.CoverTimers.Any(row => row.Key == key);

        // Keys on after time in cover (ADR 0057: Overwatch): a known talent's, one row a talent, each a selector with only the value true
        // that no trigger, bank, cycle, pool, count, zone mark, armor key, Decoy draw or idle key drives, and that isn't the cover. Talents
        // may share a key (Overwatch and its Perfect read one setting). A timer from above 0 up to 600 seconds; a linger up to 60.
        private void CoverTimers()
        {
            var rows = pack.Simulation.CoverTimers;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0))
                .Concat(pack.Simulation.TargetCounts.SelectMany(row => new[] { row.Key, row.DecoyKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.SkillStacks.Select(row => row.Key)).Concat(pack.Simulation.BonusArmorStacks.Select(row => row.Key)).Concat(pack.Simulation.RepairStacks.Select(row => row.Key)).Concat(pack.Simulation.SwapStacks.Select(row => row.Key)).Concat(pack.Simulation.DecoyDraws.Select(row => row.Key))
                .Concat(pack.Simulation.SkillsIdle.Select(row => row.Key)).Concat(pack.Simulation.SkillClocks.Select(row => row.Key))
                .Concat(pack.Simulation.SkillAgents.Select(row => row.Key)).Append(CoverSelector).Append(FullArmorSelector).Concat(pack.Simulation.ArmorPasses.Select(row => row.Key)).ToHashSet(StringComparer.Ordinal);
            var talents = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.coverTimers[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-cover-timer", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-cover-timer", path + ".talent", $"Talent {Q(row.Talent)} has two cover timers"); }
                if (pack.Selectors.FirstOrDefault(entry => entry.ID == row.Key) is not { Values: ["true"] } || taken.Contains(row.Key))
                { Error("bad-sim-cover-timer", path + ".key", "A cover timer's key needs a selector with only the value true that nothing else drives"); }
                if (!double.IsFinite(row.After) || row.After <= 0 || row.After > 600)
                { Error("bad-sim-cover-timer", path + ".after", "A cover timer runs for some seconds in cover, above 0 and up to 600"); }
                if (!double.IsFinite(row.Linger) || row.Linger < 0 || row.Linger > 60)
                { Error("bad-sim-cover-timer", path + ".linger", "A cover timer's linger out of cover is from 0 up to 60 seconds"); }
                // Rows sharing a key share their linger, so the key's time on is the longest row's.
                else if (rows.Take(i).Any(other => other.Key == row.Key && other.Linger != row.Linger))
                { Error("bad-sim-cover-timer", path + ".linger", "Cover timers sharing a key share their linger"); }
            }
        }

        // An agent key (ADR 0056): the fight sets it from the skills' agents.
        private bool AgentKey(string key) => key.Length > 0 && pack.Simulation.SkillAgents.Any(row => row.Key == key);

        // Skill agents (ADR 0056: Overclock): a known talent's, one row a talent; its key a selector with only the value true that no trigger,
        // bank, cycle, pool, count, zone mark, armor key, Decoy draw, idle key or cover timer drives, and that isn't the cover. Talents may
        // share a key (Overclock and its Perfect read one setting). A linger from 0 up to 60 seconds, a cut above 0 up to 60 seconds or none, and
        // distinct known active skills, each with an agent's life above 0 up to 600 seconds or none (the use's window).
        private void SkillAgents()
        {
            var rows = pack.Simulation.SkillAgents;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0))
                .Concat(pack.Simulation.TargetCounts.SelectMany(row => new[] { row.Key, row.DecoyKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.SkillStacks.Select(row => row.Key)).Concat(pack.Simulation.BonusArmorStacks.Select(row => row.Key)).Concat(pack.Simulation.RepairStacks.Select(row => row.Key)).Concat(pack.Simulation.SwapStacks.Select(row => row.Key)).Concat(pack.Simulation.DecoyDraws.Select(row => row.Key))
                .Concat(pack.Simulation.SkillsIdle.Select(row => row.Key)).Concat(pack.Simulation.SkillClocks.Select(row => row.Key))
                .Concat(pack.Simulation.CoverTimers.Select(row => row.Key)).Append(CoverSelector).Append(FullArmorSelector)
                .Concat(pack.Simulation.ArmorPasses.Select(row => row.Key)).ToHashSet(StringComparer.Ordinal);
            var talents = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.skillAgents[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-skill-agents", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-skill-agents", path + ".talent", $"Talent {Q(row.Talent)} has two agent rows"); }
                if (pack.Selectors.FirstOrDefault(entry => entry.ID == row.Key) is not { Values: ["true"] } || taken.Contains(row.Key))
                { Error("bad-sim-skill-agents", path + ".key", "An agent key needs a selector with only the value true that nothing else drives"); }
                if (!double.IsFinite(row.Linger) || row.Linger < 0 || row.Linger > 60)
                { Error("bad-sim-skill-agents", path + ".linger", "An agent key's linger is from 0 up to 60 seconds"); }
                if (row.Cut is { } cut && (!double.IsFinite(cut) || cut <= 0 || cut > 60))
                { Error("bad-sim-skill-agents", path + ".cut", "An agent's cut to running cooldowns is above 0 and up to 60 seconds a second, or none"); }
                Agents(row.Agents, "bad-sim-skill-agents", path);
            }
        }

        // A row's skill agents: at least one, each a known active skill named once, with a life in bounds where it gives one.
        private void Agents(ImmutableArray<SimSkillAgent> agents, string code, string path)
        {
            if (agents.IsDefaultOrEmpty) { Error(code, path + ".agents", "Agent rows name at least one skill"); return; }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var j = 0; j < agents.Length; j++)
            {
                var agent = agents[j];
                if (pack.ActiveSkills.All(skill => skill.ID != agent.Skill) || !seen.Add(agent.Skill))
                { Error(code, $"{path}.agents[{j}].skill", $"{Q(agent.Skill)} isn't a known active skill named once"); }
                if (agent.Seconds is { } seconds && (!double.IsFinite(seconds) || seconds <= 0 || seconds > 600))
                { Error(code, $"{path}.agents[{j}].seconds", "An agent's life is above 0 and up to 600 seconds, or none for the use's window"); }
            }
        }

        // Explosions from thrown skills (ADR 0067: Explosive Delivery): a known talent's, one row a talent, its amount a known stat, its skills as
        // an agent row's, its times and reaches in bounds, and any lockout naming some of its skills, each once.
        private void SkillExplosions()
        {
            var rows = pack.Simulation.SkillExplosions;
            var talents = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.skillExplosions[{i}]";
                void Wrong(string field, string message) => Error("bad-sim-skill-explosion", $"{path}.{field}", message);
                static bool Between(double value, double from, double to) => double.IsFinite(value) && value >= from && value <= to;
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Wrong("talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Wrong("talent", $"Talent {Q(row.Talent)} has two explosions from skills"); }
                if (pack.Stats.All(stat => stat.ID != row.Amount)) { Error("unknown-stat", path + ".amount", $"Unknown stat {Q(row.Amount)}"); }
                if (row.ReceiverFactor.Length > 0 && pack.Stats.All(stat => stat.ID != row.ReceiverFactor)) { Error("unknown-stat", path + ".receiverFactor", $"Unknown stat {Q(row.ReceiverFactor)}"); }
                Agents(row.Agents, "bad-sim-skill-explosion", path);
                if (!Between(row.Delay, 0, 60)) { Wrong("delay", "An explosion comes from 0 up to 60 seconds after its skill's use"); }
                if (!Between(row.Within, 0, SimBlastDefinition.MaximumWithin) || row.Within == 0) { Wrong("within", $"An explosion reaches above 0 up to {SimBlastDefinition.MaximumWithin:G} metres"); }
                if (!Between(row.Full, 0, SimBlastDefinition.MaximumWithin) || row.Full > row.Within) { Wrong("full", "An explosion deals its full damage from 0 up to its reach"); }
                if (!Between(row.Edge, 0, 1)) { Wrong("edge", "An explosion's share at its edge is from 0 to 1"); }
                if (!Between(row.Beyond, 0, SimBlastDefinition.MaximumWithin)) { Wrong("beyond", $"beyond is up to {SimBlastDefinition.MaximumWithin:G} metres, or none"); }
                if (row.Every != 0 && !Between(row.Every, 0.5, 60)) { Wrong("every", "An explosion repeats every 0.5 up to 60 seconds, or not at all"); }
                if (row.LockoutSkills.IsDefaultOrEmpty != (row.Lockout == 0) || !Between(row.Lockout, 0, 60)) { Wrong("lockout", "A lockout is above 0 and up to 60 seconds, with the skills it's among"); }
                for (var at = 0; at < row.LockoutSkills.Length; at++)
                {
                    var skill = row.LockoutSkills[at];
                    if (row.Agents.All(agent => agent.Skill != skill) || row.LockoutSkills.IndexOf(skill) != at) { Wrong($"lockoutSkills[{at}]", $"A locked skill is one of the row's, named once, not {Q(skill)}"); }
                }
            }
        }

        // ADR 0077: grenades, each a named id once, its damage a known stat, its reach and falloff as an explosion's, its times and count bounded.
        // ADR 0078: its statuses are the fight's, each once, lasting as a hit's may; one with statuses may have no damage, and then no falloff
        // or armor factor either. Its mini grenades (stage 7) come down within a blast's farthest reach of where it lands, 1 to their maximum, each
        // with a delay from 0 up to its maximum, from a grenade with damage and no statuses.
        private void Grenades()
        {
            var rows = pack.Simulation.Grenades;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.grenades[{i}]";
                void Wrong(string field, string message) => Error("bad-sim-grenade", $"{path}.{field}", message);
                static bool Between(double value, double from, double to) => double.IsFinite(value) && value >= from && value <= to;
                void Stat(string field, string stat, bool optional)
                {
                    if (optional && stat.Length == 0) { return; }
                    if (pack.Stats.All(entry => entry.ID != stat)) { Error("unknown-stat", $"{path}.{field}", $"Unknown stat {Q(stat)}"); }
                }
                if (row.Id.Length == 0) { Wrong("id", "A grenade needs an id"); }
                else if (!ids.Add(row.Id)) { Wrong("id", $"Grenade {Q(row.Id)} is listed twice"); }
                if (row.Name.Trim().Length == 0) { Wrong("name", "A grenade needs a name"); }
                Stat("damage", row.Damage, !row.Statuses.IsDefaultOrEmpty);
                Stat("armorStat", row.ArmorStat, true);
                Stat("receiverFactor", row.ReceiverFactor, true);
                if (row.Damage.Length == 0 && (row.Full != 0 || row.Edge != 1 || row.ArmorStat.Length > 0 || row.ReceiverFactor.Length > 0))
                { Wrong("damage", "A grenade with no damage has no full, edge, armorStat or receiverFactor"); }
                var put = new HashSet<string>(StringComparer.Ordinal);
                for (var j = 0; !row.Statuses.IsDefault && j < row.Statuses.Length; j++)
                {
                    var entry = row.Statuses[j];
                    if (!Statuses.Contains(entry.Status)) { Wrong($"statuses[{j}].status", $"Unknown status {Q(entry.Status)}"); }
                    else if (!put.Add(entry.Status)) { Wrong($"statuses[{j}].status", $"Status {Q(entry.Status)} is listed twice"); }
                    if (!Between(entry.Duration, 0, SimHitStatus.MaximumDuration) || entry.Duration == 0) { Wrong($"statuses[{j}].duration", $"A grenade's status lasts above 0 up to {SimHitStatus.MaximumDuration:G} seconds"); }
                }
                Stat("radiusStat", row.RadiusStat, true);
                Stat("capacityStat", row.CapacityStat, true);
                if (!Between(row.Within, 0, SimBlastDefinition.MaximumWithin) || row.Within == 0) { Wrong("within", $"A grenade reaches above 0 up to {SimBlastDefinition.MaximumWithin:G} metres"); }
                if (!Between(row.Full, 0, SimBlastDefinition.MaximumWithin) || row.Full > row.Within) { Wrong("full", "A grenade deals its full damage from 0 up to its reach"); }
                if (!Between(row.Edge, 0, 1)) { Wrong("edge", "A grenade's share at its edge is from 0 to 1"); }
                if (!Between(row.Fuse, 0, 60)) { Wrong("fuse", "A grenade bursts from 0 up to 60 seconds after its throw"); }
                if (!Between(row.Throw, 0, SimGrenade.MaximumThrow) || row.Throw == 0) { Wrong("throw", $"A throw takes above 0 up to {SimGrenade.MaximumThrow:G} seconds"); }
                if (!Between(row.Ready, row.Throw, 60)) { Wrong("ready", "The next throw starts no sooner than the throw takes, and up to 60 seconds after the last"); }
                if (row.Scatter is { } scatter)
                {
                    static bool Spot(double from, double to) => Between(from, -SimBlastDefinition.MaximumWithin, SimBlastDefinition.MaximumWithin) && Between(to, from, SimBlastDefinition.MaximumWithin);
                    if (row.Damage.Length == 0 || !row.Statuses.IsDefaultOrEmpty) { Wrong("scatter", "Mini grenades come from a grenade with damage and no statuses"); }
                    if (!Between(scatter.Off, 0, SimBlastDefinition.MaximumWithin)) { Wrong("scatter.off", $"A grenade lands 0 up to {SimBlastDefinition.MaximumWithin:G} metres off its enemy"); }
                    if (scatter.Pieces.IsDefault || scatter.Pieces.Length is < 1 or > SimGrenadeScatter.MaximumPieces) { Wrong("scatter.pieces", $"A grenade scatters 1 to {SimGrenadeScatter.MaximumPieces} mini grenades"); }
                    else if (scatter.Pieces.Any(piece => !Spot(piece.XFrom, piece.XTo) || !Spot(piece.YFrom, piece.YTo)))
                    { Wrong("scatter.pieces", $"A mini grenade's ranges run upward, within {SimBlastDefinition.MaximumWithin:G} metres of the landing point"); }
                    if (scatter.Delays.IsDefault || scatter.Delays.Length != (scatter.Pieces.IsDefault ? 0 : scatter.Pieces.Length) || scatter.Delays.Any(delay => !Between(delay, 0, SimGrenadeScatter.MaximumDelay)))
                    { Wrong("scatter.delays", $"Each mini grenade has one delay, from 0 up to {SimGrenadeScatter.MaximumDelay:G} seconds"); }
                }
                if (row.Capacity is < 1 or > SimGrenade.MaximumCapacity) { Wrong("capacity", $"A grenade's capacity is 1 to {SimGrenade.MaximumCapacity}"); }
            }
        }

        // Talents' grenades back and second hits (ADR 0077 stage 3): each a known talent's, one row a talent in each list. A refill comes on
        // time (every 0.1 s up to its maximum, while below 1 to 20), or on a throw or a grenade's kill (no every or below), its lockout from 0
        // up to the maximum. A second hit's share is above 0 up to its maximum for each other enemy, after 0 up to its maximum delay, counting
        // 0 (any) to 50 others; its key, if any, a numeric input from 0 that no trigger rule drives, one a row.
        private void GrenadeTalents()
        {
            var refills = pack.Simulation.GrenadeRefills;
            var talents = new HashSet<string>(StringComparer.Ordinal);
            static bool Between(double value, double from, double to) => double.IsFinite(value) && value >= from && value <= to;
            for (var i = 0; i < refills.Length; i++)
            {
                var row = refills[i];
                var path = $"simulation.grenadeRefills[{i}]";
                void Wrong(string field, string message) => Error("bad-sim-grenade-refill", $"{path}.{field}", message);
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Wrong("talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Wrong("talent", $"Talent {Q(row.Talent)} has two grenade refills"); }
                if (row.On == SimGrenadeRefill.Time)
                {
                    if (!Between(row.Every, SimGrenadeRefill.MinimumEvery, SimGrenadeRefill.MaximumSeconds)) { Wrong("every", $"A refill on time comes every {SimGrenadeRefill.MinimumEvery:G} up to {SimGrenadeRefill.MaximumSeconds:G} seconds"); }
                    if (row.Below is < 1 or > SimGrenade.MaximumCapacity) { Wrong("below", $"A refill on time comes while fewer than 1 to {SimGrenade.MaximumCapacity} grenades are left"); }
                }
                else if (row.On is SimGrenadeRefill.Throw or SimGrenadeRefill.Kill)
                {
                    if (row.Every != 0 || row.Below != 0) { Wrong("on", "Only a refill on time has every and below"); }
                }
                else { Wrong("on", "A grenade refill comes on time, grenade_throw or grenade_kill"); }
                if (!Between(row.Lockout, 0, SimGrenadeRefill.MaximumSeconds)) { Wrong("lockout", $"A refill's lockout is from 0 up to {SimGrenadeRefill.MaximumSeconds:G} seconds"); }
                else if (row.Lockout > 0 && row.On == SimGrenadeRefill.Time) { Wrong("lockout", "A refill on time has no lockout"); }
            }
            var hits = pack.Simulation.GrenadeExtraHits;
            var (hitTalents, keys) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
            var driven = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < hits.Length; i++)
            {
                var row = hits[i];
                var path = $"simulation.grenadeExtraHits[{i}]";
                void Wrong(string field, string message) => Error("bad-sim-grenade-extra-hit", $"{path}.{field}", message);
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Wrong("talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!hitTalents.Add(row.Talent)) { Wrong("talent", $"Talent {Q(row.Talent)} has two second hits"); }
                if (!Between(row.Share, 0, SimGrenadeExtraHit.MaximumShare) || row.Share == 0) { Wrong("share", $"A second hit's share for each other enemy is above 0 up to {SimGrenadeExtraHit.MaximumShare:G}"); }
                if (!Between(row.Delay, 0, SimGrenadeExtraHit.MaximumDelay)) { Wrong("delay", $"A second hit comes 0 up to {SimGrenadeExtraHit.MaximumDelay:G} seconds after its burst"); }
                if (row.Most is < 0 or > 50) { Wrong("most", "A second hit counts 0 (any number) to 50 other enemies"); }
                if (row.Key.Length > 0 && (pack.NumericContextInputs.FirstOrDefault(entry => entry.ID == row.Key) is not { Min: 0 } || driven.Contains(row.Key) || !keys.Add(row.Key)))
                { Wrong("key", "A second hit's key needs a numeric input from 0 that no trigger rule drives, and one of its own"); }
            }
        }

        // Talents' blasts around other enemies from grenade bursts (ADR 0077 stage 4): each a known talent's, one row a talent, naming known
        // grenades, each once; counting 1 to its maximum enemies caught and others around each, within above 0 up to a blast's reach, after a
        // delay drawn from 0 up to its maximum, the end no sooner than the start.
        private void GrenadeFireworks()
        {
            var rows = pack.Simulation.GrenadeFireworks;
            var talents = new HashSet<string>(StringComparer.Ordinal);
            var grenades = pack.Simulation.Grenades.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
            static bool Between(double value, double from, double to) => double.IsFinite(value) && value >= from && value <= to;
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.grenadeFireworks[{i}]";
                void Wrong(string field, string message) => Error("bad-sim-grenade-fireworks", $"{path}.{field}", message);
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Wrong("talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Wrong("talent", $"Talent {Q(row.Talent)} has two rows of blasts around other enemies"); }
                if (row.Grenades.IsDefaultOrEmpty) { Wrong("grenades", "Blasts around other enemies name the grenades they come from"); }
                else if (row.Grenades.Any(id => !grenades.Contains(id)) || row.Grenades.Distinct(StringComparer.Ordinal).Count() != row.Grenades.Length)
                { Wrong("grenades", "Blasts around other enemies name known grenades, each once"); }
                else if (row.Grenades.Any(id => pack.Simulation.Grenades.Any(grenade => grenade.Id == id && (grenade.Damage.Length == 0 || grenade.Scatter is not null))))
                { Wrong("grenades", "Blasts around other enemies come from grenades that hit: with damage, and no scatter"); }
                if (row.Hits is < 1 or > SimGrenadeFireworks.MaximumHits) { Wrong("hits", $"Blasts come from 1 to {SimGrenadeFireworks.MaximumHits} enemies a burst catches"); }
                if (row.Others is < 1 or > SimGrenadeFireworks.MaximumOthers) { Wrong("others", $"Blasts go to 1 to {SimGrenadeFireworks.MaximumOthers} others around each"); }
                if (!Between(row.Within, 0, SimBlastDefinition.MaximumWithin) || row.Within == 0) { Wrong("within", $"Blasts reach others above 0 up to {SimBlastDefinition.MaximumWithin:G} metres away"); }
                if (!Between(row.DelayFrom, 0, SimGrenadeFireworks.MaximumDelay)) { Wrong("delayFrom", $"Blasts come from 0 up to {SimGrenadeFireworks.MaximumDelay:G} seconds after the burst"); }
                if (!Between(row.DelayTo, row.DelayFrom, SimGrenadeFireworks.MaximumDelay)) { Wrong("delayTo", $"Blasts come no sooner than delayFrom, up to {SimGrenadeFireworks.MaximumDelay:G} seconds after the burst"); }
            }
        }

        // Prototype augments' second hits and rounds back (ADR 0068: Echo, Paradox): each a known augment's, one row an augment in each, its chance a
        // known stat, and a refill's rounds whole, from 1 up to its maximum. A cut to damage taken (Quantum) is a factor from 0 to 1, for above 0
        // up to its maximum seconds, its waits from 0 up to that.
        private void AugmentRows()
        {
            var augments = pack.Prototype?.Augments.Select(augment => augment.ID).ToHashSet(StringComparer.Ordinal) ?? [];
            void Rows(string name, string code, IReadOnlyList<(string Augment, string Chance)> rows)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (var i = 0; i < rows.Count; i++)
                {
                    var path = $"simulation.{name}[{i}]";
                    if (!augments.Contains(rows[i].Augment)) { Error(code, path + ".augment", $"Unknown Prototype augment {Q(rows[i].Augment)}"); }
                    else if (!seen.Add(rows[i].Augment)) { Error(code, path + ".augment", $"Augment {Q(rows[i].Augment)} has two rows"); }
                    if (pack.Stats.All(stat => stat.ID != rows[i].Chance)) { Error("unknown-stat", path + ".chanceStat", $"Unknown stat {Q(rows[i].Chance)}"); }
                }
            }
            Rows("hitEchoes", "bad-sim-hit-echo", [.. pack.Simulation.HitEchoes.Select(row => (row.Augment, row.ChanceStat))]);
            Rows("shotRefills", "bad-sim-shot-refill", [.. pack.Simulation.ShotRefills.Select(row => (row.Augment, row.ChanceStat))]);
            for (var i = 0; i < pack.Simulation.ShotRefills.Length; i++)
            {
                if (pack.Simulation.ShotRefills[i].Rounds is < 1 or > SimShotRefill.MaximumRounds)
                { Error("bad-sim-shot-refill", $"simulation.shotRefills[{i}].rounds", $"A refill puts back 1 up to {SimShotRefill.MaximumRounds} rounds"); }
            }
            Rows("hitCooldownCuts", "bad-sim-hit-cooldown-cut", [.. pack.Simulation.HitCooldownCuts.Select(row => (row.Augment, row.ChanceStat))]);
            for (var i = 0; i < pack.Simulation.HitCooldownCuts.Length; i++)
            {
                if (!(double.IsFinite(pack.Simulation.HitCooldownCuts[i].Seconds) && pack.Simulation.HitCooldownCuts[i].Seconds is > 0 and <= SimHitCooldownCut.MaximumSeconds))
                { Error("bad-sim-hit-cooldown-cut", $"simulation.hitCooldownCuts[{i}].seconds", $"A cut takes above 0 up to {SimHitCooldownCut.MaximumSeconds} seconds"); }
            }
            Rows("takenCuts", "bad-sim-taken-cut", [.. pack.Simulation.TakenCuts.Select(row => (row.Augment, row.ChanceStat))]);
            for (var i = 0; i < pack.Simulation.TakenCuts.Length; i++)
            {
                var row = pack.Simulation.TakenCuts[i];
                var path = $"simulation.takenCuts[{i}]";
                if (!(double.IsFinite(row.Factor) && row.Factor is >= 0 and <= 1)) { Error("bad-sim-taken-cut", path + ".factor", "A cut to damage taken is a factor from 0 to 1"); }
                if (row.FactorStat.Length > 0 && pack.Stats.All(stat => stat.ID != row.FactorStat)) { Error("unknown-stat", path + ".factorStat", $"Unknown stat {Q(row.FactorStat)}"); }
                if (!(double.IsFinite(row.Duration) && row.Duration is > 0 and <= SimTakenCut.MaximumSeconds))
                { Error("bad-sim-taken-cut", path + ".duration", $"A cut to damage taken lasts above 0 up to {SimTakenCut.MaximumSeconds} seconds"); }
                foreach (var (value, field) in new[] { (row.Every, "every"), (row.Lockout, "lockout") })
                {
                    if (!(double.IsFinite(value) && value is >= 0 and <= SimTakenCut.MaximumSeconds))
                    { Error("bad-sim-taken-cut", $"{path}.{field}", $"A cut to damage taken waits from 0 up to {SimTakenCut.MaximumSeconds} seconds"); }
                }
            }
            Rows("hitStatuses", "bad-sim-hit-status", [.. pack.Simulation.HitStatuses.Select(row => (row.Augment, row.ChanceStat))]);
            for (var i = 0; i < pack.Simulation.HitStatuses.Length; i++)
            {
                var row = pack.Simulation.HitStatuses[i];
                var path = $"simulation.hitStatuses[{i}]";
                if (!(double.IsFinite(row.Every) && row.Every is > 0 and <= SimHitStatus.MaximumEvery))
                { Error("bad-sim-hit-status", path + ".every", $"A status on a hit waits above 0 up to {SimHitStatus.MaximumEvery} seconds"); }
                if (row.Statuses.IsDefaultOrEmpty) { Error("bad-sim-hit-status", path + ".statuses", "A status on a hit needs one status or more"); continue; }
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (var j = 0; j < row.Statuses.Length; j++)
                {
                    var entry = row.Statuses[j];
                    if (!Statuses.Contains(entry.Status)) { Error("bad-sim-hit-status", $"{path}.statuses[{j}].status", $"Unknown status {Q(entry.Status)}"); }
                    else if (!seen.Add(entry.Status)) { Error("bad-sim-hit-status", $"{path}.statuses[{j}].status", $"Status {Q(entry.Status)} is listed twice"); }
                    if (!(double.IsFinite(entry.Duration) && entry.Duration is > 0 and <= SimHitStatus.MaximumDuration))
                    { Error("bad-sim-hit-status", $"{path}.statuses[{j}].duration", $"A status on a hit lasts above 0 up to {SimHitStatus.MaximumDuration} seconds"); }
                }
            }
        }

        // Heals from skill damage (ADR 0068: Anomaly): a known augment's, one row an augment, its share a known stat, the skills left out and
        // the agents' skills known, each once and in one list, and a delay for agents from 0 up to its maximum, none without agents.
        private void SkillDamageHeals()
        {
            var augments = pack.Prototype?.Augments.Select(augment => augment.ID).ToHashSet(StringComparer.Ordinal) ?? [];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < pack.Simulation.SkillDamageHeals.Length; i++)
            {
                var row = pack.Simulation.SkillDamageHeals[i];
                var path = $"simulation.skillDamageHeals[{i}]";
                if (!augments.Contains(row.Augment)) { Error("bad-sim-skill-damage-heal", path + ".augment", $"Unknown Prototype augment {Q(row.Augment)}"); }
                else if (!seen.Add(row.Augment)) { Error("bad-sim-skill-damage-heal", path + ".augment", $"Augment {Q(row.Augment)} has two rows"); }
                if (pack.Stats.All(stat => stat.ID != row.Share)) { Error("unknown-stat", path + ".share", $"Unknown stat {Q(row.Share)}"); }
                foreach (var (list, field) in new[] { (row.Except, "except"), (row.Agents, "agents") })
                {
                    for (var at = 0; at < list.Length; at++)
                    {
                        var skill = list[at];
                        if (pack.ActiveSkills.All(entry => entry.ID != skill) || list.IndexOf(skill) != at || field == "agents" && row.Except.Contains(skill))
                        { Error("bad-sim-skill-damage-heal", $"{path}.{field}[{at}]", $"A skill here is a known one, named once in one list, not {Q(skill)}"); }
                    }
                }
                if (!(double.IsFinite(row.AgentDelay) && row.AgentDelay is >= 0 and <= SimSkillDamageHeal.MaximumAgentDelay) || row.Agents.IsDefaultOrEmpty && row.AgentDelay != 0)
                { Error("bad-sim-skill-damage-heal", path + ".agentDelay", $"Agents heal from 0 up to {SimSkillDamageHeal.MaximumAgentDelay} seconds after a use; no delay without agents"); }
            }
        }

        // An idle key (ADR 0056): the fight sets it from the skills' uses and cooldowns.
        private bool IdleKey(string key) => key.Length > 0 && pack.Simulation.SkillsIdle.Any(row => row.Key == key);

        // Keys on while no skill is deployed or on cooldown (ADR 0056: Streamline): a known talent's, one row a talent, each a selector with
        // only the value true that no trigger, bank, cycle, pool, count, zone mark, armor key or Decoy draw drives, and that isn't the cover.
        // Talents may share a key (Streamline and its Perfect read one setting), so the fight drives it once.
        private void SkillsIdle()
        {
            var rows = pack.Simulation.SkillsIdle;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0))
                .Concat(pack.Simulation.TargetCounts.SelectMany(row => new[] { row.Key, row.DecoyKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.SkillStacks.Select(row => row.Key)).Concat(pack.Simulation.BonusArmorStacks.Select(row => row.Key)).Concat(pack.Simulation.RepairStacks.Select(row => row.Key)).Concat(pack.Simulation.SwapStacks.Select(row => row.Key)).Concat(pack.Simulation.DecoyDraws.Select(row => row.Key)).Concat(pack.Simulation.SkillClocks.Select(row => row.Key))
                .Concat(pack.Simulation.CoverTimers.Select(row => row.Key)).Concat(pack.Simulation.SkillAgents.Select(row => row.Key)).Append(CoverSelector).Append(FullArmorSelector)
                .Concat(pack.Simulation.ArmorPasses.Select(row => row.Key)).ToHashSet(StringComparer.Ordinal);
            var talents = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.skillsIdle[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-skills-idle", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-skills-idle", path + ".talent", $"Talent {Q(row.Talent)} has two idle keys"); }
                if (pack.Selectors.FirstOrDefault(entry => entry.ID == row.Key) is not { Values: ["true"] } || taken.Contains(row.Key))
                { Error("bad-sim-skills-idle", path + ".key", "An idle key needs a selector with only the value true that nothing else drives"); }
            }
        }

        // A target count's key or Decoy key (ADR 0051): the fight sets them from the enemies targeting the player.
        private bool TargetCountKey(string key) => key.Length > 0 && pack.Simulation.TargetCounts.Any(row => row.Key == key || row.DecoyKey == key);

        // Counts of the enemies targeting the player (ADR 0051): a known talent's, one row a talent, its key and optional Decoy key each a
        // numeric input of its own from 0, on a grid of whole numbers, up to at least the row's cap, that no trigger, bank or cover count
        // drives; recounted every so many seconds, above 0 and up to 60; a cap from 1 to 100; a radius above 0, up to 1000 metres.
        private void TargetCounts()
        {
            var rows = pack.Simulation.TargetCounts;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0)).ToHashSet(StringComparer.Ordinal);
            var (keys, talents) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.targetCounts[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-target-count", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-target-count", path + ".talent", $"Talent {Q(row.Talent)} has two target counts"); }
                foreach (var (field, key) in new[] { ("key", row.Key), ("decoyKey", row.DecoyKey) })
                {
                    if (field == "decoyKey" && key.Length == 0) { continue; }
                    var input = pack.NumericContextInputs.FirstOrDefault(entry => entry.ID == key);
                    var whole = input is not null && (input.Step <= 0 || Math.Abs(1 / input.Step - Math.Round(1 / input.Step)) <= 1e-8);
                    if (input is null || input.Min != 0 || input.Max < row.Max || !whole || taken.Contains(key) || !keys.Add(key))
                    { Error("bad-sim-target-count", $"{path}.{field}", "A target count's key needs a numeric input from 0, in whole numbers, up to at least its cap, that nothing else drives"); }
                }
                if (!double.IsFinite(row.Every) || row.Every <= 0 || row.Every > 60)
                { Error("bad-sim-target-count", path + ".every", "A target count is recounted every so many seconds, above 0 and up to 60"); }
                if (row.Max is < 1 or > 100) { Error("bad-sim-target-count", path + ".max", "A target count's cap is from 1 to 100"); }
                if (!double.IsFinite(row.Radius) || row.Radius <= 0 || row.Radius > 1000)
                { Error("bad-sim-target-count", path + ".radius", "A target count's radius is above 0, up to 1000 metres"); }
            }
        }

        // A slot count's key (ADR 0054): the fight sets it from its skill slot's cooling.
        private bool SkillStacksKey(string key) => key.Length > 0 && pack.Simulation.SkillStacks.Any(row => row.Key == key);

        // Counts for each skill slot (ADR 0054): a known talent's, for a known skill slot, one row a slot for each talent, its rows' keys different; a key a numeric input
        // from 0, on a grid of whole numbers, up to at least the row's cap, that no trigger, bank, cycle, pool, cover count or target count
        // drives. Rows of different talents may share a key (a talent and its Perfect read one setting), and then name the same slot. A tick
        // from 0.1 up to 60 seconds; a cap from 1 to 1000.
        private void SkillStacks()
        {
            var rows = pack.Simulation.SkillStacks;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0)).ToHashSet(StringComparer.Ordinal);
            var (slots, keys) = (new HashSet<(string, string)>(), new HashSet<(string, string)>());
            var keySlots = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.skillStacks[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-skill-stacks", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                if (pack.ActiveSkillSlots.All(slot => slot.ID != row.Slot)) { Error("bad-sim-skill-stacks", path + ".slot", $"Unknown skill slot {Q(row.Slot)}"); }
                else if (!slots.Add((row.Talent, row.Slot))) { Error("bad-sim-skill-stacks", path + ".slot", $"Talent {Q(row.Talent)} has two counts for {row.Slot}"); }
                var input = pack.NumericContextInputs.FirstOrDefault(entry => entry.ID == row.Key);
                var whole = input is not null && (input.Step <= 0 || Math.Abs(1 / input.Step - Math.Round(1 / input.Step)) <= 1e-8);
                if (input is null || input.Min != 0 || input.Max < row.Max || !whole || taken.Contains(row.Key) || TargetCountKey(row.Key) || ArmorStacksKey(row.Key) || RepairStacksKey(row.Key) || SwapStacksKey(row.Key) || !keys.Add((row.Talent, row.Key)))
                { Error("bad-sim-skill-stacks", path + ".key", "A slot count's key needs a numeric input from 0, in whole numbers, up to at least its cap, that nothing else drives, and one of its own within its talent"); }
                else if (keySlots.TryGetValue(row.Key, out var other) && other != row.Slot)
                { Error("bad-sim-skill-stacks", path + ".key", $"Slot counts sharing {Q(row.Key)} count one slot"); }
                else { keySlots.TryAdd(row.Key, row.Slot); }
                if (!double.IsFinite(row.Every) || row.Every < 0.1 || row.Every > 60)
                { Error("bad-sim-skill-stacks", path + ".every", "A slot count ticks every so many seconds, from 0.1 up to 60"); }
                if (row.Max is < 1 or > 1000) { Error("bad-sim-skill-stacks", path + ".max", "A slot count's cap is from 1 to 1000"); }
            }
        }

        // A bonus armor count's key (ADR 0059): the fight sets it from the player's bonus armor.
        private bool ArmorStacksKey(string key) => key.Length > 0 && pack.Simulation.BonusArmorStacks.Any(row => row.Key == key);

        // Counts built while the player has bonus armor (ADR 0059: Intimidate): a known talent's, one row a talent; its key a numeric input
        // from 0, on a grid of whole numbers, up to at least the row's cap, that nothing else in fights drives. Rows of different talents may
        // share a key (a talent and its Perfect read one setting). A tick from 0.1 up to 60 seconds; a cap from 1 to 1000.
        private void BonusArmorStacks()
        {
            var rows = pack.Simulation.BonusArmorStacks;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0))
                .Concat(pack.Simulation.TargetCounts.SelectMany(row => new[] { row.Key, row.DecoyKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.SkillStacks.Select(row => row.Key)).Concat(pack.Simulation.DecoyDraws.Select(row => row.Key))
                .Concat(pack.Simulation.SkillsIdle.Select(row => row.Key)).Concat(pack.Simulation.SkillClocks.Select(row => row.Key))
                .Concat(pack.Simulation.CoverTimers.Select(row => row.Key)).Concat(pack.Simulation.SkillAgents.Select(row => row.Key))
                .Concat(pack.Simulation.ArmorPasses.Select(row => row.Key)).ToHashSet(StringComparer.Ordinal);
            var talents = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.bonusArmorStacks[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-bonus-armor-stacks", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-bonus-armor-stacks", path + ".talent", $"Talent {Q(row.Talent)} has two bonus armor counts"); }
                var input = pack.NumericContextInputs.FirstOrDefault(entry => entry.ID == row.Key);
                var whole = input is not null && (input.Step <= 0 || Math.Abs(1 / input.Step - Math.Round(1 / input.Step)) <= 1e-8);
                if (input is null || input.Min != 0 || input.Max < row.Max || !whole || taken.Contains(row.Key) || RepairStacksKey(row.Key) || SwapStacksKey(row.Key))
                { Error("bad-sim-bonus-armor-stacks", path + ".key", "A bonus armor count's key needs a numeric input from 0, in whole numbers, up to at least its cap, that nothing else drives"); }
                if (!double.IsFinite(row.Every) || row.Every < 0.1 || row.Every > 60)
                { Error("bad-sim-bonus-armor-stacks", path + ".every", "A bonus armor count ticks every so many seconds, from 0.1 up to 60"); }
                if (row.Max is < 1 or > 1000) { Error("bad-sim-bonus-armor-stacks", path + ".max", "A bonus armor count's cap is from 1 to 1000"); }
            }
        }

        // A repairing count's key (ADR 0059): the fight sets it from hits taken and its clock.
        private bool RepairStacksKey(string key) => key.Length > 0 && pack.Simulation.RepairStacks.Any(row => row.Key == key);

        // Counts spent by hits taken (ADR 0059: Prima Donna): a known talent's, one row a talent, each its own key, a numeric input from 0,
        // on a grid of whole numbers, up to at least the row's cap, that nothing else in fights drives. A start from 0 up to the cap, a tick
        // from 0.1 up to 60 seconds, a cap from 1 to 1000.
        private void RepairStacks()
        {
            var rows = pack.Simulation.RepairStacks;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0))
                .Concat(pack.Simulation.TargetCounts.SelectMany(row => new[] { row.Key, row.DecoyKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.SkillStacks.Select(row => row.Key)).Concat(pack.Simulation.BonusArmorStacks.Select(row => row.Key))
                .Concat(pack.Simulation.DecoyDraws.Select(row => row.Key))
                .Concat(pack.Simulation.SkillsIdle.Select(row => row.Key)).Concat(pack.Simulation.SkillClocks.Select(row => row.Key))
                .Concat(pack.Simulation.CoverTimers.Select(row => row.Key)).Concat(pack.Simulation.SkillAgents.Select(row => row.Key))
                .Concat(pack.Simulation.ArmorPasses.Select(row => row.Key)).ToHashSet(StringComparer.Ordinal);
            var (talents, keys) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.repairStacks[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-repair-stacks", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-repair-stacks", path + ".talent", $"Talent {Q(row.Talent)} has two repairing counts"); }
                var input = pack.NumericContextInputs.FirstOrDefault(entry => entry.ID == row.Key);
                var whole = input is not null && (input.Step <= 0 || Math.Abs(1 / input.Step - Math.Round(1 / input.Step)) <= 1e-8);
                if (input is null || input.Min != 0 || input.Max < row.Max || !whole || taken.Contains(row.Key) || SwapStacksKey(row.Key) || !keys.Add(row.Key))
                { Error("bad-sim-repair-stacks", path + ".key", "A repairing count's key needs a numeric input from 0, in whole numbers, up to at least its cap, that nothing else drives, and one of its own"); }
                if (row.Start < 0 || row.Start > row.Max) { Error("bad-sim-repair-stacks", path + ".start", "A repairing count starts from 0 up to its cap"); }
                if (!double.IsFinite(row.Every) || row.Every < 0.1 || row.Every > 60)
                { Error("bad-sim-repair-stacks", path + ".every", "A repairing count ticks every so many seconds, from 0.1 up to 60"); }
                if (row.Max is < 1 or > 1000) { Error("bad-sim-repair-stacks", path + ".max", "A repairing count's cap is from 1 to 1000"); }
            }
        }

        // Armor repairs from the damage skills deal (ADR 0066: Return to Sender): a known talent's, one row a talent, its share and any cap known
        // stats, a tick from 0.1 up to 60 seconds, and any skills left out known, each once.
        private void SkillDamageRepairs()
        {
            var rows = pack.Simulation.SkillDamageRepairs;
            var talents = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.skillDamageRepairs[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-skill-damage-repair", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-skill-damage-repair", path + ".talent", $"Talent {Q(row.Talent)} has two repairs from skill damage"); }
                foreach (var (stat, field) in new[] { (row.Share, "share"), (row.BonusArmorCap, "bonusArmorCap") })
                {
                    if ((field == "share" || stat.Length > 0) && pack.Stats.All(entry => entry.ID != stat)) { Error("unknown-stat", $"{path}.{field}", $"Unknown stat {Q(stat)}"); }
                }
                if (!double.IsFinite(row.Every) || row.Every < 0.1 || row.Every > 60)
                { Error("bad-sim-skill-damage-repair", path + ".every", "A repair from skill damage comes every so many seconds, from 0.1 up to 60"); }
                for (var at = 0; at < row.Except.Length; at++)
                {
                    var skill = row.Except[at];
                    if (pack.ActiveSkills.All(entry => entry.ID != skill) || row.Except.IndexOf(skill) != at)
                    { Error("bad-sim-skill-damage-repair", $"{path}.except[{at}]", $"A skill left out is a known one, named once, not {Q(skill)}"); }
                }
            }
        }

        // A swap count's key (ADR 0059): the fight sets it from the weapon's hits and swaps.
        private bool SwapStacksKey(string key) => key.Length > 0 && pack.Simulation.SwapStacks.Any(row => row.Key == key);

        // Counts cashed in at a swap away (ADR 0059: Busy Little Bee): a known talent's, one row a talent, each its own key, a numeric input
        // from 0, on a grid of whole numbers, up to at least the row's cap, that nothing else in fights drives. A cap from 1 to 1000; a bonus
        // from 0.1 up to 600 seconds.
        private void SwapStacks()
        {
            var rows = pack.Simulation.SwapStacks;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0))
                .Concat(pack.Simulation.TargetCounts.SelectMany(row => new[] { row.Key, row.DecoyKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.SkillStacks.Select(row => row.Key)).Concat(pack.Simulation.BonusArmorStacks.Select(row => row.Key))
                .Concat(pack.Simulation.RepairStacks.Select(row => row.Key)).Concat(pack.Simulation.DecoyDraws.Select(row => row.Key))
                .Concat(pack.Simulation.SkillsIdle.Select(row => row.Key)).Concat(pack.Simulation.SkillClocks.Select(row => row.Key))
                .Concat(pack.Simulation.CoverTimers.Select(row => row.Key)).Concat(pack.Simulation.SkillAgents.Select(row => row.Key))
                .Concat(pack.Simulation.ArmorPasses.Select(row => row.Key)).ToHashSet(StringComparer.Ordinal);
            var (talents, keys) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.swapStacks[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-swap-stacks", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-swap-stacks", path + ".talent", $"Talent {Q(row.Talent)} has two swap counts"); }
                var input = pack.NumericContextInputs.FirstOrDefault(entry => entry.ID == row.Key);
                var whole = input is not null && (input.Step <= 0 || Math.Abs(1 / input.Step - Math.Round(1 / input.Step)) <= 1e-8);
                if (input is null || input.Min != 0 || input.Max < row.Max || !whole || taken.Contains(row.Key) || !keys.Add(row.Key))
                { Error("bad-sim-swap-stacks", path + ".key", "A swap count's key needs a numeric input from 0, in whole numbers, up to at least its cap, that nothing else drives, and one of its own"); }
                if (row.Max is < 1 or > 1000) { Error("bad-sim-swap-stacks", path + ".max", "A swap count's cap is from 1 to 1000"); }
                if (!double.IsFinite(row.Duration) || row.Duration < 0.1 || row.Duration > 600)
                { Error("bad-sim-swap-stacks", path + ".duration", "A swap count's bonus lasts from 0.1 up to 600 seconds"); }
            }
        }

        // A factor's key held on each enemy (ADR 0046, ADR 0061): a true-only selector that only buffs held on each enemy turn on (reset on
        // target_death, not forSkillUsed), and that no rule, blast or requires gates on and no zone mark sets, as fights keep it off in the
        // player's state.
        private bool HiddenFactorKey(string key)
        {
            var holders = pack.Simulation.Triggers.Where(other => other.Key == key).ToArray();
            return pack.Selectors.FirstOrDefault(selector => selector.ID == key) is { Values: ["true"] } && holders.Length > 0 &&
                holders.All(other => other.Kind == "buff" && other.ResetOn == "target_death" && !other.ForSkillUsed) &&
                !pack.Simulation.Triggers.Any(other => other.WhileKey == key || other.RequiresContext?.ContainsKey(key) == true) &&
                !pack.Simulation.Blasts.Any(blast => blast.WhileKeys.Contains(key)) && !pack.Simulation.Skills.Any(skill => skill.Zones?.Key == key);
        }

        // Factors on all the player's damage an enemy takes while holding a key (ADR 0061 stage 3a): a stat, and a key as a status's factor has,
        // each row its own key, which no status's factor names.
        private void TakenFactors()
        {
            var rows = pack.Simulation.TakenFactors;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var path = $"simulation.takenFactors[{i}]";
                Stat(rows[i].Stat, path + ".stat");
                if (!(HiddenFactorKey(rows[i].Key) || TierFactorKey(rows[i].Key) || StatusCycleKey(rows[i].Key)) || !keys.Add(rows[i].Key) || pack.Simulation.StatusDamage.Any(damage => damage.TakenFactor?.Key == rows[i].Key))
                { Error("bad-sim-taken-factor", path + ".key", "A taken factor's key needs a true-only selector held only by buffs reset on target_death (not forSkillUsed), or a tier key no rule holds, or a status cycle's key, that no rule, blast or requires gates on, no zone mark sets, and no other factor names"); }
            }
        }

        // A tier key (ADR 0063: Weakest Link) a taken factor may name: no rule holds it or gates on it, no blast and no zone mark.
        private bool TierFactorKey(string key) => TierKey(key) &&
            !pack.Simulation.Triggers.Any(rule => rule.Drives(key) || rule.WhileKey == key || rule.RequiresContext?.ContainsKey(key) == true) &&
            !pack.Simulation.Blasts.Any(blast => blast.WhileKeys.Contains(key)) && !pack.Simulation.Skills.Any(skill => skill.Zones?.Key == key);

        // A tier key (ADR 0063): the fight sets it from the tiers of the enemies present.
        private bool TierKey(string key) => key.Length > 0 && pack.Simulation.TierKeys.Any(row => row.Key == key);

        // Each enemy target profile's tier (ADR 0063): an enemy_target profile once each, its tiers 1 to 3 once each, each share above 0 and up to
        // 1, the shares summing to 1 within 0.005 (the source's rounded percentages: R230's profile 3 sums to 100.1%).
        private void TargetTiers()
        {
            var rows = pack.Simulation.TargetTiers;
            var profiles = pack.NumericContextInputs.FirstOrDefault(input => input.ID == "enemy_target")?.Options.Select(option => (int)option.Value).ToHashSet() ?? [];
            var seen = new HashSet<int>();
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.targetTiers[{i}]";
                if (row.Profile <= 0 || !profiles.Contains(row.Profile) || !seen.Add(row.Profile))
                { Error("bad-sim-target-tier", path + ".profile", "A tier row names an enemy_target profile, once"); }
                if (row.Tiers.IsDefaultOrEmpty || row.Tiers.Any(share => share.Tier is < 1 or > 3 || !double.IsFinite(share.Share) || share.Share <= 0 || share.Share > 1) ||
                    row.Tiers.Select(share => share.Tier).Distinct().Count() != row.Tiers.Length || Math.Abs(row.Tiers.Sum(share => share.Share) - 1) > 0.005)
                { Error("bad-sim-target-tier", path + ".tiers", "A profile's tiers are 1 to 3, once each, with shares above 0 summing to 1 (within 0.005)"); }
            }
        }

        // Keys held on the highest or lowest tier of enemy present (ADR 0063): a known talent's, one row a talent, its key a selector with only
        // the value true that nothing else drives, and a pick of highest or lowest. Talents may share a key (a talent and its Perfect), and then
        // its pick. Tier keys need tier rows.
        private void TierKeys()
        {
            var rows = pack.Simulation.TierKeys;
            if (!rows.IsDefaultOrEmpty && pack.Simulation.TargetTiers.IsDefaultOrEmpty)
            { Error("bad-sim-tier-key", "simulation.tierKeys", "Tier keys need the profiles' tiers (targetTiers)"); }
            var talents = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.tierKeys[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-tier-key", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-tier-key", path + ".talent", $"Talent {Q(row.Talent)} has two tier keys"); }
                var elsewhere = pack.Simulation.Triggers.Any(rule => rule.Drives(row.Key) || rule.AnyKey == row.Key || rule.Bank == row.Key) ||
                    pack.Simulation.HeadshotCycles.Any(cycle => cycle.Key == row.Key) || pack.Simulation.Pools.Any(pool => pool.Key == row.Key) || row.Key == CoverSelector ||
                    row.Key == FullArmorSelector || CoverStacksKey(row.Key) || ArmorKey(row.Key) || TargetCountKey(row.Key) || DrawKey(row.Key) || IdleKey(row.Key) ||
                    TimerKey(row.Key) || AgentKey(row.Key) || SkillStacksKey(row.Key) || ArmorStacksKey(row.Key) || RepairStacksKey(row.Key) || SwapStacksKey(row.Key) ||
                    SwapCycleKey(row.Key) || ClockKey(row.Key) || pack.Simulation.Skills.Any(skill => skill.Zones?.Key == row.Key) ||
                    pack.Simulation.RoamingMarks.Any(mark => mark.Key == row.Key || mark.CritKey == row.Key) ||
                    pack.Simulation.StatusDamage.Any(damage => damage.TakenFactor?.Key == row.Key) || StatusCycleKey(row.Key);
                if (pack.Selectors.FirstOrDefault(entry => entry.ID == row.Key) is not { Values: ["true"] } || elsewhere)
                { Error("bad-sim-tier-key", path + ".key", "A tier key needs a selector with only the value true that nothing else drives"); }
                if (row.Pick is not (SimTierKey.Highest or SimTierKey.Lowest))
                { Error("bad-sim-tier-key", path + ".pick", $"A tier key's pick is {SimTierKey.Highest} or {SimTierKey.Lowest}"); }
                else if (rows.Take(i).Any(other => other.Key == row.Key && other.Pick != row.Pick))
                { Error("bad-sim-tier-key", path + ".pick", "Tier keys sharing a key share their pick"); }
            }
        }

        // A key some fight row or rule drives, or a factor reads: a roaming mark's keys may be none of them (ADR 0061 stage 3c).
        private bool DrivenElsewhere(string key) => DrivenByRow(key) || StatusCycleKey(key) || pack.Simulation.TakenFactors.Any(row => row.Key == key);

        private bool DrivenByRow(string key) => pack.Simulation.Triggers.Any(rule => rule.Drives(key) || rule.AnyKey == key || rule.Bank == key || rule.WhileKey == key ||
                rule.RequiresContext?.ContainsKey(key) == true) ||
            pack.Simulation.HeadshotCycles.Any(cycle => cycle.Key == key) || pack.Simulation.Pools.Any(pool => pool.Key == key) || key == CoverSelector || CoverStacksKey(key) ||
            ArmorKey(key) || TargetCountKey(key) || DrawKey(key) || IdleKey(key) || TimerKey(key) || AgentKey(key) || SkillStacksKey(key) || ArmorStacksKey(key) ||
            RepairStacksKey(key) || SwapStacksKey(key) || SwapCycleKey(key) || ClockKey(key) || TierKey(key) || pack.Simulation.Skills.Any(skill => skill.Zones?.Key == key) ||
            pack.Simulation.Blasts.Any(blast => blast.WhileKeys.Contains(key)) ||
            pack.Simulation.StatusDamage.Any(damage => damage.TakenFactor?.Key == key);

        // Marks a talent puts on an enemy in reach (ADR 0061 stage 3c: Agonizing Bite): a known talent's, one row a talent, two true-only selectors
        // of its own that nothing else drives or reads, a factor stat, reaches up to a blast's, and times within bounds.
        private void RoamingMarks()
        {
            var rows = pack.Simulation.RoamingMarks;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var talents = new HashSet<string>(StringComparer.Ordinal);
            bool Selector(string key) => pack.Selectors.FirstOrDefault(selector => selector.ID == key) is { Values: ["true"] };
            static bool Seconds(double value, bool zero) => double.IsFinite(value) && (zero ? value >= 0 : value > 0) && value <= SimRoamingMark.MaximumSeconds;
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.roamingMarks[{i}]";
                if (!pack.Talents.Any(talent => talent.ID == row.Talent) || !talents.Add(row.Talent))
                { Error("bad-sim-roaming-mark", path + ".talent", "A roaming mark needs a known talent, one row a talent"); }
                foreach (var (key, field) in new[] { (row.Key, "key"), (row.CritKey, "critKey") })
                {
                    if (!Selector(key) || !keys.Add(key) || DrivenElsewhere(key))
                    { Error("bad-sim-roaming-mark", path + "." + field, "A roaming mark's keys need true-only selectors of their own that no rule, row, gate, blast, zone or factor drives or reads"); }
                }
                Stat(row.Factor, path + ".factor");
                if (!double.IsFinite(row.Near) || !double.IsFinite(row.Far) || row.Near <= 0 || row.Near > row.Far || row.Far > SimBlastDefinition.MaximumWithin)
                { Error("bad-sim-roaming-mark", path + ".far", $"A roaming mark needs a near reach above 0, up to its far reach, up to {SimBlastDefinition.MaximumWithin:G} m"); }
                if (!Seconds(row.CritSeconds, false) || !Seconds(row.SameDelay, true) || !Seconds(row.RemoveDelay, true) || !Seconds(row.Retry, false))
                {
                    Error("bad-sim-roaming-mark", path + ".critSeconds", $"A roaming mark needs critSeconds and retry above 0, and sameDelay and removeDelay from 0, all up to " +
                        $"{SimRoamingMark.MaximumSeconds:G} s");
                }
            }
        }

        // A swap cycle's key (ADR 0060): the fight steps it at swaps.
        private bool SwapCycleKey(string key) => key.Length > 0 && pack.Simulation.SwapCycles.Any(row => row.Key == key);

        // Groups stepped through at swaps (ADR 0060: Counter): a known talent's, one row a talent, each its own key, a selector that nothing else
        // in fights drives; 2 to 10 values, each the selector's and none twice (a selector value left out is never stepped to); 1 to 3 weapon
        // slots, none twice; a step from 0.1 up to 600 seconds; a refill on one of the values, or none. A distance default can't set the key, as
        // it names a numeric input.
        private void SwapCycles()
        {
            var rows = pack.Simulation.SwapCycles;
            var taken = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).Concat(pack.Simulation.Triggers.Select(rule => rule.Bank).Where(bank => bank.Length > 0))
                .Concat(pack.Simulation.HeadshotCycles.Select(cycle => cycle.Key)).Concat(pack.Simulation.Pools.Select(pool => pool.Key))
                .Concat(pack.Simulation.CoverStacks.SelectMany(row => new[] { row.Key, row.OpenKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.Skills.Select(skill => skill.Zones?.Key ?? "").Where(key => key.Length > 0))
                .Concat(pack.Simulation.TargetCounts.SelectMany(row => new[] { row.Key, row.DecoyKey }).Where(key => key.Length > 0))
                .Concat(pack.Simulation.SkillStacks.Select(row => row.Key)).Concat(pack.Simulation.BonusArmorStacks.Select(row => row.Key))
                .Concat(pack.Simulation.RepairStacks.Select(row => row.Key)).Concat(pack.Simulation.SwapStacks.Select(row => row.Key))
                .Concat(pack.Simulation.DecoyDraws.Select(row => row.Key)).Concat(pack.Simulation.SkillsIdle.Select(row => row.Key))
                .Concat(pack.Simulation.SkillClocks.Select(row => row.Key)).Concat(pack.Simulation.CoverTimers.Select(row => row.Key))
                .Concat(pack.Simulation.SkillAgents.Select(row => row.Key)).Concat(pack.Simulation.ArmorPasses.Select(row => row.Key))
                .Append(CoverSelector).Append(FullArmorSelector).ToHashSet(StringComparer.Ordinal);
            var weaponSlots = pack.Slots.Where(slot => slot.Weapon).Select(slot => slot.ID).ToHashSet(StringComparer.Ordinal);
            var (talents, keys) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.swapCycles[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-swap-cycle", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-swap-cycle", path + ".talent", $"Talent {Q(row.Talent)} has two swap cycles"); }
                var selector = pack.Selectors.FirstOrDefault(entry => entry.ID == row.Key);
                if (selector is null || taken.Contains(row.Key) || !keys.Add(row.Key))
                { Error("bad-sim-swap-cycle", path + ".key", "A swap cycle's key needs a selector that nothing else drives, and one of its own"); }
                if (row.Values.IsDefault || row.Values.Length is < 2 or > 10 || row.Values.Distinct(StringComparer.Ordinal).Count() != row.Values.Length ||
                    selector is not null && row.Values.Any(value => !selector.Values.Contains(value)))
                { Error("bad-sim-swap-cycle", path + ".values", "A swap cycle steps through 2 to 10 of its selector's values, each once"); }
                if (row.Slots.IsDefault || row.Slots.Length is < 1 or > 3 || row.Slots.Distinct(StringComparer.Ordinal).Count() != row.Slots.Length ||
                    row.Slots.Any(slot => !weaponSlots.Contains(slot)))
                { Error("bad-sim-swap-cycle", path + ".slots", "A swap cycle steps at swaps into 1 to 3 weapon slots, each once"); }
                if (!double.IsFinite(row.Duration) || row.Duration < 0.1 || row.Duration > 600)
                { Error("bad-sim-swap-cycle", path + ".duration", "A swap cycle's step lasts from 0.1 up to 600 seconds"); }
                if (row.Refill.Length > 0 && (row.Values.IsDefault || !row.Values.Contains(row.Refill)))
                { Error("bad-sim-swap-cycle", path + ".refill", "A swap cycle refills on entering one of its values"); }
            }
        }

        private static bool Alternates(SimTriggerDefinition rule) => rule.Also.Select(gain => gain.On).Append(rule.On).Concat(rule.OtherEvents).Any(SimAlternation.IsEvent);

        // Kills alternating between two ranges (ADR 0039): one talent's, which some gear or a set carries and no weapon does, so it hears every kill of
        // the player's; a range, a known threshold stat and a lockout. Its events are its own buff rules' alone.
        private void Alternations()
        {
            var entries = pack.Simulation.Alternations;
            var weaponSlots = pack.Slots.Where(slot => slot.Weapon).Select(slot => slot.ID).ToHashSet(StringComparer.Ordinal);
            var held = pack.Items.Where(item => weaponSlots.Contains(item.Slot)).SelectMany(item => item.TalentSlots).SelectMany(slot => slot.Choices).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                var path = $"simulation.alternations[{i}]";
                if (held.Contains(entry.Talent) || pack.Talents.FirstOrDefault(talent => talent.ID == entry.Talent) is not { } talent ||
                    talent.ModeledBySets.IsDefaultOrEmpty && !pack.Items.Any(item => item.TalentSlots.Any(slot => slot.Choices.Contains(talent.ID))))
                { Error("bad-sim-alternation", path + ".talent", $"{Q(entry.Talent)} isn't a talent some gear or a set carries and no weapon does"); }
                if (i > 0) { Error("bad-sim-alternation", path, "Only one talent's kills alternate"); }
                if (!double.IsFinite(entry.Range) || entry.Range is <= 0 or > SimAlternation.MaximumRange)
                { Error("bad-sim-alternation", path + ".range", $"An alternation's range is above 0 up to {SimAlternation.MaximumRange:G} metres"); }
                if (pack.Stats.All(stat => stat.ID != entry.Threshold)) { Error("unknown-stat", path + ".threshold", $"Unknown stat {Q(entry.Threshold)}"); }
                if (!double.IsFinite(entry.Lockout) || entry.Lockout is < 0 or > 600) { Error("bad-sim-alternation", path + ".lockout", "An alternation's lockout is from 0 to 600 s"); }
            }
            for (var i = 0; i < pack.Simulation.Triggers.Length; i++)
            {
                var rule = pack.Simulation.Triggers[i];
                if (rule.WhileKey.Length > 0 && pack.Simulation.Triggers.Any(other => other.Key == rule.WhileKey && Alternates(other)))
                { Error("bad-sim-trigger", $"simulation.triggers[{i}].whileKey", $"{Q(rule.WhileKey)} is the user's setting in a fight without a distance, so it can't gate a rule"); }
                if (!Alternates(rule)) { continue; }
                // Without a distance it steps aside whole and leaves its key to the user, so it gains on nothing else and every rule on its key is one.
                if (rule.Kind != "buff" || entries.All(entry => entry.Talent != rule.Talent) || !SimAlternation.IsEvent(rule.On) || rule.Also.Any(gain => !SimAlternation.IsEvent(gain.On)) ||
                    !rule.WeaponTags.IsDefaultOrEmpty || rule.RequiresContext is { Count: > 0 } || pack.Simulation.Triggers.Any(other => other.Key == rule.Key && !Alternates(other)))
                {
                    Error("bad-sim-trigger", $"simulation.triggers[{i}]", "An alternation's events are for buffs of its talent that gain on them alone, without weaponTags or requires, on keys only such buffs hold");
                }
            }
            for (var i = 0; i < pack.Simulation.TalentDamage.Length; i++)
            {
                if (SimAlternation.IsEvent(pack.Simulation.TalentDamage[i].On)) { Error("bad-sim-talent-damage", $"simulation.talentDamage[{i}].on", "Only a buff hears an alternation's events"); }
            }
        }

        // A bonus on the hit after a headshot kill (ADR 0023: Headhunter): a known talent, once, a share above 0 up to 10, a known cap stat
        // and a window above 0 up to 600 s.
        private void NextHitBonuses()
        {
            var bonuses = pack.Simulation.NextHitBonuses;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var stats = pack.Stats.Select(stat => stat.ID).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < bonuses.Length; i++)
            {
                var bonus = bonuses[i];
                var path = $"simulation.nextHitBonuses[{i}]";
                if (pack.Talents.All(talent => talent.ID != bonus.Talent)) { Error("bad-sim-next-hit-bonus", path + ".talent", $"Unknown talent {Q(bonus.Talent)}"); }
                else if (!seen.Add(bonus.Talent)) { Error("bad-sim-next-hit-bonus", path + ".talent", $"Talent {Q(bonus.Talent)} has two next-hit bonuses"); }
                if (!double.IsFinite(bonus.Share) || bonus.Share is <= 0 or > 10) { Error("bad-sim-next-hit-bonus", path + ".share", "A next-hit bonus's share is above 0, up to 10"); }
                if (!stats.Contains(bonus.Cap)) { Error("unknown-stat", path + ".cap", $"Unknown stat {Q(bonus.Cap)}"); }
                if (!double.IsFinite(bonus.Window) || bonus.Window is <= 0 or > 600) { Error("bad-sim-next-hit-bonus", path + ".window", "A next-hit bonus's window is above 0, up to 600 s"); }
            }
        }

        // Cuts to a status's resistance on a hit (ADR 0071: Primer Rounds): a known talent's, one row a talent and one a status, a fight status,
        // its cut a known stat, and above 0 up to the maximum seconds. An enemy holds one cut a status, so two rows can't share one.
        private void HitResistanceCuts()
        {
            var rows = pack.Simulation.HitResistanceCuts;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var statuses = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.hitResistanceCuts[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-hit-resistance-cut", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!seen.Add(row.Talent)) { Error("bad-sim-hit-resistance-cut", path + ".talent", $"Talent {Q(row.Talent)} has two resistance cuts"); }
                if (!Statuses.Contains(row.Status)) { Error("bad-sim-hit-resistance-cut", path + ".status", $"Unknown status {Q(row.Status)}"); }
                else if (!statuses.Add(row.Status)) { Error("bad-sim-hit-resistance-cut", path + ".status", $"Status {Q(row.Status)} has two resistance cuts"); }
                if (pack.Stats.All(stat => stat.ID != row.Cut)) { Error("unknown-stat", path + ".cut", $"Unknown stat {Q(row.Cut)}"); }
                if (!(double.IsFinite(row.Seconds) && row.Seconds is > 0 and <= SimHitResistanceCut.MaximumSeconds))
                { Error("bad-sim-hit-resistance-cut", path + ".seconds", $"A resistance cut lasts above 0 up to {SimHitResistanceCut.MaximumSeconds} seconds"); }
            }
        }

        // Stacks from hits spent by a deploy (ADR 0071: Disruptor Rounds): a known talent's, one row a talent, its active stat known, 1 to the
        // maximum stacks, its seconds above 0 up to the maximum, at least one tier, each from 1 up to the stacks, rising, with a fight status;
        // reachAt 0 or 1 up to the stacks, and within 0 up to the maximum metres, above 0 with a reachAt.
        private void MarkStacks()
        {
            var rows = pack.Simulation.MarkStacks;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.markStacks[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-mark-stack", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!seen.Add(row.Talent)) { Error("bad-sim-mark-stack", path + ".talent", $"Talent {Q(row.Talent)} has two stack rows"); }
                if (pack.Stats.All(stat => stat.ID != row.Active)) { Error("unknown-stat", path + ".active", $"Unknown stat {Q(row.Active)}"); }
                if (row.Max is < 1 or > SimMarkStack.MaximumMax) { Error("bad-sim-mark-stack", path + ".max", $"Stacks hold 1 to {SimMarkStack.MaximumMax}"); }
                if (!(double.IsFinite(row.Seconds) && row.Seconds is > 0 and <= SimMarkStack.MaximumSeconds))
                { Error("bad-sim-mark-stack", path + ".seconds", $"A spend's statuses last above 0 up to {SimMarkStack.MaximumSeconds} seconds"); }
                if (row.Tiers.IsDefaultOrEmpty) { Error("bad-sim-mark-stack", path + ".tiers", "Stacks need at least one tier"); }
                var from = 0;
                for (var j = 0; j < (row.Tiers.IsDefault ? 0 : row.Tiers.Length); j++)
                {
                    var tier = row.Tiers[j];
                    if (tier.From <= from || tier.From > Math.Max(1, row.Max)) { Error("bad-sim-mark-stack", $"{path}.tiers[{j}].from", "Tiers start from 1 up to the stacks, each above the last"); }
                    from = Math.Max(from, tier.From);
                    if (!Statuses.Contains(tier.Status)) { Error("bad-sim-mark-stack", $"{path}.tiers[{j}].status", $"Unknown status {Q(tier.Status)}"); }
                }
                if (row.ReachAt < 0 || row.ReachAt > Math.Max(1, row.Max)) { Error("bad-sim-mark-stack", path + ".reachAt", "A reach starts from 1 up to the stacks, or 0 for none"); }
                if (!(double.IsFinite(row.Within) && row.Within >= 0 && row.Within <= SimMarkStack.MaximumWithin) || row.ReachAt > 0 != row.Within > 0)
                { Error("bad-sim-mark-stack", path + ".within", $"A reach needs above 0 up to {SimMarkStack.MaximumWithin} metres, and only a reach has one"); }
            }
        }

        // A status cycle's key (ADR 0079): the fight sets it on each enemy from its count.
        private bool StatusCycleKey(string key) => key.Length > 0 && pack.Simulation.StatusCycles.Any(row => row.Key == key);

        // Statuses a talent puts on the player (ADR 0080: Payment in Kind): a known talent's, one row a talent; the key of one of its own stacks
        // rules; a fight status; and times and a share within bounds, the period up to the whole length.
        private void SelfStatuses()
        {
            var rows = pack.Simulation.SelfStatuses;
            var talents = new HashSet<string>(StringComparer.Ordinal);
            static bool Within(double value, double most) => double.IsFinite(value) && value > 0 && value <= most;
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.selfStatuses[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-self-status", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-self-status", path + ".talent", $"Talent {Q(row.Talent)} has two statuses on the player"); }
                if (!pack.Simulation.Triggers.Any(rule => rule.Kind == "stacks" && rule.Key == row.Stacks && rule.Talent == row.Talent))
                { Error("bad-sim-self-status", path + ".stacks", $"{Q(row.Stacks)} isn't the key of a stacks rule of the talent"); }
                if (!Statuses.Contains(row.Status)) { Error("bad-sim-self-status", path + ".status", $"Unknown status {Q(row.Status)}"); }
                if (!(row.Delay == 0 || Within(row.Delay, SimSelfStatus.MaximumSeconds))) { Error("bad-sim-self-status", path + ".delay", $"The status comes 0 to {SimSelfStatus.MaximumSeconds} seconds after the reload"); }
                if (!Within(row.Seconds, SimSelfStatus.MaximumSeconds)) { Error("bad-sim-self-status", path + ".seconds", $"The status lasts above 0 up to {SimSelfStatus.MaximumSeconds} seconds"); }
                else if (!(row.Period >= 0.05 && row.Period <= row.Seconds)) { Error("bad-sim-self-status", path + ".period", "It ticks every 0.05 s or more, up to its whole length"); }
                if (!Within(row.Share, 1)) { Error("bad-sim-self-status", path + ".share", "A tick takes above 0 up to 1 of maximum armor a stack"); }
            }
        }

        // Delayed damage (ADR 0079: Tenacity): a known talent's, one row a talent; seconds, shares and kills within bounds, the base up to the most.
        private void DamageDelays()
        {
            var rows = pack.Simulation.DamageDelays;
            var talents = new HashSet<string>(StringComparer.Ordinal);
            static bool Share(double value) => double.IsFinite(value) && value is >= 0 and <= 1;
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.damageDelays[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-damage-delay", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-damage-delay", path + ".talent", $"Talent {Q(row.Talent)} has two damage delays"); }
                if (!(double.IsFinite(row.Seconds) && row.Seconds is > 0 and <= SimDamageDelay.MaximumSeconds))
                { Error("bad-sim-damage-delay", path + ".seconds", $"Damage is held back above 0 up to {SimDamageDelay.MaximumSeconds} seconds"); }
                if (!(Share(row.Max) && row.Max > 0)) { Error("bad-sim-damage-delay", path + ".max", "The largest share held back is above 0 up to 1"); }
                else if (!(Share(row.Base) && row.Base <= row.Max)) { Error("bad-sim-damage-delay", path + ".base", "The base share held back is from 0 up to the largest"); }
                if (!Share(row.BodyShot)) { Error("bad-sim-damage-delay", path + ".bodyShot", "A body shot adds a share from 0 to 1"); }
                if (!Share(row.Headshot)) { Error("bad-sim-damage-delay", path + ".headshot", "A headshot adds a share from 0 to 1"); }
                if (row.Kills is < 1 or > SimDamageDelay.MaximumKills) { Error("bad-sim-damage-delay", path + ".kills", $"1 to {SimDamageDelay.MaximumKills} kills remove what's held back"); }
                if (!Share(row.ReloadCut)) { Error("bad-sim-damage-delay", path + ".reloadCut", "A reload takes 0 to 1 of the share"); }
            }
        }

        // A raised shield taking no damage for a time (Vanguard): a known talent's, one row a talent; seconds within bounds, coming back no sooner
        // than they end.
        private void ShieldImmunities()
        {
            var rows = pack.Simulation.ShieldImmunities;
            var talents = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.shieldImmunities[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-shield-immunity", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-shield-immunity", path + ".talent", $"Talent {Q(row.Talent)} has two shield immunities"); }
                if (!(double.IsFinite(row.Duration) && row.Duration is > 0 and <= SimShieldImmunity.MaximumSeconds))
                { Error("bad-sim-shield-immunity", path + ".duration", $"A shield takes no damage for above 0 up to {SimShieldImmunity.MaximumSeconds} seconds"); }
                else if (!(double.IsFinite(row.Every) && row.Every >= row.Duration && row.Every <= SimShieldImmunity.MaximumSeconds))
                { Error("bad-sim-shield-immunity", path + ".every", $"It can come again from its duration up to {SimShieldImmunity.MaximumSeconds} seconds after the raise that gave it"); }
            }
        }

        // Cycles of statuses on each enemy (ADR 0079: Septic Shock): a known talent's, one row a talent; pellets from 1; at least one step, their
        // hits rising from 1 up to the last hit, each a fight status (one that ticks needs its statusDamage row), its two lengths 0 or more and together above 0 up to the maximum; a key of its
        // own, a true-only selector a taken factor names and nothing else drives or reads, from a hit up to the last; and seconds within bounds.
        private void StatusCycles()
        {
            var rows = pack.Simulation.StatusCycles;
            var talents = new HashSet<string>(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.statusCycles[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-status-cycle", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!talents.Add(row.Talent)) { Error("bad-sim-status-cycle", path + ".talent", $"Talent {Q(row.Talent)} has two status cycles"); }
                if (row.Pellets is < 1 or > SimStatusCycle.MaximumPellets) { Error("bad-sim-status-cycle", path + ".pellets", $"A cycle's full shot has 1 to {SimStatusCycle.MaximumPellets} pellets"); }
                if (row.LastHit is < 1 or > SimStatusCycle.MaximumHits) { Error("bad-sim-status-cycle", path + ".lastHit", $"A cycle counts 1 to {SimStatusCycle.MaximumHits} shots"); }
                if (!(double.IsFinite(row.Seconds) && row.Seconds is > 0 and <= SimStatusCycle.MaximumSeconds))
                { Error("bad-sim-status-cycle", path + ".seconds", $"A cycle ends above 0 up to {SimStatusCycle.MaximumSeconds} seconds after its last counted shot"); }
                if (row.Steps.IsDefaultOrEmpty) { Error("bad-sim-status-cycle", path + ".steps", "A cycle needs at least one step"); }
                var last = 0;
                for (var j = 0; j < (row.Steps.IsDefault ? 0 : row.Steps.Length); j++)
                {
                    var step = row.Steps[j];
                    if (step.Hit <= last || step.Hit > Math.Max(1, row.LastHit)) { Error("bad-sim-status-cycle", $"{path}.steps[{j}].hit", "Steps come from the first shot up to the last, each after the one before"); }
                    last = Math.Max(last, step.Hit);
                    if (!Statuses.Contains(step.Status)) { Error("bad-sim-status-cycle", $"{path}.steps[{j}].status", $"Unknown status {Q(step.Status)}"); }
                    else if (DamagingStatuses.Contains(step.Status) && !pack.Simulation.StatusDamage.Any(damage => damage.Status == step.Status))
                    { Error("bad-sim-status-cycle", $"{path}.steps[{j}].status", $"A cycle's {Q(step.Status)} needs a statusDamage row to tick"); }
                    if (!(double.IsFinite(step.Base) && step.Base >= 0 && double.IsFinite(step.Scaled) && step.Scaled >= 0 && step.Base + step.Scaled is > 0 and <= SimStatusCycle.MaximumSeconds))
                    { Error("bad-sim-status-cycle", $"{path}.steps[{j}].base", $"A step's base and scaled seconds are 0 or more, and together above 0 up to {SimStatusCycle.MaximumSeconds}"); }
                }
                if (row.KeyHit < 1 || row.KeyHit > Math.Max(1, row.LastHit)) { Error("bad-sim-status-cycle", path + ".keyHit", "A cycle's key is held from the first shot up to the last"); }
                if (pack.Selectors.FirstOrDefault(entry => entry.ID == row.Key) is not { Values: ["true"] } || !keys.Add(row.Key) || DrivenByRow(row.Key) ||
                    pack.Simulation.RoamingMarks.Any(mark => mark.Key == row.Key || mark.CritKey == row.Key) || pack.Simulation.TakenFactors.All(factor => factor.Key != row.Key))
                { Error("bad-sim-status-cycle", path + ".key", "A cycle's key needs a true-only selector of its own that a taken factor names and nothing else drives or reads"); }
            }
        }

        // Primers (ADR 0071: Geri and Freki): a known talent's, one row a talent, its three stats known, at most 1 to the maximum primers, doubling
        // at 1 up to that, and its seconds above 0 up to the maximum.
        private void Primers()
        {
            var rows = pack.Simulation.Primers;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.primers[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-primer", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!seen.Add(row.Talent)) { Error("bad-sim-primer", path + ".talent", $"Talent {Q(row.Talent)} has two primer rows"); }
                foreach (var (field, stat) in new[] { ("damage", row.Damage), ("armorShare", row.ArmorShare), ("armorDamage", row.ArmorDamage) })
                {
                    if (pack.Stats.All(entry => entry.ID != stat)) { Error("unknown-stat", $"{path}.{field}", $"Unknown stat {Q(stat)}"); }
                }
                if (row.Max is < 1 or > SimPrimer.MaximumMax) { Error("bad-sim-primer", path + ".max", $"Primers hold 1 to {SimPrimer.MaximumMax}"); }
                else if (row.DoubleAt < 1 || row.DoubleAt > row.Max) { Error("bad-sim-primer", path + ".doubleAt", "Primers double at 1 up to their maximum"); }
                if (!(double.IsFinite(row.Seconds) && row.Seconds is > 0 and <= SimPrimer.MaximumSeconds))
                { Error("bad-sim-primer", path + ".seconds", $"A defensive detonation lasts above 0 up to {SimPrimer.MaximumSeconds} seconds"); }
            }
        }

        // Copies of a status on the player to the next magazine (ADR 0071: Rule Them All): a known talent's, one row a talent, its share a known
        // stat, its seconds above 0 up to the maximum, and at least one status, each a fight status and listed once.
        private void StatusCopies()
        {
            var rows = pack.Simulation.StatusCopies;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.statusCopies[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-status-copy", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!seen.Add(row.Talent)) { Error("bad-sim-status-copy", path + ".talent", $"Talent {Q(row.Talent)} has two status copies"); }
                if (pack.Stats.All(stat => stat.ID != row.Share)) { Error("unknown-stat", path + ".share", $"Unknown stat {Q(row.Share)}"); }
                if (!(double.IsFinite(row.Seconds) && row.Seconds is > 0 and <= SimStatusCopy.MaximumSeconds))
                { Error("bad-sim-status-copy", path + ".seconds", $"A copied status lasts above 0 up to {SimStatusCopy.MaximumSeconds} seconds"); }
                if (row.Statuses.IsDefaultOrEmpty) { Error("bad-sim-status-copy", path + ".statuses", "A status copy needs at least one status"); continue; }
                var listed = new HashSet<string>(StringComparer.Ordinal);
                for (var j = 0; j < row.Statuses.Length; j++)
                {
                    if (!Statuses.Contains(row.Statuses[j])) { Error("bad-sim-status-copy", $"{path}.statuses[{j}]", $"Unknown status {Q(row.Statuses[j])}"); }
                    else if (!listed.Add(row.Statuses[j])) { Error("bad-sim-status-copy", $"{path}.statuses[{j}]", $"Status {Q(row.Statuses[j])} is listed twice"); }
                }
            }
        }

        // Charged shots (ADR 0071: Electromagnetic Accelerator): a known talent's, one row a talent, its bonus a known stat and one row's only (two rows
        // reading one stat would both charge every shot it's above 0 for), and its hold above 0 up to the maximum seconds.
        private void ChargedShots()
        {
            var rows = pack.Simulation.ChargedShots;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var bonuses = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                var path = $"simulation.chargedShots[{i}]";
                if (pack.Talents.All(talent => talent.ID != row.Talent)) { Error("bad-sim-charged-shot", path + ".talent", $"Unknown talent {Q(row.Talent)}"); }
                else if (!seen.Add(row.Talent)) { Error("bad-sim-charged-shot", path + ".talent", $"Talent {Q(row.Talent)} has two charged shots"); }
                if (pack.Stats.All(stat => stat.ID != row.Bonus)) { Error("unknown-stat", path + ".bonus", $"Unknown stat {Q(row.Bonus)}"); }
                else if (!bonuses.Add(row.Bonus)) { Error("bad-sim-charged-shot", path + ".bonus", $"Stat {Q(row.Bonus)} is two charged shots' bonus"); }
                if (!(double.IsFinite(row.Seconds) && row.Seconds is > 0 and <= SimChargedShot.MaximumSeconds))
                { Error("bad-sim-charged-shot", path + ".seconds", $"A charge is held above 0 up to {SimChargedShot.MaximumSeconds} seconds"); }
            }
        }

        // A rule's lists and its requires, emptied. Lists read from a file aren't the default instance, which a record compares by reference
        // (R127), so a check that a rule sets no other field compares this, and checks the lists apart with ListsEmpty.
        private static SimTriggerDefinition WithoutLists(SimTriggerDefinition r) =>
            r with { Phases = [], Also = [], WeaponTypes = [], AnyStatusExcept = [], WeaponTags = [], Loss = [], OnStatuses = [], WhileAnyNewlyOn = [], RequiresContext = null };

        private static bool ListsEmpty(SimTriggerDefinition r) => r.Phases.IsDefaultOrEmpty && r.Also.IsDefaultOrEmpty && r.WeaponTypes.IsDefaultOrEmpty &&
            r.AnyStatusExcept.IsDefaultOrEmpty && r.WeaponTags.IsDefaultOrEmpty && r.Loss.IsDefaultOrEmpty && r.OnStatuses.IsDefaultOrEmpty && r.WhileAnyNewlyOn.IsDefaultOrEmpty && (r.RequiresContext?.Count ?? 0) == 0;

        // Skills that step aside in fights (ADR 0022): known skills, once each, with no fight rule, and a short one-line reason.
        private void SkillsAside()
        {
            var asides = pack.Simulation.SkillsAside;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var skills = pack.ActiveSkills.Select(skill => skill.ID).ToHashSet(StringComparer.Ordinal);
            var ruled = pack.Simulation.Skills.Select(rule => rule.Skill).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < asides.Length; i++)
            {
                var aside = asides[i];
                var path = $"simulation.skillsAside[{i}]";
                if (!skills.Contains(aside.Skill)) { Error("bad-sim-skill-aside", path + ".skill", $"Unknown skill {Q(aside.Skill)}"); }
                else if (!seen.Add(aside.Skill)) { Error("bad-sim-skill-aside", path + ".skill", $"Skill {Q(aside.Skill)} is listed twice"); }
                else if (ruled.Contains(aside.Skill))
                { Error("bad-sim-skill-aside", path + ".skill", $"Skill {Q(aside.Skill)} has a fight rule, so it doesn't step aside"); }
                if (string.IsNullOrWhiteSpace(aside.Why) || aside.Why.Length > 200 || aside.Why.Any(char.IsControl))
                { Error("bad-sim-skill-aside", path + ".why", "A reason is one line of up to 200 characters"); }
            }
        }

        // The parts of an enemy's body a body pellet lands on (ADR 0074): four known stats, each named once.
        private void BodyParts()
        {
            if (pack.Simulation.BodyParts is not { } parts) { return; }
            const string path = "simulation.bodyParts";
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (field, id) in new[] { ("armShare", parts.ArmShare), ("legShare", parts.LegShare), ("armDamage", parts.ArmDamage), ("legDamage", parts.LegDamage) })
            {
                if (!stats.Contains(id)) { Error("unknown-stat", $"{path}.{field}", $"Unknown stat {Q(id)}"); }
                else if (!seen.Add(id)) { Error("bad-sim-body-parts", $"{path}.{field}", $"Each body part stat is its own: {Q(id)} is named twice"); }
            }
        }

        // Enemies' resistances to the player's statuses (ADR 0075): each a fight status once, with a known stat.
        private void StatusResistance()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < pack.Simulation.StatusResistance.Length; i++)
            {
                var row = pack.Simulation.StatusResistance[i];
                var path = $"simulation.statusResistance[{i}]";
                if (!GamePack.FightStatuses.Contains(row.Status))
                { Error("bad-sim-status-resistance", path + ".status", $"A resistance is to a fight status ({string.Join(", ", GamePack.FightStatuses)}), not {Q(row.Status)}"); }
                else if (!seen.Add(row.Status)) { Error("bad-sim-status-resistance", path + ".status", $"Each status has one resistance row: {Q(row.Status)} has two"); }
                if (!stats.Contains(row.Stat)) { Error("unknown-stat", path + ".stat", $"Unknown stat {Q(row.Stat)}"); }
            }
        }

        // The armor kit a fight can use (ADR 0010).
        private void ArmorKit()
        {
            if (pack.Simulation.ArmorKit is not { } kit) { return; }
            const string path = "simulation.armorKit";
            if (!double.IsFinite(kit.Repair) || kit.Repair <= 0 || kit.Repair > 1) { Error("bad-sim-armor-kit", path + ".repair", "A kit's repair must be a share of max armor, above 0 and up to 1"); }
            if (!double.IsFinite(kit.UseSeconds) || kit.UseSeconds <= 0 || kit.UseSeconds > 60) { Error("bad-sim-armor-kit", path + ".useSeconds", "A kit's use time must be above 0 and up to 60 seconds"); }
            if (!double.IsFinite(kit.ExtendSeconds) || kit.ExtendSeconds < 0 || kit.ExtendSeconds > 60) { Error("bad-sim-armor-kit", path + ".extendSeconds", "A kit's extension must be from 0 to 60 seconds"); }
            if (!double.IsFinite(kit.MaxUseSeconds) || kit.MaxUseSeconds < kit.UseSeconds || kit.MaxUseSeconds > 60) { Error("bad-sim-armor-kit", path + ".maxUseSeconds", "A kit's longest use must be at least its use time, up to 60 seconds"); }
            foreach (var id in kit.ReplacedBySpecializations.Where(id => pack.Specializations.All(entry => entry.ID != id)))
            { Error("bad-sim-armor-kit", path + ".replacedBySpecializations", $"Unknown specialization {Q(id)}"); }
            foreach (var id in kit.ReplacedByTalents.Where(id => pack.Talents.All(entry => entry.ID != id)))
            { Error("bad-sim-armor-kit", path + ".replacedByTalents", $"Unknown talent {Q(id)}"); }
            // A kit ability (ADR 0021) belongs to a talent that replaces the kit, once each, with a known cooldown stat.
            var abilityTalents = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < kit.Abilities.Length; i++)
            {
                var ability = kit.Abilities[i];
                if (!kit.ReplacedByTalents.Contains(ability.Talent) || !abilityTalents.Add(ability.Talent))
                { Error("bad-sim-armor-kit", $"{path}.abilities[{i}].talent", "A kit ability needs a talent listed in replacedByTalents, once"); }
                if (!stats.Contains(ability.Cooldown)) { Error("unknown-stat", $"{path}.abilities[{i}].cooldown", $"Unknown stat {Q(ability.Cooldown)}"); }
            }
            if (kit.Instant is { } instant && (!double.IsFinite(instant.Repair) || instant.Repair <= 0 || instant.Repair > 1 ||
                !double.IsFinite(instant.Cooldown) || instant.Cooldown < 0 || instant.Cooldown > 600))
            { Error("bad-sim-armor-kit", path + ".instant", "An instant kit's repair must be a share of max armor above 0 and up to 1, and its cooldown from 0 to 600 seconds"); }
            // A specialization's repair over time (stage 4): one a specialization, whose kits fights then make.
            var repairing = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < kit.OverTime.Length; i++)
            {
                var row = kit.OverTime[i];
                var at = $"{path}.overTime[{i}]";
                var owners = pack.Specializations.Where(entry => entry.Nodes.Any(node => node.ID == row.Node)).ToArray();
                if (owners.Length != 1) { Error("bad-sim-armor-kit", at + ".node", $"A kit's repair over time needs a node of one specialization, not {Q(row.Node)}"); }
                else if (!repairing.Add(owners[0].ID)) { Error("bad-sim-armor-kit", at + ".node", $"A specialization has one kit repair over time: {Q(owners[0].ID)} has two"); }
                else if (kit.ReplacedBySpecializations.Contains(owners[0].ID))
                { Error("bad-sim-armor-kit", at + ".node", $"Fights with kits are refused for {Q(owners[0].ID)} while replacedBySpecializations lists it, so its repair over time would never run"); }
                static bool Share(double value) => value is >= 0 and <= SimKitRepair.MaximumShare;
                if (!Share(row.Armor) || !Share(row.Health) || row.Armor + row.Health <= 0)
                { Error("bad-sim-armor-kit", at, $"A kit's repair over time needs a share of max armor, max health or both, each from 0 to {SimKitRepair.MaximumShare}"); }
                if (row.Seconds is not (> 0 and <= SimKitRepair.MaximumSeconds) || row.Period is not (>= SimKitRepair.MinimumPeriod and <= SimKitRepair.MaximumSeconds) ||
                    row.Parts < 1 || Math.Abs(row.Parts * row.Period - row.Seconds) > 1e-9)
                { Error("bad-sim-armor-kit", at + ".period", $"A kit's repair over time lasts up to {SimKitRepair.MaximumSeconds} seconds, in whole periods of at least {SimKitRepair.MinimumPeriod} seconds"); }
                if (row.Bonus.Length > 0 && !stats.Contains(row.Bonus)) { Error("unknown-stat", at + ".bonus", $"Unknown stat {Q(row.Bonus)}"); }
            }
        }

        // Assumptions whose default follows the fight distance (P12: the enemy hit rate by distance).
        private void DistanceDefaults()
        {
            var entries = pack.Simulation.DistanceDefaults;
            if (entries.IsDefaultOrEmpty) { return; }
            // Duplicate input IDs are reported by the input checks; the first definition stands here.
            var inputs = new Dictionary<string, NumericContextInputDefinition>(StringComparer.Ordinal);
            foreach (var input in pack.NumericContextInputs) { inputs.TryAdd(input.ID, input); }
            // A trigger's key is driven in fights, which would override a distance default.
            var driven = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).ToHashSet(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                var path = $"simulation.distanceDefaults[{i}]";
                if (!inputs.TryGetValue(entry.Input, out var input)) { Error("bad-sim-distance-default", path + ".input", $"Unknown numeric input {Q(entry.Input)}"); continue; }
                if (driven.Contains(entry.Input)) { Error("bad-sim-distance-default", path + ".input", $"Input {Q(entry.Input)} is a trigger's key, which fights drive"); }
                if (TargetCountKey(entry.Input)) { Error("bad-sim-distance-default", path + ".input", $"Input {Q(entry.Input)} is a target count's key, which fights drive"); }
                if (SkillStacksKey(entry.Input)) { Error("bad-sim-distance-default", path + ".input", $"Input {Q(entry.Input)} is a slot count's key, which fights drive"); }
                if (ArmorStacksKey(entry.Input)) { Error("bad-sim-distance-default", path + ".input", $"Input {Q(entry.Input)} is a bonus armor count's key, which fights drive"); }
                if (RepairStacksKey(entry.Input)) { Error("bad-sim-distance-default", path + ".input", $"Input {Q(entry.Input)} is a repairing count's key, which fights drive"); }
                if (SwapStacksKey(entry.Input)) { Error("bad-sim-distance-default", path + ".input", $"Input {Q(entry.Input)} is a swap count's key, which fights drive"); }
                if (ClockKey(entry.Input)) { Error("bad-sim-distance-default", path + ".input", $"Input {Q(entry.Input)} is a skill clock's key, which fights drive"); }
                if (!seen.Add(entry.Input)) { Error("bad-sim-distance-default", path + ".input", $"Input {Q(entry.Input)} has two distance defaults"); }
                var bands = entry.Bands;
                if (bands.IsDefaultOrEmpty) { Error("bad-sim-distance-default", path + ".bands", "Distance defaults need at least one band"); continue; }
                var previous = 0d;
                for (var b = 0; b < bands.Length; b++)
                {
                    var band = bands[b];
                    var bandPath = $"{path}.bands[{b}]";
                    // Every band but the last ends at a distance beyond the last valid one; the last covers what remains.
                    var last = b == bands.Length - 1;
                    if (last ? band.UpTo is not null : band.UpTo is not { } upTo || !double.IsFinite(upTo) || upTo <= previous || upTo > 1000)
                    { Error("bad-sim-distance-default", bandPath + ".upTo", "Each band but the last needs an upTo above the previous one, up to 1000 m; the last has none"); }
                    else if (!last) { previous = band.UpTo!.Value; }
                    if (!input.Accepts(band.Value))
                    { Error("bad-sim-distance-default", bandPath + ".value", $"A band's value must be a legal value of {Q(entry.Input)}: within its range and on its step"); }
                }
            }
        }

        // The inputs that may take a default in fights with enemy fire: the target, by the owner's decision (2026-11-14). Others would need
        // the Desktop's form checks and grouped cards to follow it too.
        private const string IncomingDefaultInput = "enemy_target";

        // An input's default in fights with enemy fire: the target, once, that no trigger drives and no distance default sets, at one of its
        // listed profiles.
        private void IncomingDefaults()
        {
            var entries = pack.Simulation.IncomingDefaults;
            if (entries.IsDefaultOrEmpty) { return; }
            var inputs = new Dictionary<string, NumericContextInputDefinition>(StringComparer.Ordinal);
            foreach (var input in pack.NumericContextInputs) { inputs.TryAdd(input.ID, input); }
            var driven = pack.Simulation.Triggers.SelectMany(rule => rule.DrivenKeys).ToHashSet(StringComparer.Ordinal);
            var byDistance = pack.Simulation.DistanceDefaults.Select(entry => entry.Input).ToHashSet(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                var path = $"simulation.incomingDefaults[{i}]";
                if (!inputs.TryGetValue(entry.Input, out var input)) { Error("bad-sim-incoming-default", path + ".input", $"Unknown numeric input {Q(entry.Input)}"); continue; }
                if (entry.Input != IncomingDefaultInput) { Error("bad-sim-incoming-default", path + ".input", $"Only {Q(IncomingDefaultInput)} takes a default in fights with enemy fire"); }
                if (driven.Contains(entry.Input)) { Error("bad-sim-incoming-default", path + ".input", $"Input {Q(entry.Input)} is a trigger's key, which fights drive"); }
                if (byDistance.Contains(entry.Input)) { Error("bad-sim-incoming-default", path + ".input", $"Input {Q(entry.Input)} already has a default by distance"); }
                if (!seen.Add(entry.Input)) { Error("bad-sim-incoming-default", path + ".input", $"Input {Q(entry.Input)} has two defaults for enemy fire"); }
                if (!input.Accepts(entry.Value) || entry.Value < 1 || !input.Options.IsDefaultOrEmpty && !input.Options.Any(option => option.Value == entry.Value))
                { Error("bad-sim-incoming-default", path + ".value", $"The value must be one of {Q(entry.Input)}'s profiles: within its range, on its step and listed"); }
            }
        }

        // A shared timer or a stack refresh reads every live stack on its key as its own, so no other stacks rule may write that key.
        // Within a talent, stacks rules on one key (Chemical Agent's two parts) must shape the stacks alike; Perfect versions of a
        // talent may differ from it, since a build carries one or the other.
        private void SharedStackTimers()
        {
            var triggers = pack.Simulation.Triggers;
            var firsts = new Dictionary<(string Talent, string Key), SimTriggerDefinition>();
            for (var i = 0; i < triggers.Length; i++)
            {
                var rule = triggers[i];
                if (rule.Kind != "stacks") { continue; }
                if (!firsts.TryAdd((rule.Talent, rule.Key), rule) && !firsts[(rule.Talent, rule.Key)].SharesStacksWith(rule))
                { Error("bad-sim-trigger", $"simulation.triggers[{i}]", $"Talent {Q(rule.Talent)} has stacks rules on {Q(rule.Key)}. {SimTriggerDefinition.SharedStacksRule}"); }
            }
            var stackRules = triggers.Where(rule => rule.Kind == "stacks").GroupBy(rule => rule.Key, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Select(rule => rule.Talent).Distinct(StringComparer.Ordinal).Count(), StringComparer.Ordinal);
            for (var i = 0; i < triggers.Length; i++)
            {
                var rule = triggers[i];
                if (rule.Kind == "stacks" && (rule.FromFirstGain || rule.RefreshOn.Length > 0) && stackRules.GetValueOrDefault(rule.Key) > 1)
                { Error("bad-sim-trigger", $"simulation.triggers[{i}]", $"Key {Q(rule.Key)} has another talent's stacks rule, which fromFirstGain and refreshOn would read as their own"); }
            }
        }

        // A rule gated on a status on the player that no enemyStatuses or selfStatuses row puts on can never open: worth a warning, not a refusal.
        private void PlayerStatusGates()
        {
            var applied = pack.Simulation.EnemyStatuses.Select(entry => entry.Status).Concat(pack.Simulation.SelfStatuses.Select(row => row.Status)).ToHashSet(StringComparer.Ordinal);
            var triggers = pack.Simulation.Triggers;
            for (var i = 0; i < triggers.Length; i++)
            {
                var gate = triggers[i].WhilePlayerStatus;
                var except = triggers[i].AnyStatusExcept;
                if (gate.Length > 0 && (gate == "any" ? applied.All(status => except.Contains(status)) : !applied.Contains(gate)))
                { Warning("sim-player-status-unapplied", $"simulation.triggers[{i}].whilePlayerStatus", $"No enemyStatuses or selfStatuses row puts {(gate == "any" ? except.IsDefaultOrEmpty ? "any status" : "any status it counts" : Q(gate))} on the player, so the rule never gains"); }
            }
        }

        // The longest a status from one enemy hit lasts on the player.
        private const double MaximumEnemyStatusDuration = 60;

        // Statuses enemies' hits put on the player (ADR 0018): one row per listed target profile and status, a duration, and optionally a
        // tick stat with its period, resistance stats and a floor on the shortened duration.
        private void EnemyStatuses()
        {
            var entries = pack.Simulation.EnemyStatuses;
            if (entries.IsDefaultOrEmpty) { return; }
            var target = pack.NumericContextInputs.FirstOrDefault(input => input.ID == IncomingDefaultInput);
            var stats = pack.Stats.Select(stat => stat.ID).ToHashSet(StringComparer.Ordinal);
            var seen = new HashSet<(int, string)>();
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                var path = $"simulation.enemyStatuses[{i}]";
                if (target is null || !target.Accepts(entry.Target) || entry.Target < 1 || !target.Options.IsDefaultOrEmpty && !target.Options.Any(option => option.Value == entry.Target))
                { Error("bad-sim-enemy-status", path + ".target", $"The target must be one of {Q(IncomingDefaultInput)}'s profiles: within its range, on its step and listed"); }
                if (!Statuses.Contains(entry.Status)) { Error("bad-sim-enemy-status", path + ".status", $"Unknown status {Q(entry.Status)}"); }
                else if (!seen.Add((entry.Target, entry.Status))) { Error("bad-sim-enemy-status", path, $"Target {entry.Target} puts {Q(entry.Status)} on the player twice"); }
                if (!double.IsFinite(entry.Duration) || entry.Duration is <= 0 or > MaximumEnemyStatusDuration)
                { Error("bad-sim-enemy-status", path + ".duration", $"The duration must be above 0 up to {MaximumEnemyStatusDuration:G} seconds"); }
                if (entry.Tick.Length > 0)
                {
                    if (!DamagingStatuses.Contains(entry.Status)) { Error("bad-sim-enemy-status", path + ".tick", $"Status {Q(entry.Status)} deals no damage over time"); }
                    if (!stats.Contains(entry.Tick)) { Error("bad-sim-enemy-status", path + ".tick", $"Unknown stat {Q(entry.Tick)}"); }
                    if (!double.IsFinite(entry.Period) || entry.Period < MinimumTickPeriod || entry.Period > MaximumTickPeriod)
                    { Error("bad-sim-enemy-status", path + ".period", $"A tick needs a period from {MinimumTickPeriod:G} up to {MaximumTickPeriod:G} seconds"); }
                }
                else if (entry.Period != 0 || entry.TickOnApply) { Error("bad-sim-enemy-status", path + ".tick", "period and tickOnApply need a tick"); }
                var resistances = new HashSet<string>(StringComparer.Ordinal);
                foreach (var resistance in entry.Resistances)
                {
                    if (!stats.Contains(resistance)) { Error("bad-sim-enemy-status", path + ".resistances", $"Unknown stat {Q(resistance)}"); }
                    else if (!resistances.Add(resistance)) { Error("bad-sim-enemy-status", path + ".resistances", $"Stat {Q(resistance)} is listed twice"); }
                }
                if (!double.IsFinite(entry.MinDuration) || entry.MinDuration < 0 || entry.MinDuration > entry.Duration || entry.MinDuration > 0 && entry.Resistances.IsDefaultOrEmpty)
                { Error("bad-sim-enemy-status", path + ".minDuration", "minDuration needs resistances to shorten the duration, and is from 0 up to the duration"); }
            }
        }

        private static readonly HashSet<string> DamagingStatuses = [.. GamePack.DamagingStatuses];
        private const double MinimumTickPeriod = 0.01;
        // Plague of the Outcasts runs 50; the cap keeps a fight's tick queue bounded.
        private const int MaximumTalentDamageStacks = 100;
        // The events a blast centres on an enemy for (ADR 0013): its hit or its death.
        private static readonly HashSet<string> BlastEvents = new(StringComparer.Ordinal)
        { "hit", "hit_pellet", "crit", "crit_pellet", "headshot", "body_hit", "torso_hit", "arm_hit", "leg_hit", "unarmored_hit", "kill", "crit_kill", "headshot_kill", "skill_hit", "skill_kill" };
        private const double MaximumTickPeriod = 60;

        // A grant on firing (Ablative Nano-Plating's temporary armor) uses clearGrant's kinds and limits.
        private static string? GrantError(SimTriggerDefinition r)
        {
            // ADR 0065: Boomerang's returned round is one round, on a buff heard at the shot's own hit or crit.
            if (r.Grant == "magazine_round" && !(r.Kind == "buff" && r.On is "hit" or "crit" && r.Also.IsDefaultOrEmpty && r.GrantAmount == 1 && r.GrantAmountStat.Length == 0 &&
                r.GrantDuration == 0 && r.GrantInstances.Length == 0))
            { return "magazine_round is one round on a buff on hit or crit, with no also: grantAmount 1, no grantAmountStat, duration or grantInstances"; }
            // ADR 0069: Incessant Chatter's half magazine, on a buff heard at the shot's own kill.
            if (!r.MagazineShareFits)
            { return "magazine_share is a share of the magazine on a buff on kill, headshot_kill or crit_kill, with no also: grantAmount above 0 up to 1, no grantAmountStat, duration or grantInstances"; }
            // A stat's value stands in for the amount; it's checked against the grant's limits as the fight starts.
            if (r.GrantAmountStat.Length > 0)
            {
                if (r.Grant is "" or "armor_kit_refund" || r.GrantAmount != 0)
                { return "grantAmountStat takes the place of grantAmount, on any grant but armor_kit_refund"; }
                // Its value is checked against the grant's limits as the fight starts, so the rest is checked at the largest amount.
                r = r with { GrantAmount = SimTriggerDefinition.MaximumGrantAmount(r.Grant), GrantAmountStat = "" };
            }
            // Skilled holds its reset while no cooldown runs; the source's delay is 1 s.
            if (r.GrantHoldDelay != 0 && !(r.Grant is "skill_cooldown" or "skill_cooldown_seconds" && double.IsFinite(r.GrantHoldDelay) && r.GrantHoldDelay is > 0 and <= SimTriggerDefinition.MaximumGrantHoldDelay))
            { return "grantHoldDelay needs a skill_cooldown or skill_cooldown_seconds grant and a delay above 0 up to 60"; }
            if (r.Grant.Length == 0)
            { return r.GrantAmount != 0 || r.GrantDuration != 0 || r.GrantInstances.Length > 0 ? "grantAmount, grantDuration and grantInstances need a grant" : null; }
            if (r.Kind is not ("buff" or "ready") || !double.IsFinite(r.GrantAmount) || r.GrantAmount <= 0 || r.GrantAmount > SimTriggerDefinition.MaximumGrantAmount(r.Grant) ||
                !double.IsFinite(r.GrantDuration) || r.GrantDuration < 0 || r.GrantDuration > 600)
            { return "grant needs a buff or ready rule, an amount above 0 up to 1 (seconds up to 600 for skill_cooldown_seconds) and a duration up to 600"; }
            return r.Grant switch
            {
                "temporary_armor" => r.GrantDuration > 0 && r.GrantInstances.Length == 0 ? null : "temporary_armor needs a duration and no grantInstances",
                "shield_repair" or "missing_armor_repair" or "skill_cooldown" or "skill_cooldown_seconds" => r.GrantDuration == 0 && r.GrantInstances.Length == 0 ? null : $"{r.Grant} is instant: no duration or grantInstances",
                // The kit just spent comes back, so the use that fired it costs none (Efficient). Only a kit's own event has one.
                "armor_kit_refund" => r.On == "armor_kit" && r.GrantAmount == 1 && r.GrantDuration == 0 && r.GrantInstances.Length == 0 ? null
                    : "armor_kit_refund is one kit at once on armor_kit: grantAmount 1, no duration or grantInstances",
                // Spread over time, each firing is its own repair (the only stacking the source shows, R41); instant takes none.
                "armor_repair" => (r.GrantDuration > 0) == (r.GrantInstances == "independent") && r.GrantInstances is "" or "independent" ? null
                    : "armor_repair over a duration needs grantInstances \"independent\"; an instant one takes none",
                "magazine_round" or "magazine_share" => null,
                _ => "grant must be temporary_armor, shield_repair, armor_repair, missing_armor_repair, skill_cooldown, skill_cooldown_seconds, armor_kit_refund, magazine_round or magazine_share"
            };
        }

        // One primary message per rule, checked in a fixed order.
        private string? TriggerError(SimTriggerDefinition r, HashSet<string> owners)
        {
            var number = numericInputs.Contains(r.Key);
            if (!owners.Contains(r.Talent)) { return $"Unknown talent or specialization node {Q(r.Talent)}"; }
            if (!TriggerKinds.Contains(r.Kind)) { return $"Unknown trigger kind {Q(r.Kind)}"; }
            if (!PackIds.IsSlug(r.Key)) { return $"Trigger key {Q(r.Key)} must be lower_snake_case starting with a letter"; }
            // Hollow-Point's rounds (ADR 0043): a gain on an event, with its gates and cooldown, into a selector key.
            if (r.Kind == "rounds")
            {
                return !r.RoundsFits || !Events.Contains(r.On) || !(selectors.TryGetValue(r.Key, out var key) && key.Values is ["true"]) || !double.IsFinite(r.Every) || r.Every < 0 || !double.IsFinite(r.Chance) || r.Chance is <= 0 or > 1 ||
                    r.WhileKey == r.Key || r.WhileKey.Length > 0 && r.OneOf.Contains(r.WhileKey) || r.Count == 1 || r.WhileStatus.Length > 0 && r.WhileStatus != "any" && !GamePack.FightStatuses.Contains(r.WhileStatus) ||
                    !r.AnyStatusExceptFits(GamePack.FightStatuses.Contains, GamePack.FightStatuses.Length)
                    ? "A rounds rule needs a simulator event and a selector key, and takes only whileKey (not its own key), whileOff, whileStatus, anyStatusExcept, every, count, chance, maxMagazines (1 to 100), atReloadEnd and lessRounds (0 to 100), or grantRounds (1 to 100) with toSlot, and oneOf (up to 10 other keys)"
                    : null;
            }
            if (!(double.IsFinite(r.Duration) && double.IsFinite(r.Every) && double.IsFinite(r.Within) && double.IsFinite(r.Beyond) && double.IsFinite(r.Decay) && double.IsFinite(r.CancelFor)))
            { return "Trigger numbers must be finite"; }
            if (r.CancelOn.Length > 0 && (r.Kind != "buff" || !Events.Contains(r.CancelOn)) || r.CancelFor != 0 && r.CancelOn.Length == 0 || r.CancelFor < 0)
            { return "cancelOn needs a simulator event on a buff rule, and cancelFor a cancelOn and a non-negative time"; }
            if (r.Bank.Length > 0 && (r.Pool.Length == 0 || !numericInputs.Contains(r.Bank) || r.Bank == r.Key))
            { return "bank needs a pooled stacks rule and a numeric input key of its own"; }
            if (r.ClearGrant.Length > 0 || r.ClearAmount != 0 || r.ClearDuration != 0)
            {
                var armor = r.ClearGrant == "temporary_armor";
                // A counted reset only restarts the count, so a counted rule needs consumeOn to clear stacks.
                if (!(armor || r.ClearGrant == "shield_repair") || r.Kind != "stacks" || (r.ResetOn.Length == 0 || r.Count > 0) && r.ConsumeOn.Length == 0 ||
                    !(double.IsFinite(r.ClearAmount) && r.ClearAmount > 0 && r.ClearAmount <= 1) ||
                    !double.IsFinite(r.ClearDuration) || (armor ? !(r.ClearDuration > 0 && r.ClearDuration <= 600) : r.ClearDuration != 0))
                { return "clearGrant needs a stacks rule that resets or consumes, temporary_armor or shield_repair, a share per stack above 0 up to 1, and for temporary_armor a duration up to 600"; }
            }
            if (r.Within < 0) { return "within can't be negative"; }
            if (r.Within > 0 && r.Kind is not ("buff" or "stacks" or "distance" or "count" or "status")) { return "Only buff, stacks, distance, count and status rules take within"; }
            if (r.Kind == "status" && r.Within > 0 && r.On.Length == 0) { return "A status rule's within needs an event"; }
            // ADR 0059: an event's enemy farther than a range (Precision Strike's kills beyond 20 m).
            if (r.Beyond != 0 && (r.Beyond < 0 || r.Beyond > SimBlastDefinition.MaximumWithin || r.Kind is not ("buff" or "stacks") || r.On.Length == 0 || r.Within > 0))
            { return $"beyond needs a buff or stacks rule with an event and no within, above 0 up to {SimBlastDefinition.MaximumWithin:G} metres"; }
            // Ready once the talent's weapon has been put away long enough, spent by drawing it (ADR 0019).
            // It never fires, so it takes nothing that acts on firing, and nothing but its weapon's time away moves it.
            if (r.PrimeHolstered != 0 && (r.Kind != "ready" || r.On.Length > 0 || r.Also.Length > 0 || r.Every != 0 || r.ResetOn.Length > 0 || r.AlsoResetOn.Length > 0 ||
                r.ConsumeOn.Length > 0 || r.CancelOn.Length > 0 || r.Grant.Length > 0 || r.Refill || r.Count != 0 || r.ActiveAfter != 0 || r.Chance < 1 ||
                r.WhileKey.Length > 0 || r.WhileArmorBelow > 0 || r.HasStatGate || !r.WeaponTags.IsDefaultOrEmpty || r.ForceHeadshot ||
                !double.IsFinite(r.PrimeHolstered) || r.PrimeHolstered is <= 0 or > SimTriggerDefinition.MaximumPrimeHolstered))
            { return $"primeHolstered needs a ready rule without an event, every, reset, consume, cancel, grant, refill, count, gate, chance, activeAfter or weapon tags, and seconds above 0 up to {SimTriggerDefinition.MaximumPrimeHolstered:G}"; }
            // One timer for every stack, from the gain that takes the count from 0 (Cover Shooter, R112).
            if (r.FromFirstGain && (r.Kind != "stacks" || r.Duration <= 0 || r.Refresh || r.Decay > 0 || r.Pool.Length > 0 || r.GainWhileHolstered > 0))
            { return "fromFirstGain needs a stacks rule with a duration, no refresh, decay, pool or gainWhileHolstered"; }
            // A refresh passes none of a gain's gates, so a gated rule can't take one. On stacks it restarts live stacks' timers (Cover
            // Shooter's kills in cover), so it needs a duration of its own and no pool.
            if (r.RefreshOn.Length > 0 && (r.Kind is not ("buff" or "stacks") ||
                r.Kind == "stacks" && (r.Duration <= 0 || r.Pool.Length > 0 || r.GainWhileHolstered > 0 || r.Decay > 0 || r.ResetOn == "target_death" || r.ConsumeOn == "target_death") ||
                r.On.Length == 0 || !Events.Contains(r.RefreshOn) ||
                r.RefreshOn == r.On || r.Also.Any(gain => gain.On == r.RefreshOn) || r.RefreshOn == r.ResetOn || r.RefreshOn == r.AlsoResetOn ||
                r.RefreshOn == r.ConsumeOn || r.RefreshOn == r.CancelOn || r.Duration <= 0 && r.DurationStat.Length == 0 || r.CooldownFromEnd ||
                r.WhileStatus.Length > 0 || r.WhilePlayerStatus.Length > 0 || r.WhileKey.Length > 0 || r.WhileArmorBelow > 0 || r.HasStatGate || r.Chance < 1 || r.Count > 0))
            { return "refreshOn needs a timed buff, or stacks with a duration and no pool, gainWhileHolstered, decay or stacks on each enemy, with an event, no cooldownFromEnd and no gate, chance or count, and a simulator event none of its other fields name"; }
            if (r.AlsoResetOn.Length > 0 && (r.Kind is not ("buff" or "stacks") || r.ResetOn.Length == 0 || r.AlsoResetOn == r.ResetOn || !Events.Contains(r.AlsoResetOn)))
            { return "alsoResetOn needs a buff or stacks rule with a resetOn, and another simulator event"; }
            if (r.Count != 0 && r.Kind is not ("buff" or "stacks" or "status") || r.Refill && r.Kind is not ("buff" or "stacks"))
            { return "Only buff, stacks and status rules take count, and only buff and stacks rules refill"; }
            if ((r.DifferentTypes || r.EveryPerType) && (r.Kind is not ("buff" or "stacks") || r.On.Length == 0 || r.WeaponTypes.IsDefaultOrEmpty))
            { return "differentTypes and everyPerType need a buff or stacks rule with an event and weaponTypes"; }
            if (r.EveryPerType && (r.Every <= 0 || r.EveryGroup.Length > 0 || r.CooldownFromEnd))
            { return "everyPerType needs an every, without everyGroup or cooldownFromEnd"; }
            // Unwavering's lockout (ADR 0019): on a timed buff with a lockout, nothing else that moves or spends it.
            if (!r.LockoutFieldsFit)
            {
                return "lockoutAlways and gainAtLockoutEnd need a buff with a duration, cancelOn and cancelFor, and no consume, reset, count, every or " +
                    "cooldownFromEnd; gainAtLockoutEnd also takes no gate (whileKey, whileStatus, whilePlayerStatus, whileArmorBelow, whileStatAtLeast), " +
                    "chance, grant, refill or activeAfter";
            }
            if (r.AssumeWithoutDistance && !(r.Kind == "distance" && (r.Within > 0 || !r.Phases.IsDefaultOrEmpty) || r.Kind is "buff" or "stacks" && r.On.Length > 0 && (r.Within > 0 || r.Beyond > 0)))
            { return "assumeWithoutDistance goes on a distance rule with phases (bands) or within, or a buff or stacks rule with an event and within or beyond"; }
            if (r.ShareCopies && (r.Kind is not ("buff" or "stacks") || r.On.Length == 0 || r.GainWhileHolstered > 0))
            { return "shareCopies needs a buff or stacks rule with an event, and no gainWhileHolstered"; }
            if (r.RefillBoth && !r.Refill) { return "A refill of both weapons needs refill on, as refill: \"both\" sets it"; }
            if (r.Count < 0 || r.Count == 1) { return "A count needs two or more events"; }
            if (!double.IsFinite(r.CountWindow) || r.CountWindow < 0 || r.CountWindow > 0 && (r.Count == 0 || r.Kind is not ("buff" or "stacks")))
            { return "countWindow needs a counted buff or stacks rule and a time above 0"; }
            if (r.CountLoss is { } loss && (!loss.Fits || r.Count == 0 || r.CountWindow > 0 || r.Kind is not ("buff" or "stacks")))
            { return "countLoss needs a counted buff or stacks rule without a countWindow, an amount from 1, an every of 0.1 to 600 s, a withTwo up to the amount with two skills or more, a pause up to 600 s with a skill, and skills only for those"; }
            // A counted status rule's also adds more events to its one count (Ignited: weapon and skill kills toward the fourth, R85).
            var statusAlso = r.Kind == "status" && r.Also.Length > 0;
            if (statusAlso && !(SimTriggerDefinition.StatusAlsoAllowed(r) && r.Also.All(gain => Events.Contains(gain.On))))
            { return "A status rule's also needs a count on an event other than second, no applyOnHit, and other distinct simulator events, not second, target_death or status_applied, each adding one"; }
            if ((r.Gain != 0 || r.Also.Length > 0 && !statusAlso || r.Decay != 0) && r.Kind != "stacks") { return "Only stacks rules take gain, also or decay; a counted status rule takes also"; }
            if (r.Gain < 0 || r.Decay < 0) { return "gain and decay can't be negative"; }
            if (r.Decay > 0 && (!r.Refresh || r.Duration <= 0)) { return "Decaying stacks need refresh and a duration"; }
            if (!statusAlso && r.Also.Any(gain => gain.On.Length == 0 || !Events.Contains(gain.On) || gain.Gain <= 0 || gain.Count < 0 || gain.Count == 1))
            { return "also needs simulator events with positive gains, and counts of two or more"; }
            if ((r.Pool.Length > 0) != (r.PoolMax > 0) || r.Pool.Length > 0 && r.Kind != "stacks") { return "A pool needs a name and a cap on stacks rules"; }
            if (r.Kind == "distance")
            {
                return number && r.Phases.Length == 0 && r.Within == 0 || !number && r.Within > 0 && r.Phases.Length == 0 || !number && r.Within == 0 && r.Phases.Length >= 2
                    ? null : "A distance rule takes a numeric input, a condition with within, or two or more phases on a condition";
            }
            if (r.Kind == "count")
            {
                var plain = WithoutLists(r) with { Talent = "", Key = "", Kind = "", On = "", Within = 0, Max = 0, AtLeast = 0, Status = "" };
                if (plain != new SimTriggerDefinition() || !ListsEmpty(r) || !Events.Contains(r.On) || r.On == "target_death")
                { return "A count rule takes an event other than target_death, within, status, and max or atLeast only"; }
                if (r.Status.Length > 0 && (!Statuses.Contains(r.Status) || r.On.Length == 0)) { return "A count of a status needs a known status and an event to read it on"; }
                // Field by field, for the same reason: talents that can't be worn together may share a count, as a talent and its Perfect version do.
                // A count of a status may sit on a reading of the same status by a talent with this count, which runs with one enemy at a time.
                bool Counts(string talent) => talent == r.Talent || pack.Simulation.Triggers.Any(rule => rule.Kind == "count" && rule.Key == r.Key && rule.Talent == talent);
                if (pack.Simulation.Triggers.Any(other => other.Key == r.Key && !ReferenceEquals(other, r) &&
                    !(other.Kind == "status" && other.On.Length == 0 && other.FromSkill.Length == 0 && other.Status == r.Status && Counts(other.Talent)) &&
                    (other.Talent == r.Talent || !(other.Kind == r.Kind && other.On == r.On && other.Within == r.Within && other.Max == r.Max && other.AtLeast == r.AtLeast && other.Status == r.Status))))
                { return "A count's key takes no other rule, but the same rule for another talent, or those talents' reading of the same status"; }
                if (number)
                {
                    if (r.Max < 1 || r.AtLeast != 0) { return "A count on a numeric input needs a max of 1 or more, and no atLeast"; }
                    var input = pack.NumericContextInputs.First(input => input.ID == r.Key);
                    var whole = input.Step <= 0 || Math.Abs(1 / input.Step - Math.Round(1 / input.Step)) <= 1e-8;
                    return input.Min == 0 && input.Max >= r.Max && whole ? null : "A count's input needs a min of 0, whole steps and room for its max";
                }
                if (r.AtLeast < 1 || r.Max != 0) { return "A count on a condition needs atLeast of 1 or more, and no max"; }
                return selectors.TryGetValue(r.Key, out var condition) && !(condition.Values.Length == 1 && condition.Values[0] == "true")
                    ? "A count's condition needs a selector with only the value true" : null;
            }
            if (r.WhileStatus.Length > 0 && (!(Statuses.Contains(r.WhileStatus) || r.WhileStatus == "any") || r.Kind is not ("buff" or "stacks")))
            { return "whileStatus needs a known status on a buff or stacks rule"; }
            // A status on the player (ADR 0018) gates a gain as a status on the target does; one rule reads one of the two.
            if (r.WhilePlayerStatus.Length > 0 && (!(Statuses.Contains(r.WhilePlayerStatus) || r.WhilePlayerStatus == "any") || r.Kind is not ("buff" or "stacks") ||
                r.On.Length == 0 || r.WhileStatus.Length > 0 || r.GainWhileHolstered > 0))
            { return "whilePlayerStatus needs a known status or any, on a buff or stacks rule with an event, no whileStatus and no gainWhileHolstered"; }
            if (!r.AnyStatusExceptFits(Statuses.Contains, Statuses.Count))
            { return "anyStatusExcept needs whileStatus or whilePlayerStatus any, and distinct known statuses that leave at least one"; }
            if (r.ApplyOnHit && (r.Kind != "status" || r.On is not ("hit" or "hit_pellet" or "crit" or "crit_pellet" or "headshot" or "body_hit" or "torso_hit" or "arm_hit" or "leg_hit" or "unarmored_hit")))
            { return "applyOnHit needs a status rule on hit, hit_pellet, crit, crit_pellet, headshot, body_hit, torso_hit, arm_hit, leg_hit or unarmored_hit"; }
            // Only a skill's own burn or bleed is held as the skill's (R61); its fight row must apply this status.
            if (r.FromSkill.Length > 0 && (r.Kind != "status" || r.On.Length > 0 || r.Status is not ("burning" or "bleeding") ||
                !pack.Simulation.Skills.Any(skill => skill.Skill == r.FromSkill && skill.Status == r.Status)))
            { return "fromSkill needs a status observer (no event) on burning or bleeding, and a skill whose fight row applies that status"; }
            if (r.Kind == "status")
            {
                if (!(Statuses.Contains(r.Status) || r.Status == "any")) { return $"Unknown status {Q(r.Status)}"; }
                if (r.On.Length > 0 && (!Events.Contains(r.On) || r.Status == "any" || r.Duration <= 0)) { return "A status rule that applies its status needs an event, a named status and a duration"; }
                if (r.Every < 0) { return "The trigger interval can't be negative"; }
                return r.On.Length == 0 && (r.Count != 0 || r.Duration != 0 || r.Every != 0) ? "Only a status rule with an event takes a count, a duration or an interval" : null;
            }
            if (r.Status.Length > 0) { return "Only status rules take a status"; }
            if (r.Kind == "pellets") { return number != (r.AtLeast == 0) || r.AtLeast < 0 ? "A pellets rule takes a numeric input, or a condition key with atLeast" : null; }
            if (r.AtLeast != 0) { return "Only pellets rules take atLeast"; }
            if (r.Kind == "cycle") { return r.Phases.Length < 2 ? "A cycle rule needs two or more phases" : null; }
            if (r.Kind == "target") { return !number ? "A target rule needs a numeric input" : null; }
            if (r.Kind == "bonus_armor")
            {
                return !number || pack.NumericContextInputs.First(input => input.ID == r.Key).Min != 0 ||
                    WithoutLists(r) with { Talent = "", Key = "", Kind = "" } != new SimTriggerDefinition() || !ListsEmpty(r)
                    ? "A bonus armor rule needs a numeric input with a min of 0, and takes no field but its talent and key" : null;
            }
            if (r.Kind == "magazine")
            {
                if (r.Percent && number && r.Phases.Length == 0) { return null; }
                return r.Percent || r.Phases.Length < 2 || number ? "A magazine rule needs two or more phases on a condition key, or percent on a numeric input" : null;
            }
            // A holstered-gain stacks rule (Quick Draw) may gain on time alone, with no event; one held per enemy, by blasts' marks alone
            // (Unnerve, ADR 0013); a primed ready rule by its weapon's time away (ADR 0019).
            if (r.On.Length == 0 && !(r.Kind == "ready" && r.PrimeHolstered > 0) && !(r.Kind == "stacks" && (r.GainWhileHolstered > 0 || (r.ResetOn == "target_death" || r.ConsumeOn == "target_death") &&
                pack.Simulation.Blasts.Any(blast => blast.Talent == r.Talent && blast.Mark == r.Key))) || !Events.Contains(r.On) || !Events.Contains(r.ResetOn) || !Events.Contains(r.ConsumeOn))
            { return "Trigger events must be simulator events"; }
            // A durationStat stands in for the duration (Clutch's post-kill window); its own field check follows.
            var timed = r.Duration > 0 || r.DurationStat.Length > 0 || r.DurationFromStatus;
            // A primed rule's readiness comes from its weapon's time away, so it takes no duration.
            if (r.PrimeHolstered > 0 && (timed || number)) { return "A primed ready rule takes no duration and needs a condition key"; }
            if (r.Kind is "ready" or "lockout" && r.PrimeHolstered == 0 && (!timed || r.Duration < 0 || number)) { return "A ready or lockout rule needs a positive duration and a condition key"; }
            // A skill_out buff (ADR 0032) lasts as long as its skill's use, so it alone takes no duration.
            if (r.Kind == "buff" && (r.Duration < 0 || !timed && r.ConsumeOn.Length == 0 && r.On != "skill_out" || number || r.Max != 0)) { return "A buff needs a positive duration, or a consumeOn event, and a condition key"; }
            // Only spending ends such a buff, so one moment starts its cooldown, and it belongs to the player, not to one enemy.
            if (r.CooldownFromEnd && (r.Kind != "buff" || r.Every <= 0 || r.ConsumeOn.Length == 0 || r.ConsumeOn == "target_death" || r.Duration != 0 || r.DurationStat.Length > 0 ||
                r.ResetOn.Length > 0 || r.AlsoResetOn.Length > 0 || r.CancelOn.Length > 0))
            { return "cooldownFromEnd needs a buff with every and consumeOn, and no duration, resetOn, cancelOn or target_death"; }
            if (r.Purge && r.Kind != "stacks") { return "Only stacks rules purge"; }
            if (r.Kind == "stacks" && (r.Max < 1 || !number || r.Duration < 0)) { return "Stacks need a numeric input key and a positive cap"; }
            return r.Every < 0 ? "The trigger interval can't be negative" : null;
        }

        // Damage over a window comes round by a cooldown, or by its own end; a hit once per use has only a cooldown. Anything else reads as
        // no damage or no cycle in a fight.
        // A status with a rate of its own needs no window: without one, it goes on once, as the use deploys.
        private static bool CompleteSkillRule(SimSkillDefinition rule) => rule.Repair.Length > 0 || rule.ChargeFor.Length > 0 ? rule.Window.Length > 0 && rule.Cooldown.Length > 0 :
            rule.StatusRate.Length > 0 && rule.Rate.Length == 0 && rule.Window.Length == 0 ? rule.Cooldown.Length > 0 :
            rule.Rate.Length > 0 || rule.Status.Length > 0
                ? rule.Window.Length > 0 && (rule.Cooldown.Length > 0 || rule.CooldownFromEnd)
                : rule.Impact.Length > 0 && rule.Cooldown.Length > 0 && rule.Window.Length == 0;
    }
}
