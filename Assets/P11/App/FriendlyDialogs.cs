// The friendly dialogs, from a Team's Matches page or the Clubs page (P11 todo 1.5.74), as the web's
// friendly_dialogs.dart: "Play Against Bot" and "Invite For Friendly", each choosing first, on top, one of the User's
// own Teams (never another User's), then the opponent; each paid from the chosen Team's Club (P11 ADR-0380).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine.UIElements;

/// <summary>One of the User's own Teams to play a friendly with.</summary>
public sealed class OwnTeam
{
    public string Id, Name, ClubId, ClubName;

    /// <summary>As the chooser lists it: the Team, and its Club when its name is not the Club's.</summary>
    public string Label => Name == ClubName ? Name : $"{Name} ({ClubName})";

    public static OwnTeam Of(TeamOut t) => new OwnTeam { Id = t.Id, Name = t.Name, ClubId = t.ClubId, ClubName = t.Name };
}

public static class FriendlyDialogs
{
    /// <summary>Every Team of the User's own Clubs, a youth team said so.</summary>
    public static List<OwnTeam> OwnTeams(IEnumerable<ClubOut> clubs) =>
        (clubs ?? Enumerable.Empty<ClubOut>()).SelectMany(c => (c.Teams ?? new List<TeamSummary>()).Select(t => new OwnTeam
        {
            Id = t.Id,
            Name = t.Kind == "youth" ? $"{t.Name} (youth team)" : t.Name,
            ClubId = c.Id,
            ClubName = c.Name,
        })).ToList();

    /// <summary>The chooser on top of a friendly's dialog: one of the User's own Teams, never another User's; locked when
    /// there is only one it can be.</summary>
    static DropdownField Chooser(List<OwnTeam> teams, Action<OwnTeam> chosen, string label = "Your Team")
    {
        var d = new DropdownField(label, teams.Select(t => t.Label).ToList(), 0) { name = "own-team" };
        d.AddToClassList("form-field");
        d.SetEnabled(teams.Count > 1);
        d.RegisterValueChangedCallback(_ => { if (d.index >= 0 && d.index < teams.Count) chosen(teams[d.index]); });
        return d;
    }

    static Payment Pay(P11Rest api, string what, OwnTeam team) => new Payment(api, new[] { (what, 60L) }, team.ClubId);

    /// <summary>"Play Against Bot": a friendly against a Bot a minute from now, the Bot's mean Condition the chosen Team's
    /// own by default, 10% to 100% (P11 ADR-0376). With one Team given no chooser shows.</summary>
    public static async void PlayBot(P11Rest api, List<OwnTeam> teams, Action done)
    {
        if (teams == null || teams.Count == 0) return;
        var team = teams[0];
        var condition = new TextField("The Bot's mean Condition (%)");
        condition.AddToClassList("form-field");
        async Task MeanOf(OwnTeam t)
        {
            var players = await api.TeamPlayers(t.Id) ?? new List<PlayerOut>();
            condition.value = BotCondition.MeanPercent(players.Select(p => p.Condition)).ToString(CultureInfo.InvariantCulture);
        }
        await MeanOf(team);
        PaymentDialog dialog = null;
        var fields = new List<VisualElement>();
        if (teams.Count > 1)
            fields.Add(Chooser(teams, async t =>
            {
                team = t;
                dialog?.Use(Pay(api, "A friendly against a Bot", t));
                await MeanOf(t);
            }));
        fields.Add(Kit.Text("A friendly against a Bot, a minute from now."));
        fields.Add(condition);
        fields.Add(Kit.Text("From 10% to 100%; your Team's mean by default.", "muted"));
        dialog = PaymentDialog.Show("Play Against Bot", fields, Pay(api, "A friendly against a Bot", team), async () =>
        {
            var mean = BotCondition.Of(condition.value)
                ?? throw new ApiException(400, "invalid_condition", "The Bot's mean Condition is from 10% to 100%");
            var r = await api.CreateFriendly(new FriendlyIn { TeamId = team.Id, Opponent = "bot", BotCondition = mean });
            // its notification opens its viewer for the minute before the kick-off (kam)
            if (r.Status == 201 && MatchOut.FromJson(r.Body) is MatchOut m)
                Notices.Add("Friendly against a Bot made: kick-off in a minute", $"/matches/{m.Id}/live?team={team.Id}");
            return r;
        }, api, done);
    }

    /// <summary>"Invite For Friendly": another Club's Team of the same kind, chosen in the Club Finder for the chosen Team
    /// (never a typed id), at a time or as soon as both confirm (P11 ADR-0382). Both sides always show: the home Club,
    /// the inviter, is locked when it is known (one Team given), else chosen (kam, 2026-12-30).</summary>
    public static void Invite(P11Rest api, List<OwnTeam> teams, Action done)
    {
        if (teams == null || teams.Count == 0) return;
        var team = teams[0];
        FinderRow other = null;
        Button choose = null;
        choose = Kit.Button("Choose a Club", async () =>
        {
            var picked = await ClubFinderDialog.Show(api, team.Id);
            if (picked == null) return;
            other = picked;
            choose.text = $"{picked.Name} ({picked.City})";
        }, outline: true);
        var (asap, at, read) = TeamPage.KickoffFields();
        PaymentDialog dialog = null;
        var fields = new List<VisualElement>();
        fields.Add(Chooser(teams, t =>
        {
            team = t;
            dialog?.Use(Pay(api, "A friendly against another Team", t));
            // the opponent is chosen for a Team's kind: chosen again
            other = null;
            choose.text = "Choose a Club";
        }, "Home Club (inviter)"));
        var away = new VisualElement { name = "away-club" };
        away.AddToClassList("form-field");
        away.Add(new Label("Away Club"));
        away.Add(choose);
        fields.AddRange(new VisualElement[] { away, asap, at });
        dialog = PaymentDialog.Show("Invite For Friendly", fields, Pay(api, "A friendly against another Team", team), async () =>
        {
            if (other == null) throw new ApiException(400, "no_opponent", "Choose the away Club in the Club Finder");
            var (kickoff, soon) = read();
            return await api.CreateFriendly(new FriendlyIn
                { TeamId = team.Id, Opponent = "team", OpponentTeamId = other.TeamId, KickoffAt = kickoff, Asap = soon });
        }, api, done);
    }
}
