# SHADOWBOX

Box a game with your body: camera -> pose -> INT8 punch classifier -> Unity; the opponent is a PPO policy distilled to a 10 KB INT8 ONNX.

* Play with a USB camera on the PC: `pi\laptop-camera.bat`, then open the `Show` scene in Unity, PiLink = "This PC".
* Play with the Raspberry Pi: see `docs/Getting-Started.md`.
* Keyboard or pad: just press Play.
* Results: `docs/Report.md`. Everything else: `Contents.md`.

Layout: `SHADOWBOX/` Unity project, `pi/` runtime, `opponent/` RL, `pose/` classifier, `docs/` reports.
