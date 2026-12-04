"""Runs ON THE LAPTOP. Carries the Pi's punch messages home over SSH, then hands them to Unity
on loopback - which no firewall inspects.

    Pi: pi_main -> 127.0.0.1:5105 -> pi_bridge.py -> stdout
          |
          |  SSH (an OUTBOUND connection from the laptop, always permitted)
          v
    Laptop: this script -> UDP 127.0.0.1:5005 -> Unity's PiLink

Unity's replies (the 24-number game state, port 5006) go the normal way: that is an outbound
send from Unity, which the firewall allows, so it needs no bridge.

    python ssh_bridge.py --host karamh5@karamh5.local
"""
import argparse, socket, subprocess, sys, threading, time

ap = argparse.ArgumentParser()
ap.add_argument("--host", default="karamh5@karamh5.local")
ap.add_argument("--remote-dir", default="~/shadowbox/pi")
ap.add_argument("--venv", default="~/shadowbox/.venv311/bin/python")
ap.add_argument("--pi-port", type=int, default=5105, help="loopback port on the Pi")
ap.add_argument("--to-port", type=int, default=5005, help="port Unity listens on")
a = ap.parse_args()

cmd = ["ssh", "-o", "BatchMode=yes", "-o", "ServerAliveInterval=5", a.host,
       f"cd {a.remote_dir} && {a.venv} -u pi_bridge.py --listen {a.pi_port}"]
print("starting SSH bridge:", " ".join(cmd[-1:]))
p = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, bufsize=0)

tx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
n = 0
t0 = time.time()


def drain_err():
    for line in iter(p.stderr.readline, b""):
        txt = line.decode("utf-8", "replace").rstrip()
        if txt:
            print("  [pi]", txt)


threading.Thread(target=drain_err, daemon=True).start()


def read_exactly(k):
    buf = b""
    while len(buf) < k:
        chunk = p.stdout.read(k - len(buf))
        if not chunk:
            return None
        buf += chunk
    return buf


print(f"bridge up. forwarding to 127.0.0.1:{a.to_port} (Unity). Ctrl+C to stop.")
last = time.time()
try:
    while True:
        head = read_exactly(2)
        if head is None:
            print("SSH stream closed (did pi_bridge.py exit?)")
            break
        payload = read_exactly(int.from_bytes(head, "big"))
        if payload is None:
            break
        tx.sendto(payload, ("127.0.0.1", a.to_port))
        n += 1
        if time.time() - last > 5.0:
            print(f"  ... {n} packets forwarded ({n / max(time.time() - t0, 1e-9):.1f}/s)")
            last = time.time()
except KeyboardInterrupt:
    pass
finally:
    p.terminate()
print(f"bridge stopped after {n} packets")
