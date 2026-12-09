# DMCS — Dark Messiah Combat Systems

Dark Messiah-style combat for Blade & Sorcery. Sprint into an enemy to stagger it, knock the weapon out of its hand,
and build up adrenaline for a brutal finishing blow.

**Intended combo:** sprint → charge hit → stagger → hit the hand → disarm → catch the weapon → full adrenaline → fatality.

Every mechanic can be switched on and off and tuned in the in-game Mod Menu, and changes apply at once, mid-fight.

> **Beta (0.4.0-beta.2).** Every mechanic is tested automatically inside the running game. Only one person has played
> it in VR so far, so the default values are still guesses. Feedback on how it feels is very welcome; see
> `BETA-TESTING.md` for what to test and how to report.

## Requirements and installation

- Blade & Sorcery **1.4** (PC VR). Tested on 1.4.0. Version 1.4.1 loads DMCS without errors; the full test run on it is
  still to come.
- Copy the `DMCS` folder (`DMCS.dll`, `manifest.json` and the `Skills` folder) into
  `Blade & Sorcery/BladeAndSorcery_Data/StreamingAssets/Mods/`.
- The settings are on the mods page of the in-game menu book.

## What it does

### Charge Stagger

Hit an enemy while you run fast and it staggers. Weapons, fists and kicks count. Thrown weapons and spells count too if
they land while you are running. A second charge hit on an enemy that is still staggered throws it to the ground,
where it stays for a moment.

Pick a preset in the menu:
- **Gamey** (default): a fast jog and any real hit are enough, and the stagger always lands.
- **Realistic**: needs a near-full sprint and a committed swing, the stagger is shorter, and it does not always land.

Change any value and the preset shows *Custom*.

### Disarm Strike

- **Hand hit:** hit the hand of a staggered or knocked-down enemy and it drops its weapon. By default it drops
  everything it holds.
- **Body hit:** hits anywhere else on a staggered enemy can knock the weapon loose too. The first body hit never
  does; the second has a 25 % chance, and every further hit in the same stagger adds 25 % (25 / 50 / 75 / 100 %). A hit that does not knock the
  weapon loose shows sparks on the enemy's weapon and gives a pulse in your hand.
- Separate chances for female enemies and for enemies shorter than you.
- **Blade Hit:** when the enemy is staggered, hit its weapon with yours, hard enough, and it drops the weapon. Parry
  first, then hit his blade. The wrist does not matter. A light touch does not count.
- **Twist (testing):** when the enemy is staggered, lay your blade softly against its weapon and twist your wrist, like
  turning a key, so your blade rolls around itself. It drops the weapon. Either direction counts. A hard hit does not
  twist, that is a Blade Hit. How fast the twist must be is a guess until tested in VR.
- **Swing End:** when an enemy finishes a wide swing and still holds its end, hit its weapon hard (your blade at
  3 m/s) and it flies out of its hand. Its own blade running into yours does not count. Wide swings only, flashing or
  not; a short poke does not count. No stagger needed. Not during a Clash of Might lock.
- **Fling:** a knocked-out weapon flies off in the direction of your hit.
- **Shields** stay in the hand, as in the base game, unless you allow disarming them.
- **After a disarm** the dice decide what the enemy does: it freezes in shock (2 s), backs away from you (2 s) or
  cowers in fear (5 s). Then it goes to pick up a weapon, as enemies in the base game do. Each reaction's chance and
  time can be set. With *Disarm Stays Permanent* it never re-arms and stands still after its reaction.

### Adrenaline

Combat fills a hidden meter. It is filled by:
- hits you land on a living enemy, once per swing
- blocks and parries
- charge staggers
- disarms
- dodges: an enemy swing misses while you step or lean away fast
- catches: you grab a weapon you knocked out of an enemy's hand before it hits the ground

Hits you take drain the meter. You can switch that so they fill it instead.

**When the meter is full** you get a window, 16 s by default (with *Double Fatality* on, the first fatality opens a
fresh window for a second one):
- **Signals:** a sound like Dark Messiah's "adrenaline reached", a heartbeat, a heartbeat pulse in both controllers,
  a glowing weapon hand, and flickering red streaks at the edge of your view.
- **Fatality:** your next **hard** swing is the critical (a new swing, not the one that filled the meter). You shout, time slows down (Hyperfocus: the world slows and you
  keep your speed), the hit limb or head comes off, the enemy dies and is thrown back.
- **Chest stab:** a critical stab into the chest makes the enemy sink to its knees with your blade in it. Kick it away
  or cut off its head to finish it in slow motion, or let it fall.
- **Giving up:** if you land no hard hit for 2 s, or only two light hits, the enemy gives up. It goes down on its knees
  (eyes on the ground or looking up at you) or cowers with its arms up. Any hit then executes it. Wait too long and it
  gets up again and fights on. Only an enemy within 3 m of you gives up.
- **Magic:** your next spell that hits is the critical too, with a big version per element (see Adrenaline Magic).

The window closes unused after its time, and the meter starts over.

### Clash of Might (testing)

Dark Messiah's blade lock, made for VR. Three modes in the Mod Menu: **Off**, **Simple** and **On** (the default).

**The warning (both modes):**
- When an enemy with a sword winds up a big swing (a long wind-up: overhead, lunging, stepping or counter swings),
  its blade flashes at the middle when it is raised all the way (like sunlight caught on it): a warm star with rays
  bursts up and keeps glittering until the swing comes, with a
  warning sound (DMCS's own, modelled on Sekiro's perilous-attack cue, and/or one of Blade & Sorcery's own).
  Plain quick swings and thrusts do not flash.
- If the enemy is close and you hold your weapon with both hands when the strike comes, time slows down (0.3×)
  until the swing is over.

**Simple:** block the flashing blade with both hands on your weapon, blade on blade, and the enemy's sword flies out
of its hand. Those are the two conditions: angle, speed and where along the blades do not matter. A one-handed block,
or a blow that lands on your hilt or handle, is an ordinary parry. A weapon whose grip takes only one hand cannot clash.

**On, the blade lock:** the same block locks the blades. The enemy freezes in its swing and your weapon turns heavy.
Your blade stays where the blades met. Then it is a bind, blade against blade. It lasts at least 2 s before you can
win it; a win you reach sooner counts when the time is up. The enemy can win sooner.
- **Wind it out with a big sweep:** keep the blades touching and sweep your blade over his, either way, a good way
  round (150°). His sword twists out of his hand, comes along on your blade while you keep sweeping, and flies off
  the way you swept when you stop.
- **Or with small circles:** keep your hands still and draw circles with your tip, close to his blade. One full
  circle and his sword is out.
- **Push through:** once the blades have settled, push your blade through his, towards his body (20 cm past it), and
  hold it there for a moment, or push on into his hand or body. He lets go of his sword.
- **Or force it open:** push his blade 90° away from his forearm. His arm cannot hold that, and his sword flies.
- **The enemy winds too.** If you do nothing, it winds your blade out (about 4.5 s at difficulty 50). Every bit you wind
  yourself holds it back.
- **Break it off:** kick or punch the enemy, or hit it with anything but the locked weapon, and the lock ends at once
  with no winner. The fight goes on as usual.
- **The star at the blades shows who is closer to winning:** green and bigger while you are, red while the enemy is.
- **Win:** sparks burst, a victory sound plays, three strong beats in your hand. Wound out, its sword is gone. Arm beaten,
  its sword flies away too (Clash Win Disarms), or it staggers or (25 %) drops to its knees for you to execute.
- **Lose** (it wound you out) or let go of your weapon: a heavy thud and a long rumble, your weapon flies away and you
  take a hit (20 health), as set.
- How fast enemies wind is the **Difficulty** (0–200, default 50). Taller enemies wind faster and smaller ones slower;
  female enemies wind 50 % slower (women have about 40–60 % of men's upper-body strength). Each of these can be switched
  off or changed.
- You feel the enemy winding in the controller, stronger the closer it gets, and sparks fly at the blades with Blade &
  Sorcery's metal clang (with *Clash Dark Messiah Sounds* also Dark Messiah's blade lock and disarm sounds from your own
  install).

The bind is new (2026-12-02) and not tuned in the headset yet; the values may change.

### Parry (testing)

How you parry an enemy's attack now matters.
- **Held guard:** your weapon is already in the way. An ordinary parry, as in the base game.
- **Counter:** you bring your weapon into the swing just in time. The enemy staggers, so a hand hit or a twist can
  now disarm it.
- **Power parry:** you swing hard into the attack. The enemy's weapon flies out of its hand, and it staggers too.

DMCS reads how fast your hand moved just before the parry: from 1 m/s it is a counter, from 5 m/s a power parry. A two-handed, blade-on-blade parry at the Clash of Might star is always a clash, however hard.

### Adrenaline Magic (testing)

With a full meter, your next spell that hits an enemy is the critical, as a big version of that spell:
- **Fire:** the enemy hit burns up at once. Enemies within 3 m of it catch fire.
- **Lightning:** the bolt jumps to every enemy within 5 m and shocks them for 4 s. The enemy hit dies.
- **Gravity:** a push flings every enemy within 4 m of you away. The nearest one it hit dies.
- **Telekinesis:** while the meter is full your telekinesis grabs even a standing enemy. Throw it and it flies three
  times as hard; if it hits something within 3 s, it dies.

You shout and time slows down, as with a melee critical. Each element can be switched off on its own. How it looks and
feels has not been checked in VR yet; the values are guesses.

### Overswing (testing)

When an enemy finishes a wide swing, help it along: hit its blade, push it, or grab its arm and pull, the way it swung.
It loses its balance, stumbles and falls that way, and stays down for 2 s. The faster your move, the harder it falls.

- **Blade:** a hit on its blade (3 m/s) while it still holds the swing's end. If the same hit could also knock its
  weapon away (Swing End, above), the dice decide: 50 % it falls, else it loses the weapon.
- **Push and pull:** your hand (or a shield) on its body, or pulling a part you hold, at 2 m/s, up to 1 s after the
  swing.
- Your move must go roughly the way its sword arm swung (within 45°). A move against the swing does nothing.
- In the fall it loses its weapon 25 % of the time.
- Not during a Clash of Might lock, and not on an enemy that is already down.

Speeds, window and chances are guesses until tested in VR.

### Finisher

Stab an enemy lying on the ground in the chest and it dies, no adrenaline needed. It works on any enemy that is down:
knocked over by a second charge hit, a gravity push or a fall. A kneeling enemy in the adrenaline window is the
execution's, not the finisher's. On by default.

### Skill tree (optional)

Each mechanic can be made a skill you have to buy first. DMCS adds seven skills to the **Body** tree of the game's skill
tree, priced like the game's own skills of the same tier:

| Skill | Tier | Unlocks |
|---|---|---|
| Charge Stagger | 1 | Charge Stagger |
| Counter Parry | 1 | Counter Parry and Power Parry |
| Disarm Strike | 2 | Disarm Strike |
| Clash of Might | 2 | Clash of Might |
| Adrenaline | 2 | Adrenaline |
| Overswing | 2 | Overswing |
| Double Fatality | 3 | Two fatalities from one full meter (the *Double Fatality* option, off by default) |

By default nothing changes: every mechanic works without its skill. Switch on *… Needs Skill* under **Overswing**

| Option | Default | Range | What it does |
|---|---|---|---|
| Enabled | on | | At the end of an enemy's big swing, hit its blade, push it or grab and pull it the way it swung: it falls that way |
| Overswing Chance | 50 % | 0–100 % | A hit on its blade that could also knock its weapon away: chance that it falls instead |
| Overswing Drop Chance | 25 % | 0–100 % | Chance that it loses its weapon in the fall |
| Overswing Blade Speed | 3 m/s | 1–10 m/s | How fast your blade must hit its blade |
| Overswing Push Speed | 2 m/s | 0.5–6 m/s | How fast your hand must push it, or pull it when you hold it |

**Skill Tree** in
the Mod Menu, and that mechanic works only once you have bought its skill. As with the game's own skills, you first
need the core skill of that tier.

The orbs use icons of the game's own skills for now, so two orbs may look alike; the name tells them apart. How the
skills look in the tree has not been checked in VR yet.

## Recommended mods

DMCS leaves out what Blade & Sorcery or other mods already do well.

- **Leap attack:** [High Dive Skill](https://www.nexusmods.com/bladeandsorcery/mods/10264) by FNIIM. The game's own
  Dive Strike skill then also works with the pommel, so you can slam into the ground with a hammer or staff.
  It changes only the game's Dive Strike skill, which DMCS does not touch. Not tested together with DMCS yet.
- **Kick:** nothing needed. The game's own kick and its Mighty Kick skill cover it.
- **Stealth kill:** nothing needed. Sneak up and put a blade into the enemy's throat.

## Dark Messiah's own sounds and vignette (optional)

DMCS ships only its own sounds and graphics, made to sound and look close to Dark Messiah's. Under *Ready Sound Style*,
*Heartbeat Sound* and *Vignette Style* you can instead pick **Dark Messiah**. DMCS then reads the original files from
**your own** Dark Messiah of Might and Magic install while the game runs. Nothing of Dark Messiah is included in this mod.

The install is found automatically in your Steam libraries and in the usual Steam library folders on every drive
(on Linux under Proton also on mounted drives).

Clash of Might's *Clash Dark Messiah Sounds* switch works the same way and plays Dark Messiah's own blade lock and
disarm sounds.

If it is not found, DMCS falls back to its own versions (DMCS 3, and Blade & Sorcery's heartbeat; for the clash,
Blade & Sorcery's own sounds).

## Mod Menu

All options with their defaults. Every slider shows its unit in the menu. Each group has its own tab; the fine-tuning
values of every group sit in the last tab, **Advanced** (their names and saved values are the same as before).

**General**

| Option | Default | What it does |
|---|---|---|
| Debug Logging | off | Writes stagger, disarm and meter events to `Player.log` (for bug reports). It also checks every frame for flicker and logs anything that pops in or cuts off (`glitch:`) |
| Reset To Defaults | – | Sets every DMCS option back to its default |

**Clash of Might**

| Option | Default | Range | What it does |
|---|---|---|---|
| Clash of Might Mode | On | Off, Simple, On | Simple: a block of the flashing blade knocks the enemy's sword away. On: the blades lock in a bind: wind the enemy's blade out or beat its arm |
| Clash Only Swords | on | | Only enemies with a sword flash; off: any blade that cuts |
| Clash Min Wind Up | 0.45 s | 0.2–0.8 s | How long an enemy must wind up for its swing to flash |
| Clash Slow Motion | on | | Time slows when your blade is ready to block a flashing swing |
| Clash Slow Motion Scale | 0.3 | 0.1–0.8 | World speed during it |
| Clash Hold Blade | on | | Your blade stays where the blades met, even if you swung hard into the block |
| Clash Flash Sound | DMCS 1 | Off, DMCS 1–4 | The warning sound. DMCS 1: a deep boom with a metallic ring, after Sekiro's perilous-attack cue. DMCS 2: the same, short. DMCS 3: darker and longer. DMCS 4: bright, cuts through the fight |
| Clash Flash Game Sound | Off | Off, Metal Hit, Focus Ready, Gravity Pulse | One of the game's own sounds on top (Metal Hit also sparks) |
| Clash Flash Sound Volume | 0.8 | 0–1 | Volume of the DMCS sound |
| Clash Min Duration | 2 s | 0–8 s | How long a blade lock lasts at least before you can win it. Wins you reach sooner count once the time is up; the enemy can win sooner (0: off) |
| Clash Difficulty | 50 | 0–200 | How fast and hard enemies wind in a lock: 0 not at all, 100 twice as fast as 50, 200 you hardly have a chance |
| Clash Difficulty Scales With Height | on | | Taller enemies wind faster, smaller ones slower (in proportion) |
| Clash Difficulty Scales With Gender | on | | Female enemies wind slower |
| Clash Female Strength Reduction | 50 % | 0–90 % | How much weaker a female enemy winds |
| Clash Wind Arc | 150° | 90–270° | How far your big sweep over the enemy's blade must go, either way, to wind it out |
| Clash Circle Angle | 360° | 180–1080° | How much your tip must circle, hands still, to wind it out (360° = one circle) |
| Clash Push Distance | 0.2 m | 0–0.4 m | How far past his blade, towards his body, you must push and hold your blade for him to let go of his sword. Reaching his hand or body counts too (0: off) |
| Clash Lever Angle | 90° | 30–180° | How far you must force his blade open, away from his forearm, to beat his arm |
| Clash Enemy Wind Speed | 60°/s | 0–360°/s | How fast the enemy winds your blade at difficulty 50 (0: never). At 60 you lose after 4.5 s if you do nothing; your own winding holds him back |
| Clash Enemy Two Hands | on | | In a blade lock, an enemy with a free hand takes its sword in both hands and turns its body towards it |
| Clash Win Disarms | on | | Forcing his blade open knocks his sword away too (winding it out always does; a press always staggers) |
| Clash Win Kneel Chance | 25 % | 0–100 % | Chance a beaten enemy kneels for an execution instead of staggering |
| Clash Lose Outcome | Disarm + Hit | Disarm + Hit, Disarm, Hit, None | What a lost lock costs you |
| Clash Lose Damage | 20 | 0–100 | Health the hit costs (you have 100) |
| Clash Haptics Strength | 0.6 | 0–1 | Vibration in your weapon hand during a lock |
| Clash Duel Star | on | | The star at the crossed blades shows who is ahead: green and bigger for you, red for the enemy |
| Clash Outcome Cues | on | | A won lock: sparks, a victory sound, three strong beats. A lost one: a heavy thud and a long rumble |
| Clash Dark Messiah Sounds | off | | Dark Messiah's own blade lock and disarm sounds from your install |

**Disarm Strike**

Every disarm path has its own prefix: Hand Hit, Body Hit, Blade Hit, Twist. The two shared rows at the top and the rows marked "any disarm" work for every path, including Power Parry (in the Parry group) and Clash of Might's Clash Win Disarms.

| Option | Default | Range | What it does |
|---|---|---|---|
| All Disarms | on | | Master switch: off, nobody drops a weapon, by any path (hand hit, body hit, blade hit, twist, power parry, clash) |
| Disarm Only When Staggered | on | | Hand hit, body hit, blade hit and twist need a staggered enemy. Off: any enemy. Power parry and clash never need one |
| Shields Can Be Disarmed | off | | Any disarm: shields can be knocked away too |
| Disarm Stays Permanent | off | | Any disarm: the enemy never re-arms and stands still after its reaction |
| Drop Both Hands | on | | Hand hit and body hit: the enemy drops everything. Off: only the hit hand lets go |
| Hand Hit Disarm | on | | Hitting a staggered enemy's hand disarms it. Off: a hand hit never disarms |
| Hand Hit Chance | 100 % | 0–100 % | Chance that a hand hit disarms |
| Hand Hit Min Hits | 1 | 1–5 | A hand hit can disarm only from this hit on, counted within one stagger. 1: the first hit can |
| Hand Hit Counts Forearm | off | | Forearm hits count as hand hits |
| Body Hit Disarm | on | | Body hits on staggered enemies can disarm too |
| Body Hit Chance | 0 % | 0–100 % | Chance of the first body hit in a stagger |
| Body Hit Chance Per Extra Hit | 25 % | 0–100 % | Added for each further body hit |
| Body Hit Min Hits | 2 | 1–5 | A body hit can disarm only from this hit on, counted within one stagger. With the defaults the first body hit never disarms, the second has 25 %, the third 50 % |
| Loosened Grip Spark | on | | Sparks when a body hit does not disarm |
| Loosened Grip Haptics | on | | Pulse in your hand when a body hit does not disarm |
| Blade Hit Disarm | on | | A hard hit on a staggered enemy's weapon knocks it out |
| Blade Hit Chance | 100 % | 0–100 % | Chance a hard enough hit disarms |
| Blade Hit Min Hits | 1 | 1–5 | A hard hit on his weapon can disarm only from this hit on, counted within one stagger. 1: the first hit can |
| Blade Hit Min Speed | 3 m/s | 1–10 m/s | How hard your blade must hit his. A softer touch is a bind: only a twist breaks it |
| Twist Disarm | on | | A wrist twist while your blade rests on a staggered enemy's weapon knocks it out |
| Twist Chance | 100 % | 0–100 % | Chance a fast enough twist disarms |
| Twist Min Roll Rate | 250°/s | 100–1500°/s | How fast you must twist your wrist while your blade rests on his |
| Swing End Disarm | on | | When an enemy finishes a wide swing and still holds it, a hard hit on its weapon knocks it out. No stagger needed |
| Swing End Min Speed | 3 m/s | 1–10 m/s | How hard your blade must hit its weapon |
| Swing End Chance | 100 % | 0–100 % | Chance a hard enough hit at a swing's end disarms |
| Disarmed Shock Chance | 50 | 0–100 | After a disarm: how often the enemy freezes in shock, against the other two reactions |
| Disarmed Back Off Chance | 50 | 0–100 | How often it backs away from you |
| Disarmed Cower Chance | 50 | 0–100 | How often it cowers in fear (a hit ends it) |


**Charge Stagger**

| Option | Default (Gamey) | Realistic | Range | What it does |
|---|---|---|---|---|
| Enabled | on | | | Hits while running stagger |
| Charge Stagger Preset | Gamey | | Gamey, Realistic, Custom | Sets the six Charge values in the Advanced tab |
| Charge Thrown And Spells Count | on | | | Thrown weapons and spells stagger too |
| Charge Second Hit Knocks Down | on | | | A charge hit on a staggered enemy throws it down |

**Adrenaline**

| Option | Default | Range | What it does |
|---|---|---|---|
| Enabled | on | | The meter and everything below |
| Adrenaline Window | 16 s | 2–30 s | How long a full meter waits for your critical |
| Adrenaline Decay | on | | The meter drains over time |
| Adrenaline Decay Per Second | 2 | 0–20 | How fast it drains |
| Adrenaline Decay Delay | 0 s | 0–30 s | Seconds after the last gain before it drains |
| Damage Taken Lowers Adrenaline | on | | Hits you take drain instead of fill |
| Critical Time Mode | Hyperfocus | Hyperfocus, Slow Time | Hyperfocus: the world slows, you don't. Slow Time: you slow too |
| Critical Hyperfocus Duration | 3 s | 0.5–10 s | How long Hyperfocus lasts |
| Critical Slow Time Duration | 3 s | 0.5–10 s | How long Slow Time lasts |
| Critical Needs Hard Swing | on | | Only a hard hit is the critical |
| Critical Min Swing Speed | 4.5 m/s | 0–10 m/s | How hard "hard" is |
| Critical Thrown And Spells | on | | Thrown weapons and spells can be the critical |
| Critical Kills | on | | The critical always kills |
| Critical Dismember | on | | A critical with a cutting edge cuts off the hit head, arm or leg (a hit on the hand takes the forearm). Maces, pommels, stabs, fists and kicks kill without a cut |
| Critical Dismember Chance | 100 % | 0–100 % | Chance that such a critical cuts something off. Lower it for fewer severed limbs |
| Critical Battle Cry | on | | You shout on the critical |
| Chest Stab Kneels | on | | A critical stab into the chest (with the point) makes the enemy kneel and die. A slash into the chest is a normal fatality |
| Kneel And Execution | on | | A full meter without hard hits makes the enemy give up |
| Surrender Kneel | 5 | Never, 1–10 | How often it kneels, eyes on the ground |
| Surrender Kneel Looking Up | 5 | Never, 1–10 | How often it kneels low and looks up at you |
| Surrender Cower | 5 | Never, 1–10 | How often it cowers with its arms up. All three at Never: it kneels |
| Double Fatality | off | | A full meter holds two fatalities: after the first, a fresh window waits for the second |
| Kneel Death Chance | 0 % | 0–100 % | Chance it dies instead of standing up again |
| Adrenaline Ready Sound | on | | Sound when the meter is full |
| Adrenaline Ready Sound Style | DMCS 3 | DMCS 1–3, Dark Messiah | Which sound (DMCS 1–3 are DMCS's own versions) |
| Adrenaline Ready Sound Volume | 0.6 | 0–1 | |
| Adrenaline Heartbeat | on | | Heartbeat while the meter is full |
| Adrenaline Heartbeat Sound | Blade & Sorcery | Blade & Sorcery, Dark Messiah | Which heartbeat |
| Adrenaline Heartbeat Volume | 0.5 | 0–1 | |
| Adrenaline Haptics | on | | Heartbeat pulse in both controllers |
| Adrenaline Haptics Strength | 0.5 | 0–1 | |
| Adrenaline Weapon Glow | on | | Your weapon hand glows |
| Adrenaline Vignette | on | | Red streaks at the edge of your view |
| Adrenaline Vignette Style | DMCS 3 | DMCS 1–4, Dark Messiah | 1 flames, 2 streaks, 3 patchy streaks, 4 closest to Dark Messiah |
| Adrenaline Vignette Intensity | 1 | 0–1 | Brightness |
| Adrenaline Vignette Size | 50° | 30–70° | Smaller = further into view |
| Adrenaline Vignette Flare | on | | The streaks flare up on the critical |
| Adrenaline Wrist Ring | Right | Off, Weapon Hand, Left, Right, Both | A ring around your wrist shows the meter while it fills: it fills like a clock and pulses when full |
| Adrenaline Weapon Glow Builds Up | on | | Your weapon glows more and more as the meter fills (along its edge; a mace at its head) |
| Adrenaline Hand Glow Builds Up | off | | Your hands glow more and more as the meter fills |
| Adrenaline Heartbeat Builds Up | on | | From half full on you hear your heartbeat, louder and faster as the meter fills |
| Adrenaline Display Brightness | 0.60 | 0.10–1.00 | How bright the ring and the glows are |

Picking a DMCS vignette style sets *Streaks*, *Streak Length* and *Hue* (in Advanced) to how that version was made.

**Parry**

| Option | Default | Range | What it does |
|---|---|---|---|
| Enabled | on | | Counter Parry and Power Parry |
| Counter Parry | on | | A guard brought up just in time staggers the enemy |
| Counter Guard Speed | 1 m/s | 0.25–4 m/s | How fast your hand must move just before the parry for a counter |
| Power Parry | on | | A hard swing into the attack knocks the enemy's weapon away (needs All Disarms) |
| Power Parry Min Speed | 5 m/s | 1–10 m/s | How fast your hand must swing for a power parry |
| Power Parry Chance | 100 % | 0–100 % | Chance a power parry disarms |
| Power Parry Sound | Sekiro Perfect Deflect | Off, DMCS Deflect, Sekiro, Dark Souls 1–3, Bloodborne, Demon's Souls, Elden Ring | The sound of a power parry. The game sounds come from FSParry Rekindled; without it, DMCS plays its own deflect sound. FSParry's own sound of that parry stays quiet, so you hear one sound |

**Adrenaline Magic**

| Option | Default | Range | What it does |
|---|---|---|---|
| Enabled | on | | With a full meter, your next spell that hits is the critical. Needs Adrenaline on |
| Magic Fire | on | | A fireball burns the enemy up; those around catch fire |
| Magic Lightning | on | | The bolt jumps to every enemy around; the one hit dies |
| Magic Gravity | on | | A push flings every enemy around you away; the nearest one it hit dies |
| Magic Telekinesis | on | | Telekinesis grabs standing enemies while the meter is full; a thrown one dies on impact |

**Finisher**

| Option | Default | What it does |
|---|---|---|
| Enabled | on | A stab into the chest of an enemy lying on the ground kills it |

**Skill Tree**

| Option | Default | What it does |
|---|---|---|
| Clash of Might Needs Skill | off | Clash of Might works only once you have bought its skill (Body tree) |
| Disarm Needs Skill | off | The same for Disarm Strike |
| Charge Stagger Needs Skill | off | The same for Charge Stagger |
| Adrenaline Needs Skill | off | The same for Adrenaline |
| Parry Needs Skill | off | The same for Counter Parry and Power Parry (skill "Counter Parry") |
| Overswing Needs Skill | off | The same for Overswing |
| Double Fatality Needs Skill | off | Double Fatality works only once you have bought its skill (Body tree, tier 3) |

**Advanced** (fine-tuning, by group)

*General*

| Option | Default | What it does |
|---|---|---|
| Punch Min Speed | 1.5 m/s | How fast your real hand must move for a touch of your hand or arm to count as a punch (0 = every touch). Keeps enemies from disarming themselves by running into your hand |

*Clash of Might*

| Option | Default | Range | What it does |
|---|---|---|---|
| Clash Enemy Reach | 2.5 m | 1–4 m | How close the enemy must be |
| Clash Flash At Swing Top | on | | The flash comes when the blade is raised all the way, just before the strike; off: as soon as the wind-up starts (more warning) |
| Clash Weapon Weight | 100× | 1–200× | How much heavier your weapon gets while the blades are locked |
| Clash Hold Style | Spring | Spring, Hard | Spring: your blade gives a little and springs back to that point. Hard: it stops dead |
| Clash Hold Slack | 0.02 m | 0–0.1 m | How far your held blade moves freely around that point before the hold catches it |
| Clash Hold Spring Strength | 3 | 1–10 | Spring only: how firmly it pulls your blade back (higher is firmer) |
| Clash Hold Spring Damping | 0.5 | 0–1 | Spring only: 0 bounces a while, 1 settles without a bounce |
| Clash Hold Rotation | off | | Your held blade also cannot turn around that point |
| Clash Hold Briefly | off | | Hold your blade only for the first moment, to catch your swing; then only its weight holds it |
| Clash Hold Time | 0.3 s | 0.1–1 s | How long the hold lasts with Clash Hold Briefly |
| Clash Keeps Blade In Front | on | | If your blade slips past the enemy's blade during a lock and the blades no longer touch, it is let back through to your side |
| Clash Enemy Wind Force | 20 N·m | 0–100 N·m | How hard the enemy turns its weapon while it winds (what you feel of it) |
| Clash Contact Distance | 0.1 m | 0.02–0.3 m | Up to this distance the blades count as touching |
| Clash Contact Grace | 0.3 s | 0–1 s | How long the blades may part without your winding starting over |
| Clash Wind Out To The End | on | | A sword you wind out comes along on your blade and flies off when your sweep stops. Off: it flies the moment you have wound far enough |
| Clash Enemy Hand Spacing | 0.09 m | 0.05–0.15 m | How far apart the enemy's two hands sit; on a short handle the second hand holds the pommel |
| Clash Enemy Grip Blend | 0.15 s | 0–0.5 s | How long the enemy's second hand takes to reach the handle and to let go |

*Disarm Strike*

| Option | Default | Range | What it does |
|---|---|---|---|
| Disarmed Shock Time | 2 s | 1–15 s | How long a disarmed enemy stays frozen in shock |
| Disarmed Back Off Time | 2 s | 1–15 s | How long a disarmed enemy backs away |
| Disarmed Cower Time | 5 s | 1–15 s | How long a disarmed enemy cowers. After any reaction it goes to pick up a weapon |
| Drop Fling Force | 3 m/s | 0–10 m/s | How far a knocked-out weapon flies (0 = it just drops) |
| Body Hit Chance Female | 0 % | 0–100 % | First body hit chance for female enemies |
| Body Hit Chance Smaller | 0 % | 0–100 % | First body hit chance for enemies shorter than you |
| Smaller By | 0 cm | 0–50 cm | How much shorter an enemy must be for the chance above |
| Swing End Hold | 0.5 s | 0–1.5 s | How long after a wide swing the enemy still holds its end and can be disarmed |
| Swing End Min Arc | 100° | 0–180° | How wide a swing must be: how far its blade turns from where the strike began |

The highest chance that fits the enemy applies. Base 0 % with a female chance of 25 % means only female enemies drop
on body hits.

*Charge Stagger*

| Option | Default (Gamey) | Realistic | Range | What it does |
|---|---|---|---|---|
| Charge Stagger Chance | 100 % | 75 % | 0–100 % | Chance that a charge hit staggers |
| Charge Speed Threshold | 4 m/s | 5.5 m/s | 1–8 m/s | How fast you must run (walking ≈ 2.8, full sprint ≈ 6) |
| Charge Speed Window | 0.5 s | 0.15 s | 0–1 s | How long before the hit your top speed still counts |
| Charge Min Swing Speed | 1 m/s | 3 m/s | 0–10 m/s | How fast the hit itself must be |
| Charge Stagger Strength | Full | Medium | Light, Medium, Full, Knock Down | How hard the enemy is staggered |
| Charge Stagger Duration | 2.5 s | 1.25 s | 0.5–5 s | How long the enemy counts as staggered (for disarms); how long a knocked-down enemy stays down |

The Charge Stagger Preset (in the Charge Stagger tab) sets these six values; changing one shows *Custom*.

*Adrenaline*

| Option | Default | Range | What it does |
|---|---|---|---|
| Adrenaline Meter Max | 100 | 50–300 | Points for a full meter |
| Adrenaline Per Hit | 5 | 0–50 | Points per blow you land on a living enemy. One swing counts once, however often it touches |
| Adrenaline Per Block Or Parry | 10 | 0–50 | Points per enemy attack you stop |
| Adrenaline Per Damage Taken | 5 | 0–50 | Points per hit you take |
| Adrenaline Per Charge Stagger | 15 | 0–50 | Points per charge stagger |
| Adrenaline Per Disarm | 15 | 0–50 | Points per disarm |
| Adrenaline Per Dodge | 10 | 0–50 | Points per enemy swing you dodge |
| Dodge Min Speed | 2 m/s | 0.5–6 m/s | How fast your head must move for a dodge |
| Adrenaline Per Catch | 10 | 0–50 | Points per knocked-out weapon caught in the air |
| Catch Max Air Time | 3 s | 0.5–5 s | How long after the disarm a catch still counts |
| Adrenaline Per Clash Win | 25 | 0–50 | Points for a won Clash of Might (also the simple one) |
| Adrenaline Per FS Parry Deathblow | 25 | 0–50 | With the mod FSParry Rekindled: points for its deathblow, the last block in Posture (Sekiro) mode. 0 = off |
| Adrenaline Per FS Parry Posture Block | 0 | 0–50 | With FSParry Rekindled: points for each block that counts in Posture mode, before the last one |
| Adrenaline Per FS Parry | 0 | 0–50 | With FSParry Rekindled: points for each of its standard parries (Default mode) |
| Adrenaline Per FS Parry Stagger | 0 | 0–50 | With FSParry Rekindled: points for each of its stagger parries (Stagger mode) |
| Critical Hyperfocus Time Scale | 0.1 | 0.05–0.5 | World speed in Hyperfocus |
| Critical Slow Time Scale | 0.5 | 0.25–0.75 | Speed in Slow Time |
| Critical Knockback | 8 m/s | 0–20 m/s | How hard the critical throws the enemy |
| Execution Window | 5 s | 1–15 s | How long a kneeling enemy waits for the finish |
| Kneel After No Hit | 2 s | 0.5–5 s | Seconds without a hit before it kneels |
| Kneel After Light Hits | 2 | 1–10 | Light hits before it kneels |
| Kneel Max Distance | 3 m | 1–15 m | Only an enemy this near you kneels |
| Adrenaline Vignette Hue | 6° | 0–40° | 0 = red, 40 = orange |
| Adrenaline Vignette Streaks | 70 | 2–100 | Streaks per frame |
| Adrenaline Vignette Streak Length | 0.4 | 0.1–0.6 | How far they reach in |
| Adrenaline Vignette Frame Rate | 25 fps | 5–60 fps | How fast they flicker |
| Adrenaline Ring Distance | 2.0 cm | -10–15 cm | Where the wrist ring sits along your arm: higher = further up the forearm, negative = towards the fingers |
| Adrenaline Ring Radius | 4.0 cm | 2–8 cm | How wide the ring is |
| Adrenaline Ring Line Width | 0.5 cm | 0.2–2 cm | How thick its line is |
| Adrenaline Ring Palm Offset | 0.0 cm | -5–5 cm | Moves the ring towards your palm (+) or the back of your hand (-) |
| Adrenaline Ring Thumb Offset | 0.0 cm | -5–5 cm | Moves the ring towards your thumb (+) or your little finger (-) |

*Adrenaline Magic*

| Option | Default | Range | What it does |
|---|---|---|---|
| Magic Fire Radius | 3 m | 0–10 m | How far around the burning enemy others catch fire |
| Magic Fire Spread Heat | 50 | 0–100 | How much heat they get (100 = they burn up too) |
| Magic Lightning Radius | 5 m | 0–15 m | How far the bolt jumps |
| Magic Lightning Shock | 4 s | 0.5–10 s | How long the others are shocked |
| Magic Gravity Radius | 4 m | 0–15 m | How far around you enemies are flung |
| Magic Gravity Force | 12 m/s | 2–30 m/s | How hard they are flung |
| Magic Telekinesis Throw | 3× | 1–6× | How much harder a thrown enemy flies |
| Magic Telekinesis Impact Time | 3 s | 0.5–10 s | How long after the throw an impact still kills (game time: the critical's slow-motion stretches it) |

*Parry*

| Option | Default | Range | What it does |
|---|---|---|---|
| Counter Stagger Duration | 1.5 s | 0.5–5 s | How long a countered enemy counts as staggered (time to disarm it) |
| Parry Speed Window | 0.2 s | 0.05–0.5 s | How long before the parry your hand's speed counts |
| Power Parry Sound Volume | 50 % | 0–100 % | How loud the power parry's sound is |

*Overswing*

| Option | Default | Range | What it does |
|---|---|---|---|
| Overswing Push Window | 1 s | 0.2–2 s | How long after its swing a push or a pull still makes it fall. A hit on its blade keeps Swing End Hold |
| Overswing Max Angle | 45° | 15–180° | How far your move may be off the way it swung (180 = any direction) |
| Overswing Fall Strength | 0.3× | 0.1–2× | How hard its upper body is pushed over, for each m/s of your move. Its feet stay, so it stumbles and falls |
| Overswing Min Fall Speed | 1.5 m/s | 0–4 m/s | How hard its upper body is pushed over at least. Below about 1.5 it may only sag instead of falling |
| Overswing Max Fall Speed | 2 m/s | 0.5–6 m/s | How hard its upper body is pushed over at most |
| Overswing Down Time | 2 s | 0–5 s | How long the fallen enemy stays down before it gets up (0: as soon as the game lets it) |

## Reporting bugs

Turn on *Debug Logging*, play until the problem shows, and send the
`Player.log`. On Windows it is in
`%USERPROFILE%\AppData\LocalLow\Warpfrog\BladeAndSorcery\`.

## For mod authors

Other mods can add to the Adrenaline meter without a hard dependency, by finding this method through reflection:

```csharp
// DMCS.Adrenaline in DMCS.dll; returns false when Adrenaline is off, amount <= 0 or the window is already open.
public static bool AddExternal(float amount, string source)
```

This name and signature stay stable.

## Development

Build steps, the game APIs used, how each mechanic works inside, the automated in-game tests and the test log are in
[`docs/IMPLEMENTATION.md`](docs/IMPLEMENTATION.md). The full spec is in `CLAUDE.md`.
