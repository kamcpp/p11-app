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
        var head = Kit.Row(Kit.Heading(title));
        head.AddToClassList("page-head");
        head.Add(new VisualElement { style = { flexGrow = 1 } });
        if (refresh != null)
        {
            var r = P11Icons.Of(P11Icons.Refresh, 22);
            r.AddToClassList("icon-button");
            r.RegisterCallback<ClickEvent>(_ => refresh());
            head.Add(r);
        }
        foreach (var m in more) head.Add(m);
        return head;
    }
}

/// <summary>The Wallet: the balances, investing, the monthly plan, moving Tokens, the ledger.</summary>
public sealed class WalletPage : VisualElement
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
            (await api.Wallet(), await api.MyClubs() ?? new List<ClubOut>(), await api.Prices(), await api.LedgerEntries(limit: 30) ?? new List<LedgerEntry>()),
            Build, "Loading the Wallet…");
        Add(loaded);
    }

    void Reload() => loaded.Reload();

    /// <summary>A balance, its total large (kam, 2026-12-23: "use a bigger font to show the wallet balance"): the
    /// Wallet's largest, each Club's a size smaller.</summary>
    static VisualElement Balance(string name, BalanceOut b, bool wallet = false)
    {
        var row = new VisualElement();
        row.AddToClassList("balance");
        var text = new VisualElement { style = { flexGrow = 1 } };
        text.Add(Kit.Text(name, wallet ? "balance-name-big" : "balance-name"));
        text.Add(Kit.Text($"earned {Fmt.Tokens(b?.Earned ?? 0)}, bought {Fmt.Tokens(b?.Bought ?? 0)}", "muted"));
        row.Add(text);
        row.Add(Kit.Text(Fmt.Tokens(b?.Total ?? 0), wallet ? "balance-total-big" : "balance-total"));
        return row;
    }

    VisualElement Build((WalletOut w, List<ClubOut> clubs, PricesOut prices, List<LedgerEntry> ledger) d)
    {
        var names = d.clubs.ToDictionary(c => c.Id, c => c.Name);
        var page = Kit.Page();
        page.Add(Head.Of("Balances", Reload));
        page.Add(Balance("Wallet", d.w?.Wallet, wallet: true));
        foreach (var b in d.w?.Clubs ?? new List<BalanceOut>())
            page.Add(Balance(names.TryGetValue(b.ClubId ?? "", out var n) ? n : $"Club {Fmt.Short(b.ClubId)}", b));
        page.Add(Kit.Heading("Invest"));
        var pr = d.prices;
        var ladder = string.Join(", ", (pr?.BonusLadder ?? new List<BonusTier>()).Select(t => $"{t.BonusPercent}% from {t.FromEur} euros"));
        page.Add(Kit.Text($"{pr?.TokensPerEur} Tokens a euro, {pr?.MinPurchaseEur} to {pr?.MaxPurchaseEur} euros; bonus {ladder} (at most {Fmt.Tokens(pr?.BonusCapTokensMonth ?? 0)} a month).", "wrap"));
        var invest = Kit.FieldRow(amount, Kit.Busy("Invest", Invest));
        invest.style.maxWidth = 320;
        page.Add(invest);
        page.Add(Kit.Text(d.w?.Plan == null ? "No monthly investment." : $"Monthly: {d.w.Plan.AmountEur} euros ({d.w.Plan.Status})"));
        page.Add(Kit.Row(
            Kit.Busy("Set as monthly", async () =>
            {
                var p = await Act.Run(api, () => api.PlanPut(new PlanIn { AmountEur = Kit.Number(amount) }), "Monthly investment set");
                if (p?.CheckoutUrl != null) Application.OpenURL(p.CheckoutUrl);
                Reload();
            }, outline: true),
            Kit.Busy("Stop monthly", () => Act.Run(api, () => api.PlanDelete(), "Monthly investment stopped", Reload), outline: true)));
        if (d.clubs.Count > 0)
        {
            page.Add(Kit.Heading("Move Tokens (they keep their kind)"));
            move.style.width = 160;
            page.Add(move);
            foreach (var c in d.clubs)
            {
                string id = c.Id;
                var row = Kit.Row(Kit.Text(c.Name, "move-club"),
                    Kit.Busy("Bought → Club", () => Move(id, "club", true), outline: true),
                    Kit.Busy("Earned → Club", () => Move(id, "club", false), outline: true),
                    Kit.Busy("Bought → Wallet", () => Move(id, "wallet", true), outline: true),
                    Kit.Busy("Earned → Wallet", () => Move(id, "wallet", false), outline: true));
                page.Add(row);
            }
        }
        page.Add(Kit.Heading("Ledger (latest 30)"));
        foreach (var e in d.ledger)
        {
            var row = new VisualElement();
            row.AddToClassList("ledger");
            long earned = e.EarnedDelta ?? 0, bought = e.BoughtDelta ?? 0;
            row.Add(Kit.Text($"{e.Reason}  {(earned >= 0 ? "+" : "")}{earned} earned, {(bought >= 0 ? "+" : "")}{bought} bought"));
            row.Add(Kit.Text($"{e.CreatedAt}  {(e.ClubId == null ? "Wallet" : names.TryGetValue(e.ClubId, out var cn) ? cn : Fmt.Short(e.ClubId))}", "muted"));
            page.Add(row);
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
        page.Add(Head.Of("Leagues", Reload));
        var labels = d.countries.Select(c => $"{c.Name}: {Countries.Count(c.Levels ?? 0, "level")}, {Countries.Count(c.Teams ?? 0, "Team")}").ToList();
        var pick = new DropdownField("A country", labels, d.countries.FindIndex(c => c.Country == country));
        pick.AddToClassList("form-field");
        pick.style.width = 420;
        var league = new VisualElement();
        void Show(string code)
        {
            country = code;
            league.Clear();
            league.Add(new Loaded<List<LevelOut>>(async () => await api.CountryLeague(code) ?? new List<LevelOut>(), levels => Levels(code, levels), "Loading the league…"));
        }
        pick.RegisterValueChangedCallback(e =>
        {
            int i = labels.IndexOf(e.newValue);
            if (i >= 0) Show(d.countries[i].Country);
        });
        page.Add(pick);
        page.Add(league);
        if (country != null) Show(country);
        page.Add(Kit.Heading("Cups"));
        var teams = d.clubs.SelectMany(c => (c.Teams ?? new List<TeamSummary>()).Select(t => (club: c, team: t))).ToList();
        foreach (var c in d.cups)
        {
            var row = new VisualElement();
            row.AddToClassList("match-row");
            var text = new VisualElement { style = { flexGrow = 1 } };
            text.Add(Kit.Text($"{c.Name} ({c.Status})"));
            text.Add(Kit.Text($"starts {c.StartsAt}; {c.Entries} of {c.MaxEntries} entries", "muted"));
            row.Add(text);
            if (c.Status == "open" && teams.Count > 0)
            {
                var cup = c;
                row.Add(Kit.Button("Enter", () => Enter(cup, teams), outline: true));
            }
            page.Add(row);
        }
        return page;
    }

    static VisualElement Levels(string code, List<LevelOut> levels)
    {
        var box = new VisualElement();
        foreach (var l in levels)
        {
            var flag = TeamFlag.Of(code, null, false);
            flag.style.width = 20;
            flag.style.height = 15;
            box.Add(Kit.Row(flag, Kit.Text($"{l.Name}: level {l.Level}, {Countries.Count(l.Size ?? 0, "Team")}, round {l.Round}", "level-title")));
            var table = new VisualElement();
            table.AddToClassList("standings");
            table.Add(Row("#", "Team", "P", "GD", "GF", "Pts", null, true));
            foreach (var r in l.Standings ?? new List<StandingRow>())
                table.Add(Row($"{r.Position}", r.Bot == true ? $"{r.Name} (Bot)" : r.Name, $"{r.Played}", $"{r.GoalDifference}", $"{r.GoalsFor}", $"{r.Points}", TeamFlag.Of(r.Country, null, r.Bot == true), false));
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
        return row;
    }

    void Enter(CupOut cup, List<(ClubOut club, TeamSummary team)> teams)
    {
        var labels = teams.Select(x => $"{x.club.Name}: {x.team.Name}").ToList();
        var which = new DropdownField("Team", labels, 0);
        which.AddToClassList("form-field");
        // the payment dialog (P11 todo 1.5.65): the chosen Team's Club pays the fee, the Wallet helping
        PaymentDialog dialog = null;
        async void Use()
        {
            int i = Math.Max(0, labels.IndexOf(which.value));
            var prices = await api.Prices();
            dialog?.Use(new Payment(api, new[] { ($"The entry fee for {cup.Name}", (long?)prices?.Prices?[cup.FeeItem ?? ""] ?? 0) }, teams[i].club.Id));
        }
        which.RegisterValueChangedCallback(_ => Use());
        dialog = PaymentDialog.Show($"Enter {cup.Name}", new VisualElement[] { which },
            new Payment(api, new[] { ($"The entry fee for {cup.Name}", 0L) }, teams.Count > 0 ? teams[0].club.Id : null), async () =>
            {
                int i = Math.Max(0, labels.IndexOf(which.value));
                return await api.EnterCup(cup.Id, new CupEntryIn { TeamId = teams[i].team.Id });
            }, api, Reload);
        Use();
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

    VisualElement Build((List<ListingOut> listings, List<ClubOut> clubs) d)
    {
        var mine = new HashSet<string>(d.clubs.Select(c => c.Id));
        var page = Kit.Page();
        page.Add(Head.Of("Listings", Reload));
        if (d.listings.Count == 0) page.Add(Kit.Text("Nothing listed.", "muted"));
        foreach (var l in d.listings)
        {
            var row = new VisualElement();
            row.AddToClassList("match-row");
            var text = new VisualElement { style = { flexGrow = 1 } };
            bool own = mine.Contains(l.SellerClubId);
            text.Add(Kit.Text($"{l.PlayerName}: {l.Kind}{(l.LoanDays == null ? "" : $" for {l.LoanDays} days")}, {Fmt.Tokens(l.Price ?? 0)}"));
            text.Add(Kit.Text($"{l.Status}{(own ? ", yours" : "")}", "muted"));
            row.Add(text);
            var listing = l;
            if (own) row.Add(Kit.Busy("Withdraw", () => Act.Run(api, () => api.WithdrawListing(listing.Id), "Withdrawn", Reload), outline: true));
            else if (d.clubs.Count > 0) row.Add(Kit.Button("Offer", () => Offer(listing, d.clubs), outline: true));
            page.Add(row);
        }
        page.Add(Kit.Heading("Offers on your listings"));
        foreach (var l in d.listings.Where(l => mine.Contains(l.SellerClubId) && l.Status == "open"))
        {
            var box = new Foldout { text = $"{l.PlayerName}: {l.Kind}, asking {Fmt.Tokens(l.Price ?? 0)}", value = false };
            box.AddToClassList("offers");
            var listing = l;
            bool read = false;
            box.RegisterValueChangedCallback(e =>
            {
                if (!e.newValue || read) return;
                read = true;
                box.Add(new Loaded<List<OfferOut>>(async () => await api.ListingOffers(listing.Id) ?? new List<OfferOut>(), Offers, "Loading the offers…"));
            });
            page.Add(box);
        }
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
            var text = new VisualElement { style = { flexGrow = 1 } };
            text.Add(Kit.Text($"{Fmt.Tokens(o.Price ?? 0)} from Club {Fmt.Short(o.BuyerClubId)}"));
            text.Add(Kit.Text(o.Status, "muted"));
            row.Add(text);
            var offer = o;
            if (o.Status == "open") row.Add(Kit.Busy("Accept", () => Act.Run(api, () => api.AcceptOffer(offer.Id), "The deal", Reload)));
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
            new Payment(api, new[] { ($"{(l.Kind == "loan" ? "Loaning" : "Buying")} {l.PlayerName}", l.Price ?? 0) }, clubs[Math.Max(0, i)].Id);
        PaymentDialog dialog = null;
        which.RegisterValueChangedCallback(_ => dialog?.Use(PaymentFor(labels.IndexOf(which.value))));
        dialog = PaymentDialog.Show($"Offer for {l.PlayerName}", new VisualElement[] { which }, PaymentFor(0), async () =>
        {
            int i = Math.Max(0, labels.IndexOf(which.value));
            var o = await api.MakeOffer(l.Id, new OfferIn { ClubId = clubs[i].Id, Price = l.Price });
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
        page.Add(Kit.Heading(m.Username));
        page.Add(Kit.Text($"{m.Email}, born {m.DateOfBirth}, since {m.CreatedAt}; {m.Status}", "wrap"));
        if (m.DeletionEffectiveAt != null) page.Add(Kit.Text($"Deletion on {m.DeletionEffectiveAt}", "warning"));
        var actions = Kit.Row(Kit.Button("Sign out", app.SignOut));
        if (m.DeletionEffectiveAt == null)
            actions.Add(Kit.Busy("Delete the account", () => Act.Run(api, () => api.RequestDeletion(), "Deletion requested: 30 days to cancel", () => loaded.Reload()), outline: true));
        else
            actions.Add(Kit.Busy("Cancel the deletion", () => Act.Run(api, () => api.CancelDeletion(), "Deletion canceled", () => loaded.Reload()), outline: true));
        page.Add(actions);
        return page;
    }
}
