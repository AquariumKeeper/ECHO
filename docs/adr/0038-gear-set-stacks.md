# ADR 0038: Gear sets' own stacks in fights

Status: Accepted, 2026-11-24; readings in (R169); the first three sets' engine parts built; all four sets' rows adopted (`r172.candidate.1`). The later sets are next, Hunter's Fury and Virtuoso first (ADR 0039, done), then Breaking Point (ADR 0040, done), and True Patriot (ADR 0041, done). The owner chose it from the coverage survey's refresh (SIMULATOR_COVERAGE_SURVEY.md,
item 6): Striker's Battlegear first. Striker's needs no call; the owner's calls on the others are below.

## Context

A set's four-piece bonus often grows with stacks or runs in windows. In fights most of these stay the user's setting, off by default,
so before this ADR a Striker's Battlegear fight had no Striker stacks unless the user set them. The rules of `simulation.json` drive only Hackstep's,
Headache's and Apex Protocol's. No ADR decided this for the others but Umbra and Future Initiative (ADR 0021).

This ADR takes the sets in stages, by what fights already have. First:

| Set | What the pack says | What fights have |
|---|---|---|
| Striker's Battlegear (`striker_stacks`) | +0.65% amplified weapon damage a stack (0.9% with Risk Management), from weapon hits, up to 100 (200 with Press the Advantage). Loses 1 a second up to 50, 2 from 51 to 100, 3 above | hits (`hit`, `hit_pellet`), stacks with one loss rate that starts after a pause (`duration`, `refresh`, `decay`), a fixed `max` |
| Tipping Scales (`tipping_scales_stacks`) | +0.5% Weapon Handling and +5% Critical Hit Damage (8% with Snowball) a stack, from shots, up to 50 (75 with Sustainability). Loses 6 a second while not shooting, none while an enemy is Suppressed | shots, the same stacks; no suppression |
| Heartbreaker (`heartbreaker_stacks`) | headshots pulse for 5 s; hits on a pulsed enemy add and refresh a stack of +1% bonus armor (2% with Cold) and +1.1% amplified weapon damage to pulsed enemies, 5 s, up to 50 (100 with Max BPM). Loses 2 a second | headshots, `target_pulsed` on the enemy being shot (the Achilles Pulse's mark, ADR 0036), bonus armor that follows the state (ADR 0020) |
| Eclipse Protocol's Symptom Aggravator (`target_status_affected`) | +30% amplified weapon and skill damage to a target with a status | Pressure Point's `status` rows read "any status" on the target |

What doesn't fit yet, from the pack's words:
- **A cap that depends on a talent:** a rule's `max` is fixed (`maxMagazine` sizes one from the magazine, for weapon talents). The sets'
  formulas already clamp at the talent's cap, so a fixed `max` at the highest gives the right bonus per stack and errs only in stacks
  above the cap putting off the loss: a possible fallback.
- **A loss that depends on the count, starts at once, or runs while gaining:** `decay` needs a `duration` and `refresh`, so the first
  stack goes one step after a pause from the last gain.
- **A stacks gain while the enemy is pulsed:** `whileKey` is refused on `stacks` rules, and `target_pulsed` is no trigger's key.
- **Two drivers of `target_pulsed`:** a headshot's 5 s mark on the enemy fits a `buff` on `headshot` (a per-enemy mark, ADR 0011), but the
  Achilles Pulse's zones hold that key, and a pack with both is invalid.
- **Symptom Aggravator, if its check leaves a status out:** `anyStatusExcept` doesn't go on a `status` rule.

Limits that stay whatever the rows: a skill keeps what it read as it deployed unless it reads live, so a skill putting its own status on
doesn't amplify itself, and talent burn, bleed and poison ticks don't read either multiplier.

## Questions for the source (R169)

1. **What gains:** for each set, the event (a hit by a projectile, a pellet, or a shot; on the enemy or anything; weapons only; with the
   set's weapon only), how many a shot, and whether the gain is at once.
2. **What's lost:** the loss's rate, when it starts (at once, steadily, or after a pause from the last gain), its tick, what stops it, and
   whether it runs while gaining.
3. **Caps,** and what the chest and backpack talents change. Whether stacks above a cap go as a talent is lost isn't a fight's question.
4. **What clears them:** a kill, a reload, a swap, going down, the end of combat.
5. **Heartbreaker** (R162 read its pulse: its own, `PulsedByGroup`, not a status, with an Achilles mark counting): the pulse's time and
   refresh, a killing headshot, whether the hit that pulses gains, whether one count feeds the bonus armor and the damage, whether a scan
   pulse is the same state, and whether a gain refills spent bonus armor and what a loss takes of it.
6. **Eclipse:** which statuses count (its check's list, as Chemical Agent's has one), and whether the spread or a skill's status counts.
7. **The multipliers:** whether the stacks' damage amplifies as the pack has it, and what it reaches (weapon hits, skills, statuses).
8. **Rows:** what fits existing fields, and which fields the engine would need.

### R169's readings

R169 (ShadeTech, R169_SOURCE_REVIEW.md), read from the source without running it:

| | Striker's Gamble | Throttle Control | Heartstopper |
|---|---|---|---|
| Gain | +1 a projectile's damage event (each pellet) on a living enemy, any weapon | +5 as firing starts and +5 each second of it, by time: not shots, not hits | +1 a shot of the weapon in hand that hits an enemy the player has pulsed |
| Loss | every second, always: 1 up to 50, 2 up to 100, 3 above, by the count at the tick | 6 a second from 1 s after firing stops; none while a hostile within 100 m is suppressed | 2 every second, always |
| Cap | 100 (200 with Press the Advantage) | 50 (75 with Sustainability) | 50 (100 with Max BPM) |

- **No stack has a time of its own,** no gain refreshes anything, and nothing clears any of the three: no kill, reload, swap or downing.
- **A shot reads the stacks before its own gain,** and the hit that kills adds none to Striker's (both inferred).
- **Heartstopper:** a headshot by any weapon pulses for 5 s, each again. The gain needs the player's own pulse (an Achilles mark counts,
  inferred), the damage the group's. One count feeds the damage and the bonus armor, and each change takes the whole bonus armor off and
  puts the new whole on; whether that refills what was spent isn't in the data. Nor is whether the pulsing shot gains.
- **Symptom Aggravator:** any status on the target, from anyone, with no list (ensnared counts), on every kind of damage; ticks and
  talent damage stay open, as R129 left them.
- **The multipliers match the pack's.**
- **The other sets** (Breaking Point, Hunter's Fury, True Patriot, Virtuoso, Concentrated Company) have a first reading in R169's §6.
- Thirteen in-game checks.

### What each needs

- **Striker's:** a loss that always runs, its rate by the count, and a cap raised by a talent. Built (below). `hit_pellet` is its gain.
- **Symptom Aggravator:** nothing: a `status` rule on any status, as Pressure Point's. Its key is then Pressure Point's too, as rows of
  two talents may be.
- **Throttle Control:** a gain by seconds of firing, and a loss that waits for firing to stop. Suppression isn't in fights, so it always loses.
- **Heartstopper:** a gain gated on the player's pulse, and a headshot as a second driver of `target_pulsed`.

## Decision

The owner's calls (2026-11-24), each the recommendation:
1. **Throttle Control counts firing as continuous:** shots no further apart than a second are one stretch, 5 at its start and 5 a
   second, the same for every weapon. ShadeTech found that weapons under 60 RPM then gain nothing (R171), and the owner chose (2026-11-24) that a
   weapon's fire interval counts instead where it's longer than a second, with the loss waiting for it.
2. **Heartstopper's bonus armor isn't refilled:** a new stack adds only its own share and a lost one takes only its share. The question
   put to the owner said this is how bonus armor that follows a state works (ADR 0020), but there a fall keeps what's left up to the new
   amount. Built as the words have it: with 10 stacks' worth spent to 4, two stacks lost and gained back leave 4, where ADR 0020's fall would leave 6. Told of
   the difference, the owner kept it as built (2026-11-25).
3. **The pulsing headshot gains no stack:** the enemy counts as pulsed from the next shot on.

## Plan

1. **Readings** (R169, readings only), sent 2026-11-24 (ShadeTech), answered the same day (`eedbba6`).
2. **The engine's fields,** a set at a time, with the owner's calls:
   - **2a, built** (2026-11-24): `loss` with `lossEvery`, and `maxWith` (PACK_SCHEMA_V2.md). Tested on a Striker's test row over the
     committed pack, against a count kept apart from the engine on the fight's own shots. Striker's row uses both.
   - **2b, built** (2026-11-24): `firingEvery` (PACK_SCHEMA_V2.md), Throttle Control's gain by seconds of firing, with its loss from the
     last shot. Tested the same way on a test row.
   - **2c, built** (2026-11-24): `whileKey` on stacks rules, a zones key shared with a buff on each enemy, and a fall of the state's bonus
     armor taking the lost stacks' shares in a fight whose losing stacks carry bonus armor. Tested on test rows: mean stacks, and the
     time armor breaks under fire, equal a replay of the fight's own events. Heartstopper's rows use all three.
3. **Rows:** Striker's and Symptom Aggravator's (R170, sent 2026-11-24, ShadeTech, answered `1358a4d`), adopted as
   `r170.candidate.1`. Throttle Control's (R171, sent 2026-11-24, ShadeTech, answered `91c68bf`),
   adopted as `r171.candidate.1`. Heartstopper's (R172, sent 2026-11-24, ShadeTech,
   answered `d6f19ee`), adopted as `r172.candidate.1`. Results for builds with these sets move by design, recorded in the ledger.
4. **The later sets** of the survey's table, by the same steps: Hunter's Fury and Virtuoso in ADR 0039.

## Simplifications

- **The loss's seconds** are the fight's own: the game's clock starts as the set is put on, at no particular point of a second.
- **Throttle Control's gains** come at the shot that reaches their second, so up to a shot's interval late, and a second that ends between
  the last shot and the game's end of firing gives none. Its loss runs from the last shot, or the end of a longer fire interval. Suppression isn't in fights, so it always loses.
- **Symptom Aggravator** doesn't reach the burn, bleed and poison ticks that weapons and talents apply, nor Toxic Delivery (open in the source, as R129).
  A skill's own burn or bleed takes it with skill damage, and talent damage sized from weapon damage (Plague of the Outcasts, Regicide,
  Afterburn) takes it through weapon damage. The pack's text says so from R171.
- **A skill reads the enemy being shot,** as it deploys unless it reads live. Every enemy its area or targets reach takes that one amount, with a
  status of its own or not.
- **Corrected 2026-12-22** (ShadeTech's `scorpio-eagle.candidate.1`): Heartstopper gains a stack for each pellet that hits a pulsed enemy, not each shot.
- **The killing hit** gains a Striker's stack, as `hit_pellet` fires on it, and a Heartstopper's on a pulsed enemy.
- **Every fall of the state's bonus armor** in a Heartstopper fight under fire takes its difference from what's left, Reactant's or Bloodsucker's end too,
  since fights don't tell one fall from another. With nothing left, a lost stack takes nothing and the stack gained back adds its share.
- **Heartstopper's pulse uptime** in results counts the headshots' pulse, not an Achilles mark's.
- **Scanner, Remote and Tactician pulses** step aside in fights (ADR 0022), so they open no gain. A pulse the user sets on opens none
  either; it holds on every enemy throughout, and the result says so.
- **Stacks start at 0** as a fight starts, as every driven stack does.

## Consequences

- A fight with talent triggers and one of these sets no longer reads the user's setting for its stacks, once its row is in, as talents that fights
  drive don't. The setting still holds in other fights and outside fights.
- Two frozen builds carry one: striker-rifle (Striker's Battlegear, four pieces) and shotgun-close (Heartbreaker, four pieces). Their
  `buffs` runs in the frozen-build comparison move by design, recorded in the ledger: striker-rifle's with R170, shotgun-close's with R172; their other driven runs stay refused
  for other reasons, and fights without talent triggers don't move. The baseline fixtures, all undriven, stay as they are.
