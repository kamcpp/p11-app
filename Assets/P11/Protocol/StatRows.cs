// The Match Statistics panel's rows (P11 todo 1.5.36), the web viewer's: each side's figure and the home side's share.
using System;
using System.Collections.Generic;

namespace P11.Protocol
{
    public static class StatRows
    {
        static float Share(float home, float away) => home + away <= 0 ? .5f : home / (home + away);

        /// <summary>The rows of two sides' statistics: label, home's figure, away's, home's share of the two.</summary>
        public static List<(string label, string home, string away, float share)> Of(SideStats h, SideStats a)
        {
            float possession = Share(h.ControlSeconds, a.ControlSeconds);
            string Percent(float s) => $"{Math.Round(s * 100)}%";
            string Passes(SideStats x) =>
                $"{x.PassesCompleted}/{x.Passes}" + (x.Passes == 0 ? "" : $" ({Math.Round(x.PassesCompleted * 100f / x.Passes)}%)");
            (string, string, string, float) Count(string label, int home, int away) => (label, $"{home}", $"{away}", Share(home, away));
            string Whole(float v) => Math.Round(v).ToString("0");
            return new List<(string, string, string, float)>
            {
                ("Possession", Percent(possession), Percent(1 - possession), possession),
                Count("Shots", h.Shots, a.Shots),
                Count("On target", h.OnTarget, a.OnTarget),
                Count("Usable chances", h.UsableChances, a.UsableChances),
                ("Passes completed", Passes(h), Passes(a), Share(h.PassesCompleted, a.PassesCompleted)),
                Count("Passes intercepted", h.PassesIntercepted, a.PassesIntercepted),
                Count("Passes dead", h.PassesDead, a.PassesDead),
                ("Tackles won", $"{h.TacklesWon}/{h.Tackles}", $"{a.TacklesWon}/{a.Tackles}", Share(h.TacklesWon, a.TacklesWon)),
                Count("Saves", h.Saves, a.Saves),
                Count("Corners", h.Corners, a.Corners),
                Count("Fouls", h.Fouls, a.Fouls),
                Count("Yellow cards", h.YellowCards, a.YellowCards),
                Count("Red cards", h.RedCards, a.RedCards),
                Count("Offsides", h.Offsides, a.Offsides),
                Count("Violations", h.Violations, a.Violations),
                ("Seconds in control", Whole(h.ControlSeconds), Whole(a.ControlSeconds), Share(h.ControlSeconds, a.ControlSeconds)),
                ("Progress (m)", Whole(h.ProgressMeters), Whole(a.ProgressMeters), Share(Math.Max(0, h.ProgressMeters), Math.Max(0, a.ProgressMeters))),
                ("Distance (km)", (h.DistanceMeters / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                    (a.DistanceMeters / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), Share(h.DistanceMeters, a.DistanceMeters)),
            };
        }
    }
}
