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
    /// <summary>The address on the sign-in page at first: the plane's (set at build time, not kept in the
    /// repo), else the local stack.</summary>
    public static string DefaultServer
    {
        get
        {
            var built = Path.Combine(Application.streamingAssetsPath, "server.txt");
            return File.Exists(built) ? File.ReadAllText(built).Trim() : "http://localhost:58080";
        }
    }

    const string ServerKey = "p11.server";

    public ITokenStore Tokens { get; private set; }
    public P11Session Session { get; private set; }
    public P11Watch Watch { get; private set; }
    public P11Live Live { get; private set; }
    public P11MatchInfo Info { get; private set; }

    VisualElement root, pages, viewerBar;
    ViewerOverlay overlay;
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
        var panel = ScriptableObject.CreateInstance<PanelSettings>();
        panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("P11/P11Theme");
        panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panel.referenceResolution = new Vector2Int(1600, 900);
        panel.match = 0.5f;
        panel.sortingOrder = 100;
        var doc = gameObject.AddComponent<UIDocument>();
        doc.panelSettings = panel;
        root = doc.rootVisualElement;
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
        overlay = new ViewerOverlay(() => FindAnyObjectByType<MatchFeed>()?.Source);
        overlay.style.display = DisplayStyle.None;
        root.Add(overlay);
        root.Add(viewerBar);
    }

    async void Start()
    {
        // signed in before on this server: straight to Watch
        var server = PlayerPrefs.GetString(ServerKey, DefaultServer);
        if (Tokens.Load(server) != null)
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
        // the stadium's own pointer handling only while it shows
        ViewerContext.PointerInside = layer == viewerBar;
    }

    /// <summary>A Match chosen on Watch: the stadium uncovered, live or replayed.</summary>
    public async void OpenMatch(WatchItem m)
    {
        var feed = FindAnyObjectByType<MatchFeed>();
        if (feed == null) return;
        // P11's scoreboard in place of the lab's; the settings kept for the account
        ViewerContext.Scoreboard = false;
        ViewerSettings.Load(Session?.Me?.Id);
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

    public void CloseMatch()
    {
        FindAnyObjectByType<MatchFeed>()?.DisconnectLive();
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
