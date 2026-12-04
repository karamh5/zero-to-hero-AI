# 05 — What the opponent actually learned

~12 minute read. Covers Part 5: PPO training, distillation, quantisation, and the OOD monitor. The centrepiece is a policy that got a good reward by doing something you would not call boxing.

---

## 1. The result in one table

60 rounds per opponent. "Win" = finished with more health. 100–100 is a draw, counted as not-a-win.

| opponent | does it walk at you? | win rate |
|---|---|---|
| random | no | 0.00 |
| **advance** | **yes** | **1.00** |
| retreat | no | 0.00 |
| turtle *(held out)* | no | 0.00 |
| **flurry** *(held out)* | **yes** | **1.00** |

That is not a noisy result. It is a clean split along one axis, and the axis is not fighting style — it is **"does the opponent close the distance".**

---

## 2. Reinforcement learning gives you exactly what you ask for

Here is what the agent learned to do, measured mid-round against a bot that holds position:

```
step   myHP  oppHP   distance   my move      punches landed
   0    100    100     2.40 m   Idle              0
  40    100    100     2.56 m   LeadHook          0
  80    100    100     2.82 m   LeadHook          0
 110    100    100     2.95 m   LeadHook          0
```

Three facts explain everything:

1. The fighters **start 2.40 m apart**.
2. `Fighter.Resolve()` only lands a punch within **`analyticReach` = 1.45 m**.
3. The agent throws `LeadHook` nearly every decision and **never chooses `Forward`**.

So it is punching thin air, 2.4 m from a target it cannot reach, for twenty seconds. The gap even *grows* to 2.95 m. The round times out 100–100.

### Why this earned a reward of ~1.0

It is not broken. It is optimal for the reward it was given.

Against `BotAdvance`, the bot walks into the hook and gets destroyed — **+89 health difference**. The agent never needs to advance; it waits and counter-punches. Training sampled three bots uniformly, and only one of them closes:

```
⅓  beat advance:  +1 (outcome) + 0.02 × 89 (damage)   ≈  +2.78   →  +0.93
⅔  stalemate:      0 (draw)    − 0.0002 × 200 (time)  ≈  −0.04   →  −0.03
                                             expected  ≈  +0.90
```

The observed training plateau was **0.9–1.1**. The behaviour and the reward agree to two decimal places. **PPO solved the problem correctly; the problem just wasn't the one we meant to pose.**

### Why training longer would not help

Look at the incentives the agent faces:

| choice | payoff |
|---|---|
| stall for a whole 20-second round | **−0.04** |
| land one jab | **+0.08** |
| walk into range to try | take damage on the way, uncertain return |

The time penalty is so small that a complete stalemate costs less than half a single jab. Stalling is nearly free, and advancing is risky. The policy is in a local optimum that **the reward function actively defends**. We ran 1.5M steps; it plateaued at 270k and the remaining 1.2M changed nothing.

### This is the most valuable thing in Part 5

"We trained an RL agent and it won" is a lab exercise. "We trained an RL agent, it scored well, and on inspection it had found a degenerate strategy that the reward accidentally rewarded — here is the arithmetic showing why, and here are three fixes" is engineering.

**Reward design is the hard part of RL, not the algorithm.** PPO did its job perfectly. The specification was the bug.

The three candidate fixes, none applied (the reward is pinned by project rule — changing it invalidates the policy, the distilled MLP, the INT8 files, the OOD calibration and every Pi benchmark):

1. Raise the time cost to ~−0.002, so a stalemate costs −0.4 and hurts more than a couple of exchanges.
2. Add distance shaping — a small reward for being inside `analyticReach`.
3. Train mostly against opponents that hold distance, so counter-punching stops paying.

---

## 3. "Generalisation" — be precise about what generalised

`BotFlurry` was **never trained against**, and the agent beats it 1.00. That is genuine generalisation to an unseen opponent.

But be careful what you claim. `BotTurtle` was *also* held out, *also* unseen, and the agent draws against it. So the agent did not learn to handle unfamiliar **styles**. It learned **one behaviour** that works on anything that closes distance — and `flurry` closes, `turtle` doesn't.

The honest sentence for the report is: *"the policy generalises across opponents that approach, and fails across opponents that hold distance"* — not *"the policy generalises to unseen opponents"*. The second is technically true and actively misleading.

---

## 4. Distillation: the metric that lied

**Knowledge distillation here** = train a small MLP (24→64→64→16) to copy the big PPO policy (24→128→128→16), so something tiny and quantisable can run on the Pi.

`distill_policy.py` reported **27.5 % action agreement** with the teacher. That looks like failure — barely better than guessing among a few plausible moves.

It is not a failure, and the reason is worth understanding.

The exported teacher outputs a **sampled** action, not the best one. Its action distribution over 801 decisions:

```
LeadHook  17.1%   Block 12.0%   Back 11.7%   StepRight 9.0%
RearHook   8.4%   StepLeft 7.4%  BodyCross 5.1%  RearUpper 5.0%  ...
```

Show the same observation twice and the teacher may answer differently. A student that always predicts the single most likely action can therefore be right **at most ~17–27 %** of the time. **27.5 % is essentially the ceiling.**

The metric that mattered was behaviour in the game:

| | random | advance | retreat | turtle | flurry |
|---|---|---|---|---|---|
| teacher (93 KB) | 0.00 | 1.00 | 0.00 | 0.00 | 1.00 |
| student FP32 (27 KB) | 0.00 | 1.00 | 0.00 | 0.00 | 1.00 |
| **student INT8 (10.6 KB)** | 0.00 | **1.00** | 0.00 | 0.00 | **1.00** |

**Identical on every opponent, at 8.8× smaller.** Quantisation cost exactly nothing.

**The lesson:** judged on agreement, distillation "failed" at 27.5 %. Judged on what you actually care about — does the small model play the same game — it succeeded perfectly. Always ask whether your metric measures the thing you want, or something correlated with it that is easier to compute.

---

## 5. The out-of-distribution monitor

**The problem it solves.** The policy trained against three scripted bots. A human moves nothing like them. A neural network has no idea when it is out of its depth — it outputs confident actions for inputs utterly unlike its training data. The OOD monitor watches the 24-number observation and raises a hand when the game stops resembling anything from training, so control hands over to a scripted guard (`fallback.py`).

**How it works.** It fits a Gaussian over training observations — mean `mu` and covariance — then scores each new state by **Mahalanobis distance**: how many standard deviations from the training mean, *accounting for how the dimensions correlate*. Euclidean distance would treat all 24 numbers as equally variable; Mahalanobis knows health barely moves while position moves constantly, and weights them accordingly. The score is smoothed with an EMA (α = 0.1) so one odd frame does not trip it.

**The results**, threshold tuned for a 5 % false-alarm rate on held-out training-bot states:

| | |
|---|---|
| Threshold | 4.03 |
| False alarms on training-like states | **0.050** (target hit exactly) |
| Fires on held-out bot states | **0.994** |
| **AUROC** | **0.998** |

AUROC 0.998 means: pick a random training state and a random held-out state, and the monitor scores the held-out one higher 99.8 % of the time. Near-perfect separation.

**The caveat that matters more than the number.** This was tuned on *two specific held-out bots*. It proves the monitor separates `BotTurtle` and `BotFlurry` from the training bots. It does **not** prove it will fire on a human — a human is a third distribution, measured by neither set. The test that counts (a live human through `PiLink` with `--fallback auto`) has not been run. A 0.998 that is quoted without that sentence is a misleading number.

---

## 6. Three times the same quantisation surprise

| model | platform | ORT INT8 vs ORT FP32 |
|---|---|---|
| punch classifier (1D-CNN) | laptop x86 | 1.8× **slower** |
| punch classifier (1D-CNN) | Pi ARM | 1.30× **slower** |
| **opponent policy (MLP)** | **Pi ARM** | **1.28× slower** |

On the laptop I explained the first row as an x86 quirk and predicted ARM would reverse it. ARM didn't. Then the policy — a completely different architecture, an MLP rather than a convolution — showed the same 1.28×.

Two hypotheses died: "it's an x86 thing" and "it's a convolution thing". What survived is the QDQ explanation: ONNX Runtime wraps INT8 weights in Quantize/Dequantize nodes and, on models this small, fails to fuse them into real integer kernels — so it genuinely converts back and forth at every layer. TFLite's full-integer converter doesn't, which is why the same weights run at 5.0 µs in TFLite versus 34.3 µs in ORT.

**Three measurements across two architectures and two model families is what turns a guess into a finding.** One measurement would have produced a confident, wrong story — I know, because I wrote one.

---

## 7. Check yourself

**Q1.** Your agent scores a mean reward of 1.0 and beats one of three training opponents 100 % of the time while drawing the other two. Is that a good policy?

<details><summary>Answer</summary>

You cannot tell from the reward — you have to look at the behaviour, which is the whole point.

Here it was not good. The agent found that standing at 2.4 m spamming a hook beats anything that walks into range and loses nothing against anything that doesn't, because a full stalemate costs only −0.04 while a single landed jab is worth +0.08. The reward was maximised; the intent wasn't.

The diagnostic habit: when a policy's score looks fine, print the distance, the action histogram and the final healths. "Mean reward went up" tells you the optimiser worked. It tells you nothing about whether you specified the right objective.
</details>

**Q2.** Your distilled student agrees with the teacher only 27.5 % of the time. Should you throw it away?

<details><summary>Answer</summary>

No — check what the teacher actually outputs first.

The teacher is stochastic: it *samples* an action, and its most likely action occurs only ~17 % of the time. A deterministic student can therefore never exceed roughly that agreement, so 27.5 % is near the ceiling, not a failure.

The test that matters is behavioural: does the student produce the same outcomes? It did — identical win rate and health difference on all five opponents, at 8.8× smaller. If you want a metric that behaves sensibly here, either distil from the teacher's `deterministic_discrete_actions` output, or compare full action *distributions* (KL divergence) rather than top-1 matches.
</details>

**Q3.** Your OOD monitor scores AUROC 0.998 separating held-out bots from training bots. What may you claim at the demo, and what may you not?

<details><summary>Answer</summary>

You may claim: the monitor reliably detects observation states produced by the two scripted opponents it was never trained on, at a 5 % false-alarm rate, with near-perfect separation.

You may **not** claim it will detect a human. The monitor was fitted on training-bot states and validated on held-out-bot states. A human is a third distribution appearing in neither, and humans may well produce states that look *more* like the training bots than the held-out ones do — in which case the monitor stays quiet exactly when you want it to fire.

To claim human detection you need the measurement: run `PiLink` with `--fallback auto` against a live person, log the score, and report how often it fires. Until then the honest framing is "validated on held-out bots; human validation outstanding".
</details>
