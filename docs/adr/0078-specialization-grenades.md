# ADR 0078: The specialization grenades

Status: Accepted, 2026-12-22, with the owner's calls below. The owner chose it the same day, over suppression and stagger, a survey
refresh, or pausing.

## Context

ADR 0077 made a grenade a fight action and built the concussion grenade first (the owner's call 1 there). The other six, one for each
specialization, waited for their own decision. R271 read them all:

| Grenade | Damage at the centre | Radius | Status on enemies |
| --- | --- | --- | --- |
| Fragmentation (Demolitionist) | 600 × curve | 4 m | Bleed, 10 s (inf) |
| Cluster (Firewall) | 1000 × curve, each of 8 mini grenades | 2 m each | none |
| Riot foam (Gunner) | none, and no hit | 3 m | Ensnare, 7 s, after 0.5 s |
| Flashbang (Sharpshooter) | 20 flat | 7 m | Blind, 7 s (inf) |
| Incendiary (Survivalist) | 20 flat | 5 m | Burn, 7 s (inf), and a 10 s fire pool of 5 m |
| EMP (Technician) | 2120 × curve, which only machines take | 5 m | Disrupt, 15 s (inf) |

What ADR 0077's engine already plays for any of them, once a row exists: the throw, the fuse, the burst's damage and falloff along
the enemy line, capacity and refills, the three events and Hoarder's second hit. A status's length is its default for enemies ×
(1 + Status Effects), with the enemy's resistance (ADR 0075) on top; R271 reads a grenade's statuses as the player's own.

What it doesn't:
- **Statuses from a burst.** A burst puts nothing on the enemies it catches. Fragmentation's bleed, the incendiary's burn, the
  flashbang's blind, the EMP's disrupt and the riot foam's ensnare all need it. Wicked and Shock and Awe would hear them (R271).
- **No hit.** The riot foam deals no damage and isn't a hit, so it sends no `grenade_hit`, but it still ensnares, after 0.5 s.
- **The fire pool.** The incendiary leaves a 10 s, 5 m pool. Grenade Radius doesn't widen it.
- **Mini grenades.** The cluster scatters 8, each landing 2 to 5 m out and bursting 0.08 to 0.32 s later, so an enemy takes the
  few near it.
- **Machines only.** The EMP's damage reaches machines and nothing else. Fights know which targets are machines (ADR 0035: target 2),
  and ADR 0075 makes machines immune to most statuses.
- **Capacity.** Riot foam and the cluster carry 1; R271 didn't give the others' (the concussion's is 3).

## Questions for the source (R274)

- **A status's damage:** whether the fragmentation's bleed and the incendiary's burn tick for the player's own status damage (as a
  weapon talent's bleed does), or for an amount of their own (as a skill's own status does, ADR 0015), and if their own, what.
- **Each status:** the default length for enemies of Bleed, Burn, Blind, Ensnare and Disrupt from a grenade (several are inferred),
  and whether Status Effects and the enemy's resistance shorten each as for any other status.
- **The fire pool:** how often it ticks, for how much, whether it puts or renews the burn on an enemy in it, whether an enemy stays in
  it, and whether it hurts the player.
- **The cluster:** how the 8 mini grenades are placed (random angles, a fixed pattern), whether each is a grenade hit or a kill for the
  talents (R271 reads the files both ways), and whether Fireworks Show or Hoarder reads them.
- **The EMP:** which enemies count as machines for its damage (the pack's target 2 alone?), and whether its disrupt is the skills'
  Disrupt (ADR 0035).
- **The riot foam:** whether an ensnared enemy fires (ADR 0017's control statuses), and whether its ensnare sets off talents hearing
  statuses (Wicked, Shock and Awe) or a `grenade_hit` (Over the top's status route, R271 (inf)).
- **The flashbang:** what blind does to an enemy in PvE (its fire, its accuracy), and whether its 20 flat is a hit.
- **Capacity and throwing:** each grenade's capacity, and whether all share the concussion's throw (0.75 s), wait (1.9 s) and 2 s fuse.

## What R274 reads

R274 is answered (2026-12-22, readings only, ShadeTech, docs/reviews/R274_SOURCE_REVIEW.md). (inf) marks ShadeTech's
inferences; nothing is checked in the game.

- **A status's damage:** the player's own, every 0.5 s: bleed the curve x 45, burn the curve x 50, each x (1 + Status Effects), as a
  weapon talent's. Grenade and explosive damage don't raise it.
- **Lengths:** bleed 10 s, burn 7, blind 7, ensnare 7, disrupt 15, each x (1 + Status Effects), then x (1 - resistance), 0.5 s at least.
- **The fire pool:** no damage of its own. For 10 s it puts the standard burn on enemies within a fixed 5 m, and doesn't renew one (inf).
  Most burning enemies run out of it (inf); a heavy stays and would get a second burn. It doesn't hurt the player.
- **The cluster:** a fixed pattern, 4 mini grenades at 4 to 4.1 m and 4 at 2.1 to 4.9 m, bursting 0.08 to 0.32 s after landing. At the
  base 2 m radius none reaches the landing point. By distance from it, in one mini grenade's full damage: 0 at 0 m, 0.10 at 1 m, 0.41 at
  2 m, 1.16 at 3 m, 1.13 at 4 m, 0.71 at 5 m, 0.10 at 6 m, 0 at 7 m. The mini grenades set off no talent (inf).
- **The EMP:** of the pack's targets only target 2 takes its damage, and what its -1 mitigation does isn't in the data. Its disrupt is the
  skills' Disrupt (inf).
- **The riot foam:** its ensnare goes on 0.5 s late, with no hit. An ensnared enemy still fires after a stagger and 1 to 2 s (inf). Wicked,
  Shock and Awe and Over the top's status route hear it.
- **The flashbang:** a blinded enemy doesn't fire at all (inf). Its 20 damage is a hit.
- **Capacity:** 3, and 1 for the riot foam and the cluster. All share the 0.75 s throw, the 1.9 s wait and the 2 s fuse.
- **Past grenades:** by the same behavior file, burn and disorient stop most enemies' fire too, which corrects R110. A burning ordinary or
  veteran enemy runs without firing; an elite, a Hunter or a rogue agent runs to cover and may fire blindly from it; a heavy keeps firing. A
  disoriented enemy of any kind doesn't fire (inf). Fights stop an enemy's fire only for a shock, and a machine's for a disrupt (ADR 0035).

## The owner's calls (2026-12-22)

1. **Enemy fire: as R274 reads it.** Blind and disorient stop any enemy's fire. Burn stops a normal or veteran enemy's; an elite, a
   Hunter, a rogue agent or a heavy on fire can still shoot. It holds whatever puts the status on, a skill or a talent as well as a
   grenade, so builds that blind, disorient or burn take less damage in fights with enemy fire. That's a deliberate change of results,
   for the ledger. It corrects R110's reading, under which ADR 0017 let only shock stop fire.
2. **The cluster lands 3.5 m off the enemy being shot,** where its pattern does the most: about 1.1 mini grenades' full damage there.
   Everyone else takes theirs by their own distance from where it lands. Aimed at the enemy itself it would do nothing at the base radius.
3. **The fire pool is left out.** The burst puts one burn on each enemy it catches, and the result says the pool isn't played.
4. **Hoarder's extra enemies setting stops adding Grenade Damage** outside grenade fights too. R271 reads the extra damage as a second hit,
   which fights throwing a grenade play. It's a pack change, asked for with this ADR's rows.

Decided by precedent, without asking: **the EMP's damage is left out** and its disrupt kept, as ADR 0035 plays the EMP skill. Only machines
take the damage, and what its -1 mitigation does isn't in the data. The result says so.

## The design

- **Rows:** each grenade as a `simulation.grenades` row, chosen like the concussion grenade; none by default.
- **Stage 5, statuses from a burst:** a grenade row may name statuses put on each enemy a burst catches, the player's own, heard as
  `status_applied`, with Status Effects and resistance as R274 reads them. A row with no damage puts its statuses on without a hit.
- **Stage 6, enemy fire:** which statuses stop an enemy's fire, read per firing enemy's profile from the pack, as disrupt's is (ADR 0035),
  and spent through the same credit as shock's, so one attacker's share stops however many statuses hold it.
- **Stage 7, the cluster:** its mini grenades around a spot off the enemy, each a burst of its own that no talent hears.
- **The rows:** ShadeTech's, after the engine, with each grenade's coverage.

## Plan

1. R274: the readings above. Readings only, no candidate. Sent 2026-12-22 (ShadeTech), answered 2026-12-22 (`63edb7e`).
2. The owner's calls on what the source leaves open: made 2026-12-22, above.
3. The engine, stage by stage, with tests.
   - **Stages 5 and 6, built 2026-12-22** (`GrenadeStatusTests`, `StatusStopsFireTests`): `statuses` and `leavesOut` on a grenade's row, a row
     with statuses and no damage, the `grenade_effect` event, and `enemy_blind_stops_fire`, `enemy_disorient_stops_fire` and
     `enemy_burn_stops_fire`. No result moves until a pack has them. Calls made in the engine, for the rows request to confirm or correct:
     - The riot foam's 0.5 s is part of its fuse (2.5 s), since nothing happens at its burst.
     - A status goes on whole at any distance the burst reaches, and not on an enemy the burst kills.
     - A second burst renews a running status and is a `grenade_effect` again, but no new `status_applied`.
     - Creeping Death spreads a grenade's status from the enemy being shot, as it does a talent's; not from the others.
     - A burst's status on the enemy being shot starts bonuses that wait for one newly on (Ember Engine), as a shot's does.
     - A skill's own burn stops fire as a talent's does. On an enemy the player has moved on from, it does so for one application more at
       most, not to the end of the skill's use.
     - Without talent triggers no status stops fire, as ADR 0035 has it for disrupt: a skill's burn is kept in such a fight, but its blind isn't.
   - **Stage 7, built 2026-12-22** (`GrenadeScatterTests`): `scatter` on a grenade's row. By R274's placement it does the source's damage at
     each distance, at 2 m of radius and at 3 m, within 0.03 of a mini grenade. Calls made in the engine, for the rows request to confirm or
     correct:
     - The grenade lands square to the enemies' line, so no neighbour is nearer for being on one side.
     - The pattern has no fixed direction, so each throw turns it at random.
     - A mini's kill is an ordinary kill to talents, as a blast's is, but no grenade's.
4. The rows from ShadeTech, adopted byte for byte.
   - R276 sent 2026-12-22 (ShadeTech): the six grenades' rows, the three stats that stop enemy fire, Over the top on
     `grenade_effect`, `hoarder_extra_enemies` out of Grenade Damage, coverage, figures, and the engine's calls above to confirm or correct.
   - Adopted 2026-12-22 (`r276.candidate.1`), its figures reproduced (`GrenadeRowsTests`). It refines call 1 by the files (inf): blind and
     disorient don't stop Jasinski, Keiko Nakama or Marguerite Steel, typed as raid bosses, whose reaction is empty; burn stops Mayhem, who
     has no blind fire; and target 2's machines, immune anyway, are 0 throughout. The engine's calls hold but one the files don't settle:
     whether a second burst renews a running status, which matters most for two riot foams in a row (IN_GAME_CHECKLIST.md).
   - The owner's call, 2026-12-22: Atomize widens a thrown grenade as well as raising its damage, as in the source. Fights play only the
     damage until ShadeTech's row (ADR 0079).

## Consequences

- A build can throw its specialization's grenade, and talents hearing statuses hear what it puts on.
- A fight without a grenade moves only by call 1: with enemy fire, and a blind, disorient or burn on the enemy firing.
