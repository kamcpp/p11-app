// The Clubs pages (step 1.6.5b2), as the web's (webapp/lib/src/clubs_screen.dart): the User's Clubs as cards and
// creating one (ADR-0036: one per country, ADR-0212: eight), and a Club's page: its Teams, creating another Team or a
// youth team (the payment section), the signing offers. Every wait shown, every outcome a notification.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using P11.Protocol.Rest;
using UnityEngine.UIElements;

/// <summary>The names of the countries and nationalities, read once per sign-in (the web's session.countryName).</summary>
public static class Countries
{
    static Dictionary<string, string> names = new Dictionary<string, string>();
    static Task loading;

    public static string Name(string code) => code != null && names.TryGetValue(code, out var n) ? n : code ?? "";

    public static Task Load(P11Rest api) => loading ??= Read(api);

    public static void Forget()
    {
        loading = null;
        names = new Dictionary<string, string>();
    }

    static async Task Read(P11Rest api)
    {
        try
        {
            var all = new Dictionary<string, string>();
            foreach (var c in await api.ConfigNationalities() ?? new List<CountryName>()) all[c.Code] = c.Name;
            foreach (var c in await api.ConfigCountries() ?? new List<CountryName>()) all[c.Code] = c.Name;
            names = all;
        }
        catch (Exception) { loading = null; }
    }

    public static string Count(long n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
}

/// <summary>The User's Clubs as cards, and creating one.</summary>
public sealed class ClubsPage : VisualElement
{
    readonly P11App app;
    readonly P11Rest api;
    Loaded<(List<ClubOut> clubs, List<CountryName> countries, List<CountryOut> leagues)> loaded;

    public ClubsPage(P11App app)
    {
        this.app = app;
        api = app.Session.Api;
        style.flexGrow = 1;
        loaded = new Loaded<(List<ClubOut>, List<CountryName>, List<CountryOut>)>(Load, Build, "Loading your Clubs…");
        Add(loaded);
    }

    async Task<(List<ClubOut>, List<CountryName>, List<CountryOut>)> Load()
    {
        await Countries.Load(api);
        return (await api.MyClubs() ?? new List<ClubOut>(), await api.ConfigCountries() ?? new List<CountryName>(), await api.Countries() ?? new List<CountryOut>());
    }

    void Reload() => loaded.Reload();

    VisualElement Build((List<ClubOut> clubs, List<CountryName> countries, List<CountryOut> leagues) d)
    {
        var page = Kit.Page();
        var teams = d.leagues.Where(l => l.Country != null).ToDictionary(l => l.Country, l => l.Teams ?? 0);
        var taken = new HashSet<string>(d.clubs.Select(c => c.Country));
        var head = Kit.Row(Kit.Heading("My Clubs"));
        head.AddToClassList("page-head");
        head.Add(new VisualElement { style = { flexGrow = 1 } });
        var refresh = P11Icons.Of(P11Icons.Refresh, 22);
        refresh.AddToClassList("icon-button");
        refresh.RegisterCallback<ClickEvent>(_ => Reload());
        head.Add(refresh);
        var create = Kit.Button("+  Create Club", () => Create(d.countries, teams, taken));
        create.SetEnabled(taken.Count < d.countries.Count);
        head.Add(create);
        page.Add(head);
        if (d.clubs.Count == 0) page.Add(Kit.Text("No Club yet: create one.", "muted"));
        // a friendly from any of the User's own Teams, chosen first in its dialog (P11 todo 1.5.74)
        if (d.clubs.Count > 0)
        {
            var own = FriendlyDialogs.OwnTeams(d.clubs);
            var friendly = Kit.Row(Kit.Button("Invite For Friendly", () => FriendlyDialogs.Invite(api, own, Reload)),
                Kit.Button("Play Against Bot", () => FriendlyDialogs.PlayBot(api, own, Reload), outline: true));
            friendly.name = "clubs-friendly";
            page.Add(friendly);
        }
        var cards = new VisualElement();
        cards.AddToClassList("cards");
        foreach (var c in d.clubs) cards.Add(ClubCard(c, () => app.Open($"/clubs/{c.Id}"), api));
        page.Add(cards);
        return page;
    }

    void Create(List<CountryName> countries, Dictionary<string, long> teams, HashSet<string> taken)
    {
        var name = Kit.Field("Name");
        var city = Kit.Field("City");
        // the countries as the web lists them: a taken one marked and refused, the others with their Teams
        var labels = countries.Select(c => taken.Contains(c.Code) ? $"{c.Name} (you have a Club here)"
            : teams.TryGetValue(c.Code, out var n) ? $"{c.Name} ({Countries.Count(n, "Team")})" : c.Name).ToList();
        var country = new DropdownField("Country", labels, -1);
        country.AddToClassList("form-field");
        var pick = Kit.Text("", "warning");
        country.RegisterValueChangedCallback(e =>
        {
            int i = labels.IndexOf(e.newValue);
            pick.text = i >= 0 && taken.Contains(countries[i].Code) ? "You have a Club in that country already." : "";
        });
        // the payment dialog (P11 todo 1.5.65): the Wallet pays a Club and its first Team
        var pay = new Payment(api, new (string, long)[] { ("A Club", 7000), ("Its first Team of 22 Players", 3500) });
        PaymentDialog.Show("Create Club", new VisualElement[]
        {
            Kit.Text("A Club, and its first Team of 22 Players."), name, country, pick, city,
        }, pay, async () =>
        {
            int i = labels.IndexOf(country.value);
            if (i < 0) throw new P11.Protocol.ApiException(400, "no_country", "Choose the Club's country.");
            if (taken.Contains(countries[i].Code)) throw new P11.Protocol.ApiException(400, "taken", "You have a Club in that country already.");
            return await api.CreateClub(new NewClub { Name = name.value.Trim(), Country = countries[i].Code, City = city.value.Trim() });
        }, api, Reload);
    }

    /// <summary>A Club as a card: its flag, name, city and country, its Teams, and Manage Club.</summary>
    public static VisualElement ClubCard(ClubOut club, Action manage, P11Rest api = null)
    {
        var card = Kit.Card();
        card.AddToClassList("club-card");
        card.Add(Kit.Row(Flag(club, 24), Kit.Text(club.Name, "card-title")));
        card.Add(Kit.Text($"{club.City}, {Countries.Name(club.Country)}"));
        foreach (var t in club.Teams ?? new List<TeamSummary>())
        {
            // the Club's flag and name are the card's already, not said again (kam, 2026-12-30)
            var line = Kit.Row(Kit.Text(P11.Protocol.TeamLine.Of(club.Name, t.Name, t.Kind, Countries.Count(t.Players ?? 0, "Player"))));
            // its invitations waiting for an answer (P11 todo 1.5.71, ADR-0397)
            if (api != null) line.Add(InvitationsPage.Count(api, t.Id));
            card.Add(line);
        }
        // a Club without a Team says so (kam: "when no team, it must show No Team with a caution sign")
        if ((club.Teams?.Count ?? 0) == 0)
        {
            var warn = P11Icons.Of(P11Icons.Warning, 20);
            warn.AddToClassList("warning");
            card.Add(Kit.Row(warn, Kit.Text("No Team", "warning-strong")));
        }
        var manageButton = Kit.Button("Manage Club", manage, outline: true);
        manageButton.AddToClassList("card-action");
        card.Add(manageButton);
        card.RegisterCallback<ClickEvent>(e => { if (e.target == card) manage(); });
        return card;
    }

    /// <summary>A Club's flag: its own design if set, else its country's (ADR-0286).</summary>
    public static VisualElement Flag(ClubOut club, int height)
    {
        var f = TeamFlag.Of(club.Country, club.Flag?.Type == JTokenType.Object ? club.Flag.ToString() : null, false);
        f.style.height = height;
        f.style.width = height * 4 / 3;
        return f;
    }
}

/// <summary>Managing a Club: its Teams as cards, creating another Team or a youth team, signings (ADR-0207: paid from
/// the Club's balance).</summary>
public sealed class ClubPage : VisualElement
{
    readonly P11App app;
    readonly P11Rest api;
    readonly string clubId;
    readonly Loaded<(ClubOut club, BalanceOut balance, JToken offers, PricesOut prices)> loaded;

    public ClubPage(P11App app, string clubId)
    {
        this.app = app;
        api = app.Session.Api;
        this.clubId = clubId;
        style.flexGrow = 1;
        loaded = new Loaded<(ClubOut, BalanceOut, JToken, PricesOut)>(Load, Build, "Loading the Club…");
        Add(loaded);
    }

    async Task<(ClubOut, BalanceOut, JToken, PricesOut)> Load()
    {
        await Countries.Load(api);
        return (await api.GetClub(clubId), await api.ClubBalance(clubId), await api.SigningOffers(clubId), await api.Prices());
    }

    void Reload() => loaded.Reload();

    VisualElement Build((ClubOut club, BalanceOut balance, JToken offers, PricesOut prices) d)
    {
        var club = d.club;
        var page = Kit.Page();
        var back = Kit.Link("‹  My Clubs", () => app.ShowTab(1));
        page.Add(back);
        var head = Kit.Row(ClubsPage.Flag(club, 28), Kit.Text(club.Name, "page-title"));
        head.Add(new VisualElement { style = { flexGrow = 1 } });
        var refresh = P11Icons.Of(P11Icons.Refresh, 22);
        refresh.AddToClassList("icon-button");
        refresh.RegisterCallback<ClickEvent>(_ => Reload());
        head.Add(refresh);
        page.Add(head);
        var b = d.balance;
        page.Add(Kit.Text($"{club.City}, {Countries.Name(club.Country)}. Balance {Fmt.Tokens(b?.Total ?? 0)} (earned {b?.Earned ?? 0}, bought {b?.Bought ?? 0})."));
        if (club.FanSupportUntil != null) page.Add(Kit.Text($"Fan Support until {club.FanSupportUntil}"));
        bool hasYouth = club.Teams?.Any(t => t.Kind == "youth") ?? false;
        var teamsHead = Kit.Row(Kit.Heading("Teams"));
        teamsHead.Add(new VisualElement { style = { flexGrow = 1 } });
        teamsHead.Add(Kit.Button("+  Create Team", () => CreateTeam(club, d.prices, youth: false), outline: true));
        var youth = Kit.Button("+  Create youth team", () => CreateTeam(club, d.prices, youth: true), outline: true);
        youth.SetEnabled(!hasYouth);
        teamsHead.Add(youth);
        page.Add(teamsHead);
        var cards = new VisualElement();
        cards.AddToClassList("cards");
        foreach (var t in club.Teams ?? new List<TeamSummary>()) cards.Add(TeamCard(t, club, () => app.Open($"/teams/{t.Id}")));
        page.Add(cards);
        page.Add(Offers(club, d.offers, d.prices));
        return page;
    }

    /// <summary>A Team as a card: its name and kind, its Players, and Manage Team.</summary>
    static VisualElement TeamCard(TeamSummary team, ClubOut club, Action manage)
    {
        var card = Kit.Card();
        card.AddToClassList("team-card");
        var kind = P11Icons.Of(team.Kind == "youth" ? P11Icons.Youth : P11Icons.Groups, 24);
        card.Add(Kit.Row(ClubsPage.Flag(club, 22), kind, Kit.Text(team.Name, "card-title")));
        card.Add(Kit.Text($"{(team.Kind == "youth" ? "Youth team" : "Team")}, {Countries.Count(team.Players ?? 0, "Player")}"));
        var manageButton = Kit.Button("Manage Team", manage, outline: true);
        manageButton.AddToClassList("card-action");
        card.Add(manageButton);
        card.RegisterCallback<ClickEvent>(e => { if (e.target == card) manage(); });
        return card;
    }

    void CreateTeam(ClubOut club, PricesOut prices, bool youth)
    {
        string what = youth ? "youth team" : "Team";
        long? price = (long?)prices?.Prices?[youth ? "youth_team" : "team"];
        // the payment dialog (P11 todo 1.5.65): the Club's balance pays, the Wallet helping
        var pay = new Payment(api, new[] { (youth ? "A youth team of 13 Players" : "A Team of 22 Players", price ?? 0) }, club.Id);
        PaymentDialog.Show($"Create {what}", new VisualElement[]
        {
            Kit.Text(youth ? $"A youth team of 13 Players aged 13 to 17, for {club.Name}." : $"Another Team of 22 Players for {club.Name}."),
        }, pay, async () => youth ? await api.BuyYouthTeam(club.Id) : await api.BuyTeam(club.Id), api, Reload); // (the page shows the new Team once the saga is done, kam: "or when")
    }

    /// <summary>Today's Players to sign, closed until opened (kam, 2026-12-23).</summary>
    VisualElement Offers(ClubOut club, JToken offers, PricesOut prices)
    {
        var list = offers?["offers"] as JArray ?? new JArray();
        var box = new Foldout { text = $"Signing offers ({list.Count})  ·  Today's Players to sign", value = false };
        box.AddToClassList("offers");
        foreach (var o in list)
        {
            var p = o["player"];
            var row = new VisualElement();
            row.AddToClassList("offer");
            var flag = TeamFlag.Of((string)p?["nationality"], null, false);
            flag.style.height = 18;
            flag.style.width = 24;
            var text = new VisualElement { style = { flexGrow = 1 } };
            text.Add(Kit.Text($"{p?["first_name"]} {p?["last_name"]}, {Fmt.Years((double?)p?["age"] ?? 0)}"));
            text.Add(Kit.Text($"{Fmt.Words((string)o["best_role_id"])}, score {o["total_score"]}, {Countries.Name((string)p?["nationality"])}", "muted"));
            row.Add(flag);
            row.Add(text);
            string offerId = (string)o["offer_id"];
            // the payment dialog (P11 todo 1.5.65): the signing's price from the Club, the Wallet helping
            string who = $"{p?["first_name"]} {p?["last_name"]}";
            row.Add(Kit.Button("Sign", () => PaymentDialog.Show($"Sign {who}", null,
                new Payment(api, new[] { ($"Signing {who}", (long?)prices?.Prices?["signing"] ?? 0) }, club.Id),
                async () => await api.Sign(club.Id, new SigningIn { OfferId = offerId }), api, Reload)));
            box.Add(row);
        }
        return box;
    }
}
