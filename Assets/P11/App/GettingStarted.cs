using System;
using System.Collections.Generic;
using System.Linq;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

[Flags]
internal enum ManagerStep
{
    Squad = 1, Lineup = 2, Instructions = 4, Drill = 8, Bot = 16, League = 32, Hidden = 64
}

/// <summary>One signed-in account and team. Keep unsent changes across restarts in the original device cache.</summary>
internal sealed class ManagerProgress
{
    const ManagerStep Steps = ManagerStep.Squad | ManagerStep.Lineup | ManagerStep.Instructions |
        ManagerStep.Drill | ManagerStep.Bot | ManagerStep.League;
    const int PendingVisibility = 128;
    readonly string key, team;
    readonly P11Rest api;
    readonly System.Threading.CancellationToken lifetime;
    ManagerStep flags;
    bool visibilityChanged;
    internal bool Syncing { get; private set; }
    internal bool RetryNeeded { get; private set; }
    internal event Action Changed;

    internal ManagerProgress(string server, string account, string team, P11Rest api = null)
    {
        if (string.IsNullOrEmpty(account) || string.IsNullOrEmpty(team)) return;
        this.team = team;
        this.api = api;
        lifetime = api?.Lifetime ?? default;
        key = StorageKey(server, account, team);
        int cached = PlayerPrefs.GetInt(key);
        flags = (ManagerStep)cached & (Steps | ManagerStep.Hidden);
        visibilityChanged = (cached & PendingVisibility) != 0;
    }

    internal static string StorageKey(string server, string account, string team) =>
        "p11.guide.v1." + Hash128.Compute($"{server}\n{account}\n{team}");

    internal bool Has(ManagerStep step) => (flags & step) == step;
    internal void Mark(ManagerStep step) => Update(flags | step);
    internal void Restore() => Update(flags & ~ManagerStep.Hidden);

    void Update(ManagerStep next)
    {
        if (lifetime.IsCancellationRequested || flags == next) return;
        if (((flags ^ next) & ManagerStep.Hidden) != 0) visibilityChanged = true;
        flags = next;
        Cache();
        Changed?.Invoke();
        Sync(write: true);
    }

    void Cache()
    {
        if (key == null) return;
        try
        {
            PlayerPrefs.SetInt(key, (int)flags | (visibilityChanged ? PendingVisibility : 0));
            PlayerPrefs.Save();
        }
        catch (PlayerPrefsException) { Debug.LogWarning("[p11] Could not cache checklist progress."); }
    }

    internal void Refresh() => Sync(write: false);

    // One request at a time. A step completed during a request is included in the next merge.
    async void Sync(bool write)
    {
        if (api == null || Syncing || lifetime.IsCancellationRequested) return;
        Syncing = true;
        try
        {
            do
            {
                var sent = flags & Steps;
                bool? hidden = write && visibilityChanged ? Has(ManagerStep.Hidden) : null;
                var remote = write
                    ? await api.SaveGettingStarted(team, new GettingStartedProgress { Completed = (int)sent, Hidden = hidden })
                    : await api.GettingStarted(team);
                if (lifetime.IsCancellationRequested) return;
                if (remote?.Completed is not long value || value < 0 || value > (int)Steps ||
                    (write && ((value & (int)sent) != (int)sent || (hidden.HasValue && remote.Hidden != hidden))))
                    throw new InvalidOperationException("Invalid checklist response.");

                // Only an explicit hide/restore can replace a visibility choice on the server.
                // A legacy hidden checklist migrates when the server has no choice yet.
                var before = flags;
                bool pending = visibilityChanged;
                flags |= (ManagerStep)value;
                if (hidden == Has(ManagerStep.Hidden)) visibilityChanged = false;
                if (!visibilityChanged && remote.Hidden is bool hide)
                    flags = hide ? flags | ManagerStep.Hidden : flags & ~ManagerStep.Hidden;
                if (remote.Hidden == null && Has(ManagerStep.Hidden)) visibilityChanged = true;
                if (flags != before || pending != visibilityChanged) Cache();
                write = (flags & Steps) != (ManagerStep)value || visibilityChanged;
            } while (write);
            RetryNeeded = false;
        }
        catch (Exception)
        {
            // Keep the cache on older servers and transient failures. Retry on Home or resume.
            RetryNeeded = true;
        }
        finally
        {
            Syncing = false;
            if (!lifetime.IsCancellationRequested) Changed?.Invoke();
        }
    }

    internal static bool AgainstBot(MatchOut m, string team) =>
        m.Kind == "friendly" && m.HomeTeamId == team && string.IsNullOrEmpty(m.AwayTeamId);

    internal void Observe(IEnumerable<MatchOut> fixtures, string team)
    {
        if (fixtures.Any(m => AgainstBot(m, team) && (m.Status is "live" or "finished") && string.IsNullOrEmpty(m.ForfeitedBy)))
            Mark(ManagerStep.Bot);
    }
}

internal sealed class GettingStarted : VisualElement
{
    readonly ManagerProgress progress;
    readonly string team;
    readonly Action refreshBot;
    bool scheduled;
    bool expanded;

    internal GettingStarted(P11App app, string team, Action<int> open, Action play, Action league)
    {
        this.team = team;
        progress = app.ProgressFor(team);
        var api = app.Session.Api;
        AddToClassList("start-guide");
        var steps = SportsUI.Group("start-steps");
        var rows = new List<(ManagerStep step, Button link, string text)>();
        var summary = Kit.Link("", null);
        summary.name = "start-summary";
        Add(SportsUI.Group("guide-line", summary, Kit.Link("Handbook", () => HandbookDialog.Open(progress))));
        Add(steps);
        var status = Kit.Text("", "muted");
        steps.Add(status);
        var grid = SportsUI.Group("start-grid");
        steps.Add(grid);
        SportsUI.Columns(grid, 2, 350, 4);
        Button Step(ManagerStep step, string text, Action go)
        {
            var link = Kit.Link(text, go);
            link.name = "start-" + step.ToString().ToLowerInvariant();
            rows.Add((step, link, text));
            grid.Add(SportsUI.Group("start-item", link));
            return link;
        }
        Step(ManagerStep.Squad, "Review your squad", () => open(0));
        Step(ManagerStep.Lineup, "Check formation and 11 fit starters", () => open(1));
        Step(ManagerStep.Instructions, "Save instructions on a player’s profile", () => open(0));
        Step(ManagerStep.Drill, "Finish a drill", () => open(3));
        var bot = Step(ManagerStep.Bot, "Play a bot friendly", () =>
        {
            if (scheduled || progress.Has(ManagerStep.Bot)) open(2);
            else play();
        });
        var fee = Kit.Text("Review the fee before confirming.", "muted");
        bot.parent.Add(fee);
        Step(ManagerStep.League, "Check your league position", league);
        steps.Add(Kit.Link("Hide checklist", () => progress.Mark(ManagerStep.Hidden)));

        int quote = 0;
        summary.clicked += () =>
        {
            expanded = !expanded;
            Render();
            if (!expanded) return;
            if (!scheduled && !progress.Has(ManagerStep.Bot)) Quote();
            if (!progress.Has(ManagerStep.Drill))
            {
                var log = app.TrainingFor(team);
                foreach (var entry in log.Entries.ToArray()) log.Check(entry);
            }
        };

        async void Quote()
        {
            int request = ++quote;
            fee.text = "Checking friendly fee…";
            try
            {
                var price = Payment.PriceOf(await api.Prices(), "extra_friendly");
                if (request == quote && panel != null && !api.Lifetime.IsCancellationRequested)
                    fee.text = price is long amount ? $"Club fee · {Fmt.Tokens(amount)}. Review before paying." :
                        "Review the fee before confirming.";
            }
            catch (Exception) { if (request == quote) fee.text = "Check the current fee in the friendly form."; }
        }
        void Render()
        {
            status.text = progress.RetryNeeded ? "Can’t sync right now. We’ll retry automatically." :
                "Explore in any order. Sign in with the same account to continue on another device.";
            bool hidden = progress.Has(ManagerStep.Hidden);
            if (hidden) expanded = false;
            summary.style.display = hidden ? DisplayStyle.None : DisplayStyle.Flex;
            steps.style.display = expanded ? DisplayStyle.Flex : DisplayStyle.None;
            int done = rows.Count(r => progress.Has(r.step));
            summary.text = $"Getting started · {done}/{rows.Count}  {(expanded ? "−" : "+")}";
            for (int i = 0; i < rows.Count; i++)
            {
                var (step, link, text) = rows[i];
                bool complete = progress.Has(step);
                link.EnableInClassList("completed", complete);
                link.text = $"{i + 1}. {text}" + (complete ? " · Done" : "");
            }
            ShowBot();
        }
        void ShowBot()
        {
            bool done = progress.Has(ManagerStep.Bot);
            fee.style.display = scheduled || done ? DisplayStyle.None : DisplayStyle.Flex;
            if (!done) bot.text = scheduled ? "5. Bot scheduled · View matches" : "5. Play a bot friendly";
        }
        refreshBot = ShowBot;
        RegisterCallback<AttachToPanelEvent>(_ =>
        {
            progress.Changed += Render;
            Render();
            progress.Refresh();
        });
        schedule.Execute(() => { if (progress.RetryNeeded) progress.Refresh(); }).Every(30000);
        RegisterCallback<DetachFromPanelEvent>(_ => progress.Changed -= Render);
    }

    internal void Fixtures(List<MatchOut> fixtures)
    {
        progress.Observe(fixtures, team);
        scheduled = fixtures.Any(m => ManagerProgress.AgainstBot(m, team) && m.Status == "scheduled");
        refreshBot();
    }
}
