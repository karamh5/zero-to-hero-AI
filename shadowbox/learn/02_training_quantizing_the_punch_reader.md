# 02 — Training and shrinking the punch reader

~12 minute read. Covers everything that happened to your recordings after you stopped punching.

New words defined as they appear. Every number is from your actual run.

---

## 1. What we did, in order

1. Turned 21 recordings into **4,134 windows** of 8 frames × 36 numbers.
2. Trained a **teacher** (the big model) → 99.48 % on the held-out session.
3. Trained a **student** (the small model) two ways: from scratch, and by **distillation**.
4. **Quantised** the student four different ways, including a quantizer written from scratch in NumPy.
5. Found and fixed a data bug that was silently inflating the score.

---

## 2. Teacher, student, and why you want the small one

Your two models, from `pose\models.py`:

```
teacher: Conv1d(36→32) → Conv1d(32→64) → Conv1d(64→64) → average over time → Linear(64→7)
student: Conv1d(36→16) → Conv1d(16→32) →                 average over time → Linear(32→7)
```

| | teacher | student |
|---|---|---|
| FP32 file | 89.3 KB | **14.9 KB** |
| accuracy | 0.9948 | 0.9914 |
| laptop latency | 26.9 µs | 21.1 µs |

The student is **6× smaller** and gives up **0.34 percentage points**. On a Pi, where memory bandwidth and cache are the scarce resources, that is a trade you take every time.

### What a 1D-CNN actually does here

"Conv1d" = a small pattern detector slid along one axis. Your axis is **time** — 8 frames of it.

Think of the first layer as 32 little templates, each 3 frames wide, looking across all 36 numbers. One might learn "right wrist moving fast away from the shoulder line"; another "both wrists rising together". Each slides across the 8 frames and reports how strongly it matched at each position.

Then `.mean(dim=2)` **averages over time**. That is what makes the model robust to *when* in the window the punch happened — the detector only needs to have fired somewhere. Finally `Linear(→7)` turns those summaries into 7 scores; highest wins.

**Why not just a plain MLP on all 288 numbers?** It could work, but it would have to learn every pattern separately at every time position. The convolution shares one template across all positions, so it needs far fewer parameters and far less data. That is the whole idea behind convolution: *the same thing can happen at different times, so detect it with the same weights.*

---

## 3. Quantisation, explained properly

### The idea

A trained weight is a 32-bit float like `0.0732948`. **Quantisation** stores it as an 8-bit integer instead — one of 256 values — plus one shared scale factor per tensor.

Worked example on real numbers. Suppose a layer's weights run from −0.4 to +0.4:

```
scale = max|w| / 127 = 0.4 / 127 = 0.00315

store  w = 0.0732948  ->  round(0.0732948 / 0.00315) = round(23.27) = 23
recover    23 * 0.00315 = 0.07245
error      0.0732948 - 0.07245 = 0.00084     (about 1.1%)
```

Each weight is now **1 byte instead of 4**. Your student's INT8 file is **8.6 KB vs 14.9 KB**.

Why ~1 % error per weight doesn't ruin the model: errors are roughly independent and random, and each output sums over many weights, so they largely cancel. Your measured cost was **0.9845 → 0.9810**, about one third of one percent.

### The three ways to do it, and what you measured

**PTQ — Post-Training Quantisation.** Train in float, then quantise. You still need to know the *range* of each layer's activations, so you run ~300 training windows through and record min/max. That's **calibration**. Cheap: seconds. Your result: teacher **0.9948 → 0.9948** (lost nothing), student **0.9845 → 0.9810**.

**QAT — Quantisation-Aware Training.** Insert "fake quantise" steps *during* training: round to 8 bits on the forward pass, but let gradients flow through as if nothing happened. The model then learns weights that survive rounding. More expensive (a retrain) but usually more accurate. Your result: **0.9879**, better than PTQ's 0.9810. QAT earned its keep.

**Your own NumPy quantizer.** This is the one that proves you understand it, because nothing is hidden. It does three things by hand:

1. **Folds BatchNorm into the convolution.** BatchNorm at inference is just a multiply and an add per channel, so it can be absorbed into the conv's weights and bias — same maths, one fewer layer. This is standard before quantising, because a separate BatchNorm would need its own quantisation range.
2. **Quantises weights** per tensor, symmetric (zero maps to zero), to `WBITS` bits.
3. **Quantises activations** to uint8 with a calibrated range (asymmetric, because post-ReLU activations are ≥ 0 so a zero-point is worth having).

The result that matters is not its accuracy, it is its **agreement**:

| | agrees with FP32 | agrees with ONNX Runtime's INT8 |
|---|---|---|
| your quantizer, 8-bit | **99.8 %** | **99.5 %** |
| your quantizer, 4-bit | 98.6 % | 98.6 % |

99.5 % agreement with a production toolchain's independent implementation is the evidence that your folding and scaling are right. If you had a sign error or the wrong axis, this number would be 20 %, not 99.5 %.

**4-bit** = only 16 possible weight values (scale = max|w|/7). Accuracy drops 0.9862 → 0.9741. "Simulated" because it is computed in float arithmetic on values restricted to the 4-bit grid — no real hardware here executes 4-bit multiplies, so you measure the *accuracy* cost without the speed benefit.

### ⚠️ The most important result in your whole Part 4

Same student, same INT8 weights, three ways of running it. All on your laptop:

| | latency | size |
|---|---|---|
| FP32, ONNX Runtime | 18.6 µs | 14.9 KB |
| **INT8, ONNX Runtime** | **34.3 µs** ← *slower* | 8.6 KB |
| **INT8, TFLite** | **5.0 µs** | 8.8 KB |

Read that twice. Quantising for ONNX Runtime made it **1.8× slower**. The *identical* quantisation run by TFLite is **6.8× faster than ORT's INT8** and **3.7× faster than float**.

**Why the same model differs 6.8× between runtimes.** ONNX Runtime's PTQ writes a **QDQ graph**: the INT8 weights sit wrapped in explicit `QuantizeLinear` / `DequantizeLinear` nodes. ORT only collapses those into real integer kernels when it recognises the pattern; otherwise it genuinely converts back and forth at every layer boundary. Your model has only a few thousand multiplies, so that per-node bookkeeping costs more than the cheaper integer maths saves. TFLite's full-integer converter emits actual integer kernels with no conversion between layers, so the saving lands.

**The lesson, and it is the central one in edge AI:** "quantise to INT8" is not a speed optimisation. It is a **size** optimisation that *enables* a speed optimisation, and whether the speed shows up depends on the runtime's kernels. If you had measured only ONNX Runtime you would have concluded "INT8 hurts performance" — flatly wrong. If you had measured only TFLite you would have concluded "INT8 gives 3.7×" — true here, but you would not know it was the runtime doing the work.

Measuring two runtimes is what turns "we quantised it" into "we found out what quantisation actually buys, and what it depends on". That is the difference between a lab exercise and a result.

**Not yet measured:** all of this is x86. The Pi's ARM cores have much less cache and relatively better 8-bit throughput, so the gaps should widen in INT8's favour — but that is a *prediction*. `bench_pi.py` and `bench_tflite.py` exist to settle it, and until they run on the Pi it stays a prediction.

---

## 4. Distillation — and why yours didn't work

**Knowledge distillation** = the small model trains on the big model's *soft* outputs rather than just the hard label. Instead of "this is a jab", the teacher says "87 % jab, 9 % cross, 3 % lead_hook, 1 % other". That distribution carries extra information: *which* classes this example resembles. The student learns the teacher's sense of similarity, not just its answers.

Your `distill.py` uses temperature `T = 3.0` and `α = 0.7`:

```
loss = 0.7 * KL(student_soft || teacher_soft) * T²  +  0.3 * CrossEntropy(student, true_label)
```

Temperature divides the logits before softmax, which *flattens* the distribution and exposes the small probabilities — the informative part. Without it the teacher says "0.999 jab" and there is nothing left to learn from.

**Your result:**

| | accuracy |
|---|---|
| student trained directly on labels | **0.9914** |
| same student distilled from the teacher | 0.9845 |

**Distillation made it worse.** The honest explanation: the task is **saturated**. The teacher is at 0.9948 and the student can already reach 0.9914 alone, so there is no capacity gap for the teacher's extra information to fill. Meanwhile α = 0.7 means only 30 % of the loss is the true label, so the student is largely chasing the teacher's small errors instead of the ground truth.

Distillation pays when the student is *genuinely too small* to learn the task alone. Here it isn't. **This is a real result worth reporting, not a failure** — "we tested distillation and it did not help on this task, here is why" is a stronger finding than an unexamined improvement.

---

## 5. Why train/test is split by session — and the bug that broke it

### The split

Your test set is **s03**, held out completely. s01 and s02 are training.

Why not shuffle all 4,134 windows and take 20 %? Because **windows overlap**. The 3 phase offsets produce three near-identical views of the same punch, and consecutive guard windows share 6 of their 8 frames. Shuffle, and near-copies of a test window end up in training — the model has effectively seen the answer. The score would be ~100 % and would mean nothing.

Splitting by **session** guarantees that no frame contributing to a test window appears anywhere in training. This is called **grouped splitting**, and getting it wrong is the single most common way a machine-learning result turns out to be false.

### The bug

`s02_lead_hook.npz` had `session="s03"` stored *inside* the file while the filename said `s02`. The builder trusted the stored field, so a **60-second training recording was counted as test data**.

Nothing errored. The only symptom was a number that looked slightly odd in a table:

```
lead_hook     150 train    191 test      <- every other punch class was ~300 / ~50
```

Test larger than train, from a session a third the length. That's the tell.

**How we proved which was right** — not by preference, by evidence:
- The file was written at **04:22**, inside the s02 run (04:18–04:27). The s03 run was 04:27–04:33.
- It is **60.0 s / 1,486 frames**, like every s01/s02 file. Every real s03 file is **20.0 s / ~496 frames**.

Fixed by rewriting one metadata field, after backing up, with the motion data verified byte-identical. The builder now reads session and label from the **filename** and shouts if the stored fields disagree.

**The lesson generalises past this bug:** your test score is only as trustworthy as your split, and a broken split does not raise an error — it raises your score. Be suspicious of good numbers, and go look at the per-class counts rather than just the headline.

---

## 6. The punch detector, and how we chose it with evidence

You threw one punch roughly every 1.5 s and never labelled a single frame. So the builder has to **find** the punches: compute wrist speed, smooth it, and look for peaks.

The question is where to put the bar. The original rule was `0.4 × percentile(speed, 97)`, per recording. That is fragile, because the 97th percentile is set by the *fastest* moments — one unusually sharp motion lifts it, which lifts the bar, which then rejects normal punches.

Measured on your data, same punch type, three sessions:

| | bar | punches found |
|---|---|---|
| s01_lead_upper | 0.657 | 47 in 60 s |
| s02_lead_upper | 1.144 | 37 in 60 s |
| s03_lead_upper | **1.738** | **8 in 20 s** |

A 2.6× spread for the same punch is a property of the *rule*, not of your punching. That is where "lead_upper has only 19 test windows" came from.

The fix is to use the **median** instead of a high percentile. The median is barely moved by a few fast frames, so the bar tracks the session rather than its outliers. Seven candidate rules were tested, scored on **consistency across sessions** — because sessions are the train/test split, so a detector that behaves differently on s03 biases the score:

| rule | rate spread (max/min across sessions) |
|---|---|
| `0.4 × p97` (original) | up to **1.96** |
| **`1.5 × median`** (chosen) | **1.04 – 1.15** |

Result: **0.79–0.88 punches/s on all six punch types across all three sessions**, where before it ranged 0.40–1.45. Your per-class counts went from lopsided to balanced (281–319 train, 45–51 test).

**The method is the lesson:** faced with a tuning knob, don't pick a value because it sounds reasonable. Find a quantity you can check against reality — here, "I threw about 0.67 punches per second" — and measure which setting reproduces it most consistently.

---

## 7. What your numbers do and do not prove

**Do:** on your recordings, with a correctly detected punch, a 15 KB model distinguishes your seven actions with ~99 % accuracy, and quantising it to 8 bits costs about a third of a percent while halving the file.

**Do not:**

1. **Generalise to other people.** One subject, one camera position, one stance. Nothing here says it works on anybody else.
2. **Prove lighting robustness is yours.** MediaPipe turns pixels into joint coordinates, then `normalize_frame` centres on your shoulders and divides by shoulder width. Lighting is almost entirely gone before your CNN sees anything. 0.9948 across a lighting change mostly proves *MediaPipe* is robust — a harder test would be a different person or camera angle.
3. **Support fine-grained rankings.** With 45–51 test windows per punch class, one window ≈ 2 % of a class. The gaps between 0.9845, 0.9862 and 0.9879 are **2–4 windows**. That is noise, not a ranking.
4. **Predict live accuracy.** Offline, every window is cut with the speed peak at index 4, using smoothing that can see future frames. On the Pi it is a real-time rolling buffer. 0.9948 is accuracy *given a correctly detected and aligned punch* — an upper bound on end-to-end performance.

Writing the limits down is not hedging. An examiner who finds a caveat you missed discounts the whole result; one who sees you already found it trusts the rest.

---

## 8. Check yourself

**Q1.** You show someone only the ONNX Runtime numbers: FP32 18.6 µs, INT8 34.3 µs. They conclude "quantisation is pointless, ship FP32". What is wrong with that conclusion, and what single measurement refutes it?

<details><summary>Answer</summary>

The conclusion attributes to *quantisation* a cost that belongs to the *runtime*.

The refuting measurement is row 9 of the table: the same INT8 model in TFLite runs in **5.0 µs** — 6.8× faster than ORT's INT8 and 3.7× faster than ORT's FP32. The weights are identical. So INT8 is not slow; ORT's un-fused QDQ graph is slow on a model this small.

The deeper point is about experimental design: one runtime is one sample. "INT8 is slower" and "INT8 is 3.7× faster" are both true statements about the same quantised model, and which one you report depends entirely on what you bothered to measure. Also worth keeping in view: even at equal speed, 14.9 KB → 8.6 KB is a real win on a Pi where the classifier shares memory bandwidth with MediaPipe.
</details>

**Q2.** You shuffle all 4,134 windows and take a random 20 % as test instead of holding out s03. Accuracy jumps to 99.9 %. What have you actually measured?

<details><summary>Answer</summary>

Essentially training accuracy wearing a test label.

The 3 phase offsets create three near-identical views of each punch, and consecutive guard windows share 6 of their 8 frames. Random shuffling puts near-copies of test windows into training, so the model is being asked about data it has already seen. 99.9 % measures memorisation.

Holding out an entire session guarantees no frame behind a test window appears in training. That is why the split is by session — and why 99.48 % is the number worth reporting while 99.9 % would not be.
</details>

**Q3.** `lead_hook` showed 150 train / 191 test while every other punch class showed about 300 / 50. Why is "test bigger than train" the specific clue that something is wrong, and what was the consequence?

<details><summary>Answer</summary>

Because the split is by session and the test session is *shorter*: s03 is 20 s per class, s01 and s02 are 60 s each. So test should always be roughly a sixth of train (20 s vs 120 s), and every other class obeyed that. A class where test exceeds train cannot be explained by punching style — only by a window landing in the wrong split.

The cause was `s02_lead_hook.npz` storing `session="s03"` internally, so a 60-second training recording was counted as test. The consequence is the dangerous one: **training data leaking into the test set inflates the test score**, with no error message anywhere. The bug makes your results look better, which is precisely why nobody catches it unless they check the per-class counts.
</details>
