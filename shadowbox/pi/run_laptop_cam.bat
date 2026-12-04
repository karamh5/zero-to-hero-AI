@echo off
rem Laptop-camera mode: runs the same pi_main.py as the Raspberry Pi, but on this PC.
rem Use with PiLink > Vision Source = ThisPC in Unity (no ssh bridge needed).
rem
rem   Run from an Anaconda Prompt:      pi\run_laptop_cam.bat          (camera 0, the built-in webcam)
rem                                     pi\run_laptop_cam.bat 1        (camera 1, e.g. a USB webcam)
rem   Press q in the camera window to stop.
setlocal
set CAM=%1
if "%CAM%"=="" set CAM=0
cd /d "%~dp0"
call conda activate shadowbox
python pi_main.py --laptop 127.0.0.1 --cam %CAM% --show --tag laptop_cam ^
  --clf models\student_ptq_int8.onnx --policy models\policy_ptq_int8.onnx --ood models\ood.json ^
  --speed-thr 0.693 --fallback auto
endlocal
