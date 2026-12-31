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
    int page;
    bool turning;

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
        var got = await Act.Run(api, () => api.LedgerEntries(limit: PageSize + 1, offset: (long)to * PageSize));
        turning = false;
        if (got != null) page = to;
        Show(got ?? shown);
    }

    List<LedgerEntry> shown;

    void Show(List<LedgerEntry> entries)
    {
        shown = entries;
        int count = Math.Min(PageSize, entries.Count);
        bool more = entries.Count > PageSize;
        range.text = count == 0 ? "" : $"{page * PageSize + 1}–{page * PageSize + count}";
        prev.SetEnabled(page > 0);
        next.SetEnabled(more);
        pager.style.display = page > 0 || more ? DisplayStyle.Flex : DisplayStyle.None;
        rows.Clear();
        if (count == 0) rows.Add(Kit.Text("No changes yet.", "muted"));
        foreach (var e in entries.Take(PageSize)) rows.Add(Row(e));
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
    readonly Loaded<(WalletOut w, List<ClubOut> clubs, PricesOut prices, List<LedgerEntry> ledger)> loaded;
    readonly TextField amount = Kit.Field("Euros", "20", number: true);
    readonly TextField move = Kit.Field("Tokens", "1000", number: true);

    public WalletPage(P11App app)
    {
        api = app.Session.Api;
        style.flexGrow = 1;
        loaded = new Loaded<(WalletOut, List<ClubOut>, PricesOut, List<LedgerEntry>)>(async () =>
            (await api.Wallet(), await api.MyClubs() ?? new List<ClubOut>(), await api.Prices(), await api.LedgerEntries(limit: LedgerList.PageSize + 1) ?? new List<LedgerEntry>()),
            Build, "Loading the Wallet…");
        Add(loaded);
    }

    public void Reload() => loaded.Reload();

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
        row.Add(Kit.Text(Fmt.Tokens(b?.Total ?? 0), "token-value"));
        row.Add(SportsUI.Group("funds", SportsUI.Metric("Earned", $"{b?.Earned ?? 0:N0}"),
            SportsUI.Metric("Bought", $"{b?.Bought ?? 0:N0}")));
        return row;
    }

    VisualElement Build((WalletOut w, List<ClubOut> clubs, PricesOut prices, List<LedgerEntry> ledger) d)
    {
        var names = d.clubs.ToDictionary(c => c.Id, c => c.Name);
        var page = Kit.Page();
        page.AddToClassList("wallet-page");
        page.Add(Head.Of("Wallet", Reload));
        var total = Balance("Wallet", d.w?.Wallet, wallet: true);
        var balances = SportsUI.Group("balances");
        foreach (var b in d.w?.Clubs ?? new List<BalanceOut>())
            balances.Add(Balance(names.TryGetValue(b.ClubId ?? "", out var n) ? n : $"Club {Fmt.Short(b.ClubId)}", b));
        SportsUI.Columns(balances, 2, d.w?.Clubs?.Any(LargeAmount) == true ? 268 : 142, gap: 8);
        total.style.maxWidth = 540;
        page.Add(balances.childCount == 0 ? total : SportsUI.Split(total, balances, 39, 530));
        var investment = SportsUI.Group("investment", Kit.Heading("Invest"));
        var transfers = SportsUI.Group("wallet-transfers");
        var history = SportsUI.Group("wallet-history", new LedgerList(api, d.ledger, names));
        history.RegisterCallback<GeometryChangedEvent>(e =>
            history.EnableInClassList("wide-ledger", e.newRect.width >= 560));
        // On short windows, use both columns for actions before the full-width ledger.
        var controls = d.clubs.Count == 0 ? investment : SportsUI.Split(investment, transfers, 48, 510);
        controls.AddToClassList("wallet-controls");
        page.Add(SportsUI.Split(controls, history, 51, 900));
        var pr = d.prices;
        var rates = SportsUI.Group("rates", Kit.Text($"{pr?.TokensPerEur} Tokens per euro   /   €{pr?.MinPurchaseEur}–€{pr?.MaxPurchaseEur}", "player-name"));
        var ladder = SportsUI.Group("bonus-ladder");
        foreach (var tier in pr?.BonusLadder ?? new List<BonusTier>())
            ladder.Add(SportsUI.Group("bonus-tier", Kit.Text($"+{tier.BonusPercent}%", "listing-price"),
                Kit.Text($"From €{tier.FromEur}", "muted")));
        SportsUI.Columns(ladder, 4, 69, gap: 4);
        if (ladder.childCount > 0) rates.Add(ladder);
        rates.Add(Kit.Text($"Up to {Fmt.Tokens(pr?.BonusCapTokensMonth ?? 0)} in bonuses per month.", "muted"));
        investment.Add(rates);
        var invest = Kit.FieldRow(amount, Kit.Busy("Invest", Invest));
        invest.style.maxWidth = 600;
        investment.Add(invest);
        investment.Add(Kit.Text(d.w?.Plan == null ? "No monthly investment." : $"Monthly: {d.w.Plan.AmountEur} euros ({d.w.Plan.Status})", "plan-status"));
        var plan = SportsUI.Group("plan-actions",
            Kit.Busy("Set as monthly", async () =>
            {
                var p = await Act.Run(api, () => api.PlanPut(new PlanIn { AmountEur = Kit.Number(amount) }), "Monthly investment set");
                if (p?.CheckoutUrl != null) Application.OpenURL(p.CheckoutUrl);
                Reload();
            }, outline: true),
            Kit.Busy("Stop monthly", () => Act.Run(api, () => api.PlanDelete(), "Monthly investment stopped", Reload), outline: true));
        plan[1].AddToClassList("stop-plan");
        investment.Add(plan);
        if (d.clubs.Count > 0)
        {
            transfers.Add(Kit.Heading("Move Tokens"));
            transfers.Add(Kit.Text("Earned and bought Tokens keep their type.", "muted"));
            transfers.Add(move);
            foreach (var c in d.clubs)
            {
                string id = c.Id;
                transfers.Add(Kit.Text(c.Name, "player-name"));
                var row = SportsUI.Group("transfers",
                    Kit.Busy("Bought → Club", () => Move(id, "club", true), outline: true),
                    Kit.Busy("Earned → Club", () => Move(id, "club", false), outline: true),
                    Kit.Busy("Bought → Wallet", () => Move(id, "wallet", true), outline: true),
                    Kit.Busy("Earned → Wallet", () => Move(id, "wallet", false), outline: true));
                // Keep both token types together per destination, even when the form becomes narrow.
                row[0].AddToClassList("to-club");
                row[1].AddToClassList("to-club");
                SportsUI.Columns(row, 2, 116, gap: 5);
                transfers.Add(row);
            }
        }
        return page;
    }

    /// <summary>Tokens bought as the web buys them: a fake payment paid at once (ADR-0299), else Stripe's page.</summary>
    async Task Invest()
    {
        var c = await Act.Run(api, () => api.Checkout(new CheckoutIn { AmountEur = Kit.Number(amount) }));
        if (c == null) return;
        if (c.Fake == true)
            await Act.Run(api, () => api.FakePay(new FakePayIn { PurchaseId = c.PurchaseId }), $"{Fmt.Tokens((c.Tokens ?? 0) + (c.BonusTokens ?? 0))} credited", Reload);
        else if (c.CheckoutUrl != null) Application.OpenURL(c.CheckoutUrl);
    }

    Task Move(string club, string to, bool bought)
    {
        long n = Kit.Number(move);
        return Act.Run(api, () => api.Transfer(new TransferIn { ClubId = club, To = to, Bought = bought ? n : 0, Earned = bought ? 0 : n }), $"Moved {Fmt.Tokens(n)}", Reload);
    }
}

/// <summary>Leagues and Cups: a country's levels and their standings, the cups and entering one.</summary>
public sealed class LeaguesPage : VisualElement
{
    readonly P11Rest api;
    readonly Loaded<(List<CountryOut> countries, List<CupOut> cups, List<ClubOut> clubs)> loaded;
    string country;

    public LeaguesPage(P11App app)
    {
        api = app.Session.Api;
        style.flexGrow = 1;
        loaded = new Loaded<(List<CountryOut>, List<CupOut>, List<ClubOut>)>(async () =>
        {
            await Countries.Load(api);
            return (await api.Countries() ?? new List<CountryOut>(), await api.Cups() ?? new List<CupOut>(), await api.MyClubs() ?? new List<ClubOut>());
        }, Build, "Loading the leagues and cups…");
        Add(loaded);
    }

    void Reload() => loaded.Reload();

    VisualElement Build((List<CountryOut> countries, List<CupOut> cups, List<ClubOut> clubs) d)
    {
        var page = Kit.Page();
        page.AddToClassList("leagues-page");
        var head = Head.Of("Leagues and Cups", Reload);
        head.AddToClassList("league-head");
        page.Add(head);
        var labels = d.countries.Select(c => $"{c.Name}: {Countries.Count(c.Levels ?? 0, "level")}, {Countries.Count(c.Teams ?? 0, "Team")}").ToList();
        // the first Club's country's League, until another is chosen (P11 todo 2.15)
        country ??= HomeCountry(d.clubs, d.countries);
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
        var competition = SportsUI.Group("competition", league, cupSection);
        void Arrange()
        {
            bool across = country != null && competition.contentRect.width >= 670;
            competition.EnableInClassList("across", across);
            league.style.width = Length.Percent(across ? 64 : 100);
            cupSection.style.width = Length.Percent(across ? 36 : 100);
        }
        competition.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
        void Show(string code)
        {
            country = code;
            league.Clear();
            Arrange();
            league.Add(new Loaded<List<LevelOut>>(async () => await api.CountryLeague(code) ?? new List<LevelOut>(), levels => Levels(code, levels), "Loading the league…"));
        }
        pick.RegisterValueChangedCallback(e =>
        {
            int i = labels.IndexOf(e.newValue);
            if (i >= 0) Show(d.countries[i].Country);
        });
        page.Add(picker);
        page.Add(competition);
        if (country != null) Show(country);
        SportsUI.Columns(cupList, 2, 250, gap: 8);
        var teams = d.clubs.SelectMany(c => (c.Teams ?? new List<TeamSummary>()).Select(t => (club: c, team: t))).ToList();
        foreach (var c in d.cups)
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
                Kit.Text($"{c.Entries} of {c.MaxEntries} entries", "squad-detail"));
            row.Add(text);
            FootballArt.Pitch(row);
            if (c.MaxEntries > 0)
            {
                var fill = SportsUI.Group("cup-fill");
                fill.style.width = Length.Percent(100 * Mathf.Clamp01((float)(c.Entries ?? 0) / c.MaxEntries.Value));
                text.Add(SportsUI.Group("cup-track", fill));
            }
            if (c.Status == "open" && teams.Count > 0)
            {
                var cup = c;
                text.Add(Kit.Button("Enter", () => ShowCupEntry(api, cup, teams, Reload), outline: true));
            }
            cupList.Add(row);
        }
        return page;
    }

    /// <summary>The country of the User's first Club, if it has a League; none without a Club.</summary>
    public static string HomeCountry(List<ClubOut> clubs, List<CountryOut> countries)
    {
        string home = clubs.FirstOrDefault()?.Country;
        return home != null && countries.Any(c => c.Country == home) ? home : null;
    }

    static VisualElement Levels(string code, List<LevelOut> levels)
    {
        var box = new VisualElement();
        foreach (var l in levels)
        {
            var flag = TeamFlag.Of(code, null);
            flag.style.width = 20;
            flag.style.height = 15;
            var title = SportsUI.Group("league-banner", flag, SportsUI.Group("league-copy",
                Kit.Text($"{l.Name} · Level {l.Level}".ToUpperInvariant(), "page-title"),
                Kit.Text($"{Countries.Count(l.Size ?? 0, "Team")} · Round {l.Round}", "muted")));
            FootballArt.Pitch(title);
            box.Add(title);
            var table = new VisualElement();
            table.AddToClassList("standings");
            table.Add(Row("#", "Team", "P", "GD", "GF", "Pts", null, true));
            foreach (var r in l.Standings ?? new List<StandingRow>())
                table.Add(Row($"{r.Position}", r.Name, $"{r.Played}", $"{r.GoalDifference}", $"{r.GoalsFor}", $"{r.Points}", TeamFlag.Of(r.Country, r.Flag?.ToString()), false));
            box.Add(table);
        }
        return box;
    }

    static VisualElement Row(string pos, string team, string p, string gd, string gf, string pts, VisualElement flag, bool head)
    {
        var row = new VisualElement();
        row.AddToClassList(head ? "standing-head" : "standing");
        row.Add(Kit.Text(pos, "st-pos"));
        var name = new VisualElement();
        name.AddToClassList("st-team");
        if (flag != null) { flag.style.width = 16; flag.style.height = 12; flag.style.marginRight = 6; name.Add(flag); }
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
        var dialog = PaymentDialog.Show($"Enter {cup.Name}", new VisualElement[] { which, status },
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
            dialog.Use(payment, async () => await api.EnterCup(cup.Id, new CupEntryIn { TeamId = teamId }));
        }

        which.RegisterValueChangedCallback(e => { _ = LoadFee(); });
        _ = LoadFee();
        return dialog;
    }

    static async Task<long?> EntryFee(P11Rest api, string item)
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

/// <summary>The Market: the listings, making an offer, withdrawing one's own, the offers on one's listings.</summary>
public sealed class MarketPage : VisualElement
{
    readonly P11Rest api;
    readonly Loaded<(List<ListingOut> listings, List<ClubOut> clubs)> loaded;

    public MarketPage(P11App app)
    {
        api = app.Session.Api;
        style.flexGrow = 1;
        loaded = new Loaded<(List<ListingOut>, List<ClubOut>)>(async () =>
            (await api.Listings() ?? new List<ListingOut>(), await api.MyClubs() ?? new List<ClubOut>()), Build, "Loading the market…");
        Add(loaded);
    }

    void Reload() => loaded.Reload();

    static string AskingPrice(long? price) => price is long amount && amount >= 0 ? Fmt.Tokens(amount) : "Price unavailable";

    VisualElement Build((List<ListingOut> listings, List<ClubOut> clubs) d)
    {
        var mine = new HashSet<string>(d.clubs.Select(c => c.Id));
        var page = Kit.Page();
        page.Add(Head.Of("Market", Reload));
        var listings = SportsUI.Group("listings", Kit.Heading("Listings"));
        var sales = SportsUI.Group("own-listings", Kit.Heading("Offers on your listings"));
        page.AddToClassList("market-page");
        var grid = SportsUI.Group("listing-grid");
        listings.Add(grid);
        if (d.listings.Count == 0) listings.Add(Kit.Text("Nothing listed.", "empty"));
        foreach (var l in d.listings)
        {
            var row = new VisualElement();
            row.AddToClassList("match-row");
            var text = SportsUI.Group("listing-info");
            bool own = mine.Contains(l.SellerClubId);
            row.AddToClassList("listing");
            row.EnableInClassList("on-loan", l.Kind == "loan");
            row.Add(TeamArt.Image("listing", "listing-shirt"));
            text.Add(Kit.Text(l.PlayerName, "player-name"));
            text.Add(Kit.Text($"{l.Kind}{(l.LoanDays == null ? "" : $" for {l.LoanDays} days")}  ·  {l.Status}{(own ? "  ·  yours" : "")}", "muted"));
            var price = Kit.Text(AskingPrice(l.Price), "listing-price");
            row.Add(SportsUI.Group("market-copy", text, price));
            row.EnableInClassList("own-sale", own);
            var listing = l;
            if (own) row.Add(Kit.Busy("Withdraw", () => Act.Run(api, () => api.WithdrawListing(listing.Id), "Withdrawn", Reload), outline: true));
            else if (d.clubs.Count > 0) row.Add(Kit.Button("Offer", () => Offer(listing, d.clubs), outline: true));
            row.RegisterCallback<GeometryChangedEvent>(e =>
                row.EnableInClassList("wide-listing", e.newRect.width >= 510));
            grid.Add(row);
        }
        foreach (var l in d.listings.Where(l => mine.Contains(l.SellerClubId) && l.Status == "open"))
        {
            var box = new Foldout { text = $"{l.PlayerName}: {l.Kind}, asking {AskingPrice(l.Price)}", value = false };
            box.AddToClassList("offers");
            var listing = l;
            bool read = false;
            box.RegisterValueChangedCallback(e =>
            {
                if (!e.newValue || read) return;
                read = true;
                box.Add(new Loaded<List<OfferOut>>(async () => await api.ListingOffers(listing.Id) ?? new List<OfferOut>(), Offers, "Loading the offers…"));
            });
            sales.Add(box);
        }
        SportsUI.Columns(grid, 2, 310, gap: 5);
        // Keep the existing lazy offer foldouts in reach even with a long market.
        page.Add(sales.childCount > 1 ? SportsUI.Split(sales, listings, 39, 550) : listings);
        return page;
    }

    VisualElement Offers(List<OfferOut> offers)
    {
        var box = new VisualElement();
        if (offers.Count == 0) box.Add(Kit.Text("No offers yet.", "muted"));
        foreach (var o in offers)
        {
            var row = new VisualElement();
            row.AddToClassList("offer");
            var text = SportsUI.Group("offer-info");
            text.Add(Kit.Text($"{AskingPrice(o.Price)} from Club {Fmt.Short(o.BuyerClubId)}"));
            text.Add(Kit.Text(o.Status, "muted"));
            row.Add(text);
            var offer = o;
            if (o.Status == "open")
            {
                var accept = Kit.Busy("Accept", () => Act.Run(api, () => api.AcceptOffer(offer.Id), "The deal", Reload));
                accept.SetEnabled(o.Price >= 0);
                row.Add(accept);
            }
            box.Add(row);
        }
        return box;
    }

    void Offer(ListingOut l, List<ClubOut> clubs)
    {
        var labels = clubs.Select(c => $"from {c.Name}").ToList();
        var which = new DropdownField("Club", labels, 0);
        which.AddToClassList("form-field");
        // the payment dialog (P11 todo 1.5.65): the chosen Club pays the asking price, the Wallet helping
        Payment PaymentFor(int i) =>
            Payment.Priced(api, $"{(l.Kind == "loan" ? "Loaning" : "Buying")} {l.PlayerName}", l.Price, clubs[Math.Max(0, i)].Id);
        PaymentDialog dialog = null;
        which.RegisterValueChangedCallback(_ => dialog?.Use(PaymentFor(which.index)));
        dialog = PaymentDialog.ShowForm($"Offer for {l.PlayerName}", new VisualElement[] { which }, PaymentFor(0),
            () => new OfferIn { ClubId = clubs[Math.Max(0, which.index)].Id, Price = l.Price }, async request =>
        {
            var o = await api.MakeOffer(l.Id, request);
            if (o != null) Notices.Add($"Offer {Fmt.Short(o.Id)} made ({o.Status})");
            return o;
        }, api, Reload);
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
        loaded = new Loaded<RestMe>(() => api.Me(), Build, "Loading the account…");
        Add(loaded);
    }

    VisualElement Build(RestMe m)
    {
        var page = Kit.Page();
        var body = SportsUI.Group("account-body", Kit.Text("ACCOUNT", "page-title"));
        page.Add(body);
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
        body.Add(SportsUI.Split(dates, Kit.Button("Sign out", app.SignOut, outline: true), 74, 600));
        if (m.DeletionEffectiveAt != null) body.Add(Kit.Text($"Deletion on {m.DeletionEffectiveAt}", "warning"));
        var actions = SportsUI.Group("account-deletion", Kit.Heading("Account deletion"));
        if (m.DeletionEffectiveAt == null)
            actions.Add(Kit.Destructive("Delete the account", () => Act.Run(api, () => api.RequestDeletion(), "Deletion requested: 30 days to cancel", () => loaded.Reload())));
        else
            actions.Add(Kit.Busy("Cancel the deletion", () => Act.Run(api, () => api.CancelDeletion(), "Deletion canceled", () => loaded.Reload()), outline: true));
        body.Add(actions);
        return page;
    }
}
