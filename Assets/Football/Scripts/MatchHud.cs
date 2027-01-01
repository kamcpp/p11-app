using UnityEngine;

/// <summary>Broadcast score, period summary, and pitch radar shared by playback and capture.</summary>
/// <summary>A Player's bars over its head: its place on the screen (0 to 1 from the top left), its Stamina and Condition
/// (each -1 when not shown, P11 ADR-0318) and how large to draw them, larger the nearer the camera (kam: "the bars must
/// also get bigger when zooming so we can read the values").</summary>
public struct BarMark
{
    public Vector2 at;
    public float stamina, condition, size;
}

/// <summary>The stack over a Player's head (kam: "when one bar is hidden, all of the remaining things above it (names,
/// other bars, objects) must bedrawn lower to fill its space"): its lowest bar's frame bottom 9 px (at its scale) under
/// the head's mark, each bar 8 px above the one under it, the Condition bar lowest; the label on the topmost shown,
/// the cloud on the label.</summary>
public static class BarStack
{
    const float Base = 9f, Pitch = 8f, Frame = 7f;

    /// <summary>The HUD's scale for the screen's safe area.</summary>
    public static float Scale(Rect safe) => Mathf.Min(1.8f, Mathf.Min(safe.width / 1440f, safe.height / 810f));

    /// <summary>How large a Player's bars draw at this distance from the camera: as drawn at 40 m, larger nearer, from
    /// 0.7 to 3 times (kam: "the bars must also get bigger when zooming").</summary>
    public static float Size(Camera cam, Vector3 at) =>
        Mathf.Clamp(40f / Mathf.Max(1f, Vector3.Distance(cam.transform.position, at)), .7f, 3f);

    /// <summary>A Player's bars' drawing scale: the HUD's by the camera's distance, never below 1, where a bar is 7 px tall
    /// and its percentage (at least 7 px) fits beside it; seen on screen cut to "10" and "1" when smaller.</summary>
    public static float Final(float hudScale, float size) => Mathf.Max(1f, hudScale * size);

    /// <summary>The bottom of the k-th bar from below (0 the lowest), pixels down the screen.</summary>
    public static float Bottom(float mark, int k, float s) => mark + (Base - Pitch * k) * s;

    /// <summary>The top of a stack of n bars: where what stands over them begins.</summary>
    public static float Top(float mark, int n, float s) => n > 0 ? mark + (Base - Frame - Pitch * (n - 1)) * s : mark + Base * s;
}

internal sealed class MatchHud
{
    static readonly Color Panel = new Color(.025f, .052f, .080f, .95f);
    static readonly Color SummaryBackground = new Color(.010f, .025f, .045f, .98f);
    static readonly Color SummaryRow = new Color(.027f, .050f, .074f);
    static readonly Color SummaryDivider = new Color(.055f, .090f, .115f);
    static readonly Color Ivory = new Color(.93f, .95f, .90f);
    static readonly Color Muted = new Color(.67f, .75f, .76f);
    // (the sides' colors, the teams' own: kam, 2026-12-20; the viewer's own until a match names them)
    static Color Home => Vexus.Viewer.World.TeamColors.Home;
    static Color Away => Vexus.Viewer.World.TeamColors.Away;
    static readonly Color Gold = new Color(.91f, .72f, .32f);
    static readonly Color Divider = new Color(.30f, .40f, .44f, .55f);
    readonly MatchHudPainter paint = new MatchHudPainter();

    public void Show(RenderTexture target, MatchFeed.Frame frame, string state, float pitchLength, float pitchWidth,
        bool showRadar, bool showScore = true, bool showDecisions = true,
        System.Collections.Generic.List<BarMark> staminaBars = null)
    {
        int width = target != null ? target.width : Screen.width;
        int height = target != null ? target.height : Screen.height;
        Rect safe = target != null ? new Rect(0, 0, width, height) : Screen.safeArea;
        float scale = BarStack.Scale(safe);
        if (scale <= 0f || !paint.Begin(target, width, height)) return;
        try
        {
            bool isFinal = frame.periodEnd.kind == MatchFeed.PeriodEndKind.FullTime;
            bool isBreak = frame.periodEnd.kind == MatchFeed.PeriodEndKind.HalfTime && frame.restart.wait > 1.2f;
            // (each part shown or hidden by the page hosting the web build: kam, 2026-12-09, "the
            // scorboard ... can be shown or hidden", "also for the referee decision, and mini pitch")
            // each player's stamina over its head (kam, 2026-12-09: "show the stamina bar on top
            // of their head ... very similar to PES or FIFA"): x, y the head's place on the screen
            // (0 to 1 from the top left), z its stamina
            if (staminaBars != null && !isFinal && !isBreak)
                foreach (var b in staminaBars)
                {
                    // larger the nearer the camera, so a zoomed-in Player's values can be read (kam)
                    float s = BarStack.Final(scale, b.size), cx = b.at.x * width, mark = b.at.y * height;
                    // its Condition lowest, a purple bar under the Stamina bar (P11 ADR-0318); a hidden bar's place
                    // filled by the one over it (kam)
                    int k = 0;
                    if (b.condition >= 0f) ConditionBar(cx, BarStack.Bottom(mark, k++, s), b.condition, s);
                    if (b.stamina >= 0f) StaminaBar(cx, BarStack.Bottom(mark, k, s), b.stamina, s);
                }
            if (isFinal || isBreak)
            {
                if (showScore) Summary(frame, safe.center.x, height - safe.center.y, scale, isFinal);
            }
            else
            {
                if (showRadar) MatchRadar.Draw(paint, frame, safe, height, pitchLength, pitchWidth);
                float top = height - safe.yMax;
                float inset = showScore ? 28f * scale : Phone.On ? 56f * Phone.PixelsPerPoint : 120f * scale;
                Score(frame, state, safe.xMin + 32f * scale, top + inset, scale, showScore, showDecisions);
                float right = safe.xMax - 32f * scale;
                if (Phone.On && showRadar)
                    right = MatchRadar.Layout(safe, height, pitchLength, pitchWidth, out float radarScale).x - 26f * radarScale;
                float ownerScale = Phone.On ? Mathf.Min(.76f * Phone.PixelsPerPoint, safe.width / 880f) : scale;
                float limit = Phone.On ? safe.width * .25f : safe.width * .36f;
                OwnerCard(frame, right, height - MatchRadar.BottomGap(safe), ownerScale, limit);
                // The app scoreboard carries its own state. Keep the tag when the board is hidden.
                if (!showScore && state != null && !ViewerContext.BoardShown)
                {
                    if (Phone.On)
                        Tag(safe.xMin + 56f * Phone.PixelsPerPoint, top + 12f * Phone.PixelsPerPoint,
                            Phone.PixelsPerPoint, state.EndsWith("PAUSED") ? "● PAUSED" : state, Muted);
                    else
                        Tag(safe.xMin + 32f * scale, height - MatchRadar.BottomGap(safe) - 26f * scale, scale, state, Muted);
                }
            }
        }
        finally
        {
            paint.End();
        }
    }

    internal void PreparePercentages() => paint.PreparePercentages();
    public void Dispose() => paint.Dispose();

    void StaminaBar(float cx, float bottom, float stamina, float scale)
    {
        var (r, g, b) = Vexus.Viewer.World.ViewerLabels.StaminaColor(stamina);
        Bar(cx, bottom, stamina, new Color(r, g, b, .95f), scale);
    }

    /// <summary>A bar whose frame's bottom is at `bottom`, its value as a percentage on its right.</summary>
    void Bar(float cx, float bottom, float value, Color color, float scale)
    {
        // (30 % narrower than first drawn: kam, 2026-12-09, "reduce the bar width by 30%")
        float w = 24f * scale, h = 5f * scale;
        var frame = new Rect(cx - w / 2f - scale, bottom - h - 2f * scale, w + 2f * scale, h + 2f * scale);
        paint.Fill(frame, new Color(0f, 0f, 0f, .62f));
        paint.Fill(new Rect(cx - w / 2f, bottom - h - scale, w * Mathf.Clamp01(value), h), color);
        Percent(frame, value, scale);
    }

    /// <summary>A bar's value as a percentage on its right, as tall as its frame (kam: "show a small percentage on the
    /// right of side of the bar like 47%, the hgith must be the same heihgt as the bar it self").</summary>
    void Percent(Rect bar, float value, float scale)
    {
        string text = $"{Mathf.RoundToInt(Mathf.Clamp01(value) * 100f)}%";
        paint.Fill(new Rect(bar.xMax, bar.y, 22f * scale, bar.height), new Color(0f, 0f, 0f, .62f));
        paint.Text(new Rect(bar.xMax + scale, bar.y, 21f * scale, bar.height), text, bar.height, Color.white, TextAnchor.MiddleLeft);
    }

    /// <summary>A Condition bar's color (kam: "show it in purple, and when it is drained it becomes redder"): purple full,
    /// red empty.</summary>
    static Color ConditionColor(float condition) =>
        Color.Lerp(new Color(.86f, .12f, .14f, .95f), new Color(.62f, .25f, .95f, .95f), Mathf.Clamp01(condition));

    /// <summary>A Player's Condition bar (P11 ADR-0318; kam: "another bar shown under the stamina bar", purple):
    /// the Stamina bar's size, just under it.</summary>
    void ConditionBar(float cx, float bottom, float condition, float scale) =>
        Bar(cx, bottom, condition, ConditionColor(condition), scale);

    string lastOwner;

    /// <summary>Whoever had the ball last (`possession`, the World's `rules.ball_owner`), kept while
    /// the ball is loose: number, name, club color and stamina.</summary>
    /// <summary>The card of the ball's last owner, its bottom right corner at (right, bottom).</summary>
    void OwnerCard(MatchFeed.Frame frame, float right, float bottom, float scale, float limit)
    {
        MatchFeed.PlayerPose? owner = null;
        foreach (var p in frame.players) if (p.possession) { owner = p; break; }
        if (owner.HasValue) lastOwner = owner.Value.id;
        else if (lastOwner != null)
            foreach (var p in frame.players) if (p.id == lastOwner) { owner = p; break; }
        if (!owner.HasValue) return;
        var o = owner.Value;
        string club = ShortName(o.team == 0 ? frame.homeName : frame.awayName);
        string name = string.IsNullOrWhiteSpace(o.name) ? "" : o.name.Trim();
        float w = Mathf.Max(220f, 70f + 9.5f * Mathf.Max(name.Length + 4, club.Length + 6)) * scale, h = 56f * scale;
        w = Mathf.Min(limit, w);
        float x = right - w, y = bottom - h;
        var card = new Rect(x, y, w, h);
        paint.Rounded(card, 0f, new Color(.06f,.075f,.135f,.98f)); // (square: no rounded corners in P11's UI)
        paint.Fill(new Rect(x + 5f * scale, y + 8f * scale, 3f * scale, h - 16f * scale), o.team == 0 ? Home : Away);
        var number = new Rect(x + 14f * scale, y, 40f * scale, h);
        paint.Text(number, o.number > 0 ? o.number.ToString() : "", 24f * scale, MatchStyle.Readable(o.team == 0 ? Home : Away));
        paint.Text(new Rect(x + 58f * scale, y + 6f * scale, w - 66f * scale, 24f * scale), name, 16f * scale, Ivory, TextAnchor.MiddleLeft);
        paint.Text(new Rect(x + 58f * scale, y + 29f * scale, w - 130f * scale, 20f * scale), club, 12f * scale, Muted, TextAnchor.MiddleLeft);
        // its stamina, the bars' colors
        float bw = 56f * scale, bh = 5f * scale, bx = card.xMax - bw - 12f * scale, by = y + 37f * scale;
        paint.Fill(new Rect(bx - scale, by - scale, bw + 2f * scale, bh + 2f * scale), new Color(0f, 0f, 0f, .62f));
        var (r, g, b) = Vexus.Viewer.World.ViewerLabels.StaminaColor(o.stamina);
        paint.Fill(new Rect(bx, by, bw * Mathf.Clamp01(o.stamina), bh), new Color(r, g, b, .95f));
    }

    float Score(MatchFeed.Frame frame, string state, float x, float y, float scale, bool showScore = true, bool showDecisions = true)
    {
        string home = ShortName(frame.homeName), away = ShortName(frame.awayName);
        string score = $"{frame.homeScore}–{frame.awayScore}";
        int second = Mathf.Max(0, Mathf.FloorToInt(frame.clockSeconds));
        string time = $"{second / 60:00}:{second % 60:00}";
        var homeCrest=TeamCrest(frame.homeName);
        var awayCrest=TeamCrest(frame.awayName);
        float start = x;
        // (room either side of a team's name: kam, 2026-12-09, "add some spaces around the team
        // names in the scoreboard")
        const float nameRoom = 28f;
        float homeWidth = Mathf.Max(80f, 29f + nameRoom + 11f * home.Length + (homeCrest ? 16f : 0f)) * scale;
        float awayWidth = Mathf.Max(80f, 29f + nameRoom + 11f * away.Length + (awayCrest ? 16f : 0f)) * scale;
        float scoreWidth = Mathf.Max(62f, 16f + 11f * score.Length) * scale;
        float timeWidth = 70f * scale;
        const float height = 38f;
        if (showScore)
        {
            Rect strip = new Rect(x, y, homeWidth + scoreWidth + awayWidth + timeWidth, height * scale);
            paint.Rounded(strip, 5f * scale, Panel);
            var homeCell = new Rect(x, y, homeWidth, strip.height);
            TeamCell(homeCell,home,homeCrest,Home,false,scale);
            x += homeWidth;
            var scoreCell = new Rect(x, y, scoreWidth, strip.height);
            paint.Fill(scoreCell, Ivory);
            paint.Text(scoreCell, score, 19f * scale, Panel);
            x += scoreWidth;
            var awayCell = new Rect(x, y, awayWidth, strip.height);
            TeamCell(awayCell,away,awayCrest,Away,true,scale);
            x += awayWidth;
            paint.Fill(new Rect(x, y + 7f * scale, scale, 22f * scale), Divider);
            paint.Text(new Rect(x, y, timeWidth, strip.height), time, 17f * scale, Ivory);
        }
        if (showScore) y += 45f * scale;
        var restart = frame.restart;
        string decision = showDecisions && restart.Active ? MatchStoppage.Caption(restart) : null;
        if (decision != null)
        {
            int team = restart.cause == MatchFeed.RestartCause.Goal ? 1 - restart.team : restart.team;
            string caption = $"{decision}  ·  {(team == 0 ? home : away)}";
            if (restart.cause == MatchFeed.RestartCause.Goal && frame.goalScorer > 0 &&
                frame.goalScorer <= frame.players.Length)
            {
                var scorer = frame.players[frame.goalScorer - 1];
                string name = string.IsNullOrWhiteSpace(scorer.name) ? "" : $"  {scorer.name}";
                caption = $"GOAL  ·  {(scorer.team == 0 ? home : away)} #{scorer.number}{name}{(scorer.team == team ? "" : "  (OWN GOAL)")}";
            }
            Tag(start, y, scale, caption, Gold);
            y += 31f * scale;
        }
        if (state != null && showScore) { Tag(start, y, scale, state, Muted); y += 33f * scale; }
        return y;
    }

    void TeamCell(Rect cell,string label,Texture2D crest,Color color,bool right,float scale)
    {
        float accent=right ? cell.xMax-8f*scale : cell.x+5f*scale;
        paint.Fill(new Rect(accent,cell.y+8f*scale,3f*scale,22f*scale),color);
        if (crest)
        {
            float extent=28f*scale, padding=12f*scale;
            float left=right ? cell.xMax-padding-extent : cell.x+padding;
            paint.Image(new Rect(left,cell.center.y-extent*.5f,extent,extent),crest);
            if (!right) cell.xMin+=32f*scale;
            else cell.xMax-=32f*scale;
        }
        paint.Text(cell,label,17f*scale,Ivory);
    }

    public const string Replay = "● REPLAY";

    static float TagWidth(string label) => 24f + label.Length * 8.5f;

    /// <summary>The state tag's right edge, pixels from the safe area's left: a phone's scoreboard stands after it.</summary>
    public static float TagRight(Rect safe, string label) => (32f + TagWidth(label)) * BarStack.Scale(safe);

    void Tag(float x, float y, float scale, string label, Color accent)
    {
        Rect tag = new Rect(x, y, TagWidth(label) * scale, 26f * scale);
        paint.Rounded(tag, 0f, Panel); // (square: no rounded corners in P11's UI)
        paint.Fill(new Rect(x + 5f * scale, y + 5f * scale, 2f * scale, 16f * scale), accent);
        paint.Text(tag, label, 13f * scale, Ivory);
    }

    void Summary(MatchFeed.Frame frame, float center, float middle, float scale, bool isFinal)
    {
        const float width = 810f, rowsStart = 151f, rowHeight = 38f;
        var stats = frame.stats;
        int rows = !stats.available ? 0 : stats.hasDetailedStats ? 8 : 3;
        float height = rowsStart + (rows == 0 ? 58f : rows * rowHeight) + 20f;
        var box = new Rect(center - width * scale * .5f, middle - (height * .5f + 32f) * scale,
            width * scale, height * scale);
        paint.Rounded(new Rect(box.x, box.y + 7f * scale, box.width, box.height), 14f * scale,
            new Color(0f, 0f, 0f, .32f));
        paint.Rounded(box, 14f * scale, SummaryBackground);
        Rect Cell(float x, float y, float w, float h) =>
            new Rect(box.x + x * scale, box.y + y * scale, w * scale, h * scale);

        paint.Text(Cell(0f, 14f, width, 27f), isFinal ? "FULL TIME" : "HALF TIME", 20f * scale, Gold);
        paint.Fill(Cell(33f, 60f, 4f, 34f), Home);
        paint.Fill(Cell(width - 37f, 60f, 4f, 34f), Away);
        var homeCrest=TeamCrest(frame.homeName);
        var awayCrest=TeamCrest(frame.awayName);
        paint.Image(Cell(47f,55f,44f,44f),homeCrest);
        paint.Image(Cell(width-91f,55f,44f,44f),awayCrest);
        paint.Text(Cell(homeCrest ? 98f : 47f, 51f, homeCrest ? 195f : 246f, 52f),
            TeamName(frame.homeName),24f*scale,Ivory,TextAnchor.MiddleLeft);
        paint.Text(Cell(width-293f,51f,awayCrest ? 195f : 246f,52f),
            TeamName(frame.awayName),24f*scale,Ivory,TextAnchor.MiddleRight);
        paint.Text(Cell(296f, 37f, 218f, 76f), $"{frame.homeScore}–{frame.awayScore}", 58f * scale, Ivory);
        paint.Fill(Cell(33f, 116f, width - 66f, Mathf.Max(1f, 1f / scale)), SummaryDivider);
        paint.Text(Cell(33f, 119f, width - 66f, 29f), isFinal ? "MATCH STATS" : "FIRST-HALF STATS",
            15f * scale, Muted);

        if (!stats.available)
        {
            paint.Text(Cell(33f, rowsStart, width - 66f, 58f), "Statistics unavailable",
                19f * scale, Muted, style: FontStyle.Normal);
            return;
        }

        int index = 0;
        void Row(string name, string home, string away, int homeValue, int awayValue)
        {
            StatRow(Cell(33f, rowsStart + index * rowHeight, width - 66f, rowHeight), scale,
                name, home, away, homeValue, awayValue, (index & 1) == 0);
            index++;
        }
        void Count(string name, int home, int away) => Row(name, home.ToString(), away.ToString(), home, away);

        int possession = stats.homePossessionTicks + stats.awayPossessionTicks;
        int homeShare = possession > 0 ? Mathf.RoundToInt(100f * stats.homePossessionTicks / possession) : 0;
        string homePct = possession > 0 ? $"{homeShare}%" : "–";
        string awayPct = possession > 0 ? $"{100 - homeShare}%" : "–";
        Row("Possession", homePct, awayPct, stats.homePossessionTicks, stats.awayPossessionTicks);
        Count("Shots", stats.homeShots, stats.awayShots);
        if (!stats.hasDetailedStats)
        {
            Count("Pass attempts", stats.homePassAttempts, stats.awayPassAttempts);
            return;
        }

        Count("Shots on target", stats.homeShotsOnTarget, stats.awayShotsOnTarget);
        Row("Passes completed / attempted", $"{stats.homeCompletedPasses}/{stats.homePassAttempts}",
            $"{stats.awayCompletedPasses}/{stats.awayPassAttempts}", stats.homeCompletedPasses, stats.awayCompletedPasses);
        Count("Saves", stats.homeSaves, stats.awaySaves);
        Count("Tackles won", stats.homeTacklesWon, stats.awayTacklesWon);
        Count("Corners", stats.homeCorners, stats.awayCorners);
        Count("Fouls", stats.homeFouls, stats.awayFouls);
    }

    void StatRow(Rect row, float scale, string name, string home, string away, int homeValue, int awayValue, bool shade)
    {
        if (shade) paint.Fill(row, SummaryRow);
        float inset = 13f * scale, valueWidth = 108f * scale;
        paint.Text(new Rect(row.x + inset, row.y, valueWidth, row.height), home, 21f * scale, Ivory, TextAnchor.MiddleLeft);
        paint.Text(new Rect(row.xMax - inset - valueWidth, row.y, valueWidth, row.height), away, 21f * scale, Ivory,
            TextAnchor.MiddleRight);
        float labelWidth = 252f * scale;
        paint.Text(new Rect(row.center.x - labelWidth * .5f, row.y, labelWidth, row.height),
            name, 18f * scale, Ivory, style: FontStyle.Normal);

        float offset = 120f * scale, width = 105f * scale, height = Mathf.Max(2f, 3f * scale);
        float top = row.center.y - height * .5f;
        var left = new Rect(row.x + offset, top, width, height);
        var right = new Rect(row.xMax - offset - width, top, width, height);
        paint.Fill(left, SummaryDivider);
        paint.Fill(right, SummaryDivider);
        float total = (float)homeValue + awayValue;
        if (total <= 0f) return;
        float homeWidth = width * homeValue / total;
        float awayWidth = width * awayValue / total;
        paint.Fill(new Rect(left.xMax - homeWidth, top, homeWidth, height), Home);
        paint.Fill(new Rect(right.x, top, awayWidth, height), Away);
    }

    static string TeamName(string name) => string.IsNullOrWhiteSpace(name) ? "TEAM" : name.Trim().ToUpperInvariant();

    static Texture2D TeamCrest(string name)
    {
        switch (TeamName(name))
        {
            case "ATLAS FC": return AthleteAppearance.CrestTexture(true);
            case "NOVA UNITED": return AthleteAppearance.CrestTexture(false);
            // (a Team of this platform's own crest, once read: UP12)
            default: return TeamLook.Crest(name);
        }
    }

    static string ShortName(string name)
    {
        string label = TeamName(name);
        int space = label.IndexOf(' ');
        return label.Substring(0, Mathf.Min(10, space >= 0 ? space : label.Length));
    }
}
