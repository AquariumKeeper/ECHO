# ADR 0048: Aces & Eights in fights

Status: Accepted, 2026-11-29, and done: R197's readings (ShadeTech), the owner's calls, the engine's field (#487) and the row
(`r198.candidate.1`, adopted 2026-11-29). With Ortiz: Exuro done (ADR 0047), the owner chose Aces & Eights next. It takes up
ledger P25 and the tester follow-up T6 (docs/TESTER_FOLLOW_UP_PLAN.md).

## Context

Aces & Eights' four pieces (Dead Man's Hand, `gear_talent_dead_man_s_hand`):

> Flip a card when landing shots with a Rifle or Marksman rifle. After 5 cards are flipped, the damage of your next shot is amplified by 75%. More
> shots are enhanced the better the hand revealed. Four of a Kind: 4 shots. Full House: 3 shots. Aces and Eights: 2 shots. Flip an additional card
> on headshots.

No Limit (chest) raises the bonus to 100%; Ace in the Sleeve (backpack) adds a shot to each hand. In the pack:
- **The four-piece's applied modifier** is `projectile_weapon_damage_multiplier` × (0.75, + 0.25 with No Limit), `when` the selected weapon is a
  Rifle or Marksman Rifle, on `requires: { aces_eights_empowered_shot: "true" }`, the user's setting (a true-only selector). Fights and static
  results read it as set: every Rifle or Marksman Rifle shot, or none (bullets only since the owner's calls of 2026-11-28).
- **The hands' shot counts** are preview stats (`aces_eights_four_kind_shots` and the rest); nothing in fights reads them. The three talents are
  `partial`: the counter, the roll, the pool and its expiry are omitted. No rule in `simulation.json` touches the set.
- **Stale text:** the set's description still says "weapon-damage multiplier" (now Bullet Damage Multiplier); the selector says "the next
  eligible shot is empowered", where fights take every shot; the hand-count stats say "pending in-game verification"; Dead Man's Hand's omissions leave out the reset run and the
  activation run.

What the source says (ACES_EIGHTS_SOURCE_REVIEW.md, build 6518373, a structural reading of one graph, 2026-10-31):
- **Cards:** each damaging Rifle or Marksman Rifle hit runs the graph once, a headshot twice (Dead Man's Hand sets the attribute the second rule
  needs itself); misses run nothing. Each run adds a card; at 5 the pending hand's shots are granted, and the next run resets the count and rolls
  the next hand without counting a card (so six runs a reveal in steady state). The talent's activation may run it once.
- **The hand:** rolled at fixed chances, not dealt: Full House 0.33, Four of a Kind 0.33, Aces & Eights 0.34; every reveal wins.
- **The pool:** `clamp(pool + hand's shots, 0, 6)`; unused shots carry over, capped at 6.
- **Spending:** while shots remain, each damaging projectile hit, from any weapon (no weapon filter on the listener), takes × (1 + bonus) and
  spends one; misses spend nothing.
- **Expiry:** granting starts a 60 s timer; what it clears isn't fully read.
- **The source's names:** the bonus is `talent_gearset_acesandeights_5piece`; the pack puts it at four pieces, as R179 and R181 found other sets'
  "5piece" names to be older bonuses' (inferred here). A six-piece `talent_gearset_acesandeights_6piece` (Sheriff's Favor, radius 500, "applied
  to all of your Party/Raid members") has no row in the pack.
- **Open in-game:** five or six hits a reveal (R197 settles it from the source); a swapped non-rifle's hits; the 60 s expiry.
- **Resolved:** a converted body shot is a headshot to other talents, so it would flip two cards. T6 also names Rifleman.

What the engine has, and lacks:
- **The counter, nearly:** a `stacks` rule on `hit` with `also: [{ on: headshot }]` and `weaponTags` (rifle, marksman rifle), with `count` and
  `max: 6`. A headshot's shot emits `hit` then `headshot`, and `count` advances once per firing event, so a headshot counts two; a miss emits no
  `hit`. A gear talent's rule hears every weapon's events by tags and survives swaps. A shot's damage is resolved before its events, so the
  revealing hit isn't boosted (the "next shot" is) and a spending hit is. Resolved's forced headshot sets the headshot event, so it counts two.
- **Expiry exists:** a stacks rule's stacks each hold their own expiry (`duration: 60`, one per grant), `refresh` restarts them all at a grant,
  and `fromFirstGain` gives one shared timer. Which stack a spend takes was open; R197 settles it: one timer for the whole pool.
- **Missing:**
  - **A weighted roll:** one draw picking among outcomes with different gains. `chance` (from 2026-11-08, P13: Skilled) is refused on `stacks`
    (buff, ready and rounds only), and it's drawn before `count`, so a failed draw would skip the card.
  - **Spending one:** `consumeOn` clears every stack; `loss` and `lossEvery` are by time.
  - **Separate filters:** `weaponTags` filters gains and `consumeOn` alike, so a Rifle-only gain can't pair with an any-weapon spend.
  - **The uncounted run:** a completed count restarts at 0 on the next event. `count: 6` gives the right rate but grants a run late, and nothing
    offsets for the activation run.
  - **A bonus per pellet:** a shot takes one multiplier for all its pellets; only Headhunter's next-hit bonus works per pellet, and it adds.
  - **The key:** a stacks key is a numeric input; `aces_eights_empowered_shot` is a true-only selector. The set's row would move to a formula on a
    new numeric key, or a rounds-like key on while the pool holds.
- **The closest shape is `rounds`** (ADR 0043): a true-only key on while a pool holds, one spent after the shot's events. But it's per weapon,
  spends per shot (misses included), grants whole magazines, has no expiry, and a build holds one rounds key.
- **The set's row** would lose its `when` on a selected Rifle or Marksman Rifle if the spend has no weapon filter (the owner kept it, decision 2).

## Questions for the source (R197)

0. **Has anything changed** in build 6644249 (Y8S4) from the 6518373 reading: the parameters, the graph, the rule's events, the PvE values; and is
   the "5piece" name an older bonus's (the four-piece today), and Sheriff's Favor live or a leftover?
1. **Counting:** what runs the graph (each damaging hit, each pellet, each bullet; a skill's or a talent's damage, a projectile talent's); hits on
   a dead target or for no damage; please confirm the headshot's second run (the source review reads it as settled); whether the reset run is
   counted; a headshot at four cards (its first run reveals, its second resets: does it do anything more?); the activation's run; and anything
   that clears the count (a reload, a swap, a kill, leaving combat).
2. **The roll:** when it's drawn (at the reset, at the reveal), and whether anything changes the chances.
3. **The pool:** the cap of 6 with Ace in the Sleeve; what the 60 s timer clears (all shots, or none), whether a later reveal restarts it, and with
   timers per grant, which shot a spend takes.
4. **Spending:** which hits spend (each pellet of a shotgun, a crit, an armor hit, a hit on a second enemy); from which weapons (the swap
   question); whether a skill's projectiles spend and take it (R179 found True Patriot's listener hears turrets' projectile damage by default); and
   whether the revealing hit also spends (the listeners' order within one hit).
5. **Rows** you'd propose and which engine fields they need, and in-game checks where the source can't say.

## Readings (R197)

From build 6644249, without execution (R197_SOURCE_REVIEW.md; "inferred" marks the source review's own inferences):
- **Nothing changed** since 6518373: the 14 gameplay files are byte-identical. `_5piece` is today's four-piece (granted at 4 items). Sheriff's
  Favor is granted by no unlock and has no rules or script: a leftover (inferred).
- **Counting:** one run per damaging Rifle or Marksman Rifle hit (crits too), two per headshot (confirmed). Turrets', skills' (inferred) and
  ricochets' damage, and zero-damage hits (a corpse), don't run it; whether a talent's damage carrying the weapon (a blast) does isn't in the data. The talent's start counts nothing, so the **first reveal takes 5 counted runs and each
  later one 6**: an uncounted reset run first. Nothing else clears the count (no reload, swap, kill or leaving combat). A headshot at four cards
  reveals with its first run and resets with its second.
- **The roll:** at the reset run (or the start, for the first hand), at fixed chances (Full House 0.33, Four of a Kind 0.33, Aces & Eights 0.34);
  drawing at the reveal is the same distribution. Nothing changes them, and every hand wins.
- **The pool:** one, on the player, `clamp(pool + shots, 0, 6)`, 6 with or without Ace in the Sleeve. One 60 s timer, restarted by each reveal;
  its end, or the pool running out, clears every shot.
- **Spending:** while the pool holds, a ×(1 + bonus) `SOURCE_PROJECTILE` modifier raises all the player's projectile damage, any weapon, any
  target, and each damage event spends one (each pellet, inferred); the event that empties it is still raised. The revealing hit with the pool
  empty isn't raised (inferred); with shots left it is, and spends, in an order the data doesn't give. A turret's bullets and a corpse's hits
  aren't settled.

## Decisions

The owner's calls (2026-11-29):
1. **Counting is exact:** the first reveal after the fight starts takes 5 counted hits, each later one 6, the first hit after a reveal clearing the
   count without counting. A headshot counts two; only Rifle and Marksman Rifle hits count.
2. **The bonus and its spend stay with Rifles and Marksman Rifles:** the set's row keeps its weapon condition, and only their hits spend. (The
   source's modifier has no weapon filter, inferred; an in-game check is listed.)
3. **Each pellet spends one**, as the source reads it (inferred); with the bonus on rifles only, every spending hit is one pellet, so fights need no bonus
   per pellet.
4. **Left out:** turrets' and drones' bullets, and hits on corpses, neither spend nor take the bonus. **A revealing hit with shots left** is raised
   and spends one, then the grant tops the pool up (to at most 6).

Following ADRs 0046 and 0047, and T6 ("a driven fight must not silently reuse a permanently-on setting"): fights that drive talent triggers
replace the user's `aces_eights_empowered_shot` with the pool's key; static and preview results, and undriven fights, keep the setting.

## Calls for the owner (after R197)

Answered 2026-11-29 (the Decisions above): counting exact (R197 settled the activation: it counts nothing); the row keeps its weapon condition;
each pellet spends one (moot on rifles); turrets' bullets and corpse hits left out; the setting replaced in driven fights.

## Plan

1. **Readings** (R197, readings only).
2. **The owner's calls:** made 2026-11-29 (above).
3. **The engine's fields:** a pool rule on the player whose key drives `aces_eights_empowered_shot` itself to true while the pool is above 0, so
   the set's row and its `requires` stay as they are. Its parts:
   - **Counting:** on its events by weapon tags, a headshot's shot counting two (its `hit` and its `headshot`), the first count after a grant
     clearing the count uncounted; each fight starts with the count at 0 and the pool empty, so its first reveal takes 5.
   - **The roll:** at the count, a weighted draw among gains (the hands' stats, so Ace in the Sleeve's +1 holds) from the fight's own seeded
     stream, into the pool, capped (6); tests script the hands by the stream or by weights of 1.
   - **The timer:** one, restarted at each grant, clearing the pool and the key at its end.
   - **Spending:** each hit of the tagged weapons spends one, once a hit (a headshot's `headshot` doesn't spend again), after the shot's damage and
     before that hit's own count; the spend that empties the pool turns the key off after that hit. A shot reads the key as it's fired, so a shot
     is raised only if the pool held then. Rifles' hits are one pellet, so the spend is per hit; Binary Trigger's pull and release are two shots.
   - **What holds:** the count and the pool are the player's, across swaps, reloads, kills and enemies. Fights resolve a shot with the weapon in
     hand as the selected weapon, so the row's Rifle or Marksman Rifle condition follows a swap: a swapped-in SMG's shots take nothing and spend
     nothing (a swap test goes with the engine).
   - **Left out:** turrets' and drones' bullets, and talents' blasts carrying the weapon, neither count nor spend; fights fire no hits on corpses.
   - **Built 2026-11-29:** `simulation.pools` (PACK_SCHEMA_V2.md), its state per fight (`CardPoolState`), the key in place of the setting, its time
     on in the result. R198 asks for the row (sent 2026-11-29, ShadeTech).
4. **Rows** (R198), then their adoption, with figures, recorded in the ledger. T6's tests (scripted hands, exact spend counts) go with the engine.
   Sent 2026-11-29 (ShadeTech), answered (`401f97d`), and `r198.candidate.1` adopted 2026-11-29: every figure reproduces exactly.

## Consequences

- Fights that drive talent triggers no longer read `aces_eights_empowered_shot` in a build with four pieces: the share of Rifle and Marksman
  Rifle hits the pool covers takes the bonus, not all or none. Other weapons never do.
- Static and preview results keep the setting.
- No frozen build carries the set.
