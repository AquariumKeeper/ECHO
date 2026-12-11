# ADR 0060: Counter in fights

Status: Accepted, 2026-12-07, on R222's readings (ShadeTech, `docs/reviews/R222_SOURCE_REVIEW.md`) and the owner's calls,
and done (R223's rows adopted 2026-12-07). Proposed the same day as a plan: with ADR 0059 waiting on R221's rows, the owner chose
Counter next (2026-12-07). It is the last of the survey's "cover, stance, reloads and swaps" group: it reacts to weapon swaps, which
fights with a weapon rotation already make.

## Context

The talent and what the pack does today:

| Talent | Text | Key | Today |
| --- | --- | --- | --- |
| Counter (holster, the Centurion Scabbard) | Swapping weapons gives these groups one by one, in order: 1. +20% rate of fire, +20% weapon damage; 2. +50% magazine size, +50% reload speed. A group lasts 12 s or until the next swap. Swapping to the sidearm doesn't trigger the next group | selector `counter_buff_group`, `offense` or `handling`: `offense` gates +20% `weapon_damage` and `rate_of_fire`, `handling` +50% `magazine_size_percent` and `reload_speed` | a setting; `complete` on R35 ("condition as an assumption input") |

The selector has no `default`: unset, it gives neither group; set, every result, fights included, holds that group for the whole
fight, which the setting's text calls "currently active after a weapon swap". No rule in `simulation.json` sets it, and no source
reading of the talent's script is on file; R35 compared only its parameters.

What fights have:
- **A weapon rotation** (ADR 0019): two weapons, the one selected and the rotation's other, any two of the primary, the secondary and the
  sidearm. A rotation swaps when the weapon in hand is empty or after a kill (`whenEmpty`, `afterKill`), and a shield may force one.
  Fights without a rotation never swap.
- **Swap events,** all at the swap's start: `swap` to gear and the weapon leaving, `swapped` to gear and the weapon drawn, and
  `swap_after_kill` to gear and the weapon leaving, within 10 s of that weapon's last kill. The swap's own time is read after
  them, so a bonus the swap ends speeds neither its holster nor its draw (ADR 0019, the owner's call on Unwavering).
- **What the bonuses touch:** a triggered rate of fire paces the next interval; a triggered reload time applies as each reload
  starts, after its own events (a swap's reload on arrival as it begins, R117); a triggered magazine size applies from the weapon's
  next fill (ADR 0025), so a larger magazine doesn't add rounds at once. A build with a `maxMagazine` stack cap refuses any driven
  magazine change (`buff-timing-unsupported`), which the handling group would be.
- **Trigger rules:** event rules (buff, stacks, ready) turn a key on and off, or count it; a key turned off has no value, so it
  matches no `requires`, as an unset selector doesn't. Phase rules (`magazine`, `distance`, `cycle`) set a selector to named values by
  magazine share, distance or time (True Patriot's colours). None steps through values one at each event. A buff's `cancelOn: swap`
  ends it at a swap.
- **The nearest shape** is `simulation.swapStacks` (ADR 0059, Busy Little Bee): a key started at a swap away from its weapon, after the
  swap's events, and held for a `duration`.
- **The sidearm** is a slot; it holds pistols and sawed-off shotguns, which carry `weapon_type_shotgun`, so the swap events' `weaponTags`
  filter can't name it.
- **Without a rotation,** a buff or status rule whose every gain is a swap event steps aside, and its key is the user's setting unless
  another rule drives it (ADR 0019, done 2026-11-15). A new field gets no step-aside of its own unless it is built with one. Fights
  without talent triggers, and static and preview results, keep the settings.

## Questions for the source (R222)

0. **A first reading** of Counter on build 6644249 (Y8S4): listeners, attributes, PvE values and timings, and any PvP values.
1. **The order:**
   - Does a group's running out (12 s) keep the order, so the next swap gives the other group, or start it again at group 1?
   - Is the order kept through a down, or leaving combat? What does a fight's first swap give?
2. **The sidearm:**
   - Does a swap to the sidearm end the running group ("until the next weapon swap"), keep it, or give the same group again?
   - Does the swap from the sidearm back give the next group?
   - Is "sidearm" the slot, or a weapon class?
3. **Timing:** does the group start at the swap's start or as the draw ends, and does it apply during the swap?
4. **The handling group:**
   - Does +50% magazine size add rounds to the drawn weapon at once, or only at its next reload? When the group ends, are rounds above
     the base magazine kept?
   - Does +50% reload speed reach a reload already running?
5. **Conditions:** does it need combat, or a hit, kill or anything besides the swap?
6. **Rows and checks:**
   - Rows you'd propose. The planner's likely shape is a new field: a cycle of values on a key, one at each swap (skipping swaps to
     the sidearm as the source says), each held 12 s or until the next swap, and the selector unset between them (no new value is
     needed: a driven key's off is no value).
   - Engine fields they'd need.
   - In-game checks where the source can't say.

## R222's readings

Answered in ShadeTech. Counter is `talent_exotic_holster_equalizer_counterpoise`; its script has one listener,
`WeaponChanged`, and counts a swap only when the weapon now in hand is in the primary or secondary slot.
- **Values:** as the pack has them (PvE +20% rate of fire and weapon damage, then +50% magazine size and reload speed, 12 s).
- **The order:** the groups alternate strictly, offense first. A group running out keeps the order, so the next counted swap gives
  the other group. Nothing in a fight resets it: downs, combat and respawns keep it (only a new start of the talent's script
  would, inferred).
- **The sidearm** is the slot, whatever weapon is in it. A swap to it does nothing: the running group carries on, on the sidearm too
  (inferred). The swap back gives the next group.
- **Timing:** the group starts at `WeaponChanged`; whether that is the swap's start or the draw's end is engine (in-game item 7). The
  bonuses are on the player.
- **The handling group** also refills the weapon just drawn at once, after its magazine bonus, so to the raised size (inferred). The
  pack and the tooltip don't say so. Whether rounds above the base survive the group's end is engine.
- **Conditions:** none besides the counted swap.
- **Proposed shape:** a cycle on `counter_buff_group`, stepping at swaps to the primary or secondary, each step held 12 s or until
  the next step, its place kept when a step runs out; handling's step refills the drawn weapon.

## Decision

The owner's calls, 2026-12-07, on what R222 leaves open:
1. **Before a fight's first counted swap, no group.** The first counted swap gives offense. The carry-over from swaps before the
   fight, which the source implies, is left out.
2. **Handling's refill is modelled:** entering handling fills the drawn weapon at once to its raised magazine size.
3. **Rounds above the base are kept until fired** when handling ends: the smaller size applies from the weapon's next fill, as every
   triggered magazine change does now. No new field.
4. **The setting stands where fights don't drive it:** fights with talent triggers and a weapon rotation drive the key; fights
   without a rotation, fights without talent triggers, and static and preview results keep the setting (as ADR 0019's swap talents).

So, in driven fights with a weapon rotation:
- each swap to the primary or secondary steps the cycle (offense, handling, offense, ...) at the swap's start, after the swap's own
  events (as Busy Little Bee's count is cashed in), so a `swap` or `swapped` rule reads the group before the step. The swap's start
  is the fights' moment for every swap event; whether the game's event comes then or as the draw ends is in-game item 7. The step
  holds 12 s or until the next step; a step running out leaves the key unset and keeps the cycle's place, as do downs and revives;
- a swap to the sidearm is not a step and ends nothing;
- entering handling refills the drawn weapon at the raised size. The fight holds the drawn weapon from the swap's start, so this is
  the triggered refill fights already make for the weapon in hand: it fills it to the magazine then, which reads the new group,
  and takes back a reload booked for its arrival. It fires no reload event (R222 leaves that open; ADR 0033's swap refill fires
  none either);
- a build with a `maxMagazine` stack cap still refuses the driven magazine change (`buff-timing-unsupported`), as now.

## Plan

1. **Readings** (R222, readings only): sent as ShadeTech, with an addendum
   (`8f4123f`) correcting what the review found.
2. **The owner's calls** (2026-12-07, above). This ADR is accepted.
3. **The engine:**
   - 3a. A swap cycle: a key stepped through named values, one at each swap whose drawn weapon's slot (the rotation's own two
     slots, never weapon tags) is listed, after the swap's events; each step held for a duration or until the next step, its place
     kept when a step runs out and through downs; stepping aside without a rotation or talent triggers, so the setting stands.
   - 3b. A refill of the drawn weapon on entering a value, after the step, as the fights' triggered refill (above).

   Both BUILT 2026-12-07 together as `simulation.swapCycles` (`{ talent, key, values, slots, duration, refill }`, PACK_SCHEMA_V2.md);
   the committed pack had no rows until R223's were adopted.
4. **Rows:** asked of ShadeTech as R223: Counter's rows, the setting's text and the talent's coverage, with figures. Then their
   adoption, recorded in the ledger. R223 went as ShadeTech. Answered in ShadeTech: `r223.candidate.1`,
   adopted 2026-12-07, with the row as asked, the setting's text and the talent's coverage `partial`; the modifiers and the game's text
   stay. ShadeTech's figures reproduce. The handoff leaves to the owner whether the refill should also show in the talent's text,
   against the game's own wording; it shows in the setting's text and the coverage. The owner's call (2026-12-09): it should show in
  the talent's text too. R231 asks ShadeTech for it, as ShadeTech. Answered in ShadeTech:
  `r231.candidate.1`, adopted 2026-12-09, adds the sentence to the talent's description, marked as inferred; nothing calculated
  moves.

## Consequences

Before the rows were adopted, fights read Counter's setting: the group set, the whole fight, or neither when unset. Since they
are, driven fights with a weapon rotation step through the groups at the rotation's swaps, and the result says where the setting still
stands.
