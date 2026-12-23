# ADR 0079: Septic Shock and Tenacity

Status: Accepted, 2026-12-22, with the recommended answer to each question below. The owner chose both the same day as the next work, over four smaller talents, bullets reaching other enemies,
or pausing (SIMULATOR_COVERAGE_SURVEY.md, "Refresh, 2026-12-22").

## Context

Two exotic weapons have a main effect fights leave out. ShadeTech read both before a request was sent (SCORPIO_EAGLE_SOURCE_REVIEW.md,
ShadeTech). **(inf)** marks its inferences.

**Septic Shock** (the Scorpio), read from its two scripts:

| Hitting shot on one enemy | Effect | Length, by the share of 8 pellets that hit |
| --- | --- | --- |
| 2nd | Poison | 1.75 s + 3.9375 s × share |
| 4th | Disorient | the same |
| 6th | Shock | 2.25 s + 5.0625 s × share |
| 8th | +20% damage taken, from any source, as a factor | to the cycle's end |

- A shot counts when at least one pellet hits. Each enemy has its own count, and each effect comes once a cycle.
- **The share is the cycle's first hitting shot's,** for all three lengths. The tooltip says the applying shot's.
- **The cycle ends** 10 s after its 9th hitting shot, or 10 s after its last if there are fewer. Shots past the 9th don't extend it. The next
  hitting shot starts a new one.
- It counts only while the Scorpio is in hand. A running cycle stays on the enemy through a swap.

Fights play only the +20%, as weapon damage, for 10 s from every 8th hit, and repeat the count without a cycle.

**Tenacity** (the Eagle Bearer) is game code. The attributes and the HUD give:
- **Start:** a headshot kill, for 15 s.
- **The share of damage taken that's delayed:** 40%, +1% a body shot and +5% a headshot, up to 80%. It builds before the buff starts (inf).
- **Kills during it:** each of 3 removes a third of the total delayed (inf).
- **The end:** what's left lands, and can down the player.
- **A reload** takes 33.33% off the share, not off the damage held (inf).

Fights play none of it. The files don't say how the damage lands: at once or over time, on armor first or not, resisted again or not; whether
another headshot kill restarts the 15 s; whether the kill that starts it counts; whether the share keeps building during it, or fades; and
what a swap does.

## The design

**Stage 1, a status cycle on each enemy** (Septic Shock): a pack row names a talent, the steps (which hitting shot, which status, and its
length at no pellets and at all of them), the pellets that count as all, the shot from which a key is held, and the cycle's last counting
shot and length.
- The count and the first shot's share stay on the enemy, as its statuses do (ADR 0011), and end with it.
- Each status goes on as the player's own, so talents hear it, the enemy's resistance shortens it (ADR 0075), and disorient and shock stop
  its fire (ADR 0078).
- Status Effects lengthen it, as fights do for every talent's length. The source passes these lengths itself, and doesn't say.
- The key feeds `simulation.takenFactors`, so the +20% is on everything the enemy takes: bullets, skills, ticks and blasts.
- Fights' shots hit only the enemy being shot, so only it counts. The source counts every enemy a shot's pellets hit.

**Stage 2, delayed damage** (Tenacity): in driven fights under enemy fire, a share of each hit's damage goes into a held amount in place of the
player's armor and health while the buff runs. Kills take from it, and what's left lands as the buff ends. The share builds and falls with
the shots, on its own count.

Both change results only for builds with these weapons.

## Questions for the owner

Answered 2026-12-22, each as recommended: the script's first shot; Tenacity settled as listed; Reassigned left until an in-game check.

1. **Septic Shock's lengths:** from the cycle's first hitting shot, as the script reads, or from the shot that applies each, as the tooltip says?
   I recommend the script.
2. **Tenacity's open points:** settle them with the simplest reading of the text, or wait for an in-game check? I recommend settling them:
   - what's left lands at once as the 15 s end, on armor and then health, and isn't resisted a second time;
   - another headshot kill during the buff counts as a kill, and doesn't restart it; the kill that starts it isn't one of the 3;
   - the share builds from every hit with the Eagle Bearer, before the buff and during it, doesn't fade, and goes back to 40% as the buff ends;
   - a reload takes a third of the share, but never below 40%;
   - the buff runs on through a swap.
3. **Reassigned's unspent rounds** (from the same review, ADR 0072): by the script a grant hands out the rounds still unspent again, so with
   none fired the sidearm gets 1, then 2, then 3 more (inf). Build it? It matters only when the sidearm goes unfired between grants. I recommend
   leaving it until an in-game check.

**Decided without asking:** Paradox stays at one draw a shot on shotguns. ShadeTech reads a draw for each pellet as more likely (inf), but that
would nearly remove a shotgun's reloads, so it waits for the in-game check it asks for.

## Plan

1. This ADR, with the owner's calls. (Done.)
2. The engine, a stage at a time, with tests.
   - Stage 1 built 2026-12-22: `simulation.statusCycles` (PACK_SCHEMA_V2.md). Septic Shock's row, as read: 8 pellets; poison at 2 and disorient
     at 4 (1.75 s + 3.9375 s), shock at 6 (2.25 s + 5.0625 s); the key from shot 8; the last counted shot 9; 10 s. It takes the place of the
     talent's trigger rule, and its +20% moves from weapon damage to a stat a `takenFactors` row names.
   - Stage 2 built 2026-12-22: `simulation.damageDelays`. Tenacity's row, as read: 15 s; 40%, +1% a body shot and +5% a headshot, up to 80%; 3
     kills; 33.33% off the share at a reload. Two details follow from fights' own rules: a down drops what's held, and what lands is heard by
     talents as damage taken, as a status's tick is.
3. The rows from ShadeTech, adopted byte for byte. The same request asks for Grenade Radius to take Atomize (the owner's call of 2026-12-22,
   below) and for Fireworks Show's coverage line on drawing an enemy twice to go (ADR 0077).

**Also decided 2026-12-22, by the owner:** Atomize widens a thrown grenade, as the source has it, as well as raising its damage. Explosive
Delivery's radius stays as it was decided on 2026-12-12.

   - Adopted 2026-12-22 as `r278.candidate.1`. ShadeTech found nothing in the files against the owner's calls or the engine's choices. Fireworks
     Show's line went with `talent-text.candidate.1`.

## Consequences

- The Scorpio poisons, disorients and shocks what it shoots, so it takes less fire, and its +20% also raises skills and statuses.
- The Eagle Bearer's player lasts longer when kills keep coming, and can go down when the delayed damage lands.
