# ADR 0062: shots counted from hits (Adaptive Instincts, Binary Trigger)

Status: Accepted, 2026-12-08, on R228's readings (ShadeTech, `docs/reviews/R228_SOURCE_REVIEW.md`) and the owner's
calls, and done (R229's rows adopted 2026-12-09 as `r229.candidate.1`). Proposed the same day as a plan: with ADR 0061's rows out
with ShadeTech (R225 to R227), the owner chose these two exotic weapon talents next (2026-12-08). Each reads a setting for a buff that hits build; fights roll every hit, but no rule counts them for
these talents. R228 asks for the source's readings first.

## Context

The talents and what the pack does today:

| Talent | Weapon | Text (pack) | Reads | Coverage |
| --- | --- | --- | --- | --- |
| Adaptive Instincts | the Chameleon (assault rifle, 900 RPM, 30 rounds) | 30 headshots give 20% critical hit chance and 50% critical hit damage for 45 s; 65 body shots give 90% weapon damage for 45 s; 20 leg shots give 150% reload speed for 45 s; buffs refresh out of combat | three settings, `chameleon_headshot_buff_active`, `chameleon_bodyshot_buff_active` and `chameleon_legshot_buff_active`, each on its stats | `complete` (conditions as settings) |
| Binary Trigger | the Merciless (rifle, 400 RPM, 30 rounds) | fires on trigger pull and release; both bullets hitting the same enemy give a stack; at 7, shooting an enemy deals 500% amplified damage and a 7 m explosion of 500% weapon damage, consuming the stacks | `binary_trigger_empowered_shot` (x6 on `weapon_damage_multiplier`); the explosion isn't in the pack | `complete` (conditions as settings) |

No rule in `simulation.json` sets any of these keys, so a fight reads each setting as set throughout: an Adaptive Instincts buff is on
for the whole fight or never, and every Merciless shot is empowered or none is, without its explosion.

What fights have:
- **Every bullet's hit roll and its location:** a hit, then a headshot by the user's share (`practical_headshot_share`), else a body
  hit. Rule events `hit`, `headshot`, `body_hit`, `crit`, `kill`, and `hit_pellet` per pellet. **No legs:** a body hit is anything not
  the head.
- **Stack rules:** `stacks` with caps, lengths, refreshes and losses; a `buff` gated on full stacks (`whileFull`) and one that spends a
  stack rule's stacks (`spendsStacks`, ADR 0040: On Point); counts held per enemy (`resetOn: "target_death"`).
- **Blasts** (ADR 0013): damage around an enemy within a reach, from a stat, with `receiverFactor` and kill credit rules.
- **Several enemies** at once, each at its distance, and the target changing (`target_changed`).
- **Not in fights:** legs, aiming, being out of combat, and a weapon that fires on the trigger's release: each shot is one bullet at
  the weapon's RPM.

## Questions for the source (R228)

- **Adaptive Instincts:**
  1. What counts: each bullet that hits an enemy, by the body part it lands on? Do kills, armor hits or hits on any enemy count, and
     does a headshot also count as a body shot?
  2. On reaching 30 (65, 20): is the count spent, so the next buff needs 30 more, or does it hold? Can a buff be earned again while it
     runs, and does that renew its 45 s?
  3. Do the counts decay, or reset at a reload, a swap, a kill or leaving combat? What does "refresh when out of combat" do?
  4. Are the three independent, and is there a cap on their stacking?
  5. Legs: which body parts count as leg shots? (Fights would need a share of body hits on the legs as a setting, 0% by default, as
     ADR 0036 did for the Achilles' zones, or leave the reload bonus as a setting.)
- **Binary Trigger:**
  1. The firing: does the weapon's 400 RPM count each bullet, pull and release alike, so a pull's pair is two consecutive shots? Does
     the release fire with the trigger held down (full-auto play), and how long is the gap between the two?
  2. A stack: both bullets of one pull hitting the same enemy. Does a miss, a different enemy or a kill between them lose the pair? Is
     there a cap above 7, a decay, or a loss at a reload or a swap?
  3. At 7: which shot is empowered, the next bullet that hits, or the next pull's pair? Is "500% amplified" x6 (the pack) and
     which bracket is it in? Does the empowered shot also build a stack?
  4. The explosion: centred on the enemy hit, 7 m, "500% weapon damage": the weapon's damage before or after its bonuses, crits and
     headshots? Does it hit the target itself, and take the empowered x6? Can it crit or kill, and do kills credit the weapon?
- **Both:** are the PvE values the ones in the pack, and does anything differ in PvP?

## R228's readings

Answered in ShadeTech (`docs/reviews/R228_SOURCE_REVIEW.md`). The pack's PvE values all match (30, 65, 20; +20% and +50%,
+90%, +150%; 45 s; 7 stacks, 7 m, 500%, x6); PvP differs. Nothing read changed since build 6615452.
- **Adaptive Instincts** (`talent_exotic_assault_rifle_vector_mk2`, rules only):
  - each damage event of the player's own bullet on an enemy counts by the body part it lands on: head (head, helmet, mask, head
    armor), body (body, chest and arm armor, arms and hands) or legs (legs, feet, leg armor). Weak points and shields count for none;
    a headshot counts only as a headshot. Kills count (inferred); turrets' bullets don't;
  - at 30 (65, 20) the buff starts and spends the count, back to 0. While a buff runs, that part's hits don't count, so it can't be
    renewed by hits; counting starts again from 0 as it ends;
  - no decay, and no reset at a reload, a swap, a kill or leaving combat (inferred for holstering). Out of combat a running buff is
    held at its full 45 s, so one can be carried into a fight (inferred);
  - the three are independent: separate counts and buffs, all three at once possible.
- **Binary Trigger** (`talent_exotic_rifle_mk1`, rules and a script):
  - the Merciless has 400 RPM and a binary fire event; the data gives neither the pull-to-release gap nor whether 400 counts bullets;
  - a stack is a pull bullet and the next bullet, the release, both hitting the same enemy. A miss, another enemy or the pull's kill
    gives none and loses nothing. Cap 7; no decay, and no loss at a reload, a swap or leaving combat;
  - at 7, the next bullet hit (any enemy) arms a x6 on the player's projectile damage (`weapon_damage_multiplier`'s kind), and the
    bullet hit after takes it. At that hit the script removes the x6, sets off the explosion there and spends the stacks;
  - the explosion: a 7 m sphere of 5 x `PhysicalDamageMaxFinal`, Regicide's shape (R88): a body shot's maximum per-bullet damage with
    weapon-damage bonuses, no crit, headshot, amplified or distance term, no falloff and no x6. It hits the target too (inferred). Its
    source is the script, so it isn't a weapon kill (inferred);
  - after it, for 2 s hits don't arm (stacks still build), and pairs completed within 0.5 s are lost (inferred). The empowered bullet
    builds no stack (inferred). With one enemy and every bullet hitting: one x6 bullet and one explosion per 18 bullets (inferred).
- **In-game checks:** R228's items 1 to 13.

## Decision

The owner's calls, 2026-12-08, on what R228 leaves open:
1. **Adaptive Instincts' legs stay a setting.** Fights have no leg hits, and the leg buff changes only reloads, so
   `chameleon_legshot_buff_active` stays the user's setting in every result. No leg share.
2. **Adaptive Instincts starts fresh in driven fights:** counts at 0 and no buff at the start, as Hunter's Fury and Virtuoso do (ADR
   0039). A buff carried in from out of combat is left out, and the result says so. The head and body settings stand only in static and
   preview results, and in fights without talent triggers.
3. **Binary Trigger follows R228 in full:** a fight's bullets of the Merciless alternate pull and release at its 400 RPM per bullet; a
   pull and its release both hitting the same enemy, the pull not killing it, give a stack, up to 7; at 7 the next hit arms and the hit
   after takes x6 and the explosion, spending the stacks; then 2 s in which hits don't arm and 0.5 s in which pairs are lost. The
   explosion hits the enemy hit and every enemy within 7 m, for 5 x the weapon's per-bullet damage, with no crit, and its kills are not
   the weapon's. In-game items 7, 8, 10 and 12 may correct this.
4. **The after-kill rotation stays** (separately, asked with these): ADR 0005's rotation swaps only to a weapon with rounds left, and
   nothing reloads a holstered one, so once a weapon is holstered empty the swaps stop. R227's handoff saw it; no result changes.

So, in driven fights:
- **Adaptive Instincts:** each `headshot` adds to the head count and each `body_hit` (a hit not on the head) to the body count, kills
  included. At 30 (65) the 45 s buff starts on that hit and the count is spent; while the buff runs, that count gains nothing.
- **Binary Trigger:** as call 3, with the shot rolls fights make now (one bullet a shot, hit or miss, head or body).

Choices this ADR makes where R228 leaves the source open:
- **The buff starts on the hit that fills the count.** That hit isn't raised by it (the source's buff starts as its rule hears the
  hit; R228 item 2 may say otherwise).
- **The pairing counts the weapon's own bullets from the fight's start:** odd ones pulls, even ones releases, through reloads and
  swaps, a miss included. A pull that kills its enemy leaves the release to the next enemy, with no stack.
- **The armed x6 belongs to the Merciless:** with a rotation, the other weapon's hits neither arm nor take it (R228 item 13 may say
  otherwise).

## Plan

1. **Readings** (R228): sent as ShadeTech, answered in `0b5a7b7`.
2. **The owner's calls** (2026-12-08, above). This ADR is accepted.
3. **The engine:**
   - 3a. **Adaptive Instincts:** a buff that starts on the hit that fills its talent's `stacks` rule and spends them, the stacks gaining
     nothing while it runs. ADR 0040's `spendsStacks` comes close: it spends on any live stack, and holds the stacks while the buff runs;
     what it lacks (waiting for full stacks, and starting on the filling hit) is built here.

     BUILT 2026-12-08 as `spendsFull` on a `spendsStacks` buff (PACK_SCHEMA_V2.md): the buff's event is the stacks' only one, and it
     starts once an event's gains reach the cap (later, if its own gates shut it out then). Adaptive Instincts' head and body buffs are then each a `stacks` rule (on `headshot` or
     `body_hit`, cap 30 or 65) and a 45 s buff spending it at full. The committed pack has no rows yet, so the settings stand until
     they are adopted. No result moves.
   - 3b. **Binary Trigger's pairs:** a `pair_hit` event, fired when a pull bullet and its release both hit the same enemy and the pull
     didn't kill it, from the weapon's own bullet count; the stacks are a `stacks` rule on it, cap 7.

     BUILT 2026-12-08 as the event `pair_hit` (PACK_SCHEMA_V2.md): each weapon's bullets count from 1 in a fight, hit or miss, through
     reloads and swaps, and a release landing on its pull's enemy, the pull having landed without killing, fires it. It's a weapon event,
     so a rule with the Merciless's tags hears its bullets alone. The committed pack has no rows yet. No result moves.
   - 3c. **The spend:** at full stacks a hit arms a key, and the next hit takes the x6 and fires a blast (ADR 0013) of a stat around that
     enemy, spending the stacks; a lockout after it in which hits don't arm, and a window in which `pair_hit` is lost.

     BUILT 2026-12-08 as `clearsOnConsume` and `clearPause` on a buff, and `onTarget` on a blast (PACK_SCHEMA_V2.md). The empowered
     shot is `binary_trigger_empowered_shot` as a buff on `hit`, gated on full pairs (`whileKey`, `whileFull`), spent by the next `hit`
     (`consumeOn`), with `every` 2 and `cooldownFromEnd` for the lockout from the spending; spending it empties the pairs, which gain
     nothing for 0.5 s (so the spending bullet builds none). The explosion is a blast on `hit` gated on that key (`whileKeys`, read before
     the hit's rules) with `onTarget`: it lands on the enemy hit too, on the dummy and with one enemy at a time, its amount read after the
     hit's rules (so without the x6), and its kills are status kills, settled after the shot. The pack's modifier on the key makes the spending shot x6. With one enemy and every bullet hitting, the
     first spending shot is the 16th bullet and one comes every 18 after while no reload gets in the way. The committed pack has no rows
     yet. No result moves.
4. **Rows:** asked of ShadeTech after the engine (R229 on), with text, coverage and figures; then their adoption, recorded in the
   ledger.

   R229 SENT 2026-12-08 as ShadeTech: rows for both talents on the engine of #579 to #581, with the settings' text,
   coverage and figures.

   ANSWERED 2026-12-09 (ShadeTech) with `r229.candidate.1`, the rows as asked, and ADOPTED the same day. ShadeTech's
   figures reproduce (HitCountShotsRowsTests); the ledger records the changes.

## Consequences

Before the rows were adopted, fights read the four settings. Since `r229.candidate.1`, driven fights build Adaptive Instincts' head and
body buffs and Binary Trigger's stacks, empowered shot and explosion from hits, and static and preview results keep the settings. The
leg buff stayed a setting everywhere until `r266.candidate.1`, which drives it from leg hits; since `r268.candidate.1` the body count
takes torso and arm hits (ADR 0074).
