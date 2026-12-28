// Where the notifications list opens (P11 todo 1.5.78): never cut by the window's right edge.
using NUnit.Framework;
using P11.Protocol;

namespace P11.Tests
{
    public class MenuPlaceTests
    {
        [Test]
        public void TheListEndsAtTheBellAndNeverPastTheWindow()
        {
            // the bell's right edge at 700 in an 800 window: the list's right edge at the bell's
            Assert.AreEqual(320f, MenuPlace.Left(700, 380, 800));
            // a bell by the window's edge: kept 8 inside it
            Assert.AreEqual(800f - 380f - 8f, MenuPlace.Left(795, 380, 800));
            // a window narrower than the list: from its left margin
            Assert.AreEqual(8f, MenuPlace.Left(300, 380, 360));
        }
    }
}
