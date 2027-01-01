using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>One pitch target. A vacant position has no roster index.</summary>
public sealed class LineupSlot : Button
{
    internal long Slot;
    internal Action<int> Choose;
    internal int Current;
    public int Index { get => Current; set => Choose(value); }
}

sealed class LineupDialog : AppDialog
{
    internal LineupDialog(LineupSlot slot, string role, List<PlayerOut> squad, Dictionary<long, string> starters,
        Func<long, string> roleAt)
    {
        var current = slot.Index >= 0 ? squad[slot.Index] : null;
        bool assigned = starters.ContainsKey(slot.Slot);
        string NameOf(PlayerOut p) => (p.ShirtNumber.HasValue ? $"#{p.ShirtNumber} " : "") + $"{p.FirstName} {p.LastName}".Trim();
        string Fitness(PlayerOut p) => p.Condition == null ? "Condition unknown" :
            Fmt.Condition(Fmt.Billionths(p.Condition)) + " condition" + (SquadSelection.Tired(p) ? " · Rest" : "");
        var box = SportsUI.Group("dialog", SportsUI.Group("dialog-head",
            Kit.Text(SportsUI.Words(role), "dialog-title"), ManagerGuide.Automatic.Icon(),
            P11Icons.Action(P11Icons.Close, "Close dialog", Dismiss, "dialog-close")));
        box.AddToClassList("lineup-dialog");
        void Apply(int index)
        {
            Dismiss();
            if (slot.panel != null && slot.enabledInHierarchy) slot.Index = index;
        }
        var summary = Kit.Text(current == null ? (assigned ? "Player unavailable" : "Empty position") :
            NameOf(current) + "\n" + Fitness(current), "slot-current");
        summary.enableRichText = false;
        var top = SportsUI.Group("slot-summary", summary);
        if (assigned) top.Add(Kit.Link("Clear position", () => Apply(-1)));
        box.Add(top);
        var tabs = SportsUI.Group("tabs");
        var list = Kit.Scroll();
        list.AddToClassList("dialog-body");
        var hint = Kit.Text("", "slot-hint");
        hint.enableRichText = false;
        void Show(bool swap)
        {
            tabs[0].EnableInClassList("on", !swap);
            tabs[1].EnableInClassList("on", swap);
            hint.text = !swap ? "Fit role matches first" : current == null ?
                "Moving a starter leaves their position empty." : $"{current.LastName} takes the selected starter’s position.";
            list.Clear();
            list.scrollOffset = Vector2.zero;
            var options = squad.Select((p, index) => (p, index))
                .Where(x => x.p != current && starters.ContainsValue(x.p.Id) == swap)
                .OrderByDescending(x => x.p.Condition != null && !SquadSelection.Tired(x.p))
                .ThenByDescending(x => x.p.RoleId == role)
                .ThenByDescending(x => Fmt.Billionths(x.p.Condition)).ThenByDescending(x => x.p.TotalScore);
            foreach (var (p, index) in options)
            {
                string action = swap ? (current == null ? "Move" : "Swap") : (current == null ? "Add" : "Replace");
                string position = swap ? roleAt(starters.First(pair => pair.Value == p.Id).Key) : p.RoleId;
                var row = new Button(() => Apply(index)) { name = "pick-" + p.Id, tooltip = NameOf(p) + " · " + Fitness(p) };
                row.AddToClassList("slot-choice");
                var player = Kit.Text(NameOf(p), "slot-player");
                player.enableRichText = false;
                var detail = SportsUI.Group("slot-identity", player);
                var code = Kit.Position(position);
                row.Add(detail);
                if (code.text.Length <= 3) row.Add(code);
                else detail.Add(Kit.Text(SportsUI.Words(position), "slot-role"));
                row.Add(Kit.Text(p.TotalScore?.ToString() ?? "–", "slot-score"));
                var condition = Kit.Text(p.Condition == null ? "–" : Fmt.Condition(Fmt.Billionths(p.Condition)), "slot-fitness");
                condition.EnableInClassList("tired", SquadSelection.Tired(p));
                row.Add(condition);
                row.Add(Kit.Text(action, "slot-action"));
                list.Add(row);
            }
            if (list.childCount == 0) list.Add(Kit.Text(swap ? "No other starters." : "No substitutes available.", "empty"));
        }
        tabs.Add(Kit.Tab("Bench", () => Show(false)));
        tabs.Add(Kit.Tab(current == null ? "Move starter" : "Swap starters", () => Show(true)));
        box.Add(tabs);
        box.Add(hint);
        box.Add(list);
        Add(box);
        Show(false);
        Present();
    }
}

/// <summary>A Team's tactics: the options from the configuration and a Player per formation slot.</summary>
public sealed class TacticsEditor : VisualElement
{
    static readonly string[] Kinds = { "formation", "mentality", "pressing", "defensive_line", "width", "tempo", "passing" };

    readonly P11Rest api;
    readonly TeamOut team;
    readonly JToken clubKit;
    readonly VisualElement saveSlot;
    readonly List<PlayerOut> players;
    readonly JToken config;
    readonly Action saved;
    readonly TacticsDraft draft;
    JObject t => draft.Options;
    Dictionary<long, string> slots => draft.Slots;
    VisualElement state, controls;
    Label message;
    Button discard, save;
    bool restored;
    string change;
    JArray positions;

    public TacticsEditor(P11Rest api, TeamOut team, List<PlayerOut> players, JToken config, Action saved, JToken clubKit = null, VisualElement saveSlot = null, TacticsDraft draft = null)
    {
        this.api = api;
        this.team = team;
        this.clubKit = clubKit;
        this.saveSlot = saveSlot;
        this.players = players;
        this.config = config;
        this.saved = saved;
        style.flexGrow = 1;
        this.draft = draft ?? new TacticsDraft();
        this.draft.Read(team.Tactics);
        restored = this.draft.Dirty;
        RegisterCallback<AttachToPanelEvent>(_ =>
        {
            this.draft.Changed += Status;
            Status();
        });
        RegisterCallback<DetachFromPanelEvent>(_ => this.draft.Changed -= Status);
        Draw();
    }

    internal bool ReadyEleven => !draft.Dirty && !draft.Saving && positions.Count == 11 &&
        slots.Count == 11 && slots.Values.Distinct().Count() == 11 &&
        positions.All(p => (long?)p["slot"] is long id && slots.TryGetValue(id, out var player) &&
            players.Any(q => q.Id == player && q.Condition != null && !SquadSelection.Tired(q)));

    void Status()
    {
        bool dirty = draft.Dirty;
        controls.SetEnabled(!draft.Saving);
        bool missing = slots.Values.Any(id => !players.Any(p => p.Id == id));
        bool duplicate = slots.Values.Distinct().Count() != slots.Count;
        bool incomplete = positions.Count == 0 || slots.Keys.Any(id => !positions.Any(s => (long?)s["slot"] == id));
        string issue = incomplete ? "Formation unavailable. Choose another." :
            missing ? "Replace or clear unavailable players." : duplicate ? "Choose a different player for each slot." : null;
        save.SetEnabled(dirty && !draft.Saving && issue == null);
        discard.SetEnabled(!draft.Saving);
        discard.style.display = dirty ? DisplayStyle.Flex : DisplayStyle.None;
        state.EnableInClassList("clean", !dirty);
        int filled = positions.Count(p => (long?)p["slot"] is long id && slots.ContainsKey(id));
        string count = $"{filled}/{positions.Count}";
        var original = config?["formation_slots"]?[draft.SavedFormation] as JArray;
        int roleChanges = 0;
        foreach (var pick in controls.Query<LineupSlot>().ToList())
        {
            string Role(JArray layout) => (string)layout?.FirstOrDefault(p => (long?)p["slot"] == pick.Slot)?["role_id"];
            bool changedRole = original != null && Role(original) != Role(positions);
            if (changedRole) roleChanges++;
            pick.EnableInClassList("slot-edited", changedRole || draft.ChangedSlot(pick.Slot));
            pick.EnableInClassList("slot-empty", !slots.ContainsKey(pick.Slot));
        }
        bool vacant = filled < positions.Count;
        message.text = issue ?? (vacant && !draft.Conflict && !draft.Saving ? $"{count} · Empty position" :
            !dirty ? $"{count} · Select a position" :
            draft.Saving ? "Saving tactics…" : draft.Conflict ? "Saved tactics changed elsewhere." :
            restored ? "Unsaved draft restored" : change ?? (roleChanges > 0 ?
                $"{Countries.Count(roleChanges, "role")} changed · Unsaved" : $"{count} · Unsaved"));
        state.EnableInClassList("changed-elsewhere", draft.Conflict || issue != null || vacant);
    }

    void Edited(string detail = null)
    {
        change = detail;
        restored = false;
        Status();
    }

    async void Discard()
    {
        if (draft.Saving || !draft.Dirty) return;
        if (!await ConfirmDialog.Ask("Discard tactic changes?", "The last saved lineup and team settings will return.",
            "Discard changes", "Keep editing", destructive: true)) return;
        if (panel == null || draft.Saving) return;
        draft.Reset();
        restored = false;
        Draw();
    }

    async void Save(JArray layout)
    {
        if (draft.Saving || !draft.Dirty) return;
        if (draft.Conflict && !await ConfirmDialog.Ask("Replace saved tactics?",
            "The saved lineup or settings have changed since this draft began. Replace them with your draft?",
            "Replace tactics", "Keep editing")) return;
        if (panel == null || draft.Saving) return;
        var payload = draft.Payload(layout);
        bool changedFormation = draft.SavedFormation != (string)payload["formation_id"];
        var restore = Kit.BeginWorking(save, "Saving…");
        draft.BeginSave();
        TeamOut result = null;
        try { result = await Act.Run(api, () => api.SetTactics(team.Id, payload), "Tactics saved"); }
        finally { restore(); draft.EndSave(result != null ? payload : null); }
        if (result != null)
        {
            AppAnalytics.For(api)?.Track("Manager:TacticsSaved");
            if (changedFormation) AppAnalytics.For(api)?.Track("Manager:FormationChanged");
            team.Tactics = payload;
            if (panel != null) saved?.Invoke();
        }
    }

    void Draw()
    {
        Clear();
        var page = draft.Position.Page();
        var options = config?["options"];
        controls = page;
        message = Kit.Text("", "draft-message");
        discard = Kit.Link("Discard", Discard);
        state = SportsUI.Group("tactic-state", message, discard, ManagerGuide.Formation.Icon());
        page.Add(state);
        var layoutGroup = SportsUI.Group("tactic-layout");
        var settings = SportsUI.Group("tactic-settings", Kit.Text("Team tactics", "heading"));
        VisualElement selector = null;
        var board = SportsUI.Group("formation-board");
        board.generateVisualContent += SportsUI.Field;
        positions = DrawFormation(board);
        var field = SportsUI.Group("tactic-field");
        foreach (var k in Kinds)
        {
            var list = options?[k] as JArray ?? new JArray();
            var names = list.Select(o => (string)o["name"]).ToList();
            var ids = list.Select(o => (string)o["id"]).ToList();
            int at = ids.IndexOf((string)t[$"{k}_id"] ?? "");
            var pick = new DropdownField(char.ToUpperInvariant(k[0]) + Fmt.Words(k).Substring(1), names, at);
            if (k == "formation") pick.tooltip = "Formation";
            pick.AddToClassList("tactic");
            string kind = k;
            pick.RegisterValueChangedCallback(e =>
            {
                int i = names.IndexOf(e.newValue);
                if (i < 0) return;
                t[$"{kind}_id"] = ids[i];
                if (kind == "formation") positions = DrawFormation(board);
                Edited();
            });
            var line = SportsUI.Group("tactic-row", P11Icons.Of(k.Replace('_', '-'), 20), pick);
            if (k == "formation") selector = line;
            else
            {
                line.Add(ManagerGuide.Preference(k).Icon());
                settings.Add(line);
            }
        }
        field.Add(selector);
        field.Add(board);
        layoutGroup.Add(field);
        layoutGroup.Add(settings);

        page.Add(layoutGroup);
        save = Kit.Button("Save tactics", () => Save(positions));
        Status();
        settings.Add(save);
        void Arrange(float width)
        {
            bool wide = width >= 820;
            layoutGroup.EnableInClassList("wide-tactics", wide);
            bool paired = !wide && width >= 320;
            state.EnableInClassList("paired-state", paired);
            var position = wide ? settings : paired ? state : field;
            if (selector.parent != position) position.Insert(wide ? 1 : 0, selector);
            layoutGroup.EnableInClassList("paired", paired);
            settings.EnableInClassList("compact-preferences", width < 460 || (wide && width < 1100));
            var target = saveSlot ?? settings;
            if (save.parent != target) target.Add(save);
            if (!save.ClassListContains("working")) save.text = saveSlot != null ? "Save" : "Save the tactics";
        }
        saveSlot?.Clear();
        layoutGroup.RegisterCallback<GeometryChangedEvent>(e => Arrange(e.newRect.width));
        page.RegisterCallback<GeometryChangedEvent>(e => Arrange(layoutGroup.layout.width));
        Add(page);
    }

    static bool NeedsRest(PlayerOut p) => SquadSelection.Tired(p);

    internal void Compare(string id)
    {
        if (draft.Saving || AppDialog.Host == null) return;
        var player = players.Find(p => p.Id == id);
        if (player == null) { Notices.Add("The squad changed. Review the lineup."); return; }
        bool starter = slots.ContainsValue(id);
        string TargetRole(PlayerOut p)
        {
            var assignment = slots.FirstOrDefault(pair => pair.Value == p.Id);
            return (string)positions.FirstOrDefault(slot => (long?)slot["slot"] == assignment.Key)?["role_id"] ?? p.RoleId;
        }
        // Start on the tapped player. Changing one side keeps the other selection stable.
        var starters = players.Where(p => slots.ContainsValue(p.Id))
            .OrderByDescending(p => p.Id == id)
            .ThenByDescending(p => !starter && TargetRole(p) == player.RoleId)
            .ThenBy(p => Fmt.Billionths(p.Condition)).ToList();
        var bench = players.Where(p => !slots.ContainsValue(p.Id) && p.Condition != null && !NeedsRest(p))
            .OrderByDescending(p => p.Id == id)
            .ThenByDescending(p => starter && p.RoleId == TargetRole(player))
            .ThenByDescending(p => Fmt.Billionths(p.Condition)).ThenByDescending(p => p.TotalScore).ToList();
        if (!starter && (player.Condition == null || NeedsRest(player)))
        {
            Notices.Add("Choose a bench player with at least 10% condition.");
            return;
        }
        new ReplacementDialog(api, starters, bench, TargetRole, (string)t["formation_id"] ?? "4-4-2",
            draft.Dirty, clubKit, team.Kind == "youth", (outgoing, incoming) =>
        {
            var slot = slots.FirstOrDefault(k => k.Value == outgoing.Id);
            var pick = this.Q<LineupSlot>("slot-" + slot.Key);
            if (panel == null || draft.Saving || slot.Value == null || pick == null || slots.ContainsValue(incoming.Id))
            {
                Notices.Add("The lineup changed. Review the pitch.");
                return;
            }
            // Use the pitch's own binding, duplicate checks and draft state. Only Save submits tactics.
            pick.Index = players.IndexOf(incoming);
            pick.Focus();
        });
    }

    // Keep the pitch, scroll position and controls mounted while the eleven change shape.
    JArray DrawFormation(VisualElement board)
    {
        board.Clear();
        var formation = (string)t["formation_id"] ?? "4-4-2";
        var layout = config?["formation_slots"]?[formation] as JArray ?? new JArray();
        var update = new Dictionary<long, Action<int>>();
        var ordered = layout.OrderBy(s => (long?)s["slot"] ?? 0).ToArray();
        var rows = new List<int> { 1 };
        foreach (string count in formation.Split('-'))
            if (int.TryParse(count, out int n) && n > 0 && n <= 5) rows.Add(n);
        // Keep every server-provided slot accessible even if its formation has an unfamiliar name.
        if (rows.Sum() != ordered.Length) rows = Enumerable.Repeat(1, ordered.Length).ToList();
        int cursor = 0;
        foreach (int count in rows)
        {
            var line = SportsUI.Group("formation-line");
            board.Insert(0, line);
            for (int j = 0; j < count; j++)
            {
                // Keep the server slot ID even when the holding midfielder is centred on the pitch.
                var slotData = ordered[cursor++];
                long slot = (long?)slotData["slot"] ?? 0;
                string role = Fmt.Words((string)slotData["role_id"]);
                int at = slots.TryGetValue(slot, out var pid) ? players.FindIndex(p => p.Id == pid) : -1;
                var pick = new LineupSlot { Slot = slot, name = $"slot-{slot}" };
                pick.AddToClassList("position-pick");
                pick.clicked += () =>
                {
                    if (AppDialog.Host == null || draft.Saving) return;
                    new LineupDialog(pick, (string)slotData["role_id"], players, slots,
                        key => (string)layout.FirstOrDefault(p => (long?)p["slot"] == key)?["role_id"]);
                };
                var visual = SportsUI.Group("position-label");
                pick.Add(visual);
                void Bind(int index)
                {
                    pick.Current = index;
                    var player = index >= 0 ? players[index] : null;
                    visual.Clear();
                    visual.Add(TeamArt.Jersey(clubKit, team.Kind == "youth", player?.ShirtNumber?.ToString() ?? "–", role == "goalkeeper"));
                    var arrow = P11Icons.Of("down", 10);
                    arrow.AddToClassList("slot-arrow");
                    visual.Add(SportsUI.Group("slot-name", Kit.Text(player?.LastName ?? "Empty", "position-name"), arrow));
                    bool rest = NeedsRest(player);
                    bool unavailable = player == null && slots.ContainsKey(slot);
                    pick.EnableInClassList("unfit", rest || unavailable);
                    string score = unavailable ? "Gone" : rest ? "Rest" : player?.TotalScore?.ToString();
                    visual.Add(SportsUI.Group("position-line", Kit.Position((string)slotData["role_id"], "position-spot"),
                        Kit.Text(score ?? "", "position-score")));
                    if (player?.Condition != null) visual.Add(SportsUI.Meter((float)Fmt.Billionths(player.Condition)));
                    visual.Query().ForEach(el => el.pickingMode = PickingMode.Ignore);
                    visual.pickingMode = PickingMode.Ignore;
                    string condition = player?.Condition == null ? "" : $"  ·  {Fmt.Condition(Fmt.Billionths(player.Condition))} condition";
                    pick.tooltip = $"{slot}. {role}  ·  {player?.FirstName} {player?.LastName}{condition}";
                }
                Bind(at);
                update[slot] = Bind;
                pick.Choose = i =>
                {
                    if (draft.Saving || i < -1 || i >= players.Count) return;
                    if (i < 0)
                    {
                        slots.Remove(slot);
                        update[slot](-1);
                        Edited();
                        return;
                    }
                    var selected = players[i];
                    var other = slots.FirstOrDefault(p => p.Key != slot && p.Value == selected.Id);
                    bool swap = false;
                    if (other.Value != null)
                    {
                        int old = slots.TryGetValue(slot, out var before) ? players.FindIndex(p => p.Id == before) : -1;
                        swap = old >= 0;
                        if (swap) slots[other.Key] = before;
                        else slots.Remove(other.Key);
                        if (update.TryGetValue(other.Key, out var redraw)) redraw(old);
                    }
                    slots[slot] = selected.Id;
                    Bind(i);
                    Edited(swap ? "Positions swapped · Unsaved" : null);
                };
                if (count == 3 && j == 1 && line[0].ClassListContains("holding")) line.Insert(0, pick);
                else line.Add(pick);
                pick.EnableInClassList("holding", count > 2 && role == "defensive midfielder");
            }
        }
        return layout;
    }
}
