using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>V4.9.2 artwork. Use decorative textures only, keeping each control and value live.</summary>
public static class TeamArt
{
    public static VisualElement Image(string asset, string role)
    {
        var image = new VisualElement { pickingMode = PickingMode.Ignore };
        image.AddToClassList(role);
        image.style.backgroundImage = Resources.Load<Texture2D>("P11/Art/" + asset);
        image.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        return image;
    }

    public static (Color shirt, Color trim) Palette(JToken kit, bool keeper = false, bool youth = false)
    {
        if (keeper) return (new Color32(91, 55, 141, 255), new Color32(213, 165, 255, 255));
        if (kit is JObject colors && TeamLook.ColorOf((string)colors["primary"]) is Color primary)
            return (primary, TeamLook.ColorOf((string)colors["secondary"]) ?? Color.white);
        if (youth) return (new Color32(236, 237, 246, 255), new Color32(121, 43, 160, 255));
        return (new Color32(6, 49, 75, 255), new Color32(23, 230, 229, 255));
    }

    public static (Color ink, Color field) Lettering(Color shirt)
    {
        var dark = (Color)new Color32(8, 14, 26, 255);
        float Contrast(Color a, Color b)
        {
            float x = MatchStyle.Luminance(a) + .05f, y = MatchStyle.Luminance(b) + .05f;
            return Mathf.Max(x, y) / Mathf.Min(x, y);
        }
        bool light = Contrast(shirt, Color.white) >= Contrast(shirt, dark);
        Color ink = light ? Color.white : dark, field = shirt;
        for (int i = 1; i <= 100 && Contrast(field, ink) < 6; i++)
            field = Color.Lerp(shirt, light ? Color.black : Color.white, i / 100f);
        return (ink, field);
    }

    public static VisualElement Jersey(JToken kit, bool youth = false, string number = null, bool keeper = false)
    {
        bool back = number != null;
        var (shirt, trim) = Palette(kit, keeper, youth);
        var (ink, field) = Lettering(shirt);
        bool custom = !keeper && kit is JObject colors && TeamLook.ColorOf((string)colors["primary"]) != null;
        string asset = keeper ? "keeper" : (youth ? "youth" : "home") + (back ? "" : "Front");
        string side = back ? "back" : "front";
        var jersey = Image(custom ? side + "Base" : asset, back ? "jersey" : "team-strip");
        if (custom)
        {
            jersey.style.unityBackgroundImageTintColor = back ? field : shirt;
            var edge = Image(side + "Trim", "strip-trim");
            edge.style.unityBackgroundImageTintColor = trim;
            edge.StretchToParentSize();
            jersey.Add(edge);
        }
        if (back)
        {
            var label = Kit.Text(number, "kit-number");
            label.style.color = ink;
            jersey.Add(label);
        }
        return jersey;
    }

    // UV windows sample only the two fabric illustrations on the approved clubs sheet.
    public static VisualElement Fabric(JToken kit)
    {
        var cloth = new VisualElement { pickingMode = PickingMode.Ignore };
        cloth.AddToClassList("cloth");
        var texture = Resources.Load<Texture2D>("P11/Art/ClubCloth");
        var color = Palette(kit).shirt;
        bool purple = color.r > color.g && color.b > color.g;
        cloth.generateVisualContent += ctx =>
        {
            if (texture == null) return;
            float w = cloth.layout.width, h = cloth.layout.height;
            if (w <= 0 || h <= 0) return;
            var mesh = ctx.Allocate(6, 12, texture);
            for (int j = 0; j < 2; j++)
            for (int i = 0; i < 3; i++)
            {
                float t = i == 2 ? 1 : i * .76f;
                mesh.SetNextVertex(new Vertex {
                    position = new Vector3(w * t, j * h, Vertex.nearZ),
                    uv = new Vector2((172 + 443 * t) / 1672f, 1 - ((purple ? 561 : 192) + j * 337) / 941f),
                    tint = new Color(1, 1, 1, i == 2 ? 0 : 1)
                });
            }
            foreach (ushort index in new ushort[] { 0,1,3,3,1,4,1,2,4,4,2,5 }) mesh.SetNextIndex(index);
        };
        return cloth;
    }

    public static VisualElement Diagram(string purpose)
    {
        int i = purpose?.ToLowerInvariant().Replace('_', ' ') switch
        {
            "penalties" => 0, "free kicks" => 1, "attacking corners" => 2, "set-piece defending" => 3,
            "passing" => 4, "crossing and finishing" => 5, "shooting" or "finishing" => 6,
            "dribbling" => 7, "defending one-on-one" => 8, "pressing" => 9, "goalkeeping" => 10, _ => 11
        };
        return Image("drill" + i, "drill-diagram");
    }
}
