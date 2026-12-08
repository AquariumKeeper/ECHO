Character Planner 0.2.0-beta.10 — tester release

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

New since 0.2.0-beta.9:
- The game data follows Year 8 Season 4 (Spearfall, build 6644249): Afterburn, Pakhan,
  Heartbreaker, Foundry Bulwark, Hunter's Fury, Core Strength, Symbiosis, Concentrated
  Company, Aegis, Tipping Scales, Negotiator's Dilemma, two exotic weapons, 26 exotic
  mods and some others change. Legendary enemies have 2.36 times Master's health and
  armor (was less than Master's). The season's new weapons, items, gear set and talents
  aren't in yet.
- With "Drive talent triggers", fights now drive these gear sets, so their settings no
  longer count there (they still do outside fights and in fights without it, except
  where said):
  - Striker's Battlegear's stacks, from your hits, losing 1 a second (more above 50).
  - Eclipse Protocol's Symptom Aggravator, from any status on the enemy.
  - Tipping Scales (Throttle Control): stacks from a stretch of firing, lost after it.
    On a weapon under 60 RPM a stretch allows the fire interval between shots.
  - Heartbreaker: headshots pulse, hits on a pulsed enemy add stacks, one lost a second.
    Under enemy fire a stack adds bonus armor and a lost one takes it back. "Target is
    pulsed" is driven too, so Spotter and Flatline (and their Perfects) move with it.
  - Hunter's Fury and Virtuoso, with a "Target distance (m)": Apex Predator's stacks and
    the near and far kills. Hunter's Fury's disorient also needs "Enemies at once" and
    "Enemy spacing (m)". Without a distance their settings count.
  - Breaking Point: On Point's stacks from rifle and marksman rifle hits, the bonus from
    a reload with stacks, and a refill as it ends. With "Weapon swaps", a swap ends the
    bonus or clears the stacks and refills a rifle or marksman rifle put away.
  - True Patriot: a colour clock puts Red, White and Blue on the enemies you hit; White
    repairs you and Blue cuts that enemy's fire (both with enemies firing back), and an
    enemy dying with all three explodes on those within 5 m for its maximum health and
    armor, which needs "Enemies at once" and "Enemy spacing (m)". White's repair setting
    now counts nowhere.
  - Negotiator's Dilemma: critical hits mark up to 3 enemies (5 with Target Rich
    Environment), each critical hit on a marked enemy gives the others 65% (122% with
    Critical Measures) of its damage, and every marked death adds a stack (The Howl's
    instant kill doesn't). The share needs "Enemies at once" and "Time on each enemy
    (s)", so you move between enemies.
  - Ongoing Directive: hits on an enemy with any status mark it for 10 s, and a marked
    enemy's death tops the weapon in hand up to a magazine of Hollow-Point rounds, kept
    through reloads and swaps; each shot fires one, and its hits bleed for 7 s. With
    nothing in the build putting a status on enemies, nothing is marked.
  - Hard Wired, with "Include damaging skills": a skill's use while the other skill or
    the shield cools gives Feedback Loop for 20 s and takes 30 s off the other's
    cooldown, at most once each 10 s (5 s with Short Circuit). Without skills it's off.
  - Rigger, with skills: each skill's use gives that skill alone 10 s of Tend and
    Befriend's bonus, not renewed while it runs. Without skills it's off.
  - Ember Engine: each status other than a burn that a talent or weapon puts on the
    enemy rolls Spontaneous Combustion (40%, 60% with Flashpoint) for a burn. A talent's
    or weapon's new burn puts the "Spontaneous Combustion initial-burn bonus" on for its
    length (x1.5 with White Hot), and while it's on, every burn tick on that enemy,
    skills' included, takes x1.25. Skills' statuses never roll.
  - Ortiz: Exuro: Heatstroke's x1.4 holds only while the Incinerator Turret's own burn
    is on the enemy shot, so without the turret (and "Include damaging skills") it gives
    nothing. Chain Combustion, with "Enemies at once" and "Enemy spacing (m)", spreads
    that burn every 0.5 s to enemies within 10 m not burning.
  - Aces & Eights: rifle and marksman rifle hits count cards (a headshot two); a reveal
    (5 cards, then 6 each time) adds empowered shots to a pool of up to 6 that empties
    60 s after the last reveal, and each rifle or marksman rifle hit spends one for
    x1.75 (x2 with No Limit).
  - Umbra Initiative, with a cover cycle and "Leave cover to shoot" (below): From the
    Shadows' stacks build behind cover and fall in the open, where their bonus applies;
    Into the Light's build in the open and, behind cover, each repairs 0.8% of max armor
    under enemy fire. Both start at 0.
  - Future Initiative, under enemy fire: Ground Control's bonus needs your armor full at
    a check every 0.5 s and goes at any damage to you (not a hit your shield takes
    whole).
  - Aegis, under enemy fire: Stoic counts the enemies within 100 m, at most 8, every
    second, and the Decoy's instead while it draws the fire. Without talent triggers, a
    fight under fire now takes the attackers, at most 8, once at the start.
  - Concentrated Company: your hits mark enemies for 10 s (4 at once, 8 with All for
    One), and each marked death adds a Camaraderie stack, plus one for each turret,
    hive, Gas Bomber Drone, seeker or firefly whose damage reached it; one is lost every
    10 s. With "Enemy Target Profile" at "No target" nothing dies, so the stacks stay at
    0.
  "Enemies at once" needs "Enemies fire back". The ledger (FEATURE_LEDGER.md in the
  source) has figures for each; most move a lot.
- With "Drive talent triggers", fights now drive these talents too, in place of their
  settings (Perfect versions' figures in brackets):
  - Skill-event talents: Tech Support for 20 s (27 s) on a skill's kill and In Sync's
    skill half on a skill's use or hit (5 s), both off without skills; Shock and Awe for
    20 s (27 s) on any status applied; Galvanize for 10 s on a blind, ensnare, disorient
    or shock from any source within 20 m (30 m) by "Target distance (m)" (met without
    one).
  - Skill-state talents, with skills: Streamline while no skill is out or cooling;
    Alternating Current's stacks on a 40 s clock for each skill, the second 20 s behind;
    Kinetic Momentum: each skill's own stacks, +1 a second while it isn't cooling (an
    empty slot too), up to 15 (18), cleared as its cooldown starts; Overclock while a
    skill of yours has something deployed and for 5 s after, each second cutting the
    other skills' cooldowns by 0.2 s (0.6 s). The Sticky Bomb, chem launchers and Riot
    Foam never turn Overclock on. Without skills these four keep their settings.
  - Cover and reload talents: Overwatch after 10 s (8 s) in cover, until 1 s after you
    leave it (peeking counts as cover; with "Leave cover to shoot", 10 s into each stay
    behind cover; without a cover cycle it needs "In cover"); Entrench's repair of 20%
    (30%) of max armor on a headshot in cover below 30% armor, every 2 s (1 s); and
    Protected Reload's bonus armor through each reload.
  - Healing-state talents, under enemy fire: Protector for 3 s from a hit your raised
    shield takes ("Include frontal shield"); Empathic Resolve for 20 s from each repair
    of yours (skills, armor kits, talents) made below full armor; Combat Medic (on
    Birdie's Quick Fix Pack) with the Reviver Hive, from your down to 5 s after the hive
    revives you, then +1 Skill Tier for 30 s, or Overcharge for 15 s at tier 6. In a
    driven fight without enemy fire (or the shield, or the Reviver Hive) they're off.
  - Precision Strike, with a "Target distance (m)": weapon kills beyond 20 m add stacks,
    up to 3 (2), and the first hit within 20 m spends them in a 5 s bonus; "Precision
    Strike target within 20 m" comes from the distance too. Without a distance its
    settings count.
  - Intimidate, under enemy fire: +1 every 0.3 s while you have bonus armor, up to 9
    (10), and 0 without it; with a distance, "Intimidate target within 10 m" comes from
    it. Prima Donna, under enemy fire: starts at 5, the cap, and regains 1 every 5 s;
    each hit taken with it in hand spends one and gives back the armor and health that
    hit took (not bonus armor or a downing hit). Without enemy fire their settings
    count.
  - Busy Little Bee, with "Weapon swaps" and an "Enemy Target Profile": the Bee counts
    the enemies it hits, up to 10, and a swap away from it holds the count as the bonus
    for 10 s.
  - Behind You and In Plain Sight, under enemy fire: their enemy isn't targeting you
    while a Decoy draws the fire. In Plain Sight's headshot kill with the Mantis resets
    the Decoy's cooldown.
- "At full armor" (Ground Control, Safeguard) is on throughout in fights without enemy
  fire, with or without talent triggers. Under enemy fire with talent triggers it
  follows your armor: off once a hit takes armor, on again once it's full.
- The Simulate tab has "Leave cover to shoot" (and the command line its own option):
  with a cover cycle, the peek time is spent in the open, shooting, where enemy fire
  lands at its normal chance ("Hit chance while peeking (% of normal)" isn't needed) and
  in-cover effects are off. The fight starts behind cover.
- A skill whose "Use when" waits for one of these sets' keys (Striker's, Symptom
  Aggravator's, Heartstopper's, On Point's) now runs, where it was refused. One can't
  wait for True Patriot's colour clock (it's never off), but can for a colour; and in a
  fight without a distance one waiting for Versatile's range is refused, as that never
  changes. Nor can one wait for "At full armor", for "In cover" with "Leave cover to
  shoot", or for a setting fights now keep on a clock or a count rather than at an event
  (Ground Control's, Aegis's, Behind You's and In Plain Sight's, Rigger's, Kinetic
  Momentum's, Streamline's, Alternating Current's, Overwatch's, Overclock's,
  Intimidate's, Prima Donna's and Busy Little Bee's): such a fight is refused.
- New and changed settings: "Apex Predator Stacks" (Hunter's Fury; it counts except in
  fights with talent triggers and a distance), and Virtuoso's one setting is now three:
  "Symphony bonus from kills within 25 m", "Symphony bonus from kills beyond 25 m" and
  "Symphony big bonus". A saved assumption set with Virtuoso's old setting, or with
  Afterburn's, Pakhan's or Prima Donna's stacks above their new caps (20, 3, 5), opens
  with that setting skipped and says so; in the command line, such a context is refused.
- Perfect Precision Strike has its own settings, "Perfect Precision Strike Stacks" (0 to
  2) and "Perfect Precision Strike close-range bonus": values saved on Precision
  Strike's no longer reach it, so set the Perfect's again. Also new, and off unless set:
  "Precision Strike target within 20 m", "Combat Medic +1 Skill Tier" and "Combat Medic
  Overcharge".
- Umbra Initiative's settings are renamed to match the game: the stacks setting was
  "Umbra Into the Light Stacks" and is "Umbra From the Shadows Stacks" (a saved value
  stays with it), "Umbra Into the Light bonus" is "Umbra From the Shadows bonus", and
  "Umbra Shadow Stacks to Consume" is "Umbra Into the Light Stacks to Consume". A new
  "Umbra Into the Light Stacks" is used only by fights. "Intimidate eligible close
  target" is now "Intimidate target within 10 m". True Patriot's "White repair ready" is
  now "True Patriot White repair waiting".
- New settings that fights set and that change nothing elsewhere: "True Patriot colour
  now", "True Patriot White on enemy", "Hostile Negotiations mark on enemy", "Rules of
  Engagement mark on enemy", "Camaraderie mark on enemy" and "In Plain Sight Decoy
  reset". "Ground Control full-armor pass" is on unless you turn it off; off, Ground
  Control gives nothing.

Changes since 0.2.0-beta.9 that move stats, previews and estimates, and any fight that
uses them:
- The season's values above.
- More bonuses are bullets only, the new "Bullet Damage Multiplier": Striker's,
  Heartbreaker's and Hunter's Fury's, Ongoing Directive's four-piece, Heatstroke, Aces &
  Eights' four-piece, Tip of the Spear's Signature Moves, and Intimidate, Versatile,
  Sadist, Eyeless, Ignited, Ranger, Flatline, Thunder Strike, Immobilize, Head
  Scratcher, Pressure Point, Behind You and Brazen with their Perfects. Shots don't
  move, but Afterburn's and Regicide's damage no longer take them; only the exotics'
  bullets-only bonuses still do.
- On Point's stack cap is the magazine + 1.
- True Patriot's Red setting raises skill and status damage too, and Blue's lowers the
  damage you take, so armor breaks and you go down later; White's repair setting (now
  "True Patriot White repair waiting") no longer does anything.
- Precision Strike's bonus also needs "Precision Strike target within 20 m", and raises
  skill damage as well. Busy Little Bee's bonus now applies to the Bee in hand too.
- Hard Wired's Feedback Loop setting adds to Skill Damage and Repair Skills, not to the
  totals, so it gives a little less (one build's Chem Launcher hit 2.6% less).
- Rigger's "Rigger interacted-skill bonus" setting multiplies 20 skills' damage, where
  it added to Skill Damage: more with much Skill Damage, less with little. Most burns
  and bleeds, the Leech Hive, Gas Bomber Drone, The Howl, repairs and Overcharge
  previews don't take it.
- Alternating Current's stacks likewise move into each skill's own damage, so the Leech
  Hive, Gas Bomber Drone, The Howl and skills' burns and bleeds no longer gain.
- Trauma Specialist (Ongoing Directive) raises talents' and weapons' bleeds too. Its
  +100% now adds beside Status Effects, and in the Artillery Turret's, Explosive Seeker
  Mine's and Stinger Hive's damage it adds where it doubled them: less with Skill Damage
  or Status Effects.
- Burns: with "Spontaneous Combustion initial-burn bonus" on, talents' and weapons'
  burns take x1.25 too, as skills' did. Ortiz: Exuro's three-piece 40% burn damage sits
  beside Status Effects (x1.4 at 0%, less above), and with four pieces and Heatstroke
  the Incinerator Turret's range preview is 18.75 m.
- Aegis's Stoic is its own factor outside the 90% resistance cap, multiplying other
  resistance rather than adding to it: with Challenger and three enemies targeting you,
  a hit deals 0.54 of itself, not 0.485.
- Umbra Initiative: with the backpack, Into the Light spends 20 stacks a second, which
  halves the delivery time of "Umbra Into the Light Stacks to Consume"; From the
  Shadows' stack consumption is retired.
- Perfect Entrench repairs 30% of max armor, not 20%.

Changes since 0.2.0-beta.9 that move fight results:
- The gear sets and talents above, in fights with talent triggers, and "At full armor".
- A damaging skill impact landing after a kill, before the next enemy arrives, now lands
  as it arrives, with its burn or bleed, where it was lost (at most one impact a skill
  in each such gap).
- Trauma Specialist's +50% lengthens talents' and weapons' bleeds in fights.
- Under enemy fire without talent triggers, fights set "Stoic Enemies Targeting You" to
  "Enemies Attacking" (at most 8), "Stoic Additional Decoy Targets" to 0, and "Target is
  not targeting you" and "Mantis target is not targeting you" off (every enemy targets
  you), and leave True Patriot's White repair out where its setting on refused the
  fight; each says so. Fights under fire with Entrench's setting on now run with talent
  triggers, and are still refused without.

New in 0.2.0-beta.9, for testers coming from beta.8:
- Nearly every skill runs in fights with skills on (with talent triggers, they need
  enemies firing back): damage skills (the Demolisher Firefly with the "Target has a
  weakpoint or is a mech" setting), repairs (once your armor is below full; left out
  without enemy fire), buffs and covers (left out without talent triggers; covers need you
  in cover), Decoy, Jammer Pulse and EMP, Achilles Pulse (with its "Body Hits on Marked
  Zones (%)" setting) and Reviver Hive. Scanner Pulse, Remote Pulse and Tactician Drone are
  left out of the fight; Striker and Bombardier Drones and Shrapnel and Corrosive Traps are
  still refused.
- Many fights refused before run: under enemy fire (System Corruption, Future and Umbra
  Initiative, Symbiosis), with talent triggers (Overflowing, Close & Personal, Salvage,
  Determined, Headhunter and others) and in weapon rotations (six more weapons, which lose
  damage past their optimal range).
- Fights with talent triggers list each active gear set's settings that no fight drives,
  with their values, such as "Concentrated Company (Camaraderie Stacks: 0)". Set them on
  the Assumptions tab if you want them counted.
Changes in 0.2.0-beta.9 that moved results: Hackstep Protocol's bonus multiplies all weapon
and skill damage; Headache's cap is a share of your maximum armor; Transference
Overclock's Hive haste shortens hives' cooldowns; Prima Donna's reload is 4.99 s in fights;
base magazine bonuses are raised by Magazine Size %; in fights with talent triggers,
Headache, Chemical Agent, Head Scratcher and Pakhan come from the fight, and with a weapon
rotation so do the swap talents (Unwavering, Back and Forth, Perturb, Faster Than
Reloading, Versatile).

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
