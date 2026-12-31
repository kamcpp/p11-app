// What the app shows over the Stadium Viewer (ADR-0294, step 1.6.6a), as the web viewer does: P11's scoreboard
// (flags, names, scorers and minutes, cautions, the score, the clock and phase or the pause counted down, the real
// time, LIVE or REPLAY), the replay's controls (play and pause, 1×, 4× and 16×, the scrubber) and the settings
// (Stamina bars, shirt numbers, names, the scoreboard shown and see-through, sound; kept for the account).
using System;
using System.Linq;
using P11.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class ViewerOverlay : VisualElement
{
    readonly Func<P11Source> source;
    readonly VisualElement board, replayBar, settings, eventsPanel, statsPanel, statsRows, inspector, inspectorRows, inspectorRadar, subsBoard;
    readonly Label inspectorTitle;
    string inspectorFor;
    bool radarDrawn;
    /// <summary>Each Player's place at the last frame seen, and its tick, for an inspected Player's speed.</summary>
    readonly System.Collections.Generic.Dictionary<string, (float x, float y, uint tick)> lastPlaces =
        new System.Collections.Generic.Dictionary<string, (float, float, uint)>();
    float inspectedSpeed = -1f;
    /// <summary>The sides' Players' Abilities, and the Ability categories, for the inspector's Ability Diagram (P11
    /// ADR-0343).</summary>
    public readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, int>> Abilities =
        new System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, int>>();
    public System.Collections.Generic.List<(string, System.Collections.Generic.List<(string, string)>)> Categories =
        new System.Collections.Generic.List<(string, System.Collections.Generic.List<(string, string)>)>();
    readonly Label statsHome, statsAway;
    bool statsShownAtFullTime;
    double statsBuilt;
    readonly VisualElement monitoringPanel;
    readonly ScrollView monitoringRows;
    double monitoringBuilt;
    readonly ScrollView eventsList;
    long eventsShown = -1;
    readonly Label score, clock, how, homeName, awayName, homeScorers, awayScorers, homeCards, awayCards;
    readonly VisualElement homeFlag, awayFlag, scorersRow;
    readonly Label loading, buffering;
    readonly Button play;
    readonly Button[] speeds = new Button[3];
    readonly Slider scrubber;
    MatchInfo info;
    bool replay;
    long seekAt = -1;
    double seekWhen;

    public ViewerOverlay(Func<P11Source> source)
    {
        this.source = source;
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.left = style.right = style.top = style.bottom = 0;

        // the scoreboard, small (kam: "too big scoreboard, make the hehgit half, widht half, re-aarange the elements, and
        // show it left bottom next between live and mini pitch"): the sides and the score on one line, the clock and
        // how it is watched under it, the scorers under that only once there are goals
        board = new VisualElement();
        board.AddToClassList("scoreboard");
        var top = new VisualElement();
        top.AddToClassList("sb-row");
        homeFlag = new VisualElement();
        homeFlag.AddToClassList("sb-flagbox");
        awayFlag = new VisualElement();
        awayFlag.AddToClassList("sb-flagbox");
        Label Text(string cls)
        {
            var l = new Label();
            l.AddToClassList(cls);
            return l;
        }
        homeName = Text("sb-name");
        homeName.AddToClassList("sb-name-home");
        awayName = Text("sb-name");
        awayName.AddToClassList("sb-name-away");
        homeCards = Text("sb-cards");
        awayCards = Text("sb-cards");
        score = Text("sb-score");
        score.text = "0 – 0";
        homeStripe = new VisualElement();
        homeStripe.AddToClassList("sb-stripe");
        homeStripe.AddToClassList("sb-stripe-home");
        awayStripe = new VisualElement();
        awayStripe.AddToClassList("sb-stripe");
        awayStripe.AddToClassList("sb-stripe-away");
        top.Add(homeFlag);
        top.Add(homeName);
        top.Add(homeCards);
        top.Add(homeStripe);
        top.Add(score);
        top.Add(awayStripe);
        top.Add(awayCards);
        top.Add(awayName);
        top.Add(awayFlag);
        board.Add(top);
        var under = new VisualElement();
        under.AddToClassList("sb-row");
        under.AddToClassList("sb-under");
        clock = Text("sb-clock");
        how = Text("sb-how");
        under.Add(clock);
        under.Add(how);
        board.Add(under);
        var scorers = new VisualElement();
        scorers.AddToClassList("sb-row");
        scorers.AddToClassList("sb-under");
        homeScorers = Text("sb-scorers");
        homeScorers.AddToClassList("sb-scorers-home");
        awayScorers = Text("sb-scorers");
        awayScorers.AddToClassList("sb-scorers-away");
        scorers.Add(homeScorers);
        scorers.Add(awayScorers);
        board.Add(scorers);
        scorersRow = scorers;
        Add(board);

        replayBar = new VisualElement();
        replayBar.AddToClassList("replay-bar");
        play = new Button(() => { if (source() is P11Source s) s.Paused = !s.Paused; }) { text = "❚❚" };
        play.AddToClassList("replay-button");
        replayBar.Add(play);
        uint[] values = { 1, 4, 16 };
        for (int i = 0; i < 3; i++)
        {
            uint v = values[i];
            speeds[i] = new Button(() => { if (source() is P11Source s) s.Speed = v; }) { text = $"{v}×" };
            speeds[i].AddToClassList("replay-speed");
            replayBar.Add(speeds[i]);
        }
        scrubber = new Slider(0, 9000 * 100L) { style = { flexGrow = 1 } };
        scrubber.AddToClassList("replay-scrubber");
        scrubber.RegisterValueChangedCallback(e =>
        {
            // a drag: the replay moved once it settles
            if (source() is P11Source s && Math.Abs(e.newValue - s.AtMs) > 1500)
            {
                seekAt = (long)e.newValue;
                seekWhen = Time.realtimeSinceStartupAsDouble + 0.3;
            }
        });
        replayBar.Add(scrubber);
        Add(replayBar);

        // the Match Statistics (P11 todo 1.5.36): see-through, a close button; opened by the Statistics button at any
        // time, by itself at full time, hidden until then; under the settings menu where they meet
        statsPanel = new VisualElement();
        statsPanel.AddToClassList("stats-panel");
        statsPanel.style.display = DisplayStyle.None;
        var statsHead = new VisualElement();
        statsHead.AddToClassList("events-head");
        var statsTitle = new Label("Match Statistics");
        statsTitle.AddToClassList("events-title");
        statsHead.Add(statsTitle);
        var closeStats = new Button(() => statsPanel.style.display = DisplayStyle.None) { text = "×" };
        closeStats.AddToClassList("events-close");
        statsHead.Add(closeStats);
        statsPanel.Add(statsHead);
        var statsNames = new VisualElement();
        statsNames.AddToClassList("stats-names");
        statsHome = new Label();
        statsHome.AddToClassList("stats-name");
        statsAway = new Label();
        statsAway.AddToClassList("stats-name");
        statsAway.AddToClassList("stats-name-away");
        statsNames.Add(statsHome);
        statsNames.Add(statsAway);
        statsPanel.Add(statsNames);
        statsRows = new ScrollView();
        statsRows.AddToClassList("stats-rows");
        statsPanel.Add(statsRows);
        Add(statsPanel);

        // Monitoring (P11 todo 2.6, ADR-0447): what became of the calls to Jev and what they cost, as the Statistics and in
        // their place
        monitoringPanel = new VisualElement();
        monitoringPanel.AddToClassList("stats-panel");
        monitoringPanel.AddToClassList("monitoring-panel");
        monitoringPanel.style.display = DisplayStyle.None;
        var monitoringHead = new VisualElement();
        monitoringHead.AddToClassList("events-head");
        var monitoringTitle = new Label("Monitoring");
        monitoringTitle.AddToClassList("events-title");
        monitoringHead.Add(monitoringTitle);
        var closeMonitoring = new Button(() => monitoringPanel.style.display = DisplayStyle.None) { text = "×" };
        closeMonitoring.AddToClassList("events-close");
        monitoringHead.Add(closeMonitoring);
        monitoringPanel.Add(monitoringHead);
        monitoringRows = new ScrollView();
        monitoringRows.AddToClassList("stats-rows");
        monitoringPanel.Add(monitoringRows);
        Add(monitoringPanel);

        // a Player's inspector (P11 ADR-0343): clicked on, a see-through card with a close button
        inspector = new VisualElement();
        inspector.AddToClassList("inspector-panel");
        inspector.style.display = DisplayStyle.None;
        var inspectorHead = new VisualElement();
        inspectorHead.AddToClassList("events-head");
        inspectorTitle = new Label();
        inspectorTitle.AddToClassList("events-title");
        inspectorHead.Add(inspectorTitle);
        var closeInspector = new Button(() => ViewerContext.Inspected = null) { text = "×" };
        closeInspector.AddToClassList("events-close");
        inspectorHead.Add(closeInspector);
        inspector.Add(inspectorHead);
        // (scrolled where the screen is lower than the panel, a phone's)
        var inspectorScroll = new ScrollView(ScrollViewMode.Vertical);
        inspectorScroll.AddToClassList("panel-scroll");
        inspectorRows = new VisualElement();
        inspectorScroll.Add(inspectorRows);
        inspectorRadar = new VisualElement();
        inspectorScroll.Add(inspectorRadar);
        inspector.Add(inspectorScroll);
        Add(inspector);
        // the substitutions waiting for the next stoppage, stacked at the bottom left until made (P11 todo 1.5.81)
        subsBoard = new VisualElement();
        subsBoard.AddToClassList("subs-board");
        subsBoard.name = "subs-board";
        subsBoard.style.display = DisplayStyle.None;
        Add(subsBoard);

        settings = new VisualElement();
        settings.AddToClassList("settings-menu");
        settings.style.display = DisplayStyle.None;
        Add(settings);
        // every event, live, in a see-through panel with a close button (P11 ADR-0344), the newest on top
        eventsPanel = new VisualElement();
        eventsPanel.AddToClassList("events-panel");
        eventsPanel.style.display = DisplayStyle.None;
        var eventsHead = new VisualElement();
        eventsHead.AddToClassList("events-head");
        var eventsTitle = new Label("Events");
        eventsTitle.AddToClassList("events-title");
        eventsHead.Add(eventsTitle);
        var closeEvents = new Button(() => eventsPanel.style.display = DisplayStyle.None) { text = "×" };
        closeEvents.AddToClassList("events-close");
        eventsHead.Add(closeEvents);
        eventsPanel.Add(eventsHead);
        eventsList = new ScrollView();
        eventsList.AddToClassList("events-list");
        eventsPanel.Add(eventsList);
        Add(eventsPanel);
        // until the Match's first frame: a loading state, never a still or empty stadium (kam: "the ui/ux sometimes
        // hangs and become not-responding, these must be replaced with loadings")
        loading = new Label("Loading the Match…");
        loading.AddToClassList("viewer-loading");
        Add(loading);
        // (a seek or a speed change: the picture held while the frames come, said so)
        buffering = new Label("Buffering…");
        buffering.AddToClassList("viewer-buffering");
        buffering.pickingMode = PickingMode.Ignore;
        Add(buffering);
        schedule.Execute(Refresh).Every(200);
    }

    /// <summary>A Match opened: its sides, and whether it is a replay.</summary>
    VisualElement homeStripe, awayStripe;

    /// <summary>A side's stripe in its shirt's color (`#rrggbb`); none known, the stylesheet's.</summary>
    static void Stripe(VisualElement stripe, string hex)
    {
        if (stripe != null && ColorUtility.TryParseHtmlString(hex ?? "", out var c)) stripe.style.backgroundColor = c;
    }

    public void Open(MatchInfo m, bool isReplay)
    {
        if (info?.MatchId != m.MatchId) loading.style.display = DisplayStyle.Flex;
        info = m;
        replay = isReplay;
        homeName.text = m.HomeName;
        awayName.text = m.AwayName;
        // each side's stripe its shirt's color (kam: "The bars showin the score board ust follow these colors")
        Stripe(homeStripe, m.HomeShirt);
        Stripe(awayStripe, m.AwayShirt);
        homeFlag.Clear();
        homeFlag.Add(TeamFlag.Of(m.HomeCountry, m.HomeFlag, m.HomeTeamId == null));
        awayFlag.Clear();
        awayFlag.Add(TeamFlag.Of(m.AwayCountry, m.AwayFlag, m.AwayTeamId == null));
        replayBar.style.display = isReplay ? DisplayStyle.Flex : DisplayStyle.None;
        seekAt = -1;
        // (a Match opened: its events listed afresh, a replay's key moments links; its statistics hidden until its full
        // time)
        eventsShown = -1;
        statsShownAtFullTime = false;
        statsPanel.style.display = DisplayStyle.None;
        monitoringPanel.style.display = DisplayStyle.None;
    }

    /// <summary>The settings menu, its three switches bound to the viewer and kept for the account.</summary>
    /// <summary>The settings menu closed (kam: "when anywhere outside the settings menu is clicked, it must be closed").</summary>
    public void CloseSettings() => settings.style.display = DisplayStyle.None;

    /// <summary>A click or tap on `target` (none: the stadium) closes the statistics unless it is on them, or on the
    /// Statistics button, which toggles them itself (P11 todo 2.6a); Monitoring the same (2.6e).</summary>
    public void CloseStatisticsOutside(VisualElement target)
    {
        if (!Within(target, statsPanel) && !(target is Button { text: "Statistics" })) statsPanel.style.display = DisplayStyle.None;
        if (!Within(target, monitoringPanel) && !(target is Button { text: "Monitoring" })) monitoringPanel.style.display = DisplayStyle.None;
    }

    /// <summary>Whether the Match has Monitoring to show: Jev manages a side of the User's.</summary>
    public bool HasMonitoring => source() is P11Source s && (s.HomeMonitoring ?? s.AwayMonitoring) != null;

    /// <summary>Monitoring opened, or closed again (P11 todo 2.6).</summary>
    public void ToggleMonitoring()
    {
        bool open = monitoringPanel.style.display != DisplayStyle.Flex;
        monitoringPanel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        monitoringBuilt = 0;
        if (open) ShowMonitoring();
    }

    /// <summary>Monitoring's rows, redrawn every second while shown.</summary>
    void ShowMonitoring()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (monitoringPanel.style.display != DisplayStyle.Flex || now - monitoringBuilt < 1 || !HasMonitoring) return;
        monitoringBuilt = now;
        var s = source();
        ShowMonitoring((info?.HomeName ?? "Home", s.HomeMonitoring), (info?.AwayName ?? "Away", s.AwayMonitoring));
    }

    /// <summary>The rows of the sides that have any, each under its Team's name.</summary>
    public void ShowMonitoring(params (string team, SideMonitoring calls)[] sides)
    {
        monitoringRows.Clear();
        Label Line(VisualElement on, string text, string cls)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            on.Add(l);
            return l;
        }
        foreach (var (team, calls) in sides)
        {
            if (calls == null) continue;
            Line(monitoringRows, team, "stats-name");
            foreach (var (group, rows) in MonitoringRows.Of(calls))
            {
                Line(monitoringRows, group, "monitoring-group");
                foreach (var (label, figure) in rows)
                {
                    var row = new VisualElement();
                    row.AddToClassList("monitoring-row");
                    Line(row, label, "monitoring-label");
                    Line(row, figure, "monitoring-figure");
                    monitoringRows.Add(row);
                }
            }
        }
    }

    /// <summary>Whether a picked element is the settings menu or within it.</summary>
    public bool InSettings(VisualElement e) => Within(e, settings);

    /// <summary>Whether a clicked element is in `panel`, or in a dropdown's open list (drawn apart from the panel it
    /// belongs to: a choice picked there is no click outside).</summary>
    public static bool Within(VisualElement e, VisualElement panel)
    {
        for (; e != null; e = e.parent)
            if (e == panel || e.ClassListContains("unity-base-dropdown")) return true;
        return false;
    }

    /// <summary>The inspected Player's card (P11 ADR-0343): what it is doing, its speed against its limits, its
    /// Stamina, Condition, reaction and last call, who it sees, the touches it saw, its Ability Diagram (a Bot's Player
    /// none); hidden when none is inspected.</summary>
    void ShowInspector()
    {
        var s = source();
        var f = s?.Latest;
        if (f == null) return;
        foreach (var q in f.Players)
        {
            if (q.PlayerId == ViewerContext.Inspected && lastPlaces.TryGetValue(q.PlayerId, out var was) && f.Tick > was.tick)
                inspectedSpeed = (float)Math.Sqrt((q.X - was.x) * (q.X - was.x) + (q.Y - was.y) * (q.Y - was.y)) /
                                 ((f.Tick - was.tick) * .1f);
            lastPlaces[q.PlayerId] = (q.X, q.Y, f.Tick);
        }
        var p = f.Players.FirstOrDefault(q => q.PlayerId == ViewerContext.Inspected);
        if (p == null)
        {
            inspector.style.display = DisplayStyle.None;
            return;
        }
        inspector.style.display = DisplayStyle.Flex;
        inspectorTitle.text = $"#{p.ShirtNumber} {Name(s, p.PlayerId, f)}";
        string Speed(float v) => v > 0 ? $"{v:0.0} m/s" : "–";
        // (a viewer behind gets neither, both 0: none shown)
        bool stripped = p.Stamina <= 0f && p.Condition <= 0f;
        string Share(float v) => stripped ? "–" : $"{Math.Round(v * 100)}%";
        var seen = Inspector.SeenBy(f, p);
        int mates = seen.Count(q => q.Side == p.Side);
        string Clock(uint t) => $"{t / 600}:{t / 10 % 60:00}";
        var lines = new[]
        {
            $"Doing: {Inspector.Doing(p.Doing)}",
            $"Speed: {(inspectedSpeed >= 0 ? $"{inspectedSpeed:0.0} m/s" : "–")}  ·  sprint {Speed(p.TopSpeed)}  ·  carry {Speed(p.CarrySpeed)}",
            $"Stamina: {Share(p.Stamina)}  ·  Condition: {Share(p.Condition)}",
            $"Reaction: {(p.ReactionMs > 0 ? $"{p.ReactionMs} ms" : "–")}",
            $"Last call: {(string.IsNullOrEmpty(p.Call) ? "–" : p.Call)}",
            $"Sees: {seen.Count} Players ({mates} teammates, {seen.Count - mates} opponents)",
            "Touches it saw: " + (p.TouchesSeen.Count == 0 ? "–" : string.Join(", ", p.TouchesSeen.Select(t => $"{Name(s, t.PlayerId, f)} {Clock(t.Tick)}"))),
        };
        inspectorRows.Clear();
        foreach (var line in lines)
        {
            var l = new Label(line);
            l.AddToClassList("events-row");
            inspectorRows.Add(l);
        }
        // (its Ability Diagram drawn once its Abilities are read, a Bot's Players' too: P11 todo 1.5.58)
        bool known = Abilities.TryGetValue(p.PlayerId, out var held) && Categories.Count > 0;
        if (inspectorFor == p.PlayerId && (radarDrawn || !known)) return;
        if (inspectorFor != p.PlayerId) inspectedSpeed = -1f;
        inspectorFor = p.PlayerId;
        radarDrawn = known;
        inspectorRadar.Clear();
        if (known)
        {
            var axes = new System.Collections.Generic.List<(string, int, Color)>();
            for (int i = 0; i < Categories.Count; i++)
                foreach (var (id, name) in Categories[i].Item2)
                    axes.Add((name, held.TryGetValue(id, out var v) ? v : 0, PlayerPage.CategoryColors[i % PlayerPage.CategoryColors.Length]));
            // big enough that its labels do not overlap one another or the wheel (P11 todo 1.5.70)
            inspectorRadar.Add(new AbilityRadar(axes, 440));
        }
        else
        {
            var none = new Label("Reading its Abilities…");
            none.AddToClassList("events-row");
            inspectorRadar.Add(none);
        }
    }

    /// <summary>The Match Statistics opened, or closed again (P11 todo 1.5.36).</summary>
    public void ToggleStatistics()
    {
        bool open = statsPanel.style.display != DisplayStyle.Flex;
        statsPanel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        statsBuilt = 0;
        if (open) ShowStatistics();
    }

    /// <summary>The statistics' rows, redrawn every second while shown; at full time shown by themselves, once.</summary>
    void ShowStatistics()
    {
        var f = source()?.Latest;
        if (f?.HomeStats == null || f.AwayStats == null) return;
        if (f.Phase == Phase.Finished && !statsShownAtFullTime)
        {
            statsShownAtFullTime = true;
            monitoringPanel.style.display = DisplayStyle.None;
            statsPanel.style.display = DisplayStyle.Flex;
            statsBuilt = 0;
        }
        double now = Time.realtimeSinceStartupAsDouble;
        if (statsPanel.style.display != DisplayStyle.Flex || now - statsBuilt < 1) return;
        statsBuilt = now;
        statsHome.text = info?.HomeName ?? "Home";
        statsAway.text = info?.AwayName ?? "Away";
        Color Side(string hex, string fallback) =>
            ColorUtility.TryParseHtmlString(string.IsNullOrEmpty(hex) ? fallback : hex, out var c) ? c : Color.white;
        var home = Side(info?.HomeShirt, "#1E63D6");
        var away = Side(info?.AwayShirt, "#E0262B");
        statsRows.Clear();
        foreach (var (label, h, a, share) in StatRows.Of(f.HomeStats, f.AwayStats))
        {
            var row = new VisualElement();
            row.AddToClassList("stats-row");
            var figures = new VisualElement();
            figures.AddToClassList("stats-figures");
            Label Cell(string text, string cls)
            {
                var l = new Label(text);
                l.AddToClassList(cls);
                figures.Add(l);
                return l;
            }
            Cell(h, "stats-home");
            Cell(label, "stats-label");
            Cell(a, "stats-away");
            row.Add(figures);
            // each side's share, home from the left in its shirt's color, away from the right in its
            var bar = new VisualElement();
            bar.AddToClassList("stats-bar");
            var left = new VisualElement { style = { flexGrow = share, backgroundColor = home } };
            var right = new VisualElement { style = { flexGrow = 1 - share, backgroundColor = away } };
            bar.Add(left);
            bar.Add(right);
            row.Add(bar);
            statsRows.Add(row);
        }
    }

    /// <summary>The events panel opened, or closed again (P11 ADR-0344).</summary>
    public void ToggleEvents()
    {
        bool open = eventsPanel.style.display != DisplayStyle.Flex;
        eventsPanel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        eventsShown = -1;
        if (open) ShowEvents();
    }

    /// <summary>The events panel's list, the newest on top, redrawn when more have come.</summary>
    void ShowEvents()
    {
        var s = source();
        var f = s?.Latest;
        if (eventsPanel.style.display != DisplayStyle.Flex || s == null || f == null) return;
        var events = s.Events();
        // (redrawn when more came, or a seek changed them: their count and the newest one's tick)
        long shown = events.Length * 100000L + (events.Length > 0 ? events[events.Length - 1].Tick : 0);
        if (shown == eventsShown) return;
        eventsShown = shown;
        eventsList.Clear();
        for (int i = events.Length - 1; i >= 0 && i >= events.Length - 200; i--)
        {
            var e = events[i];
            string words = EventWords.Of(e, id => Name(s, id, f));
            if (string.IsNullOrEmpty(words)) continue;
            string side = e.Kind == EventKind.PhaseChanged ? "" : (e.Side == Side.Home ? info?.HomeName : info?.AwayName) ?? "";
            var row = new Label($"{e.Tick / 600}:{e.Tick / 10 % 60:00}  {side}  {words}");
            row.AddToClassList("events-row");
            // in a replay, a goal, card or save jumps the replay to 3 seconds before it (P11 ADR-0365, ADR-0371)
            if (replay && EventWords.KeyMoment(e))
            {
                row.AddToClassList("events-moment");
                long at = EventWords.MomentStart(e) * 100L;
                row.RegisterCallback<ClickEvent>(_ =>
                {
                    seekAt = at;
                    seekWhen = Time.realtimeSinceStartupAsDouble;
                });
            }
            eventsList.Add(row);
        }
    }

    public void ToggleSettings(string account)
    {
        if (settings.style.display == DisplayStyle.Flex)
        {
            settings.style.display = DisplayStyle.None;
            return;
        }
        settings.Clear();
        // (scrolled where the screen is lower than the menu, a phone's: kam)
        var list = new ScrollView(ScrollViewMode.Vertical);
        list.AddToClassList("panel-scroll");
        settings.Add(list);
        void Switch(string label, string key, bool now)
        {
            // the box on the left of its text, on its line (P11 todo 1.5.75)
            var t = new Toggle { text = label, value = now };
            t.AddToClassList("settings-toggle");
            t.RegisterValueChangedCallback(e => ViewerSettings.Set(account, key, e.newValue));
            list.Add(t);
        }
        Switch("Stamina bars", "stamina", ViewerContext.Stamina);
        Switch("Condition bars", "condition", ViewerContext.Condition);
        Switch("Calls", "calls", ViewerContext.Clouds);
        Switch("Shirt numbers", "numbers", ViewerContext.Numbers);
        Switch("Names", "names", ViewerContext.Names);
        Switch("Scoreboard", "board", ViewerContext.BoardShown);
        if (!Phone.On) Switch("Transparent scoreboard", "board-clear", ViewerContext.BoardClear);
        Switch("Sound", "sound", ViewerContext.Sound ?? true);
        // (P11 ADR-0342: the circles in each side's color in the Match, the mini pitch, the referee's decisions, the
        // ball's height, the A7 / B3 labels)
        Switch("Circles", "circles", ViewerContext.Circles);
        Switch("Mini pitch", "radar", ViewerContext.Radar);
        Switch("Referee's decisions", "decisions", ViewerContext.Decisions);
        Switch("Ball height", "ball-height", ViewerContext.BallHeight);
        Switch("A7 / B3 labels", "labels", ViewerContext.Labels);
        // the camera, the Director and the look (P11 ADR-0341; also on the keys 1 to 5, C, D, N, V, G)
        void Choice(string label, string key, string[] names, string[] values, string now)
        {
            int at = System.Array.IndexOf(values, now);
            var d = new DropdownField(label, new System.Collections.Generic.List<string>(names), at < 0 ? 0 : at);
            d.AddToClassList("settings-choice");
            d.RegisterValueChangedCallback(e => ViewerSettings.Set(account, key, values[d.index]));
            list.Add(d);
        }
        Choice("Camera", "camera", new[] { "Broadcast", "Pitch-side", "High corner", "Goal line", "A Player's lens" },
            new[] { "0", "1", "2", "3", "4" }, ViewerContext.CameraView.ToString());
        Switch("Director", "director", ViewerContext.Director);
        Choice("Look", "look", new[] { "Daylight", "Original", "Blue hour", "Night" },
            new[] { "daylight", "original", "blue-hour", "night" }, ViewerContext.Look);
        settings.style.display = DisplayStyle.Flex;
    }

    /// <summary>A phone's scoreboard between the LIVE or REPLAY tag and the mini pitch, with room on both sides (kam: "make some
    /// room between them"): both are drawn in the screen's pixels, larger on a larger phone.</summary>
    void PlaceBoard(float perPoint)
    {
        const float room = 12f;
        Rect safe = Screen.safeArea;
        float left = MatchHud.TagRight(safe, replay ? MatchHud.Replay : "LIVE") / perPoint + room;
        Rect pitch = MatchRadar.Layout(safe, Screen.height, 105f, 68f, out float scale);
        float right = (pitch.x - 11f * scale - safe.xMin) / perPoint - room;
        board.style.left = left;
        board.style.width = Mathf.Clamp(right - left, 120f, 230f);
    }

    void Refresh()
    {
        ShowEvents();
        ShowStatistics();
        ShowMonitoring();
        ShowInspector();
        ShowSubstitutions();
        var s = source();
        var f = s?.Latest;
        loading.style.display = f == null ? DisplayStyle.Flex : DisplayStyle.None;
        buffering.style.display = f != null && s.Buffering ? DisplayStyle.Flex : DisplayStyle.None;
        board.style.display = ViewerContext.BoardShown && f != null ? DisplayStyle.Flex : DisplayStyle.None;
        // (on a phone always in the last owner's card's colors: kam)
        board.EnableInClassList("scoreboard-clear", ViewerContext.BoardClear && !Phone.On);
        // its bottom on the mini pitch's (the HUD draws in screen pixels, the panel in its own units)
        var root = panel?.visualTree;
        if (root != null && Screen.height > 0 && root.layout.height > 0)
            // (on a phone this layer is already above the home bar)
            board.style.bottom = (MatchRadar.BottomGap(Screen.safeArea) - (Phone.On ? Screen.safeArea.yMin : 0f)) * root.layout.height / Screen.height;
        // (a phone's panels under the replay's controls, never over them)
        if (Phone.On)
        {
            float under = replayBar.resolvedStyle.display == DisplayStyle.Flex ? replayBar.layout.yMax + 4 : 38;
            foreach (var p in new[] { eventsPanel, statsPanel, inspector }) p.style.top = under;
        }
        if (Phone.On && root != null && root.layout.width > 0) PlaceBoard(Screen.width / root.layout.width);
        if (f == null || info == null) return;
        score.text = $"{f.HomeGoals} – {f.AwayGoals}";
        // the minute before the kick-off and half-time counted down; else the Match's clock and phase
        string Clock(int ms) => $"{ms / 60000}:{ms / 1000 % 60:00}";
        DateTime? until = replay ? null : f.Phase switch
        {
            Phase.PreMatch => info.StartedAt.AddMinutes(1),
            Phase.HalfTime => info.StartedAt.AddSeconds(60 + 450 + 180),
            _ => (DateTime?)null,
        };
        if (until is DateTime u)
        {
            int left = Math.Max(0, (int)(u - DateTime.UtcNow).TotalMilliseconds);
            clock.text = (f.Phase == Phase.PreMatch ? "Kick-off in " : "Second half in ") + Clock(left);
        }
        else
        {
            string phase = f.Phase switch
            {
                Phase.FirstHalf => "first half",
                Phase.HalfTime => "half time",
                Phase.SecondHalf => "second half",
                Phase.Finished => "full time",
                _ => "before the kick-off",
            };
            clock.text = $"{Clock((int)f.ClockMs)} / 15:00  ·  {phase}";
        }
        how.text = replay ? "REPLAY" : $"real {Clock(Math.Max(0, (int)(DateTime.UtcNow - info.StartedAt).TotalMilliseconds))}";
        string Scorers(Side side) => string.Join(", ",
            // an own goal marked (P11 ADR-0329)
            s.Goals.Where(g => g.Side == side).Select(g => $"{Name(s, g.PlayerId, f)}{(g.OwnGoal ? " (og)" : "")} {g.Tick / 600 + 1}'"));
        homeScorers.text = Scorers(Side.Home);
        awayScorers.text = Scorers(Side.Away);
        scorersRow.style.display = homeScorers.text.Length + awayScorers.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        string Cards(Side side) => new string('▮', f.Players.Count(p => p.Side == side && p.Cautioned));
        homeCards.text = Cards(Side.Home);
        awayCards.text = Cards(Side.Away);
        if (replay)
        {
            play.text = Phone.On ? (s.Paused ? "Play" : "Pause") : s.Paused ? "▶" : "❚❚";
            uint[] values = { 1, 4, 16 };
            for (int i = 0; i < 3; i++) speeds[i].EnableInClassList("on", s.Speed == values[i]);
            if (seekAt >= 0 && Time.realtimeSinceStartupAsDouble >= seekWhen)
            {
                s.Seek(seekAt);
                seekAt = -1;
            }
            else if (seekAt < 0) scrubber.SetValueWithoutNotify(s.AtMs);
        }
    }

    /// <summary>The waiting substitutions, each side's kit color, its Team and who goes off and comes on, shown to every
    /// viewer until made (P11 ADR-0398); none waiting, hidden.</summary>
    void ShowSubstitutions()
    {
        var s = source();
        var cards = P11.Protocol.SubstitutionsBoard.Cards(s?.Latest, s?.Names);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // (two samples, to see the cards without a Match that has them: -p11Subs 1)
        if (cards.Count == 0 && s?.Latest != null && P11App.Arg("-p11Subs") != null)
        {
            cards.Add((Side.Home, "7", "Ada Stone off", "#14 Ben Cole on"));
            cards.Add((Side.Away, "9", "James Van den Berg off", "no substitute left"));
        }
#endif
        subsBoard.style.display = cards.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        if (cards.Count == 0) return;
        // from the top left down, under the bars, and beside a panel open there
        subsBoard.style.top = replayBar.resolvedStyle.display == DisplayStyle.Flex ? replayBar.layout.yMax + (Phone.On ? 4 : 8) : Phone.On ? 40 : 56;
        float left = 12;
        foreach (var open in new[] { eventsPanel, inspector })
            if (open.resolvedStyle.display == DisplayStyle.Flex) left = Mathf.Max(left, open.layout.xMax + 8);
        subsBoard.style.left = left;
        string shown = string.Join("\n", cards);
        if (subsBoard.userData as string == shown) return;
        subsBoard.userData = shown;
        subsBoard.Clear();
        foreach (var (side, number, off, on) in cards)
        {
            // each as the last owner's card (kam): its side's color, the shirt going off, the two Players
            var mark = new VisualElement();
            mark.AddToClassList("subs-side");
            string hex = side == Side.Home ? info?.HomeShirt : info?.AwayShirt;
            mark.style.backgroundColor = ColorUtility.TryParseHtmlString(string.IsNullOrEmpty(hex) ? (side == Side.Home ? "#1E63D6" : "#E0262B") : hex, out var c) ? c : Color.white;
            var words = new VisualElement();
            words.AddToClassList("subs-words");
            words.Add(Kit.Text(off, "subs-off"));
            words.Add(Kit.Text(on, "subs-on"));
            var card = new VisualElement();
            card.AddToClassList("subs-card");
            card.Add(mark);
            card.Add(Kit.Text(number, "subs-number"));
            card.Add(words);
            subsBoard.Add(card);
        }
    }

    static string Name(P11Source s, string id, MatchFrame f) =>
        s.Names.TryGetValue(id, out var n) ? n : "#" + (f.Players.FirstOrDefault(p => p.PlayerId == id)?.ShirtNumber ?? 0);
}

/// <summary>The viewer's settings kept per account (as the web's), loaded when a Match opens.</summary>
/// <summary>The viewer's settings, kept on the device in its secure store (the Keychain on macOS), one set per
/// account so Users sharing a device keep theirs apart (kam: "on the device, in the secure storage. but if 2 or 3
/// users use the same device, they have their own ettings isolated from each other").</summary>
public static class ViewerSettings
{
    /// <summary>The store: the platform's secure one (set by the app; a test uses one in memory).</summary>
    public static ITokenStore Store = new MemoryTokenStore();

    static readonly (string name, bool fallback)[] Options =
    {
        ("stamina", true), ("condition", true), ("calls", false), ("numbers", true), ("names", false), ("board", true),
        ("board-clear", true), ("sound", true), ("director", false),
        // the switches the lab had with no menu (P11 ADR-0342), as they were (kam: "the circles are off by default")
        ("circles", false), ("radar", true), ("decisions", true), ("ball-height", true), ("labels", false),
    };

    /// <summary>The settings with a value among several: the camera (0 to 4) and the look (P11 ADR-0341).</summary>
    static readonly (string name, string fallback)[] Choices = { ("camera", "0"), ("look", "daylight") };

    static string Key(string account) => $"viewer settings {account ?? "nobody"}";

    /// <summary>The account's kept set, each option and choice to its value as kept ("1" or "0" for an option; the
    /// defaults where none is kept).</summary>
    static System.Collections.Generic.Dictionary<string, string> Kept(string account)
    {
        var kept = (Store.Load(Key(account)) ?? "").Split(';')
            .Select(kv => kv.Split('='))
            .Where(kv => kv.Length == 2)
            .GroupBy(kv => kv[0])
            .ToDictionary(g => g.Key, g => g.Last()[1]);
        var all = Options.ToDictionary(o => o.name, o => kept.TryGetValue(o.name, out var v) ? v : o.fallback ? "1" : "0");
        foreach (var c in Choices) all[c.name] = kept.TryGetValue(c.name, out var v) ? v : c.fallback;
        return all;
    }

    static void Apply(string name, string value)
    {
        bool on = value == "1";
        switch (name)
        {
            case "camera": ViewerContext.CameraView = int.TryParse(value, out var view) ? Mathf.Clamp(view, 0, 4) : 0; break;
            case "look": ViewerContext.Look = value is "original" or "blue-hour" or "night" ? value : "daylight"; break;
            case "director": ViewerContext.Director = on; break;
            case "circles": ViewerContext.Circles = on; break;
            case "radar": ViewerContext.Radar = on; break;
            case "decisions": ViewerContext.Decisions = on; break;
            case "ball-height": ViewerContext.BallHeight = on; break;
            case "labels": ViewerContext.Labels = on; break;
            case "stamina": ViewerContext.Stamina = on; break;
            case "condition": ViewerContext.Condition = on; break;
            // the calls are the viewer's text clouds (P11 ADR-0312)
            case "calls": ViewerContext.Clouds = on; break;
            case "numbers": ViewerContext.Numbers = on; break;
            case "names": ViewerContext.Names = on; break;
            case "board": ViewerContext.BoardShown = on; break;
            case "board-clear": ViewerContext.BoardClear = on; break;
            case "sound": ViewerContext.Sound = on; break;
        }
    }

    /// <summary>The store's reads and writes, one after another on a worker thread: the secure store may ask the User
    /// for leave first, and the app must not hang meanwhile.</summary>
    static System.Threading.Tasks.Task pending = System.Threading.Tasks.Task.CompletedTask;

    /// <summary>A setting changed: the viewer shows it at once, and the account's set is kept (off the app's thread).</summary>
    public static void Set(string account, string name, bool on) => Set(account, name, on ? "1" : "0");

    /// <summary>A choice changed (the camera, the look), or an option by its kept value.</summary>
    public static void Set(string account, string name, string value)
    {
        Apply(name, value);
        lock (Options)
            pending = pending.ContinueWith(_ =>
            {
                // only this account's set changes, whoever's was shown before
                var kept = Kept(account);
                kept[name] = value;
                Store.Save(Key(account), string.Join(";", kept.Select(kv => $"{kv.Key}={kv.Value}")));
            }, System.Threading.Tasks.TaskScheduler.Default);
    }

    /// <summary>The account's kept set, else the defaults (kam: Stamina and numbers shown, names and calls not; the scoreboard
    /// shown, see-through: "default the scoreboard is transparent unless user turns it off"); read off the app's
    /// thread, shown on it.</summary>
    public static async System.Threading.Tasks.Task LoadAsync(string account)
    {
        System.Threading.Tasks.Task before;
        lock (Options) before = pending;
        var kept = await System.Threading.Tasks.Task.Run(async () =>
        {
            await before;
            return Kept(account);
        });
        foreach (var kv in kept) Apply(kv.Key, kv.Value);
    }

    /// <summary>The same, waited for (the tests, with a store in memory).</summary>
    public static void Load(string account)
    {
        System.Threading.Tasks.Task before;
        lock (Options) before = pending;
        before.Wait();
        foreach (var kv in Kept(account)) Apply(kv.Key, kv.Value);
    }

    /// <summary>The account's set forgotten (the tests).</summary>
    public static void Forget(string account) => Store.Clear(Key(account));
}
