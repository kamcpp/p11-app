using System;
using System.Collections.Generic;
using System.Linq;
using P11.Protocol;
using UnityEngine;

internal sealed partial class AppAnalytics
{
    string screen;
    float dwell;
    internal float StartupSeconds;
    bool startupReported;
    readonly HashSet<string> played = new(), monitored = new();
    WatchItem selection;
    string mode;
    float loading, watching, buffering;
    int frames;
    bool ready, loaded, half, finished, waiting, disconnected, stalled;

    void FirstSession()
    {
        const string first = "Onboarding:FirstConsentedSession";
        if (PlayerPrefs.HasKey(preference + first)) return;
        Once(first);
        Track("Acquisition:Channel:" + Channel(Application.absoluteURL));
        var campaigns = Resources.Load<TextAsset>("GameAnalytics/Campaigns");
        string campaign = Campaign(Application.absoluteURL, campaigns?.text);
        if (campaign != null) Track("Acquisition:Campaign:" + campaign);
        string store = Application.installerName switch
        {
            "com.android.vending" => "GooglePlay",
            "com.amazon.venezia" => "Amazon",
            "com.sec.android.app.samsungapps" => "GalaxyStore",
            _ => "Unknown"
        };
        Track("Distribution:" + Application.platform + ":" + store);
    }

    // Only campaign slugs explicitly shipped with this build are eligible.
    internal static string Campaign(string url, string allowlist)
    {
        if (string.IsNullOrEmpty(allowlist) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        var query = uri.Query.TrimStart('?').Split('&');
        foreach (var line in allowlist.Split('\n'))
        {
            var slug = line.Trim();
            if (System.Text.RegularExpressions.Regex.IsMatch(slug, @"^[A-Za-z0-9_-]{1,32}\z") &&
                Array.IndexOf(query, "utm_campaign=" + slug) >= 0) return slug;
        }
        return null;
    }

    internal static string Channel(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            foreach (var pair in uri.Query.TrimStart('?').Split('&'))
                switch (pair.ToLowerInvariant())
                {
                    case "utm_medium=organic": return "Organic";
                    case "utm_medium=referral": return "Referral";
                    case "utm_medium=cpc": case "utm_medium=paid": case "utm_medium=display": return "Paid";
                    case "utm_medium=social": return "Social";
                    case "utm_medium=email": return "Email";
                }
        return "Unknown";
    }

    internal void Tick(string page, P11Source source, float seconds)
    {
        if (!Active) return;
        if (!startupReported)
        {
            startupReported = true;
            Track("Performance:TimeToAwakeSeconds", StartupSeconds);
        }
        Screen(page, seconds);
        if (Time.realtimeSinceStartup >= nextLedger) BeginEconomy();
        if (selection == null || page != "Viewer") return;
        if (!ready || source == null) { loading += seconds; return; }
        var frame = source.Displayed;
        bool ended = frame?.Phase == Phase.Finished && !finished;
        Observe(frame?.Phase, seconds, source.Paused, source.Buffering, source.Stalled,
            source.Error != null, ended && source.Events().Any(e => e.Kind == EventKind.Abandoned),
            source.DisplayedHome, source.DisplayedAway);
    }

    internal void Screen(string page, float seconds)
    {
        if (!Active) return;
        if (page != screen)
        {
            if (screen != null) Track("Screen:Seconds:" + screen, dwell);
            screen = page;
            dwell = 0;
            if (page != null)
            {
                Track("Screen:Visit:" + page);
                Once("Feature:FirstVisit:" + page);
            }
        }
        dwell += seconds;
    }

    internal void SelectMatch(WatchItem item)
    {
        if (!Active) return;
        CloseMatch();
        selection = item;
        mode = item.Live ? "Live" : "Replay";
        MatchSelected(item.Live);
    }

    internal void StadiumReady()
    {
        if (!Active || ready || selection == null) return;
        ready = true;
        Track("Performance:StadiumSeconds", loading);
    }

    internal void Observe(Phase? phase, float seconds, bool pausedPlayback, bool filling, bool stall,
        bool error, bool abandoned, SideMonitoring home, SideMonitoring away = null)
    {
        if (!Active || selection == null || finished) return;
        if (error && !disconnected) Track((loaded ? "Match:Disconnected:" : "Match:LoadFailed:") + mode);
        if (stall && !stalled) Track("Match:Stalled:" + mode);
        disconnected = error;
        stalled = stall;
        if (!loaded)
        {
            loading += seconds;
            if (!phase.HasValue) return;
            loaded = true;
            Track("Match:Loaded:" + mode, loading);
        }
        if (phase == Phase.HalfTime && !half)
        {
            half = true;
            Track("Match:HalfTime:" + mode);
        }
        if (phase == Phase.Finished)
        {
            finished = true;
            Track((abandoned ? "Match:Abandoned:" : "Match:FullTime:") + mode);
            if (!abandoned) Played(selection, home, away);
            return;
        }
        if (pausedPlayback || error || !phase.HasValue) return;
        if (filling && !waiting) Track("Match:Buffering:" + mode);
        waiting = filling;
        if (waiting) buffering += seconds;
        else
        {
            watching += seconds;
            frames++;
        }
    }

    void ReportJev(string id, SideMonitoring side)
    {
        // The stream only supplies the manager's own sides. Both can belong to one account.
        if (side == null || side.Calls <= 0 || side.WholeMatch || !monitored.Add(id)) return;
        Track("Jev:Calls", side.Calls);
        Track("Jev:Answered", side.Answered);
        Track("Jev:Used", side.Used);
        Track("Jev:InputTokens", side.InputTokens);
        Track("Jev:CostUSD", side.PriceNanodollars / 1e9f);
        if (side.Answered <= 0) return;
        Track("Jev:MeanMs", side.TookMeanMs);
        Track("Jev:P95Ms", side.TookP95Ms);
    }

    internal void Played(WatchItem item, SideMonitoring home = null, SideMonitoring away = null)
    {
        if (!Active || !item.Mine || !item.Live || string.IsNullOrEmpty(item.MatchId)) return;
        ReportJev(item.MatchId + ":home", home);
        ReportJev(item.MatchId + ":away", away);
        if (!played.Add(item.MatchId)) return;
        Once("Onboarding:FirstMatchPlayed");
        Track(item.Kind switch
        {
            "friendly" => "Friendly:Completed", "cup" => "Competition:CupPlayed",
            "league" => "Competition:LeaguePlayed", _ => "Match:Played"
        });
    }

    internal void CloseMatch()
    {
        if (selection == null) return;
        if (!loaded) Track("Match:ExitDuringLoad:" + mode);
        else
        {
            if (!finished) Track("Match:EarlyExit:" + mode);
            Track("Match:WatchSeconds:" + mode, watching);
            Track("Match:BufferSeconds:" + mode, buffering);
            if (watching > 0) Track("Performance:ViewerFPS:" + mode, frames / watching);
        }
        ResetMatch();
    }

    void ResetMatch()
    {
        selection = null;
        loading = watching = buffering = 0;
        frames = 0;
        ready = loaded = half = finished = waiting = disconnected = stalled = false;
    }

    void EndObservation(bool flush = true)
    {
        if (flush) { Screen(null, 0); CloseMatch(); }
        ResetMatch();
        played.Clear();
        monitored.Clear();
        screen = null;
        dwell = 0;
        ResetEconomy();
    }
}
