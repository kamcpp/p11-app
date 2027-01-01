// The Monitoring panel's rows (P11 todo 2.6, ADR-0447): what became of a side's calls to Jev, and what they cost.
using System.Collections.Generic;
using System.Globalization;

namespace P11.Protocol
{
    public static class MonitoringRows
    {
        const double Dollar = 1e9;

        /// <summary>The groups of rows, each row a label and its figure.</summary>
        public static List<(string group, List<(string label, string figure)> rows)> Of(SideMonitoring m)
        {
            string Number(long n) => n.ToString("#,0", CultureInfo.InvariantCulture);
            // a number, and its share of `of` where there is any
            string Share(long n, long of) =>
                of <= 0 ? Number(n) : $"{Number(n)} ({(100.0 * n / of).ToString("0.#", CultureInfo.InvariantCulture)}%)";
            string Time(int ms) => m.Answered == 0 ? "–" : $"{Number(ms)} ms";
            string Cost(double nanodollars, string digits) => "$" + (nanodollars / Dollar).ToString(digits, CultureInfo.InvariantCulture);
            string Each(long of) => of <= 0 ? "–" : Cost((double)m.PriceNanodollars / of, "0.000000");
            long missed = m.Late + m.Unreplied;
            long errors = m.TooMany + m.Overloaded + m.Unreachable + m.KeyRefused + m.BadRequest + m.Unreadable;
            long notPossible = m.Refused + m.Outdated + m.Gone;

            var calls = new List<(string, string)>
            {
                ("Made", Number(m.Calls)),
                ("Answered", Share(m.Answered, m.Calls)),
            };
            if (!m.WholeMatch) calls.Add(("Waiting now", Number(m.Waiting)));
            // the totals of an old Match know its calls alone, not every Decision
            var decisions = new List<(string, string)>();
            if (!m.WholeMatch) decisions.Add(("All", Number(m.Decisions)));
            decisions.Add(("From requests", Share(m.Used, m.Decisions)));
            decisions.Add(("Other decisions", Share(m.Decisions - m.Used, m.Decisions)));
            if (!m.WholeMatch) decisions.Add(("No request", Share(m.NotAsked, m.Decisions)));
            var price = new List<(string, string)>
            {
                ("Input tokens", Number(m.InputTokens)),
                (m.WholeMatch ? "Cost" : "Cost so far", Cost(m.PriceNanodollars, "0.0000")),
                ("Per answered call", Each(m.Answered)),
                ("Per decision used", Each(m.Used)),
                ("On answers not used", Cost(m.UnusedNanodollars, "0.0000") +
                    (m.PriceNanodollars == 0 ? "" : $" ({(100.0 * m.UnusedNanodollars / m.PriceNanodollars).ToString("0.#", CultureInfo.InvariantCulture)}%)")),
                ("Calls of unknown price", Number(m.Calls - m.Answered - m.Waiting)),
            };
            if (!m.WholeMatch) price.Add(("Expected for the Match", Cost(m.ExpectedNanodollars, "0.0000")));
            return new List<(string, List<(string, string)>)>
            {
                (m.WholeMatch ? "Decision requests, the whole Match" : "Decision requests", calls),
                // right after the calls: how many, and how much (kam)
                ("Price", price),
                ("Decisions", decisions),
                ("Missed", new List<(string, string)>
                {
                    ("All", Share(missed, m.Calls)),
                    ("Answered after 1.5 s", Number(m.Late)),
                    ("Never replied", Number(m.Unreplied)),
                }),
                ("Errors", new List<(string, string)>
                {
                    ("All", Share(errors, m.Calls)),
                    ("Too many requests", Number(m.TooMany)),
                    ("Service overloaded", Number(m.Overloaded)),
                    ("Service unreachable", Number(m.Unreachable)),
                    ("Key refused", Number(m.KeyRefused)),
                    ("Wrong request", Number(m.BadRequest)),
                    ("Unreadable reply", Number(m.Unreadable)),
                }),
                ("Answers not used", new List<(string, string)>
                {
                    // those too late among them: kam's ratio of Jev's answers dropped
                    ("All", Share(m.Late + notPossible, m.Answered)),
                    ("Too late", Number(m.Late)),
                    ("Not possible for the Player", Number(m.Refused)),
                    ("No longer possible", Number(m.Outdated)),
                    ("Player off the Pitch", Number(m.Gone)),
                }),
                ("Answer time", new List<(string, string)>
                {
                    ("Average", Time(m.TookMeanMs)),
                    ("Middle", Time(m.TookMedianMs)),
                    ("95 of 100 within", Time(m.TookP95Ms)),
                    ("Slowest", Time(m.TookMostMs)),
                }),
            };
        }
    }
}
