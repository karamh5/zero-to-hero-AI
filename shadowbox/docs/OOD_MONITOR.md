# OOD monitor: what was found, what shipped

## Finding
The Mahalanobis monitor in `pi/models/ood.json` (threshold 4.383) was fitted on states from the **scripted bots**, with the policy
playing Fighter A. In live play it fires on **100 % of decisions** in every logged session (6 sessions, laptop camera and Pi,
~16,000 decisions; scores min 5.7, median 12 to 18, max 48). With `--fallback auto` the scripted backup bot therefore played every
live fight, and the trained policy never played a human.

| session logs (`pi/pi_opponent_log_*.csv`, `reports/pi_live/`) | decisions | median score | fired |
|---|---|---|---|
| laptop, laptop2, laptop3, laptop_cam | 1,829 / 5,295 / 2,032 / 3,691 | 12.0 / 12.3 / 13.3 / 16.5 | 100 % |
| Pi `run`, Pi `pireal` | 1,013 / 2,196 | 17.8 / 11.8 | 100 % |

## Why (evidence, not all proven)
* A clean start state alone scores 4.89 as Fighter A and 5.83 as Fighter B, already above the threshold.
* The policy is deployed as B but trained as A (ring-position features are mirrored).
* Walk-in and countdown states were also scored (fixed below).
* A scripted camera-style player (`opponent/human_proxy.py`, self-play build) still scores median ~8 and trips 97 to 98 %, but real
  humans score higher (12 to 18), so **the proxy does not reproduce real play and cannot be used to recalibrate**. Mirroring the
  observation for B made no difference to the score (`B` 7.9 vs `B mirror` 8.1 median).
* A per-session adaptive threshold (margin x q95 of the first 300 decisions) still fires 5 to 22 % on the rest of a session: no
  simple fix from the logs alone.

## What changed
* `PiLink` sends a fight flag; `pi_main.py` ignores non-fight states (monitor and policy untouched, replies Idle).
* `--fallback auto` now **only logs** the score unless the monitor file has `"live": true`, i.e. was refitted on real play.
  Before, it silently replaced the policy. `--fallback off` always plays the policy; `always` always plays the bot.
* `pi_main.py --log-states states.csv` records fight states. `opponent/ood_live.py --live states*.csv` refits on them (needs
  3,000+ fight decisions, ~5 min), holds out the last 25 % to set the threshold at the 2 % quantile, writes `ood_live.json` with `live: true`.
  Smoke test on proxy states: fit 4,500, threshold 6.99, 0.0 % firing on unseen same-kind states.

## Not done
No human-play states were logged before this change, so **no live-calibrated monitor ships**. To finish: record two or three
sessions with `--log-states`, run `ood_live.py`, pass the result with `--ood models/ood_live.json`.
The run-2 AUROC against held-out *bots* (REPORT section 10) still stands; it says nothing about humans.
