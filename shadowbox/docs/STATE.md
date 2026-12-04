# SHADOWBOX — STATE

> **2026-12-03 final pass:** all parts complete. Current status and open items live in `docs/FINAL_REPORT.md`; the board below is historical.

> ## Status board (updated 2026-12-02, end of session 1)
>
> | Part | Status |
> |---|---|
> | **Part 3** — the game | ✅ verified running; Show scene graphics rebuilt, **84.8 FPS @ 1080p** under load → `GRAPHICS.md` |
> | **Part 4** — punch reader | ✅ **complete**, incl. Pi. Shipped artefact **0.9914 / 8.8 KB / 15.7 µs on Pi** → `PART4_RESULTS.md` |
> | **Part 5** — PPO opponent | ✅ trained, distilled, quantized, OOD tuned → `PART5_RESULTS.md`. ⏳ self-play ELO running |
> | **Part 6** — Pi ↔ laptop link | ⛔ `PiLink` UDP round trip never run end-to-end |
> | **Part 7** — report | ⏳ results docs written; final report not assembled |
>
> **Open decisions for Karam** (none blocking, all cheap now / expensive later):
> 1. **Pi runs at 6.60 FPS, not 10** → live windows span 1.21 s vs the 0.80 s trained on. Fix: `build_dataset.py --target-fps 6.6` + retrain, ~4 min. → `PI_RESULTS.md` §2
> 2. **The PPO policy is a stalemate-exploiting counter-puncher** — beats bots that approach, draws against those that don't. Reward-design issue, three fixes listed. → `PART5_RESULTS.md` §3
> 3. **Energy figures are unverified** — the wattages came from a script docstring, not a measurement.
> 4. Nothing has been committed or pushed.

Written 2026-12-02. Phase A audit, read-only. Nothing was moved, deleted or edited to produce this file.

**Legend**
- **VERIFIED** = I ran it or read the actual bytes and confirmed it.
- **CLAIMED** = Karam says it works; I have not been able to confirm it myself.
- **UNVERIFIED** = exists on disk, never executed by anyone (or never executed on real data).

---

## 1. Folder tree as it actually is right now

```
C:\Users\Karam Hammouda\zero-to-hero-AI\          <- git repo (karamh5/zero-to-hero-AI, branch main)
└── shadowbox\                                     <- project root
    ├── .gitignore                                 (1 line: "miniconda/")
    ├── SHADOWBOX\                                      <- THE Unity project (confirmed: has Assets/, ProjectSettings/, Packages/)
    ├── opponent\                                  <- EMPTY
    ├── pi\
    │   ├── fps_test.py                            (688 B)
    │   └── pose_landmarker_lite.task              (5.78 MB MediaPipe model)
    ├── reports\
    │   └── setup_notes.md                         (173 B)
    ├── docs\                                      <- created today (this file)
    ├── learn\                                     <- created today (empty)
    └── shadowbox code\                            <- all the real Python + the two unused C# files
        ├── .gitignore
        ├── pose\      (14 .py files + empty data\raw\)
        ├── opponent\  (10 .py + 2 .yaml)
        ├── pi\        (8 .py)
        └── unity_scripts\
            ├── Pi Links\PiLink.cs                 (4.7 KB)
            └── Shadowbox Agent\ShadowAgent.cs     (2.3 KB)
```

So: **two** `pi` folders and **two** `opponent` folders exist (the top-level ones are empty/near-empty, the real code is under `shadowbox code\`). This is the duplication the flatten in Phase B fixes. See `docs\LAYOUT.md` once the layout is approved.

**The reference guides are NOT on disk.** I searched the whole repo for `SHADOWBOX_build_guide_v2.md`, `SHADOWBOX_part4_part5.md`, `SHADOWBOX_fast_track.md` and for any `.md` under `shadowbox\` — the only markdown that exists is `reports\setup_notes.md`. If those guides live in the Claude project files, paste or attach them; I am working from the code itself until then. *(VERIFIED by `find`.)*

---

## 2. The hard invariants — checked against the real files

These are the numbers the whole ML pipeline is pinned to. I read them out of the source, not out of the brief:

| Invariant | Required | Found in code | Where | Status |
|---|---|---|---|---|
| Observation vector | 24 floats | `public const int ObsSize = 24;` | `SHADOWBOX\Assets\Scripts\Fighter.cs:12` | VERIFIED |
| Action space | 16 discrete moves | `public const int Count = 16;` and the `Move` enum has exactly 16 entries (Idle … SlipRight) | `SHADOWBOX\Assets\Scripts\Moves.cs` | VERIFIED |
| Pose window | 8 frames | `T = 8` | `shadowbox code\pose\features.py` | VERIFIED |
| Pose features per frame | 36 | `N_POS = 18`, `N_FEAT = 36` (18 positions + 18 velocities, 9 joints × x,y) | `features.py` | VERIFIED |
| Pose classes | 7 | `CLASSES = ["guard","jab","cross","lead_hook","rear_hook","lead_upper","rear_upper"]` | `features.py` | VERIFIED |
| Teacher / student nets | 1D-CNN | teacher `(32,64,64)`, student `(16,32)`, input `(batch, 36, 8)` | `pose\models.py` | VERIFIED (code only, never trained) |
| Reward | damage dealt − damage taken, −0.0002 time cost, ±1 outcome | `AddReward(0.02f*dealt - 0.02f*taken)` etc. | `unity_scripts\Shadowbox Agent\ShadowAgent.cs` | VERIFIED (code only, never compiled) |

Nothing here has been changed by me, and nothing here gets changed without your explicit yes.

---

## 3. Unity project — `shadowbox\game`

*VERIFIED from `ProjectSettings\ProjectVersion.txt` and `Packages\manifest.json`:*

- Editor **6000.3.29f1** — matches the brief.
- URP **17.3.0**, ML-Agents **4.2.0**, Input System 1.20.1, Timeline, AI Navigation.
- `com.coplaydev.unity-mcp` is installed as a git package → the MCP bridge *is* set up on the Unity side.
- One scene only: `Assets\Scenes\SampleScene.unity` (33 KB). **There is no separate Training scene and no Show scene yet** — Phase E depends on splitting these.

**Scripts actually inside the Unity project** (`Assets\Scripts\`, so these are the only ones Unity compiles):

| File | Size | Status |
|---|---|---|
| `Fighter.cs` | 32.8 KB | CLAIMED working (Karam ran it) |
| `Match.cs` | 18.1 KB | CLAIMED |
| `GameAudio.cs` | 32.4 KB | CLAIMED |
| `ShowBuilder.cs` | 55.2 KB | CLAIMED |
| `RingBuilder.cs` | 8.4 KB | CLAIMED |
| `Moves.cs` | 2.0 KB | CLAIMED |
| `CameraFollow.cs` | 2.1 KB | CLAIMED |

**Scripts NOT inside the Unity project — this is a real gap:**

- `ShadowAgent.cs` (the ML-Agents agent, Part 5)
- `PiLink.cs` (the UDP bridge to the Pi, Part 6)

Both sit in `shadowbox code\unity_scripts\`, which is **outside** `SHADOWBOX\Assets\`. Unity has therefore **never compiled either file**. Part 5 cannot start and Part 6 cannot be tested until they are copied into `Assets\Scripts\part5\` and `Assets\Scripts\part6\`. I have not copied them yet — that is a file move and needs your yes.

**Art already imported** (VERIFIED, with sizes — these matter for repo size):

| Asset | Size |
|---|---|
| `Characters\ref.fbx` (referee) | 54.9 MB |
| `Characters\judge.fbx` | 54.6 MB |
| `Characters\Fighter.fbx` | 53.4 MB |
| `Models\Fighter.fbx` (duplicate of the above, same byte size) | 53.4 MB |
| `Characters\Opponent.fbx` | 43.2 MB |
| `Characters\ring_girl1.fbx` | 15.3 MB |
| `Characters\ring_girl 2.fbx` | 6.9 MB |
| SpacePirate diffuse/normal/specular PNGs | ~14 MB total |

`Characters\Fighter.fbx` and `Models\Fighter.fbx` are **the same file twice** — md5 `175495c9a7011de50ecb22c5fed9cc3d` on both. 53.4 MB of pure duplication. I have **not** deleted either: Unity tracks assets by the GUID in the `.meta` file, not by content, so a prefab or the scene may reference specifically one of them and deleting the wrong one breaks a reference silently. Removing it safely needs the Editor open (check both for "Find References In Scene", then delete the unused one). Parked until the MCP connection is up.

That is roughly **300 MB of FBX/PNG**. `game\game.gitignore` already ignores `Assets/Models/` and `Assets/Animations/` — but it is named `game.gitignore`, **not** `.gitignore`, so **git is ignoring none of it right now**. `git status` confirms `Assets/Characters/`, `Assets/Models/`, `Assets/Animations/` are all untracked-and-offered. Fixing this is a Phase B item.

Also untracked and probably should not be committed: `SHADOWBOX\match_log.csv`.

---

## 4. Part 4 — the punch reader (`shadowbox code\pose`)

All 14 scripts exist: `record.py`, `build_dataset.py`, `train.py`, `distill.py`, `quant_ptq.py`, `quant_qat.py`, `own_quant.py`, `tflite_convert.py`, `plot_results.py`, `bench_pi.py`, `boxingvi_extract.py`, `features.py`, `models.py`, `common.py`.

- **`data\raw\` is EMPTY — 0 files.** VERIFIED by counting. There is no `dataset.npz`, no `results\`, no trained weights anywhere.
- So: **no accuracy number, no F1, no confusion matrix, no quantization result exists for this project.** Anything you may have seen earlier came from synthetic data.
- `common.py` reads `data/dataset.npz` and writes `results/results.csv` with columns `variant, accuracy, macro_f1, size_kb, latency_us`. Those are the columns the ENGR 418 table will be built from.
- Status of every Part 4 script: **UNVERIFIED** (read-through only; nothing can run until you record).

**What this blocks:** everything in Phase C step 7. You have to record s01–s04 (s03/s04 in different lighting). Steps for that go in `START_HERE.md`.

---

## 5. Part 5 — the PPO opponent (`shadowbox code\opponent`)

Present: `shadowbox_ppo.yaml`, `shadowbox_selfplay.yaml`, `eval_policy.py`, `collect.py`, `distill_policy.py`, `ood.py`, `ood_runtime.py`, `fallback.py`, `env_utils.py`, `analyze.py`, `bench_policy_pi.py`.

- **Nothing trained.** No `results\` folder, no `.onnx`, no checkpoints. VERIFIED (the folder has only source).
- `ShadowAgent.cs` has never been compiled (see §3). The agent also expects `Match.I`, `Match.I.ResetRound()`, `Match.I.IsOver`, `Match.I.Result`, `Match.I.a` and `Fighter.Observe(float[])` / `Fighter.Request(Move)` to exist with those exact signatures. I have *not* yet confirmed those members exist in `Match.cs` / `Fighter.cs` — that confirmation is what the clean-compile gate (Phase A step 3) is for.
- Status: **UNVERIFIED**.

## 6. Part 6 — Pi ↔ laptop link

- `pi_main.py` (7.3 KB) exists in `shadowbox code\pi\`, plus `features.py`, `ood_runtime.py`, `fallback.py`, `bench_pi.py`, `bench_policy_pi.py`, `bench_tflite.py`.
- `PiLink.cs` defaults: Pi IP `192.168.1.83`, Unity listens on **5005**, sends to Pi on **5006**, `sendInterval = 0.1 s` (10 decisions/second — deliberately the same rate as training, DecisionPeriod 5 × 0.02 s).
- `reports\setup_notes.md` records: **laptop 29.8 FPS, Pi 10.45 FPS**, laptop `192.168.1.212`, Pi `192.168.1.83`, Pi venv `source ~/shadowbox/.venv311/bin/activate`.
  - ⚠️ Two mismatches to resolve: the brief says the Pi venv is `~/.venv311`, the note says `~/shadowbox/.venv311`. And the "29.8 / 10.45 FPS" numbers have no label saying *what* was measured (almost certainly MediaPipe pose throughput from `fps_test.py`, which runs for 60 s and prints avg FPS — but that is my inference, not a fact). Both get confirmed before they go in the report.
- ⚠️ **The "Pi 10.45 FPS" number does not measure the pipeline you will actually ship.** `pi\fps_test.py` uses the *new* MediaPipe Tasks API with `pose_landmarker_lite.task`. But `pi\pi_main.py` line 57 uses the *legacy* `mp.solutions.pose.Pose(model_complexity=1)` — a different, heavier model. So 10.45 FPS is the throughput of a model the real program never loads. The Pi number in the report has to be re-measured with `pi_main.py`'s own pose call, and it will probably be **slower**. (VERIFIED by reading both files; the "probably slower" is my inference — complexity-1 Full is heavier than Lite.)
- ✅ Good news on the matching question: `pose\record.py` line 20 and `pi\pi_main.py` line 57 **both** use `mp.solutions.pose.Pose(model_complexity=1)`. Training data and Pi inference therefore come from the same pose model, which is the thing that would silently wreck accuracy if it were mismatched. `record.py`'s `--complexity` help text already warns "MUST match the Pi setting"; the defaults agree, so leave both at 1.
- `features.py` exists in **two** places after the flatten — `pose\features.py` and `pi\features.py`, both 1871 B, byte-identical. Its own docstring says "Shared by the laptop AND the Pi. Do not edit one copy without copying to the other." That is a hand-synced duplicate, i.e. a bug waiting to happen: if they ever differ, the Pi will compute features the model was not trained on and accuracy will collapse in a way that looks like a hardware problem. **Mitigation chosen:** `pose\features.py` is the source of truth; `pi\features.py` is a copy that gets refreshed by the same `scp` line that deploys the models (Phase F). I did *not* replace it with an import, because the Pi copy has to be standalone for `scp` deployment to stay a one-liner.
- Status: **UNVERIFIED**, and no Pi command has been run by me.

## 7. Part 7 — report

Does not exist. No `docs\ASSET_LICENSES.md`, `docs\CHANGELOG.md`, `START_HERE.md`, no `learn\` notes. Being created as the phases complete.

---

## 8. Blockers right now, in priority order

1. ~~**Unity MCP is not connected.**~~ **RESOLVED 2026-12-02.** Karam started the bridge. Console readable, compile verified, baseline measured.
2. ~~**Layout flatten not approved.**~~ **RESOLVED** — approved and applied; see `docs\CHANGELOG.md`.
3. ~~**No dataset.**~~ **RESOLVED.** Karam recorded s01–s03 (he chose to skip s04 and shortened s03 to 20 s deliberately). 4,134 windows, all 7 classes above target. Part 4 is **trained, distilled, quantized and benchmarked** — see `docs\PART4_RESULTS.md`.
4. ~~**Nothing trained for Part 5.**~~ Partially resolved: the Training scene exists, is configured, and the ML-Agents components are on `Fighter_A`; a standalone training build exists and `shadowbox-rl` is created and verified. 🔴 **PPO itself has not been run yet** — that is Karam's `START_HERE.md` step 4 and is now the #1 blocker.
5. **The three reference guides are missing from disk.** Karam confirmed he does not have them; I am working from the code and will flag anything I infer rather than read.
6. 🔴 **Pi untouched.** No SSH, no Pi benchmark. Needs Karam's go-ahead. Two Pi numbers are required for the report (pose time and classifier time separately) and the `setup_notes.md` figure of 10.45 FPS is not usable (see §6).
7. ~~**Two open questions for Karam.**~~ **Both answered and applied 2026-12-02:**
   - **`analyticReach` = 1.45** everywhere (1.45 was deliberate). Training scene reverted from 1.3 and the standalone build rebuilt; verified by byte-scanning `level0` for the float. `maxPunchRange` remains 1.3.
   - **The directly-trained student deploys**, not the distilled one. `common.py` → `DEPLOY_STUDENT = "student"`. Shipped INT8 TFLite artefact is now **0.9914 / 8.8 KB / 5.0 µs** — same accuracy as FP32, 59 % of the size, 4.2× the speed.

## 10. What is verified about the shipped Part 4 artefact

`pose\models\student_int8.tflite` — 8.8 KB, full-integer INT8.

| check | result |
|---|---|
| Keras rebuild matches PyTorch after hand-folding BatchNorm | max abs difference **3.81e-06** (float round-off) |
| accuracy on the held-out session | **0.9914**, macro-F1 0.9875 — identical to the FP32 source |
| own NumPy quantizer agrees with ONNX Runtime's independent INT8 | **99.7 %** |
| latency, laptop | **5.0 µs**, reproduced to 0.07 % across two runs |
| latency, **Pi** | ⛔ **not measured** — required for the report |

## 9. Baseline measurements — TAKEN ✅

Full numbers in **`docs\BASELINE.md`**. Headlines:

- **Compile: 0 errors.** `Assembly-CSharp.dll` grew by 5,120 bytes, which is the two previously-uncompiled scripts going in. 2 warnings, both from packages (MCP websocket, VS UDP port), neither from project code.
- **Demo FPS at 1920×1080: 114–121**, against a 60 FPS target. CPU 6.36 ms, GPU 5.31 ms out of a 16.67 ms budget.
- **The frame is CPU-bound, not pixel-bound** — 5.4× the pixels cost only ~5 % of the frame rate. Phase E should spend GPU and protect CPU.
- **Runtime scene cost:** 2,246 transforms, 34 skinned meshes, 13 lights, 17 audio sources.
- **The game genuinely works**: I watched a full match run `Loading → Entrance → Sign → Fight → KO → Ended`, with Fighter_B1 (BotAdvance) winning by KO in round 2. Karam's Part 3 claim is now VERIFIED rather than CLAIMED.
- **Training-mode step rate: deliberately not measured yet.** The real quantity is env-steps/second under `mlagents-learn` at 20× and that needs the Phase D components. Phase D precedes Phase E, so it still gets measured before any graphics change — recorded as a hard gate in `BASELINE.md` §5.

The two numbers in `setup_notes.md` (laptop 29.8, Pi 10.45) are about the *camera/pose* path, not the game, and the Pi one needs re-measuring (see §6).
