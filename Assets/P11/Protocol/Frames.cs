// The live API's frames as the app's own (ADR-0289): the one place that knows the wire's message.
using System.Linq;
using Pb = global::P11.Live.V1;

namespace P11.Protocol
{
    public static class Frames
    {
        /// <summary>A share, 0 to 1, from a string of billionths ("823000000" is 0.823); none carried, `old`.</summary>
        public static float Share(string billionths, float old) =>
            !string.IsNullOrEmpty(billionths) && long.TryParse(billionths, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var n)
                ? (float)(n / 1e9)
                : old;

        public static MatchFrame From(Pb.WorldFrame f)
        {
            var m = new MatchFrame
            {
                MatchId = f.MatchId,
                Tick = f.Tick,
                PauseFrame = f.PauseFrame,
                ClockMs = f.ClockMs,
                Phase = PhaseOf(f.Phase),
                HomeGoals = (int)(f.Score?.Home ?? 0),
                AwayGoals = (int)(f.Score?.Away ?? 0),
                Restart = RestartOf(f.Restart),
                HomeStats = StatsOf(f.Stats?.Home),
                AwayStats = StatsOf(f.Stats?.Away),
                HomeMonitoring = MonitoringOf(f.HomeMonitoring),
                AwayMonitoring = MonitoringOf(f.AwayMonitoring),
                Ball = new BallFrame
                {
                    X = f.Ball?.Position?.X ?? 0,
                    Y = f.Ball?.Position?.Y ?? 0,
                    Z = f.Ball?.Position?.Z ?? 0,
                    Vx = f.Ball?.Velocity?.X ?? 0,
                    Vy = f.Ball?.Velocity?.Y ?? 0,
                    Vz = f.Ball?.Velocity?.Z ?? 0,
                },
            };
            // the substitutions waiting for the next stoppage (P11 todo 1.5.81)
            m.Waiting.AddRange(f.Waiting.Select(w => new WaitingSub
            {
                Side = SideOf(w.Side),
                OffId = w.PlayerOffId,
                OffShirt = w.OffShirtNumber,
                OnId = w.PlayerOnId,
                OnShirt = w.OnShirtNumber,
            }));
            m.Players.AddRange(f.Players.Select(p => new PlayerFrame
            {
                PlayerId = p.PlayerId,
                Side = SideOf(p.Side),
                ShirtNumber = (int)p.ShirtNumber,
                X = p.Position?.X ?? 0,
                Y = p.Position?.Y ?? 0,
                Heading = p.Heading,
                // carried as strings of billionths (P11 ADR-0367); a frame stored before them, its floats
                Stamina = Share(p.StaminaBillionths, p.Stamina),
                Condition = Share(p.ConditionBillionths, p.Condition),
                // Scripted replays carry stamina alone. A legacy proto3 float has no presence bit
                // for zero, whereas a "0" string on the current wire is an explicit measurement.
                StaminaUnavailable = p.Stamina == 0 && string.IsNullOrEmpty(p.StaminaBillionths),
                ConditionUnavailable = p.Condition == 0 && string.IsNullOrEmpty(p.ConditionBillionths),
                Call = p.Call ?? "",
                HasBall = p.HasBall,
                Cautioned = p.Cautioned,
                Goalkeeper = p.Goalkeeper,
                Action = Name(p.Action),
                ActionTick = p.ActionTick,
                ActionDirection = p.ActionDirection,
                ActionSpeed = p.ActionSpeed,
                Holds = p.Holds,
                Look = p.HasLook ? p.Look : (float?)null,
                Tag = p.Tag ?? "",
                Sitting = p.Sitting,
                Doing = Name(p.Doing),
                TopSpeed = p.TopSpeed,
                CarrySpeed = p.CarrySpeed,
                ReactionMs = (int)p.ReactionMs,
                TouchesSeen = p.TouchesSeen.Select(t => (t.PlayerId, t.Tick)).ToList(),
            }));
            foreach (var e in f.Events)
            {
                var ev = new MatchEvent { Tick = e.Tick, Side = SideOf(e.Side) };
                switch (e.KindCase)
                {
                    case Pb.MatchEvent.KindOneofCase.Goal:
                        ev.Kind = EventKind.Goal;
                        ev.PlayerId = e.Goal.ScorerPlayerId;
                        ev.Assist = e.Goal.AssistPlayerId ?? "";
                        ev.OwnGoal = e.Goal.OwnGoal;
                        break;
                    case Pb.MatchEvent.KindOneofCase.Card:
                        ev.Kind = EventKind.Card;
                        ev.PlayerId = e.Card.PlayerId;
                        ev.Card = e.Card.Color == Pb.CardColor.Red ? CardColor.Red : CardColor.Yellow;
                        break;
                    case Pb.MatchEvent.KindOneofCase.Substitution:
                        ev.Kind = EventKind.Substitution;
                        ev.PlayerOff = e.Substitution.PlayerOffId;
                        ev.PlayerOn = e.Substitution.PlayerOnId;
                        break;
                    case Pb.MatchEvent.KindOneofCase.PhaseChanged:
                        ev.Kind = EventKind.PhaseChanged;
                        ev.Phase = PhaseOf(e.PhaseChanged);
                        break;
                    case Pb.MatchEvent.KindOneofCase.TacticsChanged:
                        ev.Kind = EventKind.TacticsChanged;
                        break;
                    case Pb.MatchEvent.KindOneofCase.Tackle:
                        ev.Kind = EventKind.Tackle;
                        ev.PlayerId = e.Tackle.TacklerPlayerId;
                        ev.Target = e.Tackle.TargetPlayerId;
                        ev.Outcome = Name(e.Tackle.Outcome);
                        ev.Slide = e.Tackle.Slide;
                        break;
                    case Pb.MatchEvent.KindOneofCase.Exhausted:
                        ev.Kind = EventKind.Exhausted;
                        ev.PlayerId = e.Exhausted.PlayerId;
                        break;
                    case Pb.MatchEvent.KindOneofCase.Foul:
                        ev.Kind = EventKind.Foul;
                        ev.PlayerId = e.Foul.OffenderPlayerId;
                        ev.Target = e.Foul.VictimPlayerId;
                        ev.Restart = Name(e.Foul.Restart);
                        break;
                    case Pb.MatchEvent.KindOneofCase.Offside:
                        ev.Kind = EventKind.Offside;
                        ev.PlayerId = e.Offside.PlayerId;
                        break;
                    case Pb.MatchEvent.KindOneofCase.Infringement:
                        ev.Kind = EventKind.Infringement;
                        ev.PlayerId = e.Infringement.PlayerId;
                        ev.Offense = Name(e.Infringement.Kind);
                        break;
                    case Pb.MatchEvent.KindOneofCase.Restart:
                        ev.Kind = EventKind.Restart;
                        ev.Restart = Name(e.Restart.Kind);
                        break;
                    case Pb.MatchEvent.KindOneofCase.Save:
                        ev.Kind = EventKind.Save;
                        ev.PlayerId = e.Save.KeeperPlayerId;
                        ev.Target = e.Save.ShooterPlayerId;
                        ev.Caught = e.Save.Caught;
                        break;
                    case Pb.MatchEvent.KindOneofCase.Abandoned:
                        ev.Kind = EventKind.Abandoned;
                        break;
                    default:
                        continue;
                }
                m.Events.Add(ev);
            }
            return m;
        }

        /// <summary>A side's statistics, if carried (P11 todo 1.5.36).</summary>
        static SideStats StatsOf(Pb.SideStats s) => s == null ? null : new SideStats
        {
            ControlSeconds = s.ControlSeconds,
            DistanceMeters = s.DistanceMeters,
            ProgressMeters = s.ProgressMeters,
            Shots = (int)s.Shots,
            OnTarget = (int)s.OnTarget,
            UsableChances = (int)s.UsableChances,
            Passes = (int)s.Passes,
            PassesCompleted = (int)s.PassesCompleted,
            PassesIntercepted = (int)s.PassesIntercepted,
            PassesDead = (int)s.PassesDead,
            Tackles = (int)s.Tackles,
            TacklesWon = (int)s.TacklesWon,
            Fouls = (int)s.Fouls,
            YellowCards = (int)s.YellowCards,
            RedCards = (int)s.RedCards,
            Corners = (int)s.Corners,
            Offsides = (int)s.Offsides,
            Saves = (int)s.Saves,
            Violations = (int)s.Violations,
        };

        /// <summary>Monitoring of a side, if carried (P11 todo 2.6).</summary>
        static SideMonitoring MonitoringOf(Pb.JevMonitoring m) => m == null ? null : new SideMonitoring
        {
            Decisions = (int)m.Decisions,
            NotAsked = (int)m.NotAsked,
            Calls = (int)m.Calls,
            Answered = (int)m.Answered,
            Waiting = (int)m.Waiting,
            Used = (int)m.Used,
            Late = (int)m.Late,
            Refused = (int)m.Refused,
            Outdated = (int)m.Outdated,
            Gone = (int)m.Gone,
            Unreplied = (int)m.Unreplied,
            Unreachable = (int)m.Unreachable,
            TooMany = (int)m.TooMany,
            Overloaded = (int)m.Overloaded,
            KeyRefused = (int)m.KeyRefused,
            BadRequest = (int)m.BadRequest,
            Unreadable = (int)m.Unreadable,
            TookMeanMs = (int)m.TookMeanMs,
            TookMedianMs = (int)m.TookMedianMs,
            TookP95Ms = (int)m.TookP95Ms,
            TookMostMs = (int)m.TookMostMs,
            InputTokens = (long)m.InputTokens,
            PriceNanodollars = (long)m.PriceNanodollars,
            UnusedNanodollars = (long)m.UnusedNanodollars,
            ExpectedNanodollars = (long)m.ExpectedNanodollars,
            WholeMatch = m.WholeMatch,
            Texts = m.Texts.Select(t => new PlayerText { PlayerId = t.PlayerId, Text = t.Text, Lasts = (TextLasts)(int)t.Lasts }).ToList(),
        };

        /// <summary>The restart under way, if any (P11 ADR-0368).</summary>
        static RestartFrame RestartOf(Pb.Restart r) => r == null ? null : new RestartFrame
        {
            Kind = Name(r.Kind),
            Cause = Name(r.Cause),
            Side = SideOf(r.Side),
            X = r.Spot?.X ?? 0,
            Y = r.Spot?.Y ?? 0,
            StoppedTick = r.StoppedTick,
        };

        /// <summary>The names the viewer knows (the restart kinds as its lab knew them: `corner_kick`).</summary>
        static string Name(Pb.PlayerAction a) => a switch
        {
            Pb.PlayerAction.Pass => "pass",
            Pb.PlayerAction.Shot => "shot",
            Pb.PlayerAction.Dribble => "dribble",
            Pb.PlayerAction.Header => "header",
            Pb.PlayerAction.Tackle => "tackle",
            Pb.PlayerAction.Slide => "slide",
            Pb.PlayerAction.Parry => "parry",
            Pb.PlayerAction.Catch => "catch",
            Pb.PlayerAction.Throw => "throw",
            Pb.PlayerAction.Punt => "punt",
            Pb.PlayerAction.ThrowIn => "throw_in",
            _ => "",
        };

        static string Name(Pb.RestartKind k) => k switch
        {
            Pb.RestartKind.KickOff => "kick_off",
            Pb.RestartKind.ThrowIn => "throw_in",
            Pb.RestartKind.GoalKick => "goal_kick",
            Pb.RestartKind.Corner => "corner_kick",
            Pb.RestartKind.IndirectFreeKick => "indirect_free_kick",
            Pb.RestartKind.DirectFreeKick => "direct_free_kick",
            Pb.RestartKind.Penalty => "penalty_kick",
            _ => "",
        };

        static string Name(Pb.StopCause c) => c switch
        {
            Pb.StopCause.Half => "half",
            Pb.StopCause.Goal => "goal",
            Pb.StopCause.BallOut => "ball_out",
            Pb.StopCause.Foul => "foul",
            Pb.StopCause.Offside => "offside",
            Pb.StopCause.SecondTouch => "second_touch",
            Pb.StopCause.KeeperHandling => "keeper_handling",
            Pb.StopCause.KeeperHolding => "keeper_holding",
            _ => "",
        };

        static string Name(Pb.PlayerDoing d) => d switch
        {
            Pb.PlayerDoing.Keep => "keep",
            Pb.PlayerDoing.Hold => "hold",
            Pb.PlayerDoing.Run => "run",
            Pb.PlayerDoing.Chase => "chase",
            Pb.PlayerDoing.Wait => "wait",
            Pb.PlayerDoing.Kick => "kick",
            Pb.PlayerDoing.Catch => "catch",
            Pb.PlayerDoing.Shift => "shift",
            _ => "",
        };

        static string Name(Pb.TackleOutcome o) => o switch
        {
            Pb.TackleOutcome.Won => "won",
            Pb.TackleOutcome.KnockedAway => "knocked_away",
            Pb.TackleOutcome.Foul => "foul",
            _ => "",
        };

        static Side SideOf(Pb.Side s) => s == Pb.Side.Away ? Side.Away : Side.Home;

        static Phase PhaseOf(Pb.MatchPhase p) => p switch
        {
            Pb.MatchPhase.PreMatch => Phase.PreMatch,
            Pb.MatchPhase.HalfTime => Phase.HalfTime,
            Pb.MatchPhase.SecondHalf => Phase.SecondHalf,
            Pb.MatchPhase.Finished => Phase.Finished,
            _ => Phase.FirstHalf,
        };
    }
}
