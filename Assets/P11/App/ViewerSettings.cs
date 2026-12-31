using System;
using System.Linq;
using UnityEngine;
using P11.Protocol;

/// <summary>Viewer preferences stored separately for each account.</summary>
public static class ViewerSettings
{
    /// <summary>The store: the platform's secure one (set by the app; a test uses one in memory).</summary>
    public static ITokenStore Store = new MemoryTokenStore();

    static readonly (string name, bool fallback)[] Options =
    {
        ("stamina", true), ("condition", true), ("calls", false), ("numbers", true), ("names", false), ("board", true),
        ("board-clear", true), ("sound", true), ("director", false),
        // the switches the lab had with no menu (P11 ADR-0342), as they were (kam: "the circles are off by default")
        ("circles", false), ("radar", true), ("decisions", true), ("ball-height", true), ("labels", false),
    };

    /// <summary>The settings with a value among several: the camera (0 to 4) and the look (P11 ADR-0341).</summary>
    static readonly (string name, string fallback)[] Choices = { ("camera", "0"), ("look", "daylight") };

    static string Key(string account) => $"viewer settings {account ?? "nobody"}";

    /// <summary>The account's kept set, each option and choice to its value as kept ("1" or "0" for an option; the
    /// defaults where none is kept).</summary>
    static System.Collections.Generic.Dictionary<string, string> Kept(string account)
    {
        var kept = (Store.Load(Key(account)) ?? "").Split(';')
            .Select(kv => kv.Split('='))
            .Where(kv => kv.Length == 2)
            .GroupBy(kv => kv[0])
            .ToDictionary(g => g.Key, g => g.Last()[1]);
        var all = Options.ToDictionary(o => o.name, o => kept.TryGetValue(o.name, out var v) ? v : o.fallback ? "1" : "0");
        foreach (var c in Choices) all[c.name] = kept.TryGetValue(c.name, out var v) ? v : c.fallback;
        return all;
    }

    static void Apply(string name, string value)
    {
        bool on = value == "1";
        switch (name)
        {
            case "camera": ViewerContext.CameraView = int.TryParse(value, out var view) ? Mathf.Clamp(view, 0, 4) : 0; break;
            case "look": ViewerContext.Look = value is "original" or "blue-hour" or "night" ? value : "daylight"; break;
            case "director": ViewerContext.Director = on; break;
            case "circles": ViewerContext.Circles = on; break;
            case "radar": ViewerContext.Radar = on; break;
            case "decisions": ViewerContext.Decisions = on; break;
            case "ball-height": ViewerContext.BallHeight = on; break;
            case "labels": ViewerContext.Labels = on; break;
            case "stamina": ViewerContext.Stamina = on; break;
            case "condition": ViewerContext.Condition = on; break;
            // the calls are the viewer's text clouds (P11 ADR-0312)
            case "calls": ViewerContext.Clouds = on; break;
            case "numbers": ViewerContext.Numbers = on; break;
            case "names": ViewerContext.Names = on; break;
            case "board": ViewerContext.BoardShown = on; break;
            case "board-clear": ViewerContext.BoardClear = on; break;
            case "sound": ViewerContext.Sound = on; break;
        }
    }

    /// <summary>The store's reads and writes, one after another on a worker thread: the secure store may ask the User
    /// for leave first, and the app must not hang meanwhile.</summary>
    static System.Threading.Tasks.Task pending = System.Threading.Tasks.Task.CompletedTask;

    /// <summary>A setting changed: the viewer shows it at once, and the account's set is kept (off the app's thread).</summary>
    public static void Set(string account, string name, bool on) => Set(account, name, on ? "1" : "0");

    /// <summary>A choice changed (the camera, the look), or an option by its kept value.</summary>
    public static void Set(string account, string name, string value)
    {
        Apply(name, value);
        lock (Options)
            pending = pending.ContinueWith(_ =>
            {
                // only this account's set changes, whoever's was shown before
                var kept = Kept(account);
                kept[name] = value;
                Store.Save(Key(account), string.Join(";", kept.Select(kv => $"{kv.Key}={kv.Value}")));
            }, System.Threading.Tasks.TaskScheduler.Default);
    }

    /// <summary>The account's kept set, else the defaults (kam: Stamina and numbers shown, names and calls not; the scoreboard
    /// shown, see-through: "default the scoreboard is transparent unless user turns it off"); read off the app's
    /// thread, shown on it.</summary>
    public static async System.Threading.Tasks.Task LoadAsync(string account, Func<bool> current = null)
    {
        System.Threading.Tasks.Task before;
        lock (Options) before = pending;
        var kept = await System.Threading.Tasks.Task.Run(async () =>
        {
            await before;
            return Kept(account);
        });
        if (current == null || current()) foreach (var kv in kept) Apply(kv.Key, kv.Value);
    }

    /// <summary>The same, waited for (the tests, with a store in memory).</summary>
    public static void Load(string account)
    {
        System.Threading.Tasks.Task before;
        lock (Options) before = pending;
        before.Wait();
        foreach (var kv in Kept(account)) Apply(kv.Key, kv.Value);
    }

    /// <summary>The account's set forgotten (the tests).</summary>
    public static void Forget(string account) => Store.Clear(Key(account));
}
