"""SECOND RUNTIME (course asks for TFLite or ExecuTorch). Run this in WSL/Ubuntu where you have TensorFlow.
Rebuilds the tiny student in Keras with the SAME weights (BatchNorm folded into the convs), checks it matches PyTorch,
then converts it to a full-integer INT8 .tflite file and measures accuracy + latency.
Needs: tensorflow, torch (CPU is fine), numpy, scikit-learn, and the models/ + data/ folders from the laptop."""
import os, numpy as np, torch, tensorflow as tf
from common import load, report, log_row, time_fn, DEPLOY_STUDENT
import models

Xtr, _ = load("train"); Xte, yte = load("test")
net = models.student(); net.load_state_dict(torch.load(f"models/{DEPLOY_STUDENT}.pt", map_location="cpu")); net.eval()
sd = {k: v.numpy() for k, v in net.state_dict().items()}


def fold(i):
    w, b = sd[f"features.{3*i}.weight"], sd[f"features.{3*i}.bias"]
    g, be, m, v = (sd[f"features.{3*i+1}.{k}"] for k in ["weight", "bias", "running_mean", "running_var"])
    s = g / np.sqrt(v + 1e-5)
    return (w * s[:, None, None]).transpose(2, 1, 0), (b - m) * s + be      # Keras kernel layout: (k, in, out)


inp = tf.keras.Input(shape=(8, 36))                                          # Keras is channels-last: (time, features)
h = inp
for i in range(len(net.features) // 3):
    k, b = fold(i)
    conv = tf.keras.layers.Conv1D(k.shape[2], 3, padding="same", activation="relu")
    h = conv(h); conv.set_weights([k, b])
h = tf.keras.layers.GlobalAveragePooling1D()(h)
fc = tf.keras.layers.Dense(sd["fc.weight"].shape[0]); out = fc(h); fc.set_weights([sd["fc.weight"].T, sd["fc.bias"]])
km = tf.keras.Model(inp, out)

xt = np.transpose(Xte, (0, 2, 1))                                            # (N, 8, 36)
err = np.abs(km(xt[:50]).numpy() - net(torch.from_numpy(Xte[:50])).detach().numpy()).max()
print(f"Keras vs PyTorch max difference: {err:.2e} (should be about 1e-5)")

def rep():
    for x in np.transpose(Xtr, (0, 2, 1))[::max(1, len(Xtr) // 300)][:300]:
        yield [x[None].astype(np.float32)]

conv = tf.lite.TFLiteConverter.from_keras_model(km)
conv.optimizations = [tf.lite.Optimize.DEFAULT]
conv.representative_dataset = rep
conv.target_spec.supported_ops = [tf.lite.OpsSet.TFLITE_BUILTINS_INT8]
conv.inference_input_type = tf.float32; conv.inference_output_type = tf.float32   # int8 inside, float at the edges
open(f"models/{DEPLOY_STUDENT}_int8.tflite", "wb").write(conv.convert())

it = tf.lite.Interpreter(model_path=f"models/{DEPLOY_STUDENT}_int8.tflite"); it.allocate_tensors()
i_in, i_out = it.get_input_details()[0]["index"], it.get_output_details()[0]["index"]
def run(x):
    it.set_tensor(i_in, x[None].astype(np.float32)); it.invoke(); return it.get_tensor(i_out)
pred = np.array([run(x).argmax() for x in xt])
acc, f1 = report("student int8 (TFLite)", yte, pred)
lat = time_fn(lambda: run(xt[0]), n=1000, warm=100)
log_row(dict(variant=f"{DEPLOY_STUDENT}_ptq_int8_tflite", accuracy=acc, macro_f1=f1, size_kb=os.path.getsize(f"models/{DEPLOY_STUDENT}_int8.tflite") / 1024, latency_us=lat))
