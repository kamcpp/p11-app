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
}
