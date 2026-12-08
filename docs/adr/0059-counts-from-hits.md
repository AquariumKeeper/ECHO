# ADR 0059: counts from hits, aim and time in fights

Status: Accepted, 2026-12-07, on R219's readings (ShadeTech, `docs/reviews/R219_SOURCE_REVIEW.md`) and the owner's
calls, for Precision Strike, Intimidate, Prima Donna and Busy Little Bee, and done (R221's rows adopted 2026-12-07). Proposed 2026-12-06 as a plan: R219's readings came first (ShadeTech). With ADR 0058 waiting on R218 and Overclock's rows on R217, the
owner chose the coverage survey's "Counts from hits, aim or time" next (2026-12-06). Each talent reads a stack count, set by the user;
fights have most of what builds them (hits, headshots, kills, distances, swaps, bonus armor, enemy hits), but no rule drives them.

## Context

The talents and what the pack does today. Every count is a numeric setting, 0 by default, read as set throughout a fight:

| Talent | Text (pack) | Reads | Coverage |
| --- | --- | --- | --- |
| Busy Little Bee | each shot to a different target gives 1 stack, up to 10, 20% amplified weapon damage each; they activate as the agent swaps weapon and last 10 s | `busy_little_bee_stacks` (0-10) on `weapon_damage_multiplier` | `complete` |
| Precision Strike (Perfect) | kills beyond 20 m build stacks, up to 3 (2); hitting an enemy within 20 m uses them for 20% (35%) amplified damage each, for 5 s | `precision_strike_stacks` (0-3), gated by `precision_strike_active` | `complete` |
| Intimidate (Perfect) | while you have bonus armor, 3 stacks a second up to 9 (10), each 4% amplified weapon damage to enemies within 10 m; all lost without bonus armor | `intimidate_stacks` (0-10), gated by `intimidate_active` | `complete` |
| You can look...but you can't touch (Prima Donna) | 5 stacks out of combat, +22% amplified damage each; one consumed to fully repair an instance of damage received; one back every 5 s | `prima_donna_stacks` (0-5) | `complete` |
| Focus (Perfect) | 5% (6%) total weapon damage each second aiming while scoped 8x or higher, up to 50% (60%) | `focus_stacks` (0-10) | `complete` |
| Big Game Hunter | scoped, semi-automatic, 450% weapon damage a shot; headshots grant 6% headshot damage, up to 25; at full stacks 10 decay every 4 s, headshots delaying it | `big_game_hunter_stacks` (0-25) on `headshot_damage` | `complete` |
| Overwhelm (Perfect) | suppressing an enemy not already suppressed grants 10% (12%) weapon damage for 12 s, up to 4 | `overwhelm_stacks` (0-4) | `complete` |
| Startling | an enemy this weapon suppresses is disoriented, and you and allies get 30% damage to targets out of cover for 15 s | `startling_active` on `dtoc` | `partial` (the disorient) |

`complete` on these means the pack has every source parameter, with the conditions as settings. No rule in `simulation.json` sets
any of these keys.

What fights have:
- **Shots, hits, headshots and kills** of the weapon in hand, as rule events (`shot`, `hit`, `headshot`, `kill`, `headshot_kill`,
  `target_changed`), and per-pellet events for shotguns. The share of headshots is the user's setting.
- **Several enemies and their distances:** enemies at once, a target sequence, each enemy's distance (`targetDistances`), and kills
  near or far of a range (`kill_near`, `kill_far`, ADR 0039). A rule's `within` gates on the distance to the enemy shot.
- **Swaps:** a weapon rotation, with `swap`, `swapped` and `swap_after_kill` events.
- **Bonus armor** from the fight's state (ADR 0020), and the player's damage taken under enemy fire (`damaged`).
- **Stack rules:** `stacks` triggers with caps, lengths, refreshes and losses (ADR 0038's gear set stacks among them).
- **Not in fights:** scopes and aiming time, the semi-automatic switch, suppression, and being out of combat.

**Once a rule drives a key, every driven fight drives it.** Fights without the thing it needs (several enemies, distances, a swap, enemy
fire) would hold the count at 0, not at the setting, unless a step-aside keeps the setting. Fights without talent triggers, and static
and preview results, keep the settings.

## Questions for the source (R219)

0. **A first reading** of the twelve talents on build 6644249 (Y8S4): listeners, attributes, PvE values and timings, and any PvP values.
1. **Busy Little Bee:**
   - What is "a different target": any enemy other than the last one shot, or one not shot before? Does a pellet count, or a shot?
   - Do the stacks build while the weapon is in hand and turn into the bonus at the swap, for 10 s, on the weapon swapped to?
   - Does a second swap within the 10 s restart or end it, and does building start again from 0?
2. **Precision Strike:**
   - The distance read at a kill (the enemy's, the player's to it): strictly beyond 20 m?
   - "Hitting an enemy within 20 m": the first such hit spends all stacks for 5 s? Do kills during the 5 s add stacks?
3. **Intimidate:**
   - 3 stacks each second from when bonus armor appears, on a clock or from the gain? Lost at once when bonus armor reaches 0?
   - Within 10 m: the enemy hit's distance at each hit?
4. **Prima Donna (You can look...but you can't touch):**
   - What counts as out of combat, and does a fight start with 5?
   - The repair: each hit the player takes consumes one and repairs that hit in full (armor and health)? Before or after armor?
   - One back every 5 s, from when, and in combat too?
5. **Focus and Big Game Hunter:**
   - What counts as aiming while scoped 8x or higher: aiming down sights with such a scope, any time, firing or not? Which scopes on
     6644249 qualify?
   - Big Game Hunter: is the 450% the shot's damage in place of the weapon's, and its fire rate the semi-automatic one? A headshot gains
     1 stack? The decay's timing, and what "delay" means.
6. **Overwhelm and Startling:**
   - What suppression is in the source: a meter per enemy filled by hits near or on it? Its fill, cap and decay?
   - Can a sustained weapon suppress a target it's hitting, and how soon?
7. **Rows and checks:**
   - The rows you'd propose. The planner's likely shapes: stacks on `target_changed` cashed at a swap (Busy Little Bee); stacks on
     `kill_far` spent at the first hit within 20 m (Precision Strike); a count on the second while bonus armor holds (Intimidate);
     stacks spent by each hit taken under enemy fire, one back every 5 s (Prima Donna); Focus, Big Game Hunter and the suppression
     talents only if aiming or suppression can be modelled.
   - Engine fields they'd need.
   - In-game checks where the source can't say.

## What R219 found

On build 6644249; **(inf)** marks the source's inferences. The pack's PvE values all match the source.
- **Precision Strike** (both): a kill with this weapon of an enemy **more than** 20 m away adds a stack, up to 3 (2); kills during the
  bonus don't. The first hit within 20 m (20 m included) with stacks starts the bonus: ×(1 + 0.2 (0.35) × stacks) for 5 s, on **all**
  damage, skills too, to targets within 20 m. The stacks clear when it ends. The pack puts it in `weapon_damage_multiplier`.
- **Intimidate** (both): a 0.3 s rule clock adds a ×1.04 instance while bonus armor is above 0, up to 9 (10), so 9 in 2.4 to 2.7 s.
  All go within 0.3 s of bonus armor reaching 0. Each reaches bullets on enemies within 10 m, read at each hit **(inf)**. Whether the
  instances add (+36% at 9) or multiply (+42.3%) is the engine's, unread.
- **Prima Donna:** 5 stacks at the start out of combat. Each damage event the player takes with it in hand spends one, and that
  event's amount is given back to armor and health **(inf: a full repair, after the hit)**. One comes back every 5 s on a clock from
  entering combat, not from the spend. The bonus, ×(1 + 0.22 × stacks), reads the live count. "...but you can't touch" shows a stale
  3 s; the script's is 5 s.
- **Busy Little Bee:** a stack for each enemy the Bee hits that it hasn't hit since the list last cleared (A, B, A gives 2), not each
  change of target. A swap away cashes them: ×(1 + 0.2 × stacks) for 10 s on all the player's bullets, both weapons **(inf)**; the
  stacks and the list clear at its start and end, and nothing builds while it runs.
- **Focus and Big Game Hunter** need aiming: Focus builds each second scoped with one of 13 scopes, and Big Game Hunter's scope
  switches the Bighorn to a semi-automatic shot of 450%, 120 RPM. Big Game Hunter's stacks come from headshots that don't kill, with a
  decay of 10 every 4 s from full.
- **Overwhelm and Startling** need suppression: a meter per enemy (the weapon class's value per bullet, tripping at 200 after a buffer
  of 20, draining 30 a second, 4 s suppressed, heavies, drones and turrets immune). Whether near misses fill it is unread.

## Decision

The owner's calls (2026-12-07), on R219:
1. **Order:** Precision Strike, Intimidate and Prima Donna first, then Busy Little Bee.
2. **Focus and Big Game Hunter stay settings:** fights don't model aiming. Revisit with an aiming setting.
3. **Overwhelm and Startling stay settings** until the in-game checks of the fill (R219 items 14 and 15).
4. **Intimidate's stacks add,** as the pack has them: +4% each, +36% at 9.

The planner's reading, from earlier calls (open to the owner):
- **Fights follow what they model** (ADR 0058): Intimidate's count follows bonus armor, so a fight without it holds 0; Prima Donna
  starts each driven fight under enemy fire at 5 (fights without enemy fire keep the setting, as Intimidate's do); Busy Little Bee's bonus comes only at a swap away from it.
- **No distance, the settings stand** (ADR 0039, the owner's call for Hunter's Fury): Precision Strike needs the enemy's distance at
  each kill and hit, so a fight with no distance keeps the settings, with a note.

## Plan

1. **Readings:** R219 (ShadeTech), readings only.
2. **The owner's calls** on what R219 leaves open, likely:
   - which talents go first, and whether aiming and suppression are modelled or stay settings;
   - where the settings stand in fights without several enemies, distances, a swap or enemy fire.

   Then this ADR accepted.
3. **The engine,** in stages, each with tests (shapes the engine already has are used where they fit):
   - 3a. **Precision Strike:** a buff started by a hit within a range while a stacks key is above 0, its value the stacks at its start
     times a share, spending them as it ends; its reach limited to enemies within the range at each hit, on all damage sources. The
     gain is `kill_far` (strictly beyond, ADR 0039), not while the buff runs.
     Built (PACK_SCHEMA_V2.md): `kill_far` is Virtuoso's alternations' alone, so a rule's `beyond` (strictly farther, never met without a
     distance unless the rule steps aside), and `within` on On Point's `spendsStacks` buff, which already starts only with stacks, holds
     them while on and spends them at its end. The reach per hit is a `distance` rule's key (`within` 20), which the bonus's modifiers
     can require; which damage they reach is the rows' stat.
   - 3b. **Intimidate:** a gain on a 0.3 s clock while bonus armor is above 0, all lost when it reaches 0, and the modifier limited to
     enemies within 10 m at each hit.
     Built (PACK_SCHEMA_V2.md): `simulation.bonusArmorStacks`, a count for each talent on a clock from the fight's start, in driven
     fights under enemy fire, in place of the setting: +1 at a tick with bonus armor, up to the cap, and 0 at a tick without it. While
     the player is down it holds 0 (the planner's reading: a downed player fires nothing). A revive leaves no bonus armor (ADR 0037),
     so it builds again only if something grants more. Other
     fights keep the setting, with a note. The reach per hit is a `distance` rule's key (`within` 10), as Precision Strike's.
   - 3c. **Prima Donna:** a stacks key's starting value, a spend on each hit taken with the weapon in hand that repairs that hit in
     full, and a regain on a fixed 5 s clock from the fight's start.
     Built (PACK_SCHEMA_V2.md): `simulation.repairStacks`, a count for each talent in driven fights under enemy fire, in place of the
     setting, from its start, +1 at each tick of its clock (none while down). Each hit with damage taken with the talent in hand (an
     enemy's, or a status's tick) spends 1 and is given back after its own events, as a talent's repair. The planner's readings: what it
     took from armor and from health goes back to each (what it took from bonus armor doesn't: the source's repair fills health and
     armor), and a hit that downs the player spends 1 (in PvE the source's listener runs whatever the health) but isn't undone. A skill waiting for armor to fall may deploy on the hit before it's given
     back, as the hit's own events come first. Other fights keep the
     setting, with a note.
   - 3d. **Busy Little Bee:** an event for the first hit on an enemy not hit since the rule last cleared, and a buff at a swap away
     that holds the stacks' value from its start and spends them.
     Built (PACK_SCHEMA_V2.md): `simulation.swapStacks`, in driven fights with a weapon rotation against targets, in place of the
     setting (against the dummy, one enemy that never goes, the setting stands: it would hold the count at 1). The fight
     counts the enemies the talent's weapon hits, each once until the count clears (an enemy is its place and arrival), up to the cap,
     while no bonus runs. A swap away from the weapon with a count starts the bonus, the key holding the count for its length, and
     clears the count; it clears again at the bonus's end. The key is the bonus's value, so the rows' modifier reads it on both weapons
     (not `whileHolstered`). Not built: the source pointing the count at the other weapon at a swap away with none, or at the bonus's
     end with the other weapon in hand (R219 item 3 is open); the result says so.
4. **Rows:** the rows, the text and coverage of the four talents and their settings ("...but you can't touch"'s 5 s), and figures, as
   R221. Then their adoption, recorded in the ledger. R221 went as ShadeTech. Answered in ShadeTech:
   `r221.candidate.1`, adopted 2026-12-07. The Perfect Precision Strike has its own keys, as a `spendsStacks` buff's key and the stacks
   it spends must each be one rule's; the reach key is shared. The bonus is on `weapon_damage_multiplier` and `skill_damage_multiplier`.
   The Bee has two modifiers on its key, in hand and holstered. ShadeTech's figures reproduce. Adopted as delivered; the handoff leaves
   to the owner the Perfect's own keys and two static changes (the Bee's setting now raises the Bee in hand, and Precision Strike's
   bonus needs the reach key).

## Consequences

Until the rows are adopted, fights read the counts as set. Once they are, driven fights build them from the fight's hits, kills,
distances, swaps, bonus armor and damage taken, and the result says where the settings still stand. Allies, and whatever R219 leaves
out of fights (aiming, suppression, out of combat), stay outside.
