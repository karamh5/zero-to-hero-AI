# SHADOWBOX: report

A boxing game you play with your body. A camera and a Raspberry Pi 4 read your punches; a small PPO-trained network, distilled to INT8,
plays the opponent. Full tables and plots are in `Full-Results.md`.

## System
camera -> MediaPipe pose -> INT8 punch classifier (Pi) -> UDP -> Unity game -> game state -> INT8 policy (Pi) -> opponent move.
The same code runs on a laptop with a USB camera (`pi/laptop-camera.bat`) or on the Pi through an SSH bridge (`Getting-Started.md`).

## Results
| part | result | where |
|---|---|---|
| Dataset | recorded punch windows, 7 classes | Full-Results 1 |
| Punch classifier | 0.9974 accuracy (10 FPS build); INT8 8.8 KB, 15.7 us per window on the Pi | Full-Results 2 to 5, `Punch-Reader.md` |
| Quantization | PTQ, QAT, own NumPy quantizer (w8/a8 and simulated w4/a8), ONNX Runtime vs TFLite on x86 and ARM | `Punch-Reader.md` |
| Pareto plot | accuracy vs latency vs estimated energy: `pose/results/pareto.png` | `pose/pareto.py` |
| Opponent policy | run 2, 1.4 M steps. Win rate vs random/advance/retreat/turtle/flurry: teacher 0.92/1.00/1.00/0.98/1.00; distilled INT8 (10.6 KB) 0.97/1.00/1.00/1.00/1.00 | Full-Results 10 |
| Reward fix | 10x time cost and a proximity bonus remove the stalling strategy | Full-Results 9 to 10 |
| Policy on the Pi | median 216 us, p95 ~700 us per decision (policy + monitor), 10 decisions/s | Full-Results 12 |
| Camera control end to end | laptop USB camera and Pi both drive the game; link verified both ways; round trip median ~17 ms, p95 33 ms | `logs/` |
| Safety monitor | scored on 16,000 live human decisions; refit tooling built; runs in log mode until refit | `Safety-Monitor.md` |
| Energy | 1.4 mJ per decision, upper bound from cited Pi 4 board power (software estimate) | Full-Results 6 |
| Workout log | punches per minute and punch mix per session | `Workouts.md` |

## Game work done with real cameras
Same hit rule for keyboard, pad and camera (range 1.3 m); camera player auto-walks to range and guards; `swapHands` for the
inverted USB camera; mirrored rear-hook animation; damage rebalanced (jab 4, hooks 18/21, uppercuts 24/28); input-buffered combos
with a combo book; hold Space 3 s to skip the intro; practice scene (`SHADOWBOX > Punch Test Ground`); fight-phase flag so the Pi
decides only during fights. Full log: `Changelog.md`.
