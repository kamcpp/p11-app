// The Bot's mean Condition: the Team's own by default, typed from 10% to 100% (P11 todo 1.5.62).
using NUnit.Framework;
using P11.Protocol;

namespace P11.Tests
{
    public class BotConditionTests
    {
        [TestCase("7%5")]
        [TestCase("1%0")]
        [TestCase("75%%")]
        [TestCase("%75")]
        [TestCase("+75")]
        [TestCase("75 % %")]
        public void RejectsMalformedPercentages(string input) => Assert.IsNull(BotCondition.Of(input));

        [Test]
        public void TheTeamsMeanIsTheDefaultAndATypedOneIsFrom10To100Percent()
        {
            Assert.AreEqual(70, BotCondition.MeanPercent(new[] { "800000000", "600000000", "700000000" }));
            Assert.AreEqual(100, BotCondition.MeanPercent(new string[0]), "no Players: fresh");
            Assert.AreEqual("700000000", BotCondition.Of("70"));
            Assert.AreEqual("100000000", BotCondition.Of(" 10% "));
            Assert.AreEqual("1000000000", BotCondition.Of("100"));
            Assert.IsNull(BotCondition.Of("9"));
            Assert.IsNull(BotCondition.Of("101"));
            Assert.IsNull(BotCondition.Of("seventy"));
        }
    }
}
