# ADR 0050: Future Initiative in fights

Status: Accepted, 2026-12-02, and done: R201's readings (ShadeTech), the owner's calls, the engine (3a #500, 3b #501) and
the rows (`r202.candidate.1`, adopted 2026-12-03). With Umbra
Initiative done (ADR 0049), the owner chose Future Initiative next. It takes up the coverage survey's item 5 for `full_armor`
(SIMULATOR_COVERAGE_SURVEY.md) and the set's row in its table of sets' own keys.

## Context

Future Initiative's four pieces (Ground Control, `gear_talent_ground_control`):

> Increases you and your allies' total weapon and skill damage by 15% when at full armor. When you repair an ally, you and all allies within
> 5m of you are also repaired for 60% of that amount.

The chest's Tactical Superiority raises the bonus to 25%, and the backpack's Advanced Combat Tactics the proximity repair to 120%.

In the pack:
- **The bonus** is two four-piece modifiers, `total_weapon_damage` and `total_skill_damage`, each `0.15 + 0.10 * has_talent(tactical_superiority)`,
  on `requires: { full_armor: "true" }`. `full_armor` ("At full armor") is a true-only selector, the user's setting.
- **Safeguard** (and Perfect Safeguard) read the same setting: `total_skill_repair` +130% (160%) while at full armor. These four modifiers
  are the setting's only readers. The source's Safeguard rule is already read (UNMODELED_TALENTS_SOURCE_REVIEW.md): the bonus applies while
  `Agent.CurrentArmor >= PlayerArmorFinal` and goes when armor drops below full.
- **Which damage the bonus reaches today:**
  - `total_weapon_damage` sits in `weapon_damage_unamplified`, so weapon shots take it, as do Afterburn's detonation and Plague of the
    Outcasts (which read the weapon's damage). Burn, bleed and poison ticks and Toxic Delivery don't.
  - Skills take `total_skill_damage`, read as they deploy, except the live-rate skills (Assault Turret, Stinger Hive, Oxidizer, Fixer), which
    read it at each 0.1 s batch (ADR 0012, ADR 0031).
- **The proximity repair** is an estimate from the user's `ground_control_eligible_ally_repair`; it needs an ally to repair, so fights step
  it aside (ADR 0021).
- **Ground Control's ally effect** gives allies a flat 15% (no Tactical Superiority term); it isn't part of a fight.
- **Coverage:** the three set talents say `complete` on R35's parameter comparison, though fights move none of it. No rule in
  `simulation.json` touches the set or Safeguard.

What fights have:
- **Armor under enemy fire:** fights with `includeIncoming` track the player's armor (`IncomingDamageState`). `ArmorFull` is armor at its
  maximum, as Safeguard's source test is, and ignores bonus armor. Without enemy fire nothing touches armor.
- **What else reads armor today:** Headache's step at full armor adds lasting bonus armor in place of a repair (ADR 0021); Clutch's
  `whileArmorBelow`; the repair skills' `useArmorBelow` and `repairBelow`; kits' threshold; Into the Light's spend (ADR 0049). None of them
  touches `full_armor`.
- **Hits that leave armor full:** a hit is spent from timed, then lasting, then the state's bonus armor before armor, and a raised shield
  takes whole hits before armor. So while bonus armor or a shield absorbs fire, armor stays full and `ArmorFull` stays true. A hit on bonus
  armor still fires `damaged`; a hit the shield takes whole fires nothing (Vigilance's lockout ignores it).
- **Going down** puts armor at 0; a revive gives back a share and clears bonus armor (ADR 0037).
- **Reads:** a modifier's `requires` reads a driven key live. Every event that reads the state (a shot, an enemy attempt, a reload, a skill
  entry, a status tick, a pickup, a whole second, a cover boundary, a buff's edge) first brings regeneration up to that time, then refreshes
  the state (a skill's deploy did so only for the repair skills until stage 3a). So no damage would read a stale key, though nothing marks the moment regeneration fills armor between events; only things the
  key releases (a `skillUse` waiting on a key, a `whileKey` gate) would wait for the next event. This holds only in fights with talent
  triggers: without them the state never refreshes.
- **How a changing key gets in:** ADR 0049's open cycle overrides the pack's own `in_cover` selector at each refresh (`Covered`), and ADR
  0021's `bonus_armor` reading is refreshed with the state. A pack rule's key has one owning talent and runs only when that talent is
  selected (`trigger-key-conflict` otherwise), so a row owned by Ground Control wouldn't drive the key for a build with Safeguard alone, and
  two rows on one key refuse the fight. A built-in override, like `in_cover`, would serve every reader.
- **Repair skills** are used only below full armor and read as they deploy (the Fixer reads live, ticking only below full; ADR 0030). So
  Safeguard, driven by the same key, would never raise the player's own skill repairs, where a user setting it by hand has it on today. (The
  Repair Trap's mines and the Reinforcer and Mender clouds also repair at full armor, but there nothing is missing.)
- **Fights without enemy fire:** where a reading needs the player's pools, it steps aside and the key keeps the user's setting, and the
  result names the talent (Hackstep's `bonus_armor`); repair skills waiting for armor below full step aside too.

## Questions for the source (R201)

0. **A first reading** of Ground Control's rule on build 6644249 (Y8S4): its listeners and attributes, and the PvE values (15%, 25% with
   Tactical Superiority). Is it Safeguard's shape (on while `CurrentArmor >= PlayerArmorFinal`, off when armor drops below), on the same
   attributes?
1. **Full armor:**
   - Does a raised shield count in the test (R148 found the repair skills' "damaged" test takes the shield's state)?
   - Does bonus armor count or matter? (The engine's default: a hit absorbed by bonus armor leaves armor full.)
   - Is it checked continuously, on armor changing, or at each hit?
2. **The bonus:**
   - Does it go at once when armor drops (synchronous with the damage), or on a tick or after a delay? Does it return as soon as armor is
     full again? (In the engine an enemy attempt lands before a player shot at the same time, so that shot already reads the lower armor.)
   - Which damage does it reach? The pack has it in total weapon damage (weapon shots, Afterburn's detonation, Plague's debuff; not burn,
     bleed or poison ticks) and total skill damage (read as skills deploy, or at each batch for live rates). Please confirm or correct.
   - Optionally: does Tactical Superiority's 25% reach allies (the pack gives allies 15)?
3. **Allies:** the ally bonus and the proximity repair need an ally; please confirm nothing of either reaches the player alone.
4. **Rows** you'd propose and the engine fields they'd need, and in-game checks where the source can't say.

## Calls for the owner (after R201; decided below)

- **Fights under enemy fire with talent triggers:** drive `full_armor` from the player's armor, in place of the user's setting.
- **How it's driven:** a built-in override of the pack's `full_armor` selector at each refresh, as `in_cover` is in the open cycle (serving
  Ground Control and Safeguard alike), or a pack row (one owner, so not both).
- **Safeguard:** follow the same driven key (and lose its own repairs, which happen only below full armor), or keep it on the user's
  setting.
- **Fights without enemy fire:** step aside, keeping the user's setting with a note (as Hackstep's reading does), or full throughout (the
  bonus always on). **Fights under fire without talent triggers:** the state never refreshes there, so the user's setting.
- **Hits absorbed by bonus armor or a raised shield** keep the bonus, if the source doesn't say otherwise.
- **The result's notes and the Desktop:** the set-settings note stops naming `full_armor` where it's driven, a fight that steps aside says
  so, and the Desktop's "At full armor" setting says where fights ignore it.

## Readings (R201)

R201_SOURCE_REVIEW.md, build 6644249 (its files byte-identical to 6615452's). Inferences are marked (inf), as the source marks them.
- **Not Safeguard's shape.** The four-piece runs a script every 0.5 s on each group member within 100 m, the wearer included. A member whose
  `PlayerArmor` equals `MaxPlayerArmor` at that pass gets +15% (+25% with Tactical Superiority) to `GearTalentWeaponDamageModBonus` and
  `GearTalentAllSkillsDamageModBonus`, the pack's total weapon and skill damage. **Any damage** to the member ends it at once (inf)
  (`AgentHealthListener`), whatever armor is left. It comes back at the first pass that finds armor full again, so up to 0.5 s later. The
  first pass runs at the grant, so the bonus is on from the start at full armor.
- **Bonus armor and a raised shield** aren't in the test. Whether a hit they absorb counts as damage isn't in the data. The source infers a
  shield's hits don't count (the shield is its own entity); for bonus armor it makes no inference. In-game checks 1 and 2.
- **Safeguard's rule** reads `CurrentArmor >= PlayerArmorFinal`: on while armor is full, off when it drops, back as soon as the rule system
  sees full armor; when it re-evaluates is game code.
- **Reach:** the weapon bonus is its own multiplier in the weapon's damage formulas only (every bullet, no status attribute), consistent with
  the pack's reach, though the source can't confirm Afterburn's or Plague's share. The skill bonus is its own multiplier in 45 skill damage formulas, skills' burn and bleed ticks included, but not the Gas Bomber's
  poison, the Leech Hive, the tech hive's damage and healing, or the Precision Smart Cover's damage (the pack already leaves the Leech
  Hive and the Gas Bomber's poison out). A skill reading its damage live sees the bonus come and go (inf).
- **Allies:** each member's test is their own armor and the value the wearer's, so Tactical Superiority's 25% reaches allies (the pack gives
  15%, on the giver's armor). **The proximity repair** excludes the wearer (`myIncludeSelf FALSE`, inf; in-game check 6): nothing of it reaches a player alone.
- **A second rule** with the same test applies the weapon bonus and skill repair (not skill damage), and nothing found assigns it: left over
  (inf).

## Decisions

The owner's calls of 2026-12-02:
- **Ground Control follows the source's shape** in fights under enemy fire: off at once on any damage to the player, back at the next 0.5 s
  pass (counted from the fight's start) that finds armor at its maximum. It needs its own key, apart from `full_armor`, so R202's rows move
  its two modifiers to it.
- **Safeguard and Perfect Safeguard follow the armor,** as their rule reads: on while armor is at its maximum, back at the first event
  after armor fills (nothing reads it sooner). The
  player's own repair skills act only below full armor, so in those fights Safeguard never raises them.
- **Bonus armor absorbing a hit ends Ground Control's bonus; a raised shield taking a hit whole doesn't.** A status tick on the player
  (ADR 0018) is damage too and ends it.
- **Fights without enemy fire count armor as full throughout:** Ground Control's bonus and Safeguard's are on for the whole fight, and the
  "At full armor" setting doesn't count there. Nothing changes during such a fight, so this holds with or without talent triggers: it's set
  once, as the peek cycle sets `in_cover`.

Assumed here (not the owner's calls):
- **Under enemy fire, only driven fights** (talent triggers) follow the armor: the state refreshes only there. Fights under fire without
  them keep the setting. Static and preview results keep it.
- **`full_armor` is overridden built in,** like `in_cover` in the open cycle (ADR 0049): it serves every reader, whatever the talent. A
  modifier's `requires` reads it live. Trigger rules decide their `requires` once, at the start, where armor is full, and none reads
  `full_armor` today. The validator reserves it as it does `in_cover` (refused in skill rules' `requires`, pools and cover stacks), and a
  `skillUse` waiting on it is refused, since it would wait for the next event.
- **"Full" ignores bonus armor,** as `ArmorFull` already does. Going down ends both bonuses. A revive's share isn't full unless the hive
  is overcharged (100%, R165): then Safeguard is back at once and Ground Control at the next pass.
- **Damage is what fires `damaged`:** a hit on bonus armor, armor or health, and a status tick on the player. An attempt that never lands
  isn't: a miss, Trophy's hits removed (ADR 0034), hits drawn by the Decoy, hits blocked in the revive's grace, attempts blocked by cover,
  and a hit the shield takes whole.
- **The pass grid starts at 0:** the first pass is at the fight's start, then every 0.5 s. Passes aren't events: the key is worked out
  where it's read, on from the first pass at or after armor last filled that also comes after the last damage (regeneration's fill counted
  at the moment armor got there). So a pass at the time of a hit doesn't restore what the hit took off, and other builds' event ties don't
  move. A live skill batch that runs before an enemy hit at the same time (ADR 0012's order) reads the key as it stood before the hit.
- **The pass key alone carries Ground Control's bonus in fights:** armor falls only through damage (max armor is fixed), and damage takes
  the key off.

## Plan

1. **Readings** (R201, readings only). Sent 2026-12-02 (ShadeTech), answered (`0f5fdfb`).
2. **The owner's calls,** above (2026-12-02).
3. **The engine's fields:**
   - **3a** (built). The built-in `full_armor` override: armor at its maximum in driven fights under enemy fire, true throughout in every fight
     without it. The validator's reservation (no rule's key, bank or `requires`, no skill's, zone mark's, cycle's, pool's or count's key) and
     the `skillUse` refusal; a deploy brings regeneration up to its time first; a repair that fills armor fills it exactly; the input's "Set
     from the player's armor, not chosen" line (as the cover cycle's); the Desktop's enemy-fire box says so (the setting's own text is the
     pack's, R202's); and the docs (the coverage survey's item 5, the ledger's P13, which said the key feeds only Safeguard).
   - **3b** (built). A pack row for a key passed on at fixed intervals while armor is full and taken off on `damaged` (`simulation.armorPasses`, or
     as R202 names it): its talent, key and interval. It steps aside outside driven fights under enemy fire. Off is an empty value, so the
     key's static default (on) doesn't stand in for it; armor knows when it last filled (regeneration at the moment it got there).
4. **Rows** (R202, sent 2026-12-02, ShadeTech): Ground Control's modifiers `requires` both `full_armor` and the pass key, which is on outside fights (its default, or as
   R202 has it), so static results don't change; in driven fights under fire the pass key decides. Also the allies' terms (the wearer's
   value, on the ally's own armor), the proximity repair's text (the wearer isn't repaired), the "At full armor" setting's text (where fights
   set it) and coverage. Then their adoption, with figures,
   recorded in the ledger. R202 answered (ShadeTech) with the key `ground_control_full_armor_pass` (default on), and
   `r202.candidate.1` was adopted 2026-12-03: every figure reproduces exactly.

## Consequences

- Fights without enemy fire, and driven fights under it, no longer read the "At full armor" setting. Safeguard follows the player's armor
  (on throughout without enemy fire), and Ground Control follows its own passes (`ground_control_full_armor_pass`, from `r202.candidate.1`),
  so a hit bonus armor absorbs ends it, as the owner chose.
- Static and preview results, and undriven fights under enemy fire, keep the setting.
- No frozen build carries the set or Safeguard.
