// The events panel's words (P11 ADR-0344).
using System.Linq;
using NUnit.Framework;
using P11.Protocol;
using Pb = global::P11.Live.V1;

namespace P11.Tests
{
    public class EventWordsTests
    {
        static string Name(string id) => id switch { "p1" => "Ada Stone", "p2" => "Ben Cole", _ => "#" + id };

        [Test]
        public void TheFoulsOffsidesHandballsRestartsAndSavesAreReadAndWorded()
        {
            var wire = new Pb.WorldFrame { Tick = 9 };
            wire.Events.Add(new Pb.MatchEvent { Tick = 1, Foul = new Pb.Foul { OffenderPlayerId = "p1", VictimPlayerId = "p2", Restart = Pb.RestartKind.Penalty } });
            wire.Events.Add(new Pb.MatchEvent { Tick = 2, Offside = new Pb.Offside { PlayerId = "p2" } });
            wire.Events.Add(new Pb.MatchEvent { Tick = 3, Infringement = new Pb.Infringement { PlayerId = "p1", Kind = Pb.StopCause.KeeperHandling } });
            wire.Events.Add(new Pb.MatchEvent { Tick = 4, Restart = new Pb.RestartGiven { Kind = Pb.RestartKind.Corner } });
            wire.Events.Add(new Pb.MatchEvent { Tick = 5, Save = new Pb.Save { KeeperPlayerId = "p1", ShooterPlayerId = "p2", Caught = true } });
            wire.Events.Add(new Pb.MatchEvent { Tick = 6, Tackle = new Pb.Tackle { TacklerPlayerId = "p2", TargetPlayerId = "p1", Outcome = Pb.TackleOutcome.Won } });
            wire.Events.Add(new Pb.MatchEvent { Tick = 7, Side = Pb.Side.Away, Abandoned = new Pb.Abandoned() });
            var words = Frames.From(wire).Events.Select(e => EventWords.Of(e, Name)).ToArray();
            Assert.AreEqual(new[]
            {
                "foul: Ada Stone on Ben Cole, penalty",
                "offside: Ben Cole",
                "handball, keeper: Ada Stone",
                "corner",
                "save: Ada Stone catches Ben Cole's shot",
                "tackle: Ben Cole on Ada Stone, won the ball",
                "match stopped: away has fewer than seven Players",
            }, words);
        }

        [Test]
        public void AGoalCardOrSaveIsAKeyMomentItsReplayThreeSecondsBefore()
        {
            // P11 ADR-0365: in a replay's list, a link to 3 seconds before it
            Assert.IsTrue(EventWords.KeyMoment(new MatchEvent { Kind = EventKind.Goal }));
            Assert.IsTrue(EventWords.KeyMoment(new MatchEvent { Kind = EventKind.Save }));
            Assert.IsFalse(EventWords.KeyMoment(new MatchEvent { Kind = EventKind.Offside }));
            Assert.AreEqual((1170u, 0u), (EventWords.MomentStart(new MatchEvent { Tick = 1200 }), EventWords.MomentStart(new MatchEvent { Tick = 10 })));
        }
    }
}
