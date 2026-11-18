"""Tag many audio files with the audio-listen tool's AudioSet tagger (model loaded once).
Usage: tag_files.py <listen_tools_dir> <win_s>[:<max_s>] <file> [<file> ...]
For each file: duration, loudness, and the labels averaged over all windows (top 6),
plus the strongest single-window labels. Only the first max_s (default 30) seconds of each file are tagged. Uses listen.py's own load/to_wav/tag functions."""
import sys, pathlib, tempfile, collections
sys.stdout.reconfigure(encoding="utf-8")
sys.path.insert(0, sys.argv[1])
import listen  # noqa: E402
import numpy as np  # noqa: E402

w_, _, m_ = sys.argv[2].partition(":")
win = float(w_)
MAXS = float(m_) if m_ else 30.0  # seconds per file that are tagged
_cache = {}
_orig = listen.tag


def tag_once(audio):
    # reuse the model between files by patching the from_pretrained calls through a cache
    return _orig(audio, win, win / 2, 0.03)


from transformers import ASTFeatureExtractor, ASTForAudioClassification  # noqa: E402
_fe = ASTFeatureExtractor.from_pretrained(listen.AST_MODEL)
_m = ASTForAudioClassification.from_pretrained(listen.AST_MODEL).eval()
ASTFeatureExtractor.from_pretrained = classmethod(lambda cls, *a, **k: _fe)
ASTForAudioClassification.from_pretrained = classmethod(lambda cls, *a, **k: _m)

for f in sys.argv[3:]:
    p = pathlib.Path(f)
    with tempfile.TemporaryDirectory() as td:
        w = pathlib.Path(td) / "a.wav"
        listen.to_wav(p, w)
        a = listen.load(w)
    a = a[:int(listen.SR * MAXS)]
    rows = tag_once(a)
    acc = collections.defaultdict(float)
    best = {}
    for t, db, sp, sfx in rows:
        acc["Speech"] += sp
        for lab, sc in sfx:
            acc[lab] += sc
            best[lab] = max(best.get(lab, 0), sc)
    n = max(len(rows), 1)
    avg = sorted(((v / n, k) for k, v in acc.items()), reverse=True)[:6]
    pk = sorted(((v, k) for k, v in best.items()), reverse=True)[:4]
    rms = 20 * np.log10(np.sqrt(np.mean(a ** 2)) + 1e-9)
    print(f"{p.name}: {len(a)/listen.SR:.1f}s {rms:.0f} dB | avg: " +
          ", ".join(f"{k} {v:.2f}" for v, k in avg) + " | peak: " + ", ".join(f"{k} {v:.2f}" for v, k in pk), flush=True)
