"""Generate the music bed (user decision 2026-12-09): a sparse, low drone with no melody, from `voices` to `kick`.
Our own synthesis, so no licence question. A seamless 40 s stereo loop: a low D (36.7 Hz) and its fifth and octave
as slowly beating pairs, a quiet upper partial that swells and fades, and a breath of low-passed noise. Every partial
completes a whole number of cycles in the loop (frequencies are multiples of 1/40 Hz), so the loop has no click.
Written at about -20 dBFS RMS: the scene sets the level (FilmAudio.droneLevel) and ducks it under the lines.
Run: ~/.venvs/demucs/Scripts/python.exe -I Tools/make_drone.py"""
import os
import numpy as np
import soundfile as sf
from scipy.signal import butter, sosfiltfilt

OUT = "Assets/Audio/Music/music_drone_loop.wav"
SR = 48000
LENGTH = 40.0
RMS_TARGET = -20.0


def snap(f):
    """Nearest frequency with a whole number of cycles in the loop."""
    return round(f * LENGTH) / LENGTH


def main():
    n = int(SR * LENGTH)
    t = np.arange(n) / SR
    out = np.zeros((n, 2))
    rng = np.random.default_rng(11)
    # (frequency Hz, level, beat partner offset Hz, slow swell cycles per loop)
    partials = [(36.7, 1.0, 0.10, 1), (55.0, 0.55, 0.075, 2), (73.4, 0.35, 0.125, 1), (110.0, 0.12, 0.05, 3), (146.8, 0.05, 0.1, 2)]
    for k, (f, level, beat, swell) in enumerate(partials):
        f1, f2 = snap(f), snap(f + beat)
        phase = rng.uniform(0, 2 * np.pi, 2)
        env = 0.65 + 0.35 * np.sin(2 * np.pi * swell * t / LENGTH + k)
        tone_l = np.sin(2 * np.pi * f1 * t + phase[0]) + 0.8 * np.sin(2 * np.pi * f2 * t + phase[1])
        tone_r = np.sin(2 * np.pi * f1 * t + phase[0] + 0.4) + 0.8 * np.sin(2 * np.pi * f2 * t + phase[1] - 0.4)
        out[:, 0] += level * env * tone_l
        out[:, 1] += level * env * tone_r
    # A breath of noise under 300 Hz, swelling twice per loop; filtered as a loop so it wraps cleanly.
    noise = rng.standard_normal((n, 2))
    sos = butter(2, 300, "lowpass", fs=SR, output="sos")
    noise = sosfiltfilt(sos, np.concatenate([noise, noise, noise]), axis=0)[n:2 * n]
    breath = 0.5 + 0.5 * np.sin(2 * np.pi * 2 * t / LENGTH - np.pi / 2)
    out += 0.25 * noise / noise.std() * breath[:, None] * 0.15
    rms = np.sqrt((out ** 2).mean())
    out *= 10 ** (RMS_TARGET / 20) / rms
    peak = np.abs(out).max()
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    sf.write(OUT, out.astype(np.float32), SR, subtype="PCM_24")
    seam = np.abs(out[0] - out[-1]).max()
    print(f"{OUT}: {LENGTH:.0f} s, RMS {RMS_TARGET} dBFS, peak {20 * np.log10(peak):.1f} dBFS, loop seam step {seam:.4f}")


if __name__ == "__main__":
    main()
