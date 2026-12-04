"""Punches per minute and punch mix per session from workout_log_*.csv (columns t, move). Move 5..12 = punch types."""
import csv, glob, sys, collections
N = {5: "jab", 6: "cross", 7: "lead hook", 8: "rear hook", 9: "lead upper", 10: "rear upper", 11: "body jab", 12: "body cross"}
for f in sorted(glob.glob(sys.argv[1] if len(sys.argv) > 1 else "workout_log_*.csv")):
    r = list(csv.DictReader(open(f)))
    if len(r) < 2: print(f"| {f} | {len(r)} | | |"); continue
    t = [float(x["t"]) for x in r]; mins = max((t[-1] - t[0]) / 60, 1e-9); c = collections.Counter(int(x["move"]) for x in r)
    print(f"| {f.split('workout_log_')[-1][:-4]} | {len(r)} | {len(r)/mins:.1f} | " + ", ".join(f"{N.get(k,k)} {v}" for k, v in c.most_common()) + " |")
