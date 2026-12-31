# ADR 0056: Streamline, Alternating Current and Overclock in fights

Status: Accepted, 2026-12-06, on R213's readings and the owner's calls, and done (R217's rows adopted 2026-12-06). Proposed 2026-12-05 as a plan: with ADR 0055 waiting on R212,
the owner chose these talents to run beside it. Streamline and Overclock are the rest of the coverage survey's "other skills' state"
group: each reads whether a skill is deployed or cooling, which fights with skills track for each slot (ADR 0054). Alternating Current,
a count on a clock that moves between the skills, joins them.

## Context

The talents and what the pack does today:

| Talent | Text | Key | Today |
| --- | --- | --- | --- |
| Streamline (Perfect) | Increase Weapon Damage by 42% (47%) when no Skills are Deployed or on Cooldown | selector `streamline_active` gates +42% (47%) `weapon_damage`, given to its own weapon while in hand | a setting; `complete` on R35, "condition as an assumption input" |
| Alternating Current (the Waveform holster) | Generate a stack of 2.5% skill damage on one of your skills every second, capping at 10 stacks. After 10 seconds at the cap the stacks transfer to your other skill. The process then repeats | numeric input `alternating_current_stacks` (0 to 10): +2.5% `skill_damage` a stack, and as much on `achilles_pulse_damage_bonus` (R163) | a setting the pack gives both skills; `complete` on R35 |
| Overclock (Perfect) | You and allies within 7 m (15) of your deployed skills gain +25% (30%) reload speed and reduce active cooldowns by 0.2 (0.6) each second | selector `overclock_active` gates +25% (30%) `reload_speed` | a setting; the cooldown cut isn't modelled; `allyEffects` give allies the reload speed in party results; `complete` on R35 |

No rule in `simulation.json` sets `streamline_active`, `alternating_current_stacks` or `overclock_active`, so every fight reads the
user's settings: off (0) by default, and on (the set count) throughout when set.

**Alternating Current has been read.** R163 (section 3) read its script: a compound shared with Tend and Befriend adds 0.025 a stack, at
most 10, to the platform damage attribute of the one skill holding the stacks (for the Achilles Pulse, `pulse_achilles_damage_mod_Bonus`).
R190 (section 4) put that attribute in the skill's first bracket, beside its skill mods' damage, not in Skill Damage, and the pack moved
Tend and Befriend there (`rigger_skill_bonus`). Alternating Current is still on `skill_damage`, for both skills.

What fights have:
- **Each slot's state,** in fights with skills (ADR 0054):
  - **Every ready skill deploys at once:** each slot's first use is at 0 s and the next as its cooldown ends, unless its use condition
    (ADR 0014) holds it, or its deploy waits while the player is down (ADR 0037). So a used slot goes from out to cooling and back to
    out, and is ready only while held or waiting.
  - A skill is **out** (`SkillEventStream.Out`) from its use until its cooldown starts: at its end for `cooldownFromEnd` skills (a turret,
    a hive), after a fixed time for `cooldownAfter` ones. A skill whose cooldown starts at its use (a seeker in flight, a sticky bomb, the
    Shock Trap, the Blinder, the Banshee, the Jammer) is never out: it is cooling while its effect runs. Since
    `skill-ends.candidate.1` (2026-12-30) the Sniper Turret is out until 2 s after its last shot and the Gas Bomber until its drone
    dies; both were listed here before.
  - It is **cooling** from then until ready; a stocked skill (a chem launcher) while a charge comes back. A cooldown start moves earlier
    when repairs are spent or a Decoy is destroyed, and later when a use is lengthened.
  - **A shield the fight runs** is raised from 0 s until it breaks, cools from the break, and is raised again when ready. It is always
    out or cooling.
  - **An empty slot,** or one whose skill steps aside (ADR 0022), is never out or cooling.
  - Builds with a skill that has no fight rule and doesn't step aside (the Shrapnel and Corrosive Traps, the Striker and Bombardier
    Drones) are refused.
- **Other readings of "out":** `skill_out` buffs (ADR 0032) hold to the use's window end; a Decoy's draw (ADR 0053) holds while its use
  runs. Per-slot tests exist: `whileOtherSkillCooling` (ADR 0044) counts the other slot's cooldown or the shield's, and `holsteredEvery`
  skips a slot while its skill is out.
- **Counts on a clock:** `simulation.skillStacks` (ADR 0054) steps one key a slot every `every` seconds from 0 while the slot isn't cooling
  (not while the player is down), up to `max`, and clears it as the slot's cooldown starts. It runs only in driven fights with skills.
  It can't hold a key off while a slot is out, nor move a count between slots.
- **Per-slot keys:** only Tend and Befriend (`forSkillUsed`, ADR 0045) holds a key for each slot, read only by that slot's skill, its
  Achilles share included (R190). Other keys reach every skill that reads their stat, whichever slot it's in.
- **Skills read their stats at the deploy,** but for the live reads: `rateRead: live` (the Assault Turret, the Stinger Hive, the
  Oxidizer), the Fixer Drone's repair, and Tend and Befriend's end re-reading running uses.
- **Cooldown grants** (`skill_cooldown`, `skill_cooldown_seconds`, from 2026-11-08) take a share or some seconds off cooldowns at once, on
  a rule's event: every used slot's, the broken shield's included and a stocked skill's next charge only, unless the rule names a skill
  (`grantSkill`: In Plain Sight's Decoy). A slot whose cooldown hasn't started (an out turret's) has it cut ahead, floored at its start;
  held and postponed slots are skipped; Skilled's can be held while nothing cools (`grantHoldDelay`). Nothing makes a cooldown
  run faster for a while: a use keeps the cooldown it read at its deploy, and skill haste is a static stat (Transference Overclock's
  Hive haste is in the hives' cooldowns).
- **Positions:** fights know the distance to the enemy, not where the player's deployed skills are. For repair skills the owner took the
  player as in range (ADR 0030). Allies aren't in fights. Fights are in combat throughout.
- **Fights without skills,** fights without talent triggers, and static and preview results keep the settings. In a fight without skills
  nothing is deployed, so Streamline's condition would hold literally there; keeping its setting is a choice for the owner.

## Questions for the source (R213)

0. **A first reading** of Streamline, Perfect Streamline, Overclock and Perfect Overclock on build 6644249 (Y8S4): listeners,
   attributes, PvE values and timings, and any PvP values. Build 6644249 added `prototype_layout_talent_overclock` and
   `prototype_layout_talent_streamline`: do they change anything?
1. **Streamline:**
   - What counts as deployed: a turret, hive or drone out; a trap set; a shield raised? What counts as on cooldown: a stocked skill
     with a charge left while another comes back? (Fights count a seeker or sticky bomb as cooling from its throw.)
   - Does an empty slot, or a skill never used, count as neither?
   - Is the bonus checked at each shot, or is it a buff with its own delay or length?
   - Does it reach only its own weapon (the planner: only its own, while in hand)?
2. **Alternating Current** (R163 and R190 read its bonus):
   - Which skill takes the stacks first, and what happens with one skill, an empty slot, or a shield?
   - Does a skill build while it's out or cooling?
   - At the transfer, does the other skill take all 10 at once, and the first lose them? Then 10 s at the cap again and back?
   - When downed?
3. **Overclock:**
   - Which skills count as deployed (as in item 1), and is the distance to the skill's agent, its area, or where it was thrown? Fights
     count a turret or hive out but not cooling, so if only placed skills count, the cut reaches only the other slot.
   - The cut: are 0.2 s taken off each running cooldown every second (so they run 1.2 times as fast, 1.6 with the Perfect)? Does it
     reach a stocked skill's charges and a broken shield?
   - The reload speed: while within range only, or for a time after?
   - The Perfect's "within 15": 15 m, as the pack's ally effect has it?
4. **Rows and checks:**
   - Rows you'd propose. The planner's likely shapes, each new to the engine:
     - Streamline: a key on while no slot is out or cooling.
     - Alternating Current: a key for each slot, stepping on a clock and moving between the slots, read by that slot's skill in its
       first bracket, as `rigger_skill_bonus` is.
     - Overclock: a key on while a skill is deployed (the player within range by assumption), giving the reload speed, with the cut as a
       faster cooldown while it holds.
   - Engine fields they'd need.
   - In-game checks where the source can't say. The tester checklist already asks whether one or both skills gain Alternating Current,
     and whether the Achilles Pulse does.

## What R213 found

R213 (ShadeTech, readings on build 6644249) found the values match the pack. The new prototype layouts are crafting
schematics that put the ordinary talents on prototype items and change nothing.
- **Streamline** is a check every 0.5 s: on while neither equipped skill has an active instance and no cooldown is active.
  - A raised shield and a chem launcher in hand count as active (inf, R150). A stocked skill's charge coming back is native.
  - An empty slot, or a skill never used, doesn't block it (inf). It has no duration of its own.
  - The bonus is `WeaponDamageModBonus`, player-wide, while the script runs. Whether a holstered weapon talent's script runs is engine
    code (R140; IN_GAME_CHECKS R213 item 3).
- **Alternating Current** reads no skill state. It is a fixed clock from the talent's start:
  - the first equipped skill gains 1 a second to 10 (1 at 1 s, 10 at 10 s), holds 10 until 21 s (about 11 s, inf), and falls 1 a
    second to 0 at 30 s while the other gains;
  - it sits at 0 until 41 s, and repeats every 40 s. The other skill runs 20 s behind. The sum is 10 from 10 s on, and each skill's
    mean is 5;
  - the stacks go on each skill's family attribute, in its first bracket (R163, R190). The Decoy and Smart Cover take none; shields
    only the Deflector's ricochets; pulses only the Achilles Pulse's zone;
  - which slot is first is native (item 4). With one skill, it's native what the equipped list holds: if only the skill, it keeps 10
    from 10 s on (inf); if an empty entry, it cycles (item 5). The clock runs while downed (inf).
- **Overclock** runs on each agent the player's skills set:
  - the agents (inf: that the listener fires for each agent R207 found): turrets, hives, drones, seekers in flight, fireflies, traps,
    the Decoy, a placed pulse and Smart Cover. Sticky bombs, chem launchers, shields, The Howl and the Banshee set none;
  - every 0.5 s each agent finds friendlies within 7 m (15 m) of itself. Each gets reload speed for 5 s, refreshed, and a cut of 0.2 s
    (0.6 s) to their active cooldowns;
  - whether a pass inside the rules' 1 s life cuts again is engine code: 0.2 s a second (0.6 s), 0.4 s (1.2 s), or only at the first
    pass while in range (item 7). Two agents may double it (inf, item 8);
  - a turret or hive that's out has no active cooldown, so the cut reaches the other slot. Skills that cool while their agent runs
    (the Sniper Turret, the Gas Bomber, traps, fireflies, seekers) count, and their own cooldowns take the cut (item 10);
  - whether the cut reaches a stocked skill's charges or a broken shield's cooldown is native.

## Decision

Accepted, on R213's readings and the owner's calls (2026-12-06). In driven fights with skills:
1. **Streamline:** a key on while no slot is out or cooling, and off (an empty value, not the setting) otherwise.
   - A raised shield is busy; fights' shield is up or cooling throughout, so a shield build never gains it. A stocked skill's charge
     coming back is cooling. A chem launcher in hand with charges left isn't busy in fights, which don't hold one in hand; coverage
     names it. An empty slot, or one whose skill steps aside, never blocks it.
   - The key flips at once, not on the 0.5 s check, and coverage names the lag.
   - **The owner:** fights without skills keep the setting, as they don't know the build's skills. The bonus stays on its own weapon,
     in hand, as the pack has it; coverage names the holstered case.
2. **Alternating Current:** a count for each skill slot on R213's 40 s clock from the fight's start.
   - **The owner:** skill slot 1 starts, and slot 2 runs 20 s behind. With only one slot equipped (either one), its skill keeps 10 from
     10 s on (inf). A slot counts as equipped when it holds a skill, even one that steps aside in fights or takes no stacks (the Decoy,
     Smart Cover).
   - The clock runs whatever the skills do, and while the player is down (inf).
   - Each slot's count is read only by that slot's skill, as fights read skill stats: at each use's deploy, but for the live reads. So
     a slot used at 0 s takes 0 for that use; coverage names the deploy read, as for Kinetic Momentum.
   - The bonus moves from `skill_damage` to the skills' first-bracket term, `rigger_skill_bonus`, and the Achilles Pulse's
     `achilles_pulse_damage_bonus`, in all results; static and preview results read the setting for both skills, as today. Skills whose
     damage doesn't read `rigger_skill_bonus` (the Gas Bomber, the Leech Hive) and the Deflector's ricochets, which fights don't run, are
     the rows' to settle.
3. **Overclock:** two states for each skill with an agent:
   - **The agent runs** while the use is out, and, for a skill that cools from its use, for as long as its agent lasts. Fights don't
     know every agent's life: a skill with no window (the Sniper Turret, the seekers, the Burster) or one whose window is a status's
     length (the Shock Trap, the Blinder) needs the pack to say how long its agent counts. The rows name the skills with agents and
     those lengths. Since `skill-ends.candidate.1` the Sniper and Artillery Turrets and the Leech Hive need none: their agents run to
     the end of their use.
   - **The reload speed** (the pack's stat) is on while an agent runs and for 5 s after it ends. The player is taken as within range,
     as for repair skills (ADR 0030).
   - **The owner:** the cut is the text's, 0.2 s (0.6 s) off each cooldown that's running, each second while an agent runs. It doesn't
     touch a use whose cooldown hasn't started (an out turret's); it does reach the agent skill's own cooldown where it cools while its
     agent runs. Coverage names R213's other rates, two agents doubling, stocked charges and the broken shield (native), and that no cut
     lands while the player is down (fights' `second` event doesn't).
   - Skills without an agent never turn it on: sticky bombs, chem launchers, shields, The Howl, the Banshee, and the Jammer and Achilles
     Pulses (R207 found only the Remote Pulse placed).
4. **Other fights, and static and preview results,** keep the settings. Allies stay in party results (`allyEffects`).

## Plan

1. **Readings** (R213, readings only): sent as ShadeTech, answered as `ec7d0ed`.
2. **The owner's calls** (2026-12-06): above; this ADR accepted.
3. **The engine:**
   - 3a. **Streamline's key:** a selector on while no slot is out or cooling and no shield is up, in driven fights with skills; off as an
     empty value. Built as `simulation.skillsIdle` (PACK_SCHEMA_V2.md).
   - 3b. **Alternating Current's counts:** a numeric key for each slot on a fixed rise, hold and fall clock, the lone-skill case among
     them, read by that slot's skill alone at its reads. Today's per-slot keys (`forSkillUsed`) are on or off only, and `skillStacks`
     keys reach every skill and pause while down. Built as `simulation.skillClocks` (PACK_SCHEMA_V2.md).
   - 3c. **Overclock's states:** keys from the slots' agents, one while an agent runs and one with a linger, with an agent's length for
     skills the fight can't time. `whileKey` names only trigger keys today, so the gate for the cut is new too. The cut takes seconds off
     running cooldowns only, where today's grants also cut a used slot's cooldown to come. Built as `simulation.skillAgents`
     (PACK_SCHEMA_V2.md): one key, on while an agent runs and its linger after, and the row's own cut each whole second an agent runs.
4. **Rows** (R216): the rows, the agents and their lengths, the text and coverage of the five talents and their settings, and figures.
   Then their adoption, recorded in the ledger. R216 went as ShadeTech, with Streamline's and Alternating Current's rows
   and Overclock's agents and their lives as readings; Overclock's rows follow as R217, on `simulation.skillAgents`. Answered in
   ShadeTech: `r216.candidate.1`, adopted 2026-12-06, carries Streamline's and Alternating Current's rows, Alternating
   Current's term on `rigger_skill_bonus`, and both talents `partial`. Overclock's rows are what remains: R217, sent as
   ShadeTech. Answered in ShadeTech: `r217.candidate.1`, adopted 2026-12-06, carries Overclock's and
   Perfect Overclock's `skillAgents` rows (31 skills; fixed lives, inferred, for the 13 whose fights have no window), the setting's text,
   Perfect Overclock's "within 15m", and both talents `partial`.

## Consequences

Until the rows are adopted, fights read the three settings as today. Once they are, driven fights with skills set the keys from each
slot's state and the fight's clock, and the result says where the settings still stand.
- As fights use every skill when it's ready, a driven Streamline will be on only while every slot is empty, aside, held or waiting, so
  a build with skills will rarely gain it.
- Alternating Current read at the deploy gives a skill the count at its use's start, which for a long use differs from R213's mean.
- Overclock's cut speeds the cooldowns running beside an agent, so those skills come back sooner and are used more often.
- Allies, and where the player stands beside their skills, stay outside fights.

## Later

- **2026-12-23:** Overclock's rule, that a skill still out has no cooldown to cut, now holds for every cooldown cut (R286, inferred from the source's names for the action).
