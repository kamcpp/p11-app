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
                ClockMs = f.ClockMs,
                Phase = PhaseOf(f.Phase),
                HomeGoals = (int)(f.Score?.Home ?? 0),
                AwayGoals = (int)(f.Score?.Away ?? 0),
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
                Call = p.Call ?? "",
                HasBall = p.HasBall,
                Cautioned = p.Cautioned,
                Goalkeeper = p.Goalkeeper,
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
                    default:
                        continue;
                }
                m.Events.Add(ev);
            }
            return m;
        }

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
