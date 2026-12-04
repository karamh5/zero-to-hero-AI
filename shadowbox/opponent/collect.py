"""Run the trained teacher in the game and record what it sees and does.
  python collect.py --teacher results/shadowbox_ppo/ShadowBoxer.onnx --bots 0 1 2 --episodes 60 --out data/policy_data.npz
  python collect.py --teacher ... --bots 3 4 --episodes 40 --out data/heldout.npz       (held-out bots for the OOD monitor)"""
import argparse, os, numpy as np
from game_link import connect, play, MlAgentsOnnx

ap = argparse.ArgumentParser(); ap.add_argument("--teacher", required=True); ap.add_argument("--bots", type=int, nargs="+", required=True)
ap.add_argument("--episodes", type=int, default=60); ap.add_argument("--out", required=True)
ap.add_argument("--sampled", action="store_true", help="record the teacher's SAMPLED action instead of its argmax")
a = ap.parse_args()
env, params, name = connect(); teacher = MlAgentsOnnx(a.teacher)
# Clone the teacher's argmax, not a fresh sample - see the note in game_link.MlAgentsOnnx.
teacher.deterministic = not a.sampled
X, A, B = [], [], []
for bot in a.bots:
    rec = []; res = play(env, params, name, teacher, bot, a.episodes, rec)
    print(f"bot {bot}: teacher win rate {np.mean([r[0] for r in res]):.2f} over {len(res)} rounds, {len(rec)} decisions")
    X += [r[0] for r in rec]; A += [r[1] for r in rec]; B += [bot] * len(rec)
os.makedirs(os.path.dirname(a.out) or ".", exist_ok=True)
np.savez(a.out, X=np.array(X, dtype=np.float32), a=np.array(A, dtype=np.int64), bot=np.array(B)); env.close()
print("saved", a.out)
