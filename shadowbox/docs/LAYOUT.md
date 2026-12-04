# SHADOWBOX — folder layout

Status: **PROPOSAL, not applied.** Nothing has been moved. Waiting on Karam's yes (Phase B).

## Why flatten at all

Three reasons, all concrete:

1. **Duplicate folders.** `shadowbox\pi` and `shadowbox\shadowbox code\pi` both exist. So do `shadowbox\opponent` (empty) and `shadowbox code\opponent` (the real one). Right now "the pi folder" is ambiguous, which is exactly the kind of thing that makes you copy the wrong `features.py` to the Pi at 2 a.m.
2. **The space in `shadowbox code`** means every command needs quoting, and `cd shadowbox code` fails silently-ish in cmd. It also breaks some tooling that splits paths on spaces.
3. **The Python scripts use relative paths** (`data/dataset.npz`, `results/results.csv`). They only work when run *from inside* the right folder, so the folder's name and depth end up baked into every instruction in `START_HERE.md`. Settling it once now means the instructions stay valid.

## Proposed final layout

```
shadowbox\
├── pose\              <- from "shadowbox code\pose"   (14 .py, data\, results\)
├── opponent\          <- from "shadowbox code\opponent" (10 .py, 2 .yaml)
├── pi\                <- from "shadowbox code\pi" + the two files already in shadowbox\pi
├── unity_scripts\     <- from "shadowbox code\unity_scripts"  (reference copies of the C#)
├── SHADOWBOX\              <- unchanged, stays exactly where it is
├── docs\              <- STATE.md, LAYOUT.md, CHANGELOG.md, ASSET_LICENSES.md
├── learn\             <- the teaching notes (01_..., 02_..., ...)
├── reports\           <- setup_notes.md and the final report material
├── START_HERE.md
└── .gitignore
```

## Exact moves, file by file

| # | From | To | Note |
|---|---|---|---|
| 1 | `shadowbox code\pose\*` | `shadowbox\pose\` | 14 .py + empty `data\raw\`. `__pycache__` dropped, not moved. |
| 2 | `shadowbox code\opponent\*` | `shadowbox\opponent\` | Destination is currently **empty**, so nothing is overwritten. |
| 3 | `shadowbox code\pi\*` | `shadowbox\pi\` | Destination already holds `fps_test.py` and `pose_landmarker_lite.task`. **No name collisions** — the 8 incoming files are `pi_main.py`, `features.py`, `ood_runtime.py`, `fallback.py`, `bench_pi.py`, `bench_policy_pi.py`, `bench_tflite.py`. Both existing files are kept. |
| 4 | `shadowbox code\unity_scripts\Pi Links\PiLink.cs` | `shadowbox\unity_scripts\part6\PiLink.cs` | Folder renamed to drop the space. |
| 5 | `shadowbox code\unity_scripts\Shadowbox Agent\ShadowAgent.cs` | `shadowbox\unity_scripts\part5\ShadowAgent.cs` | Same. |
| 6 | `shadowbox code\.gitignore` | merged into `shadowbox\.gitignore` | See below. |
| 7 | *(then)* `shadowbox code\` | deleted, only once it is empty | I will show you it is empty before deleting. |

Done with `git mv` where the file is tracked, so history survives. `shadowbox code\` is currently **untracked** (`?? "shadowbox/shadowbox code/"`), so in practice these are plain moves and there is no history to lose.

## Separately: the two C# files must also go INTO the Unity project

This is not a move, it is a **copy**, and it is what unblocks Parts 5 and 6:

| From | To (inside Unity) |
|---|---|
| `unity_scripts\part5\ShadowAgent.cs` | `SHADOWBOX\Assets\Scripts\part5\ShadowAgent.cs` |
| `unity_scripts\part6\PiLink.cs` | `SHADOWBOX\Assets\Scripts\part6\PiLink.cs` |

Unity only compiles what is under `Assets\`. Until this copy happens, those two files are just text on disk — which is why they have never been compiled. Keeping the `unity_scripts\` copy as well is deliberate: it is the reference copy the guides refer to. **Risk:** two copies drift apart. Mitigation — `SHADOWBOX\Assets\Scripts\` is the live one, `unity_scripts\` is documentation; `docs\CHANGELOG.md` records any edit to either.

## Proposed `shadowbox\.gitignore` (merged)

```gitignore
miniconda/

# Python
__pycache__/
*.pyc

# Part 4 data and results (large, regenerable, and YOUR recordings - never committed)
pose/data/raw/
pose/data/*.npz
pose/results/

# Part 5 training output
opponent/data/
opponent/results/
results/

# Part 6 logs
SHADOWBOX/rtt_log.csv
SHADOWBOX/match_log.csv

# Unity generated
SHADOWBOX/[Ll]ibrary/
SHADOWBOX/[Tt]emp/
SHADOWBOX/[Oo]bj/
SHADOWBOX/[Bb]uild/
SHADOWBOX/[Bb]uilds/
SHADOWBOX/[Ll]ogs/
SHADOWBOX/[Uu]ser[Ss]ettings/
SHADOWBOX/*.csproj
SHADOWBOX/*.sln

# Large art (~300 MB of FBX). Keep GitHub small.
SHADOWBOX/Assets/Models/
SHADOWBOX/Assets/Animations/
SHADOWBOX/Assets/Characters/
SHADOWBOX/Assets/ThirdParty/
```

Two things to flag honestly:

- **`game\game.gitignore` is misnamed.** It has the right content but git never reads a file called `game.gitignore`, so **right now none of the Unity junk is ignored** — `git status` is offering you `Assets/Characters/`, `Assets/Models/`, `Assets/Animations/` and the whole lot. The fix above folds its rules into the project-root `.gitignore` with a `SHADOWBOX/` prefix.
- **Ignoring `Assets/Characters/` is a judgement call.** It keeps ~300 MB of Mixamo FBX out of GitHub, which is right for a course repo. The cost: cloning this repo will **not** give you a runnable game — the fighters, referee and ring girls would be missing. That is normal for Unity projects with licensed art, but it needs to be said in the README so a marker is not confused. If you would rather the repo be self-contained, the alternative is Git LFS, and I would set that up instead.

## Decision log

| Date | Decision | By |
|---|---|---|
| 2026-12-02 | Layout proposed, awaiting approval | Claude |

---

## CURRENT script layout (2026-12-03) — this section supersedes the tables above

The `part4` / `part5` / `part6` / `part7` folders are **gone**. They named the order the course
material introduced things, which told you nothing about what a file does once the project was
finished. Scripts are now grouped by responsibility:

```
SHADOWBOX\Assets\Scripts  Gameplay\       Moves.cs          the 16 moves and their frame data
                   Fighter.cs        one boxer: state, animation, hit resolution, the 24-float observation
                   Match.cs          rounds, states, scoring, the walk-outs and corner breaks
                   ComboSystem.cs    input buffer, punch chaining, combo names, hit-stop
  Arena\          RingBuilder.cs    the ring itself
                   ShowBuilder.cs    crowd, jumbotron, corners, ring girl, entrances, camera crew
                   ArenaDressing.cs  truss, barricades, entrance ramp, HDRI, photo-scanned PBR
  Presentation\   ShowGraphics.cs   lighting, post-processing, quality tiers, HUD
                   CameraFollow.cs   the match camera
                   GameAudio.cs      every sound, all synthesised; optional custom music
  Training\       ShadowAgent.cs    the ML-Agents agent (training scene only)
  Networking\     PiLink.cs         UDP link to the Raspberry Pi
```

**All 12 files were moved with `AssetDatabase.MoveAsset`, not by hand.** That matters: moving a
`.cs` without its `.meta` gives it a new GUID, and every scene reference to that component breaks —
which is exactly how the fighter went invisible earlier in this project. Verified afterwards: 12
moved, 0 failed, every `.cs` still paired with its `.meta`, 0 compile errors, and the three empty
`partN` folders removed only after confirming each held 0 assets.

Older sections of this file and the historical entries in `CHANGELOG.md` still say `part5\` and
`part6\`. Those are left alone on purpose — they record what was true at the time.
