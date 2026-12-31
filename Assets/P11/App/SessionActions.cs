using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using P11.Protocol;
using P11.Protocol.Rest;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>A notification: what happened, when, and where it leads.</summary>
public sealed class Notice
{
    public string Id, Title, Link;
    public DateTime At;
    public bool Error, Read;
}

/// <summary>The signed-in User's notifications, as the web's (kam: "all events must be shown as notif"): kept for the
/// app's run (the web keeps them for the browser's session), newest first, the last 100. Routine advisories stay in the bell.</summary>
public static class Notices
{
    public const int Kept = 100;
    public static readonly List<Notice> All = new List<Notice>();
    public static event Action<Notice> Fresh;
    public static event Action Changed;
    static int made;

    public static int Unread => All.Count(n => !n.Read);

    public static void Add(string title, string link = null, bool error = false, bool announce = true)
    {
        var n = new Notice { Id = $"{DateTime.UtcNow.Ticks}-{made++}", Title = title, Link = link, Error = error, At = DateTime.Now };
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        Debug.Log($"[p11] notice{(error ? " (error)" : "")}: {title}");
#endif
        All.Insert(0, n);
        if (All.Count > Kept) All.RemoveRange(Kept, All.Count - Kept);
        if (announce) Fresh?.Invoke(n);
        Changed?.Invoke();
    }

    public static void ReadAll()
    {
        foreach (var n in All) n.Read = true;
        Changed?.Invoke();
    }

    public static void Clear()
    {
        All.Clear();
        Changed?.Invoke();
    }

    /// <summary>Another account signed in: its own (none yet).</summary>
    public static void Use() => Clear();
}

/// <summary>A saga followed to its end (kam: "the sagas initiated by the backend, must be tracked by the ui/ux and
/// proper messages must be shown"): under way, then done or failed, as notifications.</summary>
public static class Sagas
{
    public static async void Follow(P11Rest api, string title, string sagaId, Action onDone = null)
    {
        var lifetime = api.Lifetime;
        if (lifetime.IsCancellationRequested) return;
        Notices.Add($"{title}: under way");
        for (int n = 0; n < 120; n++)
        {
            try
            {
                await Task.Delay(1500, lifetime);
                var st = await api.SagaState(sagaId);
                if (lifetime.IsCancellationRequested) return;
                if (st?.State == "done")
                {
                    Notices.Add($"{title}: done");
                    onDone?.Invoke();
                    return;
                }
                if (st?.State == "failed")
                {
                    Notices.Add($"{title} failed: {st.Reason ?? "it was undone"}", error: true);
                    return;
                }
            }
            catch (Exception) when (lifetime.IsCancellationRequested) { return; }
            catch (Exception) { /* asked again */ }
        }
        Notices.Add($"{title}: still under way; look again later");
    }

    /// <summary>A flow's saga, when its answer says one is under way (202).</summary>
    public static string Of(object answer) =>
        answer is RestAnswer a && a.Status == 202 ? Flow.FromJson(a.Body)?.SagaId : null;
}

/// <summary>The web's <c>act</c>: a call whose every outcome is a notification, its saga followed.</summary>
public static class Act
{
    public static async Task<T> Run<T>(P11Rest api, Func<Task<T>> call, string done = null, Action onDone = null)
    {
        var lifetime = api?.Lifetime ?? default;
        if (lifetime.IsCancellationRequested) return default;
        try
        {
            var r = await call();
            if (lifetime.IsCancellationRequested) return default;
            if (Sagas.Of(r) is string saga) Sagas.Follow(api, done ?? "Your request", saga, onDone);
            else
            {
                if (done != null) Notices.Add(done);
                onDone?.Invoke();
            }
            return r;
        }
        catch (Exception) when (lifetime.IsCancellationRequested) { return default; }
        catch (Exception e) { Notices.Add(e.Message, error: true); }
        return default;
    }

    public static Task Run(P11Rest api, Func<Task> call, string done = null, Action onDone = null) =>
        Run<object>(api, async () => { await call(); return null; }, done, onDone);
}
