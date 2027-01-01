using System.Collections.Generic;

namespace Vexus.Viewer.World
{
    /// <summary>The pitch-side ads on show at a moment (v6 Phase 4; kam, 2026-12-09: "can we also
    /// include the random ads we have for the web viewer in futsal to make it more real? also the
    /// movements and change must be realistic"), the futsal web viewer's rule (`adsShown`,
    /// packages/match_view/lib/pitch.dart) carried over: the slots make strips; the strips change in
    /// turn, one every `rotateMs` of the match's simulated time; a change either brings in a whole
    /// new set (fading over `fadeMs`) or shifts the strip by one slot, one new ad coming in at its
    /// end (sliding), two changes in three a shift, from the change's own number. The same in a
    /// replay and a recording: the time is the World's.</summary>
    public static class AdRotation
    {
        /// <summary>How many adjacent spots an ad takes when its catalog entry names none (kam, 2026-12-20: "by
        /// default it is 3").</summary>
        public const int DefaultSpots = 3;

        /// <summary>A band's spots at a moment, one ad over its own number of adjacent spots (kam, 2026-12-20: "at
        /// any time, we show the same add on 3 spots adjacent to each other ... one add to N spot, N is set per ad
        /// entry"): the band filled from its first spot, entry after entry from `start`, each over its `spans`
        /// spots (the last cut at the band's end); every `rotateMs` of the match's time the band moves on by one
        /// entry, fading over `fadeMs`. The same in a replay and a recording: the time is the World's.</summary>
        public static Slot[] Runs(int spots, int[] spans, int start, long simMs, int rotateMs, int fadeMs)
        {
            var result = new Slot[spots];
            FillRuns(result, spans?.Length ?? 0, spans, start, simMs, rotateMs, fadeMs);
            return result;
        }

        static int Spots(int[] spans, int entry) => spans == null ? DefaultSpots : System.Math.Max(1, spans[entry]);

        static void FillRuns(System.Span<Slot> result, int entries, int[] spans, int start, long simMs, int rotateMs, int fadeMs)
        {
            if (entries == 0 || rotateMs <= 0)
            {
                result.Clear();
                return;
            }
            long step = simMs / rotateMs;
            long into = simMs - step * rotateMs;
            float blend = step == 0 || fadeMs <= 0 || into >= fadeMs ? 1f : (float)into / fadeMs;
            // Walk the two layouts in parallel. Each entry can cover a different number of slots.
            int now = (int)((start + step) % entries);
            int before = (now + entries - 1) % entries;
            int nextChange = 0, previousChange = 0;
            bool fading = step > 0 && blend < 1f;
            for (int i = 0; i < result.Length; i++)
            {
                if (i == nextChange)
                {
                    if (i > 0) now = (now + 1) % entries;
                    nextChange += Spots(spans, now);
                }
                if (fading && i == previousChange)
                {
                    if (i > 0) before = (before + 1) % entries;
                    previousChange += Spots(spans, before);
                }
                bool changed = fading && before != now;
                result[i] = new Slot { Entry = now, Previous = changed ? before : -1, Blend = changed ? blend : 1f };
            }
        }

        /// <summary>One slot: the entry shown, the one before while it changes (-1 none), how far the
        /// change has gone (1 done), and the slide (-1 left, 1 right, 0 a fade).</summary>
        public struct Slot
        {
            public int Entry, Previous;
            public float Blend;
            public int Slide;
        }

        public static Slot[] At(int strips, int stripSize, int entries, long simMs, int rotateMs, int fadeMs)
        {
            int slots = strips * stripSize;
            var result = new Slot[slots];
            if (slots == 0 || entries == 0 || rotateMs <= 0) return result;
            long slotNo = simMs / rotateMs;
            long into = simMs - slotNo * rotateMs;
            float blend = slotNo == 0 || fadeMs <= 0 || into >= fadeMs ? 1f : (float)into / fadeMs;
            var shown = new int[slots];
            for (int i = 0; i < slots; i++) shown[i] = i % entries;
            int cursor = slots % entries;
            int Fresh()
            {
                // the next entry not on show
                for (int n = 0; n < entries; n++)
                {
                    int c = cursor;
                    cursor = (cursor + 1) % entries;
                    if (System.Array.IndexOf(shown, c) < 0 || entries <= slots) return c;
                }
                return cursor;
            }
            var before = (int[])shown.Clone();
            int changed = -1, slide = 0;
            for (long step = 1; step <= slotNo; step++)
            {
                before = (int[])shown.Clone();
                int strip = (int)((step - 1) % strips);
                changed = strip;
                int first = strip * stripSize, last = first + stripSize - 1;
                ulong h = ((ulong)step * 2654435761UL) & 0xffffffffUL;
                if (stripSize > 1 && h % 3 != 0)
                {
                    slide = ((h >> 8) & 1) == 0 ? 1 : -1;
                    if (slide > 0)
                    {
                        for (int j = last; j > first; j--) shown[j] = shown[j - 1];
                        shown[first] = Fresh();
                    }
                    else
                    {
                        for (int j = first; j < last; j++) shown[j] = shown[j + 1];
                        shown[last] = Fresh();
                    }
                }
                else
                {
                    slide = 0;
                    for (int j = first; j <= last; j++) shown[j] = Fresh();
                }
            }
            for (int i = 0; i < slots; i++)
            {
                bool inChange = changed >= 0 && i / stripSize == changed;
                result[i] = new Slot
                {
                    Entry = shown[i],
                    Previous = inChange && blend < 1f ? before[i] : -1,
                    Blend = inChange ? blend : 1f,
                    Slide = inChange ? slide : 0,
                };
            }
            return result;
        }

        /// <summary>The ad bands' slots at a moment (kam, 2026-12-10: "the 3 band share the same ads
        /// with different timings and show time"; "so we have 3 bands of ad with the same height:
        /// pitch > supporters > vip"): each band its own rotation (`At`) over the same entries, at its
        /// own pace (`rotateMs`, one a band), started a set of slots further along the entries and
        /// its changes off the others' by `stagger`; the bands' slots one after the other.</summary>
        public static Slot[] Bands(int strips, int stripSize, int entries, long simMs, int[] rotateMs, int fadeMs,
            long stagger = 2300, int[] spans = null)
        {
            var all = new Slot[rotateMs.Length * strips * stripSize];
            FillBands(all, strips, stripSize, entries, simMs, rotateMs, fadeMs, stagger, spans);
            return all;
        }

        /// <summary>Write a complete rotation into the viewer's reusable slot buffer.</summary>
        public static void FillBands(System.Span<Slot> all, int strips, int stripSize, int entries, long simMs,
            int[] rotateMs, int fadeMs, long stagger = 2300, int[] spans = null)
        {
            int perBand = strips * stripSize;
            if (all.Length != rotateMs.Length * perBand) throw new System.ArgumentException("Wrong number of slots", nameof(all));
            if (spans?.Length != entries) spans = null;
            int fit = 0;
            for (int at = 0; entries > 0 && at < perBand; fit++) at += Spots(spans, fit % entries);
            for (int g = 0; g < rotateMs.Length; g++)
            {
                int start = entries > 0 ? g * fit % entries : 0;
                FillRuns(all.Slice(g * perBand, perBand), entries, spans, start, simMs + g * stagger, rotateMs[g], fadeMs);
            }
        }

        /// <summary>The entries the boards show, the house's lines a third of them (kam: "PROMPT 11,
        /// Staidum name, PROMPT FOOTBALLING, prompteleven.com, 1/3 of the banners, rest should be
        /// ads"): two ads then one of the house's lines, in turn. Each entry is (house, its index in
        /// its own list).</summary>
        public static List<(bool house, int index)> Entries(int ads, int houseLines)
        {
            var list = new List<(bool, int)>();
            if (ads <= 0) return list;
            int house = 0;
            for (int a = 0; a < ads; a++)
            {
                list.Add((false, a));
                if (houseLines > 0 && a % 2 == 1) list.Add((true, house++ % houseLines));
            }
            return list;
        }
    }
}
