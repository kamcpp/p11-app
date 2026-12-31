// A side's commands in the Stadium Viewer (step 1.6.6c), as the web's live screen: for the User whose Team plays a live
// Match, its mentality (defensive, balanced, attacking: its tactics sent with it) and a substitution (off from the
// pitch, on from the bench), over SendCommand (ADR-0209); every answer a notification, accepted from a tick or
// rejected with its reason. Nothing waits on the app's thread.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine.UIElements;

public sealed class CommandsPanel : VisualElement
{
    static readonly string[] Mentalities = { "defensive", "balanced", "attacking" };

    readonly ICommandApi commands;
    readonly P11Rest api;
    readonly Func<P11Source> source;
    readonly string matchId, teamId;
    readonly VisualElement body;
    List<PlayerOut> squad = new List<PlayerOut>();
    JObject tactics = new JObject();
    int sent;
    /// <summary>The Players on the pitch the lists were drawn for (P11 todo 1.5.61).</summary>
    string drawnFor;

    public CommandsPanel(ICommandApi commands, P11Rest api, Func<P11Source> source, string matchId, string teamId)
    {
        this.commands = commands;
        this.api = api;
        this.source = source;
        this.matchId = matchId;
        this.teamId = teamId;
        AddToClassList("commands");
        Add(Kit.Text("Commands", "commands-title"));
        body = new VisualElement();
        body.Add(Kit.Wait("Loading the squad…"));
        // (scrolled where the screen is lower than the panel, a phone's)
        var scroll = Kit.Scroll();
        scroll.AddToClassList("panel-scroll");
        scroll.Add(body);
        Add(scroll);
        Load();
    }

    async void Load()
    {
        try
        {
            squad = await api.TeamPlayers(teamId) ?? new List<PlayerOut>();
            tactics = (await api.GetTeam(teamId))?.Tactics as JObject ?? new JObject();
            Draw();
            // the lists follow the pitch: drawn again once the frames show it, and as it changes (P11 todo 1.5.61)
            schedule.Execute(() => { if (Lineup.Key(OnPitch()) != drawnFor) Draw(); }).Every(1000);
        }
        catch (Exception e)
        {
            body.Clear();
            body.Add(Kit.Text(e is ApiException a ? a.Message : e.Message, "error"));
        }
    }

    string Id() => $"{DateTime.UtcNow.Ticks}-{sent++}";

    /// <summary>A mentality sent as its button sends it.</summary>
    public async void Mentality(string mentality)
    {
        tactics["mentality_id"] = mentality;
        await Send(() => commands.SetMentality(matchId, teamId, Id(), tactics.ToString(), mentality));
    }

    /// <summary>The User's Players on the pitch now, by the newest frame (its side the one its squad plays on).</summary>
    HashSet<string> OnPitch() => Lineup.OnPitch(source()?.Latest?.Players, squad.Select(p => p.Id));

    void Draw()
    {
        body.Clear();
        var row = Kit.Row();
        foreach (var m in Mentalities)
        {
            string mentality = m;
            row.Add(Kit.Busy(SportsUI.Words(m), async () =>
            {
                tactics["mentality_id"] = mentality;
                await Send(() => commands.SetMentality(matchId, teamId, Id(), tactics.ToString(), mentality));
            }, outline: true));
        }
        body.Add(row);
        var onPitch = OnPitch();
        drawnFor = Lineup.Key(onPitch);
        string Label(PlayerOut p)
        {
            string shirt = p.ShirtNumber.HasValue ? $"#{p.ShirtNumber} " : "";
            return $"{shirt}{p.FirstName} {p.LastName} ({Fmt.Words(p.RoleId)})";
        }
        var on = squad.Where(p => onPitch.Contains(p.Id)).ToList();
        var bench = squad.Where(p => !onPitch.Contains(p.Id)).ToList();
        var off = new DropdownField("Off", on.Select(Label).ToList(), -1);
        var sub = new DropdownField("On", bench.Select(Label).ToList(), -1);
        // Keep the full role in the popup. On a phone prioritise the selected shirt and name.
        if (Phone.On)
        {
            string Selected(string value)
            {
                int at = value?.LastIndexOf(" (", StringComparison.Ordinal) ?? -1;
                return at < 0 ? value : value.Substring(0, at);
            }
            off.formatSelectedValueCallback = sub.formatSelectedValueCallback = Selected;
        }
        off.AddToClassList("form-field");
        sub.AddToClassList("form-field");
        body.Add(off);
        body.Add(sub);
        body.Add(Kit.Busy("Substitute", async () =>
        {
            int a = off.index, b = sub.index;
            if (a < 0 || b < 0) { Notices.Add("Choose who goes off and who comes on.", error: true); return; }
            await Send(() => commands.Substitute(matchId, teamId, Id(), on[a].Id, bench[b].Id));
            Draw(); // the pitch and the bench as they are now
        }));
        var refresh = Kit.Link("The pitch as it is now", Draw);
        body.Add(refresh);
    }

    static async System.Threading.Tasks.Task Send(Func<System.Threading.Tasks.Task<CommandAnswer>> call)
    {
        try
        {
            var a = await call();
            Notices.Add(a.Accepted ? $"Command accepted: from tick {a.AppliesAtTick}" : $"Command rejected: {a.Reason}", error: !a.Accepted);
        }
        catch (Exception e) { Notices.Add(e is ApiException x ? x.Message : $"The command was not sent: {e.Message}", error: true); }
    }
}
