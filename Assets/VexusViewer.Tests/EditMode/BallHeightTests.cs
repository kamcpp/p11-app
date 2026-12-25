// The ball's height for the eye (v6 Phase 4, UP28; kam, 2026-12-08: "Bounded, with a switch
// (Recommended)"): the World keeps the ball on the ground; the viewer lifts a fast one in an arc that
// lands before any body on its line or the goal line.
using NUnit.Framework;
using Vexus.Viewer.World;

namespace Vexus.Viewer.Tests
{
    public class BallHeightTests
    {
        static StadiumSnapshot Ball(float x, float y, float vx, float vy, params (string id, float x, float y)[] players)
        {
            var s = new StadiumSnapshot { BallX = x, BallY = y, BallVx = vx, BallVy = vy, LaunchVx = vx, LaunchVy = vy, HasBall = true };
            foreach (var (id, px, py) in players) s.Players.Add(new StadiumBody { Id = id, X = px, Y = py });
            return s;
        }

        // an arc rises from the ground and comes back to it: none at its start nor at its end, its
        // top half way; a slow ball's arc is no arc
        [Test]
        public void an_arc_leaves_and_lands_on_the_ground_its_top_half_way()
        {
            float t = StadiumWorld.FlightTime(20f);
            Assert.AreEqual(2f, t, 1e-4f);
            Assert.AreEqual(0f, StadiumWorld.Lift(0f, t));
            Assert.AreEqual(0f, StadiumWorld.Lift(t, t));
            Assert.AreEqual(9.81f * t * t / 8f, StadiumWorld.Lift(t / 2f, t), 1e-3f);
            Assert.Less(StadiumWorld.Lift(.3f, t), StadiumWorld.Lift(1f, t));
            Assert.AreEqual(0f, StadiumWorld.Lift(1f, 0f), "a slow ball: no arc");
            Assert.Greater(StadiumWorld.FastBallMs, 10f, "a dribble's or a short pass's pace stays on the grass");
        }

        // a ball stopped by a player is on the ground at the stop: its arc ends before it reaches
        // the first body on its line (the kicker and the bodies behind or off its line not counted)
        [Test]
        public void a_ball_stopped_by_a_player_is_on_the_ground_at_the_stop()
        {
            var s = Ball(0f, 0f, 20f, 0f, ("kicker", -.5f, 0f), ("behind", -5f, 0f), ("off", 8f, 6f), ("on", 10f, .5f));
            float reach = StadiumWorld.TimeToObstruction(s, "kicker");
            Assert.AreEqual((10f - 0.8660254f) / 20f, reach, 1e-3f);
            float flight = System.Math.Min(StadiumWorld.FlightTime(20f), reach);
            Assert.AreEqual(0f, StadiumWorld.Lift(reach, flight), "down when it reaches the player");
        }

        // a sample just after a kick sits between the World before it (the ball at the kicker's
        // feet, slow) and the World after it (the ball fast): its arc is measured by the pace the
        // World gave the ball, not by the two blended (kam, 2026-12-10: "i didnt see the effect in
        // the 3d viewer"; the plane's match 01a25f2a: 32 kicks at 14 m/s or more, none lifted)
        [Test]
        public void a_fast_kick_lifts_the_ball_from_the_first_sample_after_it()
        {
            var before = Ball(0f, 0f, 3f, 0f, ("kicker", -.5f, 0f));
            before.SimMs = 173800;
            var after = Ball(4f, 0f, 20f, 0f, ("kicker", -.4f, 0f));
            after.SimMs = 174000;
            var sample = StadiumWorld.Between(before, after, 173820);
            Assert.Less(System.Math.Sqrt(sample.BallVx * sample.BallVx + sample.BallVy * sample.BallVy), StadiumWorld.FastBallMs,
                "the blended pace just after the kick is still the slow one");
            float flight = StadiumWorld.FlightOf(sample, "kicker", .02f);
            Assert.AreEqual(StadiumWorld.FlightTime(20f), flight, 1e-4f, "the arc of the World's own 20 m/s");
            Assert.Greater(StadiumWorld.Lift(.5f, flight), 0f, "lifted half a second after the kick");
            Assert.AreEqual(0f, StadiumWorld.FlightOf(Ball(0f, 0f, 10f, 0f), "kicker", 0f), "a slow pass stays on the grass");
        }

        // a goal is scored on the ground: the arc lands by the goal line
        [Test]
        public void a_goal_is_scored_on_the_ground()
        {
            var s = Ball(40f, 0f, 25f, 0f);
            float reach = StadiumWorld.TimeToObstruction(s, "kicker");
            Assert.AreEqual(.5f, reach, 1e-4f, "52.5 m, the goal line of a 105 m pitch");
            float flight = System.Math.Min(StadiumWorld.FlightTime(25f), reach);
            Assert.AreEqual(0f, StadiumWorld.Lift(reach, flight));
            Assert.Greater(StadiumWorld.Lift(reach / 2f, flight), 0f, "lifted on its way");
        }
    
        // a World of three dimensions (3D football) gives the ball's height: it is read, and kept between two
        // Worlds; a World of two gives none, and the made-up arc stays its own (kam, 2026-12-18, 3DF37)
        [Test]
        public void a_three_dimensional_worlds_ball_has_its_own_height()
        {
            var world = Newtonsoft.Json.Linq.JObject.Parse(
                "{\"objects\": [{\"object_template\": \"ball\", \"body\": {\"t\": [3.0, 4.0, 2.5], \"v\": [10.0, 0.0, 1.0]}}]}");
            var s = StadiumWorld.Read(world);
            Assert.IsTrue(s.BallHeightKnown);
            Assert.AreEqual(2.5f, s.BallZ, 1e-6f);
            var later = StadiumWorld.Read(Newtonsoft.Json.Linq.JObject.Parse(
                "{\"objects\": [{\"object_template\": \"ball\", \"body\": {\"t\": [5.0, 4.0, 1.5], \"v\": [10.0, 0.0, -1.0]}}]}"));
            later.SimMs = 200;
            var between = StadiumWorld.Between(s, later, 100);
            Assert.IsTrue(between.BallHeightKnown);
            Assert.AreEqual(2.0f, between.BallZ, 1e-4f);
            var flat = StadiumWorld.Read(Newtonsoft.Json.Linq.JObject.Parse(
                "{\"objects\": [{\"object_template\": \"ball\", \"body\": {\"t\": [3.0, 4.0]}}]}"));
            Assert.IsFalse(flat.BallHeightKnown);
        }
}
}
