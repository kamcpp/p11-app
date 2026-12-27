// The p11-app's own picture of a Match and of what it lists (ADR-0289): the Stadium Viewer and the pages see
// these, never the wire's messages, so a change of protocol changes only the mapping to them.
using System;
using System.Collections.Generic;

namespace P11.Protocol
{
    public enum Side { Home, Away }

    public enum Phase { PreMatch, FirstHalf, HalfTime, SecondHalf, Finished }

    public enum CardColor { Yellow, Red }

    /// <summary>A Player as a frame shows it: where it stands, which way it faces, its state.</summary>
    public sealed class PlayerFrame
    {
        public string PlayerId = "";
        public Side Side;
        /// <summary>Its shirt number; 0 for none.</summary>
        public int ShirtNumber;
        /// <summary>Its place on the Pitch, meters (x along its 105, y across its 68).</summary>
        public float X, Y;
        /// <summary>Which way it faces, radians from the Pitch's x towards its y.</summary>
        public float Heading;
        /// <summary>0 to 1; 0 when the frame carries none (a viewer 30 seconds behind).</summary>
        public float Stamina;
        /// <summary>Its Condition now, 0 to 1 (P11 ADR-0316); 0 when the frame carries none.</summary>
        public float Condition;
        /// <summary>What it calls to its teammates now, for a text cloud (P11 ADR-0312); empty for none.</summary>
        public string Call = "";
        public bool HasBall;
        public bool Cautioned;
        public bool Goalkeeper;
    }

    /// <summary>The ball: its place and its velocity, meters and meters per second (z up).</summary>
    public sealed class BallFrame
    {
        public float X, Y, Z;
        public float Vx, Vy, Vz;
    }

    public enum EventKind { Goal, Card, Substitution, PhaseChanged, TacticsChanged }

    /// <summary>Something that happened in the Match, at a tick.</summary>
    public sealed class MatchEvent
    {
        public uint Tick;
        public Side Side;
        public EventKind Kind;
        /// <summary>A goal's scorer; a card's Player.</summary>
        public string PlayerId = "";
        /// <summary>A goal's assist (none: empty), and whether it was an own goal (P11 ADR-0329).</summary>
        public string Assist = "";
        public bool OwnGoal;
        public CardColor Card;
        /// <summary>A substitution's Players.</summary>
        public string PlayerOn = "", PlayerOff = "";
        /// <summary>The phase begun.</summary>
        public Phase Phase;
    }

    /// <summary>The world of a Match at a tick (100 ms).</summary>
    public sealed class MatchFrame
    {
        public string MatchId = "";
        public uint Tick;
        /// <summary>The Match's own time played, ms (15 minutes of play).</summary>
        public uint ClockMs;
        public Phase Phase;
        public int HomeGoals, AwayGoals;
        public List<PlayerFrame> Players = new List<PlayerFrame>();
        public BallFrame Ball = new BallFrame();
        public List<MatchEvent> Events = new List<MatchEvent>();
    }

    /// <summary>A Match on the Watch list (the web app's card).</summary>
    public sealed class WatchItem
    {
        public string MatchId = "";
        /// <summary><c>league</c>, <c>cup</c> or <c>friendly</c>.</summary>
        public string Kind = "";
        /// <summary><c>live</c>, <c>finished</c> or <c>settled</c>.</summary>
        public string State = "";
        public string HomeName = "", AwayName = "";
        /// <summary>Each side's Club's country, for its flag; null for a Bot.</summary>
        public string HomeCountry, AwayCountry;
        /// <summary>Each side's Club's own flag (its design as JSON), if its user set one.</summary>
        public string HomeFlag, AwayFlag;
        /// <summary>The kits the sides wear, shirt and trim, the away side's second on a clash (P11 ADR-0340).</summary>
        public string HomeShirt, HomeTrim, AwayShirt, AwayTrim;
        public bool HomeBot, AwayBot;
        public int? HomeGoals, AwayGoals;
        public DateTime KickoffAt;
        public DateTime? FinishedAt;
        /// <summary>A live Match's tick, its clock.</summary>
        public uint? Tick;
        /// <summary>Whether one of the sides is the User's.</summary>
        public bool Mine;
        /// <summary>The User's side's Team, to watch it as that side's User.</summary>
        public string TeamId;
        public bool Live => State == "live";
    }

    public sealed class WatchList
    {
        public List<WatchItem> Live = new List<WatchItem>();
        public List<WatchItem> Past = new List<WatchItem>();
    }

    /// <summary>A Match's sides as the live API's info gives them (<c>GET /api/v1/live/matches/{id}</c>).</summary>
    public sealed class MatchInfo
    {
        public string MatchId = "";
        public string HomeName = "", AwayName = "";
        /// <summary>Each side's Team; null for a Bot.</summary>
        public string HomeTeamId, AwayTeamId;
        public string HomeCountry, AwayCountry;
        /// <summary>Each side's Club's own flag (its design as JSON), if set.</summary>
        public string HomeFlag, AwayFlag;
        /// <summary>The kits the sides wear, shirt and trim (P11 ADR-0340).</summary>
        public string HomeShirt, HomeTrim, AwayShirt, AwayTrim;
        public DateTime StartedAt;
        /// <summary><c>live</c>, <c>finished</c> or <c>settled</c>.</summary>
        public string State = "";
    }

    /// <summary>A Team's Players' names and its captain, for the labels and the scoreboard.</summary>
    public sealed class TeamPeople
    {
        public readonly Dictionary<string, string> Names = new Dictionary<string, string>();
        public string CaptainId;
        /// <summary>Its tactics as the REST API gives them (JSON), for its User's commands.</summary>
        public string TacticsJson;
    }

    /// <summary>The signed-in User.</summary>
    public sealed class Me
    {
        public string Id = "";
        public string Username = "";
    }

    /// <summary>A command's answer: accepted from a tick, or refused with why.</summary>
    public sealed class CommandAnswer
    {
        public bool Accepted;
        public uint AppliesAtTick;
        public string Reason = "";
    }

    /// <summary>A call P11 refused: its code and its message.</summary>
    public sealed class ApiException : Exception
    {
        public readonly int Status;
        public readonly string Code;

        public ApiException(int status, string code, string message) : base(message)
        {
            Status = status;
            Code = code;
        }
    }
}
