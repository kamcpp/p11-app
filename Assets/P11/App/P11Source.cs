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
    /// <summary>How far behind the newest frame the Match plays, in frames.</summary>
    public int DelayVersions = 2;

    readonly ILiveApi live;
    readonly string matchId;
    readonly bool delayed;
    readonly P11Snapshots snapshots = new P11Snapshots();
    readonly List<StadiumSnapshot> worlds = new List<StadiumSnapshot>();
    readonly List<(long simMs, double realSeconds)> paced = new List<(long, double)>();
    const int PaceOver = 8;
    IMatchStream stream;
    double playMs = -1;
    double lastRealtime = -1;
    long tickMs = 100;
    long newestMs;

    public bool Replaying { get; private set; }
    public bool Ended { get; private set; }
    public string Error { get; private set; }
    public bool HasFrames => worlds.Count > 0;
    public bool CanSeek => Replaying;
    public bool Paused;
    public long StartMs => 0;
    /// <summary>The end of a replay: the Match's 15 minutes of ticks.</summary>
    public long EndMs => Replaying ? 9000 * 100L : newestMs;
    public long AtMs => (long)Math.Max(0, playMs);
    public long AtVersion { get; private set; }
    public string InstanceId => matchId;

    /// <summary>The newest frame received: the scoreboard's score, phase, clock and cautions.</summary>
    public MatchFrame Latest { get; private set; }

    /// <summary>The goals seen, oldest first, for the scoreboard's scorers.</summary>
    public readonly List<MatchEvent> Goals = new List<MatchEvent>();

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
            Seek(AtMs);
        }
    }

    P11Source(ILiveApi live, string matchId, bool replay, bool delayed, string home, string away)
    {
        this.live = live;
        this.matchId = matchId;
        this.delayed = delayed;
        Replaying = replay;
        snapshots.HomeName = home ?? "Home";
        snapshots.AwayName = away ?? "Away";
    }

    /// <summary>A Match the app opens: live (as played, or 30 seconds behind for a viewer) or replayed.</summary>
    public static P11Source For(string matchId, bool replay, bool delayed = false, string home = null, string away = null) =>
        ViewerContext.Live != null && !string.IsNullOrEmpty(matchId)
            ? new P11Source(ViewerContext.Live, matchId, replay, delayed, home, away)
            : null;

    /// <summary>The Match the launch names, for working on the viewer alone: <c>-p11Match</c> (and
    /// <c>-p11Replay</c>), the session the app signed in with.</summary>
    public static P11Source FromLaunch()
    {
        string match = null;
        bool replay = false;
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-p11Match" && i + 1 < args.Length) match = args[i + 1];
            if (args[i] == "-p11Replay") replay = true;
        }
        return match == null ? null : For(match, replay);
    }

    /// <summary>Reads the Match until it ends or is stopped.</summary>
    public IEnumerator Run()
    {
        Open(0);
        while (!Ended)
        {
            stream?.Pump();
            yield return null;
        }
    }

    void Open(uint fromTick)
    {
        stream?.Dispose();
        stream = Replaying ? live.Replay(matchId, fromTick, speed) : delayed ? live.WatchDelayed(matchId) : live.Watch(matchId);
        stream.Frame += f =>
        {
            Latest = f;
            foreach (var e in f.Events)
                if (e.Kind == EventKind.Goal && !Goals.Exists(g => g.Tick == e.Tick && g.PlayerId == e.PlayerId)) Goals.Add(e);
            Add(snapshots.From(f));
        };
        stream.Ended += why =>
        {
            if (why != null) Error = why;
            Ended = true;
        };
    }

    void Add(StadiumSnapshot s)
    {
        if (worlds.Count > 0 && s.SimMs <= worlds[worlds.Count - 1].SimMs) return;
        paced.Add((s.SimMs, Time.realtimeSinceStartupAsDouble));
        if (paced.Count > PaceOver) paced.RemoveAt(0);
        if (worlds.Count > 0) tickMs = Math.Max(1, s.SimMs - worlds[worlds.Count - 1].SimMs);
        StadiumWorld.MarkReleases(worlds.Count > 0 ? worlds[worlds.Count - 1] : null, s);
        newestMs = s.SimMs;
        worlds.Add(s);
    }

    /// <summary>Moves a replay to a time of the Match (ms): P11 asked again from that tick.</summary>
    public void Seek(long simMs)
    {
        if (!Replaying) return;
        worlds.Clear();
        paced.Clear();
        snapshots.Reset();
        playMs = -1;
        lastRealtime = -1;
        Ended = false;
        Open((uint)Math.Max(0, simMs / 100));
    }

    /// <summary>The snapshot to draw now: the Match in real time, a few frames behind the newest; never past
    /// the newest; a live one jumps on when it falls a second further behind.</summary>
    public StadiumSnapshot Sample(double realtime)
    {
        if (worlds.Count == 0) return null;
        long newest = worlds[worlds.Count - 1].SimMs;
        long target = newest - DelayVersions * tickMs;
        if (playMs < 0) playMs = Replaying ? worlds[0].SimMs : Math.Max(worlds[0].SimMs, target);
        else if (lastRealtime >= 0 && !Paused)
        {
            double pace = Replaying ? speed : StadiumWorld.Pace(paced);
            double nudge = Replaying ? 0 : Math.Max(-.2, Math.Min(.2, (target - playMs) / 1000.0 * .1));
            playMs += (realtime - lastRealtime) * 1000.0 * pace * (1.0 + nudge);
        }
        lastRealtime = realtime;
        if (playMs > newest) playMs = newest;
        if (!Replaying && playMs < target - 1000) playMs = target;
        while (worlds.Count > 2 && worlds[1].SimMs <= playMs) worlds.RemoveAt(0);
        var a = worlds[0];
        AtVersion = a.Version;
        var b = worlds.Count > 1 ? worlds[1] : null;
        var now = b == null ? a : StadiumWorld.Between(a, b, (long)playMs);
        return StadiumWorld.WithKicksAhead(now, worlds[worlds.Count - 1]);
    }

    public void Stop()
    {
        stream?.Dispose();
        stream = null;
        Ended = true;
    }
}
