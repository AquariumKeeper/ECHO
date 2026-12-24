# ADR 0044: Hard Wired in fights

Status: Accepted, 2026-11-26, and done: R187's readings, the owner's calls, the engine's fields (#450) and the rows (`r189.candidate.1`). While R186 (Ongoing Directive's rows, ADR 0043) was with ShadeTech, the
owner chose Hard Wired next.

## Context

Hard Wired's four pieces (Feedback Loop, `gear_talent_feedback_loop`):

> Whenever you use or cancel a skill, your other skill's cooldown is reduced by 30s, total skill repair is increased by 10% for 20s, and total skill damage is increased by 10% for 20s.
> Cooldown: 10s.

Positive Reinforcement (chest) raises the bonuses to 25%; Short Circuit (backpack) cuts the cooldown to 5 s. Two pieces give 15% skill haste, three 15% skill damage and 30% repair
skills. In the pack:
- `feedback_loop_active`, the user's setting (true only), gives `total_skill_damage` and `total_skill_repair` their 10% (25%); fights read it as set.
- `feedback_loop_cooldown` is a stat (10, or 5 with Short Circuit) nothing reads in fights.
- No rule cuts the other skill's cooldown, and none starts the bonus on a use.

What the engine has, and lacks:
- **Skill uses:** fights with skills deploy each slot's skill by its plan (`skillUse`, ADR 0014). `skill_out` (ADR 0032, only for a skill that holds a buff) and `skill_charge`
  (ADR 0031, a hive's charge landing on another skill) go to the skill's own rules only, and neither marks every use; `skill_hit` and `skill_kill` reach every owner. **No event
  marks a use for a gear talent.** One fits at the existing hook, right after a slot deploys (where `skill_out` fires), sent to every owner. Two limits: the use's plan is read
  as it deploys, before any event, so a use's own bonus wouldn't reach the skill just used unless the order changes (a source question); and a slot with no plan never deploys,
  so a skill stepping aside (ADR 0022) or one with no fight rule would never trigger it.
- **The bonus:** a timed `buff` on that event, 20 s, with `every`, keyed `feedback_loop_active`. `every` is a number, and nothing gates a rule on a talent's presence, so Short
  Circuit's 5 s needs either two rules (a 10 s one gated `whileStatAtLeast: feedback_loop_cooldown ≥ 10`, and a 5 s one owned by Short Circuit) or a new `everyStat`, read as the
  fight starts like `durationStat` and `grantAmountStat`. A skill out reads it only if its rate or repair is live (`rateRead: live`, ADR 0031: the Assault Turret, Stinger Hive,
  Oxidizer and Fixer Drone); the others read their bonuses as they deploy, as the frozen build's Firestarter Chem Launcher and Shock Trap do.
- **The cut:** the same buff can carry a `skill_cooldown_seconds` grant of 30 under its `every`, as Tag Team's does (6 s, 12 s for Perfect Tag Team; Skilled's and Calculated's
  are shares). A cut skips any slot used at that very moment, and held, postponed or never used slots, so a cut fired at a use already reaches only the other slot, and a charged
  other skill's next charge (charges already back are kept). It also cuts the shield's, which in a shield build is the other skill. A cut while the other skill is still out is taken
  ahead: its cooldown can't end before that use does (since 2026-12-23 it isn't cut at all). **So likely no new field**, unless the source excludes the shield or a cancel cuts differently.
- **Cancelling a skill:** fights never cancel a skill; a use is its deploy. Uses do end early (ADR 0030, a repair skill's repairs spent; ADR 0034, a decoy destroyed), but those
  aren't cancels. The shield's raise has no event: it's recorded as the shield advances.

## Questions for the source (R187)

0. **Which rules** in the current build: the four-piece's talent rule or script, and Positive Reinforcement's and Short Circuit's.
1. **The trigger:** which uses count: a deploy; each charge of a charged skill (the frozen build's Chem Launcher is stocked, so this decides what moves); a cancel or recall; a
   skill's own early end (a hive or decoy destroyed, repairs spent, a trap's charges gone); a skill that fails to deploy; one with no cooldown; the shield's raise. Both skills or
   either. Whether a use during the bonus refreshes it, and whether the 10 s (5 s) cooldown runs from the trigger and gates the cut and the bonus as one.
2. **The cut:** "your other skill": the slot not used, or every other running cooldown, the shield's included or not; 30 s flat, off the cooldown after skill haste (the set's
   15%, Transference Overclock's Hive haste) or before; for a charged other skill, off the next charge's recharge, and lost when it's full; for a skill still out whose cooldown
   starts at its end (a turret, a hive), lost or carried; lost or banked for a skill not cooling; with Tag Team's, Skilled's or Calculated's cut at the same moment, both.
3. **The bonus:** `total_skill_damage` and `total_skill_repair` as which terms (the pack's, beside other bonuses, or multiplied); whether a skill already out reads it live (a
   turret's damage, a hive's repair), or only skills deployed while it's on; whether a use's own bonus reaches the skill just used; whether `total_skill_repair` reaches the shield's
   regeneration (the pack's shield formulas leave it out); 20 s from the trigger.
4. **Rows** and which engine fields.

## Readings (R187)

ShadeTech answered R187 (ShadeTech, `R187_SOURCE_REVIEW.md`, from build 6644249, nothing runtime-verified; **inf** marks ShadeTech's inferences):
- **The rules:** the four-piece attaches `talent_gearset_hardwired_6piece`, whose rule is Feedback Loop; Positive Reinforcement and Short Circuit only add to its attributes (0.25 bonus,
  5 s cooldown, inf: refs to one attribute sum). The `_5piece` talent and scripts are an older version no set attaches.
- **The trigger:** a use of one slot's skill (`RanSkillLB`/`RanSkillRB`) or a cancel, **only while the other slot's skill is on cooldown**, and while the talent's own 10 s (5 s) flag
  is off. A use with the other skill ready gives nothing: no cut, no bonus, no talent cooldown. A turret or hive still out isn't cooling until it ends (inf). A skill's own early end
  doesn't trigger it (the rule doesn't hear those events); nor does a recall (inf). Each charge's throw is a run of the skill (inf). A shield's raise sends the same event (inf, R160).
- **The flag:** 10 s (5 s) from the trigger, gating the cut and the bonus as one.
- **The cut:** 30 s flat off one slot's running cooldown. The labels, the gate and the text name the other skill; the action's target field names the slot just used. Not settled.
  A shield in that slot is cut like a skill (inf); the 30 s come off the time left, after haste (inf); Tag Team's or Skilled's cut at the same moment applies too (inf).
  Whether a skill with charges left counts as "in cooldown", and whether the cut reaches its next charge's recharge, is the engine's.
- **The bonus:** 20 s of +0.1 (+0.25) to `allskills_damage_mod_Bonus` and `allskills_healing_mod_Bonus`: **Skill Damage and Repair Skills**, beside the three-piece's 15% and 30%, not
  Total Skill Damage and Total Skill Repair as the pack has it. Each trigger restarts the 20 s. The shield's regeneration reads neither. Whether a skill already out, or the skill
  just used, reads it is the engine's.

## Decisions

The owner's calls (2026-11-26):
1. **The cut lands on the other skill,** as the text, the labels and the gate read.
2. **The gate is the source's:** a use triggers only while the other slot's skill is cooling; a skill still out (its cooldown not started) isn't cooling.
3. **The bonus moves to Skill Damage and Repair Skills** (`skill_damage`, `repair_skills`), as the source has it. This moves static results wherever the setting is on (lower where Total
   Skill Damage is below Skill Damage), recorded in the ledger.
4. **Each charge counts as a use:** every deploy of a stocked skill's charge (`stock`), still gated by the flag and the other skill cooling. A trap's shocks and an impact skill's
   charges aren't uses.

This ADR's own calls, each an in-game check where the source is silent:
- **The skill just used** doesn't take its own trigger's bonus, unless its rate or repair is live, when it reads it from the trigger on: a use's plan is read as it deploys, before its
  event. The other skill's next use does, and a skill out reads it only if its rate or repair is live (`rateRead: live`).
- **A stocked skill counts as cooling while a charge is coming back,** charges in hand or not, as the engine's cooldown reading has it; the cut takes 30 s off that next charge's
  recharge, and charges already back are kept. In the frozen build the Chem Launcher is then cooling nearly all the time, so nearly each Shock Trap use triggers and cuts the
  launcher's recharge. An in-game check.
- **The shield:** in a shield build the shield is the other slot. It counts as cooling while its cooldown after a break runs, and the cut reaches it, as cuts already do. Its raise isn't a
  use in fights (it has no event), so a shield build triggers only on its skill's uses.
- **Cancels** don't happen in fights; a use ending early (repairs spent, a decoy destroyed) isn't one, as the source reads.

Left out: cancels and recalls; the order of the cut and haste beyond the time left; a skill out reading the bonus where its rate isn't live. A skill modelled as cooling from its use
(the Shock Trap, with no `cooldownFromEnd`) counts as cooling while its effect runs, where R187 infers a skill out isn't (in-game check 3). A slot with no fight plan (a skill stepping
aside, ADR 0022, or one with no fight rule) never deploys and never cools, so its partner never triggers the set; nor does a shield build in a fight without the shield.

## Engine fields

Built 2026-11-26 (all three).

1. **A skill use event, `skill_use`,** at each deploy of a slot's skill, each stock charge's included, to every owner (gear talents too), after the deploy and after a holding skill's
   `skill_out`. Held or downed deploys send none. It joins the validator's events and the fight's, and the fight's `OnSkill` list by name (so a fight without skills names its talent),
   but not the validator's rule tying `skill_out` and `skill_charge` to a skill's own rules.
2. **A gate on the other skill cooling:** `whileOtherSkillCooling: true` on a rule on `skill_use`: it fires only if another slot's skill, or the shield in a shield build, has a
   running cooldown at the event. At a use the slot just used never counts as running, so the gate is the fight's skills cooling or its shield cooling (the shield advanced to then),
   read through a callback as a cycle's value is, after the `every` check and before `chance`. A skill whose cooldown starts at its end doesn't count while it's out.
3. **A cooldown from a stat:** `everyStat`, read as the fight starts in the same step as `durationStat`, for `feedback_loop_cooldown` (10, or 5 with Short Circuit): in place of
   `every`, never with it, and with no `everyGroup` or `everyPerType`; a value above 0 up to a cap. In the pack model, wire, reader, writer and validator. A gated-off use doesn't start
   the cooldown (a rule's last firing is set only once every gate passes), and a firing again sets a new end, R187's restart of the 20 s, so the rows need no `refresh`.

The cut needs no field: a `skill_cooldown_seconds` grant of 30 on the same buff, at the use, skips the slot just used, so with the gate it lands on the other.

Rows (R189, after the fields): the bonus, a `buff` on `skill_use`, 20 s, `whileOtherSkillCooling`, `everyStat: "feedback_loop_cooldown"`, the 30 s grant, keyed `feedback_loop_active`;
the set's four-piece modifiers moved to `skill_damage` and `repair_skills`; and text (the set's description, `feedback_loop_cooldown`'s and the setting's).

## Plan

1. **Readings** (R187, readings only, sent 2026-11-26, ShadeTech): answered (`9cf7cb1`).
2. **The owner's calls,** including what the source can't say: made 2026-11-26 (Decisions above).
3. **The engine's fields:** `skill_use`, `whileOtherSkillCooling` and `everyStat` (Engine fields above).
4. **Rows** (R189), then their adoption, with figures, recorded in the ledger: R189 sent 2026-11-26 (ShadeTech), `r189.candidate.1` on `r188.candidate.1`;
   answered (`d1a6f35`) and adopted 2026-11-26 as asked, with figures in the ledger. Against the consequences below, the frozen build's fights don't move: its player is downed
   at about 15 s with each skill used once, both at the start.

## Consequences

- Fights with skills and talent triggers would no longer read `feedback_loop_active` in a build with four pieces: each use while the other skill cools would start the bonus and cut
  the other skill's cooldown; the first use of a fight, with both ready, gives nothing.
- Static results with the setting on move as the bonus goes to Skill Damage and Repair Skills (decision 3): lower where Total Skill Damage is below Skill Damage, and where Total Skill
  Repair is below Repair Skills.
- Fights driving talent triggers without skills would hold the key off and name the talent, as they do for rules on a skill's hit or kill: a user who sets the bonus on loses it there.
- The frozen `hard-wired-skills` build (BASELINE.md: Hard Wired, Firestarter Chem Launcher and Shock Trap) carries all six pieces with Positive Reinforcement and Short Circuit, so the
  25% and 5 s path moves. Its context leaves `feedback_loop_active` off, so the comparison's `skills` and `group` setups (skills and talent triggers) would gain the bonus and the cuts:
  the launcher's charges come 2 s apart, inside the 5 s, so its opening burst triggers once, and each later recharge alone can trigger, as can nearly each Shock Trap use (the launcher
  cooling). Setups driving talent triggers without skills (`buffs`, and `shield` if it runs) gain only the note naming Feedback Loop; the static setups (setting off) don't move. On
  purpose, recorded in the ledger.
