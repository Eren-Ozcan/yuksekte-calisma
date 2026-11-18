"""Download the high-quality OGG preview of Freesound sounds after checking each is CC0.
Usage: fs_fetch.py <dest_root> <sound_id> [<sound_id> ...]
Creates <dest_root>/freesound_<id>/ (skipped if it exists), writes <id>.ogg and source.txt
(URL, title, author, licence). Sounds whose page does not state CC0 are skipped.
Downloaded files are data only: nothing in them is executed."""
import sys, os, re, html, urllib.request

sys.stdout.reconfigure(encoding="utf-8")
root = sys.argv[1]
UA = {"User-Agent": "Mozilla/5.0"}


def fetch(sid):
    d = os.path.join(root, f"freesound_{sid}")
    if os.path.exists(d):
        print("exists", d)
        return
    r = urllib.request.urlopen(urllib.request.Request(f"https://freesound.org/s/{sid}/", headers=UA), timeout=30)
    page = r.geturl()
    s = r.read().decode("utf-8")
    user = page.rstrip("/").split("/")[-3]
    if "publicdomain/zero" not in s:
        print(f"NOT CC0, skipped: {page}")
        return
    m = re.search(r'https://cdn\.freesound\.org/previews/[0-9]+/' + sid + r'_[0-9]+-[hl]q\.ogg', s)
    ogg_url = m.group(0).replace("-lq.ogg", "-hq.ogg")
    title = html.unescape((re.search(r'<meta property="og:title" content="([^"]*)"', s) or [None, "?"])[1])
    data = urllib.request.urlopen(urllib.request.Request(ogg_url, headers=UA), timeout=60).read()
    os.makedirs(d)
    out = os.path.join(d, f"{sid}.ogg")
    with open(out, "wb") as f:
        f.write(data)
    with open(os.path.join(d, "source.txt"), "wb") as f:
        f.write(f"url: {page}\ntitle: {title}\nauthor: {user}\nlicence: CC0 1.0 (checked on page)\n"
                f"file: high-quality OGG preview {ogg_url}\n".encode("utf-8"))
    print(sid, user, len(data), title)


for sid in sys.argv[2:]:
    try:
        fetch(sid)
    except Exception as e:
        print("FAILED", sid, e)
