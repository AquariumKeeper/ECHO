# ADR 0067: explosions from thrown skills (Explosive Delivery)

Status: Done, 2026-12-11. Proposed 2026-12-10; R239 gave the readings, the owner made the calls, the engine is in, and the rows came
with `r242.candidate.1` (R242), adopted with `r243.candidate.1`.

## Context

| Talent | Text (pack) | On | Coverage |
| --- | --- | --- | --- |
| Explosive Delivery | Whenever you throw a skill, 1.5 seconds after landing, it creates an explosion damaging enemies within 5m. Damage scales with skill tier dealing 25-100% damage of a concussion grenade. At most once per skill. | the talent choice of 38 chest pieces | `unmodeled` |
| Perfect Explosive Delivery | The same, and: Afterwards explosions will occur every 5s. | Combustor | `unmodeled` |

Neither has a modifier or a rule, so a build with either plays as one with no chest talent.

ADR 0013 left the talent waiting on grenades (P04), since the pack had no grenade damage. It has had it since Toxic Delivery
(R38): the concussion grenade deals 2120 x the status tick skill curve x (1 + grenade and explosive damage), about 1,406,900 with no
bonuses. So the talent's explosion is about 351,700 to 1,406,900 a throw: at a skill used every 20 s, up to 70,000 DPS on each
enemy near it. If the Perfect's repeats are as large, they are up to 281,000 DPS while the skill stays out.

What fights have:
- **Skills as they're used:** each use's time, its window while it's out, and its impact where it has one. A use is of the enemy being
  shot or of the player; nothing says which skills are thrown, or where one lands.
- **Blasts** (`simulation.blasts`): a talent's damage to the enemies within a distance of the one an event is about, that enemy too
  with `onTarget` (Binary Trigger's). They go off with their event, from weapon hits and kills; none is delayed or repeats.
- **Standing in for distance:** the fight's distance to the enemy and the spacing between enemies, both the user's.

What fights would need: which skills are thrown and at whom, a blast from a skill's use, its delay, and the Perfect's repeats.

## Questions for the source (R239)

1. **Which skills count as thrown**, by skill: sticky bombs, chem launchers, seekers, fireflies, hives, turrets, traps, the decoy,
   drones, smart covers, the Remote Pulse, the shields.
2. **When and where:** what starts the 1.5 s (the throw, the landing, sticking to an enemy, arming), and whether the explosion is where
   the skill landed or where it is by then (a seeker or a drone moves; a detonated bomb is gone).
3. **How often:** "at most once per skill" against a use, a charge, a cluster's parts. Any cooldown?
4. **The Perfect's repeats:** what they run from and how long, and whether each is as large as the first.
5. **How much:** R47 reads the 25% to 100% as by skill tier, the later survey as by distance from the blast. Which, and how do they
   step (tier by tier, Overcharge)? Is the base the concussion grenade's own damage, with grenade and explosive damage, skill damage,
   or neither? Does it crit, and is there a falloff within the 5 m?
6. **Whose damage:** the player's, the skill's or the talent's? Does a kill count as a skill kill, do hits send skill hits, and does it
   count for Refactor's repair (R237 says talents' explosions probably don't)? Any status or stagger?
7. **PvP,** and the in-game checks for what the source can't settle.

## Readings (R239, ShadeTech)

From build 6644249, with 14 in-game checks; nothing is confirmed in game.

- **Thrown skills** are those that set a skill agent with one of eight tags: the four turrets, the six hives, the Explosive, Cluster and Mender
  Seekers, the Decoy, the Remote Pulse and the four traps. Sticky bombs, chem launchers, drones, fireflies, smart covers, shields, the other
  pulses, and the Airburst and Blackout Seekers don't count.
- **When and where:** 1.5 s after the skill is set, where it was set, whether or not it's still there. If that's within 3 m of the player,
  nothing explodes, repeats included; the game's text doesn't say so.
- **How often:** once a use, with 5 s between traps.
- **The Perfect:** again every 5 s after the first, at the same damage, where the skill is then, until it's gone.
- **How much:** the concussion grenade's damage, read as the skill is used, times 25% at skill tier 0 up to 100% at tier 6. An enemy within 1 m
  takes it in full, falling to half at 5 m (a straight line, assumed).
- **Whose:** the player's, as a blast: no skill's hit, no status, and a kill is neither the weapon's nor a skill's.

## The owner's calls, 2026-12-11

- **Skills are thrown at the enemy being shot,** so that enemy takes the explosion in full and the others by the fight's spacing. At a
  distance of 3 m or less nothing explodes.
- **Seekers explode at the enemy too,** though the source reads as if theirs is where they set off.
- **Overcharge stops at 100%.**

## Engine

`simulation.skillExplosions` (docs/PACK_SCHEMA_V2.md): one row a talent, naming the skills that set it off (as Overclock's agents are), the
stat it deals, its delay, reach and falloff, how near the player is too near, how often it repeats, and any lockout.

- **Which fights:** those with skills and talent triggers (so under enemy fire), as blasts need. Other fights, and static and preview
  results, don't play it, and say so where they can.
- **At a use** the damage is read in the state the skill is used in. A skill fights leave out (the Remote Pulse, the Shrapnel and Corrosive
  Traps) has no uses, so no explosions.
- **As it goes off,** it's around the enemy being shot then, even if that isn't the one it was thrown at: fights place enemies only by their spacing
  from each other. With nobody being shot, between a kill and the next arrival, it hits nobody.
- **A kill it makes** counts as a status's does, as a blast's.
- **Repeats** go on while the use's agent runs: its use's window, or the row's own life for it.
- **With no distance set** the enemy counts as more than 3 m away.

Left out: two skills thrown within 1.5 s sharing one place, a trap's explosion being at one of its mines, and any damage to the player.

## Plan

1. **Readings** (R239): answered.
2. **The owner's calls:** made.
3. **The engine:** in.
4. **Rows:** R242, adopted 2026-12-11 with `r243.candidate.1`. ShadeTech's figures reproduce.

## Consequences

A fight with skills, talent triggers and either talent deals more damage; no other fight changes. Still open with the owner (R242): how
long a trap's mine or a turret lasts for the Perfect's repeats (Overclock's figures stand in), whether Overcharge gives 112.5% (the
source may), and Atomize, which waits on R241's item 8.
