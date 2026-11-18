"""Level the narration track phrase by phrase (audit 2026-12-09, F2/F9): the narrator was 3.7-8 dB over the bed at
the start and on the plank and only 0-5 dB in the bedroom, with uneven sections (-27 / -24 / -21 / -31 dBFS voiced
RMS). Each phrase gets one gain so its voiced part sits at TARGET dBFS, ramped in the gaps between phrases; the fall
impact that leaked into the stem (108.2-110.0 s) is left as it is. A look-ahead peak limiter keeps the result at or
under CEILING. Written as 48 kHz mono 24-bit next to the source, which is kept.
Run: ~/.venvs/demucs/Scripts/python.exe -I Tools/level_voice.py"""
import numpy as np
import soundfile as sf
from scipy.signal import resample_poly

SRC = "Assets/Audio/Voice/voice_full_clean.wav"
OUT = "Assets/Audio/Voice/voice_full_leveled.wav"
TARGET = -22.0          # dBFS voiced RMS
CEILING = -1.0          # dBFS sample peak after the limiter
GATE = -45.0            # dBFS: a 20 ms frame above this is voiced (the same gate as SiteGreyboxBuilder.SpeechSpans)
BRIDGE = 0.6            # s: gaps shorter than this stay inside one phrase
MAX_GAIN, MIN_GAIN = 12.0, -6.0
RAMP = 0.08             # s: gain change between phrases, centred in the gap
KEEP = [(108.2, 110.0)]  # s: the leaked impact under the fall keeps 0 dB
FRAME = 0.02


def phrases(mono, sr):
    w = int(FRAME * sr)
    n = len(mono) // w
    rms = np.sqrt((mono[: n * w].reshape(n, w) ** 2).mean(axis=1))
    voiced = 20 * np.log10(rms + 1e-12) > GATE
    spans, start = [], None
    for i, v in enumerate(voiced):
        if v and start is None:
            start = i
        elif not v and start is not None:
            spans.append([start * FRAME, i * FRAME])
            start = None
    if start is not None:
        spans.append([start * FRAME, n * FRAME])
    merged = []
    for s in spans:
        if merged and s[0] - merged[-1][1] < BRIDGE:
            merged[-1][1] = s[1]
        else:
            merged.append(s)
    return [s for s in merged if s[1] - s[0] >= 0.12], rms, voiced


def main():
    x, sr = sf.read(SRC, always_2d=True, dtype="float64")
    mono = x.mean(axis=1)
    spans, rms, voiced = phrases(mono, sr)
    gains = []
    for a, b in spans:
        i, j = int(a / FRAME), int(b / FRAME)
        frames = rms[i:j][voiced[i:j]]
        level = 20 * np.log10(np.sqrt((frames ** 2).mean()) + 1e-12)
        g = float(np.clip(TARGET - level, MIN_GAIN, MAX_GAIN))
        if any(a < k1 and b > k0 for k0, k1 in KEEP):
            g = 0.0
        gains.append((a, b, level, g))

    # Gain curve in dB: each phrase's gain, ramps centred in the gaps, the first and last phrase held to the ends.
    t = np.arange(len(mono)) / sr
    curve = np.full(len(mono), gains[0][3] if gains else 0.0)
    for k, (a, b, _, g) in enumerate(gains):
        lo = 0.0 if k == 0 else (gains[k - 1][1] + a) / 2
        hi = t[-1] + 1 if k == len(gains) - 1 else (b + gains[k + 1][0]) / 2
        curve[(t >= lo) & (t < hi)] = g
    w = max(1, int(RAMP * sr))
    curve = np.convolve(np.pad(curve, (w // 2, w - w // 2 - 1), mode="edge"), np.ones(w) / w, mode="valid")
    y = mono * 10 ** (curve / 20)

    # 48 kHz first, then the limiter, so the ceiling holds on the samples Unity plays.
    y = resample_poly(y, 160, 147)
    sr2 = 48000
    ceiling = 10 ** (CEILING / 20)
    look = int(0.005 * sr2)
    peak = np.abs(y)
    # Needed gain per sample, then the minimum over the look-ahead window, then a 80 ms release.
    need = np.minimum(1.0, ceiling / np.maximum(peak, 1e-12))
    padded = np.pad(need, (0, look), constant_values=1.0)
    ahead = np.lib.stride_tricks.sliding_window_view(padded, look + 1).min(axis=1)[: len(y)]
    rel = np.exp(-1.0 / (0.08 * sr2))
    env = np.empty_like(ahead)
    g = 1.0
    for i, v in enumerate(ahead):
        g = v if v < g else v + (g - v) * rel
        env[i] = g
    y = y * env
    sf.write(OUT, y.astype(np.float32), sr2, subtype="PCM_24")

    print(f"{len(gains)} phrases; limiter reduced {np.count_nonzero(env < 0.999)} samples, min gain {20 * np.log10(env.min()):.1f} dB")
    for a, b, level, g in gains:
        print(f"  {a:7.2f}-{b:7.2f} s  voiced {level:6.1f} dBFS  gain {g:+5.1f} dB")
    print(f"peak {20 * np.log10(np.abs(y).max()):.2f} dBFS -> {OUT}")


if __name__ == "__main__":
    main()
