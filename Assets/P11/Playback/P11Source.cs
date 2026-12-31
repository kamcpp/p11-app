// The Stadium Viewer's source of a P11 Match (step 1.6.4): its frames from P11's live API (as played, 30
// seconds behind, or replayed), each a StadiumSnapshot (P11Snapshots), kept a few frames back and interpolated
// between, at the Match's own pace; the lab source's surface, so the viewer is unchanged. A replay is moved by
// asking P11 again from the tick wanted.
using System;
using System.Collections;
using System.Collections.Generic;
using P11.Protocol;
using P11.Viewer;
using UnityEngine;
using Vexus.Viewer.World;

public sealed class P11Source
{
    /// <summary>How far behind the newest frame the Match plays, in real seconds (in a replay, times its speed in
    /// Match time): frames that come in bursts (proxies on the way buffer a stream) are played evenly, and a kick is
    /// known a second ahead for its wind-up (StadiumWorld.AheadSeconds). Without it a replay froze while the ball
    /// traveled and then jumped (kam: "you should see how replay skips frams when ball is in transition").</summary>
    public double LeadSeconds = 1.5;

    /// <summary>Waiting for the lead to fill again after the frames ran dry: the picture holds once, then plays
    /// evenly, never a stutter of frame-by-frame steps.</summary>
    bool filling = true;
    double lastArrival = -1;

    readonly ILiveApi live;
    readonly string matchId;
    readonly bool delayed;
    readonly P11Snapshots snapshots = new P11Snapshots();
    readonly StadiumWorld.Interpolator interpolator = new();
    // A tick can be repeated throughout half-time. Associate each presentation
    // sample with the exact message that produced it, rather than looking up its tick.
    readonly Queue<MatchFrame> frames = new();
    readonly List<StadiumSnapshot> worlds = new List<StadiumSnapshot>();
    readonly List<(long simMs, double realSeconds)> paced = new List<(long, double)>();
    const int PaceOver = 81;
    IMatchStream stream;
    bool stopped;
    uint requestedTick;
    double playMs = -1;
    double lastRealtime = -1;
    bool bursty;
    long newestMs;

    public bool Replaying { get; private set; }
    public bool Ended { get; private set; }
    public string Error { get; private set; }
    internal IReadOnlyList<StadiumSnapshot> BufferedFrames => worlds;
    public bool HasFrames => worlds.Count > 0;
    public bool CanSeek => Replaying;
    public bool Paused;
    public bool Delayed => delayed;
    public MatchFrame Displayed { get; private set; }
    public SideMonitoring DisplayedHome { get; private set; }
    public SideMonitoring DisplayedAway { get; private set; }
    public int BufferedCount => worlds.Count;
    public int Revision { get; private set; }
    bool HasLookahead => Replaying && worlds.Count > 1 &&
        worlds[^1].SimMs - worlds[0].SimMs >= (LeadSeconds + 1) * speed * 1000;
    public long StartMs => 0;
    /// <summary>The end of a replay: the Match's 15 minutes of ticks.</summary>
    public long EndMs => Replaying ? 9000 * 100L : newestMs;
    /// <summary>Where the Match is, by its tick (the scrubber's and a seek's measure; a pause's frames carry on in
    /// the viewer's own time, not the Match's).</summary>
    public long AtMs => AtVersion * 100L;
    public long AtVersion { get; private set; }
    internal long ResumeMs => playMs >= 0 ? AtMs : requestedTick * 100L;
    public string InstanceId => matchId;

    /// <summary>Newest server state for live command validation. The overlay uses Displayed.</summary>
    public MatchFrame Latest { get; private set; }

    /// <summary>The newest Monitoring received of each side, null for one not the User's or not Jev's: a frame a second carries
    /// it (P11 todo 2.6).</summary>
    public SideMonitoring HomeMonitoring { get; private set; }
    public SideMonitoring AwayMonitoring { get; private set; }

    /// <summary>Goals reached by the presentation clock, oldest first.</summary>
    public readonly List<MatchEvent> Goals = new List<MatchEvent>();
    // Received events validate live commands. Only presented events belong in the HUD.
    readonly List<MatchEvent> seen = new List<MatchEvent>();
    readonly List<MatchEvent> received = new();
    public MatchEvent[] ReceivedEvents() => received.ToArray();

    /// <summary>The events seen so far, in order (P11 ADR-0344).</summary>
    public MatchEvent[] Events()
    {
        lock (seen) return seen.ToArray();
    }

    /// <summary>The Players' names by id, for the labels over their heads.</summary>
    public Dictionary<string, string> Names => snapshots.Names;

    /// <summary>The sides' captains, for their (C).</summary>
    public HashSet<string> Captains => snapshots.Captains;

    uint speed = 1;

    /// <summary>A replay's speed: 1, 4 or 16 ticks a 100 ms (ADR-0284); P11 asked again from where it is.</summary>
    public uint Speed
    {
        get => speed;
        set
        {
            var v = Math.Clamp(value, 1u, 16u);
            if (v == speed || !Replaying) return;
            speed = v;
            Seek(ResumeMs);
        }
    }

    P11Source(ILiveApi live, string matchId, bool replay, bool delayed, string home, string away, string[] kits = null)
    {
        this.live = live;
        this.matchId = matchId;
        this.delayed = delayed;
        // 30 seconds behind, the frames carry no Stamina nor Condition (ADR-0258, ADR-0316)
        snapshots.Stripped = delayed;
        Replaying = replay;
        snapshots.HomeName = home ?? "Home";
        snapshots.AwayName = away ?? "Away";
        // the kits the sides wear, shirt and trim (P11 ADR-0340); none known, blue and red with white
        if (kits != null && kits.Length == 4)
        {
            snapshots.HomeColor = kits[0] ?? snapshots.HomeColor;
            snapshots.HomeTrim = kits[1] ?? snapshots.HomeTrim;
            snapshots.AwayColor = kits[2] ?? snapshots.AwayColor;
            snapshots.AwayTrim = kits[3] ?? snapshots.AwayTrim;
        }
    }

    /// <summary>A Match the app opens: live (as played, or 30 seconds behind for a viewer) or replayed.</summary>
    public static P11Source For(string matchId, bool replay, bool delayed = false, string home = null, string away = null,
        string[] kits = null) =>
        ViewerContext.Live != null && !string.IsNullOrEmpty(matchId)
            ? new P11Source(ViewerContext.Live, matchId, replay, delayed, home, away, kits)
            : null;

    /// <summary>Reads the Match until it ends or is stopped.</summary>
    public IEnumerator Run()
    {
        if (stopped) yield break;
        Open(0);
        // A failed stream or completed replay can be reopened while the same viewer is mounted.
        // DisconnectLive stops this coroutine when the manager leaves the match.
        while (!stopped)
        {
            if (!Ended && !HasLookahead)
            {
                try { stream?.Pump(); }
                catch (Exception e) { Error = e.Message; Ended = true; }
            }
            yield return null;
        }
    }

    /// <summary>A stream closed off the app's thread: canceling its HTTP read may wait on the connection (kam:
    /// "changing the speed now blocks UI").</summary>
    static void Close(IMatchStream s)
    {
        if (s != null) System.Threading.Tasks.Task.Run(s.Dispose);
    }

    /// <summary>Waiting for frames: at the start, after a seek or a speed change, or after they ran dry (the
    /// overlay says so).</summary>
    public bool Buffering => filling && !Ended;
    public bool Stalled => Buffering && (!Paused || !HasFrames) && lastArrival >= 0 &&
        Time.realtimeSinceStartupAsDouble - lastArrival >= 12;

    void Open(uint fromTick)
    {
        var old = stream;
        stream = null;
        Close(old);
        Error = null;
        Ended = false;
        requestedTick = fromTick;
        lastArrival = Time.realtimeSinceStartupAsDouble;
        // a replay moved: what comes after where it starts is seen again in its time
        if (Replaying)
        {
            lock (seen) seen.RemoveAll(e => e.Tick >= fromTick);
            Goals.RemoveAll(g => g.Tick >= fromTick);
        }
        try
        {
            stream = Replaying ? live.Replay(matchId, fromTick, speed) : delayed ? live.WatchDelayed(matchId) : live.Watch(matchId);
            if (stream == null) throw new InvalidOperationException("Match stream unavailable.");
        }
        catch (Exception e)
        {
            Error = e.Message;
            Ended = true;
            return;
        }
        var current = stream;
        current.Frame += f =>
        {
            if (current != stream || Ended) return;
            Latest = f;
            HomeMonitoring = f.HomeMonitoring ?? HomeMonitoring;
            AwayMonitoring = f.AwayMonitoring ?? AwayMonitoring;
            if (!Replaying) Record(received, f);
            foreach (var s in snapshots.Span(f)) Add(s, f);
        };
        current.Ended += why =>
        {
            if (current != stream || Ended) return;
            Error = why ?? (HasFrames ? null : "No match frames received.");
            Ended = true;
        };
    }

    static void Record(List<MatchEvent> list, MatchFrame f)
    {
        foreach (var e in f.Events)
            if (!list.Exists(x => x.Tick == e.Tick && x.Kind == e.Kind && x.PlayerId == e.PlayerId &&
                x.Target == e.Target && x.PlayerOn == e.PlayerOn && x.Restart == e.Restart))
                list.Add(e);
    }

    void Present(MatchFrame f)
    {
        if (Displayed == f) return;
        Displayed = f;
        DisplayedHome = f.HomeMonitoring ?? DisplayedHome;
        DisplayedAway = f.AwayMonitoring ?? DisplayedAway;
        foreach (var e in f.Events)
            if (e.Kind == EventKind.Goal && !Goals.Exists(g => g.Tick == e.Tick && g.PlayerId == e.PlayerId)) Goals.Add(e);
        lock (seen) Record(seen, f);
    }

    void Add(StadiumSnapshot s, MatchFrame f)
    {
        if (worlds.Count > 0 && s.SimMs <= worlds[worlds.Count - 1].SimMs) return;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // (the frames' arrival measured: a gap far over a frame's time is a burst on the way)
        double nowReal = Time.realtimeSinceStartupAsDouble;
        if (lastArrival >= 0 && nowReal - lastArrival > .35) Debug.Log($"[p11] a frame gap of {(nowReal - lastArrival) * 1000:0} ms at {s.SimMs} ms");
#endif
        lastArrival = Time.realtimeSinceStartupAsDouble;
        paced.Add((s.SimMs, Time.realtimeSinceStartupAsDouble));
        if (paced.Count > PaceOver) paced.RemoveAt(0);
        // Measure once, during startup. Changing the lead under a running
        // viewer would itself cause a pause. Leave steady streams alone.
        if (!Replaying && filling && paced.Count == 14)
            bursty = BurstyStart(paced);
        StadiumWorld.MarkReleases(worlds.Count > 0 ? worlds[worlds.Count - 1] : null, s);
        newestMs = s.SimMs;
        worlds.Add(s);
        frames.Enqueue(f);
    }

    /// <summary>Moves a replay to a time of the Match (ms): P11 asked again from that tick.</summary>
    public void Seek(long simMs)
    {
        if (stopped || !Replaying) return;
        Restart((uint)Math.Clamp(simMs / 100, 0, EndMs / 100));
    }

    public void Retry()
    {
        if (stopped || (Error == null && !Stalled)) return;
        uint resume = Replaying ? (uint)(ResumeMs / 100) : 0;
        Latest = null;
        Restart(resume);
    }

    void Restart(uint fromTick)
    {
        Revision++;
        worlds.Clear();
        frames.Clear();
        Displayed = Latest = null;
        DisplayedHome = DisplayedAway = HomeMonitoring = AwayMonitoring = null;
        AtVersion = fromTick;
        paced.Clear();
        snapshots.Reset();
        playMs = -1;
        lastRealtime = -1;
        filling = true;
        Open(fromTick);
    }

    public static bool BurstyStart(IReadOnlyList<(long simMs, double realSeconds)> arrivals)
    {
        int shortGaps = 0, longGaps = 0;
        for (int i = 1; i < arrivals.Count; i++)
        {
            double gap = arrivals[i].realSeconds - arrivals[i - 1].realSeconds;
            if (gap < .055) shortGaps++;
            if (gap > .16) longGaps++;
        }
        return shortGaps >= 2 && longGaps >= 1;
    }

    // A proxy can deliver more than one second in a single pump. A short
    // window measures that burst rather than the engine. Stay at real time
    // within the normal buffer range and follow a sustained pace change.
    public static double LivePace(IReadOnlyList<(long simMs, double realSeconds)> arrivals, double aheadMs, double leadMs)
    {
        if (arrivals.Count < PaceOver) return 1;
        // A stall and its catch-up burst distort opposite ends of a
        // window. Only follow a change sustained over most of its seconds.
        int fast = 0, slow = 0;
        for (int i = 10; i < PaceOver; i += 10)
        {
            var a = arrivals[i - 10];
            var b = arrivals[i];
            double wallMs = (b.realSeconds - a.realSeconds) * 1000;
            double simMs = b.simMs - a.simMs;
            if (simMs > wallMs * 1.08) fast++;
            if (simMs < wallMs * .92) slow++;
        }
        if (slow >= 6 && aheadMs < leadMs || fast >= 6 && aheadMs > leadMs)
            return StadiumWorld.Pace(arrivals);
        // Recover gradually from a long local pause without skipping live actions.
        if (aheadMs > leadMs + 2000) return 1.05;
        return 1;
    }

    /// <summary>Advance on the viewer clock, keeping enough buffered motion
    /// for the next wind-up. Drain the last poses before a break or full time.</summary>
    public StadiumSnapshot Sample(double realtime, long previousMs = -1,
        Action<StadiumSnapshot> animate = null)
    {
        if (worlds.Count == 0) return null;
        long newest = worlds[worlds.Count - 1].SimMs;
        long lead = (long)(LeadSeconds * 1000.0 * (Replaying ? speed : 1));
        if (bursty) lead += 1700;
        long target = newest - lead;
        if (playMs < 0) playMs = Replaying ? worlds[0].SimMs : Math.Max(worlds[0].SimMs, target);
        bool was = filling;
        bool still = Latest != null && (Latest.Phase == Phase.PreMatch || Latest.Phase == Phase.HalfTime || Latest.Phase == Phase.Finished);
        double ahead = newest - playMs;
        // Hold one pose through starvation. Leave some lookahead so a
        // delayed packet cannot cause a missed touch during the approach.
        double reserve = Replaying ? 0 : Math.Min(650, lead * .45);
        if (still || Ended || ahead >= lead) filling = false;
        else if (ahead <= reserve) filling = true;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        if (was != filling) Debug.Log($"[p11] buffering {(filling ? "on" : "off")}: newest {newest} ms, playing {playMs:0} ms, {worlds.Count} frames held");
#endif
        if (!filling && lastRealtime >= 0 && !Paused)
        {
            double pace = Replaying ? speed : still || Ended ? 1 :
                LivePace(paced, ahead, lead);
            double elapsed = Math.Max(0, realtime - lastRealtime);
            if (!Replaying) elapsed = Math.Min(.1, elapsed);
            playMs = Math.Min(newest, playMs + elapsed * 1000.0 * pace);
        }
        lastRealtime = realtime;
        long nowMs = (long)Math.Round(playMs);
        // Fill short render gaps with the same buffered samples a 60 Hz
        // viewer would have received. Never advance the clock twice or
        // interpolate across a seek, buffer refill or discontinuity.
        if (animate != null && previousMs >= worlds[0].SimMs)
        {
            long step = P11Snapshots.IntermediateTime(previousMs, nowMs);
            while (step > previousMs && step < nowMs)
            {
                animate(PoseAt(step));
                previousMs = step;
                step = P11Snapshots.IntermediateTime(previousMs, nowMs);
            }
        }
        return PoseAt(nowMs);
    }

    StadiumSnapshot PoseAt(long sampleMs)
    {
        int consumed = 0;
        while (consumed + 1 < worlds.Count && worlds[consumed + 1].SimMs <= sampleMs)
        {
            Present(frames.Dequeue());
            consumed++;
        }
        if (consumed > 0) worlds.RemoveRange(0, consumed);
        Present(frames.Peek());
        var a = worlds[0];
        AtVersion = a.Version;
        var b = worlds.Count > 1 ? worlds[1] : null;
        var now = interpolator.Sample(a, b, sampleMs);
        return P11Snapshots.PreviewKicks(now, worlds);
    }

    public void Stop()
    {
        stopped = true;
        var old = stream;
        stream = null;
        Close(old);
        Ended = true;
    }
}
