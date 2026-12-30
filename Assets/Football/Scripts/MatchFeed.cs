using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Vexus.Viewer.World;

/// <summary>Samples a match in world meters: a P11 Match through `P11Source` (the p11-app; v6
/// Phase 3), else a bundled clip (UP7). Sample() reuses its output.</summary>
public sealed class MatchFeed : MonoBehaviour
{
    public enum RestartKind { None, Kickoff, KickIn, ThrowIn, GoalKick, Corner, Clearance, Direct, Indirect, Penalty, Accumulated }
    // (KeeperHolding last, so a clip's numbered causes keep their meaning: P11 ADR-0321, ADR-0368)
    public enum RestartCause { None, ContactFoul, Offside, DoubleTouch, KeeperHandling, Goal, BallOut, RestartTimeout, KeeperHolding }
    public enum PeriodEndKind { None, HalfTime, FullTime }

    public struct PeriodEnd
    {
        public PeriodEndKind kind;
        public int tick;
        public float age;
    }

    public struct MatchStats
    {
        public bool available, hasDetailedStats;
        public int homePossessionTicks, awayPossessionTicks, homeShots, awayShots, homePassAttempts, awayPassAttempts;
        public int homeShotsOnTarget, awayShotsOnTarget, homeCompletedPasses, awayCompletedPasses;
        public int homeSaves, awaySaves, homeTacklesWon, awayTacklesWon;
        public int homeCorners, awayCorners, homeFouls, awayFouls;
    }

    public struct RestartState
    {
        public RestartKind kind;
        public RestartCause cause;
        public int team, tick, offender, victim;
        public float age, wait;
        public bool setup, endsHalf;
        public Vector3 point;
        public bool Active => kind != RestartKind.None;
    }

    public enum ContactKind { None, Touch, FootRelease, Shot, HandHold, HandRelease, ThrowIn, ThrowSetup, BodyDeflection, HandParry, BodyCushion, DribbleTap, StandingTackle, Header, CornerKick, Tackled, SlideTackle }
    internal const float StandingTackleLead = .28f;

    /// <summary>One of the World's other Actors (v6 Phase 4, UP11): an official or a coach, at its
    /// place; its kind as the World names it, its side (0 home, 1 away, -1 none).</summary>
    public struct FigurePose
    {
        public string id, name, kind;
        /// <summary>Its `metadata.display_name`, for the pointer on it (kam, 2026-12-12); or null.</summary>
        public string displayName;
        public int team;
        public Vector3 position, facing, velocity;
        /// <summary>Its stamina, 0 to 1; -1 none.</summary>
        public float stamina;
        /// <summary>The hand sign it shows now (a call, a flag), or null.</summary>
        public string sign;
        /// <summary>What it says now, for its cloud (kam, 2026-12-17); or null.</summary>
        public string saying;
    }

    public struct PlayerPose
    {
        public string id, name;
        /// <summary>Moved faster than any run since the last sample: the referee placing it for a restart (P11
        /// ADR-0286), shown on its new spot at once and its pose begun afresh there (P11 todo 1.5.32).</summary>
        public bool placed;
        /// <summary>Its side as the World writes it (`A`, `B`) and its `metadata.display_name`, for
        /// its label in a drill and the pointer on it (kam, 2026-12-12); null when not known.</summary>
        public string side, displayName;
        /// <summary>What it says now, for its cloud (kam, 2026-12-17: "show what they say as clouds in the
        /// 3d view"); or null.</summary>
        public string saying;
        /// <summary>The short word over it a moment (how its tackle ended, "exhausted"; P11 ADR-0368); or null.</summary>
        public string tag;
        /// <summary>It looks away from the ball (P11 ADR-0302), its head turned that way (P11 ADR-0368).</summary>
        public bool looking;
        public Vector3 lookDirection;
        /// <summary>It sits on the grass, after the final whistle (P11 ADR-0370).</summary>
        public bool sitting;
        public int team, number, squadV4;
        internal bool radarControl;
        public bool keeper, possession, wallMember;
        /// <summary>P11's markers (ADR-0285): the captain, a caution, a Bot's Player.</summary>
        public bool captain, cautioned, bot;
        public float wallLift;
        public Vector3 position, facing, velocity;
        public float contact, shot;
        public ContactKind contactKind;
        public Vector3 contactPoint;
        public float contactAge;
        // Available only when the spectator has already received the future release.
        public ContactKind upcomingKick;
        public bool cornerLofted;
        /// <summary>Its stamina, 0 to 1; -1 none (a clip's).</summary>
        public float stamina;
        /// <summary>Its Condition, 0 to 1 (P11 ADR-0318); -1 for none.</summary>
        public float condition;
        public bool upcomingPassLofted, contactPassLofted;
        public float kickIn;
        public Vector3 kickPoint, kickDirection, kickSamplePosition, kickSampleFacing;
        public TouchPreview touchPreview, controlPreview, dribblePreview, knockOnPreview, tacklePreview, reachPreview;
        public TackleLoss tackleLoss;
        public SlideTackleState slideTackle;
        public float slideIn;
        public float nextTouchIn, bodyIn, headerIn;
        public Vector3 bodyPoint, headerPoint;
        internal AerialContest aerial;
        public ContactKind upcomingHand;
        public ContactKind throwPreparationKind;
        public float throwPreparationIn, throwPreparationReleaseIn;
        public Vector3 throwPreparationPoint, throwPreparationFacing, throwPreparationGrip;
        public float handIn;
        public Vector3 handPoint;
    }

    public struct TouchPreview
    {
        public int tick;
        public float remaining;
        public Vector3 point, playerPosition, playerVelocity;
        public float tackleAdvance;

        // Extrapolated goal poses can carry a copy of an older player record.
        public bool AtTime(float sampleTime) =>
            remaining > 0f && Mathf.Abs(sampleTime + remaining - tick / TickRate) < .006f;
    }

    public struct TackleLoss
    {
        public bool valid;
        public int tick;
        public float age;
        public Vector3 point;
    }

    public struct SlideTackleState
    {
        public bool valid, hasContactPosition;
        public int startTick, contactTick, endTick;
        public float age, duration, contactAge;
        public Vector3 origin, direction, contactPoint, contactPosition;
        public bool HasContact => valid && contactTick >= 0;
    }

    public sealed class Frame
    {
        /// <summary>The officials and coaches a match of this platform has; null for a clip, whose
        /// touchline the viewer still draws by itself.</summary>
        public FigurePose[] figures;
        /// <summary>A match of this platform's Teams (UP12): each side's Team id and kit colors,
        /// `#RRGGBB`; null for a clip, whose kits are its own.</summary>
        public string homeTeamId, awayTeamId, homePrimary, homeSecondary, awayPrimary, awaySecondary;
        /// <summary>The arena field it is played on; null for a clip.</summary>
        public string fieldId;
        public Vector3 ball;
        public bool authoritativeBall;
        public bool livePose;
        public float ballVerticalSpeed;
        public float ballCurvature;
        public GroundImpact ballImpact;
        public GoalCrossing goalCrossing;
        public int goalScorer;
        public RestartState restart;
        public PeriodEnd periodEnd;
        /// <summary>A match of this platform: the referee's last call and how long ago (s), each
        /// call its whistle; null for a clip, whose restarts whistle by their cause.</summary>
        public string lastCall;
        public float lastCallAge;
        public long lastCallAtMs = -1;
        public MatchStats stats;
        public PlayerPose[] players;
        public int homeScore, awayScore, epoch;
        public float matchSeconds, clockSeconds, goalLeadSeconds;
        public string homeName, awayName;
    }

    public struct GroundImpact
    {
        public int timeCode;
        public Vector3 point;
        public float speed;
        public float Time => timeCode / (100f * TickRate);
    }

    public struct GoalCrossing
    {
        public float time;
        public int team;
        public Vector3 point, velocity;
        public bool Valid => velocity.sqrMagnitude > 0f;
    }

    // JsonUtility populates these fields from the TypeScript wire format.
#pragma warning disable 0649
    [Serializable] private sealed class RosterEntry
    {
        public string id, name;
        public int team, number, squadV4;
        public bool keeper;
    }

    [Serializable] private sealed class PackedFrame
    {
        public int tick, epoch, home, away, owner, vertical, curvature, goalScorer;
        public int middleOwner;
        public int[] ball, p, cues, bounce, surface, exit, restart, slide, wall, periodEnd, matchClock, stats;
    }

    [Serializable] private sealed class Clip
    {
        public int version, hz, ballPhysics;
        public string label;
        public string[] teams;
        public RosterEntry[] roster;
        public PackedFrame[] frames;
    }

    [Serializable] private sealed class LocalPacket
    {
        public int version, ballPhysics;
        public string[] teams;
        public RosterEntry[] roster;
        public PackedFrame a, b;
        public bool finished;
    }
#pragma warning restore 0649

    private const int Fields = 7;
    private const float TickRate = 30f;
    private const float FullTimeReplayHold = 8f;
    private Clip clip;
    const int KickPreviewTicks = 9;
    const int LoftedPassPreviewTicks = 11;
    const int CornerPreviewTicks = 14;
    const int ThrowPreviewTicks = 18;
    internal const float ThrowPreparationLead = .57f;
    private readonly Frame sampled = new Frame();
    // a match of this engine (v6 Phase 3), in place of vexus-player's WebSocket and its receive thread
    private P11Source vexus;
    private Coroutine vexusRun;
    /// <summary>How long a clip holds full time before the viewer leaves it (kam, 2026-12-08: "Stop,
    /// then the list").</summary>
    public const float ClipEndHold = 8f;
    private float recordedDuration, replayHold;
    public float Duration => recordedDuration + replayHold;
    public bool IsLive => vexus != null && vexus.HasFrames;
    public bool LiveRequested => vexus != null;
    /// <summary>A match of this platform that has ended, replayed (its recording or the replay call).</summary>
    public bool IsReplay => vexus != null && vexus.Replaying;
    /// <summary>A replay read from its recording: its playhead paused and moved by the slider.</summary>
    public bool CanSeek => vexus != null && vexus.CanSeek;
    public bool ReplayPaused => vexus != null && vexus.Paused;
    public long ReplayStartMs => vexus?.StartMs ?? 0;
    public long ReplayEndMs => vexus?.EndMs ?? 0;
    public long ReplayAtMs => vexus?.AtMs ?? 0;
    public long ReplayAtVersion => vexus?.AtVersion ?? 0;
    public void SeekReplay(long simMs) => vexus?.Seek(simMs);
    public void PauseReplay(bool paused) { if (vexus != null) vexus.Paused = paused; }
    /// <summary>The clip has played to its end and held full time (kam: "Stop, then the list").</summary>
    public bool ClipOver(float seconds) => !IsLive && ScenarioLabel == null && seconds >= Duration + ClipEndHold;
    public bool UseRecordedSample { get; set; }
    public string ScenarioLabel { get; private set; }
    /// <summary>The clip's source (UP26: "Marked as a clip"): its own label, else its file's name.</summary>
    public string ClipSource { get; private set; }

    public void Initialize()
    {
        if (clip != null) return;
        var file = Resources.Load<TextAsset>("BaselineMatch");
        if (file == null) throw new InvalidOperationException("Missing Resources/BaselineMatch.json.");
        LoadClip(file);
        ConnectLive();
    }

    void LoadClip(TextAsset file)
    {
        if (file == null) throw new ArgumentNullException(nameof(file));
        LoadClip(file.text, file.name);
    }

    void LoadClip(string json, string name)
    {
        var next = JsonUtility.FromJson<Clip>(json);
        if (next == null || next.version != 1 || next.hz < 1 || next.frames == null ||
            next.frames.Length < 2 || !Valid(next.roster, next.teams, next.frames[0]))
            throw new InvalidDataException("Invalid match recording: " + name);
        clip = next;
        ClipSource = string.IsNullOrWhiteSpace(next.label) ? Path.GetFileNameWithoutExtension(name) : next.label;
        recordedDuration = (clip.frames.Length - 1f) / clip.hz;
        var terminalPeriod = clip.frames[clip.frames.Length - 1]?.periodEnd;
        replayHold = terminalPeriod != null && terminalPeriod.Length == 2 &&
            terminalPeriod[0] == (int)PeriodEndKind.FullTime ? FullTimeReplayHold : 0f;
    }

    public void OpenScenario(string path)
    {
        OpenScenarioJson(File.ReadAllText(path), Path.GetFileName(path));
    }

    public void OpenScenarioJson(string json, string name)
    {
        LoadClip(json, name);
        DisconnectLive();
        UseRecordedSample = true;
        ScenarioLabel = string.IsNullOrWhiteSpace(clip.label) ? Path.GetFileNameWithoutExtension(name) : clip.label;
    }

    public void ReturnToMatch()
    {
        LoadClip(Resources.Load<TextAsset>("BaselineMatch"));
        ScenarioLabel = null;
        UseRecordedSample = false;
    }

#if UNITY_EDITOR
    public void SelectRecordingForCapture(TextAsset file)
    {
        LoadClip(file);
        DisconnectLive();
        UseRecordedSample = true;
        ScenarioLabel = null;
    }
#endif

    /// <summary>The lab read a Match named at launch here; in the p11-app a Match is opened only by the app's pages
    /// (OpenInstance), so nothing reads the launch's arguments twice.</summary>
    public void ConnectLive()
    {
    }

    /// <summary>An Instance picked from the list a clip ends on, or named by the web build's page:
    /// read live, or as a replay once it has ended.</summary>
    public void OpenInstance(string instance, bool replay, string home = null, string away = null, string[] kits = null)
    {
        var next = P11Source.For(instance, replay, false, home, away, kits);
        if (next == null) return;
        DisconnectLive();
        ScenarioLabel = null;
        UseRecordedSample = false;
        vexus = next;
        vexusRun = StartCoroutine(vexus.Run());
    }

    /// <summary>The half-time and full-time panels' counts from the stats document (UP13), each
    /// side's as the Sport's stats script keeps them; none without one.</summary>
    static MatchStats StatsOf(StadiumSnapshot s)
    {
        if (s.StatsA.Count == 0 && s.StatsB.Count == 0) return default;
        int A(string k) => s.StatsA.TryGetValue(k, out var v) ? v : 0;
        int B(string k) => s.StatsB.TryGetValue(k, out var v) ? v : 0;
        return new MatchStats
        {
            available = true, hasDetailedStats = true,
            homePossessionTicks = A("possession_ticks"), awayPossessionTicks = B("possession_ticks"),
            homeShots = A("shot"), awayShots = B("shot"),
            homeShotsOnTarget = A("shot_on_target"), awayShotsOnTarget = B("shot_on_target"),
            homePassAttempts = A("pass"), awayPassAttempts = B("pass"),
            homeCompletedPasses = A("pass_completed"), awayCompletedPasses = B("pass_completed"),
            homeSaves = A("saves"), awaySaves = B("saves"),
            homeTacklesWon = A("tackle_won"), awayTacklesWon = B("tackle_won"),
            homeCorners = A("corner_kick"), awayCorners = B("corner_kick"),
            homeFouls = A("foul"), awayFouls = B("foul"),
        };
    }

    // each launch's arc, worked out once at its first moment (who launched it, when): its length (s)
    readonly Dictionary<(string, long), float> flights = new Dictionary<(string, long), float>();

    /// <summary>The ball's height for the eye (UP28, kam: "Bounded, with a switch (Recommended)"):
    /// a ball the World has on the ground, lifted only after a fast kick or throw, in an arc that
    /// lands before any body on its line or the goal line, and on the ground once anyone else has
    /// touched it or it is held; its place over the ground always the World's.</summary>
    float BallLift(StadiumSnapshot s)
    {
        if (!ViewerContext.BallHeight || !BallHeightOn || s.BallHolder != null) return 0f;
        string by = null;
        long at = long.MinValue;
        foreach (var p in s.Players)
        {
            if (p.KickedAtMs is long k && k <= s.SimMs && k > at &&
                (p.KickKind == "shot" || p.KickKind == "pass" || p.KickKind == "clearance"))
            { at = k; by = p.Id; }
            if (p.ReleasedThrowIn && p.ReleasedAtMs is long r && r <= s.SimMs && r > at)
            { at = r; by = p.Id; }
        }
        if (by == null) return 0f;
        if (s.LastTouchAtMs is long touched && touched > at && s.LastTouchActor != by) return 0f;
        float elapsed = (s.SimMs - at) / 1000f;
        if (!flights.TryGetValue((by, at), out float flight))
        {
            // (the pace the World gave it after the kick, never one blended with the pace before
            // it: a sample just after a kick is mostly the World before it; kam, 2026-12-10: "i
            // didnt see the effect in the 3d viewer")
            flight = StadiumWorld.FlightOf(s, by, elapsed);
            flights[(by, at)] = flight;
            if (flights.Count > 400) flights.Clear();
        }
        return StadiumWorld.Lift(elapsed, flight);
    }

    /// <summary>The ball's height on and off in the viewer's controls (the `B` key).</summary>
    public bool BallHeightOn { get; set; } = true;

    private void OnDestroy()
    {
        DisconnectLive();
    }

    /// <summary>The P11 Match being read, if any (the app's scoreboard and replay controls).</summary>
    public P11Source Source => vexus;

    public void DisconnectLive()
    {
        if (vexusRun != null) StopCoroutine(vexusRun);
        vexusRun = null;
        vexus?.Stop();
        vexus = null;
    }

    private static bool Valid(RosterEntry[] roster, string[] teams, PackedFrame f)
    {
        return teams != null && teams.Length == 2 && roster != null && roster.Length == 22 &&
            f != null && f.ball != null && f.ball.Length == 3 &&
            f.p != null && f.p.Length == roster.Length * Fields;
    }

    public Frame Sample(float seconds, long previousMs = -1, Action<StadiumSnapshot> animate = null)
    {
        Initialize();
        if (IsLive) return FromVexus(vexus.Sample(Time.realtimeSinceStartupAsDouble, previousMs, animate));
        // a clip stops at its end, never starts again (kam, 2026-12-08: "Stop, then the list")
        float replaySeconds = Mathf.Clamp(seconds, 0f, Duration);
        float playhead = Mathf.Min(replaySeconds * clip.hz, clip.frames.Length - 1f);
        int i = Mathf.Min(Mathf.FloorToInt(playhead), clip.frames.Length - 2);
        // (a clip carries no officials nor coaches: its touchline is the viewer's own)
        sampled.figures = null;
        sampled.homeTeamId = sampled.awayTeamId = sampled.fieldId = null;
        sampled.homePrimary = sampled.homeSecondary = sampled.awayPrimary = sampled.awaySecondary = null;
        Unpack(clip.frames[i], clip.frames[i + 1], playhead - i, clip.roster, clip.teams, clip.ballPhysics == 2, recording: true);
        if (replaySeconds > recordedDuration)
            sampled.periodEnd.age += replaySeconds - recordedDuration;
        float tick=sampled.matchSeconds*TickRate;
        firstPair=lastPair=i+1;
        for(int j=i+2;j<clip.frames.Length && clip.frames[j-1].tick<=tick+ThrowPreviewTicks;j++)
        {
            if(clip.frames[j].epoch!=sampled.epoch) break;
            lastPair=j;
            ApplySlides(clip.frames[j-1],clip.frames[j],tick,previewOnly: true);
            ApplyUpcomingContacts(clip.frames[j-1],clip.frames[j],tick);
            ApplyUpcomingTouches(clip.frames[j-1],clip.frames[j],tick);
        }
        return sampled;
    }

    /// <summary>A snapshot of this engine's World as the player's frame (v6 Phase 3): the engine's
    /// pitch x along the length, its y as Unity's z; the ball on the ground (2D football), its center
    /// one radius up; side A the home side.</summary>
    internal Frame FromVexus(StadiumSnapshot s)
    {
        const float BallRadius = .11f;
        sampled.epoch = 0;
        sampled.livePose = true;
        sampled.authoritativeBall = false;
        sampled.ballVerticalSpeed = 0f;
        sampled.ballCurvature = 0f;
        sampled.ballImpact = default;
        sampled.goalCrossing = default;
        sampled.goalScorer = -1;
        sampled.goalLeadSeconds = 0f;
        // (a World with the ball's height gives it, its center's; else the made-up arc over the ground: 3DF37)
        sampled.ball = s.BallHeightKnown
            ? new Vector3(s.BallX, Mathf.Max(BallRadius, s.BallZ), s.BallY)
            : new Vector3(s.BallX, BallRadius + BallLift(s), s.BallY);
        sampled.matchSeconds = s.SimMs / 1000f;
        sampled.lastCall = s.LastCall;
        sampled.lastCallAtMs = s.LastCallAtMs ?? -1;
        sampled.lastCallAge = s.LastCallAtMs is long called ? (s.SimMs - called) / 1000f : -1f;
        sampled.clockSeconds = s.PlayingMs / 1000f;
        sampled.stats = StatsOf(s);
        sampled.periodEnd = default;
        // (each period's end its own tick, the clock's where it stopped: half-time and full time each whistled once,
        // P11 todo 1.5.33)
        int stoppedAt = (int)(s.PlayingMs / 100);
        if (s.PlayMode == "half_time" || s.PlayMode == "period_end")
            sampled.periodEnd = new PeriodEnd { kind = PeriodEndKind.HalfTime, tick = stoppedAt };
        else if (s.PlayMode == "time_up" || s.PlayMode == "full_time")
            sampled.periodEnd = new PeriodEnd { kind = PeriodEndKind.FullTime, tick = stoppedAt };
        sampled.restart = default;
        var kind = RestartOf(s.RestartMode);
        if (kind != RestartKind.None)
            sampled.restart = new RestartState {
                kind = kind, team = s.RestartTeam == "B" ? 1 : 0, setup = true,
                point = new Vector3(s.BallX, 0f, s.BallY), offender = -1, victim = -1,
                // what stopped play and how long ago, as P11's frames carry them (P11 ADR-0368)
                cause = CauseOf(s.RestartCause),
                age = s.RestartStoppedMs is long stopped ? Mathf.Max(0f, (s.SimMs - stopped) / 1000f) : 0f,
                // the tick play stopped at, each restart's own: each whistled once (P11 todo 1.5.33)
                tick = s.RestartStoppedMs is long at ? (int)(at / 100) : 0,
            };
        sampled.homeScore = s.ScoreA;
        sampled.awayScore = s.ScoreB;
        sampled.homeName = s.NameA;
        sampled.awayName = s.NameB;
        sampled.homeTeamId = s.TeamIdA; sampled.awayTeamId = s.TeamIdB; sampled.fieldId = s.FieldId;
        sampled.homePrimary = s.PrimaryA; sampled.homeSecondary = s.SecondaryA;
        sampled.awayPrimary = s.PrimaryB; sampled.awaySecondary = s.SecondaryB;
        if (sampled.figures == null || sampled.figures.Length != s.Figures.Count)
            sampled.figures = new FigurePose[s.Figures.Count];
        for (int i = 0; i < s.Figures.Count; i++)
        {
            var f = s.Figures[i];
            sampled.figures[i] = new FigurePose
            {
                id = f.Id, name = f.Name, displayName = f.DisplayName, kind = f.Kind, team = f.Side == "A" ? 0 : f.Side == "B" ? 1 : -1,
                position = new Vector3(f.X, 0f, f.Y),
                velocity = new Vector3(f.Vx, 0f, f.Vy),
                facing = new Vector3(Mathf.Cos(f.Facing), 0f, Mathf.Sin(f.Facing)),
                stamina = f.Stamina,
                sign = f.Sign,
                saying = f.Id != null && s.Sayings.TryGetValue(f.Id, out var said) ? said : null,
            };
        }
        if (sampled.players == null || sampled.players.Length != s.Players.Count)
            sampled.players = new PlayerPose[s.Players.Count];
        for (int i = 0; i < s.Players.Count; i++)
        {
            var p = s.Players[i];
            sampled.players[i] = new PlayerPose {
                id = p.Id, name = p.Name ?? p.Number.ToString(), side = p.Side, displayName = p.DisplayName, team = p.Side == "B" ? 1 : 0, number = p.Number, keeper = p.Keeper,
                captain = p.Captain, cautioned = p.Cautioned, bot = p.Bot,
                position = new Vector3(p.X, 0f, p.Y),
                velocity = new Vector3(p.Vx, 0f, p.Vy),
                facing = new Vector3(Mathf.Cos(p.Facing), 0f, Mathf.Sin(p.Facing)),
                kickIn = -1f,
                contactAge = -1f,
                stamina = p.Stamina,
                condition = p.Condition,
                saying = p.Id != null && s.Sayings.TryGetValue(p.Id, out var words) ? words : null,
                tag = string.IsNullOrEmpty(p.Tag) ? null : p.Tag,
                looking = p.Look.HasValue,
                sitting = p.Sitting,
                lookDirection = p.Look is float look ? new Vector3(Mathf.Cos(look), 0f, Mathf.Sin(look)) : Vector3.zero,
            };
            ref var pose = ref sampled.players[i];
            // its contact as the viewers' layer stamps it (UP8): a tackle, a kick or a dribble's
            // tap, a cushion; the contact's place a foot's reach along its line
            var (contact, age, dir) = StadiumWorld.ContactOf(p, s.SimMs);
            if (contact != null)
            {
                var line = new Vector3(Mathf.Cos(dir), 0f, Mathf.Sin(dir));
                pose.contactKind = contact switch
                {
                    "tackle" => ContactKind.StandingTackle,
                    "slide" => ContactKind.SlideTackle,
                    "parry" => ContactKind.HandParry,
                    "header" => ContactKind.Header,
                    "kick" when p.KickCorner => ContactKind.CornerKick,
                    "tap" => ContactKind.DribbleTap,
                    "shot" => ContactKind.Shot,
                    "cushion" => ContactKind.Touch,
                    "deflection" => ContactKind.BodyDeflection,
                    "hold" => ContactKind.HandHold,
                    "throw_setup" => ContactKind.ThrowSetup,
                    "hand_release" => ContactKind.HandRelease,
                    "throw_in" => ContactKind.ThrowIn,
                    _ => ContactKind.FootRelease,
                };
                bool hands = contact == "hold" || contact == "throw_setup";
                pose.contactPassLofted = pose.contactKind == ContactKind.FootRelease && p.KickLofted;
                pose.cornerLofted = pose.contactKind == ContactKind.CornerKick && p.KickLofted;
                pose.contactAge = age;
                pose.contactPoint = hands ? sampled.ball : pose.position + line * .35f;
                if (p.KickOrigin is { } origin &&
                    (contact == "kick" || contact == "tap" || contact == "shot" || contact == "header"))
                    pose.contactPoint = LaunchPoint(origin);
                if (hands) pose.handPoint = sampled.ball;
                pose.kickDirection = line;
                pose.possession = contact != "tackle" && contact != "slide" && contact != "deflection" && contact != "parry";
            }
            if (p.Slid && p.TackledAtMs is long slide && slide <= s.SimMs && s.SimMs - slide < 1000)
                StageWorldSlide(ref pose, slide, s.SimMs, new Vector3(Mathf.Cos(p.TackleDir), 0f, Mathf.Sin(p.TackleDir)), sampled.ball, pose.position);
            // the ball it lost to a tackle (UP27's `lost_at_ms`)
            float lost = StadiumWorld.LostAgo(p, s.SimMs);
            if (lost >= 0f)
                pose.tackleLoss = new TackleLoss { valid = true, tick = Mathf.RoundToInt((sampled.matchSeconds - lost) * TickRate), age = lost, point = new Vector3(s.BallX, 0f, s.BallY) };
            // the kick still to come (its wind-up), from the versions buffered ahead; a corner's
            // while a corner waits
            float kickIn = StadiumWorld.KickIn(p, s.SimMs);
            if (kickIn >= 0f)
            {
                var line = new Vector3(Mathf.Cos(p.NextKickDir), 0f, Mathf.Sin(p.NextKickDir));
                bool corner = p.NextKickCorner ||
                    (string.IsNullOrEmpty(p.NextKickKind) && s.RestartMode == "corner_kick" && s.PlayMode != "play_on");
                if (corner) pose.cornerLofted = p.NextKickLofted;
                pose.upcomingPassLofted = !corner && p.NextKickLofted;
                pose.upcomingKick = corner ? ContactKind.CornerKick : StadiumWorld.KickKindOf(p.NextKickKind, p.NextKickPower) switch
                {
                    "shot" => ContactKind.Shot,
                    // A planned dribble already has a swing and support foot.
                    "tap" when p.NextKickKind == "dribble" => ContactKind.None,
                    "tap" => ContactKind.DribbleTap,
                    "header" => ContactKind.Header,
                    _ => ContactKind.FootRelease,
                };
                pose.kickIn = kickIn;
                pose.kickPoint = p.NextKickOrigin is { } mark ? LaunchPoint(mark) : new Vector3(s.BallX, 0f, s.BallY);
                pose.kickDirection = line;
                pose.kickSamplePosition = pose.position;
                pose.kickSampleFacing = pose.facing;
                if (p.NextKickStance is { } stance)
                {
                    pose.kickSamplePosition = new Vector3(stance.x, 0f, stance.y);
                    pose.kickSampleFacing = new Vector3(Mathf.Cos(stance.facing), 0f, Mathf.Sin(stance.facing));
                }
            }
        }
        if (vexus != null)
        {
            EaseFormationStop(s, vexus.BufferedFrames);
            PreviewWorldHands(s, vexus.BufferedFrames);
            PreviewWorldContacts(s, vexus.BufferedFrames);
        }
        return sampled;
    }

    // Ease the final return to formation when the assigned mark starts
    // moving back towards a sprinting player. Use buffered positions only.
    void EaseFormationStop(StadiumSnapshot now, IReadOnlyList<StadiumSnapshot> buffer)
    {
        if (buffer.Count < 2) return;
        for (int n = 0; n < 2 && n+1 < buffer.Count; n++)
        {
            var a = buffer[n];
            var b = buffer[n+1];
            float offset = (now.SimMs-a.SimMs)*.001f;
            float dt = (b.SimMs-a.SimMs)*.001f;
            if (Mathf.Abs(offset) >= .10f || dt <= 0f) continue;
            bool formation = a.RestartCause == "goal" && a.RestartMode == "kick_off" && b.RestartMode == "kick_off";
            for (int i = 0; i < now.Players.Count; i++)
            {
                ref var pose = ref sampled.players[i];
                int first = WorldIndex(a,i,pose.id);
                int next = WorldIndex(b,i,pose.id);
                if (first < 0 || next < 0) continue;
                var p = a.Players[first];
                var q = b.Players[next];
                var leading = new Vector3(p.Vx,0,p.Vy);
                var following = new Vector3(q.X-p.X,0,q.Y-p.Y)/dt;
                // Also brake a fast off-ball reversal. Leave the playing
                // area around a touch and any referee placement alone.
                if (!formation && (pose.placed || p.Keeper || leading.sqrMagnitude > 144f ||
                    following.sqrMagnitude > 144f || (leading-following).sqrMagnitude < 64f ||
                    (p.X-a.BallX)*(p.X-a.BallX)+(p.Y-a.BallY)*(p.Y-a.BallY) < 16f)) continue;
                pose.position += FormationBrake(leading, following, offset);
            }
        }
    }

    public static Vector3 FormationBrake(Vector3 incoming, Vector3 outgoing, float offset)
    {
        if ((incoming - outgoing).sqrMagnitude < 42.25f ||
            Vector3.Dot(incoming, outgoing) > 0f) return Vector3.zero;
        // Correct a linear join over one tick on either side. The offset
        // and its slope both vanish where it meets the original track.
        const float window = .10f;
        float weight = Mathf.Clamp01(1f - Mathf.Abs(offset) / window);
        return (outgoing - incoming) * (.25f * window * weight * weight);
    }

    // Keep launch marks in world space. The feed already advances the
    // ball on the release tick, so it is too late to start a wind-up there.
    void PreviewWorldHands(StadiumSnapshot now, IReadOnlyList<StadiumSnapshot> buffer)
    {
        bool restart = now.RestartMode == "throw_in";
        for (int i = 0; i < now.Players.Count; i++)
        {
            var body = now.Players[i];
            ref var pose = ref sampled.players[i];
            if (body.HandMark is { } mark &&
                (pose.contactKind == ContactKind.HandParry || pose.contactKind == ContactKind.ThrowIn ||
                 pose.contactKind == ContactKind.HandRelease))
            {
                pose.contactPoint = LaunchPoint((mark.x,mark.y,mark.height));
                pose.kickDirection = new Vector3(mark.vx,0,mark.vy).normalized;
            }
            if (!body.Keeper && !restart) continue;
            for (int j = 0; j < buffer.Count; j++)
            {
                var next = buffer[j];
                long ms = next.SimMs - now.SimMs;
                if (ms <= 0) continue;
                if (ms > (body.Keeper ? 360 : 1350)) break;
                int index = WorldIndex(next,i,body.Id);
                if (index < 0) break;
                var future = next.Players[index];
                var kind = future.ParriedAtMs == next.SimMs ? ContactKind.HandParry :
                    future.ReleasedAtMs == next.SimMs && future.ReleasedThrowIn ? ContactKind.ThrowIn :
                    future.Holds && !body.Holds ? ContactKind.HandHold :
                    body.Holds && !future.Holds && future.HandMark.HasValue ? ContactKind.HandRelease :
                    ContactKind.None;
                if (kind == ContactKind.None) continue;
                pose.handIn = ms * .001f;
                pose.upcomingHand = kind;
                pose.handPoint = new Vector3(next.BallX,Mathf.Max(.11f,next.BallZ),next.BallY);
                if (kind == ContactKind.ThrowIn)
                {
                    Vector3 lane = new Vector3(next.BallVx,0,next.BallVy).normalized;
                    if (lane.sqrMagnitude < .5f) lane = next.BallY < 0 ? Vector3.forward : Vector3.back;
                    pose.kickDirection = lane;
                    var stance = new Vector3(future.X,0,future.Y);
                    pose.handPoint = stance;
                    // Coast into the mark and brake over the final step.
                    // A fixed-time blend compounds the runner's incoming speed.
                    float remaining = Mathf.Max(0f,pose.handIn-.535f);
                    // Leave room for sideways motion as the approach turns
                    // towards the touchline, then take the final step straight.
                    float travel = 11.6f*(remaining < .18f ? remaining*remaining/.36f : remaining-.09f)
                        - .65f*Mathf.Max(0f,remaining-.32f);
                    var toStart = pose.position-stance;
                    // Bound the extra ground covered if a late packet only
                    // gives us part of the approach.
                    float lead = Mathf.Min(toStart.magnitude, 4.45f*(1.35f-pose.handIn));
                    pose.position = stance+Vector3.ClampMagnitude(toStart,
                        ThrowApproachDistance(toStart.magnitude, travel, lead));
                    float blend = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.04f,.535f,pose.handIn));
                    pose.facing = Vector3.Slerp(pose.facing,lane,blend);
                    pose.velocity *= Mathf.Clamp01(remaining/.18f);
                    if (pose.handIn <= .45f)
                    {
                        pose.contactKind = ContactKind.ThrowSetup;
                        pose.contactAge = .45f-pose.handIn;
                        pose.contactPoint = stance;
                        pose.possession = true;
                    }
                }
                break;
            }
        }
    }

    // Round off the handover from the incoming run to the throw-in
    // approach. A hard minimum switches the runner's speed in one frame.
    public static float ThrowApproachDistance(float distance, float travel, float lead)
    {
        float approach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.6f, 2.4f, travel));
        float remaining = travel * (1f - .09f * approach);
        float width = Mathf.Min(1.05f, Mathf.Min(lead, remaining));
        float overlap = Mathf.Max(0f, width - Mathf.Abs(distance - remaining));
        float blend = width > .0001f ? overlap * overlap / (4f * width) : 0f;
        return Mathf.Max(distance - lead, Mathf.Min(distance, remaining) - blend);
    }

    static Vector3 LaunchPoint((float x, float y, float height) mark) =>
        new Vector3(mark.x, Mathf.Max(.11f, mark.height), mark.y);

    // P11 stamps contacts in milliseconds. Use only confirmed actions from
    // the existing playback buffer, with no change to the stream playhead.
    void PreviewWorldContacts(StadiumSnapshot now, IReadOnlyList<StadiumSnapshot> buffer)
    {
        if (now.PlayMode != "play_on") return;
        for (int j = 0; j < buffer.Count; j++)
        {
            var next = buffer[j];
            if (next.SimMs <= now.SimMs) continue;
            // On the first stopped frame preview the challenge and any
            // confirmed touch of the last live ball, never a restart kick.
            bool whistle = next.PlayMode != now.PlayMode;
            if (next.SimMs > now.SimMs + 500 || (whistle &&
                (next.RestartCause != "foul" || next.RestartStoppedMs != next.SimMs))) break;
            for (int i = 0; i < next.Players.Count; i++)
            {
                var body = next.Players[i];
                if (body.Keeper || body.Id == null) continue;
                long at = Math.Max(body.TackledAtMs ?? -1, Math.Max(body.KickedAtMs ?? -1, body.CushionedAtMs ?? -1));
                bool lastTap = body.KickedAtMs == at && at < next.SimMs &&
                    body.KickKind == "dribble" && body.KickOrigin.HasValue;
                if (at <= now.SimMs || at > next.SimMs || (whistle && body.TackledAtMs != at && !lastTap)) continue;
                int index = WorldIndex(now, i, body.Id);
                if (index < 0 || sampled.players[index].placed) continue;
                ref var pose = ref sampled.players[index];
                int tick = Mathf.RoundToInt(at * .001f * TickRate);
                float lead = tick / TickRate - sampled.matchSeconds;
                if (lead <= 0f || lead > .39f) continue;
                var velocity = new Vector3(body.Vx, 0f, body.Vy);
                var root = new Vector3(body.X, 0f, body.Y) - velocity * ((next.SimMs - at) * .001f);
                if ((root - pose.position).sqrMagnitude > 25f) continue;
                bool tackle = body.TackledAtMs == at;
                float angle = tackle ? body.TackleDir : body.KickDir;
                var line = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var cue = new TouchPreview {
                    tick = tick, remaining = lead, playerPosition = root, playerVelocity = velocity,
                    point = root + line * .35f + Vector3.up * .11f
                };
                if (tackle)
                {
                    if (body.Slid) StageWorldSlide(ref pose, at, now.SimMs, line,
                        new Vector3(next.BallX, Mathf.Max(.11f, next.BallZ), next.BallY), root);
                    else if (lead <= StandingTackleLead && pose.tacklePreview.remaining == 0f)
                    {
                        if (next.SimMs == at)
                            AimStandingTackle(ref cue, buffer, j, i, line, now.SimMs);
                        pose.tacklePreview = cue;
                    }
                }
                else if (body.KickedAtMs == at)
                {
                    string kind = StadiumWorld.KickKindOf(body.KickKind, body.KickPower);
                    if (kind == "tap" && lead <= .22f && pose.dribblePreview.remaining == 0f &&
                        pose.knockOnPreview.remaining == 0f)
                    {
                        var actor = now.Players[index];
                        if (body.KickOrigin is { } mark) cue.point = LaunchPoint(mark);
                        if (actor.NextKnockOn && actor.NextKickAtMs == at) pose.knockOnPreview = cue;
                        else pose.dribblePreview = cue;
                    }
                    if (kind == "header" && lead <= .35f && pose.headerIn == 0f)
                    {
                        pose.headerIn = lead;
                        pose.headerPoint = body.KickOrigin is { } header ? LaunchPoint(header) :
                            root + line * .15f + Vector3.up *
                            (next.BallHeightKnown ? Mathf.Clamp(next.BallZ, 1.45f, 2.45f) : 1.85f);
                        PreviewAerialContest(null, null, index, 0, lead, pose.headerPoint, next);
                    }
                }
                else if (pose.controlPreview.remaining == 0f)
                {
                    // A cushion has no kick direction. Use the actual ball
                    // at reception only if it is within the runner's reach.
                    var ball = new Vector3(next.BallX, next.BallHeightKnown ? Mathf.Max(.11f, next.BallZ) : .11f, next.BallY);
                    if ((ball - root).sqrMagnitude > 1.21f) continue;
                    if (ball.y > .405f)
                    {
                        if (lead <= .24f && pose.bodyIn == 0f) { pose.bodyPoint = ball; pose.bodyIn = lead; }
                        continue;
                    }
                    cue.point = ball;
                    pose.nextTouchIn = lead;
                    pose.controlPreview = cue;
                    if (velocity.sqrMagnitude >= 20.25f) pose.touchPreview = cue;
                }
            }
        }
    }

    static void AimStandingTackle(ref TouchPreview cue, IReadOnlyList<StadiumSnapshot> buffer,
        int frame, int index, Vector3 line, long nowMs)
    {
        var hit = buffer[frame];
        // For a live clearance the defender can lunge past the
        // standing reach. On a whistle preserve the shorter foul pose.
        float reach = hit.RestartCause == "foul" ? 1.1f : 1.24f;
        var ball = new Vector3(hit.BallX, Mathf.Max(.11f, hit.BallZ), hit.BallY);
        if ((ball - cue.playerPosition).sqrMagnitude <= reach * reach)
        {
            cue.point = ball;
            return;
        }

        // A clearance can already be leaving the defender on the stamped frame.
        // Recover the last reachable point without retiming the match event.
        if (frame == 0) return;
        var prior = buffer[frame - 1];
        // The ball can be placed for a free kick on the whistle. Aim
        // the challenge at the last live ball, never the restart spot.
        bool whistle = hit.RestartCause == "foul" && hit.RestartStoppedMs == hit.SimMs;
        if (prior.SimMs != hit.SimMs - 100 || prior.SimMs <= nowMs || (!whistle && prior.PlayMode != hit.PlayMode) ||
            !prior.HasBall || prior.BallZ > .44f) return;
        int defender = WorldIndex(prior, index, hit.Players[index].Id);
        if (defender < 0) return;
        var player = prior.Players[defender];
        var root = new Vector3(player.X, 0f, player.Y);
        var mark = new Vector3(prior.BallX, Mathf.Max(.11f, prior.BallZ), prior.BallY);
        if ((mark - root).sqrMagnitude > reach * reach || Vector3.Dot(mark - root, line) <= 0f) return;
        cue.point = mark;
        cue.playerPosition = root;
        cue.playerVelocity = new Vector3(player.Vx, 0f, player.Vy);
        cue.tackleAdvance = (hit.SimMs - prior.SimMs) * .001f;
    }

    static int WorldIndex(StadiumSnapshot world, int hint, string id)
    {
        if (hint < world.Players.Count && world.Players[hint].Id == id) return hint;
        for (int i = 0; i < world.Players.Count; i++)
            if (world.Players[i].Id == id) return i;
        return -1;
    }

    // Only the contact instant is stamped. Start the descent seven pose
    // ticks earlier and allow the same player time to rise after the slide.
    static void StageWorldSlide(ref PlayerPose pose, long at, long now, Vector3 line, Vector3 ball, Vector3 root)
    {
        if (pose.slideTackle.valid || pose.slideIn > 0f || pose.placed) return;
        const int load = 7, duration = 34;
        float age = (now - at) * .001f;
        float sinceStart = age + load / TickRate;
        if (sinceStart < 0f) { pose.slideIn = -sinceStart; return; }
        if (sinceStart >= duration / TickRate) return;
        int contact = Mathf.RoundToInt(at * .001f * TickRate);
        pose.slideTackle = new SlideTackleState {
            valid = true, startTick = contact - load, contactTick = contact, endTick = contact - load + duration,
            direction = line, age = sinceStart, duration = duration / TickRate, contactAge = age,
            contactPosition = root, hasContactPosition = true,
            contactPoint = (ball - root).sqrMagnitude <= 1.2f * 1.2f ? ball : root + line * .8f + Vector3.up * .11f
        };
    }

    /// <summary>What stopped play, as P11's frames name it (P11 ADR-0368), as the player's cause.</summary>
    internal static RestartCause CauseOf(string cause) => cause switch
    {
        "foul" => RestartCause.ContactFoul,
        "offside" => RestartCause.Offside,
        "second_touch" => RestartCause.DoubleTouch,
        "keeper_handling" => RestartCause.KeeperHandling,
        "keeper_holding" => RestartCause.KeeperHolding,
        "goal" => RestartCause.Goal,
        "ball_out" => RestartCause.BallOut,
        _ => RestartCause.None,
    };

    /// <summary>The engine's restart (its `records.restart.mode`) as the player's kind.</summary>
    internal static RestartKind RestartOf(string mode) => mode switch
    {
        "kick_off" => RestartKind.Kickoff,
        "throw_in" => RestartKind.ThrowIn,
        "goal_kick" => RestartKind.GoalKick,
        "corner_kick" => RestartKind.Corner,
        "free_kick" or "direct_free_kick" => RestartKind.Direct,
        "indirect_free_kick" => RestartKind.Indirect,
        "penalty_kick" => RestartKind.Penalty,
        _ => RestartKind.None,
    };

    // Only the packed replay provides an uninterrupted future ball path and
    // ownership at each tick. A streamed World always keeps its own ball.
    int firstPair, lastPair;
    internal bool HasPivotTrack => !IsLive && sampled.authoritativeBall && lastPair >= firstPair && firstPair > 0;

    // Check the buffered play up to the confirmed knock-on. Never
    // redirect a loose ball, a pass or an opponent's intervention.
    internal bool PivotExit(int index,int touchTick,out Vector3 facing,out int exitTick)
    {
        facing=default;
        exitTick=0;
        if(!HasPivotTrack) return false;
        for(int j=firstPair;j<=lastPair;j++)
        {
            var a=clip.frames[j-1];
            var b=clip.frames[j];
            if(a.owner!=index || b.epoch!=a.epoch || Ball(b).y>.16f) return false;
            if(a.tick<=touchTick && b.tick>=touchTick)
                facing=Facing(a,b,index*Fields,Mathf.InverseLerp(a.tick,b.tick,touchTick));
            if(b.owner==index) continue;
            if(b.owner>=0 || b.cues==null) return false;
            for(int k=0;k+5<b.cues.Length;k+=6)
            {
                if(b.cues[k]!=index || (ContactKind)b.cues[k+1]!=ContactKind.Touch ||
                    b.cues[k+2]<=a.tick || !IsOutgoingTouch(a,b,k)) continue;
                exitTick=b.cues[k+2]-1;
                return exitTick-touchTick>=6 && facing.sqrMagnitude>.9f;
            }
            return false;
        }
        return false;
    }

    internal const int PivotAdvanceTicks=2;

    // Locate the player and ball together before the free roll. Leave at
    // least two ticks after the last controlling touch for the push.
    internal bool TryEarlyPush(int index,int release,out TouchPreview push,out Vector3 original)
    {
        push=default;
        original=default;
        int at=release-PivotAdvanceTicks;
        if(at<=sampled.matchSeconds*TickRate || ClearRollUntil(release)<release+10) return false;
        int fields=index*Fields;
        for(int j=firstPair;j<=lastPair;j++)
        {
            var a=clip.frames[j-1];
            var b=clip.frames[j];
            if(b.cues!=null)
                for(int k=0;k+5<b.cues.Length;k+=6)
                    if((ContactKind)b.cues[k+1]==ContactKind.DribbleTap &&
                        b.cues[k+2]>at-1 && b.cues[k+2]<=release+1) return false;
            if(a.tick<=at && at<b.tick)
            {
                if(a.owner!=index || b.owner!=index) return false;
                float t=Mathf.InverseLerp(a.tick,b.tick,at);
                push=new TouchPreview {
                    tick=at, point=SampleFlight(a,b,t,out _,out _),
                    playerPosition=Vector3.Lerp(Ground(a.p,fields),Ground(b.p,fields),t),
                    playerVelocity=Vector3.Lerp(Ground(a.p,fields+2),Ground(b.p,fields+2),t)
                };
            }
            if(b.tick<=release) continue;
            original=SampleFlight(a,b,Mathf.InverseLerp(a.tick,b.tick,release),out _,out _);
            return push.tick==at && push.playerVelocity.sqrMagnitude<20.25f;
        }
        return false;
    }

    int ClearRollUntil(int release)
    {
        int clearUntil=release;
        for(int j=firstPair;j<=lastPair;j++)
        {
            var b=clip.frames[j];
            if(b.tick<=release) continue;
            if(b.epoch!=sampled.epoch || b.owner>=0 || Ball(b).y>.16f) break;
            bool contact=false;
            if(b.cues!=null)
                for(int k=0;k+5<b.cues.Length;k+=6)
                    if(b.cues[k+2]>release+1 && b.cues[k+2]>clip.frames[j-1].tick)
                    {
                        contact=true;
                        break;
                    }
            if(contact) break;
            clearUntil=b.tick;
        }
        return clearUntil;
    }

    // Sample farther along the actual ground roll. Ease the lead away
    // before a challenge, pickup, or change of play in the replay.
    internal bool TryPivotRunout(float tick,int release,float lead,out Vector3 rolling)
    {
        rolling=sampled.ball;
        float room=ClearRollUntil(release)-tick;
        if(room<=4f) return false;
        float target=tick+lead*Mathf.SmoothStep(0f,1f,(room-4f)/12f);
        for(int j=firstPair;j<=lastPair;j++)
        {
            if(clip.frames[j].tick<target) continue;
            rolling=Vector3.Lerp(Ball(clip.frames[j-1]),Ball(clip.frames[j]),
                Mathf.InverseLerp(clip.frames[j-1].tick,clip.frames[j].tick,target));
            return true;
        }
        return false;
    }

    private static Vector3 Ground(int[] values, int offset)
    {
        return new Vector3(values[offset] * 0.01f, 0, values[offset + 1] * 0.01f);
    }

    private static Vector3 Ball(PackedFrame f)
    {
        return new Vector3(f.ball[0], f.ball[1], f.ball[2]) * 0.01f;
    }

    private static bool Released(ContactKind kind)
    {
        return kind == ContactKind.FootRelease || kind == ContactKind.Shot ||
            kind == ContactKind.HandRelease || kind == ContactKind.ThrowIn || kind == ContactKind.CornerKick;
    }

    private static float CueTick(int tick, ContactKind kind, bool physicalBall = false)
    {
        // A launch is applied before ball integration inside its 30 Hz engine step.
        if (physicalBall && (kind == ContactKind.BodyDeflection || kind == ContactKind.BodyCushion || kind == ContactKind.Header))
            return tick * .01f;
        bool beforeStep = physicalBall && (kind == ContactKind.HandHold || kind == ContactKind.HandParry ||
            kind == ContactKind.DribbleTap || kind == ContactKind.StandingTackle || kind == ContactKind.Tackled ||
            kind == ContactKind.SlideTackle);
        return Released(kind) || beforeStep ? tick - 1f : tick;
    }

    private static Vector3 CuePoint(int[] cues, int k)
    {
        return new Vector3(cues[k + 3], cues[k + 4], cues[k + 5]) * 0.01f;
    }

    private static Vector3 SampleBall(PackedFrame a, PackedFrame b, float t)
    {
        Vector3 left = Ball(a), right = Ball(b);
        if (a.epoch != b.epoch || b.cues == null || a.tick == b.tick)
            return Vector3.Lerp(left, right, t);
        float tick = Mathf.Lerp(a.tick, b.tick, t), leftTick = a.tick, rightTick = b.tick;
        for (int k = 0; k + 5 < b.cues.Length; k += 6)
        {
            var kind = (ContactKind)b.cues[k + 1];
            // The feed places a held ball at chest height. Keep its incoming
            // altitude until acquisition; KeeperCollection animates the actual lift.
            if (kind == ContactKind.HandHold && t < 1f && left.y < .82f && right.y > .95f)
                right.y = left.y;
            if (!Released(kind) || b.cues[k + 2] <= a.tick || b.cues[k + 2] > b.tick) continue;
            float at = CueTick(b.cues[k + 2], kind);
            if (at <= tick && at >= leftTick) { leftTick = at; left = CuePoint(b.cues, k); }
            if (at > tick && at <= rightTick) { rightTick = at; right = CuePoint(b.cues, k); }
        }
        return Vector3.Lerp(left, right, Mathf.InverseLerp(leftTick, rightTick, tick));
    }

    private static GroundImpact Impact(PackedFrame frame)
    {
        var values = frame.bounce;
        if (values == null || values.Length < 2 || values[1] <= 0) return default;
        return new GroundImpact {
            timeCode = values[0], speed = values[1] * .01f,
            point = values.Length >= 4 ? new Vector3(values[2] * .01f, .11f, values[3] * .01f) : Ball(frame)
        };
    }

    private static Vector3 SampleFlight(PackedFrame a, PackedFrame b, float t, out float vertical, out GroundImpact impact)
    {
        const float gravity = 9.81f, floor = .11f;
        float tick = Mathf.Lerp(a.tick, b.tick, t);
        Vector3 left = Ball(a), right = Ball(b);
        float leftTick = a.tick, rightTick = b.tick;
        float leftSpeed = a.vertical * .01f, rightSpeed = b.vertical * .01f;
        impact = t >= 1f ? Impact(b) : Impact(a);
        if (a.epoch != b.epoch || a.tick >= b.tick)
        {
            vertical = t >= 1f ? rightSpeed : leftSpeed;
            return t >= 1f ? right : left;
        }

        var hit = Impact(b);
        float hitTick = hit.timeCode * .01f;
        bool bounces = hit.speed > 0f && hitTick > leftTick && hitTick <= rightTick;
        if (bounces && tick >= hitTick) impact = hit;

        if (b.cues != null)
        {
            for (int k = 0; k + 5 < b.cues.Length; k += 6)
            {
                var kind = (ContactKind)b.cues[k + 1];
                int eventTick = b.cues[k + 2];
                if (eventTick <= a.tick || eventTick > b.tick) continue;
                float at = CueTick(eventTick, kind, true);
                var point = CuePoint(b.cues, k);
                if (kind == ContactKind.HandHold)
                {
                    // Free flight ends at the actual glove contact. The keeper
                    // layer carries the ball from there into the chest pose.
                    if (at > tick && at <= rightTick)
                    {
                        rightTick = at;
                        right = point;
                        rightSpeed = right.y > floor ? leftSpeed - gravity * (at - leftTick) / TickRate : 0f;
                    }
                    else if (at <= tick && at >= leftTick)
                    {
                        leftTick = at;
                        left = right;
                        leftSpeed = rightSpeed;
                    }
                    continue;
                }
                if (!Released(kind) && kind != ContactKind.HandParry && kind != ContactKind.DribbleTap &&
                    kind != ContactKind.StandingTackle && kind != ContactKind.SlideTackle) continue;
                if (at <= tick && at >= leftTick)
                {
                    leftTick = at;
                    left = point;
                    float airTime = (b.tick - at) / TickRate;
                    leftSpeed = right.y <= floor && rightSpeed == 0f && !bounces ? 0f : rightSpeed + gravity * airTime;
                    if (bounces && hitTick > at) leftSpeed = -hit.speed + gravity * (hitTick - at) / TickRate;
                }
                else if (at > tick && at <= rightTick)
                {
                    rightTick = at;
                    right = point;
                    rightSpeed = 0f;
                }
            }
        }

        if (b.surface != null && b.surface.Length == 6)
        {
            float at = b.surface[0] * .01f;
            if (at > a.tick && at <= b.tick)
            {
                Vector3 point = new Vector3(b.surface[1],b.surface[2],b.surface[3]) * .01f;
                if (at <= tick && at >= leftTick)
                {
                    leftTick = at;
                    left = point;
                    leftSpeed = b.surface[5] * .01f;
                }
                else if (at > tick && at <= rightTick)
                {
                    rightTick = at;
                    right = point;
                    rightSpeed = b.surface[4] * .01f;
                }
            }
        }

        if (bounces)
        {
            if (b.bounce.Length < 4) hit.point = Vector3.Lerp(Ball(a), Ball(b), Mathf.InverseLerp(a.tick,b.tick,hitTick));
            hit.point.y = floor;
            if (hitTick <= tick && hitTick >= leftTick)
            {
                leftTick = hitTick;
                left = hit.point;
                leftSpeed = right.y <= floor && rightSpeed == 0 ? 0f : rightSpeed + gravity * (rightTick - hitTick) / TickRate;
            }
            else if (hitTick > tick && hitTick <= rightTick)
            {
                rightTick = hitTick;
                right = hit.point;
                rightSpeed = -hit.speed;
            }
            if (tick >= hitTick) impact = hit;
        }

        float span = (rightTick - leftTick) / TickRate;
        float blend = Mathf.InverseLerp(leftTick,rightTick,tick);
        var position = Vector3.Lerp(left,right,blend);
        vertical = Mathf.Lerp(leftSpeed,rightSpeed,blend);
        if (span > 0f && (left.y > floor || right.y > floor || leftSpeed != 0f || rightSpeed != 0f))
        {
            float u = blend, u2 = u * u, u3 = u2 * u;
            float aSlope = leftSpeed * span, bSlope = rightSpeed * span;
            position.y = (2f*u3-3f*u2+1f)*left.y + (u3-2f*u2+u)*aSlope +
                (-2f*u3+3f*u2)*right.y + (u3-u2)*bSlope;
            vertical = ((6f*u2-6f*u)*(left.y-right.y) + (3f*u2-4f*u+1f)*aSlope +
                (3f*u2-2f*u)*bSlope) / span;
        }
        position.y = Mathf.Max(floor,position.y);
        return position;
    }

    private void ApplyContacts(PackedFrame source, float tick)
    {
        if (source.cues == null) return;
        for (int k = 0; k + 5 < source.cues.Length; k += 6)
        {
            int i = source.cues[k];
            var kind = (ContactKind)source.cues[k + 1];
            float contactTick = CueTick(source.cues[k + 2], kind, sampled.authoritativeBall);
            float age = (tick - contactTick) / TickRate;
            if (i < 0 || i >= sampled.players.Length || age < -0.0001f ||
                (age > .61f && (kind != ContactKind.HandHold || !sampled.authoritativeBall))) continue;
            ref var player = ref sampled.players[i];
            if (kind == ContactKind.Tackled)
            {
                if (sampled.authoritativeBall && age < .44f &&
                    (!player.tackleLoss.valid || player.tackleLoss.age >= age))
                    player.tackleLoss = new TackleLoss {
                        valid = true, tick = Mathf.RoundToInt(contactTick),
                        age = Mathf.Max(0f, age), point = CuePoint(source.cues, k)
                    };
                continue;
            }
            if ((kind == ContactKind.SlideTackle || player.contactKind == ContactKind.SlideTackle) &&
                player.contactAge >= 0f && age > player.contactAge + .001f) continue;
            player.contactKind = kind;
            player.contactPoint = kind == ContactKind.HandHold ? sampled.ball : CuePoint(source.cues, k);
            player.contactAge = kind == ContactKind.HandHold ? 0f : Mathf.Max(0f, age);
            if (kind == ContactKind.HandHold && sampled.authoritativeBall)
                player.handPoint = CuePoint(source.cues,k);
            if (kind == ContactKind.HandRelease)
                player.kickDirection = HandDelivery(source, i, player.facing);
            player.contactPassLofted = IsLoftedPass(source, k);
            if (kind == ContactKind.CornerKick)
            {
                player.cornerLofted = source.vertical > 180;
                Vector3 lane = Ball(source) - player.contactPoint;
                lane.y = 0f;
                if (lane.sqrMagnitude > .0025f) player.kickDirection = lane.normalized;
            }
        }
    }

    private static bool IsLoftedPass(PackedFrame source, int cue)
    {
        // A rising ball shortly after a ground launch distinguishes a lofted
        // delivery from a firm ground pass or an outgoing touch in the air.
        return source.cues[cue + 1] == (int)ContactKind.FootRelease &&
            source.tick - source.cues[cue + 2] <= 2 &&
            source.cues[cue + 4] <= 38 && source.vertical >= 300;
    }

    // A keeper's display carry is offset from the controller's planar center.
    // Use the base position to recover the actual heading of an underarm pass.
    private static Vector3 HandDelivery(PackedFrame packet, int player, Vector3 fallback)
    {
        Vector3 lane = Vector3.ProjectOnPlane(Ball(packet) - Ground(packet.p, player * Fields), Vector3.up);
        return lane.sqrMagnitude > .0025f ? lane.normalized : fallback;
    }

    private void ApplySlides(PackedFrame before, PackedFrame source, float tick, bool previewOnly)
    {
        if (!sampled.authoritativeBall || source.slide == null) return;
        var rows = source.slide;
        const int fields = 11;
        for (int k = 0; k + fields <= rows.Length; k += fields)
        {
            int index = rows[k], start = rows[k + 1] - 1, end = rows[k + 3] - 1;
            if (index < 0 || index >= sampled.players.Length || start < 0 || end <= start) continue;
            ref var player = ref sampled.players[index];
            if (player.keeper) continue;
            ref var slide = ref player.slideTackle;
            int contact = rows[k + 2] < 0 ? -1 : rows[k + 2] - 1;
            if (previewOnly)
            {
                // Only telegraph the final loading step. A future slide must
                // not make the defender a grounded tackler before its start.
                if (!slide.valid && start > tick && start <= tick + 5 && before.epoch == source.epoch)
                {
                    float remaining = (start - tick) / TickRate;
                    if (player.slideIn <= 0f || remaining < player.slideIn) player.slideIn = remaining;
                }
                // Look ahead for the boot target only after the slide has actually begun.
                if (!slide.valid || slide.startTick != start || contact < tick || contact > tick + ThrowPreviewTicks)
                    continue;
            }
            else
            {
                if (tick < start) continue;
                if (tick >= end)
                {
                    if (slide.valid && slide.startTick == start) slide = default;
                    continue;
                }
                var direction = new Vector3(rows[k + 4],0f,rows[k + 5]).normalized;
                if (direction == Vector3.zero) continue;
                if (!slide.valid || slide.startTick != start)
                    slide = new SlideTackleState { valid = true, startTick = start, contactTick = -1 };
                slide.endTick = end;
                slide.age = (tick - start) / TickRate;
                slide.duration = (end - start) / TickRate;
                slide.origin = new Vector3(rows[k + 6],0f,rows[k + 7]) * .01f;
                slide.direction = direction;
            }
            if (contact < start || contact >= end) continue;
            slide.contactTick = contact;
            slide.contactAge = (tick - contact) / TickRate;
            slide.contactPoint = new Vector3(rows[k + 8],rows[k + 9],rows[k + 10]) * .01f;
            if (before.epoch != source.epoch || contact < before.tick || contact > source.tick) continue;
            int offset = index * Fields;
            float blend = Mathf.InverseLerp(before.tick,source.tick,contact);
            slide.contactPosition = Vector3.Lerp(Ground(before.p,offset),Ground(source.p,offset),blend);
            slide.hasContactPosition = true;
        }
    }

    internal struct AerialContest
    {
        public float remaining, distance;
        public Vector3 point;
        public bool challenger;
    }

    // Choose the closest rival at the header, not the closest runner now.
    // This keeps the jumping role stable as the players cross paths.
    void PreviewAerialContest(PackedFrame before,PackedFrame source,int winner,float at,float remaining,Vector3 point,
        StadiumSnapshot world = null)
    {
        if (point.y < 1.42f) return;
        if (world == null && (before.epoch != source.epoch || at < before.tick || at > source.tick)) return;
        float blend = world == null ? Mathf.InverseLerp(before.tick,source.tick,at) : 0f;
        Vector3 ground=new Vector3(point.x,0f,point.z);
        int challenger=-1;
        float nearest=1.16f;
        for(int i=0;i<sampled.players.Length;i++)
        {
            ref var player=ref sampled.players[i];
            if(i==winner || player.keeper || (player.aerial.remaining>0f && player.aerial.remaining<=remaining)) continue;
            Vector3 position;
            if (world != null)
            {
                if (player.id == null || player.placed) continue;
                int index = WorldIndex(world, i, player.id);
                if (index < 0) continue;
                var body = world.Players[index];
                position = new Vector3(body.X, 0f, body.Y);
            }
            else
            {
                int offset=i*Fields;
                position=Vector3.Lerp(Ground(before.p,offset),Ground(source.p,offset),blend);
            }
            float distance=Vector3.Distance(ground,position);
            if(distance>2.05f) continue;
            player.aerial=new AerialContest { remaining=remaining, point=point, distance=distance };
            if(player.team==sampled.players[winner].team || distance>=nearest) continue;
            nearest=distance;
            challenger=i;
        }
        if(challenger>=0) sampled.players[challenger].aerial.challenger=true;
    }

    private void ApplyUpcomingContacts(PackedFrame before,PackedFrame source,float tick)
    {
        if(source.cues==null) return;
        for(int k=0;k+5<source.cues.Length;k+=6)
        {
            var kind=(ContactKind)source.cues[k+1];
            if (sampled.authoritativeBall && kind == ContactKind.StandingTackle)
            {
                int index=source.cues[k], at=source.cues[k+2]-1;
                float lead=(at-tick)/TickRate;
                if (index<0 || index>=sampled.players.Length || lead<=0 || lead>StandingTackleLead ||
                    at<before.tick || at>source.tick) continue;
                ref var defender=ref sampled.players[index];
                if (defender.keeper || (defender.tacklePreview.remaining>0 && defender.tacklePreview.remaining<=lead)) continue;
                int offset=index*Fields;
                float t=Mathf.InverseLerp(before.tick,source.tick,at);
                defender.tacklePreview=new TouchPreview {
                    tick=at, remaining=lead, point=CuePoint(source.cues,k),
                    playerPosition=Vector3.Lerp(Ground(before.p,offset),Ground(source.p,offset),t),
                    playerVelocity=Vector3.Lerp(Ground(before.p,offset+2),Ground(source.p,offset+2),t)
                };
                continue;
            }
            if (sampled.authoritativeBall && kind == ContactKind.DribbleTap)
            {
                int contactTick = source.cues[k+2] - 1, index = source.cues[k];
                float lead = (contactTick-tick) / TickRate;
                if (lead <= 0f || lead > .22f || index < 0 || index >= sampled.players.Length) continue;
                ref var carrier = ref sampled.players[index];
                // Queue a confirmed first tap while chasing the ball, so the
                // receiving boot can start its swing before the pickup tick.
                if (carrier.keeper || (!carrier.possession && before.owner != index && source.owner != index) ||
                    contactTick < before.tick || contactTick > source.tick ||
                    (carrier.dribblePreview.remaining > 0f && carrier.dribblePreview.remaining <= lead)) continue;
                int fields = index*Fields;
                float tapBlend = Mathf.InverseLerp(before.tick,source.tick,contactTick);
                carrier.dribblePreview = new TouchPreview {
                    tick = contactTick, remaining = lead, point = CuePoint(source.cues,k),
                    playerPosition = Vector3.Lerp(Ground(before.p,fields),Ground(source.p,fields),tapBlend),
                    playerVelocity = Vector3.Lerp(Ground(before.p,fields+2),Ground(source.p,fields+2),tapBlend)
                };
                if (carrier.nextTouchIn == 0f || lead < carrier.nextTouchIn) carrier.nextTouchIn = lead;
                continue;
            }
            if (sampled.authoritativeBall && (kind == ContactKind.BodyCushion || kind == ContactKind.Header))
            {
                var bodyTick = CueTick(source.cues[k+2],kind,true);
                float secondsToBody = (bodyTick - tick) / TickRate;
                int index = source.cues[k];
                float lead = kind == ContactKind.Header ? .35f : .24f;
                if (secondsToBody <= 0f || secondsToBody > lead || index < 0 || index >= sampled.players.Length) continue;
                ref var receiver = ref sampled.players[index];
                if (kind == ContactKind.Header)
                {
                    if (receiver.headerIn > 0f && receiver.headerIn <= secondsToBody) continue;
                    receiver.headerIn = secondsToBody;
                    receiver.headerPoint = CuePoint(source.cues,k);
                    PreviewAerialContest(before,source,index,bodyTick,secondsToBody,receiver.headerPoint);
                }
                else
                {
                    if (receiver.bodyIn > 0f && receiver.bodyIn <= secondsToBody) continue;
                    receiver.bodyIn = secondsToBody;
                    receiver.bodyPoint = CuePoint(source.cues,k);
                }
                continue;
            }
            if (sampled.authoritativeBall && (kind == ContactKind.HandHold || kind == ContactKind.HandParry))
            {
                float until = CueTick(source.cues[k+2],kind,true) - tick;
                int keeper = source.cues[k];
                if (until <= 0f || until > KickPreviewTicks || keeper < 0 || keeper >= sampled.players.Length) continue;
                ref var candidate = ref sampled.players[keeper];
                float handSeconds = until / TickRate;
                if (!candidate.keeper || candidate.possession || (candidate.handIn > 0f && candidate.handIn <= handSeconds)) continue;
                candidate.upcomingHand = kind;
                candidate.handIn = handSeconds;
                candidate.handPoint = CuePoint(source.cues,k);
                continue;
            }
            if (sampled.authoritativeBall && sampled.restart.kind == RestartKind.ThrowIn &&
                before.epoch == sampled.epoch && source.epoch == sampled.epoch &&
                (kind == ContactKind.ThrowSetup || kind == ContactKind.ThrowIn))
                PreviewThrowPreparation(before,source,k,tick,kind);
            if(!Released(kind)) continue;
            float remaining=CueTick(source.cues[k+2],kind)-tick;
            int i=source.cues[k];
            bool loftedPass = IsLoftedPass(source, k);
            int limit = kind == ContactKind.ThrowIn ? ThrowPreviewTicks :
                kind == ContactKind.CornerKick ? CornerPreviewTicks :
                loftedPass ? LoftedPassPreviewTicks : KickPreviewTicks;
            if(remaining<=0 || remaining>limit || i<0 || i>=sampled.players.Length) continue;
            ref var player=ref sampled.players[i];
            float seconds=remaining/TickRate;
            if(kind == ContactKind.HandRelease || kind == ContactKind.ThrowIn)
            {
                var setup = kind == ContactKind.HandRelease ? ContactKind.HandHold : ContactKind.ThrowSetup;
                if (player.contactKind != setup || (player.kickIn >= 0f && player.kickIn <= seconds)) continue;
                Vector3 lane = kind == ContactKind.HandRelease ? HandDelivery(source, i, player.facing) :
                    Vector3.ProjectOnPlane(Ball(source) - player.contactPoint, Vector3.up).normalized;
                if (lane.sqrMagnitude < .01f) continue;
                player.kickIn = seconds;
                player.kickDirection = lane;
                player.kickPoint = CuePoint(source.cues,k);
                if (kind == ContactKind.ThrowIn)
                {
                    sampled.ball = ThrowWindupPoint(player.contactPoint,lane,remaining);
                }
                continue;
            }
            if(player.upcomingKick!=ContactKind.None && player.kickIn<=seconds) continue;
            player.upcomingKick=kind;
            player.upcomingPassLofted = loftedPass;
            if (kind == ContactKind.CornerKick) player.cornerLofted = source.vertical > 180;
            player.kickIn=seconds;
            player.kickPoint=CuePoint(source.cues,k);
            Vector3 outgoing=Ball(source)-player.kickPoint;
            outgoing.y=0;
            player.kickDirection=outgoing.sqrMagnitude>.0025f?outgoing.normalized:player.facing;
            float hit = CueTick(source.cues[k+2],kind);
            player.kickSamplePosition = player.kickSampleFacing = Vector3.zero;
            if (before.epoch != source.epoch || hit < before.tick || hit > source.tick) continue;
            float blend = Mathf.InverseLerp(before.tick,source.tick,hit);
            int field = i * Fields;
            player.kickSamplePosition = Vector3.Lerp(Ground(before.p,field),Ground(source.p,field),blend);
            player.kickSampleFacing = Facing(before,source,field,blend);
        }
    }

    private void PreviewThrowPreparation(PackedFrame before,PackedFrame future,int cue,float tick,ContactKind kind)
    {
        int index = future.cues[cue];
        float contact = CueTick(future.cues[cue+2],kind);
        float lead = (contact-tick)/TickRate;
        if (index < 0 || index >= sampled.players.Length || lead <= 0f || lead > ThrowPreparationLead)
            return;
        ref var player = ref sampled.players[index];
        if (player.keeper || player.team != sampled.restart.team ||
            player.contactKind == ContactKind.ThrowSetup || player.contactKind == ContactKind.ThrowIn)
            return;

        if (player.throwPreparationIn > 0f && player.throwPreparationIn <= lead)
        {
            if (kind != ContactKind.ThrowIn || player.throwPreparationKind != ContactKind.ThrowSetup ||
                player.throwPreparationReleaseIn > 0f || lead-player.throwPreparationIn <= .001f)
                return;
            Vector3 direction=Vector3.ProjectOnPlane(Ball(future)-player.throwPreparationPoint,Vector3.up).normalized;
            if (direction.sqrMagnitude < .01f) return;
            player.throwPreparationReleaseIn=lead-player.throwPreparationIn;
            player.throwPreparationGrip=ThrowWindupPoint(player.throwPreparationPoint,direction,player.throwPreparationReleaseIn*TickRate);
            return;
        }

        player.throwPreparationKind=kind;
        player.throwPreparationIn = lead;
        player.throwPreparationPoint = player.throwPreparationGrip = CuePoint(future.cues,cue);
        player.throwPreparationFacing = Facing(before,future,index*Fields,Mathf.InverseLerp(before.tick,future.tick,contact));
    }

    static Vector3 ThrowWindupPoint(Vector3 point,Vector3 lane,float remaining)
    {
        float phase = 1f - remaining / ThrowPreviewTicks;
        // The load travels slowly over the crown. The forward swing
        // accelerates into the authoritative launch position and time.
        float drive = Mathf.InverseLerp(.65f,1f,phase);
        float load = Mathf.SmoothStep(0f,1f,phase/.65f) * (1f-drive*drive*drive);
        return point-lane*(.43f*load) + Vector3.up*(.040f*Mathf.Sin(Mathf.PI*phase)-.15f*load);
    }

    private void ApplyUpcomingTouches(PackedFrame a,PackedFrame b,float tick)
    {
        if (b.cues == null || a.epoch != b.epoch || a.tick >= b.tick) return;
        for (int k = 0; k + 5 < b.cues.Length; k += 6)
        {
            if ((ContactKind)b.cues[k + 1] != ContactKind.Touch) continue;
            int index = b.cues[k], at = b.cues[k + 2];
            float remaining = (at - tick) / TickRate;
            if (at <= a.tick || at > b.tick || remaining <= .001f || remaining > .55f ||
                index < 0 || index >= sampled.players.Length) continue;
            ref var player = ref sampled.players[index];
            if (player.nextTouchIn == 0f || remaining < player.nextTouchIn) player.nextTouchIn = remaining;
            if (remaining > .39f) continue;
            bool losingControl = a.owner == index && b.owner != index;
            bool routine = (a.owner == index || player.possession) && !losingControl &&
                HasRecentTouch(a, index, at);
            if (player.keeper || routine) continue;
            // A runner can accelerate through the sprint threshold in the
            // last step. Test the speed at impact below before committing.
            bool sprint = player.velocity.sqrMagnitude >= 12.25f &&
                (player.touchPreview.remaining <= 0 || player.touchPreview.remaining > remaining);
            // Possession can be recorded one snapshot before the receive cue.
            bool control = sampled.authoritativeBall && (!player.possession || a.owner != index || player.tackleLoss.valid) &&
                b.owner == index &&
                (player.controlPreview.remaining <= 0 || player.controlPreview.remaining > remaining);
            int fields = index * Fields;
            float knockRemaining = remaining - 1f/TickRate;
            if (sampled.authoritativeBall && knockRemaining > .001f && knockRemaining <= .22f &&
                losingControl && b.owner < 0 && at-1 >= a.tick &&
                (player.knockOnPreview.remaining <= 0 || player.knockOnPreview.remaining > knockRemaining) &&
                IsOutgoingTouch(a,b,k))
            {
                // The engine advances the free ball in the release tick.
                // Stage the boot one tick earlier against the displayed ball.
                float earlier=Mathf.InverseLerp(a.tick,b.tick,at-1);
                var atPush=Vector3.Lerp(Ground(a.p,fields+2),Ground(b.p,fields+2),earlier);
                // Fast, extended touches already have a dedicated sprint solve.
                if(atPush.sqrMagnitude<20.25f)
                    player.knockOnPreview = new TouchPreview {
                        tick=at-1, remaining=knockRemaining, point=SampleFlight(a,b,earlier,out _,out _),
                        playerPosition=Vector3.Lerp(Ground(a.p,fields),Ground(b.p,fields),earlier),
                        playerVelocity=atPush
                    };
            }
            // A player can get a toe to a loose pass without gaining
            // possession. Preview that step separately from a controlled trap.
            bool loose = sampled.authoritativeBall && a.owner < 0 && b.owner < 0 &&
                (player.reachPreview.remaining <= 0 || player.reachPreview.remaining > remaining);
            if (!sprint && !control && !loose) continue;
            float blend = Mathf.InverseLerp(a.tick,b.tick,at);
            var velocity = Vector3.Lerp(Ground(a.p,fields+2),Ground(b.p,fields+2),blend);
            if (!control && !loose && velocity.sqrMagnitude < 20.25f) continue;
            Vector3 ball = sampled.authoritativeBall ? SampleFlight(a,b,blend,out _,out _) : SampleBall(a,b,blend);
            var preview = new TouchPreview {
                tick = at, remaining = remaining, point = ball,
                playerPosition = Vector3.Lerp(Ground(a.p,fields),Ground(b.p,fields),blend),
                playerVelocity = velocity
            };
            if (sprint && velocity.sqrMagnitude >= 20.25f) player.touchPreview = preview;
            if (control && ball.y <= .405f) player.controlPreview = preview;
            if (loose && ball.y <= .405f)
            {
                var lane = Vector3.ProjectOnPlane(ball-preview.playerPosition,Vector3.up);
                // A loose ball a stride ahead already needs a reaching step
                // at jogging speed. Give it the same lead as an extended trap.
                float reach = ball.y > .23f ? .39f : velocity.sqrMagnitude < 20.25f ? .78f : 1f;
                if (lane.sqrMagnitude > reach*reach && lane.sqrMagnitude <= 1.30f*1.30f)
                    player.reachPreview = preview;
            }
        }
    }

    static bool IsOutgoingTouch(PackedFrame before,PackedFrame after,int contact)
    {
        Vector3 point=CuePoint(after.cues,contact);
        // Distinguish the owner's deliberate push into space from close
        // control or a ball dislodged by a simultaneous challenge.
        if(point.y>.24f || (point-Ball(before)).sqrMagnitude>.68f*.68f ||
            (Ball(after)-point).sqrMagnitude<.075f*.075f) return false;
        int tick=after.cues[contact+2];
        for(int k=0;k+5<after.cues.Length;k+=6)
        {
            var kind=(ContactKind)after.cues[k+1];
            if(Mathf.Abs(after.cues[k+2]-tick)<=1 &&
                (kind==ContactKind.StandingTackle || kind==ContactKind.SlideTackle || kind==ContactKind.Tackled))
                return false;
        }
        return true;
    }

    private static bool HasRecentTouch(PackedFrame frame, int player, int at)
    {
        if (frame.cues == null) return false;
        for (int k = 0; k + 5 < frame.cues.Length; k += 6)
            if (frame.cues[k] == player &&
                (frame.cues[k + 1] == (int)ContactKind.Touch || frame.cues[k + 1] == (int)ContactKind.StandingTackle) &&
                at - frame.cues[k + 2] <= 6)
                return true;
        return false;
    }

    private static Vector3 Facing(PackedFrame a,PackedFrame b,int field,float blend)
    {
        float start = a.p[field+4] * .001f * Mathf.Rad2Deg;
        float end = b.p[field+4] * .001f * Mathf.Rad2Deg;
        float angle = Mathf.LerpAngle(start,end,blend) * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
    }

    private static MatchStats ReadStats(int[] stats)
    {
        if (stats == null || stats.Length < 6) return default;
        var result = new MatchStats {
            available = true, homePossessionTicks = stats[0], awayPossessionTicks = stats[1],
            homeShots = stats[2], awayShots = stats[3],
            homePassAttempts = stats[4], awayPassAttempts = stats[5],
        };
        if (stats.Length < 18) return result;
        result.hasDetailedStats = true;
        result.homeShotsOnTarget = stats[6];
        result.awayShotsOnTarget = stats[7];
        result.homeCompletedPasses = stats[8];
        result.awayCompletedPasses = stats[9];
        result.homeSaves = stats[10];
        result.awaySaves = stats[11];
        result.homeTacklesWon = stats[12];
        result.awayTacklesWon = stats[13];
        result.homeCorners = stats[14];
        result.awayCorners = stats[15];
        result.homeFouls = stats[16];
        result.awayFouls = stats[17];
        return result;
    }

    private Frame Unpack(PackedFrame a, PackedFrame b, float t, RosterEntry[] roster, string[] teams, bool authoritativeBall, bool recording = false)
    {
        bool upcomingGoal = a.epoch != b.epoch && b.home+b.away == a.home+a.away+1;
        sampled.goalLeadSeconds = upcomingGoal && t < 1f ? t * (b.tick-a.tick) / TickRate : 0f;
        // A ball reset during the same stoppage must not freeze the fall
        // for a sample, then advance two frames in one go.
        float motionTick = Mathf.Lerp(a.tick, b.tick, t);
        // A foul is signaled in place. Preserve the final approach across
        // the whistle, but still cut when the ball is put on its mark.
        bool whistle = b.restart?.Length >= 10 && b.restart[1] == (int)RestartCause.ContactFoul &&
            a.tick < b.restart[3] && b.tick < b.restart[4];
        if (a.epoch != b.epoch && !whistle) t = t < 1f ? 0f : 1f;
        var moment = t < 1f ? a : b;
        sampled.epoch = moment.epoch;
        sampled.livePose = false;
        sampled.authoritativeBall = authoritativeBall;
        sampled.ballVerticalSpeed = 0f;
        sampled.ballCurvature = authoritativeBall ? moment.curvature * .00001f : 0f;
        sampled.ballImpact = default;
        sampled.goalCrossing = default;
        sampled.goalScorer = moment.goalScorer;
        var exit = upcomingGoal ? b.exit : moment.exit;
        if (authoritativeBall && exit != null && exit.Length == 7)
        {
            sampled.goalCrossing = new GoalCrossing {
                time = exit[0] / (100f * TickRate),
                team = upcomingGoal ? (b.home > a.home ? 0 : 1) : -1,
                point = new Vector3(exit[1],exit[2],exit[3]) * .01f,
                velocity = new Vector3(exit[4],exit[5],exit[6]) * .01f
            };
        }
        sampled.ball = authoritativeBall ? SampleFlight(a,b,t,out sampled.ballVerticalSpeed,out sampled.ballImpact) : SampleBall(a,b,t);
        if (whistle && authoritativeBall)
        {
            sampled.ball = Vector3.Lerp(Ball(a), Ball(b), t);
            sampled.ballVerticalSpeed = Mathf.Lerp(a.vertical, b.vertical, t) * .01f;
        }
        float tick = Mathf.Lerp(a.tick, b.tick, t);
        sampled.matchSeconds = tick / TickRate;
        sampled.clockSeconds = Mathf.Lerp(ClockTick(a), ClockTick(b), t) / TickRate;
        sampled.stats = ReadStats(moment.stats);
        sampled.periodEnd = default;
        if (moment.periodEnd != null && moment.periodEnd.Length == 2)
        {
            int periodTick = moment.periodEnd[1];
            sampled.periodEnd = new PeriodEnd {
                kind = (PeriodEndKind)moment.periodEnd[0], tick = periodTick,
                age = Mathf.Max(0f, tick - periodTick) / TickRate,
            };
        }
        sampled.restart = default;
        var restart = moment.restart;
        if (restart != null && restart.Length >= 10)
        {
            bool sameIncident = a.restart?.Length >= 10 && b.restart?.Length >= 10 &&
                a.restart[3] == b.restart[3] && a.restart[1] == (int)RestartCause.ContactFoul;
            float ageTick = sameIncident ? motionTick : tick;
            sampled.restart = new RestartState {
                kind = (RestartKind)restart[0], cause = (RestartCause)restart[1], team = restart[2], tick = restart[3],
                age = Mathf.Max(0f, ageTick-restart[3]) / TickRate, setup = tick >= restart[4],
                wait = Mathf.Max(0f, restart[5]-tick) / TickRate,
                point = new Vector3(restart[6]*.01f, 0f, restart[7]*.01f),
                offender = restart[8], victim = restart[9], endsHalf = restart.Length > 10 && restart[10] != 0,
            };
        }
        sampled.homeScore = moment.home;
        sampled.awayScore = moment.away;
        sampled.homeName = teams[0];
        sampled.awayName = teams[1];
        // Replays alone can provide the intervening 30 Hz control sample.
        // Leave older clips, live play and discontinuities neutral.
        int radarOwner = -1;
        if (recording && b.middleOwner != 0 && a.epoch == b.epoch && b.tick == a.tick + 2 &&
            !sampled.restart.Active && sampled.periodEnd.kind == PeriodEndKind.None)
        {
            radarOwner = tick >= b.tick - .001f ? b.owner :
                tick >= a.tick + 1f - .001f ? b.middleOwner - 1 : a.owner;
        }
        if (sampled.players == null || sampled.players.Length != roster.Length)
            sampled.players = new PlayerPose[roster.Length];
        for (int i = 0; i < roster.Length; i++)
        {
            int k = i * Fields;
            // A set piece can hold a support runner at a fixed mark with
            // launch velocity still in the feed. Keep the feet at rest until
            // the player actually starts moving, including in older replays.
            bool waiting = sampled.restart.Active && sampled.restart.setup &&
                a.tick != b.tick && a.epoch == b.epoch && a.p[k] == b.p[k] && a.p[k+1] == b.p[k+1];
            // The first wall entry is jump height in cm, followed by roster indices.
            bool wallA = a.wall != null && a.wall.Length > 1 && Array.IndexOf(a.wall, i, 1) >= 0;
            bool wallB = b.wall != null && b.wall.Length > 1 && Array.IndexOf(b.wall, i, 1) >= 0;
            // (a move faster than any run is a placing: no glide across the pitch, the feet not left behind)
            Vector3 fromA = Ground(a.p, k), toB = Ground(b.p, k);
            float span = (b.tick - a.tick) / TickRate;
            bool placed = a.epoch == b.epoch && span > 0f && (toB - fromA).magnitude > Mathf.Max(.5f, 12f * span);
            sampled.players[i] = new PlayerPose {
                placed = placed && t > 0f,
                wallMember = t < .5f ? wallA : wallB,
                wallLift = Mathf.Lerp(wallA ? a.wall[0] * .01f : 0f, wallB ? b.wall[0] * .01f : 0f, t),
                id = roster[i].id, name = roster[i].name, team = roster[i].team, number = roster[i].number, squadV4 = roster[i].squadV4, keeper = roster[i].keeper,
                // (a clip's roster: its home side A, its names its own)
                side = roster[i].team == 0 ? "A" : "B", displayName = roster[i].name,
                possession = moment.owner == i,
                radarControl = radarOwner == i,
                position = placed ? (t > 0f ? toB : fromA) : Vector3.Lerp(fromA, toB, t),
                velocity = waiting || placed ? Vector3.zero : Vector3.Lerp(Ground(a.p, k + 2), Ground(b.p, k + 2), t),
                facing = Facing(a,b,k,t),
                contact = Mathf.Lerp(a.p[k + 5], b.p[k + 5], t) / 255f,
                shot = Mathf.Lerp(a.p[k + 6], b.p[k + 6], t) / 255f,
                kickIn = -1f,
                contactAge = -1f
            };
        }
        if (t < 1f)
        {
            ApplyContacts(a,tick);
            ApplySlides(a,a,tick,previewOnly: false);
        }
        if (a.epoch == b.epoch || t >= 1f)
        {
            ApplyContacts(b,tick);
            ApplySlides(a,b,tick,previewOnly: false);
            ApplyUpcomingContacts(a,b,tick);
            ApplyUpcomingTouches(a,b,tick);
        }
        return sampled;
    }

    static int ClockTick(PackedFrame frame) => frame.matchClock?.Length == 1 ? frame.matchClock[0] : frame.tick;
}
