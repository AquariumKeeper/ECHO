# ADR 0073: Unbreakable's repair, read from its script

Status: Accepted, 2026-12-18, on R263's readings and the owner's calls below, and done that day: the engine (#653) and the rows
(`r264.candidate.1`). Proposed 2026-12-17, when the owner chose it while ADR
0072's rows were out (R262).

## Context

Two chest talents repair armor when it breaks:

> When your armor is depleted, repair 95% of your armor. 60s cool down. (Perfect: 100%, 55 s.)

Fights have played them since ADR 0005:
- **The ready rule:** `unbreakable_ready`, a `ready` rule on `armor_break`, holds the cooldown: 60 s, or 55 s for the Perfect.
- **The repair:** while it's ready, a hit that breaks the armor repairs `character_armor` × 0.95 (1 for the Perfect) at once, through
  `estimated_armor_repair_on_depletion`. The hit's overflow has already gone to health, and a hit that also downs the player repairs nothing.
- **What it isn't:** it isn't scaled by Incoming Repairs, Repair Skills or Skill Efficiency, and other talents don't hear it as a repair.

The coverage is `unknown` for Unbreakable: "graph units and applied repair amount not established". Perfect Unbreakable is `complete`,
on parameters alone.

ShadeTech's review (`UNBREAKABLE_SOURCE_REVIEW.md`, build 6518373) traced the chain without reading what it does:
- **The rule:** `talentrule_chest_when_armor_breaks_get_free_repair_and_armor_kit_runskillscript` runs `skillscript_chest_unbreakable`.
- **The graph:** it has listeners for the amount and the cooldown, and `MaxPlayerArmor`, `ChangeHealth` and `Delay` nodes.
- **Perfect:** the Perfect's rule comes from its parent only by partial evidence.

R261 read a script graph's behavior (Reassigned's), so this one can be read the same way.

## Questions for the source (R263)

- **The amount:** a share of max armor, of missing armor, or other; what "max armor" includes (bonus armor, armor kits' bonus); and
  whether a cap applies.
- **The timing:** at the breaking hit, or after the `Delay` (and how long); whether the breaking hit's overflow reaches health first.
- **The "armor kit" in the rule's name:** whether it also grants, refunds or counts as an armor kit, fires the kit's event, or reads kit
  bonuses.
- **The cooldown:** whether it starts at the repair or at the break; whether it's ready at the start; whether going down or dying resets
  it.
- **Which breaks count:** a break by a status tick; armor broken while bonus armor is left; a break while the player is already down.
- **Scaling:** Incoming Repairs, Repair Skills, Skill Efficiency, or anything else on the repair.
- **As a repair:** whether other talents hear it as the player's repair or heal (ADR 0058's `talent_repair`).
- **Perfect Unbreakable:** whether it runs the same script with its own values, and anything else it adds.

## What the source says (R263)

ShadeTech read the graph from build 6691917 (`docs/reviews/R263_SOURCE_REVIEW.md`, packet `r263-readings-v1`). Nothing is
runtime-verified; **(inf)** marks an inference.

- **The amount:** `MaxPlayerArmor` × P0 (0.95; Perfect 1.0), one `ChangeHealth` repair, armor only, with overheal off **(inf)**. It runs
  only at 0 armor, so it is also that share of the missing armor. Max armor reads as the pool without bonus armor **(inf)**: the pack's
  `character_armor`.
- **The timing:** at once, on the damage event, after the hit's overflow has reached health **(inf)**. The graph's only `Delay` is the
  0.5 s before the script ends.
- **No armor kit:** the kit parts are in two older rules, both `_UNUSED` and not attached. P1 is 0 and nothing reads it.
- **The cooldown:** a P2 timer (60 s; Perfect 55 s) starts at the repair. It is ready at the start. Nothing resets it on a down or a
  death **(inf)**.
- **When it repairs:** whenever armor is at 0 or below and the wearer is alive, not downed and not bleeding out. It checks on any damage
  taken, of any source, and when a cooldown ends. So **a cooldown that ends with armor still at 0 repairs at once**, and any damage at
  0 armor while ready repairs.
- **Scaling:** the graph reads only P0, P2 and max armor. Whether `ChangeHealth` applies Incoming Repairs is code (as R148 found).
- **As a repair:** whether other talents hear it is code (as R247 found for Anomaly's heal).
- **Perfect Unbreakable** runs the same rule and script with its own values **(inf)**.

Fights agree on the amount, the timing, no kit, the cooldown's start, ready at the start, and no repair on a down. Status ticks on the
player already count: they come through the same damage path as hits (ADR 0018). Fights differ in repairing only on the breaking hit.

## The owner's calls (2026-12-18)

1. **Follow the script.** While it's ready, the repair also lands on any damage that leaves armor at 0 or below without downing the
   player, and at the moment it becomes ready with armor still at 0 and the player up. The cooldown starts at that repair.
2. **Unscaled.** No Incoming Repairs, as R240's call keeps that bonus to skill repairs. An in-game check.
3. **A talent's repair.** It sends `talent_repair` (ADR 0058), as Anomaly's heal and Makeshift Repairs do. An in-game check.
4. **The cooldown runs on** through downs and deaths. Fights already do this: no timed key resets on either.

## Plan

1. R263: the readings above. Readings only, no candidate.
2. The owner's calls on what the source leaves open, recorded here; the status becomes Accepted.
3. The engine work, with tests:
   - **A new player event, `depletion_repair`,** sent at each repair `estimated_armor_repair_on_depletion` makes. Ablative Nano-Plating
     also hears `armor_break`, so a repair outside a break can't send that.
   - **Repairs at 0 armor:** in a fight with a rule on `depletion_repair`, the repair also lands outside a break, as call 1 says.
     Without one, as with today's rows (the cooldown on `armor_break`), only a breaking hit repairs, so a repair outside a break can't
     run without its cooldown.
   - **`talent_repair`** at each repair, call 3.

   Built 2026-12-18.
4. The rows from ShadeTech (R264), adopted byte for byte: both ready rules on `depletion_repair`, and both talents' coverage. Done
   (2026-12-18, `r264.candidate.1`).

## Consequences

- A build that breaks armor again within the cooldown, and still has armor at 0 as it ends, repairs then rather than at the next break.
- Talents that hear `talent_repair` hear Unbreakable's repair.
- Frozen builds carry neither talent, so their results don't move.
