using NUnit.Framework;
using UnityEngine;
using Vexus.Viewer.World;

namespace Vexus.Viewer.Tests
{
    public class TeamColorsTests
    {
        [Test]
        public void the_away_side_plays_in_its_second_color_when_the_two_main_colors_are_too_close()
        {
            // (kam, 2026-12-20: "when the home and away teams have the same color, the away team uses the second color")
            Color red1 = new Color32(0xC8, 0x10, 0x2E, 255), red2 = new Color32(0xB3, 0x12, 0x2F, 255);
            Color blue = new Color32(0x2F, 0x9B, 0xD8, 255), dark = new Color32(0x11, 0x11, 0x11, 255);
            var clash = TeamColors.Away_(red1, red2, dark);
            Assert.IsTrue(clash.swapped);
            Assert.AreEqual(dark, clash.main);
            var apart = TeamColors.Away_(red1, blue, dark);
            Assert.IsFalse(apart.swapped);
            Assert.AreEqual(blue, apart.main);
            // the panels' colors: readable on dark, the viewer's own until a match names its teams'
            TeamColors.Set(new Color32(0x0B, 0x2D, 0x6B, 255), blue);
            Assert.Greater(TeamColors.Home.g, ((Color)new Color32(0x0B, 0x2D, 0x6B, 255)).g);
            TeamColors.Set(null, null);
            Assert.AreEqual(TeamColors.DefaultHome, TeamColors.Home);
        }
    }
}
