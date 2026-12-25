using System;
using System.Runtime.InteropServices;
using UnityEngine;
using Vexus.Viewer.World;

/// <summary>Where the viewer reads this platform and with whose credential (v6 Phase 3, UP23):
/// on macOS the launch's `-vexusUrl` and `-vexusToken`; in a web build the page's own origin and
/// the token the page posts (kam, 2026-12-09: "postMessage"), received by this bridge, a
/// GameObject named <see cref="ObjectName"/>. A posted credential naming an Instance opens it.</summary>
public sealed class VexusCredential : MonoBehaviour
{
    public const string ObjectName = "VexusCredential";
    public static string ApiUrl { get; private set; }
    public static string Token { get; private set; }
    public static bool Has => !string.IsNullOrEmpty(ApiUrl) && !string.IsNullOrEmpty(Token);
    /// <summary>Whether the viewer draws its own score strip and captions (kam, 2026-12-09: shown
    /// or hidden so it does not clash with the page's): the launch's `-vexusHud off`, or the
    /// page's message; null leaves it as the viewer has it.</summary>
    public static bool? Hud { get; private set; }
    /// <summary>Each part on its own (kam, 2026-12-09: "also for the referee decision, and mini
    /// pitch"): the score strip, the referee's decisions, the mini pitch; true when not said.</summary>
    public static bool Scoreboard { get; private set; } = true;
    public static bool Decisions { get; private set; } = true;
    public static bool Radar { get; private set; } = true;
    /// <summary>The players' stamina bars over their heads (kam, 2026-12-09).</summary>
    public static bool Stamina { get; private set; } = true;
    /// <summary>The ball's height for the eye (UP28: "Bounded, with a switch").</summary>
    public static bool BallHeight { get; private set; } = true;
    /// <summary>The page's say on the sound (`sound`: true on, false muted); null leaves it to the
    /// watcher's button.</summary>
    public static bool? Sound { get; private set; }
    /// <summary>Whether the sound button shows (kam, 2026-12-09: "the icon can be shown or hidden",
    /// "with a flag"): the page's `soundButton`, `-vexusSoundButton off`.</summary>
    public static bool SoundButton { get; private set; } = true;
    /// <summary>Whether the ad spots can be clicked (kam, 2026-12-09: "make this also a flag,
    /// clickable-ad-spots"): the page's `clickableAdSpots`, `-vexusClickableAdSpots off`.</summary>
    public static bool ClickableAdSpots { get; private set; } = true;
    /// <summary>Each player's side and number beside it (kam, 2026-12-12: "show the A7 or B3 next
    /// to the player in both views, in drill mode only"): the page's `labels`, true for a drill;
    /// `-vexusLabels on`; false when not said.</summary>
    public static bool Labels { get; private set; }
    /// <summary>The page's Settings tab, applied to the 3D view as to the 2D one (kam, 2026-12-17: "the
    /// settings tab is both applied to 2d and 3d"): the words said as clouds (`clouds`, shown unless the page
    /// hides them), each player's name (`names`), its number (`numbers`) and a circle at its feet in its
    /// side's colour (`circles`); the stamina bars are `stamina`, above.</summary>
    public static bool Clouds { get; private set; } = true;
    public static bool Names { get; private set; }
    public static bool Numbers { get; private set; }
    public static bool Circles { get; private set; }
    /// <summary>The Actor ringed at its feet on the pitch (kam, 2026-12-12: "i meant on the pitch
    /// itself"): the page's `ringed`, the held drill's inspected Actor; null for none.</summary>
    public static string Ringed { get; private set; }
    /// <summary>The World's version the page shows while its drill is held (a tick stepped back
    /// to), drawn instead of the live World; null for the live World.</summary>
    public static long? Shown { get; private set; }
    /// <summary>Whether the pointer is over the build's page (its tooltip hidden once it leaves:
    /// the build keeps the pointer's last place); the page's bridge says, true elsewhere.</summary>
    public static bool PointerInside { get; private set; } = true;

    MatchFeed feed;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void VexusListenForCredential(string objectName, string method);
    [DllImport("__Internal")] static extern void VexusTellPage(string json);

    long toldVersion = -1;
    float toldAt;
    /// <summary>Where its replay plays, told to the page as it moves on, at most four times a
    /// second (kam, 2026-12-09: "the clock on the scoreboard is not showing replay time in web 3d
    /// viewer"): `{type: "vexus-stadium-at", version}`; the page's replay follows it.</summary>
    void Update()
    {
        if (feed == null || !feed.IsReplay) return;
        long version = feed.ReplayAtVersion;
        if (version <= 0 || version == toldVersion || Time.unscaledTime - toldAt < .25f) return;
        toldVersion = version;
        toldAt = Time.unscaledTime;
        VexusTellPage("{\"type\":\"vexus-stadium-at\",\"version\":" + version + "}");
    }
#endif

    /// <summary>Reads the launch's credential and, in a web build, starts listening for the
    /// page's; the feed opens an Instance the page names.</summary>
    public static void Start(MatchFeed feed)
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-vexusUrl") ApiUrl = args[i + 1];
            if (args[i] == "-vexusToken") Token = args[i + 1];
            if (args[i] == "-vexusHud") Hud = args[i + 1] != "off";
            if (args[i] == "-vexusScoreboard") Scoreboard = args[i + 1] != "off";
            if (args[i] == "-vexusDecisions") Decisions = args[i + 1] != "off";
            if (args[i] == "-vexusRadar") Radar = args[i + 1] != "off";
            if (args[i] == "-vexusStamina") Stamina = args[i + 1] != "off";
            if (args[i] == "-vexusBallHeight") BallHeight = args[i + 1] != "off";
            if (args[i] == "-vexusSoundButton") SoundButton = args[i + 1] != "off";
            if (args[i] == "-vexusClickableAdSpots") ClickableAdSpots = args[i + 1] != "off";
            if (args[i] == "-vexusLabels") Labels = args[i + 1] == "on";
        }
#if UNITY_WEBGL && !UNITY_EDITOR
        ApiUrl = new Uri(Application.absoluteURL).GetLeftPart(UriPartial.Authority);
        var go = GameObject.Find(ObjectName) ?? new GameObject(ObjectName);
        DontDestroyOnLoad(go);
        var bridge = go.GetComponent<VexusCredential>() ?? go.AddComponent<VexusCredential>();
        bridge.feed = feed;
        VexusListenForCredential(ObjectName, nameof(OnCredential));
#endif
    }

    /// <summary>The page's message (`PageCredential`): its token kept; its Instance, if it names
    /// one, opened.</summary>
    public void OnCredential(string json)
    {
        var hud = PageCredential.HudOf(json);
        if (hud.HasValue) { Hud = hud; Scoreboard = Decisions = Radar = Stamina = hud.Value; }
        Stamina = PageCredential.Option(json, "stamina") ?? Stamina;
        BallHeight = PageCredential.Option(json, "ballHeight") ?? BallHeight;
        Sound = PageCredential.Option(json, "sound") ?? Sound;
        SoundButton = PageCredential.Option(json, "soundButton") ?? SoundButton;
        ClickableAdSpots = PageCredential.Option(json, "clickableAdSpots") ?? ClickableAdSpots;
        Scoreboard = PageCredential.Option(json, "scoreboard") ?? Scoreboard;
        Decisions = PageCredential.Option(json, "decisions") ?? Decisions;
        Radar = PageCredential.Option(json, "radar") ?? Radar;
        Labels = PageCredential.LabelsOf(json, Labels);
        Clouds = PageCredential.Option(json, "clouds") ?? Clouds;
        Names = PageCredential.Option(json, "names") ?? Names;
        Numbers = PageCredential.Option(json, "numbers") ?? Numbers;
        Circles = PageCredential.Option(json, "circles") ?? Circles;
        Ringed = PageCredential.RingedOf(json, Ringed);
        Shown = PageCredential.ShownOf(json, Shown);
        var c = PageCredential.Parse(json);
        if (c == null) return;
        Token = c.Token;
        if (c.Instance != null && feed != null) feed.OpenInstance(c.Instance, c.Replay);
    }

    /// <summary>The page's bridge: the pointer came over the build's page (`in`) or left it.</summary>
    public void OnPointerOver(string where) => PointerInside = where == "in";
}
