// Friendlies sits beside My matches and Watch. Invitations remain available via /invitations.
using System;
using System.Collections.Generic;
using System.Linq;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine.UIElements;

public sealed class InvitationsPage : VisualElement, IReloads
{
    readonly PagePosition position = new();
    readonly P11Rest api;
    readonly P11App app;
    readonly Loaded<List<OwnTeam>> loaded;
    readonly Label pending = Kit.Text("", "pending-replies");

    public InvitationsPage(P11App app)
    {
        this.app = app;
        api = app.Session.Api;
        style.flexGrow = 1;
        pending.style.display = DisplayStyle.None;
        var heading = Head.Of("Matches", null, pending);
        heading.AddToClassList("friendly-head");
        Add(heading);
        Add(app.MatchTabs(1));
        loaded = new Loaded<List<OwnTeam>>(async () => FriendlyDialogs.OwnTeams(await api.ManagerClubs()),
            Build, "Checking teams…");
        Add(loaded);
    }

    internal static bool NeedsReply(MatchOut match, string teamId) =>
        match.Status == "invited" ? match.AwayTeamId == teamId :
        match.Status == "accepted" && (match.HomeTeamId == teamId ? match.HomeConfirmed : match.AwayConfirmed) != true;

    public void Reload() => loaded.Reload("Loading the invitations…");

    VisualElement Build(List<OwnTeam> teams)
    {
        var page = position.Page();
        page.AddToClassList("invitation-page");
        if (teams.Count == 0)
        {
            page.Add(Kit.Text("Finish club setup on Home to arrange a friendly.", "empty"));
            page.Add(Kit.Button("Open Home", () => app.Open("/clubs")));
            UpdateReplies(page, 0);
            return page;
        }

        // Fixture failures can be retried without losing the two setup actions.
        var inbox = new Loaded<List<(OwnTeam team, List<MatchOut> open)>>(async () =>
        {
            var groups = new List<(OwnTeam, List<MatchOut>)>();
            foreach (var team in teams)
                groups.Add((team, Invitations.Open(await api.Fixtures(team.Id, 100), team.Id)));
            return groups;
        }, InvitationsList, "Checking invitations…", "Couldn’t load invitations. You can still arrange a friendly.");

        var options = SportsUI.Group("friendly-options",
            Kit.Button("Invite a team", () => FriendlyDialogs.Invite(api, teams, Reload)),
            Kit.Button("Play a bot now", () => FriendlyDialogs.PlayBot(api, teams, Reload), outline: true));
        SportsUI.Columns(options, 2, 124, 8);
        var arrange = SportsUI.Group("friendly-setup", Kit.Heading("Arrange a friendly",
            ManagerGuide.Friendly.Icon()),
            Kit.Text("Review the cost before confirming.", "muted"), options);
        var side = SportsUI.Group("friendly-side", arrange,
            Kit.Link("Check fixtures  ›", () => app.Open("/matches")));
        page.Add(SportsUI.Split(inbox, side, 61, 850));
        return page;
    }

    void UpdateReplies(VisualElement list, int replies)
    {
        list.RegisterCallbackOnce<AttachToPanelEvent>(_ =>
        {
            pending.text = $"{replies} pending";
            pending.style.display = replies == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            app.InvitationCount(replies);
        });
    }

    VisualElement InvitationsList(List<(OwnTeam team, List<MatchOut> open)> groups)
    {
        var list = new VisualElement { name = "invitations" };
        UpdateReplies(list, groups.Sum(g => g.open.Count(m => NeedsReply(m, g.team.Id))));
        foreach (var (team, open) in groups)
        {
            if (open.Count == 0) continue;
            if (groups.Count > 1) list.Add(Kit.Text(team.Label, "league-summary"));
            foreach (var direction in open.GroupBy(m => m.AwayTeamId == team.Id))
            {
                list.Add(Kit.Heading(direction.Key ? "Received" : "Sent"));
                foreach (var m in direction) list.Add(Invitation(team, m, direction.Key));
            }
        }
        if (list.childCount == 0)
            list.Add(SportsUI.Group("invitation-empty", P11Icons.Of(P11Icons.Invitations, 32),
                Kit.Text("No open invitations", "heading"),
                Kit.Text("Invitations you send or receive will appear here.", "muted")));
        return list;
    }

    VisualElement Invitation(OwnTeam team, MatchOut match, bool received)
    {
        string when = match.Asap == true ? "As soon as both confirm" : Fmt.LocalTime(match.KickoffAt);
        string state = match.Status == "invited" ? (received ? "Invitation received" : "Awaiting reply")
            : NeedsReply(match, team.Id) ? "Confirm kick-off" : "Waiting for their confirmation";
        var copy = SportsUI.Group("invitation-copy", Kit.Text(received ? match.HomeName : match.AwayName, "player-name"),
            Kit.Text(string.IsNullOrEmpty(when) ? state : $"{when} · {state}", "muted"));
        var actions = SportsUI.Group("invitation-actions");
        TeamPage.FriendlyActions(api, Reload, actions, match, team.Id, team.ClubId);
        var summary = new Button { name = "friendly-" + match.Id };
        summary.AddToClassList("invitation-summary");
        summary.Add(P11Icons.Of(P11Icons.Invitations, 20));
        summary.Add(copy);
        var arrow = P11Icons.Of("down", 16);
        arrow.AddToClassList("invitation-arrow");
        summary.Add(arrow);
        var row = SportsUI.Group("match-row", summary, actions);
        row.AddToClassList("invitation");
        // Start compact on phones. A manager's explicit choice survives rotation.
        bool? expanded = null;
        void Show(bool value)
        {
            row.EnableInClassList("expanded", value);
            actions.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            summary.tooltip = value ? "Hide invitation actions" : "Show invitation actions";
        }
        summary.clicked += () =>
        {
            expanded = !row.ClassListContains("expanded");
            Show(expanded.Value);
        };
        row.RegisterCallback<GeometryChangedEvent>(e => Show(expanded ?? e.newRect.width >= 620));
        return row;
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
                int n = (await api.Fixtures(teamId, 100))?.Count(m => NeedsReply(m, teamId)) ?? 0;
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
