# 01 — The SHADOWBOX pipeline, and why the folders moved

~10 minute read. Covers Phase A (audit) and Phase B (flatten).

---

## 1. What we did

1. Read every file in the project without changing anything, and wrote down what is real vs. what is only claimed → `docs\STATE.md`.
2. Flattened the folders: everything came out of `shadowbox code\` so there is now exactly one `pose\`, one `opponent\`, one `pi\`.
3. **Copied `ShadowAgent.cs` and `PiLink.cs` into `SHADOWBOX\Assets\Scripts\`.** This is the one that actually unblocked something.
4. Fixed the `.gitignore` situation.
5. Wrote `docs\CHANGELOG.md` so every change above is undoable.

---

## 2. First, the thing worth understanding: what SHADOWBOX actually is

Say it as one sentence and the whole project becomes legible:

> **Two different neural networks run on a Raspberry Pi, and they talk to a game on your laptop over a network cable.**

### Network #1 — the punch reader (Part 4, ENGR 418)

```
your body
   ↓  webcam, 30 frames per second
MediaPipe Pose            <- someone else's model. Finds 33 body joints.
   ↓  we keep 9 joints (nose, 2 shoulders, 2 elbows, 2 wrists, 2 hips)
normalize_frame()         <- 18 numbers (9 joints x 2 coords)
   ↓  stack 8 frames, add velocities
one "window": 8 x 36      <- 288 numbers = 0.8 seconds of you
   ↓
tiny 1D-CNN               <- OUR model. Output: 7 numbers.
   ↓
"that was a rear_hook"
```

### Network #2 — the opponent's brain (Part 5, CMPE 401)

```
the game state in Unity
   ↓
24 numbers ("observation")  <- health, stamina, distance, who is mid-punch, etc.
   ↓
MLP 24 -> 64 -> 64 -> 16    <- OUR model, learned by playing itself thousands of times
   ↓
one of 16 moves             <- Idle, Forward, Jab, Block, SlipLeft, ...
   ↓
Unity makes the opponent do it
```

### And they meet over UDP

```
   PI                                       LAPTOP
pose + punch classifier  --- port 5005 -->  Unity (your fighter moves)
opponent policy          --- port 5005 -->  Unity (his fighter moves)
                         <-- port 5006 ---  the 24-number game state
```

Ten round trips per second. That `10` is not arbitrary — see §4.

---

## 3. Why the numbers 24, 16, 8, 36 and 7 are sacred

These five numbers are the **shapes of the wires** between the pieces. A neural network is not flexible about its input size: a model trained on 24 inputs cannot be handed 25. It is not a crash-on-the-first-line kind of failure either — change the *meaning* of input #7 and the model keeps running happily while producing garbage, which is far worse to debug.

| Number | Is the size of | Lives in |
|---|---|---|
| **24** | the observation vector | `Fighter.cs:12` → `ObsSize`, and the policy's input layer |
| **16** | the action space (the `Move` enum) | `Moves.cs` → `Moves.Count`, and the policy's output layer |
| **8** | frames per pose window | `features.py` → `T` |
| **36** | features per frame (18 positions + 18 velocities) | `features.py` → `N_FEAT` |
| **7** | punch classes | `features.py` → `CLASSES` |

**The expensive part** is that these are baked into *trained artefacts*, not just source. Change `Moves.Count` from 16 to 17 and you must redo: PPO training, the self-play run, the distilled MLP, the INT8 quantisation, the OOD monitor's calibration, and every Pi benchmark. That is hours of compute and a re-run of two whole report sections. Hence the rule: these do not change without a deliberate decision.

The same logic covers `Moves.Info` (the startup/active/recovery/damage/stamina table) and the reward in `ShadowAgent.cs`. They are the **physics** of the world the policy learned in. A policy trained in a world where a jab does 4 damage is simply wrong in a world where it does 6 — it is not "slightly out of date", its whole value estimate is miscalibrated.

---

## 4. Worked example: follow one punch all the way through

You throw a right straight (a `jab`, southpaw). Here is the arithmetic, end to end.

**Step 1 — the camera.** 30 FPS. The punch takes ~0.4 s, so ~12 frames contain it.

**Step 2 — MediaPipe.** Each frame → 33 landmarks with x, y in 0…1 (fractions of the image). We keep 9. Suppose at the extension frame:

```
right shoulder (0.42, 0.35)
left  shoulder (0.58, 0.35)
right wrist    (0.47, 0.37)   <- extended toward the camera
```

**Step 3 — normalise.** This is the step beginners skip and then wonder why the model fails when they stand somewhere else.

```
centre = midpoint of shoulders = ((0.42+0.58)/2, (0.35+0.35)/2) = (0.50, 0.35)
width  = distance between shoulders = 0.16
right wrist, normalised = ((0.47-0.50)/0.16, (0.37-0.35)/0.16) = (-0.19, +0.13)
```

Now the numbers say "the wrist is 0.19 shoulder-widths left of centre and 0.13 below shoulder height" — a statement about **your body**, with the room thrown away. Step closer to the camera and every raw coordinate changes, but `-0.19` stays `-0.19`. That is the entire point: it is why 4 sessions in 3 lighting setups is enough data, instead of 400.

**Step 4 — stride down to 10 FPS.** The Pi only manages ~10 FPS, so training data must look like 10 FPS too. `build_dataset.py` keeps every 3rd frame (`STRIDE = 3`), turning 30 FPS into 10 FPS. It does this starting from offsets 0, 1 and 2 — three different "phases" of the same recording — which **triples the data for free**. Clever, and worth noticing.

**Step 5 — find the punch.** With one punch every 1.5 s you cannot label frames by hand. So `build_dataset.py` computes **wrist speed** every frame and looks for peaks:

```
speed: 0.02 0.03 0.05 0.31 0.74 0.52 0.11 0.03 0.02
                              ^ peak = the moment of extension
```
It takes the 8 frames with that peak sitting at index 4 (`PEAK_AT = 4`), so every window is aligned the same way: 4 frames of wind-up, the impact, 3 frames of retraction. Alignment is what lets an 8-frame model work at all.

**Step 6 — build the window.** 8 frames × 18 positions, plus 8 × 18 velocities (frame-to-frame differences) = **8 × 36**. Velocities matter because a jab and a lead hook can pass through *identical* positions — what separates them is the direction the wrist is travelling.

**Step 7 — classify.** The 1D-CNN slides filters along the time axis and outputs 7 scores. Highest wins.

**Step 8 — send it.** `{"type":"p","punch":5}` over UDP to port 5005. `5` is `Move.Jab` — index 5 in the `Move` enum. Unity plays the animation.

**Total budget:** pose ~95 ms + classifier well under 1 ms + network ~1 ms. The pose model eats **99 %** of the time. Remember that when you are tempted to optimise the classifier — this is what "profile before you optimise" means in practice.

---

## 5. Why the folders moved, and the one real bug it fixed

The flatten itself is housekeeping: one `pi\` instead of two, no space in the path, so every command in `START_HERE.md` is short and unambiguous.

But **the audit found an actual bug**, and this is the real lesson:

> `ShadowAgent.cs` and `PiLink.cs` were sitting in `shadowbox code\unity_scripts\`, which is **outside** `SHADOWBOX\Assets\`.

**Unity only compiles C# files under `Assets\`.** Anything else is just text on disk. So those two files — the ML-Agents agent for Part 5 and the UDP bridge for Part 6 — had **never been compiled, by anyone, ever.** Not broken, not failing: *absent*. That is why both parts were stuck. They are now at `SHADOWBOX\Assets\Scripts\part5\` and `part6\`.

**Second real bug, same flavour:** the file `game\game.gitignore`. Correct contents, useless name — git reads `.gitignore`, never `game.gitignore`. So ~300 MB of Mixamo FBX was being offered up for commit. Its rules now live in `shadowbox\.gitignore` with a `SHADOWBOX/` prefix.

Both bugs share a shape worth internalising: **a file in the wrong place looks exactly like a file that works.** Nothing errors. You only find it by checking that the tool is actually looking where you think it is.

---

## 6. What the numbers in `docs\STATE.md` mean

- **24 ✓, 16 ✓, 8 ✓, 36 ✓, 7 ✓** — I read each out of the source. The invariants are intact.
- **`data\raw\`: 0 files** — there is no dataset. Therefore there is no accuracy number for this project. Any figure you remember seeing came from synthetic data.
- **Laptop 29.8 FPS / Pi 10.45 FPS** — from `reports\setup_notes.md`. Treat the Pi one as **not yet valid for the report**: it was measured with `pose_landmarker_lite.task` via the new Tasks API, while the program you will actually run (`pi_main.py`) loads the heavier legacy `model_complexity=1`. Different model, different speed. We re-measure.
- **~300 MB of FBX** — now git-ignored by decision. Cost: a fresh clone is not runnable. That goes in the README so a marker is not confused.

---

## 7. What could go wrong

| Risk | Why it bites | What we did |
|---|---|---|
| The two copies of `features.py` drift apart | The Pi would compute features the model never saw. Accuracy collapses and it looks like a hardware fault. | `pose\features.py` is the source of truth; the Pi copy is refreshed by the same `scp` that ships the models. Verified byte-identical today (md5 `327ddba…`). |
| The two copies of the C# drift apart | You fix a bug in the wrong copy and nothing changes. | `SHADOWBOX\Assets\Scripts\` is live; `unity_scripts\` is documentation. Edits logged in `CHANGELOG.md`. |
| Recording at the wrong FPS | `STRIDE = 3` assumes 30 FPS. At 15 FPS the stride lands near 5 FPS, not the Pi's 10, and every window covers the wrong span of time. | `START_HERE.md` step 3b makes you read the FPS before recording 40 minutes of it. |
| Punching too fast | Peak-finding needs gaps between peaks. A flurry reads as one punch, so most frames are silently discarded. | One punch per ~1.5 s, stated in the recording steps. |
| Ignoring `Assets\Characters\` | A fresh clone has no fighters. | Will be stated in the README. |

---

## 8. Check yourself

**Q1.** You add a 17th move, `Clinch`, to the `Move` enum. Nothing in C# breaks and the game runs. Why is this still a serious problem, and what has to be redone?

<details><summary>Answer</summary>

Because 16 is the **output size of the trained policy**. The MLP has 16 output neurons; it has no neuron for `Clinch` and literally cannot choose it. Worse, if the enum order shifts, every action index the policy learned now points at a *different* move — it will throw an uppercut where it meant to block, while reporting perfect confidence. Nothing errors.

Redo list: PPO training, self-play, the distilled MLP, INT8 PTQ + QAT, the OOD monitor's calibration (it was fitted on the old action distribution), and all Pi latency benchmarks. Which is why it needs an explicit yes first.
</details>

**Q2.** Why does `normalize_frame` divide by shoulder width instead of just subtracting the shoulder centre?

<details><summary>Answer</summary>

Subtracting the centre fixes *where you are* in frame. Dividing by shoulder width fixes *how big you appear* — i.e. your distance from the camera. Without it, the same punch thrown from 3 m produces numbers roughly half the size of one thrown from 1.5 m, and the model would have to learn every punch separately at every distance. With it, both land on the same numbers, so your 4 sessions cover all distances for free. This is scale invariance, and it is why you are not recording 400 sessions.
</details>

**Q3.** `build_dataset.py` makes the **highest-numbered session** the test set. You recorded s01–s04, all in identical lighting. Your test accuracy comes out at 0.97. Why should you not believe it?

<details><summary>Answer</summary>

Because a held-out test set only measures generalisation across whatever you actually *varied*. You varied the session number — a label, not a condition. Same room, same light, same clothes, same camera placement, same warmed-up body. So 0.97 means "it works on me, in this room, right now", which is roughly what the training score already told you. It says nothing about the demo room.

That is exactly why s03 and s04 change the lighting: it makes the held-out set differ in a way that matters, so the number starts measuring something real. Expect it to be *lower* than 0.97 — and a lower honest number is worth more than a high meaningless one, both for the demo and for the report.
</details>
