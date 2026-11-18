"""Search Freesound for CC0 sounds (public search page, no API key) and list candidates.
Usage: fs_search.py "<query>" [max_duration_s] [pages]
Prints id, user, duration, sample rate, downloads, rating, title."""
import sys, re, html, urllib.parse, urllib.request
sys.stdout.reconfigure(encoding="utf-8")
q = sys.argv[1]
maxd = float(sys.argv[2]) if len(sys.argv) > 2 else 1e9
pages = int(sys.argv[3]) if len(sys.argv) > 3 else 1
for p in range(1, pages + 1):
    url = ("https://freesound.org/search/?" + urllib.parse.urlencode({
        "q": q, "f": 'license:"Creative Commons 0"', "s": "Downloads (most first)", "page": p}))
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
    s = urllib.request.urlopen(req, timeout=30).read().decode("utf-8")
    for blk in s.split('class="bw-player"')[1:]:
        g = lambda k: (re.search(k + r'="([^"]*)"', blk) or [None, ""])[1]
        rating = (re.search(r'Average rating of ([0-9.]+)', blk) or [None, "-"])[1]
        d = float(g("data-duration") or 0)
        if d > maxd:
            continue
        print(f'{g("data-sound-id"):>7} {g("data-username")[:16]:16} {d:7.1f}s {float(g("data-samplerate") or 0)/1000:5.1f}k '
              f'dl {g("data-num-downloads"):>6} r {rating:4} {html.unescape(g("data-title"))[:70]}')
