# ADR 0066: repairs from skill damage (Refactor)

Status: Done, 2026-12-10: driven since `r238.candidate.1` (R238), adopted on the engine of #598. Accepted the same day on R237's readings
(ShadeTech) and the owner's calls. Proposed the same day as a plan: with ADR 0063's and ADR 0065's rows out with ShadeTech (R236, R235), the owner chose the Refactor gear
set next (2026-12-10). Its four-piece bonus repairs the player from the damage their skills deal, which fights total but never repair
from. R237 asks for the source's readings first.

## Context

The set and what the pack does today:

| Piece | Text (pack) | Stats | Coverage |
| --- | --- | --- | --- |
| Return to Sender (4 pieces) | repairs of 10% of the damage dealt by your skills; your allies get 20% (PvP 5%, 10%) | `return_to_sender_self_share` 0.1, `return_to_sender_ally_share` 0.2 | `complete` |
| Increased Interest (chest) | the repairs go from 10% to 25%, and from 20% to 35% (PvP 15%, 20%) | the shares, 0.15 more each | `complete` |
| Over-engineered (backpack) | at full armor, repairs from Return to Sender give bonus armor, up to 80% of total armor; not for allies | `return_to_sender_bonus_armor_cap` 0.8 | `complete` |

Two budgets (`return_to_sender_self_budget`, `return_to_sender_ally_budget`) multiply the shares by a setting, "Return to Sender
Eligible Skill Damage" (`return_to_sender_skill_damage`, 0 by default). Nothing else reads it.

Fights run with the set and never repair from it, whatever the setting. A throwaway fight with the six pieces, an Assault Turret and an
Explosive Seeker Mine (60 s, enemy fire, driven, 20 fights) came out the same at a share of 10% and of 25%, with the setting at 0 and
at 1,000,000. So a Refactor build's survival is understated: at that build's 33,627 skill DPS, 10% is up to 3,363 armor a second
against 660,000 armor, and 25% is up to 8,407.

What fights have:
- **Skill damage as it lands:** an impact, a continuous batch and a skill's own status tick on the enemy being shot; an impact's area
  and extra targets on others. Each is cut to what the enemy has left. A skill's status passed to other enemies ticks with the
  talents' damage, not the skills'.
- **Repairs from damage:** weapon critical hits (`weapon_crit_repair_share`) and the shield's share of each shot (ADR 0026), both of
  the damage dealt, and a landed impact's own repair (ADR 0028). Each is capped at what's missing.
- **Bonus armor:** timed grants, and lasting armor without an end, up to a cap (ADR 0021: Headache).
- **Not in fights:** allies.

## The source's answers (R237)

- **Which damage:** what the player's skills deal to hostiles: their hits and blasts (each enemy), and the shots of the Assault Turret,
  the Sniper Turret and the Striker Drone. Probably not (inferred): status ticks, the Oxidizer's cloud (a talent rule in the source),
  talents' explosions, and the Deflector's ricochets.
- **When:** it gathers, and is repaired every 0.5 s from the fight's start.
- **The repair:** armor only, unscaled, with no cooldown and no cap but full armor. Damage dealt at full armor isn't kept.
- **Over-engineered:** armor is tested after that tick's repair; if it's full, the player's bonus armor becomes the lower of all of it
  plus the whole repair, and 80% of max armor. It has no end and doesn't decay.
- **Other talents:** Empathic Resolve takes the repair, below full armor (inferred); Protector doesn't read repairs.
- **PvE** matches the pack. **PvP doesn't:** the source has 10% and 15% (20% and 25% with the chest piece), bonus armor up to 50%,
  Status Effects 8% and Skill Damage 16%. Allies are within 45 m (30 m in PvP). The rows request asks for the text.
- **In game:** 13 checks, in the request's review.

## The owner's calls (2026-12-10)

1. **Which damage:** hits only. Skill hits, blasts on every enemy in their area, and turrets' shots repair; a status's ticks (burn,
   bleed, poison) and the Oxidizer's cloud don't.
2. **Killing hits:** what the enemy had left, with no overkill.
3. **Over-engineered, the repair that fills armor:** the whole repair becomes bonus armor too.

## The engine, as built

`simulation.skillDamageRepairs` (docs/PACK_SCHEMA_V2.md): `{ "talent", "share", "every", "bonusArmorCap"?, "except"? }`, one row a
talent. Return to Sender's is `return_to_sender_self_share` every 0.5 s, with `return_to_sender_bonus_armor_cap` and the Oxidizer left
out. The stats are read from the build as the fight goes, so the chest piece's share and the backpack's cap need no rows.

- **In fights with skills under enemy fire,** driven or not: the repair has no trigger to drive. Other fights deal or take nothing that
  matters to it.
- **What gathers** is the damage of a skill's impacts, on every enemy they reach, and its continuous damage, each cut to what the enemy
  has left. A kill outright (R146, The Howl's) deals no damage, so it adds nothing.
- **Each tick** comes after every other event at its time. The repair reads the share then. While the player is down it's lost.
- **Over-engineered's bonus armor** has no end, as ADR 0021's, and shares its cap with all the player's bonus armor.
- **A repair of anything** sends `talent_repair`, for Empathic Resolve.
- **All-status skills repair nothing:** fights model the Incinerator Turret's and the Gas Bomber's damage as a status's ticks alone, so
  neither repairs. The source agrees on the Gas Bomber; the Incinerator's flame probably repairs by it, but no fight deals that apart
  from its burn (R238: about 26,544 a second at tier 0, a quarter of the burn's; adding it is the owner's call). A skill with both (the Firestarter) repairs from its impact.

## Questions for the source (R237)

1. **Which damage:** a skill's impacts, continuous damage and the statuses it applies (a Firestarter's burn, a cloud's poison); a
   turret's, drone's or hive's own hits; explosions and statuses talents add to a skill's hit; hits on other enemies in its area; a
   shield's. Is damage to an enemy's armor, health, shield, weak points and props all counted?
2. **How much:** the damage after the enemy's armor and resistances, or before? On a killing hit, the whole or what was left?
3. **When:** at each hit at once, or gathered on a timer or repaired over time? Any cooldown or cap?
4. **The repair:** does it go to armor alone, or to health too? Is it scaled by Repair Skills, or anything else on the player? Does it
   stop while the armor is broken, or the player is down?
5. **Over-engineered:** does it need armor already full as the repair comes, or does what's left over from filling it count? Is the
   80% of maximum armor a cap on this bonus armor alone or on all the player's? How long does it last, and does it decay?
6. **Other talents:** does the repair count as the player's own for talents on repairs (Empathic Resolve, Protector and the like)?
7. **Both:** the PvE values against the pack's, and anything that differs in PvP.
8. **In-game checks** for what the source can't settle.

## Likely shape (as proposed)

Once R237 answers and the owner has made the calls, in fights under enemy fire:
- each part of the player's skill damage, as it lands, repairs `return_to_sender_self_share` of what it dealt, as a critical hit's
  repair does, read from the build like its other repairs;
- with Over-engineered, what the source says counts at full armor becomes bonus armor, up to the cap;
- the ally share stays out, with a note, as fights have no allies; static and preview results keep the setting.

## Plan

1. **Readings** (R237): sent as ShadeTech, answered in `7477643`. Done.
2. **The owner's calls.** Done.
3. **The engine:** the repair and Over-engineered's bonus armor. Done.
4. **Rows** (R238): `r238.candidate.1`, adopted. Done.

## Consequences

A Refactor build with skills survives longer under enemy fire. No fight without the set changes. ShadeTech's fights reproduce
(RefactorRowsTests): an Assault Turret at tier 6, 60 s against Elites landing 10% of their shots, where 97% of fights ended in a down:
766,831 armor repaired and 56.5% down with the four pieces, 1,715,846 and 4% with the chest, and 3% with the chest and backpack.
