"""Runs ON THE PI. Camera -> pose -> punch classifier -> UDP to the laptop, and answers the laptop's game state with
the opponent's move (quantized policy + OOD monitor + scripted fallback).

  python main.py --laptop 192.168.1.212 --clf models/student_distilled_ptq_int8.onnx \
      --policy models/policy_ptq_int8.onnx --ood models/ood.json --speed-thr 0.15 --fallback auto
Ports: Pi -> laptop 5005 (punches AND opponent moves), laptop -> Pi 5006 (game state)."""
import argparse, csv, json, os, socket, threading, time
import cv2, numpy as np, mediapipe as mp, onnxruntime as ort
from features import T, N_CLASSES, normalize_frame, window_features, wrist_speed, IDX
from backup_bot import fallback_action
from monitor import Monitor

ap = argparse.ArgumentParser()
ap.add_argument("--laptop", required=True); ap.add_argument("--port-out", type=int, default=5005); ap.add_argument("--port-in", type=int, default=5006)
ap.add_argument("--clf", help="punch classifier ONNX (omit to use the Xbox controller for player A)")
ap.add_argument("--policy", help="opponent policy ONNX (omit = scripted fallback only)"); ap.add_argument("--ood", help="models/ood.json")
ap.add_argument("--fallback", choices=["auto", "off", "always"], default="auto",
                help="auto = monitor decides (only once the monitor file is calibrated on live play, see docs/Safety-Monitor.md; "
                     "until then it only logs); off = never; always = always")
ap.add_argument("--speed-thr", type=float, default=0.15, help="from data/speed_thr.txt"); ap.add_argument("--min-prob", type=float, default=0.6)
ap.add_argument("--body-y", type=float, default=0.45, help="punching wrist below this (shoulder widths) = body shot")
ap.add_argument("--block-y", type=float, default=-0.05, help="both wrists above the nose by this much = block")
# slip-x raised from 0.35 after live testing: a lead-hand straight leans the head far enough
# sideways to cross 0.35, so real jabs were being reported as slips.
ap.add_argument("--slip-x", type=float, default=0.62); ap.add_argument("--step-x", type=float, default=0.24); ap.add_argument("--step-z", type=float, default=0.15)
# The punch window is 8 frames and the detector wanted the speed peak to land on EXACTLY frame 4.
# At 6.6 FPS that rejects most real punches - hooks especially, since they accelerate over a longer
# arc than a straight. Allowing +-peak-tol frames keeps the alignment the model was trained on while
# accepting punches whose peak lands a frame early or late.
ap.add_argument("--peak-tol", type=int, default=1)
# Must match the --target-fps the dataset was built with, or the window spans the wrong duration.
ap.add_argument("--window-fps", type=float, default=6.6)
# step-x was 0.10 shoulder-widths - small enough that normal standing drift read as a sidestep.
# Walking around your room to close the distance is impractical, so this walks the fighter forward
# whenever the GAME says you are out of punching range. Uses the live game state, not a guess.
ap.add_argument("--auto-advance", action="store_true")
ap.add_argument("--mirror", action="store_true", help="swap left/right movement if your boxer moves the wrong way")
ap.add_argument("--complexity", type=int, default=1); ap.add_argument("--cam", type=int, default=0)
# The classifier sees 8 consecutive pose frames, so the WINDOW IT SEES SPANS 8 / fps seconds.
# It was trained on windows resampled to 6.6 FPS (= 1.21 s), which is the rate the Pi actually
# sustains. A faster machine would feed it 8 frames spanning far less time - the same punch
# compressed - which is a train/deploy mismatch that produces no error, just worse accuracy.
# Capping the loop keeps the window the length the model was trained on.
ap.add_argument("--max-fps", type=float, default=0.0,
                help="throttle the camera loop to this rate. Use 6.6 on a machine faster than the Pi.")
ap.add_argument("--tag", default="run", help="names the log files, e.g. human_fb_on")
ap.add_argument("--show", action="store_true", help="show the camera window (needs a screen on the Pi)")
# The opponent decides from a game state that is at most 100 ms old and acts instantly. A human
# needs roughly 250-400 ms to see a punch and respond, so an undelayed bot is literally faster
# than human reaction time and feels unfair. This replies with the move it decided `opp-delay`
# seconds ago, which simulates reaction time without weakening the policy itself.
ap.add_argument("--opp-delay", type=float, default=0.0, help="opponent reaction delay in seconds, e.g. 0.35")
# Slips and weaves are OFF by default. They were never learned by the model - they are a crude
# geometric rule ("is your head leaning sideways?") and in live testing they mostly fired on the
# body lean of a legitimate straight punch, stealing the jab. Karam asked for them removed.
ap.add_argument("--slips", action="store_true", help="re-enable the head-lean slip/weave rule (off by default)")
# With nothing else to do, hold a guard. Standing idle in a boxing match is not a neutral choice,
# and "block unless I am punching or closing" is how a beginner actually fights.
ap.add_argument("--no-idle-block", action="store_true", help="stand idle instead of blocking when not punching")
# Writes the annotated camera frame to /dev/shm so pi_preview.py can stream it to the laptop.
ap.add_argument("--stream-view", action="store_true", help="publish the annotated frame for the live viewer")
ap.add_argument("--view-path", default="/dev/shm/sbx_view.jpg")
# Record every game state received while the match is in the Fight phase, so the OOD monitor can be refitted on
# what real play looks like: python opponent/refit_monitor.py --live states_*.csv
ap.add_argument("--log-states", default=None, help="write received fight states to this CSV (t, seq, fight, s0..s23)")
a = ap.parse_args()

tx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); laptop = (a.laptop, a.port_out)
rx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); rx.bind(("0.0.0.0", a.port_in))
send_lock = threading.Lock()
def send(obj):
    with send_lock: tx.sendto(json.dumps(obj).encode(), laptop)

# The opponent thread receives the game state; the camera loop needs the distance from it for
# --auto-advance. One float, written by one thread and read by the other - no lock needed.
game_dist = [0.0]

# ---------- opponent thread: laptop sends the 24-number state, we reply with a move ----------
def opponent_loop():
    pending, held = [], [0]            # (apply_at, move) queue and the move currently being held
    mon = Monitor(a.ood) if a.ood else None
    pol = ort.InferenceSession(a.policy, providers=["CPUExecutionProvider"]) if a.policy else None
    pname = pol.get_inputs()[0].name if pol else None
    log = open(f"pi_opponent_log_{a.tag}.csv", "w", newline=""); w = csv.writer(log); w.writerow(["t", "seq", "score", "fired", "used_fallback", "move", "latency_us", "fight"])
    sl = open(a.log_states, "w", newline="") if a.log_states else None
    slw = csv.writer(sl) if sl else None
    if slw: slw.writerow(["t", "seq", "fight"] + [f"s{i}" for i in range(24)])
    told = False
    while True:
        msg = json.loads(rx.recvfrom(8192)[0]); s = np.array(msg["s"], dtype=np.float32); t0 = time.perf_counter()
        game_dist[0] = float(s[6])          # obs[6] = distance between fighters, normalised
        fight = int(msg.get("f", 1))        # 0 during walk-ins, round sign, countdown and the corner break
        if slw:
            slw.writerow([round(time.time(), 3), msg["seq"], fight] + [round(float(v), 4) for v in s])
            if msg["seq"] % 20 == 0: sl.flush()
        if not fight:
            # Nothing to decide: the fighters are frozen or off the ring, and these states are nothing like the
            # fights the policy and the monitor were built on. Reply Idle, leave the monitor alone.
            send({"type": "o", "seq": msg["seq"], "opp": 0, "fb": 0, "score": 0.0, "fired": 0})
            w.writerow([round(time.time(), 3), msg["seq"], 0.0, 0, 0, 0, 0.0, 0]); log.flush()
            continue
        score, fired = (mon.update(s) if mon else (0.0, False))
        live_ok = mon is not None and getattr(mon, "live", False)
        if a.fallback == "auto" and mon is not None and not live_ok and not told:
            told = True
            print("note: --fallback auto, but the OOD monitor in " + a.ood + " was fitted on scripted bots only and flags every "
                  "human fight (docs/Safety-Monitor.md). Logging its score, NOT switching to the backup bot. "
                  "Refit it on your own play with opponent/refit_monitor.py to enable switching.")
        use_fb = a.fallback == "always" or (a.fallback == "auto" and fired and live_ok) or pol is None
        if use_fb:
            move = fallback_action(s)
        else:
            # SAMPLE from the policy, do not take the argmax.
            # The PPO teacher is a stochastic policy and its randomness is functionally necessary:
            # played greedily, the same network's win rate against the retreating bot collapses
            # from 1.00 to 0.00 (measured). The distilled student was trained with cross-entropy on
            # the teacher's sampled actions, which fits its action DISTRIBUTION - taking the argmax
            # here would throw that away and deploy the weak deterministic policy.
            lg = pol.run(None, {pname: s[None]})[0].reshape(-1).astype(np.float64)
            lg -= lg.max()
            pr = np.exp(lg); pr /= pr.sum()
            move = int(np.random.choice(len(pr), p=pr))
        lat = (time.perf_counter() - t0) * 1e6
        # Reaction delay. The reply still carries the CURRENT seq so the round-trip measurement
        # stays honest; only the chosen move is held back, which is exactly what reaction time is.
        if a.opp_delay > 0:
            now_t = time.time()
            pending.append((now_t + a.opp_delay, move))
            move = held[0]
            while pending and pending[0][0] <= now_t:
                held[0] = pending.pop(0)[1]
        send({"type": "o", "seq": msg["seq"], "opp": move, "fb": int(use_fb), "score": round(float(score), 2), "fired": int(fired)})
        w.writerow([round(time.time(), 3), msg["seq"], round(float(score), 3), int(fired), int(use_fb), move, round(lat, 1), 1]); log.flush()
threading.Thread(target=opponent_loop, daemon=True).start()

# ---------- camera loop: pose -> classifier -> player's move ----------
if not a.clf:
    print("no --clf: only the opponent is running (use the Xbox controller / keyboard for player A)")
    while True: time.sleep(1)

clf = ort.InferenceSession(a.clf, providers=["CPUExecutionProvider"]); cname = clf.get_inputs()[0].name
cap = cv2.VideoCapture(a.cam); cap.set(3, 640); cap.set(4, 480)
pose = mp.solutions.pose.Pose(model_complexity=a.complexity)
tbuf, home, last_punch, calib = [], None, 0.0, []


def resample_window(tb, now, fps):
    """Interpolate the last T/fps seconds of (time, frame) pairs onto T evenly spaced points,
    exactly as dataset.py does when it builds a training window."""
    if len(tb) < 4: return None
    step = 1.0 / fps
    t_end = now
    t_start = t_end - (T - 1) * step
    if tb[0][0] > t_start: return None                 # not enough history yet
    ts = np.array([p[0] for p in tb], dtype=np.float64)
    fs = np.array([p[1] for p in tb], dtype=np.float32)
    grid = t_start + np.arange(T) * step
    out = np.empty((T, fs.shape[1]), dtype=np.float32)
    for c in range(fs.shape[1]):
        out[:, c] = np.interp(grid, ts, fs[:, c])
    return out
wl = open(f"workout_log_{a.tag}.csv", "w", newline=""); wlw = csv.writer(wl); wlw.writerow(["t", "move"])
GUARD, PEAK_AT = 0, 4
MOVE_NAMES = ["Idle", "Forward", "Back", "StepLeft", "StepRight", "Jab(R straight)", "Cross(L straight)",
              "LeadHook(R)", "RearHook(L)", "LeadUpper(R)", "RearUpper(L)", "BodyJab", "BodyCross",
              "BLOCK", "SlipLeft", "SlipRight"]
last_shown = ("", 0.0)
last_cls = ["-", 0.0]
CLASS_NAMES = ["guard", "jab(R)", "cross(L)", "leadHook(R)", "rearHook(L)", "leadUpper(R)", "rearUpper(L)"]
sp, pk = np.zeros(1), 0
print("Stand in your guard, centred, ~2 m from the camera. Calibrating for 3 seconds ...")
t_start = time.time()
_min_dt = (1.0 / a.max_fps) if a.max_fps and a.max_fps > 0 else 0.0
_next = time.time()
while True:
    if _min_dt:                       # hold the loop to --max-fps so the 8-frame window keeps its length
        _sleep = _next - time.time()
        if _sleep > 0: time.sleep(_sleep)
        _next = max(_next + _min_dt, time.time())
    ok, img = cap.read()
    if not ok: break
    r = pose.process(cv2.cvtColor(img, cv2.COLOR_BGR2RGB)); now = time.time()
    if not r.pose_landmarks:
        send({"type": "p", "punch": -1, "move": 0}); continue
    lm = np.array([[l.x, l.y] for l in r.pose_landmarks.landmark], dtype=np.float32)
    cx = float((lm[11, 0] + lm[12, 0]) / 2); width = float(np.linalg.norm(lm[11, :2] - lm[12, :2]))
    if home is None:
        calib.append((cx, width))
        if now - t_start > 3.0: home = np.median(np.array(calib), axis=0); print(f"home position set: x={home[0]:.2f}, shoulder width={home[1]:.3f}")
        continue
    # Keep raw (timestamp, frame) pairs, not just the last 8 frames.
    # WHY: dataset.py builds every TRAINING window by interpolating onto an exactly even
    # 6.6 FPS grid. Live, camera frames arrive with jitter, so feeding the raw last-8 gives the
    # model unevenly spaced samples it has never seen - a train/deploy mismatch that shows up as
    # "it works on the test set but misreads my punches". Resampling here the same way removes it.
    f = normalize_frame(lm); tbuf.append((now, f))
    while tbuf and now - tbuf[0][0] > 3.0: tbuf.pop(0)
    punch, move = -1, 0
    # movement from where your body is
    dx = (cx - home[0]) * (-1 if a.mirror else 1); ratio = width / home[1]
    if ratio > 1 + a.step_z: move = 1                 # Forward: you stepped toward the camera
    elif ratio < 1 - a.step_z: move = 2               # Back
    elif dx > a.step_x: move = 3                      # StepLeft  (image-right = your left, camera not mirrored)
    elif dx < -a.step_x: move = 4                     # StepRight
    nose_x, nose_y = f[IDX["nose"] * 2], f[IDX["nose"] * 2 + 1]
    lw_y, rw_y = f[IDX["lwr"] * 2 + 1], f[IDX["rwr"] * 2 + 1]
    # analyticReach 1.45 m over the ring's 7.92 m diagonal normalises to ~0.183, so above ~0.19
    # your punches cannot reach him. Closing the distance BEATS drifting sideways, so this
    # overrides the step rules above (it must, or small body drift wins and you never close).
    # Stepping BACK is deliberate, so that still gets through.
    if a.auto_advance and game_dist[0] > 0.19 and move != 2: move = 1          # Forward
    if lw_y < nose_y + a.block_y and rw_y < nose_y + a.block_y: move = 13      # hands up = explicit Block
    # Default stance is a guard, not standing still: if you are not stepping, not closing and not
    # punching, you block. Idle leaves you wide open and is never what a boxer wants.
    if not a.no_idle_block and move == 0: move = 13
    win = resample_window(tbuf, now, a.window_fps)
    if win is not None:
        sp = np.convolve(wrist_speed(win), np.ones(3) / 3, mode="same")   # smoothed, as in training
        pk = int(np.argmax(sp))
        if abs(pk - PEAK_AT) <= a.peak_tol and sp[pk] > a.speed_thr and now - last_punch > 0.5:
            x = window_features(win).T[None].astype(np.float32); p = np.exp(clf.run(None, {cname: x})[0][0]); p /= p.sum(); c = int(p.argmax())
            last_cls[0], last_cls[1] = CLASS_NAMES[c], float(p[c])      # for the live viewer
            if c != GUARD and p[c] >= a.min_prob:
                punch = c + 4                         # class index 1..6 -> Move 5..10 (Jab..RearUpper)
                hand_y = win[PEAK_AT, IDX["lwr"] * 2 + 1] if np.linalg.norm(np.diff(win[:, IDX["lwr"] * 2:IDX["lwr"] * 2 + 2], axis=0)).sum() > np.linalg.norm(np.diff(win[:, IDX["rwr"] * 2:IDX["rwr"] * 2 + 2], axis=0)).sum() else win[PEAK_AT, IDX["rwr"] * 2 + 1]
                if punch in (5, 6) and hand_y > a.body_y: punch += 6      # Jab->BodyJab (11), Cross->BodyCross (12)
                last_punch = now; wlw.writerow([round(now, 2), punch]); wl.flush(); print(f"punch {punch} (p={p[c]:.2f}, wrist y={hand_y:.2f})")
        elif a.slips and abs(nose_x) > a.slip_x and now - last_punch > 0.6:
            punch = 14 if (nose_x > 0) != a.mirror else 15; last_punch = now; print("slip", punch)
    send({"type": "p", "punch": punch, "move": move})
    if punch >= 0: last_shown = (MOVE_NAMES[punch], now)

    if a.stream_view:
        # Draw the skeleton and the live numbers, then publish one JPEG for pi_preview.py to stream.
        if r.pose_landmarks:
            mp.solutions.drawing_utils.draw_landmarks(img, r.pose_landmarks, mp.solutions.pose.POSE_CONNECTIONS)
        cv2.putText(img, "move: " + MOVE_NAMES[move], (8, 26), cv2.FONT_HERSHEY_SIMPLEX, 0.75, (0, 255, 0), 2)
        if now - last_shown[1] < 1.5:
            cv2.putText(img, "PUNCH: " + last_shown[0], (8, 58), cv2.FONT_HERSHEY_SIMPLEX, 0.85, (0, 200, 255), 2)
        cv2.putText(img, "peak speed %.2f  (need %.2f)" % (float(sp[pk]), a.speed_thr), (8, 88),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.5, (255, 255, 255), 1)
        cv2.putText(img, "peak at frame %d  (want %d +-%d)" % (pk, PEAK_AT, a.peak_tol), (8, 108),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.5, (255, 255, 255), 1)
        cv2.putText(img, "head lean %.2f  (slip at %.2f)" % (abs(float(nose_x)), a.slip_x), (8, 128),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.5, (255, 255, 255), 1)
        cv2.putText(img, "best class %-11s p=%.2f (need %.2f)" % (last_cls[0], last_cls[1], a.min_prob), (8, 148),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.5, (120, 220, 255), 1)
        cv2.putText(img, "game distance %.2f  (close in above 0.19)" % game_dist[0], (8, 168),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.5, (255, 255, 255), 1)
        ok2, enc = cv2.imencode(".jpg", img, [int(cv2.IMWRITE_JPEG_QUALITY), 60])
        if ok2:
            tmp = a.view_path + ".tmp"
            with open(tmp, "wb") as fh: fh.write(enc.tobytes())
            os.replace(tmp, a.view_path)

    if a.show:
        # Draw what the system actually decided, so you can see WHY it did something.
        cv2.putText(img, "move: " + MOVE_NAMES[move], (10, 28), cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 0), 2)
        if now - last_shown[1] < 1.2:
            cv2.putText(img, "PUNCH: " + last_shown[0], (10, 62), cv2.FONT_HERSHEY_SIMPLEX, 0.9, (0, 200, 255), 2)
        cv2.putText(img, "lean %.2f / slip at %.2f" % (abs(float(nose_x)), a.slip_x), (10, 95),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.55, (200, 200, 200), 1)
        cv2.putText(img, "peak speed %.2f / need %.2f" % (float(sp[pk]), a.speed_thr),
                    (10, 118), cv2.FONT_HERSHEY_SIMPLEX, 0.55, (200, 200, 200), 1)
        cv2.putText(img, "distance %.2f (close in above 0.19)" % game_dist[0], (10, 141),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.55, (200, 200, 200), 1)
        cv2.putText(img, "last guess: %s p=%.2f (need %.2f)" % (last_cls[0], last_cls[1], a.min_prob), (10, 164),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.55, (120, 220, 255), 1)
        cv2.imshow("pi", img)
        if cv2.waitKey(1) & 0xFF == ord("q"): break
