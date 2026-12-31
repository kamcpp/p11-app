using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Reproduce the Mac player and capture frames directly from the match camera.</summary>
[InitializeOnLoad]
public static class MatchdayTools
{
    const string ScenePath = "Assets/Football/Scenes/Matchday.unity";
    const string FixturesPath = "Assets/Football/Editor/Fixtures";
    const string CaptureKey = "FootballPrompt.CaptureRequested";
    const string ComparisonBatchKey = "FootballPrompt.ComparisonBatch";
    enum Reel { Original, Polish, Proof, Matchday, Broadcast, Keeper, NightProof, NightMatchday, ThrowIn, Motion, Shoulder, Dive, Gameplay, CurrentComparison, BlueHourComparison, DaylightPair }
    readonly struct Shot
    {
        public readonly int view, frames;
        public readonly float start;
        public Shot(int view, float start, int frames)
        {
            this.view = view; this.start = start; this.frames = frames;
        }
    }

    static readonly Shot[] Original = { new Shot(2, 2f, 75), new Shot(0, 8.2f, 255), new Shot(1, 7.75f, 270) };
    static readonly Shot[] Polish = { new Shot(1, 7.75f, 255), new Shot(0, 45f, 255), new Shot(3, 47.5f, 180) };
    static readonly Shot[] Keeper = { new Shot(1,0f,216) };
    static readonly Shot[] ThrowIn = { new Shot(1,0f,180) };
    static readonly Shot[] Broadcast = { new Shot(0, 0f, 3600) };
    static readonly Shot[] Gameplay = { new Shot(0, 37.5f, 1680) };
    // Production footage in match seconds. The last angle continues beyond the goal line.
    static readonly Shot[] Matchday = {
        new Shot(2, 3f, 168), new Shot(1, 7.75f, 510),
        new Shot(0, 45f, 564), new Shot(3, 49.3f, 306),
        new Shot(4, 62.05f, 276)
    };
    static readonly Shot[] Movement = {
        new Shot(1, 8.55f, 150), new Shot(1, 11.78f, 113),
        new Shot(1, 13.45f, 105), new Shot(1, 14.80f, 111),
        new Shot(4, 48.07f, 91), new Shot(3, 52.43f, 144)
    };
    static readonly Shot[] Shoulder = { new Shot(1,108.25f,84), new Shot(1,108.25f,84) };
    static readonly Shot[] Dive = { new Shot(3,23f/60f,84) };
    // One continuous passage, with the same three edits in both looks.
    static readonly Shot[] Comparison = {
        new Shot(0,117f,102), new Shot(1,120.4f,108),
        new Shot(0,124f,405), new Shot(3,137.5f,135)
    };
    static readonly Shot[] ComparisonProof = {
        new Shot(0,119.5f,1), new Shot(1,121.3f,1), new Shot(0,128.7f,1),
        new Shot(0,136.4f,1), new Shot(3,139.1f,1), new Shot(3,141.2f,1)
    };
    // Camera positions used only for close inspection of physical props. The scene,
    // skinned rigs, character positions, grade and materials are the shipping ones.
    static void Photograph(int shot, Camera cam)
    {
        Vector3 eye, aim;
        float fov;
        switch (shot)
        {
            case 20: // Away bench and technical area, facing the north stand
                eye = new Vector3(7.5f,1.32f,26f);
                aim = new Vector3(11.6f,1.04f,36.0f);
                fov = 30f;
                break;
            case 21: // Original long-lens television camera on the west apron
                eye = new Vector3(-49.2f,1.40f,-10f);
                aim = new Vector3(-56.1f,1.17f,-15.75f);
                fov = 22f;
                break;
            default: return;
        }
        FixCamera(cam,eye,aim,fov);
    }

    static void FixCamera(Camera camera, Vector3 eye, Vector3 aim, float fov)
    {
        camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,Vector3.up));
        camera.fieldOfView = fov;
        camera.GetComponent<PresentationLens>().Focus((aim-eye).magnitude,true,false);
    }

    // Render the same instants after a short camera/pose warm-up for lighting and animation reviews.
    static readonly Shot[] Proof = {
        new Shot(2, 4f, 1), new Shot(0, 48.8f, 1), new Shot(1, 11.93f, 1),
        new Shot(1, 12.76f, 1), new Shot(3, 53.18f, 1), new Shot(4, 65.46f, 1),
        new Shot(3, 53.74f, 1), new Shot(4, 9.33f, 1),
        new Shot(1, 11.25f, 1), new Shot(1, 11.55f, 1), new Shot(1, 11.85f, 1),
        new Shot(1, 15.20f, 1), new Shot(1, 15.30f, 1), new Shot(1, 15.40f, 1),
        new Shot(1, 15.4667f, 1), new Shot(1, 15.55f, 1), new Shot(1, 15.65f, 1),
        new Shot(3, 53.25f, 1), new Shot(3, 53.64f, 1), new Shot(1, 93.8f, 1),
        new Shot(2, 10f, 1), new Shot(2, 14f, 1)
    };
    static Reel reel;
    static Shot[] shots;
    static string folder;
    static bool DaylightPair => reel == Reel.DaylightPair;
    static bool Comparing => reel == Reel.CurrentComparison || reel == Reel.BlueHourComparison || DaylightPair;
    static bool ComparisonStills => Array.IndexOf(Environment.GetCommandLineArgs(), "-footballComparisonStills") >= 0;
    static int Width => DaylightPair ? 2674 : Comparing ? 1280 : reel == Reel.Original || reel == Reel.Polish ? 1600 : 1920;
    static int Height => DaylightPair ? 1474 : Width * 9 / 16;
    static bool Inspection => reel == Reel.Proof || reel == Reel.NightProof;
    static bool Master => reel == Reel.Matchday || reel == Reel.NightMatchday;
    static bool RecordAudio => reel == Reel.Gameplay || reel == Reel.Motion || reel == Reel.Shoulder || reel == Reel.Dive ||
        (reel == Reel.CurrentComparison && !ComparisonStills);
    static bool Night => reel == Reel.NightProof || reel == Reel.NightMatchday;
    static bool Warmup => Master || Inspection || reel == Reel.Motion || reel == Reel.Shoulder || reel == Reel.Dive || reel == Reel.Gameplay;
    static int Rate => reel == Reel.Keeper || reel == Reel.ThrowIn ? 120 : Warmup || DaylightPair ? 60 : 30;
    static int shotIndex, shotFrame, warmupUpdates;
    static MatchDirector director;
    static RenderTexture target;
    static Texture2D readback;
    static int index;
    static MatchdayTools()
    {
        EditorApplication.delayCall += SetPlayScene;
        EditorSceneManager.activeSceneChangedInEditMode += (_, _) => SetPlayScene();
        EditorApplication.playModeStateChanged += OnMode;
    }

    static void SetPlayScene()
    {
        // (vexus-player's f32a357 also plays its Scenario Lab, which the Stadium Viewer leaves out: UP14)
        var path = EditorSceneManager.GetActiveScene().path;
        // The Test Framework owns its temporary bootstrap scene. Overriding it
        // launches the real app and leaves the PlayMode runner waiting forever.
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-runTests") >= 0 ||
            path.StartsWith("Assets/InitTestScene", StringComparison.Ordinal))
        {
            EditorSceneManager.playModeStartScene = null;
            return;
        }
        SetPlayScene(path == MidfieldReferenceExport.ScenePath ||
            path == MidfieldReferenceExport.StagingPath ? path : ScenePath);
    }

    static void SetPlayScene(string path)
    {
        var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        if (scene != null) EditorSceneManager.playModeStartScene = scene;
    }

    [MenuItem("Football/Open match scene")]
    public static void OpenScene()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene(ScenePath);
    }

    const string AtlasPassageKey = "FootballPrompt.AtlasMidfieldPassage";

    [MenuItem("Football/Play Atlas midfield passage")]
    public static void PlayAtlasPassage()
    {
        if (EditorApplication.isPlaying)
        {
            UnityEngine.Object.FindAnyObjectByType<MatchDirector>()?.PlayAtlasMidfieldPassage();
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ScenePath);
        SetPlayScene(ScenePath);
        SessionState.SetBool(AtlasPassageKey, true);
        EditorApplication.isPlaying = true;
    }

    [MenuItem("Football/Open scenario replay", true)]
    static bool CanOpenScenario() => EditorApplication.isPlaying;

    [MenuItem("Football/Open scenario replay")]
    static void OpenScenario()
    {
        string path = EditorUtility.OpenFilePanel("Open a scenario replay", "", "json");
        if (string.IsNullOrEmpty(path)) return;
        var director = UnityEngine.Object.FindAnyObjectByType<MatchDirector>();
        if (director == null) return;
        try { director.OpenScenario(path); }
        catch (Exception error) { EditorUtility.DisplayDialog("Could not open scenario", error.Message, "OK"); }
    }

    [MenuItem("Football/Return to match", true)]
    static bool CanReturnToMatch() => CanOpenScenario();

    [MenuItem("Football/Return to match")]
    static void ReturnToMatch() => UnityEngine.Object.FindAnyObjectByType<MatchDirector>()?.ReturnToMatch();

    [MenuItem("Football/Build Mac player", true)]
    static bool CanBuildMac() => !EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem("Football/Build Mac player")]
    public static void BuildMac() => BuildMac(ScenePath, "VEXUS Matchday", "VEXUS-Matchday");

    static void BuildMac(string scene, string product, string filename)
    {
        if (!CanBuildMac())
        {
            Debug.LogWarning("Stop Play Mode before building the Mac player.");
            return;
        }
        PlayerSettings.productName = product;
        PlayerSettings.companyName = "FootballPrompt";
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1600;
        PlayerSettings.defaultScreenHeight = 900;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;
        Directory.CreateDirectory("Builds");
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { scene }, target = BuildTarget.StandaloneOSX,
            locationPathName = "Builds/" + filename + ".app", options = BuildOptions.None
        });
        if (result.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Mac build ended with " + result.summary.result);
        Debug.Log("Built " + result.summary.outputPath);
    }

    /// <summary>The web build (v6 Phase 5, UP25; kam, 2026-12-08: "WebGPU, WebGL 2 fallback
    /// (Recommended)"): WebGPU first and WebGL 2 second, Brotli-compressed with no decompression in
    /// the page (its server sends the files as they are, `Content-Encoding: br`), into
    /// `Builds/web`; `make stadiumviewer-web`.</summary>
    // (the big textures stored raw for every platform, compressed for the web: v6 Phase 5, kam,
    // 2026-12-09, "do 1 and 2 now"; the squad's portraits alone 85 MB raw)
    static readonly string[] WebCompressed = {
        "Assets/Football/Resources/SquadPortraitUV.png",
        "Assets/Football/Resources/SquadFaceDetails.png",
        "Assets/Football/Resources/SquadLimbDetails.png",
        "Assets/Football/Resources/DoruvaLimbDetail.png",
        "Assets/Football/Showcase/FullPlayerStudy/jersey.png",
        "Assets/Football/Showcase/FullPlayerStudy/shorts.png",
        "Assets/Football/Showcase/FullPlayerStudy/socks.png",
    };

    /// <summary>Each of those given the web's own setting, compressed at its full size (a block
    /// format the browser decodes on the GPU); the others' settings untouched.</summary>
    static void CompressForWeb()
    {
        foreach (var path in WebCompressed)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) { Debug.LogWarning("No texture at " + path); continue; }
            var web = importer.GetPlatformTextureSettings("WebGL");
            if (web.overridden && web.textureCompression == TextureImporterCompression.Compressed) continue;
            web.overridden = true;
            web.maxTextureSize = importer.maxTextureSize;
            web.format = TextureImporterFormat.Automatic;
            web.textureCompression = TextureImporterCompression.Compressed;
            importer.SetPlatformTextureSettings(web);
            importer.SaveAndReimport();
            Debug.Log("Compressed for the web: " + path);
        }
    }

    [MenuItem("Football/Build web player")]
    public static void BuildWeb()
    {
        if (!CanBuildMac())
        {
            Debug.LogWarning("Stop Play Mode before building the web player.");
            return;
        }
        PlayerSettings.productName = "VEXUS Matchday";
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] {
            UnityEngine.Rendering.GraphicsDeviceType.WebGPU,
            UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.WebGL.dataCaching = true;
        // (its own page, the canvas filling the frame: kam, 2026-12-09, "the 3D must be drawn on the
        // whole green background")
        PlayerSettings.WebGL.template = "PROJECT:Vexus";
        // (its memory let grow to WebAssembly's 4 GB: the first build on the plane stopped with
        // "OOM" at the default 2 GB, the trial having measured about 2 GB; the art's cut is its
        // own item)
        PlayerSettings.WebGL.maximumMemorySize = 4096;
        // (no symbols file: it named the IL2CPP recursion's functions, solved; content-named files
        // leave the template no name for it)
        PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
        // (each file named by its content, so a browser's week-long cache of Build/ never serves an
        // older build's file under the same name: kam, 2026-12-09, "fix the caching"; the output
        // emptied first, so no older build's files are shipped beside it)
        PlayerSettings.WebGL.nameFilesAsHashes = true;
        if (Directory.Exists("Builds/web")) Directory.Delete("Builds/web", true);
        CompressForWeb();
        PlayerSettings.runInBackground = true;
        Directory.CreateDirectory("Builds");
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { ScenePath }, target = BuildTarget.WebGL,
            locationPathName = "Builds/web", options = BuildOptions.None
        });
        if (result.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Web build ended with " + result.summary.result);
        Debug.Log("Built " + result.summary.outputPath + ", " + result.summary.totalSize + " bytes");
    }

    [MenuItem("Football/Capture match reel")]
    public static void Capture() => StartCapture(Reel.Original);

    [MenuItem("Football/Capture polished match")]
    public static void CapturePolished() => StartCapture(Reel.Polish);

    [MenuItem("Football/Capture review stills")]
    public static void CaptureProof() => StartCapture(Reel.Proof);

    [MenuItem("Football/Capture matchday master")]
    public static void CaptureMatchday() => StartCapture(Reel.Matchday);

    [MenuItem("Football/Capture full broadcast")]
    public static void CaptureBroadcast() => StartCapture(Reel.Broadcast);

    [MenuItem("Football/Capture match-speed passage")]
    public static void CaptureGameplay() => StartCapture(Reel.Gameplay);

    [MenuItem("Football/Capture movement study")]
    public static void CaptureMotion() => StartCapture(Reel.Motion);

    [MenuItem("Football/Capture shoulder comparison")]
    public static void CaptureShoulder() => StartCapture(Reel.Shoulder);

    [MenuItem("Football/Capture goalkeeper dive")]
    public static void CaptureDive() => StartCapture(Reel.Dive);

    [MenuItem("Football/Capture keeper study")]
    public static void CaptureKeeper() => StartCapture(Reel.Keeper);

    [MenuItem("Football/Capture throw-in study")]
    public static void CaptureThrowIn() => StartCapture(Reel.ThrowIn);

    [MenuItem("Football/Capture floodlight stills")]
    public static void CaptureNightProof() => StartCapture(Reel.NightProof);

    [MenuItem("Football/Capture floodlight master")]
    public static void CaptureNightMaster() => StartCapture(Reel.NightMatchday);

    [MenuItem("Football/Capture current comparison passage")]
    public static void CaptureCurrentComparison() => StartCapture(Reel.CurrentComparison);

    [MenuItem("Football/Capture Blue Hour comparison passage")]
    public static void CaptureBlueHourComparison() => StartCapture(Reel.BlueHourComparison);

    [MenuItem("Football/Capture daylight comparison at 00-15")]
    public static void CaptureDaylightPair() => StartCapture(Reel.DaylightPair);

    // Batch capture retains the graphics device and exits only after Play Mode.
    public static void CaptureComparisonBatch()
    {
        var args = Environment.GetCommandLineArgs();
        var requested = Array.IndexOf(args, "-footballComparisonLook");
        var capture = (requested >= 0 && requested+1 < args.Length ? args[requested+1] : "") switch
        {
            "current" => Reel.CurrentComparison,
            "blue-hour" => Reel.BlueHourComparison,
            "daylight-pair" => Reel.DaylightPair,
            _ => throw new ArgumentException("Use -footballComparisonLook current, blue-hour or daylight-pair.")
        };
        EditorSceneManager.OpenScene(ScenePath);
        if (UnityEngine.Object.FindAnyObjectByType<MatchDirector>() == null)
            throw new InvalidOperationException("The match scene did not load its MatchDirector component.");
        SessionState.SetBool(ComparisonBatchKey,true);
        SessionState.SetInt(ComparisonBatchKey + ".Exit",1);
        StartCapture(capture);
    }

    static void StartCapture(Reel requested)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Stop Play Mode before recording a new reel.");
            return;
        }
        SetPlayScene(ScenePath);
        SessionState.SetInt(CaptureKey + ".Reel", (int)requested);
        SessionState.SetBool(CaptureKey, true);
        EditorApplication.isPlaying = true;
    }

    static void OnMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(AtlasPassageKey, false))
        {
            SessionState.EraseBool(AtlasPassageKey);
            UnityEngine.Object.FindAnyObjectByType<MatchDirector>()?.PlayAtlasMidfieldPassage();
        }
        if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(CaptureKey, false))
        {
            SessionState.EraseBool(CaptureKey);
            reel = (Reel)SessionState.GetInt(CaptureKey + ".Reel", 0);
            var (captureShots, outputName) = reel switch
            {
                Reel.Broadcast => (Broadcast, "BroadcastFrames"),
                Reel.Gameplay => (Gameplay, "GameplayFrames"),
                Reel.Motion => (Movement, "MovementFrames"),
                Reel.Shoulder => (Shoulder, "ShoulderFrames"),
                Reel.Dive => (Dive, "DiveFrames"),
                Reel.Keeper => (Keeper, "KeeperFrames"),
                Reel.ThrowIn => (ThrowIn, "ThrowInFrames"),
                Reel.Matchday => (Matchday, "MatchdayFrames"),
                Reel.NightMatchday => (Matchday, "FloodlightFrames"),
                Reel.Proof => (Proof, "ReviewFrames"),
                Reel.NightProof => (Proof, "NightReviewFrames"),
                Reel.Polish => (Polish, "PolishFrames"),
                Reel.CurrentComparison => (ComparisonStills ? ComparisonProof : Comparison, "CurrentComparisonFrames"),
                Reel.BlueHourComparison => (ComparisonStills ? ComparisonProof : Comparison, "BlueHourComparisonFrames"),
                Reel.DaylightPair => (new[] { new Shot(0,15.6f,2) }, "DaylightComparison"),
                _ => (Original, "Frames")
            };
            shots = captureShots;
            folder = Path.GetFullPath(Path.Combine("Builds", outputName));
            index = shotIndex = shotFrame = 0;
            Directory.CreateDirectory(folder);
            EditorApplication.update += RecordFrame;
        }
        if (change == PlayModeStateChange.ExitingPlayMode)
            Cleanup();
        if (change == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(ComparisonBatchKey,false))
        {
            SessionState.EraseBool(ComparisonBatchKey);
            int status = SessionState.GetInt(ComparisonBatchKey + ".Exit",1);
            EditorApplication.delayCall += () => EditorApplication.Exit(status);
        }
    }

    static void SelectCaptureReplay(MatchFeed feed)
    {
        if (DaylightPair)
        {
            feed.DisconnectLive();
            // (vexus-player's JavaScript engine is left out of the Stadium Viewer, UP14: the recording always)
            feed.UseRecordedSample = true;
            return;
        }
        // The fixed camera rails and cut times belong to the archived 2–1 match.
        // Only the match-speed passage follows the current bundled recording.
        var fixture = reel switch
        {
            Reel.Gameplay => null,
            Reel.CurrentComparison => null,
            Reel.BlueHourComparison => null,
            Reel.Keeper => "keeper-shot.json",
            Reel.ThrowIn => "defensive-throw.json",
            Reel.Dive => "keeper-parry.json",
            _ => "archived-match.json"
        };
        if (fixture == null)
        {
            feed.DisconnectLive();
            feed.UseRecordedSample = true;
            return;
        }
        string path = $"{FixturesPath}/{fixture}";
        var recording = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
        if (recording == null) throw new FileNotFoundException("Missing capture replay.",path);
        feed.SelectRecordingForCapture(recording);
    }

    static void RecordFrame()
    {
        try
        {
            if (director == null)
            {
                director = UnityEngine.Object.FindAnyObjectByType<MatchDirector>();
                if (director == null || director.MatchCamera == null)
                {
                    if (Application.isBatchMode && Comparing)
                        throw new InvalidOperationException("The match camera did not initialize.");
                    return;
                }
                director.ManualPlayback = true;
                if (Night) director.SetLook(MatchLook.Original);
                if (Comparing)
                {
                    director.SetBlueHour(reel == Reel.BlueHourComparison);
                    director.CaptureHud = true;
                    director.MatchCamera.enabled = false;
                }
                if (RecordAudio)
                {
                    int frames = 0;
                    foreach (var segment in shots) frames += segment.frames;
                    director.BeginAudioCapture(frames,Rate);
                }
                if (reel != Reel.BlueHourComparison && director.Presentation.IsNight != Night)
                    director.Presentation.SetNight(Night);
                warmupUpdates = 8;
                foreach (var athlete in director.GetComponentsInChildren<SkinnedMeshRenderer>())
                    athlete.forceMatrixRecalculationPerRender = true;
                SelectCaptureReplay(director.GetComponent<MatchFeed>());
                target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
                target.antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing);
                target.Create();
                readback = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                director.MatchCamera.targetTexture = target;
            }
            if (warmupUpdates-- > 0) return;
            var shot = shots[shotIndex];
            if (shotFrame == 0)
            {
                director.SkipShoulderContestsForCapture = reel == Reel.Shoulder && shotIndex == 0;
                director.Presentation.SetView(shot.view);
                if (DaylightPair)
                {
                    // Replay from kickoff. The local controller caps large time jumps.
                    for (int tick = 0; tick < Mathf.CeilToInt(shot.start*Rate); tick++)
                        director.ShowMoment(tick / (float)Rate, 1f / Rate);
                }
                else if (Warmup || (Comparing && (shotIndex == 0 || ComparisonStills)))
                {
                    // Prime positions, camera damping and event history before each edit.
                    // The images themselves always come from a single exact simulation time.
                    for (int step = Rate; step > 0; step--)
                        director.ShowMoment(Mathf.Max(0, shot.start - step / (float)Rate), 1f / Rate);
                }
            }
            if (DaylightPair && shotFrame == 1 && director.Presentation.Look != MatchLook.RealisticDaylight)
            {
                // Do not advance play, camera damping or the pose between exposures.
                director.SetLook(MatchLook.RealisticDaylight);
                warmupUpdates = 8;
                return;
            }
            if (!DaylightPair || shotFrame == 0)
                director.ShowMoment(shot.start + shotFrame / (float)Rate, 1f / Rate);
            if (reel == Reel.Keeper || reel == Reel.ThrowIn)
            {
                var camera = director.MatchCamera;
                bool keeper = reel == Reel.Keeper;
                var eye = keeper ? new Vector3(-42.5f,1.34f,-6.7f) : new Vector3(-28.5f,1.4f,-26.4f);
                var aim = keeper ? new Vector3(-48.5f,.81f,.83f) : new Vector3(-32.3f,1.08f,-33.7f);
                FixCamera(camera,eye,aim,keeper ? 22f : 26f);
            }
            if (reel == Reel.Shoulder)
                FixCamera(director.MatchCamera,new Vector3(-26.9f,1.55f,-16.9f),new Vector3(-19.8f,.90f,-12.9f),36f);
            if (reel == Reel.Dive)
                FixCamera(director.MatchCamera,new Vector3(-42.5f,1.6f,-5.8f),new Vector3(-48.89f,.86f,-1.17f),40f);
            if (Inspection) Photograph(shotIndex, director.MatchCamera);
            if (RecordAudio) director.CaptureAudioFrame(index,Rate);
            director.MatchCamera.Render();
            var active = RenderTexture.active;
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            readback.Apply(false, false);
            RenderTexture.active = active;
            if (DaylightPair)
                File.WriteAllBytes(Path.Combine(folder, index == 0 ? "original.png" : "realistic-daylight.png"), readback.EncodeToPNG());
            else
                File.WriteAllBytes(Path.Combine(folder, index.ToString("0000") + ".jpg"), readback.EncodeToJPG(93));
            index++;
            if (Comparing && index % 150 == 0) Debug.Log($"Captured {index} comparison frames.");
            if (++shotFrame == shot.frames) { shotFrame = 0; shotIndex++; }
            if (shotIndex == shots.Length)
            {
                if (RecordAudio) director.SaveAudioCapture(Path.Combine(folder,"Pitch.wav"));
                Debug.Log("Captured " + index + " frames in " + folder);
                if (Comparing) SessionState.SetInt(ComparisonBatchKey + ".Exit",0);
                Cleanup();
                EditorApplication.isPlaying = false;
            }
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            Cleanup();
            EditorApplication.isPlaying = false;
        }
    }

    static void Cleanup()
    {
        EditorApplication.update -= RecordFrame;
        if (director != null)
        {
            director.ManualPlayback = false;
            director.SkipShoulderContestsForCapture = false;
            if (director.MatchCamera != null)
            {
                director.MatchCamera.targetTexture = null;
                if (Comparing) director.MatchCamera.enabled = true;
            }
        }
        if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
        if (readback != null) UnityEngine.Object.Destroy(readback);
        director = null;
        target = null;
        readback = null;
    }
}
