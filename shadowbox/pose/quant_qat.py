"""Quantization-aware training of the student, then export to an INT8 (QDQ) ONNX file."""
import os, copy, numpy as np, torch, torch.nn as nn, torch.nn.functional as F
import torch.ao.quantization as tq
from torch.ao.quantization import QConfig, FakeQuantize, MovingAverageMinMaxObserver, MovingAveragePerChannelMinMaxObserver
from common import load, report, log_row, time_fn, export_onnx, DEPLOY_STUDENT
import models, onnxruntime as ort

torch.manual_seed(0)
Xtr, ytr = load("train"); Xte, yte = load("test")
net = models.student(); net.load_state_dict(torch.load(f"models/{DEPLOY_STUDENT}.pt")); net.eval()
q = models.QNet(net)
q.train()
tq.fuse_modules_qat(q, q.fuse_names(), inplace=True)
act = FakeQuantize.with_args(observer=MovingAverageMinMaxObserver, quant_min=0, quant_max=255, dtype=torch.quint8, qscheme=torch.per_tensor_affine)
wgt = FakeQuantize.with_args(observer=MovingAverageMinMaxObserver, quant_min=-128, quant_max=127, dtype=torch.qint8, qscheme=torch.per_tensor_symmetric)
q.qconfig = QConfig(activation=act, weight=wgt)
tq.prepare_qat(q, inplace=True)

opt = torch.optim.Adam(q.parameters(), lr=3e-4)
Xt, yt = torch.from_numpy(Xtr), torch.from_numpy(ytr)
for ep in range(25):
    q.train()
    if ep >= 15: q.apply(tq.disable_observer)          # freeze the ranges for the last epochs
    perm = torch.randperm(len(Xt)); tot = 0
    for i in range(0, len(Xt), 64):
        idx = perm[i:i + 64]; xb = Xt[idx] + 0.02 * torch.randn(len(idx), *Xt.shape[1:])
        loss = F.cross_entropy(q(xb), yt[idx]); opt.zero_grad(); loss.backward(); opt.step(); tot += loss.item() * len(idx)
    if ep % 5 == 0 or ep == 24: print(f"QAT epoch {ep:2d} loss {tot/len(Xt):.4f}")
q.eval()
with torch.no_grad(): pred = q(torch.from_numpy(Xte)).argmax(1).numpy()
report("student QAT (fake-quant in PyTorch)", yte, pred)
export_onnx(q, f"models/{DEPLOY_STUDENT}_qat_int8.onnx", torch.from_numpy(Xte[:1]))
s = ort.InferenceSession(f"models/{DEPLOY_STUDENT}_qat_int8.onnx", providers=["CPUExecutionProvider"])
pred = np.concatenate([s.run(None, {"x": Xte[i:i + 1]})[0].argmax(1) for i in range(len(Xte))])
acc, f1 = report("student QAT int8 (ORT)", yte, pred)
x1 = Xte[:1]
log_row(dict(variant=f"{DEPLOY_STUDENT}_qat_int8_ort", accuracy=acc, macro_f1=f1,
             size_kb=os.path.getsize(f"models/{DEPLOY_STUDENT}_qat_int8.onnx") / 1024, latency_us=time_fn(lambda: s.run(None, {"x": x1}))))
