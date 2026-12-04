"""OPTIONAL pretraining data. Turns BoxingVI video clips into the same 8-frame windows as your own recordings.
python boxingvi_extract.py --root "C:\\path\\to\\BoxingVI"
Assumes one sub-folder per punch class whose name contains: jab, cross, lead hook, rear hook, lead uppercut, rear uppercut.
If your download is organised differently (CSV labels, etc.), change label_of() below."""
import argparse, glob, os
import cv2, numpy as np, mediapipe as mp
from scipy.signal import find_peaks
from features import CLASSES, T, normalize_frame, window_features, wrist_speed

ap = argparse.ArgumentParser(); ap.add_argument("--root", required=True); ap.add_argument("--complexity", type=int, default=1)
ap.add_argument("--max-per-class", type=int, default=600)
a = ap.parse_args()
NAMES = {"jab": "jab", "cross": "cross", "lead_hook": "lead_hook", "rear_hook": "rear_hook",
         "lead_upper": "lead_upper", "rear_upper": "rear_upper"}


def label_of(path):
    p = path.lower().replace(" ", "_").replace("-", "_")
    for key in ["lead_hook", "rear_hook", "lead_upper", "rear_upper", "cross", "jab"]:   # most specific first
        if key in p: return CLASSES.index(NAMES[key])
    return None


pose = mp.solutions.pose.Pose(model_complexity=a.complexity, static_image_mode=False)
X, y, count = [], [], {}
for fp in sorted(glob.glob(os.path.join(a.root, "**", "*.mp4"), recursive=True)):
    c = label_of(os.path.relpath(fp, a.root))
    if c is None or count.get(c, 0) >= a.max_per_class: continue
    cap = cv2.VideoCapture(fp); fps = cap.get(cv2.CAP_PROP_FPS) or 30.0
    stride = max(1, int(round(fps / 10.0)))                       # about 10 FPS, like the Pi
    frames, i = [], 0
    while True:
        ok, img = cap.read()
        if not ok: break
        if i % stride == 0:
            r = pose.process(cv2.cvtColor(img, cv2.COLOR_BGR2RGB))
            if r.pose_landmarks: frames.append(normalize_frame(np.array([[l.x, l.y] for l in r.pose_landmarks.landmark])))
        i += 1
    cap.release()
    if len(frames) < T: continue
    f = np.array(frames, dtype=np.float32); sp = wrist_speed(f)
    pk = int(np.argmax(sp)); s = int(np.clip(pk - 4, 0, len(f) - T))
    X.append(window_features(f[s:s + T])); y.append(c); count[c] = count.get(c, 0) + 1
os.makedirs("data", exist_ok=True)
np.savez("data/boxingvi.npz", X=np.array(X, dtype=np.float32), y=np.array(y, dtype=np.int64))
print("saved data/boxingvi.npz", len(X), {CLASSES[k]: v for k, v in count.items()})
