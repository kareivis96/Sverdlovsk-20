"""Вторая половина sounds.py: выбор дублей, нарезка, громкость, петли. Слух здесь заменяют замеры, поэтому правила простые и проверяемые."""
import json, struct, zlib
from pathlib import Path
import numpy as np
from sounds import SR, read_wav, write_wav

HOP = 220  # 5 мс
LEVEL = json.loads((Path(__file__).resolve().parent / "sounds-level.json").read_text(encoding="utf-8")) if (Path(__file__).resolve().parent / "sounds-level.json").exists() else {}


def fft_filter(a, curve):
    n = a.shape[-1]; m = 1 << int(np.ceil(np.log2(n * 2))); f = np.fft.rfftfreq(m, 1 / SR)
    return np.fft.irfft(np.fft.rfft(a, m, axis=-1) * curve(f), m, axis=-1)[..., :n]


def hipass(a, hz): return fft_filter(a, lambda f: 1 / np.sqrt(1 + (hz / np.maximum(f, 1e-3)) ** 4))
def lopass(a, hz): return fft_filter(a, lambda f: 1 / np.sqrt(1 + (f / hz) ** 4))


def weigh(a):
    """Частотная поправка K из ITU-R BS.1770: приближает громкость к слышимой."""
    def k(f):
        s = 1 / (1 + (38 / np.maximum(f, 1e-3)) ** 2); return s * (1 + (10 ** (4 / 20) - 1) / (1 + (1500 / np.maximum(f, 1e-3)) ** 4))
    return fft_filter(a, k)


def loud(a, win=.1):
    """Самое громкое окно в 100 мс, дБ."""
    x = (weigh(np.atleast_2d(a)) ** 2).mean(0); n = int(win * SR); x = np.pad(x, (0, max(0, n - len(x)))); c = np.cumsum(np.concatenate([[0], x])); return 10 * np.log10(max(1e-12, ((c[n:] - c[:-n]) / n).max()))


def env(a):
    x = np.abs(np.atleast_2d(a)).max(0); n = len(x) // HOP; return x[:n * HOP].reshape(n, HOP).max(1) if n else np.zeros(1)


def onsets(e, floor=.1, gap=16):
    """Начала отдельных звуков: подъём заметно выше того, что было за 40 мс до этого."""
    out = []; top = e.max()
    for i in range(len(e)):
        before = e[max(0, i - 8):max(0, i - 1)]; b = before.min() if len(before) else 0
        if e[i] > floor * top and e[i] > 2.6 * (b + top * .004) and (not out or i - out[-1] > gap): out.append(i)
    return out or [int(e.argmax())]


def start(a, e, i):
    """Начало звука по отсчётам: чуть раньше места, где он выходит из тишины."""
    j = i
    while j > 0 and e[j - 1] > e[i] * .12 and i - j < 8: j -= 1
    return max(0, j * HOP - 90)


def shape(a, fade=.25, tail=-52):
    """Обрезает тишину в конце и гасит хвост."""
    e = env(a); live = np.nonzero(e > e.max() * 10 ** (tail / 20))[0]; n = min(a.shape[1], (live[-1] + 4) * HOP) if len(live) else a.shape[1]; a = a[:, :n].copy()
    k = max(int(.012 * SR), int(n * fade)); k = min(k, n); a[:, n - k:] *= (np.cos(np.linspace(0, np.pi, k)) + 1) / 2; h = min(60, n); a[:, :h] *= np.linspace(0, 1, h); return a


def centroid(a):
    s = np.abs(np.fft.rfft(a.mean(0) * np.hanning(a.shape[1]))) ** 2; f = np.fft.rfftfreq(a.shape[1], 1 / SR); return float((s * f).sum() / (s.sum() + 1e-12))


def level(a, key, s, limit=.97, win=.1):
    """Громкость как у прежнего звука с тем же ключом: громкости в игре подобраны под неё. Пики выше предела мягко сжимаются."""
    if s["kind"] == "loop": win = 1.0
    want = s.get("db", LEVEL.get(key, -20)); a = a * 10 ** ((want - loud(a, win)) / 20)
    for _ in range(4):
        if np.abs(a).max() <= limit: break
        a = np.where(np.abs(a) > .7, np.sign(a) * (.7 + (limit - .7) * np.tanh((np.abs(a) - .7) / (limit - .7))), a); a = a * min(1.6, 10 ** ((want - loud(a, win)) / 20))
    return np.clip(a, -limit, limit)


def one(key, s, raws):
    """Одиночные звуки. Обычный: самое громкое событие дубля до следующего. С пометкой many (рычание, верстак, глотки) событие составное и берётся целиком.
    Чем меньше штраф, тем лучше: он растёт от гула вместо тишины, второго события, позднего подъёма и обрыва на полуслове."""
    got = []; many = s.get("many", False)
    for i, a in raws:
        a = hipass(a, s.get("hp", 25)); e = env(a); on = onsets(e, .12 if many else .22); peak = on[0] if many else max(on, key=lambda j: e[j:j + 12].max()); t0 = max(0, int((e > e.max() * .04).argmax()) * HOP - 90) if many else start(a, e, peak); end = t0 + int(s["len"] * SR)
        if not many:
            after = [j for j in on if j > peak + 12 and e[j:j + 10].max() > .35 * e[peak:peak + 12].max()]
            if after: end = min(end, after[0] * HOP - 200)
        b = a[:, t0:min(end, a.shape[1])]
        if b.shape[1] < .04 * SR: continue
        be = env(b); top = e.max() + 1e-9; flat = np.percentile(e, 12) / top; rise = int(be.argmax()) * HOP / SR; bad = max(0, flat - s.get("flat", .02)) * 9 + (np.abs(a).max() < .02) * 5
        bad += (be[-6:].mean() / top * 2) if many else (1 - min(1, b.shape[1] / (s["len"] * SR))) * (1 if be[-6:].mean() > .05 * top else 0) + max(0, rise - .06) * 3
        got.append((bad, i, shape(b, s.get("fade", .2 if many else .25))))
    got.sort(key=lambda g: g[0]); np_ = len(s["prompt"]) if isinstance(s["prompt"], list) else 1
    if np_ > 1:  # поровну от каждого запроса
        q = [[g for g in got if g[1] % np_ == p] for p in range(np_)]; got = [r[j] for j in range(max(map(len, q))) for r in q if j < len(r)]
    if "use" in s: got = sorted((g for g in got if g[1] in s["use"]), key=lambda g: s["use"].index(g[1]))
    return [(i, b, bad) for bad, i, b in got[:s["n"]]]


def slices(key, s, raws):
    """Серии шагов и щелчков: режет на отдельные события и берёт похожие по громкости и чистые."""
    got = []
    for i, a in raws:
        a = hipass(a, s.get("hp", 30)); e = env(a); on = onsets(e, .16, int(s.get("gap", s["len"] * .7) * SR / HOP))
        for q, j in enumerate(on):
            nx = on[q + 1] * HOP - 300 if q + 1 < len(on) else a.shape[1]; t0 = start(a, e, j); end = min(t0 + int(s["len"] * SR), nx)
            if end - t0 < s["len"] * SR * .55: continue
            b = a[:, t0:end]; before = e[max(0, t0 // HOP - 10):max(1, t0 // HOP)]; got.append((loud(b), i, b, float(before.mean() / (env(b).max() + 1e-9)) if len(before) else 0))
    if not got: return []
    mid = np.median([g[0] for g in got]); got.sort(key=lambda g: abs(g[0] - mid) / 6 + g[3] * 3); return [(g[1], shape(g[2], .4), g[3]) for g in got[:s["n"]]]


def loop(key, s, raws):
    """Петля: ровный кусок, конец которого плавно перетекает в начало."""
    best = None
    for i, a in raws:
        a = a[:, int(.4 * SR):-int(.3 * SR)]; x = int(3 * SR)
        if "band" in s: a = lopass(hipass(hipass(a, s["band"][0]), s["band"][0]), s["band"][1])
        else: a = hipass(a, s.get("hp", 25))
        w = (weigh(a) ** 2).mean(0); n = len(w) // SR; sec = 10 * np.log10(w[:n * SR].reshape(n, SR).mean(1) + 1e-10); fine = env(a); bad = sec.std() + .4 * (sec.max() - np.median(sec)) + .05 * (20 * np.log10(fine.max() / (np.median(fine) + 1e-9)))
        if best is None or bad < best[0]: best = (bad, i, a, x)
    bad, i, a, x = best; n = a.shape[1] - x; o = a[:, :n].copy(); t = np.linspace(0, 1, x); o[:, :x] = a[:, :x] * np.sqrt(t) + a[:, n:] * np.sqrt(1 - t); return [(i, o, bad)]


# ---------- Снимки для проверки глазами: волна и спектр ----------
def png(path, img):
    h, w, _ = img.shape; raw = b"".join(b"\0" + img[y].tobytes() for y in range(h)); c = lambda t, d: struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    path.parent.mkdir(parents=True, exist_ok=True); path.write_bytes(b"\x89PNG\r\n\x1a\n" + c(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)) + c(b"IDAT", zlib.compress(raw, 6)) + c(b"IEND", b""))


def picture(a, w=230, h=120, sec=None):
    a = a.mean(0); n = int(sec * SR) if sec else len(a); a = np.pad(a, (0, max(0, n - len(a))))[:n]; N = 1024; img = np.zeros((h, w, 3), np.uint8); F = np.geomspace(60, 18000, h - 30); win = np.hanning(N); p = np.pad(a, (N // 2, N))
    for x in range(w):
        c = int(x * n / w); s = np.abs(np.fft.rfft(p[c:c + N] * win)); v = 20 * np.log10(np.interp(F, np.fft.rfftfreq(N, 1 / SR), s) + 1e-6); q = np.clip((v + 45) / 75, 0, 1)[::-1]; img[:h - 30, x] = np.stack([255 * q, 255 * q ** 2.2, 90 * (1 - q) * q * 4], 1).astype(np.uint8)
        k = np.abs(a[c:c + max(1, n // w)]).max(); y = int(k * 14); img[h - 15 - y:h - 14 + y, x] = (150, 200, 160)
    return img


def save(path, b):
    """Короткое пишется в WAV, длиннее двух секунд в OGG: разница на слух мала, а места уходит в десять раз меньше."""
    if b.shape[1] < 2 * SR: write_wav(Path(str(path) + ".wav"), b); return
    import soundfile
    path.parent.mkdir(parents=True, exist_ok=True)
    with soundfile.SoundFile(str(Path(str(path) + ".ogg")), "w", SR, b.shape[0], format="OGG", subtype="VORBIS", compression_level=.35) as f:
        for i in range(0, b.shape[1], SR): f.write(b[:, i:i + SR].T.astype(np.float32))


def job(q):
    a, k, s = q; raws = [(int(f.stem), read_wav(f)) for f in sorted((Path(a.raw) / k).glob("*.wav"), key=lambda f: int(f.stem)) if int(f.stem) not in s.get("skip", []) and ("use" not in s or int(f.stem) in s["use"])]
    if not raws: return k, [], []
    got = {"one": one, "slice": slices, "loop": loop}[s["kind"]](k, s, raws); out = Path(a.out); report = []; row = []
    for f in list(out.glob(k + "_*.wav")) + list(out.glob(k + "_*.ogg")): f.unlink()
    for v, (i, b, bad) in enumerate(got):
        if s["kind"] != "loop": b = b.mean(0, keepdims=True)
        b = level(b, k, s); save(out / f"{k}_{v}", b); report.append(dict(take=i, sec=round(b.shape[1] / SR, 2), db=round(loud(b, 1.0 if s["kind"] == "loop" else .1), 1), peak=round(float(np.abs(b).max()), 2), hz=round(centroid(b)), bad=round(float(bad), 2)))
        if a.sheet: row.append(picture(b / (np.abs(b).max() + 1e-9), 300 if s["kind"] == "loop" else 130, 100))
    return k, report, row


def run(a, keys, table):
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(6) as p: res = list(p.map(job, [(a, k, table[k]) for k in keys]))
    for k, r, _ in res:
        print(f"{k:16s}", "  ".join(f"[{q['take']}] {q['sec']}s {q['db']}dB {q['hz']}Hz p{q['peak']} {q['bad']}" for q in r))
        if len(r) < table[k].get("n", 1): print(f"   вариантов {len(r)} из {table[k].get('n', 1)}")
    if a.sheet:
        for i in range(0, len(res), 9):
            rows = [np.concatenate([np.concatenate([p, np.full((100, 4, 3), 110, np.uint8)], 1) for p in r[2]], 1) for r in res[i:i + 9] if r[2]]; w = max(r.shape[1] for r in rows)
            png(Path(a.sheet) / f"{i // 9}.png", np.concatenate([np.pad(r, ((0, 5), (0, w - r.shape[1]), (0, 0)), constant_values=60) for r in rows], 0))
