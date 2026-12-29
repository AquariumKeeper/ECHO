Character Planner 0.2.0-beta.14 — tester release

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

New since 0.2.0-beta.13. As before, damaging skills in a fight with "Drive talent
triggers" need "Enemies fire back" too:
- Year 8 Season 4's new weapons: the exotics August and Sentinel, the named Blackout,
  Power Spike and Blizzard, and the talent Technophobia.
  - August's Convergent counts its stacks itself in fights with talent triggers. So does
    Sentinel's Subjugate, if "Include damaging skills" is on too. Leave "Subjugate stacks"
    at 0 there.
  - Technophobia needs the new setting "Target is a skill proxy or mechanical enemy",
    which then holds for every enemy in the fight.
  - Blizzard's On My Mark reads "On My Mark: enemies marked". Results show the total over
    all of them, so above 1 its kill times are too short.
- Its new gear: the Field General set, the exotic mask Forward Observer, and the named
  Thrive, Hearty, Siphon, Magnet and Wizard's Vest. Field General's Helping Hand works
  through a setting and the Party tab, because fights have no allies.
- "Hold reloads until empty" on the Simulate tab, for fights with a cover time: your
  weapon reloads only once it's empty, and no longer whenever you're behind cover. It's
  off by default.
- The Party tab offers what a member's full gear set gives you, such as Future
  Initiative's Ground Control. Use "Re-read" on members you added before.
- "Allies Wearing Bond Nearby" raises Bond's bonus with two or more of them, when "Bond
  proximity bonus" is set to ally.
- The Burn Sticky Bomb, Firestarter and Airburst Seeker have a new line on their tile,
  "Fire damage this enemy takes".

Changes since 0.2.0-beta.13 that move results. "In fights" means with "Drive talent
triggers" on:
- Fifteen specialization nodes did nothing and now count:
  - One in the Head (Sharpshooter): +3% headshot damage a tier, with rifles and marksman
    rifles.
  - Dismantling (Technician): 3% to 12% more damage to machines, with the setting above.
  - Coupler and Barrage (Gunner), in fights: every 5th, 4th or 3rd reload makes the next
    50% faster, and a weapon kill gives 5% rate of fire for 5 s. Elsewhere, "Coupler:
    faster reload" and "Barrage fire rate bonus" set them. Emplacement always needs its
    setting, "Emplacement: standing still".
  - Crunch Time (Survivalist): +10% skill haste in cover.
- Adrenaline Rush and its Perfect give their bonus armor again every 5 s in fights while
  an enemy is within 10 m. They gave it once. The enemies are counted if you set "Enemies
  at once"; otherwise set "Adrenaline Rush Stacks". You live much longer under fire: in
  one of our test fights 17 s instead of 10 s, and in others you no longer go down.
- Frenzy, On Empty and their Perfects need a reload from an empty magazine in fights. With
  a cover time you reload before it's empty, so builds with Frenzy lose up to 35% of their
  damage there. "Hold reloads until empty" brings the bonus back, but it did better in
  only one of our five test fights, so compare both.
- Frenzy also counts a part of ten rounds (Perfect: eight): 135 rounds give 40.5%, not
  39%.
- Close & Personal and its Perfect count kills within 9 m in fights, not 7 m. A shotgun at
  8 m does 12 to 25% more in our tests.
- Brazen and its Perfect: in fights, the shot after a kill with that weapon gets the full
  bonus. A SPAS-12 at 10 m does 12% more on Normal. Elsewhere, "Brazen Shot After a Kill"
  sets it.
- Finisher and its Perfect: the bonus works with any weapon in hand, and another kill and
  swap no longer renew it.
- Boiling Point and its Perfect: every hit in the last part of the magazine is critical,
  where the 60% cap held it back. That's 3 to 10% more damage in our tests.
- Precision Strike and its Perfect no longer raise the Assault, Sniper and Incinerator
  Turrets, the Striker and Bombardier Drones, and the Explosive, Airburst, Cluster and
  Blackout Seekers. Restrained now raises skill damage too.
- Mosquito Song and Sledgehammer (with its Perfect) multiply damage to armor, where they
  added to it. In fights their marks stay after a weapon swap, and raise skills and
  explosions too. Mosquito Song's ends with the enemy, where it carried over to the next,
  so the pistol alone does up to 4% less on Normal in our tests. A second grenade no
  longer renews Sledgehammer's.
- Thirteen bonuses from exotic and named weapons and gear raise your bullets only. They no
  longer raise Afterburn, Regicide, Binary Trigger's explosion or Geri and Freki's
  primers: Agonizing Bite, Binary Trigger, Blossom Harvest, Breathe Free, Busy Little
  Bee, Decoy King, Dragon's Breath, Foam at the Mouth, Gangland Hit, Ortiz Assault
  Interface, Shakedown, Voracious and "You can look... but you can't touch". Totals drop
  by 0.1 to 8% in our tests, and only for builds that have both.
- Jasinski takes no damage from the direct hits of the Burn Sticky Bomb, Firestarter,
  Airburst Seeker and Incendiary Grenade.

Most of these come from the game files and haven't been read in game. Other fights give
the same results as 0.2.0-beta.13's.

New in 0.2.0-beta.13, for testers coming from beta.12:
- Dragon's Breath, Vanguard and Flatline fight with talent triggers, and seven talents
  now fight beside their Perfects.
- Tag Team was too strong, and Hunters, Rogue Agents and Aaron Keener take half of
  explosive damage, so many fights moved.
- Talents that cut skill cooldowns only cut ones already running, and several talents
  changed whose kills and hits they count.
- Unnerve's marks raise skills and statuses, and four Perfect talents have the game
  files' values.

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
