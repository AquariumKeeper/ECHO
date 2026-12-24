Character Planner 0.2.0-beta.13 — tester release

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

New since 0.2.0-beta.12. As before, damaging skills in a fight with "Drive talent
triggers" need "Enemies fire back" too:
- Dragon's Breath (Fafnir) fights with talent triggers: each shot that hits has a 40%
  chance to burn an enemy that isn't burning, for 7 s.
- Vanguard and its Perfect fight with talent triggers: a raised shield takes no damage
  for 5 s, at most once every 25 s.
- Flatline and its Perfect pulse the enemy themselves in fights with talent triggers:
  after 4 kills (Perfect 3), your next hit pulses its enemy for 5 s. Turn "Target is
  pulsed" off for these builds, unless an ally pulses for you: set by you, it stays on
  for the whole fight.
- A talent on one weapon and its Perfect on the other now fight with "Weapon swaps",
  where they were refused: Strained, Fast Hands, Breadbasket, Rifleman, Stabilize,
  Pumped Up and Steady Handed. Future Perfect, Measured, Boiling Point, Optimist, Brazen
  and Ranger are still refused beside their Perfects.
- Ten skills that explode have a new line on their tile, "Explosive damage this enemy
  takes".

Changes since 0.2.0-beta.12 that move results:
- Tag Team and its Perfect were too strong. Fights cut your skill cooldowns about every
  4 s whether or not a skill had hit. Now a skill's hit has to come first. In our test
  fight, Tag Team with an Artillery Turret does 12% less total damage.
- Hunters, Rogue Agents and Aaron Keener take half of explosive damage. A Hunter is the
  target unless you choose another or turn on enemy fire, so many fights move. The damage
  a skill or grenade shows doesn't change, nor do burns and bleeds. It's from the game
  files and hasn't been read in game. It covers:
  - these skills: Artillery Turret, Explosive, Cluster and Blackout Seekers, Bombardier
    Drone, Stinger Hive, Leech Hive, Burster Firefly, Shrapnel Trap and Explosive Sticky
    Bomb;
  - concussion, fragmentation and cluster grenades, with Hoarder's and Fireworks Show's
    extra explosions. Hoarder with concussion grenades does 24% less in our test fight;
  - Explosive Delivery and its Perfect, Regicide, and Binary Trigger's explosion.
- Talents that cut skill cooldowns (Tag Team, Skilled, Calculated, Synesthesia and Apex
  Engine) no longer shorten the coming cooldown of a turret, hive or drone that's still
  out. Only cooldowns already running are cut. If none is, Tag Team's and Skilled's cut
  waits for the next one to start.
- Outsider, Preservation, Ignited and their Perfects no longer count kills by your
  Assault, Incinerator and Sniper Turrets, Striker and Bombardier Drones, and Explosive,
  Airburst, Cluster and Blackout Seekers.
- Skilled, Tech Support and their Perfects no longer count kills by the burn or bleed of
  the Burn Sticky Bomb, Firestarter, Stinger Hive and Artillery Turret, by the Gas
  Bomber's poison, or by the clouds of the Oxidizer and Corrosive Trap.
- Those two clouds no longer set off Spark, Tag Team, In Sync, their Perfects or Veer
  Override. The Corrosive Trap's no longer heals through Anomaly or Return to Sender.
- Camaraderie (Concentrated Company) gets an extra stack from the Striker and Bombardier
  Drones, and no longer from the Artillery Turret, Stinger Hive, Leech Hive, Gas Bomber,
  Burster Firefly and Demolisher Firefly.
- Anomaly heals from the Striker Drone's shots only from 2 s after a skill use, as with
  the Assault and Sniper Turrets.
- Unnerve's marks raise skill damage, burn, bleed and poison ticks and Toxic Delivery,
  not only your shots. "Unnerve Target Marks" does the same outside fights and in
  fights without talent triggers.
- Four Perfect talents have the game files' values, in and outside fights:
  - Perfect Extra (Rock n' Roll): +50% magazine size, from 30%.
  - Perfect Optimized (New Reliable): +40% weapon handling, from 20%.
  - Perfect Distance (The Send-Off): +100% optimal range, from 25%.
  - Perfect Versatile (Vigil): 40% for rifles and marksman rifles, from 45%, and 15% for
    LMGs and assault rifles, from 20%.
- Fafnir's burn also makes normal and veteran enemies stop shooting while it lasts, in
  fights with talent triggers and enemy fire.

Other fights give the same results as 0.2.0-beta.12's.

New in 0.2.0-beta.12, for testers coming from beta.11:
- The game data follows Title Update Y8S4.1, with new skill mod rolls to pick.
- Grenades: choose one on the Simulate tab, with the talents that react to them.
- Striker Drone, Bombardier Drone, Shrapnel Trap and Corrosive Trap fight, and builds
  with Incoming Repairs do under enemy fire.
- Prototype augments, ten more weapon talents and Explosive Delivery, Reassigned,
  Unbreakable, Vicious Cycle and Apex Engine fight with talent triggers.
- Enemies resist statuses, and blinded, disoriented or burning ones may stop shooting.
- Body shots can land on arms and legs, and more talents hear every enemy.
- Glass Cannon's extra damage taken counts.
- Fights with damaging skills move even without talent triggers, The Ravenous fires 30
  rounds of two pellets, and Breadbasket and Heartstopper gain a stack a pellet.
- The Chameleon's leg-shot bonus is driven, and "Hoarder Extra Enemies in the Blast" is
  gone.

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
