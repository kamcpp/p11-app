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
        page.AddToClassList("clubs-page");
        var head = Kit.Row(Kit.Title("My Clubs"));
        head.AddToClassList("page-head");
        head.AddToClassList("clubs-head");
        head.Add(new VisualElement { style = { flexGrow = 1 } });
        var refresh = P11Icons.Action(P11Icons.Refresh, "Refresh", () => Reload());
        head.Add(refresh);
        var create = Kit.Button("Create Club", () => Create(d.countries, teams, taken));
        create.SetEnabled(taken.Count < d.countries.Count);
        head.Add(create);
        page.Add(head);
        if (d.clubs.Count == 0) page.Add(Kit.Text("No Club yet: create one.", "muted"));
        // a friendly from any of the User's own Teams, chosen first in its dialog (P11 todo 1.5.74)
        if (d.clubs.Count > 0)
        {
            var own = FriendlyDialogs.OwnTeams(d.clubs);
            var friendly = Kit.Row(Kit.Button("Invite for friendly", () => FriendlyDialogs.Invite(api, own, Reload), outline: true),
                Kit.Button("Play against bot", () => FriendlyDialogs.PlayBot(api, own, Reload), outline: true));
            friendly.name = "clubs-friendly";
            page.Add(friendly);
            bool inline = false;
            page.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                bool room = page.contentViewport.layout.width >= 930;
                if (room == inline) return;
                inline = room;
                if (room) head.Insert(head.IndexOf(create), friendly);
                else page.Insert(1, friendly);
            });
        }
        var cards = new VisualElement();
        SportsUI.Columns(cards, 1, 322);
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
        pick.style.display = DisplayStyle.None;
        country.RegisterValueChangedCallback(e =>
        {
            int i = labels.IndexOf(e.newValue);
            pick.text = i >= 0 && taken.Contains(countries[i].Code) ? "You have a Club in that country already." : "";
            pick.style.display = pick.text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        });
        // the payment dialog (P11 todo 1.5.65): the Wallet pays a Club and its first Team
        var pay = new Payment(api, new (string, long)[] { ("A Club", 7000), ("Its first Team of 22 Players", 3500) });
        PaymentDialog.ShowForm("Create Club", new VisualElement[]
        {
            Kit.Text("A Club, and its first Team of 22 Players."), name, country, pick, city,
        }, pay, () =>
        {
            int i = labels.IndexOf(country.value);
            if (i < 0) throw new FieldError(country, "Choose the Club's country.");
            if (taken.Contains(countries[i].Code)) throw new FieldError(country, "You have a Club in that country already.");
            return new NewClub { Name = name.value.Trim(), Country = countries[i].Code, City = city.value.Trim() };
        }, async request => await api.CreateClub(request), api, Reload);
    }

    /// <summary>A Club as a card: its flag, name, city and country, its Teams, and Manage Club.</summary>
    public static VisualElement Banner(ClubOut club)
    {
        var place = SportsUI.Group("club-place", Flag(club, 14),
            Kit.Text($"{club.City}, {Countries.Name(club.Country)}", "squad-detail"));
        var copy = SportsUI.Group("club-copy", Kit.Text(club.Name?.ToUpperInvariant(), "page-title"), place);
        var art = TeamArt.Fabric(club.Kit);
        // Prefer the actual cached crest when the viewer has supplied one.
        var id = club.Teams?.FirstOrDefault(t => t.Kind != "youth")?.Id;
        if (TeamLook.CrestOf(id) is UnityEngine.Texture2D crest)
        {
            art = SportsUI.Group("cloth");
            art.style.backgroundImage = crest;
            art.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        }
        var space = SportsUI.Group("cloth-space");
        var banner = SportsUI.Group("club-banner", art, space, copy);
        banner.EnableInClassList("long-club", (club.Name?.Length ?? 0) > 18);
        banner.RegisterCallback<GeometryChangedEvent>(e =>
            banner.EnableInClassList("compact-crest", e.newRect.width < 425));
        // Fit the fabric inside its actual column, including on taller multi-team cards.
        space.RegisterCallback<GeometryChangedEvent>(e =>
        {
            const float aspect = 443f / 337f;
            float width = Math.Min(e.newRect.width, banner.layout.height * aspect);
            art.style.width = width;
            art.style.top = art.style.bottom = Math.Max(0, (banner.layout.height - width / aspect) / 2);
        });
        return banner;
    }

    public static VisualElement ClubCard(ClubOut club, Action manage, P11Rest api = null)
    {
        var card = Kit.Card();
        card.AddToClassList("club-card");
        var identity = Banner(club);
        var teams = SportsUI.Group("club-teams");
        card.Add(SportsUI.Split(identity, teams, 53, 500));
        foreach (var t in club.Teams ?? new List<TeamSummary>())
        {
            // the Club's flag and name are the card's already, not said again (kam, 2026-12-30)
            var line = Kit.Row(Kit.Text(P11.Protocol.TeamLine.Of(club.Name, t.Name, t.Kind, Countries.Count(t.Players ?? 0, "Player"))));
            // its invitations waiting for an answer (P11 todo 1.5.71, ADR-0397)
            line.AddToClassList("club-team");
            line.Insert(0, TeamArt.Jersey(club.Kit, t.Kind == "youth"));
            if (api != null) line.Add(InvitationsPage.Count(api, t.Id));
            teams.Add(line);
        }
        // a Club without a Team says so (kam: "when no team, it must show No Team with a caution sign")
        if ((club.Teams?.Count ?? 0) == 0)
        {
            var warn = P11Icons.Of(P11Icons.Warning, 20);
            warn.AddToClassList("warning");
            teams.Add(Kit.Row(warn, Kit.Text("No Team", "warning-strong")));
        }
        var manageButton = Kit.Button("Manage Club", manage, outline: true);
        manageButton.AddToClassList("card-action");
        teams.Add(manageButton);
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
        page.AddToClassList("club-detail");
        var back = Kit.Link("‹  My Clubs", () => app.Open("/clubs"));
        page.Add(Kit.Row(back, new VisualElement { style = { flexGrow = 1 } },
            P11Icons.Action(P11Icons.Refresh, "Refresh", Reload)));
        var b = d.balance;
        var banner = ClubsPage.Banner(club);
        if (club.FanSupportUntil != null)
            banner.Q(className: "club-copy").Add(Kit.Text($"Fan Support until {club.FanSupportUntil}", "wrap"));
        bool large = WalletPage.LargeAmount(b);
        string separator = large ? "\n" : "   /   ";
        var funds = SportsUI.Group("club-funds", Kit.Text("Club balance", "player-name"),
            Kit.Text(Fmt.Tokens(b?.Total ?? 0), "token-value"),
            Kit.Text($"Earned {b?.Earned ?? 0:N0}{separator}Bought {b?.Bought ?? 0:N0}", "muted"));
        funds.EnableInClassList("large-balance", large);
        page.Add(SportsUI.Split(banner, funds, large ? 53 : 62, 500));
        bool hasYouth = club.Teams?.Any(t => t.Kind == "youth") ?? false;
        var teamsHead = Kit.Row();
        teamsHead.AddToClassList("team-creation");
        teamsHead.Add(Kit.Button("Create Team", () => CreateTeam(club, d.prices, youth: false), outline: true));
        var youth = Kit.Button("Create youth team", () => CreateTeam(club, d.prices, youth: true), outline: true);
        youth.SetEnabled(!hasYouth);
        teamsHead.Add(youth);
        page.Add(SportsUI.Group("team-overview", Kit.Heading("Teams"), teamsHead));
        var cards = new VisualElement();
        SportsUI.Columns(cards, 2, 322);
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
        var identity = SportsUI.Group("team-summary", Kit.Text(team.Name, "card-title"),
            SportsUI.Group("club-place", ClubsPage.Flag(club, 14),
                Kit.Text($"{(team.Kind == "youth" ? "Youth team" : "Team")}, {Countries.Count(team.Players ?? 0, "Player")}", "wrap")));
        card.Add(TeamArt.Jersey(club.Kit, team.Kind == "youth"));
        card.Add(identity);
        var manageButton = Kit.Button("Manage Team", manage, outline: true);
        manageButton.AddToClassList("card-action");
        identity.Add(manageButton);
        card.RegisterCallback<ClickEvent>(e => { if (e.target == card) manage(); });
        return card;
    }

    void CreateTeam(ClubOut club, PricesOut prices, bool youth)
    {
        string what = youth ? "youth team" : "Team";
        long? price = Payment.PriceOf(prices, youth ? "youth_team" : "team");
        // the payment dialog (P11 todo 1.5.65): the Club's balance pays, the Wallet helping
        var pay = Payment.Priced(api, youth ? "A youth team of 13 Players" : "A Team of 22 Players", price, club.Id);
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
        var grid = SportsUI.Group("signing-list");
        SportsUI.Columns(grid, 2, 410, gap: 6);
        box.Add(grid);
        foreach (var o in list)
        {
            var p = o["player"];
            var row = new VisualElement();
            row.AddToClassList("offer");
            var flag = TeamFlag.Of((string)p?["nationality"], null, false);
            flag.style.height = 18;
            flag.style.width = 24;
            var text = SportsUI.Group("signing-copy");
            text.Add(Kit.Text($"{p?["first_name"]} {p?["last_name"]}, {Fmt.Years((double?)p?["age"] ?? 0)}"));
            text.Add(Kit.Text($"{Fmt.Words((string)o["best_role_id"])}, score {o["total_score"]}, {Countries.Name((string)p?["nationality"])}", "muted"));
            row.Add(flag);
            row.Add(text);
            string offerId = (string)o["offer_id"];
            // the payment dialog (P11 todo 1.5.65): the signing's price from the Club, the Wallet helping
            string who = $"{p?["first_name"]} {p?["last_name"]}";
            row.Add(Kit.Button("Sign", () => PaymentDialog.Show($"Sign {who}", null,
                Payment.Priced(api, $"Signing {who}", Payment.PriceOf(prices, "signing"), club.Id),
                async () => await api.Sign(club.Id, new SigningIn { OfferId = offerId }), api, Reload)));
            grid.Add(row);
        }
        return box;
    }
}
