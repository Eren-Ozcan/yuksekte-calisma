"""Print a compact level envelope for audio files: one character per step (0-9 scale over
the file's own range, '.' = more than 45 dB below its peak).
Usage: inspect_env.py <step_s> <file> [<file> ...]"""
import sys, os
sys.stdout.reconfigure(encoding="utf-8")
sys.path.insert(0, os.path.dirname(os.path.abspath(sys.argv[0])))
import numpy as np
import audiolib as A

step = float(sys.argv[1])
for f in sys.argv[2:]:
    x = A.load(f)
    e = A.envelope(x, step)
    top = e.max()
    s = "".join("." if v < top - 45 else str(min(9, int((v - (top - 45)) / 5))) for v in e)
    print(f"{os.path.basename(f)} peak {A.peak_db(x):.1f} dBFS, env max {top:.1f} dB, {len(x)/A.SR:.1f}s, step {step}s")
    for i in range(0, len(s), 100):
        print(f"  {i*step:7.1f} {s[i:i+100]}")
