using System;
using System.Collections.Generic;
using System.Globalization;
using Game.Domain;

namespace Game.Application
{
    /// <summary>The four colours the Collection Event asks for (designer GDD 7.5). Items of any other colour count for none.</summary>
    public enum ItemColor { Yellow, Red, Blue, Purple }

    public static class ItemColors
    {
        public const int Count = 4;

        /// <summary>The event colour of an item type's hue (degrees); null for green and the like.</summary>
        public static ItemColor? Of(float hue)
        {
            hue = (hue % 360f + 360f) % 360f;
            if (hue < 25f || hue >= 325f) return ItemColor.Red;
            if (hue < 75f) return ItemColor.Yellow;
            if (hue < 165f) return null;
            return hue < 255f ? ItemColor.Blue : ItemColor.Purple;
        }

        public static ItemColor? Of(LevelData data, int item) => Of(data.types[data.items[item].type].hue);

        /// <summary>Items of each colour in a level: a won level cleared them all.</summary>
        public static int[] CountIn(LevelData data)
        {
            var n = new int[Count];
            for (int i = 0; i < data.items.Length; i++)
                if (Of(data, i) is ItemColor c) n[(int)c]++;
            return n;
        }
    }

    /// <summary>What a milestone or a rank pays. Granted in one save by <see cref="LevelProgressService.GrantReward"/>.</summary>
    public readonly struct RewardBundle
    {
        public readonly int Coins, Hint, Magnet, ExtraBasket, LifeMinutes;

        public RewardBundle(int coins = 0, int hint = 0, int magnet = 0, int basket = 0, int lifeMinutes = 0)
        {
            Coins = coins; Hint = hint; Magnet = magnet; ExtraBasket = basket; LifeMinutes = lifeMinutes;
        }

        public bool IsEmpty => Coins <= 0 && Hint <= 0 && Magnet <= 0 && ExtraBasket <= 0 && LifeMinutes <= 0;
        public int Of(Booster id) => id == Booster.Hint ? Hint : id == Booster.Magnet ? Magnet : ExtraBasket;

        public static RewardBundle operator +(RewardBundle a, RewardBundle b) => new RewardBundle(a.Coins + b.Coins, a.Hint + b.Hint,
            a.Magnet + b.Magnet, a.ExtraBasket + b.ExtraBasket, a.LifeMinutes + b.LifeMinutes);
    }

    /// <summary>The same roll for the same seed and place, on every run and device: no generator state to save.</summary>
    public static class SeedRoll
    {
        /// <summary>0 (inclusive) to 1 (exclusive).</summary>
        public static double Unit(long seed, int a, int b = 0, int c = 0)
        {
            ulong x = unchecked((ulong)seed);
            foreach (int part in new[] { a, b, c })
            {
                x = unchecked(x + 0x9E3779B97F4A7C15UL + (ulong)(uint)part * 0xD1B54A32D192ED03UL);
                x = unchecked((x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL);
                x = unchecked((x ^ (x >> 27)) * 0x94D049BB133111EBUL);
                x ^= x >> 31;
            }

            return (x >> 11) / (double)(1UL << 53);
        }

        public static int Below(int n, long seed, int a, int b = 0, int c = 0) => (int)(Unit(seed, a, b, c) * n);
    }

    /// <summary>Remote-config lists: numbers, or "low-high" ranges, with a comma between. A malformed entry is skipped.</summary>
    public static class ConfigLists
    {
        public static List<string> Parts(string text, char separator = ',')
        {
            var list = new List<string>();
            text ??= string.Empty;
            int start = 0;
            for (int i = 0; i <= text.Length; i++)
            {
                if (i < text.Length && text[i] != separator) continue;
                string part = text.Substring(start, i - start).Trim();
                if (part.Length > 0) list.Add(part);
                start = i + 1;
            }

            return list;
        }

        public static double[] Numbers(string text)
        {
            var list = new List<double>();
            foreach (string part in Parts(text))
                if (Number(part, out double v)) list.Add(v);
            return list.ToArray();
        }

        public static (double Min, double Max)[] Ranges(string text)
        {
            var list = new List<(double, double)>();
            foreach (string part in Parts(text))
            {
                var ends = Parts(part, '-');
                if (ends.Count == 0 || !Number(ends[0], out double min)) continue;
                double max = ends.Count > 1 && Number(ends[1], out double m) ? m : min;
                list.Add((Math.Min(min, max), Math.Max(min, max)));
            }

            return list.ToArray();
        }

        /// <summary><paramref name="text"/> when it holds <paramref name="count"/> numbers of 0 or more, else <paramref name="fallback"/>.</summary>
        public static double[] NumbersOr(string text, int count, string fallback)
        {
            var list = Numbers(text);
            return list.Length == count && Array.TrueForAll(list, v => v >= 0) ? list : Numbers(fallback);
        }

        private static bool Number(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }

    internal static class ProgressSaves
    {
        /// <summary>Change and persist, or restore (G18).</summary>
        public static bool TryChange(this IProgressStore store, Action<ProgressModel> change)
        {
            var before = store.Progress.Clone();
            try { change(store.Progress); store.Save(); return true; }
            catch (Exception) { store.Progress.CopyFrom(before); return false; }
        }
    }
}
