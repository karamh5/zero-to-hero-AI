"""Distil the PPO teacher into a tiny MLP (behaviour cloning on the teacher's actions), then quantize it:
fp32 ONNX, PTQ int8 (ONNX Runtime) and QAT int8. Prints how often each one picks the same move as the teacher."""
import os, csv, time, numpy as np, torch, torch.nn as nn, torch.nn.functional as F
import torch.ao.quantization as tq
from torch.ao.quantization import QConfig, FakeQuantize, MovingAverageMinMaxObserver
import onnxruntime as ort
from onnxruntime.quantization import quantize_static, CalibrationDataReader, QuantFormat, QuantType

torch.manual_seed(0)
d = np.load("data/policy_data.npz"); X, A = d["X"], d["a"]
n = len(X); idx = np.random.default_rng(0).permutation(n); tr, va = idx[: int(.85 * n)], idx[int(.85 * n):]
Xt, At, Xv, Av = torch.from_numpy(X[tr]), torch.from_numpy(A[tr]), torch.from_numpy(X[va]), A[va]
os.makedirs("models", exist_ok=True); os.makedirs("results", exist_ok=True)


class MLP(nn.Module):
    def __init__(s, h=64):
        super().__init__(); s.l1, s.l2, s.l3 = nn.Linear(24, h), nn.Linear(h, h), nn.Linear(h, 16); s.r1, s.r2 = nn.ReLU(), nn.ReLU()
        s.quant, s.dequant = tq.QuantStub(), tq.DeQuantStub()
    def forward(s, x): return s.dequant(s.l3(s.r2(s.l2(s.r1(s.l1(s.quant(x)))))))


def export(m, path):
    m.eval()
    try: torch.onnx.export(m, Xv[:1], path, input_names=["x"], output_names=["logits"], opset_version=13, dynamo=False)
    except TypeError: torch.onnx.export(m, Xv[:1], path, input_names=["x"], output_names=["logits"], opset_version=13)


def train(m, epochs, lr):
    opt = torch.optim.Adam(m.parameters(), lr=lr)
    for ep in range(epochs):
        m.train(); perm = torch.randperm(len(Xt))
        for i in range(0, len(Xt), 256):
            b = perm[i:i + 256]; loss = F.cross_entropy(m(Xt[b]), At[b]); opt.zero_grad(); loss.backward(); opt.step()
        if ep % 10 == 0: print(f"  epoch {ep} loss {loss.item():.3f}")


def agree(path):
    s = ort.InferenceSession(path, providers=["CPUExecutionProvider"])
    pred = np.concatenate([s.run(None, {"x": X[va][i:i + 1]})[0].argmax(1) for i in range(len(va))])
    x1 = X[va][:1]; t = time.perf_counter()
    for _ in range(2000): s.run(None, {"x": x1})
    return float((pred == Av).mean()), (time.perf_counter() - t) / 2000 * 1e6


rows = []
m = MLP(); train(m, 60, 1e-3); torch.save(m.state_dict(), "models/policy_student.pt")
export(m, "models/policy_fp32.onnx"); a, l = agree("models/policy_fp32.onnx"); rows.append(("fp32", a, l, "models/policy_fp32.onnx"))


class R(CalibrationDataReader):
    def __init__(s): s.it = iter(X[tr][:: max(1, len(tr) // 400)])
    def get_next(s): x = next(s.it, None); return None if x is None else {"x": x[None]}


quantize_static("models/policy_fp32.onnx", "models/policy_ptq_int8.onnx", R(), quant_format=QuantFormat.QDQ,
                activation_type=QuantType.QUInt8, weight_type=QuantType.QInt8)
a, l = agree("models/policy_ptq_int8.onnx"); rows.append(("ptq_int8", a, l, "models/policy_ptq_int8.onnx"))

q = MLP(); q.load_state_dict(torch.load("models/policy_student.pt")); q.train()
tq.fuse_modules_qat(q, [["l1", "r1"], ["l2", "r2"]], inplace=True)
q.qconfig = QConfig(activation=FakeQuantize.with_args(observer=MovingAverageMinMaxObserver, quant_min=0, quant_max=255, dtype=torch.quint8, qscheme=torch.per_tensor_affine),
                    weight=FakeQuantize.with_args(observer=MovingAverageMinMaxObserver, quant_min=-128, quant_max=127, dtype=torch.qint8, qscheme=torch.per_tensor_symmetric))
tq.prepare_qat(q, inplace=True); train(q, 20, 3e-4); q.eval(); q.apply(tq.disable_observer)
export(q, "models/policy_qat_int8.onnx"); a, l = agree("models/policy_qat_int8.onnx"); rows.append(("qat_int8", a, l, "models/policy_qat_int8.onnx"))

with open("results/policy_quant.csv", "w", newline="") as f:
    w = csv.writer(f); w.writerow(["variant", "agreement_with_teacher", "latency_us_this_machine", "size_kb"])
    for v, a, l, p in rows:
        w.writerow([v, f"{a:.3f}", f"{l:.1f}", f"{os.path.getsize(p)/1024:.1f}"]); print(f"{v:9s} agreement {a:.3f}  {l:.1f} us  {os.path.getsize(p)/1024:.1f} KB")
