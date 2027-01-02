Character Planner 0.2.0-beta.17 — tester release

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

Some saved builds need a change first. Items lost what the game files say they can't have.
A build that still has one of these can't run fights or be compared until you remove or
change it, and its Build DPS and stats leave that part out. An "Error:" line says which:
- The Bulldog holster. Bulldog is a backpack. The slot shows "Unknown (holster_bulldog)";
  use "Change item".
- Mods: any on Ember Engine's gloves, holster or kneepads; a muzzle on the Honey Badger or
  Savage Wolverine; the Short Grip, Tactical Short Grip or Handstop on the Clockwork; iron
  sights on the Clockwork or Police UMP-45.
- Attributes: the third one on the TDI "Kard" Custom, and both on Diceros Special.
- Talents: Back and Forth on any pistol but the sawed-off shotguns, The Harvest and the TDI
  "Kard" Custom included; and any talent chosen on Oh Carol.
Click the item on the Build tab. What has no slot any more is listed as "(not on this item:
choose None to remove it)", and what its slot no longer takes as "(doesn't fit)". You can
also unequip the item and equip it again, which clears its other choices too. Every other
saved build opens unchanged.

New items:
- Lichtenberg, a Classic M1A with Run and Gun. Each headshot gives 15 stacks, and moving 5 a
  second. At 100 the next shot deals +200% damage and shocks for 2 s. Fights with "Drive
  talent triggers" count the headshots; they have no movement, so turn on "Moving, for Run
  and Gun" on the Assumptions tab if you never stop moving. Against a Classic M1A it did 6%
  more at 25% headshots and 12% at 50% in our tests, and 11% and 17% moving. Fights give the
  bonus one hit late, which costs up to 6 points of that.
- Ruthless and Lullaby: the Merciless and Sweet Dreams under their other names.
- The Crooked Strap, an Officer's M9 A1 with Perfect Flatline.
- Inconspicuous, a SASG-12 with Perfect Preservation.
- The Quartermaster, a rifle on the FAL.
- Specter's Gloves, from Walker, Harris & Co., with 8% Damage to Armor.

Changes since 0.2.0-beta.16 that move results:
- The Sleigher had another weapon's stats, Grown Great's. It fires at 250 rpm, not 900, for
  92,990 base damage, not 50,627. In our tests it did 30 to 37% less.
- Big Alejandro and Sheriff have the muzzle they come with: +15% critical hit chance, 2 to
  4% more damage. Saved builds get it once you choose the muzzle or equip the weapon again.
- The Send-Off has a second talent, Perfectly Rooted: in cover, +30% skill damage and repair
  for 15 s, once every 60 s. Fights with "Drive talent triggers" run it when "In cover" on
  the Assumptions tab is on, while you hold the weapon. With an Assault Turret and a Striker
  Drone, skills did 7% more in our tests, 2% in total. Saved builds get it once you choose
  it or equip the weapon again.
- Cloak's and Turmoil's Weapon Damage cores count as weapon cores, for Memento, Clutch, its
  Perfect and Core Strength. With Memento's short buff on, Build DPS went up 3% with either.
  Their core can be Armor or Skill Tier too.
- Three critical hit mods on Ember Engine's gloves, holster and kneepads had added 9% to
  Build DPS. Those pieces have no mod slots.
- The TDI "Kard" Custom has two attributes, not three, and Diceros Special's are fixed:
  11.6% Pistol Damage and 9.3% Stability. Each had 2 to 3% more Build DPS before.
- The Vector SBR .45 ACP, Honey Badger and Savage Wolverine have an underbarrel slot.
  Incendia and Blizzard also take the Short Grip, Tactical Short Grip and Handstop.
- Oh Carol has its own talent, Twinkling Lights, which changes no number.

This comes from the game files, and almost none of it has been read in game.
IN_GAME_CHECKLIST.md lists what's worth a look. Other fights give the same results as
0.2.0-beta.16's, but an Artillery Turret's bleed can tick up to 0.1 s earlier or later
around a kill, for the same damage. As before, damaging skills in a fight with "Drive
talent triggers" need "Enemies fire back" too.

New in 0.2.0-beta.16, for testers coming from beta.15:
- Build DPS and Build Time to Kill count seven more skills: the Striker and Bombardier
  Drones, Gas Bomber, Leech Hive, Blackout Seeker, Shrapnel Trap and Corrosive Trap. The
  Incinerator Turret and Stinger Hive count for more. Don't compare Build DPS with numbers
  you noted in an earlier beta.
- Capacitance, Explosive Delivery and Transference Overclock count the half tiers of
  Prototype Skill Tier cores, and the first two count Overcharge.
- Each Artillery Turret shell puts its bleed on the enemy it hits, so the turret can do a
  little less in fights.
- The Howl takes longer to reach enemies beyond 12.5 m when several share one distance.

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
