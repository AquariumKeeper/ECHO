Character Planner 0.2.0-beta.11 — tester release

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

New since 0.2.0-beta.10:
- With "Drive talent triggers", fights now drive these talents, in place of their
  settings (Perfect versions' figures in brackets):
  - Counter (the Centurion Scabbard), with "Weapon swaps": each swap to the primary or
    secondary steps to its next group, the weapon damage and rate of fire first, for
    12 s or until the next such swap. The handling group fills the weapon drawn at once.
  - Opportunistic: each hit from a shotgun or marksman rifle puts it on that enemy for
    5 s, and the enemy takes x1.1 (x1.15) from all your damage, skills included.
  - Veer Override (Apex Protocol), with "Include damaging skills": while Apex Engine's
    stacks are full, a skill's hit marks the enemy you're shooting for 10 s. Without
    skills nothing is marked.
  - Ostracize, with "Enemies at once": your first hit marks that enemy for 15 s. You
    deal x1.3 to the others and no bonus to it, and its hits on you are 7 times as hard.
    With one enemy at a time nothing is marked, so it gives nothing.
  - Agonizing Bite (the Diamondback), with a "Target distance (m)": the mark goes on a
    random enemy within 20 m or the closest within 40 m, and hitting it starts 5 s of
    critical hits. Without a distance its setting counts.
  - Adaptive Instincts (the Chameleon): the headshot bonus starts at 30 headshots and
    the body-shot bonus at 65 body hits, each for 45 s. Fights start with neither. The
    leg-shot bonus stays your setting.
  - Binary Trigger (the Merciless): a pull and its release both landing on one enemy add
    a stack; at 7, a hit deals x6 and explodes. The explosion reaches other enemies
    within 7 m with "Enemies at once" and "Enemy spacing (m)".
  - High Priority Target and Weakest Link: each enemy has a tier by its profile, and
    with "Enemies at once" only the highest (lowest) tier present takes the bonus. One
    enemy at a time, or no target, always takes it. In these fights Weakest Link raises
    skill, status and explosion damage too.
  "Enemies at once" needs "Enemies fire back".
- Refactor repairs you in fights with "Include damaging skills" and "Enemies fire back":
  every 0.5 s, 10% (25% with Increased Interest) of the damage your skills' hits dealt
  goes to armor. Burns, bleeds, poison and the Oxidizer's cloud don't count. With
  Over-engineered, a repair that leaves armor full is bonus armor too, up to 80% of
  maximum armor. Its setting counts only outside fights.
- These fights were refused and now run with talent triggers (without, they're still
  refused):
  - Boomerang with any critical hit chance: each critical hit has its chance to give the
    round back and raise the next shot.
  - First Blood with its scoped setting on: the first shot (two) of the fight, and after
    each reload from empty, is a headshot. A swap loses it.
- A fight with talent triggers where Abridged copies First Blood is now refused, even
  with the scoped setting off.
- "Ostracize unmarked target" is gone. In its place are "Ostracize: a mark exists" (x1.3
  on your damage) and, for the enemy that has it, "Ostracize mark on this target". A
  saved assumption set with the old one opens with it skipped and says so; in the
  command line, such a context is refused.
- A skill's "Use when" can wait for Adaptive Instincts', Binary Trigger's, Boomerang's
  and First Blood's rules. A fight with one waiting for most of the others is refused.

Changes since 0.2.0-beta.10 that move stats, previews and estimates, and any fight that
uses them:
- High Priority Target's bonus is bullets only, so Afterburn's and Regicide's damage no
  longer take it. Shots don't move.
- Ostracize's setting raises skill damage too, and "Ostracize mark on this target"
  multiplies "Your Damage Taken vs Target" by 7.
- Veer Override's setting no longer needs Apex Engine's stacks set.
- A new stat, "Binary Trigger Explosion Damage", is listed for every weapon.

Other fights give the same results as 0.2.0-beta.10's.

New in 0.2.0-beta.10, for testers coming from beta.9:
- The game data follows Year 8 Season 4 (build 6644249). Legendary enemies have 2.36
  times Master's health and armor. The season's new weapons, items, gear set and talents
  aren't in yet.
- With "Drive talent triggers", fights drive most gear sets' stacks and bonuses in place
  of their settings: Striker's, Eclipse Protocol, Tipping Scales, Heartbreaker, Hunter's
  Fury and Virtuoso (with a "Target distance (m)"), Breaking Point, True Patriot,
  Negotiator's Dilemma, Ongoing Directive, Hard Wired and Rigger (with skills), Ember
  Engine, Ortiz: Exuro, Aces & Eights, Umbra Initiative (with "Leave cover to shoot"),
  Future Initiative and Aegis (under enemy fire) and Concentrated Company.
- They drive these talents too: Tech Support, In Sync's skill half, Shock and Awe,
  Galvanize, Streamline, Alternating Current, Kinetic Momentum, Overclock, Overwatch,
  Entrench, Protected Reload, Protector, Empathic Resolve, Combat Medic, Precision
  Strike, Intimidate, Prima Donna, Busy Little Bee, Behind You and In Plain Sight. Some
  need skills, enemy fire, a distance or weapon swaps; without them, some keep their
  settings and others are off.
- The Simulate tab has "Leave cover to shoot": with a cover cycle, the peek time is
  spent in the open, where enemy fire lands at its normal chance.
- "At full armor" is on throughout in fights without enemy fire; under it, with talent
  triggers, it follows your armor. "Ground Control full-armor pass" is on unless you
  turn it off.
- Some settings changed: Virtuoso's one is now three; Perfect Precision Strike has its
  own (set them again); Umbra Initiative's stacks and bonus are From the Shadows'; and
  stacks above the new caps for Afterburn, Pakhan and Prima Donna (20, 3, 5) open as
  skipped.
Changes in 0.2.0-beta.10 that moved results: the season's values; many bonuses are
bullets only, so Afterburn's and Regicide's damage don't take them; Rigger's, Alternating
Current's and Aegis's Stoic bonuses multiply on their own; Trauma Specialist's and Ortiz:
Exuro's burn bonus add beside Status Effects; True Patriot's Red setting raises skill and
status damage and Blue's lowers the damage you take; Precision Strike also needs
"Precision Strike target within 20 m"; Perfect Entrench repairs 30%; a skill impact
landing after a kill reaches the next enemy; and some smaller ones.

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
