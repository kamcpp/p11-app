// The live API's frames as the app's own (ADR-0289): the one place that knows the wire's message.
using System.Linq;
using Pb = global::P11.Live.V1;

namespace P11.Protocol
{
    public static class Frames
    {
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
                Stamina = p.Stamina,
                Condition = p.Condition,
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
                        break;
                    case Pb.MatchEvent.KindOneofCase.Card:
                        ev.Kind = EventKind.Card;
                        ev.PlayerId = e.Card.PlayerId;
                        ev.Card = e.Card.Color == Pb.CardColor.Red ? CardColour.Red : CardColour.Yellow;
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
