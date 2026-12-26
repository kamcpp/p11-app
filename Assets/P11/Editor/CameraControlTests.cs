// The watcher's camera in the Stadium Viewer (todo 1.5.34): the wheel the other way round, and the camera never below
// the seats it is moved over.
using NUnit.Framework;
using UnityEngine;

public class CameraControlTests
{
    [Test]
    public void TheWheelUpZoomsOutAndDownZoomsIn()
    {
        // (kam: "the mouse wheel zoom in and zoom out must be reversed"): the framing's zoom above 1 is farther
        var go = new GameObject("presentation");
        try
        {
            var p = go.AddComponent<MatchPresentation>();
            p.Zoom(1f);
            Assert.Greater(p.ZoomTarget, 1f, "a notch up: farther");
            p.ResetZoom();
            p.Zoom(-1f);
            Assert.Less(p.ZoomTarget, 1f, "a notch down: nearer");
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void TheSeatsRiseFromTheStandsFrontWallToTheirTop()
    {
        // (kam: "do not let the camera go below the supporter seats"): nothing on the pitch's side of the front wall,
        // higher row by row going out, never above the stand's top
        const float length = 105f, width = 68f;
        Assert.AreEqual(0f, StadiumBowl.SeatHeight(length, width, false, 0f, 0f), "the centre spot");
        Assert.AreEqual(0f, StadiumBowl.SeatHeight(length, width, false, 60f, 0f), "behind the goal line, before the wall");
        float front = StadiumBowl.SeatHeight(length, width, false, 0f, width * .5f + 7.5f);
        float back = StadiumBowl.SeatHeight(length, width, false, 0f, width * .5f + 25f);
        float top = StadiumBowl.SeatHeight(length, width, false, 0f, width * .5f + 80f);
        Assert.Greater(front, 1f, "the first row, above the pitch");
        Assert.Greater(back, front, "farther out, higher");
        Assert.GreaterOrEqual(top, back, "the stand's top behind its last row");
        Assert.AreEqual(top, StadiumBowl.SeatHeight(length, width, false, 0f, width * .5f + 200f), "no higher beyond it");
    }
}
