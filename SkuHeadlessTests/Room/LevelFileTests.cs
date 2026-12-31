using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Application;
using Game.Domain;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Room
{
    /// <summary>Every shipped level is consistent and can be won without help (GDD §6).</summary>
    public sealed class LevelFileTests
    {
        private static string Folder => RepoLayout.Path("Assets", "TidyRoom", "Resources", "Levels");

        internal static LevelData Load(int level) =>
            JsonConvert.DeserializeObject<LevelData>(File.ReadAllText(Path.Combine(Folder, $"level{level:00}.json")))!;

        [Test]
        public void The_files_are_numbered_without_a_gap_and_match_the_level_count()
        {
            var files = Directory.GetFiles(Folder, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal);
            Assert.That(files, Is.EqualTo(Enumerable.Range(1, new EconomyTuning().LevelCount).Select(n => $"level{n:00}")));
        }

        [Test]
        public void A_level_is_valid([NUnit.Framework.Range(1, 40)] int level)
        {
            var data = Load(level);
            Assert.That(data.level, Is.EqualTo(level));
            Assert.That(LevelCheck.Problems(data), Is.Empty);
            Assert.That(data.types.All(t => ShapeLibrary.Has(t.shape)), Is.True);
        }

        [Test]
        public void A_level_is_won_without_seeing_the_next_boxes([NUnit.Framework.Range(1, 40)] int level)
        {
            var report = AutoPlayer.Play(Load(level));
            Assert.That(report.Won, Is.True);
            Assert.That(report.TrayPeak, Is.LessThan(LevelState.BaseTraySlots));
        }

        [Test]
        public void Level_1_has_a_box_the_guide_can_fill_with_its_own_items_only()
        {
            var state = new LevelState(Load(1));
            var slot = AutoPlayer.FindGuideBox(state);
            Assert.That(slot, Is.GreaterThanOrEqualTo(0));

            int box = state.OpenBox(slot), taps = 0;
            var facts = new List<Fact>();
            while (state.OpenBox(slot) == box)
            {
                Assert.That(state.Apply(AutoPlayer.FindMatchFor(state, slot), facts), Is.True);
                taps++;
            }

            Assert.That(taps, Is.EqualTo(state.Data.boxes[box].count));
            Assert.That(taps, Is.LessThanOrEqualTo(4), "the guide is short: it takes the smallest box");
            Assert.That(state.BoxesCleared, Is.EqualTo(1));
            Assert.That(state.Tray, Is.Empty);
        }

        [Test]
        public void A_level_with_a_config_keeps_its_items_in_order_and_its_boxes()
        {
            var files = Directory.GetFiles(RepoLayout.Path("Assets", "TidyRoom", "Editor", "Levels", "Configs"), "level_*.json");
            Assert.That(files, Is.Not.Empty);
            foreach (var file in files)
            {
                var config = JObject.Parse(File.ReadAllText(file));
                var data = Load((int)config["LevelNumber"]!);
                Assert.That(data.timeLimit, Is.EqualTo((int)config["TimeLimit"]!), file);
                // the art board may give a level its own set of items (a layout with types): its boxes follow those, not the config
                var layout = RepoLayout.Path("Assets", "TidyRoom", "Editor", "Levels", "Layouts", $"level{data.level:00}.json");
                if (File.Exists(layout) && JObject.Parse(File.ReadAllText(layout))["types"] is JArray { Count: > 0 }) continue;
                Assert.That(data.items.Select(i => i.art), Is.EqualTo(config["Items"]!.Select(i => (string)i["Id"]!)), file);
                Assert.That(data.boxes.Select(b => (data.types[b.type].id, b.count)),
                    Is.EqualTo(config["Orders"]!.Select(o => ((int)o["Type"]!, (int)o["Count"]!))), file);
                Assert.That(data.timeLimit, Is.EqualTo((int)config["TimeLimit"]!), file);
            }
        }

        [Test]
        public void The_item_catalog_has_one_entry_per_id_and_name_and_known_shapes()
        {
            var items = JObject.Parse(File.ReadAllText(RepoLayout.Path("Assets", "TidyRoom", "Editor", "Levels", "item-catalog.json")))["items"]!;
            Assert.That(items.Select(i => (int)i["id"]!), Is.Unique);
            Assert.That(items.Select(i => (string)i["name"]!), Is.Unique);
            Assert.That(items.Select(i => (string)i["shape"]!).Where(s => !ShapeLibrary.Has(s)), Is.Empty);
        }

        [Test]
        public void Every_fifth_level_is_hard_from_10()
        {
            var labels = Enumerable.Range(1, 40).Select(Load).Where(l => l.Difficulty != LevelDifficulty.Normal).Select(l => (l.level, l.Difficulty));
            Assert.That(labels, Is.EqualTo(new[]
            {
                (10, LevelDifficulty.Hard), (15, LevelDifficulty.Hard), (20, LevelDifficulty.Hard), (25, LevelDifficulty.Hard),
                (30, LevelDifficulty.Hard), (35, LevelDifficulty.Hard), (40, LevelDifficulty.Hard),
            }));
        }
    }
}
