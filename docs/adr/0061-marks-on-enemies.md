# ADR 0061: marks on enemies in fights

Status: Accepted, 2026-12-07, on R224's readings (ShadeTech, `docs/reviews/R224_SOURCE_REVIEW.md`) and the owner's
calls, and done (R225 to R227's rows adopted 2026-12-08 as `r227.candidate.1`). Proposed the same day as a plan: with ADR 0060 waiting on R223's rows, the owner chose the coverage survey's "Marks on the
target" next (2026-12-07): Opportunistic, Ostracize, Agonizing Bite and Veer Override. Each reads a setting for whether the enemy
being shot carries a mark; fights put marks on enemies already (ADR 0042's and ADR 0052's), but no rule drives these four.

## Context

The talents and what the pack does today. Each key is a selector with only the value `true`, off unless set, read as set throughout
a fight:

| Talent | Host | Text (pack) | Key | Coverage |
| --- | --- | --- | --- | --- |
| Opportunistic (Perfect) | backpacks (Perfect: The Setup) | Enemies you hit with shotguns and marksman rifles take 10% (15%) more damage from all sources for 5 s | `opportunistic_target_active`: x1.1 (x1.15) on `weapon_damage_multiplier` and `skill_damage_multiplier` | `complete` on R35, the condition a setting |
| Ostracize | the Blacklisters (exotic kneepads) | Shooting an enemy marks it; one mark at a time, for 15 s or until it dies. You take 600% amplified damage from the marked enemy and deal 30% amplified damage to unmarked ones. With one enemy left in combat the mark goes and can't be reapplied | `ostracize_target_unmarked`: x1.3 on `weapon_damage_multiplier` | `complete` on R35, the condition a setting; the 600% isn't in the pack |
| Agonizing Bite | the Diamondback | It marks a random enemy within 20 m (the closest if none); hitting it consumes the mark for a guaranteed crit at +20%, then 5 s of guaranteed crits; a new enemy is marked afterwards and at each reload | `agonizing_bite_marked_shot`: x1.2 on `weapon_damage_multiplier` (the marked hit's own guaranteed crit isn't in the pack) | `partial`: omits the 40 m PvE range (text 20 m) and the 5 s of crits |
| Veer Override | the Apogee Chest Plate | At maximum Apex Engine stacks, enemies your skills damage are marked for 10 s, and you deal 20% amplified damage to them | `veer_override_mark_active`: x1.2 on weapon and skill damage, times `apex_protocol_four_piece`, while `apex_engine_bonus_stacks` is at least 3 | `partial` on `APEX_RATEL_SOURCE_REVIEW.md`: the mark a setting |

What fights have:
- **Marks held on each enemy:** a `buff` rule with a `target_death` reset is each enemy's own, with a `duration`, `noRenew`, and
  `limitStat` (at most so many enemies hold it, the oldest giving way; ADR 0042) or `limitBlocks` (later gains refused while that many
  do; ADR 0052). Modifiers requiring its key apply to the enemy being shot while it holds it.
- **Events:** `hit`, `hit_pellet`, `crit`, `kill`, `reload` and `target_death`; `weaponTags` limits a rule's weapon events to tagged
  weapons (shotguns, marksman rifles; a sawed-off in the sidearm slot is a shotgun). `skill_hit` comes for a damaging skill's hit on
  the enemy being shot only: a skill's area or extra-target hits on other enemies fire nothing, and its burn or bleed ticks aren't one.
- **Several enemies at once** (`enemiesAtOnce`, `enemySpacing`, a distance), moving on as each dies, or one at a time.
- **Damage taken from one enemy:** each attacker's fire reads the keys held on it (ADR 0041), and `enemy_damage_taken_factor` ("Your
  Damage Taken vs Target") already multiplies a term from a key held on the enemy (True Patriot's Blue), outside the damage-taken cap.
  Ostracize's 600% could be another term there.
- **Apex Engine's stacks** are driven: one stack per 50 `hit_pellet`s, up to 3, for 60 s, refreshed.
- **Random draws:** a redirect already draws its receiver at random among enemies; no rule picks a mark that way.
- **Forced shots:** `forceHeadshot` with `forceCritical` (ADR 0023) makes a hit a critical headshot. Nothing forces a critical body
  hit alone, nor crits for a time: a crit-chance bonus is clamped at 60% (`effective_critical_hit_chance`).
- **Not there:** a key on for enemies *without* a mark (Ostracize's "unmarked"); rows could stand in for it (an unconditional x1.3
  and a cancelling term requiring the mark) if the source's bonus works that way. (R224: it doesn't; the 30% runs only while a mark
  exists. See 3b.)

## Questions for the source (R224)

1. **A first reading** of each on build 6644249 (Y8S4): listeners, attributes, PvE values and timings, and PvP values; whether the
   Perfect Opportunistic differs only in its 15%.
2. **Opportunistic:**
   - Which hits apply it: each pellet? Shotguns and marksman rifles by class, a sawed-off in the sidearm slot too? Only the player's?
   - Does a new hit renew the 5 s? Does "from all sources" reach the player's skills, statuses and blasts?
3. **Ostracize:**
   - What marks: a hit, any damage, only the first hit on an enemy? With a mark on, does shooting another enemy move it or nothing?
   - Is "unmarked" every enemy without the mark, the enemy being shot included before its first hit lands? With one enemy at a time
     (each arriving as the last dies), is the 30% ever met? Does it reach skills and statuses (the pack: weapon damage only)?
   - The 600%: x7 or x6, on all damage from the marked enemy to the player, inside or outside the damage-taken cap? Does "one enemy left
     in combat" count enemies alive or attacking?
4. **Agonizing Bite:**
   - The range (40 m in PvE?) and how the enemy is chosen. With one enemy, is it always the one marked?
   - What consumes the mark: a hit, the first pellet, a body hit or headshot alike? Is the +20% on that hit only?
   - The 5 s: is every shot a critical hit, headshots too, with any weapon or the Diamondback only? Does it renew while running?
   - When is a new enemy marked: at once, after the 5 s, at a reload, at the marked enemy's death? Does a mark survive a swap?
5. **Veer Override:**
   - Is "maximum Apex Engine stacks" tested when the skill damages (the mark) or when the bonus applies? Is the Apex Protocol
     four-piece needed?
   - Which skill damage marks (hits, area hits on other enemies, ticks, burns)? Does a new hit renew the 10 s? Is the 20% on weapon
     and skill damage alike?
6. **Conditions:** combat, distance, or anything else for each.
7. **Rows and checks:**
   - Rows you'd propose on what fights have, and engine fields where they fall short.
   - In-game checks where the source can't say.

## R224's readings

Answered in ShadeTech (`docs/reviews/R224_SOURCE_REVIEW.md`). Every PvE value the pack has matches; R35's "40 m in PvE,
text 20 m" for Agonizing Bite is two ranges, not a disagreement.
- **Opportunistic** (`talent_gloves_destroy_weakpoint_increases_damage_done_from_all_sources`; the Perfect differs only in 15%):
  - on only with a shotgun or marksman rifle in hand; each damage event of the player's own bullets from one (so each pellet,
    inferred) puts a 5 s debuff on the enemy hit, which each new hit renews. Every enemy hit holds its own (inferred). Turrets don't
    apply it. The first pellet lands before the debuff it applies (inferred);
  - the debuff is a damage-taken modifier on the enemy with no source filter: it reaches the player's skills, statuses and blasts,
    and allies' damage (inferred).
- **Ostracize** (`talent_exotic_ostracize`, a graph):
  - every 1 s the script counts living hostiles within 100 m (in combat with the player while the player is); below 2, no mark can
    be placed and any mark is cleared. **With one enemy at a time it never marks**, so neither the 30% nor the ×7 ever applies;
  - the first hit of the weapon in hand while no enemy is marked marks that enemy for 15 s. No renewal; shooting another enemy does
    nothing; the mark also ends at its death. Skills, turrets and grenades don't mark (inferred);
  - while a mark exists, all the player's damage is ×1.3 (skills and statuses too, inferred), and ×1/1.3 toward the marked enemy:
    ×1.0 there if the engine multiplies the two, ×1.069 if it sums them (in-game item 5). Before the first mark and between marks
    nobody gets it. The marking hit itself gets nothing (inferred);
  - all damage from the marked enemy to the player is ×7 (1 + 6.0). Whether that sits inside the damage-taken cap is engine.
- **Agonizing Bite** (`talent_exotic_rifle_mk3_a`, a graph):
  - the mark goes to a random enemy among those within 20 m when there are two or more, else to the closest within 40 m; the last
    one marked is skipped while another qualifies, and when it is the only one, it can be marked again after 3 s;
  - the player's first bullet hit on it, any body part, consumes it: that hit is a forced crit and ×1.2 taken;
  - then 5 s of forced crits on all the player's bullets, headshots too, past the 60% crit cap; nothing renews it and no mark comes
    meanwhile. The next mark comes as the 5 s end (3 s later on the same enemy alone: about 8 s a cycle with one enemy, inferred);
  - nothing in the script hears a swap, so the mark and the crits reach the other weapon if the script runs while the Diamondback is
    holstered (inferred; engine, as for Busy Little Bee; in-game items 10 and 12);
  - a reload starting, the mark's death to anything else, or its going beyond 50 m (checked from 5 s) removes the mark without the
    crits, and a new one comes 0.2 s later (about 3.2 s on the same enemy alone).
- **Veer Override** (group 691 of Apex Engine's script; needs the four-piece and the chest):
  - Apex Engine's stacks are tested when a skill damages: from the bonus stacks reaching 3 until they clear, each damage event of the
    11 listed skills (and each shot of an assault or sniper turret or the assault drone) marks the enemy it hits for 10 s. Area hits
    mark each enemy they hit (inferred);
    Status ticks and burns don't mark (inferred; in-game item 14);
  - no renewal while marked (inferred), and no cooldown (the 5 s attribute isn't read). The mark holds its 10 s if the stacks clear;
  - the mark is ×1.2 on all the player's damage to that enemy, weapon and skill;
  - Apex Engine's driver matches the planner's (one stack per 50 hits, up to 3, 60 s), except for its decay of 2 hits a second (1
    with two Guardian skills, paused 10 s by one).
- **In-game checks:** R224's items 1 to 15.

## Decision

The owner's calls, 2026-12-07, on what R224 leaves open:
1. **Ostracize follows the source.** Driven fights with several enemies at once mark and give the 30% while a mark exists; a fight
   with one enemy at a time never marks, so it gives neither the 30% nor the ×7, overriding the setting. The ×7 is a term of
   `enemy_damage_taken_factor` from the enemy holding the mark, outside the damage-taken cap (True Patriot's Blue's shape; where
   the game puts it is in-game item 7). Static and preview results keep the setting.
2. **Agonizing Bite is modelled in full:** the marked hit's forced crit and +20%, the 5 s of forced crits past the cap, the mark
   re-arming after the crits (3 s later on the same enemy alone) and 0.2 s after a reload (3.2 s alone), and the pick: random
   among enemies within 20 m when two or more are, else the closest within 40 m, skipping the last one marked.
3. **Veer Override marks the enemy being shot.** Fights send skill hits for that enemy only; marks a skill's area damage would put
   on others are left out, and the result says so. Building them is for later, if wanted.
4. **The order:** Opportunistic, then Veer Override, Ostracize and Agonizing Bite.

So, in driven fights:
- **Opportunistic:** each landed pellet or bullet of a shotgun or marksman rifle (`hit_pellet` with weapon tags) puts a 5 s mark on
  the enemy hit, renewed by each hit, every enemy its own. The marking shot isn't raised; later ones are. While an enemy holds it,
  all the player's damage to that enemy is ×1.1 (×1.15): weapon hits, skill hits, status ticks and blasts. Allies' damage isn't in
  fights.
- **Veer Override:** while Apex Engine's stacks are full (read before the event, as gates are), a skill hit marks the enemy being
  shot for 10 s, not renewed; while it holds the mark, all the player's damage to it is ×1.2. The four-piece and the chest gate the
  gain, not the effect. Every damaging skill in the pack is of a listed family, so no skill filter is needed.
- **Ostracize:** with two or more living enemies, the first `hit` (every weapon hit in a fight is the weapon in hand's) while no
  enemy is marked marks that enemy for 15 s, not renewed, ending at its death or when fewer than two are left. While some enemy
  holds the mark, all the player's damage is ×1.3, and ×1/1.3 to the marked enemy; the marked enemy's damage to the player is ×7.
- **Agonizing Bite:** as above, the Diamondback's own script on the player.

Choices this ADR makes where R224 leaves the source open (each to revisit on its in-game check):
- **Factors on one enemy multiply** (Opportunistic's ×1.1 and Veer Override's ×1.2 give ×1.32, where the game might sum them to
  ×1.30), as fights' modifiers on one stat do.
- **Ostracize's ×1/1.3 multiplies** with the ×1.3, so the marked enemy takes ×1.0 (in-game item 5 would show ×1.069 if the game
  sums them).
- **Ostracize's count** is every living enemy of the fight's group (`enemiesAtOnce`), without the 100 m: fights place their enemies
  well within it. It changes at deaths and arrivals, so the mark clears at once, not at the source's next 1 s check.
- **Agonizing Bite's mark and crits survive swaps** and reach the other weapon, as R224 infers (in-game items 10 and 12).
- **Apex Engine's hit decay** (2 hits a second, 1 with two Guardian skills, paused by one) stays out, as the driver has it now, and
  the result says so: a slow weapon builds stacks here that it wouldn't in the game, so Veer Override can mark where the game
  wouldn't.
- **Where the settings stand** (as ADR 0060's item 4): fights without talent triggers, and static and preview results, keep each
  setting. Agonizing Bite in a fight without a distance steps aside to its setting (its 20, 40 and 50 m need one), and says so.
  Veer Override in a driven fight without skills holds its key off and names the talent, as Protector without a shield does (ADR
  0058). Ostracize with one enemy at a time is the owner's call 1: nothing.

## Plan

1. **Readings** (R224): sent as ShadeTech, answered in `96b09c9`.
2. **The owner's calls** (2026-12-07, above). This ADR is accepted.
3. **The engine:**
   - 3a. **A damage-taken factor held on each enemy, on all the player's damage.** Fights now read a key held on an enemy in part:
     weapon hits read the enemy being shot's keys; a skill's amounts are read as it deploys, from the enemy being shot then (live
     rates apart); status ticks and blasts take the shot enemy's state wherever they land, plus ADR 0046's `takenFactor` on one
     status and a blast's `receiverFactor`. So the new field is one factor applied everywhere, as `takenFactor` is: a key held on
     an enemy (a buff reset on `target_death`) multiplies every part of the player's damage that enemy takes while it holds it, by
     a stat read once with the key on as the fight starts: weapon hits, skill hits (for each enemy hit, at landing), status ticks
     and blasts. The key stays off in the player's state, so nothing counts it twice, and as for `takenFactor`, no rule's gate,
     `requires` or blast may name it. Opportunistic's and Veer Override's gains fit rules fights have (a per-enemy buff on
     `hit_pellet` with weapon tags; one on `skill_hit` with `whileKey` and `whileFull` on Apex Engine's stacks, `noRenew`).
     **The rows must change:** each talent needs a factor stat of its own (×1.1 or ×1.15; Veer Override's ×1.2 times the
     four-piece, without the stacks' `when`, which belongs to the gain and would read the stacks' setting, 0, as the fight starts).
     The pack's modifiers on `weapon_damage_multiplier` and `skill_damage_multiplier` stay for static and preview results; with the
     key hidden in fights they no longer apply there. The static modifier's stacks `when` is arguably wrong too, as the mark holds
     its 10 s after the stacks clear: a question for the rows.

     BUILT 2026-12-07 as `simulation.takenFactors` (`{ key, stat }`, PACK_SCHEMA_V2.md). The committed pack had no rows until R225's
     were adopted.
   - 3b. **Ostracize's gates:**
     - a player-side key on while any enemy holds a per-enemy key, for the ×1.3. It reaches the player's damage through the player's
       state, so ticks and blasts take it as they take any player-side key (from the enemy being shot); that they land on others
       with it is right here, as the ×1.3 reaches every unmarked enemy;
     - a buff's gain gated on a count of living enemies (a `count` rule's key, which gates can't read now), and the mark cleared
       when the count falls below it;
     - the ×7 and the ×1/1.3 on the one mark: the ×7 is read in the attacker's own state, which drops a 3a key, so the mark needs
       two keys held together (a visible one for the ×7, as True Patriot's Blue, and a 3a factor key for the ×1/1.3), or the
       attacker's fire reads hidden keys. 3b decides which.

     BUILT 2026-12-07 as three trigger fields (PACK_SCHEMA_V2.md). One mark at a time is Camaraderie's `limitStat` with
     `limitBlocks` and `noRenew`. A `whileKey` may now name a count's condition that follows the group, and `endsWithGate` ends the
     mark on every enemy holding it when that count fails; with one enemy at a time the count is that one enemy, so nothing marks
     there (the owner's call 1), and the result says so. `anyKey` is a key on the player while any enemy holds the mark, for the
     ×1.3. For the ×7, 3b chose **the attacker's fire reading its hidden keys**: the mark is one key, a 3a factor key for the
     ×1/1.3, and an enemy's own fire reads the factor keys it holds, so a modifier on `enemy_damage_taken_factor` with the mark's key
     reaches that enemy's fire alone. One key keeps the mark's two effects from drifting apart. The only factor keys before it,
     Spontaneous Combustion's, touch burn damage alone, so no result moves.
   - 3c. **Agonizing Bite's mark:** a forced critical hit without a forced headshot, forced crits for a time past the clamp, a mark
     that re-arms after a delay and at a reload, a pick among enemies in reach (random within one range, else the closest within
     another, skipping the last), and its fall-off at 50 m.

     BUILT 2026-12-07 as `simulation.roamingMarks` (PACK_SCHEMA_V2.md): one row a talent, with the mark's key, the factor stat, a key for
     the run of crits, the two reaches and the four times. The mark is a state of the fight's own, not a trigger rule: its search, its
     consumption and its removals are the source's graph, and the factor is read once with the mark's key on, which then stays off in
     the player's state as a 3a key does. Choices where the source is open:
     - **The fall-off at 50 m never comes:** fights don't move their enemies, so a marked one stays within the far reach.
     - **The consuming shot** is the mark's forced crit; the run covers the shots after it. A shotgun's other pellets in that shot (on
       the other weapon) roll as usual.
     - **A down** takes the mark off, as a reload does, and nothing is searched until the player is up; the run goes on through it.
     - **A reload counts as it begins,** not as a rotation books it, so one taken back (a refill on arrival) takes nothing.
     - **The skip of the last marked** holds in both picks, the random one and the closest: the closest other in reach comes first.
     - **Without a fight distance** the talent steps aside to its setting, as the Decision says.
     The committed pack had no row until R227's was adopted. No result moved with the engine.
   - **3d, a factor on armor alone** (2026-12-28, asked for in ShadeTech's ARMORED_MARKS_HANDOFF.md section 3): `armorOnly` on a
     `takenFactors` row. Mosquito Song's and Sledgehammer's marks raise any damage to an armored enemy, by the source, while fights gave
     them as Damage to Armor, which skills' direct hits and talents' explosions don't have. BUILT 2026-12-28. The factor goes with the hit's armor factor,
     so it never multiplies what health takes. Choices:
     - **A mark is the enemy's, not the weapon's.** A weapon talent's key that a row names isn't copied per weapon in a rotation. The
       marks run in a script on the enemy, so they last through a swap, and Sledgehammer on both weapons is one mark, applied once. ShadeTech's
       R289 reads it so too: an enemy runs one copy of the script. Its factor is read with the talent's weapon in hand.
     - **Two talents on one key with different factors** (Sledgehammer and its Perfect, one on each weapon) take the one
       furthest from 1. Which of them marked the enemy isn't followed.
     - **Echoes and shares** copy what a hit dealt, its factor included, as for the other rows; a share takes its receiver's on top.
     The committed pack had no such row, so no result moved with the engine. Both marks' rows came with `r289.candidate.1` (adopted 2026-12-29), which also
     has `noRenew` on Sledgehammer's.
4. **Rows:** asked of ShadeTech after each stage: Opportunistic's and Veer Override's after 3a, Ostracize's after 3b, Agonizing
   Bite's after 3c, each with the talents' text, coverage and figures. Then their adoption, recorded in the ledger. Opportunistic's
   and Veer Override's went as R225 (ShadeTech), on r223.candidate.1 and 3a's engine (#569). Ostracize's went as R226
   (ShadeTech), on 3b's engine (#571); it also asks how the 30% and the settings should sit beside the driven keys.
   Agonizing Bite's went as R227 (ShadeTech), on 3c's engine (#573); it also asks for the source's retry when nobody is in
   reach, and whether a static setting for the run of crits is wanted.

   Answered in ShadeTech, `e4e9ca8` and `be1df9e`: `r225.candidate.1` on r223, `r226.candidate.1` on it and
   `r227.candidate.1` on that, adopted together 2026-12-08 as r227 (FEATURE_LEDGER "Marks on enemies in fights"). The rows are as
   asked:
   - **R225:** the two marks' buffs and factor stats with `takenFactors` rows; Veer Override's static modifiers lose the stacks' `when`,
     as the mark holds its 10 s after the stacks clear.
   - **R226:** the count, the mark (`limitStat`, `whileKey` on the count, `endsWithGate`, `anyKey`), its `takenFactors` row and the
     x7 in `enemy_damage_taken_factor`. The 30% moves to the either-mark key, and `ostracize_target_unmarked` is removed: set, it would
     count twice in fights. Static results read "a mark exists" and "this target holds it".
   - **R227:** the `roamingMarks` row with the source's 0.5 s retry, and `agonizing_bite_crits` as a setting with no static effect, as
     the pack has no forced-crit stat.
   - Each talent's coverage is `partial`, with R224's omits.

   ShadeTech's figures reproduce (MarksOnEnemiesRowsTests). R227's handoff asks why a rotation swapping after each kill swaps only
   twice: that is ADR 0005's rotation, which swaps only to a weapon with rounds left and never reloads a holstered one; the owner
   keeps it (2026-12-08).

## Consequences

Before the rows were adopted, fights read each setting: on or off for the whole fight. Since they are, driven fights put the marks on
enemies as the source does, and each result says where a setting still stands. A fight with one enemy at a time gives nothing for
Ostracize: the source never marks there.
