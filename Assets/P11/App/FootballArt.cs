using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Decorative artwork. Only the illustration region of the approved sheets is sampled.
/// All names, scores, actions and team identifiers are live UI Toolkit controls.</summary>
public sealed class FootballArt : VisualElement
{
    readonly Texture2D texture;
    readonly bool entry;

    public FootballArt(bool signIn)
    {
        entry = signIn;
        texture = Resources.Load<Texture2D>(entry ? "P11/EntryArt" : "P11/LiveArt");
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.top = style.left = style.right = style.bottom = 0;
        generateVisualContent += Paint;
    }

    void Paint(MeshGenerationContext ctx)
    {
        if (texture == null) return;
        float w = contentRect.width, h = contentRect.height;
        if (w <= 1 || h <= 1) return;
        float aspect = entry ? 1040f / 941 : 948f / 536;
        float width = Mathf.Min(w, h * aspect);
        float height = width / aspect;
        float x = w - width + (entry ? 0 : Mathf.Min(60, w * .15f)), y = entry ? (h - height) * .5f : 0;
        float u = entry ? 632f / 1672 : 724f / 1672;
        float v = entry ? 1 : 536f / 941;
        float fade = entry ? .28f : Mathf.Clamp((w * .61f - x) / width, .13f, .65f);
        float solid = entry ? .48f : Mathf.Min(1, fade + .30f);
        var mesh = ctx.Allocate(16, 54, texture);
        for (int j = 0; j < 4; j++)
        {
            float t = j == 0 ? 0 : j == 1 ? .06f : j == 2 ? .72f : 1;
            for (int i = 0; i < 4; i++)
            {
                float s = i == 0 ? 0 : i == 1 ? fade : i == 2 ? solid : 1;
                float alpha = i == 0 ? 0 : i == 1 ? .19f : 1;
                if (entry && j == 3) alpha = 0;
                if (entry && j == 0) alpha *= .55f;
                mesh.SetNextVertex(new Vertex
                {
                    position = new Vector3(x + s * width, y + t * height, Vertex.nearZ),
                    uv = new Vector2(Mathf.Lerp(u, 1, s), 1 - t * v),
                    tint = new Color(1, 1, 1, alpha)
                });
                if (j == 0 || i == 0) continue;
                ushort a = (ushort)(j * 4 + i - 5);
                mesh.SetNextIndex(a); mesh.SetNextIndex((ushort)(a + 1)); mesh.SetNextIndex((ushort)(a + 4));
                mesh.SetNextIndex((ushort)(a + 4)); mesh.SetNextIndex((ushort)(a + 1)); mesh.SetNextIndex((ushort)(a + 5));
            }
        }
    }

    // Subtle halfway line and penalty area for data cards where a portrait would imply a specific player.
    public static void Pitch(VisualElement card)
    {
        card.generateVisualContent += ctx =>
        {
            var p = ctx.painter2D;
            float w = card.contentRect.width, h = card.contentRect.height;
            if (w < 1 || h < 1) return;
            Vector2 At(float x, float y) => new Vector2(w * .58f + h * (x - .68f * y), h * (.5f + y));
            void Line(float x, float y, float x2, float y2)
            {
                p.BeginPath(); p.MoveTo(At(x, y)); p.LineTo(At(x2, y2)); p.Stroke();
            }
            p.lineWidth = 1;
            p.strokeColor = new Color(.32f, .85f, .93f, .045f);
            Line(0, -.5f, 0, .5f);
            for (int i = 0; i < 3; i++)
            {
                float a = .84f + i * .24f, b = .35f - i * .09f;
                Line(a, -b, a, b); Line(a, b, 1.5f, b); Line(a, -b, 1.5f, -b);
            }
            p.BeginPath();
            for (int i = 0; i <= 36; i++)
            {
                float angle = i * Mathf.PI / 18;
                var point = At(.23f * Mathf.Cos(angle), .22f * Mathf.Sin(angle));
                if (i == 0) p.MoveTo(point); else p.LineTo(point);
            }
            p.Stroke();
        };
    }
}
