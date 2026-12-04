# Part 5 — the PPO opponent (CMPE 401)

All numbers measured 2026-12-02 on Karam's machine. Run ID `ppo_bots_01`, artefacts in `opponent\results\` and `opponent\models\`.

---

## 1. Training run

| | |
|---|---|
| Algorithm | PPO, `shadowbox_ppo.yaml` unmodified |
| Network | 24 → 128 → 128 → 16, `normalize: true` |
| Steps | **1,500,000** |
| Wall time | **39 minutes** |
| Throughput | **~700 environment steps/second** (4 parallel envs, `--no-graphics`, `--time-scale 20`) |
| Opponents | scripted bots 0–2 (`BotRandom`, `BotAdvance`, `BotRetreat`), sampled uniformly |
| Held out, never trained against | bots 3–4 (`BotTurtle`, `BotFlurry`) |

Reward progression (mean over each 10k-step window):

| step | mean reward |
|---|---|
| 140k | 0.245 |
| 220k | 0.891 |
| 270k | **1.103** |
| 590k | 1.011 |
| 870k | 1.175 |
| 1.50M | 0.759 – 1.04 (oscillating) |

It learned, then plateaued around 1.0 from roughly 270k onward. The remaining 1.2M steps bought essentially nothing — §3 explains why, and it is not a tuning problem.

---

## 2. Win-rate table — the required deliverable

60 rounds per bot per model. "Win" means the agent finished with more health than the opponent; a 100–100 finish is a draw and counts as not-a-win.

| model | size | random | **advance** | retreat | turtle ᴴ | **flurry** ᴴ |
|---|---|---|---|---|---|---|
| **PPO teacher** (24-128-128-16) | 93.1 KB | 0.00 | **1.00** | 0.00 | 0.00 | **1.00** |
| distilled student **FP32** (24-64-64-16) | 27.2 KB | 0.00 | **1.00** | 0.00 | 0.00 | **1.00** |
| distilled student **PTQ INT8** | **10.6 KB** | 0.00 | **1.00** | 0.00 | 0.00 | **1.00** |
| distilled student **QAT INT8** | 30.8 KB † | 0.00 | **1.00** | 0.00 | 0.00 | **1.00** |

ᴴ = held out of training entirely. † = fake-quant graph, not INT8-stored (same caveat as Part 4).

Mean health difference where it wins: **+89 to +91 out of 100** — these are not narrow wins, they are shutouts.

**Quantisation cost: zero.** Teacher → FP32 student → INT8 is behaviourally identical across all five opponents, and the INT8 student is **8.8× smaller than the teacher**. For the report, that is the clean result: the 24-64-64-16 INT8 MLP is a free replacement for the 24-128-128-16 PPO policy.

### The distillation metric that misled, and the one that didn't

`distill_policy.py` reports **action agreement with the teacher: 27.5 %**, which looks like a failure. It is not, and the reason matters.

The exported teacher's `discrete_actions` output is a **sampled** action from the policy distribution, not an argmax. The policy is high-entropy — its action histogram over 801 decisions was LeadHook 17.1 %, Block 12.0 %, Back 11.7 %, StepRight 9.0 %, RearHook 8.4 %, … — so cloning its *samples* can at best predict the modal action, around 17–27 %. **27.5 % is essentially the ceiling**, not a shortfall.

And the behavioural evidence confirms it: the student reproduces the teacher's win rate and health difference **exactly** on all five bots. Action agreement was the wrong metric; outcome in the environment was the right one. If this had been judged on agreement alone the conclusion would have been "distillation failed" — the opposite of the truth.

---

## 3. The real finding: the policy learned to be a pure counter-puncher

Look at the pattern in the table. The agent beats `advance` and `flurry` 1.00 and draws 0.00 against `random`, `retreat` and `turtle`. That is not noise — it is a clean split, and it has one cause.

**The two bots it beats are the two that walk into range. The three it draws against never close the distance.**

### The evidence

Instrumenting a round against a non-advancing bot:

```
step   myHP  oppHP   dist(m)  myMove     oppMove   landedDiff
   0    100    100     2.40    Idle       Idle         0.000
  10    100    100     2.40    LeadHook   Cross        0.000
  40    100    100     2.56    LeadHook   BodyCross    0.000
  80    100    100     2.82    LeadHook   RearHook     0.000
 110    100    100     2.95    LeadHook   Block        0.000
```

- The fighters start **2.40 m** apart (`Match.StartA` z = −1.2, `StartB` z = +1.2).
- `Fighter.Resolve()` lands a punch only when `toOpp.magnitude <= analyticReach`, which is **1.45 m**.
- The agent throws `LeadHook` almost every decision and **never selects `Forward`**, so the gap never closes — it drifts *outward* to 2.95 m.
- `landedDiff` stays exactly 0. Nobody can hit anybody. The round times out 100–100.

### Why this is rational, and why training rewarded it

Against `BotAdvance`, the bot closes the distance itself, walks into the hook, and gets dismantled — hence +89 health. The agent discovered it does not need to advance; it can stand at range and let the opponent impale itself.

The reward confirms this is exactly what PPO was told to do. Training sampled bots 0–2 uniformly, of which only `advance` closes:

```
⅓ × (win vs advance:  +1 outcome + 0.02 × 89 damage ) ≈ ⅓ × 2.78 = +0.93
⅔ × (draw:            0 outcome − 0.0002 × 200 steps) ≈ ⅔ × −0.04 = −0.03
                                                       expected ≈ +0.90
```

The observed plateau was **0.9–1.1**. The measured behaviour and the measured reward agree to two decimal places — this is a correctly solved optimisation of a reward that did not ask for aggression.

### Why more training would not have fixed it

The time penalty is **−0.0002 per decision**, so a full 20-second stalemate costs **−0.04**. One landed jab is worth **+0.08**. Closing the distance means walking through the opponent's punches for an uncertain payoff, while stalling is almost free. The policy sits in a local optimum that the reward actively protects.

**This is a reward-design result, not a training failure** — and it is a better finding for the report than a policy that happened to work. The fix would be one of:

1. Raise the per-step time cost so stalemates genuinely hurt (e.g. −0.002, making a stalemate −0.4 — worse than losing a couple of exchanges).
2. Add distance shaping: a small reward for being inside `analyticReach`.
3. Train against a bot distribution where most opponents hold distance, so counter-punching stops paying.

**None of these have been applied.** `ShadowAgent.cs`'s reward and `shadowbox_ppo.yaml` are pinned by project rule — changing either invalidates the policy, the distilled MLP, the INT8 files, the OOD calibration and every Pi benchmark. This is written up for Karam to decide on, not acted on.

### Generalisation, stated precisely

`BotFlurry` was **never trained against** and the agent beats it 1.00. That is real generalisation — but to be honest about what generalised: the agent did not learn to handle an unseen *style*, it learned one behaviour that works on any opponent that closes distance, and `flurry` closes distance. `BotTurtle` was also held out, also unseen, and draws — because it holds position. The axis of generalisation here is "does the opponent come to me", not "fighting style".

---

## 4. OOD monitor — tuned on the held-out bots

`ood.py`, Mahalanobis distance on the 24-dim observation with an EMA (α = 0.1), fitted on 80 % of the training-bot states and thresholded at a 5 % false-alarm rate on the remaining 20 %.

| | |
|---|---|
| Threshold | **4.03** |
| False-alarm rate on training-like states | **0.050** (the 5 % target, hit exactly) |
| Fires on held-out bot states | **0.994** |
| **AUROC** | **0.998** |

Plot: `opponent\results\ood_hist.png`. Artefact: `opponent\models\ood.json`.

Near-perfect separation at the target false-alarm rate. The monitor reliably detects that `BotTurtle` and `BotFlurry` produce states unlike anything the policy trained on, and hands over to the scripted guard in `fallback.py`.

**One honest caveat on interpretation.** An AUROC of 0.998 on *two specific* held-out bots says the monitor separates *these* distributions well. It does not establish that it will fire on a human, which is the case that actually matters at the demo — humans are a third distribution, measured by neither set. The paired test (`PiLink` with `--fallback auto` against a live human) has not been run.

---

## 5. Pi deployment numbers

Measured on the Raspberry Pi 4 (see `docs\PI_RESULTS.md` for the device detail).

| artefact | latency | size | est. energy/decision ‡ |
|---|---|---|---|
| `policy_fp32.onnx` | **47.10 µs** | 27.2 KB | 170.7 µJ |
| `policy_ptq_int8.onnx` | 60.45 µs | **10.6 KB** | 219.1 µJ |
| `policy_qat_int8.onnx` | 60.70 µs | 30.8 KB | 220.0 µJ |
| OOD monitor | **41.56 µs** | — | — |

### INT8 is slower than FP32 here too — the third independent confirmation

ORT INT8 is **1.28× slower** than ORT FP32 on the Pi (60.45 vs 47.10 µs).

This is now the **third** independent measurement of the same effect, and the model class has changed:

| | model | platform | ORT INT8 vs ORT FP32 |
|---|---|---|---|
| Part 4 classifier | 1D-CNN | laptop x86 | 1.8× slower |
| Part 4 classifier | 1D-CNN | **Pi ARM** | 1.30× slower |
| **Part 5 policy** | **MLP** | **Pi ARM** | **1.28× slower** |

A CNN and an MLP, on two architectures, all showing the same penalty. That rules out both "it's an x86 quirk" and "it's a convolution quirk" and leaves the explanation that survived: ONNX Runtime's QDQ graph does not fuse into integer kernels on models this small, so the quantise/dequantise bookkeeping costs more than the integer arithmetic saves. Part 4 showed TFLite's full-integer converter does not have this problem (5.0 µs vs 34.3 µs on the same weights).

**Recommendation:** if policy latency ever mattered, convert it through TFLite as well. It does not currently matter — see below.

### The decision budget, in context

```
policy       47 µs
OOD monitor  42 µs
            ------
total        89 µs  =  0.089 ms   against a 100 ms budget at 10 Hz  =  0.09 %
```

The safety monitor costs nearly as much as the policy it guards, which is worth knowing — but both are irrelevant beside the **147 ms** MediaPipe pose stage. Nothing in Part 5 is anywhere near the critical path.

‡ **The energy figures are not trustworthy and must not be quoted as measurements.** They come from `bench_policy_pi.py`'s formula `(P_idle + (P_full − P_idle) × 0.25 × util) × latency` using **P_idle = 2.7 W and P_full = 6.4 W taken from the script's own docstring**, whose source I have not verified. The 0.25 factor (one busy core of four) is itself an approximation. To report energy honestly, either measure with a USB power meter or cite a published Pi 4 figure explicitly.

---

## 6. Self-play / ELO

Stage 2 is **set up and running**: a second `ShadowAgent` on `Fighter_B1`, same behavior name `ShadowBoxer`, **Team Id 1** (Fighter_A is Team Id 0), both with `randomiseBots = false` so the opponent is the other agent rather than a scripted bot. Built to `build\selfplay\SHADOWBOX_selfplay.exe` and trained with `shadowbox_selfplay.yaml` (3M steps, `initial_elo: 1200`).

### Self-play is degenerate, and the first two summaries already prove it

| step | mean reward | **std of reward** | ELO |
|---|---|---|---|
| 10,000 | **−0.040** | **0.000** | 1187.8 |
| 20,000 | **−0.040** | **0.000** | 1176.7 |

Read the middle column. **Std of reward is exactly 0.000** — every single episode produced an identical outcome. And that outcome, −0.040, is precisely the stalemate value:

```
200 decisions × −0.0002 time cost = −0.04      (0 damage, 0 outcome, a 100-100 draw)
```

Self-play pits the counter-puncher against a copy of itself. **Neither copy ever advances**, so the two stand 2.4 m apart throwing hooks into empty air for the full twenty seconds, every round, forever. ELO drifts slightly (1187.8 → 1176.7) purely because draws against frozen snapshots nudge the rating around; it is noise, not learning.

**Why more steps will not rescue it.** PPO learns from *differences* in return between trajectories. When every episode returns exactly −0.04, the advantage estimate is ≈0 for every action, so there is no gradient pointing anywhere — least of all toward the risky, initially-unrewarded act of walking into punching range. Self-play has removed the one thing that was teaching the policy anything in stage 1: `BotAdvance`, an opponent that closed the distance and could therefore be hit.

This is the **same root cause as §3**, now in its starkest form. Stage 1 hid the problem because one of three bots happened to walk into the agent's hook. Self-play removes that crutch and the policy has nothing left.

**For the report this is a stronger result than a tidy ELO curve.** "Self-play ELO rose from 1200 to 1350" would say little. "Self-play collapsed to a zero-variance stalemate, which is exactly what the reward function's −0.0002 time cost predicts, and here is the arithmetic" demonstrates that the reward, not the algorithm, is the thing that needed designing.

**Fixing it** means fixing the reward (§3) and re-running both stages. Not done — the reward is pinned.

### A practical note: the run was killed once for memory

The first self-play attempt at `--num-envs=4` was killed by the OS for low memory (four 173 MB Unity players plus the Editor plus the trainer). Re-launched at `--num-envs=2`, which fits in the ~3.3 GB free and runs at ~350 env steps/second. If you re-run this, use 2 envs while the Editor is open, or close the Editor and use 4.

⚠️ **Note for reproducing stage 1:** configuring self-play set `Fighter_A.randomiseBots = false` in `Training.unity`. To re-run the bots-vs-agent stage, set it back to `true` and remove the agent from `Fighter_B1`. Stage 1's artefacts are already saved under `results\ppo_bots_01\`, so nothing is lost.

---

## 7. Honest summary of what Part 5 does and does not show

**Does show:**
- PPO trains stably to a plateau in 39 minutes on 1.5M steps.
- A 24-64-64-16 MLP distilled from the 24-128-128-16 policy is **behaviourally identical** on all five opponents, and INT8 quantisation costs nothing — an 8.8× size reduction for free.
- An OOD monitor separates held-out opponents at **AUROC 0.998** with a 5 % false-alarm rate.
- INT8-vs-FP32 runtime behaviour reproduces across model classes and architectures.

**Does not show:**
- **A good boxer.** The policy is a stalemate-exploiting counter-puncher that cannot beat an opponent who refuses to close. Against a human who keeps distance it would do nothing.
- Robustness to anything other than the five scripted bots. Humans are a distribution nobody has measured.
- That action-agreement distillation works — it scored 27.5 % and only the behavioural check rescued the conclusion.
- Any verified energy number.
