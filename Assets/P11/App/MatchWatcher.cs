// The User's live Matches told while it is not watching them (step 1.6.6d), as the web's MatchStartWatcher (kam: "when
// a match is live and running for a user, the goal events, start, end, half time, must be notified when the user is
// not watching"): its live Matches looked at every 10 s, each new one told once (kept for the account on the device),
// each followed over the live API for its goals, half-time, the second half and full time; each notification opening
// its viewer. Nothing waits on the app's thread: the streams are read off it, pumped here.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using P11.Protocol;
using UnityEngine.UIElements;

public sealed class MatchWatcher : VisualElement
{
    /// <summary>The Match whose viewer is open: its events not told again.</summary>
    public static string Watching;

    readonly P11App app;
    readonly Dictionary<string, IMatchStream> followed = new Dictionary<string, IMatchStream>();
    HashSet<string> told;
    string account;
    int generation;
    bool checking;

    public MatchWatcher(P11App app)
    {
        this.app = app;
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        schedule.Execute(Look).Every(10000);
        schedule.Execute(Pump).Every(100);
    }

    /// <summary>Signed out or another account: nothing followed any more.</summary>
    public void Forget()
    {
        generation++;
        checking = false;
        foreach (var s in followed.Values) Task.Run(s.Dispose);
        followed.Clear();
        told = null;
        account = null;
    }

    void Pump()
    {
        foreach (var s in followed.Values.ToList()) s.Pump();
    }

    static string Key(string account) => $"told matches {account}";

    async void Look()
    {
        var session = app.Session;
        var me = session?.Me?.Id;
        if (session == null || string.IsNullOrEmpty(session.AccessToken) || me == null) return;
        if (account != me)
        {
            Forget();
            account = me;
        }
        if (checking) return;
        checking = true;
        int current = generation;
        bool Active() => generation == current && session == app.Session && session.Me?.Id == me;
        try
        {
            if (told == null)
            {
                // the Matches already told, kept on the device for the account (the secure store, off the app's thread)
                var kept = await Task.Run(() => ViewerSettings.Store.Load(Key(me)));
                if (!Active()) return;
                told = new HashSet<string>((kept ?? "").Split(',').Where(x => x.Length > 0));
            }
            var list = await app.ClubWatch.List(null, null, false);
            if (!Active()) return;
            app.LiveSignal(list.Live.Count > 0);
            bool changed = false;
            // The Watch indicator covers the entire feed. Alerts and streams stay private to our games.
            foreach (var m in list.Live.Where(item => item.Mine))
            {
                string link = $"/matches/{m.MatchId}/live{(m.TeamId == null ? "" : $"?team={m.TeamId}")}";
                if (!followed.ContainsKey(m.MatchId)) Follow(m, link);
                if (told.Add(m.MatchId))
                {
                    changed = true;
                    Notices.Add($"Match started: {m.HomeName} – {m.AwayName}", link);
                }
            }
            if (changed)
            {
                var keep = string.Join(",", told.Reverse().Take(200));
                await Task.Run(() => ViewerSettings.Store.Save(Key(me), keep));
            }
        }
        catch (Exception) { /* looked at again in 10 s */ }
        finally { if (generation == current) checking = false; }
    }

    void Follow(WatchItem m, string link)
    {
        var stream = app.Live.Watch(m.MatchId);
        followed[m.MatchId] = stream;
        bool Active() => followed.TryGetValue(m.MatchId, out var current) && current == stream;
        uint last = 0;
        bool abandoned = false;
        stream.Frame += f =>
        {
            if (!Active()) return;
            string score = $"{m.HomeName} {f.HomeGoals} – {f.AwayGoals} {m.AwayName}";
            foreach (var e in f.Events)
            {
                if (e.Kind == EventKind.Abandoned) abandoned = true;
                if (e.Tick < last) continue; // (the frames held on joining: told only once)
                string said = e.Kind switch
                {
                    EventKind.Goal => $"Goal! {score}",
                    EventKind.Abandoned => $"Match stopped: {(e.Side == Side.Home ? m.HomeName : m.AwayName)} has fewer than seven Players",
                    EventKind.PhaseChanged => e.Phase switch
                    {
                        Phase.HalfTime => $"Half-time: {score}",
                        Phase.SecondHalf => $"Second half: {score}",
                        Phase.Finished => $"Full time: {score}",
                        _ => null,
                    },
                    _ => null,
                };
                if (said != null && Watching != m.MatchId) Notices.Add(said, link);
            }
            last = Math.Max(last, f.Tick + 1);
            if (f.Phase == Phase.Finished)
            {
                if (!abandoned) app.Analytics?.Played(m, f.HomeMonitoring, f.AwayMonitoring);
                Drop(m.MatchId);
            }
        };
        stream.Ended += _ => { if (Active()) Drop(m.MatchId); };
    }

    void Drop(string matchId)
    {
        if (followed.Remove(matchId, out var s)) Task.Run(s.Dispose);
    }
}
