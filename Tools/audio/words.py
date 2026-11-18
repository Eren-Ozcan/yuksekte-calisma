"""Word-level transcription of a time window of a WAV file.
Usage: words.py <wav> <start_s> <end_s> [model]
Prints each word with absolute start/end times (s) and probability."""
import sys
sys.stdout.reconfigure(encoding="utf-8")
from faster_whisper import WhisperModel
import subprocess
import numpy as np

path, t0, t1 = sys.argv[1], float(sys.argv[2]), float(sys.argv[3])
model_name = sys.argv[4] if len(sys.argv) > 4 else "large-v3"
raw = subprocess.run(["ffmpeg", "-v", "error", "-ss", str(t0), "-t", str(t1 - t0), "-i", path,
                      "-ac", "1", "-ar", "16000", "-f", "f32le", "-"], capture_output=True, check=True).stdout
x = np.frombuffer(raw, dtype=np.float32).copy()
m = WhisperModel(model_name, device="cpu", compute_type="int8")
segs, _ = m.transcribe(x, language="tr", word_timestamps=True, beam_size=5,
                       vad_filter=False, condition_on_previous_text=False)
for s in segs:
    print(f"[{s.start + t0:7.2f}-{s.end + t0:7.2f}] {s.text}", flush=True)
    for w in s.words:
        print(f"    {w.start + t0:7.2f} {w.end + t0:7.2f} {w.probability:.2f} {w.word}", flush=True)
