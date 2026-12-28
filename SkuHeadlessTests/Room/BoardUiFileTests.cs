using Game.Domain;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Room
{
    /// <summary>The art board's "Cỡ giỏ".</summary>
    public sealed class BoardUiFileTests
    {
        [TestCase(0f, 1f)]
        [TestCase(0.8f, 0.8f)]
        [TestCase(0.1f, 0.5f)]
        [TestCase(3f, 1f)]
        [TestCase(-1f, 1f)]
        [TestCase(float.NaN, 1f)]
        public void StaysBetweenHalfAndFull(float stored, float used) =>
            Assert.That(new BoardUiFile { basketScale = stored }.BasketScale, Is.EqualTo(used));

        [TestCase(1f, 40f, 1f)]
        [TestCase(1f, -40f, 0f)]
        [TestCase(0.5f, 20f, 20f)]
        [TestCase(0.5f, 90f, 38f)]
        [TestCase(0.5f, -90f, -37f)]
        [TestCase(0.5f, float.NaN, 0f)]
        public void TheRowStaysBetweenTheTopBarAndTheTray(float scale, float stored, float used) =>
            Assert.That(new BoardUiFile { basketScale = scale, basketLift = stored }.BasketLift, Is.EqualTo(used).Within(0.001f));

        [TestCase(1f, 1f, 40f, 1f)]
        [TestCase(0.7f, 1f, 90f, 45.4f)]
        [TestCase(0.7f, 0.8f, 20f, 20f)]
        [TestCase(1f, 1f, -900f, -200f)]
        public void TheTrayLeavesRoomForTheBaskets(float basket, float tray, float stored, float used)
        {
            var ui = new BoardUiFile { basketScale = basket, trayScale = tray, trayLift = stored };
            Assert.That(ui.TrayLift, Is.EqualTo(used).Within(0.001f));
            Assert.That(151f - ui.BasketLift + 74f * ui.BasketScale, Is.LessThanOrEqualTo(278f - ui.TrayLift - 55f * ui.TrayScale + 2.001f));
        }

        [TestCase(0f, 0f, 1f, 0f)]
        [TestCase(3f, -90f, 1.15f, -18.4f)]
        [TestCase(0.5f, 900f, 0.5f, 200f)]
        public void TheBoostersStayOnTheScreen(float scale, float lift, float usedScale, float usedLift)
        {
            var ui = new BoardUiFile { boosterScale = scale, boosterLift = lift };
            Assert.That(ui.BoosterScale, Is.EqualTo(usedScale));
            Assert.That(ui.BoosterLift, Is.EqualTo(usedLift).Within(0.001f));
        }
    }
}
