# ADR 0058: Protector, Empathic Resolve and Combat Medic in fights

Status: Accepted, 2026-12-06, on R218's readings (ShadeTech, `docs/reviews/R218_SOURCE_REVIEW.md`) and the owner's
calls, and done (R220's rows adopted 2026-12-07). Proposed 2026-12-06 as a plan: with ADRs 0055 to 0057 built, the owner chose the healing-state talents next. Each reads something fights already run (a raised shield, a skill's repair
on the player, the Reviver Hive's revive), but no event marks it yet.

## Context

The talents and what the pack does today:

| Talent | Text | Key | Today |
| --- | --- | --- | --- |
| Protector (Perfect) | When your shield is damaged, you gain +5% (+25%) and all other allies gain +15% (+35%) of your armor as bonus armor for 3 s. Cooldown: 3 s | selector `protector_active` gates +5% (25%) `bonus_armor_percent` | a setting; `allyEffects` give allies `party_bonus_armor` in party results; `complete` on R35 |
| Empathic Resolve (Perfect) | Repairing an ally increases their total weapon and skill damage by 3-15% (3-20%) for 10 s; 1-7% (2.3-16.3%) if self. Effectiveness increased by your skill tier | selector `empathic_resolve_self_repair` gates the self share on `total_weapon_damage` and `total_skill_damage`, by skill tier | a setting; `allyEffects` carry the ally share; `partial` on R35 |
| Combat Medic | +80% revive speed. -50% Weakened debuff timer. +45% hive efficiency. +50% damage resistance to both agents while reviving or being revived, and for 5 s after a hive revive (10 s after a manual one). A successful revive gives +1 Skill Tier for 5 s; at Skill Tier 6, Overcharge for 15 s | selector `combat_medic_reviving` gates +50% `damage_resistance`; `reviver_hive_efficiency` +45% always | the resistance a setting, the hive efficiency in all results; `partial` on R35 and R165 |

No rule in `simulation.json` sets `protector_active`, `empathic_resolve_self_repair` or `combat_medic_reviving`. Fights read the
settings: off by default, and on throughout when set. Combat Medic's revive speed, Weakened timer, skill tier and Overcharge aren't in
the pack.
The pack's coverage already names gaps between the source and the text: Empathic Resolve's buff lasts 20 s in the source, 10 s in
the text (R35); Combat Medic's +1 Skill Tier lasts 30 s in the source, 5 s in the text (R35); and the 5 s of resistance after a hive
revive falls inside the 5 s of immunity fights already give (R165).

What fights have:
- **A shield** (the `includeShield` option): raised for the fight, it takes every landing hit while up, breaks, cools and comes
  back. Rules hear `shield_break`; no event marks a hit on the shield (fights record it as a `ShieldHit` with the damage absorbed).
- **Repairs on the player:**
  - repair skills (ADR 0030): hives, drones, the Repair Trap and the Mender Seeker, each repair recorded as a `SkillRepair`;
  - live repairs (ADR 0031), armor kits (`armor_kit`, `kit_ability` events), and talents' grants (`armor_repair` and the like).
  - Rules hear the kit events, but no event marks a skill's repair landing.
- **The Reviver Hive's revive** (ADR 0037): the hive revives its user once. Down, the player takes a share of each hit on a downed
  pool; back up, they get full health and a share of armor, and 5 s in which nothing hurts them. Nothing marks the revive for rules.
  `reviver_hive_efficiency` already shapes the hive's cooldown, duration and health (R165).
- **State reads:** enemy fire follows the fight's state at each attempt, `damage_resistance` included, so a key on it reaches the hits
  then, a downed player's too. A skill reads its stats as it deploys, or at a live rate's batch (ADR 0012, ADR 0031); `skill_tier` and
  `skill_overcharge` are stats there.
- **Bonus armor follows the state** (ADR 0020): a key turning `bonus_armor_percent` on adds the rise once under enemy fire while it
  holds; a renewal at the same amount refills nothing.
- **Not in fights:** allies, manual revives (of others or by others), and the Weakened debuff.
- **Once a rule drives a key, every driven fight drives it.** Fights without a shield, without repair skills or without a revive would
  hold the key off, not at the setting, unless a step-aside keeps the setting (ADR 0039, ADR 0049). Fights without talent triggers,
  and static and preview results, keep the settings.

## Questions for the source (R218)

0. **A first reading** of the five talents on build 6644249 (Y8S4): listeners, attributes, PvE values and timings, and any PvP values.
1. **Protector:**
   - What counts as the shield damaged: any hit it absorbs, the hit that breaks it, damage from statuses or blasts?
   - The bonus armor: 5% (25%) of max armor, added once at the hit? Does a second hit within the 3 s refresh, top up or do nothing?
     Does the cooldown run from the bonus's start?
   - Does it need the shield raised (a deployable shield, a crusader's)? What happens to the bonus when the shield breaks?
2. **Empathic Resolve:**
   - Which repairs of the player's own count: skills (hives, drones, the trap, seekers, the chem launcher's reinforcer), armor kits,
     talents' repairs?
   - Once a repair, or each tick of one? Does a repair at full armor count?
   - The self share on 6644249, by skill tier (the pack has 1% + 1% a tier, 2.3% + 2.333% for the Perfect): which tier is read, and
     when? The length: R35 read 20 s where the text says 10 s. Does a new repair restart it?
3. **Combat Medic:**
   - Does the Reviver Hive reviving its own user count as "being revived", for the resistance while down and the 5 s after?
   - Does +80% revive speed shorten the hive's revive?
   - The +1 Skill Tier (R35 read 30 s where the text says 5 s) and Overcharge for 15 s: on the hive's revive of the player? Is the
     tier-6 check the tier before the +1? Does the +1 lift a tier-5 player to Overcharge?
   - The resistance after a hive revive: does it run beside the revive's immunity (R165), and from the same moment?
   - The Weakened debuff: what is it, and does a self-revive carry it?
4. **Rows and checks:**
   - Rows you'd propose. The planner's likely shapes, each on an event fights don't send yet:
     - Protector: a buff on a shield-damaged event, 3 s, with its cooldown, on `bonus_armor_percent`.
     - Empathic Resolve: a buff on a skill-repair event, for the source's length.
     - Combat Medic: a key while down with a revive coming and 5 s after the revive, on `damage_resistance`; a buff on a revive event,
       on `skill_tier`; and one at tier 6, 15 s, on `skill_overcharge`.
   - Engine fields they'd need.
   - In-game checks where the source can't say.

## What R218 found

On build 6644249; **(inf)** marks the source's inferences.
- **Protector:**
  - It fires on each damage instance the player takes on a `Shield` body part, of any type and source, above 0. So any hit the shield
    takes counts, the breaking hit too **(inf)**. Blasts and statuses probably don't: the shield isn't flagged for non-projectile
    damage, and a tick has no body part **(inf)**.
  - It adds 5% (25%) of max armor to the bonus armor pool for 3 s. A hit while it runs does nothing: it doesn't refresh, and the next
    hit after the 3 s starts it again. The "cooldown" is the bonus's own 3 s. Any shield counts, and its breaking doesn't end the bonus.
- **Empathic Resolve:**
  - It fires on every heal of the player whose source is the player or something the player owns: hives, drones, the trap, seekers,
    armor kits and talents' repairs **(inf)**.
  - It needs armor below full before the repair.
  - Each heal restarts its 20 s. The pack's 10 s is in no current text.
  - The self share is 1% a skill tier step (2.333% for the Perfect, whose pack base should be 0.02333), up to tier 6.
- **Combat Medic:**
  - The Reviver Hive names its user as the reviver. The talent's "being revived" branch skips a revive by oneself; its "reviving"
    branch would take it, if the engine reports the user as reviving themselves **(inf)**.
  - If that branch fires: +50% damage resistance from the revive's start to 5 s after it, and either +1 skill tier for 30 s (the text
    shows the wrong parameter, 5 s) or, at tier 6, Overcharge for 15 s. The tier is read before the +1, so a tier-5 player goes to 6,
    not to Overcharge.
  - No hive script reads the revive speed. Weakened is the 30 s window of downs in a row, halved **(inf)**.

## Decision

The owner's calls (2026-12-06), on R218:
1. **Protector:** a `noRenew` 3 s buff on `protector_active` at each enemy hit the raised shield takes with damage above 0, the
   breaking hit included; blasts and statuses don't fire it. Its bonus armor follows ADR 0020: each start adds the rise once.
2. **Empathic Resolve:** a 20 s renewing self buff on `empathic_resolve_self_repair`, on each repair the player's own skills, armor
   kits and talents give the player, but only when armor was below full before the repair. Each repair restarts it, a live rate's
   batches included.
3. **Combat Medic,** modelled on the Reviver Hive's self-revive, though that rests on an inference (R218 items 7 and 8):
   - the resistance, `combat_medic_reviving`, held for the whole down (fights have no revive-in-progress window) and to 5 s after the
     revive. The 5 s falls inside the revive's 5 s of immunity, so it matters only where immunity is off;
   - at the revive, +1 `skill_tier` for 30 s while the tier is below 6, or Overcharge (`skill_overcharge`) for 15 s at tier 6, the tier
     read before the +1.

   The revive speed and the Weakened debuff stay out.
4. **Fights follow what they model:** a driven fight with no shield, no repair or no revive holds that talent's key off, with no
   step-aside to keep the setting. Fights without talent triggers, and static and preview results, keep the settings.

## Plan

1. **Readings:** R218 (ShadeTech), answered in `a432d17`.
2. **The owner's calls** (2026-12-06): above. This ADR accepted.
3. **The engine:**
   - 3a. **A `shield_hit` event** for each landing enemy hit the raised shield takes with damage above 0, the breaking hit included.
     Built (PACK_SCHEMA_V2.md): ahead of the hit's `shield_break`; a fight without the shield names the rule's talent.
   - 3b. **Repairs:** a `skill_repair` event as a skill's repair lands on the player, and a gate on armor below full before the
     repair, for it, `armor_kit` and the events talents' repairs send. Built (PACK_SCHEMA_V2.md): `skill_repair` and `talent_repair`
     (rule grants, a headshot cycle's and cover stacks' repairs), and `whileArmorBelow` read before the repair at these and `armor_kit`.
     Regeneration, kill and critical-hit repairs send none.
   - 3c. **The revive:** a `revive` event at the Reviver Hive's revive of its user, a key held from the down to an offset after the
     revive, and a gate on a stat below a value, the complement of `whileStatAtLeast`, read before the event.
     Built (PACK_SCHEMA_V2.md): `revive`, `whileStatBelow`, and a `downed` event, so the window is two rules on one key, a buff on
     `downed` cancelled at `revive` and a 5 s buff on `revive`. The engine is done; the rows follow as R220.
4. **Rows** (R220): the rows, the text and coverage of the five talents and their settings (Empathic Resolve's 20 s and the Perfect's
   self base, Combat Medic's 30 s), and figures. Then their adoption, recorded in the ledger. R220 went as ShadeTech. Answered in ShadeTech:
   `r220.candidate.1`, adopted 2026-12-07. Empathic Resolve is three buff rules on its key, one per event, as `also` is for stacks rules
   only; the resistance's rule on `downed` lasts 45 s, the downed pool's bleed-out; both tier gates read `overcharged_skill_tier`, the
   source's tier with Overcharge. ShadeTech's figures reproduce.

## Consequences

Until the rows are adopted, fights read the three settings as today. Once they are, driven fights set the keys from the shield's hits,
the repairs and the revive. A driven fight without a shield, a repair or a revive holds that key off.
- Protector's bonus armor reaches only fights under enemy fire with the shield option.
- Empathic Resolve needs armor below full, so a fight without enemy fire never starts it.
- Combat Medic's resistance reaches a downed player's hits; the skill tier changes the skills deployed while it holds.
- Allies, manual revives, the revive speed and the Weakened debuff stay outside fights.
