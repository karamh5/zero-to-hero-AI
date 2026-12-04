"""Firewall bypass for the Pi -> laptop link. Runs ON THE LAPTOP.

WHY THIS EXISTS
---------------
Windows Firewall on this machine carries a Block rule for the Unity Editor covering the Private
and Public profiles, and no Allow rule for either. Changing that needs an administrator, and a
locked-down demo machine may not allow it at all. The result is that the Pi's UDP packets reach
the laptop and are discarded before Unity ever sees them.

But the block is PER APPLICATION, not per port: `python.exe` receives the same packets fine
(measured - 95/95 arrived while Unity got none). And traffic a machine sends to itself over
127.0.0.1 never passes through the firewall at all.

So this relay sits in the middle:

    Pi  --UDP 5105-->  this script (python.exe, allowed)  --UDP 127.0.0.1:5005-->  Unity

Unity keeps listening on 5005 exactly as before and needs no change. The Pi just sends to a
different port (`pi_main.py --port-out 5105`).

The reverse direction (Unity -> Pi, port 5006) is an OUTBOUND connection, which the firewall
permits, so it needs no relay.

    python udp_relay.py                 # defaults: listen 5105, forward to 127.0.0.1:5005
    python udp_relay.py --listen 5105 --to-port 5005
"""
import argparse, socket, time

ap = argparse.ArgumentParser()
ap.add_argument("--listen", type=int, default=5105, help="port the Pi sends to")
ap.add_argument("--to-host", default="127.0.0.1", help="where Unity is listening")
ap.add_argument("--to-port", type=int, default=5005, help="port Unity listens on")
ap.add_argument("--quiet", action="store_true")
a = ap.parse_args()

rx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
rx.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
rx.bind(("0.0.0.0", a.listen))
rx.settimeout(1.0)
tx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)

print(f"relay up: Pi -> 0.0.0.0:{a.listen}  ==>  {a.to_host}:{a.to_port} (Unity)")
print("leave this window open while you play.  Ctrl+C to stop.")

n = 0
last_report = time.time()
first_from = None
while True:
    try:
        data, addr = rx.recvfrom(8192)
    except socket.timeout:
        if not a.quiet and time.time() - last_report > 5.0:
            print(f"  ... {n} packets relayed" + ("" if n else "   (nothing arriving yet - is pi_main running?)"))
            last_report = time.time()
        continue
    except KeyboardInterrupt:
        break
    if first_from is None:
        first_from = addr[0]
        print(f"  first packet from {first_from} - the Pi is talking to us")
    tx.sendto(data, (a.to_host, a.to_port))
    n += 1
    if not a.quiet and time.time() - last_report > 5.0:
        print(f"  ... {n} packets relayed")
        last_report = time.time()
print(f"relay stopped after {n} packets")
