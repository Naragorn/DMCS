# Nexus release kit

What goes onto the DMCS page on Nexus Mods (https://www.nexusmods.com/bladeandsorcery). Texts are in English for Nexus.

| File | Nexus field |
|---|---|
| `summary.txt` | Brief overview (shown in search results; 263 characters) |
| `description.bbcode` | Detailed description (BBCode; no tables, Nexus BBCode has none) |
| `changelog.txt` | Changelog of the version |
| `images/` | Mod images: 16:9, 1920x1080, at least five; the first is the thumbnail |
| `images/banner.png` | Header image, 1400x400 |

Nexus rules that matter here (help.nexusmods.com, File Submission Guidelines, read 2026-12-06):
- Videos are YouTube links only (Media section); no video files on the page.
- Generative AI use must be tagged; undisclosed use can be moderated. DMCS's code was written with Claude, so the tag
  applies (Nadi's call how to word it).
- Claims on the page must be true and backed. Mark what is untested in VR as "testing".
- No copyrighted files: nothing of Dark Messiah is shipped; it is read from the player's own install at runtime.

## Upload fields

- Game: Blade & Sorcery. Category: Gameplay (to check in the form). Requirements: none.
- File: `dist/DMCS-<version>.zip` from `tools/package.sh` (unpacks to `DMCS/` for the Mods folder).
- Permissions, donation settings, tags: Nadi.

## Pictures

`images/`: nine stills at 1920x1080 and the banner at 1400x400, taken 2026-12-06 from harness films on game 1.4.1
(runs `artifacts/harness/20261206-162249` and `-163031`, the film scenarios at width=1920 height=1080 fps=30).
Order = upload order; `02-fire` is the thumbnail candidate, the banner is cut from it.

| File | Shows | Film |
|---|---|---|
| 01-fatality | an enemy thrown by the adrenaline critical | adrenaline-2-critical-npc |
| 02-fire | fire critical, the enemy burns up | magic-2-fire-full-npc |
| 03-charge | an enemy falling from a charge hit | charge-2-sprint-npc |
| 04-disarm | the sword knocked out of a staggered hand | disarm-2-staggered-npc |
| 05-power-parry | power parry | parry-3-power-side |
| 06-overswing | an enemy stumbling over its own swing | push-side (step3i-overswing) |
| 07-giving-up | an enemy kneeling, looking up | step4c-b-looking-up-npc |
| 08-finisher | finisher on a downed enemy | finisher-2-downed-side |
| 09-lightning | lightning critical | magic-3-lightning-full-npc |

Limits: third-person harness pictures, not the VR view; the player's body is a bald stand-in. No picture of Clash of
Might yet: `harness/films/clash-film.txt` still films the old push rounds and needs a rewrite for the bind.

## Before upload

- Version number and manifest (`src/DMCS/manifest.json`, README beta note, `docs/BETA-TESTING.md` "New in").
- Full harness suite on 1.4.1 (Linux harness runs 1.4.1 since 2026-12-06, read in Player.log; the Windows suite of
  2026-12-06 noted 1.4.0). Then say "tested on 1.4.1" in README and description.
- `tools/package.sh`, then the zip into a clean Mods folder once.
