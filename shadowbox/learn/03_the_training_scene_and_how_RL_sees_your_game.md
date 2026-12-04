# 03 — The Training scene, and how reinforcement learning sees your game

~12 minute read. Covers Phase D setup: the scene split and the ML-Agents wiring. The PPO *results* get their own note once training has run.

---

## 1. What we did

1. Split one scene into three: `Show` (the demo), `Training` (lean and deterministic), `SampleScene` (your original, untouched).
2. Configured `Training` to the exact spec: no show, fixed step, analytic hits, nothing decorative.
3. Put `ShadowAgent`, `BehaviorParameters` and `DecisionRequester` on `Fighter_A` and set every field.
4. Play-tested it, found a freeze bug that would have cost hours, and built a standalone training executable to dodge it.

---

## 2. Why two scenes instead of a checkbox

Your game already had a `showMode` toggle, so why not flip it?

Because **a toggle is a thing a human has to remember, and a scene is a thing that remembers itself.**

Consider the failure mode. You train for three hours against a Training configuration. Weeks later you do some graphics work, flip `showMode` back on to look at it, and forget to flip something back. Next training run happens in a slightly different world — maybe the crowd is on and the frame rate dropped, maybe `autoReset` is back on and now both `Match` *and* the agent are resetting the round. The policy trains on garbage. Nothing errors. You find out from a reward curve that looks weird and you have no idea which of fifteen toggles did it.

With two scene files, "the training world" is a saved artefact. It can be diffed, reverted, and reasoned about. There is no state to remember.

This matters most because of **Phase E**. All the graphics work — post-processing, lights, crowd, VFX — happens in `Show` and **only** `Show`. The Training scene cannot get accidentally heavier, so training numbers stay comparable across the whole project. That is why the project rule is "graphics changes live behind a switch that is fully off in training", and a separate scene is the strongest possible version of that switch.

### What's in each

| | `Show.unity` | `Training.unity` |
|---|---|---|
| Rounds, entrances, ring girl, countdown, sound | yes | **no** |
| `Show` + `ArenaBuilder` objects | active | **inactive** |
| Who resets the round | `Match` (`autoReset=true`) | **the agent** (`autoReset=false`) |
| Timing | per-frame | **`fixedStep`, 50 steps/second** |
| Hit detection | glove distance, aim assist on | **analytic, reach 1.3, no aim help** |
| ML-Agents components | none | on `Fighter_A` |

`SampleScene.unity` is your original, kept in build settings but disabled — a fallback if we ever need to see exactly what you had.

---

## 3. Reinforcement learning, in the terms of your own game

Supervised learning (Part 4) needed **labelled examples**: "these 288 numbers are a jab". Reinforcement learning has no labels. Nobody knows the right move in a given boxing position. Instead the agent **tries things and is scored**.

Four pieces, and your game already has all of them:

### Observation — what the agent can see (24 numbers)

`Fighter.Observe(float[] o)` fills 24 floats, each roughly 0–1: health, stamina, distance to the opponent, who is mid-punch, how far through a move each fighter is, and so on. This is the agent's *entire* world. It has no pixels, no memory of earlier rounds, nothing not in those 24 numbers.

**That size is frozen at 24** because it is literally the width of the policy network's input layer. A network built for 24 inputs cannot be handed 25 — and worse, if the *meaning* of slot 7 changes, the network keeps running at full confidence while being systematically wrong.

### Action — what it can do (16 choices)

The `Move` enum: `Idle, Forward, Back, StepLeft, StepRight, Jab, Cross, LeadHook, RearHook, LeadUpper, RearUpper, BodyJab, BodyCross, Block, SlipLeft, SlipRight`. One choice per decision. **16 is the width of the output layer**, so it is frozen for the same reason.

### Reward — how it is scored

From `ShadowAgent.cs`:

```csharp
AddReward(0.02f * dealt - 0.02f * taken);   // damage dealt minus damage taken
AddReward(-0.0002f);                        // small cost per decision
// at the end of the round:
AddReward(outcome);                         // +1 win, -1 loss, 0 draw
```

Worth reading carefully, because reward design is where RL projects quietly fail:

- **`0.02 × damage`** turns a jab (4 damage) into +0.08 and a rear uppercut (13 damage) into +0.26. Without this the agent would only learn from the ±1 at the very end of a 200-decision round, and it would take vastly longer to discover that punching is good at all. This is called a **shaping reward** — frequent small signals that point toward the real goal.
- **Symmetric dealt/taken** is what teaches defence. If taking damage were free, the optimal policy would be to throw rear uppercuts forever.
- **`−0.0002` per decision** stops stalling. Without it, "back away and survive to a 0-0 draw" scores 0, which beats risking a loss. The cost makes doing nothing slowly bleed reward.
- **`±1` outcome** is the actual objective. The shaping terms are hints; this is the goal.

**The reason this file is frozen:** the reward *defines what the agent believes winning means*. Retrain under a different reward and you get a different fighter. A policy trained when a jab was worth 0.08 is not "slightly out of date" in a world where it is worth 0.12 — its whole estimate of what positions are valuable is miscalibrated.

### Policy — the thing being learned

A neural network: 24 numbers in → 16 scores out, sample a move. `shadowbox_ppo.yaml` specifies `hidden_units: 128, num_layers: 2`, so **24 → 128 → 128 → 16**. Later it gets **distilled** down to 24 → 64 → 64 → 16, quantised to INT8, and run on the Pi — exactly the same teacher/student trick as Part 4, applied to a different model.

### PPO, in two sentences

**Proximal Policy Optimisation** plays a batch of rounds, works out which actions turned out better than expected, and nudges the network to make those more likely. The "proximal" part is a leash: it refuses to change the policy too much in one update, because a large jump off a small batch usually destroys a policy that was working.

---

## 4. The settings, and why each is what it is

### `DecisionPeriod = 5`

`Time.fixedDeltaTime` is 0.02 s, so physics runs 50 steps/second. The agent decides every 5th step:

```
5 × 0.02 s = 0.1 s  →  10 decisions per second
```

Three things have to agree on that 10, and they now do:

| | rate |
|---|---|
| Training (`DecisionPeriod 5` × 0.02 s) | 10/s |
| Live inference (`PiLink.sendInterval = 0.1`) | 10/s |
| The Pi's pose pipeline (~95 ms/frame) | ~10/s |

If training ran at 50 decisions/second and the game served 10, the policy would have learned reflexes it can never use — like training a driver in a car with five times the steering response.

### `TakeActionsBetweenDecisions = false` ← a real decision, not a default

With this **true** (the default), `OnActionReceived` is called on *every* physics step, replaying the last action. Damage accounting would still be fine, but look at the time cost:

```
true :  -0.0002 × 5 steps = -0.001 per decision
false:  -0.0002 × 1 step  = -0.0002 per decision
```

The default would **silently multiply that reward term by five**, making the agent five times more impatient than `ShadowAgent.cs` reads as being written. Setting it false makes the code mean what it says, and matches inference, where one UDP message = one `Request`.

The general lesson: in RL, a framework default can change your reward function without touching your reward code. Always ask how often your reward function is actually called.

### `MaxStep = 0`

0 means no cap. The episode ends when `Match.IsOver` — one 20-second round, about 200 decisions. The round is already bounded, so a step cap would only add a second, redundant way for episodes to end.

### `randomiseBots = true`

Each episode, the opponent is a scripted bot chosen by the `bot_type` environment parameter, which `shadowbox_ppo.yaml` samples uniformly from 0 to 3. The table in `ShadowAgent.cs` is:

```
0 BotRandom   1 BotAdvance   2 BotRetreat   3 BotTurtle   4 BotFlurry
```

Since `Mathf.FloorToInt` of a uniform draw on [0, 3) gives 0, 1 or 2 essentially always, training sees **BotRandom, BotAdvance, BotRetreat** — and **BotTurtle and BotFlurry are never seen**.

That is deliberate and it is the foundation of the OOD part of the project. Held-out opponents give you honest answers to two separate questions: *does the policy generalise to a style it never trained against?* and *does the out-of-distribution monitor correctly notice that it is out of its depth and hand over to the scripted guard?* You cannot test either with an opponent the policy has already mastered.

### `BehaviorName = "ShadowBoxer"`

Must match the `behaviors:` key in the yaml **exactly**. This string is how the Python trainer and the Unity scene find each other. Get it wrong and you get "behavior name not found" — annoying, but at least it is loud.

---

## 5. The freeze bug — and why it's worth knowing about

Before handing the scene over, I pressed Play with Unity in the background and measured:

```
wall clock elapsed:  8.7 s
game time elapsed:   0.0 s
frames rendered:     0
agent StepCount:     1
```

**The game does not run at all when the Unity Editor is not the focused application.** `Time.realtimeSinceStartup` climbed to 46 seconds while `Time.time` sat frozen at 0.020.

The obvious fix looks like Player Settings → **Run In Background**. I turned it on, re-tested, and it made **no difference in the Editor** — `Application.runInBackground` read back as `True`, the Editor was unfocused, and the game was still frozen. That setting governs **standalone players**, not the Editor's play mode. The Editor simply does not pump the player loop while another application has focus.

Why this is dangerous rather than merely annoying: there is **no error**. Training would appear to start, you would click the terminal to read the reward numbers, and from that moment the environment would be frozen while the trainer waited politely forever. You would discover it an hour later from a step count that had not moved.

**The fix: train against a standalone build, not the Editor.** `shadowbox\build\training\SHADOWBOX_train.exe` contains only the Training scene. Three advantages:

1. A standalone player **does** honour `runInBackground`, so it keeps running while you use your laptop. (Which is why that setting, useless for the Editor, is now switched on — the build needs it.)
2. No Editor overhead, so it is simply faster.
3. `mlagents-learn --env=... --num-envs 4` runs four copies at once, for several times the samples per second.

**The transferable lesson:** when you turn a setting on to fix something, verify the fix *measured the same way you measured the bug*. "I enabled Run In Background" would have felt like a fix and changed nothing. Re-running the 8.7-second test is what revealed that the setting applies to a different thing entirely.

---

## 6. Check yourself

**Q1.** You decide the opponent should be able to clinch, so you add `Clinch` to the `Move` enum as a 17th entry. The project compiles and the game plays fine. Why is this a serious problem *after* PPO has trained?

<details><summary>Answer</summary>

Because 16 is the output width of the trained policy. The network has 16 output neurons and no neuron for `Clinch`, so it can never choose it.

Worse, if you insert `Clinch` anywhere but the end, every index shifts. The policy learned "action 13 = Block". If 13 now means something else, it throws an uppercut where it intended to block — confidently, with no error.

Everything downstream must be regenerated: PPO training, self-play, the distilled 24-64-64-16 MLP, PTQ and QAT INT8, the OOD monitor's calibration (fitted on the old action distribution), and every Pi latency benchmark.
</details>

**Q2.** A friend suggests removing the `−0.0002` per-decision cost because "it's tiny and it just adds noise". What behaviour would you expect to emerge, and why?

<details><summary>Answer</summary>

Stalling. Backing away and running the clock to a 0-0 draw.

With the cost removed, a draw scores exactly 0. A loss scores −1. So if the agent is not confident of winning, the *optimal* policy is to avoid engaging entirely — never punch, never get punched, bank the 0. Over a 200-decision round the shaping rewards cancel and nothing penalises passivity.

The cost is small on purpose: 200 decisions × −0.0002 = −0.04 over a full round, which is smaller than one landed jab (+0.08). So it is cheap to overcome by actually fighting, but it makes doing nothing strictly worse than a draw. It is a tie-breaker, not a real incentive — and tie-breakers are exactly what degenerate policies exploit.
</details>

**Q3.** You start training in the Editor, then click the terminal to watch the reward numbers. Twenty minutes later the step count has barely moved, and there are no errors anywhere. What happened, and what are the two ways to fix it?

<details><summary>Answer</summary>

The Editor stopped pumping the player loop the instant it lost focus, so the environment froze. The trainer is still connected and waiting for experience that is never generated. Nothing errors because nothing is wrong from either side's point of view — Unity thinks it is idle, Python thinks the environment is slow.

Fix 1 (bad): keep the Unity window focused for the entire run, and never click anything else.

Fix 2 (correct): train against the standalone build, `SHADOWBOX_train.exe`. A standalone player honours `runInBackground`, so it keeps stepping regardless of focus — and it is faster and parallelisable besides.

Note that Player Settings → Run In Background does **not** fix the Editor case, which is the trap: it looks like exactly the right switch.
</details>
