// The Club Finder (P11 todo 1.5.67, ADR-0388, ADR-0389; kam: "User's do not ned to remember the Team Ids of another 1000
// teams !!!!!!! there should be a searchable grid that user can choose one from. call it the Club Finderdialog that opens
// whenever user wants to chosoe a club. there are also easy search tags for mine, recent, etc."), as the web's.
using System.Collections.Generic;
using System.Globalization;
using P11.Protocol.Rest;

namespace P11.Protocol
{
    public static class ClubFinder
    {
        /// <summary>Its quick tags and their words (ADR-0388), "all" first.</summary>
        public static readonly IReadOnlyList<(string Tag, string Words)> Tags = new[]
        {
            ("all", "All"), ("mine", "Mine"), ("recent", "Recent"), ("country", "My country"), ("level", "My level"),
        };

        /// <summary>A row's cells: the Club (marked when the User's own), its city, country and League level ("–" for
        /// none).</summary>
        public static (string Club, string City, string Country, string Level) Cells(FinderRow r) => (
            r.Mine == true ? $"{r.Name} (mine)" : r.Name,
            r.City,
            r.Country,
            r.Level?.ToString(CultureInfo.InvariantCulture) ?? "–");
    }
}
