"""Post-training INT8 quantization with ONNX Runtime (QDQ format), calibrated on training windows."""
import os, numpy as np, onnxruntime as ort
from onnxruntime.quantization import quantize_static, CalibrationDataReader, QuantFormat, QuantType
from common import load, report, log_row, time_fn, DEPLOY_STUDENT

Xtr, _ = load("train"); Xte, yte = load("test")


class Reader(CalibrationDataReader):
    def __init__(self):
        rng = np.random.default_rng(0); self.it = iter(Xtr[rng.choice(len(Xtr), min(300, len(Xtr)), replace=False)])
    def get_next(self):
        x = next(self.it, None)
        return None if x is None else {"x": x[None]}


for name in [DEPLOY_STUDENT, "teacher"]:
    src, dst = f"models/{name}_fp32.onnx", f"models/{name}_ptq_int8.onnx"
    quantize_static(src, dst, Reader(), quant_format=QuantFormat.QDQ,
                    activation_type=QuantType.QUInt8, weight_type=QuantType.QInt8)
    s = ort.InferenceSession(dst, providers=["CPUExecutionProvider"])
    pred = np.concatenate([s.run(None, {"x": Xte[i:i + 1]})[0].argmax(1) for i in range(len(Xte))])
    acc, f1 = report(f"{name} PTQ int8 (ORT)", yte, pred)
    x1 = Xte[:1]
    log_row(dict(variant=f"{name}_ptq_int8_ort", accuracy=acc, macro_f1=f1,
                 size_kb=os.path.getsize(dst) / 1024, latency_us=time_fn(lambda: s.run(None, {"x": x1}))))
