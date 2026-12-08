# ADR 0055: Tech Support, Shock and Awe, Galvanize and In Sync's skill half in fights

Status: Accepted, 2026-12-05, and done (R214's rows adopted 2026-12-06), after R212's readings (ShadeTech, `docs/reviews/R212_SOURCE_REVIEW.md`) and the owner's
calls. With ADR 0054's rows out (R211), the owner chose these talents next (2026-12-05): each turns on from an event fights already have
(a skill's kill, a status applied, a skill's use or hit), so they need rows more than engine work.

## Context

The talents and what the pack does today:

| Talent | Text | Key | Today |
| --- | --- | --- | --- |
| Tech Support (Perfect) | Skill kills increase total skill damage by 25% for 25 s (27 s) | `tech_support_active` on `total_skill_damage` | a setting; coverage `partial` on R35 ("buff duration: source 20 s, pack text 25 s"), the Perfect `complete` |
| Shock and Awe (Perfect) | Applying a status effect to an enemy increases total skill damage and repair by 20% for 20 s (27 s) | `shock_and_awe_active` on `total_skill_damage` and `total_skill_repair` | a setting; `complete` on R35, "condition as an assumption input" |
| Galvanize (Perfect) | Applying a Blind, Ensnare, Confuse or Shock to an enemy grants 40% (50%) of your armor as bonus armor to you and allies within 20 m (30 m) of that enemy for 10 s | `galvanize_active` on `bonus_armor_percent` | a setting; `complete` on R35 |
| In Sync (Perfect) | Hitting an enemy grants +15% (20%) skill damage for 5 s. Using a skill or damaging an enemy with a skill grants +15% (20%) weapon damage for 5 s. Doubled while both are on | `in_sync_weapon_hit_active` on `skill_damage`, `in_sync_skill_trigger_active` on `weapon_damage` | the hit half driven (`hit`, 5 s); the skill half a setting; four modifiers, each doubled one needing both keys |

No rule in `simulation.json` sets `tech_support_active`, `shock_and_awe_active`, `galvanize_active` or `in_sync_skill_trigger_active`,
so every fight reads the user's settings: off by default, and on throughout when set. "Confuse" is the planner's `disoriented`
(R132, R192: the Banshee's).

What fights have:
- **Events** that buff rules hear, as Wicked's row on `status_applied` and Feedback Loop's on `skill_use` (ADR 0044) do. Each belongs
  to the enemy being shot: area impacts, extra targets, area clouds and the other enemies a control status reaches send none of them.
  Under rotation, gear talents and the talents of the weapon in hand hear them.
  - **`skill_kill`:** a skill's kill of the enemy being shot. It counts a skill's own burn, bleed or poison tick, a known partial: by
    the source a burn or bleed tick isn't a skill kill (R77, Skilled `partial`). A skill's kills of other enemies are a `kill` to gear
    talents only. A `skill_kill` is also a `kill` to gear talents.
  - **`skill_hit`:** a skill's damaging hit on the enemy being shot, once per hit group. Each impact is a hit group, and so is each
    0.1 s batch of a continuous rate: a turret's or hive's rate sends one every 0.1 s while it deals damage. A status's own tick isn't
    one, so the Incinerator Turret and the Gas Bomber, whose damage is all status ticks, send none.
  - **`skill_use`:** each deploy of a skill, each charge of a stocked one. A shield's raise or cancel isn't one in fights (ADR 0044).
  - **`status_applied`:** a status newly going on the enemy being shot. A refresh of a running status isn't an application (R59).
    Sources:
    - the weapon's and talents' statuses, on bullets and on the second. A weapon talent's status armed by a `kill` (Eyeless, Head
      Scratcher) lands with the next hit, on the next enemy. A status landing with a killing bullet sets off nothing.
    - a skill's own burn, bleed or poison, at the end of its first 0.1 s batch: the Incinerator Turret's, the Firestarter's, the Burn
      Sticky Bomb's and the Airburst Seeker's burns; the Artillery Turret's, the Stinger Hive's and the Explosive Seeker's bleeds; the
      Gas Bomber's poison. Where a talent's run of the same status holds it (R63), the skill's fires as the talent's run ends.
    - a skill's control status on the enemy it reaches: the Shock Trap's and The Howl's shock, the Blinder Firefly's and the Blackout
      Seeker's blind, Riot Foam's ensnare, the Banshee's `disoriented`, the Jammer's and the EMP Sticky Bomb's disrupt.

    A blast's status (Apex Predator's `disoriented`) goes only on other enemies and sends nothing.
- **A filter on which status:** a buff rule on `status_applied` may name one status (`whileNewlyOn`, ADR 0046: Spontaneous Combustion's
  burn). It reads the statuses the bullet or second newly put on. A skill's applications, and Spontaneous Combustion's own burn roll,
  don't say which status they were, so such a rule doesn't hear them. ADR 0046's `onStatuses` takes a list, but only on status rules
  that apply at once.
- **Bonus armor follows the state** (ADR 0020): a key turning `bonus_armor_percent` on is gained as bonus armor under enemy fire, and
  lasts while the key holds. The same amount again changes nothing, so a renewal restarts the key's timer without refilling the armor;
  whether the game refills isn't in the data (R120).
- **Skills read their stats at the deploy:** a skill's damage, and its status's amount, are read as it deploys. Only a `rateRead` rate is
  read live, and a skill's own status keeps its first amount. A buff that a skill's kill or status turns on helps later uses, not the
  running one.
- **Fights without skills,** driven, keep rules on `skill_hit`, `skill_kill` and `skill_use` driven and off, with the talents named.
  Fights against a dummy have no kills, and control skills put nothing on it.
- **Allies** aren't in fights: Galvanize's `allyEffects` (`party_bonus_armor`) serve party results outside them. Nor is a distance to
  the enemy beyond the fight's distance.
- **Undriven fights,** and static and preview results, keep the settings.

## Questions for the source (R212)

0. **A first reading** of the eight talents on build 6644249 (Y8S4): listeners, attributes, PvE values and durations, and any PvP
   values. Tech Support's duration (R35 found 20 s against the pack's 25 s).
1. **Tech Support:**
   - Which kills count? Skilled's listener doesn't count a burn or bleed tick (R77, R83). Outsider's and Preservation's leave out
     kills by turrets, drones and hives (R85). Is Tech Support's listener one of those, or another?
   - Does a second kill restart the timer or add?
2. **Shock and Awe:**
   - Which statuses count, and from what source: weapon talents', skills' control statuses, skills' burns and poison, a blast's?
   - Is it a new application only, or a refresh too?
   - Does a second application restart the timer?
3. **Galvanize:**
   - Do skills' applications count, and weapon talents' (a Blind from Eyeless, a Shock from a mod)?
   - Is the bonus armor 40% of armor at the application? Does a second application restart it, refill it or add?
   - The range to "that enemy": does the wearer need to be within 20 m (30 m) of the enemy it applied the status to?
4. **In Sync's skill half:**
   - "Using a skill": R187 read that a shield's raise sends the same event as a use (inf, R160), and a cancel too. Does In Sync
     listen to that event? Each charge of a stocked skill?
   - "Damaging an enemy with a skill": a skill's hit only, or its status ticks too?
   - In Sync is a weapon talent: does its skill half work while its weapon is holstered?
   - How is the doubling built: are the two halves two buffs, each doubled while both are on (the pack's four modifiers)?
5. **When skills read the buffs:** do a running turret's or hive's damage and its status's ticks take a buff that turns on after its
   deploy, or only later uses?
6. **Rows and checks:**
   - Rows you'd propose. The planner's likely shape:
     - Tech Support: a buff on `skill_kill`.
     - Shock and Awe: a buff on `status_applied`, as Wicked's.
     - Galvanize: a buff on `status_applied` for the four statuses. That needs `whileNewlyOn` to take a list, and skills'
       applications to say which status they were.
     - In Sync's skill half: a buff on `skill_use` and `skill_hit`.
   - Engine fields they'd need.
   - In-game checks where the source can't say.

## What R212 found

Build 6644249, a structural reading (**inf** marks an inference):
- **Values:** all eight match the pack, except Tech Support's 20 s (the pack's text says 25 s; the Perfect's 27 s agrees). Tech Support
  and Shock and Awe add to Total Skill Damage (and Shock and Awe to Total Skill Repair), In Sync to Skill Damage and Weapon Damage, and
  Galvanize to bonus armor: the pack's stats. Each buff's renewal restarts its timer and doesn't add.
- **Tech Support** has Skilled's kill listener, condition for condition (R77): a kill or down by one of the 11 skill families, by any
  agent the player owns, or by a shield's ricochet, on any enemy. By the source a skill's own burn or bleed tick isn't one.
- **Shock and Awe** has Wicked's listener: any status newly going on any enemy, from the player or an agent the player owns. A refresh is
  read as not counting (R59, inf).
- **Galvanize** runs a skill script, not rules:
  - a listener on the player for the statuses it applies: Blind, Ensnare, Confuse (`disoriented`) or Shock, on a hostile;
  - every friendly within 20 m (30 m) of **that enemy** gets bonus armor of 40% (50%) of the wearer's max armor at the application;
  - the bonus lasts 10 s, or ends at the first 0.5 s check finding the recipient's bonus armor at 0;
  - one instance at a time, so a second doesn't add; whether it restarts or refills is engine code.
  - The Shock Trap, The Howl, the Blinder Firefly and the Banshee name the player as source (inf for the last two). Where Riot Foam and
    the Blackout Seeker apply theirs wasn't found. Weapon talents' statuses count (Eyeless, inf).
- **In Sync's skill half** hears a listed skill script's damage, an owned agent's bullets (a turret's, inf for others), or running a skill,
  but not the four shields. Status ticks and ricochets don't count. The doubling is the pack's four modifiers. Whether the half hears
  while holstered is engine code.
- **Skills** read these attributes as factors in their damage; when a running skill reads them is each script's own (as R209 item 8). A
  skill's status keeps the damage it was given (inf), as fights have it.
- **Rows:** the planner's shapes fit. The engine needs Galvanize's list filter and skills' applications naming their status; a range gate
  on the fight's distance; optionally an end when bonus armor reaches 0. In-game checks "(R212)" 1 to 8.

## Decision

The owner's calls (2026-12-05):
1. **Galvanize's sources:** Riot Foam's ensnare and the Blackout Seeker's blind count, with the four R212 confirmed. They are the player's
   own skills; coverage names it as an inference, and the in-game check (R212 item 4) settles it.
2. **Galvanize's range:** a gate on the fight's distance, with the rule's existing `within` (20 m, 30 m with the Perfect). A fight without
   a distance takes the range as met and says so.
3. **Galvanize's early end:** not built. Under ADR 0020 a renewal restarts the key without refilling, so the key holding its 10 s with
   the armor spent changes no result; coverage names it.
4. **Tech Support's kills:** fights' `skill_kill` as it is, as Skilled's: a skill's own status tick counts, a known partial named in
   coverage. No engine change, and no Skilled result moves.

Without a separate call:
- **Each talent's rule:** Tech Support a buff on `skill_kill`, 20 s (27 s); Shock and Awe a buff on `status_applied`, 20 s (27 s); Galvanize
  a buff on `status_applied` for its four statuses within its range, 10 s, on `bonus_armor_percent` (ADR 0020); In Sync's skill half a
  buff on `skill_use` and `skill_hit`, 5 s. Each renewal restarts the timer.
- **What stays out,** in coverage: kills, statuses and hits on enemies other than the one being shot; ricochets; downs; allies; a refresh
  counting; In Sync's skill half while holstered (fights hear a weapon talent only in hand); the PvP values.
- **Fights without skills:** Tech Support and In Sync's skill half are driven and off there; Shock and Awe and Galvanize hear the weapon's
  statuses.

## Plan

1. **Readings** (R212, readings only): sent as ShadeTech, answered in `8b3f6d7`.
2. **The owner's calls,** and this ADR accepted. Done (2026-12-05).
3. **The engine:**
   - a buff rule on `status_applied` may name several statuses, any of which newly on gains it;
   - a skill's applications (its control status on the enemy it reaches, its own burn, bleed or poison) say which status they were, so
     such a rule hears them.

   Built (2026-12-05) as `whileAnyNewlyOn`: a list on such a buff, heard from every source (bullets, the second, an `applyNow` roll, a
   skill's control status and its own status). `whileNewlyOn` keeps hearing only the bullet's and second's own, as ADR 0046 has it.
4. **Rows (R214):** the four rules (each talent and its Perfect), the text and coverage of the eight talents and their settings, and
   figures. Then their adoption, recorded in the ledger. R214 sent as ShadeTech (2026-12-05): ten rows, In Sync's skill half
   one on `skill_use` and one on `skill_hit` for each talent, all passing `pack validate` on the committed pack. Done: answered in
   ShadeTech with the ten rows as asked (`r214.candidate.1`), and adopted with `r216.candidate.1`, which sits on it. The
   eight talents are `partial`.

## Consequences

Until the rows are adopted, fights read the four settings as today. Once they are, driven fights turn the keys on from their events,
and the result says where the settings still stand. A driven fight without skills then reads Tech Support and In Sync's skill half as
off, while Shock and Awe and Galvanize still hear the weapon's statuses. Galvanize's bonus armor follows its key under enemy fire, only
within its range of the enemy. Allies stay outside fights.
