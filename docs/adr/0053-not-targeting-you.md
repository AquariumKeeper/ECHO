# ADR 0053: "Not targeting you" in fights (Behind You, In Plain Sight)

Status: Accepted, 2026-12-04, and done: R206's readings (ShadeTech, R206_SOURCE_REVIEW.md), the owner's calls, the
engine (#513, #514) and R208's rows (`r208.candidate.1`, adopted 2026-12-04).
While R205 (Concentrated Company, ADR 0052) was out, the owner chose these talents next. Their condition, "the target isn't targeting
you", is the opposite of Stoic's count (ADR 0051), whose engine knows when a Decoy draws the fire.

## Context

The talents:

| Talent | Text | The pack |
| --- | --- | --- |
| Behind You (weapon) | Amplifies weapon damage by +20% to enemies that are not targeting you | `projectile_weapon_damage_multiplier` mult 0.2, gated on `target_not_targeting_player` |
| Perfect Behind You | the same at +25% | mult 0.25, the same gate |
| In Plain Sight (the Mantis, an exotic marksman rifle) | Headshot and weakpoint damage against enemies not targeting you is amplified by 65%. Headshot kills reset the cooldown of your Decoy Skill; this bonus waits until the Decoy goes on cooldown if it's active. Its scoped view shows more about such enemies | `headshot_damage_multiplier` mult 0.65, gated on `mantis_target_not_targeting_you`; weakpoints and the Decoy reset aren't modelled (the stat's own text says so, and zone hits take none of it, ADR 0036) |

- **Two user settings,** both selectors under "Enemy target", off by default: "Target is not targeting you"
  (`target_not_targeting_player`) and "Mantis target is not targeting you" (`mantis_target_not_targeting_you`), kept apart on
  purpose. No rule in `simulation.json` sets either, so every fight reads the setting: off, no bonus, unless the user turns it on,
  and then on throughout.
- **Coverage:** all three say `complete` on R35's parameter comparison, "condition as an assumption input". For In Plain Sight that's
  overstated: its weakpoint damage and Decoy reset aren't in the pack.
- **Settled already:** Behind You's bonus is for projectiles (R174, `projectile_weapon_damage_multiplier`); In Plain Sight's is a modifier
  on the part struck (R163, ADR 0036). Each `mult` multiplies by 1 plus its value.

What the source has said already:
- **R203 (ADR 0051):** Stoic counts agents whose current target (`Entity:Target`) is the player. A Decoy's enemies target the Decoy, which
  Deceit finds 1 s after the skill is used. Whether shocked, blinded or disrupted enemies keep the player as their target is game code;
  ADR 0051 counts enemies behind cover, reloading, shocked or disrupted as still targeting the player.
- **R158 (ADR 0034):** the Decoy works by threat; the owner chose that it draws all the fire while it lasts.

What fights have:
- **Every enemy fires at the player** in fights under enemy fire: one at a time, the target and `enemy_attackers`; several at once, each
  living enemy. Nothing else draws fire but the Decoy.
- **The Decoy** (ADR 0034) draws every landing hit while its use runs and its health lasts, with or without talent triggers, from the
  moment it's out, but for a shot at the very moment it deploys (R158's threat reaches enemies within 70 m every 5 s; the owner chose
  an at-once draw of all). It needs a fight with
  skills. ADR 0051's target counts already hold when it draws (`TargetCountState`, the Decoy's windows), but only in driven fights with a
  `targetCounts` row, and on Stoic's grid: within 100 m, at most 8, recounted every 1 s.
- **One at a time,** between a kill and the next target's arrival there's no target being shot.
- **Without enemy fire** no enemy attacks, so nothing says whom they target.
- **Live reads:** with talent triggers each shot (each pellet) reads the fight's state, so a driven key reaches the next hit's
  multiplier. Both keys
  are selectors whose only value is `true`: a fight turns one off by writing an empty value, as it does `full_armor` (ADR 0050), since
  dropping the key would fall back to the user's setting.
- **Cooldown grants:** `skill_cooldown` (a share, 1 a reset) acts on every skill cooldown running, and `grantHoldDelay` holds a grant
  until a cooldown next starts (Skilled). Neither names one skill, so a reset of the Decoy alone has no field. A headshot kill is an
  event (`headshot_kill`) fights already fire.

## Questions for the source (R206)

0. **A first reading** of Behind You, Perfect Behind You and In Plain Sight on build 6644249 (Y8S4): listeners, attributes and the PvE
   values (20%, 25%, 65%), with any PvP values.
1. **"Not targeting you":** what each tests (`Entity:Target` as Stoic does, a threat list, line of sight, the enemy facing away), and
   when: at each hit, on a tick, or at the shot's start. Is an enemy with no target (just arrived, blinded, confused, disoriented,
   shocked) "not targeting you"? An enemy that targets an ally, a turret, a drone or a Decoy?
2. **What each amplifies** (R174 and R163 settled the projectile filter and the part struck):
   - In Plain Sight: does it need the scope (aiming down sights), as the text's first line suggests? How does it combine with
     Shakedown's and Headache's headshot bonuses, which the pack multiplies together, and does it reach a weakpoint or armor zone hit?
   - Behind You: how does its ×1.2 combine with the other bullets-only multipliers (Striker's, Heartstopper's, Hunter's Fury's)?
3. **In Plain Sight's Decoy reset:** a headshot kill by the Mantis only, or any weapon's while it's equipped? The whole cooldown? "Waits
   until the Decoy goes on cooldown": held while the Decoy is out, then landing as its cooldown starts? Does a second kill while held
   add anything (the planner's held grants land once)? Any internal cooldown? Does a headshot kill of an enemy the Decoy has drawn
   count?
4. **Rows and checks:** rows you'd propose and engine fields they'd need (the likely shapes: the two keys driven from the fights'
   targeting state; a cooldown grant naming one skill), and in-game checks where the source can't say.

## Readings (R206)

R206 (ShadeTech) read the two talents' scripts on build 6644249 (Y8S4). **(inf)** marks its inferences.
- **"Not targeting you"** is no script variable: both talents use the game's combat-modifier filter `myTargetAggroType =
  IsNotTargetingSource`, whose meaning is native code. A modifier's filters are checked as each damage event is dealt (inf), so each hit
  reads its own target, with no tick or lag. Most likely it's the enemy's current target, as Stoic's (inf): an enemy with no target, or
  one targeting an ally, a turret or a Decoy, isn't targeting you (inf).
- **Behind You:** one multiplicative modifier on damage dealt, projectiles only, × 1.2 (Perfect × 1.25), added as the talent starts and
  never removed, with no other filter.
- **In Plain Sight:** four multiplicative modifiers, × 1.65 each, any source, by the part struck: `Head`, `HeadArmor`, and
  `WeakPointArmor1` twice, so a weak point might take × 2.72 if the engine multiplies them (inf). Nothing tests the scope. Each is
  a multiplicative modifier of its own, so both talents multiply with other bonuses (inf).
- **In Plain Sight's reset:** a headshot kill of a hostile enemy by the wearer, with any weapon, while the talent runs (the Mantis in
  hand), so in practice the Mantis's (inf); a skill's kill counts if it sets the headshot flag (inf), and a kill of an enemy the Decoy
  has drawn counts. With the Decoy's cooldown running it's cleared whole; otherwise (the Decoy out, or ready) one reset is held and
  lands as its cooldown next starts. A second kill while held adds nothing; no internal cooldown. The hold is lost on a swap (inf: the
  script stops with the talent, and its next start resets the held flag; check 8).
- **Values:** 20%, 25%, 65% (PvE); PvP 20%, 25% (no effect against agents) and 40%.
- **In-game checks** (eight, IN_GAME_CHECKS.md, R206): the Decoy's draw, no target, an ally's target, hip fire, weak points, a ready
  Decoy, two kills while out, a swap.

## Decision

The owner's calls (2026-12-04), all the recommended options:
1. **The keys follow the Decoy's draw at each hit:** in driven fights under enemy fire, a hit on an enemy the Decoy is drawing reads
   both keys on; any other hit reads them off. Not Stoic's 1 s grid, so with Aegis worn too the two can differ for up to 1 s after a
   Decoy starts or ends drawing. Outside a Decoy's draw, enemies that can't fire (shocked, disrupted, behind cover) stay targeting the
   player, as ADR 0051 has it (check 2); while it draws, every enemy is drawn, as the engine already has it.
2. **Fights under fire without talent triggers** set both keys off at the start (every enemy targets the player); the result notes the
   Decoy isn't followed there. Fights without enemy fire, static and preview results keep the user's settings.
3. **In Plain Sight's Decoy reset is built:** a cooldown grant naming one skill (the Decoy), on a headshot kill with the Mantis in hand.
   With the Decoy's cooldown running it clears it; with the Decoy out or ready, one is held and lands as its cooldown next starts, once,
   and is dropped on a swap away from the Mantis.

Following the source and the existing engine, without a further call:
- **Both keys from one state:** the Decoy's draw; the pack keeps the two selectors apart, each talent on its own.
- **Several enemies:** each hit reads its own enemy, so with several at once every enemy the Decoy draws counts (it draws them all).
- **The weak point** stays text only: fights have no parts. The coverage names the double modifier (check 5) and hip fire (check 4).

## Plan

1. **Readings** (R206, readings only), sent 2026-12-04 (ShadeTech), answered 2026-12-04 (`ecba7c7`).
2. **The owner's calls** (above), and this ADR accepted, 2026-12-04.
3. **The engine:**
   - **a.** (Built #513, `simulation.decoyDraws`.) A row driving a selector key from the Decoy's draw at each hit or pellet: `true` while a Decoy's use runs and draws (its
     health spent ends it at once; an enemy shot at the very moment it deploys still goes to the player), an empty value otherwise, and
     off from the start without talent triggers. The draw is the engine's own, without `TargetCountState`. The result notes where
     fights drive the keys and where a Decoy isn't followed, and the settings' text says so, as ADR 0051's do.
   - **b.** (Built #514, `grantSkill`.) A cooldown grant naming one skill. Today's held grants are fight-wide, wait for any cooldown and need a delay above 0, so it
     needs: a test of the named skill's own cooldown (the Decoy's runs from its use's end, so "out" is before that); a hold while it's out
     or ready that lands at once as its cooldown starts, once; and, under a weapon rotation, the hold remembering its weapon talent and
     dropped when that weapon leaves the hand (without a rotation the weapon never leaves).
4. **Rows** (R208, after ADR 0052's R207; sent 2026-12-04, ShadeTech): the rows, the text and coverage of the three talents
   (In Plain Sight `partial`: the native test, no target, allies, PvP, the weak point, hip fire, skill kills, the reset's swap) and the
   two settings' text, and figures. Then their adoption, recorded in the ledger. R208 answered (ShadeTech) with
   `r208.candidate.1`, adopted 2026-12-04: the rows as asked; a skill's headshot kill doesn't count (`headshot_kill` is a weapon's).
   The shot at the Decoy's use takes the bonus, as the schema has it, where R208 expected not; the owner kept it (2026-12-04).

## Consequences

- Fights with these talents under enemy fire would lose the bonus where the user had turned the setting on (enemies target the player),
  except while a Decoy draws the fire, and gain it there where the setting was off.
- The Mantis with a Decoy would use the Decoy more often, from headshot kills.
- Fights under fire without talent triggers lose both bonuses where the user had turned them on.
- Static and preview results keep the settings. No frozen build carries the three talents or the Mantis.
