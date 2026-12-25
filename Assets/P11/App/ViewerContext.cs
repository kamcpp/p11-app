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
    public static bool Stamina = true;
    public static bool BallHeight = true;
    public static bool? Sound;
    public static bool SoundButton = true;
    public static bool ClickableAdSpots = true;
    public static bool Labels;
    public static bool Clouds = true;
    public static bool Names;
    public static bool Numbers = true;
    public static bool Circles;
    /// <summary>The Player ringed, by its id, or null.</summary>
    public static string Ringed;
    /// <summary>A tick held to show (none in the app: the replay's own controls move it).</summary>
    public static long? Shown;
    public static bool PointerInside = true;
}
