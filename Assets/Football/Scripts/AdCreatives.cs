using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Video;
using Vexus.Viewer.World;

/// <summary>The ad spots as LED displays (v6 Phase 5; kam, 2026-12-10: "why are the advertisements
/// pixelated. consider each ad spot a full fledged LED display, use real images and videos even.
/// no need to keep them old fashioaned"): the creatives the plane serves at `/stadium/ads/`
/// (`AdCatalog`), each ad 1536x256, drawn on the GPU into the boards' own texture, a fade or a
/// slide as the rotation changes them; a clip on a few boards at once, one clip feeding every board
/// that shows it. Until the plane's catalog and the ads on show have arrived (or where it serves
/// none: the local stack) the boards stay as `PerimeterAds` paints them.</summary>
public sealed class AdCreatives : MonoBehaviour
{
    // the boards' texture: two ads a band, eight bands, as `PerimeterAds`' ribbon is laid out
    const int Columns = PerimeterAds.SlotsPerBand, Rows = PerimeterAds.Bands;
    // images kept while not on show nor about to be
    const int KeptImages = 24;

    static AdCreatives instance;
    AdCatalog catalog;
    string baseUrl;
    bool failed;
    RenderTexture led;
    Material slot;
    readonly Dictionary<string, Texture2D> images = new Dictionary<string, Texture2D>();
    readonly HashSet<string> loading = new HashSet<string>();
    readonly Dictionary<string, (VideoPlayer player, RenderTexture target)> clips = new Dictionary<string, (VideoPlayer, RenderTexture)>();
    readonly HashSet<Texture> ribbonsSwapped = new HashSet<Texture>();
    AdRotation.Slot[] lastDrawn;
    readonly AdCreative[] onShow = new AdCreative[Columns * Rows];
    readonly bool[] video = new bool[Columns * Rows];
    readonly HashSet<string> wanted = new HashSet<string>();
    readonly List<string> stop = new List<string>();
    readonly Dictionary<(bool house, int index), AdCreative> creatives = new Dictionary<(bool, int), AdCreative>();
    string mappedArena;
    readonly bool[] stripDrawn = new bool[Rows];

    /// <summary>The creatives, started once: the plane's catalog asked for.</summary>
    public static AdCreatives Ensure()
    {
        if (instance) return instance;
        var go = new GameObject("Ad creatives");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<AdCreatives>();
        return instance;
    }

    void Start()
    {
        var shader = Resources.Load<Shader>("AdSlot");
        if (!shader || !shader.isSupported) { failed = true; return; }
        slot = new Material(shader) { name = "Ad spot" };
        StartCoroutine(FollowServer());
    }

    /// <summary>The signed-in P11's ad-service (ADR-0291), read once it is known and again when the app signs in to
    /// another: before signing in there is none, and the painted boards show meanwhile.</summary>
    IEnumerator FollowServer()
    {
        string server = null;
        while (true)
        {
            var origin = ViewerContext.ApiUrl;
            if (!string.IsNullOrEmpty(origin) && origin != server)
            {
                server = origin;
                baseUrl = origin.TrimEnd('/') + "/stadium/ads/";
                failed = false;
                catalog = null;
                creatives.Clear();
                yield return LoadCatalog();
            }
            yield return new WaitForSecondsRealtime(2f);
        }
    }

    IEnumerator LoadCatalog()
    {
        using var request = UnityWebRequest.Get(baseUrl + "catalog.json");
        yield return request.SendWebRequest();
        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.Log($"[p11] no ads' catalog at {baseUrl}: {request.error}");
            failed = true;
            yield break;
        }
        catalog = AdCatalog.Parse(request.downloadHandler.text);
        if (catalog == null) { failed = true; yield break; }
        Debug.Log($"[p11] the ads' catalog read from {baseUrl}");
        // (each entry's adjacent spots, as its creative names them: kam, 2026-12-20)
        var spans = new int[PerimeterAds.EntryCount];
        for (int e = 0; e < spans.Length; e++)
            spans[e] = CreativeOf(PerimeterAds.EntryAt(e))?.Spots ?? AdRotation.DefaultSpots;
        PerimeterAds.Spans = spans;
    }

    /// <summary>The catalog's creative of a rotation's entry, or null.</summary>
    AdCreative CreativeOf((bool house, int index) entry)
    {
        if (catalog == null) return null;
        if (mappedArena != PerimeterAds.Arena)
        {
            mappedArena = PerimeterAds.Arena;
            creatives.Clear();
        }
        if (!creatives.TryGetValue(entry, out var creative))
            creatives[entry] = creative = entry.house ? catalog.House(PerimeterAds.HouseLine(entry.index), mappedArena)
                                                      : catalog.Brand(PerimeterAds.BrandOf(entry.index));
        return creative;
    }

    /// <summary>The boards at a moment, drawn from the creatives: false while they cannot be (the
    /// catalog not arrived, none on the plane), the painted boards then.</summary>
    public bool Draw(AdRotation.Slot[] shown, AdRotation.Slot[] soon, List<(bool house, int index)> entries,
        IReadOnlyList<Texture2D> ribbons)
    {
        if (failed || catalog == null) return false;
        for (int i = 0; i < shown.Length; i++) onShow[i] = CreativeOf(entries[shown[i].Entry]);
        // (the boards turn to the creatives once every ad on show has arrived)
        if (led == null)
        {
            bool all = true;
            foreach (var c in onShow) if (c == null || !Ready(c.Image)) all = false;
            Want(onShow); Want(soon, entries);
            if (!all) return false;
            led = new RenderTexture(AdCatalog.Width * Columns, AdCatalog.Height * Rows, 0, RenderTextureFormat.ARGB32)
            {
                name = "LED boards", useMipMap = true, autoGenerateMips = false,
                filterMode = FilterMode.Trilinear, anisoLevel = 8, wrapMode = TextureWrapMode.Clamp,
            };
            led.Create();
            lastDrawn = null;
        }
        Swap(ribbons);
        Want(onShow); Want(soon, entries);
        AdCatalog.SelectVideos(onShow, video, wanted);
        Play();
        bool any = false;
        var previous = RenderTexture.active;
        for (int strip = 0; strip < Rows; strip++)
        {
            bool moving = false, missing = false;
            for (int j = strip * Columns; j < (strip + 1) * Columns; j++)
            {
                if (video[j]) moving = true;
                if (onShow[j] == null || !Ready(onShow[j].Image)) missing = true;
                var s = shown[j];
                if (s.Previous >= 0 && s.Blend < 1f)
                {
                    var before = CreativeOf(entries[s.Previous]);
                    if (before == null || !Ready(before.Image)) missing = true;
                }
            }
            // (a strip whose ads have not arrived keeps what it shows)
            if (missing) continue;
            if (!moving && stripDrawn[strip] && lastDrawn != null && Same(lastDrawn, shown, strip)) continue;
            for (int j = strip * Columns; j < (strip + 1) * Columns; j++)
            {
                var s = shown[j];
                Texture now = video[j] ? Frame(onShow[j]) : images[onShow[j].Image];
                Texture before = now;
                if (s.Previous >= 0 && s.Blend < 1f)
                {
                    var b = CreativeOf(entries[s.Previous]);
                    before = b.Video != null && clips.TryGetValue(b.Video, out var clip) && clip.player.isPlaying
                        ? (Texture)clip.target : images[b.Image];
                }
                DrawSlot(strip, j - strip * Columns, now, before, s.Previous >= 0 ? s.Blend : 1f, s.Previous >= 0 ? s.Slide : 0);
            }
            stripDrawn[strip] = true;
            any = true;
        }
        RenderTexture.active = previous;
        if (any) led.GenerateMips();
        // The rotation buffers are overwritten on the next sample. Keep the prior frame independent.
        lastDrawn ??= new AdRotation.Slot[shown.Length];
        shown.CopyTo(lastDrawn, 0);
        return true;
    }

    // a clip's current frame, or its image until it plays
    Texture Frame(AdCreative c) =>
        clips.TryGetValue(c.Video, out var clip) && clip.player.isPrepared && clip.player.frame >= 0
            ? (Texture)clip.target : images[c.Image];

    void DrawSlot(int strip, int column, Texture now, Texture before, float blend, int slide)
    {
        slot.SetTexture("_Now", now);
        slot.SetTexture("_Before", before);
        slot.SetFloat("_Blend", blend);
        slot.SetFloat("_Slide", slide);
        RenderTexture.active = led;
        GL.PushMatrix();
        // (band 0 at the texture's foot, as the boards' UVs read it)
        GL.Viewport(new Rect(column * AdCatalog.Width, strip * AdCatalog.Height, AdCatalog.Width, AdCatalog.Height));
        GL.LoadOrtho();
        slot.SetPass(0);
        GL.Begin(GL.QUADS);
        GL.TexCoord2(0, 0); GL.Vertex3(0, 0, 0);
        GL.TexCoord2(0, 1); GL.Vertex3(0, 1, 0);
        GL.TexCoord2(1, 1); GL.Vertex3(1, 1, 0);
        GL.TexCoord2(1, 0); GL.Vertex3(1, 0, 0);
        GL.End();
        GL.PopMatrix();
    }

    // the boards' materials shown the LED texture in place of the painted ribbon
    void Swap(IReadOnlyList<Texture2D> ribbons)
    {
        bool fresh = false;
        for (int i = 0; i < ribbons.Count; i++)
            if (ribbons[i] && ribbonsSwapped.Add(ribbons[i])) fresh = true;
        if (!fresh) return;
        foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            if (m && m.mainTexture is Texture2D t && ribbonsSwapped.Contains(t)) m.mainTexture = led;
    }

    static bool Same(AdRotation.Slot[] a, AdRotation.Slot[] b, int strip)
    {
        for (int j = strip * Columns; j < (strip + 1) * Columns; j++)
            if (a[j].Entry != b[j].Entry || a[j].Previous != b[j].Previous ||
                Mathf.Abs(a[j].Blend - b[j].Blend) > .02f || a[j].Slide != b[j].Slide) return false;
        return true;
    }

    bool Ready(string image) => image != null && images.ContainsKey(image);

    void Want(AdCreative[] creatives)
    {
        foreach (var c in creatives) if (c != null) Want(c.Image);
    }

    void Want(AdRotation.Slot[] slots, List<(bool house, int index)> entries)
    {
        if (slots == null) return;
        foreach (var s in slots) { var c = CreativeOf(entries[s.Entry]); if (c != null) Want(c.Image); }
    }

    void Want(string image)
    {
        if (image == null || images.ContainsKey(image) || !loading.Add(image)) return;
        StartCoroutine(LoadImage(image));
    }

    IEnumerator LoadImage(string image)
    {
        using var request = UnityWebRequestTexture.GetTexture(baseUrl + image, true);
        yield return request.SendWebRequest();
        loading.Remove(image);
        if (request.result != UnityWebRequest.Result.Success) yield break;
        var t = DownloadHandlerTexture.GetContent(request);
        t.name = "Ad " + image; t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear;
        images[image] = t;
        Forget();
    }

    // images neither on show nor about to be let go, the oldest first, past `KeptImages`
    void Forget()
    {
        if (images.Count <= KeptImages || lastDrawn == null) return;
        var keep = new HashSet<string>();
        foreach (var s in lastDrawn)
        {
            foreach (var e in new[] { s.Entry, s.Previous })
                if (e >= 0 && e < PerimeterAds.EntryCount) { var c = CreativeOf(PerimeterAds.EntryAt(e)); if (c != null) keep.Add(c.Image); }
        }
        var drop = new List<string>();
        foreach (var k in images.Keys) if (!keep.Contains(k) && images.Count - drop.Count > KeptImages) drop.Add(k);
        foreach (var k in drop) { Destroy(images[k]); images.Remove(k); }
    }

    // the clips of the spots on show played, at most `AdCatalog.VideosAtOnce`; the others stopped
    void Play()
    {
        foreach (var v in wanted)
        {
            if (clips.ContainsKey(v)) { if (!clips[v].player.isPlaying) clips[v].player.Play(); continue; }
            var target = new RenderTexture(AdCatalog.Width, AdCatalog.Height, 0, RenderTextureFormat.ARGB32) { name = "Ad clip " + v };
            target.Create();
            var player = gameObject.AddComponent<VideoPlayer>();
            player.source = VideoSource.Url;
            player.url = baseUrl + v;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = target;
            player.isLooping = true;
            player.playOnAwake = false;
            player.skipOnDrop = true;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.Play();
            clips[v] = (player, target);
        }
        stop.Clear();
        foreach (var kv in clips) if (!wanted.Contains(kv.Key)) stop.Add(kv.Key);
        foreach (var v in stop)
        {
            Destroy(clips[v].player);
            clips[v].target.Release();
            Destroy(clips[v].target);
            clips.Remove(v);
        }
    }

    void OnDestroy()
    {
        if (led) { led.Release(); Destroy(led); }
        foreach (var t in images.Values) if (t) Destroy(t);
        foreach (var c in clips.Values) { if (c.target) { c.target.Release(); Destroy(c.target); } }
    }
}
