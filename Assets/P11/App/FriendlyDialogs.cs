// The friendly dialogs, from the top bar (P11 todos 1.5.74, 2.13), as the web's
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

    internal static void Quote(PaymentDialog dialog, P11Rest api, string what, string clubId) =>
        dialog.Quote(async () => Payment.Priced(api, what, Payment.PriceOf(await api.Prices(), "extra_friendly"), clubId));

    /// <summary>"Play Against Bot": a friendly against a Bot a minute from now, the Bot's mean Condition the chosen Team's
    /// own by default, 10% to 100% (P11 ADR-0376). With one Team given no chooser shows.</summary>
    public static void PlayBot(P11Rest api, List<OwnTeam> teams, Action done)
    {
        if (teams == null || teams.Count == 0) return;
        var team = teams[0];
        var condition = new TextField("The Bot's mean Condition (%)");
        condition.AddToClassList("form-field");
        PaymentDialog dialog = null;
        const string hint = "From 10% to 100%; your Team's mean by default.";
        var help = Kit.Text(hint, "muted");
        int revision = 0;
        condition.RegisterValueChangedCallback(_ =>
        {
            // Typing (even clearing the field) supersedes a pending default.
            revision++;
            help.style.display = DisplayStyle.Flex;
            help.text = hint;
        });
        async Task MeanOf(OwnTeam t)
        {
            int version = ++revision;
            condition.SetValueWithoutNotify("");
            help.style.display = DisplayStyle.Flex;
            help.text = "Loading your Team’s mean…";
            List<PlayerOut> players;
            try { players = await api.TeamPlayers(t.Id); }
            catch (Exception) { players = null; }
            if (version != revision || dialog.parent == null) return;
            if (players == null)
            {
                help.text = "Couldn’t load the mean. Enter 10% to 100%.";
                return;
            }
            var mean = BotCondition.MeanPercent(players.Select(p => p.Condition));
            condition.SetValueWithoutNotify(mean.ToString(CultureInfo.InvariantCulture));
            help.text = hint;
            dialog.ClearValidation();
        }
        var fields = new List<VisualElement>();
        if (teams.Count > 1)
            fields.Add(Chooser(teams, t =>
            {
                team = t;
                Quote(dialog, api, "A friendly against a Bot", t.ClubId);
                _ = MeanOf(t);
            }));
        fields.Add(SportsUI.Group("guide-line", Kit.Text("A friendly against a Bot, a minute from now.", "wrap"), ManagerGuide.Bot.Icon()));
        fields.Add(condition);
        fields.Add(help);
        var (jev, aboutJev) = TeamPage.JevField(false);
        fields.Add(jev);
        fields.Add(aboutJev);
        dialog = PaymentDialog.ShowForm("Play Against Bot", fields, null, () =>
        {
            var mean = BotCondition.Of(condition.value);
            if (mean == null)
            {
                if (!string.IsNullOrEmpty(condition.value)) help.style.display = DisplayStyle.None;
                throw new FieldError(condition, "Enter a whole number from 10 to 100.");
            }
            return new FriendlyIn { TeamId = team.Id, Opponent = "bot", BotCondition = mean, Jev = jev.value };
        }, async request =>
        {
            dialog.Jev = request.Jev;
            var r = await api.CreateFriendly(request);
            api.Lifetime.ThrowIfCancellationRequested();
            // its notification opens its viewer for the minute before the kick-off (kam)
            if (r.Status == 201 && MatchOut.FromJson(r.Body) is MatchOut m)
                Notices.Add("Friendly against a Bot made: kick-off in a minute", $"/matches/{m.Id}/live?team={request.TeamId}");
            return r;
        }, api, done);
        dialog.CompletedEvent = "Friendly:BotRequested";
        dialog.ReviewContext = () => $"{team.Label} vs Bot · {condition.value}% condition\nKick-off in a minute · External model {(jev.value ? "on" : "off")}\nPaid by {team.ClubName}.";
        Quote(dialog, api, "A friendly against a Bot", team.ClubId);
        _ = MeanOf(team);
    }

    /// <summary>"Invite For Friendly": another Club's Team of the same kind, chosen in the Club Finder for the chosen Team
    /// (never a typed id), at a time or as soon as both confirm (P11 ADR-0382). Both sides always show: the home Club,
    /// the inviter, is locked when it is known (one Team given), else chosen (kam, 2026-12-30).</summary>
    public static void Invite(P11Rest api, List<OwnTeam> teams, Action done)
    {
        if (teams == null || teams.Count == 0) return;
        var team = teams[0];
        FinderRow other = null;
        PaymentDialog dialog = null;
        Button choose = null;
        choose = Kit.Button("Choose a Club", async () =>
        {
            var home = team;
            var picked = await ClubFinderDialog.Show(api, home.Id);
            if (picked == null || home != team || dialog.parent == null) return;
            other = picked;
            dialog.ClearValidation();
            choose.text = $"{picked.Name} ({picked.City})";
        }, outline: true);
        var (asap, at, read) = TeamPage.KickoffFields();
        var fields = new List<VisualElement>();
        fields.Add(Chooser(teams, t =>
        {
            team = t;
            Quote(dialog, api, "A friendly against another Team", t.ClubId);
            // the opponent is chosen for a Team's kind: chosen again
            other = null;
            choose.text = "Choose a Club";
        }, "Home Club (inviter)"));
        var away = new VisualElement { name = "away-club" };
        away.AddToClassList("form-field");
        away.Add(new Label("Away Club"));
        away.Add(choose);
        var (jev, aboutJev) = TeamPage.JevField(false);
        fields.AddRange(new VisualElement[] { away, asap, at, jev, aboutJev,
            SportsUI.Group("guide-line", Kit.Text("Your club pays when you send the invitation. Withdrawing costs your fee.", "wrap"), ManagerGuide.Withdraw.Icon()) });
        dialog = PaymentDialog.ShowForm("Invite For Friendly", fields, null, () =>
        {
            if (string.IsNullOrWhiteSpace(other?.TeamId)) throw new FieldError(away, "Choose an away Club.");
            var (kickoff, soon) = read();
            return new FriendlyIn
            {
                TeamId = team.Id, Opponent = "team", OpponentTeamId = other.TeamId, KickoffAt = kickoff, Asap = soon, Jev = jev.value,
            };
        }, async request =>
        {
            dialog.Jev = request.Jev;
            return await api.CreateFriendly(request);
        }, api, done);
        dialog.CompletedEvent = "Friendly:InvitationSent";
        dialog.ReviewContext = () =>
        {
            string time = asap.value ? "As soon as both confirm" : at.value + " local time";
            string otherSide = other.Mine == true ? $"\n{other.Name} also pays {Fmt.Tokens(dialog.QuotedPrice)} immediately." :
                "\nThe other side pays on confirmation.";
            return $"{team.Label} vs {other.Name}\n{time} · External model {(jev.value ? "on" : "off")}\nPaid by {team.ClubName}." + otherSide;
        };
        Quote(dialog, api, "A friendly against another Team", team.ClubId);
    }
}
