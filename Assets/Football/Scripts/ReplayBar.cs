using UnityEngine;

/// <summary>The replay's slider (v6 Phase 4, UP13; kam, 2026-12-08: "Watching only (Recommended)",
/// "Live and replay, with a slider for the replay"): along the screen's foot while a finished
/// match plays from its recording, the playhead dragged anywhere in what has been read, a button
/// (or the space bar) pausing and playing on; the match clock beside it.</summary>
public sealed class ReplayBar : MonoBehaviour
{
    MatchFeed feed;
    System.Func<float> clock;
    GUIStyle label, button;

    public void Bind(MatchFeed feed, System.Func<float> clock)
    {
        this.feed = feed;
        this.clock = clock;
    }

    void OnGUI()
    {
        if (feed == null || !feed.CanSeek) return;
        label ??= new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        button ??= new GUIStyle(GUI.skin.button) { fontSize = 15 };
        float w = Mathf.Min(900f, Screen.width - 60f), h = 36f;
        var area = new Rect((Screen.width - w) / 2f, Screen.height - h - 18f, w, h);
        GUI.Box(area, GUIContent.none);
        if (GUI.Button(new Rect(area.x + 6f, area.y + 4f, 70f, h - 8f), feed.ReplayPaused ? "Play" : "Pause", button))
            feed.PauseReplay(!feed.ReplayPaused);
        int s = Mathf.Max(0, Mathf.FloorToInt(clock != null ? clock() : 0f));
        GUI.Label(new Rect(area.xMax - 70f, area.y, 64f, h), $"{s / 60:00}:{s % 60:00}", label);
        long start = feed.ReplayStartMs, end = feed.ReplayEndMs;
        if (end <= start) return;
        float at = feed.ReplayAtMs;
        float moved = GUI.HorizontalSlider(new Rect(area.x + 86f, area.y + 13f, w - 170f, 12f), at, start, end);
        if (Mathf.Abs(moved - at) > 1f) feed.SeekReplay((long)moved);
    }
}
