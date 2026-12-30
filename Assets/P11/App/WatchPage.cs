// The Watch page, as the web app's (ADR-0283): a search, the chips ("Mine" first), "Live now" and "Matches",
// each paged to what fits (nothing scrolls), the User's own first; refreshed every 5 s. A card opens its Match
// in the Stadium Viewer: live, or its replay.
using System;
using System.Collections.Generic;
using System.Linq;
using P11.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class WatchPage : VisualElement
{
    static readonly (string label, string value)[] Chips =
        { ("All", null), ("Mine", "mine"), ("Leagues", "league"), ("Cups", "cup"), ("Friendlies", "friendly") };

    const float CardHeight = 152, Gap = 10, Heading = 52, CardWidth = 300;

    readonly P11App app;
    readonly TextField search;
    readonly VisualElement chips, parts;
    readonly Label error;
    string chip = "mine";
    WatchList list;
    readonly Dictionary<string, int> page = new Dictionary<string, int>();
    IVisualElementScheduledItem typing;

    public WatchPage(P11App app)
    {
        this.app = app;
        style.flexGrow = 1;
        search = new TextField();
        search.AddToClassList("search");
        search.textEdition.placeholder = "Search a team or Club";
        search.RegisterValueChangedCallback(_ =>
        {
            typing?.Pause();
            typing = schedule.Execute(Reload).StartingIn(300);
        });
        Add(search);
        chips = new VisualElement();
        chips.AddToClassList("chips");
        Add(chips);
        error = new Label();
        error.AddToClassList("error");
        Add(error);
        parts = new VisualElement { style = { flexGrow = 1 } };
        parts.RegisterCallback<GeometryChangedEvent>(_ => Render());
        Add(parts);
        DrawChips();
        Reload();
        // (refreshed in place: the cards stay until the new list has come, never a blank page, kam)
        schedule.Execute(Load).Every(5000);
    }

    void DrawChips()
    {
        chips.Clear();
        foreach (var (label, value) in Chips)
        {
            var c = new Label(label);
            c.AddToClassList("chip");
            if (chip == value) c.AddToClassList("on");
            c.RegisterCallback<ClickEvent>(_ =>
            {
                chip = value;
                DrawChips();
                Reload();
            });
            chips.Add(c);
        }
    }

    int asks;

    /// <summary>Another list asked for (a chip, a search): the loading state where the cards go until it comes
    /// (kam: "these must be replaced with loadings").</summary>
    void Reload()
    {
        list = null;
        parts.Clear();
        var wait = new Label("Loading the Matches…");
        wait.AddToClassList("loading-text");
        parts.Add(wait);
        Load();
    }

    /// <summary>The list read off the app's thread; the newest answer only, drawn in one step and only when it
    /// differs from what is shown (kam: "NOTHING IN THE APP MUST BLOCK THE UI THREAD !! ... WATCH PAGE IS
    /// BLANKING").</summary>
    async void Load()
    {
        int asked = ++asks;
        try
        {
            var got = await app.Watch.List(search.value, chip == "mine" ? null : chip, chip == "mine");
            if (asked != asks) return; // a newer ask's answer is the one shown
            list = got;
            error.text = "";
            Render();
        }
        catch (ApiException e) { if (asked == asks) error.text = e.Message; }
        catch (Exception e) { if (asked == asks) error.text = "P11 cannot be reached: " + e.Message; }
    }

    void Render()
    {
        if (list == null) return;
        parts.Clear();
        float width = parts.resolvedStyle.width, height = parts.resolvedStyle.height;
        if (float.IsNaN(width) || width <= 0) return;
        int columns = Mathf.Clamp(Mathf.FloorToInt((width + Gap) / (CardWidth + Gap)), 1, 6);
        // the rows under the two headings, shared: the live ones as many as they need up to half, the rest
        int rows = Math.Max(2, Mathf.FloorToInt((height - 2 * Heading) / (CardHeight + Gap)));
        int liveNeed = Math.Max(1, (list.Live.Count + columns - 1) / columns);
        int liveRows = Math.Min(liveNeed, Math.Max(1, rows / 2));
        parts.Add(Part("Live now", list.Live, "No live Match matches.", liveRows, columns));
        parts.Add(Part("Matches", list.Past, "No Match matches.", Math.Max(1, rows - liveRows), columns));
    }

    VisualElement Part(string title, List<WatchItem> matches, string empty, int rows, int columns)
    {
        var part = new VisualElement();
        part.AddToClassList("part");
        var head = new VisualElement();
        head.AddToClassList("part-head");
        var t = new Label(title);
        t.AddToClassList("part-title");
        head.Add(t);
        var n = new Label(matches.Count.ToString());
        n.AddToClassList("part-count");
        head.Add(n);
        int per = rows * columns;
        int pages = Math.Max(1, (matches.Count + per - 1) / per);
        int at = Mathf.Clamp(page.TryGetValue(title, out var p) ? p : 0, 0, pages - 1);
        if (pages > 1)
        {
            var pager = new VisualElement();
            pager.AddToClassList("pager");
            pager.Add(new Label($"{at * per + 1}–{Math.Min(matches.Count, (at + 1) * per)} of {matches.Count}"));
            var prev = new Button(() => { page[title] = at - 1; Render(); }) { text = "‹" };
            prev.SetEnabled(at > 0);
            var next = new Button(() => { page[title] = at + 1; Render(); }) { text = "›" };
            next.SetEnabled(at < pages - 1);
            pager.Add(prev);
            pager.Add(next);
            head.Add(pager);
        }
        part.Add(head);
        if (matches.Count == 0)
        {
            var e = new Label(empty);
            e.AddToClassList("empty");
            part.Add(e);
            return part;
        }
        var cards = new VisualElement();
        cards.AddToClassList("cards");
        foreach (var m in matches.Skip(at * per).Take(per)) cards.Add(Card(m));
        part.Add(cards);
        return part;
    }

    VisualElement Card(WatchItem m)
    {
        var card = new VisualElement();
        card.AddToClassList("card");
        if (m.Mine) card.AddToClassList("mine");
        var head = new VisualElement();
        head.AddToClassList("card-head");
        var kind = new Label(m.Kind switch { "league" => "League", "cup" => "Cup", "friendly" => "Friendly", _ => m.Kind });
        kind.AddToClassList("card-kind");
        head.Add(kind);
        head.Add(Badge(m.Live ? "LIVE" : "FINISHED", m.Live ? "live" : "finished"));
        if (m.Mine) head.Add(Badge("YOURS", "yours"));
        card.Add(head);
        card.Add(Side(m.HomeName, m.HomeCountry, m.HomeFlag, m.HomeBot, m.HomeGoals, m.Live));
        card.Add(Side(m.AwayName, m.AwayCountry, m.AwayFlag, m.AwayBot, m.AwayGoals, m.Live));
        var foot = new VisualElement();
        foot.AddToClassList("card-foot");
        string clock = m.Tick is uint tick ? $"{tick / 600:00}:{tick / 10 % 60:00} of 15:00" : "";
        foot.Add(new Label(m.Live ? clock : (m.FinishedAt ?? m.KickoffAt).ToLocalTime().ToString("yyyy-MM-dd HH:mm")));
        var open = new Label((m.Live ? "Watch " : "Replay ") + (Phone.On ? "›" : "▸"));
        open.style.flexGrow = 0;
        foot.Add(open);
        card.Add(foot);
        card.RegisterCallback<ClickEvent>(_ => app.OpenMatch(m));
        return card;
    }

    static Label Badge(string text, string kind)
    {
        var b = new Label(text);
        b.AddToClassList("badge");
        b.AddToClassList(kind);
        return b;
    }

    static VisualElement Side(string name, string country, string flag, bool bot, int? goals, bool live)
    {
        var side = new VisualElement();
        side.AddToClassList("side");
        side.Add(TeamFlag.Of(country, flag, bot));
        var n = new Label(name);
        n.AddToClassList("side-name");
        side.Add(n);
        var g = new Label(goals?.ToString() ?? (live ? "" : "–"));
        g.AddToClassList("side-goals");
        side.Add(g);
        return side;
    }
}

/// <summary>A Team's flag wherever its name shows (ADR-0286): its Club's own design if set, else its country's,
/// a Bot's P11's mark.</summary>
public static class TeamFlag
{
    public static VisualElement Of(string country, string design, bool bot)
    {
        var f = new VisualElement();
        f.AddToClassList("flag");
        if (bot)
        {
            f.style.backgroundColor = new Color(0x11 / 255f, 0x12 / 255f, 0x1D / 255f);
            f.style.backgroundImage = Resources.Load<Texture2D>("P11/mark");
            f.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            return f;
        }
        if (!string.IsNullOrEmpty(design))
        {
            try
            {
                var bg = (string)Newtonsoft.Json.Linq.JObject.Parse(design)["background"];
                if (bg != null && ColorUtility.TryParseHtmlString(bg, out var c))
                {
                    f.style.backgroundColor = c;
                    return f;
                }
            }
            catch (Newtonsoft.Json.JsonException) { }
        }
        if (!string.IsNullOrEmpty(country))
        {
            var tex = Resources.Load<Texture2D>("P11/Flags/" + country.ToLowerInvariant());
            if (tex != null)
            {
                f.style.backgroundImage = tex;
                return f;
            }
            var code = new Label(country);
            code.AddToClassList("flag-code");
            return code;
        }
        return f;
    }
}
