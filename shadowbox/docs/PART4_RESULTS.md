# Part 4 — punch classifier results (ENGR 418)

> ## ⚠️ Two configurations now exist. Read this first.
>
> The Pi was measured at **6.60 FPS**, not the ~10 FPS the pipeline assumed (`docs\PI_RESULTS.md` §2).
> `pi_main.py` buffers the last 8 landmark frames, so a **live window genuinely spans 1.21 s**, while
> the original classifier was trained on 0.80 s windows — a 51 % time stretch between training and
> deployment that produces no error of any kind.
>
> The dataset was therefore rebuilt at `--target-fps 6.6` and the models retrained. **Both sets of
> artefacts exist**; the 10 FPS ones are preserved at `docs\backups\pose_10fps\`.
>
> | | 10 FPS (0.80 s window) | **6.6 FPS (1.21 s window)** |
> |---|---|---|
> | matches the Pi? | **no** — 51 % stretch | **yes** |
> | total windows | 4,134 | 2,925 |
> | test windows | 579 | 391 |
> | thinnest test class | 45 (`rear_hook`) | **12 (`cross`)** |
> | teacher | 0.9948 | 0.9821 |
> | student FP32 | 0.9914 | 1.0000 |
> | **student INT8 TFLite — ships** | 0.9914 | **0.9974** |
>
> **Do not read the 6.6 FPS column as "better".** It has 30 % less data and two test classes fell
> below target (`cross` 12, `jab` 27). A 1.0000 over 391 windows with n = 12 in a class is weaker
> evidence than 0.9914 over 579; the gaps are inside the noise.
>
> **The reason to ship the 6.6 FPS model is not accuracy — it is that it matches the device.**
> Recording 60 s each of just `jab` and `cross` as a new session (~2 minutes) would repair the thin
> classes and make the 6.6 FPS test set carry real weight.
>
> Everything below §1 describes the **original 10 FPS run**, which remains the better-evidenced
> experiment and the one whose latency numbers were measured on an idle machine.

All numbers measured 2026-12-02 on Karam's real recordings. Nothing here is synthetic or estimated. Raw log: `pose\results\results.csv`.

---

## 1. The dataset these numbers come from

| | |
|---|---|
| Sessions recorded | **s01, s02** (60 s per class) and **s03** (20 s per class, deliberately shorter) |
| Recording FPS | 24.8 (not 30 — handled by resampling, see §6) |
| Frames with no body found | **0.0 %** on every recording except two at 0.1 % |
| Resampled to | exactly **10.0 FPS**, so a window covers **0.80 s** |
| Window | **8 frames × 36 features** (18 normalised joint positions + 18 velocities), **7 classes** |
| Train / test split | **by session.** Train = s01 + s02. Test = **s03, never trained on** |
| Total windows | 4,134 — **3,555 train, 579 test** |

Per-class window counts:

| class | train | test |
|---|---|---|
| guard | 1,778 | 289 |
| jab | 297 | 48 |
| cross | 293 | 50 |
| lead_hook | 294 | 47 |
| rear_hook | 293 | 45 |
| lead_upper | 281 | 49 |
| rear_upper | 319 | 51 |

All seven classes clear the ≥100 train / ≥30 test targets.

---

## 2. Main results table

Test set = 579 held-out windows from session s03. Latency is per window, on Karam's laptop CPU (x86), ONNX Runtime, averaged over 2,000 runs after 200 warm-up runs.

**Deployment decision (Karam, 2026-12-02): the student trained directly on labels is what ships, not the distilled one.** Distillation measurably hurt clean accuracy here (§3b). `common.py` holds that choice in one place as `DEPLOY_STUDENT = "student"`, and every quantisation script reads it.

| # | variant | accuracy | macro-F1 | file size | latency ‡ |
|---|---|---|---|---|---|
| 1 | **teacher** FP32 (32-64-64 CNN) | **0.9948** | **0.9923** | 89.3 KB | 26.9 µs |
| 2 | **student** FP32 — the deployed one (16-32) | 0.9914 | 0.9875 | 14.9 KB | 21.1 µs |
| 3 | student FP32, **distilled** (not deployed, kept for comparison) | 0.9845 | 0.9811 | 14.9 KB | 18.6 µs |
| 4 | teacher **PTQ INT8** (ONNX Runtime, QDQ) | **0.9948** | **0.9923** | 29.0 KB | 53.0 µs |
| 5 | student **PTQ INT8** (ONNX Runtime) | 0.9896 | 0.9857 | **8.6 KB** | 38.8 µs |
| 6 | student **QAT INT8** (ONNX Runtime) | 0.9879 | 0.9815 | 21.7 KB † | 57.7 µs |
| 7 | student, **own NumPy quantizer**, w8/a8 | **0.9931** | **0.9905** | — | — |
| 8 | student, **own NumPy quantizer**, w4/a8 (simulated 4-bit) | **0.5509** | 0.7262 | — | — |
| 9 | *distilled* student, own quantizer, w4/a8 | **0.9741** | 0.9698 | — | — |
| 10 | **student PTQ INT8, TFLite** ← **the artefact that ships to the Pi** | **0.9914** | **0.9875** | 8.8 KB | **5.0 µs** |

† Row 6's file is *not* genuinely INT8-stored — see §4.1.
‡ Laptop latencies are noisy this run — see §4.7. The TFLite figure reproduced to 3 decimal places across two independent runs; the ONNX Runtime figures moved 15–70 % and should be treated as indicative only. **The Pi numbers are the ones the report depends on, and they are not measured yet.**

### Row 10 is the result

The deployed artefact is **as accurate as the FP32 model it came from** (0.9914, identical to row 2, same macro-F1), at **59 % of the size** and **4.2× the speed**. That is the outcome quantisation is supposed to produce and rarely does this cleanly.

Rows 5 and 10 are the *same quantised weights* run by two different runtimes: **38.8 µs vs 5.0 µs**. See §3a.

Row 7 is worth a note: the hand-written NumPy quantizer scores **0.9931**, *above* the FP32 model's 0.9914. That is one extra correct window out of 579 — quantisation noise acting as mild regularisation. It is well inside noise and should not be read as "8-bit beats float".

### Runtime cross-check (second runtime, required by the course)

The Keras rebuild with hand-folded BatchNorm was verified against PyTorch before conversion:

```
Keras vs PyTorch max difference: 4.77e-06
```

That is float32 round-off, so the folded Keras graph is numerically the same network. The TFLite accuracy drop (0.9810 ORT → 0.9775 TFLite) is therefore from TFLite's own quantisation choices — per-axis weight scales and its own calibration — not from a mistake in the conversion. 2 windows out of 579.

### Own-quantizer cross-check (the point of writing it)

| | agreement with FP32 | agreement with ONNX Runtime PTQ INT8 |
|---|---|---|
| own, 8-bit weights (deployed student) | **99.8 %** | **99.7 %** |
| own, 4-bit weights (deployed student) | 54.9 % | 54.7 % |
| own, 4-bit weights (distilled student) | 98.6 % | 98.6 % |

99.8 % agreement with FP32 and 99.7 % with ORT's independent INT8 implementation is strong evidence the hand-written BatchNorm folding, per-tensor symmetric weight quantisation and uint8 activation quantisation are all correct. That cross-check is the real deliverable here, more than the accuracy number.

The 4-bit rows are not a bug in the quantizer — the same code gives 98.6 % agreement on the distilled checkpoint. It is a property of the two models, and §3c measures why.

### Teacher confusion matrix (test set, 579 windows, 3 errors total)

```
             precision  recall  f1    support
guard          1.00     1.00   1.00    289
jab            0.98     0.98   0.98     48
cross          1.00     1.00   1.00     50
lead_hook      1.00     0.98   0.99     47
rear_hook      0.98     1.00   0.99     45
lead_upper     1.00     1.00   1.00     49
rear_upper     1.00     0.98   0.99     51
```

The only confusions are `jab ↔ rear_hook` and `rear_upper → rear_hook` — one window each. Plots: `pose\results\confusion_teacher.png`, `confusion_student.png`, `accuracy_vs_latency.png`.

---

## 3. Three findings that are more interesting than the accuracy

### a) The runtime mattered 6.8× more than the quantisation

Same student model, same INT8 weights, three ways of running it, all on the same laptop CPU:

| | latency | size | accuracy |
|---|---|---|---|
| FP32, ONNX Runtime | 18.6 µs | 14.9 KB | 0.9845 |
| **INT8, ONNX Runtime** | **34.3 µs** ← slower! | 8.6 KB | 0.9810 |
| **INT8, TFLite** | **5.0 µs** | 8.8 KB | 0.9775 |

Quantising for ONNX Runtime made the model **1.8× slower**. The identical quantisation run by TFLite is **6.8× faster than ORT's INT8** and **3.7× faster than ORT's FP32**.

**Why.** ONNX Runtime's PTQ output here is a **QDQ graph** — the INT8 weights are wrapped in explicit QuantizeLinear/DequantizeLinear nodes, and ORT only fuses those into true integer kernels when it recognises the pattern. On a model this small (a few thousand multiplies), the un-fused quantise/dequantise bookkeeping dominates the arithmetic it was supposed to make cheaper. TFLite's full-integer converter emits genuinely integer kernels with no per-node conversion, so the saving actually lands.

**The lesson, and it is the real edge-AI lesson in this project:** "quantise to INT8" is not by itself a speed optimisation. It is a *size* optimisation that *enables* a speed optimisation, and whether the speed arrives depends on the runtime's kernels and fusion. Measuring one runtime and generalising would have produced a flatly wrong conclusion — the ORT numbers alone say "INT8 hurts", the TFLite numbers say "INT8 is 3.7× faster than float".

**Still to be measured on the Pi.** All of the above is x86. The Pi's ARM cores have far less cache and relatively better 8-bit integer throughput, so the gaps should *widen* in INT8's favour — but that is a prediction, not a measurement, and `bench_pi.py` + `bench_tflite.py` exist to settle it. For the report, the defensible claim today is: *on x86, INT8 halves the model; the latency outcome ranges from 1.8× slower to 3.7× faster depending entirely on the runtime.*

### b) Distillation made the student **worse** on clean accuracy

Student trained directly: **0.9914**. Same student distilled from the teacher: **0.9845**.

Why: the task is nearly saturated. The teacher is at 0.9948 and the student reaches 0.9914 on its own, so the teacher's soft targets carry almost nothing the labels don't, while the KD loss term (α = 0.7 on the KL, only 0.3 on the true labels) pulls the student off the hard labels it was fitting fine. Distillation earns its keep when there is a real capacity gap; here there isn't.

**Acted on:** Karam chose the directly-trained student for deployment. `common.py` now holds `DEPLOY_STUDENT = "student"` as the single source of truth, and `quant_ptq.py`, `quant_qat.py`, `own_quant.py` and `tflite_convert.py` all read it. Every 8-bit result improved:

| | before (distilled) | after (direct) |
|---|---|---|
| PTQ INT8, ONNX Runtime | 0.9810 | **0.9896** |
| QAT INT8 | 0.9879 | 0.9879 |
| own NumPy w8/a8 | 0.9862 | **0.9931** |
| **PTQ INT8, TFLite (ships)** | 0.9775 | **0.9914** |

`distill.py` still runs and is still reported — it is just not what deploys. And §3c is the reason that nuance matters.

### c) Distillation bought quantisation robustness, not accuracy — and here is the measurement

Switching the deployment pipeline from the distilled student to the directly-trained one improved every 8-bit result and **destroyed** the 4-bit one:

| | 8-bit weights | 4-bit weights |
|---|---|---|
| deployed student (trained on labels) | **0.9931** | **0.5509** |
| distilled student | 0.9862 | **0.9741** |

So the ordering **reverses** with bit width. The obvious explanation — "distillation must produce smaller, tidier weights" — is **wrong**, and I checked before believing it. Folding BatchNorm and inspecting the tensors that actually get quantised:

| checkpoint | tensor | max\|w\| | max/std | weights crushed to 0 at 4-bit |
|---|---|---|---|---|
| deployed | conv0 | 0.948 | 3.7 | 21.4 % |
| deployed | conv1 | 1.539 | 3.6 | 19.7 % |
| distilled | conv0 | 1.163 | 4.3 | 25.6 % |
| distilled | conv1 | 2.000 | 4.7 | 24.2 % |

The distilled model's weight distribution is *worse* conditioned on every measure — larger outliers relative to spread, more weights lost to the 4-bit grid. Yet it survives 4-bit far better. So the weight histogram is not the mechanism.

**The actual mechanism is the shape of the minimum.** I tested it directly by injecting multiplicative Gaussian noise into every weight (5 seeds, mean accuracy):

| noise σ | deployed student | distilled student |
|---|---|---|
| 0 % (clean) | **0.991** | 0.984 |
| 1 % | **0.991** | 0.983 |
| 2 % | **0.992** | 0.983 |
| 5 % | **0.987** | 0.982 |
| **10 %** | 0.949 | **0.977** |
| **20 %** | 0.830 | **0.899** |

There is a clear **crossover between 5 % and 10 %**. The directly-trained model sits in a sharper, better minimum — higher peak, steeper walls. Distillation's soft targets (temperature 3, α 0.7) act as a regulariser that lands the student in a **flatter** minimum: slightly worse at the bottom, far more tolerant of being pushed around.

That maps onto the bit widths exactly. 8-bit perturbs each weight by roughly 0.4 % — deep in the region where the sharp model wins. 4-bit perturbs by roughly 6–7 % *and* zeroes a fifth of the weights outright — past the crossover, where flatness is what matters.

**Why this is the most useful finding in Part 4.** "We tried distillation and it gave 0.9845 instead of 0.9914, so we dropped it" is a dead end. The real conclusion is: *distillation traded 0.7 points of clean accuracy for a flatter minimum, which is worthless at 8 bits and decisive at 4 bits.* So the right engineering answer is not "distillation is bad" but **"pick the checkpoint to match your target precision"** — which is why rows 7–9 of the table report both, and why the deployed 8-bit artefact and the 4-bit study use different checkpoints on purpose.

### d) The teacher lost *nothing* to INT8

0.9948 → 0.9948, identical macro-F1. A 3-layer CNN on normalised pose coordinates has small, well-behaved weight distributions, which is the easy case for per-tensor quantisation. The student lost 0.35 points (0.9845 → 0.9810) because it has fewer channels, so each one carries more and quantisation error hurts relatively more.

---

## 4. Caveats — read these before quoting 99 %

I would rather these be written down than discovered by a marker.

1. **The QAT "INT8" file is 21.7 KB — larger than the PTQ INT8 at 8.6 KB.** PyTorch's QAT export writes a *fake-quant* graph: float weights plus Quantize/Dequantize nodes. The arithmetic is faithfully simulated at INT8 and the **accuracy number is valid**, but the file is not INT8-stored and gives no size saving. For a genuine INT8 deployment artefact, the PTQ file is the real one. Do not present 21.7 KB as "the INT8 model size".

2. **One subject, one camera position, one stance.** Every window is Karam, southpaw, ~2–2.5 m from the same webcam. The model has never seen another person, another angle, or an orthodox stance. Expect a large drop on anyone else. This is a legitimate scope for a course project but it must be stated.

3. **579 test windows, 45–51 per punch class.** One misclassified window is 0.17 % overall and ~2 % of a single class's recall. So the spread across rows 2, 5, 6, 7 and 10 — 0.9879 to 0.9931 — is **3 windows end to end**. Do not rank those five as if the ordering means anything; it does not. The differences that *are* real in this table are the big ones: teacher vs student (0.9948 vs 0.9914 is borderline), the 4-bit collapse (0.5509 vs 0.9741 is 245 windows), and the 6.8× runtime gap.

4. **The held-out session differs mainly in lighting, and that is a weak perturbation for a pose-based model.** MediaPipe converts pixels to joint coordinates, and `normalize_frame` then centres on the shoulders and divides by shoulder width, discarding position and scale. By the time the CNN sees the data, lighting has been almost entirely abstracted away. So 0.9948 largely demonstrates that *MediaPipe* is robust to lighting — it is not strong evidence the classifier generalises to new motion. A genuinely harder test would be a different person or a different camera angle.

5. **Training loss reached 0.0005.** The teacher has memorised the training set. That is not inherently wrong when test accuracy holds up, but it means the model is heavily overparameterised for the task, and it is why the much smaller student loses almost nothing.

6. **The laptop latencies in this run are noisy.** They were measured while a Unity standalone build was compiling on the same machine. The TFLite figure is trustworthy — 5.0426 µs vs 5.0392 µs across two independent runs, a 0.07 % difference. The ONNX Runtime figures are not: PTQ INT8 moved 34.3 → 38.8 µs, teacher PTQ 37.4 → 53.0 µs, QAT 33.7 → 57.7 µs between runs on identical models. Those should be re-measured on an idle machine before they go in the report, and the *ordering* conclusion in §3a is safe regardless (a 6.8× gap does not come from scheduler noise), but the individual ORT numbers are indicative only.

7. **Offline window alignment is cleaner than live.** In the dataset every punch window is cut with the speed peak at index 4 by construction, using smoothing that sees future frames. On the Pi, `pi_main.py` has to make that call from a rolling buffer in real time. The logic matches (`pk == PEAK_AT` plus a speed threshold), but live detection quality is **unmeasured**. The honest framing: 0.9948 is accuracy *given a correctly detected and aligned punch*, which is an upper bound on end-to-end live accuracy.

---

## 5. Still outstanding for the Part 4 deliverable

| Item | Status |
|---|---|
| Accuracy, per-class F1, confusion matrix — teacher and student | ✅ done |
| PTQ, QAT, own NumPy quantizer (8-bit and simulated 4-bit) | ✅ done |
| ONNX Runtime numbers | ✅ done |
| **TFLite numbers** | ✅ done — 0.9775 / 8.8 KB / **5.0 µs**, in a new isolated env `shadowbox-tflite` (TF cannot go in `shadowbox`: it would fight MediaPipe over numpy/protobuf) |
| **Pose time and classifier time measured separately on the Pi** | ⛔ not started — needs the Pi, and Karam's go-ahead for SSH |
| Accuracy-versus-latency plot | ✅ `pose\results\accuracy_vs_latency.png` (laptop latencies; will redo with Pi latencies) |

---

## 6. What I changed in the pipeline to get here, and why

Both changes were to `build_dataset.py` only. Original backed up to `docs\backups\build_dataset.py.orig`. No recording was altered except the one corrupt metadata field (§7). Full detail in `docs\CHANGELOG.md`.

### a) Fixed stride → timestamp resampling

The camera recorded at **24.8 FPS**, but the code kept every 3rd frame assuming 30 FPS. That made each window span **0.96 s instead of 0.80 s** — punches appeared 20 % slower in training than the Pi would see them at 10 FPS. Since `record.py` saves a real timestamp per frame, windows are now interpolated onto an exact 10 FPS grid, so the span is 0.80 s regardless of camera behaviour, and immune to the webcam drifting between sessions.

### b) Punch detector: `0.4 × percentile(speed, 97)` → `1.5 × median(speed)`

The old bar was wrecked by outliers: one fast motion lifts the 97th percentile, lifts the bar, and real punches fall below it. Same punch type, three sessions, old rule: bars of **0.657 / 1.144 / 1.738** — a 2.6× spread caused by the rule, not the punching. `s03_lead_upper` lost most of its windows that way (19 test windows against a target of 30).

I tested seven candidate rules against the ground truth that Karam threw about one punch per 1.5 s (≈0.67/s), scoring on **consistency across sessions**, because sessions *are* the train/test split — a detector that behaves differently on the test session biases the score:

| rule | rate spread across sessions (max/min) | mean \|rate − 0.67\| |
|---|---|---|
| `0.4 × p97` (original) | 1.06 – **1.96** | 0.292 |
| pooled `0.4 × p97` across files | 1.06 – 1.89 | 0.238 |
| `1.0 × median` | 1.02 – 1.20 | 0.444 |
| `1.2 × median` | 1.06 – 1.14 | 0.351 |
| **`1.5 × median`** ← chosen | **1.04 – 1.15** | **0.173** |
| `2.0 × median` | 1.04 – 1.37 | 0.146 |
| `p75` | 1.06 – 1.53 | 0.156 |

`2.0 × median` has a marginally better mean rate but under-detects `cross` badly (0.27/s against 0.67 expected) and its spread is worse. `1.5 × median` gives **0.79–0.88 punches/s on all six punch types across all three sessions**, against 0.40–1.45 before. Balanced per-class counts (§1) are the visible result.

## 7. The data bug this run uncovered

`s02_lead_hook.npz` had `session="s03"` stored inside while the filename said `s02`. `build_dataset.py` trusted the stored field, so a 60-second **training** recording was counted as **test** data — silently, with no error. It showed as `lead_hook` having 150 train / 191 test while every other punch class had ~300 / ~50.

Filename proven correct from two independent facts: the file was written at **04:22**, inside the s02 run (04:18–04:27, the s03 run was 04:27–04:33), and it is **60.0 s / 1,486 frames** like every s01/s02 file, where every genuine s03 file is **20.0 s / ~496 frames**.

Fixed by rewriting only the `session` field, after backing the file up to `pose\data\raw_backup\`. `frames` and `t` verified byte-identical before and after. `build_dataset.py` now takes session and label from the filename and prints a loud warning on any disagreement, so this cannot silently recur.

**Why this one matters beyond the fix:** had it gone unnoticed, the reported test accuracy would have been inflated by training data leaking into the test set — the single most common way an ML result turns out to be wrong.
