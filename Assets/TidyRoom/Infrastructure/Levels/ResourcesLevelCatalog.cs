using System;
using System.Collections.Generic;
using Game.Application;
using Game.Domain;
using UnityEngine;

namespace Game.Infrastructure
{
    /// <summary>
    /// Reads the shipped levels from <c>Assets/TidyRoom/Resources/Levels/level01.json</c>, <c>level02.json</c> … without a gap.
    /// Each file is parsed on first use and kept.
    /// </summary>
    public sealed class ResourcesLevelCatalog : ILevelCatalog
    {
        private const string Folder = "Levels";
        private readonly Dictionary<int, (LevelData Data, string Stamp)> _loaded = new Dictionary<int, (LevelData, string)>();
        private int _count = -1;

        public int Count
        {
            get
            {
                if (_count >= 0) return _count;
                _count = Resources.LoadAll<TextAsset>(Folder).Length;
                if (_count == 0) throw new InvalidOperationException($"No level files in Resources/{Folder}.");
                return _count;
            }
        }

        public LevelData GetLevel(int number) => Load(number).Data;
        public string Stamp(int number) => Load(number).Stamp;

        private (LevelData Data, string Stamp) Load(int number)
        {
            if (_loaded.TryGetValue(number, out var known)) return known;
            if (number < 1 || number > Count) throw new ArgumentOutOfRangeException(nameof(number), number, $"Levels ship 1..{Count}.");
            var asset = Resources.Load<TextAsset>($"{Folder}/level{number:00}");
            if (asset == null) throw new InvalidOperationException($"No level file at Resources/{Folder}/level{number:00}.json.");
            var level = (JsonUtility.FromJson<LevelData>(asset.text), $"{number}:{Hash(asset.text):x8}");
            _loaded[number] = level;
            return level;
        }

        // FNV-1a: the same on every device and run, unlike string.GetHashCode
        private static uint Hash(string text)
        {
            uint hash = 2166136261;
            foreach (char c in text) hash = (hash ^ c) * 16777619;
            return hash;
        }
    }
}
