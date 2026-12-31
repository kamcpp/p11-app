using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using P11.Protocol;
using P11.Protocol.Rest;

/// <summary>Home and the 15-second friendly watcher share requests. Results are scoped to one session and team.</summary>
public sealed class FixtureFeed
{
    readonly Dictionary<(P11Session, string), Task<List<MatchOut>>> pending = new();
    internal event Action<P11Session, string, List<MatchOut>> Updated;

    // Called on the panel thread. Keep only in-flight reads, never a previous user's results.
    public Task<List<MatchOut>> Read(P11Session session, string team)
    {
        if (pending.TryGetValue((session, team), out var running)) return running;
        var task = Fetch(session, team);
        if (!task.IsCompleted) pending.Add((session, team), task);
        return task;
    }

    async Task<List<MatchOut>> Fetch(P11Session session, string team)
    {
        List<MatchOut> fixtures = null;
        try
        {
            fixtures = await session.Api.Fixtures(team, 100) ?? throw new InvalidOperationException("Fixtures unavailable.");
            return fixtures;
        }
        finally
        {
            pending.Remove((session, team));
            Updated?.Invoke(session, team, fixtures);
        }
    }
}
