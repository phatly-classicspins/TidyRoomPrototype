using System;
using System.Collections.Generic;
using ClassicSpins.PrototypeFramework.Application;
using Game.Domain;
using Game.Presentation;
using Game.Views;
using UnityEngine;

namespace Game.Infrastructure
{
    /// <summary>
    /// Reads <c>Assets/TidyRoom/Resources/Backgrounds/levelNN.json</c> (written by TidyRoom/Backgrounds/Import Board Export)
    /// and the sprites it names from the same folder. A level without a file, or a file that cannot be read, has no painted
    /// backdrop: the room draws its stand-in and the game goes on.
    /// </summary>
    public sealed class ResourcesRoomBackdrops : IRoomBackdrops
    {
        private const string Folder = "Backgrounds";
        private readonly Dictionary<int, RoomBackdropLayer[]> _loaded = new Dictionary<int, RoomBackdropLayer[]>();
        private readonly Dictionary<int, float> _zoom = new Dictionary<int, float>();
        private readonly Dictionary<int, Rect> _safe = new Dictionary<int, Rect>();
        private readonly Dictionary<int, float> _safeOver = new Dictionary<int, float>();
        private readonly ILog _log;
        private BoardUiFile _ui;   // null: not read yet

        public ResourcesRoomBackdrops(ILog log) => _log = log;

        public RoomBackdropLayer[] For(int level)
        {
            if (_loaded.TryGetValue(level, out var known)) return known;
            var layers = Load(level);
            _loaded[level] = layers;
            return layers;
        }

        public Rect SafeArea(int level)
        {
            if (!_loaded.ContainsKey(level)) For(level);
            return _safe.TryGetValue(level, out var safe) ? safe : default;
        }

        public float SafeOver(int level)
        {
            if (!_loaded.ContainsKey(level)) For(level);
            return _safeOver.TryGetValue(level, out var over) ? over : 0f;
        }

        public float MaxZoom(int level)
        {
            if (!_loaded.ContainsKey(level)) For(level);
            return _zoom.TryGetValue(level, out var zoom) ? zoom : 1f;
        }

        public BoardUiFile Ui => _ui ??= LoadUi();

        private BoardUiFile LoadUi()
        {
            var asset = Resources.Load<TextAsset>($"{Folder}/{BoardUiFile.FileName}");
            if (asset == null) return new BoardUiFile();
            try { return JsonUtility.FromJson<BoardUiFile>(asset.text) ?? new BoardUiFile(); }
            catch (Exception e)
            {
                _log.Warn($"[Backdrops] {BoardUiFile.FileName}: unreadable file ({e.Message}); the boxes, the tray and the boosters stay as the prefab has them.");
                return new BoardUiFile();
            }
        }

        private RoomBackdropLayer[] Load(int level)
        {
            var asset = Resources.Load<TextAsset>($"{Folder}/level{level:00}");
            if (asset == null) return Array.Empty<RoomBackdropLayer>();

            RoomBackdropFile file;
            try { file = JsonUtility.FromJson<RoomBackdropFile>(asset.text); }
            catch (Exception e)
            {
                _log.Warn($"[Backdrops] level {level}: unreadable file ({e.Message}); the stand-in is drawn.");
                return Array.Empty<RoomBackdropLayer>();
            }

            if (file != null) _zoom[level] = file.MaxZoom;
            if (file != null) _safeOver[level] = file.SafeOver;
            if (file != null && file.TryGetSafe(out var sx, out var sy, out var sw, out var sh))
                _safe[level] = new Rect(sx - sw / 2f, sy - sh / 2f, sw, sh);
            // A level may override the approved shared art preset; both are cached with its backdrop.
            var backdropMaterial = Resources.Load<Material>($"{Folder}/level{level:00}_BackdropColor")
                ?? Resources.Load<Material>($"{Folder}/DefaultBackdropColor");
            var itemMaterial = Resources.Load<Material>($"{Folder}/level{level:00}_ItemColor")
                ?? Resources.Load<Material>($"{Folder}/DefaultItemColor");
            var layers = new List<RoomBackdropLayer>();
            foreach (var layer in file?.layers ?? Array.Empty<BackdropLayerData>())
            {
                var sprite = string.IsNullOrEmpty(layer.sprite) ? null : Resources.Load<Sprite>($"{Folder}/{layer.sprite}");
                if (sprite == null)
                {
                    _log.Warn($"[Backdrops] level {level}: no sprite '{layer.sprite}' in Resources/{Folder}; that layer is left out.");
                    continue;
                }

                layers.Add(new RoomBackdropLayer
                {
                    Sprite = sprite, BackdropMaterial = backdropMaterial, ItemMaterial = itemMaterial, X = layer.x, Y = layer.y, Width = layer.width, Height = layer.height, Angle = layer.rot, Flip = layer.flip,
                });
            }

            return layers.ToArray();
        }
    }
}
