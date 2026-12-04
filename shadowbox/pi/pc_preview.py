"""Runs ON THE LAPTOP. Opens a window showing exactly what the Pi's camera sees, with the
skeleton it found and the numbers behind every decision.

    python pc_preview.py

A window appears titled "SHADOWBOX - what the Pi sees". Press q to close it.

The Pi must be running main.py with --stream-view.

Reading the overlay:
  move:              what is being sent to the game right now
  PUNCH:             the punch it just detected (stays up ~1.5 s)
  peak speed         how fast your wrist moved vs the threshold needed to count as a punch
  peak at frame      a punch only counts if its fastest moment lands near the middle of the window
  head lean          how far your head is off-centre vs the threshold that triggers a dodge
  best class         the punch the model thinks it saw, and how confident it is
  game distance      above 0.19 means you are out of punching range

If a punch does not register, this tells you WHICH check it failed.
"""
import argparse, subprocess, sys, threading
import numpy as np
import cv2

ap = argparse.ArgumentParser()
ap.add_argument("--host", default="karamh5@karamh5.local")
ap.add_argument("--remote-dir", default="~/shadowbox/pi")
ap.add_argument("--venv", default="~/shadowbox/.venv311/bin/python")
ap.add_argument("--fps", type=float, default=12.0)
a = ap.parse_args()

cmd = ["ssh", "-o", "BatchMode=yes", "-o", "ServerAliveInterval=5", a.host,
       f"cd {a.remote_dir} && {a.venv} -u pi_preview.py --fps {a.fps}"]
p = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, bufsize=0)


def drain_err():
    for line in iter(p.stderr.readline, b""):
        t = line.decode("utf-8", "replace").rstrip()
        if t:
            print("  [pi]", t)


threading.Thread(target=drain_err, daemon=True).start()


def read_exactly(k):
    buf = b""
    while len(buf) < k:
        chunk = p.stdout.read(k - len(buf))
        if not chunk:
            return None
        buf += chunk
    return buf


print("connecting to the Pi camera stream ... (press q in the window to quit)")
win = "SHADOWBOX - what the Pi sees"
cv2.namedWindow(win, cv2.WINDOW_NORMAL)
cv2.resizeWindow(win, 960, 720)
n = 0
try:
    while True:
        head = read_exactly(4)
        if head is None:
            print("stream ended (is main running with --stream-view?)")
            break
        payload = read_exactly(int.from_bytes(head, "big"))
        if payload is None:
            break
        img = cv2.imdecode(np.frombuffer(payload, dtype=np.uint8), cv2.IMREAD_COLOR)
        if img is None:
            continue
        n += 1
        cv2.imshow(win, img)
        if cv2.waitKey(1) & 0xFF == ord("q"):
            break
except KeyboardInterrupt:
    pass
finally:
    p.terminate()
    cv2.destroyAllWindows()
print(f"viewer closed after {n} frames")
