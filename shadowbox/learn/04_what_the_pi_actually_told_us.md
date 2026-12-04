# 04 — What the Pi actually told us

~12 minute read. Covers Phase F: deploying to the Raspberry Pi and measuring it. This is the note with the biggest gap between what we expected and what was true.

---

## 1. What we did

1. Got passwordless SSH working, deployed the models, and verified `features.py` was byte-identical on both machines.
2. Measured the classifier on ARM in two runtimes.
3. Measured pose time and classifier time **separately** — the required ENGR 418 deliverable.
4. Discovered that one of my own earlier claims was wrong, and in the dangerous direction.

---

## 2. The headline numbers

| runtime | precision | **Pi** | laptop | Pi / laptop |
|---|---|---|---|---|
| **TFLite** | **INT8** | **15.7 µs** | 5.0 µs | 3.1× |
| ONNX Runtime | FP32 | 70.7 µs | 21.1 µs | 3.4× |
| ONNX Runtime | INT8 | 91.6 µs | 34.3 µs | 2.6× |

| stage | per frame | share |
|---|---|---|
| **MediaPipe pose** | **146.97 ms** | **99.7 %** |
| Punch classifier (in situ) | 0.411 ms | 0.3 % |
| **Pi throughput** | **6.60 FPS** | |

---

## 3. The prediction I got wrong, and why it matters

On the laptop, ONNX Runtime's INT8 model was **1.8× slower** than its own FP32. I explained it like this:

> "Your laptop is x86 with wide float SIMD and a large cache. It is *good* at float. The Pi's ARM cores are comparatively better at 8-bit integer work and have far less cache, which is where INT8's smaller memory footprint starts to pay."

That was a reasonable-sounding story. It made a **falsifiable prediction**: on ARM, INT8 should overtake FP32.

**It didn't.** On the Pi, ORT INT8 is 91.6 µs and ORT FP32 is 70.7 µs — INT8 is still **1.30× slower**. The effect shrank but never reversed.

So the architecture explanation was **wrong**. The real cause is the **QDQ graph**: ONNX Runtime's post-training quantisation wraps INT8 weights in explicit Quantize/Dequantize nodes, and when it cannot fuse those into true integer kernels it really does convert back and forth at every layer boundary. On a model with a few thousand multiplies, that bookkeeping costs more than the integer arithmetic saves — on *both* CPUs. TFLite's full-integer converter emits real integer kernels, which is why it is fastest on both.

**The transferable lesson.** My story was plausible, internally consistent, and produced the right *direction* on the data I had. It was still wrong. The only reason I know that is that it made a prediction and I tested it on hardware instead of writing it up.

When you explain a performance result, ask: *what would I expect to see if this explanation is right?* Then go and look. A plausible explanation you never tested is a guess wearing a lab coat.

---

## 4. The worse mistake: an "upper bound" that was a lower bound

Before the webcam was plugged into the Pi, I wanted *some* pose number. So I fed MediaPipe synthetic frames and got **80.2 ms**. I reported it as an **upper bound**, reasoning:

> "With no person in frame, MediaPipe never acquires a track, so it runs its full person detector on every frame — the slowest path it has."

The real figure, with a person in frame, is **146.97 ms**. My "upper bound" was **1.83× too low**.

### Why the reasoning was inverted

MediaPipe Pose is two models in sequence:

```
frame → person detector → (if a person is found) → pose-landmark model → 33 landmarks
                        → (if not)               → stop
```

The **landmark model is the expensive one**. So:

- **No person in frame:** detector runs, finds nothing, stops. The landmark model never executes. → **cheap**
- **Person in frame:** detector or tracker runs, *then* the landmark model runs. → **expensive**

"No person" is the **fastest** path, not the slowest. I had the pipeline backwards, so I labelled a lower bound as an upper bound.

### Why this is worse than being wrong about the runtime

The error pointed **optimistically**. Had nobody checked, the demo would have been planned around 12.5 FPS on a device that delivers 6.6. Plans built on an optimistic bound fail at the worst possible moment — in front of an audience.

**A bound is only as good as the argument behind it.** "Upper bound" is a claim about the *worst case*, and you only earn it by showing nothing can be slower. I showed nothing of the kind; I assumed which branch of a pipeline was expensive and never checked. Saying "I could not measure this" would have been more useful than a confidently mislabelled number.

---

## 5. The finding that reframes all of Part 4

```
pose          146.97 ms   ████████████████████████████████████████  99.7 %
classifier      0.411 ms   ▏                                          0.3 %
```

**The pose model is ~357× more expensive than the classifier you built.**

Follow it through. The best thing quantisation did was take the classifier from 91.6 µs to 15.7 µs — a real 5.8× speed-up. Its effect on the system:

```
before:  146.97 + 0.0916 = 147.06 ms  ->  6.8011 FPS
after:   146.97 + 0.0157 = 146.99 ms  ->  6.8035 FPS
```

**A 5.8× faster classifier bought 0.04 % more throughput.**

### Does that mean Part 4 was pointless?

No — and understanding why is the actual lesson.

1. **It is the measurement that is valuable**, not the speed-up. "We quantised the classifier and it got 5.8× faster" is a lab exercise. "We quantised the classifier, measured it in place, and found it was 0.3 % of the budget — the pose model dominates by 357×" is an engineering result. The second one tells you where to spend the next week.
2. **Size still matters.** 14.9 KB → 8.6 KB on a device sharing four cores and memory bandwidth with MediaPipe is a real saving even at equal compute.
3. **This is exactly what the course is about.** Edge AI is the discipline of finding out which part of your system is actually the constraint. The intuition that the network you wrote is the expensive part was wrong by more than two orders of magnitude, and only separate measurement revealed it.

**If you wanted SHADOWBOX to run faster, you would not touch the classifier at all.** You would attack the pose stage: a lighter landmark model, a smaller input resolution, or running pose every other frame and interpolating. That is where the 147 ms lives.

---

## 6. The mismatch this uncovered

Three parts of the project were deliberately aligned at 10 decisions per second:

| | rate |
|---|---|
| `build_dataset.py --target-fps` | 10.0 |
| `DecisionPeriod 5` × `fixedDeltaTime 0.02` | 10/s |
| `PiLink.sendInterval = 0.1` | 10/s |
| **the Pi's actual pose pipeline** | **6.60/s** |

`pi_main.py` keeps the **last 8 landmark frames**. At 6.60 FPS those 8 frames span **1.21 seconds**, but the classifier was trained on windows spanning **0.80 seconds**. That is a **51 % time stretch between training and deployment** — punches will appear slower to the model at inference than anything it saw in training.

This is the *same class of bug* as the earlier 24.8-vs-30 FPS stride problem, at the opposite end of the pipeline. The first one was caught by reading a number in the recording output. This one was only caught by measuring the real device.

The fix is cheap — rebuild the dataset with `--target-fps 6.6` and retrain, about four minutes, and the timestamp-resampling change was built precisely to make this free. The window shapes stay 8 × 36 × 7, so no hard rule is touched. It is flagged for Karam rather than done unilaterally, because it changes which model ships.

**Why it would be easy to miss entirely:** nothing errors. The Pi would classify punches, Unity would receive moves, the demo would look like it worked, and accuracy would simply be worse than the 0.9914 the test set promised — with no indication why.

---

## 7. One number, measured two ways, both correct

The classifier reads **0.411 ms** in the live pipeline but **0.0916 ms** in the isolated benchmark. Same model, same device, 4.5× apart.

Neither is wrong. They answer different questions:

| | 0.0916 ms (tight loop) | 0.411 ms (in situ) |
|---|---|---|
| How it was measured | 3,000 back-to-back calls, quiet machine | once per frame, sharing 4 cores with MediaPipe at 57.5 % CPU |
| Cache state | hot | cold between calls |
| Answers | "which runtime is faster?" | "what does this cost in the real system?" |

Use the tight loop to **compare** runtimes. Use the in-situ number to **budget** the system. Reporting only one, without saying which, is how performance claims become misleading without anyone lying.

---

## 8. Check yourself

**Q1.** You measure MediaPipe on an empty room and get 80 ms. Can you call that an upper bound on pose time? Why or why not?

<details><summary>Answer</summary>

No, and it is in fact close to a *lower* bound.

MediaPipe Pose runs a person detector and then, only if a person is found, a pose-landmark model. The landmark model is the expensive stage. An empty room means the detector finds nothing and the landmark model never runs — the cheapest path.

The real figure with a person present was 146.97 ms, 1.83× higher. To claim an *upper* bound you would need to show no input can be slower, which requires knowing which branch is expensive and exercising it — the opposite of what an empty room does.
</details>

**Q2.** Your classifier takes 0.4 ms and your pose model takes 147 ms. Your supervisor asks you to make the system twice as fast. What do you do, and what do you refuse to do?

<details><summary>Answer</summary>

Attack the pose stage — it is 99.7 % of the budget. Options: a lighter landmark model (`model_complexity=0`), a smaller input resolution, or running pose every other frame and interpolating landmarks between.

Refuse to optimise the classifier. Even making it *infinitely* fast — zero milliseconds — takes the frame from 147.4 ms to 147.0 ms, about 0.3 %. You cannot reach 2× from a component that is 0.3 % of the total. That is Amdahl's law, and it is the first thing to check before accepting any optimisation task.

Worth flagging the trade too: `model_complexity=0` would be faster, but the training data was captured at complexity 1, so the landmark distributions would shift and accuracy would drop in a way that looks like a hardware fault.
</details>

**Q3.** The Pi runs at 6.6 FPS; the classifier was trained on 0.80-second windows. Why is that a problem, why does nothing error, and what is the cheapest fix?

<details><summary>Answer</summary>

`pi_main.py` buffers the last 8 landmark frames. At 6.6 FPS those 8 frames cover 8/6.6 = 1.21 s, but training windows covered 8/10 = 0.80 s. The model therefore sees punches stretched over 51 % more time than anything it was trained on — a jab at inference looks slower than any jab in the dataset.

Nothing errors because the *shape* is still 8 × 36. Shape is what code checks; **time span is what the model learned**, and no assertion anywhere covers it. The demo would appear to work while quietly classifying worse than the test set promised.

Cheapest fix: `python build_dataset.py --target-fps 6.6` and retrain — about four minutes, because `record.py` saved real timestamps and resampling to any target rate is free. The alternative, speeding the Pi up to 10 FPS with a lighter pose model, breaks the match between training data and inference in a different way.
</details>
