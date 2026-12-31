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
        public string Name;
        public int Players;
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

    public async Task Start(DrillIn request, string title)
    {
        if (Starting || closed) return;
        Starting = true;
        Changed?.Invoke();
        try
        {
            var drill = await api.StartDrill(request);
            if (closed) return;
            if (string.IsNullOrEmpty(drill?.Id)) throw new InvalidOperationException("Couldn’t confirm the drill.");
            Entries.RemoveAll(e => e.Drill.State == "settled");
            Entries.Insert(0, new Entry { Name = title, Players = request.PlayerIds.Count, Drill = drill });
            Notices.Add($"{title} started");
        }
        catch (Exception e) { if (!closed) Notices.Add(e.Message, error: true); }
        finally { Starting = false; Changed?.Invoke(); }
    }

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
                    Notices.Add($"{entry.Name} · {(drill.Met == true ? "Objective met" : "Objective missed")}");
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
    readonly Func<Func<DrillIn, string, Task>, VisualElement> planner;
    readonly ScrollView progress = Kit.Page();
    readonly Dictionary<TrainingLog.Entry, Action> refresh = new();
    readonly VisualElement results = SportsUI.Group("training-results");
    readonly Button plan, back;
    VisualElement form;
    bool planning;

    public TrainingPage(TrainingLog log, Func<Func<DrillIn, string, Task>, VisualElement> planner)
    {
        this.log = log;
        this.planner = planner;
        style.flexGrow = 1;
        plan = Kit.Button("Plan another drill", () => { planning = true; Render(); });
        back = Kit.Link("‹  Drill progress", () => { planning = false; Render(); });
        progress.Add(results);
        progress.Add(plan);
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

    async Task Start(DrillIn request, string title)
    {
        var before = log.Entries.FirstOrDefault();
        planning = false;
        await log.Start(request, title);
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
            foreach (var entry in log.Entries) AddCard(entry);
        }
        foreach (var update in refresh.Values) update();
    }

    void AddCard(TrainingLog.Entry entry)
    {
        var state = Kit.Text("", "home-kicker");
        var detail = Kit.Text("", "wrap");
        var countdown = Kit.Text("", "training-time");
        var retry = Kit.Button("Check again", () => log.Check(entry), outline: true);
        var warning = SportsUI.Group("training-stale",
            Kit.Text("Update failed. We’ll retry automatically.", "wrap"), retry);
        results.Add(SportsUI.Group("training-card", state, Kit.Text(entry.Name, "player-name"),
            Kit.Text(Countries.Count(entry.Players, "player"), "muted"), countdown, detail, warning));
        refresh.Add(entry, () =>
        {
            var d = entry.Drill;
            bool paid = d.State == "settled";
            bool ended = paid || d.State == "finished";
            state.text = !ended ? "IN PROGRESS" : d.Met == true ? "OBJECTIVE MET" : "OBJECTIVE MISSED";
            string time = "";
            if (!ended && Fmt.ServerTime(d.EndsAt, out var end))
            {
                var seconds = (long)Math.Ceiling((end - DateTimeOffset.UtcNow).TotalSeconds);
                time = seconds > 0 ? $"{seconds / 60}:{seconds % 60:00} remaining" : "Checking result…";
            }
            countdown.text = time;
            countdown.style.display = time.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            detail.text = !ended ? (string.IsNullOrEmpty(d.EndsAt) ? "Waiting for an update." : $"Ends by {Fmt.LocalTime(d.EndsAt)}") :
                $"{d.Successes} of {d.Attempts} successful attempts\n" +
                (!paid ? "Applying rewards…" : d.Met == true ? "Players earned XP and the club earned Tokens." : "Players earned XP.");
            warning.style.display = entry.Stale ? DisplayStyle.Flex : DisplayStyle.None;
        });
    }
}
