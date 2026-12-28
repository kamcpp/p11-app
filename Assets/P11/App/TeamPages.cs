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
    readonly Loaded<(TeamOut team, List<PlayerOut> players, List<MatchOut> fixtures, JToken config)> loaded;
    int tab;

    public TeamPage(P11App app, string teamId, int tab = 0)
    {
        this.app = app;
        api = app.Session.Api;
        this.teamId = teamId;
        this.tab = tab;
        style.flexGrow = 1;
        loaded = new Loaded<(TeamOut, List<PlayerOut>, List<MatchOut>, JToken)>(Load, Build, "Loading the Team…");
        Add(loaded);
    }

    async Task<(TeamOut, List<PlayerOut>, List<MatchOut>, JToken)> Load()
    {
        await Countries.Load(api);
        return (await api.GetTeam(teamId), await api.TeamPlayers(teamId) ?? new List<PlayerOut>(),
            await api.Fixtures(teamId, 30) ?? new List<MatchOut>(), await api.ConfigTactics());
    }

    void Reload() => loaded.Reload();

    VisualElement Build((TeamOut team, List<PlayerOut> players, List<MatchOut> fixtures, JToken config) d)
    {
        var page = new VisualElement { style = { flexGrow = 1 } };
        var head = Kit.Row(Kit.Link("‹  Club", () => app.Open($"/clubs/{d.team.ClubId}")), Kit.Text(d.team.Name, "page-title"),
            Kit.Text("Manage Team", "muted"));
        head.Add(new VisualElement { style = { flexGrow = 1 } });
        var refresh = P11Icons.Of(P11Icons.Refresh, 22);
        refresh.AddToClassList("icon-button");
        refresh.RegisterCallback<ClickEvent>(_ => Reload());
        head.Add(refresh);
        page.Add(head);
        var tabs = new VisualElement();
        tabs.AddToClassList("tabs");
        var body = new VisualElement { style = { flexGrow = 1 } };
        void Show(int i)
        {
            tab = i;
            body.Clear();
            for (int k = 0; k < tabs.childCount; k++) tabs[k].EnableInClassList("on", k == i);
            body.Add(i switch
            {
                0 => Players(d.team, d.players),
                1 => new TacticsEditor(api, d.team, d.players, d.config, Reload),
                2 => Matches(d.team, d.fixtures, d.players),
                _ => new DrillPanel(api, d.team.Id, d.players),
            });
        }
        for (int i = 0; i < TabNames.Length; i++)
        {
            int at = i;
            var t = Kit.Text(TabNames[i], "tab");
            t.RegisterCallback<ClickEvent>(_ => Show(at));
            tabs.Add(t);
        }
        page.Add(tabs);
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

    VisualElement Players(TeamOut team, List<PlayerOut> players)
    {
        var list = Kit.Page();
        if (FitWarning(team) is VisualElement warn) list.Add(warn);
        foreach (var p in players)
        {
            var row = new VisualElement();
            row.AddToClassList("player-row");
            row.Add(new FacePortrait(p.Face, 48));
            row.Add(Kit.Text(p.ShirtNumber?.ToString() ?? "", "shirt"));
            var text = new VisualElement { style = { flexGrow = 1 } };
            text.Add(Kit.Text($"{p.FirstName} {p.LastName}", "player-name"));
            var flag = TeamFlag.Of(p.Nationality, null, false);
            flag.style.width = 17;
            flag.style.height = 13;
            text.Add(Kit.Row(flag, Kit.Text($"{Countries.Name(p.Nationality)}, {Fmt.Words(p.RoleId)}, {Fmt.Years(p.Age ?? 0)}, {p.HeightCm} cm; Condition {Fmt.Pct(Fmt.Billionths(p.Condition))}, XP {p.XpTotal}", "muted")));
            row.Add(text);
            row.Add(Kit.Text($"{p.TotalScore}", "player-score"));
            string id = p.Id;
            row.RegisterCallback<ClickEvent>(_ => app.Open($"/players/{id}"));
            list.Add(row);
        }
        return list;
    }

    VisualElement Matches(TeamOut team, List<MatchOut> fixtures, List<PlayerOut> players)
    {
        var page = Kit.Page();
        if (FitWarning(team) is VisualElement warn) page.Add(warn);
        // no price in a heading: the Pay dialog shows it (P11 todo 1.5.76)
        page.Add(Kit.Heading("Friendlies"));
        var buttons = Kit.Row(Kit.Button("Play a Bot now", () => PlayBot(team, players)), Kit.Button("Invite a Team", () => Invite(team), outline: true));
        page.Add(buttons);
        page.Add(Kit.Heading("Matches"));
        foreach (var m in fixtures)
        {
            var row = new VisualElement();
            row.AddToClassList("match-row");
            var text = new VisualElement { style = { flexGrow = 1 } };
            var home = TeamFlag.Of(m.HomeCountry, null, m.HomeTeamId == null);
            var away = TeamFlag.Of(m.AwayCountry, null, m.AwayTeamId == null);
            foreach (var f in new[] { home, away }) { f.style.width = 17; f.style.height = 13; }
            text.Add(Kit.Row(home, Kit.Text($"{m.HomeName} {m.HomeGoals?.ToString() ?? ""} – {m.AwayGoals?.ToString() ?? ""} "), away, Kit.Text(m.AwayName)));
            // a friendly between Clubs: where it stands from this side (P11 todo 1.5.63)
            text.Add(Kit.Text(P11.Protocol.Friendlies.BetweenClubs(m) ? $"friendly: {P11.Protocol.Friendlies.State(m, team.Id)}"
                : $"{m.Kind}{(m.Round == null ? "" : $", round {m.Round}")}, {m.KickoffAt}, {m.Status}{P11.Protocol.Fitness.ForfeitNote(m)}{(m.Derby == true ? ", derby" : "")}", "muted"));
            row.Add(text);
            string matchId = m.Id;
            if (m.Status == "live")
                // a live Match in the Stadium Viewer (kam: "the player always opens the Stadium Viewer")
                row.Add(Kit.Button("Watch", () => app.Open($"/matches/{matchId}/live?team={team.Id}")));
            else if (P11.Protocol.Friendlies.BetweenClubs(m))
                FriendlyActions(row, m, team);
            page.Add(row);
        }
        return page;
    }

    void PlayBot(TeamOut team, List<PlayerOut> players)
    {
        // the payment dialog (P11 todo 1.5.65); every friendly 60 Tokens (P11 ADR-0380)
        var pay = new Payment(api, new[] { ("A friendly against a Bot", 60L) }, team.ClubId);
        // the Bot's mean Condition, the Team's own by default, 10% to 100% (P11 todo 1.5.62, ADR-0376)
        var condition = new TextField("The Bot's mean Condition (%)")
            { value = P11.Protocol.BotCondition.MeanPercent(players.Select(p => p.Condition)).ToString(System.Globalization.CultureInfo.InvariantCulture) };
        condition.AddToClassList("form-field");
        PaymentDialog.Show("Play a Bot now", new VisualElement[] { Kit.Text("A friendly against a Bot, a minute from now."), condition,
                Kit.Text("From 10% to 100%; your Team's mean by default.", "muted") },
            pay, async () =>
            {
                var mean = P11.Protocol.BotCondition.Of(condition.value)
                    ?? throw new P11.Protocol.ApiException(400, "invalid_condition", "The Bot's mean Condition is from 10% to 100%");
                var r = await api.CreateFriendly(new FriendlyIn { TeamId = team.Id, Opponent = "bot", BotCondition = mean });
                // its notification opens its viewer for the minute before the kick-off (kam)
                if (r.Status == 201 && MatchOut.FromJson(r.Body) is MatchOut m)
                    Notices.Add("Friendly against a Bot made: kick-off in a minute", $"/matches/{m.Id}/live?team={team.Id}");
                return r;
            }, api, Reload);
    }

    void Invite(TeamOut team)
    {
        // the opponent chosen in the Club Finder, never a typed id (P11 todo 1.5.67)
        FinderRow other = null;
        Button choose = null;
        choose = Kit.Button("Choose a Club", async () =>
        {
            var picked = await ClubFinderDialog.Show(api, team.Id);
            if (picked == null) return;
            other = picked;
            choose.text = $"Against {picked.Name} ({picked.City})";
        }, outline: true);
        // its kick-off: a time, or as soon as both confirm (P11 todo 1.5.63, ADR-0382)
        var (asap, at, read) = KickoffFields();
        var pay = new Payment(api, new[] { ("A friendly against another Team", 60L) }, team.ClubId);
        PaymentDialog.Show("Invite a Team", new VisualElement[] { asap, at, choose }, pay, async () =>
        {
            if (other == null) throw new P11.Protocol.ApiException(400, "no_opponent", "Choose a Club in the Club Finder");
            var (kickoff, soon) = read();
            return await api.CreateFriendly(new FriendlyIn
                { TeamId = team.Id, Opponent = "team", OpponentTeamId = other.TeamId, KickoffAt = kickoff, Asap = soon });
        }, api, Reload);
    }

    /// <summary>The kick-off's fields (P11 todo 1.5.63): as soon as both confirm, or a typed local time; and their reading
    /// (a bad request's error for a time not in the future).</summary>
    static (Toggle asap, TextField at, Func<(string, bool)> read) KickoffFields()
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
                ?? throw new P11.Protocol.ApiException(400, "invalid_kickoff", "The kick-off is a future time, YYYY-MM-DD HH:MM");
            return (k, false);
        }
        return (asap, at, Read);
    }

    /// <summary>The actions this Team's side has on a friendly between Clubs (P11 todo 1.5.63, ADR-0377): accept or decline
    /// an invitation; confirm (the invitee's first confirmation paying its 60 in the payment dialog); change the kick-off;
    /// withdraw (each asked first).</summary>
    void FriendlyActions(VisualElement row, MatchOut m, TeamOut team)
    {
        string id = m.Id;
        bool home = m.HomeTeamId == team.Id;
        bool mine = home ? m.HomeConfirmed == true : m.AwayConfirmed == true;
        async void Asked(string question, string detail, Func<Task<object>> call, string done)
        {
            if (await ConfirmDialog.Ask(question, detail)) await Act.Run(api, call, done, Reload);
        }
        if (m.Status == "invited" && !home)
        {
            row.Add(Kit.Busy("Accept", () => Act.Run(api, () => api.AcceptFriendly(id), "Invitation accepted", Reload), outline: true));
            row.Add(Kit.Button("Decline", () => Asked("Decline this friendly?", "The inviter gets its Tokens back.",
                async () => await api.DeclineFriendly(id), "Invitation declined"), outline: true));
        }
        if (m.Status == "accepted" && !mine)
            row.Add(Kit.Button("Confirm", () =>
            {
                if (!home && m.AwayPaid != true)
                    // the invitee's first confirmation pays its 60 (ADR-0377), in the payment dialog
                    PaymentDialog.Show($"Confirm the friendly against {m.HomeName}", null,
                        new Payment(api, new[] { ($"Your side of the friendly against {m.HomeName}", 60L) }, team.ClubId),
                        async () => await api.ConfirmFriendly(id), api, Reload);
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
                }, api, Reload);
            }, outline: true));
            row.Add(Kit.Button("Withdraw", () => Asked("Withdraw from this friendly?",
                "You get nothing back; the other side gets back all it paid.", async () => await api.WithdrawFriendly(id), "Withdrawn"), outline: true));
        }
    }
}

/// <summary>A Team's tactics: the options from the configuration and a Player per formation slot.</summary>
public sealed class TacticsEditor : VisualElement
{
    static readonly string[] Kinds = { "formation", "mentality", "pressing", "defensive_line", "width", "tempo", "passing" };

    readonly P11Rest api;
    readonly TeamOut team;
    readonly List<PlayerOut> players;
    readonly JToken config;
    readonly Action saved;
    readonly JObject t;
    readonly Dictionary<long, string> slots = new Dictionary<long, string>();

    public TacticsEditor(P11Rest api, TeamOut team, List<PlayerOut> players, JToken config, Action saved)
    {
        this.api = api;
        this.team = team;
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
        var row = new VisualElement();
        row.AddToClassList("cards");
        foreach (var k in Kinds)
        {
            var list = options?[k] as JArray ?? new JArray();
            var names = list.Select(o => (string)o["name"]).ToList();
            var ids = list.Select(o => (string)o["id"]).ToList();
            int at = ids.IndexOf((string)t[$"{k}_id"] ?? "");
            var pick = new DropdownField(Fmt.Words(k), names, at);
            pick.AddToClassList("tactic");
            string kind = k;
            pick.RegisterValueChangedCallback(e =>
            {
                int i = names.IndexOf(e.newValue);
                if (i < 0) return;
                t[$"{kind}_id"] = ids[i];
                if (kind == "formation") Draw(); // its slots differ
            });
            row.Add(pick);
        }
        page.Add(row);
        var formation = (string)t["formation_id"] ?? "4-4-2";
        var layout = config?["formation_slots"]?[formation] as JArray ?? new JArray();
        var choices = players.Select(p => $"{p.FirstName} {p.LastName} ({Fmt.Words(p.RoleId)}, {p.TotalScore})").ToList();
        foreach (var s in layout)
        {
            long slot = (long?)s["slot"] ?? 0;
            int at = slots.TryGetValue(slot, out var pid) ? players.FindIndex(p => p.Id == pid) : -1;
            var pick = new DropdownField($"{slot}. {Fmt.Words((string)s["role_id"])}", choices, at);
            pick.AddToClassList("slot");
            pick.RegisterValueChangedCallback(e =>
            {
                int i = choices.IndexOf(e.newValue);
                if (i >= 0) slots[slot] = players[i].Id;
            });
            page.Add(pick);
        }
        page.Add(Kit.Busy("Save the tactics", async () =>
        {
            var roles = layout.ToDictionary(s => (long?)s["slot"] ?? 0, s => (string)s["role_id"]);
            t["players"] = new JArray(slots.Where(e => roles.ContainsKey(e.Key)).Select(e => new JObject
            {
                ["slot"] = e.Key, ["player_id"] = e.Value, ["role_id"] = roles[e.Key], ["instruction_id"] = "", ["mark_player_id"] = "",
            }));
            await Act.Run(api, () => api.SetTactics(team.Id, t), "Tactics saved", saved);
        }));
        Add(page);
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
            page.Add(Kit.Text($"Started {drill.StartedAt}, ends by {drill.EndsAt}."));
            if (drill.Met is bool met) page.Add(Kit.Text(met ? $"Objective met: {drill.Successes} of {drill.Attempts}." : $"Objective missed: {drill.Successes} of {drill.Attempts}."));
        }
        page.Add(Kit.Heading("Purpose"));
        foreach (var p in config?["purposes"] as JArray ?? new JArray())
        {
            string id = (string)p["id"];
            var row = new VisualElement();
            row.AddToClassList("choice");
            if (purpose == id) row.AddToClassList("on");
            row.Add(Kit.Text((string)p["name"], "player-name"));
            row.Add(Kit.Text((string)p["objective"], "muted"));
            row.RegisterCallback<ClickEvent>(_ => { purpose = id; Redraw(); });
            page.Add(row);
        }
        page.Add(Kit.Heading($"Players ({chosen.Count})"));
        foreach (var p in players)
        {
            var box = new Toggle { text = $"{p.FirstName} {p.LastName}  ·  {Fmt.Words(p.RoleId)}, Condition {Fmt.Pct(Fmt.Billionths(p.Condition))}", value = chosen.Contains(p.Id) };
            box.AddToClassList("choice-box");
            string id = p.Id;
            box.RegisterValueChangedCallback(e => { if (e.newValue) chosen.Add(id); else chosen.Remove(id); Redraw(); });
            page.Add(box);
        }
        var run = Kit.Busy("Run the Drill", Start);
        run.SetEnabled(purpose != null && chosen.Count > 0);
        page.Add(run);
        return page;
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
        new Color32(0x66, 0xBB, 0x6A, 0xFF), new Color32(0x42, 0xA5, 0xF5, 0xFF), new Color32(0xFF, 0xA7, 0x26, 0xFF),
        new Color32(0xAB, 0x47, 0xBC, 0xFF), new Color32(0x26, 0xC6, 0xDA, 0xFF),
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
        if (p.TeamId != null) page.Add(Kit.Link("‹  Team", () => app.Open($"/teams/{p.TeamId}")));
        var categories = (d.config?["categories"] as JArray ?? new JArray())
            .Select(c => ((string)c["name"], (c["abilities"] as JArray ?? new JArray()).Select(a => ((string)a["id"], (string)a["name"])).ToList())).ToList();
        page.Add(Kit.Heading($"{p.FirstName} {p.LastName}"));
        var top = new VisualElement();
        top.AddToClassList("cards");
        top.Add(new FacePortrait(p.Face, 140));
        var facts = new VisualElement { style = { width = 360, marginLeft = 24 } };
        facts.Add(Detail("Role", $"{Fmt.Words(p.RoleId)} (best {Fmt.Words(p.BestRoleId)})"));
        var flag = TeamFlag.Of(p.Nationality, null, false);
        flag.style.width = 20;
        flag.style.height = 15;
        facts.Add(Kit.Row(Kit.Text("Nationality", "detail-name"), flag, Kit.Text(Countries.Name(p.Nationality))));
        facts.Add(Detail("Shirt", p.ShirtNumber?.ToString() ?? "-"));
        facts.Add(Detail("Score", $"{p.TotalScore}"));
        facts.Add(Detail("XP", $"{p.XpTotal}"));
        if (p.OnLoanTo != null) facts.Add(Detail("On loan", $"to Club {Fmt.Short(p.OnLoanTo)}"));
        top.Add(facts);
        page.Add(top);
        page.Add(Kit.Heading("Physical"));
        page.Add(Detail("Age", $"{Fmt.Years(p.Age ?? 0)} years"));
        page.Add(Detail("Height", $"{p.HeightCm} cm"));
        page.Add(Bar("Condition", (int)Math.Round(Fmt.Billionths(p.Condition) * 100), null));
        foreach (var (id, name) in categories.Where(c => c.Item1 == "Physical").SelectMany(c => c.Item2))
            page.Add(Bar(name, Ability(p.Abilities, id), CategoryColors[2]));
        page.Add(Kit.Heading("Abilities"));
        var abilities = new VisualElement();
        abilities.AddToClassList("cards");
        var axes = new List<(string, int, Color)>();
        for (int i = 0; i < categories.Count; i++)
            foreach (var (id, name) in categories[i].Item2) axes.Add((name, Ability(p.Abilities, id), CategoryColors[i % CategoryColors.Length]));
        abilities.Add(new AbilityRadar(axes, 520));
        for (int i = 0; i < categories.Count; i++)
        {
            var col = new VisualElement { style = { width = 280, marginRight = 24 } };
            var title = Kit.Text(categories[i].Item1, "category");
            title.style.color = CategoryColors[i % CategoryColors.Length];
            col.Add(title);
            foreach (var (id, name) in categories[i].Item2) col.Add(Bar(name, Ability(p.Abilities, id), CategoryColors[i % CategoryColors.Length]));
            abilities.Add(col);
        }
        page.Add(abilities);
        page.Add(Kit.Heading("Appearance"));
        page.Add(Kit.Text(FacePortrait.Appearance(p, Ability(p.Abilities, "strength")), "wrap"));
        foreach (var (k, v) in FacePortrait.Details(p.Face)) page.Add(Detail(k, v));
        if (d.club != null && d.club.Mine == true)
        {
            page.Add(Kit.Heading("Manage"));
            var moves = new VisualElement();
            moves.AddToClassList("cards");
            foreach (var t in (d.club.Teams ?? new List<TeamSummary>()).Where(t => t.Id != p.TeamId))
            {
                string teamId = t.Id, name = t.Name;
                moves.Add(Kit.Busy($"Move to {name}", () => Act.Run(api, () => api.MovePlayer(p.Id, new MoveIn { TeamId = teamId }), $"Moved to {name}", Reload), outline: true));
            }
            moves.Add(Kit.Busy("Release", () => Act.Run(api, () => api.Release(p.Id), "Released", Reload), outline: true));
            page.Add(moves);
            page.Add(Kit.Row(Kit.Button("List for sale", () => List(p, loan: false)), Kit.Button("List for loan", () => List(p, loan: true), outline: true)));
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

    static VisualElement Detail(string name, string value) => Kit.Row(Kit.Text(name, "detail-name"), Kit.Text(value));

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
        var row = Kit.Row(Kit.Text(name, "detail-name"), Kit.Text(value.ToString(), "bar-value"), track);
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

    public FacePortrait(JToken face, float size)
    {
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
        Box(0, 0, w, w, Hex(0x2A2B3D));
        Box(w * .18f, w * .86f, w * .64f, w * .14f, Hex(0x2E7D32)); // shoulders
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

    public AbilityRadar(List<(string, int, Color)> axes, float size)
    {
        this.axes = axes;
        style.width = size;
        style.height = size;
        style.flexShrink = 0;
        generateVisualContent += Paint;
        RegisterCallback<GeometryChangedEvent>(_ => Labels());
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
        float r = Mathf.Min(contentRect.width, contentRect.height) / 2 - 92;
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

    void Labels()
    {
        foreach (var l in Children().OfType<Label>().ToList()) l.RemoveFromHierarchy();
        int n = axes.Count;
        if (n < 3) return;
        var c = contentRect.center;
        float r = Mathf.Min(contentRect.width, contentRect.height) / 2 - 92;
        for (int i = 0; i < n; i++)
        {
            var (label, value, color) = axes[i];
            var at = Point(c, r + 14, i, n, 100);
            var l = new Label($"{label} <color=#{ColorUtility.ToHtmlStringRGB(color)}><b>{value}</b></color>") { enableRichText = true };
            l.AddToClassList("radar-label");
            l.style.position = Position.Absolute;
            l.style.left = at.x;
            l.style.top = at.y;
            float dx = at.x < c.x - 4 ? -100 : at.x > c.x + 4 ? 0 : -50, dy = at.y < c.y - 4 ? -100 : at.y > c.y + 4 ? 0 : -50;
            l.style.translate = new Translate(Length.Percent(dx), Length.Percent(dy));
            Add(l);
        }
    }
}
