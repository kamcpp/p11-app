using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Rest = P11.Protocol.Rest;
using P11Rest = P11.Protocol.Rest.P11Rest;
using NUnit.Framework;
using P11.Protocol;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

/// <summary>Exercise the actual runtime theme on a private panel, without starting the app.</summary>
public class ComponentStateTests
{
    GameObject host;
    PanelSettings settings;
    RenderTexture texture;
    VisualElement root;
    VisualElement oldHost;

    [SetUp]
    public void Open()
    {
        oldHost = AppDialog.Host;
        // Keep this private document out of the editor hierarchy watcher. It can otherwise
        // detach the document and dismiss an active sheet while tests send input.
        host = new GameObject("Component test") { hideFlags = HideFlags.HideAndDontSave };
        settings = ScriptableObject.CreateInstance<PanelSettings>();
        P11Design.Configure(settings);
        texture = new RenderTexture(320, 480, 24);
        settings.targetTexture = texture;
        settings.scaleMode = PanelScaleMode.ConstantPixelSize;
        var document = host.AddComponent<UIDocument>();
        document.panelSettings = settings;
        root = document.rootVisualElement;
        P11Design.Apply(root);
        root.AddToClassList("phone");
    }

    [TearDown]
    public void Close()
    {
        AppDialog.Host = oldHost;
        Object.DestroyImmediate(host);
        Object.DestroyImmediate(settings);
        Object.DestroyImmediate(texture);
    }

    [UnityTest]
    public IEnumerator HelpMouseClickTogglesAndHoverAloneExpires()
    {
        root.style.flexGrow = 1;
        var icon = GameHelp.Icon("Tempo", "How quickly the team moves the ball.");
        icon.style.marginTop = 100;
        root.Add(icon);
        yield return null;
        Tick();
        void Move(Vector2 at)
        {
            using var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = at });
            root.SendEvent(move);
        }
        void Click()
        {
            var mouse = new Event { type = EventType.MouseDown, mousePosition = icon.worldBound.center, button = 0 };
            using (var down = PointerDownEvent.GetPooled(mouse)) root.SendEvent(down);
            mouse.type = EventType.MouseUp;
            using (var up = PointerUpEvent.GetPooled(mouse)) root.SendEvent(up);
            Tick();
        }
        Move(icon.worldBound.center);
        yield return Until(() => { Tick(); return root.Q<GameHelp>() != null; });
        Move(root.worldBound.max - Vector2.one);
        yield return Until(() => { Tick(); return root.Q<GameHelp>() == null; });
        Move(icon.worldBound.center);
        Click();
        Assert.IsNotNull(root.Q<GameHelp>());
        Click();
        Assert.IsNull(root.Q<GameHelp>());
    }

    [UnityTest]
    public IEnumerator HelpPreviewsOnHoverAndStaysOpenAfterActivation()
    {
        root.style.flexGrow = 1;
        var icon = GameHelp.Icon("Condition", "Players need 10% condition to play.");
        root.Add(icon);
        yield return null;
        Tick();
        Assert.GreaterOrEqual(icon.layout.width, P11Design.Target);
        Assert.GreaterOrEqual(icon.layout.height, P11Design.Target);
        var mouse = new Event { type = EventType.MouseMove, mousePosition = icon.worldBound.center };
        using (var move = PointerMoveEvent.GetPooled(mouse)) root.SendEvent(move);
        yield return Until(() => { Tick(); return root.Q<GameHelp>() != null; });
        Tick();
        var preview = root.Q<GameHelp>();
        Assert.NotNull(preview);
        Assert.AreEqual("Condition", preview.Q<Label>(className: "help-title").text);
        Assert.IsNull(root.focusController.focusedElement);
        Submit(icon);
        mouse.mousePosition = root.worldBound.center;
        using (var move = PointerMoveEvent.GetPooled(mouse)) root.SendEvent(move);
        float until = Time.realtimeSinceStartup + .22f;
        while (Time.realtimeSinceStartup < until) yield return null;
        Tick();
        Assert.AreSame(preview, root.Q<GameHelp>());
        Submit(icon);
        Assert.IsNull(root.Q<GameHelp>());
        Assert.IsFalse(icon.ClassListContains("help-open"));
    }

    [UnityTest]
    public IEnumerator HelpFitsThePhoneAndClosesWithoutLeavingThePage()
    {
        root.style.flexGrow = 1;
        var first = GameHelp.Icon("Score", "Each role gives more weight to different abilities.");
        var second = ManagerGuide.Fitness.Icon();
        second.style.position = Position.Absolute;
        second.style.right = second.style.bottom = 0;
        root.Add(first);
        root.Add(second);
        yield return null;
        Tick();
        first.Focus();
        Assert.NotNull(root.Q<GameHelp>());
        Submit(second);
        Tick();
        Tick();
        var card = root.Query<GameHelp>().ToList().Single();
        Assert.AreEqual("Match fitness", card.Q<Label>(className: "help-title").text);
        Assert.GreaterOrEqual(card.worldBound.xMin, 0);
        Assert.LessOrEqual(card.worldBound.xMax, root.worldBound.xMax);
        Assert.GreaterOrEqual(card.worldBound.yMin, 0);
        Assert.LessOrEqual(card.worldBound.yMax, second.worldBound.yMin);
        using (var cancel = NavigationCancelEvent.GetPooled()) second.SendEvent(cancel);
        Assert.IsNull(root.Q<GameHelp>());
        Assert.AreSame(second, root.focusController.focusedElement);
        Submit(second);
        using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = root.worldBound.center }))
            root.SendEvent(down);
        Assert.IsNull(root.Q<GameHelp>());
        Submit(second);
        second.RemoveFromHierarchy();
        Assert.IsNull(root.Q<GameHelp>());
    }

    [UnityTest]
    public IEnumerator FocusDoesNotMoveTheText()
    {
        var field = Kit.Field("Club name", "Rivermere");
        root.Add(field);
        yield return null;
        var input = field.Q(className: "unity-text-field__input");
        var origin = input.LocalToWorld(input.contentRect.min);
        Assert.GreaterOrEqual(input.layout.height, P11Design.Target);
        field.Focus();
        yield return null;
        Assert.AreSame(field, root.focusController.focusedElement);
        Assert.AreEqual(origin, input.LocalToWorld(input.contentRect.min));
        Assert.AreEqual(2, input.resolvedStyle.borderLeftWidth);
    }

    [UnityTest]
    public IEnumerator WorkingKeepsSizeAndRespectsMovedFocus()
    {
        var pay = Kit.Button("Pay", null);
        pay.style.width = 88;
        var cancel = Kit.Button("Cancel", null, outline: true);
        root.Add(pay);
        root.Add(cancel);
        yield return null;
        var size = pay.layout.size;
        Assert.AreEqual(88, size.x);
        pay.Focus();
        var restore = Kit.BeginWorking(pay, "Working…");
        yield return null;
        Assert.IsFalse(pay.enabledSelf);
        Assert.IsTrue(pay.ClassListContains("working"));
        Assert.AreEqual(size, pay.layout.size);
        var text = pay.MeasureTextSize(pay.text, 0, VisualElement.MeasureMode.Undefined,
            0, VisualElement.MeasureMode.Undefined);
        Assert.LessOrEqual(text.x, pay.contentRect.width);
        cancel.Focus();
        restore();
        yield return null;
        Assert.AreSame(cancel, root.focusController.focusedElement);
        Assert.IsTrue(pay.enabledSelf);
        Assert.AreEqual("Pay", pay.text);
        Assert.AreEqual(size, pay.layout.size);
        Assert.IsFalse(pay.ClassListContains("working"));
    }

    Button AddDialogHost()
    {
        var opener = Kit.Button("Open", null);
        root.Add(opener);
        var layer = new VisualElement { pickingMode = PickingMode.Ignore };
        layer.AddToClassList("dialog-host");
        root.Add(layer);
        AppDialog.Host = layer;
        return opener;
    }

    void Submit(Button target)
    {
        target.Focus();
        Assert.AreSame(target, root.focusController.focusedElement);
        using var e = NavigationSubmitEvent.GetPooled();
        target.SendEvent(e);
    }

    AppFrame MountFrame(System.Action<string> open = null)
    {
        root.style.flexGrow = 1;
        root.AddToClassList("reduced-motion");
        AppFrame frame = null;
        frame = new AppFrame("AlejandroFernandezDeLaCruz", i => frame.SetPage(i, new Label("Page")), open);
        root.Add(frame);
        var layer = new VisualElement { pickingMode = PickingMode.Ignore };
        layer.AddToClassList("dialog-host");
        root.Add(layer);
        AppDialog.Host = layer;
        frame.SetPage(0, new VisualElement());
        Tick(); // Resolve the dock and bell before keyboard input on the offscreen panel.
        return frame;
    }

    [TestCase("main,youth", "")]
    [TestCase("main", "Create youth team")]
    [TestCase("youth", "Create Team")]
    [TestCase("", "Create Team,Create youth team")]
    public void AClubOffersOnlyTheTeamsItDoesNotHave(string has, string offered)
    {
        // P11 todo 2.15
        var club = new Rest.ClubOut { Teams = has.Split(',').Where(k => k.Length > 0).Select(k => new Rest.TeamSummary { Kind = k }).ToList() };
        Assert.AreEqual(offered, string.Join(",", ClubPage.Creation(club, _ => { }).Query<Button>().ToList().Select(b => b.text)));
    }

    [Test]
    public void AClubsAndATeamsCardsAreTheButtonsThemselves()
    {
        // P11 todo 2.23: no Manage button, no "Team, 22 Players" on a Club's card
        var team = new Rest.TeamSummary { Id = "t1", Name = "Kami FC", Kind = "main", Players = 22 };
        var club = new Rest.ClubOut { Id = "c1", Name = "Kami FC", City = "Amsterdam", Country = "NL", Teams = new List<Rest.TeamSummary> { team } };
        int clubs = 0, teams = 0;
        var clubCard = ClubsPage.ClubCard(club, () => clubs++);
        var teamCard = ClubPage.TeamCard(team, club, () => teams++);
        root.Add(clubCard);
        root.Add(teamCard);
        Tick();
        foreach (var card in new[] { clubCard, teamCard }) Assert.Zero(card.Query<Button>().ToList().Count(b => b != card));
        Assert.IsFalse(clubCard.Query<Label>().ToList().Any(l => l.text.Contains("Players")));
        Submit(clubCard);
        Submit(teamCard);
        Assert.AreEqual((1, 1), (clubs, teams));
    }

    [Test]
    public void AnAnswersTimesKeepTheirZoneAndShowInTheUsersOwn()
    {
        // P11 todo 2.28
        var m = Rest.MatchOut.FromJson(P11.Protocol.Transport.HttpJson.Read(@"{""id"":""m"",""kickoff_at"":""2027-01-04T09:20:00Z""}"));
        Assert.AreEqual("2027-01-04T09:20:00Z", m.KickoffAt);
        var local = new System.DateTime(2027, 1, 4, 9, 20, 0, System.DateTimeKind.Utc).ToLocalTime();
        Assert.AreEqual(local.ToString("dd MMM yyyy · HH:mm", System.Globalization.CultureInfo.InvariantCulture), Fmt.LocalTime(m.KickoffAt));
    }

    [UnityTest]
    public IEnumerator TopBarFitsTheClubAndAccountControlsOnEveryWidthAndOpensTheBalances()
    {
        // P11 todo 2.13: the Wallet's and every Club's Tokens together
        using var http = new HttpClient(new FriendlyApi { Earned = 1234000, Bought = 500, Club = 65 });
        root.style.flexGrow = 1;
        root.AddToClassList("reduced-motion");
        int went = -1;
        AppFrame frame = null;
        frame = new AppFrame("AlejandroFernandezDeLaCruz", i => went = i, null, new P11Rest(http, "https://offline.invalid", null));
        root.Add(frame);
        AddDialogHost();
        frame.SetPage(0, new VisualElement());
        frame.style.flexGrow = frame.style.flexShrink = 0;
        frame.style.flexBasis = StyleKeyword.Auto;
        var club = frame.Q<Button>("header-club");
        club.style.display = DisplayStyle.Flex;
        club.Q<Label>(className: "manager-name").text = "Sportvereniging Noordwest Amsterdam";
        var number = frame.Q<Label>(className: "top-tokens-number");
        yield return Until(() => number.text.Length > 0 && number.text != "Tokens");
        foreach (var (width, height) in new[] { (1440, 900), (1041, 700), (900, 700), (700, 600), (844, 390), (430, 900), (390, 844), (375, 812), (366, 812), (360, 740), (320, 568) })
        {
            frame.style.width = width;
            frame.style.height = height;
            for (int i = 0; i < 5; i++) Tick();
            Assert.IsNull(frame.Q("header-watch"));
            Assert.AreEqual(frame.ClassListContains("with-dock") ? DisplayStyle.Flex : DisplayStyle.None,
                frame.Q("float-play").resolvedStyle.display);
            Assert.IsNull(frame.Q(className: "top-play"));
            var shown = new[] { "header-club", "header-wallet" }
                .Select(n => (VisualElement)frame.Q<Button>(n)).ToList();
            var totals = frame.Q<Button>("top-tokens");
            Assert.AreEqual(width <= 650 ? DisplayStyle.None : DisplayStyle.Flex, totals.resolvedStyle.display);
            if (width > 650) shown.Add(totals);
            shown.Add(frame.Q(className: "bell"));
            shown.Add(frame.Q<Button>("header-account"));
            float at = 0;
            foreach (var part in shown)
            {
                Assert.GreaterOrEqual(part.worldBound.xMin, at - .5f, $"{part.name} at {width}");
                Assert.GreaterOrEqual(part.worldBound.height, 43.5f, $"{part.name} at {width}");
                at = part.worldBound.xMax;
            }
            Assert.LessOrEqual(at, frame.worldBound.xMax + .5f, $"the account at {width}");
            if (width == 390) Assert.Greater(club.worldBound.width, 120, "long club name can use the released space");
            Assert.AreEqual(width <= 820 || height < 400 ? "1.2M" : "1,234,565", number.text, $"at {width}");
        }
        frame.style.width = 1440;
        for (int i = 0; i < 5; i++) Tick();
        Submit(frame.Q<Button>("top-tokens"));
        yield return Until(() => AppDialog.Host.Q(className: "token-all") != null);
        Assert.IsFalse(AppDialog.Host.Query<Button>().ToList().Any(b => b.text == "Clear all"));
        Assert.AreEqual("1,234,565 Tokens", AppDialog.Host.Q(className: "token-all").Q<Label>(className: "token-number").text);
        Submit(AppDialog.Host.Q<Button>(className: "button"));
        Assert.AreEqual(AppFrame.IndexOf("wallet"), went);
        Assert.Zero(AppDialog.Host.childCount);
    }

    [TestCase(390, 844)]
    [TestCase(320, 568)]
    [TestCase(844, 390)]
    public void MatchSignalStaysOnMatchesAndClearOfTheInvitationCount(int width, int height)
    {
        var frame = MountFrame();
        frame.style.width = width;
        frame.style.height = height;
        frame.style.flexGrow = frame.style.flexShrink = 0;
        frame.style.flexBasis = StyleKeyword.Auto;
        var matches = frame.Q<Button>("dock-matches");
        var dot = matches.Q(className: "watch-signal");
        var count = matches.Q<Label>(className: "match-count");
        frame.AddToClassList("has-live");
        count.style.display = DisplayStyle.Flex;
        count.text = "3";
        for (int i = 0; i < 5; i++) Tick();
        Assert.AreEqual(DisplayStyle.Flex, dot.resolvedStyle.display);
        Assert.IsTrue(matches.worldBound.Contains(dot.worldBound.center));
        Assert.IsFalse(dot.worldBound.Overlaps(count.worldBound));
        frame.RemoveFromClassList("has-live");
        Tick();
        Assert.AreEqual(DisplayStyle.None, dot.resolvedStyle.display);
    }

    [Test]
    public void ActionableInvitationCountsShowOnMatchesAcrossLayouts()
    {
        // P11 todo 2.25
        try
        {
            FriendlyWatcher.Tell(0);
            var frame = MountFrame();
            var counts = new[] { "rail-matches", "dock-matches" }.Select(n => frame.Q(n).Q<Label>(className: "match-count")).ToArray();
            foreach (var c in counts) Assert.AreEqual(DisplayStyle.None, c.style.display.value);
            FriendlyWatcher.Tell(3);
            foreach (var c in counts)
            {
                Assert.AreEqual("3", c.text);
                Assert.AreEqual(DisplayStyle.Flex, c.style.display.value);
            }
            FriendlyWatcher.Tell(0);
            foreach (var c in counts) Assert.AreEqual(DisplayStyle.None, c.style.display.value);
        }
        finally { FriendlyWatcher.Tell(0); }
    }

    [Test]
    public void MonitoringKeepsTheScrollAndUpdatesOnlyCurrentSides()
    {
        root.RemoveFromClassList("phone");
        var overlay = new ViewerOverlay(() => null);
        overlay.style.width = 1280;
        overlay.style.height = 720;
        root.Add(overlay);
        overlay.ToggleMonitoring();
        var panel = overlay.Q(className: "monitoring-panel");
        var list = panel.Q<ScrollView>();
        Assert.AreEqual(3, panel.Query(className: "device-reading").ToList().Count);
        Assert.IsNull(panel.Q(className: "stats-name"));

        var calls = new SideMonitoring { Calls = 12, Answered = 9, Waiting = 1 };
        overlay.ShowMonitoring(("Atlas FC", calls));
        for (int i = 0; i < 5; i++) Tick();
        var row = panel.Q(className: "monitoring-row");
        var figure = row.Q<Label>(className: "monitoring-figure");
        Assert.AreEqual("12", figure.text);
        list.scrollOffset = new Vector2(0, 170);
        Tick();
        float position = list.scrollOffset.y;
        Assert.Greater(position, 0);
        calls.Calls++;
        overlay.ShowMonitoring(("Atlas FC", calls));
        Tick();
        Assert.AreSame(row, panel.Q(className: "monitoring-row"));
        Assert.AreEqual("13", figure.text);
        Assert.AreEqual(position, list.scrollOffset.y, 1f);

        calls.WholeMatch = true;
        overlay.ShowMonitoring(("Another team", calls));
        Assert.AreEqual("Another team", panel.Q<Label>(className: "stats-name").text);
        Assert.IsFalse(panel.Query<Label>().ToList().Any(l => l.text == "Waiting now"));
        overlay.ShowMonitoring();
        Assert.IsNull(panel.Q(className: "monitoring-row"));
        Assert.IsNull(panel.Q(className: "stats-name"));
        Assert.AreEqual(3, panel.Query(className: "device-reading").ToList().Count);
    }

    [Test]
    public void MonitoringAndStatisticsShareOnePanelEvenWithoutAPointer()
    {
        var overlay = new ViewerOverlay(() => null);
        var stats = overlay.Q(className: "stats-panel");
        var monitor = overlay.Q(className: "monitoring-panel");
        overlay.ToggleStatistics();
        overlay.ToggleMonitoring();
        Assert.AreEqual(DisplayStyle.None, stats.style.display.value);
        Assert.AreEqual(DisplayStyle.Flex, monitor.style.display.value);
        overlay.ToggleStatistics();
        Assert.AreEqual(DisplayStyle.Flex, stats.style.display.value);
        Assert.AreEqual(DisplayStyle.None, monitor.style.display.value);
    }

    [TestCase(960, 540)]
    [TestCase(1440, 900)]
    public void DesktopScoreboardLeavesSpaceForTheCenteredRadar(int width, int height)
    {
        root.RemoveFromClassList("phone");
        var overlay = new ViewerOverlay(() => null);
        overlay.style.width = width;
        overlay.style.height = height;
        root.Add(overlay);
        for (int i = 0; i < 4; i++) Tick();
        var board = overlay.Q(className: "scoreboard");
        float radarLeft = width / 2f - 110 * Mathf.Min(width / 1600f, height / 900f);
        float boardWidth = board.style.width.value.value;
        Assert.GreaterOrEqual(boardWidth, 380);
        Assert.LessOrEqual(12 + boardWidth, radarLeft - 12);
    }

    [TestCase(667, 320)]
    [TestCase(844, 390)]
    public void ShortLandscapeKeepsFiveTouchTargetsBesideContent(int width, int height)
    {
        var frame = MountFrame();
        frame.style.width = width;
        frame.style.height = height;
        frame.style.flexGrow = frame.style.flexShrink = 0;
        frame.style.flexBasis = StyleKeyword.Auto;
        for (int i = 0; i < 4; i++) Tick();
        var dock = frame.Q(className: "dock");
        var content = frame.Q(className: "content");
        Assert.LessOrEqual(dock.worldBound.xMax, content.worldBound.xMin);
        Assert.GreaterOrEqual(content.layout.height, height - 52);
        var items = dock.Query<Button>(className: "nav-item").ToList();
        Assert.AreEqual(5, items.Count);
        foreach (var b in items)
        {
            Assert.GreaterOrEqual(b.layout.width, P11Design.Target);
            Assert.GreaterOrEqual(b.layout.height, P11Design.Target);
            Assert.LessOrEqual(b.worldBound.yMax, frame.worldBound.yMax);
        }
        frame.style.width = 320;
        frame.style.height = 480;
        for (int i = 0; i < 4; i++) Tick();
        Assert.GreaterOrEqual(dock.worldBound.yMin, content.worldBound.yMax);
        Assert.AreEqual(320, dock.layout.width);
    }

    [TestCase(390)]
    [TestCase(430)]
    [TestCase(1280)]
    public void AdvisoryStaysInBellAndErrorTakesPriorityWithoutCoveringContent(int width)
    {
        var saved = Notices.All.ToArray();
        try
        {
            Notices.Clear();
            var frame = MountFrame();
            frame.style.width = width;
            typeof(AppFrame).GetMethod("SetClub", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(frame, new object[] { "one", "Alejandro Fernandez United" });
            for (int i = 0; i < 4; i++) Tick();
            float top = frame.Q(className: "content").worldBound.yMin;
            var cards = new NoticeCards(_ => { });
            frame.Q(className: "notice-slot").Add(cards);
            Notices.Add("Squad advisory", "/teams/one", announce: false);
            Assert.AreEqual(1, Notices.Unread);
            Assert.Zero(cards.childCount);
            Notices.Add("This error is long enough to compete with the bell on a small phone", error: true);
            Notices.Add("Done");
            for (int i = 0; i < 4; i++) Tick();
            Assert.IsTrue(cards[0].ClassListContains("error"));
            Assert.AreEqual(DisplayStyle.None, cards[1].resolvedStyle.display);
            Assert.LessOrEqual(cards[0].worldBound.yMax, frame.Q(className: "content").worldBound.yMin);
            Assert.GreaterOrEqual(cards[0].worldBound.yMin, frame.Q(className: "bell").worldBound.yMax);
            Assert.Greater(cards[0].Q<Label>().layout.width, 240);
            Assert.AreEqual(top + 48, frame.Q(className: "content").worldBound.yMin, 1);
            Assert.AreEqual(DisplayStyle.Flex, frame.Q("header-account").resolvedStyle.display);
            Submit(cards[0].Q<Button>());
            Tick();
            Assert.AreEqual("Done", cards[0].Q<Label>().text);
            Assert.AreEqual(3, Notices.Unread);
            Notices.Clear();
            Assert.Zero(cards.childCount);
        }
        finally
        {
            Notices.All.Clear();
            Notices.All.AddRange(saved);
        }
    }

    [UnityTest]
    public IEnumerator ManagerDockAndHeaderReachAllDestinations()
    {
        string route = null;
        var frame = MountFrame(path => route = path);
        yield return null;
        var dock = frame.Q(className: "dock");
        var buttons = dock.Query<Button>().ToList();
        CollectionAssert.AreEqual(new[] { "dock-clubs", "dock-squad", "dock-matches", "dock-leagues", "dock-market" },
            buttons.Select(b => b.name));
        Assert.AreEqual(DisplayStyle.None, frame.Q(className: "rail").resolvedStyle.display);
        Assert.AreEqual(320, dock.layout.width);
        foreach (var b in buttons)
        {
            Assert.GreaterOrEqual(b.layout.width, P11Design.Target);
            Assert.GreaterOrEqual(b.layout.height, P11Design.Target);
            Submit(b);
            Assert.AreEqual(b.tooltip, frame.Section);
        }
        Assert.IsNull(frame.Q<Button>("header-watch"));
        foreach (var path in new[] { "wallet", "account" })
        {
            var tool = frame.Q<Button>("header-" + path);
            Assert.GreaterOrEqual(tool.layout.width, P11Design.Target);
            Assert.GreaterOrEqual(tool.layout.height, P11Design.Target);
            Assert.LessOrEqual(tool.worldBound.xMax, frame.worldBound.xMax);
            Submit(tool);
            Assert.AreEqual("/" + path, route);
        }
    }

    [UnityTest]
    public IEnumerator OneMarkerFollowsTheOpenPageThroughFastChangesAndKeyboardFocus()
    {
        var frame = MountFrame();
        root.RemoveFromClassList("reduced-motion");
        var dock = frame.Q(className: "dock");
        var rail = frame.Q(className: "rail");
        yield return null;
        Tick();

        void Check(VisualElement menu, string name)
        {
            var active = menu.Q<Button>(name);
            var markers = menu.Query(className: "nav-marker").ToList();
            Assert.AreEqual(1, markers.Count);
            Assert.AreSame(active, markers[0].parent);
            Assert.AreEqual(PickingMode.Ignore, markers[0].pickingMode);
            foreach (var item in menu.Query<Button>(className: "nav-item").ToList())
            {
                Assert.AreEqual(item == active, item.ClassListContains("on"), item.name);
                Assert.AreEqual(item == active, item.resolvedStyle.backgroundColor.a > 0, item.name);
            }
        }

        foreach (var width in new[] { 320, 1041, 1040 })
        {
            frame.style.width = width;
            Tick();
            var menu = width > 1040 ? rail : dock;
            string prefix = width > 1040 ? "rail-" : "dock-";
            foreach (string path in new[] { "leagues", "clubs", "watch", "invitations", "squad", "matches", "market", "clubs" })
            {
                var page = new Label(path);
                frame.SetPage(AppFrame.IndexOf(path), page);
                Tick();
                Assert.AreSame(page, frame.Q(className: "content")[0]);
                bool grouped = path == "watch" || path == "invitations";
                Check(menu, prefix + (grouped ? "matches" : path));
            }
            var leagues = menu.Q<Button>(prefix + "leagues");
            Submit(leagues);
            Submit(menu.Q<Button>(prefix + "clubs"));
            leagues.Focus();
            Tick();
            Assert.AreEqual(DisplayStyle.Flex, leagues.Q(className: "nav-focus").resolvedStyle.display);
            Check(menu, prefix + "clubs");
        }
    }

    [UnityTest]
    public IEnumerator ResizingFromDockToRailAndBackKeepsTheCurrentSection()
    {
        var frame = MountFrame();
        yield return null;
        var dock = frame.Q<Button>("dock-squad");
        Submit(dock);
        dock.Focus();
        frame.style.flexGrow = frame.style.flexShrink = 0;
        frame.style.flexBasis = StyleKeyword.Auto;
        frame.style.height = 512;
        frame.style.width = 1041;
        yield return null;
        Tick();
        var squad = frame.Q<Button>("rail-squad");
        Assert.AreSame(squad, root.focusController.focusedElement);
        Assert.IsTrue(squad.ClassListContains("on"));
        var rail = frame.Q<ScrollView>(className: "rail");
        var buttons = rail.Query<Button>(className: "nav-item").ToList();
        Assert.AreEqual(5, buttons.Count);
        foreach (var item in buttons)
        {
            Assert.GreaterOrEqual(item.layout.height, P11Design.Target);
            Assert.LessOrEqual(item.worldBound.yMax, rail.worldBound.yMax);
            Submit(item);
            Assert.AreEqual(item.tooltip, frame.Section);
        }
        buttons.Last().Focus();
        frame.style.width = 1040;
        yield return null;
        Tick();
        var market = frame.Q<Button>("dock-market");
        Assert.AreSame(market, root.focusController.focusedElement);
        Assert.IsTrue(market.ClassListContains("on"));
        Assert.AreEqual("Market", frame.Section);
    }

    [UnityTest]
    public IEnumerator NotificationsKeepLinksOnReadAndExposeTheEmptyStateAfterClear()
    {
        var saved = Notices.All.ToArray();
        try
        {
            Notices.Clear();
            for (int i = 0; i < 31; i++) Notices.Add("Invited to play a friendly", "/invitations");
            string opened = null;
            var frame = MountFrame(link => opened = link);
            yield return null;
            var bell = frame.Q<Button>(className: "bell");
            Assert.AreEqual("31", bell.Q<Label>(className: "bell-unread").text);
            Submit(bell);
            yield return null;
            var rows = AppDialog.Host.Query<Button>(className: "bell-item").ToList();
            Assert.AreEqual(30, rows.Count, $"host={AppDialog.Host.childCount}, badge={Notices.All.Count()}, focused={root.focusController.focusedElement}, width={frame.layout.width}");
            rows[0].Focus();
            Notices.ReadAll();
            Assert.AreSame(rows[0], root.focusController.focusedElement);
            Assert.IsFalse(rows[0].ClassListContains("unread"));
            Submit(rows[0]);
            Assert.AreEqual("/invitations", opened);
            Assert.AreSame(bell, root.focusController.focusedElement);
            Assert.Zero(AppDialog.Host.childCount);
            yield return null;
            Tick();
            Submit(bell);
            Assert.AreEqual(1, AppDialog.Host.childCount);
            yield return null;
            Tick();
            Submit(AppDialog.Host.Q<Button>(className: "button-outline"));
            yield return null;
            Assert.IsEmpty(Notices.All);
            Tick();
            Assert.IsNotNull(AppDialog.Host.Q(className: "bell-empty"), $"sheets={AppDialog.Host.childCount}, rows={AppDialog.Host.Query(className: "bell-item").ToList().Count}, badge={bell.Q<Label>(className: "bell-unread").text}");
            frame.CloseSheet();
            Assert.AreSame(bell, root.focusController.focusedElement);
        }
        finally
        {
            Notices.All.Clear();
            Notices.All.AddRange(saved);
        }
    }

    [UnityTest]
    public IEnumerator ShortWatchScrollsFiltersWithoutReplacingTheSearch()
    {
        var frame = MountFrame();
        var watch = new WatchPage(new ListApi(), _ => { });
        frame.SetPage(0, watch);
        yield return null;
        var search = watch.Q<TextField>();
        var list = watch.Q<ScrollView>();
        Assert.IsTrue(list.contentContainer.Contains(search));
        search.value = "Atlas";
        search.Focus();
        frame.style.flexBasis = 680;
        frame.style.flexShrink = 0;
        yield return null;
        Assert.IsFalse(list.contentContainer.Contains(search));
        Assert.AreSame(search, watch.Q<TextField>());
        Assert.AreEqual("Atlas", search.value);
        Assert.AreSame(search, root.focusController.focusedElement);
    }

    [UnityTest]
    public IEnumerator FormKeepsKeyboardFocusAndReturnsItOnClose()
    {
        root.RemoveFromClassList("phone");
        var opener = AddDialogHost();
        yield return null;
        opener.Focus();
        var field = Kit.Field("Club name", "Rivermere");
        FormDialog.Show("Edit", new[] { field }, "Save", () => Task.FromResult<object>(null), null);
        yield return null;
        Assert.AreSame(field, root.focusController.focusedElement);
        opener.Focus();
        yield return null;
        Assert.AreSame(field, root.focusController.focusedElement, "Background cannot retain focus");
        var close = AppDialog.Host.Q<Button>(className: "dialog-close");
        var save = AppDialog.Host.Q<Button>(className: "button");
        save.Focus();
        using (var next = NavigationMoveEvent.GetPooled(NavigationMoveEvent.Direction.Next, EventModifiers.None))
            save.SendEvent(next);
        Assert.AreSame(close, root.focusController.focusedElement);
        using (var prev = NavigationMoveEvent.GetPooled(NavigationMoveEvent.Direction.Previous, EventModifiers.None))
            close.SendEvent(prev);
        Assert.AreSame(save, root.focusController.focusedElement);
        Submit(close);
        yield return null;
        Assert.AreSame(opener, root.focusController.focusedElement);
    }

    [UnityTest]
    public IEnumerator ShrinkingPageRevealsTheAlreadyFocusedInput()
    {
        var page = Kit.Page();
        page.style.height = 420;
        page.style.flexGrow = 0;
        var field = Kit.Field("Tokens", "1000");
        page.Add(new VisualElement { style = { height = 260, flexShrink = 0 } });
        page.Add(field);
        root.Add(page);
        yield return null;
        field.Focus();
        yield return null;
        var focused = page.focusController.focusedElement;
        Assert.IsNotNull(focused);
        Assert.LessOrEqual(field.worldBound.yMax, page.contentViewport.worldBound.yMax + 1);
        page.style.height = 190;
        for (int i = 0; i < 5; i++) Tick();
        yield return null;
        Assert.LessOrEqual(page.contentViewport.layout.height, 190);
        Assert.AreSame(focused, page.focusController.focusedElement);
        Assert.Greater(page.scrollOffset.y, 0);
        Assert.GreaterOrEqual(field.worldBound.yMin, page.contentViewport.worldBound.yMin - 1);
        Assert.LessOrEqual(field.worldBound.yMax, page.contentViewport.worldBound.yMax + 1);
        Assert.AreEqual("1000", field.value);
    }

    [UnityTest]
    public IEnumerator ShortDialogScrollsTheWholeFocusedFieldIntoView()
    {
        AddDialogHost();
        var fields = Enumerable.Range(1, 6).Select(i => Kit.Field("Field " + i)).ToArray();
        FormDialog.Show("Edit", fields, "Save", () => Task.FromResult<object>(null), null);
        yield return null;
        var body = AppDialog.Host.Q<ScrollView>(className: "dialog-body");
        var viewport = body.contentViewport;
        Assert.Greater(fields.Last().worldBound.yMax, viewport.worldBound.yMax);
        fields.Last().Focus();
        yield return null;
        yield return null;
        Assert.LessOrEqual(fields.Last().worldBound.yMax, viewport.worldBound.yMax);
        fields.First().Focus();
        yield return null;
        yield return null;
        Assert.GreaterOrEqual(fields.First().worldBound.yMin, viewport.worldBound.yMin);
    }

    [UnityTest]
    public IEnumerator ConfirmationsRejectDuplicatesAndDefaultToNo()
    {
        var opener = AddDialogHost();
        yield return null;
        opener.Focus();
        var original = ConfirmDialog.Ask("Continue?", "Test");
        var second = ConfirmDialog.Ask("Continue?", "Test");
        yield return null;
        Assert.IsTrue(second.IsCompleted);
        Assert.IsFalse(second.Result);
        Assert.IsFalse(original.IsCompleted);
        Assert.AreEqual(1, AppDialog.Host.childCount);
        var no = AppDialog.Host.Q<Button>(className: "button-outline");
        Assert.AreSame(no, root.focusController.focusedElement);
        using (var submit = NavigationSubmitEvent.GetPooled()) no.SendEvent(submit);
        Assert.IsTrue(original.IsCompleted);
        Assert.IsFalse(original.Result);
        Assert.AreSame(opener, root.focusController.focusedElement);
    }

    [UnityTest]
    public IEnumerator RepeatedSubmitOnCancelNeverStacksPaymentConfirmations()
    {
        var opener = AddDialogHost();
        yield return null;
        opener.Focus();
        using var http = new HttpClient(new LocalWallet());
        var api = new P11Rest(http, "https://offline.invalid", null);
        var payment = new Payment(api, new[] { ("Test", 100L) });
        var dialog = PaymentDialog.Show("Test", null, payment,
            () => throw new System.InvalidOperationException("No payment expected"), null);
        yield return null;
        var cancel = dialog.Q<Button>(className: "button-outline");
        var pay = dialog.Q<Button>(className: "button");
        yield return Until(() => pay.enabledSelf);
        Submit(cancel);
        yield return null;
        Assert.AreEqual(1, AppDialog.Host.Query<ConfirmDialog>().ToList().Count);
        Assert.AreEqual("No Tokens are spent.", AppDialog.Host.Q<ConfirmDialog>().Q<Label>(className: "muted").text);
        var no = AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button-outline");
        Assert.AreSame(no, root.focusController.focusedElement);
        using (var repeat = NavigationSubmitEvent.GetPooled()) no.SendEvent(repeat);
        yield return null;
        Assert.AreEqual(1, AppDialog.Host.childCount);
        Assert.AreSame(cancel, root.focusController.focusedElement);
        Submit(pay);
        yield return null;
        Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button-outline"));
        yield return null;
        Assert.AreSame(pay, root.focusController.focusedElement);
        Submit(cancel);
        yield return null;
        Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button"));
        yield return null;
        Assert.AreEqual(0, AppDialog.Host.childCount);
        Assert.AreSame(opener, root.focusController.focusedElement);
    }

    [UnityTest]
    public IEnumerator TextSelectionUsesTheSharedTealInBothLayouts()
    {
        var field = Kit.Field("Club name", "Rivermere");
        root.Add(field);
        var property = new CustomStyleProperty<Color>("--unity-selection-color");
        foreach (bool phone in new[] { true, false })
        {
            root.EnableInClassList("phone", phone);
            yield return null;
            var input = field.Q(className: "unity-base-text-field__input");
            Assert.IsTrue(input.customStyle.TryGetValue(property, out var selection));
            Assert.Greater(selection.g, selection.r);
            Assert.AreEqual(selection.g, selection.b, .03f);
            Assert.That(selection.a, Is.InRange(.25f, .35f));
        }
    }

    sealed class ListApi : IWatchApi
    {
        public readonly WatchList Matches = new WatchList();

        public System.Threading.Tasks.Task<WatchList> List(string query, string kind, bool mine) =>
            System.Threading.Tasks.Task.FromResult(Matches);
    }

    [UnityTest]
    public IEnumerator WatchKeepsThePagerAndMovesFocusWhenItDisappears()
    {
        var api = new ListApi();
        for (int i = 0; i < 10; i++)
            api.Matches.Live.Add(new WatchItem { State = "live", HomeName = "Atlas", AwayName = "Rivermere" });
        var watch = new WatchPage(api, _ => { });
        root.Add(watch);
        yield return null;
        var section = watch.Q(className: "part");
        var next = section.Q(className: "pager").Query<Button>().Last();
        next.Focus();
        Assert.AreSame(next, root.focusController.focusedElement);
        // Changing the available width triggers the same redraw as the periodic list refresh.
        watch.style.width = 318;
        yield return null;
        Assert.AreSame(next, root.focusController.focusedElement);
        api.Matches.Live.Clear();
        watch.style.width = 320;
        yield return null;
        Assert.AreSame(section.Q(className: "part-title"), root.focusController.focusedElement);
    }

    [UnityTest]
    public IEnumerator SignInFitsShortPhonesAndScrollsWhenHeightIsReduced()
    {
        var entry = new SignInPage(null, P11App.DefaultServer);
        var viewport = new VisualElement { style = { height = 480 } };
        root.Add(viewport);
        viewport.Add(entry);
        yield return null;
        for (int i = 0; i < 4; i++) Tick();
        var submit = entry.Query<Button>().ToList().First(b => b.text == "Sign in");
        Assert.That(submit.worldBound.yMax, Is.LessThanOrEqualTo(480f));
        Assert.That(submit.worldBound.height, Is.GreaterThanOrEqualTo(48f));
        viewport.style.height = 286;
        yield return null;
        var scroll = entry.Q<ScrollView>();
        for (int i = 0; i < 4; i++) Tick();
        Assert.Greater(scroll.verticalScroller.highValue, 0f);
        scroll.ScrollTo(submit);
        Tick();
        Assert.LessOrEqual(submit.worldBound.yMax, scroll.contentViewport.worldBound.yMax + 1);
    }

    [UnityTest]
    public IEnumerator WatchKeepsMatchFocusWhenLiveOrderChanges()
    {
        var api = new ListApi();
        var atlas = new WatchItem { MatchId = "atlas", HomeName = "Atlas", State = "live" };
        api.Matches.Live.Add(atlas);
        api.Matches.Live.Add(new WatchItem { MatchId = "city", HomeName = "City", State = "live" });
        WatchItem opened = null;
        var watch = new WatchPage(api, item => opened = item);
        root.Add(watch);
        yield return null;
        var card = watch.Q<Button>(className: "fixture");
        card.Focus();
        watch.style.width = 318;
        yield return null;
        Assert.AreSame(card, watch.Q<Button>(className: "fixture"));
        api.Matches.Live.Reverse();
        watch.style.width = 320;
        yield return null;
        Assert.AreSame(card, root.focusController.focusedElement);
        Submit(card);
        Assert.AreSame(atlas, opened);
    }

    [UnityTest]
    public IEnumerator ChangingFormationKeepsPitchAndControlsInPlace()
    {
        var formations = new[] { "4-4-2", "4-2-3-1", "3-5-2", "4-1-4-1", "4-3-3", "5-3-2", "3-4-3", "5-4-1" };
        var config = Newtonsoft.Json.Linq.JObject.Parse("{'options':{'formation':[]},'formation_slots':{}}");
        var team = new Rest.TeamOut { Tactics = Newtonsoft.Json.Linq.JObject.Parse("{'formation_id':'4-4-2'}") };
        foreach (var formation in formations)
        {
            ((Newtonsoft.Json.Linq.JArray)config["options"]["formation"]).Add(
                new Newtonsoft.Json.Linq.JObject { ["id"] = formation, ["name"] = formation });
            config["formation_slots"][formation] = new Newtonsoft.Json.Linq.JArray(Enumerable.Range(1, 11)
                .Select(i => new Newtonsoft.Json.Linq.JObject { ["slot"] = i, ["role_id"] = i == 1 ? "goalkeeper" : "striker" }));
        }
        var editor = new TacticsEditor(null, team, new List<Rest.PlayerOut>(), config, null);
        root.Add(editor);
        yield return null;
        foreach (int width in new[] { 320, 1050, 720 })
        {
            editor.style.width = width;
            Tick();
            Tick();
            var scroll = editor.Q<ScrollView>();
            scroll.scrollOffset = new Vector2(0, 32);
            Tick();
            var board = editor.Q(className: "formation-board");
            var bounds = board.worldBound;
            var settingsBounds = editor.Q(className: "tactic-settings").worldBound;
            foreach (var formation in formations.Append("4-4-2"))
            {
                editor.Q<DropdownField>(className: "tactic").value = formation;
                Tick();
                Tick();
                Assert.AreEqual(bounds, board.worldBound, $"{width} {formation}");
                Assert.AreEqual(settingsBounds, editor.Q(className: "tactic-settings").worldBound);
                Assert.AreSame(board, editor.Q(className: "formation-board"));
                var rows = board.Query(className: "formation-line").ToList();
                CollectionAssert.AreEqual(formation.Split('-').Select(int.Parse).Reverse().Append(1), rows.Select(r => r.childCount));
                foreach (var pick in board.Query<LineupSlot>(className: "position-pick").ToList())
                {
                    Assert.GreaterOrEqual(pick.worldBound.width, 48);
                    Assert.GreaterOrEqual(pick.worldBound.height, 48);
                    Assert.LessOrEqual(pick.Q(className: "position-score").worldBound.yMax, pick.worldBound.yMax);
                    Assert.GreaterOrEqual(pick.worldBound.yMin, bounds.yMin);
                    Assert.LessOrEqual(pick.worldBound.yMax, bounds.yMax);
                }
            }
        }
    }

    [UnityTest]
    public IEnumerator TacticsFiveAcrossHaveSeparateTargetsAndNamesakeChoices()
    {
        var slots = new Newtonsoft.Json.Linq.JArray();
        for (int i = 1; i <= 11; i++)
            slots.Add(new Newtonsoft.Json.Linq.JObject { ["slot"] = i, ["role_id"] = i == 1 ? "goalkeeper" : "striker" });
        var config = Newtonsoft.Json.Linq.JObject.Parse("{'formation_slots':{}}");
        config["formation_slots"]["5-3-2"] = slots;
        var team = new Rest.TeamOut { Tactics = Newtonsoft.Json.Linq.JObject.Parse("{'formation_id':'5-3-2'}") };
        var players = new List<Rest.PlayerOut>();
        for (int i = 1; i <= 2; i++)
            players.Add(new Rest.PlayerOut { Id = i.ToString(), FirstName = "Alex", LastName = "Smith", RoleId = "striker", ShirtNumber = i });
        var editor = new TacticsEditor(null, team, players, config, null);
        root.Add(editor);
        yield return null;
        Tick();
        var picks = editor.Query<LineupSlot>(className: "position-pick").ToList();
        Assert.AreEqual(11, picks.Count);
        Assert.AreEqual(5, picks.Max(p => p.parent.childCount));
        foreach (var pick in picks)
        {
            Assert.GreaterOrEqual(pick.worldBound.width, 48);
            Assert.GreaterOrEqual(pick.worldBound.height, 48);
            Assert.LessOrEqual(pick.worldBound.xMax, 320);
        }
        AddDialogHost();
        Submit(picks[0]);
        Assert.AreNotEqual(root.Q<Button>("pick-1").tooltip, root.Q<Button>("pick-2").tooltip);
        Submit(root.Q<Button>("pick-2"));
        Assert.AreEqual("2", picks[0].Q<Label>(className: "kit-number").text);
    }

    [UnityTest]
    public IEnumerator AbilityRadarResizesWithoutClippingItsCategoryNames()
    {
        var axes = Enumerable.Range(1, 25).Select(n => ("Axis " + n, n * 4, Color.cyan)).ToList();
        var chart = new AbilityRadar(axes, 470, new List<string> { "Technical", "Mental", "Physical", "Goalkeeping" });
        root.Add(chart);
        yield return null;
        Tick();
        float start = chart.layout.height;
        chart.style.width = 260;
        yield return null;
        Tick();
        Assert.Less(chart.layout.height, start);
        var labels = chart.Query<Label>(className: "radar-key").ToList();
        Assert.AreEqual(4, labels.Count);
        foreach (var label in labels)
        {
            float needed = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
            Assert.LessOrEqual(needed, label.contentRect.width + 1, label.text);
        }
    }

    [TestCase("#000000")]
    [TestCase("#010721")]
    [TestCase("#1564F3")]
    [TestCase("#FF1F22")]
    [TestCase("#FFEE77")]
    [TestCase("#FFFFFF")]
    public void KitInkHasContrastOnLightestPanel(string hex)
    {
        float L(Color c) => Vector3.Dot(new Vector3(c.linear.r, c.linear.g, c.linear.b), new Vector3(.2126f, .7152f, .0722f));
        var shirt = MatchStyle.Shirt(hex, true);
        var ink = MatchStyle.Readable(shirt);
        var backing = MatchStyle.Shirt("#30364A", true);
        Assert.GreaterOrEqual((L(ink) + .05f) / (L(backing) + .05f), 4.5f);
        var stripe = new VisualElement();
        MatchStyle.Stripe(stripe, shirt);
        Assert.AreEqual(shirt, stripe.style.backgroundColor.value);
    }

    [TestCase("Andrés de la Cruz", "de la Cruz")]
    [TestCase("Lucas van den Berg", "van den Berg")]
    [TestCase("Kim", "Kim")]
    public void ScorerKeepsSurnameParticles(string full, string surname) =>
        Assert.AreEqual(surname, MatchStyle.Scorer(full));

    [Test]
    public void ReplayStatisticsReplaceMissingOrStaleRowsImmediately()
    {
        var overlay = new ViewerOverlay(() => null);
        var inspected = ViewerContext.Inspected;
        try
        {
            overlay.Open(new MatchInfo { MatchId = "one", HomeName = "Home FC", AwayName = "Away FC" }, true);
            overlay.ToggleStatistics();
            var render = typeof(ViewerOverlay).GetMethod("RenderStatistics", BindingFlags.NonPublic | BindingFlags.Instance);
            var frame = new MatchFrame { HomeStats = new SideStats(), AwayStats = new SideStats() };
            Assert.IsNotNull(overlay.Q(className: "stats-empty"));
            render.Invoke(overlay, new object[] { frame });
            Assert.IsNotNull(overlay.Q(className: "stats-row"), "Zero totals are real statistics");
            Assert.IsNull(overlay.Q(className: "stats-empty"));
            frame.HomeStats = null;
            render.Invoke(overlay, new object[] { frame });
            Assert.IsNull(overlay.Q(className: "stats-row"));
            StringAssert.Contains("unavailable", overlay.Q<Label>(className: "stats-empty").text);
            Assert.AreEqual("Home FC", overlay.Q<Label>(className: "stats-name").text);
            frame.HomeStats = new SideStats();
            render.Invoke(overlay, new object[] { frame });
            Assert.IsNotNull(overlay.Q(className: "stats-row"));
        }
        finally { ViewerContext.Inspected = inspected; }
    }

    [Test]
    public void ScoreboardUsesTheStadiumKitAndPreservesOpenPanelsOnMetadataRefresh()
    {
        var match = new MatchInfo { MatchId = "one", HomeShirt = "#010203", AwayShirt = "020304", AwayTrim = "FFDD22" };
        var kits = MatchStyle.Kits(match);
        Assert.AreEqual("FFDD22", ColorUtility.ToHtmlStringRGB(kits.away));
        var overlay = new ViewerOverlay(() => null);
        var inspected = ViewerContext.Inspected;
        try
        {
            overlay.Open(match, true);
            overlay.ToggleStatistics();
            overlay.ToggleEvents();
            overlay.Open(match, true);
            Assert.AreEqual(DisplayStyle.Flex, overlay.Q(className: "stats-panel").style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, overlay.Q(className: "events-panel").style.display.value);
            overlay.Open(new MatchInfo { MatchId = "two" }, false);
            Assert.AreEqual(DisplayStyle.None, overlay.Q(className: "stats-panel").style.display.value);
            Assert.AreEqual(DisplayStyle.None, overlay.Q(className: "events-panel").style.display.value);
        }
        finally { ViewerContext.Inspected = inspected; }
    }

    [TestCase("#787878")]
    [TestCase("#011133")]
    [TestCase("#FEFF00")]
    public void ShirtNumbersKeepContrastOnCustomKits(string hex)
    {
        var kit = new Newtonsoft.Json.Linq.JObject { ["primary"] = hex };
        var shirt = TeamArt.Palette(kit).shirt;
        Assert.AreEqual(hex.Substring(1), ColorUtility.ToHtmlStringRGB(shirt));
        var (ink, field) = TeamArt.Lettering(shirt);
        float a = MatchStyle.Luminance(ink) + .05f, b = MatchStyle.Luminance(field) + .05f;
        Assert.GreaterOrEqual(Mathf.Max(a,b) / Mathf.Min(a,b), 6f);
        Assert.AreEqual("11", TeamArt.Jersey(kit, number: "11").Q<Label>().text);
    }

    [UnityTest]
    public IEnumerator ProfileKeepsAllAxesAndSwitchesToKeysAtPhoneWidth()
    {
        var axes = Enumerable.Range(1,25).Select(n => ("Skill " + n, n, Color.cyan)).ToList();
        var chart = new AbilityRadar(axes, 1000, new List<string> { "Technical", "Mental", "Physical", "Goalkeeping" });
        chart.style.width = 750;
        root.Add(chart);
        yield return null;
        Tick();
        var labels = chart.Query(className: "axis-label").ToList();
        Assert.AreEqual(25, labels.Count);
        Assert.IsTrue(labels.All(row => row.resolvedStyle.display == DisplayStyle.Flex));
        chart.style.width = 284;
        Tick();
        Assert.IsTrue(labels.All(row => row.resolvedStyle.display == DisplayStyle.None));
        Assert.AreEqual(4, chart.Query(className: "radar-key").ToList().Count(k => k.resolvedStyle.display == DisplayStyle.Flex));
    }

    [Test]
    public void TheSharedSportsArtworkLoadsOffline()
    {
        foreach (var name in new[] { "ClubCloth", "listing", "coin", "account", "home", "homeFront",
            "keeper", "youth", "youthFront", "frontBase", "backBase", "frontTrim", "backTrim" }
            .Concat(Enumerable.Range(0, 4).Select(n => "cup" + n))
            .Concat(Enumerable.Range(0, 12).Select(n => "drill" + n)))
            Assert.IsNotNull(Resources.Load<Texture2D>("P11/Art/" + name), name);
    }

    [UnityTest]
    public IEnumerator TacticsKeepsTheSameSaveControlInTheHeaderAcrossWidths()
    {
        var header = new VisualElement();
        var editor = new TacticsEditor(null, new Rest.TeamOut(), new List<Rest.PlayerOut>(),
            new Newtonsoft.Json.Linq.JObject(), null, saveSlot: header);
        root.Add(header);
        root.Add(editor);
        yield return null;
        Tick();
        var save = header.Q<Button>();
        Assert.IsNotNull(save);
        Assert.AreEqual("Save", save.text);
        Assert.GreaterOrEqual(save.layout.height, 48);
        editor.style.width = 1050;
        Tick();
        Tick();
        Assert.AreSame(save, header.Q<Button>());
        Assert.IsNull(editor.Q(className: "tactic-settings").Q<Button>(className: "action"));
        Assert.AreEqual(7, editor.Query<Button>(className: "help-button").ToList().Count);
        Assert.AreEqual(7, editor.Query(className: "tactic-row").ToList().Count);
        editor.style.width = 288;
        Tick();
        Tick();
        Assert.AreSame(save, header.Q<Button>());
        Assert.AreEqual(1, header.childCount);
    }

    sealed class DrillConfig : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual("/api/v1/config/drills", request.RequestUri.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(@"{""purposes"":[
                    {""id"":""pass"",""name"":""Passing"",""objective"":""30 passes""},
                    {""id"":""shoot"",""name"":""Shooting"",""objective"":""5 goals""},
                    {""id"":""mark"",""name"":""Marking"",""objective"":""Win the ball""},
                    {""id"":""cross"",""name"":""Crossing and finishing"",""objective"":""5 goals from 15 crosses""}]}")
            });
        }
    }

    [UnityTest]
    public IEnumerator DrillRetainsSelectionAndFullWidthPlayerTargetsAcrossLayouts()
    {
        using var http = new HttpClient(new DrillConfig());
        var drill = new DrillPanel(new P11Rest(http, "https://offline.invalid", null), "team",
            new List<Rest.PlayerOut>
            {
                new Rest.PlayerOut { Id = "1", FirstName = "Ana", LastName = "Van Leeuwen", RoleId = "goalkeeper", Condition = "700000000" },
                new Rest.PlayerOut { Id = "2", FirstName = "Sam", LastName = "De Vries", RoleId = "winger", Condition = "50000000" }
            });
        root.Add(drill);
        float timeout = Time.realtimeSinceStartup + 3;
        while (drill.Q<Button>(className: "choice") == null && drill.Q(className: "failed") == null &&
            Time.realtimeSinceStartup < timeout) yield return null;
        Assert.AreEqual(4, drill.Query<Button>(className: "choice").ToList().Count, drill.Q<Label>()?.text);
        Tick();
        var run = drill.Q(className: "run-footer").Q<Button>();
        var players = drill.Query<Toggle>(className: "choice-box").ToList();
        Assert.AreEqual(2, players.Count);
        Assert.IsTrue(players[0].value);
        Assert.IsFalse(players[1].value);
        Assert.IsFalse(run.enabledSelf);
        Submit(drill.Q<Button>(className: "choice"));
        Assert.IsTrue(run.enabledSelf);
        foreach (int width in new[] { 296, 571, 296 })
        {
            drill.style.width = width;
            yield return null;
            Tick();
            Assert.AreEqual(width >= 530, drill.Q(className: "split-view").ClassListContains("across"));
            Assert.GreaterOrEqual(players[0].layout.height, P11Design.Target);
            Assert.GreaterOrEqual(players[0].layout.width, 240);
            Assert.AreEqual("70%", players[0].Q<Label>(className: "numeric").text);
            Assert.IsTrue(run.enabledSelf);
        }
        players[0].value = false;
        Assert.IsFalse(run.enabledSelf);
        Assert.IsFalse(players[1].enabledInHierarchy);
        players[1].value = true;
        Assert.IsFalse(players[1].value);
        Assert.IsFalse(run.enabledSelf);
        players[0].value = true;
        Assert.IsTrue(run.enabledSelf);
    }

    [UnityTest]
    public IEnumerator WrappedDrillPurposeKeepsTheFocusedObjectiveAboveTheFooter()
    {
        using var http = new HttpClient(new DrillConfig());
        var drill = new DrillPanel(new P11Rest(http, "https://offline.invalid", null), "team",
            new List<Rest.PlayerOut> { new Rest.PlayerOut { Id = "1", FirstName = "Ana", LastName = "Van Leeuwen", RoleId = "winger", Condition = "700000000" } });
        root.AddToClassList("small");
        root.AddToClassList("shallow");
        drill.style.flexGrow = 0;
        drill.style.width = 296;
        drill.style.height = 267;
        root.Add(drill);
        float timeout = Time.realtimeSinceStartup + 3;
        while (drill.Q<Button>(className: "choice") == null && drill.Q(className: "failed") == null &&
            Time.realtimeSinceStartup < timeout) yield return null;
        Assert.AreEqual(4, drill.Query<Button>(className: "choice").ToList().Count, drill.Q<Label>()?.text);
        yield return null;
        Tick();
        var last = drill.Query<Button>(className: "choice").ToList().Last();
        var scroll = drill.Q<ScrollView>();
        var footer = drill.Q(className: "run-footer");
        float initial = footer.layout.height;
        scroll.ScrollTo(last);
        Tick();
        Submit(last);
        yield return null;
        Tick();
        Assert.Greater(footer.layout.height, initial);
        Assert.AreSame(last, root.focusController.focusedElement);
        Assert.LessOrEqual(last.worldBound.yMax, footer.worldBound.yMin + 1);
    }

    [UnityTest]
    public IEnumerator FourWalletTiersStayInPairsWhenThreeWouldFit()
    {
        var ladder = SportsUI.Group("bonus-ladder");
        for (int i = 0; i < 4; i++) ladder.Add(SportsUI.Group("bonus-tier", Kit.Text("From €100", "muted")));
        SportsUI.Columns(ladder, 4, 69, gap: 4);
        root.Add(ladder);
        foreach (int width in new[] { 261, 330, 261 })
        {
            ladder.style.width = width;
            yield return null;
            Tick();
            Assert.AreEqual(ladder[0].layout.y, ladder[1].layout.y);
            Assert.AreEqual(ladder[2].layout.y, ladder[3].layout.y);
            Assert.AreEqual(width == 330, ladder[0].layout.y == ladder[2].layout.y);
        }
    }

    [Test]
    public void NarrowClubKeepsTheCrestProportionalAndTheFullNameVisible()
    {
        var banner = ClubsPage.Banner(new Rest.ClubOut
        {
            Name = "Vereniging Noordelijke Sportvrienden 1926", City = "Sankt Johann im Pongau", Country = "nl"
        });
        banner.style.width = 294;
        root.Add(banner);
        for (int i = 0; i < 5; i++) Tick();
        var art = banner.Q(className: "cloth");
        var name = banner.Q<Label>(className: "page-title");
        Assert.AreEqual(443f / 337, art.layout.width / art.layout.height, .04f);
        Assert.LessOrEqual(art.worldBound.xMax, name.worldBound.xMin + 1);
        Assert.GreaterOrEqual(name.layout.width, 190);
        Assert.Greater(name.layout.height, 40);
        Assert.IsFalse(name.isElided);
        Assert.LessOrEqual(name.worldBound.yMax, banner.Q(className: "club-place").worldBound.yMin);

        root.AddToClassList("side-dock");
        banner.style.width = 458;
        banner.style.minHeight = 154;
        for (int i = 0; i < 5; i++) Tick();
        Assert.LessOrEqual(art.worldBound.xMax, name.worldBound.xMin + 1);
        Assert.AreEqual(443f / 337, art.layout.width / art.layout.height, .04f);
    }

    [Test]
    public void NarrowWalletKeepsTenDigitBalancesOnOneLine()
    {
        var data = new Rest.BalanceOut { Total = 9876543210L, Bought = 9876500000L, Earned = 43210 };
        var build = typeof(WalletPage).GetMethod("Balance", BindingFlags.NonPublic | BindingFlags.Static);
        var page = SportsUI.Group("wallet-page");
        page.style.width = 296;
        root.Add(page);
        foreach (bool wallet in new[] { true, false })
            page.Add((VisualElement)build.Invoke(null, new object[] { "Sportvrienden 1926", data, wallet }));
        for (int i = 0; i < 5; i++) Tick();
        var totals = page.Query<Label>(className: "token-value").ToList();
        var amounts = page.Query<Label>(className: "metric-value").ToList();
        Assert.AreEqual(2, totals.Count);
        Assert.AreEqual(4, amounts.Count);
        foreach (var label in totals.Concat(amounts))
        {
            Assert.IsFalse(label.isElided);
            Assert.Greater(label.layout.height, 0);
            Assert.Less(label.layout.height, 1.6f * label.resolvedStyle.fontSize);
            Assert.LessOrEqual(label.worldBound.xMax, page.worldBound.xMax);
        }
    }

    [UnityTest]
    public IEnumerator LongLiveNamesFitAboveTheWatchAction()
    {
        var api = new ListApi();
        api.Matches.Live.Add(new WatchItem { State = "live",
            HomeName = "Sportvereniging Amsterdam-Noord", AwayName = "Westborough Athletic United" });
        var watch = new WatchPage(api, _ => { });
        watch.style.width = 296;
        root.Add(watch);
        yield return null;
        for (int i = 0; i < 4; i++) Tick();
        var fixture = watch.Q(className: "featured");
        var names = fixture.Query<Label>(className: "fixture-name").ToList();
        Assert.AreEqual(2, names.Count);
        foreach (var name in names)
        {
            Assert.IsFalse(name.isElided);
            Assert.Greater(name.layout.height, 25);
            Assert.LessOrEqual(name.layout.height, name.parent.layout.height);
        }
        Assert.LessOrEqual(names[1].worldBound.yMax, fixture.Q(className: "fixture-action").worldBound.yMin);
    }

    sealed class LocalWallet : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"wallet\":{\"total\":20000,\"earned\":20000,\"bought\":0},\"clubs\":[]}")
            });
        }
    }

    [UnityTest]
    public IEnumerator ConfirmedPaymentLocksUntilFailureOrSuccess()
    {
        var notices = Notices.All.ToArray();
        using var http = new HttpClient(new LocalWallet());
        var api = new P11Rest(http, "https://offline.invalid", null);
        var opener = AddDialogHost();
        yield return null;
        opener.Focus();
        var field = Kit.Field("Club name", "Rivermere");
        var locked = Kit.Field("Home city", "Leeds");
        locked.SetEnabled(false);
        var gate = new TaskCompletionSource<object>();
        int started = 0, done = 0;
        var payment = new Payment(api, new[] { ("A Club", 7000L) });
        var dialog = PaymentDialog.Show("Create Club", new[] { field, locked }, payment,
            () => { started++; return gate.Task; }, api, () => done++);
        var pay = dialog.Q<Button>(className: "button");
        var cancel = dialog.Q<Button>(className: "button-outline");
        yield return Until(() => pay.enabledSelf);
        yield return null;
        var size = pay.layout.size;
        try
        {
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                Submit(pay);
                yield return null;
                Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button"));
                Assert.IsFalse(field.enabledInHierarchy);
                Assert.IsFalse(pay.enabledInHierarchy);
                Assert.IsFalse(cancel.enabledInHierarchy);
                double until = Time.realtimeSinceStartupAsDouble + 5;
                while (started < attempt && Time.realtimeSinceStartupAsDouble < until) yield return null;
                yield return null;
                Assert.AreEqual(attempt, started);
                Assert.AreEqual(size, pay.layout.size);
                Assert.IsTrue(dialog.Q<ScrollView>().enabledInHierarchy);
                Assert.IsTrue(pay.ClassListContains("working"));
                using (var repeat = NavigationSubmitEvent.GetPooled()) pay.SendEvent(repeat);
                using (var repeat = NavigationSubmitEvent.GetPooled()) cancel.SendEvent(repeat);
                yield return null;
                Assert.IsNull(AppDialog.Host.Q<ConfirmDialog>());
                Assert.AreEqual(attempt, started);
                Assert.AreEqual(0, done);
                if (attempt == 1)
                {
                    gate.SetException(new System.InvalidOperationException("Try again"));
                    yield return Until(() => pay.enabledSelf);
                    Assert.AreEqual("Try again", dialog.Q<Label>(className: "error").text);
                    Assert.IsTrue(pay.enabledInHierarchy && cancel.enabledInHierarchy && field.enabledInHierarchy);
                    Assert.IsFalse(locked.enabledInHierarchy);
                    Assert.AreEqual("Rivermere", field.value);
                    Assert.AreEqual("Create", pay.text); // (named by what it does: P11 todo 2.12)
                    gate = new TaskCompletionSource<object>();
                }
                else gate.SetResult(null);
            }
            yield return null;
            Assert.AreEqual(1, done);
            Assert.IsNull(dialog.panel);
            Assert.AreSame(opener, root.focusController.focusedElement);
        }
        finally
        {
            Notices.All.Clear();
            Notices.All.AddRange(notices);
        }
    }

    sealed class FriendlyApi : HttpMessageHandler
    {
        public readonly TaskCompletionSource<HttpResponseMessage> SecondTeam = new TaskCompletionSource<HttpResponseMessage>();
        public int Lookups, Transfers, Matches;
        public string Transfer, Match;
        public int Earned = 1000, Bought, Club, Reads;
        public bool Decline, MissingClub, FailedRefresh, LostTransferResponse;
        public TaskCompletionSource<HttpResponseMessage> Initial;

        public HttpResponseMessage Balances()
        {
            var clubs = MissingClub ? "[]" : $"[{{\"club_id\":\"a\",\"total\":{Club},\"earned\":{Club},\"bought\":0}},{{\"club_id\":\"b\",\"total\":0,\"earned\":0,\"bought\":0}}]";
            return CupApi.Reply($"{{\"wallet\":{{\"total\":{Earned + Bought},\"earned\":{Earned},\"bought\":{Bought}}},\"clubs\":{clubs}}}");
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            switch (req.RequestUri.AbsolutePath)
            {
                case "/api/v1/wallet":
                    if (Interlocked.Increment(ref Reads) == 1 && Initial != null) return await Initial.Task;
                    if (FailedRefresh && Matches > 0) return CupApi.Reply("{}", HttpStatusCode.ServiceUnavailable);
                    return Balances();
                case "/api/v1/prices":
                    return CupApi.Reply("{\"prices\":{\"extra_friendly\":60}}");
                case "/api/v1/club-finder":
                    return CupApi.Reply(@"[{""team_id"":""away"",""name"":""Athletic"",""city"":""Leeds""}]");
                case "/api/v1/teams/one/players":
                    return CupApi.Reply(@"[{""condition"":""750000000""}]");
                case "/api/v1/teams/two/players":
                    Interlocked.Increment(ref Lookups);
                    return await SecondTeam.Task;
                case "/api/v1/clubs": return CupApi.Reply(@"[{""id"":""a"",""name"":""Rivermere"",""teams"":[]}]");
                case "/api/v1/transfers":
                    Transfer = await req.Content.ReadAsStringAsync();
                    var move = Newtonsoft.Json.Linq.JObject.Parse(Transfer);
                    int earned = (int?)move["earned"] ?? 0, bought = (int?)move["bought"] ?? 0;
                    Earned -= earned;
                    Bought -= bought;
                    Club += earned + bought;
                    Interlocked.Increment(ref Transfers);
                    if (LostTransferResponse) return CupApi.Reply("{}", HttpStatusCode.ServiceUnavailable);
                    return Balances();
                case "/api/v1/friendlies":
                    Match = await req.Content.ReadAsStringAsync();
                    Interlocked.Increment(ref Matches);
                    if (Decline) return CupApi.Reply(@"{""error"":{""message"":""Friendly declined""}}", HttpStatusCode.Conflict);
                    return CupApi.Reply("{}");
                default: throw new System.InvalidOperationException(req.RequestUri.AbsolutePath);
            }
        }
    }

    PaymentDialog OpenFriendly(HttpClient client, bool bot)
    {
        AddDialogHost();
        var api = new P11Rest(client, "https://offline.invalid", null);
        var teams = new List<OwnTeam>
        {
            new OwnTeam { Id = "one", ClubId = "a", Name = "Rivermere", ClubName = "Rivermere" },
            new OwnTeam { Id = "two", ClubId = "b", Name = "Athletic", ClubName = "Athletic" }
        };
        if (bot) FriendlyDialogs.PlayBot(api, teams, null);
        else FriendlyDialogs.Invite(api, teams, null);
        return AppDialog.Host.Q<PaymentDialog>();
    }

    void RejectBeforePayment(PaymentDialog dialog, FriendlyApi fake, string message)
    {
        Submit(dialog.Q<Button>(className: "button"));
        Assert.IsNull(AppDialog.Host.Q<ConfirmDialog>());
        StringAssert.Contains(message, dialog.Q<Label>(className: "field-error").text);
        Assert.Zero(fake.Transfers);
        Assert.Zero(fake.Matches);
    }

    [UnityTest]
    public IEnumerator InviteValidatesOpponentAndKickoffBeforePayment()
    {
        var fake = new FriendlyApi();
        using var client = new HttpClient(fake);
        var dialog = OpenFriendly(client, false);
        yield return Until(() => dialog.Q<Button>(className: "button").enabledSelf);
        RejectBeforePayment(dialog, fake, "away Club");
        Submit(dialog.Q("away-club").Q<Button>());
        yield return Until(() => AppDialog.Host.Q(className: "finder-pick") != null);
        var pick = AppDialog.Host.Q(className: "finder-pick");
        using (var click = ClickEvent.GetPooled())
        {
            click.target = pick;
            pick.SendEvent(click);
        }
        yield return Until(() => dialog.Q("away-club").Q<Button>().text.Contains("Athletic"));
        var kickoff = dialog.Q<TextField>();
        foreach (var value in new[] { "", "wrong", "2000-01-01 10:00" })
        {
            kickoff.value = value;
            RejectBeforePayment(dialog, fake, "future");
        }
        dialog.Q<Toggle>().value = true;
        Assert.IsNull(dialog.Q(className: "field-error"));
        Submit(dialog.Q<Button>(className: "button"));
        yield return null;
        var confirm = AppDialog.Host.Q<ConfirmDialog>();
        Assert.IsNotNull(confirm);
        // Recheck the time on Yes, even when the form was valid on Pay.
        dialog.Q<Toggle>().value = false;
        Submit(confirm.Q<Button>(className: "button"));
        yield return Until(() => dialog.Q(className: "field-error") != null);
        Assert.Zero(fake.Transfers);
        Assert.Zero(fake.Matches);

        var notices = Notices.All.ToArray();
        try
        {
            dialog.Q<Toggle>().value = true;
            Assert.IsFalse(dialog.Q<Toggle>("friendly-jev").value, "off by default");
            dialog.Q<Toggle>("friendly-jev").value = true;
            Submit(dialog.Q<Button>(className: "button"));
            yield return null;
            Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button"));
            yield return Until(() => dialog.panel == null);
            Assert.AreEqual(1, fake.Transfers);
            Assert.AreEqual(1, fake.Matches);
            StringAssert.Contains(@"""opponent_team_id"":""away""", fake.Match);
            StringAssert.Contains(@"""asap"":true", fake.Match);
            StringAssert.Contains(@"""jev"":true", fake.Match);
        }
        finally
        {
            Notices.All.Clear();
            Notices.All.AddRange(notices);
        }
    }

    /// <summary>Records what is sent about a friendly, in order.</summary>
    sealed class SentApi : HttpMessageHandler
    {
        public readonly List<string> Sent = new List<string>();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            var body = Newtonsoft.Json.Linq.JObject.Parse(await req.Content.ReadAsStringAsync());
            Sent.Add($"{req.RequestUri.AbsolutePath.Split('/').Last()} {body["team_id"]} {body["on"]}".Trim());
            return CupApi.Reply("{}");
        }
    }

    [UnityTest]
    public IEnumerator EachSideSwitchesItsOwnJevAsItAcceptsAndInTheMatchSettings()
    {
        // P11 ADR-0470
        var fake = new SentApi();
        using var client = new HttpClient(fake);
        AddDialogHost();
        var api = new P11Rest(client, "https://offline.invalid", null);
        var notices = Notices.All.ToArray();
        VisualElement Row(P11.Protocol.Rest.MatchOut m, string side)
        {
            var row = new VisualElement();
            AppDialog.Host.Add(row);
            TeamPage.FriendlyActions(api, () => { }, row, m, side, null);
            return row;
        }
        Button Named(VisualElement at, string text) => at.Query<Button>().ToList().FirstOrDefault(b => b.text == text);
        P11.Protocol.Rest.MatchOut Friendly(string status, bool? home, bool? away) => new P11.Protocol.Rest.MatchOut
        {
            Id = "f1", Kind = "friendly", HomeTeamId = "h", AwayTeamId = "a", HomeName = "Home FC", AwayName = "Away FC",
            KickoffAt = "2030-01-01T12:00:00Z", Status = status, HomeJev = home, AwayJev = away,
        };
        try
        {
            Submit(Named(Row(Friendly("invited", null, false), "a"), "Accept"));
            yield return null;
            var dialog = AppDialog.Host.Q<FormDialog>();
            Assert.IsNotNull(dialog);
            Assert.IsEmpty(fake.Sent, "asked in the dialog first");
            dialog.Q<Toggle>("friendly-jev").value = true;
            Submit(Named(dialog, "Accept"));
            yield return Until(() => dialog.panel == null);
            CollectionAssert.AreEqual(new[] { "jev a True", "accept" }, fake.Sent);

            fake.Sent.Clear();
            Submit(Named(Row(Friendly("scheduled", true, null), "h"), "Match settings (external)"));
            yield return null;
            dialog = AppDialog.Host.Q<FormDialog>();
            Assert.IsTrue(dialog.Q<Toggle>("friendly-jev").value);
            dialog.Q<Toggle>("friendly-jev").value = false;
            Submit(Named(dialog, "Save"));
            yield return Until(() => dialog.panel == null);
            CollectionAssert.AreEqual(new[] { "jev h False" }, fake.Sent);

            Assert.IsNull(Named(Row(Friendly("live", true, null), "h"), "Match settings (external)"), "none once kicked off");
        }
        finally
        {
            Notices.All.Clear();
            Notices.All.AddRange(notices);
        }
    }

    [UnityTest]
    public IEnumerator BotValidatesBeforePaymentAndSettlesTheConfirmedRequestOnce()
    {
        var notices = Notices.All.ToArray();
        var fake = new FriendlyApi();
        using var client = new HttpClient(fake);
        var dialog = OpenFriendly(client, true);
        var field = dialog.Q<TextField>();
        try
        {
            yield return Until(() => field.value == "75" && dialog.Q<Button>(className: "button").enabledSelf);
            foreach (var value in new[] { "", "9", "101", "12.5", "bad", "7%5", "75%%" })
            {
                field.value = value;
                RejectBeforePayment(dialog, fake, "10 to 100");
            }
            field.value = "10%";
            Assert.IsNull(dialog.Q(className: "field-error"));
            Submit(dialog.Q<Button>(className: "button"));
            yield return null;
            var confirm = AppDialog.Host.Q<ConfirmDialog>();
            Assert.Zero(fake.Transfers);
            Submit(confirm.Q<Button>(className: "button"));
            yield return Until(() => !field.enabledInHierarchy);
            field.value = "100";
            dialog.Q<DropdownField>().index = 1;
            fake.SecondTeam.SetResult(CupApi.Reply("[]"));
            yield return Until(() => dialog.panel == null);
            Assert.AreEqual(1, fake.Transfers);
            Assert.AreEqual(1, fake.Matches);
            StringAssert.Contains(@"""club_id"":""a""", fake.Transfer);
            StringAssert.Contains(@"""earned"":60", fake.Transfer);
            StringAssert.Contains(@"""team_id"":""one""", fake.Match);
            StringAssert.Contains(@"""bot_condition"":""100000000""", fake.Match);
            StringAssert.Contains(@"""jev"":false", fake.Match);
        }
        finally
        {
            Notices.All.Clear();
            Notices.All.AddRange(notices);
        }
    }

    [UnityTest]
    public IEnumerator LateBotDefaultCannotReplaceANewerSelectionOrManualEdit(
        [Values(false, true)] bool manual)
    {
        var fake = new FriendlyApi();
        using var client = new HttpClient(fake);
        var dialog = OpenFriendly(client, true);
        var field = dialog.Q<TextField>();
        var selector = dialog.Q<DropdownField>();
        yield return Until(() => field.value == "75" && dialog.Q<Button>(className: "button").enabledSelf);
        selector.index = 1;
        yield return Until(() => fake.Lookups == 1);
        Assert.AreEqual("", field.value);
        if (manual) field.value = "82";
        else selector.index = 0;
        var expected = manual ? "82" : "75";
        yield return Until(() => field.value == expected);
        fake.SecondTeam.SetResult(CupApi.Reply(@"[{""condition"":""300000000""}]"));
        // Allow the worker response and the UI continuation to run.
        yield return new WaitForSecondsRealtime(.1f);
        Assert.AreEqual(expected, field.value);
    }

    [UnityTest]
    public IEnumerator FailedBotLookupLeavesNoPreviousValueAndAcceptsManualInput()
    {
        var fake = new FriendlyApi();
        using var client = new HttpClient(fake);
        var dialog = OpenFriendly(client, true);
        var field = dialog.Q<TextField>();
        yield return Until(() => field.value == "75" && dialog.Q<Button>(className: "button").enabledSelf);
        dialog.Q<DropdownField>().index = 1;
        fake.SecondTeam.SetResult(CupApi.Reply("{}", HttpStatusCode.ServiceUnavailable));
        yield return Until(() => dialog.Query<Label>().ToList().Any(l => l.text.Contains("Couldn’t load the mean")));
        Assert.AreEqual("", field.value);
        yield return Until(() => dialog.Q<Button>(className: "button").enabledSelf);
        RejectBeforePayment(dialog, fake, "10 to 100");
        field.value = "100";
        Submit(dialog.Q<Button>(className: "button"));
        yield return null;
        Assert.IsNotNull(AppDialog.Host.Q<ConfirmDialog>());
        Assert.Zero(fake.Transfers);
    }

    [UnityTest]
    public IEnumerator SmallPhoneShowsInvalidFieldWithItsMessageAfterScrolling()
    {
        var fake = new FriendlyApi();
        using var client = new HttpClient(fake);
        var dialog = OpenFriendly(client, true);
        dialog.style.paddingTop = 44;
        dialog.style.paddingBottom = 34;
        var field = dialog.Q<TextField>();
        yield return Until(() => field.value == "75" && dialog.Q<Button>(className: "button").enabledSelf);
        var body = dialog.Q<ScrollView>();
        body.scrollOffset = new Vector2(0, 1000);
        field.value = "9";
        yield return null;
        RejectBeforePayment(dialog, fake, "10 to 100");
        var error = dialog.Q<Label>(className: "field-error");
        yield return Until(() => error.worldBound.height > 0 &&
            field.worldBound.yMin >= body.contentViewport.worldBound.yMin - 1);
        Assert.GreaterOrEqual(error.worldBound.yMin, field.worldBound.yMax);
        Assert.LessOrEqual(error.worldBound.yMax, body.contentViewport.worldBound.yMax + 1);
        Assert.GreaterOrEqual(dialog.Q<Button>(className: "button").layout.height, P11Design.Target);
    }

    [TestCase("{}")]
    [TestCase(@"{""team"":null}")]
    [TestCase(@"{""team"":-1}")]
    [TestCase(@"{""team"":0.5}")]
    [TestCase(@"{""team"":""0""}")]
    [TestCase(@"{""team"":true}")]
    [TestCase(@"{""team"":9223372036854775808}")]
    public void MissingOrMalformedPricesNeverEnablePayment(string json)
    {
        var prices = new Rest.PricesOut { Prices = Newtonsoft.Json.Linq.JToken.Parse(json) };
        var price = Payment.PriceOf(prices, "team");
        Assert.IsNull(price);
        Assert.IsNull(Payment.Priced(null, "Team", price, "a"));
    }

    [UnityTest]
    public IEnumerator UnavailablePriceBlocksPayAndAllowsCancelUntilExplicitZero()
    {
        AddDialogHost();
        using var client = new HttpClient(new FriendlyApi());
        var api = new P11Rest(client, "https://offline.invalid", null);
        var dialog = PaymentDialog.Show("Sign", null, Payment.Priced(api, "Signing", null, "a"),
            () => Task.FromResult<object>(null), api);
        yield return null;
        var pay = dialog.Q<Button>(className: "button");
        foreach (long? missing in new long?[] { null, -1 })
        {
            dialog.Use(Payment.Priced(api, "Signing", missing, "b"));
            Assert.IsFalse(pay.enabledSelf);
            Assert.IsNull(dialog.Q<PaymentInvoice>());
            Assert.IsTrue(dialog.Query<Label>().ToList().Any(l => l.text.Contains("Price unavailable")));
            using var submit = NavigationSubmitEvent.GetPooled();
            pay.SendEvent(submit);
            Assert.IsNull(AppDialog.Host.Q<ConfirmDialog>());
        }
        Submit(dialog.Q<Button>(className: "button-outline"));
        yield return null;
        Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button-outline"));
        var prices = new Rest.PricesOut { Prices = Newtonsoft.Json.Linq.JToken.Parse(@"{""signing"":0}") };
        dialog.Use(Payment.Priced(api, "Signing", Payment.PriceOf(prices, "signing"), "b"));
        yield return Until(() => dialog.Q<Label>(className: "payment-balance") != null);
        Assert.IsTrue(pay.enabledSelf);
        Assert.AreEqual("0 Tokens", dialog.Q<Label>(className: "payment-total").text);
    }

    [UnityTest]
    public IEnumerator InsufficientFundsStayVisibleAndBlockPayOnSmallPhones()
    {
        root.AddToClassList("reduced-motion");
        var fake = new FriendlyApi { Earned = 15, Bought = 5, Club = 10 };
        using var http = new HttpClient(fake);
        var dialog = OpenFriendly(http, true);
        dialog.style.paddingTop = 44;
        dialog.style.paddingBottom = 34;
        var pay = dialog.Q<Button>(className: "button");
        var cancel = dialog.Q<Button>(className: "button-outline");
        var warning = dialog.Q<Label>(className: "payment-warning");
        yield return Until(() => warning.text.Contains("30 more Tokens") && warning.worldBound.height > 0);
        var body = dialog.Q<ScrollView>();
        var position = warning.worldBound;
        body.scrollOffset = new Vector2(0, 1000);
        yield return null;
        Assert.AreEqual(position, warning.worldBound);
        Assert.GreaterOrEqual(warning.worldBound.yMin, body.contentViewport.worldBound.yMax - 1);
        Assert.LessOrEqual(warning.worldBound.yMax, pay.worldBound.yMin);
        Assert.LessOrEqual(pay.worldBound.yMax, 480 - 34 + 1);
        Assert.IsTrue(cancel.enabledSelf);
        Assert.IsFalse(pay.enabledSelf);
        using (var e = NavigationSubmitEvent.GetPooled()) pay.SendEvent(e);
        Assert.IsNull(AppDialog.Host.Q<ConfirmDialog>());
        Assert.Zero(fake.Transfers);
        Assert.Zero(fake.Matches);
    }

    [UnityTest]
    public IEnumerator LateWalletCannotUnlockAnotherClub()
    {
        var first = new TaskCompletionSource<HttpResponseMessage>();
        var fake = new FriendlyApi { Initial = first, Earned = 0, Club = 60 };
        using var http = new HttpClient(fake);
        var dialog = OpenFriendly(http, true);
        var pay = dialog.Q<Button>(className: "button");
        yield return Until(() => fake.Reads == 1);
        Assert.IsFalse(pay.enabledSelf);
        dialog.Q<DropdownField>().index = 1;
        fake.SecondTeam.SetResult(CupApi.Reply("[]"));
        var warning = dialog.Q<Label>(className: "payment-warning");
        yield return Until(() => warning.text.Contains("60 more Tokens"));
        first.SetResult(fake.Balances());
        yield return new WaitForSecondsRealtime(.1f);
        Assert.IsFalse(pay.enabledSelf);
        Assert.AreEqual("0 Tokens", dialog.Q<Label>(className: "payment-balance").text);
        StringAssert.Contains("60 more Tokens", warning.text);
    }

    [UnityTest]
    public IEnumerator MissingClubCannotBeAssumedToHaveZeroTokens()
    {
        var fake = new FriendlyApi { MissingClub = true };
        using var client = new HttpClient(fake);
        var dialog = OpenFriendly(client, true);
        yield return Until(() => dialog.Q<Label>(className: "payment-warning").text.Contains("unavailable"));
        Assert.IsFalse(dialog.Q<Button>(className: "button").enabledSelf);
        Assert.IsNull(dialog.Q<Label>(className: "payment-balance"));
        Assert.Zero(fake.Transfers);
        Assert.Zero(fake.Matches);
    }

    [UnityTest]
    public IEnumerator FundsDropBeforeYesBlocksBothRequests([Values(false, true)] bool walletOnly)
    {
        var fake = new FriendlyApi { Earned = 60 };
        using var client = new HttpClient(fake);
        var api = new P11Rest(client, "https://offline.invalid", null);
        AddDialogHost();
        int submitted = 0;
        var dialog = PaymentDialog.Show("Test", null, new Payment(api, new[] { ("Test", 60L) }, walletOnly ? null : "a"),
            () => { submitted++; return Task.FromResult<object>(null); }, api);
        var pay = dialog.Q<Button>(className: "button");
        yield return Until(() => pay.enabledSelf);
        Submit(pay);
        yield return null;
        fake.Earned = 59;
        Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button"));
        yield return Until(() => dialog.Q<Label>(className: "payment-warning").text == "You need 1 more Token.");
        Assert.IsFalse(pay.enabledSelf);
        Assert.IsTrue(dialog.Q<Button>(className: "button-outline").enabledSelf);
        Assert.AreEqual("59 Tokens", dialog.Query<Label>(className: "payment-balance").ToList().Last().text);
        Assert.Zero(fake.Transfers);
        Assert.Zero(submitted);
    }

    [UnityTest]
    public IEnumerator DeclineRefreshesBalancesBeforeRetry([Values(false, true)] bool failedRefresh)
    {
        var notices = Notices.All.ToArray();
        var fake = new FriendlyApi { Club = 10, Earned = 20, Bought = 30, Decline = true, FailedRefresh = failedRefresh };
        using var client = new HttpClient(fake);
        var dialog = OpenFriendly(client, true);
        var pay = dialog.Q<Button>(className: "button");
        var field = dialog.Q<TextField>();
        try
        {
            yield return Until(() => pay.enabledSelf && field.value == "75");
            field.value = "88";
            Submit(pay);
            yield return null;
            Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button"));
            yield return Until(() => dialog.Q<Label>(className: "error").text == "Friendly declined");
            Assert.AreEqual(1, fake.Transfers);
            StringAssert.Contains(@"""earned"":20", fake.Transfer);
            StringAssert.Contains(@"""bought"":30", fake.Transfer);
            Assert.AreEqual(1, fake.Matches);
            Assert.AreEqual("88", field.value);
            Assert.IsTrue(dialog.Q<Button>(className: "button-outline").enabledSelf);
            Submit(dialog.Q<Button>(className: "button-outline"));
            yield return null;
            var prompt = AppDialog.Host.Q<ConfirmDialog>();
            Assert.AreEqual(failedRefresh ? "Check your Wallet and Club balances." : "50 Tokens were transferred to your Club.",
                prompt.Q<Label>(className: "muted").text);
            Submit(prompt.Q<Button>(className: "button-outline"));
            yield return null;
            if (failedRefresh)
            {
                Assert.IsFalse(pay.enabledSelf);
                Assert.IsNull(dialog.Q<Label>(className: "payment-balance"));
                StringAssert.Contains("unavailable", dialog.Q<Label>(className: "payment-warning").text);
                yield break;
            }
            CollectionAssert.AreEqual(new[] { "60 Tokens", "0 Tokens" },
                dialog.Query<Label>(className: "payment-balance").ToList().Select(l => l.text));
            fake.Decline = false;
            Submit(pay);
            yield return null;
            Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button"));
            yield return Until(() => dialog.panel == null);
            Assert.AreEqual(1, fake.Transfers, "A retry with a funded Club must not transfer again.");
            Assert.AreEqual(2, fake.Matches);
        }
        finally
        {
            Notices.All.Clear();
            Notices.All.AddRange(notices);
        }
    }

    [UnityTest]
    public IEnumerator CancellationAfterFundingUsesOnlyVerifiedAmounts([Values(false, true)] bool lostResponse)
    {
        var notices = Notices.All.ToArray();
        var fake = new FriendlyApi { Decline = true, LostTransferResponse = lostResponse };
        using var client = new HttpClient(fake);
        var dialog = OpenFriendly(client, true);
        var pay = dialog.Q<Button>(className: "button");
        var cancel = dialog.Q<Button>(className: "button-outline");
        try
        {
            yield return Until(() => pay.enabledSelf && dialog.Q<TextField>().value == "75");
            Submit(pay);
            yield return null;
            Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button"));
            yield return Until(() => fake.Transfers == 1 && cancel.enabledSelf);
            Assert.AreEqual(lostResponse ? 0 : 1, fake.Matches);
            Submit(cancel);
            yield return null;
            Assert.AreEqual(lostResponse ? "Check your Wallet and Club balances." : "60 Tokens remain in your Club.",
                AppDialog.Host.Q<ConfirmDialog>().Q<Label>(className: "muted").text);
            Assert.AreEqual(1, fake.Transfers);
        }
        finally
        {
            Notices.All.Clear();
            Notices.All.AddRange(notices);
        }
    }

    [Test]
    public void UntransferableWalletTotalCannotFundAPartialTransfer()
    {
        var payment = new Payment(null, new[] { ("Friendly", 60L) }, "a")
        {
            Club = new Rest.BalanceOut { Total = 10 },
            Wallet = new Rest.BalanceOut { Total = 50, Earned = 20, Bought = 29 }
        };
        Assert.IsFalse(payment.Affordable);
        payment.Wallet.Bought = 30;
        Assert.IsTrue(payment.Affordable);
    }

    [UnityTest]
    public IEnumerator MalformedMarketPriceCannotOpenConfirmation()
    {
        AddDialogHost();
        var listing = Rest.ListingOut.FromJson(Newtonsoft.Json.Linq.JObject.Parse(@"{""price"":0.4}"));
        var dialog = PaymentDialog.Show("Offer", null, Payment.Priced(null, "Buying", listing.Price, "a"),
            () => throw new System.InvalidOperationException("No offer expected"), null);
        yield return null;
        var pay = dialog.Q<Button>(className: "button");
        Assert.IsFalse(pay.enabledSelf);
        Assert.IsNull(dialog.Q<PaymentInvoice>());
        using (var submit = NavigationSubmitEvent.GetPooled()) pay.SendEvent(submit);
        Assert.IsNull(AppDialog.Host.Q<ConfirmDialog>());
    }

    sealed class CupApi : HttpMessageHandler
    {
        public readonly Queue<Task<HttpResponseMessage>> Fees = new Queue<Task<HttpResponseMessage>>();
        public int Requests;
        public string Transfer, Entry;

        public static HttpResponseMessage Reply(string json, HttpStatusCode status = HttpStatusCode.OK) =>
            new HttpResponseMessage(status) { Content = new StringContent(json) };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            const string wallet = @"{""wallet"":{""total"":10000,""earned"":10000},""clubs"":[
                {""club_id"":""a"",""total"":1000},{""club_id"":""b"",""total"":250}]}";
            switch (req.RequestUri.AbsolutePath)
            {
                case "/api/v1/prices":
                    var fee = Fees.Dequeue();
                    Interlocked.Increment(ref Requests);
                    return await fee;
                case "/api/v1/wallet":
                    return Reply(Transfer == null ? wallet : @"{""wallet"":{""total"":9000,""earned"":9000},""clubs"":[
                        {""club_id"":""a"",""total"":1000},{""club_id"":""b"",""total"":1250}]}");
                case "/api/v1/transfers":
                    Transfer = await req.Content.ReadAsStringAsync();
                    return Reply(wallet);
                case "/api/v1/cups/autumn/entries":
                    Entry = await req.Content.ReadAsStringAsync();
                    return Reply("{}");
                default: throw new System.InvalidOperationException(req.RequestUri.AbsolutePath);
            }
        }
    }

    PaymentDialog OpenCup(HttpClient client)
    {
        AddDialogHost();
        var api = new P11Rest(client, "https://offline.invalid", null);
        var teams = new List<(Rest.ClubOut, Rest.TeamSummary)>();
        foreach (string id in new[] { "a", "b" })
            teams.Add((new Rest.ClubOut { Id = id, Name = "Club " + id },
                new Rest.TeamSummary { Id = "team-" + id, Name = "First Team" }));
        return LeaguesPage.ShowCupEntry(api, new Rest.CupOut { Id = "autumn", Name = "Autumn Cup", FeeItem = "cup" }, teams, null);
    }

    static IEnumerator Until(System.Func<bool> condition)
    {
        double until = Time.realtimeSinceStartupAsDouble + 5;
        while (!condition() && Time.realtimeSinceStartupAsDouble < until) yield return null;
        Assert.IsTrue(condition());
    }

    [UnityTest]
    public IEnumerator OnlyTheLatestCupFeeCanBeConfirmedAndSettled()
    {
        var notices = Notices.All.ToArray();
        var fake = new CupApi();
        using var client = new HttpClient(fake);
        var delayed = new TaskCompletionSource<HttpResponseMessage>();
        fake.Fees.Enqueue(delayed.Task);
        fake.Fees.Enqueue(Task.FromResult(CupApi.Reply(@"{""prices"":{""cup"":1250}}")));
        fake.Fees.Enqueue(Task.FromResult(CupApi.Reply(@"{""prices"":{""cup"":1250}}")));
        var dialog = OpenCup(client);
        var pay = dialog.Q<Button>(className: "button");
        var team = dialog.Q<DropdownField>();
        try
        {
            yield return Until(() => fake.Requests == 1);
            Assert.IsFalse(pay.enabledInHierarchy);
            Assert.IsNull(dialog.Q<PaymentInvoice>());
            using (var submit = NavigationSubmitEvent.GetPooled()) pay.SendEvent(submit);
            Assert.IsNull(AppDialog.Host.Q<ConfirmDialog>());
            team.index = 1;
            yield return Until(() => dialog.Q<Label>(className: "payment-balance") != null);
            delayed.SetResult(CupApi.Reply(@"{""prices"":{""cup"":900}}"));
            Submit(pay);
            yield return null;
            var confirm = AppDialog.Host.Q<ConfirmDialog>();
            StringAssert.DoesNotContain("Pay", confirm.Q<Label>(className: "dialog-title").text);
            StringAssert.Contains("1,250 Tokens", confirm.Q<Label>(className: "dialog-title").text);
            StringAssert.Contains("1,000 Tokens", confirm.Q<Label>(className: "muted").text);
            Assert.AreEqual("250 Tokens", dialog.Q<Label>(className: "payment-balance").text);
            Submit(confirm.Q<Button>(className: "button"));
            yield return Until(() => dialog.panel == null);
            StringAssert.Contains(@"""club_id"":""b""", fake.Transfer);
            StringAssert.Contains(@"""earned"":1000", fake.Transfer);
            StringAssert.Contains(@"""team_id"":""team-b""", fake.Entry);
        }
        finally
        {
            Notices.All.Clear();
            Notices.All.AddRange(notices);
        }
    }

    [UnityTest]
    public IEnumerator ExplicitZeroFeeIsDistinctFromMissingPricing()
    {
        var fake = new CupApi();
        using var client = new HttpClient(fake);
        fake.Fees.Enqueue(Task.FromResult(CupApi.Reply(@"{""prices"":{""cup"":0}}")));
        var dialog = OpenCup(client);
        yield return Until(() => dialog.Q<Label>(className: "payment-balance") != null);
        Assert.IsTrue(dialog.Q<Button>(className: "button").enabledSelf);
        Assert.AreEqual("0 Tokens", dialog.Q<Label>(className: "payment-total").text);
    }

    [UnityTest]
    public IEnumerator ChangingTeamsInvalidatesAnOpenConfirmationEvenAtTheSamePrice()
    {
        var fake = new CupApi();
        using var client = new HttpClient(fake);
        for (int i = 0; i < 2; i++) fake.Fees.Enqueue(Task.FromResult(CupApi.Reply(@"{""prices"":{""cup"":1250}}")));
        var dialog = OpenCup(client);
        var pay = dialog.Q<Button>(className: "button");
        yield return Until(() => pay.enabledSelf);
        Submit(pay);
        yield return null;
        dialog.Q<DropdownField>().index = 1;
        Assert.IsFalse(pay.enabledSelf);
        yield return Until(() => pay.enabledSelf);
        Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button"));
        yield return null;
        Assert.IsTrue(pay.enabledSelf);
        Assert.IsNotNull(dialog.panel);
        Assert.IsNull(fake.Transfer);
        Assert.IsNull(fake.Entry);
    }

    [UnityTest]
    public IEnumerator FailedOrAbsentCupFeesLeaveCancelAvailable()
    {
        var fake = new CupApi();
        using var client = new HttpClient(fake);
        fake.Fees.Enqueue(Task.FromResult(CupApi.Reply("{}", HttpStatusCode.ServiceUnavailable)));
        fake.Fees.Enqueue(Task.FromResult(CupApi.Reply(@"{""prices"":{}}")));
        fake.Fees.Enqueue(Task.FromResult(CupApi.Reply(@"{""prices"":{""cup"":-1}}")));
        fake.Fees.Enqueue(Task.FromResult(CupApi.Reply(@"{""prices"":{""cup"":12.5}}")));
        fake.Fees.Enqueue(Task.FromResult(CupApi.Reply(@"{""prices"":{""cup"":null}}")));
        int count = fake.Fees.Count;
        var dialog = OpenCup(client);
        for (int i = 0; i < count; i++)
        {
            dialog.Q<DropdownField>().index = i % 2;
            yield return Until(() => dialog.Q<Label>(className: "status").ClassListContains("error"));
            Assert.IsFalse(dialog.Q<Button>(className: "button").enabledSelf);
            Assert.IsNull(dialog.Q<PaymentInvoice>());
        }
        Submit(dialog.Q<Button>(className: "button-outline"));
        yield return null;
        Submit(AppDialog.Host.Q<ConfirmDialog>().Q<Button>(className: "button"));
        Assert.IsNull(dialog.panel);
        Assert.IsNull(fake.Entry);
    }

    [Test]
    public void ShortFormStacksLongLabelsAndKeepsShortOnesInline()
    {
        AddDialogHost();
        using var client = new HttpClient(new LocalWallet());
        var api = new P11Rest(client, "https://offline.invalid", null);
        var name = Kit.Field("Name");
        var kickoff = Kit.Field("Kick-off (YYYY-MM-DD HH:MM, your time)");
        var bot = Kit.Field("The Bot's mean Condition (%)");
        var fields = new[] { name, kickoff, bot };
        var payment = new Payment(api, new[] { ("Friendly", 60L) });
        PaymentDialog.Show("Friendly", fields, payment, () => Task.FromResult<object>(null), api);
        for (int i = 0; i < 6; i++) Tick();
        foreach (var field in fields)
        {
            // Compare siblings in field coordinates, independent of the dialog animation.
            var label = field.labelElement.layout;
            var input = field.Q(className: "unity-base-field__input").layout;
            Assert.GreaterOrEqual(input.height, P11Design.Target);
            if (field == name) Assert.LessOrEqual(label.xMax, input.xMin);
            else
            {
                Assert.LessOrEqual(label.yMax, input.yMin);
                Assert.Greater(label.width, 240);
            }
        }
    }


    void Tick()
    {
        // EditMode does not consistently tick offscreen runtime panels. Advance only this
        // test panel through Unity's scheduled popup focus, layout and scroll callbacks.
        var panel = root.panel;
        var update = panel.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.Public |
            BindingFlags.NonPublic, null, System.Type.EmptyTypes, null);
        Assert.IsNotNull(update);
        update.Invoke(panel, null);
        panel.Pick(Vector2.zero);
    }

    ScrollView OpenMenu(DropdownField field)
    {
        Tick();
        field.Focus();
        Tick();
        using (var e = NavigationSubmitEvent.GetPooled()) field.SendEvent(e);
        for (int i = 0; i < 6; i++) Tick();
        var menu = root.panel.visualTree.Q<ScrollView>(className: GenericDropdownMenu.containerInnerUssClassName);
        Assert.IsNotNull(menu);
        return menu;
    }

    [TestCase(108, 1, 109)]
    [TestCase(108, -1, 107)]
    [TestCase(0, -1, 0)]
    [TestCase(216, 1, 216)]
    [TestCase(-1, 1, 0)]
    [TestCase(-1, -1, 216)]
    public void ArrowStartsFromTheCurrentChoiceAndOnlySubmitCommits(int initial, int step, int expected)
    {
        var field = new DropdownField("Club", Enumerable.Range(1, 217).Select(i => "Club " + i).ToList(), initial);
        root.Add(field);
        int changes = 0;
        field.RegisterValueChangedCallback(_ => changes++);
        var menu = OpenMenu(field);
        var direction = step > 0 ? NavigationMoveEvent.Direction.Down : NavigationMoveEvent.Direction.Up;
        using (var move = NavigationMoveEvent.GetPooled(direction, EventModifiers.None))
            menu.contentContainer.SendEvent(move);
        Tick();
        Assert.AreEqual(initial, field.index);
        Assert.AreEqual(0, changes);
        using (var submit = NavigationSubmitEvent.GetPooled()) menu.contentContainer.SendEvent(submit);
        Tick();
        Assert.AreEqual(expected, field.index);
        Assert.AreEqual(initial == expected ? 0 : 1, changes);
        Assert.IsNull(menu.panel);
        Assert.AreSame(field, root.focusController.focusedElement);
    }

    [UnityTest]
    public IEnumerator FriendlyTotalRemainsAbovePayWhileScrollingAndClearsWithQuote()
    {
        // Measure scrolling without the dialog's independent four-point entry translation.
        root.AddToClassList("reduced-motion");
        using var http = new HttpClient(new FriendlyApi());
        var dialog = OpenFriendly(http, false);
        yield return Until(() => dialog.Q<Label>(className: "payment-balance") != null);
        var body = dialog.Q<ScrollView>();
        var total = dialog.Q<Label>(className: "payment-total");
        var pay = dialog.Q<Button>(className: "button");
        Assert.IsTrue(pay.enabledSelf);
        Assert.AreEqual("60 Tokens", total.text);
        Assert.IsFalse(body.Contains(total));
        for (int i = 0; i < 4; i++) Tick();
        var before = total.worldBound;
        Assert.Greater(body.verticalScroller.highValue, 0);
        Assert.GreaterOrEqual(before.yMin, body.contentViewport.worldBound.yMax);
        Assert.LessOrEqual(before.yMax, pay.worldBound.yMin);
        Assert.LessOrEqual(pay.worldBound.yMax, dialog.worldBound.yMax);
        body.verticalScroller.value = body.verticalScroller.highValue;
        Tick();
        Assert.AreEqual(before, total.worldBound);
        dialog.Use(null);
        Assert.IsNull(dialog.Q<Label>(className: "payment-total"));
        Assert.IsFalse(pay.enabledSelf);
    }

    [Test]
    public void ShortPaymentShowsAllFieldsAndTheInvoiceAboveFixedActions()
    {
        root.AddToClassList("reduced-motion");
        AddDialogHost();
        using var http = new HttpClient(new LocalWallet());
        var api = new P11Rest(http, "https://offline.invalid", null);
        var city = Kit.Field("City", "Leeds");
        var country = new DropdownField("Country", new List<string> { "Spain" }, 0);
        country.AddToClassList("form-field");
        var fields = new VisualElement[] { Kit.Text("A Club, and its first Team of 22 Players."),
            Kit.Field("Name", "Rivermere"), country, city };
        var payment = new Payment(api, new[] { ("A Club", 7000L), ("Its first Team of 22 Players", 3500L) });
        var dialog = PaymentDialog.Show("Create Club", fields, payment, () => Task.FromResult<object>(null), api);
        dialog.style.paddingTop = 44;
        dialog.style.paddingBottom = 34;
        for (int i = 0; i < 5; i++) Tick();
        var body = dialog.Q<ScrollView>();
        var invoice = dialog.Q<PaymentInvoice>();
        var actions = dialog.Q(className: "dialog-actions");
        Assert.LessOrEqual(dialog.Q(className: "dialog-title").worldBound.yMax, body.worldBound.yMin);
        // Measure the footer within its dialog, independent of the entry translation.
        var before = actions.layout;
        Assert.GreaterOrEqual(city.Q(className: "unity-base-field__input").layout.height, P11Design.Target);
        Assert.LessOrEqual(city.worldBound.yMax, body.contentViewport.worldBound.yMax);
        Assert.Less(invoice.worldBound.yMin + 48, body.contentViewport.worldBound.yMax);
        Assert.Greater(body.verticalScroller.resolvedStyle.opacity, 0);
        Assert.IsTrue(actions.Query<Button>().ToList().All(b => b.layout.height >= P11Design.Target));
        body.ScrollTo(invoice);
        Tick();
        Assert.Greater(body.scrollOffset.y, 0);
        Assert.AreEqual(before, actions.layout);
    }

    [Test]
    public void LongMenuWrapsAndRevealsCheckedRowOnSmallPhone()
    {
        var names = Enumerable.Range(1, 200).Select(i => "Team " + i).ToList();
        names.Add("Democratic Republic of the Congo (12 Teams)");
        var field = new DropdownField("Country", names, names.Count - 1);
        root.Add(field);
        var menu = OpenMenu(field);
        var rows = menu.Query(className: GenericDropdownMenu.itemUssClassName).ToList();
        Tick();
        Assert.AreEqual(names.Count, rows.Count);
        Assert.IsTrue(rows.All(row => row.layout.height >= P11Design.Target));
        Assert.Greater(menu.verticalScroller.highValue, 0);
        Assert.LessOrEqual(menu.contentContainer.layout.width, menu.contentViewport.layout.width);
        Assert.GreaterOrEqual(rows.Last().worldBound.yMin, menu.contentViewport.worldBound.yMin);
        Assert.LessOrEqual(rows.Last().worldBound.yMax, menu.contentViewport.worldBound.yMax);
        foreach (var row in rows.Where(row => row.worldBound.Overlaps(menu.contentViewport.worldBound)))
        {
            Assert.GreaterOrEqual(row.worldBound.yMin, menu.contentViewport.worldBound.yMin);
            Assert.LessOrEqual(row.worldBound.yMax, menu.contentViewport.worldBound.yMax);
        }
        using (var move = NavigationMoveEvent.GetPooled(NavigationMoveEvent.Direction.Up, EventModifiers.None))
            menu.contentContainer.SendEvent(move);
        menu.ScrollTo(rows.First());
        Tick();
        Assert.AreEqual(0, menu.scrollOffset.y);
        using (var e = NavigationCancelEvent.GetPooled())
            ((VisualElement)root.focusController.focusedElement).SendEvent(e);
        Tick();
        Assert.IsNull(menu.panel);
        Assert.AreEqual(names.Last(), field.value);
    }

    [UnityTest]
    public IEnumerator ReducedMotionSkipsEntryAndButtonTransitions()
    {
        root.AddToClassList("reduced-motion");
        var box = new VisualElement();
        box.AddToClassList("dialog");
        var button = Kit.Button("Save", null);
        box.Add(button);
        root.Add(box);
        yield return null;
        Assert.IsTrue(box.customStyle.TryGetValue(new CustomStyleProperty<int>("--p11-entry-ms"), out var duration));
        Assert.AreEqual(0, duration);
        Assert.AreEqual(0, button.resolvedStyle.transitionDuration.First().value);
        root.RemoveFromClassList("reduced-motion");
        yield return null;
        Assert.IsTrue(box.customStyle.TryGetValue(new CustomStyleProperty<int>("--p11-entry-ms"), out duration));
        Assert.AreEqual(190, duration);
        Assert.AreEqual(150, button.resolvedStyle.transitionDuration.First().value);
    }
}
