// The Watch page, as the web app's (ADR-0283): a search, the chips ("Mine" first), "Live now" and "Matches",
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
    static readonly (string label, string value)[] Chips =
        { ("All", null), ("Mine", "mine"), ("Leagues", "league"), ("Cups", "cup"), ("Friendlies", "friendly") };

    readonly IWatchApi watch;
    readonly Action<WatchItem> openMatch;
    readonly TextField search;
    readonly VisualElement chips;
    readonly VisualElement filters = new VisualElement();
    readonly VisualElement results = new VisualElement();
    readonly ScrollView parts;
    readonly Label error;
    string chip = "mine";
    WatchList list;
    readonly MatchPart live, past;
    IVisualElementScheduledItem typing;

    public WatchPage(IWatchApi watch, Action<WatchItem> openMatch)
    {
        this.watch = watch;
        this.openMatch = openMatch;
        style.flexGrow = 1;
        search = new TextField();
        search.AddToClassList("search");
        search.textEdition.placeholder = "Search teams or clubs";
        search.RegisterValueChangedCallback(_ =>
        {
            typing?.Pause();
            typing = schedule.Execute(Reload).StartingIn(300);
        });
        var head = new VisualElement();
        head.AddToClassList("watch-head");
        head.Add(Kit.Text("WATCH", "page-title"));
        var field = new VisualElement();
        field.AddToClassList("search-box");
        field.Add(search);
        field.Add(P11Icons.Of("search", 18));
        head.Add(field);
        filters.style.flexShrink = 0;
        var controls = SportsUI.Group("watch-controls", head);
        filters.Add(controls);
        chips = new VisualElement();
        chips.AddToClassList("chips");
        chips.AddToClassList("watch-filters");
        controls.Add(chips);
        error = new Label();
        error.AddToClassList("error");
        error.AddToClassList("watch-error");
        error.style.display = DisplayStyle.None;
        filters.Add(error);
        Add(filters);
        parts = new ScrollView(ScrollViewMode.Vertical)
        {
            verticalScrollerVisibility = ScrollerVisibility.Hidden,
            style = { flexGrow = 1, flexBasis = 0, minHeight = 0 }
        };
        live = new MatchPart("Live now", "No live matches right now.", this);
        past = new MatchPart("Replays", "No replays found.", this);
        parts.RegisterCallback<GeometryChangedEvent>(_ => Render());
        results.style.flexShrink = 0;
        results.style.flexGrow = 1;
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
        DrawChips();
        Reload();
        // (refreshed in place: the cards stay until the new list has come, never a blank page, kam)
        schedule.Execute(Load).Every(5000);
    }

    void DrawChips()
    {
        foreach (var (label, value) in Chips)
        {
            var c = Kit.Chip(label, chip == value, () =>
            {
                chip = value;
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
        try
        {
            var got = await watch.List(search.value, chip == "mine" ? null : chip, chip == "mine");
            if (asked != asks) return; // a newer ask's answer is the one shown
            list = got;
            error.style.display = DisplayStyle.None;
            Render();
        }
        catch (ApiException e) { if (asked == asks) ShowError(e.Message); }
        catch (Exception e) { if (asked == asks) ShowError("P11 cannot be reached: " + e.Message); }
    }

    void ShowError(string message)
    {
        if (list == null) results.Clear();
        error.text = message;
        error.style.display = DisplayStyle.Flex;
    }

    void Render()
    {
        if (list == null) return;
        float width = parts.resolvedStyle.width, height = parts.resolvedStyle.height;
        if (float.IsNaN(width) || width <= 0) return;
        if (height <= 0 || float.IsNaN(height)) return;
        int columns = Mathf.Clamp(Mathf.FloorToInt((width + 12) / 358), 1, 5);
        bool mobile = width < 630;
        bool hero = list.Live.Count == 1 || mobile;
        int rows = Mathf.Max(2, Mathf.FloorToInt((height - (mobile ? 108 : 132)) / (mobile ? 116 : 138)));
        // V4.9.2 keeps live fixtures on one page row when replays are also available.
        bool mixed = list.Live.Count > 0 && list.Past.Count > 0;
        int liveRows = list.Live.Count == 0 ? 0 : hero || mixed ? 1 :
            Math.Min((list.Live.Count + columns - 1) / columns, Math.Max(1, rows / 2));
        if (live.parent == null)
        {
            results.Clear();
            results.Add(live);
            results.Add(past);
        }
        bool none = list.Live.Count == 0 && list.Past.Count == 0;
        live.SetLiveStatus(list.Live.Count == 0, none);
        int liveColumns = hero ? 1 : Math.Max(1, Math.Min(columns, list.Live.Count));
        live.Draw(list.Live, Math.Max(1, liveRows) * liveColumns, liveColumns, hero);
        int replayRows = Math.Max(1, rows - liveRows);
        if (mixed && !mobile) replayRows = Math.Min(2, replayRows);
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
            title.text = noResults ? "No matches found. Try another team or filter." :
                noLive ? empty.text : "Live now";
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
                    card = new Fixture(item => { selected = item.MatchId; owner.openMatch(item); });
                    if (slot < cards.childCount) cards.RemoveAt(slot);
                    cards.Insert(slot, card);
                }
                card.style.width = width;
                card.style.marginRight = slot % columns == columns - 1 ? 0 : 12;
                card.Bind(m, hero);
                if (!pageChanged && m.MatchId == anchor) target = card;
            }
            while (cards.childCount > end - start) cards.RemoveAt(cards.childCount - 1);
            if (toCard || (current != null && current.panel == null))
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

        public void Bind(WatchItem m, bool hero)
        {
            Match = m;
            tooltip = $"{m.HomeName} – {m.AwayName}";
            EnableInClassList("featured", hero);
            EnableInClassList("long-fixture", Math.Max(m.HomeName?.Length ?? 0, m.AwayName?.Length ?? 0) > 16);
            EnableInClassList("in-play", m.Live);
            pitch.style.display = hero ? DisplayStyle.None : DisplayStyle.Flex;
            art.style.display = hero ? DisplayStyle.Flex : DisplayStyle.None;
            live.style.display = m.Live ? DisplayStyle.Flex : DisplayStyle.None;
            kind.text = (m.Kind ?? "").ToUpperInvariant();
            mine.style.display = m.Mine ? DisplayStyle.Flex : DisplayStyle.None;
            watch.text = m.Live ? "Watch" : "Replay";
            time.text = m.Live ? m.Tick is uint t ? $"{t / 600:00}:{t / 10 % 60:00} of 15:00" : "" :
                (m.FinishedAt ?? m.KickoffAt).ToLocalTime().ToString("dd MMM · HH:mm");
            homeGoals.text = m.HomeGoals?.ToString() ?? "–";
            awayGoals.text = m.AwayGoals?.ToString() ?? "–";
            var key = $"{hero}|{tooltip}|{m.HomeCountry}|{m.AwayCountry}|{m.HomeFlag}|{m.AwayFlag}|{m.HomeBot}|{m.AwayBot}";
            if (identity == key) return;
            identity = key;
            teams.Clear();
            AddTeam(hero ? m.HomeName?.ToUpperInvariant() : m.HomeName, m.HomeCountry, m.HomeFlag, m.HomeBot, homeGoals);
            AddTeam(hero ? m.AwayName?.ToUpperInvariant() : m.AwayName, m.AwayCountry, m.AwayFlag, m.AwayBot, awayGoals);
        }

        void AddTeam(string name, string country, string flag, bool bot, Label goals)
        {
            var row = new VisualElement();
            row.AddToClassList("fixture-side");
            row.Add(TeamFlag.Of(country, flag, bot));
            var team = Kit.Text(name, "fixture-name");
            team.enableRichText = false;
            row.Add(team);
            row.Add(goals);
            teams.Add(row);
        }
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
