"""Pareto plot: accuracy vs latency vs estimated energy, from the table in docs/PART4_RESULTS.md section 2.
Energy is a software estimate (no power meter): (P_idle + (P_full - P_idle) * 0.25) * latency with the cited Pi 4 figures
2.7 W / 6.4 W, applied to the laptop latencies as a relative comparison only. It is proportional to latency by construction."""
import matplotlib; matplotlib.use("Agg"); import matplotlib.pyplot as plt
# (label, accuracy, latency_us, size_kb)  PART4_RESULTS rows with a latency; ONNX latencies are noisy (section 4.7)
R = [("teacher FP32", .9948, 26.9, 89.3), ("student FP32", .9914, 21.1, 14.9), ("student distilled FP32", .9845, 18.6, 14.9),
     ("teacher PTQ INT8 (ORT)", .9948, 53.0, 29.0), ("student PTQ INT8 (ORT)", .9896, 38.8, 8.6), ("student QAT INT8 (ORT)", .9879, 57.7, 21.7),
     ("student PTQ INT8 (TFLite) - ships", .9914, 5.0, 8.8)]
P = 2.7 + (6.4 - 2.7) * 0.25
fig, ax = plt.subplots(1, 2, figsize=(11, 4.4))
for lab, acc, lat, kb in R:
    ship = "ships" in lab
    ax[0].scatter(lat, acc * 100, s=kb * 4 + 30, c="#c0392b" if ship else "#34495e", alpha=.8); ax[0].annotate(lab, (lat, acc * 100), fontsize=7, xytext=(4, 4), textcoords="offset points")
    e = P * lat   # microwatt-seconds = microjoules
    ax[1].scatter(e, acc * 100, s=kb * 4 + 30, c="#c0392b" if ship else "#34495e", alpha=.8); ax[1].annotate(lab, (e, acc * 100), fontsize=7, xytext=(4, 4), textcoords="offset points")
ax[0].set_xlabel("classifier latency per window (us, laptop)"); ax[1].set_xlabel("estimated energy per inference (uJ, software estimate)")
for a in ax: a.set_ylabel("test accuracy (%)"); a.grid(alpha=.3)
fig.suptitle("Accuracy vs latency vs estimated energy (marker area = file size). Energy is proportional to latency here.", fontsize=9)
plt.tight_layout(); plt.savefig("pose/results/pareto.png", dpi=170); print("saved pose/results/pareto.png")
