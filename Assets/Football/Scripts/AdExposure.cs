using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>The pitch-side ads' screen time (v6 Phase 5; kam, 2026-12-09: "how many ad spots we do
/// have in stadium viewer that are in the camera view, the ones not in the camera view cannot be
/// source of income", "measure on the replay, this is important"): each frame, every LED board
/// module the camera faces is projected onto the screen and clipped to it; the share of the screen
/// it covers, times the frame's time, is credited to the ad spot(s) it shows (its band, the band's
/// two slots by the slice it shows), to the ad on show there at that moment, to its stadium
/// section, and to the camera's view. A measurement only: nothing drawn changes. Players standing
/// in front of a board are not taken off (no occlusion). Written as JSON to the launch's
/// `-vexusAdExposure <file>`, every 30 s and when the replay reaches its end.</summary>
public sealed class AdExposure : MonoBehaviour
{
    const float Seen = .0005f; // a module counts as seen above 0.05 % of the screen
    MatchFeed feed;
    MatchPresentation presentation;
    Func<float> matchSeconds;
    string path;
    double total, playing;
    int frames;
    readonly Dictionary<string, double[]> bySpot = new Dictionary<string, double[]>();   // [seen s, area s]
    readonly Dictionary<string, double[]> byAd = new Dictionary<string, double[]>();
    readonly Dictionary<int, double[]> bySection = new Dictionary<int, double[]>();
    readonly Dictionary<int, double> byView = new Dictionary<int, double>();
    readonly Dictionary<string, double[]> byRow = new Dictionary<string, double[]>();   // pitch-side, stand
    readonly Dictionary<int, double[]> boardsInView = new Dictionary<int, double[]>();  // view -> [s, area s]
    float nextWrite;
    bool done;
    // (sampling: kam, 2026-12-09, "advance the match to diff parts of the match so we dont wait
    // much"): `-vexusAdExposureSample n`, n points spread over the replay, Dwell seconds at each
    int samples, sample = -1;
    float sampleUntil, settleUntil;
    const float Dwell = 15f;
    bool logged;

    public static void StartIfAsked(GameObject host, MatchFeed feed, MatchPresentation presentation, Func<float> matchSeconds)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-vexusAdExposure");
        if (i < 0 || i + 1 >= args.Length) return;
        var m = host.AddComponent<AdExposure>();
        m.feed = feed; m.presentation = presentation; m.matchSeconds = matchSeconds; m.path = args[i + 1];
        int k = Array.IndexOf(args, "-vexusAdExposureSample");
        if (k >= 0 && k + 1 < args.Length && int.TryParse(args[k + 1], out var n)) m.samples = Math.Max(2, n);
        Debug.Log("[vexus] measuring the ads' screen time into " + m.path);
    }

    void LateUpdate()
    {
        if (presentation == null) presentation = GetComponent<MatchPresentation>();
        if (done || presentation == null || presentation.MatchCamera == null || feed == null || !feed.IsLive) return;
        var cam = presentation.MatchCamera;
        bool sampledEnd = false;
        if (samples > 0)
        {
            if (!feed.CanSeek || feed.ReplayEndMs <= feed.ReplayStartMs) return;
            if (sample < 0 || Time.unscaledTime >= sampleUntil)
            {
                sample++;
                if (sample >= samples) sampledEnd = true;
                else
                {
                    long span = feed.ReplayEndMs - feed.ReplayStartMs;
                    feed.SeekReplay(feed.ReplayStartMs + span * sample / samples + span / (2 * samples));
                    // (a moment for the camera to settle at the new place before it counts)
                    sampleUntil = Time.unscaledTime + Dwell + 2f;
                    settleUntil = Time.unscaledTime + 2f;
                    return;
                }
            }
            if (!sampledEnd && Time.unscaledTime < settleUntil) return;
        }
        if (!logged && StadiumBowl.BoardModules.Exists(x => x.stand))
        {
            logged = true;
            var sm = StadiumBowl.BoardModules.Find(x => x.stand && x.section == 0);
            var w = sm.root.TransformPoint((sm.a + sm.c) * .5f);
            var pm = StadiumBowl.BoardModules.Find(x => !x.stand && x.section == 0);
            var pw = pm.root.TransformPoint((pm.a + pm.c) * .5f);
            Debug.Log($"[vexus] a stand module at {w} viewport {cam.WorldToViewportPoint(w)}; a pitch-side one at {pw} viewport {cam.WorldToViewportPoint(pw)}; camera {cam.transform.position}");
        }
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f || dt > .5f) return;
        total += dt; frames++;
        bool paused = feed.ReplayPaused;
        if (!paused) playing += dt;
        int view = presentation.CurrentView;
        byView[view] = (byView.TryGetValue(view, out var v) ? v : 0) + dt;
        float now = matchSeconds();
        var seenSlots = new Dictionary<string, double>();
        var sectionArea = new Dictionary<int, double>();
        double viewArea = 0, pitchArea = 0, standArea = 0;
        foreach (var m in StadiumBowl.BoardModules)
        {
            if (m.root == null || !m.root.gameObject.activeInHierarchy) continue;
            Vector3 a = m.root.TransformPoint(m.a), b = m.root.TransformPoint(m.b), c = m.root.TransformPoint(m.c), d = m.root.TransformPoint(m.d);
            // (its face toward the pitch: a board seen from behind shows nothing)
            var normal = Vector3.Cross(b - a, d - a);
            if (Vector3.Dot(normal, cam.transform.position - (a + c) * .5f) <= 0f) normal = -normal;
            if (Vector3.Dot(normal, cam.transform.position - (a + c) * .5f) <= 0f) continue;
            float area = ScreenArea(cam, a, b, c, d);
            if (area < Seen) continue;
            viewArea += area;
            if (m.stand) standArea += area; else pitchArea += area;
            sectionArea[m.section] = (sectionArea.TryGetValue(m.section, out var sa) ? sa : 0) + area;
            // its slice's share of each of the band's slots
            for (int slot = 0; slot < PerimeterAds.SlotsPerBand; slot++)
            {
                float lo = (float)slot / PerimeterAds.SlotsPerBand, hi = (float)(slot + 1) / PerimeterAds.SlotsPerBand;
                float overlap = Mathf.Max(0f, Mathf.Min(hi, m.right) - Mathf.Max(lo, m.left)) / Mathf.Max(1e-4f, m.right - m.left);
                if (overlap <= 0f) continue;
                string spot = $"band{m.band}-slot{slot}";
                seenSlots[spot] = (seenSlots.TryGetValue(spot, out var s0) ? s0 : 0) + area * overlap;
            }
        }
        foreach (var kv in seenSlots)
        {
            Add(bySpot, kv.Key, dt, kv.Value * dt);
            var parts = kv.Key.Split('-');
            int band = int.Parse(parts[0].Substring(4)), slot = int.Parse(parts[1].Substring(4));
            var ad = PerimeterAds.ShownAt(now, band, slot) ?? "?";
            Add(byAd, ad, dt, kv.Value * dt);
        }
        foreach (var kv in sectionArea) Add(bySection, kv.Key, dt, kv.Value * dt);
        Add(boardsInView, view, viewArea > 0 ? dt : 0, viewArea * dt);
        Add(byRow, "pitch-side", pitchArea > 0 ? dt : 0, pitchArea * dt);
        Add(byRow, "stand", standArea > 0 ? dt : 0, standArea * dt);
        bool atEnd = sampledEnd || (samples == 0 && feed.CanSeek && feed.ReplayAtMs >= feed.ReplayEndMs && feed.ReplayEndMs > 0 && Time.unscaledTime > 30f);
        if (Time.unscaledTime >= nextWrite || atEnd)
        {
            nextWrite = Time.unscaledTime + 30f;
            Write(atEnd);
            if (atEnd) { done = true; Debug.Log("[vexus] the ads' screen time measured: " + path); }
        }
    }

    static void Add<K>(Dictionary<K, double[]> into, K key, double seen, double areaSeconds)
    {
        if (!into.TryGetValue(key, out var x)) into[key] = x = new double[2];
        x[0] += seen; x[1] += areaSeconds;
    }

    /// <summary>The share of the screen (0 to 1) a quad covers, clipped to the screen; 0 when any of
    /// its corners is behind the camera (a board that close is not an ad seen).</summary>
    static float ScreenArea(Camera cam, params Vector3[] corners)
    {
        var poly = new List<Vector2>();
        foreach (var p in corners)
        {
            var v = cam.WorldToViewportPoint(p);
            if (v.z <= 0f) return 0f;
            poly.Add(new Vector2(v.x, v.y));
        }
        poly = Clip(poly, p => p.x >= 0f, (p, q) => Cut(p, q, (p.x - 0f) / (p.x - q.x)));
        poly = Clip(poly, p => p.x <= 1f, (p, q) => Cut(p, q, (p.x - 1f) / (p.x - q.x)));
        poly = Clip(poly, p => p.y >= 0f, (p, q) => Cut(p, q, (p.y - 0f) / (p.y - q.y)));
        poly = Clip(poly, p => p.y <= 1f, (p, q) => Cut(p, q, (p.y - 1f) / (p.y - q.y)));
        float area = 0f;
        for (int i = 0; i < poly.Count; i++)
        {
            var p = poly[i]; var q = poly[(i + 1) % poly.Count];
            area += p.x * q.y - q.x * p.y;
        }
        return Mathf.Abs(area) * .5f;
    }

    static Vector2 Cut(Vector2 p, Vector2 q, float t) => p + (q - p) * t;

    static List<Vector2> Clip(List<Vector2> poly, Func<Vector2, bool> inside, Func<Vector2, Vector2, Vector2> cut)
    {
        var o = new List<Vector2>();
        for (int i = 0; i < poly.Count; i++)
        {
            var p = poly[i]; var q = poly[(i + 1) % poly.Count];
            bool pi = inside(p), qi = inside(q);
            if (pi) o.Add(p);
            if (pi != qi) o.Add(cut(p, q));
        }
        return o;
    }

    void Write(bool final)
    {
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append($"  \"final\": {(final ? "true" : "false")}, \"seconds\": {total:F1}, \"seconds_playing\": {playing:F1}, \"frames\": {frames}, \"screen\": [{Screen.width}, {Screen.height}],\n");
        sb.Append($"  \"spots_on_show\": {PerimeterAds.Bands * PerimeterAds.SlotsPerBand}, \"modules\": {StadiumBowl.BoardModules.Count}, \"stand_band_row\": {StadiumBowl.StandBandRow}, \"camera_back\": {MatchPresentation.CameraBack.ToString(System.Globalization.CultureInfo.InvariantCulture)}, \"camera_height\": {MatchPresentation.CameraHeight.ToString(System.Globalization.CultureInfo.InvariantCulture)},\n");
        void Table<K>(string name, Dictionary<K, double[]> t)
        {
            sb.Append($"  \"{name}\": {{");
            bool first = true;
            foreach (var kv in t)
            {
                sb.Append(first ? "\n" : ",\n"); first = false;
                // (each number formatted apart: an interpolation's format followed by braces read the
                // braces as its format, the first report's "F3")
                string seen = kv.Value[0].ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
                string share = kv.Value[1].ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
                sb.Append("    \"" + kv.Key + "\": {\"seen_s\": " + seen + ", \"screen_share_s\": " + share + "}");
            }
            sb.Append("\n  },\n");
        }
        Table("by_spot", bySpot);
        Table("by_ad", byAd);
        Table("by_section", bySection);
        Table("by_row", byRow);
        Table("boards_by_view", boardsInView);
        sb.Append("  \"view_seconds\": {");
        bool f = true;
        foreach (var kv in byView) { sb.Append(f ? "" : ", "); f = false; sb.Append($"\"{kv.Key}\": {kv.Value:F1}"); }
        sb.Append("}\n}\n");
        try { File.WriteAllText(path, sb.ToString()); }
        catch (Exception e) { Debug.LogWarning("[vexus] the ads' screen time not written: " + e.Message); }
    }
}
