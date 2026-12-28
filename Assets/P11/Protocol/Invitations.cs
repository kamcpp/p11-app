// A Team's friendly invitations (P11 todo 1.5.71, ADR-0397), as the web's invitations.dart: which are open, received
// first then sent, and how many wait for an answer.
using System.Collections.Generic;
using System.Linq;
using P11.Protocol.Rest;

namespace P11.Protocol
{
    public static class Invitations
    {
        /// <summary>Whether a Match is an invitation still open: a friendly between Clubs invited, or accepted and not
        /// yet confirmed by both.</summary>
        public static bool IsOpen(MatchOut m) => Friendlies.BetweenClubs(m) && (m.Status == "invited" || m.Status == "accepted");

        /// <summary>A Team's open invitations, received first (those sent to it), then sent, each by its kick-off.</summary>
        public static List<MatchOut> Open(IEnumerable<MatchOut> fixtures, string teamId)
        {
            var open = (fixtures ?? Enumerable.Empty<MatchOut>()).Where(IsOpen).OrderBy(m => m.KickoffAt).ToList();
            return open.Where(m => m.AwayTeamId == teamId).Concat(open.Where(m => m.HomeTeamId == teamId)).ToList();
        }

        /// <summary>How many of a Team's invitations wait for an answer, sent or received: its card's count.</summary>
        public static int Waiting(IEnumerable<MatchOut> fixtures) =>
            (fixtures ?? Enumerable.Empty<MatchOut>()).Count(m => Friendlies.BetweenClubs(m) && m.Status == "invited");
    }
}
