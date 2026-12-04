"""Runs ON THE PI, launched over SSH by ssh_bridge.py on the laptop.

Listens on the Pi's own loopback for the packets pi_main.py produces, and writes them to stdout
as [2-byte big-endian length][payload]. SSH carries stdout back to the laptop.

WHY: Windows Firewall on the laptop blocks INBOUND UDP for both Unity and python.exe on the
Private profile, and changing that needs an administrator. An SSH session is an OUTBOUND
connection from the laptop, which the firewall always permits - so sending the data back along
the SSH channel sidesteps the problem entirely, on any network profile, with no admin rights.
It also works unchanged on a locked-down demo network.

    pi_main.py --laptop 127.0.0.1 --port-out 5105     (Pi talks to its own loopback)
    pi_bridge.py --listen 5105                        (this; forwards loopback -> stdout -> SSH)
"""
import argparse, socket, sys

ap = argparse.ArgumentParser()
ap.add_argument("--listen", type=int, default=5105)
a = ap.parse_args()

s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
s.bind(("127.0.0.1", a.listen))

out = sys.stdout.buffer
while True:
    try:
        data, _ = s.recvfrom(8192)
    except KeyboardInterrupt:
        break
    if not data:
        continue
    out.write(len(data).to_bytes(2, "big"))
    out.write(data)
    out.flush()
