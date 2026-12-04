"""Record one labelled session from the laptop webcam.
Example:  python record.py --label jab --session s01 --seconds 60
Do the punch over and over, about one every 1.5 s, resetting to your guard between punches."""
import argparse, os, time
import cv2, numpy as np
import mediapipe as mp
from features import CLASSES, normalize_frame

ap = argparse.ArgumentParser()
ap.add_argument("--label", required=True, choices=CLASSES)
ap.add_argument("--session", required=True, help="e.g. s01. Use a NEW id each time you record.")
ap.add_argument("--seconds", type=int, default=60)
ap.add_argument("--cam", type=int, default=0)
ap.add_argument("--complexity", type=int, default=1, help="MediaPipe model_complexity; MUST match the Pi setting")
a = ap.parse_args()

os.makedirs("data/raw", exist_ok=True)
cap = cv2.VideoCapture(a.cam, cv2.CAP_DSHOW)      # CAP_DSHOW is the reliable backend on Windows
cap.set(cv2.CAP_PROP_FRAME_WIDTH, 640); cap.set(cv2.CAP_PROP_FRAME_HEIGHT, 480); cap.set(cv2.CAP_PROP_FPS, 30)
pose = mp.solutions.pose.Pose(model_complexity=a.complexity, min_detection_confidence=0.5, min_tracking_confidence=0.5)
draw = mp.solutions.drawing_utils

rows, stamps, t_start, countdown = [], [], None, 5.0
t0 = time.time()
while True:
    ok, img = cap.read()
    if not ok:
        break
    now = time.time() - t0
    res = pose.process(cv2.cvtColor(img, cv2.COLOR_BGR2RGB))
    if res.pose_landmarks:
        draw.draw_landmarks(img, res.pose_landmarks, mp.solutions.pose.POSE_CONNECTIONS)
    if now < countdown:
        msg = f"GET READY {countdown - now:.0f}   ({a.label})"
    else:
        if t_start is None:
            t_start = now
        left = a.seconds - (now - t_start)
        msg = f"RECORDING {a.label}  {left:.0f}s left"
        if res.pose_landmarks:
            lm = np.array([[l.x, l.y] for l in res.pose_landmarks.landmark], dtype=np.float32)
            rows.append(normalize_frame(lm))
        else:
            rows.append(np.full(18, np.nan, dtype=np.float32))
        stamps.append(now - t_start)
        if left <= 0:
            break
    cv2.putText(img, msg, (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 0.9, (0, 255, 0), 2)
    cv2.imshow("record (q = abort)", img)
    if cv2.waitKey(1) & 0xFF == ord("q"):
        rows = []
        break
cap.release(); cv2.destroyAllWindows()

if rows:
    f = np.array(rows, dtype=np.float32)
    miss = float(np.isnan(f).any(axis=1).mean())
    out = f"data/raw/{a.session}_{a.label}.npz"
    np.savez(out, frames=f, t=np.array(stamps), label=a.label, session=a.session)
    fps = len(rows) / max(stamps[-1], 1e-6)
    print(f"saved {out}: {len(rows)} frames, {fps:.1f} FPS, {miss*100:.1f}% frames with no body found")
else:
    print("nothing saved")
