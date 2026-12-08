# ADR 0045: Rigger in fights

Status: Accepted, 2026-11-27, and done: R190's readings, the owner's calls, the engine's fields (#460) and the rows (`r191.candidate.1`). With Hard Wired done (ADR 0044), the owner chose Rigger next.

## Context

Rigger's four pieces (Tend and Befriend, `gear_talent_tend_and_befriend`):

> Interacting with your deployed skills grants the skill 25% skill damage for 10s. This buff cannot be refreshed. Interactions include: Using / Deploying the Skill, Changing the skills
> target, Healing the skill.

Best Buds (chest) raises it to 50%; Complete Uptime (backpack): "Cancelling your skills will reset their cooldown." Two pieces give 15% skill haste, three 15% skill duration. In the pack:
- `rigger_skill_buff_active`, the user's setting (true only), gives player-wide `skill_damage` +25% (+50%) and the Achilles Pulse's zone bonus (`achilles_pulse_damage_bonus`, R163); fights
  read it as set. The pack's text (the set's and the setting's descriptions) says it applies to the one skill interacted with, but the modifier reaches both slots and the zone: the rows
  should fix that text.
- `rigger_buff_duration` (10) is read by nothing; the pack's text says Skill Duration doesn't scale it. `rigger_cancel_reset_available` (1 with Complete Uptime) gates a static
  `cooldown_after_cancel` preview (0) on five persistent skills (the Assault, Incinerator, Sniper and Artillery Turrets and the Striker Drone); fights read neither.
- No rule in `simulation.json` touches the set, its talents or its stats.

What the engine has, and lacks:
- **Uses:** `skill_use` (ADR 0044) fires at each deploy, each stock charge's included, to every owner, after the deploy and a holding skill's `skill_out`. A buff on it turns a player-wide
  key on, as Feedback Loop's does.
- **The bonus is the skill's, not the player's:** "grants the skill". No existing shape holds a bonus for one skill:
  - a key gating `skill_damage` reaches every skill, the other slot's included;
  - `skill_out` (ADR 0032) is heard only by the holding skill's own rules (the validator ties it to them), holds to the use's window end rather than 10 s, and its key is player-wide too;
  - the Artificer's `artificer_bonus_active` (ADR 0031) is player-wide, inside every family's bracket, on the reading that a build has one skill beside the hive; Rigger's has two.
  A skill's state is read as one dictionary for both slots (`SkillsAt(at)`, then `.For(slot)`), so "for one skill" means a key value set only in that slot's read.
- **The order:** a skill reads its damage as it deploys, before `skill_use` fires (ADR 0044's call: the skill just used doesn't take its own trigger's bonus), unless its rate or repair is
  live (`rateRead: live`, ADR 0031: the Assault Turret, Stinger Hive, Oxidizer and Fixer Drone). Fights have no target changes and no heals, so a deploy is the only interaction. Without an
  order change Rigger would move nothing for skills read at deploy, but perhaps a stocked skill's later charges within 10 s; live skills would take it for 10 s of a longer window; and the
  Achilles zone mark copies its factor from the plan read at deploy, so it would miss it too. Options: (a) a firing before the plan is read, for Rigger's rule only; (b) the use's plan read
  again after its own `skill_use`, as a lengthened use is rescheduled; (c) only live skills and later charges benefit. (a) and (b) must leave Feedback Loop's adopted results as they are.
- **"Cannot be refreshed":** `noRenew` (ADR 0041) holds a buff from renewing while on, per rule; a bonus per skill needs it per slot, which it isn't today.
- **Complete Uptime:** fights never cancel or recall a skill. Uses end early (ADR 0030's repairs spent, ADR 0034's decoy destroyed, a revive), but those aren't cancels. Without a cancel
  policy (when a fight would choose to cancel) a reset has nothing to hear; `EndEarly` and a moved cooldown start are the hooks one could reuse.

## Questions for the source (R190)

0. **Which rules** in the current build: Tend and Befriend's talent rule or script, Best Buds' and Complete Uptime's; whether Best Buds only replaces the 25 with 50 (refs to one attribute,
   as R187 found for Hard Wired).
1. **The trigger:** which interactions count (a deploy, each stock charge's throw, a target change, a heal, a recall, a cancel) and for which skills (both slots; the shield, whose raise has
   no event in fights whatever the answer; a pulse or a firefly with no deployed object; the Achilles Pulse). Whether "cannot be refreshed" means a running bonus isn't restarted, and
   whether it's one bonus per skill, per skill instance (a redeploy getting a fresh one or keeping the running one), or per player. Whether a later stock charge within the 10 s is
   "refreshed". Whether the bonus ends early with its skill (destroyed, recalled, a decoy killed, repairs spent).
2. **The bonus:** which attribute (Skill Damage beside the three-piece's and the pack's others, or a separate factor; ADR 0044 found the pack's term wrong for Hard Wired), applied to which
   skill (the one interacted with only, or every skill), and the Achilles Pulse's zone damage (the pack's R163 reading). **The order:** at a deploy, is the bonus on before the skill's
   damage is computed? Read live by a skill already out, or only at the use? 10 s from the interaction; whether Skill Duration scales it (the pack says not); whether it reaches a
   skill's status damage and repairs.
3. **Complete Uptime:** what a cancel is (a recall, any early end), which skills are eligible (the pack says persistent platforms), whether the reset is the cancelled skill's whole
   cooldown, and any limit.
4. **Rows** and which engine fields.

## Readings (R190)

ShadeTech answered R190 (ShadeTech, `R190_SOURCE_REVIEW.md`, from build 6644249, nothing runtime-verified; **inf** marks ShadeTech's inferences):
- **The rules:** the four-piece attaches `talent_gearset_minionmancer_4pc`, whose script starts one buff script per slot. Best Buds adds 0.25 to its bonus (inf: refs to one attribute
  sum); Complete Uptime only sets a flag the script reads.
- **The trigger:** a slot's bonus starts on its use (`RanSkillLB`/`RanSkillRB`), a heal of its skill or a change of its target (a 0.1 s poll from 3 s after the use while the skill's agent
  lives), or a commanded fire (the sniper, incinerator and artillery turrets, the Bombardier drone and the sticky bomb). No cancel or recall triggers it. A stock charge's throw is a use if
  it sends `RanSkill` (inf); a shield's raise counts if it sends `RanSkill` (inf, R160).
- **One bonus per slot, 10 s:** left and right are separate buff scripts, each lasting `buffDuration` (10 s, no Skill Duration term), ending only by its own timer, not with its skill.
  Each is single-instance with no refresh on a clash, so while a slot's 10 s run its further interactions do nothing (inf): a redeploy or a later charge gets no fresh 10 s.
- **The bonus:** not Skill Damage. It goes to the used skill's family damage attribute (turret, drone, seeker, trap, sticky, chem, firefly platforms; the hive's hornets; the shield's
  ricochet; the Achilles Pulse's zone factor, as R163), inside the skill's own first bracket: `(1 + skill mod + family) × (1 + Skill Damage) × (1 + GearTalentAllSkills)`. It's on the
  player, but only on that skill's family, so the other slot is never reached (inf). A family with no reader for a skill gets nothing (the Shock Trap's shock, the other pulses). It reaches
  status damage where a family's status formula reads it, never repairs.
- **The order:** the bonus goes on as the use's event runs; the source doesn't order that against the use's own damage at the same instant. Damage is read as it's dealt (inf), so damage
  landing after the use reads it, and a skill out reads it live for the 10 s (inf).
- **Complete Uptime:** when a slot's poll finds its skill's agent, once seen alive, gone, and a finish-reason test passes (the reason isn't in the data; inf: a cancel), it removes that
  skill's whole cooldown after 0.5 s (3 s for seeker mines). No limit.

## Decisions

The owner's calls (2026-11-27):
1. **A use's own damage takes its bonus:** Rigger's bonus is on for its slot before that use's damage is read. Only Rigger's rule; Feedback Loop keeps ADR 0044's order (the skill just used
   doesn't take its own trigger's bonus).
2. **The term is the source's:** the 25% (50% with Best Buds) moves from player-wide `skill_damage` into the readers' first brackets (R190 §4's list), and the Achilles Pulse's zone factor as
   R163. Static results with the setting on move both ways: up where the build's Skill Damage is above the first bracket's other terms (R191's build: the Explosive Seeker Mine's hit
   +2.5%), down where it's below (the Overcharge previews, high tier or mod damage; since the owner's calls of 2026-11-28 they leave the term out, as they leave out the player's other bonuses); unchanged where the term sits in the Skill Damage bracket (the Artillery's and Explosive Seeker's
   bleeds, the Airburst's burn). (Corrected 2026-11-27 after R191's figures; the earlier text said only lower.) R190's "the sticky bomb's burn" is the source's own slip: its formula
   reads no family term, so R191 leaves it out.
   Recorded in the ledger.
3. **Complete Uptime stays out of fights:** no cancel policy; its coverage names it, and the `cooldown_after_cancel` preview stays as it is.
4. **At the bonus's end a running use is read again:** when a slot's 10 s end, its running use has its remaining damage (and the Achilles zone mark's factor) read again without the bonus,
   so a skill read at deploy keeps it for 10 s, not its whole use.

Following R190: one bonus per slot, 10 s from the use, ending only by its time; a skill read live takes it for the 10 s. This ADR's own calls (in-game checks where the source is silent):
not renewed while on (inf), so a later charge or a redeploy inside it gets no fresh 10 s and reads the running bonus until it ends; heals, target changes and commanded fires are left out
(fights have none); the shield's raise isn't a use in fights (ADR 0044's call, against R190's inference).

## Engine fields

Built 2026-11-27 (all three, as `forSkillUsed`).

1. **A buff for the skill used:** `forSkillUsed: true` on a buff on `skill_use`, with no `also` or `whileOtherSkillCooling`, on a key no player-wide rule holds (validated as `noRenew` is).
   It's split into one instance per slot, the firing slot's taking the gain, with `noRenew` per slot. Its key is always off in the player's state (`Context` and `Gates`, so the user's
   setting doesn't leak) and on only in that slot's skill read: `SkillsAt(at, slot)` resolves the state with the key on when that slot's bonus is, cached by it, then `.For(slot)`, at both
   reads (the deploy's `Read` and a live rate's re-read). `Measure` reports each slot's copy as `key@slot`. A skill use's `keyOn` (ADR 0014) and any `whileKey` on the key are refused.
2. **The order:** such a rule fires inside `Deploy()`, after the use passes its gates (`MayDeploy`) and before its plan is read, through a callback given the slot; recovery and arrivals are
   walked to the deploy first. The later `skill_use` firing skips such rules.
3. **The re-read at the end:** as a slot's bonus ends, its running use's remaining events (and its Achilles zone mark's factor) are read again from the state without the bonus.

Rows (R191, after the fields): the buff (`forSkillUsed`, `noRenew`, 10 s, keyed `rigger_skill_buff_active`); a new stat (e.g. `rigger_skill_bonus`, 0.25 or 0.5, gated on the key) added
to R190 §4's reader formulas' first brackets, those lacking `skill_mod_damage` included, and not to repairs; `artificer_skill_bonus` isn't reused, as repairs read it; the
`achilles_pulse_damage_bonus` row kept; the four-piece's `skill_damage` modifier gone; and text (the set's and the setting's descriptions, Tend and Befriend's and Complete Uptime's coverage,
the two stats'). R191 also asks which reader formulas lack the term.

## Plan

1. **Readings** (R190, readings only): sent 2026-11-26 (ShadeTech), answered (`ae39501`).
2. **The owner's calls,** including what the source can't say, and the order: made 2026-11-27 (Decisions above; option (a), Rigger's rule only).
3. **The engine's fields:** `forSkillUsed`, its order and the re-read at the end (Engine fields above).
4. **Rows,** then their adoption, with figures, recorded in the ledger: R191 sent 2026-11-27 (ShadeTech), `r191.candidate.1` on `r189.candidate.1`;
   answered (`5592f09`) and adopted 2026-11-27 as asked, with figures in the ledger.

## Consequences

- Fights with skills and talent triggers no longer read `rigger_skill_buff_active` in a build with four pieces: each use gives its slot 10 s of the bonus, its own damage included, read again
  without it at the end. A fight's skill damage can come out below today's setting-on results (one slot for 10 s rather than both always).
- Fights driving talent triggers without skills hold the key off and name the talent (`skill_use` is a skill event, ADR 0044); fights with skills that don't drive talent triggers read
  the setting as set, in both slots' first brackets.
- Static skill damage with the setting on moves (decision 2), and Skill Damage loses Rigger's 25% (50%): recorded in the ledger, with Core's G44 tests (`skill_damage` +0.25/+0.5)
  rewritten.
- Complete Uptime stays out (decision 3).
- No frozen build carries the set or the setting: all six list `rigger_buff_duration` and `rigger_cancel_reset_available` at 0, and none lists `artificer_skill_bonus`, so a new stat
  won't be compared; the comparison should stay the same.
