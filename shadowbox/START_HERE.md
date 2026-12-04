# START HERE — what Karam actually has to do

One task per step. Each step says **which window**, the **exact** thing to type or click, **what you should see**, and **roughly how long**.
Steps I have already done for you are not in here — they are in `docs\CHANGELOG.md`.

Anything marked 🔴 is blocking me right now.

---

> # Where the project stands, 2026-12-03
>
> All parts are done and written up: see `docs/FINAL_REPORT.md` (summary and limitations) and `SUBMISSION.md` (file map).
> Open items, stated honestly there: OOD monitor not validated on humans (now log-only), no self-play ELO, energy is a cited bound.
> One thing to do: open the Unity project once and check the Console for compile errors (my C# edits were not compiled).
> Steps below are historical.

---|---|
> | **3 — the game** | ✅ done. Show scene rebuilt: **84.8 FPS @ 1080p** → `docs\GRAPHICS.md` |
> | **4 — punch reader** | ✅ done incl. Pi. Ships at **0.9974 / 8.8 KB / 15.7 µs on Pi** → `docs\PART4_RESULTS.md` |
> | **5 — PPO opponent** | ⏳ **retraining now** with the fixed reward. v1 complete → `docs\PART5_RESULTS.md` |
> | **6 — camera control** | 🥊 **wired, never tested — this is STEP 5 below, and it is the fun one** |
> | **7 — report** | ⏳ all results written up; final document not assembled |
>
> **Nothing is blocking me.** The Pi key, the dataset and the Unity bridge are all sorted.
>
> **What you can do right now:** STEP 5 — box against the game using the Pi's camera.
> Wait until the PPO retrain finishes first (the machine is near its memory limit), or stop it
> with Ctrl+C in its Anaconda Prompt.
>
> Steps 1–4 below are finished and kept only for reference.

---

## ~~STEP 1~~ — Turn the Unity MCP bridge on (2 minutes) — DONE

**Why:** I can see your files, but I cannot see Unity's Console. Without the Console I cannot prove the C# compiles, cannot set up the ML-Agents scene for you, and cannot measure your frame rate. Everything in Phases A, D and E waits on this one step.

**What I found:** Unity is open (I can see `Unity.exe` running). The MCP package is installed (MCP for Unity v10.3.0). But **nothing is listening on port 8080**, and your Claude config points at `http://127.0.0.1:8080/mcp`. So the bridge's HTTP server just is not started.

**Window: Unity Editor**

1. Press **Ctrl + Shift + M** (or menu **Window → MCP for Unity**).
   *You should see:* a window with four sections — Server Status, Unity Bridge, MCP Client Configuration, Script Validation.

2. Look at the **Unity Bridge** section. If the dot says **Stopped**, click **Start Bridge**.
   *You should see:* it changes to **Running** with a green dot.

3. In the **Server Status** section, expand the **HTTP Server Command** foldout, then click **Start Local HTTP Server**.
   *You should see:* a command run, and the status settle on Installed / Connected. This is the piece that opens port 8080.

**Window: this Claude Code terminal**

4. Type `/mcp`, find **UnityMCP** in the list, and reconnect it.
   *You should see:* UnityMCP listed as connected rather than failed.

5. Tell me "bridge is up". I will then read the Console and give you the compile result.

> If step 3 has no "Start Local HTTP Server" button, click **Auto-Setup** instead and tell me what the window says. Do **not** click "Rebuild MCP Server" — it is slow and almost certainly not the problem.

---

## ~~STEP 2~~ — Let Unity re-import the two new scripts (1 minute) — DONE, 0 errors

**Why:** I just copied `ShadowAgent.cs` and `PiLink.cs` into `SHADOWBOX\Assets\Scripts\part5\` and `part6\`. Unity has never compiled either one. This is Part 5 and Part 6 finally becoming real.

**Window: Unity Editor**

1. Click once on the Unity window so it has focus (Unity only notices new files when it regains focus).
   *You should see:* a brief "Importing…" / "Compiling…" bar in the bottom-right.
2. Open the Console: **Ctrl + Shift + C**.
3. Make sure the three toggles in the Console's top-right (the ⓘ, ⚠, ⛔ buttons with counts) are all **enabled**, and click **Clear**, then right-click in the Console → **Clear on Recompile** **off**.
4. Tell me the red error count. If it is 0, say "zero errors".

**What I expect:** zero errors. I hand-checked every member those two files touch (`Fighter.ObsSize`, `Fighter.Observe`, `Fighter.Request`, `Match.I/.a/.b/.Result/.IsOver/.ResetRound`, all 16 `Move` values) and they all exist with the right types — see the table in `docs\CHANGELOG.md`. But **hand-checking is not compiling**, so until you tell me, the real answer is "unknown".

**What you may see and should ignore:** a yellow warning `CS0108` about `Match.cs` line 33 hiding an inherited member `tag`. That is pre-existing, harmless, and I deliberately did not touch it.

---

## ~~STEP 3~~ — Record your punch dataset — DONE (21 files, s01–s03)

*Kept for reference if you ever re-record. You recorded at 24.8 FPS, which is handled: `build_dataset.py` now resamples by timestamp to exactly 10 FPS, so the recording FPS no longer has to be 30.*

I have now read `record.py` line by line, so the commands below are what the script actually accepts.

### 3a. Open the right window and get to the right folder (1 minute)

**Window: Anaconda Prompt — environment `shadowbox`**

```
conda activate shadowbox
cd /d "C:\Users\Karam Hammouda\zero-to-hero-AI\shadowbox\pose"
```

*You should see:* the prompt now reads `(shadowbox) C:\Users\Karam Hammouda\zero-to-hero-AI\shadowbox\pose>`.

⚠️ **The folder matters.** Every Part 4 script uses relative paths (`data/raw/…`, `data/dataset.npz`, `results/…`). Run them from anywhere else and they will either crash or quietly write files into the wrong place. Always `cd` to `shadowbox\pose` first.

*(Note the path changed today — the old `shadowbox code\pose` is now just `shadowbox\pose`. See `docs\CHANGELOG.md`.)*

### 3b. One smoke test before committing to 40 minutes (2 minutes)

```
python record.py --label jab --session test00 --seconds 10
```

*What you should see:*
1. A window titled **"record (q = abort)"** opens showing your webcam.
2. Green stick-figure lines drawn over your body (that is MediaPipe finding your joints).
3. Green text **"GET READY 5 … 4 … 3 …"** counting down, with `(jab)` after it.
4. Then **"RECORDING jab 10s left"** counting down.
5. The window closes and the terminal prints something like:
   `saved data/raw/test00_jab.npz: 298 frames, 29.8 FPS, 0.4% frames with no body found`

**Read those three numbers — they are your quality gate:**

| Number | Want | If it is wrong |
|---|---|---|
| frames | ≈ 30 × seconds (so ≈ 300 for a 10 s test) | Much fewer = your camera is slow or busy. Close Zoom/Teams/OBS. |
| FPS | **20–30** | `build_dataset.py` resamples to exactly 10 FPS using the saved timestamps, so anything comfortably above 10 works. Below ~15 the interpolation starts inventing motion between real frames. |
| % frames with no body found | **under 5 %** | High = you are too close, cut off at the edge, or too dark. Step back until your hips *and* hands are in frame the whole punch. |

Then delete the test file so it never reaches the dataset:

```
del data\raw\test00_jab.npz
```

### 3c. Framing and the one rule that matters most

- Stand so the camera sees **nose, both shoulders, both elbows, both wrists, both hips** — those exact 9 joints are the only thing the model ever sees. Nothing below the hips is used.
- About 2–2.5 m back, camera roughly chest height, facing you square-on.
- **Punch, then return to guard.** Roughly **one punch every 1.5 seconds**. That gap is not optional: `build_dataset.py` finds each punch by looking for a *peak* in wrist speed and needs clear gaps between peaks. Continuous flurries will be read as one punch and you will lose most of your data.
- Same stance every session — **southpaw, right hand and right foot forward**, because that is the stance the class names are defined against.

### 3d. Record session s01 (about 9 minutes)

Normal room lighting. Run these **seven commands one at a time**, resetting to your guard between each. 60 seconds each.

```
python record.py --label guard      --session s01 --seconds 60
python record.py --label jab        --session s01 --seconds 60
python record.py --label cross      --session s01 --seconds 60
python record.py --label lead_hook  --session s01 --seconds 60
python record.py --label rear_hook  --session s01 --seconds 60
python record.py --label lead_upper --session s01 --seconds 60
python record.py --label rear_upper --session s01 --seconds 60
```

**What each label means for you, southpaw (right hand and right foot forward):**

| Command label | What you throw |
|---|---|
| `guard` | No punches at all. Stand in guard, breathe, shift weight, bob slightly. This is the "nothing is happening" class and it must look like real idle, not a statue. |
| `jab` | **Right** straight (your lead hand) |
| `cross` | **Left** straight (your rear hand) |
| `lead_hook` | **Right** hook |
| `rear_hook` | **Left** hook |
| `lead_upper` | **Right** uppercut |
| `rear_upper` | **Left** uppercut |

*You should see:* after each one, `saved data/raw/s01_<label>.npz: … frames, …FPS, …%`. Seven files when the session is done.

> Why run them separately instead of one loop: the countdown is only 5 seconds, which is not long enough to read the screen and change which punch you are throwing. And if you abort with `q`, that recording saves **nothing** — in a loop you would not notice until the end.

### 3e. Record s02, s03, s04 (about 9 minutes each)

Exactly the same seven commands, changing only `--session`:

- **`--session s02`** — same lighting as s01.
- **`--session s03`** — **different lighting.** E.g. room light off, curtains open (daylight only).
- **`--session s04`** — **different again.** E.g. one lamp off to the side so one half of you is brighter.

**Why lighting matters, plainly:** `build_dataset.py` splits train/test **by session**, and the highest-numbered session becomes the test set. So **s04 is your test set** — the model never trains on it. If every session looked identical, a good test score would only prove the model memorised your room. Varying the light is what makes that test score mean "it recognises my punches" instead of "it recognises my lamp".

Take a break between sessions. Tired-arm punches are legitimately different motions and will blur the classes.

### 3f. Tell me when you are done

Say "recording done". I will then run `build_dataset.py`, check the per-class window counts against the targets (≥100 train, ≥30 test per class), and report the **real** numbers — including the bad ones. If a class comes out short we re-record just that class, not all 28.

**Expected total:** 28 files in `pose\data\raw\`. You can check with:

```
dir data\raw\*.npz /b
```

---

## Glossary (things in the steps above that may be new)

- **MCP (Model Context Protocol)** — the standard way an AI assistant talks to another program. Here it lets me read Unity's Console and poke at the scene, instead of you copy-pasting errors to me.
- **Bridge** — the little server inside the Unity Editor that listens for those requests. Unity can be running while the bridge is off; that is exactly the state you are in.
- **Port 8080** — a numbered door on your own machine. "Nothing listening on 8080" means the program that should be answering at that door is not started.
- **Compile** — Unity turning your `.cs` text files into runnable code (`Assembly-CSharp.dll`). A red error means it failed and *nothing* in your game runs until it is fixed.
- **Re-import** — Unity noticing a file changed on disk outside the Editor. Clicking the Unity window triggers it.

---

## ~~STEP 4~~ — Train the PPO opponent — **I AM RUNNING THIS FOR YOU, DON'T START IT**

You don't need to do this. I launched it myself against the standalone build (`--num-envs=4
--time-scale=20 --no-graphics`) and it is running now at ~700 steps/second. Reward is climbing:
0.245 at 140k → 1.103 at 270k. **Do not run `mlagents-learn` yourself while mine is running** — two
trainers would fight over port 5004 and over the same `results\ppo_bots_01` folder.

The instructions below are kept for reference, and in case you ever need to re-run it.

<details>
<summary>Original step 4 instructions (click to expand)</summary>

### STEP 4 — Train the PPO opponent (one command, then wait)

Everything on my side is ready: the **Training** scene is configured and saved, `Fighter_A` has the `ShadowAgent`, `BehaviorParameters` (behavior name `ShadowBoxer`, 24 observations, 16 discrete actions) and `DecisionRequester` (10 decisions/second). I also had to **create the `shadowbox-rl` environment** — the brief said it existed, it didn't.

### 4a. Check the environment works (1 minute)

**Window: a NEW Anaconda Prompt** (don't reuse the `shadowbox` one — these two environments must never mix)

```
conda activate shadowbox-rl
mlagents-learn --help
```

*You should see:* a help listing with options like `--run-id`, `--resume`, `--force`.
*If you get "command not found":* the install didn't finish; tell me and paste the error.

### 4b. You do NOT press Play in Unity — read this first

I originally wrote these steps as "open the Training scene, press Play". Then I tested it and found a trap worth knowing about:

**In-Editor play mode completely freezes whenever Unity is not the focused window.** I measured it: 8.7 seconds of real time produced **0 frames** and the agent took **1 step**. There is no error — the trainer just waits forever for experience that is never generated. You would click the terminal to read your reward numbers and silently kill your own training run.

Player Settings → Run In Background does *not* fix this for the Editor (I tried; it governs standalone builds only).

**So instead, I built you a standalone training executable:**

```
shadowbox\build\training\SHADOWBOX_train.exe      173 MB, contains only the Training scene
```

It is immune to focus, faster than the Editor, and lets you run several copies in parallel. Build succeeded with **0 errors** and I verified `Unity.ML-Agents.dll`, `Grpc.Core.dll` and `Google.Protobuf_Packed.dll` are inside it, which is what lets the trainer connect.

**You can keep using your laptop normally while this trains.**

### 4c. Start training — ONE command, nothing to click (1 minute)

**Window: Anaconda Prompt `shadowbox-rl`**

```
conda activate shadowbox-rl
cd /d "C:\Users\Karam Hammouda\zero-to-hero-AI\shadowbox\opponent"
mlagents-learn shadowbox_ppo.yaml --run-id=ppo_bots_01 --env="C:\Users\Karam Hammouda\zero-to-hero-AI\shadowbox\build\training\SHADOWBOX_train.exe" --num-envs=4 --time-scale=20
```

That's it — no Play button. `--env` points at the executable, so ML-Agents launches and manages it itself.

**`--num-envs=4`** runs four copies of the game at once, roughly 4× the experience per second. You have 20 logical processors, so 4 is comfortable; you can raise it to 6 or 8 if the machine is otherwise idle.

*You should see:* four small game windows appear (they will look odd at 20× speed — that's correct), then within ~30 seconds, lines in the terminal like:

```
[INFO] ShadowBoxer. Step: 10000. Time Elapsed: 48.123 s. Mean Reward: -0.812. Std of Reward: 0.934.
```

**The number that matters is `Mean Reward`, and whether it goes UP.** It starts negative — the agent does nothing useful and gets hit — and should trend upward. `max_steps` is 1,500,000.

**Send me the first three `Step:` lines.** From the step count and elapsed time I get your training step rate, which is the baseline I need recorded *before* any graphics work. If it's unreasonably slow I'd rather know in minute two than at hour three.

#### If something goes wrong

| What you see | What it means | What to do |
|---|---|---|
| Four windows open then instantly close | The build cannot start | Double-click `SHADOWBOX_train.exe` by hand and tell me what happens |
| `The behavior name ShadowBoxer was not found` | The build has the wrong scene | Tell me — I rebuild it |
| `Previous run with id ppo_bots_01 exists` | You're re-running the same id | Add `--force` to overwrite, or `--resume` to continue it |
| Everything is very slow | Too many parallel envs for the machine | Drop to `--num-envs=2` |
| `API mismatch` / `communication version` | Python and the Unity package disagree | Stop and tell me; I checked these match (Unity package 4.2.0 speaks API 1.5.0, `mlagents` 1.1.0 matches) but I have not seen them actually shake hands yet |
| Mean Reward flat after ~200k steps | Genuine learning problem | Tell me the numbers. **Do not change the yaml or the reward yourself** — those are pinned, and changing them invalidates everything downstream |
| You need to stop | — | **Ctrl+C once** in the Anaconda Prompt and let it finish writing. It saves a checkpoint and closes the game windows itself. Resume with the same command plus `--resume` |

### 4e. When it finishes

Say "training done". The run writes to `opponent\results\ppo_bots_01\`, including `ShadowBoxer.onnx` — the trained policy. I then handle: `eval_policy.py`, `collect.py`, `distill_policy.py` (down to the 24-64-64-16 MLP), INT8 quantisation, `ood.py`, and the win-rate table before and after quantisation.

**Before you start, one thing to confirm.** In the Training scene I set both fighters' **Analytic Reach to 1.3**, because the project spec says "both fighters with Analytic Hits on (reach 1.3)". Your Show scene keeps its original 1.45. But the spec is ambiguous — `maxPunchRange` was *already* 1.3, so "reach 1.3" might have meant that field instead. **If 1.45 was deliberate, tell me now**: once PPO has trained against reach 1.3, changing it means retraining from scratch, because hit distance is part of the world the policy learned.

---

</details>

---

## Reference — how to re-run Part 4 from scratch

You should not need this, but if the dataset or models are ever lost:

**Window: Anaconda Prompt `shadowbox`**, from `shadowbox\pose`:

```
python build_dataset.py
python train.py --arch teacher
python train.py --arch student
python distill.py
python quant_ptq.py
python quant_qat.py
python own_quant.py 8
python own_quant.py 4
python plot_results.py
```

**TFLite is a different environment and needs one extra variable.** Window: Anaconda Prompt `shadowbox-tflite`, from `shadowbox\pose`:

```
conda activate shadowbox-tflite
set TF_USE_LEGACY_KERAS=1
python tflite_convert.py
```

That variable is not optional — TensorFlow 2.16 ships Keras 3, and its TFLite converter crashes on this model with `LLVM ERROR: Failed to infer result type(s)`. Setting it routes `tf.keras` to Keras 2, which converts fine.

---

## 🥊 STEP 5 — Play the game with the camera (Part 6)

**Status: wired, never tested end to end.** `PiLink` is now in the Show scene pointing at
`Fighter_A` (you) and `Fighter_B1` (the opponent), Pi at `192.168.1.83`, listening on 5005,
sending the game state to the Pi on 5006. The 6.6 FPS classifier is deployed and I verified
`features.py` is byte-identical on both machines.

The `PiLink` GameObject is **switched OFF on purpose**. `PiLink.Start()` seizes both fighters'
controllers, so if it were on while the Pi is quiet, your normal demo would have two statues.

### ⚠️ Do this only when no training is running
Each Unity player is 170–400 MB and the machine has been running near its memory limit. Check the
Anaconda Prompt — if PPO is still printing `Step:` lines, either wait for it to finish or press
Ctrl+C there first.

### 5a. Start the Pi (1 minute)

**Window: a terminal on your PC**

```
ssh karamh5@karamh5.local
source ~/shadowbox/.venv311/bin/activate
cd ~/shadowbox/pi
python pi_main.py --laptop 192.168.1.212 --clf models/student_ptq_int8.onnx --policy models/policy_ptq_int8.onnx --ood models/ood.json --speed-thr 0.693 --fallback auto
```

I ran this exact command on the Pi for 25 seconds with no errors, so the camera, the punch
classifier, the opponent policy and the OOD monitor all load and run together.

*You should see:* it opens the camera and starts printing. Leave this running.

- `--laptop 192.168.1.212` is your Wi-Fi address (I checked it today).
- `--speed-thr 0.693` comes from `pose/data/speed_thr.txt`, regenerated for the 6.6 FPS dataset.
- `--policy models/policy_ptq_int8.onnx` is the **retrained** opponent — the 10.6 KB INT8 model
  that now beats all five scripted bots, including the two it never trained against.
- `--fallback auto` lets the OOD monitor hand over to the scripted guard when you do something
  unlike anything it trained on. If anything behaves oddly, swap `auto` for `always` to take the
  AI out of the loop entirely and test only your camera control.

### 5b. Switch PiLink on (30 seconds)

**Window: Unity Editor**

1. Open `Assets\Scenes\Show`.
2. In the Hierarchy, click the **`PiLink`** object.
3. Tick the **checkbox next to its name** at the top of the Inspector (it is currently unticked).
4. Press **Play**.

### 5c. Box

Stand where the Pi's camera can see your **nose, both shoulders, both elbows, both wrists and both
hips** — same framing as when you recorded, about 2–2.5 m back, southpaw.

*You should see:* a line in the top-left of the game reading
`Pi RTT ... ms | fallback on/off | OOD score ...`. That text appearing at all means the two
machines are talking. Throw a jab and your fighter should throw one.

### What to tell me

| What happens | What it means |
|---|---|
| No `Pi RTT` line at all | No packets arriving. Firewall, wrong IP, or `pi_main.py` crashed — paste its output. |
| `Pi RTT` shows but your fighter never moves | Packets arrive but punches are not being classified. Tell me the RTT number. |
| Your fighter moves but throws the wrong punch | The classifier is working but confused — tell me which punch you threw and which it played. |
| It works | Tell me the RTT, and whether it feels responsive or laggy. |

**Expect it to feel slow.** The Pi runs the pose model at **6.6 frames per second**, so there is
roughly **150 ms** between your movement and the game seeing it, before any network time. That is
the pose stage, not the network and not the classifier — see `docs\PI_RESULTS.md`. It is a property
of running MediaPipe on a Pi 4, and it is one of the honest findings in the report rather than a bug.

### Turning it back off
Untick the `PiLink` checkbox. The Show scene goes back to the normal keyboard/bot demo.
