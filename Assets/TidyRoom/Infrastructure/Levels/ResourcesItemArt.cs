using System.Collections.Generic;
using Game.Domain;
using Game.Presentation;
using UnityEngine;

namespace Game.Infrastructure
{
    /// <summary>
    /// Reads item pictures from <c>Assets/TidyRoom/Resources/Items/item_&lt;key&gt;.png</c>, written by the art board's sync.
    /// A key without a picture answers null and the room draws its silhouette.
    /// </summary>
    public sealed class ResourcesItemArt : IItemArt
    {
        private const string Folder = "Items";
        private readonly Dictionary<string, Sprite> _loaded = new Dictionary<string, Sprite>();
        private Dictionary<string, string> _codes;

        public Sprite For(string key)
        {
            if (_loaded.TryGetValue(key, out var known)) return known;
            var sprite = Resources.Load<Sprite>($"{Folder}/{ItemArt.FileName(key)}");
            _loaded[key] = sprite;
            return sprite;
        }

        public string CodeOf(string key) => (_codes ??= LoadCodes()).TryGetValue(key, out var code) ? code : string.Empty;

        private static Dictionary<string, string> LoadCodes()
        {
            var asset = Resources.Load<TextAsset>($"{Folder}/{ItemCodesFile.FileName}");
            var file = asset != null ? JsonUtility.FromJson<ItemCodesFile>(asset.text) : null;
            return (file ?? new ItemCodesFile()).ByKey();
        }
    }
}
