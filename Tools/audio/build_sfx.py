"""Build the staged effect files from the downloaded CC0 sources (and a little synthesis).
Usage: build_sfx.py <sources_dir> <out_dir> [name ...]
<sources_dir> holds freesound_<id>/<id>.ogg folders made by fs_fetch.py.
Every output: 48 kHz, 24-bit WAV. Beds/loops: integrated loudness -30 LUFS, seamless
crossfaded loop. Placed (mono) loops and one-shots: peak -3 dBFS. Prints one line per file for the manifest."""
import sys, os
sys.stdout.reconfigure(encoding="utf-8")
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
import audiolib as A
from scipy.signal import resample_poly

SRC, OUT = sys.argv[1], sys.argv[2]
ONLY = set(sys.argv[3:])
RNG = np.random.default_rng(7)
LOG = []


def src(sid, t0=0.0, t1=None):
    return A.load(os.path.join(SRC, f"freesound_{sid}", f"{sid}.ogg"), t0, t1)


def pitch(x, semitones):
    """Pitch and speed change together (tape style) by resampling."""
    r = 2 ** (semitones / 12)
    up, down = 1000, int(round(1000 * r))
    g = np.gcd(up, down)
    return resample_poly(x, up // g, down // g, axis=0)


def swell(n, attack, release, shape=2.0):
    """Gain curve: rise over attack s, fall over release s (fractions of the file allowed)."""
    t = np.arange(n) / A.SR
    a = np.clip(t / attack, 0, 1) ** shape
    r = np.clip((n / A.SR - t) / release, 0, 1) ** shape
    return (a * r)[:, None]


def trim(x, rel_db=-35.0, pre=0.01):
    """Drop leading near-silence (below rel_db of the loudest 10 ms) before a one-shot."""
    e = A.envelope(x, 0.01)
    i = int(np.argmax(e > e.max() + rel_db))
    return x[max(int((i / 100 - pre) * A.SR), 0):]


def save(name, x, kind, note):
    if ONLY and name not in ONLY:
        return
    if kind == "bed":
        x = A.norm_lufs(x, -30.0)
    else:
        x = A.norm_peak(x, -3.0)
    path = os.path.join(OUT, name + ".wav")
    A.write(path, x)
    st = A.short_term(x) if len(x) > 3 * A.SR else (A.lufs(x),) * 3
    line = (f"{name}.wav | {len(x)/A.SR:.2f} s | {'stereo' if x.shape[1] == 2 else 'mono'} | "
            f"{A.lufs(x):.1f} LUFS int, short-term max {st[2]:.1f} | peak {A.peak_db(x):.1f} dBFS | {note}")
    print(line, flush=True)


def want(name):
    return not ONLY or name in ONLY


# ---------------- beds and loops (stereo unless placed) ----------------
if want("amb_rain_light_loop"):
    x = A.hp(src(380651, 0, 48.0), 60)
    save("amb_rain_light_loop", A.loop(x, 3.0), "bed", "380651 BonnyOrbit, 0-48 s, hp 60 Hz")

if want("amb_rain_heavy_loop"):
    x = A.hp(src(56311, 45.0, 105.0), 60)
    save("amb_rain_heavy_loop", A.loop(x, 3.0), "bed", "56311 Q.K., 45-105 s, hp 60 Hz")

if want("amb_rain_window_bedroom_loop"):
    # Rain heard from inside a room (161705, recorded indoors; a loud spot at 18.5-20.5 s is
    # skipped), softened slightly; sparse drop ticks on the glass made by gating a close
    # window-sill recording (394940) with random drop times (~2.5/s); a faint gutter drip (180949).
    a_ = A.hp(src(161705, 2.0, 18.5), 100)
    b_ = A.hp(src(161705, 20.5, 37.5), 100)
    xf = int(1.0 * A.SR)
    c_ = np.linspace(0, np.pi / 2, xf)[:, None]
    inside = np.vstack([a_[:-xf], a_[-xf:] * np.cos(c_) + b_[:xf] * np.sin(c_), b_[xf:]])
    n_ = min(len(inside), int(27 * A.SR))
    inside = A.shelf_lp(inside[:n_], 6000, 6)
    ticks = A.lp(A.hp(src(394940, 2.0, 32.0), 1200), 8000, 2)[:n_]
    g_ = np.zeros(n_)
    rng_ = np.random.default_rng(3)
    tt_ = 0.0
    while True:
        tt_ += rng_.exponential(0.4)
        if tt_ * A.SR >= n_ - 5000:
            break
        i_ = int(tt_ * A.SR)
        L_ = int(rng_.uniform(0.04, 0.09) * A.SR)
        g_[i_:i_ + L_] = np.maximum(g_[i_:i_ + L_], rng_.uniform(0.4, 1.0) * np.exp(-np.arange(L_) / (L_ / 3)))
    gut = A.lp(A.hp(src(180949, 0.0, 28.0), 200), 4000, 2)[:n_]
    def rms_(v):
        return v / np.sqrt(np.mean(v ** 2))
    x = rms_(inside) + 0.3 * rms_(ticks * g_[:, None]) + 0.1 * rms_(gut)
    save("amb_rain_window_bedroom_loop", A.loop(x, 2.0), "bed",
         "161705 allrealsound (rain from inside) + 394940 giddster (window-sill drops, sparse-gated) + 180949 jc144940 (gutter drip)")

if want("amb_wind_bed_loop"):
    x = A.hp(src(574566, 100.0, 195.0), 60)
    save("amb_wind_bed_loop", A.loop(x, 5.0), "bed",
         "574566 TRP (strong blustery wind, gusts), 100-195 s, hp 60 Hz, 5 s crossfade loop")

if want("amb_wind_howl_loop"):
    x = A.hp(src(405601, 0.0, 60.0), 70)
    save("amb_wind_howl_loop", A.loop(x, 4.0), "bed", "405601 DBlover (howling wind), 0-60 s, hp 70 Hz; tonal howl, optional")

if want("amb_traffic_below_loop"):
    x = A.hp(src(78377, 0.0, 93.0), 40)
    save("amb_traffic_below_loop", A.loop(x, 3.0), "bed", "78377 audible-edge, 0-93 s, hp 40 Hz")

if want("amb_bedroom_roomtone_loop"):
    x = src(507037, 0.0, 63.0)
    x = A.lp(A.hp(x, 30), 7000, 2)            # warm: soft top end
    save("amb_bedroom_roomtone_loop", A.loop(x, 3.0), "bed", "507037 v_hazard, 0-63 s, hp 30 Hz, lp 7 kHz")

if want("sfx_rain_on_plank_loop"):
    x = A.mono(A.hp(src(611421, 10.0, 43.0), 150))
    save("sfx_rain_on_plank_loop", A.loop(x, 3.0), "loop", "611421 cocaine (rain on wood deck), 10-43 s, mono, hp 150 Hz")

if want("sfx_tarp_flap_loop"):
    x = A.mono(A.hp(src(154794, 5.0, 38.0), 80))
    save("sfx_tarp_flap_loop", A.loop(x, 3.0), "loop", "154794 felix.blume (flag in wind), 5-38 s, mono, hp 80 Hz")

if want("sfx_plastic_sheet_flap_loop"):
    x = A.mono(A.hp(src(338214, 0.5, 25.5), 120))
    save("sfx_plastic_sheet_flap_loop", A.loop(x, 2.0), "loop", "338214 unreadpages (flapping plastic), 0.5-25.5 s, mono, hp 120 Hz")

# sfx_plank_groan_loop (slowed creaks) was dropped in round 2; replaced by the stress set below.

# ---------------- thunder (stereo, wide) ----------------
if want("thunder_distant_01"):
    x = A.lp(A.hp(src(446753, 0.5, 19.5), 25), 1800, 2)      # a bird call sits at 20-30 s
    save("thunder_distant_01", A.fade(x, 0.3, 5.0), "one", "446753 BlueDelta, 0.5-19.5 s, lp 1.8 kHz for distance")

if want("thunder_distant_02"):
    x = A.lp(A.hp(src(194364, 11.0, 45.0), 25), 1500, 2)
    save("thunder_distant_02", A.fade(x, 0.5, 8.0), "one", "194364 Dave Welsh, 11-45 s, lp 1.5 kHz for distance")

if want("thunder_close_crack"):
    x = A.hp(src(840628, 0.0, 13.5), 25)
    save("thunder_close_crack", A.fade(x, 0.002, 4.0), "one", "840628 loganzsound (closeup thunder strike), 0-13.5 s")

if want("lightning_near_crack"):
    x = A.hp(src(574412, 1.0, 9.0), 30)
    save("lightning_near_crack", A.fade(x, 0.002, 3.0), "one", "574412 TRP (big explosive close crack), 1-9 s")

# ---------------- wind one-shots ----------------
if want("sfx_wind_gust_01"):
    x = A.mono(A.hp(src(146932, 0.2, 6.0), 80))
    save("sfx_wind_gust_01", A.fade(x, 0.05, 1.0), "one", "146932 crashoverride6 (wind gust), 0.2-6 s, mono")

for i, (a, b) in enumerate([(2.0, 7.0), (9.0, 14.5), (13.5, 19.0)], 2):
    nm = f"sfx_wind_gust_0{i}"
    if want(nm):
        x = A.mono(A.hp(src(344887, a, b), 80))
        x = x * swell(len(x), 1.4, 2.2, 1.6)
        save(nm, x, "one", f"344887 lextrack (strong wind), {a}-{b} s, mono, swell envelope")

if want("sfx_gust_nape"):
    # Close gust behind the head. Two decorrelated takes of close air on a mic (L/R),
    # head-shadowed (less top end) because it comes from behind, slightly offset in time.
    # real wind (344887) as the air, plus a little close mic buffeting (20108, click-free part)
    L = A.mono(A.hp(src(344887, 3.0, 6.2), 150))[:153599] + 0.25 * A.mono(A.lp(src(20108, 1.5, 4.7), 300, 2))[:153599]
    R = A.mono(A.hp(src(344887, 11.0, 14.2), 150))[:153599] + 0.25 * A.mono(A.lp(src(20108, 6.0, 9.2), 300, 2))[:153599]
    m_ = min(len(L), len(R))
    L, R = L[:m_], R[:m_]
    env = swell(m_, 0.7, 1.9, 1.8)
    L, R = A.shelf_lp(L * env, 3500, 8), A.shelf_lp(R * env, 3500, 8)
    d = int(0.0004 * A.SR)                    # 0.4 ms: from slightly behind-left
    R = np.vstack([np.zeros((d, 1)), R[:-d]])
    st = np.hstack([L, R * 0.9])
    save("sfx_gust_nape_stereo", st, "one", "344887 lextrack (two 3.2 s takes, L/R) + 20108 cognito perceptum lp 300 Hz (buffeting), swell, head-shadow shelf")
    save("sfx_gust_nape_L", L, "one", "left layer of sfx_gust_nape_stereo")
    save("sfx_gust_nape_R", R, "one", "right layer of sfx_gust_nape_stereo")

if want("sfx_fall_wind_rush"):
    # Rising rush for the drop: starts at kick, full at cut (+0.9 s); the scene cuts it hard.
    # Layers: real strong wind (344887) pitched up as speed builds, low air rumble (267899),
    # and decorrelated noise whose bandwidth opens from 500 Hz to 9 kHz with fast buffeting.
    dur = 3.0
    n = int(dur * A.SR)
    t = (np.arange(n) / A.SR)[:, None]
    rise = np.clip(t / 1.2, 0, 1)
    wind = A.hp(pitch(src(344887, 3.0, 7.5), 4), 80)[:n]
    rum = A.hp(src(267899, 18.0, 21.0), 30)[:n]
    noise = RNG.standard_normal((n, 2))
    from scipy.signal import stft as _stft, istft as _istft
    chans = []
    for c in range(2):
        f, tt, Z = _stft(noise[:, c], A.SR, nperseg=1024)
        fc = 500 + 8500 * np.clip(tt / 1.2, 0, 1) ** 1.5    # opening bandwidth
        shape = 1 / np.sqrt(1 + (f[:, None] / fc[None, :]) ** 4) / np.sqrt(np.maximum(f, 40) / 40)[:, None]
        _, y = _istft(Z * shape, A.SR, nperseg=1024)
        chans.append(y[:n])
    noise = np.stack(chans, 1)
    buff = 1 + 0.35 * A.lp(RNG.standard_normal((n, 1)), 14, 2) / 0.05
    buff = np.clip(buff, 0.3, 1.8)
    def nrm(v):
        return v / (np.sqrt(np.mean(v ** 2)) + 1e-12)
    x = (0.8 * nrm(wind) + 0.5 * nrm(rum) + 0.6 * nrm(noise) * buff) * (0.04 + 0.96 * rise ** 2.2)
    save("sfx_fall_wind_rush", A.fade(x, 0.01, 0.02), "one",
         "344887 lextrack (+4 st) + 267899 ChemiCatz + shaped noise (synth), rises to full at 1.2 s, 3 s")

# ---------------- plank ----------------
creaks = [(506665, 0.0, 1.1), (802582, 0.0, 0.8), (649076, 0.75, 1.45), (649076, 2.25, 2.95),
          (502507, 0.0, 1.0), (502507, 2.1, 3.45), (649076, 0.2, 1.5), (649076, 7.6, 9.0)]
for i, (sid, a, b) in enumerate(creaks, 1):
    nm = f"sfx_plank_creak_{i:02d}"
    if want(nm):
        x = A.mono(A.hp(src(sid, a, b), 60))
        save(nm, A.fade(trim(x), 0.004, 0.08), "one", f"{sid}, {a}-{b} s, mono")

# Wood stress one-shots for random-pitch sequencing under the sway (replaces the groan loop).
stress = [(698824, 33.15, 34.05, 0), (698824, 35.10, 35.95, 0), (698824, 0.30, 1.65, 0),
          (698824, 3.35, 4.40, 0), (467014, 19.05, 19.85, 0), (467014, 22.00, 22.55, 0),
          (649076, 0.20, 1.50, -3), (506665, 0.00, 1.10, -4)]
for i, (sid, a, b, st_) in enumerate(stress, 1):
    nm = f"sfx_plank_stress_{i:02d}"
    if want(nm):
        x = A.mono(A.hp(src(sid, a, b), 50))
        x = pitch(x, st_) if st_ else x
        save(nm, A.fade(trim(x), 0.004, 0.08), "one", f"{sid}, {a}-{b} s, mono" + (f", pitched {st_} st" if st_ else ""))

squeaks = [(88502, 1.45, 1.95, 0), (88502, 2.4, 2.85, -1), (88502, 4.55, 5.05, 0), (187343, 0.0, 0.4, 0)]
for i, (sid, a, b, st_) in enumerate(squeaks, 1):
    nm = f"sfx_boot_squeak_{i:02d}"
    if want(nm):
        x = A.mono(A.hp(src(sid, a, b), 120))
        x = pitch(x, st_) if st_ else x
        save(nm, A.fade(trim(x), 0.003, 0.05), "one", f"{sid}, {a}-{b} s, mono, pitched {st_} st")

# ---------------- grit ----------------
if want("sfx_grit_roll_edge"):
    x = A.mono(A.hp(src(398698, 0.0, 1.0), 150))
    save("sfx_grit_roll_edge", A.fade(x, 0.002, 0.1), "one", "398698 bbrocer (slow pebble tumble), mono")

for i, (a, b) in enumerate([(0.1, 1.2), (1.35, 2.3), (2.95, 3.75)], 1):
    nm = f"sfx_grit_hit_street_{i:02d}"
    if want(nm):
        x = A.mono(A.hp(src(734669, a, b), 200))
        x = A.lp(x, 6000, 2)                  # 9 m away: a little top end lost
        save(nm, A.fade(trim(x), 0.002, 0.08), "one", f"734669 Vrymaa (pebbles), {a}-{b} s, mono, lp 6 kHz")

# ---------------- street ----------------
if want("sfx_car_pass_wet_01"):
    x = A.mono(A.hp(src(462862), 30))
    save("sfx_car_pass_wet_01", A.fade(x, 0.3, 0.8), "one", "462862 Breviceps (passing car, wet road), mono")

if want("sfx_car_pass_wet_02"):
    x = A.mono(A.hp(src(399822, 6.0, 30.0), 30))
    save("sfx_car_pass_wet_02", A.fade(x, 2.0, 3.0), "one", "399822 BonnyOrbit (cars in rainy street), 6-30 s, mono")

if want("sfx_car_pass_wet_03"):
    x = A.mono(A.hp(src(174820, 20.0, 31.0), 30))
    save("sfx_car_pass_wet_03", A.fade(x, 1.5, 2.0), "one", "174820 goose278 (cars close, wet road), 20-31 s, mono")

if want("sfx_truck_pass_spray"):
    x = A.mono(A.hp(src(648786, 78.0, 92.0), 25))
    save("sfx_truck_pass_spray", A.fade(x, 2.0, 2.5), "one", "648786 klau78 (cars and trucks, wet road), 78-92 s, mono")

if want("sfx_car_horn_01"):
    x = A.mono(A.hp(src(182474, 0.25, 1.6), 150))
    save("sfx_car_horn_01", A.fade(x, 0.01, 0.25), "one", "182474 keweldog (car horn), 0.25-1.6 s, mono")

# ---------------- seagull ----------------
if want("sfx_seagull_call_01"):
    x = A.mono(A.hp(src(263786), 300))
    save("sfx_seagull_call_01", A.fade(x, 0.003, 0.05), "one", "263786 steaq (single call), mono")

if want("sfx_seagull_call_02"):
    x = A.mono(A.hp(src(538016, 8.2, 11.2), 300))
    save("sfx_seagull_call_02", A.fade(x, 0.05, 0.4), "one", "538016 Canardo55 (Herring Gull 1), 8.2-11.2 s, mono")

if want("sfx_seagull_takeoff_wings"):
    x = A.mono(A.hp(src(241032, 0.1, 2.6), 100))
    save("sfx_seagull_takeoff_wings", A.fade(x, 0.005, 0.3), "one", "241032 flashdeejay (bird flying away), mono")

# ---------------- heartbeat ----------------
if want("sfx_heartbeat_single"):
    x = A.mono(src(369017, 0.0, 120.0))
    e = A.envelope(x, 0.01)
    on = int(np.argmax(e > e.max() - 30)) / 100           # first beat onset
    one = A.mono(src(369017, max(on - 0.03, 0), on + 0.75))
    save("sfx_heartbeat_single", A.fade(A.hp(one, 20), 0.003, 0.1), "one", "369017 patobottos (heartbeats 61 bpm), one lub-dub")

if want("amb_heartbeat_calm_loop") or want("amb_heartbeat_tense_loop"):
    one = A.mono(src(369017, 0.0, 120.0))
    e = A.envelope(one, 0.01)
    on = int(np.argmax(e > e.max() - 30)) / 100
    beat = A.fade(A.hp(A.mono(src(369017, max(on - 0.03, 0), on + 0.75)), 20), 0.003, 0.1)
    for nm, bpm, nbeats in [("amb_heartbeat_calm_loop", 58, 8), ("amb_heartbeat_tense_loop", 96, 16)]:
        per = int(60 / bpm * A.SR)
        y = np.zeros((per * nbeats, 1))
        for k in range(nbeats):
            amp = 10 ** (RNG.normal(0, 0.6) / 20)              # small natural variation
            j = k * per + max(0, int(RNG.normal(0.006, 0.004) * A.SR))
            idx = (j + np.arange(len(beat))) % len(y)     # wrap the tail: seamless loop
            y[idx] += beat * amp
        save(nm, y, "loop", f"sequenced from 369017 single beat, {bpm} bpm, {nbeats} beats, seamless")

# ---------------- bedroom ----------------
if want("sfx_slippers_walk_away"):
    x = A.mono(A.hp(src(208878, 0.0, 7.0), 60))
    n = len(x)
    t = np.arange(n) / A.SR
    g = 10 ** (-(t / 7.0) * 16 / 20)                     # -16 dB over the walk
    near = x[:, 0] * g
    far = A.lp(x, 2500, 2)[:, 0] * g
    w = np.clip(t / 7.0, 0, 1)
    y = (near * (1 - w) + far * w)[:, None]
    save("sfx_slippers_walk_away", A.fade(y, 0.05, 1.0), "one", "208878 Yuval (soft slippers), 0-7 s, mono, baked recede (-16 dB, top end falls)")

if want("sfx_door_left_ajar"):
    x = A.mono(A.hp(src(125957, 0.0, 3.7), 60))
    save("sfx_door_left_ajar", A.fade(x, 0.005, 0.3), "one", "125957 Ryding (opening a creaking door), mono")
