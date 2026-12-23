# ADR 0074: Body parts in fights

Status: Done, 2026-12-19 (engine #658, rows `r266.candidate.1`; the follow-up shapes for the owner's calls of 2026-12-19 #661,
their rows `r268.candidate.1`, 2026-12-21). Accepted 2026-12-18, on R265's readings and the owner's calls below. Proposed earlier that day (#655), when the owner chose it
after the partial-talents survey (#654), which ranked it first.

## Context

Fights draw each hit as a head or a body hit, by the headshot share (`practical_headshot_share`), and send `headshot` or `body_hit`. A
body hit stands for the chest, the arms and the legs alike. Several talents test the part struck, and their coverage names the gap:

| Talent | What the source tests | What fights do |
| --- | --- | --- |
| Trauma (and Perfect) | bleed on chest hits only (Body, ChestArmor) | bleed on any body hit |
| Breadbasket (and Perfect) | stacks on Body or Arms hits (R163) | stacks on any body hit, legs too |
| Adaptive Instincts | 65 body shots, and 20 leg shots for reload speed (R228) | no leg hits: the leg bonus is the user's setting (ADR 0062) |
| Shakedown | stacks on body shots | stacks on any body hit |
| Entrench (and Perfect) | headshots, helmet hits (HeadArmor) included | headshots |

Three more read weak points or armor plates, which fights don't have:
- **Shakedown:** a bonus when an enemy's weak point is destroyed.
- **In Plain Sight:** its bonus covers weak point damage too.
- **Bewildered:** a hit on an armor plate or a weak point moves nothing.

Weak points and plates belong to certain enemies and carry damage of their own, so they are a bigger step than splitting body hits.
This ADR takes the body parts first and leaves them open.

## Questions for the source (R265)

- **The parts:** which hit-location tags the game gives a projectile hit (Head, HeadArmor, Body, ChestArmor, Arms, Legs, a weak point,
  others), and which of them make a body shot.
- **The talents:** for each talent above, and any other talent, set or skill that tests a hit's location, which tags count.
- **Damage:** whether a hit's damage differs by part, beyond head against body (a limb multiplier, armor by part).
- **Pellets:** whether each pellet has its own location.
- **Weak points and plates:** which of the pack's enemy target profiles have them, for a later stage.

## What the source says (R265)

ShadeTech read build 6691917 (`docs/reviews/R265_SOURCE_REVIEW.md`, packet `r265-readings-v1`), sweeping every talent rule, script
graph, weapon and enemy declaration. Nothing is runtime-verified; **(inf)** marks an inference.

- **The parts:** a hit reports one of 21 part types. `Head`, `Body` (the torso only), `Arms` (hands too) and `Legs` (feet too) are the
  flesh; `HeadArmor`, `ChestArmor` and four limb armors are an enemy's plates, beside weak points, skill proxies, shields and
  `Indestructible`.
- **No shared body shot:** each talent lists its own parts.
  - **Trauma:** blind on `Head`, `HeadArmor`; bleed on `Body`, `ChestArmor`.
  - **Breadbasket:** stacks on `Body`, `Arms`; cleared by `Head` only.
  - **Adaptive Instincts:** body counter on `Body`, `Arms` and their plates; leg counter on `Legs` and leg plates.
  - **Shakedown:** a head hit is `Head` only; every other part adds a stack.
  - **Entrench:** `Head`, `HeadArmor`.

  Fifteen more talents test parts; nearly all count headshots as `Head` and `HeadArmor`, which fights' headshots already are.
- **Damage by part:** each weapon has head, body, arms and legs multipliers. Body, arms and legs are 1.0 on nearly every player
  weapon; the MDR family (Urban MDR, Brain Break, Vindicator) and the 1886 family (1886, The Virginian, Diamondback) have arms and legs
  at 0.85 **(inf: which pack items)**. Feet take 0.5 of a leg hit.
- **Pellets:** each has its own part **(inf)**.
- **Plates and weak points:** most of the pack's enemy profiles mix enemies with and without them; the tanks (profiles 5, 12, 13) are
  always plated. Whether a plate hit also reaches health or armor is native code.

## The owner's calls (2026-12-18)

1. **All torso by default.** The arms and legs shares start at 0, so today's results don't move, the three frozen Breadbasket builds
   included. Users set their own aim.
2. **Weapon multipliers.** An arm or leg pellet deals the weapon's arms or legs multiplier of body damage (0.85 for the MDR and 1886
   families, 1 otherwise). Feet are left out: there's no foot share.
3. **Plates and weak points later.** This ADR does the torso, arms and legs only.
4. **Keep and add.** `headshot` and `body_hit` stay as they are; part events come beside `body_hit`, so only rules that need a part
   move.

## The owner's calls (2026-12-19)

1. **Keep the clamp.** The legs share takes at most what the arms leave, as the pack's formula has it; fights don't refuse arms and
   legs shares over 100%.
2. **Per pellet.** A `perPellet` field on stacks rules: each hit-location event gains once for every pellet that landed there, so
   shotgun pellets count as the source counts them. ShadeTech moves Breadbasket and Shakedown onto it. Counted status rules don't take
   it: no pack rule needs it.
3. **Also on full stacks.** Stacks a `spendsFull` buff spends may gain on more events by an uncounted `also`, and the buff starts on
   whichever fills them. ShadeTech moves Adaptive Instincts' body counter to `torso_hit` and `arm_hit`.

## The design

- **A pack row,** `simulation.bodyParts`, names four stats: the arms and legs shares of body pellets (each 0 to 1, together at most 1;
  the torso takes the rest), and the weapon's arms and legs multipliers. Without the row every body pellet is a torso pellet.
- **The draw:** in a random fight each body pellet draws its part from the shares, from a random stream of its own, so fights draw
  their hits, crits and heads as before.
- **Events:** `torso_hit`, `arm_hit` and `leg_hit`, once a shot that lands a pellet there, beside `body_hit`. Status and stack rules may
  hear them as they hear `body_hit`.
- **Damage:** an arm or leg pellet deals body damage times its multiplier. An average fight deals the shares' blend. Static results
  follow the pack's own formulas, which the rows set.

As built (stage 3): the average fight's blend is the pack's expected shot, whose formula the rows blend (`equipped_weapon_damage`
stays the torso's), so the engine doesn't blend it again. A pellet on a marked zone (ADR 0036) is a weak point, left for later with
plates: it sends `body_hit` as before and no part's event, and deals the zone's damage.

## The proposal (as proposed, before R265)

- **Settings:** the shares of body hits on the chest, the arms and the legs, beside the headshot share. They are the user's assumptions
  about aim, as the headshot share is. Their defaults are the owner's call: all chest would leave today's results as they are.
- **The draw:** each body hit draws its part from those shares, and fights send a part's event (for example `chest_hit`, `arm_hit`,
  `leg_hit`) beside `body_hit`.
- **Damage:** unchanged by part, unless R265 finds otherwise.
- **The rows:** ShadeTech moves each talent's rule to the events the source counts, as R265 reads them.

## Plan

1. R265: the readings above. Readings only, no candidate.
2. The owner's calls on what the source leaves open, recorded here; the status becomes Accepted.
3. The engine work, with tests: the `bodyParts` row, the draw, the part events and the limb damage. Built (`BodyPartsTests`).
4. The rows from ShadeTech (R266), adopted byte for byte: the shares as settings and the multiplier stats, the `bodyParts` row, the
   talents' rules on the part events (Trauma's bleed on `torso_hit`; Breadbasket on `torso_hit` and `arm_hit`; Adaptive Instincts' leg
   counter on `leg_hit`), and their coverage. Adopted 2026-12-19 (`r266.candidate.1`): Adaptive Instincts' body counter stays on
   `body_hit` until `also` reaches stacks a `spendsFull` buff spends, and gains count once per event, not per pellet. The owner's
   calls of 2026-12-19 settle both shapes and the clamp.
5. The engine for those calls, with tests: `perPellet`, and `also` on stacks a `spendsFull` buff spends. Built (`BodyPartsTests`).
   Their rows from ShadeTech (R268), adopted 2026-12-21 (`r268.candidate.1`): all nine stacks rules on a hit location take
   `perPellet`, as each fires on a damage event with nothing grouping a shot (that a pellet is its own damage event is an inference),
   and Adaptive Instincts' body counter gains on `torso_hit` and `arm_hit`.

## Consequences

- With part shares other than all chest, Trauma bleeds less often, Breadbasket stacks less often, and Adaptive Instincts' body
  bonus builds more slowly while its leg bonus is driven by leg hits. Shakedown counts every body hit, so the shares don't move it.
- Three frozen builds carry Breadbasket (party-buffs, prototype-gear and striker-rifle). With the all-torso defaults their results don't
  move.
- Adaptive Instincts' leg bonus is driven by leg hits once its rows move, so a user who set it on gets it only with a legs share.
