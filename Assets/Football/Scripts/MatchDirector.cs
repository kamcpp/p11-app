using System.Threading.Tasks;
using UnityEngine;

/// <summary>Places the match feed in the stadium. Only the TypeScript engine decides play.</summary>
public sealed class MatchDirector : MonoBehaviour
{
    const float Length = 105f;
    const float Width = 68f;
    MatchFeed feed;
    MatchPresentation presentation;
    MatchFeed.Frame frame;
    FootballerVisual[] players;
    (int team, int number, int seed)[] appearanceKeys;

    bool usingMatchdaySquads;
    bool UseMatchdaySquads => !feed.IsLive && !feed.UseRecordedSample;

    static readonly bool PreviewLegacyReplaySquads = System.Array.IndexOf(
        System.Environment.GetCommandLineArgs(), "-footballReviewSquads") >= 0;

    // (a part of a moment over 50 ms logged: where the app's thread goes)
    static readonly System.Diagnostics.Stopwatch partClock = new System.Diagnostics.Stopwatch();
    static void Part(string what)
    {
        if (partClock.ElapsedMilliseconds > 50) Debug.Log($"[p11] {what}: {partClock.ElapsedMilliseconds} ms");
        partClock.Restart();
    }

    /// <summary>The lab's developer keys (reset, HUD, stamina, looks, sound, pause, live): off in the p11-app, where a
    /// key typed in a text box must never change the stadium (kam: "why is the camera sutied here?").</summary>
    public static bool LabKeys;

    static bool Key(KeyCode key) => LabKeys && Input.GetKeyDown(key);

    // the bodies' build, spread over frames: its state between them
    const int BuiltAFrame = 1;
    int built;
    FootballerVisual[] building;
    AtlasMatchPlayer sprintRig, sprintSource;
    bool forceSerrano, forceLegacy, useStudio, previewSquads;
    PlayerStudio studio, generated;
    SquadRecipe squad, home, away;

    string[] playerIds;

    // A dismissal changes slots but does not change the remaining players.
    // Reuse only an unambiguous subset of the same team's existing rigs.
    bool KeepRemainingPlayers(MatchFeed.PlayerPose[] roster)
    {
        if (!feed.IsLive || playerIds == null || roster.Length > players.Length ||
            usingMatchdaySquads != UseMatchdaySquads || roster.Length == 0) return false;
        var retained = new bool[players.Length];
        var lineup = new FootballerVisual[roster.Length];
        var atlas = new AtlasMatchPlayer[roster.Length];
        var keys = new (int, int, int)[roster.Length];
        var ids = new string[roster.Length];
        var came = new System.Collections.Generic.List<int>();
        int focus = -1;
        for (int i = 0; i < roster.Length; i++)
        {
            var p = roster[i];
            if (string.IsNullOrEmpty(p.id)) return false;
            int old = System.Array.IndexOf(playerIds, p.id);
            if (old < 0)
            {
                came.Add(i);
                continue;
            }
            if (retained[old] || appearanceKeys[old] != (p.team,p.number,p.squadV4) ||
                players[old].IsKeeper != p.keeper) return false;
            retained[old] = true;
            lineup[i] = players[old];
            atlas[i] = atlasPlayers[old];
            keys[i] = appearanceKeys[old];
            ids[i] = p.id;
            if (old == featuredPlayer) focus = i;
        }
        // (substitutes: only their own bodies built, the others play on; another Match's Players, or bodies of a generated squad,
        // built from the start: P11 todo 2.31)
        if (came.Count > 0 && (came.Count > SubstitutesAtOnce || came.Count == roster.Length || squad != null || home != null ||
            away != null || Look(frame) != builtLook)) return false;
        for (int i = 0; i < players.Length; i++)
            if (!retained[i]) Retire(players[i]);
        foreach (int i in came)
        {
            lineup[i] = BuildBody(i, atlas);
            lineup[i].transform.position = roster[i].position;
            Dress(lineup[i]);
            keys[i] = (roster[i].team, roster[i].number, roster[i].squadV4);
            ids[i] = roster[i].id;
            fresh.Add(lineup[i]);
        }
        if (came.Count > 0) Debug.Log($"[p11] {came.Count} substitutes' bodies built at {frame.matchSeconds:0.0} s");
        players = lineup;
        atlasPlayers = atlas;
        appearanceKeys = keys;
        playerIds = ids;
        featuredPlayer = focus;
        separationTick = -1;
        GetComponent<BootContactShadows>()?.SetPlayers(players);
        return true;
    }

    /// <summary>As many substitutes as come on together; more is another Team.</summary>
    const int SubstitutesAtOnce = 6;
    // the substitutes' bodies just built: their first pose begins where they stand
    readonly System.Collections.Generic.HashSet<FootballerVisual> fresh = new System.Collections.Generic.HashSet<FootballerVisual>();

    /// <summary>One Player's body, for its place in the moment shown.</summary>
    FootballerVisual BuildBody(int i, AtlasMatchPlayer[] atlas)
    {
        var p = frame.players[i];
        var actor = new GameObject((p.team == 0 ? "Home " : "Away ") + p.number);
        actor.transform.SetParent(transform, false);
        string club = p.team == 0 ? frame.homeName : frame.awayName;
        bool fullMatch = frame.players.Length == 22;
        var teamSquad = (p.team == 0 ? home : away) ?? (club == "Atlas FC" ? squad : null);
        bool custom = fullMatch && useStudio && club == "Atlas FC" && p.number == 3 && !p.keeper;
        bool studioOverride = custom && (usingMatchdaySquads || previewSquads) && squad == null;
        bool fromSquad = !studioOverride && teamSquad != null && p.number >= 1 && p.number <= SquadRecipe.Count &&
            (SquadRecipe.Role(p.number) == SquadRecipe.Position.Keeper) == p.keeper;
        var body = actor.AddComponent<FootballerVisual>();
        if (fromSquad)
        {
            teamSquad.Fill(generated, p.number, true);
            generated.awayKit = p.team != 0 && away != null;
            body.InitializeGenerated(i, generated);
            return body;
        }
        var profile = custom ? studio.Profile() : fullMatch ? SquadProfiles.Find(club, p.number) : null;
        bool atlasKit = profile == null ? p.team == 0 : club == "Atlas FC";
        body.Initialize(i, atlasKit, p.keeper, p.number, false, profile);
        if (!p.keeper && club == "Atlas FC" && (p.number == 8 || (!fullMatch && profile == null)))
        {
            var prefab = Resources.Load<GameObject>("Atlas/Number 8");
            if (!prefab || !prefab.TryGetComponent(out AtlasMatchPlayer model)) return body;
            atlas[i] = Instantiate(model, actor.transform, false);
            atlas[i].Bind(body, p.number);
            if (!sprintSource) sprintSource = atlas[i];
        }
        return body;
    }

#if UNITY_STANDALONE_OSX || UNITY_EDITOR
    // Metal compiles the batched blend-shape compute kernels on first use.
    // The graphics-state trace cannot warm them. A single actor was not enough
    // to select the batched path in the macOS player.
    const int WarmSkinBatch = 7;

    internal static System.Collections.IEnumerator WarmSkin(FootballerVisual actor)
    {
        if (!actor.TryGetComponent<SkinnedMeshRenderer>(out var skin) ||
            !skin.sharedMesh || skin.sharedMesh.blendShapeCount < 3) yield break;

        // Exercise the common three-shape pose under the opaque loading page.
        // Restore the exact weights before the lineup can be presented.
        float a = skin.GetBlendShapeWeight(0);
        float b = skin.GetBlendShapeWeight(1);
        float c = skin.GetBlendShapeWeight(2);
        try
        {
            for (int i = 0; i < 3; i++) skin.SetBlendShapeWeight(i, 1f);
            yield return new WaitForEndOfFrame();
        }
        finally
        {
            if (skin)
            {
                skin.SetBlendShapeWeight(0, a);
                skin.SetBlendShapeWeight(1, b);
                skin.SetBlendShapeWeight(2, c);
            }
        }
    }
#endif

    /// <summary>A body's sprint and actions.</summary>
    void Dress(FootballerVisual body)
    {
        body.UseMocapSprint(SquadSprintMotion.For(sprintRig, sprintSource));
        body.UseMatchActions(Resources.Load<MatchActionLibrary>("MatchActions"));
    }

    bool RosterChanged(MatchFeed.PlayerPose[] roster)
    {
        if (usingMatchdaySquads != UseMatchdaySquads || appearanceKeys.Length != roster.Length) return true;
        for(int i=0;i<roster.Length;i++)
        {
            var p=roster[i];
            if(appearanceKeys[i]!=(p.team,p.number,p.squadV4)) return true;
        }
        return false;
    }
    AtlasMatchPlayer[] atlasPlayers;
    Transform ball;
    GoalFinish finish;
    TurfClippings cuttings;
    TouchlineCast touchline;
    PitchAudio pitchAudio;
    StadiumScoreboard scoreboard;
    StadiumScoreboard originalGround, blueHourGround;
    int featuredPlayer = -1;
    float featuredSince;
    int viewBeforeCelebration = -1;
    static readonly int BallShaderPosition = Shader.PropertyToID("_MatchdayBall");
    Vector3 lastBall;
    int separationTick = -1;
    Vector3 tackleClearance;
    float clearanceTime;

    readonly MatchBallSpin ballSpin = new MatchBallSpin();
    float lastTime = -1;
    int lastEpoch;
    float clock;
    bool replayPaused, firstUpdate=true;
    bool showHud = true;
    bool lastLive;
    readonly MatchHud hud = new MatchHud();
    PresentationLens hudLens;
    bool manualPlayback;
    public bool ManualPlayback
    {
        get => manualPlayback;
        set
        {
            manualPlayback = value;
            if (value && Application.isPlaying) Prepare();
        }
    }
    public bool CaptureHud { get; set; }
#if UNITY_EDITOR
    public bool SkipShoulderContestsForCapture { get; set; }
#endif

    struct PivotRoll
    {
        public int player, start, touch, end;
        public Vector3 shift, releaseOffset;
        public MatchFeed.TouchPreview push;
        public int PushTick => push.tick>0 ? push.tick : end;

        public Vector3 Offset(float tick)
        {
            if(tick<=start || tick>=end) return Vector3.zero;
            float t=tick<touch ? Mathf.InverseLerp(start,touch,tick) : Mathf.InverseLerp(end,touch,tick);
            // Drive the ball across on the first tap, then let it roll
            // forward as the original trajectory catches up on the exit.
            return shift*(tick<touch?t:t*(1f+.47f*(1f-t)));
        }
    }
    PivotRoll pivot;

    // Redirect a wide ground touch when the runner brakes into a reversal.
    // Keep score, ball ownership and the broadcast camera on the feed.
    void ReadPivot(float tick,bool cut)
    {
        if(cut || !feed.HasPivotTrack || frame.restart.Active || frame.ball.y>.16f)
        {
            pivot=default;
            return;
        }
        if(pivot.end>0 && tick>=pivot.start && pivot.player<frame.players.Length)
        {
            var carrier=frame.players[pivot.player];
            if(tick<pivot.end && carrier.possession)
            {
                // Wait for the outgoing touch preview so the buffer also
                // covers the first steps beyond the release.
                if(pivot.push.tick==0 && carrier.knockOnPreview.tick==pivot.end &&
                    feed.TryEarlyPush(pivot.player,pivot.end,out var push,out var original))
                {
                    push.point+=pivot.Offset(push.tick);
                    pivot.push=push;
                    pivot.releaseOffset=push.point-original;
                }
                return;
            }
            // The knock-on releases possession. Keep the turn through the chase.
            if(tick>=pivot.end && tick<pivot.end+PivotChaseTicks) return;
        }
        pivot=default;
        for(int i=0;i<frame.players.Length;i++)
        {
            var p=frame.players[i];
            var next=p.dribblePreview;
            if(!p.possession || p.keeper || p.contactKind!=MatchFeed.ContactKind.DribbleTap ||
                p.contactAge>.08f || !next.AtTime(frame.matchSeconds) || p.kickIn>=0f) continue;
            int start=Mathf.RoundToInt(tick-p.contactAge*30f);
            int span=next.tick-start;
            if(span<5 || span>7 || Vector3.Dot(p.velocity,p.facing)>-.9f ||
                p.velocity.magnitude-next.playerVelocity.magnitude<.34f) continue;
            float side=Vector3.Dot(frame.ball-p.position,Vector3.Cross(Vector3.up,p.facing));
            if(Mathf.Abs(side)<.35f || !feed.PivotExit(i,next.tick,out var facing,out int end)) continue;
            var right=Vector3.Cross(Vector3.up,facing)*Mathf.Sign(side);
            var lane=Vector3.ProjectOnPlane(next.point-next.playerPosition,Vector3.up);
            if(Vector3.Dot(lane,right)<.32f || Vector3.Dot(facing,p.facing)<.5f) continue;
            pivot=new PivotRoll {
                player=i, start=start, touch=next.tick, end=end,
                shift=Vector3.ClampMagnitude(facing*.50f-right*.055f-lane,.62f)
            };
            break;
        }
    }

    const int PivotChaseTicks = 36;

    Vector3 PivotBall(float tick)
    {
        if(pivot.end==0 || tick<=pivot.PushTick) return frame.ball+pivot.Offset(tick);
        // Start on the earlier instep mark. Blend back to the existing
        // chase over the first stride without changing the pickup time.
        float age=tick-pivot.PushTick;
        float advance=(pivot.end-pivot.PushTick)*Mathf.SmoothStep(1f,0f,age/15f);
        // A stronger push off the boot, then let the runner catch up.
        // The lead peaks at a quarter of the chase (3.16 ticks), then
        // eases to zero with matching velocity and acceleration.
        float u=Mathf.Clamp01((tick+advance-pivot.end)/PivotChaseTicks);
        float lead=advance+30f*u*(1f-u)*(1f-u)*(1f-u);
        if(feed.TryPivotRunout(tick,pivot.end,lead,out var rolling))
            return rolling+pivot.releaseOffset*Mathf.SmoothStep(1f,0f,age/5f);
        pivot=default;
        return frame.ball;
    }

    Vector3 TackleOffset(MatchFeed.RestartState restart)
    {
        var offender = frame.players[restart.offender];
        var victim = frame.players[restart.victim];
        var gap = offender.position - victim.position;
        gap.y = 0f;
        if (separationTick != restart.tick)
        {
            // Pick a side once, from the closest point on the relative
            // approach. A radial push flips direction as the runners cross.
            separationTick = restart.tick;
            var approach = offender.velocity - victim.velocity;
            approach.y = 0f;
            float closest = Mathf.Clamp(-Vector3.Dot(gap, approach) /
                Mathf.Max(.01f, approach.sqrMagnitude), 0f, .32f);
            var side = gap + approach * closest;
            if (side.sqrMagnitude < .0004f)
                side = Vector3.Cross(Vector3.up, approach.sqrMagnitude > .01f ? approach : victim.facing);
            bool slide = offender.slideTackle.valid;
            float room = slide ? .95f : .74f;
            float distance = Mathf.Max(0f, room - Mathf.Abs(Vector3.Dot(gap, side.normalized)));
            tackleClearance = side.normalized * distance;
            clearanceTime = slide ? Mathf.Clamp(closest + .07f, .245f, .32f) : Mathf.Clamp(closest + .04f, .14f, .22f);
        }
        float load = Mathf.SmoothStep(0f, 1f, restart.age / clearanceTime);
        float release = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.83f, 1.53f, restart.age));
        float clear = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.8f, 2.25f, gap.magnitude));
        return tackleClearance * (load * (1f - release) * (1f - clear));
    }

    public void PlayAtlasMidfieldPassage()
    {
        feed.DisconnectLive();
        if (feed.ScenarioLabel != null) ReturnToMatch();
        feed.UseRecordedSample = true;
        ResetPlayback();
        clock = 67f;
        presentation.SetView(1);
        ShowMoment(clock, 1f / 60);
    }
#if UNITY_EDITOR
    public void BeginAudioCapture(int frames, int fps) => pitchAudio.BeginCapture(frames,fps);
    public void CaptureAudioFrame(int frame, int fps) => pitchAudio.CaptureFrame(frame,fps);
    public void SaveAudioCapture(string path) => pitchAudio.SaveCapture(path);
#endif
    public Camera MatchCamera => presentation.MatchCamera;
    public MatchPresentation Presentation => presentation;

    static MatchLook StartupLook(string[] args)
    {
        if (System.Array.IndexOf(args, "-footballRealisticDaylight") >= 0) return MatchLook.RealisticDaylight;
        if (System.Array.IndexOf(args, "-footballBlueHour") >= 0) return MatchLook.BlueHour;
        // Floodlights are a setting of the original presentation.
        if (System.Array.IndexOf(args, "-footballNight") >= 0 ||
            System.Array.IndexOf(args, "-footballOriginal") >= 0) return MatchLook.Original;
        return MatchLook.RealisticDaylight;
    }

    void Awake()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Debug.Log($"[p11] the stadium's Awake begins at {Time.realtimeSinceStartup:0.0} s");
        void Step(string what) { Debug.Log($"[p11] {what}: {clock.ElapsedMilliseconds} ms"); clock.Restart(); }
        Application.targetFrameRate = 60;
        feed = gameObject.AddComponent<MatchFeed>();
        // The bundled recording is loaded only by offline playback.
        Step("the feed");
        // (the list a clip ends on: kam, "Stop, then the list", "In-app list, as the Match Viewer")
        // (the replay's slider: UP13, "Live and replay, with a slider for the replay")
        // (the replay's controls are the app's, over the stadium: the lab's own bar is gone)
        // (the ads' screen time, measured when the launch asks: kam, 2026-12-09)
        AdExposure.StartIfAsked(gameObject, feed, presentation, () => frame != null ? frame.matchSeconds : 0f);
        // (where the memory goes, when the launch asks: v6 Phase 5)
#if !UNITY_WEBGL || UNITY_EDITOR
        MemoryReport.StartIfAsked(gameObject);
#endif
        // (the ad spots clickable: kam, 2026-12-09)
        gameObject.AddComponent<AdClicks>().Bind(() => frame != null ? frame.matchSeconds : 0f);
        // (each player's side and number in a drill, the pointer's tooltip on a player: kam,
        // 2026-12-12, "show the A7 or B3 next to the player in both views, in drill mode only",
        // "when hover over the playr in the pitch ... like a tooltip")
        gameObject.AddComponent<PlayerTagsOverlay>().Bind(() => presentation != null ? presentation.MatchCamera : null,
            () => frame, () => players, () => ManualPlayback, BarsOver);
        var args = System.Environment.GetCommandLineArgs();
        feed.UseRecordedSample = System.Array.IndexOf(args, "-footballReplay") >= 0;
        int scenarioArg = System.Array.IndexOf(args, "-footballScenario");
        if (scenarioArg >= 0)
        {
            if (scenarioArg + 1 >= args.Length) Debug.LogError("-footballScenario requires a recording path.");
            else try { feed.OpenScenario(args[scenarioArg + 1]); }
            catch (System.Exception error) { Debug.LogException(error); }
        }
        presentation = gameObject.AddComponent<MatchPresentation>();
        presentation.Initialize(Length, Width);
        Step("the presentation");
        hudLens = presentation.MatchCamera.GetComponent<PresentationLens>();
        hudLens.DrawHud = RenderHud;
        pitchAudio = gameObject.AddComponent<PitchAudio>();
        pitchAudio.Begin(presentation.MatchCamera,System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-footballSilent") >= 0);
    }

    // P11 hides the director before Start. Editor previews without the app still
    // build automatically, while the app explicitly requests the first match.
    void Start() => Prepare();

#if UNITY_STANDALONE && ENABLE_MONO && !UNITY_EDITOR
    // Mono otherwise compiles the entire first pose on the frame the lineup
    // appears. Resolve the managed entry points once while building the ground.
    // The worker never invokes the methods or reads scene objects.
    static Task poseWarmup;

    static void WarmPoseCode()
    {
        const System.Reflection.BindingFlags methods = System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
        try
        {
            foreach (var method in typeof(FootballerVisual).GetMethods(methods))
                if (!method.ContainsGenericParameters && !method.IsAbstract)
                    _ = method.MethodHandle.GetFunctionPointer();
        }
        catch (System.Exception error)
        {
            // The runtime can still compile on first use.
            Debug.LogWarning($"[p11] Skipping pose warm-up: {error.Message}");
        }
    }
#endif

    bool preparing;
    public System.Exception BuildFailure { get; private set; }

    public void Prepare() => Prepare(Task.CompletedTask);

    public void Prepare(Task shaderWarmup)
    {
        if (preparing || Ready || BuildFailure != null) return;
        preparing = true;
#if UNITY_STANDALONE && ENABLE_MONO && !UNITY_EDITOR
        poseWarmup ??= Task.Run(WarmPoseCode);
#endif
        StartCoroutine(PrepareParts(shaderWarmup));
    }

    System.Collections.IEnumerator PrepareParts(Task shaderWarmup)
    {
        var parts = Build(System.Environment.GetCommandLineArgs(), shaderWarmup);
        while (true)
        {
            try { if (!parts.MoveNext()) yield break; }
            catch (System.Exception error)
            {
                BuildFailure = error;
                Debug.LogException(error);
                yield break;
            }
            yield return parts.Current;
        }
    }

    /// <summary>The stadium built: its ground, its pitch, touchline, ball and first moment, one a frame.</summary>
    public bool Ready { get; private set; }

    System.Collections.IEnumerator Build(string[] args, Task shaderWarmup)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Step(string what) { Debug.Log($"[p11] {what}: {clock.ElapsedMilliseconds} ms"); clock.Restart(); }
        yield return null;
        clock.Restart();
        var look = StartupLook(args);
        if (look != MatchLook.BlueHour)
            for (var parts = StadiumBowl.Parts(transform, Length, Width, false, background: !enabled && !ManualPlayback); parts.MoveNext();)
            {
                Step("a part of the ground");
                originalGround = parts.Current;
                yield return null;
                clock.Restart();
            }
        SetLook(look);
        Step("the look");
        yield return null;
        clock.Restart();
        MatchPitch.Build(transform, Length, Width);
        Step("the pitch");
        yield return null;
        clock.Restart();
        cuttings = gameObject.AddComponent<TurfClippings>();
        cuttings.Initialize(transform);
        touchline = gameObject.AddComponent<TouchlineCast>();
        foreach (var part in touchline.BuildParts(Length, Width)) yield return part;
        Step("the touchline");
        // The app opens its feed after preparation. Keep coach construction
        // out of the first displayed match frame and bind the crests later.
        if (!enabled && ViewerContext.Look == "daylight")
            while (touchline.PrepareCoachPart()) yield return null;
        yield return null;
        clock.Restart();
        finish = new GoalFinish(transform, Length);
        ball = MatchPitch.CreateBall(transform);
        Step("the ball and finish");
        yield return null;
        clock.Restart();
        if (System.Array.IndexOf(args, "-footballAtlasPassage") >= 0)
            PlayAtlasMidfieldPassage();
        else if (enabled || ManualPlayback) ShowMoment(0, 1f / 60);
        else if (ViewerContext.Stamina || ViewerContext.Condition) hud.PreparePercentages();
        Step("the first moment");
        yield return null;
        clock.Restart();
        // The probe draws the ground even with all stadium cameras disabled.
        // Wait for the optional warm-up to finish, including its fallback path.
        while (shaderWarmup != null && !shaderWarmup.IsCompleted) yield return null;
        presentation.CaptureGroundReflection();
        Step("the ground reflection");
        Ready = true;
    }

    float pinchSpread;
    Vector2 pinchAt;
    bool pinched;

    /// <summary>Two fingers on the stadium: their spread zooms, their move pans; true while they are down, and until the
    /// last one lifts, so the camera does not swing after a pinch.</summary>
    bool TwoFingers(bool free)
    {
        if (Input.touchCount < 2)
        {
            pinchSpread = 0f;
            return pinched && (pinched = Input.touchCount > 0);
        }
        if (!pinched && !free && !dragging) return false;
        Vector2 a = Input.GetTouch(0).position, b = Input.GetTouch(1).position;
        float spread = Mathf.Max(1f, Vector2.Distance(a, b));
        Vector2 at = (a + b) * .5f;
        if (pinchSpread > 0f)
        {
            presentation.ZoomBy(pinchSpread / spread);
            presentation.Pan(at - pinchAt);
        }
        pinchSpread = spread;
        pinchAt = at;
        dragging = false;
        return pinched = true;
    }

    void Update()
    {
        if (ManualPlayback || !Ready) return;
        if (Key(KeyCode.R))
        {
            feed.DisconnectLive();
            ResetPlayback();
        }
        if (Key(KeyCode.H)) showHud = !showHud;
        ViewerKeys();
        ApplyViewerChoices();
        // (the wheel zooms the camera's framing, the middle button back to it: kam, 2026-12-09)
        // (the pointer on the app's controls is theirs, never the stadium's: kam)
        bool free = ViewerContext.PointerFree;
        if (free) presentation.Zoom(Input.mouseScrollDelta.y);
        if (free && Input.GetMouseButtonDown(2)) presentation.ResetZoom();
        // (dragging with the left button swings the camera: kam, 2026-12-09)
        // (a double click back to the camera's own place, angle and zoom: kam, 2026-12-09)
        if (free && Input.GetMouseButtonDown(0))
        {
            Vector2 at = Input.mousePosition;
            if (Time.unscaledTime - lastClick < .3f && (at - lastClickAt).sqrMagnitude < 64f)
                presentation.ResetZoom();
            lastClick = Time.unscaledTime;
            lastClickAt = at;
        }
        // (the stamina bars on and off: kam, "make stamina bar an option")
        if (Key(KeyCode.S)) showStamina = !showStamina;
        // (the ball's height for the eye on and off: UP28, "Bounded, with a switch")
        if (Key(KeyCode.B)) feed.BallHeightOn = !feed.BallHeightOn;
        // (on a phone two fingers pinch and move the camera; one finger is the left button)
        if (TwoFingers(free)) { }
        else if (Input.GetMouseButtonDown(0))
        {
            lastMouse = Input.mousePosition;
            dragging = free;
        }
        else if (dragging && Input.GetMouseButton(0))
        {
            Vector2 now = Input.mousePosition;
            presentation.Orbit(now - lastMouse);
            lastMouse = now;
        }
        // (dragging with the right button moves the camera the way the pointer goes: kam, "holding the right click
        // (drag) must drag the camera to the side user drags")
        if (Input.touchCount > 0) panning = false;
        else if (Input.GetMouseButtonDown(1))
        {
            lastPan = Input.mousePosition;
            panning = free;
        }
        else if (panning && Input.GetMouseButton(1))
        {
            Vector2 now = Input.mousePosition;
            presentation.Pan(now - lastPan);
            lastPan = now;
        }
        // (vexus-player f32a357: the looks, blue hour on V and its realistic daylight on G)
        if (Key(KeyCode.V)) SetLook(presentation.BlueHour ? MatchLook.Original : MatchLook.BlueHour);
        if (Key(KeyCode.G)) SetLook(presentation.Look == MatchLook.RealisticDaylight ?
            MatchLook.Original : MatchLook.RealisticDaylight);
        if (Key(KeyCode.M)) pitchAudio.Toggle();
        if (Key(KeyCode.Space) && feed.CanSeek) feed.PauseReplay(!feed.ReplayPaused);
        else if (Key(KeyCode.Space) && !feed.IsLive) replayPaused = !replayPaused;
        if (Key(KeyCode.L))
        {
            if (feed.ScenarioLabel != null) ReturnToMatch();
            if (feed.LiveRequested) feed.DisconnectLive();
            else feed.ConnectLive();
        }
        // The first engine delta includes the time spent building the rigs
        // and stadium. Open the match on the authored kickoff pose.
        float frameTime=firstUpdate ? 0f : Time.unscaledDeltaTime;
        firstUpdate=false;
        float dt = Mathf.Min(frameTime, .15f);
        if (!replayPaused && !feed.IsLive)
        {
            clock += frameTime;
            if (feed.ScenarioLabel != null) clock = Mathf.Min(clock, feed.Duration);
        }
        ShowMoment(clock, dt);
    }

    /// <summary>The camera, Director and look last applied from the app's choices (P11 ADR-0341).</summary>
    int appliedView = -1;
    bool? appliedDirector;
    string appliedLook;

    /// <summary>The app's choices applied again (a Match opened).</summary>
    public void ReapplyViewerChoices()
    {
        appliedView = -1;
        appliedDirector = null;
        appliedLook = null;
    }

    /// <summary>The app's camera, Director and look applied when they change (P11 ADR-0341; kam: "Option 1 + Option 2",
    /// the menu and the lab's keys).</summary>
    void ApplyViewerChoices()
    {
        if (ViewerContext.CameraView != appliedView)
        {
            appliedView = ViewerContext.CameraView;
            presentation.ChooseCamera(appliedView);
            appliedDirector = false;
        }
        if (ViewerContext.Director != appliedDirector)
        {
            appliedDirector = ViewerContext.Director;
            presentation.SetDirector(ViewerContext.Director);
        }
        if (ViewerContext.Look != appliedLook)
        {
            appliedLook = ViewerContext.Look;
            switch (appliedLook)
            {
                case "daylight": SetLook(MatchLook.RealisticDaylight); break;
                case "blue-hour": SetLook(MatchLook.BlueHour); break;
                default:
                    SetLook(MatchLook.Original);
                    presentation.SetNight(appliedLook == "night");
                    break;
            }
        }
    }

    /// <summary>The lab's camera and look keys, while no text box has the keyboard: 1 to 5 a camera, C the next, D the
    /// Director, N night, V blue hour, G daylight, each a second time back to the original look (P11 ADR-0341).</summary>
    void ViewerKeys()
    {
        if (!ViewerContext.KeysFree) return;
        for (int i = 0; i < 5; i++)
            if (Input.GetKeyDown(KeyCode.Alpha1 + i)) { ViewerContext.CameraView = i; ViewerContext.Director = false; }
        if (Input.GetKeyDown(KeyCode.C)) { ViewerContext.CameraView = (ViewerContext.CameraView + 1) % 5; ViewerContext.Director = false; }
        if (Input.GetKeyDown(KeyCode.D)) ViewerContext.Director = !ViewerContext.Director;
        string Toggle(string look) => ViewerContext.Look == look ? "original" : look;
        if (Input.GetKeyDown(KeyCode.N)) ViewerContext.Look = Toggle("night");
        if (Input.GetKeyDown(KeyCode.V)) ViewerContext.Look = Toggle("blue-hour");
        if (Input.GetKeyDown(KeyCode.G)) ViewerContext.Look = Toggle("daylight");
    }

    public void SetBlueHour(bool enabled) => SetLook(enabled ? MatchLook.BlueHour : MatchLook.Original);

    public void SetLook(MatchLook look)
    {
        if (scoreboard != null && presentation.Look == look) return;
        if (touchline) touchline.SetDaylight(look == MatchLook.RealisticDaylight);
        SetDaylightPosture(look == MatchLook.RealisticDaylight);
        // Both daylight looks share the same stadium, players and camera state.
        bool blueHour = look == MatchLook.BlueHour;
        if (scoreboard != null && blueHour == presentation.BlueHour)
        {
            presentation.SetLook(look);
            return;
        }
        if (scoreboard != null) scoreboard.gameObject.SetActive(false);
        if (blueHour)
        {
            if (blueHourGround == null) blueHourGround = StadiumBowl.Build(transform, Length, Width, true);
            scoreboard = blueHourGround;
        }
        else
        {
            if (originalGround == null) originalGround = StadiumBowl.Build(transform, Length, Width);
            scoreboard = originalGround;
        }
        scoreboard.gameObject.SetActive(true);
        presentation.SetLook(look);
    }

    void ResetPlayback(bool rebuildPlayers = false)
    {
        replayPaused = false;
        clock = 0f;
        lastTime = -1f;
        featuredPlayer = -1;
        firstUpdate = true;
        if (rebuildPlayers && players != null) RemovePlayers();
    }

    static void Retire(FootballerVisual player)
    {
        player.gameObject.SetActive(false);
        player.transform.SetParent(null, false);
        Destroy(player.gameObject);
    }

    void RemovePlayers()
    {
        foreach (var player in players) Retire(player);
        players = null;
        playerIds = null;
    }

    public void OpenScenario(string path)
    {
        feed.OpenScenario(path);
        ResetPlayback(rebuildPlayers: true);
    }

    public void OpenScenarioData(string json, string name)
    {
        feed.OpenScenarioJson(json, name);
        ResetPlayback(rebuildPlayers: true);
        ShowMoment(0, 1f / 30);
    }

    public void ReturnToMatch()
    {
        if (feed.ScenarioLabel == null) return;
        feed.ReturnToMatch();
        ResetPlayback(rebuildPlayers: true);
    }

    void SetDaylightPosture(bool enabled)
    {
        if(players==null) return;
        foreach(var player in players) player.SetDaylightPosture(enabled && finish.FeaturedScorer<0);
    }

    float poseTime;

    void PosePlayer(int i, in MatchFeed.PlayerPose p, Vector3 position, Vector3 velocity, float dt)
    {
        var player = players[i];
        finish.SetKeeperReaction(i, player);
        player.Pose(position, p.facing, velocity, p.contact, p.possession, p.shot, dt);
        player.Sit(p.sitting, dt);
        finish.PoseReaction(i, player);
    }

    // A shoulder recovery also shifts the hips and solves both knees.
    // Advance it on the same samples as the underlying stride.
    void ResolveContests(MatchFeed.Frame play, float dt, bool reset)
    {
#if UNITY_EDITOR
        if (SkipShoulderContestsForCapture) return;
#endif
        FootballerVisual.ResolveShoulderContests(play, players, dt, reset);
    }

    // A substep advances the skeleton and its contact history only. Audio,
    // the camera, boards and the match clock still update once per render.
    void AnimateBetweenFrames(Vexus.Viewer.World.StadiumSnapshot world)
    {
        var sample = feed.FromVexus(world);
        if (players == null || RosterChanged(sample.players) ||
            sample.epoch != lastEpoch) return;
        var play = finish.Present(sample, 2);
        float dt = play.matchSeconds - poseTime;
        for (int i = 0; i < players.Length; i++)
        {
            var p = play.players[i];
            players[i].SetMatchContext(play, i);
            players[i].SetBallContext(play.ball, p.contactKind, p.contactPoint, p.contactAge, p.placed);
            PosePlayer(i, p, p.position, p.velocity, dt);
            players[i].PresentHandBall(p, play.ball);
        }
        ResolveContests(play, dt, false);
        poseTime = play.matchSeconds;
    }

    public void ShowMoment(float seconds, float delta)
    {
        // (a P11 Match loading: the lab's bundled clip neither sampled nor built nor labeled meanwhile)
        if (feed.Source != null && !feed.Source.HasFrames) return;
        partClock.Restart();
        // Restore the exact rig used by the contact and stride solvers.
        SetDaylightPosture(false);
        poseTime = lastTime;
        var raw = feed.Sample(seconds, lastLive && players != null ? (long)System.Math.Round(lastTime * 1000.0) : -1,
            AnimateBetweenFrames);
        frame = finish.Present(raw, feed.IsLive ? 2 : 0);
        Part("the moment's sample");
        // (the pitch-side ads at the match's own time: kam, "the movements and change must be realistic")
        PerimeterAds.Show(frame.matchSeconds);
        Part("the ad boards");
        scoreboard.Show(frame.homeName, frame.awayName, frame.homeScore, frame.awayScore, frame.clockSeconds);
        // A feed change can replace the lineup during a seek. Keep the requested clock.
        if (players != null && RosterChanged(frame.players) && !KeepRemainingPlayers(frame.players)) RemovePlayers();
        // (UP12, kam: "Team's colours, stand-in faces (Recommended)": a match of this platform's
        // Teams dressed in their colors and crests, its players' faces by shirt number; the bodies
        // built again when the look changes, a crest arriving included)
        bool hadPlayers = players != null;
        var look = Look(frame);
        if (look != builtLook && players != null) ResetPlayback(rebuildPlayers: true);
        // (the 22 bodies built a few a frame, not all in one: a frame of a second held the app, kam: "NOTHING IN THE APP
        // MUST BLOCK THE UI THREAD"; the rest of the moment waits until they are all there)
        if (building != null && (look != builtLook || building.Length != frame.players.Length))
        {
            foreach (var b in building) if (b != null) Destroy(b.gameObject);
            if (generated) Destroy(generated);
            building = null;
        }
        if (players == null && building == null)
        {
            builtLook = look;
            ApplyLook(frame);
            Part("the look");
            usingMatchdaySquads = UseMatchdaySquads;
            building = new FootballerVisual[frame.players.Length];
            playerIds = new string[building.Length];
            appearanceKeys=new (int,int,int)[building.Length];
            atlasPlayers = new AtlasMatchPlayer[building.Length];
            // Ordinary squads only sample the sprint. BuildBody loads the full Atlas skin on demand.
            var atlasPrefab = Resources.Load<GameObject>("Atlas/Sprint");
            if (!atlasPrefab) atlasPrefab = Resources.Load<GameObject>("Atlas/Number 8");
            sprintRig = atlasPrefab ? atlasPrefab.GetComponent<AtlasMatchPlayer>() : null;
            var args = System.Environment.GetCommandLineArgs();
            forceSerrano = System.Array.IndexOf(args, "-footballSerrano") >= 0;
            forceLegacy = System.Array.IndexOf(args, "-footballCustomPlayer") >= 0;
            studio = Resources.Load<PlayerStudio>(PlayerStudio.SerranoResource);
            if (!forceSerrano && (forceLegacy || !studio || !studio.useInMatches))
                studio = Resources.Load<PlayerStudio>(PlayerStudio.Resource);
            useStudio = studio && (studio.useInMatches || forceSerrano || forceLegacy);
            squad=forceSerrano || forceLegacy || frame.players.Length!=22
                ? null : SquadRecipe.MatchSelection(args);
            home=null; away=null;
            if(!forceSerrano && !forceLegacy && frame.players.Length==22)
            {
                foreach(var entry in frame.players)
                    if(entry.squadV4>0)
                    {
                        if(entry.team==0) home??=new SquadRecipe(entry.squadV4);
                        else away??=new SquadRecipe(entry.squadV4);
                    }
                // The editor's Atlas preview can replace the local default.
                // Live teams and explicitly loaded recordings keep their own IDs.
                if (usingMatchdaySquads)
                {
                    home = squad ?? home ?? new SquadRecipe(SquadRecipe.ExampleSeed);
                    // The original fallback recording predates squad IDs.
                    away ??= new SquadRecipe(22073);
                }
            }
            // Allow old review clips without squad IDs to use the current Matchday kits.
            previewSquads = PreviewLegacyReplaySquads && feed.ScenarioLabel != null && !feed.IsLive &&
                !forceSerrano && !forceLegacy && frame.players.Length == 22 && home == null && away == null;
            if (previewSquads)
            {
                home = squad ?? new SquadRecipe(SquadRecipe.ExampleSeed);
                away = new SquadRecipe(22073);
            }
            touchline.SetSquads(home,away,frame.players,presentation.Look == MatchLook.RealisticDaylight);
            Part("the squads and the touchline");
            generated=squad==null && home==null && away==null ? null : ScriptableObject.CreateInstance<PlayerStudio>();
            sprintSource = null;
            built = 0;
            if (!ManualPlayback) return;
        }
        if (building != null)
        {
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            bool warmSkin = !ManualPlayback && !ViewerContext.BodiesStand && feed.Source != null &&
                building.Length == 22 && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Metal;
            if (warmSkin && built == building.Length - WarmSkinBatch)
                for (int i = 0; i < WarmSkinBatch; i++) StartCoroutine(WarmSkin(building[i]));
#endif
            // Prepare clips between the two sides, without starting playback.
            if (!ManualPlayback && built == building.Length / 2) pitchAudio.PrepareVoices();
            bool addingBodies = built < building.Length;
            for (int n = 0; n < BuiltAFrame && built < building.Length; n++, built++)
            {
                partClock.Restart();
                var p = frame.players[built];
                playerIds[built] = p.id;
                appearanceKeys[built] = (p.team, p.number, p.squadV4);
                building[built] = BuildBody(built, atlasPlayers);
            }
            Part($"the body {built}");
            if (built < building.Length) return;
            if (addingBodies)
            {
                foreach (var player in building) Dress(player);
                Part("dressing");
                // Leave the first full-team pose its own frame.
                if (!ManualPlayback) return;
            }
            players = building;
            building = null;
            if(generated) Destroy(generated);
            GetComponent<BootContactShadows>()?.SetPlayers(players);
        }
        ViewerContext.BodiesStand = true;
        float elapsed = frame.matchSeconds - lastTime;
        Vector3 travel = frame.ball - lastBall;
        bool cut = frame.epoch != lastEpoch || lastTime < 0 || elapsed < 0 || elapsed > .5f ||
                   travel.sqrMagnitude > 25f || feed.IsLive != lastLive;
        if (cut) presentation.SetView(presentation.CurrentView);
        // A held live frame must not advance IK history or settle a
        // second time while waiting for the next group of packets.
        if (hadPlayers && feed.IsLive && lastLive && !cut && elapsed == 0f && !feed.IsReplay)
        {
            if (presentation.Look == MatchLook.RealisticDaylight) SetDaylightPosture(true);
            return;
        }
        float tick=frame.matchSeconds*30f;
        ReadPivot(tick,cut);
        Vector3 visibleBall=PivotBall(tick);
        float animDt = cut ? 1f / 30f : Mathf.Clamp(elapsed, 0f, .15f);
        bool continuousLive = feed.IsLive && lastLive && lastTime >= 0f && frame.epoch == lastEpoch &&
            elapsed >= 0f && elapsed <= .12f;
        float playerDt = cut && !continuousLive ? animDt : Mathf.Clamp(frame.matchSeconds - poseTime, 0f, .15f);
        var restart = frame.restart;
        bool foulPair = FootballerVisual.ShowingFoulFall(restart) &&
            restart.victim >= 0 && restart.victim < players.Length &&
            restart.offender >= 0 && restart.offender < players.Length;
        if (!foulPair || lastTime < 0f || elapsed < 0f || elapsed > .5f) separationTick = -1;
        var offenderOffset = foulPair ? TackleOffset(restart) : Vector3.zero;
        // A whistle or a ball being placed on the line can cut the camera
        // while the players continue their strides. Only reset the pose of
        // players that actually changed marks.
        bool continuingRestart = cut && lastTime >= 0f && elapsed >= 0f && elapsed <= .12f &&
            feed.IsLive == lastLive && (restart.kind == MatchFeed.RestartKind.ThrowIn ||
            restart.kind == MatchFeed.RestartKind.Direct || restart.kind == MatchFeed.RestartKind.Indirect);
        int nearest = 0;
        int holder = -1;
        Vector3 holderFacing = Vector3.zero, strikerFacing = Vector3.zero;
        var launch = MatchFeed.ContactKind.None;
        float youngestLaunch = .11f;
        Vector3 westKeeper = Vector3.left * Length * .46f, eastKeeper = -westKeeper;
        float closest = float.PositiveInfinity;
        for (int i = 0; i < players.Length; i++)
        {
            var p = frame.players[i];
            players[i].BlueHourFootwork = presentation.BlueHour;
            bool redirect=pivot.end>0 && pivot.player==i;
            var aim=redirect ? pivot.Offset(p.dribblePreview.tick) : Vector3.zero;
            players[i].SetMatchContext(frame,i,aim,redirect ? pivot.push : default);
            bool tackler = foulPair && i == restart.offender;
            var position = tackler ? p.position + offenderOffset : p.position;
            // Run the sidestep through the same foot planting and braking
            // as an ordinary stride, including the walk out of the challenge.
            var strideVelocity = p.velocity;
            if (tackler && !cut && elapsed > .001f && !p.slideTackle.valid)
                strideVelocity = (position - players[i].transform.position) / elapsed;
            bool keepStride = continuousLive ||
                (continuingRestart && (players[i].transform.position - position).sqrMagnitude < .65f*.65f);
            // (a Player placed by the referee begins its pose afresh where it stands: P11 todo 1.5.32)
            Vector3 point=p.contactPoint;
            if(redirect && p.contactKind==MatchFeed.ContactKind.DribbleTap)
                point+=pivot.Offset(Mathf.Round(tick-p.contactAge*30f));
            players[i].SetBallContext(redirect?visibleBall:frame.ball, p.contactKind, point, p.contactAge,
                (cut && !keepStride) || p.placed || fresh.Remove(players[i]));
            PosePlayer(i, p, position, strideVelocity, playerDt);
            if (feed.IsLive) visibleBall = players[i].PresentHandBall(p, visibleBall);
            if (p.contactKind == MatchFeed.ContactKind.ThrowSetup ||
                (p.contactKind == MatchFeed.ContactKind.HandHold && p.possession))
            {
                holder = i;
                holderFacing = p.facing;
            }
            if (p.contactAge >= 0f && p.contactAge < youngestLaunch &&
                (p.contactKind == MatchFeed.ContactKind.Shot || p.contactKind == MatchFeed.ContactKind.HandRelease ||
                 p.contactKind == MatchFeed.ContactKind.ThrowIn))
            {
                launch = p.contactKind;
                youngestLaunch = p.contactAge;
                strikerFacing = p.facing;
            }
            if (p.keeper)
            {
                if (p.position.x < 0) westKeeper = players[i].CameraTarget;
                else eastKeeper = players[i].CameraTarget;
            }
            float distance = p.possession ? -1 : (frame.ball - p.position).sqrMagnitude;
            if (distance < closest) { closest = distance; nearest = i; }
        }
        ResolveContests(frame, feed.IsLive ? playerDt : animDt, cut);
        for (int i = 0; i < players.Length; i++)
            if (atlasPlayers[i]) atlasPlayers[i].Pose(frame, i, animDt, cut || frame.players[i].placed);
        // Both endpoints must include the final glove or throw-in correction.
        Vector3 roll = visibleBall - ball.position;
        ball.position = visibleBall;
        Shader.SetGlobalVector(BallShaderPosition, new Vector4(visibleBall.x, visibleBall.y, visibleBall.z, 1));
        // The close camera holds the passer through follow-through. A loose ball between
        // opponents should not make an operator switch lens targets every few frames.
        if (cut || featuredPlayer < 0)
        {
            featuredPlayer = nearest;
            featuredSince = frame.matchSeconds;
        }
        else if (nearest != featuredPlayer && frame.matchSeconds - featuredSince >= .55f)
        {
            float separation = (frame.ball - frame.players[featuredPlayer].position).sqrMagnitude;
            if (frame.players[nearest].possession || separation > 16f)
            {
                if (presentation.CurrentView == 4 &&
                    (frame.players[nearest].position - frame.players[featuredPlayer].position).sqrMagnitude > 16f)
                    presentation.SetView(4);
                featuredPlayer = nearest;
                featuredSince = frame.matchSeconds;
            }
        }
        Vector3 velocity = !cut && elapsed > .00001f ? travel / elapsed : Vector3.zero;
        var turn = ballSpin.Advance(roll,visibleBall.y,raw.ballCurvature,elapsed,cut,holder,holderFacing,launch,strikerFacing);
        float angle = turn.magnitude;
        if (angle > .00001f) ball.Rotate(turn / angle,angle * Mathf.Rad2Deg,Space.World);
        touchline.Present(frame, animDt, cut);
        int scorer = finish.FeaturedScorer;
        if (scorer >= 0)
        {
            if (viewBeforeCelebration < 0) viewBeforeCelebration = presentation.CurrentView;
            if (presentation.CurrentView != 4) presentation.SetView(4);
        }
        else
        {
            if (viewBeforeCelebration >= 0)
            {
                presentation.SetView(viewBeforeCelebration);
                viewBeforeCelebration = -1;
            }
            else if (!ManualPlayback)
                presentation.DirectPlay(frame, nearest);
            if ((restart.kind == MatchFeed.RestartKind.ThrowIn || RecentThrow(frame)) && presentation.CurrentView != 0)
                presentation.SetView(0);
        }
        int focusIndex = presentation.CurrentView == 4 ? featuredPlayer : nearest;
        if (scorer >= 0) focusIndex = scorer;
        bool incident = scorer < 0 && restart.Active && !restart.setup && MatchStoppage.RequiresWhistle(restart.cause);
        if (incident && restart.victim >= 0 && restart.victim < players.Length) focusIndex = restart.victim;
        Vector3 focus = frame.players[focusIndex].position;
        if (incident && restart.offender >= 0 && restart.offender < players.Length)
            focus = Vector3.Lerp(focus, frame.players[restart.offender].position, .5f);
        (Vector3 victim,Vector3 offender)? foulSubjects = null;
        if (foulPair && scorer < 0)
            foulSubjects = (players[restart.victim].transform.position,players[restart.offender].transform.position);
        Vector3? cornerGoal = null;
        if (restart.kind == MatchFeed.RestartKind.Corner && restart.setup)
            cornerGoal = Vector3.right * (Mathf.Sign(frame.ball.x) * Length * .5f);
        else
            foreach (var player in frame.players)
                if (player.contactKind == MatchFeed.ContactKind.CornerKick && player.contactAge >= 0f && player.contactAge < .55f)
                {
                    cornerGoal = Vector3.right * (Mathf.Sign(player.contactPoint.x) * Length * .5f);
                    break;
                }
        presentation.Frame(frame.ball, focus, velocity, delta, frame.matchSeconds, westKeeper, eastKeeper, cornerGoal,
            touchline.RefereePosition, scorer >= 0 ? frame.players : null, foulSubjects, finish.CelebrationFacing,
            restart.kind == MatchFeed.RestartKind.Corner && !restart.setup && restart.age >= .35f);
        cuttings.Show(frame,presentation.MatchCamera.transform.position);
        pitchAudio.Show(frame,players,elapsed,cut,ManualPlayback,touchline.RefereePosition,raw.periodEnd);
        if(presentation.Look==MatchLook.RealisticDaylight) SetDaylightPosture(true);
        lastEpoch = frame.epoch;
        lastTime = frame.matchSeconds;
        lastBall = frame.ball;
        lastLive = feed.IsLive;
    }

    static bool RecentThrow(MatchFeed.Frame play)
    {
        foreach (var p in play.players)
            if (p.contactKind == MatchFeed.ContactKind.ThrowIn && p.contactAge >= 0f && p.contactAge < .55f)
                return true;
        return false;
    }

    // Compare each side's appearance directly, without formatting a key every frame.
    ((string id, string primary, string secondary, bool crest, bool bot) home,
     (string id, string primary, string secondary, bool crest, bool bot) away) builtLook;
    bool? hudFromPage;
    Vector2 lastMouse, lastClickAt;
    /// <summary>A left-button drag begun on the stadium (one begun on the app's controls never swings the camera).</summary>
    bool dragging, panning;
    Vector2 lastPan;
    float lastClick = -1f;
    bool showStamina = true;
    bool crestsAsked;

    static ((string, string, string, bool, bool), (string, string, string, bool, bool)) Look(MatchFeed.Frame f)
    {
        bool homeBot = false, awayBot = false;
        if (f.players != null)
            for (int i = 0; i < f.players.Length; i++)
            {
                ref readonly var p = ref f.players[i];
                if (!p.bot) continue;
                if (p.team == 0) homeBot = true;
                if (p.team == 1) awayBot = true;
            }
        return ((f.homeTeamId ?? "", f.homePrimary ?? "", f.homeSecondary ?? "", TeamLook.CrestOf(f.homeTeamId) != null, homeBot),
                (f.awayTeamId ?? "", f.awayPrimary ?? "", f.awaySecondary ?? "", TeamLook.CrestOf(f.awayTeamId) != null, awayBot));
    }

    void ApplyLook(MatchFeed.Frame f)
    {
        (Color, Color)? Kit(string primary, string secondary)
        {
            var p = TeamLook.ColorOf(primary);
            if (p == null) return null;
            return (p.Value, TeamLook.ColorOf(secondary) ?? Color.white);
        }
        bool platform = f.figures != null;
        // the sides' kits where the frame names their colors: the platform's, and P11's (P11 ADR-0340)
        bool kitted = platform || !string.IsNullOrEmpty(f.homePrimary);
        var homeKit = kitted ? Kit(f.homePrimary, f.homeSecondary) : null;
        var awayKit = kitted ? Kit(f.awayPrimary, f.awaySecondary) : null;
        // (the away side in its second color when its main one is too close to the home side's: kam, 2026-12-20)
        if (homeKit.HasValue && awayKit.HasValue)
        {
            var away = Vexus.Viewer.World.TeamColors.Away_(homeKit.Value.Item1, awayKit.Value.Item1, awayKit.Value.Item2);
            awayKit = (away.main, away.second);
        }
        AthleteAppearance.SideKits[0] = homeKit;
        AthleteAppearance.SideKits[1] = awayKit;
        AthleteAppearance.SideBots[0] = builtLook.home.bot;
        AthleteAppearance.SideBots[1] = builtLook.away.bot;
        Vexus.Viewer.World.TeamColors.Set(homeKit?.Item1, awayKit?.Item1);
        AthleteAppearance.CrestOverride[0] = platform ? TeamLook.CrestOf(f.homeTeamId) : null;
        AthleteAppearance.CrestOverride[1] = platform ? TeamLook.CrestOf(f.awayTeamId) : null;
        AthleteAppearance.FacesByNumber = platform;
        FootballerVisual.RefreshCrests();
        // (the supporters' flags the two sides playing: kam, "The two teams playing (Recommended)")
        BowlGraphics.RedrawCloths(platform ? f.homeName : null, platform ? f.awayName : null);
        if (platform && !crestsAsked && f.homeTeamId != null)
        {
            crestsAsked = true;
            StartCoroutine(TeamLook.Request(f.homeTeamId, f.homeName));
            StartCoroutine(TeamLook.Request(f.awayTeamId, f.awayName));
        }
    }

    readonly System.Collections.Generic.List<BarMark> staminaBars = new System.Collections.Generic.List<BarMark>();

    static float BarSize(Camera cam, Vector3 at) => BarStack.Size(cam, at);

    /// <summary>How many bars stand over a Player's head (or an official's, `figure`) now, as the HUD draws them: what
    /// stands over them sits on them (kam).</summary>
    int BarsOver(int i, bool figure)
    {
        if (!showHud || frame == null || (ManualPlayback && !CaptureHud)) return 0;
        if (frame.periodEnd.kind == MatchFeed.PeriodEndKind.FullTime ||
            (frame.periodEnd.kind == MatchFeed.PeriodEndKind.HalfTime && frame.restart.wait > 1.2f)) return 0;
        bool stamina = ViewerContext.Stamina && showStamina;
        if (figure)
            return frame.figures != null && i < frame.figures.Length && stamina && frame.figures[i].stamina >= 0f ? 1 : 0;
        if (frame.players == null || i >= frame.players.Length) return 0;
        var p = frame.players[i];
        return (stamina && p.stamina >= 0f ? 1 : 0) + (ViewerContext.Condition && p.condition >= 0f ? 1 : 0);
    }

    /// <summary>Each player's stamina bar's place on the screen, over its head (0 to 1 from the
    /// top left) and its stamina; those behind the camera or off the screen left out.</summary>
    /// <summary>Each Player's bars over its head as the camera sees it (P11 ADR-0318).</summary>
    System.Collections.Generic.List<BarMark> StaminaBars(bool stamina, bool condition)
    {
        staminaBars.Clear();
        var cam = presentation.MatchCamera;
        if (cam == null || frame == null || players == null) return staminaBars;
        for (int i = 0; i < frame.players.Length && i < players.Length; i++)
        {
            var p = frame.players[i];
            float st = stamina ? p.stamina : -1f, co = condition ? p.condition : -1f;
            if ((st < 0f && co < 0f) || players[i] == null) continue;
            var head = players[i].transform.position + Vector3.up * 2.12f * players[i].transform.localScale.y;
            var v = cam.WorldToViewportPoint(head);
            if (v.z <= 0f || v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f) continue;
            staminaBars.Add(new BarMark { at = new Vector2(v.x, 1f - v.y), stamina = st, condition = co, size = BarSize(cam, head) });
        }
        // the officials and coaches too (kam: "also show stamina for referee and others")
        if (frame.figures != null)
            foreach (var f in frame.figures)
            {
                if (!stamina || f.stamina < 0f) continue;
                var v = cam.WorldToViewportPoint(f.position + Vector3.up * 2.05f);
                if (v.z <= 0f || v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f) continue;
                staminaBars.Add(new BarMark {
                    at = new Vector2(v.x, 1f - v.y), stamina = f.stamina, condition = -1f, size = BarSize(cam, f.position),
                });
            }
        return staminaBars;
    }

    bool? soundFromPage;
    GUIStyle soundStyle;

    /// <summary>The sound button, top right (kam, 2026-12-09: "add an audio button so usercan mute
    /// the stream"); the `M` key the same; the page's `sound` switch sets it.</summary>
    void OnGUI()
    {
        if (ManualPlayback || !Ready) return;
        if (ViewerContext.Sound.HasValue && soundFromPage != ViewerContext.Sound)
            pitchAudio.SetMuted(!(soundFromPage = ViewerContext.Sound).Value);
        if (!ViewerContext.SoundButton) return;
        soundStyle ??= new GUIStyle(GUI.skin.button) { padding = new RectOffset(4, 4, 4, 4) };
        soundOn ??= SpeakerIcon(false);
        soundOff ??= SpeakerIcon(true);
        var r = new Rect(Screen.width - 54f, 14f, 40f, 40f);
        if (GUI.Button(r, pitchAudio.Muted ? soundOff : soundOn, soundStyle)) pitchAudio.Toggle();
    }

    Texture2D soundOn, soundOff;

    /// <summary>A speaker, its waves out (sound on) or crossed (muted), white on clear.</summary>
    static Texture2D SpeakerIcon(bool muted)
    {
        const int n = 64;
        var px = new Color32[n * n];
        var ink = new Color32(255, 255, 255, 255);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            bool on = false;
            // the box and the cone
            if (x >= 8 && x < 20 && y >= 24 && y < 40) on = true;
            if (x >= 20 && x < 34 && Mathf.Abs(y - 32) <= 8 + (x - 20) * 1.1f) on = true;
            float dx = x - 34, dy = y - 32, d = Mathf.Sqrt(dx * dx + dy * dy);
            if (!muted && dx > 0 && Mathf.Abs(dy) < dx * 1.3f &&
                (Mathf.Abs(d - 12f) < 2.2f || Mathf.Abs(d - 21f) < 2.2f)) on = true;
            if (muted && x >= 40 && x <= 60 && y >= 22 && y <= 42 &&
                (Mathf.Abs((x - 40) - (y - 22)) < 2.5f || Mathf.Abs((x - 40) - (42 - y)) < 2.5f)) on = true;
            px[y * n + x] = on ? ink : new Color32(0, 0, 0, 0);
        }
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = muted ? "Sound off" : "Sound on" };
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    void RenderHud(RenderTexture target)
    {
        if (!Ready || frame == null) return;
        // (the page hosting the web build may hide it: its own score strip is shown instead)
        if (ViewerContext.Hud.HasValue && hudFromPage != ViewerContext.Hud)
            showHud = (hudFromPage = ViewerContext.Hud).Value;
        if (!showHud || frame == null || (ManualPlayback && !CaptureHud)) return;
        // (a clip is marked as one, with its source, where a match shows LIVE: UP26; kam,
        // 2026-12-09: "use "o REC" or "o CLIP" for the clips")
        string state = Vexus.Viewer.World.ViewerLabels.State(feed.IsLive, feed.LiveRequested, replayPaused || feed.ReplayPaused,
            feed.ScenarioLabel, clock >= feed.Duration, feed.ClipSource, feed.IsReplay);
        hud.Show(target, frame, state, Length, Width, !presentation.IncidentCloseup && ViewerContext.Radar,
            ViewerContext.Scoreboard, ViewerContext.Decisions,
            (ViewerContext.Stamina && showStamina) || ViewerContext.Condition
                ? StaminaBars(ViewerContext.Stamina && showStamina, ViewerContext.Condition)
                : null);
    }

    void OnDestroy()
    {
        if (hudLens != null && hudLens.DrawHud == RenderHud) hudLens.DrawHud = null;
        hud.Dispose();
        PlayerHeads.ClearCache();
    }
}
