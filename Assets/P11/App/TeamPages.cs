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

/// <summary>A Team: its Players, its tactics, its Matches and friendlies, Drills, as tabs.</summary>
public sealed class TeamPage : VisualElement
{
    static readonly string[] TabNames = { "Players", "Tactics", "Matches", "Drill" };

    readonly P11App app;
    readonly P11Rest api;
    readonly string teamId;
    readonly Loaded<(TeamOut team, List<PlayerOut> players, List<MatchOut> fixtures, JToken config, JToken kit)> loaded;
    int tab;

    string returnPlayer;

    public TeamPage(P11App app, string teamId, int tab = 0, string returnPlayer = null)
    {
        this.app = app;
        api = app.Session.Api;
        this.teamId = teamId;
        this.tab = tab;
        this.returnPlayer = returnPlayer;
        style.flexGrow = 1;
        loaded = new Loaded<(TeamOut, List<PlayerOut>, List<MatchOut>, JToken, JToken)>(Load, Build, "Loading the Team…");
        Add(loaded);
    }

    async Task<(TeamOut, List<PlayerOut>, List<MatchOut>, JToken, JToken)> Load()
    {
        await Countries.Load(api);
        var team = await api.GetTeam(teamId);
        JToken clubKit = null;
        if (!string.IsNullOrEmpty(team?.ClubId))
        {
            try { clubKit = (await api.GetClub(team.ClubId))?.Kit; }
            catch (Exception e) { Debug.Log($"[p11] Kit unavailable for the lineup: {e.Message}"); }
        }
        return (team, await api.TeamPlayers(teamId) ?? new List<PlayerOut>(),
            await api.Fixtures(teamId, 30) ?? new List<MatchOut>(), await api.ConfigTactics(), clubKit);
    }

    void Reload() => loaded.Reload();

    VisualElement Build((TeamOut team, List<PlayerOut> players, List<MatchOut> fixtures, JToken config, JToken kit) d)
    {
        var page = new VisualElement { style = { flexGrow = 1 } };
        var head = SportsUI.Group("team-heading",
            Kit.Link("‹  Club", () => app.Open($"/clubs/{d.team.ClubId}")),
            Kit.Text(d.team.Name?.ToUpperInvariant(), "page-title"));
        var refresh = P11Icons.Action(P11Icons.Refresh, "Refresh", () => Reload());
        head.Add(refresh);
        var saveSlot = SportsUI.Group("save-slot");
        head.Add(saveSlot);
        var toolbar = SportsUI.Group("team-toolbar", head);
        page.Add(toolbar);
        toolbar.RegisterCallback<GeometryChangedEvent>(e =>
            toolbar.EnableInClassList("inline-tools", e.newRect.width >= 550));
        var tabs = new VisualElement();
        tabs.AddToClassList("tabs");
        var body = new VisualElement { style = { flexGrow = 1, flexBasis = 0, minHeight = 0 } };
        void Show(int i)
        {
            tab = i;
            body.Clear();
            saveSlot.Clear();
            for (int k = 0; k < tabs.childCount; k++) tabs[k].EnableInClassList("on", k == i);
            body.Add(i switch
            {
                0 => Players(d.team, d.players, d.kit),
                1 => new TacticsEditor(api, d.team, d.players, d.config, Reload, d.kit, saveSlot),
                2 => Matches(d.team, d.fixtures, d.players),
                _ => new DrillPanel(api, d.team.Id, d.players),
            });
        }
        for (int i = 0; i < TabNames.Length; i++)
        {
            int at = i;
            var t = Kit.Tab(TabNames[i], () => Show(at));
            tabs.Add(t);
        }
        toolbar.Add(tabs);
        page.Add(body);
        Show(tab);
        return page;
    }

    /// <summary>The warning at the top of a Team's pages while its fit Players are low (P11 ADR-0396); null otherwise.</summary>
    static VisualElement FitWarning(TeamOut team)
    {
        var w = P11.Protocol.Fitness.Warning(team.Name, team.Fit ?? 0, team.Squad ?? 0);
        if (w == null) return null;
        var box = Kit.Text(w, "fit-warning");
        box.name = "fit-warning";
        if ((team.Fit ?? 0) < P11.Protocol.Fitness.FieldNeeds) box.AddToClassList("fit-short");
        return box;
    }

    VisualElement Players(TeamOut team, List<PlayerOut> players, JToken clubKit)
    {
        var list = Kit.Page();
        if (FitWarning(team) is VisualElement warn) list.Add(warn);
        var grid = SportsUI.Group("roster");
        var columns = SportsUI.Group("squad-labels");
        foreach (var title in new[] { "#", "PLAYER", "ROLE", "AGE", "HEIGHT", "CONDITION", "XP", "SCORE" })
            columns.Add(Kit.Text(title, "col-" + title.ToLowerInvariant().Replace("#", "shirt")));
        grid.Add(columns);
        grid.RegisterCallback<GeometryChangedEvent>(e =>
        {
            float width = e.newRect.width;
            grid.EnableInClassList("table-roster", width >= 930);
            grid.EnableInClassList("wide-cards", width >= 530 && width < 930);
            grid.EnableInClassList("stacked-cards", width < 530);
        });
        Button restore = null;
        foreach (var p in players)
        {
            string id = p.Id;
            var row = new Button(() => app.Open($"/players/{id}"));
            row.AddToClassList("squad-card");
            var bio = SportsUI.Group("squad-bio", Kit.Text($"{p.FirstName} {p.LastName}", "player-name"),
                SportsUI.Group("nationality", TeamFlag.Of(p.Nationality, null, false),
                    Kit.Text(Countries.Name(p.Nationality), "squad-detail")));
            row.Add(Kit.Text("#" + p.ShirtNumber, "col-shirt"));
            row.Add(SportsUI.Group("col-player", new FacePortrait(p.Face, 48, clubKit, p.RoleId == "goalkeeper", team.Kind == "youth"), bio));
            var data = SportsUI.Group("squad-data");
            row.Add(data);
            data.Add(SportsUI.Group("squad-line", Kit.Text("#" + p.ShirtNumber, "shirt-id"),
                Kit.Text(SportsUI.Words(p.RoleId), "col-role"), Kit.Text($"{Fmt.Years(p.Age ?? 0)} yr", "col-age"),
                Kit.Text($"{p.HeightCm} cm", "col-height")));
            double condition = Fmt.Billionths(p.Condition);
            data.Add(SportsUI.Group("squad-bottom", SportsUI.Group("col-condition", Kit.Text("Condition", "metric-label"),
                SportsUI.Meter((float)condition), Kit.Text(Fmt.Pct(condition), "squad-detail")),
                Kit.Text($"XP  {p.XpTotal:N0}", "col-xp")));
            row.Add(SportsUI.Group("col-score", SportsUI.Metric("Score", p.TotalScore?.ToString() ?? "–"), P11Icons.Of("next", 16)));
            grid.Add(row);
            if (id == returnPlayer) restore = row;
        }

        list.Add(grid);
        returnPlayer = null;
        if (restore != null)
        {
            // Resolve the row after the fresh roster has loaded and its width-dependent layout has settled.
            void Reveal(GeometryChangedEvent e)
            {
                if (e.newRect.height <= 0) return;
                grid.UnregisterCallback<GeometryChangedEvent>(Reveal);
                grid.schedule.Execute(() =>
                {
                    if (AppDialog.Host?.childCount == 0) restore.Focus();
                    list.ScrollTo(restore);
                });
            }
            grid.RegisterCallback<GeometryChangedEvent>(Reveal);
        }
        return list;
    }

    VisualElement Matches(TeamOut team, List<MatchOut> fixtures, List<PlayerOut> players)
    {
        var page = Kit.Page();
        if (FitWarning(team) is VisualElement warn) page.Add(warn);
        // no price in a heading: the Pay dialog shows it (P11 todo 1.5.76)
        var live = fixtures.Where(m => m.Status == "live").ToList();
        var matches = SportsUI.Group("team-matches");
        var actions = SportsUI.Group("team-actions");
        var results = SportsUI.Group("team-results");
        page.AddToClassList("matches-page");
        var split = SportsUI.Split(matches, actions, 55, 530);
        page.Add(split);
        split.RegisterCallback<GeometryChangedEvent>(_ =>
        {
            var parent = split.ClassListContains("across") ? matches : page.contentContainer;
            if (results.parent != parent) parent.Add(results);
        });
        if (live.Count > 0) matches.Add(Kit.Heading("Matches"));
        foreach (var m in live)
        {
            string id = m.Id;
            var featured = SportsUI.Group("live-fixture", new FootballArt(false));
            featured.Add(Kit.Text($"● LIVE   {m.Kind?.ToUpperInvariant()}{(m.Round == null ? "" : $"  ·  ROUND {m.Round}")}", "live-kind"));
            void Side(string country, bool bot, string name, string score)
            {
                featured.Add(SportsUI.Group("live-side", TeamFlag.Of(country, null, bot),
                    Kit.Text(name?.ToUpperInvariant(), "live-name"), Kit.Text(score, "live-goals")));
            }
            Side(m.HomeCountry, m.HomeTeamId == null, m.HomeName, $"{m.HomeGoals}");
            Side(m.AwayCountry, m.AwayTeamId == null, m.AwayName, $"{m.AwayGoals}");
            var watchButton = Kit.Button("Watch", () => app.Open($"/matches/{id}/live?team={team.Id}"));
            featured.Add(SportsUI.Group("live-footer", watchButton, Kit.Text(Fmt.LocalTime(m.KickoffAt) +
                (m.Derby == true ? " · derby" : ""), "live-time")));
            matches.Add(featured);
        }
        matches.Add(results);
        if (InvitationsPage.Section(api, team, fixtures, Reload) is VisualElement invitations) actions.Add(invitations);
        actions.Add(Kit.Heading("Friendlies"));
        var own = new List<OwnTeam> { OwnTeam.Of(team) };
        var buttons = Kit.Row(Kit.Button("Play a bot now", () => FriendlyDialogs.PlayBot(api, own, Reload), outline: true),
            Kit.Button("Invite a team", () => FriendlyDialogs.Invite(api, own, Reload), outline: true));
        buttons.AddToClassList("team-friendly");
        buttons[0].AddToClassList("first-action");
        actions.Add(buttons);
        results.Add(Kit.Heading("Fixtures & results"));
        foreach (var m in fixtures.Where(m => m.Status != "live"))
        {
            var row = new VisualElement();
            row.AddToClassList("match-row");
            var text = SportsUI.Group("fixture-copy");
            var home = TeamFlag.Of(m.HomeCountry, null, m.HomeTeamId == null);
            var away = TeamFlag.Of(m.AwayCountry, null, m.AwayTeamId == null);
            foreach (var f in new[] { home, away }) { f.style.width = 17; f.style.height = 13; }
            bool friendly = P11.Protocol.Friendlies.BetweenClubs(m);
            var pair = SportsUI.Group("fixture-pair",
                SportsUI.Group("fixture-team", home, Kit.Text(m.HomeName, "player-name"), Kit.Text($"{m.HomeGoals}", "numeric")),
                SportsUI.Group("fixture-team", away, Kit.Text(m.AwayName, "player-name"), Kit.Text($"{m.AwayGoals}", "numeric")));
            var when = Kit.Text(friendly ? "FRIENDLY" :
                $"{m.Kind?.ToUpperInvariant()}{(m.Round == null ? "" : $"  ·  R{m.Round}")}\n{Fmt.LocalTime(m.KickoffAt)}", "fixture-when");
            var status = Kit.Text(friendly ? P11.Protocol.Friendlies.State(m, team.Id)
                : $"{m.Status}{P11.Protocol.Fitness.ForfeitNote(m)}{(m.Derby == true ? ", derby" : "")}", "muted");
            text.Add(SportsUI.Group("fixture-info", when, status));
            text.Add(pair);
            row.Add(text);
            // The Invitations section already owns the actions for open invitations.
            if (friendly && !P11.Protocol.Invitations.IsOpen(m))
                FriendlyActions(api, Reload, row, m, team);
            results.Add(row);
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
        return (jev, Kit.Text("Jev, an AI, decides for your Players, at no extra cost.", "muted"));
    }

    /// <summary>The actions this Team's side has on a friendly between Clubs (P11 todo 1.5.63, ADR-0377): accept or decline
    /// an invitation; confirm (the invitee's first confirmation paying its 60 in the payment dialog); change the kick-off;
    /// withdraw (each asked first).</summary>
    public static void FriendlyActions(P11Rest api, Action reload, VisualElement row, MatchOut m, TeamOut team)
    {
        string id = m.Id;
        bool home = m.HomeTeamId == team.Id;
        bool mine = home ? m.HomeConfirmed == true : m.AwayConfirmed == true;
        async void Asked(string question, string detail, Func<Task<object>> call, string done)
        {
            if (await ConfirmDialog.Ask(question, detail)) await Act.Run(api, call, done, reload);
        }
        bool withJev = P11.Protocol.Friendlies.JevOf(m, team.Id);
        async Task SetJev(bool on)
        {
            if (on != withJev) await api.SetFriendlyJev(id, new JevIn { TeamId = team.Id, On = on });
        }
        if (m.Status == "invited" && !home)
        {
            row.Add(Kit.Button("Accept", () =>
            {
                var (jev, about) = JevField(withJev);
                FormDialog.Show($"Accept the friendly against {m.HomeName}", new VisualElement[]
                {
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
                    // the invitee's first confirmation pays its 60 (ADR-0377), in the payment dialog
                    PaymentDialog.Show($"Confirm the friendly against {m.HomeName}", null,
                        new Payment(api, new[] { ($"Your side of the friendly against {m.HomeName}", 60L) }, team.ClubId),
                        async () => await api.ConfirmFriendly(id), api, reload);
                else
                    Asked("Confirm this friendly?", $"Kick-off {P11.Protocol.Friendlies.KickoffWords(m.Asap == true, m.KickoffAt)}.",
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
    readonly JObject t;
    readonly Dictionary<long, string> slots = new Dictionary<long, string>();

    public TacticsEditor(P11Rest api, TeamOut team, List<PlayerOut> players, JToken config, Action saved, JToken clubKit = null, VisualElement saveSlot = null)
    {
        this.api = api;
        this.team = team;
        this.clubKit = clubKit;
        this.saveSlot = saveSlot;
        this.players = players;
        this.config = config;
        this.saved = saved;
        style.flexGrow = 1;
        t = team.Tactics as JObject != null ? (JObject)team.Tactics.DeepClone() : new JObject();
        foreach (var p in t["players"] as JArray ?? new JArray()) slots[(long?)p["slot"] ?? 0] = (string)p["player_id"];
        Draw();
    }

    void Draw()
    {
        Clear();
        var page = Kit.Page();
        var options = config?["options"];
        var layoutGroup = SportsUI.Group("tactic-layout");
        var settings = SportsUI.Group("tactic-settings", Kit.Text("Team tactics", "heading"));
        VisualElement selector = null;
        var board = SportsUI.Group("formation-board");
        board.generateVisualContent += SportsUI.Field;
        var layout = DrawFormation(board);
        var field = SportsUI.Group("tactic-field");
        foreach (var k in Kinds)
        {
            var list = options?[k] as JArray ?? new JArray();
            var names = list.Select(o => (string)o["name"]).ToList();
            var ids = list.Select(o => (string)o["id"]).ToList();
            int at = ids.IndexOf((string)t[$"{k}_id"] ?? "");
            var pick = new DropdownField(char.ToUpperInvariant(k[0]) + Fmt.Words(k).Substring(1), names, at);
            pick.AddToClassList("tactic");
            string kind = k;
            pick.RegisterValueChangedCallback(e =>
            {
                int i = names.IndexOf(e.newValue);
                if (i < 0) return;
                t[$"{kind}_id"] = ids[i];
                if (kind == "formation") layout = DrawFormation(board);
            });
            var line = SportsUI.Group("tactic-row", P11Icons.Of(k.Replace('_', '-'), 20), pick);
            if (k == "formation") selector = line; else settings.Add(line);
        }
        field.Add(selector);
        field.Add(board);
        layoutGroup.Add(field);
        layoutGroup.Add(settings);

        page.Add(layoutGroup);
        var save = Kit.Busy("Save tactics", async () =>
        {
            var roles = layout.ToDictionary(s => (long?)s["slot"] ?? 0, s => (string)s["role_id"]);
            t["players"] = new JArray(slots.Where(e => roles.ContainsKey(e.Key)).Select(e => new JObject
            {
                ["slot"] = e.Key, ["player_id"] = e.Value, ["role_id"] = roles[e.Key], ["instruction_id"] = "", ["mark_player_id"] = "",
            }));
            await Act.Run(api, () => api.SetTactics(team.Id, t), "Tactics saved", saved);
        });
        settings.Add(save);
        void Arrange(float width)
        {
            bool wide = width >= 820;
            layoutGroup.EnableInClassList("wide-tactics", wide);
            var position = wide ? settings : field;
            if (selector.parent != position) position.Insert(wide ? 1 : 0, selector);
            bool compact = !wide && saveSlot != null;
            var target = compact ? saveSlot : settings;
            if (save.parent != target) target.Add(save);
            if (!save.ClassListContains("working")) save.text = compact ? "Save" : "Save the tactics";
        }
        saveSlot?.Clear();
        layoutGroup.RegisterCallback<GeometryChangedEvent>(e => Arrange(e.newRect.width));
        Add(page);
    }

    // Keep the pitch, scroll position and controls mounted while the eleven change shape.
    JArray DrawFormation(VisualElement board)
    {
        board.Clear();
        var formation = (string)t["formation_id"] ?? "4-4-2";
        var layout = config?["formation_slots"]?[formation] as JArray ?? new JArray();
        var choices = players.Select(p => $"{p.FirstName} {p.LastName} ({Fmt.Words(p.RoleId)}, {p.TotalScore})").ToList();
        // DropdownField routes changes by the display string. Preserve distinct choices for namesakes.
        foreach (var group in choices.Select((text, index) => (text, index)).GroupBy(x => x.text).Where(g => g.Count() > 1))
        {
            int order = 0;
            foreach (var choice in group)
            {
                var player = players[choice.index];
                string number = player.ShirtNumber.HasValue ? $"#{player.ShirtNumber} " : "";
                choices[choice.index] = $"{number}{choice.text} · {++order}";
            }
        }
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
                var pick = new DropdownField(choices, at) { name = $"slot-{slot}" };
                pick.AddToClassList("position-pick");
                var visual = SportsUI.Group("position-label");
                pick.Add(visual);
                void Bind(int index)
                {
                    var player = index >= 0 ? players[index] : null;
                    visual.Clear();
                    visual.Add(TeamArt.Jersey(clubKit, team.Kind == "youth", player?.ShirtNumber?.ToString() ?? "–", role == "goalkeeper"));
                    var arrow = P11Icons.Of("down", 10);
                    arrow.AddToClassList("slot-arrow");
                    visual.Add(SportsUI.Group("slot-name", Kit.Text(player?.LastName ?? "Select", "position-name"), arrow));
                    var shortRole = role switch
                    {
                        "goalkeeper" => "GK", "striker" => "ST", "winger" => "WG",
                        _ => string.Concat(role.Split(' ').Where(w => w.Length > 0).Select(w => w[0])).ToUpperInvariant()
                    };
                    if (shortRole.Length == 1) shortRole = role.Substring(0, Math.Min(3, role.Length)).ToUpperInvariant();
                    visual.Add(Kit.Text($"{shortRole} {player?.TotalScore}", "position-score"));
                    visual.Query().ForEach(el => el.pickingMode = PickingMode.Ignore);
                    visual.pickingMode = PickingMode.Ignore;
                    pick.tooltip = $"{slot}. {role}  ·  {player?.FirstName} {player?.LastName}";
                }
                Bind(at);
                pick.RegisterValueChangedCallback(e =>
                {
                    int i = choices.IndexOf(e.newValue);
                    if (i < 0) return;
                    slots[slot] = players[i].Id;
                    Bind(i);
                });
                if (count == 3 && j == 1 && line[0].ClassListContains("holding")) line.Insert(0, pick);
                else line.Add(pick);
                pick.EnableInClassList("holding", count > 2 && role == "defensive midfielder");
            }
        }
        return layout;
    }
}

/// <summary>A Drill (ADR-0028, ADR-0210): a purpose, the Players in it (Condition at least 10%); at most 10 minutes,
/// sooner when the objective is met; XP either way, 15 Tokens when met. Its progress read every 5 s, off the app's
/// thread.</summary>
public sealed class DrillPanel : VisualElement
{
    readonly P11Rest api;
    readonly string teamId;
    readonly List<PlayerOut> players;
    readonly HashSet<string> chosen;
    string purpose;
    DrillOut drill;
    JToken config;

    public DrillPanel(P11Rest api, string teamId, List<PlayerOut> players)
    {
        this.api = api;
        this.teamId = teamId;
        this.players = players;
        chosen = new HashSet<string>(players.Take(11).Where(p => Fmt.Billionths(p.Condition) >= 0.1).Select(p => p.Id));
        style.flexGrow = 1;
        Add(new Loaded<JToken>(async () => config = await api.ConfigDrills(), _ => Build(), "Loading the Drills…"));
    }

    VisualElement Build()
    {
        var page = Kit.Page();
        if (drill != null)
        {
            page.Add(Kit.Heading($"Drill {Fmt.Words(drill.PurposeId)}: {drill.State}"));
            page.Add(Kit.Text($"Started {Fmt.LocalTime(drill.StartedAt)}, ends by {Fmt.LocalTime(drill.EndsAt)}."));
            if (drill.Met is bool met) page.Add(Kit.Text(met ? $"Objective met: {drill.Successes} of {drill.Attempts}." : $"Objective missed: {drill.Successes} of {drill.Attempts}."));
        }
        var options = SportsUI.Group("drill-options", Kit.Heading("Purpose"));
        var participants = SportsUI.Group("drill-players");
        var people = SportsUI.Group("drill-people");
        page.Add(SportsUI.Split(options, participants, 50, 530));
        var run = Kit.Busy("Run the drill", Start);
        var selection = Kit.Text("Choose a purpose", "player-name");
        var count = Kit.Text(Countries.Count(chosen.Count, "player"), "muted");
        var purposes = SportsUI.Group("purposes");
        foreach (var p in config?["purposes"] as JArray ?? new JArray())
        {
            string id = (string)p["id"];
            var row = new Button();
            row.AddToClassList("choice");
            if (purpose == id) row.AddToClassList("on");
            string name = (string)p["name"];
            if (purpose == id) selection.text = name;
            row.Add(TeamArt.Diagram(name));
            row.Add(SportsUI.Group("drill-text", Kit.Text(name, "player-name"), Kit.Text((string)p["objective"], "muted")));
            row.Add(SportsUI.Group("choice-dot"));
            row.clicked += () =>
            {
                purpose = id;
                selection.text = name;
                foreach (var item in purposes.Children()) item.EnableInClassList("on", item == row);
                run.SetEnabled(chosen.Count > 0);
            };
            purposes.Add(row);
        }
        SportsUI.Columns(purposes, 2, 255, gap: 5);
        options.Add(purposes);
        var heading = Kit.Heading($"Players ({chosen.Count})");
        participants.Add(heading);
        participants.Add(people);
        SportsUI.Columns(people, 2, 222, gap: 4);
        foreach (var p in players)
        {
            var box = new Toggle { value = chosen.Contains(p.Id), tooltip = $"{p.FirstName} {p.LastName}" };
            var condition = Fmt.Billionths(p.Condition);
            box.Add(SportsUI.Group("drill-person",
                SportsUI.Group("drill-identity", Kit.Text(box.tooltip, "player-name"), Kit.Text(SportsUI.Words(p.RoleId), "muted")),
                SportsUI.Group("drill-condition", Kit.Text(Fmt.Pct(condition), "numeric"), SportsUI.Meter((float)condition))));
            box.AddToClassList("choice-box");
            string id = p.Id;
            box.RegisterValueChangedCallback(e =>
            {
                if (e.newValue) chosen.Add(id); else chosen.Remove(id);
                heading.Q<Label>().text = $"Players ({chosen.Count})";
                count.text = Countries.Count(chosen.Count, "player");
                run.SetEnabled(purpose != null && chosen.Count > 0);
            });
            people.Add(box);
        }
        run.SetEnabled(purpose != null && chosen.Count > 0);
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

    void Redraw()
    {
        Clear();
        Add(Build());
    }

    async Task Start()
    {
        var d = await Act.Run(api, () => api.StartDrill(new DrillIn { TeamId = teamId, PurposeId = purpose ?? "", PlayerIds = chosen.ToList() }), "Drill started");
        if (d == null) return;
        drill = d;
        Redraw();
        while (panel != null && drill.State != "settled")
        {
            await Task.Delay(5000);
            try
            {
                drill = await api.GetDrill(d.Id);
                if (panel != null) Redraw();
            }
            catch (Exception) { /* tried again on the next tick */ }
        }
        if (drill.State == "settled") Notices.Add($"Drill {Fmt.Words(drill.PurposeId)}: {(drill.Met == true ? "objective met" : "objective missed")}");
    }
}

/// <summary>A Player: Abilities, Condition, XP; moving between the Club's Teams, releasing, listing on the market.</summary>
public sealed class PlayerPage : VisualElement
{
    internal static readonly Color[] CategoryColors =
    {
        new Color32(0x76, 0xE2, 0xD5, 0xFF), new Color32(0xCA, 0xA8, 0xFF, 0xFF), new Color32(0xFF, 0xCB, 0x82, 0xFF),
        new Color32(0x9E, 0xC6, 0xFF, 0xFF), new Color32(0x26, 0xC6, 0xDA, 0xFF),
    };

    readonly P11App app;
    readonly P11Rest api;
    readonly string playerId;
    readonly Loaded<(PlayerOut p, ClubOut club, JToken config)> loaded;

    public PlayerPage(P11App app, string playerId)
    {
        this.app = app;
        api = app.Session.Api;
        this.playerId = playerId;
        style.flexGrow = 1;
        loaded = new Loaded<(PlayerOut, ClubOut, JToken)>(Load, Build, "Loading the Player…");
        Add(loaded);
    }

    async Task<(PlayerOut, ClubOut, JToken)> Load()
    {
        await Countries.Load(api);
        var p = await api.GetPlayer(playerId);
        return (p, p.ClubId == null ? null : await api.GetClub(p.ClubId), await api.ConfigAbilities());
    }

    void Reload() => loaded.Reload();

    static int Ability(JToken abilities, string id)
    {
        var v = abilities?[id];
        // a string of billionths (P11 ADR-0367), shown whole, rounded down (kam: "Whole number, as now")
        return (int)Math.Floor(Fmt.Billionths(v is JObject o ? o["value"] : v));
    }

    VisualElement Build((PlayerOut p, ClubOut club, JToken config) d)
    {
        var p = d.p;
        var page = Kit.Page();
        var head = SportsUI.Group("team-heading");
        if (p.TeamId != null) head.Add(Kit.Link("‹  Team", () =>
            app.ShowPage(AppFrame.IndexOf("clubs"), new TeamPage(app, p.TeamId, returnPlayer: p.Id))));
        head.Add(Kit.Text("PLAYER PROFILE", "page-title"));
        page.Add(head);
        var categories = (d.config?["categories"] as JArray ?? new JArray())
            .Select(c => ((string)c["name"], (c["abilities"] as JArray ?? new JArray()).Select(a => ((string)a["id"], (string)a["name"])).ToList())).ToList();
        var bio = SportsUI.Group("identity-copy",
            Kit.Text($"{p.FirstName} {p.LastName}".ToUpperInvariant(), "page-title"),
            SportsUI.Group("nationality", TeamFlag.Of(p.Nationality, null, false), Kit.Text(Countries.Name(p.Nationality))),
            Kit.Text($"{SportsUI.Words(p.RoleId)}  ·  #{p.ShirtNumber}", "squad-detail"));
        bool youth = d.club?.Teams?.Any(t => t.Id == p.TeamId && t.Kind == "youth") == true;
        var portrait = new FacePortrait(p.Face, 108, d.club?.Kit, p.RoleId == "goalkeeper", youth);
        var banner = SportsUI.Group("identity-banner", Kit.Text($"{p.ShirtNumber:00}", "shadow-number"), bio, portrait);
        FootballArt.Pitch(banner);
        var condition = (float)Fmt.Billionths(p.Condition);
        var fitness = SportsUI.Metric("Condition", Fmt.Pct(condition));
        fitness.Add(SportsUI.Meter(condition));
        var identity = SportsUI.Group("profile-identity", banner,
            SportsUI.Group("profile-metrics", SportsUI.Metric("Score", p.TotalScore?.ToString() ?? "–"),
                SportsUI.Metric("XP", $"{p.XpTotal:N0}"), fitness),
            Detail("Best role", SportsUI.Words(p.BestRoleId)),
            SportsUI.Group("profile-age", Detail("Age", $"{Fmt.Years(p.Age ?? 0)} years"), Detail("Height", $"{p.HeightCm} cm")));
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
            page.Add(Kit.Row(Kit.Button("List for sale", () => List(p, loan: false)), Kit.Button("List for loan", () => List(p, loan: true), outline: true)));
            page.Add(SportsUI.Group("release-row", Kit.Destructive("Release",
                () => Act.Run(api, () => api.Release(p.Id), "Released", Reload))));
        }
        return page;
    }

    void List(PlayerOut p, bool loan)
    {
        var price = Kit.Field("Price in Tokens", "1000", number: true);
        var days = Kit.Field("Days (1 to 365)", "30", number: true);
        var fields = new List<VisualElement> { Kit.Text($"{p.FirstName} {p.LastName}; the Platform keeps {(loan ? "10%" : "5%")} of the price."), price };
        if (loan) fields.Add(days);
        FormDialog.Show(loan ? "List for loan" : "List for sale", fields, loan ? "List for loan" : "List for sale", async () =>
            await api.CreateListing(new ListingIn { Kind = loan ? "loan" : "sale", PlayerId = p.Id, Price = Kit.Number(price), LoanDays = loan ? Kit.Number(days) : null }), api);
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
