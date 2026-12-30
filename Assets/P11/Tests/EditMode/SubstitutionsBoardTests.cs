// The substitutions board's lines (P11 todo 1.5.81, ADR-0398), as the web's substitutions_board_test.
using System.Collections.Generic;
using NUnit.Framework;
using P11.Protocol;

namespace P11.Tests
{
    public class SubstitutionsBoardTests
    {
        [Test]
        public void EachWaitingSubstitutionWithItsNumbersAndNames()
        {
            var names = new Dictionary<string, string> { ["a"] = "Ada Stone", ["b"] = "Ben Cole" };
            var f = new MatchFrame();
            f.Waiting.Add(new WaitingSub { Side = Side.Home, OffId = "a", OffShirt = 7, OnId = "b", OnShirt = 14 });
            f.Waiting.Add(new WaitingSub { Side = Side.Away, OffId = "bot-9", OffShirt = 9 });
            var lines = SubstitutionsBoard.Lines(f, names);
            Assert.AreEqual((Side.Home, "#7 Ada Stone off, #14 Ben Cole on"), lines[0]);
            Assert.AreEqual((Side.Away, "#9 off, no substitute left"), lines[1]);
            var cards = SubstitutionsBoard.Cards(f, names);
            Assert.AreEqual((Side.Home, "7", "Ada Stone off", "#14 Ben Cole on"), cards[0]);
            Assert.AreEqual((Side.Away, "9", "off", "no substitute left"), cards[1]);
            Assert.AreEqual(0, SubstitutionsBoard.Lines(new MatchFrame(), names).Count, "none waiting: no board");
        }
    }
}
