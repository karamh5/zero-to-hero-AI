"""Win rate of any policy against each scripted bot, driven from Python.
  python eval_policy.py --kind mlagents --model results/shadowbox_ppo/ShadowBoxer.onnx --bots 0 1 2 --episodes 50
  python eval_policy.py --kind logits   --model models/policy_ptq_int8.onnx --bots 0 1 2 3 4 --episodes 50
Run it for the teacher, fp32 student, PTQ and QAT, and put the numbers in one table."""
import argparse, numpy as np
from env_utils import connect, play, MlAgentsOnnx, LogitsOnnx, BOT_NAMES

ap = argparse.ArgumentParser(); ap.add_argument("--kind", choices=["mlagents", "logits"], required=True); ap.add_argument("--model", required=True)
ap.add_argument("--bots", type=int, nargs="+", default=[0, 1, 2]); ap.add_argument("--episodes", type=int, default=50)
ap.add_argument("--sample", action="store_true", help="student: draw from softmax(logits) instead of argmax")
a = ap.parse_args()
pol = MlAgentsOnnx(a.model) if a.kind == "mlagents" else LogitsOnnx(a.model, sample=a.sample)
env, params, name = connect()
for bot in a.bots:
    r = play(env, params, name, pol, bot, a.episodes)
    print(f"{a.model} vs {BOT_NAMES[bot]:18s}: win rate {np.mean([x[0] for x in r]):.2f}   mean health difference {np.mean([x[1] for x in r]):+.2f}")
env.close()
