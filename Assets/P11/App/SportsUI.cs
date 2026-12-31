using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Reusable page structures. Layout follows the available panel width, including split views.</summary>
public static class SportsUI
{
    public static VisualElement Group(string role, params VisualElement[] children)
    {
        var group = new VisualElement();
        group.AddToClassList(role);
        foreach (var child in children) group.Add(child);
        return group;
    }

    // Keep source and focus order when columns stack in narrow panels.
    public static VisualElement Split(VisualElement main, VisualElement side, int share = 62, int breakpoint = 780)
    {
        var row = Group("split-view", main, side);
        row.RegisterCallback<GeometryChangedEvent>(_ =>
        {
            bool across = row.contentRect.width >= breakpoint;
            row.EnableInClassList("across", across);
            main.style.width = Length.Percent(across ? share : 100);
            side.style.width = Length.Percent(across ? 100 - share : 100);
        });
        return row;
    }

    public static string Words(string id)
    {
        var words = Fmt.Words(id);
        return words.Length > 0 ? char.ToUpperInvariant(words[0]) + words.Substring(1) : words;
    }

    public static VisualElement Metric(string title, string value)
    {
        var metric = Group("metric", Kit.Text(title, "metric-label"), Kit.Text(value, "metric-value"));
        metric.EnableInClassList("score-metric", title == "Score");
        return metric;
    }

    public static VisualElement Meter(float fraction)
    {
        var fill = Group("fitness-fill");
        fill.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100);
        return Group("fitness-track", fill);
    }

    public static void Columns(VisualElement group, int max, float minWidth, float gap = 12)
    {
        group.AddToClassList("adaptive-grid");
        group.RegisterCallback<GeometryChangedEvent>(e =>
        {
            float width = group.contentRect.width;
            if (width <= 0) return;
            int n = Mathf.Clamp(Mathf.FloorToInt((width + gap) / (minWidth + gap)), 1, Mathf.Min(max, Mathf.Max(1, group.childCount)));
            // Four items read as two pairs rather than a single orphan on the second line.
            if (max == 4 && group.childCount == 4 && n == 3) n = 2;
            // Leave two points for rounding in panels scaled to fractional pixels.
            float cell = n == 1 ? width : Mathf.Floor((width + gap) / n) - gap - 2;
            for (int i = 0; i < group.childCount; i++)
            {
                var item = group[i];
                item.style.width = cell;
                item.style.marginRight = i % n == n - 1 ? 0 : gap;
                item.style.marginBottom = gap;
            }
        });
    }

    public static void Field(MeshGenerationContext ctx)
    {
        var p = ctx.painter2D;
        float w = ctx.visualElement.layout.width - 22, h = ctx.visualElement.layout.height - 22;
        Vector2 At(float x, float y) => new Vector2(11 + x * w, 11 + y * h);
        if (ctx.visualElement.ClassListContains("formation-board"))
        {
            for (int i = 0; i < 10; i++)
            {
                p.fillColor = new Color(.1f, .33f, .37f, i % 2 == 0 ? .08f : .19f);
                p.BeginPath();
                p.MoveTo(At(0, i / 10f)); p.LineTo(At(1, i / 10f));
                p.LineTo(At(1, (i + 1) / 10f)); p.LineTo(At(0, (i + 1) / 10f));
                p.ClosePath(); p.Fill();
            }
        }
        p.strokeColor = new Color(.53f, .97f, .92f, .27f);
        p.lineWidth = 1;
        void Box(float x, float y, float a, float b)
        {
            p.BeginPath(); p.MoveTo(At(x, y)); p.LineTo(At(a, y));
            p.LineTo(At(a, b)); p.LineTo(At(x, b)); p.ClosePath(); p.Stroke();
        }
        Box(0, 0, 1, 1);
        for (int i = 0; i < 4; i++)
        {
            p.BeginPath();
            p.Arc(At(i == 0 || i == 3 ? 0 : 1, i < 2 ? 0 : 1), w * .019f, i * 90, (i + 1) * 90);
            p.Stroke();
        }
        p.BeginPath(); p.MoveTo(At(0, .5f)); p.LineTo(At(1, .5f)); p.Stroke();
        p.BeginPath(); p.Arc(At(.5f, .5f), Mathf.Min(w, h) * .11f, 0, 360); p.Stroke();
        foreach (float end in new[] { 0f, 1f })
        {
            Box(.21f, end, .79f, end == 0 ? .16f : .84f);
            Box(.36f, end, .64f, end == 0 ? .055f : .945f);
        }
    }
}
