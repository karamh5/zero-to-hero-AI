"""Out-of-distribution monitor, NumPy only (runs on the Pi). Mahalanobis distance of the game state from the
states seen in training, smoothed with an exponential moving average, with a hold time once it fires."""
import json
import numpy as np


class Monitor:
    def __init__(self, path):
        d = json.load(open(path))
        self.mu = np.array(d["mu"], dtype=np.float64); self.P = np.array(d["precision"], dtype=np.float64)
        self.thr, self.alpha, self.hold = d["thr"], d["alpha"], d.get("hold", 20)
        # live=True only for a monitor refitted on real play (opponent/refit_monitor.py). The shipped bot-fitted one is not.
        self.live = bool(d.get("live", False))
        self.ema, self.left, self.t_prev = None, 0, 1.0

    def raw(self, s):
        d = np.asarray(s, dtype=np.float64) - self.mu
        return float(np.sqrt(max(d @ self.P @ d, 0.0)))

    def update(self, s):
        if s[22] > self.t_prev + 0.5: self.ema, self.left = None, 0       # new round started
        self.t_prev = float(s[22])
        sc = self.raw(s)
        self.ema = sc if self.ema is None else (1 - self.alpha) * self.ema + self.alpha * sc
        if self.ema > self.thr: self.left = self.hold
        fire = self.left > 0
        self.left = max(0, self.left - 1)
        return self.ema, fire
