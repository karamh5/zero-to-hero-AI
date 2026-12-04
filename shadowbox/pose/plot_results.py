import csv, matplotlib; matplotlib.use("Agg"); import matplotlib.pyplot as plt
rows = [r for r in csv.DictReader(open("results/results.csv")) if float(r["latency_us"]) > 0]
plt.figure(figsize=(7, 4.5))
for r in rows:
    plt.scatter(float(r["latency_us"]), float(r["accuracy"]) * 100); plt.annotate(r["variant"], (float(r["latency_us"]), float(r["accuracy"]) * 100), fontsize=7)
plt.xlabel("classifier latency per window (microseconds, this machine)"); plt.ylabel("test accuracy (%)"); plt.grid(alpha=.3)
plt.title("Accuracy vs latency"); plt.tight_layout(); plt.savefig("results/accuracy_vs_latency.png", dpi=160); print("saved results/accuracy_vs_latency.png")
