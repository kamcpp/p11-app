using System;
using UnityEngine;

/// <summary>The two goal-end scoreboards share one LED face and the match clock.</summary>
public sealed class StadiumScoreboard : MonoBehaviour
{
    const int Width = 384, Height = 144, CrestSize = 57;
    readonly Color32[] pixels = new Color32[Width * Height];
    static readonly Color32 Night = new Color32(18, 31, 42, 255);
    static readonly Color32 White = new Color32(237, 236, 219, 255);
    static readonly Color32 Home = new Color32(105, 204, 177, 255);
    static readonly Color32 Away = new Color32(250, 133, 101, 255);

    Texture2D screen;
    Color32[] atlas, nova;
    Material crowd, cloth, seated;
    int lastSecond = -1, lastHome = -1, lastAway = -1;
    string homeName, awayName;
    float previousTime = -1f;
    float homeGoalTime = -20f, awayGoalTime = -20f;
    static readonly int MatchTime = Shader.PropertyToID("_StadiumTime");
    static readonly int HomeGoal = Shader.PropertyToID("_HomeGoalTime");
    static readonly int AwayGoal = Shader.PropertyToID("_AwayGoalTime");

    internal Texture2D Initialize(BowlSightline owner, Material crowdMaterial, Material flagMaterial, Material seatedMaterial)
    {
        seated = seatedMaterial;
        crowd = crowdMaterial;
        cloth = flagMaterial;
        screen = new Texture2D(Width, Height, TextureFormat.RGBA32, true) {
            name = "Match clock and score", wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear, anisoLevel = 4
        };
        atlas=CrestPixels(AthleteAppearance.CrestTexture(true));
        nova=CrestPixels(AthleteAppearance.CrestTexture(false));
        owner.Own(screen);
        return screen;
    }

    public void Show(string home, string away, int homeScore, int awayScore, float seconds)
    {
        if (!screen) return;
        int second = Mathf.Max(0, Mathf.FloorToInt(seconds));
        float elapsed = seconds - previousTime;
        bool contiguous = previousTime >= 0 && elapsed >= 0 && elapsed <= .25f &&
            home == homeName && away == awayName;
        if (!contiguous || homeScore < lastHome || awayScore < lastAway ||
            homeScore + awayScore > lastHome + lastAway + 1)
        {
            homeGoalTime = awayGoalTime = -20f;
        }
        else if (homeScore == lastHome+1 && awayScore == lastAway) homeGoalTime = seconds;
        else if (awayScore == lastAway+1 && homeScore == lastHome) awayGoalTime = seconds;
        previousTime = seconds;

        SetStadiumClock(crowd,seconds);
        SetStadiumClock(seated,seconds);
        SetStadiumClock(cloth,seconds);
        if (second == lastSecond && homeScore == lastHome && awayScore == lastAway &&
            home == homeName && away == awayName) return;
        lastSecond = second;
        lastHome = homeScore;
        lastAway = awayScore;
        homeName = home;
        awayName = away;

        for (int i = 0; i < pixels.Length; i++) pixels[i] = Night;
        Bar(12, 37, Width/2-7, 133,new Color32(24,44,49,255));
        Bar(Width/2+7,37,Width-12,133,new Color32(43,37,44,255));
        Bar(12,129,Width/2-7,133,Home);
        Bar(Width/2+7,129,Width-12,133,Away);
        Bar(19,34,Width-19,36,new Color32(74,92,102,255));
        if (home!=null && home.StartsWith("Atlas",StringComparison.OrdinalIgnoreCase)) Stamp(atlas,22,54);
        else if (TeamLook.Crest(home) is Texture2D hc) Stamp(CrestPixels(hc),22,54);
        if (away!=null && away.StartsWith("Nova",StringComparison.OrdinalIgnoreCase)) Stamp(nova,Width-22-CrestSize,54);
        else if (TeamLook.Crest(away) is Texture2D ac) Stamp(CrestPixels(ac),Width-22-CrestSize,54);
        Word(Abbreviate(home, "HOM"), 124, 101, 3, Home);
        Word(Abbreviate(away, "AWY"), Width-124, 101, 3, Away);
        Word(homeScore.ToString(), 130, 49, 6, White);
        Word(awayScore.ToString(), Width-130, 49, 6, White);
        Bar(183,66,201,70,new Color32(145,157,158,255));
        Word((second / 60).ToString("00") + ":" + (second % 60).ToString("00"), Width / 2, 7, 3, White);
        screen.SetPixels32(pixels);
        screen.Apply(true, false);
    }

    static Color32[] CrestPixels(Texture2D badge)
    {
        if (!badge || !badge.isReadable) return null;
        var stamp=new Color32[CrestSize*CrestSize];
        for (int y=0; y<CrestSize; y++)
        for (int x=0; x<CrestSize; x++)
            stamp[y*CrestSize+x]=badge.GetPixelBilinear((x+.5f)/CrestSize,(y+.5f)/CrestSize);
        return stamp;
    }

    void Stamp(Color32[] stamp,int left,int bottom)
    {
        if (stamp==null) return;
        for (int y=0; y<CrestSize; y++)
        for (int x=0; x<CrestSize; x++)
        {
            var ink=stamp[y*CrestSize+x];
            int index=(bottom+y)*Width+left+x;
            pixels[index]=Color32.Lerp(pixels[index],ink,ink.a/255f);
        }
    }

    void SetStadiumClock(Material material, float seconds)
    {
        if (material == null) return;
        material.SetFloat(MatchTime,seconds);
        material.SetFloat(HomeGoal,homeGoalTime);
        material.SetFloat(AwayGoal,awayGoalTime);
    }

    static string Abbreviate(string value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var word = value.Trim();
        int space = word.IndexOf(' ');
        if (space > 0) word = word.Substring(0, space);
        return word.Substring(0, Math.Min(3, word.Length)).ToUpperInvariant();
    }

    void Word(string text, int centre, int y, int scale, Color32 colour)
    {
        int x = centre - (text.Length * 6 - 1) * scale / 2;
        foreach (char letter in text)
        {
            for (int row = 0; row < 7; row++)
            {
                int mask = BowlGraphics.Row(letter, row);
                for (int col = 0; col < 5; col++)
                    if ((mask & (16 >> col)) != 0)
                        Bar(x + col * scale, y + (6 - row) * scale, x + (col + 1) * scale,
                            y + (7 - row) * scale, colour);
            }
            x += scale * 6;
        }
    }

    void Bar(int left, int bottom, int right, int top, Color32 colour)
    {
        for (int y = Mathf.Max(0, bottom); y < Mathf.Min(Height, top); y++)
            for (int x = Mathf.Max(0, left); x < Mathf.Min(Width, right); x++)
                pixels[y * Width + x] = colour;
    }
}
