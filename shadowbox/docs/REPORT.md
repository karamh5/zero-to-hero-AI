# SHADOWBOX — results for ENGR 418 and CMPE 401

Karam Hammouda. All figures measured on the real hardware between 2026-12-02 and 2026-12-03.
Supporting detail: `PART4_RESULTS.md`, `PART5_RESULTS.md`, `PI_RESULTS.md`, `GRAPHICS.md`, `BASELINE.md`.

**Rule applied throughout: no number appears here that was not measured.** Where something is an
estimate, a bound, or rests on an unverified input, it says so in the row.

---

## The system

A Raspberry Pi 4 reads a webcam, runs MediaPipe pose, classifies the human's punch with a tiny INT8
1D-CNN, and sends it over UDP to a Unity 6 boxing game on a laptop. The opponent is a PPO policy
distilled to a 24-64-64-16 MLP, quantized to INT8, running on the same Pi. An out-of-distribution
monitor hands control to a scripted guard when the human behaves unlike anything in training.

| | |
|---|---|
| Laptop | Windows, 20 logical cores, discrete GPU |
| Edge device | Raspberry Pi 4 Model B Rev 1.4, Cortex-A72 aarch64, 4 cores, 8 GB |
| Camera | Anker PowerConf C200 |
| Game | Unity 6000.3.29f1, URP 17.3, ML-Agents 4.2.0 |

---

# ENGR 418 — edge AI

## 1. Dataset

Recorded by the author: 3 sessions × 7 classes. s01 and s02 at 60 s per class in normal room
lighting; s03 at 20 s per class in different lighting. **Train/test split is by session** —
s03 is held out entirely, so no frame behind a test window appears in training.

| | 10 FPS build | **6.6 FPS build (deployed)** |
|---|---|---|
| window | 8 frames × 36 features, 0.80 s | 8 frames × 36 features, **1.21 s** |
| matches the Pi's real rate | no (51 % time stretch) | **yes** |
| total windows | 4,134 | 2,925 |
| test windows | 579 | 391 |
| thinnest test class | 45 | **12 (`cross`)** |

The 6.6 FPS build exists because the Pi was *measured* at 6.60 FPS, not the ~10 assumed. See §5.

**Limitation stated up front:** the deployed build has 30 % less data and two test classes below the
30-window target (`cross` 12, `jab` 27). Its headline accuracy is therefore less well-evidenced than
the 10 FPS build's, and the two should not be compared as if equally powered.

## 2. Classifier accuracy (10 FPS build, 579 test windows)

| variant | accuracy | macro-F1 | size | latency (laptop) |
|---|---|---|---|---|
| teacher FP32 (32-64-64 CNN) | **0.9948** | 0.9923 | 89.3 KB | 26.9 µs |
| student FP32 (16-32) | 0.9914 | 0.9875 | 14.9 KB | 21.1 µs |
| student FP32, distilled | 0.9845 | 0.9811 | 14.9 KB | 18.6 µs |
| teacher PTQ INT8 | **0.9948** | 0.9923 | 29.0 KB | 37.4 µs |
| student PTQ INT8 (ORT) | 0.9896 | 0.9857 | **8.6 KB** | 34.3 µs |
| student QAT INT8 | 0.9879 | 0.9815 | 21.7 KB ᵃ | 33.7 µs |
| student, own NumPy quantizer w8/a8 | 0.9931 | 0.9905 | — | — |
| student, own NumPy quantizer w4/a8 | 0.5509 | 0.7262 | — | — |
| *distilled* student, own quantizer w4/a8 | 0.9741 | 0.9698 | — | — |
| **student PTQ INT8, TFLite** | **0.9914** | 0.9875 | 8.8 KB | **5.0 µs** |

ᵃ PyTorch's QAT export is a fake-quant graph — float weights plus Q/DQ nodes. The accuracy is a
valid INT8 simulation; the file size is **not** an INT8 size and must not be quoted as one.

**Own-quantizer cross-check:** 99.8 % prediction agreement with FP32 and 99.7 % with ONNX Runtime's
independent INT8 implementation. That agreement, not the accuracy, is the evidence that the
hand-written BatchNorm folding and scaling are correct.

Confusion matrices: `pose\results\confusion_teacher.png`, `confusion_student.png`.
Accuracy-vs-latency: `pose\results\accuracy_vs_latency.png`.

## 3. Deployed artefact (6.6 FPS build)

| | |
|---|---|
| File | `pose\models\student_int8.tflite`, **8.8 KB**, full-integer INT8 |
| Accuracy on held-out session | **0.9974** (391 windows) |
| Keras rebuild vs PyTorch after BatchNorm folding | max abs difference **3.81e-06** |
| Latency, Pi | **15.7 µs** |

## 4. Runtime comparison — the main quantisation finding

Same INT8 weights, two runtimes, two architectures:

| | laptop x86 | Pi ARM |
|---|---|---|
| ONNX Runtime FP32 | 21.1 µs | 70.7 µs |
| ONNX Runtime INT8 | 34.3 µs | 91.6 µs |
| **TFLite INT8** | **5.0 µs** | **15.7 µs** |

**ONNX Runtime's INT8 is slower than its own FP32 on both machines** — 1.8× on x86, 1.30× on ARM.
The initial hypothesis was that x86's wide float SIMD explained it and ARM would reverse the
ordering. ARM did not reverse it, which falsified that explanation. The surviving one is ONNX
Runtime's QDQ graph: INT8 weights wrapped in Quantize/Dequantize nodes that are not fused into
integer kernels on a model this small, so the conversion bookkeeping exceeds the arithmetic saved.
TFLite's full-integer converter emits real integer kernels and is fastest on both.

Confirmed a third time on a different model class — the Part 5 policy, an MLP rather than a CNN,
shows the same 1.28× penalty on the Pi. Two architectures, two model families, one cause.

**Conclusion: quantisation delivered its speed-up only through the right runtime.** Measuring one
runtime would have produced a confidently wrong result in either direction.

## 5. Pose time vs classifier time on the Pi

The required separate measurement. 300 frames, person in frame:

| stage | per frame | share |
|---|---|---|
| **MediaPipe pose** (complexity 1, 640×480) | **146.97 ms** | **99.7 %** |
| punch classifier (ONNX INT8, in situ) | 0.411 ms | 0.3 % |
| **Pi throughput** | **6.60 FPS** | |

**The pose model is ~357× more expensive than the classifier.** Taking the classifier from 91.6 µs
to 15.7 µs — a real 5.8× win — moves end-to-end throughput from 6.601 to 6.604 FPS.

This is the central edge-AI result: all of the quantisation work optimised **0.3 %** of the frame
budget, and that is only visible because the two stages were measured separately rather than as one
number. By Amdahl's law no amount of classifier optimisation can meaningfully speed up this system;
the pose stage is the only lever.

**Measurement note.** The classifier reads 0.411 ms in situ but 0.0916 ms in a tight 3,000-iteration
loop. Both are correct and they answer different questions — the tight loop compares runtimes
fairly, the in-situ figure describes the shipped system. The report uses each where it belongs.

**A correction, recorded deliberately.** Before the camera was connected, pose was measured on
synthetic frames at 80.2 ms and reported as an *upper bound*, on the reasoning that an empty frame
forces the full detector. That reasoning was inverted: MediaPipe runs the detector and then, only
when a person is found, the expensive landmark model — so an empty frame is the *cheapest* path. The
true figure is 1.83× worse than the claimed bound, and the error pointed optimistically.

## 6. Energy per decision: cited bound, **not a measurement**

No power meter was used. Cited board power for a Raspberry Pi 4B (third-party measurements, Raspbian Lite, no peripherals):
**2.7 W idle, 6.4 W at 400 % CPU stress** ([pidramble](https://pidramble.com/node/27)). Raspberry Pi's own white paper
gives only "3 to 4 W minimum" ([RP-010139](https://pip-assets.raspberrypi.com/categories/685-app-notes-guides-whitepapers/documents/RP-010139-WP-1-Use-case-specific%20thermal%20performance%20of%20Raspberry%20Pi%20SBCs.pdf)).
Policy plus monitor latency on the Pi, from the live logs (3,209 decisions): **median 216 us, p95 ~700 us**.
Charging the whole board at the stress figure for that window is an **upper bound of 1.4 mJ per decision (median), 4.5 mJ (p95)**.
The earlier 170 to 220 uJ figure from `bench_policy_pi.py` used an unsourced model and is withdrawn. A USB meter reading would replace this bound.

---

# CMPE 401 — reinforcement learning

## 7. Training

| | run 1 (`ppo_bots_01`) | run 2 (`ppo_bots_v2`) |
|---|---|---|
| Algorithm | PPO, 24 → 128 → 128 → 16 | same |
| Steps | 1,500,000 | **1,400,000** (last 100k abandoned to repeated OOM kills; reward still rising) |
| Wall time | 39 min | ~45 min |
| Throughput | ~700 env steps/s (4 envs) | ~300–600 (2 envs) |
| Opponents | scripted bots 0–2, uniform | same |
| Held out | bots 3–4 (`turtle`, `flurry`) | same |
| Time cost per decision | −0.0002 | **−0.002** |
| Proximity shaping | none | **+0.001 inside reach** |

Run 2 exists because run 1 produced a degenerate policy — see §9.

## 8. Win rates, distillation and quantisation — run 1

60 rounds per opponent. "Win" = more health at the final bell; 100–100 is a draw and not a win.

| model | size | random | advance | retreat | turtle ᴴ | flurry ᴴ |
|---|---|---|---|---|---|---|
| PPO teacher | 93.1 KB | 0.00 | 1.00 | 0.00 | 0.00 | 1.00 |
| distilled FP32 | 27.2 KB | 0.00 | 1.00 | 0.00 | 0.00 | 1.00 |
| distilled PTQ INT8 | **10.6 KB** | 0.00 | 1.00 | 0.00 | 0.00 | 1.00 |
| distilled QAT INT8 | 30.8 KB | 0.00 | 1.00 | 0.00 | 0.00 | 1.00 |

**Quantisation cost: zero.** The INT8 student is 8.8× smaller than the teacher and behaviourally
identical on every opponent. Mean health margin where it wins: +89 to +91 of 100.

**Distillation metric caution.** Action agreement with the teacher was only **27.5 %**, which looks
like failure. The exported teacher emits a *sampled* action and its modal action occurs ~17 % of the
time, so 27.5 % is near the ceiling for cloning samples. The behavioural check — identical win rates
— is what established the student was correct. Agreement was the wrong metric.

## 9. The degenerate policy, and the reward that caused it

Run 1 beat exactly the two bots that walk into range and drew 100–100 against the three that do not.
Instrumenting a round against a non-advancing bot:

```
step   myHP  oppHP   distance   my move      punches landed
   0    100    100     2.40 m   Idle              0
  40    100    100     2.56 m   LeadHook          0
  80    100    100     2.82 m   LeadHook          0
 110    100    100     2.95 m   LeadHook          0
```

Fighters start 2.40 m apart; `Resolve()` lands a punch only within `analyticReach` = 1.45 m; the
agent threw `LeadHook` almost every decision and **never selected `Forward`**. It punched thin air
for twenty seconds.

This was optimal for the reward given. With the old −0.0002 time cost, a full stalemate cost −0.04
while a single jab was worth +0.08 — stalling was nearly free and advancing was risky. The expected
return predicts the observed plateau:

```
⅓ beat advance:  +1 + 0.02 × 89  ≈ +2.78  →  +0.93
⅔ stalemate:      0 − 0.0002×200 ≈ −0.04  →  −0.03
                                  expected ≈ +0.90      observed plateau: 0.9–1.1
```

**Self-play made it unmistakable.** Two copies of a counter-puncher never close, so every episode
returned **−0.040 with a standard deviation of exactly 0.000** — identical outcomes, no variance,
therefore no advantage signal and no gradient. ELO drifted on noise alone (1187.8 → 1176.7).

**This is a reward-design result, not a training failure.** PPO solved the stated problem correctly;
the specification was the defect.

## 10. The fix and run 2

| | |
|---|---|
| Time cost | −0.0002 → **−0.002** (a stalemate now costs −0.40, worse than several exchanges) |
| Proximity shaping | **+0.001** per decision inside `analyticReach`, one-sided so defensive retreat is still free, capped at +0.20 per round |

Trained to **1,400,000 steps** (the last 100k abandoned after a fourth out-of-memory kill; reward
was still rising, so these figures are a floor, not a ceiling). Reward trajectory, against run 1
which had flatlined at ~1.0 by step 270k:

| step | run 1 | **run 2** |
|---|---|---|
| 270k | 1.10 ← plateau | 0.31 |
| 830k | ~1.0 | 0.99 |
| 1.19M | ~1.0 | 1.45 |
| **1.40M** | ~1.0 | **1.905** |

### Win rates after the fix (60 rounds per opponent)

| model | size | random | advance | retreat | turtle ᴴ | flurry ᴴ |
|---|---|---|---|---|---|---|
| **run 1 teacher** (for contrast) | 93.1 KB | 0.00 | 1.00 | 0.00 | 0.00 | 1.00 |
| **run 2 teacher** | 93.1 KB | 0.92 | 1.00 | 1.00 | 0.98 | 1.00 |
| distilled FP32, sampling | 27.2 KB | 0.97 | 1.00 | 1.00 | 1.00 | 1.00 |
| **distilled PTQ INT8, sampling** | **10.6 KB** | **0.97** | **1.00** | **1.00** | **1.00** | **1.00** |
| distilled QAT INT8, sampling | 30.8 KB | 0.95 | 1.00 | 1.00 | 1.00 | 1.00 |

The corrected reward turned a policy that beat 2 of 5 opponents into one that beats all 5, including
both it was never trained against. The 10.6 KB INT8 student reproduces the 93 KB teacher exactly —
in fact marginally above it on two opponents, which is sampling noise at n=60, not superiority.

### A second distillation result: a deterministic student cannot clone a stochastic teacher

Cloning the teacher's **sampled** action gives only **46.8 %** agreement; cloning its **argmax**
gives **96.7 %**. The obvious move is to clone the argmax — and it is wrong.

| | agreement | vs retreat | vs turtle ᴴ |
|---|---|---|---|
| teacher, sampling | — | **1.00** | **0.98** |
| teacher, argmax | — | **0.00** | — |
| student cloned on argmax, played argmax | 96.7 % | 0.00 | 0.00 |
| student cloned on samples, played argmax | 46.8 % | 0.00 | 0.00 |
| **student cloned on samples, playing sampled** | 46.8 % | **1.00** | **1.00** |

The teacher's stochasticity is **functionally necessary**: played deterministically the same network
drops from a 1.00 to a 0.00 win rate against the retreating bot. Beating an evasive opponent needs
varied pressure, not one repeated best-guess move.

Cross-entropy on sampled actions is maximum likelihood on the teacher's action *distribution*, so
that student had already learned the right thing — taking its argmax at inference was what destroyed
it. The fix was one line at inference (`LogitsOnnx(sample=True)`), not more training.

**The 96.7 % figure is the trap.** It is the better-looking number and the worse model. Agreement
measures imitation of a *choice*; what matters is imitation of a *distribution*.

### OOD monitor — run 2

| | run 1 | run 2 |
|---|---|---|
| Threshold | 4.03 | 4.38 |
| False-alarm rate on training-like states | 0.050 | 0.050 |
| Detection on held-out bot states | 0.994 | **0.866** |
| AUROC | 0.998 | **0.969** |

Detection fell, and the reason is a consequence of the policy improving rather than a regression:
run 1 collapsed into one stalled behaviour against every opponent that did not approach, so held-out
states looked wildly different from training states. Run 2 engages everyone, so the state
distributions genuinely overlap more. **A better fighter makes a harder OOD problem.** 0.969 at a
5 % false-alarm rate is still strong separation.

### Policy on the Pi — run 2

| artefact | latency | size | est. energy ᵇ |
|---|---|---|---|
| `policy_fp32.onnx` | 48.27 µs | 27.2 KB | 175.0 µJ |
| `policy_ptq_int8.onnx` | 62.09 µs | **10.6 KB** | 225.1 µJ |
| `policy_qat_int8.onnx` | 62.60 µs | 30.8 KB | 226.9 µJ |
| OOD monitor | 39.20 µs | — | — |

INT8 again 1.29× slower than FP32 under ONNX Runtime, reproducing §4 for a fourth time. Policy +
monitor = 87 µs, **0.09 %** of the 100 ms budget.

## 11. OOD monitor — run 1

Mahalanobis distance on the 24-dim observation with an EMA (α = 0.1), fitted on 80 % of training-bot
states, thresholded for a 5 % false-alarm rate on the remaining 20 %.

| | |
|---|---|
| Threshold | 4.03 |
| False-alarm rate on training-like states | **0.050** (target hit exactly) |
| Detection rate on held-out bot states | **0.994** |
| **AUROC** | **0.998** |

**Scope limit.** This was tuned on *two specific held-out bots*. It establishes separation between
those distributions and the training ones. It does **not** establish that the monitor fires on a
human, who is a third distribution measured by neither set. The live human test remains outstanding.

## 12. Policy on the Pi — run 1

| artefact | latency | size | est. energy ᵇ |
|---|---|---|---|
| `policy_fp32.onnx` | 47.10 µs | 27.2 KB | 170.7 µJ |
| `policy_ptq_int8.onnx` | 60.45 µs | **10.6 KB** | 219.1 µJ |
| `policy_qat_int8.onnx` | 60.70 µs | 30.8 KB | 220.0 µJ |
| OOD monitor | 41.56 µs | — | — |

Policy + monitor = **89 µs**, or **0.09 %** of the 100 ms decision budget at 10 Hz. The safety
monitor costs nearly as much as the policy it guards — worth knowing — but neither is anywhere near
the critical path, which remains the 147 ms pose stage.

ᵇ See §6: these rest on unverified wattages.

---

# Demo system

| | baseline | after graphics work |
|---|---|---|
| FPS @ 1920×1080, mid-fight | 114–121 | **84.8** ᶜ |
| CPU frame | 6.36 ms | 9.01 ms |
| GPU frame | 5.31 ms | 5.96 ms |
| MSAA | off | 4× |

ᶜ Measured while four ML-Agents training environments were saturating the CPU; the baseline was
measured idle. Not like-for-like — a worst case, still comfortably above the 60 FPS target.

GPU cost rose only 0.65 ms while adding 4× MSAA, SSAO, ACES tonemapping, bloom, film grain, a colour
grade and soft shadows, because the baseline measurement had established the frame was CPU-bound
rather than pixel-bound. Detail and the four mistakes made along the way: `GRAPHICS.md`.

**Assets:** no asset was downloaded. All arena surfaces are procedurally generated PBR materials
(value-noise height fields → albedo + normal maps, in code). All audio is synthesised at runtime by
`GameAudio.cs`; the project contains **zero audio files**, so there is no third-party audio licence
question. Characters and animations are from Adobe Mixamo under the author's account.

---

# Outstanding

| item | status |
|---|---|
| Run-2 win rates, OOD, Pi policy figures | done |
| End-to-end camera control, human in the loop | **done**: laptop USB camera and Pi both control the game, link verified both ways, RTT median ~17 ms (p95 33 ms); see `docs/FINAL_REPORT.md` |
| OOD monitor validated against a human | **done, negative result**: it fires on 100 % of human decisions; `auto` fallback now only logs until refitted on live play; `docs/OOD_MONITOR.md` |
| Energy per decision | cited upper bound 1.4 mJ (median), not measured; section 6 |
| Self-play ELO under the corrected reward | **not done**: `build/selfplay` was compiled before the reward fix and rebuilding needs the Unity Editor; the single-agent training build has the fixed reward |
| Pareto plot (accuracy, latency, estimated energy) | done: `pose/results/pareto.png`, from `pose/pareto.py`; energy is proportional to latency |
| 4-bit quantisation | simulated only (own NumPy quantizer, w4/a8, section 2 of `PART4_RESULTS.md`); not run on the Pi |
| Human test, fallback on vs off (points) | **not done**: needs the live-refit monitor and played rounds |
| Workout log | done: `docs/WORKOUT_LOG.md` |
| `cross` / `jab` test classes in the 6.6 FPS build | below target (12 / 27 windows); the cross was removed from the camera player, jab remains |
