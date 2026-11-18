"""Round 3 effects: fall rush v2 (3 variants) and boot skid v2 (2 variants).
Usage: build_v2.py <sources_dir> <out_dir>
Fall rush: 1.2 s, starts with a sharp kick transient, air rush rises fast (noise whose
bandwidth and level open within ~0.5 s, plus real wind pitched up), independent L/R
flutter, cloth flap layer; ends abruptly (5 ms) for the hard cut. Peak -3 dBFS.
Boot skid: wet rubber sole skidding a few cm on wet wood: a real skid/squeak take plus a
short wet smear layer (close rain-on-wood drops, band-limited) under it. Mono, peak -3 dBFS."""
import sys, os
sys.stdout.reconfigure(encoding="utf-8")
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
import audiolib as A
from scipy.signal import stft, istft, resample_poly

SRC, OUT = sys.argv[1], sys.argv[2]


def src(sid, t0=0.0, t1=None):
    return A.load(os.path.join(SRC, f"freesound_{sid}", f"{sid}.ogg"), t0, t1)


def pitch(x, semitones):
    r = 2 ** (semitones / 12)
    up, down = 1000, int(round(1000 * r))
    g = np.gcd(up, down)
    return resample_poly(x, up // g, down // g, axis=0)


def rms_n(v):
    return v / (np.sqrt(np.mean(v ** 2)) + 1e-12)


def fit(x, n):
    """Trim or zero-pad to n samples, same channel count."""
    if len(x) >= n:
        return x[:n]
    return np.vstack([x, np.zeros((n - len(x), x.shape[1]))])


def sweep_noise(n, rng, f0, f1, t_open, tilt=0.5):
    """Stereo noise whose low-pass corner rises from f0 to f1 over t_open seconds."""
    chans = []
    for _ in range(2):
        f, tt, Z = stft(rng.standard_normal(n), A.SR, nperseg=512)
        fc = f0 * (f1 / f0) ** np.clip(tt / t_open, 0, 1)
        shape = 1 / np.sqrt(1 + (f[:, None] / fc[None, :]) ** 6)
        shape /= (np.maximum(f, 60) / 60)[:, None] ** (tilt / 2)
        _, y = istft(Z * shape, A.SR, nperseg=512)
        chans.append(y[:n])
    return np.stack(chans, 1)


def flutter(n, rng, rate_hz, depth):
    """Independent slow random gain per channel (buffeting past each ear)."""
    m = A.lp(rng.standard_normal((n, 2)), rate_hz, 2)
    m = m / (np.abs(m).max() + 1e-12)
    return 1 + depth * m


def save(name, x, note):
    x = A.norm_peak(x, -3.0)
    A.write(os.path.join(OUT, name + ".wav"), x)
    print(f"{name}.wav | {len(x)/A.SR:.2f} s | {'stereo' if x.shape[1] == 2 else 'mono'} | "
          f"{A.lufs(x):.1f} LUFS | peak {A.peak_db(x):.1f} dBFS | {note}", flush=True)


# ---------------- fall rush v2 ----------------
DUR = 1.2
N = int(DUR * A.SR)
t = (np.arange(N) / A.SR)[:, None]

# kick transient: the plank snapping sideways under the feet (wood crack head + low body thump)
crack = A.mono(src(467014, 19.05, 19.30))
e_ = A.envelope(crack, 0.002)
on_ = int(np.argmax(e_ > e_.max() - 20)) * int(0.002 * A.SR)
crack = A.fade(crack[on_:on_ + int(0.07 * A.SR)], 0.0005, 0.05)   # one crack only, no stutter
thump_t = np.arange(int(0.12 * A.SR)) / A.SR
thump = (np.sin(2 * np.pi * (70 - 120 * thump_t) * thump_t) * np.exp(-thump_t / 0.03))[:, None]
kick = fit(np.hstack([crack, crack]), N) * 0.9 + fit(np.hstack([thump, thump]), N) * 0.7

# cloth: fabric flapping, sped up (faster flapping as speed builds)
cloth_src = {"a": (701647, 3.0, 5.0, 5), "b": (330638, 11.5, 13.5, 7), "c": (701647, 7.0, 9.0, 3)}

# real whoosh takes whose own rise fits the fall (start of each rise, seconds)
whoosh_src = {"a": (697432, 14.25), "b": (697432, 49.5), "c": (730959, 10.05)}

variants = {
    # name: (seed, noise open time, wind pitch, cloth level, flutter depth, low roar, note)
    "a": (11, 0.45, 5, 0.35, 0.35, 0.4, "balanced: fast air rush, light cloth"),
    "b": (12, 0.35, 6, 0.7, 0.55, 0.3, "more cloth flap and stronger L/R flutter"),
    "c": (13, 0.55, 3, 0.3, 0.3, 0.8, "darker: more low roar, slower opening"),
}
for v, (seed, t_open, wp, cl, fd, roar, note) in variants.items():
    wsid, w0 = whoosh_src[v]
    whoosh = fit(A.hp(src(wsid, w0, w0 + DUR), 40), N)
    rng = np.random.default_rng(seed)
    air = sweep_noise(N, rng, 350, 11000, t_open, tilt=0.6)
    wind = A.hp(pitch(src(344887, 3.0, 6.0), wp), 120)
    wind = fit(wind, N)
    low = fit(A.lp(A.hp(src(267899, 18.0, 20.0), 30), 400, 2), N)
    sid, a_, b_, st_ = cloth_src[v]
    cloth = fit(A.hp(pitch(A.mono(src(sid, a_, b_)), st_), 300), N)
    cloth = np.hstack([cloth, np.roll(cloth, int(0.004 * A.SR), axis=0)])
    # level: from -20 dB at the kick to full at ~0.7 s, still rising to the cut
    # every air layer is flattened by its own envelope, then follows one designed curve:
    # audible at once after the kick (-14 dB), full by ~0.55 s, still swelling to the cut
    rise = np.clip(t / 0.55, 0, 1) ** 1.2
    lvl = 0.2 + 0.7 * rise + 0.1 * np.clip((t - 0.55) / 0.65, 0, 1)

    def flat(v):
        e = A.lp(np.abs(v), 15, 2)
        return v / np.maximum(e, e.max() * 0.05)
    fl = flutter(N, rng, 18, fd)
    body = (0.35 * rms_n(air) + 0.7 * rms_n(flat(wind)) + roar * rms_n(flat(low))
            + 1.0 * rms_n(flat(whoosh))) * fl * lvl
    body += cl * rms_n(cloth) * lvl * np.clip(t / 0.25, 0, 1)
    ref = np.percentile(np.abs(body), 99.9)
    body = np.tanh(body / ref) * ref            # soften rare cloth spikes so the rush stays loud
    x = body + kick * (ref / (np.abs(kick).max() + 1e-12)) * 0.6   # kick a little under the rush peak
    x[:int(0.002 * A.SR)] *= np.linspace(0, 1, int(0.002 * A.SR))[:, None]
    x[-int(0.005 * A.SR):] *= np.linspace(1, 0, int(0.005 * A.SR))[:, None]   # the hard cut
    save(f"sfx_fall_rush_v2_{v}", x,
         f"kick: 467014 crack head + synth thump; air: {wsid} whoosh from {w0} s + shaped noise (synth) + 344887 wind +{wp} st"
         f" + 267899 low roar; cloth: {sid} +{st_} st; {note}")

# ---------------- boot skid v2 ----------------
wet = A.mono(A.hp(src(611421, 20.0, 22.0), 600))        # close rain drops on a wood deck


def skid(name, sid, a_, b_, st_, wet_lvl, note):
    x = A.mono(A.hp(src(sid, a_, b_), 90))
    x = pitch(x, st_) if st_ else x
    n = len(x)
    e = np.abs(x[:, 0])
    env = A.lp(e[:, None], 30, 2)
    env = env / (env.max() + 1e-12)
    smear = fit(wet, n) * env                       # wetness follows the skid's own envelope
    y = rms_n(x) + wet_lvl * rms_n(smear)
    save(name, A.fade(y, 0.003, 0.06), note)


def skid2(name, fric, squeak, wet_lvl, note):
    """Rubber friction scrape on wood + a short squeak on top + wet drops on the envelope."""
    f_ = A.mono(A.hp(src(*fric), 90))
    q_ = A.mono(A.hp(src(*squeak), 200))
    n = len(f_)
    q_ = fit(np.vstack([np.zeros((int(0.08 * A.SR), 1)), q_]), n)
    env = A.lp(np.abs(f_), 30, 2)
    env = env / (env.max() + 1e-12)
    smear = fit(wet, n) * env
    y = rms_n(f_) + 0.55 * rms_n(q_) + wet_lvl * rms_n(smear)
    save(name, A.fade(y, 0.003, 0.06), note)


skid2("sfx_boot_skid_v2_a", (844745, 29.5, 30.3), (88502, 1.6, 1.95), 0.2,
      "844745 MeanRaccoon 'rubber squeaking on wooden' 29.5-30.3 s (friction) + 88502 shakaharu squeak 1.6-1.95 s + 611421 wet drops")
skid2("sfx_boot_skid_v2_b", (641386, 1.55, 2.35), (88502, 4.6, 5.0), 0.2,
      "641386 WhiteFire43 'Foot Skid on Wood' 1.55-2.35 s (friction) + 88502 shakaharu squeak 4.6-5.0 s + 611421 wet drops")
