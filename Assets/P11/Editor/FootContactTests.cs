using NUnit.Framework;
using UnityEngine;

public class FootContactTests
{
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
}
