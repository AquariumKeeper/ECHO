# ADR 0063: the target's tier (High Priority Target, Weakest Link)

Status: Done, 2026-12-10: driven since `r236.candidate.1` (R236), adopted on the engine of #594 and #595. Accepted 2026-12-09 on R230's
readings (ShadeTech) and the owner's calls. Proposed the same day as a plan:
with ADR 0062's rows out with ShadeTech (R229), the owner chose the target's state next (2026-12-09): High Priority Target and Weakest
Link. Each reads a setting for whether the enemy shot ranks highest (lowest) among the enemies in combat; fights know each enemy's
target profile and which enemies are present, but nothing ranks them. R230 asked for the source's readings first.

## Context

The talents and what the pack does today:

| Talent | Kind | Text (pack) | Reads | Coverage |
| --- | --- | --- | --- | --- |
| High Priority Target | weapon talent | amplifies weapon damage by 125% to the highest ranking enemies currently in combat, by a three-tier hierarchy (Tier 1: Hunter, Rogue, Leader, Tank, Shield, Heavy Weapons, RPG, Medic, Controller, Warhound, Marauder; Tier 2: Support, Engineer, Bodyguard, Immobilizer, Bomber, Mini Tank, Drone Operator; Tier 3: any other enemy or skill proxy) | `high_priority_target_active` (x2.25 on `weapon_damage_multiplier`, mult 1.25) | `complete` (condition as a setting) |
| Weakest Link | gear talent | amplifies weapon damage by 30% to the lowest ranking enemies currently in combat, by the same hierarchy | `weakest_link_target_active` (x1.3, mult 0.3) | `complete` (condition as a setting) |

No rule in `simulation.json` sets either key, so a fight reads each setting as set throughout: every shot takes the bonus, or none
does, whichever enemy is shot and whoever else is there.

What fights have:
- **Each enemy's target profile:** the fight's `enemy_target`, or a sequence of the pack's 20 profiles, one per enemy. The player's
  state reads the profile of the enemy shot (`enemy_target` set to it), and stats can be read per profile as the fight starts (ADR
  0041: `victimArmorShare`).
- **Who is present:** one enemy at a time, the next arriving after a kill; or several at once, joining and dying, with counts of those
  present (ADR 0059, 0061).
- **Not in fights, nor in the pack:** an enemy's archetype. The profiles group the source's declarations by rank (normal, veteran,
  elite, named), health and armor, so a profile may hold archetypes of more than one tier.

## Questions for the source (R230)

1. **The tiers:** how the game ranks an NPC (archetype, class, a role override), and whether the hierarchy matches the text. For each
   of the pack's 20 profiles, its declarations' tier: one, or shares if mixed. Named bosses: their own tier or their archetype's?
2. **"Currently in combat":** which enemies count: those aggroed on the player, those alive within a range, or the whole encounter?
   Do enemy drones, turrets or other proxies count? An enemy not yet engaged?
3. **Who takes it:** every enemy of the highest (lowest) tier present, or one? With one tier present, or one enemy, do all take both
   bonuses?
4. **When it's read:** at each bullet, live as enemies join and die, or on a timer or an event?
5. **The bonus:** x2.25 and x1.3 as the pack has them, in which bracket, and on bullets alone or also blasts, ticks and skills?
6. **Both:** PvE values against the pack's, and any PvP difference.

## R230's readings

Answered 2026-12-09 in ShadeTech (`docs/reviews/R230_SOURCE_REVIEW.md`). In short, **(inf)** marking ShadeTech's
inferences:
- **The talents:** High Priority Target is on the Shroud, Weakest Link on the Overdogs gloves. Each is a skill script; the PvE values
  are the pack's (1.25 and 0.3), PvP 0.62 and 0.18.
- **The tier is the enemy's archetype,** nothing else (not rank, faction, health or armor). Tier 1 and Tier 2 match the text exactly.
  Tier 3 is 25 archetypes, soldiers and enemy turrets, hives, mines and the like; the small Warhounds rank below it; Black Tusk's
  assault and suicide drones, looters, dogs and props never rank and take neither bonus. Named bosses take their archetype's tier.
- **The profiles:** Tier 1 are 5, 6, 10 (32 of 33), 11 to 15, 17, 18 and 20; Tier 3 are 1, 2, 7, 8, 16 and 19. Three mix tiers:
  profile 3 is Tier 3 67.4%, Tier 1 20.7%, Tier 2 12.0%; profile 9 Tier 3 51.2%, Tier 1 33.2%, Tier 2 15.5%; profile 4 Tier 1 11 and
  Tier 2 11 of 24 (45.8% each), Tier 3 2 (8.3%). Shares are of declarations, not spawn rates.
- **Who counts:** each living hostile within 100 m of the player that the engine has "in combat with the player". Out of combat
  nobody counts.
- **Who takes it:** every counted enemy of the highest (lowest) tier; ties all take it. With one tier counted, or one enemy, each takes
  both bonuses.
- **When:** a 1 s timer re-ranks and moves the modifiers, so changes lag by up to 1 s; bullets read the modifiers as they land.
- **The bonus:** High Priority Target is x2.25 dealt on the player's projectiles toward that enemy, any of the player's weapons, not
  blasts, statuses or skills **(inf)**. Weakest Link is x1.3 **taken** by that enemy from any of the player's damage: bullets, skills,
  status ticks and blasts **(inf)**, wider than its text and the pack's weapon-only row.

## Decision

The owner's calls (2026-12-09):
1. **Mixed profiles draw:** in random fights, each enemy of profile 3, 4 or 9 draws its tier from the profile's shares as it arrives.
   Average-mode fights, which draw nothing, take the profile's largest share, the higher tier on a tie. Profile 4 is such a tie: R230's
   table gives 10 Leaders and an RPG (Tier 1) against 11 Engineers (Tier 2), though its section 7 says 11 Leaders; the rows request
   asks ShadeTech to settle it. On the table it takes Tier 1.
2. **At once, as ADR 0061:** the keys move at each arrival and death, not on a 1 s clock (overstating by up to 1 s a change), and every
   living enemy of the fight counts, without the 100 m (fights place their enemies well within it) or an "in combat" test.
3. **Weakest Link follows the source:** in fights, all the player's damage to the lowest-tier enemy takes x1.3 (weapon and skill
   hits, status ticks and blasts), as a damage-taken factor on that enemy (ADR 0061's `takenFactors`). Static and preview results keep
   the setting's weapon-only modifier. Marked as inferred; R230's in-game item 9 checks it.

So, in driven fights:
- **Every enemy holds a tier:** its profile's, or for a mixed profile its draw. The dummy is one enemy of the fight's `enemy_target`.
- **The two keys are held on enemies:** `high_priority_target_active` on each living enemy whose tier is the highest among the
  living enemies of the fight, `weakest_link_target_active` the lowest; ties all hold it. They are set as the fight starts and again
  at each arrival and death.
- **One enemy at a time, or the dummy:** the one enemy holds both keys throughout. Enemies yet to arrive don't count.
- **High Priority Target:** the player's shots at an enemy read its key, as other keys held on enemies are read (ADR 0061). Whether
  its x2.25 belongs on `projectile_weapon_damage_multiplier`, so blasts don't take it (projectile only), is for the rows.
- **Weakest Link:** a `takenFactors` row on its key, with a factor stat of 1.3, reaching every kind of the player's damage to that
  enemy; its static modifier gated to static results (`fight_context`, ADR 0023), so fights don't take it twice.
- The settings stand in static and preview results, and in fights without talent triggers.

## Plan

1. **Readings** (R230): sent as ShadeTech; answered in `e3da568`.
2. **The owner's calls:** made 2026-12-09, above.
3. **The engine:**
   - **3a, tiers:** a tier per profile in the pack, one or shares (say `simulation.targetTiers`), drawn per enemy as it arrives in
     random fights and the largest share in average ones. The draw comes only when a fight has tier keys, so other fights draw as
     before.
   - **3b, the keys:** rows naming a talent's key and its pick, highest or lowest (say `simulation.tierKeys`), held on each enemy by
     the comparison above, moved at arrivals and deaths, read by the player's shots at that enemy and by `takenFactors`.
   - **Built** 2026-12-09, both stages in one: `simulation.targetTiers` and `simulation.tierKeys` (PACK_SCHEMA_V2). Tiers are drawn
     in the fight's order on a stream of their own; with several at once, an enemy of a profile without a tier is refused. Fights
     driving talent rules are always random, so call 1's average half never arises in a fight (the largest share stays for a fight
     without a roll). The fight notes that the setting gives way. The committed pack has no rows yet, so nothing moves until they're
     adopted.
4. **Rows:** asked in R236 (ShadeTech), delivered as `r236.candidate.1` and adopted 2026-12-10, recorded in the ledger
   ("The target's tier in fights"). ShadeTech's figures reproduce (TargetTierRowsTests). They settled profile 4 (11 of 24 declarations
   Tier 1, 11 Tier 2 and 2 Tier 3), rounded profile 10 to Tier 1, and put High Priority Target's bonus on bullets alone.

## Consequences

Until the rows are adopted, fights read the two settings as today. Once they are, driven fights give the bonuses by the enemies
present (with one enemy at a time, both to every enemy, as the source has it), Weakest Link reaches all the player's damage in
fights, and static and preview results keep the settings.
