// The Commands' lists follow the pitch (P11 todo 1.5.61): who of the squad is on it, by the newest frame.
using NUnit.Framework;
using P11.Protocol;

namespace P11.Tests
{
    public class LineupTests
    {
        [Test]
        public void TheSquadsSideOnThePitchIsReadAndItsKeyChangesOnlyWithIt()
        {
            var squad = new[] { "a", "b", "c" };
            Assert.IsEmpty(Lineup.OnPitch(null, squad), "before the frames: none");
            var frame = new[]
            {
                new PlayerFrame { PlayerId = "b", Side = Side.Away },
                new PlayerFrame { PlayerId = "a", Side = Side.Away },
                new PlayerFrame { PlayerId = "x", Side = Side.Home },
            };
            var on = Lineup.OnPitch(frame, squad);
            CollectionAssert.AreEquivalent(new[] { "a", "b" }, on);
            Assert.AreEqual(Lineup.Key(new[] { "b", "a" }), Lineup.Key(on), "the same Players: the same key");
            Assert.AreNotEqual(Lineup.Key(new[] { "a", "c" }), Lineup.Key(on), "a substitution: a new key");
        }

        [Test]
        public void ASubstituteNeedsAFrameAndRegistrationAndCannotReenter()
        {
            var entered = new[] { "starter", "bench", "replaced" };
            var pitch = new System.Collections.Generic.HashSet<string>();
            var gone = new System.Collections.Generic.HashSet<string> { "replaced" };
            Assert.IsFalse(Lineup.Eligible(entered, pitch, gone, "bench"));
            pitch.Add("starter");
            Assert.IsFalse(Lineup.Eligible(null, pitch, gone, "bench"));
            Assert.IsFalse(Lineup.Eligible(entered, pitch, gone, "starter"));
            Assert.IsFalse(Lineup.Eligible(entered, pitch, gone, "replaced"));
            Assert.IsFalse(Lineup.Eligible(entered, pitch, gone, "late signing"));
            Assert.IsTrue(Lineup.Eligible(entered, pitch, gone, "bench"));
        }

        [Test]
        public void OnlyThePlayersEnteredCanComeOn()
        {
            var entered = new[] { "a", "b" };
            Assert.IsTrue(Lineup.CanComeOn(entered, "b"));
            Assert.IsFalse(Lineup.CanComeOn(entered, "c"), "signed or left out: the engine does not know it");
            Assert.IsFalse(Lineup.CanComeOn(null, "c"), "wait for the match roster");
            StringAssert.StartsWith("Not in this Match: De Vries, De Graaf.", Lineup.NotEntered(new[] { "De Vries", "De Graaf" }));
        }
    }
}
