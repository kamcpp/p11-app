using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Vexus.Viewer.World
{
    /// <summary>One ad's creative as the plane serves it: its image (a file beside the catalog),
    /// a video too for some, the line of the platform's it is (`House`), the arena whose name it
    /// shows (`Arena`).</summary>
    public sealed class AdCreative
    {
        public string Brand, Image, Video, Arena;
        public bool House;
        /// <summary>How many adjacent spots it takes at once (kam, 2026-12-20: "one add to N spot, N is set per ad
        /// entry. by default it is 3"; adsvc's `spots`).</summary>
        public int Spots = AdRotation.DefaultSpots;
    }

    /// <summary>The ad spots' creatives served by the plane (v6 Phase 5; kam, 2026-12-10: "consider
    /// each ad spot a full fledged LED display, use real images and videos even"; "Served by the
    /// plane (Recommended)", "1536×256 per ad (Recommended)", "A few at once (Recommended)"):
    /// `/stadium/ads/catalog.json`, made by scripts/ad-creatives.swift; each of the rotation's
    /// entries (a brand of `PerimeterAds.json`, a line of the platform's) matched to its creative
    /// by name.</summary>
    public sealed class AdCatalog
    {
        /// <summary>An ad's size on its board (texels).</summary>
        public const int Width = 1536, Height = 256;
        /// <summary>Clips playing at once at most (kam: "A few at once (Recommended)").</summary>
        public const int VideosAtOnce = 4;

        public int RotateMs = 10000, FadeMs = 1000;
        public readonly List<AdCreative> List = new List<AdCreative>();

        /// <summary>The catalog's document, or null when it is none.</summary>
        public static AdCatalog Parse(string json)
        {
            JObject d;
            try { d = JObject.Parse(json); } catch { return null; }
            var c = new AdCatalog
            {
                RotateMs = (int?)d["rotate_ms"] ?? 10000,
                FadeMs = (int?)d["fade_ms"] ?? 1000,
            };
            foreach (var e in d["list"] as JArray ?? new JArray())
            {
                var image = (string)e["image"];
                if (string.IsNullOrEmpty(image) || !Plain(image)) continue;
                var video = (string)e["video"];
                c.List.Add(new AdCreative
                {
                    Brand = (string)e["brand"] ?? "",
                    Image = image,
                    Video = !string.IsNullOrEmpty(video) && Plain(video) ? video : null,
                    House = (bool?)e["house"] ?? false,
                    Arena = (string)e["arena"],
                    Spots = System.Math.Max(1, (int?)e["spots"] ?? AdRotation.DefaultSpots),
                });
            }
            return c.List.Count == 0 ? null : c;
        }

        // (a file beside the catalog: no path, no scheme, no way up)
        static bool Plain(string file) =>
            file.IndexOf('/') < 0 && file.IndexOf('\\') < 0 && file.IndexOf(':') < 0 && !file.StartsWith(".");

        /// <summary>The creative of a brand of the rotation, or null.</summary>
        public AdCreative Brand(string brand)
        {
            foreach (var a in List)
                if (!a.House && string.Equals(a.Brand, brand, StringComparison.OrdinalIgnoreCase)) return a;
            return null;
        }

        /// <summary>The creative of a line of the platform's; the ground's own name, the arena's
        /// (`arena` the name the platform gives it), falls back to the platform's first line when
        /// the plane has no creative for that arena.</summary>
        public AdCreative House(string words, string arena = null)
        {
            foreach (var a in List)
                if (a.House && string.Equals(a.Brand, "house:" + words, StringComparison.OrdinalIgnoreCase)) return a;
            if (arena != null && string.Equals(words, arena, StringComparison.OrdinalIgnoreCase))
                foreach (var a in List)
                    if (a.House && a.Arena == null) return a;
            return null;
        }

        /// <summary>Which of the spots on show play their clip: one clip feeds every spot that shows
        /// it, at most `max` clips at once, the first spots' first; the others show their image.</summary>
        public static bool[] VideoSlots(AdCreative[] onShow, int max = VideosAtOnce)
        {
            var slots = new bool[onShow.Length];
            SelectVideos(onShow, slots, new HashSet<string>(), max);
            return slots;
        }

        /// <summary>Reuse the viewer's slot flags and selected clip set across frames.</summary>
        public static void SelectVideos(AdCreative[] onShow, bool[] slots, HashSet<string> playing, int max = VideosAtOnce)
        {
            playing.Clear();
            for (int i = 0; i < onShow.Length; i++)
            {
                var v = onShow[i]?.Video;
                slots[i] = v != null && (playing.Count < max || playing.Contains(v));
                if (slots[i]) playing.Add(v);
            }
        }
    }
}
