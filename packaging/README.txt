Character Planner 0.2.0-beta.16 — tester release

To start, double-click CharacterPlanner.Desktop.exe. It opens the build editor; its
Simulate tab runs combat simulations against targets, with optional enemy fire,
repairs, shields and trigger-driven talents, within the model limits each result
lists. Keep the packs folder beside it: the app reads the game data from there.

CharacterPlanner.Cli.exe is the command-line version and answers every command in
JSON. Run "CharacterPlanner.Cli.exe describe" for its commands: catalog browsing,
build creation, editing, resolution, sharing, comparison, upgrade ranking and
simulation, the saved-build library, and live control of a running desktop window
(session commands). Builds are saved in %LOCALAPPDATA%\CharacterPlanner\alpha,
which both programs share. If something goes wrong in the desktop window, it says
so and stays open, and the details go to errors.log in the same folder.

Each program is a single self-contained file, with no separate .NET installation
required (Windows x64). On first start it unpacks a few graphics libraries into
%TEMP%\.net. Windows may warn that the program is unrecognised, because it isn't
signed; betas stay unsigned.

Report problems or wrong numbers at https://github.com/AquariumKeeper/ECHO/issues.
Say which build and which numbers, and attach errors.log if the window reported one.

The Division 2 pack is bundled with no game artwork. Its only images are eight
original slot images by Shade-Tech contributors (MIT); the app draws its own symbols
for talents, skills, specializations and items. release-manifest.json lists every
file in this archive with its SHA-256.

Changes since 0.2.0-beta.15 that move Build DPS and Build Time to Kill. Fights don't read
these numbers, so none of this moves a fight:
- Seven skills have an "Average DPS over Its Cooldown" now. Before, Build DPS and Build Time
  to Kill counted nothing for them. At Skill Tier 0, and at tier 6, with no other bonuses:
  - Striker Drone: 205,283 and 451,623
  - Gas Bomber: 43,820 and 53,932
  - Bombardier Drone: 42,572 and 62,784
  - Leech Hive: 31,107 and 155,832
  - Blackout Seeker: 16,591 and 33,181
  - Shrapnel Trap: 5,440 and 52,220
  - Corrosive Trap: 1,397 and 10,059
  Their tiles said "Skill timing data pending" before. Don't compare Build DPS with numbers
  you noted in an earlier beta: an ACR with six Aegis pieces and a Striker Drone goes from
  345,767 to 551,050. The Demolisher Firefly and The Howl still have no average.
- The Incinerator Turret's average is 27% higher, because it left out the burn after the
  turret stops. The Stinger Hive's is 42% higher at tier 0 and 15% at tier 6, because it
  left out its bleed.
- The Artillery Turret's average is lower if you set "Artillery Shell Interval (s)" on the
  Assumptions tab above the 7 s its bleed lasts: 9% at 10 s. At the 2 s it starts with,
  nothing changes unless Status Effects make the bleed outlast the time to the next use.

Changes since 0.2.0-beta.15 that move fights:
- Some talents that grow with your Skill Tier count the half tiers of Prototype Skill Tier
  cores now, and Overcharge where they didn't. With whole tiers and no Overcharge nothing
  changes.
  - Capacitance gives 52.5% weapon damage at tier 6 while overcharged, not 45%, and 11.25%
    with one Prototype core, not 7.5%. In our tests a Capacitor did 3 to 4% more with
    Prototype cores, and 1 to 1.5% more at tier 6 with Energize or Acosta's Go-Bag.
  - Explosive Delivery and its Perfect count half tiers, and Overcharge below tier 6. With
    Prototype cores and an Assault Turret, Explosive Delivery did 0.2 to 0.3% more in our
    tests. The Perfect explodes more often, so it should gain more; we didn't test it.
  - Transference Overclock counts half tiers.
  - That a talent counts half a tier is our reading of the game files. IN_GAME_CHECKLIST.md
    has a quick check with the Capacitor.
- Each Artillery Turret shell puts its bleed on the enemy it hits, for the bleed's own
  length. Before, an enemy that arrived between two shells bled before any had hit it, and
  with shells further apart than the bleed lasts, it never stopped between them. In our
  tests an ACR with the turret did up to 0.4% less at 2 s between shells, and 4.5% less at
  10 s.
- The Howl takes 1.2 s, not 0.7 s, to reach enemies beyond 12.5 m when every distance you
  add under "Target distances (m)" on the Simulate tab is the same. With one "Target
  distance (m)" it already did.

Two pieces of Aegis or Foundry Bulwark also show +150% Increased Threat on the Stats tab. No
other number, and no fight, uses it.

Nothing here has been read in game. Other fights give the same results as
0.2.0-beta.15's. As before, damaging skills in a fight with "Drive talent triggers" need
"Enemies fire back" too.

New in 0.2.0-beta.15, for testers coming from beta.14:
- "Use instant armor kits" on the Simulate tab, four tactical links on the Party tab, and
  Cooldown mod rolls for the Mender Seeker and the Sniper Turret.
- Fights run with Firewall and Survivalist's armor kits, and without enemy fire also with
  Vigilance, Unbreakable, Ablative Nano-Plating, Rebalance and Vicious Cycle.
- Expertise raises 31 more skills, and nineteen weapons have the current base stats. Froth
  and Sheriff gain most.
- In fights, your own turrets, hives and Smart Covers turn on Companion and Bond, and a
  Sniper or Artillery Turret's cooldown starts once the turret is gone.
- The Defender Drone and the Fortified Smart Cover count their mod rolls and Expertise.
- Crisis Response and Fiery Response work in fights, when your armor breaks.

Builds saved with an earlier beta open unchanged.

Also in this folder:
- ATTRIBUTION.md: where the game data comes from, its license and what the planner
  doesn't model.
- IN_GAME_CHECKLIST.md: readings testers can take to settle values the sources
  disagree on.
- CLI.md: the command-line guide.
- USER_ARTWORK.md: install a prepared artwork ZIP, preview credits, switch artwork
  or restore the bundled images. User artwork stays in local app data and isn't
  included in this archive or saved builds.
- ARTWORK_PACK_FORMAT.md: the standalone artwork ZIP contract for authors.
- LICENSE.txt and licenses/: this app's license, the game data's CC BY 4.0 license
  and the licenses and notices of every bundled library and font.

Unofficial fan tool. Not affiliated with, endorsed by or sponsored by Ubisoft
or Massive Entertainment. The Division 2 and its content belong to their owners.
This is a tester preview.
