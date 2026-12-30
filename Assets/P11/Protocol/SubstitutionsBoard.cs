// The substitutions waiting for the next stoppage as the viewer's board lists them (P11 todo 1.5.81, ADR-0398), as
// the web's substitutions_board.dart: each with its numbers and names, until it is made.
using System.Collections.Generic;
using System.Linq;

namespace P11.Protocol
{
    public static class SubstitutionsBoard
    {
        /// <summary>A Player in a substitution: its shirt number and name (a Bot's Players have no name: its number
        /// alone).</summary>
        public static string Subject(string id, uint shirt, IReadOnlyDictionary<string, string> names)
        {
            string number = shirt > 0 ? $"#{shirt}" : "";
            if (names == null || !names.TryGetValue(id ?? "", out var name) || string.IsNullOrEmpty(name))
                return number.Length == 0 ? "?" : number;
            return number.Length == 0 ? name : $"{number} {name}";
        }

        /// <summary>The waiting substitutions as cards (kam: "like last player"): the shirt going off, its Player, and who
        /// comes on; the same words as the lines.</summary>
        public static List<(Side side, string number, string off, string on)> Cards(MatchFrame f, IReadOnlyDictionary<string, string> names) =>
            (f?.Waiting ?? new List<WaitingSub>()).Select(w => (w.Side,
                w.OffShirt > 0 ? w.OffShirt.ToString() : "",
                $"{Subject(w.OffId, 0, names).TrimStart('?')} off".TrimStart(),
                string.IsNullOrEmpty(w.OnId) ? "no substitute left" : $"{Subject(w.OnId, w.OnShirt, names)} on")).ToList();

        /// <summary>The waiting substitutions' lines, in the frame's order: who goes off and who comes on; "no
        /// substitute left" when the sim finds none for a Player gone at 0 condition.</summary>
        public static List<(Side side, string line)> Lines(MatchFrame f, IReadOnlyDictionary<string, string> names) =>
            (f?.Waiting ?? new List<WaitingSub>()).Select(w => (w.Side,
                $"{Subject(w.OffId, w.OffShirt, names)} off, " +
                (string.IsNullOrEmpty(w.OnId) ? "no substitute left" : $"{Subject(w.OnId, w.OnShirt, names)} on"))).ToList();
    }
}
