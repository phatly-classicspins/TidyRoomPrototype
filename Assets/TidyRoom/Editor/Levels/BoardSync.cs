using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Game.Domain;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// One press from the art board to the game. The board's <b>Tải gói cho game</b> saves tidyroom-board-pack.json (every
    /// background, item picture and item layout it holds, pictures embedded) into Downloads; <b>Sync</b> takes the newest one
    /// there and writes it in: backgrounds (Resources/Backgrounds), item pictures (Resources/Items, at their own resolution)
    /// with their tap outlines (ItemMasks, in room units), item layouts (Layouts), and every level they touch worked out again by
    /// <see cref="RoomLayout"/>. Everything is checked first: a level that cannot
    /// be taken (an item outside the room, no longer winnable) is skipped whole and keeps what the game has, the rest go in.
    /// </summary>
    public static class BoardSync
    {
        public const string PackSchema = "tidyroom-board-pack/v1";
        private const string LevelFolder = "Assets/TidyRoom/Resources/Levels";
        private const string BackdropFolder = "Assets/TidyRoom/Resources/Backgrounds";
        private const string ItemFolder = "Assets/TidyRoom/Resources/Items";
        private const string MaskFolder = "Assets/TidyRoom/Editor/Levels/ItemMasks";
        private const string LayoutFolder = "Assets/TidyRoom/Editor/Levels/Layouts";
        private const string PackName = "tidyroom-board-pack";
        private const int MaxArt = 2048;
        private const int MaxItemPixels = 512;   // an item's long side on a 1080 px wide phone at full zoom is about 460 px; ITEM_PX in sync.py
        private static readonly Regex ArtKey = new Regex("^[a-z0-9_-]{1,80}$");

        [Serializable] private sealed class Pack { public string schema; public string exportedAt; public float basketScale; public float basketLift, trayScale, trayLift, boosterScale, boosterLift; public PackLevel[] levels; public PackArt[] art; }
        [Serializable] private sealed class PackLevel { public int level; public bool hasItems; public float[] safe; public float safeOver; public int openBoxes; public LayoutType[] types; public LayoutItem[] items; public string[] boxOrder; }
        [Serializable] private sealed class PackArt { public string key; public string code; public float size; public string png; }

        [MenuItem("TidyRoom/Art Board/Sync And Play %&b", priority = 0)]
        public static void SyncAndPlay()
        {
            // files written while play mode stops would land under a running game: leave it first, then sync
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                void Again(PlayModeStateChange state)
                {
                    if (state != PlayModeStateChange.EnteredEditMode) return;
                    EditorApplication.playModeStateChanged -= Again;
                    EditorApplication.delayCall += SyncAndPlay;
                }

                EditorApplication.playModeStateChanged += Again;
                EditorApplication.ExitPlaymode();
                return;
            }

            if (!Sync(Newest(), out _, out var skipped)) return;
            if (skipped.Length > 0) EditorUtility.DisplayDialog("TidyRoom art board", skipped, "Play");
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("TidyRoom/Art Board/Sync", priority = 1)]
        public static void SyncOnly()
        {
            if (Sync(Newest(), out var report, out _)) EditorUtility.DisplayDialog("TidyRoom art board", report, "OK");
        }

        [MenuItem("TidyRoom/Art Board/Sync From File…", priority = 2)]
        public static void SyncFromFile()
        {
            var path = EditorUtility.OpenFilePanel("Board pack (tidyroom-board-pack)", Downloads, "json");
            if (!string.IsNullOrEmpty(path) && Sync(path, out var report, out _)) EditorUtility.DisplayDialog("TidyRoom art board", report, "OK");
        }

        private static string Downloads => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        /// <summary>The newest tidyroom-board-pack*.json in Downloads (a browser names a second copy "… (1).json").</summary>
        private static string Newest()
        {
            var file = Directory.Exists(Downloads)
                ? new DirectoryInfo(Downloads).GetFiles(PackName + "*.json").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()
                : null;
            if (file != null) return file.FullName;
            EditorUtility.DisplayDialog("TidyRoom art board",
                $"No {PackName}.json in {Downloads}.\n\nOn the art board press “Tải gói cho game”, then sync again.", "OK");
            return null;
        }

        /// <summary>Writes the pack in; false (and a dialog saying why) when nothing was written. <paramref name="skipped"/> names
        /// the levels that were left as they are and why, "" for none.</summary>
        public static bool Sync(string path, out string report, out string skipped)
        {
            report = skipped = "";
            if (path == null) return false;
            try
            {
                EditorUtility.DisplayProgressBar("TidyRoom art board", "Reading " + Path.GetFileName(path), 0.1f);
                var json = File.ReadAllText(path);
                var pack = JsonUtility.FromJson<Pack>(json);
                if (pack == null || pack.schema != PackSchema)
                    throw new InvalidOperationException($"{Path.GetFileName(path)} is not a board pack (schema '{pack?.schema}').");

                // ---- item pictures: sized, outlined ----
                var pictures = new Dictionary<string, (byte[] Png, string Mask, int W, int H)>();
                var removed = new HashSet<string>();
                foreach (var art in pack.art ?? Array.Empty<PackArt>())
                {
                    if (!ArtKey.IsMatch(art.key ?? "")) throw new InvalidOperationException($"Item picture key '{art.key}' is not valid.");
                    if (string.IsNullOrEmpty(art.png)) { removed.Add(art.key); continue; }
                    EditorUtility.DisplayProgressBar("TidyRoom art board", "Item picture " + art.key, 0.2f);
                    pictures[art.key] = Picture(art.png, art.size, art.key);
                }

                var masks = new Dictionary<string, Shape>();
                Shape PictureOf(string key)
                {
                    if (masks.TryGetValue(key, out var shape)) return shape;
                    if (pictures.TryGetValue(key, out var p)) return masks[key] = ItemArt.ParseMask(p.Mask);
                    if (removed.Contains(key)) return masks[key] = null;
                    var file = $"{MaskFolder}/{ItemArt.FileName(key)}.txt";
                    return masks[key] = File.Exists(file) ? ItemArt.ParseMask(File.ReadAllText(file)) : null;
                }

                // ---- layouts, and every level they or a changed picture touch ----
                var layouts = (pack.levels ?? Array.Empty<PackLevel>()).Where(l => l.hasItems)
                    .ToDictionary(l => l.level, l => new LayoutFile
                    {
                        schema = l.types != null && l.types.Length > 0 ? LayoutFile.SchemaWithTypes : LayoutFile.Schema, level = l.level,
                        types = l.types ?? Array.Empty<LayoutType>(), items = l.items ?? Array.Empty<LayoutItem>(),
                        boxOrder = BoxOrder(l)
                    });
                var changedArt = new HashSet<string>(pictures.Keys.Where(k => Changed(k, pictures[k].Png, pictures[k].Mask)).Concat(removed.Where(k => File.Exists(ItemPath(k)))));
                var safeOf = (pack.levels ?? Array.Empty<PackLevel>()).ToDictionary(l => l.level, l => new RoomBackdropFile { level = l.level, safe = l.safe, safeOver = l.safeOver, openBoxes = l.openBoxes });
                var built = new Dictionary<int, LevelData>();
                var problems = new SortedDictionary<int, string>();
                var implied = new HashSet<int>((pack.levels ?? Array.Empty<PackLevel>()).Where(l => l.boxOrder == null || l.boxOrder.Length == 0).Select(l => l.level));
                var files = Directory.GetFiles(LevelFolder, "level*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();
                for (var i = 0; i < files.Length; i++)
                {
                    var data = JsonUtility.FromJson<LevelData>(File.ReadAllText(files[i]));
                    var newLayout = layouts.TryGetValue(data.level, out var layout) && !SameLayout(data.level, layout);
                    var newBoxes = safeOf.TryGetValue(data.level, out var sent) && new LevelData { openBoxes = sent.openBoxes }.OpenBoxes != data.OpenBoxes;
                    if (!newLayout && !newBoxes && !data.items.Any(it => changedArt.Contains(ItemArt.Key(data, it)))) continue;
                    EditorUtility.DisplayProgressBar("TidyRoom art board", $"Level {data.level}", 0.3f + 0.6f * i / files.Length);
                    if (layout == null)
                    {
                        var saved = $"{LayoutFolder}/level{data.level:00}.json";
                        if (File.Exists(saved)) layout = JsonUtility.FromJson<LayoutFile>(File.ReadAllText(saved));
                    }

                    if (!safeOf.TryGetValue(data.level, out var backdrop)) backdrop = LevelMenu.BackdropOf(data.level);
                    try { built[data.level] = RoomLayout.Build(data, layout, PictureOf, backdrop); }
                    catch (InvalidOperationException e) when (newLayout && implied.Contains(data.level) && e.Message.Contains("board's box order"))
                    {
                        // nobody chose that order as a list: the game's own queue
                        layout.boxOrder = Array.Empty<string>();
                        try { built[data.level] = RoomLayout.Build(data, layout, PictureOf, backdrop); }
                        catch (InvalidOperationException again) { problems[data.level] = Explain(again.Message); }
                    }
                    catch (InvalidOperationException e) { problems[data.level] = Explain(e.Message); }
                }

                // ---- a level that cannot be taken keeps its layout, backdrop and boxes, with the new item pictures where they still fit ----
                foreach (var level in problems.Keys)
                {
                    layouts.Remove(level);
                    var data = JsonUtility.FromJson<LevelData>(File.ReadAllText($"{LevelFolder}/level{level:00}.json"));
                    var keys = data.items.Select(it => ItemArt.Key(data, it)).ToArray();
                    removed.ExceptWith(keys);   // its pictures stay while it is still drawn with them
                    foreach (var key in keys) masks.Remove(key);
                    if (!keys.Any(changedArt.Contains)) continue;
                    var saved = $"{LayoutFolder}/level{level:00}.json";
                    var old = File.Exists(saved) ? JsonUtility.FromJson<LayoutFile>(File.ReadAllText(saved)) : null;
                    try { built[level] = RoomLayout.Build(data, old, PictureOf, LevelMenu.BackdropOf(level)); }
                    catch (InvalidOperationException) { }   // the level file as it stands is still a checked one
                }

                if (problems.Count > 0)
                    skipped = "These levels were NOT taken and stay as they were in the game. Fix them on the board, download the pack again, then sync:\n\n" +
                              string.Join("\n", problems.Select(p => $"Level {p.Key}: {p.Value}"));

                // ---- backgrounds: BackdropMenu reads the same levels[].layers and checks before writing ----
                EditorUtility.DisplayProgressBar("TidyRoom art board", "Backgrounds", 0.92f);
                var backgrounds = BackdropMenu.Import(json, problems.Keys);

                // ---- write ----
                Directory.CreateDirectory(ItemFolder);
                Directory.CreateDirectory(MaskFolder);
                foreach (var pair in pictures)
                {
                    File.WriteAllBytes(ItemPath(pair.Key), pair.Value.Png);
                    File.WriteAllText($"{MaskFolder}/{ItemArt.FileName(pair.Key)}.txt", pair.Value.Mask);
                }

                foreach (var key in removed)
                {
                    AssetDatabase.DeleteAsset(ItemPath(key));
                    AssetDatabase.DeleteAsset($"{MaskFolder}/{ItemArt.FileName(key)}.txt");
                }

                // 0: a pack from before the board had it, the game keeps its own
                var set = new BoardUiFile
                {
                    basketScale = pack.basketScale, basketLift = pack.basketLift, trayScale = pack.trayScale, trayLift = pack.trayLift,
                    boosterScale = pack.boosterScale, boosterLift = pack.boosterLift,
                };
                float Round(float value, int digits) => (float)Math.Round(value, digits);
                var ui = new BoardUiFile
                {
                    schema = BoardUiFile.Schema, basketScale = Round(set.BasketScale, 2), basketLift = Round(set.BasketLift, 1),
                    trayScale = Round(set.TrayScale, 2), trayLift = Round(set.TrayLift, 1),
                    boosterScale = Round(set.BoosterScale, 2), boosterLift = Round(set.BoosterLift, 1),
                };
                if (pack.basketScale > 0f) File.WriteAllText($"{BackdropFolder}/{BoardUiFile.FileName}.json", JsonUtility.ToJson(ui, true));

                var codesPath = $"{ItemFolder}/{ItemCodesFile.FileName}.json";
                var codes = (pack.art ?? Array.Empty<PackArt>()).Where(a => !string.IsNullOrWhiteSpace(a.code))
                    .Select(a => new ItemCode { key = a.key, code = a.code.Trim() }).OrderBy(c => c.key, StringComparer.Ordinal).ToArray();
                if (codes.Length > 0 || File.Exists(codesPath))
                    File.WriteAllText(codesPath, JsonUtility.ToJson(new ItemCodesFile { schema = ItemCodesFile.Schema, items = codes }, true));

                if (layouts.Count > 0) Directory.CreateDirectory(LayoutFolder);
                foreach (var pair in layouts) File.WriteAllText($"{LayoutFolder}/level{pair.Key:00}.json", JsonUtility.ToJson(pair.Value, true));
                foreach (var pair in built) File.WriteAllText($"{LevelFolder}/level{pair.Key:00}.json", JsonUtility.ToJson(pair.Value));
                AssetDatabase.Refresh();

                var lines = new StringBuilder();
                if (skipped.Length > 0) lines.AppendLine(skipped).AppendLine();
                lines.AppendLine($"Board pack {pack.exportedAt} ({Path.GetFileName(path)}):");
                lines.AppendLine(backgrounds);
                if (pack.basketScale > 0f) lines.AppendLine($"Baskets: {ui.basketScale * 100f:0}% of full size, moved up {ui.basketLift:0.#}; tray {ui.trayScale * 100f:0}%, up {ui.trayLift:0.#}; boosters {ui.boosterScale * 100f:0}%, up {ui.boosterLift:0.#}");
                if (codes.Length > 0) lines.AppendLine($"Item codes: {codes.Length}");
                lines.AppendLine($"Item pictures: {pictures.Count} ({pictures.Count(p => changedArt.Contains(p.Key))} new or changed)" +
                                 (pictures.Count > 0 ? ": " + string.Join(", ", pictures.Select(p => $"{p.Key} {p.Value.W}×{p.Value.H}")) : "") +
                                 (removed.Count > 0 ? $"; taken away: {string.Join(", ", removed)}" : ""));
                lines.Append(built.Count > 0
                    ? "Levels worked out again: " + string.Join(", ", built.Values.Select(d => $"{d.level} ({d.trayPicks} tray picks, {d.OpenBoxes} boxes open)"))
                    : "No level's items or boxes changed.");
                report = "[ArtBoard] " + lines;
                if (skipped.Length > 0) Debug.LogWarning(report);
                else Debug.Log(report);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[ArtBoard] " + e.Message);
                EditorUtility.DisplayDialog("TidyRoom art board", e.Message, "OK");
                return false;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static string ItemPath(string key) => $"{ItemFolder}/{ItemArt.FileName(key)}.png";

        private static bool Changed(string key, byte[] png, string mask)
        {
            var outline = $"{MaskFolder}/{ItemArt.FileName(key)}.txt";
            return !File.Exists(ItemPath(key)) || !File.Exists(outline) || !File.ReadAllBytes(ItemPath(key)).SequenceEqual(png) ||
                   File.ReadAllText(outline).Replace("\r", "") != mask;
        }

        private static bool SameLayout(int level, LayoutFile layout)
        {
            var saved = $"{LayoutFolder}/level{level:00}.json";
            return File.Exists(saved) && File.ReadAllText(saved) == JsonUtility.ToJson(layout, true);
        }

        /// <summary>The order a level's baskets open in: its own list, else one basket per group in the order of the level's
        /// groups, as the board shows it (since 2026-12-30).</summary>
        private static string[] BoxOrder(PackLevel l)
        {
            if (l.boxOrder != null && l.boxOrder.Length > 0) return l.boxOrder;
            if (l.types == null || l.items == null) return Array.Empty<string>();
            var order = l.types.Where((_, k) => l.items.Any(i => i.type == k)).Select(t => t.group).ToArray();
            return order.Any(string.IsNullOrEmpty) || order.Distinct().Count() < order.Length ? Array.Empty<string>() : order;
        }

        private static string Explain(string why) =>
            why.Contains("board's box order") ? $"it cannot be won with this basket order and {LevelState.BaseTraySlots} tray slots: change the order, or move some items apart"
            : why.Contains("cannot win") ? $"it can no longer be won with {LevelState.BaseTraySlots} tray slots: too many items lie on each other, move some apart"
            : why.Contains("not the level's items") ? "its items differ from the level in the game (the level changed): on the board press “Nạp level từ game”, then lay it out again"
            : why;

        /// <summary>The picture as the game takes it: cut to its drawn pixels, at its own resolution up to
        /// <see cref="MaxItemPixels"/>; its PNG and its tap outline, long side <paramref name="size"/> room units (alpha of one
        /// half or more, as RoomItemView counts a tap).</summary>
        private static (byte[] Png, string Mask, int W, int H) Picture(string dataUrl, float size, string key)
        {
            const string head = "data:image/png;base64,";
            if (!dataUrl.StartsWith(head, StringComparison.Ordinal)) throw new InvalidOperationException($"Item picture {key} is not a PNG.");
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!src.LoadImage(Convert.FromBase64String(dataUrl.Substring(head.Length)))) throw new InvalidOperationException($"Item picture {key} cannot be read.");
                var px = src.GetPixels32();
                int w = src.width, h = src.height, x0 = w, y0 = h, x1 = -1, y1 = -1;
                for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                    if (px[y * w + x].a > 8) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
                if (x1 < 0) throw new InvalidOperationException($"Item picture {key} is fully transparent.");
                int cw = x1 - x0 + 1, ch = y1 - y0 + 1;
                var k = Mathf.Clamp(Mathf.Round(size > 0f ? size : 200f), 8f, MaxArt) / Math.Max(cw, ch);
                int tw = Math.Max(1, Mathf.RoundToInt(cw * k)), th = Math.Max(1, Mathf.RoundToInt(ch * k));
                var outPx = Resample(px, w, x0, y0, cw, ch, tw, th);

                var shrink = Math.Min(1f, MaxItemPixels / (float)Math.Max(cw, ch));
                int pw = Math.Max(1, Mathf.RoundToInt(cw * shrink)), ph = Math.Max(1, Mathf.RoundToInt(ch * shrink));
                var dst = new Texture2D(pw, ph, TextureFormat.RGBA32, false);
                dst.SetPixels32(Resample(px, w, x0, y0, cw, ch, pw, ph));
                dst.Apply();
                var png = dst.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(dst);

                // mask rows from the top; texture rows run from the bottom
                var mask = new StringBuilder().Append(tw).Append(' ').Append(th).Append('\n');
                for (var row = 0; row < th; row++)
                {
                    var y = th - 1 - row;
                    var first = true;
                    for (var x = 0; x < tw;)
                    {
                        if (outPx[y * tw + x].a < 128) { x++; continue; }
                        var start = x;
                        while (x < tw && outPx[y * tw + x].a >= 128) x++;
                        if (!first) mask.Append(' ');
                        mask.Append(start).Append(':').Append(x - start);
                        first = false;
                    }

                    mask.Append('\n');
                }

                return (png, mask.ToString(), pw, ph);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(src);
            }
        }

        /// <summary>Area average when shrinking, bilinear when growing; colours weighted by alpha so edges keep no dark fringe.</summary>
        private static Color32[] Resample(Color32[] px, int stride, int ox, int oy, int cw, int ch, int tw, int th)
        {
            var result = new Color32[tw * th];
            float sx = (float)cw / tw, sy = (float)ch / th;
            for (var y = 0; y < th; y++)
            for (var x = 0; x < tw; x++)
            {
                float r = 0, g = 0, b = 0, a = 0, n = 0;
                if (sx >= 1f && sy >= 1f)
                {
                    int ax = (int)(x * sx), bx = Math.Max(ax + 1, (int)((x + 1) * sx)), ay = (int)(y * sy), by = Math.Max(ay + 1, (int)((y + 1) * sy));
                    for (var yy = ay; yy < Math.Min(by, ch); yy++)
                    for (var xx = ax; xx < Math.Min(bx, cw); xx++)
                    {
                        var c = px[(oy + yy) * stride + ox + xx];
                        r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a; n++;
                    }
                }
                else
                {
                    float fx = Mathf.Clamp((x + 0.5f) * sx - 0.5f, 0f, cw - 1), fy = Mathf.Clamp((y + 0.5f) * sy - 0.5f, 0f, ch - 1);
                    int ix = (int)fx, iy = (int)fy, jx = Math.Min(ix + 1, cw - 1), jy = Math.Min(iy + 1, ch - 1);
                    float tx = fx - ix, ty = fy - iy;
                    void Add(int cx, int cy, float wgt)
                    {
                        var c = px[(oy + cy) * stride + ox + cx];
                        r += c.r * c.a * wgt; g += c.g * c.a * wgt; b += c.b * c.a * wgt; a += c.a * wgt; n += wgt;
                    }

                    Add(ix, iy, (1 - tx) * (1 - ty)); Add(jx, iy, tx * (1 - ty)); Add(ix, jy, (1 - tx) * ty); Add(jx, jy, tx * ty);
                }

                result[y * tw + x] = a <= 0f
                    ? new Color32(0, 0, 0, 0)
                    : new Color32((byte)Mathf.Clamp(r / a, 0, 255), (byte)Mathf.Clamp(g / a, 0, 255), (byte)Mathf.Clamp(b / a, 0, 255), (byte)Mathf.Clamp(a / n, 0, 255));
            }

            return result;
        }
    }
}
