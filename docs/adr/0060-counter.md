# ADR 0060: Counter in fights

Status: Proposed, 2026-12-07, as a plan: R222's readings come first. With ADR 0059 waiting on R221's rows, the owner chose Counter
next (2026-12-07). It is the last of the survey's "cover, stance, reloads and swaps" group: it reacts to weapon swaps, which fights with
a weapon rotation already make.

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

## Decision

To come after R222: the owner's calls, then this ADR accepted.

## Plan

1. **Readings** (R222, readings only): sent as ShadeTech, with an addendum
   (`8f4123f`) correcting what the review found.
2. **The owner's calls** on what R222 leaves open, likely:
   - the group before a fight's first swap (none, as the source has it, or the setting);
   - the sidearm, if the source leaves it open;
   - where the setting stands: fights without a rotation, and static results.

   Then this ADR accepted.
3. **The engine:** the field the readings call for, a step-aside among them if the owner keeps the setting there.
4. **Rows:** the rows, the text and coverage of the talent and its setting, and figures. Then their adoption, recorded in the ledger.

## Consequences

Until the rows are adopted, fights read Counter's setting as today: the group set, the whole fight, or neither when unset. Once they
are, driven fights with a weapon rotation step through the groups at the rotation's swaps, and the result says where the setting still
stands.
