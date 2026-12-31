# Attribution and limits

Character Planner is an unofficial fan tool. It is not affiliated with, endorsed by or
sponsored by Ubisoft or Massive Entertainment. Tom Clancy's The Division 2 is a trademark
of Ubisoft Entertainment; game content and artwork belong to their owners.

## Game data

Gear, weapon, attribute, set, talent, skill and weapon-mod compilations are adapted from
[Division 2 Community Data Hub game data](https://github.com/div2hub/game-data), licensed
under [Creative Commons Attribution 4.0 International](https://creativecommons.org/licenses/by/4.0/)
(`licenses/division2-data-CC-BY-4.0.txt`). That license covers the Hub's compilation, not
Ubisoft or Massive game content.

The planner changes the data: it renames source IDs, converts percentages to fractions,
maps slot compatibility to planner choices, turns set and mod entries into stat
modifiers, and applies reviewed corrections. Corrections cite Ubisoft's published patch
notes and research checked against in-game readings.

Other community references:

- Skill damage and cooldown baselines: the community Division 2 gear spreadsheet (Skill
  List, "Last Updated by IC3SO TU27").
- Armor and health baselines: the
  [level-40 armor table](https://www.f-space.de/mdwiki/spiele/division2.html) and the
  [Division 2 gear calculator](https://github.com/ImThatTeriyaki/Tom-Clancy-The-Division-2-Gear-calculator).

## Artwork

The released app ships no game artwork. The application icon and the pack's eight slot
images are original work by Shade-Tech contributors under the MIT license
(`licenses/shadetech-artwork-MIT.txt`); the pack's `presentation.json` records each
image's source. Everything else (talents, skills, specializations, items) is shown with
symbols the app draws itself, which are original to this project and share its license.
More original artwork from the data project is planned.

Earlier development packs registered game artwork, which belongs to Ubisoft / Massive
Entertainment. It was never included in a release, and the adopted pack no longer
registers any of it.

## Software

The app's own code and documentation are under the MIT license (`LICENSE` in the source,
`LICENSE.txt` in a release). That license doesn't cover third-party material: the Division 2
Community Data Hub data compilation (CC BY 4.0), artwork and research data from other
contributors, or game content, names and artwork owned by Ubisoft and Massive Entertainment.
Each keeps its own terms, listed here and in the `licenses/` folder. The app is built
with .NET and Avalonia and ships their runtime libraries; the licenses and notices of
everything bundled are in the release's `licenses/` folder, listed in its README.

## What the planner estimates

The planner estimates configured builds and the conditions you set in the Assumptions
tab, and its combat simulator plays them through timed fights. Known limits:

- **Each result lists its own limits.** Read them: they say what that fight assumed.
- **Weapon falloff:** fights at a set distance use each weapon's source floor, falling in
  a straight line from optimal to long range. One weapon, the Cooler, has no source floor, and the
  line's shape needs in-game readings. Fights with no distance have no falloff.
- **Stat screen estimates:** Build Time to Kill and similar figures outside a fight ignore
  headshots, falloff, cover and enemy resistances.
- **Enemies:** cadence and hit rates are estimates, and only the enemy you shoot at takes your
  bullets. Statuses last less on enemies that resist them, by the target profile, and never
  grow weaker with repeats. Hunters, Rogue Agents and Aaron Keener take half of explosive
  damage, and Jasinski none of fire's direct hits, by the game files, not yet read in game. Enemies stay at their distance, and
  which enemy you shoot follows a fixed pattern. Talents whose effects reach enemies you aren't shooting (blasts, spreads, Negotiator's
  Dilemma's share, True Patriot's colours, Ostracize's mark) need several enemies at once, and some a spacing
  or a distance. Skills, swaps and
  kits have no priority list: a skill is used as soon as it's ready, under its "Use when"
  row's condition, a repair skill once your armor is below full.
- **Skills:** each use reads your build as it deploys and keeps that, but for the Assault
  Turret, Stinger Hive, Oxidizer, Fixer and Striker Drone, read as they go. Only reviewed skill
  mods are offered, but most mods and many formulas come from the game files and haven't
  been read in game, and some
  look odd, such as hives counting Skill Health twice. In fights Overcharge comes only from the talents
  that give it (Energize, Future Perfect, Combat Medic, One in the Hand), and a
  shield stays fixed during one. For Companion and Bond, your turrets, hives, Smart Covers
  and the drones that stay with you count as near you wherever they'd stand. How a grade of
  Expertise adds up comes from the game files; Hive charge recovery and support-buff
  aggregation are unresolved.
- **Grenades:** a fight throws one kind, only when you choose it. Its fuse and falloff come
  from the game files. How long a throw stops your gun (0.75 s) is an assumption, its flight
  time is left out, and nothing staggers or suppresses.
- **Talents:** some set and talent interactions aren't modeled; an unmodeled effect keeps
  its description.

`IN_GAME_CHECKLIST.md` lists the in-game readings that would settle the open values.
