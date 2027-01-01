using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine.UIElements;

/// <summary>First-club setup and the single-team manager's starting point.</summary>
static class ClubHome
{
    public static VisualElement Welcome(P11App app, VisualElement purchase)
    {
        var page = Kit.Page();
        var pitch = SportsUI.Group("home-welcome", new FootballArt(false), SportsUI.Group("home-shade"),
            Kit.Text("YOUR FIRST CLUB", "home-kicker"),
            Kit.Text("Build your squad", "page-title"),
            Kit.Text(ManagerGuide.Manager.Tip, "wrap"),
            Kit.Text(ManagerGuide.Club.Tip, "wrap"),
            Kit.Link("Manager’s handbook", () => HandbookDialog.Open()));
        var start = SportsUI.Group("home-start", Kit.Text("Club and first team", "player-name"), purchase);
        page.Add(SportsUI.Split(pitch, start, 53, 465));
        page.Add(Browse(app));
        return page;
    }

    static VisualElement Browse(P11App app)
    {
        var browse = Kit.Button("Watch matches", () => app.Open("/watch"), outline: true);
        return SportsUI.Group("home-browse", browse, Kit.Link("Open Wallet", () => app.Open("/wallet")));
    }

    // The club and its first team may become visible at different times during a paid setup.
    public static VisualElement Pending(P11App app, string id, Action reload)
    {
        var page = Kit.Page();
        var api = app.Session.Api;
        var status = Kit.Text("Request received. You can watch matches while we set up your squad.", "wrap");
        bool busy = false;
        Button check = null;
        check = Kit.Button("Check status", Check, outline: true);
        page.Add(SportsUI.Group("home-start", Kit.Title("Creating your club"), status, check));
        page.Add(Browse(app));
        async void Check()
        {
            if (busy || page.panel == null || app.ClubSetupId != id) return;
            busy = true;
            check.SetEnabled(false);
            try
            {
                var result = await api.SagaState(id);
                if (page.panel == null || app.ClubSetupId != id) return;
                if (result?.State == "failed" || result?.State == "done")
                {
                    app.ClubSetupId = null;
                    if (result.State == "failed")
                        Notices.Add("Club setup failed. " + (result.Reason ?? "Check your Wallet before trying again."), error: true);
                    else
                    {
                        AppAnalytics.For(api)?.Track("Onboarding:ClubCreated");
                        Notices.Add("Your club is ready.");
                    }
                    reload();
                }
                else status.text = "Setup is in progress. You can leave this page and check back on Home.";
            }
            catch (Exception)
            {
                status.text = "We couldn’t check your request. We’ll retry automatically. No need to pay again.";
            }
            finally { busy = false; check.SetEnabled(true); }
        }
        page.schedule.Execute(Check).Every(3000);
        return page;
    }

    static VisualElement OverviewHeader(string title, string link, Action open) =>
        SportsUI.Group("home-overview-head", Kit.Heading(title), Kit.Link(link + "  ›", open));

    static VisualElement CalendarRow(MatchOut match, string teamId)
    {
        bool home = match.HomeTeamId == teamId;
        string opponent = home ? match.AwayName : match.HomeName;
        var flag = home ? TeamFlag.Club(match.AwayTeamId, opponent, match.AwayCountry, match.AwayFlag?.ToString())
            : TeamFlag.Club(match.HomeTeamId, opponent, match.HomeCountry, match.HomeFlag?.ToString());
        var name = Kit.Text(opponent ?? "Opponent TBD", "home-opponent");
        name.enableRichText = false;
        bool timed = Fmt.ServerTime(match.KickoffAt, out var time);
        var date = SportsUI.Group("home-date", Kit.Text(timed ? time.LocalDateTime.ToString("ddd d MMM") : "Kickoff", "activity-hint"),
            Kit.Text(timed ? time.LocalDateTime.ToString("HH:mm") : "TBD", "numeric"));
        var competition = SportsUI.Group("home-venue", Kit.Text(SportsUI.Words(match.Kind), "activity-hint"),
            Kit.Text(home ? "Home" : "Away", "activity-hint"));
        return SportsUI.Group("home-calendar-row", date, flag, name, competition);
    }

    public static VisualElement Dashboard(P11App app, ClubOut club, Action reload, ScrollView page, bool? activityOpen, Action<bool> remember)
    {
        page.AddToClassList("manager-home");
        var team = club.Teams.FirstOrDefault(t => t.Kind == "main") ?? club.Teams[0];
        var api = app.Session.Api;
        var session = app.Session;
        var head = Head.Of("Home", reload);
        head.AddToClassList("manager-head");
        void OpenLeague() => app.Open("/leagues");
        var league = Kit.Link("My league", OpenLeague);
        var standings = SportsUI.Group("home-standings");
        bool wide = false;
        List<StandingRow> nearby = null;
        void ShowStandings()
        {
            if (!wide || nearby == null || standings.childCount > 0) return;
            standings.AddToClassList("published");
            standings.Add(OverviewHeader("League standings", "Full table", OpenLeague));
            standings.Add(LeaguesPage.StandingsTable(nearby, new HashSet<string> { team.Id }));
        }
        async void LeaguePosition()
        {
            if (string.IsNullOrEmpty(club.Country)) return;
            try
            {
                var levels = await api.CountryLeague(club.Country);
                if (page.panel == null || app.Session != session || levels == null) return;
                league.tooltip = "My league · " + Countries.Name(club.Country);
                var level = levels.FirstOrDefault(l => l.Standings?.Any(r => r.TeamId == team.Id) == true);
                if (level == null) return;
                var ranked = level.Standings.Where(r => r.Position > 0).OrderBy(r => r.Position).ToList();
                int index = ranked.FindIndex(r => r.TeamId == team.Id);
                if (index < 0) return;
                league.text = $"{club.Country} · #{ranked[index].Position}";
                // Keep five rows even when our club is at either end of its division.
                int start = Math.Max(0, Math.Min(index - 2, ranked.Count - 5));
                nearby = ranked.Skip(start).Take(5).ToList();
                ShowStandings();
            }
            catch (Exception) { /* Keep My league available for retry. */ }
        }
        head.Insert(2, league);
        head.Insert(3, Kit.Link("All cups", () => app.ShowPage(4, new LeaguesPage(app, cups: true))));
        page.Add(head);
        var own = FriendlyDialogs.OwnTeams(new[] { club });
        var guide = new GettingStarted(app, team.Id, Open,
            () => FriendlyDialogs.PlayBot(api, own.Where(t => t.Id == team.Id).ToList(), reload), OpenLeague);
        page.Add(guide);
        var actions = SportsUI.Group("home-actions");
        void Open(int tab) => app.ShowPage(AppFrame.IndexOf("clubs"),
            new TeamPage(app, team.Id, tab, fromHome: true, homeClub: club));
        Label Shortcut(int tab, string title, string icon)
        {
            var button = new Button(() => Open(tab)) { tooltip = title, name = "home-" + title.ToLowerInvariant() };
            button.AddToClassList("home-shortcut");
            button.Add(P11Icons.Of(icon, 22));
            var detail = Kit.Text("", "home-progress");
            detail.style.display = DisplayStyle.None;
            button.Add(SportsUI.Group("home-shortcut-text", Kit.Text(title), detail));
            actions.Add(button);
            return detail;
        }
        Shortcut(0, "Players", "group");
        var tactics = Shortcut(1, "Tactics", "formation");
        Shortcut(2, "Matches", "calendar");
        var drill = Shortcut(3, "Training", "passing");
        var draft = app.DraftFor(team.Id);
        var training = app.TrainingFor(team.Id);
        void Progress()
        {
            tactics.text = draft.Saving ? "Saving…" : draft.Dirty ? "Unsaved" : "";
            tactics.style.display = tactics.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            drill.text = training.Starting ? "Starting…" : training.Entries.Count == 0 ? "" :
                training.Entries.Any(e => e.Drill.State != "settled") ? "Check status" : "See result";
            drill.style.display = drill.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
        page.RegisterCallback<AttachToPanelEvent>(_ =>
        {
            draft.Changed += Progress;
            training.Changed += Progress;
            Progress();
        });
        page.RegisterCallback<DetachFromPanelEvent>(_ =>
        {
            draft.Changed -= Progress;
            training.Changed -= Progress;
        });
        void Play() => FriendlyDialogs.PlayBot(api, own, reload);
        void Invite() => FriendlyDialogs.Invite(api, own, reload);
        var content = SportsUI.Group("home-fixtures", Kit.Wait("Checking fixtures…"));
        var alert = Kit.Text("", "home-stale");
        Button retry = null;
        retry = Kit.Button("Retry", Refresh, outline: true);
        var failure = SportsUI.Group("home-offline", alert, retry);
        failure.style.display = DisplayStyle.None;
        var health = SportsUI.Group("home-health");
        var main = SportsUI.Group("home-main", failure, content, health, actions, standings);
        var fixturesList = SportsUI.Group("home-dates");
        var calendar = SportsUI.Group("home-calendar",
            OverviewHeader("Coming up", "All matches", () => Open(2)), fixturesList);
        calendar.style.display = DisplayStyle.None;
        IEnumerable<MatchOut> upcoming = Enumerable.Empty<MatchOut>();
        void ShowCalendar()
        {
            fixturesList.Clear();
            if (wide)
                foreach (var match in upcoming) fixturesList.Add(CalendarRow(match, team.Id));
            calendar.style.display = fixturesList.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
        var invites = SportsUI.Group("home-invites");
        Button invitation = null;
        var offers = SportsUI.Group("home-offers");
        var attention = SportsUI.Group("home-attention", Kit.Heading("Needs attention"), invites, offers);
        void Attention() => attention.style.display =
            invites.childCount + offers.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        Attention();

        var replay = SportsUI.Group("home-last");
        var cups = SportsUI.Group("home-cup");
        var play = SportsUI.Group("home-play", Kit.Button("Invite a team", Invite, outline: true),
            Kit.Button("Play a bot now", Play, outline: true));
        SportsUI.Columns(play, 2, 128, 8);
        var place = Countries.Caption(api, club.Country, "muted", string.IsNullOrEmpty(club.City) ? "" : club.City + ", ");
        var activity = SportsUI.Group("activity-list", replay, cups, play,
            Kit.Row(place, Kit.Link("Club details", () => app.Open("/clubs/" + club.Id))));
        activity.style.display = DisplayStyle.None;
        var toggle = new Button { name = "club-activity" };
        toggle.AddToClassList("activity-toggle");
        toggle.Add(SportsUI.Group("activity-copy", Kit.Text("Club activity", "activity-title"),
            Kit.Text("Results, cups and friendlies", "activity-hint")));
        toggle.Add(P11Icons.Of("down", 18));
        bool expanded = false;
        void SetActivity(bool show)
        {
            expanded = show;
            toggle.EnableInClassList("expanded", expanded);
            activity.style.display = expanded ? DisplayStyle.Flex : DisplayStyle.None;
            if (expanded && cups.childCount == 0)
                cups.Add(new Loaded<List<CupOut>>(api.Cups, list =>
                {
                    var cup = list?.FirstOrDefault(LeaguesPage.Available);
                    if (cup == null) return Kit.Link("Browse cups", () => app.ShowPage(4, new LeaguesPage(app, cups: true)));
                    var summary = Kit.Text(LeaguesPage.Places(cup), "muted");
                    summary.RegisterCallbackOnce<AttachToPanelEvent>(async _ =>
                    {
                        var fee = await LeaguesPage.EntryFee(api, cup.FeeItem);
                        if (fee != null) summary.text += " · " + Fmt.Tokens(fee.Value);
                    });
                    return SportsUI.Group("home-cup-details", summary, Kit.Button("Review entry · " + cup.Name, () => LeaguesPage.ShowCupEntry(api, cup,
                        new List<(ClubOut, TeamSummary)> { (club, team) }, reload), outline: true));
                }, "Checking cups…"));
        }
        toggle.clicked += () =>
        {
            activityOpen = !expanded;
            remember(activityOpen.Value);
            SetActivity(activityOpen.Value);
        };
        var side = SportsUI.Group("home-side", attention, calendar, toggle, activity);
        var dashboard = SportsUI.Split(main, side, 55, 730);
        if (activityOpen == true) SetActivity(true);
        dashboard.RegisterCallback<GeometryChangedEvent>(_ =>
        {
            bool roomy = dashboard.contentRect.width >= 900;
            if (roomy == wide) return;
            wide = roomy;
            dashboard.EnableInClassList("wide-home", wide);
            ShowStandings();
            ShowCalendar();
            if (!activityOpen.HasValue) SetActivity(wide);
        });
        page.Add(dashboard);

        // Independent, optional summaries. A slow service must never block the shortcuts or live score.
        bool Current() => page.panel != null && app.Session == session;
        string nextKind = null;
        Button forfeit = null;
        long fitCount = 0;
        void RiskText()
        {
            if (forfeit == null) return;
            var consequence = nextKind == "friendly" ? "the friendly is withdrawn" :
                nextKind is "league" or "cup" ? "you forfeit" : "you risk a forfeit or friendly withdrawal";
            forfeit.text = $"Forfeit risk · {fitCount} fit · Review squad  ›\nWithout 11 fit at kick-off, {consequence}.";
        }
        async void CheckFitness()
        {
            try
            {
                var info = await api.GetTeam(team.Id);
                if (!Current()) return;
                void Alert(string text, Action action, bool critical = false, bool ready = false)
                {
                    var link = Kit.Link(text, action);
                    link.enableRichText = false;
                    link.AddToClassList("health-alert");
                    link.EnableInClassList("critical", critical);
                    link.EnableInClassList("ready", ready);
                    health.Add(link);
                    health.Add((critical ? ManagerGuide.Forfeit : ManagerGuide.Fitness).Icon());
                    if (critical) forfeit = link;
                }
                if (info?.Fit == null)
                {
                    Alert("Fitness unavailable · Review squad  ›", () => Open(0));
                    return;
                }
                if (info.Fit < Fitness.FieldNeeds)
                {
                    main.Insert(1, health);
                    fitCount = info.Fit.Value;
                    Alert("", () => Open(0), true);
                    RiskText();
                    return;
                }
                if (draft.Saving) return;
                bool thin = info.Fit < Fitness.WarnUnder;
                string prefix = (thin ? $"Thin squad · {info.Fit} fit · " : "") + (draft.Dirty ? "Draft · " : "");
                void Unknown() => Alert(thin ? $"Thin squad · {info.Fit} fit · Review squad  ›" :
                    "Lineup unverified · Check tactics  ›", () => Open(thin ? 0 : 1));

                var slots = new HashSet<long>();
                var xi = new HashSet<string>();
                bool Valid(long slot, string player) => slot >= 1 && slot <= Fitness.FieldNeeds &&
                    !string.IsNullOrWhiteSpace(player) && slots.Add(slot) && xi.Add(player);
                bool valid = draft.Dirty ? draft.Slots.All(p => Valid(p.Key, p.Value)) :
                    info.Tactics is JObject tacticsData && tacticsData["players"] is JArray rows &&
                    rows.All(p => p is JObject && p["slot"]?.Type == JTokenType.Integer &&
                        p["player_id"]?.Type == JTokenType.String && long.TryParse((string)p["slot"], out var slot) &&
                        Valid(slot, (string)p["player_id"]));
                if (!valid) { Unknown(); return; }
                if (xi.Count < Fitness.FieldNeeds)
                {
                    Alert($"{prefix}Open position · {xi.Count} of {Fitness.FieldNeeds} selected · Fill lineup  ›", () => Open(1));
                    return;
                }

                List<PlayerOut> roster;
                try { roster = await api.TeamPlayers(team.Id); }
                catch (Exception) { roster = null; }
                if (!Current() || draft.Saving) return;
                var starters = roster?.Where(p => p != null && xi.Contains(p.Id)).ToList();
                bool Known(PlayerOut p) => long.TryParse(p.Condition, out var n) && n >= 0 && n <= 1_000_000_000;
                var starter = starters?.Where(p => Known(p) && SquadSelection.Tired(p))
                    .OrderBy(p => Fmt.Billionths(p.Condition)).FirstOrDefault();
                if (starter != null)
                    Alert($"{prefix}{starter.LastName} needs rest · {Fmt.Condition(Fmt.Billionths(starter.Condition))} · Compare  ›",
                        () => app.ShowPage(7, new TeamPage(app, team.Id, 1, fromHome: true, homeClub: club, comparePlayer: starter.Id)));
                else if (draft.Dirty)
                    Alert((thin ? $"{info.Fit} fit · " : "") + "Unsaved lineup · Review and save  ›", () => Open(1));
                else if (thin || starters == null || starters.Count != xi.Count || !xi.SetEquals(starters.Select(p => p.Id)) ||
                    !starters.All(Known)) Unknown();
                else
                {
                    AppAnalytics.For(api)?.Once("Onboarding:FirstTeamReady");
                    Alert("All 11 starters fit · View lineup  ›", () => Open(1), ready: true);
                }
            }
            catch (Exception) { /* The full squad has its own retry. */ }
        }
        async void CheckOffers()
        {
            try
            {
                var listings = await api.Listings();
                if (!Current() || listings == null) return;
                var mine = listings.Where(l => l.SellerClubId == club.Id && l.Status == "open").ToList();
                bool complete = listings.Count < MarketInbox.ListingLimit;
                string first = null;
                int count = 0;
                // Home only needs a teaser for large inboxes. Let Offers finish the full review.
                bool ReadMore() => Current() && (mine.Count <= MarketInbox.PreviewLimit || first == null);
                await MarketInbox.Read(api, mine, ReadMore, (listing, received) =>
                {
                    if (received == null) { complete = false; return; }
                    count += received.Count(o => o.Status == "open");
                    var bid = received.Where(o => o.Status == "open").OrderByDescending(o => o.Price).FirstOrDefault();
                    if (bid == null || first != null) return;
                    first = listing.Id;
                    app.OfferAvailable(true, first);
                    string amount = bid.Price is long price ? " · " + Fmt.Tokens(price) : "";
                    var link = Kit.Link("Offer for " + listing.PlayerName + amount + "   ›",
                        () => app.ShowPage(5, new MarketPage(app, listing.Id)));
                    link.enableRichText = false;
                    link.RegisterCallbackOnce<AttachToPanelEvent>(async _ =>
                    {
                        var buyer = await MarketInbox.BuyerName(api, bid.BuyerClubId);
                        if (buyer != null && Current()) link.text = $"Offer for {listing.PlayerName}  ›\n{buyer}{amount}";
                    });
                    offers.Add(link);
                    Attention();
                });
                if (!Current()) return;
                if (complete && (mine.Count <= MarketInbox.PreviewLimit || first == null)) app.OfferAvailable(count > 0, first, count);
                else if (first == null) app.OfferAvailable(app.PendingListing != null, app.PendingListing);
            }
            catch (Exception) { /* Never report an empty inbox based on an unavailable service. */ }
        }
        // Let immediate navigation leave Home before starting secondary service reads.
        page.schedule.Execute(() =>
        {
            if (!Current()) return;
            CheckFitness();
            CheckOffers();
            LeaguePosition();
        }).StartingIn(300);

        async void Refresh()
        {
            retry.SetEnabled(false);
            try { await app.Fixtures.Read(session, team.Id); }
            catch (Exception) { /* Feed sends a missing result to show the inline recovery action. */ }
            finally { retry.SetEnabled(true); }
        }
        (string id, string status, string kickoff, string invites, string last, string homeFlag, string awayFlag)? shown = null;
        Label homeScore = null, awayScore = null, liveKind = null;
        Button liveAction = null;
        string competition = null;
        DateTime? lastUpdated = null;
        void ShowScoreState(bool stale)
        {
            if (liveKind == null) return;
            liveKind.text = (stale ? "LAST SCORE" : "LIVE") + "   ·   " + competition;
            liveKind.EnableInClassList("home-live", !stale);
            liveKind.EnableInClassList("home-cached", stale);
            if (liveAction.enabledSelf) liveAction.text = stale ? "Open match" : "Watch live";
        }
        page.RegisterCallback<AttachToPanelEvent>(_ =>
        {
            app.Fixtures.Updated += Update;
            Refresh();
        });
        page.RegisterCallback<DetachFromPanelEvent>(_ => app.Fixtures.Updated -= Update);

        // Update the score in place. A timer should never take focus from an action or reset scroll.
        void Update(P11Session source, string id, List<MatchOut> fixtures)
        {
            if (source != session || source != app.Session || id != team.Id) return;
            if (fixtures == null)
            {
                if (shown == null) content.Clear();
                ShowScoreState(true);
                alert.text = lastUpdated == null ? "Fixtures unavailable." :
                    $"Update failed · Last updated {lastUpdated:HH:mm:ss}";
                failure.style.display = DisplayStyle.Flex;
                return;
            }
            lastUpdated = DateTime.Now;
            failure.style.display = DisplayStyle.None;
            ShowScoreState(false);
            guide.Fixtures(fixtures);
            var live = fixtures.FirstOrDefault(m => m.Status == "live");
            DateTimeOffset Time(MatchOut m) => Fmt.ServerTime(m.KickoffAt, out var time) ? time : DateTimeOffset.MinValue;
            var scheduled = fixtures.Where(m => m.Status == "scheduled").OrderBy(Time).ToList();
            var next = scheduled.FirstOrDefault();
            var last = fixtures.Where(m => m.Status == "finished").OrderByDescending(Time).FirstOrDefault();
            var top = live ?? next ?? last;
            // Later fixtures can change even when the featured match has not changed.
            upcoming = scheduled.Where(m => m != top && (m.HomeTeamId == team.Id || m.AwayTeamId == team.Id)).Take(3);
            if (wide) ShowCalendar();
            var open = Invitations.Open(fixtures, team.Id);
            nextKind = next?.Kind;
            RiskText();
            if (live != null) app.LiveSignal(true);
            var pending = open.Where(m => InvitationsPage.NeedsReply(m, team.Id)).ToList();
            app.InvitationCount(pending.Count);
            var opponents = pending.Select(m => m.HomeTeamId == team.Id ? m.AwayName : m.HomeName)
                .Where(name => !string.IsNullOrWhiteSpace(name)).Take(2);
            string names = string.Join(", ", opponents);
            var key = (top?.Id, top?.Status, top?.KickoffAt, $"{pending.Count}:{names}", last?.Id,
                top?.HomeFlag?.ToString(), top?.AwayFlag?.ToString());
            if (shown == key)
            {
                if (homeScore != null) homeScore.text = top?.HomeGoals?.ToString() ?? "–";
                if (awayScore != null) awayScore.text = top?.AwayGoals?.ToString() ?? "–";
                return;
            }
            shown = key;
            homeScore = awayScore = liveKind = null;
            liveAction = null;
            var feature = SportsUI.Group("home-feature", new FootballArt(false), SportsUI.Group("home-shade"));
            if (top == null)
            {
                bool resume = draft.Dirty || draft.Saving;
                bool drills = training.Entries.Count > 0;
                feature.Add(Kit.Text(resume ? "TACTICS" : drills ? "TRAINING" : "FRIENDLIES", "home-kicker"));
                feature.Add(Kit.Text(resume ? "Review your lineup" : drills ? "Check your drill" : "No match scheduled", "page-title"));
                if (resume) feature.Add(Kit.Button("Open Tactics", () => Open(1)));
                else if (drills) feature.Add(Kit.Button("Open Training", () => Open(3)));
                else feature.Add(Kit.Button("Invite a team", Invite));
            }
            else
            {
                string status = live != null ? "LIVE" : next != null ? "NEXT MATCH" : "LAST RESULT";
                var kind = Kit.Text($"{status}   ·   {top.Kind?.ToUpperInvariant()}", "home-kicker");
                kind.EnableInClassList("home-live", live != null);
                feature.Add(kind);
                VisualElement Side(string country, string id, string name, string design)
                {
                    var copy = Kit.Text(name, "match-name");
                    copy.tooltip = name;
                    copy.enableRichText = false;
                    return SportsUI.Group("match-team", TeamFlag.Club(id, name, country,
                        design ?? (id == team.Id ? club.Flag?.ToString() : null),
                        id == team.Id && club.Kit is Newtonsoft.Json.Linq.JObject kit ? (string)kit["primary"] : null), copy);
                }
                VisualElement center;
                if (next == top)
                {
                    bool timed = Fmt.ServerTime(top.KickoffAt, out var time);
                    center = SportsUI.Group("match-center",
                        Kit.Text(timed ? time.LocalDateTime.ToString("ddd d MMM") : "Kickoff", "activity-hint"),
                        Kit.Text(timed ? time.LocalDateTime.ToString("HH:mm") : "TBD", "kick-time"),
                        Kit.Text("Local time", "activity-hint"));
                }
                else
                {
                    homeScore = Kit.Text(top.HomeGoals?.ToString() ?? "–", "fixture-goals");
                    awayScore = Kit.Text(top.AwayGoals?.ToString() ?? "–", "fixture-goals");
                    center = SportsUI.Group("match-score", homeScore, Kit.Text("–"), awayScore);
                }
                feature.Add(SportsUI.Group("match-pair", Side(top.HomeCountry, top.HomeTeamId, top.HomeName, top.HomeFlag?.ToString()),
                    center, Side(top.AwayCountry, top.AwayTeamId, top.AwayName, top.AwayFlag?.ToString())));
                if (live != null)
                {
                    liveKind = kind;
                    competition = top.Kind?.ToUpperInvariant();
                    var action = Kit.Button("Watch live", null);
                    action.clicked += async () =>
                    {
                        if (!action.enabledSelf) return;
                        var restore = Kit.BeginWorking(action, "Working…");
                        try { await app.OpenMatchById(live.Id); }
                        finally
                        {
                            restore();
                            if (action == liveAction) ShowScoreState(kind.ClassListContains("home-cached"));
                        }
                    };
                    feature.Add(liveAction = action);
                }
                else if (next == null)
                {
                    var result = SportsUI.Group("home-result",
                        Kit.Busy("Watch replay", () => app.OpenMatchById(last.Id)),
                        Kit.Link("View results", () => Open(2)));
                    feature.Add(result);
                }
            }
            if (pending.Count == 0) invitation?.RemoveFromHierarchy();
            else
            {
                invitation ??= Kit.Link("", () => app.Open("/invitations"));
                invitation.enableRichText = false;
                invitation.text = $"Invitations ({pending.Count})" + (names.Length == 0 ? "" : $" · {names}  ›");
                if (invitation.parent == null) invites.Add(invitation);
            }
            Attention();
            replay.Clear();
            if (last != null && top != last)
            {
                var link = Kit.Busy($"Replay · {last.HomeName} {last.HomeGoals} – {last.AwayGoals} {last.AwayName}",
                    () => app.OpenMatchById(last.Id), outline: true);
                link.enableRichText = false;
                replay.Add(link);
            }
            play[0].style.display = top == null && !draft.Dirty && !draft.Saving && training.Entries.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            var focus = page.panel?.focusController.focusedElement as Button;
            string keep = focus != null && content.Contains(focus) ? focus.text : null;
            content.Clear();
            content.Add(feature);
            if (keep != null)
                (content.Query<Button>().ToList().FirstOrDefault(b => b.text == keep) ?? actions.Q<Button>("home-matches")).Focus();
        }
        return page;
    }
}
