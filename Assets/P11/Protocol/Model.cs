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
        /// <summary>Some replay formats omit one or both readings. Explicit zero is still a measurement.</summary>
        public bool StaminaUnavailable, ConditionUnavailable;
        /// <summary>What it calls to its teammates now, for a text cloud (P11 ADR-0312); empty for none.</summary>
        public string Call = "";
        public bool HasBall;
        public bool Cautioned;
        public bool Goalkeeper;
        /// <summary>Its latest action with the ball (`pass`, `shot`, `dribble`, `header`, `tackle`, `slide`, `parry`,
        /// `catch`, `throw`, `punt`, `throw_in`; empty for none), the tick it was made at, its direction (radians
        /// from +x) and the ball's speed off it (P11 ADR-0368).</summary>
        public string Action = "";
        public uint ActionTick;
        public float ActionDirection, ActionSpeed;
        /// <summary>It holds the ball in its hands.</summary>
        public bool Holds;
        /// <summary>Where it looks, radians from +x, while it looks away from the ball (P11 ADR-0302); else null.</summary>
        public float? Look;
        /// <summary>A short word over it a moment: how its tackle ended, "exhausted" (P11 ADR-0368); empty for none.</summary>
        public string Tag = "";
        /// <summary>It sits on the grass: after the final whistle, its Stamina under a third (P11 ADR-0370).</summary>
        public bool Sitting;
        /// <summary>For its inspector (P11 ADR-0343): what it is doing (`keep`, `hold`, `run`, `chase`, `wait`, `kick`,
        /// `catch`, `shift`; empty unknown), its top speed now and its carry speed (m/s; 0 for a viewer behind), its
        /// reaction (ms; 0 likewise), and the last touches it saw, the newest first (who, the tick).</summary>
        public string Doing = "";
        public float TopSpeed, CarrySpeed;
        public int ReactionMs;
        public List<(string PlayerId, uint Tick)> TouchesSeen = new List<(string, uint)>();
    }

    /// <summary>A side's statistics so far (P11 todo 1.5.36): seconds in control, shots and those on target, passes
    /// intended, completed, intercepted and dead, tackles and those won, fouls, cards, corners, offsides, saves,
    /// violations, meters run and the ball's net progress while in control; usable chances (P11 ADR-0375).</summary>
    public sealed class SideStats
    {
        public float ControlSeconds, DistanceMeters, ProgressMeters;
        public int Shots, OnTarget, UsableChances, Passes, PassesCompleted, PassesIntercepted, PassesDead, Tackles, TacklesWon,
            Fouls, YellowCards, RedCards, Corners, Offsides, Saves, Violations;
    }

    /// <summary>What became of a side's Decisions and of its calls to Jev so far, and what they cost (P11 ADR-0447); prices in
    /// billionths of a US dollar. `WholeMatch`: an old Match's totals, whatever the tick (P11 ADR-0468).</summary>
    public sealed class SideMonitoring
    {
        public int Decisions, NotAsked, Calls, Answered, Waiting, Used, Late, Refused, Outdated, Gone, Unreplied, Unreachable, TooMany,
            Overloaded, KeyRefused, BadRequest, Unreadable, TookMeanMs, TookMedianMs, TookP95Ms, TookMostMs;
        public long InputTokens, PriceNanodollars, UnusedNanodollars, ExpectedNanodollars;
        public bool WholeMatch;
        /// <summary>The texts its Players go by now (P11 ADR-0473).</summary>
        public System.Collections.Generic.List<PlayerText> Texts = new System.Collections.Generic.List<PlayerText>();
    }

    /// <summary>How long a Player's text counts (P11 ADR-0473, ADR-0474), numbered as the live API's.</summary>
    public enum TextLasts { Unspecified, Short, Mid, Long, Half, Match, Permanent }

    /// <summary>A User's text for a Player, which only Jev reads (P11 ADR-0435).</summary>
    public sealed class PlayerText
    {
        public string PlayerId = "", Text = "";
        public TextLasts Lasts;
    }

    /// <summary>A restart under way (P11 ADR-0368): its kind (`kick_off`, `throw_in`, `goal_kick`, `corner_kick`,
    /// `indirect_free_kick`, `direct_free_kick`, `penalty_kick`), the side taking it, its spot, what stopped play
    /// (`half`, `goal`, `ball_out`, `foul`, `offside`, `second_touch`, `keeper_handling`, `keeper_holding`) and
    /// the tick it stopped at.</summary>
    public sealed class RestartFrame
    {
        public string Kind = "", Cause = "";
        public Side Side;
        public float X, Y;
        public uint StoppedTick;
    }

    /// <summary>The ball: its place and its velocity, meters and meters per second (z up).</summary>
    public sealed class BallFrame
    {
        public float X, Y, Z;
        public float Vx, Vy, Vz;
    }

    public enum EventKind { Goal, Card, Substitution, PhaseChanged, TacticsChanged, Tackle, Exhausted, Foul, Offside, Infringement, Restart, Save, Abandoned }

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
        /// <summary>A tackle's target (its tackler the PlayerId), how it ended (`won`, `knocked_away`, `foul`) and
        /// whether a slide (P11 ADR-0368); an exhausted Player is the PlayerId.</summary>
        public string Target = "", Outcome = "";
        public bool Slide;
        /// <summary>A foul's free kick or penalty, a restart given (`throw_in`, `corner_kick`, `goal_kick`, ...); an
        /// infringement's offense (`keeper_handling`, `keeper_holding`, `second_touch`); a save caught, else parried
        /// (P11 ADR-0344). A foul's offender, an offside Player, an offender and a save's keeper are the PlayerId; a
        /// foul's victim and a save's shooter the Target.</summary>
        public string Restart = "", Offense = "";
        public bool Caught;
        /// <summary>The phase begun.</summary>
        public Phase Phase;
    }

    /// <summary>The world of a Match at a tick (100 ms).</summary>
    public sealed class MatchFrame
    {
        public string MatchId = "";
        public uint Tick;
        /// <summary>Its number among the frames of a pause standing at one tick, from 1; 0 for a played tick's (P11 todo
        /// 1.5.50). Half-time's break has one every half second.</summary>
        public uint PauseFrame;
        /// <summary>The Match's own time played, ms (15 minutes of play).</summary>
        public uint ClockMs;
        public Phase Phase;
        public int HomeGoals, AwayGoals;
        public List<PlayerFrame> Players = new List<PlayerFrame>();
        public BallFrame Ball = new BallFrame();
        /// <summary>The restart under way, while play is stopped; else null (P11 ADR-0368).</summary>
        public RestartFrame Restart;
        /// <summary>The Match's statistics so far, each side's (P11 todo 1.5.36); null when the frame carries none.</summary>
        public SideStats HomeStats, AwayStats;
        /// <summary>Monitoring of the User's own side, if Jev manages it: on one frame a second (P11 ADR-0434).</summary>
        public SideMonitoring HomeMonitoring, AwayMonitoring;
        public List<MatchEvent> Events = new List<MatchEvent>();
        /// <summary>The substitutions waiting for the next stoppage, both sides', in the order they came (P11 todo
        /// 1.5.81, ADR-0398).</summary>
        public List<WaitingSub> Waiting = new List<WaitingSub>();
    }

    /// <summary>A substitution waiting for the next stoppage (P11 ADR-0398): a coach's, or the sim's for a Player gone
    /// at 0 condition; no Player coming on when the sim finds none left.</summary>
    public sealed class WaitingSub
    {
        public Side Side;
        public string OffId = "", OnId = "";
        public uint OffShirt, OnShirt;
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
        /// <summary>Each side's Players' Abilities by Player and Ability, whole, as the engine plays them (P11 todo 1.5.58:
        /// every Player's Ability Diagram, a Club's or a Bot's).</summary>
        public Dictionary<string, Dictionary<string, int>> HomeAbilities = new Dictionary<string, Dictionary<string, int>>(),
            AwayAbilities = new Dictionary<string, Dictionary<string, int>>();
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
        /// <summary>Each Player's Abilities by id, 1 to 100, for its inspector's Ability Diagram (P11 ADR-0343).</summary>
        public readonly Dictionary<string, Dictionary<string, int>> Abilities = new Dictionary<string, Dictionary<string, int>>();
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
