// The ad spots' creatives served by the plane (v6 Phase 5; kam, 2026-12-10: "consider each ad spot
// a full fledged LED display, use real images and videos even"; "Served by the plane
// (Recommended)", "A few at once (Recommended)").
using NUnit.Framework;
using Vexus.Viewer.World;

namespace Vexus.Viewer.Tests
{
    public class AdCatalogTests
    {
        const string Served = @"{""rotate_ms"": 8000, ""fade_ms"": 900, ""list"": [
            {""brand"": ""house:PROMPT 11"", ""image"": ""house-prompt-11.png"", ""house"": true},
            {""brand"": ""house:ELEVEN PARK"", ""image"": ""house-eleven-park.png"", ""house"": true, ""arena"": ""ELEVEN PARK""},
            {""brand"": ""FIZZORA"", ""image"": ""ad-fizzora.png"", ""video"": ""ad-fizzora.mp4""},
            {""brand"": ""NORDBANK"", ""image"": ""ad-nordbank.png""},
            {""brand"": ""SNEAKY"", ""image"": ""../../etc/passwd""},
            {""brand"": ""FAR"", ""image"": ""https://elsewhere.example/x.png""}
        ]}";

        // the rotation's entries find their creatives by name; a file only beside the catalog
        [Test]
        public void each_ad_of_the_rotation_finds_its_creative_beside_the_catalog()
        {
            var c = AdCatalog.Parse(Served);
            Assert.AreEqual(8000, c.RotateMs);
            Assert.AreEqual(900, c.FadeMs);
            Assert.AreEqual(4, c.List.Count, "no path, no other site");
            Assert.AreEqual("ad-fizzora.mp4", c.Brand("Fizzora").Video);
            Assert.IsNull(c.Brand("NORDBANK").Video);
            Assert.IsNull(c.Brand("SNEAKY"));
            Assert.AreEqual("house-prompt-11.png", c.House("PROMPT 11").Image);
            Assert.IsNull(c.Brand("PROMPT 11"), "a line of the platform's is not a brand");
            Assert.IsNull(AdCatalog.Parse("not json"));
            Assert.IsNull(AdCatalog.Parse(@"{""list"": []}"));
        }

        // the ground's own name: the arena's creative, else the platform's first line
        [Test]
        public void an_arena_without_its_creative_shows_the_platforms_first_line()
        {
            var c = AdCatalog.Parse(Served);
            Assert.AreEqual("house-eleven-park.png", c.House("ELEVEN PARK", "ELEVEN PARK").Image);
            Assert.AreEqual("house-prompt-11.png", c.House("NORTH FIELD", "NORTH FIELD").Image);
            Assert.IsNull(c.House("NORTH FIELD", "ELEVEN PARK"));
        }

        // one clip feeds every spot that shows it; at most four clips at once, the first spots' first
        [Test]
        public void a_few_clips_play_at_once_each_on_every_spot_that_shows_it()
        {
            AdCreative Clip(string v) => new AdCreative { Image = v + ".png", Video = v + ".mp4" };
            var a = Clip("a");
            var onShow = new[] { a, Clip("b"), new AdCreative { Image = "still.png" }, a, Clip("c"), Clip("d"), Clip("e"), a, null };
            var slots = AdCatalog.VideoSlots(onShow);
            CollectionAssert.AreEqual(new[] { true, true, false, true, true, true, false, true, false }, slots);
        }

        [Test]
        public void reused_video_slots_drop_old_clips_and_keep_repeated_spots_in_sync()
        {
            var a = new AdCreative { Video = "a" };
            var b = new AdCreative { Video = "b" };
            var slots = new bool[4];
            var playing = new System.Collections.Generic.HashSet<string>();
            AdCatalog.SelectVideos(new[] { a, b, a, a }, slots, playing, 1);
            CollectionAssert.AreEqual(new[] { true, false, true, true }, slots);
            CollectionAssert.AreEquivalent(new[] { "a" }, playing);
            AdCatalog.SelectVideos(new[] { null, b, a, new AdCreative() }, slots, playing, 1);
            CollectionAssert.AreEqual(new[] { false, true, false, false }, slots);
            CollectionAssert.AreEquivalent(new[] { "b" }, playing);
        }
    }
}
