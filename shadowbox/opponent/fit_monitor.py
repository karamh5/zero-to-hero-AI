"""Fit the out-of-distribution monitor and tune its threshold on held-out bots.
  python fit_monitor.py --train data/policy_data.npz --heldout data/heldout.npz --fpr 0.05"""
import argparse, json, os, numpy as np
from sklearn.metrics import roc_auc_score
import matplotlib; matplotlib.use("Agg"); import matplotlib.pyplot as plt
from monitor import Monitor

ap = argparse.ArgumentParser(); ap.add_argument("--train", default="data/policy_data.npz"); ap.add_argument("--heldout", default="data/heldout.npz")
ap.add_argument("--fpr", type=float, default=0.05, help="allowed false-alarm rate on training-like states"); ap.add_argument("--alpha", type=float, default=0.1)
a = ap.parse_args(); os.makedirs("models", exist_ok=True); os.makedirs("results", exist_ok=True)
X = np.load(a.train)["X"].astype(np.float64); H = np.load(a.heldout)["X"].astype(np.float64)
cut = int(0.8 * len(X)); fit, val = X[:cut], X[cut:]
mu = fit.mean(0); cov = np.cov(fit.T) + 1e-3 * np.eye(fit.shape[1]); P = np.linalg.inv(cov)


def ema_scores(S):
    m = Monitor.__new__(Monitor); m.mu, m.P = mu, P; out, e = [], None
    for s in S:
        sc = m.raw(s); e = sc if e is None else (1 - a.alpha) * e + a.alpha * sc; out.append(e)
    return np.array(out)


sv, sh = ema_scores(val), ema_scores(H)
thr = float(np.quantile(sv, 1 - a.fpr))
auc = roc_auc_score(np.r_[np.zeros(len(sv)), np.ones(len(sh))], np.r_[sv, sh])
print(f"threshold {thr:.2f} | false-alarm rate on training-like states {np.mean(sv > thr):.3f} | fires on held-out bots {np.mean(sh > thr):.3f} | AUROC {auc:.3f}")
json.dump(dict(mu=mu.tolist(), precision=P.tolist(), thr=thr, alpha=a.alpha, hold=20), open("models/ood.json", "w"))
plt.figure(figsize=(6, 3.5)); plt.hist(sv, 60, alpha=.6, label="bots seen in training"); plt.hist(sh, 60, alpha=.6, label="held-out bots"); plt.axvline(thr, c="k", ls="--", label="threshold")
plt.xlabel("smoothed Mahalanobis distance"); plt.legend(); plt.tight_layout(); plt.savefig("results/ood_hist.png", dpi=160); print("saved models/ood.json and results/ood_hist.png")
