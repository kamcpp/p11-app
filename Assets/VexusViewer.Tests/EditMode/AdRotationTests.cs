// The Stadium Viewer's pitch-side ads (v6 Phase 4; kam, 2026-12-09: "the movements and change must
// be realistic"; "1/3 of the banners, rest should be ads").
using System.Linq;
using NUnit.Framework;
using Vexus.Viewer.World;

namespace Vexus.Viewer.Tests
{
    public class AdRotationTests
    {
        // the boards start on the list in order; one strip changes a step, in turn, the others
        // untouched; a change fades over its first second or slides by one with one new ad; the
        // same moment gives the same boards (a replay shows what the match showed)
        [Test]
        public void one_strip_changes_at_a_time_by_a_fade_or_a_slide_the_same_in_a_replay()
        {
            var start = AdRotation.At(4, 3, 45, 5_000, 10_000, 1_000);
            CollectionAssert.AreEqual(Enumerable.Range(0, 12).ToArray(), start.Select(s => s.Entry).ToArray());
            Assert.IsTrue(start.All(s => s.Blend == 1f && s.Previous < 0));
            var changing = AdRotation.At(4, 3, 45, 10_500, 10_000, 1_000);
            for (int i = 3; i < 12; i++) Assert.AreEqual(i, changing[i].Entry, "only the first strip changes");
            Assert.IsTrue(changing.Take(3).All(s => s.Blend == .5f && s.Previous >= 0), "half way through its change");
            if (changing[0].Slide != 0)
            {
                // a slide: the strip's ads moved by one, one new ad at the end it came from
                var old = new[] { 0, 1, 2 };
                var now = changing.Take(3).Select(s => s.Entry).ToArray();
                Assert.AreEqual(2, now.Intersect(old).Count(), "two of three stay, moved");
            }
            var done = AdRotation.At(4, 3, 45, 12_000, 10_000, 1_000);
            Assert.IsTrue(done.All(s => s.Blend == 1f && s.Previous < 0), "the change done: nothing more to draw of the one before");
            var later = AdRotation.At(4, 3, 45, 75_400, 10_000, 1_000);
            var again = AdRotation.At(4, 3, 45, 75_400, 10_000, 1_000);
            CollectionAssert.AreEqual(later.Select(s => s.Entry).ToArray(), again.Select(s => s.Entry).ToArray());
            Assert.AreEqual(12, later.Select(s => s.Entry).Distinct().Count(), "no ad twice at once");
        }

        // a third of the entries are the house's lines, in turn, two ads between each
        [Test]
        public void the_house_lines_are_a_third_of_the_entries()
        {
            var e = AdRotation.Entries(30, 4);
            Assert.AreEqual(45, e.Count);
            Assert.AreEqual(15, e.Count(x => x.house));
            Assert.IsTrue(e[2].house && e[5].house && !e[0].house && !e[1].house);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 0 }, e.Where(x => x.house).Take(5).Select(x => x.index).ToArray());
        }
    
        // three bands share the ads, each at its own pace and starting further along them (kam,
        // 2026-12-10: "the 3 band share the same ads with different timings and show time")
        [Test]
        public void three_bands_share_the_ads_each_at_its_own_pace()
        {
            int[] pace = { 10000, 15000, 20000 };
            var start = AdRotation.Bands(4, 2, 45, 0, pace, 1000);
            Assert.AreEqual(24, start.Length);
            for (int i = 0; i < 8; i++)
            {
                Assert.AreNotEqual(start[i].Entry, start[8 + i].Entry, "the supporters' band starts on other ads");
                Assert.AreNotEqual(start[i].Entry, start[16 + i].Entry, "the VIP band too");
            }
            // at 11.5 s the pitch's band has changed once and the VIP's not yet
            var later = AdRotation.Bands(4, 2, 45, 11500, pace, 1000);
            bool pitchChanged = false, vipChanged = false;
            for (int i = 0; i < 8; i++) pitchChanged |= later[i].Entry != start[i].Entry;
            for (int i = 16; i < 24; i++) vipChanged |= later[i].Entry != start[i].Entry;
            Assert.IsTrue(pitchChanged);
            Assert.IsFalse(vipChanged);
            for (int i = 0; i < 24; i++) Assert.Less(later[i].Entry, 45);
        }

        [Test]
        public void one_ad_takes_its_adjacent_spots_three_by_default_and_the_band_moves_on_by_an_ad()
        {
            // (kam, 2026-12-20: "we show the same add on 3 spots adjacent to each other ... N is set per ad entry")
            int[] spans = { 3, 3, 2, 3 };
            var start = AdRotation.Runs(8, spans, 0, 0, 10000, 1000);
            CollectionAssert.AreEqual(new[] { 0, 0, 0, 1, 1, 1, 2, 2 }, System.Array.ConvertAll(start, x => x.Entry));
            // the next rotation: one entry on, fading across, the same in a replay
            var changing = AdRotation.Runs(8, spans, 0, 10500, 10000, 1000);
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 2, 2, 3, 3, 3 }, System.Array.ConvertAll(changing, x => x.Entry));
            Assert.AreEqual(0.5f, changing[0].Blend, 1e-4);
            Assert.AreEqual(0, changing[0].Previous);
            var again = AdRotation.Runs(8, spans, 0, 10500, 10000, 1000);
            for (int i = 0; i < 8; i++) Assert.AreEqual(changing[i].Entry, again[i].Entry);
            // the bands with no spans named: three spots an ad
            var bands = AdRotation.Bands(4, 2, 45, 0, new[] { 10000, 15000, 20000 }, 1000);
            Assert.AreEqual(bands[0].Entry, bands[1].Entry);
            Assert.AreEqual(bands[1].Entry, bands[2].Entry);
            Assert.AreNotEqual(bands[2].Entry, bands[3].Entry);
        }

        [Test]
        public void reused_bands_clear_old_transitions_on_seek_and_catalog_change()
        {
            var slots = new AdRotation.Slot[8];
            int[] pace = { 10000, 15000 };
            int[] spans = { 1, 3, 2 };
            AdRotation.FillBands(slots, 2, 2, 3, 10500, pace, 1000, spans: spans);
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 2, 2, 2, 0, 1 }, slots.Select(s => s.Entry));
            CollectionAssert.AreEqual(new[] { 0, -1, -1, 1, -1, -1, -1, -1 }, slots.Select(s => s.Previous));
            CollectionAssert.AreEqual(new[] { .5f, 1f, 1f, .5f, 1f, 1f, 1f, 1f }, slots.Select(s => s.Blend));

            AdRotation.FillBands(slots, 2, 2, 4, 0, pace, 1000, spans: spans);
            CollectionAssert.AreEqual(new[] { 0, 0, 0, 1, 2, 2, 2, 3 }, slots.Select(s => s.Entry));
            Assert.IsTrue(slots.All(s => s.Previous == -1 && s.Blend == 1f && s.Slide == 0));
            AdRotation.FillBands(slots, 2, 2, 0, 0, pace, 1000);
            CollectionAssert.AreEqual(new AdRotation.Slot[8], slots);
        }
    }
}
