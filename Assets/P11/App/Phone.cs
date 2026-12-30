// The p11-app on a phone (phase 1.7, ADR-0428): its pages upright and the Match sideways, one unit of the layout one
// point of the phone, clear of its notch and its home bar. The phone's own look is the .phone block of App.uss; the
// desktop's stays as it is.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public static class Phone
{
    /// <summary>On a phone; on a desktop too with the development argument <c>-p11Phone 1</c>, to see its layout.</summary>
    public static bool On { get; private set; }

    static readonly List<VisualElement> padded = new List<VisualElement>();
    static PanelSettings panel;
    static Rect area;
    static Vector2Int screen;

    public static void Use(PanelSettings settings, VisualElement root, bool asked)
    {
        On = Application.isMobilePlatform || asked;
        if (!On) return;
        panel = settings;
        panel.scaleMode = PanelScaleMode.ConstantPixelSize;
        root.AddToClassList("phone");
        Tick();
    }

    /// <summary>The screen's pixels a point: a phone's 3 or 2 by its density, never so many that the narrow side has under
    /// 320 points.</summary>
    public static float Scale(int width, int height, float dpi)
    {
        float narrow = Mathf.Min(width, height);
        float scale = dpi > 0 ? Mathf.Max(1f, Mathf.Round(dpi / 160f)) : narrow / 393f;
        return Mathf.Max(.5f, Mathf.Min(scale, narrow / 320f));
    }

    /// <summary>An element of the whole screen, its content kept clear of the notch and the home bar.</summary>
    public static void Pad(VisualElement e)
    {
        if (!On) return;
        e.RegisterCallback<AttachToPanelEvent>(_ => { if (!padded.Contains(e)) padded.Add(e); Apply(e); });
        e.RegisterCallback<DetachFromPanelEvent>(_ => padded.Remove(e));
        if (e.panel == null) return;
        if (!padded.Contains(e)) padded.Add(e);
        Apply(e);
    }

    static void Apply(VisualElement e)
    {
        float s = panel.scale;
        // (absolute children take no padding: such a layer is moved in by its own edges instead)
        bool layer = e.ClassListContains("inset");
        float left = area.xMin / s, right = (screen.x - area.xMax) / s, top = (screen.y - area.yMax) / s, bottom = area.yMin / s;
        if (layer) { e.style.left = left; e.style.right = right; e.style.top = top; e.style.bottom = bottom; }
        else
        {
            e.style.paddingLeft = left;
            e.style.paddingRight = right;
            // (the Match's bar is at the top only)
            if (e.ClassListContains("viewer-bar")) return;
            e.style.paddingTop = top;
            e.style.paddingBottom = bottom;
        }
    }

    /// <summary>The scale and the edges again when the screen turned (each frame; nothing done when nothing changed).</summary>
    public static void Tick()
    {
        if (!On || (area == Screen.safeArea && screen.x == Screen.width && screen.y == Screen.height)) return;
        area = Screen.safeArea;
        screen = new Vector2Int(Screen.width, Screen.height);
        panel.scale = Scale(screen.x, screen.y, Application.isMobilePlatform ? Screen.dpi : 0);
        foreach (var e in padded) Apply(e);
    }

    static bool? sideways;

    /// <summary>The screen turned: sideways for the Match (either way round), upright for the pages (kam).</summary>
    public static void Turn(MonoBehaviour on, bool match)
    {
        if (!Application.isMobilePlatform || sideways == match) return;
        sideways = match;
        Screen.autorotateToPortrait = !match;
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = Screen.autorotateToLandscapeRight = match;
        Screen.orientation = match ? ScreenOrientation.LandscapeLeft : ScreenOrientation.Portrait;
        if (match) on.StartCoroutine(EitherWay());
    }

    static IEnumerator EitherWay()
    {
        yield return new WaitForSecondsRealtime(1f);
        if (sideways == true) Screen.orientation = ScreenOrientation.AutoRotation;
    }
}
