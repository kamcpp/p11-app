// The Wallet, Leagues and Cups, Market and Account pages (steps 1.6.5b4 to 1.6.5b6), as the web's
// (webapp/lib/src/wallet_screen.dart, competition_screen.dart, market_screen.dart, home_screen.dart): every wait shown,
// every outcome a notification; buying Tokens a fake payment as on the web (ADR-0299).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;
using RestMe = P11.Protocol.Rest.Me;

/// <summary>A page's head: its heading, the refresh, more on the right.</summary>
static class Head
{
    public static VisualElement Of(string title, Action refresh, params VisualElement[] more)
    {
        var head = Kit.Row(Kit.Title(title));
        head.AddToClassList("page-head");
        head.Add(new VisualElement { style = { flexGrow = 1 } });
        if (refresh != null)
        {
            var r = P11Icons.Action(P11Icons.Refresh, "Refresh", () => refresh());
            head.Add(r);
        }
        foreach (var m in more) head.Add(m);
        return head;
    }
}

/// <summary>The ledger, newest first, 15 changes a page (kam: "the ledger must be paginated, showing the last 15 in each
/// page"). A page asks for one change more than it shows, to know whether another follows.</summary>
public sealed class LedgerList : VisualElement
{
    public const int PageSize = 15;
    readonly P11Rest api;
    readonly Dictionary<string, string> clubs;
    readonly Label range = new Label();
    readonly VisualElement pager = SportsUI.Group("pager"), rows = new VisualElement();
    readonly Button prev, next;
    readonly List<long> offsets = new() { 0 };
    int page;
    bool turning;

    // Keep personal entries and the active club in server order. Hidden rows still consume server offsets.
    internal static async Task<List<LedgerEntry>> Read(P11Rest api, Dictionary<string, string> clubs, long offset = 0)
    {
        var entries = new List<LedgerEntry>();
        var seen = new HashSet<string>();
        int limit = PageSize + 1, visible = 0;
        while (true)
        {
            var batch = await api.LedgerEntries(limit: limit, offset: offset) ??
                throw new InvalidOperationException("Ledger unavailable.");
            foreach (var e in batch)
            {
                if (e.Id != null && !seen.Add(e.Id)) return entries;
                entries.Add(e);
                if (e.ClubId == null || clubs.ContainsKey(e.ClubId)) visible++;
                if (visible > PageSize) return entries;
            }
            if (batch.Count < limit || batch.All(e => e.Id == null)) return entries;
            offset += batch.Count;
            limit = 100;
        }
    }

    public LedgerList(P11Rest api, List<LedgerEntry> first, Dictionary<string, string> clubs)
    {
        this.api = api;
        this.clubs = clubs;
        prev = P11Icons.Action("back", "Newer changes", () => Turn(-1));
        next = P11Icons.Action("next", "Older changes", () => Turn(1));
        pager.Add(range);
        pager.Add(prev);
        pager.Add(next);
        var heading = Kit.Heading("Ledger");
        heading.style.flexGrow = 1;
        var head = SportsUI.Group("ledger-head", heading, pager);
        head.style.flexDirection = FlexDirection.Row;
        head.style.alignItems = Align.Center;
        Add(head);
        Add(rows);
        Show(first);
    }

    async void Turn(int delta)
    {
        if (turning) return;
        turning = true;
        prev.SetEnabled(false);
        next.SetEnabled(false);
        int to = Math.Max(0, page + delta);
        var got = await Act.Run(api, () => Read(api, clubs, offsets[to]));
        turning = false;
        if (got != null) page = to;
        Show(got ?? shown);
    }

    List<LedgerEntry> shown;

    void Show(List<LedgerEntry> entries)
    {
        shown = entries;
        var visible = entries.Where(e => e.ClubId == null || clubs.ContainsKey(e.ClubId)).Take(PageSize + 1).ToList();
        int count = Math.Min(PageSize, visible.Count);
        bool more = visible.Count > PageSize;
        if (offsets.Count > page + 1) offsets.RemoveRange(page + 1, offsets.Count - page - 1);
        if (more) offsets.Add(offsets[page] + entries.IndexOf(visible[PageSize]));
        range.text = count == 0 ? "" : $"{page * PageSize + 1}–{page * PageSize + count}";
        prev.SetEnabled(page > 0);
        next.SetEnabled(more);
        pager.style.display = page > 0 || more ? DisplayStyle.Flex : DisplayStyle.None;
        rows.Clear();
        if (count == 0) rows.Add(Kit.Text("No transactions yet.", "muted"));
        foreach (var e in visible.Take(PageSize)) rows.Add(Row(e));
    }

    VisualElement Row(LedgerEntry e)
    {
        var row = new VisualElement();
        row.AddToClassList("ledger");
        long earned = e.EarnedDelta ?? 0, bought = e.BoughtDelta ?? 0;
        var detail = SportsUI.Group("ledger-detail", Kit.Text(SportsUI.Words(e.Reason), "player-name"));
        row.Add(detail);
        var changes = SportsUI.Group("ledger-deltas");
        foreach (var (amount, type) in new[] { (earned, "earned"), (bought, "bought") })
        {
            var value = Kit.Text($"{amount:+#,0;-#,0;0} {type}", "numeric");
            value.EnableInClassList("credit", amount > 0);
            value.EnableInClassList("debit", amount < 0);
            changes.Add(value);
        }
        row.Add(changes);
        detail.Add(Kit.Text($"{Fmt.LocalTime(e.CreatedAt)}  {(e.ClubId == null ? "Wallet" : clubs.TryGetValue(e.ClubId, out var cn) ? cn : Fmt.Short(e.ClubId))}", "muted"));
        return row;
    }
}

/// <summary>The Wallet: the balances, investing, the monthly plan, moving Tokens, the ledger.</summary>
public sealed class WalletPage : VisualElement, IReloads
{
    readonly P11Rest api;
    WalletActions.TransferReview pendingReview;
    readonly Loaded<(WalletOut w, List<ClubOut> clubs)> loaded;
    readonly Label combined = Kit.Text("", "wallet-combined");
    public WalletPage(P11App app, string previous = "Home")
    {
        api = app.Session.Api;
        Add(SportsUI.Group("wallet-back", Kit.Link("‹  Back to " + previous, () => app.GoBack()), combined));
        style.flexGrow = 1;
        loaded = new Loaded<(WalletOut, List<ClubOut>)>(async () =>
        {
            var wallet = await api.Wallet();
            if (!Verified(wallet?.Wallet))
                throw new InvalidOperationException("Couldn’t verify your Wallet balance.");
            List<ClubOut> clubs = null;
            try { clubs = await api.ManagerClubs(); }
            catch (Exception) { /* Keep balances and monthly controls available without club names. */ }
            return (ActiveClub.Funds(wallet, clubs?.FirstOrDefault()?.Id), clubs);
        }, Build, "Loading the Wallet…", "Couldn’t load your balances. Try again shortly.");
        Add(loaded);
    }

    internal static bool Verified(BalanceOut b) => b?.Total >= 0 && b.Earned >= 0 && b.Bought >= 0 &&
        b.Total - b.Earned == b.Bought;

    public void Reload()
    {
        // Keep the current view visible during refresh without allowing another submission from it.
        combined.text = "";
        loaded.Q(className: "wallet-page")?.SetEnabled(false);
        loaded.Reload();
    }

    internal static bool LargeAmount(BalanceOut b) => (b?.Total ?? 0) >= 100000 || (b?.Earned ?? 0) >= 100000 ||
        (b?.Bought ?? 0) >= 100000;

    /// <summary>A balance, its total large (kam, 2026-12-23: "use a bigger font to show the wallet balance"): the
    /// Wallet's largest, each Club's a size smaller.</summary>
    static VisualElement Balance(string name, BalanceOut b, bool wallet = false)
    {
        var row = SportsUI.Group("token-card");
        bool large = LargeAmount(b);
        row.EnableInClassList("large-balance", large);
        row.EnableInClassList("wallet-total", wallet);
        if (wallet)
        {
            row.Add(TeamArt.Image("coin", "wallet-coin"));
            row.RegisterCallback<GeometryChangedEvent>(e =>
            {
                row.EnableInClassList("compact-balance", e.newRect.width < 340);
                bool corner = e.newRect.width < 265 || (large && e.newRect.width < 500);
                row.EnableInClassList("tiny-balance", corner);
                row.style.paddingRight = corner ? 10 : e.newRect.width * .31f;
            });
        }
        else FootballArt.Pitch(row);
        row.Add(SportsUI.Group("money-title", P11Icons.Of(wallet ? P11Icons.Wallet : P11Icons.Clubs, 22),
            Kit.Text(name, "player-name")));
        if (!Verified(b))
        {
            row.Add(Kit.Text("Balance unavailable", "wrap"));
            return row;
        }
        row.Add(Kit.Text(Fmt.Tokens(b.Total.Value), "token-value"));
        row.Add(SportsUI.Group("funds", SportsUI.Metric("Earned", $"{b?.Earned ?? 0:N0}"),
            SportsUI.Metric("Bought", $"{b?.Bought ?? 0:N0}")));
        return row;
    }

    VisualElement Build((WalletOut w, List<ClubOut> clubs) d)
    {
        var names = new Dictionary<string, string>();
        if (d.clubs != null)
            foreach (var club in d.clubs)
                if (club?.Id != null) names[club.Id] = club.Name;
        var page = Kit.Page();
        page.AddToClassList("wallet-page");
        page.RegisterCallbackOnce<AttachToPanelEvent>(_ => page.GetFirstAncestorOfType<AppFrame>()?.ShowTotal(d.w));
        page.Add(Head.Of("Wallet", Reload));
        combined.text = AppFrame.Total(d.w) is long sum && d.w.Clubs?.Count > 0 ? $"Total · {sum:N0}" : "";
        var total = Balance("Personal Wallet", d.w.Wallet, wallet: true);
        var balances = SportsUI.Group("balances");
        foreach (var b in d.w?.Clubs ?? new List<BalanceOut>())
            balances.Add(Balance(names.TryGetValue(b.ClubId ?? "", out var n) ? n : $"Club {Fmt.Short(b.ClubId)}", b));
        SportsUI.Columns(balances, 2, d.w?.Clubs?.Any(LargeAmount) == true ? 268 : 142, gap: 8);
        var summary = SportsUI.Group("wallet-summary", total, balances);
        var investment = SportsUI.Group("investment", Kit.Heading("Invest"));
        var transfers = SportsUI.Group("wallet-transfers");
        var history = SportsUI.Group("wallet-history");
        history.RegisterCallback<GeometryChangedEvent>(e =>
            history.EnableInClassList("wide-ledger", e.newRect.width >= 560));
        bool canMove = d.clubs?.Count != 0;
        var move = Disclosure(page, transfers, "wallet-move", "Move Tokens", "Close transfer", primary: true,
            expanded: pendingReview != null || d.clubs == null);
        var invest = Disclosure(page, investment, "wallet-invest", "Invest once or monthly", "Close investment", primary: false,
            expanded: d.w.Plan != null);
        page.Add(canMove ? SportsUI.Split(summary, move, 50, 780) : summary);
        page.Add(SportsUI.Split(invest, history, 50, 780));
        investment.Add(new Loaded<PricesOut>(async () =>
        {
            var price = await api.Prices();
            if (price?.TokensPerEur is not > 0 || price.MinPurchaseEur is not > 0 ||
                price.MaxPurchaseEur == null || price.MaxPurchaseEur < price.MinPurchaseEur)
                throw new InvalidOperationException("Investment rates unavailable.");
            return price;
        }, pr => Investment(d.w.Plan, pr), "Checking investment rates…", "Investment rates are temporarily unavailable."));
        WalletActions.MonthlyPlan(investment, api, d.w.Plan, Reload);
        if (d.clubs == null)
        {
            transfers.Add(Kit.Text("Couldn’t load your club for transfers.", "wrap"));
            transfers.Add(Kit.Button("Refresh club", Reload, outline: true));
        }
        else if (d.clubs.Count > 0)
        {
            var previous = pendingReview;
            pendingReview = null;
            WalletActions.Transfer(transfers, api, d.w, d.clubs, Reload, previous, request =>
            {
                pendingReview = request;
                Reload();
            });
        }
        history.Add(new Loaded<List<LedgerEntry>>(() => LedgerList.Read(api, names),
            entries => new LedgerList(api, entries, names),
            "Checking recent activity…", "Couldn’t load recent transactions. Your balances are still visible above."));
        return page;
    }

    // Keep both forms mounted so collapsing, rotating or resizing never clears an amount or a review.
    static VisualElement Disclosure(ScrollView page, VisualElement form, string name, string title,
        string close, bool primary, bool expanded)
    {
        var toggle = Kit.Button(expanded ? close : title, null, outline: !primary || expanded);
        toggle.name = name;
        form.AddToClassList("wallet-form");
        var block = SportsUI.Group("wallet-task", toggle, form);
        block.EnableInClassList("expanded", expanded);
        toggle.clicked += () =>
        {
            expanded = !expanded;
            toggle.text = expanded ? close : title;
            toggle.EnableInClassList("button", primary && !expanded);
            toggle.EnableInClassList("button-outline", !primary || expanded);
            block.EnableInClassList("expanded", expanded);
            // Wait for the expanded scroll range before bringing the form into view.
            if (expanded) form.RegisterCallbackOnce<GeometryChangedEvent>(_ =>
                block.schedule.Execute(() =>
                {
                    if (!expanded || block.panel == null) return;
                    float top = block.worldBound.yMin - page.contentViewport.worldBound.yMin;
                    page.scrollOffset += new Vector2(0, top);
                }));
        };
        return block;
    }

    VisualElement Investment(PlanOut plan, PricesOut pr)
    {
        var investment = new VisualElement();
        var rates = SportsUI.Group("rates", Kit.Text($"{pr.TokensPerEur} Tokens per euro   /   €{pr.MinPurchaseEur}–€{pr.MaxPurchaseEur}", "player-name"));
        var ladder = SportsUI.Group("bonus-ladder");
        foreach (var tier in (pr?.BonusLadder ?? new List<BonusTier>()).Where(t => t?.FromEur != null && t.BonusPercent != null))
            ladder.Add(SportsUI.Group("bonus-tier", Kit.Text($"+{tier.BonusPercent}%", "listing-price"),
                Kit.Text($"From €{tier.FromEur}", "muted")));
        SportsUI.Columns(ladder, 4, 69, gap: 4);
        if (ladder.childCount > 0) rates.Add(ladder);
        if (pr?.BonusCapTokensMonth is long cap && cap > 0)
            rates.Add(Kit.Text($"Up to {Fmt.Tokens(cap)} in bonuses per month.", "muted"));
        investment.Add(rates);
        WalletActions.Investment(investment, api, plan, pr, Reload);
        return investment;
    }

}

/// <summary>Leagues and Cups: a country's levels and their standings, the cups and entering one.</summary>
public sealed class LeaguesPage : VisualElement, IReloads
{
    readonly PagePosition position = new();
    readonly P11Rest api;
    readonly Loaded<(List<CountryOut> countries, List<CupOut> cups, List<ClubOut> clubs)> loaded;
    string country;

    bool showCups;
    string homeCountry;
    readonly P11App app;

    public LeaguesPage(P11App app, string initialCountry = null, bool cups = false)
    {
        this.app = app;
        country = homeCountry = initialCountry;
        showCups = cups;
        api = app.Session.Api;
        style.flexGrow = 1;
        loaded = new Loaded<(List<CountryOut>, List<CupOut>, List<ClubOut>)>(async () =>
        {
            return (await api.Countries() ?? throw new InvalidOperationException("Countries unavailable."),
                await api.Cups() ?? new List<CupOut>(),
                await api.ManagerClubs());
        }, Build, "Loading the leagues and cups…");
        Add(loaded);
    }

    public void Reload() => loaded.Reload();

    VisualElement Build((List<CountryOut> countries, List<CupOut> cups, List<ClubOut> clubs) d)
    {
        var page = position.Page();
        page.AddToClassList("leagues-page");
        var head = Head.Of("Competitions", Reload);
        head.AddToClassList("league-head");
        page.Add(head);
        homeCountry ??= d.clubs.Count == 1 ? d.clubs[0].Country : null;
        country ??= homeCountry;
        var clubTeams = new HashSet<string>(d.clubs.SelectMany(c => c.Teams ?? new List<TeamSummary>())
            .Select(t => t.Id).Where(id => !string.IsNullOrEmpty(id)));
        var labels = d.countries.Select(c => $"{c.Name}: {Countries.Count(c.Levels ?? 0, "level")}, {Countries.Count(c.Teams ?? 0, "Team")}").ToList();
        // the first Club's country's League, until another is chosen (P11 todo 2.15)
        country ??= HomeCountry(d.clubs, d.countries);
        string CountryName(string code) => d.countries.FirstOrDefault(c => c.Country == code)?.Name ?? Countries.Name(code);
        bool hasHome = !string.IsNullOrEmpty(homeCountry) && clubTeams.Count > 0;
        var pick = new DropdownField(labels, d.countries.FindIndex(c => c.Country == country));
        pick.AddToClassList("form-field");
        pick.AddToClassList("country-selector");
        pick.formatSelectedValueCallback = v => string.IsNullOrEmpty(v) ? "Standings by country" : v;
        var picker = SportsUI.Group("league-selector", pick, P11Icons.Of("globe", 18));
        bool beside = false;
        page.RegisterCallback<GeometryChangedEvent>(_ =>
        {
            float width = page.contentViewport.layout.width;
            bool wide = width >= 510;
            head.EnableInClassList("compact-head", width < 904);
            picker.style.width = wide ? Mathf.Min(350, width - 278) : StyleKeyword.Auto;
            if (wide == beside) return;
            beside = wide;
            if (wide) head.Insert(2, picker);
            else page.Insert(1, picker);
        });
        var cupList = SportsUI.Group("cup-list");
        var cupSection = SportsUI.Group("cup-section", Kit.Heading("Cups"), cupList);
        var league = new VisualElement();
        var tabs = SportsUI.Group("tabs");
        void ReturnHome()
        {
            int home = d.countries.FindIndex(c => c.Country == homeCountry);
            pick.SetValueWithoutNotify(home < 0 ? null : labels[home]);
            Show(homeCountry);
        }
        Button leagueTab = null;
        leagueTab = Kit.Tab(hasHome && country == homeCountry ? "My league" : "Standings", () => Select(false));
        tabs.Add(leagueTab);
        tabs.Add(Kit.Tab("Cups", () => Select(true)));
        page.Add(tabs);
        void Select(bool cups)
        {
            showCups = cups;
            tabs[0].EnableInClassList("on", !cups);
            tabs[1].EnableInClassList("on", cups);
            league.style.display = picker.style.display = cups ? DisplayStyle.None : DisplayStyle.Flex;
            cupSection.style.display = cups ? DisplayStyle.Flex : DisplayStyle.None;
            if (cups || league.childCount > 0) return;
            if (!string.IsNullOrEmpty(country)) Show(country);
            else league.Add(Kit.Text(labels.Count == 0 ? "No league tables available." :
                "Choose a country to browse its standings.", "empty"));
        }
        void Show(string code)
        {
            country = code;
            league.Clear();
            bool home = hasHome && code == homeCountry;
            leagueTab.text = home ? "My league" : "Standings";
            if (!home && hasHome)
                league.Add(Kit.Link($"‹  My league · {CountryName(homeCountry)}", ReturnHome));
            var routes = SportsUI.Group("league-actions");
            if (clubTeams.Count > 0) routes.Add(Kit.Link("Club fixtures", () =>
            {
                if (clubTeams.Count == 1) app.ShowPage(8, new TeamPage(app, clubTeams.First(), 2, fromHome: true,
                    homeClub: d.clubs.First(c => c.Teams?.Count > 0)));
                else app.Open("/matches");
            }));
            routes.Add(Kit.Link(home ? "Watch our league" : "Watch leagues", () => app.WatchLeague(home)));
            league.Add(routes);
            string name = CountryName(code);
            async Task<List<LevelOut>> Read()
            {
                try { return await api.CountryLeague(code) ?? throw new InvalidOperationException("Standings unavailable."); }
                catch (P11.Protocol.ApiException e) when (e.Status == 404)
                {
                    throw new InvalidOperationException($"{name} · No league available yet.");
                }
            }
            league.Add(new Loaded<List<LevelOut>>(Read, levels =>
            {
                var result = Levels(code, levels, clubTeams);
                var rows = levels.SelectMany(l => l.Standings ?? new List<StandingRow>()).ToList();
                string message = rows.Count == 0 ? $"{name} · No standings published yet." :
                    home && !rows.Any(r => clubTeams.Contains(r.TeamId)) ?
                    $"{name} · Your team isn’t in the published standings. Placement is unconfirmed." : null;
                if (message != null)
                    result.Insert(0, SportsUI.Group("league-empty", Kit.Text(message, "league-summary"),
                        Kit.Link("Refresh standings", () => Show(code))));
                return result;
            }, "Loading the league…", $"{name} · Couldn’t load standings."));
        }
        pick.RegisterValueChangedCallback(e =>
        {
            int i = labels.IndexOf(e.newValue);
            if (i >= 0) Show(d.countries[i].Country);
        });
        page.Add(picker);
        page.Add(league);
        page.Add(cupSection);
        if (d.cups.Count == 0) cupList.Add(Kit.Text("No cups available right now.", "empty"));
        Select(showCups);
        SportsUI.Columns(cupList, 2, 250, gap: 8);
        var teams = d.clubs.SelectMany(c => (c.Teams ?? new List<TeamSummary>()).Select(t => (club: c, team: t))).ToList();
        Task<PricesOut> prices = null;
        foreach (var c in d.cups.OrderByDescending(Available).ThenBy(c => c.StartsAt))
        {
            var name = c.Name?.ToUpperInvariant() ?? "";
            int season = name.Contains("SPRING") ? 1 : name.Contains("SUMMER") ? 2 :
                name.Contains("AUTUMN") || name.Contains("FALL") ? 3 : 0;
            var row = SportsUI.Group("cup-card", TeamArt.Image("cup" + season, "trophy"));
            row.AddToClassList("season-" + season);
            row.RegisterCallback<GeometryChangedEvent>(e =>
                row.EnableInClassList("compact-cup", e.newRect.width < 425));
            var text = SportsUI.Group("cup-copy", Kit.Text(c.Status?.ToUpperInvariant(), "cup-status"),
                Kit.Text(name, "page-title"), Kit.Text(Fmt.LocalTime(c.StartsAt), "wrap"),
                Kit.Text(Places(c), "squad-detail"));
            row.Add(text);
            FootballArt.Pitch(row);
            if (c.MaxEntries > 0)
            {
                var fill = SportsUI.Group("cup-fill");
                fill.style.width = Length.Percent(100 * Mathf.Clamp01((float)(c.Entries ?? 0) / c.MaxEntries.Value));
                text.Add(SportsUI.Group("cup-track", fill));
            }
            if (Available(c) && teams.Count > 0)
            {
                var cup = c;
                var fee = Kit.Text("", "squad-detail");
                text.Add(fee);
                fee.RegisterCallbackOnce<AttachToPanelEvent>(async _ =>
                {
                    if (string.IsNullOrWhiteSpace(cup.FeeItem)) return;
                    try
                    {
                        var cost = Payment.PriceOf(await (prices ??= api.Prices()), cup.FeeItem);
                        if (cost.HasValue) fee.text = "Entry · " + Fmt.Tokens(cost.Value);
                    }
                    catch (Exception) { /* Review entry independently refreshes pricing. */ }
                });
                text.Add(Kit.Button("Review entry", () => ShowCupEntry(api, cup, teams, Reload), outline: true));
            }
            cupList.Add(row);
        }
        return page;
    }

    internal static bool Available(CupOut cup) => cup.Status == "open" && !(cup.Entries >= cup.MaxEntries);
    internal static string Places(CupOut cup) => cup.MaxEntries is long limit && cup.Entries is long taken
        ? Available(cup) ? $"{limit - taken} places left · {taken}/{limit} entered" : $"{taken} of {limit} entries"
        : "Entry count unavailable";

    /// <summary>The country of the User's first Club, if it has a League; none without a Club.</summary>
    public static string HomeCountry(List<ClubOut> clubs, List<CountryOut> countries)
    {
        string home = clubs.FirstOrDefault()?.Country;
        return home != null && countries.Any(c => c.Country == home) ? home : null;
    }

    static VisualElement Levels(string code, List<LevelOut> levels, HashSet<string> clubTeams)
    {
        var box = new VisualElement();
        foreach (var l in levels.OrderByDescending(level => level.Standings?.Any(r => clubTeams.Contains(r.TeamId)) == true))
        {
            var own = l.Standings?.FirstOrDefault(r => clubTeams.Contains(r.TeamId));
            if (own != null)
            {
                string rank = own.Position == null ? "" : $" · #{own.Position}";
                string summary = $"My league{rank}";
                if (own.Points is long points)
                {
                    summary += $" · {points} pts";
                    var above = l.Standings.FirstOrDefault(r => r.Position == own.Position - 1);
                    if (own.Position > 1 && above?.Points is long other && other >= points)
                        summary += other == points ? $" · Level with #{above.Position}" : $" · {other - points} behind #{above.Position}";
                }
                box.Add(Kit.Text(summary, "league-summary"));
            }
            var flag = TeamFlag.Of(code, null);
            flag.style.width = 20;
            flag.style.height = 15;
            var title = SportsUI.Group("league-banner", flag, SportsUI.Group("league-copy",
                Kit.Text($"{l.Name} · Level {l.Level}".ToUpperInvariant(), "page-title"),
                Kit.Text($"{Countries.Count(l.Size ?? 0, "Team")} · Round {l.Round}", "muted")));
            FootballArt.Pitch(title);
            box.Add(title);
            var table = StandingsTable(l.Standings ?? new List<StandingRow>(), clubTeams);
            box.Add(table);
        }
        return box;
    }

    internal static VisualElement StandingsTable(IEnumerable<StandingRow> rows, HashSet<string> clubTeams)
    {
        var table = SportsUI.Group("standings");
        table.Add(Row("#", "Team", "P", "GD", "GF", "Pts", null, true));
        string Number(long? value) => value?.ToString() ?? "–";
        foreach (var r in rows)
        {
            var standing = Row(Number(r.Position), r.Name, Number(r.Played), Number(r.GoalDifference),
                Number(r.GoalsFor), Number(r.Points), TeamFlag.Club(r.TeamId, r.Name, r.Country, r.Flag?.ToString()), false);
            standing.EnableInClassList("own-standing", clubTeams.Contains(r.TeamId));
            table.Add(standing);
        }
        return table;
    }

    static VisualElement Row(string pos, string team, string p, string gd, string gf, string pts, VisualElement flag, bool head)
    {
        var row = new VisualElement();
        row.AddToClassList(head ? "standing-head" : "standing");
        row.Add(Kit.Text(pos, "st-pos"));
        var name = new VisualElement();
        name.AddToClassList("st-team");
        if (flag != null) { flag.style.width = 22; flag.style.height = 22; flag.style.marginRight = 6; name.Add(flag); }
        name.Add(Kit.Text(team));
        row.Add(name);
        foreach (var v in new[] { p, gd, gf, pts }) row.Add(Kit.Text(v, "st-num"));
        row[row.childCount - 1].AddToClassList("points");
        return row;
    }

    public static PaymentDialog ShowCupEntry(P11Rest api, CupOut cup,
        List<(ClubOut club, TeamSummary team)> teams, Action onDone)
    {
        var labels = teams.Select(x => $"{x.club.Name}: {x.team.Name}").ToList();
        var which = new DropdownField("Team", labels, 0);
        which.AddToClassList("form-field");
        which.AddToClassList("cup-team");
        var status = Kit.Wait();
        status.AddToClassList("status");
        string eventInfo = (string.IsNullOrEmpty(cup.StartsAt) ? "Start time unavailable" :
            Fmt.LocalTime(cup.StartsAt) + " local time") + " · " + Places(cup);
        var dialog = PaymentDialog.Show($"Enter {cup.Name}", new VisualElement[] { Kit.Text(eventInfo, "wrap"), which, status },
            payment: null, onPay: null, api: api, onDone: onDone);

        // Switching back to a previous team must also invalidate its first request.
        int request = 0;
        async Task LoadFee()
        {
            int version = ++request;
            int index = which.index;
            dialog.Use(null);
            status.style.display = DisplayStyle.Flex;
            status.RemoveFromClassList("error");
            status.text = "Loading entry fee…";

            long? fee = await EntryFee(api, cup.FeeItem);
            if (version != request || which.index != index || dialog.parent == null) return;
            if (!fee.HasValue || index < 0 || index >= teams.Count ||
                string.IsNullOrEmpty(teams[index].club.Id) || string.IsNullOrEmpty(teams[index].team.Id))
            {
                status.text = "Couldn’t load the entry fee. Reopen the Cup to try again.";
                status.AddToClassList("error");
                return;
            }

            // Bind the Club and the entry action together. Never read a live field after settlement.
            var (club, team) = teams[index];
            string teamId = team.Id;
            var payment = new Payment(api, new[] { ($"The entry fee for {cup.Name}", fee.Value) }, club.Id);
            status.style.display = DisplayStyle.None;
            dialog.ReviewContext = () => $"{team.Name} · Paid by {club.Name}\n{eventInfo}";
            dialog.Requote = async () => Payment.Priced(api, $"The entry fee for {cup.Name}",
                await EntryFee(api, cup.FeeItem), club.Id);
            dialog.Use(payment, async () => await api.EnterCup(cup.Id, new CupEntryIn { TeamId = teamId }));
        }

        which.RegisterValueChangedCallback(e => { _ = LoadFee(); });
        _ = LoadFee();
        return dialog;
    }

    internal static async Task<long?> EntryFee(P11Rest api, string item)
    {
        if (string.IsNullOrWhiteSpace(item)) return null;
        try
        {
            return Payment.PriceOf(await api.Prices(), item);
        }
        catch (Exception)
        {
            return null;
        }
    }
}

internal static class ListingTerms
{
    internal static long Fee(long price, bool loan) => price / (loan ? 10 : 20);

    internal static string Estimate(long price, bool loan)
    {
        long fee = Fee(price, loan);
        return $"Estimated fee · {Fmt.Tokens(fee)}\nClub receives about {Fmt.Tokens(price - fee)}";
    }

    internal static VisualElement Actions(P11Rest api, Func<PlayerOut> player, Action done = null)
    {
        var row = Kit.Row(Kit.Button("List for sale", () => List(api, player(), false, done)),
            Kit.Button("List for loan", () => List(api, player(), true, done), outline: true));
        row.AddToClassList("listing-actions");
        return row;
    }

    static void List(P11Rest api, PlayerOut p, bool loan, Action done)
    {
        var price = Kit.Field("Price in Tokens", "1000", number: true);
        var days = Kit.Field("Days (1 to 365)", "30", number: true);
        var priceError = Kit.InputError();
        var daysError = Kit.InputError();
        var preview = Kit.Text("", "league-summary");
        preview.name = "listing-proceeds";
        var fields = new List<VisualElement>
        {
            Kit.Text($"{p.FirstName} {p.LastName} · Estimated {(loan ? "10%" : "5%")} fee if accepted at this price.", "wrap"),
            price, priceError
        };
        if (loan) { fields.Add(days); fields.Add(daysError); }
        fields.Add(preview);
        long? Asking() => Kit.Whole(price.value, 1, 10000000);
        long? Duration() => loan ? Kit.Whole(days.value, 1, 365) : null;
        bool Valid()
        {
            var amount = Asking();
            preview.text = amount is long priceValue ? Estimate(priceValue, loan) : "";
            preview.style.display = amount.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            Kit.Feedback(priceError, amount == null ? "Enter 1 to 10 million Tokens using digits only." : null);
            Kit.Feedback(daysError, loan && Duration() == null ? "Enter 1 to 365 whole days." : null);
            return Asking() != null && (!loan || Duration() != null);
        }
        string title = loan ? "List for loan" : "List for sale";
        ListingIn request = null;
        async Task<bool> Review()
        {
            if (Asking() is not long amount || (loan && !Duration().HasValue)) return false;
            request = new ListingIn { Kind = loan ? "loan" : "sale", PlayerId = p.Id, Price = amount, LoanDays = Duration() };
            string terms = loan ? $"Loan · {Countries.Count(request.LoanDays.Value, "day")}" : "Permanent transfer";
            string detail = $"{terms} · {Fmt.Tokens(amount)}\nNo charge to list. You decide whether to accept a bid.\n\n" +
                "If accepted at this price\n" + Estimate(amount, loan);
            return await ConfirmDialog.Ask($"List {p.FirstName} {p.LastName}?", detail, title, "Go back");
        }
        FormDialog.Show(title, fields, "Review listing", async () => await api.CreateListing(request),
            api, onDone: done, valid: Valid, review: Review);
    }
}

// The listing endpoint is capped at 200. Only a complete round of seller reads can establish a total.
internal static class MarketInbox
{
    internal const int ListingLimit = 200;
    internal const int PreviewLimit = 6;

    internal static async Task Read(P11Rest api, List<ListingOut> listings, Func<bool> current,
        Action<ListingOut, List<OfferOut>> receive)
    {
        var queue = new Queue<ListingOut>(listings);
        // Workers resume on Unity's synchronization context. Keep at most three listing reads in flight.
        async Task Worker()
        {
            while (current() && queue.Count > 0)
            {
                var listing = queue.Dequeue();
                List<OfferOut> results = null;
                try { results = await api.ListingOffers(listing.Id); }
                catch (Exception) { /* Keep partial results and offer a retry. */ }
                if (!current()) return;
                receive(listing, results);
            }
        }
        await Task.WhenAll(Worker(), Worker(), Worker());
    }

    internal static async Task<string> BuyerName(P11Rest api, string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        try
        {
            var club = await api.GetClub(id);
            if (club?.Id == id && !string.IsNullOrWhiteSpace(club.Name)) return club.Name;
        }
        catch (Exception) { /* The bid can still be reviewed by club ID. */ }
        return null;
    }
}

/// <summary>The Market: the listings, making an offer, withdrawing one's own, the offers on one's listings.</summary>
public sealed class MarketPage : VisualElement, IReloads
{
    readonly PagePosition position = new();
    readonly P11Rest api;
    readonly Loaded<(List<ListingOut> listings, List<ClubOut> clubs)> loaded;

    int section;
    readonly P11App app;
    readonly string selectedListing;
    bool showSent, refreshInbox;
    string listingTeam, listingPlayer;
    readonly Dictionary<string, bool> expandedOffers = new();
    readonly Dictionary<string, Task<string>> buyers = new();
    readonly System.Threading.SemaphoreSlim buyerReads = new(3);

    async Task<string> ResolveBuyer(string id)
    {
        await buyerReads.WaitAsync();
        try { return panel == null ? null : await MarketInbox.BuyerName(api, id); }
        finally { buyerReads.Release(); }
    }
    public MarketPage(P11App app, string listingId = null)
    {
        this.app = app;
        selectedListing = listingId ?? app.PendingListing;
        section = listingId == null ? 0 : 2;
        api = app.Session.Api;
        sent = app.SentOffers;
        style.flexGrow = 1;
        loaded = new Loaded<(List<ListingOut>, List<ClubOut>)>(async () =>
            (await api.Listings() ?? throw new InvalidOperationException("Listings unavailable."), await api.MyClubs() ?? throw new InvalidOperationException("Club unavailable.")), Build, "Loading the market…");
        Add(loaded);
    }

    public void Reload()
    {
        refreshInbox = true;
        buyers.Clear();
        loaded.Reload();
    }

    string query = "", kind;
    internal sealed class Receipt
    {
        internal string Player, Terms, Buyer, Price, Status;
    }

    readonly Dictionary<(string listing, string club), Receipt> sent;
    static string AskingPrice(long? price) => price is long amount && amount > 0 ? Fmt.Tokens(amount) : "Price unavailable";
    static string Terms(ListingOut sale) => sale.Kind == "loan" ? $"Loan for {sale.LoanDays} days" : "Permanent transfer";

    VisualElement Build((List<ListingOut> listings, List<ClubOut> clubs) d)
    {
        // An inactive club's own listings must not become purchase targets for the active club.
        var hidden = new HashSet<string>(d.clubs.Skip(1).Select(c => c.Id));
        d.clubs = ActiveClub.Only(d.clubs);
        var mine = new HashSet<string>(d.clubs.Select(c => c.Id));
        var page = position.Page();
        page.Add(Head.Of("Market", Reload));
        var tabs = SportsUI.Group("tabs");
        tabs.AddToClassList("market-tabs");
        page.Add(tabs);
        var inbox = SportsUI.Group("inbox-body");
        var manage = SportsUI.Group("manage-listings", Kit.Heading("Your listings"),
            Kit.Text("Review players currently up for sale or loan.", "receipt-hint"));
        var bids = SportsUI.Split(inbox, manage, 57, 810);
        bids.AddToClassList("market-bids");
        var receivedPane = SportsUI.Group("received-bids");
        var sentPane = SportsUI.Group("sent-bids");
        void Inbox(bool outgoing)
        {
            showSent = outgoing;
            receivedPane.style.display = outgoing ? DisplayStyle.None : DisplayStyle.Flex;
            sentPane.style.display = outgoing ? DisplayStyle.Flex : DisplayStyle.None;
        }
        var folders = SportsUI.Group("market-types", Kit.Chip("Received", !showSent, () => Inbox(false)),
            Kit.Chip("Sent", showSent, () => Inbox(true)));
        inbox.Add(folders);
        inbox.Add(receivedPane);
        inbox.Add(sentPane);
        Inbox(showSent);
        if (sent.Count > 0)
        {
            var outgoing = new Foldout { name = "outgoing", text = $"Offers sent this session ({sent.Count})", value = true };
            outgoing.AddToClassList("offers");
            outgoing.Add(Kit.Text("Status at the time of submission. The seller may have responded since.", "receipt-hint"));
            foreach (var receipt in sent.Values.Reverse())
                outgoing.Add(SportsUI.Group("offer-receipt", Kit.Text(receipt.Player, "player-name"),
                    Kit.Text($"{receipt.Terms} · {receipt.Price}", "listing-price"),
                    Kit.Text($"{receipt.Buyer} · {receipt.Status}", "muted")));
            sentPane.Add(outgoing);
        }
        else sentPane.Add(Kit.Text("No offers sent during this sign-in.", "empty"));
        var listings = SportsUI.Group("listings", Kit.Heading("Listings"));
        var offers = SportsUI.Group("listing-offers");
        page.AddToClassList("market-page");
        var search = new TextField { name = "market-search", value = query };
        search.textEdition.placeholder = "Search players";
        search.AddToClassList("search");
        var kinds = SportsUI.Group("market-types");
        var results = SportsUI.Group("market-results");
        var filters = SportsUI.Group("market-filters", search, kinds);
        filters.RegisterCallback<GeometryChangedEvent>(e => filters.EnableInClassList("side-by-side", e.newRect.width >= 480));
        var cards = d.listings.Where(l => !hidden.Contains(l.SellerClubId))
            .Select(listing => (listing, card: Listing(listing, d.clubs, mine.Contains(listing.SellerClubId)))).ToList();
        foreach (var (label, value) in new[] { ("All", (string)null), ("Sales", "sale"), ("Loans", "loan") })
            kinds.Add(Kit.Chip(label, kind == value, () => { kind = value; Render(); }));
        search.RegisterValueChangedCallback(e => { query = e.newValue; Render(); });
        if (cards.Count > 0) listings.Add(filters);
        listings.Add(results);
        void Render()
        {
            results.Clear();
            var grid = SportsUI.Group("listing-grid");
            string term = query.Trim();
            foreach (var (listing, card) in cards)
                if ((kind == null || listing.Kind == kind) &&
                    (listing.PlayerName ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    grid.Add(card);
            if (grid.childCount == 0)
            {
                results.Add(Kit.Text(cards.Count == 0 ? "No players are listed yet." : "No players match these filters.", "empty"));
                if (cards.Count > 0) results.Add(Kit.Button("Clear filters", () =>
                {
                    search.SetValueWithoutNotify(query = "");
                    kind = null;
                    foreach (var item in kinds.Children()) item.EnableInClassList("on", item == kinds[0]);
                    Render();
                    search.Focus();
                }, outline: true));
                return;
            }
            SportsUI.Columns(grid, 2, 310, gap: 5);
            results.Add(grid);
        }
        Render();
        var incoming = d.listings.Where(l => mine.Contains(l.SellerClubId) && l.Status == "open")
            .OrderByDescending(l => l.Id == selectedListing).ToList();
        var summary = Kit.Text("", "inbox-status");
        var failures = SportsUI.Group("offer-failures");
        var previous = SportsUI.Group("offer-history");
        Button receivedLink = null;
        var badge = Kit.Text("", "bid-total");
        badge.pickingMode = PickingMode.Ignore;
        void Signal()
        {
            bool pending = app.PendingListing != null;
            tabs[2].EnableInClassList("pending-bids", pending);
            badge.style.display = pending ? DisplayStyle.Flex : DisplayStyle.None;
            badge.text = app.PendingBidCount is int n ? (n > 99 ? "99+" : n.ToString()) : "!";
            receivedLink.text = app.PendingBidCount > 0 ? $"Received offers ({app.PendingBidCount})  ›" : "Received offers  ›";
        }
        receivedPane.Add(Kit.Heading("Offers on your listings"));
        receivedPane.Add(summary);
        receivedPane.Add(offers);
        receivedPane.Add(failures);
        receivedPane.Add(previous);
        bool checking = false;
        async void CheckBids()
        {
            if (checking || page.panel == null) return;
            checking = true;
            bool truncated = d.listings.Count >= MarketInbox.ListingLimit;
            int checkedListings = 0, pending = 0;
            string first = null;
            bool Current() => page.panel != null && app.Session?.Api == api;
            void Progress() => summary.text = $"Checking listings · {checkedListings} of {incoming.Count}";
            Progress();
            await MarketInbox.Read(api, incoming, Current, (listing, list) =>
            {
                checkedListings++;
                Progress();
                if (list == null)
                {
                    var retry = Kit.Link($"{listing.PlayerName} · Retry offers", Reload);
                    retry.enableRichText = false;
                    failures.Add(retry);
                    return;
                }
                if (list.Count == 0) return;
                var sorted = list.OrderByDescending(o => o.Status == "open").ThenByDescending(o => o.Price).ToList();
                int open = sorted.Count(o => o.Status == "open");
                var fold = new Foldout { value = expandedOffers.TryGetValue(listing.Id, out bool expanded) ? expanded : open > 0 };
                fold.RegisterValueChangedCallback(e => expandedOffers[listing.Id] = e.newValue);
                fold.AddToClassList("offers");
                fold.text = open == 0 ? $"{listing.PlayerName} · Past offers" :
                    $"{listing.PlayerName} · {AskingPrice(sorted[0].Price)}" + (open > 1 ? $" · {open} bids" : "");
                fold.Add(Kit.Text($"{Terms(listing)} · Asking {AskingPrice(listing.Price)}", "muted"));
                fold.Add(Offers(listing, sorted));
                if (open == 0) { previous.Add(fold); return; }
                if (listing.Id == selectedListing) offers.Insert(0, fold);
                else offers.Add(fold);
                pending += open;
                if (first == null || listing.Id == selectedListing) first = listing.Id;
                app.OfferAvailable(true, first);
                Signal();
            });
            if (!Current()) return;
            bool complete = !truncated && failures.childCount == 0;
            if (complete) app.OfferAvailable(pending > 0, first, pending);
            else if (pending == 0) app.OfferAvailable(app.PendingListing != null, app.PendingListing);
            Signal();
            summary.text = failures.childCount > 0 ? "Some listings couldn’t be checked. Retry below." :
                truncated ? "Showing offers on listings in the latest market results." :
                pending > 0 ? Countries.Count(pending, "open offer") :
                incoming.Count == 0 ? "No active listings." : "No open offers.";
        }
        page.RegisterCallback<AttachToPanelEvent>(_ => page.schedule.Execute(() =>
        {
            if (section == 2 || refreshInbox ||
                (app.PendingBidCount == null && incoming.Count <= MarketInbox.PreviewLimit)) CheckBids();
            refreshInbox = false;
        }));
        var signings = SportsUI.Group("market-signings");
        var sales = SportsUI.Group("market-listings");
        VisualElement[] panes = null;
        void JumpToInbox(bool outgoing)
        {
            Select(2);
            Inbox(outgoing);
            folders[0].EnableInClassList("on", !outgoing);
            folders[1].EnableInClassList("on", outgoing);
            folders[outgoing ? 1 : 0].Focus();
            page.scrollOffset = Vector2.zero;
        }
        receivedLink = Kit.Link("Received offers  ›", () => JumpToInbox(false));
        var activity = SportsUI.Group("market-activity", Kit.Heading("Your activity"), receivedLink,
            Kit.Link($"Offers sent this session ({sent.Count})  ›", () => JumpToInbox(true)),
            Kit.Link(d.listings.Count < MarketInbox.ListingLimit ? $"Your listings ({incoming.Count})  ›" : "Your listings  ›", () => { Select(3); tabs[3].Focus(); page.scrollOffset = Vector2.zero; }));
        var browse = SportsUI.Split(listings, activity, 68, 940);
        panes = new[] { browse, signings, bids, sales };
        void Select(int index)
        {
            section = index;
            for (int i = 0; i < panes.Length; i++)
            {
                tabs[i].EnableInClassList("on", i == section);
                panes[i].style.display = i == section ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (index == 2) CheckBids();
            if (index == 1 && signings.childCount == 0)
            {
                if (d.clubs.Count == 0) signings.Add(Kit.Text("Create a club to sign players.", "empty"));
                foreach (var club in d.clubs)
                {
                    if (d.clubs.Count > 1) signings.Add(Kit.Heading(club.Name));
                    signings.Add(new Loaded<Newtonsoft.Json.Linq.JToken>(() => api.SigningOffers(club.Id), data =>
                    {
                        var fold = ClubPage.Signings(api, club, data, Reload);
                        fold.value = true;
                        return fold;
                    }, "Checking signings…"));
                }
            }
            if (index == 3 && sales.childCount == 0)
            {
                if (d.listings.Count >= MarketInbox.ListingLimit)
                    sales.Add(Kit.Text("Only the latest market listings are shown.", "receipt-hint"));
                else if (incoming.Count == 0) sales.Add(Kit.Text("No active listings.", "empty"));
                sales.Add(ChoosePlayer(d.clubs, incoming, () =>
                {
                    listingTeam = listingPlayer = null;
                    page.scrollOffset = Vector2.zero;
                    Reload();
                }));
                if (incoming.Count > 0) sales.Add(Kit.Link("Review offers  ›", () => JumpToInbox(false)));
                foreach (var l in d.listings.Where(l => mine.Contains(l.SellerClubId) && l.Status == "open"))
                {
                    sales.Add(Listing(l, d.clubs, true));
                    if (l.Price is long amount && amount > 0)
                        sales.Add(Kit.Text(ListingTerms.Estimate(amount, l.Kind == "loan"), "league-summary"));
                }
            }
        }
        foreach (var label in new[] { "Browse", "Signings", "Offers", "Listings" })
        {
            int index = tabs.childCount;
            var tab = Kit.Tab(label, () => Select(index));
            if (index == 2)
            {
                tab.name = "market-sales";
                tab.Add(badge);
            }
            tabs.Add(tab);
            page.Add(panes[index]);
        }
        manage.Add(Kit.Button("View listings", () =>
        {
            Select(3);
            tabs[3].Focus();
            page.scrollOffset = Vector2.zero;
        }, outline: true));
        Signal();
        Select(section);
        return page;
    }

    VisualElement ChoosePlayer(List<ClubOut> clubs, List<ListingOut> active, Action listed)
    {
        var teams = clubs.SelectMany(c => (c.Teams ?? new List<TeamSummary>())
            .Select(t => (club: c, team: t))).ToList();
        if (teams.Count == 0) return Kit.Link("Set up your squad on Home", () => app.Open("/clubs"));
        var existing = new HashSet<string>(active.Select(l => l.PlayerId));
        var editor = SportsUI.Group("listing-editor");
        Button choose = null;
        void Close()
        {
            listingTeam = listingPlayer = null;
            editor.Clear();
            choose.style.display = DisplayStyle.Flex;
            choose.Focus();
        }
        void Start()
        {
            choose.style.display = DisplayStyle.None;
            var cancel = Kit.Link("Cancel", Close);
            editor.Add(SportsUI.Group("slot-summary", Kit.Text("Choose player", "slot-current"), cancel));
            var selection = new VisualElement();
            void Squad(int at)
            {
                var (club, team) = teams[at];
                listingTeam = team.Id;
                selection.Clear();
                selection.Add(new Loaded<List<PlayerOut>>(async () => await api.TeamPlayers(team.Id)
                    ?? throw new InvalidOperationException("Squad unavailable."), players =>
                {
                    var eligible = players.Where(p => !string.IsNullOrEmpty(p.Id) && p.ClubId == club.Id &&
                        p.OnLoanTo == null && !existing.Contains(p.Id)).ToList();
                    if (eligible.Count == 0) return Kit.Text("No eligible players. Check active listings and loans.", "empty");
                    var pick = new DropdownField(eligible.Select((p, i) =>
                        $"{i + 1}. {p.FirstName} {p.LastName} · {P11.Protocol.Positions.Of(p.RoleId).code} #{p.ShirtNumber}").ToList(),
                        Math.Max(0, eligible.FindIndex(p => p.Id == listingPlayer))) { name = "listing-player" };
                    pick.RegisterValueChangedCallback(_ => listingPlayer = eligible[pick.index].Id);
                    return SportsUI.Group("listing-terms", pick, ListingTerms.Actions(api, () => eligible[pick.index], listed));
                }, "Checking your squad…"));
            }
            int initial = Math.Max(0, teams.FindIndex(t => t.team.Id == listingTeam));
            if (teams.Count > 1)
            {
                var team = new DropdownField(teams.Select((t, i) => $"{i + 1}. {t.club.Name} · {t.team.Name}").ToList(), initial);
                team.RegisterValueChangedCallback(_ => { listingPlayer = null; Squad(team.index); });
                editor.Add(team);
            }
            editor.Add(selection);
            Squad(initial);
            if (cancel.panel != null) cancel.Focus();
        }
        choose = Kit.Button("Choose player", Start);
        if (listingTeam != null) Start();
        return SportsUI.Group("listing-start", choose, editor);
    }

    VisualElement Listing(ListingOut listing, List<ClubOut> clubs, bool own)
    {
        bool loan = listing.Kind == "loan";
        var row = SportsUI.Group("match-row");
        row.AddToClassList("listing");
        row.EnableInClassList("on-loan", loan);
        row.EnableInClassList("own-sale", own);
        bool sentHere = clubs.Count > 0 && clubs.All(c => sent.ContainsKey((listing.Id, c.Id)));
        bool canOffer = !own && clubs.Count > 0 && !sentHere && listing.Price > 0 && listing.Status == "open";
        Action offer = canOffer ? () => Offer(listing, clubs) : null;
        string type = loan ? $"Loan · {listing.LoanDays} days" : "Sale";
        var info = SportsUI.Group("listing-info", Kit.Text(listing.PlayerName, "player-name"),
            Kit.Text(type + (own ? " · Yours" : ""), "muted"));
        string price = AskingPrice(listing.Price);
        var copy = SportsUI.Group("market-copy", info, Kit.Text(price, "listing-price"));
        var content = new VisualElement();
        if (!string.IsNullOrEmpty(listing.PlayerId))
        {
            content = new Button(() => MarketPlayer.Show(api, listing, Terms(listing), price, offer))
                { name = "preview-" + listing.Id, tooltip = $"View {listing.PlayerName}" };
            content.AddToClassList("market-player");
        }
        content.AddToClassList("market-person");
        content.Add(TeamArt.Image("listing", "listing-shirt"));
        content.Add(copy);
        if (content is Button) content.Add(P11Icons.Of("next", 16));
        row.Add(content);
        if (own) row.Add(Kit.Destructive("Withdraw", "Withdraw listing?",
            $"{listing.PlayerName} · {Terms(listing)} · {price}. You won’t be able to accept offers on this listing.",
            "Withdraw", "Keep listed", () => Act.Run(api, () => api.WithdrawListing(listing.Id), "Listing withdrawn", Reload)));
        else if (clubs.Count > 0)
        {
            var button = Kit.Button(sentHere ? "Offer sent" : "Offer", offer, outline: true);
            button.SetEnabled(canOffer);
            row.Add(button);
        }
        row.RegisterCallback<GeometryChangedEvent>(e =>
            row.EnableInClassList("wide-listing", e.newRect.width >= 510));
        return row;
    }

    VisualElement Offers(ListingOut listing, List<OfferOut> offers)
    {
        var box = new VisualElement();
        if (offers.Count == 0) box.Add(Kit.Text("No offers yet.", "muted"));
        foreach (var o in offers)
        {
            var row = new VisualElement();
            row.AddToClassList("offer");
            var text = SportsUI.Group("offer-info");
            string buyerId = o.BuyerClubId;
            string recipient = $"Club {Fmt.Short(buyerId)}";
            var buyer = Kit.Text($"{recipient} · {AskingPrice(o.Price)}", "bid-buyer");
            buyer.enableRichText = false;
            text.Add(buyer);
            if (o.Status == "open" && !string.IsNullOrEmpty(buyerId))
                buyer.RegisterCallbackOnce<AttachToPanelEvent>(async _ =>
                {
                    if (!buyers.TryGetValue(buyerId, out var name)) buyers[buyerId] = name = ResolveBuyer(buyerId);
                    var resolved = await name;
                    if (buyer.panel == null || resolved == null) return;
                    recipient = $"{resolved} ({Fmt.Short(buyerId)})";
                    buyer.text = $"{resolved} · {AskingPrice(o.Price)}";
                });
            string status = o.Status;
            if (o.Status == "open" && o.Price is long amountOffered && amountOffered > 0)
                status = $"After estimated fee · {Fmt.Tokens(amountOffered - ListingTerms.Fee(amountOffered, listing.Kind == "loan"))}";
            text.Add(Kit.Text(status, "muted"));
            row.Add(text);
            var offer = o;
            if (o.Status == "open")
            {
                bool loan = listing.Kind == "loan";
                // Service defaults are 1,000 or 500 basis points, rounded down in whole Tokens.
                string proceeds = "";
                if (o.Price is long amount && amount > 0)
                {
                    long fee = ListingTerms.Fee(amount, loan);
                    proceeds = $"\nEstimated fee · {Fmt.Tokens(fee)}\nYour club receives about {Fmt.Tokens(amount - fee)}.";
                }
                var accept = Kit.Destructive("Accept", loan ? "Accept this loan?" : "Sell this player?",
                    () => $"{listing.PlayerName} · {Terms(listing)} to {recipient}. " +
                    $"The offer is {AskingPrice(o.Price)} before the {(loan ? "10%" : "5%")} platform fee.{proceeds}",
                    loan ? "Accept loan" : "Sell player", "Go back",
                    () => Act.Run(api, () => api.AcceptOffer(offer.Id), "Offer accepted", Reload));
                accept.SetEnabled(o.Price > 0);
                row.Add(accept);
            }
            box.Add(row);
        }
        return box;
    }

    void Offer(ListingOut l, List<ClubOut> clubs)
    {
        var labels = clubs.Select(c => clubs.Count(other => other.Name == c.Name) == 1
            ? c.Name : $"{c.Name} · {Fmt.Short(c.Id)}").ToList();
        var which = new DropdownField("Club", labels, 0);
        which.AddToClassList("form-field");
        VisualElement buyer = clubs.Count == 1 ? Kit.Text($"From {labels[0]}", "offer-buyer") : which;
        var fields = new[] { buyer, Kit.Text("The seller must accept before the club pays. Any Wallet transfer happens now.", "offer-terms") };
        Payment PaymentFor(int i) => i >= 0 && l.Price > 0 ? Payment.Priced(api, Terms(l), l.Price, clubs[i].Id) : null;
        PaymentDialog dialog = null;
        which.RegisterValueChangedCallback(_ => dialog?.Use(PaymentFor(which.index)));
        dialog = PaymentDialog.ShowForm($"Offer for {l.PlayerName}", fields, PaymentFor(0), () =>
        {
            if (which.index < 0) throw new FieldError(which, "Choose the buying club.");
            string club = clubs[which.index].Id;
            if (sent.ContainsKey((l.Id, club))) throw new FieldError(which, "This club already sent an offer.");
            return new OfferIn { ClubId = club, Price = l.Price };
        }, async request =>
        {
            var offer = await api.MakeOffer(l.Id, request);
            if (offer == null) throw new InvalidOperationException("The offer could not be verified.");
            sent[(l.Id, request.ClubId)] = new Receipt
            {
                Player = l.PlayerName, Terms = Terms(l), Buyer = labels[which.index],
                Price = AskingPrice(request.Price), Status = offer.Status == "open" ? "Awaiting seller" : offer.Status
            };
            Notices.Add(offer.Status == "open" ? $"Offer sent for {l.PlayerName}. Awaiting the seller." :
                $"Offer for {l.PlayerName} · {offer.Status}");
            return offer;
        }, api, Reload, () => labels[which.index]);
    }
}

/// <summary>The account: who, since when, signing out, deleting it (30 days to cancel) or canceling that.</summary>
public sealed class AccountPage : VisualElement
{
    readonly P11App app;
    readonly P11Rest api;
    readonly Loaded<RestMe> loaded;

    public AccountPage(P11App app)
    {
        this.app = app;
        api = app.Session.Api;
        style.flexGrow = 1;
        // Leaving this device must remain possible while the profile service is slow or unavailable.
        var page = Kit.Page();
        var head = SportsUI.Group("account-head", Kit.Text("ACCOUNT", "page-title"),
            Kit.Button("Sign out", app.RequestSignOut, outline: true));
        loaded = new Loaded<RestMe>(async () => await api.Me() ??
            throw new InvalidOperationException("Couldn’t load your profile."), Build, "Loading the account…",
            "Couldn’t load your profile. You can still sign out.");
        page.Add(SportsUI.Group("account-body", head, loaded));
        Add(page);
    }

    VisualElement Build(RestMe m)
    {
        var body = new VisualElement();
        var identity = SportsUI.Group("account-banner", TeamArt.Image("account", "account-kit"),
            SportsUI.Group("money-title", P11Icons.Of(P11Icons.Account), Kit.Text(m.Status?.ToUpperInvariant(), "account-status")),
            Kit.Text(m.Username?.ToUpperInvariant(), "page-title"), Kit.Text(m.Email, "wrap"));
        FootballArt.Pitch(identity);
        body.Add(identity);
        string birth = DateTime.TryParseExact(m.DateOfBirth, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var date) ? date.ToString("dd MMM yyyy") : m.DateOfBirth;
        var dates = SportsUI.Group("account-dates",
            SportsUI.Group("profile-detail", P11Icons.Of("calendar", 18), Kit.Text("Date of birth", "detail-name"), Kit.Text(birth, "squad-detail")),
            SportsUI.Group("profile-detail", P11Icons.Of("clock", 18), Kit.Text("Member since", "detail-name"), Kit.Text(Fmt.LocalTime(m.CreatedAt), "squad-detail")));
        body.Add(dates);
        if (m.DeletionEffectiveAt != null) body.Add(Kit.Text($"Deletion on {Fmt.LocalTime(m.DeletionEffectiveAt)}", "warning"));
        var actions = SportsUI.Group("account-deletion", Kit.Heading("Account deletion"));
        if (m.DeletionEffectiveAt == null)
            actions.Add(Kit.Destructive("Delete the account", "Request account deletion?",
                $"Your account ({m.Username}) will be deleted in 30 days. You can cancel until then.", "Request deletion", "Keep account",
                () => Act.Run(api, () => api.RequestDeletion(), "Deletion requested: 30 days to cancel", () => loaded.Reload())));
        else
            actions.Add(Kit.Busy("Cancel the deletion", () => Act.Run(api, () => api.CancelDeletion(), "Deletion canceled", () => loaded.Reload()), outline: true));
        body.Add(actions);
        return body;
    }
}
