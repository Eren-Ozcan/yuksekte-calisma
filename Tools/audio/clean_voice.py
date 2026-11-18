"""Reduce the rain leak in the Demucs voice stem without moving anything in time.
Usage: clean_voice.py <voice.wav> <out.wav> [max_reduction_db]
Method: STFT spectral gating. The noise floor per bin is tracked by minimum statistics
(minimum of the smoothed power over a sliding 1.6 s window), so it follows the rain swells
while speech, which has gaps, stays above it. Gain is smoothed in time and frequency to
avoid musical noise and limited to max_reduction_db. Output length and timing equal input."""
import sys
import numpy as np
import soundfile as sf
from scipy.signal import stft, istft
from scipy.ndimage import minimum_filter1d, uniform_filter1d, uniform_filter

src, dst = sys.argv[1], sys.argv[2]
max_red = float(sys.argv[3]) if len(sys.argv) > 3 else 14.0
x, sr = sf.read(src, always_2d=True, dtype="float64")
nper, hop = 2048, 512
mono = x.mean(1)
f, t, Z = stft(mono, sr, nperseg=nper, noverlap=nper - hop)
P = np.abs(Z) ** 2
Ps = uniform_filter1d(P, 5, axis=1)                    # ~60 ms smoothing
frames = int(1.6 * sr / hop)
noise = minimum_filter1d(Ps, frames, axis=1)
noise = uniform_filter1d(noise, frames, axis=1) * 2.5  # bias-compensated, overestimated
snr = Ps / (noise + 1e-20)
gain = np.clip(1 - 1.0 / np.maximum(snr, 1e-9), 0, 1) ** 0.7
floor = 10 ** (-max_red / 20)
gain = np.maximum(gain, floor)
gain = uniform_filter(gain, size=(5, 5))               # 5 bins x 5 frames
gain[f < 80] = np.minimum(gain[f < 80], 0.3)           # rumble below the voice
out = np.zeros_like(x)
for c in range(x.shape[1]):
    _, _, Zc = stft(x[:, c], sr, nperseg=nper, noverlap=nper - hop)
    _, y = istft(Zc * gain, sr, nperseg=nper, noverlap=nper - hop)
    out[:, c] = y[:len(x)]
# the single near-full-scale spike at ~109.3 s: soft limit to -1 dBFS
lim = 10 ** (-1 / 20)
out = np.where(np.abs(out) > lim * 0.9, np.sign(out) * (lim * 0.9 + (lim * 0.1) * np.tanh((np.abs(out) - lim * 0.9) / (lim * 0.1))), out)
sf.write(dst, out.astype("float32"), sr, subtype="PCM_24")
print("written", dst, out.shape, "peak dBFS", 20 * np.log10(np.abs(out).max()))
