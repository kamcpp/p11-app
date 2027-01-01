using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>V4.9.2 runtime theme shared by the desktop and phone panels.</summary>
public static class P11Design
{
    public const int Target = 48;
    public const int IconSize = 22;
    public const float NoticeSeconds = 3.2f;

    // A separate decoration leaves names as plain text and out of the picking path.
    internal static VisualElement Mark()
    {
        var mark = new VisualElement { pickingMode = PickingMode.Ignore };
        mark.AddToClassList("p11-mark");
        mark.generateVisualContent += DrawMark;
        return mark;
    }

    static void DrawMark(MeshGenerationContext context)
    {
        var pen = context.painter2D;
        var style = context.visualElement.resolvedStyle;
        pen.strokeColor = style.color;
        float unit = style.height / 16;
        pen.lineWidth = 3 * unit;
        pen.BeginPath();
        pen.MoveTo(new Vector2(2, 15) * unit);
        pen.LineTo(new Vector2(8, 1) * unit);
        pen.MoveTo(new Vector2(9, 15) * unit);
        pen.LineTo(new Vector2(15, 1) * unit);
        pen.Stroke();
    }

    /// <summary>Tokens.uss's --ink: what stands on a cyan button.</summary>
    static readonly Color Ink = new Color32(0x11, 0x12, 0x1D, 0xFF);

    internal static void DrawAction(MeshGenerationContext context)
    {
        var b = (Button)context.visualElement;
        bool primary = b.ClassListContains("button");
        bool working = b.ClassListContains("working");
        if (!primary && !working) return;
        var pen = context.painter2D;
        pen.strokeColor = b.resolvedStyle.color;
        if (primary && b.panel?.focusController.focusedElement == b && b.enabledInHierarchy)
        {
            // Leave cyan visible on both sides of the dark inset ring.
            Ring(context, 4, 2);
        }
        if (primary && !working)
        {
            // Light leading edge of the primary action, inside the reserved focus border.
            pen.strokeColor = new Color(0, .30f, .34f, .34f);
            pen.lineWidth = 4;
            pen.BeginPath();
            pen.MoveTo(new Vector2(2, 0));
            pen.LineTo(new Vector2(2, b.layout.height - 4));
            pen.Stroke();
            // (not the text's color: that fades in from light, and the arrow, drawn once, kept a shade on the way; P11 todo 2.30)
            pen.strokeColor = Ink;
        }
        var rect = b.contentRect;
        float width = b.MeasureTextSize(b.text, 0, VisualElement.MeasureMode.Undefined,
            0, VisualElement.MeasureMode.Undefined).x;
        float x = Mathf.Min(rect.xMax, rect.center.x + width / 2) + 9;
        float y = rect.center.y;
        if (working)
        {
            // The label reserves 18 extra points at the leading edge for the three strokes.
            float start = Mathf.Max(4, rect.center.x - width / 2 - 18);
            pen.lineWidth = 2;
            pen.BeginPath();
            for (int i = 0; i < 3; i++)
            {
                float left = start + i * 4;
                pen.MoveTo(new Vector2(left, y + 5));
                pen.LineTo(new Vector2(left + 4, y - 5));
            }
            pen.Stroke();
            return;
        }
        pen.lineWidth = 3.2f;
        pen.lineJoin = LineJoin.Miter;
        pen.BeginPath();
        pen.MoveTo(new Vector2(x, y - 5));
        pen.LineTo(new Vector2(x + 6, y));
        pen.LineTo(new Vector2(x, y + 5));
        pen.Stroke();
    }

    static void Ring(MeshGenerationContext context, float inset, float width)
    {
        var pen = context.painter2D;
        var bounds = context.visualElement.layout;
        pen.lineWidth = width;
        pen.BeginPath();
        pen.MoveTo(new Vector2(inset, inset));
        pen.LineTo(new Vector2(bounds.width - inset, inset));
        pen.LineTo(new Vector2(bounds.width - inset, bounds.height - inset));
        pen.LineTo(new Vector2(inset, bounds.height - inset));
        pen.ClosePath();
        pen.Stroke();
    }

    public static void Configure(PanelSettings panel)
    {
        panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("P11/P11Theme");
        panel.textSettings = Resources.Load<PanelTextSettings>("P11/Typography");
    }

    public static void Apply(VisualElement root)
    {
        root.AddToClassList("p11");
        P11Motion.Refresh(root);
        AppDialog.Watch(root);
        P11Dropdown.Watch(root);
        root.RegisterCallback<FocusInEvent>(evt => (evt.target as Button)?.MarkDirtyRepaint());
        root.RegisterCallback<FocusOutEvent>(evt => (evt.target as Button)?.MarkDirtyRepaint());
        root.styleSheets.Add(Resources.Load<StyleSheet>("P11/App"));
        root.styleSheets.Add(Resources.Load<StyleSheet>("P11/Components"));
        root.styleSheets.Add(Resources.Load<StyleSheet>("P11/Screens"));
    }
}

/// <summary>Monochrome masks rendered from the 24-unit icon catalog. Tint follows the control state.</summary>
public static class P11Icons
{
    public const string Watch = "watch", Clubs = "clubs", Wallet = "wallet", Leagues = "leagues-and-cups",
        Market = "market", Info = "info", Account = "account", Bell = "bell", Close = "close", Error = "alert",
        Invitations = "invitations", Warning = "alert", Refresh = "refresh", Youth = "youth", Groups = "group";

    public static VisualElement Of(string name, int size = P11Design.IconSize)
    {
        var icon = new VisualElement { pickingMode = PickingMode.Ignore };
        icon.AddToClassList("icon");
        icon.style.width = icon.style.height = size;
        if (name == Info) icon.generateVisualContent += DrawInfo;
        else icon.style.backgroundImage = Resources.Load<Texture2D>("P11/Icons/" + name);
        return icon;
    }

    static void DrawInfo(MeshGenerationContext context)
    {
        var pen = context.painter2D;
        var center = context.visualElement.contentRect.center;
        float unit = center.x / 11;
        pen.strokeColor = pen.fillColor = context.visualElement.resolvedStyle.color;
        pen.lineWidth = 1.8f * unit;
        pen.BeginPath();
        pen.Arc(center, 9 * unit, 0, 360);
        pen.Stroke();
        pen.BeginPath();
        pen.Arc(center + Vector2.down * (4 * unit), 1.35f * unit, 0, 360);
        pen.Fill();
        pen.lineWidth = 2.3f * unit;
        pen.BeginPath();
        pen.MoveTo(center - Vector2.up * unit);
        pen.LineTo(center + Vector2.up * (5 * unit));
        pen.Stroke();
    }

    public static Button Action(string name, string label, Action click, string role = null)
    {
        var button = new Button(click) { tooltip = label };
        button.AddToClassList("icon-button");
        if (role != null) button.AddToClassList(role);
        button.Add(Of(name));
        return button;
    }
}
