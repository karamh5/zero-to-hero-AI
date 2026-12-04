"""YOUR OWN quantizer, written in plain NumPy, to cross-check the toolchains.
Folds BatchNorm into the convs, quantizes weights to int8 (per-tensor symmetric) and every layer's activations to uint8,
then compares its predictions with FP32 and with the ONNX Runtime PTQ model."""
import sys, numpy as np, torch, onnxruntime as ort
WBITS = int(sys.argv[1]) if len(sys.argv) > 1 else 8      # python my_quantizer.py 4  -> 4-bit weights
from common import load, report, log_row, DEPLOY_STUDENT
import models

# Optional second argument overrides which checkpoint to quantize, e.g.
#   python my_quantizer.py 4 student_distilled
# Used to report BOTH students at 4-bit: the deployed one wins at 8-bit, but the distilled one is
# far more robust at 4-bit because distillation found a flatter minimum. See docs/Punch-Reader.md.
CKPT = sys.argv[2] if len(sys.argv) > 2 else DEPLOY_STUDENT

Xtr, _ = load("train"); Xte, yte = load("test")
net = models.student(); net.load_state_dict(torch.load(f"models/{CKPT}.pt")); net.eval()
sd = {k: v.numpy() for k, v in net.state_dict().items()}


def fold(i):   # conv at features.{3i}, bn at features.{3i+1}
    w, b = sd[f"features.{3*i}.weight"], sd[f"features.{3*i}.bias"]
    g, be, m, v = (sd[f"features.{3*i+1}.{k}"] for k in ["weight", "bias", "running_mean", "running_var"])
    s = g / np.sqrt(v + 1e-5)
    return w * s[:, None, None], (b - m) * s + be


layers = [fold(i) for i in range(len(net.features) // 3)]
fcw, fcb = sd["fc.weight"], sd["fc.bias"]


def conv1d(x, w, b):     # x (B, Cin, T), same padding, kernel 3
    xp = np.pad(x, ((0, 0), (0, 0), (1, 1)))
    return sum(np.einsum("bct,oc->bot", xp[:, :, k:k + x.shape[2]], w[:, :, k]) for k in range(3)) + b[None, :, None]


def qw(w):               # per-tensor symmetric, WBITS bits (8 = int8, 4 = int4)
    hi = 2 ** (WBITS - 1) - 1
    s = np.abs(w).max() / hi
    return np.clip(np.round(w / s), -hi - 1, hi) * s


def qa(x, lo, hi):       # uint8 fake-quant with a calibrated range
    s = max(hi - lo, 1e-8) / 255.0; zp = np.round(-lo / s)
    return (np.clip(np.round(x / s) + zp, 0, 255) - zp) * s


def forward(x, ranges=None, quant=False):
    rec = []
    def Q(t, k):
        if ranges is None: rec.append((t.min(), t.max())); return t
        return qa(t, *ranges[k]) if quant else t
    h = Q(x, 0)
    for j, (w, b) in enumerate(layers):
        h = np.maximum(conv1d(h, qw(w) if quant else w, b), 0); h = Q(h, j + 1)
    h = h.mean(axis=2); h = Q(h, len(layers) + 1)
    return h @ (qw(fcw) if quant else fcw).T + fcb, rec


_, rec = forward(Xtr[:500])                                  # calibration pass: min/max of every tensor
ranges = [(min(0, lo), hi) for lo, hi in rec]
fp = forward(Xte)[0].argmax(1)
own = forward(Xte, ranges, True)[0].argmax(1)
acc, f1 = report(f"own NumPy quantizer (weights int{WBITS}, activations uint8)", yte, own)
print(f"agreement with FP32: {(own == fp).mean():.3f}")
try:
    s = ort.InferenceSession(f"models/{CKPT}_ptq_int8.onnx", providers=["CPUExecutionProvider"])
    o = np.concatenate([s.run(None, {"x": Xte[i:i + 1]})[0].argmax(1) for i in range(len(Xte))])
    print(f"agreement with ONNX Runtime PTQ int8: {(own == o).mean():.3f}")
except Exception as e:
    print("skipped ORT comparison:", e)
log_row(dict(variant=f"{CKPT}_own_numpy_w{WBITS}a8", accuracy=acc, macro_f1=f1, size_kb=0, latency_us=0))
