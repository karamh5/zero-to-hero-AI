"""Turn data/raw/*.npz into data/dataset.npz (windows of 8 frames at exactly --target-fps).
Train/test split is BY SESSION (never by frame): the highest-numbered session of each label is the test set.

  python build_dataset.py                    # resample to 10 FPS (the Pi's decision rate)
  python build_dataset.py --target-fps 8.3   # if the Pi turns out to be slower

Why resample instead of keeping every Nth frame: the recording FPS is whatever your webcam and
MediaPipe managed on the day (Karam's was 24.8, not the 30 the old fixed STRIDE=3 assumed). A fixed
stride therefore produced windows covering 0.96 s instead of 0.8 s - a 20% time stretch versus what
the Pi sees at inference, which quietly costs accuracy. record.py saves the real timestamp of every
frame, so we interpolate onto an exact target-FPS grid and the window always covers T/target_fps
seconds, no matter how the camera behaved."""
import argparse, glob, os, collections
import numpy as np
from scipy.signal import find_peaks
from features import CLASSES, T, window_features, wrist_speed

ap = argparse.ArgumentParser()
ap.add_argument("--target-fps", type=float, default=10.0,
                help="decisions per second to resample to. MUST match the Pi's real pose rate.")
ap.add_argument("--phases", type=int, default=3,
                help="sub-frame offsets per recording. 3 = 3x the windows from the same data.")
A = ap.parse_args()

PEAK_AT = 4         # the fastest frame of a punch sits at index 4 of the 8-frame window


def ffill(f):
    f = f.copy()
    for i in range(len(f)):
        if np.isnan(f[i]).any():
            f[i] = f[i - 1] if i > 0 else 0.0
    return f


def resample(frames, t, target_fps, phase, n_phases):
    """frames (N, 18) sampled at the irregular times t (seconds) -> (M, 18) on an even
    target_fps grid. `phase` shifts the grid by a fraction of one output step, so several
    phases give several independent views of the same recording."""
    step = 1.0 / target_fps
    t0 = float(t[0]) + phase * step / n_phases
    t1 = float(t[-1])
    if t1 - t0 < (T + 1) * step:
        return np.zeros((0, frames.shape[1]), dtype=np.float32)
    grid = np.arange(t0, t1, step)
    out = np.empty((len(grid), frames.shape[1]), dtype=np.float32)
    for c in range(frames.shape[1]):
        out[:, c] = np.interp(grid, t, frames[:, c])
    return out


files = sorted(glob.glob("data/raw/*.npz"))
if not files:
    raise SystemExit("No recordings in data/raw. Run record.py first (see START_HERE.md step 3), and make sure "
                     "you are running this from the 'pose' folder - these paths are relative.")
def ids_from(fp):
    """Session and label for a recording, taken from the FILENAME, which record.py builds from the
    same arguments it stores inside. If the two disagree the file has been renamed or re-saved, so we
    trust the filename and say so loudly - a silent mismatch puts a recording in the wrong train/test
    split, which inflates the test score without any visible error."""
    stem = os.path.basename(fp)[:-4]
    d = np.load(fp, allow_pickle=True)          # our own recordings from record.py, not external data
    s_file, l_file = stem.split("_", 1)
    s_in, l_in = str(d["session"]), str(d["label"])
    if (s_in, l_in) != (s_file, l_file):
        print(f"WARNING {stem}.npz: stored session/label is '{s_in}/{l_in}' but the filename says "
              f"'{s_file}/{l_file}'. Using the filename.")
    if l_file not in CLASSES:
        raise SystemExit(f"{stem}.npz: '{l_file}' is not one of the 7 classes {CLASSES}. Rename or delete it.")
    return s_file, l_file


by_label = collections.defaultdict(list)
for fp in files:
    s, l = ids_from(fp)
    by_label[l].append((s, fp))

missing = [c for c in CLASSES if c not in by_label]
if missing:
    raise SystemExit(f"No recordings at all for: {', '.join(missing)}. "
                     "Every one of the 7 classes needs at least one session, or the model cannot learn it.")
singles = [c for c, v in by_label.items() if len(v) < 2]
if singles:
    print(f"NOTE: only one session exists for {', '.join(singles)} - those classes get NO test windows "
          "(the split is by session, so a single session has to go in train).")

all_sessions = sorted({s for v in by_label.values() for s, _ in v})
test_sessions = {sorted(v)[-1][0] for v in by_label.values() if len(v) >= 2}
print("sessions found:", ", ".join(all_sessions))
print("TEST session(s) (held out, never trained on):", ", ".join(sorted(test_sessions)) or "none")
print("TRAIN session(s):", ", ".join(s for s in all_sessions if s not in test_sessions))

# ---------- pass 1: resample everything and measure each recording's wrist speed ----------
# PUNCH DETECTOR. A punch is a peak in wrist speed. The bar used to be 0.4 * percentile(speed, 97),
# computed per file, and that is fragile: one unusually fast motion raises the 97th percentile, raises
# the bar, and real punches then fall below it. On Karam's data the same punch type got bars of
# 0.657 / 1.144 / 1.738 across s01/s02/s03 - a 2.6x spread caused by the rule, not by the punching.
#
# MEDIAN_K * median(speed) is used instead. The median is barely moved by a few fast frames, so the
# bar tracks the session rather than its outliers. Measured over all 18 punch recordings, the
# detection rate per session for the same punch varies by at most 1.15x (was up to 1.96x), and every
# class lands at 0.78-0.93 punches/second against the ~0.67 Karam actually threw. Session-to-session
# consistency is the property that matters here, because sessions ARE the train/test split: a detector
# that behaves differently on the test session biases the score.
MEDIAN_K = 1.5

prepared = []        # (session, label, cls, resampled_frames, smoothed_speed_or_None)
speed_pool = collections.defaultdict(list)
for fp in files:
    d = np.load(fp, allow_pickle=True)
    session, label = ids_from(fp)
    cls = CLASSES.index(label)
    full = ffill(d["frames"])
    t_raw = np.asarray(d["t"], dtype=np.float64)
    if len(t_raw) != len(full):
        raise SystemExit(f"{fp}: {len(full)} frames but {len(t_raw)} timestamps - recording is corrupt, re-record it")
    for off in range(A.phases):                     # phase offsets = more windows from the same session
        f = resample(full, t_raw, A.target_fps, off, A.phases)
        if len(f) < T + 2:
            continue
        if label == "guard":
            prepared.append((session, label, cls, f, None))
        else:
            sp = np.convolve(wrist_speed(f), np.ones(3) / 3, mode="same")
            prepared.append((session, label, cls, f, sp))
            speed_pool[label].append(sp)

# ---------- pass 2: cut the windows ----------
X, y, sess, thrs = [], [], [], []
rate = collections.defaultdict(lambda: [0, 0.0])    # label -> [peaks, seconds], for the sanity check
for session, label, cls, f, sp in prepared:
    if sp is None:                                  # guard: no punch to find, sample it evenly
        for s in range(0, len(f) - T, 2):
            X.append(window_features(f[s:s + T])); y.append(cls); sess.append(session)
    else:
        thr = float(MEDIAN_K * np.median(sp)); thrs.append(thr)
        peaks, _ = find_peaks(sp, height=thr, distance=3)
        rate[label][0] += len(peaks); rate[label][1] += len(sp) / A.target_fps
        for p in peaks:
            s = p - PEAK_AT
            if s < 0 or s + T > len(f):
                continue
            X.append(window_features(f[s:s + T])); y.append(cls); sess.append(session)

print(f"\npunch detector: {MEDIAN_K} x median wrist speed, per recording")
print("  (you threw roughly one punch per 1.5 s, so ~0.67/s is the number to compare against)")
for label in CLASSES:
    if label in rate:
        n, secs = rate[label]
        print(f"  {label:11s} {n / max(secs, 1e-6):.2f} punches/s detected")

if not X:
    raise SystemExit("No windows were built. Either data/raw is empty, or every recording was too short "
                     f"({(T + 1) / A.target_fps:.1f} s minimum at {A.target_fps} FPS).")

X = np.array(X, dtype=np.float32); y = np.array(y, dtype=np.int64); sess = np.array(sess)
is_test = np.isin(sess, list(test_sessions))
os.makedirs("data", exist_ok=True)
np.savez("data/dataset.npz", X=X, y=y, session=sess, is_test=is_test)
print(f"\nresampled to {A.target_fps} FPS, {A.phases} phases -> window covers {T / A.target_fps:.2f} s")
print(f"window shape: {X.shape[1]} frames x {X.shape[2]} features, {len(CLASSES)} classes")
print("windows:", len(X), " train:", int((~is_test).sum()), " test:", int(is_test.sum()))

MIN_TRAIN, MIN_TEST = 100, 30
short = []
print(f"\n{'class':12s}{'train':>7}{'test':>7}   target: >={MIN_TRAIN} train, >={MIN_TEST} test")
for c, name in enumerate(CLASSES):
    ntr = int(((y == c) & ~is_test).sum()); nte = int(((y == c) & is_test).sum())
    flag = ""
    if ntr < MIN_TRAIN: flag += "  <- TRAIN SHORT"
    if nte < MIN_TEST: flag += "  <- TEST SHORT"
    if flag: short.append(name)
    print(f"  {name:10s}{ntr:7d}{nte:7d}{flag}")
if short:
    print(f"\nWARNING: {len(short)} class(es) under target: {', '.join(short)}")
    print("  Accuracy on a thin class is unreliable - one window either way moves it by several percent.")
    print("  Fix by recording MORE of just those classes with a NEW session id, then re-run this script.")
else:
    print("\nAll classes meet the targets.")

thr = float(np.mean(thrs)) if thrs else 0.25
open("data/speed_thr.txt", "w").write(f"{thr:.3f}")
print(f"\nmean punch-speed threshold {thr:.3f} (saved to data/speed_thr.txt; pi_main.py --speed-thr uses it)")
