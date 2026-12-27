// The Match Statistics read from the frames and laid out as the panel's rows (P11 todo 1.5.36).
using System.Linq;
using NUnit.Framework;
using P11.Protocol;
using Pb = global::P11.Live.V1;

namespace P11.Tests
{
    public class StatisticsTests
    {
        [Test]
        public void TheStatisticsAreReadAndLaidOutAsTheWebViewersRows()
        {
            var wire = new Pb.WorldFrame
            {
                Stats = new Pb.MatchStats
                {
                    Home = new Pb.SideStats { ControlSeconds = 60, Shots = 8, UsableChances = 2, Passes = 100, PassesCompleted = 80, DistanceMeters = 30500 },
                    Away = new Pb.SideStats { ControlSeconds = 40, Shots = 2, Passes = 50, PassesCompleted = 30, Saves = 2 },
                },
            };
            var m = Frames.From(wire);
            var rows = StatRows.Of(m.HomeStats, m.AwayStats).ToDictionary(r => r.label);
            Assert.AreEqual(("60%", "40%", .6f), (rows["Possession"].home, rows["Possession"].away, rows["Possession"].share));
            Assert.AreEqual(("80/100 (80%)", "30/50 (60%)"), (rows["Passes completed"].home, rows["Passes completed"].away));
            Assert.AreEqual(("2", "0"), (rows["Usable chances"].home, rows["Usable chances"].away), "P11 ADR-0375");
            Assert.AreEqual(("0", "2", 0f), (rows["Saves"].home, rows["Saves"].away, rows["Saves"].share));
            Assert.AreEqual((.5f, "30.5"), (rows["Red cards"].share, rows["Distance (km)"].home));
            Assert.IsNull(Frames.From(new Pb.WorldFrame()).HomeStats, "none carried: none shown");
        }
    }
}
