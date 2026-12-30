using System;
using System.IO;
using System.Linq;
using Game.Domain;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Room
{
    /// <summary>The art board's item layouts and pictures (RoomLayout, ItemArt) give levels that still ship.</summary>
    public sealed class RoomLayoutTests
    {
        private static LayoutFile LayoutOf(LevelData data) => new LayoutFile
        {
            schema = LayoutFile.Schema, level = data.level,
            items = data.items.Select(i => new LayoutItem
            {
                type = i.type, variant = i.variant, art = i.art, x = i.x, y = i.y, rot = i.rot, scale = i.Scale, flip = i.flip
            }).ToArray()
        };

        // the outline of the picture the game draws the item with; null (its silhouette) for none
        private static Shape? PictureOf(string key)
        {
            var file = RepoLayout.Path("Assets", "TidyRoom", "Editor", "Levels", "ItemMasks", ItemArt.FileName(key) + ".txt");
            return File.Exists(file) ? ItemArt.ParseMask(File.ReadAllText(file)) : null;
        }

        [Test]
        public void A_level_laid_out_as_it_is_stays_valid([NUnit.Framework.Range(1, 40)] int level)
        {
            var data = LevelFileTests.Load(level);
            // the art board does not know cabinets and tied pairs yet: such a level is refused rather than laid out without them
            if (data.drawers.Length > 0 || data.pairs.Length > 0)
            {
                Assert.That(() => RoomLayout.Build(data, LayoutOf(data), _ => null), Throws.InvalidOperationException);
                data = RoomLayout.Build(data, null, _ => null);
                Assert.That(data.drawers.Length + data.pairs.Length, Is.GreaterThan(0));
                Assert.That(LevelCheck.Problems(data), Is.Empty);
                return;
            }

            var built = RoomLayout.Build(data, LayoutOf(data), PictureOf!);
            Assert.That(LevelCheck.Problems(built), Is.Empty);
            Assert.That(built.items.Length, Is.EqualTo(data.items.Length));
            Assert.That(built.covers, Is.EqualTo(data.covers), "the level file was worked out from other pictures than the game's");
        }

        [Test]
        public void A_layout_with_its_own_items_leaves_the_cabinets_and_tied_pairs_out()
        {
            var data = LevelFileTests.Load(1);
            var layout = LayoutOf(data);
            layout.types = data.types.Select(t => new LayoutType { name = t.name, shape = t.shape, hue = t.hue, id = t.id, group = t.group }).ToArray();
            data.drawers = new[] { new DrawerData { first = 0, count = 2 } };
            data.pairs = new[] { new PairData { a = 2, b = 3 } };
            var built = RoomLayout.Build(data, layout, _ => null);
            Assert.That(built.drawers, Is.Empty);
            Assert.That(built.pairs, Is.Empty);
            Assert.That(LevelCheck.Problems(built), Is.Empty);
        }

        [Test]
        public void Items_reordered_by_the_board_keep_the_box_queue_and_get_new_covers()
        {
            var data = LevelFileTests.Load(1);
            var layout = LayoutOf(data);
            layout.items = layout.items.Reverse().ToArray();
            var built = RoomLayout.Build(data, layout, _ => null);
            Assert.That(built.items[0].x, Is.EqualTo(data.items[data.items.Length - 1].x));
            Assert.That(LevelCheck.Problems(built), Is.Empty);
        }

        [Test]
        public void A_layout_with_other_items_is_refused()
        {
            var data = LevelFileTests.Load(2);
            var layout = LayoutOf(data);
            layout.items = layout.items.Skip(1).ToArray();
            Assert.That(() => RoomLayout.Build(data, layout, _ => null), Throws.InvalidOperationException.With.Message.Contains("not the level's items"));
        }

        [Test]
        public void An_item_moved_out_of_the_room_is_refused()
        {
            var data = LevelFileTests.Load(3);
            var layout = LayoutOf(data);
            layout.items[0].x = data.roomWidth;
            Assert.That(() => RoomLayout.Build(data, layout, _ => null), Throws.InvalidOperationException.With.Message.Contains("outside the room"));
        }

        [Test]
        public void An_item_beside_the_room_but_in_the_safe_area_is_kept_and_the_room_grows_to_it()
        {
            var data = LevelFileTests.Load(1);
            var layout = LayoutOf(data);
            layout.items[0].x = data.roomWidth / 2 + 200;
            var backdrop = new RoomBackdropFile { level = 1, safe = new[] { 0f, 0f, data.roomWidth + 600, 100f } };
            var built = RoomLayout.Build(data, layout, _ => null, backdrop);
            Assert.That(built.roomWidth, Is.EqualTo(data.roomWidth + 600));
            Assert.That(built.roomHeight, Is.EqualTo(data.roomHeight), "a smaller safe area never shrinks the room");
            Assert.That(LevelCheck.Problems(built), Is.Empty);
            layout.items[0].x = data.roomWidth;
            Assert.That(() => RoomLayout.Build(data, layout, _ => null, backdrop), Throws.InvalidOperationException.With.Message.Contains("outside the room"));
        }

        [Test]
        public void An_item_behind_the_tray_is_kept_when_the_safe_area_rises_that_far()
        {
            var data = LevelFileTests.Load(1);
            var layout = LayoutOf(data);
            layout.items[0].y = data.roomHeight / 2 + 150;
            var backdrop = new RoomBackdropFile { level = 1, safe = new[] { 0f, 0f, data.roomWidth, data.roomHeight } };
            Assert.That(() => RoomLayout.Build(data, layout, _ => null, backdrop), Throws.InvalidOperationException.With.Message.Contains("outside the room"));
            backdrop.safeOver = 200f;
            Assert.That(LevelCheck.Problems(RoomLayout.Build(data, layout, _ => null, backdrop)), Is.Empty);
        }

        private static LayoutFile WithTypes(LevelData data) => new LayoutFile
        {
            schema = LayoutFile.SchemaWithTypes, level = data.level,
            types = data.types.Select((t, k) => new LayoutType { group = ItemArt.Group(data, k), name = t.name, shape = t.shape, hue = t.hue, id = t.id }).ToArray(),
            items = LayoutOf(data).items
        };

        [Test]
        public void A_level_lost_only_by_its_box_order_gets_one_it_can_be_won_with()
        {
            // 9 kinds in 9 stacks of 4: the kind a box asks for lies in the bottom of every stack when its turn is first
            const int kinds = 9, layers = 4;
            var data = new LevelData
            {
                level = 1, roomWidth = 2000, roomHeight = 1000,
                types = Enumerable.Range(0, kinds).Select(t => new TypeData { name = "t" + t, shape = "carton" }).ToArray(),
                items = Enumerable.Range(0, kinds * layers).Select(i => new ItemData { type = i / layers, x = -800 + 400 * (i % layers), y = 0, scale = 1 }).ToArray(),
                boxes = Enumerable.Range(0, kinds).Select(t => new BoxData { type = t, count = layers }).ToArray()
            };
            RoomLayout.Cover(data, i => ShapeLibrary.Get("carton"));
            var before = data.boxes;
            Assert.That(RoomLayout.Solve(data), Is.False);
            Assert.That(RoomLayout.SolveWithOtherQueue(data), Is.True);
            Assert.That(data.boxes, Is.EquivalentTo(before), "the same boxes, in another order");
            Assert.That(AutoPlayer.Replay(data, data.solution).Won, Is.True);
        }

        [Test]
        public void Types_sent_back_unchanged_keep_the_box_queue([NUnit.Framework.Range(1, 40, 13)] int level)
        {
            var data = LevelFileTests.Load(level);
            var built = RoomLayout.Build(data, WithTypes(data), PictureOf);
            Assert.That(built.boxes.Select(b => (b.type, b.count)), Is.EqualTo(data.boxes.Select(b => (b.type, b.count))));
        }

        [Test]
        public void The_boards_box_order_is_the_levels_box_queue()
        {
            var data = LevelFileTests.Load(1);
            var layout = WithTypes(data);
            var groups = data.boxes.Select(b => ItemArt.Group(data, b.type)).ToArray();
            // the last group first, the first left out, one the level does not have
            layout.boxOrder = groups.Skip(1).Reverse().Append("g_not_here").ToArray();
            var built = RoomLayout.Build(data, layout, _ => null);
            Assert.That(built.boxes.Select(b => ItemArt.Group(built, b.type)), Is.EqualTo(groups.Skip(1).Reverse().Append(groups[0])));
            Assert.That(LevelCheck.Problems(built), Is.Empty);

            layout.boxOrder = new[] { groups[0], groups[0] };
            Assert.That(() => RoomLayout.Build(data, layout, _ => null), Throws.InvalidOperationException.With.Message.Contains("twice"));
        }

        [Test]
        public void A_board_box_order_that_cannot_be_won_is_refused_not_changed()
        {
            const int kinds = 9, layers = 4;
            var data = new LevelData
            {
                level = 1, roomWidth = 2000, roomHeight = 1000,
                types = Enumerable.Range(0, kinds).Select(t => new TypeData { name = "t" + t, shape = "carton" }).ToArray(),
                items = Enumerable.Range(0, kinds * layers).Select(i => new ItemData { type = i / layers, x = -800 + 400 * (i % layers), y = 0, scale = 1 }).ToArray(),
                boxes = Enumerable.Range(0, kinds).Select(t => new BoxData { type = t, count = layers }).ToArray()
            };
            var layout = WithTypes(data);
            Assert.That(() => RoomLayout.Build(data, layout, _ => null), Throws.Nothing, "without an order the game finds one");
            layout.boxOrder = Enumerable.Range(0, kinds).Select(t => "t" + t).ToArray();
            Assert.That(() => RoomLayout.Build(data, layout, _ => null), Throws.InvalidOperationException.With.Message.Contains("board's box order"));
            layout.boxOrder = layout.boxOrder.Reverse().ToArray();
            Assert.That(RoomLayout.Build(data, layout, _ => null).boxes.Select(b => b.type), Is.EqualTo(Enumerable.Range(0, kinds).Reverse()));
        }

        [Test]
        public void A_library_group_added_to_a_level_gets_one_box_at_the_end()
        {
            var data = LevelFileTests.Load(1);
            var layout = WithTypes(data);
            layout.types = layout.types.Append(new LayoutType { group = "g_duck", name = "Duck", shape = "carton", hue = 50 }).ToArray();
            var t = layout.types.Length - 1;
            layout.items = layout.items.Concat(new[]
            {
                new LayoutItem { type = t, art = "g_duck-1", x = -500, y = 600 }, new LayoutItem { type = t, art = "g_duck-2", x = 500, y = 600 },
                new LayoutItem { type = t, art = "g_duck-1", x = 0, y = 650 },
            }).ToArray();
            var built = RoomLayout.Build(data, layout, _ => null);
            Assert.That(built.boxes.Last().type, Is.EqualTo(t));
            Assert.That(built.boxes.Last().count, Is.EqualTo(3));
            Assert.That(built.types[t].group, Is.EqualTo("g_duck"));
            Assert.That(ItemArt.Key(built, built.items.Last()), Is.EqualTo("g_duck-1"));
            Assert.That(LevelCheck.Problems(built), Is.Empty);
        }

        [Test]
        public void A_type_whose_items_were_taken_away_loses_its_box_and_a_changed_type_gets_one_box()
        {
            var data = LevelFileTests.Load(1);
            var layout = WithTypes(data);
            var gone = layout.items[0].type;
            var keep = Enumerable.Range(0, layout.types.Length).Where(t => t != gone).ToArray();
            var newIndex = keep.Select((t, k) => (t, k)).ToDictionary(p => p.t, p => p.k);
            layout.types = keep.Select(t => layout.types[t]).ToArray();
            var items = layout.items.Where(i => i.type != gone).Select(i => { i.type = newIndex[i.type]; return i; }).ToList();
            items.RemoveAt(items.Count - 1);
            layout.items = items.ToArray();
            var built = RoomLayout.Build(data, layout, _ => null);
            Assert.That(built.types.Length, Is.EqualTo(data.types.Length - 1));
            Assert.That(LevelCheck.Problems(built), Is.Empty);
        }

        [Test]
        public void A_layout_type_with_no_item_is_refused()
        {
            var data = LevelFileTests.Load(1);
            var layout = WithTypes(data);
            layout.types = layout.types.Append(new LayoutType { group = "g_empty", name = "Empty", shape = "carton" }).ToArray();
            Assert.That(() => RoomLayout.Build(data, layout, _ => null), Throws.InvalidOperationException.With.Message.Contains("has no item"));
        }

        [Test]
        public void A_picture_outline_replaces_the_silhouette()
        {
            var data = LevelFileTests.Load(1);
            // a 2 by 2 picture is too small to cover anything
            var tiny = ItemArt.ParseMask("2 2\n0:2\n0:2");
            var built = RoomLayout.Build(data, null, _ => tiny);
            Assert.That(built.covers, Is.Empty);
        }

        [Test]
        public void A_mask_reads_its_runs_from_the_top_row_with_the_centre_at_the_middle()
        {
            var shape = ItemArt.ParseMask("4 2\n0:1 3:1\n1:2\n");
            Assert.That(shape.Width, Is.EqualTo(4f));
            Assert.That(shape.Outline(-1.5f, 0.5f), Is.LessThan(0f));    // top row, first pixel
            Assert.That(shape.Outline(-0.5f, 0.5f), Is.GreaterThan(0f));
            Assert.That(shape.Outline(0.5f, -0.5f), Is.LessThan(0f));    // bottom row, third pixel
            Assert.That(shape.Outline(5f, 0f), Is.GreaterThan(0f));
        }

        [Test]
        public void Art_keys_and_file_names()
        {
            var data = new LevelData { types = new[] { new TypeData { name = "table clock" } } };
            Assert.That(ItemArt.Key(data, new ItemData { variant = 1 }), Is.EqualTo("table_clock-2"));
            Assert.That(ItemArt.Key(data, new ItemData { variant = 1, art = "12-2" }), Is.EqualTo("12-2"));
            Assert.That(ItemArt.FileName("12-2"), Is.EqualTo("item_12_2"));
            Assert.That(ItemArt.FileName("table_clock-1"), Is.EqualTo("item_table_clock_1"));
        }
    }
}
