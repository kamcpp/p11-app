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
    internal static float PixelsPerPoint => On && panel != null ? panel.scale : 1f;
    static Rect area;
    static Vector2Int screen;

    public static void Use(PanelSettings settings, VisualElement root, bool asked)
    {
        On = Application.isMobilePlatform || asked;
        panel = settings;
        if (!On)
        {
            Tick();
            return;
        }
        panel.scaleMode = PanelScaleMode.ConstantPixelSize;
        root.AddToClassList("phone");
        OnlyTouched(root);
#if UNITY_ANDROID && !UNITY_EDITOR
        KeptAsTyped(root);
#endif
        Tick();
    }

    /// <summary>A text box takes the focus, and so opens the keyboard, only by a touch (kam: "from time to time the keyboard
    /// show up on my phone"): Unity's own moves of the focus, a game controller's, are not taken, and a focus with no
    /// touch just before it is given back.</summary>
    static void OnlyTouched(VisualElement root)
    {
        float touched = float.NegativeInfinity;
        root.RegisterCallback<PointerDownEvent>(_ => touched = Time.unscaledTime, TrickleDown.TrickleDown);
        root.RegisterCallback<PointerUpEvent>(_ => touched = Time.unscaledTime, TrickleDown.TrickleDown);
        root.RegisterCallback<NavigationMoveEvent>(e =>
        {
            root.focusController?.IgnoreEvent(e);
            e.StopImmediatePropagation();
        }, TrickleDown.TrickleDown);
        root.RegisterCallback<FocusInEvent>(e =>
        {
            var at = e.target as VisualElement;
            var box = at as TextField ?? at?.GetFirstAncestorOfType<TextField>();
            if (box == null || Time.unscaledTime - touched < 1f) return;
            Debug.Log("[p11] a text box took the focus with no touch: given back");
            box.schedule.Execute(() => box.Blur());
        }, TrickleDown.TrickleDown);
    }

    /// <summary>What was typed stays when Android's back puts the keyboard away: Unity takes that as a cancel and brings the old text
    /// back (P11 todo 2.1.6).</summary>
    static void KeptAsTyped(VisualElement root)
    {
        TextField box = null;
        TouchScreenKeyboard keyboard = null;
        string typed = null;
        root.schedule.Execute(() =>
        {
            if (keyboard != null && keyboard.status != TouchScreenKeyboard.Status.Visible)
            {
                if (keyboard.status == TouchScreenKeyboard.Status.Canceled && typed != null)
                {
                    var (into, text) = (box, typed);
                    into.schedule.Execute(() => into.value = text).StartingIn(100);
                }
                (box, keyboard, typed) = (null, null, null);
                return;
            }
            if (root.focusController?.focusedElement is TextField now && now.touchScreenKeyboard is TouchScreenKeyboard open
                && open.status == TouchScreenKeyboard.Status.Visible)
                (box, keyboard, typed) = (now, open, open.text);
        }).Every(30);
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

    // Screen.safeArea uses bottom-left device pixels. Panel coordinates start at the top left.
    internal static Rect SafeBounds => new Rect(area.xMin / panel.scale, (screen.y - area.yMax) / panel.scale,
        area.width / panel.scale, area.height / panel.scale);

    internal static event System.Action SafeAreaChanged;

    static void Apply(VisualElement e)
    {
        var safe = SafeBounds;
        // (absolute children take no padding: such a layer is moved in by its own edges instead)
        bool layer = e.ClassListContains("inset");
        float left = safe.xMin, right = screen.x / panel.scale - safe.xMax;
        float top = safe.yMin, bottom = screen.y / panel.scale - safe.yMax;
        if (layer) { e.style.left = left; e.style.right = right; e.style.top = top; e.style.bottom = bottom; }
        else
        {
            e.style.paddingLeft = left;
            e.style.paddingRight = right;
            // (the Match's bar is at the top only)
            if (e.ClassListContains("viewer-bar")) { e.style.top = top; return; }
            e.style.paddingTop = top;
            e.style.paddingBottom = bottom;
        }
    }

    /// <summary>The scale and the edges again when the screen turned (each frame; nothing done when nothing changed).</summary>
    public static void Tick()
    {
        if (!On)
        {
            // Let compact layouts take over before a small window scales text below its design size.
            var target = panel.targetTexture;
            int width = target ? target.width : Screen.width, height = target ? target.height : Screen.height;
            var mode = width / (float)panel.referenceResolution.x + height / (float)panel.referenceResolution.y < 2f
                ? PanelScaleMode.ConstantPixelSize : PanelScaleMode.ScaleWithScreenSize;
            if (panel.scaleMode != mode) panel.scaleMode = mode;
            return;
        }
        if (area == Screen.safeArea && screen.x == Screen.width && screen.y == Screen.height) return;
        area = Screen.safeArea;
        screen = new Vector2Int(Screen.width, Screen.height);
        panel.scale = Scale(screen.x, screen.y, Application.isMobilePlatform ? Screen.dpi : 0);
        foreach (var e in padded) Apply(e);
        SafeAreaChanged?.Invoke();
    }

#if UNITY_IOS && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern int p11_audio_playback();
#endif

    /// <summary>The Match heard even in Silent Mode (kam: "play the sound even in silent mode"), beside the User's music:
    /// Unity's own sound on iOS is the kind the phone mutes. Set as a Match opens, and again when the app comes back.</summary>
    public static void HeardInSilentMode()
    {
#if UNITY_IOS && !UNITY_EDITOR
        int refused = p11_audio_playback();
        Debug.Log(refused == 0 ? "[p11] the sound plays in Silent Mode too" : $"[p11] the sound's category refused: {refused}");
#endif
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
