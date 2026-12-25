// The p11-app (ADR-0287): its pages over the Stadium Viewer's scene. It opens on sign-in, or straight on Watch
// when the User signed in before (the refresh token in the OS's secure store, ADR-0292); a Match chosen on Watch
// uncovers the stadium, a bar above it leading back. The pages are UI Toolkit with the web site's look
// (ADR-0295), made at start, so the scene needs nothing added.
using System.IO;
using System.Threading.Tasks;
using P11.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class P11App : MonoBehaviour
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

    const string ServerKey = "p11.server";

    public ITokenStore Tokens { get; private set; }
    public P11Session Session { get; private set; }
    public P11Watch Watch { get; private set; }
    public P11Live Live { get; private set; }
    public P11MatchInfo Info { get; private set; }

    VisualElement root, pages, viewerBar;
    ViewerOverlay overlay;

    /// <summary>The stadium (the viewer's director and its feed): running only while a Match is open (kam: "sign in
    /// page must be sign in page").</summary>
    GameObject stadium;
    MatchFeed feed;
    Label viewerTitle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        if (FindAnyObjectByType<P11App>() != null) return;
        var go = new GameObject("P11 app");
        DontDestroyOnLoad(go);
        go.AddComponent<P11App>();
    }

    void Awake()
    {
        Tokens = KeychainTokenStore.ForPlatform();
        // the viewer's settings in the secure store too, a set per account (kam)
        ViewerSettings.Store = KeychainTokenStore.ForPlatform("P11 app settings");
        var director = FindAnyObjectByType<MatchDirector>();
        stadium = director != null ? director.gameObject : null;
        feed = director != null ? director.GetComponent<MatchFeed>() : null;
        if (stadium != null) stadium.SetActive(false);
        var panel = ScriptableObject.CreateInstance<PanelSettings>();
        panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("P11/P11Theme");
        panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panel.referenceResolution = new Vector2Int(1600, 900);
        panel.match = 0.5f;
        panel.sortingOrder = 100;
        var doc = gameObject.AddComponent<UIDocument>();
        doc.panelSettings = panel;
        root = doc.rootVisualElement;
        // the root and the full-screen layers let the pointer through; the controls on them do not
        root.pickingMode = PickingMode.Ignore;
        ViewerContext.OverApp = screen =>
        {
            if (root.panel == null) return false;
            var at = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            return root.panel.Pick(at) != null;
        };
        root.styleSheets.Add(Resources.Load<StyleSheet>("P11/App"));
        root.style.flexGrow = 1;
        pages = new VisualElement();
        pages.AddToClassList("page");
        root.Add(pages);
        viewerBar = new VisualElement();
        viewerBar.AddToClassList("viewer-bar");
        var back = new Button(CloseMatch) { text = "‹  Watch" };
        back.AddToClassList("button-outline");
        viewerBar.Add(back);
        viewerTitle = new Label();
        viewerTitle.AddToClassList("title");
        viewerBar.Add(viewerTitle);
        var settings = new Button(() => overlay.ToggleSettings(Session?.Me?.Id)) { text = "Settings" };
        settings.AddToClassList("button-outline");
        viewerBar.Add(settings);
        viewerBar.style.display = DisplayStyle.None;
        // the scoreboard, the replay's controls and the settings over the stadium (step 1.6.6a)
        overlay = new ViewerOverlay(() => feed != null ? feed.Source : null);
        overlay.style.display = DisplayStyle.None;
        root.Add(overlay);
        root.Add(viewerBar);
        // the app starting: P11's loading page at once, after the splash (kam)
        ShowLoading("Loading P11…");
    }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
    /// <summary>A launch argument's value, or null (the development arguments: <c>-p11Server</c>,
    /// <c>-p11Login</c>, <c>-p11Password</c>, <c>-p11Match</c>, <c>-p11Screenshots</c> a folder,
    /// <c>-p11ShotAt</c> seconds, comma-separated, <c>-p11QuitAt</c> seconds).</summary>
    static string Arg(string name)
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == name) return args[i + 1];
        return null;
    }

#endif

    async void Start()
    {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // the development arguments, never in a release build (kam): signed in and the Match opened at once
        // (a local stack's test account), screenshots
        DevelopmentShots();
        if (Arg("-p11Server") is string devServer && Arg("-p11Login") is string login && Arg("-p11Password") is string password)
        {
            // a test run keeps nothing in the Keychain (no prompt on the User's screen, no User's token touched)
            Tokens = new MemoryTokenStore();
            ViewerSettings.Store = new MemoryTokenStore();
            var refused = await SignIn(devServer, login, password);
            if (refused == null)
            {
                if (Arg("-p11Match") is string match) await OpenMatchById(match);
                return;
            }
            // refused: the sign-in page, as without the arguments
            Debug.Log("[p11] the development sign-in refused: " + refused);
        }
#endif
        // signed in before on this server: straight to Watch; a loading page meanwhile, the secure store read off
        // the app's thread (it may ask the User for leave first)
        var server = PlayerPrefs.GetString(ServerKey, DefaultServer);
        ShowLoading("Signing in…");
        if (await System.Threading.Tasks.Task.Run(() => Tokens.Load(server)) != null)
        {
            Use(server);
            if (await Session.Restore())
            {
                ShowWatch();
                return;
            }
        }
        ShowSignIn(server);
    }

    /// <summary>The P11 at an address, its APIs for the pages and the viewer.</summary>
    public void Use(string server)
    {
        Session = new P11Session(server, Tokens);
        Watch = new P11Watch(Session);
        Live = new P11Live(Session);
        Info = new P11MatchInfo(Session);
        ViewerContext.Session = Session;
        ViewerContext.Live = Live;
        ViewerContext.Ads = new P11Ads(server);
    }

    public async Task<string> SignIn(string server, string login, string password)
    {
        Use(server.Trim().TrimEnd('/'));
        try
        {
            await Session.SignIn(login, password);
            PlayerPrefs.SetString(ServerKey, Session.Server);
            PlayerPrefs.Save();
            ShowWatch();
            return null;
        }
        catch (ApiException e) { return e.Message; }
        catch (System.Exception e) { return "P11 cannot be reached: " + e.Message; }
    }

    public async void SignOut()
    {
        CloseMatch();
        if (Session != null) await Session.SignOut();
        ShowSignIn(Session?.Server ?? DefaultServer);
    }

    /// <summary>A wait as a page: the wordmark and what is being done (never a hang, kam).</summary>
    void ShowLoading(string what)
    {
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
        pages.Add(page);
        Show(pages);
    }

    void ShowSignIn(string server)
    {
        pages.Clear();
        pages.Add(new SignInPage(this, server));
        Show(pages);
    }

    void ShowWatch()
    {
        pages.Clear();
        pages.Add(new AppFrame(this, "Watch", new WatchPage(this)));
        Show(pages);
    }

    void Show(VisualElement layer)
    {
        pages.style.display = layer == pages ? DisplayStyle.Flex : DisplayStyle.None;
        viewerBar.style.display = layer == viewerBar ? DisplayStyle.Flex : DisplayStyle.None;
        overlay.style.display = layer == viewerBar ? DisplayStyle.Flex : DisplayStyle.None;
        // the stadium runs only while a Match is open: nothing playing, drawn or heard behind the pages
        ViewerContext.PointerInside = layer == viewerBar;
        if (stadium != null && stadium.activeSelf != (layer == viewerBar)) stadium.SetActive(layer == viewerBar);
    }

    /// <summary>A Match chosen on Watch: the stadium uncovered, live or replayed.</summary>
    public async void OpenMatch(WatchItem m)
    {
        if (feed == null) return;
        Show(viewerBar);
        // P11's scoreboard in place of the lab's; the settings kept for the account
        ViewerContext.Scoreboard = false;
        await ViewerSettings.LoadAsync(Session?.Me?.Id);
        feed.OpenInstance(m.MatchId, !m.Live, m.HomeName, m.AwayName);
        viewerTitle.text = $"{m.HomeName}  –  {m.AwayName}{(m.Live ? "" : "    replay")}";
        overlay.Open(new MatchInfo
        {
            MatchId = m.MatchId, HomeName = m.HomeName, AwayName = m.AwayName, HomeCountry = m.HomeCountry, AwayCountry = m.AwayCountry,
            HomeFlag = m.HomeFlag, AwayFlag = m.AwayFlag, HomeTeamId = m.HomeBot ? null : "", AwayTeamId = m.AwayBot ? null : "", StartedAt = m.KickoffAt,
        }, !m.Live);
        Show(viewerBar);
        // the sides' Teams and their Players' names, for the labels and the scorers
        try
        {
            var info = await Info.Info(m.MatchId);
            overlay.Open(info, !m.Live);
            foreach (var team in new[] { info.HomeTeamId, info.AwayTeamId })
            {
                if (string.IsNullOrEmpty(team)) continue;
                var people = await Info.People(team);
                if (feed.Source != null)
                {
                    foreach (var kv in people.Names) feed.Source.Names[kv.Key] = kv.Value;
                    if (people.CaptainId != null) feed.Source.Captains.Add(people.CaptainId);
                }
            }
        }
        catch (System.Exception e) { Debug.Log($"[p11] the Match's sides not read: {e.Message}"); }
    }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
    /// <summary>A Match by its id (the development arguments): found on the Watch list, opened.</summary>
    async Task OpenMatchById(string id)
    {
        var list = await Watch.List(null, null, false);
        var m = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.Concat(list.Live, list.Past), x => x.MatchId == id);
        if (m != null) OpenMatch(m);
        else Debug.Log("[p11] no such Match on the Watch list: " + id);
    }

    /// <summary>Screenshots the app takes of itself (the development arguments), then quits if asked.</summary>
    void DevelopmentShots()
    {
        var folder = Arg("-p11Screenshots");
        if (folder == null) return;
        Directory.CreateDirectory(folder);
        foreach (var at in (Arg("-p11ShotAt") ?? "5").Split(','))
            if (float.TryParse(at, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
                StartCoroutine(Shot(Path.Combine(folder, $"p11-{seconds:0}s.png"), seconds));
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

    static System.Collections.IEnumerator QuitAt(float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
        Application.Quit();
    }
#endif

    public void CloseMatch()
    {
        if (feed != null) feed.DisconnectLive();
        if (viewerBar.style.display == DisplayStyle.Flex) Show(pages);
    }
}

/// <summary>The app's one frame (as the web's): the top bar with the brand, the section and the User, and the
/// left menu, around a page.</summary>
public sealed class AppFrame : VisualElement
{
    public AppFrame(P11App app, string section, VisualElement page)
    {
        AddToClassList("frame");
        style.flexGrow = 1;
        var top = new VisualElement();
        top.AddToClassList("topbar");
        var mark = new VisualElement();
        mark.AddToClassList("wordmark");
        mark.style.backgroundImage = Resources.Load<Texture2D>("P11/wordmark");
        top.Add(mark);
        var title = new Label(section);
        title.AddToClassList("title");
        top.Add(title);
        var user = new Label(app.Session?.Me?.Username ?? "");
        user.AddToClassList("user");
        top.Add(user);
        var signOut = new Button(app.SignOut) { text = "Sign out" };
        signOut.AddToClassList("button-outline");
        signOut.style.marginLeft = 16;
        top.Add(signOut);
        Add(top);
        var body = new VisualElement();
        body.AddToClassList("body");
        var rail = new VisualElement();
        rail.AddToClassList("rail");
        var watch = new VisualElement();
        watch.AddToClassList("rail-item");
        watch.AddToClassList("on");
        watch.Add(new Label("▶"));
        watch.Add(new Label("Watch"));
        rail.Add(watch);
        body.Add(rail);
        var content = new VisualElement();
        content.AddToClassList("content");
        content.Add(page);
        body.Add(content);
        Add(body);
    }
}
