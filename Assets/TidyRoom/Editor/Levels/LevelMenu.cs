using System;
using System.IO;
using Game.Domain;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    public static class LevelMenu
    {
        private const string SpecPath = "Assets/TidyRoom/Editor/Levels/level-specs.json";
        private const string LevelFolder = "Assets/TidyRoom/Resources/Levels";
        private const string ConfigFolder = "Assets/TidyRoom/Editor/Levels/Configs";
        private const string CatalogPath = "Assets/TidyRoom/Editor/Levels/item-catalog.json";
        private const string LayoutFolder = "Assets/TidyRoom/Editor/Levels/Layouts";
        private const string BackdropFolder = "Assets/TidyRoom/Resources/Backgrounds";
        private const string MaskFolder = "Assets/TidyRoom/Editor/Levels/ItemMasks";

        /// <summary>A level with a config (Configs/level_000NN.json) is built from it; any other is generated from its spec.</summary>
        [MenuItem("TidyRoom/Levels/Rebuild")]
        public static void Rebuild()
        {
            var specs = JsonUtility.FromJson<LevelSpecFile>(File.ReadAllText(SpecPath));
            var catalog = JsonUtility.FromJson<ItemCatalog>(File.ReadAllText(CatalogPath));
            try
            {
                for (var i = 0; i < specs.levels.Length; i++)
                {
                    var spec = specs.levels[i];
                    EditorUtility.DisplayProgressBar("TidyRoom", $"Level {spec.level}", (float)i / specs.levels.Length);
                    var config = $"{ConfigFolder}/level_{spec.level:00000}.json";
                    var size = 1f;
                    var data = File.Exists(config)
                        ? LevelConfigImporter.Build(JsonUtility.FromJson<LevelConfig>(File.ReadAllText(config)), catalog, out size)
                        : WithElements(LevelGenerator.Build(spec), spec);
                    if (data.level != spec.level) throw new InvalidOperationException($"{config} says it is level {data.level}.");
                    data = ApplyBoard(data, out var board);
                    File.WriteAllText($"{LevelFolder}/level{spec.level:00}.json", JsonUtility.ToJson(data));
                    var from = (File.Exists(config) ? $"from its config, items at {size:0.##} of their size" : "generated") + board;
                    Debug.Log($"Level {spec.level} ({from}): {data.items.Length} items, tray picks {data.trayPicks} (spec {spec.trayPicks}).");
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            AssetDatabase.Refresh();
        }

        /// <summary>The spec's locked tray places, cabinets and tied pairs put into a generated level, and the level solved again with them.</summary>
        public static LevelData WithElements(LevelData data, LevelSpec spec)
        {
            data.lockedSlots = spec.lockedSlots ?? Array.Empty<int>();
            data = DrawerLayout.Put(data, spec.drawers, item => ShapeLibrary.Get(data.types[item.type].shape));
            data = PairLayout.Tie(data, spec.tiedPairs);
            if (data.lockedSlots.Length == 0 && data.pairs.Length == 0) return data;
            if (!RoomLayout.Solve(data)) throw new InvalidOperationException($"Level {data.level}: the auto player cannot win it with its elements.");
            var problems = LevelCheck.Problems(data);
            if (problems.Count > 0) throw new InvalidOperationException($"Level {data.level}: {string.Join("; ", problems)}.");
            return data;
        }

        /// <summary>The level's backdrop file as the game has it, or null.</summary>
        internal static RoomBackdropFile BackdropOf(int level)
        {
            var path = $"{BackdropFolder}/level{level:00}.json";
            return File.Exists(path) ? JsonUtility.FromJson<RoomBackdropFile>(File.ReadAllText(path)) : null;
        }

        /// <summary>
        /// What the art board set for the level: its item layout (Layouts/levelNN.json) and the outlines of item pictures it
        /// has (ItemMasks). With either, what covers what and the solution are worked out again from them (RoomLayout).
        /// </summary>
        public static LevelData ApplyBoard(LevelData data, out string note)
        {
            var layoutPath = $"{LayoutFolder}/level{data.level:00}.json";
            var layout = File.Exists(layoutPath) ? JsonUtility.FromJson<LayoutFile>(File.ReadAllText(layoutPath)) : null;
            var masks = new System.Collections.Generic.Dictionary<string, Shape>();
            Shape PictureOf(string key)
            {
                if (masks.TryGetValue(key, out var shape)) return shape;
                var path = $"{MaskFolder}/{ItemArt.FileName(key)}.txt";
                return masks[key] = File.Exists(path) ? ItemArt.ParseMask(File.ReadAllText(path)) : null;
            }

            var pictured = 0;
            foreach (var item in data.items)
                if (PictureOf(ItemArt.Key(data, item)) != null) pictured++;
            var backdrop = BackdropOf(data.level);
            var sameBoxes = backdrop == null || new LevelData { openBoxes = backdrop.openBoxes }.OpenBoxes == data.OpenBoxes;
            if (layout == null && pictured == 0 && sameBoxes) { note = ""; return data; }
            try
            {
                var built = RoomLayout.Build(data, layout, PictureOf, backdrop);
                note = $", art board: {(layout != null ? "its layout, " : "")}{pictured} item(s) with a picture, {built.OpenBoxes} boxes open at the start";
                return built;
            }
            catch (InvalidOperationException e)
            {
                throw new InvalidOperationException($"Level {data.level}, with what the art board set: {e.Message}.", e);
            }
        }
    }
}
