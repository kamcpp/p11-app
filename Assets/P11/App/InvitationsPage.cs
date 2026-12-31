// A Team's friendly invitations (P11 todo 1.5.71, ADR-0397), as the web's: their own page in the left menu (after
// Watch, before Clubs), all the User's Teams' received and sent with their actions; the same at the top of each Team's
// Matches page; and a count on the Team's card on the Clubs page while any wait for an answer.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine.UIElements;

public sealed class InvitationsPage : VisualElement
{
    readonly P11Rest api;
    readonly Loaded<(List<OwnTeam> own, List<(TeamOut team, List<MatchOut> fixtures)> teams)> loaded;

    public InvitationsPage(P11App app)
    {
        api = app.Session.Api;
        style.flexGrow = 1;
        loaded = new Loaded<(List<OwnTeam>, List<(TeamOut, List<MatchOut>)>)>(Load, Build, "Loading the invitations…");
        Add(loaded);
    }

    async Task<(List<OwnTeam>, List<(TeamOut, List<MatchOut>)>)> Load()
    {
        var all = new List<(TeamOut, List<MatchOut>)>();
        var clubs = await api.MyClubs() ?? new List<ClubOut>();
        foreach (var club in clubs)
            foreach (var t in club.Teams ?? new List<TeamSummary>())
                if (await api.GetTeam(t.Id) is TeamOut team)
                    all.Add((team, await api.Fixtures(t.Id, 100) ?? new List<MatchOut>()));
        return (FriendlyDialogs.OwnTeams(clubs), all);
    }

    void Reload() => loaded.Reload("Loading the invitations…");

    VisualElement Build((List<OwnTeam> own, List<(TeamOut team, List<MatchOut> fixtures)> teams) d)
    {
        var (own, teams) = d;
        var page = Kit.Page();
        page.AddToClassList("invitation-page");
        var head = Head.Of("Invitations", null);
        head.AddToClassList("invitation-head");
        page.Add(head);
        // a friendly invited from here too, as on the Clubs page (kam, 2026-12-30)
        if (own.Count > 0)
        {
            var invite = Kit.Row(Kit.Button("Invite for friendly", () => FriendlyDialogs.Invite(api, own, Reload)));
            invite.name = "invitations-friendly";
            head.Add(invite);
        }
        if (teams.All(t => Invitations.Open(t.fixtures, t.team.Id).Count == 0))
        {
            var empty = SportsUI.Group("invitation-empty", P11Icons.Of(P11Icons.Invitations, 54),
                Kit.Text("No open invitations", "heading"), Kit.Text("No pending friendlies sent or received.", "muted"));
            FootballArt.Pitch(empty);
            page.Add(empty);
        }
        foreach (var (team, fixtures) in teams)
            if (Section(api, team, fixtures, Reload, showTeam: true) is VisualElement s) page.Add(s);
        return page;
    }

    /// <summary>A Team's open invitations, received then sent, each with its actions; null when none is open.</summary>
    public static VisualElement Section(P11Rest api, TeamOut team, List<MatchOut> fixtures, Action reload, bool showTeam = false)
    {
        var open = Invitations.Open(fixtures, team.Id);
        if (open.Count == 0) return null;
        var section = new VisualElement();
        section.name = "invitations";
        section.Add(Kit.Heading(showTeam ? team.Name : "Invitations"));
        foreach (var m in open)
        {
            var row = new VisualElement();
            row.AddToClassList("match-row");
            row.AddToClassList("invitation");
            var text = new VisualElement { style = { flexGrow = 1 } };
            text.Add(Kit.Text(m.AwayTeamId == team.Id ? $"From {m.HomeName}" : $"To {m.AwayName}", "player-name"));
            text.Add(Kit.Text($"{(m.Asap == true ? "as soon as both confirm" : Fmt.LocalTime(m.KickoffAt))}: {Friendlies.State(m, team.Id)}", "muted"));
            row.Add(text);
            var actions = showTeam ? SportsUI.Group("invitation-actions") : row;
            TeamPage.FriendlyActions(api, reload, actions, m, team);
            if (showTeam && actions.childCount > 0) row.Add(actions);
            section.Add(row);
        }
        return section;
    }

    /// <summary>A Team's count of invitations waiting for an answer, on its Club card; empty while none waits.</summary>
    public static Label Count(P11Rest api, string teamId)
    {
        var count = Kit.Text("", "invitation-count");
        count.style.display = DisplayStyle.None;
        Fill();
        return count;

        async void Fill()
        {
            try
            {
                int n = Invitations.Waiting(await api.Fixtures(teamId, 100));
                if (n == 0) return;
                count.text = n == 1 ? "1 invitation" : $"{n} invitations";
                count.style.display = DisplayStyle.Flex;
            }
            catch (Exception)
            {
                // no count: the card as before
            }
        }
    }
}
