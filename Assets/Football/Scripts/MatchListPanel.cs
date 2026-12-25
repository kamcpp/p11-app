using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Vexus.Viewer.Net;
using Vexus.Viewer.World;

/// <summary>The list a clip ends on (v6 Phase 3; kam, 2026-12-08: "Stop, then the list";
/// 2026-12-09: "In-app list, as the Match Viewer (Recommended)"): once a clip has held full time
/// (`MatchFeed.ClipOver`), the Matches the watcher may see, read as the Match Viewer reads them
/// with the credential it was launched with (or its page handed it); one picked opens it, live or
/// as a replay. With no credential it says where to pick one.</summary>
public sealed class MatchListPanel : MonoBehaviour
{
    MatchFeed feed;
    System.Func<float> clock;
    bool loading, loaded;
    string error;
    List<MatchRow> rows = new List<MatchRow>();
    Vector2 scroll;
    GUIStyle title, row, note;

    public void Bind(MatchFeed feed, System.Func<float> clock)
    {
        this.feed = feed;
        this.clock = clock;
    }

    bool Showing => feed != null && clock != null && feed.ClipOver(clock());

    void Update()
    {
        if (!Showing)
        {
            loaded = false;
            return;
        }
        if (!loaded && !loading && VexusCredential.Has) StartCoroutine(Load());
    }

    IEnumerator Load()
    {
        loading = true;
        error = null;
        var client = new VexusClient(VexusCredential.ApiUrl) { Token = VexusCredential.Token };
        JArray matches = null;
        var teams = new Dictionary<string, string>();
        var instances = new Dictionary<string, JArray>();
        yield return client.Get("compet", "/teams", t =>
        {
            foreach (var x in (t as JArray) ?? new JArray())
                teams[(string)x["id"]] = (string)(x["metadata"]?["display_name"] ?? x["name"]);
        }, e => error = e);
        yield return client.Get("compet", "/matches", m => matches = m as JArray, e => error = e);
        foreach (var m in matches ?? new JArray())
        {
            string id = (string)m["id"];
            yield return client.Get("compet", $"/matches/{id}/instances",
                i => instances[id] = i as JArray, _ => instances[id] = new JArray());
        }
        rows = MatchList.Rows(matches, instances, teams);
        loading = false;
        loaded = true;
    }

    void OnGUI()
    {
        if (!Showing) return;
        title ??= new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
        row ??= new GUIStyle(GUI.skin.button) { fontSize = 16, alignment = TextAnchor.MiddleLeft };
        note ??= new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
        float w = Mathf.Min(620f, Screen.width - 40f), h = Mathf.Min(460f, Screen.height - 40f);
        var area = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        GUI.Box(area, GUIContent.none);
        GUILayout.BeginArea(new Rect(area.x + 16f, area.y + 12f, w - 32f, h - 24f));
        GUILayout.Label("The clip is over. Pick a match to watch", title);
        if (!VexusCredential.Has)
            GUILayout.Label("Open a match from the Match Viewer to watch it here.", note);
        else if (loading)
            GUILayout.Label("Reading the matches you may watch…", note);
        else if (rows.Count == 0)
            GUILayout.Label(error != null ? $"The matches could not be read: {error}" : "No match you may watch has begun.", note);
        else
        {
            scroll = GUILayout.BeginScrollView(scroll);
            foreach (var r in rows)
                if (GUILayout.Button(r.Caption, row, GUILayout.Height(34f)))
                    feed.OpenInstance(r.InstanceId, r.Replay);
            GUILayout.EndScrollView();
        }
        GUILayout.EndArea();
    }
}
