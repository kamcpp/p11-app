// Home, first-club setup and club management.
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

    public static Task Load(P11Rest api) => loading ??= Read(api, names);

    // Show the code immediately. Optional display names should never hold up a page.
    public static Label Caption(P11Rest api, string code, string cls = null, string prefix = "")
    {
        var label = Kit.Text(prefix + Name(code), cls);
        label.enableRichText = false;
        if (api != null && !string.IsNullOrEmpty(code) && !names.ContainsKey(code))
            _ = Expand(names);
        return label;

        async Task Expand(Dictionary<string, string> current)
        {
            await Load(api);
            if (current == names && current.TryGetValue(code, out var value)) label.text = prefix + value;
        }
    }

    public static void Forget()
    {
        loading = null;
        names = new Dictionary<string, string>();
    }

    static async Task Read(P11Rest api, Dictionary<string, string> current)
    {
        // Share even a synchronously failed request across all rows in the current build.
        await Task.Yield();
        if (current != names) return;
        try
        {
            var nationalities = await api.ConfigNationalities() ?? new List<CountryName>();
            if (current != names) return;
            var countries = await api.ConfigCountries() ?? new List<CountryName>();
            foreach (var c in nationalities.Concat(countries))
                if (!string.IsNullOrEmpty(c?.Code) && !string.IsNullOrEmpty(c.Name)) current[c.Code] = c.Name;
        }
        catch (Exception) { if (current == names) loading = null; }
    }

    public static string Count(long n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
}

/// <summary>Unity manages the first club in server creation order. Keep the REST account data intact.</summary>
static class ActiveClub
{
    internal static List<ClubOut> Only(List<ClubOut> clubs)
    {
        if (clubs == null || (clubs.Count > 0 && string.IsNullOrEmpty(clubs[0]?.Id)))
            throw new InvalidOperationException("Couldn’t verify your club.");
        return clubs.Take(1).ToList();
    }

    internal static async Task<List<ClubOut>> ManagerClubs(this P11Rest api) => Only(await api.MyClubs());

    // Wallet balances have their own ordering. Never use a balance's position to select the club.
    internal static WalletOut Funds(WalletOut wallet, string clubId) => wallet == null ? null : new WalletOut
    {
        Wallet = wallet.Wallet,
        Plan = wallet.Plan,
        Clubs = wallet.Clubs?.Where(b => clubId != null && b?.ClubId == clubId).ToList()
    };
}

/// <summary>Open the first club, start setup or recover a missing first team.</summary>
public sealed class ClubsPage : VisualElement, IReloads
{
    readonly P11App app;
    readonly P11Rest api;
    readonly Loaded<List<ClubOut>> loaded;
    readonly PagePosition position = new();
    bool? activityOpen;

    public ClubsPage(P11App app)
    {
        this.app = app;
        api = app.Session.Api;
        style.flexGrow = 1;
        loaded = new Loaded<List<ClubOut>>(Load, Build, "Loading your club…", "Couldn’t check your club. Try again shortly.");
        Add(loaded);
    }

    async Task<List<ClubOut>> Load()
    {
        if (app.ClubSetupId != null) return null;
        return await api.ManagerClubs();
    }

    async Task<Payment> Quote()
    {
        var prices = await api.Prices();
        if (Payment.PriceOf(prices, "club") is not long club || Payment.PriceOf(prices, "team") is not long team ||
            club > long.MaxValue - team)
            throw new InvalidOperationException("Couldn’t verify the club and squad prices.");
        return new Payment(api, new[] { ("Club", club), ("Squad of 22 players", team) });
    }

    async Task<(List<CountryName>, Task<Dictionary<string, long>>, Payment)> Setup()
    {
        var countries = await api.ConfigCountries();
        if (countries == null || countries.Count == 0)
            throw new InvalidOperationException("No countries are available for club setup. Try again shortly.");
        var counts = LeagueSizes();
        return (countries, counts, await Quote());
    }

    async Task<Dictionary<string, long>> LeagueSizes()
    {
        List<CountryOut> leagues = null;
        try { leagues = await api.Countries(); }
        catch (Exception) { /* League sizes are optional context in the country picker. */ }
        var counts = new Dictionary<string, long>();
        if (leagues != null)
            foreach (var l in leagues)
                if (l?.Country != null) counts[l.Country] = l.Teams ?? 0;
        return counts;
    }

    public void Reload() => loaded.Reload();

    VisualElement Build(List<ClubOut> clubs)
    {
        var single = clubs?.FirstOrDefault();
        bool hasTeam = single?.Teams?.Count > 0;
        // A slow /clubs response must never replace a newer account's header.
        if (panel != null) app.SetManagerClub(single, hasTeam);
        else RegisterCallbackOnce<AttachToPanelEvent>(_ => app.SetManagerClub(single, hasTeam));
        if (app.ClubSetupId is string setup) return ClubHome.Pending(app, setup, Reload);
        if (clubs.Count == 0)
        {
            var purchase = new Loaded<(List<CountryName> countries, Task<Dictionary<string, long>> counts, Payment price)>(
                Setup, d =>
                {
                    var quote = d.price;
                    var total = Kit.Text(Fmt.Tokens(quote.Price), "token-value");
                    void Update(Payment price)
                    {
                        quote = price;
                        total.text = Fmt.Tokens(price.Price);
                    }
                    // Snapshot optional counts when the picker opens. Never relabel a choice mid-edit.
                    void OpenForm() => Create(d.countries, d.counts.IsCompletedSuccessfully ? d.counts.Result : null, quote, Update);
                    return SportsUI.Group("home-quote", total, Kit.Text("Paid from your Wallet", "muted"),
                        Kit.Button("Create Club", OpenForm));
                }, "Checking setup and prices…", "Club setup is unavailable. You can still watch matches.");
            return ClubHome.Welcome(app, purchase);
        }
        if (hasTeam)
            return ClubHome.Dashboard(app, single, Reload, position.Page(), activityOpen, open => activityOpen = open);

        var page = Kit.Page();
        page.AddToClassList("clubs-page");
        var head = Kit.Row(Kit.Title("My Club"));
        head.AddToClassList("page-head");
        head.AddToClassList("clubs-head");
        head.Add(new VisualElement { style = { flexGrow = 1 } });
        head.Add(P11Icons.Action(P11Icons.Refresh, "Refresh", Reload));
        page.Add(head);
        var cards = new VisualElement();
        SportsUI.Columns(cards, 1, 322);
        cards.Add(ClubCard(single, () => app.Open($"/clubs/{single.Id}"), api));
        page.Add(cards);
        return page;
    }

    void Create(List<CountryName> countries, Dictionary<string, long> teams, Payment pay, Action<Payment> update)
    {
        var name = Kit.Field("Name");
        var city = Kit.Field("City");
        var labels = countries.Select(c => teams != null && teams.TryGetValue(c.Code, out var n) ?
            $"{c.Name} ({Countries.Count(n, "Team")})" : c.Name).ToList();
        var country = new DropdownField("Country", labels, -1);
        country.AddToClassList("form-field");
        // the payment dialog (P11 todo 1.5.65): the Wallet pays a Club and its first Team
        var dialog = PaymentDialog.ShowForm("Create Club", new VisualElement[]
        {
            name, country, Kit.Text("Your main team automatically enters this country’s league.", "wrap"), city,
        }, pay, () =>
        {
            // Match the service's trimmed Unicode scalar counts, including non-BMP characters.
            int Length(string value) => value.Trim().Count(c => !char.IsLowSurrogate(c));
            if (Length(name.value) is < 3 or > 40) throw new FieldError(name, "Use 3 to 40 characters for the club name.");
            int i = labels.IndexOf(country.value);
            if (i < 0) throw new FieldError(country, "Choose the club’s country.");
            if (Length(city.value) is < 1 or > 60) throw new FieldError(city, "Use 1 to 60 characters for the city.");
            return new NewClub { Name = name.value.Trim(), Country = countries[i].Code, City = city.value.Trim() };
        }, async request => await api.CreateClub(request), api, Reload, trackPending: id =>
        {
            if (app.Session?.Api != api) return;
            app.ClubSetupId = id;
            Reload();
        });
        dialog.CompletedEvent = "Onboarding:ClubCreated";
        dialog.ReviewContext = () => $"{name.value.Trim()} · {city.value.Trim()} · {country.value}";
        dialog.Requote = async () =>
        {
            var clubs = await api.MyClubs() ?? throw new InvalidOperationException("Couldn’t verify your club.");
            if (clubs.Count > 0)
            {
                Reload();
                throw new InvalidOperationException("You already have a club. Close setup to open Home.");
            }
            var price = await Quote();
            update(price);
            return price;
        };
    }

    /// <summary>A Club as a card: its flag, name, city and country, its Teams, and Manage Club.</summary>
    public static VisualElement Banner(ClubOut club, P11Rest api = null)
    {
        var place = SportsUI.Group("club-place", Flag(club, 14),
            Countries.Caption(api, club.Country, "squad-detail", $"{club.City}, "));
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

    /// <summary>A Club as a card that opens its page, tapped anywhere (kam; P11 todo 2.23): no button and no list of its Teams, only
    /// what waits for the User there.</summary>
    public static Button ClubCard(ClubOut club, Action open, P11Rest api = null)
    {
        var card = OpenCard("club-card", club.Name, open);
        var banner = Banner(club, api);
        var copy = banner.Q(className: "club-copy");
        if (api != null)
            foreach (var t in club.Teams ?? new List<TeamSummary>())
                copy.Add(InvitationsPage.Count(api, t.Id));
        if ((club.Teams?.Count ?? 0) == 0)
        {
            var warn = P11Icons.Of(P11Icons.Warning, 20);
            warn.AddToClassList("warning");
            copy.Add(Kit.Row(warn, Kit.Text("No Team", "warning-strong")));
        }
        banner.Add(P11Icons.Of("next", 20));
        card.Add(banner);
        return card;
    }

    /// <summary>A card that is itself the button.</summary>
    internal static Button OpenCard(string role, string label, Action open)
    {
        var card = new Button(open) { tooltip = label };
        card.AddToClassList("card");
        card.AddToClassList("open-card");
        card.AddToClassList(role);
        return card;
    }

    /// <summary>A Club's flag: its own design if set, else its country's (ADR-0286).</summary>
    public static VisualElement Flag(ClubOut club, int height)
    {
        var f = TeamFlag.Of(club.Country, club.Flag?.Type == JTokenType.Object ? club.Flag.ToString() : null);
        f.style.height = height;
        f.style.width = height * 4 / 3;
        return f;
    }
}

/// <summary>Managing a Club: its Teams as cards, recovering a missing Team, signings (ADR-0207: paid from
/// the Club's balance).</summary>
public sealed class ClubPage : VisualElement, IReloads
{
    readonly P11App app;
    readonly P11Rest api;
    readonly string clubId;
    readonly Loaded<ClubOut> loaded;

    public ClubPage(P11App app, string clubId)
    {
        this.app = app;
        api = app.Session.Api;
        this.clubId = clubId;
        style.flexGrow = 1;
        loaded = new Loaded<ClubOut>(Load, Build, "Loading the Club…");
        Add(loaded);
    }

    async Task<ClubOut> Load()
    {
        await app.CheckManagerClub(clubId);
        return await api.GetClub(clubId) ?? throw new InvalidOperationException("Couldn’t load your club.");
    }

    public void Reload() => loaded.Reload();

    VisualElement Build(ClubOut club)
    {
        var page = Kit.Page();
        page.AddToClassList("club-detail");
        var back = Kit.Link("‹  Home", () => app.Open("/clubs"));
        page.Add(Kit.Row(back, new VisualElement { style = { flexGrow = 1 } },
            P11Icons.Action(P11Icons.Refresh, "Refresh", Reload)));
        var banner = ClubsPage.Banner(club, api);
        if (club.FanSupportUntil != null)
            banner.Q(className: "club-copy").Add(Kit.Text($"Fan Support until {club.FanSupportUntil}", "wrap"));
        var funds = new Loaded<BalanceOut>(() => api.ClubBalance(clubId), b =>
        {
            if (!WalletPage.Verified(b)) throw new InvalidOperationException("Couldn’t verify your club balance.");
            bool large = WalletPage.LargeAmount(b);
            string separator = large ? "\n" : "   /   ";
            var balance = SportsUI.Group("club-funds", Kit.Text("Club balance", "player-name"),
                Kit.Text(Fmt.Tokens(b.Total.Value), "token-value"),
                Kit.Text($"Earned {b.Earned:N0}{separator}Bought {b.Bought:N0}", "muted"));
            balance.EnableInClassList("large-balance", large);
            return balance;
        }, "Checking club balance…", "Club balance unavailable.");
        page.Add(SportsUI.Split(banner, funds, 53, 500));
        // A legacy club with no squad can still get its first one.
        if (club.Teams?.Count == 0)
            page.Add(Kit.Button("Create Team", () => CreateTeam(club), outline: true));
        else page.Add(Kit.Heading(club.Teams?.Count == 1 ? "Team" : "Teams"));
        var cards = new VisualElement();
        SportsUI.Columns(cards, 2, 322);
        foreach (var t in club.Teams ?? new List<TeamSummary>()) cards.Add(TeamCard(t, club, () => app.Open($"/teams/{t.Id}")));
        page.Add(cards);
        page.Add(new Loaded<JToken>(() => api.SigningOffers(club.Id), offers => Signings(api, club, offers, Reload),
            "Checking signing offers…", "Signing offers unavailable."));
        return page;
    }

    /// <summary>The Teams a Club can still create, one main and one youth team at most (P11 todo 2.15).</summary>
    public static VisualElement Creation(ClubOut club, Action<bool> create)
    {
        var row = Kit.Row();
        row.AddToClassList("team-creation");
        bool Has(string kind) => club.Teams?.Any(t => t.Kind == kind) == true;
        if (!Has("main")) row.Add(Kit.Button("Create Team", () => create(false), outline: true));
        if (!Has("youth")) row.Add(Kit.Button("Create youth team", () => create(true), outline: true));
        return row;
    }

    /// <summary>A Team as a card that opens it, tapped anywhere (kam; P11 todo 2.23): its name and kind, its Players.</summary>
    public static Button TeamCard(TeamSummary team, ClubOut club, Action open)
    {
        var card = ClubsPage.OpenCard("team-card", team.Name, open);
        card.Add(TeamArt.Jersey(club.Kit, team.Kind == "youth"));
        card.Add(SportsUI.Group("team-summary", Kit.Text(team.Name, "card-title"),
            SportsUI.Group("club-place", ClubsPage.Flag(club, 14),
                Kit.Text($"{(team.Kind == "youth" ? "Youth team" : "Team")}, {Countries.Count(team.Players ?? 0, "Player")}", "wrap"))));
        card.Add(P11Icons.Of("next", 20));
        return card;
    }

    void CreateTeam(ClubOut club)
    {
        var dialog = PaymentDialog.Show("Create Team", new VisualElement[] { Kit.Text($"A team of 22 players for {club.Name}.") },
            null, async () => await api.BuyTeam(club.Id), api, Reload);
        dialog.CompletedEvent = "Onboarding:TeamCreated";
        dialog.ReviewContext = () => $"A team of 22 players for {club.Name}.";
        dialog.Quote(async () =>
        {
            var latest = await api.GetClub(club.Id);
            if (latest?.Teams?.Count != 0)
            {
                Reload();
                throw new InvalidOperationException("Couldn’t verify an empty squad. Close setup to check the club.");
            }
            return Payment.Priced(api, "A team of 22 players", Payment.PriceOf(await api.Prices(), "team"), club.Id);
        });
    }

    /// <summary>Today's Players to sign, closed until opened (kam, 2026-12-23).</summary>
    internal static Foldout Signings(P11Rest api, ClubOut club, JToken offers, Action reload)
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
            var flag = TeamFlag.Of((string)p?["nationality"], null);
            flag.style.height = 18;
            flag.style.width = 24;
            var text = SportsUI.Group("signing-copy");
            text.Add(Kit.Text($"{p?["first_name"]} {p?["last_name"]}, {Fmt.Years((double?)p?["age"] ?? 0)}"));
            text.Add(Countries.Caption(api, (string)p?["nationality"], "muted",
                $"{Fmt.Words((string)o["best_role_id"])}, score {o["total_score"]}, "));
            row.Add(flag);
            row.Add(text);
            string offerId = (string)o["offer_id"];
            // the payment dialog (P11 todo 1.5.65): the signing's price from the Club, the Wallet helping
            string who = $"{p?["first_name"]} {p?["last_name"]}";
            row.Add(Kit.Button("Sign", () =>
            {
                var dialog = PaymentDialog.Show($"Sign {who}", null, null,
                    async () => await api.Sign(club.Id, new SigningIn { OfferId = offerId }), api, reload);
                dialog.CompletedEvent = "Market:PlayerSigned";
                dialog.ReviewContext = () => $"Paid by {club.Name}.";
                dialog.Quote(async () => Payment.Priced(api, $"Signing {who}", Payment.PriceOf(await api.Prices(), "signing"), club.Id));
            }));
            grid.Add(row);
        }
        return box;
    }
}
