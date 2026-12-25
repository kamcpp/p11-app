// What the app shows over the Stadium Viewer (ADR-0294, step 1.6.6a), as the web viewer does: P11's scoreboard
// (flags, names, scorers and minutes, cautions, the score, the clock and phase or the pause counted down, the real
// time, LIVE or REPLAY), the replay's controls (play and pause, 1×, 4× and 16×, the scrubber) and the settings
// (Stamina bars, shirt numbers, names; kept for the account).
using System;
using System.Linq;
using P11.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class ViewerOverlay : VisualElement
{
    readonly Func<P11Source> source;
    readonly VisualElement board, replayBar, settings;
    readonly Label score, clock, how, homeName, awayName, homeScorers, awayScorers, homeCards, awayCards;
    readonly VisualElement homeFlag, awayFlag;
    readonly Button play;
    readonly Button[] speeds = new Button[3];
    readonly Slider scrubber;
    MatchInfo info;
    bool replay;
    long seekAt = -1;
    double seekWhen;

    public ViewerOverlay(Func<P11Source> source)
    {
        this.source = source;
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.left = style.right = style.top = style.bottom = 0;

        board = new VisualElement();
        board.AddToClassList("scoreboard");
        VisualElement Side(bool home, out Label name, out Label scorers, out Label cards, out VisualElement flag)
        {
            var side = new VisualElement();
            side.AddToClassList("sb-side");
            side.AddToClassList(home ? "sb-home" : "sb-away");
            flag = new VisualElement();
            flag.AddToClassList("sb-flagbox");
            var text = new VisualElement();
            text.AddToClassList("sb-text");
            name = new Label();
            name.AddToClassList("sb-name");
            scorers = new Label();
            scorers.AddToClassList("sb-scorers");
            cards = new Label();
            cards.AddToClassList("sb-cards");
            text.Add(name);
            text.Add(scorers);
            text.Add(cards);
            var stripe = new VisualElement();
            stripe.AddToClassList("sb-stripe");
            stripe.AddToClassList(home ? "sb-stripe-home" : "sb-stripe-away");
            if (home)
            {
                side.Add(flag);
                side.Add(text);
                side.Add(stripe);
            }
            else
            {
                side.Add(stripe);
                side.Add(text);
                side.Add(flag);
            }
            return side;
        }
        board.Add(Side(true, out homeName, out homeScorers, out homeCards, out homeFlag));
        var middle = new VisualElement();
        middle.AddToClassList("sb-middle");
        score = new Label("0 – 0");
        score.AddToClassList("sb-score");
        clock = new Label();
        clock.AddToClassList("sb-clock");
        how = new Label();
        how.AddToClassList("sb-how");
        middle.Add(score);
        middle.Add(clock);
        middle.Add(how);
        board.Add(middle);
        board.Add(Side(false, out awayName, out awayScorers, out awayCards, out awayFlag));
        Add(board);

        replayBar = new VisualElement();
        replayBar.AddToClassList("replay-bar");
        play = new Button(() => { if (source() is P11Source s) s.Paused = !s.Paused; }) { text = "❚❚" };
        play.AddToClassList("replay-button");
        replayBar.Add(play);
        uint[] values = { 1, 4, 16 };
        for (int i = 0; i < 3; i++)
        {
            uint v = values[i];
            speeds[i] = new Button(() => { if (source() is P11Source s) s.Speed = v; }) { text = $"{v}×" };
            speeds[i].AddToClassList("replay-speed");
            replayBar.Add(speeds[i]);
        }
        scrubber = new Slider(0, 9000 * 100L) { style = { flexGrow = 1 } };
        scrubber.AddToClassList("replay-scrubber");
        scrubber.RegisterValueChangedCallback(e =>
        {
            // a drag: the replay moved once it settles
            if (source() is P11Source s && Math.Abs(e.newValue - s.AtMs) > 1500)
            {
                seekAt = (long)e.newValue;
                seekWhen = Time.realtimeSinceStartupAsDouble + 0.3;
            }
        });
        replayBar.Add(scrubber);
        Add(replayBar);

        settings = new VisualElement();
        settings.AddToClassList("settings-menu");
        settings.style.display = DisplayStyle.None;
        Add(settings);
        schedule.Execute(Refresh).Every(200);
    }

    /// <summary>A Match opened: its sides, and whether it is a replay.</summary>
    public void Open(MatchInfo m, bool isReplay)
    {
        info = m;
        replay = isReplay;
        homeName.text = m.HomeName;
        awayName.text = m.AwayName;
        homeFlag.Clear();
        homeFlag.Add(TeamFlag.Of(m.HomeCountry, m.HomeFlag, m.HomeTeamId == null));
        awayFlag.Clear();
        awayFlag.Add(TeamFlag.Of(m.AwayCountry, m.AwayFlag, m.AwayTeamId == null));
        replayBar.style.display = isReplay ? DisplayStyle.Flex : DisplayStyle.None;
        seekAt = -1;
    }

    /// <summary>The settings menu, its three switches bound to the viewer and kept for the account.</summary>
    public void ToggleSettings(string account)
    {
        if (settings.style.display == DisplayStyle.Flex)
        {
            settings.style.display = DisplayStyle.None;
            return;
        }
        settings.Clear();
        void Switch(string label, string key, bool now)
        {
            var t = new Toggle(label) { value = now };
            t.AddToClassList("settings-toggle");
            t.RegisterValueChangedCallback(e => ViewerSettings.Set(account, key, e.newValue));
            settings.Add(t);
        }
        Switch("Stamina bars", "stamina", ViewerContext.Stamina);
        Switch("Shirt numbers", "numbers", ViewerContext.Numbers);
        Switch("Names", "names", ViewerContext.Names);
        settings.style.display = DisplayStyle.Flex;
    }

    void Refresh()
    {
        var s = source();
        var f = s?.Latest;
        if (f == null || info == null) return;
        score.text = $"{f.HomeGoals} – {f.AwayGoals}";
        // the minute before the kick-off and half-time counted down; else the Match's clock and phase
        string Clock(int ms) => $"{ms / 60000}:{ms / 1000 % 60:00}";
        DateTime? until = replay ? null : f.Phase switch
        {
            Phase.PreMatch => info.StartedAt.AddMinutes(1),
            Phase.HalfTime => info.StartedAt.AddSeconds(60 + 450 + 180),
            _ => (DateTime?)null,
        };
        if (until is DateTime u)
        {
            int left = Math.Max(0, (int)(u - DateTime.UtcNow).TotalMilliseconds);
            clock.text = (f.Phase == Phase.PreMatch ? "Kick-off in " : "Second half in ") + Clock(left);
        }
        else
        {
            string phase = f.Phase switch
            {
                Phase.FirstHalf => "first half",
                Phase.HalfTime => "half time",
                Phase.SecondHalf => "second half",
                Phase.Finished => "full time",
                _ => "before the kick-off",
            };
            clock.text = $"{Clock((int)f.ClockMs)} / 15:00  ·  {phase}";
        }
        how.text = replay ? "REPLAY" : $"LIVE   real {Clock(Math.Max(0, (int)(DateTime.UtcNow - info.StartedAt).TotalMilliseconds))}";
        string Scorers(Side side) => string.Join(", ",
            s.Goals.Where(g => g.Side == side).Select(g => $"{Name(s, g.PlayerId, f)} {g.Tick / 600 + 1}'"));
        homeScorers.text = Scorers(Side.Home);
        awayScorers.text = Scorers(Side.Away);
        string Cards(Side side) => new string('▮', f.Players.Count(p => p.Side == side && p.Cautioned));
        homeCards.text = Cards(Side.Home);
        awayCards.text = Cards(Side.Away);
        if (replay)
        {
            play.text = s.Paused ? "▶" : "❚❚";
            uint[] values = { 1, 4, 16 };
            for (int i = 0; i < 3; i++) speeds[i].EnableInClassList("on", s.Speed == values[i]);
            if (seekAt >= 0 && Time.realtimeSinceStartupAsDouble >= seekWhen)
            {
                s.Seek(seekAt);
                seekAt = -1;
            }
            else if (seekAt < 0) scrubber.SetValueWithoutNotify(s.AtMs);
        }
    }

    static string Name(P11Source s, string id, MatchFrame f) =>
        s.Names.TryGetValue(id, out var n) ? n : "#" + (f.Players.FirstOrDefault(p => p.PlayerId == id)?.ShirtNumber ?? 0);
}

/// <summary>The viewer's settings kept per account (as the web's), loaded when a Match opens.</summary>
public static class ViewerSettings
{
    public static string Key(string account, string name) => $"p11.view.{account ?? "nobody"}.{name}";

    /// <summary>A setting changed: the viewer shows it at once, and it is kept for the account.</summary>
    public static void Set(string account, string name, bool on)
    {
        switch (name)
        {
            case "stamina": ViewerContext.Stamina = on; break;
            case "numbers": ViewerContext.Numbers = on; break;
            case "names": ViewerContext.Names = on; break;
        }
        PlayerPrefs.SetInt(Key(account, name), on ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void Load(string account)
    {
        bool Get(string name, bool fallback) => PlayerPrefs.GetInt(Key(account, name), fallback ? 1 : 0) == 1;
        ViewerContext.Stamina = Get("stamina", true);
        ViewerContext.Numbers = Get("numbers", true);
        ViewerContext.Names = Get("names", false);
    }
}
