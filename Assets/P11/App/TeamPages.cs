// Squad selection, comparisons, team management and friendlies.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

static class SquadSelection
{
    internal static bool Tired(PlayerOut p) => p?.Condition != null && Fmt.Billionths(p.Condition) < .1;

    internal static HashSet<string> Starters(TeamOut team, TacticsDraft draft)
    {
        return draft.Dirty ? new HashSet<string>(draft.Slots.Values) : Saved(team);
    }

    internal static HashSet<string> Saved(TeamOut team)
    {
        var saved = team.Tactics?["players"] as JArray ?? new JArray();
        return new HashSet<string>(saved.Select(a => (string)a["player_id"]).Where(id => id != null));
    }
}

sealed class ReplacementDialog : AppDialog
{
    static string Rating(PlayerOut player, string id)
    {
        if (player.Abilities is not JObject data) return null;
        var raw = data[id] is JObject entry ? entry["value"] : data[id];
        double value = Fmt.Billionths(raw);
        return value >= 1 && value <= 100 ? PlayerPage.Ability(data, id).ToString() : null;
    }

    public ReplacementDialog(P11Rest api, List<PlayerOut> starters, List<PlayerOut> bench,
        Func<PlayerOut, string> targetRole, string formation, bool dirty, JToken kit, bool youth,
        Action<PlayerOut, PlayerOut> apply)
    {
        var box = SportsUI.Group("dialog", SportsUI.Group("dialog-head", Kit.Text("Compare players", "dialog-title"), ManagerGuide.Roles.Icon(),
            P11Icons.Action(P11Icons.Close, "Close dialog", Dismiss, "dialog-close")));
        box.AddToClassList("compare-dialog");
        var body = Kit.Scroll();
        body.AddToClassList("dialog-body");
        var actions = SportsUI.Group("dialog-actions", Kit.Button("Cancel", Dismiss, outline: true));
        box.Add(body);
        box.Add(actions);
        Add(box);
        string NameOf(PlayerOut p) => $"{p.FirstName} {p.LastName}".Trim();
        if (starters.Count == 0 || bench.Count == 0)
            body.Add(Kit.Text(starters.Count == 0 ? "Choose a starter on the pitch first." :
                "No fit replacements available on the bench.", "muted"));
        else
        {
            DropdownField Selector(string name, List<PlayerOut> players)
            {
                var choices = new List<string>();
                foreach (var p in players)
                {
                    string shirt = p.ShirtNumber.HasValue ? $"#{p.ShirtNumber} " : "";
                    string choice = $"{shirt}{NameOf(p)} · {SportsUI.Words(p.RoleId)}";
                    choices.Add(choices.Contains(choice) ? $"{choice} ({choices.Count + 1})" : choice);
                }
                var field = new DropdownField(choices, 0) { name = name };
                field.formatSelectedValueCallback = value =>
                {
                    int i = choices.IndexOf(value);
                    if (i < 0) return value;
                    var p = players[i];
                    return (p.ShirtNumber.HasValue ? $"#{p.ShirtNumber} " : "") +
                        (string.IsNullOrWhiteSpace(p.LastName) ? p.FirstName : p.LastName);
                };
                field.SetValueWithoutNotify(choices[0]);
                return field;
            }
            var starter = Selector("compare-starter", starters);
            var pick = Selector("compare-pick", bench);
            var context = Kit.Text("", "compare-slot");
            body.Add(context);
            body.Add(SportsUI.Group("compare-pair",
                SportsUI.Group("compare-column", Kit.Text("Starter", "muted"), starter),
                SportsUI.Group("compare-column", Kit.Text("Replacement", "muted"), pick)));
            Button Profile(string id, Func<PlayerOut> selected)
            {
                var button = new Button(() => MarketPlayer.Profile(api, selected().Id, NameOf(selected()))) { name = id };
                button.AddToClassList("compare-profile");
                return button;
            }
            var left = Profile("starter-profile", () => starters[starter.index]);
            var right = Profile("replacement-profile", () => bench[pick.index]);
            body.Add(SportsUI.Group("compare-pair", left, right));
            void Identity(Button button, PlayerOut p)
            {
                button.Clear();
                button.tooltip = $"View {NameOf(p)}";
                button.Add(TeamArt.Jersey(kit, youth, p.ShirtNumber?.ToString() ?? "–", p.RoleId == "goalkeeper"));
                var name = Kit.Text(NameOf(p), "compare-name");
                name.enableRichText = false;
                button.Add(SportsUI.Group("compare-column", name, Kit.Text(SportsUI.Words(p.RoleId), "muted")));
                button.Add(P11Icons.Of("next", 12));
            }
            var stats = SportsUI.Group("comparison");
            JObject config = null;
            // Do not block changing the lineup on the optional role configuration.
            async void LoadWeights()
            {
                try { config = await api.ConfigAbilities() as JObject; }
                catch (Exception) { return; }
                if (panel != null && config != null) Update();
            }
            body.Add(stats);
            void Update()
            {
                stats.Clear();
                var before = starters[starter.index];
                var after = bench[pick.index];
                string role = targetRole(before);
                context.text = $"{SportsUI.Words(role)} slot · {formation} · " + (dirty ? "Unsaved lineup" : "Saved lineup");
                Identity(left, before);
                Identity(right, after);
                void Row(string title, string a, string b)
                {
                    var row = SportsUI.Group("comparison-line", Kit.Text(a), Kit.Text(title, "muted"), Kit.Text(b));
                    if (int.TryParse(a.TrimEnd('%'), out int x) && int.TryParse(b.TrimEnd('%'), out int y) && x != y)
                        row[x > y ? 0 : 2].AddToClassList("compare-best");
                    foreach (var label in row.Query<Label>().ToList()) label.enableRichText = false;
                    stats.Add(row);
                }
                string Condition(PlayerOut p) => p.Condition == null ? "Unknown" : Fmt.Condition(Fmt.Billionths(p.Condition));
                Row("Condition", Condition(before), Condition(after));
                Row("Score", before.TotalScore?.ToString() ?? "–", after.TotalScore?.ToString() ?? "–");
                var weights = (config?["roles"] as JArray)?.OfType<JObject>()
                    .FirstOrDefault(r => (string)r["id"] == role)?["weights"] as JObject;
                var abilities = (config?["categories"] as JArray ?? new JArray()).OfType<JObject>()
                    .SelectMany(c => (c["abilities"] as JArray ?? new JArray()).OfType<JObject>())
                    .Where(a => !string.IsNullOrEmpty((string)a["id"])).ToList();
                var ids = abilities.Select(a => (string)a["id"]);
                if (abilities.Count == 0)
                    ids = new[] { before.Abilities, after.Abilities }.OfType<JObject>()
                        .SelectMany(data => data.Properties()).Select(p => p.Name);
                int Weight(string id) => weights?[id]?.Type == JTokenType.Integer ? (int)weights[id] : 0;
                var ratings = ids.Distinct().Select(id => (id, a: Rating(before, id), b: Rating(after, id)))
                    .Where(r => r.a != null || r.b != null)
                    .OrderByDescending(r => r.a != null && r.b != null)
                    .ThenByDescending(r => Weight(r.id)).Take(4).ToList();
                foreach (var (id, a, b) in ratings)
                {
                    var ability = abilities.FirstOrDefault(item => (string)item["id"] == id);
                    Row((string)ability?["name"] ?? SportsUI.Words(id), a ?? "–", b ?? "–");
                }
                if (ratings.Count == 0) stats.Add(Kit.Text("Ability ratings unavailable.", "muted"));
                var notes = new List<string>();
                if (SquadSelection.Tired(before)) notes.Add($"{before.LastName} needs rest.");
                if (!string.IsNullOrEmpty(role) && role != after.RoleId)
                    notes.Add($"{after.LastName} would play out of position at {SportsUI.Words(role)}.");
                else if (role != null) notes.Add($"{after.LastName} fits this slot.");
                var hint = Kit.Text(string.Join(" ", notes), "slot-hint");
                hint.enableRichText = false;
                stats.Add(hint);
            }
            starter.RegisterValueChangedCallback(_ => Update());
            pick.RegisterValueChangedCallback(_ => Update());
            Update();
            if (api != null && starters.Concat(bench).Any(p => p.Abilities is JObject))
                stats.RegisterCallbackOnce<AttachToPanelEvent>(_ => LoadWeights());
            body.Add(Kit.Text("Review the change on the pitch, then tap Save.", "muted"));
            actions.Add(Kit.Button("Use in draft", () =>
            {
                Dismiss();
                apply(starters[starter.index], bench[pick.index]);
            }));
        }
        Present();
    }
}

/// <summary>A Team: its Players, its tactics, its Matches and friendlies, Drills, as tabs.</summary>
public sealed class TeamPage : VisualElement, IReloads
{
    static readonly string[] TabNames = { "Players", "Tactics", "My matches", "Training" };
    internal bool IsMatches => tab == 2;
    internal bool Planning => tab == 3;
    internal bool ShowingRoster => tab == 0;
    internal string TeamId => teamId;
    internal TeamPage ForSection(int pane) => new TeamPage(app, teamId, pane, fromHome: fromHome, homeClub: homeClub);
    readonly PagePosition rosterPosition = new(), fixturePosition = new();
    bool showAllFixtures;
    string rosterSearch = "", rosterRole;
    int group, rosterSort;
    internal string Section => TabNames[tab];
    Action<int> selectPane;
    internal bool SwitchSection(int next)
    {
        if (selectPane == null) return false;
        selectPane(next);
        return true;
    }

    readonly P11App app;
    readonly P11Rest api;
    readonly string teamId;
    readonly Loaded<TeamOut> loaded;
    int tab;

    string comparePlayer;
    Action refreshRoster;
    string returnPlayer;
    int returnIndex;
    readonly bool fromHome;
    ClubOut homeClub;

    public TeamPage(P11App app, string teamId, int tab = 0, string returnPlayer = null, bool fromHome = false,
        int returnIndex = -1, ClubOut homeClub = null, string comparePlayer = null)
    {
        this.fromHome = fromHome;
        this.homeClub = homeClub;
        this.comparePlayer = comparePlayer;
        this.app = app;
        api = app.Session.Api;
        this.teamId = teamId;
        this.tab = tab;
        this.returnPlayer = returnPlayer;
        this.returnIndex = returnIndex;
        style.flexGrow = 1;
        loaded = new Loaded<TeamOut>(async () =>
        {
            var team = await api.GetTeam(teamId) ?? throw new InvalidOperationException("Could not load your team.");
            await app.CheckManagerClub(team.ClubId);
            return team;
        }, Build, "Loading your team…");
        Add(loaded);
    }

    async Task<(List<PlayerOut> players, JToken kit)> LoadRoster(TeamOut team)
    {
        var players = await api.TeamPlayers(teamId) ?? throw new InvalidOperationException("Could not load the squad.");
        JToken kit = null;
        if (!string.IsNullOrEmpty(team.ClubId))
        {
            // Home already received the kit. Always use the fresh team and player records.
            if (homeClub?.Id == team.ClubId) return (players, homeClub.Kit);
            try { kit = (await api.GetClub(team.ClubId))?.Kit; }
            catch (Exception e) { Debug.Log($"[p11] Kit unavailable for the lineup: {e.Message}"); }
        }
        return (players, kit);
    }

    public void Reload()
    {
        homeClub = null;
        loaded.Reload();
    }

    internal void ShowTactics() => SwitchSection(1);

    VisualElement Build(TeamOut team)
    {
        var page = new VisualElement { style = { flexGrow = 1 } };
        var title = Kit.Text("", "page-title");
        title.tooltip = team.Name;
        var head = SportsUI.Group("team-heading",
            fromHome ? Kit.Link("‹  Home", () => app.Open("/clubs")) :
                Kit.Link("‹  Club", () => app.Open($"/clubs/{team.ClubId}")),
            title);
        var play = AppFrame.MatchPlay();
        var refresh = P11Icons.Action(P11Icons.Refresh, "Refresh", () => Reload());
        head.Add(refresh);
        var saveSlot = SportsUI.Group("save-slot");
        head.Add(saveSlot);
        var toolbar = SportsUI.Group("team-toolbar", head);
        page.Add(toolbar);
        toolbar.RegisterCallback<GeometryChangedEvent>(e =>
        {
            toolbar.EnableInClassList("inline-tools", e.newRect.width >= 470);
            toolbar.EnableInClassList("tight-tools", e.newRect.width < 550);
        });
        var tabs = SportsUI.Group("tabs");
        var games = app.MatchTabs(8);
        var buttons = new Button[TabNames.Length];
        var body = new VisualElement { style = { flexGrow = 1, flexBasis = 0, minHeight = 0 } };
        var draft = app.DraftFor(teamId);
        // A service failure belongs to the tab that needs it. Roster and lineup share one request.
        Task<(List<PlayerOut> players, JToken kit)> roster = null;
        Task<(List<PlayerOut> players, JToken kit)> Roster()
        {
            if (roster == null || roster.IsFaulted || roster.IsCanceled) roster = LoadRoster(team);
            return roster;
        }
        var panes = new VisualElement[TabNames.Length];
        DrillPanel planner = null;
        TrainingPage training = null;
        refreshRoster = null;
        var progress = app.ProgressFor(team.Id);
        TacticsEditor pitch = null;
        VisualElement squadList = null;
        void Reviewed()
        {
            if (tab == 0 && squadList?.panel != null) progress.Mark(ManagerStep.Squad);
            if (tab == 1 && pitch?.panel != null && pitch.ReadyEleven) progress.Mark(ManagerStep.Lineup);
        }
        void LineupSaved()
        {
            Reviewed();
            planner?.UseLineup(team.Tactics?["players"] as JArray);
            training?.RefreshLineup();
            refreshRoster?.Invoke();
        }
        void CompareWhenReady(TacticsEditor editor)
        {
            if (comparePlayer == null || tab != 1 || editor.panel == null || !page.Contains(editor)) return;
            var id = comparePlayer;
            comparePlayer = null;
            editor.Compare(id);
        }
        VisualElement Editor(List<PlayerOut> players, JToken config, JToken kit)
        {
            var editor = new TacticsEditor(api, team, players, config, LineupSaved, kit, saveSlot, draft);
            pitch = editor;
            editor.RegisterCallback<AttachToPanelEvent>(_ => Reviewed());
            editor.schedule.Execute(() => CompareWhenReady(editor));
            return editor;
        }
        VisualElement Pane(int i) => i switch
        {
            0 => new Loaded<(List<PlayerOut> players, JToken kit)>(Roster,
                d =>
                {
                    var rosterView = Players(team, d.players, d.kit);
                    if (d.players.Count > 0) squadList = rosterView;
                    rosterView.RegisterCallback<AttachToPanelEvent>(_ => Reviewed());
                    return rosterView;
                }, "Loading players…"),
            1 => new Loaded<(List<PlayerOut> players, JToken kit, JToken config)>(async () =>
            {
                var squad = await Roster();
                var config = await api.ConfigTactics() ?? throw new InvalidOperationException("Could not load tactics.");
                return (squad.players, squad.kit, config);
            }, d => Editor(d.players, d.config, d.kit), "Loading tactics…"),
            2 => new Loaded<List<MatchOut>>(async () => await api.Fixtures(teamId, 30) ??
                throw new InvalidOperationException("Could not load fixtures."), f => Matches(team, f), "Loading matches…"),
            _ => training = new TrainingPage(app.TrainingFor(team.Id), start =>
                new Loaded<(List<PlayerOut> players, JToken kit)>(Roster,
                    d => planner = new DrillPanel(api, team.Id, d.players, team.Tactics?["players"] as JArray, start,
                        homeClub?.Name ?? team.Name, draft, () => Show(1)), "Loading drill…"),
                () => new Loaded<(List<PlayerOut> players, JToken kit)>(Roster,
                    d =>
                    {
                        var label = Kit.Text(DrillPanel.SavedSummary(d.players, SquadSelection.Saved(team)), "drill-guide");
                        label.enableRichText = false;
                        return label;
                    },
                    "Checking starters…", "Starter fitness unavailable."),
                () => Show(1), p => MarketPlayer.Profile(api, p.Id, p.Name))
        };

        // Preserve the pitch, scrolled roster and drill choices across tabs. Fixtures refresh on each visit.
        void Show(int i)
        {
            if (tab == i && panes[i] != null) return;
            tab = i;
            title.text = IsMatches ? "MATCHES" : "SQUAD";
            tabs.style.display = IsMatches ? DisplayStyle.None : DisplayStyle.Flex;
            games.style.display = IsMatches ? DisplayStyle.Flex : DisplayStyle.None;
            if (IsMatches) head.Insert(head.IndexOf(refresh), play);
            else if (play.parent != null) play.RemoveFromHierarchy();
            for (int k = 0; k < panes.Length; k++)
            {
                buttons[k]?.EnableInClassList("on", k == i);
                if (panes[k] != null) panes[k].style.display = k == i ? DisplayStyle.Flex : DisplayStyle.None;
            }
            saveSlot.style.display = i == 1 ? DisplayStyle.Flex : DisplayStyle.None;
            if (i == 2 && panes[i] != null)
            {
                panes[i].RemoveFromHierarchy();
                panes[i] = null;
            }
            if (i != 1) comparePlayer = null;
            if (panes[i] == null) body.Add(panes[i] = Pane(i));
            else if (i == 1 && panes[i].Q<TacticsEditor>() is TacticsEditor editor) CompareWhenReady(editor);
            else if (i == 0) refreshRoster?.Invoke();
            else if (i == 3) planner?.RefreshDraft();
            Reviewed();
        }
        for (int i = 0; i < TabNames.Length; i++)
        {
            int at = i;
            if (i != 2) tabs.Add(buttons[i] = Kit.Tab(TabNames[i], () => Show(at)));
        }
        selectPane = Show;
        toolbar.Add(tabs);
        toolbar.Add(games);
        page.Add(body);
        Show(tab);
        return page;
    }

    /// <summary>The warning at the top of a Team's pages while its fit Players are low (P11 ADR-0396); null otherwise.</summary>
    static VisualElement FitWarning(TeamOut team)
    {
        if (!team.Fit.HasValue) return null;
        var w = P11.Protocol.Fitness.Warning(team.Name, team.Fit.Value, team.Squad ?? 0);
        if (w == null) return null;
        var box = Kit.Text(w, "fit-warning");
        box.name = "fit-warning";
        if ((team.Fit ?? 0) < P11.Protocol.Fitness.FieldNeeds) box.AddToClassList("fit-short");
        return box;
    }

    VisualElement Players(TeamOut team, List<PlayerOut> players, JToken clubKit)
    {
        var list = rosterPosition.Page();
        if (FitWarning(team) is VisualElement warn) list.Add(warn);
        var search = new TextField { name = "roster-search", value = rosterSearch };
        search.textEdition.placeholder = "Name, shirt number or role";
        search.AddToClassList("search");
        var roles = players.Select(p => SportsUI.Words(p.RoleId)).Distinct().OrderBy(r => r).ToList();
        roles.Insert(0, "All roles");
        var role = new DropdownField(roles, Math.Max(0, roles.IndexOf(rosterRole))) { name = "roster-role", tooltip = "Filter by role" };
        var order = new DropdownField(new List<string> { "Squad order", "Lowest condition", "Highest condition",
            "Highest score", "Lowest score" }, rosterSort) { name = "roster-sort", tooltip = "Sort players" };
        var filters = SportsUI.Group("tabs");
        var empty = Kit.Text("No players match these filters.", "empty");
        var grid = SportsUI.Group("roster");
        var draft = app.DraftFor(team.Id);
        var rows = new List<(VisualElement line, Button row, Label status, Button compare)>();
        var tools = SportsUI.Group("roster-tools", search, SportsUI.Group("roster-select", role, order));
        tools.RegisterCallback<GeometryChangedEvent>(e => tools.EnableInClassList("vertical-tools", e.newRect.width < 630));
        void Compare(string id)
        {
            comparePlayer = id;
            SwitchSection(1);
        }
        string injured = null;
        var warning = Kit.Link("", () => Compare(injured));
        warning.name = "roster-compare";
        warning.enableRichText = false;
        list.Add(warning);
        list.Add(tools);
        list.Add(filters);
        void Filter()
        {
            rosterSearch = search.value;
            rosterRole = role.value;
            rosterSort = order.index;
            var term = rosterSearch?.Trim() ?? "";
            var xi = SquadSelection.Starters(team, draft);
            var tired = players.Where(p => xi.Contains(p.Id) && SquadSelection.Tired(p))
                .OrderBy(p => Fmt.Billionths(p.Condition)).FirstOrDefault();
            injured = tired?.Id;
            warning.text = tired == null ? "" : $"{tired.LastName} needs rest · Compare  ›";
            warning.style.display = tired != null && !draft.Saving ? DisplayStyle.Flex : DisplayStyle.None;
            int visible = 0;
            IEnumerable<int> indices = Enumerable.Range(0, players.Count);
            double Fitness(int i) => Fmt.Billionths(players[i].Condition);
            indices = order.index switch
            {
                1 => indices.OrderBy(i => players[i].Condition == null).ThenBy(Fitness),
                2 => indices.OrderBy(i => players[i].Condition == null).ThenByDescending(Fitness),
                3 => indices.OrderByDescending(i => players[i].TotalScore),
                4 => indices.OrderBy(i => players[i].TotalScore == null).ThenBy(i => players[i].TotalScore),
                _ => indices
            };
            int rowIndex = 1;
            foreach (int i in indices)
            {
                var p = players[i];
                bool starter = xi.Contains(p.Id);
                var item = rows[i];
                item.status.text = (draft.Dirty ? "Draft · " : "") + (starter ? "Starter" : "Bench");
                item.status.EnableInClassList("starter", starter);
                bool canReplace = starter || (p.Condition != null && !SquadSelection.Tired(p));
                item.compare.SetEnabled(xi.Count > 0 && !draft.Saving && canReplace);
                item.compare.tooltip = canReplace ? $"Compare {p.FirstName} {p.LastName}" :
                    "A replacement needs at least 10% condition.";
                string detail = $"{p.FirstName} {p.LastName} {SportsUI.Words(p.RoleId)} #{p.ShirtNumber}";
                bool show = (group == 0 || group == 1 && starter || group == 2 && !starter || group == 3 && SquadSelection.Tired(p))
                    && (role.index == 0 || role.value == SportsUI.Words(p.RoleId))
                    && detail.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
                item.line.style.display = item.row.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (show) visible++;
                if (grid[rowIndex] != item.line) grid.Insert(rowIndex, item.line);
                rowIndex++;
            }
            empty.style.display = visible == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
        foreach (var label in new[] { "All", "Starters", "Bench", "Rest" })
        {
            int at = filters.childCount;
            var chip = Kit.Tab(label, () =>
            {
                group = group == at ? 0 : at;
                for (int j = 0; j < filters.childCount; j++) filters[j].EnableInClassList("on", group == j);
                Filter();
            });
            chip.name = "roster-" + label.ToLowerInvariant();
            chip.EnableInClassList("on", at == group);
            filters.Add(chip);
        }
        filters.Add(ManagerGuide.Starters.Icon());
        search.RegisterValueChangedCallback(_ => Filter());
        role.RegisterValueChangedCallback(_ => Filter());
        order.RegisterValueChangedCallback(_ => Filter());
        refreshRoster = Filter;
        var columns = SportsUI.Group("squad-labels");
        foreach (var title in new[] { "#", "PLAYER", "ROLE", "AGE", "HEIGHT", "CONDITION", "XP", "SCORE" })
            columns.Add(Kit.Text(title, "col-" + title.ToLowerInvariant().Replace("#", "shirt")));
        grid.Add(columns);
        grid.RegisterCallback<GeometryChangedEvent>(e =>
        {
            float width = e.newRect.width;
            grid.EnableInClassList("table-roster", width >= 1100);
            grid.EnableInClassList("wide-cards", width >= 530 && width < 1100);
            grid.EnableInClassList("stacked-cards", width < 530);
        });
        Button restore = null;
        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            int position = i;
            string id = p.Id;
            var row = new Button(() => app.ShowPage(AppFrame.IndexOf("clubs"), new PlayerPage(app, id, fromHome, position)));
            row.AddToClassList("squad-card");
            var bio = SportsUI.Group("squad-bio", Kit.Text($"{p.FirstName} {p.LastName}", "player-name"),
                SportsUI.Group("nationality", TeamFlag.Of(p.Nationality, null),
                    Countries.Caption(api, p.Nationality, "squad-detail")));
            row.Add(Kit.Text("#" + p.ShirtNumber, "col-shirt"));
            var portrait = new FacePortrait(p.Face, 48, clubKit, p.RoleId == "goalkeeper", team.Kind == "youth");
            portrait.AddToClassList("roster-face");
            var jersey = TeamArt.Jersey(clubKit, team.Kind == "youth", p.ShirtNumber?.ToString() ?? "–", p.RoleId == "goalkeeper");
            row.Add(SportsUI.Group("col-player", portrait, jersey, bio));
            var data = SportsUI.Group("squad-data");
            row.Add(data);
            data.Add(SportsUI.Group("squad-line", Kit.Text("#" + p.ShirtNumber, "shirt-id"),
                Kit.Position(p.RoleId, "col-role"), Kit.Text(Fmt.Years(p.Age ?? 0), "col-age"),
                Kit.Text($"{p.HeightCm} cm", "col-height")));
            double condition = Fmt.Billionths(p.Condition);
            data.Add(SportsUI.Group("squad-bottom", SportsUI.Group("col-condition", Kit.Text("Condition", "metric-label"),
                SportsUI.Meter((float)condition), Kit.Text(Fmt.Condition(condition), "squad-detail")),
                Kit.Text($"XP  {p.XpTotal:N0}", "col-xp")));
            row.Add(SportsUI.Group("col-score", SportsUI.Metric("Score", p.TotalScore?.ToString() ?? "–"), P11Icons.Of("next", 16)));
            var status = Kit.Text("", "xi-status");
            bio.Add(SportsUI.Group("roster-state", Kit.Position(p.RoleId, "row-role"), status));
            var stat = Kit.Text(p.Condition == null ? "–" : Fmt.Condition(condition), "row-fitness");
            stat.EnableInClassList("needs-rest", SquadSelection.Tired(p));
            row.Add(stat);
            var compare = Kit.Link("Compare", () => Compare(id));
            compare.name = "compare-" + id;
            var line = SportsUI.Group("roster-row", row, compare);
            rows.Add((line, row, status, compare));
            grid.Add(line);
            if (id == returnPlayer || i == Math.Min(returnIndex, players.Count - 1)) restore = row;
        }

        list.Add(grid);
        list.Add(empty);
        Filter();
        returnPlayer = null;
        returnIndex = -1;
        if (restore != null)
        {
            // Resolve the row after the fresh roster has loaded and its width-dependent layout has settled.
            void Reveal(GeometryChangedEvent e)
            {
                if (e.newRect.height <= 0) return;
                grid.UnregisterCallback<GeometryChangedEvent>(Reveal);
                grid.schedule.Execute(() =>
                {
                    if (AppDialog.Host?.childCount != 0 || restore.panel == null || tab != 0 ||
                        restore.focusController?.focusedElement != null) return;
                    restore.Focus();
                    list.ScrollTo(restore);
                });
            }
            grid.RegisterCallback<GeometryChangedEvent>(Reveal);
        }
        return list;
    }

    VisualElement Matches(TeamOut team, List<MatchOut> fixtures)
    {
        app.ProgressFor(team.Id).Observe(fixtures, team.Id);
        var page = fixturePosition.Page();
        if (FitWarning(team) is VisualElement warn) page.Add(warn);
        // no price in a heading: the Pay dialog shows it (P11 todo 1.5.76)
        DateTimeOffset Time(MatchOut m) => Fmt.ServerTime(m.KickoffAt, out var time) ? time : DateTimeOffset.MinValue;
        var live = fixtures.Where(m => m.Status == "live").ToList();
        var matches = SportsUI.Group("team-matches");
        var results = SportsUI.Group("team-results");
        page.AddToClassList("matches-page");
        page.Add(matches);
        foreach (var m in live)
        {
            string id = m.Id;
            var featured = SportsUI.Group("live-fixture", new FootballArt(false));
            featured.Add(Kit.Text($"● LIVE   {m.Kind?.ToUpperInvariant()}{(m.Round == null ? "" : $"  ·  ROUND {m.Round}")}", "live-kind"));
            void Side(string country, string sideId, string name, string design, string score)
            {
                featured.Add(SportsUI.Group("live-side", TeamFlag.Club(sideId, name, country, design),
                    Kit.Text(name?.ToUpperInvariant(), "live-name"), Kit.Text(score, "live-goals")));
            }
            Side(m.HomeCountry, m.HomeTeamId, m.HomeName, m.HomeFlag?.ToString(), $"{m.HomeGoals}");
            Side(m.AwayCountry, m.AwayTeamId, m.AwayName, m.AwayFlag?.ToString(), $"{m.AwayGoals}");
            var watchButton = Kit.Busy("Watch live", () => app.OpenMatchById(id));
            featured.Add(SportsUI.Group("live-footer", watchButton, Kit.Text(Fmt.LocalTime(m.KickoffAt) +
                (m.Derby == true ? " · derby" : ""), "live-time")));
            matches.Add(featured);
        }
        var upcoming = fixtures.Where(m => m.Status == "scheduled").OrderBy(Time).ToList();
        var history = fixtures.Where(m => m.Status != "live" && m.Status != "scheduled" &&
            !P11.Protocol.Invitations.IsOpen(m)).OrderByDescending(Time).ToList();
        var heading = SportsUI.Group("agenda-heading", Kit.Heading("Upcoming"));
        var agenda = SportsUI.Group("team-agenda", heading);
        if (upcoming.Count > 2)
        {
            var toggle = Kit.Link("", null);
            toggle.name = "toggle-upcoming";
            void Render()
            {
                toggle.text = showAllFixtures ? "Show next 2" : $"Show all {upcoming.Count}";
                agenda.EnableInClassList("collapsed", !showAllFixtures);
            }
            toggle.clicked += () => { showAllFixtures = !showAllFixtures; Render(); };
            heading.Add(toggle);
            Render();
        }
        if (upcoming.Count == 0) agenda.Add(Kit.Text("No upcoming fixtures.", "muted"));
        var invitations = P11.Protocol.Invitations.Open(fixtures, team.Id);
        var count = invitations.Count;
        int replies = invitations.Count(m => InvitationsPage.NeedsReply(m, team.Id));
        page.RegisterCallbackOnce<AttachToPanelEvent>(_ => app.InvitationCount(replies));
        var arrange = Kit.Link(count == 0 ? "Arrange a friendly  ›" : $"Friendlies · {count} open  ›",
            () => app.Open("/invitations"));
        arrange.name = "arrange-friendly";
        var schedule = SportsUI.Group("team-schedule", agenda, arrange);
        results.Add(Kit.Heading("Results", ManagerGuide.Watching.Icon()));
        if (history.Count == 0) results.Add(Kit.Text("No results yet.", "muted"));
        page.Add(SportsUI.Split(schedule, results, 52, 850));
        foreach (var m in upcoming.Concat(history))
        {
            var row = new VisualElement();
            row.AddToClassList("match-row");
            var text = SportsUI.Group("fixture-copy");
            var home = TeamFlag.Club(m.HomeTeamId, m.HomeName, m.HomeCountry, m.HomeFlag?.ToString());
            var away = TeamFlag.Club(m.AwayTeamId, m.AwayName, m.AwayCountry, m.AwayFlag?.ToString());
            foreach (var f in new[] { home, away }) { f.style.width = 22; f.style.height = 22; }
            bool friendly = P11.Protocol.Friendlies.BetweenClubs(m);
            var pair = SportsUI.Group("fixture-pair",
                SportsUI.Group("fixture-team", home, Kit.Text(m.HomeName, "player-name"), Kit.Text(m.Status == "scheduled" ? "" : $"{m.HomeGoals}", "numeric")),
                SportsUI.Group("fixture-team", away, Kit.Text(m.AwayName, "player-name"), Kit.Text(m.Status == "scheduled" ? "" : $"{m.AwayGoals}", "numeric")));
            var when = Kit.Text(friendly ? "FRIENDLY\n" + Fmt.LocalTime(m.KickoffAt) :
                $"{m.Kind?.ToUpperInvariant()}{(m.Round == null ? "" : $"  ·  R{m.Round}")}\n{Fmt.LocalTime(m.KickoffAt)}", "fixture-when");
            var status = Kit.Text(friendly ? P11.Protocol.Friendlies.State(m, team.Id)
                : $"{m.Status}{P11.Protocol.Fitness.ForfeitNote(m)}{(m.Derby == true ? ", derby" : "")}", "muted");
            text.Add(SportsUI.Group("fixture-info", when, status));
            text.Add(pair);
            row.Add(text);
            if (m.Status == "finished" && string.IsNullOrEmpty(m.ForfeitedBy))
                row.Add(Kit.Busy("Replay", () => app.OpenMatchById(m.Id), outline: true));
            // The Invitations section already owns the actions for open invitations.
            if (friendly && !P11.Protocol.Invitations.IsOpen(m))
                FriendlyActions(api, Reload, row, m, team.Id, team.ClubId);
            if (m.Status == "scheduled")
            {
                if (m == upcoming[0]) row.Add(Kit.Button("Tactics", () =>
                {
                    app.ShowPage(7, ForSection(1));
                }));
                row.EnableInClassList("later-fixture", upcoming.Count > 2 && m != upcoming[0] && m != upcoming[1]);
                agenda.Add(row);
            }
            else results.Add(row);
        }
        return page;
    }

    /// <summary>The kick-off's fields (P11 todo 1.5.63): as soon as both confirm, or a typed local time; and their reading
    /// (a bad request's error for a time not in the future).</summary>
    internal static (Toggle asap, TextField at, Func<(string, bool)> read) KickoffFields()
    {
        // the box on the left of its text, on its line (P11 todo 1.5.75)
        var asap = new Toggle { text = "As soon as both confirm" };
        asap.AddToClassList("form-field");
        var at = Kit.Field("Kick-off (YYYY-MM-DD HH:MM, your time)");
        asap.RegisterValueChangedCallback(e => at.style.display = e.newValue ? DisplayStyle.None : DisplayStyle.Flex);
        (string, bool) Read()
        {
            if (asap.value) return (null, true);
            var k = P11.Protocol.Friendlies.KickoffOf(at.value, DateTime.Now)
                ?? throw new FieldError(at, "Enter a future kick-off time.");
            return (k, false);
        }
        return (asap, at, Read);
    }

    /// <summary>The Jev switch of the User's own side, in the invitation, the acceptance and the Match's settings (P11
    /// ADR-0470); no charge of its own, open to every User (P11 ADR-0471).</summary>
    internal static (Toggle on, Label about) JevField(bool on)
    {
        var jev = new Toggle { name = "friendly-jev", text = "Use external decision model", value = on };
        jev.AddToClassList("form-field");
        return (jev, Kit.Text("Use an external decision model for your side in this friendly. It can read player instructions. There’s no extra Token charge.", "muted"));
    }

    /// <summary>The actions this Team's side has on a friendly between Clubs (P11 todo 1.5.63, ADR-0377): accept or decline
    /// an invitation; confirm (the invitee's first confirmation paying its 60 in the payment dialog); change the kick-off;
    /// withdraw (each asked first).</summary>
    public static void FriendlyActions(P11Rest api, Action reload, VisualElement row, MatchOut m, string teamId, string clubId)
    {
        string id = m.Id;
        bool home = m.HomeTeamId == teamId;
        bool mine = home ? m.HomeConfirmed == true : m.AwayConfirmed == true;
        Action Completed(string name) => () =>
        {
            AppAnalytics.For(api)?.Track(name);
            reload?.Invoke();
        };
        async void Asked(string question, string detail, Func<Task<object>> call, string done, string name)
        {
            if (await ConfirmDialog.Ask(question, detail)) await Act.Run(api, call, done, Completed(name));
        }
        bool withJev = P11.Protocol.Friendlies.JevOf(m, teamId);
        async Task SetJev(bool on)
        {
            if (on == withJev) return;
            await api.SetFriendlyJev(id, new JevIn { TeamId = teamId, On = on });
            AppAnalytics.For(api)?.Track(on ? "Jev:Enabled" : "Jev:Disabled");
        }
        if (m.Status == "invited" && !home)
        {
            row.Add(Kit.Button("Accept", () =>
            {
                var (jev, about) = JevField(withJev);
                FormDialog.Show($"Accept the friendly against {m.HomeName}", new VisualElement[]
                {
                    Kit.Text("No charge to accept. Review your club’s fee when you confirm.", "wrap"),
                    Kit.Text($"Kick-off {P11.Protocol.Friendlies.KickoffWords(m.Asap == true, m.KickoffAt)}."), jev, about,
                }, "Accept", async () =>
                {
                    // the setting first: refused, nothing is accepted
                    await SetJev(jev.value);
                    return await api.AcceptFriendly(id);
                }, api, Completed("Friendly:InvitationAccepted"));
            }));
            var decline = Kit.Button("Decline", () => Asked("Decline this friendly?", "The inviter gets its Tokens back.",
                async () => await api.DeclineFriendly(id), "Invitation declined", "Friendly:InvitationRejected"), outline: true);
            decline.AddToClassList("destructive");
            row.Add(decline);
        }
        if (m.Status == "accepted" && !mine)
            row.Add(Kit.Button("Confirm", () =>
            {
                if (!home && m.AwayPaid != true)
                {
                    var dialog = PaymentDialog.Show($"Confirm the friendly against {m.HomeName}", null, null,
                        async () => await api.ConfirmFriendly(id), api, Completed("Friendly:Confirmed"));
                    dialog.ReviewContext = () => $"{m.AwayName} vs {m.HomeName}\nKick-off {P11.Protocol.Friendlies.KickoffWords(m.Asap == true, m.KickoffAt)}.\nYour club pays for your side.";
                    FriendlyDialogs.Quote(dialog, api, $"Your side of the friendly against {m.HomeName}", clubId);
                }
                else
                    Asked("Confirm this friendly?", $"No further charge. Kick-off {P11.Protocol.Friendlies.KickoffWords(m.Asap == true, m.KickoffAt)}.",
                        async () => await api.ConfirmFriendly(id), "Friendly confirmed", "Friendly:Confirmed");
            }));
        bool open = m.Status == "invited" || m.Status == "accepted" || m.Status == "scheduled";
        if (open && !(m.Status == "invited" && !home))
        {
            row.Add(Kit.Button("Change kick-off", () =>
            {
                var (asap, at, read) = KickoffFields();
                FormDialog.Show("Change the kick-off", new VisualElement[] { Kit.Text("Both sides confirm again."), asap, at }, "Change", async () =>
                {
                    var (kickoff, soon) = read();
                    return await api.ChangeFriendlyKickoff(id, new KickoffIn { KickoffAt = kickoff, Asap = soon });
                }, api, reload);
            }, outline: true));
            row.Add(Kit.Button(withJev ? "Match settings (external)" : "Match settings", () =>
            {
                var (jev, about) = JevField(withJev);
                FormDialog.Show("Match settings", new VisualElement[]
                    { Kit.Text("For your side only, until the kick-off. Nobody confirms again."), jev, about }, "Save", async () =>
                {
                    await SetJev(jev.value);
                    return null;
                }, api, reload);
            }, outline: true));
            row.Add(Kit.Button("Withdraw", () => Asked("Withdraw from this friendly?",
                "You lose any fee you paid. The other side gets its payment back.", async () => await api.WithdrawFriendly(id), "Withdrawn", "Friendly:Withdrawn"), outline: true));
        }
    }
}
