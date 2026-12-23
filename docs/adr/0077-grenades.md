# ADR 0077: Grenades as a fight action

Status: Accepted, 2026-12-21 (proposed 2026-12-20). The owner chose it while R268, R269 and R270 are out with ShadeTech (ADRs 0074,
0075 and 0076). The partial-talents survey (#654) ranked it fifth; the ledger's P04 (signature weapons and grenades) deferred it.
R271's readings arrived 2026-12-21, and the owner's calls on them are below.

## Context

Fights throw no grenades. The pack carries the concussion grenade's damage, `2120 × status_tick_skill_curve × (1 + grenade damage
+ explosive damage + Atomize)` (R38, R239, R248), but only as the base of Toxic Delivery's and Explosive Delivery's damage. Grenade
Capacity and Grenade Radius are shown for reference, and nothing reads them. Each specialization's grenade (Demolitionist's
fragmentation, Firewall's cluster, Gunner's riot foam, Sharpshooter's flashbang, Survivalist's incendiary, Technician's EMP) is a
tree node with a description and no effect.

So every talent about grenades is either left out or stands on a setting the player switches on:

| Talent | What it does with grenades | What the planner does |
| --- | --- | --- |
| Fireworks Show | Festive Grenades: a hit causes explosions around two other enemies within 20 m | nothing (unmodeled) |
| Perfect Unstoppable Force | a grenade kill adds 2 stacks | leaves it out |
| One in the Hand... (Acosta's Go-Bag) | throwing a grenade refunds it and gives +1 skill tier for 15 s; cooldown 60 s | `acosta_skill_tier_active` setting |
| Over the top | damaging an enemy with a grenade starts Seeing Red (20 s; cooldown 60 s, ended by a grenade hit) | `seeing_red_active` setting |
| Sledgehammer (and Perfect) | a grenade's damage marks the enemy: +15% (+20%) damage to armor from the player for 10 s | `sledgehammer_target_marked` setting |
| Hoarder | +35% grenade damage, and +25% for each extra enemy in the blast; regenerates grenades | `hoarder_extra_enemies` setting |
| Mad Bomber (and Perfect) | a grenade that kills is refunded; bonus armor while aiming a grenade | `mad_bomber_aiming` setting |
| Overclock (and Perfect) | whether a thrown grenade counts as a deployed skill is open (R217 item 6) | leaves it out |

And talents that hear kills, hits or statuses would hear a grenade's too, if the source credits the player with them (Unstoppable
Force, Ignited, Hunter's Fury, The Chatterbox and others: several in-game checks ask exactly this).

## Questions for the source (R271)

- **The grenades:** which grenades the player can carry (the concussion grenade, and each specialization's), and for each its
  damage (base and curve), radius and falloff, the status it puts on and for how long, and anything special (the cluster grenade's
  mini grenades, the riot foam's ensnare, the EMP's effect on enemies).
- **Throwing:** how long a throw takes the weapon out of action, the fuse or flight time before the blast, and any cooldown between
  throws.
- **How many:** the base capacity, what refills grenades in a fight (Hoarder's regeneration, Mad Bomber's and Acosta's refunds), and
  whether there's anything else.
- **The damage term:** which bonuses a grenade's damage takes (grenade, explosive, Atomize, skill damage, weapon damage, amplified
  damage, damage to armor, the target's multipliers) and whether it can crit or headshot.
- **Who hears it:** whether a grenade's hit, status and kill count as the player's for kill, hit and status listeners, and as a
  skill's for skill listeners; and how each talent in the table above reads its event (throw, hit, damage, kill).
- **Hoarder's extra enemies:** whether they're counted at the blast, within the radius.
- **Fireworks Show:** the explosions' damage, radius and timing, and whether they're grenade damage.

## What the source says (R271)

Read from build 6691917 (ShadeTech's R271_SOURCE_REVIEW.md, `76c62be`). Readings only; nothing is runtime-verified. **(inf)** marks
an inference.

- **The grenades.** All seven run one script, `player_grenade_landing`. Damage is full to 1 m and falls to 60% at the edge; the curve
  between isn't in the data.

  | Grenade | Damage at the centre | Radius | Status on enemies |
  | --- | --- | --- | --- |
  | Concussion | 2120 × curve | 3 m | none |
  | Fragmentation (Demolitionist) | 600 × curve | 4 m | Bleed, 10 s (inf) |
  | Cluster (Firewall) | 1000 × curve, each of 8 mini grenades | 2 m each | none |
  | Riot foam (Gunner) | none, and no hit | 3 m | Ensnare, 7 s, after 0.5 s |
  | Flashbang (Sharpshooter) | 20 flat | 7 m | Blind, 7 s (inf) |
  | Incendiary (Survivalist) | 20 flat | 5 m | Burn, 7 s (inf), and a 10 s fire pool of 5 m |
  | EMP (Technician) | 2120 × curve, which only machines take | 5 m | Disrupt, 15 s (inf) |

  A status's length is its default for enemies × (1 + Status Effects), with enemy resistance (ADR 0075) on top. Grenade Radius widens
  the blast, but not the incendiary's pool. The cluster's mini grenades land 2 to 5 m out and burst 0.08 to 0.32 s later, so an enemy
  is hit by the few near it, not by all 8.
- **The damage term:** `base × curve × (1 + grenade damage + explosive damage)`, with Atomize and Demolitionist's 15% inside grenade
  damage; the EMP takes grenade damage only. Skill damage, weapon damage and skill tier aren't in it. Amplified damage, damage to armor
  and the enemy's multipliers apply at the hit; bonuses limited to bullets don't. No crit or headshot (inf).
- **Throwing:** a 2 s fuse from landing (inf). A grenade is a weapon of one round, 0.75 s a shot and 1.9 s to ready the next, so at least
  1.9 s between throws (inf). There's no cooldown. **How long a throw takes the gun out of action isn't in the data**, and neither is the
  flight time.
- **How many:** 3, plus Hoarder's and Acosta's Go-Bag's +3 each; riot foam and the cluster 1. In a fight three things refill it: Hoarder,
  one each 30 s while under 2; Mad Bomber, one for each enemy a grenade kills or downs; One in the Hand, one on the throw, once a minute.
- **Who hears it:** a grenade's hits, statuses and kills are the player's own, and never a skill's.
  - Unstoppable Force, Ignited, Outsider, Preservation and Salvage hear its kills; Wicked and Shock and Awe its statuses.
  - Hunter's Fury, Pummel, Spark, Tech Support, Skilled and In Sync don't hear it. The Chatterbox's refill is game code.
  - Overclock isn't set off by a grenade (inf; R217 item 6).
- **The talents:**
  - One in the Hand starts on the throw.
  - Sledgehammer marks every enemy in the blast for 10 s each, after the hit.
  - Perfect Unstoppable Force gives 2 stacks for each enemy a grenade kills.
  - Hoarder's +25% for each extra enemy is a second hit 0.1 s later, on every enemy hit, and it sets off nothing.
  - Mad Bomber's "aiming" is having the grenade out.
  - Over the top counts a grenade hit at most once a second, and the status route lets riot foam start it (inf). A hit in its cooldown
    ends the cooldown and starts nothing; the next hit starts Seeing Red.
  - The cluster's mini grenades run another script, so by the files they set off none of these talents (inf); one file suggests
    otherwise.
- **Fireworks Show:** for each enemy the concussion grenade hits (up to 6), up to two others within 20 m that it didn't hit each take a
  full concussion blast, 0.5 to 1.5 s later. Grenade damage bonuses raise it, but it's not a grenade hit for the talents above, and it
  sets off no more fireworks (inf).

## The proposal

- **A grenade choice:** a fight setting naming which grenade the player throws, none by default, so no result moves until a build
  chooses one.
- **When to throw:** a condition like a skill slot's (ADR 0014): once ready, after some seconds, or with at least so many enemies.
  A throw takes the weapon out of action for the time R271 reads; the blast lands after its fuse.
- **The blast:** damage to the enemy being shot and to the enemies within the radius, along the enemy spacing line (ADR 0013), with
  its status put on each as a skill's status is (ADR 0075's resistance included).
- **Events:** a throw, a grenade hit and a grenade kill, for the talents above, as R271 reads them. The settings each talent stands
  on now are driven in fights that throw grenades, as skills' settings are.
- **Count:** grenades used from a capacity and refilled as R271 reads.
- **The rows:** ShadeTech's, after the engine: the grenades' rows, each talent's coverage, and any field a talent's row needs.

## The owner's calls (2026-12-21)

1. **The concussion grenade first.** It's the only one with large damage and simple behavior, and Fireworks Show needs it. The other
   six wait for their own decision; their figures are above. So the cluster grenade's questions (how many of the 8 hit one enemy,
   and whether they count for the talents) don't arise yet.
2. **A throw takes the gun out of action 0.75 s,** the grenade's own shot time, since the data has no other figure. The next throw
   waits at least 1.9 s, and the blast lands 2 s after the throw's end (the fuse; flight time isn't in the data).
3. **None by default.** Fights stay without grenades unless a build chooses one, so no result moves until one does.
4. **Fireworks Show is built,** as R271 reads it.

Signature weapons, the other half of P04, stay out of this ADR.

## Plan

1. R271: the readings above. Readings only, no candidate.
2. The owner's calls on what the source leaves open, recorded here; the status becomes Accepted. Done 2026-12-21.
3. The engine work, with tests: the grenade choice and condition, the blast, the events, the count.
   - Stage 1 built (`GrenadeTests`): `simulation.grenades` rows and the fight's `grenade` and `grenadeUse` options (CLI). A throw at
     the enemy being shot takes the gun out of action for the row's throw time, at a decision once the last throw's wait (`ready`,
     start to start) is over, not behind cover; the grenade bursts after its fuse, whole on that enemy and by its falloff on the others
     along the line, as the player's own damage, its kills settled as a blast's. `ready` leaves R271's "at least 1.9 s between throws"
     to the row. Grenade Radius widens the reach only. A throw can't wait for a key yet, and a ballistic shield build throws nothing.
     No refills and no events for talents yet.
   - Stage 1b built (`SimulateViewModelTests`): the Desktop's Simulate tab offers the pack's grenades (hidden while it has none) and
     "Throw it when" (when ready, after a time, or while enough enemies are alive), checked as the engine checks them, and reports
     grenade DPS and throws.
   - Stage 2 built (`GrenadeEventTests`): `grenade_throw` as a throw starts, the grenade's one shot; `grenade_hit` on the enemy being
     shot once a burst has damaged it, and on each other enemy it damaged for a rule hearing any enemy (`anyEnemy`), which may hold a
     mark on each enemy as Veer Override's does on `skill_hit`; and `grenade_kill` for each enemy a burst kills, once the kill is settled,
     after its `kill`. They go to every owner, and to buff-type rules alone. A grenade's kill was already a kill (a blast's, ADR 0013),
     so Unstoppable Force hears it, and Outsider, Ignited, Preservation and Salvage with `anyEnemy` since r272. Every gear talent's
     `kill` rule hears it, as any blast's kill; R271 reads a few talents as deaf to a grenade's kill, which fights don't tell apart, a
     known partial. Without a
     grenade none comes, the keys hold off and the result names the talents. Rows wait for the request after stage 4.
   - Stage 3 built (`GrenadeRefillTests`): `simulation.grenadeRefills`, a talent's grenades back on time while below a line (Hoarder:
     every 30 s below 2), as a throw ends (One in the Hand, once a lockout of 60 s) or for each enemy a grenade kills (Mad Bomber), never
     above the capacity; and `simulation.grenadeExtraHits`, a second hit a delay after a burst catching several enemies, on each one still
     alive, a share for each other enemy caught (Hoarder: 25%, 0.1 s, at most 10), with the setting it replaces reading 0. Calls made in
     the engine, for the rows request to confirm or correct: a refill lost at full capacity, starting no lockout; Hoarder's 30 s counted
     from the count falling below 2 (from the start, if the capacity is below 2) and stopped once it's back; One in the Hand's lockout from the throw's start; the second hit as a share of what the burst
     brought each enemy, all bonuses included, with the enemy's damage-taken factors read again at the hit; and its kill a grenade's.
     While the second hit's setting reads 0, it reads 0 for anything else built on it too, such as Toxic Delivery's and Explosive
     Delivery's grenade damage term, a known partial. The setting stands in fights without a grenade.
   - Stage 4 built (`GrenadeFireworksTests`): `simulation.grenadeFireworks`. For each of the first 6 enemies a concussion burst
     catches, up to 2 living enemies within 20 m of it that the burst didn't catch, drawn at random, each take the burst's full damage
     0.5 to 1.5 s later (drawn), along the fight's line, as the grenade's damage. It's no grenade hit, nor a grenade's kill, and sets
     off nothing more. Calls made in the engine, for the rows request: a single-target blast (no radius of its own); the others drawn at
     random, and one enemy may take several; a killed enemy still sets off its blasts; and a fight without a line has none.
4. The rows from ShadeTech, adopted byte for byte, with their coverage.
   - R273 sent 2026-12-21 (ShadeTech): the concussion grenade's row and the talents' rows on the four stages (One in
     the Hand, Over the top, Sledgehammer, Perfect Unstoppable Force, Hoarder, Mad Bomber, Fireworks Show), coverage confirming or
     correcting the engine's calls above, text for the settings, and figures.
   - Adopted 2026-12-22 (`r273.candidate.1`), its figures reproduced (`GrenadeRowsTests`). ShadeTech confirms the engine's calls but
     for three, which the engine is to correct:
     - **Over the top:** a grenade's hit during the cooldown ends it and starts nothing, at most once a second. No field plays that
       yet, so fights wait the whole 60 s.
     - **Fireworks Show:** each blast is a full concussion blast (3 m, 60% at the edge) centred on its target, hitting every enemy
       near it, those the grenade hit included; an enemy picked twice explodes once.
     - **Hoarder's second hit:** its kill isn't the grenade's (inf), so it gives nothing back and is no `grenade_kill`.
   - ShadeTech also asks that Hunter's Fury (Apex Predator) not hear a grenade's kill. It already doesn't: a grenade's kill comes with no
     weapon behind it, so its rule's `weaponTags` turn it away, as they do a skill's kill, and its blast is `weaponOnly`.
   - The three corrections are built, 2026-12-22 (`CooldownCutTests`, `GrenadeFireworksTests`, `GrenadeRefillTests`):
     - **Over the top:** two buff fields, `cutOn` (an event that ends the cooldown and starts nothing) and `cutGap` (how long nothing
       starts it after, 1 s here). The row needs both.
     - **Fireworks Show:** each blast uses the thrown grenade's own reach and falloff, Grenade Radius included (inf), so the row needs no
       new field. An enemy drawn twice explodes once, at its first draw's time, and one dead by its time doesn't.
     - **Hoarder's second hit:** its kill is a kill and no more.
   - Also by the source, `hoarder_extra_enemies` adds nothing to Grenade Damage in any fight. The owner chose to drop it outside fights
     that throw a grenade too (2026-12-22, ADR 0078, call 4).
   - R275 sent 2026-12-22 (ShadeTech): the rows using the corrected engine, Over the top's `cutOn` and `cutGap`, and
     coverage for Fireworks Show, Hoarder, Mad Bomber and Perfect Unstoppable Force.
   - R275 adopted 2026-12-22, in `r276.candidate.1`, its figures reproduced. It confirms the corrections but one, ShadeTech's own
     misreading: by the source **Fireworks Show never draws an enemy twice**, since those already chosen are left out before each draw. The
     engine now does the same, and gives ShadeTech's figures for it exactly. The talent's coverage still says fights may draw one again; that line
     can go with the next rows.

## Consequences

- A build that throws grenades gains their damage, and the talents above are driven instead of switched on.
- A fight without a grenade doesn't move, so frozen builds don't move until one chooses a grenade.
- Fireworks Show stops being unmodeled if it's built.
