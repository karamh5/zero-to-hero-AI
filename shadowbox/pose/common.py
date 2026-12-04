import json, os, time, csv
import numpy as np
from sklearn.metrics import f1_score, confusion_matrix

# Which student checkpoint the DEPLOYMENT pipeline starts from (PTQ, QAT, own quantizer, TFLite,
# and what ships to the Pi). Single source of truth - change it here, not in four scripts.
#
#   "student"            trained directly on the labels   -> 0.9914 on the held-out session
#   "student_distilled"  distilled from the teacher       -> 0.9845
#
# Set to "student" on 2026-12-02 by Karam's decision. Distillation measurably HURT on this task
# (the task is saturated, so the teacher's soft targets add nothing while the KD term pulls the
# student off the true labels). distill.py still runs and is still reported - it is just not the
# model that gets deployed. See docs/PART4_RESULTS.md section 3b.
DEPLOY_STUDENT = "student"


def load(split):
    d = np.load("data/dataset.npz")
    m = d["is_test"] if split == "test" else ~d["is_test"]
    return np.transpose(d["X"][m], (0, 2, 1)).astype(np.float32), d["y"][m]   # (N, 36, 8)


def report(name, y, pred, extra=None):
    acc = float((y == pred).mean()); f1 = float(f1_score(y, pred, average="macro"))
    print(f"{name}: accuracy {acc:.3f}  macro-F1 {f1:.3f}")
    return acc, f1


def log_row(row):
    os.makedirs("results", exist_ok=True)
    p = "results/results.csv"; new = not os.path.exists(p)
    with open(p, "a", newline="") as f:
        w = csv.DictWriter(f, fieldnames=["variant", "accuracy", "macro_f1", "size_kb", "latency_us"])
        if new: w.writeheader()
        w.writerow(row)


def time_fn(fn, n=2000, warm=200):
    for _ in range(warm): fn()
    t = time.perf_counter()
    for _ in range(n): fn()
    return (time.perf_counter() - t) / n * 1e6


def export_onnx(model, path, example):
    import torch
    model.eval()
    kw = dict(input_names=["x"], output_names=["logits"], opset_version=13)
    try:
        torch.onnx.export(model, example, path, dynamo=False, **kw)
    except TypeError:
        torch.onnx.export(model, example, path, **kw)
