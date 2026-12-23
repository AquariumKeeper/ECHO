# ADR 0071: Disruptor Rounds, Electromagnetic Accelerator, Geri and Freki, Primer Rounds and Rule Them All in fights

Status: Accepted, 2026-12-16, on R254's readings and the owner's calls below, and done 2026-12-17: the five engines and their rows
(`r255.candidate.1` and `r256.candidate.1`). Proposed 2026-12-14, when the owner chose it after ADR 0070.

## Context

Five exotic weapon talents that change damage are `unmodeled` in the pack: no fight rule plays them, and their weapons fight as if they
had no talent. The 2026-12-14 coverage refresh (SIMULATOR_COVERAGE_SURVEY.md) counts 9 unmodeled entries. These five are the ones that
change the player's damage. The other four don't: Reassigned and Perfect Reassigned add special rounds to the sidearm, Fireworks Show
changes grenades (fights throw none), and Transfusion repairs allies and skills.

| Talent | What its text says | What the source holds (UNMODELED_TALENTS_SOURCE_REVIEW.md) | What fights would need |
| --- | --- | --- | --- |
| Disruptor Rounds | hits mark the enemy and add a stack to the player (up to 50). Deploying a non-shield skill spends the stacks: marked enemies are pulsed (1 to 10 stacks), also disrupted (11 to 25) and also disoriented (26 to 49) for 5 s. At 50, so is every hostile within 10 m of a marked one. A marked enemy's death triggers it at once | rule `warlock_talentrule_exotic_lmg_kac_01`, with tiers at 10, 25, 49 and 50 stacks, 5 s and 10 m | marks per enemy (ADR 0061), a stack count on the player, statuses put on enemies by a skill's deploy (ADR 0055) |
| Electromagnetic Accelerator | a shot deals 0% to 100% weapon damage by how long the trigger was held | game code (`TalentCounterSniper*` attributes); 0% to 100% over 2 s | a charge time before each shot, and the damage share it gives |
| Geri and Freki | each trigger pull fires both barrels. Right-shoulder hits add offensive primers and left-shoulder hits add defensive ones. Hits from one shoulder detonate the other shoulder's primers: each offensive primer deals 100% weapon damage, and each defensive one gives +4% bonus armor and "+10% amplified damage to armor plates" for 5 s. Primers count double at 10 stacks | game code (`TalentDoubleBarrelPOF*` attributes); up to 10 primers | two barrels a pull, a shoulder for each shot, primers on the enemy, and their detonation |
| Primer Rounds | damaged enemies lose 50% burn resistance for 5 s | rule `talentrule_specialization_flamethrower_sidearm`: a 5 s debuff | a burn resistance on enemies for the debuff to remove |
| Rule Them All | when a status is put on the player, 50% of the ammo in the next magazine puts that status on the targets (in combat only) | rule `talentrule_exotic_weapon_ouroboros_rule_them_all`; the status it puts on lasts 2 s | statuses on the player (ADR 0018 puts them on from enemy fire), a magazine count, and statuses put on enemies from hits |

Fights already have much of this:

- marks on enemies (ADR 0061);
- skill events and the talents that hear them (ADR 0055);
- control statuses on enemies, and the talents that read them (ADR 0018, 0019);
- statuses put on the player by enemy fire (ADR 0018);
- counts from hits (ADR 0059);
- shots counted from hits (ADR 0062);
- reach on the `enemySpacing` line (ADR 0013).

Fights have nothing for a charge time, two barrels, shoulders or enemy resistances. They put statuses on for their full length, with no
resistance (ADR 0068, call 17).

## Proposal

Each talent works on the enemy being shot. Others reach it only through the spacing line. Where the source leaves something open, the
owner chooses, the pack carries it as an assumed output, and the result's note names it.

1. **Disruptor Rounds:** each hit marks its enemy and adds a stack, up to 50. A non-shield skill's deploy (or a marked enemy's death)
   spends them: each marked enemy takes the tier's statuses for 5 s, and at 50 stacks so does every enemy within 10 m on the spacing line.
   The pulse, disrupt and disorient are those fights already model, so its damage comes from the talents that read them. Fights deal no
   damage from the statuses themselves.
2. **Electromagnetic Accelerator:** the trigger is held for an assumed charge time before each shot. The time is the owner's call:
   the full 2 s, or a share chosen for the build. The shot deals the share of its damage the charge gives (linear unless the source
   says otherwise). The hold adds to the time between shots.
3. **Geri and Freki:** each pull fires both barrels, two shots' worth of pellets for two rounds (as the source says). Fights have no
   shoulders, so how shots are spread across them is the owner's call: all right shoulder (offensive primers that never detonate), or
   alternating shoulders (each swap detonates the other side's primers). Offensive detonations deal 100% weapon damage each, doubled at
   10 primers. The defensive primers' bonus armor follows the same rule as other bonus armor (ADR 0020).
4. **Primer Rounds:** it does nothing in a fight, as fights give enemies no burn resistance (ADR 0068, call 17). The note says so,
   unless the source shows a resistance that changes a burn's damage or length on the enemies fights hold.
5. **Rule Them All:** a status put on the player by enemy fire arms the next magazine. Half its rounds put the same status on the
   enemy hit, for 2 s. Which rounds (the first half or every other one) follows the source. It applies in fights only, which are always
   in combat.

## Questions for the source (R254)

- **Disruptor Rounds:** what adds a stack (each hit, each pellet, or each shot), and whether a refreshed mark adds one. What the
  trigger does at each tier: the statuses, their lengths, and whether they are put on through the normal status actions (so resistances
  and immunities apply). What counts as a non-shield skill, and whether a death triggers the 50-stack reach.
- **Electromagnetic Accelerator:** the charge curve (linear from 0 to 2 s?), whether a full charge does more than 100%, whether the
  hold delays the next shot or runs alongside the weapon's fire interval, and whether a held charge can be kept.
- **Geri and Freki:** what "both barrels" does to the pellets, rounds and fire interval. What adds a primer (each hit, each pellet or
  each pull), how long a primer lasts, what detonates it, and what "doubled at 10" doubles. Whether the offensive detonation's damage is
  weapon damage (with crit and headshot) or a blast.
- **Primer Rounds:** whether any enemy fights hold has burn resistance, and what that resistance does to a burn (its length, its damage
  or both).
- **Rule Them All:** which statuses it copies, the 2 s length, which rounds in the magazine apply it, and whether a second status on
  the player before the magazine starts replaces or adds to the first.

## R254's readings (2026-12-15)

Readings only, from the current build (ShadeTech's `R254_HANDOFF.md`, packet `r254-readings-v1`). Nothing is runtime-verified.

- **Disruptor Rounds:**
  - **Stacks:** each projectile damage event adds a stack, so each pellet does (inferred), up to 50. No weapon filter.
  - **Marks:** a hit on a marked enemy adds one. Marks have no timer: they last until the stacks are spent, the player dies or the
    rule ends.
  - **What the stacks put on:** at 1 to 10 stacks, a pulse; from 11, Disrupt too; from 26, Disorient too, each for 5 s through the
    normal status action (so resistances likely apply). At exactly 50, the same on every enemy within 10 m of a marked one. The 49
    tier is set but never read.
  - **When:** any skill deploy but the shield's spends the stacks and resets them to 0. A marked enemy's death spends them only at 50.
  - **Open:** what the pulse does, and whether a skill's projectiles (a turret's rounds) add stacks.
  - Fights have no pulse status, so a pulse puts nothing on.
- **Electromagnetic Accelerator** (the Nemesis):
  - **Data:** +100% at full charge, after 2 s, as a cap (inferred). An uncharged shot deals the weapon's damage, a full one twice it
    (inferred).
  - **Holding:** a charge can be held up to 20 s, then the rifle fires by itself.
  - **In code:** the curve's shape, whether the hold adds to the 1.2 s between shots, and which bucket the increase joins.
- **Geri and Freki** (The Ravenous):
  - **The fire event:** 2 bullets a round at 142.9 each, 240 rounds a minute, a 30-round magazine. Whether a pull spends one round or
    two is in code.
  - **Primers:** debuffs on the target, at most 10, refreshed by a new one. What adds one, which shoulder fired and how long one
    lasts are in code.
  - **Offensive primers:** each detonates for the weapon's top damage (inferred). Whether that is weapon damage with crits or a
    blast is in code.
  - **Defensive primers:** they give (× 2 at 10 or more) × primers × 4% of the player's armor as bonus armor for 5 s. They also raise
    the player's bullet damage to armor plates by 1 + (× 2 at 10 or more) × primers × 10%, for 5 s: × 3 at 10 primers, not a flat
    10%.
- **Primer Rounds:**
  - **The debuff:** a shotgun hit takes 0.5 off the target's burn resistance for 5 s, refreshed by each hit.
  - **Enemies have burn resistance:** normal 0, veteran 0.2, elite 0.25, named 0.35, at every difficulty. Machines (Warhounds,
    tanks, drones, turrets, Hives) and a few bosses are immune (1.0 or more).
  - **What resistance does:** it scales a burn's length by (1 − resistance) and leaves its ticks alone. A burn under 0.5 s isn't
    put on. So with the debuff, a burn lasts × 1.5 on a normal enemy, × 1.25 on an elite, and × 0.5 on a normal immune machine.
  - **When:** the resistance is read as a burn goes on (inferred). The debuff must already be on, and a running burn isn't
    lengthened.
- **Rule Them All** (the Ouroboros):
  - **Which statuses:** 10 of them: Bleed, Blind, Burn, Disorient, Disrupt, Ensnare (both), Poison, Pulsed and Shock. The copy
    lasts 2 s.
  - **Which rounds:** the first half of the magazine (rounds left > magazine − int(magazine × 0.5)), a miss using one up.
  - **Taking a status:** only a newly added one, in combat. The latest before the reload wins.
  - **When it fires:** the reload arms the magazine, and a reload with nothing stored ends it early. A status picked up during a
    buffed magazine waits for the next reload.

## The owner's calls (2026-12-16)

1. **Electromagnetic Accelerator:** every shot holds the full 2 s charge. The hold comes after the rifle's 1.2 s cycle, so it fires a
   shot every 3.2 s at twice its damage. The charge is taken as linear, and the result's note names the assumption.
2. **Geri and Freki:** the shoulders swap at each reload. A magazine's hits add one shoulder's primers, and the next magazine's first
   hit detonates them. Right-shoulder (offensive) magazines come first.
3. **Primer Rounds:** fights keep enemies at 0 burn resistance (ADR 0068 call 17 stands). The debuff takes 0.5 off it for 5 s from each
   hit, so a burn put on while the debuff is on lasts × 1.5. A running burn isn't lengthened. Since `r269.candidate.1` (ADR 0075) the
   0.5 comes off the enemy's own resistance, so the burn lasts × 1.5 only on enemies that resist none.
4. **Disruptor Rounds:** only the player's weapon hits add stacks and marks. A skill's rounds don't.

These follow the readings where the source settles them, and are taken as they stand unless the owner says otherwise:

- **Disruptor Rounds:**
  - **Statuses:** a pulse puts nothing on, as fights have none. Disrupt comes from 11 stacks and disorient from 26, each for 5 s. The
    49 tier is unused.
  - **When:** a marked enemy's death spends the stacks only at 50.
- **Electromagnetic Accelerator:** the increase is its own factor on the shot's damage, × (1 + charge share).
- **Geri and Freki:**
  - **Rounds and primers:** a pull spends one round (the source's 30-round magazine, 2 bullets a round). Each bullet that hits adds a
    primer to its enemy, up to 10, and primers last until detonated.
  - **Offensive detonation:** each primer is a blast of the weapon's top damage on that enemy, as the player's talent damage, with no
    crit or headshot. The total doubles at 10 or more, as the defensive side's does.
  - **Defensive detonation:** it gives the bonus armor, and raises the player's bullet damage to armor by the factor R254 read, both
    for 5 s.
- **Rule Them All:**
  - **What arms it:** a status that enemy fire puts on the player arms the next reload, and the latest such status wins.
  - **The rounds:** the first half of that magazine puts the status on each enemy it hits, for 2 s. The rounds are counted as they
    leave: 15 of 30.

## Plan

1. R254: the readings above, from the current build. Done (2026-12-15).
2. The owner's calls, recorded here. Done (2026-12-16).
3. The engine work, with tests: a charge time on a weapon, two barrels and shoulders, a stack count spent by a skill's deploy,
   and statuses copied from the player to the next magazine. Each lands behind a pack field, so a pack without it is unchanged.
   - **Primer Rounds:** built 2026-12-16, as `simulation.hitResistanceCuts` (PACK_SCHEMA_V2.md). A skill's own burn isn't lengthened:
     its length is the skill's own run (since ADR 0075 the cut also comes off what shortens a skill's burn). Its row came with `r255.candidate.1` (R255), adopted 2026-12-16: the Firestarter's cut of 0.5,
     `burning`, 5 s, and ShadeTech's figures reproduce (PrimerRoundsRowsTests).
   - **Electromagnetic Accelerator:** built 2026-12-16, as `simulation.chargedShots` (PACK_SCHEMA_V2.md): the hold follows the cycle,
     and the bonus scales each hit's damage. Its row came with `r256.candidate.1` (R256).
   - **Rule Them All:** built 2026-12-16, as `simulation.statusCopies` (PACK_SCHEMA_V2.md). A status is kept whichever weapon is in
     hand (the source doesn't say), and the reload arms the magazine as it starts. Its row came with `r256.candidate.1` (R257). The
     copied status ticks since #642, which R257's figures found missing.
   - **Geri and Freki:** built 2026-12-16, as `simulation.primers` (PACK_SCHEMA_V2.md). Each enemy holds one shoulder's primers, and a
     bullet of the other shoulder landing on it detonates them after its own damage. Two bullets a round are the pack's to give (as two
     pellets). Its row came with `r256.candidate.1` (R258), and The Ravenous now fires 30 rounds of two pellets.
   - **Disruptor Rounds:** built 2026-12-16, as `simulation.markStacks` (PACK_SCHEMA_V2.md). Tiers are counted by stacks reached, so a
     pulse tier with nothing to put on is left out of the row, and a death spends the stacks after its kill rules. Its row came with
     `r256.candidate.1` (R259).
4. The rows from ShadeTech, adopted byte for byte: `r255.candidate.1` (2026-12-16) and `r256.candidate.1` (2026-12-17, on the build
   6691917 update). ShadeTech's figures reproduce (PrimerRoundsRowsTests, WeaponTalentRowsTests), but Rule Them All's bleed: it ticks
   now, so it kills sooner and lasts 6.06 s, not 6.49 s. Done.

## Consequences

- Builds with these five weapons fight with their talents, instead of as if they had none.
- Frozen builds carry none of them, so their results don't move. The compare must give the same results.
- Each assumed number (a charge time, a shoulder pattern) is named in the result's note, so a reader knows what was chosen.
