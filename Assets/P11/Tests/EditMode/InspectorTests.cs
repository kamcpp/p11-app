// A Player's inspector's sight and words (P11 ADR-0343), the web viewer's.
using System.Linq;
using NUnit.Framework;
using P11.Protocol;
using Pb = global::P11.Live.V1;

namespace P11.Tests
{
    public class InspectorTests
    {
        static PlayerFrame At(string id, float x, float y, Side side = Side.Home) =>
            new PlayerFrame { PlayerId = id, X = x, Y = y, Side = side };

        [Test]
        public void APlayerSeesItsConeOutTo40MetersAnd2MetersAllRound()
        {
            var me = At("me", 50, 34);
            Assert.IsTrue(Inspector.Sees(me, 80, 34), "ahead");
            Assert.IsTrue(Inspector.Sees(me, 60, 50), "within the cone");
            Assert.IsFalse(Inspector.Sees(me, 50, 60), "square to it");
            Assert.IsFalse(Inspector.Sees(me, 95, 34), "beyond 40 m");
            Assert.IsTrue(Inspector.Sees(me, 48.5f, 34), "behind within 2 m");
            var f = new MatchFrame { Players = { me, At("a", 60, 36), At("b", 40, 34, Side.Away) } };
            Assert.AreEqual(new[] { "a" }, Inspector.SeenBy(f, me).Select(p => p.PlayerId).ToArray());
        }

        [Test]
        public void TheFramesInspectorDataIsReadAndWorded()
        {
            var wire = new Pb.WorldFrame();
            var p = new Pb.PlayerState { PlayerId = "me", Doing = Pb.PlayerDoing.Chase, TopSpeed = 7.2f, CarrySpeed = 4f, ReactionMs = 250 };
            p.TouchesSeen.Add(new Pb.TouchSeen { PlayerId = "a", Tick = 1250 });
            wire.Players.Add(p);
            var m = Frames.From(wire).Players[0];
            Assert.AreEqual(("chase", 7.2f, 4f, 250), (m.Doing, m.TopSpeed, m.CarrySpeed, m.ReactionMs));
            Assert.AreEqual(("a", 1250u), m.TouchesSeen[0]);
            Assert.AreEqual("going for the ball", Inspector.Doing(m.Doing));
        }

        [Test]
        public void AClickElsewhereClosesTheInspectorAClickOnItsPlayerKeepsIt()
        {
            // P11 todo 1.5.59
            Assert.AreEqual("a", Inspector.Next(null, "a"), "none open: the Player clicked");
            Assert.IsNull(Inspector.Next(null, null), "none open, a miss: none");
            Assert.AreEqual("a", Inspector.Next("a", "a"), "its own Player: kept");
            Assert.IsNull(Inspector.Next("a", "b"), "another Player: closed");
            Assert.IsNull(Inspector.Next("a", null), "the grass: closed");
        }
    }
}
