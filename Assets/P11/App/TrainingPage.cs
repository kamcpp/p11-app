using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using P11.Protocol.Rest;
using UnityEngine.UIElements;

// There is no list endpoint. Keep active drill IDs for this team for the duration of the sign-in.
sealed class TrainingLog
{
    internal sealed class Entry
    {
        public string Name, Objective;
        public DrillPanel.Participant[] Participants;
        public DrillOut Drill;
        public bool Stale, Reading;
    }

    readonly P11Rest api;
    public readonly List<Entry> Entries = new();
    public bool Starting { get; private set; }
    public event Action Changed;
    bool closed;

    readonly Action finished;
    public TrainingLog(P11Rest api, Action finished = null) => (this.api, this.finished) = (api, finished);

    public void Close()
    {
        closed = true;
        Changed = null;
    }

    public async Task Start(DrillIn request, string title, string objective, DrillPanel.Participant[] participants)
    {
        if (Starting || closed) return;
        Starting = true;
        Changed?.Invoke();
        try
        {
            var drill = await api.StartDrill(request);
            if (closed) return;
            if (string.IsNullOrEmpty(drill?.Id)) throw new InvalidOperationException("Couldn’t confirm the drill.");
            AppAnalytics.For(api)?.Track("Training:Started");
            Result(null, drill);
            Entries.Insert(0, new Entry { Name = title, Participants = participants, Objective = objective, Drill = drill });
            Notices.Add($"{title} started");
        }
        catch (Exception e) { if (!closed) Notices.Add(e.Message, error: true); }
        finally { Starting = false; Changed?.Invoke(); }
    }

    void Result(DrillOut previous, DrillOut drill)
    {
        if (drill.State is not ("finished" or "settled")) return;
        if (previous?.State is not ("finished" or "settled"))
        {
            finished?.Invoke();
            AppAnalytics.For(api)?.Track("Training:Completed");
        }
        if (previous?.Met == null && drill.Met.HasValue)
            AppAnalytics.For(api)?.Track(drill.Met.Value ? "Training:ObjectiveMet" : "Training:ObjectiveMissed");
    }

    internal static string Outcome(DrillOut drill) => drill.Met switch
    {
        true => "Objective met",
        false => "Objective missed",
        _ => "Result unavailable"
    };

    public async void Check(Entry entry)
    {
        if (closed || entry.Reading || entry.Drill.State == "settled") return;
        entry.Reading = true;
        try
        {
            var drill = await api.GetDrill(entry.Drill.Id);
            if (closed) return;
            if (drill?.Id != entry.Drill.Id) entry.Stale = true;
            else
            {
                Result(entry.Drill, drill);
                entry.Drill = drill;
                entry.Stale = false;
                if (drill.State == "settled")
                    Notices.Add($"{entry.Name} · {Outcome(drill)}");
            }
        }
        catch (Exception) { entry.Stale = true; }
        finally { entry.Reading = false; Changed?.Invoke(); }
    }
}

/// <summary>Show results independently of roster and drill configuration. Preserve the planner across updates.</summary>
sealed class TrainingPage : VisualElement
{
    readonly TrainingLog log;
    readonly Func<DrillPanel.SubmitDrill, VisualElement> planner;
    readonly ScrollView progress = Kit.Page();
    readonly Dictionary<TrainingLog.Entry, Action> refresh = new();
    readonly VisualElement results = SportsUI.Group("training-results");
    readonly Button plan, back;
    readonly Func<VisualElement> savedSummary;
    readonly Action<DrillPanel.Participant> inspect;
    readonly VisualElement lineup = SportsUI.Group("saved-starters");
    readonly Foldout previous = new Foldout { text = "Earlier results this session", value = false };
    VisualElement form;
    bool planning;

    public TrainingPage(TrainingLog log, Func<DrillPanel.SubmitDrill, VisualElement> planner,
        Func<VisualElement> savedSummary, Action tactics, Action<DrillPanel.Participant> inspect)
    {
        this.log = log;
        this.planner = planner;
        this.savedSummary = savedSummary;
        this.inspect = inspect;
        lineup.Add(SportsUI.Group("drill-head", Kit.Text("Saved lineup", "player-name"), Kit.Link("Review tactics", tactics)));
        style.flexGrow = 1;
        plan = Kit.Button("Plan another drill", () => { planning = true; Render(); });
        back = Kit.Link("‹  Drill progress", () => { planning = false; Render(); });
        progress.Add(results);
        progress.Add(plan);
        progress.Add(previous);
        RegisterCallback<AttachToPanelEvent>(_ =>
        {
            log.Changed += Render;
            Render();
            Poll();
        });
        RegisterCallback<DetachFromPanelEvent>(_ => log.Changed -= Render);
        schedule.Execute(Poll).StartingIn(5000).Every(5000);
        schedule.Execute(() =>
        {
            if (progress.parent == this && log.Entries.Any(e => e.Drill.State == "running"))
                foreach (var update in refresh.Values) update();
        }).Every(1000);
    }

    public void RefreshLineup()
    {
        if (lineup.childCount < 2) return;
        lineup.RemoveAt(1);
        lineup.Add(savedSummary());
    }

    void Poll()
    {
        foreach (var entry in log.Entries.ToArray()) log.Check(entry);
    }

    async Task Start(DrillIn request, string title, string objective, DrillPanel.Participant[] participants)
    {
        var before = log.Entries.FirstOrDefault();
        planning = false;
        await log.Start(request, title, objective, participants);
        if (before == log.Entries.FirstOrDefault()) { planning = true; Render(); }
        else progress.scrollOffset = UnityEngine.Vector2.zero;
    }

    void Render()
    {
        if (!log.Starting && (planning || log.Entries.Count == 0))
        {
            if (form?.parent == this) return;
            Clear();
            if (log.Entries.Count > 0) Add(back);
            Add(form ??= planner(Start));
            return;
        }
        if (progress.parent != this) { Clear(); Add(progress); }
        plan.SetEnabled(!log.Starting);
        plan.text = log.Starting ? "Starting drill…" : "Plan another drill";
        if (refresh.Count != log.Entries.Count || log.Entries.Any(e => !refresh.ContainsKey(e)))
        {
            results.Clear();
            refresh.Clear();
            previous.Clear();
            foreach (var entry in log.Entries)
                AddCard(entry, entry != log.Entries[0] && entry.Drill.State == "settled" ? previous : results);
            previous.style.display = previous.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
        foreach (var update in refresh.Values) update();
    }

    void AddCard(TrainingLog.Entry entry, VisualElement container)
    {
        var state = Kit.Text("", "home-kicker");
        var detail = Kit.Text("", "wrap");
        var countdown = Kit.Text("", "training-time");
        var retry = Kit.Button("Check again", () => log.Check(entry), outline: true);
        var warning = SportsUI.Group("training-stale",
            Kit.Text("Update failed. We’ll retry automatically.", "wrap"), retry);
        bool latest = entry == log.Entries[0];
        var players = new Foldout
        {
            text = $"Participants · {entry.Participants.Length}",
            value = latest && log.Entries.Skip(1).All(e => e.Drill.State == "settled")
        };
        players.AddToClassList("drill-group");
        players.Add(Kit.Text("Role and condition at the start of the drill", "drill-guide"));
        var group = SportsUI.Group("trained-group");
        players.Add(group);
        foreach (var p in entry.Participants)
        {
            var label = Kit.Text(p.Name, "trained-player");
            label.enableRichText = false;
            var button = new Button(() => inspect(p)) { name = "participant-" + p.Id, tooltip = $"View {p.Name}" };
            button.AddToClassList("trained-row");
            button.Add(P11Icons.Of(P11Icons.Groups, 18));
            button.Add(SportsUI.Group("drill-text", label, Kit.Text(p.Role, "muted")));
            button.Add(Kit.Text(p.Condition, "numeric"));
            button.Add(P11Icons.Of("next", 14));
            group.Add(button);
        }
        SportsUI.Columns(group, 2, 242, gap: 4);
        var fill = SportsUI.Group("drill-elapsed");
        var track = SportsUI.Group("drill-clock", fill);
        var check = Kit.Button("Check rewards", () => log.Check(entry), outline: true);
        var title = SportsUI.Group("drill-target", TeamArt.Diagram(entry.Name),
            SportsUI.Group("drill-text", Kit.Text(entry.Name, "player-name"), Kit.Text(entry.Objective, "drill-goal")));
        var summary = SportsUI.Group("drill-summary", title, state, countdown, track, detail, warning, check);
        var side = SportsUI.Group("drill-side");
        if (latest)
        {
            summary.Add(plan);
            // Load the saved lineup independently. Results still work if the roster is unavailable.
            if (lineup.childCount == 1) lineup.Add(savedSummary());
            side.Add(lineup);
        }
        side.Add(players);
        var card = SportsUI.Split(summary, side, 50, 740);
        card.AddToClassList("training-card");
        container.Add(card);
        refresh.Add(entry, () =>
        {
            var d = entry.Drill;
            bool paid = d.State == "settled";
            bool ended = paid || d.State == "finished";
            state.text = !ended ? "IN PROGRESS" : TrainingLog.Outcome(d).ToUpperInvariant();
            state.EnableInClassList("missed", ended && d.Met != true);
            string time = "";
            bool showClock = false;
            check.style.display = ended && !paid && !entry.Stale ? DisplayStyle.Flex : DisplayStyle.None;
            if (!ended && Fmt.ServerTime(d.EndsAt, out var end))
            {
                var seconds = (long)Math.Ceiling((end - DateTimeOffset.UtcNow).TotalSeconds);
                if (Fmt.ServerTime(d.StartedAt, out var start) && end > start)
                {
                    float elapsed = (float)((DateTimeOffset.UtcNow - start).TotalSeconds / (end - start).TotalSeconds);
                    fill.style.width = Length.Percent(UnityEngine.Mathf.Clamp01(elapsed) * 100);
                    showClock = true;
                }
                time = seconds > 0 ? $"{seconds / 60}:{seconds % 60:00} remaining" : "Checking result…";
            }
            track.style.display = showClock ? DisplayStyle.Flex : DisplayStyle.None;
            countdown.text = time;
            countdown.style.display = time.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            string attempts = d.Successes.HasValue && d.Attempts.HasValue ?
                $"{d.Successes} of {d.Attempts} successful attempts\n" : "";
            string reward = !paid ? "Applying rewards…" : d.Met switch
            {
                true => "Players earned XP. Check the ledger for any club reward.",
                false => "Players earned XP. No club reward.",
                _ => "Reward details unavailable."
            };
            detail.text = !ended ? (string.IsNullOrEmpty(d.EndsAt) ? "Waiting for an update." :
                $"Ends by {Fmt.LocalTime(d.EndsAt)}") : attempts + reward;
            warning.style.display = entry.Stale ? DisplayStyle.Flex : DisplayStyle.None;
        });
    }
}
