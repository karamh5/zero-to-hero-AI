"""Run ON THE PI: decision latency, size, estimated energy for the opponent policy (+ OOD monitor).
python bench_policy_pi.py --models policy_fp32.onnx policy_ptq_int8.onnx policy_qat_int8.onnx --ood ood.json --idle-w 2.7 --full-w 6.4"""
import argparse, os, time, json, numpy as np, onnxruntime as ort
from ood_runtime import Monitor
ap = argparse.ArgumentParser(); ap.add_argument("--models", nargs="+", required=True); ap.add_argument("--ood")
ap.add_argument("--idle-w", type=float, required=True, help="Pi idle power in watts (cite a published figure)")
ap.add_argument("--full-w", type=float, required=True, help="Pi full-load power in watts (cite a published figure)")
a = ap.parse_args(); s = np.random.rand(24).astype(np.float32)
out = {}
for p in a.models:
    se = ort.InferenceSession(p, providers=["CPUExecutionProvider"]); x = s[None]
    for _ in range(200): se.run(None, {"x": x})
    t = time.perf_counter()
    for _ in range(5000): se.run(None, {"x": x})
    lat = (time.perf_counter() - t) / 5000
    util = 1.0     # a tight loop keeps one core busy; on 4 cores that is 25% of total CPU
    watts = a.idle_w + (a.full_w - a.idle_w) * 0.25 * util
    out[os.path.basename(p)] = dict(latency_us=lat * 1e6, size_kb=os.path.getsize(p) / 1024, est_energy_uJ=watts * lat * 1e6)
if a.ood:
    m = Monitor(a.ood); t = time.perf_counter()
    for _ in range(5000): m.update(s)
    out["ood_monitor"] = dict(latency_us=(time.perf_counter() - t) / 5000 * 1e6)
print(json.dumps(out, indent=2)); json.dump(out, open("bench_policy_pi.json", "w"), indent=2)
