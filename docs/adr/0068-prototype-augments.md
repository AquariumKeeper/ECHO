# ADR 0068: Prototype augments in fights

Status: Accepted, 2026-12-11; done 2026-12-12. Proposed the same day; R241 gave the readings and the owner made the calls. Stage 1 (Echo and
Paradox) and stage 2a (Synesthesia) are done: their rows came with `r244.candidate.1` (R244), adopted 2026-12-12 with `r245.candidate.1`.
Stage 2b (Amalgam) is done: its row came with `r246.candidate.1` (R246), adopted 2026-12-12. Stage 2c (Anomaly) is done: its row came with
`r247.candidate.1` (R247), adopted 2026-12-12. The owner made Quantum's and Atomize's calls on 2026-12-12. Stage 3 (Quantum) and stage 4
(Atomize, the pack's change alone) are done: both came with `r248.candidate.1` (R248), adopted 2026-12-12.

## Context

A Prototype item can hold one of nine augments. Copies add up, over the six gear pieces and the weapon in hand, and a normalized activity
turns them off. ShadeTech described all nine on 2026-10-30 (its AUGMENT_EFFECTS.md). Fights never took that up:

| Augment | Text (pack), levels 1 to 10 | Static results | Fights |
| --- | --- | --- | --- |
| Echo | 1.2% to 3% of bullets deal their damage twice | in practical DPS | **refuse** (`shot-mechanic-unsupported`) |
| Paradox | 1.5% to 6% of bullets put 2 rounds back | in practical DPS | **refuse** (`shot-mechanic-unsupported`) |
| Amalgam | 1.6% to 4.3% of bullets apply a random status; 5 s cooldown | nothing | nothing |
| Synesthesia | 5% to 14% of bullet hits cut skill cooldowns by 0.2 s | nothing | nothing |
| Anomaly | 4% to 8.5% of skill damage heals you | nothing | nothing |
| Quantum | 1.6% to 4.3% of damage taken makes you immune for 2 s | nothing | nothing |
| Atomize | 12.5% to 21.5% grenade radius and damage | nothing | nothing (fights have no grenades but Toxic Delivery's) |
| Trapper | 5% to 14% status duration | in the stat | played |
| Entropy | 5% to 14% of base total armor as health | in the stat | played |

The random build sweep found it on 2026-12-11, once its builds had Prototype items. The talent and skill surveys never looked at augments. A fight now
names an augment that refuses it, and notes those that do nothing.

The text is the pack's. Build 6644249 changed Quantum's effect to 70% damage resistance for 2 s, ShadeTech says.

## What fights already have

- **Rounds put back** as a shot lands (Boomerang, ADR 0065), and repairs from skill damage (Refactor, ADR 0066).
- **Statuses** that bullets put on enemies with a chance and a cooldown, and the **statuses' damage**.
- **Running skill cooldowns,** which Hard Wired (ADR 0044) and Overclock (ADR 0056) cut.
- **Resistance** to enemy damage for a while, from driven keys.

None of these takes its size or chance from an augment yet, and no rule belongs to a Prototype item in place of a talent or a set. A
second hit from a bullet, Echo's, is new.

## Questions for the source (R241)

For each: what it rolls on (a shot, a bullet or a pellet, hit or miss), what it applies to, its limits, and whether what it does sets off
talents. R241 has them in full.

## Readings (R241)

- **Echo:** bullets only, one roll for each pellet that lands. The second hit is the first's own dealt amount, on the same enemy and body part.
  Its `1 / 0.333` factor is the PvP damage factor (inference, firm). It's the player's damage but no bullet, so it can't echo itself, and
  talents that listen for bullets don't hear it.
- **Paradox:** one roll for each shot fired, hit or miss, adding 2 rounds to the magazine. The cap, the last round and where the rounds come
  from are engine code.
- **Synesthesia:** one roll for each pellet that lands; 0.2 s off every running cooldown.
- **Quantum:** any damage taken rolls, at most once a second; a success is 70% less damage taken (a factor of 0.3) for 2 s, with no renewal.
- **Amalgam:** one of six statuses, evenly, on a successful roll for a bullet's hit, then 5 s without rolls.
- **Anomaly:** heals the player by its share of the damage the player's skills deal, and of what their agents deal from 2 s after a use.
- **Atomize:** adds to Grenade Damage, in the bracket Toxic Delivery and Explosive Delivery read.
- **Augment Efficiency** (new in this build, not in the pack) raises every leveled value.

## Decisions

The owner's calls (2026-12-11):
1. **Echo's copy is the hit's own:** what the pellet dealt, crit and headshot included. The `1 / 0.333` is PvP only.
2. **Echo's copy counts as the player's damage and kills,** but isn't a bullet: talents that count bullet hits, or need a weapon kill, don't
   hear it. Talents that hear any kill do.
3. **Paradox never passes a full magazine,** and a refill on the last round stops the reload, as Boomerang's returned round does (ADR 0065).

And for the next stages (2026-12-11):
4. **Synesthesia cuts skill cooldowns only,** the shield's included; talents' cooldowns aren't skill cooldowns.
5. **Anomaly heals armor first,** then health, as the planner's armor repairs do.
6. **Copies add only the chance.** The fixed values stay one copy's: Paradox's 2 rounds, Quantum's 70%, 2 s and 1 s, Amalgam's 5 s and
   Synesthesia's 0.2 s.
7. **Amalgam rolls for each pellet that lands,** as Echo and Synesthesia do, with the six statuses as fights know them.

And for the last stages (2026-12-12):
8. **Quantum rolls on enemy hits and status ticks on the player,** and cuts both while it's on (unlike Stoic, whose factor leaves ticks
   alone). Hits on a deployed shield don't roll.
9. **The damage that wins Quantum's roll lands in full;** the cut starts with the next.
10. **Quantum's 0.3 multiplies** with the player's resistances and other damage-taken factors, Stoic's among them.
11. **Atomize adds to grenade damage,** the term Toxic Delivery's and Explosive Delivery's damage read: the pack's change alone. Its radius
    isn't played.

After the rows (2026-12-13):
12. **Anomaly's heal is a repair of the player's own:** talents on the player's repairs hear it (`talent_repair`), as Refactor's repair
    (ADR 0066). Empathic Resolve's gate reads the armor before the heal, so it hears heals below full armor (R247: the source points that
    way). The pack's text for the augment still says otherwise until ShadeTech's next text change.
13. **An augment does nothing in a fight** when the stats that read it are read only by talents' fight rows the build lacks: Atomize without
    Toxic Delivery or Explosive Delivery.
14. **The Incinerator Turret's flames stay out** (R247 says fights understate it; ADR 0066).
15. **Augment Efficiency** is asked of ShadeTech (R249). It came with `r249.candidate.1`, adopted 2026-12-13: an input for the user's total,
    and each augment's stat as `(1 + augment_efficiency)` times the sum the Prototype items add to. Only leveled values scale; the fixed
    ones (Paradox's 2 rounds, Quantum's 0.3, 2 s and 1 s, Amalgam's 5 s, Synesthesia's 0.2 s, Anomaly's 2 s) don't, so no engine field is
    needed. An augment's own value is the stat named by its ID where the pack has one: what reads that stat is what the augment does, so
    the note naming augments that do nothing looks through the scaled stat to its readers (R249 found it otherwise named none).

Settled as they are (2026-12-13), each an in-game check until a reading says otherwise:
16. **Synesthesia's 0.2 s stays flat,** as a cooldown grant: Skill Haste doesn't scale it, and it doesn't shorten a stocked skill's recharge
    (R244: both open in the data).
17. **Statuses go on for their full length on every enemy:** no resistance shortens Amalgam's statuses on elites or named enemies, and its
    5 s isn't spent on a status the enemy can't take (R246). Since `r269.candidate.1` (ADR 0075) enemies resist them as any status.
18. **A shock deals no EMP damage,** Amalgam's or any other, until an in-game check or R160's EMP checks settle it (R246).

The owner's call (2026-12-14):
19. **Augment Efficiency is one input per source,** not one total: the Optimizer count (6% each, with its 3.5% Critical Hit Damage), the
    Tuner (12%), the ISAC core step and Augmented Track V. The planner sums them into `augment_efficiency`, in place of the user's
    total. Asked of ShadeTech in R254, and built: `r254.candidate.1`, adopted 2026-12-16, with the Optimizer's 3.5% Critical Hit Damage
    each in `critical_hit_damage`. Whether Efficiency stays on where augments are off needs no call: R249 found it has nothing to scale
    there. Left out, as R254 names: the Tuner's trade (the attribute it replaces, and its armor), the Optimizer count's tie to the items
    carried, and Track V's 30% on Hazard Protection, which the pack doesn't model.

## Engine fields

Stage 1 (built 2026-12-11), in PACK_SCHEMA_V2.md:
- `simulation.hitEchoes`, `{ "augment", "chanceStat" }`: each pellet that lands draws once, on its own stream, against the stat read from
  the weapon in hand's state. A success deals what the pellet dealt again, as talent damage; its kill is settled as a blast's (ADR 0013).
- `simulation.shotRefills`, `{ "augment", "chanceStat", "rounds" }`: each shot fired draws once, on its own stream. A success puts the rounds
  back as Boomerang's round comes back.
- The static estimates refuse a fight that doesn't play them, as before. A driven fight plays a chance stat a row reads, and Paradox's
  `practical_rounds_returned_per_shot` where the refill rows account for all of it, so the pack needs no gate: a formula can't read
  `fight_context`.

Stage 2a (built 2026-12-11), in PACK_SCHEMA_V2.md: `simulation.hitCooldownCuts`, `{ "augment", "chanceStat", "seconds" }` (Synesthesia):
each pellet that lands draws once, on its own stream; a success takes the seconds off every skill cooldown running.

Stage 2b (built 2026-12-12), in PACK_SCHEMA_V2.md: `simulation.hitStatuses`, `{ "augment", "chanceStat", "every", "statuses" }` (Amalgam):
each pellet that lands draws once, on its own stream, while the row isn't waiting; a success starts `every` seconds without draws and puts
one of the statuses, picked evenly, on the enemy as the player's, for its duration scaled as the player's statuses are. Amalgam's row would
list R241's six with their durations on an enemy: bleed 10 s, blind 7 s, burn 7 s, disorient 10 s, disrupt 15 s and shock 5 s. Burn and
bleed tick the pack's status damage; the shock's own damage, left open by R114, isn't played.

Stage 2c (built 2026-12-12), in PACK_SCHEMA_V2.md: `simulation.skillDamageHeals`, `{ "augment", "share", "except", "agents", "agentDelay" }`
(Anomaly): in driven fights with skills under enemy fire, the damage the player's skills deal as they hit heals the player at once by the
share, read from the weapon in hand's state: armor first, then health, and a heal past full is lost. A status's ticks and the skills in
`except` don't heal (R241: the Oxidizer's cloud is a talent rule's). A skill in `agents` (R241: turrets' and drones' bullets) heals from
`agentDelay` seconds (R241: 2) after the first use of either skill made while its agent is out, or up to that long before it came out. R241's
100 m sphere isn't played: an agent is taken to be near. Neither Repair Skills nor Incoming Repairs scales it (R241; the owner's call on
Incoming Repairs, skill repairs only). A heal sets off no event: R241 doesn't say whether a talent hears it.

Stage 3 (built 2026-12-12), in PACK_SCHEMA_V2.md: `simulation.takenCuts`, `{ "augment", "chanceStat", "factor", "duration", "every",
"lockout" }` (Quantum): in driven fights under enemy fire, each enemy hit or status tick on the player who isn't down draws, after it lands,
on its own stream against the chance read from the weapon in hand's state, unless the row drew less than `every` seconds before (R241: 1)
or its cut is on or ended less than `lockout` seconds before (R241: 0.1). A success multiplies the damage taken by `factor` (R241: 0.3) for
`duration` seconds (R241: 2), after the player's other factors. Damage while the player is down neither draws nor is cut.

## Shape

Once R241 answers and the owner has made the calls, in the order builds gain most:
1. **Echo and Paradox,** which refuse every fight today: a bullet's chance to deal its damage again, and to put 2 rounds back.
2. **Anomaly, Synesthesia and Amalgam,** in fights that have what they act on.
3. **Quantum,** under enemy fire.
4. **Atomize,** as a term of the grenade damage the pack already has: the pack's change alone.

## Plan

1. **Readings** (R241): answered.
2. **The owner's calls:** made, for every augment and copies (Quantum's and Atomize's on 2026-12-12).
3. **The engine:** stage 1 (Echo and Paradox) built; stage 2a (Synesthesia) built; stage 2b (Amalgam) built; stage 2c (Anomaly) built;
   stage 3 (Quantum) built. Atomize needs none.
4. **Rows:** stage 1's and stage 2a's adopted with `r245.candidate.1`, stage 2b's with `r246.candidate.1`, stage 2c's with
   `r247.candidate.1`, stage 3's and stage 4's with `r248.candidate.1`; ShadeTech's figures reproduce.

## Consequences

None yet beyond the messages. With the rows, builds with Echo or Paradox can fight; the frozen prototype builds that refuse for Echo then give
results, so the frozen compare's split of results and refusals changes.
