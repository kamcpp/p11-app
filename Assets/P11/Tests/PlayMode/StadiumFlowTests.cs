using System;
using System.Collections;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using P11.Protocol;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

public class StadiumFlowTests
{
    sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
    }

    sealed class Stream : IMatchStream
    {
        public event Action<MatchFrame> Frame;
        public event Action<string> Ended;
        public bool HasEnded { get; private set; }
        uint tick;
        public void Pump()
        {
            if (tick >= 200) return;
            var frame = new MatchFrame { Phase = Phase.FirstHalf, Tick = tick, ClockMs = tick * 100 };
            for (int i = 0; i < 22; i++)
                frame.Players.Add(new PlayerFrame { PlayerId = i.ToString(), Side = i < 11 ? Side.Home : Side.Away,
                    ShirtNumber = i % 11 + 1, X = 10 + i * 4, Y = 15 + i % 5 * 6, Goalkeeper = i % 11 == 0 });
            tick++;
            Frame?.Invoke(frame);
            if (tick == 200) { HasEnded = true; Ended?.Invoke(null); }
        }
        public void Dispose() => HasEnded = true;
    }

    sealed class Matches : ILiveApi
    {
        public int Delayed;
        public IMatchStream Watch(string matchId) => new Stream();
        public IMatchStream WatchDelayed(string matchId) { Delayed++; return new Stream(); }
        public IMatchStream Replay(string matchId, uint fromTick, uint speed) => new Stream();
    }

    static IEnumerator Until(Func<bool> done)
    {
        double end = Time.realtimeSinceStartupAsDouble + 60;
        while (!done() && Time.realtimeSinceStartupAsDouble < end) yield return null;
        Assert.IsTrue(done(), "Timed out waiting for the viewer.");
    }

    [UnityTest]
    public IEnumerator StadiumFailureAllowsReturnAndRetryWithoutReopeningAfterClose()
    {
        using var http = new HttpClient(new Offline());
        var ground = new GameObject("Failed stadium");
        var host = new GameObject("Manager");
        var previousStore = ViewerSettings.Store;
        try
        {
            var director = ground.AddComponent<MatchDirector>();
            var app = host.AddComponent<P11App>();
            app.enabled = false;
            ViewerSettings.Store = new MemoryTokenStore();
            app.UseSession(new P11Session("https://offline.invalid", new MemoryTokenStore(), http), http);
            ViewerContext.Session = null;
            ViewerContext.Live = new Matches();
            var page = new VisualElement();
            app.ShowPage(0, page);
            var root = host.GetComponent<UIDocument>().rootVisualElement;
            var viewer = root.Q<ViewerOverlay>();
            typeof(MatchDirector).GetProperty("BuildFailure").SetValue(director, new Exception("Test failure"));
            var match = new WatchItem { MatchId = "demo", State = "finished" };
            app.OpenMatch(match);
            yield return Until(() => viewer.Query<Label>().Where(l => l.text == "Stadium unavailable").First() != null);
            var retry = viewer.Query<Button>().Where(b => b.text == "Retry").First();
            Assert.NotNull(retry);
            retry.Focus();
            using (var submit = NavigationSubmitEvent.GetPooled()) retry.SendEvent(submit);
            yield return Until(() => director == null);
            var replacement = Object.FindAnyObjectByType<MatchDirector>();
            Assert.NotNull(replacement);
            ground = replacement.gameObject;
            app.CloseMatch();
            yield return Until(() => replacement.Ready);
            yield return null;
            Assert.IsFalse(replacement.enabled);
            Assert.IsNull(ground.GetComponent<MatchFeed>().Source);
            Assert.AreEqual(Visibility.Visible, page.resolvedStyle.visibility);
        }
        finally
        {
            ViewerSettings.Store = previousStore;
            ViewerContext.Live = null;
            Object.Destroy(host);
            Object.Destroy(ground);
        }
    }

    [UnityTest]
    public IEnumerator HiddenStadiumWaitsForShadersBeforeCapturingTheGround()
    {
        var ground = new GameObject("Preparing stadium");
        var shaders = new TaskCompletionSource<bool>();
        try
        {
            var director = ground.AddComponent<MatchDirector>();
            director.enabled = false;
            director.Prepare(shaders.Task);
            yield return Until(() => ground.transform.Find("Match ball · 32 bonded panels") != null);
            // Allow the remaining build steps to run with compilation pending.
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsFalse(director.Ready);
            Assert.IsNull(director.BuildFailure);
            shaders.SetResult(true);
            yield return Until(() => director.Ready);
            Assert.IsFalse(director.enabled);
        }
        finally
        {
            shaders.TrySetResult(true);
            Object.Destroy(ground);
        }
    }

    [UnityTest]
    public IEnumerator BootOpenPauseReturnDelayAndSignOut()
    {
        using var http = new HttpClient(new Offline());
        var ground = new GameObject("Matchday");
        var host = new GameObject("Manager");
        var previousStore = ViewerSettings.Store;
        try
        {
            var director = ground.AddComponent<MatchDirector>();
            var feed = ground.GetComponent<MatchFeed>();
            var app = host.AddComponent<P11App>();
            // Exercise Start with an empty store before injecting the offline account.
            typeof(P11App).GetProperty(nameof(P11App.Tokens)).SetValue(app, new MemoryTokenStore());
            ViewerSettings.Store = new MemoryTokenStore();
            var root = host.GetComponent<UIDocument>().rootVisualElement;
            yield return Until(() => root.Q<SignInPage>() != null);
            Assert.IsFalse(director.enabled);
            Assert.IsFalse(director.Ready);
            Assert.IsNull(feed.ClipSource);
            app.enabled = false;
            app.UseSession(new P11Session("https://offline.invalid", new MemoryTokenStore(), http), http);
            ViewerContext.Session = null;
            var live = new Matches();
            ViewerContext.Live = live;
            var page = new VisualElement();
            app.ShowPage(0, page);
            yield return null;
            Assert.IsFalse(director.Ready);
            Assert.IsFalse(director.enabled);
            Assert.IsNull(feed.ClipSource);
            var match = new WatchItem { MatchId = "demo", HomeName = "Home", AwayName = "Away", State = "finished" };
            long allocated = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            app.OpenMatch(match);
            yield return Until(() => director.Ready && feed.Source?.Displayed != null && ViewerContext.BodiesStand);
            Assert.IsNull(feed.ClipSource);
            Debug.Log($"Offline match ready in {timer.ElapsedMilliseconds} ms. Unity allocated memory before entry {allocated} bytes, in match {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()} bytes.");
            Material PlayerKit() => ground.transform.Find("Home 2").GetComponent<SkinnedMeshRenderer>().sharedMaterial;
            var kitId = PlayerKit().GetEntityId();
            var managers = Array.FindAll(ground.GetComponentsInChildren<SkinnedMeshRenderer>(),
                renderer => renderer.name == "Touchline manager");
            Assert.AreEqual(2, managers.Length, "Both managers must be ready with the daylight lineup.");
            foreach (var manager in managers)
            {
                Assert.IsNotNull(manager.sharedMesh);
                Assert.IsTrue(manager.sharedMesh.vertexCount > 0);
                Assert.AreEqual(UnityEngine.Rendering.IndexFormat.UInt16, manager.sharedMesh.indexFormat);
            }
            app.ReleaseHiddenStadium();
            yield return null;
            Assert.AreEqual(kitId, PlayerKit().GetEntityId(), "Active match materials must remain loaded.");
            Assert.IsTrue(director != null, "A low memory warning must preserve an active match.");
            var replay = feed.Source;
            replay.Paused = true;
            var at = replay.AtMs;
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(at, replay.AtMs);
            app.CloseMatch();
            Assert.IsTrue(replay.Ended);
            Assert.IsNull(feed.Source);
            Assert.IsFalse(director.enabled);
            Assert.IsNotNull(page.panel);
            yield return null;
            Debug.Log($"Unity allocated memory after return {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()} bytes.");

            app.ReleaseHiddenStadium();
            yield return Until(() => ground == null);
            yield return Resources.UnloadUnusedAssets();
            Debug.Log($"Unity allocated memory after releasing the hidden stadium {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()} bytes.");
            Assert.IsFalse(Array.Exists(Resources.FindObjectsOfTypeAll<Material>(), m => m.GetEntityId().Equals(kitId)),
                "A released stadium must not retain the player kit.");
            match.State = "live";
            match.TeamId = "home";
            app.OpenMatch(match);
            director = Object.FindAnyObjectByType<MatchDirector>();
            Assert.NotNull(director);
            ground = director.gameObject;
            feed = ground.GetComponent<MatchFeed>();
            yield return Until(() => feed.Source?.Displayed != null && ViewerContext.BodiesStand);
            var viewer = root.Q<ViewerOverlay>();
            var newKit = PlayerKit();
            Assert.IsTrue(newKit != null && newKit.shader != null, "The next match must restore its kit.");
            Assert.IsTrue(viewer.HasCommands);
            viewer.ToggleSettings("example");
            var toggle = viewer.Query<Toggle>().Where(t => t.text == "30 seconds behind").First();
            Assert.NotNull(toggle);
            toggle.value = true;
            yield return Until(() => live.Delayed == 1 && feed.Source?.Displayed != null);
            Assert.IsTrue(feed.Source.Delayed);
            Assert.IsFalse(viewer.HasCommands);
            app.SignOut();
            yield return Until(() => root.Q<SignInPage>() != null);
            Assert.IsNull(feed.Source);
            Assert.IsFalse(director.enabled);
            Assert.IsNull(ViewerContext.Live);
        }
        finally
        {
            ViewerSettings.Store = previousStore;
            Object.Destroy(host);
            Object.Destroy(ground);
        }
    }
}
