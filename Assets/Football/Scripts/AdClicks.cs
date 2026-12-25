using System;
using System.Runtime.InteropServices;
using UnityEngine;
using Vexus.Viewer.World;

/// <summary>Clickable ad spots (v6 Phase 5; kam, 2026-12-09: "make the ads clickable, change the
/// mouse pointer on them to link, also draw a light transparent overlay on the ad spot, once user
/// clicked, ask for permission to open the url, if clicked, open a target blank url with all
/// securiyt ocnsideration in a new page (not tab). make this also a flag, clickable-ad-spots"):
/// the board module under the pointer and the ad spot it shows there; an ad with a link lit by a
/// light overlay and the pointer a link's; a click (not a drag) asks first, then opens the link
/// in a new window, no opener, no referrer (a web build), or the system's browser (macOS). The
/// page's `clickableAdSpots` switch and `-vexusClickableAdSpots off` turn it off.</summary>
public sealed class AdClicks : MonoBehaviour
{
    MatchPresentation presentation;
    Func<float> matchSeconds;
    string hoverLink, askLink;
    // (the overlay on the board itself, its four corners in the stadium: kam, 2026-12-09, "the
    // overlay on ads must respect the slopse and the 3d surface of the ad spot"; drawn in the
    // scene, a player in front of the board in front of it too)
    readonly Vector3[] hoverCorners = new Vector3[4];
    MeshRenderer overlay;
    Mesh overlayMesh;
    Vector2 downAt;
    bool pressed, linkCursor;
    GUIStyle box, text;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void VexusSetLinkCursor(int on);
    [DllImport("__Internal")] static extern void VexusOpenAdLink(string url);
#endif

    public void Bind(Func<float> matchSeconds) => this.matchSeconds = matchSeconds;

    void Update()
    {
        if (presentation == null) presentation = GetComponent<MatchPresentation>();
        hoverLink = null;
        if (VexusCredential.ClickableAdSpots && askLink == null && presentation != null && presentation.MatchCamera != null)
            Hover(presentation.MatchCamera, Input.mousePosition);
        SetCursor(hoverLink != null);
        ShowOverlay(hoverLink != null && askLink == null);
        if (Input.GetMouseButtonDown(0)) { downAt = Input.mousePosition; pressed = true; }
        if (Input.GetMouseButtonUp(0) && pressed)
        {
            pressed = false;
            // (a click, not a drag of the camera)
            if (hoverLink != null && ((Vector2)Input.mousePosition - downAt).sqrMagnitude < 25f) askLink = hoverLink;
        }
    }

    void Hover(Camera cam, Vector2 mouse)
    {
        float now = matchSeconds != null ? matchSeconds() : 0f;
        foreach (var m in StadiumBowl.BoardModules)
        {
            if (m.root == null || !m.root.gameObject.activeInHierarchy) continue;
            Vector3 a = m.root.TransformPoint(m.a), b = m.root.TransformPoint(m.b), c = m.root.TransformPoint(m.c), d = m.root.TransformPoint(m.d);
            var sa = cam.WorldToScreenPoint(a); var sb = cam.WorldToScreenPoint(b);
            var sc = cam.WorldToScreenPoint(c); var sd = cam.WorldToScreenPoint(d);
            if (sa.z <= 0 || sb.z <= 0 || sc.z <= 0 || sd.z <= 0) continue;
            if (!Inside(mouse, sa, sb, sc, sd)) continue;
            // (how far along the module the pointer is: its slice of the band, the slot it shows)
            Vector2 low = (Vector2)sb - (Vector2)sa, high = (Vector2)sc - (Vector2)sd;
            float t = .5f * (Vector2.Dot(mouse - (Vector2)sa, low) / Mathf.Max(1e-3f, low.sqrMagnitude)
                           + Vector2.Dot(mouse - (Vector2)sd, high) / Mathf.Max(1e-3f, high.sqrMagnitude));
            t = Mathf.Clamp01(t);
            float u = Mathf.Lerp(m.left, m.right, t);
            int slot = Mathf.Clamp((int)(u * PerimeterAds.SlotsPerBand), 0, PerimeterAds.SlotsPerBand - 1);
            var link = PerimeterAds.LinkAt(now, m.band, slot);
            if (link == null) return;
            hoverLink = link;
            // (the slot's part of this module, as a light overlay)
            float lo = Mathf.InverseLerp(m.left, m.right, (float)slot / PerimeterAds.SlotsPerBand);
            float hi = Mathf.InverseLerp(m.left, m.right, (float)(slot + 1) / PerimeterAds.SlotsPerBand);
            // (a hair toward the eye, off the board's own face)
            Vector3 Lift(Vector3 p) => p + (cam.transform.position - p).normalized * .03f;
            hoverCorners[0] = Lift(Vector3.Lerp(a, b, lo));
            hoverCorners[1] = Lift(Vector3.Lerp(a, b, hi));
            hoverCorners[2] = Lift(Vector3.Lerp(d, c, hi));
            hoverCorners[3] = Lift(Vector3.Lerp(d, c, lo));
            return;
        }
    }

    void ShowOverlay(bool on)
    {
        if (!on) { if (overlay) overlay.enabled = false; return; }
        if (!overlay)
        {
            var go = new GameObject("Ad spot overlay");
            overlayMesh = new Mesh { name = "Ad spot overlay" };
            overlayMesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = overlayMesh;
            overlay = go.AddComponent<MeshRenderer>();
            overlay.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            overlay.receiveShadows = false;
            overlay.sharedMaterial = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default")) { color = new Color(1f, 1f, 1f, .22f) };
        }
        overlayMesh.vertices = hoverCorners;
        overlayMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        overlayMesh.RecalculateBounds();
        overlay.enabled = true;
    }

    static bool Inside(Vector2 p, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        bool Side(Vector3 x, Vector3 y) => (y.x - x.x) * (p.y - x.y) - (y.y - x.y) * (p.x - x.x) >= 0f;
        bool s1 = Side(a, b), s2 = Side(b, c), s3 = Side(c, d), s4 = Side(d, a);
        return (s1 == s2) && (s2 == s3) && (s3 == s4);
    }

    void SetCursor(bool on)
    {
        if (on == linkCursor) return;
        linkCursor = on;
#if UNITY_WEBGL && !UNITY_EDITOR
        VexusSetLinkCursor(on ? 1 : 0);
#else
        Cursor.SetCursor(on ? HandCursor() : null, new Vector2(6, 1), CursorMode.Auto);
#endif
    }

    static Texture2D hand;
    // a pointing hand, drawn once (macOS has no system link cursor for a player)
    static Texture2D HandCursor()
    {
        if (hand) return hand;
        const int n = 32;
        var px = new Color32[n * n];
        string[] art = {
            "......##........", ".....#..#.......", ".....#..#.......", ".....#..#.......",
            ".....#..###.....", ".....#..#..##...", ".##..#..#..#.##.", "#..#.#........#.",
            "#...##........#.", ".#...#........#.", "..#............#", "..#............#",
            "...#...........#", "...#..........#.", "....#.........#.", ".....#.......#..",
            "......#######...", "................" };
        for (int y = 0; y < art.Length; y++)
        for (int x = 0; x < art[y].Length; x++)
        {
            bool edge = art[y][x] == '#';
            int py = n - 1 - y * 2 / 1;
            if (py < 0) continue;
            for (int dy = 0; dy < 1; dy++)
            {
                int row = n - 1 - (y + dy);
                if (row < 0) continue;
                px[row * n + x * 2] = px[row * n + x * 2 + 1] = edge ? new Color32(0, 0, 0, 255) : new Color32(0, 0, 0, 0);
            }
        }
        // fill the hand white inside its outline, row by row
        for (int row = 0; row < n; row++)
        {
            int first = -1, last = -1;
            for (int x = 0; x < n; x++) if (px[row * n + x].a > 0) { if (first < 0) first = x; last = x; }
            for (int x = first + 1; x < last; x++) if (px[row * n + x].a == 0) px[row * n + x] = new Color32(255, 255, 255, 255);
        }
        hand = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Link pointer" };
        hand.SetPixels32(px);
        hand.Apply();
        return hand;
    }

    void Open(string url)
    {
        var safe = AdLinks.Safe(url);
        if (safe == null) return;
#if UNITY_WEBGL && !UNITY_EDITOR
        VexusOpenAdLink(safe);
#else
        Application.OpenURL(safe);
#endif
    }

    void OnGUI()
    {
        if (askLink == null) return;
        box ??= new GUIStyle(GUI.skin.box);
        text ??= new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, normal = { textColor = Color.white } };
        float w = Mathf.Min(460f, Screen.width - 40f), h = 150f;
        var r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        GUI.Box(r, GUIContent.none, box);
        GUI.Label(new Rect(r.x + 16, r.y + 14, w - 32, 70), $"Open this ad's page in a new window?\n{askLink}", text);
        if (GUI.Button(new Rect(r.x + w - 216, r.yMax - 46, 96, 32), "Open")) { Open(askLink); askLink = null; }
        if (GUI.Button(new Rect(r.x + w - 112, r.yMax - 46, 96, 32), "Cancel")) askLink = null;
    }
}
