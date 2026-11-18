# Voice-over-bed margin per section from the two mix stems (package 8). Run in the demucs venv:
#   python Tools/mix_margin.py Logs/audio/film_mix_voice.wav Logs/audio/film_mix_bed.wav <voice film start s> <bed film start s>
import sys, numpy as np, soundfile as sf
from scipy.signal import lfilter
def load(p):
    x, sr = sf.read(p, always_2d=True, dtype='float64'); return x, sr
v, sr = load(sys.argv[1]); b, _ = load(sys.argv[2])
vs, bs = float(sys.argv[3]), float(sys.argv[4])
v = v[int(vs*sr):]; b = b[int(bs*sr):]
n = min(len(v), len(b)); v, b = v[:n], b[:n]
b1=[1.53512485958697,-2.69169618940638,1.19839281085285]; a1=[1,-1.69065929318241,0.73248077421585]
b2=[1.0,-2.0,1.0]; a2=[1,-1.99004745483398,0.99007225036621]
kw = lambda x: lfilter(b2,a2,lfilter(b1,a1,x,axis=0),axis=0)
kv, kb = kw(v), kw(b)
blk, hop = int(0.4*sr), int(0.1*sr)
idx = range(0, n-blk, hop)
pv = np.array([(kv[i:i+blk]**2).mean(0).sum() for i in idx]); pb = np.array([(kb[i:i+blk]**2).mean(0).sum() for i in idx])
t = np.array([i/sr + 0.2 for i in idx])
lv = 10*np.log10(pv+1e-20)
speech = lv > -45
sections = [("start", 0, 45.5), ("plank", 45.5, 80.7), ("voices", 80.7, 97.6), ("plank end", 97.6, 108.3), ("bedroom", 113.6, 126.5)]
print("section      speech s   voice LUFS-ish  bed   margin dB   worst 10%% frames dB")
for name, a, z in sections:
    m = speech & (t >= a) & (t < z)
    if m.sum() == 0: print(name, "no speech"); continue
    V = 10*np.log10(pv[m].mean()); B = 10*np.log10(pb[m].mean())
    fr = 10*np.log10(pv[m]+1e-20) - 10*np.log10(pb[m]+1e-20)
    print("%-10s %8.1f %12.1f %8.1f %9.1f %12.1f" % (name, m.sum()*0.1, V-0.691, B-0.691, V-B, np.percentile(fr, 10)))
m = speech
fr = 10*np.log10(pv[m]+1e-20) - 10*np.log10(pb[m]+1e-20)
print("all speech: margin %.1f dB, 10th pct %.1f dB, frames under 6 dB: %d of %d" % (10*np.log10(pv[m].mean()/pb[m].mean()), np.percentile(fr,10), (fr<6).sum(), m.sum()))
bad = t[m][fr < 6]
if len(bad): print("under 6 dB at:", " ".join("%.1f" % x for x in bad[:60]))
