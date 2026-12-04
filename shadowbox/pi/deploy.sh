#!/usr/bin/env bash
# ---------------------------------------------------------------------------
#  SHADOWBOX - deploy to the Raspberry Pi and run the Part 4 benchmarks.
#
#  Run from Git Bash on the laptop, from anywhere:
#      bash "C:/Users/Karam Hammouda/zero-to-hero-AI/shadowbox/pi/deploy.sh"
#
#  Requires passwordless SSH to the Pi. If you get "Permission denied
#  (publickey,password)", run this ONCE in cmd and enter your Pi password:
#
#      type %USERPROFILE%\.ssh\id_ed25519.pub | ssh karamh5@karamh5.local "mkdir -p ~/.ssh && cat >> ~/.ssh/authorized_keys && chmod 600 ~/.ssh/authorized_keys"
#
#  What it does, in order:
#    1. checks the Pi answers and reports what it is
#    2. copies the shared feature code and the trained INT8 models
#    3. reports which Python packages the Pi is missing
#    4. runs the classifier benchmarks and brings the JSON results back
#
#  It does NOT install anything on the Pi. If something is missing it tells you
#  the exact command to run, so nothing is changed on that machine without a
#  deliberate decision.
# ---------------------------------------------------------------------------
set -u

PI="${PI_HOST:-karamh5@karamh5.local}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
REMOTE="~/shadowbox/pi"
SSH="ssh -o BatchMode=yes -o ConnectTimeout=10 $PI"

say() { printf '\n\033[1m== %s\033[0m\n' "$*"; }
die() { printf '\n!! %s\n' "$*" >&2; exit 1; }

# ---------------------------------------------------------------- 1. reachable?
say "1. Pi reachable?"
$SSH 'echo ok' >/dev/null 2>&1 || die "Cannot log in to $PI without a password.
   Run the one-time ssh-copy-id command in the header of this script, then retry."

$SSH 'printf "  model      : %s\n" "$(tr -d "\0" </proc/device-tree/model 2>/dev/null)"
      printf "  arch/cores : %s / %s\n" "$(uname -m)" "$(nproc)"
      printf "  kernel     : %s\n" "$(uname -r)"
      printf "  mem total  : %s MB\n" "$(awk "/MemTotal/{print int(\$2/1024)}" /proc/meminfo)"
      printf "  throttled  : %s  (0x0 = never throttled; anything else means the clock was capped)\n" "$(vcgencmd get_throttled 2>/dev/null | cut -d= -f2)"
      printf "  temp       : %s\n" "$(vcgencmd measure_temp 2>/dev/null | cut -d= -f2)"'

# ---------------------------------------------------------------- 2. copy
say "2. Copying code and models"
$SSH "mkdir -p $REMOTE/models"

# features.py MUST be byte-identical to the laptop copy the model was trained with.
# If these ever differ, the Pi computes features the model never saw and accuracy
# collapses in a way that looks like a hardware fault.
for f in features.py monitor.py backup_bot.py main.py benchmark_pose.py benchmark_tflite.py benchmark.py; do
  if [ -f "$ROOT/pi/$f" ]; then
    scp -q "$ROOT/pi/$f" "$PI:$REMOTE/$f" && echo "  code  $f"
  fi
done

for m in student_ptq_int8.onnx student_fp32.onnx student_int8.tflite; do
  if [ -f "$ROOT/pose/models/$m" ]; then
    scp -q "$ROOT/pose/models/$m" "$PI:$REMOTE/models/$m" && echo "  model $m  ($(wc -c < "$ROOT/pose/models/$m") bytes)"
  fi
done
[ -f "$ROOT/pose/data/speed_thr.txt" ] && scp -q "$ROOT/pose/data/speed_thr.txt" "$PI:$REMOTE/speed_thr.txt" \
  && echo "  speed threshold = $(cat "$ROOT/pose/data/speed_thr.txt")"

# the laptop and Pi copies of features.py must match exactly - check it, do not assume
say "2b. features.py identical on both machines?"
LOCAL_SUM=$(md5sum "$ROOT/pose/features.py" | cut -d' ' -f1)
REMOTE_SUM=$($SSH "md5sum $REMOTE/features.py 2>/dev/null | cut -d' ' -f1")
if [ "$LOCAL_SUM" = "$REMOTE_SUM" ]; then
  echo "  MATCH ($LOCAL_SUM)"
else
  echo "  !! MISMATCH - laptop $LOCAL_SUM vs pi $REMOTE_SUM"
  echo "  !! The Pi would compute features the model was not trained on. Stop and fix this."
fi

# ---------------------------------------------------------------- 3. deps
say "3. Python packages on the Pi"
$SSH "source ~/shadowbox/.venv311/bin/activate 2>/dev/null || source ~/.venv311/bin/activate 2>/dev/null
      python - <<'EOF'
import importlib, sys
print('  python', sys.version.split()[0])
for mod, why in [('cv2','camera'), ('mediapipe','pose'), ('numpy','features'),
                 ('onnxruntime','ONNX classifier'), ('psutil','CPU utilisation for the energy estimate'),
                 ('ai_edge_litert','TFLite runtime'), ('tflite_runtime','TFLite runtime (older name)')]:
    try:
        m = importlib.import_module(mod)
        print('  OK      %-16s %s' % (mod, getattr(m, '__version__', '')))
    except Exception:
        print('  MISSING %-16s (needed for: %s)' % (mod, why))
EOF"

echo
echo "  If ai_edge_litert AND tflite_runtime are both missing, benchmark_tflite.py cannot run."
echo "  Install with:  ssh $PI 'source ~/shadowbox/.venv311/bin/activate && python -m pip install ai-edge-litert psutil'"

# ---------------------------------------------------------------- 4. benchmarks
say "4. Benchmarks"
echo "  (a) TFLite INT8 classifier latency - no camera needed"
$SSH "cd $REMOTE && . ~/shadowbox/.venv311/bin/activate && python benchmark_tflite.py models/student_int8.tflite" 2>&1 | sed 's/^/      /'

echo
echo "  (b) ONNX Runtime INT8 classifier latency - no camera needed"
$SSH "cd $REMOTE && . ~/shadowbox/.venv311/bin/activate && python - <<'EOF'
import time, numpy as np, onnxruntime as ort, os
for m in ['models/student_ptq_int8.onnx', 'models/student_fp32.onnx']:
    if not os.path.exists(m): continue
    s = ort.InferenceSession(m, providers=['CPUExecutionProvider']); n = s.get_inputs()[0].name
    x = np.random.rand(1, 36, 8).astype(np.float32)
    for _ in range(200): s.run(None, {n: x})
    t = time.perf_counter()
    for _ in range(3000): s.run(None, {n: x})
    print('%-34s %8.1f us/window   %6.1f KB' % (os.path.basename(m), (time.perf_counter()-t)/3000*1e6, os.path.getsize(m)/1024))
EOF" 2>&1 | sed 's/^/      /'

echo
echo "  (c) Pose + classifier split - NEEDS A CAMERA ON THE PI"
echo "      This is the required deliverable: pose time and classifier time measured separately."
$SSH "cd $REMOTE && . ~/shadowbox/.venv311/bin/activate && timeout 180 python benchmark_pose.py --model models/student_ptq_int8.onnx --frames 300" 2>&1 | sed 's/^/      /'

say "5. Bringing results back"
mkdir -p "$ROOT/logs"
scp -q "$PI:$REMOTE/benchmark_pose.json" "$ROOT/logs/pose_benchmark.json" 2>/dev/null && echo "  logs/pose_benchmark.json" || echo "  (no benchmark_pose.json - the camera step above probably did not run)"

say "Done"
echo "Nothing was installed on the Pi. Any MISSING package above needs the pip line printed next to it."
