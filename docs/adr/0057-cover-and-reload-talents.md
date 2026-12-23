# ADR 0057: Overwatch, Entrench and Protected Reload in fights

Status: Accepted, 2026-12-06, on R215's readings and the owner's calls, and done (R216's rows adopted 2026-12-06). Proposed 2026-12-05 as a plan: with ADR 0055 waiting on
R214's rows and ADR 0056 on R213's readings, the owner chose these talents next. Each reads the player's cover, armor or reload, which
fights with a cover cycle, enemy fire and reloads already track.

## Context

The talents and what the pack does today:

| Talent | Text | Key | Today |
| --- | --- | --- | --- |
| Overwatch (Perfect) | After staying in cover for 10 s (8 s), increase your and all allies' total weapon and skill damage by 12% (14%) as long as you remain in cover or in a cover-to-cover move | selector `overwatch_active` gates +12% (14%) `total_weapon_damage` and `total_skill_damage` | a setting; `allyEffects` give allies the bonus in party results; `complete` on R35 |
| Entrench (Perfect) | If you are below 30% armor, headshots from cover repair 20% of your armor. Cooldown: 2 s (1 s) | selector `entrench_ready` gates 20% `armor_repair_on_headshot_percent`, which `estimated_armor_repair_on_headshot` reads as a static estimate | a setting; `complete` on R35, but the Perfect's repair is disputed: R9 traced 30% of max armor on build 6518373, and IN_GAME_CHECKLIST has "research says 30%, community says 20%" |
| Protected Reload (Perfect) | Grants +20% (40%) bonus armor while reloading, and allies bonus armor when they reload, by blue cores | selector `protected_reload_active` gates +20% (40%) `bonus_armor_percent` | a setting; `partial` on R35: allies' bonus armor, and a "10 s duration and cooldown" the pack leaves out (the Perfect's ally line reads "source 5% per blue core, pack text 3%") |

No rule in `simulation.json` sets `overwatch_active`, `entrench_ready` or `protected_reload_active`. Fights read Overwatch's and
Protected Reload's settings: off by default, and on throughout when set. Entrench's setting can't run under enemy fire: with it on,
`armor_repair_on_headshot_percent` is a repair fights don't support, and the fight is refused (`incoming-repair-unsupported`). The same
refusal would meet any rule that turns `entrench_ready` on; the route fights already have is a grant naming the stat with
`grantAmountStat`, which makes it the fight's own repair (True Patriot's White does this).

Already read by the source:
- **Protected Reload's window** (R112-R114 handoff): on at the reload's start, removed when it finishes or is interrupted; cleanly, on
  at `reload` and off at `reload_end`. R35's 10 s is what's left to place.
- **Entrench** (R9, build 6518373): the threshold is current armor over max armor, a separate 0.3; bonus armor is a separate pool, so
  likely not counted; the repair is a share of max armor, armor only; the Perfect's cooldown 1 s.
- **Perfect Protected Reload's allies** (R9): 5% per defensive core, flat bonus armor, no cap; the player's own share 0.4.

What fights have:
- **Cover** (ADR 0009): an optional cycle of peeks and stays behind cover. A cycle needs talent triggers; under enemy fire a peek cycle
  needs the peek hit share (the CLI's `peekHitPercent`).
  - **The peek cycle** holds `in_cover` on for the whole fight: peeking is shooting from cover. Enemy fire is blocked behind cover and
    reduced while peeking (`peekHitShare`). The fight starts at a peek. Entering cover starts a reload of the weapon in hand when its
    magazine isn't full, unless a rotation keeps it empty for a swap. A cover cycle is one stay in cover (the owner, ADR 0032).
  - **The open variant** (ADR 0049, `openSeconds`; the Desktop's "Leave cover to shoot") starts behind cover and leaves it to shoot in
    the open, at enemy fire's normal chance; fire stays blocked behind cover. The user's `in_cover` is dropped and the fight drives it:
    modifiers read it by phase (on behind cover, off in the open), but trigger rules read it as off throughout, so a rule that
    `requires` `in_cover` takes no part. Each stay counts here (ADR 0049).
  - Without a cycle, `in_cover` is the user's setting for the whole fight.
  - No event marks entering or leaving cover, and no key marks a peek. The nearest thing to time in cover is `simulation.coverStacks`
    (ADR 0049): a count each second from a phase's start, in open-variant fights only.
- **Events and gates** buff and ready rules have:
  - `headshot`, once a shot when any pellet landing on a living enemy rolled one; `reload` at a reload's start, then `reload_empty` when the magazine was
    empty; `reload_end` at its end, if before the fight's. Refills (`refill`, `refillOnSwap`, `refillAtEnd`, the Precision Smart Cover)
    send none, and cancel a queued reload. No swap cuts a reload short; a down restarts it (ADR 0037). In both cycles most reloads fall
    behind cover, where enemy fire is blocked.
  - `every` (a cooldown from the firing; an event the gates turn away doesn't start it), `activeAfter` (no part for a fight's first
    seconds), `requires` (selector values, `in_cover` among them, decided once at the fight's start; driven keys aren't allowed there);
  - `whileArmorBelow`, read at the event as armor over max armor without bonus armor, strictly below, in fights under enemy fire;
  - grants, on buff and ready rules only: `armor_repair`, a share of max armor, capped at full, not scaled by repair bonuses, nothing
    while down; `temporary_armor`.
  - A buff's `cooldownFromEnd` can't go with a `duration`.
- **Bonus armor follows the state** (ADR 0020): a key turning `bonus_armor_percent` on adds the rise once under enemy fire while it holds;
  a renewal at the same amount refills nothing.
- **Not in fights:** allies, and a cover-to-cover move.
- **Once a rule drives a key, every driven fight drives it.** A rule whose `requires` the fight doesn't meet holds its key off, not at
  the setting, and `whileArmorBelow` never opens without enemy fire (armor stays full). Keeping the settings in fights without a cover
  cycle or without enemy fire needs a step-aside, as ADR 0039 and ADR 0049 built. Fights without talent triggers, and static and preview
  results, keep the settings.

## Questions for the source (R215)

0. **A first reading** of the six talents on build 6644249 (Y8S4): listeners, attributes, PvE values and timings, and any PvP values.
1. **Overwatch:**
   - What counts as staying in cover: peeking and shooting from it, blind fire, a cover-to-cover move?
   - Does the timer start again on leaving cover? Does the bonus end at once?
   - Does it need combat?
2. **Entrench** (R9 read the threshold, the pool and the cooldown on 6518373; do they stand?):
   - The Perfect's repair: 20%, or R9's 30%, of max armor on 6644249? The ordinary's?
   - "From cover": does peeking count?
   - The cooldown: from the repair?
3. **Protected Reload** (the R112-R114 handoff has it on at the reload's start and off at its end or interruption):
   - Where does R35's "10 s duration and cooldown" fit: a 10 s cap on the bonus, a 10 s cooldown, from the start or the end?
   - The amount: 20% (40%) of max armor, at the reload's start? Does a second reload within the bonus refill it?
4. **Rows and checks:**
   - Rows you'd propose. The planner's likely shapes:
     - Overwatch: a key on after 10 s (8 s) in cover, off as the player leaves it. In the peek cycle `in_cover` holds from 0 s, so a buff
       from `activeAfter` may do; the open variant needs time in cover.
     - Entrench: a rule on `headshot` with `whileArmorBelow` 0.3, `every` 2 (1), `requires` `in_cover`, and an `armor_repair` grant of
       the share, in place of the selector's stat (which fights refuse under enemy fire).
     - Protected Reload: a buff on `reload` ending at `reload_end`, perhaps capped at 10 s, with its cooldown, on `bonus_armor_percent`.
   - Engine fields they'd need.
   - In-game checks where the source can't say.

## What R215 found

R215 (ShadeTech, readings on build 6644249) found Overwatch's and Protected Reload's values match the pack. The new
prototype layouts change nothing.
- **Perfect Entrench repairs 30%** of max armor: R9 stands, and the pack's 20% (modifier and text) is wrong. The ordinary's 20%
  matches.
- **Overwatch:**
  - The timer starts while the player is in cover (`Agent.IsInCover`). Whether peeking or blind fire keep that flag is engine code
    (IN_GAME_CHECKS R215 item 1).
  - A cover-to-cover move doesn't start the timer, but doesn't stop it either.
  - After a full second out of cover, a flag resets the timer and ends the bonus, so the bonus ends 1 s after leaving cover. Returning
    starts the timer from 0 (inf).
  - It needs no combat.
  - The bonus goes on total weapon and skill damage, for the player and party within 100 m.
- **Entrench:**
  - Each damage instance of the player's own bullets on an enemy's head or helmet counts, while in cover (the same flag) with armor
    over max armor at or below 0.3. Bonus armor is a separate pool.
  - The repair is max armor times the share, armor only, capped at full.
  - The cooldown runs from the repair (inf); a headshot the gates turn away starts none. A cover-to-cover move doesn't count.
- **Protected Reload:**
  - At any reload's start, the bonus armor pool rises by 20% (40%) of max armor. It goes when the reload finishes, is interrupted, or
    the player isn't reloading.
  - R35's "10 s duration and cooldown" is a declared parameter no rule reads: there's no cap and no cooldown.
  - Each reload adds its own bonus, the last having gone at its end (inf).
- **Rows:** Entrench's and Protected Reload's likely shapes fit with today's fields. Overwatch's `activeAfter` fits the peek cycle and
  fights without a cycle; the open variant needs time in cover with the 1 s linger.

## Decision

Accepted, on R215's readings and the owner's calls (2026-12-06):
1. **Peeking is in cover** (the owner), as the peek cycle already holds `in_cover` (ADR 0009). Overwatch runs and Entrench repairs
   while peeking. Coverage names it as an inference, with blind fire and cover-to-cover moves.
2. **Overwatch:** a key on once the player has been in cover for 10 s (8 s), and off 1 s after leaving it.
   - **The peek cycle,** and fights without a cycle with the user's `in_cover` on, are in cover throughout, so the key is on from 10 s
     (8 s).
   - **The open variant** (the owner: build it): each stay behind cover starts the timer from 0. A stay longer than 10 s (8 s) turns the
     key on, until 1 s into the open phase. Skills hitting behind cover take the bonus.
   - **Without a cycle and with `in_cover` off,** it's off.
3. **Entrench:** a rule on `headshot` with `whileArmorBelow` 0.3, `every` 2 (1) and `requires` `in_cover`, granting `armor_repair` of
   0.2 (0.3) of max armor.
   - Its static estimate (`armor_repair_on_headshot_percent`) stays for static results. Fights don't support it under enemy fire, so the
     rows keep it out of fights: gated on `fight_context` (ADR 0023), or as the rows propose.
   - **The owner:** Perfect Entrench takes the source's 30%, its modifier and text included, recorded in the ledger as a deliberate
     change. IN_GAME_CHECKS R215 item 3 settles it.
   - `whileArmorBelow` is strictly below where the source has "at or below", and `headshot` is one event a shot where the source tests
     each pellet; the cooldown makes the pellets the same (inf). Coverage names both, and helmet hits.
4. **Protected Reload:** a buff on `reload` ending at `reload_end`, with no cap or cooldown, on `bonus_armor_percent` 20% (40%). Under
   ADR 0020 each reload's key turning on adds the bonus armor; nothing in fights interrupts a reload but a down, which restarts it.
   Coverage drops the "10 s duration and cooldown" omission.
5. **Fights follow what they model** (the owner), with no step-aside:
   - without enemy fire, Entrench repairs nothing (armor stays full) and Protected Reload's bonus armor has nothing to take;
   - without a cover cycle, Overwatch and Entrench follow the user's `in_cover`.

   Notes say so. Static and preview results, and fights without talent triggers, keep the settings.

## Plan

1. **Readings** (R215, readings only): sent as ShadeTech, answered as `fa4b9e0`.
2. **The owner's calls** (2026-12-06): above; this ADR accepted.
3. **The engine:** Overwatch's cover timer. A key on after so many seconds in cover and off a linger after leaving it, from the cover
   cycle's phases: one stay in the open variant, the whole fight in the peek cycle or with `in_cover` on. `simulation.coverStacks`
   (ADR 0049) runs in the open variant only, so it can't carry this. Entrench and Protected Reload need none. Built as
   `simulation.coverTimers` (PACK_SCHEMA_V2.md).
4. **Rows:** the three talents' rows, Perfect Entrench's 30%, the text and coverage of the six talents and their settings, and figures.
   Then their adoption, recorded in the ledger. Sent as R216 (ShadeTech). Done: answered in `4e51bb1` with the rows as
   asked (`r216.candidate.1`, adopted 2026-12-06). Perfect Entrench repairs 30%, and the six talents are `partial`.

## Consequences

Until the rows are adopted, fights read Overwatch's and Protected Reload's settings as today, and refuse Entrench's under enemy fire.
Once they are, driven fights set the keys from the cover cycle, the player's armor and reloads, following what each fight models.
Perfect Entrench's repair rises from 20% to 30% in every result. Allies, blind fire and cover-to-cover moves stay outside fights.
