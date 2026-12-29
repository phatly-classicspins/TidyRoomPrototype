using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Domain;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// The art board's round trip. <b>Export Levels For Board</b> writes every shipped level (room size, items and their
    /// silhouettes) into one file the artist loads on the board, so the backdrop is placed against the real layout.
    /// <b>Import Board Export</b> reads the file the board saves (schema <see cref="BoardSchema"/>): every picture it carries
    /// is written as a PNG into Resources/Backgrounds, and each level's placement as Resources/Backgrounds/levelNN.json, which
    /// the game reads at run time. The PNG bytes come from the file itself, so the game shows exactly what the artist placed.
    /// </summary>
    public static class BackdropMenu
    {
        public const string BoardSchema = "tidyroom-backdrop-board/v1";
        public const string LevelsSchema = "tidyroom-board-levels/v3";
        private const string LevelFolder = "Assets/TidyRoom/Resources/Levels";
        private const string BackdropFolder = "Assets/TidyRoom/Resources/Backgrounds";
        private const int MaxTexture = 4096;
        private static readonly Regex SpriteName = new Regex("^[a-z0-9_]{1,64}$");

        // ---- board → game ---------------------------------------------------------------------------------

        [Serializable] private sealed class BoardFile { public string schema; public BoardLevel[] levels; }
        [Serializable] private sealed class BoardLevel { public int level; public BoardLayer[] layers; public float maxZoom; public float[] safe; public float safeOver; public int openBoxes; }

        [Serializable]
        private sealed class BoardLayer
        {
            public string sprite;
            public float x, y, width, height, rot;
            public bool flip;

            /// <summary>data:image/png;base64,…</summary>
            public string png;
        }

        [MenuItem("TidyRoom/Backgrounds/Import Board Export…")]
        public static void Import()
        {
            var path = EditorUtility.OpenFilePanel("Board export (tidyroom-backdrop-board)", "", "json");
            if (string.IsNullOrEmpty(path)) return;
            var report = Import(File.ReadAllText(path));
            AssetDatabase.Refresh();
            Debug.Log($"[Backdrops] imported {Path.GetFileName(path)}:\n{report}");
            EditorUtility.DisplayDialog("TidyRoom backgrounds", report, "OK");
        }

        /// <summary>Writes the pictures and placements; returns one line per level. Throws before writing anything when the file
        /// is not a board export or a picture is broken. Levels in <paramref name="skip"/> keep the backdrop they have.</summary>
        public static string Import(string json, ICollection<int> skip = null)
        {
            var file = JsonUtility.FromJson<BoardFile>(json);
            if (file == null || file.schema != BoardSchema && file.schema != BoardSync.PackSchema) throw new InvalidOperationException($"Not a board export: schema is '{file?.schema}', expected '{BoardSchema}'.");

            // read and check everything first, so a bad file changes nothing
            var pictures = new Dictionary<string, byte[]>();
            var placements = new List<RoomBackdropFile>();
            foreach (var level in file.levels ?? Array.Empty<BoardLevel>())
            {
                if (skip != null && skip.Contains(level.level)) continue;
                if (level.level < 1) throw new InvalidOperationException($"Level number {level.level} is not 1 or more.");
                var layers = new List<BackdropLayerData>();
                foreach (var layer in level.layers ?? Array.Empty<BoardLayer>())
                {
                    if (!SpriteName.IsMatch(layer.sprite ?? "")) throw new InvalidOperationException($"Level {level.level}: sprite name '{layer.sprite}' must be a-z, 0-9 and _.");
                    if (layer.width <= 0f || layer.height <= 0f) throw new InvalidOperationException($"Level {level.level}: '{layer.sprite}' has no size.");
                    var bytes = Png(layer.png, $"Level {level.level}: '{layer.sprite}'");
                    if (pictures.TryGetValue(layer.sprite, out var same) && !same.SequenceEqual(bytes))
                        throw new InvalidOperationException($"Two different pictures are both named '{layer.sprite}'.");
                    pictures[layer.sprite] = bytes;
                    layers.Add(new BackdropLayerData
                    {
                        sprite = layer.sprite, x = Round(layer.x), y = Round(layer.y), width = Round(layer.width), height = Round(layer.height),
                        rot = Round(layer.rot), flip = layer.flip,
                    });
                }

                if (level.maxZoom > RoomBackdropFile.ZoomCeiling) throw new InvalidOperationException($"Level {level.level}: max zoom {level.maxZoom} is above {RoomBackdropFile.ZoomCeiling}.");
                if (level.openBoxes != 0 && (level.openBoxes < LevelData.BaseOpenBoxes || level.openBoxes > LevelData.MaxOpenBoxes))
                    throw new InvalidOperationException($"Level {level.level}: {level.openBoxes} boxes open at the start; it takes {LevelData.BaseOpenBoxes} or {LevelData.MaxOpenBoxes}.");
                placements.Add(new RoomBackdropFile
                {
                    schema = RoomBackdropFile.Schema, level = level.level, layers = layers.ToArray(), maxZoom = level.maxZoom > 1f ? Round(level.maxZoom) : 1f,
                    safe = level.safe != null && level.safe.Length == 4 ? level.safe.Select(Round).ToArray() : Array.Empty<float>(),
                    safeOver = level.safeOver > 0f ? Round(level.safeOver) : 0f,
                    openBoxes = level.openBoxes > LevelData.BaseOpenBoxes ? level.openBoxes : 0,
                });
                if (placements[placements.Count - 1].safe.Length == 4 && !placements[placements.Count - 1].TryGetSafe(out _, out _, out _, out _))
                    throw new InvalidOperationException($"Level {level.level}: the safe area must be wider and taller than 0.");
            }

            Directory.CreateDirectory(BackdropFolder);
            var written = new List<string>();
            foreach (var pair in pictures)
            {
                var asset = $"{BackdropFolder}/{pair.Key}.png";
                File.WriteAllBytes(asset, pair.Value);
                written.Add(asset);
            }

            foreach (var placement in placements)
                File.WriteAllText($"{BackdropFolder}/level{placement.level:00}.json", JsonUtility.ToJson(placement, true));

            AssetDatabase.Refresh();
            foreach (var asset in written) MakeSprite(asset);
            var removed = RemoveUnused();

            return string.Join("\n", placements.Select(p =>
                       $"Level {p.level}: {p.layers.Length} picture(s){(p.layers.Length == 0 ? " (stand-in backdrop)" : ": " + string.Join(", ", p.layers.Select(l => l.sprite)))}{(p.maxZoom > 1f ? $", max zoom ×{p.maxZoom}" : "")}{(p.openBoxes > 0 ? $", {p.openBoxes} boxes open at the start" : "")}"))
                   + (removed.Count > 0 ? $"\nRemoved pictures no level uses any more: {string.Join(", ", removed)}" : "");
        }

        /// <summary>A replaced picture leaves no file behind: every PNG in Resources/Backgrounds that no levelNN.json there
        /// names is deleted.</summary>
        private static List<string> RemoveUnused()
        {
            var used = new HashSet<string>();
            foreach (var file in Directory.GetFiles(BackdropFolder, "level*.json"))
                foreach (var layer in JsonUtility.FromJson<RoomBackdropFile>(File.ReadAllText(file))?.layers ?? Array.Empty<BackdropLayerData>())
                    used.Add(layer.sprite);
            var removed = new List<string>();
            foreach (var png in Directory.GetFiles(BackdropFolder, "*.png"))
            {
                var name = Path.GetFileNameWithoutExtension(png);
                if (used.Contains(name)) continue;
                AssetDatabase.DeleteAsset($"{BackdropFolder}/{name}.png");
                removed.Add(name);
            }

            return removed;
        }

        private static byte[] Png(string dataUrl, string what)
        {
            const string head = "data:image/png;base64,";
            if (string.IsNullOrEmpty(dataUrl) || !dataUrl.StartsWith(head, StringComparison.Ordinal)) throw new InvalidOperationException($"{what}: the picture is not a PNG data URL.");
            var bytes = Convert.FromBase64String(dataUrl.Substring(head.Length));
            var test = new Texture2D(2, 2);
            try
            {
                if (!test.LoadImage(bytes)) throw new InvalidOperationException($"{what}: the PNG cannot be read.");
                if (test.width > MaxTexture || test.height > MaxTexture) throw new InvalidOperationException($"{what}: {test.width}×{test.height} is larger than {MaxTexture}.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(test);
            }

            return bytes;
        }

        /// <summary>A single UI sprite at PPU 1 (the rig ruler), no mipmaps, full size.</summary>
        private static void MakeSprite(string asset)
        {
            if (!(AssetImporter.GetAtPath(asset) is TextureImporter importer)) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 1f;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.maxTextureSize = MaxTexture;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.SaveAndReimport();
        }

        // ---- game → board ---------------------------------------------------------------------------------

        [Serializable] private sealed class LevelsFile { public string schema; public BoardRoom[] levels; public BoardShape[] shapes; }

        [Serializable]
        private sealed class BoardRoom
        {
            public int level;
            public string room;
            public float roomWidth, roomHeight;
            public BoardItem[] items;
            public BoardType[] types;
        }

        [Serializable] private sealed class BoardType { public string group, name, shape; public float hue; public int id; }

        [Serializable]
        private sealed class BoardItem
        {
            public int type, variant;
            public string group, art, key, name, shape;
            public float x, y, rot, scale, hue;
            public bool flip;
        }

        [Serializable] private sealed class BoardShape { public string id; public int width, height; public string png; }

        [MenuItem("TidyRoom/Backgrounds/Export Levels For Board…")]
        public static void ExportLevels()
        {
            var path = EditorUtility.SaveFilePanel("Levels for the art board", "", "tidyroom-board-levels.json", "json");
            if (string.IsNullOrEmpty(path)) return;
            File.WriteAllText(path, ExportLevelsJson());
            Debug.Log($"[Backdrops] levels for the board written to {path}.");
        }

        public static string ExportLevelsJson()
        {
            var rooms = new List<BoardRoom>();
            var shapes = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var path in Directory.GetFiles(LevelFolder, "level*.json").OrderBy(p => p, StringComparer.Ordinal))
            {
                var data = JsonUtility.FromJson<LevelData>(File.ReadAllText(path));
                rooms.Add(new BoardRoom
                {
                    level = data.level, room = data.room, roomWidth = data.roomWidth, roomHeight = data.roomHeight,
                    items = data.items.Select(i => new BoardItem
                    {
                        type = i.type, group = ItemArt.Group(data, i.type), variant = i.variant, art = i.art ?? "", key = ItemArt.Key(data, i), name = data.types[i.type].name,
                        shape = data.types[i.type].shape, x = i.x, y = i.y, rot = i.rot, scale = i.Scale, flip = i.flip, hue = data.types[i.type].hue,
                    }).ToArray(),
                    types = data.types.Select((t, k) => new BoardType { group = ItemArt.Group(data, k), name = t.name, shape = t.shape, hue = t.hue, id = t.id }).ToArray(),
                });
                foreach (var t in data.types) shapes.Add(t.shape);
            }

            return JsonUtility.ToJson(new LevelsFile
            {
                schema = LevelsSchema,
                levels = rooms.ToArray(),
                shapes = shapes.Select(Silhouette).ToArray(),
            });
        }

        /// <summary>The shape's outline as a white picture (the board tints it), the same size the game draws it.</summary>
        private static BoardShape Silhouette(string id)
        {
            var shape = ShapeLibrary.Get(id);
            int w = Mathf.CeilToInt(shape.Width), h = Mathf.CeilToInt(shape.Height);
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                var pixels = new Color32[w * h];
                for (int py = 0; py < h; py++)
                for (int px = 0; px < w; px++)
                {
                    float d = shape.Outline(px + 0.5f - w / 2f, py + 0.5f - h / 2f);
                    pixels[py * w + px] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - d) * 255f));
                }

                texture.SetPixels32(pixels);
                texture.Apply();
                return new BoardShape { id = id, width = w, height = h, png = "data:image/png;base64," + Convert.ToBase64String(texture.EncodeToPNG()) };
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static float Round(float value) => (float)Math.Round(value, 2);
    }
}
