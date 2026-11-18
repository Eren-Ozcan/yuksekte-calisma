import sys, numpy as np, soundfile as sf, torch
from scipy.signal import resample_poly
from demucs.pretrained import get_model
from demucs.apply import apply_model
src, out = sys.argv[1], sys.argv[2]
x, sr = sf.read(src, always_2d=True, dtype="float32")
print("in", sr, x.shape)
y = resample_poly(x, 147, 640, axis=0).astype("float32") if sr == 192000 else x
sr2 = 44100
model = get_model("htdemucs_ft")
model.eval()
wav = torch.from_numpy(y.T.copy())
ref = wav.mean(0)
wav = (wav - ref.mean()) / ref.std()
with torch.no_grad():
    srcs = apply_model(model, wav[None], device="cpu", shifts=1, split=True, overlap=0.25, progress=True)[0]
srcs = srcs * ref.std() + ref.mean()
names = model.sources
voc = srcs[names.index("vocals")].numpy().T
rest = (srcs.sum(0) - srcs[names.index("vocals")]).numpy().T
sf.write(f"{out}/voice.wav", voc, sr2, subtype="PCM_24")
sf.write(f"{out}/background.wav", rest, sr2, subtype="PCM_24")
sf.write(f"{out}/mix_44k.wav", y, sr2, subtype="PCM_24")
print("done", names)
