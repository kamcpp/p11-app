using System;
using System.Collections.Generic;
using System.Linq;
using P11.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class ViewerOverlay
{
    /// <summary>Monitoring opened, or closed again (P11 todo 2.6).</summary>
    public void ToggleMonitoring()
    {
        bool open = monitoringPanel.style.display != DisplayStyle.Flex;
        monitoringPanel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        monitoringBuilt = double.NegativeInfinity;
        if (open)
        {
            statsPanel.style.display = DisplayStyle.None;
            ShowMonitoring();
        }
    }

    // Poll only while open. Keep the existing controls and scroll position across readings.
    void ShowMonitoring()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (monitoringPanel.style.display != DisplayStyle.Flex || now - monitoringBuilt < 1) return;
        monitoringBuilt = now;
        var s = source();
        ShowMonitoring((info?.HomeName ?? "Home", s?.DisplayedHome), (info?.AwayName ?? "Away", s?.DisplayedAway));
    }

    /// <summary>The device's own readings (P11 ADR-0486), then the rows of the sides that have any, each under its Team's name.</summary>
    public void ShowMonitoring(params (string team, SideMonitoring calls)[] sides)
    {
        int index = 0;
        void Line(string text, string cls, string value = null)
        {
            // The shape changes when a side arrives or a replay supplies whole-match totals.
            if (index < monitoringLines.Count && !monitoringLines[index].label.ClassListContains(cls))
                Trim();
            if (index == monitoringLines.Count)
            {
                var label = Kit.Text(text, cls);
                label.enableRichText = false;
                Label figure = null;
                if (value == null) jevRows.Add(label);
                else
                {
                    figure = Kit.Text(value, "monitoring-figure");
                    jevRows.Add(SportsUI.Group("monitoring-row", label, figure));
                }
                monitoringLines.Add((label, figure));
            }
            var line = monitoringLines[index++];
            if (line.label.text != text) line.label.text = text;
            if (line.figure != null && line.figure.text != value) line.figure.text = value;
        }
        void Trim()
        {
            while (monitoringLines.Count > index)
            {
                jevRows.RemoveAt(monitoringLines.Count - 1);
                monitoringLines.RemoveAt(monitoringLines.Count - 1);
            }
        }
        void Group(string group, List<(string label, string figure)> rows)
        {
            Line(group, "monitoring-group");
            foreach (var (label, figure) in rows) Line(label, "monitoring-label", figure);
        }
        var device = MatchMeter.Rows();
        for (int i = 0; i < readings.Count; i++)
        {
            var (label, figure) = readings[i];
            var (name, value) = device[i];
            string caption = Phone.On && i == 0 ? "FPS" : name;
            if (label.text != caption)
            {
                label.text = caption;
                label.tooltip = name;
            }
            if (figure.text != value) figure.text = value;
        }
        foreach (var (team, calls) in sides)
        {
            if (calls == null) continue;
            Line(team, "stats-name");
            foreach (var (group, rows) in MonitoringRows.Of(calls)) Group(group, rows);
        }
        Trim();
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
    readonly Label[] facts = new Label[10];
    readonly VisualElement[] meters = new VisualElement[2];

    void BuildInspector()
    {
        Label Value(int i) => facts[i] = Kit.Text("", "inspect-value");
        void Row(int index, string text, int meter = -1)
        {
            var row = SportsUI.Group("inspect-row", Kit.Text(text, "inspect-key"));
            if (meter >= 0)
            {
                meters[meter] = SportsUI.Group(meter == 0 ? "endurance" : "condition-level");
                row.Add(SportsUI.Group("inspect-track", meters[meter]));
            }
            row.Add(Value(index));
            inspectorRows.Add(row);
        }
        inspectorRows.Add(Kit.Heading("Movement", ManagerGuide.Movement.Icon()));
        Row(0, "Doing");
        var speeds = SportsUI.Group("inspect-speeds");
        foreach (var (index, label) in new[] { (1, "Speed"), (2, "Sprint"), (3, "Carry") })
            speeds.Add(SportsUI.Group("inspect-cell", Kit.Text(label, "inspect-key"), Value(index)));
        inspectorRows.Add(speeds);
        inspectorRows.Add(Kit.Heading("Physical condition", ManagerGuide.Energy.Icon()));
        Row(4, "Stamina", 0);
        Row(5, "Condition", 1);
        Row(6, "Reaction");
        inspectorRows.Add(Kit.Heading("Perception", ManagerGuide.Perception.Icon()));
        Row(7, "Last call");
        Row(8, "Sees");
        Row(9, "Touches it saw");
        inspectorRows.Add(Kit.Heading("Abilities"));
    }

    void ShowInspector()
    {
        var s = source();
        var f = s?.Displayed;
        if (f == null) { inspector.style.display = DisplayStyle.None; return; }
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
        if (inspectorFor != p.PlayerId) inspectedSpeed = -1;
        var name = Name(s, p.PlayerId, f)?.Trim();
        if (name?.TrimStart('#') == p.ShirtNumber.ToString()) name = "";
        inspectorTitle.text = $"#{p.ShirtNumber} {name}".TrimEnd();
        inspectorTitle.style.color = MatchStyle.Readable(p.Side == Side.Home ? homeKit : awayKit);
        string Speed(float v) => v > 0 ? $"{v:0.0} m/s" : "–";
        void Reading(int i, float value, bool unavailable)
        {
            facts[4 + i].text = unavailable ? "Unavailable" : $"{Math.Round(value * 100)}%";
            meters[i].parent.style.display = unavailable ? DisplayStyle.None : DisplayStyle.Flex;
            meters[i].style.width = Length.Percent(100 * Mathf.Clamp01(value));
        }
        var seen = Inspector.SeenBy(f, p);
        int mates = seen.Count(q => q.Side == p.Side);
        string Clock(uint t) => $"{t / 600}:{t / 10 % 60:00}";
        facts[0].text = Inspector.Doing(p.Doing);
        facts[1].text = inspectedSpeed >= 0 ? $"{inspectedSpeed:0.0} m/s" : "–";
        facts[2].text = Speed(p.TopSpeed);
        facts[3].text = Speed(p.CarrySpeed);
        Reading(0, p.Stamina, p.StaminaUnavailable);
        Reading(1, p.Condition, p.ConditionUnavailable);
        facts[6].text = p.ReactionMs > 0 ? $"{p.ReactionMs} ms" : "–";
        facts[7].text = string.IsNullOrEmpty(p.Call) ? "–" : p.Call;
        facts[8].text = $"{seen.Count} Players ({mates} teammates, {seen.Count - mates} opponents)";
        facts[9].text = p.TouchesSeen.Count == 0 ? "–" : string.Join(", ", p.TouchesSeen.Select(t => $"{Name(s, t.PlayerId, f)} {Clock(t.Tick)}"));
        // (its Ability Diagram drawn once its Abilities are read, a Bot's Players' too: P11 todo 1.5.58)
        bool known = Abilities.TryGetValue(p.PlayerId, out var held) && Categories.Count > 0;
        if (inspectorFor == p.PlayerId && (radarDrawn || !known)) return;
        if (inspectorFor != p.PlayerId) inspector.Q<ScrollView>().scrollOffset = Vector2.zero;
        inspectorFor = p.PlayerId;
        radarDrawn = known;
        inspectorRadar.Clear();
        if (known)
        {
            var axes = new System.Collections.Generic.List<(string, int, Color)>();
            for (int i = 0; i < Categories.Count; i++)
                foreach (var (id, abilityName) in Categories[i].Item2)
                    axes.Add((abilityName, held.TryGetValue(id, out var v) ? v : 0, PlayerPage.CategoryColors[i % PlayerPage.CategoryColors.Length]));
            // big enough that its labels do not overlap one another or the wheel (P11 todo 1.5.70)
            inspectorRadar.Add(new AbilityRadar(axes, 372, Categories.Select(c => c.Item1).ToList()));
            foreach (var (label, value, color) in axes)
            {
                var number = Kit.Text(value.ToString(), "numeric");
                number.style.color = color;
                inspectorRadar.Add(SportsUI.Group("profile-detail", Kit.Text(label, "squad-detail"), number));
            }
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
        statsBuilt = double.NegativeInfinity;
        if (open)
        {
            monitoringPanel.style.display = DisplayStyle.None;
            ShowStatistics();
        }
    }

    /// <summary>The statistics' rows, redrawn every second while shown; at full time shown by themselves, once.</summary>
    void ShowStatistics() => RenderStatistics(source()?.Displayed);

    void RenderStatistics(MatchFrame f)
    {
        bool available = f?.HomeStats != null && f.AwayStats != null;
        if (available && f.Phase == Phase.Finished && !statsShownAtFullTime)
        {
            statsShownAtFullTime = true;
            monitoringPanel.style.display = DisplayStyle.None;
            statsPanel.style.display = DisplayStyle.Flex;
            statsBuilt = double.NegativeInfinity;
        }
        if (statsPanel.style.display != DisplayStyle.Flex) return;
        double now = Time.realtimeSinceStartupAsDouble;
        // Never keep another frame's numbers during a seek. Bypass throttling on a data transition.
        bool showingNumbers = statsRows.childCount > 0 && statsEmpty.parent == null;
        if (available == showingNumbers && statsRows.childCount > 0 && now - statsBuilt < 1) return;
        statsBuilt = now;
        statsHome.text = info?.HomeName ?? "Home";
        statsAway.text = info?.AwayName ?? "Away";
        var home = MatchStyle.Readable(homeKit);
        var away = MatchStyle.Readable(awayKit);
        statsHome.style.color = home;
        statsAway.style.color = away;
        if (!available)
        {
            if (statsEmpty.parent == null)
            {
                statsRows.Clear();
                statsRows.Add(statsEmpty);
            }
            statsEmpty.text = f == null ? "Waiting for match data…" :
                replay ? "Statistics unavailable for this replay." : "Statistics unavailable.";
            return;
        }
        statsEmpty.RemoveFromHierarchy();
        int index = 0;
        foreach (var (label, h, a, share) in StatRows.Of(f.HomeStats, f.AwayStats))
        {
            if (index < statsRows.childCount)
            {
                var held = statsRows[index++];
                ((Label)held[0][0]).text = h;
                ((Label)held[0][1]).text = label;
                ((Label)held[0][2]).text = a;
                held[1][0].style.flexGrow = share;
                held[1][1].style.flexGrow = 1 - share;
                held[1][0].style.backgroundColor = home;
                held[1][1].style.backgroundColor = away;
                continue;
            }
            index++;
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
        while (statsRows.childCount > index) statsRows.RemoveAt(index);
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
        var f = s?.Displayed;
        if (eventsPanel.style.display != DisplayStyle.Flex) return;
        if (f == null)
        {
            eventsList.Clear();
            eventsShown = -1;
            return;
        }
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
            bool jump = replay && EventWords.KeyMoment(e);
            VisualElement row = jump ? new Button(() =>
            {
                seekAt = EventWords.MomentStart(e) * 100L;
                seekWhen = Time.realtimeSinceStartupAsDouble;
            }) : new VisualElement();
            row.AddToClassList("event-entry");
            string type = e.Kind switch
            {
                EventKind.Goal => e.OwnGoal ? "Own goal" : "Goal",
                EventKind.Card => e.Card == CardColor.Red ? "Red card" : "Yellow card",
                EventKind.Save => e.Caught ? "Save · caught" : "Save · parried",
                EventKind.Substitution => "Substitution",
                _ => ""
            };
            var header = SportsUI.Group("event-line", Kit.Text($"{e.Tick / 600:00}:{e.Tick / 10 % 60:00}", "event-time"),
                Kit.Text(type, "event-type"));
            if (jump) header.Add(P11Icons.Of("play", 12));
            row.Add(header);
            string who = type.Length == 0 ? words : Name(s, e.Kind == EventKind.Substitution ? e.PlayerOn : e.PlayerId, f);
            row.Add(Kit.Text(who, "event-primary"));
            if (e.Kind == EventKind.Goal && !string.IsNullOrEmpty(e.Assist))
                row.Add(Kit.Text("Assist  " + Name(s, e.Assist, f), "event-detail"));
            if (e.Kind == EventKind.Substitution)
                row.Add(Kit.Text("Off  " + Name(s, e.PlayerOff, f), "event-detail"));
            if (e.Kind == EventKind.Save)
                row.Add(Kit.Text("Shot  " + Name(s, e.Target, f), "event-detail"));
            if (!string.IsNullOrEmpty(side))
            {
                var team = Kit.Text(side, "event-detail");
                team.style.color = MatchStyle.Readable(e.Side == Side.Home ? homeKit : awayKit);
                row.Add(team);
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
        var close = new Button(CloseSettings) { text = "×", tooltip = "Close settings" };
        close.AddToClassList("events-close");
        settings.Add(SportsUI.Group("events-head", Kit.Text("Settings", "events-title"), close));
        // (scrolled where the screen is lower than the menu, a phone's: kam)
        var list = Kit.Scroll();
        list.AddToClassList("panel-scroll");
        settings.Add(list);
        settings.BringToFront();
        void Switch(string label, string key, bool now, ManagerGuide guide = null)
        {
            // The whole row remains a native keyboard and touch toggle.
            var t = new Toggle { text = label, value = now };
            t.AddToClassList("settings-toggle");
            var track = SportsUI.Group("switch-track", SportsUI.Group("switch-thumb"));
            track.pickingMode = track[0].pickingMode = PickingMode.Ignore;
            track.EnableInClassList("enabled-switch", now);
            t.Add(track);
            t.RegisterValueChangedCallback(e =>
            {
                track.EnableInClassList("enabled-switch", e.newValue);
                Analytics?.Track("Viewer:" + key + (e.newValue ? ":On" : ":Off"));
                if (key == "delay") ChangeDelay?.Invoke(e.newValue);
                else ViewerSettings.Set(account, key, e.newValue);
            });
            list.Add(guide == null ? t : SportsUI.Group("guide-line", t, guide.Icon()));
        }
        if (!replay && ChangeDelay != null && source() is P11Source live)
        {
            Switch("30 seconds behind", "delay", live.Delayed);
            list.Add(SportsUI.Group("guide-line", Kit.Text("Delay disables live commands.", "guide-warning"), ManagerGuide.Delay.Icon()));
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
        Switch("Mini pitch", "radar", ViewerContext.Radar, ManagerGuide.Radar);
        Switch("Referee's decisions", "decisions", ViewerContext.Decisions);
        Switch("Ball height", "ball-height", ViewerContext.BallHeight);
        Switch("A7 / B3 labels", "labels", ViewerContext.Labels);
        // the camera, the Director and the look (P11 ADR-0341; also on the keys 1 to 5, C, D, N, V, G)
        void Choice(string label, string key, string[] names, string[] values, string now)
        {
            int at = System.Array.IndexOf(values, now);
            var d = new DropdownField(label, new System.Collections.Generic.List<string>(names), at < 0 ? 0 : at);
            d.AddToClassList("settings-choice");
            d.RegisterValueChangedCallback(e =>
            {
                ViewerSettings.Set(account, key, values[d.index]);
                Analytics?.Track("Viewer:" + key + ":" + values[d.index]);
            });
            list.Add(d);
        }
        Choice("Camera", "camera", new[] { "Broadcast", "Pitch-side", "High corner", "Goal line", "A Player's lens" },
            new[] { "0", "1", "2", "3", "4" }, ViewerContext.CameraView.ToString());
        Switch("Director", "director", ViewerContext.Director);
        Choice("Look", "look", new[] { "Daylight", "Original", "Blue hour", "Night" },
            new[] { "daylight", "original", "blue-hour", "night" }, ViewerContext.Look);
        list.Add(Kit.Link("Manager’s handbook", () => HandbookDialog.Open(stadium: true)));
        if (!replay) list.Add(Kit.Text("Live play continues while you read.", "player-text-note"));
        settings.style.display = DisplayStyle.Flex;
    }
}
