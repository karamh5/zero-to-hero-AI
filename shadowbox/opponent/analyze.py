"""Small helpers for the results.
  python analyze.py rtt  ../SHADOWBOX/rtt_log.csv
  python analyze.py human ../SHADOWBOX/match_log.csv pi_opponent_log_human_fb_on.csv pi_opponent_log_human_fb_off.csv
  python analyze.py workout workout_log_demo.csv"""
import sys, csv, collections, numpy as np

cmd = sys.argv[1]
if cmd == "rtt":
    r = np.array([float(x["rtt_ms"]) for x in csv.DictReader(open(sys.argv[2]))])
    print(f"{len(r)} round trips (laptop -> Pi policy -> laptop): median {np.median(r):.1f} ms, mean {r.mean():.1f}, 95th percentile {np.percentile(r, 95):.1f}, max {r.max():.1f}")
elif cmd == "human":      # match_log.csv columns: time, tag, a_health, b_health, a_landed, b_landed, result   (A = human/bot, B = the AI opponent)
    rows = collections.defaultdict(list)
    for line in open(sys.argv[2]):
        p = line.strip().split(",")
        if len(p) == 7: rows[p[1]].append([float(x) for x in p[2:]])
    for tag, v in rows.items():
        v = np.array(v); print(f"{tag:22s} rounds {len(v):3d} | human wins {np.mean(v[:, 4] > 0):.2f} | AI wins {np.mean(v[:, 4] < 0):.2f} | mean points (human health - AI health) {np.mean(v[:, 0] - v[:, 1]):+.1f} | hits landed by human {v[:, 2].mean():.1f}, by AI {v[:, 3].mean():.1f}")
    for fp in sys.argv[3:]:
        d = list(csv.DictReader(open(fp))); fired = np.mean([int(x["fired"]) for x in d]); fb = np.mean([int(x["used_fallback"]) for x in d])
        print(f"{fp}: {len(d)} decisions, monitor fired on {fired*100:.1f}% of them, fallback in control {fb*100:.1f}%")
elif cmd == "workout":
    t = np.array([float(x["t"]) for x in csv.DictReader(open(sys.argv[2]))]); mv = [int(x["move"]) for x in csv.DictReader(open(sys.argv[2]))]
    names = {5: "jab", 6: "cross", 7: "lead hook", 8: "rear hook", 9: "lead upper", 10: "rear upper", 11: "body jab", 12: "body cross"}
    dur = (t.max() - t.min()) / 60 if len(t) > 1 else 1
    print(f"{len(t)} punches in {dur:.1f} min = {len(t)/dur:.1f} punches/min"); 
    for m, c in collections.Counter(mv).most_common(): print(f"  {names.get(m, m):11s} {c:4d}  ({c/len(mv)*100:.0f}%)")
