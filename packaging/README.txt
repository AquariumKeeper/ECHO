Character Planner 0.2.0-beta.12 — tester release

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

New since 0.2.0-beta.11. As before, damaging skills in a fight with "Drive talent
triggers" need "Enemies fire back" too:
- The game data follows Title Update Y8S4.1 (build 6691917). Leech Hive's damage takes
  Skill Damage; The Howl's shock, Blackout Seeker's blind and Gas Bomber's poison take
  Status Effects; Corrosive Trap's lifetime takes Skill Duration.
- New skill mod rolls to pick: Leech Hive (Charges), The Howl (Radius, Effect Duration,
  Armor Damage), Blackout Seeker (Blind Duration), Corrosive Trap (Duration, Cloud
  Radius), Gas Bomber (Cloud Duration) and Trophy System (Reflection Range).
- Grenades. The Simulate tab has a "Grenade" to throw and when to throw it: concussion,
  fragmentation, cluster, riot foam, flashbang, incendiary or EMP. A throw takes your gun
  out of action briefly. It needs "Drive talent triggers" and no frontal shield. Fights
  then drive One in the Hand, Over the top, Sledgehammer, Perfect Unstoppable Force,
  Hoarder, Mad Bomber and Fireworks Show. Which of them react depends on the grenade:
  Fireworks Show needs the concussion grenade and several enemies with a spacing, riot
  foam and EMP deal no damage, and the cluster's small grenades set off none of them.
- Four skills now fight with "Include damaging skills", where they were refused: Striker
  Drone, Bombardier Drone, Shrapnel Trap and Corrosive Trap.
- Builds with Incoming Repairs now fight under enemy fire, where they were refused. It
  raises what your repair skills repair. That's by the character screen's words, and
  isn't checked in game.
- Prototype augments fight with talent triggers: Echo and Paradox (refused before),
  Synesthesia (with skills), Amalgam, Anomaly (with skills and enemy fire), Quantum
  (with enemy fire) and Atomize, on Toxic Delivery, Explosive Delivery and grenades.
  Augment Efficiency has its own settings: "Optimizer layouts", "Tuner layout", "Unknown
  Technologies segment 5 (%)" and "Augmented Track V".
- With talent triggers, these weapons' talents fight:
  - Primer Rounds (the Firestarter): your burns last longer on enemies you're hitting.
  - Electromagnetic Accelerator (the Nemesis): every shot is held 2 s for a full charge.
  - Geri and Freki (The Ravenous): primers, and what detonating them does.
  - Rule Them All (the Ouroboros): a status an enemy puts on you goes into your next
    magazine. Needs enemy fire.
  - Disruptor Rounds (the Bluescreen): a skill's deploy spends the stacks.
  - St. Elmo's Engine: shock rounds, granted every 100 hits.
  - The Chatterbox: each kill puts back half the magazine.
  - Septic Shock (the Scorpio): counts hits on each enemy, and poisons, disorients and
    shocks it. Its bonus is now on everything that enemy takes from you.
  - Tenacity (the Eagle Bearer): holds back part of the damage you take after a headshot
    kill, and later kills remove it. Needs enemy fire.
  - Payment in Kind (the Backfire): a reload makes you bleed for up to half your armor,
    and keeps Vigilance off while it does. Needs enemy fire.
- And these gear talents: Explosive Delivery (with skills); Reassigned, with "Weapon
  swaps" to your sidearm; Unbreakable, which also repairs as its cooldown ends with armor
  at 0; Vicious Cycle's healing cloud (Catharsis); and Apex Engine's loss of hits over
  time and its cut to skill cooldowns.
- Enemies resist statuses by their profile. On a veteran a status lasts 20% less, and on
  a Hunter, the target without enemy fire, half as long. Some are immune.
- With talent triggers, blinded and disoriented enemies stop shooting, as shocked ones
  do, but for a few named bosses. Burning normal and veteran enemies do too.
- Body shots can land on arms and legs: "Arm Hits among Body Hits (%)" and "Leg Hits
  among Body Hits (%)", 0 unless you set them. Trauma, Breadbasket and Adaptive Instincts
  read them, and arm and leg hits deal 85% of body damage with the MDR and 1886 families.
- With "Enemies at once", talents that react to a status, a skill's hit or some kills now
  hear every enemy, not only the one you're shooting: Wicked, Shock and Awe, Galvanize,
  Spontaneous Combustion, Skilled, Tech Support, Veer Override, Outsider, Ignited,
  Preservation and Salvage. A reload detonates Afterburn on every enemy, and Chemical
  Agent counts every enemy near you. All of it needs "Enemies fire back" and talent
  triggers. Blasts and areas reach the others only with "Enemy spacing (m)", and your
  bullets put things on them only with "Time on each enemy (s)".

Changes since 0.2.0-beta.11 that move results:
- Fights with talent triggers move wherever one of the points above applies. Those with
  "Enemies fire back" can move a lot if you blind, disorient or burn enemies.
- Glass Cannon now costs something: its 50% more damage taken (Perfect 60%) reached
  nothing before. Its builds go down sooner under enemy fire, and their Effective HP is
  lower.
- Fights with damaging skills move even without talent triggers: enemies resist the
  skills' burns, bleeds and poison, and the game update's skill changes apply.
- With talent triggers, the Chameleon's leg-shot bonus is no longer your setting. It
  starts off and needs 20 leg hits, so it never comes on while "Leg Hits among Body Hits
  (%)" is 0. Expect slower reloads if you had it on.
- With talent triggers and targets, a shotgun's pellets that land after the killing one no
  longer trigger talents.
- Hits on an Achilles Pulse's marked zones no longer count for Breadbasket, Trauma or the
  Chameleon's body-shot bonus.
- The Ravenous fires 30 rounds of two pellets, not 60 single shots. Its per-shot and
  per-pellet figures halve, and its magazine lasts half as long.
- Breadbasket gains a stack for each pellet on a shotgun, and so does Heartstopper.
- Hoarder's Grenade Damage is a plain 35%, and "Hoarder Extra Enemies in the Blast" is
  gone. A saved value for it is ignored.
- With Septic Shock's setting on, skill damage rises by 20% too.
- Atomize raises Toxic Delivery's damage outside fights too.
- With "Time on each enemy (s)", an enemy you move on from no longer keeps a turret's,
  hive's or drone's burn, bleed or poison for the rest of the use.
- A kill by a blast on the enemy you're shooting was counted twice; now once.
- Two kinds of fight that ended with "Status time must be finite and monotonic" now run.

Other fights give the same results as 0.2.0-beta.11's.

New in 0.2.0-beta.11, for testers coming from beta.10:
- With "Drive talent triggers", fights drive Counter, Opportunistic, Veer Override,
  Ostracize, Agonizing Bite, Adaptive Instincts, Binary Trigger, Boomerang, First Blood
  (with its scoped setting on), High Priority Target and Weakest Link. Some need several
  enemies, skills, a distance or weapon swaps.
- Refactor repairs you from your skills' damage, with skills and enemy fire.
- High Priority Target's bonus is bullets only, and Ostracize's setting raises skill
  damage too. "Ostracize unmarked target" became "Ostracize: a mark exists" and
  "Ostracize mark on this target", so set them again.
- A fight with talent triggers where Abridged copies First Blood is refused.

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
