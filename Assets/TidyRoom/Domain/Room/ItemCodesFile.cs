using System;
using System.Collections.Generic;

namespace Game.Domain
{
    /// <summary>
    /// The artist's own code for each item picture (the art board's "Code"), in Resources/Items/item-codes.json. A label beside
    /// the art key: levels and pictures still go by <see cref="ItemArt.Key"/>. Plain fields so JsonUtility can read it.
    /// </summary>
    [Serializable]
    public sealed class ItemCodesFile
    {
        public const string Schema = "tidyroom-item-codes/v1";
        public const string FileName = "item-codes";

        public string schema;
        public ItemCode[] items;

        /// <summary>Art key to code, without the pictures that have none.</summary>
        public Dictionary<string, string> ByKey()
        {
            var codes = new Dictionary<string, string>();
            foreach (var item in items ?? Array.Empty<ItemCode>())
                if (item != null && !string.IsNullOrEmpty(item.key) && !string.IsNullOrWhiteSpace(item.code)) codes[item.key] = item.code.Trim();
            return codes;
        }
    }

    [Serializable]
    public sealed class ItemCode
    {
        public string key;
        public string code;
    }
}
