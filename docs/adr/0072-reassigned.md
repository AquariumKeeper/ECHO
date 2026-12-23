# ADR 0072: Reassigned and Perfect Reassigned in fights

Status: Accepted, 2026-12-17, with the owner's calls after R261's readings, and done 2026-12-18: the engine (#649) and the rows
(`r262.candidate.1`). Proposed 2026-12-17, when the owner chose it after ADR 0071.

## Context

Two chest talents fights don't play (`gear_talent_reassigned`, `gear_talent_perfect_reassigned`, both `unmodeled`):

> Killing an enemy adds 1 round of a random special ammo into your sidearm. Cooldown: 15 seconds. (Perfect: 8 seconds.)

ShadeTech's talent review (`UNMODELED_TALENTS_SOURCE_REVIEW.md`) found a script, `…_grant_special_ammo_skillscript`: 1 round, a 15 s
cooldown (8 s for the Perfect). What a round does, and which kinds the grant picks from, it didn't read.

Fights already hold special rounds apart from a magazine:
- **The rounds** (`kind: "rounds"`, ADR 0043's Hollow-Point): a firing adds rounds to a weapon. While it holds some, its key is on and each
  shot fires one in place of a magazine round. Reloads, swaps and refills leave them.
- **Several kinds** (ADR 0069's shock rounds): a weapon fires the kind granted first until it's spent. Each kind's rule says what its
  rounds do, through a rule gated on its key (Hollow-Point's damage, shock's status).

What Reassigned needs beyond that:
1. **One round,** not a magazine. A `rounds` firing grants a full magazine (or `lessRounds` short of one).
2. **To the sidearm,** not the weapon in hand. A firing grants to the weapon in hand. The kill that grants it is usually the primary's.
3. **A random kind** out of several, each its own key and rule. A `rounds` rule has one key.
4. **The other kinds' effects.** Fights know Hollow-Point's and shock's. Others, such as incendiary or explosive, have no rule yet.
5. **A sidearm that fires.** A fight shoots the sidearm only in a weapon rotation that holds it. Otherwise its rounds sit unused.

## Questions for the source (R261)

- **The grant:** which kinds the script picks from, and with what weights; which kills count (the player's weapon kills, any kill, or
  skill and status kills); whether the cooldown starts at the grant or at the kill; whether a grant adds to rounds left or replaces them,
  and any cap; whether the sidearm must be equipped, and what happens with it in hand.
- **Each kind's round:** what it does on hit, through the rule `combatsystem.juice` ties to it (as R184 found for Hollow-Point): its
  damage, its status and the status's length, and whether it reaches pellets or only the first.
- **The rounds' life:** whether a reload, a swap or a kill keeps them, and the order against the sidearm's other special ammo.
- **Perfect Reassigned:** anything besides the 8 s.

## R261's readings

ShadeTech's `R261_SOURCE_REVIEW.md` (build 6691917, packet `r261-readings-v1`, `01be28d2…1189`). Nothing in it is runtime-verified;
**(inf)** marks ShadeTech's inferences.

- **The grant:** the talent runs its script, not a rule. On a kill credited to the wearer, of a hostile that isn't a companion, it adds
  one of three currencies to the sidearm, picked at random with no weights (equally likely, inf):
  - **Incendiary:** burn on each hit, 5 s × (1 + burn duration bonus), ticking as `burn_tick_damage`;
  - **Explosive:** bleed on each hit, 7 s × (1 + bleed duration bonus), ticking as `bleed_tick_damage`, and on each hit an instant
    120 × the skill curve × (1 + blast damage) as bleed damage (79,635 with no bonus; `explosive_damage` is the pack's nearest stat, inf);
  - **Taser:** shock on each hit, 3 s × (1 + shock duration bonus), with no tick.

  In PvP the list is Incendiary or Explosive. Hollow-Point and High Velocity aren't in it.
- **Which kills:** no weapon, source or status test, so skill and status kills count (inf). The talent's internal name ("kill status
  effected") is its older version's.
- **The cooldown** starts at the grant, which comes at the kill. Kills during it are lost.
- **Adds:** a grant adds; no currency has a cap.
- **Not set in the data:** the amount and the cooldown. The graph's `Number of Stacks` and `Cooldown` are never set (read literally,
  0 rounds every 0.1 s), and nothing reads the talent's own values (1 round; 15 s, Perfect 8 s). The engine presumably binds them. That's
  an in-game check.
- **Each round's status** comes with every projectile hit, chance 1 for a player. Each pellet is its own hit (inf). Statuses an enemy
  already has aren't tested.
- **The rounds' life** is native, as R39, R184 and R243 found: a swap keeps them (inf), and a weapon fires one ammo type at a time (inf).
  The order beside Hollow-Point isn't in the data.
- **Perfect Reassigned** also attaches the older talent rule. On a defeat or a down of an agent that isn't the wearer, a friend or
  neutral, it grants 1 round of Incendiary, Explosive or High Velocity (at random) to the sidearm slot, on its own 8 s cooldown. So
  Perfect may grant twice for one kill (inf). High Velocity's rule adds stagger, which fights don't have.

## Decision

The owner's calls, 2026-12-17:

1. **The amount and cooldown are the talent's text:** 1 round a grant, a 15 s cooldown (8 s for the Perfect), starting at the grant.
   Kills during it grant nothing. The result lists it as an in-game check.
2. **Any kill credited to the player grants:** weapon, skill and status kills alike.
3. **Perfect Reassigned runs both grants, as the data reads:** the script's (Incendiary, Explosive or Taser) and the older rule's
   (Incendiary, Explosive or High Velocity), each on its own 8 s cooldown. A High Velocity round fires with no effect in fights.

Each grant picks its kind with the fight's random draws, equally likely. The rounds go to the sidearm whatever is in hand, add to its
rounds of that kind, and follow ADR 0069's order: the kind granted first fires until it's spent. A fight without the sidearm in its
rotation never fires them, and the result says so.

## Plan

1. R261: the readings above. Readings only, no candidate. Done.
2. The owner's calls, recorded above. Done.
3. The engine work, behind optional pack fields on a `rounds` rule, with tests. The grant fires `on: kill` with `every` for its cooldown:
   gear talents already hear `kill` for weapon, skill and status kills. What's new (built 2026-12-17):
   - `grantRounds`: a grant of so many rounds, not a magazine;
   - `toSlot`: a grant to a named slot's weapon, not the weapon in hand;
   - `oneOf`: a grant of one kind out of several, picked at random.

   Explosive rounds' instant hit is a blast (ADR 0013) on `hit` with `onTarget`, landing on the enemy hit as ADR 0062's Binary Trigger
   explosion does. Two small changes let it be one: its `whileKeys` may name rounds keys, and with `onTarget` its `within` may be 0, so it
   reaches nobody else. Each kind's status is a status rule on `hit` with the kind's key as `whileKey`, as St. Elmo's shock is.
4. The rows from ShadeTech (R262), adopted byte for byte: both talents' grants, and the Incendiary, Explosive, Taser and High Velocity
   kinds' keys and rules. Done (2026-12-18, `r262.candidate.1`).

## Consequences

- Builds with either talent and a sidearm in their rotation fight with its rounds. Without a rotation holding the sidearm, the result says
  the rounds go unused.
- Frozen builds carry neither talent, so their results don't move.
- If an in-game check finds another amount or cooldown, or that Perfect grants once, the rows change, not the engine.
