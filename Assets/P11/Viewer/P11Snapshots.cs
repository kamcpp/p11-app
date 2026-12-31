// P11's frames as the Stadium Viewer draws them (step 1.6.4): each MatchFrame of the protocol layer a
// StadiumSnapshot, the lab viewer's own picture. P11's Pitch runs 0 to 105 by 0 to 68 meters; the viewer's is
// centered, its goals at ±52.5. Each Player's latest action comes with its frame (P11 ADR-0368), animated as the
// lab's contacts; a frame stored before them carries none, and a kick is seen where the ball leaps away from a Player.
using System;
using System.Collections.Generic;
using P11.Protocol;
using Vexus.Viewer.World;

namespace P11.Viewer
{
    public sealed class P11Snapshots
    {
        /// <summary>Next buffered animation sample, or the end of the render interval.</summary>
        public static long IntermediateTime(long previousMs, long nowMs)
        {
            long span = nowMs - previousMs;
            if (span < 23 || span > 75 || previousMs < 0) return nowMs;
            // Align to the match grid. P11 presents whole milliseconds, so
            // a rendered 30 Hz interval may be either 33 or 34 ms long.
            long next = (long)Math.Round((Math.Round(previousMs * .06) + 1) * (1000.0 / 60));
            return next > previousMs && next < nowMs - 5 ? next : previousMs + span / 2;
        }

        /// <summary>The Pitch's half length and half width, meters.</summary>
        public const float HalfLength = 52.5f, HalfWidth = 34f;

        /// <summary>A kick seen: the ball faster by this much (m/s) from one frame to the next, by a Player.</summary>
        const float KickLeap = 4f;

        /// <summary>How near the ball a Player must be to have kicked it, meters.</summary>
        const float KickReach = 1.6f;

        /// <summary>The sides' names and colors, as the Watch list gives them (the web viewer's blue and red).</summary>
        public string HomeName = "Home", AwayName = "Away";
        public string HomeColor = "#1E63D6", AwayColor = "#E0262B";
        /// <summary>The sides' trims (their kits' second colors, P11 ADR-0340).</summary>
        public string HomeTrim = "#FFFFFF", AwayTrim = "#FFFFFF";

        /// <summary>Whether the stream carries no Stamina nor Condition (a viewer 30 seconds behind): then no bars; else
        /// a 0 is an empty bar, shown (kam: "dont do it, show it empty").</summary>
        public bool Stripped;

        /// <summary>The Players' names by id, as far as they are known (a Bot's are none).</summary>
        public readonly Dictionary<string, string> Names = new Dictionary<string, string>();

        /// <summary>The sides' captains, by id (their Teams' tactics name them; a Bot has none).</summary>
        public readonly HashSet<string> Captains = new HashSet<string>();

        MatchFrame previous;
        readonly Dictionary<string, (float x, float y)> openingMarks = new();
        // Only the presentation lags a forced placement. Keep the
        // wire frames intact for action detection and the next tick's velocity.
        readonly Dictionary<string, (float x, float y)> returning = new();
        // The wire repeats the latest action. Remember its original presentation
        // time and launch trajectory, including through a stopped clock.
        readonly Dictionary<string, (uint tick, string kind, long at, bool lofted, bool corner, (float, float, float)? origin, bool dropped)> launches = new();
        readonly Dictionary<string, (uint tick, long at, (float, float, float, float, float) mark)> hands = new();
        readonly Dictionary<string, (uint tick, string kind, long at)> challenges = new();
        long lastSim = -1;
        long changeEndsStart;
        long foulPlacementStart;
        Side? retiringSide;
        readonly Dictionary<string, (long at, float power, float dir)> kicks = new Dictionary<string, (long, float, float)>();
        /// <summary>Whether the stream carries the Players' actions (P11 ADR-0368): then nothing is guessed.</summary>
        bool actionsCarried;
        /// <summary>The restart under way: the tick play stopped at, and when this snapshot's time first saw it (its
        /// age read on this snapshot's clock, which runs on while a tick stands: P11 todo 1.5.57).</summary>
        uint? restartStopped;
        long restartSeenMs;
        /// <summary>The referee's last call, as the lab's World carries it: each new stoppage, each kick-off taken;
        /// whistled once each (P11 todo 1.5.57).</summary>
        string call;
        long callAtMs = -1;
        bool kickOffWaiting;

        /// <summary>Half-time's break has a frame every half second, five snapshots' time.</summary>
        const int BreakSnapshots = 5;
        /// <summary>Lost frames of the break are made up for so far, 5 seconds.</summary>
        const int MostSnapshots = 50;

        /// <summary>The snapshots of the time a frame stands for, 100 ms each: one, but in half-time's break, so the Players
        /// change ends in real time (each frame taken for 100 ms, they ran a tenth of a second and stood for four: kam, "in
        /// the half break, why are they lagging when changing the sides?", P11 todo 2.6j).</summary>
        public IEnumerable<StadiumSnapshot> Span(MatchFrame f)
        {
            int spans = 1;
            if (f.Phase == Phase.HalfTime && previous?.Phase == Phase.HalfTime && previous.Tick == f.Tick && f.PauseFrame > previous.PauseFrame)
                spans = (int)Math.Min(MostSnapshots, (f.PauseFrame - previous.PauseFrame) * BreakSnapshots);
            for (int i = 0; i < spans; i++) yield return From(f);
        }

        /// <summary>The snapshot of a frame, the one before it giving velocities and kicks.</summary>
        public StadiumSnapshot From(MatchFrame f)
        {
            // the frame's time, always on: its tick's, or 100 ms past the one before when the tick stands (the minute
            // before the kick-off, the half-time pause: the Players walk to their places while the clock waits), so no
            // frame is dropped as a repeat and the picture never stands while they move
            long simMs = f.Tick * 100L;
            if (previous != null && simMs <= lastSim) simMs = lastSim + 100;
            long sincePrevious = previous == null ? 0 : simMs - lastSim;
            lastSim = simMs;
            var s = new StadiumSnapshot
            {
                Version = f.Tick,
                SimMs = simMs,
                PlayingMs = f.ClockMs,
                BallX = f.Ball.X - HalfLength,
                BallY = f.Ball.Y - HalfWidth,
                BallZ = f.Ball.Z,
                BallHeightKnown = true,
                BallVx = f.Ball.Vx,
                BallVy = f.Ball.Vy,
                LaunchVx = f.Ball.Vx,
                LaunchVy = f.Ball.Vy,
                HasBall = true,
                ScoreA = f.HomeGoals,
                ScoreB = f.AwayGoals,
                Period = f.Phase == Phase.SecondHalf || (f.Phase == Phase.Finished) ? 2 : 1,
                PlayMode = PlayModeOf(f.Phase),
                NameA = HomeName,
                NameB = AwayName,
                PrimaryA = HomeColor,
                PrimaryB = AwayColor,
                SecondaryA = HomeTrim,
                SecondaryB = AwayTrim,
            };
            // the restart under way and what stopped play (P11 ADR-0368): the lab's restart poses, set-ups, captions
            if (f.Restart != null && !string.IsNullOrEmpty(f.Restart.Kind))
            {
                s.RestartMode = f.Restart.Kind;
                s.RestartTeam = f.Restart.Side == Side.Home ? "A" : "B";
                s.RestartCause = f.Restart.Cause;
                if (restartStopped != f.Restart.StoppedTick)
                {
                    // a new stoppage: seen now, so long ago as its tick says; the referee's call, but for the
                    // opening kick-off's set-up, and none for a viewer that joins with it under way
                    restartStopped = f.Restart.StoppedTick;
                    restartSeenMs = simMs - Math.Max(0L, (long)f.Tick - f.Restart.StoppedTick) * 100L;
                    bool opening = f.Restart.Kind == "kick_off" && string.IsNullOrEmpty(f.Restart.Cause);
                    if (previous != null && !opening)
                    {
                        call = string.IsNullOrEmpty(f.Restart.Cause) ? f.Restart.Kind : f.Restart.Cause;
                        callAtMs = restartSeenMs;
                    }
                }
                s.RestartStoppedMs = restartSeenMs;
                kickOffWaiting = f.Restart.Kind == "kick_off";
                if (s.PlayMode == "play_on") s.PlayMode = f.Restart.Kind;
            }
            else
            {
                // the kick-off taken: the referee's whistle starts play
                if (kickOffWaiting && previous != null && (f.Phase == Phase.FirstHalf || f.Phase == Phase.SecondHalf))
                {
                    call = "kick_off";
                    callAtMs = simMs;
                }
                kickOffWaiting = false;
                restartStopped = null;
            }
            s.LastCall = call;
            s.LastCallAtMs = callAtMs >= 0 ? callAtMs : (long?)null;
            actionsCarried |= f.Players.Exists(p => !string.IsNullOrEmpty(p.Action));
            var kicker = actionsCarried ? null : Kicker(f);
            if (kicker != null)
                kicks[kicker] = (simMs, Speed(f.Ball.Vx, f.Ball.Vy), (float)Math.Atan2(f.Ball.Vy, f.Ball.Vx));
            bool goalKick = f.Restart?.Kind == "goal_kick" && previous?.Restart?.Kind == "goal_kick" &&
                f.Restart.StoppedTick == previous.Restart.StoppedTick && f.Restart.Side == previous.Restart.Side &&
                f.Phase == previous.Phase && sincePrevious == 100;
            // The whistle and the placement may arrive together. A quick
            // restart may carry just the foul event, with play already live.
            bool continuous = previous != null && previous.Phase == f.Phase &&
                sincePrevious == 100 && f.Tick == previous.Tick + 1;
            // The engine projects defenders back outside the centre
            // circle each time they drift in while waiting for kick-off.
            // Walk to the outside mark once, then hold it until release.
            bool settingUp = f.Phase == Phase.FirstHalf && f.Restart?.Kind == "kick_off" &&
                f.Restart.Cause != "goal" && f.Restart.StoppedTick == 0;
            if (!settingUp) openingMarks.Clear();
            bool afterGoal = continuous && f.Restart?.Kind == "kick_off" && f.Restart.Cause == "goal";
            // With a one-tick whistle the defenders may be placed on
            // resumption, before there is a pending return to carry over.
            bool resuming = continuous && f.Restart == null && previous.Restart?.Cause == "foul" &&
                (previous.Restart.Kind == "direct_free_kick" || previous.Restart.Kind == "indirect_free_kick");
            bool freeKick = continuous && (f.Restart?.Cause == "foul" || f.Restart?.Cause == "offside") &&
                (f.Restart.Kind == "direct_free_kick" || f.Restart.Kind == "indirect_free_kick");
            var foul = continuous && f.Restart == null && f.Events.Count > 0
                ? f.Events.Find(e => e.Kind == EventKind.Foul && e.Tick == f.Tick)
                : null;
            if (!continuous || f.Restart != null || returning.Count == 0) retiringSide = null;
            if (foul != null)
            {
                retiringSide = foul.Side;
                foulPlacementStart = simMs;
            }
            if (resuming && foul == null)
                retiringSide = previous.Restart.Side == Side.Home ? Side.Away : Side.Home;
            if (freeKick)
            {
                // A short restart can be taken before the defenders reach
                // their marks. Continue just those runs into live play.
                retiringSide = f.Restart.Side == Side.Home ? Side.Away : Side.Home;
                foulPlacementStart = restartSeenMs;
            }
            bool changingEnds = f.Phase == Phase.HalfTime && sincePrevious == 100 &&
                (previous.Phase == Phase.FirstHalf || previous.Phase == Phase.HalfTime);
            if (changingEnds && previous.Phase == Phase.FirstHalf) changeEndsStart = simMs;
            // A restart can finish a few strides before the last runner
            // reaches the formation. Only carry existing runs into open play.
            bool finishingRun = continuous && f.Restart == null && returning.Count > 0;
            if ((!afterGoal && !goalKick && !freeKick && !changingEnds && !retiringSide.HasValue && !finishingRun) ||
                foul != null || (freeKick && restartSeenMs == simMs)) returning.Clear();
            foreach (var p in f.Players)
            {
                var before = previous?.Players.Find(q => q.PlayerId == p.PlayerId);
                float dt = sincePrevious * 0.001f;
                var velocity = Moved(before, p, dt);
                var b = new StadiumBody
                {
                    Id = p.PlayerId,
                    Side = p.Side == Side.Home ? "A" : "B",
                    // (its name where known; never its id, which the lab's ball-owner card would show)
                    Name = Names.TryGetValue(p.PlayerId, out var name) ? name : "",
                    DisplayName = name,
                    Number = p.ShirtNumber,
                    Keeper = p.Goalkeeper,
                    Captain = Captains.Contains(p.PlayerId),
                    Cautioned = p.Cautioned,
                    Bot = p.PlayerId.StartsWith("bot-", StringComparison.Ordinal),
                    X = p.X - HalfLength,
                    Y = p.Y - HalfWidth,
                    Facing = p.Heading,
                    // (no faster than a run: a jump beyond it is the referee placing it for a restart, P11 ADR-0286,
                    // standing where it lands; P11 todo 1.5.32)
                    Vx = velocity?.Item1 ?? 0,
                    Vy = velocity?.Item2 ?? 0,
                    Stamina = Stripped || p.StaminaUnavailable ? -1 : p.Stamina,
                    // its Condition, the blue bar under its Stamina (P11 ADR-0318); none carried, none shown
                    Condition = Stripped || p.ConditionUnavailable ? -1 : p.Condition,
                };
                float centreDistance = settingUp ? Speed(b.X, b.Y) : 0f;
                if (settingUp && before != null && sincePrevious == 100 && p.Side != f.Restart.Side &&
                    !p.HasBall && centreDistance < 10f && centreDistance > 8f)
                {
                    if (!openingMarks.TryGetValue(b.Id, out var from))
                        from = (before.X - HalfLength, before.Y - HalfWidth);
                    float factor = Math.Max(9.65f, centreDistance) / centreDistance;
                    float dx = b.X * factor - from.x, dy = b.Y * factor - from.y;
                    float distance = Speed(dx, dy);
                    float step = distance < .04f ? 0f : Math.Min(1f, .20f / distance);
                    b.X = from.x + dx * step;
                    b.Y = from.y + dy * step;
                    b.Vx = dx * step / dt;
                    b.Vy = dy * step / dt;
                    openingMarks[b.Id] = (b.X, b.Y);
                }
                else if (settingUp) openingMarks.Remove(b.Id);
                else if (afterGoal && before != null)
                {
                    // The formation can move by half a pitch in one packet.
                    // Cover that distance over the remaining kickoff wait.
                    RunBack(ref b, before, p, dt, !velocity.HasValue, 11.6f, true, formation: true);
                }
                else if (changingEnds && before != null)
                {
                    // The first half-time packet can already contain the opposite
                    // formation. Use the paused clock to cross the pitch.
                    bool first = previous.Phase == Phase.FirstHalf;
                    float jog = Math.Min(3.6f, (simMs - changeEndsStart) * .0036f);
                    RunBack(ref b, before, p, dt, first && !velocity.HasValue, jog, true);
                }
                else if (goalKick || freeKick || retiringSide.HasValue)
                {
                    bool defender = retiringSide.HasValue ? p.Side == retiringSide.Value : p.Side != f.Restart.Side;
                    if (before == null || !defender || p.Goalkeeper || p.HasBall || p.Holds)
                        returning.Remove(p.PlayerId);
                    else
                    {
                        // Let the challenge finish before backing away from the ball.
                        float away = goalKick ? 1f : Math.Clamp((simMs - foulPlacementStart - 100) / 400f, 0f, 1f);
                        bool placed = !velocity.HasValue && (goalKick || freeKick || resuming || foul != null);
                        RunBack(ref b, before, p, dt, placed, 7f * away, !goalKick);
                    }
                }
                else if (finishingRun && returning.ContainsKey(p.PlayerId))
                {
                    if (before == null || p.HasBall || p.Holds)
                        returning.Remove(p.PlayerId);
                    else
                        RunBack(ref b, before, p, dt, false, 10f, true, formation: true);
                }
                // its call, a text cloud over its head (P11 ADR-0312)
                if (!string.IsNullOrEmpty(p.Call)) s.Sayings[p.PlayerId] = p.Call;
                if (actionsCarried) Act(ref b, p, f, simMs);
                else if (kicks.TryGetValue(p.PlayerId, out var k))
                {
                    b.KickedAtMs = k.at;
                    b.KickPower = k.power;
                    b.KickDir = k.dir;
                }
                b.Holds = p.Holds;
                if (p.Holds) s.BallHolder = p.PlayerId;
                b.Look = p.Look;
                b.Tag = p.Tag;
                b.Sitting = p.Sitting;
                if (p.HasBall) s.LastTouchActor = p.PlayerId;
                s.Players.Add(b);
            }
            previous = f;
            return s;
        }

        /// <summary>A Player's latest action as the lab's contact stamps (P11 ADR-0368): a kick (a pass, a shot, a
        /// dribble's tap, a header, a punt), a tackle or a slide, a parry, a keeper's throw or a throw-in.</summary>
        void Act(ref StadiumBody b, PlayerFrame p, MatchFrame frame, long simMs)
        {
            // A paused tick advances the viewer but not the match clock.
            // Convert once per action, then keep the stamp as packets repeat.
            long at = simMs + ((long)p.ActionTick - frame.Tick) * 100L;
            switch (p.Action)
            {
                case "pass": case "shot": case "dribble": case "header": case "punt":
                    // The wire can relabel a keeper's punt as a pass on the
                    // same tick. Keep the original drop, unlike a tap that
                    // really is replaced by a shot.
                    bool known = launches.TryGetValue(p.PlayerId, out var launch) && launch.tick == p.ActionTick;
                    bool samePunt = known && p.Goalkeeper && launch.kind == "punt" && p.Action == "pass";
                    if (!known || (launch.kind != p.Action && !samePunt))
                    {
                        // The wire can announce the next tick's action in the frame that
                        // already contains its outgoing velocity. The first sighting owns
                        // the launch, even when the next touch replaces it a tick later.
                        bool recent = Math.Abs((long)p.ActionTick - frame.Tick) <= 1;
                        bool pass = recent && p.Action == "pass";
                        bool continuous = previous != null && previous.Tick + 1 == frame.Tick;
                        bool strike = pass || p.Action == "shot" || p.Action == "punt";
                        bool corner = pass && continuous && previous.Restart?.Kind == "corner_kick" &&
                            previous.Restart.Side == p.Side && frame.Restart == null;
                        // Measure upward speed on release. A ball arriving high or
                        // falling towards the receiver is not a lofted delivery.
                        bool lofted = pass && frame.Ball.Vz >= 3f && (previous == null || previous.Ball.Z <= .38f);
                        // Between() starts moving the ball at the earlier sample. Anchor the
                        // kicking foot there only across one continuous, reachable interval.
                        (float, float, float)? origin = null;
                        if (recent && continuous && p.Action == "header")
                        {
                            // The action packet may already show the ball in flight.
                            // Use the last reachable head-height sample on departure.
                            var runner = previous.Players.Find(q => q.PlayerId == p.PlayerId);
                            var mark = previous.Ball;
                            if (runner != null && mark.Z >= 1.45f && mark.Z <= 2.45f &&
                                Speed(p.X - runner.X, p.Y - runner.Y) <= FastestRun * .1f &&
                                Speed(mark.X - runner.X, mark.Y - runner.Y) <= .75f &&
                                (Speed(frame.Ball.X - p.X, frame.Ball.Y - p.Y) > .6f ||
                                 (p.ActionTick == frame.Tick &&
                                  frame.Ball.Vx * mark.Vx + frame.Ball.Vy * mark.Vy < 0f &&
                                  Speed(frame.Ball.X - p.X, frame.Ball.Y - p.Y) >
                                  Speed(mark.X - runner.X, mark.Y - runner.Y))))
                            {
                                at = simMs - 100;
                                origin = (mark.X - HalfLength, mark.Y - HalfWidth, mark.Z);
                            }
                            else if (runner != null && p.ActionTick == frame.Tick + 1 &&
                                frame.Ball.Z >= 1.4f && frame.Ball.Z <= 2.45f &&
                                Speed(frame.Ball.X - p.X, frame.Ball.Y - p.Y) <= .8f)
                            {
                                // Some headers are announced one tick early.
                                // On a steep descent the ball can cross the
                                // face before this first outgoing packet.
                                bool crossing = mark.Z > frame.Ball.Z + .5f &&
                                    Speed(mark.X - runner.X, mark.Y - runner.Y) < .85f;
                                float back = crossing ? .33f : 0f;
                                at = crossing ? simMs - 33 : simMs;
                                origin = (frame.Ball.X + (mark.X - frame.Ball.X)*back - HalfLength,
                                    frame.Ball.Y + (mark.Y - frame.Ball.Y)*back - HalfWidth,
                                    frame.Ball.Z + (mark.Z - frame.Ball.Z)*back);
                            }
                        }
                        else if (recent && continuous && (strike || p.Action == "dribble"))
                        {
                            var runner = previous.Players.Find(q => q.PlayerId == p.PlayerId);
                            if (runner != null && Speed(p.X - runner.X, p.Y - runner.Y) <= KickReach)
                            {
                                var mark = previous.Ball;
                                float distance = Speed(mark.X - runner.X, mark.Y - runner.Y);
                                // On a first touch the ball may still be arriving. Use the
                                // closer endpoint only if it is still within playing range.
                                float nextDistance = Speed(frame.Ball.X - p.X, frame.Ball.Y - p.Y);
                                // The first sample of a reception may still be outside
                                // a natural step or above the instep. Plan for arrival.
                                bool receiving = p.Action == "dribble" && (distance > .99f || mark.Z > .82f);
                                bool incoming = (receiving || p.ActionTick > frame.Tick) &&
                                    (distance > .79f || receiving) && nextDistance < distance - .08f &&
                                    nextDistance < 1.1f && frame.Ball.Z <= .82f;
                                // When an actual reception is stamped now, a
                                // descending ball may approach vertically, with
                                // little horizontal change. Keep future ticks
                                // intact for a control and pass sharing a mark.
                                bool receivingNow = p.Action == "dribble" && p.ActionTick == frame.Tick;
                                if (receivingNow && mark.Z > .82f && frame.Ball.Z > .4f &&
                                    frame.Ball.Z <= .82f && nextDistance < .85f)
                                    incoming = true;
                                // A late interception can still be closing at the
                                // previous packet. Do not send a foot 1.5 m ahead.
                                if (pass && distance > 1.3f && nextDistance < 1.22f &&
                                    nextDistance < distance - .2f && frame.Ball.Z <= .35f)
                                    incoming = true;
                                bool cutBack = mark.Vx * frame.Ball.Vx + mark.Vy * frame.Ball.Vy < 0f;
                                // A driving cut-back can cross the body during this tick.
                                // Preserve the earlier mark on soft control touches that
                                // may be followed by another action on the next tick.
                                bool drivenTurn = cutBack && Speed(frame.Ball.Vx, frame.Ball.Vy) >= 4f;
                                if (receivingNow && (distance > .95f || drivenTurn && distance > .9f) &&
                                    nextDistance < .75f && frame.Ball.Z <= .18f)
                                    incoming = true;
                                // A first-time strike may already be travelling out on
                                // the announcing packet. If the previous ball was
                                // unreachable, meet it on this first playable sample.
                                if ((pass || p.Action == "shot") && distance > KickReach &&
                                    nextDistance < 1.52f && frame.Ball.Z <= .82f)
                                    incoming = true;
                                // When a first-time pass reverses the ball and it is
                                // still closing on the runner, the nearer of the two
                                // ground marks avoids reaching past the natural stride.
                                if (pass && distance > 1.4f && nextDistance < 1.45f &&
                                    nextDistance < distance - .08f && mark.Z <= .18f && frame.Ball.Z <= .18f &&
                                    cutBack)
                                    incoming = true;
                                if (incoming) mark = frame.Ball;
                                // A descending first-time volley leaves the foot
                                // between packets. Use the incoming position,
                                // before the outgoing velocity carries it away.
                                bool volley = (pass || p.Action == "shot") && distance <= 1f && mark.Z > .82f && mark.Z <= 1.15f &&
                                    nextDistance > distance + .16f;
                                if ((incoming || distance <= KickReach) && (mark.Z <= .82f || volley))
                                {
                                    at = incoming ? simMs : simMs - 100;
                                    origin = (mark.X - HalfLength, mark.Y - HalfWidth, mark.Z);
                                }
                            }
                        }
                        launches[p.PlayerId] = launch = (p.ActionTick, p.Action, at, lofted, corner, origin,
                            pass && continuous && p.Goalkeeper && !p.Holds &&
                            previous.Players.Exists(q => q.PlayerId == p.PlayerId && q.Holds));
                    }
                    b.KickOrigin = launch.origin;
                    b.KickLofted = launch.lofted;
                    b.KickCorner = launch.corner;
                    b.KickedAtMs = launch.at;
                    b.KickPower = p.ActionSpeed;
                    b.KickDir = p.ActionDirection;
                    // A keeper can distribute with a normal pass instead
                    // of a punt. A generic loss of possession must not
                    // supersede that kick with a second hand release.
                    b.KickKind = launch.dropped ? "punt" : launch.kind;
                    break;
                case "tackle": case "slide":
                    if (!challenges.TryGetValue(p.PlayerId, out var challenge) ||
                        challenge.tick != p.ActionTick || challenge.kind != p.Action)
                    {
                        // The whistle can precede the nominal tackle by one tick.
                        if (p.Action == "tackle" && frame.Restart?.Cause == "foul" &&
                            p.ActionTick == frame.Restart.StoppedTick)
                            at = restartSeenMs;
                        challenges[p.PlayerId] = challenge = (p.ActionTick, p.Action, at);
                    }
                    b.TackledAtMs = challenge.at;
                    b.TackleDir = p.ActionDirection;
                    b.Slid = p.Action == "slide";
                    break;
                case "parry": case "throw": case "throw_in":
                    // The first packet already contains the deflected or released
                    // ball, sometimes a tick before the nominal action. Keep that
                    // sample on the presentation clock across repeated ticks.
                    if (!hands.TryGetValue(p.PlayerId, out var touch) || touch.tick != p.ActionTick)
                    {
                        if (Math.Abs((long)frame.Tick - p.ActionTick) > 1) break;
                        hands[p.PlayerId] = touch = (p.ActionTick, simMs,
                            (frame.Ball.X - HalfLength, frame.Ball.Y - HalfWidth, frame.Ball.Z, frame.Ball.Vx, frame.Ball.Vy));
                    }
                    b.HandMark = touch.mark;
                    if (p.Action == "parry")
                    {
                        b.ParriedAtMs = touch.at;
                        b.KickDir = p.ActionDirection;
                    }
                    else
                    {
                        b.ReleasedAtMs = touch.at;
                        b.ReleasedThrowIn = p.Action == "throw_in";
                    }
                    break;
            }
        }

        // A player may touch the ball several times inside the playback buffer.
        // Select the first confirmed contact for each player, in time order.
        public static StadiumSnapshot PreviewKicks(StadiumSnapshot now, IReadOnlyList<StadiumSnapshot> buffer)
        {
            for (int j = 0; j < buffer.Count; j++)
            {
                var next = buffer[j];
                if (next.SimMs <= now.SimMs) continue;
                if (next.SimMs - now.SimMs > StadiumWorld.AheadSeconds * 1000) break;
                for (int i = 0; i < next.Players.Count; i++)
                {
                    var kick = next.Players[i];
                    if (kick.KickedAtMs is not long at || at <= now.SimMs || at > next.SimMs || kick.Id == null) continue;
                    int index = IndexOf(now, i, kick.Id);
                    if (index < 0) continue;
                    var actor = now.Players[index];
                    // A high control and its outgoing pass can share the same
                    // contact mark. Prepare the release instead of a second trap.
                    if (actor.NextKickAtMs is long earlier && (earlier < at ||
                        (earlier == at && (actor.NextKickKind != "dribble" || kick.KickKind == "dribble")))) continue;
                    actor.NextKickAtMs = at;
                    actor.NextKickDir = kick.KickDir;
                    actor.NextKickPower = kick.KickPower;
                    actor.NextKickKind = kick.KickKind;
                    actor.NextKickOrigin = kick.KickOrigin;
                    actor.NextKickLofted = kick.KickLofted;
                    actor.NextKickCorner = kick.KickCorner;
                    // Plant from the taker's position at release. The player can
                    // still be several steps away when the run-up starts.
                    actor.NextKickStance = null;
                    if (kick.KickCorner || kick.KickOrigin.HasValue)
                    {
                        var release = next.SimMs == at ? next : j > 0 ? buffer[j - 1] : null;
                        int slot = release != null && release.SimMs == at ? IndexOf(release, i, kick.Id) : -1;
                        if (slot >= 0)
                        {
                            var stance = release.Players[slot];
                            actor.NextKickStance = (stance.X, stance.Y, stance.Facing);
                        }
                    }
                    actor.NextKnockOn = kick.KickKind == "dribble" && at - now.SimMs <= 220 &&
                        RunsOntoBall(buffer, j, i, kick, at);
                    now.Players[index] = actor;
                }
            }
            return now;
        }

        static int IndexOf(StadiumSnapshot s, int hint, string id)
        {
            if (hint < s.Players.Count && s.Players[hint].Id == id) return hint;
            for (int i = 0; i < s.Players.Count; i++) if (s.Players[i].Id == id) return i;
            return -1;
        }

        // A knock-on separates from a runner along the kick direction. Check
        // three tenths of a second of confirmed roll before committing a boot.
        static bool RunsOntoBall(IReadOnlyList<StadiumSnapshot> buffer, int start, int index, StadiumBody kick, long at)
        {
            float x = MathF.Cos(kick.KickDir), y = MathF.Sin(kick.KickDir);
            var first = buffer[start];
            if (first.BallVx * x + first.BallVy * y < 4f) return false;
            for (int i = start; i < buffer.Count; i++)
            {
                var world = buffer[i];
                if ((i > start && world.SimMs - buffer[i - 1].SimMs > 150) ||
                    world.SimMs - first.SimMs > 400 || world.PlayMode != "play_on" || world.BallZ > .22f ||
                    !string.IsNullOrEmpty(world.BallHolder) ||
                    (!string.IsNullOrEmpty(world.LastTouchActor) && world.LastTouchActor != kick.Id)) return false;
                int runner = IndexOf(world, index, kick.Id);
                if (runner < 0 || world.Players[runner].KickedAtMs != at) return false;
                foreach (var other in world.Players)
                    if (other.Id != kick.Id && (other.KickedAtMs >= at || other.TackledAtMs >= at)) return false;
                if (world.SimMs - first.SimMs < 300) continue;
                var body = world.Players[runner];
                float dx = world.BallX - body.X, dy = world.BallY - body.Y;
                return body.Vx * x + body.Vy * y > 1.5f && dx * x + dy * y > 1.2f &&
                    Math.Abs(dx * y - dy * x) < .85f;
            }
            return false;
        }

        /// <summary>Who kicked the ball since the frame before: the nearest within reach when it leapt away.</summary>
        string Kicker(MatchFrame f)
        {
            if (previous == null) return null;
            if (Speed(f.Ball.Vx, f.Ball.Vy) - Speed(previous.Ball.Vx, previous.Ball.Vy) < KickLeap) return null;
            string who = null;
            float best = KickReach;
            foreach (var p in previous.Players)
            {
                float d = (float)Math.Sqrt((p.X - previous.Ball.X) * (p.X - previous.Ball.X) + (p.Y - previous.Ball.Y) * (p.Y - previous.Ball.Y));
                if (d < best)
                {
                    best = d;
                    who = p.PlayerId;
                }
            }
            return who;
        }

        static float Speed(float vx, float vy) => (float)Math.Sqrt(vx * vx + vy * vy);

        /// <summary>No Player runs faster than this, m/s: a move beyond it between two frames is a placing.</summary>
        public const float FastestRun = 12f;

        /// <summary>A Player's velocity from its last frame to this one, or none where it had none or was placed.</summary>
        static (float, float)? Moved(PlayerFrame before, PlayerFrame now, float dt)
        {
            if (before == null || dt <= 0) return null;
            float vx = (now.X - before.X) / dt, vy = (now.Y - before.Y) / dt;
            return Speed(vx, vy) > FastestRun ? null : (vx, vy);
        }

        // Restarts and changes of ends can place a player many metres
        // away in one tick. Keep the feed coordinates intact and continue
        // the run at source cadence, easing into the moving mark. Between()
        // then interpolates the same path and stride speed at any render rate.
        void RunBack(ref StadiumBody body, PlayerFrame before, PlayerFrame player, float dt, bool placed, float run, bool turnToRun, bool formation = false)
        {
            if (!returning.TryGetValue(body.Id, out var from))
            {
                if (!placed) return;
                from = (before.X - HalfLength, before.Y - HalfWidth);
            }

            float dx = body.X - from.x, dy = body.Y - from.y;
            float distance = Speed(dx, dy);
            float braking = formation ? 10f : 6f; // m/s and m/s²
            float limit = !formation && player.TopSpeed > 0 ? Math.Min(run, player.TopSpeed) : run;
            // Relative speed that can brake to the target speed in the
            // remaining distance. Never push the player past the mark.
            float lag = placed ? distance : Speed(before.X - HalfLength - from.x, before.Y - HalfWidth - from.y);
            float closing = (float)Math.Sqrt(2f * braking * lag);
            float travel = Math.Min(limit, Speed(body.Vx, body.Vy) + closing) * dt;
            if (travel >= distance)
                returning.Remove(body.Id);
            else
            {
                body.X = from.x + dx * (travel / distance);
                body.Y = from.y + dy * (travel / distance);
                returning[body.Id] = (body.X, body.Y);
            }
            body.Vx = (body.X - from.x) / dt;
            body.Vy = (body.Y - from.y) / dt;
            // Keep short recovery steps facing the challenge. Once running,
            // face the route until the final braking step.
            if (turnToRun && Speed(body.Vx, body.Vy) > 2f)
                body.Facing = (float)Math.Atan2(body.Vy, body.Vx);
        }

        /// <summary>The play mode the viewer knows for a phase.</summary>
        public static string PlayModeOf(Phase p) => p switch
        {
            Phase.PreMatch => "before_kick_off",
            Phase.HalfTime => "half_time",
            Phase.Finished => "full_time",
            _ => "play_on",
        };

        /// <summary>Starts afresh (a replay moved).</summary>
        public void Reset()
        {
            previous = null;
            restartStopped = null;
            kickOffWaiting = false;
            call = null;
            callAtMs = -1;
            retiringSide = null;
            lastSim = -1;
            kicks.Clear();
            launches.Clear();
            challenges.Clear();
            hands.Clear();
            returning.Clear();
            actionsCarried = false;
        }
    }
}
