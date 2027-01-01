using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>A Drill (ADR-0028, ADR-0210): a purpose, the Players in it (Condition at least 10%); at most 10 minutes,
/// sooner when the objective is met. XP either way, with the configured reward on success. Its progress read every 5 s, off the app's
/// thread.</summary>
public sealed class DrillPanel : VisualElement
{
    readonly P11Rest api;
    readonly string teamId;
    readonly List<PlayerOut> players;
    readonly HashSet<string> chosen = new();
    HashSet<string> starters;
    bool hasLineup, customGroup;
    string savedSummary;
    Action syncLineup, updateDraft;
    readonly TacticsDraft draft;
    readonly Action reviewDraft;
    internal void RefreshDraft() => updateDraft?.Invoke();
    string purpose;
    // A result describes the group at submission, even after roster and lineup changes.
    public readonly struct Participant
    {
        public readonly string Id, Name, Role, Condition;
        internal Participant(PlayerOut p)
        {
            Id = p.Id;
            Name = (p.ShirtNumber.HasValue ? $"#{p.ShirtNumber} " : "") + $"{p.FirstName} {p.LastName}".Trim();
            Role = SportsUI.Words(p.RoleId);
            Condition = p.Condition == null ? "–" : Fmt.Condition(Fmt.Billionths(p.Condition));
        }
    }

    public delegate Task SubmitDrill(DrillIn request, string title, string objective, Participant[] participants);
    readonly SubmitDrill submit;
    string purposeName, objectiveText;
    readonly string clubName;
    JToken config;

    public DrillPanel(P11Rest api, string teamId, List<PlayerOut> players, JArray lineup = null,
        SubmitDrill submit = null, string clubName = null, TacticsDraft draft = null, Action reviewDraft = null)
    {
        this.draft = draft;
        this.reviewDraft = reviewDraft;
        this.submit = submit;
        this.clubName = clubName;
        this.api = api;
        this.teamId = teamId;
        this.players = players;
        UseLineup(lineup);
        style.flexGrow = 1;
        Add(new Loaded<JToken>(async () => config = await api.ConfigDrills(), _ => Build(), "Loading the Drills…"));
    }

    // Saving a lineup after visiting Drill refreshes the preset without replacing a hand-picked group.
    internal void UseLineup(JArray lineup)
    {
        var listed = new HashSet<string>((lineup ?? new JArray()).Select(p => (string)p["player_id"]));
        hasLineup = listed.Count > 0;
        savedSummary = SavedSummary(players, listed);
        var eligible = players.Where(Fit);
        starters = new HashSet<string>((hasLineup ? eligible.Where(p => listed.Contains(p.Id)) :
            eligible.Take(11)).Select(p => p.Id));
        if (!customGroup)
        {
            chosen.Clear();
            chosen.UnionWith(starters);
        }
        syncLineup?.Invoke();
    }

    static bool Fit(PlayerOut p) => Fmt.Billionths(p.Condition) >= 0.1;

    internal static string SavedSummary(List<PlayerOut> roster, HashSet<string> ids)
    {
        if (ids.Count == 0) return "No saved lineup yet.";
        var players = roster.Where(p => ids.Contains(p.Id)).ToList();
        var summary = $"{players.Count(Fit)} of {ids.Count} starters fit.";
        var tired = players.Where(SquadSelection.Tired).OrderBy(p => Fmt.Billionths(p.Condition)).ToList();
        if (tired.Count > 0)
        {
            var p = tired[0];
            summary += $" {p.FirstName} {p.LastName} needs rest ({Fmt.Condition(Fmt.Billionths(p.Condition))}).";
        }
        if (players.Count(p => p.Condition != null) < ids.Count) summary += " Some conditions are unknown.";
        return summary;
    }

    VisualElement Build()
    {
        var page = Kit.Page();
        var participants = SportsUI.Group("drill-players");
        var people = SportsUI.Group("drill-people");
        var heading = Kit.Heading($"Players ({chosen.Count})", ManagerGuide.Group.Icon());
        void JumpTo(VisualElement section, VisualElement focus)
        {
            focus?.Focus();
            float y = section.worldBound.yMin - page.contentContainer.worldBound.yMin;
            page.scrollOffset = new Vector2(0, Mathf.Clamp(y, 0, page.verticalScroller.highValue));
        }
        var edit = Kit.Link("Edit players", () => JumpTo(participants, participants.Q<Button>(className: "action")));
        var minutes = (long?)config?["max_minutes"];
        var duration = Kit.Text(minutes > 0 ? $"Up to {minutes} min" : "", "drill-duration");
        duration.style.display = minutes > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        var reward = Kit.Text("Players earn XP. Club rewards depend on meeting the objective.", "drill-guide");
        reward.name = "drill-reward";
        reward.enableRichText = false;
        string item = (string)config?["tokens_when_met_item"];
        if (!string.IsNullOrEmpty(item))
            reward.RegisterCallbackOnce<AttachToPanelEvent>(async _ =>
            {
                try
                {
                    var earnings = (await api.Prices())?.Earnings as JObject;
                    var value = (earnings?[item] as JObject)?["win"];
                    if (value?.Type != JTokenType.Integer || reward.panel == null) return;
                    long amount = (long)value;
                    string recipient = string.IsNullOrWhiteSpace(clubName) ? "your club" : clubName;
                    reward.text = amount > 0
                        ? $"Players earn XP. Meet the objective to earn {Fmt.Tokens(amount)} for {recipient}."
                        : "Players earn XP.";
                }
                catch (Exception) { /* Price availability must never block the drill. */ }
            });
        var plan = SportsUI.Group("drill-plan",
            SportsUI.Group("drill-head", Kit.Heading("Plan a drill", ManagerGuide.Rewards.Icon()), duration), reward);
        var options = SportsUI.Group("drill-options", plan, Kit.Heading("All drills"));
        page.Add(SportsUI.Split(options, participants, 50, 530));
        var run = Kit.Busy("Run the drill", Start);
        var selection = Kit.Text("Choose a purpose", "player-name");
        int eligibleCount = players.Count(Fit);
        var cost = Kit.Text("", "guide-warning");
        var count = Kit.Text("", "muted");
        var purposes = SportsUI.Group("purposes");
        var drills = (config?["purposes"] as JArray ?? new JArray()).OfType<JObject>()
            .Where(d => !string.IsNullOrEmpty((string)d["id"]) && !string.IsNullOrEmpty((string)d["name"])).ToList();
        var names = drills.Select(d => (string)d["name"]).ToList();
        var picker = new DropdownField(names, -1) { name = "drill-purpose", tooltip = "Choose a purpose" };
        picker.formatSelectedValueCallback = v => string.IsNullOrEmpty(v) ? "Choose a purpose" : v;
        picker.SetEnabled(drills.Count > 0);
        plan.Add(SportsUI.Group("guide-line", Kit.Text("Purpose", "muted"), ManagerGuide.Purpose.Icon()));
        plan.Add(picker);
        var objective = Kit.Text(drills.Count == 0 ? "No drills available." : "Select a drill to see its objective.", "drill-objective");
        var diagram = SportsUI.Group("drill-preview");
        plan.Add(SportsUI.Group("drill-target", diagram, objective));
        var participantsText = Kit.Text("", "player-name");
        var groupText = Kit.Text("", "muted");
        plan.Add(SportsUI.Group("drill-head", SportsUI.Group("drill-text", participantsText, groupText), edit));
        var note = Kit.Text("", "drill-guide");
        note.enableRichText = false;
        var warning = SportsUI.Group("drill-draft", note, Kit.Link("Review draft", () => reviewDraft?.Invoke()));
        plan.Add(warning);
        updateDraft = () =>
        {
            bool pending = draft?.Dirty == true;
            warning.style.display = pending ? DisplayStyle.Flex : DisplayStyle.None;
            if (!pending) { note.text = ""; return; }
            var missing = players.Where(p => Fit(p) && draft.Slots.ContainsValue(p.Id) && !chosen.Contains(p.Id)).ToList();
            string message = customGroup ? "Your selection trains." : hasLineup ? "Saved starters train." : "First fit players train.";
            if (missing.Count > 0)
            {
                var first = missing[0];
                var more = missing.Count == 1 ? "" : $" +{missing.Count - 1}";
                message = $"{first.FirstName} {first.LastName}{more} excluded.";
            }
            note.text = $"Unsaved lineup · {message}";
        };
        void Choose(int index, bool selected = true)
        {
            if (index < 0 || index >= drills.Count) return;
            if (selected) AppAnalytics.For(api)?.Track("Training:DrillSelected");
            var drill = drills[index];
            purpose = (string)drill["id"];
            purposeName = selection.text = names[index];
            picker.SetValueWithoutNotify(purposeName);
            objective.text = objectiveText = (string)drill["objective"] ?? "Objective unavailable";
            diagram.Clear();
            diagram.Add(TeamArt.Diagram(purposeName));
            for (int j = 0; j < purposes.childCount; j++) purposes[j].EnableInClassList("on", j == index);
            UpdateSelection();
        }
        picker.RegisterValueChangedCallback(_ => Choose(picker.index));
        for (int i = 0; i < drills.Count; i++)
        {
            int index = i;
            var row = new Button(() => Choose(index));
            row.AddToClassList("choice");
            row.Add(TeamArt.Diagram(names[i]));
            row.Add(SportsUI.Group("drill-text", Kit.Text(names[i], "player-name"), Kit.Text((string)drills[i]["objective"], "muted")));
            row.Add(SportsUI.Group("choice-dot"));
            purposes.Add(row);
        }
        if (purpose != null) Choose(drills.FindIndex(d => (string)d["id"] == purpose), false);
        SportsUI.Columns(purposes, 2, 255, gap: 5);
        options.Add(purposes);
        void UpdateSelection()
        {
            heading.Q<Label>().text = $"Players ({chosen.Count})";
            string group = customGroup ? (chosen.Count == eligibleCount ? "All fit" : "Custom") :
                hasLineup ? "Starters" : "First fit";
            count.text = chosen.Count == 0 ? "Choose players" : $"{group} · {chosen.Count} of {eligibleCount} fit";
            int atRisk = players.Count(p => chosen.Contains(p.Id) && Fmt.Billionths(p.Condition) < .2);
            cost.text = "Each player spends 10 condition points, even on a miss." +
                (atRisk == 0 ? "" : $" {atRisk} could drop below 10%.");
            participantsText.text = Countries.Count(chosen.Count, "player") + " selected";
            groupText.text = chosen.Count > 30 ? "Select at most 30 players" :
                customGroup ? (chosen.Count == eligibleCount ? "All fit players" : "Custom group") :
                hasLineup ? "Fit starters · Saved lineup" : "First 11 fit players";
            RefreshDraft();
            run.SetEnabled(purpose != null && chosen.Count > 0 && chosen.Count <= 30);
        }
        var entries = new Dictionary<string, Toggle>();
        void SelectPlayers(IEnumerable<string> ids, bool custom = true)
        {
            customGroup = custom;
            chosen.Clear();
            chosen.UnionWith(ids);
            foreach (var item in entries) item.Value.SetValueWithoutNotify(chosen.Contains(item.Key));
            UpdateSelection();
        }
        var preset = Kit.Button("", () => SelectPlayers(starters, false), outline: true);
        var tools = SportsUI.Group("drill-tools", preset,
            Kit.Button("All fit", () => SelectPlayers(players.Where(Fit).Select(p => p.Id)), outline: true),
            Kit.Button("Clear", () => SelectPlayers(Array.Empty<string>()), outline: true));
        participants.Add(SportsUI.Group("drill-head", heading,
            Kit.Link("Purpose", () => JumpTo(options, picker))));
        var guide = Kit.Text("", "drill-guide");
        guide.enableRichText = false;
        participants.Add(guide);
        syncLineup = () =>
        {
            preset.text = hasLineup ? "Starters" : "First 11";
            guide.text = hasLineup ? $"Saved lineup · {savedSummary} Players need 10% condition." :
                "The first 11 fit players are selected by default. Players need 10% condition.";
            if (!customGroup) SelectPlayers(starters, false);
            else RefreshDraft();
        };
        syncLineup();
        participants.Add(tools);
        participants.Add(people);
        SportsUI.Columns(people, 2, 222, gap: 4);
        foreach (var p in players)
        {
            var box = new Toggle { value = chosen.Contains(p.Id), tooltip = $"{p.FirstName} {p.LastName}" };
            var condition = Fmt.Billionths(p.Condition);
            bool fit = Fit(p);
            box.EnableInClassList("resting", !fit);
            box.SetEnabled(fit);
            box.Add(SportsUI.Group("drill-person",
                SportsUI.Group("drill-identity", Kit.Text(box.tooltip, "player-name"), fit ? Kit.Position(p.RoleId) : Kit.Text(
                    p.Condition == null ? "Condition unknown" : "Rest · below 10%", "muted")),
                SportsUI.Group("drill-condition", Kit.Text(p.Condition == null ? "–" : Fmt.Condition(condition), "numeric"), SportsUI.Meter((float)condition))));
            box.AddToClassList("choice-box");
            string id = p.Id;
            entries[id] = box;
            box.RegisterValueChangedCallback(e =>
            {
                if (!fit)
                {
                    box.SetValueWithoutNotify(false);
                    return;
                }
                customGroup = true;
                if (e.newValue) chosen.Add(id); else chosen.Remove(id);
                UpdateSelection();
            });
            people.Add(box);
        }
        UpdateSelection();
        var footer = SportsUI.Group("drill-submit", cost,
            SportsUI.Group("run-footer", SportsUI.Group("drill-text", selection, count), run));
        // A two-line purpose can grow the pinned summary after keyboard focus has scrolled into view.
        page.contentViewport.RegisterCallback<GeometryChangedEvent>(e =>
        {
            if (e.newRect.height < e.oldRect.height && page.focusController?.focusedElement is VisualElement focused &&
                purposes.Contains(focused)) page.ScrollTo(focused);
        });
        var shell = SportsUI.Group("drill-shell", page, footer);
        shell.RegisterCallback<GeometryChangedEvent>(e =>
        {
            var parent = e.newRect.height < 210 ? page.contentContainer : shell;
            if (footer.parent != parent) parent.Add(footer);
        });
        return shell;
    }

    async Task Start()
    {
        if (purpose == null || chosen.Count is < 1 or > 30) return;
        var request = new DrillIn { TeamId = teamId, PurposeId = purpose, PlayerIds = chosen.ToList() };
        if (submit != null)
        {
            // Keep the submitted group even if a player changes team before the drill ends.
            var participants = players.Where(p => chosen.Contains(p.Id)).Select(p => new Participant(p)).ToArray();
            await submit(request, purposeName, objectiveText, participants);
        }
        else await Act.Run(api, () => api.StartDrill(request), "Drill started");
    }
}
