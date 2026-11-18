"""Loudness-match the placed voice clips (package 5 fix): each clip gets one static gain so its voiced part sits at
the target RMS (B and the woman -20 dBFS, the safety voice A 2 dB under), capped so the peak stays at or under -1 dBFS.
Writes Assets/Audio/Voice/Matched/<same name>.wav (24-bit); the originals are kept.
Run: ~/.venvs/demucs/Scripts/python.exe -I Tools/match_voices.py"""
import glob, os, numpy as np, soundfile as sf

SRC, OUT = "Assets/Audio/Voice", "Assets/Audio/Voice/Matched"
TARGET = {"vo_inner_A": -22.0, "vo_inner_B": -20.0, "vo_woman": -20.0}
PEAK_CEILING = -1.0


def voiced_rms_db(mono, sr):
    w = int(0.05 * sr)
    frames = np.array([np.sqrt((mono[i:i + w] ** 2).mean()) for i in range(0, len(mono) - w, w)])
    db = 20 * np.log10(frames + 1e-12)
    voiced = frames[db > db.max() - 30]   # frames within 30 dB of the loudest: the speech, not the gaps
    return 20 * np.log10(np.sqrt((voiced ** 2).mean()))


os.makedirs(OUT, exist_ok=True)
for path in sorted(glob.glob(f"{SRC}/vo_*.wav")):
    name = os.path.basename(path)
    target = next(v for k, v in TARGET.items() if name.startswith(k))
    x, sr = sf.read(path, always_2d=True, dtype="float64")
    rms = voiced_rms_db(x.mean(axis=1), sr)
    peak = 20 * np.log10(np.abs(x).max())
    gain = min(target - rms, PEAK_CEILING - peak)
    y = x * 10 ** (gain / 20)
    sf.write(f"{OUT}/{name}", y, sr, subtype="PCM_24")
    print(f"{name:45s} voiced {rms:6.1f} -> {rms + gain:6.1f} dBFS (gain {gain:+5.1f} dB, peak {peak + gain:5.1f})")
