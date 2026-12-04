"""Knowledge distillation: the small student learns from the teacher's soft outputs. Run after train.py --arch teacher."""
import numpy as np, torch, torch.nn as nn, torch.nn.functional as F
from common import load, report, log_row, time_fn, export_onnx
import models, os

torch.manual_seed(0)
Xtr, ytr = load("train"); Xte, yte = load("test")
T_, ALPHA = 3.0, 0.7
tea = models.teacher(); tea.load_state_dict(torch.load("models/teacher.pt")); tea.eval()
stu = models.student(); opt = torch.optim.Adam(stu.parameters(), lr=1e-3, weight_decay=1e-4)
Xt, yt = torch.from_numpy(Xtr), torch.from_numpy(ytr)
for ep in range(80):
    stu.train(); perm = torch.randperm(len(Xt)); tot = 0
    for i in range(0, len(Xt), 64):
        idx = perm[i:i + 64]; xb = Xt[idx] * (0.9 + 0.2 * torch.rand(len(idx), 1, 1)) + 0.02 * torch.randn(len(idx), *Xt.shape[1:])
        with torch.no_grad(): tl = tea(xb)
        sl = stu(xb)
        kd = F.kl_div(F.log_softmax(sl / T_, 1), F.softmax(tl / T_, 1), reduction="batchmean") * T_ * T_
        loss = ALPHA * kd + (1 - ALPHA) * F.cross_entropy(sl, yt[idx])
        opt.zero_grad(); loss.backward(); opt.step(); tot += loss.item() * len(idx)
    if ep % 20 == 0 or ep == 79: print(f"epoch {ep:3d} loss {tot/len(Xt):.4f}")
stu.eval()
with torch.no_grad(): pred = stu(torch.from_numpy(Xte)).argmax(1).numpy()
acc, f1 = report("student (distilled) fp32", yte, pred)
torch.save(stu.state_dict(), "models/student_distilled.pt")
export_onnx(stu, "models/student_distilled_fp32.onnx", torch.from_numpy(Xte[:1]))
import onnxruntime as ort
s = ort.InferenceSession("models/student_distilled_fp32.onnx", providers=["CPUExecutionProvider"])
x1 = Xte[:1]
log_row(dict(variant="student_distilled_fp32_ort", accuracy=acc, macro_f1=f1,
             size_kb=os.path.getsize("models/student_distilled_fp32.onnx") / 1024, latency_us=time_fn(lambda: s.run(None, {"x": x1}))))
