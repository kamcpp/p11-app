// What the app shows over the Stadium Viewer (ADR-0294, step 1.6.6a), as the web viewer does: P11's scoreboard
// (flags, names, scorers and minutes, cautions, the score, the clock and phase or the pause counted down, the real
// time, LIVE or REPLAY), the replay's controls (play and pause, 1×, 4× and 16×, the scrubber) and the settings
// (Stamina bars, shirt numbers, names, the scoreboard shown and see-through, sound; kept for the account).
using System;
using System.Collections.Generic;
using System.Linq;
using P11.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class ViewerOverlay : VisualElement
{
    readonly Func<P11Source> source;
    readonly VisualElement board, replayBar, settings, eventsPanel, statsPanel, statsRows, inspector, inspectorRows, inspectorRadar, subsBoard;
    readonly Label inspectorTitle;
    string inspectorFor;
    bool radarDrawn;
    /// <summary>Each Player's place at the last frame seen, and its tick, for an inspected Player's speed.</summary>
    readonly System.Collections.Generic.Dictionary<string, (float x, float y, uint tick)> lastPlaces =
        new System.Collections.Generic.Dictionary<string, (float, float, uint)>();
    internal AppAnalytics Analytics { get; set; }
    float inspectedSpeed = -1f;
    /// <summary>The sides' Players' Abilities, and the Ability categories, for the inspector's Ability Diagram (P11
    /// ADR-0343).</summary>
    public readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, int>> Abilities =
        new System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, int>>();
    public System.Collections.Generic.List<(string, System.Collections.Generic.List<(string, string)>)> Categories =
        new System.Collections.Generic.List<(string, System.Collections.Generic.List<(string, string)>)>();
    readonly Label statsHome, statsAway;
    readonly Label statsEmpty = Kit.Text("", "stats-empty");
    bool statsShownAtFullTime;
    double statsBuilt;
    readonly VisualElement monitoringPanel;
    readonly ScrollView monitoringRows;
    double monitoringBuilt;
    readonly List<(Label label, Label figure)> monitoringLines = new();
    readonly VisualElement jevRows = new VisualElement();
    readonly List<(Label label, Label figure)> readings = new();
    VisualElement toolBar;
    readonly ScrollView eventsList;
    long eventsShown = -1;
    readonly VisualElement stateIcon;
    readonly VisualElement elapsed = new VisualElement { pickingMode = PickingMode.Ignore };
    readonly Label score, clock, stage, duration, how, homeName, awayName, homeScorers, awayScorers, homeCards, awayCards;
    readonly VisualElement homeFlag, awayFlag, scorersRow, homeStripe, awayStripe;
    readonly Label loading, buffering;
    readonly VisualElement recovery;
    readonly Label issue, recoveryMatch, recoveryDetail;
    readonly Button reconnect;
    Action retryPreparation;
    internal Action<bool> ChangeDelay;

    internal void PreparationFailed(Action retry)
    {
        retryPreparation = retry;
        issue.text = "Stadium unavailable";
        recoveryMatch.text = "";
        recoveryDetail.text = "Try loading the stadium again or go back.";
        loading.style.display = DisplayStyle.None;
        recovery.style.display = DisplayStyle.Flex;
        recovery.BringToFront();
        reconnect.Focus();
    }
    bool bodiesSeen;
    readonly Button play;
    readonly Button[] speeds = new Button[3];
    readonly Button cycleSpeed;
    readonly Slider scrubber;
    MatchInfo info;
    bool replay;
    public bool HasCommands { get; set; }
    readonly VisualElement playIcon;
    Color homeKit, awayKit;
    float lastWidth, lastHeight;
    int lastPanels = -1;
    long seekAt = -1;
    double seekWhen;

    public ViewerOverlay(Func<P11Source> source, Action back = null)
    {
        this.source = source;
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.left = style.right = style.top = style.bottom = 0;

        AddToClassList("match-overlay");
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
        top.Add(homeStripe);
        top.Add(homeFlag);
        top.Add(homeName);
        top.Add(homeCards);
        top.Add(score);
        top.Add(awayCards);
        top.Add(awayName);
        top.Add(awayFlag);
        top.Add(awayStripe);
        board.Add(top);
        var under = new VisualElement();
        under.AddToClassList("sb-row");
        under.AddToClassList("sb-under");
        clock = Text("sb-clock");
        how = Text("sb-how");
        stateIcon = SportsUI.Group("icon");
        stateIcon.pickingMode = PickingMode.Ignore;
        under.Add(SportsUI.Group("broadcast-state", stateIcon, how));
        under.Add(clock);
        stage = Text("sb-phase");
        under.Add(stage);
        if (Phone.On) board.Add(under);
        else board.Insert(0, under);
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
        play = new Button(() => { if (source() is P11Source s) s.Paused = !s.Paused; });
        playIcon = P11Icons.Of("pause", 17);
        play.Add(playIcon);
        play.AddToClassList("replay-button");
        replayBar.Add(play);
        uint[] values = { 1, 4, 16 };
        for (int i = 0; i < 3; i++)
        {
            uint v = values[i];
            speeds[i] = new Button(() =>
            {
                if (source() is not P11Source s || s.Speed == v) return;
                s.Speed = v;
                Analytics?.Track("Viewer:ReplaySpeed", v);
            }) { text = $"{v}×" };
            speeds[i].AddToClassList("replay-speed");
            replayBar.Add(speeds[i]);
        }
        cycleSpeed = new Button(() =>
        {
            if (source() is not P11Source match) return;
            match.Speed = match.Speed switch { 1 => 4u, 4 => 16u, _ => 1u };
            Analytics?.Track("Viewer:ReplaySpeed", match.Speed);
            cycleSpeed.text = $"{match.Speed}×";
        }) { name = "cycle-speed", text = "1×", tooltip = "Change replay speed" };
        cycleSpeed.AddToClassList("replay-speed");
        cycleSpeed.AddToClassList("on");
        cycleSpeed.style.display = DisplayStyle.None;
        replayBar.Add(cycleSpeed);
        scrubber = new Slider(0, 9000 * 100L) { style = { flexGrow = 1 } };
        scrubber.AddToClassList("replay-scrubber");
        elapsed.AddToClassList("elapsed");
        scrubber.Q(className: "unity-base-slider__tracker")?.Add(elapsed);
        scrubber.RegisterValueChangedCallback(e =>
        {
            // a drag: the replay moved once it settles
            if (source() is P11Source s && Math.Abs(e.newValue - s.AtMs) > 1500)
            {
                seekAt = (long)e.newValue;
                seekWhen = Time.realtimeSinceStartupAsDouble + 0.3;
            }
        });
        replayBar.Insert(1, scrubber);
        duration = Text("transport-time");
        duration.text = "15:00";
        replayBar.Insert(2, duration);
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
        statsHead.Add(ManagerGuide.Stats.Icon());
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
        statsNames.Add(SportsUI.Group("home-stat-flag"));
        statsNames.Add(statsHome);
        statsNames.Add(statsAway);
        statsNames.Add(SportsUI.Group("away-stat-flag"));
        statsPanel.Add(statsNames);
        statsRows = Kit.Scroll();
        statsRows.AddToClassList("stats-rows");
        statsPanel.Add(statsRows);
        Add(statsPanel);

        // Device readings are available in every match. Jev groups appear only for sides with reported data.
        monitoringPanel = new VisualElement();
        monitoringPanel.AddToClassList("stats-panel");
        monitoringPanel.AddToClassList("monitoring-panel");
        monitoringPanel.style.display = DisplayStyle.None;
        var monitoringHead = new VisualElement();
        monitoringHead.AddToClassList("events-head");
        var monitoringTitle = new Label("Monitoring");
        monitoringTitle.AddToClassList("events-title");
        monitoringHead.Add(monitoringTitle);
        monitoringHead.Add(ManagerGuide.Monitor.Icon());
        var closeMonitoring = new Button(() =>
        {
            monitoringPanel.style.display = DisplayStyle.None;
            monitoringTool?.Focus();
        }) { text = "×", tooltip = "Close Monitoring" };
        closeMonitoring.AddToClassList("events-close");
        monitoringHead.Add(closeMonitoring);
        monitoringPanel.Add(monitoringHead);
        monitoringRows = Kit.Scroll();
        monitoringRows.AddToClassList("stats-rows");
        var device = SportsUI.Group("device-readings");
        monitoringRows.Add(SportsUI.Group("device-head", Kit.Text("This device", "monitoring-group"),
            Kit.Text("Local only", "device-local")));
        device.RegisterCallback<GeometryChangedEvent>(e =>
            device.EnableInClassList("stack-readings", e.newRect.width < (Phone.On ? 234 : 336)));
        monitoringRows.Add(device);
        for (int i = 0; i < 3; i++)
        {
            var label = Kit.Text("", "monitoring-label");
            var figure = Kit.Text("", "monitoring-figure");
            device.Add(SportsUI.Group("device-reading", label, figure));
            readings.Add((label, figure));
        }
        monitoringRows.Add(jevRows);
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
        var inspectorScroll = Kit.Scroll();
        inspectorScroll.AddToClassList("panel-scroll");
        inspectorRows = new VisualElement();
        BuildInspector();
        inspectorScroll.Add(inspectorRows);
        inspectorRadar = new VisualElement();
        inspectorScroll.Add(inspectorRadar);
        inspector.Add(inspectorScroll);
        Add(inspector);
        // the substitutions waiting for the next stoppage, stacked at the bottom left until made (P11 todo 1.5.81)
        subsBoard = Kit.Scroll();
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
        eventsHead.Add(ManagerGuide.Events.Icon());
        var closeEvents = new Button(() => eventsPanel.style.display = DisplayStyle.None) { text = "×" };
        closeEvents.AddToClassList("events-close");
        eventsHead.Add(closeEvents);
        eventsPanel.Add(eventsHead);
        eventsList = Kit.Scroll();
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
        issue = Kit.Text("", "recovery-title");
        recoveryMatch = Kit.Text("", "recovery-match");
        recoveryMatch.enableRichText = false;
        recoveryDetail = Kit.Text("", "recovery-detail");
        var actions = SportsUI.Group("recovery-actions");
        if (back != null) actions.Add(Kit.Button("Back", back, outline: true));
        reconnect = Kit.Button("Retry", () =>
        {
            seekAt = -1;
            if (retryPreparation != null) { retryPreparation(); return; }
            source()?.Retry();
            Refresh();
        });
        actions.Add(reconnect);
        recovery = SportsUI.Group("viewer-recovery", SportsUI.Group("recovery-panel", issue, recoveryMatch, recoveryDetail, actions));
        recovery.style.display = DisplayStyle.None;
        Add(recovery);
        RegisterCallback<GeometryChangedEvent>(_ => LayoutMatch());
        schedule.Execute(Refresh).Every(200);
    }

    /// <summary>Do not show the previous match while the account settings are loading.</summary>
    public void BeginMatch()
    {
        info = null;
        retryPreparation = null;
        CloseSettings();
        board.style.display = buffering.style.display = replayBar.style.display = DisplayStyle.None;
        eventsPanel.style.display = statsPanel.style.display = monitoringPanel.style.display = inspector.style.display = DisplayStyle.None;
        recovery.style.display = DisplayStyle.None;
        loading.style.display = DisplayStyle.Flex;
        loading.BringToFront();
        ViewerContext.Inspected = null;
    }

    public void Open(MatchInfo m, bool isReplay)
    {
        if (info == null || info.MatchId != m.MatchId || isReplay != replay)
        {
            recovery.style.display = DisplayStyle.None;
            loading.style.display = DisplayStyle.Flex;
            ViewerContext.BodiesStand = bodiesSeen = false;
            ViewerContext.Inspected = null;
            inspector.style.display = eventsPanel.style.display = settings.style.display = DisplayStyle.None;
            Abilities.Clear();
            Categories.Clear();
            inspectorFor = null;
            lastPlaces.Clear();
            inspectedSpeed = -1;
            radarDrawn = false;
            eventsList.Clear();
            statsRows.Clear();
            subsBoard.userData = null;
            statsShownAtFullTime = false;
            eventsShown = -1;
            statsPanel.style.display = DisplayStyle.None;
            monitoringPanel.style.display = DisplayStyle.None;
            jevRows.Clear();
            monitoringLines.Clear();
            monitoringRows.scrollOffset = Vector2.zero;
            seekAt = -1;
        }
        lastPanels = -1;
        info = m;
        replay = isReplay;
        homeName.text = m.HomeName?.ToUpperInvariant();
        awayName.text = m.AwayName?.ToUpperInvariant();
        // each side's stripe its shirt's color (kam: "The bars showin the score board ust follow these colors")
        (homeKit, awayKit) = MatchStyle.Kits(m);
        MatchStyle.Stripe(homeStripe, homeKit);
        MatchStyle.Stripe(awayStripe, awayKit);
        subsBoard.userData = null;
        var left = statsPanel.Q(className: "home-stat-flag");
        var right = statsPanel.Q(className: "away-stat-flag");
        left.Clear();
        right.Clear();
        left.Add(TeamFlag.Club(m.HomeTeamId, m.HomeName, m.HomeCountry, m.HomeFlag));
        right.Add(TeamFlag.Club(m.AwayTeamId, m.AwayName, m.AwayCountry, m.AwayFlag));
        homeFlag.Clear();
        homeFlag.Add(TeamFlag.Club(m.HomeTeamId, m.HomeName, m.HomeCountry, m.HomeFlag));
        awayFlag.Clear();
        awayFlag.Add(TeamFlag.Club(m.AwayTeamId, m.AwayName, m.AwayCountry, m.AwayFlag));
        replayBar.style.display = isReplay && recovery.style.display != DisplayStyle.Flex ? DisplayStyle.Flex : DisplayStyle.None;
        // A later names/kit response for this match must preserve open panels and pending seeks.
        eventsShown = -1;
        statsBuilt = double.NegativeInfinity;
        monitoringBuilt = double.NegativeInfinity;
    }

    /// <summary>The settings menu, its three switches bound to the viewer and kept for the account.</summary>
    /// <summary>The settings menu closed (kam: "when anywhere outside the settings menu is clicked, it must be closed").</summary>
    public void CloseSettings() => settings.style.display = DisplayStyle.None;

    /// <summary>Whatever is open over the Match closed, the side's Commands too (Android's back); false when nothing was.</summary>
    public bool CloseOpen(VisualElement commands)
    {
        bool any = ViewerContext.Inspected != null;
        ViewerContext.Inspected = null;
        foreach (var e in new[] { settings, eventsPanel, statsPanel, monitoringPanel, commands })
        {
            if (e == null || e.style.display != DisplayStyle.Flex) continue;
            e.style.display = DisplayStyle.None;
            any = true;
        }
        return any;
    }

    /// <summary>A click or tap on `target` (none: the stadium) closes the statistics unless it is on them, or on the
    /// Statistics button, which toggles them itself (P11 todo 2.6a); Monitoring the same (2.6e).</summary>
    public void CloseStatisticsOutside(VisualElement target)
    {
        if (!Within(target, statsPanel) && !Within(target, statsTool)) statsPanel.style.display = DisplayStyle.None;
        if (!Within(target, monitoringPanel) && !Within(target, monitoringTool)) monitoringPanel.style.display = DisplayStyle.None;
    }

    Button eventsTool, statsTool, monitoringTool, settingsTool, commandsTool;
    CommandsPanel commandPanel;

    public void AddCommands(CommandsPanel commands)
    {
        commandPanel = commands;
        Add(commands);
        commands.RegisterCallback<DetachFromPanelEvent>(_ =>
        {
            if (commandPanel == commands) commandPanel = null;
        });
    }
    public void BindTools(VisualElement bar)
    {
        toolBar = bar;
        lastPanels = -1;
        eventsTool = bar.Q<Button>("viewer-events");
        statsTool = bar.Q<Button>("viewer-statistics");
        monitoringTool = bar.Q<Button>("viewer-monitoring");
        settingsTool = bar.Q<Button>("viewer-settings");
        commandsTool = bar.Q<Button>("viewer-commands");
    }

    // The safe area has already been applied by Phone.Pad.
    void LayoutMatch()
    {
        float width = layout.width, height = layout.height;
        if (!(width > 0 && height > 0)) return;
        bool phone = Phone.On;
        bool events = eventsPanel.style.display == DisplayStyle.Flex;
        bool inspect = inspector.style.display == DisplayStyle.Flex;
        // (Monitoring takes the Statistics' place, never both)
        bool monitoring = monitoringPanel.style.display == DisplayStyle.Flex;
        bool stats = monitoring || statsPanel.style.display == DisplayStyle.Flex;
        int tools = HasCommands ? 5 : 4;
        eventsTool?.EnableInClassList("selected-tool", events);
        statsTool?.EnableInClassList("selected-tool", stats && !monitoring);
        monitoringTool?.EnableInClassList("selected-tool", monitoring);
        settingsTool?.EnableInClassList("selected-tool", settings.style.display == DisplayStyle.Flex);
        commandsTool?.EnableInClassList("selected-tool", HasCommands && commandPanel?.resolvedStyle.display == DisplayStyle.Flex);
        int panels = (replay ? 1 : 0) | (HasCommands ? 2 : 0) | (events ? 4 : 0) | (inspect ? 8 : 0) | (stats ? 16 : 0);
        if (lastPanels == panels && lastWidth == width && lastHeight == height) return;
        lastPanels = panels; lastWidth = width; lastHeight = height;
        // Leave a 48-point Back target and a gap beside the score. The toolbar and
        // overlay use the same safe width after a rotation or a change of match.
        bool captions = phone && width >= 60 + 264 + tools * 68;
        bool smallTools = captions && width < 60 + 296 + tools * 76;
        toolBar?.EnableInClassList("small-tools", smallTools);
        toolBar?.EnableInClassList("named-tools", captions);
        float scoreSpace = width - 60 - tools * (smallTools ? 68 : captions ? 76 : 48);
        bool separateScore = phone && scoreSpace < 238;
        float top = separateScore ? 104 : phone ? 56 : replay ? 130 : 74;
        float bottom = phone ? 62 : 112;
        float max = Mathf.Max(0, height - top - bottom);
        float gap = phone ? 4 : 12;
        float side = Mathf.Max(0, (width - 3 * gap) * .5f);
        // The centered desktop radar reserves half its 198-unit pitch plus 11 units of padding
        // on this side. Leave the same 12-unit gutter on either side of the scoreboard.
        float beforeRadar = width * (.5f - 110f / 1600f) - 24;
        float boardWidth = phone ? Mathf.Clamp(scoreSpace, 150, 354)
            : Mathf.Clamp(beforeRadar, 260, 480);
        if (separateScore) boardWidth = Mathf.Min(width - 8, 324);
        board.style.width = boardWidth;
        board.style.left = separateScore ? (width - boardWidth) / 2 : StyleKeyword.Null;
        board.style.top = separateScore ? 54 : StyleKeyword.Null;
        board.EnableInClassList("compact-score", !phone && boardWidth < 440);
        board.EnableInClassList("tight-score", boardWidth < 326);
        bool showFlags = boardWidth >= 310;
        homeFlag.style.display = awayFlag.style.display = showFlags ? DisplayStyle.Flex : DisplayStyle.None;
        foreach (var surface in new[] { eventsPanel, inspector, statsPanel, monitoringPanel, settings })
        {
            surface.style.top = top;
            surface.style.maxHeight = max;
        }
        float eventsWidth = Mathf.Min(phone ? 216 : 370, side);
        float statsWidth = Mathf.Min(phone ? 264 : 390, side);
        float inspectorWidth = Mathf.Min(phone ? 320 : 454, events || stats ? side : width - gap * 2);
        // Keep all three panels usable. Stack only if there is no room for a third column.
        bool stack = inspect && events && stats && width < 4 * gap + 3 * 222;
        if (inspect && events && stats && !stack)
        {
            float column = (width - 4 * gap) / 3;
            inspectorWidth = Mathf.Min(inspectorWidth, column);
            eventsWidth = Mathf.Min(eventsWidth, column);
            statsWidth = Mathf.Min(statsWidth, column);
        }
        if (stack)
        {
            inspector.style.maxHeight = (max - gap) / 2;
            eventsPanel.style.top = top + (max + gap) / 2;
            eventsPanel.style.maxHeight = (max - gap) / 2;
        }
        inspector.style.left = stats ? gap : width - gap - inspectorWidth;
        eventsPanel.style.left = inspect && stats && !stack ? 2 * gap + inspectorWidth : gap;
        eventsPanel.style.width = eventsWidth;
        statsPanel.style.width = monitoringPanel.style.width = statsWidth;
        inspector.style.width = inspectorWidth;
        settings.style.width = Mathf.Min(phone ? 326 : 440, width - gap * 2);
        bool compactTransport = false;
        if (phone)
        {
            // Leave room for MatchRadar (248 / 1600 including gaps) and the quarter-width owner.
            float end = Mathf.Floor(width * .59f) - 4;
            float transport = Mathf.Min(338, end - 4);
            compactTransport = transport < 256;
            replayBar.style.width = transport;
            replayBar.style.left = end - transport;
            duration.style.display = transport >= 324 ? DisplayStyle.Flex : DisplayStyle.None;
        }
        else
        {
            replayBar.style.width = Mathf.Max(0, width - 24);
        }
        cycleSpeed.style.display = compactTransport ? DisplayStyle.Flex : DisplayStyle.None;
        foreach (var choice in speeds) choice.style.display = compactTransport ? DisplayStyle.None : DisplayStyle.Flex;
    }

    static void Cautions(Label slot, int n)
    {
        // Avoid reserving space for empty yellow-card counters on phones.
        if (Phone.On) slot.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        slot.text = n > 1 ? n.ToString() : "";
        slot.EnableInClassList("cautioned", n > 0);
    }

    void Transport(bool paused)
    {
        string label = paused ? "Play" : "Pause";
        if (play.tooltip == label) return;
        play.tooltip = label;
        playIcon.style.backgroundImage = Resources.Load<Texture2D>(paused ? "P11/Icons/play" : "P11/Icons/pause");
    }

    int revision;

    internal void Refresh()
    {
        if (info == null || style.display == DisplayStyle.None) return;
        var s = source();
        if (s != null && revision != s.Revision)
        {
            revision = s.Revision;
            eventsShown = -1;
            statsBuilt = monitoringBuilt = double.NegativeInfinity;
            statsShownAtFullTime = false;
            lastPlaces.Clear();
            inspectedSpeed = -1;
        }
        if (s != null && (s.Error != null || s.Stalled))
        {
            bool failed = s.Error != null;
            issue.text = failed ? s.Replaying ? "Replay interrupted" : "Match connection lost" : "Still connecting";
            string resume = $"{s.ResumeMs / 60000}:{s.ResumeMs / 1000 % 60:00}";
            string recoveryAction = !failed ? "This is taking longer than usual. Wait or retry." :
                s.Replaying ? $"Resume at {resume} · {s.Speed}× speed." : "Retry to rejoin the live match.";
            recoveryMatch.text = $"{info.HomeName} – {info.AwayName}";
            recoveryDetail.text = recoveryAction;
            loading.style.display = buffering.style.display = board.style.display = DisplayStyle.None;
            // Until the next frame arrives, the recovery card owns the resume time and speed.
            replayBar.style.display = DisplayStyle.None;
            if (recovery.style.display != DisplayStyle.Flex)
            {
                recovery.style.display = DisplayStyle.Flex;
                recovery.BringToFront();
                if (failed && AppDialog.Host?.childCount == 0) reconnect.Focus();
            }
            return;
        }
        recovery.style.display = DisplayStyle.None;
        ShowEvents();
        ShowStatistics();
        ShowMonitoring();
        ShowInspector();
        LayoutMatch();
        ShowSubstitutions();
        var f = s?.Displayed;
        // (its Players' bodies built first, never in view half made; once seen, never covered again)
        bodiesSeen |= f != null && ViewerContext.BodiesStand;
        loading.style.display = f == null || !bodiesSeen ? DisplayStyle.Flex : DisplayStyle.None;
        buffering.style.display = f != null && s.Buffering ? DisplayStyle.Flex : DisplayStyle.None;
        board.style.display = ViewerContext.BoardShown && f != null ? DisplayStyle.Flex : DisplayStyle.None;
        // (on a phone always in the last owner's card's colors: kam)
        board.EnableInClassList("scoreboard-clear", ViewerContext.BoardClear && !Phone.On);
        if (!Phone.On && panel?.visualTree is VisualElement root && Screen.height > 0)
            board.style.bottom = MatchRadar.BottomGap(Screen.safeArea) * root.layout.height / Screen.height;
        if (f == null || info == null) return;
        bool wide = f.HomeGoals >= 10 || f.AwayGoals >= 10;
        score.EnableInClassList("two-digits", wide);
        score.text = wide ? $"{f.HomeGoals}–{f.AwayGoals}" : $"{f.HomeGoals} – {f.AwayGoals}";
        // the minute before the kick-off and half-time counted down; else the Match's clock and phase
        string Clock(int ms) => $"{ms / 60000}:{ms / 1000 % 60:00}";
        DateTime? until = replay ? null : f.Phase switch
        {
            Phase.PreMatch => info.StartedAt.AddMinutes(1),
            Phase.HalfTime => info.StartedAt.AddSeconds(60 + 450 + 180),
            _ => (DateTime?)null,
        };
        stage.EnableInClassList("countdown", until != null);
        if (until is DateTime u)
        {
            var viewingTime = s.Delayed ? DateTime.UtcNow.AddSeconds(-30) : DateTime.UtcNow;
            int left = Math.Max(0, (int)(u - viewingTime).TotalMilliseconds);
            stage.text = (f.Phase == Phase.PreMatch ? "Kick-off in " : "Second half in ") + Clock(left);
            clock.text = "";
        }
        else
        {
            string phase = f.Phase switch
            {
                Phase.FirstHalf => "first half",
                Phase.HalfTime => "half time",
                Phase.SecondHalf => "second half",
                // (a side below seven Players: P11 ADR-0482)
                Phase.Finished => source()?.Events().Any(e => e.Kind == EventKind.Abandoned) == true ? "match stopped" : "full time",
                _ => "before the kick-off",
            };
            stage.text = char.ToUpperInvariant(phase[0]) + phase.Substring(1);
            clock.text = Clock((int)f.ClockMs) + (Phone.On ? "" : " / 15:00");
        }
        stateIcon.EnableInClassList("on-air", !replay);
        stateIcon.EnableInClassList("paused", replay && s.Paused);
        stateIcon.EnableInClassList("playing", replay && !s.Paused);
        how.EnableInClassList("is-replay", replay);
        how.EnableInClassList("is-paused", replay && s.Paused);
        how.text = replay ? (s.Paused ? "PAUSED" : "REPLAY") : s.Delayed ? "30 S BEHIND" : Phone.On ? "LIVE" :
            $"LIVE  ·  real {Clock(Math.Max(0, (int)(DateTime.UtcNow - info.StartedAt).TotalMilliseconds))}";
        if (!Phone.On)
        {
            string Scorers(Side side, Label target)
            {
                var goals = s.Goals.Where(g => g.Side == side)
                    .Select(g => $"{MatchStyle.Scorer(Name(s, g.PlayerId, f))}{(g.OwnGoal ? " (og)" : "")} {g.Tick / 600 + 1}′").ToList();
                var text = string.Join(", ", goals);
                if (goals.Count > 1 && target.contentRect.width > 0 &&
                    target.MeasureTextSize(text, 0, MeasureMode.Undefined, 0, MeasureMode.Undefined).x > target.contentRect.width)
                    return "… " + goals.Last();
                return text;
            }
            homeScorers.text = Scorers(Side.Home, homeScorers);
            awayScorers.text = Scorers(Side.Away, awayScorers);
        }
        scorersRow.style.display = !Phone.On && homeScorers.text.Length + awayScorers.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        Cautions(homeCards, f.Players.Count(p => p.Side == Side.Home && p.Cautioned));
        Cautions(awayCards, f.Players.Count(p => p.Side == Side.Away && p.Cautioned));
        if (replay)
        {
            replayBar.style.display = DisplayStyle.Flex;
            Transport(s.Paused);
            if (cycleSpeed.style.display == DisplayStyle.Flex) cycleSpeed.text = $"{s.Speed}×";
            uint[] values = { 1, 4, 16 };
            for (int i = 0; i < 3; i++) speeds[i].EnableInClassList("on", s.Speed == values[i]);
            if (seekAt >= 0 && Time.realtimeSinceStartupAsDouble >= seekWhen)
            {
                Analytics?.Track("Viewer:Seek");
                s.Seek(seekAt);
                seekAt = -1;
            }
            else if (seekAt < 0) scrubber.SetValueWithoutNotify(s.AtMs);
            elapsed.style.width = Length.Percent(100 * scrubber.value / scrubber.highValue);
        }
    }

    /// <summary>The waiting substitutions, each side's kit color, its Team and who goes off and comes on, shown to every
    /// viewer until made (P11 ADR-0398); none waiting, hidden.</summary>
    void ShowSubstitutions()
    {
        var s = source();
        var cards = P11.Protocol.SubstitutionsBoard.Cards(s?.Displayed, s?.Names);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // (two samples, to see the cards without a Match that has them: -p11Subs 1)
        if (cards.Count == 0 && s?.Displayed != null && P11App.Arg("-p11Subs") != null)
        {
            cards.Add((Side.Home, "7", "Ada Stone off", "#14 Ben Cole on"));
            cards.Add((Side.Away, "9", "James Van den Berg off", "no substitute left"));
        }
#endif
        subsBoard.style.display = cards.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        if (cards.Count == 0) return;
        // A pending change must not block a close button or the replay controls.
        float gap = Phone.On ? 4 : 12;
        float top = Phone.On ? 56 : replay ? 130 : 74;
        float left = gap, right = layout.width - gap;
        foreach (var open in new[] { inspector, eventsPanel, statsPanel, settings, commandPanel })
        {
            if (open == null || open.resolvedStyle.display != DisplayStyle.Flex || !(open.layout.width > 0)) continue;
            if (open.layout.center.x <= layout.width / 2) left = Mathf.Max(left, open.layout.xMax + gap);
            else right = Mathf.Min(right, open.layout.xMin - gap);
        }
        subsBoard.style.top = top;
        subsBoard.style.maxHeight = Mathf.Max(0, layout.height - top - (Phone.On ? 62 : 112));
        subsBoard.style.left = left;
        subsBoard.style.maxWidth = Mathf.Max(0, right - left);
        subsBoard.style.visibility = right - left >= (Phone.On ? 130 : 190) ? Visibility.Visible : Visibility.Hidden;
        string shown = string.Join("\n", cards);
        if (subsBoard.userData as string == shown) return;
        subsBoard.userData = shown;
        subsBoard.Clear();
        foreach (var (side, number, off, on) in cards)
        {
            // each as the last owner's card (kam): its side's color, the shirt going off, the two Players
            var mark = new VisualElement();
            mark.AddToClassList("subs-side");
            MatchStyle.Stripe(mark, side == Side.Home ? homeKit : awayKit);
            var words = new VisualElement();
            words.AddToClassList("subs-words");
            words.Add(Kit.Text(off, "subs-off"));
            words.Add(Kit.Text(on, "subs-on"));
            var card = new VisualElement();
            card.AddToClassList("subs-card");
            card.Add(mark);
            var shirt = Kit.Text(number, "subs-number");
            shirt.style.color = MatchStyle.Readable(side == Side.Home ? homeKit : awayKit);
            card.Add(shirt);
            card.Add(words);
            subsBoard.Add(card);
        }
    }

    static string Name(P11Source s, string id, MatchFrame f) =>
        !string.IsNullOrEmpty(id) && s.Names.TryGetValue(id, out var n) ? n : "#" + (f.Players.FirstOrDefault(p => p.PlayerId == id)?.ShirtNumber ?? 0);
}
