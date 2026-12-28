// A Team's fit Players (P11 todo 1.5.72, ADR-0393 to ADR-0396), as the web's fitness.dart: the warning while they are
// low, and who forfeited a Match.
using P11.Protocol.Rest;

namespace P11.Protocol
{
    public static class Fitness
    {
        /// <summary>Under this many fit Players a Team's User is warned (ADR-0396): the 11 who play and the 5 who may come on.</summary>
        public const int WarnUnder = 16;

        /// <summary>Under this many fit Players a Team's next Match is forfeited, or its friendly withdrawn (ADR-0395).</summary>
        public const int FieldNeeds = 11;

        /// <summary>The warning for a Team with <paramref name="fit"/> of its <paramref name="squad"/> Players fit to play
        /// (10% condition or more), if it is low; else null.</summary>
        public static string Warning(string team, long fit, long squad)
        {
            if (fit >= WarnUnder) return null;
            string have = $"{team} has only {fit} of {squad} Players fit to play (10% condition or more)";
            return fit < FieldNeeds
                ? $"{have}: fewer than 11, so its next League or Cup Match is forfeited 3-0 and its next friendly is withdrawn. Let them rest."
                : $"{have}. Under 11 its next League or Cup Match is forfeited 3-0 and its next friendly is withdrawn. Let them rest.";
        }

        /// <summary>A forfeited Match's note after its state (ADR-0395): who forfeited it.</summary>
        public static string ForfeitNote(MatchOut m) => m.ForfeitedBy switch
        {
            "home" => $", forfeited by {m.HomeName}",
            "away" => $", forfeited by {m.AwayName}",
            "both" => ", forfeited by both",
            _ => "",
        };
    }
}
