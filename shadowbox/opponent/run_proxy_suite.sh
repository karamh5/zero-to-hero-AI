#!/bin/bash
# Policy vs camera-style player: role asymmetry (A vs B) and the mirror fix. Needs the shadowbox-rl env.
PY="/c/Users/Karam Hammouda/Miniconda/envs/shadowbox-rl/python.exe"
cd "$(dirname "$0")"
M=models/policy_ptq_int8.onnx
for cfg in "B --handicap" "B --handicap --mirror" "A --handicap"; do
  tag=$(echo "$cfg" | tr -d '-' | tr ' ' '_')
  echo "=== $cfg"
  "$PY" human_proxy.py --policy $M --kind logits --policy-side $cfg --rounds 150 --seed 1 --out data/proxy_$tag.npz 2>&1 | grep -E "policy as|saved|Error|Traceback"
done
echo "SUITE DONE"
