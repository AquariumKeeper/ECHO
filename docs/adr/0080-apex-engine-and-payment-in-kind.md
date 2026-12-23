# ADR 0080: Apex Engine's hit count and Payment in Kind's bleed

Status: Accepted, 2026-12-22. Built and adopted the same day as `r279.candidate.1`.

ShadeTech read both talents before a request was sent (CATHARSIS_APEX_SOURCE_REVIEW.md sections 2 and 3, ShadeTech). **(inf)** marks its
inferences.

## Context

Two talents play too kindly in fights:

- **Apex Engine** (four Apex Protocol pieces) counts 50 hits a stack. In the game the count also loses 2 hits a second, all the time. It loses 1
  with two Guardian skills equipped, and none for 10 s after using one. At 8 hits a second a stack takes about 8.3 s, not 6.3 s. The talent also
  takes 10 s off running cooldowns every 50 hits, full stacks or not. Fights have neither.
- **Payment in Kind** (the Backfire) builds up to 100 stacks of Critical Hit Damage. Its cost is a bleed: a finished reload puts one on you for
  0.5% of your maximum armor a stack, half your armor at 100 stacks. Fights show the damage and not the cost.

Voracious (The Ratel) was read in the same review. Its loss while idle stays out, as ShadeTech advises: fights rarely leave the weapon idle.

## The design

**A loss on a rule's partial count**, `countLoss`: an amount every so many seconds, a smaller one with two listed skills equipped, and a pause
after using one. The cooldown cut is a second rule on the same event with the same count and loss, so both reach 50 together. It needs
nothing else new.

**A status a talent puts on the player**, `simulation.selfStatuses`: the talent's stacks key, the status, the delay, its length and period, and the
share of maximum armor a tick takes for each stack.

Both change results only once a pack has the rows.

## How the open points were settled

None needed the owner's call. Each follows the script, or takes the plainest reading where it's silent:

- **The loss ticks on whole seconds of the fight.** The script's timer starts with the talent, so the phase is arbitrary.
- **The count can't go below 0**, and the stacks keep their own 60 s.
- **The same number of stacks brings no second bleed**, as the script keeps the last number until the stacks run out. Staying at 100 stacks bleeds
  you once.
- **The bleed isn't shortened by Hazard Protection.** Nothing in the script names it. An in-game check can settle it.
- **Vigilance hears its ticks as damage taken; talents that count hits taken don't.** Vigilance's rule names damage you deal yourself, so each tick keeps it
  off for 4 s (Perfect 3 s). Vicious Cycle's and Rebalance's scripts leave such damage out. The pack has no field for this: the engine sends the
  player's own damage to `lockout` rules on `damaged` alone, which are Vigilance's two. (It was first built with no talent hearing it; R279 corrected it.)
- **The bleed is sized as it goes on**, not at the reload: the script reads the stacks afresh then (inf, R279). Hits in those 0.6 s count, and none goes on
  once the stacks have run out. The skip at the same number compares the reloads'.
- **Nothing lowers it or gives it back:** not Quantum's cut, Tenacity's delay, Makeshift Repairs or Prima Donna. It still puts off armor
  regeneration and Ground Control, which wait for you to take no damage at all. ShadeTech finds that Quantum, Makeshift Repairs and Prima Donna don't
  check who dealt the damage, so they likely do answer to it (inf), and advises waiting for an in-game check. Tenacity's part is in game code.
- **One bleed at a time.** While this one runs, an enemy's neither extends it nor starts another. The script takes off any bleed before it puts
  on its own, and doesn't say what an enemy's does after.
- **A hit that kills still counts** toward both talents, as it does for every talent on hits. The scripts ask for a living target (inf).

## Plan

1. The engine, with tests. (Done.)
2. ShadeTech's rows, adopted byte for byte (done, R279): the loss and the cooldown cut for Apex Engine, and the bleed for Payment in Kind. As read:
   - `countLoss`: `amount` 2, `every` 1, `withTwo` 1, `pause` 10, and Leech Hive, Corrosive Trap, Blackout Seeker, The Howl, the Trophy System and
     the Gas Bomber.
   - `selfStatuses`: `payment_in_kind_stacks`, bleeding, `delay` 0.6, `seconds` 10, `period` 0.5, `share` 0.00025.

## Consequences

- Slow weapons build Apex Engine's stacks much more slowly, and those landing 2 hits a second or fewer never do.
- The Backfire's player takes real damage from reloading, and can go down to it.
