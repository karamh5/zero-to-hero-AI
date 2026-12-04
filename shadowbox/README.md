# SHADOWBOX

Box a game with your body: camera -> pose -> INT8 punch classifier -> Unity; the opponent is a PPO policy distilled to a 10 KB INT8 ONNX.

* Play with a USB camera on the PC: `pi\run_laptop_cam.bat`, then open the `Show` scene in Unity, PiLink = "This PC".
* Play with the Raspberry Pi: see `docs/HOW_TO.md`.
* Keyboard or pad: just press Play.
* Results and honest limitations: `docs/FINAL_REPORT.md`. Everything else: `SUBMISSION.md`.

Layout: `SHADOWBOX/` Unity project, `pi/` runtime, `opponent/` RL, `pose/` classifier, `docs/` reports.
