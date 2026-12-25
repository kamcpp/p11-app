using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Vexus.Viewer.Net;
using Vexus.Viewer.Protobuf;
using Vexus.Viewer.World;

/// <summary>
/// The Stadium Viewer's source of a match of this engine (v6 Phase 3; ADR-0075 rule 3, UP6: "Watch
/// and replay itself"): the World versions of one Instance, read live from `Watch` or, for an
/// ended Instance, through the replay call, kept a few versions back and interpolated between
/// (UP9). Everything drawn comes from the World (UP10). Its address, Instance and credential come
/// from the launch arguments or, in a web page, from the page's address (UP23: the credential the
/// page holds).
/// </summary>
public sealed class VexusSource
{
    /// <summary>How far behind the newest version the match plays, in versions (UP9: "two
    /// versions or more behind"); a setting, `-vexusDelayVersions`.</summary>
    public int DelayVersions = 2;

    readonly VexusClient client;
    readonly string instanceId;
    readonly List<StadiumSnapshot> worlds = new List<StadiumSnapshot>();
    StreamCall watch;
    // (fractional: at the match's pace a frame adds a few milliseconds, and a whole number lost
    // their fractions every frame, drifting behind: the second measurement, 2026-12-08)
    double playMs = -1;
    double lastRealtime = -1;
    long tickMs = 200;
    StadiumSnapshot last;
    // the measurement (UP9, "Interpolate, measure first"): arrivals, how far behind it plays,
    // the times it jumped on (too far behind) or held (nothing newer to play), logged every 5 s
    readonly List<double> arrivals = new List<double>();
    // the last versions' match times and arrival times: the match's own pace (kam: "Play at the
    // match's own pace (Recommended)")
    readonly List<(long simMs, double realSeconds)> paced = new List<(long, double)>();
    const int PaceOver = 8;
    readonly List<long> behind = new List<long>();
    int jumps, holds, received;
    double nextReport = -1;

    public bool Replaying { get; private set; }
    public bool Ended { get; private set; }
    public string Error { get; private set; }
    public bool HasFrames => worlds.Count > 0 || timeline.Count > 0;

    // v6 Phase 4 (UP13: "Live and replay, with a slider for the replay"): a finished match read
    // from its recording, kept whole as a timeline, played from a playhead that may be paused or
    // moved anywhere
    readonly List<StadiumSnapshot> timeline = new List<StadiumSnapshot>();
    bool fromRecording;
    /// <summary>Whether the playhead can be moved: a match replayed from its recording.</summary>
    public bool CanSeek => fromRecording && timeline.Count > 1;
    public bool Paused;
    public long StartMs => timeline.Count > 0 ? timeline[0].SimMs : 0;
    /// <summary>The newest version read so far (the recording is read in batches).</summary>
    public long EndMs => timeline.Count > 0 ? timeline[timeline.Count - 1].SimMs : 0;
    public long AtMs => (long)Math.Max(0, playMs);
    /// <summary>The World version the playhead is at (the last one at or before it), for the
    /// page's replay to follow (kam, 2026-12-09: "the clock on the scoreboard is not showing
    /// replay time in web 3d viewer"); 0 before any.</summary>
    public long AtVersion { get; private set; }
    /// <summary>Moves the playhead (match time, ms), within what has been read.</summary>
    public void Seek(long simMs) => playMs = Math.Max(StartMs, Math.Min(EndMs, simMs));
    public string InstanceId => instanceId;

    VexusSource(string baseUrl, string instance, string token)
    {
        client = new VexusClient(baseUrl) { Token = token };
        instanceId = instance;
    }

    /// <summary>The source the launch asks for, or null: `-vexusUrl`, `-vexusInstance`,
    /// `-vexusToken` (and `-vexusReplay`) on the command line. A web build's comes from its page
    /// (`VexusCredential`).</summary>
    public static VexusSource FromLaunch()
    {
        string url = null, instance = null, token = null;
        bool replay = false;
        int delay = 2;
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            string next = i + 1 < args.Length ? args[i + 1] : null;
            switch (args[i])
            {
                case "-vexusUrl": url = next; break;
                case "-vexusInstance": instance = next; break;
                case "-vexusToken": token = next; break;
                case "-vexusReplay": replay = true; break;
                case "-vexusDelayVersions": int.TryParse(next, out delay); break;
            }
        }
        // (a web build reads nothing from its address: its page posts the credential, kam,
        // 2026-12-09: "postMessage"; `VexusCredential` opens the Instance it names)
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(instance)) return null;
        return new VexusSource(url, instance, token) { Replaying = replay, DelayVersions = Math.Max(1, delay) };
    }

    /// <summary>An Instance picked from the list, or named by the page: read with the credential
    /// the viewer holds (`VexusCredential`), live or as a replay.</summary>
    public static VexusSource For(string instance, bool replay) =>
        VexusCredential.Has && !string.IsNullOrEmpty(instance)
            ? new VexusSource(VexusCredential.ApiUrl, instance, VexusCredential.Token) { Replaying = replay }
            : null;

    /// <summary>Starts reading: the replay from its first version, else `Watch` (falling back to
    /// the replay when the stream ends without a version).</summary>
    public IEnumerator Run()
    {
        if (!Replaying)
        {
            watch = client.Watch(instanceId);
            watch.OnMessage += m =>
            {
                var v = WorldVersion.Decode(m);
                JObject world, stats = null;
                try
                {
                    world = JObject.Parse(v.Json);
                    if (v.StatsJson.Length > 0) stats = JObject.Parse(System.Text.Encoding.UTF8.GetString(v.StatsJson));
                }
                catch (Exception e) { Error = e.Message; return; }
                Add(StadiumWorld.Read(world, stats));
            };
            watch.OnEnd += (status, message) =>
            {
                if (status != 0) Error = $"Watch ended: {status} {message}";
                if (worlds.Count == 0) Replaying = true;
                else Ended = true;
            };
            while (!Replaying && !Ended)
            {
                watch.Pump();
                yield return null;
            }
            if (!Replaying) yield break;
        }
        // an ended Instance: its recording, read once and fed a few versions ahead of where the
        // match plays (kam, 2026-12-09: "Fix it: read the recording (Recommended)"; the replay
        // call a version at a time gave one every 4 s on the plane); the replay call if there is
        // no recording to read
        byte[] recording = null;
        yield return client.GetBytes("compet", $"/instances/{instanceId}/recording.mir", b => recording = b, e => Debug.Log($"[vexus] no recording, the replay call instead: {e}"));
        if (recording != null)
        {
            RecordingReader reader = null;
            try { reader = new RecordingReader(recording); }
            catch (Exception e) { Error = $"the recording could not be read: {e.Message}"; }
            if (reader != null)
            {
                fromRecording = true;
                int batch = 0;
                while (true)
                {
                    bool more;
                    long simMs;
                    JObject world, stats;
                    try { more = reader.Next(out simMs, out world, out stats); }
                    catch (Exception e) { Error = $"the recording could not be read: {e.Message}"; break; }
                    if (!more) break;
                    if (world == null) continue;
                    var s = StadiumWorld.Read(world, stats);
                    if (timeline.Count > 0 && s.SimMs <= timeline[timeline.Count - 1].SimMs) continue;
                    // (a hand's release is seen between two versions, as on the live stream)
                    StadiumWorld.MarkReleases(timeline.Count > 0 ? timeline[timeline.Count - 1] : null, s);
                    timeline.Add(s);
                    received++;
                    // (read in batches, the match playing meanwhile)
                    if (++batch % 150 == 0) yield return null;
                }
                Ended = true;
                yield break;
            }
        }
        long version = 0;
        while (true)
        {
            bool done = false, failed = false;
            long got = -1;
            yield return client.Replay(instanceId, version, null, (v, view) =>
            {
                got = v;
                if (view != null) Add(StadiumWorld.Read(view, view["stats"] as JObject));
                done = true;
            }, e => { Error = e; failed = true; });
            if (failed || !done || got < version) { Ended = true; yield break; }
            version = got + 1;
            // keep a few versions ahead of where the match plays, no more
            while (worlds.Count > DelayVersions + 6) yield return null;
        }
    }

    /// <summary>The live Worlds kept to draw a tick the page shows while held (a drill's Back):
    /// the last ones received, oldest first.</summary>
    readonly List<StadiumSnapshot> kept = new List<StadiumSnapshot>();
    const int KeptMost = 900;

    void Add(StadiumSnapshot s)
    {
        // (a drill rewound: a newer version at an earlier time, its branch; the stream starts again
        // from it. kam, 2026-12-12: "when rewinding back, but the 3d viewer doest show it": every
        // World after a rewind was dropped until its clock passed the one gone back from)
        if (last != null && s.Version > last.Version && s.SimMs < last.SimMs)
        {
            worlds.Clear();
            paced.Clear();
            kept.RemoveAll(k => k.SimMs >= s.SimMs);
            playMs = -1;
            lastRealtime = -1;
            last = null;
        }
        if (worlds.Count > 0 && s.SimMs <= worlds[worlds.Count - 1].SimMs) return;
        kept.Add(s);
        if (kept.Count > KeptMost) kept.RemoveAt(0);
        received++;
        arrivals.Add(Time.realtimeSinceStartupAsDouble);
        paced.Add((s.SimMs, Time.realtimeSinceStartupAsDouble));
        if (paced.Count > PaceOver) paced.RemoveAt(0);
        if (worlds.Count > 0) tickMs = Math.Max(1, s.SimMs - worlds[worlds.Count - 1].SimMs);
        // a hand's release is seen between two versions (the World keeps none)
        StadiumWorld.MarkReleases(worlds.Count > 0 ? worlds[worlds.Count - 1] : last, s);
        last = s;
        worlds.Add(s);
    }

    /// <summary>The snapshot to draw now: the match plays in real time, `DelayVersions` versions
    /// behind the newest; it never runs past the newest, and it jumps on when it falls a second
    /// further behind (a late stream).</summary>
    public StadiumSnapshot Sample(double realtime)
    {
        if (fromRecording) return TimelineSample(realtime);
        // (the tick the page shows while its drill is held, as its 2D pitch and mini pitch do)
        if (Shown(VexusCredential.Shown) is StadiumSnapshot shown) return shown;
        if (worlds.Count == 0) return null;
        long newest = worlds[worlds.Count - 1].SimMs;
        long target = newest - DelayVersions * tickMs;
        if (playMs < 0) playMs = Replaying ? worlds[0].SimMs : Math.Max(worlds[0].SimMs, target);
        else if (lastRealtime >= 0)
        {
            // the match's own pace, nudged toward `DelayVersions` behind the newest (a tenth of
            // the gap a second, at most a fifth faster or slower); a replay plays in real time
            double pace = Replaying ? 1.0 : StadiumWorld.Pace(paced);
            // (a replay plays in real time, never nudged nor jumped on: it has no live edge to
            // keep up with, and its versions are fed ahead of it as fast as they are read; kam,
            // 2026-12-09: "the play is very fast")
            double nudge = Replaying ? 0 : Math.Max(-.2, Math.Min(.2, (target - playMs) / 1000.0 * .1));
            playMs += (realtime - lastRealtime) * 1000.0 * pace * (1.0 + nudge);
        }
        lastRealtime = realtime;
        if (playMs > newest) { playMs = newest; holds++; }
        if (!Replaying && playMs < target - 1000) { playMs = target; jumps++; }
        behind.Add(newest - (long)playMs);
        Report(realtime);
        while (worlds.Count > 2 && worlds[1].SimMs <= playMs) worlds.RemoveAt(0);
        var a = worlds[0];
        AtVersion = a.Version;
        var b = worlds.Count > 1 ? worlds[1] : null;
        var now = b == null ? a : StadiumWorld.Between(a, b, (long)playMs);
        // the kicks still to come, as the newest version buffered shows them (their wind-up)
        return StadiumWorld.WithKicksAhead(now, worlds[worlds.Count - 1]);
    }

    /// <summary>The timeline at the playhead: real time, unless paused; never past what is read.</summary>
    StadiumSnapshot TimelineSample(double realtime)
    {
        if (timeline.Count == 0) return null;
        if (playMs < 0) playMs = timeline[0].SimMs;
        else if (lastRealtime >= 0 && !Paused) playMs += (realtime - lastRealtime) * 1000.0;
        lastRealtime = realtime;
        if (playMs > EndMs) playMs = EndMs;
        if (playMs < StartMs) playMs = StartMs;
        int lo = 0, hi = timeline.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (timeline[mid].SimMs <= playMs) lo = mid; else hi = mid - 1;
        }
        var a = timeline[lo];
        AtVersion = a.Version;
        var now = lo + 1 < timeline.Count ? StadiumWorld.Between(a, timeline[lo + 1], (long)playMs) : a;
        return StadiumWorld.WithKicksAhead(now, timeline[Math.Min(lo + 8, timeline.Count - 1)]);
    }

    void Report(double realtime)
    {
        if (nextReport < 0) { nextReport = realtime + 5; return; }
        if (realtime < nextReport) return;
        nextReport = realtime + 5;
        var gaps = new List<double>();
        for (int i = 1; i < arrivals.Count; i++) gaps.Add((arrivals[i] - arrivals[i - 1]) * 1000.0);
        gaps.Sort();
        behind.Sort();
        double Q(List<double> l, double q) => l.Count == 0 ? 0 : l[(int)(q * (l.Count - 1))];
        long B(double q) => behind.Count == 0 ? 0 : behind[(int)(q * (behind.Count - 1))];
        Debug.Log($"[VEXUS measure] versions {received} (tick {tickMs} ms), pace {StadiumWorld.Pace(paced):F2}, arrival gaps p50 {Q(gaps, .5):F0} p95 {Q(gaps, .95):F0} max {Q(gaps, 1):F0} ms, " +
                  $"behind the newest p50 {B(.5)} p95 {B(.95)} max {B(1)} ms, jumps {jumps}, holds {holds}");
        arrivals.RemoveRange(0, Math.Max(0, arrivals.Count - 1));
        behind.Clear();
        jumps = holds = 0;
    }

    /// <summary>The kept World of `version`, or the newest before it; none for no version or none
    /// kept.</summary>
    public StadiumSnapshot Shown(long? version)
    {
        if (version == null || kept.Count == 0) return null;
        StadiumSnapshot at = null;
        foreach (var k in kept)
            if (k.Version <= version.Value) at = k;
        if (at != null) AtVersion = at.Version;
        return at;
    }

    public void Stop()
    {
        watch?.Dispose();
        watch = null;
    }
}
