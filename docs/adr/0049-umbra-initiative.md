# ADR 0049: Umbra Initiative in fights

Status: Accepted, 2026-11-30, and done: R199's readings (ShadeTech), the owner's calls, the engine (#493, #494, the Desktop
field #496) and the rows (`r200.candidate.1`, adopted 2026-12-01). With Aces &
Eights done (ADR 0048), the owner chose Umbra Initiative next. It takes up what ADR 0021
left as settings for the set and what the coverage survey (SIMULATOR_COVERAGE_SURVEY.md) lists as needing moves between cover and the open.

## Context

Umbra Initiative's four pieces (From the Shadows Into the Light, `gear_talent_from_the_shadows_into_the_light`):

> From the Shadows: While out of cover and in combat, gain 10 Stacks per second up to 50. Each stack will give 0.8% Armor regen when it is
> consumed. Stacks consume, 10 stacks per second, only in cover. Into the Light: While in cover, gain 10 Stacks per second up to 50. Each stack
> will give 1.2% Critical damage increase and 0.4% RPM. Buff does not apply while shooting from cover. While out of cover Agents lose 2 stacks
> per second at normal speed and 1 stack per second if sprinting.

The chest's From the Shadows raises Into the Light's cap to 100, its gain to 20 a second and its consumption to 20. The backpack's Into the
Light raises From the Shadows' cap to 100 and its gain to 20. (Each named talent changes the other branch.)

In the pack:
- **Into the Light's bonus** is two four-piece modifiers, `critical_hit_damage` and `rate_of_fire`, each `0.012` or `0.004` times
  `min(umbra_light_stacks, 50 + 50 * has_talent(from_the_shadows))`, on `requires: { umbra_light_active: "true" }`. Both are user settings:
  `umbra_light_stacks` a numeric input (0 to 100) and `umbra_light_active` a true-only selector ("not suppressed by shooting from cover").
- **The rates** are preview stats: `umbra_light_stack_limit`, `_gain`, `_consumption`, `_normal_decay` (2), `_sprint_decay` (1), and the
  Shadow side's `umbra_shadow_stack_limit`, `_gain` and `_consumption` (10). No fight result reads them.
- **From the Shadows' repair** is five preview stats: `umbra_shadow_repair_per_stack` (0.8%), `_available_repair_per_stack` (of
  `character_armor`, the pack's reading of "0.8% Armor regen"), `_full_stack_repair_capacity`, and `_repair_budget` and `_average_repair_rate`
  from the user's `umbra_shadow_stacks_to_consume`. Under enemy fire it steps aside (ADR 0021: the simulator's list of unreached set repairs
  names `umbra_shadow_available_repair_per_stack`); the results note `umbra_shadow_stacks_to_consume` as a setting fights don't use.
- **Coverage:** the three talents say `complete` on R35's parameter comparison, though fights move none of it. No rule in `simulation.json`
  touches the set.
- **No source reading:** ShadeTech has no structural review of the set's graph; R35's evidence compares parameters only.
- **Unclear text:** the pack keeps the chest's "stack consumption" (10, or 20 with From the Shadows) for Into the Light apart from its decay
  out of cover, and says nothing about when Light stacks are consumed.

What fights have, and lack:
- **The cover cycle (ADR 0009)** keeps the player in cover throughout. Peeking is shooting from cover, and `in_cover` holds for the whole
  fight. Behind cover every enemy attempt is blocked; peeking, it lands at the hit chance times `peekHitShare`. ADR 0032 counts one cycle as
  one stay in cover. Read as the description has it, in the cycle Into the Light builds and never applies, since every shot is fired from
  cover, and From the Shadows never builds.
- **Without the cycle, no fight moves between the two:** `in_cover` is the user's setting for the whole fight.
- **So the set's bonus needs a phase the cycle doesn't have:** shooting in the open after a stay in cover. ADR 0009's first draft had the
  player leave cover to shoot; it was corrected before the build.
- **Nothing gates rules by the cycle's phase:**
  - A rule's `requires` is decided once, at the fight's start.
  - `in_cover` is true-only, so nothing can require being out of cover, and a key some rule drives can't be required.
  - No rule or built-in key tracks the phase, and no event marks a peek starting or the player entering or leaving cover. The phase is used
    inside the simulator only (blocking enemy fire, timing kits and moves, the reload on entering cover).
- **Time doesn't fit either:**
  - The `second` event fires at whole seconds of the fight, while the cycle's boundaries fall on any 0.1 s.
  - Striker's Gamble's `loss`/`lossEvery` (ADR 0038) runs from the fight's start, ungated.
  - `firingEvery` counts time spent firing.
- **Caps and gains by talent:** `maxWith` gives a talent's higher cap (Striker's, Heartstopper). Nothing raises a stacks rule's gain by talent
  (10 to 20). Rules sharing a key can't take `loss` or `maxWith`, and two talents' rules on one key refuse the fight.
- **The keys:**
  - A stacks key is a numeric input, as `umbra_light_stacks` is, read through `context_value` as Striker's and Heartbreaker's set rows do.
  - The suppression could stay on `umbra_light_active`, with something driving it. A modifier's `requires` reads a driven key live (Fortified).
  - Rate of fire re-read from a driven key already works (Frenzy's `frenzy_active`).
- **The repair:**
  - Buffs can grant `armor_repair` as a share of max armor, at once or over a duration.
  - A grant per stack removed (`clearGrant`) exists only for temporary armor and shield repair, on a reset or a consume, not on loss over time.
    So a repair from each stack spent is a new grant shape.
  - The step-aside entry would go, and the repair stats would need to count as supported. Otherwise the fight is refused for a repair it can't
    make (`incoming-repair-unsupported`).
  - The repair would arrive behind cover, where the player takes no fire. Kits also wait for cover, so their order at a cover entry matters.

## Questions for the source (R199)

0. **A first structural reading** of the set's graph on build 6644249 (Y8S4): its listeners and attributes; how it decides in cover, in
   combat and shooting from cover; how gain, consumption and decay are wired; the three talents' rows and PvE values.
1. **Cover:** what counts as in cover for each branch's gain, consumption and decay; whether peeking, or aiming or blind-firing from cover, is
   in cover; what "in combat" needs.
2. **Into the Light:**
   - What "shooting from cover" is in the source: a state (peeking, aiming from cover) or a window after firing.
   - Whether it only suppresses the bonus, or also stops gain and consumption.
   - When the stacks are consumed (the chest's 10 or 20 a second), and whether that's apart from the decay out of cover. Whether the bonus
     spends stacks while it applies.
   - Whether the bonus reads the stacks live. Briefly, which damage the critical hit damage and rate of fire reach.
3. **From the Shadows:**
   - When consumption runs: only while armor is below full, or always in cover.
   - Whether the repair is regeneration (held off after damage, scaled as armor regeneration) or a repair (with repair bonuses).
   - Its base (max armor, with or without bonus armor), and whether it repairs health or reaches bonus armor.
4. **Timing:** whether gain, consumption and decay run per tick, per second or continuously, and whether stacks are whole or fractional.
5. **What holds:** whether stacks survive a swap, going down or a revive, and what a fight starts with, if the source sets it.
6. **Rows** you'd propose and the engine fields they'd need, and in-game checks where the source can't say.

## Calls for the owner (after R199)

- **The open phase.** Three ways:
  - **A cycle variant** where the player leaves cover to shoot: the shooting phase is in the open, `in_cover` is off then, and enemy fire lands
    at its normal chance (`peekHitShare` doesn't apply).
    - It changes, in the fights that use it, Braced, Composure, Calculated and their Perfect versions; Cover Shooter; the Precision Smart
      Cover's bonuses and refill; and Fortified's bonus armor.
    - ADR 0032's "one cycle is one stay" would need revisiting: each return to cover would be an entry.
    - A mid-fight `in_cover` conflicts with `requires` being decided once.
    - Its inputs: a length for the open phase beside `peekSeconds` and `coverSeconds`, with limits and no default; CLI options, then Desktop
      fields.
  - **A built-in phase key or phase events** for Umbra alone, leaving `in_cover` as it is, as ADR 0023's built-in `fight_context` did.
  - **Keep the settings** until there's an open phase.
- **What driven fights do when the set can't act.** Under the plain reading the bonus is 0 in every fight with today's cycle (every shot is
  from cover) and in every fight without it (no stacks build). Driving the keys would turn off a bonus users set today.
- **The settings:** what driven fights do with `umbra_light_stacks` and `umbra_light_active` once they can act (replace them, as ADRs 0046 to
  0048 do).
- **Smaller calls:**
  - Stacks at the start: 0, or full as if the player had waited in cover (the cycle starts with a peek; compare ADR 0039's fresh start).
  - "In combat" for the whole fight.
  - The normal decay (2 a second) throughout, since fights model no sprinting.
- **The repair:** whether From the Shadows' repair runs under enemy fire or stays aside, and which comes first at a cover entry, a kit or the
  repair.

## Readings (R199)

ShadeTech answered 2026-11-29 (ShadeTech, R199_SOURCE_REVIEW.md, packet `r199-evidence-v1`), the set's first structural reading,
on build 6644249 (byte-identical to 6615452):
- **The names are the other way round from the pack's.** From the Shadows is the in-cover branch giving critical hit damage and RPM; the
  chest raises its cap (100) and gain (20). Into the Light is the out-of-cover armor branch; the backpack raises its cap (100), gain (20) and
  consumption (20). The pack's `umbra_light_*` keys and stats are the critical hit branch, its `umbra_shadow_*` the armor branch, and its
  chest and backpack descriptions are each other's. Below, the branches go by the source's names.
- **Cover is the native cover state only.** Peeking, aiming and blind-firing from cover are in cover (inferred: nothing in the graph
  separates them). "Shooting from cover" is no separate state.
- **From the Shadows (critical hit damage, RPM):** gains 10 (20) a second in cover, to 50 (100), with no combat test. Leaving cover adds the
  bonus at the stacks built (1.2% critical hit damage and 0.4% RPM a stack); each second out of cover takes 2 off (1 sprinting) and sets the
  bonus to what's left; entering cover takes it off. Its stacks are never consumed: the pack's `umbra_light_stack_consumption` has no source
  counterpart. The bonus reaches the weapon in hand, not skills (inferred). The critical hit attribute is `WeaponCriticalHitDamageModFinal`;
  how it composes with other critical hit damage isn't in the data.
- **Into the Light (armor):** gains 10 (20) a second out of cover while in combat, to 50 (100), and holds its stacks there. Each second in
  cover it spends up to 10 (20 with the backpack; the pack has 10 flat) and repairs 0.8% of max armor a stack spent, armor only. Its base is
  `MaxPlayerArmor`, so bonus armor is left out (inferred). It spends at full armor too, and the repair is then wasted (inferred). It's a
  repair (`ChangeHealth`), not regeneration; repair bonuses aren't in the data.
- **Timing:** 1 s timers restart at each move into or out of cover, first tick skipped, so a stay under 1 s steps nothing in that phase
  (a short stay in the open still has From the Shadows' bonus on, at the stacks built). Stacks are whole.
- **What holds:** both counts are 0 at the four-piece's grant, and kept through swaps, reloads, kills, damage and going down (inferred).
- **Eight in-game checks** (IN_GAME_CHECKS.md, R199).

## Decisions

The owner's calls of 2026-11-30:
- **The open phase is a cover-cycle variant:** the player leaves cover to shoot. While shooting, `in_cover` is off and enemy fire lands at
  its normal chance; the cover phases are as today. Only fights that choose it change.
- **Fights without the open phase keep the user's settings** (`umbra_light_stacks`, `umbra_light_active`), with a note, as ADR 0039 did
  without a distance. That covers fights without a cycle and with today's peek cycle.
- **A fight with the open phase starts behind cover,** both counts at 0.
- **Into the Light's repair is built** in those fights under enemy fire: no longer stepping aside there.

Assumed here (not the owner's calls):
- **`in_cover` follows the phase for modifiers:** on behind cover, off in the open. A modifier's `requires` reads it live, as it reads
  Fortified's key. So Braced's and Perfect Braced's weapon handling reaches reloads and swaps behind cover, Composure's bonus never reaches a
  shot, and Fortified's bonus armor is held only behind cover, granted and lost at each stay (ADR 0020). ADR 0032's "one cycle is one stay"
  is for the peek cycle; here each stay is its own.
- **Trigger rules read `in_cover` as off.** Their `requires` is decided once, and every shot and kill the rules hear happens in the open.
  So Calculated and Cover Shooter's stacks don't run, and nor does the Precision Smart Cover's key, so its bonuses and refill on swaps are
  left out; the result says so. (A status or skill kill behind cover would have met Calculated's gate; that's left out too.)
- **The whole fight is in combat,** and the normal loss (2 a second) applies throughout, since fights model no sprinting.
- **A step due at a phase's end happens** (within 1e-9 s), before the move: 5 s behind cover gives 5 gains. Leaving cover then adds the
  bonus at the count. R199 doesn't say which comes first in the game.
- **While the player is down,** stacks don't step and nothing is repaired; the counts are kept (R199 infers they hold). A downed player
  stays where they went down (ADR 0037), so a phase change then waits for getting up.
- **The repair isn't scaled** by repair bonuses (in-game check 5), and armor at full wastes it. A kit used on entering cover acts at once;
  the first spend comes 1 s later, so a kit that fills armor wastes it.
- **Driven fights with the open phase replace the user's settings,** as ADRs 0046 to 0048 do.
- **Keys keep their ids.** `umbra_light_stacks` stays From the Shadows' count and `umbra_light_active` its open key, so saved settings keep
  their meaning; the rows fix names and text only. The armor count needs a new numeric key, R200's to name.

This amends ADR 0009 for the variant: a cycle can start behind cover, and a fight in the open can have a cycle.

## Plan

1. **Readings** (R199, readings only). Sent 2026-11-29 (ShadeTech), answered (`4a8974e`).
2. **The owner's calls,** made 2026-11-30.
3. **The engine's fields:**
   - **3a, the open variant** (a fight option, `openSeconds`, with `coverSeconds`):
     - Each cycle stays fully behind cover for `coverSeconds`, then is in the open for `openSeconds`, 0.1 to 60 each, no defaults. The fight
       starts behind cover; `CoverCycle` takes the order, and its share behind cover follows it.
     - **Options:** `openSeconds` needs `coverSeconds` and can't go with `peekSeconds` (refused, naming both). `peekHitShare` isn't needed
       under incoming fire with it; set, a note says it isn't used, and the hit factor stays 1. Without driven triggers it's refused as the
       cycle is (`cover-cycle-unsupported`).
     - **In the open:** the weapon fires, enemy attempts land at their normal chance, and `in_cover` is off.
     - **Behind cover:** as in ADR 0009: no firing, a reload on entering when the magazine isn't full, enemy fire blocked, kits used, and
       `in_cover` on for modifiers (above).
     - **`in_cover`:** a user's setting is removed for the fight; trigger rules read it as off; modifiers read the phase. Coverage says it's
       set by the cycle, not chosen.
     - Rotation, `focusSeconds` moves and forced swaps follow ADR 0009's rules, waiting for the open phase where they waited for a peek.
     - **Notes:** the cycle, the share behind cover, and that time to kill and DPS include the first stay in cover, before any shot.
     - CLI options first, then the Desktop field. **Built 2026-11-30** (CLI and engine; `in_cover` is a driven key in these fights, so
       the state follows it).
   - **3b, phase stacks** (`simulation.coverStacks`, one row a branch): a talent's count on a numeric key, stepping once a second from each
     phase's start (first step at 1 s, none in a shorter stay, a step at the phase's end included):
     - `gainIn` (`cover` or `open`), a `gain` stat and a `max` stat, read as the fight starts (the talents' +10 and +50 through the set's
       modifiers);
     - in the other phase, a `loss` stat a step, or a `spend` stat with a `repairPerStack` stat: each step spends `min(count, spend)` and,
       under enemy fire, repairs spent × `repairPerStack` × max armor (`character_armor`) at once, through the player's repairs (counted in
       the result's repairs, no event);
     - an optional `openKey`, a true-only key on while the player is in the open, so the set's modifiers read the count only there. The count
       is read at the open phase's start and at each step.
     - **The validator:** a known talent; `gainIn` one of the two; the stats known; the count key a numeric input and `openKey` a true-only
       selector, neither driven by another rule, headshot cycle or pool, and neither a trigger's or skill's `requires` gate; `loss` and
       `spend` not both.
     - Only in variant fights with driven triggers. Elsewhere the rows step aside and the user's settings stand, with a note. In variant
       fights the keys are driven, so the user's settings don't count, and the set's repair stats no longer step aside (ADR 0021's list
       keeps them for other fights); `umbra_shadow_stacks_to_consume` stays a setting fights don't use.
     - **Built 2026-11-30** (`simulation.coverStacks`, PACK_SCHEMA_V2.md). The cycle's boundaries are due too, so the fight's state follows
       the cover there (the refresh stage 3a left).
4. **Rows** (R200):
   - the two branches;
   - the set's modifiers on the counts and `openKey`;
   - the armor count's new key;
   - the text: the branches' names, the chest's and backpack's descriptions, `umbra_light_stack_consumption` dropped or rewritten,
     `umbra_shadow_stack_consumption` +10 with the backpack, `umbra_light_active`'s "shooting from cover", "Armor regen" as a repair, and
     coverage.

   Then their adoption, with figures, recorded in the ledger. R200 sent 2026-11-30 (ShadeTech), answered
   (`06a6b37`), and `r200.candidate.1` adopted 2026-12-01: every figure reproduces exactly.

## Consequences

- Fights with the open variant and driven triggers no longer read `umbra_light_stacks` and `umbra_light_active` in a build with four pieces:
  the bonus follows time in the open after a stay in cover, and the armor repair runs in cover under enemy fire.
- Other fights, static and preview results keep the settings.
- The variant is new, so no existing fight changes. In it:
  - enemy fire lands at its normal chance while shooting;
  - in-cover modifiers follow the phase;
  - Calculated, Cover Shooter and the Precision Smart Cover's key don't run;
  - DPS counts the first stay in cover.
- Tests naming Umbra's settings as undriven, or its repair as stepping aside, move only for variant fights.
- No frozen build carries the set.
