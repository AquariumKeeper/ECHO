# Pack schema v2

**Status:** Draft. The owner accepted the direction on 2026-10-25; the field-level
details are for review with the data project.
**Decisions:** [ADR 0001](adr/0001-pack-schema-v2.md) (this schema) and
[ADR 0002](adr/0002-retire-go-compatibility.md) (no Go compatibility; Division 2
only).
**Audience:** the data project, which produces packs, and this repository, which
consumes them.

This document defines the game data the C# planner loads. It replaces the
Go-era format (v1, `schemaVersion: 1`). The active Division 2 delivery is produced
by ShadeTech; its exact pack bytes live in `data/packs/division-2/` and its assembly
pins, reports, notices and evidence in `data/deliveries/division-2/`. The frozen
converter output remains in `data/references/division-2-v1-conversion/` for
read-only migration tests. The [v1 → v2 mapping](#v1--v2-mapping) specifies that
converter, independently of current producer delivery.

The JSON Schema (draft 2020-12) will be published from this repository as
`schemas/pack-v2/*.schema.json`. Where the prose and the schema disagree, the
schema is authoritative.

## 1. Delivery

A pack is a directory:

```text
division-2/
  manifest.json        identity, versions, capabilities, file hashes
  rules.json           everything the calculation engine reads
  simulation.json      simulator rules
  presentation.json    layout, theme, artwork registry
  share-codes.json     tables for decoding legacy (v1–v12) share codes
  provenance.md        source evidence, as today
  assets/              artwork files listed in presentation.json
```

### manifest.json

```json
{
  "schemaVersion": 2,
  "id": "division_2",
  "name": "The Division 2",
  "version": "y8s3.2-pve.2026-10-25.shields-swaps.1",
  "gameVersion": "Year 8 Season 3 – Title Update Y8S3.2 (PvE)",
  "description": "…",
  "capabilities": ["weapons", "prototype", "skill-mods", "party", "talent-copy", "simulation"],
  "files": {
    "rules.json": { "sha256": "…", "bytes": 0 },
    "simulation.json": { "sha256": "…", "bytes": 0 },
    "presentation.json": { "sha256": "…", "bytes": 0 },
    "share-codes.json": { "sha256": "…", "bytes": 0 },
    "provenance.md": { "sha256": "…", "bytes": 0 }
  },
  "assetsSha256": "…"
}
```

- **`capabilities`:** the app rejects a pack that declares a capability it doesn't
  implement. It never loads such a pack with that part ignored. Add capabilities
  only by agreement.
- **`files`:** the app verifies these hashes at load, and packaging verifies them
  again.
- **`assetsSha256`:** the directory digest: SHA-256 of the lines
  `<sha256>  <path>\n`, sorted by path (ordinal).
- **Versioning:** `version` changes with every data delivery. `schemaVersion`
  changes only when this specification changes incompatibly.

## 2. General rules

JSON readers accept at most 64 levels of nesting; deeper input is rejected as
`json-syntax`.

These apply to every file.

- **Encoding:**
  - UTF-8 without a byte-order mark, and only valid UTF-8.
  - Line endings are LF.
  - Pretty-printing is optional. Key order within objects carries no meaning.
- **Strict JSON:**
  - Property names are case-sensitive and must match the schema exactly.
  - Unknown properties are errors.
  - The same property must not appear twice in one object.
  - `null` is never valid. Omit an optional property instead; each optional
    property has a stated default.
- **Ids:**
  - Must match `\A[a-z][a-z0-9_]*\z`.
  - Must be unique within their collection, and stable across deliveries:
    saved builds and share codes refer to them.
  - **Every id that exists in the v1 pack keeps its value in v2.**
  - A renamed or removed id needs an entry in `rules.json` `renamedIds` (see
    below) so that old builds can be migrated.
- **Order:** arrays are kept in the order authored. Order has meaning in these
  places, and the engine follows it:
  - the order in which effects are applied
  - set bonuses
  - talent slots
  - preview outputs
  - prerequisite tie-breaking
  - display order in the app

  Don't re-sort arrays that are already ordered. A deliberate reorder is a data
  change and can change results.
- **Numbers:**
  - Must be finite.
  - Fields specified as integers must be whole numbers no larger than
    9,007,199,254,740,991 (2^53 − 1).
  - Ratios use fractions, so 15% is `0.15`.
- **Text:** `name` values are plain, non-empty text. `description` values are
  plain text and may be empty.
- **Expressions:**
  - Written as strings, in the existing expression language: arithmetic,
    comparisons, `&&`, `||`, `?:`, and the functions `min`, `max`, `floor`, `ceil`,
    `round`, `abs`, `sqrt`, `clamp`, `lerp`, `curve`, `has_tag`,
    `has_selected_tag`, `has_talent`, `context_value`.
  - The first argument of `curve`, `has_tag`, `has_selected_tag`, `has_talent` and
    `context_value` **must be a string literal**. This is new in v2; v1 checked it
    only for `has_talent` and `context_value`.
  - Identifiers refer to stat ids.

## 3. Modifiers

A modifier is the common shape for any effect on a stat.

```json
{ "stat": "weapon_damage", "op": "flat", "value": 0.15 }
{ "stat": "total_weapon_damage", "op": "flat", "value": "0.01 + 0.01 * min(max(skill_tier, 0), 6)",
  "requires": { "empathic_resolve_self_repair": "true" } }
```

| Property | Type | Default | Meaning |
| --- | --- | --- | --- |
| `stat` | stat id | required | The stat being modified |
| `op` | `flat` \| `mult` \| `override` | required | `flat` adds. `mult` multiplies by (1 + value). `override` replaces the stat's value; if several overrides apply, the last one applied wins. |
| `value` | number or expression | required | The amount. An expression is a non-empty string. |
| `when` | expression | none | Applies only when the expression is true. It runs before any stat is computed, so it may use functions (`has_tag`, `has_talent`, `context_value`, …) but no stat identifiers. |
| `requires` | object mapping a selector id to a value | none | Applies only while every listed [selector](#selectors) currently has the listed value |
| `whileHolstered` | boolean | `false` | Applies only while the item's weapon is *not* the active weapon. Only valid on talents in weapon slots. |

The `inc` operation and stat buckets (`bucket`) are **removed**: Division 2 never
used them. Both can be reintroduced as a capability if needed.

Upgrades that apply per rank (account upgrades and item upgrades) must use
numeric values. They must not use `when` or `override`.

## 4. rules.json

```json
{
  "level": 40,
  "stats": [ … ],
  "curves": { … },
  "selectors": [ … ],
  "numericInputs": [ … ],
  "buildOutputs": [ … ],
  "attributes": [ … ],
  "templates": { "attributeSlots": { … }, "modSlots": { … }, "talentSlots": { … }, "upgrades": { … } },
  "slots": [ … ],
  "equipmentLimits": [ … ],
  "items": [ … ],
  "mods": [ … ],
  "talents": [ … ],
  "sets": [ … ],
  "prototype": { … },
  "accountUpgrades": [ … ],
  "skillSlots": [ … ],
  "skills": [ … ],
  "specializations": [ … ],
  "renamedIds": { }
}
```

### level

`level` is the character level, used as `level` in skill-preview expressions.
Division 2 is fixed at 40. Character progression, point allocation, primary
stats and item level requirements are **removed**.

### stats

```json
{ "id": "weapon_damage", "name": "Weapon Damage", "format": "percent", "formula": "0",
  "shortName": "WD", "description": "", "min": 0, "max": 10 }
```

- Every stat is computed from its `formula`. The v1 field `kind` is gone: Division
  2 had only `derived` stats.
- `format` is `integer`, `decimal` or `percent`. It is required.
- `min` and `max` are optional bounds, applied after all modifiers.
- Formulas must not depend on each other in a cycle.

### curves

```json
"curves": { "skill_assault_turret_damage_tiers": [[0, 0], [1, 0.1], [6, 0.6]] }
```

Each curve is at least one `[x, y]` point, sorted so that `x` never decreases.
Between points the value is interpolated linearly; outside the range it is
clamped to the end values.

### selectors

New in v2. In v1, the context keys used in gates were never declared; there are
111 of them besides `weapon_slot`. Declaring them makes it possible to:

- reject a misspelled key in a modifier gate,
- build the Assumptions tab directly from the pack,
- show only the selectors that an equipped source actually reads (F46).

```json
{ "id": "overwatch_active", "name": "Overwatch active", "values": ["true"],
  "section": "Talents and gear", "description": "…" }
{ "id": "headshot_mode", "name": "Hit location", "values": ["body", "headshot"], "section": "Weapon" }
```

- A selector with one value works as an on/off toggle: on means it has that value,
  off means it has no value.
- A selector with several values is a choice.
- `default` is new on 2026-11-15 (ADR 0019: Versatile's bands), optional: one of the selector's values, which the selector reads
  while the user hasn't set it, in calculations and fights alike. Without one, an unset selector has no value and matches no
  `requires`. Only a `distance` rule with phases may drive a selector that has a default: a rule that turns its key off removes
  the value, which would expose the default. The Desktop's "Default" choice names it.
- `weapon_slot` is **not** declared here. The active weapon is built into the
  engine; see [items](#items).
- `fight_context` is new on 2026-11-18 (ADR 0023), built in and **not** declared here (a pack selector with that id is refused,
  `reserved-selector`). It reads `fight` in fights with talent triggers and `static` everywhere else, unset included; nobody else
  can set it. A modifier's `requires` may name it, with `static` or `fight`; a fight rule's may not (`bad-sim-trigger`), since a
  fight rule always runs in a fight. A modifier that requires `static` holds only outside those fights, so a talent's static
  expected value can step aside where a fight rule plays the mechanic. Such a gate warns (`static-gate-unruled`) unless it's on a
  talent with a fight rule: elsewhere driven fights run without the modifier and nothing in its place. A fight without talent
  triggers reads `static`, so a static value no rule plays still refuses there. A driven fight's coverage leaves out the
  modifiers it set aside.

### numericInputs

These are the v1 `numericContextInputs`, unchanged apart from the name:
`id`, `name`, `description`, `min`, `max`, `step`, `default`, `global`, `options`,
`group`, `groupName` and `section`. `section` refers to an assumption section in
`presentation.json`.

### buildOutputs

Unchanged from v1: `id`, `name`, `description`, `format`, `formula`. Formulas can
also use the values `<skillSlot>_dps` and `<skillSlot>_shield`.

### attributes

```json
{ "id": "assault_rifle_damage_weapon_core", "name": "Assault Rifle Damage (Offensive)",
  "stat": "assault_rifle_damage", "min": 0.005, "max": 0.15, "step": 0.001,
  "format": "percent", "category": "offensive", "core": true,
  "prototype": { "max": 0.225 }, "countStat": "…" }
```

- An attribute always adds its rolled value to its stat. The v1 `op` field is
  removed; it was always `flat`.
- `step` is required.
- `prototype` is optional and holds `max` (required within it) and `min`
  (default: the attribute's `max`).

### templates

These shared definitions replace the slot definitions that v1 repeated on every
item. Division 2 has 57 distinct attribute-slot definitions, 108 mod-slot
definitions, 258 talent-slot definitions and 8 upgrade definitions, spread over
1,022 items.

```json
"templates": {
  "attributeSlots": {
    "gear_standard": [
      { "id": "core_1", "name": "Core 1", "choices": [
        { "attribute": "armor_gear_core" }, { "attribute": "weapon_damage_gear_core" }, { "attribute": "skill_tier_gear_core" } ] },
      { "id": "minor_1", "name": "Minor 1", "choices": [ … ] }
    ]
  },
  "modSlots":    { "gear_one_mod": [ { "id": "mod_1", "name": "Mod", "choices": ["critical_hit_chance_gear_mod", "…"] } ] },
  "talentSlots": { "chest_talents": [ { "id": "talent", "name": "Talent", "choices": ["…"] } ] },
  "upgrades":    { "gear_expertise": { "name": "Expertise", "description": "…", "maxRank": 30,
                   "modifiersPerRank": [ { "stat": "gear_base_armor", "op": "flat", "value": 800 } ] } }
}
```

- An attribute choice can override the attribute's range for that slot with
  `min`, `max` and `step`, as v1's `ItemAttributeChoice` could.
- From 2026-11-02 an attribute choice may name a `countStat`, a declared stat that a
  valid configured roll of that choice adds 1 to, beside the attribute's own
  `countStat`. Because it sits on the slot template, it counts only the items using that
  template (R38: Slotted's colour counts of the Investor mask's own bonus attributes,
  with one stat per colour on its minor slots' choices). Expertise and mod rolls don't
  count; the writer omits it when empty.
- Template names are ids, but they're internal to the pack and never saved in a
  build.

### slots

```json
{ "id": "primary_weapon", "name": "Primary Weapon", "accepts": ["weapon"], "weapon": true }
```

- `weapon: true` marks the slots that can hold the active weapon. In Division 2
  these are `primary_weapon`, `secondary_weapon` and `sidearm`.
- The `icon` moves to `presentation.json`.
- The order of the `slots` array is the order in which effects are applied.

### equipmentLimits (optional)

Omitting this array means no equipment-count limits. A nonempty array uses the
`equipment-limits` manifest capability. Each rule requires all five fields:

```json
{ "id": "exotic_gear", "name": "Exotic gear", "tag": "exotic",
  "slots": ["mask", "chest", "backpack", "gloves", "holster", "knees"],
  "maximum": 1 }
```

`id` is unique within this array; `name` is nonempty. `tag` names a tag present
on at least one item. `slots` is a nonempty, duplicate-free array of declared
slot IDs. `maximum` is an integer from zero through 2^53 − 1. Every correctly
placed item with that exact tag in those exact slots consumes one allowance.
Rules apply independently, in authored order; weapon slots count only when
explicitly listed. Tag matching is ordinal and case-sensitive.

Exceeding a rule emits an error `equipment-limit-exceeded` for each matching
equipped slot (`Subject`), with the rule ID as `Target`. The message names the
allowance, equipped count/items and number to remove. The resolver retains every
item: imports, saves and ordinary edits remain available. Comparisons, candidate
previews, upgrade ranking and simulation must not publish valid results for an
offending build. Repair edits and undo remain ordinary session operations.

The example is not itself game data. The bundled pack has two limits: one exotic
gear piece (`exotic_gear`) and one exotic weapon (`exotic_weapon`).

### items

Gear piece:

```json
{ "id": "mask_n_5_11_tactical_mask", "name": "5.11 Tactical Mask", "slot": "mask",
  "tags": ["gear", "armor", "brand_n_5_11_tactical"],
  "modifiers": [ { "stat": "gear_base_armor", "op": "flat", "value": 80000 } ],
  "attributeSlots": "gear_standard", "modSlots": "gear_one_mod", "talentSlots": "mask_none",
  "upgrade": "gear_expertise" }
```

Weapon:

```json
{ "id": "primary_weapon_acr", "name": "ACR", "slot": "primary_weapon",
  "tags": ["weapon", "weapon_acr", "weapon_type_assault_rifle"],
  "weapon": { "weapon_base_damage": 58896.5, "weapon_rpm": 650, "weapon_magazine_size": 30,
              "weapon_reload_time": 1.91, "weapon_optimal_range": 31, "weapon_long_range": 105,
              "weapon_max_range": 105, "weapon_base_headshot_damage": 0.55 },
  "modifiers": [],
  "attributeSlots": "assault_rifle", "modSlots": "rifle_mods", "talentSlots": "weapon_standard",
  "upgrade": "weapon_expertise" }
```

- **`slot`** replaces v1's `occupies`. Every v1 item occupied exactly one slot.
- **`weapon`** is a block of the weapon's base stats, keyed by stat id. It
  replaces the roughly ten context-gated `override` modifiers per weapon in v1
  (5,197 in total). The **active weapon** is a built-in engine concept, set by the
  `weapon_slot` assumption:
  - When a weapon is active, its base stats override those stats, and its own
    `modifiers` and `upgrade` apply. This replaces v1's `effectsRequireContext`
    and the matching `requiresContext` on every weapon modifier.
  - When a weapon is not active (holstered), only talents marked `whileHolstered`
    apply, and its tags, set membership and talent selections still count. This
    is the same as v1.
  - The planner reports the weapon's base stats in the calculation breakdown
    exactly as v1 reported its overrides: the same item, the same order, before
    the item's other modifiers. This keeps existing results identical.
- **Template references:** `attributeSlots`, `modSlots` and `talentSlots` name a
  template and default to none. `upgrade` names an upgrade template and also
  defaults to none.
- **`tags`** are free-form, but some are meaningful: `gear`, `armor`, `weapon`,
  `named`, `exotic`, `weapon_type_*` and `brand_*`. Slot `accepts`, talent
  copying and Prototype exclusions match on them.
- `artwork` moves to `presentation.json`.
- The v1 fields `tier`, `requirements`, `occupies` and `effectsRequireContext`
  are removed.

### mods, talents and sets

These are unchanged from v1 except for the [modifier](#3-modifiers) changes:

- `mods`: `id`, `name`, `description`, `modifiers`, `rollAttribute` (renamed from
  `rollAttributeId`).
- `talents`: `id`, `name`, `description`, `modifiers`, `modeledBySets`,
  `setPieceCredit`, `copiesTalent` (`from`, `to`, `sameTagPrefix`, `excludeTags`,
  `excludeTalents`), `allyEffects` (`id`, `stack`, `name`, `description`,
  `modifiers`). `icon` moves to presentation.
- Ally-effect modifiers must be `flat`, with no `when` and no `requires`; this is
  unchanged. Their expressions are now checked like every other expression.
- `coverage` (optional, R35): the producer's source audit of how much of the
  talent's mechanic the pack models. A pack with any entry uses the
  `talent-coverage` manifest capability.

  ```json
  "coverage": { "status": "partial", "omits": ["per-ally 45 s cooldown"],
                "evidence": "T7_EXOTICS_SOURCE_REVIEW.md, Tardigrade" }
  ```

  - `status` is `complete`, `partial`, `utility` (nothing to model for damage,
    armor or skill stats), `unmodeled` or `unknown`. It describes this pack's
    model, not the game.
  - `evidence` is required and nonempty: a review file and section, or
    "description only".
  - `omits` (nonempty phrases) is required for `partial`, `unmodeled` and
    `unknown`, and absent otherwise.
  - `settleBy` names the reading that would decide an `unknown`; it is required
    there and absent otherwise.

  Coverage is metadata: it never changes a calculation. Effect coverage reports
  it as a `source-audit` channel. An audit alone doesn't count as a modeled
  channel, and comparisons list the partial, unmodeled and unknown talents.
- `sets`: `id`, `name`, `description`, `items`, `bonuses` (`pieces`, `modifiers`).

### prototype, accountUpgrades, skills and specializations

These are unchanged from v1 apart from the renames listed here and the modifier
rules above.

- `prototype`: `slots`, `excludeTags`, `countStat`, `normalizeInput` (a numeric
  input id), `augments` (`id`, `name`, `description`, `stat`, `base`, `perLevel`,
  `levels`).
- `accountUpgrades`: `id`, `name`, `description`, `maxRank`, `effectCap`,
  `modifiersPerRank`.
- `skillSlots`: renamed from `activeSkillSlots`. Entries have `id`, `name` and
  `choices`.
- `skills`: renamed from `activeSkills`. Entries have `id`, `name`, `description`,
  `family`, `modifiers`, `upgrade`, `modSlots` and `previewOutputs`.
  - From 2026-12-30 a `modifiers` value may read the skill's own inputs beside the stats, as its `previewOutputs` do: `skill_upgrade_rank`
    (the Expertise grade, when the skill has an `upgrade`) and the `input` of each of its mod choices. A roll or grade the build doesn't
    set is 0. `when` can't read them, and nothing outside the skill can (`unknown-stat`).
  - `previewOutputs` entries have `id`, `name`, `description`, `format`,
    `formula`, `when`, `kind` and `headline`.
  - `kind` is one of `damage`, `rate`, `shield` or `regeneration`, or is omitted.
  - `headline` can be set only on a `rate` output, and at most once per skill.
  - Skill-mod choices have `id`, `name`, `description`, `input`, `min`, `max`,
    `step`, `format` and `statName`.
- `specializations`: `id`, `name`, `description`, `modifiers`, `budgets`, `nodes`.
  `icon` and `image` move to presentation.
  - `allyEffects` on a node is new on 2026-12-30 (the tactical links), optional: what the node gives the other members of a party. Its
    fields and rules are a talent's, and an `id` may not repeat a talent's or another node's. A pack with one uses the `party` capability.
  - A party member's build offers it when the node is active: allocated with every node it needs. As with every ally effect, the user
    ticks it while its condition holds, so state the condition in `description`. It never reaches the giver's own stats; use the node's
    `modifiers` or a rule for that.
- The v1 passive skill tree (`skills` in v1, which was empty) and `scenarios`
  (also empty) are **removed**. The name `skills` now refers to active skills.

### renamedIds

```json
"renamedIds": { "item": { "old_item_id": "new_item_id" }, "talent": { } }
```

This lets saved builds and share codes from older deliveries keep working. Keep
an entry for as long as old builds might still be loaded. An id may be renamed
only to an id that exists in the same collection.

## 5. simulation.json

```json
{ "triggers": [ … ], "skills": [ … ], "statusDamage": [ … ] }
```

- `triggers` are v1's `simTriggers`. Every field is kept. `kind` is restricted to
  `buff`, `stacks`, `status`, `magazine`, `distance`, `pellets`, `ready`,
  `lockout`, `cycle`, `target`, `count`, `bonus_armor` and `rounds`. Event names are restricted to the simulator's
  event list.
- A `ready` rule's key is on while the rule is off cooldown: from the fight's start until its event, then off for its `duration`, or until its `resetOn` or
  `consumeOn` event turns it back on. It suits a talent that is ready until something uses it (Unbreakable). A mark that an event puts on and another spends
  is a `buff` with `consumeOn`.
- `kind: "rounds"` is new on 2026-11-26 (ADR 0043: Ongoing Directive's Hollow-Point), on a true-only selector key no other kind of
  rule holds, with an event (`target_death` included) and no other field than `talent`, `key`, `on`, `whileKey`, `whileStatus`,
  `anyStatusExcept`, `every`, `chance` and `maxMagazines`. Each firing adds the full magazine of the weapon in hand, as its state resolves it then,
  to that weapon's rounds, a count apart from its magazine, uncapped unless `maxMagazines` (new on 2026-11-28, 1 to 100) caps them at that many of those
  magazines: a firing then tops them up to the cap, never past it, and takes none away. A round the firing shot fires doesn't count against
  the cap, as it's already gone: a kill by a round leaves the cap's worth after it. While the weapon in hand has rounds the key is on (a driven
  key, so modifiers' `requires` and other rules' `whileKey` read it): each shot from it fires one in place of a magazine round,
  spent after the shot's own events, so the shot firing the last is still one; an empty magazine fires its rounds before it reloads,
  and in a rotation neither swaps away nor reloads on its draw while it holds some. Reloads, swaps and refills leave the rounds. A weapon
  with no magazine refuses the fight.
- From 2026-12-11 (ADR 0069: St. Elmo's Engine's shock rounds):
  - **Several rounds keys** in a build: a weapon fires one kind at a time, the one granted first until it's spent, and only that kind's key
    is on. A grant adds to rounds of its kind left, or goes behind the kinds held.
  - **`count`** (2 or more) on a `rounds` rule: every so many of its events fire it, as on a buff.
  - **`whileOff`** (optional), on a `rounds` rule: a rounds key, its own or another's. While that key is on, the rule hears nothing and
    counts nothing (a shock round's hit adds no stack).
  - **`lessRounds`** (optional, whole, 0 to 100), on a `rounds` rule: a firing grants the full magazine less that many (29 of 30).
  - **`atReloadEnd`** (optional, `true`), on a `rounds` rule: a firing's rounds wait for the next completed reload, after its events, and
    go to the weapon in hand then. If the magazine is empty as the rule fires (the firing shot's round spent), they come at once. A firing
    with rounds in the magazine while some of its key wait is lost.
- From 2026-12-17 (ADR 0072: Reassigned), on a `rounds` rule, all optional:
  - **`grantRounds`** (whole, 1 to 100): a firing grants that many rounds in place of a magazine. It doesn't go with `lessRounds`,
    `maxMagazines` or `atReloadEnd`.
  - **`toSlot`** (a weapon slot), with `grantRounds`: the rounds go to that slot's weapon, whatever is in hand, and it fires them when
    drawn. A fight that never holds that weapon (no weapon rotation with it) never fires them, and the result says so.
  - **`oneOf`** (up to 10 keys): other rounds keys, each a true-only selector that only rounds rules may hold, none the rule's own or its
    `whileKey`. Each firing grants the rounds of one of the rule's key and these, picked at random, each equally likely, drawn on the
    fight's chance stream after the event's gates. Each is driven as a rounds key, in the order granted, and reads as the rule's own key
    does elsewhere: a `whileKey`, `whileOff` or blast `whileKeys` may name it, and no `requires`, selector default or other driven row may.
- `kind: "bonus_armor"` is new on 2026-11-17 (ADR 0021: Hackstep Protocol's damage bonus), on a numeric input with a min of 0, and
  no other field than `talent` and `key`. In a fight under enemy fire the key reads the player's bonus armor, from any source, as a
  percentage of max armor, floored to the input's step, at each refresh of the fight's state; past the input's max it reads the max.
  Without enemy fire there are no pools to read, so the key keeps the user's setting.
- `alsoResetOn` is new on 2026-11-04 (R55), optional, for `buff` and `stacks` rules with a `resetOn`: a second event that
  resets the rule the same way. `within` also works on `status` rules with an event: the status lands only on an enemy that close,
  and a fight with no distance takes the range as met, and says so. From 2026-11-19 driven fights also run `within` on `buff` and
  `stacks` rules with an event (Close & Personal's kill within 7 m), up to 50 m: each event gains the rule, by `on` or an `also`,
  only when the enemy it's about is that close by the fight's distance, and it still resets, consumes or cancels as usual. With no distance the range is taken as
  met, and the result says so.
- The event `armor_kit` is new on 2026-11-04 (ADR 0010, stage 3, R45). It fires when a kit's repair lands, so not on a use
  cancelled by going down. Gear and the weapon in hand gain on it, and what it clears clears on every talent, holstered
  weapons too. With no `armorKits` it never fires: a rule gaining only on it steps aside, so its talent
  reads the user's setting, and the result names the talents. A talent on gear doesn't refuse fights without kits.
- `cooldownFromEnd` (a boolean) is new on 2026-11-06, on a `buff` with `every` and `consumeOn`, and no duration, `resetOn`, `cancelOn` or `consumeOn: target_death` (R61). `every` then counts
  from the buff being spent, not from the gain, and the rule can't regain while the buff is up.
- A status fixes its tick amount and duration factor from the state before the shot that starts it, so it reads a bonus its own application spends, and a bonus that same bullet earned waits for the next status, unspent. A refresh
  extends it by that factor, and keeps its amount and cadence (R61). `armorBonus` is read at each tick, as ADR 0011 has it. `status_applied` doesn't fire for a status landing on the bullet that kills.
- The event `status_applied` fires when a status goes on a target that didn't have it. Refreshing a running status extends it and doesn't fire this (R59), so a shot that keeps a bleed up fires it once.
- `everyGroup` is new on 2026-11-07, on `buff`, `stacks` and `ready` rules with an `every` above 0. Rules naming the same group share their cooldown: one fires only if no rule in its group fired within the `every`, and when two answer one event, the first in the pack fires. A group has rules from two or more talents in the pack, all with the same `every`, and none with `cooldownFromEnd`. A fight holds only the build's rules, so it may hold one of a group, which keeps its own `every`.
- `whileStatAtLeast` is new on 2026-11-06, on `buff` and `ready` rules with an event and no other gate: `{ "stat": "skill_tier", "value": 6 }`. The rule fires only while that stat is at the value or above, resolved as the build stood before the event, so stacks count but the event's own don't, nor those of the bullet's other events. A rule on a swap reads the weapon it belongs to as held. A closed rule neither counts nor fires, and its `every` doesn't start. A rule with this on a selected talent is checked against a shield before the fight, as a set talent's is, unless the stat can't reach the value with every other rule in the fight at its height.
- `whileStatBelow` is new on 2026-12-06 (ADR 0058: Combat Medic), the complement of `whileStatAtLeast`, with its shape and on the same
  rules: the rule fires only while the stat is below the value, resolved the same way, before the event. A rule takes one stat gate.
- `area` is new on 2026-11-13 (ADR 0016), optional, on a `simulation.skills` rule with an `impact`. It names the output with a
  radius in metres, up to 50 (`radius_meters`, which already reads the skill's overcharged tier). Each impact then also lands, at
  full damage and on each enemy's own pools, on every living enemy in the group within that radius of the enemy being shot, on the
  line `enemySpacing` sets. The impact's burn or bleed goes on each of them for one application (`statusWindow`), as the player's
  status carrying the skill's `statusRate`, counted in burn and bleed DPS, and can set off a spread that takes skill statuses
  around each, nearest first, which leaves the enemy being shot alone. Its hits there are `SkillAreaHit` events in the trace. An
  area over 50 m refuses a fight it can reach someone in. The impact's damage there counts in skill DPS. A kill there is a kill elsewhere (ADR 0013). Hit and
  status events stay the enemy being shot's. Without a spacing, or with one enemy at a time, it reaches nobody else, and the result
  names the skill. A rate, a window or a shield takes no area. From 2026-11-13 (R107) an area may fall off: `areaFull` names
  the output with the radius in metres of full damage, and `areaEdge` (above 0 up to 1) is the share an enemy at the area's
  radius takes. Between the two the share falls in a straight line, an assumption, since the source gives the ends, not the curve.
  The two go together, and the status goes on whole. A full radius at or past the area's own leaves the whole area at full damage.
  From 2026-11-19 (ADR 0024) a rule with a status window (`statusRate`, `statusWindow`) may name an `area` without an impact: a
  cloud. With an impact the area stays the impact's, its status going on once per impact. In fights with talent triggers its burn, bleed or poison goes on every other living enemy within the radius of the enemy
  being shot while the use applies it, each tenth of a second at most, for one application from then, carrying the skill's
  `statusRate`. An enemy in reach keeps it to the window's end plus `statusWindow`, as the enemy being shot does. Its ticks there
  count in status DPS, it fires no events, and each enemy it newly lands on can set off a spread that takes skill statuses. The
  cloud follows the enemy being shot, and nobody walks out of it, since fights don't move enemies; the result says so. A rate
  alone still takes no area.
- `controlStatus` is new on 2026-11-13 (ADR 0017), optional, on a `simulation.skills` rule whose `status` is shocked,
  disoriented, ensnared, blinded or (from 2026-11-22, ADR 0035) disrupted, with a `window`. In fights with talent triggers, the status goes on the enemy being shot
  as the skill is used, for the `window` output's duration as it stands (it already reads status-duration bonuses), as the
  player's status: it fires `status_applied` there if newly on, reads as on for keys, `whileStatus` and counts, counts in
  target status uptime, and a shocked enemy's fire is stopped as a talent's shock stops it. A second use while it's on
  refreshes it. A use with no living enemy being shot puts it on nobody. With an `area` (which a control rule may name without
  an impact) it also goes on every living enemy within the radius, with no events. A trap's goes on once per use, and no
  immunity is modeled. Without the field a control skill's rule is a cooldown only, as before.
- `requires` is new on 2026-11-20 (ADR 0027), optional, on a `simulation.skills` rule without a `shield`: an object mapping a
  selector id to a value, as a modifier's `requires`. A fight reads it once, from its settings. When they don't hold every
  listed value, the skill steps aside as a `skillsAside` skill does: it's never used, a use condition on its slot is dropped,
  and the result notes it with the settings it needs; a fight's other setup (areas, control statuses) leaves it out too.
  `fight_context`, a key a trigger rule or a headshot cycle drives, and `in_cover`, which a cover cycle holds, can't gate a skill
  (`bad-sim-skill`): the gate is read once. Without the field a rule always fights, as before.
- `killChance`, `killProfiles` and `killDelay` are new on 2026-11-21 (ADR 0029), optional and together, on a `simulation.skills`
  rule with one `impact` a use (no `impacts`, `stock` or `targets`), so it rolls once per enemy per use. `killChance` names the output with a chance (0 to 1); `killProfiles` lists `enemy_target` profile values,
  each once; `killDelay` is 0 up to 10 s. After each landed impact's hit, a roll on its own seeded stream goes once to each living
  enemy the impact reached (the enemy being shot, then those in its area, nearest first) whose profile is listed and whose health
  is below full. One that passes dies `killDelay` later, unless it's dead or gone by then: its remaining armor and health count
  as the skill's damage, and the kill counts, but with no kill repair, no `kill` or `skill_kill` event, no talent gaining from
  its `target_death` (marks and stacks ending with their target still clear), and no pass-on. The trace
  has an `OutrightKill` event.
- `targetFactor` is new on 2026-12-23, optional, on a `simulation.skills` rule with an `impact` or a `rate`, never a shield's. It names the output with the
  factor the enemy hit puts on the skill's own hits, 0 or more, read with that enemy as `enemy_target` (each its own in a mixed fight). Fights multiply `impact`
  and `rate` by it, on the enemy being shot, in an area and on other targets, and not `statusRate`, a burn's or bleed's own damage. The output `impact` or
  `rate` names is unchanged, so the skill's shown damage is too. It's for enemies that take less of one kind of damage (half of explosive damage on Hunters).
  At 0 (from 2026-12-23; refused before) the hits still come when they would, deal nothing, and aren't heard as `skill_hit`; a repair they bring and a burn's or bleed's own
  damage (`statusRate`) still come. A status a `rate` only carries doesn't.
- `armorOnly`, `impactDelay`, `farImpactDelay`, `farFrom` and `cooldownAfter` are new on 2026-11-21 (ADR 0029), optional, on a
  `simulation.skills` rule. `armorOnly` (with an `impact`) stops each impact, on the enemy being shot, in an area or on other
  targets, at the enemy's armor: an enemy without armor takes nothing. `impactDelay` is the seconds (0 up to 10) from a use to
  all its effects; `farImpactDelay` and `farFrom` (above 0 up to 100 m) go together beside it, for a fight whose one enemy
  distance is beyond `farFrom` (with per-target distances, or none, the near delay holds, and the result says so). A delayed
  effect due after the fight's end lands nothing. `cooldownAfter` (0 up to 10 s, not with `cooldownFromEnd`) starts the cooldown
  that long after the use. The delays and `cooldownAfter` don't go on a shield, a stocked skill, or a cooldown from the use's end (which would
  start before the delayed effects land), but see `impactSpacing` below (ADR 0070) for an `impactDelay` a use's `endDelay` covers. Fights against a dummy count an armor-only hit whole, as they count all skill damage.
- `decoyHealth` is new on 2026-11-22 (ADR 0034), optional, on a `simulation.skills` rule with a `window` and a `cooldown` from its end
  (`cooldownFromEnd`), and no damage, status, repair, charges, shield, stock, delay, area, targets, kill or armor wait: the output with the skill's health. While its use runs and its health
  lasts, landing enemy hits land on it instead of the player, each spending the stat `decoy_damage_share` (read in the fight's state,
  the whole hit without it) of its raw damage; spent, the use ends and a cooldown from its end starts. Drawn hits count apart.
- `revive` is new on 2026-11-23 (ADR 0037), optional, on one `simulation.skills` rule with a `window` and a `cooldown` from its end
  (`cooldownFromEnd`), and no damage, status, repair, charges, shield, stock, delay, area, targets, kill, armor wait, decoy or zones, nor
  a `skill_out` buff of its own. The player going down under enemy fire while its use runs is revived once, which spends the use.
  `armor` names the output with the share of maximum armor restored (above 1 counts as 1), and `seconds` the output with the seconds
  from going down to the revive (above 0); both are read as the use deploys. `poolShare` (above 0 up to 1) is the downed pool's share of
  maximum health, `damageTaken` (above 0 up to 1) the share of damage a hit or status tick deals it, and `bleedSeconds` (above 0 up to
  600) how long it lasts untouched, at a steady rate. The pool spent first ends the fight. `immuneSeconds` (0 to 60) follow the revive
  with nothing hurting the player, and the use's cooldown starts `endAfter` (0 to 60) seconds after it. While down the player fires
  nothing and uses no skill (one due waits for the revive), a reload starts over at the revive, a swap not begun waits, and an armor kit
  under way stops unspent; buffs, statuses and other skills run on. Without enemy fire the skill steps aside. Fight results' `incoming`
  gains `revives` (mean per fight) only where a skill revives, and what each restored is in its armor and health repaired; `downedFraction` and `timeToDown` count fights a down, or dying while
  down, ended. A hive's charges (`chargeSkills`) don't reach it.
- `zones` is new on 2026-11-23 (ADR 0036), optional, on one `simulation.skills` rule with a `window` and a `cooldown`, and no damage,
  status, repair, charges, shield, stock, delay, area, targets, kill, armor wait or decoy, nor a `skill_out` buff of its own. A use marks the enemy being shot (nobody
  between enemies) for its window, replacing the last mark; the mark ends with that enemy. `count` and `health` name the outputs with
  the zones a use marks and each one's health; `factor` (optional) the output multiplying the zone multiplier; all three are read as
  the use deploys. `share` and `multiplier` name stats read at each shot: the share (above 1 counts as 1; a negative share or multiplier
  is refused) of the weapon's body hits on the
  marked enemy landing on a zone, and the multiplier such a hit takes. A zone hit deals the body hit's damage plus the weapon's body
  damage × (`multiplier` × `factor` − 1, at least 0), so it adds to critical damage inside the shot's
  multiplier, as a headshot's bonus does (a headshot-only amplifier outside it has no part unless the stat includes it). It spends the zones' health,
  one pool of `count` × `health`, by what it deals the enemy (after its armor and health factors, without what a redirect moves);
  the hit that spends the last is still whole. It stays a body hit for events, talents and counts. Its draw comes only for a body hit
  that may land on a zone, so other fights' rolls don't move. An Average fight takes the mean. `key` (optional) is a selector with
  only the value "true", not `in_cover`, that no headshot cycle and no trigger holds (but a buff on each enemy, from 2026-11-24) and no trigger's or skill's `requires` reads: in fights driving keys it reads "true" while the enemy being shot is
  marked, whatever health its zones have left, and otherwise as the user set it. Fight output gains `zoneHits`, the zone hits a
  fight, only where a skill marks zones. A hive's charges (`chargeSkills`) don't reach a use marking zones.
- `areaFromPlayer` is new on 2026-11-22 (ADR 0035), optional, on a `controlStatus` rule with an `area` and no impact, rate or
  status damage: the area is measured from the player. An enemy is reached when its own distance from the player (the fight's
  distance, or its own under target distances) is within the area; the enemy being shot is reached only so, and events
  (`status_applied`) stay its own. Without any distance the enemy being shot is taken to be beside the player and the others stand
  along the line from it, as for other areas. Other enemies are reached only where areas reach them (several enemies at once and a
  spacing, ADR 0013); one out of reach isn't brought in early. A use landing with no living enemy being shot (a kill's gap, a move)
  still reaches the living enemies within the area by their own distance, with no events; without a distance, nobody.
- `disrupted` is a fight status from 2026-11-22 (ADR 0035), for talents' rules as for control skills', and counts for "any". The
  stat `enemy_disrupt_stops_fire` (optional, 0 or 1, anything else refused) is read per firing enemy's profile: at 1, a disrupted
  enemy's fire is stopped as a shocked one's is, through the same credit, so an enemy both shocked and disrupted is blocked once
  (one attacker's share where a profile aggregates several). A pack without it stops none. Fight output's status uptime gains a
  `disrupted` entry. `enemy_blind_stops_fire`, `enemy_disorient_stops_fire` and `enemy_burn_stops_fire` are new on 2026-12-22 (ADR 0078),
  the same for `blinded`, `disoriented` and `burning`, whatever put them on: a talent, a grenade, a skill's control status or a skill's
  own burn. An enemy holding several is blocked once. Disrupt put on the player (`enemyStatuses`) counts as a status there and does nothing else: its blocking of
  the player's skills isn't played.
- The stat `enemy_hit_removed_share` is read by fights from 2026-11-22 (ADR 0034), optional: a share, 0 to 1, of the enemy's landing
  hits removed before they reach the player (the Trophy System's reflections), read in the fight's state, so a key gating a modifier
  on it removes hits only while it holds. Removed hits count apart from blocked shots (`RemovedHits`). It's held to 0 to 1 (a
  non-finite value is refused), and a fight that drives no keys reads it as 0; a pack without the stat removes none.
- `refillOnSwap` is new on 2026-11-22 (ADR 0033), optional, on a `skill_out` buff alone: while the buff is on, each weapon swap
  refills the weapon put away to a full magazine (never fewer rounds than it holds), with no reload event, after the swap's
  events (the Precision Smart Cover). Its key may be held by no other rule. Fights without a weapon rotation never swap.
  From 2026-11-25 (ADR 0040: On Point) it also goes on a `stacks` rule with an event and `weaponTags`, without `requires` or
  `assumeWithoutDistance`: each swap from a weapon carrying one of the tags refills it so, whatever the count, while the talent is active with that weapon in hand. The rule's gates (`whileKey`, statuses, chance) don't hold that refill.
- `spendsStacks` is new on 2026-11-25 (ADR 0040: On Point), optional, on a `buff` with an event and a duration: the key of its talent's `stacks` rule.
  The buff starts only with a live stack and from off (a further event while it's on changes nothing). While it's on the stacks stay as they are and gain none; they
  go as it ends, by its time or by a reset. The buff's key is its own, and it takes no `also`, `every`, `everyGroup`, `count`, `chance`, `whileKey`, `requires`, `within`, `refreshOn`,
  `cancelOn`, `consumeOn`, `cooldownFromEnd`, `activeAfter`, `shareCopies` or `target_death` reset. The stacks are one rule's, with no `duration`, `durationStat`, `refresh`, `decay`, `fromFirstGain`,
  `refreshOn`, `pool`, `bank`, `loss`, `gainWhileHolstered`, `purge`, `consumeOn`, `clearGrant`, `count`, `requires`, `within`, `shareCopies` or `target_death` reset, gained on none of the buff's events, and
  reset only by events that reset the buff too. One buff spends a key.
- `spendsFull` is new on 2026-12-08 (ADR 0062: Adaptive Instincts), optional, `true` on a buff with `spendsStacks`: the buff waits for the
  stacks' cap, read after all of each event's gains, so its `on` must be the stacks' own event (no `differentTypes` or `everyPerType`
  on them). From 2026-12-19 (ADR 0074) the stacks may gain on more events by `also`, uncounted (no `count`); the buff takes no `also`
  but hears those events too. It starts on whichever event fills them, or, if its own gates shut it out then, on the first of its events after.
  It starts from off for its fixed `duration`; the stacks then stay, gaining none, and go as it ends, as for any spending buff. It takes no
  `durationStat`, status duration, `grant`, `refill`, `limitStat` or `gainAtLockoutEnd`. The event that starts it isn't raised by it.
- `clearsOnConsume` is new on 2026-12-08 (ADR 0062: Binary Trigger), optional, on a `buff` with an event, `consumeOn` and a key of its own,
  not held per enemy (no `target_death`) and with no `spendsStacks`: the key of one `stacks` rule of its talent, with no `pool`, `bank` or `clearGrant`, that no rule spends or another
  clears. When its `consumeOn` event spends the buff while it's on, the stacks are emptied; a reset ending it leaves them. `clearPause`
  (seconds, 0 to 60, only with it): for that long after the spending the stacks gain nothing; the spending event's own gains are dropped
  even with a pause of 0. A shared rule (`shareCopies`) can't clear a copied rule's stacks. So
  Binary Trigger's empowered shot is a buff on `hit` with `whileKey` its pairs and `whileFull`, spent by the next `hit` (`consumeOn`), with
  `every` 2 and `cooldownFromEnd` for the 2 s in which hits don't arm it, and `clearsOnConsume` its pairs with `clearPause` 0.5.
- `startFull` and `consumeOne` are new on 2026-12-09 (ADR 0064: First Blood), optional, on a `stacks` rule held per player (no
  `target_death`). With `startFull` the fight starts with the stacks at their cap. Its rule owns the key, and has no `duration` or
  `durationStat`, `pool`, `bank`, `gainWhileHolstered`, `decay`, `maxMagazine`, `maxWith`, `loss` or `firingEvery`. With
  `consumeOne`, its `consumeOn` event spends one stack, the soonest to expire, not all; a reset still clears them all. It needs
  `consumeOn`, and takes no `clearGrant`, `count` or `also`. A buff's `spendsStacks` can name neither (stacks it spends have no
  `consumeOn`, and don't start full). So First Blood's armed shot is
  stacks of 1 (the Perfect's 2) gaining 1 (2) on `reload_empty_end`, with `startFull`, `forceHeadshot`, `consumeOn` `shot` with
  `consumeOne`, `resetOn` `swap`, and `requires` on its setting.
- `scaleStat` is new on 2026-11-25 (ADR 0041: True Patriot), optional, on a `cycle` rule: a stat whose value as the fight starts multiplies the phases'
  boundaries, so phases until 1, 2 and 3 change every 2 s at 2 (Waving the Flag's 1 s at 1). It must be above 0, and the cycle no longer than 600 s.
- `whileValue` is new on 2026-11-25 (ADR 0041), optional, on a `buff`, `ready` or `stacks` rule with an event and no `whileFull` or `gainWhileHolstered`: its `whileKey` is then one
  `cycle` rule's key, of the same talent, and the rule gains only while the cycle shows this value (one of its phases') at the event; it takes no `whileArmorBelow`. Where no cycle drives the key, the gate is shut.
  A skill can't be held (`skillUse` `key`) on a cycle's key, which is never off (from 2026-11-26).
- `noRenew` is new on 2026-11-25 (ADR 0041), optional, on a `buff` with an event (not `skill_out` or `skill_charge`) and a duration, and no `refreshOn`, `cooldownFromEnd` or `gainAtLockoutEnd`: a gain while it's on changes nothing
  (no new time, no grant, and with a `count` no counted event), so it runs from the gain that turned it on. From 2026-12-23 a `status` rule with `applyOnHit` takes it too (below). Held on each enemy (a `target_death` reset), it's each enemy's own.
- `cutOn` and `cutGap` are new on 2026-12-22 (ADR 0077: Over the top), optional, on a `buff` with an event (not `skill_out` or `skill_charge`), a `duration` and an `every` longer than it.
  - `cutOn` is a simulator event, the rule's own `on` allowed. While the buff is off and cooling down, it ends the cooldown and starts nothing; while the buff is on, or with no cooldown running,
    it does nothing itself, and starts the buff if it's one of the rule's gains. With `anyEnemy`, an event that field widens (such as `grenade_hit`) is heard on any enemy; any other, on the enemy being shot alone.
  - `cutGap` is seconds, 0 (the default) up to 600: for that long after a cut nothing starts the buff, so one burst's hits on several enemies are one.
  - A rule's `weaponTags` turn a cut away as they do a gain. A cut passes no other gate, so the rule takes none: no `within`, `beyond`, `whileKey` or other `while…` field, `chance`, `count`, `activeAfter`, `everyGroup`, `everyStat`, `everyPerType`,
    `differentTypes`, `cooldownFromEnd`, `shareCopies`, `forSkillUsed`, `spendsStacks`, or event that resets, consumes, cancels or refreshes it.
- `limitStat` is new on 2026-11-26 (ADR 0042), optional, a declared stat, on a `buff` held on each enemy (a `target_death` reset or consume): at most the stat's value (read as the fight
  starts, rounded half away from zero, 1 to 1000; a fight without the build's stats has no limit) of enemies hold it at once. A gain on an enemy not holding it, when that many do, takes it off the one that gained
  it first; a renewal (a gain while the enemy's own is on) keeps its place, and a gain after it ran out, was consumed or was taken off is a new one. Only a gain counts: another event
  on an enemy without it takes nobody's off. An enemy that died or whose buff ran out holds no place (Hostile Negotiations'
  marks, R181).
- `limitBlocks` is new on 2026-12-04 (ADR 0052: Camaraderie's marks), optional, `true` on a rule with `limitStat`: when that many
  enemies hold the buff, a gain on an enemy not holding it is refused (it gains nothing, and its own gates and draws aren't reached),
  and those holding it keep it. A renewal on an enemy holding it still counts; a place freed by a death or a run-out buff takes the
  next gain.
- `anyKey` is new on 2026-12-07 (ADR 0061 stage 3b: Ostracize's mark), optional, on a gear talent's `buff` with `limitStat` (a weapon
  talent's per-weapon copies would share it): a true-only selector
  that's on in the player's state while any enemy holds the buff, whichever enemy is being shot, so all the player's damage reads it,
  ticks and blasts landing on other enemies too. No other rule's key, `whileKey` or `requires`, no blast's `whileKeys`, no zone mark,
  `takenFactors` row or status `takenFactor` may name it, nor any key another row drives (a pool's, a cover count's, a timer's and so on),
  and one rule has it. Fights drive it (the user's setting doesn't stand there)
  and measure its time on; other fights, and static and preview results, read it as set.
- `endsWithGate` is new on 2026-12-07 (ADR 0061 stage 3b), optional, `true` on a `buff` with `limitStat` whose `whileKey` is a
  count's condition (below): when the fight's group changes and the count no longer holds, the buff ends at once on every enemy
  holding it (Ostracize's mark with one enemy left), where the source checks each second.
- From 2026-12-07 (ADR 0061 stage 3b), a `buff`, `ready` or `stacks` rule with an event may have as its `whileKey` a `count` rule's
  condition that follows the group: `atLeast` on a true-only selector, with no `on`, `within` or `status`, one of the count's rules
  the gated rule's own talent's (so it runs wherever the rule does); without `whileFull`,
  `whileArmorBelow` or `gainWhileHolstered`. The rule gains only while that many enemies or more are alive in the group, read at the
  event before it changes anything. A fight with one enemy at a time counts that one enemy (1), for the gate and for the count's key,
  so such a rule never gains there with `atLeast` 2, and the result says so ("With one enemy at a time these count that one enemy");
  the dummy is one enemy too.
- A stat a fight's rule grants an armor repair from (`armor_repair` or `missing_armor_repair` with `grantAmountStat`), and the stats that read it, no longer refuse a fight under enemy fire
  (`incoming-repair-unsupported`) from 2026-11-25 (ADR 0041), where the rule's gate can open (its cycle runs, or another rule of the fight drives its key): the rule repairs.
- From 2026-11-25 (ADR 0041: True Patriot's Blue), in a fight with several enemies at once, an enemy's fire reads the keys of rules held on each enemy (a `target_death` reset or consume) as
  they stand on that enemy, where it was the enemy being shot's: an enemy nothing has marked holds none. Keys a rule holds for the player are the same for all, a talent on both rotated weapons
  reads its copy in hand's, and a pulse the user holds on (ADR 0036) is on for every enemy. A zone mark stays the enemy being shot's. One target with several attackers is one stream, read as the target's.
  From 2026-12-07 (ADR 0061 stage 3b: Ostracize's x7), an enemy's fire also reads the factor keys it holds (`takenFactors` and status
  `takenFactor` keys), which the player's state keeps off: the enemy being shot's own fire, and with one enemy at a time the target's,
  so a pack modifier on `enemy_damage_taken_factor` with such a key applies to that enemy's fire alone.
- On a blast (`simulation.blasts`), from 2026-11-25 (ADR 0041: Full Flag), optional: `whileKeys`, distinct keys of buff, ready or stacks rules that must all be on for the event's
  enemy as the event comes, read before the event's own rules (a kill's own gains or spends don't count; the killing bullet's do), and for a talent on both rotated weapons as its copy in hand's;
  where a fight doesn't drive one of them, it never goes off. `amountFromVictim` (in place of `amount`, on a kill): each enemy reached takes the dead enemy's maximum health and armor, the armor
  times `victimArmorShare` (a stat from 0 to 1, read for the dead enemy's own target profile as the fight starts, which refuses a value outside it; all of it without one). Such a blast needs
  `whileKeys`, each held on each enemy (every rule on it cleared at `target_death`), so a fresh enemy can't set one off. An enemy the blast kills sets off its own blast the same way.
  `receiverFactor` (a stat, on a blast that deals damage): it multiplies the damage on each enemy reached, read as the blast lands in that enemy's state: the keys held on it (its Red), its
  target profile, and its distance's rules, as its own fire reads them; statuses and a zone mark stay the event enemy's. A value below 0 refuses the fight.
- On a blast, from 2026-12-08 (ADR 0062: Binary Trigger's explosion), optional: `onTarget`, `true` on a blast with an `amount` (and, from
  2026-12-23, a `receiverFactor` if it has one, which its own enemy's share takes too), on a weapon's hit event (not a kill or a skill's): its amount, read in the state after the event's own rules (so a key its
  `whileKeys` read on, spent by the event, no longer counts), lands on the event's own enemy too, if alive, the dummy included, and with one enemy at a time
  or no spacing, where it reaches nobody else. Its status and mark still go only to the others. An enemy it kills dies as to a status: the
  kill is settled after the event's other rules, so it's no weapon `kill` (gear talents hear it, as any status kill), and the shot that set
  it off isn't the killing shot. Its damage is talent damage.
- On a blast, from 2026-12-17 (ADR 0072: Reassigned's explosive rounds): `whileKeys` may also name rounds keys (a rounds rule's `key` or
  `oneOf`), on while the weapon in hand fires those rounds. With `onTarget`, `within` may be 0: the blast lands on the event's own enemy
  only, with reach or without, takes no `status` or `mark` (they go only to others), and isn't named among effects that find nobody.
- `refillAtEnd` is new on 2026-11-25 (ADR 0040: On Point), optional, on a `buff` with an event and a duration, without `cancelOn`, a lockout or `target_death`: as its time runs out, not as a
  reset ends it, the weapon in hand is refilled (whichever weapon's talent the rule is), once nothing else is due by then: an event at that very moment, a shot or a swap among them, comes first. A reload
  already running runs on, and it's no reload event.
- The trigger event `skill_out` is new on 2026-11-22 (ADR 0032). An active skill whose `simulation.skills` rule has a `window` (not a
  charging, control or shield rule) may own one `buff` rule gaining on `skill_out` alone, with no `duration` or `durationStat`: the
  fight fires it as the skill deploys and holds its key until the use's window ends, or later when a charge lengthens the use
  (ADR 0031). Its key gates the pack's modifiers as any talent's does, so a skill out can lower enemy hits through
  `enemy_damage_taken_factor`, or give bonus armor through the state (ADR 0020: a rise is granted, damage spends it, a fall takes
  what's left). A rule held by such a buff needs only its `window` and `cooldown`; it can't be a repair rule (whose use can end
  before its window) or have an `impactDelay` or `farImpactDelay`. The buff takes no gate, count, chance, spacing, consume, reset,
  cancel or refresh. A new use replaces the last one's hold. No other rule gains on or names `skill_out`.
  Without talent triggers the skill steps aside, with a note.
- `holsteredEvery` and `holsteredLag` are new on 2026-11-21 (ADR 0031 stage 2c), optional numbers on a rule with `chargeSkills`:
  the hive's pulses while holstered (whenever it isn't out, from its use until its cooldown starts), every `holsteredEvery` seconds
  (0.05 up to 10) from the fight's start, in fights driving talent triggers. The rule needs `cooldownFromEnd` and no `stock`, so
  it has a holstered time to tell; each pulse reads the hive as the fight's state then gives it. Each pulse sends a charge, spending none, to every running use that may take one; it
  lands `holsteredLag` seconds later (0 up to 10; the distance read as seconds) as a deployed charge does, and that use takes the
  next only `holsteredLag` after the landing. The wait is the target's, shared with the deployed hive's charges.
- `chargeSkills` and `refresh` are new on 2026-11-21 (ADR 0031 stage 2b), optional, on a charging rule (`chargeFor`) for a hive
  charging the build's other skills (the Artificer). With `chargeSkills` true, each check sends a charge to each other slot's use
  whose window runs (not a control skill's status window, a shield or another hive), landing `repairLag` later; the same use takes
  the next only `chargeFor` seconds after that landing. A charge landing on a use still running fires `skill_charge` for the hive's
  own buff rule (its key restarting its duration, as any buff's does, and not held to `chargeFor`), and adds `refresh` (an output's
  seconds) to the use: its window and its status run longer, up to the fight's end, and a cooldown from its end starts later. A chem
  launcher's use takes the buff but no refresh. With no other skill in the fight whose uses it could reach, the hive steps aside,
  with a note. `chargeSkills` needs `chargeFor`; `refresh` needs `chargeSkills`.
- `chargeFor` is new on 2026-11-21 (ADR 0031), optional, on a `simulation.skills` rule for a buff hive. It names the output with the
  seconds each charge's buff lasts. The rule's charges are timed as a repair rule's (`repairEvery`, `repairLag`, `repairCount`,
  `window`, `cooldown`, `endDelay`), with no armor test and no `useArmorBelow` needed: each check, with the last charge's buff over,
  launches a charge, landing `repairLag` later as the event `skill_charge`, and the next waits until `chargeFor` after that landing.
  A rule takes `repair` or `chargeFor`, not both, and a charging one no `repairBelow` or `repairCloud`. Only the skill's own trigger
  rules hear `skill_charge`: an active skill whose rule has `chargeFor` may own a trigger rule, a `buff` gaining on `skill_charge`
  alone, and no other rule names it, as a gain or an end, reset or consume. Its key then gates the pack's modifiers (on the skill,
  say) as any talent's does. The buff rule's `duration` must equal `chargeFor`, or the fight is refused (a `durationStat` is the
  pack's to match). A charging rule takes no `useArmorBelow`, and no charge goes out to a downed player. Without talent triggers the
  skill steps aside, with a note; without skills its rule takes no part, so its key reads the user's setting.
- `repair`, `repairEvery`, `repairLag`, `repairBelow`, `repairCount` and `repairCloud` are new on 2026-11-21 (ADR 0030), optional,
  on a `simulation.skills` rule for a skill that repairs the player and deals nothing (no impact, rate, status, area, targets, kill
  or shield). Such a rule needs `useArmorBelow`, a `window` and a `cooldown`. `repair` names the output with the armor a repair
  restores, capped, or with `repairCloud` the armor a second. From the use, every `repairEvery` seconds (above 0, up to 10: the
  source's own ticks) through the window, the skill checks the player's armor: below `repairBelow` of the maximum (0, the default,
  for below full), with its last repair landed and its cloud over, and the player not downed, it repairs, landing `repairLag`
  seconds later (0 up to 10). With `repairCloud`, naming the output with a cloud's seconds, each repair is a cloud restoring half the
  armor a second every 0.5 s from 0.5 s after it lands, whatever the armor. `repairCount` names the output with the repairs a use
  holds (a whole number of at least 1, not with `stock`); each repair spends one, and with all spent the use ends, `endDelay` after
  the last has landed (or its cloud ended), even past the window, so a cooldown from the end starts then. Without a count a use runs
  its window. A cloud's output under 0.5 s is refused, as it would restore nothing. A repair rule takes no `impactDelay`,
  `farImpactDelay` or `cooldownAfter`. Each repair is a `SkillRepair` event with the skill's slot.
- `repairDelay` and `useArmorBelow` are new on 2026-11-21 (ADR 0030), optional, on a `simulation.skills` rule. `repairDelay`, on a
  rule with an `impactRepair`, is the seconds (above 0, up to 10) from each impact to its repair: the repair lands then, whatever
  became of the enemy, and one due at or after the fight's end lands nothing. `useArmorBelow`, not on a shield, is a share of the
  player's maximum armor (above 0, up to 1; 1 for below full): a ready skill waits until the player's armor is below it, and is
  used when a hit takes it there, the armor read as regeneration leaves it. A build without armor never is. The result notes the
  wait, and a skill it kept from ever being used. Without enemy fire the armor never falls, so the skill steps aside, with a note
  giving the share, and a use condition on its slot is dropped.
- `impactRepair` and `endDelay` are new on 2026-11-20 (ADR 0028), optional, on a `simulation.skills` rule. `impactRepair`, on a
  rule with an `impact` (and an `impactInterval` with `impacts`, since impacts landing together would repair once), names the output with the armor each landed impact repairs on the player in a fight with enemy fire,
  capped at the maximum, whether or not it's needed, and never on a downed player; without enemy fire it has nothing to
  restore, and the result says so. `endDelay`, on a rule with `cooldownFromEnd`, is the seconds (above 0, up to 60) from a use's
  last impact to its end, so the cooldown starts that much later.
- `targets` is new on 2026-11-20 (ADR 0027), optional, on a `simulation.skills` rule with an `impact` and no `impacts`, `area`,
  `status` or `rate`. It names the output with the most distinct enemies a use strikes, a whole number of at least 1. As the
  use lands, the impact goes on the enemy being shot, then on the nearest other living enemies along the line, up to that count,
  each its full impact on its own pools, with no hit or status event; a kill there is a kill elsewhere. Other enemies are reached
  only with several enemies at once and an enemy spacing (ADR 0013); otherwise it strikes the enemy being shot alone, and the
  result's note on effects that find nobody names it. Without the field an impact lands on the enemy being shot.
- `impactInterval` is new on 2026-11-06, on a `simulation.skills` rule with `impacts`. It names the output with the seconds between a use's impacts, which must be above zero. Each then lands on its own, with `impact` alone, on the enemy there at that moment, as its own `skill_hit`, and one due with no enemy there is lost. Those due after the fight ends don't land. A use with a cooldown from its end isn't over until its last impact. Without it a use's impacts land together, as their total, as it deploys.
- `impactSpacing` and `impactsWithin` are new on 2026-12-13 (ADR 0070), optional, on a `simulation.skills` rule with an `impact`.
  `impactSpacing` (with `impacts`, an `impactInterval` and an `area`; not with a status, rate, `targets`, kill, `stock` or
  `impactsWithin`) names the output with the metres between a use's impacts along the `enemySpacing` line: a Bombardier Drone's bombs.
  The run is centred on the enemy being shot as its first impact lands, its middle impact (the earlier of two) on that enemy's place
  and the others set apart in turn toward the enemies further along. It stays there if that enemy dies: an impact held for the next
  arrival lands where it was dropped. Each impact reaches the enemy being shot, and with a spacing and several enemies at once every
  other living enemy within the area, by their distance from where it lands, at the area's share (its falloff, if any), and nothing
  beyond the radius. Hit and status events stay the enemy being shot's, as for any area; one an impact misses takes none from it.
  Without a spacing the enemy being shot still takes its share by the impact's distance. `impactsWithin` (with impacts landing
  together, no `impactInterval`; not with a status, rate, `targets`, kill or `stock`) names the output with a radius in metres: a
  Shrapnel Trap's stuck mines. As a use's impacts land on the enemy being shot, they land whole on every other living enemy within
  that radius of it too, nearest first, with no events (kills there are kills elsewhere), each then with its own `area` around it,
  which can reach the enemy being shot. Without a spacing, or with one enemy at a time, it reaches nobody else, and the result
  names the skill. A radius over 50 m refuses a fight it can reach someone in. From the same date an `impactDelay` may go with a
  cooldown from the use's end on a rule with an impact and no `window`, `cooldownAfter` or `farImpactDelay`, when its `endDelay` is no
  shorter: the use then ends after its last delayed impact lands (a Bombardier Drone dies after its last bomb).
- `lasts` is new on 2026-12-13 (ADR 0070, call 6), optional, on a `simulation.skills` rule with an `impact` and `cooldownFromEnd`, and
  no `window`, `rate` or `shield`. It names the output with the seconds a use stays out after it: a trap's duration. The use ends
  `endDelay` after the later of that and its last impact, so its cooldown starts then, and the skill counts as out until then. It may
  go beside an `impactDelay` as above. Without it a use with no window ends `endDelay` after its last impact.
- `capacity` and `fullEnd` are new on 2026-12-14 (ADR 0070, the owner's call on R252), optional and together, on a rule with
  `impactsWithin` and `lasts`. `capacity` names the output with a use's capacity: a Shrapnel Trap's mines. When a use's impacts land,
  counted on each enemy they land on (the enemy being shot and each other in reach, every one taking them all), and reach it, the use
  ends `fullEnd` seconds after it (above 0, no sooner than its `impactDelay`, up to 10), if that's sooner than its end by `lasts`. Its
  cooldown then starts, and its agents end; impacts held to the next enemy's arrival end it no sooner than they land. Who is in reach
  is read as the impacts land.
- `statusRate`, `statusWindow` and `statusArmorBonus` are new on 2026-11-06, on a `simulation.skills` rule with a burn or bleed. `statusRate` names the output with the status's own damage per second, and is the only way a rule says it has that damage: since R68's rows, a `rate`'s name no longer does. `statusWindow` names the output with how long the status lasts after its last application; the two go together. `statusArmorBonus` is `rateArmorBonus` for the status's damage. With neither `rate` nor `window` the status goes on once, as the use deploys, and the rule needs only a `cooldown`. With a `window` it applies through that window, so it runs from the first application to the end of the window plus `statusWindow`, and `rateRead` stays on `rate` only. With spaced impacts and no `window`, each one puts it on the enemy it lands on, for one `statusWindow` from there (since 2026-12-31): an enemy that arrives between two has none until the next lands, and it lapses between impacts further apart than it lasts, the next one being a new application. There's one per enemy: it keeps the amount it first went on with, two uses don't add, and while a talent's runs it deals nothing and waits for that to end, which counts as a new application. After a use stops applying, it runs on only on an enemy it landed on. Its ticks are no `skill_hit`, as a talent's aren't.
- `stock` and `stockInterval` are new on 2026-11-06, on a `simulation.skills` rule with a `cooldown` that doesn't run from a use's end. `stock` names the output counting the charges a full skill holds, a whole number, and `stockInterval` is the least seconds between uses. The skill starts full, and one charge comes back each cooldown while any are missing. A skill keeps the stock it first deployed with for the whole fight.
- A skill rule's `status`, when it's `burning` or `bleeding` on a rule with a `rate`, is on each enemy it lands on from the first batch there to the end of the use's window, even if the player moves off (R61). It's the same status a talent applies: it fires `status_applied` going on, it reads
  as on for keys, `whileStatus` and counts, and a talent's status on that enemy is no new application. It starts no ticks and it isn't in target status uptime. A rate only carries the status, as Stinger Hive's stings do, and a talent's ticks run beside it. A status's own damage is its `statusRate`, above. Control skills deal no batches, so theirs aren't tracked.
- The event `target_changed` is new on 2026-11-04 (ADR 0011). It fires when the player moves off a
  living enemy, with `focusSeconds`, while still on that enemy. Gear and the weapon in hand gain on it, and
  what it clears clears on every talent, holstered weapons too. A rule may reset or consume on it in
  any fight, and it just never fires; gaining on it needs `focusSeconds`.
- `count` is new on 2026-11-04 (ADR 0008, R46). It writes how many enemies are alive in the group
  to its key, and takes only `talent`, `key`, `on`, `within`, `status`, and `max` or `atLeast`:
  - On a numeric input (min 0, whole steps, holding `max`) it writes the count, up to `max`. On a
    true-only selector it needs `atLeast`, and is true at that many or more.
  - `within` limits it to enemies that close, in metres, so the fight needs a distance.
  - With `on` it reads on that event and holds that until the event comes round, starting from none
    (`reload_end` for a magazine, `second` for a one-second check). Any event but `target_death`, and the
    fight must have it. A reading on a killing blow sees the group after the kill. Without `on` it
    follows the group. Under rotation only the weapon in hand's talent reads, and a talent on both
    weapons shares one reading.
  - `status` counts only enemies with that status (2026-11-04, ADR 0011), and needs `on`. An enemy you've
    left counts, and without `focusSeconds` the only one that can have it is the enemy shot.
  - Its key has no other rule, except the same rule for another talent that can't be worn with it (a fight
    with `enemiesAtOnce` refuses a build with both), or a `status` rule on that key
    reading the same status, from a talent with this count. With `enemiesAtOnce` the count takes over from that rule, and other
    fights keep it.
  - It only runs with `enemiesAtOnce`. In any other fight the key stays the user's assumption, so
    a rule changes no results there, except a count a rule's `whileKey` names (2026-12-07, ADR 0061), which counts the one enemy.
- Six trigger fields are new in v2 (2026-10-30), all optional; the writer omits
  them when unset:
  - `cancelOn` (an event) and `cancelFor` (seconds, default 0), on `buff` rules
    only. When `cancelOn` fires while the buff is active, it ends and can't be
    gained again for `cancelFor` seconds; `cancelFor` needs `cancelOn`. From
    2026-11-01 a `swap`, `swapped` or `swap_after_kill` used only as `cancelOn`,
    `resetOn` or `consumeOn` never fires in a single-weapon simulation, instead of
    refusing it (for example Frenzy's removal on weapon switch); a rule that gains
    on one still needs weapon rotation.
  - `bank` (a numeric-input key), on `stacks` rules with a `pool` only. When the
    pool reaches `poolMax`, the rule's live stacks are written to `bank`,
    replacing its previous value, and the pool clears. The input must be whole
    numbers from 0 and hold the rule's `max`. Formulas read it like any other input.
  - `clearGrant`, `clearAmount` and `clearDuration`, on `stacks` rules with
    `resetOn` or `consumeOn` only; a rule with `count` needs `consumeOn`, since its
    reset only restarts the count. When that event clears live stacks, the rule
    grants `clearAmount` (above 0, up to 1) per stack removed: `temporary_armor`
    is that share of max armor as bonus armor for `clearDuration` seconds (above
    0, up to 600); `shield_repair` is that share of the shield's health and takes
    no duration.
- `weaponTags` (a list of item tags) is new on 2026-11-01, optional, on `buff`,
  `stacks`, `ready` and `lockout` rules. The rule then reacts to a weapon event
  (`shot`, `hit`, `crit`, `headshot`, `body_hit`, `torso_hit`, `arm_hit`, `leg_hit`, `unarmored_hit`, `kill`,
  `crit_kill`, `headshot_kill`, `reload`, `swap`, `swapped`, `swap_after_kill`,
  `status_applied`) only when the weapon producing it carries one of the tags; that
  covers gains, `also`, `resetOn`, `consumeOn` and `cancelOn`. A weapon event with no
  weapon behind it (a skill or status kill, a status applied on a second) doesn't
  reach the rule. Other events (`second`, `damaged`, `armor_break`, `depletion_repair`,
  `shield_break`, `shield_hit`, `skill_repair`, `talent_repair`, `pickup`, `skill_hit`) are unaffected. Tags must be distinct and
  carried by some item in a weapon slot, for example `weapon_type_pistol` (R36:
  Resolved, Quick Draw, Concussion's marksman-rifle duration).
- `forceHeadshot` (boolean) is new on 2026-11-01, optional, on `ready` rules whose
  `on` is `hit` or `shot` only. While the rule is ready for the weapon in hand (its
  talent reacts and any `weaponTags` match), that weapon's next landed hit is a
  headshot: the first landed pellet uses headshot or critical headshot damage and
  fires `headshot` (and `headshot_kill` if it kills). The same shot's `hit` or `shot`
  event then spends the rule; with `shot`, a full miss spends it too. A natural
  headshot that is a hit spends it as well (R36: Resolved).
- `grant`, `grantAmount` and `grantDuration` are new on 2026-11-01, optional, on
  `buff` and `ready` rules only. Each time the rule fires (not while a ready rule is
  on cooldown, nor when `every`, a count or a lockout holds it back) it grants, in
  `clearGrant`'s vocabulary, `temporary_armor` (`grantAmount` above 0 up to 1 of max
  armor for `grantDuration` seconds, above 0 up to 600) or `shield_repair` (that share
  of the shield's health, no duration). R36: Ablative Nano-Plating's self part.
- Two more `grant` kinds and `grantInstances` are new on 2026-11-02 (R41), optional:
  - `armor_repair`: `grantAmount` of max armor, capped at full armor (no bonus armor).
    Without `grantDuration` it lands at once (Doctor Home's kit). With one (up to 600 s)
    it is spread evenly over that time and needs `grantInstances: "independent"`: each
    firing starts its own repair beside any running one (Preservation). The repair is
    continuous; the source's 0.2 s ticks aren't modeled, so there is no period field.
  - `missing_armor_repair`: `grantAmount` of the armor missing when the rule fires, at
    once, with no duration (Clutch's 2.5%).
  - Both repair the player in fights with incoming fire, and nothing when the player is
    down. `grantInstances` takes no other value and goes only with a timed
    `armor_repair`.
- Two more `grant` kinds are new on 2026-11-08 (P13), optional, for skill cooldowns. Both are
  instant (no `grantDuration` or `grantInstances`) and act on every skill cooldown running
  at the event, the shield's included:
  - `skill_cooldown`: `grantAmount` (above 0, up to 1) of each skill's own cooldown comes off
    what's left of it; 1 is a reset (Skilled; Calculated's 10%).
  - `skill_cooldown_seconds`: `grantAmount` seconds (above 0, up to 600) come off (Tag Team's 6 s).
  - A cooldown never ends before the event. A share is of the cooldown alone, not
    the use. A stocked skill's next charge comes back sooner, and only that one. A skill not yet
    used, one ready now, one whose cooldown hasn't started (one still out, with `cooldownFromEnd`, or in its
    `cooldownAfter`; from 2026-12-23), one used at this very moment and a shield that broke at it are untouched,
    so a rule on a skill's own impact or a shield's break can't redeploy or raise it at once.
- `grantHoldDelay` is new on 2026-11-08 (P13: Skilled's banked reset), optional, on a `skill_cooldown`
  or `skill_cooldown_seconds` grant: seconds above 0, up to 60. When the rule fires with no skill
  cooldown running, the shield's included, the grant isn't applied but held, and it lands this many
  seconds after a skill cooldown next starts: a turret's or hive's as its use ends, any skill's as it's
  used, or the shield's as it breaks. With a cooldown running it applies at once, as without the field.
  Each distinct grant is held once; firing again while the same grant is held adds nothing. A cooldown that starts at
  the very moment of the event isn't running yet, so a use whose own impact kills holds the reset and
  takes it that delay later. If a hive's refresh keeps the skill out longer, the landing moves with that skill's
  cooldown. Without the field, 0, nothing is held.
- `grantSkill` is new on 2026-12-04 (ADR 0053: In Plain Sight's Decoy reset), optional, on a `skill_cooldown` or
  `skill_cooldown_seconds` grant: a skill a simulation skill rule makes, not a shield, and without `grantHoldDelay` one
  whose cooldown runs from its use's end and has no stock (a cooldown starting at a use isn't cut at that moment). The
  grant reaches that skill's cooldown only. With it running it applies at once; otherwise (the skill out, or ready) it's
  held, and lands `grantHoldDelay` (0: at once) after that skill's cooldown next starts, as it's known then (the Decoy's
  at its use's end, sooner if it's spent, later if its use is lengthened). Firing again while it's held adds nothing.
  Under a weapon rotation a held grant is dropped at the swap that puts away the weapon whose talent made it; a second
  copy of the talent on the drawn weapon is its own, so only a rotation sharing the copies keeps it. A skill not in the
  fight takes nothing.
- `also` goes on a counted `status` rule from 2026-11-08 (R85: Ignited), optional: each listed event adds one
  to the rule's one count, beside its `on`, so weapon and skill kills count toward the same fourth. Each entry
  names another distinct simulator event, not `second`, `target_death` or `status_applied` (a rule would count
  its own burns), with no `count`, and `gain` left out or 1. The rule needs a `count` on an event other than
  `second`, and no `applyOnHit`: the status still arms the next hit. A gear talent's count can't name both
  `kill` and `skill_kill`, since a skill's kill is already a kill to gear talents; a fight refuses it.
- Two trigger fields are new on 2026-11-08 (P13: Efficient, R82), optional:
  - `activeAfter`, seconds above 0 up to 600, on a `buff` or `ready` rule with an event: the rule takes
    no part until that many seconds into the fight, so an event before then neither counts nor fires,
    and draws no `chance` (Efficient's 10 s activation delay: a kit used before then gets no chance).
  - `grantAmountStat`, a declared stat, in place of `grantAmount` on any grant but `armor_kit_refund`:
    the amount is the stat's value at the fight's start, within the grant's own limits, or the fight is
    refused. With a stat formula such as `0.3 * (1 + kit_bonus)` this scales a specialization kit's grant
    (Gunner's bonus armor) by Efficient's factor. Kit buff durations already take `durationStat`, and
    their modifiers take formula values, so the same stat scales those.
- The `grant` kind `armor_kit_refund` is new on 2026-11-08 (P13: Efficient), optional, only on a rule
  `on` `armor_kit`, which fires as a kit's repair lands. The kit just spent comes back at once:
  `grantAmount` 1, with no `grantDuration` or `grantInstances`. With a `chance` the use is free that share
  of the time. It acts only in fights that carry kits; without them the rule steps aside, as any rule on
  `armor_kit` does, and the result names its talent.
- The `grant` kind `magazine_round` is new on 2026-12-09 (ADR 0065: Boomerang), optional, only on a `buff`
  `on` `hit` or `crit`, with no `also`: `grantAmount` 1, with no `grantAmountStat`, `grantDuration` or
  `grantInstances`. Each firing gives the shot's round back to its weapon's magazine, before the fight
  decides on a reload or a swap, so a return on the last round keeps the magazine from emptying. It never
  takes the magazine above its size as loaded. `crit` fires once a shot, so a shot with several critical
  pellets rolls once. A round fired apart from the magazine (ADR 0043) comes back into the magazine,
  which such rounds usually find full. With a `chance` it returns that share of the time. The
  buff's key can carry the next shot's bonus, spent by `consumeOn` `shot` and cleared by `resetOn`
  `reload` and `alsoResetOn` `swap`; a second firing while it's on renews it.
- The `grant` kind `magazine_share` is new on 2026-12-11 (ADR 0069: Incessant Chatter), optional, only on a weapon talent's `buff`
  `on` `kill`, `headshot_kill` or `crit_kill`, with no `also`: `grantAmount` is above 0 up to 1, with no `grantAmountStat`,
  `grantDuration` or `grantInstances`. Each firing puts that share of the magazine's rounds back, as the weapon's state stands
  then, in whole rounds (rounded down). Like `magazine_round` it comes before the fight decides on a reload or a swap, and never
  takes the magazine above its size as loaded. A `refill` by the same shot fills it whole.
- The event `skill_kill` and the field `chance` are new on 2026-11-08 (P13: Skilled), optional:
  - `skill_kill` fires when a skill's damage kills, its own burn or bleed included, to the gear
    talents a skill kill already reaches as `kill`. From 2026-11-08 (R84) it also reaches the talents of
    the weapon in hand, so a weapon talent whose kill rule takes kills from any source (Outsider, Ignited,
    Preservation) names `skill_kill` too. A holstered weapon's talents aren't active; during a swap the
    weapon being drawn is the one in hand, as for every event. A burn or bleed tick's kill is a `kill` to
    gear talents only, and no `skill_kill`, except a skill's own status ticks in its stream. `kill` is
    unchanged: a weapon talent's `kill` is still only its weapon's. In a fight without skills, from
    2026-11-08, `skill_kill` and `skill_hit` never come, and their rules run without them: a key they
    gain stays driven, off unless another event gains it, and never takes the user's setting. The result
    names the talents with a rule on them.
  - `chance` (above 0, up to 1; default 1) on a `buff` or `ready` rule with an event (and, from 2026-12-23, on a `status` rule with `applyOnHit`, below): an event that
    passes the rule's gates fires it with that chance, drawn from the fight's own seeded chance stream,
    so no other roll moves. A failed draw neither counts nor fires, and the rule's `every` doesn't start.
- `requires` is new on trigger rules on 2026-11-08 (P13: Calculated), optional, on a `buff` or `ready`
  rule with an event, and from 2026-11-14 on a `stacks` rule with an event too (Cover Shooter's shape):
  selector values, as a modifier's `requires`. The rule takes part only in a fight whose context holds
  them. A cover cycle sets `in_cover` for the whole fight (ADR 0009), and otherwise the user's setting
  stands. From 2026-11-14, a rule left out this way holds its key off for the fight, unless another
  rule of the build drives it: a stacks key reads 0, and a `buff` or `ready` key is unset. The talent
  then can't act there, so the user's own setting for that key, which still serves static
  comparisons, no longer applies in the fight. A rule on the key that steps aside (for want of kits, a rotation
  or a distance) leaves the key and its bank to the user all the same. A key some rule drives can't be required, since the fight decides once, at
  its start; use `whileKey` for those. A selected talent's required selectors count as read, so the
  Assumptions tab shows them.
- More R41 fields are new on 2026-11-02, optional, for Clutch:
  - `whileKey` and `whileFull` now also go on `buff` and `ready` rules with an event, and
    gate them like a status rule. The key must be another rule's, and is read as it stood
    before the event.
  - `whileArmorBelow` (a share above 0 up to 1) on `buff` and `ready` rules with an event:
    the rule fires only while the player's armor is strictly below that share of max
    armor, read at the event. Only fights with incoming fire track armor; elsewhere it is
    full, so the gate stays closed. With `whileKey`, **either** gate opens the rule (Clutch:
    low armor, or its post-kill flag). A closed rule neither counts nor fires. At a repair's
    event (`skill_repair`, `talent_repair`, `armor_kit`) it reads the armor before the
    repair, from 2026-12-06 (ADR 0058), so a gate of 1 lets through only a repair made below
    full armor.
  - `durationStat` (a stat ID) on `buff` and `ready` rules without a `duration`: the
    duration is that stat's value at the fight's start, above 0 up to 600 (Clutch's window,
    4 s plus 1 s per offensive core).
- `countWindow` (seconds) is new on 2026-11-02, optional, on `buff` and `stacks` rules
  with a `count` only. A partial count clears when no counted event arrives within that
  many seconds of the last one; an event exactly at the window's end starts a new count.
  Completing the count clears it as before, and events during the result count toward
  the next one (R38: Pummel's 20 s drop-off).
- `countLoss` is new on 2026-12-22 (ADR 0080: Apex Engine), optional, on `buff` and `stacks`
  rules with a `count` and no `countWindow`: `{ "amount", "every", "skills", "withTwo",
  "pause" }`. The partial count loses `amount` (1 to 10,000) at each whole multiple of
  `every` seconds (0.1 to 600) of the fight, gains or not, down to 0. The stacks or buff
  it earned aren't touched. A loss due at the time of a gain comes first.
  - `skills` are skill IDs, each once. `withTwo` (0 up to `amount`, two skills or more) is
    lost instead in a build with at least two of them equipped, used or not. For `pause`
    seconds (0 to 600) after each use of one of them, in fights with skills, nothing is
    lost. A loss due exactly at a use, or as the pause ends, counts. `skills` needs `withTwo` or a
    `pause`, and a `pause` needs `skills`.
  - Two rules on the same event with the same `count` and `countLoss` keep the same count
    (a stack and a cooldown cut every 50 hits). The result names the talent and its loss.
- `maxMagazine` (a share above 0 up to 1) is new on 2026-11-02, optional, on `stacks`
  rules only. The cap is that share of the owning weapon's magazine at the fight's
  start, rounded down, from 1 up to `max`, which stays required and bounds the key's
  numeric input. The talent must be on a weapon; a gear talent with it is refused when a
  driven run starts (R39: Ardent's heat meter, half the magazine).
- `whileKey` (a key) and `whileFull` (boolean) are new on 2026-11-02, optional, on
  `status` rules with an event only. `whileKey` names a `buff`, `ready` or `stacks`
  rule's key; the rule counts, arms or applies only while that key is active (a buff
  running, a ready rule ready, a stacks key above 0), or with `whileFull` only while the
  stacks key is at its cap. A bullet's events (`shot`, `hit`, kill and
  `status_applied` events) read the key as it stood when the bullet was fired, before
  that bullet's own gains; other events read it at the event. A key of an unselected
  talent is closed. R39: Ardent is a `stacks` rule on `shot` with `maxMagazine: 0.5`,
  `resetOn: reload_end` and the drain as `duration: 0.5`, `refresh`, `decay: 12`, and a
  `burning` rule on `hit` with `applyOnHit`, `whileKey` and `whileFull`.

- `applyOnHit` (boolean) is new on 2026-11-02, optional, on `status` rules whose `on` is
  `hit`, `crit`, `headshot`, `body_hit` or `unarmored_hit` (from 2026-12-18 also `torso_hit`, `arm_hit` or `leg_hit`, ADR 0074). The status lands on the hit
  that triggers it, instead of arming so the next hit applies it (R38: Trauma's blind on
  the headshot and bleed on the body hit; Ignited, Sadist and Eyeless keep the next hit).
  From 2026-12-23 such a rule also takes `chance` and `noRenew` (Dragon's Breath). With `chance`, each event that passes the rule's gates draws
  once, from a stream of its own; a failed draw puts nothing on, counts nothing and starts no `every`; one that wins on an enemy immune to
  the status does both. On `hit_pellet` and `crit_pellet` each pellet
  draws. With `noRenew`, an event on an enemy that already has the status, from a talent or a skill, does nothing and draws nothing, so the
  status runs out before the rule puts it on again. Without it, a hit renews the status.
- `applyNow` (boolean), `onStatuses` (statuses) and `chanceStat` (a stat) are new on 2026-11-27 (ADR 0046: Ember Engine's Spontaneous
  Combustion), optional, on a `status` rule on `status_applied` with a duration, and no `count`, `every`, `within`, `whileKey`, `also` or
  `applyOnHit`; `applyNow` and `onStatuses` go together. Each status in `onStatuses` (distinct, known, not `any` and not the rule's own) that
  the player newly put on the enemy shot, by one bullet or whole second, draws once: with `chanceStat` its chance is that stat at the fight's
  start (0 to 1; a fight refuses one outside), from a stream of its own; without, every draw succeeds. A skill's statuses, control ones included, never draw, nor do refreshes or
  statuses put on other enemies. A successful draw puts the rule's status on that enemy at once, for its duration scaled as the player's
  statuses are; where that status is already on, from a talent or a skill, or a skill's rate is its damage, it does nothing (neither extended
  nor restarted). The draws come after the event's own `status_applied`; a status they put on starts its ticks, spreads as the player's do,
  and fires `status_applied` once more for the other rules.
- `blockFor` (seconds, 0 to 600) is new on 2026-11-27 (ADR 0046), optional, on an `applyNow` rule: each status it hears restarts a timer
  of this length, a successful draw sets a flag, and the timer's end clears it. A buff whose `blockedBy` names the rule's talent doesn't
  start while the flag is up (Ember Engine's 0.5 s).
- `whileNewlyOn` (a status), `durationFromStatus` (boolean), `durationBonusStat` (a stat) and `blockedBy` (a talent) are new on 2026-11-27
  (ADR 0046: Ember Engine's debuff), optional, on a `buff` on `status_applied` with no `also` or `whileStatus`. With `whileNewlyOn` the
  buff fires only on the `status_applied` of the player's bullet or whole second whose newly-on statuses include that one (not `any`), never
  on one an `applyNow` rule's status fires, nor a skill's or control use's; this event comes before the bullet's draws, so they don't block
  it. `durationFromStatus` stands for its duration (no `duration` or `durationStat`): it lasts that status's run on the enemy from the event,
  times one plus `durationBonusStat` at the fight's start (0 to 10). `blockedBy` names the talent of an `applyNow` rule with a `blockFor`.
  Held on each enemy with `resetOn: target_death`; `noRenew` takes it.
- `statusDamage[].takenFactor` (an object: `key`, a true-only selector, and `stat`) is new on 2026-11-28 (ADR 0046: Ember Engine's debuff),
  optional. Its key may be held only by buffs reset on `target_death` (held on each enemy), none `forSkillUsed`; no rule's `whileKey` or `requires`,
  no blast's `whileKeys` and no zone mark may name it, nor another status's factor; a fight refuses it held by a weapon talent's per-weapon copies. In a fight where a rule drives the key, the key stays off in the player's state (the user's setting too), so tick amounts and skill
  rates are read without it; each tick of the status an enemy takes while that enemy holds the key is multiplied by the stat, read once with the
  key on as the fight starts (0 to 100), and a skill's own rate of that status takes it over the part of each stretch the enemy holds the key
  (from the key's current run there). Copies on other enemies take that enemy's key. A fight that doesn't drive the key reads the stat as set.
- `gainWhileHolstered` (seconds) is new on 2026-11-02, optional, on `stacks` rules with
  `weaponTags` only. While the weapon in hand carries none of the tags, the rule gains 1
  stack on every tick of a free-running clock with that period (ticks at whole multiples
  of it from the fight's start), up to `max`; the gain stops when a tagged weapon is in
  hand and the stacks stay until a clearing event. Such a rule needs no `on` event.
  `forceHeadshot` now also fits a `stacks` rule whose `consumeOn` is `hit` or `shot`: while
  it holds stacks, the next landed hit from a tagged weapon is a headshot, and the
  consuming event spends them (R38: Quick Draw, `gainWhileHolstered: 0.3`, `max: 100`,
  `consumeOn: shot`, `weaponTags: ["weapon_type_pistol"]`, `forceHeadshot: true`).
  `forceCritical` and `forceWholeShot` are new on 2026-11-18 (ADR 0023), optional booleans beside `forceHeadshot`, which they
  need. With `forceCritical` the forced hit is also critical (critical headshot damage, and `crit` events). With
  `forceWholeShot` every landed pellet of the forced shot is forced, not only the first. When several armed rules force one
  shot, it takes the critical and the whole shot if any of them has it. The random draws are unchanged, so a fight without them
  keeps its sequence (Determined: `kind: stacks`, `on: headshot_kill`, `max: 1`, `consumeOn: hit`, `forceHeadshot: true`,
  `forceWholeShot: true`; Perfect adds `forceCritical: true`).
- `status` rules with an event take `every` (seconds, default 0) from 2026-11-01:
  after the rule arms or applies, its event is ignored for that long. A status rule
  on `second` applies its status to the current target at that second, since no
  shot carries it (Dragon's Glare's default burn every 35 s, R36); other events
  still arm the next hit. With no living target, for example between targets, the
  second applies nothing and the interval doesn't start. An observer (no event)
  takes no `every`, and `every` can't be negative.
- A status observer takes `fromSkill` (new on 2026-11-29, ADR 0047: Ortiz: Exuro's Heatstroke), the ID of a skill whose fight row applies
  `burning` or `bleeding`, on that status: its key is on only while the enemy shot holds that skill's own status and while it deals, not while a
  talent's of the same status runs there and the skill's waits (R63). The skill owns the status there from its application while no skill's own
  was on, for as long as its own applications hold it; another skill applying meanwhile extends the status (R65 keeps the first rate) but not the
  claim, so once the owner's would have lapsed, the next skill applying takes it. A talent's, a copy's (ADR 0015) or another skill's doesn't count.
  Two observers sharing a key name the same status and skill; a count's key can't share one.
- The event `reload_end` is new on 2026-11-01: a reload completing, for the reloaded
  weapon (so `weaponTags` read it). `reload` stays the reload's start. ShadeTech's
  event review maps On Empty, Frenzy and Overflowing to the source's reload-finished
  condition.
- The event `reload_empty` is new on 2026-11-20 (R138, ADR 0025): a reload starting
  from an empty magazine, for the reloading weapon. It fires right after that reload's
  `reload`, so what `reload` spends is spent before `reload_empty` gains. A reload
  started with rounds left (behind cover, for one) is `reload` only. Overflowing counts
  only reloads from empty, and the next reload of any kind ends it.
- The event `reload_empty_end` is new on 2026-12-09 (ADR 0064: First Blood): a reload
  that began from an empty magazine completing, for the reloaded weapon. It fires
  right after that reload's `reload_end`. A reload begun with rounds left completes
  as `reload_end` only. Fights reload a magazine whole, so it always ends full.
- The event `pickup` is new in v2 (2026-10-30): a kill's dropped item (Kill
  Confirmed's trophy) being collected. When and whether it's collected is a
  simulation assumption (`pickupDelay`, `pickupChance`), not pack data.
- `distanceDefaults` is new on 2026-11-02, optional, at the top of `simulation.json`
  (P12: the enemy hit rate by distance). It is a list of `{ "input", "bands" }`.
  - `input` names a numeric input, at most once, that no trigger uses as its key (fights
    drive those).
  - `bands` is a list of `{ "upTo", "value" }`. Every band but the last has an `upTo`
    above the one before (metres, up to 1000); the last has none and covers everything
    beyond. Each `value` is a legal value of the input: within its range and on its step.
  - In a fight with a set distance, an input the user hasn't set takes the value of the
    first band whose `upTo` reaches the distance (inclusive), or the last band's. A value
    the user set wins. Both cases are noted in the result, and coverage's input basis names
    the inputs that came from the distance.
  - Without a distance, or outside fights, the input keeps its ordinary default.
- `primeHolstered` (seconds) is new on 2026-11-14 (ADR 0019: Perturb, Faster Than Reloading), optional, on a `ready` rule
  with no event, `also`, `every`, reset, consume or duration, up to 600: the key is ready once the weapon carrying the rule's
  talent has been put away that long without a break, and drawing it spends it. A swap's `swap`, `swapped` and
  `swap_after_kill` rules read it as it stood before the draw (with `whileKey`), and then the draw spends it. The weapon that
  starts a fight away starts its time at 0. Without a weapon rotation nothing is ever away, so it never primes.
- `loss` and `lossEvery` are new on 2026-11-24 (ADR 0038: Striker's Gamble, R169), optional and together, on a `stacks` rule:
  `"lossEvery": 1, "loss": [{ "above": 0, "amount": 1 }, { "above": 50, "amount": 2 }, { "above": 100, "amount": 3 }]`. At every whole
  multiple of `lossEvery` (0.1 to 600 seconds) from the fight's start, whatever was gained in between, the stacks lose the `amount` of
  the last row whose `above` is below their count then (so 51 loses 2, 50 loses 1). A gain at that very moment comes after the loss.
  The rows go up in order from `above` 0, with whole amounts of 1 or more. The stacks have no time of their own, so the rule takes no
  `duration`, `durationStat`, `refresh`, `decay`, `fromFirstGain`, `refreshOn`, `pool` or `gainWhileHolstered`, and no
  `target_death` reset or consume.
- `lossFromRise` is new on 2026-12-04 (ADR 0052: Camaraderie's stacks), optional, `true` on a rule with `loss` and no `firingEvery`:
  the ticks run from the gain that raised the stacks from 0, not the fight's start, so the first loss is `lossEvery` after it. Later
  gains don't move them; once the stacks are back at 0 the clock stops, and the next gain starts it again.
- `whileKey` (and `whileFull`) from 2026-11-24 (ADR 0038: Heartstopper) also go on a `stacks` rule with an event and no
  `gainWhileHolstered`, `firingEvery` or blast's mark: it gains only while that key is on, read as it stood before the event, so a hit that turns its own
  enemy's key on doesn't gain. For such gates a zones key is also on while a use's mark is on the enemy being shot.
- A zones key (ADR 0036) may from 2026-11-24 also be the key of `buff` rules held on each enemy (a `target_death` reset or consume). The
  mark and the buff then both turn it on, and it stays on throughout where the user set it, opening no gate by that.
- `assumeWithoutDistance` also goes, from 2026-11-25 (ADR 0039), on a `buff` or `stacks` rule with an event and `within`: in a fight without a
  distance the rule steps aside and its key reads the user's setting, and the result names the talent, where otherwise the range counts as met.
  Every rule on the key assumes or none does, and no `whileKey` may name such a key. A key left to the user is no driven key: a skill can't be held on it.
- `beyond` is new on 2026-12-07 (ADR 0059: Precision Strike's kills beyond 20 m), optional, on a `buff` or `stacks` rule with an event and no `within`:
  the rule gains only when the event's enemy is farther than this many metres (above 0 up to 50) by the fight's distance, or the enemy's own. With no
  distance the range is never met, and the result says so, unless the rule has `assumeWithoutDistance`, when it steps aside as with `within`.
  From the same date a `spendsStacks` buff may have `within` (the first hit that close starts it), and the stacks it spends `within` or `beyond`;
  both assume without a distance or neither does.
- `durationStat` also goes, from 2026-11-25 (ADR 0039: Endless Hunger), on a `stacks` rule with an event, no `duration` and no
  `gainWhileHolstered`: the stat's value at the fight's start, above 0 up to 600. `refreshOn`, `decay` and `fromFirstGain` on stacks still need a `duration`.
- `skill_use` is a simulator event from 2026-11-26 (ADR 0044: Hard Wired's Feedback Loop): each deploy of a slot's skill in a fight with skills, each stock charge's included, to
  every owner, gear talents too, after a holding skill's `skill_out`. Held or downed deploys send none. Only buff, stacks, ready, lockout and rounds rules hear it. A fight without skills
  never has one, and the result names the rule's talent.
- `grenade_throw`, `grenade_hit` and `grenade_kill` are simulator events from 2026-12-21 (ADR 0077 stage 2), in fights that throw a
  grenade (`simulation.grenades`), to every owner, gear talents too: a throw as it starts (One in the Hand); the burst damaging the
  enemy being shot, after its damage (Over the top, Sledgehammer); and each enemy a burst kills, once its kill is settled, the dying
  enemy held, after its `kill` (Perfect Unstoppable Force). A burst on other enemies is heard there by a rule with `anyEnemy` alone.
  Only buff-type rules hear them; a `status` or count rule on one is refused. A fight without a grenade never has one, and the result
  names the rule's talent; its key holds off.
- `grenade_effect` is a simulator event from 2026-12-22 (ADR 0078: Over the top, which also hears a grenade's status), as
  `grenade_hit` is but once a burst for each enemy the burst damaged or put a status on, a renewed one included, after its
  `grenade_hit` and `status_applied`. An immune enemy it doesn't damage has none.
- `shield_hit` is a simulator event from 2026-12-06 (ADR 0058: Protector): each enemy hit a raised shield takes with damage above 0 in a fight
  under enemy fire with the shield, the breaking hit included and ahead of its `shield_break`. Blasts and statuses don't reach the shield, so
  they send none. A fight without the shield never has one, and the result names the rule's talent; its key holds off.
- `skill_repair` and `talent_repair` are simulator events from 2026-12-06 (ADR 0058: Empathic Resolve), in fights under enemy fire, to
  every owner, to a player not down:
  - `skill_repair`: each of a skill's repairs landing on the player, whether or not armor was full (a repair skill's, a live rate's
    batch, the Leech Hive's at an impact);
  - `talent_repair`: each repair a talent gives, once that event's grants are applied (an `armor_repair` or `missing_armor_repair`
    grant, at once or the start of one spread over a duration), Makeshift Repairs' repair over time as it starts, and a set's repair (a
    headshot cycle's armor step below full, a cover stack's repair), and a repair at depletion (Unbreakable, ADR 0073).

  Regeneration, kill and critical-hit repairs, and a revive send neither. A rule gaining on `talent_repair` can't grant an armor repair or refill (the
  event can come in the middle of a shot).
  Without enemy fire the player has no pools, so neither comes, and the result names the rule's talent; its key holds off. A fight
  without skills names a `skill_repair` rule's talent too.
- `depletion_repair` is a simulator event from 2026-12-18 (ADR 0073: Unbreakable), in fights under enemy fire: each repair
  `estimated_armor_repair_on_depletion` makes, to every owner, after the breaking hit's `armor_break` and ahead of its
  `talent_repair`. Without a `ready` rule gaining on it, that repair comes only after a hit that breaks armor. With one, which should
  hold the repair's cooldown (its key gating the stat), it also comes after any damage that leaves armor at 0 without downing the
  player, and as the repair becomes ready again with armor still at 0 and the player up. Without enemy fire neither it,
  `armor_break` nor `damaged` ever comes: a rule on one never gains or loses by it, and the result names the talent (from 2026-12-30; such a fight
  was refused).
- `torso_hit`, `arm_hit` and `leg_hit` are simulator events from 2026-12-18 (ADR 0074: body parts): once a shot that lands a body
  pellet on that part, right after its `body_hit`. They're weapon events and hit events, so weapon tags filter them, `applyOnHit`
  takes them and blasts centre on them, as on `body_hit`. A headshot lands on no part. A pellet on a marked zone (ADR 0036) is a weak
  point, which ADR 0074 leaves for later: it sends `body_hit` as before and no part's event. Without `simulation.bodyParts` every
  other body pellet is a torso pellet, so `torso_hit` comes with each shot's `body_hit` but for zone hits.
- From 2026-12-21 a shot's `crit`, `headshot`, `body_hit`, `torso_hit`, `arm_hit` and `leg_hit` come only from its pellets that land
  on a living enemy, as `hit_pellet` and `crit_pellet` do: a pellet landing after the one that kills sends none (R43: the source
  excludes a dead target's hits). A shotgun's killing shot sent them for those pellets too before.
- `simulation.bodyParts` is new on 2026-12-18 (ADR 0074), optional:
  `{ "armShare": "<stat id>", "legShare": "<stat id>", "armDamage": "<stat id>", "legDamage": "<stat id>" }`.
  - Four distinct declared stats, read from the weapon in hand: the shares of body pellets landing on the arms and on the legs (each 0
    to 1, together at most 1; the torso takes the rest), and the weapon's multipliers of body damage on an arm and on a leg (0 or
    more). A fight refuses values out of range (`weapon-stat-invalid`).
  - In a random fight each body pellet not on a zone draws its part from the shares, on a random stream of its own, so the fight's hits,
    critical hits and headshots draw as they would without the row; with both shares at 0 there's no draw. An arm or leg pellet deals
    its multiplier of the body damage it would deal (critical damage on a critical hit).
  - An average fight deals the pack's expected shot (`equipped_weapon_practical_shot_damage`) as it is: the pack's formulas blend the
    parts' damage into it, and leave `equipped_weapon_damage` and `equipped_weapon_critical_damage` the torso's. A marked zone's
    average hits replace their share of that blend. The row and those formulas should arrive together: with the row alone, random
    fights scale limb pellets and average fights don't.
  - A fight where a weapon's arms or legs share is set notes how body parts are played.
- `perPellet` is new on 2026-12-19 (ADR 0074), optional, `true` on a `stacks` rule whose `on` and `also` events are distinct
  hit-location events (`headshot`, `body_hit`, `torso_hit`, `arm_hit`, `leg_hit`), and not `body_hit` with a part's, so no pellet
  counts twice: each of its events gains its gain once for every pellet of the shot that landed there on a living enemy (none after
  the pellet that kills, as for `hit_pellet`), not once a shot. `headshot`
  counts the shot's head pellets, `body_hit` its body pellets (zone hits included) and a part's event its pellets on that part. Gains
  still stop at the cap. The rule takes no `count` (nor on its `also`), `chance` under 1, `every`, `everyStat`, `everyGroup` or
  `firingEvery`. Status rules don't take it; no pack rule needs it.
- `anyEnemy` is new on 2026-12-21 (ADR 0076), optional, `true` on a `buff`, `stacks` or `status` rule whose `on` is `status_applied`,
  `skill_kill`, `kill`, `skill_hit`, `grenade_hit` or `grenade_effect` (a `status` rule on `status_applied` only with `applyNow`, and never on a hit). In driven fights the rule then also hears these, each once for each
  enemy, at that enemy's distance for `within` and `beyond`, and so does an `also` gain of the rule's on one of them (Ignited's on
  `skill_kill`):
  - `status_applied`: a status newly on an enemy with no event of its own: a skill's area, cloud or mine, a spread, a pass-on, a chain, a
    blast, a trap or a spent stack's statuses. A spent stack's can be on the enemy being shot. `whileAnyNewlyOn` reads
    the status, and `whileStatus` and a `whileKey` held on each enemy read that enemy. An `applyNow` roll with the field (stage 2, ADR
    0076) draws for each such status of the player's and puts its status on that enemy, heard in turn; a skill's own area, cloud or
    control status rolls nothing (ADR 0046's decision 1). The roll's `blockFor` is one for the whole fight.
  - `skill_kill`: a skill's impact killing an enemy outside the skill's own hit on the enemy being shot. A tick's kill of
    another enemy is never one.
  - `kill`, for a weapon talent with its weapon in hand: a kill of any enemy, the one being shot included, by a blast, a detonation, a
    redirected share or a status tick. Gear talents hear those already. A skill's impact kill comes as `skill_kill`, so a weapon
    talent naming both hears each kill once; a gear talent's rule naming both hears a skill's kill as each, as it does on the enemy
    being shot.
  - `skill_hit` (stage 3, ADR 0076: Veer Override): a skill's impact damaging another enemy, once for each enemy, skill and moment, before a kill
    it made. An area from another enemy that reaches the enemy being shot (a Shrapnel Trap's mines) isn't heard again there. A `buff` or `stacks` rule held on each enemy (a `target_death` reset or consume) gains on that enemy: a mark goes on the
    enemy hit, and holds there as the player moves on to it.
  - `grenade_hit` (ADR 0077 stage 2: Sledgehammer, Over the top): a grenade's burst damaging another enemy, once for each enemy, before a
    kill it made. A rule held on each enemy gains there, as on `skill_hit`.
  - `grenade_effect` (ADR 0078): a grenade damaging or putting a status on another enemy, once for each enemy a burst.

  There's no weapon behind any of these, so a rule with `weaponTags` doesn't hear them.
  The rule may `also` name other events, heard as before. It takes no `whileNewlyOn`, and none of the four events may reset, consume,
  cancel or refresh it, nor may `target_death` but as a `skill_hit` rule's reset or consume. An outright kill (ADR 0029) sends nothing. The result names the talents.
- `perEnemyWithin` is new on 2026-12-21 (ADR 0076 stage 3: Chemical Agent), optional, a number of metres above 0 up to 50, on a `stacks`
  rule on `second` with `whileStatus` and no `also`, `within`, `beyond`, `perPellet`, `anyEnemy`, `count` or `chance` under 1. Each
  second the rule gains its gain once for each living enemy no farther than this from the player, at its own distance, with a status its
  `whileStatus` and `anyStatusExcept` take, from anyone; an enemy counts once however many it has, and one of unknown distance counts.
  Without several enemies at once the enemy being shot counts alone, if within the range. Gains still stop at the cap. 0 is none.
- `revive` is a simulator event from 2026-12-06 (ADR 0058: Combat Medic): a skill's revive of the player (`simulation.skills` `revive`,
  the Reviver Hive), once the player is up, to every owner. A stat gate on it reads the build before the revive. A fight with no
  skill that revives, without skills or without enemy fire never has one, and the result names the rule's talent; its key holds off.
- `downed` is a simulator event from 2026-12-06 (ADR 0058: Combat Medic): the player going down with a skill's revive on its way, to
  every owner. Enemy fire reads the state at each attempt, so a key it turns on reaches the downed pool's hits. A down with no revive
  ends the fight and sends none. Combat Medic's window, from the down to 5 s after the revive, is two rules on one key: a buff on
  `downed` with `cancelOn: revive`, and a 5 s buff on `revive`. Fights without a reviving skill name the talent, as for `revive`.
- `everyStat` is new on 2026-11-26 (ADR 0044), optional, on a `buff` or `ready` rule with an event, in place of `every`: the cooldown is the stat's value at the fight's start, above
  0 up to 600. Never with `every`, `everyGroup`, `everyPerType` or `cooldownFromEnd`. As with `every`, a use its gates turn away doesn't start it.
- `whileOtherSkillCooling` is new on 2026-11-26 (ADR 0044), optional, on a `buff` or `ready` rule on `skill_use`: the rule fires only while another slot's skill, or the shield in a
  shield build, has a running cooldown at the use. The slot just used never counts; a skill out whose cooldown starts at its end isn't cooling, and a stocked skill is while a
  charge is coming back. Read after the cooldown and before `chance`.
- `notSkills` is new on 2026-12-23, optional, a list of distinct skills simulation skill rules make, on a `buff`, `stacks`, `ready` or
  `status` rule with `skill_kill` or `skill_hit` as its `on` or one of its `also`. The rule passes over a `skill_kill` or `skill_hit` one of them made, on the enemy
  being shot and, with `anyEnemy`, on any other: it gains, counts, draws, cools down and clears nothing. Its other events are
  unchanged. (`skill_hit` since later that day: for Spark, Tag Team and In Sync, which hear skills' scripts, and so not a cloud a talent rule deals.) It's for a talent whose source leaves out kills by agents the player owns (`myTriggeredByRuleAgentsOwnedAgents FALSE`:
  Outsider, Preservation and Ignited), listing the skills that damage through one, such as a turret or a drone. All of a listed
  skill's kills count as its own, those by its status's ticks on the enemy being shot included.
- `notTicksOf` is new on 2026-12-23, optional, on a rule of the same kinds hearing `skill_kill`: a list of distinct skills whose simulation rule has a `statusRate`,
  none also in `notSkills`. The rule passes over a `skill_kill` made by a tick of a listed skill's own burn, bleed or poison, which only
  ever comes on the enemy being shot. Kills by the skill's other damage still count. It's for a talent that hears only what a skill's
  script or agent does itself (Skilled, Tech Support), as a tick comes from the status's own rule.
- `onlySkills` is new on 2026-12-29, optional, the reverse of `notSkills` for uses: a list of distinct skills simulation skill rules make, none a shield, on a `buff`,
  `stacks` or `ready` rule with `skill_use` as its `on` or one of its `also`. The rule passes over any other skill's use whole: it gains, counts, draws, cools down and
  clears nothing. Its other events are unchanged, and without the list it hears every use. It works with `forSkillUsed`, where only a listed skill gains the bonus. The
  list is about the skill used, not what the rule does: a `skill_cooldown_seconds` grant still reaches every running cooldown. It's for a talent
  that counts only some skills (Subjugate's six Guardian skills).
- `kitKind` is new on 2026-12-30 (ADR 0010 stage 2), optional: `"normal"` or `"instant"`, on a `buff`, `stacks` or `ready` rule with `armor_kit` as its `on` or one of
  its `also`. The rule passes over the other kind of kit whole, as `onlySkills` does another skill. Its other events are unchanged, and without the field it hears both. It's
  for a talent the game fires only for a kit used in full (Hardened Armor Kits).
- `gainPerSkill` is new on 2026-12-04 (ADR 0052: Camaraderie), optional, a list of distinct skills simulation skill rules make, on a
  `stacks` rule on `target_death` whose `whileKey` is the key of a `buff` held on each enemy (the mark, the only rule on that key), with
  no `whileValue`, no `also`, and no other rule on its own key. At a
  marked death the gain is the rule's own plus one for each listed skill whose damage reached the dying enemy at or after the mark's
  run began (with `noRenew`, its gain): its impacts, continuous damage and own status ticks on the enemy being shot, and its area or
  extra targets' hits on others. Status copies ticking on an enemy the player has left carry no skill and don't count; an outright kill
  gains nothing, as for any talent. In a driven dummy fight the result notes that a dummy never dies, so the stacks stay at 0.
- `forSkillUsed` is new on 2026-11-27 (ADR 0045: Rigger's Tend and Befriend), optional, on a timed `buff` on `skill_use` with no `also` or
  `whileOtherSkillCooling`, on a key no other kind of rule holds and no rule gates on: the bonus is the used skill's. A fight holds one copy
  of the rule per skill slot (so `noRenew` holds per slot), gained by that slot's use after the use passes its gates and before its damage
  is read, so the use's own damage takes it. Its key is off in the player's state, the user's setting too, and on only in that slot's skill
  read (at its deploy and a live rate's batches). Once it has ended, before the next shot or skill event after its end, that slot's running uses
  are read again in the state they deployed with, without it: their remaining impacts and rate amounts scale to the new plan's (a batch ending
  as it ends was wholly inside it; one spanning it is scaled whole), and an Achilles zone mark takes its new factor. A skill use can't wait for its key. The result's
  uptime gives each slot's copy as `key@slot`.
- `firingEvery` (seconds, 0.1 to 600) is new on 2026-11-24 (ADR 0038: Throttle Control), optional, on a `stacks` rule on `shot` with a
  `loss`: the rule gains by time spent firing, not by shots. Shots no further apart than `firingEvery`, or than the last shot's weapon's fire interval if that's longer, are one stretch of firing
  (hit or miss, through a reload or swap that short; any weapon's for a gear talent, its own weapon's for a weapon talent), which gains its `gain` at its first shot and at each multiple of
  `firingEvery` after that, counted at the shot that reaches it. Its `loss` ticks run from the last shot rather than the fight's
  start (the first not before that fire interval is over), so `lossEvery` is at least `firingEvery`, and a shot just at a tick reads and keeps the stacks. It takes no `also`, `every`,
  `count`, status gate, weapon tags or types, `within`, reset, consume, `purge` or `refill`; `requires` may gate it for a whole fight.
- `maxWith` is new on 2026-11-24 (ADR 0038: Press the Advantage), optional, on a `stacks` rule without `maxMagazine` or `pool`:
  `"maxWith": { "talent": "gear_talent_press_the_advantage", "max": 200 }`. In a fight whose build has that talent active as it starts,
  the cap is this `max`, above the rule's own and up to the key's. The talent must be one some gear offers and no weapon does.
- **Stacks rules sharing a key** (from 2026-11-15, ADR 0018: Chemical Agent's enemy and player parts): in a fight, several `stacks`
  rules of one talent may write one key when they shape the stacks alike: the same `max`, `duration`, `durationStat`, `refresh` and
  `decay`. None may reset, consume, purge or force a headshot, or have a pool, bank, clear grant, `refreshOn`, `gainWhileHolstered`,
  `fromFirstGain`, `maxMagazine`, `maxWith` or `loss`, so two gaining in one event come out as one gain of their sum, in either order. Each gains its
  own way (its event, gain and gates) into one count. The validator holds one talent's rules on a key to that; a talent and its
  Perfect version may differ, since a build carries one. Rules that don't fit, or two talents' rules on one key, still refuse the
  fight.
- `lockoutAlways` and `gainAtLockoutEnd` (true) are new on 2026-11-15 (ADR 0019: Unwavering), optional, on a timed `buff` with
  `cancelOn` and `cancelFor`, and no consume, reset, count, `every` or `cooldownFromEnd`. `gainAtLockoutEnd` also takes no gate
  (`whileKey`, `whileStatus`, `whilePlayerStatus`, `whileArmorBelow`, `whileStatAtLeast`), `chance`, grant, refill or `activeAfter`,
  since the gain at the lockout's end passes none of them.
  - `lockoutAlways`: the `cancelOn` event starts the lockout whether the buff is on or not, ending it if it is. During a running
    lockout it starts it again from then.
  - `gainAtLockoutEnd`: when the lockout ends with the weapon carrying the rule's talent in hand, the buff gains for its duration. A
    draw during the lockout gains nothing then; putting the weapon away before the end loses the gain, and drawing it back during the
    lockout brings it back.
- `weaponTypes`, `differentTypes`, `everyPerType` and `assumeWithoutDistance` are new on 2026-11-15 (ADR 0019: Versatile), optional.
  - `weaponTypes` is a list of distinct item tags, each carried by some weapon, that name weapon types. A weapon's type is the
    first of them it carries. It goes with `differentTypes` or `everyPerType`.
  - `differentTypes` (true), on a `buff` or `stacks` rule with an event and `weaponTypes`: the rule gains only when the event's
    weapon (the one drawn, for `swapped`) and the other rotated weapon both have a type, and the types differ. An event with no
    weapon behind it, or a fight without a rotation, never meets it.
  - `everyPerType` (true), on such a rule with an `every` and no `everyGroup` or `cooldownFromEnd`: the cooldown runs apart for
    each type of the event's weapon, and a weapon without a type gains nothing.
  - `assumeWithoutDistance` (true), on a `distance` rule with phases (bands), or from 2026-11-25 (ADR 0039: Hunter's Fury) with `within`: a fight without a distance doesn't refuse the rule.
    It steps aside, its key reads the user's setting or the selector's `default`, and the result names the talent; it's still checked as with a distance. With
    a distance it reads as before.
  - Without a rotation, a `differentTypes` rule has no second weapon to compare, so it steps aside like a swap rule.
- `shareCopies` (true) is new on 2026-11-15 (ADR 0019: Unwavering, Back and Forth), optional, on a `buff` or `stacks` rule with an
  event and no `gainWhileHolstered`. With the rule's talent on both rotated weapons, the rule isn't copied per weapon: it drives one key from whichever weapon
  is in hand. A swap's `swap` reaches the weapon leaving and its `swapped` the weapon drawn, so a cancel on the first (with
  `cancelFor`) holds for the second, and a gain on the draw replaces the other weapon's. Its key, pool, bank, `whileKey` and
  `requires` can't be or read a copied rule's, and it takes no `maxMagazine` (each weapon's own). A talent with `whileHolstered` modifiers on both
  weapons needs every one of its rules shared: its holstered copy then reads the one key (from 2026-11-15; with a copied rule it's
  refused, since the holstered copy would read the copy in hand's key). Its in-hand and holstered effects must gate on different
  keys, or one gain would count twice. Any talent's holstered effect reading a key copied per weapon is refused. The result notes
  the talent.
  With the talent on one weapon it changes nothing.
- `refill` takes `"both"` as well as `true` from 2026-11-14 (ADR 0019: Faster Than Reloading). With `true` a firing refills the
  magazine in hand; with `"both"` the holstered weapon of a rotation is refilled too, so it isn't reloaded when next drawn. A reload
  already under way still runs to its end, as with `true`. Without a rotation the two are the same. Any other value is refused.
- `fromFirstGain` (true) is new on 2026-11-14 (Cover Shooter's source timer, R112), optional, on a `stacks` rule with a
  `duration` and no `refresh`, `decay` or pool. One timer, started by the gain that takes the count from 0, ends every stack
  together; later gains take the live stacks' end rather than their own. `refreshOn` also goes on such stacks rules now (with
  a `duration` of their own, no pool and no `gainWhileHolstered`): its event runs every live stack's full duration again from
  then, the count kept, and gains nothing with none (a kill in cover restarting Cover Shooter's timer).
- `whilePlayerStatus` is new on 2026-11-14 (ADR 0018: talents reading a status on the player, such as Chemical Agent),
  optional, on a `buff` or `stacks` rule with an event, no `whileStatus` and no `gainWhileHolstered`: a known status, or `any`. The rule gains only
  while that status (any status, with `any`) is on the player from an enemy's hit (`enemyStatuses`) or a talent of their own (`selfStatuses`, from
  2026-12-22). A fight without
  statuses on the player, or without enemy fire, never opens it. `refreshOn` can't go with it. A hit's statuses go on before
  its own `damaged` and `armor_break` events, so rules on those see them. The validator warns when no `enemyStatuses` or `selfStatuses` row
  puts the status on.
- `anyStatusExcept` (a list of statuses) is new on 2026-11-17 (R122: Chemical Agent's check leaves out ensnared), optional,
  on a rule whose `whileStatus` or `whilePlayerStatus` is `any`: distinct known statuses that don't count, leaving at least
  one, so `any` means any other status. An enemy or player with only those statuses doesn't open the rule.
- `refreshOn` (an event) is new on 2026-11-14 (ADR 0019: Unwavering's kills), optional, on a `buff` rule with an event and a
  duration (or `durationStat`), and not with `cooldownFromEnd`, a gate (`whileStatus`, `whileKey`, `whileArmorBelow`,
  `whileStatAtLeast`), a `chance` or a `count`, since a refresh passes none of them. While the rule's own buff is on, the event
  restarts its full duration from then; another rule holding the same key on doesn't count. While it's off, the event gains
  nothing. It names a simulator event that none of the rule's other event fields name, and is credited and filtered like
  `cancelOn`: by the rule's talent and weapon tags.
- `enemyStatuses` is new on 2026-11-14, optional, at the top of `simulation.json` (ADR 0018: statuses an enemy's hit puts on
  the player). It is a list of `{ "target", "status", "duration", "tick", "period", "tickOnApply", "resistances", "minDuration" }`.
  - `target` is one of `enemy_target`'s profiles (within its range, on its step, 1 or more and listed), and `status` a fight
    status. Each target takes a status at most once.
  - `duration` is seconds, above 0 up to 60.
  - `tick` (a stat) and `period` (0.01 to 60 s), optional and together, only on `burning` or `bleeding`. With `tickOnApply` the
    first tick lands as the status starts, otherwise one period later.
  - `resistances` (stats), optional and distinct: their sum, capped at 1, shortens the duration by that share, not below
    `minDuration` (needs `resistances`, from 0 up to `duration`). At 1 the status doesn't go on.
  - In a fight with enemy fire, each hit that lands on the player (not on a raised shield) from an enemy of that profile, the
    chosen target's or in a sequence the firing enemy's own, puts the status on for its duration, to the later end if it's on;
    the amount and cadence stay. Ticks land strictly before the end, after every other event at their time, and deal the stat
    through bonus armor, armor then health as a hit does, with its repairs and `damaged` and `armor_break` events, but don't
    extend an armor kit's use. The stats are read from the build as the fight starts. A control status goes on with no effect
    on the player yet. The result reports the status damage and each status's time on.
- `incomingDefaults` is new on 2026-11-14, optional, at the top of `simulation.json` (the owner's
  separate target for fights with enemy fire). It is a list of `{ "input", "value" }`.
  - `input` is `enemy_target`, the only input it takes for now, at most once. No trigger may use it
    as its key, and it may have no `distanceDefaults` entry. Other inputs would need the Desktop's
    form checks and grouped cards to follow the default too.
  - `value` is one of its profiles: within its range, on its step, 1 or more, and listed among its
    options.
  - In a fight with enemy fire, an input the user hasn't set takes `value`. A value the user set
    wins. Both cases are noted in the result, and coverage's input basis names the inputs the pack
    set. Outside such fights, the input keeps its ordinary default.
  - The enemy that fires is the enemy shot, so a default for `enemy_target` sets both. With a target
    sequence, each target's profile comes from the sequence, so that default isn't used.
  - The Desktop offers such an input's dropdown a leading "Default" choice, which leaves it unset. Any
    listed value, the ordinary default included, is then stored as a choice.
- The event `crit_pellet` is new on 2026-11-02 (R43). It fires once for each critical pellet
  that lands, right after the shot's single `crit`, with the same weapon, talent and
  weapon-tag reach; a status may apply on it (`applyOnHit`). Rules gated on armor read it
  between pellets, so a repair can close its own gate (Clutch on a shotgun).
- `simulation.armorKit` is new on 2026-11-03 (ADR 0010, R45), optional: `repair` (a share of max
  armor, above 0 and up to 1), `useSeconds`, `extendSeconds` (added by a hit during use, at most
  once per that long), `maxUseSeconds`, and the optional lists `replacedBySpecializations` and
  `replacedByTalents`. Times are up to 60 s, and the lists name real rows. A fight with
  `armorKits` is refused without this field, and for a build with a listed specialization or
  talent (selected in a slot, or a set talent at its top bonus), unless the talent has an ability.
  - `overTime` is new on 2026-12-30 (ADR 0010 stage 4), optional: a list of `{ "node", "armor", "health", "seconds", "period", "bonus" }`,
    for a specialization node whose repair over time takes the place of the kit's own. While the node is active a kit is used as usual but
    repairs nothing as its use ends. From then, `armor` of max armor and `health` of max health (each 0 to 10, at least one above 0; an
    absent one is 0) are repaired over `seconds` (up to 60), in equal parts every `period` (at least 0.1, a whole number of them), the
    first one period in. The optional `bonus` is a stat read as the fight starts: every part is times 1 plus it. Going down ends the
    repair, and no other kit is used while it runs. `armor_kit` still fires once, as the use ends;
    each part that repairs something fires `talent_repair`.
  - A specialization has one such row, and can't also be in `replacedBySpecializations`, which refuses its fights with kits
    (`bad-sim-armor-kit`). Without the node its kit is the normal one. With a kit ability the row does nothing.
- `poisoned` is a fight status from 2026-11-19 (ADR 0024), a damage status beside `burning` and `bleeding`. It may have a
  `statusDamage` row (its tick, period and resistances), a skill rule may carry it with `statusRate` and `statusWindow`, and its
  ticks are `PoisonTick` events in the trace, counted in status DPS. Wherever a rule names a status, or `any`, it counts as one:
  `whileStatus`, `status_applied`, `anyStatusExcept`, spreads and pass-ons. A skill's own status copies (ADR 0015) stay burns and
  bleeds.
- `simulation.nextHitBonuses` is new on 2026-11-18 (ADR 0023: Headhunter), optional: a list of `{ "talent", "share", "cap",
  "window" }`, each a known talent, once, `share` above 0 up to 10, `cap` a known stat and `window` above 0 up to 600 seconds
  (`bad-sim-next-hit-bonus`, `unknown-stat`). In fights with talent triggers, a headshot kill with any weapon arms it: `share` of
  the killing pellet's damage as dealt (the player's own bonuses, before the dead enemy's armor and the health it had left), up to
  the `cap` stat of the weapon in hand, read for each weapon as the fight starts. The next pellet to land on a living enemy, with
  any weapon and body shots included, adds it and spends it, and it meets that enemy's armor like the rest of the hit. A new
  headshot kill replaces it, sized without the bonus its pellet carried; it lapses after `window` seconds. A swap brings a waiting
  amount down to the drawn weapon's cap. The bonus isn't critical damage, so critical-damage repairs don't see it. One build can
  have one. The result notes it in fights with targets.
- `simulation.skillsAside` is new on 2026-11-17 (ADR 0022), optional: a list of `{ "skill", "why" }`, each a known skill, once,
  with no `simulation.skills` rule, and `why` one line of up to 200 characters. In a fight with skills a listed skill steps aside:
  it's never used, with no cooldown, a skill use condition on its slot is dropped, and the result's notes give each skill's name
  and `why`. A selected skill with no rule that isn't listed still refuses the fight (`skill-rule-required`).
- `simulation.alternations` is new on 2026-11-25 (ADR 0039: Virtuoso's Symphony), optional, with at most one entry:
  `{ "talent", "range", "threshold", "lockout" }`. In fights with talent triggers and a distance, each of the player's kills the talent hears
  (a weapon's, skill's, status's or talent's; some gear or a set carries the talent, no weapon) fires the event `kill_far` if the enemy is more than `range` metres away (above 0 up to 100), else `kill_near`.
  A kill on the other side from the last one adds one to a count; the last side starts as near, and the count never expires. The kill that brings it to the `threshold` stat (a whole
  number from 1 to 100 as the fight starts, or the fight is refused) fires `alternation` instead and empties the count, and for
  `lockout` seconds (0 to 600) after it kills do nothing. Only `buff` rules of that talent hear these events, after the kill's
  own rules: their `on` and any `also` are among these events, they take no `weaponTags` or `requires`, every rule on their key is such a buff, and no `whileKey` names it. Without a distance there are none: such rules step aside, their keys read the user's settings, and the result names the talent.
- `simulation.pools` is new on 2026-11-29 (ADR 0048: Aces & Eights' Dead Man's Hand), optional: a list of `{ "talent", "key", "weaponTags",
  "count", "skipAfterGrant", "rolls": [{ "weight", "shots" }], "max", "duration" }`, one a talent, one a build, in driven fights. `key` is a
  selector with only the value true that no trigger, headshot cycle or other pool drives: the pool drives it, in place of the user's setting,
  on while the pool holds. Each landed hit with a weapon carrying one of `weaponTags` (distinct, carried by some weapon) spends one shot if the
  pool holds, after the shot's damage (a shot reads the key as it's fired), then counts one, a headshot two. The count reaching `count` (1 to
  100) rolls one of `rolls` from the fight's own stream by `weight` (each above 0 up to 1, summing to at most 1; the rest adds nothing) and adds
  that `shots` stat's value (read as the fight starts, whole, 0 up to `max`) to the pool, up to `max` (1 to 100), restarting one `duration`
  timer (above 0 up to 600 s) whose end empties it. With `skipAfterGrant` the first count after a grant clears the count without counting, so
  the first grant takes `count` and each later one `count + 1`. The count and the pool hold through swaps, reloads, kills and enemies; each
  fight starts empty. Its key's time on is in the result's trigger uptime.
- `simulation.coverStacks` is new on 2026-11-30 (ADR 0049: Umbra Initiative), optional: a list of `{ "talent", "key", "gainIn", "gain",
  "max", "loss", "spend", "repairPerStack", "openKey" }`, counts stepping with the open cover cycle (`openSeconds`) in driven fights with
  it. `key` is a numeric input, and `openKey` (optional) a selector with only the value true; neither is driven by a trigger, headshot cycle,
  pool, zone mark or other count, nor the cover, and neither can gate a trigger's or skill's `requires`. The fight drives both in place of the
  user's settings. `gainIn` is `cover` or `open`; `gain` and `max` are stats, and `loss`, `spend` and `repairPerStack` optional stats (a loss
  or a spend, not both; a repair only with a spend), all read as the fight starts. Once a second from each phase's start (the first step at
  1 s, none in a shorter stay, a step due at the phase's end included, before the move), in its `gainIn` phase the count gains `gain`, up to
  `max`; in the other it loses `loss` or spends up to `spend`, each stack spent repairing `repairPerStack` of max armor at once under enemy
  fire (at full armor too). `openKey` is on while the player is in the open. The count starts at 0 and holds through swaps, reloads and kills;
  nothing steps while the player is down. In fights without the open cycle the rows step aside, the user's settings stand, and the result
  says so. A row with a repair takes its set's repair out of ADR 0021's step-aside in those fights.
- `simulation.armorPasses` is new on 2026-12-02 (ADR 0050: Future Initiative's Ground Control), optional: a list of `{ "talent", "key",
  "every" }`, one per talent, in a pack that declares the `full_armor` selector. `key` is a selector with only the value true that nothing else drives (no trigger's key or bank, headshot
  cycle, pool, count or zone mark, nor the cover or `full_armor`), and no trigger's or skill's `requires` reads it; `every` is seconds,
  above 0 and up to 60. In driven fights under enemy fire with the talent, passes come every `every` seconds from the fight's start, and
  the key is on from the first pass at or after armor last became full (at its maximum, bonus armor aside) that also comes after the last
  damage to the player: a hit on bonus armor, armor or health, or a status tick, not a hit a raised shield takes whole. A pass at a hit's
  own time restores nothing. Off is an empty value, so a selector's `default` (say `true`, so static results read `full_armor` alone)
  doesn't stand in for it. Without enemy fire every row's key is on throughout; fights under fire without talent triggers, and static and
  preview results, keep the user's setting. `full_armor` itself is built in: on throughout without enemy fire, and at armor's maximum in
  driven fights under it (ADR 0050, stage 3a).
- `simulation.targetCounts` is new on 2026-12-03 (ADR 0051: Aegis's Stoic), optional: a list of `{ "talent", "key", "decoyKey",
  "every", "max", "radius" }`, one per talent. `key` and the optional `decoyKey` are numeric inputs from 0, in whole numbers, up to at
  least `max`, that nothing else drives (no trigger's key or bank, nor a cover count's key); `every` is seconds, above 0 and up to 60;
  `max` from 1 to 100; `radius` metres, above 0 and up to 1000. In driven fights under enemy fire with the talent, the fight writes the
  living enemies within `radius` of the player (each at its own distance; with no fight distance every one), at most `max`, to `key`:
  with several at once those in the group, one at a time the attackers (`enemy_attackers`). It's recounted every `every` seconds from
  the fight's start, and a read takes the count as at the last recount at or before it; a recount at an event's own time counts after
  it. While a Decoy draws the fire, the count goes to `decoyKey` (0 there otherwise) and `key` is 0. Fights under fire without talent
  triggers set `key` to the attackers, at most `max`, and `decoyKey` to 0, once at the start; fights without enemy fire, and static and
  preview results, keep the user's settings.
- `simulation.decoyDraws` is new on 2026-12-04 (ADR 0053: Behind You, In Plain Sight), optional: a list of `{ "talent", "key" }`, one
  per talent. `key` is a selector with only the value `true` that nothing else drives (no trigger's key or bank, headshot cycle, pool,
  cover count, zone mark or armor pass, nor the cover or `full_armor`), and no trigger's or skill's `requires` reads it; talents may
  share a key. In
  driven fights under enemy fire with the talent, each read (each shot or pellet) takes the key on while a Decoy's use runs (the moment
  it's used included; spent by its health, it ends at once) and off otherwise: every enemy targets the player but while a Decoy draws
  the fire. Off is an empty value, so the user's setting doesn't stand in for it. Fights under fire without talent triggers set the key
  off at the start, a Decoy not followed; fights without enemy fire, and static and preview results, keep the user's setting. A skill use
  can't wait on the key.
- `simulation.skillStacks` is new on 2026-12-05 (ADR 0054: Kinetic Momentum), optional: a list of `{ "talent", "key", "slot", "every",
  "max" }`.
  - **Fields:**
    - `slot` is one of the pack's `skillSlots`.
    - `key` is a numeric input from 0, in whole numbers, up to at least `max`. Nothing else drives it: no trigger's key or bank, headshot
      cycle, pool, cover count or target count, and no trigger's or skill's `requires`, distance default or skill use reads it.
    - `every` is seconds, from 0.1 up to 60, and `max` is from 1 to 1000.
  - **Rows:** a talent has at most one row a slot, with a key of its own for each. Rows of different talents may share a key, and then
    count the same slot (a talent and its Perfect, which can't be worn together).
  - **In driven fights with skills and the talent:** each row's count starts at 0, and at each tick, every `every` seconds from the
    fight's start, gains 1, up to `max`, if its slot isn't cooling then.
    - **Cooling:** a skill's slot is cooling while its cooldown runs or starts at that moment, by the fights' own cooldowns (from the use,
      from its end, after `cooldownAfter`, a stocked skill while a charge comes back; a held slot is ready). A shield the fight runs cools
      from its break until it's back. A slot with no skill the fight runs (empty, or its skill stepping aside) never cools.
    - **Clearing:** the count goes to 0 as its slot's cooldown starts, after the read of a use deploying then.
    - **Order:** a tick or clear comes after every other event at its time, but before the weapon's decision then, as the cover clock's
      does.
    - **Down:** while the player is down nothing steps, a clear still lands, and the ticks keep their times.
    - **Reading:** the key is read in place of the user's setting; with shared keys, the higher count.
    - **Results:** report its time above 0 and mean count.
  - **Other fights,** and static and preview results, keep the user's settings, and a fight with the talent but without skills says so.
- `simulation.bonusArmorStacks` is new on 2026-12-07 (ADR 0059: Intimidate), optional: a list of `{ "talent", "key", "every", "max" }`.
  - **Fields:** `key` is a numeric input from 0, in whole numbers, up to at least `max`, that nothing else drives (as a slot count's,
    and no slot count's either); no trigger's or skill's `requires`, distance default or skill use reads it. `every` is seconds, from 0.1
    up to 60, and `max` is from 1 to 1000.
  - **Rows:** one a talent. Rows of different talents may share a key (a talent and its Perfect, which can't be worn together).
  - **In driven fights under enemy fire with the talent:** each row's count starts at 0, and at each tick, every `every` seconds from the
    fight's start, gains 1, up to `max`, if the player has bonus armor then (any grant not yet lapsed, or the state's), and goes to 0
    otherwise or while the player is down. A tick comes after every other event at its time, but before the weapon's decision then, as
    the cover clock's does. The key is read in place of the user's setting; with shared keys, the higher count. Results report its time
    above 0 and mean count.
  - **Other fights,** and static and preview results, keep the user's settings, and a fight with the talent but without enemy fire says
    so.
- `simulation.repairStacks` is new on 2026-12-07 (ADR 0059: Prima Donna), optional: a list of `{ "talent", "key", "start", "every",
  "max" }`.
  - **Fields:** `key` is a numeric input from 0, in whole numbers, up to at least `max`, that nothing else drives (as a bonus armor
    count's, and no bonus armor count's either); no trigger's or skill's `requires`, distance default or skill use reads it. `start` is
    from 0 up to `max`, `every` is seconds, from 0.1 up to 60, and `max` is from 1 to 1000.
  - **Rows:** one a talent, each its own key.
  - **In driven fights under enemy fire with the talent:** each row's count starts at `start`, and at each tick, every `every` seconds
    from the fight's start, gains 1, up to `max`; a tick while the player is down gains nothing. A tick comes after every other event
    at its time, but before the weapon's decision then, as the cover clock's does.
    - **Spending:** each hit taken with damage (an enemy's, or a status's tick) while the talent is in hand (a weapon's talent on the
      weapon in hand, or a gear talent) and the count is 1 or more spends 1. The hit is given back after its own events (`damaged`,
      `armor_break`): what it took from armor and from health, each to its own pool, as a talent's repair (`talent_repair`, sent only
      when something was repaired). What it took from bonus armor isn't given back. A hit that downs the player spends 1 but isn't undone.
    - The key is read in place of the user's setting. Results report its time above 0 and mean count.
  - **Other fights,** and static and preview results, keep the user's settings, and a fight with the talent but without enemy fire says
    so.
- `simulation.skillDamageRepairs` is new on 2026-12-10 (ADR 0066: Refactor's Return to Sender), optional: a list of `{ "talent", "share",
  "every", "bonusArmorCap", "except" }`.
  - **Fields:** `share` is a stat, the share of the damage repaired; `every` is seconds, from 0.1 up to 60; `bonusArmorCap`, optional, is
    a stat, a share of max armor; `except`, optional, lists active skills, each once. One row a talent.
  - **In fights with skills under enemy fire with the talent,** driven or not: the damage the player's skills deal as they hit gathers (an
    impact's on every enemy it reaches, and continuous damage, each cut to what the enemy has left). A status's ticks don't, nor do the
    skills in `except`.
    - **Each tick,** every `every` seconds from the fight's start, repairs `share` of what gathered to armor and clears it. A tick comes
      after every other event at its time (a billionth of a second after, so continuous damage's rounding can't miss it). Damage at a
      tick's moment counts in it. While the player is down the repair is lost. One that repaired anything sends `talent_repair`.
    - **Bonus armor:** with `bonusArmorCap` above 0 and armor full after the repair, the whole repair also becomes bonus armor with no
      end, up to that share of max armor in all the player's bonus armor.
  - **Other fights,** and static and preview results, don't read it.
- `simulation.skillExplosions` is new on 2026-12-11 (ADR 0067: Explosive Delivery), optional: a list of `{ "talent", "agents", "amount",
  "delay", "within", "full", "edge", "beyond", "every", "lockoutSkills", "lockout", "receiverFactor" }`.
  - **Fields:**
    - `agents` is the skills that set it off, as `skillAgents`' are: `{ "skill", "seconds" }`, each skill once, `seconds` the life of
      what's thrown where its use's window isn't it.
    - `amount` is a stat, the damage. `delay` is seconds after the use, from 0 up to 60. `within` is metres, above 0 up to 50.
    - Optional: `full`, the metres within which it's whole (0); `edge`, the share at `within`, from 0 to 1 (1); `beyond`, metres (0); `every`,
      seconds, from 0.5 up to 60 (none); `lockoutSkills`, some of the row's skills, with `lockout`, above 0 and up to 60 seconds.
    - `receiverFactor` is new on 2026-12-23, optional: a stat multiplying the damage on each enemy hit, read as it lands in that enemy's state,
      as a blast's is (its `enemy_target`, so half of explosive damage on Hunters). A value below 0 refuses the fight.
  - **Rows:** one a talent.
  - **In driven fights with skills, with the talent:** each use of a named skill explodes `delay` seconds later, for the `amount` of the state
    it's used in, as the player's own damage (no skill hit; a kill counts as a status's).
    - **Whom it hits:** the enemy being shot as it goes off, in full, and each other living one within `within` metres of it by the fight's
      spacing: in full up to `full` metres, then in a straight line to `edge` at `within`. With nobody being shot, nobody.
    - **No explosion:** from a use with the enemy at `beyond` metres or nearer (with no distance, none is), or from one of `lockoutSkills`
      within `lockout` seconds of the last of them that set one off.
    - **With `every`** it goes off again that often, for the same damage, while the use's agent runs.
  - **Other fights,** and static and preview results, don't read it.
- `simulation.grenades` is new on 2026-12-21 (ADR 0077), optional: a list of `{ "id", "name", "damage", "armorStat", "within", "full", "edge",
  "radiusStat", "fuse", "throw", "ready", "capacity", "capacityStat", "statuses", "leavesOut", "scatter", "receiverFactor" }`.
  - **Fields:**
    - `id` names the grenade, once in the list, for a fight's `grenade` option; `name` is shown in the result.
    - `damage` is a stat, the damage at the centre, read from the state as each throw ends. Optional `armorStat` is a stat adding to the
      burst's armor factor, read as it bursts.
    - `within` is metres, above 0 up to 50. Optional: `full`, the metres within which it's whole, up to `within` (0); `edge`, the share
      at `within`, from 0 to 1 (1); `radiusStat`, a stat widening `within` by (1 + its value), read as the fight starts.
    - `fuse` is seconds from a throw's end to the burst, from 0 up to 60. `throw` is the seconds a throw takes the gun out of action,
      above 0 up to 10. `ready` is the seconds from one throw's start to the next's, at least `throw`, up to 60.
    - `capacity` is the grenades carried, 1 to 20. Optional `capacityStat` is a stat whose whole value adds to it, read as the fight
      starts, up to 20 in all.
    - `statuses` is new on 2026-12-22 (ADR 0078), optional: a list of `{ "status", "duration" }`, each a fight status, once, for seconds
      above 0 up to 60. A row with statuses may leave out `damage`; it then has no `full`, `edge` or `armorStat`.
    - `receiverFactor` is new on 2026-12-23, optional, with a `damage`: a stat multiplying the damage on each enemy hit, as a blast's does. The
      grenade's mini grenades, second hits (`grenadeExtraHits`) and fireworks (`grenadeFireworks`) take it as they land, and its statuses don't.
    - `leavesOut` is new on 2026-12-22 (ADR 0078), optional: text naming what fights leave out of the grenade, shown in the result.
    - `scatter` is new on 2026-12-22 (ADR 0078 stage 7: the cluster grenade), optional, on a row with `damage` and no `statuses`: `{ "off",
      "pieces", "delays" }`. `off` is metres from the enemy to where the grenade lands, 0 (the default) up to 50. `pieces` is 1 to 20 of
      `{ "xFrom", "xTo", "yFrom", "yTo" }`, metres from there, each range upward and within 50. `delays` has one for each piece, seconds
      from 0 up to 10.
  - **Rows:** one a grenade.
  - **In driven fights choosing the grenade** (the `grenade` fight option, none by default; not with a ballistic shield):
    - **The throw:** at the weapon's decision once `ready` has passed since the last throw started and a grenade is left, and the fight's
      condition holds (`grenadeUse`: when ready, after some seconds, or with enough enemies alive), at the enemy being shot. Not behind
      cover, nor while a reload, swap or armor kit is under way, nor when it wouldn't end before the next cover phase or the fight's end.
      The gun is out of action for `throw` seconds; going down stops a throw unspent and uncounted, though the wait for the next runs on.
    - **The burst:** `fuse` seconds after the throw ends, as the player's own damage, with the enemy's damage-taken factors: whole on the
      enemy thrown at, if it's alive. With several enemies at once and a spacing it lands where that enemy stood on the line, so it also
      reaches every other living one within reach of that spot, whether the one thrown at still lives or not, in full up to `full`
      metres, then in a straight line to `edge` at the reach. A kill is settled as a blast's.
    - **Its statuses** (ADR 0078) go on every enemy the burst reaches that's still alive after its damage, whole at any distance, as the
      player's own: `duration` × (1 + Status Effects) × (1 − the enemy's resistance), ticking as a talent's burn or bleed, in the state
      the burst finds. On the enemy being shot (or the dummy) they spread, and are heard as `status_applied`, as a talent's are; on any
      other they're heard by a rule with `anyEnemy`. Without `damage` the burst is no hit and kills nobody, so it brings no second hit
      and gives back no grenade on a kill, and a fireworks row can't name it. A status that comes later than the fuse is a longer `fuse`.
    - **A `scatter`** takes the burst's place: `fuse` seconds after the throw, mini grenades come down around a spot `off` metres from where
      that enemy stood, square to the enemies' line. Each has a spot even over its piece's ranges, the whole pattern turned at random, and
      bursts after one of `delays`, dealt out at random, for `damage` with the row's `full`, `edge` and reach, by the straight distance to
      each living enemy. Without enemies along a line, only the enemy thrown at can be hit. They're drawn on their own random stream. A
      mini is no `grenade_hit` or `grenade_effect`, its kill no `grenade_kill` but a kill as a blast's is; it brings no second hit and gives
      back no grenade on a kill, and a fireworks row can't name the grenade.
    - Talents hear a throw, a hit and a kill as `grenade_throw`, `grenade_hit` and `grenade_kill` (stage 2); `simulation.grenadeRefills`
      gives grenades back and `simulation.grenadeExtraHits` adds second hits (stage 3); `simulation.grenadeFireworks` adds blasts around
      other enemies (stage 4).
  - **Other fights,** and static and preview results, don't read it.
- `simulation.grenadeRefills` and `simulation.grenadeExtraHits` are new on 2026-12-21 (ADR 0077 stage 3: Hoarder, Mad Bomber, One in
  the Hand), optional: lists of `{ "talent", "on", "every", "below", "lockout" }` and `{ "talent", "share", "delay", "most", "key" }`.
  - **Fields of a refill:** `talent` is a talent's id. `on` is `time`, `grenade_throw` or `grenade_kill`. On `time`, `every` is seconds,
    0.1 up to 600, and `below` a count from 1 to 20; neither is allowed on the others. Optional `lockout` is seconds from 0 up to
    600, on a throw or a kill only.
  - **Fields of a second hit:** `talent` is a talent's id. `share` is above 0 up to 10, for each other enemy caught; `delay` seconds from
    0 up to 10. Optional: `most`, the other enemies counted at most, 0 (any) to 50; `key`, a numeric input from 0 that no trigger rule
    drives, one a row.
  - **Rows:** one a talent in each list.
  - **In driven fights throwing a grenade, with the talent selected:**
    - **A refill** gives one grenade back, never above the fight's capacity (one that would is lost). On `time`, `every` seconds after
      the count falls below `below` (from the fight's start if it starts below), and again each `every` seconds while it stays below;
      it stops once the count is back up. On
      `grenade_throw`, as each throw ends, so its own grenade comes back. On `grenade_kill`, for each enemy a grenade kills, as the kill
      is settled. With `lockout`, a throw's or a kill's comes no sooner than that many seconds after the last one that came, a throw's
      counted from its start.
    - **A second hit:** `delay` seconds after a burst that caught more than one enemy, each enemy it caught that's still alive takes
      `share` of what the burst brought it (before armor and the enemy's damage-taken factors, which apply at the second hit) for each
      other enemy caught, up to `most`, as the grenade's damage. It's no `grenade_hit`, and its kill is no `grenade_kill` (nor a
      refill on a kill), from 2026-12-22. With `key`, that setting reads 0 in those fights, in place of the user's.
  - **Other fights,** and static and preview results, don't read them; a second hit's `key` keeps the user's setting there.
- `simulation.grenadeFireworks` is new on 2026-12-21 (ADR 0077 stage 4: Fireworks Show), optional: a list of `{ "talent", "grenades",
  "hits", "others", "within", "delayFrom", "delayTo" }`.
  - **Fields:** `talent` is a talent's id; `grenades` the ids of the grenades it works with, known and each once, at least one. `hits`
    is 1 to 20 and `others` 1 to 10, whole. `within` is metres, above 0 up to 50. `delayFrom` is seconds from 0 up to 10, and `delayTo`
    from `delayFrom` up to 10.
  - **Rows:** one a talent.
  - **In driven fights throwing one of `grenades`, with the talent selected, and several enemies at once with a spacing:** for each of
    the first `hits` enemies a burst catches (nearest the burst first), up to `others` living enemies within `within` metres of where
    it stood that the burst didn't catch, drawn at random, each explode a delay drawn from `delayFrom` to `delayTo` later, if still
    alive: the burst's damage at its centre, over the grenade's own reach and falloff (`within`, `full`, `edge` and `radiusStat` of
    `simulation.grenades`), centred where they stand, on every living enemy near, those the burst caught included, with each one's
    damage-taken factors then and the grenade's armor factor. An enemy already set to explode isn't drawn for another of those caught
    (R275, from 2026-12-22), so each sets off `others` new ones while any are left. Whom and when are drawn on their own
    random stream. It counts as the grenade's damage, but it's no `grenade_hit`, its
    kill is no `grenade_kill` (nor a refill on a kill), and it brings no second hit and no blast of its own.
  - **Other fights,** one enemy at a time included, and static and preview results, don't read it.
- `simulation.hitEchoes` and `simulation.shotRefills` are new on 2026-12-11 (ADR 0068: the Echo and Paradox augments), optional: lists of
  `{ "augment", "chanceStat" }` and `{ "augment", "chanceStat", "rounds" }`.
  - **Fields:** `augment` is a Prototype augment's id; `chanceStat` a stat, read from the weapon in hand's state, from 0 to 1; `rounds` whole,
    from 1 up to 100.
  - **Rows:** one an augment in each list.
  - **In driven fights,** each draws on its own random stream, so the shots draw as they would without it:
    - **A second hit:** each pellet that lands on a living enemy, or the dummy, draws once. A success deals what the pellet dealt again to the
      same enemy, as the player's talent damage (recorded as a talent blast). It isn't a bullet: it fires no hit, can't echo itself, and its kill
      is a kill elsewhere, as a blast's (gear talents hear it; a weapon talent's `kill` doesn't).
    - **Rounds back:** each shot fired, hit or miss, draws once. A success puts `rounds` back as Boomerang's round comes back: before a reload
      is decided, never above the magazine as loaded.
  - **The static estimates** (Echo's in `practical_base_shot_damage`, Paradox's `practical_rounds_returned_per_shot`) refuse a fight that
    doesn't play them. A driven fight plays a chance stat a row reads, and the rounds put back where the refill rows account for all of them
    (each row's `rounds` times its chance).
  - **Other fights** don't read them.
- `simulation.hitCooldownCuts` is new on 2026-12-11 (ADR 0068: the Synesthesia augment), optional: a list of
  `{ "augment", "chanceStat", "seconds" }`, one row an augment, `seconds` above 0 up to 60. In driven fights each pellet that lands on a
  living enemy, or the dummy, draws once on its own stream against the chance, read from the weapon in hand's state; a success takes
  `seconds` off every skill cooldown running, the shield's included, as a `skill_cooldown_seconds` grant does. Talents' cooldowns aren't
  cut. A driven fight with the row doesn't name the augment among those that do nothing; other fights do.
- `simulation.hitStatuses` is new on 2026-12-12 (ADR 0068: the Amalgam augment), optional: a list of
  `{ "augment", "chanceStat", "every", "statuses": [{ "status", "duration" }] }`, one row an augment. `every` is above 0 up to 60 seconds;
  `statuses` has one or more of the fight statuses, each once, each `duration` above 0 up to 60 seconds.
  - **In driven fights,** each pellet that lands on a living enemy, or the dummy, draws once on its own stream against the chance, read from
    the weapon in hand's state, unless the row is waiting.
  - **A success** starts `every` seconds without draws, and puts one of `statuses`, picked evenly, on the enemy as the player's status: for
    its `duration` scaled as the player's statuses are, a running one extended. It ticks the pack's status damage, spreads, and is heard as
    applied, as a talent's does. On the bullet that kills, or where a skill's own status yields it (R63), nothing goes on, but the wait
    still starts.
  - A build carrying the augment ticks the statuses' damage in a driven fight. A driven fight with the row doesn't name the augment among
    those that do nothing; other fights do.
- `simulation.primers` is new on 2026-12-16 (ADR 0071: Geri and Freki), optional: a list of `{ "talent", "damage", "armorShare",
  "armorDamage", "max", "doubleAt", "seconds" }`, one row a talent. The three middle fields are stats; `max` is a whole 1 to 100,
  `doubleAt` a whole 1 up to `max`, and `seconds` above 0 up to 60.
  - **Shoulders:** in driven fights, a weapon whose `damage` is above 0 fires its first magazine from the offensive shoulder. Each of its
    reloads swaps the shoulder, once a round has left since the last swap (so a reload starting over after a revive doesn't swap again).
  - **Primers:** each of its bullets landing on a living enemy adds a primer of the magazine's shoulder to that enemy, up to `max`. Primers
    last until detonated, and an enemy holds one shoulder's. A bullet of the other shoulder first detonates them, after its own damage.
  - **Offensive detonation:** `damage` a primer, as talent damage on that enemy, with no critical hit or headshot, taken as the enemy
    takes damage.
  - **Defensive detonation:** for `seconds`, the player's bullet damage to armor is multiplied by 1 + `armorDamage` a primer, replacing
    any running; under enemy fire the player also gains bonus armor of `armorShare` a primer of their armor.
  - **Doubling:** either doubles (the primers count twice) at `doubleAt` primers or more.
  - **Range:** the stats are read with the weapon in hand's state: `damage` 0 or more, `armorShare` 0 to 1, `armorDamage` 0 to 10;
    outside that the fight is refused (`weapon-stat-invalid`). At a `damage` of 0 the row plays nothing.
  - A driven fight where a weapon's damage is above 0 names the talent and the shoulder assumption. Other fights don't read the row.
- `simulation.markStacks` is new on 2026-12-16 (ADR 0071: Disruptor Rounds), optional: a list of `{ "talent", "active", "max",
  "seconds", "tiers", "reachAt", "within" }`, one row a talent. `active` is a stat; `max` is a whole 1 to 1000 and `seconds` above 0 up
  to 60. `tiers` is at least one `{ "from", "status" }`, each `from` a whole above the last, from 1 up to `max`, with a fight status.
  `reachAt` (a whole 1 up to `max`) and `within` (metres, above 0 up to 100) come together or not at all; a `reachAt` of 0 is none.
  - **Stacks:** in driven fights, each bullet of a weapon whose `active` is above 0 that lands on a living enemy adds a stack, up to
    `max`, and marks that enemy. A skill's own rounds add none. Marks have no timer: they last until the stacks are spent.
  - **Spending:** each deploy of a skill the fight plays, other than a shield, spends the stacks. Each marked living enemy
    takes the status of every tier the stacks reach, for `seconds`, as the player's own: duration factors apply and it ticks. From
    `reachAt` stacks, so does every living enemy within `within` m of a marked one on the spacing line (ADR 0013), a dying one's place
    included. The stacks go to 0 and the marks clear, whether or not anything went on.
  - **A death:** from `reachAt`, a marked enemy's death spends the stacks at once, after its `target_death` rules. An outright kill
    (ADR 0029) doesn't. Without `reachAt`, a death spends nothing.
  - **Range:** `active` is read with the weapon in hand's state, 0 or more; below 0 the fight is refused (`weapon-stat-invalid`). The
    player going down doesn't clear the stacks.
  - A driven fight where a weapon's `active` is above 0 names the talent, and a fight without skills says what's left to spend them.
    Other fights don't read the row.
- `simulation.statusCycles` is new on 2026-12-22 (ADR 0079: Septic Shock), optional: a list of `{ "talent", "pellets", "steps", "key",
  "keyHit", "lastHit", "seconds" }`, one row a talent. `pellets` is a whole 1 to 100, `lastHit` a whole 1 to 1000, `keyHit` a whole 1 up to
  `lastHit`, and `seconds` above 0 up to 60. `steps` is at least one `{ "hit", "status", "base", "scaled" }`, each `hit` a whole above the last,
  from 1 up to `lastHit`, with a fight status (burning, bleeding or poisoned needs its `statusDamage` row), and `base` and `scaled` seconds of 0 or more, together above 0 up to 60.
  - **Counting:** in driven fights, each shot of the talent's weapon that lands at least one pellet on a living enemy, or the dummy, adds one
    to that enemy's count. Each enemy has its own. Only the enemy being shot counts, since fights' shots hit no other.
  - **Statuses:** the shot that brings the count to a step's `hit` puts its status on that enemy, as the player's own (duration factors,
    resistance, ticks, spreads, and talents hearing it), for `base` + `scaled` × the share. The share is the pellets the cycle's **first**
    counted shot landed over `pellets`, 1 at most, for every step.
  - **The end:** each counted shot up to `lastHit` puts the cycle's end `seconds` after it. Later shots don't, and count for nothing. The first
    shot at or after the end starts a new cycle. An enemy's death ends its cycle; a swap or a move to another enemy doesn't.
  - **The key:** a true-only selector of the row's own, which a `takenFactors` row must name and nothing else may drive or read. The enemy holds
    it from after shot `keyHit` to the cycle's end. Its factor is read with the talent's weapon in hand. The user's setting stands only in
    other fights, and in static and preview results. The key's uptime is the enemy being shot's.
  - A driven fight names the talent and its steps. Other fights don't read the row.
- `simulation.damageDelays` is new on 2026-12-22 (ADR 0079: Tenacity), optional: a list of `{ "talent", "seconds", "base", "bodyShot",
  "headshot", "max", "kills", "reloadCut" }`, one row a talent. `seconds` is above 0 up to 60, `kills` a whole 1 to 100, and the rest shares
  from 0 to 1, `max` above 0 and `base` up to it. A fight with two such talents is refused (`damage-delay-conflict`).
  - **The share** starts at `base`. In driven fights, each bullet or pellet of the talent's weapon that lands on a living enemy, or the dummy,
    adds `headshot` or `bodyShot`, up to `max`, whether or not damage is being held. The weapon's reload starting takes `reloadCut` of the share,
    down to `base`. It doesn't fade, and another weapon's shots and reloads don't move it.
  - **Holding:** a headshot kill with the weapon starts `seconds`. Another meanwhile doesn't restart it, and a swap doesn't end it. While it
    runs, the share of each enemy hit's and player status tick's damage, after everything that reduces it, is held back; the rest lands as usual. A tick of a
    talent's own status (`selfStatuses`) isn't.
  - **Kills:** each kill while it runs that gives talents credit, by any means, removes 1 / `kills` of all that's held, up to all of it, later
    damage included. The kill that starts it isn't one.
  - **The end:** what's left lands at once, on bonus armor, armor, then health. Nothing reduces it again and no `takenCuts` row draws on it, but
    it is damage taken otherwise: talents hear it, and it can down the player. The share is `base` again. A down, at any
    time, puts the share at `base` too and drops what's held. What's still held as the fight ends, or would land while a revive's immunity runs,
    doesn't land.
  - It needs enemy fire. The result has `incoming.delayed` (`seconds`, `held`, `removed`, `landed`), `DelayedDamage` events, and a note naming the
    talent. Other fights don't read the row.
- `simulation.shieldImmunities` is new on 2026-12-23 (Vanguard), optional: a list of `{ "talent", "duration", "every" }`, one row a talent.
  `duration` is above 0 up to 600 seconds and `every` from `duration` up to 600. In driven fights with a shield, a raised shield takes no damage
  for `duration` from its raise, at the fight's start or as its cooldown ends, unless the last raise that gave this was under `every` seconds
  before; that one doesn't restart the wait. A hit then takes 0 from the shield: it's in the trace as a `ShieldHit` of 0, and no talent hears it as a
  `shield_hit`. A talent's drain (Symbiosis) takes nothing then either. Hits that miss the shield aren't modeled. The fight names the talent. Other
  fights don't read the row. A fight with two such talents is refused (`shield-immunity-conflict`).
- `simulation.selfStatuses` is new on 2026-12-22 (ADR 0080: Payment in Kind), optional: a list of `{ "talent", "stacks", "status", "delay",
  "seconds", "period", "share" }`, one row a talent. `stacks` is the key of one of the talent's own `stacks` rules, `status` a fight status,
  `delay` 0 to 60, `seconds` above 0 up to 60, `period` 0.05 up to `seconds`, and `share` above 0 up to 1. A fight with two such talents is
  refused (`self-status-conflict`).
  - **The reload:** in driven fights under enemy fire, the talent's weapon finishing a reload with stacks takes `status` off the player, whoever
    put it on, and `delay` seconds later puts it on for `seconds`. The reload's own events come first. A reload with as many stacks as at the
    last one that did this does nothing, until a shot or a finished reload of the weapon finds no stacks. A talent on both weapons keeps a number
    for each.
  - **Its ticks** take `share` of maximum armor for each stack there as it goes on, at once and every `period`, strictly before the end. With no
    stacks left by then, none goes on. Nothing on the player lowers, shortens or holds the ticks back.
  - **What hears it:** the player has the status, for talents that read one. Of the rules on `damaged`, only `lockout` ones hear
    its ticks (R279: Vigilance). To the rest, a `takenCuts` row or a repair of damage taken they aren't damage taken, but they can break armor and down the player, make a skill
    waiting on low armor ready, and count in `statusDamageTaken`. They put off armor regeneration and an `armorPasses` pass as any damage does.
  - While it runs, enemies' hits neither extend a status of the kind nor start one. A down drops the one on its way.
- `simulation.statusCopies` is new on 2026-12-16 (ADR 0071: Rule Them All), optional: a list of `{ "talent", "share", "seconds",
  "statuses" }`, one row a talent. `share` is a stat, `seconds` above 0 up to 60, and `statuses` at least one fight status, each listed
  once.
  - **Keeping a status:** in driven fights under enemy fire, a listed status that an enemy's hit newly puts on the player (not one it
    extends) is kept, whichever weapon is in hand and while the player is down, replacing any kept before. Of two put on by one hit,
    the later row in `enemyStatuses` wins.
  - **Arming:** a reload starting on a weapon whose `share` is above 0 arms that weapon's magazine with the kept status and clears it,
    sized as the reload's events leave the magazine. A reload with nothing kept ends an armed magazine, unless no round has left since it
    armed: a reload starting over after a revive keeps it.
  - **The rounds:** the magazine's first floor(magazine × share) rounds, counted as they leave, hit or miss, each put the status on the
    living enemy they land on for `seconds`, as the player's own: duration factors apply, and it ticks, spreads and is heard as applied.
    Rounds held apart from the magazine (ADR 0043) don't count.
  - **Range:** the share is read with the weapon in hand's state, as the fight starts and as each new state is read, from 0 up to 1;
    outside that the fight is refused (`weapon-stat-invalid`). At 0 the row plays nothing.
  - A driven fight where a weapon's share is above 0 names the talent and what it does, and says so when no enemy fire puts any of the
    row's statuses on the player. Other fights don't read the row.
- `simulation.chargedShots` is new on 2026-12-16 (ADR 0071: Electromagnetic Accelerator), optional: a list of `{ "talent", "bonus",
  "seconds" }`, one row a talent and one a `bonus`. `bonus` is a stat, and `seconds` above 0 up to 20 (the source fires the weapon by itself
  after 20 s).
  - **In driven fights,** a weapon whose `bonus` is above 0 holds each shot for `seconds` after its own cycle (60 / RPM), so its shots come
    that much further apart, and each deals (1 + bonus) times its damage, as falloff scales it: the full charge every time (the owner's
    call). The hold follows every shot, the last before a reload or swap too, so the fight's first shot, and the first after each reload
    or swap, comes at once. Statuses and talent damage a hit starts keep their own.
  - **Range:** the bonus is read with the weapon in hand's state, as the fight starts and as each new state is read, from 0 up to 10;
    outside that the fight is refused (`weapon-stat-invalid`). At 0 the row plays nothing.
  - A driven fight where a weapon's bonus is above 0 names the talent, the hold and the assumption. Other fights don't read the row.
- `simulation.hitResistanceCuts` is new on 2026-12-16 (ADR 0071: Primer Rounds), optional: a list of `{ "talent", "status", "cut",
  "seconds" }`, one row a talent. `status` is a fight status, `cut` a stat, and `seconds` above 0 up to 60.
  - **In driven fights,** each bullet that lands on a living enemy, or the dummy, with the weapon in hand's `cut` above 0, puts the cut on
    that enemy for `seconds` from then, replacing any before it. It goes on after the bullet's own statuses, so they don't take it.
  - **While it holds,** a `status` the player starts on that enemy lasts (1 + cut) times as long, on top of the player's duration factors,
    and so do its refreshes, which extend by the factor it started with (R61). Without a `simulation.statusResistance` row enemies have no resistance
    of their own (ADR 0068), so the cut takes it below 0; with it, the cut comes off theirs (ADR 0075). The cut doesn't lengthen a status already running, a skill's own status, or a copy spread from another
    enemy (scaled where it began).
  - **One row a talent, and one a status:** an enemy holds one cut a status.
  - **Range:** the cut is read with the weapon in hand's state, as the fight starts and as each new state is read, from 0 up to 10;
    outside that the fight is refused (`weapon-stat-invalid`). At 0 the row plays nothing.
  - A driven fight where a weapon's cut is above 0 names the talent and what it does. Other fights don't read the row.
  - **With `simulation.statusResistance`** (ADR 0075) the cut comes off the enemy's own resistance instead, with no floor: a status
    started meanwhile lasts (1 − (resistance − cut)) times as long, after the player's factors, and so does a copy or a spread put on
    that enemy meanwhile.
- `simulation.statusResistance` is new on 2026-12-20 (ADR 0075: enemy status resistance), optional: a list of `{ "status", "stat" }`,
  each `status` a fight status once, each `stat` a declared stat.
  - **Each enemy's resistance** to a status is the stat read with that enemy's target profile: a sequence's profile, else the chosen
    target's (an untargeted fight reads the build's own). Every weapon of a rotation must give a profile the same resistances
    (`target-pool-mismatch`), and a value that isn't finite is refused (`target-invalid`).
  - **In driven fights,** a status the player puts on an enemy lasts its length × (1 − resistance) on it, after the player's own duration
    factors: talents' and gear's statuses, Amalgam's, copies, traps, blasts, marks, and, with no player factors, spreads, pass-ons,
    skills' control statuses and skills' statuses on enemies other than the one being shot (areas, clouds, chains, skill spreads),
    whose given length meets the receiver's resistance too. A refresh, or an unscaled put on a running status, extends by the share
    its status started with (R61). A talent's state that would change a resistance is refused (`buff-timing-unsupported`). 1 or more is immunity; below 0 lengthens the status (no clamp). A status named by no row resists
    nothing.
  - **The floor:** with the row, a status that would last under 0.5 s, by its rule or after resistance, isn't put on; a status rule's
    arming or firing is spent all the same. An immune enemy takes none.
  - **A skill's own status on the enemy being shot** (ADR 0015; from 2026-12-20, in every fight with skills, driven or not): the use
    applies it until its last application, and it then lasts the skill's status window × (1 − resistance, less a cut holding then)
    instead of the whole window (a charge's lengthening past that stays, less the same share); its ticks stop there. If one application
    would last under 0.5 s, or the enemy is immune, that application doesn't go on, and a use none of whose applications go on deals
    nothing; one already on deals until it ends. A status with no window of its own (carried while a skill runs) is kept off only by
    immunity. A resistance below 0 doesn't run it past its schedule. Undriven fights read resistances only with a skill that has a status.
  - Diminishing returns aren't played. A fight where a status met resistance says so. Without the row, enemies resist nothing and
    there's no floor.
- `simulation.takenCuts` is new on 2026-12-12 (ADR 0068: the Quantum augment), optional: a list of `{ "augment", "chanceStat",
  "factor", "duration", "every", "lockout" }`, one row an augment. `factor` is from 0 to 1; `duration` is above 0 up to 60 seconds; `every`
  and `lockout`, optional, are from 0 up to 60 seconds.
  - **In driven fights under enemy fire,** each enemy hit or status tick on the player who isn't down draws once, after it lands, on its own
    stream against the chance, read from the weapon in hand's state, unless the row drew less than `every` seconds before, or its cut is on
    or ended less than `lockout` seconds before.
  - **A success** multiplies the damage the player takes by `factor` for `duration` seconds, after the player's other factors; the damage
    that drew it lands in full. Hits on a deployed shield, and damage while the player is down, don't draw and aren't cut.
  - A driven fight under enemy fire with the row doesn't name the augment among those that do nothing; other fights do.
  - **`factorStat`,** optional since 2026-12-17 (ShadeTech's request with build 6691917, so Quantum's resistance can follow the armor
    cores): a stat that gives the factor in place of `factor`. It is read with the weapon in hand's state at each successful draw, and
    holds for that cut. Outside 0 to 1 the fight is refused (`weapon-stat-invalid`). `factor` is still given, and isn't read.
- `simulation.skillDamageHeals` is new on 2026-12-12 (ADR 0068: the Anomaly augment), optional: a list of `{ "augment", "share",
  "except", "agents", "agentDelay" }`, one row an augment.
  - **Fields:** `share` is a stat, the share of the damage healed, read from the weapon in hand's state as the damage lands. `except` and
    `agents`, optional, list active skills, each once and in one list. `agentDelay` is seconds, from 0 up to 60, and 0 without agents.
  - **In driven fights with skills under enemy fire:** the damage the player's skills deal as they hit (an impact's on every enemy it
    reaches, and continuous damage, each cut to what the enemy has left) heals the player at once by `share`, a billionth of a second after
    it, with the fight's other events then. A status's ticks don't heal, nor does the damage of a skill in `except`.
    - **Armor first,** then health with what's left; a heal past full is lost. Nothing heals a downed player. A heal sets off no event.
    - **An agent's skill,** one in `agents`, heals from `agentDelay` seconds after the first use of either skill made while its agent is
      out, or up to `agentDelay` before it came out; continuous damage across that moment heals for its part after it.
  - **Other fights,** and static and preview results, don't read it. A driven fight with skills under enemy fire and the row doesn't name
    the augment among those that do nothing; other fights do.
- `simulation.swapStacks` is new on 2026-12-07 (ADR 0059: Busy Little Bee), optional: a list of `{ "talent", "key", "max",
  "duration" }`.
  - **Fields:** `key` is a numeric input from 0, in whole numbers, up to at least `max`, that nothing else drives (as a repairing
    count's, and no repairing count's either); no trigger's or skill's `requires`, distance default or skill use reads it. `max` is from
    1 to 1000, and `duration` is seconds, from 0.1 up to 600.
  - **Rows:** one a talent, each its own key.
  - **In driven fights with a weapon rotation against targets, with the talent:** the fight counts the enemies the talent's weapon hits (each landed hit,
    while it's in hand) that it hasn't hit since the count last cleared, up to `max`, while the bonus isn't running.
    - **The bonus:** a swap away from that weapon (at the swap's start, after its events) with a count starts it: `key` holds the count
      for `duration` seconds and is 0 otherwise, and the count clears. Nothing counts while it runs, and a swap then does nothing. Its
      end comes after every other event at its time, but before the weapon's decision then, as the cover clock's does; the count clears
      again then.
    - Only the talent's weapon counts. The source may point the count at the other weapon at a swap away with no count, or at the
      bonus's end with it in hand; the result says so.
    - Results report the key's time above 0 and its mean.
  - **Other fights,** and static and preview results, keep the user's settings, and a fight with the talent but without a weapon
    rotation says so. So does a fight against the dummy, one enemy that never goes, which would hold the count at 1.
- `simulation.swapCycles` is new on 2026-12-07 (ADR 0060: Counter), optional: a list of `{ "talent", "key", "values", "slots",
  "duration", "refill" }`, `refill` optional.
  - **Fields:** `key` is a selector that nothing else drives (no trigger's key or bank, headshot cycle, pool, cover count, zone mark,
    target count, other count, Decoy draw, idle key, skill clock, cover timer, agent key, armor pass, nor the cover or full-armor
    selectors); no trigger's or skill's `requires` or skill use reads it. `values` are 2 to 10 of the selector's values, each once,
    in the order stepped (a value left out is never stepped to). `slots` are 1 to 3 weapon slots, each once. `duration` is seconds, from 0.1 up to 600.
    `refill`, if given, is one of `values`.
  - **Rows:** one a talent, each its own key.
  - **In driven fights with a weapon rotation, with the talent:** the key is unset (an empty value) from the start.
    - **A step:** each swap whose drawn weapon is in one of `slots` (at the swap's start, after its events, so they read the value
      before it) sets the key to the next of `values`, from the first, for `duration` seconds or until the next step. A swap drawing
      another slot neither steps nor ends anything.
    - **Running out:** a step's end leaves the key unset and keeps the cycle's place, so the next step gives the next value. It comes
      after every other event at its time, but before the weapon's decision then, as a swap count's bonus end does. Downs don't move
      the cycle.
    - **The refill:** a step into `refill` fills the drawn weapon, in hand from the swap's start, as a triggered refill does: to its
      magazine then, with the new value, taking back a reload booked for its arrival. It fires no reload event.
    - Results report the key's time in each value, as a cycle's, and its time with any value on.
  - **Other fights,** and static and preview results, keep the user's settings, and a driven fight with the talent but without a weapon
    rotation says so.
- `simulation.takenFactors` is new on 2026-12-07 (ADR 0061 stage 3a: Opportunistic, Veer Override), optional: a list of `{ "key",
  "stat", "armorOnly" }`.
  - **Fields:** `key` is as a status's `takenFactor` key: a true-only selector held only by buffs reset on `target_death` (held on each
    enemy), none `forSkillUsed`; no rule's `whileKey` or `requires`, no blast's `whileKeys` and no zone mark names it. Each row has its
    own key, and no status's `takenFactor` names it. From 2026-12-09 (ADR 0063: Weakest Link) the key may instead be a tier key
    (`tierKeys`) that no trigger holds or gates on, no blast's `whileKeys` names and no zone mark sets; it's held as that row says. From
    2026-12-22 (ADR 0079) it may be a status cycle's key (`statusCycles`).
    `stat` is a stat. `armorOnly` (2026-12-28, ADR 0061 stage 3d: Mosquito Song, Sledgehammer) is optional, false when left out, and
    not for a status's `takenFactor`.
  - **In a fight where a rule drives the key:** the key stays off in the player's state (the user's setting too), so the pack's own
    modifiers on it don't apply there. The factor is the stat, read once with the key on as the fight starts (0 to 100). Every part of
    the player's damage an enemy takes while it holds the key is multiplied by it, read as the damage lands: weapon hits (a redirected
    share takes its receiver's), skill hits on the enemy being shot and a skill's area and extra-target hits (each enemy's own), status
    ticks and talent ticks, blasts and shares. A skill's batch over a stretch (a continuous window, its own status) takes each factor over
    the part of the stretch the enemy holds its key. Factors multiply, with each other and with a status's. A fight refuses a skill use
    waiting for the key (as for a status factor's).
  - **With `armorOnly`** the factor multiplies only what the enemy's armor takes, on top of the hit's own bonus to armor; the part of a
    hit that goes on to health, an enemy without armor and the dummy don't take it. Raising it leaves more of a hit for health when the last
    armor goes, as Damage to Armor does. A share (`shares`) and an echo (`hitEchoes`) copy what a hit dealt, the factor included, and a share
    takes its receiver's own on top, as with the other rows. All else is as above.
  - **A weapon talent's key** (from 2026-12-28) is one mark on the enemy, whichever weapon put it on: it isn't copied per weapon in a
    rotation, it lasts through a swap, and its factor applies once. The stat is read with the talent's weapon in hand; with talents on both
    weapons that hold the key and give different factors, the one furthest from 1. (Before, a fight refused the talent on both weapons.)
    With the talent on both weapons each copy still counts for itself: a `count`, a `noRenew`, an `every` and a `limitStat` don't see the
    other copy's hits. A rule with an `anyKey`, or that another rule's stacks spend, is still refused there.
  - **Other fights** (no rule drives the key), and static and preview results, read the key as set.
- `simulation.roamingMarks` is new on 2026-12-07 (ADR 0061 stage 3c: Agonizing Bite), optional: a list of `{ "talent", "key", "factor",
  "critKey", "near", "far", "critSeconds", "sameDelay", "removeDelay", "retry" }`, one per talent.
  - **Fields:** `talent` is a talent. `key` and `critKey` are two true-only selectors of the row's own that nothing else drives or reads:
    no trigger's key, bank, `anyKey`, `whileKey` or `requires`, no headshot cycle, pool, cover count, armor pass, target count, Decoy draw,
    slot count, armor, repair or swap count, swap cycle, clock, idle key, timer or agent key, no zone mark, blast `whileKeys` or taken
    factor, nor the cover. `factor` is a stat. `near` is above 0 and up to `far`, which is up to 50 m. `critSeconds` and `retry` are
    above 0, `sameDelay` and `removeDelay` from 0, all up to 600 s.
  - **In driven fights with a distance and the talent** (one such talent a build; both weapons share it):
    - **The search** runs `removeDelay` after the start. Two or more living enemies within `near` give a random one of them; otherwise
      the closest within `far` (the first place on a tie). Either way the last marked is skipped while another is in reach. The last
      marked alone waits `sameDelay`, after which it can be marked again (another in reach by then still comes first); nobody in reach
      waits `retry`. The fight's enemies are its group, or one at a time the target (or the dummy), each at its distance; between a kill
      and the next arrival there is nobody. Enemies don't move, so the source's drop beyond 50 m never comes.
    - **The bite:** the player's next bullet hit (each pellet, with either weapon) on the marked enemy consumes the mark. That hit is a
      forced critical hit (head or body as rolled) times the factor: the stat, read once with `key` on and the talent's weapon in hand
      as the fight starts (0 to 100).
    - **The run:** every bullet hit after that shot for `critSeconds` is a forced critical hit, past the cap; `critKey` is on in the
      player's state meanwhile. No mark comes during the run; the search runs as it ends.
    - **Removal:** a reload starting (as it begins: one a rotation books and takes back takes nothing), the marked enemy's death to anything but the consuming hit, or the player going down takes the
      mark off (the run goes on), and the search runs `removeDelay` later; after a down, once up again (or at the run's end).
    - `key` stays off in the player's state (the user's setting too), so the pack's own modifiers on it apply only through the factor.
      Results report `key`'s time on (a mark waiting) and `critKey`'s. A skill use can't wait for either key.
    - Its random picks draw from a stream of their own, so no other fight's draws move.
  - **A driven fight without a distance** steps aside: the keys read the user's settings, and the result names the talent. Other fights,
    and static and preview results, read the keys as set.
- `simulation.targetTiers` and `simulation.tierKeys` are new on 2026-12-09 (ADR 0063: High Priority Target, Weakest Link), optional.
  - **`targetTiers`:** a list of `{ "profile", "tiers": [{ "tier", "share" }] }`, each an `enemy_target` profile above 0, once. Its tiers
    are 1 (ranking highest) to 3, once each, with shares above 0 summing to 1: one tier of share 1, or a mixed profile's shares of its
    declarations, summing to 1 within 0.005 (the source's rounded percentages).
  - **`tierKeys`:** a list of `{ "talent", "key", "pick" }`, one per talent, needing `targetTiers`. `key` is a true-only selector that
    nothing else drives (no trigger's key, bank or `anyKey`, cycle, pool, count, armor pass, Decoy draw, idle key, timer, agent key, clock,
    swap cycle, zone mark, roaming mark or status factor, nor the cover or full armor). `pick` is `highest` or `lowest`. Talents may share
    a key (a talent and its Perfect), and then its pick.
  - **In driven fights with the talent:** each enemy holds a tier: its profile's (the fight's sequence, else its chosen target), or for a
    mixed profile a draw from the shares, made in the fight's order on a stream of its own, so no other draws move (driven fights are
    random; without a roll the largest share would stand, the higher tier on a tie). An enemy of no profile ties with every other. The key is held by each living enemy of the
    group whose tier is the highest (`highest`) or lowest (`lowest`) among the group's living enemies; ties all hold it. It moves at once
    at each arrival and death (the source re-ranks on a 1 s timer). One enemy at a time, or the dummy, the one enemy holds every key
    throughout, and needs no tier. With several at once, an enemy of a profile with no tier row is refused (`trigger-unsupported`).
  - **Reading it:** the player's state reads the key as the enemy being shot holds it (between a kill and the next arrival, the arriving
    one's), so a shot's modifiers on it apply to that enemy. A blast on other enemies reads the shot's state, as other keys of the enemy
    shot do; whether a bonus belongs on projectiles alone is the rows' choice of stat. A key a `takenFactors` row names (Weakest Link) is
    kept off in the player's state instead, and its factor multiplies all the player's damage to each enemy holding it, read as the
    damage lands (a skill's batch over a stretch reads it as it stands, since it moves only at arrivals and deaths). A skill use can't
    wait for a tier key, nor may one gate a rule's or a skill's `requires`, read once as the fight starts. The result notes that the
    setting gives way.
  - **Other fights** (without talent triggers), and static and preview results, read the keys as set.
- `simulation.skillsIdle` is new on 2026-12-06 (ADR 0056: Streamline), optional: a list of `{ "talent", "key" }`, one per talent.
  - **The key** is a selector with only the value `true` that nothing else drives: no trigger's key or bank, headshot cycle, pool, cover
    count, zone mark, armor pass, target count, slot count or Decoy draw, nor the cover or `full_armor`. No trigger's or skill's
    `requires` reads it, and a skill use can't wait on it. Talents may share a key.
  - **In driven fights with skills and the talent,** each read (each shot or pellet) takes the key on while no skill is busy, and off
    otherwise. Off is an empty value, so the user's setting doesn't stand in for it.
    - **Busy:** a slot's use is out, or its cooldown runs or starts at that moment, by the fights' own cooldowns (a stocked skill while a
      charge comes back; a held slot is ready). A shield the fight runs is busy throughout, up or cooling.
    - **Never busy:** a slot with no skill the fight runs (empty, or its skill stepping aside).
    - **Results** report the key's time on, measured at the fight's reads and deploys, with time the player is down left out.
  - **Driven fights without skills,** other fights, and static and preview results keep the user's setting. A driven fight with the
    talent but without skills says so.
- `simulation.skillClocks` is new on 2026-12-06 (ADR 0056: Alternating Current), optional: a list of `{ "talent", "key", "every",
  "max", "hold", "slots" }`, one per talent.
  - **Fields:**
    - `key` is a numeric input from 0, in whole numbers, up to at least `max`, of its own. Nothing else drives it: no trigger's key or
      bank, headshot cycle, pool, cover count, target count or slot count, and no trigger's or skill's `requires`, distance default or
      skill use reads it.
    - `slots` is two different skill slots of the pack's `skillSlots`; the first starts.
    - `every` is seconds, from 0.1 up to 60; `max` is from 1 to 1000; `hold` is seconds, whole steps of `every`, from one step up to
      600.
  - **The clock,** from the fight's start, whatever the skills do and while the player is down:
    - the first slot gains 1 every `every` seconds up to `max` (reached at `max` x `every`), holds it for `hold` seconds from then, loses
      1 every `every` seconds to 0, and stays at 0 to the period's end. The period is 2 x (`max` x `every` + `hold` - `every`);
    - the second slot runs half a period behind, at 0 until then. Together they hold `max` once the first reaches it;
    - with only one of the two slots holding a skill (an empty slot; a skill stepping aside still holds it), that skill keeps `max` once
      reached.
  - **In driven fights with skills and the talent,** a slot's skill reads its own count as `key` at its reads (each use's deploy, or a
    live rate's batch); the player's state reads 0. Results report each slot's count, as `key@slot`, for slots holding a skill: its
    time above 0 and its mean.
  - **Driven fights without skills,** other fights, and static and preview results keep the user's setting. A driven fight with the
    talent but without skills says so.
- `simulation.coverTimers` is new on 2026-12-06 (ADR 0057: Overwatch), optional: a list of `{ "talent", "key", "after", "linger" }`,
  one per talent.
  - **Fields:**
    - `key` is a selector with only the value `true` that nothing else drives: no trigger's key or bank, headshot cycle, pool, cover
      count, zone mark, armor pass, target count, slot count, Decoy draw, idle key or clock, nor the cover or `full_armor`. No trigger's
      or skill's `requires` reads it, and a skill use can't wait on it. Talents may share a key (Overwatch and its Perfect).
    - `after` is seconds in cover, above 0 and up to 600; `linger` is seconds out of cover before the timer resets, from 0 up to 60.
      Rows sharing a key share their `linger`.
  - **In driven fights with the talent,** each read of the fight's state (each shot or pellet, and each skill's) takes the key on once
    the player has been in cover for `after` seconds, and off `linger` seconds after leaving it. Off is an empty value, so the user's
    setting doesn't stand in for it.
    - **The open variant** (ADR 0049): each stay behind cover starts the timer from 0, the fight's first at 0 s. A stay at least
      `after` long turns the key on from `after` into it until `linger` into the open phase after it. Times in the open shorter than
      `linger` never reset it, so the fight is in cover throughout.
    - **The peek cycle** is in cover throughout (peeking counts), and so is a fight without a cycle with the user's `in_cover` on: the
      key is on from `after`.
    - **Without a cycle and with `in_cover` off,** it's never on.
    - **Down:** the key is off while the player is down, and getting up (a revive, ADR 0037) starts the timer from 0: in cover
      throughout, on `after` seconds later; in the open variant, from the stay they got up in, or the next if they got up in the open.
    - **Results** report the key's time on to the fight's end or the player's death, without the time down; with shared keys, the
      longer.
  - **Fights without talent triggers,** and static and preview results, keep the user's setting.
- `simulation.skillAgents` is new on 2026-12-06 (ADR 0056: Overclock), optional: a list of `{ "talent", "key", "linger", "cut",
  "agents" }`, one per talent.
  - **Fields:**
    - `key` is a selector with only the value `true` that nothing else drives: no trigger's key or bank, headshot cycle, pool, cover
      count, zone mark, armor pass, target count, slot count, Decoy draw, idle key, clock or cover timer, nor the cover or `full_armor`.
      No trigger's or skill's `requires` reads it, and a skill use can't wait on it. Talents may share a key (Overclock and its Perfect).
    - `linger` is seconds the key stays on after the last agent ends, from 0 up to 60; `cut` is seconds off each running cooldown each
      second an agent runs, above 0 and up to 60. It is optional from 2026-12-29 (for Companion and Bond): without it the row only
      drives its key, and no second passes for it.
    - `agents` is a list of `{ "skill", "seconds" }`, at least one, each a known active skill named once. `seconds` is optional: an
      agent's life from its use's effects' start, above 0 and up to 600, for skills whose window isn't it; without it, the use's window
      (a turret's time out), or for a use with no window whose cooldown runs from its end, to that end (from 2026-12-14, ADR 0070:
      the Bombardier Drone's run, its last drop plus its `endDelay`). A use ended early (its repairs or health spent, or a revive) ends
      its agent then.
  - **In driven fights with skills and the talent:**
    - **The key:** each read of the fight's state takes it on while an agent of the build's runs, and for `linger` seconds after one
      ends; off is an empty value. Each slot has one agent, its last use's, so a new use ends the one before. A skill stepping
      aside in fights has none.
    - **The cut:** at each whole second an agent of the row's runs, `cut` seconds come off each skill cooldown running then, a stocked
      skill's charge coming back included. Not a use still out, whose cooldown hasn't started, nor one starting at that moment, nor
      the shield's. No second passes while the player is down, so nothing is cut then.
    - **Results** report the key's time on, from the agents' lives and the linger, to the fight's end or the player's death.
  - **Driven fights without skills,** other fights, and static and preview results keep the user's setting. A driven fight with the
    talent but without skills says so.
- `whileAnyNewlyOn` is new on 2026-12-05 (ADR 0055: Galvanize), optional: a list of distinct known statuses (not `any`), on a `buff` on
  `status_applied` with no `also`, `whileStatus` or `whileNewlyOn`. The buff gains only when one of them is among the statuses that
  application newly put on the enemy being shot, from any source:
  - the player's bullet or second;
  - an `applyNow` roll (ADR 0046);
  - a skill's control status on the enemy it reaches;
  - a skill's own burn, bleed or poison, as its batch starts it.

  A refresh isn't an application, and other enemies' statuses send nothing. A skill's own status waiting behind a talent's run of the
  same status (R63) counts as it takes over, though the enemy held that status throughout. `whileNewlyOn` keeps hearing only the bullet's and second's
  own statuses. `within` gates it on the fight's distance as on any event.
- `simulation.headshotCycles` is new on 2026-11-17 (ADR 0021: Hotshot's Headache), optional: a list of `{ "talent", "weaponTag",
  "key", "repair", "bonusArmorCap", "allowance", "killFrom" }`, one per talent. `weaponTag` is a tag some weapon carries; `key` a
  selector with only `true` that no trigger drives; `repair`, `bonusArmorCap` and `allowance` stats, read as the fight starts;
  `killFrom` from 1 to 100. In driven fights with the talent, each shot with a weapon carrying the tag counts: a headshot adds 1,
  and from `killFrom` on only a headshot that kills does; any other shot with it is a miss, which sends the count back to 0 unless
  the `allowance` (misses per cycle) forgives it. A weapon swap starts the cycle again. On the new count: at 1, `key` is on until
  the next headshot with any weapon has landed; at 2, `repair` of max armor is repaired, or at full armor added as lasting bonus
  armor (no expiry; spent after timed grants and before the state's) while bonus armor is below `bonusArmorCap` of max armor; at 3,
  the magazine is refilled; past 3, all three. The `repair` stat and stats whose formulas read it count as modelled under enemy
  fire. Without enemy fire the armor step does nothing.
- `armorKit.abilities` and `armorKit.instant` are new on 2026-11-17 (ADR 0021: Hackstep Protocol), optional.
  - `abilities` is a list of `{ "talent", "cooldown" }`: a talent in `replacedByTalents`, once, whose ability is the
    build's kit, and a stat giving its cooldown in seconds, read as the fight starts (above 0, up to 600). In a fight with
    `armorKits` and the talent active, the ability is used, as a kit is, when armor is below the kit threshold at the
    weapon's next decision: at once, with no use time and no wait for cover, whenever its cooldown is ready, which it is at
    the start, with no count. It fires the new event `kit_ability`, not `armor_kit`; rules on it make the ability's repair and
    bonus armor. Its repair stats count as modelled.
  - `instant` is `{ "repair", "cooldown" }`: the instant kit, a share of max armor above 0 up to 1 at once, and its own
    cooldown from 0 to 600 s. With an ability it's used while the ability cools and armor is below the
    threshold: a kit from those carried, which fires `armor_kit`. Without `instant` the carried kits go unused there. Since
    2026-12-30 a fight can also choose instant kits (`instantKits`), which needs `instant` and no ability.
- The event `hit_pellet` is new on 2026-11-03. It fires once for each pellet that lands on a
  living target, right after the shot's single `hit`, with the same reach as `crit_pellet`;
  a status may apply on it. A talent counting pellets, such as Afterburn on a shotgun, reads
  it instead of `hit`.
- The event `pair_hit` is new on 2026-12-08 (ADR 0062: Binary Trigger). Each weapon's shots in a
  fight count from 1, hit or miss, through reloads and swaps (a shotgun's shot is one, whatever its
  pellets): odd ones are pulls, even ones releases. A release that lands on the enemy its pull
  landed on, the pull not having killed it, fires `pair_hit`, after the shot's `headshot` or
  `body_hit` and before its kill events. It's a weapon event, so weapon tags filter it as they do
  `hit`. A talent's damage may start on it; a blast or a status's `applyOnHit` may not.
- From 2026-11-03 a rule may name a set talent that no item's talent slot offers, such as Apex
  Engine. A fight selects it, as a gear talent, once its set's top bonus applies; set-piece
  credit counts. A set talent an item offers is selected through that item, as before. Such a
  talent's own `modifiers` don't apply, since it isn't in the build, and `has_talent` doesn't
  see it: its effect goes on the set's top bonus row, reading the rule's key.
- The event `target_death` is new on 2026-11-02 (R41), for `buff`, `stacks`, `ready` and
  `lockout` rules only. It fires when the current target dies, however it died (weapon,
  skill, status or talent damage), after that death's kill events. It reaches every
  talent in the fight, the weapon not in hand included, and weapon tags don't filter it.
  A rule read through `whileKey` is read as it stood before the death. So Doctor Home is:
  - a mark: a `buff` on `hit` for 5 s with `consumeOn: "target_death"`, so it clears
    with its target;
  - a kit: a `buff` on `target_death` with `whileKey` on the mark and `grant:
    "armor_repair"` 0.5.

  A buff restarts its timer each time it fires, so the mark needs no `refresh`. ShadeTech
  proposed dropping the kit as a pickup; it stays instant here, as the planner's Doctor
  Home code has it, since pickup timing is a simulation assumption.
- `skills` are v1's `simSkills`. Every field is kept, and output names refer to
  preview output ids. From 2026-11-04 a rule may be an `impact` and a `cooldown` alone (R15), for
  a skill that hits once per use. A `rate` or `status` still needs a `window`, and a `window` needs
  one of them.
- The rules the v1 validator checked for each kind still apply, and the schema
  states them explicitly. For example, `stacks` needs a numeric-input key and
  `max ≥ 1`.
- `statusDamage` is new in v2 (2026-10-30) and optional; the writer omits it when
  empty. Each entry is the damage a target takes while it has a status:
  `{ "status": "burning", "tick": "<stat id>", "period": 0.5, "tickOnApply": false }`.
  - `status` is `burning` or `bleeding`, at most one entry each.
  - `tick` is a declared stat; its resolved value is the damage of one tick, so
    the pack's formula holds any level, group or Status Effects scaling.
  - `period` is the seconds between ticks, from 0.01 to 60.
  - `armorBonus` (new on 2026-11-04, R20, optional) is a stat added to the ticks' armor factor, read at
    each tick with the weapon in hand, so armor takes the bonus and health doesn't. Unset, ticks
    take no bonus. `simulation.skills` has `rateRead`, on a rule with a `rate`: `live` re-reads the rate at each batch, as a running
    skill that follows the player's state does, and unset holds what the use deployed with (ADR 0012). From 2026-11-21 (ADR 0031)
    it may also go on a repair rule (`repair`): `live` reads each repair's amount, or a cloud's, at the check that makes it. It also has the same as `rateArmorBonus`, on a rule with a `rate`; an
    impact takes none. A negative or non-finite value refuses the fight.
  - `tickOnApply` (default false) adds a tick at the moment of each new
    application; otherwise the first tick lands one period after it.
  - How long a status lasts still comes from the `status` trigger that applies it.
  - `durationBonus` (new on 2026-11-26, ADR 0043, optional) is a stat added inside this status's
    duration factor: `(1 + status_effects + bonus)` in place of `(1 + status_effects)`, read from the
    weapon in hand, as the source's `Bleed_Duration_Final` holds Trauma Specialist's
    `Bleed_Duration_Mod_Bonus` beside Status Effects. It reaches every application that scales by
    that factor: talents' and weapons' `status` rules, and blasts and spreads that scale. A running
    status keeps the factor it started with. Skills' own statuses don't read it, since their
    durations are stats of their own. A value leaving the factor at 0 or below refuses the fight.
- `talentDamage` is new on 2026-11-02 and optional; the writer omits it when empty.
  Each entry is a talent's own damage over time, separate from the statuses' (R38:
  Toxic Delivery):
  `{ "talent": "<talent id>", "on": "status_applied", "total": "<stat id>", "duration": 10, "period": 0.5 }`.
  - `talent` is a declared talent, at most one entry each; `on` is a simulator event.
  - `total` is a declared stat; its resolved value when the debuff starts is the whole
    debuff's damage, split into equal ticks.
  - `period` is from 0.01 to 60 seconds and must divide `duration` (above 0, up to
    600) into whole ticks; the first tick lands one period after the start and the last
    at the end of the duration.
  - The event starts one debuff on the current living target. While it runs, the event
    neither restarts it nor starts a second one; a new target starts without it.
  - `maxStacks` (new on 2026-11-08, optional, 1 to 100, default 1; P13: Plague of the
    Outcasts) lets the event start another debuff while fewer than that many run on the
    target. Each runs its own schedule from its own start, with the total read when it
    starts; ties tick in the order they started. At the cap the event does nothing, and the
    running ones keep their schedules. A dead target's debuffs end with it. The writer
    omits the default.
  - `everyEnemy` (new on 2026-12-21, optional, `true`; ADR 0076 stage 3: Afterburn) starts
    the debuff on the event on every other living enemy too, at any range, where that enemy
    holds live stacks of a `stacks` rule of the talent held on each enemy (a `target_death`
    reset or consume) that the event resets. Its total is the enemy being shot's, read from the
    state the event found, with only those stacks taken from that enemy (one damage value, R270),
    and those stacks go, as the enemy being shot's do. The talent needs such a rule. Driven
    fights only; the writer omits `false`.

## 6. presentation.json

This is read by the desktop app, never by the calculation engine.

```json
{
  "theme": { "variant": "dark", "colors": { "primary": "#FF8A24", "…": "…" } },
  "layout": { "slotGroups": [ … ], "headline": [ … ], "summary": [ … ],
              "assumptionSections": [ … ], "attributeCategories": [ … ], "rarities": [ … ],
              "prototype": { "name": "Prototype", "color": "#AD78F1" } },
  "icons": { "slots": { "mask": "slot_mask" }, "talents": { }, "skills": { }, "specializations": { }, "nodes": { } },
  "specializationImages": { "demolitionist": "…" },
  "itemArt": { "primary_weapon_acr": { "image": "…", "icon": "…" } },
  "artwork": { "sources": [ … ], "assets": [ … ] }
}
```

- The layout, theme and artwork registry keep their v1 structure, with two
  changes:
  - `weaponContextKey` is removed, because the active weapon is built in.
  - Colours must be `#RRGGBB` or `#RRGGBBAA`, with the pattern anchored at both
    ends.
- Icon and image references that v1 kept on the game objects are collected here,
  keyed by the object's id.
- `layout.prototype` is new on 2026-11-08 (R74), optional: Prototype quality's `name` and
  `color`, beside `rarities`. Prototype is a build choice, not an item tag, so it has no tags.
  The desktop shows a Prototype item in this colour in place of its rarity's; without it, in
  the app's own `#A35CFF`. The name must not be blank and the colour follows the rule above.

## 7. share-codes.json

Share codes v1–v12 store some values by **position** in the v1 pack's arrays. In
Division 2, the meaningful one is the equipment array, in v1 slot order. To decode
existing codes, the pack records the v1 order once:

```json
{ "legacyOrder": { "slots": ["mask", "chest", "backpack", "gloves", "holster", "knees",
                             "primary_weapon", "secondary_weapon", "sidearm"],
                   "stats": [], "scenarios": [], "passiveSkills": [] } }
```

- These lists never change, even if `rules.json` is later reordered.
- New share codes use a new version that refers to everything by id, so they
  don't depend on any order.

## 8. Validation

The app validates in two stages. Both report errors with the app's own codes and
wording, and the pack is rejected if either stage fails.

1. **Structure (JSON Schema).** This checks types, required properties, unknown
   properties, value lists, id patterns, number ranges and string formats. The
   data project should run the same schema before delivering.
2. **Meaning (in the app):**
   - every reference resolves: stats, attributes, mods, talents, items, sets,
     slots, templates, selectors, numeric inputs, curves, skills, budgets, nodes,
     preview outputs and asset ids
   - ids are unique
   - curves are sorted
   - there are no cycles in stat formulas, budget parents or node prerequisites
   - every expression parses, refers only to identifiers in its scope, and uses
     literal first arguments where required
   - weapon stats are applied only through `weapon` blocks (no `weapon_slot`
     gates remain in modifiers)
   - `whileHolstered` appears only on talents that can sit on weapons
   - `requires` values are among the selector's declared values
   - the per-kind simulator rules hold
   - the manifest's hashes match

The data project gets a command-line validator from this repository, so it can
check a delivery without the desktop app.

## v1 → v2 mapping

This mapping is the converter's specification. It also lists the checks the
converter must make, so that nothing is lost unnoticed.

| v1 | v2 | Converter checks |
| --- | --- | --- |
| `schemaVersion`, `id`, `name`, `version`, `gameVersion`, `description` | `manifest.json` | — |
| `progression` | `rules.level` = `maxLevel` | `startingLevel == maxLevel`, and no points per level |
| `stats[]` with `kind: derived` | `rules.stats[]` without `kind` | no `primary` stats |
| `item.occupies` | `item.slot` | exactly one slot |
| `item.effectsRequireContext {weapon_slot: S}` | implicit: the item is a weapon and S is its own slot | S equals the item's `slot`, and that slot is marked `weapon` |
| weapon `override` modifiers with `requiresContext {weapon_slot: S}` | `item.weapon` block | one override per stat, all gated on the item's own slot |
| other modifiers gated on the item's own slot | the same modifier without `requires` | gated slot equals the item's own slot |
| `requiresContext` on any other key | `requires` | key declared as a selector, value among its values |
| `item.attributeSlots`, `modSlots`, `talentSlots`, `upgrade` | template references, deduplicated by structural equality | expanding the template reproduces the v1 definition exactly |
| `attribute.op` | removed | always `flat` |
| `attribute.prototypeMax`, `prototypeMin` | `attribute.prototype {max, min}` | — |
| `mod.rollAttributeId` | `mod.rollAttribute` | — |
| `activeSkillSlots`, `activeSkills` | `skillSlots`, `skills` | — |
| `simTriggers`, `simSkills` | `simulation.triggers`, `simulation.skills` | — |
| `layout`, `theme`, `artwork`, all `icon`, `image` and `artwork` fields | `presentation.json` | every asset reference resolves |
| `skills` (passive), `scenarios`, `requirements`, `bucket`, `inc`, `tier` | removed | empty, or not used, in Division 2 |
| slot order | `share-codes.json legacyOrder.slots` | equals the v1 `slots` order |

Undeclared v1 context keys become `selectors`. Their names, sections and
descriptions come from the data project; until then the converter generates
placeholders from the key and its observed values.

## Implementation notes (2026-10-25)

The reader (`Core/Packs/PackReader`, `Wire/`) and the validator
(`Core/Packs/PackValidator*`) settle details this document left open. Until
JSON Schema files are published, the code is the reference.

- **Required properties.**
  - Manifest: `schemaVersion`, `id`, `name`, `version`, `gameVersion`,
    `capabilities` and `files`.
  - rules.json: `level`, `stats`, `slots` and `items`.
  - Numeric inputs: `min`, `max` and `default`; `step` defaults to 1.
  - Build outputs: `format`. Attribute, preview-output and skill-mod formats
    default to `decimal`.
  - Simulator triggers: `talent`, `key` and `kind`. A trigger's `talent` may name a specialization node, and its rule runs while
    that node is active, reacting as gear does. The node carries the effect, as a modifier reading the rule's key.
  - `share-codes.json`: `legacyOrder.slots`.
- **Manifest and capabilities.**
  - `files` may only name the four JSON files and `provenance.md`, so a manifest
    can't point the loader anywhere else.
  - An unknown capability stops loading. A feature that is used but not declared
    produces a warning.
- **Diagnostic paths.**
  - Reader paths take the form `rules.json:$.items[0].slot`.
  - Validator paths use the rules.json names (`skills`, `skillSlots`,
    `numericInputs`, `simulation.*`, `presentation.*`, `shareCodes.*`).
- **Ally-effect expressions** may use stats, curves and numeric functions only. A
  giver's effects are evaluated without tags, talents or context values.
- **Template names** come from the first item that uses the template:
  `<slot>_<n>`, counted per slot and template kind.
- **Artwork.** When `assets/` is present, the loader checks `assetsSha256` and
  every registered artwork file; a missing or altered file is an error. A
  distribution that leaves `assets/` out can add `artwork-withheld.json`
  (`{"assetsSha256": "…"}`, the manifest's digest) beside the pack files. Without
  `assets/`, and with that marker naming the manifest's digest, the pack loads with
  its artwork withheld and the app draws its own symbols. The marker is not a pack
  file: the manifest never lists it. The release ships the adopted pack's artwork,
  which is original MIT art (R34), so it doesn't use the marker.

## Open items

1. **Selector metadata.** For each of the 111 selectors, the data project
   supplies display names, sections and descriptions. This information exists
   today only in the v1 app's UI code.
2. **Breakdown for weapon base stats.** The first phase reports them exactly as v1
   did. A clearer "weapon base" breakdown is a later, recorded change.
3. **Build-document format.** Decided in
   [ADR 0002](adr/0002-retire-go-compatibility.md): a C# document schema v2
   without allocations, scenarios or passive skills. Document v1 is read only by
   the one-time importer. The v2 document is specified together with the
   application layer.


### Runtime input and JSON limits

Prototype `normalizeInput` reads the validated numeric assumption:
exactly 1 normalizes, including a declared default of 1. An invalid supplied value
reports `context-value-invalid` and uses the declared default, consistently with
other numeric inputs. It never reads or separately parses the raw context string.

- `simulation.blasts` is new on 2026-11-09 (ADR 0013), optional: a talent's blast on other enemies. Each entry has
  `talent`, `on` (an event about an enemy, not `second` or `target_death`), `amount` (a stat: the damage to each enemy
  reached, read as talent damage totals are) and `within` (metres, above 0 up to 50). On its event, from the talent in
  hand or on gear, each living enemy in the group within `within` of the enemy the event is about (a kill's victim, a
  hit's target) takes `amount` on its own pools, as talent damage. Enemies stand on a line by the fight's `enemySpacing`;
  without it, or with one enemy at a time, a blast finds nobody and the result names the talent. A waiting enemy is made
  when a blast first reaches it, and a kill by a blast counts as a status kill does: `kill` to gear talents,
  `target_death` to all. One blast per talent and event. From 2026-11-09 a blast may also take `status` (one of the
  statuses status rules know) and `statusDuration` (seconds, above 0 up to 600), both or neither: each enemy it reaches
  and leaves alive gets that status for that long, scaled by the player's status duration as their own statuses are, or
  a running one extended. A damaging status ticks there by its `statusDamage` row, whoever the player is shooting. It's
  no `status_applied` event, which stays the enemy being shot's. From 2026-11-09 a blast may also take `mark`, the key
  of a `stacks` rule of the same talent cleared at `target_death` (`resetOn` or `consumeOn`), so held per enemy, with no
  `pool` or `bank`: each enemy it reaches and leaves alive gains the rule's stacks as its own gains would, read when the
  player shoots that enemy (Unnerve's marks), with an `EnemyMarked` event. A rule a blast marks may have no `on`,
  gaining by marks alone. With the talent on both rotated weapons, each weapon's copy holds its own marks. `amount` is
  optional then; a blast needs at least one of `amount`, `status` and `mark`. From 2026-11-25 (ADR 0039: Overwhelming Force) a blast may
  name `withinStat`, a declared stat, in place of `within`: its value in metres at the fight's start, above 0 up to 50. It may also take
  (all 2026-11-25, ADR 0039: Apex Predator's disorient) `targetWithin`, up to 50: only an event whose enemy is that near the player, by the fight's
  distance, sets it off, so in a fight without a distance nothing does and the result names its talent (not with `mark`); `weaponOnly` (true): only an event with a
  weapon behind it does, not a skill's, status's or talent's kill, and not on a skill event; and `fixedDuration` (true), with a status: its
  `statusDuration` isn't scaled by the player's Status Effects.

- `simulation.spreads` is new on 2026-11-09 (ADR 0013), optional: a talent's status spread. Each entry has `talent`,
  `within` (metres, above 0 up to 50) and `every` (seconds, 0 to 600; default 0). When a talent's status newly goes on
  the enemy being shot (a refresh isn't one), the same status goes on each living enemy in the group within `within` of
  it, for what's left of its duration, unscaled again. The spread then waits `every` seconds; the wait starts only when it
  reached someone. A spread status sets off no other, and no `status_applied`. A skill's own status doesn't spread,
  unless the entry has `skillStatuses: true` (2026-11-13, ADR 0015). Then a skill's own burn or bleed newly on the enemy
  being shot spreads too: at its first application there, or when it deals again after a talent's ends. It goes on as the
  player's status for what's left of it, up to one application (the skill's `statusWindow`, or what the use gave it without
  one). It carries the skill's own damage per second (its `statusRate`, as it went on there; R105), or ticks at the player's
  `statusDamage` rate where the skill's status has no rate of its own. The spread's one `every` covers both kinds; at the same moment a
  talent's own spread goes first. `skillStatuses` needs `statusDamage` rows for both burning and bleeding.
  Enemies stand on the line `enemySpacing` sets; without it the spread finds nobody, and the result names the talent.
  One spread per talent.
  A spread takes `fromSkill`, `withinStat` and `repeat` (new on 2026-11-29, ADR 0047: Ortiz: Exuro's Chain Combustion): a chain from one
  skill's own burn or bleed, in place of the talent's statuses. `fromSkill` names a skill whose fight row applies burning or bleeding with a `statusRate`, whose
  `statusDamage` row the copies tick by;
  `withinStat` (in place of `within`, which is then 0) is a stat read as the fight starts for the reach, clamped to 50 m, nobody at 0;
  `repeat` (0.1 to 60 s) is how often it reaches again. While the enemy shot holds that skill's own status (as a `fromSkill` observer
  reads it: the skill's own, dealing), as it newly goes on and then every `repeat`, read at the skill's ticks, each living enemy in reach
  not carrying the status takes it as the player's, for one full application at the skill's rate. Its copies set nothing off, and a
  copy on an enemy makes the skill's own wait there (R63). It takes no `every` and no `skillStatuses`; `withinStat` and `repeat` need
  `fromSkill`.

- `simulation.traps` is new on 2026-11-10 (ADR 0013), optional: a talent's trap on the enemies the player tagged. Each
  entry has `talent`, `tagAfter` (seconds, 0 to 10), `maxTags` (1 to 10), `status` (a known status; a burn or bleed needs
  its `statusDamage` row), `statusDuration` (seconds, above 0 up to 600), `every` (the cooldown, 0 to 600; default 0) and
  `cut` (0 to 600; default 0). With the talent's weapon in hand, an enemy the player has hit for `tagAfter` seconds
  without a break is tagged, up to `maxTags` living tags, the oldest dropped; putting the weapon away while the trap is
  ready drops the tags. A headshot kill while the trap is ready, tagged or not, with another living enemy tagged, puts
  `status` on each of them for `statusDuration`, scaled by the player's status duration, at any distance, clears the
  tags and starts `every`; a spring that put the status on nobody spends nothing. During
  it each headshot kill takes `cut` off what's left. It needs several enemies at once but no `enemySpacing`; without
  several enemies the result names the talent. Under focus fire only the enemy being shot gets tagged, so a trap springs
  only when the player moves between enemies (`focusSeconds`). One trap per talent (The Trap: 0.5 s, 10 tags, burning
  for 10 s, 30 s cut by 10 s, R94).

- `simulation.redirects` is new on 2026-11-10 (ADR 0013), optional: a talent moving part of each weapon hit to another
  enemy. Each entry has `talent`, `share` (above 0, below 1) and `within` (metres, above 0 up to 50). Each pellet that
  lands on a living enemy, with the talent in hand or on gear, deals `1 − share` of its damage there, and `share` of it
  goes to a living enemy in the group within `within` of the one shot, drawn at random, which takes it on its own pools
  as the hit dealt it (the weapon's damage to armor and to health, none of the receiver's own). The moved share counts
  as the weapon's damage, but it's no hit: it sets off no on-hit rule and applies no status. A kill by it is a kill
  elsewhere, as a blast's is: `kill` to gear talents only, `target_death` to all. With nobody in reach the pellet lands
  whole. Fights have no armor plates, so every hit moves its share. Enemies stand on the line `enemySpacing` sets;
  without it nothing moves, and the result names the talent. One redirect per talent, and a build with two is refused
  (Bewildered's 50% within 30 m, R94).

- `simulation.shares` is new on 2026-11-26 (ADR 0042), optional: a talent sharing a critical pellet's damage among enemies it marked. Each entry has `talent`, `on` (`crit_pellet`), `key`
  (the talent's own `buff` held on each enemy; no other kind of rule may have that key) and `share` (a declared stat, read as the fight starts, 0 to 100). After each critical pellet's rules, if
  the enemy shot holds `key` (its copy in hand's, for a copied talent), every other enemy of the group holding it takes `share` times the damage the pellet dealt the enemy shot, at any distance,
  whole (no armor or health factor of its own), as talent damage. It's no hit: it sets off no rule and can't crit. A kill by it is a kill elsewhere, as a blast's is. It needs several enemies
  at once (`enemiesAtOnce`) and moves between them (`focusSeconds`), but no spacing; without them the result names the talent. One share per talent (Hostile Negotiations, R181).

- `simulation.passOns` is new on 2026-11-09 (ADR 0013), optional: a talent's debuff passing on at a death. Each entry has
  `talent`, which must have a `talentDamage` row, and `within` (metres, above 0 up to 50). When an enemy dies with that
  talent's debuffs on it, however it died, they move to the nearest living enemy in the group within `within`, the next in
  group order between two at the same distance. Each keeps its schedule (ticks taken, amount), up to the receiver's
  `maxStacks` with what it already holds, the latest-started first; the rest are lost, as are all of them with nobody in
  reach. A receiver dying passes them on again. Enemies stand on the line `enemySpacing` sets; without it nothing passes
  on, and the result names the talent. One pass-on per talent. From 2026-11-09 a pass-on may instead name a `status`
  (a known status, or `any` for each on the dying enemy), with `share` (above 0 up to 1) and `to` (`nearest`, the
  default, or `all`): each such status a talent put on the dying enemy goes on the nearest living enemy in reach, or all
  of them, for `share` of the duration it went on with (Indirect Transmission's 50%). The talent needs no
  `talentDamage` row then. A skill's own status doesn't pass on, unless a status pass-on has `skillStatuses: true`
  (2026-11-13, ADR 0015). Then, for a status with no talent's running on the dying enemy, a skill's own burn or bleed passes
  on as the player's status, for `share` of one full application however little was left, carrying the skill's damage as a
  spread's copy does (R105). A copy passed on again keeps the damage it carries. Only a pass-on of `any`, `burning` or
  `bleeding` takes it, and it needs `statusDamage` rows for both. A debuff pass-on takes neither `share` nor `all`, nor
  `skillStatuses`.
  Marks passing on come later. From 2026-11-11 a pass-on may name `withinStat`, a declared stat, in place of `within`,
  and a status pass-on `shareStat` in place of `share` (Proliferation's 15 m and 75%). Each is the stat's value at the
  fight's start, within the field's own limits, or the fight is refused. A debuff pass-on takes no `shareStat`.
