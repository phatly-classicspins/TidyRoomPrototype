using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Game.Domain;

/// <summary>
/// export &lt;levels-dir&gt; &lt;out.json&gt;
///     The board's copy of every level (tidyroom-board-levels/v3): room, types (library group, name, shape, hue), items
///     with their type, group, tone, art key and name,
///     and one white silhouette per placeholder shape.
/// relayout &lt;levels-dir&gt; &lt;layouts-dir&gt; &lt;masks-dir&gt; &lt;backdrops-dir&gt; &lt;out-dir&gt; &lt;level&gt;...
///     Each level from its current file, with the layout and item outlines found in the given folders, covers and solution
///     worked out again (RoomLayout). Writes levelNN.json to out-dir for each that works; prints one JSON result per level.
/// </summary>
internal static class Program
{
    private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
    {
        IncludeFields = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            // JsonUtility writes public fields only; leave out getters such as LevelData.Difficulty and ItemData.Scale
            Modifiers = { info =>
            {
                for (var i = info.Properties.Count - 1; i >= 0; i--)
                    if (info.Properties[i].AttributeProvider is PropertyInfo) info.Properties.RemoveAt(i);
            } }
        }
    };

    private static int Main(string[] args)
    {
        try
        {
            switch (args.FirstOrDefault())
            {
                case "export": Export(args[1], args[2]); return 0;
                case "relayout": return Relayout(args[1], args[2], args[3], args[4], args[5], args.Skip(6).Select(int.Parse).ToArray());
                default: Console.Error.WriteLine("usage: export <levels-dir> <out.json> | relayout <levels> <layouts> <masks> <backdrops> <out> <level>..."); return 2;
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }
    }

    private static LevelData Read(string path) => JsonSerializer.Deserialize<LevelData>(File.ReadAllText(path), Json);

    private static int Relayout(string levels, string layouts, string masks, string backdrops, string outDir, int[] numbers)
    {
        Directory.CreateDirectory(outDir);
        var cache = new Dictionary<string, Shape>();
        Shape PictureOf(string key)
        {
            if (cache.TryGetValue(key, out var s)) return s;
            var path = Path.Combine(masks, ItemArt.FileName(key) + ".txt");
            return cache[key] = File.Exists(path) ? ItemArt.ParseMask(File.ReadAllText(path)) : null;
        }

        var results = new JsonArray();
        var failed = false;
        foreach (var n in numbers)
        {
            var name = $"level{n:00}.json";
            try
            {
                var data = Read(Path.Combine(levels, name));
                var layoutPath = Path.Combine(layouts, name);
                var layout = File.Exists(layoutPath) ? JsonSerializer.Deserialize<LayoutFile>(File.ReadAllText(layoutPath), Json) : null;
                var backdropPath = Path.Combine(backdrops, name);
                var backdrop = File.Exists(backdropPath) ? JsonSerializer.Deserialize<RoomBackdropFile>(File.ReadAllText(backdropPath), Json) : null;
                var built = RoomLayout.Build(data, layout, PictureOf, backdrop);
                File.WriteAllText(Path.Combine(outDir, name), JsonSerializer.Serialize(built, Json));
                var pictured = built.items.Count(i => PictureOf(ItemArt.Key(built, i)) != null);
                results.Add(new JsonObject
                {
                    ["level"] = n, ["ok"] = true, ["items"] = built.items.Length, ["pictured"] = pictured,
                    ["trayPicks"] = built.trayPicks, ["trayPeak"] = built.trayPeak, ["layout"] = layout != null
                });
            }
            catch (Exception e)
            {
                failed = true;
                results.Add(new JsonObject { ["level"] = n, ["ok"] = false, ["msg"] = e.Message });
            }
        }

        Console.WriteLine(results.ToJsonString());
        return failed ? 1 : 0;
    }

    private static void Export(string levels, string outPath)
    {
        var list = new JsonArray();
        var shapes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(levels, "level*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            var d = Read(file);
            var items = new JsonArray();
            foreach (var it in d.items)
            {
                var t = d.types[it.type];
                shapes.Add(t.shape);
                items.Add(new JsonObject
                {
                    ["type"] = it.type, ["group"] = ItemArt.Group(d, it.type), ["variant"] = it.variant, ["art"] = it.art ?? "", ["key"] = ItemArt.Key(d, it), ["name"] = t.name,
                    ["shape"] = t.shape, ["x"] = it.x, ["y"] = it.y, ["rot"] = it.rot, ["scale"] = it.Scale, ["flip"] = it.flip, ["hue"] = t.hue
                });
            }

            list.Add(new JsonObject
            {
                ["level"] = d.level, ["room"] = d.room, ["roomWidth"] = d.roomWidth, ["roomHeight"] = d.roomHeight, ["items"] = items,
                ["types"] = new JsonArray(d.types.Select((t, k) => (JsonNode)new JsonObject
                {
                    ["group"] = ItemArt.Group(d, k), ["name"] = t.name, ["shape"] = t.shape, ["hue"] = t.hue, ["id"] = t.id
                }).ToArray())
            });
        }

        var sh = new JsonArray();
        foreach (var id in shapes)
        {
            var s = ShapeLibrary.Get(id);
            int w = (int)Math.Ceiling(s.Width), h = (int)Math.Ceiling(s.Height);
            var px = new byte[w * h * 4];
            for (var py = 0; py < h; py++)
            for (var x = 0; x < w; x++)
            {
                var dd = s.Outline(x + 0.5f - w / 2f, py + 0.5f - h / 2f);
                var i = ((h - 1 - py) * w + x) * 4;
                px[i] = px[i + 1] = px[i + 2] = 255;
                px[i + 3] = (byte)(Math.Clamp(0.5f - dd, 0f, 1f) * 255);
            }

            sh.Add(new JsonObject { ["id"] = id, ["width"] = w, ["height"] = h, ["png"] = "data:image/png;base64," + Convert.ToBase64String(Png(w, h, px)) });
        }

        File.WriteAllText(outPath, new JsonObject { ["schema"] = "tidyroom-board-levels/v3", ["levels"] = list, ["shapes"] = sh }.ToJsonString());
    }

    // ---- a minimal PNG writer, so the tool needs no image package ----------------------------------------------------

    private static readonly uint[] Crc = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private static byte[] Png(int w, int h, byte[] rgba)
    {
        var ms = new MemoryStream();
        ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var head = new byte[13];
        Be(head, 0, (uint)w);
        Be(head, 4, (uint)h);
        head[8] = 8;
        head[9] = 6;
        Chunk(ms, "IHDR", head);
        var raw = new MemoryStream();
        for (var y = 0; y < h; y++) { raw.WriteByte(0); raw.Write(rgba, y * w * 4, w * 4); }
        var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Optimal, true)) raw.WriteTo(zs);
        Chunk(ms, "IDAT", z.ToArray());
        Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    private static void Be(byte[] b, int at, uint v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        Be(len, 0, (uint)data.Length);
        s.Write(len);
        var td = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        s.Write(td);
        var c = 0xFFFFFFFFu;
        foreach (var x in td) c = Crc[(c ^ x) & 0xFF] ^ (c >> 8);
        var crc = new byte[4];
        Be(crc, 0, c ^ 0xFFFFFFFF);
        s.Write(crc);
    }
}
