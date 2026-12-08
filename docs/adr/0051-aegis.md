# ADR 0051: Aegis in fights

Status: Accepted, 2026-12-03, and done: R203's readings (ShadeTech), the owner's calls, the engine (#506) and R204's rows
(`r204.candidate.1`, adopted 2026-12-03). With Future Initiative done (ADR 0050), the owner chose Aegis next. It takes up the set's row in the
coverage survey's table of sets' own keys (SIMULATOR_COVERAGE_SURVEY.md): "enemies firing at the player and at a Decoy; the group's size
is allies".

## Context

Aegis's four pieces (Stoic, `gear_talent_stoic`):

> Get +5% Damage Resistance for every enemy that is targeting you. The bonus is multiplied by 1.X, where X is the number of agents in your
> group.

The chest's Deceit counts enemies targeting your Decoy too; the backpack's Polyethylene Plating raises 5% to 8%.

In the pack:
- **The bonus** is the four-piece's `stoic_assumed_resistance`, added to `damage_resistance`:
  `stoic_player_targets * stoic_resistance_per_enemy * (1 + 0.1 * stoic_group_agents)`, with Deceit adding
  `(min(8, player + decoy) - player)` targets the same way. `stoic_resistance_per_enemy` is 0.05, or 0.08 with Polyethylene Plating.
  (`stoic_assumed_resistance`'s own description still says 4%, or 5%.)
- **Three user settings** feed it, all numeric inputs: "Stoic Enemies Targeting You" (`stoic_player_targets`, 0 to 8, default 0), "Stoic
  Additional Decoy Targets" (`stoic_decoy_targets`, 0 to 8, default 0, read only with Deceit) and "Stoic Group Agents Including You"
  (`stoic_group_agents`, 1 to 4, default 1). The pack reads 1.X as 1.1 for one agent through 1.4 for four, and bounds the combined count at
  eight itself (the input calls it "a conservative planner bound; the current live cap needs verification"). The result's set-settings
  note names all three today.
- **Damage resistance** reaches enemy hits: `effective_damage_taken` is `max(0.1, 1 - min(0.9, damage_resistance))`, and
  `enemy_damage_taken_factor` multiplies each hit by it. Reductions add up and cap at 90%. The factor also multiplies in the Defender's cut
  and True Patriot's Blue, each a factor of its own.
- **Coverage:** Stoic, Deceit and Polyethylene Plating say `complete` on R35's parameter comparison (Stoic's and Polyethylene Plating's
  values also on the 6644249 update), though no fight moves them. No rule in `simulation.json` touches the set. With the defaults the bonus
  is 0, so a fight left at the defaults fights without it.
- **Talents reading the opposite:** Behind You and Perfect Behind You (`target_not_targeting_player`) and In Plain Sight
  (`mantis_target_not_targeting_you`) read "the target isn't targeting you", a user setting; Mosquito Song's aggro is left out.

What the source has said already:
- **R46 (ADR 0008):** a `Shoot` ticket lets 2 enemies fire at one player, though only four special behaviours claim it; so `enemiesAtOnce`
  is an upper bound. Firing at you and targeting you may differ.
- **R158 (ADR 0034):** the Decoy works by threat: every hostile within 70 m gets `1200 × threat_multiplier` threat toward it every 5 s, and
  a quarter of that less toward the player. No share of fire is in the data; the owner chose that it draws all fire while it lasts.

What fights have:
- **One enemy at a time** (the default): `enemy_attackers` ("Enemies Attacking", 1 to 10) multiplies the target's fire. A kill doesn't
  lessen it: the next target brings the same fire (ADR 0008). So in these fights that many enemies fire at the player throughout.
- **Several enemies at once** (`enemiesAtOnce`, 2 to 10, ADR 0008): each living enemy fires on its own clock, at the player. By default
  the next enemy joins at a kill, so N fire all fight; with `enemiesShrink` the group shrinks as they die, down to none. This needs talent
  triggers and `enemy_attackers` at 1.
- **A driven enemy count exists:** the `count` rule kind (`EnemyCountState`, ADR 0008 and R46, ADR 0011) writes the living enemies in the
  group to a numeric key, up to its `max`, optionally within a range, with a status, or read at an event (Adrenaline Rush, Bleeding Edge).
  It runs only with `enemiesAtOnce`: one at a time, a count's key keeps the user's setting. A `stoic_player_targets` row would fit it (0
  to 8).
- **The Decoy** (ADR 0034): while its use runs and its health lasts, every landing enemy hit lands on it instead of the player, with or
  without talent triggers. Nothing else draws fire: turrets, drones and hives aren't targeted.
- **Fire that doesn't land:** behind cover attempts are blocked (and scaled while peeking, ADR 0009); shock stops the shocked enemy's own
  fire, and disrupt stops a machine's (ADR 0035); the Trophy removes a share of hits (ADR 0034). The enemy is still there in each case.
- **Hits resistance doesn't reach today:** a raised shield takes a hit's raw damage, and status ticks on the player (ADR 0018, the pack's
  `npc_bleed_tick_damage`) are fixed at the fight's start from the static stats, their resistances shortening only the duration. No
  reduction reaches a tick's damage.
- **Live reads:** in driven fights each enemy attempt reads the fight's state, so a hit's damage, `enemy_damage_taken_factor` included,
  follows a driven key at that moment (the Defender's cut and True Patriot's Blue already do); with separate enemy fire, per enemy. A
  change of resistance changes no cadence (it's from raw damage and DPS), so it doesn't meet the engine's refusal of triggered cadence or
  pool changes. Fights without talent triggers never refresh the state, though a fight under fire can set a constant at the start,
  whatever its triggers (`makeshift_qualifying_damage` is set to 0). `full_armor` isn't one: under fire without
  triggers it keeps the user's setting.
- **Groups:** fights have no allies.

## Questions for the source (R203)

0. **A first reading** of Stoic on build 6644249 (Y8S4): its listeners and attributes, and the PvE values (5%, 8% with Polyethylene
   Plating). Where does the bonus land: the same `DamageTakenModFinal` sum as other damage resistance, under its 90% cap? Does that sum
   reach status ticks on the player, and hits a raised shield takes?
1. **"Targeting you":**
   - What does the source test: an enemy's current target, its threat list, its `Shoot` ticket, or something else? Any range or line of
     sight? Given R46's two tickets, can more than two enemies count at once?
   - Does an enemy that can't fire still count: one blocked by cover, shocked, disrupted, blinded or confused, or one reloading?
   - Is there a cap on the count (the pack bounds player and Decoy targets at eight on its own; fights have up to ten enemies)?
   - Is it counted continuously, on a tick (how often), or as targets change?
2. **The group's 1.X:** for a player alone, is it 1.1 or 1.0? Does X count the wearer? (The pack reads 1.1 for one agent.)
3. **Deceit:** how enemies targeting the Decoy are counted (by R158's threat?), whether they share the cap, and whether an enemy the
   Decoy has drawn stops counting toward the player.
4. **Rows** you'd propose and the engine fields they'd need, and in-game checks where the source can't say.

## Calls for the owner (after R203; settled below)

- **The counts in fights with talent triggers under enemy fire,** in place of the user's settings:
  - several at once: the living enemies (falling as they die with `enemiesShrink`), as a `count` row would give;
  - one enemy at a time: `enemy_attackers` throughout, as the fire never lets up. That departs from the `count` rows, which keep the
    user's setting there;
  - while a Decoy draws fire: none on the player, and with Deceit, the enemies firing count as the Decoy's;
  - above eight (up to ten enemies): held at eight, as the pack's bound, or as R203 finds.
- **Enemies that can't fire** (cover, shock, disrupt): still counted, unless the source says otherwise.
- **The group's size** stays the user's setting (fights have no allies), with the result naming it.
- **How the counts are driven:** a `count` row on `stoic_player_targets` (the existing kind, extended to one-at-a-time fights and the
  Decoy), a built-in override of the pack's inputs at each refresh (as `full_armor` is, ADR 0050), or a new row naming the keys.
- **Fights without enemy fire** (no hits to resist): step aside and keep the settings, or count the enemies anyway; nothing reads it but
  the hits. **Fights under fire without talent triggers:** keep the settings, or set the one-at-a-time count at the start, as `full_armor`
  is (it changes only while a Decoy is out, which draws fire without triggers too).
- **Talents reading "not targeting you"** (Behind You, In Plain Sight) stay the user's settings, which may contradict the driven count.
- **The result's notes and the pack's text:** the set-settings note stops naming the counts where they're driven, and the inputs' own
  descriptions say where fights set them (the pack's way, as for `full_armor`).

## Readings (R203)

R203_SOURCE_REVIEW.md, build 6644249, a structural reading of one skill-script graph (the four-piece's
`skillscript_talent_reduce_damage_per_enemy_targetting_player`; the chest and backpack only set attributes it reads). Its catalog records
match 6615452's, though no byte comparison was possible. Inferences are marked (inf), as the source marks them.
- **Not damage resistance.** The bonus is a combat modifier on the player: damage taken, multiplicative, valued
  `clamp(1 - count * per-enemy * (1 + 0.1 * group), 0, 1)`. It isn't `DamageTakenModBonus`, so it's outside `DamageTakenModFinal` and its
  90% cap, a further factor like the Defender's cut (inf: multiplied). With 30% other resistance and a 44% Stoic cut, a hit takes
  0.7 × 0.56 = 39.2%, where the pack's sum takes 26% (inf). R203 corrects R153's grouping of Aegis with the attribute resistances.
- **The values** (PvE): 5% an enemy, 8% with Polyethylene Plating (+0.03); 0.1 a group member; a cap of 8, the talent's own attribute (so
  the source's, not only the pack's bound); a radius of 100 m. `stoic_assumed_resistance`'s text still has 4% and 5%.
- **What it reaches:** status ticks on the player (inf: no damage-type or source filter, and R129 showed taken modifiers reaching ticks);
  not a hit a raised shield takes (inf: the shield is its own entity, R201).
- **"Targeting you"** is each agent's own target (`Entity:Target`). Every second while the player is in combat (first tick at once), the
  script finds every agent within 100 m of the player and counts those whose target is the player, up to 8. No threat list, `Shoot`
  ticket, line of sight or facing: more than two count. Out of combat the count is 0. The modifier is removed and re-added at each change
  of count, so a kill or a new target shows up to 1 s later.
- **Enemies that can't fire** count while their target is the player: one behind cover or reloading does. Whether shock, blind, confusion
  or disrupt clear an enemy's target is AI code (inf).
- **The group's X** is the size of `FindAgentsInParty` on the player, read at each change of count. Whether it includes the player, so 1.1
  or 1.0 alone, isn't in the data (in-game check 1).
- **Deceit:** an agent whose target is the player's Decoy counts in the same count under the same cap, while within 100 m of the player.
  Without Deceit the Decoy is never stored, so an enemy the Decoy draws stops counting. The Decoy is found 1 s after a skill runs; a start
  check reads an empty attribute, so Deceit worn before the four-piece's script starts may need the chest's attribute to change (inf,
  in-game check 6).
- **Rows:** a Stoic factor in `enemy_damage_taken_factor` beside the Defender's cut, out of `damage_resistance`; a count refreshed every
  1 s with `max` 8, from the living enemies or `enemy_attackers` (inf where fights' terms meet the source's: fights are in combat
  throughout, so the timer runs from the start), 0 on the player while the Decoy draws fire without Deceit; the group the user's setting.
  `stoic_decoy_targets` loses its role in driven fights. Which engine shape (extended `count` rows, or a row of its own) is the planner's
  call. Eight in-game checks.

## Decisions

The owner's calls of 2026-12-03:
- **The count follows the source** in fights with talent triggers under enemy fire: with several at once, the living enemies (falling as
  they die with `enemiesShrink`); one at a time, `enemy_attackers` throughout. Both are held at 8 and recounted every 1 s from the fight's
  start. Enemies that can't fire (behind cover, shocked, disrupted) still count. While a Decoy draws fire, the player's count is 0, and
  with Deceit the same enemies count through the Decoy.
- **The group's 1.X stays 1.1 for a player alone,** the pack's reading: the group stays the user's setting, and in-game check 1 settles it.
- **Status ticks on the player stay as they are,** without Stoic, as without every other reduction; the result notes it (in-game check 7).
- **Fights under fire without talent triggers set the count once at the start:** `min(8, enemy_attackers)` on the player, none on the
  Decoy, for the whole fight, as `makeshift_qualifying_damage` is set under fire (unlike `full_armor`, which keeps the user's setting
  there, ADR 0050). A Decoy's effect on the count isn't followed there, and the result says so.

Assumed here (not the owner's calls):
- **A row of its own** drives the counts, not extended `count` rows (whose one-at-a-time fights keep the user's setting, as Adrenaline Rush
  and Bleeding Edge need) and not a built-in override (the keys are the set's). The engine (stage 3) defines it, as ADR 0050's 3b
  defined `armorPasses`, and R204 writes the row: something like `simulation.targetCounts`, `{ talent, key, decoyKey, every, max, radius }`.
  With the talent on the build, the engine writes the enemies targeting the player to `key` and those targeting the Decoy to `decoyKey`;
  the pack's rows decide what reads them (Deceit's `when` already gates the Decoy's term), so the engine needs no Deceit talent. The Decoy
  draws all fire, so one of the two is always 0, and the pack's `min(8, player + decoy)` never meets `max`.
- **The count is the player's:** with separate enemy fire, each enemy's attempt reads its own state, but the count in it is the same.
- **The recount grid starts at 0:** a count every `every` seconds from the fight's start, the first at the start. A read takes the count
  as at the last grid point at or before it, so a change (a kill, a Decoy coming out or ending) shows at the next grid point, the source's
  delay. A grid point at an event's own time counts after it, as ADR 0050's pass at a hit's time runs after the hit. Recounts aren't
  events: like those passes, the key is worked out where it's read, so other builds' event ties don't move. Fights are in combat
  throughout (the source's inference), so nothing resets the count to 0.
- **Deceit counts from the Decoy's deploy,** not 1 s after a skill runs as the source's lookup does, and works when worn from the start
  (in-game check 6). While the Decoy draws, no hit lands on the player, so the player's count matters only in the up to 1 s after the
  Decoy ends; the effect is small, and so is leaving it out without triggers.
- **A downed player:** the count runs on, and the factor reaches the downed pool's hits, as the other factors do.
- **Who counts:** every living enemy in the fight targets the player (fights have no allies or other targets), so the count is the living
  group, or `enemy_attackers` one at a time, of those within the row's `radius` (100 m) of the player. An enemy's distance is the one the
  fight gives it (the fight's distance, or its own from a sequence of target distances, which run to 1000 m); one at a time, the attackers
  are at the current target's. A driven fight with no distance counts every enemy, with a note, as status and buff rules take a range
  as met there.
- **Fights without enemy fire step aside:** nothing reads the factor but hits, so the settings stay. Static and preview results keep the
  settings too.
- **The group** stays `stoic_group_agents` everywhere, and the result names it where the counts are driven.
- **Talents reading "not targeting you"** (Behind You, In Plain Sight) stay the user's settings, which may contradict the driven count.
- **A raised shield's hits** keep their raw damage, as the source infers.
- **The validator reserves the keys** as it does other driven keys: no rule's key, bank or `requires`, and no other row's key. Each key
  must be a numeric input from 0, in whole numbers, up to at least the row's `max`, as `count` rules' keys must.
- **The result's notes and the pack's text:** the set-settings note stops naming the counts where they're driven, and the inputs' own
  descriptions say where fights set them (R204's text).

## Plan

1. **Readings** (R203, readings only). Sent 2026-12-03 (ShadeTech), answered (`3fd08ac`).
2. **The owner's calls,** above (2026-12-03).
3. **The engine** (built #506, `simulation.targetCounts`):
   - the target-count row: its talent, keys, interval, cap and radius;
   - on a grid from the start in driven fights under enemy fire, set once at the start in fights under fire without triggers, stepping
     aside without enemy fire;
   - the Decoy's draw moving the count to `decoyKey`;
   - the validator's reservation and the keys' bounds;
   - the input basis's lines: "Set from the enemies targeting the player, not chosen" in driven fights, and one for the count set at the
     start without triggers;
   - the notes: ticks without Stoic, the Decoy not followed without triggers, a driven fight without a distance.
4. **Rows** (R204, sent 2026-12-03, ShadeTech):
   - Stoic as its own factor in `enemy_damage_taken_factor`, out of `damage_resistance`;
   - the count row;
   - the text of `stoic_assumed_resistance` (5% and 8%, a factor outside the cap, the source's cap of 8), the inputs and the set;
   - the coverage of Stoic, Deceit and Polyethylene Plating;
   - and figures.

   Then their adoption, recorded in the ledger. R204 answered (ShadeTech) with `r204.candidate.1`, adopted 2026-12-03:
   the row as asked, and `stoic_damage_taken_factor` in `enemy_damage_taken_factor` and `effective_hp` (the survival stats follow),
   not in status ticks on the player.

## Consequences

- In fights with Aegis under enemy fire, the bonus follows the enemies targeting the player in place of the user's counts (0 by
  default), and `stoic_decoy_targets` has no role there.
- R204's rows move the bonus out of the 90% cap into a factor of its own, so static results with Stoic and other resistance change too,
  recorded in the ledger when adopted.
- Status ticks on the player and hits a raised shield takes don't change.
- No frozen build carries the set.
