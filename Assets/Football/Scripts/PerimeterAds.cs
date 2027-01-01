using System;
using System.Collections.Generic;
using UnityEngine;
using Vexus.Viewer.World;

/// <summary>The pitch-side LED boards' ads (v6 Phase 4; kam, 2026-12-09: "can we also include the
/// random ads we have for the web viewer in futsal to make it more real? also the movements and
/// change must be realistic"; "PROMPT 11, Staidum name, PROMPT FOOTBALLING, prompteleven.com, 1/3
/// of the banners, rest should be ads"): the futsal web viewer's thirty made-up brands
/// (`Resources/PerimeterAds.json`), and the platform's lines a third of the boards, the ground's
/// name the arena's ("Eleven Park"); each of the ribbon's four bands a strip of three, changed in
/// turn by `AdRotation` at the match's own time, fading or sliding. The bands are drawn again only
/// while something on them changes.</summary>
public static class PerimeterAds
{
    // (two ads a band, each a module and a half wide: kam, 2026-12-09, "consider twice the size for
    // ad boxes, they are too congested"; three a band before)
    // (twelve strips, three bands of four: the pitch-side boards', the supporters' band's and the
    // band over the VIP glazing, each its own rotation over the same ads, at its own pace: kam,
    // 2026-12-10, "the 3 band share the same ads with different timings and show time"; "so we have
    // 3 bands of ad with the same height: pitch > supporters > vip")
    const int SlotWidth = 384, SlotHeight = 64, PerBand = 4, Strips = PerBand * 3, PerStrip = 2, Width = SlotWidth * PerStrip;
    // a band's change every `rotate_ms` at the pitch, half as long again at the supporters', twice
    // at the VIP's: an ad on show 40, 60 and 80 s (four strips changed in turn)
    static int[] rotateMs;
    static readonly AdRotation.Slot[] shown = new AdRotation.Slot[Strips * PerStrip];
    static readonly AdRotation.Slot[] soon = new AdRotation.Slot[Strips * PerStrip];
    static Color32[] band;

    static void Fill(AdRotation.Slot[] slots, long simMs) =>
        AdRotation.FillBands(slots, PerBand, PerStrip, entries.Count, simMs, rotateMs, catalog.fade_ms, spans: Spans);

    /// <summary>The first band of the pitch-side boards, of the supporters' band, of the band over the
    /// VIP glazing; four each.</summary>
    public const int PitchBand = 0, SupportersBand = PerBand, VipBand = PerBand * 2, BandsEach = PerBand;

    [Serializable] sealed class Ad { public string brand, texture, type, line, bg, fg, logo, url; }
    [Serializable] sealed class Catalog { public int rotate_ms = 10000, fade_ms = 1000; public Ad[] list = Array.Empty<Ad>(); }

    static Catalog catalog;
    static List<(bool house, int index)> entries;
    /// <summary>Each entry's adjacent spots, from the served catalog once it arrives (`AdCreatives`), 3 until
    /// then (kam, 2026-12-20: "one add to N spot, N is set per ad entry. by default it is 3").</summary>
    public static int[] Spans;
    static readonly Dictionary<int, Color32[]> panels = new Dictionary<int, Color32[]>();
    static AdRotation.Slot[] lastShown;
    static readonly List<Texture2D> ribbons = new List<Texture2D>();

    static readonly string[] House = { "PROMPT 11", "ELEVEN PARK", "PROMPT FOOTBALLING", "PROMPTELEVEN.COM" };

    /// <summary>A ribbon texture the boards show (the day's and the blue hour's), drawn on from now.</summary>
    public static void Adopt(Texture2D ribbon)
    {
        if (ribbon && ribbon.width == Width && !ribbons.Contains(ribbon)) ribbons.Add(ribbon);
        lastShown = null;
    }

    /// <summary>The ground's name on the house's boards, the arena's as the platform names it.</summary>
    public static void SetArena(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        var upper = name.Trim().ToUpperInvariant();
        if (upper == Arena) return;
        House[1] = upper;
        panels.Clear();
        lastShown = null;
    }

    /// <summary>The boards at a moment of the match (its simulated time, seconds).</summary>
    public static void Show(float matchSeconds)
    {
        if (ribbons.Count == 0) return;
        Load();
        if (entries.Count == 0) return;
        Fill(shown, (long)(matchSeconds * 1000f));
        // (the plane's creatives once they have arrived, kam, 2026-12-10: "consider each ad spot a
        // full fledged LED display, use real images and videos even"; painted until then)
        Fill(soon, (long)(matchSeconds * 1000f) + catalog.rotate_ms);
        if (AdCreatives.Ensure().Draw(shown, soon, entries, ribbons)) { lastShown = null; return; }
        bool any = false;
        int painted = -1;
        for (int strip = 0; strip < Strips; strip++)
        {
            if (lastShown != null && Same(lastShown, shown, strip)) continue;
            any = true;
            // Compose overwrites every pixel and SetPixels32 copies the strip before returning.
            band ??= new Color32[Width * SlotHeight];
            for (int j = 0; j < PerStrip; j++)
            {
                int index = strip * PerStrip + j;
                var slot = shown[index];
                // An ad usually spans three slots. Reuse the last composited pixels, even
                // across a strip boundary, only when the entire transition matches exactly.
                if (painted >= 0 && Identical(shown[painted], slot))
                {
                    int from = painted % PerStrip;
                    if (from != j)
                        for (int y = 0; y < SlotHeight; y++)
                            Array.Copy(band, y * Width + from * SlotWidth, band, y * Width + j * SlotWidth, SlotWidth);
                }
                else Compose(band, j, slot);
                painted = index;
            }
            foreach (var ribbon in ribbons)
            {
                if (!ribbon) continue;
                // (the band's rows: band 0 at the texture's foot, as the boards' UVs read it)
                ribbon.SetPixels32(0, strip * SlotHeight, Width, SlotHeight, band);
            }
        }
        // (the mipmaps too: a board seen from afar shows the same ad)
        if (any) foreach (var ribbon in ribbons) if (ribbon) ribbon.Apply(true, false);
        lastShown ??= new AdRotation.Slot[shown.Length];
        shown.CopyTo(lastShown, 0);
    }

    /// <summary>What a band's slot shows at a moment of the match: an ad's brand, or the house's
    /// line marked `house:` (for the ads' screen-time measurement).</summary>
    public static string ShownAt(float matchSeconds, int band, int slot)
    {
        Load();
        if (entries.Count == 0) return null;
        Fill(shown, (long)(matchSeconds * 1000f));
        int i = band * PerStrip + slot;
        if (i < 0 || i >= shown.Length) return null;
        var (house, index) = entries[shown[i].Entry];
        return house ? "house:" + House[index] : catalog.list[index].brand;
    }

    /// <summary>The link of what a band's slot shows at a moment (kam, 2026-12-09: "make the ads
    /// clickable"): every spot's `AdLinks.ForNow` (kam, 2026-12-10: "also all ad spots must be
    /// clickable, all open https://www.google.com for now."); null while no ad is loaded.</summary>
    public static string LinkAt(float matchSeconds, int band, int slot)
    {
        Load();
        if (entries.Count == 0) return null;
        Fill(shown, (long)(matchSeconds * 1000f));
        int i = band * PerStrip + slot;
        if (i < 0 || i >= shown.Length) return null;
        return Vexus.Viewer.World.AdLinks.Safe(Vexus.Viewer.World.AdLinks.ForNow);
    }

    /// <summary>The platform's line of a house entry.</summary>
    public static string HouseLine(int index) => House[index];
    /// <summary>The ground's name as the platform names it (one of the house lines).</summary>
    public static string Arena => House[1];
    /// <summary>The brand of an ad entry.</summary>
    public static string BrandOf(int index) { Load(); return catalog.list[index].brand; }
    /// <summary>The rotation's entries, and one of them.</summary>
    public static int EntryCount { get { Load(); return entries.Count; } }
    public static (bool house, int index) EntryAt(int entry) { Load(); return entries[entry]; }

    /// <summary>Ads on show at once: the bands times the ads a band.</summary>
    public const int SlotsPerBand = PerStrip, Bands = Strips;

    static bool Same(AdRotation.Slot[] a, AdRotation.Slot[] b, int strip)
    {
        for (int j = strip * PerStrip; j < (strip + 1) * PerStrip; j++)
            if (a[j].Entry != b[j].Entry || a[j].Previous != b[j].Previous ||
                Mathf.Abs(a[j].Blend - b[j].Blend) > .02f || a[j].Slide != b[j].Slide) return false;
        return true;
    }

    static bool Identical(AdRotation.Slot a, AdRotation.Slot b) =>
        a.Entry == b.Entry && a.Previous == b.Previous && a.Blend == b.Blend && a.Slide == b.Slide;

    static void Compose(Color32[] band, int slot, AdRotation.Slot s)
    {
        var now = Panel(s.Entry);
        var before = s.Previous >= 0 ? Panel(s.Previous) : null;
        float k = Mathf.SmoothStep(0f, 1f, s.Blend);
        for (int y = 0; y < SlotHeight; y++)
        for (int x = 0; x < SlotWidth; x++)
        {
            Color32 c;
            if (before != null && s.Slide != 0)
            {
                // a slide: the old ad goes out one side as the new comes in from the other
                int shift = Mathf.RoundToInt(s.Slide * k * SlotWidth);
                int xo = x - shift, xn = x - shift + s.Slide * SlotWidth;
                c = xo >= 0 && xo < SlotWidth ? before[y * SlotWidth + xo]
                  : xn >= 0 && xn < SlotWidth ? now[y * SlotWidth + xn] : now[y * SlotWidth + x];
            }
            else if (before != null)
                c = Color32.Lerp(before[y * SlotWidth + x], now[y * SlotWidth + x], k);
            else c = now[y * SlotWidth + x];
            band[y * Width + slot * SlotWidth + x] = c;
        }
    }

    static void Load()
    {
        if (catalog != null) return;
        var asset = Resources.Load<TextAsset>("PerimeterAds");
        catalog = asset ? JsonUtility.FromJson<Catalog>(asset.text) : new Catalog();
        rotateMs = new[] { catalog.rotate_ms, catalog.rotate_ms * 3 / 2, catalog.rotate_ms * 2 };
        entries = AdRotation.Entries(catalog.list.Length, House.Length);
    }

    static Color32[] Panel(int entry)
    {
        if (panels.TryGetValue(entry, out var p)) return p;
        var (house, index) = entries[entry];
        p = house ? HousePanel(House[index]) : AdPanel(catalog.list[index]);
        panels[entry] = p;
        return p;
    }

    static Color32 Hex(string s, Color32 fallback) =>
        s != null && ColorUtility.TryParseHtmlString(s.StartsWith("#") ? s : "#" + s, out var c) ? (Color32)c : fallback;

    static Color32[] HousePanel(string text)
    {
        var px = new Color32[SlotWidth * SlotHeight];
        Color32 ground = new Color32(14, 26, 44, 255), accent = new Color32(46, 196, 182, 255), ink = new Color32(242, 240, 226, 255);
        for (int y = 0; y < SlotHeight; y++)
        for (int x = 0; x < SlotWidth; x++)
            px[y * SlotWidth + x] = y < 5 ? accent : Color32.Lerp(ground, new Color32(22, 40, 64, 255), y / (float)SlotHeight);
        int sx = Mathf.Clamp((SlotWidth - 40) / Mathf.Max(1, text.Length * 6), 2, 5);
        Text(px, text, SlotWidth / 2, 16, sx, 5, ink);
        return px;
    }

    static Color32[] AdPanel(Ad ad)
    {
        var px = new Color32[SlotWidth * SlotHeight];
        Color32 bg = Hex(ad.bg, new Color32(30, 30, 30, 255)), fg = Hex(ad.fg, new Color32(255, 255, 255, 255));
        for (int y = 0; y < SlotHeight; y++)
        for (int x = 0; x < SlotWidth; x++)
            px[y * SlotWidth + x] = Color32.Lerp(bg, fg, Pattern(ad.texture, x, y) * .16f);
        Logo(px, ad.logo, 40, 32, 24, fg);
        string brand = (ad.brand ?? "").ToUpperInvariant();
        int room = SlotWidth - 90;
        int sx = Mathf.Clamp(room / Mathf.Max(1, brand.Length * 6), 2, ad.type == "wide" ? 5 : 4);
        int sy = ad.type == "condensed" ? 6 : 5;
        int center = 80 + (SlotWidth - 80) / 2;
        if (ad.type == "shadow") Text(px, brand, center + 2, 24, sx, sy, Color32.Lerp(bg, new Color32(0, 0, 0, 255), .5f));
        Text(px, brand, center, 26, sx, sy, fg);
        if (ad.type == "heavy") Text(px, brand, center + 1, 26, sx, sy, fg);
        string line = (ad.line ?? "").ToUpperInvariant();
        int lx = line.Length * 12 <= room ? 2 : 1;
        if (line.Length * 6 * lx <= room) Text(px, line, center, 6, lx, 2, Color32.Lerp(bg, fg, .8f));
        return px;
    }

    // the cloth's or the panel's weave, 0 to 1 at a texel
    static float Pattern(string kind, int x, int y)
    {
        switch (kind)
        {
            case "pinstripe": return x % 12 == 0 ? 1f : 0f;
            case "chevron": return ((x + Mathf.Abs(y - 32)) / 10) % 2 == 0 ? .6f : 0f;
            case "diagonal": return ((x + y) / 9) % 2 == 0 ? .5f : 0f;
            case "dots": return (x % 10 - 5) * (x % 10 - 5) + (y % 10 - 5) * (y % 10 - 5) < 6 ? 1f : 0f;
            case "grid": return x % 16 == 0 || y % 16 == 0 ? .8f : 0f;
            case "scanlines": return y % 3 == 0 ? .7f : 0f;
            case "gloss": return y > 40 ? (y - 40) / 24f : 0f;
            case "gradient": return x / (float)SlotWidth;
            case "radial": return Mathf.Clamp01(1f - Vector2.Distance(new Vector2(x, y), new Vector2(SlotWidth / 2, 32)) / 200f);
            case "sky": return y / (float)SlotHeight;
            case "speed": return (y % 8 < 2 && x > (y * 7) % 90) ? .6f : 0f;
            case "split": return x > SlotWidth * .62f ? .9f : 0f;
            case "tread": return ((x / 6) + (y / 6)) % 3 == 0 ? .5f : 0f;
            case "waves": return Mathf.Sin(x * .12f + Mathf.Sin(y * .2f) * 2f) > .7f ? .6f : 0f;
            case "brushed": return Mathf.Abs(Mathf.Sin(y * 1.7f + x * .01f)) * .4f;
            case "carbon": return ((x / 4) + (y / 4)) % 2 == 0 ? .35f : 0f;
            default: return 0f;
        }
    }

    // a brand's mark at (cx, cy), its size `r`
    static void Logo(Color32[] px, string kind, int cx, int cy, int r, Color32 ink)
    {
        for (int y = cy - r; y <= cy + r; y++)
        for (int x = cx - r; x <= cx + r; x++)
        {
            if (x < 0 || y < 0 || x >= SlotWidth || y >= SlotHeight) continue;
            float u = (x - cx) / (float)r, v = (y - cy) / (float)r;
            bool on = kind switch
            {
                "square" => Mathf.Abs(u) < .8f && Mathf.Abs(v) < .8f,
                "hexagon" => Mathf.Abs(v) < .86f && Mathf.Abs(u) * .866f + Mathf.Abs(v) * .5f < .866f,
                "star" => StarAt(u, v),
                "bolt" => Mathf.Abs(u - v * .45f) < .22f + (Mathf.Abs(v) < .15f ? .35f : 0f) && Mathf.Abs(v) < .95f,
                "play" => u > -.6f && Mathf.Abs(v) < (.8f - u) * .55f && u < .8f,
                "stripes" => Mathf.Abs(u) < .9f && Mathf.Abs(v) < .9f && ((int)((v + 1f) * 3f)) % 2 == 0,
                "wave" => Mathf.Abs(v - Mathf.Sin(u * 3.1f) * .35f) < .22f && Mathf.Abs(u) < .95f,
                "sun" => u * u + v * v < .3f || (u * u + v * v < .95f && Mathf.Abs(Mathf.Sin(Mathf.Atan2(v, u) * 4f)) > .85f),
                "ball" => u * u + v * v < .9f && !(u * u + v * v < .7f && Mathf.Abs(u) + Mathf.Abs(v) > .55f && Mathf.Abs(u) + Mathf.Abs(v) < .75f),
                _ => u * u + v * v < .8f,
            };
            if (on) px[y * SlotWidth + x] = ink;
        }
    }

    static bool StarAt(float u, float v)
    {
        float a = Mathf.Atan2(v, u), d = Mathf.Sqrt(u * u + v * v);
        float k = Mathf.Cos(5f * a) * .5f + .5f;
        return d < .35f + .55f * Mathf.Pow(k, 3f);
    }

    // text in the boards' bitmap font, centered on `center`, its foot at `y0`, never past the panel
    static void Text(Color32[] px, string text, int center, int y0, int sx, int sy, Color32 ink)
    {
        int x0 = center - (text.Length * 6 - 1) * sx / 2;
        foreach (char ch in text)
        {
            for (int row = 0; row < 7; row++)
            {
                int mask = BowlGraphics.Row(ch, row);
                for (int col = 0; col < 5; col++)
                {
                    if ((mask & (16 >> col)) == 0) continue;
                    for (int dy = 0; dy < sy; dy++)
                    for (int dx = 0; dx < sx; dx++)
                    {
                        int x = x0 + col * sx + dx, y = y0 + (6 - row) * sy + dy;
                        if (x >= 0 && y >= 0 && x < SlotWidth && y < SlotHeight) px[y * SlotWidth + x] = ink;
                    }
                }
            }
            x0 += 6 * sx;
        }
    }
}
