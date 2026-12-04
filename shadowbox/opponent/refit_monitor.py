"""Refit the OOD monitor on REAL play so it can be allowed to switch the opponent to the backup bot.
Record states during normal fights:   python main.py ... --log-states states_me.csv
Then:  python refit_monitor.py --live states_me1.csv states_me2.csv --out ../pi/models/refit_monitor.json
Fights only (fight=1). The last 25% of the data is held out to set the threshold at the --fpr quantile of its smoothed
score, so the monitor fires on ~fpr of your normal play and on states unlike it. Run main.py with --ood on the output.
Needs ~3000+ fight decisions (~5 min of fighting). With less it refuses."""
import argparse, csv, json, numpy as np

ap = argparse.ArgumentParser(); ap.add_argument("--live", nargs="+", required=True); ap.add_argument("--out", default="../pi/models/refit_monitor.json")
ap.add_argument("--fpr", type=float, default=0.02); ap.add_argument("--alpha", type=float, default=0.1); ap.add_argument("--min", type=int, default=3000)
a = ap.parse_args()
rows = []
for f in a.live:
    r = [x for x in csv.DictReader(open(f)) if int(x["fight"])]
    rows.append(np.array([[float(x[f"s{i}"]) for i in range(24)] for x in r]))
X = np.concatenate(rows)
if len(X) < a.min: raise SystemExit(f"only {len(X)} fight states, need {a.min}. Record more.")
cut = int(0.75 * len(X)); fit, val = X[:cut], X[cut:]
mu = fit.mean(0); P = np.linalg.inv(np.cov(fit.T) + 1e-3 * np.eye(24))
sc = np.sqrt(np.maximum(np.einsum("ij,jk,ik->i", val - mu, P, val - mu), 0)); e, out = None, []
for s in sc: e = s if e is None else (1 - a.alpha) * e + a.alpha * s; out.append(e)
thr = float(np.quantile(out, 1 - a.fpr))
json.dump(dict(mu=mu.tolist(), precision=P.tolist(), thr=thr, alpha=a.alpha, hold=20, live=True, n_fit=len(fit), n_val=len(val)), open(a.out, "w"))
print(f"fitted on {len(fit)} states, threshold {thr:.2f} set on {len(val)} held-out; wrote {a.out}")
