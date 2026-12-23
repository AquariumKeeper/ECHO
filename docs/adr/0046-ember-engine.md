# ADR 0046: Ember Engine in fights

Status: Accepted, 2026-11-27, and done: R192's readings, the owner's calls, the engine's fields (#467, #468, #469) and the rows (`r193.candidate.1`). With Rigger done (ADR 0045), the owner chose Ember Engine next.

## Context

Ember Engine's four pieces (Spontaneous Combustion, `gear_talent_spontaneous_combustion`):

> Every Status Effect you apply has a 40% chance of also applying Burn to the enemy. If the Status Effect initially applied was Burn, the enemy will receive +25% Burn Damage for the
> duration of the Burn

Flashpoint (chest) raises the chance to 60%; White Hot (backpack) lengthens "the Burn Damage debuff" by 50%. Two pieces give 8% skill efficiency, three 30% status effects. In the pack:
- `combustion_burn_chance` (0.4, 0.6 with Flashpoint), `combustion_burn_damage_bonus` (0.25) and `combustion_debuff_duration_bonus` (0.5 with White Hot) are stats nothing in fights reads.
- `combustion_initial_burn_debuff`, the user's setting (true only), makes `combustion_burn_damage_factor` 1.25, which the burn outputs of the Burn Sticky Bomb, Incinerator Turret,
  Firestarter Chem Launcher and Airburst Seeker Mine read (base, Overcharge, ticking and cycle DPS); fights' skill burns read it through `statusRate: assumed_ticking_dps`, so they take
  the user's 1.25. Talents' and weapons' burns (`burn_tick_damage`) never take it.
- No rule applies a burn on a status, and no rule puts the debuff on an enemy.

What the engine has, and lacks:
- **The trigger, `status_applied`:** it fires once per bullet, skill batch, control use or whole second, however many statuses newly went on there (one flag); a refresh doesn't count
  (R59); it doesn't fire on the bullet that kills; it fires for talents', weapons', skills' own and control statuses (a skill's burn counts once, R61/R68), and never for statuses put on
  other enemies (blasts, spreads, pass-ons, traps, areas). "Per application" would need a draw per status newly on, not per event.
- **Applying a burn on it:** a `status` rule on `status_applied` validates, but only arms the next weapon hit (`applyOnHit` needs a hit event; only `second` applies at once). Through arming,
  a burn that newly lands fires `status_applied` again, so a chain exists unless the rule is kept off its own burn. An immediate burn needs `status_applied` as a direct event, or a new
  field.
- **The chance:** status rules take no `chance` (buff, ready and rounds rules do), `StatusTriggerState` has no chance stream (only `TimedBuffState`'s `Roll`), and Flashpoint moves it from
  0.4 to 0.6, so it would be read from `combustion_burn_chance` (a stat-read chance, as `durationStat` and `everyStat` are).
- **The debuff:** a buff with `resetOn: target_death` is already held per enemy (ADR 0011), and its key can be the existing `combustion_initial_burn_debuff`, which gates the factor; status
  ticks are read from the resolved state, so the shot enemy's mark reaches it, and its length could be a `durationStat`. What's missing: (a) `burn_tick_damage` reading the factor (a pack
  term); (b) the order: a burn's tick amount is fixed as it starts (R61), before `status_applied` fires, so a mark put on then misses the burn that triggered it and every burn already
  running; skill burns keep their first rate (the Burn Sticky Bomb's held, the Incinerator Turret's live); (c) "initially applied was Burn": a buff's `whileStatus burning` sees burning on,
  not which status was newly applied, so the triggering status needs a newly-on filter.
- **Other enemies:** statuses put on them fire nothing, so they never roll.

## Questions for the source (R192)

0. **Which rules** in the current build: Spontaneous Combustion's talent rule or script, Flashpoint's and White Hot's.
1. **The trigger:** which applications count (talents' statuses, Ignited and Perfect Ignited on kills, Dragon's Glare's whole seconds, Ardent's hits; weapons'; skills' own; control
   statuses; each pellet's; a refresh of a running status; statuses on enemies other than the one shot), whether a status applied to an already-burning enemy rolls, whether a burn the set
   applies counts again (a chain), whether the chance is drawn per application or per event, and any cooldown.
2. **The burn:** which burn it applies (the default player burn, its damage and duration base, Status Effects scaling of both), whether it refreshes or replaces one running, and how it meets
   a skill's own burn on the same enemy (fights keep one per target: a talent's burn yields to a skill's rate, R63).
3. **The debuff:** what "initially applied was Burn" means (the first status ever on that enemy, the status that triggered this roll, or the burn the set applied); what it raises (all burn
   damage on that enemy, talents' ticks and skills' own rates, or the set's burn only), as which term; whether it reaches a burn already running; for how long (which burn's duration, from
   what base; White Hot's 1.5 on the debuff only); one per enemy or per burn; whether a refreshed burn extends it.
4. **Rows** and which engine fields.

## Readings (R192)

ShadeTech answered R192 (ShadeTech, `R192_SOURCE_REVIEW.md`, from build 6644249, nothing runtime-verified; **inf** marks ShadeTech's inferences):
- **The rules:** the four-piece attaches `talent_gearset_spontaneous_combustion_4pc` (no talent rule; chance 0.4, damage increase 0.25), which runs a script; Flashpoint adds 0.2 to the
  chance (0.6, inf: refs to one attribute sum), White Hot 0.5 to a debuff-duration attribute. Neither has a script.
- **The trigger:** one listener, on the player. It hears each status the player applies to any agent but the player; statuses a skill's agent applies aren't heard (inf). Eight statuses
  roll: Bleed, Blind, Confuse, Disrupt, Ensnare, Poison, Pulsed and Shock. Burn isn't listed, so no burn rolls and the set's burn can't chain. Each report draws afresh; no cooldown, no
  burning check. A second listener rolls for each enemy pulsed. Whether a refresh is reported (R59's question) and whether each pellet's status is a report aren't in the files.
- **The burn:** a Burn on the enemy the status went on, at once, with no damage or duration given, so the default player burn (inf): `burn_tick_damage` every 0.5 s for 7 × (1 + Status
  Effects) s. On an enemy already burning it does nothing (inf, R61): single-instance, no refresh.
- **The debuff:** it starts when the reported status is itself a Burn the player applied, never the set's own: a successful roll sets a flag, cleared 0.5 s after the last listed status's
  report (each listed report restarts the 0.5 s), and while it's set no burn starts the debuff, on any enemy. It runs on the enemy: a multiplicative `Taken` BURN modifier of 1.25 with
  every source filter `Any`, so all burn damage that enemy takes, running burns and skills' included, read at damage time (inf), as its own factor. Its damage-modifier type is
  `NORMAL_DAMAGE`; whether burn ticks fall under it isn't in the data (inf: the BURN filter says they're meant to). It lasts the triggering burn's reported duration × (1 + White Hot's 0.5);
  a burn applied with no duration may report 0 (inf). It takes the class defaults, single-instance with no refresh, so one per enemy, not extended (inf, the clash reading of R190), ending
  on its own timer.

## Decisions

The owner's calls (2026-11-27):
1. **The player's statuses roll:** talents' and weapons' statuses, one draw per listed status newly on (bleeding, blinded, disoriented, ensnared, shocked; poisoned and disrupted where a
   talent applies them; the pack has no pulsed status). Skills' own statuses, control statuses included (ADR 0017), don't roll. Burns never roll.
2. **The burn goes on at once,** on the enemy the status went on, not by arming the next hit; on an enemy already burning it does nothing (not extended, not restarted).
3. **The debuff lasts the triggering burn's own length** × (1 + `combustion_debuff_duration_bonus`), not 0 for a burn applied without a duration; the 0.5 s block is held, one flag per fight.
4. **The fight replaces the setting, and the factor reaches every burn:** a fight that drives talent triggers ignores the user's `combustion_initial_burn_debuff` and takes the debuff from the
   fight; statically, the setting's ×1.25 reaches `burn_tick_damage` too (talents' and weapons' burns), as the modifier's `Any` filters say. Static results with the setting on move;
   recorded in the ledger.

Following R192, and this ADR's own calls (in-game checks where the source is silent): the debuff starts on a talent's or weapon's burn newly on (Ignited's, Perfect Ignited's, Dragon's
Glare's, Ardent's), not on a skill's (the source's listener is the player's, and decision 1); a refresh isn't a report (R192 leaves R59's question open for this listener; kept because
`status_applied` already holds it); one event with several statuses newly on is one report each, a talent's burn among them checked for the debuff before the event's rolls, so a roll on
the same bullet doesn't block it (the source's report order is unknown; an in-game check); the pulse path and statuses on other enemies are left out (fights report the shot enemy only,
and have no pulses on enemies); a status on the bullet that kills rolls nothing, as it fires nothing today.

**Revisited 2026-11-28 (R194):** Ortiz: Exuro's player-side listeners hear the Incinerator Turret's burns, which tell against R192's inference behind decision 1 (or the turret applies
its burn with the player as source). The owner keeps decision 1 until the in-game checks "Ember Engine: skills' statuses" (R192) and "Exuro and Ember Engine: a skill's status" (R194)
are read.

**Revisited 2026-12-21 (R270, ADR 0076 stage 2):** the roll can hear statuses newly on other enemies, and keeps decision 1 there: a skill's own
status rolls nothing. R270 reads the Shock Trap's, the Blinder Firefly's and the Blackout Seeker's statuses reaching this listener, a further
reading against decision 1, which stays the owner's call after the in-game checks above.

## Engine fields

1. **A status rule on a status applied** (built 2026-11-27): a `status` rule on `status_applied` with:
   - `onStatuses`: the newly-on statuses it hears, one draw each. Today `NewlyOn` holds only the last `Fire`'s statuses and `status_applied` carries one flag, so the engine collects the
     statuses newly on across a bullet's (or a second's) events and hands that set to `status_applied`;
   - `chanceStat`: its chance read from a stat (`combustion_burn_chance`), drawn from a stream of its own per fight, so no other draw moves;
   - `applyNow`: the status goes on at once on that enemy, for the rule's duration × the player's status durations, and does nothing where it's already on (neither extended nor
     restarted) or where a skill's rate is that status's damage (R63).
   Only the player's reports reach it: `status_applied` fired by skills' batches (`EmitSkillEvent`) and control uses doesn't, and skills' statuses never enter the newly-on set (they go
   through `ApplyFromSkill` and `DealSkillStatus`). The rule needs a key bound to a true-only selector, as status rules do. The burn it applies starts its ticks with a sync of its own (the
   event's `FixNewStatus` has already run), and newly on it fires `status_applied` once more for other rules, a nested event at that time, which this rule and the debuff don't take.
2. **The debuff** (built 2026-11-27, with `blockFor` on the rule in 1 holding the 0.5 s, so the pack carries it): a `buff` on `status_applied` held on each enemy (`resetOn: target_death`, ADR 0011), `noRenew`, keyed `combustion_initial_burn_debuff`, with:
   - `whileNewlyOn: burning`: only when the event's newly-on statuses include a burn from the player (not the rule's own);
   - `durationFromStatus`: its length is that burn's duration on the enemy, × (1 + `durationBonusStat`, here `combustion_debuff_duration_bonus`), a new field: `durationStat` is a
     duration, not a bonus. `noRenew`'s rule (it needs a duration) widens to accept it;
   - `blockedBy`: the rule in 1 holds a flag from each successful draw until 0.5 s after the latest status it heard; while it's up, the debuff doesn't start.
   The key is always off in the player's state, as `forSkillUsed`'s is (ADR 0045), so the user's setting doesn't leak into a driven fight: that part
   comes with item 3 (stage 3), as the key `takenFactor` names.
3. **A factor at each tick** (built 2026-11-28, the key kept off in the player's state with it): `statusDamage[].takenFactor`, a key and a stat (`combustion_initial_burn_debuff`, `combustion_burn_damage_factor`). The stat is 1 with the key off, so its
   value is read from a resolve with the key on (as `forSkillUsed`'s skill read is, ADR 0045). A burn's tick amount is read with the key off as it starts, and each tick is multiplied by that
   value while the ticking enemy's mark is on at the tick: ticks can fall on an enemy not held, so its mark is read from that enemy's own marks. A skill's burn rate is read with the key off
   too, and each stretch it deals is multiplied over the part the mark is on. A copy of a skill's burn on another enemy (ADR 0015) takes that enemy's mark.

Rows (R193, after the fields): the status rule (a key, `onStatuses`, `chanceStat`, `applyNow`, duration 7); the debuff (the key, `whileNewlyOn`, `durationFromStatus`, `durationBonusStat`, `blockedBy`,
`noRenew`, `resetOn`); `takenFactor` on the burning row; `burn_tick_damage` reading `combustion_burn_damage_factor`; and text (Spontaneous Combustion's, Flashpoint's and White Hot's coverage,
the setting's description).

## Plan

1. **Readings** (R192, readings only): sent 2026-11-27 (ShadeTech), answered (`00a01a3`).
2. **The owner's calls,** including what the source can't say: made 2026-11-27 (Decisions above). With four pieces and no status source nothing moves.
3. **The engine's fields:** the status rule's `onStatuses`, `chanceStat` and `applyNow`; the debuff's `whileNewlyOn`, `durationFromStatus`, `durationBonusStat` and `blockedBy`; `takenFactor` (Engine fields above).
4. **Rows,** then their adoption, with figures, recorded in the ledger: R193 sent 2026-11-28 (ShadeTech), `r193.candidate.1` on `r191.candidate.1`;
   answered (`d2ec572`) and adopted 2026-11-28 as asked, with figures in the ledger.

## Consequences

- Fights with talent triggers no longer read `combustion_initial_burn_debuff` in a build with four pieces: the player's statuses roll for burns, and the debuff comes from the fight, on the
  enemy and for the burn's length. Without a status source nothing moves. A build whose only statuses are skills' gets nothing; one whose talents or weapons only burn gets the debuff from those burns, and no rolls.
- Static results with the setting on move: `burn_tick_damage` takes the factor (talents' and weapons' burns), where today only the four skills' burns do. In fights, skills' rates and ticks
  are read with the key off and take the factor only from the mark, so they don't count it twice.
- No frozen build carries the set.
