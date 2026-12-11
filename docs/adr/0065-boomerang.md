# ADR 0065: rounds returned by critical hits (Boomerang)

Status: Done, 2026-12-10: driven since r235's rows (R235), adopted with `r236.candidate.1` on the engine of #592. Accepted 2026-12-09 on
R233's readings (ShadeTech) and the owner's calls. Proposed the same day as a plan.
Found while planning ADR 0064: fights refuse every Boomerang build with a critical hit chance, which the coverage survey's sweeps
missed by running at 0%. The owner chose to plan it at once (2026-12-09), beside ADR 0063's and ADR 0064's readings (R230, R232).
R233 asked for the source's readings first.

## Context

The talents and what the pack does today:

| Talent | Where | Text (pack) | Static modifiers | Coverage |
| --- | --- | --- | --- | --- |
| Boomerang | a rifle talent pool (16 rifles, primary and secondary) | critical hits have a 50% chance to return the bullet to the magazine; if one is, the next shot gains 40% increased damage | `practical_rounds_returned_per_shot` 0.5 x hit rate x crit chance; `practical_shot_damage_bonus` 0.4 x 0.5 x hit rate x crit chance | `complete` |
| Perfect Boomerang | The Virginian | the same at 75% and 50% | the same with 0.75 and 0.5 | `complete` |

Neither modifier has a `requires`, so both stats are above 0 whenever the build's critical hit chance is. Fights refuse any build
where either stat isn't 0 (`shot-mechanic-unsupported`): with a crit chance, a Boomerang build gets no fight at all, driven or not,
whatever its settings. Checked 2026-12-09 with the CLI: an M16A2 with Boomerang and a crit-chance roll, and The Virginian with one,
are both refused; without the roll both run. The 2026-11-24 and 2026-12-04 sweeps (SIMULATOR_COVERAGE_SURVEY.md) used builds without
critical hit chance, so neither listed it. No frozen build carries either talent.

What fights have:
- **Critical hits:** each landed bullet rolls its crit; `crit` (and `crit_pellet`) events; a rule's `chance` rolls once a firing
  (Salvage's 70% and 85%, ADR 0023).
- **The magazine:** fights count rounds per weapon; `refill` fills a magazine whole (Salvage); `rounds` holds special rounds (ADR
  0043). **Nothing gives back one round.**
- **A next-shot bonus:** a buff spent by `consumeOn` on the next shot or hit, with a modifier on its key (Binary Trigger's armed
  shot, ADR 0062, spent on `hit`).

Lucky Shot ("missed shots from cover have a 100% chance to return to the magazine") would need the same return, from misses in
cover; today only its magazine bonus is modelled. It is noted here, not planned.

## Questions for the source (R233)

1. **The return:** is the roll per critical bullet, on every critical hit (killing ones, hits on armor, on a shield, on a weakpoint)?
   Does the round go back at once, into the magazine of the weapon that fired, and can it take the magazine above its size? With the
   magazine's last round, does a return stop the reload?
2. **The next shot:** "40% increased damage": in which bracket (weapon damage beside the others, or amplified on its own)? The next
   shot fired, so a miss spends it, or the next hit? Do two returns before it stack, renew, or do nothing? Is it kept through a
   reload, a swap or leaving combat? Can the bonus shot's own crit return again?
3. **Whose shots:** the Boomerang weapon's own bullets only? Not turrets', a holstered weapon's or skills'?
4. **Both:** the PvE values against the pack's (50% and 40%, 75% and 50%), and anything that differs in PvP.
5. **Lucky Shot, if cheap:** what counts as a missed shot from cover, and whether its return is the same as Boomerang's.
6. **In-game checks** for what the source can't settle. The planner's checklist already asks how long a magazine lasts.

## R233's readings

Answered 2026-12-09 in ShadeTech (`docs/reviews/R233_SOURCE_REVIEW.md`). In short, **(inf)** marking ShadeTech's
inferences:
- **Values:** the PvE values match the pack: 50% and 40%, the Perfect 75% and 50%. PvP lowers the chance to 40% and raises the bonus to
  45% (the Perfect 50% and 50%); the pack has PvE only.
- **Hard-coded:** all four talents, Lucky Shot's included, have no rules, no skill script and no settings block. Only attributes that
  no formula reads, so the return, the roll, the bonus's bracket and when it ends are game code. The data settles the values alone.
- **An unused script** (`talent_skillscript_rifle_crit_return_buffed_bullet`) gives one round back into the current magazine, not while
  reloading, with +50% weapon damage spent at the next damage dealt and cleared at a reload's start or on leaving combat. Nothing runs
  it, it has no crit test and its chance always passes, so it isn't the live talent **(inf)**.
- **The design note** (not game text): the bonus lasts some seconds and is lost on a reload, a swap or leaving combat. No duration
  attribute exists.
- **Whose shots:** each talent is active only with its weapon in hand **(inf)**; turrets' and skills' crits aren't settled.
- **The cap:** a round is fired before its hit, so a return brings the magazine back at most to where it was before that shot, except
  across a refill **(inf)**.
- **Lucky Shot:** "missed" and "from cover" aren't defined in the data; its row can stay magazine-only.
- **Twelve in-game checks** cover what the source can't.

## Decision

The owner's calls (2026-12-09):
1. **The bonus on its own:** the shot after a return deals x1.4 (x1.5 for the Perfect), multiplying the shot's damage as the pack's
   static estimate already does (`practical_shot_damage_bonus`), so static and fight results agree. In-game item 4 checks it.
2. **The next shot spends it:** the text's reading, so a miss spends it for nothing (`consumeOn: shot`).
3. **Back at once, no reload:** every critical hit rolls, kills, armor and weak points included. A returned round goes back at the hit
   into the firing weapon's magazine, never above its size, so a crit on the magazine's last round stops the reload from empty.
4. **One bonus, renewed; a reload or a swap ends it:** a second return before the bonus shot renews it and never stacks; the bonus
   shot's own crit can return again. A reload's start or a swap away clears a bonus waiting to be spent. There is no timer: fights
   have no leaving combat, and the data has no duration.

So, in driven fights: each landed critical bullet of the Boomerang weapon rolls 50% (75%); a success puts one round back in that
weapon's magazine at once, up to its size, and sets the bonus; the next shot fired takes x1.4 (x1.5) and spends it; a reload's start or
a swap away clears it. Other weapons', turrets' and skills' crits return nothing. The static modifiers are gated to static results
(`fight_context`, ADR 0023), so fights stop refusing; static and preview results keep their averages.

## Plan

1. **Readings** (R233): sent as ShadeTech; answered in `896f2bc`.
2. **The owner's calls:** made 2026-12-09, above.
3. **The engine,** one stage (built 2026-12-09, as the `grant` kind `magazine_round` in docs/PACK_SCHEMA_V2.md):
   - a rule giving back one round to the firing weapon's magazine, never above its size, on its critical hits with the rule's chance
     (a new field: no rule returns a single round today). The return lands at the hit, before the fight decides on a reload, so the
     last round's crit stops the reload;
   - with it, a key set by the return, renewed not stacked, spent by the next shot (`consumeOn: shot`) and cleared at a reload's start
     or a swap (`resetOn`), carrying the bonus.
4. **Rows:** asked in R235 (ShadeTech), delivered as `r235.candidate.1` and adopted 2026-12-10 with `r236.candidate.1`,
   recorded in the ledger ("Boomerang's returned round in fights"). ShadeTech's figures reproduce (BoomerangRowsTests).

## Consequences

Until the rows are adopted, fights refuse a Boomerang build with any critical hit chance, as today. Once they are, driven fights
roll each critical hit's return, give the next shot its bonus, and lose a waiting bonus at a reload or a swap; static and preview
results keep their averages. Lucky Shot stays magazine-only.
