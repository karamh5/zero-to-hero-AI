# Pi benchmarks (ENGR 418 edge deliverable)

Measured 2026-12-02 over SSH on the real device. Raw JSON: `reports\pi\bench_pi.json`.

## The device

| | |
|---|---|
| Model | **Raspberry Pi 4 Model B Rev 1.4** |
| CPU | Cortex-A72, **aarch64, 4 cores** |
| RAM | 7,819 MB (8 GB) |
| OS Python | 3.11.18, venv at `~/shadowbox/.venv311` |
| `vcgencmd get_throttled` | **`0x0`** — never throttled, so these are clean numbers, not thermally capped ones |
| Temperature during the run | 48.7 °C |
| onnxruntime | 1.32.0 |
| ai_edge_litert (TFLite) | 2.4.1 — **installed by me today**; the Pi had no TFLite runtime at all |
| mediapipe | 0.10.14 — same version as the laptop that produced the training data ✅ |
| numpy | 1.26.4 — same as the laptop ✅ |
| `features.py` | md5 `327ddba…` — **verified byte-identical to the laptop copy** before benchmarking |

That last check matters more than it looks: if the Pi's `features.py` differed by one line, it would compute features the model was never trained on and accuracy would collapse in a way that looks exactly like a hardware fault.

---

## 1. Classifier latency on ARM — and the headline result

Per 8×36 window, 3,000 iterations after 200 warm-up, same model files that were benchmarked on the laptop.

| runtime | precision | Pi latency | laptop latency | Pi / laptop | size |
|---|---|---|---|---|---|
| **TFLite** | **INT8** | **15.7 µs** | **5.0 µs** | 3.1× | 8.8 KB |
| ONNX Runtime | FP32 | 70.7 µs | 21.1 µs | 3.4× | 14.9 KB |
| ONNX Runtime | INT8 (QDQ) | **91.6 µs** | 34.3–38.8 µs | 2.4–2.7× | 8.6 KB |

### Two findings, and the second one is the important one

**(a) The Pi is ~3× slower than the laptop.** Consistent across all three configurations (3.1×, 3.4×, 2.4–2.7×), which is a sanity check that nothing odd is happening — a single outlier ratio would have suggested a measurement problem.

**(b) ONNX Runtime's INT8 is slower than its own FP32 on ARM too — 91.6 µs vs 70.7 µs, 1.30× slower.**

This is the result worth putting in the report, because it **refutes the obvious explanation**. On the laptop, ORT INT8 came out 1.8× slower than ORT FP32, and the natural hypothesis was "x86 has wide float SIMD and a big cache, so it is simply good at float; ARM will reverse this." It did not reverse. ARM shows the same effect, just smaller (1.30× vs 1.8×).

So the slowdown is **not** an architecture property. It is a property of ONNX Runtime's **QDQ graph**: the INT8 weights sit wrapped in explicit Quantize/Dequantize nodes, and when ORT fails to fuse them into true integer kernels it genuinely converts back and forth at every layer boundary. On a model with only a few thousand multiplies, that bookkeeping costs more than the integer arithmetic saves — on both CPUs.

TFLite's full-integer converter emits real integer kernels, and it is the fastest option on **both** machines: **4.5× faster than ORT FP32 and 5.8× faster than ORT INT8 on the Pi.**

**Conclusion for the report:** quantisation delivered its speed-up here *only* through the right runtime. Measuring one runtime on one architecture would have produced a confidently wrong conclusion in either direction. `student_int8.tflite` is the artefact that ships.

---

## 2. Pose time vs classifier time — the split that matters

This is the required deliverable, and it reframes the whole project.

Measured on the real device with an **Anker PowerConf C200** webcam on `/dev/video0`, a person in frame, 300 frames:

```json
{
  "fps": 6.60,
  "pose_ms": 146.97,
  "classifier_ms": 0.411,
  "capture_plus_pose_ms": 150.66,
  "cpu_util_percent": 57.5
}
```

| stage | time per frame | share |
|---|---|---|
| **MediaPipe pose** (complexity 1, 640×480) | **146.97 ms** | **99.7 %** |
| **Punch classifier** (ONNX INT8, in situ) | **0.411 ms** | **0.3 %** |
| capture + colour convert (the remainder) | ~3.7 ms | |

**The pose model is ~357× more expensive than the classifier.**

Every bit of quantisation, distillation and 4-bit work in Part 4 optimised **0.3 % of the frame budget**. Taking the classifier from 91.6 µs to 15.7 µs — a genuine 5.8× win — moves end-to-end throughput from 6.601 FPS to 6.604 FPS.

That does not make the work wasted; it is the most useful engineering lesson in the project, and it is only visible because pose and classifier were measured **separately** rather than as one number. The intuition that the network you wrote is the expensive part was wrong by more than two orders of magnitude. Profile before optimising.

### ⚠️ Correction: my earlier "upper bound" was wrong, and wrong in the unsafe direction

Before the camera was connected I measured MediaPipe on synthetic frames and got **80.2 ms**, which I reported as an **upper bound** on the grounds that with no person in frame MediaPipe "runs its full person detector every frame — the slowest path it has".

**That reasoning was backwards.** The real figure is **146.97 ms — 1.83× worse than the bound I claimed.**

Why I had it inverted: when no person is found, MediaPipe runs only the detector and then *stops*. When a person **is** found, it runs the pose-landmark model as well, every frame. The landmark model is the expensive stage, so "no person in frame" is the **cheapest** path, not the slowest. My 80.2 ms was effectively a *lower* bound.

Two things worth taking from this. First, the number: 147 ms, not 80 ms. Second: a bound is only as good as the argument behind it, and an unverified bound stated confidently is worse than no number at all, because the error pointed the optimistic way — I would have planned the demo around 12.5 FPS when the device delivers 6.6.

### The real throughput, and the pipeline mismatch it exposes

**The Pi sustains 6.60 FPS**, not the ~10 FPS the whole pipeline was built around.

`reports\setup_notes.md` recorded "Pi: 10.45 FPS", measured with `pose_landmarker_lite.task` via the Tasks API — a **lighter model than `pi_main.py` actually loads** (legacy `mp.solutions.pose` at complexity 1). That is why it was flagged as unusable, and the gap is now quantified: the real pipeline is **1.58× slower** than that figure suggested.

This matters beyond the report, because three things were deliberately aligned at 10 Hz:

| | assumed | actual |
|---|---|---|
| `build_dataset.py --target-fps` | 10.0 | — |
| `DecisionPeriod 5` × 0.02 s | 10/s | 10/s |
| `PiLink.sendInterval` | 0.1 s = 10/s | 10/s |
| **Pi pose pipeline** | ~10/s | **6.60/s** |

`pi_main.py` keeps the last 8 landmark frames, so on the real device **a window spans 8 / 6.60 = 1.21 s, not the 0.80 s the classifier was trained on** — a 51 % time stretch between training and deployment. This is the same class of bug as the original 24.8-vs-30 FPS stride problem, just at the other end of the pipeline.

**Options, with costs:**

1. **Rebuild the dataset at `--target-fps 6.6` and retrain** — about 4 minutes end to end, and the timestamp resampling was built precisely to make this free. Training then matches deployment exactly. Shapes stay 8×36×7, so no hard rule is touched.
2. **Run the Pi at `--complexity 0`** (the lite landmark model) to buy frame rate — but the training data was captured at complexity 1, so the landmark distributions would no longer match, which is the failure mode that looks like a hardware fault.
3. **Accept the stretch** and report it as a known limitation.

Option 1 is the right call and is cheap. Flagged for Karam rather than done unilaterally, because it changes which model ships.

### A second, smaller honesty note on the classifier figure

The classifier shows **0.411 ms here** but **0.0916 ms** in the isolated benchmark — 4.5× apart, same model, same device.

Neither is wrong; they measure different things. The isolated number is a tight 3,000-iteration loop with a hot cache and a quiet machine. The 0.411 ms is *in situ*: called once per frame, cache cold, sharing four cores with MediaPipe at 57.5 % CPU. **The in-situ number is the one that describes the shipped system**; the tight-loop number is the one that compares runtimes fairly. The report should carry both and say which is which.

---

## 3. End-to-end budget for the live demo

| | |
|---|---|
| Pose | ~80 ms |
| Classifier (TFLite INT8) | 0.016 ms |
| UDP round trip, Pi ↔ laptop | not yet measured (`PiLink` writes `rtt_log.csv`) |
| **Pi decision rate** | **~12 FPS ceiling, ~10 FPS realistic** |
| Game decision rate | 10/s (`DecisionPeriod 5` × 0.02 s) |
| `PiLink.sendInterval` | 0.1 s = 10/s |

All three rates agree at ~10 Hz, which is not a coincidence — the training decision period was chosen to match what the Pi can actually deliver. The pose stage is the binding constraint and always was.

---

## 4. What is still missing

| | status |
|---|---|
| Classifier latency, ONNX vs TFLite, on ARM | ✅ done |
| Pose vs classifier split | ⚠️ **upper bound only** — needs a camera on the Pi |
| Policy latency + energy per decision (`bench_policy_pi.py`) | ⛔ waiting on the trained policy ONNX |
| OOD monitor latency | ⛔ waiting on `ood.json` |
| End-to-end UDP round trip (`PiLink`) | ⛔ not yet run |

### A note on the energy estimate

`bench_policy_pi.py` takes `--idle-w` and `--full-w` and computes
`energy = (P_idle + (P_full − P_idle) × 0.25 × util) × latency`.

I will **not** invent those wattages. They must either be measured with a USB power meter or cited from a published Pi 4 figure, and the report should say which. An energy number derived from a guessed wattage is not a measurement, and the 0.25 factor (one busy core out of four) is itself an approximation that needs stating.
