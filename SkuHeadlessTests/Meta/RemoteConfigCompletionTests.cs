using System;
using Game.Application;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Meta
{
    public class RemoteConfigCompletionTests
    {
        [TestCase(40,40)][TestCase(41,21)][TestCase(42,22)][TestCase(60,40)][TestCase(61,21)]
        public void Display_progress_maps_to_loop_content(int shown,int content)
            => Assert.That(new EconomyTuning().ContentLevel(shown,40),Is.EqualTo(content));

        [TestCase(40,40)][TestCase(41,21)][TestCase(42,22)][TestCase(60,40)][TestCase(61,21)]
        public void Home_catalog_lookup_uses_shipped_content_without_resetting_display_progress(int shown,int content)
        {
            var store = new TestStore();
            store.Progress.CurrentLevel = shown;
            var service = new LevelProgressService(store, new TestWallet(), new EconomyTuning(), new TestFacts());
            Assert.That(service.HomeContentLevel(40), Is.EqualTo(content));
            Assert.That(service.HomeLevel(40), Is.EqualTo(shown));
            Assert.That(store.Progress.CurrentLevel, Is.EqualTo(shown));
        }

        [Test] public void Newly_shipped_files_override_the_old_loop()
            => Assert.That(new EconomyTuning().ContentLevel(45,50),Is.EqualTo(45));

        [Test] public void Remote_loop_range_is_used_and_invalid_ranges_do_not_loop()
        {
            var t=new EconomyTuning {LevelLoopLastLevel=10,LevelLoopStartLevel=6};
            Assert.That(t.ContentLevel(11,10),Is.EqualTo(6));
            Assert.That(t.ContentLevel(16,10),Is.EqualTo(6));
            t.LevelLoopStartLevel=11;
            Assert.That(t.CanLoopLevels(10),Is.False);
            Assert.That(t.ContentLevel(11,10),Is.EqualTo(10));
        }

        [Test] public void Wins_and_skips_keep_display_progress_after_the_catalog()
        {
            var store=new TestStore();
            var service=new LevelProgressService(store,new TestWallet(),new EconomyTuning(),new TestFacts());
            Assert.That(service.CompleteLevel(40,40).NextLevel,Is.EqualTo(41));
            Assert.That(service.CompleteLevel(41,40).NextLevel,Is.EqualTo(42));
            Assert.That(service.HomeLevel(40),Is.EqualTo(42));
            Assert.That(service.SkipLevel(42,40,DateTimeOffset.UnixEpoch).NextLevel,Is.EqualTo(43));
            Assert.That(store.Progress.HighestCleared,Is.EqualTo(42));
        }

    }
}
