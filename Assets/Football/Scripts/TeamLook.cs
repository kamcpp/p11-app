using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Vexus.Viewer.Net;

/// <summary>How a Team of this platform looks (v6 Phase 4, UP12; kam, 2026-12-08: "Team's colours,
/// stand-in faces (Recommended)"): its kit's colours as the World carries them, and its crest from
/// the Team's metadata (`logos.crest_128`, else `crest_64`, PNG data), read once with the viewer's
/// credential; known by its id and by the name the screen shows it with. A clip's Teams (Atlas FC,
/// Nova United) keep their own.</summary>
public static class TeamLook
{
    static readonly Dictionary<string, Texture2D> crestsById = new Dictionary<string, Texture2D>();
    static readonly Dictionary<string, string> idByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> asked = new HashSet<string>();

    /// <summary>Raised when a crest arrives, for what shows it to draw again.</summary>
    public static event Action CrestArrived;

    /// <summary>A Team's crest by the name the screen shows, or null.</summary>
    public static Texture2D Crest(string name) =>
        name != null && idByName.TryGetValue(name, out var id) && crestsById.TryGetValue(id, out var c) ? c : null;

    /// <summary>A Team's crest by its id, or null.</summary>
    public static Texture2D CrestOf(string teamId) =>
        teamId != null && crestsById.TryGetValue(teamId, out var c) ? c : null;

    /// <summary>A `#RRGGBB` colour, or null.</summary>
    public static Color? Colour(string hex) =>
        hex != null && ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out var c) ? c : (Color?)null;

    /// <summary>Asks for a Team's crest once, naming it as the screen shows it.</summary>
    public static IEnumerator Request(string teamId, string name)
    {
        if (string.IsNullOrEmpty(teamId)) yield break;
        if (!string.IsNullOrEmpty(name)) idByName[name] = teamId;
        if (!asked.Add(teamId) || !VexusCredential.Has) yield break;
        var client = new VexusClient(VexusCredential.ApiUrl) { Token = VexusCredential.Token };
        JArray teams = null;
        yield return client.Get("compet", "/teams", t => teams = t as JArray, e => Debug.Log($"[vexus] no crest for {name}: {e}"));
        foreach (var t in teams ?? new JArray())
        {
            if ((string)t["id"] != teamId) continue;
            var logos = t["metadata"]?["logos"];
            string data = (string)(logos?["crest_128"] ?? logos?["crest_64"] ?? logos?["crest_256"]);
            var tex = Decode(data);
            if (tex != null)
            {
                crestsById[teamId] = tex;
                CrestArrived?.Invoke();
            }
        }
    }

    static Texture2D Decode(string dataUri)
    {
        if (string.IsNullOrEmpty(dataUri)) return null;
        int comma = dataUri.IndexOf(',');
        try
        {
            var bytes = Convert.FromBase64String(comma >= 0 ? dataUri.Substring(comma + 1) : dataUri);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "Team crest", wrapMode = TextureWrapMode.Clamp };
            return tex.LoadImage(bytes) ? tex : null;
        }
        catch (FormatException) { return null; }
    }
}
