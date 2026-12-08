# ADR 0040: Breaking Point in fights

Status: Accepted, 2026-11-25, and done: the readings (R177), the engine part and the rows (`r178.candidate.1`). With Hunter's Fury and Virtuoso then waiting only on rows (ADR 0039, since done), the owner chose Breaking Point next.

## Context

Breaking Point's On Point turns hits into a bonus at a reload. In fights it stays the user's settings, `on_point_active` and `on_point_stacks`:

> Hitting a shot with a Rifle or MMR grants a stack. Max stack is equal to the weapon's Magazine Size. Reloading will grant +2% Weapon Handling and +4% Weapon Damage per stack, for
> 20s. No stacks are acquired while the bonuses are active. The timer running out will refill your magazine. Switching weapons while the bonuses are active will stop the effect and
> refill your magazine. Switching weapons while the bonuses are not active will remove all stacks and refill your magazine.

Point of Honor (9%, backpack) and Point of no Return (40 s, chest) change it. The pack's rows read the stacks, capped at the weapon's magazine, while the key is on, with a rifle or marksman rifle in hand.

R169 (ShadeTech, section 6) read it once, from the source without running it:
- **A stack** a damage event with a rifle or marksman rifle, not on wildlife, while the bonus is off; any source type, dead targets too.
- **No cap in the script:** the magazine only sizes the icon. The text and the pack cap the stacks at the magazine, which fights would pass only after a refill without a reload while the
  bonus is off (Pummel, Full Stop, Steady Handed) or by a shot that damages several times.
- **A finished reload** with stacks starts the bonus, for 20 s (40), and the count goes to 0 with its bonus kept.
- **Its end** refills the magazine.
- **A swap** ends it, or clears the stacks, and refills the weapon put away if it's a rifle or marksman rifle.

What the engine has, and lacks:
- **Stacks by hits with tagged weapons** (`hit` or `hit_pellet`, `weaponTags`), and a `resetOn` a swap.
- **A buff on a finished reload that needs stacks** (`reload_end`, `whileKey` on the stacks), with a duration from a stat (`durationStat`, `on_point_buff_duration`).
- **Gains only while the bonus is off:** a `ready` rule of its own key on the same reload, with the bonus's duration and a swap's reset, is on just when the bonus is off, so a stacks rule can take
  it as `whileKey` (by the validator and a probe of the buff state).
- **The frozen size:** the pack's rows read the live count, so the count has to stay while the bonus runs and go when it ends. Nothing clears stacks at a buff's **end**.
- **A refill as a buff ends:** `refill` comes as a rule fires. Nothing acts on a buff's end.
- **A refill of the weapon put away on a swap:** `refillOnSwap` is a `skill_out` buff's alone (ADR 0033); a rule's `refill` on a swap fills the weapon drawn, or both with `"both"`.
- **Which reload:** one that tops up a part-full magazine starts the bonus too, by the text; a refill (Pummel's, the set's own) isn't a reload.
- **The bonus's weapon:** the rows need a rifle or marksman rifle in hand, so a swap to another class would end it anyway.

## Questions for the source (R177)

1. **The gain:** shots, hits or damage events (pellets, explosive or piercing hits, a kill's own hit, a shot into a dead enemy); skills' and statuses' damage ("any source type") while such a weapon is in
   hand; whether the killing hit counts.
2. **The cap:** whether anything but the icon caps the count, or the bonus.
3. **The start:** which reload event (a top-up, an empty magazine, a reload stopped early, a refill); whether one with no stacks does anything; whether one during the bonus does.
4. **The bonus:** its size fixed at the start, or read live; how 4% and 2% add (with weapon damage, with handling), and what they reach.
5. **Its end:** what the timer's end refills (the weapon in hand, its full magazine), and whether the count, 0 since the start, can start gaining at once.
6. **A swap:** before and during the bonus: which weapon is refilled, when in the swap, whether a sidearm swap counts, and whether swapping back does anything.
7. **What else ends or clears it:** going down, leaving combat, a kill, an armor kit, the weapon's reload being cancelled.
8. **Point of Honor and Point of no Return:** whether read at the start or live.
9. **Rows** and which engine fields.

### R177's readings

R177 (ShadeTech, R177_SOURCE_REVIEW.md), read from the source without running it. It corrects R169's first reading on the cap and on whose weapon a gain tests.
- **A stack:** a damage event whose own weapon is a rifle or marksman rifle (not the weapon in hand), on anything but wildlife, dead or not, while the bonus is off and the count is under the
  **magazine + 1**. A shot that hurts two enemies gives two. Skills' weapons aren't of those groups; which item burn, bleed or talent damage names isn't in the data.
- **The start:** any finished reload with stacks, a top-up too. Without stacks, or during the bonus, a reload does nothing. On rifles loaded round by round the first round
  starts it (inferred).
- **The bonus** is fixed as it starts (inferred), the count going to 0: +4% weapon damage (9%) and +2% handling a stack, for 20 s (40), adding with weapon damage and handling.
- **The timer's end** refills a weapon read as the one in hand (inferred), and gains start again at once.
- **A swap** (sidearm and signature included) refills the weapon put away if it's a rifle or marksman rifle, whatever the stacks, then ends the bonus or clears the stacks. The weapon drawn gets
  nothing (inferred).
- **Nothing else** ends or clears it, but a change of either talent's value, which starts the script over.

The rows it suggests are on the pack's two keys, with the set's formulas capped at the magazine + 1. Eight in-game checks.

## Decision

The owner's calls (2026-11-25):
1. **The cap** is the source's magazine + 1.
2. **Rifles loaded round by round** start the bonus at the reload's end, as every weapon (an omission in the talent's coverage).
3. **A reload running at the timer's end** runs on.

## Plan

1. **Readings** (R177, readings only), sent 2026-11-25 (ShadeTech), answered `f677820`.
2. **The owner's calls,** made (2026-11-25, above).
3. **The engine's fields,** built (2026-11-25, PACK_SCHEMA_V2.md), on test rows: `spendsStacks` (the bonus starts with stacks and from off, holds them and takes them with it, so no inverse key is
   needed), `refillAtEnd`, and `refillOnSwap` on stacks.
4. **Rows** (R178, sent 2026-11-25, ShadeTech; answered `ba47d0f`, adopted 2026-11-25), and their adoption, with figures, recorded in the ledger.

## Consequences

- Fights with talent triggers would no longer read these two settings in a build with the set.
- No frozen build carries it.
