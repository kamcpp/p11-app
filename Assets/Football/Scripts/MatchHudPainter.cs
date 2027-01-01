using System.Collections.Generic;
using UnityEngine;

/// <summary>Draws the same pixel-space HUD over a camera target or the backbuffer.</summary>
internal sealed class MatchHudPainter
{
    struct TextEntry
    {
        public Rect bounds;
        public string text;
        public Color color;
        public int size;
        public TextAnchor align;
        public FontStyle style;
    }

    static readonly Vector2[] Ring = MakeRing();
    static readonly int ImageColor = Shader.PropertyToID("_ImageColor");
    readonly List<TextEntry> entries = new List<TextEntry>(40);
    readonly List<(Rect bounds,Texture2D texture)> images = new List<(Rect,Texture2D)>(2);
    Material material;
    Font font;
    RenderTexture previous;

    // The first request initializes the dynamic font atlas. Request just the
    // common percentage glyphs here. Other sizes and labels still load on demand.
    internal void PreparePercentages()
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font != null) font.RequestCharactersInTexture("0123456789%…", 7, FontStyle.Bold);
    }

    public bool Begin(RenderTexture target, int width, int height)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            return false;
        if (material == null)
        {
            var shader = Resources.Load<Shader>("MatchHud");
            if (shader == null || !shader.isSupported) return false;
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        previous = RenderTexture.active;
        RenderTexture.active = target;
        entries.Clear();
        images.Clear();
        GL.PushMatrix();
        GL.LoadPixelMatrix(0, width, height, 0);
        material.mainTexture = Texture2D.whiteTexture;
        material.SetFloat(ImageColor,0);
        material.SetPass(0);
        GL.Begin(GL.TRIANGLES);
        return true;
    }

    public void End()
    {
        GL.End();
        if (images.Count>0)
        {
            material.SetFloat(ImageColor,1);
            foreach (var image in images)
            {
                material.mainTexture=image.texture;
                material.SetPass(0);
                GL.Begin(GL.TRIANGLES);
                GL.Color(Color.white);
                Rect r=image.bounds;
                Quad(new Vector2(r.xMin,r.yMin),new Vector2(r.xMax,r.yMin),
                    new Vector2(r.xMin,r.yMax),new Vector2(r.xMax,r.yMax),
                    Vector2.up,Vector2.one,Vector2.zero,Vector2.right);
                GL.End();
            }
            material.SetFloat(ImageColor,0);
        }
        if (font != null && entries.Count != 0)
        {
            foreach (var entry in entries)
                font.RequestCharactersInTexture(entry.text + "…", entry.size, entry.style);
            material.mainTexture = font.material.mainTexture;
            material.SetPass(0);
            GL.Begin(GL.TRIANGLES);
            foreach (var entry in entries) DrawText(entry);
            GL.End();
        }
        GL.PopMatrix();
        RenderTexture.active = previous;
    }

    public void Dispose()
    {
        if (material != null) Object.Destroy(material);
    }

    public void Image(Rect bounds,Texture2D texture)
    {
        if (texture) images.Add((bounds,texture));
    }

    public void Fill(Rect rect, Color color)
    {
        GL.Color(color);
        Quad(new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin),
            new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMax, rect.yMax),
            Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
    }

    public void Stroke(Rect rect, float width, Color color)
    {
        Fill(new Rect(rect.x, rect.y, rect.width, width), color);
        Fill(new Rect(rect.x, rect.yMax - width, rect.width, width), color);
        Fill(new Rect(rect.x, rect.y + width, width, rect.height - 2f * width), color);
        Fill(new Rect(rect.xMax - width, rect.y + width, width, rect.height - 2f * width), color);
    }

    public void Rounded(Rect rect, float radius, Color color)
    {
        radius = Mathf.Min(radius, .5f * Mathf.Min(rect.width, rect.height));
        Fill(new Rect(rect.x + radius, rect.y, rect.width - 2f * radius, rect.height), color);
        Fill(new Rect(rect.x, rect.y + radius, radius, rect.height - 2f * radius), color);
        Fill(new Rect(rect.xMax - radius, rect.y + radius, radius, rect.height - 2f * radius), color);
        GL.Color(color);
        for (int corner = 0; corner < 4; corner++)
        {
            var center = new Vector2(corner == 0 || corner == 3 ? rect.xMax - radius : rect.x + radius,
                corner < 2 ? rect.yMax - radius : rect.y + radius);
            for (int i = corner * 8; i < (corner + 1) * 8; i++)
                Triangle(center, center + radius * Ring[i], center + radius * Ring[i + 1]);
        }
    }

    public void Circle(Vector2 center, float radius, Color color, float stroke = 0f)
    {
        GL.Color(color);
        int step = radius < 6f ? 2 : 1;
        for (int i = 0; i < 32; i += step)
        {
            Vector2 from = Ring[i] * radius;
            Vector2 to = Ring[i + step] * radius;
            if (stroke > 0f)
            {
                float inside = (radius - stroke) / radius;
                Quad(center + from, center + to, center + from * inside, center + to * inside,
                    Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            }
            else Triangle(center, center + from, center + to);
        }
    }

    public void Text(Rect bounds, string text, float size, Color color,
        TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold)
    {
        if (string.IsNullOrEmpty(text)) return;
        entries.Add(new TextEntry {
            text = text, bounds = bounds, size = Mathf.Max(7, Mathf.RoundToInt(size)), color = color, align = align, style = style,
        });
    }

    void DrawText(TextEntry entry)
    {
        int advance = 0, minY = 0, maxY = 0;
        int fittedLength = 0, fittedAdvance = 0;
        font.GetCharacterInfo('…', out var ellipsis, entry.size, entry.style);
        for (int i = 0; i < entry.text.Length; i++)
        {
            if (!font.GetCharacterInfo(entry.text[i], out var glyph, entry.size, entry.style)) continue;
            advance += glyph.advance;
            if (advance + ellipsis.advance <= entry.bounds.width)
            {
                fittedLength = i + 1;
                fittedAdvance = advance;
            }
            minY = Mathf.Min(minY, glyph.minY);
            maxY = Mathf.Max(maxY, glyph.maxY);
        }
        bool truncated = advance > entry.bounds.width;
        if (truncated && ellipsis.advance > entry.bounds.width) return;
        int length = truncated ? fittedLength : entry.text.Length;
        if (truncated) advance = fittedAdvance + ellipsis.advance;
        float x = entry.align == TextAnchor.MiddleLeft ? entry.bounds.xMin :
            entry.align == TextAnchor.MiddleRight ? entry.bounds.xMax - advance : entry.bounds.center.x - advance * .5f;
        float baseline = entry.bounds.center.y + (minY + maxY) * .5f;
        GL.Color(entry.color);
        for (int i = 0; i < length; i++)
        {
            if (!font.GetCharacterInfo(entry.text[i], out var glyph, entry.size, entry.style)) continue;
            Glyph(x, baseline, glyph);
            x += glyph.advance;
        }
        if (truncated) Glyph(x, baseline, ellipsis);
    }

    static void Glyph(float x, float baseline, CharacterInfo glyph)
    {
        float left = x + glyph.minX, right = x + glyph.maxX;
        float top = baseline - glyph.maxY, bottom = baseline - glyph.minY;
        Quad(new Vector2(left, top), new Vector2(right, top), new Vector2(left, bottom), new Vector2(right, bottom),
            glyph.uvTopLeft, glyph.uvTopRight, glyph.uvBottomLeft, glyph.uvBottomRight);
    }

    static void Quad(Vector2 topLeft, Vector2 topRight, Vector2 bottomLeft, Vector2 bottomRight,
        Vector2 uvTopLeft, Vector2 uvTopRight, Vector2 uvBottomLeft, Vector2 uvBottomRight)
    {
        Vertex(topLeft, uvTopLeft); Vertex(topRight, uvTopRight); Vertex(bottomLeft, uvBottomLeft);
        Vertex(topRight, uvTopRight); Vertex(bottomRight, uvBottomRight); Vertex(bottomLeft, uvBottomLeft);
    }

    static void Triangle(Vector2 a, Vector2 b, Vector2 c)
    {
        Vertex(a, Vector2.zero); Vertex(b, Vector2.zero); Vertex(c, Vector2.zero);
    }

    static void Vertex(Vector2 point, Vector2 uv)
    {
        GL.TexCoord2(uv.x, uv.y);
        GL.Vertex3(point.x, point.y, 0f);
    }

    static Vector2[] MakeRing()
    {
        var ring = new Vector2[33];
        for (int i = 0; i < ring.Length; i++)
        {
            float angle = i * (2f * Mathf.PI / 32f);
            ring[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return ring;
    }
}
