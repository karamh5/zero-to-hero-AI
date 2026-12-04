"""Runs ON THE PI, launched over SSH by view_pi.py on the laptop.

pi_main.py --stream-view writes the latest annotated camera frame to /dev/shm/sbx_view.jpg
(a RAM disk, so this costs no SD-card wear). This reads that file and writes each frame to
stdout as [4-byte big-endian length][JPEG bytes]. SSH carries stdout to the laptop.

Same reasoning as pi_bridge.py: SSH is an outbound connection from the laptop, so it works
regardless of Windows Firewall and needs no admin rights.
"""
import argparse, os, sys, time

ap = argparse.ArgumentParser()
ap.add_argument("--path", default="/dev/shm/sbx_view.jpg")
ap.add_argument("--fps", type=float, default=12.0)
a = ap.parse_args()

out = sys.stdout.buffer
period = 1.0 / max(a.fps, 1.0)
last_mtime = 0.0
waited = 0.0

while True:
    try:
        st = os.stat(a.path)
    except FileNotFoundError:
        time.sleep(0.2); waited += 0.2
        if waited > 10.0:
            sys.stderr.write("no frames yet - is pi_main.py running with --stream-view?\n")
            sys.stderr.flush(); waited = 0.0
        continue
    if st.st_mtime <= last_mtime:
        time.sleep(period * 0.3)
        continue
    last_mtime = st.st_mtime
    try:
        with open(a.path, "rb") as fh:
            data = fh.read()
    except OSError:
        continue
    if not data or data[:2] != b"\xff\xd8":      # not a complete JPEG yet
        continue
    out.write(len(data).to_bytes(4, "big"))
    out.write(data)
    out.flush()
    time.sleep(period)
