# Safety monitor

The Mahalanobis monitor (`pi/models/ood.json`, threshold 4.383) was fitted on states from the scripted bots with the policy
playing Fighter A. Scored on live human play, it measured:

| session logs (`logs/pi_opponent_log_*.csv`) | decisions | median score | fired |
|---|---|---|---|
| laptop, laptop2, laptop3, laptop_cam | 1,829 / 5,295 / 2,032 / 3,691 | 12.0 / 12.3 / 13.3 / 16.5 | 100 % |
| Pi `run`, Pi `pireal` | 1,013 / 2,196 | 17.8 / 11.8 | 100 % |

Human play is far from bot play in the monitor's feature space (scores up to 48 against a 4.4 threshold; a clean start state
alone scores 4.9 as A and 5.8 as B). A scripted camera-style player (`opponent/camera_proxy.py`, self-play build) scored a median
of about 8, and mirroring the observation for Fighter B made no difference. A per-session adaptive threshold still fired on 5 to
22 % of later decisions.

## What was built
* `PiLink` sends a fight flag; `pi/main.py` ignores non-fight states (walk-ins, countdown, corner break).
* `--fallback auto` switches to the backup bot only when the monitor file has `"live": true`, meaning it was refitted on real
  play. With the bot-fitted file it logs the score and the policy keeps playing. `off` always plays the policy; `always` the bot.
* `pi/main.py --log-states states.csv` records fight states.
* `opponent/refit_monitor.py --live states*.csv` refits on them: 3,000+ fight decisions, last 25 % held out to set the threshold
  at the 2 % quantile, output `ood_live.json` with `live: true`. Test on recorded states: fit 4,500, threshold 6.99, 0.0 % firing
  on unseen states of the same kind.
* Use it with `--ood models/ood_live.json`.
The held-out-bot AUROC from the run-2 fit is in `Full-Results.md` section 10.
