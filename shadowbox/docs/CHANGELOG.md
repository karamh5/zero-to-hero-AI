# SHADOWBOX — CHANGELOG

---

## 2026-12-03 (final pass)
- OOD monitor found to fire on 100 % of real human decisions. `--fallback auto` now only logs unless the monitor has `live: true`.
  Added `pi_main.py --log-states`, `opponent/ood_live.py` (refit on real play), `opponent/human_proxy.py` (camera-player proxy), `docs/OOD_MONITOR.md`.
- `PiLink` sends a fight flag `f`; `pi_main.py` skips non-fight states. `pi_opponent_log_*.csv` gained a `fight` column. (C# not compiled by me.)
- Energy section of the report replaced by a cited upper bound; Outstanding table updated.
- Added `pose/pareto.py` + `pose/results/pareto.png`, `pi/workout_summary.py` + `docs/WORKOUT_LOG.md`, `docs/GENAI_DECLARATION.md`.
- Added `docs/FINAL_REPORT.md`, `SUBMISSION.md`, `README.md`; copied live logs to `reports/pi_live/`.

## 2026-12-03 (night 10) — Damage rebalance: uppercuts > hooks > jabs

`Moves.cs` damage (health is 100): LeadHook 10 -> **18**, RearHook 12 -> **21**, LeadUpper 11 -> **24**, RearUpper 13 -> **28**. Jab (4) and the body shots are unchanged.
Uppercuts hit about 6-7x a jab; hooks about 25% under the matching uppercut. Stamina costs and timings are unchanged.

Side effects to know: the move table is shared, so **the opponent hits harder too**, and the Training scene uses the same numbers. The PPO policy was trained on the old damage and still plays, but it
was not retrained for this. Combo multipliers (up to 1.45x) stack on top, so a late rear uppercut in a combo does about 40.

Not compiled or run by me.


---

## 2026-12-03 (night 9) — Camera punches never landed: the fighter stopped just out of reach

Karam: on camera, none of the punches land even right next to the opponent, but they do on keyboard or pad.

**Not the radius.** `Fighter.Resolve` ignores the controller entirely. With `gloveCheck` off (and `analyticHits` off) a punch lands when the flat distance to the opponent is
at most `maxPunchRange`; `hitRadius` is only used when `gloveCheck` is on. The rule is identical for camera, keyboard and pad.

**Cause.** The Show scene stores `maxPunchRange: 1.3` (the script default is 1.6). `PiLink.advanceRange` was 1.35, so the auto-walk stopped the fighter at 1.35 m - 5 cm outside
his own reach - and guarded there. Every punch started from out of range and missed. Keyboard and pad players can keep walking to `minGap` (1.1 m), so they were fine.

**Fix (`PiLink`).** The stopping distance is now `min(advanceRange, player.maxPunchRange - 0.12)`, measured as flat distance like `Fighter` does (the old code included height). With
the scene's 1.3 m that is 1.18 m, just above the 1.15 m where `Fighter` stops walking. `advanceRange` default lowered to 1.2; the scene still stores 1.35 but the clamp makes it irrelevant.
If you ever raise `Max Punch Range`, the camera fighter follows automatically.

Not compiled or run by me.


---

## 2026-12-03 (night 8) — Cross removed from the player; rear-hook fix made permanent

Karam confirmed on the USB camera: the camera is inverted and **Swap Hands works**; the cross never registers, the jab only sometimes.

**Cross removed from the player's moves** (the move table and the opponent's AI are untouched - the PPO policy has a 16-move action space and removing
one would mean retraining it):
- `PiLink.removeCross` (on by default): drops Cross and BodyCross from the camera. It runs **after** `swapHands`, deliberately: on an inverted camera the classifier's
  "cross" is really your jab, so dropping it before the swap would discard your real jabs.
- `Fighter.ReadHuman`: pad East button and keyboard K no longer throw a cross.
- `ComboSystem` combo book: the six combos containing a cross are gone (left: JAB-UPPER-HOOK, HOOK-UPPER-HOOK, DOUBLE HOOK, DOUBLE UPPERCUT).
- Not changed: `pi_main.py` still classifies "cross"; its detections still use up the 0.5 s punch cooldown, which may be part of why the jab only registers sometimes.

**Rear-hook fix is now permanent, with no menu item.** `SHADOWBOX > Fix Rear Hook` was deleted (`Editor/FixRearHook.cs`). Its effects remain and were verified: `Assets/Animations/08_RearHook_Mirrored.fbx`
has Mirror on, and Show, Training and PunchTest each reference it. Note `Assets/Animations/` is gitignored like the other clips, so the mirrored file exists on this PC only.

Not compiled or run by me.


---

## 2026-12-03 (night 7) — Rear hook animated the wrong arm

Karam: the lead hook and the rear hook both looked like the rear hook.

**Measured** by reading the rotation curves out of each `Assets/Animations/*.fbx` (total rotation range of the left vs right arm chain):

| clip | left arm | right arm | arm it moves |
|---|---|---|---|
| 05 Jab | 416 | 116 | left (correct, lead) |
| 06 Cross | 420 | 414 | unclear - both arms move |
| 07 LeadHook | 364 | 133 | left (correct) |
| **08 RearHook** | **395** | **128** | **left - wrong, should be right** |
| 09 LeadUpper | 512 | 214 | left (correct) |
| 10 RearUpper | 193 | 592 | right (correct) |
| 11 BodyJab | 484 | 133 | left (correct) |
| 12 BodyCross | 334 | 494 | right (correct) |

**Fix:** menu `SHADOWBOX > Fix Rear Hook (mirror the lead hook)` (`Assets/Editor/FixRearHook.cs`). Copies `07_LeadHook.fbx` to `08_RearHook_Mirrored.fbx`
with the Humanoid *Mirror* import option on (the rigs are Humanoid, `animationType: 3`), and assigns it as `clips[RearHook]` on every fighter in
Show, Training and PunchTest. `08_RearHook.fbx` is left on disk, so it is reversible. The cross is not touched: it may be fine (a cross swings the
rear hand while the lead hand guards), but I have not confirmed it looks right.

Not compiled or run by me; I have not seen the animation.


---

## 2026-12-03 (night 6) — Swap hands, and menu items to switch scenes

- **`PiLink.swapHands`** (Inspector checkbox, off by default): swaps every lead punch with its rear partner (Jab/Cross, LeadHook/RearHook,
  LeadUpper/RearUpper, BodyJab/BodyCross) as it arrives. Reason: Karam's lead uppercut often came out as the rear one. Cause not established -
  a mirrored USB camera or the other stance are both possible; `pi_main.py` labels lead as the R hand while Unity's Jab uses the left hand. In the practice
  scene, **H** flips it live and the panel shows the state.
- **Menu:** `SHADOWBOX > Open Main Game (Show scene)` and `SHADOWBOX > Open Punch Test (already built)`.
- Not compiled or run by me.


---

## 2026-12-03 (night 5) — Punch test ground

A bare practice scene for testing camera punches: your fighter, a flat ring, a dummy that stands still, and a panel that lists every
punch Unity actually receives from the camera link.

- **`Assets/Editor/PunchTestSetup.cs`** - menu **SHADOWBOX > Punch Test Ground**. Builds `Assets/Scenes/PunchTest.unity` as a *copy* of
  `Show.unity` (saved under a new name; Show and Training are never saved or changed): switches off the `Show` and `ShowGraphics` objects,
  sets `Match` to plain mode (no loading screen, no entrance, one round that never times out), sets `PiLink` to camera control / `ThisPC` / dummy,
  and adds the rig below. Re-running it rebuilds the scene.
- **`Assets/Scripts/Gameplay/PunchTestRig.cs`** - on-screen panel (camera script sending?, link OK + ms, punches received, last 8 with names). Refills
  the dummy's and your health below 40 and keeps your stamina full.
- **`PiLink`**: `Practice Dummy` (opponent stands still), `punchCount` / `lastPunch` (what the link delivered), `ScriptSending` / `LinkAlive`.

Not compiled or run by me.


---

## 2026-12-03 (night 4) — Endless repeating punch on camera control: found and fixed

Karam: the fighter walks at the opponent but keeps punching while he does nothing in front of the camera.

**It was not the camera.** `pi/workout_log_laptop_cam.csv` shows 13 punches in 35 s, mixed types, gaps of 0.5-10 s. The repeating was in Unity.

**Cause (`ComboSystem.Watch`).** A guard added earlier made it `return` without writing anything while a punch was playing, so Block would not
cancel it. But `Fighter` keeps the last requested move in `wanted`, so the punch itself stayed wanted. The frame the punch ended, `Fighter.Tick`
reset to Idle and `Act(wanted)` immediately threw the same punch again. `Watch` saw a punch in progress again, returned again, and it never stopped.
One real punch (or one misread) was enough to start the loop - which also explains the earlier lead-uppercut spam.

**Fix.** While a punch plays, write `Move.Idle` instead of nothing. `Fighter.Act` only allows a cancel for a move that is neither Idle nor the
current one, so Idle cannot interrupt the punch, and it clears the request so nothing repeats. One line plus a comment in `ComboSystem.cs`.

Not compiled or run by me.


---

## 2026-12-03 (night 3) — Hold Space for 3 s to skip the intro

`Match.cs`. During the first round's build-up (walk-ins, round sign, 3-2-1) a **SKIP / hold SPACE** label and a ring appear in the bottom-right
corner. Holding Space fills the ring clockwise from 12 o'clock over 3 s; releasing drains it at twice the fill speed. When it completes, the
entry clip and song are cut, both fighters are put on their start marks, and the match goes straight to **Fight** (bell, "go", fight music).

- Only round 1 can be skipped, and only when `Show Mode` is on. Later rounds are already short.
- Inspector: `Hold To Skip` (on by default) and `Skip Hold Seconds` (3) on the `Match` component.
- The ring is drawn from 72 short IMGUI bars because IMGUI has no arc primitive.
- Not compiled or run by me.


---

## 2026-12-03 (night 2) — Camera mode: the game steers, the camera only punches

Karam, on a USB camera: the fighter walked backwards on its own and kept throwing one lead uppercut.

- **Backwards walking removed.** With `Auto Advance` on (default) the camera's movement is now ignored completely - forward, back and
  side steps. The fighter always walks towards the opponent (he already turns to face him every tick) and guards once inside
  `Advance Range`. Pad and keyboard keep free movement. `Ignore Side Steps` is gone: it is covered by this.
- **Lead-uppercut spam: cause not established.** Unity only throws a punch when the Python script sends one, and the script allows at most
  one every 0.5 s, so the classifier was reporting it. The `--show` window now prints the last guess and its confidence, so the next test shows
  whether it is the classifier or Unity.
- **Camera numbering.** `Laptop Camera Index` in Unity is only a label; the number that matters is the one given to `run_laptop_cam.bat`.
  On Karam's machine 0 is the USB camera and 1 the built-in one.


---

## 2026-12-03 (late) — Unity compile error fixed, laptop-camera option, auto-advance fix

**Compile error (the "Safe Mode" dialog).** `PiLink.cs` line 193 had a Windows path inside a C# string
(`pi\pi_main.py`, `docs\HOW_TO.md`). `\p` and `\H` are invalid escapes, error CS1009, and it was the **only** error in
Unity's Editor.log. Paths in that message now use `/`. I also scanned every `.cs` file for invalid string escapes: none left.
Not compiled by me; Unity has not been opened since.

**Laptop camera.** `PiLink` has **Vision Source** (`RaspberryPi` / `ThisPC`) and a new **Laptop Camera Index**
(0 = built-in webcam, 1+ = USB). New `pi\run_laptop_cam.bat [index]` runs `pi_main.py` locally against it with the
`shadowbox` conda env, no SSH bridge. The on-screen status shows which camera is selected. Documented in `HOW_TO.md`.

**Fighter never walked on camera.** `pi_main.py` reports Block as its default stance, but `autoAdvance` only fired on Idle, so the
fighter guarded in place. Block now counts as "not punching" for auto-advance.

**Already in place from the previous session, re-checked:** side-steps from the Pi are ignored (`Ignore Side Steps`, default on) and
slips are off in `pi_main.py` (`--slips` re-enables), so the weaving is gone; `ComboSystem` no longer overwrites a punch in progress with Block;
the opponent handicap (punch speed 0.70, 0.85 s minimum gap) applies only when `Pilot Player From Pi` is ticked.

**Doc fix.** `HOW_TO.md` had `python pi<VT>iew_pi.py` (a vertical-tab character where `\v` was). Now `pi\view_pi.py`.


---

## 2026-12-03 — Unity project folder renamed `game` → `SHADOWBOX`

Karam asked for the Unity project folder to carry the project name. `productName` in
`ProjectSettings.asset` was already `SHADOWBOX`; only the folder and solution file changed.

| Change | Detail |
|---|---|
| Folder | `shadowbox\game\` → `shadowbox\SHADOWBOX\` (same-volume rename, contents untouched) |
| Solution | `game.slnx` → `SHADOWBOX.slnx` |
| `*.csproj` | absolute `Analyzer` paths rewritten to `...\shadowbox\SHADOWBOX\Library\...` (Unity regenerates these anyway) |
| `.gitignore` | every `game/` rule → `SHADOWBOX/` |
| Docs, `START_HERE.md`, `learn\`, `opponent/analyze.py` | `game\` / `game/` paths → `SHADOWBOX`. Older entries below now show the new folder name. Mentions of the old deleted `game\game.gitignore` were left as history. |

Not touched: `build\*\game_BurstDebugInformation_DoNotShip` (build output, regenerated by the next build).
Verified: all 63 other git-tracked files under the old folder exist at the same path under `SHADOWBOX\`.
Not committed.

**Manual step:** Unity Hub remembers the old path. Hub → Add → *Add project from disk* → select `shadowbox\SHADOWBOX`. Unity will re-import part of `Library` on first open.


---

## 2026-12-03 (night) — Camera control was unplayable: three bugs and a handicap

Karam, with `Pilot Player From Pi` ticked: the camera does not come on, the opponent stops moving
entirely, and his own fighter never walks towards anyone.

### 1. The opponent froze — a real bug

`PiLink.Start` did `opponent.controller = Controller.External;` **unconditionally**, and `Update`
did `if (Time.time - lastOppMsg > 1.0f) opponent.Request(Move.Idle);`. So with no Pi running, the
opponent was handed to an external brain that did not exist and then told to do nothing, forever.
He stood still and the game looked broken.

Now, if nothing arrives for `piTimeout` (1.5 s), he is handed to a **local bot**
(`opponentFallback`, default `BotAdvance`) and the match carries on. He is handed back to the
policy the moment packets resume.

### 2. The player never advanced — a design gap, not a bug

Punching at a camera carries no steering with it. The pose model emits a punch class; there is no
stick and no WASD. So unless the Pi happened to send a movement move, the fighter stood at his
start mark and nothing could ever reach.

`PiLink.autoAdvance`: when the held move is `Idle`, walk forward if the gap is over
`advanceRange` (1.35 m, inside `analyticReach` 1.45 so punches land), otherwise `Block`. That also
delivers the behaviour Karam asked for earlier — guard by default whenever not punching.

### 3. The camera "not turning on" is not a bug

Unity cannot start the Pi's camera. `PiLink` only *listens* on a UDP port; `pi_main.py` running on
the Pi is what opens the camera. Ticking the box with nothing running on the Pi is a dead link that
looks identical to a crash.

Fixed as a **reporting** problem, which is what it was. The bottom-left corner now reads either
`PI LIVE | n packets | RTT ... ms` in green, or in orange:
`PI NOT SENDING - run pi_main.py on the Pi, then ssh_bridge.py here. Opponent is on the backup bot.`

Startup commands, the SSH bridge, the live camera viewer and the fall-back-to-PC-webcam option are
now written out in `docs\HOW_TO.md`.

### 4. Opponent handicap for camera control

The pose classifier needs a full 8-frame window before it can even name a punch — about **1.21 s**
on the Pi at its real 6.6 FPS (`PI_RESULTS.md`). Button input has no such cost. The opponent was
therefore always first, which is the whole reason the fight felt unplayable.

Applied **only** when `Pilot Player From Pi` is ticked:

| | value | effect |
|---|---|---|
| `opponentPunchSpeed` | 0.70 | every opponent punch takes ~43% longer (`total = clip.length / punchSpeed`) |
| `opponentMinGap` | 0.85 s | enforced wait between his punches; a punch inside the gap becomes `Block` |

On pad or keyboard nothing changes — he fights at full speed. The original `punchSpeed` is restored
in `OnDestroy`.

### Also

`START_HERE.md` still told him to pass `--speed-thr 0.782`. The real value after the s05/s06
retrain is **0.693** (`pose/data/speed_thr.txt`). Two occurrences corrected — a stale number in a
copy-paste command is worse than no command.

### Not verified by me

Compiles with 0 errors. Karam is testing.

---

## 2026-12-03 (evening) — Blood, the result card, a tally with no words, and a real loading screen

### New: `SHADOWBOX\Assets\Scripts\Presentation\ScreenFx.cs`

Two full-screen effects, attached to the `ShowGraphics` object alongside `ShowGraphics`,
`ArenaDressing` and `ComboSystem`.

**Blood.** Taking a punch throws blood across the lens. Six splatters are generated procedurally at
startup as **density fields** — overlapping blobs plus thrown-off droplets, multiplied by Perlin
noise so the outline breaks up instead of reading as pasted circles. Colour runs from a thin
`(0.58, 0.045, 0.035)` at the edge to near-black in the thick middle, which is the part that
actually sells it. They are biased towards the screen edges, both because that is where it lands on
a real lens and because it keeps the middle readable while you are still fighting.

It accumulates (`bloodPerHit` 0.42, KO ×1.8), later splatters only appear as it gets worse, and a
red edge wash fades in past 45%. **It is guaranteed to reach exactly zero 5 s after the last hit** —
the level is clamped against `(until - now) / bloodSeconds` every frame rather than decayed by a
rate, so it cannot leave a residue behind. Only *your* blood shows; hits you land do nothing.

**Result card.** On `MatchState.Ended` the arena blurs and pushes in behind a scaled-up
**YOU WIN** / **YOU LOSE** / **DRAW**, with the final health line underneath. The blur is a
`DepthOfField` in **Gaussian** mode on the script's *own* `Volume` at priority 300, above
`ShowGraphics`' stack at 100 — so neither script needs to know about the other and `ShowGraphics`
keeps full control of the normal look. The push-in is 9° of camera FOV, restored on disable. The
wordmark scales from 1.45 down to 1.0 so it lands rather than just appearing.

`Match.externalEndScreen` suppresses the old plain banner, same pattern as `externalHud`.

### Tally: marks only, and it breaks when you get hit

Removed the combo names and the `COMBINATION` / `FLURRY` words from the screen — it is now just
`x` followed by the strokes, e.g. **x III**.

The run now **resets when either fighter is hit**: on every landed punch the victim's chain and
tally are cleared. So a tally only grows on punches landed back to back with nothing coming the
other way, which makes it mean "I am winning this exchange" rather than "time has not run out yet".
The combo *table* still drives damage multipliers; it just no longer prints its name.

`PunchNumber` and `ChainWord` deleted rather than left as dead code.

### Ring girl's sign

Character size **0.3 → 0.18**. The board face is 1.2 × 0.6 and "ROUND 1" at 0.3 ran off both ends.

### Loading screen

"GETTING THE ARENA READY..." and "measuring the punches" are gone. Now: **SHADOWBOX** over a slow
light sweep, a progress bar with a bright leading edge, a soft glow under the fill, tick marks along
the track, hairlines either side, and a percentage. Driven by the existing `loadTimer`, snapping to
100% once both fighters report `Ready`.

### Blood, second pass — the first version rendered as rectangles

Karam: "too thick ... like it should be splatters not rectangles and its too much covering the
screen." All three were the same root cause plus two tuning errors.

**The rectangles.** The first version summed a metaball density field, `f += r^2/d^2`, and
thresholded it. An inverse-square term never actually reaches zero, so across a 192x192 texture the
accumulated floor from ~40 blobs sat just under the threshold — and the Perlin multiplier pushed
large patches over it. The result was a texture that was opaque corner to corner: a red rectangle.

Rewritten to combine droplets with **`max()`** instead of summing. Each droplet is its own
soft-edged disc, so they stay separate shapes, which is what actually reads as spatter. On top of
that the sample point is Perlin-warped before the lookup so no droplet has a clean circular edge,
and the whole thing is multiplied by a **hard radial window** (`1 - smoothstep(0.80, 1.0, r)`) that
forces zero alpha well inside the texture border — so a square edge is now impossible regardless of
what the droplets do.

**Too thick / too much:** `bloodPerHit` 0.42 → **0.16**, per-splatter alpha 0.55–1.0 → **0.40–0.72**,
texture alpha capped at 0.80, splatter size 0.38–0.80 of screen width → **0.13–0.28**, and they are
placed on a ring around the edge rather than scattered over the middle. The full-screen red wash
turned out to be most of the "covering the screen" feeling — it now starts at 70% instead of 45%
and is roughly a third as strong.

### End card shows only the words

Removed the `JOHN CENA 100 - 72 UNDERTAKER` score line; it is just **YOU WIN** / **YOU LOSE** /
**DRAW** now. `subSt` deleted rather than left unused.

### Not verified by me

Compiles with **0 errors**, and all four components confirmed present in `Show.unity` by GUID.
Karam is doing the in-Editor verification.

---

## 2026-12-03 (later still) — Music through the corner, and boxing language on screen

### Music no longer dies at the bell

`GameAudio.FightMusic(false)` was called in two places, and between them the corner break was
silent: once in `EndRound` on *every* round end, and again on entering `MatchState.Break`. The
break call is removed, and `EndRound` now only stops the music when the match is actually over
(`ko || Round >= TotalRounds`). It plays straight through the corner.

### The on-screen callout now reads like boxing, not like a fighting game

"3 HIT" replaced with a **scratch tally**: four uprights with a diagonal struck through them for
the fifth, then a new group. It counts **landed** punches in the current chain and keeps climbing
past five — 5, 10, 15 — rather than resetting. Drawn with `GUI.DrawTexture` on a 1x1 texture, with
`GUIUtility.RotateAroundPivot` for the diagonal.

The tally is snapshotted into `Track.shownTally` on each hit and held for 2.0 s, so it lingers and
fades after the chain ends instead of blinking out the moment the combo window closes.

Second line is the named combination when one matches, otherwise what a commentator would call the
length: 3 `COMBINATION`, 4 `FLURRY`, 5 `BARRAGE`, 6+ `UNLOADING`.

(An intermediate version used boxing's 1-6-3 punch numbering here; the tally replaced it, and
`PunchNumber` was deleted rather than left as dead code.)

The combo names were renamed from video-game names to gym language. **This supersedes the combo
table in the first 2026-12-03 entry below.** Damage multipliers are unchanged.

| combination | numbers | name | damage |
|---|---|---|---|
| jab → rear upper → lead hook | 1-6-3 | JAB, UPPER, HOOK | ×1.35 |
| rear upper → lead hook → cross | 6-3-2 | UPPER, HOOK, CROSS | ×1.35 |
| jab → cross → lead hook | 1-2-3 | ONE-TWO-HOOK | ×1.25 |
| cross → lead hook → rear upper | 2-3-6 | CROSS, HOOK, UPPER | ×1.25 |
| jab → jab → cross | 1-1-2 | DOUBLE JAB, CROSS | ×1.20 |
| lead hook → rear upper → rear hook | 3-6-4 | HOOK, UPPER, HOOK | ×1.20 |
| jab → cross | 1-2 | THE ONE-TWO | ×1.10 |
| lead hook → rear hook | 3-4 | DOUBLE HOOK | ×1.12 |
| lead upper → rear upper | 5-6 | DOUBLE UPPERCUT | ×1.12 |
| cross → lead upper | 2-5 | CROSS, UPPERCUT | ×1.12 |

Still only the six trained punches. Compiles with 0 errors; not play-tested — Karam is verifying.

---

## 2026-12-03 (later) — Entrance timing, the corner stool, and the script rename

### Entrance motion was 1.5 s late — cause found by tracing, not guessing

`ShowBuilder.entryClipMax` was **3.5 s**, but the Mixamo entrance clip is **7.30 s**. The clip was
started with `PlayOverride(clip)` at speed 1 and then simply cut off at 3.5 s, while the fighter was
moved from the ring edge to his mark over that same 3.5 s. So the walk and the animation were
running on two unrelated clocks and the visible motion never matched where he actually was.

Two fixes:

- `Fighter.PlayOverride(clip, speed)` — an override clip can now be time-scaled to fit the window it
  is given. Any clip, any window, always in sync.
- `entryClipMax` 3.5 → **7.5 s**, so the current clip gets its full length at **speed 1.00**.

That left the walk only 1.5 s for 3.8 m — a 2.5 m/s skate. `Match.entranceSeconds` 10 → **12 s**,
which gives the walk 2.9 s ≈ **1.31 m/s**, against `Fighter.walkSpeed` of 1.6. Traced in play mode:

```
st=0.01  z=7.50  Forward      <- walk starts immediately
st=2.91  z=3.70  (entrance clip begins, speed 1.00)
st=12.0          slot 1 starts
```

### Legs through the corner stool

`Match.FighterSpot()` was literally `return StoolSpot(isA);` — the fighter and the stool were placed
at **the same point**, `(-2.70, 0, -2.70)`. He stood and sat inside the furniture.

Split into three spots along the corner diagonal (`CornerDir` has length 1.414, so +0.1 on the
multiplier is 0.14 m):

| | multiplier | position | clearance from stool |
|---|---|---|---|
| `StoolSpot` | 2.78 | deepest in the corner | — |
| `SeatSpot` | 2.56 | hips over the seat | 0.31 m |
| `FighterSpot` | 2.30 | standing, walking in and out | 0.68 m |

`RunBreakFighter` now walks him to the **standing** spot, eases 0.35 s back onto the **seat** to sit,
and eases forward again to stand up — instead of teleporting into the stool.

### Script folders renamed: no more `partN`

`part5` / `part6` / `part7` named the order the course introduced things, which says nothing about
what a file does. Regrouped by responsibility — `Gameplay`, `Arena`, `Presentation`, `Training`,
`Networking`. Full tree in `LAYOUT.md`.

All 12 files were moved with **`AssetDatabase.MoveAsset`**, never by hand. Moving a `.cs` without
its `.meta` assigns a new GUID and silently breaks every scene reference to that component — the
same failure that made the fighter invisible earlier in this project. Result: **12 moved, 0 failed**,
every `.cs` still paired with its `.meta`, **0 compile errors**. The three `partN` folders were
deleted only after confirming each contained 0 assets.

Historical entries in this file still say `part5\` and `part6\`. Left alone deliberately — they
record what was true when written.

### Also in this pass

| change | where |
|---|---|
| Capes removed from the walk-in | `ShowBuilder.entranceCapes`, default **off** |
| Fighters renamed to **JOHN CENA** (player) and **UNDERTAKER** (opponent) | `Match.announceA/B` + the serialized values on the `Match` object |
| Commentary lines that hardcoded "THE MACHINE" now use the name variable | `GameAudio.DefineLines` |
| Game title is now just **SHADOWBOX** | `ProjectSettings.productName` (was `game`) |
| Ring girl's sign | set **every frame** the board is up, not only on the state-change frame, so it can never be left showing a stale round; and the back face is hidden so the double-sided text stops reading through as mirrored |
| Custom in-game music supported | `ShowBuilder.musicInGame` → `GameAudio.customFight`; entrance songs already existed as `songYou` / `songOpponent` |

New doc: **`docs\HOW_TO.md`** — plain-steps guide for switching camera vs controller control, and
for dropping in your own MP3s.

**Note on the names:** `ASSET_LICENSES.md` says no copyrighted characters or brands. "John Cena" and
"Undertaker" are real WWE performers, so these are display names only and nothing to ship publicly —
flagged here so the rule and the current state do not silently disagree.

### Not verified by me

Karam asked to do the in-Editor verification himself from here, so this entry records the changes
and the reasoning, not a play-tested result. What **was** checked: the project compiles with 0
errors, and the asset move reported 12/12 with all `.meta` files intact.

---

## 2026-12-03 — Punch combos, and the four bugs found while building them

### New: `SHADOWBOX\Assets\Scripts\part7\ComboSystem.cs`

Chains the six **trained** punches (jab, cross, lead hook, rear hook, lead uppercut, rear uppercut) into combos. Nothing in the combo table uses a punch the pose model cannot recognise.

Attached to the `ShowGraphics` object in `Show.unity`. It is **not** in the training scene, so training determinism is untouched.

### Why combos were impossible before

`PiLink.Update` did `player.Request((Move)pendingPunch)`. `Fighter` ignores a request while it is mid-punch, so a second punch thrown before the first finished was **silently discarded**. One punch, wait, one punch — by construction. The fix is the standard fighting-game input buffer: remember a too-early punch and fire it the instant the fighter is free.

### Four bugs found and fixed while verifying it

1. **Same-frame overwrite.** The first version had a "he is free right now, skip the queue" fast path calling `Request()` directly. Three punches submitted before `Fighter` next ticked all wrote `wanted` and only the last survived — measured: submitting jab + rear uppercut + lead hook threw **only the lead hook**. Removed the fast path; everything goes through the queue now. Costs at most one frame (~7 ms).
2. **Update-order race.** `PiLink` writes `wanted` every frame with the held move (idle/block). Whichever of `PiLink.Update` and `ComboSystem.Update` ran last won, so a released punch could be overwritten with "block" before `Fighter` ever saw it. Fixed by making `ComboSystem` the **single owner** of the player's intent: `PiLink` now calls `ComboSystem.SetHeld()` instead of `Request()`, and `ComboSystem` writes exactly one move per frame in **`LateUpdate`**, after every other `Update` has run.
3. **The timing constants were fiction.** `Moves.Info` says a jab is 0.40 s and a rear uppercut 0.83 s. Measured from the actual Mixamo clips at `punchSpeed` 0.90: jab 1.50 s, lead hook 1.30 s, rear hook 2.00 s, lead uppercut 2.20 s, rear uppercut 2.20 s, cross 2.23 s. A chain window measured from *the last punch starting* can therefore never fire — the animation alone outlasts it. Rewritten to measure from **when the fighter becomes free** (`freeSince`), which is independent of clip length. `bufferSeconds` raised 0.55 → 2.20 for the same reason: at 0.55 the third punch of a three-punch combo expired while the uppercut was still playing.
4. **Duplicate health bars.** `Match.cs` and `ShowGraphics.cs` were both drawing health/stamina in the same corner, stacked on top of each other (visible in `Assets\Screenshots\sbx_arena_v2.png`). `Match.externalHud` now suppresses the older pair. `PiLink`'s RTT line moved out of the same area to the bottom-left.

### Verified, not assumed

Jab → rear uppercut → lead hook, submitted 0.5 s apart:

```
[combo] Fighter_A link 1: Jab        x1.00
[combo] Fighter_A link 2: RearUpper  x1.12
[combo] Fighter_A link 3: LeadHook   x1.35  <SHOWSTOPPER>
[cbtest5] bHP=67.9 landed=3 punchSpeed=0.90
```

32.1 damage dealt = `4×1.00 + 13×1.12 + 10×1.35` = 32.06. The multipliers are reaching `TakeHit`, and `punchSpeed` is restored to its base 0.90 when the chain ends.

### Combo table (all trained punches)

| combo | sequence | damage |
|---|---|---|
| SHOWSTOPPER | jab → rear upper → lead hook | ×1.35 |
| MACHINE BREAKER | rear upper → lead hook → cross | ×1.35 |
| THE CLASSIC | jab → cross → lead hook | ×1.25 |
| CHECKMATE | cross → lead hook → rear upper | ×1.25 |
| DOUBLE JAB CROSS | jab → jab → cross | ×1.20 |
| HOOK SANDWICH | lead hook → rear upper → rear hook | ×1.20 |
| ONE - TWO | jab → cross | ×1.10 |
| DOUBLE HOOK | lead hook → rear hook | ×1.12 |
| UPPER DOUBLE | lead upper → rear upper | ×1.12 |
| RIP AND TEAR | cross → lead upper | ×1.12 |

Unnamed chains still escalate: ×1.00 / ×1.12 / ×1.28 / ×1.45 per link. Each link also plays up to 1.45× faster so three punches read as a flurry rather than three separate swings; `punchSpeed` is restored when the chain ends.

### Also in this pass

- **Hit-stop** — ~55 ms of near-freeze on a landed punch, scaled by chain length. Skipped whenever `Time.timeScale < 1`, so it never fights `ShowBuilder`'s knockout slow motion over the clock.
- **Combo callout HUD** — hit counter and combo name, per fighter.
- **Fill light** (`ShowGraphics.fighterFill`) — the key is steeply overhead and slightly behind, which left whichever fighter had his back to the camera as a black cut-out (`sbx_caption_fix2.png`). Added a 0.42-intensity fill aimed from the camera, kicked 22° off-axis so faces keep shaping. Compare `sbx_fill.png`.
- **Mirrored jumbotron captions** — the hanging board has a screen on all four sides and Unity's text shader draws both faces, so the far captions showed through as mirrored writing. Back-facing captions are now hidden. (First attempt had the dot-product sign backwards and hid the *readable* ones — caught by screenshot, flipped.)

Measured **117–145 FPS** at the High tier throughout.

### Files touched

| file | change |
|---|---|
| `part7\ComboSystem.cs` | new |
| `part7\ShowGraphics.cs` | fill light; sets `Match.externalHud` |
| `part6\PiLink.cs` | submits punches to the buffer, hands over the held move, debug line moved |
| `Match.cs` | `externalHud` flag suppresses the duplicate bars |
| `Fighter.cs` | `damageMul` (attacker-side), applied in `TakeHit` |
| `ShowBuilder.cs` | back-facing caption culling |

---

## 2026-12-03 — Reward fixed and both models retrained (approved by Karam)

### The reward change — and every artefact it invalidates

Karam approved changing the reward after three findings converged on it (`PART5_RESULTS.md` §3 and §6). Two edits in `ShadowAgent.cs`, original at `docs\backups\ShadowAgent.cs.before_reward_fix`:

| | before | after |
|---|---|---|
| time cost per decision | −0.0002 (a 20 s stalemate cost **−0.04**) | **−0.002** (a stalemate costs **−0.40**) |
| proximity shaping | none | **+0.001** per decision while within `analyticReach` |

The time cost alone says "stop stalling" but gives no gradient saying *how*; the proximity term supplies one, capped at +0.20 over a 200-decision round so it cannot overwhelm the ±1 outcome. It is deliberately **one-sided** — no penalty for being out of range — so backing off to recover stamina or slip a punch is still allowed.

**Per the hard rule, every artefact this invalidates:** the PPO policy (`ppo_bots_01`), the distilled 24-64-64-16 MLP, `policy_fp32/ptq_int8/qat_int8.onnx`, the OOD monitor's calibration (`ood.json`), the win-rate table, and the Pi policy latency/energy figures. All are being regenerated under run id **`ppo_bots_v2`**; the originals remain under `results\ppo_bots_01\` and `opponent\models\`.

### Training scene reverted to stage 1

Removed `ShadowAgent`, `DecisionRequester` and `BehaviorParameters` from `Fighter_B1`; `Fighter_A.randomiseBots` back to `true`. This needed **three passes**: destroying components while enumerating `GetComponents()` silently skips entries, and ML-Agents' `RequireComponent` chain refuses removal in the wrong order (`Can't remove BehaviorParameters because ShadowAgent depends on it`). Verified end state: `Fighter_B1 = Transform, Animator, Fighter` and nothing else. Rebuilt `build\training\SHADOWBOX_train.exe`.

### Early evidence the fix works

| | old reward | new reward (at 110k) |
|---|---|---|
| mean reward | ~1.0 plateau | 0.13 – 0.35 |
| **std of reward** | **0.000 in self-play** | **0.83 – 1.01** |

The mean is lower because the baseline moved — stalling now costs −0.40 instead of −0.04. The number that matters is the **standard deviation**: it is no longer zero, so episodes differ from one another again and PPO has a gradient to follow. Final verdict pending the full run.

### Part 4 rebuilt at the Pi's measured 6.60 FPS

10 FPS artefacts preserved at `docs\backups\pose_10fps\`. Comparison table at the top of `PART4_RESULTS.md`.

| | 10 FPS (0.80 s) | 6.6 FPS (1.21 s) |
|---|---|---|
| matches the Pi | no (51 % stretch) | **yes** |
| test windows | 579 | 391 |
| thinnest test class | 45 | **12 (`cross`)** |
| student INT8 TFLite (ships) | 0.9914 | 0.9974 |

**The 6.6 FPS column is not "better".** 30 % less data, and `cross` (12) and `jab` (27) fell below the 30-window target. The reason to ship it is that it matches the device, not that the score is higher. 60 s each of `jab` and `cross` as a new session (~2 min of recording) would repair it.

### Two out-of-memory kills, and the fix

The 1.5M-step retrain was killed twice by the OS for low memory — first at `--num-envs=4`, then at `--num-envs=3` while I was running the Part 4 retrain concurrently. Each Unity player is ~170–400 MB and the machine had ~2 GB free. Resumed from the 99,931-step checkpoint at `--num-envs=2`, running stable at ~600 steps/s with 1.5 GB free. **Guidance for re-running: 2 envs while the Unity Editor is open, 4 with it closed, and do not run a second training job alongside.**

### Audio licence question closed with evidence

`ASSET_LICENSES.md` updated: the "fight music" row is now `no file — synthesised in GameAudio.cs`. There are **zero audio files in the project**, `songYou`/`songOpponent` are unassigned, and every sound is generated procedurally. Nothing copyrighted, nothing to replace. The only remaining licence item is confirming the Mixamo terms wording.

---

## 2026-12-02 — Phase F + Part 5 complete: Pi benchmarked, policy trained, distilled, quantized, OOD tuned

Results: **`docs\PI_RESULTS.md`**, **`docs\PART5_RESULTS.md`**. Teaching notes: `learn\04`, `learn\05`.

### Pi

SSH key installed by Karam; everything after that was automated via `pi\deploy_to_pi.sh`. Verified `features.py` byte-identical on both machines (md5 `327ddba…`) before trusting any number. Installed `ai_edge_litert` 2.4.1 — **the Pi had no TFLite runtime at all**, so that deliverable was previously unobtainable.

| | Pi | laptop |
|---|---|---|
| TFLite INT8 classifier | **15.7 µs** | 5.0 µs |
| ORT FP32 classifier | 70.7 µs | 21.1 µs |
| ORT INT8 classifier | 91.6 µs | 34.3 µs |
| MediaPipe pose | **146.97 ms** | — |
| Pi throughput | **6.60 FPS** | — |

### My own error, corrected

Before the camera arrived I measured pose on synthetic frames at **80.2 ms** and published it as an **upper bound**, reasoning that with no person in frame MediaPipe runs its full detector — "the slowest path it has". **That was backwards.** MediaPipe runs the detector and then, only if a person is found, the expensive landmark model. No person = the *cheapest* path. The real figure is **146.97 ms, 1.83× worse than my "bound"**, and the error pointed optimistically — the demo would have been planned around 12.5 FPS on a device that delivers 6.6. `PI_RESULTS.md` §2 carries the correction in full.

### Pipeline mismatch this exposed — needs Karam's decision

The Pi sustains **6.60 FPS**, but `build_dataset.py --target-fps`, `DecisionPeriod 5` and `PiLink.sendInterval` were all aligned at **10 Hz**. `pi_main.py` buffers the last 8 frames, so a live window spans **1.21 s against the 0.80 s the classifier was trained on — a 51 % time stretch.** Same class of bug as the 24.8-vs-30 FPS stride issue, at the other end of the pipeline, and nothing errors. Cheapest fix is `build_dataset.py --target-fps 6.6` + retrain (~4 min); not applied because it changes which model ships.

### Part 5

PPO, 1.5M steps, 39 min, ~700 steps/s. Win-rate table (60 rounds each) — teacher, distilled FP32, PTQ INT8 and QAT INT8 are **behaviourally identical** on all five bots; INT8 is **8.8× smaller than the teacher for zero behavioural cost**. OOD monitor: **AUROC 0.998**, fires on 99.4 % of held-out states at a 5 % false-alarm rate.

**The policy is a stalemate-exploiting counter-puncher.** It beats the two bots that walk into range (1.00, +89 health) and draws 100–100 against the three that don't — it throws LeadHook from 2.40 m at a 1.45 m reach and never selects `Forward`. The reward arithmetic predicts the observed plateau to two decimals (expected ≈ +0.90, observed 0.9–1.1): a 20 s stalemate costs −0.04 while one jab is worth +0.08, so stalling is nearly free. **This is a reward-design result, not a training failure.** Three candidate fixes are listed in `PART5_RESULTS.md` §3; none applied, since the reward is pinned.

Distillation reported **27.5 % action agreement**, which looks like failure but is near the ceiling — the teacher's exported action is *sampled*, and its modal action occurs only ~17 % of the time. The behavioural check (identical win rates) is what rescued the conclusion. Agreement was the wrong metric.

### Third confirmation of the INT8 finding

| model | platform | ORT INT8 vs FP32 |
|---|---|---|
| classifier (1D-CNN) | laptop x86 | 1.8× slower |
| classifier (1D-CNN) | Pi ARM | 1.30× slower |
| **policy (MLP)** | **Pi ARM** | **1.28× slower** |

Two architectures, two model families, same penalty. Kills both "it's an x86 quirk" and "it's a convolution quirk"; the QDQ-non-fusion explanation survives.

### Code changes

| file | change | why |
|---|---|---|
| `opponent\env_utils.py` | `connect()` takes `env_path` / `SBX_ENV` to drive a standalone build | No Editor, no Play button, runs unfocused. |
| `opponent\env_utils.py` | send the **full** engine config incl. `capture_frame_rate=60`, before *and* after `reset()` | `time_scale` alone did nothing — measured exactly 10.0 steps/s (1× real time). With `capture_frame_rate` set: **0.30 s/episode instead of 16.24 s, a 54× speed-up.** |
| `SHADOWBOX\Assets\Scripts\part5\ShadowAgent.cs` | three static frame latches for round-end | **Self-play bug.** With two agents on one `Match`, the first to see `IsOver` called `ResetRound()` inside `EndEpisode()→OnEpisodeBegin()`, clearing `over` before agent B's `OnActionReceived` ran. B never ended its episode → `UnityTimeOutException`. Now one round-end is visible to both agents in the same frame, only one resets, and `Result` is cached before it is zeroed. **Reward values unchanged** (0.02 dealt/taken, −0.0002 time, ±1 outcome). Original at `docs\backups\ShadowAgent.cs.orig`. |
| `shadowbox-rl` env | repaired `onnxruntime` (was an empty namespace remnant left by the onnxscript churn — `__file__` was `None`), pinned to 1.17.3; added scikit-learn, matplotlib | `ort.InferenceSession` did not exist. |

### Training scene now configured for SELF-PLAY

`Fighter_B1` gained a second `ShadowAgent` + `DecisionRequester`, behavior `ShadowBoxer`, **Team Id 1**; both agents have `randomiseBots = false`. ⚠️ **To re-run stage 1 (agent vs scripted bots), set `Fighter_A.randomiseBots` back to `true` and remove the agent from `Fighter_B1`.** Stage 1's artefacts are already saved under `results\ppo_bots_01\`, so nothing is lost. Built to `build\selfplay\SHADOWBOX_selfplay.exe`.

---

## 2026-12-02 — Phase E: the Show scene look + PPO training actually running

Full write-up: **`docs\GRAPHICS.md`**. Summary of the changes and the things that went wrong:

### New file: `SHADOWBOX\Assets\Scripts\part7\ShowGraphics.cs`

One component, Show scene only, every feature individually tickable. `RingBuilder.cs`, `ShowBuilder.cs`, `Fighter.cs`, `Match.cs` and `Moves.cs` were **not modified**. Delivers: six procedurally generated PBR materials (albedo + normal, 512 px, zero downloaded assets), crowd darkening, a one-key-plus-fills lighting rework, ACES post stack, fake light shafts, a one-shot reflection probe, impact VFX, capped camera shake, a health/stamina HUD, an always-visible FPS counter, and four quality tiers on F2.

### Two defects found in the existing scene

| | |
|---|---|
| The URP template's `Directional Light` was still at **intensity 2.0 with soft shadows** | A full outdoor sun, indoors, in a dark arena. Nothing disabled it. It was the main cause of the washed-out look. Now the deliberate key at 1.15, angled 68°. |
| **MSAA was off** (`msaaSampleCount = 1`) | On an arena full of ropes, posts and bleacher edges this is the most visible setting there is, and the GPU had headroom for it. Now 4× at High. |

Also `maxAdditionalLightsCount` was 4 while the arena has 9+ lights, so geometry kept dropping lights as the camera moved. Raised to 8.

### Four mistakes I made and had to measure my way out of

1. **Blew the frame out to paper white.** Pushed the ring spots to 120 *and* added +0.25 exposure *and* contrast 18 on top of ACES. Backed all three off.
2. **The camera was inside my own light shafts.** The cones ran from y=7 down past y=−2; the camera sits at y=1.9, so it was inside four overlapping additive volumes — a full-screen haze I first misread as exposure. Shortened to 4.6 m and dimmed the RGB rather than the alpha (additive blending may or may not scale by alpha depending on the shader variant).
3. **Changed a default in code and expected a serialized component to follow.** `keyIntensity` read 120 at runtime long after I had changed the default to 55, because Unity keeps the value stored when the component was added. Had to set it on the instance.
4. **Used `Input.GetKeyDown` for the F2 hotkey**, which threw `InvalidOperationException` **every frame** — this project has Active Input Handling set to the Input System package. Switched to `Keyboard.current`, as `Match.cs` already does.

### The fighters cast no shadow, and why

Two independent causes, both worth knowing: four equal spots from four corners fill in each other's shadows almost perfectly, and URP gives cascaded shadow maps only to its single **main directional** light while additional spot/point shadows share a weaker atlas. Fix: the directional owns the shadows, the four spots become visible pools of light with shadows off, and `shadowDistance` dropped 45 m → 28 m so the texels land on the ring. Rope shadows across the canvas were the moment it started looking real.

### Frame rate

**84.8 FPS at 1920×1080 mid-fight (target 60), measured while four ML-Agents training environments were saturating the CPU.** The 114–121 FPS baseline was measured idle, so this is **not** like-for-like — it is a worst case and needs re-measuring on an idle machine. GPU cost rose only 0.65 ms (5.31 → 5.96) while adding MSAA 4×, SSAO, ACES, bloom, grain, grade and soft shadows, which is exactly what the CPU-bound baseline predicted.

### Audio: nothing needed replacing

Checked before acting. There are **zero audio files in the project**, `songYou`/`songOpponent` are unassigned, and `GameAudio.cs` synthesises everything — noise-burst impacts, a formant bell, and a crowd of synthetic voices built from glottal buzz through vowel formants. **No copyrighted audio exists to replace.** This closes the open question in `ASSET_LICENSES.md`. No asset was downloaded, so that file gains no rows.

### Fighters not replaced — deliberately

Karam offered to let me find better characters. The Mixamo fighters read well under the new lighting, and swapping them risks the Humanoid retargeting all 16 clips depend on, which is a project rule. If he wants different ones, Mixamo needs his Adobe login.

### PPO training: running, and three bugs cleared to get there

Launched by me (not Karam) against the standalone build: `--num-envs=4 --time-scale=20 --no-graphics`.

| problem | cause | fix |
|---|---|---|
| `ModuleNotFoundError: pkg_resources` at launch | new pip no longer installs setuptools into fresh envs | `setuptools<81` |
| Crashed at the 100k checkpoint: `No module named 'onnxscript'` | pip had installed **torch 2.14.1**, whose default ONNX exporter is dynamo-based; mlagents 1.1.0 expects the legacy one | pinned **torch 2.2.2+cpu**. Installing `onnxscript` instead would have dragged in numpy 2.2.6 and protobuf 7.36.2 and broken ML-Agents outright — it briefly did, and was reverted. |
| onnx had been bumped to 1.23.2 | collateral from the above | restored `onnx==1.15.0`, which mlagents pins exactly |

Final env matches ML-Agents 1.1.0's requirements exactly: numpy 1.23.5, onnx 1.15.0, protobuf 3.20.3, torch 2.2.2+cpu, API 1.5.0. The legacy `torch.onnx.export` path was verified on a dummy model **before** restarting, rather than discovering it again at step 200000.

**Training step rate: ~700 env steps/second** (4 envs, no-graphics, time-scale 20). Reward trend, which is the thing that matters: **0.245 at 140k → 0.891 at 220k → 1.103 at 270k → ~1.0 at 590k**, oscillating but clearly up from the 0.25–0.5 band it started in. Resumed cleanly from the 100k checkpoint and has since cleared the 200k/300k/400k/500k exports without error.

Every change I make to Karam's files, newest first. "Reversible" says how to undo it.

---

## 2026-12-02 — Karam's two decisions, applied

### 1. `analyticReach` stays 1.45 — 1.45 was deliberate

Reverted both fighters in `Training.unity` from 1.3 back to **1.45**, so Training and Show now agree on hit distance. `maxPunchRange` remains 1.3 and was never touched.

**The standalone training build had 1.3 baked into it**, so it was rebuilt — a scene value lives in the player data, not the scene file the Editor has open. Rebuild succeeded in 7.4 s, 0 errors.

**Verified rather than assumed:** `SHADOWBOX_train_Data\level0` was rewritten at 05:16:36, and a byte scan of it finds **2 occurrences of the float 1.45** — one per fighter — alongside 2 occurrences of 1.30, which are the two `maxPunchRange` fields. So the shipped build genuinely carries 1.45.

This is worth noting as a general trap: changing a value in the Editor does nothing to an already-built player. Any scene or inspector change during Part 5 means rebuilding before the next training run.

### 2. Deployment switched to the directly-trained student

`common.py` gained **`DEPLOY_STUDENT = "student"`** as the single source of truth. `quant_ptq.py`, `quant_qat.py`, `own_quant.py` and `tflite_convert.py` now read it instead of hard-coding `student_distilled`. Originals backed up to `docs\backups\*.orig`. `distill.py` untouched — distillation is still run and still reported, it just is not what deploys.

Re-ran the whole quantisation suite. Every 8-bit result improved:

| | before (distilled) | after (direct) |
|---|---|---|
| PTQ INT8, ONNX Runtime | 0.9810 | **0.9896** |
| own NumPy w8/a8 | 0.9862 | **0.9931** |
| **PTQ INT8, TFLite — the shipped artefact** | 0.9775 | **0.9914** |

The deployed INT8 TFLite model is now **exactly as accurate as the FP32 model it came from** (0.9914, same macro-F1) at 59 % of the size and 4.2× the speed.

### 3. The 4-bit collapse this exposed, and the finding that came out of it

The switch **destroyed** the 4-bit result: **0.9741 → 0.5509**.

I did not accept the obvious explanation. Folding BatchNorm and measuring the tensors that actually get quantised showed the distilled model's weights are *worse* conditioned (max/std 4.3–4.7 vs 3.6–3.7; 25.6 % vs 21.4 % of weights crushed to zero at 4-bit) — the opposite of what the "distillation tidies weights" story predicts.

So I tested the real hypothesis directly, with multiplicative Gaussian weight noise, 5 seeds:

| noise σ | deployed student | distilled student |
|---|---|---|
| 0 % | **0.991** | 0.984 |
| 2 % | **0.992** | 0.983 |
| 5 % | **0.987** | 0.982 |
| 10 % | 0.949 | **0.977** |
| 20 % | 0.830 | **0.899** |

Clear crossover between 5 % and 10 %. **Distillation traded 0.7 points of clean accuracy for a flatter minimum.** 8-bit perturbs weights ~0.4 % (sharp model wins); 4-bit perturbs ~6–7 % and zeroes a fifth of them (flat model wins).

Conclusion for the report: not "distillation is bad" but **"match the checkpoint to the target precision"**. `own_quant.py` gained an optional second argument so both checkpoints can be reported at 4-bit without editing the constant:

```
python own_quant.py 4                     # deployed student  -> 0.5509
python own_quant.py 4 student_distilled    # distilled student -> 0.9741
```

### 4. Honesty note on this run's laptop latencies

These were measured while a Unity build was compiling on the same machine, and the ONNX Runtime figures moved 15–70 % between runs on identical models (PTQ 34.3 → 38.8 µs, teacher PTQ 37.4 → 53.0 µs, QAT 33.7 → 57.7 µs). TFLite reproduced to 0.07 % (5.0392 → 5.0426 µs). Recorded as caveat §4.6 in `PART4_RESULTS.md`; they need re-measuring on an idle machine. The 6.8× runtime gap is far too large to be scheduler noise, so the §3a conclusion stands.

---

## 2026-12-02 — Phase D: Training / Show scene split, ML-Agents scene wired up

### Scenes

`SampleScene.unity` was **not modified**. Two copies were made with `AssetDatabase.CopyAsset` (which generates proper new GUIDs rather than duplicating one):

| scene | purpose | state |
|---|---|---|
| `Assets\Scenes\Show.unity` | the demo. **All Phase E graphics work happens here and only here.** | Straight copy of SampleScene; verified still in Show configuration with no ML-Agents components. |
| `Assets\Scenes\Training.unity` | ML-Agents training. Light, deterministic, no decoration. | Configured and saved — see below. |
| `Assets\Scenes\SampleScene.unity` | the original, untouched | Kept as a fallback. Left in build settings but **disabled**. |

Build settings are now `[0] Show`, `[1] Training`, SampleScene disabled.

### Training.unity configuration — against the project's hard rules

| setting | required | set to |
|---|---|---|
| Match `showMode` | off | **False** ✅ |
| Match `entrances` | off | **False** ✅ |
| Match `fixedStep` | on | **True** ✅ |
| Match `autoReset` | off | **False** ✅ (the agent resets the round) |
| `Show` object | disabled | **inactive** ✅ |
| `ArenaBuilder` object | disabled | **inactive** ✅ |
| both fighters `analyticHits` | on | **True** ✅ |
| both fighters `analyticReach` | 1.3 | **1.3** ✅ |
| both fighters `fixedStep` | on | **True** ✅ |
| both fighters `autoAim` | off | **False** ✅ |
| both fighters `aimAssist` | off | **False** ✅ |

Also set `buildGloves = false` on both fighters in the Training scene — glove meshes are only needed for glove-bone hit detection, and hits are analytic here. Pure cost saving, no rule change. `gloveCheck` was already false.

**On `analyticReach`:** the Show scene keeps its original **1.45**; only Training uses **1.3**, which is what the training spec states. Flagged earlier in `BASELINE.md` §4 as ambiguous (the spec's "reach 1.3" could have meant `maxPunchRange`, which was already 1.3). I applied the spec literally, in the Training scene only, so the Show scene's feel is unchanged. **If Karam intended otherwise, say so before training starts** — after training, changing it invalidates the policy.

### ML-Agents components added to `Fighter_A` (Training scene only)

| component | setting | value |
|---|---|---|
| `ShadowAgent` | `me` | Fighter_A |
| | `randomiseBots` | true (opponent chosen by the `bot_type` environment parameter) |
| | `botMix` | 0 |
| | `MaxStep` | 0 = uncapped; the episode ends when `Match.IsOver` |
| `BehaviorParameters` | Behavior Name | **`ShadowBoxer`** — must match the `behaviors:` key in both yaml files |
| | Vector Observation Size | **24** (hard rule) |
| | Stacked Vectors | 1 |
| | Action Spec | **1 discrete branch of size 16** (hard rule) |
| | Model | none (correct — the trainer supplies the policy) |
| | Behavior Type | Default |
| | Team Id | 0 |
| `DecisionRequester` | Decision Period | **5** → 5 × 0.02 s = **10 decisions/second** |
| | Take Actions Between Decisions | **false** — see below |

**Why `TakeActionsBetweenDecisions = false`, and it is a real decision:** with it true, `OnActionReceived` runs on every physics step (50/s) replaying the last action. Damage accounting would still be correct, but `AddReward(-0.0002f)` — the time cost — would be applied **5× per decision instead of once**, silently multiplying that reward term by 5. Setting it false makes the reward exactly what `ShadowAgent.cs` reads as written, and matches inference, where `PiLink.sendInterval = 0.1 s` means one `Request` per decision. Training and deployment now tick at the same rate with the same reward scale.

`Fighter_B1` deliberately has **no** agent yet — stage 1 is PPO against scripted bots (`shadowbox_ppo.yaml`). Self-play (`shadowbox_selfplay.yaml`) needs a second `ShadowAgent` on Fighter_B1 with a different Team Id; that is a separate step once stage 1 has a curve.

Console after all of this: **0 errors**, same 2 package warnings as the baseline.

### Live test of the Training scene — and a problem that would have wasted hours

I entered Play in the Training scene before handing it over, and it behaves correctly:

- `Match.I` resolves (no null-reference race between `Match.Awake` and `Agent.OnEpisodeBegin`)
- state goes **straight to `Fight`** — no entrance, no sign, no countdown, confirming `showMode=false` works
- `Fighter_A.controller` becomes **`External`** → `ShadowAgent.Initialize()` ran
- `Fighter_B1.controller` becomes **`BotRandom`** → `OnEpisodeBegin` → `SetBot()` ran off the `bot_type` default
- Console: **0 errors**. One expected warning, `"Heuristic method called but not implemented"` — correct, because with no trainer connected and no model assigned, ML-Agents falls back to `Heuristic()`, which `ShadowAgent` does not override. It disappears once `mlagents-learn` attaches.

**The problem:** with Unity unfocused, the game **does not tick at all**. Measured: 8.7 s of wall clock produced **0 frames** and the agent's `StepCount` stayed at 1. `Time.time` was frozen at 0.020 while `Time.realtimeSinceStartup` climbed to 46 s.

Cause: the Editor only pumps the player loop while the Editor application is active. `Application.runInBackground` governs **standalone players**, not the Editor — confirmed by reading it back as `True` at runtime with `isApplicationActive=False` and the game still frozen.

Consequence if unaddressed: a 1.5 M-step training run in the Editor would stall every time Karam clicked the terminal to read the reward numbers. Hours lost to something with no error message.

**Two changes made:**

1. `PlayerSettings.runInBackground` **False → True** (`ProjectSettings\ProjectSettings.asset`, saved). This does nothing for the Editor but is **required** for the standalone build below to keep training while unfocused.
2. Built a dedicated training executable — `shadowbox\build\training\SHADOWBOX_train.exe`, containing **only** `Training.unity`, Windows 64-bit, non-development.

Training against the executable rather than the Editor is better on three counts: it is immune to focus, it drops Editor overhead, and it allows `--num-envs` to run several copies in parallel for several times the samples per second. `shadowbox\build\` is in `.gitignore`.

### Correction to the brief: `shadowbox-rl` did not exist

The brief states the `shadowbox-rl` conda environment was already set up. It was not — `conda env list` showed only `base` and `shadowbox`. Created it: Python 3.10, `mlagents==1.1.0`, `numpy==1.23.5`, `protobuf==3.20.3`, torch (CPU), onnx, onnxruntime.

**Version compatibility was checked, not assumed:** the installed Unity package `com.unity.ml-agents@4.2.0` declares `k_ApiVersion = "1.5.0"`, which is the communication version `mlagents` 1.1.0 speaks. If these disagreed, `mlagents-learn` would fail at connect with an API mismatch.

**torch is CPU-only in this env on purpose.** The PPO network is 2×128 units; ML-Agents' own guidance is that CPU beats GPU for networks this small because kernel-launch overhead dominates. Part 4's `shadowbox` env keeps its CUDA build.

---

## 2026-12-02 — Phase C: Part 4 trained, distilled and quantized

Full results and caveats: **`docs\PART4_RESULTS.md`**. Teaching note: `learn\02_...`.

Ran, in order: `build_dataset.py`, `train.py --arch teacher`, `train.py --arch student`, `distill.py`, `quant_ptq.py`, `quant_qat.py`, `own_quant.py 8`, `own_quant.py 4`, `plot_results.py`. Outputs in `pose\models\` and `pose\results\`.

Headline: teacher **0.9948 / macro-F1 0.9923** on the held-out session (579 windows). Student INT8 PTQ **0.9810** at **8.6 KB**. Own NumPy quantizer agrees with FP32 **99.8 %** and with ONNX Runtime's INT8 **99.5 %**.

### Environment changes (needed to run the toolchain)

| Change | Why | Risk handled |
|---|---|---|
| `shadowbox`: `onnx` **1.15.0 → 1.16.2**, pinned, `--no-deps` | `onnxruntime` 1.23.2's quantization module imports `TensorProto.INT4`, which onnx 1.15 does not have. PTQ crashed on import with `AttributeError: INT4`. | **protobuf stayed 4.25.9, numpy stayed 1.26.4, mediapipe stayed 0.10.14.** Verified afterwards that `mp.solutions.pose.Pose(model_complexity=1)` still constructs — i.e. `record.py` is unaffected and no recording needs redoing. Full `pip freeze` before the change saved to `docs\backups\env_shadowbox_freeze_before_onnx_fix.txt`. |
| **New env `shadowbox-tflite`** (Python 3.10, tensorflow-cpu 2.16.2, **tf_keras 2.16.0**, torch CPU, numpy 1.26.4, scikit-learn 1.3.2) | `tflite_convert.py` needs TensorFlow, and the course asks for a second runtime. | TensorFlow is **not** installed into `shadowbox` on purpose — it contests numpy and protobuf with MediaPipe, which is the exact reason `shadowbox` and `shadowbox-rl` are already separate. A third isolated env keeps that invariant. |

**`tflite_convert.py` must be run with `TF_USE_LEGACY_KERAS=1`.** TF 2.16 ships Keras 3, and its TFLite converter fails on the Keras 3 Conv1D graph with `error: missing attribute 'value'` / `LLVM ERROR: Failed to infer result type(s)`. Installing `tf_keras` and setting that variable routes `tf.keras` to Keras 2 and the conversion succeeds. I did **not** edit `tflite_convert.py` for this — it is an environment flag, and the exact command is recorded in `START_HERE.md`.

### Results log note

`pose\results\results.csv` is an append-only log and contains **two identical `student_qat_int8_ort` rows** because QAT was run twice (the first run's output was swallowed by an over-aggressive output filter on my side; the model and numbers are identical). I have not edited the log — the table in `PART4_RESULTS.md` uses the last row. Mentioning it so a duplicate line in the raw CSV is not mistaken for two different experiments.

### Pipeline findings that go in the report, not just the code

1. **The runtime mattered 6.8× more than the quantisation.** Same INT8 student: ONNX Runtime **34.3 µs**, TFLite **5.0 µs**; ORT FP32 is 18.6 µs. So ORT's INT8 is 1.8× *slower* than its own FP32, while TFLite's INT8 is 3.7× *faster*. Cause: ORT's PTQ emits a QDQ graph whose un-fused quantise/dequantise nodes dominate on a model with only a few thousand multiplies; TFLite's full-integer converter emits real integer kernels. **Measuring one runtime would have produced a flatly wrong conclusion in either direction.** Still x86-only — the Pi numbers are not in yet.
2. **Distillation made the student worse** (0.9914 trained directly → 0.9845 distilled). The task is saturated, so there is no capacity gap for the teacher's soft targets to fill, and α=0.7 on the KD term pulls the student off the true labels. Honest negative result. **Open question for Karam:** the distilled student is what currently feeds PTQ/QAT/the Pi — switching to the directly-trained student would start ~0.7 points higher. Not changed unilaterally since it changes which model ships.
3. **The QAT "INT8" ONNX file is 21.7 KB, larger than the PTQ INT8 at 8.6 KB**, because PyTorch exports a fake-quant graph (float weights + Q/DQ nodes). The accuracy is a valid INT8 simulation; the file size is not an INT8 size. Must not be quoted as one.

---

## 2026-12-02 — Phase C: dataset built, one corrupt recording found and fixed

### 1. Data integrity bug found: `s02_lead_hook.npz` had the wrong session stored inside

`record.py` writes `session` and `label` both into the filename *and* into the npz. For this one file they disagreed: the filename said `s02`, the stored field said **`s03`**.

Consequence, and it is the nasty kind: `build_dataset.py` read the *stored* field, so a **60-second s02 recording was being counted as test data**. Visible in the cross-tab — `lead_hook` showed 150 train / 191 test while every other punch class showed roughly 300 / 50. No error, no warning; just a test set contaminated with training-session data, which inflates the test score.

**How I know the filename is the correct one** (not a guess):
- File modified **04:22**, which sits inside the s02 recording run (04:18 → 04:27). The real s03 run was 04:27 → 04:33.
- It is **60.0 s / 1486 frames**, like every other s01 and s02 file. Every genuine s03 file is **20.0 s / ~496 frames**.

**Fix:** backed up the original to `pose\data\raw_backup\s02_lead_hook.npz.orig`, then rewrote only the `session` field to `s02`. Verified `frames` and `t` arrays are **byte-for-byte identical** before and after (`np.array_equal` → True on both). No motion data was altered.

**Guard added so it cannot recur silently:** `build_dataset.py` now derives session and label from the **filename**, prints a loud `WARNING` if the stored fields disagree, and rejects a filename whose label is not one of the 7 classes.

After the fix, `lead_hook` reads 294 train / 47 test — in line with every other punch class.

### 2. `build_dataset.py`: fixed stride replaced with timestamp resampling

Original backed up to `docs\backups\build_dataset.py.orig`.

| Before | After |
|---|---|
| `STRIDE = 3`, keep every 3rd frame, assuming 30 FPS | `--target-fps` (default **10.0**), interpolate onto an exact even grid using the real per-frame timestamps `record.py` saves |

**Why:** Karam's camera recorded at **24.8 FPS**, not 30. With a fixed stride that gives 8.3 effective FPS, so each 8-frame window covered **0.96 s instead of 0.80 s** — a 20 % time stretch against what the Pi sees at inference. Punches would look systematically slower in training than in the live game. Resampling by timestamp makes the window exactly `T / target_fps` = **0.80 s** regardless of what the webcam did, and is immune to the camera drifting between sessions. Confirmed in the output: `window covers 0.80 s`.

**Invariants untouched:** window shape is still **8 frames × 36 features, 7 classes** (printed by the script as a check). The 3-phase trick that triples the data is preserved, as sub-step grid offsets.

### 3. `build_dataset.py`: beginner-facing error messages

Replaced the bare `assert files` and silent behaviours with explicit messages for: empty `data\raw`, a class with no recordings at all, a class with only one session (so it gets no test windows), frames/timestamps length mismatch, zero windows built, and a per-class count table that flags any class under **100 train / 30 test**.

### 4. Open methodological issue — NOT changed, needs Karam's call

The punch-detection threshold is computed **per file** as `0.4 × percentile(wrist_speed, 97)`. That is fragile: one unusually fast motion raises the 97th percentile, raises the threshold, and real punches then fall below it.

Measured evidence for the same punch type across sessions:

| file | threshold | peaks found | per second |
|---|---|---|---|
| `s01_lead_upper` | 0.657 | 47 in 60 s | 0.78 |
| `s02_lead_upper` | 1.144 | 37 in 60 s | 0.62 |
| `s03_lead_upper` | **1.738** | **8 in 20 s** | **0.40** |

A 2.6× threshold spread for the same punch is not a property of the punches. This is why `lead_upper` has only **19 test windows** against a target of 30. Proposed fix: pool the threshold across all files of a label instead of per file. Not applied — it changes which windows become data, and that is Karam's dataset to decide about.

---

## 2026-12-02 — Phase A steps 3 & 4: clean compile + baseline (no project files changed)

Karam started the MCP bridge. What I did through it:

| Action | Project files touched? | Result |
|---|---|---|
| Forced asset refresh + script compile | no | `Assembly-CSharp.dll` rebuilt, 103,936 → 109,056 B |
| Read Console (errors + warnings) | no | **0 errors**, 2 package warnings |
| Read `Match` and both `Fighter` components | no (read-only) | settings recorded in `docs\BASELINE.md` §4 |
| Entered Play mode, ran a full match, exited | no | behaviour verified to a KO |
| Sampled frame rate and `FrameTimingManager` | no | 114–121 FPS @ 1080p |
| Read rendering stats | no | 2,246 transforms, 34 skinned, 13 lights |

**One Editor-preference change (not a project file):** added a Game view size preset **"SBX 1080p" (Fixed Resolution 1920×1080)** and selected it, because the Game view was 943×404 and the target is 1080p — measuring at the wrong resolution would have made the number meaningless. Reversible from the Game view dropdown; it is stored in Editor prefs, not in the project, so it cannot affect a build or the repo.

**The scene was not modified and not saved.** `isDirty` was false before, and I changed no component values. The two training-spec discrepancies I found (`analyticHits=False`, `analyticReach=1.45` vs a spec of 1.3) are **game physics**, so they are written up in `BASELINE.md` §4 and left untouched pending Karam's decision in Phase D.

---

## 2026-12-02 — Phase B: folder flatten (approved by Karam)

Nothing was overwritten. I checked for name collisions before each move and there were none.

| # | Change | Reversible? |
|---|---|---|
| 1 | Deleted `shadowbox code\pose\__pycache__\` | Yes — Python regenerates it. |
| 2 | `shadowbox code\pose\` → `shadowbox\pose\` (14 .py + empty `data\raw\`) | Yes, move it back. |
| 3 | `shadowbox code\opponent\*` → `shadowbox\opponent\` (9 .py, 2 .yaml). Destination was empty. | Yes. |
| 4 | `shadowbox code\pi\*` → `shadowbox\pi\` (8 .py). `fps_test.py` and `pose_landmarker_lite.task` already there were untouched. | Yes. |
| 5 | `shadowbox code\unity_scripts\Pi Links\PiLink.cs` → `shadowbox\unity_scripts\part6\PiLink.cs` | Yes. |
| 6 | `shadowbox code\unity_scripts\Shadowbox Agent\ShadowAgent.cs` → `shadowbox\unity_scripts\part5\ShadowAgent.cs` | Yes. |
| 7 | Deleted the empty `shadowbox code\` shell | Yes — recreate and move things back. Nothing was in it but the `.gitignore` folded into #9. |
| 8 | **Copied** `ShadowAgent.cs` → `SHADOWBOX\Assets\Scripts\part5\` and `PiLink.cs` → `SHADOWBOX\Assets\Scripts\part6\` | Yes — delete those two files + their `.meta`. |
| 9 | Rewrote `shadowbox\.gitignore`: merged in the old `shadowbox code\.gitignore` rules and the Unity rules, added the big-art rules | Yes — the old content was one line, `miniconda/`. |
| 10 | Deleted `game\game.gitignore` | Its rules are now in `shadowbox\.gitignore` under a `SHADOWBOX/` prefix. It was **misnamed**, so git never read it — deleting it loses nothing and removes a trap. |

**Why #8 matters:** Unity only compiles C# under `Assets\`. Those two files had been sitting outside the Unity project, which is why nobody had ever compiled them and why Parts 5 and 6 could not start. They are now where Unity can see them. The copies in `unity_scripts\` stay as the reference the guides point at; `SHADOWBOX\Assets\Scripts\` is the live one.

### Static cross-check of the two newly-added C# files (read-through, NOT a compile)

I checked by hand that every member `ShadowAgent.cs` and `PiLink.cs` reach for actually exists:

| Used by the new files | Exists? | Where |
|---|---|---|
| `Fighter.ObsSize` (`const int` = 24) | yes | `Fighter.cs:12` |
| `Fighter.Observe(float[])` | yes | `Fighter.cs:561` |
| `Fighter.Request(Move)` | yes | `Fighter.cs:329` |
| `Fighter.health`, `Fighter.stamina` | yes (`float`, =100) | `Fighter.cs:65` |
| `Controller.External`, `.Human`, `.BotRandom/Advance/Retreat/Turtle/Flurry` | yes, all 7 | `Fighter.cs:7` |
| `Match.I` (`static Match`) | yes | `Match.cs:8` |
| `Match.a`, `Match.b` | yes (`public Fighter a, b`) | `Match.cs:9` |
| `Match.ResetRound()` | yes, public | `Match.cs:88` |
| `Match.IsOver` (`bool`) | yes | `Match.cs:41` |
| `Match.Result` (`int`, +1/−1/0) | yes | `Match.cs:42` |
| `Move` enum values 0–15, `Moves.Count` | yes | `Moves.cs` |

So I expect **zero errors**, but I have not seen Unity say so. **This is not the clean-compile gate.** Until the Unity Console is read, the compile status stays UNVERIFIED.

### One pre-existing warning I predict (not introduced by me, not fixed)

`Match.cs:33` declares `public string tag = "";`. `MonoBehaviour` already has a `tag` property, so this *hides* it and the compiler emits **CS0108** ("hides inherited member"). It compiles fine and the field is genuinely used (it is written into `match_log.csv`), so I am leaving it alone — renaming it would change a field you may have set in the Inspector. Noting it so the warning is not mistaken for something I broke.

---

## 2026-12-02 — Phase A: audit (no file changes)

- Created `docs\`, `learn\`.
- Created `docs\STATE.md` (what exists / verified / unverified), `docs\LAYOUT.md` (the layout proposal, now applied), this file.
- No existing file was read-modified.
