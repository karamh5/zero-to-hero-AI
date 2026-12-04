"""Train the teacher (big) or the student (small) from scratch.
python train.py --arch teacher     |     python train.py --arch student"""
import argparse, json, os
import numpy as np, torch, torch.nn as nn
from common import load, report, log_row, time_fn, export_onnx
from features import CLASSES
import models

ap = argparse.ArgumentParser(); ap.add_argument("--arch", choices=["teacher", "student"], required=True)
ap.add_argument("--epochs", type=int, default=60)
ap.add_argument("--pretrain", default=None, help="optional data/boxingvi.npz: pretrain on it first, then fine-tune on your own data")
a = ap.parse_args()
torch.manual_seed(0); np.random.seed(0)
Xtr, ytr = load("train"); Xte, yte = load("test")
net = getattr(models, a.arch)()
opt = torch.optim.Adam(net.parameters(), lr=1e-3, weight_decay=1e-4)
cw = torch.tensor(1.0 / np.maximum(np.bincount(ytr, minlength=len(CLASSES)), 1), dtype=torch.float32)
loss_fn = nn.CrossEntropyLoss(weight=cw / cw.mean())
def run(X, Y, epochs, lr):
    for g in opt.param_groups: g["lr"] = lr
    Xt, yt = torch.from_numpy(X), torch.from_numpy(Y)
    for ep in range(epochs):
        net.train(); perm = torch.randperm(len(Xt)); tot = 0
        for i in range(0, len(Xt), 64):
            idx = perm[i:i + 64]; xb = Xt[idx]
            xb = xb * (0.9 + 0.2 * torch.rand(len(xb), 1, 1)) + 0.02 * torch.randn_like(xb)   # augmentation
            loss = loss_fn(net(xb), yt[idx]); opt.zero_grad(); loss.backward(); opt.step(); tot += loss.item() * len(idx)
        if ep % 10 == 0 or ep == epochs - 1:
            print(f"epoch {ep:3d}  loss {tot/len(Xt):.4f}")

if a.pretrain:
    d = np.load(a.pretrain); print("pretraining on", len(d["X"]), "BoxingVI windows")
    run(np.transpose(d["X"], (0, 2, 1)).astype(np.float32), d["y"].astype(np.int64), 30, 1e-3)
    run(Xtr, ytr, a.epochs, 3e-4)
else:
    run(Xtr, ytr, a.epochs, 1e-3)
net.eval()
with torch.no_grad(): pred = net(torch.from_numpy(Xte)).argmax(1).numpy()
acc, f1 = report(a.arch + " fp32", yte, pred)
from sklearn.metrics import classification_report, confusion_matrix
import matplotlib; matplotlib.use("Agg"); import matplotlib.pyplot as plt
print(classification_report(yte, pred, labels=range(len(CLASSES)), target_names=CLASSES, zero_division=0))
cm = confusion_matrix(yte, pred, labels=range(len(CLASSES))); os.makedirs("results", exist_ok=True)
plt.figure(figsize=(5.5, 5)); plt.imshow(cm, cmap="Blues"); plt.xticks(range(len(CLASSES)), CLASSES, rotation=60); plt.yticks(range(len(CLASSES)), CLASSES)
for i in range(len(CLASSES)):
    for j in range(len(CLASSES)): plt.text(j, i, cm[i, j], ha="center", va="center", fontsize=7)
plt.xlabel("predicted"); plt.ylabel("true"); plt.tight_layout(); plt.savefig(f"results/confusion_{a.arch}.png", dpi=160)
os.makedirs("models", exist_ok=True)
torch.save(net.state_dict(), f"models/{a.arch}.pt")
export_onnx(net, f"models/{a.arch}_fp32.onnx", torch.from_numpy(Xte[:1]))
import onnxruntime as ort
s = ort.InferenceSession(f"models/{a.arch}_fp32.onnx", providers=["CPUExecutionProvider"])
x1 = Xte[:1]; lat = time_fn(lambda: s.run(None, {"x": x1}))
log_row(dict(variant=f"{a.arch}_fp32_ort", accuracy=acc, macro_f1=f1,
             size_kb=os.path.getsize(f"models/{a.arch}_fp32.onnx") / 1024, latency_us=lat))
