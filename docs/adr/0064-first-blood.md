# ADR 0064: the opening shot (First Blood)

Status: Done, 2026-12-09: driven since `r234.candidate.1` (R234), adopted on the engine of #590. Accepted the same day on R232's
readings (ShadeTech) and the owner's calls. Proposed the same day as a plan:
with ADR 0063's readings out with ShadeTech (R230), the owner chose First Blood next (2026-12-09). Its static result adds one
headshot's worth of damage a magazine; a fight with its setting on is refused. R232 asked for the source's readings first.

## Context

The talents and what the pack does today:

| Talent | Where | Text (pack) | Reads | Coverage |
| --- | --- | --- | --- | --- |
| First Blood | the marksman rifles' talent pool (26 rifles, primary and secondary) | if scoped, the first shot fired from out of combat or after fully reloading from empty deals headshot damage to any part of the body hit; needs a scope of 8x or more | `first_blood_scoped` | `complete` (condition as a setting) |
| Perfect First Blood | the Pinprick | the same for the first 2 shots | `first_blood_scoped` | `complete` (condition as a setting) |

With the setting on, each talent adds to `practical_magazine_bonus_damage` the difference between a headshot and the average body
shot, once a magazine (twice for the Perfect), times the hit rate and the share of hits that aren't headshots already. The setting's
text says it "does not track reloads or remaining eligible shots": static results count every magazine, whether its reload began
empty or not, and nothing for the fight's start.

Fights refuse any build where `practical_magazine_bonus_damage` isn't 0 (`shot-mechanic-unsupported`), so a First Blood build with
the setting on gives no fight at all, driven or not. No frozen build carries either talent.

What fights have:
- **Reloads:** `reload` at a reload's start, `reload_empty` right after it when the magazine was empty, and `reload_end` as it
  completes (PACK_SCHEMA_V2). The planner reloads a magazine whole; nothing cancels a reload.
- **Forced headshots:** a `stacks` or `ready` rule with `forceHeadshot` makes the next landed hit a headshot, and `consumeOn: shot`
  spends it on the next shot fired, hit or miss (Quick Draw's, Determined's, Resolved's rows). A forced headshot is a headshot for
  every rule that reads one, and rolls its crit as usual unless `forceCritical`.
- **The fight's start:** stacks start at 0, and nothing grants at the start. Fights have no "in combat" state: the player is in combat
  from the first second to the last, enemies arriving one after another with no gap but their arrival delay.
- **Scopes:** the pack has optics mods (the CQBSS 8x, the VX1 12x, built-in 8x scopes and others), but fights don't read a weapon's
  scope, nor whether the player aims down it.

## Questions for the source (R232)

1. **Out of combat:** what puts the player in and out of combat in the source, and how long without enemies (or without firing or
   being shot) ends it? Does the opening shot come back between waves, or only once the encounter ends? A down and revive?
2. **Reloading from empty:** is the shot armed as the reload from empty completes, or as it starts? Does a reload started with rounds
   left arm it (the in-game checklist asks this)? A reload cancelled by a swap? Rounds refilled with no reload (Boomerang, a skill's
   refill, a swap's refill)? For the bolt-action rifles, which load round by round, what counts as "fully"?
3. **The shot:** is it the first shot fired, so a miss spends it, or the first hit? The Perfect's two: the first two shots, or two
   hits? Is it the First Blood weapon's own shot only, and does it stay armed through a swap until that weapon fires?
4. **Headshot damage:** is the shot a headshot for other talents (headshot events and kills: Headhunter, Determined and the like), or
   only its damage? Does it crit as usual? Does it take headshot damage bonuses (attributes and mods)?
5. **The scope:** which optics count as 8x or more (by name or by a stat), and must the player be aiming down the scope as the shot
   fires, or only have it fitted?
6. **Both:** the PvE values against the pack's, and anything that differs in PvP.
7. **In-game checks** for what the source can't settle.

## R232's readings

Answered 2026-12-09 in ShadeTech (`docs/reviews/R232_SOURCE_REVIEW.md`). In short, **(inf)** marking ShadeTech's
inferences:
- **Values:** 1 shot (2 for the Perfect), re-armed out of combat; the same in PvP.
- **Arming:** while the player is out of combat (the engine's own state, which the data doesn't time), or as a reload **completes**
  that began with 0 rounds, ends full and followed the player emptying the magazine. A reload begun with rounds left, a cancelled
  reload and refills without a reload arm nothing **(inf for the last two)**.
- **Spending:** every bullet fired counts, hit or miss, aimed or not; at 1 (2) the shot is spent. Each counted bullet is a forced
  headshot only if the player is aiming as it fires, so a hip shot spends it unforced.
- **Swaps:** the talent is active only with its rifle in hand; a swap away loses an armed shot, and swapping back doesn't re-arm it in
  combat **(inf)**.
- **The headshot:** "the headshot multiplier", with its attribute and mod bonuses **(inf)**; the crit rolls as usual **(inf)**.
  Whether other talents see a headshot isn't in the data (as for Quick Draw).
- **The scope:** four scopes by name (CQBSS, VX1, MK5, Digital), and the player must be aiming. The pack has no MK5.
- **The Model 700** loads round by round and may never re-arm by reloading **(inf)**; the planner reloads it whole.

## Decision

The owner's calls (2026-12-09):
1. **Out of combat is the fight's start only:** the shot is armed (full) as the fight starts; after that only a completed reload from
   empty arms it. No exit-combat timer is guessed; R232's in-game item 3 could refine it.
2. **A full headshot:** the forced shot is a headshot for every rule, as Quick Draw's (`forceHeadshot`). R232's in-game item 8 checks
   it.
3. **A swap loses it:** a swap away from the rifle clears an armed shot; it comes back at the next completed reload from empty.

So, in driven fights, with `first_blood_scoped` set (one of the named scopes fitted, and the player aiming every counted shot, since
fights don't model aiming or hip fire):
- **Full at the start:** 1 (2) armed shots as the fight starts.
- **A completed reload from empty** fills them again. Fights reload a magazine whole, so "ends full" always holds, the Model 700's
  included (R232 says the game may differ).
- **Each shot fired spends one,** hit or miss; a landed one is a headshot (a miss spends it for nothing).
- **A swap away** clears them.
- **Without the setting** nothing arms. The static modifier is gated to static results (`fight_context`, ADR 0023), so fights stop
  refusing; the setting's per-magazine estimate stands in static and preview results.

## Plan

1. **Readings** (R232): sent as ShadeTech; answered in `971bf6f`.
2. **The owner's calls:** made 2026-12-09, above.
3. **The engine,** one stage (built 2026-12-09; the fields are in docs/PACK_SCHEMA_V2.md):
   - an event for a reload that began empty completing (say `reload_empty_end`), for the reloading weapon;
   - a stacks rule starting full at the fight's start (say `startFull`);
   - `consumeOn` spending one stack an event, not all (say `consumeOne`), for the Perfect's two shots.
   With these, a stacks rule fits: max 1 (2), `gain` 1 (2) on `reload_empty_end`, `startFull`, `forceHeadshot`, `consumeOn: shot`
   with `consumeOne`, `resetOn: swap`, and `requires` on the setting.
4. **Rows:** asked in R234 (ShadeTech), delivered as `r234.candidate.1` and adopted 2026-12-09, recorded in the ledger
   ("First Blood's armed shots in fights"). ShadeTech's figures reproduce (FirstBloodRowsTests).

## Consequences

Until the rows are adopted, fights refuse a First Blood build with the setting on, as today. Once they are, driven fights force a
headshot on the opening shot (two for the Perfect) and on the first after each completed reload from empty, lose it at a swap, and
static and preview results keep the setting's per-magazine estimate.
