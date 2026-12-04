"""Run ON THE PI: latency of the INT8 TFLite classifier.  python benchmark_tflite.py models/student_int8.tflite"""
import sys, time, numpy as np
try:
    from ai_edge_litert.interpreter import Interpreter
except ImportError:
    from tflite_runtime.interpreter import Interpreter
it = Interpreter(model_path=sys.argv[1]); it.allocate_tensors()
i, o = it.get_input_details()[0]["index"], it.get_output_details()[0]["index"]
x = np.random.rand(1, 8, 36).astype(np.float32)
for _ in range(200): it.set_tensor(i, x); it.invoke()
t = time.perf_counter()
for _ in range(3000): it.set_tensor(i, x); it.invoke(); it.get_tensor(o)
print(f"TFLite int8 classifier: {(time.perf_counter() - t) / 3000 * 1e6:.1f} microseconds per window")
