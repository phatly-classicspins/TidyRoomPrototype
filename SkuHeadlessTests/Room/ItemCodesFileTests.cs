using Game.Domain;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Room
{
    /// <summary>The art board's "Code" of each picture.</summary>
    public sealed class ItemCodesFileTests
    {
        [Test]
        public void Pictures_without_a_code_are_left_out()
        {
            var file = new ItemCodesFile
            {
                items = new[]
                {
                    new ItemCode { key = "g_nh06-1", code = " NH06_A " }, new ItemCode { key = "g_nh06-2", code = "" },
                    new ItemCode { key = null, code = "X" }, null,
                },
            };
            Assert.That(file.ByKey(), Is.EquivalentTo(new[] { new System.Collections.Generic.KeyValuePair<string, string>("g_nh06-1", "NH06_A") }));
            Assert.That(new ItemCodesFile().ByKey(), Is.Empty);
        }
    }
}
