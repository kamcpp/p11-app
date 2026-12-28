using System;
using System.Collections.Generic;
using UnityEngine;
using Vexus.Viewer.World;

/// <summary>Who is who on the pitch, over the 3D view: in a drill each player's side and number
/// above its head (kam, 2026-12-12: "show the A7 or B3 next to the player in both views, in drill
/// mode only"), and, always, the pointer on a player or an official shows its name, side and
/// number like a tooltip ("when hover over the playr in the pitch in both 2d and 3d viewer, must
/// show the name, the side (A/B) and the number of the player like a tooltip"). The words are the
/// 2D view's (<see cref="ViewerLabels.PlayerLabel"/>, <see cref="ViewerLabels.HoverText"/>).
/// The held drill's inspected Actor is ringed on the grass at its feet, in the 2D view's pink
/// (kam, 2026-12-12: "i didnt mean to draw a circle on hte mini pitch aroudn the selected player. i
/// meant on the pitch itself"). What a player or an official says is drawn as a cloud over its head while
/// it says it, in a match and in a drill (kam, 2026-12-17: "show what they say as clouds in the 3d view").</summary>
public sealed class PlayerTagsOverlay : MonoBehaviour
{
    /// <summary>How far from a body's line on the screen the pointer still picks it (pixels at
    /// the HUD's scale 1).</summary>
    const float PickRadius = 14f;
    /// <summary>A body's height for its line on the screen, and where its label sits (meters
    /// above its feet: the stamina bar's place, the label just over it).</summary>
    const float BodyHeight = 1.85f, LabelHeight = 2.12f;

    Func<Camera> matchCamera;
    Func<MatchFeed.Frame> frame;
    Func<FootballerVisual[]> players;
    Func<bool> hidden;
    /// <summary>How many bars stand over a Player's (or an official's) head, the HUD's: its label sits on them.</summary>
    Func<int, bool, int> bars;
    GUIStyle labelStyle, tooltipStyle;
    readonly List<(float footX, float footY, float headX, float headY)> bodies =
        new List<(float footX, float footY, float headX, float headY)>();
    /// <summary>Each tag: its label, hover, its head's mark, its saying, where what stands over its bars begins
    /// (pixels down the screen), and the short word over it a moment (P11 ADR-0368).</summary>
    readonly List<(string label, string hover, Vector2 top, string saying, float over, string word)> tags =
        new List<(string label, string hover, Vector2 top, string saying, float over, string word)>();
    /// <summary>A short word's amber box (how a tackle ended, "exhausted") and its dark letters (P11 ADR-0368).</summary>
    static readonly Color WordColor = new Color(.96f, .72f, .2f, .92f), WordLetters = new Color(.08f, .08f, .1f, 1f);
    GUIStyle wordStyle;
    GUIStyle cloudStyle;
    /// <summary>A cloud's white, a little see-through so the play behind it shows (the 2D view's cloud), and
    /// its words' dark.</summary>
    static readonly Color CloudColor = new Color(1f, 1f, 1f, .82f), CloudWords = new Color(.08f, .09f, .12f, 1f);
    /// <summary>The ring's radii on the grass (meters) and the 2D view's selection pink.</summary>
    const float RingInner = .62f, RingOuter = .82f, RingLift = .035f;
    static readonly Color RingColor = new Color(1f, .31f, .85f, .95f);
    GameObject ring;
    /// <summary>A circle at each player's feet in its side's color, when the page's Settings show them
    /// (`circles`): made when first needed, one a player.</summary>
    readonly List<GameObject> circles = new List<GameObject>();
    /// <summary>A circle's color: its side's team color (TeamColors, the away side's second on a clash), a little
    /// see-through (kam, 2026-12-20: "thecircles are not reflecting the team's colors").</summary>
    static Color CircleOf(int team) { var c = team == 1 ? TeamColors.Away : TeamColors.Home; c.a = .85f; return c; }

    /// <summary>A side's circle color: the shirt its outfield Players wear (a keeper's own kit set apart, its circle
    /// its side's), else the viewer's side color (kam: "the color of the circle on the ground is not red, the color of
    /// the team").</summary>
    static Color SideCircle(int team, MatchFeed.Frame f, FootballerVisual[] bodies)
    {
        if (bodies != null)
            for (int i = 0; i < f.players.Length && i < bodies.Length; i++)
                if (f.players[i].team == team && bodies[i] != null && !bodies[i].IsKeeper)
                {
                    var c = bodies[i].ShirtColor;
                    c.a = .85f;
                    return c;
                }
        return CircleOf(team);
    }

    public void Bind(Func<Camera> cameraShown, Func<MatchFeed.Frame> shown, Func<FootballerVisual[]> bodiesShown,
        Func<bool> hide, Func<int, bool, int> barsOver = null)
    {
        bars = barsOver;
        matchCamera = cameraShown;
        frame = shown;
        players = bodiesShown;
        hidden = hide;
    }

    /// <summary>The ring at the ringed Actor's feet, moved with it each frame; hidden when the
    /// page rings none, the Actor is not on the pitch, or the overlay is hidden.</summary>
    void LateUpdate()
    {
        if (matchCamera == null) return;
        var f = frame();
        Circles(f);
        Inspect(f);
        string ringed = ViewerContext.Ringed;
        int at = -1;
        if (!hidden() && f != null && f.players != null && !string.IsNullOrEmpty(ringed))
            for (int i = 0; i < f.players.Length; i++)
                if (f.players[i].id == ringed) { at = i; break; }
        if (at < 0)
        {
            if (ring != null) ring.SetActive(false);
            return;
        }
        if (ring == null) ring = MakeRing();
        var shown = players();
        var body = shown != null && at < shown.Length && shown[at] != null ? shown[at].transform : null;
        Vector3 feet = body != null ? body.position : f.players[at].position;
        ring.transform.position = new Vector3(feet.x, feet.y + RingLift, feet.z);
        ring.SetActive(true);
    }

    /// <summary>Where the left button went down, to tell a click from a drag of the camera.</summary>
    Vector2 pressedAt;
    /// <summary>The inspected Player's sight cone on the grass (P11 ADR-0343).</summary>
    GameObject cone;

    /// <summary>A click on a Player inspects it (P11 ADR-0343): pressed and let go within 4 pixels, not over the app's
    /// panels, the nearest Player within reach of the pointer; its 120 degree sight cone out to 40 m follows it. With
    /// one open, a click anywhere but on it closes it (P11 todo 1.5.59).</summary>
    void Inspect(MatchFeed.Frame f)
    {
        if (Input.GetMouseButtonDown(0)) pressedAt = Input.mousePosition;
        if (Input.GetMouseButtonUp(0) && ((Vector2)Input.mousePosition - pressedAt).magnitude < 4f && ViewerContext.PointerFree &&
            f?.players != null)
        {
            Vector2 mouse = Input.mousePosition;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1440f, Screen.height / 810f), .75f, 1.8f);
            int picked = PointerPick.Nearest(bodies, mouse.x, Screen.height - mouse.y, PickRadius * scale);
            string clicked = picked >= 0 && picked < f.players.Length ? f.players[picked].id : null;
            ViewerContext.Inspected = P11.Protocol.Inspector.Next(ViewerContext.Inspected, clicked);
        }
        int at = -1;
        if (!hidden() && f?.players != null && !string.IsNullOrEmpty(ViewerContext.Inspected))
            for (int i = 0; i < f.players.Length; i++)
                if (f.players[i].id == ViewerContext.Inspected) { at = i; break; }
        if (at < 0)
        {
            if (cone != null) cone.SetActive(false);
            return;
        }
        if (cone == null) cone = MakeCone();
        var shown = players();
        var body = shown != null && at < shown.Length && shown[at] != null ? shown[at].transform : null;
        Vector3 feet = body != null ? body.position : f.players[at].position;
        var facing = body != null ? body.forward : f.players[at].facing;
        facing.y = 0f;
        cone.transform.position = new Vector3(feet.x, feet.y + RingLift * .6f, feet.z);
        if (facing.sqrMagnitude > 1e-4f) cone.transform.rotation = Quaternion.LookRotation(facing.normalized, Vector3.up);
        cone.SetActive(true);
    }

    /// <summary>A flat fan on the grass, 120 degrees out to 40 m along its +z, see-through.</summary>
    GameObject MakeCone()
    {
        const int segments = 24;
        var vertices = new Vector3[segments + 2];
        var triangles = new int[segments * 3];
        vertices[0] = Vector3.zero;
        for (int i = 0; i <= segments; i++)
        {
            float a = Mathf.Lerp(-60f, 60f, i / (float)segments) * Mathf.Deg2Rad;
            vertices[i + 1] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 40f;
        }
        for (int i = 0; i < segments; i++)
        {
            triangles[i * 3] = 0; triangles[i * 3 + 1] = i + 1; triangles[i * 3 + 2] = i + 2;
        }
        var mesh = new Mesh { name = "sight-cone", vertices = vertices, triangles = triangles };
        mesh.RecalculateBounds();
        var go = new GameObject("SightCone");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = new Material(shader) { color = new Color(1f, 1f, 1f, .16f), renderQueue = 3090 };
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go;
    }

    /// <summary>Each player's circle moved to its feet, or all hidden.</summary>
    void Circles(MatchFeed.Frame f)
    {
        bool on = ViewerContext.Circles && !hidden() && f != null && f.players != null;
        int shownNow = on ? f.players.Length : 0;
        var bodies = on ? players() : null;
        Color home = on ? SideCircle(0, f, bodies) : default, away = on ? SideCircle(1, f, bodies) : default;
        for (int i = 0; i < shownNow; i++)
        {
            if (i >= circles.Count)
            {
                var made = MakeRing();
                made.name = "PlayerCircle";
                circles.Add(made);
            }
            var body = bodies != null && i < bodies.Length && bodies[i] != null ? bodies[i].transform : null;
            Vector3 feet = body != null ? body.position : f.players[i].position;
            circles[i].transform.position = new Vector3(feet.x, feet.y + RingLift * .8f, feet.z);
            circles[i].GetComponent<MeshRenderer>().sharedMaterial.color = f.players[i].team == 1 ? away : home;
            circles[i].SetActive(true);
        }
        for (int i = shownNow; i < circles.Count; i++) circles[i].SetActive(false);
    }

    /// <summary>A flat band on the grass, open in the middle (both faces drawn).</summary>
    GameObject MakeRing()
    {
        const int segments = 48;
        var vertices = new Vector3[segments * 2];
        var colors = new Color[segments * 2];
        var triangles = new int[segments * 6];
        for (int i = 0; i < segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            vertices[i * 2] = d * RingInner;
            vertices[i * 2 + 1] = d * RingOuter;
            colors[i * 2] = colors[i * 2 + 1] = Color.white;
            int n = (i + 1) % segments;
            triangles[i * 6] = i * 2; triangles[i * 6 + 1] = n * 2; triangles[i * 6 + 2] = i * 2 + 1;
            triangles[i * 6 + 3] = i * 2 + 1; triangles[i * 6 + 4] = n * 2; triangles[i * 6 + 5] = n * 2 + 1;
        }
        var mesh = new Mesh { name = "ringed-actor", vertices = vertices, colors = colors, triangles = triangles };
        mesh.RecalculateBounds();
        var go = new GameObject("RingedActor");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = new Material(shader) { color = RingColor, renderQueue = 3100 };
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go;
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || matchCamera == null || hidden()) return;
        var cam = matchCamera();
        var f = frame();
        if (cam == null || f == null || f.players == null) return;
        Collect(cam, f, players());
        float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1440f, Screen.height / 810f), .75f, 1.8f);
        labelStyle ??= new GUIStyle(GUI.skin.label)
        {
            richText = true,
            fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white },
        };
        tooltipStyle ??= new GUIStyle(GUI.skin.label) { wordWrap = false, normal = { textColor = Color.white } };
        labelStyle.fontSize = Mathf.RoundToInt(12f * scale);
        tooltipStyle.fontSize = Mathf.RoundToInt(12f * scale);
        cloudStyle ??= new GUIStyle(GUI.skin.label)
        {
            fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false,
            normal = { textColor = CloudWords },
        };
        cloudStyle.fontSize = Mathf.RoundToInt(11f * scale);
        // (each saying's cloud over its speaker's head, above its label's place, with a small tail to it)
        foreach (var tag in tags)
        {
            if (!ViewerContext.Clouds || string.IsNullOrEmpty(tag.saying)) continue;
            var size = cloudStyle.CalcSize(new GUIContent(tag.saying));
            // (on its label, or on its bars where it has none: a hidden bar's place filled, kam)
            float under = !string.IsNullOrEmpty(tag.label)
                ? tag.over - 3f * scale - labelStyle.CalcSize(new GUIContent(tag.label)).y
                : tag.over;
            var cloud = new Rect(tag.top.x - size.x / 2f - 6f * scale, under - 8f * scale - size.y - 4f * scale,
                size.x + 12f * scale, size.y + 4f * scale);
            cloud.x = Mathf.Clamp(cloud.x, 2f, Mathf.Max(2f, Screen.width - cloud.width - 2f));
            Fill(cloud, CloudColor);
            Fill(new Rect(tag.top.x - 3f * scale, cloud.yMax, 6f * scale, 4f * scale), CloudColor);
            Fill(new Rect(tag.top.x - 1.5f * scale, cloud.yMax + 4f * scale, 3f * scale, 3f * scale), CloudColor);
            GUI.Label(cloud, tag.saying, cloudStyle);
        }
        // (a short word over a Player a moment, how its tackle ended or "exhausted", over its cloud where it has one;
        // shown whether the clouds are or not: P11 ADR-0368)
        wordStyle ??= new GUIStyle(GUI.skin.label)
        {
            fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false,
            normal = { textColor = WordLetters },
        };
        wordStyle.fontSize = Mathf.RoundToInt(11f * scale);
        foreach (var tag in tags)
        {
            if (string.IsNullOrEmpty(tag.word)) continue;
            var size = wordStyle.CalcSize(new GUIContent(tag.word));
            float under = !string.IsNullOrEmpty(tag.label)
                ? tag.over - 3f * scale - labelStyle.CalcSize(new GUIContent(tag.label)).y
                : tag.over;
            if (ViewerContext.Clouds && !string.IsNullOrEmpty(tag.saying))
                under -= 16f * scale + cloudStyle.CalcSize(new GUIContent(tag.saying)).y;
            var wordBox = new Rect(tag.top.x - size.x / 2f - 5f * scale, under - 4f * scale - size.y - 2f * scale,
                size.x + 10f * scale, size.y + 2f * scale);
            wordBox.x = Mathf.Clamp(wordBox.x, 2f, Mathf.Max(2f, Screen.width - wordBox.width - 2f));
            Fill(wordBox, WordColor);
            GUI.Label(wordBox, tag.word, wordStyle);
        }
        {
            foreach (var tag in tags)
            {
                if (string.IsNullOrEmpty(tag.label)) continue;
                var size = labelStyle.CalcSize(new GUIContent(tag.label));
                // (on the bars shown over its head, a hidden bar's place filled: kam)
                var r = new Rect(tag.top.x - size.x / 2f - 3f * scale, tag.over - size.y - 3f * scale,
                    size.x + 6f * scale, size.y);
                Fill(r, new Color(0f, 0f, 0f, .55f));
                GUI.Label(r, tag.label, labelStyle);
            }
        }
        // (the pointer's place, the GUI's top-left origin; none while the left button swings the camera)
        if (!ViewerContext.PointerFree || Input.GetMouseButton(0)) return;
        Vector2 mouse = Input.mousePosition;
        if (mouse.x < 0f || mouse.y < 0f || mouse.x > Screen.width || mouse.y > Screen.height) return;
        var at = new Vector2(mouse.x, Screen.height - mouse.y);
        int picked = PointerPick.Nearest(bodies, at.x, at.y, PickRadius * scale);
        if (picked < 0) return;
        var text = new GUIContent(tags[picked].hover);
        var box = tooltipStyle.CalcSize(text) + new Vector2(16f, 10f) * scale;
        var place = new Rect(at.x + 14f * scale, at.y + 18f * scale, box.x, box.y);
        place.x = Mathf.Min(place.x, Screen.width - box.x - 4f);
        if (place.yMax > Screen.height - 4f) place.y = at.y - box.y - 8f * scale;
        Fill(place, new Color(.12f, .12f, .12f, .9f));
        GUI.Label(new Rect(place.x + 8f * scale, place.y + 5f * scale, box.x, box.y), text, tooltipStyle);
    }

    /// <summary>Each player's and official's line on the screen (feet to head, GUI pixels), its
    /// label's place and its words; those behind the camera left out.</summary>
    void Collect(Camera cam, MatchFeed.Frame f, FootballerVisual[] shown)
    {
        bodies.Clear();
        tags.Clear();
        for (int i = 0; i < f.players.Length; i++)
        {
            var p = f.players[i];
            var body = shown != null && i < shown.Length && shown[i] != null ? shown[i].transform : null;
            Vector3 feet = body != null ? body.position : p.position;
            float tall = body != null ? body.localScale.y : 1f;
            string label = ViewerLabels.PlayerLabel(p.side, p.number);
            // (what stands over its head: its side and number in a drill or when the page shows numbers, its
            // name when the page shows names; nothing otherwise)
            string over = ViewerLabels.Marked(ViewerLabels.OverHead(label, p.displayName, ViewerContext.Labels || ViewerContext.Numbers,
                ViewerContext.Names), p.captain, p.cautioned, p.bot);
            Add(cam, feet, tall, over, ViewerLabels.HoverText(p.displayName, label, "player"), p.saying, bars?.Invoke(i, false) ?? 0,
                p.tag);
        }
        if (f.figures != null)
            for (int i = 0; i < f.figures.Length; i++)
            {
                var figure = f.figures[i];
                Add(cam, figure.position, 1f, "", ViewerLabels.HoverText(figure.displayName, "", figure.kind), figure.saying,
                    bars?.Invoke(i, true) ?? 0);
            }
    }

    void Add(Camera cam, Vector3 feet, float tall, string label, string hover, string saying, int barsShown, string word = null)
    {
        var foot = cam.WorldToViewportPoint(feet);
        var head = cam.WorldToViewportPoint(feet + Vector3.up * BodyHeight * tall);
        var top = cam.WorldToViewportPoint(feet + Vector3.up * LabelHeight * tall);
        if (foot.z <= 0f || head.z <= 0f) return;
        Vector2 Gui(Vector3 v) => new Vector2(v.x * Screen.width, (1f - v.y) * Screen.height);
        Vector2 footAt = Gui(foot), headAt = Gui(head);
        bodies.Add((footAt.x, footAt.y, headAt.x, headAt.y));
        var mark = Gui(top);
        float s = BarStack.Final(BarStack.Scale(Screen.safeArea), BarStack.Size(cam, feet + Vector3.up * LabelHeight * tall));
        tags.Add((label, hover, mark, saying, BarStack.Top(mark.y, barsShown, s), word));
    }

    static void Fill(Rect r, Color color)
    {
        var before = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = before;
    }
}
