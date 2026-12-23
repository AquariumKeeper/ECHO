# ADR 0070: Striker Drone, Bombardier Drone, Shrapnel Trap and Corrosive Trap in fights

Status: Accepted, 2026-12-13. The owner chose it after ADR 0068, and made the four calls below on R250's readings (build 6644249).
The engine's two new fields are built (#625) and the rows are in from `r251.candidate.1` (R251). The traps' cooldowns (`lasts`, #627)
and the Bombardier's agent are in from `r252.candidate.1` (R252), and the owner's calls on it from `r253.candidate.1` (R253). Done.

## Context

Four damaging skills have previews but no fight rule, so every fight with skills on refuses a build carrying one
(`skill-rule-required`; SIMULATOR_COVERAGE_SURVEY.md, "Refused fights"). R131 (build 6615452) read all four and gave no rows: each rests on
something the source doesn't settle.

| Skill | What R131 read | What it left open |
| --- | --- | --- |
| Striker Drone | one bullet of `damage` at 950 RPM on one target, no splash or status, in bursts from two random ranges on unnamed pins (1 to 4, and 0.1 to 0.5) | whether those are burst and pause seconds; the Assault Turret's analogous pins didn't match its in-game cycle |
| Bombardier Drone | one run, then the drone dies: up to `deployable_capacity` bombs (at least 3), 4.5 m apart, each landing 0.5 s after its drop, full damage within half the radius and half at the radius; the drone flies at about 12 m/s (about 0.375 s between bombs, inferred) | how many bombs reach one enemy, and at what share, is where it stands on the line |
| Shrapnel Trap | 0.6 s after landing, each hostile within 4.4 m (3.3 m in cover) gets max(1, skill tier) mines stuck to it, each blasting 1.0 to 1.3 s later for full `damage` in 1 m, no bleed; the rest are ground mines in rings within about 4 m, firing when an enemy comes within `radius_meters` (after 2 s arming) and putting a bleed on | whether the stuck mines are held to the capacity; which ground mines an enemy meets |
| Corrosive Trap | 8 or more mines on rings out to about 9 m; each starts a cloud when an enemy comes within the cloud radius; the cloud lasts 8 s and deals `damage` every 2 s to each enemy in it, no status | which mines an enemy sets off; 4 or 5 ticks a cloud; whether it reaches health (its rule names no health resource, where others say armor-only) |

Fights already have the pieces near each: agents firing at the enemy being shot at an assumed rate (the Assault Turret's
`assumed_burst_cycle_dps`), impacts at an assumed interval (the Artillery Turret's `assumed_shell_interval_seconds`), areas with full and
edge shares on the `enemySpacing` line (ADR 0013, 0016), and clouds that land on the enemy being shot (ADR 0024).

## Proposal

Each skill lands on, or fights, the enemy being shot, as ADR 0024's clouds do. Others reach it only through the spacing line. Where the
source leaves a number open, the owner chooses it, the pack carries it as an assumed output, and the result's note names it.

1. **Striker Drone:** an agent's rate, as the Assault Turret's, while its duration lasts: `damage` × 950 / 60 × a duty share. The share is
   the owner's call: the pins read as seconds (2.5 s bursts, 0.3 s pauses, 89%), continuous fire (an upper bound), or the Assault
   Turret's observed cycle.
2. **Bombardier Drone:** one run a use, its bombs falling along a line through the enemy being shot, at an assumed interval. Which bombs
   reach it, and at what share, follows from where the run is centred (the owner's call: on the enemy, or at the run's middle) and the
   area's full and edge shares. Other enemies on the spacing line take what reaches them.
3. **Shrapnel Trap:** the stuck mines only: max(1, skill tier) mines on each enemy within 4.4 m of the enemy being shot, each a full blast
   1.0 to 1.3 s after the landing (the owner's call on a fixed delay). The ground mines meet nobody, as enemies don't walk; the note says so.
4. **Corrosive Trap:** one cloud a use, on the enemy being shot, as the Gas Bomber's: `damage` every 2 s for its duration to each enemy
   within the cloud radius. The tick count (4 or 5) and whether it reaches health are R250's or the owner's.

## R250's readings

- **Striker Drone:** it fires for U(1, 4) s and aims for U(0.1, 0.5) s, so 89% of its time on average, and keeps its target until that
  dies. Its cooldown starts at its end (death, duration or cancel). A "Shooting" duration modifier has unnamed pins.
- **Bombardier Drone:** the player aims the run. Its bombs (3 + tier, `deployable_capacity`) fall on points 4.5 m apart, 0.375 s apart at
  12 m/s, each blasting 0.5 s after its drop: full damage within half the radius, half at the radius. One enemy takes 2.0 bombs' worth
  where a middle bomb lands on it, 1.5 at an end (at the base 4.5 m radius). The drone dies 0.75 s after its last drop, and the
  cooldown starts then.
- **Shrapnel Trap:** no cap holds the stuck mines. Each blasts 1 + U(0, 0.3) s after sticking, which is 0.6 s after the landing: 1.6 to
  1.9 s after it. A 1 m blast reaches others within 1 m. Ground mines take the rest, in a layout the source doesn't settle.
- **Corrosive Trap:** a cloud ticks 4 times (0, 2, 4 and 6 s), on health and armor (the schema's default); an enemy that leaves stops
  ticking, and overlapping clouds run one instance.

## The owner's calls (2026-12-13)

1. **Striker Drone:** `damage` × 950 / 60 × 0.89 for `duration_seconds`; the cooldown starts at its end. The "Shooting" modifier stays
   an in-game check.
2. **Bombardier Drone:** the run is centred on the enemy being shot, a bomb landing on it. Bombs fall 4.5 m apart along the spacing
   line, 0.375 s apart, each 0.5 s after its drop, and the drone's end 0.75 s after the last drop starts the cooldown. The engine works
   out each bomb's reach by its distance (`impactSpacing`, new).
3. **Shrapnel Trap:** stuck mines only. Each enemy within 4.4 m of the enemy being shot gets max(1, tier) mines, blasting at a fixed
   1.75 s after the landing, full damage in 1 m; no capacity cap. Ground mines meet nobody, and the note says so. The engine lands a
   use's impacts on each enemy in reach (`impactsWithin`, new).
4. **Corrosive Trap:** one cloud a use on the enemy being shot, 4 ticks every 2 s from its landing, on health and armor, with the fields
   fights already have. The existing in-game check stays.

## Plan

1. **Readings** (R250): what build 6644249 changes; anything that settles the open points above.
2. **The owner's calls.**
3. **The engine:** only where no field fits. Built 2026-12-13: `impactSpacing` (impacts along the line, each reaching by its distance
   from where it lands) and `impactsWithin` (a use's impacts on each enemy within a radius of the enemy being shot), and an
   `impactDelay` beside a cooldown from the use's end where its `endDelay` covers it (PACK_SCHEMA_V2.md).
4. **Rows** from ShadeTech, with figures; the survey's refusal row closes. Done: `r251.candidate.1`, adopted 2026-12-13, its figures
   reproduced in tests.
5. **The traps' cooldowns** (below): an engine field, then the two trap rows on it. The field is built 2026-12-13: `lasts` names the
   output with the seconds a use stays out, and with a cooldown from its end the use ends `endDelay` after the later of that and its
   last impact (PACK_SCHEMA_V2.md). Done: `r252.candidate.1`, adopted 2026-12-14, with the Bombardier's agent; its figures reproduced
   in tests.

## R252 (2026-12-14)

- **The traps:** both rules on `lasts` `duration_seconds`, `cooldownFromEnd`, `endDelay` 2: a Shrapnel use every 122 s and a Corrosive
  every 152 s at no bonuses. The Corrosive never ends sooner in the planner's fights. The Shrapnel does when its stuck mines take its
  whole capacity (3 enemies in reach at tier 6): the trap then dies about 2.6 s after landing. The row keeps the duration. This corrects
  R250, which read that 2 s as the ground mines' delay.
- **The Bombardier's agent:** `seconds` 1 in both Overclock rows, its base run of 3 bombs from the first landing. It undercounts a
  bigger run: 3.25 s at tier 6. With #628 an agent with no `seconds` follows the run.

## The owner's calls on R252 (2026-12-14)

8. **The Bombardier's agent follows its run:** no `seconds`, so it lives from the first landing to the drone's death (#628): 1 s at
   base, 3.25 s at tier 6. ShadeTech is asked for the row.
9. **The Shrapnel Trap's early end is modelled:** when its stuck mines, max(1, tier) on each enemy in reach, take its whole
   `deployable_capacity`, the trap dies 2 s after the stick pass, about 2.6 s after the use, and its cooldown starts then. The engine
   has `capacity` and `fullEnd` for it (PACK_SCHEMA_V2.md); ShadeTech is asked for the row. Who is in reach is read as the mines land
   (1.75 s), not at the stick pass (0.6 s).

Both are in from `r253.candidate.1` (R253), adopted 2026-12-14, its figures reproduced in tests. The source's count is the planner's
(max(1, tier) on each enemy found, uncapped). Two differences stay: the source searches 4.4 m from where the trap lands, fights from the
enemy being shot, and a quick throw searches a cone from the player instead, which fights don't play.

## The owner's calls on R251 (2026-12-13)

5. **The Corrosive Trap's ticks follow its cloud's duration:** ceil(`cloud_duration_seconds` / 2), 4 at the base 8 s as called, 12 at tier 6,
   as the cloud's script ticks over the tier-scaled duration. An in-game check is listed.
6. **The traps' cooldowns:** R251's rows start them at the use, as the other trap and seeker rows do. The source starts them at the trap's
   end, which with untriggered mines is its duration plus 2 s (a Shrapnel use every 122 s, not 60 s; a Corrosive every 152 s, not 70 s, at
   no bonuses). 60 s fights don't change. The owner's call: adopt the rows now, then build a field for a cooldown from the end of a window
   plus a delay, beside an `impactDelay`, and ask ShadeTech for the two trap rows on it.
7. **The Bombardier and Overclock:** Overclock's note says the Bombardier's drone life wasn't read; R250 read it (the run, then 0.75 s).
   ShadeTech is asked for a `skillAgents` row for it and the note's fix (R252). The run's length grows with its bombs, so since
   2026-12-14 an agent with no `seconds` on a use with no window whose cooldown runs from its end lives to that end: the row needs
   no fixed life.

## Consequences

Builds with these skills fight instead of refusing. Each result names the assumptions it rests on. No frozen build moves unless it
carries one of the four skills.
