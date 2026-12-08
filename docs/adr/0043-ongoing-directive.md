# ADR 0043: Ongoing Directive in fights

Status: Accepted, 2026-11-26, and done: R184's readings, the owner's calls, the engine's fields (#443, #444) and the rows (`r186.candidate.1`). While R183 (Negotiator's Dilemma's rows, ADR 0042) was with ShadeTech,
the owner chose Ongoing Directive next.

## Context

Ongoing Directive's four pieces (Rules of Engagement, `gear_talent_rules_of_engagement`):

> Shooting a status affected enemy will apply a mark. Killing a marked enemy grants a full clip of Hollow-Point Ammo for your active weapon, and half a clip of the agent's active weapon to
> the rest of the party. Mark lasts for 10 seconds. Hollow-Point Ammo amplifies weapon damage by 40% and applies bleed on hit.

Parabellum Rounds (chest) raises the amplification to 60%; Trauma Specialist (backpack) lengthens bleeds by 50% and doubles bleed damage. Two pieces give 15% status effects, three 30%
reload speed. In the pack:
- `hollow_point_ammo_active`, the user's setting (true only), gives the 40% (60%) as a `weapon_damage_multiplier` mult; fights read it as set. It grants no rounds and applies no bleed.
- `trauma_bleed_duration_bonus` and `trauma_bleed_damage_bonus` (Trauma Specialist, at four pieces) reach only the bleeds of Artillery Turret, Stinger Hive and Explosive Seeker Mine.
- No mark, no rounds and no bleed from the set.

Earlier readings:
- R134 (`R134_SOURCE_REVIEW.md`) saw `skillscript_gearset_ongoingdirective_6piece` test the target with `AffectedByStatusEffect`, poison among the statuses.
- R174 (`R174_SOURCE_REVIEW.md` §2) put `talentrule_specialammo_hollowpoint` among the bonuses filtered to `SOURCE_PROJECTILE`: bullets only. ADR 0039 kept that set's bonus in
  `weapon_damage_multiplier`, where Afterburn's and Regicide's damage read it, rather than in `projectile_weapon_damage_multiplier` with the bullets-only set bonuses it moved.
- **R39** (`R39_ANSWERS_HANDOFF.md`, Actum Est) read another special-ammo grant: an `AddRemoveCurrency` of `int(ClipSize × magazine percent)` rounds, spent as fired. What a round does on hit,
  and whether a reload keeps or drops the rounds left, were the special-ammo system's game code, not in the graph; ADR 0005 left Actum Est out for that reason. Reassigned grants special
  ammo too (`UNMODELED_TALENTS_SOURCE_REVIEW.md`). So R184 may not be able to answer the rounds' and the bleed's questions from the source: those may need the owner's calls or in-game
  readings.

What the engine has, and lacks:
- **The mark:** a `buff` on `hit` (or `hit_pellet`) held on each enemy (a `target_death` reset, ADR 0011), gated on the enemy shot's statuses with `whileStatus: "any"` or `anyStatusExcept`
  (R122), 10 s, renewed by each hit. No committed rule combines a hold on each enemy with `whileStatus` yet; the state reads the event's statuses for any rule, so it should fit, and a
  test must pin it. Fights' statuses on enemies are only those the build applies (talents', skills', and Hollow-Point's own bleed once it applies one): with nothing else applying a
  status, nothing is ever marked and the set never starts.
- **The kill:** a buff on `kill` with `whileKey` the mark reads the mark before the event, so the killing bullet's own gain counts only if the source says so; a rule on `target_death`
  hears every death, the player's or not (ADR 0042's stacks). Which kills count picks the event.
- **The rounds:** fights track each weapon's rounds in the magazine (ADR 0025: its fill, `reload_empty`) and have refills (`refill`, `refill: "both"`, `refillOnSwap`, `refillAtEnd`). If the
  grant fills the magazine with Hollow-Point rounds, a kill buff with `refill` that a reload or swap ends already fits (R39 sketched that shape for Actum Est). If the rounds sit apart from the
  magazine, nothing counts them: no rule spends a stack a shot (`consumeOn` clears all, `spendsStacks` spends by time, ADR 0040), and `maxMagazine` is refused on a gear talent.
- **The amplification:** in `weapon_damage_multiplier`, so status and talent damage read it; R174's filter says bullets only (`projectile_weapon_damage_multiplier`).
- **The bleed:** a `bleeding` status rule on `hit` with `applyOnHit` and `whileKey` the rounds' key (as Ardent's burn on its full meter, R39). It would tick at the pack's
  `bleed_tick_damage` and last its rule's duration times the status-effects factor: **nothing carries Trauma Specialist's bonuses to a talent's bleed** (nor, today, to Trauma's or Bleeding
  Edge's). That is a gap whatever the source says.
- **The party's half clip:** fights have no allies.

## Questions for the source (R184)

0. **Which rules** in the current build: `skillscript_gearset_ongoingdirective_6piece` (or a later version), `talentrule_specialammo_hollowpoint`, and the two talents'.
1. **The mark:** which hits mark (weapon hits only, each pellet, skills', turrets'); which statuses make an enemy "status affected" (the list `AffectedByStatusEffect` tests), and whether
   the hit reads them before or after its own status; its 10 s, and whether a hit renews it; any limit on marked enemies; whether it stays on an enemy the player moves off.
2. **The kill:** whose kill counts (the player's weapon, skills, statuses, an ally's); whether the mark must be on as the enemy dies, and whether the killing hit's own mark counts; whether a
   kill by Hollow-Point rounds counts.
3. **The rounds:** what "a full clip" is (the active weapon's magazine size, with or without its bonuses); whether the grant fills the magazine or adds special rounds that the next shots
   use; whether each shot or each pellet spends one; what a second grant, a reload, a swap and the holstered weapon do to rounds left; whether other refills (Salvage, Pummel, Full Stop,
   Steady Handed, Faster Than Reloading, Precision cover's swap reload, On Point's) add Hollow-Point or normal rounds, and keep the ones left; whether returned rounds (Paradox, Boomerang)
   come back as Hollow-Point; what happens beside a weapon's own special ammo (Actum Est's shock rounds, Reassigned's) and which wins; whether rounds are kept out of combat. If the source
   can't say (as for Actum Est), say so.
4. **The amplification:** 40% (60% with Parabellum Rounds), as which term (amplification beside the others, or multiplied), and confirming R174's bullets-only filter.
5. **The bleed:** on each hit or pellet of a round; its duration and damage (the status's defaults, the shooter's skill curve, or the set's own); one bleed per enemy with others (Trauma's,
   Bleeding Edge's, skills'), whether each round refreshes it, any cooldown, whether it fires the "status applied" event for other talents; on armor as on health or not; whether Trauma
   Specialist's +50% and +100% apply to it and to other bleeds; whether a bleeding enemy then counts as status affected (so Hollow-Point's own bleed keeps marking).
6. **Rows** and which engine fields.

## Readings (R184)

ShadeTech answered R184 (ShadeTech, `R184_SOURCE_REVIEW.md`, from build 6644249, nothing runtime-verified; **inf** marks ShadeTech's inferences):
- **The rules:** the four-piece talent runs `skillscript_gearset_ongoingdirective_6piece`, which marks; a mark script on each enemy grants. The rounds are a special-ammo currency,
  `Special_Ammo_HollowPoint`, tied to `talentrule_specialammo_hollowpoint`, which holds the bonus and the bleed. The `talentrule_gearset_ongoingdirective_*` files are an older version
  no talent attaches.
- **The mark:** each bullet damage event (each pellet, inf) on an enemy with any of eight statuses: Bleed, Blind, Burn, Confuse, Disrupt, Ensnare, Poison, Shock, which are the
  eight fights apply (`bleeding`, `blinded`, `burning`, `disoriented`, `disrupted`, `ensnared`, `poisoned`, `shocked`). Skills', turrets' and ticks' damage don't mark. 10 s, each such
  hit renewing it (inf); no limit; it stays on an enemy the player leaves. Whether a hit's own status (a Hollow-Point round's bleed) is on when its mark is tested isn't in the data.
- **The grant:** at any death of a marked enemy, whoever kills it, while the mark is on; and a bullet kill of a status-affected enemy grants too, as its mark script starts on the
  dead enemy (inf). The wearer gets the magazine size (`ClipSize`) of the weapon in hand, or of the last main weapon if the hand holds none; whether with its bonuses isn't in the data
  (the older rule read `ClipSizeFinal`, which has them). Each living group member gets half their own. The rounds are **a count apart from the magazine, added to any left**, uncapped.
  How they're spent, and what reloads, swaps and refills do to them, is game code, as for Actum Est (R39).
- **The amplification:** its own multiplier, `× (1 + 0.4)`, on bullet damage only (`SOURCE_PROJECTILE`), as R174 found; Parabellum Rounds adds 0.2 to the wearer's own. The 0.4 is
  the attribute's dictionary default, so anyone's Hollow-Point rounds get it (inf).
- **The bleed:** each bullet hit (each pellet, inf) while the weapon has Hollow-Point rounds (inf: how the rule comes and goes is game code) applies Bleed, chance 1 for players: the
  default player bleed tick, `45 × skill curve × (1 + BleedDamageModBonus)` each 0.5 s, the pack's `bleed_tick_damage`, for `7 × (1 + Bleed_Duration_Mod_Bonus)` s. Both bonus
  attributes are Status Effects plus their own bonuses, rounded to a tenth. Bleed is one of the eight, so a bleeding enemy keeps getting marked.
- **Not in the data** (R184 §6): how a Hollow-Point bleed sits with another bleed on the enemy; whether it counts as a status applied for other talents; armor or health first;
  whether Status Effects rescales its explicit override.
- **Trauma Specialist:** +1.0 `BleedDamageModBonus` and +0.5 `Bleed_Duration_Mod_Bonus` on the wearer, reaching every bleed that reads them: Hollow-Point's, the default bleed
  (Trauma's and Perfect Trauma's) and the three skills' bleeds the pack has, where the +1.0 adds inside the skill's damage bracket. Bleeding Edge's wasn't traced.

## Decisions

The owner's calls (2026-11-26), on what the source leaves to game code:
1. **Rounds left are kept, on that weapon:** a grant goes to the weapon in hand, and its rounds stay with it through reloads and swaps until fired.
2. **One round a shot:** while the weapon in hand has rounds, each shot spends one, not a magazine round, and all its pellets are amplified and bleed.
3. **Bullets only:** the amplification moves to the bullets-only multiplier (`projectile_weapon_damage_multiplier`), as ADR 0039 did for Striker's, Heartbreaker's and Hunter's
   Fury's. Shots don't move; Afterburn's and Regicide's damage with the setting on no longer read it. This moves static results, recorded in the ledger, and changes the stat named
   in `SetTalentTests` (Core tests: Ongoing Directive's stat list and the G43 check of 0.4 and 0.6) on purpose.
4. **Which deaths grant:** every death of a marked enemy, and a bullet kill of an enemy with any of the eight statuses, marked before or not. An outright kill that no talent hears
  (The Howl, ADR 0029) still gives nothing.

This ADR's own calls, each an in-game check where the source is silent:
- **Refills** (Salvage, Pummel, Full Stop, Steady Handed, Faster Than Reloading, Precision cover's swap reload, On Point) fill the magazine and leave the rounds alone; returned rounds
  (Paradox, Boomerang) go to the magazine as now.
- **One grant a death:** `target_death` fires once a death, so a marked enemy killed by a status-affected bullet grants once.
- **The grant's size** is the full magazine of the weapon in hand as the fight resolves it, with its bonuses (as `ClipSizeFinal`): Overflowing's resolved full magazine, not its fill.
- **A hit's own bleed is on when its mark is tested**, as the engine orders every event (a rule's status first, then the buffs that read statuses). So a first Hollow-Point round
  marks a clean enemy, and a killing one grants; statuses from the same shot's earlier events (Bleeding Edge's on `hit`, Trauma's on `body_hit`) count too.
- **One bleed an enemy**, as fights keep every status: a Hollow-Point bleed takes the later deadline with Trauma's or Bleeding Edge's (a 7 s bleed never shortens a 10 s one),
  yields to a skill's own bleed while that runs (R63), and a newly started one is a status applied for other talents. Status Effects scales its 7 s as any talent bleed's.
- **Trauma Specialist reaches every fight bleed that reads it:** Hollow-Point's and the default bleed's (Trauma's, Perfect Trauma's; Bleeding Edge's taken as the default until read),
  in damage and duration. The skills' bleeds already carry it in their own stats, but their damage multiplies by `1 + trauma_bleed_damage_bonus` where the source adds it inside the
  skill's bracket: R186 asks for that correction too.
- **The bonus attributes' rounding to a tenth** is left out: fights read Status Effects as the pack resolves it.
- **Static estimates** keep reading `hollow_point_ammo_active` as the user's setting; fights with talent triggers drive it in a build with four pieces.

Left out: allies (their half grants, and their kills), Hollow-Point rounds from loot, the special ammo of other talents (Actum Est, Reassigned), rounds out of combat (a fight is one
combat), and Hollow-Point on enemies (their 0.25 chance and 0.7 duration). Skills', turrets' and ticks' damage don't mark, as in the source.

## Engine fields

1. **Rounds apart from the magazine** (built 2026-11-26): a trigger kind `rounds` with an event and the usual gates. Each firing adds the weapon in hand's full magazine to that weapon's count for its
   key. While the weapon in hand has rounds its key is on, a driven key (so a modifier's `requires` on it resolves again) that a swap's end can turn on or off. Each shot from it spends
   one after the shot's damage and events, so the shot spending the last round is still amplified and bleeds, and doesn't spend a magazine round. Reloads, swaps and refills leave the
   count alone. A grant's key can be no other rule's, and the fight reports the key's time on, as for any driven key. While rounds last the magazine isn't spent, so magazine phases, `reload_empty`,
   Overflowing's fill, On Point's cap, `firingEvery` and a rotation's reloads come later; no-reload weapons take no rounds (refused). Shots that return rounds stay refused as now.
2. **The kill's own mark needs no field:** a shot's events run `hit_pellet`, then `kill`, then the enemy's `target_death`, which reads gates as they stood after the killing pellet's
   gains, so a `target_death` rule gated on the mark sees it. Status and skill kills reach `target_death` with talents too; an outright kill doesn't. A test pins this.
3. **A status's duration bonus** (built 2026-11-26): `statusDamage[].durationBonus`, a stat added inside the status's duration factor, `(1 + Status Effects + bonus)`, as `Bleed_Duration_Final` reads, for
   talents' and weapons' rules applying it, and blasts and spreads that scale. The factor, one a weapon today, becomes one a status. Skills' own statuses are left out: their durations
   are stats that already carry Trauma Specialist's bonus. Its damage bonus needs no field: `bleed_tick_damage`'s formula can read it (a row), and skills' bleeds have their own rates.

Rows (R186, after the fields): the mark (a `buff` on `hit_pellet` with `resetOn: "target_death"`, so held on each enemy, `whileStatus: "any"`, 10 s, renewed), the grant (a `rounds`
rule on `target_death` with `whileKey` the mark, keyed `hollow_point_ammo_active`), the bleed (a `bleeding` status on `hit_pellet` with `applyOnHit`, `whileKey` the rounds' key, 7 s),
the bonus in the bullets-only multiplier, `bleed_tick_damage` and `durationBonus` with Trauma Specialist's bonuses, the skills' bleed damage term, and text, among it
`hollow_point_ammo_active`'s description.

## Plan

1. **Readings** (R184, readings only, sent 2026-11-26, ShadeTech): answered (`4c16d80`).
2. **The owner's calls,** including what the source can't say: made 2026-11-26 (Decisions above).
3. **The engine's fields,** as the answers need: rounds apart from the magazine and a status's duration bonus (Engine fields above).
4. **Rows,** then their adoption, with figures, recorded in the ledger: R186 sent 2026-11-26 (ShadeTech), `r186.candidate.1` on `r185.candidate.1`. It also
   asks for the skills' bleed damage term in the source's form and Negotiator's Dilemma's description to name "Time on each enemy (s)". Answered (`1c1baa2`) and adopted
   2026-11-26 as asked, with figures in the ledger.

## Consequences

- Fights driving talent triggers would no longer read `hollow_point_ammo_active` in a build with the set: a marked kill would give rounds, each amplified and bleeding. With nothing
  else in the build applying a status, nothing is marked and the set never starts.
- Once a weapon has rounds, its bleed marks every enemy it hits and its kills grant again, and its magazine isn't spent while they last: reloads come later, and with them
  everything tied to reloads and the magazine's fill (Afterburn, `reload_empty`, magazine phases, Overflowing, Breaking Point).
- Static results with the setting on move where Afterburn or Regicide reads the bonus (decision 3), and bleeds move with Trauma Specialist.
- No frozen build carries the set.
