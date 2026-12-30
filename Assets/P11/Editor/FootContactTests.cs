using NUnit.Framework;
using UnityEngine;

public class FootContactTests
{
    [TestCase(30)]
    [TestCase(60)]
    public void LiveStartAddsRoomOnlyForUnevenDelivery(int fps)
    {
        var trace = new System.Collections.Generic.List<(long, double)>();
        for (int i = 0; i < 14; i++)
            trace.Add((100L * i, System.Math.Round(.1 * i * fps) / fps));
        Assert.IsFalse(P11Source.BurstyStart(trace));
        // A single pump delivering three ordered packets after a delay.
        trace[4] = (400L, .6);
        trace[5] = (500L, .6);
        Assert.IsTrue(P11Source.BurstyStart(trace));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void LivePaceIgnoresDelayedPacketsAndTheirBurst(int fps)
    {
        var arrivals = new System.Collections.Generic.List<(long, double)>();
        for (int i = 0; i <= 80; i++)
        {
            double at = i * .1;
            if (i < 21) at = 2.1;
            arrivals.Add((100L * i, System.Math.Ceiling(at * fps) / fps));
        }
        Assert.That(P11Source.LivePace(arrivals, 2850, 1500), Is.EqualTo(1));
    }

    [TestCase(.5, 800)]
    [TestCase(2, 2000)]
    public void LivePaceFollowsSustainedChanges(double speed, int ahead)
    {
        var arrivals = new System.Collections.Generic.List<(long, double)>();
        for (int i = 0; i <= 80; i++)
            arrivals.Add((100L * i, .1 * i / speed));
        Assert.That(P11Source.LivePace(arrivals, ahead, 1500), Is.EqualTo(speed).Within(.0001));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void CrossingUnderTheHipFollowsTheReachCircle(int fps)
    {
        // A straight line between the two marks would overflex the knee.
        var hip = Vector3.up * .9f;
        var ankle = new Vector3(.3f, .1f, 0f);
        var target = new Vector3(-.3f, .1f, 0f);
        float lower = Vector3.Distance(hip, ankle);
        float step = 6f / fps;
        for (int frame = 0; frame < fps / 4; frame++)
        {
            var next = FootballerVisual.FollowSupportArc(hip, ankle, target, .1f, lower, .94f, step);
            Assert.That(Vector3.Distance(ankle, next), Is.LessThanOrEqualTo(step + .0001f));
            Assert.That(Vector3.Distance(hip, next), Is.InRange(lower - .0001f, .9401f));
            Assert.That(next.y, Is.EqualTo(.1f).Within(.0001f));
            ankle = next;
        }
        Assert.That(Vector3.Distance(ankle, target), Is.LessThan(.001f));
    }

    [Test]
    public void AReachableSupportMarkStaysFixed()
    {
        var hip = Vector3.up * .95f;
        var ankle = new Vector3(.12f, .1f, .08f);
        var next = FootballerVisual.FollowSupportArc(hip, ankle, ankle, .1f, .8f, .94f, .14f);
        Assert.That(Vector3.Distance(next, ankle), Is.LessThan(.0001f));
    }

    [Test]
    public void LiftingDirectlyBelowTheHipKeepsTheKneeBent()
    {
        var hip = Vector3.up * .9f;
        var ankle = Vector3.up * .1f;
        var next = FootballerVisual.FollowSupportArc(hip, ankle, ankle, .12f, .8f, .94f, .2f);
        Assert.That(next.y, Is.EqualTo(.12f).Within(.0001f));
        Assert.That(Vector3.Distance(hip, next), Is.EqualTo(.8f).Within(.0001f));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void VolleyKneeTurnsGraduallyAsTheAnkleCrossesHipHeight(int fps)
    {
        float step = 870f / fps;
        var axis = new Vector3(0f, .05f, 1f).normalized;
        var target = Vector3.ProjectOnPlane(Vector3.forward, axis).normalized;
        var pole = Vector3.up;
        for (int frame = 0; frame < fps / 3; frame++)
        {
            var next = FootballerVisual.ContinuousKneePole(axis, pole, target, step);
            var prior = Vector3.ProjectOnPlane(pole, axis);
            Assert.That(Vector3.Angle(prior, next), Is.LessThanOrEqualTo(step + .01f));
            Assert.That(Vector3.Dot(next, axis), Is.EqualTo(0f).Within(.0001f));
            Assert.That(next.magnitude, Is.EqualTo(1f).Within(.0001f));
            pole = next;
        }
        Assert.That(Vector3.Distance(pole, target), Is.LessThan(.0001f));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void PlantedKeeperKneeDoesNotChangeSidesInOneStep(int fps)
    {
        var axis = Vector3.down;
        var bend = Vector3.forward;
        var desired = Quaternion.AngleAxis(178f, axis) * bend;
        for (int frame = 0; frame < fps / 3; frame++)
        {
            var next = FootballerVisual.ContinuousKneePole(axis, bend, desired, 870f / fps);
            Assert.That(Vector3.Angle(bend, next), Is.LessThanOrEqualTo(870f / fps + .01f));
            Assert.That(Vector3.Angle(next, desired), Is.LessThanOrEqualTo(Vector3.Angle(bend, desired) + .01f));
            bend = next;
        }
        Assert.That(Vector3.Distance(bend, desired), Is.LessThan(.0001f));
    }

    [Test]
    public void HorizontalVolleyKeepsTheLastUsableBendDirection()
    {
        var pole = FootballerVisual.ContinuousKneePole(Vector3.forward, Vector3.up, Vector3.zero, 15f);
        Assert.That(pole, Is.EqualTo(Vector3.up));
    }

    [Test]
    public void FreshPoseAndSmallKneeTurnsKeepTheRequestedPole()
    {
        var target = new Vector3(.1f, 1f, 0f).normalized;
        foreach (var prior in new[] { Vector3.zero, Vector3.forward, Vector3.up })
            Assert.That(FootballerVisual.ContinuousKneePole(Vector3.forward, prior, target, 15f), Is.EqualTo(target));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void RunningPlantBrakesWithoutReversingOrOvershooting(int fps)
    {
        float dt = 1f / fps;
        var mark = new Vector3(.1f, .103f, 1.2f);
        var previous = new Vector3(.1f, .34f, 0f);
        float lastStep = float.PositiveInfinity;
        for (int frames = fps * 2 / 15 - 1; frames >= 0; frames--)
        {
            var next = FootballerVisual.ApproachRunningPlant(mark, previous, mark, Vector3.forward,
                .1f, -frames * dt, 5.5f, dt);
            Assert.That(next.z, Is.InRange(previous.z, mark.z));
            Assert.That(next.y, Is.InRange(mark.y, previous.y));
            float step = Vector3.Distance(previous, next);
            if (frames * dt < .05f) Assert.That(step, Is.LessThan(lastStep));
            lastStep = step;
            previous = next;
        }
        Assert.That(Vector3.Distance(previous, mark), Is.LessThan(.0001f));
    }

    [Test]
    public void PlantAtOneFrameRateMatchesTwoHalfSteps()
    {
        var mark = new Vector3(.1f, .103f, 1.2f);
        var start = new Vector3(.1f, .34f, 0f);
        var full = FootballerVisual.ApproachRunningPlant(mark, start, mark, Vector3.forward, .1f, -.1f, 6f, 1f / 30f);
        var half = FootballerVisual.ApproachRunningPlant(mark, start, mark, Vector3.forward, .1f, -7f / 60f, 6f, 1f / 60f);
        var split = FootballerVisual.ApproachRunningPlant(mark, half, mark, Vector3.forward, .1f, -.1f, 6f, 1f / 60f);
        Assert.That(Vector3.Distance(full, split), Is.LessThan(.0001f));
    }

    [Test]
    public void RunningPlantLeavesLoadedRetreatingAndOnTimeStepsAlone()
    {
        var mark = Vector3.forward;
        var goal = new Vector3(.1f, .14f, .75f);
        var loaded = Vector3.up * .101f;
        var lifted = Vector3.up * .25f;
        Vector3 Approach(Vector3 previous, Vector3 travel, float speed) =>
            FootballerVisual.ApproachRunningPlant(goal, previous, mark, travel, .1f, -.07f, speed, 1f / 30f);
        Assert.That(Approach(loaded, Vector3.forward, 6f), Is.EqualTo(goal));
        Assert.That(Approach(lifted, Vector3.back, 6f), Is.EqualTo(goal));
        Assert.That(Approach(lifted, Vector3.forward, 1f), Is.EqualTo(goal));
        Assert.That(Approach(lifted + .8f * Vector3.forward, Vector3.forward, 6f), Is.EqualTo(goal));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void HighBootSweepsUnderTheHipWithoutCuttingAcrossTheKnee(int fps)
    {
        var hip = Vector3.up * .86f;
        var ankle = hip + new Vector3(0f, -.3f, .4f);
        var target = hip + new Vector3(0f, -.3f, -.4f);
        for (int frame = 0; frame < fps / 4; frame++)
        {
            var next = FootballerVisual.RecoverVolleyBoot(hip, ankle, target, .1f, .48f, .6f, 1f / fps);
            Assert.That(Vector3.Distance(hip, next), Is.EqualTo(.5f).Within(.0001f));
            Assert.That(next.z, Is.LessThanOrEqualTo(ankle.z + .0001f));
            Assert.That(next.x, Is.EqualTo(0f).Within(.0001f));
            Assert.That(Vector3.Distance(ankle, next), Is.LessThan(6.6f / fps));
            ankle = next;
        }
        Assert.That(Vector3.Distance(ankle, target), Is.LessThan(.0001f));
    }

    [Test]
    public void VolleyRecoveryRespectsThePitchAndMaximumReach()
    {
        var hip = Vector3.up * .86f;
        var target = Vector3.down;
        var next = FootballerVisual.RecoverVolleyBoot(hip, Vector3.up * .12f, target, .1f, .45f, .84f, 1f / 30f);
        Assert.That(next.y, Is.EqualTo(.1f).Within(.0001f));
        next = FootballerVisual.RecoverVolleyBoot(hip, hip + Vector3.right, hip + 2f * Vector3.right,
            .1f, .45f, .84f, 1f / 60f);
        Assert.That(Vector3.Distance(hip, next), Is.EqualTo(.84f).Within(.0001f));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void LowKickOpensBeforeReleaseWithoutChangingOrdinaryPasses(int fps)
    {
        float previous = 0f;
        for (int frame = fps / 4; frame >= 0; frame--)
        {
            float remaining = frame / (float)fps;
            float kick = FootballerVisual.LowKickReach(1.37f, remaining, false);
            float goalKick = FootballerVisual.LowKickReach(1.37f, remaining, true);
            Assert.That(FootballerVisual.LowKickReach(1.22f, remaining, false), Is.Zero);
            Assert.That(kick, Is.InRange(previous, 1f));
            Assert.That(goalKick, Is.InRange(kick, 1f));
            if (remaining >= .22f) Assert.That(goalKick, Is.Zero);
            if (remaining <= .05f) Assert.That(kick, Is.EqualTo(1f));
            previous = kick;
        }
    }

    [Test]
    public void ShorterStridesKeepTheKneeBentUntilTheFinalSwing()
    {
        Assert.That(FootballerVisual.LowKickReach(1.31f, .19f, false), Is.Zero);
        Assert.That(FootballerVisual.LowKickReach(1.31f, .10f, false), Is.GreaterThan(0f));
        Assert.That(FootballerVisual.LowKickReach(1.42f, .19f, false), Is.GreaterThan(0f));
    }

    [Test]
    public void LongGoalKickLeadsTheOutfieldSwing()
    {
        float kick = FootballerVisual.LowKickReach(1.37f, .15f, false);
        Assert.That(FootballerVisual.LowKickReach(1.37f, .15f, true), Is.GreaterThan(kick));
        Assert.That(FootballerVisual.LowKickReach(1.30f, .02f, false), Is.InRange(.1f, .9f));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void ThrowApproachHandsOffGraduallyAndDoesNotOvershoot(int fps)
    {
        float prior = 3f, speed = 0f;
        for (int k = 0; k <= fps / 2; k++)
        {
            float travel = Mathf.Max(0f, 4.5f - 10f * k / fps);
            float distance = MatchFeed.ThrowApproachDistance(3f, travel, 3f);
            float next = (prior - distance) * fps;
            Assert.That(distance, Is.InRange(0f, prior));
            // No single step from a standstill to full approach speed.
            if (travel > 2.4f) Assert.That(Mathf.Abs(next - speed), Is.LessThan(2f));
            prior = distance;
            speed = next;
        }
        Assert.That(prior, Is.Zero);
        Assert.That(MatchFeed.ThrowApproachDistance(3f, 0f, .4f), Is.EqualTo(2.6f).Within(.0001f));
        Assert.That(MatchFeed.ThrowApproachDistance(3f, 3f, 0f), Is.EqualTo(3f));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void BootBrakesOnReversalWithoutSlowingNormalForwardTravel(int fps)
    {
        float dt = 1f / fps;
        var swing = Vector3.forward * 11f;
        Assert.That(FootballerVisual.BootStepSpeed(swing, -swing) * dt, Is.LessThan(7f * dt));
        Assert.That(FootballerVisual.BootStepSpeed(swing, swing), Is.EqualTo(11f));
        Assert.That(FootballerVisual.BootStepSpeed(swing, Vector3.zero), Is.Zero);
        Assert.That(FootballerVisual.BootStepSpeed(swing, swing, .015f) * dt, Is.LessThan(.05f));
        Assert.That(FootballerVisual.BootStepSpeed(swing, swing, .10f), Is.EqualTo(11f));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void ARunnerBrakesBeforeReversingIntoAnotherSprint(int fps)
    {
        var incoming = Vector3.right * 7f;
        var outgoing = Vector3.left * 11f;
        Vector3 Position(float time) => (time < 0f ? incoming : outgoing) * time +
            MatchFeed.FormationBrake(incoming, outgoing, time);
        float dt = 1f / fps;
        var approach = (Position(0f) - Position(-dt)) * fps;
        var departure = (Position(dt) - Position(0f)) * fps;
        Assert.That((departure - approach).magnitude, Is.LessThan(4f));
        Assert.That(Position(-.1f), Is.EqualTo(-.1f * incoming));
        Assert.That(Position(.1f), Is.EqualTo(.1f * outgoing));
    }

    [TestCase(30)]
    [TestCase(60)]
    public void FormationReturnBrakesAcrossTheReversalWithoutMovingTheEndpoints(int fps)
    {
        var incoming = Vector3.right * 10f;
        var outgoing = Vector3.left * 2f;
        Vector3 Position(float t) => (t < 0f ? incoming : outgoing) * t +
            MatchFeed.FormationBrake(incoming, outgoing, t);
        Assert.That(Position(-.1f), Is.EqualTo(-.1f * incoming));
        Assert.That(Position(.1f), Is.EqualTo(.1f * outgoing));
        float speed = incoming.x;
        for (int i = -fps / 10 + 1; i <= fps / 10; i++)
        {
            var next = (Position((float)i / fps) - Position((i - 1f) / fps)).x * fps;
            Assert.That(next, Is.InRange(speed - 2.01f, speed));
            speed = next;
        }
        Assert.That(MatchFeed.FormationBrake(incoming, -outgoing, 0f), Is.EqualTo(Vector3.zero));
        Assert.That(MatchFeed.FormationBrake(incoming * .4f, outgoing, 0f), Is.EqualTo(Vector3.zero));
    }
}
