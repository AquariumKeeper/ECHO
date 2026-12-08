# ADR 0047: Ortiz: Exuro in fights

Status: Accepted, 2026-11-28, and done: R194's readings (ShadeTech), the owner's calls, the engine's fields (#479, #481) and the rows
(`r196.candidate.1`, adopted 2026-11-29). With Ember Engine done (ADR 0046), the owner chose Ortiz:
Exuro next.

## Context

Ortiz: Exuro's four pieces (Ortiz Incinerator Turret Prototype, `gear_talent_ortiz_incinerator_turret_prototype`):

> The Incinerator Turret spins 360 degrees. You are immune to your own Incinerator Turret's fire. The Incinerator Turret explodes when disabled.

Chain Combustion (chest): "Enemies set ablaze by the Ortiz Incinerator Turret Prototype ignite other enemies within 10m." Heatstroke (backpack): "+40% Amplified Weapon Damage to enemies
set on fire by the Ortiz Incinerator Turret Prototype. +25% Ortiz Incinerator Turret Prototype Range." In the pack:
- **Two and three pieces:** 20% `burn_duration` (it reaches the turret's `burn_duration_seconds`) and 15% skill health; the three-piece's 40% `burn_damage` reaches nothing: Ortiz is
  the only grant of that stat (formula `0`), and no formula reads it, neither the turret's burn outputs nor `burn_tick_damage`.
- **The four-piece's properties** are preview stats nothing in fights reads: `exuro_turret_rotation` (360), `exuro_own_fire_immunity`, `exuro_disabled_explosion`,
  `exuro_chain_ignite_radius` (10 with Chain Combustion), `exuro_heatstroke_weapon_bonus` (0.4) and `exuro_heatstroke_range_bonus` (0.25 with Heatstroke).
- **Heatstroke's one applied modifier** is `weapon_damage_multiplier` × 0.4 with Heatstroke, on `requires: { exuro_target_ignited_by_prototype: "true" }`, the user's setting (true only):
  "a generic burning target does not establish this condition". Fights and static results read it as set, for every enemy.
- The prototype talent is `partial` (the explosion omitted); Chain Combustion and Heatstroke are `complete` though nothing applies them. No rule in `simulation.json` touches the set.

What the engine has, and lacks:
- **The turret's burn:** the Incinerator Turret's fight rule has a window and a `burning` status at `assumed_ticking_dps`, applied to the enemy being shot for its window and
  `burn_duration_seconds` after. Its rate isn't live (no `rateRead`): a skill's status keeps the amount it first went on with on each enemy. While a talent's burn runs on that enemy,
  the skill's deals nothing and waits (R63).
- **Which skill's burn:** each enemy holds skills' statuses apart from talents' (`TargetStatuses.FromSkills`), but keyed by status only. The Incinerator Turret, Burn Sticky Bomb,
  Firestarter Chem Launcher and Airburst Seeker Mine all burn, write the same entry, and the first one's rate is kept. So the fight knows "a skill's burn", not the turret's: "set on fire
  by the prototype" needs a skill (or slot) dimension in what each enemy holds, not only a filter on a key.
- **Heatstroke's key:** a status observer rule (`kind: status`, no event) already turns a selector key on while the enemy shot has the status and off otherwise, so it would already
  replace the setting, but from any source (Ember Engine's, Ignited's and every other burn). That's the naive shape, to reject. Weapon damage reads the held enemy's keys (ADR 0011), so a
  key on per enemy does reach the shots at that enemy.
- **Chain Combustion:** a spread (ADR 0013, `skillStatuses`, ADR 0015) puts a status newly on the enemy shot on living enemies within reach, carrying a skill's own rate (R105). But a
  spread is keyed by talent and fires for any skill's status (no per-skill filter); its copy goes on as the player's status with that rate (`ApplyDirect`), not as a skill's, so a filtered
  key couldn't see it; and a spread's status sets off no other spread. A chain that counts as the turret's, and chains again, needs all three. Fights place enemies only with
  `enemySpacing` (ADR 0013); without it nothing is in reach.
- **Range +25%:** nothing in fights reads `range_meters` (ADR 0016 lists it as reach, not an area); the turret's is `15 × 1` and the overcharged one `15 × (1 + 0)`, and no output reads
  Heatstroke's 25%.
- **The rest:** fights don't aim, so the 360° rotation changes nothing; nothing damages the player with their own turret; nothing disables a turret (skills have no health in fights,
  enemies don't target them, the Decoy apart, ADR 0034, and ADR 0035's disrupt goes on enemies), so the explosion has nothing to set it off.

## Questions for the source (R194)

0. **Which rules** in the current build: the prototype talent's, Chain Combustion's and Heatstroke's rules or scripts, and which burns the three-piece's `burn_damage` reaches.
1. **"Set on fire by the prototype":** which burns count (the turret's flame only; a chained burn; a burn the turret refreshes; a Firestarter's or a talent's burn refreshing a
   prototype burn), from when to when (the burn's run, the flame's contact, or something else), per enemy or per player; whether the enemy counts while a talent's burn runs on it and the
   turret's waits; and whether two turrets, or a redeploy before the old one ends, give separate runs.
2. **Heatstroke:** what "+40% Amplified Weapon Damage" is (a multiplier of its own, beside or inside the pack's `weapon_damage_multiplier`), which damage takes it (bullets only, or also
   talents' and statuses'), and the +25% range's base, what it changes, and whether it stacks with Overcharge's range.
3. **Chain Combustion:** on what it fires (each burn newly on from the turret, each tick, the enemy's death), from which enemy and within 10 m of what, which burn it puts on (the turret's
   rate copied, the default player burn, or its own), any cooldown or limit, and whether chained burns chain again.
4. **The rest:** what disables the turret in PvE (its health, an enemy EMP, a recall or cancel) and what its explosion deals (the pack omits a 5 m radius), and whether immunity and rotation
   do anything a fight could see.
5. **Rows** you'd propose and which engine fields they need, and in-game checks where the source can't say.

R194 also carries a text fix after R193: `combustion_initial_burn_debuff`'s description says the debuff is held off "0.5 s after the set's last successful roll"; the engine (as R192
reads the source) holds it from a successful roll until 0.5 s after the last listed status heard.

## Readings (R194)

From build 6644249, without execution (R194_SOURCE_REVIEW.md; "inferred" marks the source review's own inferences):
- **No talent rules, only scripts.** Heatstroke and Chain Combustion each listen on the player for a Burn whose skill is the turret family while a skill with the Flamethrower mod is
  equipped: in practice, the Incinerator's flame burns. Each report starts its effect on that enemy for the report's duration (the turret's burn duration), single-instance, not
  refreshed (inferred). A chained burn (inferred), a Firestarter's and a talent's burn don't count. Where a talent's burn already runs, the turret's does nothing (R61, inferred);
  whether the listener still hears it is R59's open question.
- **Heatstroke:** a ×1.4 `Taken` modifier on the enemy, `SOURCE_PROJECTILE`, from anyone: bullets only (R174's filter), for the burn's run. Its +25% range is in the flame's
  `15 × (1 + mods)`; the pack's Overcharge range has nothing to stack with.
- **Chain Combustion:** every 0.5 s for the burn's run, a Burn from the player on each hostile within 10 m of the burning enemy (itself apart), at the turret's burn damage and full
  duration; no cooldown, no count, and a chained burn chains nothing (inferred).
- **The three-piece's 40%** is the source's `BurnDamageModBonus`, beside Status Effects (inferred) in every burn formula (the four skills' and the default burn); the pack's `burn_damage` is in none.
- **The rest:** the explosion is 100 to 200 BLAST in 5 m on some finishes, negligible; this build's four-piece has no immunity attribute; fights don't aim.

## Decisions

The owner's calls (2026-11-28):
1. **Heatstroke per enemy:** in a fight that drives talent triggers, an enemy the Incinerator Turret's burn newly goes on takes Heatstroke's ×1.4 on bullets for that burn's run, not
   renewed while on. The user's `exuro_target_ignited_by_prototype` is ignored there; static and preview results, and undriven fights, keep it. The multiplier moves to the bullets-only
   stat (`projectile_weapon_damage_multiplier`).
2. **Chain Combustion repeats:** every 0.5 s for the turret burn's run, each living enemy within `exuro_chain_ignite_radius` of the burning one (placed by `enemySpacing`; without it,
   nobody) takes a burn at the turret's rate for its full length, as the player's burn; a chained burn starts neither Heatstroke nor another chain, and does nothing on an enemy already
   burning.
3. **A blocked turret burn counts for nothing:** where a talent's burn already runs and the turret's waits (R63), neither Heatstroke nor the chain starts. No in-game check covers
   it yet; R196 asked for one, and ShadeTech added it.
4. **Ember Engine stays as decided** (ADR 0046, revisited): skills' statuses don't roll until the in-game checks are read.

Left out: the explosion, disabling the turret, rotation and immunity, and the flame's range in fights (fights don't aim or place the turret); R194's static range row
(`15 × (1 + exuro_heatstroke_range_bonus)`) went in with R196, for previews.

How the engine reads these (this ADR's, following the calls):
- **"That burn's run"** is the turret's burn's stay on that enemy as the fight holds it: from newly on until it stops dealing. A skill's burn applied again while on stays on and isn't
  new (ADR 0015), so Heatstroke and the chain hold while the turret keeps the enemy burning, not for one application's length. In the source the burn isn't refreshed, so it lapses and
  each new report restarts both: nearly the same, without the short gaps between a lapse and the next report. The sdf check "Exuro: Heatstroke's length (R194)" bears on it.
- **A chained copy is a burn like a talent's** (ADR 0015's copies): it goes on as the player's, ticks at the turret's rate as burn damage, not skill damage, and while it runs the
  turret's burn on that enemy waits (R63; the source's turret burn does nothing on a burning enemy, R61). By decision 3 that enemy then takes neither Heatstroke nor a chain from
  it. When the copy ends, a waiting turret burn starts dealing and is newly on (ADR 0015), so both start then, as the source's next report would.

## Plan

1. **Readings** (R194, readings only): sent 2026-11-28 (ShadeTech).
   Answered 2026-11-28 (`25b6ca6`).
2. **The owner's calls:** made 2026-11-28 (above).
3. **The engine's fields:** each enemy's held skill statuses carry the skill that put them on (today they're keyed by status only), so a burn's newly-on event names its skill; a
   buff that hears one skill's burn newly on and holds while that burn stays on the enemy; a spread from that skill's burn repeating every 0.5 s while it stays on, by a stat's
   radius, whose copies go on as the player's and start nothing.
   - **Stage 1, Heatstroke's key** (built 2026-11-29): a status observer takes `fromSkill`. Each enemy's skill-held status notes the skill that put it
     on first (the one whose rate it keeps), and the key is on while the enemy shot holds that skill's own, dealing: not while a talent's runs there.
     So it holds while the turret keeps the enemy burning and goes with the burn, as the engine's reading above has it, with no timed buff.
   - **Stage 2, Chain Combustion's spread** (built 2026-11-29): a spread takes `fromSkill`, `withinStat` and `repeat`. While the enemy shot holds
     the skill's own status, as it newly goes on and then every `repeat` (read at the skill's ticks, at most 0.1 s apart), each living enemy in
     reach not burning takes the burn as the player's, for one full application at the skill's rate; the copies set nothing off. The engine's
     fields are done; R196 asks for the rows (sent 2026-11-29, ShadeTech).
4. **Rows** (R196): Heatstroke's buff and multiplier in the bullets-only stat, Chain Combustion's spread, and the three-piece's `burn_damage` in the burn formulas; then their adoption,
   with figures, recorded in the ledger. Sent 2026-11-29 (ShadeTech), answered (`7c69674`), and `r196.candidate.1` adopted
   2026-11-29: every figure reproduces exactly.

## Consequences

- Fights that drive talent triggers no longer read `exuro_target_ignited_by_prototype` in a build with four pieces and Heatstroke: bullets at an enemy carrying the turret's burn take
  the 40%, others don't, and a talent's burn alone doesn't count, where today the setting reaches every enemy. Without the Incinerator Turret, Heatstroke gives nothing there.
- Heatstroke's 40% moves to the bullets-only stat everywhere, so with the setting on, Afterburn's and Regicide's blasts no longer take it, in static and preview results too.
- The three-piece's 40% `burn_damage` goes into every burn formula: static and fight burn figures rise for any build with three or more pieces.
- Static and preview results keep the setting for every enemy; fights that don't drive talent triggers read it as set; a fight with the Incinerator Turret but no Heatstroke moves only
  by the chain and the three-piece.
- Chain Combustion needs placed enemies (`enemySpacing`); without them it reaches nobody, as spreads do.
- No frozen build carries the set.
