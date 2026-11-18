"""Cut per-line voice clips from the cleaned full voice track.
Usage: voice_clips.py <voice_full.wav> <out_dir>
Cut points were read by hand from a 40 ms envelope
of the cleaned track (quiet gaps between lines); 8 ms fade-in, 80 ms fade-out. Clips are mono, 48 kHz, 24-bit.
Prints each clip's start time in the mix (the time to schedule it at)."""
import sys, os
sys.stdout.reconfigure(encoding="utf-8")
import numpy as np
import soundfile as sf
from scipy.signal import resample_poly

LINES = [
    # name, start s, end s (cut points read from a 40 ms envelope at the quiet gaps), text
    ("vo_inner_A_01_cikma", 82.30, 83.46, "Çıkma!"),
    ("vo_inner_B_01_bir_sey_olmaz", 86.28, 87.16, "Bir şey olmaz."),
    ("vo_inner_A_02_ama_sistem_yok", 87.27, 88.78, "Ama sistem yok."),
    ("vo_inner_B_02_sisteme_gerek_yok", 88.78, 91.98, "Sisteme gerek yok, iki dakikada geç işte karşıya."),
    ("vo_inner_A_03_onceligin_guvenligin", 92.25, 93.98, "Önceliğin, güvenliğin."),
    ("vo_inner_B_03_isine_karisan_kimse_yok", 93.98, 95.38, "İşine karışan kimse yok."),
    ("vo_inner_B_04_sen_dikkat_edersin", 95.84, 97.30, "Sen dikkat edersin zaten."),
    ("vo_woman_hayatim_uyan", 112.26, 118.04, "Hayatım, hayatım uyan. Alarm çalmamış, geç kaldın. Hadi."),
]

src, out = sys.argv[1], sys.argv[2]
x, sr = sf.read(src, always_2d=True, dtype="float64")
mono = x.mean(1)
# One shared gain for all inner-voice clips keeps their balance as in the mix (voice A is
# quieter on purpose); the loudest inner clip peaks at -3 dBFS. The woman's clip is
# normalised on its own.
INNER_GAIN_DB = -3 - (-8.3)
os.makedirs(out, exist_ok=True)
for name, t0, t1, text in LINES:
    seg = mono[int(t0 * sr):int(t1 * sr)].copy()
    fi, fo = int(0.008 * sr), int(0.08 * sr)
    seg[:fi] *= np.linspace(0, 1, fi)
    seg[-fo:] *= np.linspace(1, 0, fo) ** 2
    seg = resample_poly(seg, 160, 147)
    src_peak = 20 * np.log10(np.abs(seg).max())
    gain_db = INNER_GAIN_DB if name.startswith("vo_inner") else -3 - src_peak
    seg *= 10 ** (gain_db / 20)
    sf.write(os.path.join(out, name + ".wav"), seg.astype("float32"), 48000, subtype="PCM_24")
    print(f"{name}: start {t0:.2f} s, end {t1:.2f} s, length {t1 - t0:.2f} s, "
          f"peak in mix {src_peak:.1f} dBFS gain {gain_db:+.1f} dB, clip peak {src_peak + gain_db:.1f} dBFS | {text}")
