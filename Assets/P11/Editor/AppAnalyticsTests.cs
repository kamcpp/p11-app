using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GameAnalyticsSDK.Setup;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using P11.Protocol;
using P11.Protocol.Rest;
using WatchItem = P11.Protocol.WatchItem;
using UnityEngine;

public class AppAnalyticsTests
{
    sealed class Recorder : AppAnalytics.ISdk
    {
        public readonly List<string> Calls = new();
        public bool Fail;
        public void Start()
        {
            if (Fail) throw new System.InvalidOperationException();
            Calls.Add("start");
        }
        public void Stop() => Calls.Add("stop");
        public void Track(string name, float? value) => Calls.Add(value.HasValue ? $"{name}={value}" : name);
        public void Resource(bool source, string category, float amount) => Calls.Add($"{source}:{category}={amount}");
        public void Purchase(int cents) => Calls.Add($"EUR={cents}");
    }

    const string Server = "https://example.invalid";
    readonly string account = System.Guid.NewGuid().ToString();

    [TearDown]
    public void CleanUp()
    {
        foreach (var suffix in new[] { "", ".ledger", ".paid", ".pending", "Feature:FirstVisit:Home",
            "Feature:FirstVisit:Wallet", "Onboarding:FirstMatchPlayed", "Onboarding:FirstConsentedSession",
            "Onboarding:FirstLogin" })
            PlayerPrefs.DeleteKey(AppAnalytics.Preference(Server, account) + suffix);
    }

    AppAnalytics Start(Recorder recorder)
    {
        var analytics = new AppAnalytics(recorder);
        analytics.SignIn(Server, account);
        analytics.SetEnabled(true);
        return analytics;
    }

    [Test]
    public void RequiresBothKeysForTheCurrentPlatformAndSkipsTheEditor()
    {
        Assert.IsNull(AppAnalytics.Create());
        var settings = ScriptableObject.CreateInstance<Settings>();
        try
        {
            const RuntimePlatform mac = RuntimePlatform.OSXPlayer;
            Assert.IsFalse(AppAnalytics.Configured(null, mac));
            settings.AddPlatform(mac);
            settings.UpdateGameKey(0, new string('a', 32));
            Assert.IsFalse(AppAnalytics.Configured(settings, mac));
            settings.UpdateSecretKey(0, new string(' ', 40));
            Assert.IsFalse(AppAnalytics.Configured(settings, mac));
            settings.UpdateSecretKey(0, new string('b', 40));
            Assert.IsTrue(AppAnalytics.Configured(settings, mac));
            Assert.IsFalse(AppAnalytics.Configured(settings, RuntimePlatform.Android));
        }
        finally { Object.DestroyImmediate(settings); }
    }

    [Test]
    public void OnlyTheConsentingAccountAndServerResumeCollection()
    {
        var sdk = new Recorder();
        var analytics = new AppAnalytics(sdk);
        analytics.SignIn(Server, null);
        Assert.IsFalse(analytics.Available);
        analytics.SetEnabled(true);
        analytics.SignIn(Server, account);
        Assert.IsTrue(analytics.Available);
        analytics.MatchSelected(true);
        Assert.IsEmpty(sdk.Calls);

        analytics.SetEnabled(true);
        analytics.SetEnabled(true);
        analytics.MatchSelected(true);
        analytics.SignOut();
        analytics.MatchSelected(false);
        analytics.SignIn(Server, account + "-other");
        Assert.IsFalse(analytics.Enabled);
        analytics.SignIn(Server + "/other", account);
        Assert.IsFalse(analytics.Enabled);

        analytics.SignIn(Server, account);
        analytics.MatchSelected(false);
        analytics.SetEnabled(false);
        analytics.MatchSelected(true);
        analytics.SignIn(Server, account);
        Assert.IsFalse(analytics.Enabled);
        CollectionAssert.AreEqual(new[] { "start", "Match:Selected:Live", "stop",
            "start", "Match:Selected:Replay", "stop" }, sdk.Calls);
    }

    [Test]
    public void BackgroundAndResumeRespectConsentWithoutStartingDuplicateSessions()
    {
        var sdk = new Recorder();
        var analytics = new AppAnalytics(sdk);
        analytics.SignIn(Server, account);
        analytics.SetEnabled(true);
        analytics.Pause(true);
        analytics.MatchSelected(true);
        analytics.Pause(false);
        analytics.Pause(false);
        analytics.Pause(true);
        analytics.SetEnabled(false);
        analytics.Pause(false);
        CollectionAssert.AreEqual(new[] { "start", "stop", "start", "stop" }, sdk.Calls);
    }

    [Test]
    public void SdkFailureDoesNotBreakTheAppOrEnableEvents()
    {
        var sdk = new Recorder { Fail = true };
        var analytics = new AppAnalytics(sdk);
        analytics.SignIn(Server, account);
        analytics.SetEnabled(true);
        analytics.MatchSelected(true);
        analytics.SignOut();
        Assert.IsEmpty(sdk.Calls);
    }

    sealed class LocalLedger : HttpMessageHandler
    {
        public int Reads;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref Reads);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("[]")
            });
        }
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator OnlyTheCurrentConsentingSessionCanPollAndReceiveCallbacks()
    {
        var sdk = new Recorder();
        var analytics = new AppAnalytics(sdk);
        var ledger = new LocalLedger();
        using var http = new HttpClient(ledger);
        var session = new P11Session(Server, new MemoryTokenStore(), http);
        var other = new P11Session(Server, new MemoryTokenStore(), http);
        try
        {
            analytics.SignIn(Server, account, session.Api);
            Assert.IsNull(AppAnalytics.For(session.Api));
            Assert.AreEqual(0, ledger.Reads);
            analytics.SetEnabled(true);
            Assert.AreSame(analytics, AppAnalytics.For(session.Api));
            Assert.IsNull(AppAnalytics.For(other.Api));
            string cursor = AppAnalytics.Preference(Server, account) + ".ledger";
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (!PlayerPrefs.HasKey(cursor) && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.AreEqual("empty", PlayerPrefs.GetString(cursor));
            Assert.AreEqual(1, ledger.Reads);
            analytics.Pause(true);
            Assert.IsNull(AppAnalytics.For(session.Api));
            analytics.Pause(false);
            analytics.SignIn(Server, account, other.Api, restored: true);
            Assert.IsNull(AppAnalytics.For(session.Api));
            Assert.AreSame(analytics, AppAnalytics.For(other.Api));
            analytics.SignIn(Server, account, other.Api);
            other.EndInteraction();
            Assert.IsNull(AppAnalytics.For(other.Api));
            Assert.AreEqual(1, sdk.Calls.FindAll(x => x == "Onboarding:FirstConsentedSession").Count);
            Assert.AreEqual(1, sdk.Calls.FindAll(x => x == "Account:Restored").Count);
            Assert.AreEqual(1, sdk.Calls.FindAll(x => x == "Onboarding:FirstLogin").Count);
        }
        finally { analytics.SignOut(); }
    }

    [Test]
    public void VisitsAreTimedOnceAndWithdrawalDiscardsOpenMeasurements()
    {
        var sdk = new Recorder();
        var analytics = Start(sdk);
        analytics.Screen("Home", 2);
        analytics.Screen("Home", 3);
        analytics.Screen("Wallet", 1);
        analytics.Pause(true);
        analytics.Screen("Wallet", 50);
        analytics.Pause(false);
        analytics.Screen("Wallet", 2);
        analytics.SelectMatch(new WatchItem());
        analytics.SetEnabled(false);
        analytics.CloseMatch();
        analytics.Track("Manager:TacticsSaved");
        CollectionAssert.AreEqual(new[] { "start", "Screen:Visit:Home", "Feature:FirstVisit:Home",
            "Screen:Seconds:Home=5", "Screen:Visit:Wallet", "Feature:FirstVisit:Wallet", "Screen:Seconds:Wallet=1",
            "stop", "start", "Screen:Visit:Wallet", "Match:Selected:Replay", "stop" }, sdk.Calls);
    }

    [Test]
    public void LiveViewerAndWatcherReportOneResultAndOneCostPerSide()
    {
        var sdk = new Recorder();
        var analytics = Start(sdk);
        var match = new WatchItem { State = "live", Mine = true, Kind = "friendly", MatchId = "private" };
        var side = new SideMonitoring { Calls = 2, Answered = 1, PriceNanodollars = 1000000000, TookMeanMs = 57 };
        analytics.SelectMatch(match);
        analytics.StadiumReady();
        analytics.StadiumReady();
        analytics.Observe(Phase.FirstHalf, 1, false, false, false, false, false, null);
        analytics.Observe(Phase.FirstHalf, 20, true, false, false, false, false, null);
        for (int i = 0; i < 2; i++)
            analytics.Observe(Phase.FirstHalf, 3, false, true, true, false, false, null);
        analytics.Observe(Phase.HalfTime, 2, false, false, false, false, false, null);
        analytics.Observe(Phase.HalfTime, 2, false, false, false, false, false, null);
        analytics.Played(match, side);
        analytics.Observe(Phase.Finished, 1, false, false, false, false, false, side);
        analytics.Observe(Phase.Finished, 1, false, false, false, false, false, side);
        analytics.CloseMatch();
        analytics.CloseMatch();
        foreach (var name in new[] { "Match:Loaded:Live=1", "Performance:StadiumSeconds=0",
            "Match:Buffering:Live", "Match:Stalled:Live", "Match:HalfTime:Live", "Match:FullTime:Live",
            "Match:BufferSeconds:Live=6", "Match:WatchSeconds:Live=5", "Onboarding:FirstMatchPlayed",
            "Friendly:Completed", "Jev:CostUSD=1", "Jev:MeanMs=57" })
            Assert.AreEqual(1, sdk.Calls.FindAll(x => x == name).Count, name);
        Assert.IsFalse(sdk.Calls.Exists(x => x.Contains("private") || x.Contains("EarlyExit")));
    }

    [Test]
    public void ReplaysSpectatorsAndAbandonedMatchesNeverCountAsPlayingOrJevSpend()
    {
        var sdk = new Recorder();
        var analytics = Start(sdk);
        var side = new SideMonitoring { Calls = 3 };
        foreach (var item in new[] { new WatchItem { Mine = true, MatchId = "a" },
            new WatchItem { State = "live", MatchId = "b" },
            new WatchItem { Mine = true, State = "live", MatchId = "c" } })
        {
            analytics.SelectMatch(item);
            analytics.Observe(Phase.Finished, 1, false, false, false, false, item.MatchId == "c", side);
            analytics.Observe(Phase.FirstHalf, 1, false, false, false, false, false, side);
            analytics.Observe(Phase.Finished, 1, false, false, false, false, false, side);
        }
        analytics.CloseMatch();
        Assert.AreEqual(1, sdk.Calls.FindAll(x => x == "Match:FullTime:Replay").Count);
        CollectionAssert.Contains(sdk.Calls, "Match:Abandoned:Live");
        Assert.IsFalse(sdk.Calls.Exists(x => x.StartsWith("Jev:") || x.Contains("Played")));
    }

    [Test]
    public void ExitBeforeFirstFrameIsSeparateFromDisconnectAndEarlyExit()
    {
        var sdk = new Recorder();
        var analytics = Start(sdk);
        analytics.SelectMatch(new WatchItem());
        analytics.Observe(null, 1, false, false, false, true, false, null);
        analytics.SelectMatch(new WatchItem());
        analytics.Observe(Phase.FirstHalf, 1, false, false, false, false, false, null);
        for (int i = 0; i < 2; i++)
            analytics.Observe(Phase.FirstHalf, 1, false, false, false, true, false, null);
        analytics.CloseMatch();
        foreach (var name in new[] { "LoadFailed", "ExitDuringLoad", "Disconnected", "EarlyExit" })
            Assert.AreEqual(1, sdk.Calls.FindAll(x => x == "Match:" + name + ":Replay").Count);
    }

    [Test]
    public void NoBackfillAndNoDoubleCountingTransfersOrDuplicateLedgerPages()
    {
        var sdk = new Recorder();
        var analytics = Start(sdk);
        var rows = new List<LedgerEntry> { new() { Id = "past", Reason = "earning", EarnedDelta = 777 } };
        analytics.ObserveLedger(rows);
        rows.InsertRange(0, new LedgerEntry[]
        {
            new() { Id = "3", Reason = "earning", EarnedDelta = 4, Detail = new JObject { ["drill_id"] = "private" } },
            new() { Id = "2", Reason = "purchase", BoughtDelta = -2, EarnedDelta = -3, Detail = new JObject { ["item"] = "cup_fee_1" } },
            new() { Id = "1", Reason = "transfer", ClubId = "private", BoughtDelta = 10 },
            new() { Id = "0", Reason = "transfer", BoughtDelta = -10 }
        });
        analytics.ObserveLedger(rows);
        analytics.ObserveLedger(rows);
        analytics.SignOut();
        analytics.SignIn(Server, account);
        analytics.ObserveLedger(rows);
        CollectionAssert.AreEqual(new[] { "start", "Tokens:ToClub=10", "False:Cup=5", "True:Training=4",
            "Training:RewardReceived=4", "stop", "start" }, sdk.Calls);
    }

    [Test]
    public void BusinessRequiresMatchingRealCheckoutAndSettlementAcrossSessions()
    {
        var sdk = new Recorder();
        var analytics = Start(sdk);
        var rows = new List<LedgerEntry>();
        analytics.ObserveLedger(rows);
        void Pay(string id, bool? fake, int amount)
        {
            analytics.Checkout(new CheckoutOut { Fake = fake, CheckoutUrl = "https://example.invalid", PurchaseId = id }, 10);
            analytics.SignOut();
            analytics.SignIn(Server, account);
            rows.Insert(0, new LedgerEntry { Id = id, Reason = "investment", BoughtDelta = 10,
                Detail = new JObject { ["purchase_id"] = id, ["amount_cents"] = amount } });
            analytics.ObserveLedger(rows);
            analytics.ObserveLedger(rows);
        }
        Pay("fake", true, 1000);
        Pay("unknown", null, 1000);
        Pay("wrong", false, 999);
        Assert.IsFalse(sdk.Calls.Exists(x => x.StartsWith("EUR")));
        Pay("first", false, 1000);
        Pay("again", false, 1000);
        CollectionAssert.AreEqual(new[] { "EUR=1000", "Wallet:Purchase:First", "EUR=1000", "Wallet:Purchase:Repeat" },
            sdk.Calls.FindAll(x => x.StartsWith("EUR") || x.StartsWith("Wallet:Purchase:")));
    }

    [Test]
    public void WithdrawalClearsPendingPurchasesAndResetsLedgerBaseline()
    {
        var sdk = new Recorder();
        var analytics = Start(sdk);
        analytics.ObserveLedger(new());
        analytics.Checkout(new CheckoutOut { Fake = false, CheckoutUrl = "url", PurchaseId = "id" }, 10);
        analytics.SetEnabled(false);
        analytics.SetEnabled(true);
        analytics.ObserveLedger(new() { new LedgerEntry { Id = "private", Reason = "earning", EarnedDelta = 2 } });
        analytics.ObserveLedger(new() { new LedgerEntry { Id = "paid", Reason = "investment", BoughtDelta = 10,
            Detail = new JObject { ["purchase_id"] = "id", ["amount_cents"] = 1000 } }, new LedgerEntry { Id = "private" } });
        Assert.IsFalse(sdk.Calls.Exists(x => x.StartsWith("EUR") || x.Contains("OtherReward")));
    }

    [Test]
    public void OnlyKnownAttributionAndObservedRejectionsAreReported()
    {
        const string url = "p11://game?utm_medium=cpc&utm_campaign=launch&email=private";
        Assert.AreEqual("Paid", AppAnalytics.Channel(url));
        Assert.AreEqual("Unknown", AppAnalytics.Channel("p11://game?utm_medium=private"));
        Assert.IsNull(AppAnalytics.Campaign(url, "other"));
        Assert.AreEqual("launch", AppAnalytics.Campaign(url, "other\nlaunch"));
        var sdk = new Recorder();
        var analytics = Start(sdk);
        analytics.OfferStatus("past", "rejected");
        analytics.OfferStatus("current", "open");
        analytics.OfferStatus("current", "rejected");
        analytics.OfferStatus("current", "rejected");
        CollectionAssert.AreEqual(new[] { "start", "Market:OfferRejected" }, sdk.Calls);
    }
}
