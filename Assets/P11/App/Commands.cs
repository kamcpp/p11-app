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
    readonly ScrollView scroll;
    List<PlayerOut> squad = new List<PlayerOut>();
    /// <summary>The Players the Match was started with, the only ones who can come on (P11 todo 2.32b); null not known.</summary>
    List<string> entered;
    JObject tactics = new JObject();
    int sent;
    readonly Action saved;
    /// <summary>The Players on the pitch the lists were drawn for (P11 todo 1.5.61).</summary>
    string drawnFor;
    PlayerPick off, sub;
    /// <summary>The texts for Jev, once it is seen to play the side (P11 todo 2.9b).</summary>
    PlayerTexts.InMatch texts;

    public CommandsPanel(ICommandApi commands, P11Rest api, Func<P11Source> source, string matchId, string teamId, Action saved = null)
    {
        this.commands = commands;
        this.api = api;
        this.source = source;
        this.matchId = matchId;
        this.teamId = teamId;
        this.saved = saved;
        AddToClassList("commands");
        Add(SportsUI.Group("guide-line", Kit.Text("Commands", "commands-title"), ManagerGuide.Commands.Icon()));
        body = new VisualElement();
        body.Add(Kit.Wait("Loading the squad…"));
        // (scrolled where the screen is lower than the panel, a phone's)
        var scroll = Kit.Scroll();
        scroll.AddToClassList("panel-scroll");
        scroll.Add(body);
        this.scroll = scroll;
        Add(scroll);
        Load();
    }

    async void Load()
    {
        try
        {
            squad = await api.TeamPlayers(teamId) ?? new List<PlayerOut>();
            tactics = (await api.GetTeam(teamId))?.Tactics as JObject ?? new JObject();
            await ReadEntered();
            Draw();
            // the lists follow the pitch: drawn again once the frames show it, and as it changes (P11 todo 1.5.61)
            schedule.Execute(() =>
            {
                if (Lineup.Key(OnPitch()) != drawnFor)
                {
                    Draw();
                    // (opened as it kicked off, before its start was logged)
                    if (entered == null) ReadEntered(Draw);
                }
                off?.Refresh();
                sub?.Refresh();
                texts?.Player.Refresh();
                if (texts == null && Own() != null) AddTexts();
            }).Every(1000);
        }
        catch (Exception e)
        {
            body.Clear();
            body.Add(Kit.Text(e is ApiException a ? a.Message : e.Message, "error"));
        }
    }

    bool checking;
    async System.Threading.Tasks.Task ReadEntered()
    {
        if (checking) return;
        checking = true;
        try { entered = (await api.LiveMatch(matchId))?.Entered is { Count: > 0 } ids ? ids : null; }
        catch (Exception e) { UnityEngine.Debug.Log($"[p11] The Players entered not read: {e.Message}"); }
        finally { checking = false; }
    }

    async void ReadEntered(Action then)
    {
        await ReadEntered();
        if (entered != null) then();
    }

    /// <summary>Monitoring of the User's side: only its own is received, and only if Jev plays it.</summary>
    SideMonitoring Own() => source()?.HomeMonitoring ?? source()?.AwayMonitoring;

    /// <summary>Apart from the lists drawn anew as the pitch changes, so nothing being written is lost.</summary>
    void AddTexts()
    {
        texts = new PlayerTexts.InMatch(squad, Now, () => Own()?.Texts, async told =>
        {
            if (source()?.Delayed == true || api.Lifetime.IsCancellationRequested) return;
            // a permanent one is kept with the Club too
            if (told.Lasts == TextLasts.Permanent)
            {
                try
                {
                    await api.SetPlayerText(told.PlayerId, new TextIn { Text = told.Text });
                    if (!api.Lifetime.IsCancellationRequested && !string.IsNullOrWhiteSpace(told.Text)) saved?.Invoke();
                }
                catch (Exception e) { if (!api.Lifetime.IsCancellationRequested) Notices.Add(e is ApiException x ? x.Message : $"The text was not saved: {e.Message}", error: true); return; }
            }
            await Send("Jev:Instruction", "Player instruction accepted.", () => commands.SetPlayerText(matchId, teamId, Id(), told.PlayerId, told.Text, told.Lasts));
        });
        scroll.Add(texts);
    }

    string Id() => $"{DateTime.UtcNow.Ticks}-{sent++}";

    /// <summary>A mentality sent as its button sends it.</summary>
    public async void Mentality(string mentality)
    {
        tactics["mentality_id"] = mentality;
        await Send("Manager:Mentality", $"{SportsUI.Words(mentality)} mentality accepted.", () => commands.SetMentality(matchId, teamId, Id(), tactics.ToString(), mentality));
    }

    /// <summary>The User's Players on the pitch now, by the newest frame (its side the one its squad plays on).</summary>
    HashSet<string> OnPitch() => Lineup.OnPitch(source()?.Latest?.Players, squad.Select(p => p.Id));

    /// <summary>A Player's Stamina and Condition now: the newest frame's on the pitch; on the bench its Stamina full, as a
    /// substitute comes on, and its Condition as the squad was read.</summary>
    (float?, float?) Now(PlayerOut player)
    {
        var p = source()?.Latest?.Players.Find(q => q.PlayerId == player.Id);
        if (p != null) return (p.StaminaUnavailable ? null : p.Stamina, p.ConditionUnavailable ? null : p.Condition);
        return (1f, string.IsNullOrEmpty(player.Condition) ? null : (float?)Fmt.Billionths(player.Condition));
    }

    HashSet<string> Replaced() => new HashSet<string>((source()?.ReceivedEvents() ?? Array.Empty<MatchEvent>())
        .Where(e => e.Kind == EventKind.Substitution).Select(e => e.PlayerOff));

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
                await Send("Manager:Mentality", $"{SportsUI.Words(mentality)} mentality accepted.", () => commands.SetMentality(matchId, teamId, Id(), tactics.ToString(), mentality));
            }, outline: true));
        }
        body.Add(Kit.Heading("Mentality", ManagerGuide.LiveMentality.Icon()));
        body.Add(row);
        var onPitch = OnPitch();
        drawnFor = Lineup.Key(onPitch);
        var on = squad.Where(p => onPitch.Contains(p.Id)).ToList();
        if (entered == null || on.Count == 0)
        {
            off = sub = null;
            body.Add(Kit.Text(entered == null ? "Match roster unavailable. Retry to check eligible substitutes." :
                "Waiting for the players on the pitch…", "player-text-note"));
            if (entered == null) body.Add(Kit.Busy("Retry roster", async () => { await ReadEntered(); Draw(); }, outline: true));
            return;
        }
        var gone = Replaced();
        var bench = squad.Where(p => Lineup.Eligible(entered, onPitch, gone, p.Id)).ToList();
        off = new PlayerPick("Off", on, Now, off?.Chosen?.Id);
        sub = new PlayerPick("On", bench, Now, sub?.Chosen?.Id);
        // one's cards at a time, so the panel stays low
        PlayerPick goes = off, comes = sub;
        goes.Toggled += open => { if (open) comes.Show(false); };
        comes.Toggled += open => { if (open) goes.Show(false); };
        body.Add(Kit.Heading("Substitution", ManagerGuide.Subs.Icon()));
        body.Add(off);
        body.Add(sub);
        var left = squad.Where(p => !onPitch.Contains(p.Id) && !Lineup.CanComeOn(entered, p.Id)).Select(p => p.LastName).ToList();
        if (left.Count > 0)
        {
            var why = Kit.Text(Lineup.NotEntered(left), "player-text-note");
            why.enableRichText = false;
            body.Add(why);
        }
        if (squad.Any(p => gone.Contains(p.Id)))
            body.Add(Kit.Text("Players already taken off cannot return.", "player-text-note"));
        if (bench.Count == 0)
        {
            body.Add(Kit.Text("No eligible substitutes left.", "player-text-note"));
            return;
        }
        var review = Kit.Busy("Review substitution", async () =>
        {
            var a = goes.Chosen;
            var b = comes.Chosen;
            if (a == null || b == null) return;
            var match = source();
            bool Eligible()
            {
                var current = OnPitch();
                return match != null && match == source() && match.InstanceId == matchId && !match.Ended &&
                    !match.Replaying && match.Latest?.Phase != Phase.Finished &&
                    current.Contains(a.Id) && Lineup.Eligible(entered, current, Replaced(), b.Id);
            }
            if (Eligible())
            {
                string Name(PlayerOut p) => (p.ShirtNumber.HasValue ? $"#{p.ShirtNumber} " : "") +
                    $"{p.FirstName} {p.LastName}".Trim();
                if (!await ConfirmDialog.Ask("Make this substitution?",
                    $"Off   {Name(a)}\nOn   {Name(b)}\n\nAt the next stoppage. A player taken off cannot return.",
                    "Substitute", "Go back")) return;
                if (panel == null) return;
            }
            // The match continues during review. Never apply the pair to a different lineup.
            if (!Eligible() || goes != off || comes != sub || a != goes.Chosen || b != comes.Chosen)
            {
                Notices.Add("The lineup changed. Check your substitution again.", error: true);
                Draw();
                return;
            }
            await Send("Manager:Substitution", "Substitution accepted. Watch for the next stoppage.", () => commands.Substitute(matchId, teamId, Id(), a.Id, b.Id));
            off = sub = null;
            Draw();
        });
        void Ready() => review.SetEnabled(goes.Chosen != null && comes.Chosen != null);
        goes.Picked += _ => Ready();
        comes.Picked += _ => Ready();
        Ready();
        body.Insert(body.IndexOf(sub) + 1, review);
        var refresh = Kit.Link("The pitch as it is now", Draw);
        body.Add(refresh);
    }

    async System.Threading.Tasks.Task Send(string action, string confirmation, Func<System.Threading.Tasks.Task<CommandAnswer>> call)
    {
        try
        {
            if (api.Lifetime.IsCancellationRequested || source()?.Delayed == true) return;
            var analytics = AppAnalytics.For(api);
            analytics?.Track(action + ":Submitted");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var a = await call();
            if (analytics != null && analytics == AppAnalytics.For(api))
            {
                analytics.Track(action + (a.Accepted ? ":Accepted" : ":Rejected"));
                analytics.Track(action + ":ResponseMs", (float)clock.Elapsed.TotalMilliseconds);
            }
            if (api.Lifetime.IsCancellationRequested) return;
            var reason = a.Reason?.IndexOf("Jev", StringComparison.OrdinalIgnoreCase) >= 0
                ? "Player instructions are unavailable for this side." : a.Reason;
            Notices.Add(a.Accepted ? confirmation : $"Command rejected: {reason}", error: !a.Accepted);
        }
        catch (Exception e)
        {
            AppAnalytics.For(api)?.Track(action + ":Failed");
            if (!api.Lifetime.IsCancellationRequested)
                Notices.Add(e is ApiException x ? x.Message : $"The command was not sent: {e.Message}", error: true);
        }
    }
}
