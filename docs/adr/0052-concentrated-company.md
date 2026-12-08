# ADR 0052: Concentrated Company in fights

Status: Accepted, 2026-12-04, and done: R205's readings (ShadeTech, R205_SOURCE_REVIEW.md), the owner's calls, the engine
(#515, #516), R207's rows (`r208.candidate.1`, adopted 2026-12-04) and R210's fireflies (`r210.candidate.1`, adopted 2026-12-04).
With Aegis done (ADR 0051), the owner chose Concentrated Company next. It takes up the set's row in the coverage survey's table of sets'
own keys (SIMULATOR_COVERAGE_SURVEY.md): "skills' part in marked enemies' deaths; allies' part isn't modelled".

## Context

Concentrated Company's four pieces (Camaraderie, `gear_talent_camaraderie`):

> Shooting an enemy marks them for 10 seconds. When a marked enemy dies, receive one stack of 4% Weapon Damage and 3% Critical Hit
> Damage for each Ally or Skill that has contributed to killing that enemy. Max stacks is 35. Stacks decay every 10 seconds. Maximum
> amount of marks that can be placed is 4.

The backpack's One for All raises 4% to 7% a stack; the chest's All for One raises the marks from 4 to 8.

In the pack:
- **The bonus** is the four-piece's: `weapon_damage` flat `(0.04 + 0.03 * has_talent('gear_talent_one_for_all')) * camaraderie_stacks`
  and `critical_hit_damage` flat `0.03 * camaraderie_stacks`, with `camaraderie_stacks` a user setting ("Camaraderie Stacks", 0 to 35,
  default 0). So a fight left at the default fights without it.
- **The marks** are `camaraderie_mark_limit` (4, or 8 with All for One), a stat nothing reads. No mark, contribution or decay is
  modelled; the set's description says so.
- **Coverage:** Camaraderie, One for All and All for One say `complete` on R35's parameter comparison (Camaraderie's 4% and One for
  All's 7% also on the 6644249 update), though no fight moves them. No rule in `simulation.json` touches the set.

What fights have:
- **Marks held on each enemy, with a limit:** a `buff` reset at `target_death` is each enemy's own, and `limitStat` (ADR 0042,
  Negotiator's Dilemma) holds it on at most a stat's count of enemies, the first marked losing it to a new one. A `hit` or `hit_pellet`
  buff of 10 s would mark the enemy shot; `camaraderie_mark_limit` is the stat.
- **Stacks on a marked death:** a `stacks` rule on `target_death`, gated on the mark (`whileKey`), reads the dying enemy's mark as it
  dies (Negotiator's Dilemma's). An outright kill (The Howl, ADR 0029) gives no talent credit: its marks clear, but no rule gains from
  that death. A gain is a fixed whole `gain`; nothing gives a number of stacks from the death itself. A mark's place frees as its enemy
  dies.
- **A loss on a timer:** `loss` and `lossEvery` (ADR 0038, Striker's) take stacks off at whole multiples of a time from the fight's
  start; a `stacks` rule's `duration`, `refresh` and `decay` give each gain its own time, or one timer for all.
- **Skills' damage to an enemy:** a skill's impacts and continuous damage (turrets, drones, the Stinger Hive) go to the enemy being
  shot; its own burn, bleed and poison tick on the enemy they're on; area impacts and clouds reach other enemies too, each on a known
  enemy. But only the enemy being shot hears it: `skill_hit` and `skill_kill` come for that enemy alone, while an area hit sets off no
  hit or status event elsewhere, and a kill there is settled as a kill elsewhere, a gear `kill` with no skill named. Nothing records
  which skills have damaged an enemy. Skills' shock, ensnare, blind, disorient and disrupt land on known enemies too; `fromSkill`
  (ADR 0047) names a skill as the owner of a burn or bleed only. The Achilles Pulse marks zones without damage (ADR 0036).
- **Skills that don't damage:** most hives (the Restorer, Booster, Artificer and Reviver; the Stinger and Leech do damage), the Decoy,
  the Defender, repair skills and covers help without hurting the enemy. Skills that step aside (`skillsAside`) or are refused don't
  run.
- **Several enemies:** marks matter for which deaths count. One enemy at a time the player shoots each target, so every death is a
  marked one if a hit landed in its last 10 s. With `enemiesAtOnce`, and `focusSeconds` moving the player between them, the limit and
  the 10 s can let a death go unmarked: an enemy an area hit or a tick kills may never have been shot. Fights without a target
  (dummy fights) have no deaths at all.
- **No allies.** So the contributors fights could count are the player's skills: at most two, or more if a skill's parts count apart
  (a Cluster Seeker's seekers, a Hive's charges). Since skills strike the enemy being shot, one enemy at a time almost every damaging
  skill in use would have hit every marked enemy that dies. (Before R205: the wearer counts too, thrown skills don't, by the owner's
  call, and only damage since the current mark counts, so the record clears with each new mark.)
- **Reads:** with talent triggers, a hit's damage reads the fight's state, so driven stacks would reach the next shot's weapon damage
  and crit damage. Without triggers, keys keep the user's settings.

## Questions for the source (R205)

0. **A first reading** of Camaraderie on build 6644249 (Y8S4): its listeners and attributes, and the PvE values (4%, 7% with One for
   All; 3% critical hit damage; 35 stacks; 4 marks, 8 with All for One; the mark's 10 s; the decay's 10 s), with any PvP values.
1. **The mark:** which hits mark (each weapon hit or pellet; a skill's or a status tick's; only the wearer's), whether a hit on a
   marked enemy renews the 10 s, and what happens at the limit (no mark on the new enemy, or the oldest goes). Does a mark stay on an
   enemy the player moves off, and does its place free as its enemy dies?
2. **"Contributed to killing":**
   - What the source tests: damage dealt to the enemy (since when: its mark, its whole life, a window before the death?), a status on
     it, any effect, or the kill alone?
   - **What counts as a skill:** each skill slot once, each deployed entity (two turrets, a Cluster Seeker's seekers, Hive charges),
     each skill use? Do a skill's status ticks (a Firestarter's burn), its area hits and its non-damaging statuses (shock, blind,
     disrupt) count? A pulse's mark (the Achilles Pulse)? A hive's or a Decoy's effects? Does a skill whose use ended before the death
     still count?
   - **The wearer:** does the wearer's own weapon count as a contributor, so a marked death with no skill gives a stack, or nothing?
   - Whose kill counts: the wearer's, a skill's, an ally's, anyone's, as long as it was marked? An outright kill (The Howl's)?
3. **The stacks:**
   - Does a death's whole count arrive at once, capped at 35?
   - **The decay:** do all stacks go every 10 s, one stack every 10 s, or all 10 s after the last gain? Does a gain restart that 10 s?
   - Do stacks clear out of combat?
4. **Allies:** how an ally's part is credited (for the coverage to name), and whether an ally's own Concentrated Company shares marks.
5. **Rows and checks:** rows you'd propose and the engine fields they'd need (the likely shapes: a per-enemy record of the skills
   that contributed, read as a stack gain at a marked death), and in-game checks where the source can't say.

## Readings (R205)

R205 (ShadeTech) read three scripts on build 6644249 (Y8S4): the four-piece's, a mark script run on each enemy, and a buff
script holding the stacks. **(inf)** marks its inferences.
- **The values** match the pack (PvE): a 10 s mark, 4 marks (8 with All for One), 4% weapon damage a stack (7% with One for All), 3%
  critical hit damage, 35 stacks, 1 stack lost every 10 s. PvP: 8 s, 2 marks (4), 6% with One for All, 5% critical hit damage, 6
  stacks, every 8 s.
- **The mark:** only the wearer's weapon damage marks (a damage event naming the current weapon's item type; each pellet its own), on
  a living hostile enemy that isn't a prop. Skills and (inf) status ticks don't mark. **A hit doesn't renew it:** the 10 s runs from
  the hit that placed it; the next weapon hit after it ends marks again, with its contributors cleared. **At the limit the new enemy
  goes unmarked;** no other mark ends. A mark stays on an enemy the player moves off; its place frees at its death or its end (inf).
  Whether a one-shot kill is heard before the death is engine timing (inf; in-game check 9).
- **"Contributed to killing"** is any damage dealt by an agent friendly to the marker while the mark runs, each agent once. **The
  wearer is in the list from the mark,** so a marked death with only the wearer's damage gives 1 stack, against the text's "each Ally
  or Skill" (in-game check 1). **A skill counts as the agent that deals its damage** (inf throughout: a turret, a drone, a hive, a
  Cluster Seeker's seekers if each is an agent, and two of one skill would be two; which skills deal damage as their own agent is
  engine, not data, checks 2 and 3); damage the game names as the player's own (perhaps a grenade or sticky bomb) adds nothing beyond
  the wearer. A skill's ticks count as their dealer (inf). Non-damaging effects
  (shock, blind, a pulse, a Decoy) don't count. A skill whose use ended still counts if it damaged the enemy during the mark.
- **Any death counts,** whoever kills: a kill listener or a 1 s alive check, so an outright kill too (inf). Every marker gets the count.
- **The stacks:** a death's count arrives at once, capped at 35. **The decay:** one stack every 10 s, on a clock that starts when the
  stacks rise from 0 and stops at 0; a gain doesn't restart it. Nothing clears them out of combat.
- **Allies:** each friendly agent is a contributor; an ally with the set shares the enemy's one mark, the first marker's 10 s.
- **In-game checks** (ten, IN_GAME_CHECKS.md, R205): the wearer alone, a deployed skill, a thrown skill, ticks, renewal, the limit, the
  decay, a skill's kill, one shot, out of combat.

## Decision

The owner's calls (2026-12-04), all the recommended options:
1. **Contributors are deployed agents:** turrets, drones, hives and seekers whose damage (impacts, continuous damage, their own
   status ticks, area hits) reached the enemy since its current mark began. Thrown or launched skills (sticky bombs, chem launchers,
   grenades) add nothing until in-game check 3 says otherwise; the coverage names it. The pack lists the skills that count.
2. **The wearer counts, as the source has it:** a marked death gives 1 plus each contributing skill, so a weapon-only build gains 1 a
   marked death.
3. **The source's shapes are built:** at the mark limit a new enemy goes unmarked (a blocking variant of `limitStat`), and the loss
   clock starts when the stacks rise from 0, isn't restarted by gains and stops at 0.
4. **Driven fights start at 0** and build from marked deaths, dummy fights included (no deaths, so they stay at 0, and the result says
   why). Fights without talent triggers, static and preview results keep the user's setting.

Following the source and the existing engine, without a further call:
- **The mark** is a `buff` on each weapon hit (`hit_pellet`), 10 s, not renewed by hits (`noRenew`, ADR 0041), held on each enemy, at
  most `camaraderie_mark_limit` enemies. A new mark clears its enemy's contributors. The killing hit's pellet comes before the kill, so
  an enemy killed by its first hit is marked (the source's timing is open, check 9; the coverage names it).
- **Each listed skill counts once a mark,** however many agents it puts out (a Cluster Seeker's seekers): the source counts agents
  (inf), and fights don't model a skill's agents apart. The coverage names it, pending in-game checks 2 and 3.
- **Kills of enemies never shot** (area hits, ticks, blasts elsewhere) are unmarked, so they give nothing, as the source has it.
- **Outright kills** (The Howl, ADR 0029) keep the owner's rule there: no talent gains from them, Camaraderie included, though the
  source would count a marked one (inf). The coverage names it.
- **Allies, PvP values and the UI buff** stay out, named in the coverage.

## Plan

1. **Readings** (R205, readings only), sent 2026-12-03 (ShadeTech), answered 2026-12-04 (`3acd694`).
2. **The owner's calls** (above), and this ADR accepted, 2026-12-04.
3. **The engine:**
   - **a.** (Built #516, `gainPerSkill`.) A record kept on each enemy of the listed skills whose damage reached it since its mark's
     current gain, cleared at each new mark, read as a `stacks` rule's gain at a marked `target_death`: 1 plus the count. It's fed
     wherever a skill's damage lands: impacts and continuous damage on the enemy being shot, its own ticks on their enemy, and area hits
     (`AreaImpact`) and kills elsewhere, which set off no event on their enemy. Built as each enemy's last time per skill, read against
     the mark's run start, so nothing needs clearing. Status copies ticking on an enemy the player has left (spreads, clouds, traps)
     carry no skill, so they don't count.
   - **b.** (Built #515, `limitBlocks` and `lossFromRise`.) A blocking `limitStat` variant (a new enemy goes unmarked at the limit),
     and a loss clock from the first gain above 0.
   - **c.** (Built #516.) Driven fights start the key at 0 and drive it, as Negotiator's stacks are (no engine change); what's new is
     the result's note in dummy fights, where no death comes.
4. **Rows** (R207, sent 2026-12-04, ShadeTech): the mark, the stacks, their gain and decay, the list of skills that count,
   the text and coverage of Camaraderie, One for All and All for One and the setting, and figures. Then their adoption, recorded in the
   ledger.
   R207 answered (ShadeTech) with `r208.candidate.1`, adopted 2026-12-04: the rows as asked, the selector
   `camaraderie_marked`, and 11 skills in `gainPerSkill`, those deploying an agent of their own that damage in fights (the four
   turrets, the Stinger and Leech Hives, the Gas Bomber Drone, the four seekers). The fireflies spawn agents too; the owner chose
   (2026-12-04) to add them, and R210 asked for it (sent 2026-12-04, ShadeTech). R210 answered (`a4e83db`) with
   `r210.candidate.1`, adopted 2026-12-04: the Burster and Demolisher Fireflies in the list, 13 skills; the Blinder stays out (it
   deals no damage in fights).

## Consequences

- Driven fights with Concentrated Company, dummy fights included, would ignore the user's stacks setting: they start at 0 and gain
  weapon damage and critical hit damage from marked deaths, where today the bonus is what the user set (0 by default).
- Builds without skills gain 1 stack a marked death (the wearer counts), up to 35, losing one every 10 s. With a turret or drone
  damaging each enemy, 2.
- Static and preview results keep the setting. No frozen build carries the set.
