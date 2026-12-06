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

## Pictures: shot list

Harness films at 1920x1080 (the film scenarios in `harness/films/` with `width=1920 height=1080`), one still or GIF per
feature, picked from the films:

1. Fatality: limb off in slow motion (`adrenaline-film`, critical) - thumbnail candidate.
2. Charge Stagger: the sprint hit (`charge-film`).
3. Disarm: the sword flying out of a staggered hand (`disarm-film`).
4. Adrenaline signals: red streaks and wrist ring, first-person view (`step10-a-no-flicker` films or a new one).
5. Lightning jumping between enemies (`magic-outcomes-film`).
6. Power parry (`parry-outcomes-film`).
7. Clash of Might: the flash star before a big swing. The bind itself has no film yet: `clash-film` still films the
   old push rounds (2026-11-24) and needs a rewrite first.
8. Finisher stab on a downed enemy (`finisher-outcomes-film`).
9. Overswing: an enemy stumbling over its own swing (`step3i-overswing` films it; new since 2026-12-05).
10. Giving up: the three surrender poses (`step4c-b-surrender-poses`).
Banner: a wide crop of 1 or 3 with the title.

## Before upload

- Version number and manifest (`src/DMCS/manifest.json`, README beta note, `docs/BETA-TESTING.md` "New in").
- Full harness suite on the current game. Windows' Player.log shows 1.4.1 since 2026-12-05, the Windows suite of
  2026-12-06 noted 1.4.0: which one the harness ran is to be checked.
- `tools/package.sh`, then the zip into a clean Mods folder once.
