# ADR 0075: Enemy status resistance in fights

Status: Accepted, 2026-12-20, on R267's readings and the owner's calls below. Proposed 2026-12-18 (#659); the partial-talents survey
(#654) ranked it second, after body parts (ADR 0074).

## Context

Fights put every status the player puts on an enemy on for its full length, lengthened only by the player's own duration factors.
No enemy resists one: ADR 0068 (call 17) took that for Amalgam, and ADR 0071 (call 3) kept it for Primer Rounds. The source gives
enemies resistances, and several talents' coverage names the gap:

| Talent | What the source does | What fights do |
| --- | --- | --- |
| Primer Rounds | cuts burn resistance by 0.5; a burn lasts (1 − resistance) of its length (R254) | burns last × 1.5 on every enemy |
| Actum Est | shock resistance adds the role's; Hunters aren't held by shock (R243, R110, R160) | full-length shocks |
| Reassigned (and Perfect) | resistance and diminishing returns shorten its statuses (R243) | full length |
| Disruptor Rounds | the status files name disrupt and disorient resistances and immunities (inference) | full length |
| Apex Predator | whether resistance scales its 3 s disorient is open (R173) | a plain 3 s |
| Rule Them All | whether resistance shortens the 2 s copy is open (R254) | the player's factors only |

Beyond those talents, every status from talents, skills and gear (burn, bleed, poison, shock, ensnare, blind, disorient and disrupt)
lasts its full length on every enemy.

R254 read burn resistance in full:
- **By role:** normal 0, veteran 0.2, elite 0.25, named 0.35, at every difficulty.
- **Immune:** machines (Warhounds, tanks, drones, turrets, Hives) and a few bosses, at 1.0 or more.
- **What it does:** it scales a burn's length by (1 − resistance) and leaves the ticks alone. A burn under 0.5 s isn't put on.
- **When:** read as the burn goes on (inferred). A running burn isn't lengthened.

Fights already know each target's role: `enemy_target_role_index` reads the profile's role (profiles 1 to 3 normal, 4 veteran, 5 and
6 elite, 7 to 20 named). Profile 6 (elite Hunters) is the default target, so resistance would shorten statuses in default fights.

## Questions for the source (R267)

- **By status:** each status's resistance for each role (normal, veteran, elite, named), and whether it's the role's value added to a
  base, as Actum Est's shock reading says.
- **Immunities:** which enemy kinds are immune to which statuses (machines, Hunters to shock, bosses), and which of the pack's target
  profiles (1 to 20) are those kinds.
- **What resistance does:** for each status, whether it shortens the length only (as for burns) or the effect too, and whether the
  0.5 s floor holds for every status.
- **Diminishing returns:** what they are, which statuses they cover, and how a status put on again shortens, if the data says.
- **Order:** whether the player's Status Effects bonus and talents' duration bonuses apply before or after resistance, and whether
  resistance below 0 is clamped (Primer Rounds' × 1.5 rests on it not being).
- **Sources:** whether resistance shortens skills' statuses (a Firefly's blind, a Chem Launcher's burn), control statuses, status copies
  (Rule Them All) and statuses spread or passed on.

## What the source says (R267)

Read from build 6691917 (packet `r267-readings-v1`, `ee7efcd2…1aad`; ShadeTech's R267_SOURCE_REVIEW.md). **(inf)** marks an
inference.

- **One formula for every status.** An enemy's resistance to burn, bleed, poison, shock, ensnare, blind, disorient or disrupt is its
  all-status base + that status's base + its role's term (normal 0, veteran 0.2, elite 0.25, named 0.35) + a difficulty term that is 0
  at every difficulty. The bases default to 0; progressions set them. A total of 1 or more is immunity.
- **The pack's profiles** (majority values; the review gives every count):

  | Profile | Burn | Bleed | Poison | Shock | Ensnare | Blind | Disorient | Disrupt |
  | --- | --- | --- | --- | --- | --- | --- | --- | --- |
  | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
  | 2 (turrets) | immune | immune | immune | 0 | immune | immune | immune | 0 |
  | 3 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
  | 4 | 0.2 | 0.2 | 0.2 | 0.2 | 0.2 | 0.2 | 0.2 | 0.2 |
  | 5 (tanks) | 0.25 | 0.25 | 0.25 | 0.6 | 0.75 | 0.25 | 0.25 | 0.25 |
  | 6 (Hunters) | 0.5 | 0.5 | 0.5 | 0.5 | 0.5 | 0.5 | 0.5 | 0.5 |
  | 7 to 10 | 0.35 | 0.35 | 0.35 | 0.35 | 0.35 | 0.35 | 0.35 | 0.35 |
  | 11 (rogue agents) | 0.6 | 0.6 | 0.6 | 0.6 | 0.6 | 0.6 | 0.6 | 0.6 |
  | 12 | 0.35 | 0.35 | 0.35 | 0.85 | 0.85 | 0.35 | 0.35 | 0.35 |
  | 13 | 0.35 | 0.35 | 0.35 | 0.7 | 0.85 | 0.35 | 0.35 | 0.35 |
  | 14 Keener | 0.6 | 0.6 | 0.6 | 0.6 | 0.6 | 0.6 | 0.6 | immune |
  | 15 Jasinski | immune | 0.35 | 0.35 | 0.7 | 0.85 | 0.35 | 0.35 | 0.35 |
  | 16, 17, 19 | 0.35 | 0.35 | 0.35 | 0.35 | 0.35 | 0.35 | 0.35 | 0.35 |
  | 18 Steel | immune | 0.35 | 0.35 | immune | 0.35 | 0.35 | 0.35 | 0.35 |
  | 20 Crooked Man | 0.35 | 0.35 | 0.35 | 0.85 | 0.35 | 0.35 | 0.35 | 0.35 |

  The minorities: profile 3 has 6 legendary enemies at 0.25 and 15 to 17 immune props; profile 4 one immune prop; profile 5 six Cleaner
  tanks immune to burn and 8 at 0.5 ensnare; profile 6 two Hunters immune to everything; profile 13 thirteen immune to burn and 10 at
  0.6 ensnare.
- **What it does:** it shortens the length by (1 − resistance) and nothing else. No status's rule reads it, so a shock's, an ensnare's
  or a blind's effect acts in full while it lasts, and ticks are unchanged. A length under 0.5 s isn't put on (every status but Pulsed,
  an empty one). Only two Hunter declarations aren't held by shock.
- **Order:** the applier's length, with Status Effects and talents' duration bonuses, comes first; the target's resistance then
  multiplies it **(inf)**. The enemy's formula has no clamp; whether the engine clamps below 0 is native code.
- **Sources:** every status goes on through one of two calls, neither with a field that skips resistance. A given length (a skill's,
  Rule Them All's 2 s, a spread's) replaces the default length, and resistance then shortens it **(inf)**.
- **Diminishing returns** are in the data: +0.40 a status put on to its group (damage over time: burn, bleed, poison; crowd control:
  shock, ensnare, blind, disorient, disrupt), falling 0.09 a second, limit 0.9, 0.5 s immune after. Whether they reach enemies, and how
  they combine with resistance, is native code.
- **Changers:** among gear and talents, only Primer Rounds (−0.5 burn). Two Directive modifiers change every status (+1.0, −0.25), and
  seasonal, Dark Zone and Escalation scripts change it too. Burn, bleed and poison ticks are also scaled by damage-type mitigation, a
  separate mechanism.

## The owner's calls (2026-12-20)

1. **On in every fight.** Resistance follows the source by default. Statuses against veterans, elites and named enemies get shorter,
   halved on the default target (profile 6), and frozen builds with statuses move; the ledger records it.
2. **A profile's most common value.** Each profile takes its majority declaration's resistance for each status. Props, legendaries and
   other minorities drop out (the table above).
3. **No clamp.** A resistance below 0 lengthens the status, as the data has it: Primer Rounds' −0.5 keeps burns at × 1.5 on normal
   enemies and gives × 1.25 on elites.
4. **Diminishing returns left out.** Fights apply resistance only, and results note that diminishing returns aren't played.

## The design

- **Resistance stats:** the pack gives each of the eight statuses a resistance stat for the enemy being hit, read from that enemy's
  `enemy_target` profile at the majority values, as fights already read its armor and health. A simulation row names them by status.
  1 or more is immunity.
- **The length:** a status the player puts on an enemy lasts its length × (1 − resistance), after the player's own factors, from
  every source: talents, gear, skills, control statuses, copies and spreads. One that would last under 0.5 s isn't put on. The effect
  acts in full while on, and ticks are unchanged.
- **Primer Rounds:** its cut (`hitResistanceCuts`) subtracts from the enemy's burn resistance while it holds, with no clamp, in place
  of today's (1 + cut).
- **Not played:** diminishing returns, mission and seasonal modifiers, damage-type mitigation of ticks, and the two Hunter declarations
  shock doesn't hold. A fight whose statuses meet resistance notes it.
- **The rows:** ShadeTech's (R269): the eight resistance stats by profile, the simulation row naming them, and the talents' coverage.

## The proposal (as proposed, before R267)

- **Resistance stats:** the pack gives each status a resistance stat for the enemy being hit, read from that enemy's profile, as fights
  already read its armor and health. Immunity is a resistance of 1 or more.
- **The length:** a status the player puts on an enemy lasts its length × (1 − resistance), after the player's own factors, unless
  R267 says otherwise. One that would last under 0.5 s isn't put on. Primer Rounds' cut subtracts from the resistance.
- **Diminishing returns:** only if R267 finds them in the data; otherwise the result notes them.
- **The rows:** ShadeTech's: the resistance stats, a simulation row naming them, and the talents' coverage.
- **Open for the owner after R267:** the defaults, statuses with no reading, and skills' statuses. R267 read every status and found
  skills' statuses shortened like any other, so only the defaults stayed open; the calls above settle it.

## Plan

1. R267: the readings above. Readings only, no candidate. Delivered 2026-12-19.
2. The owner's calls on what the source leaves open, recorded here; the status becomes Accepted. Done 2026-12-20.
3. The engine work, with tests: the resistance row, the shortened length, the floor and the cut.
   - Stage 1 built (`StatusResistanceTests`): `simulation.statusResistance`, each enemy's resistances read with its profile, the
     length and the floor on every status the status state puts on (talents, gear, Amalgam, copies, traps, blasts, marks, spreads,
     pass-ons, control statuses, skills' statuses on other enemies), and the cut coming off the resistance. A spread's given length meets the receiver's resistance
     again, as R267 reads a given length (inf).
   - Stage 2 built (`StatusResistanceTests`): a skill's own status on the enemy being shot, which its schedule times. It lasts its
     window × (1 − resistance) after its last application, its ticks stopping there, or doesn't go on (immune, or under the floor),
     in every fight with skills. The schedule stays the profile-free one (sequences need the same timing on every profile), so a
     resistance below 0 can't run it past its schedule.
4. The rows from ShadeTech (R269; R268 went to ADR 0074's follow-up rows), adopted byte for byte, with their coverage. Adopted
   2026-12-21 (`r269.candidate.1`): the eight stats and their curves match the table above, and ShadeTech's figures reproduce.

## Consequences

- Statuses on veterans, elites and named enemies get shorter. Status damage, and talents keyed on a status being on the target, fall against those
  targets, and immune enemies take none.
- Primer Rounds' × 1.5 falls to the game's values: × 1.5 on normal enemies, × 1.25 on elites and × 1 on the default Hunters. The cut
  comes off an immune enemy's resistance too, so under it a turret burns for half the length, and Jasinski and Steel (1.35) for 0.15 of it, as
  R254 reads the source (inf). This ADR first said an immune enemy's burns still wouldn't go on, which its own design didn't give.
- Frozen builds whose fights put statuses on veterans, elites or named enemies move, resistance being on by default. The compare
  will list them when the rows arrive.
