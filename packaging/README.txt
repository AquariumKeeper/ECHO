Character Planner 0.2.0-beta.15 — tester release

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

New since 0.2.0-beta.14. As before, damaging skills in a fight with "Drive talent
triggers" need "Enemies fire back" too:
- "Use instant armor kits" on the Simulate tab, with "Armor kits" and "Use a kit below (%
  armor)": each kit is a double press, which repairs 25% of your armor at once, without
  stopping your weapon or waiting for cover, at most once every 5 s. It's off by default.
  With ten kits and light fire it did 23% more damage than normal kits in our tests, but
  you went down in 74% of the fights, not 29%. With three kits or heavy fire it did less.
- Fights with armor kits run with Firewall and Survivalist. Extracellular Matrix Mesh
  repairs over 10 s and Distributed Repair over 5 s, but not with instant kits.
- Fights without enemy fire run with Vigilance, Unbreakable, their Perfects, Ablative
  Nano-Plating, Rebalance and Vicious Cycle, which they refused. What needs you to be hit
  never happens there, and the result says so.
- The Party tab offers four tactical links: Demolitionist, Sharpshooter, Survivalist and
  Firewall. Once ticked, a link counts for every hit, whether its condition holds or not,
  but Demolitionist's only while "Target Out of Cover" on the Assumptions tab is on. Use
  "Re-read" on members you added before.
- The Mender Seeker (Payload and Drive) and the Sniper Turret (Targeting) take a Cooldown
  mod roll.
- A Prototype Skill Haste roll can be up to 18%, where 15% was the most.
- "While a talent rule is on", under "Use Skill 1 when" and "Use Skill 2 when" on the
  Simulate tab, offers only talents the chosen fight can turn on.
- "Companion: your own skill near" and "Bond: your own skill near" on the Assumptions tab
  give those bonuses outside fights.
- Fixed: an empty weapon slot could show another weapon's stats, and the Simulate tab could
  keep showing a problem you had already solved on the Build tab.

Changes since 0.2.0-beta.14 that move results. "In fights" means with "Drive talent
triggers" and "Include damaging skills" on:
- Expertise raises 31 more skills. Each takes 1% a grade on one value: damage (Corrosive
  Trap, The Howl), repair (Repair Trap, Mender Seeker), a shield's active regeneration, or
  a duration, radius or effect. The Corrosive Trap at grade 30 does 30% more damage at
  Skill Tier 0 and 12% more at tier 6.
- Nineteen weapons have the current game files' base stats. For one weapon alone:
  - Froth does 25 to 29% more (base damage and reload) and Sheriff 12 to 13% (reload).
  - Achilles does 4 to 5% more and Bittersweet 2%, with 80% headshot damage each.
  - Baker's Dozen does 4 to 5% less (reload), and the Police UMP-45 6% less at 19 m, with
    16 m optimal range.
  - Regulus does 2% more, and about 4% more in our tests where its Regicide explosions hit.
  - Dread Edict, Bluescreen, Sweet Dreams, Busy Little Bee, MP7, Swap Chain, Oxpecker,
    Ouroboros, Doctor Home and Mantis change by 1% or less. The SPAS-12 and Thorn show
    another full reload on the Stats tab, but fights count shells.
- In fights, your own turrets, hives, Smart Covers and some other skills turn on Companion,
  Perfect Companion and Bond's smaller bonus while they're out. It took a setting before.
  With one of them out, builds with Companion did 3 to 15% more in our tests. Bond gave up
  to 2% at Skill Tier 0 and 8 to 26% with a turret at tier 5. The Decoy and the Shock,
  Shrapnel and Corrosive Traps don't count.
- In fights, a Sniper or Artillery Turret's cooldown starts once the turret is gone, 2 s
  after its last shot, and the Gas Bomber's once its drone is:
  - Tag Team and Skilled can't shorten it while the turret still fires. On Normal, a Sniper
    Turret at tier 6 does 23% less with Tag Team and 17% less with Skilled. On Heroic it's
    8% less with Tag Team, and the same with Skilled.
  - Overclock and Explosive Delivery count both turrets and the Leech Hive for as long as
    they're out. That's up to 12% more with Perfect Explosive Delivery and 2 to 3% with
    Overclock or its Perfect at tier 6. Perfect Overclock with a Sniper Turret at tier 0
    does 5 to 6% less.
  - The Gas Bomber alone does up to 1% less, also without "Drive talent triggers". With
    Overclock it does 1 to 2% more, because Overclock now counts its drone.
- The Defender Drone's cut and the Fortified Smart Cover's bonus armor count their mod
  rolls and Expertise. In our tests builds did up to 19% more damage, because you live
  longer. An overcharged Defender stops every bullet from grade 25.
- The Booster Hive, Artificer Hive and Precision Smart Cover count theirs too, for up to 2%.
- The Blackout Seeker's damage takes Explosive Damage, and the Leech Hive's repair takes
  Skill Damage.
- Two specialization nodes work in fights with "Drive talent triggers" and "Enemies fire
  back", when your armor breaks: Crisis Response (Demolitionist) refills your weapons, and
  Fiery Response (Firewall) burns the enemy you shoot within 5 m, or at any range if you
  set no target distance. The first gave 1 to 2% in our tests, the second 2 to 22%.
- Hardened Armor Kits, Stimulant Patch and Emergency Cleanse no longer come on for an
  instant kit. Without "Use instant armor kits" that only touches Hackstep Protocol.
- A fight you lose for good no longer counts a reload or swap that was about to start.
- The list from "Capture first-fight events" includes skill damage at the fight's very last
  moment, and a kill it makes.

Most of these come from the game files and haven't been read in game. Other fights give
the same results as 0.2.0-beta.14's.

New in 0.2.0-beta.14, for testers coming from beta.13:
- Year 8 Season 4's weapons and gear, "Hold reloads until empty", and party effects from
  full gear sets.
- Fifteen specialization nodes that did nothing now count, and Adrenaline Rush gives its
  bonus armor every 5 s.
- Frenzy and On Empty need a reload from an empty magazine in fights, so with a cover time
  they do less.
- Mosquito Song and Sledgehammer multiply damage to armor, Boiling Point's hits in the
  last part of the magazine are all critical, and thirteen bonuses from exotic and named
  items raise your bullets only.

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
