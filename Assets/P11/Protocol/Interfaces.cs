// What the p11-app's pages and its Stadium Viewer ask of P11 (ADR-0289): interfaces only, so they are tested
// against fakes and a change of protocol touches the implementations, never their users.
using System;
using System.Threading.Tasks;

namespace P11.Protocol
{
    /// <summary>Where the refresh token is kept between runs, per server (the OS's secure store, ADR-0292).</summary>
    public interface ITokenStore
    {
        string Load(string server);
        void Save(string server, string refreshToken);
        void Clear(string server);
    }

    /// <summary>A phone's secure store reached through the engine (Android's): an item's text, "" when there is none, null when it
    /// could not be read.</summary>
    public interface ISecureItems
    {
        string Read(string item);
        void Write(string item, string text);
        void Delete(string item);
    }

    /// <summary>Signing in to a P11 (its address chosen on the sign-in page, ADR-0293), staying signed in.</summary>
    public interface ISessionApi
    {
        /// <summary>The P11 signed in to.</summary>
        string Server { get; }

        /// <summary>The access token for the calls; null when signed out.</summary>
        string AccessToken { get; }

        Me Me { get; }

        /// <summary>Signs in with P11's credentials; the refresh token kept.</summary>
        Task<Me> SignIn(string login, string password);

        /// <summary>Signs in again from the kept refresh token; false when there is none or it is refused.</summary>
        Task<bool> Restore();

        /// <summary>A new access token from the refresh token (once, after a refused call); false: signed out.</summary>
        Task<bool> Refresh();

        Task SignOut();
    }

    /// <summary>The Watch list: live then past Matches, the User's own first (ADR-0283).</summary>
    public interface IWatchApi
    {
        /// <param name="query">A team or Club name to look for, or null.</param>
        /// <param name="kind"><c>league</c>, <c>cup</c>, <c>friendly</c>, or null for all.</param>
        /// <param name="mine">Only the User's own.</param>
        Task<WatchList> List(string query, string kind, bool mine);
    }

    /// <summary>
    /// A Match's frames as they come. What arrives is held until <see cref="Pump"/> hands it out on the caller's
    /// thread (Unity's main thread, each frame of the display).
    /// </summary>
    public interface IMatchStream : IDisposable
    {
        event Action<MatchFrame> Frame;

        /// <summary>The stream ended: null when the Match did, else why it broke.</summary>
        event Action<string> Ended;

        bool HasEnded { get; }

        void Pump();
    }

    /// <summary>The live API: a Match as it is played, 30 seconds behind, or replayed (ADR-0186, ADR-0284).</summary>
    public interface ILiveApi
    {
        /// <summary>As played (for a side's User).</summary>
        IMatchStream Watch(string matchId);

        /// <summary>30 seconds behind, no Stamina (for a viewer).</summary>
        IMatchStream WatchDelayed(string matchId);

        /// <summary>A past Match from <paramref name="fromTick"/>, <paramref name="speed"/> ticks a 100 ms (1 to 16).</summary>
        IMatchStream Replay(string matchId, uint fromTick, uint speed);
    }

    /// <summary>A side's User's commands in its live Match (ADR-0209).</summary>
    public interface ICommandApi
    {
        Task<CommandAnswer> SetMentality(string matchId, string teamId, string commandId, string tacticsJson, string mentality);
        Task<CommandAnswer> Substitute(string matchId, string teamId, string commandId, string playerOff, string playerOn);
        /// <summary>A Player's text, for a side Jev plays (P11 ADR-0473); an empty one takes it back.</summary>
        Task<CommandAnswer> SetPlayerText(string matchId, string teamId, string commandId, string playerId, string text, TextLasts lasts);
    }

    /// <summary>A Match's sides and their people, for the viewer's scoreboard and labels.</summary>
    public interface IMatchInfoApi
    {
        Task<MatchInfo> Info(string matchId);

        /// <summary>A Team's Players' names, its captain and its tactics.</summary>
        Task<TeamPeople> People(string teamId);
    }

    /// <summary>The stadium's ads from ad-service (ADR-0290).</summary>
    public interface IAdsApi
    {
        /// <summary>The ad catalog (JSON).</summary>
        Task<string> Catalog();

        /// <summary>The ad spots round the stadium (JSON).</summary>
        Task<string> Spots();

        /// <summary>A creative's bytes (an image or a clip).</summary>
        Task<byte[]> Creative(string name);
    }
}
