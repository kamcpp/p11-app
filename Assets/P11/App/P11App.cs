// The p11-app (ADR-0287): its pages over the Stadium Viewer's scene. It opens on sign-in, or straight on Home
// when the User signed in before (the refresh token in the OS's secure store, ADR-0292); a Match chosen on Watch
// uncovers the stadium, a bar above it leading back. The pages are UI Toolkit with the web site's look
// (ADR-0295), made at start, so the scene needs nothing added.
using System.IO;
using System.Threading.Tasks;
using P11.Protocol;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class P11App : MonoBehaviour
{
    /// <summary>The local stack's address.</summary>
    public const string LocalServer = "http://localhost:58080";

    /// <summary>The plane's address, set at build time (never kept in the repo); null when the build has none.</summary>
    public static string PlaneServer
    {
        get
        {
            var built = Path.Combine(Application.streamingAssetsPath, "server.txt");
            return File.Exists(built) ? File.ReadAllText(built).Trim() : null;
        }
    }

    /// <summary>The servers the sign-in page offers (kam: "show the local and remote servers both in a combo box"):
    /// the local stack, then the plane.</summary>
    public static System.Collections.Generic.List<string> Servers
    {
        get
        {
            var list = new System.Collections.Generic.List<string> { LocalServer };
            if (PlaneServer is string plane) list.Add(plane);
            return list;
        }
    }

    /// <summary>The server the sign-in page shows at first: the local stack (kam: "local by default").</summary>
    public const string DefaultServer = LocalServer;

    /// <summary>A phone's one server (kam; P11 todo 2.29): nothing to choose there.</summary>
    public const string PhoneServer = "https://prompteleven.com";

    /// <summary>The server to begin with: a phone's own, else the one last signed in to.</summary>
    static string FirstServer => Phone.On ? PhoneServer : PlayerPrefs.GetString(ServerKey, DefaultServer);

    /// <summary>A development run signed in by its arguments: it changes nothing the User's own P11 remembers.</summary>
    bool testRun;
    internal AppAnalytics Analytics { get; private set; }

    const string ServerKey = "p11.server";

    public ITokenStore Tokens { get; private set; }
    internal ITokenStore SavedLogins => !testRun && Tokens is KeychainTokenStore
        ? new KeychainTokenStore("saved-logins") : null;
    public P11Session Session { get; private set; }
    readonly System.Collections.Generic.Dictionary<string, TacticsDraft> drafts = new();
    readonly System.Collections.Generic.Dictionary<string, TrainingLog> training = new();
    readonly System.Collections.Generic.Dictionary<string, ManagerProgress> progress = new();
    internal ManagerProgress ProgressFor(string team)
    {
        if (!progress.TryGetValue(team, out var value))
            progress.Add(team, value = new ManagerProgress(Session.Server, testRun ? null : Session.Me?.Id, team, Session.Api));
        return value;
    }

    internal TrainingLog TrainingFor(string team)
    {
        if (!training.TryGetValue(team, out var log))
        {
            var milestones = ProgressFor(team);
            training.Add(team, log = new TrainingLog(Session.Api, () => milestones.Mark(ManagerStep.Drill)));
        }
        return log;
    }

    void ClearTraining()
    {
        foreach (var log in training.Values) log.Close();
        training.Clear();
    }

    internal string ClubSetupId { get; set; }
    internal System.Collections.Generic.Dictionary<(string listing, string club), MarketPage.Receipt> SentOffers { get; private set; } = new();

    internal TacticsDraft DraftFor(string team)
    {
        if (!drafts.TryGetValue(team, out var draft)) drafts.Add(team, draft = new TacticsDraft());
        return draft;
    }

    public FixtureFeed Fixtures { get; } = new FixtureFeed();
    public P11Watch Watch { get; private set; }
    public P11Live Live { get; private set; }
    public P11MatchInfo Info { get; private set; }

    VisualElement root, pages, viewerBar, cards;
    AppFrame frame;
    P11.Protocol.Rest.ClubOut managerClub;
    // A notification or a restored link can arrive before Home has set the header.
    internal async Task<P11.Protocol.Rest.ClubOut> CurrentClub()
    {
        if (managerClub != null) return managerClub;
        return (await Session.Api.ManagerClubs()).FirstOrDefault();
    }

    internal async Task CheckManagerClub(string id)
    {
        if (id == null) return;
        var active = await CurrentClub();
        if (active != null && active.Id != id)
            throw new System.InvalidOperationException("This link is outside your active club. Return to Home.");
    }

    // Watch ownership on the server covers the account. Only the active club can issue commands here.
    internal IWatchApi ClubWatch => new ManagerWatch(this, Watch);
    sealed class ManagerWatch : IWatchApi
    {
        readonly P11App app;
        readonly IWatchApi source;

        public ManagerWatch(P11App app, IWatchApi source)
        {
            this.app = app;
            this.source = source;
        }

        public async Task<WatchList> List(string query, string kind, bool mine)
        {
            var list = await source.List(query, kind, mine);
            if (!mine && !list.Live.Concat(list.Past).Any(m => m.Mine || m.TeamId != null)) return list;
            var club = await app.CurrentClub();
            bool Outside(WatchItem match) => (mine || match.Mine || match.TeamId != null) &&
                club?.Teams?.Any(t => t.Id == match.TeamId) != true;
            list.Live.RemoveAll(Outside);
            list.Past.RemoveAll(Outside);
            return list;
        }
    }

    bool hasTeam = true;
    internal void SetManagerClub(P11.Protocol.Rest.ClubOut club, bool anyTeam)
    {
        hasTeam = anyTeam;
        if (managerClub?.Id != club?.Id)
        {
            if (managerClub != null) destinations.Clear();
            InvitationCount(0);
            OfferAvailable(false);
        }
        managerClub = club;
        frame?.SetClub(club?.Id, club?.Name);
    }

    internal void LiveSignal(bool active) => frame?.SetLive(active);
    int invitations;
    internal void InvitationCount(int count)
    {
        invitations = count;
        FriendlyWatcher.Tell(count);
        frame?.SetInvitations(count);
        if (frame?.Current?.Q<Button>("match-invitations") is Button tab)
            tab.text = FriendlyTab;
    }
    string FriendlyTab => invitations > 0 ? $"Friendlies ({invitations})" : "Friendlies";
    internal string PendingListing { get; private set; }
    internal int? PendingBidCount { get; private set; }
    internal void OfferAvailable(bool available, string listing = null, int? count = null)
    {
        PendingListing = available ? listing : null;
        PendingBidCount = count;
        frame?.SetOffer(available, count);
    }

    internal VisualElement MatchTabs(int active)
    {
        var tabs = SportsUI.Group("tabs");
        foreach (var route in new[] { "matches", "watch", "invitations" })
        {
            int index = AppFrame.IndexOf(route);
            var button = Kit.Tab(index == 8 ? "My matches" : AppFrame.Destinations[index].label,
                () => { if (index != active) ShowTab(index); });
            if (index == 0)
            {
                button.name = "match-watch";
                var signal = SportsUI.Group("watch-signal");
                signal.pickingMode = PickingMode.Ignore;
                button.Add(signal);
            }
            if (index == 1) { button.name = "match-invitations"; button.text = FriendlyTab; }
            button.EnableInClassList("on", index == active);
            tabs.Add(button);
        }
        tabs.AddToClassList("match-tabs");
        return tabs;
    }

    internal void WatchLeague(bool mine) => BrowseMatches(leagueOnly: true, mine: mine);

    void BrowseMatches(bool leagueOnly = false, bool mine = false)
    {
        if (frame == null || frame.Selected == 0) return;
        lookup++;
        var shell = frame;
        int previous = shell.Selected;
        var origin = shell.Current;
        string label = origin is TeamPage team ? team.Section : origin is PlayerPage ? "Player" :
            origin is ClubPage ? "Club" : shell.Section;
        WatchPage browser = null;
        void Return()
        {
            if (frame != shell || shell.Current != browser) return;
            lookup++;
            shell.Resume(previous);
        }
        browser = new WatchPage(ClubWatch, OpenMatch, browseAll: !mine, navigation: MatchTabs(0),
            back: Kit.Link("‹  Back to " + label, Return), liveSignal: LiveSignal, leagueOnly: leagueOnly, hasTeam: hasTeam || leagueOnly);
        browser.RegisterCallback<NavigationCancelEvent>(e => { e.StopPropagation(); AppDialog.ClosedFrame = Time.frameCount; Return(); });
        shell.Preview(browser);
        browser.Q<Button>(className: "link").Focus();
    }

    NoticeCards notices;
    ViewerOverlay overlay;

    /// <summary>The stadium (the viewer's director and its feed): running only while a Match is open (kam: "sign in
    /// page must be sign in page").</summary>
    GameObject stadium;
    MatchFeed feed;
    Label viewerTitle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        if (FindAnyObjectByType<P11App>() != null || FindAnyObjectByType<MatchDirector>() == null) return;
        var go = new GameObject("P11 app");
        DontDestroyOnLoad(go);
        go.AddComponent<P11App>();
    }

    void Awake()
    {
        // the pages opened by an id, as the web's addresses (step 1.6.5b)
        Pages["clubs"] = id => new ClubPage(this, id);
        Pages["teams"] = id => new TeamPage(this, id);
        Pages["players"] = id => new PlayerPage(this, id);
        Analytics = AppAnalytics.Create();
        if (Analytics != null) Analytics.StartupSeconds = Time.realtimeSinceStartup;
        Tokens = KeychainTokenStore.ForPlatform();
        // the viewer's settings in the secure store too, a set per account (kam)
        ViewerSettings.Store = KeychainTokenStore.ForPlatform("settings");
        BindStadium(FindAnyObjectByType<MatchDirector>());
        Application.lowMemory += ReleaseHiddenStadium;
        Application.wantsToQuit += FinishAnalytics;
        var panel = ScriptableObject.CreateInstance<PanelSettings>();
        P11Design.Configure(panel);
        panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panel.referenceResolution = new Vector2Int(1600, 900);
        panel.match = 0.5f;
        panel.sortingOrder = 100;
        var doc = gameObject.AddComponent<UIDocument>();
        doc.panelSettings = panel;
        root = doc.rootVisualElement;
        // on a phone: its own scale and look (ADR-0428)
        bool asPhone = false;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        asPhone = Arg("-p11Phone") != null;
#endif
        Phone.Use(panel, root, asPhone);
        // the root and the full-screen layers let the pointer through; the controls on them do not
        root.pickingMode = PickingMode.Ignore;
        // every text box's caret white and blinking (kam)
        Caret.Watch(root);
        // a text box with the keyboard keeps the viewer's keys (P11 ADR-0341)
        ViewerContext.Typing = () => root.panel?.focusController?.focusedElement is TextField;
        ViewerContext.OverApp = screen =>
        {
            if (root.panel == null) return false;
            var at = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            return root.panel.Pick(at) != null;
        };
        P11Design.Apply(root);
        root.style.flexGrow = 1;
        pages = new VisualElement();
        pages.AddToClassList("page");
        Phone.Pad(pages);
        // the Players' labels lowest, under the pages and every panel (kam, P11 todo 2.6i)
        root.Add(PlayerTagsLayer.Shown = new PlayerTagsLayer());
        root.Add(pages);
        BuildViewerBar();
        // the scoreboard, the replay's controls and the settings over the stadium (step 1.6.6a)
        overlay = new ViewerOverlay(() => feed != null ? feed.Source : null, CloseMatch) { Analytics = Analytics };
        overlay.BindTools(viewerBar);
        overlay.style.display = DisplayStyle.None;
        overlay.AddToClassList("inset");
        Phone.Pad(overlay);
        root.Add(overlay);
        root.Add(viewerBar);
        // the dialogs and the notification cards over everything (step 1.6.5b1)
        cards = new VisualElement { pickingMode = PickingMode.Ignore };
        cards.AddToClassList("dialog-host");
        cards.AddToClassList("inset");
        Phone.Pad(cards);
        notices = new NoticeCards(Open);
        cards.Add(notices);
        root.Add(cards);
        // A fresh notice must not cover an open sheet or a payment confirmation.
        var dialogs = new VisualElement { pickingMode = PickingMode.Ignore };
        dialogs.AddToClassList("dialog-host");
        root.Add(dialogs);
        AppDialog.Host = dialogs;
        // a click anywhere outside the viewer menus closes it; on the stadium too (Update)
        root.RegisterCallback<PointerDownEvent>(e => CloseMenus(e.target as VisualElement), TrickleDown.TrickleDown);
        // the User's live Matches told while not watched (step 1.6.6d)
        watcher = new MatchWatcher(this);
        root.Add(watcher);
        // each step of a friendly between Clubs told (P11 todo 1.5.63)
        friendlies = new FriendlyWatcher(this);
        root.Add(friendlies);
        // the app starting: P11's loading page at once, after the splash (kam)
        ShowLoading("Loading P11…");
    }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
    /// <summary>A launch argument's value, or null (the development arguments: <c>-p11Server</c>,
    /// <c>-p11Login</c>, <c>-p11Password</c>, <c>-p11Match</c>, <c>-p11Screenshots</c> a folder,
    /// <c>-p11ShotAt</c> seconds, comma-separated, <c>-p11QuitAt</c> seconds).</summary>
    public static string Arg(string name) => DevelopmentArgs.Arg(name);

#endif

    async void Start()
    {
        // Restore the session before allocating stadium geometry or player rigs.
        Debug.Log($"[p11] start at {Time.realtimeSinceStartup:0.0} s");
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        TraceShaders();
#endif
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // the development arguments, never in a release build (kam): signed in and the Match opened at once
        // (a local stack's test account), screenshots
        DevelopmentShots();
        if (Arg("-p11Server") is string devServer && Arg("-p11Login") is string login && Arg("-p11Password") is string password)
        {
            // a test run keeps nothing in the Keychain (no prompt on the User's screen, no User's token touched)
            // (or in an item of its own, to see a sign-in remembered: -p11Keychain)
            testRun = true;
            Tokens = Arg("-p11Keychain") is string kept ? new KeychainTokenStore("tokens", kept) : new MemoryTokenStore();
            ViewerSettings.Store = new MemoryTokenStore();
            var refused = await SignIn(devServer, login, password);
            if (refused == null)
            {
                if (Arg("-p11Match") is string match)
                {
                    // (several, comma-separated: each open 6 s before the next, as a User goes from one to another)
                    var matches = match.Split(',');
                    for (int m = 0; m < matches.Length; m++)
                    {
                        if (m > 0) await System.Threading.Tasks.Task.Delay(6000);
                        await OpenMatchById(matches[m]);
                    }
                    if (Arg("-p11Settings") is string settingsAt)
                    {
                        overlay.ToggleSettings(Session?.Me?.Id);
                        // (its last lines)
                        if (settingsAt == "end") overlay.schedule.Execute(() =>
                        {
                            var list = overlay.Q(className: "settings-menu")?.Q<ScrollView>();
                            if (list != null) list.verticalScroller.value = list.verticalScroller.highValue;
                        }).Every(500);
                    }
                    // a replay from a moment of the Match (seconds), such as half-time
                    if (int.TryParse(Arg("-p11SeekAt"), out var seekTo))
                    {
                        while (feed.Source?.Latest == null) await Awaitable.NextFrameAsync();
                        await System.Threading.Tasks.Task.Delay(3000);
                        feed.Source?.Seek(seekTo * 1000L);
                        Debug.Log($"[p11] the replay moved to {seekTo} s");
                    }
                    if (Arg("-p11Inspect") != null)
                    {
                        while (feed.Source?.Latest == null) await Awaitable.NextFrameAsync();
                        ViewerContext.Inspected = feed.Source.Latest.Players[5].PlayerId;
                    }
                    // (the Match opened again with its sides' names closes them)
                    if (Arg("-p11Panels") != null) await System.Threading.Tasks.Task.Delay(6000);
                    if (Arg("-p11Panels") == "monitoring") overlay.ToggleMonitoring();
                    else if (Arg("-p11Panels") != null) { overlay.ToggleEvents(); overlay.ToggleStatistics(); }
                    // the side's commands opened, and a mentality sent, for a test run
                    if (Arg("-p11Commands") != null && commands != null)
                    {
                        ToggleCommands();
                        if (Arg("-p11Mentality") is string mentality)
                        {
                            await System.Threading.Tasks.Task.Delay(15000);
                            commands.Mentality(mentality);
                        }
                    }
                }
                else if (Arg("-p11Tour") is string tour && Arg("-p11Screenshots") is string folder) await Tour(folder, tour);
                return;
            }
            // refused: the sign-in page, as without the arguments
            Debug.Log("[p11] the development sign-in refused: " + refused);
        }
#endif
        string startServer = null;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // a run after that one, with no name and password: what it kept
        if (Arg("-p11Keychain") is string item && Arg("-p11Login") == null)
        {
            testRun = true;
            Tokens = new KeychainTokenStore("tokens", item);
            ViewerSettings.Store = new MemoryTokenStore();
            startServer = Arg("-p11Server");
        }
#endif
        // signed in before on this server: straight to Home; a loading page meanwhile, the secure store read off
        // the app's thread (it may ask the User for leave first)
        var server = startServer ?? FirstServer;
        ShowLoading("Signing in…");
        try
        {
            Use(server);
            var restoring = Session;
            bool other = false;
            while (!other)
            {
                try
                {
                    bool restored = await restoring.Restore();
                    if (this == null || restoring != Session || other) return;
                    if (!restored) break;
                    SignedIn(restored: true);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    // (the kept sign-in's newest replay, for the meter: P11 todo 2.34)
                    if (Arg("-p11Match") == "newest" && (await ClubWatch.List(null, null, false)).Past is { Count: > 0 } past) OpenMatch(past[0]);
#endif
                    return;
                }
                // not reached, or an error of the server's: still signed in, tried again (P11 todo 2.29)
                catch (System.Exception e)
                {
                    Debug.Log("[p11] the kept sign-in not checked yet: " + e.Message);
                    if (this == null || restoring != Session || other) return;
                    ShowLoading("P11 cannot be reached. Trying again…", ("Sign in again", () => { other = true; ShowSignIn(server); }));
                    await System.Threading.Tasks.Task.Delay(3000);
                    if (this == null || restoring != Session) return;
                }
            }
            if (other) return;
        }
        catch (System.Exception)
        {
            ShowSignIn(server, "Couldn’t restore your session. Check the server and sign in again.");
            return;
        }
        ShowSignIn(server);
    }

    /// <summary>The P11 at an address, its APIs for the pages and the viewer.</summary>
    public void Use(string server) => UseSession(new P11Session(server, Tokens));

    internal void UseSession(P11Session session, System.Net.Http.HttpClient client = null)
    {
        Analytics?.SignOut();
        Session?.EndInteraction();
        if (viewerBar != null && viewerBar.style.display == DisplayStyle.Flex) CloseMatch();
        watcher?.Forget();
        friendlies?.Forget();
        trail.Clear();
        destinations.Clear();
        managerClub = null;
        hasTeam = true;
        invitations = 0;
        PendingListing = null;
        PendingBidCount = null;
        Countries.Forget();
        drafts.Clear();
        progress.Clear();
        ClearTraining();
        ClubSetupId = null;
        SentOffers = new();
        signedOut = false;
        Session = session;
        // a refused renewal signs out: the sign-in page, opened on the app's own thread (P11 todo 1.5.85)
        var current = Session;
        Session.SignedOut += () => { if (Session == current) signedOut = true; };
        Watch = new P11Watch(Session, client);
        Live = new P11Live(Session, client);
        Info = new P11MatchInfo(Session, client);
        ViewerContext.Session = Session;
        ViewerContext.Live = Live;
        ViewerContext.Ads = new P11Ads(Session.Server);
    }

    public async Task<string> SignIn(string server, string login, string password)
    {
        Use(server.Trim().TrimEnd('/'));
        var signingIn = Session;
        try
        {
            await signingIn.SignIn(login, password);
            if (this == null || signingIn != Session || signingIn.Api.Lifetime.IsCancellationRequested) return "Sign-in cancelled.";
            Notices.Use();
            Countries.Forget();
            if (!testRun)
            {
                PlayerPrefs.SetString(ServerKey, Session.Server);
                PlayerPrefs.Save();
            }
            SignedIn();
            return null;
        }
        catch (ApiException e) { return e.Message; }
        catch (System.Exception)
        {
            return Session.Server == LocalServer ? Servers.Count > 1 ?
                "Can’t reach the local server. Choose P11 online above to play online." :
                "Can’t reach the local server. Check that it’s running." :
                "Couldn’t sign in. Check your connection and server, then try again.";
        }
    }

    void SignedIn(bool restored = false)
    {
        if (!testRun) Analytics?.SignIn(Session.Server, Session.Me?.Id, Session.Api, restored);
        ShowHome();
    }

    internal async void RequestSignOut()
    {
        var session = Session;
        if (drafts.Values.Any(d => d.Dirty || d.Saving))
        {
            string detail = drafts.Values.Any(d => d.Saving) ?
                "A save is in progress. Signing out clears local drafts and won’t cancel requests already sent." :
                "Your unsaved tactics will be lost on this device.";
            if (!await ConfirmDialog.Ask("Sign out and leave your draft?", detail, "Sign out", "Stay signed in",
                destructive: true) || Session != session) return;
        }
        SignOut();
    }

    public async void SignOut()
    {
        Analytics?.SignOut();
        Session?.EndInteraction();
        CloseMatch();
        watcher?.Forget();
        friendlies?.Forget();
        var session = Session;
        AppDialog.Host?.Clear();
        ShowLoading("Signing out…");
        string problem = null;
        try { if (session != null) await session.SignOut(); }
        catch (System.Exception) { problem = "Sign-out couldn’t be confirmed. Check your connection before leaving this device."; }
        if (this != null && Session == session) ShowSignIn(session?.Server ?? DefaultServer, problem);
    }

    /// <summary>What is on screen, for the slow-frame log: the viewer, or the page's section.</summary>
    string Where() => viewerBar.style.display == DisplayStyle.Flex ? "the viewer" : frame?.Section ?? "the pages";

    Button settingsButton;

    void BuildViewerBar()
    {
        viewerBar = new VisualElement { pickingMode = PickingMode.Ignore };
        viewerBar.AddToClassList("viewer-bar");
        Phone.Pad(viewerBar);
        Button Tool(string icon, string label, System.Action action)
        {
            var button = new Button(action) { tooltip = label, name = "viewer-" + label.ToLowerInvariant() };
            button.AddToClassList("viewer-tool");
            var glyph = P11Icons.Of(icon, 21);
            var surface = SportsUI.Group("tool-surface", glyph);
            surface.pickingMode = PickingMode.Ignore;
            button.Add(surface);
            if (!Phone.On || icon != "back")
            {
                var text = Kit.Text(Phone.On && icon == "statistics" ? "Stats" : label, "tool-name");
                text.pickingMode = PickingMode.Ignore;
                button.Add(text);
            }
            viewerBar.Add(button);
            return button;
        }
        Tool("back", "Back", CloseMatch);
        viewerTitle = new Label { pickingMode = PickingMode.Ignore };
        viewerTitle.AddToClassList("title");
        viewerBar.Add(viewerTitle);
        commandsButton = Tool("commands", "Commands", ToggleCommands);
        commandsButton.style.display = DisplayStyle.None;
        Tool("events", "Events", () => overlay.ToggleEvents());
        Tool("statistics", "Statistics", () => overlay.ToggleStatistics());
        // the device's own readings, in every Match (P11 ADR-0486), and the calls to Jev where Jev manages a side of the User's
        Tool("monitoring", "Monitoring", () => overlay.ToggleMonitoring());
        settingsButton = Tool("settings", "Settings", () => overlay.ToggleSettings(Session?.Me?.Id));
        viewerBar.style.display = DisplayStyle.None;
        overlay?.BindTools(viewerBar);
    }

    /// <summary>The open menus closed but the one clicked in (kam: "when anywhere outside the settings menu is clicked,
    /// it must be closed"); the Settings button toggles its menu itself.</summary>
    void CloseMenus(VisualElement target)
    {
        if (target is GameHelp || target?.GetFirstAncestorOfType<GameHelp>() != null) return;
        if (AppDialog.Top != null) return;
        bool onSettingsButton = ViewerOverlay.Within(target, settingsButton);
        if (!overlay.InSettings(target) && !onSettingsButton) overlay.CloseSettings();
        overlay.CloseStatisticsOutside(target);
        // the side's Commands as the settings: a click outside closes them, and so does the Settings button; the
        // Commands button closes the settings in turn (kam: "clicking outside must close Commands too if open,
        // choosing Settings also closes Commands. coosing Commands also closes Settings.")
        bool onCommandsButton = ViewerOverlay.Within(target, commandsButton);
        if (commands != null && !ViewerOverlay.Within(target, commands) && !onCommandsButton)
            commands.style.display = DisplayStyle.None;
    }

    volatile bool signedOut;

    /// <summary>Signed out by a refused renewal (P11 todo 1.5.85): whatever was open closed, the sign-in page, and why.</summary>
    void SignedOutByTheServer()
    {
        Session?.EndInteraction();
        CloseMatch();
        watcher?.Forget();
        friendlies?.Forget();
        ShowSignIn(Session?.Server ?? DefaultServer);
        Notices.Add("Your session has ended: sign in again.", error: true);
    }

    string AnalyticsScreen()
    {
        if (viewerBar.style.display == DisplayStyle.Flex) return "Viewer";
        return frame?.Current switch
        {
            TeamPage t => t.Section == "My matches" ? "Fixtures" : t.Section,
            PlayerPage => "Player",
            ClubPage => "Club",
            MarketPage m => m.AnalyticsSection,
            LeaguesPage l => l.AnalyticsSection,
            WalletPage => "Wallet",
            _ => frame?.Selected switch
            {
                0 => "Watch", 1 => "Invitations", 2 => "Home", 3 => "Wallet",
                4 => "League", 5 => "Market", 6 => "Account", 7 => "Squad", 8 => "Fixtures", _ => null
            }
        };
    }

    void Update()
    {
        Phone.Tick();
#if UNITY_ANDROID && !UNITY_EDITOR
        // back, a button or a swipe from the edge; from the first page the app goes behind the others, still running
        if (Input.GetKeyDown(KeyCode.Escape) && !GoBack())
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            activity.Call<bool>("moveTaskToBack", true);
        }
#endif
        if (signedOut)
        {
            signedOut = false;
            SignedOutByTheServer();
        }
        if (Analytics?.Active == true)
            Analytics.Tick(AnalyticsScreen(), feed != null ? feed.Source : null, Time.unscaledDeltaTime);
        // the lab's labels (drawn over everything) only once the Match's first frame is here: never over "Loading the
        // Match…" (kam's screenshot)
        if (stadiumShown && stadiumScripts.Length > 3 && stadiumScripts[3] != null)
            stadiumScripts[3].enabled = feed != null && feed.Source != null && feed.Source.HasFrames;
        // a click on the stadium itself (no control under it) closes the menus too
        if (Input.GetMouseButtonDown(0) && !(ViewerContext.OverApp?.Invoke(Input.mousePosition) ?? false)) CloseMenus(null);
        // a frame far over its time, logged in every build with what was shown (the Player.log): the app's thread held
        // (kam: "NOTHING IN THE APP MUST BLOCK THE UI THREAD")
        if (Time.unscaledDeltaTime > .1f)
            Debug.Log($"[p11] a frame of {Time.unscaledDeltaTime * 1000:0} ms on {Where()} (frame {Time.frameCount}, {Time.realtimeSinceStartup:0.0} s)");
    }

    // Unity asks before the native SDK shuts down in OnApplicationQuit.
    bool FinishAnalytics()
    {
        Analytics?.SignOut();
        return true;
    }

    void OnDestroy()
    {
        Application.wantsToQuit -= FinishAnalytics;
        Application.lowMemory -= ReleaseHiddenStadium;
        if (root == null) return;
        // On quit the SDK has already shut down its native worker.
        if (!Application.exitCancellationToken.IsCancellationRequested) Analytics?.SignOut();
        Session?.EndInteraction();
        watcher?.Forget();
        friendlies?.Forget();
        ClearTraining();
        if (feed != null) feed.DisconnectLive();
        if (ViewerContext.Session == Session)
        {
            ViewerContext.Session = null;
            ViewerContext.Live = null;
            ViewerContext.Ads = null;
        }
        ViewerContext.Typing = null;
        ViewerContext.OverApp = null;
        AppDialog.Host = null;
        PlayerTagsLayer.Shown = null;
        AudioListener.pause = false;
    }

    void OnApplicationFocus(bool focused)
    {
        if (focused) Analytics?.RefreshLedger();
        if (focused && root != null) P11Motion.Refresh(root);
        if (focused)
            foreach (var checklist in progress.Values) checklist.Refresh();
    }

    void OnApplicationPause(bool paused)
    {
        Analytics?.Pause(paused);
        // (iOS or Unity may put the sound's kind back while the app is away)
        if (!paused && stadiumShown && stadium != null) Phone.HeardInSilentMode();
    }

    /// <summary>A wait as a page: the wordmark and what is being done (never a hang, kam).</summary>
    void ShowLoading(string what, (string label, System.Action click)? way = null)
    {
        frame?.CloseSheet();
        frame = null;
        pages.Clear();
        var page = new VisualElement();
        page.AddToClassList("loading-page");
        // the logo over the wordmark, as the splash before it
        var logo = new VisualElement();
        logo.AddToClassList("loading-logo");
        logo.style.backgroundImage = Resources.Load<Texture2D>("P11/mark");
        page.Add(logo);
        var mark = new VisualElement();
        mark.AddToClassList("wordmark");
        mark.style.width = 300;
        mark.style.height = 36;
        mark.style.backgroundImage = Resources.Load<Texture2D>("P11/wordmark");
        page.Add(mark);
        var text = new Label(what);
        text.AddToClassList("loading-text");
        page.Add(text);
        if (way is (string, System.Action) w)
        {
            var button = Kit.Button(w.label, w.click, outline: true);
            button.style.marginTop = 16;
            page.Add(button);
        }
        pages.Add(page);
        Show(pages);
    }

    void ShowSignIn(string server, string message = null)
    {
        Analytics?.SignOut();
        Session?.EndInteraction();
        ViewerContext.Session = null;
        ViewerContext.Live = null;
        ViewerContext.Ads = null;
        lookup++;
        trail.Clear();
        destinations.Clear();
        managerClub = null;
        hasTeam = true;
        invitations = 0;
        PendingListing = null;
        PendingBidCount = null;
        Countries.Forget();
        drafts.Clear();
        progress.Clear();
        ClearTraining();
        ClubSetupId = null;
        SentOffers = new();
        AppDialog.Host?.Clear();
        Notices.Clear();
        frame?.CloseSheet();
        frame = null;
        pages.Clear();
        pages.Add(new SignInPage(this, server, message));
        Show(pages);
    }

    void ShowHome() => ShowTab(AppFrame.IndexOf("clubs"));

    /// <summary>An address within the app, as the web's (a notification's link): a home tab, a Club, a Team, a
    /// Player, a Match's viewer.</summary>
    public void Open(string link)
    {
        var s = (link ?? "").Split('?')[0].Trim('/').Split('/');
        int tab = AppFrame.IndexOf(s[0]);
        if (s.Length == 1 && tab >= 0) ShowTab(tab);
        else if (s.Length == 3 && s[0] == "matches" && s[2] == "live") _ = OpenMatchById(s[1]);
        else if (s.Length == 2 && Pages.TryGetValue(s[0], out var page))
        {
            if (managerClub != null && ((s[0] == "clubs" && s[1] != managerClub.Id) ||
                (s[0] == "teams" && managerClub.Teams?.Any(t => t.Id == s[1]) != true)))
            {
                ShowHome();
                return;
            }
            ShowPage(TabOf(s[0]), page(s[1]));
        }
    }

    /// <summary>The pages opened by an id (a Club, a Team, a Player), each lighting its home tab.</summary>
    public readonly System.Collections.Generic.Dictionary<string, System.Func<string, VisualElement>> Pages =
        new System.Collections.Generic.Dictionary<string, System.Func<string, VisualElement>>();

    static int TabOf(string kind) => kind == "clubs" || kind == "teams" || kind == "players" ? AppFrame.IndexOf("clubs") : 0;

    /// <summary>A page in the app's frame, its home tab lit.</summary>
    public void ShowPage(int tab, VisualElement page)
    {
        lookup++;
        if (frame == null)
        {
            pages.Clear();
            frame = new AppFrame(Session?.Me?.Username, Navigate, Open, Session?.Api);
            pages.Add(frame);
            void UpdateWaiting() => InvitationCount(FriendlyWatcher.Waiting);
            FriendlyWatcher.WaitingChanged += UpdateWaiting;
            frame.RegisterCallback<DetachFromPanelEvent>(_ => FriendlyWatcher.WaitingChanged -= UpdateWaiting);
        }
        if (viewerBar.style.display == DisplayStyle.Flex) CloseMatch();
        if (page is TeamPage team) tab = team.IsMatches ? 8 : 7;
        if (page is PlayerPage) tab = 7;
        Remember(tab, page);
        int same = trail.FindIndex(t => t.page.GetType() == page.GetType());
        if (same >= 0) trail.RemoveRange(same, trail.Count - same);
        trail.Add((tab, page));
        frame.SetPage(tab, page);
        Show(pages);
    }

    /// <summary>The pages from a home tab to the one shown, for Android's back button.</summary>
    readonly System.Collections.Generic.List<(int tab, VisualElement page)> trail = new System.Collections.Generic.List<(int, VisualElement)>();

    /// <summary>Android's back (P11 todo 2.1.6): what is open over the page or the Match closed first, then the Match, then the page
    /// before, then Home. False when there is nothing left to go back to.</summary>
    public bool GoBack()
    {
        // (a list of choices, and some dialogs, close by themselves on the same press)
        if (AppDialog.ClosedFrame == Time.frameCount || GameHelp.Dismiss(root)) return true;
        if (root.panel?.visualTree.Q(className: GenericDropdownMenu.ussClassName) != null) return true;
        if (AppDialog.Top is AppDialog dialog)
        {
            dialog.Back();
            return true;
        }
        if (viewerBar.style.display == DisplayStyle.Flex)
        {
            if (!overlay.CloseOpen(commands)) CloseMatch();
            return true;
        }
        if (frame == null) return false;
        if (frame.Selected == 0 && trail.Count > 0 && trail[^1].tab != 0)
        {
            lookup++;
            frame.Resume(trail[^1].tab);
            return true;
        }
        if (trail.Count > 1)
        {
            trail.RemoveAt(trail.Count - 1);
            var (tab, page) = trail[^1];
            Remember(tab, page);
            frame.SetPage(tab, page);
            if (page is TeamPage team && team.ShowingRoster) team.Reload();
            return true;
        }
        if (trail.Count == 0 || trail[0].page is ClubsPage) return false;
        ShowHome();
        return true;
    }

    // Keep at most one task per primary destination. A player profile also retains its roster.
    readonly System.Collections.Generic.Dictionary<int, (int tab, VisualElement page, TeamPage roster)> destinations = new();

    void Remember(int tab, VisualElement page)
    {
        if (page is not (ClubsPage or TeamPage or PlayerPage or InvitationsPage or LeaguesPage or MarketPage)) return;
        var roster = page is PlayerPage ? trail.LastOrDefault(t => t.page is TeamPage && t.tab == 7).page as TeamPage : null;
        destinations[tab == 1 ? 8 : tab] = (tab, page, roster);
    }

    internal bool BackToTeam(string id) =>
        trail.Count > 1 && trail[^2].page is TeamPage team && team.TeamId == id && GoBack();

    // Explicit links open their requested route. Only a dock or rail switch resumes a previous task.
    void Navigate(int tab)
    {
        if (frame.Selected == tab || (tab == 8 && frame.Selected is 0 or 1) ||
            !destinations.TryGetValue(tab, out var saved))
        {
            ShowTab(tab);
            return;
        }
        bool adjacent = frame.Current is TeamPage && saved.page is TeamPage;
        if (frame.Selected == 0 && trail.Count > 0 && trail[^1].tab != 0) frame.Resume(trail[^1].tab);
        trail.Clear();
        if (saved.roster != null) trail.Add((7, saved.roster));
        ShowPage(saved.tab, saved.page);
        // Training polls progress on attach and owns an editable drill. Keep it intact.
        if (saved.page is TeamPage team && (team.Planning || adjacent && !team.IsMatches)) return;
        (saved.page as IReloads)?.Reload();
    }

    /// <summary>Open a destination at its root, including a deliberate re-tap.</summary>
    public void ShowTab(int tab)
    {
        if (viewerBar.style.display == DisplayStyle.Flex) CloseMatch();
        if (tab == 0 && frame != null) { BrowseMatches(); return; }
        // Wallet is a detour from the manager's current task. Keep the underlying page and its edits.
        if (tab == AppFrame.IndexOf("wallet"))
        {
            if (frame?.Current is WalletPage wallet) { wallet.Reload(); return; }
            // Watch may have hidden the task without adding itself to the navigation trail.
            if (frame?.Selected == 0 && trail.Count > 0 && trail[^1].tab != 0)
            {
                frame.Resume(trail[^1].tab);
                if (frame.Current is WalletPage) return;
            }
            string previous = trail.Count == 0 ? "Home" : trail[^1].page switch
            {
                TeamPage team => team.Section,
                PlayerPage => "Player",
                ClubPage => "Club",
                _ => AppFrame.Destinations[trail[^1].tab].label
            };
            ShowPage(tab, new WalletPage(this, previous));
            return;
        }
        if (frame?.Selected == 0 && trail.Count > 0 && trail[^1].tab != 0) frame.Resume(trail[^1].tab);
        trail.Clear();
        if (tab == 7 || tab == 8)
        {
            int pane = tab == 8 ? 2 : 0;
            if (frame?.Current is TeamPage current && current.IsMatches != (tab == 8))
            {
                ShowPage(tab, current.ForSection(pane));
                return;
            }
            if (managerClub?.Teams?.Count == 1)
            {
                ShowPage(tab, new TeamPage(this, managerClub.Teams[0].Id, pane, fromHome: true, homeClub: managerClub));
                return;
            }
            // A direct link may arrive before Home, or the account may have several teams.
            var picker = Kit.Page();
            Button play = null;
            if (tab == 8)
            {
                play = AppFrame.MatchPlay();
                play.style.display = DisplayStyle.None;
                picker.Add(Head.Of("Matches", null, play));
                picker.Add(MatchTabs(8));
            }
            else picker.Add(Kit.Title(AppFrame.Destinations[tab].label));
            var api = Session.Api;
            picker.Add(new Loaded<System.Collections.Generic.List<P11.Protocol.Rest.ClubOut>>(
                api.ManagerClubs, clubs =>
                {
                    var choices = SportsUI.Group("team-options");
                    foreach (var club in clubs)
                    {
                        if (club.Teams == null) continue;
                        foreach (var team in club.Teams)
                            choices.Add(Kit.Button($"{club.Name} · {team.Name}",
                                () => ShowPage(tab, new TeamPage(this, team.Id, pane, homeClub: club)), outline: true));
                    }
                    if (play != null) play.style.display = choices.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    if (choices.childCount == 0)
                    {
                        choices.Add(Kit.Text("Finish club setup on Home to manage your team.", "empty"));
                        choices.Add(Kit.Button("Open Home", ShowHome));
                    }
                    return choices;
                }, "Checking teams…"));
            ShowPage(tab, picker);
            return;
        }
        VisualElement page = tab switch
        {
            0 => new WatchPage(ClubWatch, OpenMatch, browseAll: true, navigation: MatchTabs(0), liveSignal: LiveSignal, hasTeam: hasTeam),
            1 => new InvitationsPage(this),
            2 => new ClubsPage(this),
            4 => new LeaguesPage(this),
            5 => new MarketPage(this),
            _ => new AccountPage(this),
        };
        ShowPage(tab, page);
    }


    void Show(VisualElement layer)
    {
        if (layer != pages) frame?.CloseSheet();
        // Use the header's flexible space. The viewer has no header, so reserve its control area separately.
        var slot = layer == pages ? frame?.NoticeSlot : null;
        cards.EnableInClassList("over-match", layer != pages);
        notices.Place(slot ?? cards, layer != pages ? overlay : null);
        // Retain measured scroll positions in both the Watch browser and its originating page.
        pages.style.visibility = layer == pages ? Visibility.Visible : Visibility.Hidden;
        viewerBar.style.display = layer == viewerBar ? DisplayStyle.Flex : DisplayStyle.None;
        overlay.style.display = layer == viewerBar ? DisplayStyle.Flex : DisplayStyle.None;
        // the stadium runs only while a Match is open: nothing playing, drawn or heard behind the pages
        ViewerContext.PointerInside = layer == viewerBar;
        ShowStadium(layer == viewerBar && feed != null && feed.Source != null);
        Phone.Turn(this, layer == viewerBar);
    }

    int lookup;

    // Keep an old Watch lookup from taking over another page or an already-open match.
    internal async Task OpenMatchById(string id)
    {
        int request = ++lookup;
        var session = Session;
        bool Current() => this != null && Session == session && request == lookup;
        try
        {
            var list = await ClubWatch.List(null, null, false);
            if (!Current()) return;
            var m = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.Concat(list.Live, list.Past), x => x.MatchId == id);
            if (m != null) OpenMatch(m);
            else Notices.Add("This match isn’t available on Watch right now.", error: true);
        }
        catch (System.Exception) { if (Current()) Notices.Add("Couldn’t load the match. Try again.", error: true); }
    }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
    /// <summary>Screenshots the app takes of itself (the development arguments), then quits if asked.</summary>
    void DevelopmentShots()
    {
        var folder = Arg("-p11Screenshots");
        if (folder == null) return;
        Directory.CreateDirectory(folder);
        foreach (var at in (Arg("-p11ShotAt") ?? "5").Split(','))
            if (float.TryParse(at, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
                StartCoroutine(Shot(Path.Combine(folder, $"p11-{seconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}s.png"), seconds));
        if (float.TryParse(Arg("-p11QuitAt"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var quit))
            StartCoroutine(QuitAt(quit));
    }

    static System.Collections.IEnumerator Shot(string path, float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(path);
        Debug.Log("[p11] screenshot " + path);
    }

    /// <summary>The pages toured after signing in (the development arguments, <c>-p11Tour</c>): each address opened,
    /// a screenshot of it 6 s later; <c>@club</c>, <c>@team</c>, <c>@player</c> the account's first ones.</summary>
    async System.Threading.Tasks.Task Tour(string folder, string tour)
    {
        var api = Session.Api;
        string club = null, team = null, player = null;
        try
        {
            var clubs = await api.ManagerClubs();
            club = clubs?.FirstOrDefault()?.Id;
            team = clubs?.FirstOrDefault()?.Teams?.FirstOrDefault()?.Id;
            if (team != null) player = (await api.TeamPlayers(team))?.FirstOrDefault()?.Id;
        }
        catch (System.Exception e) { Debug.Log("[p11] the tour's ids not read: " + e.Message); }
        int i = 0;
        foreach (var stop in tour.Split(','))
        {
            var link = stop == "@club" ? $"/clubs/{club}" : stop == "@team" ? $"/teams/{team}" : stop == "@player" ? $"/players/{player}" : stop;
            // the friendly's dialogs, seen as well as the pages
            if (stop == "@invite") FriendlyDialogs.Invite(api, FriendlyDialogs.OwnTeams(await api.ManagerClubs()), () => { });
            else if (stop == "@tokens") frame?.ShowTokens();
            else if (stop == "@finder") _ = ClubFinderDialog.Show(api, team);
            else if (stop != "@tactics") Open(link);
            // the Tactics with a place's Players open, and a long notification over them
            if (stop == "@tactics")
            {
                pages.Q<TeamPage>()?.ShowTactics();
                await System.Threading.Tasks.Task.Delay(1000);
                var place = pages.Q<LineupSlot>("slot-2");
                place?.Focus();
                await System.Threading.Tasks.Task.Delay(100);
                using var press = NavigationSubmitEvent.GetPooled();
                press.target = place;
                place?.SendEvent(press);
                Notices.Add("Command rejected: both Players must be of the side, and this one is longer than any bar", error: true);
                await System.Threading.Tasks.Task.Delay(1000);
            }
            else await System.Threading.Tasks.Task.Delay(6000);
            var path = Path.Combine(folder, $"tour-{i++}-{stop.Trim('/', '@').Replace('/', '-')}.png");
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log("[p11] screenshot " + path);
            await System.Threading.Tasks.Task.Delay(500);
        }
        Application.Quit();
    }

    static System.Collections.IEnumerator QuitAt(float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
        Application.Quit();
    }
#endif

    public void CloseMatch()
    {
        Analytics?.CloseMatch();
        lookup++;
        matchRequest++;
        MatchWatcher.Watching = null;
        overlay.ChangeDelay = null;
        commands?.RemoveFromHierarchy();
        commands = null;
        if (feed != null) feed.DisconnectLive();
        if (viewerBar.style.display == DisplayStyle.Flex) Show(pages);
    }
}
