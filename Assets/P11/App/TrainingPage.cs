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
        public string[] Participants;
        public DrillOut Drill;
        public bool Stale, Reading;
    }

    readonly P11Rest api;
    public readonly List<Entry> Entries = new();
    public bool Starting { get; private set; }
    public event Action Changed;
    bool closed;

    public TrainingLog(P11Rest api) => this.api = api;

    public void Close()
    {
        closed = true;
        Changed = null;
    }

    public async Task Start(DrillIn request, string title, string objective, string[] participants)
    {
        if (Starting || closed) return;
        Starting = true;
        Changed?.Invoke();
        try
        {
            var drill = await api.StartDrill(request);
            if (closed) return;
            if (string.IsNullOrEmpty(drill?.Id)) throw new InvalidOperationException("Couldn’t confirm the drill.");
            Entries.Insert(0, new Entry { Name = title, Participants = participants, Objective = objective, Drill = drill });
            Notices.Add($"{title} started");
        }
        catch (Exception e) { if (!closed) Notices.Add(e.Message, error: true); }
        finally { Starting = false; Changed?.Invoke(); }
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
    readonly Foldout previous = new Foldout { text = "Earlier results this session", value = false };
    VisualElement form;
    bool planning;

    public TrainingPage(TrainingLog log, Func<DrillPanel.SubmitDrill, VisualElement> planner)
    {
        this.log = log;
        this.planner = planner;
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

    void Poll()
    {
        foreach (var entry in log.Entries.ToArray()) log.Check(entry);
    }

    async Task Start(DrillIn request, string title, string objective, string[] participants)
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
        var players = new Foldout { text = $"Participants · {entry.Participants.Length}", value = false };
        players.AddToClassList("drill-group");
        foreach (var name in entry.Participants)
        {
            var label = Kit.Text(name, "trained-player");
            label.enableRichText = false;
            players.Add(label);
        }
        var card = SportsUI.Group("training-card", state, Kit.Text(entry.Name, "player-name"),
            Kit.Text(entry.Objective, "drill-goal"), countdown, detail, warning, players);
        container.Add(card);
        refresh.Add(entry, () =>
        {
            var d = entry.Drill;
            bool paid = d.State == "settled";
            bool ended = paid || d.State == "finished";
            state.text = !ended ? "IN PROGRESS" : TrainingLog.Outcome(d).ToUpperInvariant();
            state.EnableInClassList("missed", ended && d.Met != true);
            string time = "";
            if (!ended && Fmt.ServerTime(d.EndsAt, out var end))
            {
                var seconds = (long)Math.Ceiling((end - DateTimeOffset.UtcNow).TotalSeconds);
                time = seconds > 0 ? $"{seconds / 60}:{seconds % 60:00} remaining" : "Checking result…";
            }
            countdown.text = time;
            countdown.style.display = time.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            string attempts = d.Successes.HasValue && d.Attempts.HasValue ?
                $"{d.Successes} of {d.Attempts} successful attempts\n" : "";
            string reward = !paid ? "Applying rewards…" : d.Met switch
            {
                true => "Players earned XP and the club earned Tokens.",
                false => "Players earned XP. No club reward.",
                _ => "Reward details unavailable."
            };
            detail.text = !ended ? (string.IsNullOrEmpty(d.EndsAt) ? "Waiting for an update." :
                $"Ends by {Fmt.LocalTime(d.EndsAt)}") : attempts + reward;
            warning.style.display = entry.Stale ? DisplayStyle.Flex : DisplayStyle.None;
        });
    }
}
