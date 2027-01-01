// Watch supports independent ownership and match-type filters, live scores and replays,
// each paged to what fits, with scrolling if two minimum rows exceed the viewport, the User's own first; refreshed every 5 s. A card opens its Match
// in the Stadium Viewer: live, or its replay.
using System;
using System.Collections.Generic;
using System.Linq;
using P11.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class WatchPage : VisualElement
{
    static readonly string[] Kinds = { null, "league", "cup", "friendly" };
    readonly DropdownField kind;
    readonly IWatchApi watch;
    readonly Action<WatchItem> openMatch;
    readonly TextField search;
    readonly VisualElement chips;
    readonly VisualElement filters = new VisualElement();
    readonly VisualElement results = new VisualElement();
    readonly ScrollView parts;
    readonly Label error;
    readonly VisualElement failure;
    readonly Button retry, emptyAction;
    string chip = "mine";
    WatchList list;
    bool stale;
    DateTime updated;
    readonly MatchPart live, past;
    IVisualElementScheduledItem typing;
    readonly Action<bool> liveSignal;

    public WatchPage(IWatchApi watch, Action<WatchItem> openMatch, bool browseAll = false, VisualElement navigation = null, Button back = null, Action<bool> liveSignal = null, bool leagueOnly = false, bool hasTeam = true)
    {
        if (browseAll || !hasTeam) chip = null;
        this.watch = watch;
        this.liveSignal = liveSignal;
        this.openMatch = openMatch;
        style.flexGrow = 1;
        search = new TextField();
        search.AddToClassList("search");
        search.textEdition.placeholder = "Search teams or clubs";
        search.RegisterValueChangedCallback(_ =>
        {
            typing?.Pause();
            // Invalidate a slow response immediately, including during the debounce.
            asks++;
            typing = schedule.Execute(Reload).StartingIn(300);
        });
        var head = new VisualElement();
        head.AddToClassList("watch-head");
        if (navigation == null) head.Add(Kit.Text("WATCH", "page-title"));
        else
        {
            var title = Head.Of("Matches", null);
            if (back != null) title.Add(back);
            title.AddToClassList("watch-title");
            filters.Add(title);
            filters.Add(navigation);
        }
        var field = new VisualElement();
        field.AddToClassList("search-box");
        field.Add(search);
        field.Add(P11Icons.Of("search", 18));
        head.Add(field);
        head.Add(ManagerGuide.Watch.Icon());
        filters.style.flexShrink = 0;
        var controls = SportsUI.Group("watch-controls", head);
        filters.Add(controls);
        chips = new VisualElement();
        chips.AddToClassList("chips");
        chips.AddToClassList("watch-filters");
        controls.Add(chips);
        error = Kit.Text("", "watch-error-text");
        error.enableRichText = false;
        retry = Kit.Button("Retry", Refresh, outline: true);
        retry.name = "watch-retry";
        failure = SportsUI.Group("watch-error", error, retry);
        failure.style.display = DisplayStyle.None;
        Add(filters);
        parts = new ScrollView(ScrollViewMode.Vertical)
        {
            verticalScrollerVisibility = ScrollerVisibility.Hidden,
            style = { flexGrow = 1, flexBasis = 0, minHeight = 0 }
        };
        parts.AddToClassList("watch-parts");
        live = new MatchPart("Live now", "No live matches right now.", this);
        past = new MatchPart("Replays", "No replays found.", this);
        emptyAction = Kit.Button("", LeaveEmptyState);
        emptyAction.name = "watch-empty-action";
        live.Q(className: "part-head").Add(emptyAction);
        parts.RegisterCallback<GeometryChangedEvent>(_ => Render());
        results.style.flexShrink = 0;
        results.style.flexGrow = 1;
        parts.Add(failure);
        parts.Add(results);
        Add(parts);
        RegisterCallback<GeometryChangedEvent>(e =>
        {
            // Let a whole match card scroll into view even on a short landscape phone.
            bool shortWindow = e.newRect.height < 390 && e.newRect.width >= 500;
            controls.EnableInClassList("short-controls", shortWindow);
            controls.EnableInClassList("across", shortWindow || e.newRect.width >= 880);
            bool scroll = e.newRect.height < 390;
            EnableInClassList("watch-compact", e.newRect.width < 630);
            EnableInClassList("short-watch", shortWindow);
            if (scroll == parts.contentContainer.Contains(filters)) return;
            var focus = focusController.focusedElement as VisualElement;
            bool restore = focus != null && filters.Contains(focus);
            (scroll ? parts.contentContainer : this).Insert(0, filters);
            if (restore) focus.Focus();
        });
        foreach (string scope in new[] { "All", "Mine" })
        {
            string value = scope == "All" ? null : "mine";
            chips.Add(Kit.Chip(scope, chip == value, () => { chip = value; Reload(); }));
        }
        if (!hasTeam)
        {
            chips[0].style.display = chips[1].style.display = DisplayStyle.None;
        }
        kind = new DropdownField(new List<string> { "All match types", "Leagues", "Cups", "Friendlies" }, leagueOnly ? Array.IndexOf(Kinds, "league") : 0)
            { name = "watch-kind" };
        kind.AddToClassList("form-field");
        kind.RegisterValueChangedCallback(_ => Reload());
        chips.Add(kind);
        Reload();
        // (refreshed in place: the cards stay until the new list has come, never a blank page, kam)
        schedule.Execute(Refresh).Every(5000);
    }

    void LeaveEmptyState()
    {
        if (!string.IsNullOrEmpty(search.value))
        {
            search.SetValueWithoutNotify("");
            if (!Phone.On) search.Focus();
        }
        else
        {
            chip = null;
            kind.SetValueWithoutNotify(kind.choices[0]);
            chips[0].AddToClassList("on");
            chips[1].RemoveFromClassList("on");
            if (chips[0].style.display.value == DisplayStyle.None) kind.Focus(); else chips[0].Focus();
        }
        Reload();
    }

    int asks;
    bool loading;

    void Refresh()
    {
        // A slow connection can take longer than a poll interval. Let that request finish.
        if (!loading && typing == null) Load();
    }

    /// <summary>Another list asked for (a chip, a search): the loading state where the cards go until it comes
    /// (kam: "these must be replaced with loadings").</summary>
    void Reload()
    {
        typing?.Pause();
        typing = null;
        failure.style.display = DisplayStyle.None;
        list = null;
        stale = false;
        results.Clear();
        live.Reset();
        past.Reset();
        parts.scrollOffset = Vector2.zero;
        var wait = new Label("Loading matches…");
        wait.AddToClassList("loading-text");
        results.Add(wait);
        Load();
    }

    /// <summary>The list read off the app's thread; the newest answer only, drawn in one step and only when it
    /// differs from what is shown (kam: "NOTHING IN THE APP MUST BLOCK THE UI THREAD !! ... WATCH PAGE IS
    /// BLANKING").</summary>
    async void Load()
    {
        int asked = ++asks;
        loading = true;
        retry.SetEnabled(false);
        try
        {
            bool unfiltered = chip == null && kind.index == 0 && string.IsNullOrEmpty(search.value);
            var got = await watch.List(search.value, Kinds[Math.Max(0, kind.index)], chip == "mine");
            if (asked != asks) return; // a newer ask's answer is the one shown
            if (got?.Live == null || got.Past == null) throw new InvalidOperationException();
            list = got;
            updated = DateTime.Now;
            stale = false;
            if (panel != null && unfiltered) liveSignal?.Invoke(got.Live.Count > 0);
            failure.style.display = DisplayStyle.None;
            Render();
        }
        catch (Exception e)
        {
            if (asked == asks) ShowError(e is ApiException api && api.Status < 500 && api.Code != "http"
                ? api.Message : "Couldn’t load matches.");
        }
        finally
        {
            if (asked == asks)
            {
                loading = false;
                retry.SetEnabled(true);
            }
        }
    }

    void ShowError(string message)
    {
        if (list == null) results.Clear();
        stale = list != null;
        error.text = message + (stale ? $" Scores may be out of date. Last update {updated:HH:mm:ss}. Retrying automatically." :
            " Retrying automatically.");
        failure.style.display = DisplayStyle.Flex;
        if (stale) Render();
    }

    void Render()
    {
        if (list == null) return;
        float width = parts.resolvedStyle.width, height = parts.resolvedStyle.height;
        if (float.IsNaN(width) || width <= 0) return;
        if (height <= 0 || float.IsNaN(height)) return;
        int columns = Mathf.Clamp(Mathf.FloorToInt((width + 12) / 358), 1, 5);
        bool mobile = width < 630;
        bool hero = list.Live.Count == 1;
        int rows = Mathf.Max(2, Mathf.FloorToInt((height - (mobile ? 108 : 132)) / (mobile ? 116 : 138)));
        // Keep small groups together in the scroll view. Larger feeds retain the pager.
        bool mixed = list.Live.Count > 0 && list.Past.Count > 0;
        int liveRows = list.Live.Count == 0 ? 0 : hero || mixed ? 1 :
            Math.Min((list.Live.Count + columns - 1) / columns, Math.Max(1, rows / 2));
        if (mobile && list.Live.Count > 1) liveRows = 2;
        if (live.parent == null)
        {
            results.Clear();
            results.Add(live);
            results.Add(past);
        }
        bool none = list.Live.Count == 0 && list.Past.Count == 0;
        live.EnableInClassList("stack-empty", width < 445);
        if (none)
            emptyAction.text = !string.IsNullOrEmpty(search.value) ? "Clear search" :
                chip == null && kind.index == 0 ? "Refresh matches" : "Browse all matches";
        emptyAction.style.display = none ? DisplayStyle.Flex : DisplayStyle.None;
        live.SetLiveStatus(list.Live.Count == 0, none);
        int liveColumns = hero ? 1 : Math.Max(1, Math.Min(columns, list.Live.Count));
        live.Draw(list.Live, Math.Max(1, liveRows) * liveColumns, liveColumns, hero);
        int replayRows = Math.Max(1, rows - liveRows);
        if (mobile) replayRows = Math.Max(3, replayRows);
        else if (mixed) replayRows = Math.Min(2, replayRows);
        past.Draw(list.Past, replayRows * columns, columns, false);
        past.style.display = none ? DisplayStyle.None : DisplayStyle.Flex;
    }

    // Reuse cards by match ID. Refreshing a clock must not detach the focused control.
    sealed class MatchPart : VisualElement
    {
        readonly WatchPage owner;
        readonly Label title, count, range, empty;
        readonly VisualElement pager, cards;
        readonly Button prev, next;
        int page, capacity;
        string selected;
        bool pageChanged;

        public void SetLiveStatus(bool noLive, bool noResults)
        {
            // Keep the focus target mounted when the last live fixture or pager disappears.
            EnableInClassList("no-live", noLive);
            EnableInClassList("no-results", noResults);
            EnableInClassList("stale-scores", owner.stale);
            title.text = owner.stale ? (noLive ? "No live games at last update" : "Last scores") : !noResults ? (noLive ? empty.text : "Live now") :
                !string.IsNullOrEmpty(owner.search.value) ? "No teams or clubs match this search." :
                owner.kind.index > 0 ? "No matches found with this filter." :
                owner.chip == "mine" ? "Your teams have no live matches or replays yet." :
                owner.chip == null ? "There are no live matches or replays yet." :
                "No matches found with this filter.";
        }

        public void Reset() { page = capacity = 0; selected = null; pageChanged = false; }

        void Turn(int delta)
        {
            page += delta;
            selected = null;
            pageChanged = true;
            owner.Render();
        }

        public MatchPart(string name, string emptyText, WatchPage owner)
        {
            this.owner = owner;
            AddToClassList("part");
            var head = new VisualElement();
            head.AddToClassList("part-head");
            title = Kit.Text(name, "part-title");
            title.tabIndex = -1;
            title.focusable = true;
            if (name == "Live now") head.Add(SportsUI.Group("live-dot"));
            head.Add(title);
            count = Kit.Text("", "part-count");
            head.Add(count);
            pager = new VisualElement();
            pager.AddToClassList("pager");
            range = new Label();
            pager.Add(range);
            prev = P11Icons.Action("back", "Previous page", () => Turn(-1));
            next = P11Icons.Action("next", "Next page", () => Turn(1));
            pager.Add(prev);
            pager.Add(next);
            head.Add(pager);
            Add(head);
            empty = Kit.Text(emptyText, "empty");
            Add(empty);
            cards = new VisualElement();
            cards.AddToClassList("fixture-grid");
            Add(cards);
        }

        public void Draw(List<WatchItem> matches, int per, int columns, bool hero)
        {
            // Preserve time order within each group even when a refresh moves the user's match.
            if (matches.Count > 1) matches = matches.OrderByDescending(m => m.Mine).ToList();
            var focused = panel?.focusController.focusedElement as VisualElement;
            var current = focused as Fixture;
            if (current != null && !cards.Contains(current)) current = null;
            bool resize = capacity != per;
            string anchor = current?.Match.MatchId ?? selected;
            if (!pageChanged && !string.IsNullOrEmpty(anchor))
            {
                int index = matches.FindIndex(m => m.MatchId == anchor);
                if (index >= 0) page = index / per;
                else selected = null;
            }
            capacity = per;
            int pages = Math.Max(1, (matches.Count + per - 1) / per);
            page = Mathf.Clamp(page, 0, pages - 1);
            int start = page * per, end = Math.Min(matches.Count, start + per);
            count.text = matches.Count.ToString();
            range.text = (per == 1 ? $"{start + 1}" : $"{start + 1}–{end}") + $" of {matches.Count}";
            bool toCard = (focused == prev && page == 0) || (focused == next && page == pages - 1);
            prev.SetEnabled(page > 0);
            next.SetEnabled(page < pages - 1);
            pager.style.display = pages > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            empty.style.display = matches.Count == 0 && !ClassListContains("no-live") ? DisplayStyle.Flex : DisplayStyle.None;
            float width = Mathf.Floor((owner.parts.resolvedStyle.width + 12) / columns) - 12;
            Fixture target = null;
            for (int i = start; i < end; i++)
            {
                var m = matches[i];
                int slot = i - start;
                var card = slot < cards.childCount ? (Fixture)cards[slot] : null;
                if (card == null || card.Match.MatchId != m.MatchId)
                {
                    // An earlier game can enter or leave this page without invalidating the focused game.
                    card = cards.Children().Skip(slot + 1).OfType<Fixture>().FirstOrDefault(c => c.Match.MatchId == m.MatchId)
                        ?? new Fixture(item => { selected = item.MatchId; owner.openMatch(item); });
                    cards.Insert(slot, card);
                }
                card.style.width = width;
                card.style.marginRight = slot % columns == columns - 1 ? 0 : 12;
                card.Bind(m, hero, owner.stale);
                if (!pageChanged && m.MatchId == anchor) target = card;
            }
            while (cards.childCount > end - start) cards.RemoveAt(cards.childCount - 1);
            if (toCard || (current != null && (current.panel == null || panel?.focusController.focusedElement != current)))
            {
                if (cards.childCount == 0) title.Focus();
                else { target ??= (Fixture)cards[0]; target.Focus(); }
            }
            if (target != null && (resize || toCard))
                target.schedule.Execute(() => { if (owner.parts.Contains(target)) owner.parts.ScrollTo(target); });
            pageChanged = false;
        }
    }

    sealed class Fixture : Button
    {
        public WatchItem Match { get; private set; }
        readonly Label homeGoals, awayGoals, time;
        readonly VisualElement teams, meta, action, art, pitch;
        readonly Label kind, mine, live, watch;
        string identity;

        public Fixture(Action<WatchItem> open)
        {
            AddToClassList("fixture");
            clicked += () => open(Match);
            pitch = new VisualElement { pickingMode = PickingMode.Ignore };
            pitch.AddToClassList("fixture-pitch");
            FootballArt.Pitch(pitch);
            Add(pitch);
            art = new FootballArt(false);
            Add(art);
            meta = new VisualElement();
            meta.AddToClassList("fixture-meta");
            live = Kit.Text("LIVE", "fixture-live");
            kind = Kit.Text("", "fixture-kind");
            mine = Kit.Text("YOURS", "fixture-mine");
            time = Kit.Text("", "fixture-time");
            meta.Add(live); meta.Add(kind); meta.Add(mine); meta.Add(time);
            Add(meta);
            var body = new VisualElement();
            body.AddToClassList("fixture-body");
            teams = new VisualElement();
            teams.AddToClassList("fixture-teams");
            homeGoals = Kit.Text("", "fixture-goals");
            awayGoals = Kit.Text("", "fixture-goals");
            body.Add(teams);
            action = new VisualElement();
            action.AddToClassList("fixture-action");
            watch = Kit.Text("", "fixture-open");
            action.Add(watch);
            action.Add(P11Icons.Of("next", 16));
            body.Add(action);
            Add(body);
        }

        public void Bind(WatchItem m, bool hero, bool stale)
        {
            Match = m;
            tooltip = $"{m.HomeName} – {m.AwayName}";
            EnableInClassList("featured", hero);
            EnableInClassList("long-fixture", Math.Max(m.HomeName?.Length ?? 0, m.AwayName?.Length ?? 0) > 11);
            EnableInClassList("in-play", m.Live && !stale);
            live.text = stale ? "LAST SCORE" : "LIVE";
            pitch.style.display = hero ? DisplayStyle.None : DisplayStyle.Flex;
            art.style.display = hero ? DisplayStyle.Flex : DisplayStyle.None;
            live.style.display = m.Live ? DisplayStyle.Flex : DisplayStyle.None;
            kind.text = (m.Kind ?? "").ToUpperInvariant();
            mine.style.display = m.Mine ? DisplayStyle.Flex : DisplayStyle.None;
            watch.text = m.Live ? (stale ? "Open match" : "Watch live") : "Replay";
            time.text = m.Live ? m.Tick is uint t ? $"{t / 600:00}:{t / 10 % 60:00} of 15:00" : "" :
                (m.FinishedAt ?? m.KickoffAt).ToLocalTime().ToString("dd MMM · HH:mm");
            homeGoals.text = m.HomeGoals?.ToString() ?? "–";
            awayGoals.text = m.AwayGoals?.ToString() ?? "–";
            var key = $"{hero}|{tooltip}|{m.HomeCountry}|{m.AwayCountry}|{m.HomeFlag}|{m.AwayFlag}|{m.HomeShirt}|{m.AwayShirt}";
            if (identity == key) return;
            identity = key;
            teams.Clear();
            AddTeam(hero ? m.HomeName?.ToUpperInvariant() : m.HomeName, m.HomeCountry, m.HomeFlag, m.HomeShirt, homeGoals);
            AddTeam(hero ? m.AwayName?.ToUpperInvariant() : m.AwayName, m.AwayCountry, m.AwayFlag, m.AwayShirt, awayGoals);
        }

        void AddTeam(string name, string country, string flag, string shirt, Label goals)
        {
            var row = new VisualElement();
            row.AddToClassList("fixture-side");
            row.Add(TeamFlag.Club(null, name, country, flag, shirt));
            var team = Kit.Text(name, "fixture-name");
            team.enableRichText = false;
            row.Add(team);
            row.Add(goals);
            teams.Add(row);
        }
    }
}

/// <summary>Use the supplied flag for every team, with cached art or initials when missing.</summary>
public static class TeamFlag
{
    public static VisualElement Club(string id, string name, string country,
        string design = null, string shirt = null)
    {
        if (!string.IsNullOrEmpty(design))
        {
            var flag = Of(null, design);
            if (flag.ClassListContains("team-design")) { flag.tooltip = name; return flag; }
        }
        if (string.IsNullOrWhiteSpace(name)) return Of(country, null);
        var mark = SportsUI.Group("flag");
        mark.AddToClassList("club-mark");
        mark.tooltip = string.IsNullOrEmpty(country) ? name : $"{name} · {country}";
        var crest = string.IsNullOrEmpty(id) ? TeamLook.Crest(name) : TeamLook.CrestOf(id);
        if (crest != null)
        {
            mark.style.backgroundImage = crest;
            mark.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            return mark;
        }

        string key = name.Trim().ToUpperInvariant();
        var words = key.Split(new[] { ' ', '-', '.' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w != "FC" && w != "CF" && w != "AFC" && w != "SC").ToArray();
        string letters = words.Length >= 2 ? $"{words[0][0]}{words[1][0]}" :
            new string((words.FirstOrDefault() ?? key).Where(char.IsLetterOrDigit).Take(2).ToArray());
        if (letters.Length == 0) letters = "•";
        var initials = Kit.Text(letters, "club-initials");
        initials.enableRichText = false;
        initials.pickingMode = PickingMode.Ignore;
        mark.Add(initials);
        uint hash = 0;
        foreach (char ch in key) hash = unchecked(31 * hash + ch);
        var accent = Color.HSVToRGB((hash % 360) / 360f, .58f, 1f);
        Color? custom = TeamLook.ColorOf(shirt);
        var paint = custom ?? accent;
        paint.a = 1;
        mark.generateVisualContent += ctx =>
        {
            var p = ctx.painter2D;
            float w = mark.contentRect.width, h = mark.contentRect.height;
            if (w < 4 || h < 4) return;
            Vector2 Point(float x, float y) => new Vector2(w * x, h * y);
            p.BeginPath();
            p.MoveTo(Point(.5f, .045f));
            p.LineTo(Point(.94f, .13f));
            p.LineTo(Point(.89f, .66f));
            p.LineTo(Point(.72f, .85f));
            p.LineTo(Point(.5f, .97f));
            p.LineTo(Point(.28f, .85f));
            p.LineTo(Point(.11f, .66f));
            p.LineTo(Point(.06f, .13f));
            p.ClosePath();
            p.fillColor = Color.Lerp(new Color32(11, 19, 36, 255), paint, .28f);
            p.Fill();
            p.lineWidth = w > 30 ? 2 : 1;
            p.strokeColor = Color.Lerp(paint, Color.white, .35f);
            p.Stroke();
        };
        return mark;
    }

    public static VisualElement Of(string country, string design)
    {
        var f = new VisualElement();
        f.AddToClassList("flag");
        if (!string.IsNullOrEmpty(design))
        {
            try
            {
                var d = Newtonsoft.Json.Linq.JObject.Parse(design);
                if (TeamLook.ColorOf((string)d["background"]) is Color background)
                {
                    f.AddToClassList("team-design");
                    f.style.backgroundColor = background;
                    string pattern = (string)d["pattern"], emblem = (string)d["emblem"];
                    var band = TeamLook.ColorOf((string)d["band"]) ?? Color.white;
                    var ink = TeamLook.ColorOf((string)d["emblem_color"]) ?? Color.white;
                    f.generateVisualContent += ctx => Draw(ctx, pattern, band, emblem, ink);
                    return f;
                }
            }
            catch (Newtonsoft.Json.JsonException) { }
            catch (ArgumentException) { }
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

    /// <summary>A design's band through the middle, by its pattern, and its emblem on it.</summary>
    static void Draw(MeshGenerationContext ctx, string pattern, Color band, string emblem, Color ink)
    {
        var p = ctx.painter2D;
        float w = ctx.visualElement.layout.width, h = ctx.visualElement.layout.height;
        if (float.IsNaN(w) || float.IsNaN(h)) return;
        void Fill(Color color, params Vector2[] points)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++) p.LineTo(points[i]);
            p.ClosePath();
            p.Fill();
        }
        void Box(float x, float y, float width, float height) => Fill(band, new Vector2(x, y), new Vector2(x + width, y),
            new Vector2(x + width, y + height), new Vector2(x, y + height));
        if (pattern == "horizontal") Box(0, h / 3, w, h / 3);
        else if (pattern == "vertical") Box(w / 3, 0, w / 3, h);
        // the emblem's points across a square from -1 to 1, its middle the flag's
        float r = h * (pattern == "horizontal" || pattern == "vertical" ? .18f : .35f);
        var points = Emblem(emblem);
        for (int i = 0; i < points.Length; i++) points[i] = new Vector2(w / 2 + points[i].x * r, h / 2 + points[i].y * r);
        Fill(ink, points);
    }

    static Vector2[] Emblem(string name)
    {
        Vector2[] Round(int n, Func<int, float> radius)
        {
            var points = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float a = 2 * Mathf.PI * i / n - Mathf.PI / 2;
                points[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius(i);
            }
            return points;
        }
        Vector2[] Of(params float[] xy)
        {
            var points = new Vector2[xy.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
            return points;
        }
        return name switch
        {
            "star" => Round(10, i => i % 2 == 0 ? 1 : .42f),
            "circle" => Round(24, _ => .85f),
            "heart" => Of(0, .95f, -.95f, -.05f, -.95f, -.5f, -.65f, -.85f, -.3f, -.85f, 0, -.5f, .3f, -.85f, .65f, -.85f, .95f, -.5f, .95f, -.05f),
            "crown" => Of(-.95f, .75f, -.95f, -.6f, -.45f, 0, 0, -.85f, .45f, 0, .95f, -.6f, .95f, .75f),
            "bolt" => Of(.25f, -1, -.65f, .15f, -.05f, .15f, -.25f, 1, .65f, -.2f, .05f, -.2f),
            _ => Of(-.8f, -.75f, 0, -1, .8f, -.75f, .8f, .1f, .45f, .65f, 0, 1, -.45f, .65f, -.8f, .1f),
        };
    }
}
