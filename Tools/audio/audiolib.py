"""Shared helpers for the audio build scripts: load/resample, filters, fades, loops,
BS.1770 loudness, normalisation, WAV writing and spectrogram PNGs (no extra packages)."""
import struct, zlib
import numpy as np
import soundfile as sf
from scipy.signal import resample_poly, butter, sosfilt, sosfiltfilt, lfilter, stft

SR = 48000


def load(path, t0=0.0, t1=None):
    """Read a file as float64 (n, ch) at 48 kHz, optionally only [t0, t1] seconds."""
    x, sr = sf.read(path, always_2d=True, dtype="float64")
    x = x[int(t0 * sr):(int(t1 * sr) if t1 else None)]
    if sr != SR:
        g = np.gcd(SR, sr)
        x = resample_poly(x, SR // g, sr // g, axis=0)
    return x


def mono(x):
    return x.mean(1, keepdims=True) if x.shape[1] > 1 else x


def stereo(x):
    return np.repeat(x, 2, axis=1) if x.shape[1] == 1 else x


def hp(x, f, order=4):
    return sosfiltfilt(butter(order, f, "hp", fs=SR, output="sos"), x, axis=0)


def lp(x, f, order=4):
    return sosfiltfilt(butter(order, f, "lp", fs=SR, output="sos"), x, axis=0)


def shelf_lp(x, f, depth_db):
    """Soft high cut: mix of the low-passed signal and the original (depth_db at high freq)."""
    g = 10 ** (-depth_db / 20)
    return lp(x, f, 2) * (1 - g) + x * g


def fade(x, fin=0.005, fout=0.05, curve=2.0):
    x = x.copy()
    a, b = int(fin * SR), int(fout * SR)
    if a:
        x[:a] *= (np.linspace(0, 1, a) ** curve)[:, None]
    if b:
        x[-b:] *= (np.linspace(1, 0, b) ** curve)[:, None]
    return x


def loop(x, xf=2.0):
    """Seamless loop: the last xf seconds are equal-power crossfaded into the start."""
    n = int(xf * SR)
    body = x[:-n].copy()
    t = np.linspace(0, np.pi / 2, n)[:, None]
    body[:n] = x[-n:] * np.cos(t) + x[:n] * np.sin(t)
    return body


def _kweight(x):
    # ITU-R BS.1770 K-weighting at 48 kHz
    b1, a1 = [1.53512485958697, -2.69169618940638, 1.19839281085285], [1.0, -1.69065929318241, 0.73248077421585]
    b2, a2 = [1.0, -2.0, 1.0], [1.0, -1.99004745483398, 0.99007225036621]
    return lfilter(b2, a2, lfilter(b1, a1, x, axis=0), axis=0)


def _blocks(x, win, hop):
    y = _kweight(x)
    n, w, h = len(y), int(win * SR), int(hop * SR)
    ms = []
    for i in range(0, max(n - w, 0) + 1, h):
        ms.append(np.sum(np.mean(y[i:i + w] ** 2, axis=0)))
    return np.array(ms) + 1e-20


def lufs(x):
    """Integrated loudness (BS.1770-4, absolute and relative gating)."""
    ms = _blocks(x, 0.4, 0.1)
    l = -0.691 + 10 * np.log10(ms)
    ms = ms[l > -70]
    if not len(ms):
        return -100.0
    rel = -0.691 + 10 * np.log10(ms.mean()) - 10
    ms = ms[-0.691 + 10 * np.log10(ms) > rel]
    return -0.691 + 10 * np.log10(ms.mean())


def short_term(x):
    """Short-term loudness (3 s windows, 1 s hop): (min, median, max) LUFS."""
    l = -0.691 + 10 * np.log10(_blocks(x, 3.0, 1.0))
    return l.min(), np.median(l), l.max()


def peak_db(x):
    return 20 * np.log10(np.abs(x).max() + 1e-20)


def norm_peak(x, db=-3.0):
    return x * 10 ** ((db - peak_db(x)) / 20)


def norm_lufs(x, target=-30.0, ceiling=-1.0):
    y = x * 10 ** ((target - lufs(x)) / 20)
    if peak_db(y) > ceiling:
        raise ValueError(f"peak {peak_db(y):.1f} dBFS over ceiling after loudness normalisation")
    return y


def write(path, x):
    sf.write(path, x.astype("float32"), SR, subtype="PCM_24")


def spectrogram_png(x, path, fmax=16000, width=900, height=300, db_range=80):
    """Log-magnitude spectrogram (mono mix) as a grayscale PNG, time left to right."""
    m = x.mean(1) if x.ndim > 1 else x
    hop = max(len(m) // width, 64)
    f, t, Z = stft(m, SR, nperseg=2048, noverlap=max(2048 - hop, 0))
    keep = f <= fmax
    S = 20 * np.log10(np.abs(Z[keep]) + 1e-12)
    S = np.clip((S - (S.max() - db_range)) / db_range, 0, 1)
    rows = np.linspace(0, S.shape[0] - 1, height).astype(int)[::-1]
    cols = np.linspace(0, S.shape[1] - 1, min(width, S.shape[1])).astype(int)
    img = (255 * (1 - S[np.ix_(rows, cols)])).astype(np.uint8)
    h, w = img.shape
    raw = b"".join(b"\x00" + img[r].tobytes() for r in range(h))
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 0, 0, 0, 0)) + \
        chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
    with open(path, "wb") as fh:
        fh.write(png)


def envelope(x, step=0.1):
    """RMS level in dB per step seconds (mono)."""
    m = x.mean(1) if x.ndim > 1 else x
    n = int(step * SR)
    k = len(m) // n
    return 20 * np.log10(np.sqrt((m[:k * n].reshape(k, n) ** 2).mean(1)) + 1e-12)
