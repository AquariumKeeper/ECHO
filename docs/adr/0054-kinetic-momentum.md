# ADR 0054: Kinetic Momentum in fights

Status: Accepted, 2026-12-04, and done: R209's readings (ShadeTech, `docs/reviews/R209_SOURCE_REVIEW.md`), the owner's
calls, the engine (stage 3, `simulation.skillStacks`, #523) and R211's rows (sent as ShadeTech, answered in `0110a2d`;
`r211.candidate.1`, adopted 2026-12-05). With ADR 0052's and 0053's rows out (R207, R208), the owner chose Kinetic Momentum next (2026-12-04): its stacks come from each
skill's state, which fights with skills already track.

## Context

The talents:

| Talent | Text | The pack |
| --- | --- | --- |
| Kinetic Momentum | When in combat, each skill generates stacks while active or not on cooldown. Each stack increases your total skill damage by 1.5% and total skill repair by 2%. Up to 15 stacks per skill. Stacks are lost when skills go on cooldown | `total_skill_damage` flat `0.015 × (min(s1, 15) + min(s2, 15))` and `total_skill_repair` flat `0.02 ×` the same |
| Perfect Kinetic Momentum | the same, up to 18 stacks per skill | the same with 18 |

- **Two user settings,** numeric inputs from 0 to 18, default 0: `kinetic_momentum_skill_1_stacks` and
  `kinetic_momentum_skill_2_stacks`. No rule in `simulation.json` sets either, so every fight reads the settings: 0 by default, no
  bonus, and a set value on throughout. Their text says stack generation, cooldowns and timers aren't simulated.
- **Both slots' stacks add to one bonus,** which every skill takes: the pack reads the text's "your total skill damage" as the
  player's, not each skill's own.
- **Coverage:** both say `complete` on R35's parameter comparison, "condition as an assumption input".

What fights have:
- **Two skill slots,** each with its uses and its cooldown. A cooldown starts at the use, or at the use's end for 18 skills
  (`cooldownFromEnd`: among them the Assault, Incinerator and Artillery Turrets, the hives, the Fixer, Defender and Trophy drones, the
  Decoy and the covers), or a fixed time after the use (`cooldownAfter`: The Howl's 1.2 s, the Achilles Pulse's 5 s). The start moves
  after the fact: earlier when a repair skill's repairs are spent or a Decoy is destroyed, later when the Artificer lengthens a use,
  and cuts shorten the cooldown. A skill whose cooldown counts from its use is cooling while its effect runs: the Shock Trap, the
  Blinder Firefly, the Banshee, the Gas Bomber, the Jammer, the EMP Sticky Bomb, the Sniper Turret's spaced shots and seekers in flight
  (ADR 0044 notes the same, where R187 infers a skill that's out isn't cooling). The four chem launchers have a stock: charges come
  back one at a time, and ADR 0044 counts a stocked skill as cooling while a charge is coming back.
- **A ready skill deploys at once:** every slot's first use is at 0 s, and the next as its cooldown ends, unless a use condition
  (ADR 0014) holds it; a held slot counts as ready. So a skill whose cooldown runs from its use is almost never off cooldown, and in
  fights the stacks could build only while a `cooldownFromEnd` skill is out, while a slot is held, in a shield's slot, or in a slot that
  steps aside.
- **Skills that step aside** run as if their slot were empty, with no uses and no cooldown (ADR 0022): the three the pack lists
  (Scanner Pulse, Remote Pulse, Tactician Drone), and others by a gate (the Demolisher without the weakpoint setting, armor-wait skills
  and the Reviver without enemy fire, buff hives and `skill_out` holders without talent triggers, the Artificer with nothing to reach).
  In game such a skill is never on cooldown, so it would build full stacks.
- **A shield** is raised from 0 s for the whole fight, with no use, holstering or window; it cools only after a break.
- **Skill damage and repair read the stats at the deploy,** with a few live reads: a `rateRead: live` rate re-reads at each batch (the
  Assault Turret's, the Stinger Hive's stings, the Oxidizer's; not a status's own damage), the Fixer Drone's repairs read at each check,
  and ADR 0045 re-reads running uses when a Rigger bonus ends. So a key that rises while the Assault Turret is out reaches its later
  batches, and a sticky bomb's impact takes the bonus as it was thrown.
- **Clocks on a state, and per-slot rules:**
  - `simulation.coverStacks` (ADR 0049) drives a numeric input once a second from each phase's start, in place of the setting, and
    leaves the settings standing in fights without the cover cycle. That is close to this talent's shape.
  - `gainWhileHolstered` gains on a free-running clock while a state holds, and `holsteredEvery` (ADR 0031) pulses per slot, skipped
    while that slot's skill is out.
  - `skill_use` reaches every owner, `whileOtherSkillCooling` (ADR 0044) tests another slot's cooldown, `forSkillUsed` (ADR 0045) keeps
    a copy of a rule per slot, and ADR 0053's held grants wait for a named skill's next cooldown start. So the engine knows each slot's
    cooldown starts. Nothing yet gains on a clock while a slot is off cooldown, or clears as its cooldown starts.
  - Nothing ties `kinetic_momentum_skill_1_stacks` to `skill_slot_1`; a row would name the slot.
- **A fight is in combat throughout,** from its start, kill gaps included; nothing models leaving combat. A player downed ends the fight
  but for a Reviver's revive, during which deploys are put off.
- **The bonus reaches skill outputs only:** a shield's health and regeneration don't read `total_skill_damage` or `total_skill_repair`.

## Questions for the source (R209)

0. **A first reading** of Kinetic Momentum and Perfect Kinetic Momentum on build 6644249 (Y8S4): listeners, attributes and the PvE
   values (1.5%, 2%, 15 and 18 stacks), with any PvP values and the stack rate.
1. **The clock:**
   - How fast the stacks come: one a second, or another rate?
   - Does the first stack come one interval after the skill comes off cooldown, or on a tick that runs regardless? Does a redeploy
     while it's out restart anything?
   - From 0 at the start of combat? Do they stay out of combat? While the player is downed?
2. **"Active or not on cooldown":**
   - The whole time a skill isn't cooling, ready in hand or out?
   - A skill equipped but never deployed: does it reach the cap and keep it?
   - When the game starts the cooldown of the skills the planner counts as cooling while their effect runs (the Shock Trap, the
     Blinder Firefly, the Banshee, the Gas Bomber, the Jammer, the EMP Sticky Bomb, the Sniper Turret, seekers in flight, The Howl, the
     Achilles Pulse), and whether their time out counts as active.
   - A chem launcher with charges in hand and one recharging: building, or cooling?
   - A shield: building while raised, and while holstered?
3. **"Stacks are lost when skills go on cooldown":**
   - Only that skill's stacks, or both skills'?
   - All at once, as its cooldown starts? For a turret or hive whose cooldown starts as it ends, they'd build while it's out and go as
     it comes back. For a sticky bomb, at each throw. For a shield, exactly at its break?
   - A hive or repair skill ending early (its charges or repairs spent), or a Decoy destroyed: does that cooldown's start clear them?
   - A cooldown cut or reset (Skilled, Feedback Loop, In Plain Sight's Decoy reset): does stacking resume at once?
4. **The bonus:**
   - Do each skill's stacks reach every skill (the pack's sum) or only its own?
   - Read live, or fixed at the deploy? Does a turret already out take the rising stacks?
   - Is the cap per skill (15 or 18 each)?
5. **The Perfect:** confirm its rate and rules are the ordinary one's but for the cap.
6. **Rows and checks:** rows you'd propose and engine fields they'd need. The planner's likely shape: a count per slot, like the cover
   stacks, stepping on a clock while that slot's skill isn't cooling and cleared as its cooldown starts, its key read in place of the
   slot's setting. And in-game checks where the source can't say.

## What R209 found

These are source declarations and a structural reading of one rules file, which both talents share; nothing is runtime-verified.
**(inf)** marks ShadeTech's inferences.
- **The values match the pack:** 1.5% skill damage and 2% skill repair a stack, up to 15 stacks a skill (the Perfect 18). The Perfect
  differs only in the cap. PvP's are 1%, 2.5% and 16 (the Perfect 22).
- **The clock:** one stack a second (inf) for each skill that isn't cooling, on one tick shared by both skills. The tick runs whatever
  the skills do (inf), so the first stack comes at the next tick, 0 to 1 s after a skill stops cooling. The tick is 0.8 s on, then a
  0.2 s cooldown, like Quick Draw's. A redeploy restarts nothing.
- **"Active or not on cooldown"** is one test: in combat and the skill not in cooldown. Ready, out or held all build.
  - A skill equipped and never used reaches the cap and keeps it (inf).
  - An empty slot would presumably build too (inf), and the other skill takes its stacks.
  - When the game sets each skill's cooldown flag is engine code. A turret or hive whose cooldown starts at its end would build while
    out (inf, as R187 inferred).
- **The loss:** a skill's stacks all go as that skill's cooldown starts, a frame after the flag (inf). The other skill's stay.
  - A cooldown cut changes nothing.
  - After a reset, stacking resumes from 0 at the next tick (inf).
- **The bonus:** each stack adds to the player's Total Skill Damage and Total Skill Repair, so both skills' stacks reach every skill (the
  pack's sum), capped per skill. When a deployed skill reads its owner's attributes is engine code.
- **Combat:** only gaining the active state needs combat. Out of combat the stacks would stay and keep building (inf). Fights are in
  combat throughout, so nothing gates on it.
- **Downed:** no rule tests it, so the stacks stay unless a skill's cooldown starts (inf). Whether going down starts cooldowns, or
  counts as dead for the rules, is engine code.
- **Rows:** a count per slot, `{ talent, key, slot, every: 1, max }`, its key read in place of that slot's setting. One row per slot and
  talent, or one per slot capped at 18, since only one of the two can be equipped.
- **In-game checks:** IN_GAME_CHECKS "Kinetic Momentum (R209)" items 1 to 9. They cover the rate, a turret out, a throw, chem launcher
  charges, a shield, out of combat and downed, an empty slot, a turret's damage as its stacks rise, and after a reset.

## Decision

The owner's calls (2026-12-04):
- **Idle slots:** a slot whose skill steps aside in fights (no uses, no cooldown) and an empty slot both build to the cap. The first is
  as the source has it for a skill never used; the second follows R209's inference.
- **Cooling:** fights use their own cooling state, by ADR 0044's rules (`whileOtherSkillCooling`), with a slot's stacks cleared as its
  cooldown starts.
  - A `cooldownFromEnd` skill builds while it's out. A skill cooling from its use loses its stacks at the use. One with
    `cooldownAfter` builds until its fixed time (The Howl's 1.2 s, the Achilles Pulse's 5 s) and loses them then.
  - An early end (repairs or charges spent, a Decoy destroyed) and the Artificer's lengthening move the start where they already do:
    a `cooldownFromEnd` start, never a stocked skill's.
  - A slot held by its use condition (ADR 0014) is ready, so it builds. That holds for a stocked skill held with a charge coming back
    too: the hold wins, as in ADR 0044's test.
  - A stocked skill is otherwise cooling while a charge is coming back.
  - A shield's slot, with the shield running, cools from a break until its cooldown ends (the fight's shield state). A shield in a
    fight without the shield option is an idle slot, and builds.
  - Cuts change nothing until the cooldown ends. After a reset, stacking resumes from 0 at the next tick.
- **Which fights:** driven fights with skills drive both keys from 0 on a 1 s tick from the fight's start (ticks at 1, 2, 3 s).
  Fights without skills or without talent triggers keep the settings, with a note, and so do static and preview results.

Readings this ADR follows without a separate call:
- **A use reads its stacks before they clear.** The flag comes first and the stacks go a frame later (R209, inf), so a use whose
  cooldown starts at once takes the stacks its slot had built: a sticky bomb held by its use condition, say.
- **Stats are read when each skill already reads them:** at the deploy, but for the existing live reads (`rateRead: live`, the Fixer
  Drone's checks, ADR 0045's re-read). An Assault Turret's later batches take its own rising stacks; a sticky bomb's impact takes them
  as they stood at the throw. This is in-game check 8.
- **While the player is down** (a Reviver's revive), nothing steps, but a cooldown starting meanwhile (a turret's use ending) still
  clears its slot, as R209 has it. The tick doesn't move: getting up resumes the same 1 s grid, unlike the cover stacks' restart
  (ADR 0049). Whether going down starts cooldowns is engine code (in-game check 6).
- **A tick at the same moment as a cooldown start:** the tick comes after every other event at its time, deploys included, as the cover
  clock's does. At a tick a slot counts as cooling if its cooldown is running or starts then, so it gains nothing. That is stricter
  than ADR 0044's test, where a cooldown starting at that very moment isn't running yet. The common case is a skill cooling from its
  use whose cooldown ends on a tick: it redeploys at once, so it gains no stack for its use to read.

Coverage stays `partial`. Fights leave out out-of-combat carry-over (they start at 0) and the PvP values. These rest on inferences
or on the planner's own states:
- an empty slot's stacks;
- when the game sets each skill's cooldown flag (chem launchers' stock and shields included);
- whether skills read their stats live or at the deploy.

## Plan

1. **Readings** (R209, readings only), sent 2026-12-04 (ShadeTech).
   R209 answered 2026-12-04 (ShadeTech).
2. **The owner's calls** (2026-12-04, above), and this ADR accepted.
3. **The engine:** `simulation.skillStacks`, rows `{ talent, key, slot, every, max }`.
   - `key` is a numeric input running from 0 in whole numbers up to at least `max`, which no other kind of row drives. `slot` is
     `skill_slot_1` or `skill_slot_2`.
   - `every` is the tick in seconds, from 0.1 up to 60, and `max` the count's cap, a whole number from 1 to 1000.
   - Rows of different talents may share a key and slot: Kinetic Momentum and its Perfect can't be worn together. One talent has at
     most one row a slot, and its rows have different keys. Two rows with one key name the same slot.
   - Only rows whose talent is in the build run. In driven fights with skills, each row's count:
     - starts at 0;
     - steps by 1 at each tick from the fight's start while its slot isn't cooling, up to `max`. The tick comes after every other
       event at its time.
     - goes to 0 as the slot's cooldown starts.
       - That start is often computed, not an event (`cooldownFromEnd`, `cooldownAfter`, early ends, the Artificer), so the clear is
         a scheduled event, found again each pass, as held grants are.
       - At a deploy it comes after the deploy (`BeforeRead`, `Read`, `Make`), so the use reads the stacks first.
       - Another slot's deploy between the start and the next tick reads the cleared count.
     - doesn't step while the player is down, but still clears, and the tick keeps its grid.
   - A slot's cooling is the skill stream's (`CooldownRunning` with the slot, plus a start at that moment). For a shield it is the
     fight's shield state, found by its profile's slot, since a shield isn't a skill plan. An empty, aside or unrun slot never
     cools.
   - The key goes in the state the fight's skills read (as the cover stacks' `Context` does), in place of the setting. Live reads
     see it as it rises.
   - Other fights keep the settings, and the result says so.
   - The validator, the writer, the Desktop notes and the CLI follow.
4. **Rows (R211):** the four rows (each talent, each slot), the text and coverage of the two talents and the two settings, and
   figures. Then their adoption, recorded in the ledger. Done: `r211.candidate.1` carries the four rows, each talent with its own cap
   and both sharing each slot's key, and both talents are `partial`.

## Consequences

Until the rows are adopted, fights read the two settings as today. Once they are, driven fights with skills drive both keys from the
skills' state, and the result says where the settings still stand. A slot whose skill cools from its use is almost never off cooldown,
so it gains little. Idle, held and shield slots build, and so do `cooldownFromEnd` skills while out and `cooldownAfter` skills before
their fixed time. That is the source's rule as fights model the skills, and the in-game checks will tell where the game's cooldown
flag differs.
