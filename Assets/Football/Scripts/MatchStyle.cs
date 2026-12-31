using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Preserve the kit stripe. Numbers and thin marks need a lighter tint against the pitch panels.</summary>
public static class MatchStyle
{
    public static float Luminance(Color color)
    {
        Color c = color.linear;
        return .2126f * c.r + .7152f * c.g + .0722f * c.b;
    }

    public static Color Shirt(string hex, bool home)
    {
        var color = TeamLook.ColorOf(hex) ?? (home ? new Color32(51, 152, 238, 255) : new Color32(252, 90, 85, 255));
        color.a = 1;
        return color;
    }

    public static (Color home, Color away) Kits(P11.Protocol.MatchInfo match)
    {
        var home = Shirt(match.HomeShirt, true);
        var away = Shirt(match.AwayShirt, false);
        if (TeamLook.ColorOf(match.HomeShirt).HasValue && TeamLook.ColorOf(match.AwayShirt).HasValue)
        {
            // Use the same clash rule and secondary colour as MatchDirector.
            var trim = TeamLook.ColorOf(match.AwayTrim) ?? Color.white;
            away = Vexus.Viewer.World.TeamColors.Away_(home, away, trim).main;
            away.a = 1;
        }
        return (home, away);
    }

    public static Color Readable(Color color)
    {
        // 4.5:1 on the brightest panel backing (#30364A).
        color.a = 1;
        const float target = .352f;
        if (Luminance(color) >= target) return color;
        float low = 0, high = 1;
        for (int i = 0; i < 9; i++)
        {
            float mid = (low + high) * .5f;
            if (Luminance(Color.Lerp(color, Color.white, mid)) < target) low = mid;
            else high = mid;
        }
        return Color.Lerp(color, Color.white, high);
    }

    public static void Stripe(VisualElement element, Color shirt)
    {
        element.style.backgroundColor = shirt;
        element.style.borderLeftWidth = Luminance(shirt) < .22f ? 1 : 0;
        element.style.borderLeftColor = Readable(shirt);
    }

    public static string Scorer(string full)
    {
        var words = (full ?? "").Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return full;
        int start = words.Length - 1;
        while (start > 0 && words[start - 1].ToLowerInvariant() is
            "van" or "von" or "der" or "den" or "de" or "la" or "le" or "del" or "da" or "dos" or "di" or "du" or "al")
            start--;
        return string.Join(" ", words, start, words.Length - start);
    }
}
