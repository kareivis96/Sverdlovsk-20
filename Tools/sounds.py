"""Звуки игры: генерация моделью Stable Audio 3 small-sfx и подготовка для Unity.

Нужна копия https://github.com/Stability-AI/stable-audio-3 с окружением и весами из optimized/tflite.
Запуск (python из окружения optimized/tflite/.venv):
    python Tools/sounds.py gen  --model <путь>/optimized/tflite --raw <папка> [--only ключ,ключ] [--threads 8]
    python Tools/sounds.py pack --raw <папка> --out Assets/Resources/Sounds [--only ключ] [--sheet папка]
gen складывает сырые дубли, pack выбирает лучшие, режет, выравнивает громкость и пишет WAV и OGG.
Модель распространяется по Stability AI Community License: https://stability.ai/community-license
"""
import argparse, json, sys, time, wave, zlib, struct
from pathlib import Path
import numpy as np

SR = 44100
HERE = Path(__file__).resolve().parent
TABLE = json.loads((HERE / "sounds.json").read_text(encoding="utf-8"))


def write_wav(path, a):
    a = np.atleast_2d(np.asarray(a, np.float32)); pcm = np.rint(np.clip(a, -1, 1) * 32767).astype(np.int16).T
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as w:
        w.setnchannels(a.shape[0]); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())


def read_wav(path):
    with wave.open(str(path), "rb") as w:
        return (np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32767).reshape(-1, w.getnchannels()).T


# Длительность только целая: на 1,5 и 2,5 с модель выдаёт ровный гул вместо события
def takes(key, s):
    """Дубли одного ключа: (номер, запрос). Запросов может быть несколько, дубли делятся между ними поровну."""
    p = s["prompt"] if isinstance(s["prompt"], list) else [s["prompt"]]
    return [(i, "TrackType: SFX, " + p[i % len(p)]) for i in range(s.get("takes", 6))]


def gen(a, keys):
    root = Path(a.model).resolve(); sys.path[:0] = [str(root), str(root / "scripts")]
    from models.defs import tflite_pipeline as P
    from rung_dit import RungDiT
    from rung_decoder import RungDecoder
    import sa3_tflite as T
    jobs = [(k, i, p) for k in keys for i, p in takes(k, TABLE[k]) if not (Path(a.raw) / k / f"{i}.wav").exists()]
    if not jobs: print("всё уже есть"); return
    m = root / "models/tflite"; t0 = time.time(); tok = P.Tokenizer(); t5 = P.T5GemmaTFLite(m / "t5gemma/encoder_fp16.tflite", a.threads); text = {}
    for _, _, p in jobs:
        if p not in text: ids, mask = tok(p); text[p] = (t5(ids, mask), mask.astype(np.float32))
    del t5; dec = RungDecoder(m / "same-s/dec_fp32.tflite", threads=a.threads, trim=T.RUNG_TRIM["same-s"]); dit = None
    print(f"загрузка {time.time() - t0:.0f} с, дублей {len(jobs)}", flush=True)
    for n, (k, i, p) in enumerate(jobs):
        t0 = time.time(); sec = TABLE[k]["sec"]; L = T.valid_T_lat(sec); seed = zlib.crc32(k.encode()) % 100000 * 100 + i + TABLE[k].get("seed", 0); h, mask = text[p]
        if dit is None: dit = RungDiT(str(m / "sa3-sm-sfx/dit_fp32.tflite"), L, h, mask, sec, threads=a.threads, cfg_fn=T._apply_cfg)
        else: dit.set_conditioning(L, h, mask, sec)
        x0, noise = P.make_noise(L, 8, seed); lat = P.sample(dit, x0, noise, P.build_pingpong_schedule(8, 1.0), None, None)
        y = dec.decode(lat)[0][:, :int(sec * SR)]; write_wav(Path(a.raw) / k / f"{i}.wav", y / max(1, np.abs(y).max()))
        print(f"{n + 1}/{len(jobs)} {k} {i}: {time.time() - t0:.1f} с, пик {np.abs(y).max():.2f}", flush=True)


if __name__ == "__main__":
    ap = argparse.ArgumentParser(); ap.add_argument("mode", choices=["gen", "pack"]); ap.add_argument("--model"); ap.add_argument("--raw", required=True); ap.add_argument("--out"); ap.add_argument("--only"); ap.add_argument("--sheet"); ap.add_argument("--threads", type=int, default=8)
    a = ap.parse_args(); keys = [k for k in TABLE if not a.only or any(k == q or k.startswith(q + ".") for q in a.only.split(","))]
    if a.mode == "gen": gen(a, keys)
    else:
        import sounds_pack; sounds_pack.run(a, keys, TABLE)
