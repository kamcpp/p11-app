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

        /// <summary>Whether a Player was entered at the kick-off, so may come on (P11 todo 2.32b); wait for the roster before allowing a substitution.</summary>
        public static bool CanComeOn(ICollection<string> entered, string player) => entered != null && entered.Contains(player);

        public static bool Eligible(ICollection<string> entered, ISet<string> playing, ISet<string> replaced, string id) =>
            playing.Count > 0 && !playing.Contains(id) && !replaced.Contains(id) && CanComeOn(entered, id);

        /// <summary>Why the squad's others cannot come on (P11 ADR-0018, ADR-0031).</summary>
        public static string NotEntered(IEnumerable<string> names) =>
            $"Not in this Match: {string.Join(", ", names)}. The bench takes nine at the kick-off, by shirt number, each at 10% Condition or more.";

        /// <summary>A set of Players as one string, the same for the same Players in any order: the lists drawn again
        /// only when it changes.</summary>
        public static string Key(IEnumerable<string> players) => string.Join(",", players.OrderBy(p => p, System.StringComparer.Ordinal));
    }
}
