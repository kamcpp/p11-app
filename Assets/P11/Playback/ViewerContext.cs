// What the Stadium Viewer works with in the p11-app (step 1.6.4): the session and P11's APIs from the protocol
// layer, and the viewer's settings (kam: Stamina and numbers shown, names not, by default). In the earlier
// lab a web page posted these; in the app the app sets them.
using P11.Protocol;

public static class ViewerContext
{
    /// <summary>The signed-in session, its server, and the live API and ads (set by the app on signing in).</summary>
    public static ISessionApi Session;
    public static ILiveApi Live;
    public static IAdsApi Ads;

    public static string ApiUrl => Session?.Server;
    public static string Token => Session?.AccessToken;
    public static bool Has => !string.IsNullOrEmpty(Token);

    /// <summary>The viewer's settings, the web viewer's alike (ADR-0294).</summary>
    public static bool? Hud;
    public static bool Scoreboard = true;
    public static bool Decisions = true;
    public static bool Radar = true;
    /// <summary>The Match's Players all built and at their places: until then "Loading the Match…" (P11 todo 2.31).</summary>
    public static bool BodiesStand;
    /// <summary>The Player inspected, by id (P11 ADR-0343): its card and sight cone shown; null none.</summary>
    public static string Inspected;
    public static bool Stamina = true;
    /// <summary>Each Player's Condition bar, blue under its Stamina bar (P11 ADR-0318), shown by default.</summary>
    public static bool Condition = true;
    public static bool BallHeight = true;
    public static bool? Sound;
    /// <summary>The lab's speaker button off: the sound is a setting in the app (kam: "remove the audio button and make it
    /// a settings").</summary>
    public static bool SoundButton = false;
    public static bool ClickableAdSpots = true;
    public static bool Labels;
    public static bool Clouds = false;
    public static bool Names;
    public static bool Numbers = true;

    /// <summary>The app's scoreboard shown, and see-through (kam: "make the scorboard transparent, and also hide it").</summary>
    public static bool BoardShown = true;
    public static bool BoardClear = true;
    /// <summary>A circle on the grass under each Player in its side's color (P11 ADR-0342), off by default (kam: "the
    /// circles are off by default").</summary>
    public static bool Circles;
    /// <summary>The Player ringed, by its id, or null.</summary>
    public static string Ringed;
    /// <summary>A tick held to show (none in the app: the replay's own controls move it).</summary>
    public static long? Shown;
    public static bool PointerInside = true;

    /// <summary>The camera chosen (0 broadcast, 1 pitch-side, 2 high corner, 3 goal line, 4 a Player's lens), the
    /// Director cutting between them, and the look ("daylight", as the stadium starts, "original", "blue-hour",
    /// "night"): P11 ADR-0341.</summary>
    public static int CameraView;
    public static bool Director;
    public static string Look = "daylight";

    /// <summary>Whether a text box of the app has the keyboard (set by the app): then the viewer's keys are its.</summary>
    public static System.Func<bool> Typing;

    /// <summary>The viewer's keys free: no text box of the app has the keyboard (the lab's camera keys once moved the
    /// camera while a box was typed in).</summary>
    public static bool KeysFree => !(Typing?.Invoke() ?? false);

    /// <summary>Whether one of the app's controls (a button, the settings, the scoreboard, the viewer's bar) is
    /// under a screen point; set by the app.</summary>
    public static System.Func<UnityEngine.Vector2, bool> OverApp;

    /// <summary>The pointer on the stadium itself, not on the app's controls: only then do the stadium and its ads
    /// take it (kam: "when clicking the items, the click must not be passed to the scene below and to ads").</summary>
    public static bool PointerFree =>
        PointerInside && !(OverApp?.Invoke(UnityEngine.Input.mousePosition) ?? false);
}
