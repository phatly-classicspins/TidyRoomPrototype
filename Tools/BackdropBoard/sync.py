#!/usr/bin/env python3
"""Write what the art board sent into the game. Deterministic half of the board's sync (SYNC.md has the whole procedure).

    python Tools/BackdropBoard/sync.py <levels.json> <jobs.json> <art.json> <artjobs.json> <asset-dir> [--ui=<config.json>] [--dry-run]

The four JSON files are the board's `levels`, `jobs`, `art` and `artjobs` collections as db_list saves them (as_file):
one JSON document per line, {"id", "data", "version", ...}. <asset-dir> holds each picture a due send uses, saved by
read_asset under its asset id (any extension).

Item pictures first. An art key is due when art/<key> was sent (sentAt) and artjobs/<key>.for != sentAt. Its picture is
cut to its drawn pixels and written to Resources/Items/item_<key>.png at its own resolution (never enlarged, long side at
most 512 px), with its tap outline in Editor/Levels/ItemMasks/item_<key>.txt. The outline is in room units, its long side
`size`, and also tells the game how large to draw the picture (BackdropImportSettings); an empty asset removes
both, after the levels and only when no level uses the picture any more (else it is listed in "keptArt" and stays due). Every level with that kind of item is worked out again (Tools/LevelBuild: what covers
what, a winning order); if one cannot be won any more, the picture is refused and nothing of it is written.

Then levels. A level is due when it was sent (sentAt) and jobs/<n>.for != sentAt. Its backgrounds go to
Resources/Backgrounds (<sprite>.png and levelNN.json, schema tidyroom-backdrop/v1; no pictures removes the file), and, when
the board moved its items (data.items), its layout to Editor/Levels/Layouts/levelNN.json and the level file worked out
again into Resources/Levels/levelNN.json. A level that fails any check writes nothing.

--ui names the board's `config` collection, saved the same way: its `ui` document sets the size and height of the baskets, the tray and the boosters on every level,
written to Resources/Backgrounds/board-ui.json whenever it differs (it has no send of its own).

Prints one JSON object: {"due", "artDue", "results": [{"level", "st", "for", "ver", "msg"}],
"artResults": [{"key", "st", "for", "ver", "msg"}], "keptArt": {key: [levels]}, "removed"} (background PNGs no level names any more, deleted). The caller writes each into jobs/<level> or
artjobs/<key> on the board.
"""
import json, os, re, shutil, subprocess, sys, pathlib, tempfile, time

from PIL import Image

REPO = pathlib.Path(os.environ.get("SYNC_REPO") or pathlib.Path(__file__).resolve().parents[2])
OUT = pathlib.Path(os.environ.get("BACKDROP_OUT") or REPO / "Assets/TidyRoom/Resources/Backgrounds")
LEVELS = REPO / "Assets/TidyRoom/Resources/Levels"
ITEMS = REPO / "Assets/TidyRoom/Resources/Items"
MASKS = REPO / "Assets/TidyRoom/Editor/Levels/ItemMasks"
LAYOUTS = REPO / "Assets/TidyRoom/Editor/Levels/Layouts"
TOOL = pathlib.Path(__file__).resolve().parents[1] / "LevelBuild"
KEY = re.compile(r"^[a-z0-9_-]{1,80}$")
ART_MAX = 2048
ITEM_PX = 512   # an item's long side on a 1080 px wide phone at full zoom is about 460 px; BoardSync.MaxItemPixels
NAME = re.compile(r"^[a-z0-9_]{1,64}$")
MAX = 4096


def read_lines(path):
    docs = {}
    text = pathlib.Path(path).read_text(encoding="utf-8").strip()
    if not text:
        return docs
    if text.startswith("["):
        rows = json.loads(text)
    else:
        rows = [json.loads(l) for l in text.splitlines() if l.strip().startswith("{")]
    for row in rows:
        docs[str(row["id"])] = row.get("data") or {}
    return docs


def asset_file(asset_dir, asset_id):
    for p in pathlib.Path(asset_dir).glob(asset_id + ".*"):
        return p
    return None


def num(v):
    try:
        f = float(v)
        return round(f, 2) if f == f and abs(f) != float("inf") else 0.0
    except (TypeError, ValueError):
        return 0.0


def plan_level(n, data, asset_dir, taken):
    """Checks one level; returns (pictures {sprite: path}, layers) or raises ValueError."""
    pictures, layers = {}, []
    for l in data.get("layers") or []:
        sprite, asset = str(l.get("sprite", "")), str(l.get("asset", ""))
        if not NAME.match(sprite):
            raise ValueError(f"tên sprite '{sprite}' chỉ được dùng a-z, 0-9 và _")
        if not re.match(r"^[0-9a-f]{8,64}$", asset):
            raise ValueError(f"'{sprite}' chưa có ảnh trên bảng")
        owner = taken.get(sprite)
        if owner and owner[1] != asset:
            raise ValueError(f"tên '{sprite}' đã dùng cho một ảnh khác ở level {owner[0]}")
        path = asset_file(asset_dir, asset)
        if path is None:
            raise ValueError(f"chưa tải được ảnh của '{sprite}'")
        w, h = num(l.get("w")), num(l.get("h"))
        if w <= 0 or h <= 0:
            raise ValueError(f"'{sprite}' không có kích thước")
        pictures[sprite] = (path, asset)
        layers.append({"sprite": sprite, "x": num(l.get("x")), "y": num(l.get("y")), "width": w, "height": h,
                       "rot": num(l.get("rot")), "flip": bool(l.get("flip"))})
    return pictures, layers


def put_file(tmp, dst):
    """tmp in dst's place; Unity or a virus scan may hold the old file for a moment."""
    for wait in (0.5, 1, 2, 4, None):
        try:
            return os.replace(tmp, dst)
        except PermissionError:
            if wait is None:
                tmp.unlink(missing_ok=True)
                raise
            time.sleep(wait)


def write_png(src, dst):
    with Image.open(src) as im:
        im.load()
        im = im.convert("RGBA")
        k = min(1.0, MAX / max(im.size))
        if k < 1.0:
            im = im.resize((max(1, round(im.width * k)), max(1, round(im.height * k))), Image.LANCZOS)
        tmp = dst.with_suffix(".tmp")
        im.save(tmp, "PNG", optimize=True)
        put_file(tmp, dst)


def file_name(key):
    """ItemArt.FileName: "12-2" -> item_12_2, "table_clock-1" -> item_table_clock_1."""
    slug = re.sub(r"_+", "_", re.sub(r"[^a-z0-9-]", "_", key.lower())).strip("_")
    return "item_" + slug.replace("-", "_")


def tool(*args):
    """Tools/LevelBuild, built once per run."""
    if not hasattr(tool, "dll"):
        out = pathlib.Path(tempfile.mkdtemp(prefix="levelbuild_"))
        r = subprocess.run(["dotnet", "build", str(TOOL), "-c", "Release", "-o", str(out), "-nologo", "-v", "q"],
                           capture_output=True, text=True)
        if r.returncode != 0:
            raise RuntimeError("không build được Tools/LevelBuild: " + (r.stdout + r.stderr)[-400:])
        tool.dll = out / "LevelBuild.dll"
    r = subprocess.run(["dotnet", str(tool.dll), *map(str, args)], capture_output=True, text=True, encoding="utf-8")
    if r.returncode == 2:
        raise RuntimeError("LevelBuild: " + r.stderr.strip()[-400:])
    return r.stdout


def pending(job, sent_at):
    """A send still to do: no job for it yet, or the one SYNC.md step 2 marked running for it."""
    job = job or {}
    return job.get("for") != sent_at or job.get("st") == "running"


def vi(msg):
    """The tool's reasons, as the board shows them."""
    if "board's box order" in msg:
        return "thứ tự giỏ này không thắng được với 7 ô khay: đổi thứ tự giỏ, hoặc dời bớt món đè lên nhau"
    m = re.search(r"box order names group (\S+) twice", msg)
    if m:
        return f"thứ tự giỏ ghi nhóm {m.group(1)} hai lần"
    if "cannot win" in msg:
        return "level không còn thắng được với 7 ô khay: đồ vật đè lên nhau quá nhiều, dời bớt ra"
    out = re.findall(r"item (\d+) \(([^)]+)\) has its centre outside the room", msg)
    if out:
        return "có tâm nằm ngoài phòng: " + ", ".join(f"món thứ {n} ({k})" for n, k in out)
    if "not the level's items" in msg:
        return "danh sách đồ vật khác với level trong game (level đã đổi): bấm “Nạp level từ game” rồi đặt lại"
    m = re.search(r"type (.+?) has no item", msg)
    if m:
        return f"nhóm {m.group(1)} không còn món nào trong level"
    if "has no items" in msg:
        return "level không còn món nào: thêm đồ vật từ library"
    if "same library group" in msg:
        return "level có hai nhóm trùng nhau: đặt lại như trong game rồi thêm lại"
    return msg[:300]


def relayout(stage, numbers):
    """Works the given levels out again from the staged files; {level: (ok, msg)}; good results replace stage/levels."""
    if not numbers:
        return {}
    out = stage / "try"
    shutil.rmtree(out, ignore_errors=True)
    rows = json.loads(tool("relayout", stage / "levels", stage / "layouts", stage / "masks", stage / "backdrops", out, *sorted(numbers)) or "[]")
    return {r["level"]: (r["ok"], r.get("msg", "")) for r in rows}


def keep(stage, numbers):
    for n in numbers:
        shutil.copyfile(stage / "try" / f"level{n:02d}.json", stage / "levels" / f"level{n:02d}.json")


def picture(src, size):
    """The item picture as the game takes it: cut to its drawn pixels, its own resolution up to ITEM_PX, RGBA; and its tap
    mask, whose long side is `size` room units."""
    with Image.open(src) as im:
        im.load()
        im = im.convert("RGBA")
    box = im.getchannel("A").point(lambda a: 255 if a > 8 else 0).getbbox()
    if not box:
        raise ValueError("ảnh trong suốt hoàn toàn")
    im = im.crop(box)

    def sized(k):
        return im.resize((max(1, round(im.width * k)), max(1, round(im.height * k))), Image.LANCZOS)

    small = sized(max(8, min(ART_MAX, round(size))) / max(im.size))
    if max(im.size) > ITEM_PX:
        im = sized(ITEM_PX / max(im.size))
    a = small.getchannel("A")
    w, h = small.size
    px = a.load()
    rows = [f"{w} {h}"]
    for y in range(h):
        runs, x = [], 0
        while x < w:
            if px[x, y] >= 128:
                s = x
                while x < w and px[x, y] >= 128:
                    x += 1
                runs.append(f"{s}:{x - s}")
            else:
                x += 1
        rows.append(" ".join(runs))
    return im, "\n".join(rows) + "\n"


def basket_ui(path, dry):
    """The board's size and height of the baskets, the tray and the boosters into the game; what changed, or None. A board that
    never set them leaves the game alone. The limits are BoardUiFile's."""
    ui = read_lines(path).get("ui") or {}
    if num(ui.get("basketScale")) <= 0:
        return None

    def size(key, largest):
        v = num(ui.get(key))
        return round(min(largest, max(0.5, v)), 2) if v > 0 else 1.0

    def lift(key, low, high):
        return round(min(high, max(low, num(ui.get(key)))), 1)

    basket, tray, booster = size("basketScale", 1.0), size("trayScale", 1.0), size("boosterScale", 1.15)
    tray_lift = lift("trayLift", -200, 204 - 55 * tray - 148 * basket)
    want = {"basketScale": basket, "basketLift": lift("basketLift", 74 * basket + 55 * tray + tray_lift - 129, 75 - 74 * basket),
            "trayScale": tray, "trayLift": tray_lift, "boosterScale": booster, "boosterLift": lift("boosterLift", -16 * booster, 200)}
    f = OUT / "board-ui.json"
    old = json.loads(f.read_text(encoding="utf-8")) if f.exists() else {}
    have = {k: round(old.get(k) or 1.0, 2) if k.endswith("Scale") else round(old.get(k) or 0.0, 1) for k in want}
    if have == want:
        return None
    if not dry:
        OUT.mkdir(parents=True, exist_ok=True)
        f.write_text(json.dumps({"schema": "tidyroom-board-ui/v1", **want}, indent=2) + "\n", encoding="utf-8")
    return {"from": have, "to": want}


def shared_over(path):
    """How far the safe area's top rises behind the tray, one for every level (`config/safe`), or None if the board never set it."""
    doc = read_lines(path).get("safe") if path else None
    return round(min(2000.0, max(0.0, num(doc.get("over")))), 2) if doc else None


def with_room(safe, over, n, levels_dir):
    """The game raises a safe area only when the level has one: the whole room stands in for none."""
    if safe or not over:
        return safe
    d = json.loads((levels_dir / f"level{n:02d}.json").read_text(encoding="utf-8-sig"))
    return [0.0, 0.0, d["roomWidth"], d["roomHeight"]]


def raise_all(over, dry):
    """The shared rise into every level's backdrop file, sent or not; the levels it changed. The room's scale and the items stay."""
    changed = []
    for f in sorted(OUT.glob("level*.json")) if over is not None and OUT.exists() else []:
        doc = json.loads(f.read_text(encoding="utf-8"))
        if round(num(doc.get("safeOver")), 2) == over:
            continue
        doc["safeOver"], doc["safe"] = over, with_room(doc.get("safe") or [], over, doc["level"], LEVELS)
        changed.append(doc["level"])
        if not dry:
            f.write_text(json.dumps(doc, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return {"to": over, "levels": changed} if changed else None


def item_codes(art, dry):
    """The artist's code of each picture into Resources/Items/item-codes.json (ItemCodesFile); how many changed, or None. They are
    labels, so they need no send: every sync takes them as they stand."""
    if not art:
        return None
    want = {k: str(v["code"]).strip() for k, v in sorted(art.items()) if not v.get("del") and str(v.get("code") or "").strip()}
    f = REPO / "Assets/TidyRoom/Resources/Items/item-codes.json"
    have = {i["key"]: i["code"] for i in json.loads(f.read_text(encoding="utf-8")).get("items") or []} if f.exists() else {}
    if have == want:
        return None
    if not dry:
        f.write_text(json.dumps({"schema": "tidyroom-item-codes/v1", "items": [{"key": k, "code": c} for k, c in want.items()]},
                                indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    return {"codes": len(want), "changed": sum(have.get(k) != want.get(k) for k in {*have, *want})}


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    dry = "--dry-run" in sys.argv
    ui = next((a[5:] for a in sys.argv[1:] if a.startswith("--ui=")), None)
    if len(args) == 3:
        args = [args[0], args[1], None, None, args[2]]
    levels, jobs, asset_dir = read_lines(args[0]), read_lines(args[1]), args[4]
    art = read_lines(args[2]) if args[2] else {}
    artjobs = read_lines(args[3]) if args[3] else {}

    # ---- staging: copies of what the game has now; only what passes is copied back ----
    stage = pathlib.Path(tempfile.mkdtemp(prefix="boardsync_"))
    for name, src in (("levels", LEVELS), ("layouts", LAYOUTS), ("masks", MASKS), ("backdrops", OUT)):
        (stage / name).mkdir()
        if src.exists():
            for f in src.iterdir():
                if f.suffix in (".json", ".txt"):
                    shutil.copyfile(f, stage / name / f.name)
    (stage / "items").mkdir()
    keys_of = {}

    def level_keys():
        tool("export", stage / "levels", stage / "keys.json")
        d = json.loads((stage / "keys.json").read_text(encoding="utf-8"))
        return {l["level"]: {i["key"] for i in l["items"]} for l in d["levels"]}

    art_due = sorted(k for k, v in art.items()
                     if isinstance(v.get("sentAt"), (int, float)) and pending(artjobs.get(k), v["sentAt"]))
    art_results, put_items, drop_items, touched = [], {}, set(), set()

    def take_art(key):
        data, job = art[key], artjobs.get(key) or {}
        res = {"key": key, "for": data["sentAt"], "ver": int(job.get("ver") or 0)}
        fn = file_name(key)
        mask = stage / "masks" / f"{fn}.txt"
        old = mask.read_text(encoding="utf-8") if mask.exists() else None
        try:
            if not KEY.match(key):
                raise ValueError("mã đồ vật không hợp lệ")
            asset = str(data.get("asset") or "")
            if asset:
                if not re.match(r"^[0-9a-f]{8,64}$", asset):
                    raise ValueError("chưa có ảnh trên bảng")
                path = asset_file(asset_dir, asset)
                if path is None:
                    raise ValueError("chưa tải được ảnh")
                im, text = picture(path, num(data.get("size")) or 200)
                mask.write_text(text, encoding="utf-8")
            elif mask.exists():
                mask.unlink()
            using = sorted(n for n, ks in keys_of.items() if key in ks)
            got = relayout(stage, using)
            bad = [f"level {n}: {vi(m)}" for n, (ok, m) in sorted(got.items()) if not ok]
            if bad:
                raise ValueError("ảnh này làm hỏng " + "; ".join(bad))
            keep(stage, using)
            touched.update(using)
            if asset:
                put_items[fn] = im
                drop_items.discard(fn)
            else:
                drop_items.add(fn)
                put_items.pop(fn, None)
            where = f"{len(using)} level dùng: " + ", ".join(map(str, using)) if using else "chưa level nào dùng"
            res.update(st="done", ver=res["ver"] + 1,
                       msg=(f"ảnh {im.width}×{im.height} px; {where}" if asset else f"đã bỏ ảnh, về hình tạm; {where}"))
        except Exception as e:
            if old is None:
                mask.unlink(missing_ok=True)
            else:
                mask.write_text(old, encoding="utf-8")
            res.update(st="error", msg=str(e)[:300])
        art_results.append(res)

    if art_due:
        keys_of = level_keys()
    for key in art_due:
        if art[key].get("asset"):
            take_art(key)

    # sprite names already in the game, from every level file there, so a send cannot overwrite another level's picture
    taken = {}
    for f in sorted(OUT.glob("level*.json")) if OUT.exists() else []:
        n = int(re.sub(r"\D", "", f.stem) or 0)
        doc = json.loads(f.read_text(encoding="utf-8"))
        assets = (doc.get("board") or {}).get("assets") or {}
        for l in doc.get("layers") or []:
            taken.setdefault(l["sprite"], (n, assets.get(l["sprite"], "")))

    due = sorted(int(k) for k, v in levels.items()
                 if k.isdigit() and isinstance(v.get("sentAt"), (int, float)) and pending(jobs.get(k), v["sentAt"]))
    over_all = shared_over(ui)
    results = []
    for n in due:
        data, job = levels[str(n)], jobs.get(str(n)) or {}
        res = {"level": n, "for": data["sentAt"], "ver": int(job.get("ver") or 0)}
        try:
            others = {s: o for s, o in taken.items() if o[0] != n}
            pictures, layers = plan_level(n, data, asset_dir, others)
            moved = ""
            open_boxes = int(num(data.get("openBoxes")) or 2)
            if open_boxes not in (2, 3):
                raise ValueError(f"số giỏ mở sẵn phải là 2 hoặc 3, không phải {open_boxes}")
            was_open = json.loads((stage / "levels" / f"level{n:02d}.json").read_text(encoding="utf-8")).get("openBoxes") or 2
            # the level is checked against the safe area and boxes sent with it, not those the game has now
            over = over_all if over_all is not None else round(max(0.0, num(data.get("safeOver")) or 0.0), 2)
            sent = {"level": n, "safe": with_room(data.get("safe") or [], over, n, stage / "levels"), "safeOver": over, "openBoxes": 3 if open_boxes == 3 else 0}
            order = data.get("boxOrder") or []
            if not isinstance(order, list) or not all(isinstance(g, str) and KEY.match(g) for g in order):
                raise ValueError("thứ tự giỏ (boxOrder) phải là danh sách mã nhóm")
            if order and not isinstance(data.get("items"), list):
                raise ValueError("level có thứ tự giỏ nhưng chưa có danh sách đồ vật")
            if isinstance(data.get("items"), list):
                lay = stage / "layouts" / f"level{n:02d}.json"
                before = lay.read_text(encoding="utf-8") if lay.exists() else None
                items = [{"type": int(i["type"]), "variant": int(i.get("variant") or 0), "art": str(i.get("art") or ""),
                          "x": num(i.get("x")), "y": num(i.get("y")), "rot": num(i.get("rot")),
                          "scale": num(i.get("scale")) or 1.0, "flip": bool(i.get("flip"))} for i in data["items"]]
                types = [{"group": str(t.get("group") or ""), "name": str(t.get("name") or "")[:60], "shape": str(t.get("shape") or "carton"),
                          "hue": num(t.get("hue")), "id": int(t.get("id") or 0)} for t in data.get("types") or [] if isinstance(t, dict)]
                # no list of its own: the page opens one basket per group in the order of the level's groups (since 2026-12-30)
                asked = bool(order)
                if not asked:
                    used = {i["type"] for i in items}
                    order = [t["group"] for k, t in enumerate(types) if k in used]
                    if "" in order or len(set(order)) < len(order):
                        order = []

                def write_layout(boxes):
                    lay.write_text(json.dumps({"schema": "tidyroom-layout/v2" if types else "tidyroom-layout/v1", "level": n,
                                               "types": types, "items": items, "boxOrder": boxes}, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")

                write_layout(order)
                (stage / "backdrops" / f"level{n:02d}.json").write_text(json.dumps(sent), encoding="utf-8")
                ok, m = relayout(stage, [n]).get(n, (False, "không chạy được LevelBuild"))
                own = ""
                if not ok and order and not asked and "board's box order" in m:   # nobody chose it as a list: the game's own queue
                    order = []
                    write_layout(order)
                    ok, m = relayout(stage, [n]).get(n, (False, "không chạy được LevelBuild"))
                    own = "; thứ tự nhóm trên bảng không thắng được nên game tự xếp thứ tự giỏ"
                if not ok:
                    if before is None:
                        lay.unlink()
                    else:
                        lay.write_text(before, encoding="utf-8")
                    raise ValueError(vi(m))
                keep(stage, [n])
                touched.add(n)
                moved = f"; {len(items)} đồ vật theo bảng" + ("; giỏ mở theo thứ tự của bảng" if order else own)
            elif open_boxes != was_open:   # nothing moved: the same items, solved again with the new boxes
                (stage / "backdrops" / f"level{n:02d}.json").write_text(json.dumps(sent), encoding="utf-8")
                ok, m = relayout(stage, [n]).get(n, (False, "không chạy được LevelBuild"))
                if not ok:
                    raise ValueError(vi(m))
                keep(stage, [n])
                touched.add(n)
            if open_boxes != was_open or open_boxes == 3:
                moved += f"; {open_boxes} giỏ mở sẵn"
            target = OUT / f"level{n:02d}.json"
            if not dry:
                OUT.mkdir(parents=True, exist_ok=True)
                for sprite, (path, _) in pictures.items():
                    write_png(path, OUT / f"{sprite}.png")
                zoom = min(4.0, max(1.0, num(data.get("maxZoom")) or 1.0))
                safe = sent["safe"]
                safe = [round(num(v), 2) for v in safe] if isinstance(safe, list) and len(safe) == 4 else []
                if len(safe) == 4 and (safe[2] <= 0 or safe[3] <= 0):
                    raise ValueError("safe area phải rộng và cao hơn 0")
                if layers or zoom > 1 or safe or open_boxes == 3:
                    doc = {"schema": "tidyroom-backdrop/v1", "level": n, "layers": layers, "maxZoom": round(zoom, 2), "safe": safe, "safeOver": sent["safeOver"], "openBoxes": sent["openBoxes"],
                           "board": {"sentAt": data["sentAt"], "assets": {s: a for s, (_, a) in pictures.items()}}}
                    target.write_text(json.dumps(doc, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
                elif target.exists():
                    target.unlink()
                    meta = target.with_suffix(".json.meta")
                    if meta.exists():
                        meta.unlink()
            for sprite, (_, asset) in pictures.items():
                taken[sprite] = (n, asset)
            res.update(st="done", ver=res["ver"] + 1,
                       msg=(f"{len(layers)} ảnh nền: " + ", ".join(l["sprite"] for l in layers) if layers else "không có ảnh nền: game vẽ nền tạm") + moved)
        except Exception as e:
            res.update(st="error", msg=str(e)[:300])
        results.append(res)

    # pictures taken away go last: a level that was refused above is still drawn with its old ones, so those stay in the game
    # and their send stays due until no level uses them
    kept = {}
    if any(not art[k].get("asset") for k in art_due):
        keys_of = level_keys()
        for key in art_due:
            if art[key].get("asset"):
                continue
            using = sorted(n for n, ks in keys_of.items() if key in ks)
            if using:
                kept[key] = using
            else:
                take_art(key)

    # ---- commit what passed: item pictures, outlines, layouts, level files ----
    if not dry:
        ITEMS.mkdir(parents=True, exist_ok=True)
        for fn, im in put_items.items():
            tmp = ITEMS / f"{fn}.tmp"
            im.save(tmp, "PNG", optimize=True)
            put_file(tmp, ITEMS / f"{fn}.png")
        for fn in drop_items:
            for f in (ITEMS / f"{fn}.png", ITEMS / f"{fn}.png.meta"):
                f.unlink(missing_ok=True)
        for name, dst in (("masks", MASKS), ("layouts", LAYOUTS)):
            src = stage / name
            want = {f.name for f in src.iterdir()}
            if want or dst.exists():
                dst.mkdir(parents=True, exist_ok=True)
            for f in src.iterdir():
                if not (dst / f.name).exists() or (dst / f.name).read_bytes() != f.read_bytes():
                    shutil.copyfile(f, dst / f.name)
            if dst.exists():
                for f in dst.iterdir():
                    if f.suffix in (".json", ".txt") and f.name not in want:
                        f.unlink()
                        (dst / (f.name + ".meta")).unlink(missing_ok=True)
        for n in sorted(touched):
            shutil.copyfile(stage / "levels" / f"level{n:02d}.json", LEVELS / f"level{n:02d}.json")
    shutil.rmtree(stage, ignore_errors=True)

    # a replaced picture leaves no file behind: PNGs no level file names any more are deleted (with their .meta)
    used = set()
    for f in OUT.glob("level*.json") if OUT.exists() else []:
        used.update(l["sprite"] for l in json.loads(f.read_text(encoding="utf-8")).get("layers") or [])
    orphans = sorted(p.stem for p in OUT.glob("*.png") if p.stem not in used) if OUT.exists() else []
    if not dry:
        for name in orphans:
            for f in (OUT / f"{name}.png", OUT / f"{name}.png.meta"):
                f.unlink(missing_ok=True)
    basket = basket_ui(ui, dry) if ui else None
    raised = raise_all(over_all, dry)
    codes = item_codes(art, dry)
    print(json.dumps({"baskets": basket, "safeOver": raised, "itemCodes": codes, "due": due, "artDue": art_due, "dryRun": dry, "results": results, "artResults": art_results,
                      "keptArt": kept, "relaidLevels": sorted(touched), "removed" if not dry else "wouldRemove": orphans}, ensure_ascii=False, indent=1))


if __name__ == "__main__":
    main()
