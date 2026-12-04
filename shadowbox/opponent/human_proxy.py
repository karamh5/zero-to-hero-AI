"""Camera-player proxy: the trained policy fights a SCRIPTED player that behaves the way a camera-controlled
human does in the game. Used to (1) record the states the policy sees in live play, because the logs from real
sessions only keep the monitor's score, not the state, and (2) measure how the policy fares in that role.

Needs the SELF-PLAY build, because that is the one where Python can drive BOTH fighters:
  python human_proxy.py --policy models/policy_ptq_int8.onnx --kind logits --policy-side B --rounds 120 --out data/human_proxy.npz

The scripted player copies PiLink's camera mode:
  * walks forward until inside min(advanceRange, maxPunchRange - 0.12) = 1.18 m, then guards (Block)
  * throws a punch with probability PUNCH_P per 10 Hz decision (0.04 = 0.4 punches/s, the rate measured in the Pi log
    reports/pi_live/workout_log_run.csv), chosen from the mix of punches in the real Pi + laptop-camera logs
  * while a punch is playing it sends Idle, exactly like ComboSystem (anything else would cancel it late in recovery)
--handicap makes the policy side obey the camera-mode handicap (a punch within 0.85 s of the last becomes Block).
It does NOT emulate the 0.70 punch-speed handicap: that is a Unity-side animation scale, not an action.
--mirror feeds the policy the observation rotated 180 degrees (swap features 7<->8 and 9<->10), which is the
fix for the policy having been trained as Fighter A (z<0) but playing Fighter B (z>0) in the live game."""
import argparse, os, numpy as np
from mlagents_envs.base_env import ActionTuple
from env_utils import connect, MlAgentsOnnx, LogitsOnnx

R_DIAG = 5.6 * 1.414          # observation[6] = distance / (2*ringHalf*sqrt2)
STOP_AT = 1.18                # metres, PiLink: min(advanceRange 1.2, maxPunchRange 1.3 - 0.12)
PUNCH_P = 0.04
# punch mix from the real logs (Pi run + Pi 'pireal' + laptop camera), cross removed: moves 5,7,8,9,10,11
PUNCH_MOVES = np.array([5, 7, 8, 9, 10, 11]); PUNCH_W = np.array([4, 16, 6, 16, 29, 9], dtype=float); PUNCH_W /= PUNCH_W.sum()
COMMITTED = {5, 6, 7, 8, 9, 10, 11, 12, 14, 15}


class CamPlayer:
    def __init__(self, seed=0): self.rng = np.random.default_rng(seed); self.queue = []

    def __call__(self, o):
        dist = float(o[6]) * R_DIAG; cur = int(round(o[11] * 15)); ph = int(round(o[12] * 3))
        if cur in COMMITTED and ph != 3: return 0                   # never talk over a punch that is playing
        if self.queue: return self.queue.pop(0)
        if self.rng.random() < PUNCH_P:
            m = int(self.rng.choice(PUNCH_MOVES, p=PUNCH_W))
            if self.rng.random() < 0.25: self.queue.append(int(self.rng.choice(PUNCH_MOVES, p=PUNCH_W)))
            return m
        return 1 if dist > STOP_AT else 13


def mirror(o):
    o = o.copy(); o[7], o[8] = o[8], o[7]; o[9], o[10] = o[10], o[9]; return o


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--policy", required=True); ap.add_argument("--kind", choices=["mlagents", "logits"], default="logits")
    ap.add_argument("--policy-side", choices=["A", "B"], default="B"); ap.add_argument("--rounds", type=int, default=100)
    ap.add_argument("--mirror", action="store_true"); ap.add_argument("--handicap", action="store_true")
    ap.add_argument("--env", default=os.path.join("..", "build", "selfplay", "SHADOWBOX_selfplay.exe"))
    ap.add_argument("--time-scale", type=float, default=20.0); ap.add_argument("--seed", type=int, default=0)
    ap.add_argument("--out", help="save the policy side's observations (what the monitor sees) to this .npz")
    a = ap.parse_args()
    pol = MlAgentsOnnx(a.policy) if a.kind == "mlagents" else LogitsOnnx(a.policy, sample=True)
    cam = CamPlayer(a.seed)
    env, _p, _ = connect(a.time_scale, a.env); names = list(env.behavior_specs.keys())
    print("behaviours:", names)
    side, X, results, last_punch, step_n = {}, [], [], 0, 0
    try:
        while len(results) < a.rounds:
            for n in names:
                ds, ts = env.get_steps(n)
                if n in side and side[n] == a.policy_side and len(ts) > 0:
                    o = ts.obs[0][0]; results.append((bool(o[0] > o[2]), float(o[0] - o[2])))
                    last_punch = step_n - 100
                if len(ds) == 0: continue
                o = ds.obs[0][0]
                if n not in side: side[n] = "A" if o[9] < 0.5 else "B"
                if side[n] == a.policy_side:
                    x = mirror(o) if a.mirror else o
                    X.append(x.copy()); act = int(pol(x))
                    if a.handicap and 5 <= act <= 12:
                        if step_n - last_punch < 9: act = 13           # 0.85 s at 10 decisions/s
                        else: last_punch = step_n
                else:
                    act = int(cam(o))
                env.set_actions(n, ActionTuple(discrete=np.array([[act]], dtype=np.int32)))
            env.step(); step_n += 1
    finally:
        env.close()
    # NOTE: win/health figures are deliberately not reported. The terminal observation arrives after the env has
    # reset, so they were wrong (A showed 0.00 wins). Only the recorded states are used downstream.
    print(f"policy as {a.policy_side}: {len(results)} rounds, {len(X)} decisions recorded")
    if a.out:
        os.makedirs(os.path.dirname(a.out) or ".", exist_ok=True)
        np.savez(a.out, X=np.array(X, dtype=np.float32)); print("saved", a.out)



if __name__ == "__main__":
    main()
