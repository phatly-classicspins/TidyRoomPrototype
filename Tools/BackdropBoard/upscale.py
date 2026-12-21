#!/usr/bin/env python3
"""Run the art board's upscale requests through Upscayl on this PC. SYNC.md ("Upscale") has the whole procedure.

    python Tools/BackdropBoard/upscale.py <upscale.json> <art.json> <asset-dir> <out-dir>

<upscale.json> and <art.json> are the board's `upscale` and `art` collections as db_list saves them (as_file): one JSON
document per line, {"id", "data", "version", ...}. <asset-dir> holds each requested picture, saved by read_asset under its
asset id (any extension). Each due request (st queued or running) whose picture is still the one in art/<key> is run
through upscayl-bin with its model, and the result written to <out-dir>/<key>.png (transparent edges kept).

Prints one JSON object: {"due": [...], "results": [{"key", "st", "file", "iw", "ih", "msg", "prev", "prevW", "prevH"}]}.
The caller uploads each done file (upload_asset), points art/<key> at the new asset, and writes the result into
upscale/<key> with out = the new asset id.
"""
import json, os, pathlib, re, subprocess, sys

from PIL import Image

UPSCAYL = pathlib.Path(os.environ.get("UPSCAYL_DIR") or r"C:\Program Files\Upscayl\resources")
BIN = UPSCAYL / "bin" / "upscayl-bin.exe"
MODELS = UPSCAYL / "models"
KEY = re.compile(r"^[a-z0-9_-]{1,80}$")
MAX_SIDE = 4096     # the board refuses bigger pictures, so does the game import


def docs(path):
    out = {}
    for line in open(path, encoding="utf-8"):
        i = line.find("{")
        if i < 0:
            continue
        d = json.loads(line[i:])
        if isinstance(d.get("data"), dict):
            out[str(d["id"])] = d["data"]
    return out


def find(asset_dir, asset):
    for p in pathlib.Path(asset_dir).glob(asset + ".*"):
        return p
    return None


def main(up_path, art_path, asset_dir, out_dir):
    ups, art = docs(up_path), docs(art_path)
    out = pathlib.Path(out_dir)
    out.mkdir(parents=True, exist_ok=True)
    models = {p.stem for p in MODELS.glob("*.param")}
    due = sorted(k for k, v in ups.items() if v.get("st") in ("queued", "running"))
    results = []
    for key in due:
        req, res = ups[key], {"key": key, "st": "error", "msg": ""}
        try:
            if not KEY.match(key):
                raise ValueError("mã ảnh không hợp lệ")
            a = art.get(key) or {}
            src = req.get("src") or ""
            if not src or a.get("asset") != src:
                raise ValueError("ảnh đã được đổi sau khi xin upscale: bấm Upscale lại")
            model = req.get("model") or "upscayl-standard-4x"
            if model not in models:
                raise ValueError(f"máy này không có model {model}")
            scale = int(req.get("scale") or 4)
            if scale not in (2, 3, 4):
                raise ValueError("chỉ phóng được ×2, ×3 hoặc ×4")
            pic = find(asset_dir, src)
            if pic is None:
                raise ValueError("chưa tải được ảnh gốc")
            with Image.open(pic) as im:
                w, h = im.size
            if max(w, h) * scale > MAX_SIDE:
                raise ValueError(f"ảnh {w}×{h} px phóng ×{scale} quá {MAX_SIDE} px: ảnh này đã đủ lớn")
            target = out / f"{key}.png"
            run = subprocess.run([str(BIN), "-i", str(pic), "-o", str(target), "-m", str(MODELS), "-n", model,
                                  "-s", str(scale), "-f", "png"], capture_output=True, text=True, encoding="utf-8",
                                 errors="replace", timeout=600)
            if run.returncode != 0 or not target.exists():
                raise ValueError("Upscayl không chạy được: " + (run.stderr or run.stdout).strip()[-200:])
            with Image.open(target) as im:
                iw, ih = im.size
            res.update(st="done", file=str(target), iw=iw, ih=ih, prev=src, prevW=w, prevH=h,
                       msg=f"{w}×{h} → {iw}×{ih} px ({model}, ×{scale})")
        except Exception as e:
            res["msg"] = str(e)[:300]
        results.append(res)
    print(json.dumps({"due": due, "results": results}, ensure_ascii=False))


if __name__ == "__main__":
    if len(sys.argv) != 5:
        sys.exit(__doc__)
    main(*sys.argv[1:])
