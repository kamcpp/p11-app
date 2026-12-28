// Who of a User's squad stands on the pitch now, by the newest frame (the Commands' Off and On lists, P11 todo 1.5.61).
using System.Collections.Generic;
using System.Linq;

namespace P11.Protocol
{
    public static class Lineup
    {
        /// <summary>The Players on the pitch of the side the squad plays on, by the frame's Players; none before a
        /// frame shows one of the squad.</summary>
        public static HashSet<string> OnPitch(IEnumerable<PlayerFrame> players, IEnumerable<string> squad)
        {
            var mine = new HashSet<string>(squad);
            var all = (players ?? Enumerable.Empty<PlayerFrame>()).ToList();
            var side = all.FirstOrDefault(p => mine.Contains(p.PlayerId))?.Side;
            return new HashSet<string>(all.Where(p => side != null && p.Side == side).Select(p => p.PlayerId));
        }

        /// <summary>A set of Players as one string, the same for the same Players in any order: the lists drawn again
        /// only when it changes.</summary>
        public static string Key(IEnumerable<string> players) => string.Join(",", players.OrderBy(p => p, System.StringComparer.Ordinal));
    }
}
