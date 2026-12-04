"""Run ON THE PI. Measures pose time and classifier time separately, plus FPS and CPU use.
python benchmark_pose.py --model models/student_distilled_ptq_int8.onnx --frames 300"""
import argparse, time, json
import cv2, numpy as np, mediapipe as mp, onnxruntime as ort
try:
    import psutil
except ImportError:
    psutil = None
from features import normalize_frame, window_features, T

ap = argparse.ArgumentParser(); ap.add_argument("--model", required=True); ap.add_argument("--frames", type=int, default=300)
ap.add_argument("--complexity", type=int, default=1); ap.add_argument("--cam", type=int, default=0)
a = ap.parse_args()
cap = cv2.VideoCapture(a.cam); cap.set(3, 640); cap.set(4, 480)
pose = mp.solutions.pose.Pose(model_complexity=a.complexity)
sess = ort.InferenceSession(a.model, providers=["CPUExecutionProvider"]); name = sess.get_inputs()[0].name
buf, tp, tc, tf_ = [], [], [], []
if psutil: psutil.cpu_percent(None)
t_all = time.perf_counter()
for _ in range(a.frames):
    t0 = time.perf_counter(); ok, img = cap.read()
    if not ok: break
    t1 = time.perf_counter(); r = pose.process(cv2.cvtColor(img, cv2.COLOR_BGR2RGB)); t2 = time.perf_counter()
    if r.pose_landmarks:
        buf.append(normalize_frame(np.array([[l.x, l.y] for l in r.pose_landmarks.landmark]))); buf = buf[-T:]
    if len(buf) == T:
        x = window_features(np.array(buf)).T[None].astype(np.float32)
        t3 = time.perf_counter(); sess.run(None, {name: x}); t4 = time.perf_counter(); tc.append(t4 - t3)
    tp.append(t2 - t1); tf_.append(t2 - t0)
dur = time.perf_counter() - t_all
out = dict(fps=len(tp) / dur, pose_ms=1000 * float(np.mean(tp)), classifier_ms=1000 * float(np.mean(tc)) if tc else None,
           capture_plus_pose_ms=1000 * float(np.mean(tf_)), cpu_util_percent=psutil.cpu_percent(None) if psutil else None)
print(json.dumps(out, indent=2)); json.dump(out, open("benchmark_pose.json", "w"), indent=2)
print("ENERGY ESTIMATE (software): energy_per_inference_J = (P_idle + (P_full - P_idle) * cpu_util) * latency_s")
