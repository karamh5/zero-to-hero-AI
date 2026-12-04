# SHADOWBOX: final report

A boxing game you play with your body. A camera and a Raspberry Pi 4 read your punches; a small PPO-trained network, distilled to INT8,
plays the opponent. Detailed numbers and plots are in `docs/REPORT.md`; this file is the summary and the honest status.

## System
camera -> MediaPipe pose -> INT8 punch classifier (Pi) -> UDP -> Unity game -> game state -> INT8 policy (Pi) -> opponent move.
Same code runs on a laptop with a USB camera (`pi/run_laptop_cam.bat`) or on the Pi through an SSH bridge (`docs/HOW_TO.md`).

## Results
| part | result | where |
|---|---|---|
| Dataset | recorded punch windows, 7 classes | REPORT 1 |
| Punch classifier | 0.9974 accuracy (10 FPS build); INT8 8.8 KB, 15.7 us per window on the Pi | REPORT 2 to 5, `PART4_RESULTS.md` |
| Opponent policy | run 2, 1.4 M steps. Win rate vs random/advance/retreat/turtle/flurry: teacher 0.92/1.00/1.00/0.98/1.00; distilled INT8 (10.6 KB) 0.97/1.00/1.00/1.00/1.00 | REPORT 10 |
| Reward bug found and fixed | stalling cost almost nothing, so PPO stood out of reach; fixed with a 10x time cost and a proximity bonus | REPORT 9 to 10 |
| Policy on the Pi | median 216 us, p95 ~700 us per decision (policy + monitor), 10 decisions/s | REPORT 12, live logs |
| Camera control end to end | works on laptop USB camera and on the Pi; link verified both ways, round trip median ~17 ms, p95 33 ms | `reports/pi_live/` |
| Energy | cited upper bound 1.4 mJ per decision, not measured | REPORT 6 |

## Game changes made while testing with real cameras
Hit rule identical for keyboard, pad and camera (range 1.3 m); camera player auto-walks to range and guards; `swapHands` for the
inverted USB camera; mirrored rear-hook animation; cross removed from the player (it never registered); damage rebalanced
(jab 4, hooks 18/21, uppercuts 24/28); `ComboSystem` writes Idle during a committed punch (fixed endless repeated punches);
hold Space 3 s to skip the intro; punch test ground (`SHADOWBOX > Punch Test Ground`). Log: `docs/CHANGELOG.md`.

Extras: Pareto plot `pose/results/pareto.png`, workout log `docs/WORKOUT_LOG.md`, GenAI declaration draft `docs/GENAI_DECLARATION.md`.

## Limitations (read these)
0. **Research question unanswered:** the human test (fallback on vs off, points, monitor firing on humans vs bots) was not run. No video, no IEEE-format paper, no continual-learning stretch.
1. **The OOD monitor is not validated for humans.** It fired on 100 % of live decisions, so the backup bot used to play instead of
   the policy. Fixed to log-only until refitted on live play (`docs/OOD_MONITOR.md`). Win rates above are against scripted bots, not people.
2. **No self-play ELO.** The self-play build predates the reward fix; rebuilding needs the Unity Editor.
3. **Energy is a bound from cited board power, not a meter reading.**
4. `cross`/`jab` test classes are under target (12 / 27 windows); the cross is removed from play anyway.
5. The latest C# edits (fight flag, skip intro, practice scene, damage, combo fix) were **not compiled** by me: Unity was open on your
   PC and the MCP link was refused. Open the project once and check the Console.
6. The distilled policy is stochastic-sampled from logits; a deterministic student cannot clone the stochastic teacher (REPORT 10).
