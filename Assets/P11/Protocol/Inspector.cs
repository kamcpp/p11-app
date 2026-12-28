// A Player's inspector's words and its sight (P11 ADR-0343), the web viewer's: what it is doing, who it sees.
using System;
using System.Collections.Generic;
using System.Linq;

namespace P11.Protocol
{
    public static class Inspector
    {
        /// <summary>Half the sight cone, radians (the sim's 120 degrees), how far it sees in it and all round, m.</summary>
        public const float SightHalf = (float)(Math.PI / 3), SightRange = 40f, SightAround = 2f;

        /// <summary>Whether `me` sees the point (`x`, `y`) by the sim's sight: in its cone out to 40 m, or within 2 m.</summary>
        public static bool Sees(PlayerFrame me, float x, float y)
        {
            float dx = x - me.X, dy = y - me.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
            if (d <= SightAround) return true;
            if (d > SightRange) return false;
            double off = Math.Atan2(dy, dx) - me.Heading;
            return Math.Abs(Math.Atan2(Math.Sin(off), Math.Cos(off))) <= SightHalf;
        }

        /// <summary>The Players `me` sees now.</summary>
        public static List<PlayerFrame> SeenBy(MatchFrame f, PlayerFrame me) =>
            f.Players.Where(p => p.PlayerId != me.PlayerId && Sees(me, p.X, p.Y)).ToList();

        /// <summary>The Player inspected after a click on the pitch (P11 todo 1.5.59, kam: "when user clicks anywhere
        /// except the same player, the player info is closed"): with none open, the Player clicked (none for a miss);
        /// with one open, it stays only for a click on itself, any other click closing it as its close button does.</summary>
        public static string Next(string current, string clicked) =>
            current == null ? clicked : clicked == current ? current : null;

        /// <summary>What a Player is doing, in words.</summary>
        public static string Doing(string doing) => doing switch
        {
            "keep" => "keeping its place",
            "hold" => "holding a place",
            "run" => "running to a point",
            "chase" => "going for the ball",
            "wait" => "waiting",
            "kick" => "playing the ball",
            "catch" => "going for a catch",
            "shift" => "shifting with the ball",
            _ => "–",
        };
    }
}
