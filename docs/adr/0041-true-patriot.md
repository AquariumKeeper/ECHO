# ADR 0041: True Patriot in fights

Status: Accepted, 2026-11-25, and done: the readings (R179), the engine and the rows (`r180.candidate.1`, adopted 2026-11-26). While Breaking Point's rows wait on ShadeTech (ADR 0040, R178), the owner chose True Patriot next.

## Context

True Patriot's four pieces put colours on the enemies the player shoots:

> Enemies you shoot receive stacking debuffs of Red/White/Blue. Changes every 2 seconds. Red: Amplifies the enemy's damage taken by 15%. White: Hitting the enemy restores you and your allies'
> armor by 2% once every second. Blue: Decreases enemy damage dealt by 10%. Full Flag: Enemies that die while under the effect of all three debuffs create a 5m explosion, dealing damage equal
> to their total health and armor. Explosion strength is reduced on Named enemy deaths.

Patriotic Boost (backpack) raises Red to 30%, White to 5% and Blue to 20%; Waving the Flag (chest) makes the change every second. In fights its three settings are the user's:
- `true_patriot_red_active`: Red on the target, a multiplier on the weapon's damage (`weapon_damage_multiplier`).
- `true_patriot_white_ready`: a White repair ready, which fights under enemy fire refuse (`incoming-repair-unsupported`, coverage survey).
- `true_patriot_blue_target`: Blue on the enemy, a stat (`true_patriot_blue_enemy_damage_factor`) that no fight reads.
- Beside them a stat, the rotation's interval `true_patriot_rotation_interval` (2 s, 1 with Waving the Flag), read by nothing. No Full Flag explosion.

R169 (ShadeTech, section 6) read it once, from the source without running it:
- **A clock** steps Red, White, Blue every 2 s (1), not by hits.
- **A projectile hit** puts the current colour on the enemy for 60 s, not renewed.
- **Red:** damage taken ×1.15, from any damage by anyone. **White:** the shooter gets 2% of their maximum armor, once a second. **Blue:** the enemy's damage dealt ×0.9.
- **Full Flag:** an enemy dying or downed with all three explodes within 5 m.

What the engine has, and lacks:
- **A clock of values** (`cycle`, phases from the fight's start), but with fixed boundaries: Waving the Flag's period would need a cycle sized by a stat, or a rule a talent picks. A pack modifier's
  `requires` can read a cycle's value, but a trigger rule can't gate on it: `whileKey` names only another buff, ready or stacks rule's key, and a rule's `requires` no driven key. So nothing
  can put on only the colour the clock shows.
- **A colour on each enemy, not renewed:** a `stacks` rule with `max` 1, a 60 s `duration`, `fromFirstGain` and a `target_death` reset holds one per enemy, and a later hit doesn't move its end
  (as Cover Shooter's timer). `whileKey` can read it for the enemy being shot.
- **Red** as the pack's multiplier reaches the weapon's damage, and its other readers (Afterburn, Regicide, Plague). The source's Red is any damage, skills' and statuses' too.
- **White's repair:** a `grant` of `armor_repair` on a rule with an `every` of 1 s would do, gated on the enemy hit having White.
- **Blue:** the fire the player takes reads `enemy_damage_taken_factor` (the Defender's cut, ADR 0032). Blue would be a term there, held per enemy: in a group each enemy fires its own
  stream, but one target with several attackers is one stream (as ADR 0035 found for disrupt). A decoy's drawn hits don't read the factor.
- **Full Flag:** a blast on a kill (`blasts`, where enemies have a spacing), sized by a stat, but a blast has no gate on keys, let alone on three on the dead enemy. Its size, the dead enemy's health
  and armor, is the chosen profile's (`enemy_target_health`, `enemy_target_armor`) where enemies differ, and no stat holds what's left of them.
- **Allies** aren't in fights.

## Questions for the source (R179)

0. **Which rules:** which is the PvE four-piece rule (`talentrule_gearset_truepatriot_5piece`, named for five pieces), and what `..._bluedebuff_warlock` and `..._6piece_controller` are.
1. **The clock:** when it starts (the set put on, combat, the first hit), whether it runs out of combat, and which colour comes first; whether Waving the Flag keeps the order.
2. **A hit:** which hits put a colour on (pellets, a miss, a skill's or a turret's bullet, a status tick, an explosion); the 60 s, and whether a hit with the colour already on renews it; whether a
   colour holds one stack or several ("stacking debuffs"); whether colours from several players stack. **Whether the hit that puts a colour on reads it:** does it take Red, repair by White, and
   does a kill adding the third colour set off Full Flag?
3. **Red:** what it reaches (weapon, skill, status and talent damage, allies'), and how it adds with other damage-taken and amplified terms.
4. **White:** whose hits and which enemies; the once a second (per player, per enemy); 2% of which maximum; whether it repairs with armor full, repairs health, or armor over its maximum; allies.
5. **Blue:** what it lowers (all the enemy's damage, its statuses', its damage to skills and decoys), and how it adds with other cuts.
6. **Full Flag:** the explosion's damage (the dead enemy's maximum or remaining health and armor, the named reduction, any falloff over 5 m), whose damage it is (talents, kill credit, armor and health factors), its reach, and
   whether enemies it kills with all three explode in turn; "downed" enemies.
7. **Waving the Flag and Patriotic Boost:** read at the start or live.
8. **Rows** and which engine fields.

### R179's readings

R179 (ShadeTech, R179_SOURCE_REVIEW.md), read from the source without running it:
- **The rules:** `talentrule_gearset_truepatriot_5piece` is the four-piece rule; `..._bluedebuff_warlock` today's Blue; `..._6piece_controller` Full Flag. The rest are older versions nothing adds (inferred).
- **The clock** counts Red, White, Blue every 2 s (1 with Waving the Flag), from Red as the set starts, in combat or out (inferred), the order the same.
- **A hit** is a damage event, each pellet (inferred). Red and Blue need the wearer's projectile; White a gun's damage of any source type. A turret's or drone's puts none on. **Each colour lasts 60 s from
  its first hit, isn't renewed, and is one instance per enemy.** The hit that puts a colour on doesn't read it: it takes no Red and repairs by no White.
- **Red** multiplies all damage the enemy takes, from anyone and any source, by 1.15 (1.30), fixed as it starts.
- **White:** whoever shoots the enemy with a gun gets 2% (5%) of the wearer's maximum armor (inferred), once a second for each enemy (inferred), armor only, never over its maximum.
- **Blue** multiplies all the enemy's damage, its own agents' too, by 0.9 (0.8).
- **Full Flag:** an enemy downed or killed with all three hits every other enemy within 5 m once, for `PlayerArmorFinal + HealthFinal + NPCArmorFinal` (named enemies' armor × 0.3), the maximum, with no
  falloff. Whose pools isn't in the data. Nothing stops chains (inferred). Whether a kill adding the third colour sets it off isn't in the data.
- **Patriotic Boost** is read as each colour goes on; whether a running clock picks up Waving the Flag isn't in the data.

Eight in-game checks.

## Decision

The owner's calls (2026-11-25):
1. **Full Flag** is sized by the dead enemy's maximum health and armor, named enemies' armor × 0.3, as the text says.
2. **Red reaches all damage** the enemy takes: weapons', skills', statuses', talents' and Full Flag's.
3. **White repairs once a second for each enemy** with White.

## Plan

1. **Readings** (R179, readings only), sent 2026-11-25 (ShadeTech), answered `1cb6e5e`.
2. **The owner's calls,** made (2026-11-25, above).
3. **The engine's fields,** in stages:
   - **3a, built** (2026-11-25, PACK_SCHEMA_V2.md), on test rows: `scaleStat` on a cycle (its period from `true_patriot_rotation_interval`), `whileValue` (a rule gated on the cycle's colour at the
     event), and `noRenew` on a timed buff (a colour from its first hit, and White's once a second, both held on each enemy). A rule's granted repair no longer refuses a fight under enemy fire.
   - **3b, built** (2026-11-25): in a group, each enemy's fire reads what rules hold on that enemy (its Blue), not the enemy being shot's; one nothing has marked holds none. One target with
     several attackers is still one stream, and a zone mark (ADR 0036) stays the enemy being shot's.
   - **3c, built** (2026-11-25): a blast's `whileKeys` (all on for the dead enemy as its kill comes) and `amountFromVictim` (its maximum health and armor, the armor times
     `victimArmorShare`, a stat read for its own target profile), so a death the blast causes with all three on goes off in turn. The gate is read before the kill's own rules, but after the killing bullet's: a kill whose bullet puts on the third
     colour goes off, which R179 leaves open (an engine choice, for an in-game check). A blast's `receiverFactor` (2026-11-25), a stat read in each
     receiving enemy's own state as the blast lands, lets Red raise Full Flag there (the owner's call 2).
4. **Rows** (R180, sent 2026-11-25, ShadeTech, addendum `dc5a2f7`; answered `c636a67`), adopted 2026-11-26, with figures in the ledger. A fight under enemy fire without
   talent triggers, which R180's ungated repair share would have refused, leaves the repair out and says so.

## Consequences

- Fights with talent triggers would no longer read these settings in a build with the set, and White's repair would no longer refuse a fight under enemy fire.
- Their results move: Red only on enemies that have it, Blue lowering the fire taken, White's repairs, and Full Flag's damage and kills where enemies have a spacing.
- No frozen build carries the set.
- Fights read a gate as it stood before each pellet's event, so a shotgun's later pellets in the shot that puts White on repair by it, and White's repair lands at once rather than over its
  second (R179 gives it a duration of 1 s). The committed `true_patriot_white_repair_percent` needs the repair's own key, so the rows must drop that.
