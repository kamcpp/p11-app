using UnityEngine;

/// <summary>Shows the presented match positions on a fixed, overhead pitch.</summary>
internal static class MatchRadar
{
    // Give markers the same dark backing on grass and grandstand shadow.
    static readonly Color Panel = new Color(.06f, .075f, .135f, .94f);
    static readonly Color Line = new Color(.69f, .84f, .77f, .62f);
    // (the sides' colors, the teams' own: kam, 2026-12-20)
    static Color Home => Vexus.Viewer.World.TeamColors.Home;
    static Color Away => Vexus.Viewer.World.TeamColors.Away;
    static readonly Color Ink = new Color(.023f, .050f, .061f, .94f);
    // Darker team colors keep contrast against the white ball.
    static Color HomeRim => Color.Lerp(Home, Color.black, .55f);
    static Color AwayRim => Color.Lerp(Away, Color.black, .55f);
    static readonly Color Ball = new Color(1f, .98f, .86f);
    static readonly Color Referee = new Color(.02f, .02f, .02f);

    /// <summary>The mini pitch's width at scale 1: 198, 10% over the lab's 180 (kam: "make the mini-pitch 10% bigger").</summary>
    const float PitchWidth = 198f;

    static float ScaleOf(Rect safeArea) => Mathf.Min(1.45f, Mathf.Min(safeArea.width / 1600f, safeArea.height / 900f));

    /// <summary>The screen pixels under the mini pitch's panel: the app's scoreboard sits on the same line (kam:
    /// "make scoreboard and mini-pitch aligned from bottom").</summary>
    public static float BottomGap(Rect safeArea) => safeArea.yMin + 15f * ScaleOf(safeArea);

    internal static Rect Layout(Rect safeArea, float screenHeight, float length, float width, out float scale)
    {
        scale = ScaleOf(safeArea);
        float pitchWidth = PitchWidth * scale;
        float pitchHeight = pitchWidth * width / length;
        // The replay scrubber owns the lower left of the phone's safe area.
        float left = Phone.On ? safeArea.xMax - pitchWidth - 24f * scale : safeArea.center.x - pitchWidth * .5f;
        return new Rect(left,
            screenHeight - safeArea.yMin - 23f * scale - pitchHeight, pitchWidth, pitchHeight);
    }

    internal static Vector2 Project(Vector3 position, Rect pitch, float length, float width)
    {
        float x = Mathf.Clamp01(.5f + position.x / length);
        float y = Mathf.Clamp01(.5f - position.z / width);
        return new Vector2(pitch.x + pitch.width * x, pitch.y + pitch.height * y);
    }

    public static void Draw(MatchHudPainter paint, MatchFeed.Frame frame, Rect safeArea, float screenHeight,
        float length, float width)
    {
        Rect pitch = Layout(safeArea, screenHeight, length, width, out float scale);
        float padX = 11f * scale, padY = 8f * scale;
        var surround = new Rect(pitch.x - padX, pitch.y - padY, pitch.width + 2 * padX, pitch.height + 2 * padY);
        paint.Rounded(surround, 0f, Panel); // (square: no rounded corners in P11's UI)

        float meter = pitch.width / length;
        float stroke = Mathf.Max(.7f, scale);
        Vector2 center = pitch.center;
        paint.Stroke(pitch, stroke, Line);
        paint.Fill(new Rect(center.x - stroke * .5f, pitch.y, stroke, pitch.height), Line);
        paint.Circle(center, 9.15f * meter, Line, stroke);
        paint.Circle(center, .9f * scale, Line);
        for (int side = -1; side <= 1; side += 2)
        {
            float goalX = side < 0 ? pitch.xMin : pitch.xMax;
            Area(paint, goalX, center.y, side, 16.5f * meter, 40.32f * meter, stroke);
            Area(paint, goalX, center.y, side, 5.5f * meter, 18.32f * meter, stroke);
            Area(paint, goalX, center.y, -side, 2.2f * meter, 7.32f * meter, stroke);
        }

        // Keep the ends of the keeper bar visible around a carried ball.
        // Draw both bars first so they never cover another player's marker.
        foreach (var player in frame.players)
        {
            if (!player.keeper) continue;
            Vector2 point = Project(player.position, pitch, length, width);
            var bar = new Rect(point.x - 6.5f * scale, point.y - 1.75f * scale, 13f * scale, 3.5f * scale);
            paint.Fill(new Rect(bar.x - stroke, bar.y - stroke,
                bar.width + 2 * stroke, bar.height + 2 * stroke), Ink);
            paint.Fill(bar, player.team == 0 ? Home : Away);
        }

        int carrierTeam = -1;
        foreach (var player in frame.players)
        {
            if (player.radarControl && !player.keeper) carrierTeam = player.team;
            Vector2 point = Project(player.position, pitch, length, width);
            bool home = player.team == 0;
            Marker(paint, point, home ? Home : Away, (home ? 6.5f : 6f) * scale,
                (home ? 3.25f : 1.1f) * scale, stroke);
        }
        // (kam, 2026-12-03, the 2D mini pitch: "show all referees in the mini pitch"; 2026-12-09:
        // "the refees are not drawn on the mini-pitch"): the referee, both assistants and the
        // fourth official, black as in 2D, ringed light so they read on this darker grass; one
        // beyond the lines on the edge nearest it (Project clamps); coaches are not drawn
        if (frame.figures != null)
            foreach (var figure in frame.figures)
                if (Official(figure.kind))
                {
                    Vector2 point = Project(figure.position, pitch, length, width);
                    paint.Circle(point, 2.6f * scale + stroke, Line);
                    paint.Circle(point, 2.6f * scale, Referee);
                }
        // Roster order can hide the carrier under a challenger. Reuse the
        // ball outline so neither player loses space to a larger marker.
        Vector2 ball = Project(frame.ball, pitch, length, width);
        Color rim = Ink;
        float radius = 2.35f * scale;
        if (carrierTeam >= 0)
        {
            foreach (var player in frame.players)
            {
                if (player.team == carrierTeam) continue;
                Vector2 offset = Project(player.position, pitch, length, width) - ball;
                float reach = radius + 2f * stroke + (player.team == 0 ? 3.25f : 3f) * scale;
                if (offset.sqrMagnitude > reach * reach) continue;
                rim = carrierTeam == 0 ? HomeRim : AwayRim;
                break;
            }
        }
        paint.Circle(ball, radius + stroke, rim);
        paint.Circle(ball, radius, Ball);
    }

    static bool Official(string kind) =>
        kind == "referee" || kind == "assistant_referee" || kind == "fourth_official";

    static void Area(MatchHudPainter paint, float line, float middle, int side, float depth, float width, float stroke)
    {
        float x = side < 0 ? line : line - depth;
        paint.Stroke(new Rect(x, middle - width * .5f, depth, width), stroke, Line);
    }

    static void Marker(MatchHudPainter paint, Vector2 point, Color tint, float size, float radius, float outline)
    {
        if (Mathf.Abs(size * .5f - radius) < .001f)
        {
            paint.Circle(point, radius + outline, Ink);
            paint.Circle(point, radius, tint);
            return;
        }
        paint.Rounded(Centered(point, size + 2 * outline), radius + outline, Ink);
        paint.Rounded(Centered(point, size), radius, tint);
    }

    static Rect Centered(Vector2 point, float size) =>
        new Rect(point.x - size * .5f, point.y - size * .5f, size, size);
}
