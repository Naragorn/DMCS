# DMCS — implementation notes

Everything about how DMCS is built, verified and tested: build steps, the game APIs it uses (read in the decompiled
`ThunderRoad.dll`), how each mechanic works inside, the headless harness and the test log. The spec is `CLAUDE.md`;
the player-facing description and the full Mod Menu list are in `README.md`.

## Status

| Build step | State |
|---|---|
| 1. Project setup, SDK check, mod loads, Debug Logging, Mod Menu skeleton | **Done. Unit tests + in-game harness PASS (2026-11-16).** Menu look in the headset not checked. |
| 2. Charge Stagger | **Done. Unit tests + in-game harness PASS (2026-11-16).** Feel in the headset (real sprint + real swing) not checked. |
| 3. Disarm Strike | **Built, unit tests PASS, in-game harness PASS (2026-11-16).** Not checked in the headset yet. |
| 3b. Body Hit Disarm, chances per NPC type, shields, fling | **Built, unit tests + in-game harness PASS (2026-11-16, chance-per-type version).** Not checked in the headset; Twist Disarm not built (with step 5). |
| 4. Adrenaline | **4a (meter), 4b (critical / fatality, chest-stab finish), 4c (kneel and execution) and 4d (signals: ready sound, heartbeat, haptics, hand glow, Dark Messiah-style vignette) built, unit tests + in-game harness PASS (2026-11-16/17).** Block/parry and damage taken are unit-tested only. Nothing checked in the headset (sound, haptics and the vignette's look need it). 4e (dodge and catch bonus) built 2026-11-17, unit tests + harness PASS; the harness raises the game's attack event but no NPC really swings, so a real dodge is a headset check. |
| 5. Clash of Might | **5a (telegraph: big swing, flash, slow-motion) built 2026-11-17, 5b (block at the flash, lock) 2026-11-17, 5c (mode Off/Simple/On, rounds, push measure, outcomes) 2026-11-18; unit tests + harness PASS.** The slow-motion's "go" path, the flash's look, the timing and every push value are unit-tested / headset only. A real press against the frozen blade was never measured (see 5c). Twist Disarm built 2026-11-18, the three more flash sounds 2026-11-20 (step 7). |
| 6. Counter Parry and Power Parry | **Built 2026-11-20, unit tests + harness: see the test log.** Speeds are guesses; a real parry against a real NPC swing is a headset check. |
| 7. Skill tree gate, flash sounds DMCS 2–4 | **Built 2026-11-20, unit tests + harness PASS (suite 19/19).** The tree's look, buying with crystals and the sounds' feel are headset checks. |
| 8. Adrenaline magic (Fire, Lightning, Gravity); headset fixes 2026-11-22 (window 12 s, kneel distance, clash slow-motion reach) | **Built 2026-11-22, unit tests + harness PASS (all 20 scenarios, see the test log).** Look, feel and values: headset. Telekinesis not built. |
| 9. Telekinesis magic, Finisher on a downed enemy, Double Fatality (+ skill tier 3), Adrenaline skill tier 2 | **Built 2026-11-23, unit tests + harness PASS (21 scenarios, see the test log).** A real telekinesis grab and the feel: headset. |

## Versions (checked 2026-11-16)

| What | Value | Source |
|---|---|---|
| Game build | **1.3.2.261012003** | `Player.log` line `Game version: 1.3.2.261012003` (last run 2026-10-23); Steam buildid `25901209`, last updated 2026-10-14 |
| Unity | **2021.3.38f1** | `Player.log`: `Initialize engine version: 2021.3.38f1 (7a2fa5d8d101)` |
| Official SDK | **1.3.0 SDK** (master, last commit 2026-11-06) | `https://dev.azure.com/Warpfrog/BasSDK/_git/BasSDK` README. The GitHub repo `KospY/BasSDK` is frozen at 1.1.0 and says it moved to Azure DevOps. |
| API ground truth | the game's own `BladeAndSorcery_Data/Managed/ThunderRoad.dll` | decompiled with ILSpy 9.1 (`ilspycmd`), read-only, not shipped |

The mod compiles directly against the installed game's `ThunderRoad.dll`, so the API it uses is exactly the one the game runs, not the SDK's copy.

## Build

Requirements: .NET SDK 8 (builds the `net472` mod via the `Microsoft.NETFramework.ReferenceAssemblies` package — no Mono/Windows needed) and a local Blade & Sorcery install.

```sh
dotnet test                                               # build + all tests
dotnet format --verify-no-changes                         # lint
dotnet build src/DMCS/DMCS.csproj -c Release -p:DeployToGame=true   # copies DMCS.dll + manifest.json to Mods/DMCS
tools/harness.sh                                          # in-game scenarios, headless (see below)
tools/deploy.sh                                           # committed build into BOTH game installs (Linux + Windows)
```

Game path defaults to `~/.local/share/Steam/steamapps/common/Blade & Sorcery`; override with `-p:BasGameDir=...` or env `BAS_GAME_DIR`.

### Layout

| Path | Purpose |
|---|---|
| `src/DMCS.Core` | Pure logic (no game references): logger gate, feature toggles, reset logic, category names, Charge Stagger rule, speed history, stagger windows, slider values. Compiled into `DMCS.dll`. |
| `src/DMCS` | The mod: `ThunderScript` entry point, Mod Menu options, one class per feature. Target `net472` (same as working B&S script mods, e.g. HealthRegen.dll). |
| `tests/DMCS.Tests` | xUnit. Core logic flows + a metadata test that inspects the built `DMCS.dll` the way the game's ModManager does (via `MetadataLoadContext`, no game code executed). Needs the game install. |

## Mod Menu (inside)

Option names, ranges and defaults: `README.md` → Mod Menu. Each option is a static property with `[ModOption]` in its
feature class; slider ranges and defaults live in `DMCS.Core` (`*Settings`, `SliderSpec`), so tests can check that every
default is one of its slider values. Clash of Might has only its toggle so far.

## Charge Stagger (step 2)

A hit by the player on a living NPC staggers it when all of these hold:
- the player's top speed in the last *Speed Window* seconds is at least *Speed Threshold* (the game's own
  `Locomotion.horizontalSpeed`; measured in the Arena: walking **2.76 m/s**, full sprint **6.0 m/s**);
- the hit is fast enough: `|CollisionInstance.impactVelocity|` ≥ *Min Swing Speed* (swing, punch or projectile);
- the *Chance* roll succeeds.

Melee (held weapon, fist) always counts; thrown weapons and spells count while *Thrown And Spells Count* is on. For
those, the player's speed is taken **when the hit lands** (with the speed window), not when the item was thrown.
NPC-vs-NPC hits never count. Any number of NPCs can be staggered. A **second** charge hit on an NPC that is already
staggered (DMCS window, the game's own stagger, or lying down) **knocks it down** instead (*Second Hit Knocks Down*).

**Presets.** *Preset* sets six values at once; each stays adjustable, and changing one shows *Custom*:

| | Chance | Speed Threshold | Speed Window | Min Swing Speed | Strength | Duration |
|---|---|---|---|---|---|---|
| **Gamey** (default) | 100 % | 4 m/s (fast jog) | 0.5 s | 1 m/s | Full | 2.5 s |
| **Realistic** | 75 % | 5.5 m/s (near full sprint) | 0.15 s | 3 m/s | Medium | 1.25 s |

The running speeds rest on the measured walk/sprint speeds. The swing speeds (1 and 3 m/s) and the realistic chance
are **our picks, not measured** — how fast a real swing hits needs the headset. The preset row is saved but not
applied on load (`[ModOptionApplyOnPress]` → `applyOnLoad = false`): saved values load as they are and the row
follows them, so a preset never overwrites a custom setting.

**Deviation from the spec (agreed 2026-11-16):** the spec's `staggerDuration` cannot set how long the game's stagger lasts —
`BrainModuleHitReaction.StaggerCoroutine` runs until the stagger animation ends (`IsAnimatorBusy()`), only the level is selectable.
So *Strength* picks the game's level (`ForceStagger` with `StaggerLight / StaggerMedium / StaggerFull / Destabilize`), and
*Duration* is how long DMCS counts the NPC as staggered (the window for the knock-down and for Disarm Strike). For a knock-down the
duration is real: DMCS holds the NPC on the ground with `Brain.AddNoStandUpModifier` (harness: up after 4.2 s with 4 s, 1.4 s with 0.5 s).

`ChargeStagger.Staggered` is raised per stagger and knock-down for the Adrenaline meter (step 4).

## Disarm Strike (step 3)

### Row names renamed 2026-12-04 (one prefix per disarm path)

The game stores option values by name, so each renamed row starts from its default once. Old -> new:
Disarm Strike Enabled -> **All Disarms**; Disarm Requires Stagger -> Disarm Only When Staggered; Disarm Strike Needs Skill ->
Disarm Needs Skill; Parry Disarm Grace -> Disarm Grace After Parry; Disarm Drops Both Hands -> Drop Both Hands; Disarm Fling
Force -> Drop Fling Force; Disarm Chance -> Hand Hit Chance; Disarm Include Forearm -> Hand Hit Counts Forearm; Body Hit Drop
-> Body Hit Disarm; Body Hit Drop Chance -> Body Hit Chance; Drop Chance Per Extra Hit -> Body Hit Chance Per Extra Hit; Body Hit
Drop Chance Female/Smaller -> Body Hit Chance Female/Smaller; Body Hit Min Hand Speed -> Body Hit Min Speed -> Punch Min Speed; Twist Disarm Chance
-> Twist Chance; Body Hit Min Speed -> **Punch Min Speed** (4 Dec, later: it decides for hand and body hits alike; one more row that resets once to its default 1.5 m/s). New: **Hand Hit Disarm** (default on; off: a hand hit never disarms). Later sections and the changelog keep the old
names as they were then.

What the shared rows gate (read in the code, 2026-12-04):
- **All Disarms** (`DisarmStrike.Toggle`, with its skill gate "Disarm Needs Skill") gated hand hit, body hit, blade hit and
  twist, but not power parry and not the clash disarms. Now it gates all six: `ParryContact.DisarmsOn` (off: a hard swing is
  only a counter), the simple clash block at the star and `DisarmStrikeSettings.ClashWinDisarms` (a won lock: no disarm, the
  enemy staggers or kneels as when *Clash Win Disarms* is off). The row no longer uses the game's shared "Enabled" text, which
  would have shown "Enabled" instead of its name.
- **Disarm Only When Staggered** covers hand hit, body hit, blade hit and twist. Power parry (an attacking enemy is never
  staggered) and clash do not look at it.
- **Punch Min Speed** (Advanced, was Body Hit Min Speed) decides whether a touch of the player's hand or arm is a punch at all, so it applies to hand
  hit and body hit.
- The log names the path in every disarm and refusal line: "hand hit", "body hit", "blade hit", "twist", "power parry", "clash".

A player hit (any source: weapon, fist, thrown, spell) on a hand of an NPC that was **staggered before this hit** makes it
drop its weapon — both hands by default (*Drops Both Hands*), else only the hit side. "Staggered" = inside a Charge Stagger
window, staggered by the game itself (`Brain.currentStagger`), or lying down. It is judged at the hit's `OnStart`: the game's
own hit reaction pushes before `onCreatureHit` `OnEnd`, so without that the hit that *causes* a stagger would also disarm.
The same rule now applies to Charge Stagger's "second hit knocks down".

Release goes through `RagdollHand.TryRelease` and `EventManager.InvokeDisarm`, like the game's own hand-hit disarm
(`BrainModuleEquipment.OnDamage`, which needs `pushLevel == 2`). For *No Regrab Time* (or for good with *Stays Permanent*):
- any item that lands in its hands is released again (covers picking up and drawing from holsters);
- with *Stand Still* the NPC gets the game's `HumanDummy` brain (`Brain.Load`, which swaps the brain at runtime) — it stands,
  does not attack or flee — and gets its own brain back when the time ends.

Not yet verified in game: that `HumanDummy` never picks anything up, and how the release looks.
`DisarmStrike.Disarmed` is raised per disarm (for Adrenaline).

### Body Hit Disarm, shields, fling (step 3b)

- **Body Hit Disarm:** a player hit anywhere but the hand (forearm counts as body while *Include Forearm* is off) on an NPC
  that was staggered before the hit drops its weapons with *Body Hit Chance* (default 0 %, was 25 % until 4 Dec 2026). Each body
  hit in the same stagger that did not drop (a hit too early for *Body Hit Min Hits* counts too) adds *Body Hit Chance Per Extra
  Hit* (25 %). With *Body Hit Min Hits* 2 the first hit never disarms and the chances are 25 / 50 / 75 / 100 % from hit 2 on
  (chance of hit k = base + (k - 1) x extra). The count is cleared once the NPC is no longer staggered. The defaults are a
  first guess, not tuned in the headset.
- **Min Hits (Hand Hit, Body Hit, Blade Hit; 1-5, defaults 1 / 2 / 1; 4 Dec 2026):** within one stagger of an enemy a disarm on
  a path can only happen from the Nth qualifying hit of that path on; earlier hits are refused with `TooFewHits` and log
  "hit k of N". A hit qualifies when it passed every other guard (path on, by the player, enemy alive, not in the parry grace,
  staggered when required, something held / droppable, blade: fast enough and not cooling down); it counts when it was too early or
  its dice failed, and a disarm clears the count. Counted per enemy and path (`PathHitCounts`, `PathHitSettings.Enough`). The
  body path shares its count with the chance bonus. Hand and blade counts end with the stagger; with *Disarm Only When
  Staggered* off no stagger ends them, so they lapse after 4 s without a hit of that path (`UnstaggeredWindowSeconds`, a
  first guess). Body hits always need a stagger, so its count always ends with it. Min Hits 1 is today's behaviour.
- A body hit that does not drop shows sparks at each held weapon (the game's `HitMaterialMetal` effect: metal sound +
  `Bas.Particle.Collision.Metal`) and gives a `RagdollHand.HapticTick` in the player's hitting hand.
- **Fling:** a weapon knocked out by a hand or body hit gets `PhysicBody.AddForce(direction * Fling Force, VelocityChange)`
  along the hit's `impactVelocity` (3 m/s, a first guess).
- **Shields** stay in the hand unless *Shields Can Be Disarmed*; a shield is what the game's own disarm calls one
  (`ItemModuleAI.primaryClass == Shield`).
- **Chances per NPC type** (Body Hit Disarm): *Body Hit Chance Female* (`CreatureData.gender == Female`) and
  *Body Hit Chance Smaller* (NPC shorter than the player by at least *Smaller By* cm, default 0;
  `Creature.GetHeight()` = `morphology.height * lossyScale.y` for both). Both default to 0 % = the base chance, so they
  change nothing until set (the three defaults moved from 25 % to 0 % with the base on 4 Dec 2026). The first-hit chance is the highest that fits the NPC; the extra-hit bonus adds to it.
  Base 0 % with a female chance = only female NPCs.
- Not built: a link to the Threat mod's surrender state (dropped 2026-11-16, not testable in the harness yet).
- Not built: "grab the handle while staggered to take the weapon". The base game already gives a dagger or short sword to
  whoever grabs its handle, staggered or not (`Handle.OnGrab` → `Release()` when `axisLength == 0`; seen in a harness probe
  2026-11-16 with `DaggerCommon` and `SwordShortCommon`).

### Twist Disarm (step 3c, built 2026-11-18 with step 5)

- **Contact:** the player's held weapons' own collision handlers (`CollisionHandler.OnCollisionStartEvent`, subscribed on
  `EventManager.OnItemGrab` by a player hand and dropped on `OnItemRelease` when no player hand holds it, as the game's own
  `BladeDancer` subscribes `item.mainCollisionHandler`); the other side must be an item of type Weapon held by a living
  non-player creature. Source and target are swapped when the event comes the other way round. The game's
  `onCreatureAttackParry` was not used: `BrainModuleDefense.OnWeaponCollision` raises it only while the NPC is defending
  (read 2026-11-18), so it misses most blade contacts.
- **Roll:** `HandSpeeds` samples each controller's rig-local rotation (`PlayerHand.transform.localRotation`) every frame;
  `RollMeter` turns it into an angular velocity over 0.03 s; at the contact the fastest component along the held blade's
  long axis (grip → furthest damager, turned into the rig's space) in the last 0.15 s is the roll. A swing turns the blade
  around shoulder and elbow, not around itself, so it adds next to nothing; only the wrist's roll counts (spec).
- **Rework 2026-11-20 (user): only a staggered enemy** while *Disarm Only When Staggered* is on (`HitInfo.IsStaggered`:
  Charge Stagger window, the game's own stagger, off balance), chance default 100 %. Order in the rule: … InLock,
  TooSlow, Cooldown, NotStaggered, chance; so the log names a fast twist on an unstaggered enemy, and a slow touch starts
  no cooldown (a touch on the way in had blocked the twist 0.3 s later; slow touches are only logged once per 0.5 s).
  Measured: the game's light stagger (`push=1`) lasts 0.5–0.9 s, push 2 knocks the NPC off balance for 0.9–1.3 s.
- **Rule** (`TwistRule`, Core, unit-tested): Disarm Strike and *Twist Disarm* on, an enemy weapon, not a kept shield,
  not during a Clash lock, one decision per enemy per 0.5 s (a single clash raises several collision events), roll ≥
  *Twist Min Roll Speed* (400°/s, guess), then *Twist Chance* (50 %). No stagger needed. The disarm goes through
  `DisarmStrike.DisarmAlong` (fling along the hit, no-regrab lock, stand still, Disarm adrenaline, catch bonus).
- Log: `blade on HumanMale0's SwordShortCommon: no twist disarm, TooSlow (roll 0°/s (min 400), hit 2.52 m/s)` and
  `twist disarm on HumanMale0's SwordShortCommon (roll 904°/s (min 400), hit 2.31 m/s)` (harness 2026-11-18).
- Harness after the rework: `step3c` (not staggered → `NotStaggered`; staggered but slow → `TooSlow`; Twist off →
  nothing) and `step3d-twist-disarm-staggered` (blade ready beside the NPC's with `player-strike-weapon phase=ready`, a
  `push=1` torso hit, then a longer, deeper strike: 0.5 s, 0.4 m past the blade → disarm), both at `frame-rate 90`. The
  disarm needed its own fresh game: after the hits and NPCs of step3c it missed in most runs (the NPC drew an axe, mace
  or buckler from its loadout into the free hand, the first NPC was knocked off balance, the mock hand lost its sword).
  Correction: the first `frame-rate` (Application.targetFrameRate) capped nothing, as XR platforms ignore it (Unity
  scripting reference; found by the Achilles session: deltaTime stayed 0.001–0.003 s). So the 4/4 and the 17/17 suite
  of c706503 ran uncapped; what made step3d pass was its fresh game and the longer, deeper strike. BasHarness now has
  its own frame limiter (measured 90 fps); step3d 3/3 and step3c pass with it (2026-11-20).
- Films after the rework (`harness/films/twist-unstaggered-film.txt` and `twist-disarm-film.txt`, views side, first, hand):
  before (65a542a) an unstaggered twist disarmed (`roll 981°/s`), after it does not (`NotStaggered, roll 993°/s`); a
  staggered twist disarms (`roll 1116°/s, hit 4.68 m/s`).
- First film (2026-11-20): `harness/films/twist-disarm-film.txt` (not in the suite) films section 2's strike with BasHarness
  `record-start`/`record-stop` (fab59c4) from the side and from the player's eyes, 60 fps; before (31f38bd, same steps
  minus the Twist chance option, which that build lacks) the NPC keeps its sword, after (65a542a) it drops it
  (`roll 910°/s, hit 2.10 m/s`).
- Not verified: how fast a real wrist twist is in the headset (400°/s is a guess), and whether real swings in a fight give
  contacts the game reports (CollisionHandler drops slow contacts; the harness strike was 2.2–2.5 m/s).

### Blade Hit Disarm and Twist Disarm as two paths (2026-12-04)

- **Why (headset log 2026-12-03, 21:45-22:11, the player's own):** 26 "twist" disarms, all of them ordinary strikes on a
  staggered enemy's blade; 24 came 0.6-1.4 s after a counter parry. `TwistRule` counts the fastest wrist roll in the
  0.15 s before the contact (`TwistSettings.RollWindow`), and a normal swing already rolls 410-1140°/s, above *Twist Min
  Roll Speed* (400°/s). The impact speeds of those contacts (`hit.impactVelocity.magnitude`) were 4-14 m/s. The player
  likes "parry, then hit his blade, he drops it", and also wants real twists.
- **Blade Hit Disarm** (`BladeHitRule`, `BladeHitSettings`, `src/DMCS.Core/BladeHit.cs`): a contact with impact speed >=
  *Blade Hit Min Speed* (3 m/s, slider 1-10 step 0.5) of the player's held weapon on an enemy's held weapon, enemy
  staggered (*Disarm Only When Staggered*), disarms with *Blade Hit Chance* (100 %). The wrist roll is not an input.
- **Twist Disarm** (unchanged settings, narrowed): only out of a bind. One threshold splits the two: below *Blade Hit Min
  Speed* a contact is a bind (judged every frame while the blades touch, as before), at or above it `TwistRule` answers
  `FastContact` (quiet, starts no cooldown, never kept as a bind). `BladeHitRule.IsFast` is the single comparison, so
  there is no gap and no double count (unit-tested at 2.99 / 3 / 3.01 m/s).
- **Shared guards, both paths:** Disarm Strike on, the player's weapon, an enemy weapon, dead/player, kept shields, the
  Clash of Might lock, the parry disarm grace (`Parry.InDisarmGrace`; a contact that meets it is no bind,
  `KeepsJudging`), one decision per enemy per 0.5 s (own cooldown per path; a disarm by either marks both, so one disarm
  per clash). Parry grace starts no cooldown on either path.
- **Log lines:** `blade hit disarm on HumanMale0's SwordShortCommon (hit 6.20 m/s (min 3.0), roll 900°/s)` and
  `blade on X's Y: no blade hit disarm, NotStaggered (hit ..., roll ...)`; `twist disarm on X's Y (roll 904°/s (min 400),
  touch 2.31 m/s (blade hit from 3.0))` and `blade on X's Y: no twist disarm, TooSlow (...)`. The disarm reason in the
  game's log starts with `blade hit,` or `twist,`.
- **Menu (Disarm Strike):** Blade Hit Disarm (on), Blade Hit Chance (100 %), Blade Hit Min Speed (3 m/s), then the three
  Twist rows. Tests: `BladeHitRuleTests`, `BladeHitVersusTwistTests`, `ModOptionMetadataTests`.
- **Harness (written 2026-12-04, not run):** `step3e-blade-hit-disarm` (fast strike on a staggered NPC's blade -> "blade
  hit"; Blade Hit Disarm off -> no disarm), `step3f-blade-hit-with-roll` (fast strike with 900°/s -> "blade hit", no
  "twist"), `step3g-twist-from-bind` (threshold at 10 m/s, roll 900°/s -> "twist"; fast contact with the hit path off
  never twists). `step3c`/`step3d` and the two twist films set Blade Hit Min Speed 10 so their contacts stay binds.
- Not verified: the harness's contact speeds against the thresholds it sets (2.1-4.7 m/s measured 2026-11-20, no run since);
  whether `impactVelocity` of a real swing matches the player's log (4-14 m/s); how the new split feels in the headset.

## Adrenaline (step 4a)

- Meter `AdrenalineMeter` (Core): Filling → Ready (window) → empty again when the window runs out unused. Real time
  (`Time.unscaledTime`), so slow-mo will not stretch the window. Gains while Ready are ignored.
- Gains: a player hit on an NPC (`onCreatureHit` OnEnd, any player source), an NPC hit with damage on the player,
  a block or parry (`onCreatureAttackParry`, parrying creature = player), a charge stagger and a disarm (DMCS events).
- Decay: a filling meter loses *Decay Per Second* after *Decay Delay* seconds without a gain.
- Debug log (channel `Adrenaline`): `+5 Hit (<npc>): 5/100`, `meter full: window open for 6 s`,
  `window over unused: meter emptied`, `meter drained to 0`.
- Damage taken lowers the meter by *Per Damage Taken* (*Damage Taken Lowers Adrenaline*, on); a full meter keeps its
  window. Decay is switched off by default for now.
- Harness `step4a-adrenaline-meter`: hit, disarm, full + expiry, decay, off. Not covered in game: block/parry and damage
  taken (no harness step for them yet).

### Critical / fatality (step 4b)

- The next player hit with a full meter that is melee (weapon, fist, kick; thrown and spells behind a switch) and at least
  *Critical Min Swing Speed* fast. It is judged at the hit's start, before the game's damage, and done at its end.
- Battle cry: the player's own voice module (`BrainModuleSpeak.Play("attackmelee")`, voice `HumanMale1`/`HumanFemale3`).
- Slow-motion: `TimeManager.SetSlowMotion` with the game's `Hyperfocus` or `SpellSlowTime` effect; in Hyperfocus mode the
  player gets the Hyperfocus skill's buffs scaled with 1/scale (joints, speed, drag), removed at the end. Skipped when
  another slow-motion runs; ended only if it is still ours (or forced on feature off / level unload).
- Otherwise: `RagdollPart.SafeSlice()` on the hit part, `Creature.Kill(hit)`, then `BrainModuleDeath.StopDying()` and a
  velocity change on every part along the hit.
- Chest stab (torso + penetration or Pierce): no slow-motion yet; the NPC kneels with the blade in it and dies. Within
  *Execution Window* a kick (player body hit by a foot or leg) starts the slow-motion and throws it; a slash on the neck or
  head cuts the head off (`SafeSlice`; the cut runs in the game's `SliceCoroutine`, so the head's push waits until
  `isSliced`), starts the slow-motion and throws the head. The kneeling death: that NPC's `BrainModuleDeath.stabAnimationData`/`defaultAnimationData` are
  set to a kneeling-only copy of `HumanStabDeaths` for the kill (the game picks the clip inside `Kill`), then restored.
- Harness `step4b-adrenaline-critical` (2026-11-16): light hit → `TooLight`, thrown → `Ranged`; arm hit → battle cry
  `Success (male_1_attack_11)`, Hyperfocus 0.1× for 3 s, `cut off LeftArm`, killed, thrown, time back after 3 s; chest stab
  → `kneels (Bas.Animation.Death_KneelBackward)`, then a kick (`hit-npc by=foot dead=true`) → `kicked … away` with
  slow-motion, and on a second NPC a neck slash → `beheaded`, `the head flies`; Slow Time 0.5× without player buffs.
  Look and feel: headset only.

### Kneel and execution (step 4c)

- With the window open, the NPC hit last (else the nearest NPC targeting the player) goes down on its knees, alive, when
  no hard hit lands for *Kneel After No Hit* or after *Kneel After Light Hits* light hits (below the hard-swing speed).
  The meter is spent; the execution window (*Execution Window*) replaces the adrenaline window.
- Held as the game's `BrainModuleFear.Panic` holds a cowering NPC: `brain.isIncapacitated`, behaviour tree reset and
  `updateTree = false`, stance Idle, `StopAnimation(true)`, `PlayAnimation(<pose>)` (until 2026-12-04 always
  `HumanIdleExamineKneel`: KneelingStart 2.77 s, Examine_Kneeling loop, KneelingEnd; now one of the surrender poses
  below); each frame the dynamic-animation flag is kept as `BrainModuleFear.OnUpdate` keeps it.
  A first try with a brain swap to `HumanDummy` left the NPC standing (harness screenshot).
- Any player hit on it is the execution (the critical; a stab kneels it into death with the kick/behead finish).
  Not executed: it stands up (`StopAnimation`, brain runs again) or dies with *Kneel Death Chance*.
- Harness `step4c-adrenaline-kneel` (2026-11-16): no hit → kneels, animator FullBody `KneelingStart` → `Examine_Kneeling`,
  head height 1.76 → 1.27 m (probe), side screenshot shows it crouched; executed; light hits → kneels → stands up; death
  chance 100 % → dies; a stab execution → kneeling death → kick.
- **Surrender poses (4c-b, player wish 2026-12-04: "not only the kneeling down"; built 2026-12-04, harness not run).**
  The enemy gives up in one of three poses, picked by weight (`SurrenderPoseRule.Pick`; Mod Menu *Surrender Kneel*,
  *Surrender Kneel Looking Up*, *Surrender Cower*, 0–10, default 5 each, 0 = never; all at 0, or none loaded: the classic
  kneel). Every pose is "kneeling" to the rest of DMCS (`IsKneeling`): the execution window, any-hit execution, the stab
  into the kneeling death, *Kneel Death Chance*, the Finisher's `Kneeling` refusal and the Clash win kneel work the same
  for each. The log line keeps `kneels (<reason>): execute within` and ends with `; pose <name>)`.
  - What the game ships (1.4.0, read 2026-12-04): `bas.jsondb` has 26 AnimationData; `catalog_bas.json` has 183
    animation clips. No clip or data is named surrender, yield, plead, beg or hands-up. Start/Loop/End trios that fit:
    `HumanIdleExamineKneel` (KneelingStart 2.77 s, Examine_Kneeling loop 5.00 s, KneelingEnd 2.77 s; the classic),
    the unused `Bas.Animation.Idle.KneelingLoop` (4.67 s, same Mixamo set as KneelingStart/End; DMCS builds its own
    AnimationData `DMCS.KneelLookingUp` from the classic's Start and End around it and loads the loop with
    `Catalog.LoadAssetAsync` at level load), `HumanCower` (CowerStart 1.73 s, CowerLoop 4.80 s, CowerEnd 2.03 s; the
    game's `BrainModuleFear.cowerAnimationID`). Left out: `HumanStun` (the hit reaction's dazed stagger, not a surrender),
    the `Sitting*` loops (chair height: root 0.62–0.66, they would float without a chair), `Death_Kneel*` (end lying,
    dead), the `Threat` emotes.
  - Clip data read with UnityPy from `animations_assets_all.bundle` (humanoid root height `m_StartX/m_StopX.t.y`, muscle
    start/stop values `m_ValueArrayDelta`; muscle = binding attribute − 42): standing 0.95; Examine_Kneeling 0.58 (one
    thigh forward, one back, neck bent down: kneeling, looking at the ground); KneelingLoop 0.46 (chest bent forward,
    neck and head raised: kneeling low, looking up); CowerLoop 0.83 (slight crouch, back hunched, both shoulders and
    arms raised). Derived from the numbers, not seen in the headset.
  - Seams between a trio's clips (start's last pose vs loop's first, loop's last vs end's first): Cower root Δ 0.003 /
    0.020, mean muscle Δ 0.004 / 0.034 (one capture, seamless); classic kneel root Δ 0.131 / 0.131, mean muscle Δ 0.37 /
    0.40 (the examine loop is from another set); Kneel Looking Up root Δ 0.014 / 0.014, mean muscle Δ 0.20 / 0.28. The
    animator's own transitions blend each seam; whether the classic's larger one shows is for the headset.
  - Stand-up (changed for every pose, also the classic): the brain's tree now wakes when the End clip is over
    (`SurrenderTiming.BrainWakesAt`, `StandUpQueue`), as `BrainModuleFear.OnCycle` does after `StopPanic`; before, it
    woke in the same frame as `StopAnimation`, and a running tree stops dynamic animations (BrainModuleMove), which can
    cut the stand-up short. Executed, dying, feature off or level unload: it wakes at once. A second surrender during
    the stand-up drops the pending wake. Log: `<name> stood up (<pose>): it fights again`.
  - Snap watch: from giving up until the brain wakes, the animated head bone (`Animator.GetBoneTransform(Head)`, the
    ragdoll head if the rig is not humanoid) is read each frame (`PoseSnapWatch`): faster than 3 m/s and farther than
    5 cm in one frame logs `glitch: surrender snap on …` (both limits are guesses; the kneel moves the head about
    0.2 m/s). Paused while the ragdoll is destabilized or limp. Each surrender's end logs the fastest head speed.
  - Harness `step4c-b-surrender-poses` (written, not run): each pose forced and filmed from the side at 60 fps, stands
    up, no snap; all at 0 → classic kneel; a cowering enemy executed with a stab → kneeling death → kick.
- `step2`, `step3`, `step3b` switch Adrenaline off: its critical would kill their test NPC. Every combat scenario starts with *Reset To Defaults*, so one that failed before its own reset does not leave its settings to the next (seen 2026-11-17: a `step3` timeout left Adrenaline off and failed all of `step4`). `step3` (fighting
  `HumanMedium` brain) once failed to stagger on `push=1` and passed on the rerun (known flake of the fighting brain).

### Signals and vignette (step 4d)

While the adrenaline window or an execution window is open (`AdrenalineSignalRule`), each switchable on its own:
- **Ready sound** once when the meter fills. DMCS synthesises it at runtime (`ReadySound`), modelled on what Dark
  Messiah's own `Adrenaline_Reached.wav` does, measured in its file (2026-11-17): 2.29 s stereo; a thunder roar at the
  start (dense and dark, weighted to the low mids, swelling in over ~50 ms, loudest 0.05–0.4 s, then rolling off; no
  crackle); a low rumble (20–160 Hz) carrying
  the first 1.1 s; a bright hiss swelling in the first 0.2 s with a floor to 1.1 s; and a metallic ring at ~1021 Hz with
  partials near ×2, ×3, ×3.85 and sidebands ~60 Hz off that swells to ~1 s and rings out. The mix is soft-limited (tanh)
  to Dark Messiah's loudness at the same peak. Tuned until the same band measurements matched per 100 ms (e.g. 300–2000 Hz in
  0.1–0.2 s: 99–110 vs 98–111; loudness early 0.20–0.23 vs 0.17–0.27 RMS, body 0.14–0.17 vs 0.15–0.18).
  Dark Messiah's file is never loaded or shipped.
- **Heartbeat**: the game's own loop (`Catalog.gameData.heartBeatLoopAddress` = `Bas.Audio.Misc.HeartBeatLoop`) on
  DMCS's own 2D AudioSource, faded in and out.
- **Haptics**: a lub-dub pulse (`HeartbeatPulse`, 100 bpm) in both hands via `RagdollHand.HapticTick`.
- **Hand glow**: the game's `HyperfocusHand` effect on each hand that holds something, placed as `SkillHyperFocus` does.
- **Vignette**: 25 frames of 256×256 drawn at startup (`VignetteFlipbook`): thin radial red/orange smears from the edges,
  patchy, black centre, every frame different, looped at 25 fps. Technique as Dark Messiah's own overlay (25 frames of
  256², additive, 25 fps); the look was compared with its frames (lit share 6 % vs 4 %, G/R of lit pixels 0.16 vs 0.18)
  but the frames are DMCS's own drawing. Shown on a spherical cap 0.1 m around the eyes, child of the head camera (near
  plane 0.02 m), with the game's `Universal Render Pipeline/Particles/Unlit` set to additive (harness probe 2026-11-17:
  loaded and supported; `Universal Render Pipeline/Unlit` and the legacy particle shaders are not). *Vignette Size* is the
  angle from the view centre to the frame's edge; the cap fades out over its outer 15 % (vertex alpha), as the frames'
  corners are lit and the square border would otherwise show as a hard line (seen with DMCS 1 at 30°, 2026-11-17); it
  flares on the critical (*Vignette Flare*).
- **Versions to compare** (*Ready Sound Style*, *Vignette Style*, *Heartbeat Sound*): every version DMCS built stays
  selectable, byte for byte as built (checked against the old commits): sound DMCS 1 (rumble, hiss, ring), DMCS 2 (+ a
  crackling thunder crack), DMCS 3 (+ a dark thunder roar, default); vignette DMCS 1 (flames), DMCS 2 (even radial
  streaks), DMCS 3 (patchy radial streaks, default), DMCS 4 (tuned to Dark Messiah's frames by their measured
  statistics: fans of fine radial lines that glow up and fade in place, light rising into the corners with a dim red
  corner glow; DM vs DMCS 4: mean red 6.3 / 6.2, lit pixels 4.0 % / 4.2 %, G/R 0.18 / 0.17, neighbouring frames
  correlate 0.89 / 0.95, five apart 0.59 / 0.62, mean red by radius 0.8–1.3: 4 / 7.5 / 12 / 24 / 35 / 36 vs
  6 / 7 / 9 / 21 / 36 / 41; own drawing, nothing traced). Picking a DMCS vignette sets *Streaks*, *Length* and *Hue* to how
  that version was built (only when picked; saved values win on load).
- **Dark Messiah** in any of the three reads the original files from the player's own Dark Messiah install at runtime
  (`DarkMessiahAssets`; nothing is shipped): `Adrenaline_Reached.wav`, `Player_Heartbeat01.wav` (the fast one, looped)
  and the 25 frames of `fullscreen_adrenaline2_.vtf`, out of its VPK archives (`VpkDirectory`, `WavData`, `VtfData` with
  a DXT1 decoder). The install is searched in: Blade & Sorcery's own steamapps\common, every library in Steam's
  libraryfolders.vdf (the Linux Steam under Proton through Wine's Z: drive, the Windows Steam from the registry), and
  the usual library folder names (SteamLibrary, Steam, Program Files (x86)\Steam, …) on every drive and, under
  Proton, every mount below /run/media, /media, /mnt and /home. Not found → DMCS 3 / Blade & Sorcery, logged once.
- Frames and sound are built at level load (frames in a few ms: each streak only touches its own pixel box).
- Harness `step4d-adrenaline-signals` (2026-11-17): meter full → ready sound (2.30 s), signals on, shader found, cap on the
  `Head` camera, heartbeat clip loaded and playing; screenshots at 50° and 30° show the streaks (the desktop mirror shows
  less than an eye, so at 50° only the edge shows); critical → flare, signals off; Adrenaline off mid-window → stopped.
  Not checked: how loud, how strong and how it looks in the headset; the glow (the harness player holds nothing).

### Dodge and catch bonus (step 4e)

- **Dodge** (*Adrenaline Per Dodge* 10, *Dodge Min Speed* 2 m/s): an NPC melee attack on the player
  (`EventManager.onCreatureAttacking`, raised by `BrainModuleMelee`) that reached `AttackStage.Attack` and ends with
  `End` (not `Cancel` = interrupted), with no hit on the player from that NPC (a hit whose attacker cannot be read voids
  every open attack) and no block/parry, while the player's **head** reached the min speed between Attack and End.
  Head speed instead of the stick speed, because a VR dodge is mostly a real step or lean. It is measured over 0.1 s
  (`HeadSpeedMeter`): the rig moves in physics steps, so per-frame speeds jump; the first harness run read 19.85 m/s
  from a 2.5 m/s run that way. A jump above 1 m between two frames is a teleport and starts over.
  Log: `dodged <npc>'s attack (head 5.05 m/s)` / `no dodge of <npc>'s attack: TooSlow (head 0.00 m/s)`.
- **Catch** (*Adrenaline Per Catch* 10, *Catch Max Air Time* 3 s): a weapon a DMCS disarm released from an NPC's hand
  (`DisarmStrike.KnockedAway`), grabbed by the player's hand (`EventManager.OnItemGrab`) before it touched the ground and
  within the air time. Ground = a contact with a collider that belongs to no `ColliderGroup` (level geometry, static
  props), read by an own `OnCollisionEnter` component on the weapon (the game's `CollisionHandler` drops slow contacts).
  An NPC grabbing it first ends the chance; telekinesis does not count. Log: `caught <item> in the air`,
  `<item> touched the ground: no catch bonus`.
- Pure logic in Core (`DodgeTracker`, `HeadSpeedMeter`, `CatchTracker`), unit-tested over every flow.
- Harness `step4e-adrenaline-dodge-catch` (new BasHarness verbs `npc-attack <stage>` and `player-grab-dropped`): catch at
  once → bonus; after landing → none; attack missed while running → dodge; standing → TooSlow; cancelled → none;
  Adrenaline off → nothing. Not covered in game: a hit or a parry during the attack (unit tests only), a real NPC swing,
  and the speed a real dodge reaches in the headset (the 2 m/s default is a guess).

### API for other mods

`DMCS.Adrenaline.AddExternal(float amount, string source)` (public static, in `DMCS.dll`; found by name through
reflection, so other mods need no hard dependency; keep it stable): adds `amount` to the meter like any DMCS source and
opens the window when the meter fills (ready sound, signals, kneel timer). Returns false when Adrenaline is off, the
amount is not positive, or the window is already open. The debug log shows `+<amount> External:<source> ()`. Used by
the Achilles Tendon mod (`AchillesHeelCut`, `AchillesCrippledKill`). Unit-tested rule and meter flows; the call itself
is not exercised by the harness.

## Clash of Might, step 5a: telegraph

Design and probe results: `CLAUDE.md`, section 1.
- **Big swing:** at `AttackStage.WindUp` (raised by `BrainModuleMelee.AttackWindow`) the running attack is
  `BrainModuleMelee.attack`; its wind-up = `AttackMotion.GetRealStartTime(GetBrainSpeedMultiplier(side))`. Big when it is no
  thrust and the wind-up is at least *Clash Min Wind Up* (0.4 s). Logs: `<npc> winds up <attack> (0.49 s) with <item>: flash`,
  `<npc> swings <attack> (wind-up 0.26 s): not a big swing`, `… no weapon in the Right hand`, `… with <item>: no slashing blade (<damager>/<type>, …)`, `… not a sword`.
- **Sword:** catalog category `Swords`/`Greatswords` or an id starting with `Sword` (the faction swords); with *Only Swords* off any
  weapon with a damager whose `damageModifierData.damageType` is `Slash`.
- **Flash point:** the slash damagers' colliders (`colliderOnly` or the collider group), their bounds' corners projected on handle →
  tip (`GetFurthestDamagerCollider`); the middle of that extent, stored local to the weapon so it follows the blade.
- **Flash:** an own 128² star (`Glint`, white, alpha = shape: bright core, soft halo, four long rays along the axes, four shorter
  fainter diagonal rays), warm white, additive URP `Particles/Unlit` (as the vignette), a quad of 0.3 m facing the head camera.
  Over time: burst from 0.5× to 1.5× size and full brightness in 0.08 s, settling within 0.25 s to 1× and 80 %, turning 40°/s so the
  rays glitter, until the attack ends. The first version (64², thin rays, 0.14 m, 60 % glow) was hard to see from the player's
  eye (picture probe 2026-11-17, user: too small and pale).
- **Flash at the swing top (user 2026-11-17, *Clash Flash At Swing Top*, default on):** the flash (and its sound) waits for the
  top of the wind-up (`SwingTop`: the blade tip's height above the NPC's feet has fallen 2 cm below its highest point, not before
  40 % of the wind-up, at the latest when the strike starts). Probe (11 big swings): the tip is highest at 79–100 % of the wind-up
  (0.03–0.08 s before the strike); a lunge starts high and dips first, so it flashes at 40 %. In `step5a` the flashes came at
  0.20–0.44 s of 0.44–0.50 s. This shortens the warning: off brings back the flash at the wind-up start. Log: `<npc>'s blade
  flashes at the swing top (0.26 of 0.44 s), sound DMCS 1 (3.60 s)`.
- **Two blades on the first pictures:** a test setup artefact. The container `CivilianMeleeSword` puts a sword on the NPC's back,
  and an extra `npc-grab` gave it a second one; it drew the back sword into its other hand. The clash scenarios no longer grab.
- **Flash sound (2026-11-17, user: "one should sound 99 % like Sekiro's"):** *Clash Flash Sound* (Off, DMCS 1, synthesised by
  `FlashSound`, built in the background at level load, 2D on DMCS's own AudioSource) and *Clash Flash Game Sound* (Off, Metal Hit =
  `HitMaterialMetal` with sparks, Focus Ready = `FocusReady`, Gravity Pulse = `ImpactPulse`, spawned at the flash point); both play
  together, so every combination works. DMCS 1 is modelled on Sekiro's perilous-attack cue, measured in a recording (YouTube
  `5YzN2bPgjB0`, 3.67 s, whose uploader says it was "pitched and slowed to try and match its in-game appearance"; Sekiro's own sound
  banks are encrypted, their first bytes `80 C6 90 86` instead of `FSB4`/`FSB5`, and were not read). The reference: a sub boom
  (~31 Hz plus 60–115 Hz) that carries the sound, loud to ~0.9 s, a fifth at 2 s, gone at 3.4 s; a broadband strike in the first
  50 ms; a ring at ~1863 Hz (beating with 1670/1790 Hz) with 3670 Hz and short 5460/7345 Hz partials. DMCS 1 against it (scratchpad
  scripts, per 0.25 s, seven bands): band levels 2.35 dB off on average (max 6.9), loudness curve 1.48 dB, the 1863 Hz ring within
  ~2 dB to 2 s. "99 %" cannot be measured; the user listened and called DMCS 1 usable (2026-11-17). Three first other
  versions (blade ring, gong, ping) were dropped on the user's word; three new ones come at the end of step 5. Nothing of Sekiro's is shipped.
- **Slow-motion:** from `AttackStage.Attack` on, for 0.1 s each physics step (`ScriptFixedUpdate`): NPC within *Enemy Reach*,
  the player's held blade (handle → tip of either hand) within *Block Reach* of the flash point, and the angle between the
  player's blade and the swing plane's normal (blade axis × velocity at the flash point, `GetItemPointVelocity`) within
  *Block Angle Tolerance*. Go → `TimeManager.SetSlowMotion(scale)` with the `SpellSlowTime` effect, until the attack's End/Cancel
  (cap 2.5 s real); skipped when another slow-motion runs, ended only if it is still ours: while the game still eases the scale
  down (`TimeManager.slowMotionState == Starting`) it counts as ours (`ClashRules.StillOurSlowMotion`). Without that, a swing that
  ended 0.14 s after the start (scale still 0.68) left the slow-motion running for good (picture probe 2026-11-17). Log: `block ready against <npc>'s swing
  (enemy 1.40 m, blade 0.30 m, angle 12°): slow-motion 0.30x` or `no slow-motion for <npc>'s swing: BladeTooFar`.
- Pure logic in Core (`ClashRules`, `ClashGeometry`, `ClashTelegraph`, `Glint`), unit-tested over every flow.
- Harness `step5a-clash-telegraph` (new BasHarness options `spawn-npc … container=<id>` and `player-invincible`): a real
  `HumanMedium` NPC with only a sword (container `CivilianMeleeSword`; it drew its second sword too) fights the standing,
  invincible player for 60 s: big swings flash (e.g. `MidLeftSwing` 0.51 s, `ChainHighRightSwing` 0.60 s), every one refused with
  `BladeTooFar` (the harness player holds nothing); *Min Wind Up* 0.8 → nothing flashes; feature off → no clash lines.
  Found on the way: the default loadout is random (a mace in the left hand); the player dies after about a minute without
  invincibility; the NPC's swings into the standing player counted as player body hits and Body Hit Disarm disarmed it (see
  "Open findings").
- Picture probe 2026-11-17 (temporary code, not committed): with the player holding a sword and loosened values (block reach
  1.5 m, 80°, 4 m) the slow-motion started in game (`Time.timeScale` 0.30) and ended with the swing. The flash is hard to see
  from the player's eye (0.14 m, 60 % glow on bright sand): size, colour and brightness need sliders and the headset.
- Not covered in game: a block with the default values (the harness cannot move the player's arm), whether 0.1 s at the strike
  start leaves enough time.

## Clash of Might, step 5b: the lock

- **Block:** the game's own block event (`EventManager.onCreatureAttackParry`, raised by `BrainModuleMelee` when an NPC's attack
  hits a held weapon at more than ~1.4 m/s) with the NPC as the parried side and the player as the parrying side. The NPC must be
  flashing and the parried item must be the flashing weapon (else: `you blocked <npc>'s other weapon`). `ClashRules.JudgeBlock`:
  contact (`CollisionInstance.contactPoint`) within *Clash Point Tolerance* (0.25 m) of the flash point, and the player's blade
  within *Block Angle Tolerance* of the swing plane's normal (read now, else the one stored at the strike start; unknown = the
  contact decides). Else `you blocked <npc>'s swing: OffPoint|WrongAngle (contact 0.48 m from the flash, angle 87°), an ordinary parry`.
- **Lock:** our slow-motion ends; `creature.animator.speed = 0` (harness probe: the NPC holds its swing pose); the player's weapon
  `physicBody.mass ×` *Clash Weapon Weight* (20); the flash stays at the crossing. Every 0.1 s a diagnostic for the push measure of
  5c: `lock t=0.51 s: hand ahead 0.04 m (towards the enemy 0.00 m), blades 0.24 m apart` (`PlayerHand.grip`, the controller's target,
  minus `RagdollHand.grip`; towards the enemy = projected on the horizontal direction to it). Until the rounds decide it (step 5c; first: after *Clash Max Duration*, 4 s, removed in 5c) or
  when a fighter or weapon is gone, feature off or level unload: animator speed and mass back, flash off. Outcomes: step 5c.
- Pure logic in Core (`ClashRules.JudgeBlock`, `ClashLock`), unit-tested.
- Harness `step5b-clash-lock` (new BasHarness verbs `player-grab`, `player-parry [offset=]` and `await-log`): the game's block event
  raised at the flashing weapon's middle locks (contact 0.02 m, angle 56°), diagnostics, released after 2 s; with a 10° angle
  tolerance it is `WrongAngle`; 0.5 m along the blade `OffPoint`; no flash or feature off → nothing. The player's sword in the mock
  hand also met real swings: the game raised its block event by itself and one locked for real (contact 0.06 m, angle 70.9°,
  tolerance 80°). In the harness the diagnostic shows the heavy sword sagging (hand ahead 0.04–0.07 m, towards the enemy 0.00 m),
  since the mock controller does not move. A real push: headset.
- Picture probe 2026-11-17 (temporary code): five real-fight locks through `player-parry` (angles 5–54°; one refused at 81.9°,
  one `OffPoint` at 0.30 m). Moving the player's hand target slowly towards the enemy during a lock made the diagnostic react
  (`hand ahead 0.11 m (towards the enemy 0.09 m)`), and after 0.46 s the player let go of the 20× heavy sword, which ended the
  lock. Cause, read in the game code: `PlayerHand` drops a held item that is colliding when its grip is further from the
  shoulder centre than `morphology.GetArmCenterToFingerTipLenght()` (`StuckBehaviour.Drop`, the default); it happened with
  1× weight too, whenever the probe led the hand out of reach. For 5c: overstretching while pushing loses the weapon through
  the game itself. Crossed-blade pictures were taken by stepping the player 0.65–1.96 m closer first (blade middle then
  1–3 cm from the flash point).

## Clash of Might, step 5c: modes, rounds, outcomes (2026-11-18)

Decided with the user 2026-11-18 (spec, CLAUDE.md section 1).
- **Mode** `Clash of Might Mode` (string dropdown Off / Simple / On, default **Simple**) replaces the group's `Enabled`
  toggle; `FeatureToggle` stays on for Simple and On. The only group without an `Enabled` toggle (metadata test).
- **Simple:** a block that passes `JudgeBlock` (point and angle as for the lock) knocks the sword away:
  `DisarmStrike.DisarmAlong` (new; release, `EventManager.InvokeDisarm` with the parry's `CollisionInstance`, fling
  away from the player at *Fling Force*, the no-regrab lock and stand-still of every disarm path; runs while Disarm Strike
  itself is off too). Adrenaline: `+10 BlockParry` (the game's block event, as before), `+15 Disarm` (Disarm Strike's
  event) and the new `+25 ClashWin`, so one simple block is worth 50 by default (measured in the harness).
- **On:** the lock of 5b, then `ClashRounds` (pure, Core). Each push phase (*Clash Push Phase*, 2 s) the enemy's push is a
  half sine with peak *Clash Enemy Push* (0.06 m) × `ClashStrength.Factor` (difficulty/50 × npc height/player height ×
  (1 − female reduction), each scaling switchable). The player's push = lead of the controller towards the enemy minus
  *Clash Push Dead Zone* (0.03 m); the round is held when its integral reaches the enemy's (exact half-sine integral).
  Then the return phase: `|PlayerHand.grip − RagdollHand.grip|` ≤ *Clash Return Tolerance* (0.08 m) within *Clash Return
  Window* (1 s) starts the next round; else lost. Rounds per lock: random between min and max (3–5), minus *Fewer Rounds*
  (1) against a smaller or female enemy, at least 1. No progress bar (user): every round counts on its own; the last held
  round wins.
- **Win:** `DisarmAlong` (*Clash Win Disarms*), then kneel with *Clash Win Kneel Chance* (25 %, `AdrenalineCritical.KneelAlive`,
  `KneelReason.ClashWin`) or `Creature.ForceStagger(away, StaggerMedium)`; `+25 ClashWin`.
- **Lose:** `ClashLoseOutcomes` (Disarm + Hit default): the player's hand lets go (`RagdollHand.TryRelease`) and the weapon
  flies off away from the enemy; `Creature.Damage(LoseDamage, Blunt)` on the player (read: `Damage(float, DamageType)` builds
  a `CollisionInstance` and raises `onCreatureHit`, so DMCS counts it as damage taken too). Letting go of the weapon during the
  lock = lost, hit only. The enemy's animator runs on: its swing finishes.
- **Feedback:** `HapticTick` in the weapon hand every 0.05 s following the enemy's wave (× *Clash Haptics Strength*), a full
  tick when a round is held; sparks + clang `HitMaterialMetal` at the lock and each held round. The metal rubbing loop for the
  whole lock (`RubbingMetalSound`) was removed by the user 2026-11-21 (see "Metal rubbing loop" below). *Clash Dark Messiah Sounds*:
  DM's `Sword_Versus_Sword` (three takes, volume 0.5–0.7, pitch 95–105 %) at the lock and each held round, `Sword_Disarm` (0.6) at
  a disarm, read through `DarkMessiahAssets` from the player's install (16-bit PCM 22050 Hz mono, read 2026-11-18), on its own
  AudioSource (a source's pitch bends everything it plays).
- **Female strength:** default 50 % weaker as asked; literature: women 40–60 % of men's upper-body strength (Roberts et al. 2016,
  doi 10.1139/apnm-2015-0540, after Wilmore 2008), men ~90 % more (Lassek & Gaulin 2009, cited in Morris et al. 2020, J Exp Biol 223).
- *Clash Block Angle Tolerance* now goes to 90° (= any angle), so the harness can lock whatever angle the mock-held sword has.
- **Harness** `step5c-clash-fight` (new BasHarness verbs `player-push <m> <s> [back=]` and `player-release [hand=]`): Simple
  disarms (`+10 BlockParry`, `+15 Disarm`, `+25 ClashWin`); On without push loses round 1 (you 0.000 vs the enemy 0.076 m·s) and
  costs real health (100 → 80, invincibility off for that section); On with pushes and returns at difficulty 0 wins after 2
  rounds (sword flies, NPC staggers); letting go during the lock loses with the hit only. PASS three times in a row; the full suite
  ran 14/15 before that change (step5c failed in its then section 4, see below).
- **Not coming back** is unit-tested only. In the harness a controller moved 0.8 m out and left there gave three different
  results in four runs (the game's arm's-length drop, the return window running out with the hand stuck 0.10 m off, once a
  win). **Resolved 2026-11-18 (probe):** the hand follows even a 0.8 m jump within ~0.7 s (DMCS: `hand ahead 0.69 → 0.05 m`),
  so which of the three comes depends on whether the sword gets stuck on something. The 0.65 m "lead" BasHarness reported was
  its own misreading: same `RagdollHand` object (checked by reference), but read in its coroutine `RagdollHand.grip` sat up to
  0.6 m away from the held sword, while DMCS read it 3 cm from the sword in the same frames. Why the bone has another pose at
  that point of the frame was not looked into. BasHarness `player-push` now measures against the held handle (a physics body)
  and agrees with DMCS (`mean 0.002 m` after the catch-up). DMCS's own push measure was right all along.
- **Measured, important for the headset:** in the harness the player's sword never touches the frozen enemy blade (the block is
  a raised event), and then nothing holds the 20× heavy weapon back: the hand catches up with a moved controller within
  ~0.3–0.4 s (`hand ahead 0.13 → 0.05 m`). The push measure only works if the frozen enemy blade really resists a press.
  Not measured. If it does not, the fallback is to make the enemy's weapon kinematic during the lock (cheap, not built).

### Open findings

- 2026-11-17, harness `step5a`: a fighting NPC swinging into the standing (invincible) player was disarmed by DMCS Body Hit
  Drop (`body hit RightArm, 25 %`). Diagnosed with a temporary log on every hit DMCS reads as a player body hit: the game
  reports the NPC's arm/hand running into the player's motionless left hand as a hit *by* the player's `LeftHand` part
  (5 contacts in 60 s, impact 2–4.8 m/s, the player's hand part moving 1.8–5.5 m/s only because it was knocked). The NPC was
  staggered by the game's own recoil (`LightAndMedium`), so the next contact rolled the 25 % body-hit chance. Cause: `HitInfo.SourceOf`
  takes any contact of a player body part as a player strike; the part's physics speed cannot tell a punch from being hit.
  **Fixed 2026-11-17:** `PlayerStrikeRule` + `HandSpeeds`: a hand or arm contact counts only when that hand's controller
  (the `PlayerHand` pose, local to the rig, measured over 0.05 s) reached *Punch Min Speed* (General, 1.5 m/s, a guess)
  within 0.2 s before; feet and legs count as kicks; torso and head never. Log: `[Hits] contact by your RightHand not counted as a
  strike (hand 0.00 m/s)`. BasHarness `hit-npc by=hand` now swings the right controller pose at `swing=` m/s (default 3) for 0.12 s
  before the hit. Harness: all scenarios with hand hits PASS; `step3b` checks `swing=0` (no strike) and threshold 0 (counts);
  `step5a` now runs with Disarm Strike on and expects no disarm from the NPC's own swings.

## Parry, step 6: Counter Parry and Power Parry (2026-11-20)

Spec section 6. Own Mod Menu group `Parry` (category order 5), feature class `Features/Parry.cs`, rule `ParryRule` (Core).
- **Event:** the game's `EventManager.onCreatureAttackParry` (raised by `BrainModuleMelee.OnWeaponCollision` when an NPC
  attack hits a held weapon with impact² > 2; read 1.3.2). Only NPC (parried) vs player (parrying, item held by a player
  hand).
- **Measure:** `HandSpeeds.Peak(side of the parrying item's main hand, Parry Speed Window 0.2 s)`, the real controller's
  rig-local speed. Below *Counter Guard Speed* (1 m/s): `TooSlow`, the game's own parry. From it: counter. From *Power
  Parry Min Speed* (5 m/s; 3 until the headset run of 2026-11-30, the user: "power parry da muss der default auf 5!"): power parry. Not the weapon's speed: at the event the collision has
  already slowed the blade, and `impactVelocity` contains the NPC's swing.
- **Rule order** (`ParryRule.Decide`, unit-tested): Disabled (group off, or both parts off) → NotPlayerParry → TakenByClash
  → power (KeepsShield, NoWeapon, chance) → Counter / TooSlow. A power parry also staggers while Counter Parry is on; one
  that cannot disarm (shield kept, weapon gone, chance failed) still counters.
- **Counter stagger:** DMCS's own window (*Counter Stagger Duration* 1.5 s, `StaggerWindows`; `HitInfo.IsStaggered` counts
  it, so the hand hit and Twist Disarm work) plus `Creature.ForceStagger(away from the player, StaggerMedium)` in the next
  `ScriptUpdate`. Why the next frame: right after raising the event, `BrainModuleMelee` pushes the NPC itself
  (`TryPush(PushType.Parry)`: `BrainModuleHitReaction.StaggerCoroutine` with the Parry recoil or, by chance, a Riposte that
  attacks back at once). That push never sets `brain.currentStagger` (no `SetStagger` on the Parry path), so before step
  6 a parry never opened Disarm Strike. A stagger set before the push would be overridden by a riposte.
- **Power parry:** `DisarmStrike.DisarmAlong(npc, its hand, away from the player and up)`, at once in the event (fling,
  no-regrab lock, stand still, Disarm +15 adrenaline, catch bonus).
- **Clash of Might:** `Parry.Start` runs after `ClashOfMight.Start`, so the clash's handler sees the event first. The clash
  returns early on a parry at or above the power speed (`a power parry, not a clash`); a parry the clash took (lock with
  that NPC, or its Simple disarm) is `TakenByClash`.
- **Log:** `parry of HumanMale0's SwordShortCommon: an ordinary parry, TooSlow (hand 0.00 m/s (counter from 1.00, power
  from 3.00))`, `counter parry on HumanMale0: staggered for 1.50 s (…)`, `power parry on HumanMale0's SwordShortCommon:
  knocked away (…)`.
- **Harness** `step6-parry`: BasHarness `player-parry swing=<m/s>` sweeps the right controller sideways for 0.12 s before
  the event. It raises only the event, so the game's own parry push does not happen there.
- **Not verified:** real guard and hard-parry speeds in the headset; whether a player who waggles the sword gets counters
  all the time; how the counter's stagger meets the game's own parry push and riposte in a real fight.

## Step 7: skill tree gate and flash sounds DMCS 2–4 (2026-11-20)

**Skill tree gate** (spec "Skill tree gate"). Every feature has a skill in the game's Body tree, shipped as catalog JSON
(`src/DMCS/Skills/Skill_<id>.json`, `$type` `ThunderRoad.Skill.CustomSkillData`, copied next to DMCS.dll by the build,
`tools/deploy.sh` and so the harness). Mod Menu group `Skill Tree` (category order 6): *<Feature> Needs Skill*, default off.
- **Read in the game code 1.3.2:** the catalog reads every `*.json` of a mod folder and its subfolders except
  `manifest.json` and `catalog_*` (`Catalog.ReadCatalogJsonFiles`, `FileManager.GetFullFilePaths` with
  `SearchOption.AllDirectories`). `CustomSkillData` is a sealed `SkillData` without behaviour. `SkillData.OnCatalogRefresh`
  adds the tier's core skill to `requiredSkills`, `Cost` prices by tier like the game's own skills. Plain names (no
  `{…}`) are shown as written (`LocalizationManager.TryGetLocalization`). An empty `videoAddress` loads nothing
  (`Catalog.LoadAssetAsync` returns null at once); an empty `orbIconAddress` would become `Icons[<id>]`, so the files
  name a game icon. Buying: `SkillTreeOrb` → `container.AddDataContent`; refund: `container.RemoveContent`; the game's
  `Mana.OnContainerContentAdd/Remove` (OnEnd) → `Creature.ForceLoadSkill/ForceUnloadSkill` →
  `SkillData.OnSkillLoadedEvent/OnSkillUnloadedEvent`.
- **Code:** `DmcsSkills` (Core: ids, tiers, icons, texts; a test keeps the JSON files the same), `FeatureToggle`
  (`Enabled` = `MenuEnabled` and (no gate or `HasSkill`); `Changed` fires on every change of `Enabled`, so a feature
  switched off by a refund stops as from the menu; the menu's getters read `MenuEnabled`), `SkillGate` (DMCS: the five
  options; the game's skill events for the player; `Creature.HasSkill` at possession, at level load and when a gate is
  switched on). Level load logs `Skill tree: DMCS_ClashOfMight in Body tier 2 (cost …), …` or `NOT in the game's catalog`.
- **Harness** `step7-skill-tree`: BasHarness `player-skill <id> <true|false>` adds or removes the skill through the
  player's container (`Creature.TryAddSkill/TryRemoveSkill`), the path buying and refunding take.
- **Not verified:** the five orbs in the tree (layout next to the game's four per tier, icons, the popup without a video),
  buying with crystals, Sandbox's skill list.

**Flash sounds DMCS 2–4** (spec section 1): new `FlashSoundSpec` versions on the existing synth; the dropped first
versions were a blade "shing", a gong and a ping (`fa187a2`), so the new ones stay close to DMCS 1, which the user liked:
DMCS 2 = DMCS 1 short (1.6 s, boom loud to ~0.3 s), DMCS 3 = darker and longer (24 Hz boom holding ~1.2 s, ring at
932 Hz, 4.5 s), DMCS 4 = bright (ring at 2794 Hz louder than the boom, sharp 4.5 kHz strike, 3 s). Unit tests check each
one's character (Goertzel tones, RMS per stretch, silence at the end); `step5a` plays each in game.

## Metal rubbing loop fixed, lock grind removed (2026-11-21)

**Report (user, headset 2026-11-20):** a blade scraping sound started with each clash, stayed in the level until the next
level and stacked with every further one. User: remove it.

**Cause (read in the game files 1.3.2):** `Effect_HitMaterialMetal.json` has three parts: the metal clang (step `Start`),
sparks (`Start`) and the metal rubbing `Bas.AudioGroup.Collision.Rubbing.Metal` (step `Loop`, volume by speed; a spawn's
default speed is 1 = full volume). The game's collision handling ends that loop when a contact ends. DMCS spawned the effect
and called only `Play()`: `EffectAudio.Play` despawns `Start`/`End` parts after their clip, but a `Loop` part sets
`audioSource.loop = true` and runs until `End()`/`Despawn()`, which never came. It is parented to `Level.current`, so it
died only with the level. Every spawn added one more: the flash with *Clash Flash Game Sound* = Metal Hit, the lock start,
each held round, the Simple disarm and Disarm Strike's loosened-grip spark. Counted in the user's Player.log 2026-11-20 per
level load: 2, 5, 13, 23, 2, 4 loops left running. `FocusReady` and `ImpactPulse` have only `Start` parts.

**Fix:** `OneShotEffect.Play` (DMCS) spawns the effect, despawns every part that is not `Start`, then plays it; used by
Clash of Might's sparks, its flash game sound and Disarm Strike's grip spark. Clang and sparks stay. The lock's own grinding
loop (`RubbingMetalSound`, the same rubbing sound, correctly ended at the lock's end) was removed as asked.

**Not verified in game:** the harness runs only on Linux (Proton) and this was built on Windows; no BasHarness command
counts playing audio sources yet. Check in the headset: flash with Metal Hit, a lock, a loosened-grip spark, then silence.

## Clash Hold Blade (2026-11-21)

**Report (user, headset 2026-11-20):** the lock started, but the swing carried the player's blade past the lock point, so
it had to be brought back. Expected: the blade stays there.

**Measured** (Player.log 2026-11-20, the lock diagnostic "blades … m apart" = flash point to the player's blade, every
0.1 s, first second of each lock):

| Lock | At the start | Furthest off | When | Back under 0.1 m |
|---|---|---|---|---|
| 21:03:53 | 0.04 m | 0.27 m | 0.11 s | 0.22 s |
| 21:05:27 | 0.16 m | 0.59 m | 0.90 s | 1.57 s |
| 21:07:28 | 0.05 m | 0.49 m | 0.22 s | 1.22 s |
| 21:09:12 | 0.04 m | 0.76 m | 0.22 s | 1.34 s |
| 21:10:40 | 0.06 m | 0.76 m | 0.23 s | 1.45 s |
| 21:11:10 | 0.04 m | 1.14 m | 0.23 s | 2.23 s |
| 21:12:14 | 0.19 m | 1.00 m | 0.23 s | 1.68 s |

0.1 s into the first four locks the controller led the hand by 0.26–0.39 m (the other three not read): the real hand swung on.

**Cause:** nothing held the blade at the lock point. The lock only multiplied the weapon's mass (×20), which slows a
weapon at rest but does not stop a moving one: Unity keeps the velocity when the mass changes, so the swinging blade
carried 20 times the momentum against the same hand pull (derived, not measured apart from the above).

**Fix:** *Clash Hold Blade* (default on) and *Clash Hold Slack* (0–0.1 m, default 0.02 m, a guess). At the lock start
DMCS sets the weapon's velocity and spin to zero, then adds a `ConfigurableJoint` to its rigidbody: anchor = the contact
point of the block event on the player's blade, connected anchor = the same point on the enemy's blade in world space
(no connected body, so the enemy is not pulled), linear motion `Limited` to the slack (`Locked` at 0), rotation free. The
connected anchor follows the enemy's blade every frame (the frozen blade still settles, harness probe 2026-11-17: 4–28 cm
in 0.25 s). The joint goes at the lock's end (`EndLock`, also on reset, feature off and level unload). The push measure
(controller ahead of the hand towards the enemy) is unchanged; with the blade held, the hand stays back and the lead lasts.

**Tests:** settings and menu order unit-tested (`ClashLockSettingsTests`, `ModOptionMetadataTests`); `step5c` expects the
new log detail "held at the lock point (slack 0.02 m)". **Not run in game** (built on Windows, the harness needs Linux).
Risks for the headset: how the held blade feels against the player's hand pull, whether the following anchor and the
blade contact push each other (slow drift), and whether the slack is right.

## Clash Max Block Speed (2026-11-21)

**User:** blocking the star with too much swing should trigger nothing: the swing goes on, the blade bounces off the enemy's
sword. With less swing the duel triggers.

**Rule** (`ClashRules.JudgeBlock`, Core, unit-tested): point, then angle, then speed. Hand at or above *Clash Max Block
Speed* → `TooFast`, an ordinary parry; below → clash. The hand speed is the one the Parry group reads
(`HandSpeeds.Peak(side, Parry Speed Window)`, the real controller, fastest in 0.2 s before the event), so both groups see
the same number. It applies to Simple and On. The flash stays, as after `OffPoint`: a slower touch later in the same swing
can still lock (within 0.2 s the fast value is still in the window). The Parry group still handles the parry as any other
(counter stagger from 1 m/s, power parry from 3 m/s); the existing "power parry, not a clash" check stays.

**Default 1.5 m/s, a guess.** Player.log 2026-11-20: the seven locks came at 1.02, 1.77, 2.19, 1.87, 1.34, 1.32, 2.61 m/s,
held guards (TooSlow parries) at 0.02–0.99 m/s. 1.5 lets the three slower locks through.

**Does not replace Clash Hold Blade:** in the same log the hand speed at the block did not predict how far the blade flew
off. The three locks under 1.5 m/s overshot 0.59, 0.76 and 1.14 m (1.14 m is the worst of all seven); 1.77 m/s overshot
0.27 m. The real hand swings on after the block whatever its speed at the contact, so the hold stays on.

**Harness:** `step5c` section 5 (`player-parry swing=2` → `TooFast`, no lock); not run (built on Windows).

## Clash: two hands, the only condition (2026-11-24)

**User:** "ändern wir clash dass die einzige condition ist dass man beidhändig blockt".

**Why (Player.log 2026-11-23, Windows headset run, Debug Logging on):** the user's saved options still held the old
values (angle tolerance 45°, max block speed 1.5 m/s; new slider defaults never reach saved options). Of 56 blocks of a
flashing blade, 29 were refused for the angle (`WrongAngle`, 45–89°) and 21 for the hand speed (`TooFast`, 1.5–7 m/s);
6 locked (2 won sideways, 3 lost, 1 broken). The slow-motion was refused 50 of 57 times for the blade distance
(`BladeTooFar`), 7 ran.

**Rule** (`ClashRules.JudgeBlock(twoHanded)`, Core, unit-tested): a block of the flashing blade with the weapon in both
hands is the clash (Simple: the disarm, On: the lock); one hand is an ordinary parry (`OneHanded`, the Parry group then
decides its counter or power parry). Both hands = the game's own `Item.IsTwoHanded` (true when any handler's other hand
holds a handle of the same item; read in the game code 1.3.2, `Item.cs`). Removed: *Clash Block Reach*, *Clash Block
Angle Tolerance*, *Clash Max Block Speed*, the swing-plane geometry and the "power parry, not a clash" precedence
(`Parry.TakesOverFromClash`): a hard two-handed block at the star is a clash. The log still names contact distance and
hand speed for the headset.

**Slow-motion** (`ClashRules.JudgeSlowMo(npcDistance, npcReach, twoHanded)`): the enemy within *Clash Enemy Reach* and the
player holding any weapon with both hands at the strike's start. Not asked for in these words; derived from "the only
condition", since the old blade-distance check refused almost every swing.

**During a lock:** letting go with one hand keeps the lock; the push is then read from the hand still holding the weapon.
Letting go with both is a lost clash, as before.

**Push measure with two hands (found in the first harness run, 2026-11-24):** the push was read from one hand only
(its controller minus the hand). With two hands on one grip each hand is pulled towards its own controller, so a grip
narrower or wider than the controllers leaves that hand behind its controller: 0.25 m with no push at all in the harness,
every round held, the no-push scenarios never lost (step5b, step5c, step6 failed). Fix: the mean lead of every player hand
on the weapon (`ClashGeometry.HandLead`, unit-tested): the opposite pulls cancel, a push of both hands stays. After it:
0.00–0.02 m with no push, round 1 lost as designed. A harness push moves only the right controller, so it counts half.

**Consequence:** a weapon whose handle has no length cannot be held in two hands (the game releases the first hand,
`Handle.OnGrab`: `axisLength == 0` and not `forceAllowTwoHanded`), so it cannot clash. Which of the game's weapons that
applies to was not checked one by one.

**Harness:** BasHarness `player-grab <item> hand=both` (3ce3993). `step5a` (slow-motion with a sword in both hands,
refusal `OneHanded` without), `step5b` (one hand → `OneHanded`), `step5c` (a 5 m/s two-handed block still locks), `step6-parry`
(two hands at the star: clash even at 5 m/s; one hand at 5 m/s: power parry) changed to `SwordLongCommon` in both hands.
All four pass (2026-11-24). A real two-handed block, push and feel: headset.

## Clash: two hands and blade on blade (2026-11-24)

User after the feature films: "nur beidhändig blocken ist wohl nicht genug. es muss wohl beidhändig sein und beide
klingen treffen sich". Rule `ClashRules.JudgeBlock(twoHanded, bladesMeet)`: one hand → `OneHanded`; both hands but the
blades did not meet → `NotBladeOnBlade`; both → clash (Simple and On). Unit-tested over all four combinations.

**Blade on blade, read from the game's collision:** the block event's `CollisionInstance` names the touching collider of
each weapon (`sourceCollider`/`targetCollider`, set by `CollisionInstance.NewHit`). Each must be one of its weapon's
blade colliders: the colliders of its slash damagers (`BladeColliders`, the same set the flash already used for the
blade's middle). Without a collider, the touching `ColliderGroup` counts when all its colliders are blade. The log names
the parts, e.g. "your Guard (not blade) on its Blade (blade)". The slow-motion is unchanged (it runs before any contact).

**Harness:** BasHarness `player-parry on=blade|handle` names the touching colliders as the game would (the NPC's blade;
the player's blade or a collider outside it). `step5b` section 1c: two hands on the handle → `NotBladeOnBlade`; section 1
checks "(blade) on its". In the clash film (real NPC swings into the held sword) 5 real two-handed blocks landed on the
player's Guard, Handle or Pommel and were refused; 5 blade-on-blade blocks locked. `step5b`, `step5c`, `step6-parry`,
`clash-film` pass (2026-11-24; step5b failed once in section 1, see below, and passed on the rerun).

**step5b section 1 flake (pre-existing, the push finding below):** a lock with no push won all rounds: the hand sat
0.20 m forward of the still controller from the lock's start (the hold and the NPC's blow had moved the sword), and the
push measure counted that offset as pushing. Not changed: whether the measure should count only what the controller
moves after the lock starts is a design question for the user and the headset.

**step5c:** sections 2-4 now wait for their own NPC's flash: section 1's enemy re-arms and fights on, its flash came
first and `player-parry` blocked the newest NPC, which had none (run 13:43).

## Clash push = controller travel since the lock (2026-11-24)

User choice ("Controller-Weg") after the evidence below. The push was: how far the real controller (`PlayerHand.grip`)
is ahead of the in-game hand (`RagdollHand.grip`). At the lock that offset is always about 0 (0.00-0.05 m), and within
the first 0.1-0.8 s it grows to 0.1-0.5 m in any direction while the 20x weight, the hold joint and the frozen enemy
blade (it settles 4-28 cm) pull the hand: harness locks (13:19 film: forward -0.32 m then side +0.16 m; 13:48 step5b:
forward +0.20 m from 0.83 s on, a lock won with still controllers) and the headset logs of 2026-11-22/23 (forward
-0.56 m, side +0.33 m within 0.4-1.9 s). So the measure mostly read physics, not the player. My first proposal (subtract
the offset at lock start) would have subtracted ~0 and changed nothing; it was dropped.

**Now:** `ClashGeometry.ControllerTravel(starts, nows)`: the mean of (now - start) over every player controller on the
weapon, start = where it was when the blades locked (a hand that grips later starts where it is then). Read in the
player rig's own space (`Player.local.transform`), so stick walking does not count while a real step does, then split
into forward and side as before (`PushComponents`). The dead zone (3 cm) now stands for hands that are never quite
still. Unit tests: still controllers = no push, both forward = the push, one forward = half, moving apart cancels, none,
uneven lists. `HandLead` and its tests are gone. The clash film's Side Push workaround for the lose round is removed.

## Clash Min Wind Up default 0.45 s (2026-11-24)

User agreed to the proposal: at 0.4 s two of three swings at the player flashed in the headset logs of 2026-11-22/23
(130 of 198; 35 of them CounterSwingLeft/HighLeft at 0.40-0.41 s). At 0.45 s the lunge, overhead and CounterSwingRight
swings stay (about 40 % of swings, derived from those logs). Saved options keep their old value.

**Bug found on the way, fixed for every slider:** step5a failed with the new default: the menu showed 0.2 (the first
value). The game finds a slider's default with `Equals` in its value list; in the game's runtime (Mono) `0.2 + 5 x 0.05`
is another float than the literal `0.45f` (Mono does float arithmetic in double precision; 0.45 sits almost exactly
between two floats), while .NET 8 in the unit tests gets the same float, so no test could see it. `SliderSpec` now takes
its default from its own value list (the nearest value), computed by the same code as the menu's values. Unit tests:
every Clash slider default is in its list; an off-grid default snaps. step5a passed after it. Other sliders whose literal
default missed the list in Mono would have shown their first value; the harness defaults checked in step1-step9 all
passed before, so none is known.

## Feature films with success and failure (2026-11-24)

User: "von allen features ein video ... was Erfolg und was gescheitert war". One film scenario per feature in
`harness/films/` (`clash-film`, `charge-film`, `disarm-film`, `parry-outcomes-film`, `adrenaline-film`,
`finisher-outcomes-film`, `magic-outcomes-film`, plus the existing `twist-*-film`), each outcome its own recording.

**Clash films use real NPC swings.** The NPC's blade meets the player's held sword by itself and the game raises its own
block event (rounds 2-4; round 1 raises it with `player-parry`). A harness move of the player's blade into the swing
(`player-parry meet=`, parked as a BasHarness stash) was dropped: a fast rigid move of both controllers tore the hands
off the grip (0 of 2 hands holding after it), and under the clash slow-motion the hands follow in game time.

**Bug the lose film found, fixed:** a lost clash with Lose Outcome `Disarm + Hit` released only the lock hand
(`_lockHand`). Since the two-hand rule the other hand still held the sword, so it stayed in the player's hand and the
fling pushed a held sword (film: right hand still holding after "your SwordLongCommon flies away"). Now every player hand
on the weapon lets go; the log says how many ("flies away (2 hands let go)"). `step5c` section 2 checks it (Disarm + Hit,
was Hit only); passed 2026-11-24.

**Findings, not changed (headset):**
- A real NPC blow knocked the held sword aside; the still controller then sat 0.12-0.16 m to the side of the hand, which
  the push measure counts as a sideways push: one lock round was held with no push at all (film run 13:19). The lose
  film turns Clash Side Push off for that round. Whether this happens in the headset (a real arm follows the sword) is
  open.
- In the harness the left hand slipped off the two-handed grip now and then after NPC blows ("no weapon in both hands",
  `OneHanded` blocks between two-handed ones). The mock hands are not real arms; whether a hard blow loosens a
  two-handed grip in the headset is open.
- A second 0.25 m push on top of the first (controller 0.5 m ahead of the 20x heavy sword) made the hand let go, and the
  clash was lost for letting go (film run 12:53).

## Critical: only a slash cuts (2026-11-26)

Windows headset log 2026-11-26: two criticals cut a head off without a blade, 13:02:21 a blunt hit with a held weapon
(the execution of a kneeling enemy) and 13:06:57 a punch (`PlayerBody`). Cause: `AdrenalineCritical.Execute` cut the hit
part whenever Critical Dismember was on, whatever the damage type. Fix: `CriticalRule.Cuts(dismember, hasPart, slash)`,
a cut only for `DamageType.Slash`; otherwise the log says "no cut (<type> hit, only a slash cuts)". Kill and throw stay.
Dark Messiah does the same: the sword's fatality beheads or dismembers, the staff's breaks the neck (GameSpot hands-on
2006; Neoseeker item FAQ v1.1). Tests: `CriticalRuleTests.OnlyASlashCutsALimbOff` (red 1, green 875/875). Harness run
20261126-150102: step1-a PASS, step4b PASS with a new case 6 (a blunt head hit and a punch: critical, kill, no cut;
the slash cases still cut LeftArm, RightLeg, RightArm). Not shown: a real blunt or fist critical in the headset.

## Advanced tab (2026-11-26)

User 2026-11-22 (headset checklist): "viel zu viele Einstellmöglichkeiten". 2026-11-26: the fine-tuning values go into a
tab of their own; the user has seen the game show each category as a tab in the mod's page (not read in the game code).

- New category `DmcsCategories.Advanced` ("Advanced"), category order 9, after Skill Tree. 59 of the 159 options moved;
  every option keeps its name, so saved values carry over (`Options.opt` stores `modName` + `parameterName` + index, read
  in the user's own file). Order inside the tab: the old group's category order × 100 + the old order, so it lists
  General, Clash, Disarm, Charge, Adrenaline, Magic, Parry in menu order.
- Moved: Punch Min Speed; Clash Enemy Reach, Weapon Weight, the seven hold values (style, slack, spring
  strength/damping, rotation, briefly, time), Flash At Swing Top, Enemy Push, Push Dead Zone, Push Phase; Disarmed
  Shock/Back Off/Cower Time, Drop Fling Force, Body Hit Chance Female/Smaller, Smaller By; the six Charge preset
  values; Adrenaline Meter Max, the eight per-source gains, Dodge Min Speed, Catch Max Air Time, the Hyperfocus and Slow
  Time scales, Critical Knockback, Execution Window, Kneel After No Hit/Light Hits, Kneel Max Distance, Vignette Hue,
  Streaks, Streak Length, Frame Rate; the eight Magic values; Counter Stagger Duration, Parry Speed Window.
- Visible outside Advanced: 100 rows. The rest of the cleanup proposal (merges, removals) waits for the user's review.
- Tests: `ModOptionMetadataTests.Advanced_HoldsTheFineTuning_InTheOrderOfTheFeatureGroups` (all 59 in order),
  `Advanced_IsTheLastTab`, the per-group lists without the moved ones, `DmcsCategoriesTests` (order 9). Red 8 failing,
  green 871/871. The harness scenarios' `option-exists … category=` lines point at "Advanced" (27 lines); no harness run
  (user: "dafür kein harness run"), so the game's own reading of the new category and how the tab looks are not checked.

## Clash: a stab never flashes, CounterThrust too (2026-11-25)

The spec says thrusts do not flash. DMCS asked the game's label for that (`AttackMotion.attackMotion == Thrust`). The
game's own data labels one stab a swing: `CounterThrust` in the one-handed sword stance (`Stance_HumanMelee1hStance.json`,
game 1.3.2) has `"attackMotion": "Swing"`, but its animation is `Bas.Animation.Attack.Sword1h.Counter.Stab`. With a
wind-up of 0.76 s it flashes at every Min Wind Up up to 0.76 s, the 0.45 s default too. Seen once in the headset
(Player.log 2026-11-22 13:17:42: "HumanMale3 winds up CounterThrust (0.76 s) with SwordShortCommon: flash at the swing
top").

Read in the catalog: 68 attacks in the three melee stances, 8 labelled Thrust. The animation of each of those 8 and of
CounterThrust is named `Stab…` (Stab, StabLunge, StabLft, StabRgt, StabLeft, StabRight, StabLight, StabHeavy); no other
animation address contains "Stab".

**Now:** `ClashRules.IsThrust(labelledThrust, animationAddress)`: the game's label, or the animation's own name (the last
part of its address) starts with "Stab" (any case). The game's label itself is left as it is: what else the game reads
it for was not checked. The debug log names a thrust: "… stabs CounterThrust (wind-up 0.76 s, animation …): a thrust,
no star". Unit tests: every flow (the label alone, a stab name, a stab folder with a swing name, no address) and all 68
attacks of the game: the 8 labelled ones and CounterThrust are thrusts, no swing is. Red first with the label alone (5
failed: the stab names with a Swing label and CounterThrust's no-star check), then 95/95, full suite 868/868. Harness
(run 20261125-103839, beside Oblivion functional runs): `step1-a` **PASS** (27 s, v0.4.0-beta.2, 159 options), `step5a`
**PASS** (214 s): 42 real NPC attacks went through the new check, all swings, none read as a thrust (14 flashed:
LungeSwingTopToLeft/Right, CounterSwingLeft; 28 did not: SwingLeftToRightStep, SwingRightToLeftStep, SwingCombo, and
everything while Min Wind Up was 0.8). No thrust came in that run, so the thrust branch ran
only in the unit tests. The harness cannot pick the NPC's attack, so CounterThrust itself is not seen in game after the
fix.

## Clash Hold Style, Rotation and Briefly (2026-11-22)

**User:** build the spring too, with a menu switch between it and the hard hold, and switches for the other two ideas
(hold the rotation too; hold only the first moment).

**Options** (rules in `ClashHold`, Core, unit-tested; menu right after *Clash Hold Blade*):
- *Clash Hold Style* `Spring` (default, the user's pick) / `Hard`. Both keep the blade free within *Clash Hold Slack*.
  Hard: the edge of the slack is a hard stop (`Locked` at slack 0). Spring: `Limited` with a `linearLimitSpring` (Unity:
  a limit spring above zero makes the limit elastic; docs.unity.com, `SoftJointLimitSpring.spring`), so past the slack the
  blade gives and is pulled back. Spring style never locks, also at slack 0.
- *Clash Hold Spring Strength* (1–10, default 3) is the spring's natural frequency in Hz, *Clash Hold Spring Damping*
  (0–1, default 0.5) its damping ratio. DMCS sizes the spring on the blade's mass during the lock (after *Clash Weapon
  Weight*): k = m·ω², d = 2·ζ·m·ω, so it springs back alike whatever the weapon weighs. How far a real hand pulls the blade
  against it (x = F/k) depends on the game's hand force, which is not measured: headset.
- *Clash Hold Rotation* (default off): the blade also cannot turn around the lock point (angular motion `Locked`, firm in
  both styles).
- *Clash Hold Briefly* (default off) and *Clash Hold Time* (0.1–1 s, default 0.3 s; the overshoot peaked about 0.2 s
  in): the hold ends after that time (lock real time); then only the weight holds the blade, as before Hold Blade. Read
  every frame, so switching it during a lock acts at once. The other hold options apply from the next lock.

**Log:** the lock start says `held at the lock point (Spring 3.00/0.50, slack 0.02 m[, no turning][, for 0.30 s])`; the
release says `hold released after … s (Clash Hold Briefly)`. `step5c` expects the default line; not run (Windows).

## Headset round 2026-11-22: trigger, push, duel signals, disarm reactions

**User's impressions** (Player.log 2026-11-22 13:14–13:35, build `aba5a6d` on Windows): the clash works, but the exact
block point is hit far too rarely; in the duel it is unclear whether you win or lose; disarmed enemies just stand there.

**Trigger, measured.** 56 parry events of a flashing swing in 23 swings. First failing check: point 13, angle 25, speed
12; each check alone refused: angle > 45° 31, point > 0.25 m 13, hand ≥ 1.5 m/s 34. Swings that locked (any event of
the swing passing):

| Rule | Swings that lock |
|---|---|
| as built (0.25 m, 45°, < 1.5 m/s) | 6 of 23 |
| without the point check | 7 of 23 |
| any angle | 11 of 23 |
| without point, any angle | 12 of 23 |
| without point, any angle, < 2.5 m/s (built) | 18 of 23 |
| contact alone | 23 of 23 |

So the point the user named mattered least; angle and speed refused most. Built: the point check and *Clash Point
Tolerance* are gone (`ClashRules.JudgeBlock(angle, tolerance, handSpeed, maxSpeed)`), *Clash Block Angle Tolerance*
defaults to 90° (any), *Clash Max Block Speed* to 2.5 m/s (power parries came from 3.18 m/s that day). The angle default
also opens the clash slow-motion's angle check, which shares the slider.

**Push, measured.** All four locks lost. The hold worked (blades 0.02–0.18 m apart, before 0.27–1.14 m). Three were lost
on the push: the controller led the held hand by 0.12–0.24 m, but "towards the enemy" (level, to its body) counted only
0.01–0.04 m, once −0.17 m; one was lost in the return phase while the player kept pushing (0.18 m). Built:
`ClashGeometry.PushLead` counts the lead along the line from the player's head to the lock point (3D): pushing the crossed
blades away counts wherever they crossed (above for an overhead strike, beside for a side swing); pulling back counts
against. The lock point is stored on the enemy's blade at the lock (`_lockOnEnemyBlade`) and also drives the hold, the
sparks of a held round and the "blades apart" diagnostic. Not measured with the new direction yet: headset.

**Duel (user's pick "simpler + clear signals").** `ClashRounds(rounds, pushSeconds, enemyPeak, deadZone)`: no return
phase; a held round starts the next at once (*Clash Return Window* and *Clash Return Tolerance* removed). `Advantage`
= (player sum − enemy sum) / the enemy's whole-round sum, clamped to ±1, 0 at each round's start. *Clash Duel Star*
(on): the flash's star moves to the lock point and is tinted and sized by the advantage (`ClashDuelSignal.Tint/Size`:
warm white even, green and up to 1.4× ahead, red and 0.7× behind; full alpha). *Clash Outcome Cues* (on): win = six
sparks around the lock point, `ArenaOnKillStingerMele` (`Bas.Audio.Stinger.OnKillMele`), three ticks at 0/0.1/0.2 s;
lose = `Fall` (`Bas.AudioGroup.Ragdoll.FallIntensity3`), ticks every 0.04 s for 0.5 s at 0.7 (both × *Clash Haptics
Strength*). Both catalog effects have only Start parts (read in `Effect_*.json`); how they sound there: headset.

**Disarm reactions (user's pick "1, 2, 3 by dice").** `DisarmReactions.Pick(roll, shock, backOff, cower)` weighs three
chances (50 each); each reaction has its time (2 / 2 / 5 s), the hands stay empty that long, then the own brain is back
and the game's `BehaviorTree_HumanUnarmed` (GetItem → MoveTo → PickupItem, read in the catalog) goes for a weapon.
- Shock: the passive `HumanDummy` brain (as the old Stand Still).
- Back off: the own brain's tree paused (`tree.Reset`, `updateTree = false`, as `BrainModuleFear.Panic` does, but not
  `isIncapacitated`, which stops `BrainModuleMove.Update`); every frame `BrainModuleMove.UpdateMoveCycleDirection(back,
  0.5, 0.5 s)` with a turn request to the player's transform; at the end `StopTurn`, `StopMove`, `updateTree = true`.
  Read in ThunderRoad.dll 1.3.2: `BrainData.Update` runs every module's `Update` whether or not the tree updates.
  Whether it looks like stepping back: headset.
- Cower: the game's own `BrainModuleFear.Panic(seconds)` (scream, `HumanCower`, a hit or push ends it; the module
  resumes the tree itself). HumanHard has the module (`Brain_HumanHard.json`).
- A reaction the brain cannot do (no move or fear module) falls back to the shock. With *Disarm Stays Permanent* the
  enemy turns passive for good after its reaction.
- Replaces *Disarm No Regrab Time* and *Disarmed Stand Still*.

**Tests:** unit tests for every rule above (722). Harness scenarios updated (`step3` section 7 for back off and cower,
`step5b` block away from the flash now locks, `step5c` no return phase and a 2.75 m/s block, `step3b`/`step4a` dice
fixed on a 4 s shock); not run (Windows).

## Sideways push in the duel (2026-11-22)

**User:** choose the push direction, not only forward but also right or left; a sideways win always disarms.

**Rule** (Core, unit-tested): `ClashGeometry.PushComponents(handAhead, head, lockPoint, headRight)` splits the lead into
forward (along head → lock point, as before) and side (the head's right made square to that line; + right, − left; an
overhead bind keeps the player's right). `ClashPush.Effective` = √(max(0, forward)² + side²): both count, pulling back
adds nothing; the dead zone applies to that size. `ClashPush.IsSideways` = |side| > max(0, forward). `ClashRounds.Tick
(dt, forward, side)` sums the push of each step into forward or sideways; `Sideways` = more sideways than forward over
the whole duel, `SideSign` = the side it went, `PushingSideways` = the last step (the star's gold).

**Outcome** (`ClashOfMight.Win`): sideways (with *Clash Side Push*, default on) → `DisarmStrike.DisarmAlong` flings the
sword to the player's right or left (head's right, level, a little up); forward → disarm only with *Clash Win Disarms*,
whose default went to off so the direction matters; otherwise kneel or stagger as before. A disarmed enemy is no longer
staggered on top: the stagger push would end the game's cowering at once (`BrainModuleFear.CreaturePushed` →
`StopPanic`, read 2026-11-22).

**Disarm reactions wait for the stagger:** a reaction starts once `HitInfo.IsStaggered` is false (or after 3 s,
`DisarmReactions.ReadyToReact`); the no-regrab window is re-marked to end exactly with the reaction. Most disarms hit a
staggered enemy (Disarm Strike needs one, the Power Parry staggers it the next frame), and `UpdateMoveCycleDirection`
calls `StopAnimation`, which would cut a stagger animation. The disarm log names the planned reaction; "… now (… s,
waited … s for its stagger)" marks its start.

**Not tested in game:** the harness has no command that pushes the controller sideways (`player-push` moves towards
the NPC); `step5c` section 3 now sets *Clash Win Disarms* for its forward win. How a sideways wrench feels: headset.

## Step 8: adrenaline magic (2026-11-22)

Spec section 7. Mod Menu group `Adrenaline Magic` (category order 5; Parry moved to 6, Skill Tree to 7). Rule
`MagicRule` (Core: element of a spell id, decision order NotASpell → AdrenalineOff → MagicOff → UnknownElement →
ElementOff → TargetIsPlayer → TargetDead → NotReady → Magic; `Around`: living enemies within a radius, nearest first),
feature `Features/AdrenalineMagic.cs`.
- **Hook into Adrenaline:** at a hit's start, before the melee critical, `AdrenalineMagic.Claim` takes a player spell hit
  of a known, switched-on element while the window is open; at the hit's end the meter is used up (`Meter.Consume`) and
  `Execute` runs: `AdrenalineCritical.Moment` (battle cry, time mode), then the element. Gravity has no hit event:
  `OnPostPush` calls `Adrenaline.UseForMagic` (meter, flare, Critical event) and then flings. `AdrenalineCritical.Fling`
  is the critical's throw, shared.
- **Read in the game code 1.3.2** (a delegated read of the decompiled ThunderRoad.dll, every point with file:line):
  fireball = `ItemMagicProjectile` with `imbueSpellCastCharge` (set at cast, cleared at despawn), its hit runs
  `Damager.TryHit` → `Creature.Damage` → `onCreatureHit` before `OnFireballHitEvent`; "Burning" takes a boxed float heat,
  forced infinite duration, refused in water, ignites and kills at 100; lightning `Hit` sets `casterHand`,
  DamageType Lightning (merges/skills: Energy); "Electrocute" takes no parameter; the gravity push raises no hit,
  `OnPostPushEvent(spell, push, items, creatures)` lists the pushed creatures (the caster included); `Mana.OnSpellLoadEvent`
  fires on `SpellCaster.LoadSpell`.
- **Harness** `step8-adrenaline-magic`: BasHarness `player-cast <Fire|Lightning|Gravity>` loads the spell on the
  player's right hand and casts through the game's spell code (fireball `ThrowProjectile` unguided; one bolt `Hit` +
  `PlayBolt`; push `Throw` at full charge). A real aimed cast, the spray, the look of the burn and the shock: headset.
- **Not built:** Telekinesis (spec section 7).

**Headset fixes 2026-11-22** (the user's checklist, https://claude.ai/artifact/CN3yqH6Upiocqy4MmT9rwo, and the Windows
Player.log of 22.11 14:35):
- *Adrenaline Window* default 6 → 12 s ("6 s ist zu wenig"; 12 s a guess, range now 2–30 s).
- *Kneel Max Distance* (new, 3 m): far enemies knelt too ("sollte nur bei nahen passieren"). `KneelTargetRule`: the enemy
  hit last if alive and that near, else the nearest living attacker that near, else nobody (logged once, the window
  stays open).
- *Clash Block Reach* default 0.6 → 1.0 m: the user saw no slow-motion; the log shows 4 slow-motions, 54 of 63 judged
  swings refused as BladeTooFar (4 NpcTooFar, 1 NoSwingPlane). The refusal line now carries the measured distances
  (`no slow-motion for X's swing: BladeTooFar (enemy … m, blade … m, angle …)`), so the next headset log shows how far.
- Battle cry and signals: the user wrote "Kampfschrei ?" and "??" for heartbeat, pulses and hand glow. The log shows
  they ran (11 × `battle cry: Success (male_1_attack_…)`, 14 × heartbeat playing, haptics on, glow 1 hand, ready sound
  Dark Messiah). Whether they are loud or strong enough is the user's call; nothing changed.

## Step 9: telekinesis magic, finisher, double fatality (2026-11-23)

User 2026-11-23: "bau die Magie [Telekinese]; den Kick Boost nicht, hat das Spiel schon; Finisher am Boden, default on;
doppelte Fatality default off und als Kraft letzte Stufe im Body Tree; Adrenalin normal auf Stufe 2 von 3".
- **Telekinesis magic** (spec section 7): `AdrenalineMagic.Update` opens the player's telekinesis (`grabRagdoll`,
  `allowThrow`, both hands) while `MagicRule.TelekinesisGrab` holds (window open, Adrenaline, magic and the element on)
  and restores the earlier values after. `SpellTelekinesis.onTelekinesisUngrabEvent` with thrown = true on a
  `HandleRagdoll` of a non-player creature: `Adrenaline.UseForMagic`, `AdrenalineCritical.Moment`, every part's
  velocity × *Magic Telekinesis Throw* (3), and the creature's next hit with no player source within *Impact Time* (3 s)
  kills it (`OnThrownHit`). Names read in the game code 1.3.2 by the delegated read of 2026-11-22 (decompiled code since
  cleared; the build confirms the names). BasHarness `npc-tk-throw` destabilizes the NPC, flings it and raises the game's
  own static event through reflection (a C# event cannot be raised from outside); a real grab and swing: headset.
- **Finisher** (spec section 8): group *Finisher* (order 7; Skill Tree 8), `FinisherRule` (Disabled → NotAHeldWeapon →
  TargetIsPlayer → TargetDead → NotDowned → Kneeling → NotTorso → NotAStab → Finish), `Features/Finisher.cs` on
  `onCreatureHit` OnEnd; downed = ragdoll Destabilized or Inert; kneeling = the adrenaline kneel or the chest-stab death.
- **Double Fatality:** `AdrenalineMeter.Spend(doubleFatality, now, window)`: the first critical of a full meter returns
  SecondReady (meter stays full, new window, `Kneel.WindowOpened`), the second Spent; `Reset` (expiry, `Consume`) clears
  it. Used by the melee and magic criticals (`Adrenaline.SpendCritical`); the kneel still empties the meter. Gate:
  `Adrenaline.DoubleFatalityToggle` (option, default off) and *Double Fatality Needs Skill* with skill
  `DMCS_DoubleFatality` (tier 3, icon SecondWind). The Adrenaline skill is tier 2 now.

## Headset round 2026-11-28: next-swing critical, limb cuts, clash break, ring tuning

Source: `Player.log` of the Windows run 2026-11-28 19:53–20:20 (DMCS a92e860). Not run in the game after the changes.

- **The critical is the next swing, not the filling one.** Measured: 39 criticals; 18 were executions of a kneeling
  enemy (2.0–7.9 s after "meter full"); of the other 21, 17 came 0.001–0.109 s after the meter filled or after the
  last contact (a later contact of the very swing that filled it), 4 after 0.70–1.22 s. Cause: `Creature.Damage`
  raises one hit per contact and a swing touches several times within about 0.1 s; contact 1 filled the meter at its
  end, contact 2 was judged `Ready` at its start. Fix: `CriticalArming` (Core): armed once the meter is full and no
  player hit landed for 0.25 s of game time; before that `CriticalDecision.SameSwing` (logged). Also for the magic
  critical. Executions are untouched. Replay of the run's timestamps with the rule: 17 blocked, 4 armed.
- **Limb cuts.** Measured: 26 criticals reached the cut: 4 cut (2 heads, 1 neck, 1 arm), 17 "Blunt hit" and 1 "Pierce
  hit" (rule of 2026-11-26: only Slash cuts), 3 hands and 1 torso "the game refused". The katana was in hand for
  nearly the whole run; over all hits of the run the game reported 495 Blunt, 344 Slash and 141 Pierce contacts.
  Derived, not seen in the log: those Blunt criticals were contacts of the blade (the log did not name the touching
  part; it does now). Fix: a Blunt contact cuts when the weapon part that touched is a collider of one of the weapon's
  slash damagers (`CriticalRule.BluntByEdge`); maces, pommels, fists, kicks and stabs still do not cut. A hand or foot
  hit is cut at the part above, as the game's own slicing does (`Damager`: `hitRagdollPart.sliceAllowed`, else
  `parentPart.sliceAllowed`; `CriticalRule.CutTarget`), after `RagdollPart.SafeSlice` (which has no case for hands and
  feet). A torso still cannot be cut.
- **A hit breaks the clash.** Measured: lock with HumanMale25, a kick at 7.3 m/s 4.93 s into the lock; the enemy flew
  off ("blades 1.78 m apart"), the lock ran on and was "won" 1.07 s later. Fix: `ClashRules.Interrupts`: a player hit
  on the locked enemy with anything but the locked weapon ends the lock without winner (`LockEnd.Broken`), at the
  hit's start, so the enemy is unfrozen before the game's own hit reaction.
- **Blade behind the enemy's blade.** Measured: in all 5 locks the blades were 0.03–0.05 m apart at the lock start,
  0.14–0.32 m apart 0.1 s later, and back within 0.2–2.3 s (two locks stayed 0.2–0.3 m apart for about 2 s). The log
  had no side, so "behind" is not shown by it. Added: the lock diagnostic now says `your blade in front x m` or
  `BEHIND x m` (`ClashGeometry.SideOfBlade`: square to the enemy blade, towards the player's head as at the lock
  start). Guessed fix, on by default, option *Clash Keeps Blade In Front*: while the blade is more than 2 cm behind,
  the two weapons do not collide and the hold pulls it to 4 cm in front; they collide again once it is 1 cm in front.
  Needs Clash Hold Blade. Thresholds are guesses.
- **Wrist ring.** "Closer to the hand": five Advanced sliders (distance along the arm, radius, line width, palm and
  thumb offset), applied live (the ring is rebuilt when a value changes; logged with its values). Defaults unchanged
  until the values from the headset are known.
- Harness: `step4b` (a `SameSwing` case, 0.3 s waits before every judged hit, the new "only a cutting edge cuts" text),
  `step8` (0.3 s after "meter full") and `step5c` (section 6: a kick breaks the lock) are changed and parse; **not run**
  (the harness runs on Linux only).
- Fixed right after (AdrenalineGauge.OwnCorners, measured from the main handle): the weapon glow's edge length was measured from world-axis bounds, so it differs with the
  weapon's angle when it is built (katana: 0.17–0.77 m in this run).
- That fix was not enough (headset run 2026-11-28 21:26: the line still sat off the blade or stuck out at a right angle,
  one katana 0.12 to 0.74 m). The aim still came from `Collider.bounds` of the furthest damager, which is empty while
  that collider is off (derived, not seen in a debugger). Now `NewWeaponGlow` uses the weapon's own space only: the box
  around the edge colliders' own corners, the line along its longest side (`GaugeRule.LongestAxis`). The log says
  `edge 0.74 m along its y`. Ring defaults: Nadi's values (2.0 cm, 4.0 cm, 0.5 cm).

## API verification

Legend: **V** = verified in the decompiled `ThunderRoad.dll` of game 1.3.2. **V+T** = verified and covered by a test. **A** = assumed / behaviour only provable in game. Line refs point into the decompiled source.

### Used in step 1

| API | Status | Evidence / note |
|---|---|---|
| `ThunderScript` (`ScriptLoaded(ModManager.ModData)`, `ScriptEnable/Disable/Update/FixedUpdate/LateUpdate/Unload`) | V | `ThunderScript.cs`. Created by `ModManager` via `Activator.CreateInstance(type, nonPublic:true)` → `ScriptLoaded(mod)` → `Enable()` (`ModManager.cs:1020-1040`). |
| `[ModOption]` named args `name, nameLocalizationId, tooltip, category, categoryOrder, order, valueSourceName` | V+T | `ModOption.cs`. |
| `[ModOptionButton]`, `[ModOptionDontSave]`, `[ModOptionApplyOnPress]` | V+T | `ModOptionButton.cs`, `ModOptionDontSave.cs`, `ModOptionApplyOnPress.cs` (sets `applyOnLoad=false`). |
| Static property as option target, default = getter value at load | V | `ModOption.ReadModOptionDefaultValue` reads the static field/property and matches it against the value list. |
| Persistence | V + **harness** | `ModOption.Apply` → `GameManager.options.SetModOption(modData.folderName, name, index, saveValue)`. Saved as **value index**, keyed by **(mod folder, option name)**. Saved values are applied **after** the ThunderScripts load (`ModManager.LoadAndRefreshCatalog` → `Options.ApplyModOptions`), so DMCS logs the effective settings at level load, not at script load. Harness: set + save, restart, values back. |
| Live apply | V + **harness** | Menu change → `UIArrowListModOption.OnIndexChanged` → `ModOption.Apply` → property setter. Harness applies the same call in a running level; the toggle and its log line follow at once. |
| Group label "Enabled" | V+T + **harness** | Option names must be unique (save key), so each toggle has a unique name (`Clash of Might Enabled`, …) and `nameLocalizationId = "Default.Enabled"`, which the menu displays instead (`UIArrowListModOption.InitValues`). That text exists in the game: `bas.jsondb → Texts/Text_English.json` group `Default`, id `Enabled` = "Enabled" (German: "Aktiviert"). Falls back to the unique name if missing. |
| Button = re-apply on every press | V + **harness** | `UIList.NextValue`: for `UIButtonList` subclasses with one value, the index wraps to 0 and `OnIndexChanged` → `Apply(0)` runs on each press. |
| Reset: `ModManager.ModData.modOptions`, `ModOption.defaultValueIndex`, `parameterValues`, `Apply(int)`, `uiComponent.Reload()` | V + **harness** (values) / **A** (redraw) | `ModManager.cs:150`, `ModOption.cs`, `UIList.Reload` = `InitValues + LoadValue(default) + Refresh`. Harness: "Reset 9 options to defaults." (step 2), values and members back at default. Whether an **open** menu page redraws is still a headset check. |
| `UnityEngine.Debug.Log` | V | `UnityEngine.CoreModule`. |
| Manifest format (`Name, Description, Author, ModVersion, GameVersion`) | V | Official wiki JSON-modding page and installed working mods (all use `"GameVersion": "1.0.0.0"`). |

Game quirk found: `UIButtonListModOption` feeds `nameLocalizationId` into the **tooltip** localisation, so button options must not set `nameLocalizationId` (enforced by a test).

### Used in step 2

| API | Status | Evidence / note |
|---|---|---|
| `EventManager.onCreatureHit`, `EventTime.OnEnd` | V + **harness** | `Creature.Damage(CollisionInstance)` raises it with `OnStart` before and `OnEnd` after damage (`Creature.cs:3558-3650`); a killing hit gets no `OnEnd`. DMCS reacts on `OnEnd`. |
| Attacker of a hit | V + **harness** | Held item: `damager.collisionHandler.item.handlers` (hands holding it). Thrown: no hand on it, `Item.lastHandler` = player hand. Spell projectile: an item with `ItemMagicProjectile` whose `lastHandler` is the casting hand (`SpellCastProjectile.cs:290`); other spells: `CollisionInstance.casterHand`. Body: `damager.collisionHandler.ragdollPart.ragdoll.creature`. Harness builds each of these four hits (held = a real `RagdollHand.Grab`); real physical contacts and real spell casts are headset checks. |
| `Locomotion.horizontalSpeed` | V + **harness** | `Locomotion.cs:445-454`: XZ magnitude of the physics velocity, updated each frame. Harness drives the player through the game's own `Locomotion.MoveWeighted` (the gamepad's call). |
| `Creature.ForceStagger(Vector3, PushBehaviour.Effect, RagdollPart.Type)` | V + **harness** | → `BrainModuleHitReaction.ForceStaggerBehaviour` → `SetStagger` (`StaggerFull` = 1 → `Brain.Stagger.Full`; `Destabilize` = 2 → ragdoll `Destabilized`). Harness: `Brain.currentStagger == Full`, resp. state `Destabilized`. |
| `Brain.currentStagger` = "is staggered" | V + **harness** | `None` / `LightAndMedium` / `Full`; back to `None` when the stagger coroutine ends. A knocked-down NPC has `None` + state `Destabilized`. |
| `Brain.AddNoStandUpModifier / RemoveNoStandUpModifier` | V + **harness** | `BrainModuleHitReaction.OnCycle` only calls `StandUp()` when `noStandupModifiers.Count == 0`. |
| `EventManager.onCreatureDespawn`, `onLevelUnload` | V | Release held NPCs (creatures are pooled) and clear windows. |
| Float slider values / default lookup | V+T | `ModOptionFloat.CreateArray` (`start + i*step`) and `ModOption.ReadModOptionDefaultValue` (`Equals`, falls back to index 0): a test checks every default is exactly one of its slider values. |
| Enum dropdowns | V (avoided) | `ReadModOptionDefaultValue` compares the boxed `int` values with the boxed enum default → never equal → default falls to the first entry. Strength is therefore a `string` option. |

Related game feature: the game has a skill `SkillCharger` (`ChargerBehaviour`) that, once the player has it, already pushes NPCs
on a hit while sprinting (`MaxPush`). DMCS does not depend on it. With both active a sprint hit would get the skill's push and
DMCS's stagger — derived from the code, not tested.

### Spec APIs for later steps (existence checked now, behaviour not yet)

| Spec reference | Status | What exists in 1.3.2 |
|---|---|---|
| `EventManager.onCreatureHit` | V | `CreatureHitEvent(Creature creature, CollisionInstance collisionInstance, EventTime eventTime)` |
| `EventManager.onCreatureAttackParry` (blocks/parries) | V | `CreatureParryEvent(Creature parriedCreature, Item parriedItem, Creature parryingCreature, Item parryingItem, CollisionInstance)` |
| `EventManager.onCreatureDisarm`, `onDeflect`, `onCreatureAttacking`, `onLevelLoad/Unload` | V | signatures in `EventManager.cs:24-58` |
| `CollisionInstance` | V | `impactVelocity`, `intensity`, `damageStruct` (`hitRagdollPart`, `damager`), `sourceColliderGroup`, `targetColliderGroup` |
| `RagdollPart.Type` | V | `Head, Neck, Torso, LeftArm, RightArm, LeftHand, RightHand, LeftLeg, …`. **No separate forearm type** — "include forearm" will map to `LeftArm/RightArm` (to verify in step 3 which bones that covers). |
| `RagdollPart.TrySlice()`, `sliceAllowed`, `isSliced` | V | dismemberment for step 4 |
| `Creature` | V | `isPlayer`, `brain`, `ragdoll`, `handLeft/handRight`, `isKilled`, `TryPush(PushType, Vector3, int, RagdollPart.Type)`, `ForceStagger(Vector3, BrainModuleHitReaction.PushBehaviour.Effect, RagdollPart.Type)` |
| Disarm | V (used in step 3, not yet in game) | `RagdollHand.grabbedHandle`, `TryRelease()` (= `UnGrab(false)`), `EventManager.InvokeDisarm(Creature, RagdollHand, Handle, CollisionInstance)`; `Brain.Load(string)` swaps brains at runtime (`Brain.cs:289`); AI picks items up via the behaviour-tree node `AI.Action.PickupItem` and draws via `DrawItem` — both end in a hand grab, which DMCS releases. |
| `Item`, `Handle` | V | `Item.mainHandler`, `Item.handlers`, `Item.collisionHandlers` → `CollisionHandler.OnCollisionStartEvent/OnCollisionStopEvent/OnCollidingEvent` (blade-lock contact timing for step 5) |
| Haptics | V | `RagdollHand.HapticTick(float, bool)`, `PlayHapticClipOver(AnimationCurve, float)` |
| Player locomotion | V | `Player.local`, `Player.locomotion`, `Locomotion.velocity`, `Locomotion.IsRunning` |
| `Time.timeScale` | A | Unity API; restore paths tested in step 4 |
| Dodge event | **A** | No dodge event found; spec allows approximation (step 4). |

## In-game tests (headless harness)

`tools/harness.sh` builds DMCS and runs `harness/*.txt` in the game, headless in the background, through
[BasHarness](https://github.com/Naragorn/BasHarness) (cloned as sibling folder `../BasHarness`; `BAS_HARNESS_DIR` overrides): Unity's mock headset instead of
SteamVR, straight into the Arena, only DMCS + the harness mod loaded, in the harness's own Proton prefix —
your install, mods, saves and options are not touched. Every run starts from a fresh prefix.
Results land in `artifacts/harness/<time>/<scenario>/summary.md` (with Player.log and screenshots).

| Scenario | Checks |
|---|---|
| `step1-a-menu` | mod + script load; effective settings line; the step-1 options with category, displayed title (`Enabled` from the game's localisation), type, interaction, save flag, tooltip; defaults; Debug Logging on → toggle change logged live; Debug Logging off → toggle still switches, no debug line; Reset To Defaults restores values and members; screenshot |
| `step1-b-persist-set` | set Debug Logging on, Disarm Strike off, Charge Stagger preset Realistic then Speed Threshold 6 and Strength Knock Down |
| `step1-c-persist-check` | new game start: all values back (menu value and live member), preset row shows Custom and the rest of Realistic (chance 75 %, window 0.15 s) survived — the preset row did not reset them on load; Reset To Defaults → Gamey |
| `step2-charge-stagger` | all nine settings with type/slider/Gamey defaults; Realistic sets its six values, one change → Custom, back → Realistic, Gamey restores; NPC (`HumanDummy` brain) beside the player; standing / walking (2.8 m/s) → TooSlow; sprint (6 m/s) → `Brain.currentStagger = Full`; second charge hit → knocked down and held, then up; hit 0.2 s after stopping (2.3 m/s) counts through the 0.5 s window; threshold 8 → TooSlow; min swing 6 → 5 m/s SwingTooWeak, 7 m/s staggers; chance 0 % → ChanceFailed; thrown, spell, held weapon → staggered (source logged); thrown/spells off → RangedNotCounted; second-hit switch off → AlreadyStaggered; Knock Down 4 s → down 4.2 s, control 0.5 s → up after 1.4 s; feature off → none (all live) |
| `step3-disarm-strike` | Settings and defaults (Body Hit Disarm switched off: this scenario checks the hand rule); fighting NPC with a dagger in each hand; not staggered → NotStaggered; forearm off → no disarm; staggered + hand hit → both drop, brain `HumanDummy`, a re-grabbed dagger is released, after 4 s the own brain is back and it can hold again; drop-both off → only the hit hand drops, the other keeps its dagger; charge hit then hand hit → the charge hit staggers without disarming, the next one disarms; feature off → none |
| `step4e-adrenaline-dodge-catch` | 4e settings and defaults; a disarmed dagger grabbed at once → `+10 Catch`; grabbed after it landed → none; the game's attack event (Attack → End) while running → `+10 Dodge`; standing → TooSlow; Attack → Cancel → none; Adrenaline off → nothing |
| `step5a-clash-telegraph` | Clash settings and defaults; a real sword NPC: big swings flash, plain ones and thrusts do not, no slow-motion without a blade in hand (`BladeTooFar`); flash sounds DMCS 1–4 each play with their length; Min Wind Up 0.8 → no flash; feature off → nothing |
| `step3b-body-hit-drop` | Settings and defaults; body hit without stagger → nothing even at 100 %; 0 % + 100 % per extra hit → first body hit fails (sparks, haptic pulse logged), the second drops the dagger (flung 3 m/s); the count starts over with the next stagger; a buckler in the other hand stays while the dagger drops; base 0 % + female 100 % on a male NPC → 0 %, on a female NPC → drops; smaller 100 % with Smaller By 50 cm on an adult NPC → 0 %; Body Hit Disarm off / Disarm Strike off → nothing drops (live) |
| `step6-parry` | Parry settings and defaults; a held guard → `TooSlow`, nothing; the controller swept at 1.5 m/s → counter, NPC staggered, keeps its sword; Power Parry off + 5 m/s → only a counter; Parry off → nothing; 5 m/s → power parry, sword knocked away, staggered; Clash On: a slow block at the star locks (`TakenByClash`), a 5 m/s block at the star is a power parry, no lock |
| `step7-skill-tree` | the five skills in the catalog (Body tree, tiers 1/1/2/2/3); the five *Needs Skill* toggles, default off; gate off → Parry works without the skill; gate on, not bought → off, the menu still shows Enabled; `player-skill DMCS_Parry true` → on; `false` → off; bought before the gate → works at once |
| `step8-adrenaline-magic` | the ten magic options and defaults; meter not full → a fireball is no magic; Fire: the one hit burns up (heat 100), the neighbour catches fire (heat 50), battle cry, Hyperfocus, NPC dead; Lightning: the bolt jumps to the neighbour, shocked 4 s, NPC dead; Gravity: everyone around flung, the nearest pushed NPC dead; Magic Fire off → ElementOff, the window stays; Adrenaline Magic off → MagicOff |
| `step9-finisher` | Finisher option and default; standing enemy: a stab is an ordinary hit; on the ground (push=3): a cut is NotAStab, a stab into the chest kills; Finisher off: nothing |
| `step10-a-no-flicker` | with the frame watch (Debug Logging): no `glitch:` while the meter fills, *Vignette Size* moves, the weapon is dropped and a new one taken, at the critical, in a Double Fatality (its second critical extends the slow-motion), during 30 s of a sword fighter's stars; films of the fill and the critical (hand and eye views) |
| `step10-b-vignette-first-frames` | the vignette switched on just before the meter fills (frames still being drawn): nothing shows until they are ready, then it fades in; film from the eyes |

The harness hits the NPC through `Creature.Damage` with the player's hand as damager and `pushLevel = -1`, so the
game's own hit reaction does not push and any stagger comes from DMCS.

Not covered by the harness: how the mods page *looks* in the headset (nobody opens the book), a real arm-swing sprint,
a real physical weapon hit (held-weapon attribution) and how the stagger *feels*.

## In-game test log

| Date | Step | Result |
|---|---|---|
| 2026-12-07 | 5 | Clash second round (too short, won too fast): push arms only after calm contact past 1 s, 0.2 m held 0.25 s, min lock 4 s, then 2 s by the user's test; unit tests 1520 **PASS**. |
| 2026-12-07 | 5 | Clash: push through (0.15 m past his blade or onto his body wins), forearm press removed, collision back only when clear, a wound-out sword rides on the blade until the sweep stops (section "Clash: push through, wound out to the end"). Unit tests 1515 **PASS**; no harness (user tests in the headset). |
| 2026-12-07 | 2, 4, 10 | Headset log 2026-12-07 (section "Headset log 2026-12-07"): the weapon glow snapped off after 33 criticals (`GaugeDisplay` finishes a fade-out before a new look); meter points once per strike and none from a body, a charge knocks down once per strike. Unit tests 1493 **PASS**. Harness: `step10-a` 5b red on 0620180, green after; 14 adrenaline and charge scenarios **PASS** (`20261207-142108`, `-143526`). |
| 2026-12-06 | all | Full suite on Windows, game 1.4.0, DMCS cea3f12 (runs `20261206-083711` to `-090608`): 31 of 37 **PASS** at the first go (the probe `step3i-b` not run). Two DMCS bugs found and fixed (Swing End Disarm on a still sword, the swing's pull), four scenario or harness causes; details in "Harness suite on Windows, 2026-12-06". Reruns on the fixes (`-091007` to `-092007`): every scenario **PASS** except `step3i-overswing`, whose harness grab of the dummy's arm failed in 2 of 7 runs. Unit tests 1467 **PASS**. |
| 2026-11-30 | 10 | No flicker: frame watch (Debug Logging) and ten fixes (section "No flicker"). Unit tests 1069 **PASS** (88 new). Harness before (51ce911, watch only): 22 glitches over `step10-a` (all six sections) and `step10-b`; after: `step10-a` + `step10-b` **PASS**, 0 glitches, Double Fatality slow-motion 1.21 s → 4.24 s. Films before/after. Regression `step4a`–`step4e`, `step4d-b`, `step5a`–`step5c`, `step8`, `step9` **11/11 PASS** (20261130-113305); the watch found three more heartbeat drops there (fixes 11, 12), then `step4d-b`, `step5c`, `step8`, `step10-a/b` **PASS** with 0 glitches. |
| 2026-11-20 | 6 | Counter Parry and Power Parry. Unit tests 639 **PASS** (24 new), BasHarness 150 **PASS** (new `player-parry swing=`). Harness `step6-parry` **PASS** first time: measured hand 0.00 m/s → `TooSlow`; 1.50 → counter, NPC `LightAndMedium` stagger, keeps its sword; 5.01 with Power Parry off → counter only; Parry off → nothing; 5.01 → power parry, sword knocked away; Clash On: slow block at the star → lock + `TakenByClash`, 5.03 m/s at the star → `a power parry, not a clash`, no lock. A real NPC swing on the player's sword reached the handler as `TooSlow` (real event). Full suite, run one scenario per call (so OBNG could get gaps): 16/18 in that pass; step1-c failed only because separate calls give each scenario a fresh prefix (step1-b + step1-c together: **PASS**); step5b section 1b failed once: the block came before the strike's first frames, so no swing plane was known (`angle n/a`) and it locked instead of `WrongAngle`, a race in the scenario, not new code (the block now waits for the strike start; 2/2 **PASS**). Before (red): the same two parries filmed on c706503 change nothing, NPC keeps its sword, no DMCS line. Films with side, eye and hand views. |
| 2026-11-20 | 7 | Skill tree gate and flash sounds DMCS 2–4. Unit tests 665 (26 new), BasHarness 153 (`player-skill`). `step7-skill-tree` on the deployed build 28366c4 (built from a worktree): **FAIL** at step 3/62 (no DMCS skill in the catalog, 127 options); on the new build **PASS** (62/62, 39 s): the five skills in Body tiers 1/1/2/2/3 at the game's own prices 3/3/6/6/9, gate on without the skill → Parry off while the menu keeps Enabled, `player-skill DMCS_Parry true/false` → on/off, bought before the gate → on at once. Full suite **19/19 PASS** in one run (20261120-202248); `step5a` played DMCS 2 (1.60 s), 3 (4.50 s) and 4 (3.00 s). The tree itself (orbs, crystals) is not in the Arena: headset. |
| 2026-11-22 | 8 | Adrenaline magic (Fire, Lightning, Gravity) and the headset fixes, on top of the Windows branch `fix/metal-rubbing-loop` (8 Clash/Disarm commits, fast-forwarded; written on Windows, its harness changes never run). Unit tests 777, BasHarness 191 (`player-cast`). `step8-adrenaline-magic` failed three times on the harness side, then **PASS**: the fireball started 0.24 m before the chest and never reported a hit (now launched 1.5 m before it); the gravity push starts at the caster's Orb, which the mock headset leaves ~14 m away (the harness moves it 1.2 m before the chest for the push); the spell gets 5 frames to settle after `LoadSpell`. Magic in game: Fire burned the target up (heat 100) and set the neighbour on fire (heat 50), NPC dead; the bolt jumped to 3 NPCs, target dead; the push flung 5 NPCs at 12 m/s, the nearest dead; ElementOff and MagicOff refused. Films `magic-film` before (0be9ffd: plain spell hits) and after. Full suite **16/20** first: `step1-a` (156 options, not the estimated 152), `step4c` (the hit NPC stood at 3.0 m, the edge of Kneel Max Distance, and an older nearer NPC knelt: scenario NPCs now at 2.5 m), `step3` (Windows section 7 waited for a reaction that section 6 never starts; removed), `step5c` (Windows section 5: section 4's enemy flashed first while player-parry blocks the newest NPC: it is killed first; then the 2.75 m/s sweep read 3.06 m/s, a power parry: Power Parry Min Speed 5 in that section). Reruns: all four **PASS**; `step3` once failed at line 90 (the game's own push=1 hit did not stagger the fighting NPC; old section, passed in the runs before and after). |
| 2026-11-23 | 9 | Telekinesis magic, Finisher, Double Fatality (+ skill tier 3), Adrenaline skill tier 2. Unit tests 805, BasHarness 197 (`npc-tk-throw`). New and changed scenarios: `step8` (telekinesis: both hands opened while the window is open, the throw is the critical, the impact kills, back to normal), `step4b` (double fatality: the first critical keeps the meter full with a new 20 s window, the second empties it; off: one), `step7` (Adrenaline tier 2, Double Fatality tier 3), `step9-finisher` new (first run FAIL: hit-npc hits by hand by default, the finisher wants a held weapon → `by=held item=DaggerCommon`; then **PASS**), `step1-a` (162 options; FAIL once only because it ran after other scenarios in one call, whose saved options it then read: **PASS** alone). Full suite **18/21** first: `step3b` (the game ended at load, 5 s, no harness result; PASS on rerun), `step5c` (section 1's enemy flashed first again; section 5 now waits for its own NPC's flash: PASS), `step3` (fighting NPC: once the hand hit did no damage, once the push did not stagger; PASS on the second rerun; old sections, no Disarm code changed). All 21 **PASS**. Film `tk-finisher-film` before (1cc08b9) and after. |
| 2026-11-20 | 3c | Twist Disarm reworked: only a staggered enemy (Disarm Requires Stagger), chance 100 %, a slow touch starts no cooldown. Unit tests 615 **PASS**, BasHarness 149 **PASS**. Harness: full suite 17/17 **PASS** (new `step3d-twist-disarm-staggered`, 4 of 4 before that). Before (red, 65a542a): an unstaggered 981°/s twist disarmed; after: `NotStaggered`. Films with side, eye and hand views. BasHarness gained `frame-rate`, `player-strike-weapon phase=ready/strike` and `depth`, a gentle return after a strike, and the hand view. |
| 2026-11-18 | 3c | Twist Disarm. Unit tests 611 **PASS**, BasHarness 127 **PASS**. Harness `step3c-twist-disarm` (new BasHarness verb `player-strike-weapon [twist=]`: real blade-on-blade physics against a standing `HumanDummy` with a sword) **PASS** three times in a row and in the full suite (16/16): no twist → `TooSlow (roll 0°/s, hit 2.49–2.52 m/s)`, NPC keeps its sword; 900°/s → measured `roll 904–926°/s`, disarmed; Twist off → nothing. Before (red): the same 900°/s strike on 31f38bd leaves the sword in the NPC's hand (whether the blades touched there cannot be read: that build logs no contacts). First runs found: a straight sweep from the player's blade to the NPC's often hit its body first → the verb now comes at the blade from outside the body; the sweep can knock the player's own sword out of the mock hand → each strike grabs a fresh one. |
| 2026-11-18 | 5c | Clash modes (Off/Simple/On, default Simple), rounds, push measure, win/lose, sounds. Unit tests 591 **PASS**, BasHarness 125 **PASS**. Harness: full suite 14/15 **PASS**; the 15th, step5c, failed there in its first section 4 (controller left 0.8 m out, see 5c), which was then replaced by `player-release`; step5c then **PASS** three times in a row (DMCS code unchanged since the suite run). Before (red): the same step5c on ff931db fails at its first check (no `Clash of Might Mode`); the old lock just ended (`TimeUp`) with the enemy still armed. Found on the way: in the harness nothing holds the heavy weapon back (the blades never touch), so the hand catches up with a moved controller within ~0.4 s; a controller beyond arm's length is read differently by DMCS and BasHarness (open). |
| 2026-11-17 | 5a | Clash telegraph (big swing, flash, slow-motion). Harness: all thirteen scenarios **PASS** (`step3` on a rerun: the known "may re-arm" timeout, passed twice after). Unit tests 499 **PASS**. Before: a probe measured all 68 attacks' wind-ups and found that the wind-up moves in another plane than the strike (so the angle is read at the strike start) and that an NPC can be frozen mid-swing (`animator.speed = 0`). First 5a runs found: the NPC's random loadout (a mace) and the player dying after a minute made the scenario flaky → BasHarness `container=` and `player-invincible`; Disarm Strike disarmed the NPC on its own swings (open finding). |
| 2026-11-17 | 4e | Dodge and catch bonus. Harness: all twelve scenarios **PASS**; unit tests 445 **PASS**. The first 4e run found two bugs: dodges were still judged with Adrenaline off (all handlers now check the toggle), and the per-frame head speed read 19.85 m/s from a 2.5 m/s run (now measured over 0.1 s, then 5.05 m/s while sprinting up). Also: running into the test NPCs charge-staggered them and filled the meter, so the scenario turns away and switches Charge Stagger off. |
| 2026-11-17 | 4d | DMCS 4 vignette (tuned to Dark Messiah's frame statistics), style switches in game (frames, sounds and Dark Messiah's files built/read in the background: the first in-game build took 0.4 s on the main thread), `Adrenaline.AddExternal` for other mods. Harness: all eleven scenarios **PASS**, `step4d-b` switches DMCS 1–4 and Dark Messiah (found on this machine under Proton at `Z:\run\media\…\Programs\Steam`, read in 115 ms). Unit tests 406 **PASS**. |
| 2026-11-17 | 4d | Style switches: every built sound and vignette version plus Dark Messiah's own files (from the player's install). Unit tests (incl. the readers on the real Dark Messiah files of this machine): 390 **PASS**. Harness `step4d-b-adrenaline-styles`: see the next row. |
| 2026-11-17 | 4d | Ready sound, second pass (user: the thunder was too harsh and not like DM): the crackle bursts are gone; the roar is now dense and dark (falls off above ~700 Hz), swells in over 60 ms, holds to 0.4 s; the rumble is quieter. Unit tests only. |
| 2026-11-17 | 4d | Ready sound: thunder crack at the start added (the first version had rumble, hiss and ring only; Dark Messiah's file has a roar across the mids in the first 0.3 s). Unit tests only; the game-side code did not change. The sound tests now window their Goertzel measurement (without it the rumble leaked into every frequency, so the hiss test passed by luck). |
| 2026-11-17 | 4d | Signals and vignette. Shader probe first (URP Particles/Unlit found). Harness: all ten scenarios **PASS** (step3 on a rerun: one timeout on "may re-arm" after the combo disarm, passed on the rerun). First runs found: frames took 2 s to build (fixed: per-streak pixel boxes, same output, built at level load); at 60° to the edge the streaks sat outside the mirror view → *Vignette Size* slider, 50°. |
| 2026-11-16 | 1 | Harness: `step1-a-menu`, `-b-persist-set`, `-c-persist-check` **PASS** (70 s). First run found that saved values apply after script load; the load banner claimed default states — fixed (Settings line at level load). |
| 2026-11-16 | 3b | Body Hit Drop, shields, fling. Harness: all six scenarios **PASS** (with the earlier female/smaller toggles; the chance-per-type version that replaced them is unit-tested, its scenario changes **not run**). Found on the way: a "grab the handle" steal is pointless, because the game itself gives a dagger or short sword to whoever grabs it; an NPC holding a buckler did not stagger from the push=1 test hit; a fighting NPC picks up shields and maces lying around during waits → step3b uses `HumanDummy`, step3 hands the left dagger over right before the hits. Not checked: the height check on a really smaller NPC (unit-tested only), sparks and pulse in the headset. |
| 2026-11-16 | 3 | Harness: all five scenarios **PASS** (3 min). First run found: with Drops Both Hands off, the no-regrab check also emptied the hand that was not hit → only the disarmed hands are kept empty now. Also: a fighting brain may put its left-hand item away for a rock throw (`BrainModuleThrow`), so the scenario gives the left dagger right before the hit. |
| 2026-11-16 | 2b | Presets (Gamey/Realistic/Custom), chance, min swing speed, thrown/spells, second hit knocks down. Harness: all four scenarios **PASS** (2.5 min). |
| 2026-11-16 | 2 | Harness: all four scenarios **PASS** (2 min). Found on the way: a fighting NPC (`HumanMedium`) lands real hits whose own pushes blur the result → scenario uses `HumanDummy`; runs into a wall stop the player → runs go back and forth. |

## No flicker: frame watch and fixes (2026-11-30)

Nadi asked to scan the code for anything that could still flicker and fix it (rule "State changes without glitches",
2026-11-28). The state-change audit below only read the code; this round fixes what shows on screen or in the ears and
adds a check that runs every frame.

### Frame watch

- `FrameWatch` (on while *Debug Logging* is on) runs in `Application.onBeforeRender`: after every Update and LateUpdate,
  after the objects destroyed this frame are gone, just before the frame is drawn. It reads from the scene what DMCS
  shows and plays: the vignette's alpha and texture, the heartbeat's volume, the alpha of the wrist rings and glows, the
  clash stars. Each feature reports its things through `Observe`.
- `GlitchWatch` (Core) judges them: a thing may appear no faster than its fade-in and drop or vanish no faster than its
  fade-out (`WatchedFades`); a rise while it is visible is not judged (meter gains, the flare, the pulse). A vignette
  shown without a frame texture is reported as unprepared. Findings go to `Player.log` as `glitch: ...`, at most 20 a
  second.
- Wanted jumps are announced: feature off and level unload (`FrameWatch.Expect`), and options that switch or dim a
  thing (`GlitchWatch.MayJump`, through the game's `ModOption.ValueChanged`). Other options are judged: moving
  *Vignette Size* must not make the vignette blink.
- `DMCS_FRAME_TRACE=1` in the environment adds one `frame:` line per frame while anything is visible (levels and
  `Time.timeScale`), for harness runs. Proton passes the variable through.
- Harness: `step10-a-no-flicker` (fill, *Vignette Size* moved, weapon dropped and taken, the critical, a Double
  Fatality, 30 s of a sword fighter's stars; `expect-no-log glitch:` after each) and `step10-b-vignette-first-frames`
  (vignette switched on just before the meter fills; needs 10a before it in the same run).

### What flickered and what it does now

| # | What | Before | Now |
|---|---|---|---|
| 1 | Vignette before its frames exist (audit finding 1) | The cap was built active; without frames it drew the material's white default, additive, over the view | Built hidden; shown only after its texture and colour are set; it fades in from nothing once it can show (`VignetteRule`, own fade 0.25 s / 0.3 s) |
| 2 | *Vignette Size* moved while it shows (finding 8) | The setter destroyed the cap; a new one came in a later update | The mesh is swapped on the same object; a new head camera takes the cap over |
| 3 | Heartbeat when the window opens | The build-up stopped counting the moment the window opened: 0.48 → 0.04 of the volume, then back up over 0.25 s | `GaugeRule.Heartbeat`: the louder of build-up and the window's fade, so it only rises |
| 4 | Hand glow of the open window (finding 6) | Only the hands that held something when the window opened glowed, until it closed | Checked each frame per hand: a weapon taken glows, a hand that lets go stops (the effect's own fade) |
| 5 | Wrist ring and glows (built 2026-11-28, after the audit) | Appeared at full strength and vanished in one frame: at the first gain, at the critical, when the window ran out, when a weapon was taken or dropped, when the ring moved to the other hand | `GaugeDisplay` fades the display in (0.25 s) and out (0.6 s) with its last look (the full, pulsing ring does not turn pale and empty first); each ring or glow fades in (0.2 s) and out where it is (0.3 s) on its own |
| 6 | Clash star | Vanished in one frame at the end of each swing, the clash or a new wind-up; jumped to the crossed blades at the lock; in the duel its colour switched between green and gold whenever the push direction wavered, and snapped back to white at each new round | Fades out where it is (0.15 s, `Glint.FadeOut`); glides to the crossed blades (0.12 s, `Glint.Glide`); the duel colour and size are eased (`DuelStarLook`, 0.08 s) |
| 7 | Second critical in the first one's slow-motion (finding 2; read in `TimeManager`: ending sets `Stopping` at once) | The first slow-motion was ended and the second refused ("another one runs (Stopping)"): time came back at the second fatality | `SlowMotionRules.Start`: ours is extended, in the mode it runs in |
| 8 | Slow-motion due to end while the game is paused (finding 3; the game pauses on headset removal and the pause combo, `TimeManager.Pause`) | Time scale 0 looked like someone else's slow-motion: ours was let go and ran on after the pause | `SlowMotionRules.End`: waits for the pause to end, then eases back (critical and clash) |
| 9 | The player dies with a full meter (finding 7) | Vignette, heartbeat and the ring ran on for the rest of the window over the game's death screen | `PossessedBody.AdrenalineEnds`: the meter empties and the windows close; everything fades out the usual way |
| 10 | Ring and glows when the meter fills (found by the watch) | The pulse ran on the game's clock, so it started at a random phase: the ring fell from 0.60 to 0.34 in the frame the meter filled | The pulse starts at full brightness when the meter fills (`GaugeDisplay.ReadySeconds`) |
| 12 | Heartbeat while a newly picked heartbeat loads (found by the watch, `step4d-b`) | Volume and pitch were held while the clip loaded, the fade went on underneath: 0.89 → 0.72 in one frame when it was ready | Volume and pitch follow every frame, before the clip check |
| 11 | Heartbeat build-up falling (found by the watch in the regression run) | It followed the meter at once: a magic critical 0.1 s into the window dropped it from 0.60 to 0.12 (step8), a lost clash's damage that lowered the meter from 0.12 to 0.06 (step5c) | `GaugeRule.EaseBuild`: it rises with the meter at once and falls no faster than the window's fade (0.6 s) |
| 13 | Weapon glow after a critical with the held weapon (headset 2026-12-07, 33 times) | The swing's next contact gave points while the display faded out; it took that look at once: glow 0.5 → 0 in one frame. A 40-point burst made it pop in | `GaugeDisplay`: a fade-out runs to its end with the last look, then the new look fades in; the look follows the meter over 0.25 s up, 0.6 s down |

### Evidence

- Unit tests 1069 **PASS** (88 new: `GlitchWatchTests`, `NoFlickerTests`, the gauge pulse tests). Every new rule has its
  flows covered, and the fades are checked frame by frame against the watch's own limits.
- Harness, before: the watch alone on top of a5d0577 (commit 51ce911, worktree build), `step10-a` without its
  expectations so every section runs, then `step10-b`: **22 glitches**. After: `step10-a` and `step10-b` with
  `expect-no-log glitch:` after every section: **PASS, 0 glitches** (run 20261130-100254).

| Section | Before (measured) | After |
|---|---|---|
| Meter fills | ring pops in 0 → 0.60; heartbeat 0.30 → 0.04 when the window opens; ring 0.60 → 0.34 (pulse phase) | 0 |
| *Vignette Size* 50 → 30 → 50 | vignette 1.00 → 0 for one frame, twice (snap-off and pop-in each) | 0 |
| Weapon dropped, new one taken | weapon glow 0.59 → 0, then 0 → 0.49 | 0; the hand glow ends and starts with the weapon |
| The critical | ring and weapon glow 0.49 → 0 in one frame | 0; both fade over 0.6 s |
| Double Fatality | ring pops in, heartbeat dip, ring and glow snap off; the second critical ended the slow-motion at once ("another one runs (Stopping)"): 1.21 s of slow-motion | 0; "slow-motion extended", time back to normal 3.00 s after the second critical: 4.24 s |
| 30 s of a sword fighter's stars | 3 stars 0.80 → 0 at the swing's end | 0; each fades out over 0.15 s |
| `step10-b` (vignette switched on just before the meter fills) | ring pop-in, heartbeat dip, pulse jump, ring snap-off when the window ran out | 0 |

- Films (hand and eye views, before and after) of the fill, the critical and the vignette's first show are in the run
  folders and on the evidence page.
- Regression (run 20261130-113305): `step4a`–`step4e`, `step4d-b`, `step5a`–`step5c`, `step8`, `step9` **11/11 PASS**
  on baea295. With Debug Logging on in them, the watch found three more heartbeat drops: fix 11 (step8, step5c) and one
  in `step4d-b` during the Dark Messiah style switch, 0.89 → 0.69 in a frame the watch timed at 0.001 s while the files
  were loaded (a hitch, not a state jump). The watch now judges each sample against the game time the fades really
  advanced since the last one: the delta times of every update in between (`FrameWatch.Tick`). The frame's own delta
  time undercounts when a frame was updated but not drawn (that 0.001 s); the real clock between samples, tried first,
  jitters against the updates and flagged normal fades (0.036 in "0.010 s").
- Not reached in the harness: the vignette without frames (finding 1). Switched on 0.15 s before the meter filled, its
  frames were already there in the before run too (streaks from the first frame on the film, no white); the logs do not
  show when they were built. The fix is unit-tested; the watch reports it as "shows before it is ready" if it ever
  happens in a headset log. The pause (finding 3) and the player's death (finding 7) are unit-tested only: the harness
  cannot pause the game or kill the player.

### Still open

- Audit findings 4, 5, 9, 10, 12 and 13 are side effects that do not flicker (death clips left on an NPC, kneel flags on a
  despawned NPC, Twist Disarm handlers over unload, endless burning on bystanders, the battle-cry listener, objects
  outliving the script). Finding 11 is half done: both features share `SlowMotionRules`, but each still keeps its own
  ownership flags.
- The adrenaline window counts real time, so it runs out during a pause.
- Not checked in the headset: how the fades look and feel, the glow lines against the blade and the wrist (soft edges,
  possible z-fighting), the star's glide.
- Verified after fixes 11 and 12 and the watch's update-time timing (runs 20261130-115939 and 20261130-120429):
  `step4d-b`, `step5c`, `step8`, `step10-a`, `step10-b` **5/5 PASS**, 0 glitches.

## State-change audit (2026-11-28)

A read-only audit of the game-side code (`src/DMCS/**`, with the pure rules in `src/DMCS.Core` where they decide a
transition) against the rule set "State changes without glitches or side effects". The rule file
(`D:\Modding\claude-md-state-changes.md`) was not found, so the audit used the rule summary given with the task: every
visible change happens exactly as specified and is never wrong for a frame; an explicit state machine instead of
scattered bools; prepare, then show; clean effect start and end; robust input and interruption (feature off, level
unload, player death, creature despawn); every side effect set and fully reset; VR: both eyes, no pop-in; verification
by per-frame log or frame-wise test.

Labels: **read** = seen in the code; **derived** = follows from code that was read; **guessed** = not backed (mostly
engine behaviour that was not looked up).

### Findings

1. **Vignette shown before its frames exist.**
   - Transition: adrenaline window opens while `_frames` is still null (Vignette switched on after the level loaded, so
     `Prewarm` built nothing; or style Dark Messiah while its files are still being read).
   - Rule: prepare, then show; never wrong for a frame.
   - What happens: `EnsureVignette` builds the cap (`NewCap`, a new GameObject is active at once) and only then returns
     `_frames != null`; with no frames `UpdateVignette` returns before setting `_BaseMap` or `_BaseColor`, so the active
     cap renders with the fresh material's defaults until the frames arrive (at least one frame; with Dark Messiah's
     files, as long as the install search runs).
   - Evidence: `src/DMCS/Features/AdrenalineSignals.cs:554-557`, `:598-606`, `:739-742`, `:214-217`, `:633-640`.
   - Label: derived. That the defaults are a white texture at full alpha (a white additive patch over the view) is guessed.
   - Fix: build the cap inactive and activate it only after a frame texture and the colour are set.

2. **A second critical inside a running critical slow-motion cuts the first and starts none.**
   - Transition: Double Fatality's second critical, or the kick/beheading finish, while DMCS's own slow-motion runs.
   - Rule: clean effect start and end; exactly as specified.
   - What happens: `StartTime` ends its own slow-motion (`SetSlowMotion(false, ...)` with a 0.25 s ease) and in the same
     call refuses a new one when `TimeManager.slowMotionState != Disabled`.
   - Evidence: `src/DMCS/Features/AdrenalineCritical.cs:588-598`, `:619-650`.
   - Label: derived. That the state is not yet `Disabled` right after `SetSlowMotion(false, ...)` is guessed.
   - Fix: when DMCS already owns the slow-motion, extend `_timeEndsAt` (and switch the mode if needed) instead of ending and restarting.

3. **DMCS slow-motion can be abandoned without being ended.**
   - Transition: the slow-motion's time runs out while `Time.timeScale` is not DMCS's scale (game paused, another
     effect mid-ease), or the player is dead or has no body (level unload).
   - Rule: side effects fully reset on every path, death and unload included.
   - What happens: `EndTime` clears `_timeOwned` and returns without `SetSlowMotion(false, ...)`; no later code ends it.
     `ResetAll` on level unload calls `EndTime(force: true)`, which takes the same exit when `CurrentPlayer.Body` is null.
   - Evidence: `src/DMCS/Features/AdrenalineCritical.cs:637-648`; `src/DMCS/Features/ClashOfMight.cs:696-713`;
     `src/DMCS.Core/ClashTelegraph.cs:249-250`.
   - Label: read for the code path. Whether the game resets time on pause, death or level load is guessed.
   - Fix: keep ownership until the slow-motion is really over: retry each frame, or end it when the scale matches again.

4. **Kneeling death clips swapped at the hit's start can stay on an NPC whose critical never ran.**
   - Transition: a chest-stab critical decided at `OnStart` that does not execute at `OnEnd` (two blades hit in the same
     frame and the meter is spent by the first; the `OnEnd` comes in a later frame after `PendingCritical.Clear()`; or
     the hit is ended elsewhere).
   - Rule: side effects on other objects set and fully reset.
   - What happens: `Prepare` replaces `BrainModuleDeath.stabAnimationData` and `defaultAnimationData`; they are only
     restored by `Execute`, `ChestStab` or `StopAll`. A later ordinary death of that NPC plays a kneeling clip.
   - Evidence: `src/DMCS/Features/Adrenaline.cs:386-391`, `:329`, `:416-422`;
     `src/DMCS/Features/AdrenalineCritical.cs:173-179`, `:199`, `:417`, `:421-444`, `:385-391`.
   - Label: derived. Whether `OnStart` and `OnEnd` of one hit can fall into different frames is guessed.
   - Fix: when the critical does not execute at `OnEnd` (or the pending entry expires), call `Restore(target)`.

5. **Kneel and swap state is not cleared on despawn or on a death by another cause.**
   - Transition: a kneeling NPC dies from something else, or is despawned (creatures are pooled).
   - Rule: interruption (creature despawn) and full reset.
   - What happens: `EndKneel` returns before `Release` when the creature is killed, so `brain.isIncapacitated` stays true
     and `updateTree` false. `AdrenalineCritical` has no `onCreatureDespawn` handler, unlike `ChargeStagger`,
     `DisarmStrike` and `Parry`. Until `Until` passes, `Update` keeps forcing `isPlayingDynamicAnimation` on that object,
     and `Release` runs later on whatever life the pooled creature has then.
   - Evidence: `src/DMCS/Features/AdrenalineCritical.cs:246-257`, `:366-373`; compare
     `src/DMCS/Features/ChargeStagger.cs:407-417`, `src/DMCS/Features/DisarmStrike.cs:845-860`,
     `src/DMCS/Features/Parry.cs:182-189`.
   - Label: read for the code. Whether `Creature.Load` / `Brain.Load` resets `isIncapacitated` on reuse is guessed.
   - Fix: add an `onCreatureDespawn` handler that drops `Kneeling`, `Finishers` and `Swapped` for the id, and release the brain flags on a kill too.

6. **The hand glow does not follow the weapon.**
   - Transition: grabbing or dropping a weapon while the window is open.
   - Rule: exactly as specified (tooltip: "The hand holding your weapon glows while the meter is full").
   - What happens: glows are spawned once in `Start()` for hands that hold something at that moment; a weapon taken
     later gets no glow, and a hand that lets go keeps glowing until the window closes.
   - Evidence: `src/DMCS/Features/AdrenalineSignals.cs:115`, `:368-375`, `:509-532`.
   - Label: read.
   - Fix: re-check each hand's grab in `Update` (or on `OnItemGrab`/`OnItemRelease`) and start or end that hand's glow.

7. **Nothing reacts to the player's death.**
   - Transition: the player dies while the window, an execution window, a clash lock or a slow-motion is active.
   - Rule: interruption (player death); side effects reset.
   - What happens: no feature subscribes to a kill or death event. The meter keeps ticking, and the heartbeat, haptics
     and head-locked vignette run until the window expires. A clash lock keeps the NPC's animator at speed 0 until its
     own checks end it. The slow-motion end takes the exit in finding 3.
   - Evidence: the subscriptions are `src/DMCS/DmcsScript.cs:30-31`, `src/DMCS/Features/Adrenaline.cs:290-295`,
     `src/DMCS/Features/AdrenalineMagic.cs:109-111`, `src/DMCS/Features/ClashOfMight.cs:298-299`,
     `src/DMCS/Features/DisarmStrike.cs:288-289`, `src/DMCS/Features/ChargeStagger.cs:282-283`,
     `src/DMCS/Features/Parry.cs:132-133`, `src/DMCS/Features/Finisher.cs:27`, `src/DMCS/SkillGate.cs:76`;
     `src/DMCS/Features/Adrenaline.cs:327-352`; `src/DMCS/Features/ClashOfMight.cs:830-850`.
   - Label: read (no handler exists). What the player sees and hears after death is derived; whether a dead player
     still holds the locked weapon is guessed.
   - Fix: on the player's death call `Adrenaline.ResetAll()` and `ClashOfMight.ResetAll()`, and end DMCS slow-motion explicitly.

8. **The Vignette Size slider destroys the visible cap.**
   - Transition: Vignette Size changed while the vignette shows (the harness does this in step4d).
   - Rule: never invisible for a frame; no pop-in.
   - What happens: the setter calls `Object.Destroy(_vignette)` and the next `UpdateVignette` builds a new cap. If the
     setter runs after `ScriptUpdate` in a frame, that frame renders without the vignette.
   - Evidence: `src/DMCS/Features/AdrenalineSignals.cs:162-173`, `:598-605`.
   - Label: derived. The order of option callbacks against `ScriptUpdate` and Unity's destroy timing were not checked (guessed).
   - Fix: rebuild the cap's mesh in place (or build the new cap, then destroy the old one in the same call).

9. **Twist Disarm keeps its collision handlers across level unload.**
   - Transition: level unload with the player holding a weapon.
   - Rule: event handlers unsubscribed on unload.
   - What happens: `OnLevelUnload` does not unhook Twist Disarm, so `Watched` keeps the old items, with `OnCollision`
     still on their collision handlers.
   - Evidence: `src/DMCS/DmcsScript.cs:88-98`; `src/DMCS/Features/TwistDisarm.cs:79-102`.
   - Label: read. Whether the game raises `OnItemRelease` when it despawns held items is guessed.
   - Fix: clear `Watched` and its handlers in the level-unload path.

10. **Burning without an end on bystanders.**
    - Transition: Fire magic critical with Fire Spread Heat above 0.
    - Rule: side effects on other creatures set and reset.
    - What happens: `Inflict(BurningId, Handler, float.PositiveInfinity, heat)` on the target and everyone within the
      radius. No code removes the status, also not when the feature is switched off.
    - Evidence: `src/DMCS/Features/AdrenalineMagic.cs:333`, `:337-340`.
    - Label: read. Whether the game ends burning on its own when the heat falls is guessed.
    - Fix: give bystanders a finite duration, or remove DMCS's status (by its handler) when it is meant to end.

11. **Slow-motion and signal state are scattered bools, not one state machine.**
    - Transition: every slow-motion and signal change.
    - Rule: explicit state machine.
    - What happens: two classes each own the game's single slow-motion with their own flags and different end rules,
      and nothing arbitrates between them. The signals combine `_active`, the fader level and
      `GameObject.activeSelf` to decide what shows. The meter (`AdrenalineState`) and the clash lock (`Lock`) already
      are explicit states.
    - Evidence: `src/DMCS/Features/AdrenalineCritical.cs:43-46`; `src/DMCS/Features/ClashOfMight.cs:60-61`;
      `src/DMCS/Features/AdrenalineSignals.cs:52`, `:316-324`, `:545-562`.
    - Label: read.
    - Fix: one slow-motion owner in Core (Idle / Starting / Running / Ending, with the owner and an extend rule) used by both features.

12. **Battle-cry listener unsubscribes only when it fires.**
    - Transition: each battle cry.
    - Rule: event handlers unsubscribed.
    - What happens: the lambda removes itself from `BrainModuleSpeak.OnTrySpeak` only inside its own call; if `Play`
      does not raise the event, it stays subscribed and the next cry adds another.
    - Evidence: `src/DMCS/Features/AdrenalineCritical.cs:578-585`.
    - Label: read. Whether `Play` always raises `OnTrySpeak` is guessed.
    - Fix: unsubscribe right after `Play` returns as well.

13. **Objects outlive the script.**
    - Transition: `ScriptDisable` / `ScriptUnload`.
    - Rule: side effects fully reset on disable and unload.
    - What happens: the audio hosts (`DontDestroyOnLoad`), the vignette cap, materials, textures and clips are stopped or
      hidden but never destroyed.
    - Evidence: `src/DMCS/Features/AdrenalineSignals.cs:344-366`, `:389-399`;
      `src/DMCS/Features/ClashOfMight.cs:1350-1361`; `src/DMCS/DmcsScript.cs:57-70`.
    - Label: read. Low impact: unload is rare.
    - Fix: destroy them in `ScriptUnload`.

14. **No frame-wise verification of visible state.**
    - Rule: verification via per-frame log or automated frame-wise test.
    - What happens: the signals log only their transitions, and the harness checks log lines plus screenshots taken
      0.5–1.5 s after a change. No per-frame record exists of the vignette's active state, texture or alpha, the glow
      count, the heartbeat volume, `Time.timeScale` or the glint alpha, so findings 1, 2 and 8 cannot show up in the
      current suite.
    - Evidence: `harness/step4d-adrenaline-signals.txt` (expect-log + screenshot with `wait`);
      `src/DMCS/Features/AdrenalineSignals.cs:317-324`.
    - Label: read.
    - Fix: a debug-only per-frame trace (one line per frame while anything is visible) plus a harness check that reads it.

Checked without a finding: the clash glint starts at alpha 0 and appears only through `Show`
(`ClashOfMight.cs:1402`, `Glint.Pulse(0) = 0`). The clash lock gives back the animator speed, mass and joint on every
`EndLock` path, including `ResetAll`. Charge Stagger, Disarm Strike and Parry undo their creature changes on toggle
off, level unload and despawn. `OneShotEffect` drops the loop parts of the effects it plays. The vignette and the glint
are world-space meshes, so they draw in both eyes (derived; not seen in a headset).

### Not verified

Nothing was built or run for this audit: no unit tests, no harness scenario, no game or headset session. Every finding
comes from reading the code. Not checked:
- The engine behaviours marked "guessed": `TimeManager` states after `SetSlowMotion(false)`, time scale on pause,
  death and level load, the URP Particles/Unlit material defaults, pooled creature and brain reset on reuse,
  `OnStart`/`OnEnd` frame timing, item despawn events, and when burning ends.
- Not read in full: `SkillGate.cs` (only searched for subscriptions), `HandSpeeds.cs`, `DarkMessiahAssets.cs`,
  `HitInfo.cs`, the option classes, and most of `DisarmStrike.cs` and `ChargeStagger.cs` outside their reset paths.
- Interplay with other mods that use slow-motion or the same creatures.

## Clash of Might rewrite: wind the blade, beat the arm's 90° (spec 2026-12-01, built 2026-12-02)

Nadi 2026-12-01: "ich finde wir sollten es erlauben die klinge des gegners einzukreiseln und rauszudrehen zum entwaffnen.
und auch wenn man über die 90 grad die sein arm mit klinge bieten kann dann hat man gewonnen. das erstmal nur in die specs
für morgen". For tomorrow: decide the open points below, then build.

**Built 2026-12-02 (Nadi: "1. ersetzen. 2. beide, reicht whl. 3. unterarm whl 4. er kann auch"; then "lass die waffe
massiv schwerer werden", "ohne" time limit, "einfach bauen ich teste auf windows"):**
- The push rounds are gone (`ClashRounds`, `ClashPush`, the options Min/Max/Fewer Rounds, Enemy Push, Push Dead Zone,
  Push Phase, Side Push). `ClashBind` (Core) decides the lock, no time limit.
- **Wind:** each frame the player blade's direction around the enemy blade's axis, both in the enemy weapon's own space
  (`ClashWind.Azimuth`, reference fixed at the lock), the short way round (`ClashWind.Delta`), summed with sign. |sum| ≥
  *Clash Wind Angle* (270°, either way) while the blades touch (`ClashWind.SegmentDistance` ≤ *Clash Contact Distance*
  0.1 m; a parting up to *Clash Contact Grace* 0.3 s is forgiven, a longer one starts the sum over) = wound out:
  `DisarmAlong` along the winding (square to the enemy blade), a clash win.
- **Lever:** the enemy blade's angle to its forearm (`RagdollHand.lowerArmPart` → hand), its change since the lock ≥
  *Clash Lever Angle* (90°) = won (Win Disarms: sword away, else stagger or kneel chance).
- **Enemy winds:** *Clash Enemy Wind Speed* (60°/s at difficulty 50) × `ClashStrength.Factor` (difficulty, height,
  female); every degree the player winds takes a degree off; it reaching the wind angle = lost (Lose Outcome). Seen and
  felt as a torque on the enemy's weapon around the player's blade (*Clash Enemy Wind Force* 20 N·m, scaled the same; a
  guess, whether it moves a frozen enemy's blade is not measured), haptics grow with its progress, the duel star shows
  `ClashBind.Advantage`.
- *Clash Weapon Weight* 100× (was 20×), slider up to 200×.
- Not measured: whether the frozen enemy blade can be forced 90° at all, whether the 100× blade can be circled, the
  torque's effect. Harness: `step5c` (the enemy winds the player out; at speed 0 the lock holds), `step5b`; the player's
  win needs a circling controller (no harness verb): unit tests and the headset.

**The wish.** In the lock (mode On) the fight is decided by the blades, not only by pushing forward in rounds:
1. **Wind and twist out (disarm):** with blade on blade, the player circles around the enemy's blade (the point of the
   player's blade travels around the enemy's blade, as in a fencing bind / "Winden") and turns it out of the enemy's hand.
2. **Beat the arm's 90°:** the enemy holds the bind with his arm and blade; if the player forces the enemy's blade more than
   90° away from where the enemy holds it, the enemy's arm can no longer hold it and the player has won the clash.

**What exists and is reused.**
- The lock itself (5b): frozen enemy animator, heavy player weapon, contact at the flash point.
- `ClashGeometry.ControllerTravel` (2026-11-24): controller movement since the lock, in the rig's space.
- Twist Disarm (3c): `HandSpeeds` / `RollMeter` measure the wrist's roll around the blade's own axis; `TwistRule` decides.
- `DisarmStrike.DisarmAlong`: the disarm with fling, no-regrab and stand-still; the win outcomes of 5c (kneel chance,
  stagger, `+25 ClashWin`).

**Proposed mechanics (to decide).**
- **Wind:** track the angle of the player's blade around the enemy blade's long axis while the blades touch (the contact
  point's direction from the enemy blade's axis, in the enemy blade's own space, accumulated frame by frame). A full circle
  (or *Clash Wind Angle*, a first guess 270°) within *Clash Wind Time* (first guess 1.5 s) while staying in contact = the
  enemy's blade is wound out: `DisarmAlong` along the winding direction, counted as a clash win.
- **90°:** the enemy blade's angle now against its angle at the lock, measured around the enemy's wrist (the hand bone
  holding it). Over *Clash Leverage Angle* (default 90°, as Nadi said) = won. The enemy's frozen pose resists through its
  pins; how far the blade can be pressed at all against a frozen animator is **not measured** (5c already notes that the
  frozen blade may not resist a press, the fallback being a kinematic enemy blade during the lock).
- Both run beside the push rounds (any of them can decide the lock), or replace them: **Nadi's choice** (see open points).
- Enemy strength (`ClashStrength.Factor`: difficulty, height, female) scales how much angle or circle is needed.

**Open points for Nadi.**
1. Replace the push rounds, or add wind and 90° as further ways to win next to them?
2. Wind: one full circle, or less (e.g. three quarters)? Either direction?
3. 90°: measured from the enemy's grip at the lock (as above), or from his forearm's line?
4. Does losing stay as it is (the enemy wins his rounds by pushing), or can the enemy also wind?

**Unknowns (engine, measure first).**
- Whether the frozen enemy blade resists the player's blade at all, and how its angle moves when pressed (5c: not measured).
- Whether blade-on-blade contact stays continuous while circling (the game's collision events per contact; the 20× weight).
- The contact point's stability on thin blades (katana) for the winding angle.

**Cost.** Medium: the angle trackers are new pure logic (Core, unit-tested: circle accumulation, contact gaps, direction,
the 90° measure, strength scaling); the game side reads contact points and the enemy's hand bone each frame during the lock
and reuses `DisarmAlong` and the win outcomes. Risk: the engine unknowns above (one harness probe with a frozen blade pressed
and circled answers the first two), feel in the headset. Model: Opus 5.5, high (physics interplay in the lock, new geometry,
the existing round logic to keep or replace).

## Clash bind: reachable wins (2026-12-03)

Headset report (2026-12-03): the lock comes, but neither winding 270° nor pressing the enemy's blade against his
forearm wins. Player.log 20:40–20:54 (log time), five locks, a diagnostic line every 0.1 s:

| lock | length | lines touching | wind min / max | "arm" max | blade to forearm at lock | end |
|---|---|---|---|---|---|---|
| 1 | 9.9 s | 17/98 | −166 / 17 | 39 | 69° | kick broke it |
| 2 | 5.4 s | 0/54 | −50 / 0 | 51 | 77° | lost, enemy 270° |
| 3 | 8.3 s | 77/80 | −31 / 14 | 25 | 79° | lost, enemy 271° |
| 4 | 17 s | 121/165 | −49 / 167 | 50 | 77° | let go |
| 5 | 22.7 s | 200/222 | −210 / 183 | 43 | – | enemy let go |

Causes (read in the code, backed by the log):
- **Wind out of reach.** The wind was the net azimuth of the player's blade around the frozen enemy blade. The contact
  lies on his blade, so the player's grip circles his blade at the grip-to-contact distance; past about 180° the hands
  would have to pass his blade (forearms through it). The log: 120–183° again and again (lock 4: 160°, lock 5: 159, 177,
  183°), then back; never 270°. Derived, not measured with a controller on a path.
- **A flip counted as winding.** Lock 5, t=20.15 → 20.26 s: −4° → −208° in 0.1 s while the blade passed behind his
  (2000°/s for a 100x blade). When the player's blade passes through the enemy blade's line the azimuth flips by 180° at
  once; lock 1 shows the same (−21° → −118° in 0.11 s, which also took 91° off the enemy's count).
- **Forearm press out of reach.** Leverage was |angle now − angle at lock| ≥ 90°. At the lock his blade stood 69–79° to
  his forearm, so a press against the forearm (towards 0°) could change it by 69–79° at most: never 90°.
- **The "arm" reading was not the player's.** Lock 2: the blades never touched (0.19–0.33 m), yet the reading went to
  36° in 0.4 s and stayed at 33–38° (the enemy's own wind torque or the frozen blade settling; which one is not measured).
- **~10 s locks:** the 4.5 s is only for a player who does nothing (270° at 60°/s); every degree moved, back and forth
  too, holds the enemy back. Lock 2 (no contact) ended at 5.4 s: 4.5 s plus one 43° step.

Built (the tester then said: "both, I think. When I made big moves and led his blade out it worked I think; with small
ones nothing happened"):
- **Big sweep (`ClashArc`):** the same azimuth, but a frame where the blade stands less than 0.3 (sine, about 17°) square
  to his blade counts nothing and restarts the measure, and a frame step over 60° counts nothing (a flip). *Clash Wind
  Arc* 150° (renamed from *Clash Wind Angle*, so saved 270s do not carry over; 90–270°): inside what the tester reached
  each time he swept in earnest (160–183°), well above what small moves gave (lock 3: 31° at most).
- **Small circles (`ClashCircle`):** the player blade's direction around its own running mean (0.4 s); the deviation
  turns once per circle whatever the mean's lag, so a circle counts close to 360°. Tremor under about 2° and wiggles in
  one line count nothing. *Clash Circle Angle* 360° (one circle). They count while the blades are within Contact
  Distance + 0.2 m (`CircleSlack`): his frozen blade does not follow, so a circle carries the blade off it for half the
  turn. Sweep and circles do not add up; the one nearer its target counts (simple, and no double count: a sweep in one
  plane gives no circle, unit-tested).
- **Forearm (`ClashForearmRule`):** pressed to within *Clash Forearm Angle* (25°, 0 = off) of his forearm wins, if it
  started at least 15° above that; he staggers (or kneels at Win Kneel Chance), no disarm. *Clash Lever Angle* now
  counts only opening it away from the forearm (90°, the sword flies with Win Disarms). Both judged only on frames where
  the blades touch. 25° lies below anything the reading reached on its own (77 − 51 = 26°).
- **Enemy:** wins at a fixed 270° (`ClashBindSettings.EnemyWindTarget`), so doing nothing still loses after 4.5 s at
  60°/s, whatever the player's targets. Every degree of sweep or circle holds it back (the larger of the two per frame).
- Logs: `lock t=… s: your arc …° of 150°, your circles …° of 360°, its blade …° to its forearm (…° at the lock; press to
  25°, open by 90°), the enemy wound …° of 270°, …`; wins: `… sweeping …° over its blade`, `… circling your tip …°`,
  `… pressing its blade to …° of its forearm`, `… forcing its blade open to …°`.

Tests: ClashArcTests (with lock 5's swing through the enemy blade's line rebuilt: the old sum jumps 180°, the meter
counts 0), ClashCircleTests, ClashForearmTests, ClashBindTests. Harness: step5c updated; step5d-clash-bind-wins (doing
nothing loses after ~4.5 s; a forearm probe with player-push) written, not run. The sweep and the circles need a
BasHarness verb that moves the controller along a path (proposed in step5d: `player-sweep`, `player-circle`).

Not verified: whether a frozen enemy's blade can be pressed to 25° of its forearm at all (the reading plateaued at
33–39° change, direction unknown); the ~180° reach of the sweep (derived); whether the circles' 0.2 m slack fits real
circles; the tip used for the blade segments is the furthest damager collider's bounds centre, not its end (in locks
3–5 touching read 0.04–0.05 m, so it looked close; lock 2 never touched, cause not found).

## Parry disarm grace and FSParry compatibility (built 2026-12-02)

Wish (Nadi, 2026-12-02): "es passiert zu oft dass ich gegner mit dem leichten parry blocke und diese verlieren sofort ihre waffe durch disarm", and "wir brauchen wohl nen compat mode mit dark souls parry mod".

Cause (read in the code; the headset log of that run had Debug Logging off, so no decision line confirms it): a counter parry needs only 1 m/s of the controller. It marks the enemy staggered at once (Parry's 1.5 s window, which HitInfo.IsStaggered counts). The blade contact of the block then slides on to the enemy's weapon hand: Disarm Strike's hand hit sees a staggered enemy and disarms at Disarm Chance (100 % in Nadi's save); a body hit drops at 25 %, a wrist roll counts as a twist.

Grace: every player parry (any non-quiet ParryDecision) starts a per-enemy window, Mod Menu "Disarm Grace After Parry" (Advanced, 0-1.5 s, default 0.5 s, 0 = off). Inside it DisarmRule, BodyHitDropRule and TwistRule answer ParryGrace (after the part, cooldown and speed checks, before the stagger check). A grace body hit does not raise the next chance; a grace twist starts no cooldown. The power parry's own knock-away is not affected (it is decided in the parry itself). The stagger window keeps running, so a deliberate hand strike after the grace still disarms.

FSParry compatibility (Mod Menu "FSParry Compatibility", Parry, default on): FSParry Rekindled 1.0 answers a parry with its own animation and, for that animation's first second, calls BrainModuleHitReaction.StopStagger every frame; a stagger still running after that drops its animation into a ragdoll (read in its decompiled PoseCoroutine). DMCS's counter stagger, pushed the next frame, fights it. With the compatibility on, DMCS checks in that next frame whether FSParry stamped animationLockTimestamps for this parry (the same reading as AdrenalineFsParry) and then pushes no stagger; the counter window for disarms still counts. Nadi's save has FSParry's "Use Mod" off (index 0) on 2026-12-02; with it off nothing changes.

Not tested in the headset. Unit flows: ParryGraceTests, FsParryCompatTests. Harness scenario `step6b-parry-disarm-grace` (PASS 2026-12-02 on Windows, game 1.4.0, run `20261202-184835`): grace 1.5 s refuses a hand hit and a body hit right after a counter parry, the hand hit 2 s later disarms, grace 0 disarms at once; the twist's refusal stays unit-tested only.

## Game 1.4.0: battle cry, FSParry (2026-12-02)

Steam updated Blade & Sorcery to 1.4.0.261127001 on 2026-12-02 13:29 local (Player.log "Game version"; Managed folder dated then). Engine facts in this file dated before were read in 1.3.2. DMCS, Achilles, Throat Balls and Slam Disarm compile against 1.4.0 unchanged.

Battle cry (Nadi, 2026-12-02: "der adrenaline schrei vom player kommt auch nie"). Read in 1.4.0's ThunderRoad.dll: VoiceData.Dialog no longer holds its AudioContainer from the catalog; BrainModuleSpeak.SpeakCoroutine asks for it (Dialog.LazyLoadContainer(this)) and gives it back after speaking (ReleaseAddressableAssets(this)). The player never speaks "attackmelee" through the game, so dialog.audioContainer was null and DMCS found no shout. Not confirmed by a log: Adrenaline was off in the two Debug Logging runs. Built: when the meter fills, DMCS asks for the dialog itself with its own user key, loads the clips' audio, and holds them until StopAll (BattleCryRule.AsksForShouts); a cry with no sounds yet waits for them (at most MaxWait). Log line to look for: "battle cry: the voice's attack shouts are here".

FSParry Rekindled 1.0 is broken on 1.4.0 (Nadi: the Sekiro deathblow never came). Player.log 15:14:15 and 15:14:56: System.TypeLoadException in PlayDeathblowAnimation, and in CleanupCreature on every kill and despawn (61 in one run). Cause: LockCreatureForAnimation and RestoreCreatureSprings read Ragdoll.humanoidIk (type HumanoidFullBodyIK), which 1.4.0 no longer has; every parry animation of the mod (default, stagger, deathblow) fails the same way, only its sounds and sparks still work. Not DMCS's to fix. What DMCS did wrong with it: FSParry stamps animationLockTimestamps before it fails, so the compatibility held DMCS's stagger back for an animation that never came. Now the creature must also be in FSParry's activeParryAnimations (FsParryRule.AnimationRuns); the adrenaline for its parries uses the same check.

Same log, the disarm grace of 84146e3 at work: 8 twists and 2 hand hits refused as ParryGrace right after a counter parry; power parries disarmed as before.

FSParry patched locally (Nadi, 2026-12-02: "ja patch fsparry lokal"). The mod already switches Ragdoll.ik off and on; the two extra blocks for Ragdoll.humanoidIk were removed from its DLL (14 IL instructions each, in LockCreatureForAnimation and RestoreCreatureSprings) with `D:\Modding\BasModCheck` (Mono.Cecil; `strip-field`). The original 1.0.1 DLL is kept in its `backup` folder; the patched one sits in Vortex's staging folder, so a reinstall or update in Vortex undoes it. Not for redistribution. `BasModCheck verify <Managed> <dll>...` resolves every type, method and field a mod DLL uses against the game's assemblies: before the patch it named exactly these two uses, after it none; DMCS, Achilles, Throat Balls and Slam Disarm as deployed resolve fully against 1.4.0. It also named HJ_Ethnicity and HJ_SheathFramework (Common.get_IsAndroid, gone in 1.4.0; Player.log shows the same MissingMethodException in their ScriptLoaded). Not seen in the headset yet: FSParry's animations on 1.4.0.

## Harness suite on Windows, game 1.4.0 (2026-12-02)

First full run of the 24 scenarios through BasHarness's Windows runner, DMCS 4c70464, runs `20261202-183912`, `-184409`, `-184835` and repeats up to `-190114`.

- 20 of 24 pass at the first go, among them every adrenaline scenario adapted to the defaults of 2026-12-01 and the new `step6b`.
- `step8-adrenaline-magic`: failed on a stale default (spells count as an ordinary critical since 2026-12-01, so the fireball of the element-off case killed the NPC); the scenario now switches *Critical Thrown And Spells* off and passes.
- `step5c-clash-fight`: failed once (the third NPC did not attack within 30 s, the other two took the turns), passed on the repeat. The AI's choice, not the mod.
- `step3c-twist-disarm`, **cause found and fixed 2026-12-03 on Linux (game 1.4.0 there too, so the game update, not Windows):** with 1.4.0 the player's blade already touches the NPC's while it is brought beside it (roll 0°/s, "TooSlow"), and the twist then comes in the same contact. DMCS judged only a new collision, so a twist inside a running contact was never judged: a real gap against the spec's "bind, then twist counts", in the headset too. Now a contact that was only too slow (or inside the parry grace) is judged again every frame until the game's `OnCollisionStopEvent` (at most `TwistSettings.BindMaxSeconds`, 3 s; `TwistRule.KeepsJudging`, `BindStillJudged`). Section 2 of `step3c` marks before the approach, as the bind logs its "too slow" there. Before the fix: (the player's blade touches the NPC's during the approach of `player-strike-weapon`). Passed on Linux with game 1.3.2; whether Windows or 1.4.0 changed it is not separated.
- `step3-disarm-strike`: 1 pass in 3 (once the run-up ran into the NPC, 2.05 instead of 6 m/s; once the disarmed NPC drew its buckler before `holding false` was read).
- Seen in `step8`, **fixed 2026-12-03** (`MagicRule.ImpactCounts`: the window is now game time, so the slow-motion stretches it with the flight; `step8` PASS on Linux, game 1.4.0): the telekinesis throw's impact window (*Magic Telekinesis Impact Time*, 3 s) runs in real time while the critical's Hyperfocus slows the world to 0.1x for 3 s. The impact came 1.58, 2.51 and 2.51 s after the throw and once not within the window (Linux, 1.3.2: 0.75 s). In the headset a thrown enemy can still be in the air when the window closes.

## Clash: enemy both hands in the lock, blade no longer let behind (2026-12-04)

Nadi, 2026-12-04: the enemy should take its sword in both hands for the clash; after the probe "ja bau nur im lock".
Also: "es passiert oft das meine klinge beim lock hinter seiner ist ... erstmal einmal herum" ("fix das auch").

**Both hands (Clash Enemy Both Hands, on; Advanced: Hand Spacing 0.09 m, Grip Blend 0.15 s).** Read in 1.4.0's
ThunderRoad.dll: an NPC holding one item in both hands gets its second hand by IK only (Handle.OnGrab,
GripInfo.Type.IKOnly). DMCS does the same without a grab (a grab changes the held items, and BrainModuleStance then
picks the dual-wield stance for a one-handed sword in both hands). The game has no two-handed stance (catalog 1.4.0:
1h, dual wield, shield; greatswords use the 1h one), and one-handed swords have a point handle (axis length 0), so the
second hand goes one Hand Spacing behind the main hand, onto the pommel. Measured, Windows harness `step5e`:
- limb IK only: the handle sat 0.55-0.86 m from the free shoulder, the arm is 0.49 m: hand 0.06-0.37 m off.
- full-body IK (arm mapping raised from the game's 0, main hand pinned to its animated place before each pass), the off
  arm passing through the sword and the main arm, fingers on the ragdoll's posed fingers: in a lock 1-8 cm from the
  handle, chest turned 0-38°; in a swing 13-42 cm (the hand's physics trails its bone). Stiffer arm pins (6x) made the
  swing worse (37-42 cm) and were dropped. So: only in the lock.

**Blade behind at the lock.** Headset log 2026-12-03 (9 locks): in 5 the blade went "behind" 0.08-0.3 s into the lock
at 2-4 cm, mostly while the blades still touched; Keeps Blade In Front then switched the collision off and the
follow-through carried the blade 14-26 cm (once 48 cm) behind his, where the player had to bring it round again. Two
changes: the weapons pass through each other only while the blades do not touch (`ClashFront.LetsThrough`), and the
player's weapon uses speculative continuous collision during the lock (a held weapon is Discrete, the game's
`collisionDetection.grabbed`; at 1-4 m/s it moves several cm per physics step, more than a blade is thick). Derived,
not measured: the harness's block has no physical contact, so neither change can be seen there. Headset.

**Grip pace (Nadi, 2026-12-04: "flickert seine hand hin oder kommt die im realistischen tempo").** At 0.15 s the hand
covered about half a metre in at most 0.25 s, and the fingers closed in one frame (the finger meshes were switched from
the animation's bones to the ragdoll's posed ones). Now: Grip Blend 0.35 s, eased (smoothstep); the finger meshes stay on
the animation's bones and are blended bone by bone towards the posed grip (at 0 exactly the empty hand's fingers); the
main hand's pin is fully on while the grip is on (blended with it, the sword moved up to 9 cm mid-reach); the grip point
rides on the main hand's animated bone (on the sword it moved only in physics steps and the body jittered while the
enemy moved again after the lock). Debug Logging writes a `grip frame` line per frame of both blends, read in Update
(the drawn pose). Windows harness `step5e`, run `20261204-130658`, headless (about 400 fps, physics steps between):
reach: hand 0.43 -> 0.08 m, at most 2.3 cm a frame; fingers 0 -> 59°, at most 1.8° a frame; main hand 0 cm off its swing.
let go (the enemy moves again): fingers at most 3.6° a frame; the IK's body turn changes up to 6.3° a frame (17.6° with
the point on the sword). Open: whether that last jitter is seen in the headset at 90 fps.

## Fatality not lost, Swing End Disarm (2026-12-04)

Nadi after the headset run of 2026-12-04: "paar mal habe ich npcs dismembered mit vollem adrenaline und es triggerte nicht
als fatality sodass ich dann noch paar s adrenaline hatte bis es auslief", and a new disarm: "wenn ein gegner einen großen
schwung beendet hat oder am ende des schwungs ist und noch am halten des end schwungs ist, kann ich die klinge aus der hand
schlagen mit genug schwung sagen wir 3 m/s. das soll nur bei großen gegner schwüngen sein. default an".

### Two causes of the lost fatality (read in the play log, reproduced in the harness)

- **A kneeling enemy held it.** A kneel spends the meter on that enemy (`CheckKneel`: `Meter.Consume`). A hard hit on
  another enemy then found no full meter: plain hit, `+5 Hit 5/100`, while the signals ran on until the kneeling one
  stood up (`HasExecutionWindow`). Play log 13:10:35: HumanFemale66 killed with a shoulder cut while HumanMale61 knelt,
  signals off 2 s later at "not executed and stands up"; also 13:11:08-12. Now `CriticalRule.Fund`: the full meter, else
  the fatality a kneeling enemy holds. A hard hit on another enemy takes it (`AdrenalineCritical.HandOverKneel`), and
  the kneeling one ends its kneel as if its time ran out (gets up, or dies by Kneel Death Chance).
- **A slash that sank into the torso was a chest stab.** `IsChestStab` took any penetration; the game gives a biting
  slash one too (`Damager`: a Slash damager may set `Penetration.Skewer`). Play log 13:10:20: a 16.9 m/s torso slash,
  "chest-stab fatality: kneels", no slow motion, no throw, signals 5 s waiting for a kick. Now a stab is a Pierce hit
  only (`CriticalRule.IsStab`), for the chest stab and for the execution of a kneeling enemy.
- Harness `step4c-c-fatality-not-lost.txt` (BasHarness `hit-npc` got `penetration=`). Red on the old build
  (20261204-142533: the cut on the second enemy gave `+50 Hit (HumanMale1): 50/100`, no CRITICAL, signals off only at
  the kneel's end 10 s later; 20261204-142616: Slash with `penetration=Skewer` on the torso, "chest-stab fatality",
  no slow motion).

### Swing End Disarm

- `SwingEndTracker` follows each NPC's melee attack events (BrainModuleMelee: WindUp, Attack at the strike's start,
  FollowThrough at the peak, End; Cancel or End without FollowThrough when it stopped early). A combo raises End twice
  (SwingCombo, 0.26 s apart): the hold counts from the last. A follow-through without End closes after 2 s (guard).
- Wide, not big: the first build took Clash of Might's big swing (wind-up ≥ 0.45 s, the flashing ones). Nadi: "es gibt
  auch schwünge ohne stern die weit sind". Now the width is measured: the widest angle the blade (handle → furthest
  damager, in the NPC's own frame) reaches from where it pointed at the strike's start, sampled each frame from Attack to
  the hold's end. A first try summed the frame-to-frame angles: 250-890°, wobble and the way back included; dropped.
- Measured (harness probe 2026-12-04, sword NPC, 3 min, 48 swings): LungeSwingTopToLeft 162-172°, LungeSwingTopToRight
  124-133°, SwingCombo 132-178°, SwingLeftToRightStep 146-148° (wind-up 0.34 s, no flash), SwingRightToLeftStep 120-127°
  (0.37 s, no flash). Swing End Min Arc 100° takes all of them; no thrust came, other weapons are not measured. With the
  one-handed sword, every swing the game has is wide; only pokes are left out.
- Open from the follow-through until Swing End Hold (0.5 s, a guess) after End. A contact of the player's held weapon on
  that enemy's weapon at Swing End Min Speed (3 m/s) or more disarms, no stagger, no chance (`SwingEndRule`). Judged first
  in TwistDisarm's contact handler; any other outcome leaves the contact to Blade Hit and Twist. Same guards: shields,
  the Clash of Might lock (refused while locked; a locked swing is forgotten), dead enemy, contact cooldown.
- Clash of Might and Swing End do not meet on one swing: the clash catches the swing at its flash, before the strike
  lands; a lock freezes the NPC (animator speed 0) and its swing is dropped from the tracker. Swing End only opens after
  the peak of a swing that was not locked.
- Part of Disarm Strike: All Disarms and Disarm Needs Skill (default off) gate it; the skill's text names it.
- Power Parry's and Clash Win's disarms stay in their own features and skills.
- Harness `step3h-swing-end-disarm.txt`: a dummy with a sword and the game's attack events (npc-attack) for a
  deterministic strike (a real NPC's moving blade was missed twice by the harness strike: the contact came after a combo's
  second End, which then still closed the swing; fixed); a real NPC for the width.

## Overswing (2026-12-05)

Designed with the user the same day (spec section 9 in AGENTS.md). Built:

- `DMCS.Core/Overswing.cs`: `OverswingSettings` (names, ranges, defaults), `OverswingRule` (`Decide`, `IsQuiet`, `Blade`
  for the roll against Swing End Disarm, `Drops`, `ThrowSpeed`), `SwingPull` (the fastest sideways tip velocity).
  Unit tests: `OverswingTests` (37 cases: refusal order, the angle edge incl. 180°, quiet refusals, every blade outcome,
  drop roll, throw speed and its cap, pull measured or not, defaults).
- `SwingEndDisarm` keeps, per swing from its strike to the next wind-up, who swings, with what and its `SwingPull`
  (fed each frame from the tip's world motion while the swing is sampled); `InWindow(enemy, hold)`, `OpenSwings`,
  `Pull` (the enemy's level facing when the tip barely moved sideways, below 0.5 m/s) and `Weapon`. The "ends a swing"
  log line now says where the swing pulls: degrees from the enemy's facing (+ right) and the tip's speed.
- `Features/Overswing.cs`: the blade way is judged in `TwistDisarm.HandleSwingEnd` beside Swing End Disarm, with the
  player's blade's own velocity at the contact just before the impact (`CollisionHandler.CalculateLastPointVelocity`;
  `impactVelocity` is the difference of both bodies' velocities, read in the game code). A shield on an enemy's body
  comes through `TwistDisarm.OnCollision` (the player's held items' collision events). Hand push and pull are polled each
  frame while a window is open: a hand holding one of the enemy's parts (`HandleRagdoll`) pulls, a palm within 0.12 m
  of one of its body colliders pushes; the hand's `physicBody.velocity` is the move. Polled, because the game raises no
  collision event for a player hand slower than `Ragdoll.collisionMinVelocity` (2 m/s;
  `CollisionHandler.IsRagdollNotMinimumVelocityForHit`). The fall is `AdrenalineCritical.Fling` (destabilize, every part
  `VelocityChange` along the pull); the drop goes through `DisarmStrike.DisarmAlong`.
- Menu: its own tab Overswing (category order 8; Skill Tree moved to 9, Advanced to 10, which changes only the tab
  order: options are saved by name), four fine-tuning values in Advanced; skill `DMCS_Overswing` (tier 2, icon
  `Wrestler`, the game's Body tree icon of that name, read in its catalog `bas.jsondb`), *Overswing Needs Skill*.
- Harness: `step3i-overswing` written (push, push against the swing, window over, pull, blade, roll to the disarm,
  feature off) and lines added to `step7-skill-tree` and `step3h-b-swing-widths`; **not run** (the user tests in the
  headset directly, no B&S runs on 2026-12-05).

Not verified: everything in the game. Guessed: the speeds (3 m/s blade, 2 m/s hand), the 45° angle, the 1 s window, the
throw strength (1×, at most 5 m/s), the touch reach (0.12 m), and whether the tip's fastest sideways motion is the way a
swing pulls (`step3h-b` would measure it on real swings).

### Headset 2026-12-05: a topple, not a catapult

The user reached it once at the blade: "der gegner wurde zu sehr katapultiert, es soll eher ein aus balance kommen sein
statt ein starker stubser". The play log (Player.log 13:16-13:35) has five throws, every part of the body given the
player's speed at 1x, at most 5 m/s:

| Way | Player's move | Off the swing | Body pushed at |
|---|---|---|---|
| blade | 5.92 m/s | 34° | 5.0 m/s |
| blade | 4.38 m/s | 35° | 4.4 m/s |
| blade | 27.66 m/s | 39° | 5.0 m/s |
| push, right hand | 2.56 m/s | 14° | 2.6 m/s |
| push, left hand | 3.30 m/s | 38° | 3.3 m/s |

Cause: the whole body got that speed, feet included, so it flew as one piece. Now only the upper body (torso, neck,
head, arms, hands; `OverswingRule.Topples`) is pushed, at 0.3x the player's speed, at most 2 m/s: the same five would be
1.8 / 1.3 / 2.0 / 0.8 / 1.0 m/s, and the feet stay, so it topples over them. Both options were renamed
(*Overswing Fall Strength*, *Overswing Max Fall Speed*) so the first build's saved 1x / 5 m/s do not carry over.
0.3 and 2 m/s are guesses for the next headset round; not run in the harness (no B&S runs that day).

The same log, for how often each way came up: 84 wide swing ends, 9 Swing End Disarms, 5 throws; 57 blade contacts
refused: 34 NotInWindow (the blade met outside the swing's end, mostly a block during the strike), 18 OffDirection with the player's blade 85-166°
off the swing (hitting into the swing, not along it), 5 TooSlow.

### Harness 2026-12-05: the topple did not last, now it does

The user had "kaum bemerkt" the gentle topple. step3i's first Windows run (B&S runs allowed again) showed why: the dummy
was pushed (0.8 m/s on the upper body) and was standing again 1.3 s later. The game stands a destabilized creature up
once its root moved slower than 1 m/s near the ground for 0.5-2 s (`Creature.UpdateFall`, `BrainModuleHitReaction.OnCycle`,
`groundStabilizationMinDuration` 0.5 or 2 in the catalog). A debug follow-up now logs, 1.5 s after each topple, how low
the head came and how far it moved along the swing. The probe `step3i-b-topple-speeds` (a dummy shoved from behind,
upper-body push stepped up) and step3i:

| Upper body pushed at | Head (from about 1.43 m) down to | Along the swing | To its side |
|---|---|---|---|
| 0.8-1.0 m/s | 0.77 m once (only sagged), 0.11-0.14 m otherwise | -0.04 to 1.30 m | up to 1.32 m |
| 1.5 m/s | 0.11-0.14 m | 1.2-1.7 m | 0.15-1.25 m |
| 2.0-2.8 m/s | 0.11-0.14 m | 1.8-2.0 m | 0.16-0.54 m |

Changes: `Overswing Min Fall Speed` 1.5 m/s (the push is at least that); `Overswing Down Time` 2 s
(`Brain.AddNoStandUpModifier`, released after it, on death or with the feature off); the hand's move for a push or a
pull is the controller's world velocity (`HandSpeeds.WorldVelocity`; a hand holding an enemy's arm lags: the controller
at 3 m/s, the held arm at most 1.9 m/s); the swing's pull is read only while it moves (`SwingEndTracker.IsSwinging`: in
one run a shove against the swing moved the dummy's blade in the hold, re-aimed the pull and threw it).

Runs (Windows, 2026-12-05, `artifacts/harness/20261205-2128*` to `2132*`): step3i (push, push against the swing, window
over, pull, feature off) PASS; step3i-c (blade hit rolled against Swing End Disarm, Chance 0: "rolled 86 (overswing
below 0)", disarm) PASS; step3i-d (blade hit throws) PASS; step7 and step3h-b PASS. The blade strike is physics: the
second strike of a run missed the blade in 4 of 4 runs, so each blade scenario has one strike. Film: step3i's
`push.mp4` (the dummy shoved from behind falls on its face and stays down). The fall goes partly sideways (up to 1.3 m
to the side at 1.5 m/s); not changed.

### Harness 2026-12-06: the swing's direction is its sword hand's path

The first full suite run since 2026-12-02 (Windows, game 1.4.0, DMCS cea3f12) gave the pulls of 56 real swings in the logs
of 2026-12-05: the blade tip's fastest sideways moment (`SwingPull` until then) pointed up to 160° apart for the same
attack (LungeSwingTopToRight -6° and 151-162°, SwingLeftToRightLight 33° and 164-175°). The fastest moment is sometimes
in the strike, sometimes in the follow-through, where the tip sweeps round behind the body. With the 45° Overswing Max
Angle, the same swing then wanted a push forward one time and backwards the next.

A probe (`step3h-b` for 150 s, 38 swings of a sword NPC, run `20261206-084751` in a worktree) logged three candidates per
swing, degrees from the NPC's facing (+ right):

| Attack | Swings | Tip's fastest sideways moment | Tip's path | Sword hand's path |
|---|---|---|---|---|
| LungeSwingTopToLeft | 7 | -14 to -17° | -39 to -44° | -38 to -43° |
| LungeSwingTopToRight | 7 | -5 to 7° | 10 to 18° | 22 to 30° |
| SwingLeftToRightStep | 6 | -22, -18, 114 to 118° | 29 to 32° | 37 to 41° |
| SwingRightToLeftStep | 14 | -33 to -47, -100 to -133° | -37 to -64° | -63 to -79° |
| SwingCombo | 7 | 1 to 12°, -151, -152° | 40 to 69°, once -5° | 61 to 77°, once -5° |

The sword hand's path (level, from the strike's start to where the swing took it, read while it moves) varies 4-16° per
attack and points the way the attack is named (LeftToRight right, RightToLeft left); the tip's path 3-27°. Now
`SwingPull` is the hand's path; under 0.2 m (`OverswingSettings.MinPullLength`; real swings moved it 0.32-1.19 m) the
enemy's facing stands in, as before for a standing dummy. The log line says "its hand moved N m" instead of the tip's
speed. The one combo at -5° (1.15 m) is likely the path over both of its strikes; not checked. The NPC turned at most 7°
during a swing.

## Harness suite on Windows, 2026-12-06

The user's release ("harness go"), the first full run since 2026-12-02: DMCS cea3f12, 37 scenarios in seven blocks beside
other sessions' headless Oblivion and Blacklist runs (neither measured timing). 31 passed at the first go; `step3c`, which
failed 5 of 5 on 2026-12-02, passed. The six failures:

| Scenario | Cause | Now |
|---|---|---|
| `step5e` | **DMCS bug:** Swing End Disarm disarmed an NPC whose blade ran into the player's still sword after the swing's end: `hand 0.00 m/s`, then `disarmed HumanMale0 (swing end, hit 18.39 m/s)`. The rule took `impactVelocity`, the difference of both bodies' velocities, so the NPC's own swing counted. | The player's blade's own velocity at the contact (`HitInfo.OwnVelocity`, `CollisionHandler.CalculateLastPointVelocity`, as Overswing's blade way). Rerun `-091416`: the same contact logs `no swing end disarm, TooSlow (your blade 0.00 m/s (min 3.0), impact 15.42 m/s)`; PASS. A still dummy's blade: `your blade 4.81 m/s, impact 4.79 m/s` (`step3h`). |
| `step3i-overswing` | Section 1's push left no Overswing line while the dummy fell (its film shows the shove). Not reproduced: 8 of 8 pushes of a probe and 7 of 7 later section-1 pushes threw. Guessed: the palm-only touch came after the game's own reaction to the fingers' contact; the probe's "already falling" line never came. | Overswing now logs a touch too slow and one on an enemy already falling ("standing N s before"), so the next such run tells which. Section 4's harness grab of the dummy's arm failed in 2 of 7 runs ("grabbed in the call True, holds now nothing"); DMCS releases no player grab and logs nothing between. Open. |
| `step10-b` | Scenario: checks what `step10-a` saved, but BasHarness resets the options before every scenario since 2026-12-04 (538c212). | `# harness: keep-options`; PASS. |
| `step4c-b` | Scenario: waited for a Debug line (`KneelingLoop loaded`) before it switched Debug Logging on, which the same reset now leaves off. Then section 5's first hit killed its enemy: section 4's kneeling enemy still held the fatality, which a hard hit on another enemy takes since 2026-12-04 (`CriticalRule.Fund`). | The load line is Info (once a session); section 4 executes its kneeling enemy; PASS. |
| `step8` | Scenario: section 6's fireball, 0.3 s after section 5's hit the same NPC, hit nothing (likely moved by that impact). | Section 6 spawns its own NPC; PASS. |
| `step3-disarm-strike` | Harness: the hand hit did no damage (health 46.8 -> 46.8), so nothing was judged; known from 2026-12-02. | PASS on the rerun. |

The swing's pull: see "Harness 2026-12-06: the swing's direction is its sword hand's path" above. The rerun of
`step3h-b` on the merged build gave the same per attack (LungeSwingTopToLeft -39 to -42°, LungeSwingTopToRight 26-29°,
SwingLeftToRightStep 31-37°, SwingRightToLeftStep -71 to -78°, SwingCombo 64-70°).

Not verified: how many of the nine Swing End Disarms of the headset run of 2026-12-05 were the NPC's own swing (that log
has the impact speed only).


## Headset log 2026-12-07

Source: `Player.log` of the Windows run 2026-12-07 12:00-12:40 UTC (DMCS 7609bb9, the user's full mod list).

| Feature | Measured |
|---|---|
| Overswing | 1 throw (a push, 2.02 m/s, 28° off the swing: head 1.42 -> 0.11 m in 1.5 s, 1.65 m along the swing). 113 refusals: 90 blade contacts outside the window, 12 blade contacts in the window 51-149° off the swing, 13 in a blade lock, 3 slow pushes, 1 push on an enemy already falling (new diagnostic line). |
| Swing End Disarm | 12 disarms (own blade 3.01-13.07 m/s). 12 refusals `TooSlow` with own blade 0.22-2.96 m/s at impacts of 1.8-18.8 m/s: the rule before b8ce3ff (impact speed) would have counted those. |
| Clash | 8 locks: 7 won by winding (150-157° sweeps, one 364° circle), 1 broken (the enemy let go). Each lock had the blade let behind and back in front at least once. 45 "both hands" lines. |
| Fatality | 34 criticals, 25 executions, 9 chest-stab fatalities, 20 ground finishers. 4 times a kneeling enemy's fatality went to the enemy struck instead (6a1a107); that enemy stood up. |
| Frame watch | 33 `weapon glow right snaps off`, 3 `pops in`, 8 `surrender snap` (head 5-11 cm in one frame when giving up). |

### The weapon glow snapped off at the critical

Every snap-off followed a critical with the held weapon while the display was on (none after a body critical, none
when the display had already faded): the critical spent the meter, and a later contact of the same swing gave points
0.01-0.05 s after it (`+5 Hit (HumanMale22): 5/100` 0.024 s after the critical; once the charge stagger's gain landed in
the critical's own frame). `GaugeDisplay` took the new look at once while it was still fading out, so the glow
(`GlowLevel(look)`) fell from about 0.5 to 0 in one frame. Harness `step10-a` did not see it: its critical is a body
hit and nothing follows it. The 3 pop-ins: a charge stagger with its hits added 40 points in one frame (glow 0.004 ->
0.196).

Fix: a fade-out of the display runs to its end with the last look, also when the meter was spent and filled again
before the display's next update (ready -> not ready); then the new look fades in. While shown, the look follows the
meter no faster than the display fades (up over 0.25 s, down over 0.6 s for the whole height). Unit tests: 7 red before
(among them a frame-by-frame replay of critical, +5 two frames later and +40 at frame 60 against the watch's limits),
1472 **PASS** after. Harness: `step10-a` section 5b: a critical, then a second enemy spawned and hit within the fade
(a dead enemy gives no points since the change below).

| Run | Code | 5b | Log |
|---|---|---|---|
| `20261207-142019-worktree-red` | 0620180 (before the fix) | **FAIL** | critical 13:20:53.657, `+25 Hit (HumanMale4)` 0.41 s later, `glitch: weapon glow right snaps off (0.141 -> 0.016 in 0.011 s)` |
| `20261207-142108` | this change | **PASS** | critical 13:21:39.998, `+25` 0.40 s later; the full display fades out to its end (`display off` 0.61 s after the critical), the new look fades in 9 ms later; no glitch line in any of the 14 scenarios |

Films of 5b, red and green (hand, first person, slowed): `step10a-critical-gain*` in both run folders.

### Meter points once per strike, none from a body (user 2026-12-07: "adrenalin einmal pro schlag ja")

Found: `Creature.Damage` raises one hit per contact and a swing touches several times (known since 2026-11-28; the
critical got `CriticalArming`, the gains did not). The charge stagger knocked the same enemy down again on each
contact: 27 first knock-downs, 56 repeats within 3 s (most 1-40 ms apart), each +15; one run-in filled the meter from
3 to 100. At least 155 of the 971 hit gains were on an enemy DMCS had already logged as killed or finished (lower
bound: other deaths are not logged by name; 306 fell in the same millisecond as a Throat Balls `TargetDead` skip). The
meter filled 52 times in 40 minutes. Replay of the run's gains with the rule below: 7240 -> 3110 points (43%); hits
4855 -> 1385, charge staggers 1035 -> 375. The gain values stay as they are (the user's choice).

Built:
- `StrikeChain` (Core): per enemy, a contact under 0.25 s (`Gap`) after the last marked one continues the strike; each
  mark moves the chain on, so a grinding blade stays one strike. Real time (`Time.unscaledTime`): in Hyperfocus the
  player keeps full speed while game time runs at a tenth. Old marks are pruned above 32 enemies.
- Hit gains: `AdrenalineSources.JudgeHit` -> `Counts`, `SameStrike` or `TargetDead`; every contact on a living enemy
  marks. Log: `no points for the hit on <name>: same strike` / `: it is dead`. The killing blow raised no hit end
  before either (`Creature.Damage` returns after `Kill` without `OnEnd`), so it still gives nothing. Finishers,
  executions and the critical are judged before the gain and are unchanged.
- Charge Stagger: `ChargeDecision.SameStrike`, judged right after `TargetDead` (before speed and chance), so a slow
  contact of that strike still belongs to it. The chain marks only contacts of a strike that staggered: a first contact
  that was too slow does not stop a faster one of the same swing. Log: `no stagger on <name>: SameStrike (...)`.
- Scenarios: hits meant as separate strikes were 0.12-0.15 s apart (one `hit-npc` step); 27 adjacent pairs in step4*
  and step8 got `wait 0.3`, `step4a` section 3 one more after the disarm's hand hit. In `step2` the player now stops
  before the extra 0.25 s of sections 4 and 7c (the sprint still counts inside the 0.5 s speed window): with the run
  going on, the player drifted about 4 m and ran into the arena's wall in section 8b (speed 0.00 for 5 s). New:
  `step4a` 1b (two contacts -> one gain, a third after 0.3 s -> another) and 6 (a dead enemy gives nothing), `step2`
  section 4's second contact 0.12 s after the knock-down (`SameStrike`, no second knock-down).
- Unit tests: 21 new (`StrikeChainTests`, `HitGainTests`, three Charge Stagger decisions); 1493 **PASS**.
- Harness (Windows, game 1.4.x, beside OBVR's Oblivion runs, no timing measured): `20261207-142108` 12 of 14 **PASS**
  (`step10-a`, `step10-b`, `step4b`, `step4c`, `step4c-b`, `step4c-c`, `step4d`, `step4d-b`, `step4e`, `step5c`,
  `step8`, `step9`); `step4a` and `step2` failed on the scenario timing above and **PASS** after it (`20261207-143526`).
  Logged: `no points for the hit on HumanMale0: same strike` (18 times over the runs), `no stagger on HumanMale0:
  SameStrike (PlayerBody, run 6.02 m/s ...)`.

### Found, not changed

- **Game exception, not DMCS:** 532 `NullReferenceException` in `Damager.UpdatePenetration` -> `Utils.IsInside(BoxCollider)`:
  a penetration into a collider group holding a destroyed `BoxCollider` (657 in the 2026-12-05 log, none in any
  harness run, which loads DMCS alone). DMCS, Throat Balls and Achilles create no `BoxCollider` (their debug markers are
  spheres). The one `FATAL` line is QuickSwings (`WeightLess/Class1.cs:87`).

## Clash: push through, wound out to the end (2026-12-07)

Nadi, headset 2026-12-07: "da zum gegner durchdrücken geht nicht wie erwartet. hätte gedacht er lässt los wenn ich über
sein handgelenk drücke oder spätestens in seinen körper hinein. ... und ihm die waffe rausdrehen das ging aber beim letzten
try gings sie zu früh schon weg"; later "hab einfach durchgedrückt einmal bis in seinem Körper rein ... Stattdessen spazzed
es out"; build: "ja bau beides". No harness ("keine harness runs ich teste selber").

**Read in that day's log (8 locks, a diagnostic line every 0.1 s).**
- The hold does not keep the blade at the lock point: the blades went up to 0.38 m apart; the blade 0.27-0.31 m behind his
  (locks 1-3). Pushing through: lock 1, 12:23:05, HumanFemale66: 25 cm apart at 0.42 s, behind at 0.62 s and let through,
  back in front 0.73 s (collision on), let through again 0.88 s, 17-27 cm behind 1.03-1.25 s, then `Broken: the enemy let
  go of its weapon` at 1.35 s: no winner, no cue. Derived, not measured: each time the collision came back while the
  blades still crossed further along, the physics threw them apart; his sword fell out of his hand.
- The forearm press never fired: closest 29° of the 25° needed (lock 5).
- The wound-out sword went in the frame the sweep crossed 150°, mid-sweep (lock 8: 86° at 1.91 s, 108° at 2.02 s, 157° at
  2.10 s), and stayed rigid until then.

**Built.**
- `ClashPushThrough` (Core): arms 0.5 s into the lock once the blade is on its own side (not behind by more than 2 cm), so
  the swing that locked the blades does not count (2026-12-03: 14-48 cm behind within 0.3 s; lock 2 above: 31 cm at
  0.11 s). When it arms, the plane of his blade is fixed in the world (`_pushPoint`, `_pushNormal`); the depth is the
  player's blade past that plane towards his body, the same whether his blade gave way or the weapons passed through each
  other. *Clash Push Through* (0.15 m, 0-0.4, 0 = off; Clash of Might tab) past it wins (`ClashBindStep.PushedThrough`);
  so does the locked weapon touching his hand, arm or body once armed (`OnCreatureHit`, before the interrupt rule). The
  win disarms like a wound-out sword (All Disarms on), flung away from the player, log `pushing your blade x m through its
  blade` / `on into its <part>`, outcome `it lets go of its sword`. Lock diagnostic: `push x m of 0.15` or `not armed`.
  A 150° sweep ends 4-9 cm past his blade, below 0.15 m.
- *Clash Forearm Angle* removed (its option saved index 5 = 25° in the user's Options.opt would have kept it on); the
  bind gets press 0. `ClashForearmRule`'s press branch stays in Core, unused.
- `ClashFront.CollidesAgain`: the weapons collide again only when the blade is back in front and the blades are more than
  3 cm apart (before: 1 cm in front was enough).
- `ClashWindOut` (Core) and the carry (*Clash Wind Out To The End*, Advanced, on): at the winding target the lock is won
  (cue, Clash Win adrenaline), his sword leaves his hand without a fling (`DisarmStrike.DisarmAlong(..., fling: false)`),
  a `FixedJoint` puts it on the player's blade, the two swords pass through each other. It flies (`FlingForce` along its
  last way while the sweep was fast, else along the winding) when the blade's direction turns slower than 45°/s for 0.1 s,
  or 1 s after the win; it drops if the player lets go or someone takes it. The swords collide again 0.5 s later. Logs:
  `its sword leaves its hand and comes along on your blade until your sweep stops`, `<name>'s sword flies off (your sweep
  stopped) t s after the win, x° further`. Off: the sword flies at the target as before. Not built: his wrist turning
  with the winding before the target (a turn of his hand by IK would snap back when the sword leaves it).

**Tests.** Unit: `ClashPushThroughTests`, `ClashFrontCollidesAgainTests`, `ClashWindOutTests` (22 new); 1515 **PASS**.
Option metadata tests follow the new options. Harness scenarios `step5c`, `step5d` follow the renamed option and log
text; not run (user's decision). **Not verified:** everything in the game: whether a push reaches 0.15 m past the fixed
plane in practice, whether a sweep grazing his hand ends the lock early (the body-contact rule fires on any part once
armed), how the carried sword looks and flies, whether the joint jolts the player's weapon.

### Second round, same day: too short, won too fast

Nadi: "viel zu kurz und zu schnell gewonnen die ersten clashs. die letzten 2-3 waren ok aber ei auch zu kurz" (DMCS db51a72,
Player.log 14:52-16:06 UTC). 11 locks, all won:

| Won by | Locks | Seconds into the lock |
|---|---|---|
| Push through | 8 | 0.65, 0.66, 0.69, 1.42, 1.71, 1.72, 2.75, 3.21 |
| Wound out (sweep 152°, circles 363° and 374°) | 3 | 1.83, 2.03, 3.05; each sword rode 1.01 s on the blade (time up, 177-289° further: the sweep never stopped) |

The three wins at 0.65-0.69 s: it armed at 0.50 s while the blades still jumped (2-12 cm behind and passing through at
0.1-0.5 s), and the plane fixed at that moment was useless: his own blade settled (37-96° to his forearm within 0.5 s)
and carried the player's blade 15 cm past it 0.15-0.2 s later (14:58:58: `push 0.05 m` at 0.62 s with the blade 4 cm in
front of his).

Changed:
- `ClashPushThrough` arms after 1 s once the blades have touched calmly for 0.3 s (player's blade on its side, not passing
  through); the depth is the blade behind his blade as it is now (`SideNow`), and it must stay at least *Clash Push
  Distance* (0.2 m; renamed from *Clash Push Through* so the saved 0.15 does not carry over) for 0.25 s. While it stays
  past, the enemy does not wind (`ClashBindFrame.Overpowering`).
- *Clash Min Duration* (4 s, 0-8, Clash of Might tab, order 22): `ClashBindTargets.MinSeconds`; `ClashBind.Decidable`
  gates every player win (a sweep done sooner is decided when the time is up, if the arc still holds); the enemy's win
  is not gated (270° in 4.5 s at difficulty 50 if the player does nothing). The push and the body contact wait for it too.
  Diagnostic: `push x m of 0.20 (t s)`, `wins wait until 4.00 s`.
- Unit tests 1520 **PASS** (`ClashPushThroughTests` rewritten, `ClashBindMinDurationTests`). No harness (user's decision).
  Not verified: whether 4 s and 0.2 m feel right; whether the enemy's 4.5 s clock now beats a player who winds slowly.

**Default 2 s (Nadi, same evening: "habe den wert von 4 auf 2 ab da wars ok dafor war schlecht", "mach 2 standard").**
Player.log 15:18-15:30 UTC: with 4 s the locks took 3.8-6.1 s; from 15:23 on, with 2 s, 2.0-4.8 s (one 8.4 s). Of those
twelve locks: winding 7, push into his body (RightHand, Torso twice, Head) 4, lost 1 (let go of the weapon), and one
broken at 0.21 s (his sword left his hand at the lock). Noticed, not changed: the lost lock's 20 damage took the
player from 116.67 to 36.67 health (80): `Creature.Damage` applies more than the amount given (not read in the
decompile yet).

## Clash: the enemy's body jumped during the two-handed grip (2026-12-07)

Nadi: "die gegner haben auch geflackert während des clashes". Player.log 15:18-15:30 UTC, 13 locks, `grip frame` lines
(Clash Enemy Both Hands, full-body IK since 2026-12-04): in every lock the chest moved 27-34° in one frame at 70-76 % of
the 0.35 s reach (example HumanMale21, f=44608 -> f=44609: IK turn 2.0° -> 36.0°), then stayed turned 36-69°; the off
hand held 3-67 cm from the handle. Harness step5e reproduced it smaller (14.1° at 85 %; with today's defaults 22.5 and
22.7°). Derived from the numbers, not read in the solver: FinalIK's full-body solution flips between two answers.

Probes (Windows harness, step5e, `DMCS_GRIP_IK` override, `ClashGripIk`; worst chest move in one frame, off hand while
holding):

| Setting | Runs | Chest jump | Hand from the handle |
|---|---|---|---|
| as the game sets it | 3 | 14.1 / 22.5 / 22.7° | 8-12 cm |
| off arm pull 0 | 1 | 51.2° | 17 cm |
| spine twist 0 | 1 | 18.8° | 5-8 cm |
| pull 0.3, twist 0 | 1 | 40.0° | 4 cm |
| stiff spine, no vertical pull | 3 | 5.6 / 19.7 / 14.5° | 6-13 cm |
| stiff spine only / no vertical pull only | 1 / 1 | 13.8 / 20.6° | 12 cm |
| fixed off-elbow direction (bend goal) | 3 | 7.9 / 12.2 / 12.5° | 14-15 cm |
| bend goal + stiff spine | 2 | 23.3 / 8.7° | 4-12 cm |
| the game's limb IK only | 5 | 3.3 / 2.9 / 2.2 / 2.1 / 3.9° | 20-29 cm (3 runs) |

The limb IK moves nothing but the arm (the 2-4° are the frozen pose's own settling, also seen before any IK), but the
hand stays 20-29 cm short of the pommel. Nadi chose "1 jetzt und dann 3": the grip is off by default now (renamed
*Clash Enemy Two Hands* so the saved "on" does not carry over); switched on it is the full-body grip as before. Next:
find why the full-body solution flips (FinalIK in RootMotion.dll) and fix that. step5b, 5c, 5e PASS with the limb probe
(runs `20261207-173158`, `-173233`, `-173309`, `-173352`); 5a-5d PASS on 9218212 (`20261207-170538`).

### Why the full-body grip jumps (research, same evening)

FinalIK's FullBodyBipedIK (RootMotion.dll, decompiled with ilspycmd) turns the last spine bone by
`LookRotation(left upper arm − spine root, right upper arm − spine root)` (IKMappingSpine.SetPlane, IKMapping
GetTargetRotation). Measured in step5e (new Debug line `shoulders x° apart from the spine root`): 52-61°, never near 0°,
so that LookRotation is not what flips. The per-frame IK turn of the chest (`IK turn`) in four more harness runs
(`20261207-180811` to `-180955`, about 400 fps headless) alternates between two answers on consecutive frames, e.g.
27.9° -> 7.1° -> 30.9°, 8.7° -> 0.0° -> 11.5°, 18.3° -> 0.3° -> 22.3°, with the off elbow 0.27-0.29 m and the off
shoulder 0.14-0.21 m apart between them (`last IK step: shoulder, elbow, spine` in the same line); one run showed none.
In the headset (90 fps) the IK did almost nothing until about 70 % of the reach (hand 1.0 -> 0.88 m from the handle, IK
turn under 2°) and then took the other answer in one frame (2.0° -> 36.0°) and kept it. Derived: the solver has two
solutions for this reach (the body pulled round or not) and nothing ties one frame to the last; which one it picks
flips with small changes. Knobs of the solver (above) change where it flips, not that it does.

Next (proposed, not built): drive the body's turn ourselves, smoothly and rate-limited (a yaw of spine and chest towards
the handle, as far as the off shoulder needs to come within arm's reach), and let the game's limb IK place both arms
(the main hand pinned where the swing has it, the off hand on the pommel). Continuous by construction; the harness can
check the chest's per-frame turn against the limit. The diagnostics run with Debug Logging only.

### The body turns itself (built the same evening, Nadi: "ja bau das")

`ClashBodyTurn` (Core, 28 unit tests) and `ClashEnemyGrip`: before the game's limb IK (BipedIKCustom.OnPreUpdateEvent,
LateUpdate after the animator) the upper body turns about the body's up through the Spine bone, spread 0.3/0.4/0.3 over
Spine, Chest and UpperChest, by the smallest turn that brings the off shoulder within 0.95 × the arm's length of the
hand's place (at most 50°); where that falls short it leans towards the handle (at most 20°, never away). Both follow
the need at 120°/s at most and never past their limit × the eased grip weight, so they are 0 when the grip is. The
main hand stays pinned to its animated place; the off hand's place is set from the main hand's animated pose before the
turn (the grip point no longer hangs under the turning bone). The spine goes back to the animation's pose in Update
(before the animator), so a turn is never added to last frame's. The grip blends out instead of letting go at once when
the sword leaves the main hand (`ClashTwoHands.Holds`; at once only when the enemy dies): the grip point rides on the
main hand's bone, not on the flying sword, and letting go at once would snap the turned body back. Limits are a probe
override (`DMCS_GRIP_TURN`, "max=50;lean=20;rate=120;reach=0.95"); the full-body code and its probe knobs are gone.
Debug Logging logs `grip jolt` when the grip changes its turn of the chest by more than 10° from one frame to the next
(the rotation the turn and the IK add to the animated chest, against the frame before); step5e expects none.

Windows harness, step5e (one lock each; "IK" = the chest's turn change caused by the IK or the turn in one frame, "seen" =
the chest's move against the body between two drawn frames, which includes the animation's own settling):

| Grip | Runs | IK change in one frame | Seen in one frame | `grip jolt` |
|---|---|---|---|---|
| full-body IK (before) | 10 | 13.9 / 19.0 / 28.6 / 1.0 / 3.7 / 10.3 / 28.6 / 13.9 / 22.5 / 3.3° | 14.0-29.5° | (no check) |
| turn only (max 50°) | 3 | ≤ 2.9° (rate) | 5.4 / 4.4 / 3.3° | 0 |
| turn and lean | 8 | ≤ 3.3° turn, ≤ 1.7° lean (rate) | 4.7 / 3.6 / 2.3 / 2.9 / 6.1 / 2.1 / 3.3 / 4.1° | 0 (3 runs with the final check) |

One more turn-and-lean run (`20261207-183923`) logged two jolts with the first check, which counted the chest's own move:
the chest moved 12.5 and 17.5° in two frames while the turn changed 0.3 and 1.6°; 40 ms later the enemy lost its sword
("Broken: the enemy let go of its weapon", as in one full-body run at 16:11) and the game took its hand over. Since
then the check counts what the grip adds only. step5a-5d PASS with the grip on by default (`20261207-183951`, before the check was narrowed; the check is Debug output only).

Headset before: 27-34° in one frame in 11 of 13 locks (15:18-15:30 UTC).

Open, measured: the drawn hand is the ragdoll's physics part (`Ragdoll.SetMeshBone` parents the mesh bone to the part),
not the IK bone. In the lock the physics is on and the parts dynamic; the physics torso was 12-53° turned from the
animated one and the drawn off hand 4-21 cm from the IK hand, while the IK hand reached 0.1-7 cm from its place (runs
`20261207-183402`, `-183443`). So the drawn hand ends 8-19 cm from the pommel, as with the full-body IK (8-12 cm in the
harness, 5-61 cm in the headset). Next step proposed, not built: give the IK the hand's place in the frame of the
physics torso (the arm's joints are driven relative to it), and/or take the place from the drawn handle.
Also unexplained: on a grip's first frame (weights 0) the main hand bone ends 2-34 cm from the pin set before the IK;
from the second frame on it is 0.000 m.

## Twist needs 250°/s, not 400 (2026-12-09)

Headset log 2026-12-07 (two sessions): 2 twist disarms (roll 891 and 505°/s at 1.79 and 2.42 m/s touch) against 19
contacts refused as too slow; the slow touches rolled 80-270°/s. Since Blade Hit Disarm took the hard hits (2026-12-04,
from 3 m/s), the twist only sees soft touches, where 400°/s was rarely reached. Nadi: "ja stell den standard" (250°/s).
The row is renamed *Twist Min Roll Rate*, so a saved 400 does not carry over. Unit tests PASS; no harness or headset run
for this change (the scenarios twist at 0 or 900°/s, on either side of both thresholds).

## Clash: the enemy's riposte started inside the lock (2026-12-09)

Nadi after the headset test: "der clash kommt iwie in schneller folge 2 mal". Player.log 2026-12-09 20:54-20:59 UTC, 5
locks: in every one the locked enemy started a `CounterSwing...` 0.24-0.25 s after `blades locked` (the game's riposte
after a parry: BrainModuleMelee.TriggerAttack with a delay, then PerformAttack). The lock stops only the animator, not
the brain. When the riposte is a big swing (3 of 5 locks, wind-up 0.49-0.62 s) it went through the telegraph again:
`WindUp` removed the lock's own flash, a new flash, the cue sound and the 0.30x slow-motion started inside the lock;
one lock got a second one 2.4 s later. The same in the log of 2026-12-07: 12 of 13 locks had a CounterSwing, 5 flashed.
The grip's jolt check fired at one of these starts (25.3° at 20:59:19.955, the frame the second riposte began).

Fix: in the lock the enemy's own melee switch is off (`BrainModuleMelee.meleeEnabled`, restored in `EndLock`):
`PerformAttack` gives up after its delay (`CheckBasics`), and the attack node starts nothing. A wind-up of the locked
enemy that still arrives is ignored and logged (`starts an attack inside the lock: no flash`). Unit tests PASS; not run
in the harness or the headset (the harness's parry did not make the enemy riposte in the step5e runs of 2026-12-07).

Also seen, not changed: the grip's jolt check fired at the win (12.3°, the frame the enemy's pose jumped 47.8° into its
cower) and once while letting go (12.7°); the lean's axis follows the hand's place, which jumps with the pose. The off
hand held 0.11, 0.16, 0.39, 0.63 and 0.64 m from the handle (turn and lean at their limits in three locks).

## Swing End Chance, and a harder trial in Nadi's own settings (2026-12-09)

Nadi: "bau den chance regler, ja merk dir die aktuellen nochmal und dann stell die schwerer ein. dann reverte ich vll
nochmal zurück". New row *Swing End Chance* (Disarm Strike, 0-100 %, default 100 = as before): `SwingEndRule` rolls it
for a hard enough hit at a swing's end, once per contact (`ChanceFailed` starts the contact cooldown and is logged).
When the roll fails, an Overswing can still take the hit. 6 new unit tests.

The mod's defaults are unchanged. The harder values are a trial in Nadi's saved settings on Windows only
(`Documents/My Games/BladeAndSorcery/Saves/Default/Options.opt`, backup `Options.opt.bak-1209-before-harder-disarms`):

| Setting | Before (Nadi's saved value) | Trial |
|---|---|---|
| Swing End Min Speed | 3 m/s | 5 m/s |
| Swing End Hold | 0.5 s | 0.3 s |
| Swing End Chance | (new, 100 %) | 75 % |
| Blade Hit Min Speed | 3 m/s | 5 m/s |
| Hand Hit Min Hits | 1 | 2 |

Unchanged, as Nadi had them: Blade Hit Chance 75 %, Blade Hit Min Hits 1, Hand Hit Chance 100 %, Twist Chance 100 %,
Twist Min Roll Rate 250°/s (new default since today), Counter Guard Speed 1 m/s, Power Parry Min Speed 6 m/s, Power
Parry Chance 100 %, Swing End Min Arc 100°, Clash Min Duration 2 s, Clash Win Disarms on, Overswing Chance 50 %,
Disarm Only When Staggered on. Headset log of that evening before the trial: 18 disarms (swing end 8, clash 5, blade
hit 3, hand hit 2). To go back: the five rows in the Mod Menu, or the backup file. Not run in the game yet.

## Clash: the locked enemy is held whole, and its sword hand stays put (2026-12-09, late)

Nadi after the next headset test (Player.log 21:36-21:37 UTC, 4 locks, build 2a31076/b6cfeab): "erster clash: spazzed
out.... next few: gegner geht einfach weg während des clashs".

- **Walks away.** 2a31076 switched only the enemy's melee off in the lock. Derived, not measured (the log had no
  position): its behaviour tree, free of the attack, turned to something else; before, the riposte's `isAttacking` had
  kept `BrainModuleMove` stopped. Seen in the log: the animated pose changed mid-lock (lock 2 at 3.7 s). Now the brain is
  held the way the game holds a cowering NPC and `AdrenalineCritical.KneelAlive` does: `isIncapacitated`, tree reset,
  `updateTree` off; given back in `EndLock` (not to a dead enemy). The melee switch is gone (`CheckBasics` covers it).
  New in every `lock t=` line: `the enemy moved X m and turned Y° since the lock`.
- **The sword wanders.** Measured: in 2 of 4 locks the body turn dragged the sword hand 0.20 and 0.30 m off its swing
  (`main hand ... m off its swing`; 0.05-0.08 m in the session before, 0.07-0.12 m in the harness on 2026-12-07): turn
  and lean took the shoulder out of the pinned hand's reach. Now only as much of the needed turn and lean is asked for
  as leaves the sword hand's place within its arm's reach (`ClashBodyTurn.LargestShare`, tried on the bones each
  frame; logged as `the sword hand's reach allows N %`).
- **"Spazzed out" in the first lock: not explained.** Seen there: the animated chest moved 22° and 17° in the first two
  frames of the lock (IK turn 0), and the player's blade was behind the enemy's and let through for 3.4 s.

Windows harness (beside OBVR's and BlacklistVR's runs, both PARALLEL-OK): step5e 4 of 5 PASS with `main hand 0.000 m
off its swing` at full grip in every lock and no `grip jolt`; step5a, 5d PASS. One step5e run ended without a result
right after a lock in its last section (no crash dump, no error in the log; not seen again in 3 repeats, one of them
with the same lock). step5b and step5c FAIL on harness geometry, as step5c did on the build before: a lock broken by
the player's blade touching the enemy 0.05 s in (`SwingCombo`), an unplanned lock won and no flash in the 30 s after.
The harness does not show the walking: the enemy moved 0.00 m in every lock, before and after. After a lost and after a
broken lock the enemy attacked again.

## Strike, fatality and pause handling (2026-12-20)

- A finisher requires Pierce on a target already down when the strike began. FinisherStrikes
  uses the same sliding 0.25 s contact gap as Charge Stagger. An upright strike stays ineligible
  through its later contacts, even if an earlier contact knocked the enemy down.
- In the installed ThunderRoad 1.4.1, Creature.Damage can end a lethal hit with onCreatureKill
  instead of onCreatureHit OnEnd. The two paths consume a single decision keyed by collision
  and target before executing any effects. Corpses cannot arm a critical. The separate kick
  and beheading window still works after a chest stab. Cancelled preparations expire next frame.
- A clash measures unpaused real time. Pausing discards the tracking reference and the first
  resumed sample resets the clock baseline. The bind, hold, push and diagnostics share this clock.
- Surrender releases its behaviour-tree pause even during an independent stun. BrainData.isActive
  keeps a stunned NPC asleep. The scenarios under harness/compat require the named companion mods.

Headless checks with the installed game passed for the lethal chest stab, execution, the
penetrating slash, the knockdown followed by a separate finisher, and the normal clash.
A temporary pause command in an isolated copy of BasHarness dc3c6a9 called TimeManager.Pause
for seven seconds. The lock ended 4.37 seconds after resume, with no progress during the pause.
Both compatibility scenarios passed with all four mods loaded. A separate DMCS-only pose
check (step4c-b) logged a 7 cm head snap on standing up from Kneel Looking Up. Earlier logs
also show stand-up snaps. No animation thresholds were changed. Headset feel remains untested.

## Standing up after surrender (2026-12-20)

The original Kneel Looking Up warning reported 7 cm in 6 ms just after a screenshot.
The old check sampled the previous animated pose in ScriptUpdate and divided the distance
by the new frame's delta. A slow capture followed by a short frame could inflate the
reported speed. The log alone cannot reconstruct the movement between the two rendered
frames. FrameWatch now measures the head after animation and IK, immediately before
rendering, with the game time between those samples. The limits remain 5 cm and 3 m/s.
The unit test still flags an actual 7 cm jump in 6 ms.

Probes in a separate game copy also found two ways combat could interrupt the pose.

- Pausing the behaviour tree left combat gaze active. When Creature.StopAnimation
  cleared the dynamic animation flag, BrainModuleLookAt aimed to straighten the spine
  even while KneelingStart was still playing. DMCS now releases the gaze when the NPC
  surrenders, as BrainModuleFear.Panic does. The measured spine correction during
  stand-up fell from a weight of 0.90 to zero for both kneeling poses.
- A one-shot attack and the surrender start can share dynamicStartClipA. Playing the
  surrender immediately reset the interrupt trigger and replaced the active attack clip.
  DMCS now waits for DynamicOneShot to clear before assigning the pose. The execution
  window still starts when the enemy gives up. After it closes the End clip can start
  late. One trace showed KneelingEnd at just 22% when the old timer would wake the brain.
  After the nominal duration DMCS checks the current and incoming FullBody clips for
  this NPC's pose before resuming the tree. A hit that transfers the fatality also
  releases the loop if the game temporarily cleared its playing flag between updates.

The short-window regression in `step4c-d-early-stand-up` failed on 0b24888. With a
one-second window, the corrected build kept the tree paused three seconds after the
stand-up request and resumed it once the pose ended. `step4c-c-fatality-not-lost`
also checks that the original NPC gets back up after a critical on another enemy.

The pose scenario passed on repeat with all three stand-ups. A separate warning during
entry into Cower (38 cm in 3 ms, before the stand-up request) did not recur in a
five-surrender probe. One of those five had a 6 cm head movement while the NPC was
still moving into Cower. The cause of the 38 cm sample remains open. The probe showed
no stand-up warnings. The measurement still includes movement of the whole NPC.

Final Release verification on B&S 1.4.1 passed all 1,566 unit tests and all four
step4c scenarios (252 steps, six completed stand-ups, zero snap warnings). The
headless run used the isolated BasHarness copy that supports `hit-npc penetration`.
The headset was not tested.

## Head movement while entering Cower (2026-12-20)

The earlier 38 cm warning prompted two separate reproductions on B&S 1.4.1.
Both scenarios in this section failed on the deployed dfc8125 build.

- In `step4c-f-cower-view` the player starts close to the NPC, runs out of physics
  range and turns around as CowerStart blends into CowerLoop. The head jumped
  40 cm in 11 ms. A separate probe measured a head height of 1.623 m while the
  animator was already in CowerLoop, then 1.305 m in the next frame when visible.
  The original 38 cm event has no bone trace, so the exact cause of that individual
  frame cannot be established retrospectively.
- In `step4c-e-cower-entry` the enemy is running at the player as it gives up. In one
  probe the head travelled 8.52 cm in 20 ms while the NPC travelled 8.45 cm. The
  head displacement relative to the NPC was 1.99 cm. Combat gaze also reacquired
  a target during surrender. The spine correction reached 0.75 just 0.43 s into
  the stand-up and pulled the head away from its animated pose.

The game's PhysicsToggleManager can put a distant NPC into `Ragdoll.State.NoPhysic`.
`Ragdoll.SetState` then selects `AnimatorCullingMode.CullUpdateTransforms`. Unity
advances the animation while offscreen but can skip writing the bones. In a separate
probe of 2,001 timings around the end of the CowerStart blend with bone updates
enabled, none of the sampled transitions produced a head jump.

DMCS keeps the surrendering NPC's animator updating its bones through the End clip.
This only changes a NoPhysic animator using CullUpdateTransforms. It preserves
the game's physics state and restores culling on release if the same rig is still
in that state. All three surrender poses share this path. The look module's
`actionLock` prevents combat gaze from taking over until the pose ends. An existing
lock stays with its owner and the game's death routine controls its own gaze.

PoseSnapWatch subtracts the NPC's translation vector from the head displacement,
retaining turns and all movement relative to the body. The log still gives the
fastest world-space speed. The 5 cm and 3 m/s limits are unchanged. Tests cover
both the missed bone updates and a head snap against a stride that almost cancels
it out in world coordinates.

Release verification passed all 1,568 unit tests and the six step4c scenarios
(313 steps, no snap warnings). The fastest world-space head speed in the
turn-around scenario was 0.84 m/s. A separate instrumented build checked 311
rendered frames of the running approach through recovery. Combat gaze stayed
off and the spine correction stayed at zero during CowerEnd. A further 214
frames covered the offscreen case with Adrenaline switched off mid-pose.
The gaze lock was released and the animator returned to CullUpdateTransforms.
The crawler-surrender compatibility scenario also passed with AchillesTendon,
ThroatBalls and SlamDisarm loaded alongside DMCS.
These checks ran in the headless game, without a VR headset.
