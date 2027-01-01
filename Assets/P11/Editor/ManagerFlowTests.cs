// Exercise navigation and consequential actions on a private UI Toolkit panel. All requests stay in memory.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using P11.Protocol;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

public class ManagerFlowTests
{
    sealed class Offline : HttpMessageHandler
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Calls = new System.Collections.Concurrent.ConcurrentQueue<string>();
        public readonly HashSet<string> Fail = new HashSet<string>();
        public TaskCompletionSource<HttpResponseMessage> HoldFixtures;
        public TaskCompletionSource<HttpResponseMessage> HoldWatch;
        public TaskCompletionSource<HttpResponseMessage> HoldListing;
        public TaskCompletionSource<HttpResponseMessage> HoldNationalities;
        public TaskCompletionSource<HttpResponseMessage> HoldLeagueSizes;
        public TaskCompletionSource<HttpResponseMessage> HoldRenewal;
        public TaskCompletionSource<HttpResponseMessage> HoldChecklist;
        public TaskCompletionSource<HttpResponseMessage> HoldTeam;
        public TaskCompletionSource<HttpResponseMessage> HoldSave;
        public string LastTactics;
        public string LastDrill;
        public string AfterTransfer;
        public bool Disconnected;
        public readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Bodies = new();
        public readonly Dictionary<string, string> Replies = new Dictionary<string, string>
        {
            ["GET /prices"] = "{'prices':{'club':7000,'team':3500}}",
            ["GET /players/9"] = "{'id':'9','team_id':'t','club_id':'c','first_name':'Alex','last_name':'Costa','role_id':'striker','shirt_number':9}",
            ["GET /clubs/c"] = "{'id':'c','name':'Atlas FC','mine':true,'teams':[{'id':'t','kind':'main','name':'Atlas FC'}]}",
            ["GET /teams/t"] = "{'id':'t','name':'Atlas FC','kind':'main','club_id':'c','mine':true,'fit':21,'squad':21}",
            ["GET /teams/t/players"] = "[{'id':'1','first_name':'Sam','last_name':'Park','role_id':'goalkeeper'}]",
            ["GET /teams/t/texts"] = "{}",
            ["GET /config/abilities"] = "{'categories':[]}",
            ["GET /config/tactics"] = "{}",
            ["GET /me"] = "{'username':'Coach','status':'active'}"
        };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string key = request.Method + " " + request.RequestUri.AbsolutePath.Substring("/api/v1".Length);
            Calls.Enqueue(key);
            if (Disconnected) return Task.FromException<HttpResponseMessage>(new HttpRequestException("offline"));
            if (request.Content != null) Bodies[key] = request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (key == "POST /drills") LastDrill = Bodies[key];
            if (key.EndsWith("/tactics") && request.Method == HttpMethod.Put)
            {
                LastTactics = Bodies[key];
                if (HoldSave != null) return HoldSave.Task;
            }
            if (Fail.Contains(key)) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                { Content = new StringContent("{}") });
            if (key == "POST /transfers" && AfterTransfer != null) Replies["GET /wallet"] = AfterTransfer;
            if (key == "GET /fixtures" && HoldFixtures != null) return HoldFixtures.Task;
            if (key == "GET /market/listings/slow/offers" && HoldListing != null) return HoldListing.Task;
            if (key == "GET /watch" && HoldWatch != null) return HoldWatch.Task;
            if (key == "GET /config/nationalities" && HoldNationalities != null) return HoldNationalities.Task;
            if (key == "GET /countries" && HoldLeagueSizes != null) return HoldLeagueSizes.Task;
            if (key == "POST /sessions/refresh" && HoldRenewal != null) return HoldRenewal.Task;
            if (key == ReadProgress && HoldChecklist != null) return HoldChecklist.Task;
            if (key == "GET /teams/t" && HoldTeam != null) return HoldTeam.Task;
            string json = Replies.TryGetValue(key, out var reply) ? reply : "[]";
            return Task.FromResult(new HttpResponseMessage(key == "POST /clubs" ? HttpStatusCode.Accepted : HttpStatusCode.OK)
                { Content = new StringContent(json.Replace('\'', '"')) });
        }
    }

    GameObject owner, host;
    PanelSettings settings;
    RenderTexture texture;
    P11App app;
    HttpClient client;
    Offline offline;
    VisualElement root, previousHost;
    Notice[] previousNotices;

    [SetUp]
    public void Open()
    {
        previousHost = AppDialog.Host;
        previousNotices = Notices.All.ToArray();
        Notices.Clear();
        Countries.Forget();
        host = new GameObject("Manager UI") { hideFlags = HideFlags.HideAndDontSave };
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
        root.AddToClassList("reduced-motion");
        root.style.flexGrow = 1;

        // Leave the actual stadium, account and startup scene alone.
        owner = new GameObject("Offline manager") { hideFlags = HideFlags.HideAndDontSave };
        owner.SetActive(false);
        app = owner.AddComponent<P11App>();
        offline = new Offline();
        client = new HttpClient(offline);
        var session = new P11Session("https://offline.invalid", new MemoryTokenStore(), client);
        typeof(P11App).GetProperty("Session").SetValue(app, session);
        typeof(P11App).GetProperty("Watch").SetValue(app, new P11Watch(session, client));
        void Set(string key, object value) => typeof(P11App).GetField(key,
            BindingFlags.NonPublic | BindingFlags.Instance).SetValue(app, value);
        var pages = new VisualElement();
        pages.AddToClassList("page");
        root.Add(pages);
        Set("root", root);
        Set("pages", pages);
        Set("cards", new VisualElement());
        Set("notices", new NoticeCards(app.Open));
        Set("viewerBar", new VisualElement());
        Set("overlay", new ViewerOverlay(() => null));
        AppDialog.Host = new VisualElement { pickingMode = PickingMode.Ignore };
        AppDialog.Host.AddToClassList("dialog-host");
        root.Add(AppDialog.Host);
        app.Pages["teams"] = id => new TeamPage(app, id);
        app.Pages["players"] = id => new PlayerPage(app, id);
        app.Pages["clubs"] = id => new ClubPage(app, id);
    }

    [TearDown]
    public void Close()
    {
        AppDialog.Host = previousHost;
        Object.DestroyImmediate(host);
        Object.DestroyImmediate(owner);
        Object.DestroyImmediate(settings);
        Object.DestroyImmediate(texture);
        client.Dispose();
        Countries.Forget();
        Notices.Clear();
        Notices.All.AddRange(previousNotices);
    }

    Button Find(string text, VisualElement scope = null) =>
        (scope ?? root).Query<Button>().ToList().FirstOrDefault(button => button.text == text || button.name == text);

    static void Press(Button button)
    {
        Assert.NotNull(button);
        Assert.IsTrue(button.enabledInHierarchy, button.text);
        button.Focus();
        using var e = NavigationSubmitEvent.GetPooled();
        button.SendEvent(e);
    }

    IEnumerator Until(System.Func<bool> ready)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 5;
        // Offscreen panels can otherwise miss scheduled callbacks (e.g. search debounce) in EditMode.
        var update = root.panel.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.Public |
            BindingFlags.NonPublic, null, System.Type.EmptyTypes, null);
        while (!ready() && Time.realtimeSinceStartupAsDouble < deadline)
        {
            update.Invoke(root.panel, null);
            yield return null;
        }
        if (!ready()) Assert.Fail("Expected screen did not appear after " + string.Join(", ", offline.Calls)
            + " · " + string.Join(" / ", root.Query<TextElement>().ToList().Select(l => l.text).TakeLast(20)));
        yield return null;
    }

    [UnityTest]
    public IEnumerator GettingStartedUsesLiveFeesAndRestoresWithoutSpending()
    {
        HomeLineup(11);
        offline.Replies["GET /prices"] = "{'prices':{'extra_friendly':825}}";
        app.Open("/clubs");
        yield return Until(() => Find("start-summary") != null);
        var progress = app.ProgressFor("t");
        Assert.IsFalse(progress.Has(ManagerStep.Squad));
        StringAssert.Contains("0/6", Find("start-summary").text);
        Press(Find("start-summary"));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text?.Contains("825") == true));
        Press(Find("start-bot"));
        yield return Until(() => AppDialog.Top != null);
        Assert.IsFalse(progress.Has(ManagerStep.Bot));
        AppDialog.Top.Back();
        yield return Until(() => Find("Cancel payment") != null);
        Press(Find("Cancel payment"));
        yield return Until(() => AppDialog.Top == null);
        Press(Find("Hide checklist"));
        Assert.IsTrue(progress.Has(ManagerStep.Hidden));
        Assert.IsFalse(app.ProgressFor("other").Has(ManagerStep.Hidden));
        Press(Find("Handbook"));
        Press(Find("Show Getting started on Home"));
        Assert.IsFalse(progress.Has(ManagerStep.Hidden));
        Press(Find("start-summary"));
        Press(Find("start-squad"));
        yield return Until(() => progress.Has(ManagerStep.Squad));
        Assert.IsFalse(progress.Has(ManagerStep.Lineup));
        Press(Find("Tactics"));
        yield return Until(() => progress.Has(ManagerStep.Lineup));
        Press(Find("‹  Home"));
        yield return Until(() => Find("start-summary") != null);
        StringAssert.Contains("2/6", Find("start-summary").text);
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator HandbookSearchAndSectionFilterWorkOfflineOnPhone()
    {
        offline.Disconnected = true;
        HandbookDialog.Open();
        var box = AppDialog.Top;
        var field = box.Q<TextField>("guide-search");
        var section = box.Q<DropdownField>("guide-section");
        Assert.AreEqual(ManagerGuide.All.Count, box.Query(className: "guide-entry").ToList().Count);
        foreach (var t in ManagerGuide.All)
            StringAssert.DoesNotContain("jev", $"{t.Section} {t.Title} {t.Tip} {t.Detail}".ToLowerInvariant());
        field.value = "CONDITION points";
        yield return Until(() => box.Q(className: "guide-entry")?.layout.width > 0);
        Assert.IsTrue(box.Query<Label>().ToList().Any(l => l.text == "Drill rewards"));
        section.value = "Tactics";
        Assert.IsNull(box.Q(className: "guide-entry"));
        field.value = "";
        yield return Until(() => box.Q(className: "guide-entry")?.layout.width > 0);
        Assert.IsTrue(box.Query<Label>().ToList().Any(l => l.text == "Combining tactics"));
        Assert.Greater(box.Q<ScrollView>().contentViewport.layout.height, 80);
        foreach (var entry in box.Query(className: "guide-entry").ToList())
            Assert.LessOrEqual(entry.worldBound.xMax, root.worldBound.xMax);
        Assert.IsTrue(app.GoBack());
        Assert.IsNull(AppDialog.Top);
        Assert.IsEmpty(offline.Calls);
    }

    const string ReadProgress = "GET /teams/t/getting-started";
    const string SaveProgress = "PUT /teams/t/getting-started";

    [UnityTest]
    public IEnumerator HomeRestoresTheServerChecklistOnAFreshDeviceAndOnlySendsChanges()
    {
        HomeLineup(11);
        string account = System.Guid.NewGuid().ToString();
        string key = ManagerProgress.StorageKey(app.Session.Server, account, "t");
        try
        {
            typeof(P11Session).GetProperty("Me").SetValue(app.Session, new Me { Id = account });
            offline.Replies[ReadProgress] = "{'completed':9,'hidden':true}";
            app.Open("/clubs");
            yield return Until(() => Find("start-summary")?.text.Contains("2/6") == true);
            Assert.AreEqual(DisplayStyle.None, Find("start-summary").style.display.value);
            Assert.IsFalse(offline.Calls.Contains(SaveProgress));
            Press(Find("Handbook"));
            offline.Replies[SaveProgress] = "{'completed':41,'hidden':false}";
            Press(Find("Show Getting started on Home"));
            yield return Until(() => Find("start-summary").text.Contains("3/6"));
            var body = Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies[SaveProgress]);
            Assert.AreEqual(false, (bool)body["hidden"]);
            Assert.AreEqual(9, (int)body["completed"]);
            Assert.IsTrue(app.ProgressFor("t").Has(ManagerStep.League));
            Assert.IsFalse(app.ProgressFor("t").Has(ManagerStep.Hidden));
        }
        finally { PlayerPrefs.DeleteKey(key); }
    }

    [UnityTest]
    public IEnumerator ChecklistMergesOldDeviceDataAndStepsFinishedDuringARead()
    {
        string account = System.Guid.NewGuid().ToString();
        string key = ManagerProgress.StorageKey(app.Session.Server, account, "t");
        try
        {
            PlayerPrefs.SetInt(key, (int)(ManagerStep.Drill | ManagerStep.Hidden));
            var progress = new ManagerProgress(app.Session.Server, account, "t", app.Session.Api);
            offline.HoldChecklist = new TaskCompletionSource<HttpResponseMessage>();
            offline.Replies[SaveProgress] = "{'completed':41,'hidden':false}";
            progress.Refresh();
            yield return Until(() => offline.Calls.Contains(ReadProgress));
            progress.Mark(ManagerStep.Squad);
            offline.HoldChecklist.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("{'completed':32,'hidden':false}") });
            yield return Until(() => !progress.Syncing);
            Assert.IsFalse(progress.RetryNeeded);
            Assert.IsTrue(progress.Has(ManagerStep.Squad | ManagerStep.Drill | ManagerStep.League));
            Assert.IsFalse(progress.Has(ManagerStep.Hidden));
            var body = Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies[SaveProgress]);
            Assert.AreEqual(41, (int)body["completed"]);
            Assert.IsNull(body["hidden"], "A stale device must respect the other device’s restore.");
            Assert.AreEqual(1, offline.Calls.Count(c => c == SaveProgress));
        }
        finally { PlayerPrefs.DeleteKey(key); }
    }

    [UnityTest]
    public IEnumerator ChecklistRetriesOfflineStepsAndVisibilityAfterRestart()
    {
        string account = System.Guid.NewGuid().ToString();
        string key = ManagerProgress.StorageKey(app.Session.Server, account, "t");
        try
        {
            offline.Disconnected = true;
            var progress = new ManagerProgress(app.Session.Server, account, "t", app.Session.Api);
            progress.Mark(ManagerStep.Drill);
            progress.Mark(ManagerStep.Hidden);
            yield return Until(() => progress.RetryNeeded);
            offline.Disconnected = false;
            offline.Replies[ReadProgress] = "{'completed':1,'hidden':false}";
            offline.Replies[SaveProgress] = "{'completed':9,'hidden':true}";
            var reopened = new ManagerProgress(app.Session.Server, account, "t", app.Session.Api);
            reopened.Refresh();
            yield return Until(() => !reopened.Syncing);
            Assert.IsFalse(reopened.RetryNeeded);
            Assert.IsTrue(reopened.Has(ManagerStep.Hidden | ManagerStep.Squad | ManagerStep.Drill));
            var body = Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies[SaveProgress]);
            Assert.AreEqual(true, (bool)body["hidden"]);
            Assert.AreEqual(9, (int)body["completed"]);
            offline.Replies[ReadProgress] = "{'completed':9,'hidden':false}";
            reopened.Refresh();
            yield return Until(() => !reopened.Syncing);
            Assert.IsFalse(reopened.Has(ManagerStep.Hidden));
        }
        finally { PlayerPrefs.DeleteKey(key); }
    }

    [UnityTest]
    public IEnumerator ChecklistIgnoresRepliesAfterSignOut()
    {
        string account = System.Guid.NewGuid().ToString();
        string key = ManagerProgress.StorageKey(app.Session.Server, account, "t");
        try
        {
            var progress = new ManagerProgress(app.Session.Server, account, "t", app.Session.Api);
            offline.HoldChecklist = new TaskCompletionSource<HttpResponseMessage>();
            progress.Refresh();
            yield return Until(() => offline.Calls.Contains(ReadProgress));
            app.Session.EndInteraction();
            offline.HoldChecklist.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("{'completed':63,'hidden':true}") });
            yield return Until(() => !progress.Syncing);
            Assert.IsFalse(PlayerPrefs.HasKey(key));
            Assert.IsFalse(progress.Has(ManagerStep.Hidden));
            Assert.IsFalse(offline.Calls.Contains(SaveProgress));
        }
        finally { PlayerPrefs.DeleteKey(key); }
    }

    [Test]
    public void ChecklistPersistsPerServerAccountAndTeam()
    {
        string id = System.Guid.NewGuid().ToString();
        string key = ManagerProgress.StorageKey("server", id, "t");
        try
        {
            var first = new ManagerProgress("server", id, "t");
            first.Mark(ManagerStep.Drill);
            first.Mark(ManagerStep.Hidden);
            var reopened = new ManagerProgress("server", id, "t");
            Assert.IsTrue(reopened.Has(ManagerStep.Drill | ManagerStep.Hidden));
            reopened.Restore();
            var restored = new ManagerProgress("server", id, "t");
            Assert.IsFalse(restored.Has(ManagerStep.Hidden));
            Assert.IsTrue(restored.Has(ManagerStep.Drill));
            Assert.IsFalse(new ManagerProgress("server", id, "other").Has(ManagerStep.Drill));
            Assert.IsFalse(new ManagerProgress("server", id + "2", "t").Has(ManagerStep.Drill));
            Assert.IsFalse(new ManagerProgress("other", id, "t").Has(ManagerStep.Drill));
        }
        finally { PlayerPrefs.DeleteKey(key); }
    }

    [UnityTest]
    public IEnumerator ChecklistRejectsTiredStartersAndUnsavedReplacements()
    {
        HomeLineup(11, false);
        app.Open("/clubs");
        yield return Until(() => Find("start-summary") != null);
        Press(Find("start-summary"));
        Press(Find("start-lineup"));
        yield return Until(() => root.Q<LineupSlot>("slot-2") != null);
        var progress = app.ProgressFor("t");
        Assert.IsFalse(progress.Has(ManagerStep.Lineup));
        root.Q<LineupSlot>("slot-2").Index = 2;
        Assert.IsFalse(progress.Has(ManagerStep.Lineup));
        const string write = "PUT /teams/t/tactics";
        offline.Fail.Add(write);
        Press(Find("Save"));
        yield return Until(() => offline.Calls.Contains(write) && Find("Save")?.enabledSelf == true);
        Assert.IsFalse(progress.Has(ManagerStep.Lineup));
        offline.Fail.Remove(write);
        offline.Replies[write] = "{'id':'t'}";
        Press(Find("Save"));
        yield return Until(() => progress.Has(ManagerStep.Lineup));
        Assert.IsFalse(progress.Has(ManagerStep.Squad));
    }

    [Test]
    public void BotMilestoneRequiresActualPlayByThisTeam()
    {
        var progress = app.ProgressFor("t");
        var m = new P11.Protocol.Rest.MatchOut { HomeTeamId = "t", Kind = "friendly", Status = "scheduled" };
        void Check(bool played)
        {
            progress.Observe(new[] { m }, "t");
            Assert.AreEqual(played, progress.Has(ManagerStep.Bot));
        }
        Check(false);
        m.Status = "finished";
        m.AwayTeamId = "opponent";
        Check(false);
        m.AwayTeamId = null;
        m.HomeTeamId = "other";
        Check(false);
        m.HomeTeamId = "t";
        m.ForfeitedBy = "home";
        Check(false);
        m.ForfeitedBy = null;
        Check(true);
    }

    [UnityTest]
    public IEnumerator HelpKeepsTacticsDraftAndBackClosesOnlyTheTip()
    {
        SetUpLineup();
        yield return OpenLineup();
        var pick = root.Q<LineupSlot>("slot-2");
        pick.Index = 2;
        var icon = root.Q(className: "tactic-state").Q<Button>(className: "help-button");
        Press(icon);
        Assert.IsNotNull(root.Q<GameHelp>());
        Assert.IsTrue(app.GoBack());
        Assert.IsNull(root.Q<GameHelp>());
        Assert.AreSame(pick, root.Q<LineupSlot>("slot-2"));
        Assert.AreEqual(2, pick.Index);
        Assert.IsTrue(Find("Save").enabledSelf);
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator TacticsHelpExplainsPlayerDecisionsWithoutNamingTheModel()
    {
        SetUpLineup();
        yield return OpenLineup();
        var icons = root.Q<TacticsEditor>().Query<Button>(className: "help-button").ToList();
        Assert.AreEqual(7, icons.Count);
        foreach (var icon in icons)
        {
            Press(icon);
            AssertModelNeutralHelp(icon);
        }
    }

    void AssertModelNeutralHelp(Button icon)
    {
        var tip = root.Q<GameHelp>();
        Assert.NotNull(tip);
        StringAssert.DoesNotContain("Jev", icon.tooltip);
        StringAssert.DoesNotContain("Jev", tip.Q<Label>(className: "help-title").text);
        StringAssert.DoesNotContain("Jev", tip.Q<Label>(className: "help-copy").text);
    }

    [UnityTest]
    public IEnumerator MarketHelpFollowsTheSelectedTab()
    {
        SetUpMarket();
        app.Open("/market");
        yield return Until(() => Find("Offer") != null);
        var head = root.Q(className: "market-page").Q(className: "page-head");
        foreach (var (tab, topic) in new[] { ("Browse", "Sales and loans"), ("Offers", "Tracking offers"),
            ("Listings", "Listing a player"), ("Signings", "Signing a player") })
        {
            Press(Find(tab));
            Assert.IsNull(root.Q<GameHelp>());
            Press(head.Query<Button>(className: "help-button").ToList().Single());
            Assert.AreEqual(topic, root.Q<Label>(className: "help-title").text);
        }
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator PlayerInstructionsOpenBelowAgeAndSaveMultipleSituationsForThisPlayer()
    {
        const string read = "GET /teams/t/texts", write = "PUT /players/9/text";
        offline.Replies[read] = "{'8':'Stay wide','9':'Press high.'}";
        app.Open("/players/9");
        yield return Until(() => Find("Player instructions") != null);
        var open = Find("Player instructions");
        var identity = root.Q(className: "profile-identity");
        Assert.AreSame(identity, open.parent);
        Assert.AreEqual(identity.IndexOf(identity.Q(className: "profile-age")) + 1, identity.IndexOf(open));
        Assert.IsNull(root.Q<TextField>("player-text"));
        Assert.IsFalse(offline.Calls.Contains(read));
        Press(open);
        yield return Until(() => root.Q<TextField>("player-text") != null);
        var dialog = AppDialog.Top;
        var field = dialog.Q<TextField>("player-text");
        Assert.AreEqual("Press high.", field.value);
        Assert.IsFalse(Find("Save", dialog).enabledSelf);
        Assert.IsFalse(dialog.Query<TextElement>().ToList().Any(e => e.text?.Contains("Jev") == true));
        var help = dialog.Q<Button>(className: "help-button");
        Press(help);
        AssertModelNeutralHelp(help);
        Press(help);
        Press(Find("On the ball", dialog));
        Assert.AreEqual("Press high.\nOn the ball, ", field.value);
        field.value += "play short.";
        Press(Find("Off the ball", dialog));
        field.value += "run behind.";
        var draft = field.value;
        Assert.AreEqual("Press high.\nOn the ball, play short.\nOff the ball, run behind.", draft);
        Assert.AreEqual($"{draft.Length} / 200", dialog.Q<Label>(className: "instruction-count").text);
        offline.Fail.Add(write);
        Press(Find("Save", dialog));
        yield return Until(() => !string.IsNullOrEmpty(dialog.Q<Label>(className: "input-error").text));
        Assert.AreSame(dialog, AppDialog.Top);
        Assert.AreEqual(draft, field.value);
        Assert.IsFalse(app.ProgressFor("t").Has(ManagerStep.Instructions));
        offline.Fail.Remove(write);
        Press(Find("Save", dialog));
        yield return Until(() => AppDialog.Top == null);
        Assert.IsTrue(app.ProgressFor("t").Has(ManagerStep.Instructions));
        Assert.AreEqual(draft, (string)Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies[write])["text"]);
        Assert.AreSame(open, root.focusController.focusedElement);
    }

    [UnityTest]
    public IEnumerator GoalkeeperInstructionsRetryCancelAndRemoveWithoutOverwritingAnUnreadDraft()
    {
        const string read = "GET /teams/t/texts", write = "PUT /players/9/text";
        offline.Replies["GET /players/9"] = offline.Replies["GET /players/9"].Replace("striker", "goalkeeper");
        offline.Fail.Add(read);
        app.Open("/players/9");
        yield return Until(() => Find("Player instructions") != null);
        Press(Find("Player instructions"));
        yield return Until(() => Find("Retry") != null);
        Assert.IsNull(Find("Save", AppDialog.Top));
        Assert.IsNull(root.Q<TextField>("player-text"));
        offline.Fail.Remove(read);
        offline.Replies[read] = "{'9':'Stay back.'}";
        Press(Find("Retry"));
        yield return Until(() => Find("On crosses") != null);
        var field = root.Q<TextField>("player-text");
        field.value = new string('x', 199);
        Assert.IsFalse(Find("On crosses").enabledSelf);
        Press(Find("Cancel", AppDialog.Top));
        Assert.IsFalse(offline.Calls.Contains(write));
        Press(Find("Player instructions"));
        yield return Until(() => Find("On goal kicks") != null);
        field = root.Q<TextField>("player-text");
        Assert.AreEqual("Stay back.", field.value);
        field.value = "";
        Press(Find("Save", AppDialog.Top));
        yield return Until(() => AppDialog.Top == null);
        Assert.AreEqual("", (string)Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies[write])["text"]);
    }

    [UnityTest]
    public IEnumerator PlayerInstructionsArePrivateToEligibleSquadMembers()
    {
        offline.Replies["GET /clubs/c"] = "{'id':'c','mine':false}";
        app.Open("/players/9");
        yield return Until(() => root.Q(className: "profile-age") != null);
        Assert.IsNull(Find("Player instructions"));
        offline.Replies["GET /clubs/c"] = "{'id':'c','mine':true}";
        offline.Replies["GET /players/9"] = "{'id':'9','team_id':'t','club_id':'c','on_loan_to':'another','role_id':'striker'}";
        root.Q<PlayerPage>().Reload();
        yield return Until(() => Find("Release") != null);
        Assert.IsNull(Find("Player instructions"));
        Assert.IsFalse(offline.Calls.Contains("GET /teams/t/texts"));
    }

    [UnityTest]
    public IEnumerator ReleaseConfirmsThePlayerAndReturnsToTheRosterOnce()
    {
        app.Open("/players/9");
        yield return Until(() => Find("Release") != null);
        var opener = Find("Release");
        Press(opener);
        yield return null;
        var question = root.Q<ConfirmDialog>();
        Assert.NotNull(question);
        var description = question.Q<Label>(className: "muted");
        StringAssert.Contains("Alex Costa", description.text);
        StringAssert.Contains("Atlas FC", description.text);
        Assert.Greater(description.worldBound.height, 0);
        Assert.AreSame(Find("Keep player"), root.focusController.focusedElement);
        Press(Find("Keep player"));
        yield return null;
        Assert.AreSame(opener, root.focusController.focusedElement);
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("POST")));
        Press(opener);
        Press(Find("Release", root.Q<ConfirmDialog>()));
        yield return Until(() => root.Q(className: "squad-card") != null);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "POST /players/9/release"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /players/9"));
    }

    [UnityTest]
    public IEnumerator KeepingTheAccountDoesNotRequestDeletion()
    {
        app.Open("/account");
        yield return Until(() => Find("Delete the account") != null);
        Press(Find("Delete the account"));
        yield return null;
        Assert.AreSame(Find("Keep account"), root.focusController.focusedElement);
        Press(Find("Keep account"));
        Assert.IsNull(root.Q<ConfirmDialog>());
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("DELETE")));
    }

    sealed class WatchFeed : IWatchApi
    {
        public readonly List<(string query, string kind, bool mine)> Filters = new List<(string, string, bool)>();
        public System.Func<Task<WatchList>> Read = () => Task.FromResult(new WatchList());

        public Task<WatchList> List(string query, string kind, bool mine)
        {
            Filters.Add((query, kind, mine));
            return Read();
        }
    }

    [UnityTest]
    public IEnumerator EmptyWatchOffersTheRightWayOut()
    {
        var feed = new WatchFeed();
        var page = new WatchPage(feed, _ => { });
        app.ShowPage(0, page);
        yield return Until(() => Find("Browse all matches") != null);
        var action = Find("Browse all matches");
        Assert.IsTrue(feed.Filters.Last().mine);
        Assert.GreaterOrEqual(action.worldBound.height, 48);
        Press(action);
        yield return Until(() => Find("Refresh matches") != null);
        Assert.IsFalse(feed.Filters.Last().mine);
        Assert.IsTrue(Find("All").ClassListContains("on"));
        page.Q<TextField>().value = "Unknown";
        yield return Until(() => Find("Clear search") != null);
        Assert.AreEqual("Unknown", feed.Filters.Last().query);
        Press(Find("Clear search"));
        yield return Until(() => Find("Refresh matches") != null);
        Assert.IsEmpty(feed.Filters.Last().query);
        Assert.IsFalse(feed.Filters.Last().mine);
    }

    [UnityTest]
    public IEnumerator LiveCardShowsLastScoreUntilItsFeedRecovers()
    {
        var match = new WatchItem { MatchId = "m", State = "live", HomeName = "Atlas FC", AwayName = "West Athletic" };
        var ok = new WatchList();
        ok.Live.Add(match);
        var feed = new WatchFeed { Read = () => Task.FromResult(ok) };
        var page = new WatchPage(feed, _ => { });
        app.ShowPage(0, page);
        yield return Until(() => page.Q(className: "fixture") != null);
        var fixture = page.Q<Button>(className: "fixture");
        var status = fixture.Q<Label>(className: "fixture-live");
        Assert.AreEqual("LIVE", status.text);
        Assert.IsFalse(fixture.Query<Label>(className: "fixture-name").ToList().Last().isElided);
        feed.Read = () => Task.FromException<WatchList>(new HttpRequestException());
        typeof(WatchPage).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(page, null);
        yield return Until(() => status.text == "LAST SCORE");
        Assert.AreEqual("Open match", fixture.Q<Label>(className: "fixture-open").text);
        Assert.IsFalse(fixture.ClassListContains("in-play"));
        feed.Read = () => Task.FromResult(ok);
        Press(Find("watch-retry"));
        yield return Until(() => status.text == "LIVE");
        Assert.AreSame(fixture, page.Q<Button>(className: "fixture"));
        Assert.AreEqual("Watch live", fixture.Q<Label>(className: "fixture-open").text);
    }

    [UnityTest]
    public IEnumerator WatchRetriesInPlaceAndRejectsLateResponses()
    {
        var old = new TaskCompletionSource<WatchList>();
        var feed = new WatchFeed { Read = () => old.Task };
        var page = new WatchPage(feed, _ => { });
        app.ShowPage(0, page);
        yield return null;
        var refresh = typeof(WatchPage).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic);
        refresh.Invoke(page, null);
        Assert.AreEqual(1, feed.Filters.Count, "Periodic refresh must not supersede a slow read");
        feed.Read = () => Task.FromException<WatchList>(new HttpRequestException("Transport trace"));
        page.Q<DropdownField>("watch-kind").index = 2;
        yield return null;
        Assert.AreEqual(DisplayStyle.Flex, page.Q(className: "watch-error").style.display.value);
        StringAssert.Contains("Retrying", page.Q<Label>(className: "watch-error-text").text);
        StringAssert.DoesNotContain("Transport trace", page.Q<Label>(className: "watch-error-text").text);
        var ok = new WatchList();
        ok.Past.Add(new WatchItem { MatchId = "r", HomeName = "Atlas", AwayName = "Rivermere" });
        feed.Read = () => Task.FromResult(ok);
        Press(Find("watch-retry"));
        old.SetResult(new WatchList());
        yield return null;
        Assert.AreEqual("cup", feed.Filters.Last().kind);
        Assert.AreEqual(DisplayStyle.None, page.Q(className: "watch-error").style.display.value);
        var fixture = page.Q<Button>(className: "fixture");
        Assert.NotNull(fixture);
        feed.Read = () => Task.FromException<WatchList>(new HttpRequestException());
        refresh.Invoke(page, null);
        yield return null;
        Assert.AreSame(fixture, page.Q<Button>(className: "fixture"));
        StringAssert.Contains("out of date", page.Q<Label>(className: "watch-error-text").text);
    }

    [UnityTest]
    public IEnumerator FirstClubQuotesTheFullCostAndValidatesBeforePayment()
    {
        offline.Replies["GET /config/countries"] = "[{'code':'ES','name':'Spain'}]";
        offline.Replies["GET /wallet"] = "{'wallet':{'total':10500,'earned':10500,'bought':0}}";
        app.Open("/clubs");
        yield return Until(() => Find("Create Club") != null);
        Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text == "10,500 Tokens"));
        Press(Find("Create Club"));
        yield return Until(() => Find("payment-submit")?.enabledSelf == true);
        var fields = root.Query<TextField>().ToList();
        fields.First().value = "  AB ";
        Press(Find("payment-submit"));
        StringAssert.Contains("club name", root.Q<Label>(className: "field-error").text);
        fields.First().value = "Atlas FC";
        Press(Find("payment-submit"));
        StringAssert.Contains("country", root.Q<Label>(className: "field-error").text);
        root.Q<DropdownField>().index = 0;
        Press(Find("payment-submit"));
        StringAssert.Contains("city", root.Q<Label>(className: "field-error").text);
        fields.Last().value = "Madrid";
        Press(Find("payment-submit"));
        yield return Until(() => Find("confirm-accept") != null);
        Press(Find("Go back"));
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("POST")));
    }

    [UnityTest]
    public IEnumerator OneClubOpensEveryTeamTabDirectlyAndPrioritizesALiveMatch()
    {
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        offline.Replies["GET /fixtures"] = "[{'id':'s','status':'scheduled','kind':'league'}," +
            "{'id':'i','status':'invited','kind':'friendly','home_team_id':'z','away_team_id':'t'}," +
            "{'id':'m','status':'live','kind':'league','home_team_id':'t','away_team_id':'z'}]";
        app.Open("/clubs");
        foreach (var target in new[] { "Players", "Tactics", "Matches", "Training" })
        {
            yield return Until(() => Find("Watch live") != null);
            Assert.NotNull(Find("Invitations (1)"));
            Assert.IsNull(Find("Create Club"));
            Assert.IsNull(root.Q<Button>(className: "team-card"));
            Assert.AreEqual("Home", root.Q<AppFrame>().Section);
            Press(Find("home-" + target.ToLowerInvariant()));
            yield return Until(() => Find("‹  Home") != null);
            Assert.IsTrue(Find(target == "Matches" ? "My matches" : target).ClassListContains("on"));
            Press(Find("‹  Home"));
        }
        yield return Until(() => Find("Club details") != null);
        Assert.IsFalse(offline.Calls.Contains("GET /countries"));
    }

    [UnityTest]
    public IEnumerator WatchLinkReturnsToTheSameUnsavedLineupAndRosterFilter()
    {
        SetUpLineup();
        offline.Replies["GET /watch"] = "{'live':[],'past':[]}";
        yield return OpenLineup();
        var pick = root.Q<LineupSlot>("slot-2");
        pick.Index = 2;
        app.Open("/watch");
        yield return Until(() => Find("Refresh matches") != null);
        Assert.IsTrue(Find("dock-matches").ClassListContains("on"));
        Press(Find("‹  Back to Tactics"));
        yield return null;
        Assert.AreSame(pick, root.Q<LineupSlot>("slot-2"));
        Assert.AreEqual(2, pick.Index);
        Assert.IsTrue(Find("Save").enabledSelf);
        Assert.IsTrue(Find("dock-squad").ClassListContains("on"));
        Press(Find("Players"));
        yield return Until(() => root.Q("roster-search") != null);
        var field = root.Q<TextField>("roster-search");
        field.value = "Costa";
        Press(Find("roster-rest"));
        app.Open("/watch");
        yield return Until(() => Find("‹  Back to Players") != null);
        Press(Find("‹  Back to Players"));
        yield return null;
        Assert.AreSame(field, root.Q("roster-search"));
        Assert.AreEqual("Costa", field.value);
        Assert.IsTrue(Find("roster-rest").ClassListContains("on"));
        Assert.AreEqual(1, root.Query<Button>(className: "squad-card").ToList()
            .Count(b => b.resolvedStyle.display == DisplayStyle.Flex));
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("PUT ")));
    }

    [UnityTest]
    public IEnumerator HomeKeepsActivityClosedAndOpensRealOffersAndCountryStandings()
    {
        SetUpMarket();
        offline.Replies["GET /clubs"] = "[{'id':'c','name':'Atlas FC','country':'ES','teams':[{'id':'t','name':'Atlas FC'}]}]";
        offline.Replies["GET /teams/t"] = "{'id':'t','fit':9,'squad':22}";
        offline.Replies["GET /countries/ES/league"] = "[{'name':'Spain','standings':[{'team_id':'t','position':2}]}]";
        offline.Replies["GET /fixtures"] = "[{'id':'s','status':'scheduled','kickoff_at':'2027-01-02T18:30:00Z'}]";
        app.Open("/clubs");
        yield return Until(() => Find("ES · #2") != null && root.Q(className: "health-alert") != null &&
            root.Q(className: "home-offers")?.childCount > 0);
        StringAssert.Contains("Forfeit", root.Q<Button>(className: "health-alert").text);
        Assert.AreEqual(DisplayStyle.None, root.Q(className: "activity-list").resolvedStyle.display);
        Assert.IsFalse(offline.Calls.Contains("GET /cups"));
        Assert.IsFalse(app.ProgressFor("t").Has(ManagerStep.League));
        Press(Find("club-activity"));
        yield return Until(() => Find("Browse cups") != null);
        Press(root.Q(className: "home-offers").Q<Button>());
        yield return Until(() => Find("Accept") != null);
        Assert.IsTrue(Find("Offers").ClassListContains("on"));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
        app.Open("/leagues");
        yield return Until(() => root.Q(className: "standings") != null);
        Assert.IsTrue(app.ProgressFor("t").Has(ManagerStep.League));
        Assert.IsTrue(Find("My league").ClassListContains("on"));
        Assert.AreEqual(1, root.Query(className: "own-standing").ToList().Count);
        Press(Find("Cups"));
        yield return null;
        Assert.AreEqual(DisplayStyle.Flex, root.Q(className: "cup-section").resolvedStyle.display);
    }

    [UnityTest]
    public IEnumerator WideHomeShowsNearbyTeamsAndLaterMatchesWithoutChangingPhoneDefaults()
    {
        SetUpWallet();
        offline.Replies["GET /clubs"] = "[{'id':'c','country':'NL','teams':[{'id':'t','name':'Atlas FC'}]}]";
        const string league = "GET /countries/NL/league";
        offline.Replies[league] = "[{'standings':[{'team_id':'z','position':1,'name':'Other division'}]}," +
            "{'standings':[" + string.Join(",", Enumerable.Range(1, 8).Reverse().Select(i =>
                "{'position':" + i + ",'name':'Team " + i + "','team_id':'" + (i == 7 ? "t" : i.ToString()) + "'}")) + "]}]";
        const string fixtures = "GET /fixtures";
        offline.Replies[fixtures] = "[" + string.Join(",", Enumerable.Range(1, 5).Reverse().Select(i =>
            "{'id':'" + i + "','home_team_id':'t','away_name':'Opponent " + i +
            "','status':'scheduled','kickoff_at':'2027-01-0" + i + "T12:00:00Z'}")) + "]";
        app.Open("/clubs");
        yield return Until(() => Find("NL · #7") != null && root.Q(className: "home-feature") != null);
        var split = root.Q(className: "home-main").parent;
        var activity = root.Q(className: "activity-list");
        var calendar = root.Q(className: "home-calendar");
        var table = root.Q(className: "home-standings");
        Assert.IsFalse(offline.Calls.Contains("GET /cups"));
        split.style.width = 1100;
        yield return Until(() => table.Q(className: "own-standing") != null &&
            activity.resolvedStyle.display == DisplayStyle.Flex && calendar.layout.height > 0);
        CollectionAssert.AreEqual(new[] { "4", "5", "6", "7", "8" }, table.Query(className: "standing").ToList()
            .Select(row => row.Q<Label>(className: "st-pos").text));
        Assert.AreEqual("7", table.Q(className: "own-standing").Q<Label>(className: "st-pos").text);
        CollectionAssert.AreEqual(new[] { "Opponent 2", "Opponent 3", "Opponent 4" },
            calendar.Query<Label>(className: "home-opponent").ToList().Select(l => l.text));
        var all = Find("All matches  ›");
        all.Focus();
        offline.Replies[fixtures] = offline.Replies[fixtures].Replace("Opponent 2", "New opponent");
        var refresh = app.Fixtures.Read(app.Session, "t");
        yield return Until(() => refresh.IsCompleted && calendar.Q<Label>(className: "home-opponent").text == "New opponent");
        Assert.AreSame(all, root.focusController.focusedElement);
        split.style.width = 360;
        yield return Until(() => table.resolvedStyle.display == DisplayStyle.None &&
            calendar.resolvedStyle.display == DisplayStyle.None && activity.resolvedStyle.display == DisplayStyle.None);
        split.style.width = 1150;
        yield return Until(() => activity.resolvedStyle.display == DisplayStyle.Flex);
        Press(Find("club-activity"));
        yield return Until(() => activity.resolvedStyle.display == DisplayStyle.None);
        Assert.AreEqual(1, offline.Calls.Count(c => c == league));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /cups"));
        Press(all);
        yield return Until(() => Find("My matches")?.ClassListContains("on") == true);
    }

    [UnityTest]
    public IEnumerator WatchPreservesScrollAndSearchOnMarket()
    {
        SetUpMarket();
        offline.Replies["GET /watch"] = "{'live':[],'past':[]}";
        offline.Replies["GET /market/listings"] = "[" + string.Join(",", Enumerable.Range(1, 15)
            .Select(i => "{'id':'" + i + "','seller_club_id':'other','player_name':'Alex Costa','kind':'sale'}")) + "]";
        app.Open("/market");
        yield return Until(() => root.Q("market-search") != null);
        var search = root.Q<TextField>("market-search");
        search.value = "Alex";
        var scroll = search.GetFirstAncestorOfType<ScrollView>();
        yield return Until(() => scroll.verticalScroller.highValue > 300);
        scroll.verticalScroller.value = 250;
        yield return null;
        app.Open("/watch");
        yield return Until(() => Find("‹  Back to Market") != null);
        // Exercise the same shell transition the stadium uses, without starting a live stream.
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var bar = typeof(P11App).GetField("viewerBar", flags).GetValue(app);
        typeof(P11App).GetMethod("Show", flags).Invoke(app, new[] { bar });
        yield return null;
        var frame = root.Q<AppFrame>();
        Assert.IsFalse(frame.Contains(root.panel.Pick(frame.worldBound.center)));
        app.CloseMatch();
        yield return null;
        Press(Find("‹  Back to Market"));
        yield return null;
        yield return null;
        Assert.AreSame(search, root.Q("market-search"));
        Assert.AreEqual(250, scroll.scrollOffset.y, 1);
        Assert.AreEqual("Alex", search.value);
        Press(Find("dock-leagues"));
        yield return null;
        Press(Find("dock-market"));
        yield return Until(() => root.Q<TextField>("market-search") is TextField next &&
            next != search && next.GetFirstAncestorOfType<ScrollView>().scrollOffset.y >= 249);
        Assert.AreEqual("Alex", root.Q<TextField>("market-search").value);
    }

    [UnityTest]
    public IEnumerator FirstClubOpensHomeAndKeepsItsOwnTeamsReachable()
    {
        offline.Replies["GET /clubs/c"] = "{'id':'c','name':'Atlas FC','teams':[{'id':'t','kind':'main','name':'Atlas FC'}," +
            "{'id':'j','kind':'youth','name':'Academy'}]}";
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + ",{'id':'b','name':'United','teams':[]}]";
        offline.Replies["GET /club-balances/c"] = "{'total':500}";
        offline.Replies["GET /clubs/c/signing-offers"] = "{'offers':[]}";
        offline.Replies["GET /prices"] = "{}";
        app.Open("/clubs");
        yield return Until(() => Find("home-players") != null);
        Assert.IsNull(root.Q(className: "club-card"));
        Assert.IsNull(Find("Create Club"));
        StringAssert.Contains("Atlas FC", Find("header-club").tooltip);
        Press(Find("header-club"));
        yield return Until(() => root.Q<Button>(className: "team-card") != null);
        Assert.AreEqual(2, root.Query<Button>().ToList().Count(b => b.ClassListContains("team-card")));
        Assert.IsNull(Find("Create Team"));
        Assert.IsNull(Find("Create youth team"));
    }

    [UnityTest]
    public IEnumerator OnlyTheFirstClubAppearsAcrossManagerScreens()
    {
        SetUpMarket();
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] +
            ",{'id':'a','name':'Aardvark FC','teams':[{'id':'u','kind':'main','name':'Aardvark FC'}]}]";
        offline.Replies["GET /wallet"] = offline.Replies["GET /wallet"].Replace("'clubs':[",
            "'clubs':[{'club_id':'a','total':8000,'earned':5000,'bought':3000},");
        offline.Replies["GET /ledger"] = "[{'id':'1','club_id':'a','reason':'hidden_fee'}," +
            "{'id':'2','club_id':'c','reason':'bonus'},{'id':'3','reason':'purchase'}]";
        offline.Replies["GET /market/listings"] = "[{'id':'other-owned','seller_club_id':'a','player_name':'Hidden Player'," +
            "'status':'open','price':100,'kind':'sale'}," + offline.Replies["GET /market/listings"].Substring(1);
        offline.Replies["GET /watch"] = "{'live':[{'mine':true,'team_id':'u','home_name':'Aardvark FC','away_name':'Away','match_id':'x'}]," +
            "'past':[{'mine':true,'team_id':'t','home_name':'Atlas FC','away_name':'Visitors','match_id':'y'}]}";
        bool Named(string name) => root.Query<Label>().ToList().Any(l => l.text?.Contains(name) == true);
        app.Open("/clubs");
        yield return Until(() => Find("home-players") != null && Named("3,750"));
        StringAssert.Contains("Atlas FC", Find("header-club").tooltip);
        Assert.IsFalse(Named("Aardvark"));
        Press(Find("dock-squad"));
        yield return Until(() => root.Q(className: "squad-card") != null);
        Assert.IsFalse(offline.Calls.Contains("GET /teams/u"));
        app.Open("/clubs/a");
        yield return Until(() => Find("home-players") != null);
        Assert.IsFalse(offline.Calls.Contains("GET /clubs/a"));
        app.Open("/teams/u");
        yield return Until(() => Find("home-players") != null);
        Assert.IsFalse(offline.Calls.Contains("GET /teams/u"));
        app.Open("/wallet");
        yield return Until(() => root.Query(className: "ledger").ToList().Count == 2);
        Assert.AreEqual("Total · 3,750", root.Q<Label>(className: "wallet-combined").text);
        Assert.IsNull(root.Q("transfer-club"));
        Assert.IsFalse(Named("8,000"));
        Assert.IsFalse(Named("Aardvark"));
        app.Open("/market");
        yield return Until(() => Find("market-sales") != null);
        Assert.IsFalse(Named("Hidden Player"));
        Assert.IsFalse(offline.Calls.Contains("GET /market/listings/other-owned/offers"));
        int fixtures = offline.Calls.Count(c => c == "GET /fixtures");
        app.Open("/invitations");
        yield return Until(() => Find("Invite a team") != null && offline.Calls.Count(c => c == "GET /fixtures") > fixtures);
        Assert.AreEqual(fixtures + 1, offline.Calls.Count(c => c == "GET /fixtures"));
        app.Open("/watch");
        yield return Until(() => root.Query<Label>(className: "fixture-name").ToList().Any(l => l.text == "Atlas FC"));
        Assert.IsFalse(Named("Aardvark"));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator FirstClubWithoutATeamKeepsSetupInsteadOfSwitchingToAnotherClub()
    {
        offline.Replies["GET /clubs"] = "[{'id':'c','name':'First','teams':[]}," +
            "{'id':'b','name':'United','teams':[{'id':'u','name':'United'}]}]";
        app.Open("/clubs");
        yield return Until(() => root.Q(className: "club-card") != null);
        Assert.AreEqual(1, root.Query(className: "club-card").ToList().Count);
        StringAssert.Contains("First", Find("header-club").tooltip);
        Assert.IsNull(Find("Create Club"));
        Assert.IsNull(Find("home-players"));
    }

    [UnityTest]
    public IEnumerator FixtureSignalsKeepFocusAndNeverCrossTeamsOrSessions()
    {
        const string key = "GET /fixtures";
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        offline.HoldFixtures = new TaskCompletionSource<HttpResponseMessage>();
        app.Open("/clubs");
        yield return Until(() => offline.Calls.Contains(key));
        Assert.NotNull(Find("home-tactics"));
        var refresh = app.Fixtures.Read(app.Session, "t");
        Assert.AreSame(refresh, app.Fixtures.Read(app.Session, "t"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == key));
        offline.HoldFixtures.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("[{\"id\":\"m\",\"status\":\"live\",\"home_goals\":0}]") });
        offline.HoldFixtures = null;
        yield return Until(() => Find("Watch live") != null);
        var button = Find("Watch live");
        button.Focus();
        offline.Replies[key] = "[{'id':'m','status':'live','home_goals':2}]";
        refresh = app.Fixtures.Read(app.Session, "t");
        yield return Until(() => refresh.IsCompleted && root.Q<Label>(className: "fixture-goals").text == "2");
        Assert.AreSame(button, Find("Watch live"));
        Assert.AreSame(button, root.focusController.focusedElement);
        offline.Replies[key] = "[]";
        refresh = app.Fixtures.Read(app.Session, "other");
        yield return Until(() => refresh.IsCompleted);
        refresh = app.Fixtures.Read(new P11Session("https://offline.invalid", new MemoryTokenStore(), client), "t");
        yield return Until(() => refresh.IsCompleted);
        Assert.AreSame(button, Find("Watch live"));
        offline.Fail.Add(key);
        refresh = app.Fixtures.Read(app.Session, "t");
        yield return Until(() => refresh.IsFaulted && Find("Retry") != null);
        Assert.NotNull(refresh.Exception);
        Assert.AreSame(button, Find("Open match"));
        Assert.AreSame(button, root.focusController.focusedElement);
        Assert.IsNull(Find("Watch live"));
        StringAssert.Contains("LAST SCORE", root.Q<Label>(className: "home-cached").text);
        StringAssert.Contains("Last updated", root.Q<Label>(className: "home-stale").text);
        Assert.AreEqual("2", root.Q<Label>(className: "fixture-goals").text);
        offline.Fail.Clear();
        offline.Replies[key] = "[{'id':'m','status':'live','home_goals':3}]";
        Press(Find("Retry"));
        yield return Until(() => Find("Watch live") != null);
        Assert.AreSame(button, Find("Watch live"));
        Assert.AreEqual("3", root.Q<Label>(className: "fixture-goals").text);
        Assert.IsNull(root.Q(className: "home-cached"));
        offline.Fail.Add(key);
        refresh = app.Fixtures.Read(app.Session, "t");
        yield return Until(() => refresh.IsFaulted && Find("Open match") != null);
        Assert.NotNull(refresh.Exception);
        offline.Fail.Clear();
        offline.Replies[key] = "[{'id':'m','status':'finished','home_goals':2,'away_goals':1}]";
        Press(Find("Retry"));
        yield return Until(() => Find("View results") != null);
        Assert.IsNull(Find("Watch live"));
        Assert.AreEqual(DisplayStyle.None, root.Q(className: "home-offline").style.display.value);
    }

    [UnityTest]
    public IEnumerator SquadLoadsWithoutMatchOrTacticServicesAndTabsRetryLocally()
    {
        offline.Fail.Add("GET /fixtures");
        offline.Fail.Add("GET /config/tactics");
        app.Open("/teams/t");
        yield return Until(() => root.Q(className: "squad-card") != null);
        var roster = root.Q(className: "roster");
        Assert.IsFalse(offline.Calls.Contains("GET /fixtures"));
        Assert.IsFalse(offline.Calls.Contains("GET /config/tactics"));
        Press(Find("Tactics"));
        yield return Until(() => Find("Retry") != null);
        Assert.IsFalse(offline.Calls.Contains("GET /fixtures"));
        offline.Fail.Remove("GET /config/tactics");
        Press(Find("Retry"));
        yield return Until(() => root.Q<TacticsEditor>() != null);
        var editor = root.Q<TacticsEditor>();
        Press(Find("dock-matches"));
        yield return Until(() => Find("Retry") != null);
        Press(Find("dock-squad"));
        Assert.AreSame(roster, root.Q(className: "roster"));
        Assert.IsTrue(Find("Tactics").ClassListContains("on"));
        Press(Find("Players"));
        Assert.AreEqual(DisplayStyle.Flex, roster.GetFirstAncestorOfType<ScrollView>().parent.style.display.value);
        Press(Find("Tactics"));
        Assert.AreSame(editor, root.Q<TacticsEditor>());
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /teams/t/players"));
        Assert.AreEqual(2, offline.Calls.Count(c => c == "GET /config/tactics"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /fixtures"));
    }

    [UnityTest]
    public IEnumerator MatchesAreIndependentOfTheRosterAndStaleReloadsCannotReplaceANewerResult()
    {
        offline.Fail.Add("GET /teams/t/players");
        app.ShowPage(AppFrame.IndexOf("clubs"), new TeamPage(app, "t", 2));
        yield return Until(() => Find("arrange-friendly") != null);
        Assert.IsFalse(offline.Calls.Contains("GET /teams/t/players"));
        Assert.IsFalse(offline.Calls.Contains("GET /config/tactics"));

        var older = new TaskCompletionSource<string>();
        var newer = new TaskCompletionSource<string>();
        int count = 0;
        var page = new Loaded<string>(() => ++count == 1 ? older.Task : newer.Task, value => new Label(value));
        root.Add(page);
        page.Reload();
        newer.SetResult("Just updated");
        yield return Until(() => page.Q<Label>()?.text == "Just updated");
        older.SetException(new System.InvalidOperationException("Stale reply"));
        yield return null;
        yield return null;
        Assert.AreEqual("Just updated", page.Q<Label>().text);
    }

    void SetUpLineup()
    {
        offline.Replies["GET /teams/t"] = "{'id':'t','name':'Atlas FC','club_id':'c','fit':17,'squad':22," +
            "'tactics':{'formation_id':'4-3-3','mentality_id':'steady','players':[" +
            "{'slot':1,'player_id':'1','role_id':'goalkeeper','instruction_id':'stay'}," +
            "{'slot':2,'player_id':'2','role_id':'striker'}]}}";
        offline.Replies["GET /teams/t/players"] = "[" +
            "{'id':'1','shirt_number':1,'first_name':'Sam','last_name':'Park','role_id':'goalkeeper','condition':'800000000'}," +
            "{'id':'2','shirt_number':9,'first_name':'Alex','last_name':'Costa','role_id':'striker','condition':'50000000'}," +
            "{'id':'3','shirt_number':7,'first_name':'Chris','last_name':'Lee','role_id':'striker','condition':'970000000'}]";
        offline.Replies["GET /config/tactics"] = "{'options':{'mentality':[{'id':'steady','name':'Steady'}," +
            "{'id':'attack','name':'Attack'}]},'formation_slots':{'4-3-3':[" +
            "{'slot':1,'role_id':'goalkeeper'},{'slot':2,'role_id':'striker'}]}}";
    }

    void HomeLineup(int size, bool rested = true)
    {
        SetUpLineup();
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        var team = Newtonsoft.Json.Linq.JObject.Parse(offline.Replies["GET /teams/t"]);
        var roster = Newtonsoft.Json.Linq.JArray.Parse(offline.Replies["GET /teams/t/players"]);
        var config = Newtonsoft.Json.Linq.JObject.Parse(offline.Replies["GET /config/tactics"]);
        if (rested)
        {
            roster[1]["condition"] = "100000000";
            team["fit"] = 22;
        }
        for (int i = 3; i <= 11; i++)
        {
            var id = (i + 10).ToString();
            roster.Add(Newtonsoft.Json.Linq.JObject.FromObject(new { id, last_name = "Player" + i, condition = "900000000" }));
            var slot = Newtonsoft.Json.Linq.JObject.FromObject(new { slot = i, role_id = "midfielder" });
            ((Newtonsoft.Json.Linq.JArray)config["formation_slots"]["4-3-3"]).Add(slot.DeepClone());
            slot["player_id"] = id;
            if (i <= size) ((Newtonsoft.Json.Linq.JArray)team["tactics"]["players"]).Add(slot);
        }
        offline.Replies["GET /teams/t"] = team.ToString();
        offline.Replies["GET /teams/t/players"] = roster.ToString();
        offline.Replies["GET /config/tactics"] = config.ToString();
    }

    [UnityTest]
    public IEnumerator HomeVerifiesConditionsAndLinksVacanciesToThePitch()
    {
        HomeLineup(11);
        app.Open("/clubs");
        yield return Until(() => root.Q(className: "ready") != null);
        StringAssert.Contains("11 starters fit", root.Q<Button>(className: "health-alert").text);
        const string roster = "GET /teams/t/players";
        offline.Replies[roster] = offline.Replies[roster].Replace("100000000", "unknown");
        app.Open("/clubs");
        yield return Until(() => root.Q<Button>(className: "health-alert")?.text.Contains("unverified") == true);
        HomeLineup(10);
        app.Open("/clubs");
        yield return Until(() => root.Q<Button>(className: "health-alert")?.text.Contains("10 of 11") == true);
        Press(root.Q<Button>(className: "health-alert"));
        yield return Until(() => root.Q<LineupSlot>("slot-11") != null);
        Assert.AreEqual(-1, root.Q<LineupSlot>("slot-11").Index);
        root.Q<LineupSlot>("slot-2").Index = -1;
        app.Open("/clubs");
        yield return Until(() => root.Q<Button>(className: "health-alert")?.text.Contains("9 of 11") == true);
        StringAssert.Contains("Draft", root.Q<Button>(className: "health-alert").text);
    }

    [UnityTest]
    public IEnumerator DuplicateAssignmentsAndUnavailableRostersNeverShowReady()
    {
        HomeLineup(11);
        const string key = "GET /teams/t";
        var team = Newtonsoft.Json.Linq.JObject.Parse(offline.Replies[key]);
        team["tactics"]["players"][10]["player_id"] = "1";
        offline.Replies[key] = team.ToString();
        app.Open("/clubs");
        yield return Until(() => root.Q<Button>(className: "health-alert")?.text.Contains("unverified") == true);
        Assert.IsNull(root.Q(className: "ready"));
        HomeLineup(11);
        offline.Fail.Add("GET /teams/t/players");
        var previous = root.Q<Button>(className: "health-alert");
        app.Open("/clubs");
        yield return Until(() => previous.panel == null &&
            root.Q<Button>(className: "health-alert")?.text.Contains("unverified") == true);
        Assert.IsNull(root.Q(className: "ready"));
    }

    [UnityTest]
    public IEnumerator HomeComparesTheTiredStarterBeforeAReserveAndRequiresAnExplicitSave()
    {
        HomeLineup(11, false);
        const string roster = "GET /teams/t/players";
        offline.Replies[roster] = "[{'id':'4','last_name':'Bench','role_id':'goalkeeper','condition':'20000000'}," +
            offline.Replies[roster].Substring(1);
        app.Open("/clubs");
        yield return Until(() => root.Q<Button>(className: "health-alert") != null);
        var alert = root.Q<Button>(className: "health-alert");
        StringAssert.Contains("Costa", alert.text);
        Press(alert);
        yield return Until(() => Find("Use in draft") != null);
        StringAssert.Contains("Lee", root.Q<DropdownField>("compare-pick").value);
        Press(Find("Use in draft"));
        Assert.AreEqual(3, root.Q<LineupSlot>("slot-2").Index);
        Assert.IsTrue(Find("Save").enabledSelf);
        app.Open("/clubs");
        yield return Until(() => root.Q<Button>(className: "health-alert") != null);
        var resume = root.Q<Button>(className: "health-alert");
        StringAssert.Contains("Review and save", resume.text);
        Press(resume);
        yield return Until(() => Find("Save")?.enabledSelf == true);
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
        Press(Find("Save"));
        yield return Until(() => offline.LastTactics != null);
        Assert.AreEqual(1, offline.Calls.Count(key => key.StartsWith("PUT ")));
        var body = Newtonsoft.Json.Linq.JObject.Parse(offline.LastTactics);
        Assert.AreEqual("3", (string)body["players"][1]["player_id"]);
        Assert.AreEqual("stay", (string)body["players"][0]["instruction_id"]);
    }

    [UnityTest]
    public IEnumerator ComparisonUsesTargetRoleWeightsAndNeverInventsMissingRatings()
    {
        SetUpLineup();
        offline.Replies["GET /teams/t/players"] = offline.Replies["GET /teams/t/players"]
            .Replace("'id':'2'", "'id':'2','abilities':{'passing':'61000000000','shooting':{'value':'78900000000'}}")
            .Replace("'id':'3'", "'id':'3','abilities':{'passing':'68000000000','shooting':'83000000000','pace':'90000000000'}");
        offline.Replies["GET /config/abilities"] =
            "{'categories':[{'abilities':[{'id':'passing','name':'Passing'},{'id':'shooting','name':'Shooting'}," +
            "{'id':'pace','name':'Pace'}]}],'roles':[{'id':'striker','weights':{'shooting':5,'passing':1}}]}";
        app.ShowPage(7, new TeamPage(app, "t"));
        yield return Until(() => Find("compare-2") != null);
        Press(Find("compare-2"));
        List<string> Values() => root.Q(className: "comparison").Query<Label>().ToList().Select(l => l.text).ToList();
        yield return Until(() => root.Q(className: "comparison") != null && Values().Contains("Shooting") &&
            Values().IndexOf("Shooting") < Values().IndexOf("Passing"));
        var labels = Values();
        CollectionAssert.AreEqual(new[] { "78", "Shooting", "83", "61", "Passing", "68", "–", "Pace", "90" },
            labels.Skip(labels.IndexOf("Shooting") - 1).Take(9));
        Press(Find("Cancel"));
        Assert.IsFalse(Find("Save").enabledSelf);
    }

    [UnityTest]
    public IEnumerator ComparisonSwitchesBothPlayersAndRetainsThePairAcrossProfileReview()
    {
        SetUpLineup();
        offline.Replies["GET /teams/t/players"] = offline.Replies["GET /teams/t/players"].TrimEnd(']') +
            ",{'id':'4','first_name':'Kai','last_name':'Scott','role_id':'goalkeeper','condition':'900000000'}]";
        offline.Replies["GET /players/4"] = "{'id':'4','first_name':'Kai','last_name':'Scott','role_id':'goalkeeper'}";
        app.ShowPage(7, new TeamPage(app, "t"));
        yield return Until(() => Find("compare-2") != null);
        Press(Find("compare-2"));
        yield return Until(() => Find("Use in draft") != null);
        var outgoing = root.Q<DropdownField>("compare-starter");
        var incoming = root.Q<DropdownField>("compare-pick");
        StringAssert.StartsWith("#9 Alex Costa", outgoing.value);
        StringAssert.Contains("Striker slot · 4-3-3", root.Q<Label>(className: "compare-slot").text);
        StringAssert.Contains("Costa needs rest", root.Q<Label>(className: "slot-hint").text);
        outgoing.index = 1;
        StringAssert.Contains("Goalkeeper slot", root.Q<Label>(className: "compare-slot").text);
        StringAssert.Contains("Lee", incoming.value);
        StringAssert.Contains("out of position", root.Q<Label>(className: "slot-hint").text);
        incoming.index = 1;
        Press(Find("replacement-profile"));
        yield return Until(() => offline.Calls.Contains("GET /players/4"));
        Press(Find("Close"));
        Assert.AreEqual(1, incoming.index);
        Assert.AreEqual(1, outgoing.index);
        Press(Find("Use in draft"));
        Assert.AreEqual(3, root.Q<LineupSlot>("slot-1").Index);
        Assert.AreEqual(1, root.Q<LineupSlot>("slot-2").Index);
        Press(Find("Players"));
        Press(Find("compare-4"));
        yield return Until(() => Find("Use in draft") != null);
        StringAssert.Contains("Unsaved lineup", root.Q<Label>(className: "compare-slot").text);
        Press(Find("Cancel"));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator SquadRowsKeepTheirHeightAcrossNamesAndNationalities()
    {
        SetUpLineup();
        offline.Replies["GET /config/nationalities"] =
            "[{'code':'NL','name':'The Netherlands'},{'code':'SI','name':'Slovenia'}]";
        const string roster = "GET /teams/t/players";
        offline.Replies[roster] = offline.Replies[roster]
            .Replace("'Sam'", "'Sam','nationality':'SI'")
            .Replace("'Alex','last_name':'Costa'", "'Mees','last_name':'Van Leeuwen','nationality':'NL'")
            .Replace("'Lee'", "'Van der Meer de la Cruz','nationality':'NL'");
        app.ShowPage(7, new TeamPage(app, "t"));
        yield return Until(() => root.Query<Label>(className: "squad-detail").ToList()
            .Any(l => l.text == "The Netherlands"));
        var grid = root.Q(className: "roster");
        var rows = grid.Query(className: "roster-row").ToList();
        Assert.AreEqual(3, rows.Count);
        foreach (var (width, mode) in new[] { (598, "wide-cards"), (1100, "table-roster"), (358, "stacked-cards") })
        {
            grid.style.width = width;
            yield return Until(() => grid.ClassListContains(mode) && rows[0].layout.height > 0);
            foreach (var row in rows)
            {
                Assert.AreEqual(rows[0].layout.height, row.layout.height, 1f, mode);
                Assert.AreEqual(row.layout.height, row.Q<Button>(className: "link").layout.height, 1f, mode);
                var name = row.Q<Label>(className: "player-name");
                Assert.AreEqual(WhiteSpace.NoWrap, name.resolvedStyle.whiteSpace, mode);
                Assert.LessOrEqual(name.worldBound.xMax, row.Q(className: "col-score").worldBound.xMin, mode);
            }
        }
    }

    [UnityTest]
    public IEnumerator SquadFiltersAndSortsLocallyAndCancelLeavesTheLineupUnchanged()
    {
        SetUpLineup();
        app.ShowPage(7, new TeamPage(app, "t"));
        yield return Until(() => Find("roster-starters") != null);
        var sort = root.Q<DropdownField>("roster-sort");
        sort.index = 1;
        Press(Find("roster-starters"));
        var visible = root.Query<Button>(className: "squad-card").ToList()
            .Where(b => b.style.display.value == DisplayStyle.Flex).ToList();
        Assert.AreEqual(2, visible.Count);
        Assert.AreEqual("Alex Costa", visible[0].Q<Label>(className: "player-name").text);
        Press(Find("roster-bench"));
        root.Q<DropdownField>("roster-role").index = 2;
        root.Q<TextField>("roster-search").value = "#7";
        var line = root.Query(className: "roster-row").ToList().Single(b => b.style.display.value == DisplayStyle.Flex);
        Assert.AreEqual("Chris Lee", line.Q<Label>(className: "player-name").text);
        Press(line.Q<Button>(className: "link"));
        yield return Until(() => Find("Use in draft") != null);
        Press(Find("Cancel"));
        Assert.IsFalse(Find("Save").enabledSelf);
        Assert.AreEqual(1, root.Q<LineupSlot>("slot-2").Index);
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator SystemBackRestoresWatchOriginThenHome()
    {
        SetUpLineup();
        offline.Replies["GET /watch"] = "{'live':[],'past':[]}";
        yield return OpenLineup();
        var pick = root.Q<LineupSlot>("slot-2");
        pick.Index = 2;
        app.Open("/watch");
        yield return Until(() => Find("Refresh matches") != null);
        yield return null;
        Assert.IsTrue(app.GoBack());
        Assert.AreSame(pick, root.Q<LineupSlot>("slot-2"));
        Assert.AreEqual(2, pick.Index);
        Assert.IsTrue(Find("dock-squad").ClassListContains("on"));
        Assert.IsTrue(app.GoBack());
        Assert.IsTrue(Find("dock-clubs").ClassListContains("on"));
        Assert.IsFalse(app.GoBack());
    }

    [UnityTest]
    public IEnumerator FriendliesSeparateRepliesFromSentInvitesAndKeepSetupWhenFixturesFail()
    {
        SetUpWallet();
        offline.Replies["GET /fixtures"] = "[{'id':'s','kind':'friendly','status':'invited','home_team_id':'t','away_team_id':'x','away_name':'Hawks'}," +
            "{'id':'r','kind':'friendly','status':'invited','home_team_id':'y','away_team_id':'t','home_name':'Wolves'}]";
        app.Open("/invitations");
        yield return Until(() => Find("Accept") != null);
        var list = root.Q("invitations");
        CollectionAssert.AreEqual(new[] { "Received", "Sent" }, list.Query<Label>(className: "heading").ToList().Select(l => l.text));
        Assert.AreEqual("Friendlies (1)", Find("match-invitations").text);
        Assert.AreEqual("1 pending", root.Q<Label>(className: "pending-replies").text);
        Assert.NotNull(Find("Withdraw"));
        Assert.NotNull(Find("Match settings"));
        Assert.IsFalse(offline.Calls.Contains("GET /teams/t"));
        offline.Fail.Add("GET /fixtures");
        root.Q<InvitationsPage>().Reload();
        yield return Until(() => Find("Retry") != null);
        Assert.NotNull(Find("Invite a team"));
        offline.Fail.Clear();
        offline.Replies["GET /fixtures"] = "[]";
        Press(Find("Retry"));
        yield return Until(() => root.Q(className: "invitation-empty") != null);
        Assert.AreEqual("Friendlies", Find("match-invitations").text);
        Press(Find("Play a bot now"));
        yield return Until(() => Find("payment-submit") != null);
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator FriendliesWithoutATeamOfferClubSetup()
    {
        offline.Replies["GET /clubs"] = "[]";
        app.Open("/invitations");
        yield return Until(() => Find("Open Home") != null);
        Assert.IsNull(Find("Invite a team"));
        Assert.IsNull(Find("Play a bot now"));
        Assert.IsFalse(offline.Calls.Contains("GET /fixtures"));
    }

    [UnityTest]
    public IEnumerator HeaderOpensWalletDirectlyAndReturnsToTheSamePage()
    {
        SetUpWallet();
        app.Open("/invitations");
        yield return Until(() => Find("Invite a team") != null);
        var origin = root.Q<InvitationsPage>();
        Press(Find("header-wallet"));
        yield return Until(() => Find("wallet-move") != null);
        Assert.IsTrue(Find("header-wallet").ClassListContains("on"));
        Assert.IsNull(root.Q(className: "token-all"));
        Assert.AreEqual("Total · 3,750", root.Q<Label>(className: "wallet-combined").text);
        var field = root.Q<TextField>("transfer-amount");
        var form = root.Q(className: "wallet-transfers");
        yield return Until(() => form.resolvedStyle.display == DisplayStyle.None);
        Press(Find("wallet-move"));
        yield return Until(() => form.resolvedStyle.display == DisplayStyle.Flex);
        field.value = "42";
        Press(Find("wallet-move"));
        Press(Find("wallet-move"));
        Assert.AreEqual("42", field.value);
        Press(Find("‹  Back to Friendlies"));
        Assert.AreSame(origin, root.Q<InvitationsPage>());
        Press(Find("match-watch"));
        yield return Until(() => root.Q<WatchPage>() != null);
        Press(Find("header-wallet"));
        yield return Until(() => Find("wallet-move") != null);
        Assert.IsTrue(app.GoBack());
        Assert.AreSame(origin, root.Q<InvitationsPage>());
        Assert.AreNotEqual(Visibility.Hidden, origin.style.visibility.value);
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator JevChangesOnlyMySideAndARejectedSettingCannotAcceptTheMatch()
    {
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        offline.Replies["GET /fixtures"] = "[{'id':'f','kind':'friendly','status':'invited','home_team_id':'z'," +
            "'home_name':'Guests','away_team_id':'t','home_jev':true,'away_jev':false}]";
        const string setting = "POST /friendlies/f/jev", accept = "POST /friendlies/f/accept";
        offline.Fail.Add(setting);
        app.Open("/invitations");
        yield return Until(() => Find("Accept") != null);
        Press(Find("friendly-f"));
        yield return Until(() => Find("Accept").worldBound.height > 0);
        Press(Find("Accept"));
        var toggle = AppDialog.Host.Q<Toggle>("friendly-jev");
        Assert.IsFalse(toggle.value);
        toggle.value = true;
        Press(Find("Accept", AppDialog.Host));
        yield return Until(() => !string.IsNullOrEmpty(AppDialog.Host.Q<Label>(className: "error")?.text));
        Assert.IsFalse(offline.Calls.Contains(accept));
        var request = Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies[setting]);
        Assert.AreEqual("t", (string)request["team_id"]);
        Assert.IsTrue((bool)request["on"]);
        offline.Fail.Remove(setting);
        offline.Replies[setting] = offline.Replies[accept] = "{}";
        Press(Find("Accept", AppDialog.Host));
        yield return Until(() => offline.Calls.Contains(accept));
        Assert.AreEqual(1, offline.Calls.Count(c => c == accept));
    }

    [UnityTest]
    public IEnumerator NarrowScheduleShowsTwoFixturesBeforeResultsAndKeepsExpansion()
    {
        SetUpLineup();
        foreach (int total in new[] { 0, 2, 7 })
        {
            var future = Enumerable.Range(1, total).Select(i => "{'id':'" + i + "','status':'scheduled','kind':'league'}");
            offline.Replies["GET /fixtures"] = "[" + string.Join(",", future.Append("{'id':'r','status':'finished','kind':'league'}")) + "]";
            var team = new TeamPage(app, "t", 2);
            app.ShowPage(8, team);
            yield return Until(() => Find("Replay", team) != null);
            int Visible() => team.Q(className: "team-agenda").Query(className: "match-row").ToList()
                .Count(row => row.resolvedStyle.display == DisplayStyle.Flex);
            yield return Until(() => Visible() == System.Math.Min(total, 2));
            if (total <= 2) { Assert.IsNull(Find("toggle-upcoming")); continue; }
            var toggle = Find("Show all 7");
            Press(toggle);
            yield return Until(() => Visible() == 7);
            Assert.AreSame(toggle, Find("Show next 2"));
            Press(toggle);
            yield return Until(() => Visible() == 2);
            var split = team.Q(className: "team-schedule").parent;
            split.style.width = 920;
            yield return Until(() => Visible() == 7 && toggle.resolvedStyle.display == DisplayStyle.None);
            split.style.width = 300;
            yield return Until(() => Visible() == 2 && toggle.resolvedStyle.display == DisplayStyle.Flex);
            Press(toggle);
            team.Reload();
            yield return Until(() => toggle.panel == null && Find("Show next 2") != null && Visible() == 7);
        }
    }

    [UnityTest]
    public IEnumerator MatchesOwnsPlayAndWatchAndRestoresFocusAfterReturning()
    {
        SetUpWallet();
        offline.Replies["GET /fixtures"] = "[{'id':'m','status':'live','kind':'league'}]";
        offline.Replies["GET /watch"] = "{'live':[],'past':[]}";
        app.Open("/clubs");
        yield return Until(() => Find("Watch live") != null);
        Assert.IsNull(Find("header-watch"));
        Assert.IsNull(Find("match-play"));
        Assert.IsTrue(root.Q<AppFrame>().ClassListContains("has-live"));
        Press(Find("dock-matches"));
        yield return Until(() => Find("match-play") != null && Find("match-watch") != null);
        var watch = Find("match-watch");
        Assert.IsNull(root.Q(className: "topbar").Q("match-play"));
        // with the dock Play floats over the corner; the heading's own one is for wide windows
        var play = Find("float-play");
        Assert.AreEqual(DisplayStyle.Flex, play.resolvedStyle.display);
        Assert.AreEqual(DisplayStyle.None, Find("match-play").resolvedStyle.display);
        Assert.NotNull(watch.Q(className: "watch-signal"));
        Press(play);
        yield return Until(() => Find("match-invite") != null && Find("match-bot") != null);
        AppDialog.Top.Back();
        Assert.AreSame(play, root.focusController.focusedElement);
        foreach (var choice in new[] { "match-invite", "match-bot" })
        {
            Press(play);
            Press(Find(choice));
            yield return Until(() => Find("payment-submit") != null);
            if (choice == "match-invite") Assert.NotNull(Find("Choose a Club"));
            else Assert.NotNull(AppDialog.Host.Q<TextField>());
            AppDialog.Top.Back();
            Press(Find("Cancel payment"));
            yield return Until(() => AppDialog.Top == null);
        }
        Press(watch);
        yield return Until(() => Find("‹  Back to My matches") != null && Find("Refresh matches") != null);
        Press(Find("‹  Back to My matches"));
        yield return Until(() => root.focusController.focusedElement == watch);
        Assert.AreSame(play, Find("float-play"));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator MatchScheduleSeparatesInvitationsAndOpensTheTeamsTactics()
    {
        SetUpLineup();
        offline.Replies["GET /fixtures"] = "[{'id':'1','status':'scheduled','kind':'league'}," +
            "{'id':'2','status':'invited','kind':'friendly','home_team_id':'z','away_team_id':'t'}," +
            "{'id':'3','status':'invited','kind':'friendly','home_team_id':'t','away_team_id':'y'}," +
            "{'id':'4','status':'finished','kind':'league'}]";
        app.ShowPage(8, new TeamPage(app, "t", 2));
        yield return Until(() => Find("arrange-friendly") != null);
        Assert.AreEqual(2, root.Query(className: "match-row").ToList().Count);
        Assert.AreEqual("Friendlies (1)", Find("match-invitations").text);
        Assert.IsNull(Find("Accept"));
        Press(root.Q(className: "team-agenda").Q<Button>());
        yield return Until(() => root.Q<LineupSlot>("slot-2") != null);
        Assert.IsTrue(Find("dock-squad").ClassListContains("on"));
    }

    IEnumerator OpenLineup()
    {
        app.ShowPage(AppFrame.IndexOf("clubs"), new TeamPage(app, "t", 1, fromHome: true));
        yield return Until(() => root.Q<LineupSlot>("slot-2") != null && Find("Save") != null);
    }

    [UnityTest]
    public IEnumerator DraftSurvivesTabsAndOtherPagesButDiscardNeedsConfirmation()
    {
        SetUpLineup();
        yield return OpenLineup();
        var pick = root.Q<LineupSlot>("slot-2");
        Assert.IsFalse(Find("Save").enabledSelf);
        pick.Index = 2;
        Assert.IsTrue(Find("Save").enabledSelf);
        Press(Find("Players"));
        Press(Find("Tactics"));
        Assert.AreSame(pick, root.Q<LineupSlot>("slot-2"));
        Assert.AreEqual(2, pick.Index);
        app.Open("/players/9");
        yield return Until(() => Find("Release") != null);
        yield return OpenLineup();
        Assert.AreEqual("Unsaved draft restored", root.Q<Label>(className: "draft-message").text);
        Assert.AreEqual(2, root.Q<LineupSlot>("slot-2").Index);
        Press(Find("Discard"));
        Press(Find("Keep editing"));
        yield return null;
        Assert.AreEqual(2, root.Q<LineupSlot>("slot-2").Index);
        Press(Find("Discard"));
        Press(Find("Discard changes"));
        yield return Until(() => root.Q<LineupSlot>("slot-2")?.Index == 1);
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("PUT")));
    }

    [UnityTest]
    public IEnumerator AFailedSaveKeepsTheDraftAndAPendingSaveCannotSubmitTwice()
    {
        SetUpLineup();
        yield return OpenLineup();
        const string key = "PUT /teams/t/tactics";
        var pick = root.Q<LineupSlot>("slot-2");
        pick.Index = 2;
        offline.Fail.Add(key);
        Press(Find("Save"));
        yield return Until(() => offline.Calls.Contains(key) && Find("Save")?.enabledInHierarchy == true);
        Assert.AreEqual(2, pick.Index);
        var body = Newtonsoft.Json.Linq.JObject.Parse(offline.LastTactics);
        Assert.AreEqual("stay", (string)body["players"][0]["instruction_id"]);
        Assert.AreEqual("3", (string)body["players"][1]["player_id"]);
        offline.Fail.Clear();
        offline.HoldSave = new TaskCompletionSource<HttpResponseMessage>();
        Press(Find("Save"));
        yield return Until(() => offline.Calls.Count(c => c == key) == 2);
        Assert.IsFalse(Find("Saving…").enabledSelf);
        Assert.IsFalse(pick.enabledInHierarchy);
        offline.HoldSave.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("{\"id\":\"t\"}") });
        yield return Until(() => pick.enabledInHierarchy);
        Assert.IsFalse(Find("Save").enabledSelf);
        Assert.AreEqual(2, offline.Calls.Count(c => c == key));
    }

    [UnityTest]
    public IEnumerator ChangedServerTacticsRequireAnExplicitChoiceBeforeReplacement()
    {
        SetUpLineup();
        yield return OpenLineup();
        root.Q<LineupSlot>("slot-2").Index = 2;
        offline.Replies["GET /teams/t"] = offline.Replies["GET /teams/t"].Replace("'steady'", "'attack'");
        yield return OpenLineup();
        StringAssert.Contains("elsewhere", root.Q<Label>(className: "draft-message").text);
        Press(Find("Save"));
        Assert.NotNull(Find("Replace tactics"));
        Press(Find("Keep editing"));
        yield return null;
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("PUT")));
        Assert.AreEqual(2, root.Q<LineupSlot>("slot-2").Index);
    }

    [UnityTest]
    public IEnumerator PickingAnotherStarterSwapsThePairAndNeverPostsADuplicate()
    {
        SetUpLineup();
        yield return OpenLineup();
        var keeper = root.Q<LineupSlot>("slot-1");
        var forward = root.Q<LineupSlot>("slot-2");
        Assert.IsTrue(forward.ClassListContains("unfit"));
        Press(keeper);
        Assert.IsNull(Find("pick-1"));
        Assert.NotNull(Find("pick-3"));
        Assert.IsNull(Find("pick-2"));
        Press(Find("Swap starters"));
        Assert.IsTrue(Find("pick-2").Q(className: "slot-fitness").ClassListContains("tired"));
        Press(Find("pick-2"));
        Assert.IsTrue(keeper.ClassListContains("slot-edited") && forward.ClassListContains("slot-edited"));
        Assert.AreEqual(0, forward.Index);
        Assert.IsTrue(keeper.ClassListContains("unfit"));
        Assert.IsFalse(forward.ClassListContains("unfit"));
        Assert.AreEqual("1", forward.Q<Label>(className: "kit-number").text);
        StringAssert.Contains("swapped", root.Q<Label>(className: "draft-message").text);
        offline.Replies["PUT /teams/t/tactics"] = "{'id':'t'}";
        Press(Find("Save"));
        yield return Until(() => offline.LastTactics != null && Find("Save") != null);
        var body = Newtonsoft.Json.Linq.JObject.Parse(offline.LastTactics);
        Assert.AreEqual("2", (string)body["players"][0]["player_id"]);
        Assert.AreEqual("1", (string)body["players"][1]["player_id"]);
        Assert.AreEqual("stay", (string)body["players"][1]["instruction_id"]);
        Assert.AreEqual("striker", (string)body["players"][1]["role_id"]);
        Press(forward);
        Press(Find("Clear position"));
        Assert.IsTrue(forward.ClassListContains("slot-empty"));
        StringAssert.Contains("1/2", root.Q<Label>(className: "draft-message").text);
        Assert.IsTrue(Find("Save").enabledSelf);
        Assert.AreEqual(-1, forward.Index);
        forward.Index = 1;
        Assert.AreEqual(-1, keeper.Index);
        Assert.AreEqual("9", forward.Q<Label>(className: "kit-number").text);
    }

    [UnityTest]
    public IEnumerator ADepartedStarterMustBeClearedOrReplacedBeforeSaving()
    {
        SetUpLineup();
        yield return OpenLineup();
        root.Q<LineupSlot>("slot-2").Index = 2;
        offline.Replies["GET /teams/t/players"] = offline.Replies["GET /teams/t/players"].Replace("'id':'3'", "'id':'4'");
        yield return OpenLineup();
        Assert.IsFalse(Find("Save").enabledSelf);
        StringAssert.Contains("unavailable", root.Q<Label>(className: "draft-message").text);
        root.Q<LineupSlot>("slot-2").Index = 2;
        Assert.IsTrue(Find("Save").enabledSelf);
    }

    [UnityTest]
    public IEnumerator PlannerReadsTheConfiguredPayoutAndKeepsTheListAndDropdownInSync()
    {
        SetUpLineup();
        offline.Replies["GET /config/drills"] = "{'max_minutes':8,'tokens_when_met_item':'skill'," +
            "'purposes':[{'id':'p','name':'Passing','objective':'30 passes'}," +
            "{'id':'s','name':'Shooting','objective':'6 goals'}]}";
        offline.Replies["GET /prices"] = "{'earnings':{'skill':{'win':27},'drill':{'win':15}}}";
        app.ShowPage(7, new TeamPage(app, "t", 3));
        yield return Until(() => root.Q<Label>("drill-reward")?.text.Contains("27 Tokens") == true);
        StringAssert.Contains("Atlas FC", root.Q<Label>("drill-reward").text);
        Assert.AreEqual("Up to 8 min", root.Q<Label>(className: "drill-duration").text);
        Assert.IsFalse(Find("Run the drill").enabledSelf);
        var pick = root.Q<DropdownField>("drill-purpose");
        pick.index = 1;
        Assert.AreEqual("6 goals", root.Q<Label>(className: "drill-objective").text);
        Assert.IsTrue(root.Query<Button>(className: "choice").ToList()[1].ClassListContains("on"));
        Assert.IsTrue(Find("Run the drill").enabledSelf);
        Press(root.Q<Button>(className: "choice"));
        Assert.AreEqual("Passing", pick.value);
        Assert.AreEqual("30 passes", root.Q<Label>(className: "drill-objective").text);
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator UnavailableEarningsDoNotBlockDrillsOrInventAReward()
    {
        SetUpLineup();
        offline.Replies["GET /config/drills"] = "{'tokens_when_met_item':'drill'," +
            "'purposes':[{'id':'p','name':'Passing','objective':'30 passes'}]}";
        offline.Fail.Add("GET /prices");
        offline.Replies["GET /teams/t/players"] = offline.Replies["GET /teams/t/players"].Replace("800000000", "150000000");
        app.ShowPage(7, new TeamPage(app, "t", 3));
        yield return Until(() => offline.Calls.Contains("GET /prices"));
        Press(root.Q<Button>(className: "choice"));
        Assert.IsTrue(Find("Run the drill").enabledSelf);
        var warning = root.Q<Label>(className: "guide-warning");
        StringAssert.Contains("10 condition points", warning.text);
        StringAssert.Contains("1 could drop below 10%", warning.text);
        Assert.IsFalse(root.Q<Label>("drill-reward").text.Any(char.IsDigit));
    }

    [UnityTest]
    public IEnumerator SameCountryTeamsKeepDistinctBadgesOnHomeAndSchedule()
    {
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        offline.Replies["GET /fixtures"] = "[{'id':'m','status':'scheduled','kind':'league'," +
            "'home_team_id':'t','home_name':'Atlas FC','home_country':'ES'," +
            "'away_team_id':'n','away_name':'North City','away_country':'ES'}]";
        app.Open("/clubs");
        yield return Until(() => root.Q(className: "club-initials") != null);
        string[] Initials() => root.Query<Label>(className: "club-initials").ToList().Select(l => l.text).ToArray();
        CollectionAssert.AreEqual(new[] { "AT", "NC" }, Initials());
        Press(Find("home-matches"));
        yield return Until(() => root.Q(className: "team-agenda") != null);
        CollectionAssert.AreEqual(new[] { "AT", "NC" }, Initials());
        Assert.IsNotNull(TeamFlag.Club(null, "Visitor", null).Q(className: "club-initials"));
        Assert.IsTrue(TeamFlag.Club(null, "Visitor", "NL", "{\"background\":\"#d00000\"}").ClassListContains("team-design"));
        Assert.IsFalse(offline.Calls.Contains("GET /teams/n"));
    }

    [UnityTest]
    public IEnumerator TrainingUsesOnlyFitStartersAndAcceptsExactlyTenPercent()
    {
        SetUpLineup();
        offline.Replies["GET /teams/t/players"] = offline.Replies["GET /teams/t/players"]
            .Replace("800000000", "100000000").Replace("50000000", "99999999");
        offline.Replies["GET /config/drills"] = "{'purposes':[{'id':'p','name':'Passing','objective':'30 passes'}]}";
        offline.Replies["POST /drills"] = "{'id':'d','purpose_id':'p','state':'settled','met':true,'successes':30,'attempts':40}";
        app.ShowPage(AppFrame.IndexOf("clubs"), new TeamPage(app, "t", 3));
        yield return Until(() => Find("Run the drill") != null);
        var boxes = root.Query<Toggle>(className: "choice-box").ToList();
        CollectionAssert.AreEqual(new[] { true, false, false }, boxes.Select(b => b.value));
        Assert.IsFalse(boxes[1].enabledInHierarchy);
        Assert.AreEqual("10%", boxes[0].Q<Label>(className: "numeric").text);
        Assert.AreEqual("<10%", boxes[1].Q<Label>(className: "numeric").text);
        Press(root.Q<Button>(className: "choice"));
        Press(Find("All fit"));
        CollectionAssert.AreEqual(new[] { true, false, true }, boxes.Select(b => b.value));
        Press(Find("Clear"));
        Assert.IsFalse(Find("Run the drill").enabledSelf);
        Press(Find("Starters"));
        CollectionAssert.AreEqual(new[] { true, false, false }, boxes.Select(b => b.value));
        Press(Find("Run the drill"));
        yield return Until(() => offline.LastDrill != null);
        var body = Newtonsoft.Json.Linq.JObject.Parse(offline.LastDrill);
        Assert.AreEqual("p", (string)body["purpose_id"]);
        CollectionAssert.AreEqual(new[] { "1" }, body["player_ids"].ToObject<string[]>());
    }

    void SetUpWallet(bool recurring = false)
    {
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        offline.Replies["GET /wallet"] = "{'wallet':{'total':3000,'earned':2500,'bought':500}," +
            "'clubs':[{'club_id':'c','total':750,'earned':150,'bought':600}]" +
            (recurring ? ",'plan':{'amount_eur':20,'status':'active'}" : "") + "}";
        offline.Replies["GET /prices"] = "{'min_purchase_eur':5,'max_purchase_eur':200,'tokens_per_eur':100}";
        offline.Replies["POST /transfers"] = offline.Replies["GET /wallet"];
    }

    [UnityTest]
    public IEnumerator MalformedAmountsStayVisibleAndNeverBecomeARequest()
    {
        SetUpWallet();
        app.Open("/wallet");
        yield return Until(() => Find("Invest") != null);
        Press(Find("wallet-invest"));
        var euros = root.Q<TextField>("euros");
        Press(Find("wallet-move"));
        var tokens = root.Q<TextField>("transfer-amount");
        foreach (string value in new[] { "10.5", "-10", "10,5", "1e2", "+50", "5 0", "0", "9223372036854775808" })
        {
            euros.value = tokens.value = value;
            Assert.AreEqual(value, euros.value);
            Assert.AreEqual(value, tokens.value);
            Assert.IsFalse(Find("Invest").enabledSelf);
            Assert.IsFalse(Find("Set as monthly").enabledSelf);
            Assert.IsFalse(Find("Review transfer").enabledSelf);
        }
        euros.value = "201";
        Assert.IsFalse(Find("Invest").enabledSelf);
        euros.value = "200";
        Assert.IsTrue(Find("Invest").enabledSelf);
        Assert.IsNull(Find("Stop monthly"));
        Press(Find("Invest"));
        Press(Find("Go back"));
        yield return Until(() => Find("Invest") != null);
        Press(Find("Set as monthly"));
        Assert.NotNull(Find("Start monthly"));
        Press(Find("Go back"));
        yield return Until(() => Find("Set as monthly") != null);
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator ConfirmedTransferBindsTheTypeBalanceClubAndDirection()
    {
        SetUpWallet();
        app.Open("/wallet");
        yield return Until(() => Find("Review transfer") != null);
        Assert.IsNull(root.Q<DropdownField>("transfer-club"));
        Press(Find("wallet-move"));
        var tokens = root.Q<TextField>("transfer-amount");
        tokens.value = "600";
        root.Q<DropdownField>("transfer-type").index = 1;
        Assert.IsFalse(Find("Review transfer").enabledSelf, "Only 500 bought Tokens are in the Wallet.");
        root.Q<DropdownField>("transfer-direction").index = 1;
        Press(Find("Review transfer"));
        var detail = root.Q<ConfirmDialog>().Q<Label>(className: "muted").text;
        StringAssert.Contains("Atlas FC to Wallet", detail);
        StringAssert.Contains("600 bought", detail);
        StringAssert.Contains("Wallet  ·  3,600 Tokens", detail);
        StringAssert.Contains("Atlas FC  ·  150 Tokens", detail);
        Press(Find("Go back"));
        yield return Until(() => Find("Review transfer") != null);
        Assert.IsFalse(offline.Calls.Contains("POST /transfers"));
        Press(Find("Review transfer"));
        Press(Find("Move Tokens", AppDialog.Host));
        yield return Until(() => offline.Bodies.ContainsKey("POST /transfers") && root.Q<TextField>("transfer-amount")?.value == "");
        var sent = Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies["POST /transfers"]);
        Assert.AreEqual("wallet", (string)sent["to"]);
        Assert.AreEqual("c", (string)sent["club_id"]);
        Assert.AreEqual(600L, (long)sent["bought"]);
        Assert.Zero((long)sent["earned"]);
        Assert.AreEqual(1, offline.Calls.Count(key => key == "POST /transfers"));
    }

    [UnityTest]
    public IEnumerator MonthlyPlanCancellationAndLostTransferResponsesAreSafe()
    {
        SetUpWallet(recurring: true);
        offline.Fail.Add("POST /transfers");
        app.Open("/wallet");
        yield return Until(() => Find("Stop monthly") != null);
        Assert.IsNull(Find("Set as monthly"));
        Press(Find("Stop monthly"));
        Press(Find("Keep plan"));
        yield return Until(() => Find("Stop monthly") != null);
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("DELETE ")));
        Press(Find("wallet-move"));
        root.Q<TextField>("transfer-amount").value = "10";
        Press(Find("Review transfer"));
        Press(Find("Move Tokens", AppDialog.Host));
        yield return Until(() => Find("Refresh balances") != null);
        Assert.IsFalse(root.Q<TextField>("transfer-amount").enabledInHierarchy);
        Press(Find("Refresh balances"));
        yield return Until(() => Find("Refresh balances") == null);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "POST /transfers"));
    }

    [UnityTest]
    public IEnumerator LoanDaysAndListingPriceUseTheServiceLimits()
    {
        app.Open("/players/9");
        yield return Until(() => Find("List for loan") != null);
        Press(Find("List for loan"));
        var form = root.Q<FormDialog>();
        var submit = Find("Review listing", form);
        var fields = form.Query<TextField>().ToList();
        fields.First().value = "50.5";
        Assert.IsFalse(submit.enabledSelf);
        fields.First().value = "10000001";
        Assert.IsFalse(submit.enabledSelf);
        fields.First().value = "10000000";
        Assert.IsTrue(submit.enabledSelf);
        fields.Last().value = "366";
        Assert.IsFalse(submit.enabledSelf);
        fields.Last().value = "365";
        Assert.IsTrue(submit.enabledSelf);
        Press(Find("Cancel", form));
        Assert.IsTrue(offline.Calls.All(c => c.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator ListingsFilterTheSquadAndReturnToTheNewListing()
    {
        SetUpMarket();
        const string get = "GET /market/listings", post = "POST /market/listings";
        offline.Replies[get] = "[]";
        offline.Replies["GET /teams/t/players"] = "[{'id':'1','club_id':'c','last_name':'Lee','role_id':'striker'}," +
            "{'id':'2','club_id':'c','on_loan_to':'b'},{'id':'3','club_id':'b'}]";
        app.Open("/market");
        yield return Until(() => Find("Listings") != null);
        Press(Find("Listings"));
        Press(Find("Choose player"));
        yield return Until(() => root.Q("listing-player") != null);
        Assert.AreEqual(1, root.Q<DropdownField>("listing-player").choices.Count);
        Press(Find("List for loan"));
        var dialog = root.Q<FormDialog>();
        dialog.Q<TextField>().value = "709";
        StringAssert.Contains("639 Tokens", dialog.Q<Label>("listing-proceeds").text);
        Press(Find("Cancel", dialog));
        Assert.IsFalse(offline.Calls.Contains(post));
        Press(Find("List for sale"));
        dialog = root.Q<FormDialog>();
        dialog.Q<TextField>().value = "700";
        StringAssert.Contains("665 Tokens", dialog.Q<Label>("listing-proceeds").text);
        offline.Replies[post] = "{'id':'new','status':'open','price':700,'player_id':'1','seller_club_id':'c','kind':'sale'}";
        offline.Replies[get] = "[" + offline.Replies[post] + "]";
        Press(Find("Review listing", dialog));
        Assert.IsFalse(offline.Calls.Contains(post));
        StringAssert.Contains("665 Tokens", root.Q<ConfirmDialog>().Q<Label>(className: "muted").text);
        Press(Find("Go back"));
        yield return null;
        Assert.AreEqual("700", dialog.Q<TextField>().value);
        Press(Find("Review listing", dialog));
        Press(Find("confirm-accept"));
        yield return Until(() => Find("Withdraw") != null);
        Assert.IsTrue(Find("Listings").ClassListContains("on"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == post));
        Assert.AreEqual("1", (string)Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies[post])["player_id"]);
        Press(Find("Choose player"));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text?.Contains("No eligible players") == true));
        Assert.IsNull(root.Q("listing-player"));
    }

    [UnityTest]
    public IEnumerator CompetitionsUsesOnlyTheFirstClubsCountryEvenWhenOpenedFromCups()
    {
        offline.Replies["GET /clubs"] = "[{'id':'c','country':'NL','teams':[{'id':'t'}]}," +
            "{'id':'other','country':'DE','teams':[{'id':'other-team'}]}]";
        const string table = "GET /countries/NL/league";
        offline.Replies[table] = "[{'name':'Netherlands','standings':[{'team_id':'t','position':1}]}]";
        var page = new LeaguesPage(app, cups: true);
        app.ShowPage(4, page);
        yield return Until(() => Find("Cups")?.ClassListContains("on") == true);
        Assert.IsFalse(offline.Calls.Any(key => key.StartsWith("GET /countries")));
        Press(Find("My league"));
        yield return Until(() => root.Q(className: "own-standing") != null);
        Assert.IsNull(page.Q<DropdownField>());
        offline.Replies["GET /clubs"] = "[]";
        page.Reload();
        yield return Until(() => Find("Go to Home") != null);
        Assert.IsNull(page.Q(className: "standings"));
        Assert.IsNull(page.Q<DropdownField>());
        CollectionAssert.AreEqual(new[] { table }, offline.Calls.Where(key => key.StartsWith("GET /countries")));
    }

    [UnityTest]
    public IEnumerator LeagueSummaryBannerAndStandingsShareEdgesAndColumns()
    {
        offline.Replies["GET /clubs"] = "[{'id':'c','country':'NL','teams':[{'id':'t'}]}]";
        offline.Replies["GET /countries/NL/league"] = "[{'name':'League 1','level':1,'standings':[" +
            "{'team_id':'z','name':'North City','position':1,'points':6}," +
            "{'team_id':'t','name':'Atlas FC','position':2,'points':3}]}]";
        app.Open("/leagues");
        yield return Until(() => root.Q(className: "own-standing") != null);
        var banner = root.Q(className: "league-banner");
        var summary = root.Q(className: "league-summary");
        var table = root.Q(className: "standings");
        var header = table.Q(className: "standing-head");
        foreach (int width in new[] { 1400, 361 })
        {
            banner.parent.style.width = width;
            yield return Until(() => Mathf.Abs(banner.layout.width - width) < 1);
            foreach (var panel in new[] { summary, table })
            {
                Assert.AreEqual(banner.worldBound.xMin, panel.worldBound.xMin, 1f);
                Assert.AreEqual(banner.worldBound.xMax, panel.worldBound.xMax, 1f);
            }
            foreach (var row in table.Query(className: "standing").ToList())
            {
                Assert.AreEqual(header[0].worldBound.x, row[0].worldBound.x, 1f);
                Assert.AreEqual(header[1][0].worldBound.x, row[1][1].worldBound.x, 1f);
                for (int i = 2; i < header.childCount; i++)
                    Assert.AreEqual(header[i].worldBound.xMax, row[i].worldBound.xMax, 1f);
            }
        }
    }

    [UnityTest]
    public IEnumerator LeagueShowsPublicationGapsAndKeepsTheAssignedCountry()
    {
        const string table = "GET /countries/ES/league";
        offline.Replies["GET /clubs"] = "[{'id':'c','country':'ES','teams':[{'id':'t'}]}]";
        offline.Fail.Add("GET /countries");
        offline.Replies["GET /watch"] = "{'live':[],'past':[]}";
        offline.Replies[table] = "[]";
        app.Open("/leagues");
        yield return Until(() => Find("Refresh standings") != null);
        StringAssert.Contains("No standings", root.Q<Label>(className: "league-summary").text);
        offline.Replies[table] = "[{'name':'Spain','standings':[{'team_id':'z','position':1}]}]";
        Press(Find("Refresh standings"));
        yield return Until(() => root.Q(className: "standings") != null);
        StringAssert.Contains("unconfirmed", root.Q<Label>(className: "league-summary").text);
        Assert.IsNull(root.Q(className: "leagues-page").Q<DropdownField>());
        Press(Find("Cups"));
        Press(Find("My league"));
        Assert.AreEqual(2, offline.Calls.Count(key => key == table));
        Assert.IsFalse(offline.Calls.Contains("GET /countries"));
        offline.Fail.Add(table);
        Press(Find("Refresh standings"));
        yield return Until(() => Find("Retry") != null);
        Assert.IsFalse(app.ProgressFor("t").Has(ManagerStep.League));
        Assert.IsTrue(Find("My league").ClassListContains("on"));
        Assert.IsNull(Find("Refresh standings"));
        Press(Find("Watch our league"));
        yield return Until(() => root.Q("watch-kind") != null);
        Assert.AreEqual("Leagues", root.Q<DropdownField>("watch-kind").value);
        Assert.IsTrue(Find("Mine").ClassListContains("on"));
        Press(Find("‹  Back to Competitions"));
        yield return null;
        Press(Find("Club fixtures"));
        yield return Until(() => Find("My matches") != null);
        Assert.IsTrue(Find("dock-matches").ClassListContains("on"));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator DockRestoresFoldersProfilesAndFiltersWhileExplicitLinksReset()
    {
        SetUpMarket();
        app.Open("/market");
        yield return Until(() => Find("Offers") != null);
        Press(Find("Offers"));
        Press(Find("Sent"));
        Press(Find("dock-leagues"));
        yield return Until(() => Find("Cups") != null);
        Press(Find("Cups"));
        Press(Find("dock-market"));
        yield return Until(() => Find("Sent")?.ClassListContains("on") == true);
        Assert.IsTrue(Find("Offers").ClassListContains("on"));
        Press(Find("dock-leagues"));
        yield return Until(() => Find("Cups")?.ClassListContains("on") == true);
        offline.Replies["GET /teams/t/players"] = "[" + offline.Replies["GET /players/9"] + "]";
        app.Open("/teams/t");
        yield return Until(() => root.Q("roster-search") != null);
        var original = root.Q<TextField>("roster-search");
        original.value = "Costa";
        Press(Find("roster-bench"));
        Press(root.Q<Button>(className: "squad-card"));
        yield return Until(() => Find("‹  Team") != null);
        Press(Find("dock-market"));
        Press(Find("dock-squad"));
        yield return Until(() => Find("‹  Team") != null);
        Press(Find("‹  Team"));
        yield return Until(() => root.Q<TextField>("roster-search") is TextField field && field != original);
        Assert.AreEqual("Costa", root.Q<TextField>("roster-search").value);
        Assert.IsTrue(Find("roster-bench").ClassListContains("on"));
        Press(Find("dock-market"));
        Press(Find("dock-market"));
        yield return Until(() => Find("Browse")?.ClassListContains("on") == true);
        Press(Find("Offers"));
        app.Open("/market");
        yield return Until(() => Find("Browse")?.ClassListContains("on") == true);
    }

    [UnityTest]
    public IEnumerator InvestmentPreviewsFollowTheTierFloorAndCapWithoutChargingOnCancel()
    {
        SetUpWallet();
        offline.Replies["GET /prices"] = "{'min_purchase_eur':5,'max_purchase_eur':200,'tokens_per_eur':70," +
            "'bonus_cap_tokens_month':100,'bonus_ladder':[{'from_eur':20,'bonus_percent':10},{'from_eur':10,'bonus_percent':2.5}]}";
        app.Open("/wallet");
        yield return Until(() => Find("Invest") != null);
        Press(Find("wallet-invest"));
        var amount = root.Q<TextField>("euros");
        string Estimate(VisualElement scope) => scope.Q(className: "investment-preview").Q<Label>().text;
        amount.value = "9";
        Assert.AreEqual("630 Tokens base", Estimate(root));
        amount.value = "10";
        Assert.AreEqual("Up to 717 Tokens", Estimate(root));
        amount.value = "20";
        Assert.AreEqual("Up to 1,500 Tokens", Estimate(root));
        foreach (var action in new[] { "Invest", "Set as monthly" })
        {
            Press(Find(action));
            var dialog = root.Q<ConfirmDialog>();
            Assert.AreEqual("Up to 1,500 Tokens", Estimate(dialog));
            Assert.IsTrue(dialog.Query<Label>().ToList().Any(l => l.text.Contains("remaining monthly allowance")));
            Assert.IsTrue(dialog.Query<Label>().ToList().Any(l => l.text.Contains("Personal Wallet")));
            Press(Find("Go back"));
        }
        amount.value = "x";
        Assert.IsNull(root.Q(className: "investment-preview"));
        Assert.IsFalse(Find("Invest").enabledSelf);
        offline.Replies["GET /prices"] = "{'min_purchase_eur':5,'max_purchase_eur':200}";
        app.Open("/wallet");
        yield return Until(() => amount.panel == null && root.Query<Label>().ToList()
            .Any(l => l.text == "Investment rates unavailable."));
        Assert.IsNull(Find("Invest"));
        Assert.IsNull(root.Q(className: "investment-preview"));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator InvestmentConfirmationsBindAmountAndFrequency()
    {
        SetUpWallet();
        const string checkout = "POST /investments/checkout", plan = "PUT /investments/plan";
        offline.Replies[checkout] = "{'purchase_id':'fake','fake':true,'tokens':500}";
        offline.Replies["POST /investments/fake-pay"] = "{'tokens':500}";
        offline.Replies[plan] = "{'status':'pending','amount_eur':25}";
        app.Open("/wallet");
        yield return Until(() => Find("Invest") != null);
        Press(Find("wallet-invest"));
        var euros = root.Q<TextField>("euros");
        euros.value = "5";
        Press(Find("Invest"));
        Assert.IsFalse(offline.Calls.Contains(checkout));
        Press(Find("Continue"));
        yield return Until(() => offline.Calls.Contains("POST /investments/fake-pay") && euros.panel == null);
        Assert.AreEqual(5L, (long)Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies[checkout])["amount_eur"]);
        Assert.IsFalse(offline.Calls.Contains(plan));
        Press(Find("wallet-invest"));
        // The refreshed wallet can render its disclosure before the prices request finishes.
        yield return Until(() => root.Q<TextField>("euros") != null);
        root.Q<TextField>("euros").value = "25";
        Press(Find("Set as monthly"));
        Press(Find("Start monthly"));
        yield return Until(() => offline.Bodies.ContainsKey(plan));
        Assert.AreEqual(25L, (long)Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies[plan])["amount_eur"]);
        Assert.AreEqual(1, offline.Calls.Count(key => key == plan));
        Assert.AreEqual(1, offline.Calls.Count(key => key == checkout));
    }

    [UnityTest]
    public IEnumerator OpenCupShowsVerifiedPriceAndRemainingPlacesBeforeAnyPayment()
    {
        SetUpWallet();
        offline.Replies["GET /cups"] = "[{'id':'full','status':'open','name':'Full','entries':16,'max_entries':16}," +
            "{'id':'new','status':'open','name':'New','entries':12,'max_entries':16,'fee_item':'cup_entry'}]";
        offline.Replies["GET /prices"] = "{'prices':{'cup_entry':350}}";
        app.ShowPage(4, new LeaguesPage(app, cups: true));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text == "Entry · 350 Tokens"));
        var first = root.Q(className: "cup-card");
        Assert.IsTrue(first.Query<Label>().ToList().Any(l => l.text.Contains("4 places left")));
        Assert.AreEqual(1, root.Query<Button>().ToList().Count(b => b.text == "Review entry"));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator MarketBrowseLeavesActivityToOffersAndListings()
    {
        SetUpMarket();
        app.Open("/market");
        yield return Until(() => root.Q<Label>(className: "bid-total")?.text == "1");
        Assert.IsTrue(Find("Browse").ClassListContains("on"));
        Assert.IsNull(root.Q(className: "market-activity"));
        var search = root.Q<TextField>("market-search");
        search.value = "Costa";
        Press(Find("Offers"));
        Press(Find("Sent"));
        Press(Find("Listings"));
        Press(Find("Review offers  ›"));
        Assert.IsTrue(Find("Offers").ClassListContains("on"));
        Assert.IsTrue(Find("Received").ClassListContains("on"));
        Assert.IsFalse(Find("Sent").ClassListContains("on"));
        Assert.NotNull(Find("Accept"));
        Press(Find("Browse"));
        Assert.AreEqual("Costa", search.value);
        Assert.NotNull(Find("preview-l"));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator PendingBidSurvivesBrowsingAndOpensBeforeListingsWithoutOffers()
    {
        SetUpMarket();
        const string key = "GET /market/listings";
        offline.Replies[key] = "[{'id':'empty','seller_club_id':'c','player_name':'Other','status':'open','price':900}," +
            offline.Replies[key].Substring(1);
        offline.Replies["GET /market/listings/empty/offers"] = "[]";
        app.Open("/market");
        yield return Until(() => Find("market-sales") != null);
        Press(Find("market-sales"));
        yield return Until(() => Find("Accept") != null);
        var first = root.Q(className: "listing-offers").Q<Foldout>();
        Assert.IsTrue(first.value);
        StringAssert.Contains("650 Tokens", first.text);
        app.Open("/market");
        yield return Until(() => Find("market-sales") != null);
        Assert.IsTrue(Find("market-sales").ClassListContains("pending-bids"));
        Assert.AreEqual(1, offline.Calls.Count(call => call == "GET /market/listings/mine/offers"));
        Assert.IsTrue(offline.Calls.All(call => call.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator FasterBidsAppearBeforeASlowListingAndOnlyVerifiedTotalsAreNumbered()
    {
        SetUpMarket();
        const string key = "GET /market/listings";
        offline.Replies[key] = "[{'id':'slow','seller_club_id':'c','player_name':'Other','status':'open','price':900}," +
            offline.Replies[key].Substring(1);
        offline.Replies["GET /clubs/b"] = "{'id':'b','name':'North City'}";
        offline.HoldListing = new TaskCompletionSource<HttpResponseMessage>();
        app.Open("/market");
        yield return Until(() => Find("market-sales") != null);
        Press(Find("market-sales"));
        yield return Until(() => root.Q<Label>(className: "bid-buyer")?.text.Contains("North City") == true);
        Assert.IsTrue(offline.Calls.Contains("GET /market/listings/slow/offers"));
        Assert.AreEqual("!", root.Q<Label>(className: "bid-total").text);
        Assert.NotNull(Find("Accept"));
        offline.HoldListing.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[{'id':'two','price':740,'buyer_club_id':'b','status':'open'}]".Replace((char)39, (char)34))
        });
        yield return Until(() => root.Q<Label>(className: "bid-total").text == "2");
        Assert.AreEqual(2, root.Query<Button>().ToList().Count(b => b.text == "Accept"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /clubs/b"));
        Press(Find("Accept"));
        StringAssert.Contains("North City", root.Q<ConfirmDialog>().Q<Label>(className: "muted").text);
        Press(Find("Go back"));
        yield return null;
        Press(Find("Sent"));
        Assert.AreEqual(DisplayStyle.None, root.Q(className: "received-bids").style.display.value);
        Press(Find("Received"));
        Assert.AreEqual(2, root.Query<Button>().ToList().Count(b => b.text == "Accept"));
        Assert.IsTrue(offline.Calls.All(c => c.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator APartialInboxKeepsThePendingSignalUntilRetryConfirmsZeroOffers()
    {
        SetUpMarket();
        const string key = "GET /market/listings/mine/offers";
        app.Open("/clubs");
        yield return Until(() => root.Q(className: "home-offers")?.childCount > 0);
        offline.Fail.Add(key);
        app.ShowPage(5, new MarketPage(app, "mine"));
        yield return Until(() => Find("Sam Park · Retry offers") != null);
        Assert.AreEqual("!", root.Q<Label>(className: "bid-total").text);
        Assert.IsNull(Find("Accept"));
        offline.Fail.Remove(key);
        offline.Replies[key] = "[]";
        Press(Find("Sam Park · Retry offers"));
        yield return Until(() => root.Q<Label>(className: "inbox-status")?.text == "No open offers.");
        Assert.AreEqual(DisplayStyle.None, root.Q<Label>(className: "bid-total").style.display.value);
        Assert.IsFalse(Find("market-sales").ClassListContains("pending-bids"));
    }

    [UnityTest]
    public IEnumerator CappedListingsShowPresenceWithoutClaimingAnExactCount()
    {
        SetUpMarket();
        const string key = "GET /market/listings";
        var more = Enumerable.Range(0, 198).Select(i =>
            "{'id':'other" + i + "','seller_club_id':'other','status':'open','price':900,'player_name':'Other'}");
        offline.Replies[key] = "[" + string.Join(",", more) + "," + offline.Replies[key].Substring(1);
        app.ShowPage(5, new MarketPage(app, "mine"));
        yield return Until(() => root.Q<Label>(className: "inbox-status")?.text.Contains("latest market") == true);
        Assert.AreEqual("!", root.Q<Label>(className: "bid-total").text);
        Assert.AreEqual(1, offline.Calls.Count(c => c.EndsWith("/offers")));
        Assert.NotNull(Find("Accept"));
    }

    [UnityTest]
    public IEnumerator SigningButtonsStayAlignedWhenPlayerDetailsWrap()
    {
        SetUpMarket();
        offline.Replies["GET /config/countries"] = "[{'code':'NL','name':'The Netherlands'}]";
        offline.Replies["GET /clubs/c/signing-offers"] = "{'offers':[" + string.Join(",",
            new[] { "defensive_midfielder", "winger", "striker", "attacking_midfielder" }.Select((role, i) =>
                "{'offer_id':'" + i + "','total_score':38.5,'best_role_id':'" + role +
                "','player':{'first_name':'James','last_name':'Bakker','age':20,'nationality':'NL'}}")) + "]}";
        app.Open("/market");
        yield return Until(() => Find("Signings") != null);
        Press(Find("Signings"));
        yield return Until(() => root.Q(className: "signing-copy")?.Q<Label>(className: "muted")
            ?.text.Contains("The Netherlands") == true);
        var grid = root.Q(className: "signing-list");
        var buttons = grid.Query<Button>().ToList();
        Assert.AreEqual(4, buttons.Count);
        foreach (int width in new[] { 1050, 320 })
        {
            grid.style.width = width;
            yield return Until(() => Mathf.Abs(grid.layout.width - width) < 1 &&
                (width > 800 ? grid[1].layout.x > 0 : grid[1].layout.x == 0 && grid[0].layout.width <= width));
            for (int i = 0; i < buttons.Count; i++)
            {
                var sign = buttons[i];
                var copy = grid[i].Q(className: "signing-copy");
                Assert.AreEqual("Sign", sign.text);
                Assert.AreEqual(buttons[0].layout.x, sign.layout.x, 1);
                Assert.AreEqual(grid[i].worldBound.center.y, sign.worldBound.center.y, 1);
                Assert.LessOrEqual(copy.worldBound.xMax, sign.worldBound.xMin);
                Assert.LessOrEqual(sign.worldBound.xMax, grid[i].worldBound.xMax);
            }
        }
    }

    void SetUpMarket()
    {
        SetUpWallet();
        offline.Replies["GET /market/listings"] = "[{'id':'l','seller_club_id':'other','player_name':'Alex Costa'," +
            "'player_id':'9','status':'open','price':900,'kind':'loan','loan_days':30}," +
            "{'id':'mine','seller_club_id':'c','player_name':'Sam Park','status':'open','price':700,'kind':'sale'}]";
        offline.Replies["GET /market/listings/mine/offers"] = "[{'id':'offer','price':650,'status':'open','buyer_club_id':'b'}]";
        offline.Replies["POST /market/listings/l/offers"] = "{'id':'sent','status':'open','price':900,'buyer_club_id':'c'}";
    }

    [UnityTest]
    public IEnumerator ChangedFundingRequiresReviewBeforeAnyWalletMovement()
    {
        SetUpMarket();
        app.Open("/market");
        yield return Until(() => Find("Offer") != null);
        Press(Find("Offer"));
        yield return Until(() => Find("Review offer")?.enabledSelf == true);
        Assert.IsNull(root.Q<PaymentDialog>().Q<DropdownField>());
        Assert.IsNull(Find("Pay"));
        Assert.AreSame(Find("Review offer"), Find("payment-submit"));
        StringAssert.Contains("150 Tokens", root.Q<Label>(className: "funding-note").text);
        Press(Find("Review offer"));
        var detail = root.Q<ConfirmDialog>().Q<Label>(className: "muted").text;
        CollectionAssert.AreEqual(new[] { "150 Tokens", "900 Tokens", "900 Tokens", "0 Tokens", "2,850 Tokens" },
            root.Q<ConfirmDialog>().Query<Label>(className: "review-value").ToList().Select(l => l.text));
        foreach (var phrase in new[] { "Alex Costa", "30 days", "Atlas FC", "150 Tokens" })
            StringAssert.Contains(phrase, detail);
        offline.Replies["GET /wallet"] = offline.Replies["GET /wallet"].Replace("750", "700").Replace("600", "550");
        Press(Find("Send offer"));
        yield return Until(() => Find("Review offer")?.enabledSelf == true &&
            root.Q<Label>(className: "funding-note").text.Contains("200 Tokens"));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
        Press(Find("Cancel"));
        Assert.IsNull(root.Q<PaymentDialog>());
    }

    [UnityTest]
    public IEnumerator ChangedProjectedBalanceRequiresReviewEvenWithTheSameTransfer()
    {
        SetUpMarket();
        app.Open("/market");
        yield return Until(() => Find("Offer") != null);
        Press(Find("Offer"));
        yield return Until(() => Find("Review offer")?.enabledSelf == true);
        Press(Find("Review offer"));
        offline.Replies["GET /wallet"] = offline.Replies["GET /wallet"].Replace("3000", "3100").Replace("2500", "2600");
        Press(Find("Send offer"));
        yield return Until(() => Find("Review offer")?.enabledSelf == true &&
            root.Query<Label>().ToList().Any(l => l.text?.Contains("Balances changed") == true));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
        Press(Find("Review offer"));
        Assert.AreEqual("2,950 Tokens", root.Q<ConfirmDialog>().Query<Label>(className: "review-value").ToList().Last().text);
        Press(Find("Go back"));
    }

    [UnityTest]
    public IEnumerator FundedOfferPostsOnlyToTheMarketAndShowsPendingInsteadOfPurchase()
    {
        SetUpMarket();
        offline.Replies["GET /wallet"] = offline.Replies["GET /wallet"].Replace("750", "900").Replace("600", "750");
        app.Open("/market");
        yield return Until(() => Find("Offer") != null);
        Press(Find("Offer"));
        yield return Until(() => Find("Review offer")?.enabledSelf == true);
        Assert.IsNull(root.Q<Label>(className: "funding-note"));
        Press(Find("Review offer"));
        Press(Find("Go back"));
        yield return null;
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
        Press(Find("Review offer"));
        Press(Find("Send offer"));
        yield return Until(() => Find("Offer sent") != null);
        Assert.IsFalse(Find("Offer sent").enabledSelf);
        string offer = offline.Calls.Single(c => c.StartsWith("POST "));
        Assert.AreEqual("POST /market/listings/l/offers", offer);
        var body = Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies[offer]);
        Assert.AreEqual(900L, (long)body["price"]);
        Assert.AreEqual("c", (string)body["club_id"]);
    }

    [UnityTest]
    public IEnumerator SellerSeesTheActualBidAndFeeBeforeAcceptingOrWithdrawing()
    {
        SetUpMarket();
        app.Open("/market");
        yield return Until(() => Find("Withdraw") != null);
        Press(Find("Withdraw"));
        Press(Find("Keep listed"));
        yield return null;
        Press(Find("market-sales"));
        root.Q<Foldout>().value = true;
        yield return Until(() => Find("Accept") != null);
        Press(Find("Accept"));
        string detail = root.Q<ConfirmDialog>().Q<Label>(className: "muted").text;
        StringAssert.Contains("Sam Park", detail);
        StringAssert.Contains("650 Tokens", detail);
        StringAssert.Contains("5%", detail);
        StringAssert.Contains("32 Tokens", detail);
        StringAssert.Contains("618 Tokens", detail);
        Press(Find("Go back"));
        yield return null;
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator OfferFundsOnlyTheApprovedDifferenceAndRechecksBeforeSending()
    {
        SetUpMarket();
        offline.AfterTransfer = "{'wallet':{'total':2850,'earned':2350,'bought':500}," +
            "'clubs':[{'club_id':'c','total':900,'earned':300,'bought':600}]}";
        app.Open("/market");
        yield return Until(() => Find("Offer") != null);
        Press(Find("Offer"));
        yield return Until(() => Find("Review offer")?.enabledSelf == true);
        Press(Find("Review offer"));
        Press(Find("Send offer"));
        yield return Until(() => Find("Offer sent") != null);
        var calls = offline.Calls.ToList();
        var i = calls.IndexOf("POST /transfers");
        Assert.Greater(i, 0);
        Assert.AreEqual("GET /wallet", calls[i + 1]);
        Assert.AreEqual("POST /market/listings/l/offers", calls[i + 2]);
        var transfer = Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies["POST /transfers"]);
        Assert.AreEqual(150L, (long)transfer["earned"]);
        Assert.AreEqual("club", (string)transfer["to"]);
        Assert.AreEqual("c", (string)transfer["club_id"]);
        app.Open("/clubs");
        yield return Until(() => Find("home-players") != null);
        app.Open("/market");
        yield return Until(() => Find("Offer sent") != null);
        Assert.NotNull(root.Q<Foldout>("outgoing"));
        Assert.IsTrue(root.Q<Foldout>("outgoing").Query<Label>().ToList().Any(l => l.text?.Contains("Awaiting seller") == true));
        Assert.AreEqual(2, offline.Calls.Count(c => c.StartsWith("POST ")));
    }

    [UnityTest]
    public IEnumerator ScoutingFiltersStayLocalAndPreviewHasNoSquadActions()
    {
        SetUpMarket();
        app.Open("/market");
        yield return Until(() => Find("preview-l") != null);
        var search = root.Q<TextField>("market-search");
        search.value = "COSTA";
        Assert.IsNull(Find("Withdraw"));
        Press(Find("Sales"));
        Assert.NotNull(Find("Clear filters"));
        Press(Find("Clear filters"));
        Assert.NotNull(Find("Withdraw"));
        Press(Find("Loans"));
        Assert.IsNull(Find("Withdraw"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /market/listings"));
        Assert.IsFalse(offline.Calls.Contains("GET /players/9"));
        int walletReads = offline.Calls.Count(c => c == "GET /wallet");
        var opener = Find("preview-l");
        Press(opener);
        yield return Until(() => root.Q(className: "scout-stats") != null);
        Assert.IsNull(Find("Release"));
        Assert.IsNull(Find("List for sale"));
        Assert.AreEqual(walletReads, offline.Calls.Count(c => c == "GET /wallet"));
        Press(Find("Close", AppDialog.Host));
        yield return null;
        Assert.AreSame(opener, root.focusController.focusedElement);
        Assert.IsTrue(Find("Loans").ClassListContains("on"));
        Press(opener);
        yield return Until(() => Find("Offer", AppDialog.Host) != null);
        Press(Find("Offer", AppDialog.Host));
        yield return Until(() => Find("Review offer")?.enabledSelf == true);
        Assert.IsNull(root.Q(className: "scout-stats"));
        Assert.IsTrue(offline.Calls.All(key => key.StartsWith("GET ")));
    }

    public sealed class MatchConnection : IMatchStream
    {
        public event System.Action<MatchFrame> Frame;
        public event System.Action<string> Ended;
        public bool HasEnded { get; private set; }
        public MatchFrame Next;
        public void Fail(string reason) { HasEnded = true; Ended?.Invoke(reason); }
        public void Pump()
        {
            if (Next == null) return;
            var frame = Next;
            Next = null;
            Frame?.Invoke(frame);
        }
        public void Dispose() { }
    }

    public sealed class MatchConnections : ILiveApi
    {
        public MatchConnection Active;
        public uint Position, Rate;
        public int Opens, Delayed;
        public IMatchStream Watch(string matchId) { Opens++; return Active = new MatchConnection(); }
        public IMatchStream WatchDelayed(string matchId) { Delayed++; return Watch(matchId); }
        public IMatchStream Replay(string matchId, uint fromTick, uint speed)
        {
            Position = fromTick;
            Rate = speed;
            return Watch(matchId);
        }

        public P11Source Create(bool replay, bool delayed = false)
        {
            var previous = ViewerContext.Live;
            try
            {
                ViewerContext.Live = this;
                return P11Source.For("m", replay, delayed, "Atlas FC", "Rivermere");
            }
            finally { ViewerContext.Live = previous; }
        }
    }

    sealed class CommandRecorder : ICommandApi
    {
        public readonly List<(string off, string on)> Pairs = new();
        public Task<CommandAnswer> Substitute(string match, string team, string id, string off, string on)
        {
            Pairs.Add((off, on));
            return Task.FromResult(new CommandAnswer { Accepted = true });
        }
        public Task<CommandAnswer> SetMentality(string match, string team, string id, string tactics, string mentality)
            => throw new System.NotSupportedException();
        public Task<CommandAnswer> SetPlayerText(string match, string team, string id, string player, string text, TextLasts lasts)
            => throw new System.NotSupportedException();
    }

    [UnityTest]
    public IEnumerator SubstitutionRequiresTheReviewedPairToRemainEligible()
    {
        SetUpLineup();
        offline.Replies["GET /live/matches/m"] = "{'entered':['1','2','3']}";
        var source = new MatchConnections().Create(false);
        var frame = new MatchFrame { MatchId = "m", Phase = Phase.FirstHalf };
        frame.Players.Add(new PlayerFrame { PlayerId = "2" });
        typeof(P11Source).GetProperty("Latest").SetValue(source, frame);
        var calls = new CommandRecorder();
        var panel = new CommandsPanel(calls, app.Session.Api, () => source, "m", "t");
        root.Add(panel);
        yield return Until(() => Find("Review substitution") != null);
        void Pick(string name, int i)
        {
            var head = Find("player-pick-" + name);
            Press(head);
            Press(head.parent.Q(className: "player-pick-list").Query<Button>().ToList()[i]);
        }
        Assert.IsFalse(Find("Review substitution").enabledSelf);
        Pick("off", 0);
        Pick("on", 1);
        Press(Find("Review substitution"));
        string detail = root.Q<ConfirmDialog>().Q<Label>(className: "muted").text;
        StringAssert.Contains("Alex Costa", detail);
        StringAssert.Contains("Chris Lee", detail);
        Press(Find("Go back"));
        yield return Until(() => Find("Review substitution")?.enabledSelf == true);
        Assert.IsEmpty(calls.Pairs);
        Press(Find("Review substitution"));
        frame.Players.Add(new PlayerFrame { PlayerId = "3" });
        Press(Find("confirm-accept"));
        yield return null;
        Assert.IsEmpty(calls.Pairs);
        Pick("off", 0);
        Pick("on", 0);
        Press(Find("Review substitution"));
        Press(Find("confirm-accept"));
        yield return Until(() => calls.Pairs.Count > 0);
        Assert.AreEqual(("2", "1"), calls.Pairs.Single());
        Assert.IsTrue(Notices.All.Any(n => n.Title.Contains("next stoppage")));
        Assert.IsFalse(Notices.All.Any(n => n.Title.Contains("from tick")));
    }

    [Test]
    public void ReplayRetryKeepsSpeedAndPositionAndIgnoresDisconnectedStreams()
    {
        var connections = new MatchConnections();
        var source = connections.Create(true);
        var run = source.Run();
        Assert.IsTrue(run.MoveNext());
        source.Seek(123400);
        source.Speed = 4;
        var failed = connections.Active;
        failed.Fail("disconnected");
        Assert.IsTrue(run.MoveNext());
        Assert.IsNotNull(source.Error);
        source.Retry();
        Assert.AreEqual(1234u, connections.Position);
        Assert.AreEqual(4u, connections.Rate);
        failed.Fail("late failure");
        failed.Next = new MatchFrame { Tick = 1 };
        failed.Pump();
        Assert.IsNull(source.Latest);
        Assert.IsNull(source.Error);
        connections.Active.Next = new MatchFrame { Tick = 1240, ClockMs = 124000, Phase = Phase.FirstHalf };
        Assert.IsTrue(run.MoveNext());
        Assert.IsNotNull(source.Sample(0));
        connections.Active.Fail("connection lost again");
        source.Retry();
        Assert.AreEqual(1240u, connections.Position);
        connections.Active.Next = new MatchFrame { Tick = 9000, Phase = Phase.Finished };
        Assert.IsTrue(run.MoveNext());
        connections.Active.Fail(null);
        Assert.IsNull(source.Error);
        Assert.IsTrue(run.MoveNext());
        source.Seek(0);
        connections.Active.Next = new MatchFrame { Tick = 0 };
        Assert.IsTrue(run.MoveNext());
        Assert.Zero(source.Latest.Tick);
        source.Stop();
        Assert.IsFalse(run.MoveNext());
    }

    [UnityTest]
    public IEnumerator EmptyLiveFeedOffersSafeRetryAndBackWithoutLeakingRawErrors()
    {
        var previous = ViewerContext.Inspected;
        var connections = new MatchConnections();
        var source = connections.Create(false, delayed: true);
        var run = source.Run();
        bool back = false;
        var viewer = new ViewerOverlay(() => source, () => back = true);
        root.Add(viewer);
        try
        {
            viewer.Open(new MatchInfo { MatchId = "m", HomeName = "Atlas FC", AwayName = "Rivermere" }, false);
            run.MoveNext();
            connections.Active.Fail(null);
            var prompt = viewer.Q(className: "viewer-recovery");
            yield return Until(() => prompt.style.display == DisplayStyle.Flex);
            Press(Find("Retry", prompt));
            Assert.AreEqual(2, connections.Delayed);
            Assert.AreEqual(DisplayStyle.None, prompt.style.display.value);
            connections.Active.Fail("private transport detail");
            yield return Until(() => prompt.style.display == DisplayStyle.Flex);
            Assert.IsFalse(viewer.Query<Label>().ToList().Any(l => l.text?.Contains("private transport") == true));
            Press(Find("Back", prompt));
            Assert.IsTrue(back);
            Assert.AreEqual(2, connections.Opens);
        }
        finally
        {
            source.Stop();
            viewer.RemoveFromHierarchy();
            ViewerContext.Inspected = previous;
        }
    }

    [UnityTest]
    public IEnumerator RememberPasswordRequiresOptInAndSuccessfulSignIn()
    {
        const string url = "https://offline.invalid";
        var store = new MemoryTokenStore();
        string refusal = null;
        int attempts = 0;
        var page = new SignInPage(url + "/", store, (server, user, secret) =>
        {
            attempts++;
            return Task.FromResult(refusal);
        });
        root.Add(page);
        var remember = page.Q<Toggle>("remember-password");
        yield return Until(() => remember.enabledSelf);
        Assert.IsFalse(remember.value);
        var fields = page.Query<TextField>().ToList();
        fields[0].value = "coach";
        fields[1].value = "test only";
        Press(Find("Sign in"));
        yield return Until(() => attempts == 1);
        Assert.IsNull(store.Load(url));
        page.RemoveFromHierarchy();

        refusal = "Sign-in failed";
        page = new SignInPage(url + "/", store, (server, user, secret) => Task.FromResult(refusal));
        root.Add(page);
        remember = page.Q<Toggle>("remember-password");
        yield return Until(() => remember.enabledSelf);
        fields = page.Query<TextField>().ToList();
        fields[0].value = " coach ";
        fields[1].value = " test only ";
        remember.value = true;
        Press(Find("Sign in"));
        yield return Until(() => Find("Sign in")?.enabledSelf == true);
        Assert.IsNull(store.Load(url));
        refusal = null;
        Press(Find("Sign in"));
        yield return Until(() => store.Load(url) != null);
        Assert.AreEqual(("coach", " test only "), SavedLogin.Read(store, url));
        Assert.IsTrue(string.IsNullOrEmpty(fields[1].value));
    }

    [UnityTest]
    public IEnumerator RememberedSignInIsScopedToTheServerAndNeverRevealsTheStoredPassword()
    {
        const string url = "https://offline.invalid";
        var store = new MemoryTokenStore();
        SavedLogin.Save(store, url, "coach", "test only");
        SavedLogin.Save(store, P11App.LocalServer, "other", "local only");
        int attempts = 0;
        var page = new SignInPage(url, store, (server, user, secret) =>
        {
            attempts++;
            return Task.FromResult(server == url && user == "coach" && secret == "test only" ? "Refused" : "Unexpected");
        });
        root.Add(page);
        var remember = page.Q<Toggle>("remember-password");
        var fields = page.Query<TextField>().ToList();
        var login = fields[0];
        var password = fields[1];
        yield return Until(() => remember.value);
        Assert.AreEqual("coach", login.value);
        Assert.IsTrue(string.IsNullOrEmpty(password.value));
        Assert.IsFalse(Find("toggle-password").enabledSelf);
        Press(Find("Sign in"));
        yield return Until(() => page.Q<Label>("signin-error").text == "Refused");
        Assert.IsTrue(Find("toggle-password").enabledSelf);
        password.value = "replacement";
        Press(Find("toggle-password"));
        var serverChoice = page.Q<DropdownField>();
        serverChoice.value = P11App.LocalServer;
        yield return Until(() => login.value == "other");
        Assert.IsTrue(password.isPasswordField);
        Assert.IsTrue(string.IsNullOrEmpty(password.value));
        login.value = "different";
        Assert.IsFalse(remember.value);
        Press(Find("Sign in"));
        Assert.AreEqual(1, attempts);
        serverChoice.value = url;
        yield return Until(() => login.value == "coach");
        remember.value = false;
        yield return Until(() => remember.enabledSelf);
        Assert.IsNull(store.Load(url));
        Assert.IsNotNull(store.Load(P11App.LocalServer));
        Assert.IsTrue(string.IsNullOrEmpty(password.value));
        Press(Find("Sign in"));
        Assert.AreEqual(1, attempts);
    }

    [UnityTest]
    public IEnumerator SignInValidatesLocallyAndLeavesTheSelectedAddressUntouched()
    {
        // Use an unconfigured app. Validation must stop before any credential request.
        var page = new SignInPage(null, P11App.LocalServer, "Couldn’t restore your session.");
        root.Add(page);
        var error = page.Q<Label>("signin-error");
        var fields = page.Query<TextField>().ToList();
        var login = fields[0];
        var password = fields[1];
        Assert.AreEqual(P11App.LocalServer, page.Q<DropdownField>().value);
        StringAssert.Contains("restore", error.text);
        login.value = " ";
        Press(Find("Sign in"));
        StringAssert.Contains("username", error.text);
        login.value = "coach";
        Assert.AreEqual(DisplayStyle.None, error.style.display.value);
        Press(Find("Sign in"));
        StringAssert.Contains("password", error.text);
        password.value = "sample";
        Assert.IsTrue(password.isPasswordField);
        var toggle = page.Q<Button>("toggle-password");
        Assert.IsTrue(string.IsNullOrEmpty(toggle.text));
        Assert.AreEqual("Show password", toggle.tooltip);
        Press(toggle);
        Assert.IsFalse(password.isPasswordField);
        Assert.AreEqual("Hide password", toggle.tooltip);
        Press(toggle);
        Assert.IsTrue(password.isPasswordField);
        Assert.AreEqual("Show password", toggle.tooltip);
        Assert.AreEqual("sample", password.value);
        foreach (var size in new[] { (320, 480), (740, 360), (1600, 900) })
        {
            root.EnableInClassList("phone", size.Item1 < 800);
            page.style.width = size.Item1;
            page.style.height = size.Item2;
            page.style.flexShrink = 0;
            password.Focus();
            yield return Until(() => Mathf.Abs(page.layout.width - size.Item1) < 1);
            var input = password.Q(className: "unity-text-field__input");
            var user = login.Q(className: "unity-text-field__input").worldBound;
            var bounds = input.worldBound;
            Assert.AreEqual(user.xMin, bounds.xMin, 1);
            Assert.AreEqual(user.xMax, bounds.xMax, 1);
            Assert.AreEqual(bounds.xMax, toggle.worldBound.xMax, 1);
            Assert.AreEqual(bounds.center.y, toggle.worldBound.center.y, 1);
            Assert.GreaterOrEqual(toggle.layout.height, P11Design.Target);
            Assert.GreaterOrEqual(input.resolvedStyle.paddingRight, toggle.layout.width);
        }
    }

    [UnityTest]
    public IEnumerator SigningOutOfflineClearsLocalStateAndCancelsPendingQuestions()
    {
        const string server = "https://offline.invalid";
        var memory = new MemoryTokenStore();
        memory.Save(server, "offline-example");
        var session = new P11Session(server, memory, client);
        typeof(P11App).GetProperty("Session").SetValue(app, session);
        app.Open("/players/9");
        yield return Until(() => Find("Release") != null);
        var pending = ConfirmDialog.Ask("Discard example?", "Offline test");
        Assert.IsFalse(pending.IsCompleted);
        offline.Disconnected = true;
        app.SignOut();
        yield return Until(() => pending.IsCompleted && root.Q<SignInPage>() != null);
        Assert.IsFalse(pending.Result);
        Assert.IsNull(memory.Load(server));
        Assert.IsNull(session.AccessToken);
        Assert.Zero(AppDialog.Host.childCount);
        Assert.IsNull(root.Q<AppFrame>());
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("POST ")));
        StringAssert.Contains("confirmed", root.Q<Label>("signin-error").text);
    }

    [UnityTest]
    public IEnumerator PaidClubSetupSurvivesNavigationAndAServiceOutage()
    {
        offline.Replies["GET /config/countries"] = "[{'code':'ES','name':'Spain'}]";
        offline.Fail.Add("GET /countries");
        offline.Replies["GET /wallet"] = "{'wallet':{'total':10500,'earned':10500,'bought':0}}";
        offline.Replies["POST /clubs"] = "{'saga_id':'s','status':'pending'}";
        offline.Fail.Add("GET /sagas/s");
        app.Open("/clubs");
        yield return Until(() => Find("Create Club") != null);
        Press(Find("Create Club"));
        yield return Until(() => Find("payment-submit")?.enabledSelf == true);
        var fields = root.Query<TextField>().ToList();
        fields.First().value = "  Atlas FC ";
        root.Q<DropdownField>().index = 0;
        fields.Last().value = " Madrid ";
        Press(Find("payment-submit"));
        yield return Until(() => Find("confirm-accept") != null);
        Press(Find("confirm-accept"));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text.Contains("No need to pay again")));
        var sent = Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies["POST /clubs"]);
        Assert.AreEqual("Atlas FC", (string)sent["name"]);
        Assert.AreEqual("Madrid", (string)sent["city"]);
        Assert.AreEqual("ES", (string)sent["country"]);
        Assert.IsNull(Find("Create Club"));
        Press(Find("Watch matches"));
        offline.Fail.Clear();
        offline.Replies["GET /sagas/s"] = "{'state':'running'}";
        app.Open("/clubs");
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text.Contains("Setup is in progress")));
        Assert.IsNull(Find("Create Club"));
        offline.Replies["GET /sagas/s"] = "{'state':'done'}";
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        Press(Find("Check status"));
        yield return Until(() => Find("home-players") != null);
        Press(Find("home-players"));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text.Contains("Park")));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "POST /clubs"));
    }

    [UnityTest]
    public IEnumerator TrainingRestoresProgressIndependentlyAndOnlyConfirmsSettledRewards()
    {
        SetUpLineup();
        offline.Replies["GET /config/drills"] = "{'purposes':[{'id':'p','name':'Passing','objective':'30 passes'}]}";
        offline.Replies["POST /drills"] = "{'id':'d','purpose_id':'p','state':'running','ends_at':'2026-12-31T12:15:00Z'}";
        offline.Fail.Add("GET /drills/d");
        void Drill() => app.ShowPage(AppFrame.IndexOf("clubs"), new TeamPage(app, "t", 3));
        bool Has(string value) => root.Query<Label>().ToList().Any(l => l.text?.Contains(value) == true);
        Drill();
        yield return Until(() => Find("Run the drill") != null);
        Press(root.Q<Button>(className: "choice"));
        Press(Find("Run the drill"));
        yield return Until(() => Has("IN PROGRESS"));
        Assert.IsNull(Find("Run the drill"));
        offline.Fail.Add("GET /config/drills");
        offline.Fail.Add("GET /teams/t/players");
        Drill();
        yield return Until(() => Has("IN PROGRESS") && Has("Passing") && offline.Calls.Contains("GET /drills/d") &&
            root.Q(className: "training-stale")?.style.display.value == DisplayStyle.Flex);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /config/drills"));
        var card = root.Q(className: "training-card");
        Assert.AreEqual("30 passes", card.Q<Label>(className: "drill-goal").text);
        CollectionAssert.AreEqual(new[] { "#1 Sam Park" }, card.Query<Label>(className: "trained-player").ToList().Select(l => l.text));
        var participant = card.Q<Button>("participant-1");
        Assert.IsTrue(participant.Query<Label>().ToList().Any(l => l.text == "Goalkeeper"));
        Assert.AreEqual("80%", participant.Q<Label>(className: "numeric").text);
        card.Q<Foldout>().value = true;
        offline.Fail.Clear();
        offline.Replies["GET /drills/d"] = "{'id':'d','state':'finished','met':true,'successes':34,'attempts':40}";
        Press(Find("Check again"));
        yield return Until(() => Has("Applying rewards"));
        Assert.IsTrue(app.ProgressFor("t").Has(ManagerStep.Drill));
        Assert.IsTrue(Has("34 of 40"));
        Assert.IsFalse(Has("Check the ledger for any club reward"));
        Assert.AreSame(card, root.Q(className: "training-card"));
        Assert.IsTrue(card.Q<Foldout>().value);
        offline.Replies["GET /drills/d"] = offline.Replies["GET /drills/d"].Replace("finished","settled");
        Press(Find("Check rewards"));
        yield return Until(() => Has("Check the ledger for any club reward"));
        Assert.AreSame(card, root.Q(className: "training-card"));
        Assert.AreEqual(DisplayStyle.None, Find("Check rewards").style.display.value);
        Drill();
        yield return Until(() => Has("Check the ledger for any club reward"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "POST /drills"));
        Assert.AreEqual(3, offline.Calls.Count(c => c == "GET /drills/d"));
        Press(Find("Plan another drill"));
        yield return Until(() => Find("Run the drill") != null);
        Press(Find("‹  Drill progress"));
        yield return Until(() => Has("Check the ledger for any club reward"));
        Assert.AreEqual(3, offline.Calls.Count(c => c == "GET /drills/d"));
    }

    [UnityTest]
    public IEnumerator TrainingShowsElapsedTimeAndKeepsTheOriginalGroupWhenTacticsChange()
    {
        SetUpLineup();
        offline.Replies["GET /config/drills"] = "{'purposes':[{'id':'p','name':'Passing','objective':'30 passes'}]}";
        var now = System.DateTime.UtcNow;
        offline.Replies["POST /drills"] = "{'id':'a','state':'running','started_at':'" +
            now.AddMinutes(-4).ToString("o") + "','ends_at':'" + now.AddMinutes(6).ToString("o") + "'}";
        offline.Replies["PUT /teams/t/tactics"] = "{'id':'t'}";
        app.ShowPage(7, new TeamPage(app, "t", 3));
        yield return Until(() => Find("Run the drill") != null);
        Press(root.Q<Button>(className: "choice"));
        Press(Find("Run the drill"));
        yield return Until(() => Find("Review tactics") != null);
        var fill = root.Q(className: "drill-elapsed");
        Assert.That(fill.style.width.value.value, Is.InRange(39f, 42f));
        bool Summary(string text) => root.Q(className: "saved-starters").Query<Label>().ToList()
            .Any(l => l.text?.Contains(text) == true);
        yield return Until(() => Summary("1 of 2 starters fit"));
        Assert.IsTrue(Summary("Alex Costa needs rest"));
        Press(Find("Review tactics"));
        yield return Until(() => root.Q<LineupSlot>("slot-2") != null);
        root.Q<LineupSlot>("slot-2").Index = 2;
        Press(Find("Training"));
        Assert.IsTrue(Summary("1 of 2 starters fit"));
        Press(Find("Review tactics"));
        Press(Find("Save"));
        yield return Until(() => Summary("2 of 2 starters fit"));
        Press(Find("Training"));
        Assert.IsNotNull(Find("participant-1"));
        Assert.IsNull(Find("participant-3"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "POST /drills"));
    }

    [UnityTest]
    public IEnumerator PlanningAnotherDrillKeepsBothRunningResults()
    {
        SetUpLineup();
        offline.Replies["GET /config/drills"] = "{'purposes':[{'id':'p','name':'Passing','objective':'30 passes'}]}";
        offline.Replies["POST /drills"] = "{'id':'a','purpose_id':'p','state':'running'}";
        app.ShowPage(AppFrame.IndexOf("clubs"), new TeamPage(app, "t", 3));
        yield return Until(() => Find("Run the drill") != null);
        Press(root.Q<Button>(className: "choice"));
        Press(Find("Run the drill"));
        yield return Until(() => Find("Plan another drill")?.enabledSelf == true);
        Press(Find("Plan another drill"));
        offline.Replies["POST /drills"] = "{'id':'b','purpose_id':'p','state':'running'}";
        yield return Until(() => Find("Run the drill")?.enabledSelf == true);
        Press(Find("Run the drill"));
        yield return Until(() => root.Query(className: "training-card").ToList().Count == 2);
        offline.Replies["GET /drills/a"] = "{'id':'a','state':'settled','met':false,'successes':24,'attempts':40}";
        offline.Replies["GET /drills/b"] = "{'id':'b','state':'running'}";
        app.ShowPage(AppFrame.IndexOf("clubs"), new TeamPage(app, "t", 3));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text == "OBJECTIVE MISSED"));
        Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text == "IN PROGRESS"));
        Assert.IsFalse(root.Query<Label>().ToList().Any(l => l.text?.Contains("Check the ledger for any club reward") == true));
        Assert.AreEqual(2, offline.Calls.Count(c => c == "POST /drills"));
    }

    [UnityTest]
    public IEnumerator ClubSetupRepricesBeforeSubmissionAndKeepsTheManagersFields()
    {
        offline.Replies["GET /config/countries"] = "[{'code':'ES','name':'Spain'}]";
        offline.Replies["GET /wallet"] = "{'wallet':{'total':50000,'earned':50000,'bought':0}}";
        offline.Replies["GET /prices"] = "{'prices':{'club':7100,'team':3500}}";
        app.Open("/clubs");
        yield return Until(() => Find("Create Club") != null);
        Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text == "10,600 Tokens"));
        Press(Find("Create Club"));
        yield return Until(() => Find("payment-submit")?.enabledSelf == true);
        var fields = root.Query<TextField>().ToList();
        fields.First().value = "Atlas FC";
        root.Q<DropdownField>().index = 0;
        fields.Last().value = "Madrid";
        Press(Find("payment-submit"));
        yield return Until(() => Find("confirm-accept") != null);
        offline.Replies["GET /prices"] = "{'prices':{'club':7100,'team':4100}}";
        Press(Find("confirm-accept"));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text?.Contains("price changed") == true)
            && Find("payment-submit")?.enabledSelf == true);
        Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text == "11,200 Tokens"));
        Assert.AreEqual("Atlas FC", root.Query<TextField>().ToList().First().value);
        Assert.AreEqual("Madrid", root.Query<TextField>().ToList().Last().value);
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("POST")));
        Press(Find("payment-submit"));
        yield return Until(() => Find("confirm-accept") != null);
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        Press(Find("confirm-accept"));
        yield return Until(() => Find("home-players") != null);
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("POST")));
    }

    [UnityTest]
    public IEnumerator MissingTeamPriceLeavesWatchAndWalletAccessibleWithoutOfferingACheapClub()
    {
        offline.Replies["GET /config/countries"] = "[{'code':'ES','name':'Spain'}]";
        offline.Replies["GET /prices"] = "{'prices':{'club':7000,'team':'unknown'}}";
        app.Open("/clubs");
        yield return Until(() => Find("Retry") != null);
        Assert.IsNull(Find("Create Club"));
        Assert.NotNull(Find("Watch matches"));
        Assert.NotNull(Find("Open Wallet"));
        offline.Replies["GET /prices"] = "{'prices':{'club':7000,'team':3500}}";
        Press(Find("Retry"));
        yield return Until(() => Find("Create Club") != null);
    }

    [Test]
    public void LocalKickoffAndDrillEndAgreeWithZonedAndDecodedUtcValues()
    {
        var utc = new System.DateTimeOffset(2026, 12, 31, 13, 30, 0, System.TimeSpan.Zero);
        var expected = utc.ToLocalTime().ToString("dd MMM yyyy · HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var decoded = P11.Protocol.Rest.DrillOut.FromJson(Newtonsoft.Json.Linq.JToken.Parse(
            "{'ends_at':'2026-12-31T13:30:00Z'}"));
        Assert.AreEqual(expected, Fmt.LocalTime(decoded.EndsAt));
        Assert.AreEqual(expected, Fmt.LocalTime("2026-12-31T13:30:00Z"));
        Assert.AreEqual(expected, Fmt.LocalTime("2026-12-31T09:30:00-04:00"));
        Assert.AreEqual("2026-12-31", Fmt.LocalTime("2026-12-31"));
    }

    [UnityTest]
    public IEnumerator WalletOutagesLeavePlanCancellationBalancesAndLedgerRetryIndependent()
    {
        SetUpWallet(recurring: true);
        offline.Fail.UnionWith(new[] { "GET /prices", "GET /ledger" });
        app.Open("/wallet");
        yield return Until(() => root.Query<Button>().ToList().Count(b => b.text == "Retry") == 2);
        Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text?.Contains("Investment rates are temporarily") == true));
        Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text?.Contains("recent transactions") == true));
        Assert.IsFalse(root.Query<Label>().ToList().Any(l => l.text?.Contains("HTTP 503") == true));
        Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text == "3,000 Tokens"));
        Assert.IsNull(Find("Invest"));
        Press(Find("Stop monthly"));
        Press(Find("Keep plan"));
        Press(Find("wallet-move"));
        var field = root.Q<TextField>("transfer-amount");
        field.value = "25";
        Assert.IsTrue(Find("Review transfer").enabledSelf);
        offline.Fail.Clear();
        Press(Find("Retry", root.Q(className: "wallet-history")));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text == "No transactions yet."));
        Assert.AreSame(field, root.Q<TextField>("transfer-amount"));
        Assert.AreEqual("25", field.value);
        Press(Find("Retry", root.Q(className: "investment")));
        yield return Until(() => Find("Invest") != null);
        Assert.AreEqual("25", field.value);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /wallet"));
        Assert.IsTrue(offline.Calls.All(c => c.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator WalletDoesNotDisplayMissingFundsAsZeroOrOfferUnverifiedTransfers()
    {
        SetUpWallet();
        string valid = offline.Replies["GET /wallet"];
        offline.Replies["GET /wallet"] = "{'wallet':{'total':3000,'earned':500,'bought':0}}";
        app.Open("/wallet");
        yield return Until(() => Find("Retry") != null);
        Assert.IsNull(root.Q<Label>(className: "token-value"));
        Assert.IsNull(Find("Review transfer"));
        offline.Replies["GET /wallet"] = valid.Replace("'total':750,", "");
        Press(Find("Retry"));
        yield return Until(() => Find("Review transfer") != null);
        Press(Find("wallet-move"));
        root.Q<TextField>("transfer-amount").value = "10";
        Assert.IsFalse(Find("Review transfer").enabledSelf);
        Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text == "Balance unavailable"));
        offline.Fail.Add("GET /clubs");
        app.Open("/wallet");
        yield return Until(() => Find("Refresh club") != null && Find("Invest") != null);
        Assert.IsNull(Find("Review transfer"));
        Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text == "3,000 Tokens"));
        Assert.IsTrue(offline.Calls.All(c => c.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator ChangingBalancesRequireAnotherReviewWithTheSameTransferDetails()
    {
        SetUpWallet();
        app.Open("/wallet");
        yield return Until(() => Find("Review transfer") != null);
        Press(Find("wallet-move"));
        var original = root.Q<TextField>("transfer-amount");
        original.value = "100";
        root.Q<DropdownField>("transfer-type").index = 1;
        root.Q<DropdownField>("transfer-direction").index = 1;
        Press(Find("Review transfer"));
        offline.Replies["GET /wallet"] = offline.Replies["GET /wallet"].Replace("3000", "3100").Replace("2500", "2600");
        Press(Find("Move Tokens", AppDialog.Host));
        yield return Until(() => root.Q<TextField>("transfer-amount")?.value == "100" &&
            original != root.Q<TextField>("transfer-amount"));
        Assert.AreEqual(1, root.Q<DropdownField>("transfer-direction").index);
        Assert.AreEqual(1, root.Q<DropdownField>("transfer-type").index);
        Assert.IsFalse(offline.Calls.Contains("POST /transfers"));
        Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text?.Contains("Balances changed") == true));
        Press(Find("Review transfer"));
        StringAssert.Contains("3,200 Tokens", root.Q<ConfirmDialog>().Q<Label>(className: "muted").text);
        offline.Fail.Add("GET /wallet");
        Press(Find("Move Tokens", AppDialog.Host));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text?.Contains("No transfer was sent") == true)
            && Find("Review transfer")?.enabledInHierarchy == true);
        Assert.IsFalse(offline.Calls.Contains("POST /transfers"));
    }

    [UnityTest]
    public IEnumerator MatchActionsRespectTheFixturePhaseAndIgnoreALateWatchResponse()
    {
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        offline.Replies["GET /fixtures"] = "[{'id':'m','status':'scheduled','kickoff_at':'2027-01-02T18:30:00Z'}]";
        app.Open("/clubs");
        yield return Until(() => root.Q(className: "kick-time") != null);
        Assert.IsNull(Find("Watch live"));
        Press(Find("home-tactics"));
        yield return Until(() => Find("‹  Home") != null);
        Assert.IsTrue(Find("Tactics").ClassListContains("on"));
        offline.Replies["GET /fixtures"] = "[{'id':'m','status':'finished','home_goals':1,'away_goals':0}]";
        Press(Find("‹  Home"));
        yield return Until(() => Find("Watch replay") != null);
        Assert.NotNull(Find("View results"));
        offline.HoldWatch = new TaskCompletionSource<HttpResponseMessage>();
        var launch = Find("Watch replay");
        Press(launch);
        yield return Until(() => offline.Calls.Contains("GET /watch"));
        Assert.IsFalse(launch.enabledSelf);
        Press(Find("home-players"));
        yield return Until(() => Find("‹  Home") != null);
        offline.HoldWatch.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("{'live':[],'past':[]}") });
        yield return Until(() => launch.enabledSelf);
        Assert.IsFalse(Notices.All.Any(n => n.Title.Contains("available on Watch")));
        Assert.IsTrue(Find("Players").ClassListContains("on"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /watch"));
    }

    [UnityTest]
    public IEnumerator DelayedRenewalCannotResurrectThePreviousLogin()
    {
        const string server = "https://offline.invalid";
        var memory = new MemoryTokenStore();
        memory.Save(server, "old");
        var first = new P11Session(server, memory, client);
        offline.HoldRenewal = new TaskCompletionSource<HttpResponseMessage>();
        var delayed = first.Refresh();
        var alsoWaiting = first.Refresh();
        Assert.AreSame(delayed, alsoWaiting);
        yield return Until(() => offline.Calls.Contains("POST /sessions/refresh"));
        var logout = first.SignOut();
        yield return Until(() => logout.IsCompleted);
        logout.GetAwaiter().GetResult();
        Assert.IsNull(memory.Load(server));
        offline.Replies["POST /sessions"] = "{'access_token':'current','refresh_token':'current-session'}";
        var second = new P11Session(server, memory, client);
        var login = second.SignIn("manager", "example");
        yield return Until(() => login.IsCompleted);
        login.GetAwaiter().GetResult();
        offline.HoldRenewal.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("{'access_token':'late','refresh_token':'late-session'}") });
        yield return Until(() => delayed.IsCompleted);
        Assert.IsFalse(delayed.Result);
        Assert.IsNull(first.AccessToken);
        Assert.AreEqual("current", second.AccessToken);
        Assert.AreEqual("current-session", memory.Load(server));
        var oldRefresh = first.Refresh();
        yield return Until(() => oldRefresh.IsCompleted);
        Assert.IsFalse(oldRefresh.Result);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "POST /sessions/refresh"));
    }

    [UnityTest]
    public IEnumerator AValidRestoredSessionStillReachesHomeAndSignsOut()
    {
        const string server = "https://offline.invalid";
        var memory = new MemoryTokenStore();
        memory.Save(server, "initial");
        offline.Replies["POST /sessions/refresh"] = "{'access_token':'fresh','refresh_token':'new-local'}";
        var session = new P11Session(server, memory, client);
        var restore = session.Restore();
        yield return Until(() => restore.IsCompleted);
        Assert.IsTrue(restore.Result);
        Assert.AreEqual("Coach", session.Me.Username);
        Assert.AreEqual("new-local", memory.Load(server));
        typeof(P11App).GetProperty("Session").SetValue(app, session);
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        typeof(P11App).GetMethod("ShowHome", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(app, null);
        yield return Until(() => Find("home-players") != null);
        app.SignOut();
        yield return Until(() => root.Q<SignInPage>() != null);
        Assert.IsNull(memory.Load(server));
        Assert.IsNull(session.Me);
        Assert.IsNull(session.AccessToken);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "DELETE /sessions/current"));
    }

    [UnityTest]
    public IEnumerator BackgroundChecksDoNotRepeatOrAnnounceResultsAfterSignOut()
    {
        var previous = ViewerSettings.Store;
        ViewerSettings.Store = new MemoryTokenStore();
        try
        {
            typeof(P11Session).GetProperty("Me").SetValue(app.Session, new Me { Id = "manager" });
            typeof(P11Session).GetProperty("AccessToken").SetValue(app.Session, "offline");
            var watches = new MatchWatcher(app);
            var friends = new FriendlyWatcher(app);
            offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
            offline.HoldWatch = new TaskCompletionSource<HttpResponseMessage>();
            offline.HoldTeam = new TaskCompletionSource<HttpResponseMessage>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            void Poll(object watcher) => watcher.GetType().GetMethod("Look", flags).Invoke(watcher, null);
            Poll(watches);
            Poll(friends);
            yield return Until(() => offline.Calls.Contains("GET /watch") && offline.Calls.Contains("GET /teams/t"));
            Poll(watches);
            Poll(friends);
            watches.Forget();
            friends.Forget();
            offline.HoldWatch.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("{'live':[{'match_id':'old','state':'live'}]}") });
            offline.HoldTeam.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("{'id':'t','name':'Old club','fit':5,'squad':20}") });
            yield return Until(() => !(bool)typeof(FriendlyWatcher).GetField("checking", flags).GetValue(friends));
            Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /watch"));
            Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /teams/t"));
            Assert.IsEmpty(Notices.All);
            Assert.IsNull(typeof(MatchWatcher).GetField("told", flags).GetValue(watches));
        }
        finally { ViewerSettings.Store = previous; }
    }

    [UnityTest]
    public IEnumerator ReleasingFromTheMiddleReturnsFocusToTheNextRosterRow()
    {
        const string first = "{'id':'1','first_name':'Sam','last_name':'Park','role_id':'goalkeeper'}";
        const string last = "{'id':'3','first_name':'Jim','last_name':'Lee','role_id':'defender'}";
        offline.Replies["GET /teams/t/players"] = "[" + first + "," + offline.Replies["GET /players/9"] + "," + last + "]";
        app.Open("/teams/t");
        yield return Until(() => root.Query<Button>(className: "squad-card").ToList().Count == 3);
        Press(root.Query<Button>(className: "squad-card").ToList()[1]);
        yield return Until(() => Find("Release") != null);
        Press(Find("Release"));
        offline.Replies["GET /teams/t/players"] = "[" + first + "," + last + "]";
        Press(Find("Release", root.Q<ConfirmDialog>()));
        yield return Until(() => root.focusController.focusedElement is Button row && row.ClassListContains("squad-card"));
        var next = root.Query<Button>(className: "squad-card").ToList().Last();
        Assert.AreSame(next, root.focusController.focusedElement);
        Assert.AreEqual("Jim Lee", next.Q<Label>(className: "player-name").text);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "POST /players/9/release"));
    }

    [UnityTest]
    public IEnumerator FriendlySetupRetriesItsPriceAndRequotesBeforeMovingFunds()
    {
        SetUpWallet();
        offline.Replies["GET /teams/t/players"] = "[{'id':'p','condition':'800000000'}]";
        offline.Replies["GET /prices"] = "{'prices':{}}";
        app.Open("/clubs");
        yield return Until(() => Find("Play a bot now") != null);
        Press(Find("Play a bot now"));
        yield return Until(() => Find("Retry price") != null && AppDialog.Host.Q<TextField>()?.value == "80");
        Assert.IsFalse(Find("payment-submit").enabledSelf);
        AppDialog.Host.Q<TextField>().value = "65";
        offline.Replies["GET /prices"] = "{'prices':{'extra_friendly':800}}";
        Press(Find("Retry price"));
        yield return Until(() => Find("payment-submit")?.enabledSelf == true);
        Press(Find("payment-submit"));
        yield return Until(() => Find("confirm-accept") != null);
        Assert.IsTrue(AppDialog.Host.Query<Label>().ToList().Any(l => l.text?.Contains("800 Tokens") == true));
        offline.Replies["GET /prices"] = "{'prices':{'extra_friendly':825}}";
        Press(Find("confirm-accept"));
        yield return Until(() => Find("payment-submit")?.enabledSelf == true && AppDialog.Host.Query<Label>().ToList()
            .Any(l => l.text?.Contains("price changed") == true));
        Assert.AreEqual("65", AppDialog.Host.Q<TextField>().value);
        Assert.IsTrue(AppDialog.Host.Query<Label>().ToList().Any(l => l.text?.Contains("825 Tokens") == true));
        Assert.IsTrue(offline.Calls.All(c => c.StartsWith("GET ")));
    }

    [TestCase(756, true)]
    [TestCase(756, false)]
    [TestCase(667, true)]
    [TestCase(568, true)]
    public void LandscapeToolsFitBesideTheScoreInsideTheSafeWidth(int width, bool commands)
    {
        var phone = typeof(Phone).GetProperty("On");
        bool previous = Phone.On;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var appType = typeof(P11App);
        var overlay = (ViewerOverlay)appType.GetField("overlay", flags).GetValue(app);
        VisualElement bar = null;
        try
        {
            // The test surface is already inset. Construct the standard bar and simulate a safe-area resize.
            phone.SetValue(null, false);
            appType.GetMethod("BuildViewerBar", flags).Invoke(app, null);
            bar = (VisualElement)appType.GetField("viewerBar", flags).GetValue(app);
            phone.SetValue(null, true);
            overlay.HasCommands = commands;
            overlay.style.width = bar.style.width = width;
            overlay.style.height = 360;
            bar.style.display = DisplayStyle.Flex;
            bar.Q<Button>("viewer-commands").style.display = commands ? DisplayStyle.Flex : DisplayStyle.None;
            root.Add(overlay);
            root.Add(bar);
            var update = root.panel.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic, null, System.Type.EmptyTypes, null);
            for (int i = 0; i < 5; i++) update.Invoke(root.panel, null);
            var score = overlay.Q(className: "scoreboard").worldBound;
            Assert.Greater(score.width, 0);
            float edge = score.xMax;
            foreach (var b in bar.Query<Button>(className: "viewer-tool").ToList())
            {
                if (b.resolvedStyle.display == DisplayStyle.None || b.name == "viewer-back") continue;
                Assert.GreaterOrEqual(b.worldBound.xMin, edge - .5f, b.name);
                Assert.GreaterOrEqual(b.worldBound.height, 48, b.name);
                Assert.AreEqual(width >= 667 ? DisplayStyle.Flex : DisplayStyle.None,
                    b.Q<Label>(className: "tool-name").resolvedStyle.display, b.name);
                edge = b.worldBound.xMax;
            }
            Assert.LessOrEqual(edge, width + .5f);
        }
        finally
        {
            bar?.RemoveFromHierarchy();
            overlay.RemoveFromHierarchy();
            phone.SetValue(null, previous);
        }
    }

    [UnityTest]
    public IEnumerator PortraitReplayKeepsSpeedControlsInsideTheBarAndTeamsReadable()
    {
        bool old = Phone.On;
        bool boardWasShown = ViewerContext.BoardShown;
        var phone = typeof(Phone).GetProperty("On");
        var connections = new MatchConnections();
        var source = connections.Create(true);
        var run = source.Run();
        var inspected = ViewerContext.Inspected;
        var viewer = new ViewerOverlay(() => source, () => { });
        try
        {
            phone.SetValue(null, true);
            ViewerContext.BoardShown = true;
            root.Add(viewer);
            run.MoveNext();
            viewer.Open(new MatchInfo { MatchId = "m", HomeName = "Atlas FC", AwayName = "Rivermere" }, true);
            connections.Active.Next = new MatchFrame { Tick = 100, Phase = Phase.FirstHalf };
            run.MoveNext();
            source.Sample(0);
            var bar = viewer.Q(className: "replay-bar");
            var board = viewer.Q(className: "scoreboard");
            var cycle = viewer.Q<Button>("cycle-speed");
            var update = root.panel.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic, null, System.Type.EmptyTypes, null);
            void Tick() => update.Invoke(root.panel, null);
            for (int i = 0; i < 10; i++) { Tick(); yield return null; }
            Assert.GreaterOrEqual(cycle.layout.width, 48, $"bar {bar.layout}, panel {viewer.layout}, score {board.layout}");
            Assert.GreaterOrEqual(board.layout.width, 300, $"score {board.layout}, frame {source.Latest?.Tick}");
            Assert.LessOrEqual(cycle.worldBound.xMax, bar.worldBound.xMax);
            Assert.GreaterOrEqual(board.worldBound.yMin, 54);
            Assert.LessOrEqual(board.worldBound.xMax, 320);
            foreach (var speed in new uint[] { 4, 16, 1 })
            {
                Press(cycle);
                Assert.AreEqual(speed, source.Speed);
            }
            viewer.style.width = 568;
            for (int i = 0; i < 10; i++) { Tick(); yield return null; }
            Assert.AreEqual(DisplayStyle.None, cycle.resolvedStyle.display);
            Assert.AreEqual(3, bar.Query<Button>(className: "replay-speed").ToList()
                .Count(b => b.resolvedStyle.display == DisplayStyle.Flex));
        }
        finally
        {
            phone.SetValue(null, old);
            ViewerContext.BoardShown = boardWasShown;
            viewer.RemoveFromHierarchy();
            source.Stop();
            ViewerContext.Inspected = inspected;
        }
    }

    [Test]
    public void ServerSelectionLabelsLocalAndSavedAddressesWithoutChangingTheEndpoint()
    {
        const string saved = "https://example.invalid/p11";
        var screen = new SignInPage(null, saved);
        var server = screen.Q<DropdownField>();
        Assert.AreEqual(saved, server.value);
        Assert.IsTrue(screen.Query<Label>().ToList().Any(l => l.text == "Server · Saved address"));
        StringAssert.Contains(saved, server.formatListItemCallback(saved));
        root.Add(screen);
        server.value = P11App.LocalServer;
        Assert.AreEqual(P11App.LocalServer, server.value);
        Assert.AreEqual(server.value, server.tooltip);
        Assert.IsTrue(screen.Query<Label>().ToList().Any(l => l.text == "Server · Local development"));
    }

    [UnityTest]
    public IEnumerator ClubRosterRemainsReachableWhenBalanceAndSigningsAreDown()
    {
        offline.Fail.Add("GET /club-balances/c");
        offline.Fail.Add("GET /clubs/c/signing-offers");
        app.Open("/clubs/c");
        yield return Until(() => root.Query<Button>().ToList().Count(b => b.text == "Retry") == 2);
        Assert.IsNull(root.Q<Label>(className: "token-value"));
        Assert.IsFalse(offline.Calls.Contains("GET /prices"));
        Press(root.Q<Button>(className: "team-card"));
        yield return Until(() => root.Q(className: "squad-card") != null);
        Assert.IsTrue(offline.Calls.All(c => c.StartsWith("GET ")));
    }

    [UnityTest]
    public IEnumerator ChangedCupPriceKeepsTheEntryBoundToTheReviewedTeam()
    {
        SetUpWallet();
        offline.Replies["GET /prices"] = "{'prices':{'cup':500}}";
        offline.Replies["POST /cups/cup/entries"] = "{}";
        var team = new P11.Protocol.Rest.TeamSummary { Id = "t", Name = "Atlas FC" };
        var club = new P11.Protocol.Rest.ClubOut { Id = "c", Name = "Atlas FC" };
        var teams = new List<(P11.Protocol.Rest.ClubOut, P11.Protocol.Rest.TeamSummary)> { (club, team) };
        LeaguesPage.ShowCupEntry(app.Session.Api, new P11.Protocol.Rest.CupOut
            { Id = "cup", Name = "Test Cup", FeeItem = "cup" }, teams, null);
        yield return Until(() => Find("payment-submit")?.enabledSelf == true);
        Press(Find("payment-submit"));
        yield return Until(() => Find("confirm-accept") != null);
        offline.Replies["GET /prices"] = "{'prices':{'cup':550}}";
        Press(Find("confirm-accept"));
        yield return Until(() => Find("payment-submit")?.enabledSelf == true &&
            root.Q<Label>(className: "payment-total")?.text == "550 Tokens");
        Assert.IsTrue(offline.Calls.All(c => c.StartsWith("GET ")));
        Press(Find("payment-submit"));
        yield return Until(() => Find("confirm-accept") != null);
        Press(Find("confirm-accept"));
        yield return Until(() => AppDialog.Host.childCount == 0);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "POST /cups/cup/entries"));
        var entry = Newtonsoft.Json.Linq.JObject.Parse(offline.Bodies["POST /cups/cup/entries"]);
        Assert.AreEqual("t", (string)entry["team_id"]);
    }

    [UnityTest]
    public IEnumerator HomeShowsOutstandingWorkWithoutPollingDetachedTraining()
    {
        SetUpLineup();
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        offline.Replies["GET /config/drills"] = "{'purposes':[{'id':'p','name':'Passing','objective':'30 passes'}]}";
        offline.Replies["POST /drills"] = "{'id':'d','purpose_id':'p','state':'running'}";
        offline.Replies["GET /drills/d"] = "{'id':'d','purpose_id':'p','state':'settled','met':true,'successes':34,'attempts':40}";
        yield return OpenLineup();
        root.Q<LineupSlot>("slot-2").Index = 2;
        Press(Find("Training"));
        yield return Until(() => Find("Run the drill") != null);
        Press(root.Q<Button>(className: "choice"));
        Press(Find("Run the drill"));
        yield return Until(() => Find("Plan another drill")?.enabledSelf == true);
        Press(Find("‹  Home"));
        yield return Until(() => Find("home-training") != null);
        Assert.AreEqual("Unsaved", Find("home-tactics").Q<Label>(className: "home-progress").text);
        Assert.AreEqual("Check status", Find("home-training").Q<Label>(className: "home-progress").text);
        Assert.AreEqual(0, offline.Calls.Count(c => c == "GET /drills/d"));
        Press(Find("home-training"));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text == "OBJECTIVE MET"));
        Press(Find("‹  Home"));
        yield return Until(() => Find("home-training") != null);
        Assert.AreEqual("See result", Find("home-training").Q<Label>(className: "home-progress").text);
        Press(Find("home-tactics"));
        yield return Until(() => root.Q<LineupSlot>("slot-2") != null);
        Assert.AreEqual(2, root.Q<LineupSlot>("slot-2").Index);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "POST /drills"));
    }

    [UnityTest]
    public IEnumerator SavingTacticsUpdatesTheDrillPresetButKeepsAHandPickedGroup()
    {
        SetUpLineup();
        offline.Replies["GET /config/drills"] = "{'purposes':[{'id':'p','name':'Passing','objective':'30 passes'}]}";
        offline.Replies["PUT /teams/t/tactics"] = "{'id':'t'}";
        yield return OpenLineup();
        Press(Find("Training"));
        yield return Until(() => Find("Run the drill") != null);
        var boxes = root.Query<Toggle>(className: "choice-box").ToList();
        Press(root.Q<Button>(className: "choice"));
        CollectionAssert.AreEqual(new[] { true, false, false }, boxes.Select(b => b.value));
        Press(Find("Tactics"));
        root.Q<LineupSlot>("slot-2").Index = 2;
        Press(Find("Training"));
        var warning = root.Q(className: "drill-draft");
        StringAssert.Contains("Chris Lee", warning.Q<Label>().text);
        CollectionAssert.AreEqual(new[] { true, false, false }, boxes.Select(b => b.value));
        boxes[2].value = true;
        StringAssert.DoesNotContain("excluded", warning.Q<Label>().text);
        Press(Find("Starters"));
        Press(Find("Review draft"));
        Press(Find("Save"));
        yield return Until(() => Find("Save")?.enabledSelf == false);
        Press(Find("Training"));
        Assert.AreEqual(DisplayStyle.None, warning.style.display.value);
        CollectionAssert.AreEqual(new[] { true, false, true }, boxes.Select(b => b.value));
        boxes[0].value = false;
        Press(Find("Tactics"));
        root.Q<LineupSlot>("slot-2").Index = 1;
        Press(Find("Save"));
        yield return Until(() => Find("Save")?.enabledSelf == false);
        Press(Find("Training"));
        CollectionAssert.AreEqual(new[] { false, false, true }, boxes.Select(b => b.value));
        Press(Find("Starters"));
        CollectionAssert.AreEqual(new[] { true, false, false }, boxes.Select(b => b.value));
        Assert.IsTrue(Find("Run the drill").enabledSelf);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /config/drills"));
    }

    [UnityTest]
    public IEnumerator SignOutIsReachableWithAnUnavailableProfileAndWarnsAboutUnsavedTactics()
    {
        SetUpLineup();
        yield return OpenLineup();
        root.Q<LineupSlot>("slot-2").Index = 2;
        offline.Fail.Add("GET /me");
        app.Open("/account");
        yield return Until(() => Find("Retry") != null);
        Assert.IsNull(Find("Delete the account"));
        Press(Find("Sign out"));
        yield return Until(() => Find("Stay signed in") != null);
        Assert.AreSame(Find("Stay signed in"), root.focusController.focusedElement);
        Press(Find("Stay signed in"));
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("DELETE ")));
        yield return OpenLineup();
        Assert.AreEqual(2, root.Q<LineupSlot>("slot-2").Index);
        app.Open("/account");
        yield return Until(() => Find("Retry") != null);
        Press(Find("Sign out"));
        Press(Find("Sign out", AppDialog.Host));
        yield return Until(() => root.Q<SignInPage>() != null);
        Assert.AreEqual(1, offline.Calls.Count(c => c == "DELETE /sessions/current"));
        var memory = (System.Collections.IDictionary)typeof(P11App).GetField("destinations",
            BindingFlags.NonPublic | BindingFlags.Instance).GetValue(app);
        Assert.IsEmpty(memory);
        Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("PUT ")));
    }

    [UnityTest]
    public IEnumerator DelayedNamesDoNotBlockHomeOrTheSquadAndResolveWithoutMovingFocus()
    {
        offline.Replies["GET /clubs"] = "[{'id':'c','name':'Atlas FC','city':'Madrid','country':'ES','teams':[{'id':'t','name':'Atlas FC'}]}]";
        offline.Replies["GET /teams/t/players"] = "[{'id':'1','nationality':'ES'},{'id':'2','nationality':'ES'}]";
        var blocked = offline.HoldNationalities = new TaskCompletionSource<HttpResponseMessage>();
        try
        {
            app.Open("/clubs");
            yield return Until(() => Find("home-players") != null && offline.Calls.Contains("GET /config/nationalities"));
            Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text == "Madrid, ES"));
            Press(Find("home-players"));
            yield return Until(() => root.Q(className: "squad-card") != null);
            var first = root.Q<Button>(className: "squad-card");
            first.Focus();
            Assert.AreEqual(2, root.Query<Label>().ToList().Count(l => l.text == "ES"));
            blocked.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("[{\"code\":\"ES\",\"name\":\"Spain\"}]") });
            yield return Until(() => root.Query<Label>().ToList().Count(l => l.text == "Spain") == 2);
            Assert.AreSame(first, root.focusController.focusedElement);
            Press(Find("‹  Home"));
            yield return Until(() => root.Query<Label>().ToList().Any(l => l.text == "Madrid, Spain"));
            Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /config/nationalities"));
            Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /config/countries"));
        }
        finally { blocked.TrySetCanceled(); }
    }

    [UnityTest]
    public IEnumerator CountryNamesFromAnEarlierSessionCannotReplaceTheCurrentNames()
    {
        var blocked = offline.HoldNationalities = new TaskCompletionSource<HttpResponseMessage>();
        var first = Countries.Load(app.Session.Api);
        yield return Until(() => offline.Calls.Contains("GET /config/nationalities"));
        Countries.Forget();
        offline.HoldNationalities = null;
        offline.Replies["GET /config/nationalities"] = "[{'code':'ES','name':'Spain'}]";
        var second = Countries.Load(app.Session.Api);
        yield return Until(() => second.IsCompleted);
        Assert.AreEqual("Spain", Countries.Name("ES"));
        blocked.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("[{\"code\":\"ES\",\"name\":\"Earlier\"}]") });
        yield return Until(() => first.IsCompleted);
        Assert.AreEqual("Spain", Countries.Name("ES"));
    }

    [UnityTest]
    public IEnumerator HomeReusesTheActiveKitAndBlocksARosterThatChangedClubs()
    {
        offline.Replies["GET /clubs"] = "[" + offline.Replies["GET /clubs/c"] + "]";
        app.Open("/clubs");
        yield return Until(() => Find("home-players") != null);
        Press(Find("home-players"));
        yield return Until(() => root.Q(className: "squad-card") != null);
        Assert.AreEqual(0, offline.Calls.Count(c => c == "GET /clubs/c"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /teams/t/players"));
        Assert.AreEqual(1, offline.Calls.Count(c => c == "GET /teams/t"));
        Press(Find("Tactics"));
        yield return Until(() => root.Q<TacticsEditor>() != null);
        Assert.AreEqual(0, offline.Calls.Count(c => c == "GET /clubs/c"));
        Press(root.Q(className: "team-heading").Query<Button>().ToList().First(b => b.tooltip == "Refresh"));
        yield return Until(() => offline.Calls.Contains("GET /clubs/c") && root.Q<TacticsEditor>() != null);
        Assert.AreEqual(2, offline.Calls.Count(c => c == "GET /teams/t/players"));
        Press(Find("‹  Home"));
        yield return Until(() => Find("home-players") != null);
        offline.Replies["GET /teams/t"] = "{'id':'t','name':'Atlas FC','club_id':'other'}";
        Press(Find("home-players"));
        yield return Until(() => root.Query<Label>().ToList().Any(l => l.text?.Contains("outside your active club") == true));
        Assert.IsNull(root.Q(className: "squad-card"));
        Assert.IsFalse(offline.Calls.Contains("GET /clubs/other"));
        Assert.AreEqual(2, offline.Calls.Count(c => c == "GET /teams/t/players"));
    }

    [UnityTest]
    public IEnumerator ClubSetupCanQuoteAndKeepTheSelectedCountryWhileLeagueSizesArePending()
    {
        offline.Replies["GET /config/countries"] = "[{'code':'ES','name':'Spain'},{'code':'PT','name':'Portugal'}]";
        offline.Replies["GET /wallet"] = "{'wallet':{'total':10500,'earned':10500,'bought':0}}";
        var sizes = offline.HoldLeagueSizes = new TaskCompletionSource<HttpResponseMessage>();
        try
        {
            app.Open("/clubs");
            yield return Until(() => Find("Create Club") != null && offline.Calls.Contains("GET /countries"));
            Assert.IsFalse(sizes.Task.IsCompleted);
            Assert.IsTrue(root.Query<Label>().ToList().Any(l => l.text == "10,500 Tokens"));
            Press(Find("Create Club"));
            yield return Until(() => Find("payment-submit")?.enabledSelf == true);
            var fields = root.Query<TextField>().ToList();
            fields.First().value = "Atlas FC";
            fields.Last().value = "Porto";
            var country = root.Q<DropdownField>();
            country.index = 1;
            sizes.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("[{\"country\":\"PT\",\"teams\":7}]") });
            Press(Find("payment-submit"));
            yield return Until(() => Find("confirm-accept") != null);
            Press(Find("Go back"));
            Assert.AreEqual("Portugal", country.value);
            Assert.AreEqual(1, country.index);
            Assert.IsFalse(offline.Calls.Any(c => c.StartsWith("POST")));
        }
        finally { sizes.TrySetCanceled(); }
    }

    [UnityTest]
    public IEnumerator SameFrameRenewalsAndALateWatchRefusalUseTheNewSessionOnce()
    {
        const string server = "https://offline.invalid";
        const string endpoint = "POST /sessions/refresh";
        offline.Replies["POST /sessions"] = "{'access_token':'initial','refresh_token':'saved'}";
        var session = new P11Session(server, new MemoryTokenStore(), client);
        var signIn = session.SignIn("manager", "example");
        yield return Until(() => signIn.IsCompleted);
        signIn.GetAwaiter().GetResult();

        var awaitingReply = new TaskCompletionSource<string>();
        var tokens = new List<string>();
        var delayed = session.Call(token =>
        {
            tokens.Add(token);
            return tokens.Count == 1 ? awaitingReply.Task : Task.FromResult("retried");
        });
        offline.Replies[endpoint] = "{'access_token':'next','refresh_token':'new'}";
        var renewal = session.Refresh();
        yield return Until(() => renewal.IsCompleted);
        Assert.IsTrue(renewal.Result);
        awaitingReply.SetException(new ApiException(401, "unauthenticated", "expired"));
        yield return Until(() => delayed.IsCompleted);
        Assert.AreEqual("retried", delayed.Result);
        CollectionAssert.AreEqual(new[] { "initial", "next" }, tokens);
        Assert.AreEqual(1, offline.Calls.Count(c => c == endpoint));

        for (int i = 0; i < 20; i++)
        {
            var group = Enumerable.Range(0, 5).Select(_ => session.Refresh()).ToArray();
            Assert.IsTrue(group.All(t => t == group[0]));
            var done = Task.WhenAll(group);
            yield return Until(() => done.IsCompleted);
            Assert.IsTrue(done.Result.All(ok => ok));
        }
        Assert.AreEqual(21, offline.Calls.Count(c => c == endpoint));
    }

    [UnityTest]
    public IEnumerator AReplayInterruptionOnlyShowsOneSpeedAndRestoresControlsWithTheFirstFrame()
    {
        var previous = ViewerContext.Inspected;
        var connections = new MatchConnections();
        var source = connections.Create(true);
        var run = source.Run();
        var viewer = new ViewerOverlay(() => source, () => { });
        root.Add(viewer);
        try
        {
            viewer.Open(new MatchInfo { MatchId = "m", HomeName = "Atlas FC", AwayName = "Rivermere" }, true);
            run.MoveNext();
            source.Seek(123400);
            source.Speed = 4;
            connections.Active.Fail("disconnected");
            var prompt = viewer.Q(className: "viewer-recovery");
            var bar = viewer.Q(className: "replay-bar");
            yield return Until(() => prompt.style.display == DisplayStyle.Flex);
            StringAssert.Contains("2:03 · 4×", prompt.Q<Label>(className: "recovery-detail").text);
            Assert.AreEqual(DisplayStyle.None, bar.style.display.value);
            Press(Find("Retry", prompt));
            Assert.AreEqual(DisplayStyle.None, bar.style.display.value);
            connections.Active.Next = new MatchFrame { Tick = 1240, ClockMs = 124000, Phase = Phase.FirstHalf };
            run.MoveNext();
            source.Sample(0);
            yield return Until(() => bar.style.display == DisplayStyle.Flex);
            Assert.AreEqual(4u, source.Speed);
            Assert.IsTrue(bar.Query<Button>().ToList().Any(b => b.text == "4×" && b.ClassListContains("on")));
        }
        finally
        {
            source.Stop();
            viewer.RemoveFromHierarchy();
            ViewerContext.Inspected = previous;
        }
    }

    [Test]
    public void PausedReplayKeepsScoreAndBoundedLookahead()
    {
        var connections = new MatchConnections();
        var source = connections.Create(true);
        var run = source.Run();
        var viewer = new ViewerOverlay(() => source);
        bool old = ViewerContext.BodiesStand;
        root.Add(viewer);
        try
        {
            viewer.Open(new MatchInfo { MatchId = "m", HomeName = "Home", AwayName = "Away" }, true);
            ViewerContext.BodiesStand = true;
            run.MoveNext();
            void Feed(uint tick)
            {
                var f = new MatchFrame { Tick = tick, ClockMs = tick * 100, HomeGoals = tick >= 21 ? 1 : 0, Phase = Phase.FirstHalf };
                if (tick == 21) f.Events.Add(new MatchEvent { Kind = EventKind.Goal, Tick = tick, PlayerId = "9", Side = Side.Home });
                connections.Active.Next = f;
                run.MoveNext();
            }
            string Score()
            {
                viewer.Refresh();
                return viewer.Q<Label>(className: "sb-score").text;
            }
            for (uint i = 0; i < 20; i++) Feed(i);
            source.Sample(0);
            source.Sample(0.2);
            source.Paused = true;
            Assert.AreEqual("0 – 0", Score());
            for (uint i = 20; i < 620; i++)
            {
                Feed(i);
                source.Sample(i * 0.1);
            }
            var pose = source.Sample(62);
            Assert.AreEqual(200, source.AtMs);
            Assert.LessOrEqual(source.BufferedCount, 26);
            Assert.AreEqual(1, source.Latest.HomeGoals);
            Assert.Zero(pose.ScoreA);
            Assert.AreEqual("0 – 0", Score());
            Assert.IsEmpty(source.Goals);
            Assert.IsEmpty(source.Events());
            source.Paused = false;
            source.Sample(64);
            Assert.AreEqual("1 – 0", Score());
            Assert.AreEqual(1, source.Goals.Count);
            Assert.AreEqual(1, source.Events().Length);
            source.Seek(0);
            Assert.IsNull(source.Displayed);
            Assert.IsEmpty(source.Events());
            Feed(0);
            source.Sample(65);
            Assert.AreEqual("0 – 0", Score());
        }
        finally
        {
            source.Stop();
            viewer.RemoveFromHierarchy();
            ViewerContext.BodiesStand = old;
        }
    }

    [TestCase(1u)]
    [TestCase(4u)]
    [TestCase(16u)]
    public void RepeatedHalfTimeTicksAdvanceOnlyWithThePresentationClock(uint rate)
    {
        var connections = new MatchConnections();
        var source = connections.Create(true);
        try
        {
            var run = source.Run();
            run.MoveNext();
            source.Speed = rate;
            for (uint i = 1; i <= 3; i++)
            {
                connections.Active.Next = new MatchFrame { Tick = 4500, Phase = Phase.HalfTime, PauseFrame = i };
                run.MoveNext();
            }
            source.Sample(0);
            Assert.AreEqual(1, source.Displayed.PauseFrame);
            source.Sample(.5 / rate);
            Assert.AreEqual(2, source.Displayed.PauseFrame);
            source.Sample(1.0 / rate);
            Assert.AreEqual(3, source.Displayed.PauseFrame);
            Assert.AreEqual(4500, source.AtVersion);
        }
        finally { source.Stop(); }
    }

    [Test]
    public void WarmedInterpolationOfTwentyTwoPlayersDoesNotAllocate()
    {
        var a = new Vexus.Viewer.World.StadiumSnapshot { SimMs=100 };
        var b = new Vexus.Viewer.World.StadiumSnapshot { SimMs=200 };
        for (int i = 0; i < 22; i++)
        {
            a.Players.Add(new Vexus.Viewer.World.StadiumBody { Id=i.ToString(), X=i });
            b.Players.Add(new Vexus.Viewer.World.StadiumBody { Id=i.ToString(), X=i+1 });
        }
        var renderer = new Vexus.Viewer.World.StadiumWorld.Interpolator();
        for (int i = 0; i < 50; i++) renderer.Sample(a,b,150);
        using var r = new Unity.Profiling.ProfilerRecorder("GC.Alloc", 1,
            Unity.Profiling.ProfilerRecorderOptions.SumAllSamplesInFrame |
            Unity.Profiling.ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
        Assert.IsTrue(r.Valid);
        r.Start();
        for (int i = 0; i < 1000; i++) renderer.Sample(a,b,150);
        r.Stop();
        var count = r.Count == 0 ? 0 : r.GetSample(0).Count;
        Debug.Log($"Interpolation allocations over 1,000 calls: {count}");
        Assert.Zero(count);
    }
    [UnityTest]
    public IEnumerator SignedOutActionsCannotPublishOrInvokeCallbacks()
    {
        var pending = new TaskCompletionSource<string>();
        bool callback = false;
        var action = Act.Run<string>(app.Session.Api, () => pending.Task, "Example player released", () => callback = true);
        app.SignOut();
        yield return Until(() => root.Q<SignInPage>() != null);
        Assert.IsEmpty(Notices.All);
        pending.SetResult("done");
        yield return Until(() => action.IsCompleted);
        Assert.IsFalse(callback || Notices.All.Any(), "An action from the old session updated the signed-out UI.");
    }

    [UnityTest]
    public IEnumerator ChangingAccountsSilencesLateFailureAndCancelsPolling()
    {
        var original = app.Session.Api;
        var held = new TaskCompletionSource<string>();
        var action = Act.Run(original, () => held.Task, "Previous account");
        Sagas.Follow(original, "Previous account", "stale");
        app.UseSession(new P11Session("https://offline.invalid", new MemoryTokenStore(), client), client);
        Notices.Use();
        held.SetException(new System.InvalidOperationException("Old error"));
        yield return Until(() => action.IsCompleted);
        Assert.IsTrue(original.Lifetime.IsCancellationRequested);
        Assert.IsFalse(app.Session.Api.Lifetime.IsCancellationRequested);
        Assert.IsEmpty(Notices.All);
        Assert.IsFalse(offline.Calls.Contains("GET /sagas/stale"));
    }
}
