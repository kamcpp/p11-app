// P11's frames as the Stadium Viewer draws them (step 1.6.4).
using System.Linq;
using NUnit.Framework;
using P11.Protocol;
using P11.Viewer;

namespace P11.Tests
{
    public class SnapshotTests
    {
        static MatchFrame Frame(uint tick, float ballX, float ballVx, Phase phase = Phase.FirstHalf) => new MatchFrame
        {
            MatchId = "m1",
            Tick = tick,
            ClockMs = tick * 100,
            Phase = phase,
            HomeGoals = 2,
            AwayGoals = 1,
            Ball = new BallFrame { X = ballX, Y = 34, Z = 0.11f, Vx = ballVx },
            Players =
            {
                new PlayerFrame { PlayerId = "p9", Side = Side.Home, ShirtNumber = 9, X = ballX - 0.5f, Y = 34, Heading = 0.3f, Stamina = 0.8f, HasBall = true },
                new PlayerFrame { PlayerId = "k1", Side = Side.Away, ShirtNumber = 1, X = 100, Y = 34, Goalkeeper = true },
            },
        };

        [TestCase("900000000", "", 0f, .9f, -1f)]
        [TestCase("", "", 0f, -1f, -1f)]
        [TestCase("0", "0", 0f, 0f, 0f)]
        [TestCase("0", "", .4f, 0f, .4f)]
        [TestCase("", "600000000", 0f, -1f, .6f)]
        public void ReplayBarsDistinguishMissingReadingsFromExplicitZero(string stamina, string condition,
            float legacy, float expectedStamina, float expectedCondition)
        {
            var frame = Frames.From(new global::P11.Live.V1.WorldFrame
            {
                Players = { new global::P11.Live.V1.PlayerState { PlayerId = "p9", StaminaBillionths = stamina,
                    ConditionBillionths = condition, Condition = legacy } }
            });
            var body = new P11Snapshots().From(frame).Players[0];
            Assert.AreEqual((expectedStamina, expectedCondition), (body.Stamina, body.Condition));
        }

        static MatchFrame GoalKick(uint tick, float x)
        {
            var frame = Frame(tick, 99.5f, 0);
            frame.Restart = new RestartFrame { Kind = "goal_kick", Side = Side.Away, StoppedTick = 10 };
            var runner = frame.Players[0];
            runner.X = x;
            runner.HasBall = false;
            runner.TopSpeed = 6.5f;
            return frame;
        }

        [TestCase("direct_free_kick")]
        [TestCase("indirect_free_kick")]
        [TestCase(null)]
        public void DefendersRetreatWhenPlacedOnTheWhistleEvenIfPlayResumesImmediately(string kind)
        {
            var snapshots = new P11Snapshots();
            var live = GoalKick(10, 40);
            live.Restart = null;
            float last = snapshots.From(live).Players[0].X;
            for (uint tick = 11; tick <= 33; tick++)
            {
                var frame = GoalKick(tick, 31.5f);
                frame.Restart = kind == null ? null :
                    new RestartFrame { Kind = kind, Cause = "foul", Side = Side.Away, StoppedTick = 11 };
                if (kind == null && tick == 11)
                    frame.Events.Add(new MatchEvent { Tick = tick, Side = Side.Home, Kind = EventKind.Foul });
                var runner = snapshots.From(frame).Players[0];
                if (tick == 11) Assert.AreEqual(last, runner.X);
                Assert.That(last - runner.X, Is.InRange(0f, .651f));
                Assert.AreEqual((runner.X - last) * 10, runner.Vx, .001f);
                Assert.AreEqual(31.5f, frame.Players[0].X);
                last = runner.X;
            }
            Assert.AreEqual(31.5f - P11Snapshots.HalfLength, last);
        }

        [TestCase("direct_free_kick")]
        [TestCase("indirect_free_kick")]
        public void RetreatContinuesWhenTheFreeKickLastsJustOneFrame(string kind)
        {
            var snapshots = new P11Snapshots();
            var live = GoalKick(10, 40);
            live.Restart = null;
            float last = snapshots.From(live).Players[0].X;
            for (uint tick = 11; tick <= 33; tick++)
            {
                var frame = GoalKick(tick, 31.5f);
                frame.Restart = tick == 11
                    ? new RestartFrame { Kind = kind, Cause = "foul", Side = Side.Away, StoppedTick = tick }
                    : null;
                var runner = snapshots.From(frame).Players[0];
                Assert.That(last - runner.X, Is.InRange(0f, .651f), $"tick {tick}");
                Assert.AreEqual((runner.X - last) * 10, runner.Vx, .001f);
                last = runner.X;
            }
            Assert.AreEqual(31.5f - P11Snapshots.HalfLength, last);
        }

        [TestCase("throw_in", "throw_in")]
        [TestCase("throw", "hand_release")]
        [TestCase("parry", "parry")]
        public void HandEventsUseFirstVisiblePacketAfterClockPause(string action, string kind)
        {
            var snapshots = new P11Snapshots();
            for (int i = 0; i < 10; i++) snapshots.From(Frame(10, 4, 0, Phase.HalfTime));
            var before = snapshots.From(Frame(11, 4, 0, Phase.SecondHalf));
            var first = Frame(12, 5, 6, Phase.SecondHalf);
            first.Players[0].Action = action;
            first.Players[0].ActionTick = 13;
            var hit = snapshots.From(first);
            Vexus.Viewer.World.StadiumWorld.MarkReleases(before, hit);
            var midway = Vexus.Viewer.World.StadiumWorld.Between(before, hit, hit.SimMs - 50);
            Assert.IsNull(Vexus.Viewer.World.StadiumWorld.ContactOf(midway.Players[0], midway.SimMs).kind);
            var touch = Vexus.Viewer.World.StadiumWorld.ContactOf(hit.Players[0], hit.SimMs);
            Assert.AreEqual(kind, touch.kind);
            Assert.AreEqual(0, touch.age);
            var later = Frame(13, 6, 6, Phase.SecondHalf);
            later.Players[0].Action = action;
            later.Players[0].ActionTick = 13;
            var next = snapshots.From(later);
            Vexus.Viewer.World.StadiumWorld.MarkReleases(hit, next);
            Assert.AreEqual(.1f, Vexus.Viewer.World.StadiumWorld.ContactOf(next.Players[0], next.SimMs).age, .001f);
            Assert.AreEqual(5 - P11Snapshots.HalfLength, next.Players[0].HandMark.Value.x);
        }

        [Test]
        public void ASeekDoesNotReanimateAnOldThrow()
        {
            var snapshots = new P11Snapshots();
            var f = Frame(12, 4, 0);
            f.Players[0].Action = "throw_in";
            f.Players[0].ActionTick = 12;
            Assert.IsNotNull(snapshots.From(f).Players[0].ReleasedAtMs);
            snapshots.Reset();
            f.Tick = 50;
            var late = snapshots.From(f);
            Assert.IsNull(late.Players[0].ReleasedAtMs);
            Assert.IsNull(late.Players[0].HandMark);
        }

        [Test]
        public void AStaleFoulDoesNotEaseAnUnrelatedPlacement()
        {
            var snapshots = new P11Snapshots();
            var start = GoalKick(10, 40);
            var next = GoalKick(11, 31.5f);
            start.Restart = next.Restart = null;
            snapshots.From(start);
            next.Events.Add(new MatchEvent { Tick = 10, Side = Side.Home, Kind = EventKind.Foul });
            Assert.AreEqual(31.5f - P11Snapshots.HalfLength, snapshots.From(next).Players[0].X);
        }

        [Test]
        public void FirstHalfEndsBeforeThePlayersCrossThePitch()
        {
            var snapshots = new P11Snapshots();
            var last = snapshots.From(Frame(499, 3f, 0f));
            var paused = Frame(500, 101f, 0f, Phase.HalfTime);
            var position = last.Players[0].X;
            for (int i = 0; i < 360; i++)
            {
                var sample = snapshots.From(paused);
                var player = sample.Players[0];
                if (i == 0) Assert.AreEqual(position, player.X);
                Assert.That(player.X - position, Is.InRange(0f, .361f));
                Assert.AreEqual((player.X - position) * 10, player.Vx, .001f);
                position = player.X;
            }
            Assert.AreEqual(100.5f - P11Snapshots.HalfLength, position);
            Assert.AreEqual(100.5f, paused.Players[0].X);
        }

        [Test]
        public void ThePlayersChangeEndsInRealTimeThoughABreakFrameComesEveryHalfSecond()
        {
            var snapshots = new P11Snapshots();
            snapshots.From(Frame(499, 3f, 0f));
            var whistle = snapshots.Span(Frame(500, 101f, 0f, Phase.HalfTime)).Single();
            float at = whistle.Players[0].X;
            long time = whistle.SimMs;
            // 35 seconds of the break, one of its frames lost on the way
            for (uint n = 1; n <= 70; n++)
            {
                if (n == 9) continue;
                var frame = Frame(500, 101f, 0f, Phase.HalfTime);
                frame.PauseFrame = n;
                foreach (var s in snapshots.Span(frame))
                {
                    Assert.AreEqual(time + 100, s.SimMs, "no gap");
                    Assert.That(s.Players[0].X - at, Is.InRange(0f, .361f), "a jog");
                    (time, at) = (s.SimMs, s.Players[0].X);
                }
                Assert.AreEqual(whistle.SimMs + n * 500, time, "as long as it took");
            }
            Assert.AreEqual(100.5f - P11Snapshots.HalfLength, at, "across the pitch");
            Assert.AreEqual(1, snapshots.Span(Frame(501, 52f, 0f, Phase.SecondHalf)).Count());
        }

        [Test]
        public void ABreakJoinedPartwayBeginsWithOneSnapshot()
        {
            var frame = Frame(500, 101f, 0f, Phase.HalfTime);
            frame.PauseFrame = 200;
            Assert.AreEqual(1, new P11Snapshots().Span(frame).Count());
        }

        [Test]
        public void JoiningAtHalfTimeUsesTheCurrentFormation()
        {
            var frame = Frame(500, 101f, 0f, Phase.HalfTime);
            var snapshots = new P11Snapshots();
            Assert.AreEqual(100.5f - P11Snapshots.HalfLength, snapshots.From(frame).Players[0].X);
        }

        [TestCase("direct_free_kick")]
        [TestCase("indirect_free_kick")]
        public void ChallengePrecedesTheForcedRetreat(string kind)
        {
            var snapshots = new P11Snapshots();
            var whistle = GoalKick(11, 40);
            whistle.Restart = new RestartFrame { Kind = kind, Cause = "foul", Side = Side.Away, StoppedTick = 12 };
            whistle.Players[0].Action = "tackle";
            whistle.Players[0].ActionTick = 12;
            var challenge = snapshots.From(whistle);
            var position = challenge.Players[0].X;
            for (uint tick = 12; tick <= 31; tick++)
            {
                var frame = GoalKick(tick, 31.5f);
                frame.Restart = whistle.Restart;
                frame.Players[0].Action = "tackle";
                frame.Players[0].ActionTick = 12;
                var runner = snapshots.From(frame).Players[0];
                Assert.AreEqual(challenge.SimMs, runner.TackledAtMs);
                if (tick == 12) Assert.AreEqual(position, runner.X);
                Assert.That(position - runner.X, Is.InRange(0f, .651f));
                Assert.AreEqual((runner.X - position) * 10, runner.Vx, .001f);
                Assert.AreEqual(31.5f, frame.Players[0].X);
                position = runner.X;
            }
            Assert.AreEqual(31.5f - P11Snapshots.HalfLength, position);
        }

        [Test]
        public void GoalKickPlacementBecomesARunAndRejoinsTheMovingMark()
        {
            var snapshots = new P11Snapshots();
            var start = snapshots.From(GoalKick(10, 95));
            float last = start.Players[0].X;
            for (uint tick = 11; tick <= 26; tick++)
            {
                float mark = 89 - (tick - 11) * .1f;
                var frame = GoalKick(tick, mark);
                if (tick % 2 == 0) frame.Players.Reverse();
                var sample = snapshots.From(frame);
                var runner = sample.Players.Single(p => p.Id == "p9");
                Assert.AreEqual(mark, frame.Players.Single(p => p.PlayerId == "p9").X);
                Assert.AreEqual(start.BallX, sample.BallX);
                Assert.That(last - runner.X, Is.InRange(.09f, .651f));
                Assert.AreEqual((runner.X - last) * 10, runner.Vx, .001f);
                last = runner.X;
            }
            Assert.AreEqual(87.5f - P11Snapshots.HalfLength, last, .001f);
        }

        [TestCase("goal_kick", "goal_line")]
        [TestCase("kick_off", "goal")]
        [TestCase("indirect_free_kick", "offside")]
        public void DisplacedRunnerFinishesReturningAfterPlayResumes(string kind, string cause)
        {
            var snapshots = new P11Snapshots();
            var first = GoalKick(10, 95);
            if (kind != "goal_kick") first.Restart = null;
            float last = snapshots.From(first).Players[0].X;
            for (uint tick = 11; tick <= 35; tick++)
            {
                var frame = GoalKick(tick, 85);
                frame.Restart = tick == 11
                    ? new RestartFrame { Kind = kind, Side = Side.Away, Cause = cause,
                        StoppedTick = kind == "goal_kick" ? 10u : 11u }
                    : null;
                var runner = snapshots.From(frame).Players[0];
                Assert.That(last - runner.X, Is.InRange(0f, 1.161f), $"tick {tick}");
                Assert.AreEqual((runner.X - last) * 10, runner.Vx, .001f);
                Assert.AreEqual(85f, frame.Players[0].X);
                last = runner.X;
            }
            Assert.AreEqual(85f - P11Snapshots.HalfLength, last, .001f);
        }

        [TestCase("seek")]
        [TestCase("new restart")]
        [TestCase("gap")]
        [TestCase("possession")]
        public void GoalKickCorrectionDoesNotSurviveADiscontinuity(string change)
        {
            var snapshots = new P11Snapshots();
            snapshots.From(GoalKick(10, 95));
            snapshots.From(GoalKick(11, 89));
            var frame = GoalKick(12, 88.9f);
            switch (change)
            {
                case "seek": snapshots.Reset(); break;
                case "new restart": frame.Restart.StoppedTick = 12; break;
                case "gap": frame.Tick = 16; break;
                case "possession": frame.Players[0].HasBall = true; break;
            }
            Assert.AreEqual(88.9f - P11Snapshots.HalfLength, snapshots.From(frame).Players[0].X, .001f);
        }

        [TestCase("goal_kick", Side.Home)]
        [TestCase("corner_kick", Side.Away)]
        public void ARestartTakerOrOtherRestartKeepsItsPlacement(string kind, Side team)
        {
            var snapshots = new P11Snapshots();
            var first = GoalKick(10, 95);
            var next = GoalKick(11, 89);
            first.Restart.Kind = next.Restart.Kind = kind;
            first.Restart.Side = next.Restart.Side = team;
            snapshots.From(first);
            Assert.AreEqual(89 - P11Snapshots.HalfLength, snapshots.From(next).Players[0].X);
        }

        [TestCase("pass", .11f, -3f, 11u)]
        [TestCase("pass", 1.5f, 7f, 11u)]
        [TestCase("pass", .11f, 7f, 7u)]
        [TestCase("shot", .11f, 7f, 11u)]
        public void OnlyAnOutgoingLoftedPassGetsTheDeliveryCue(string action, float incomingHeight, float vz, uint at)
        {
            var snapshots = new P11Snapshots();
            var before = Frame(10, 52, 0);
            before.Ball.Z = incomingHeight;
            snapshots.From(before);
            var contact = Frame(11, 53, 12);
            contact.Players[0].Action = action;
            contact.Players[0].ActionTick = at;
            contact.Ball.Vz = vz;
            Assert.IsFalse(snapshots.From(contact).Players[0].KickLofted);
        }

        [Test]
        public void AnUnrelatedRestartCannotTurnAPassIntoACorner()
        {
            var snapshots = new P11Snapshots();
            var before = Frame(10, 52, 0);
            before.Restart = new RestartFrame { Kind = "corner_kick", Side = Side.Away };
            snapshots.From(before);
            var pass = Frame(11, 53, 10);
            pass.Players[0].Action = "pass";
            pass.Players[0].ActionTick = 11;
            Assert.IsFalse(snapshots.From(pass).Players[0].KickCorner);
        }

        [TestCase(0, 33, 17)]
        [TestCase(33, 67, 50)]
        [TestCase(67, 100, 83)]
        [TestCase(83, 100, 100)]
        [TestCase(100, 100, 100)]
        [TestCase(120, 80, 80)]
        [TestCase(120, 900, 900)]
        public void AnimationSamplesFollowTheMatchGridAndSkipDiscontinuities(int start, int end, int next)
        {
            Assert.AreEqual(next, P11Snapshots.IntermediateTime(start, end));
        }

        [TestCase("pass")]
        [TestCase("shot")]
        [TestCase("dribble")]
        [TestCase("punt")]
        public void AnEarlyActionUsesTheReachableBallAndKeepsItsFirstStamp(string action)
        {
            var snapshots = new P11Snapshots();
            var before = snapshots.From(Frame(10, 52, 0));
            var frame = Frame(11, 53, 10);
            frame.Players[0].Action = action;
            frame.Players[0].ActionTick = 12;
            var launch = snapshots.From(frame).Players[0];
            Assert.AreEqual(before.SimMs, launch.KickedAtMs);
            Assert.AreEqual((-.5f, 0f, .11f), launch.KickOrigin);
            var repeat = Frame(12, 54, 10);
            repeat.Players[0].Action = action;
            repeat.Players[0].ActionTick = 12;
            var held = snapshots.From(repeat).Players[0];
            Assert.AreEqual(launch.KickedAtMs, held.KickedAtMs);
            Assert.AreEqual(launch.KickOrigin, held.KickOrigin);
        }

        [Test]
        public void AFutureActionDoesNotClaimTheCurrentBall()
        {
            var snapshots = new P11Snapshots();
            snapshots.From(Frame(10, 52, 0));
            var frame = Frame(11, 53, 10);
            frame.Players[0].Action = "shot";
            frame.Players[0].ActionTick = 15;
            Assert.IsNull(snapshots.From(frame).Players[0].KickOrigin);
        }

        [Test]
        public void AHighControlAndPassAtOneMarkPreviewThePass()
        {
            var snapshots = new P11Snapshots();
            var incoming = Frame(10, 50, 3);
            incoming.Ball.Z = 1.16f;
            var approach = snapshots.From(incoming);
            var control = Frame(11, 50.3f, 3);
            control.Ball.Z = .78f;
            control.Players[0].Action = "dribble";
            control.Players[0].ActionTick = 12;
            var pickup = snapshots.From(control);
            var mark = Frame(12, 50.4f, 1);
            mark.Ball.Z = .71f;
            mark.Players[0].Action = "dribble";
            mark.Players[0].ActionTick = 12;
            var contact = snapshots.From(mark);
            var pass = Frame(13, 51, 6);
            pass.Ball.Z = .61f;
            pass.Players[0].Action = "pass";
            pass.Players[0].ActionTick = 13;
            var flight = snapshots.From(pass);
            Assert.AreEqual(contact.SimMs, pickup.Players[0].KickedAtMs);
            Assert.AreEqual(contact.SimMs, flight.Players[0].KickedAtMs);
            var planned = P11Snapshots.PreviewKicks(approach, new[] { pickup, contact, flight }).Players[0];
            Assert.AreEqual("pass", planned.NextKickKind);
            Assert.AreEqual(contact.SimMs, planned.NextKickAtMs);
            Assert.AreEqual(contact.BallZ, planned.NextKickOrigin.Value.Item3);
        }

        [TestCase(0)]
        [TestCase(17)]
        [TestCase(33)]
        [TestCase(83)]
        [TestCase(0, "pass")]
        [TestCase(33, "pass")]
        public void PuntingKeeperReleasesAtTheStartOfBallTravel(int offset, string action = "punt")
        {
            var snapshots = new P11Snapshots();
            var held = Frame(10, 99.5f, 0);
            held.Ball.Z = .6f;
            held.Players[1].Holds = true;
            var start = snapshots.From(held);
            var punt = Frame(11, 98, -15);
            punt.Players[1].Action = action;
            punt.Players[1].ActionTick = 11;
            var end = snapshots.From(punt);
            Vexus.Viewer.World.StadiumWorld.MarkReleases(start, end);
            var sample = Vexus.Viewer.World.StadiumWorld.Between(start, end, start.SimMs + offset);
            Assert.IsFalse(sample.Players[1].Holds);
            Assert.IsNull(sample.BallHolder);
            var cue = Vexus.Viewer.World.StadiumWorld.ContactOf(sample.Players[1], sample.SimMs);
            Assert.AreEqual("kick", cue.kind);
            Assert.AreEqual(offset / 1000f, cue.age, .0001f);
            Assert.IsTrue(start.Players[1].Holds);
        }

        [Test]
        public void PassCorrectionDoesNotTurnAPuntIntoASecondHandRelease()
        {
            var snapshots = new P11Snapshots();
            var held = Frame(10, 99.5f, 0);
            held.Ball.Z = .6f;
            held.Players[1].Holds = true;
            var start = snapshots.From(held);
            var punt = Frame(11, 99f, -5);
            punt.Players[1].Action = "punt";
            punt.Players[1].ActionTick = 12;
            var kick = snapshots.From(punt);
            Vexus.Viewer.World.StadiumWorld.MarkReleases(start, kick);
            var correction = Frame(12, 98f, -10);
            correction.Players[1].Action = "pass";
            correction.Players[1].ActionTick = 12;
            var end = snapshots.From(correction);
            Vexus.Viewer.World.StadiumWorld.MarkReleases(kick, end);
            Assert.AreEqual("punt", end.Players[1].KickKind);
            Assert.AreEqual(kick.Players[1].KickedAtMs, end.Players[1].KickedAtMs);
            Assert.AreEqual("kick", Vexus.Viewer.World.StadiumWorld.ContactOf(end.Players[1], end.SimMs).kind);
            var next = Frame(13, 97f, -10);
            next.Players[1].Action = "pass";
            next.Players[1].ActionTick = 13;
            Assert.AreEqual("pass", snapshots.From(next).Players[1].KickKind);
        }

        [Test]
        public void AShotCanReplaceADribbleWithTheSameActionTick()
        {
            var snapshots = new P11Snapshots();
            var approach = snapshots.From(Frame(10, 50, 3));
            var tap = Frame(11, 50.3f, 3);
            tap.Players[0].Action = "dribble";
            tap.Players[0].ActionTick = 12;
            var mark = snapshots.From(tap);
            var shot = Frame(12, 52.3f, 20);
            shot.Players[0].X = tap.Players[0].X + .3f;
            shot.Players[0].Action = "shot";
            shot.Players[0].ActionTick = 12;
            var flight = snapshots.From(shot);
            var preview = P11Snapshots.PreviewKicks(approach, new[] { approach, mark, flight });
            Assert.AreEqual("shot", preview.Players[0].NextKickKind);
            Assert.AreEqual(mark.SimMs, flight.Players[0].KickedAtMs);
            Assert.AreEqual(mark.BallX, flight.Players[0].KickOrigin.Value.Item1);
        }

        [Test]
        public void LatePlacementOnFirstLiveTickStillStartsARetreat()
        {
            var snapshots = new P11Snapshots();
            var whistle = GoalKick(11, 40);
            whistle.Restart = new RestartFrame { Kind="direct_free_kick", Cause="foul", Side=Side.Away, StoppedTick=12 };
            float x = snapshots.From(whistle).Players[0].X;
            for (uint tick = 12; tick <= 35; tick++)
            {
                var play = GoalKick(tick, 31);
                play.Restart = null;
                var runner = snapshots.From(play).Players[0];
                Assert.That(x - runner.X, Is.InRange(0f, .651f));
                x = runner.X;
            }
            Assert.AreEqual(31 - P11Snapshots.HalfLength, x);
        }

        [Test]
        public void ScorersReturnOverSeveralSecondsWithoutChangingTheWirePosition()
        {
            var snapshots = new P11Snapshots();
            float x = snapshots.From(GoalKick(10, 78)).Players[0].X;
            for (uint tick = 11; tick <= 54; tick++)
            {
                var frame = GoalKick(tick, 35);
                frame.Restart = new RestartFrame { Kind="kick_off", Cause="goal", Side=Side.Home, StoppedTick=11 };
                var runner = snapshots.From(frame).Players[0];
                Assert.That(x - runner.X, Is.InRange(0f, 1.161f));
                Assert.AreEqual(35, frame.Players[0].X);
                x = runner.X;
            }
            Assert.AreEqual(35 - P11Snapshots.HalfLength, x);
        }

        [TestCase("pass")]
        [TestCase("shot")]
        public void VolleyStartsOnTheIncomingSideOfTheDeparture(string action)
        {
            var snapshots = new P11Snapshots();
            var high = Frame(10, 52, 0);
            high.Ball.Z = 1.03f;
            var mark = snapshots.From(high);
            var away = Frame(11, 53, 12);
            away.Players[0].X = 51.8f;
            away.Players[0].Action = action;
            away.Players[0].ActionTick = 11;
            var kicker = snapshots.From(away).Players[0];
            Assert.AreEqual(mark.SimMs, kicker.KickedAtMs);
            Assert.AreEqual(mark.BallZ, kicker.KickOrigin.Value.Item3);
        }

        [Test]
        public void DefendersSettleOutsideTheCentreCircleUntilTheOpeningKick()
        {
            var snapshots = new P11Snapshots();
            for (uint tick = 0; tick <= 4; tick++)
            {
                var f = Frame(tick, 52.5f, 0);
                if (tick < 4) f.Restart = new RestartFrame { Kind = "kick_off", Side = Side.Home };
                f.Players[1].Goalkeeper = false;
                f.Players[1].X = 52.5f + (tick % 2 == 0 ? 9.65f : 9.26f);
                if (tick == 4) f.Players[1].X = 61.5f;
                var runner = snapshots.From(f).Players[1];
                Assert.That(runner.X, Is.EqualTo(tick == 4 ? 9f : 9.65f).Within(.001f));
            }
        }

        [TestCase(-5f, 4f, true)]
        [TestCase(5f, 4f, false)]
        [TestCase(-5f, 1.5f, false)]
        public void DribbleCutbackMeetsTheBallOnTheChangeOfDirection(float incomingSpeed, float outgoingSpeed, bool closer)
        {
            var snapshots = new P11Snapshots();
            var incoming = Frame(10, 50.92f, incomingSpeed);
            incoming.Players[0].X = 50;
            var first = snapshots.From(incoming);
            var departing = Frame(11, 50.72f, outgoingSpeed);
            departing.Players[0].X = 50;
            departing.Players[0].Action = "dribble";
            departing.Players[0].ActionTick = 11;
            var last = snapshots.From(departing);
            Assert.AreEqual(closer ? last.SimMs : first.SimMs, last.Players[0].KickedAtMs);
        }

        [TestCase(-5f, true)]
        [TestCase(5f, false)]
        public void LongFirstTimePassMeetsTheCloserGroundMarkOnlyOnReversal(float incomingSpeed, bool closer)
        {
            var snapshots = new P11Snapshots();
            var incoming = Frame(10, 51.55f, incomingSpeed);
            incoming.Players[0].X = 50;
            var first = snapshots.From(incoming);
            var departing = Frame(11, 51.4f, 15);
            departing.Players[0].X = 50;
            departing.Players[0].Action = "pass";
            departing.Players[0].ActionTick = 11;
            var last = snapshots.From(departing);
            Assert.AreEqual(closer ? last.SimMs : first.SimMs, last.Players[0].KickedAtMs);
        }

        [TestCase("shot", 12u, .17f)]
        [TestCase("pass", 11u, .57f)]
        public void FirstTimeStrikeUsesTheOnlyReachablePacket(string kind, uint stamp, float height)
        {
            var snapshots = new P11Snapshots();
            var incoming = Frame(10, 52, -4);
            incoming.Players[0].X = 50;
            snapshots.From(incoming);
            var departing = Frame(11, 51.12f, 15);
            departing.Players[0].X = 50;
            departing.Players[0].Action = kind;
            departing.Players[0].ActionTick = stamp;
            departing.Ball.Z = height;
            var at = snapshots.From(departing);
            var player = at.Players[0];
            Assert.AreEqual(at.SimMs, player.KickedAtMs);
            Assert.AreEqual((at.BallX, at.BallY, at.BallZ), player.KickOrigin);
            departing.Tick++;
            departing.Ball.X += 1.5f;
            Assert.AreEqual(player.KickOrigin, snapshots.From(departing).Players[0].KickOrigin);
        }

        [TestCase(2.46f, 1.75f, 33)]
        [TestCase(1.92f, 1.54f, 0)]
        public void EarlyHeaderUsesTheIncomingFlight(float start, float end, int offset)
        {
            var snapshots = new P11Snapshots();
            var incoming = Frame(10, 52, 4);
            incoming.Ball.Z = start;
            var first = snapshots.From(incoming);
            var hit = Frame(11, 52.3f, 6);
            hit.Ball.Z = end;
            hit.Players[0].Action = "header";
            hit.Players[0].ActionTick = 12;
            var last = snapshots.From(hit);
            var header = last.Players[0];
            Assert.AreEqual(last.SimMs - offset, header.KickedAtMs);
            var at = Vexus.Viewer.World.StadiumWorld.Between(first, last, header.KickedAtMs.Value);
            Assert.AreEqual(at.BallZ, header.KickOrigin.Value.Item3, .0001f);
            Assert.AreEqual(at.BallX, header.KickOrigin.Value.Item1, .0001f);
        }

        [Test]
        public void DescendingDribbleUsesCurrentHeightWithoutAHorizontalApproach()
        {
            var snapshots = new P11Snapshots();
            var high = Frame(10, 50, 3);
            high.Ball.Z = 1.03f;
            snapshots.From(high);
            var tap = Frame(11, 50.3f, 3);
            tap.Ball.Z = .73f;
            tap.Players[0].Action = "dribble";
            tap.Players[0].ActionTick = 11;
            var hit = snapshots.From(tap);
            Assert.AreEqual(hit.SimMs, hit.Players[0].KickedAtMs);
            Assert.AreEqual(hit.BallZ, hit.Players[0].KickOrigin.Value.Item3);
        }

        [Test]
        public void DeflectedHeaderUsesTheIncomingMarkEvenWhenTheNextBallIsStillClose()
        {
            var snapshots = new P11Snapshots();
            var before = Frame(10, 52, -5);
            before.Ball.Z = 1.79f;
            var incoming = snapshots.From(before);
            var departing = Frame(11, 52.08f, 7);
            departing.Ball.Z = 1.68f;
            departing.Players[0].X = 51.5f;
            departing.Players[0].Action = "header";
            departing.Players[0].ActionTick = 11;
            var player = snapshots.From(departing).Players[0];
            Assert.AreEqual(incoming.SimMs, player.KickedAtMs);
            Assert.AreEqual(incoming.BallZ, player.KickOrigin.Value.Item3);
        }

        [TestCase(1.76f, 1.2f, true)]
        [TestCase(.11f, 1.2f, false)]
        [TestCase(1.76f, .3f, false)]
        public void AHeaderUsesTheLastReachableMarkOnlyOnDeparture(float height, float distance, bool departed)
        {
            var snapshots = new P11Snapshots();
            snapshots.From(Frame(10, 52, 0, Phase.HalfTime));
            var before = Frame(10, 52, 0, Phase.SecondHalf);
            before.Ball.Z = height;
            var mark = snapshots.From(before);
            var next = Frame(11, 51.5f + distance, 7, Phase.SecondHalf);
            next.Ball.Z = 1.97f;
            next.Players[0].X = 51.5f;
            next.Players[0].Action = "header";
            next.Players[0].ActionTick = 11;
            var flight = snapshots.From(next);
            var header = flight.Players[0];
            Assert.AreEqual(departed ? mark.SimMs : flight.SimMs, header.KickedAtMs);
            Assert.AreEqual(departed, header.KickOrigin.HasValue);
            if (departed) Assert.AreEqual(height, header.KickOrigin.Value.Item3);
        }

        [TestCase("header")]
        [TestCase("slide")]
        [TestCase("tackle")]
        public void SecondHalfContactsUseThePresentationClock(string action)
        {
            var snapshots = new P11Snapshots();
            snapshots.From(Frame(10, 52, 0));
            for (int i = 0; i < 15; i++) snapshots.From(Frame(10, 52, 0, Phase.HalfTime));
            var frame = Frame(11, 52, 0, Phase.SecondHalf);
            frame.Players[0].Action = action;
            frame.Players[0].ActionTick = 11;
            var contact = snapshots.From(frame);
            var cue = Vexus.Viewer.World.StadiumWorld.ContactOf(contact.Players[0], contact.SimMs);
            Assert.AreEqual(action, cue.kind);
            Assert.AreEqual(0f, cue.age);
        }

        [TestCase("slide")]
        [TestCase("tackle")]
        public void RepeatedTicksDoNotRenewAChallenge(string action)
        {
            var snapshots = new P11Snapshots();
            var frame = Frame(10, 52, 0);
            frame.Players[0].Action = action;
            frame.Players[0].ActionTick = 10;
            var first = snapshots.From(frame);
            for (int i = 0; i < 15; i++)
            {
                var paused = Frame(10, 52, 0, Phase.HalfTime);
                paused.Players[0].Action = action;
                paused.Players[0].ActionTick = 10;
                var next = snapshots.From(paused);
                Assert.AreEqual(first.SimMs, next.Players[0].TackledAtMs);
                if (i == 14)
                    Assert.IsNull(Vexus.Viewer.World.StadiumWorld.ContactOf(next.Players[0], next.SimMs).kind);
            }
            snapshots.Reset();
            snapshots.From(Frame(10, 52, 0, Phase.HalfTime));
            var replay = snapshots.From(frame);
            Assert.AreEqual(replay.SimMs, replay.Players[0].TackledAtMs);
        }

        [Test]
        public void AStandingChallengeFollowsThePresentationClockAfterARepeatedTick()
        {
            var snapshots = new P11Snapshots();
            snapshots.From(Frame(10, 52, 0));
            snapshots.From(Frame(10, 52, 0));
            var frame = Frame(11, 52, 0);
            frame.Players[0].Action = "tackle";
            frame.Players[0].ActionTick = 11;
            var contact = snapshots.From(frame);
            Assert.AreEqual(contact.SimMs, contact.Players[0].TackledAtMs);
        }

        [TestCase(1.05f, .11f, .78f, .11f, 11u)]
        [TestCase(.76f, .84f, .43f, .56f, 12u)]
        public void AClosingDribbleUsesTheReachableArrival(float distance, float height, float arrival, float z, uint stamp)
        {
            var snapshots = new P11Snapshots();
            var before = Frame(10, 52, -2);
            before.Ball.Z = height;
            before.Players[0].X = 52 - distance;
            snapshots.From(before);
            var next = Frame(11, 51.8f, -2);
            next.Ball.Z = z;
            next.Players[0].X = next.Ball.X - arrival;
            next.Players[0].Action = "dribble";
            next.Players[0].ActionTick = stamp;
            var contact = snapshots.From(next);
            var player = contact.Players[0];
            Assert.AreEqual(contact.SimMs, player.KickedAtMs);
            Assert.AreEqual((next.Ball.X - P11Snapshots.HalfLength, 0f, z), player.KickOrigin);
        }

        [Test]
        public void ALongOutgoingDribbleKeepsTheOriginalPush()
        {
            var snapshots = new P11Snapshots();
            var before = Frame(10, 52, 4);
            before.Players[0].X = 51.1f;
            var launch = snapshots.From(before);
            var next = Frame(11, 53, 10);
            next.Players[0].X = 51.6f;
            next.Players[0].Action = "dribble";
            next.Players[0].ActionTick = 11;
            var player = snapshots.From(next).Players[0];
            Assert.AreEqual(launch.SimMs, player.KickedAtMs);
            Assert.AreEqual((-.5f, 0f, .11f), player.KickOrigin);
        }

        [TestCase(8u, 52f)]
        [TestCase(10u, 43f)]
        public void SkipTheLaunchTargetWhenThePreviousBallIsMissingOrOutOfReach(uint tick, float x)
        {
            var snapshots = new P11Snapshots();
            snapshots.From(Frame(tick, x, 0));
            var frame = Frame(11, 53, 10);
            frame.Players[0].Action = "pass";
            frame.Players[0].ActionTick = 11;
            var release = snapshots.From(frame);
            Assert.IsNull(release.Players[0].KickOrigin);
            Assert.AreEqual(release.SimMs, release.Players[0].KickedAtMs);
        }

        [Test]
        public void AGapInTheRollCannotConfirmAKnockOn()
        {
            var snapshots = new P11Snapshots();
            var now = snapshots.From(Frame(9, 51, 0));
            snapshots.From(Frame(10, 52, 0));
            var launch = Frame(11, 53, 8);
            var chase = Frame(14, 56, 6);
            chase.Players[0].X = 54;
            foreach (var frame in new[] { launch, chase })
            {
                frame.Players[0].Action = "dribble";
                frame.Players[0].ActionTick = 11;
            }
            var frames = new[] { snapshots.From(launch), snapshots.From(chase) };
            var actor = P11Snapshots.PreviewKicks(now, frames).Players[0];
            Assert.AreEqual("dribble", actor.NextKickKind);
            Assert.IsFalse(actor.NextKnockOn);
        }

        [TestCase(0f, false, false)]
        [TestCase(8f, false, true)]
        [TestCase(0f, true, false)]
        [TestCase(8f, true, true)]
        public void DeliveryTypePersistsFromWindupThroughFollowThrough(float vz, bool corner, bool lofted)
        {
            var snapshots = new P11Snapshots();
            var approach = snapshots.From(Frame(9, 51, 0));
            var setup = Frame(10, 52, 0);
            if (corner) setup.Restart = new RestartFrame { Kind = "corner_kick", Side = Side.Home };
            var waiting = snapshots.From(setup);
            var kick = Frame(11, 53, 12);
            kick.Ball.Vz = vz;
            kick.Players[0].Action = "pass";
            kick.Players[0].ActionTick = 11;
            var release = snapshots.From(kick);
            var later = Frame(12, 54, 11);
            later.Players[0].Action = "pass";
            later.Players[0].ActionTick = 11;
            var follow = snapshots.From(later);
            var planned = P11Snapshots.PreviewKicks(approach, new[] { waiting, release, follow }).Players[0];
            Assert.AreEqual((corner, lofted), (planned.NextKickCorner, planned.NextKickLofted));
            var body = Vexus.Viewer.World.StadiumWorld.Between(release, follow, 1150).Players[0];
            Assert.AreEqual((corner, lofted), (body.KickCorner, body.KickLofted));
            Assert.IsTrue(planned.NextKickStance.HasValue);
            if (corner)
            {
                var taker = waiting.Players[0];
                Assert.AreEqual((taker.X, taker.Y, taker.Facing), planned.NextKickStance);
            }
            Assert.AreEqual(waiting.SimMs, planned.NextKickAtMs);
            Assert.AreEqual(waiting.SimMs, body.KickedAtMs);
            Assert.AreEqual((waiting.BallX, waiting.BallY, waiting.BallZ), planned.NextKickOrigin);
            Assert.AreEqual(planned.NextKickOrigin, body.KickOrigin);
            Assert.AreEqual(53f - P11Snapshots.HalfLength, release.BallX);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ACornerPlantUsesTheTakersReleasePositionOnlyWhenAvailable(bool includeMark)
        {
            var snapshots = new P11Snapshots();
            var approach = snapshots.From(Frame(9, 50, 0));
            var setup = Frame(10, 52, 0);
            setup.Restart = new RestartFrame { Kind = "corner_kick", Side = Side.Home };
            setup.Players[0].Heading = .86f;
            setup.Players.Reverse();
            var mark = snapshots.From(setup);
            var kick = Frame(11, 53, 12);
            kick.Players[0].Action = "pass";
            kick.Players[0].ActionTick = 11;
            var release = snapshots.From(kick);
            var buffer = includeMark ? new[] { mark, release } : new[] { release };
            var planned = P11Snapshots.PreviewKicks(approach, buffer).Players[0];
            Assert.IsTrue(planned.NextKickCorner);
            Assert.AreEqual(includeMark, planned.NextKickStance.HasValue);
            if (includeMark)
                Assert.AreEqual((51.5f - P11Snapshots.HalfLength, 0f, .86f), planned.NextKickStance);
        }

        [Test]
        public void RepeatedClockTickAnchorsTheKickToTheLastReachableBall()
        {
            var snapshots = new P11Snapshots();
            snapshots.From(Frame(0, 52, 0, Phase.PreMatch));
            var now = snapshots.From(Frame(0, 52, 0));
            var pass = Frame(1, 53, 10);
            pass.Players[0].Action = "pass";
            pass.Players[0].ActionTick = 1;
            var later = snapshots.From(pass);
            Assert.AreEqual(now.SimMs, later.Players[0].KickedAtMs);
            snapshots.Reset();
            Assert.AreEqual(100, snapshots.From(pass).Players[0].KickedAtMs);
        }

        [TestCase(1.6f, false, true)]
        [TestCase(.6f, false, false)]
        [TestCase(1.6f, true, false)]
        public void ALongDribbleNeedsClearSeparationAndTheRunnerChasing(float gap, bool challenged, bool knockOn)
        {
            var snapshots = new P11Snapshots();
            var now = snapshots.From(Frame(9, 51, 0));
            snapshots.From(Frame(10, 52, 0));
            var frames = new System.Collections.Generic.List<Vexus.Viewer.World.StadiumSnapshot>();
            for (uint tick = 11; tick <= 15; tick++)
            {
                float root = 51.5f + (tick - 10) * .45f;
                var frame = Frame(tick, root + gap, 7);
                frame.Players[0].X = root;
                frame.Players[0].Action = tick < 15 ? "dribble" : "pass";
                frame.Players[0].ActionTick = tick < 15 ? 11u : 15u;
                if (tick == 13 && challenged)
                {
                    frame.Players[1].Action = "tackle";
                    frame.Players[1].ActionTick = 13;
                }
                if (tick == 14) frame.Players.Reverse();
                frames.Add(snapshots.From(frame));
            }
            var actor = P11Snapshots.PreviewKicks(now, frames).Players[0];
            Assert.AreEqual("dribble", actor.NextKickKind);
            Assert.AreEqual(knockOn, actor.NextKnockOn);
        }

        [Test]
        public void EachStoppageAndEachKickOffTakenIsTheRefereesCallItsAgeOnTheViewersClock()
        {
            // P11 todo 1.5.57: the minute before the kick-off stands its tick, the viewer's clock running on; a
            // restart's age and the referee's calls read on that clock, each new, so every one is whistled
            var snapshots = new P11Snapshots();
            Vexus.Viewer.World.StadiumSnapshot s = null;
            for (int i = 0; i < 600; i++)
            {
                var wait = Frame(0, 52.5f, 0f, Phase.PreMatch);
                wait.Restart = new RestartFrame { Kind = "kick_off", Side = Side.Home, StoppedTick = 0 };
                s = snapshots.From(wait);
            }
            Assert.IsNull(s.LastCall, "the opening kick-off's set-up is not a call");
            s = snapshots.From(Frame(1, 52.5f, 5f));
            Assert.AreEqual(("kick_off", (long?)s.SimMs), (s.LastCall, s.LastCallAtMs), "the kick-off taken");
            long viewerAhead = s.SimMs - 100;
            Assert.Greater(viewerAhead, 50_000, "the viewer's clock ran on through the minute");
            var foul = Frame(80, 60f, 0f);
            foul.Restart = new RestartFrame { Kind = "free_kick", Cause = "foul", Side = Side.Away, StoppedTick = 80 };
            for (uint t = 2; t < 80; t++) snapshots.From(Frame(t, 55f, 5f));
            s = snapshots.From(foul);
            Assert.AreEqual(("foul", (long?)s.SimMs, (long?)s.SimMs), (s.LastCall, s.LastCallAtMs, s.RestartStoppedMs),
                "a new stoppage: called and aged from now, not a minute ago");
            long called = s.SimMs;
            s = snapshots.From(foul);
            Assert.AreEqual(((long?)called, (long?)called), (s.LastCallAtMs, s.RestartStoppedMs), "its tick standing: the same call");
            var joined = new P11Snapshots();
            joined.From(foul);
            Assert.IsNull(joined.From(foul).LastCall, "a viewer joining the stoppage under way hears no old whistle");
        }

        [Test]
        public void AStandingTickStillMovesTheViewersTime()
        {
            // the minute before the kick-off and the half-time pause send frames whose tick stands: none dropped
            var snapshots = new P11Snapshots();
            var a = snapshots.From(Frame(0, 52.5f, 0, Phase.PreMatch));
            var b = snapshots.From(Frame(0, 52.5f, 0, Phase.PreMatch));
            var c = snapshots.From(Frame(1, 52.5f, 0));
            Assert.AreEqual(0L, a.SimMs);
            Assert.AreEqual(100L, b.SimMs, "100 ms on though the tick stood");
            Assert.AreEqual(200L, c.SimMs, "never back");
            snapshots.Reset();
            Assert.AreEqual(4500L, snapshots.From(Frame(45, 52.5f, 0)).SimMs, "afresh after a seek: the tick's own");
        }

        [Test]
        public void AFrameIsDrawnOnTheViewersCenteredPitch()
        {
            var s = new P11Snapshots { HomeName = "Kam FC", AwayName = "Bot" }.From(Frame(10, 52.5f, 0));
            Assert.AreEqual((10L, 1000L, 1000L), (s.Version, s.SimMs, s.PlayingMs));
            Assert.AreEqual((0f, 0f, 0.11f, true), (s.BallX, s.BallY, s.BallZ, s.BallHeightKnown), "the center spot at the viewer's origin");
            Assert.AreEqual((2, 1, "Kam FC", "Bot", "play_on", 1), (s.ScoreA, s.ScoreB, s.NameA, s.NameB, s.PlayMode, s.Period));
            var p9 = s.Players.Single(p => p.Id == "p9");
            Assert.AreEqual(("A", 9, -0.5f, 0f, 0.3f, 0.8f), (p9.Side, p9.Number, p9.X, p9.Y, p9.Facing, p9.Stamina));
            var k1 = s.Players.Single(p => p.Id == "k1");
            Assert.AreEqual(("B", true, 0f), (k1.Side, k1.Keeper, k1.Stamina), "an empty Stamina: its bar shown empty");
            // 30 seconds behind, the frames carry none: no bars
            var behind = new P11Snapshots { Stripped = true }.From(Frame(10, 52.5f, 0));
            var k1b = behind.Players.Single(p => p.Id == "k1");
            Assert.AreEqual((-1f, -1f), (k1b.Stamina, k1b.Condition), "none carried: none shown");
            Assert.AreEqual("p9", s.LastTouchActor);
        }

        [Test]
        public void APlayerPlacedByTheRefereeStandsWithNoSpeed()
        {
            // (P11 todo 1.5.32: at a kick-off P11 places every Player on its spot, ADR-0286; a jump faster than any
            // run is a placing, not a sprint, so the viewer does not run the Player there with its feet left behind)
            var snapshots = new P11Snapshots();
            var first = Frame(10, 52.5f, 0);
            snapshots.From(first);
            var next = Frame(11, 52.5f, 0);
            next.Players[0].X += 30f;
            var placed = snapshots.From(next).Players.Single(p => p.Id == next.Players[0].PlayerId);
            Assert.AreEqual((0f, 0f), (placed.Vx, placed.Vy), "30 m in 100 ms: placed, standing");
            var walk = Frame(12, 52.5f, 0);
            walk.Players[0].X = next.Players[0].X + .5f;
            var walking = snapshots.From(walk).Players.Single(p => p.Id == walk.Players[0].PlayerId);
            Assert.Greater(walking.Vx, 0f, "half a meter in 100 ms: a walk, its speed kept");
        }

        [Test]
        public void AKickIsSeenWhereTheBallLeapsAwayFromAPlayer()
        {
            var snapshots = new P11Snapshots();
            snapshots.From(Frame(10, 52.5f, 0));
            var s = snapshots.From(Frame(11, 53.5f, 18));
            var p9 = s.Players.Single(p => p.Id == "p9");
            Assert.AreEqual(1100L, p9.KickedAtMs, "kicked at that frame");
            Assert.AreEqual(18f, p9.KickPower, 1e-3);
            Assert.AreEqual(10f, p9.Vx, 1e-3, "its own velocity from the frame before");
            Assert.IsNull(s.Players.Single(p => p.Id == "k1").KickedAtMs);
        }

        [Test]
        public void ThePhasesAreTheViewersPlayModes()
        {
            Assert.AreEqual("before_kick_off", P11Snapshots.PlayModeOf(Phase.PreMatch));
            Assert.AreEqual("half_time", P11Snapshots.PlayModeOf(Phase.HalfTime));
            Assert.AreEqual("full_time", P11Snapshots.PlayModeOf(Phase.Finished));
            Assert.AreEqual(2, new P11Snapshots().From(Frame(5000, 50, 0, Phase.SecondHalf)).Period);
        }

        [Test]
        public void TheMarkersAreCarried()
        {
            var snapshots = new P11Snapshots();
            snapshots.Captains.Add("p9");
            var f = Frame(10, 52.5f, 0);
            f.Players[0].Cautioned = true;
            f.Players.Add(new PlayerFrame { PlayerId = "bot-m1-a-7", Side = Side.Away, ShirtNumber = 7, X = 60, Y = 30 });
            var s = snapshots.From(f);
            var p9 = s.Players.Single(p => p.Id == "p9");
            Assert.AreEqual((true, true, false), (p9.Captain, p9.Cautioned, p9.Bot));
            Assert.IsFalse(s.Players.Single(p => p.Id == "bot-m1-a-7").Bot, "nothing tells a Bot's Player (P11 ADR-0483)");
            // on the label over the head (as the web viewer's)
            Assert.AreEqual("A9 (C) <color=#FFD21F>▮</color>", Vexus.Viewer.World.ViewerLabels.Marked("A9", true, true, false));
            Assert.AreEqual("<color=#FF8FC8>B7</color>", Vexus.Viewer.World.ViewerLabels.Marked("B7", false, false, true));
        }

        [Test]
        public void TheCarriedActionsRestartsTagsAndLooksAreDrawn()
        {
            // P11 ADR-0368: a Player's carried action stamps the lab's contact (nothing guessed once actions come),
            // the restart under way and what stopped play its restart, the tag and the look carried on
            var snapshots = new P11Snapshots();
            var f = Frame(20, 52.5f, 15f);
            f.Players[0].Action = "pass";
            f.Players[0].ActionTick = 19;
            f.Players[0].ActionDirection = 1.2f;
            f.Players[0].ActionSpeed = 15f;
            f.Players[1].Action = "slide";
            f.Players[1].ActionTick = 20;
            f.Players[1].Tag = "won";
            f.Players[1].Look = 2f;
            f.Players[1].Holds = true;
            f.Players[1].Sitting = true;
            f.Restart = new RestartFrame { Kind = "corner_kick", Cause = "ball_out", Side = Side.Away, X = 105, Y = 0, StoppedTick = 18 };
            var s = snapshots.From(f);
            var p9 = s.Players.Single(p => p.Id == "p9");
            Assert.AreEqual(((long?)1900, 15f, 1.2f, "pass"), (p9.KickedAtMs, p9.KickPower, p9.KickDir, p9.KickKind));
            var k1 = s.Players.Single(p => p.Id == "k1");
            Assert.AreEqual(((long?)2000, true, "won", (float?)2f, true), (k1.TackledAtMs, k1.Slid, k1.Tag, k1.Look, k1.Holds));
            Assert.AreEqual("k1", s.BallHolder);
            Assert.AreEqual((false, true), (p9.Sitting, k1.Sitting), "after the final whistle the tired sit (P11 ADR-0370)");
            Assert.AreEqual(("corner_kick", "B", "ball_out", (long?)1800, "corner_kick"),
                (s.RestartMode, s.RestartTeam, s.RestartCause, s.RestartStoppedMs, s.PlayMode));
            Assert.AreEqual("hold", Vexus.Viewer.World.StadiumWorld.ContactOf(k1, 2100).kind);
            k1.Holds = false;
            Assert.AreEqual("slide", Vexus.Viewer.World.StadiumWorld.ContactOf(k1, 2100).kind);
        }

        [Test]
        public void TheWiresActionsRestartsAndEventsBecomeTheAppsOwn()
        {
            // P11 ADR-0368: the live frame's new fields read into the app's model
            var wire = new global::P11.Live.V1.WorldFrame
            {
                Tick = 5,
                Restart = new global::P11.Live.V1.Restart
                {
                    Kind = global::P11.Live.V1.RestartKind.IndirectFreeKick,
                    Cause = global::P11.Live.V1.StopCause.KeeperHolding,
                    Side = global::P11.Live.V1.Side.Away,
                    Spot = new global::P11.Live.V1.Vec3 { X = 10, Y = 30 },
                    StoppedTick = 4,
                },
            };
            wire.Players.Add(new global::P11.Live.V1.PlayerState
            {
                PlayerId = "p1",
                Action = global::P11.Live.V1.PlayerAction.ThrowIn,
                ActionTick = 3,
                Tag = "exhausted",
                Sitting = true,
            });
            wire.Events.Add(new global::P11.Live.V1.MatchEvent
            {
                Tick = 5,
                Tackle = new global::P11.Live.V1.Tackle
                {
                    TacklerPlayerId = "p1",
                    TargetPlayerId = "p2",
                    Outcome = global::P11.Live.V1.TackleOutcome.KnockedAway,
                },
            });
            var m = Frames.From(wire);
            Assert.AreEqual(("indirect_free_kick", "keeper_holding", Side.Away, 10f, (uint)4),
                (m.Restart.Kind, m.Restart.Cause, m.Restart.Side, m.Restart.X, m.Restart.StoppedTick));
            Assert.AreEqual(("throw_in", (uint)3, "exhausted", (float?)null, true),
                (m.Players[0].Action, m.Players[0].ActionTick, m.Players[0].Tag, m.Players[0].Look, m.Players[0].Sitting));
            var e = m.Events.Single();
            Assert.AreEqual((EventKind.Tackle, "p1", "p2", "knocked_away"), (e.Kind, e.PlayerId, e.Target, e.Outcome));
            Assert.IsNull(Frames.From(new global::P11.Live.V1.WorldFrame()).Restart, "the ball in play: no restart");
        }
    }
}
