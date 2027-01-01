using System.IO;
using GraphicsStateCollection = UnityEngine.Rendering.GraphicsStateCollection;
using System.Linq;
using System.Threading.Tasks;
using P11.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class P11App
{
    // Shader traces are optional and specific to the graphics API.
    const string StatesFile = "P11/stadium.graphicsstate";

    static async System.Threading.Tasks.Task WarmShaders()
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var path = Path.Combine(Application.streamingAssetsPath, StatesFile);
#if UNITY_ANDROID && !UNITY_EDITOR
        using var request = UnityEngine.Networking.UnityWebRequest.Get(path);
        request.timeout = 10;
        await request.SendWebRequest();
        if (request.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
        {
            Debug.Log("[p11] No shader trace available for this build.");
            return;
        }
        path = Path.Combine(Application.temporaryCachePath, "stadium.graphicsstate");
        await File.WriteAllBytesAsync(path, request.downloadHandler.data);
#else
        if (!File.Exists(path)) return;
#endif
        var states = new GraphicsStateCollection();
        if (!states.LoadFromFile(path) || states.graphicsDeviceType != SystemInfo.graphicsDeviceType ||
            states.runtimePlatform != Application.platform)
        {
            Debug.Log("[p11] Skipped incompatible stadium shader trace.");
            return;
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
        await MetalLibraries.Prepare();
#endif
        int total = states.totalGraphicsStateCount;
        int lastFrame = -1;
        async Task WarmGroup(GraphicsStateCollection group, int batch)
        {
            while (!group.isWarmedUp)
            {
                // Both groups resume on the main thread. Metal can block inside
                // scheduling, so submit at most one batch per loading frame.
                while (Time.frameCount == lastFrame) await Awaitable.NextFrameAsync();
                lastFrame = Time.frameCount;
                int before = group.completedWarmupCount;
                var job = group.WarmUpProgressively(batch, default);
                Unity.Jobs.JobHandle.ScheduleBatchedJobs();
                while (!job.IsCompleted) await Awaitable.NextFrameAsync();
                job.Complete();
                if (group.completedWarmupCount <= before)
                    throw new System.InvalidOperationException("Shader warm-up made no progress.");
            }
        }

        // Serrano's two large passes can each keep a Metal job busy for
        // hundreds of milliseconds. Let other shaders progress in that time.
        var surfaces = SeparateSurfaces(states, path);
        if (surfaces == null) await WarmGroup(states, 3);
        else await Task.WhenAll(WarmGroup(surfaces, 1), WarmGroup(states, 4));
        Debug.Log($"[p11] {total} shader states warmed in {clock.ElapsedMilliseconds} ms");
    }

    static GraphicsStateCollection SeparateSurfaces(GraphicsStateCollection states, string path)
    {
        if (states.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Metal) return null;
        var variants = new System.Collections.Generic.List<GraphicsStateCollection.ShaderVariant>();
        states.GetVariants(variants);
        const string surface = "FootballPrompt/Serrano";
        if (!variants.Exists(v => v.shader && v.shader.name == surface)) return null;

        var surfaces = new GraphicsStateCollection();
        if (!surfaces.LoadFromFile(path)) return null;
        int total = states.totalGraphicsStateCount;
        foreach (var variant in variants)
        {
            if (!variant.shader) continue;
            var other = variant.shader.name == surface ? states : surfaces;
            other.RemoveVariant(variant.shader, variant.passId, variant.keywords);
        }
        if (states.totalGraphicsStateCount + surfaces.totalGraphicsStateCount == total &&
            states.totalGraphicsStateCount > 0 && surfaces.totalGraphicsStateCount > 0) return surfaces;

        // A changed or partially resolved trace can still warm as one group.
        if (!states.LoadFromFile(path)) throw new System.InvalidOperationException("Cannot reload stadium shader trace.");
        return null;
    }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
    /// <summary>The shader states a run uses, recorded to ship (the development arguments, <c>-p11TracePso</c> a file):
    /// saved when the run quits.</summary>
    static GraphicsStateCollection tracing;

    static void TraceShaders()
    {
        if (Arg("-p11TracePso") is not string file) return;
        tracing = new GraphicsStateCollection();
        Debug.Log($"[p11] tracing the shader states: {tracing.BeginTrace()}");
        Application.quitting += () =>
        {
            tracing.EndTrace();
            Debug.Log($"[p11] {tracing.totalGraphicsStateCount} shader states traced, saved: {tracing.SaveToFile(file)}");
        };
    }
#endif

    Task preparation;

    void BindStadium(MatchDirector director)
    {
        stadium = director != null ? director.gameObject : null;
        feed = director != null ? director.GetComponent<MatchFeed>() : null;
        MatchDirector.LabKeys = false;
        if (director != null && director.Presentation != null) director.Presentation.KeyboardControls = false;
        stadiumScripts = System.Array.Empty<Behaviour>();
        stadiumShown = true;
        ShowStadium(false);
    }

    // Retain a warm stadium for the next match unless the OS requests memory.
    // The viewer also owns the ground during preparation, before it has a feed.
    internal void ReleaseHiddenStadium()
    {
        if (stadium == null || viewerBar == null || viewerBar.style.display == DisplayStyle.Flex) return;
        matchRequest++;
        Destroy(stadium);
        stadium = null;
        feed = null;
        cameras = System.Array.Empty<Camera>();
        stadiumScripts = System.Array.Empty<Behaviour>();
        preparation = null;
        StartCoroutine(UnloadAfterDestruction());
    }

    System.Collections.IEnumerator UnloadAfterDestruction()
    {
        yield return null;
        if (stadium == null) FootballerVisual.ReleaseKitCaches();
        yield return Resources.UnloadUnusedAssets();
    }

    async Task WarmStadium()
    {
        var director = stadium.GetComponent<MatchDirector>();
        var shaders = WarmShaders();
        director.Prepare(shaders);
        try { await shaders; }
        catch (System.Exception e) { Debug.LogWarning($"[p11] Skipping shader warm-up: {e.Message}"); }
        while (director != null && !director.Ready)
        {
            if (director.BuildFailure != null) throw director.BuildFailure;
            await Awaitable.NextFrameAsync(destroyCancellationToken);
        }
        if (director == null) throw new System.InvalidOperationException("Stadium unloaded.");
    }

    Camera[] cameras = new Camera[0];
    Behaviour[] stadiumScripts = new Behaviour[0];
    bool stadiumShown = true;

    /// <summary>The stadium shown or not, never switched off: a switch of its whole tree (crowds, rigs, boards) took a
    /// second of the app's thread each time (measured). Hidden: its cameras draw nothing, its scripts and their
    /// on-screen labels stop, its sound pauses; nothing of it behind the pages (kam: "sign in page must be sign in
    /// page").</summary>
    void ShowStadium(bool shown)
    {
        if (stadium == null || shown == stadiumShown) return;
        // (its cameras gathered each time: the stadium's build adds some after the start)
        cameras = stadium.GetComponentsInChildren<Camera>(true);
        if (stadiumScripts.Length == 0)
        {
            stadiumScripts = new Behaviour[]
            {
                stadium.GetComponent<MatchDirector>(), stadium.GetComponent<MatchPresentation>(),
                stadium.GetComponent<AdClicks>(), stadium.GetComponent<PlayerTagsOverlay>(),
            };
        }
        stadiumShown = shown;
        foreach (var c in cameras) if (c != null) c.enabled = shown;
        foreach (var b in stadiumScripts) if (b != null) b.enabled = shown;
        AudioListener.pause = !shown;
        if (shown) Phone.HeardInSilentMode();
    }

    /// <summary>A Match chosen on Watch: the stadium uncovered, live or replayed.</summary>
    Button commandsButton;
    CommandsPanel commands;
    MatchWatcher watcher;
    FriendlyWatcher friendlies;

    void ToggleCommands()
    {
        if (commands == null) return;
        commands.style.display = commands.style.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None;
    }

    /// <summary>The commands for this Match: only for its live side's User (the web's "commanding").</summary>
    void CommandsFor(WatchItem m, bool delayed)
    {
        commands?.RemoveFromHierarchy();
        commands = null;
        bool mine = m.Live && !delayed && !string.IsNullOrEmpty(m.TeamId);
        overlay.HasCommands = mine;
        commandsButton.style.display = mine ? DisplayStyle.Flex : DisplayStyle.None;
        if (!mine) return;
        commands = new CommandsPanel(Live, Session.Api, () => feed != null ? feed.Source : null, m.MatchId, m.TeamId,
            () => ProgressFor(m.TeamId).Mark(ManagerStep.Instructions));
        commands.style.display = DisplayStyle.None;
        overlay.AddCommands(commands);
    }

    int matchRequest;

    public void OpenMatch(WatchItem m)
    {
        // Retrying preparation or changing the delay is still the same selection.
        Analytics?.SelectMatch(m);
        OpenMatch(m, false);
    }

    async void OpenMatch(WatchItem m, bool delayed)
    {
        lookup++;
        int request = ++matchRequest;
        if (feed != null) feed.DisconnectLive();
        commands?.RemoveFromHierarchy();
        commands = null;
        overlay.HasCommands = false;
        commandsButton.style.display = DisplayStyle.None;
        overlay.BeginMatch();
        viewerTitle.text = $"{m.HomeName}  –  {m.AwayName}{(m.Live ? "" : "    replay")}".ToUpperInvariant();
        Show(viewerBar);
        MatchWatcher.Watching = m.MatchId;
        ViewerContext.Scoreboard = false;
        overlay.ChangeDelay = m.Live ? value => OpenMatch(m, value) : null;
        try
        {
            if (stadium == null || preparation?.IsFaulted == true)
            {
                if (stadium != null)
                {
                    stadium.SetActive(false);
                    Destroy(stadium);
                }
                BindStadium(new GameObject("Matchday").AddComponent<MatchDirector>());
                preparation = null;
            }
            var settings = ViewerSettings.LoadAsync(Session?.Me?.Id, () => this != null && request == matchRequest);
            await Task.WhenAll(preparation ??= WarmStadium(), settings);
        }
        catch (System.Exception e)
        {
            if (this == null || request != matchRequest) return;
            Debug.LogWarning($"[p11] Stadium preparation failed: {e.Message}");
            Analytics?.Track("Match:PreparationFailed");
            overlay.PreparationFailed(() => OpenMatch(m, delayed));
            return;
        }
        if (request != matchRequest || this == null) return;
        CommandsFor(m, delayed);
        // the account's camera, Director and look on the Match opened (P11 ADR-0341)
        stadium.GetComponent<MatchDirector>()?.ReapplyViewerChoices();
        // in the kits the sides wear (P11 ADR-0340)
        feed.OpenInstance(m.MatchId, !m.Live, m.HomeName, m.AwayName, new[] { m.HomeShirt, m.HomeTrim, m.AwayShirt, m.AwayTrim }, delayed);
        Analytics?.StadiumReady();
        overlay.Open(new MatchInfo
        {
            MatchId = m.MatchId, HomeName = m.HomeName, AwayName = m.AwayName, HomeCountry = m.HomeCountry, AwayCountry = m.AwayCountry,
            HomeFlag = m.HomeFlag, AwayFlag = m.AwayFlag, StartedAt = m.KickoffAt,
            HomeShirt = m.HomeShirt, HomeTrim = m.HomeTrim, AwayShirt = m.AwayShirt, AwayTrim = m.AwayTrim,
        }, !m.Live);
        Show(viewerBar);
        // the sides' Teams and their Players' names, for the labels and the scorers
        try
        {
            var info = await Info.Info(m.MatchId);
            if (request != matchRequest || this == null) return;
            overlay.Open(info, !m.Live);
            // the Ability categories, for the inspector's Ability Diagram (P11 ADR-0343); not read, the names still are
            try
            {
                var config = await Session.Api.ConfigAbilities();
                if (request != matchRequest || this == null) return;
                overlay.Categories = (config?["categories"] as Newtonsoft.Json.Linq.JArray ?? new Newtonsoft.Json.Linq.JArray())
                    .Select(c => ((string)c["name"], (c["abilities"] as Newtonsoft.Json.Linq.JArray ?? new Newtonsoft.Json.Linq.JArray())
                        .Select(a => ((string)a["id"], (string)a["name"])).ToList()))
                    .ToList();
            }
            catch (System.Exception e) { Debug.Log($"[p11] the Ability categories not read: {e.Message}"); }
            if (request != matchRequest || this == null) return;
            // every Player's Abilities, both sides, a Club's or a Bot's, as the engine plays them (P11 todo 1.5.58)
            foreach (var side in new[] { info.HomeAbilities, info.AwayAbilities })
                foreach (var kv in side)
                    overlay.Abilities[kv.Key] = kv.Value;
            foreach (var team in new[] { info.HomeTeamId, info.AwayTeamId })
            {
                if (string.IsNullOrEmpty(team)) continue;
                var people = await Info.People(team);
                if (request != matchRequest || this == null) return;
                // the Players' Abilities, for the inspector's Ability Diagram (P11 ADR-0343)
                foreach (var kv in people.Abilities) overlay.Abilities[kv.Key] = kv.Value;
                if (feed.Source != null)
                {
                    foreach (var kv in people.Names) feed.Source.Names[kv.Key] = kv.Value;
                    if (people.CaptainId != null) feed.Source.Captains.Add(people.CaptainId);
                }
            }
        }
        catch (System.Exception e) { Debug.Log($"[p11] the Match's sides not read: {e.Message}"); }
    }
}
