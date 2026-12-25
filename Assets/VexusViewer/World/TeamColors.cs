using UnityEngine;

namespace Vexus.Viewer.World
{
    /// <summary>The two sides' colors in a match (kam, 2026-12-20: "every group has two colors ... it will be used in
    /// the game instead of blue and red, in the scoreboard, in the last owner card, the circles under the players.
    /// main oclor is chosen by default however when the home and away teams have the same color, the away team uses
    /// the second color. both tactical and stadium viewer must be updated for these colors"): each side its team's
    /// main color, the away side its second when the two main ones are too close to tell apart; the viewer's own
    /// colors until a match names its teams'.</summary>
    public static class TeamColors
    {
        public static readonly Color DefaultHome = new Color(.20f, .77f, .63f), DefaultAway = new Color(.97f, .41f, .31f);

        /// <summary>The sides' colors as the panels draw them (readable on their dark ground).</summary>
        public static Color Home = DefaultHome, Away = DefaultAway;

        /// <summary>Two colors nearer than this in red, green and blue (0 to 1 each) are too close to tell apart (the
        /// Tactical view's 120 of 255).</summary>
        public const float TooClose = 120f / 255f;

        /// <summary>The away side's colors, main then second, as it plays: its own, or swapped when its main color
        /// is too close to the home side's (and it names a second).</summary>
        public static (Color main, Color second, bool swapped) Away_(Color homeMain, Color awayMain, Color awaySecond) =>
            Distance(homeMain, awayMain) < TooClose ? (awaySecond, awayMain, true) : (awayMain, awaySecond, false);

        public static float Distance(Color a, Color b) =>
            Mathf.Sqrt((a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b));

        /// <summary>A color light enough to read on a dark ground.</summary>
        public static Color Readable(Color c)
        {
            float luminance = .2126f * c.r + .7152f * c.g + .0722f * c.b;
            return luminance < .35f ? Color.Lerp(c, Color.white, .5f) : c;
        }

        /// <summary>The sides' colors set from a match's two main colors (the away one as it plays); none known,
        /// the viewer's own.</summary>
        public static void Set(Color? homeMain, Color? awayMain)
        {
            Home = homeMain.HasValue ? Readable(homeMain.Value) : DefaultHome;
            Away = awayMain.HasValue ? Readable(awayMain.Value) : DefaultAway;
        }
    }
}
