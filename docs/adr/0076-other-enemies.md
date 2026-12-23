# ADR 0076: What happens to other enemies, heard and reached

Status: Accepted, 2026-12-21, on R270's readings and the owner's calls below. Proposed 2026-12-20: the owner chose it after body parts (ADR 0074) and enemy status resistance (ADR 0075), whose rows are
out with ShadeTech (R268, R269). The partial-talents survey (#654) ranked it third.

## Context

Fights hold several enemies (ADRs 0008 and 0013), and many effects already reach enemies other than the one being shot: blasts,
skills' areas and clouds, control areas, spreads, pass-ons, copies, traps and marks. But the player's rules hear only what happens to
the enemy being shot, and several talents' effects start only from it. The talents' coverage names the gap:

| Talent | What the source does | What fights do |
| --- | --- | --- |
| Shock and Awe (and Perfect) | hears any status the player or an owned agent puts on any enemy (R212) | hears the enemy being shot |
| Galvanize (and Perfect) | hears the player's Blind, Ensnare, Confuse or Shock on any hostile; armor to friendlies within 20 m of that enemy (R212) | hears the enemy being shot, at the fight's distance |
| Wicked (and Perfect) | Shock and Awe's listener is Wicked's (R212) | hears the enemy being shot |
| Tech Support (and Perfect), Skilled (and Perfect) | hears a listed skill's, an owned agent's or a shield ricochet's kill or down of any hostile (R212) | hears a skill's kill of the enemy being shot |
| Spontaneous Combustion, Flashpoint | rolls for statuses put on any enemy, and for each enemy a Pulse pulses (R192) | rolls for the enemy being shot; no pulses |
| Chain Combustion | spreads from the Incinerator Turret's burn on any enemy (R194) | spreads from the enemy being shot |
| Afterburn | each weapon hit stacks on that enemy; a reload detonates them | one count, on the enemy being shot |
| Veer Override | at full Apex Engine stacks, every enemy the listed skills damage is marked (R224) | marks the enemy being shot |
| Chemical Agent | a stack a second for each affected enemy within 25 m (R115) | counts the enemy being shot's status |

Three kinds of change would close most of these:
1. **Hearing:** events that already happen to other enemies (a status newly on one, a skill's kill of one) reach the player's rules,
   as they do for the enemy being shot.
2. **Starting from them:** rolls and spreads that start from a status on another enemy (Spontaneous Combustion's burn, Chain
   Combustion's spread) start there too.
3. **Holding on them:** stacks and marks held by each enemy (Afterburn's, Veer Override's) and counts over every enemy (Chemical
   Agent's).

## Questions for the source (R270)

- **Which listeners hear any enemy:** for each talent with rules on `status_applied`, `skill_kill` or `kill` (Wicked, Shock and Awe,
  Galvanize, Spontaneous Combustion, Skilled, Tech Support, Ignited, Outsider, Preservation, Salvage), whether its listener hears the
  event on any hostile or only on the player's target, and with what range.
- **Whose statuses:** whether a status counts as the player's when it reaches an enemy by a spread (Creeping Death, Chain
  Combustion), a pass-on (Indirect Transmission), a copy (Rule Them All), a talent's own burn (Spontaneous Combustion), a blast, a
  trap or a skill's area or cloud; and whether a status that goes on several enemies at once reports once or once each.
- **Afterburn:** whether its stacks are held by each enemy, whether a reload detonates every enemy's stacks or only the target's, and
  with what range.
- **Chemical Agent:** what "affected" means (any status, from anyone, or the player's), and whether the 25 m is from the player.
- **Veer Override:** whether each enemy a listed skill's area damages is marked once a hit or once a use, and the range.

## What the source says (R270)

Read from build 6691917 (ShadeTech's R270_SOURCE_REVIEW.md, `9ee5310`). Readings only; nothing is runtime-verified. **(inf)** marks
an inference.

- **Every listener asked about hears any hostile.** None tests for the enemy being shot. Only Galvanize has a range: it helps friendlies
  within 20 m (Perfect 30 m) of the affected enemy, so the enemy's distance from the player decides.
- **Whose statuses:** those reaching an enemy by a spread, a pass-on, a copy, a talent's own burn or a trap name the player, so they
  count. A skill's area or cloud counts for Wicked and Shock and Awe, whoever of the player and their agents put it on. Which skills'
  statuses reach Galvanize and Spontaneous Combustion depends on the skill: Shock Trap, Blinder Firefly and Blackout Seeker do, the
  Banshee does (inf), and the EMP pulse and the Chem Launcher's foam aren't settled.
- **Several enemies at once report once for each (inf).** For Wicked, Shock and Awe and Galvanize it changes nothing (the same timer
  restarts); Spontaneous Combustion rolls for each. Whether a status put on again reports is still open (R59).
- **Spontaneous Combustion's** 0.5 s block, which stops its burns from starting the debuff, is one for the whole fight.
- **Skill kills:** Skilled and Tech Support hear a listed skill's, an owned agent's or a ricochet's kill of any hostile, with no range.
- **Afterburn:** each enemy holds its own stacks, up to the maximum. A pellet or a piercing round that damages another enemy stacks there; a
  blast doesn't (inf). 0.5 s after a reload starts, every marked enemy takes its own stacks' damage, with no range, all at one damage
  value: the player's last counted hit's. Stacks don't expire.
- **Veer Override:** each enemy a listed skill damages is marked for 10 s, at any range, and a hit on a marked enemy doesn't renew it
  (inf).
- **Chemical Agent:** a stack a second for each living enemy within 25 m of the player with a Burn, Bleed, Shock, Disrupt, Poison, Blind
  or Disorient on it, from anyone. An enemy counts once however many it has; Ensnare doesn't count.
- **Kills by a blast, the detonation or a tick** (ADR 0013's point 3): the source splits listeners by filter, not by weapon and gear.
  Outsider, Ignited, Preservation and Salvage have no filter, so they hear all three. Head Scratcher, Thunder Strike and Immobilize take
  physical damage, so they hear Afterburn's detonation. The other weapon talents hear none, but for five the files don't settle (Regicide,
  Unnerve, Pakhan, Precision Strike and Pummel). All of it assumes the game credits such a kill to the player, which needs an in-game
  check.

## The design

- **Hearing (stage 1):** a rule with `anyEnemy` also hears a status newly on another enemy as `status_applied`, naming its status (ADR
  0055), with that enemy's distance for the rule's range (Galvanize), and a skill's impact killing another enemy as `skill_kill`. A
  rule without the field hears what it did, so no result moves until the rows set it.
  Each happens once for each enemy (R270, inf).
- **Starting from them (stage 2):** Spontaneous Combustion's roll, and Chain Combustion's spread, start from a status on any enemy,
  each on that enemy. The burn's 0.5 s block is shared by the whole fight.
- **Holding on them (stage 3):** Afterburn's stacks held by each enemy, a reload detonating every enemy's; Veer Override's marks on
  every enemy a listed skill damages, 10 s each and not renewed; Chemical Agent counting each affected enemy within 25 m of the player.
- **Kills by effects (with stage 1):** `anyEnemy` on a weapon talent's `kill` rule lets it hear a kill by a blast, a detonation or a tick, on any enemy, for ShadeTech to set on Outsider, Ignited, Preservation and
  Salvage. Without it a weapon talent hears only its own weapon's kills, as today.
- **The rows:** ShadeTech's, after the engine: each talent's coverage, and any field a talent's row needs.

## The owner's calls (2026-12-21)

1. **All three stages,** in turn, each built, tested and merged on its own.
2. **The Pulse is left out.** Spontaneous Combustion's roll for each enemy a Pulse pulses isn't played, and its coverage says so.
3. **Kills by effects count for four weapon talents.** Outsider, Ignited, Preservation and Salvage hear kills by a blast, a detonation or a
   tick, as their filters say (R270). This widens ADR 0013's point 3 for them alone. The in-game check of the credit stays on the
   checklist.

## Plan

1. R270: the readings above. Readings only, no candidate. Delivered 2026-12-21.
2. The owner's calls on what the source leaves open, recorded here; the status becomes Accepted. Done 2026-12-21.
3. The engine work, stage by stage, with tests.
   - Stage 1 built (`AnyEnemyTests`): `anyEnemy` on a buff, stacks or status rule on `status_applied`, `skill_kill` or `kill`. A status
     put on an enemy with no event of its own, and a kill of another enemy, are heard once the event that made them is over. A status tick's kill is a `kill`, never a
     `skill_kill`, a skill's tick on another enemy included. A redirected share's kill counts as an effect's.
   - Stage 2 built (`AnyEnemyTests`): `anyEnemy` on an `applyNow` status rule (Spontaneous Combustion's roll). A status of the player's
     newly on any enemy with no event of its own (a spread, a pass-on, a blast, a trap or a spent stack's) draws there, after its
     `status_applied` is heard, and a burn put on is heard in turn. The block is the fight's one flag already. A skill's own status on another
     enemy (an area's, a cloud's or a control status) rolls nothing, as on the enemy being shot (ADR 0046's decision 1), though R270 reads
     the Shock Trap's, the Blinder Firefly's and the Blackout Seeker's reaching the listener. A copy of a skill's status, spread or passed
     on, is the player's (R270) and rolls. The debuff a burn newly on starts comes only from the enemy being shot's own hits and seconds,
     so a burn rolled on it from a spent stack's status starts none. **Chain Combustion is left as it is:** it chains from the enemy being
     shot, and without focus fire that's the only enemy carrying the Incinerator Turret's own burn (the copies it chains are the
     player's). With focus fire an enemy moved on from keeps the turret's burn for what's left of it, and nothing chains from that one: a
     gap the coverage should name.
   - Stage 3, Veer Override, built (`AnyEnemyTests`): `anyEnemy` on `skill_hit`, on a rule held on each enemy too. A skill's impact
     damaging another enemy (an area, a mine, a bomb) is heard on that enemy, once a moment (never again on the enemy being shot, which
     hears its own), so its mark goes on there, 10 s and not
     renewed, and is read by every hit on it, the player's shots as it comes to be shot included. A status rule can't take the field on
     `skill_hit`.
   - Stage 3, Afterburn, built (`AnyEnemyTests`): `everyEnemy` on a `talentDamage` row. Its stacks were already held on each enemy. A
     reload now detonates every other living enemy's too, at any range, and clears them. Each total is the enemy being shot's read, as
     the reload found it, with only the stacks taken from that enemy: one damage value (R270). Fights' bullets hit
     only the enemy being shot, so enemies hold stacks only where focus fire has moved on from them; a pellet or round reaching another
     enemy isn't played.
   - Stage 3, Chemical Agent, built (`AnyEnemyTests`): `perEnemyWithin` on a `stacks` rule on `second` with `whileStatus`. Each second
     the rule gains its gain once for each living enemy within the range, at its own distance (one of unknown distance counts), with a
     status the rule's `whileStatus` and `anyStatusExcept` take, from anyone, counted once however many it has (R270). Without several
     enemies at once the enemy being shot counts alone, if within the range. While focus fire moves the player on, nobody is being
     shot, so a status put on in the move counts on no enemy. Chemical Agent's player part is unchanged.
   The engine is done (#671, #674, #675, #676, #677).
4. The rows from ShadeTech, adopted byte for byte, with their coverage. R272 asks for them, sent 2026-12-21, on `r269.candidate.1`.
   Adopted 2026-12-21 (`r272.candidate.1`): `anyEnemy` on 20 rules, `everyEnemy` on Afterburn's detonation and `perEnemyWithin: 25`
   on Chemical Agent's enemy part, with 24 talents' coverage. ShadeTech's figures reproduce. Its question about Afterburn's lower
   talent damage is answered: more stacks go off than on r269 (188 against 135 in the first fight), but more of them land on an enemy
   with less health left than they deal (96 stacks' worth past a dying enemy's health, against 30), counted by logging each damage's
   raw and dealt amounts by enemy outside the committed code. Every enemy killed took exactly its pool. The weapon talents' `skill_kill` rules and Ignited's `also` keep the enemy being shot, as R272 asked; ShadeTech offers them
   too. The owner's call, 2026-12-22: take them, as the source reads it. Ignited's needs nothing: its rule has had `anyEnemy` since
   r272, and a rule hearing any enemy hears its `also` events there too, so another enemy's skill kills already count (now tested).
   Outsider's, Preservation's and Salvage's `skill_kill` rules (and the Perfects) get `anyEnemy`, asked for with R273's candidate (an
   addendum, 2026-12-22, ShadeTech). Adopted 2026-12-22 with `r273.candidate.1`; the figures asked for don't move, since
   the sticky bomb's skill kills are of the enemy being shot, as ShadeTech infers.

5. Bullets that reach other enemies, asked as R280 and answered 2026-12-23 (ShadeTech), stay out. No weapon the pack has pierces,
   and pellets spread too little to reach an enemy at ordinary spacings. So the "pellet or round reaching another enemy" named under
   Afterburn is no gap worth closing, and the coverage's "piercing rounds" can go.

## Consequences

- With several enemies at once, or with blasts, areas and spreads, Shock and Awe, Galvanize, Wicked, Tech Support and Skilled are on
  more often, and Spontaneous Combustion and Chain Combustion burn more enemies.
- A one-enemy fight with no effect reaching others doesn't move, but for Outsider, Ignited, Preservation and Salvage, which gain from a
  tick's or a blast's kill there too, and for Disruptor Rounds' spent stacks, whose statuses on the enemy being shot had no event: Wicked
  and Shock and Awe hear them, and Galvanize those on its list.
- Frozen builds with those talents and an effect reaching other enemies move. The compare will list them.
