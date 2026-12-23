# ADR 0069: The Chatterbox's refill and St. Elmo's Engine's shock ammo in fights

Status: Accepted, 2026-12-11. Done. Stage 1 (The Chatterbox): its row came with `r243.candidate.1` (R243). Stage 2 (St. Elmo's
Engine): its rows came with `r245.candidate.1` (R245), adopted 2026-12-12.

## Context

Two exotic weapons whose talents are about the magazine, and which fights play in part or not at all:

- **The Chatterbox** (Incessant Chatter): rate of fire by the enemies near at a reload, which fights play, and "Kills refill 50% of your
  magazine", which they don't. ShadeTech read the second on 2026-11-04 (COUNT_COVERAGE_HANDOFF.md): a bullet's kill puts back a share of the
  magazine. The pack's `refill` only fills it whole.
- **St. Elmo's Engine** (Actum Est): "Shooting an enemy with this weapon will give 1 stack. At 100 stacks the next magazine will be 100%
  filled with shock ammo." Nothing is played. R39 read it: each hit not made with shock ammo adds a stack; at 100 they reset, and the next
  completed reload grants one magazine of shock rounds (at once if the magazine is empty then). What a shock round does was unknown, so ADR
  0005 left it out.

What has changed since for the second: fights hold rounds apart from a magazine (`kind: "rounds"`, ADR 0043's Hollow-Point), and R184 found
that `combatsystem.juice` ties a special ammo to the rule that says what its rounds do. The shock ammo's may be readable the same way.

The other exotic talents fights don't play are left out here. Ouroboros needs statuses on the player that a fight rarely has. Firestarter's
needs enemies' hazard protection, and Bluescreen's, Nemesis's, The Ravenous's and Bittersweet's are each a subject of their own.

## Decisions

Stage 1, The Chatterbox:
1. **A share of the full magazine,** as the weapon's state stands at the kill, in whole rounds (rounded down), up to a full magazine.
2. **Before the fight decides on a reload:** a kill with the last round puts the rounds back, so nothing is reloaded, and nothing swaps away
   from an empty magazine.
3. **The weapon's own kills only:** a skill's, a status's or a blast's put none back.

Stage 2, St. Elmo's Engine, on R243's readings:
1. **Hits to 100,** each hit of the weapon counting but those with its shock rounds, then reset.
2. **The magazine less one** (`int((magazine − 1) × 100%)`), as the weapon's state stands at the grant, added to any left, uncapped.
3. **At the next completed reload,** unless the magazine is empty at the hundredth hit, when they come at once. A hundredth hit with rounds in
   the magazine while a grant waits is lost.
4. **Each shock round that hits shocks the enemy,** 3 s × (1 + the status duration bonus), as a status rule gated on the rounds' key.
5. **Two kinds at once** (the owner's call, 2026-12-11, as R243 found no order in the data): the kind granted first fires first, until
   it's spent, then the other. A hit with Hollow-Point rounds counts toward the hundred.

Settled as they are (2026-12-13), each an in-game check until a reading says otherwise:
6. **One shock grant a fight with Ongoing Directive:** Hollow-Point's cap tops its rounds up at each marked kill, so the weapon never
   completes a reload and a waiting grant never comes (R245). This stays until R184's reload check settles it.
7. **A shock round's shock lasts its full 3 s on every enemy,** elites and named enemies too, and deals no EMP damage (R245, R246).

## Engine fields

Stage 1 (built 2026-12-11): the `grant` kind `magazine_share`, on a weapon talent's buff on `kill`, `headshot_kill` or `crit_kill`, with
`grantAmount` the share (PACK_SCHEMA_V2.md). It comes back the way Boomerang's round does (ADR 0065).

Stage 2 (built 2026-12-11), on `rounds` rules (PACK_SCHEMA_V2.md): several rounds keys in a build, fired in the order granted; `count`;
`whileOff`, a rounds key that shuts the rule while on; `lessRounds`; and `atReloadEnd`. St. Elmo's rows would be a `rounds` rule on `hit`
with `count` 100, `whileOff` its own key, `lessRounds` 1 and `atReloadEnd`, and a `status` rule on `hit` applying `shocked`, gated on that
key.

## Plan

1. **Stage 1:** done. Its row, adopted 2026-12-11 with `r243.candidate.1`; ShadeTech's figures reproduce.
2. **Stage 2's readings:** in (R243_SOURCE_REVIEW.md sections 2 to 5).
3. **The owner's call** on the order of two kinds: made. Stage 2's engine: built.
4. **Stage 2's rows:** adopted 2026-12-12 with `r245.candidate.1`; ShadeTech's figures reproduce.

## Consequences

Fights with The Chatterbox and kills in them reload less often, and its kills keep the reload's rate of fire longer, as that lasts until
the next reload. Against normal enemies the magazine never empties, so the rate of fire, which comes at a reload, never does: three at
once, weapon DPS falls. That follows the game's text ("When you reload"); in the game a player could reload on purpose, which fights
don't.
