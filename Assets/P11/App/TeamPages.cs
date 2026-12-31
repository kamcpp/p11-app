// A Team's page and a Player's page (step 1.6.5b3), as the web's (webapp/lib/src/clubs_screen.dart, drill_screen.dart,
// player_view.dart): the Players, the tactics (ADR-0209), the Matches and friendlies (a live one in the Stadium
// Viewer, never the web's player), the Drill (ADR-0028, ADR-0210); a Player's Abilities, Condition, XP, its portrait
// and its radar, moving it, releasing it, listing it. Every wait shown, every outcome a notification.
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
        var box = SportsUI.Group("dialog", SportsUI.Group("dialog-head", Kit.Text("Compare players", "dialog-title"),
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
        void LineupSaved()
        {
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
            editor.schedule.Execute(() => CompareWhenReady(editor));
            return editor;
        }
        VisualElement Pane(int i) => i switch
        {
            0 => new Loaded<(List<PlayerOut> players, JToken kit)>(Roster,
                d => Players(team, d.players, d.kit), "Loading players…"),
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
            var stat = Kit.Text(p.Condition == null ? "–" : Fmt.Pct(condition), "row-fitness");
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
        results.Add(Kit.Heading("Results"));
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
        var jev = new Toggle { name = "friendly-jev", text = "Play with Jev", value = on };
        jev.AddToClassList("form-field");
        return (jev, Kit.Text("Jev makes decisions for your players during this friendly. This only affects your side and costs no extra Tokens.", "muted"));
    }

    /// <summary>The actions this Team's side has on a friendly between Clubs (P11 todo 1.5.63, ADR-0377): accept or decline
    /// an invitation; confirm (the invitee's first confirmation paying its 60 in the payment dialog); change the kick-off;
    /// withdraw (each asked first).</summary>
    public static void FriendlyActions(P11Rest api, Action reload, VisualElement row, MatchOut m, string teamId, string clubId)
    {
        string id = m.Id;
        bool home = m.HomeTeamId == teamId;
        bool mine = home ? m.HomeConfirmed == true : m.AwayConfirmed == true;
        async void Asked(string question, string detail, Func<Task<object>> call, string done)
        {
            if (await ConfirmDialog.Ask(question, detail)) await Act.Run(api, call, done, reload);
        }
        bool withJev = P11.Protocol.Friendlies.JevOf(m, teamId);
        async Task SetJev(bool on)
        {
            if (on != withJev) await api.SetFriendlyJev(id, new JevIn { TeamId = teamId, On = on });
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
                }, api, reload);
            }));
            var decline = Kit.Button("Decline", () => Asked("Decline this friendly?", "The inviter gets its Tokens back.",
                async () => await api.DeclineFriendly(id), "Invitation declined"), outline: true);
            decline.AddToClassList("destructive");
            row.Add(decline);
        }
        if (m.Status == "accepted" && !mine)
            row.Add(Kit.Button("Confirm", () =>
            {
                if (!home && m.AwayPaid != true)
                {
                    var dialog = PaymentDialog.Show($"Confirm the friendly against {m.HomeName}", null, null,
                        async () => await api.ConfirmFriendly(id), api, reload);
                    dialog.ReviewContext = () => $"{m.AwayName} vs {m.HomeName}\nKick-off {P11.Protocol.Friendlies.KickoffWords(m.Asap == true, m.KickoffAt)}.\nYour club pays for your side.";
                    FriendlyDialogs.Quote(dialog, api, $"Your side of the friendly against {m.HomeName}", clubId);
                }
                else
                    Asked("Confirm this friendly?", $"No further charge. Kick-off {P11.Protocol.Friendlies.KickoffWords(m.Asap == true, m.KickoffAt)}.",
                        async () => await api.ConfirmFriendly(id), "Friendly confirmed");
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
            row.Add(Kit.Button(withJev ? "Match settings (Jev on)" : "Match settings", () =>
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
                "You get nothing back; the other side gets all its Tokens back.", async () => await api.WithdrawFriendly(id), "Withdrawn"), outline: true));
        }
    }
}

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
            Kit.Text(SportsUI.Words(role), "dialog-title"),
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
        var restore = Kit.BeginWorking(save, "Saving…");
        draft.BeginSave();
        TeamOut result = null;
        try { result = await Act.Run(api, () => api.SetTactics(team.Id, payload), "Tactics saved"); }
        finally { restore(); draft.EndSave(result != null ? payload : null); }
        if (result != null)
        {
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
        state = SportsUI.Group("tactic-state", message, discard);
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
            if (k == "formation") selector = line; else settings.Add(line);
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
        var heading = Kit.Heading($"Players ({chosen.Count})");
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
        var reward = Kit.Text("Players earn XP. Meet the objective to earn Tokens for your club.", "drill-guide");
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
            SportsUI.Group("drill-head", Kit.Heading("Plan a drill"), duration), reward);
        var options = SportsUI.Group("drill-options", plan, Kit.Heading("All drills"));
        page.Add(SportsUI.Split(options, participants, 50, 530));
        var run = Kit.Busy("Run the drill", Start);
        var selection = Kit.Text("Choose a purpose", "player-name");
        int eligibleCount = players.Count(Fit);
        var count = Kit.Text("", "muted");
        var purposes = SportsUI.Group("purposes");
        var drills = (config?["purposes"] as JArray ?? new JArray()).OfType<JObject>()
            .Where(d => !string.IsNullOrEmpty((string)d["id"]) && !string.IsNullOrEmpty((string)d["name"])).ToList();
        var names = drills.Select(d => (string)d["name"]).ToList();
        var picker = new DropdownField(names, -1) { name = "drill-purpose", tooltip = "Choose a purpose" };
        picker.formatSelectedValueCallback = v => string.IsNullOrEmpty(v) ? "Choose a purpose" : v;
        picker.SetEnabled(drills.Count > 0);
        plan.Add(Kit.Text("Purpose", "muted"));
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
        void Choose(int index)
        {
            if (index < 0 || index >= drills.Count) return;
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
        if (purpose != null) Choose(drills.FindIndex(d => (string)d["id"] == purpose));
        SportsUI.Columns(purposes, 2, 255, gap: 5);
        options.Add(purposes);
        void UpdateSelection()
        {
            heading.Q<Label>().text = $"Players ({chosen.Count})";
            string group = customGroup ? (chosen.Count == eligibleCount ? "All fit" : "Custom") :
                hasLineup ? "Starters" : "First fit";
            count.text = chosen.Count == 0 ? "Choose players" : $"{group} · {chosen.Count} of {eligibleCount} fit";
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
        var footer = SportsUI.Group("run-footer", SportsUI.Group("drill-text", selection, count), run);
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

/// <summary>A Player: Abilities, Condition, XP; moving between the Club's Teams, releasing, listing on the market.</summary>
public sealed class PlayerPage : VisualElement, IReloads
{
    internal static readonly Color[] CategoryColors =
    {
        new Color32(0x76, 0xE2, 0xD5, 0xFF), new Color32(0xCA, 0xA8, 0xFF, 0xFF), new Color32(0xFF, 0xCB, 0x82, 0xFF),
        new Color32(0x9E, 0xC6, 0xFF, 0xFF), new Color32(0x26, 0xC6, 0xDA, 0xFF),
    };

    readonly P11App app;
    readonly P11Rest api;
    readonly PagePosition position = new();
    readonly string playerId;
    readonly int rosterIndex;
    readonly bool fromHome;
    readonly Loaded<(PlayerOut p, ClubOut club, JToken config)> loaded;

    public PlayerPage(P11App app, string playerId, bool fromHome = false, int rosterIndex = 0)
    {
        this.rosterIndex = rosterIndex;
        this.fromHome = fromHome;
        this.app = app;
        api = app.Session.Api;
        this.playerId = playerId;
        style.flexGrow = 1;
        loaded = new Loaded<(PlayerOut, ClubOut, JToken)>(Load, Build, "Loading the Player…");
        Add(loaded);
    }

    async Task<(PlayerOut, ClubOut, JToken)> Load()
    {
        var p = await api.GetPlayer(playerId);
        var club = p.ClubId == null ? null : await api.GetClub(p.ClubId);
        if (club?.Mine == true) await app.CheckManagerClub(p.ClubId);
        return (p, club, await api.ConfigAbilities());
    }

    public void Reload() => loaded.Reload();

    internal static int Ability(JToken abilities, string id)
    {
        var v = abilities?[id];
        // a string of billionths (P11 ADR-0367), shown whole, rounded down (kam: "Whole number, as now")
        return (int)Math.Floor(Fmt.Billionths(v is JObject o ? o["value"] : v));
    }

    VisualElement Build((PlayerOut p, ClubOut club, JToken config) d)
    {
        var p = d.p;
        var page = position.Page();
        var head = SportsUI.Group("team-heading");
        if (p.TeamId != null) head.Add(Kit.Link("‹  Team", () =>
        {
            if (!app.BackToTeam(p.TeamId))
                app.ShowPage(7, new TeamPage(app, p.TeamId, returnPlayer: p.Id, fromHome: fromHome));
        }));
        head.Add(Kit.Text("PLAYER PROFILE", "page-title"));
        page.Add(head);
        var categories = (d.config?["categories"] as JArray ?? new JArray())
            .Select(c => ((string)c["name"], (c["abilities"] as JArray ?? new JArray()).Select(a => ((string)a["id"], (string)a["name"])).ToList())).ToList();
        var bio = SportsUI.Group("identity-copy",
            Kit.Text($"{p.FirstName} {p.LastName}".ToUpperInvariant(), "page-title"),
            SportsUI.Group("nationality", TeamFlag.Of(p.Nationality, null), Countries.Caption(api, p.Nationality)),
            Kit.Text($"{SportsUI.Words(p.RoleId)}  ·  #{p.ShirtNumber}", "squad-detail"));
        bool youth = d.club?.Teams?.Any(t => t.Id == p.TeamId && t.Kind == "youth") == true;
        var portrait = new FacePortrait(p.Face, 108, d.club?.Kit, p.RoleId == "goalkeeper", youth);
        var banner = SportsUI.Group("identity-banner", Kit.Text($"{p.ShirtNumber:00}", "shadow-number"), bio, portrait);
        FootballArt.Pitch(banner);
        var condition = (float)Fmt.Billionths(p.Condition);
        var fitness = SportsUI.Metric("Condition", Fmt.Condition(condition));
        fitness.Add(SportsUI.Meter(condition));
        var identity = SportsUI.Group("profile-identity", banner,
            SportsUI.Group("profile-metrics", SportsUI.Metric("Score", p.TotalScore?.ToString() ?? "–"),
                SportsUI.Metric("XP", $"{p.XpTotal:N0}"), fitness),
            Detail("Best role", SportsUI.Words(p.BestRoleId)),
            SportsUI.Group("profile-age", Detail("Age", Fmt.Years(p.Age ?? 0)), Detail("Height", $"{p.HeightCm} cm")));
        if (p.OnLoanTo != null) identity.Add(Detail("On loan", $"to Club {Fmt.Short(p.OnLoanTo)}"));

        var axes = new List<(string, int, Color)>();
        var ratings = SportsUI.Group("ratings");
        for (int i = 0; i < categories.Count; i++)
        {
            var color = CategoryColors[i % CategoryColors.Length];
            var title = Kit.Text(categories[i].Item1, "category");
            title.style.color = color;
            var col = SportsUI.Group("rating-group", title);
            foreach (var (id, name) in categories[i].Item2)
            {
                int value = Ability(p.Abilities, id);
                axes.Add((name, value, color));
                var bar = Bar(name, value, color);
                bar.userData = id;
                col.Add(bar);
            }
            ratings.Add(col);
        }
        SportsUI.Columns(ratings, 4, 140, gap: 8);
        var chart = new AbilityRadar(axes, 1000, categories.Select(c => c.Item1).ToList());
        var diagram = SportsUI.Group("profile-diagram", Kit.Text("Abilities", "heading"), chart);
        var overview = SportsUI.Group("profile-overview", identity, diagram);
        overview.RegisterCallback<GeometryChangedEvent>(e =>
        {
            bool desktop = e.newRect.width >= 1000;
            overview.EnableInClassList("wide-profile", desktop);
            overview.EnableInClassList("paired-profile", e.newRect.width >= 530 && !desktop);
            portrait.style.width = portrait.style.height = desktop ? 118 : e.newRect.width < 680 ? 84 : 100;
        });
        page.Add(overview);
        page.Add(ratings);
        var appearance = SportsUI.Group("appearance", Kit.Text("Appearance", "heading"),
            Kit.Text(FacePortrait.Appearance(p, Ability(p.Abilities, "strength")), "wrap"));
        var features = SportsUI.Group("features");
        foreach (var (k, v) in FacePortrait.Details(p.Face)) features.Add(Detail(k, v));
        SportsUI.Columns(features, 2, 210, gap: 2);
        var description = SportsUI.Group("profile-description", appearance, features);
        description.RegisterCallback<GeometryChangedEvent>(e => description.EnableInClassList("split-description", e.newRect.width >= 530));
        page.Add(description);
        if (d.club != null && d.club.Mine == true && p.TeamId != null && p.OnLoanTo == null)
            page.Add(PlayerTexts.Permanent(api, p.Id, p.TeamId));
        if (d.club != null && d.club.Mine == true)
        {
            page.Add(Kit.Heading("Manage"));
            var moves = new VisualElement();
            moves.AddToClassList("team-moves");
            foreach (var t in (d.club.Teams ?? new List<TeamSummary>()).Where(t => t.Id != p.TeamId))
            {
                string teamId = t.Id, name = t.Name;
                moves.Add(Kit.Busy($"Move to {name}", () => Act.Run(api, () => api.MovePlayer(p.Id, new MoveIn { TeamId = teamId }), $"Moved to {name}", Reload), outline: true));
            }
            if (moves.childCount > 0)
            {
                SportsUI.Columns(moves, moves.childCount == 4 ? 2 : 3, 312);
                page.Add(moves);
            }
            if (p.OnLoanTo == null) page.Add(ListingTerms.Actions(api, () => p));
            string player = $"{p.FirstName} {p.LastName}".Trim();
            page.Add(SportsUI.Group("release-row", Kit.Destructive("Release", "Release player?",
                $"{player} will leave {d.club.Name}. You can’t undo this.", "Release", "Keep player",
                () => Act.Run(api, () => api.Release(p.Id), $"{player} released", () =>
                {
                    // The released profile no longer exists. Don't pull the manager back if they already left.
                    if (panel == null) return;
                    if (string.IsNullOrEmpty(p.TeamId)) app.Open("/clubs");
                    else app.ShowPage(AppFrame.IndexOf("clubs"), new TeamPage(app, p.TeamId, fromHome: fromHome,
                        returnIndex: rosterIndex));
                }))));
        }
        return page;
    }

    static VisualElement Detail(string name, string value) => SportsUI.Group("profile-detail", Kit.Text(name, "detail-name"), Kit.Text(value, "squad-detail"));

    /// <summary>A labeled value with a bar, 0 to 100.</summary>
    static VisualElement Bar(string name, int value, Color? color)
    {
        var track = new VisualElement();
        track.AddToClassList("bar-track");
        var fill = new VisualElement();
        fill.AddToClassList("bar-fill");
        fill.style.width = Length.Percent(Mathf.Clamp(value, 0, 100));
        if (color is Color c) fill.style.backgroundColor = c;
        track.Add(fill);
        track.generateVisualContent += ctx =>
        {
            var pen = ctx.painter2D;
            pen.strokeColor = new Color32(17, 18, 29, 255);
            pen.lineWidth = 1;
            pen.BeginPath();
            for (int j = 1; j < 10; j++)
            {
                float x = track.layout.width * j / 10;
                pen.MoveTo(new Vector2(x, 0)); pen.LineTo(new Vector2(x, track.layout.height));
            }
            pen.Stroke();
        };
        var row = Kit.Row(Kit.Text(name, "detail-name"), track, Kit.Text(value.ToString(), "bar-value"));
        row.AddToClassList("bar-row");
        return row;
    }
}

/// <summary>A simple portrait from the face's parameters (ADR-0203), drawn as the web's.</summary>
public sealed class FacePortrait : VisualElement
{
    static readonly Color[] Skin = { Hex(0xF6D7C3), Hex(0xEAC0A1), Hex(0xD29E7A), Hex(0xB07853), Hex(0x7F5238), Hex(0x4E3224) };
    static readonly Color[] HairColor = { Hex(0x1B1B1B), Hex(0x3B2A1F), Hex(0x6B4A2E), Hex(0xA0723F), Hex(0xD8B26A), Hex(0xB5542E), Hex(0x8E8E8E), Hex(0xE6E2DA) };
    static readonly Color[] Eyes = { Hex(0x3E2A1C), Hex(0x6B4423), Hex(0x4A7A3D), Hex(0x3F6FA8), Hex(0x7A8A99), Hex(0x8D6E3F) };
    static readonly string[] HairStyles = { "shaved", "buzz cut", "short", "crew cut", "side part", "quiff", "curly", "afro", "long", "man bun", "mohawk", "braids" };
    static readonly string[] Beards = { "none", "stubble", "moustache", "goatee", "full beard" };
    static readonly string[] SkinNames = { "very light", "light", "medium", "tan", "brown", "dark" };
    static readonly string[] HairColorNames = { "black", "dark brown", "brown", "light brown", "blond", "red", "gray", "white" };
    static readonly string[] EyeNames = { "dark brown", "brown", "green", "blue", "gray", "hazel" };
    static readonly float[] HairTop = { 0f, .12f, .2f, .16f, .24f, .3f, .28f, .2f, .26f, .22f, .18f, .24f };

    static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xFF);

    static int Index(JToken face, string key, int count) => Mathf.Clamp((int?)face?[key] ?? 0, 0, count - 1);

    readonly JToken face;

    readonly Color shirt, trim;
    public FacePortrait(JToken face, float size, JToken kit = null, bool keeper = false, bool youth = false)
    {
        (shirt, trim) = TeamArt.Palette(kit, keeper, youth);
        this.face = face;
        style.width = size;
        style.height = size;
        style.flexShrink = 0;
        generateVisualContent += Paint;
    }

    void Paint(MeshGenerationContext ctx)
    {
        var p = ctx.painter2D;
        float w = contentRect.width;
        var skin = Skin[Index(face, "skin", Skin.Length)];
        var hair = HairColor[Index(face, "hair_color", HairColor.Length)];
        var eyes = Eyes[Index(face, "eyes", Eyes.Length)];
        int style = Index(face, "hair_style", HairStyles.Length), beard = Index(face, "beard", Beards.Length);
        var head = new Rect(w / 2 - w * .28f, w * .52f - w * .34f, w * .56f, w * .68f);
        void Box(float x, float y, float bw, float bh, Color c)
        {
            p.fillColor = c;
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + bw, y));
            p.LineTo(new Vector2(x + bw, y + bh));
            p.LineTo(new Vector2(x, y + bh));
            p.ClosePath();
            p.Fill();
        }
        void Oval(Rect r, Color c)
        {
            p.fillColor = c;
            p.BeginPath();
            for (int i = 0; i <= 40; i++)
            {
                float a = i / 40f * Mathf.PI * 2;
                var at = new Vector2(r.center.x + Mathf.Cos(a) * r.width / 2, r.center.y + Mathf.Sin(a) * r.height / 2);
                if (i == 0) p.MoveTo(at); else p.LineTo(at);
            }
            p.ClosePath();
            p.Fill();
        }
        p.BeginPath();
        p.MoveTo(new Vector2(0, w));
        foreach (var point in new[] { new Vector2(.12f,.9f), new Vector2(.36f,.83f),
            new Vector2(.5f,.92f), new Vector2(.64f,.83f), new Vector2(.88f,.9f), new Vector2(1,1) })
            p.LineTo(point * w);
        p.fillColor = shirt;
        p.Fill();
        p.lineWidth = Mathf.Max(1.5f, w * .037f);
        p.strokeColor = MatchStyle.Readable(trim);
        p.Stroke();
        Box(w * .42f, w * .78f, w * .16f, w * .1f, skin); // neck
        if (style == 8 || style == 11) Box(head.x - w * .03f, head.y, head.width + w * .06f, head.height * .85f, hair);
        if (style == 7) Oval(new Rect(head.x - w * .08f, head.y - w * .13f, head.width + w * .16f, head.height + w * .16f), hair);
        Oval(head, skin);
        float topH = head.height * HairTop[style], topY = head.y - w * .02f;
        if (style > 0) Box(head.x, topY, head.width, topH, hair);
        if (style == 5) Box(head.x + head.width * .2f, topY - w * .06f, head.width * .5f, w * .08f, hair);
        if (style == 9) Box(w * .44f, topY - w * .1f, w * .12f, w * .1f, hair);
        if (style == 10) Box(w * .46f, topY - w * .1f, w * .08f, topH + w * .1f, hair);
        foreach (var x in new[] { .41f, .59f })
        {
            Box(w * x - w * .04f, w * .5f - w * .0225f, w * .08f, w * .045f, Color.white);
            Box(w * x - w * .0175f, w * .5f - w * .0225f, w * .035f, w * .045f, eyes);
        }
        Box(w * .485f, w * .53f, w * .03f, w * .09f, Color.Lerp(skin, Color.black, .3f)); // nose
        if (beard == 1) Box(head.x + w * .06f, w * .66f, head.width - w * .12f, w * .14f, new Color(hair.r, hair.g, hair.b, .35f));
        if (beard == 2) Box(w * .42f, w * .65f, w * .16f, w * .03f, hair);
        if (beard == 3) Box(w * .45f, w * .7f, w * .1f, w * .12f, hair);
        if (beard == 4) Box(head.x + w * .04f, w * .64f, head.width - w * .08f, w * .2f, hair);
        Box(w * .44f, w * .7f, w * .12f, w * .02f, Hex(0x8A3B3B)); // mouth
    }

    /// <summary>The face's parameters as words.</summary>
    public static IEnumerable<(string, string)> Details(JToken face) => new[]
    {
        ("Skin", SkinNames[Index(face, "skin", SkinNames.Length)]),
        ("Hair", $"{HairColorNames[Index(face, "hair_color", HairColorNames.Length)]}, {HairStyles[Index(face, "hair_style", HairStyles.Length)]}"),
        ("Beard", Beards[Index(face, "beard", Beards.Length)]),
        ("Eyes", EyeNames[Index(face, "eyes", EyeNames.Length)]),
    };

    /// <summary>A Player's physical appearance in words, as the web's.</summary>
    public static string Appearance(PlayerOut p, int strength)
    {
        long cm = p.HeightCm ?? 0;
        string height = cm >= 192 ? "very tall" : cm >= 185 ? "tall" : cm >= 177 ? "medium-height" : "short";
        string build = strength >= 65 ? "powerful" : strength >= 40 ? "athletic" : "slight";
        string hairStyle = HairStyles[Index(p.Face, "hair_style", HairStyles.Length)];
        string hairColor = HairColorNames[Index(p.Face, "hair_color", HairColorNames.Length)];
        string hair = hairStyle == "shaved" ? "a shaved head" : $"{hairColor} hair, {hairStyle}";
        string beard = Beards[Index(p.Face, "beard", Beards.Length)];
        string beardText = beard == "none" ? "clean-shaven" : beard == "stubble" ? "stubble" : $"a {beard}";
        return $"A {height}, {build} {Fmt.Years(p.Age ?? 0)}-year-old {Fmt.Words(p.RoleId)}, {cm} cm: {SkinNames[Index(p.Face, "skin", SkinNames.Length)]} skin, {hair}, {beardText}, {EyeNames[Index(p.Face, "eyes", EyeNames.Length)]} eyes.";
    }
}

/// <summary>The Abilities as a polygon chart, as football games draw them (kam, 2026-12-23): one axis per Ability,
/// grouped and colored by category, rings at every 20.</summary>
public sealed class AbilityRadar : VisualElement
{
    readonly List<(string label, int value, Color color)> axes;
    static readonly Color Grid = new Color32(0x36, 0x38, 0x50, 0xFF), Fill = new Color32(0xC4, 0x9D, 0xF9, 0xFF);

    readonly List<VisualElement> labels = new List<VisualElement>();
    bool detailed;
    const float Gutter = 161;

    public AbilityRadar(List<(string, int, Color)> axes, float size, List<string> categories = null)
    {
        this.axes = axes;
        AddToClassList("ability-radar");
        style.maxWidth = size;
        if (categories != null && categories.Count <= 4)
        {
            for (int i = 0; i < categories.Count; i++)
            {
                var key = Kit.Text(categories[i], "radar-key");
                key.style.color = PlayerPage.CategoryColors[i];
                key.style.unityTextAlign = i < 2 ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                if (i < 2) key.style.right = 0;
                else key.style.left = 0;
                if (i == 0 || i == 3) key.style.top = 0;
                else key.style.bottom = 0;
                Add(key);
            }
        }
        if (size >= 630)
        {
            foreach (var axis in axes)
            {
                var value = Kit.Text(axis.Item2.ToString(), "numeric");
                value.style.color = axis.Item3;
                var row = SportsUI.Group("axis-label", Kit.Text(axis.Item1, "axis-name"), value);
                row.tooltip = axis.Item1;
                row.style.display = DisplayStyle.None;
                labels.Add(row);
                Add(row);
            }
        }
        style.height = 232;
        style.flexShrink = 0;
        generateVisualContent += Paint;
        RegisterCallback<GeometryChangedEvent>(e =>
        {
            if (e.newRect.width <= 0) return;
            detailed = labels.Count > 2 && e.newRect.width >= 630;
            float height = detailed ? Mathf.Max(404, Mathf.Ceil(axes.Count / 2f) * 28) : Mathf.Clamp(e.newRect.width * .73f, 160, categories != null ? 220 : 370);
            style.height = height;
            foreach (var child in Children())
                if (child.ClassListContains("radar-key")) child.style.display = detailed ? DisplayStyle.None : DisplayStyle.Flex;
            for (int i = 0; i < labels.Count; i++)
            {
                var row = labels[i];
                row.style.display = detailed ? DisplayStyle.Flex : DisplayStyle.None;
                if (!detailed) continue;
                bool right = i < (axes.Count + 1) / 2;
                row.EnableInClassList("axis-left", !right);
                row.style.width = Gutter;
                row.style.left = right ? e.newRect.width - Gutter : 0;
                row.style.top = AxisY(i, height) - 12;
            }
        });
    }

    float AxisY(int i, float height)
    {
        int count = axes.Count;
        bool right = i < (count + 1) / 2;
        return 16 + (height - 32) * (right ? i : count - i - 1) / (right ? (count + 1) / 2 - 1 : Mathf.Max(1, count / 2 - 1));
    }

    Vector2 Point(Vector2 c, float r, int i, int n, float v)
    {
        float a = -Mathf.PI / 2 + 2 * Mathf.PI * i / n;
        float rr = r * Mathf.Clamp(v, 0, 100) / 100f;
        return c + new Vector2(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr);
    }

    void Paint(MeshGenerationContext ctx)
    {
        int n = axes.Count;
        if (n < 3) return;
        var p = ctx.painter2D;
        var c = contentRect.center;
        float r = detailed ? Mathf.Min(contentRect.width * .5f - Gutter - 29, contentRect.height * .5f - 18)
            : Mathf.Min(contentRect.width, contentRect.height) / 2 - 24;
        if (r <= 0) return;
        float step = 360f / n;
        for (int i = 0; i < n; i++)
        {
            p.lineWidth = 3;
            p.strokeColor = axes[i].color;
            p.BeginPath();
            float angle = -90 + (i - .5f) * step;
            bool end = axes[i].color != axes[(i + 1) % n].color;
            p.Arc(c, r + 7, angle, angle + step - (end ? 1.2f : 0));
            p.Stroke();
        }
        p.lineWidth = 1;
        for (int ring = 20; ring <= 100; ring += 20)
        {
            p.strokeColor = Grid;
            p.BeginPath();
            for (int i = 0; i < n; i++) { var at = Point(c, r, i, n, ring); if (i == 0) p.MoveTo(at); else p.LineTo(at); }
            p.ClosePath();
            p.Stroke();
        }
        for (int i = 0; i < n; i++)
        {
            var col = axes[i].color;
            p.strokeColor = new Color(col.r, col.g, col.b, .45f);
            p.BeginPath();
            p.MoveTo(c);
            p.LineTo(Point(c, r, i, n, 100));
            if (detailed)
            {
                p.MoveTo(Point(c, r + 14, i, n, 100));
                p.LineTo(new Vector2(i < (n + 1) / 2 ? contentRect.width - Gutter - 6 : Gutter + 6, AxisY(i, contentRect.height)));
            }
            p.Stroke();
        }
        p.BeginPath();
        for (int i = 0; i < n; i++) { var at = Point(c, r, i, n, axes[i].value); if (i == 0) p.MoveTo(at); else p.LineTo(at); }
        p.ClosePath();
        p.fillColor = new Color(Fill.r, Fill.g, Fill.b, .35f);
        p.Fill();
        p.strokeColor = Fill;
        p.lineWidth = 2;
        p.Stroke();
        for (int i = 0; i < n; i++)
        {
            p.fillColor = axes[i].color;
            p.BeginPath();
            p.Arc(Point(c, r, i, n, axes[i].value), 2.5f, 0, 360);
            p.Fill();
        }
    }

}
