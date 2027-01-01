using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>A Player: Abilities, Condition, XP; moving between the Club's Teams, releasing, listing on the market.</summary>
public sealed class PlayerPage : VisualElement, IReloads
{
    internal static readonly Color[] CategoryColors =
    {
        new Color32(0x76, 0xE2, 0xD5, 0xFF), new Color32(0xCA, 0xA8, 0xFF, 0xFF), new Color32(0xFF, 0xCB, 0x82, 0xFF),
        new Color32(0x9E, 0xC6, 0xFF, 0xFF), new Color32(0x26, 0xC6, 0xDA, 0xFF),
    };

    readonly P11App app;
    readonly P11Rest api;
    readonly PagePosition position = new();
    readonly string playerId;
    readonly int rosterIndex;
    readonly bool fromHome;
    readonly Loaded<(PlayerOut p, ClubOut club, JToken config)> loaded;

    public PlayerPage(P11App app, string playerId, bool fromHome = false, int rosterIndex = 0)
    {
        this.rosterIndex = rosterIndex;
        this.fromHome = fromHome;
        this.app = app;
        api = app.Session.Api;
        this.playerId = playerId;
        style.flexGrow = 1;
        loaded = new Loaded<(PlayerOut, ClubOut, JToken)>(Load, Build, "Loading the Player…");
        Add(loaded);
    }

    async Task<(PlayerOut, ClubOut, JToken)> Load()
    {
        var p = await api.GetPlayer(playerId);
        var club = p.ClubId == null ? null : await api.GetClub(p.ClubId);
        if (club?.Mine == true) await app.CheckManagerClub(p.ClubId);
        return (p, club, await api.ConfigAbilities());
    }

    public void Reload() => loaded.Reload();

    internal static int Ability(JToken abilities, string id)
    {
        var v = abilities?[id];
        // a string of billionths (P11 ADR-0367), shown whole, rounded down (kam: "Whole number, as now")
        return (int)Math.Floor(Fmt.Billionths(v is JObject o ? o["value"] : v));
    }

    VisualElement Build((PlayerOut p, ClubOut club, JToken config) d)
    {
        var p = d.p;
        var page = position.Page();
        var head = SportsUI.Group("team-heading");
        if (p.TeamId != null) head.Add(Kit.Link("‹  Team", () =>
        {
            if (!app.BackToTeam(p.TeamId))
                app.ShowPage(7, new TeamPage(app, p.TeamId, returnPlayer: p.Id, fromHome: fromHome));
        }));
        head.Add(Kit.Text("PLAYER PROFILE", "page-title"));
        head.Add(ManagerGuide.Score.Icon());
        page.Add(head);
        var categories = (d.config?["categories"] as JArray ?? new JArray())
            .Select(c => ((string)c["name"], (c["abilities"] as JArray ?? new JArray()).Select(a => ((string)a["id"], (string)a["name"])).ToList())).ToList();
        var bio = SportsUI.Group("identity-copy",
            Kit.Text($"{p.FirstName} {p.LastName}".ToUpperInvariant(), "page-title"),
            SportsUI.Group("nationality", TeamFlag.Of(p.Nationality, null), Countries.Caption(api, p.Nationality)),
            Kit.Text($"{SportsUI.Words(p.RoleId)}  ·  #{p.ShirtNumber}", "squad-detail"));
        bool youth = d.club?.Teams?.Any(t => t.Id == p.TeamId && t.Kind == "youth") == true;
        var portrait = new FacePortrait(p.Face, 108, d.club?.Kit, p.RoleId == "goalkeeper", youth);
        var banner = SportsUI.Group("identity-banner", Kit.Text($"{p.ShirtNumber:00}", "shadow-number"), bio, portrait);
        FootballArt.Pitch(banner);
        var condition = (float)Fmt.Billionths(p.Condition);
        var fitness = SportsUI.Metric("Condition", p.Condition == null ? "–" : Fmt.Condition(condition));
        fitness.Add(SportsUI.Meter(condition));
        var identity = SportsUI.Group("profile-identity", banner,
            SportsUI.Group("profile-metrics", SportsUI.Metric("Score", p.TotalScore?.ToString() ?? "–"),
                SportsUI.Metric("XP", $"{p.XpTotal:N0}"), fitness),
            Detail("Best role", SportsUI.Words(p.BestRoleId)),
            SportsUI.Group("profile-age", Detail("Age", Fmt.Years(p.Age ?? 0)), Detail("Height", $"{p.HeightCm} cm")));
        if (d.club?.Mine == true && !string.IsNullOrEmpty(p.TeamId) && p.OnLoanTo == null)
        {
            var instructions = Kit.Button("Player instructions", () => PlayerTexts.Edit(api, p,
                () => app.ProgressFor(p.TeamId).Mark(ManagerStep.Instructions)));
            instructions.AddToClassList("profile-instructions");
            identity.Add(instructions);
        }
        if (p.OnLoanTo != null) identity.Add(Detail("On loan", $"to Club {Fmt.Short(p.OnLoanTo)}"));

        var axes = new List<(string, int, Color)>();
        var ratings = SportsUI.Group("ratings");
        for (int i = 0; i < categories.Count; i++)
        {
            var color = CategoryColors[i % CategoryColors.Length];
            var title = Kit.Text(categories[i].Item1, "category");
            title.style.color = color;
            var col = SportsUI.Group("rating-group", title);
            foreach (var (id, name) in categories[i].Item2)
            {
                int value = Ability(p.Abilities, id);
                axes.Add((name, value, color));
                var bar = Bar(name, value, color);
                bar.userData = id;
                col.Add(bar);
            }
            ratings.Add(col);
        }
        SportsUI.Columns(ratings, 4, 140, gap: 8);
        var chart = new AbilityRadar(axes, 1000, categories.Select(c => c.Item1).ToList());
        var diagram = SportsUI.Group("profile-diagram", Kit.Row(Kit.Text("Abilities", "heading"),
            ManagerGuide.Growth.Icon()), chart);
        var overview = SportsUI.Group("profile-overview", identity, diagram);
        overview.RegisterCallback<GeometryChangedEvent>(e =>
        {
            bool desktop = e.newRect.width >= 1000;
            overview.EnableInClassList("wide-profile", desktop);
            overview.EnableInClassList("paired-profile", e.newRect.width >= 530 && !desktop);
            portrait.style.width = portrait.style.height = desktop ? 118 : e.newRect.width < 680 ? 84 : 100;
        });
        page.Add(overview);
        page.Add(ratings);
        var appearance = SportsUI.Group("appearance", Kit.Text("Appearance", "heading"),
            Kit.Text(FacePortrait.Appearance(p, Ability(p.Abilities, "strength")), "wrap"));
        var features = SportsUI.Group("features");
        foreach (var (k, v) in FacePortrait.Details(p.Face)) features.Add(Detail(k, v));
        SportsUI.Columns(features, 2, 210, gap: 2);
        var description = SportsUI.Group("profile-description", appearance, features);
        description.RegisterCallback<GeometryChangedEvent>(e => description.EnableInClassList("split-description", e.newRect.width >= 530));
        page.Add(description);
        if (d.club != null && d.club.Mine == true)
        {
            page.Add(Kit.Heading("Manage", ManagerGuide.Instructions.Icon()));
            var moves = new VisualElement();
            moves.AddToClassList("team-moves");
            foreach (var t in (d.club.Teams ?? new List<TeamSummary>()).Where(t => t.Id != p.TeamId))
            {
                string teamId = t.Id, name = t.Name;
                moves.Add(Kit.Busy($"Move to {name}", () => Act.Run(api, () => api.MovePlayer(p.Id, new MoveIn { TeamId = teamId }), $"Moved to {name}", Reload), outline: true));
            }
            if (moves.childCount > 0)
            {
                SportsUI.Columns(moves, moves.childCount == 4 ? 2 : 3, 312);
                page.Add(moves);
            }
            if (p.OnLoanTo == null) page.Add(ListingTerms.Actions(api, () => p));
            string player = $"{p.FirstName} {p.LastName}".Trim();
            page.Add(SportsUI.Group("release-row", Kit.Destructive("Release", "Release player?",
                $"{player} will leave {d.club.Name}. You can’t undo this.", "Release", "Keep player",
                () => Act.Run(api, () => api.Release(p.Id), $"{player} released", () =>
                {
                    // The released profile no longer exists. Don't pull the manager back if they already left.
                    if (panel == null) return;
                    if (string.IsNullOrEmpty(p.TeamId)) app.Open("/clubs");
                    else app.ShowPage(AppFrame.IndexOf("clubs"), new TeamPage(app, p.TeamId, fromHome: fromHome,
                        returnIndex: rosterIndex));
                }))));
        }
        return page;
    }

    static VisualElement Detail(string name, string value) => SportsUI.Group("profile-detail", Kit.Text(name, "detail-name"), Kit.Text(value, "squad-detail"));

    /// <summary>A labeled value with a bar, 0 to 100.</summary>
    static VisualElement Bar(string name, int value, Color? color)
    {
        var track = new VisualElement();
        track.AddToClassList("bar-track");
        var fill = new VisualElement();
        fill.AddToClassList("bar-fill");
        fill.style.width = Length.Percent(Mathf.Clamp(value, 0, 100));
        if (color is Color c) fill.style.backgroundColor = c;
        track.Add(fill);
        track.generateVisualContent += ctx =>
        {
            var pen = ctx.painter2D;
            pen.strokeColor = new Color32(17, 18, 29, 255);
            pen.lineWidth = 1;
            pen.BeginPath();
            for (int j = 1; j < 10; j++)
            {
                float x = track.layout.width * j / 10;
                pen.MoveTo(new Vector2(x, 0)); pen.LineTo(new Vector2(x, track.layout.height));
            }
            pen.Stroke();
        };
        var row = Kit.Row(Kit.Text(name, "detail-name"), track, Kit.Text(value.ToString(), "bar-value"));
        row.AddToClassList("bar-row");
        return row;
    }
}

/// <summary>A simple portrait from the face's parameters (ADR-0203), drawn as the web's.</summary>
public sealed class FacePortrait : VisualElement
{
    static readonly Color[] Skin = { Hex(0xF6D7C3), Hex(0xEAC0A1), Hex(0xD29E7A), Hex(0xB07853), Hex(0x7F5238), Hex(0x4E3224) };
    static readonly Color[] HairColor = { Hex(0x1B1B1B), Hex(0x3B2A1F), Hex(0x6B4A2E), Hex(0xA0723F), Hex(0xD8B26A), Hex(0xB5542E), Hex(0x8E8E8E), Hex(0xE6E2DA) };
    static readonly Color[] Eyes = { Hex(0x3E2A1C), Hex(0x6B4423), Hex(0x4A7A3D), Hex(0x3F6FA8), Hex(0x7A8A99), Hex(0x8D6E3F) };
    static readonly string[] HairStyles = { "shaved", "buzz cut", "short", "crew cut", "side part", "quiff", "curly", "afro", "long", "man bun", "mohawk", "braids" };
    static readonly string[] Beards = { "none", "stubble", "moustache", "goatee", "full beard" };
    static readonly string[] SkinNames = { "very light", "light", "medium", "tan", "brown", "dark" };
    static readonly string[] HairColorNames = { "black", "dark brown", "brown", "light brown", "blond", "red", "gray", "white" };
    static readonly string[] EyeNames = { "dark brown", "brown", "green", "blue", "gray", "hazel" };
    static readonly float[] HairTop = { 0f, .12f, .2f, .16f, .24f, .3f, .28f, .2f, .26f, .22f, .18f, .24f };

    static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xFF);

    static int Index(JToken face, string key, int count) => Mathf.Clamp((int?)face?[key] ?? 0, 0, count - 1);

    readonly JToken face;

    readonly Color shirt, trim;
    public FacePortrait(JToken face, float size, JToken kit = null, bool keeper = false, bool youth = false)
    {
        (shirt, trim) = TeamArt.Palette(kit, keeper, youth);
        this.face = face;
        style.width = size;
        style.height = size;
        style.flexShrink = 0;
        generateVisualContent += Paint;
    }

    void Paint(MeshGenerationContext ctx)
    {
        var p = ctx.painter2D;
        float w = contentRect.width;
        var skin = Skin[Index(face, "skin", Skin.Length)];
        var hair = HairColor[Index(face, "hair_color", HairColor.Length)];
        var eyes = Eyes[Index(face, "eyes", Eyes.Length)];
        int style = Index(face, "hair_style", HairStyles.Length), beard = Index(face, "beard", Beards.Length);
        var head = new Rect(w / 2 - w * .28f, w * .52f - w * .34f, w * .56f, w * .68f);
        void Box(float x, float y, float bw, float bh, Color c)
        {
            p.fillColor = c;
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + bw, y));
            p.LineTo(new Vector2(x + bw, y + bh));
            p.LineTo(new Vector2(x, y + bh));
            p.ClosePath();
            p.Fill();
        }
        void Oval(Rect r, Color c)
        {
            p.fillColor = c;
            p.BeginPath();
            for (int i = 0; i <= 40; i++)
            {
                float a = i / 40f * Mathf.PI * 2;
                var at = new Vector2(r.center.x + Mathf.Cos(a) * r.width / 2, r.center.y + Mathf.Sin(a) * r.height / 2);
                if (i == 0) p.MoveTo(at); else p.LineTo(at);
            }
            p.ClosePath();
            p.Fill();
        }
        p.BeginPath();
        p.MoveTo(new Vector2(0, w));
        foreach (var point in new[] { new Vector2(.12f,.9f), new Vector2(.36f,.83f),
            new Vector2(.5f,.92f), new Vector2(.64f,.83f), new Vector2(.88f,.9f), new Vector2(1,1) })
            p.LineTo(point * w);
        p.fillColor = shirt;
        p.Fill();
        p.lineWidth = Mathf.Max(1.5f, w * .037f);
        p.strokeColor = MatchStyle.Readable(trim);
        p.Stroke();
        Box(w * .42f, w * .78f, w * .16f, w * .1f, skin); // neck
        if (style == 8 || style == 11) Box(head.x - w * .03f, head.y, head.width + w * .06f, head.height * .85f, hair);
        if (style == 7) Oval(new Rect(head.x - w * .08f, head.y - w * .13f, head.width + w * .16f, head.height + w * .16f), hair);
        Oval(head, skin);
        float topH = head.height * HairTop[style], topY = head.y - w * .02f;
        if (style > 0) Box(head.x, topY, head.width, topH, hair);
        if (style == 5) Box(head.x + head.width * .2f, topY - w * .06f, head.width * .5f, w * .08f, hair);
        if (style == 9) Box(w * .44f, topY - w * .1f, w * .12f, w * .1f, hair);
        if (style == 10) Box(w * .46f, topY - w * .1f, w * .08f, topH + w * .1f, hair);
        foreach (var x in new[] { .41f, .59f })
        {
            Box(w * x - w * .04f, w * .5f - w * .0225f, w * .08f, w * .045f, Color.white);
            Box(w * x - w * .0175f, w * .5f - w * .0225f, w * .035f, w * .045f, eyes);
        }
        Box(w * .485f, w * .53f, w * .03f, w * .09f, Color.Lerp(skin, Color.black, .3f)); // nose
        if (beard == 1) Box(head.x + w * .06f, w * .66f, head.width - w * .12f, w * .14f, new Color(hair.r, hair.g, hair.b, .35f));
        if (beard == 2) Box(w * .42f, w * .65f, w * .16f, w * .03f, hair);
        if (beard == 3) Box(w * .45f, w * .7f, w * .1f, w * .12f, hair);
        if (beard == 4) Box(head.x + w * .04f, w * .64f, head.width - w * .08f, w * .2f, hair);
        Box(w * .44f, w * .7f, w * .12f, w * .02f, Hex(0x8A3B3B)); // mouth
    }

    /// <summary>The face's parameters as words.</summary>
    public static IEnumerable<(string, string)> Details(JToken face) => new[]
    {
        ("Skin", SkinNames[Index(face, "skin", SkinNames.Length)]),
        ("Hair", $"{HairColorNames[Index(face, "hair_color", HairColorNames.Length)]}, {HairStyles[Index(face, "hair_style", HairStyles.Length)]}"),
        ("Beard", Beards[Index(face, "beard", Beards.Length)]),
        ("Eyes", EyeNames[Index(face, "eyes", EyeNames.Length)]),
    };

    /// <summary>A Player's physical appearance in words, as the web's.</summary>
    public static string Appearance(PlayerOut p, int strength)
    {
        long cm = p.HeightCm ?? 0;
        string height = cm >= 192 ? "very tall" : cm >= 185 ? "tall" : cm >= 177 ? "medium-height" : "short";
        string build = strength >= 65 ? "powerful" : strength >= 40 ? "athletic" : "slight";
        string hairStyle = HairStyles[Index(p.Face, "hair_style", HairStyles.Length)];
        string hairColor = HairColorNames[Index(p.Face, "hair_color", HairColorNames.Length)];
        string hair = hairStyle == "shaved" ? "a shaved head" : $"{hairColor} hair, {hairStyle}";
        string beard = Beards[Index(p.Face, "beard", Beards.Length)];
        string beardText = beard == "none" ? "clean-shaven" : beard == "stubble" ? "stubble" : $"a {beard}";
        return $"A {height}, {build} {Fmt.Years(p.Age ?? 0)}-year-old {Fmt.Words(p.RoleId)}, {cm} cm: {SkinNames[Index(p.Face, "skin", SkinNames.Length)]} skin, {hair}, {beardText}, {EyeNames[Index(p.Face, "eyes", EyeNames.Length)]} eyes.";
    }
}

/// <summary>The Abilities as a polygon chart, as football games draw them (kam, 2026-12-23): one axis per Ability,
/// grouped and colored by category, rings at every 20.</summary>
public sealed class AbilityRadar : VisualElement
{
    readonly List<(string label, int value, Color color)> axes;
    static readonly Color Grid = new Color32(0x36, 0x38, 0x50, 0xFF), Fill = new Color32(0xC4, 0x9D, 0xF9, 0xFF);

    readonly List<VisualElement> labels = new List<VisualElement>();
    bool detailed;
    const float Gutter = 161;

    public AbilityRadar(List<(string, int, Color)> axes, float size, List<string> categories = null)
    {
        this.axes = axes;
        AddToClassList("ability-radar");
        style.maxWidth = size;
        if (categories != null && categories.Count <= 4)
        {
            for (int i = 0; i < categories.Count; i++)
            {
                var key = Kit.Text(categories[i], "radar-key");
                key.style.color = PlayerPage.CategoryColors[i];
                key.style.unityTextAlign = i < 2 ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                if (i < 2) key.style.right = 0;
                else key.style.left = 0;
                if (i == 0 || i == 3) key.style.top = 0;
                else key.style.bottom = 0;
                Add(key);
            }
        }
        if (size >= 630)
        {
            foreach (var axis in axes)
            {
                var value = Kit.Text(axis.Item2.ToString(), "numeric");
                value.style.color = axis.Item3;
                var row = SportsUI.Group("axis-label", Kit.Text(axis.Item1, "axis-name"), value);
                row.tooltip = axis.Item1;
                row.style.display = DisplayStyle.None;
                labels.Add(row);
                Add(row);
            }
        }
        style.height = 232;
        style.flexShrink = 0;
        generateVisualContent += Paint;
        RegisterCallback<GeometryChangedEvent>(e =>
        {
            if (e.newRect.width <= 0) return;
            detailed = labels.Count > 2 && e.newRect.width >= 630;
            float height = detailed ? Mathf.Max(404, Mathf.Ceil(axes.Count / 2f) * 28) : Mathf.Clamp(e.newRect.width * .73f, 160, categories != null ? 220 : 370);
            style.height = height;
            foreach (var child in Children())
                if (child.ClassListContains("radar-key")) child.style.display = detailed ? DisplayStyle.None : DisplayStyle.Flex;
            for (int i = 0; i < labels.Count; i++)
            {
                var row = labels[i];
                row.style.display = detailed ? DisplayStyle.Flex : DisplayStyle.None;
                if (!detailed) continue;
                bool right = i < (axes.Count + 1) / 2;
                row.EnableInClassList("axis-left", !right);
                row.style.width = Gutter;
                row.style.left = right ? e.newRect.width - Gutter : 0;
                row.style.top = AxisY(i, height) - 12;
            }
        });
    }

    float AxisY(int i, float height)
    {
        int count = axes.Count;
        bool right = i < (count + 1) / 2;
        return 16 + (height - 32) * (right ? i : count - i - 1) / (right ? (count + 1) / 2 - 1 : Mathf.Max(1, count / 2 - 1));
    }

    Vector2 Point(Vector2 c, float r, int i, int n, float v)
    {
        float a = -Mathf.PI / 2 + 2 * Mathf.PI * i / n;
        float rr = r * Mathf.Clamp(v, 0, 100) / 100f;
        return c + new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr);
    }

    void Paint(MeshGenerationContext ctx)
    {
        int n = axes.Count;
        if (n < 3) return;
        var p = ctx.painter2D;
        var c = contentRect.center;
        float r = detailed ? Mathf.Min(contentRect.width * .5f - Gutter - 29, contentRect.height * .5f - 18)
            : Mathf.Min(contentRect.width, contentRect.height) / 2 - 24;
        if (r <= 0) return;
        float step = 360f / n;
        for (int i = 0; i < n; i++)
        {
            p.lineWidth = 3;
            p.strokeColor = axes[i].color;
            p.BeginPath();
            float angle = -90 + (i - .5f) * step;
            bool end = axes[i].color != axes[(i + 1) % n].color;
            p.Arc(c, r + 7, angle, angle + step - (end ? 1.2f : 0));
            p.Stroke();
        }
        p.lineWidth = 1;
        for (int ring = 20; ring <= 100; ring += 20)
        {
            p.strokeColor = Grid;
            p.BeginPath();
            for (int i = 0; i < n; i++) { var at = Point(c, r, i, n, ring); if (i == 0) p.MoveTo(at); else p.LineTo(at); }
            p.ClosePath();
            p.Stroke();
        }
        for (int i = 0; i < n; i++)
        {
            var col = axes[i].color;
            p.strokeColor = new Color(col.r, col.g, col.b, .45f);
            p.BeginPath();
            p.MoveTo(c);
            p.LineTo(Point(c, r, i, n, 100));
            if (detailed)
            {
                p.MoveTo(Point(c, r + 14, i, n, 100));
                p.LineTo(new Vector2(i < (n + 1) / 2 ? contentRect.width - Gutter - 6 : Gutter + 6, AxisY(i, contentRect.height)));
            }
            p.Stroke();
        }
        p.BeginPath();
        for (int i = 0; i < n; i++) { var at = Point(c, r, i, n, axes[i].value); if (i == 0) p.MoveTo(at); else p.LineTo(at); }
        p.ClosePath();
        p.fillColor = new Color(Fill.r, Fill.g, Fill.b, .35f);
        p.Fill();
        p.strokeColor = Fill;
        p.lineWidth = 2;
        p.Stroke();
        for (int i = 0; i < n; i++)
        {
            p.fillColor = axes[i].color;
            p.BeginPath();
            p.Arc(Point(c, r, i, n, axes[i].value), 2.5f, 0, 360);
            p.Fill();
        }
    }

}
