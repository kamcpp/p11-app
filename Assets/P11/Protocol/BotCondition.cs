// The Bot's mean Condition in the "Play a Bot now" dialog (P11 todo 1.5.62, ADR-0376; kam: "user sees a textbox with
// default mean condition of its own team, and it canchange it between the allowed values (10%-100%)").
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace P11.Protocol
{
    public static class BotCondition
    {
        /// <summary>The mean Condition of a Team's Players (strings of billionths), a whole percent: the dialog's default
        /// (100 for none).</summary>
        public static int MeanPercent(IEnumerable<string> conditions)
        {
            var all = conditions.Select(c => long.TryParse(c, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n / 1e9 : 1.0).ToList();
            return all.Count == 0 ? 100 : (int)Math.Round(all.Average() * 100, MidpointRounding.AwayFromZero);
        }

        /// <summary>The Bot's mean Condition typed, as billionths (ADR-0367): a whole percent from 10 to 100 (a "%"
        /// allowed); null for anything else.</summary>
        public static string Of(string typed)
        {
            var text = (typed ?? "").Trim();
            if (text.EndsWith("%", StringComparison.Ordinal)) text = text.Substring(0, text.Length - 1).TrimEnd();
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 10 || n > 100) return null;
            return (n * 10_000_000L).ToString(CultureInfo.InvariantCulture);
        }
    }
}
