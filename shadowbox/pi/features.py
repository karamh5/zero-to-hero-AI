"""Shared by the laptop AND the Pi. Do not edit one copy without copying to the other."""
import numpy as np

# MediaPipe Pose landmark numbers
NOSE, L_SH, R_SH, L_EL, R_EL, L_WR, R_WR, L_HIP, R_HIP = 0, 11, 12, 13, 14, 15, 16, 23, 24
JOINTS = [NOSE, L_SH, R_SH, L_EL, R_EL, L_WR, R_WR, L_HIP, R_HIP]   # 9 joints
# position of each joint inside the 18-number frame vector = index_in_JOINTS * 2 (x), +1 (y)
IDX = {n: i for i, n in enumerate(["nose", "lsh", "rsh", "lel", "rel", "lwr", "rwr", "lhip", "rhip"])}

T = 8                 # frames per window; at ~10 FPS this is 0.8 s
N_POS = 18            # 9 joints x (x, y)
N_FEAT = 36           # 18 positions + 18 frame-to-frame velocities
CLASSES = ["guard", "jab", "cross", "lead_hook", "rear_hook", "lead_upper", "rear_upper"]
N_CLASSES = len(CLASSES)


def normalize_frame(lm_xy):
    """lm_xy: (33, >=2) MediaPipe landmarks (x, y in 0..1). Returns 18 numbers:
    joints centred on the middle of the shoulders, divided by shoulder width."""
    p = np.asarray(lm_xy, dtype=np.float32)[JOINTS, :2]
    centre = (p[1] + p[2]) / 2.0
    width = max(float(np.linalg.norm(p[1] - p[2])), 1e-3)
    return ((p - centre) / width).reshape(-1)


def window_features(frames):
    """frames: (T, 18) -> (T, 36): positions plus velocities."""
    frames = np.asarray(frames, dtype=np.float32)
    vel = np.diff(frames, axis=0, prepend=frames[:1])
    return np.concatenate([frames, vel], axis=1)


def wrist_speed(frames):
    """frames: (N, 18). Returns (N,) speed of the faster wrist, shoulder-widths per frame."""
    f = np.asarray(frames, dtype=np.float32)
    lw = f[:, IDX["lwr"] * 2: IDX["lwr"] * 2 + 2]
    rw = f[:, IDX["rwr"] * 2: IDX["rwr"] * 2 + 2]
    sl = np.linalg.norm(np.diff(lw, axis=0, prepend=lw[:1]), axis=1)
    sr = np.linalg.norm(np.diff(rw, axis=0, prepend=rw[:1]), axis=1)
    return np.maximum(sl, sr)
