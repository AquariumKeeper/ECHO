# ADR 0042: Negotiator's Dilemma in fights

Status: Accepted, 2026-11-26, and done: R181's readings, the owner's calls, the engine's fields (#435) and the rows (`r183.candidate.1`). With True Patriot done (ADR 0041), the owner chose Negotiator's Dilemma next.

## Context

Negotiator's Dilemma's four pieces (Hostile Negotiations, `gear_talent_crowd_control`):

> Critical hits mark enemies for 20s, up to 3 marks total. When you critically hit a marked enemy, all other marked enemies take 60% of the damage dealt. Whenever a marked enemy dies, gain +10%
> critical hit damage, stacking up to 10 times, or until combat ends.

Target Rich Environment (chest) raises the marks to 5; Critical Measures (backpack) the share to 112%. Build 6644249 (Y8S4) makes the share 65%, and 122% with Critical Measures
(UPDATE_6644249, ShadeTech; candidate 2 adopted 2026-11-26). In the pack:
- `negotiator_chd_stacks` (0 to 10), the user's setting, gives 10% critical hit damage a stack; fights read it as set.
- `crowd_control_mark_limit` (3, or 5) and `crowd_control_transfer_percent` (0.6, or 1.12; 0.65 or 1.22 with the update) are stats no fight reads.
- No mark and no shared damage.

R47 (ShadeTech's `R47_ANSWERS_HANDOFF.md`, from `skillscript_gearset_negotiatorsdilemma_warlock`) read it once, for ADR 0008 and ADR 0011: crits mark for 20 s, up to 3; a crit on a marked
enemy deals the share of its damage to the **other** marked enemies, the marked list and not a radius in PvE; the share is dealt by `ChangeHealth`, so it doesn't set itself off; a marked death
gives a stack. R169 read nothing more of it. The update names `talent_gearset_negotiatorsdilemma_6piece` and `_warlock_backpack`.

What the engine has, and lacks:
- **Critical hits** are events of the weapon's shots (`crit`, `crit_pellet`, drawn a pellet at a time); skills' hits have no crit event. A mark held on each enemy is a buff with a `target_death`
  reset (ADR 0011); one renewed by each crit lasts 20 s from the last.
- **A limit on how many enemies hold a mark:** a buff rule has none. The Trap (`simulation.traps`) has the shape: a list of tagged enemies across the group, up to `maxTags`, the oldest dropped and the
  dead holding no slot, acting on every other tagged enemy at any distance. It isn't a trigger rule, so it doesn't give a key.
- **Damage shared to other enemies:** `redirects` moves a share of each hit to one enemy in reach, drawn at random (Bewildered). A blast comes closer: a `crit` blast can need the shot enemy's mark
  (`whileKeys`, read before the event's own rules), and its `receiverFactor`, read with each receiver's own keys, can be 0 for unmarked enemies. What it lacks: its amount is a stat, not the crit's own
  damage; it's dealt as talent damage with no armor or health factor; its reach is up to 50 m and needs an enemy spacing, where R47 says the marked list has no radius; and the mark limit.
- **Stacks on a marked enemy's death:** a `stacks` rule on `kill` with `whileKey` the mark, no duration, up to 10, reads the dying enemy's mark as its kill comes. Which deaths count (another's kill,
  a blast's, Full Flag's) decides the gate. "Until combat ends": a fight is one combat.
- **Several enemies:** marks and the share need a group (`enemiesAtOnce`) **and** moves between enemies (`focusSeconds`): without them the player shoots one enemy until it dies, a mark clears with
  its enemy, so at most one enemy is marked and nothing is shared. One enemy at a time, the stacks come from marked deaths alone.

## Questions for the source (R181)

0. **Which rules** in build 6644249: R47's `skillscript_gearset_negotiatorsdilemma_warlock`, and the update's `talent_gearset_negotiatorsdilemma_6piece` and `_warlock_backpack`.
1. **The mark:** which hits mark (weapon crits only, each pellet, a skill's or turret's crit, a status tick's), its 20 s (renewed by a crit on a marked enemy?), and whether it needs the enemy alive,
   hostile, in range. Whether a mark stays on an enemy the player moves off.
2. **The limit:** 3 (5) marks at once across enemies: whether the enemy being shot counts toward them; what a crit on a further enemy does (no mark, so it never shares, or the oldest goes); whether
   a mark's own enemy dying frees it.
3. **The share:** which crits share (on a marked enemy only; any source); **whether the crit that marks also shares,** and whether each crit pellet of a shot shares its own damage; the damage it's a
   share of (the hit's final damage with its crit, headshot and amplifiers, or before); whether each other marked enemy takes it whole, at any distance, through its own armor and factors (its Red,
   ADR 0041); and, confirming R47, that it can't crit, mark or count as a hit, and whether it counts as the player's damage or kill (talents, kill credit).
4. **The stacks:** which deaths count (the player's kill, any kill, an ally's, a blast's or a share's); **whether a killing crit on an unmarked enemy makes its death a marked one**; whether the
   killing hit reads the stack it earns; the cap of 10, and what "combat ends" means.
5. **Critical Measures and Target Rich Environment:** read as the mark or share happens, or as the set starts.
6. **Rows** and which engine fields.

## Readings (R181)

R181 (ShadeTech, `docs/reviews/R181_SOURCE_REVIEW.md`, from build 6644249's `skillscript_gearset_negotiatorsdilemma_warlock`; nothing runtime-verified; **(inf)** an inference):
- **The rules:** `talent_gearset_negotiatorsdilemma_6piece` is the four-piece talent and runs the warlock script; `markamount` 3 (+2 with Target Rich Environment), `markduration` 20,
  `markDamage` 0.65 (+0.57 with Critical Measures), `markBonus` 0.10, `markStack` 10.
- **The mark:** any critical damage event of the wearer's marks the enemy hit, each event (each pellet, inf), not on a shield, a prop or an invulnerable or weakpoint-only enemy. A crit on a
  marked enemy renews its 20 s. A mark stays on an enemy the player moves off.
- **The limit:** the marks are a list, newest first, with each one's time beside it. A crit on an unmarked enemy with the list full drops the last, the oldest gained; a renewal changes the
  time, not the place. The enemy shot counts. A dead enemy's mark goes at the next 0.5 s check.
- **The share:** every crit that marks or renews, the first included, deals `markDamage` times that event's processed damage (the hit's own, after the enemy hit's armor and factors) to every
  other marked enemy, at any distance, by `ChangeHealth` from the wearer. Each crit pellet shares its own (inf). Whether the receiver's armor and factors apply isn't in the data.
- **The stacks:** any marked enemy found dead at a check gives a stack, whoever killed it; a crit kill marks its enemy as it lands, so every crit kill gives one (inf). Stacks clear out of combat.
- **Read live:** the limit at each crit, the share at each share.

## Decision

The owner's calls (2026-11-26), on R181's three questions:
1. **The share's size:** the hit's dealt damage, taken whole by each other marked enemy (no armor, health or damage-taken factor of the receiver's).
2. **Crit kills:** every crit kill counts toward the stacks, as R181 reads.
3. **The marking crit shares:** yes.

So, in fights:
- **The mark** is a `buff` on `crit_pellet` held on each enemy (a `target_death` reset), 20 s from the last crit, with `limitStat` `crowd_control_mark_limit` (new): when the limit is reached a gain
  on another enemy takes the mark off the one that gained it first.
- **The share** is a `simulation.shares` row (new): after each critical pellet's rules, if the enemy shot holds the mark, every other enemy holding it takes `crowd_control_transfer_percent` times
  what the pellet dealt, whole, as talent damage, at any distance. It needs several enemies at once and moves between them (`focusSeconds`), but no spacing; a kill by it is a kill elsewhere.
- **The stacks** are a `stacks` rule on `target_death` gated on the mark (`whileKey`), up to 10, no duration: no engine change. Every death, however it came, fires `target_death` (an outright kill with no talent hearing it, ADR 0029) in the dying
  enemy's state, and a killing crit's mark is on by then (its `crit_pellet` comes before the kill). A fight is one combat.
- The limit and the share are read as the fight starts; the build's talents don't change in a fight.
- What a pellet dealt includes a Headhunter next-hit bonus it carried: R181 reads the share as of the hit's processed damage, with its amplifiers.

What fights leave out or assume: allies; skills', turrets' and ticks' crits (fights' crits are the weapon's pellets); the share's unnamed `ChangeHealth` pin; a dead enemy's mark going at
once, not at the next 0.5 s check (in the source it holds its place until then, so a crit on a new enemy can take a living mark off where fights wouldn't; its stack comes either way, once);
an outright kill (ADR 0029) giving no stack, as it gives no talent anything, where the source counts every death; the 0.5 s wait before a stack; at most one expiry each 0.5 s.

## Plan

1. **Readings** (R181, readings only).
2. **The owner's calls.**
3. **The engine's fields:** `limitStat` on a trigger and `simulation.shares` (built 2026-11-26).
4. **Rows** (R183, sent 2026-11-26, ShadeTech): answered (`5a794db`) and adopted 2026-11-26 as asked, with figures in the ledger.

## Consequences

- Fights driving talent triggers no longer read `negotiator_chd_stacks` in a build with the set, and in a group with moves between enemies a crit shares its damage among marked enemies.
- The pack's coverage text (R183) said a full list's dead oldest gives no stack, from R183's own wording; fights give it, as the source does. R185's text fix (`r185.candidate.1`, adopted
  2026-11-26) says instead that a dead mark holds its place in the source until the next check, that an outright kill gives no stack in fights, and that the share needs moves between enemies.
- No frozen build carries the set.
