# ADR 0039: Hunter's Fury and Virtuoso in fights

Status: Accepted, 2026-11-25, and done: the readings (R173), both sets' engine parts and their rows (`r176.candidate.1`). With ADR 0038's first sets driven, the owner chose these two next from its later sets.

## Context

Both sets' bonuses come from kills and the distance to them. Fights know both, but today the bonuses stay the user's settings:

| Set | What the pack says | Its setting in fights |
|---|---|---|
| Hunter's Fury (Apex Predator) | +20% amplified weapon damage against enemies within 15 m. A weapon kill of one disorients other enemies within 5 m (10 m with Overwhelming Force) and amplifies weapon damage by 5% for 10 s (30 s with Endless Hunger), up to 5 times | `hunter_fury_target_within_15m`, on or off. The kill stacks aren't in the pack |
| Virtuoso (Symphony) | a kill beyond 25 m, or within it, gives its side's weapon damage (doubled by Fortissimo) and bonus armor or headshot damage for 15 s. Kills in alternating ranges build stacks; at 4 (3 with Accelerando) both sides at 1.5 times for 15 s | `symphony_range_buff`: within, beyond or both |

R169 (ShadeTech, section 6) read both a first time, from the source without running it:
- **Hunter's Fury:** every 0.1 s hostiles within 15 m get a taken ×1.2 for projectile damage from the wearer, dropped by a 0.5 s check beyond it. A debuffed
  enemy killed with a weapon: disorient 3 s around it, and a stack. Each stack is a modifier of its own, ×1.05 on projectiles, so 1.05^n (inferred), beside the
  ×1.2. One timer, restarted by each kill, ends them all together.
- **Virtuoso:** on a kill, by the distance to it, beyond 25 m or within; each side starts its own 15 s. +1 stack only when the kill is in the other range from the
  last one. At the threshold the big bonus, both × 1.5 for 15 s, and no kill counts while it's on.

What the engine has, and lacks (as of the plan; 3a below has since built the first one's fallback, the stacks' duration and fallback, and the blast's reach):
- **A condition by the fight's distance** (`distance` with `within`), but such a rule refuses a fight without a distance. Only bands may fall back to the user's
  setting there (`assumeWithoutDistance`).
  Hunter's Fury's condition as bands, with a second value on its selector, could use that today.
- **Kill stacks within a range** (`stacks` on `kill`, `within`, `refresh`), but a stacks rule's duration is fixed (`durationStat` is for `buff` and `ready` rules), and
  without a distance an event's `within` counts as met, so they would gain on every kill there.
- **A status on other enemies around a kill** (`blasts`, where enemies have a spacing), with a fixed reach: the 10 m of Overwhelming Force has no field
  (`withinStat` is for pass-ons). Nor has a blast a gate on the dead enemy: it would disorient around a kill beyond 15 m too.
- **A buff on a kill beyond a range:** `within` has no opposite. A `whileStatAtLeast` on a stat that a distance band turns on would do for a buff
  (exactly 25 m falling in the far band), but not for stacks.
- **A count of alternations** between two ranges: nothing whole. A buff on a kill within, reset by a kill, can say the last kill was within; stacks on a kill beyond have no gate.
- **A threshold a talent lowers** (4, or 3 with Accelerando): `count` is fixed and `maxWith` only raises a cap. The pack's `symphony_trigger_stacks` is a
  stat that no rule field reads.
- **The pack's `symphony_range_buff`** is one selector, so both sides' ordinary bonuses can't be on together; two sides need keys of their own.

Most fights are at one distance, where Virtuoso never alternates. Target distances (`targetDistances`, P10) give kills in both ranges.

## Questions for the source (R173)

1. **Hunter's Fury, the debuff:** what it needs (line of sight, alive, hostile), whether range is to the player at the hit, and what it reaches (weapon hits; a skill's
   bullets; talent damage sized from weapon damage).
2. **The kill:** whether the enemy must be debuffed as it dies or within range, which kills count (the weapon in hand, any weapon; burns and talents), and whether
   the killing shot's own damage reads the stack.
3. **The stacks:** whether they multiply (1.05^n), whether a kill at 5 stacks restarts the timer, and what clears them.
4. **The disorient:** its duration, whether it counts as the player's status (for talents reading statuses), its reach from the dead enemy, and any cooldown.
5. **Virtuoso, the kill:** which kills count (skills, statuses, allies), how the distance is measured, and exactly 25 m.
6. **Its ordinary bonuses:** whether both sides run at once, whether a kill on the same side restarts its 15 s, and what a swap does.
7. **Its stacks:** the first kill's, how long they last, whether a same-side kill resets or leaves them, and what else clears them.
8. **The big bonus:** whether it replaces the ordinary two, whether kills during it start them, and what state the count is in when it ends.
9. **Bonus armor:** what a start, a restart and an end do to spent bonus armor (25%, 37.5%).
10. **Rows:** what the pack would hold (a key a side, the stacks, the kill stacks' multiplier), and which engine fields.

### R173's readings

R173 (ShadeTech, R173_SOURCE_REVIEW.md), read from the source without running it:

**Hunter's Fury**
- **The debuff** goes on by a check each 0.1 s of hostiles within 15 m, with no line of sight, and off by one each 0.5 s at 15 m or more. A hit doesn't test the distance.
- **Its ×1.2 and the stacks' ×1.05 are for projectiles.** Striker's and Heartstopper's bonuses have the same filter. The pack's `weapon_damage_multiplier`, which holds all
  three, also feeds Afterburn, Regicide and Plague of the Outcasts. Afterburn (a script's health change) and Regicide (an explosion) aren't projectiles, so take none of it
  (inferred); Plague is hard-coded and open. Status ticks aren't projectiles. A turret's or drone's bullet is open.
- **A kill counts** when the enemy holds the debuff as it dies, the wearer is its killer, and it names a firearm, in hand or not. A skill's kill doesn't; which weapon a burn's or a
  talent's kill names isn't in the data.
- **The stacks** multiply, each a modifier of its own (inferred: 1.05^5 = 1.276, and × 1.2). A kill at 5 restarts the one timer, 10 s or 30. Only that timer, or losing the talent, clears them, and they need
  no debuff. The killing shot doesn't read the stack it earns (inferred).
- **The disorient** is around the dead enemy, 5 m or 10, however far the wearer is from those it reaches, for an explicit 3 s; whether the engine scales that by Status Effects isn't in the data. It counts as the
  player's status (inferred). No cooldown.

**Virtuoso**
- **A kill:** any of the wearer's that isn't wildlife or their own object, with no big bonus on. Nothing tests the weapon. The distance is from killer to killed at the kill; exactly 25 m is within.
- **Both ordinary sides run at once,** each with its own 15 s, restarted by a kill on its side. Fortissimo (chest) doubles the weapon damage only.
- **The stacks:** +1 when a kill is on the other side from the last, which starts as within: a first kill beyond gives one, a first within none. A same-side kill leaves them. They don't expire, and
  only the big bonus's end, or the set being put on again, clears them. A swap changes nothing: every class's bonus is on, and the weapon in hand reads its own.
- **The big bonus** starts on the kill that reaches 4 (3 with Accelerando, the backpack's), sets both sides at × 1.5 in place of the ordinary amounts, and lasts 15 s. Kills do nothing meanwhile. Its end
  takes everything off and sets the count to 0, keeping the last side.
- **What any of it does to spent bonus armor** isn't in the data.

**The rows** R173 suggests: the stacks' bonus as five `mult` modifiers of 0.05, each `when` the count is at least 1 to 5 (no pack formula uses a power); Virtuoso's ordinary
bonuses gated on the big bonus's key being off. Fights leave out the debuff's 0.1 s and 0.5 s edges.

Eleven in-game checks.

## Decision

The owner's calls (2026-11-25):
1. **Without a distance** both sets' rules step aside and the keys stay the user's settings, and the result says so.
2. **Kills:** Hunter's Fury counts weapon kills; Virtuoso every kill of the player's (weapon, burn, talent, skill).
3. **Virtuoso's bonus armor** follows ADR 0020: a repeat kill refills nothing, the big bonus's start adds the difference, and its end takes what's left.
4. **The bullets-only bonuses leave talent damage:** Hunter's Fury's, Striker's and Heartstopper's stop raising Afterburn and Regicide, by a multiplier of their own in the pack (R174). Plague of
   the Outcasts is open in the source.
5. **A fight's first Virtuoso kill** is from a fresh start: no stacks, the last side within.
6. **The disorient lasts a plain 3 s,** whatever the build's Status Effects.

## Plan

1. **Readings** (R173, readings only), sent 2026-11-24 (ShadeTech). Its item 10 misstated the engine;
   an addendum (`0041c8d`, 2026-11-25) corrects it and gives the owner's first call. Answered `af7d70d`.
2. **The owner's calls,** made (2026-11-25, above).
3. **The engine's fields,** a set at a time, Hunter's Fury first:
   - **3a, built** (2026-11-25), what it needs whatever the readings: `assumeWithoutDistance` on a range, `durationStat` on stacks and a blast's `withinStat`
     (PACK_SCHEMA_V2.md). Tested on test rows over the committed pack; R175's rows use them.
   - **3b, built** (2026-11-25): a blast's `targetWithin` (the dead enemy near the player, so never without a distance), `weaponOnly` (a stacks rule has
     that already, by `weaponTags`) and `fixedDuration`. With it Hunter's Fury needs nothing more.
   - **3c, built** (2026-11-25): `simulation.alternations` (PACK_SCHEMA_V2.md) turns the player's kills into near and far ones and, at the threshold's stat, a full one, with
     the lockout; Virtuoso's three keys are buffs on those events, the ordinary two reset by the full one. Tested on test rows: each key's time equals a replay of the fight's own kills.
4. **Rows:** the bullets-only multiplier first (R174, sent 2026-11-25, ShadeTech), then Hunter's Fury's (R175, sent 2026-11-25, ShadeTech), then Virtuoso's (R176, sent 2026-11-25, ShadeTech). All three
   answered (`3365a49`) and adopted 2026-11-25, each on the one before, with figures in the ledger. As built: Virtuoso's ordinary rows are times `1 - symphony_big_bonus`, as `requires` can't say a
   key is off; the same bullets-only filter is on 26 more talents and four more sets (R174), which stay in `weapon_damage_multiplier` (the non-exotic talents and sets moved to the bullets-only stat with the owner's calls of 2026-11-28; the exotics on 2026-12-29, a later
   batch); exactly 15 m counts as within
   in fights, where the source's check takes the debuff off there.

## Consequences

- Fights with talent triggers at a distance no longer read these settings in a build with the set. Others do.
- Afterburn's and Regicide's figures, in previews and fights, fall for builds that mix them with Striker's, Heartbreaker or Hunter's Fury (decision 4).
- No frozen build carries either set. striker-rifle's frozen breakdown names Striker's at 0 under `weapon_damage_multiplier`, which moves to the new stat with R174's rows.
