"""Print speech/silence regions and median pitch of a WAV between two times.
Usage: envelope.py <wav> <start_s> <end_s> [gate_db]
Regions use a 20 ms RMS envelope (mono) gated at gate_db below the window's peak."""
import sys
import numpy as np
import soundfile as sf

path, t0, t1 = sys.argv[1], float(sys.argv[2]), float(sys.argv[3])
gate = float(sys.argv[4]) if len(sys.argv) > 4 else 35.0
x, sr = sf.read(path, always_2d=True, dtype="float32")
x = x[int(t0 * sr):int(t1 * sr)].mean(1)
hop = int(0.01 * sr); win = int(0.02 * sr)
n = (len(x) - win) // hop
rms = np.array([np.sqrt(np.mean(x[i*hop:i*hop+win] ** 2)) + 1e-9 for i in range(n)])
db = 20 * np.log10(rms)
on = db > db.max() - gate


def pitch(seg):
    """Median f0 (Hz) by autocorrelation over 40 ms frames, voiced frames only."""
    f = []
    L = int(0.04 * sr)
    for i in range(0, len(seg) - L, L // 2):
        fr = seg[i:i+L] * np.hanning(L)
        if np.sqrt(np.mean(fr ** 2)) < 10 ** ((db.max() - 30) / 20):
            continue
        ac = np.correlate(fr, fr, "full")[L-1:]
        lo, hi = int(sr / 400), int(sr / 70)
        k = lo + np.argmax(ac[lo:hi])
        if ac[k] > 0.4 * ac[0]:
            f.append(sr / k)
    return np.median(f) if f else 0


i = 0
while i < n:
    if on[i]:
        j = i
        while j < n and (on[j] or np.any(on[j:j+15])):  # bridge gaps < 150 ms
            j += 1
        a, b = t0 + i * hop / sr, t0 + j * hop / sr
        seg = x[i*hop:j*hop+win]
        print(f"{a:7.2f} {b:7.2f} len {b-a:5.2f} peak {db[i:j].max():6.1f} dB  f0 {pitch(seg):5.0f} Hz")
        i = j
    else:
        i += 1
