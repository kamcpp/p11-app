// Each step of the User's friendlies between Clubs told (P11 todo 1.5.63, ADR-0383; email later), as the web's
// FriendlyWatcher: its Teams' friendlies looked at every 15 s, each change a notification opening its Team; what was
// seen kept for the account on the device.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using P11.Protocol;
using UnityEngine.UIElements;

public sealed class FriendlyWatcher : VisualElement
{
    readonly P11App app;
    Dictionary<string, FriendlySeen> seen;
    string account, looked;
    bool looking;

    /// <summary>How many invitations wait for an answer over all the User's Teams, as last looked at: the number on the
    /// menu's Invitations and on More (P11 todo 2.25).</summary>
    public static int Waiting { get; private set; }
    public static event Action WaitingChanged;

    public static void Tell(int waiting)
    {
        if (Waiting == waiting) return;
        Waiting = waiting;
        WaitingChanged?.Invoke();
    }

    public FriendlyWatcher(P11App app)
    {
        this.app = app;
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        schedule.Execute(Look).Every(15000);
        // signed in: looked at once, not up to 15 s later
        schedule.Execute(() =>
        {
            var me = string.IsNullOrEmpty(app.Session?.AccessToken) ? null : app.Session.Me?.Id;
            if (me == looked || looking) return;
            looked = me;
            Look();
        }).Every(1000);
    }

    /// <summary>Signed out or another account: nothing kept any more.</summary>
    public void Forget()
    {
        seen = null;
        account = looked = null;
        Tell(0);
    }

    static string Key(string account) => $"seen friendlies {account}";

    /// <summary>Each of the User's Teams whose fit Players drop under 16: one notification, until it has 16 again (P11
    /// ADR-0396), as the web's.</summary>
    static async Task LookAtFitness(P11Session session, string me)
    {
        string key = $"warned fitness {me}";
        var kept = await Task.Run(() => ViewerSettings.Store.Load(key));
        var warned = string.IsNullOrEmpty(kept) ? new HashSet<string>() : JsonConvert.DeserializeObject<HashSet<string>>(kept);
        var now = new HashSet<string>();
        foreach (var club in await session.Api.MyClubs() ?? new List<P11.Protocol.Rest.ClubOut>())
            foreach (var t in club.Teams ?? new List<P11.Protocol.Rest.TeamSummary>())
            {
                var team = await session.Api.GetTeam(t.Id);
                if (team == null) continue;
                var w = Fitness.Warning(team.Name, team.Fit ?? 0, team.Squad ?? 0);
                if (w == null) continue;
                now.Add(team.Id);
                if (!warned.Contains(team.Id))
                {
                    bool shortHanded = (team.Fit ?? 0) < Fitness.FieldNeeds;
                    // The full advisory remains in the bell and on the team's pages.
                    Notices.Add(w, $"/teams/{team.Id}", error: shortHanded, announce: shortHanded);
                }
            }
        var keep = JsonConvert.SerializeObject(now);
        await Task.Run(() => ViewerSettings.Store.Save(key, keep));
    }

    async void Look()
    {
        var session = app.Session;
        var me = session?.Me?.Id;
        if (session == null || string.IsNullOrEmpty(session.AccessToken) || me == null || looking) return;
        looking = true;
        try
        {
            if (account != me)
            {
                account = me;
                var kept = await Task.Run(() => ViewerSettings.Store.Load(Key(me)));
                seen = string.IsNullOrEmpty(kept) ? null : JsonConvert.DeserializeObject<Dictionary<string, FriendlySeen>>(kept);
            }
            bool first = seen == null;
            var now = new Dictionary<string, FriendlySeen>();
            int waiting = 0;
            foreach (var club in await session.Api.MyClubs() ?? new List<P11.Protocol.Rest.ClubOut>())
                foreach (var team in club.Teams ?? new List<P11.Protocol.Rest.TeamSummary>())
                    foreach (var m in await session.Api.Fixtures(team.Id, 50) ?? new List<P11.Protocol.Rest.MatchOut>())
                    {
                        if (!Friendlies.BetweenClubs(m)) continue;
                        if (m.Status == "invited") waiting++;
                        string key = $"{m.Id}/{team.Id}";
                        var news = first ? null : Friendlies.News(seen.TryGetValue(key, out var was) ? was : null, m, team.Id);
                        if (news != null) Notices.Add(news, $"/teams/{team.Id}");
                        now[key] = FriendlySeen.Of(m);
                    }
            // signed out, or another User, meanwhile
            if (app.Session?.Me?.Id != me) return;
            seen = now;
            Tell(waiting);
            var keep = JsonConvert.SerializeObject(now);
            await Task.Run(() => ViewerSettings.Store.Save(Key(me), keep));
            await LookAtFitness(session, me);
        }
        catch (Exception)
        {
            // looked at again in 15 s
        }
        finally
        {
            looking = false;
        }
    }
}
