// Monitoring read from the frames and laid out as the panel's rows (P11 todo 2.6, ADR-0447).
using System.Linq;
using NUnit.Framework;
using P11.Protocol;
using Pb = global::P11.Live.V1;

namespace P11.Tests
{
    public class MonitoringTests
    {
        static Pb.JevMonitoring Wire() => new Pb.JevMonitoring
        {
            Decisions = 1250, NotAsked = 50, Calls = 1200, Answered = 1000, Waiting = 10, Used = 800, Late = 100, Refused = 20,
            Outdated = 70, Gone = 10, Unreplied = 90, Unreachable = 1, TooMany = 60, Overloaded = 20, KeyRefused = 2, BadRequest = 3,
            Unreadable = 14, InputTokens = 1700000, PriceNanodollars = 35700000, UnusedNanodollars = 7140000,
            ExpectedNanodollars = 71400000, TookMeanMs = 170, TookMedianMs = 160, TookP95Ms = 230, TookMostMs = 1640,
        };

        static string Figure(SideMonitoring m, string group, string label) =>
            MonitoringRows.Of(m).Single(g => g.group == group).rows.Single(r => r.label == label).figure;

        [Test]
        public void EveryCallsOutcomeAndItsPriceAreShown()
        {
            var frame = Frames.From(new Pb.WorldFrame { AwayMonitoring = Wire() });
            Assert.IsNull(frame.HomeMonitoring, "none carried: none shown");
            var m = frame.AwayMonitoring;
            Assert.AreEqual("1,200", Figure(m, "Decision requests", "Made"));
            Assert.AreEqual("1,000 (83.3%)", Figure(m, "Decision requests", "Answered"));
            Assert.AreEqual("800 (64%)", Figure(m, "Decisions", "From requests"));
            Assert.AreEqual("450 (36%)", Figure(m, "Decisions", "Other decisions"));
            Assert.AreEqual("190 (15.8%)", Figure(m, "Missed", "All"));
            Assert.AreEqual("100 (8.3%)", Figure(m, "Errors", "All"));
            Assert.AreEqual("200 (20%)", Figure(m, "Answers not used", "All"), "kam's ratio of answers dropped");
            Assert.AreEqual("230 ms", Figure(m, "Answer time", "95 of 100 within"));
            Assert.AreEqual("$0.0357", Figure(m, "Price", "Cost so far"));
            Assert.AreEqual("$0.000036", Figure(m, "Price", "Per answered call"));
            Assert.AreEqual("$0.000045", Figure(m, "Price", "Per decision used"));
            Assert.AreEqual("$0.0071 (20%)", Figure(m, "Price", "On answers not used"));
            Assert.AreEqual("$0.0714", Figure(m, "Price", "Expected for the Match"));
        }

        [Test]
        public void BeforeTheFirstAnswerNothingIsDivided()
        {
            var m = new SideMonitoring { Decisions = 1, Calls = 1, Waiting = 1 };
            Assert.AreEqual("–", Figure(m, "Price", "Per answered call"));
            Assert.AreEqual("–", Figure(m, "Answer time", "Average"));
            Assert.AreEqual("0", Figure(m, "Answers not used", "All"));
        }

        [Test]
        public void AnOldMatchShowsItsTotalsAsTheWholeMatchs()
        {
            var wire = Wire();
            wire.WholeMatch = true;
            var m = Frames.From(new Pb.WorldFrame { HomeMonitoring = wire }).HomeMonitoring;
            Assert.AreEqual("1,200", Figure(m, "Decision requests, the whole Match", "Made"));
            Assert.AreEqual("$0.0357", Figure(m, "Price", "Cost"));
            var labels = MonitoringRows.Of(m).SelectMany(g => g.rows).Select(r => r.label).ToList();
            CollectionAssert.DoesNotContain(labels, "Waiting now");
            CollectionAssert.DoesNotContain(labels, "Expected for the Match");
        }

        [Test]
        public void ItsPlayersTextsComeWithIt()
        {
            var wire = Wire();
            wire.Texts.Add(new Pb.PlayerText { PlayerId = "p", Text = "Shoot", Lasts = Pb.TextLasts.Permanent });
            var told = Frames.From(new Pb.WorldFrame { HomeMonitoring = wire }).HomeMonitoring.Texts.Single();
            Assert.AreEqual(("p", "Shoot", TextLasts.Permanent), (told.PlayerId, told.Text, told.Lasts));
            foreach (Pb.TextLasts lasts in System.Enum.GetValues(typeof(Pb.TextLasts)))
                Assert.AreEqual(lasts.ToString(), ((TextLasts)(int)lasts).ToString(), "numbered alike");
        }
    }
}
