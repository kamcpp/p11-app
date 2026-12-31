// A friendly between Clubs (P11 todo 1.5.63, ADR-0377 to ADR-0387), as the web's: whether a Match is one, its typed
// kick-off, where it stands from a side's view, and the notification each change brings that side.
using System;
using System.Globalization;
using System.Text.RegularExpressions;
using P11.Protocol.Rest;

namespace P11.Protocol
{
    /// <summary>What a friendly was when last seen: enough to tell what changed.</summary>
    public sealed class FriendlySeen
    {
        public string Status = "", KickoffAt = "", WithdrawnBy;
        public bool HomeConfirmed, AwayConfirmed, Asap;

        public static FriendlySeen Of(MatchOut m) => new FriendlySeen
        {
            Status = m.Status ?? "", KickoffAt = m.KickoffAt ?? "", WithdrawnBy = m.WithdrawnBy,
            HomeConfirmed = m.HomeConfirmed == true, AwayConfirmed = m.AwayConfirmed == true, Asap = m.Asap == true,
        };
    }

    /// <summary>A Team's line on its Club's card: its kind and its Players, its name only when it is not the Club's.</summary>
    public static class TeamLine
    {
        public static string Of(string club, string team, string kind, string players)
        {
            string what = kind == "youth" ? "youth team" : "Team";
            return team == club ? $"{char.ToUpperInvariant(what[0])}{what.Substring(1)}, {players}" : $"{team}: {what}, {players}";
        }
    }

    public static class Friendlies
    {
        /// <summary>Whether a Match is a friendly between Clubs (both sides a Team).</summary>
        public static bool BetweenClubs(MatchOut m) => m.Kind == "friendly" && m.HomeTeamId != null && m.AwayTeamId != null;

        /// <summary>A typed kick-off, local <c>YYYY-MM-DD HH:MM</c>, as an RFC 3339 time in UTC; null for anything else or a
        /// time not in the future.</summary>
        public static string KickoffOf(string typed, DateTime now)
        {
            var m = Regex.Match(typed ?? "", @"^\s*(\d{4})-(\d{2})-(\d{2})[ T](\d{2}):(\d{2})\s*$");
            if (!m.Success) return null;
            if (!DateTime.TryParseExact($"{m.Groups[1]}-{m.Groups[2]}-{m.Groups[3]} {m.Groups[4]}:{m.Groups[5]}", "yyyy-MM-dd HH:mm",
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var at) || at <= now) return null;
            return at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }

        /// <summary>A kick-off in words: its local time, or as soon as both confirm.</summary>
        public static string KickoffWords(bool asap, string at) =>
            asap ? "as soon as both confirm"
                : DateTime.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var t)
                    ? t.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : at;

        /// <summary>Whether Jev plays the side <c>teamId</c> of a friendly (P11 ADR-0470); the API tells it to the User who
        /// holds the side only.</summary>
        public static bool JevOf(MatchOut m, string teamId) => (m.HomeTeamId == teamId ? m.HomeJev : m.AwayJev) == true;

        /// <summary>Where a friendly between Clubs stands, seen from the side <c>teamId</c>.</summary>
        public static string State(MatchOut m, string teamId)
        {
            bool home = m.HomeTeamId == teamId;
            string other = home ? m.AwayName : m.HomeName;
            bool mine = home ? m.HomeConfirmed == true : m.AwayConfirmed == true;
            bool theirs = home ? m.AwayConfirmed == true : m.HomeConfirmed == true;
            string kick = KickoffWords(m.Asap == true, m.KickoffAt);
            return m.Status switch
            {
                "invited" => home ? $"Invited {other}; waiting for their answer" : $"{other} invites you",
                "accepted" => $"Kick-off {kick}; {(mine ? "you confirmed" : "confirm it")}, {(theirs ? $"{other} confirmed" : $"waiting for {other} to confirm")}",
                "scheduled" => $"Confirmed by both: kick-off {kick}",
                "declined" => home ? $"{other} declined; your 60 Tokens returned" : "You declined",
                "expired" => home ? "Unanswered by its kick-off; your 60 Tokens returned" : "Not answered by its kick-off",
                "withdrawn" => m.WithdrawnBy == null ? "Called off: not confirmed by both by its kick-off"
                    : m.WithdrawnBy == teamId ? "You withdrew" : $"{other} withdrew; your Tokens returned",
                _ => m.Status,
            };
        }

        /// <summary>The notification a friendly's change brings the side <c>teamId</c>, if any (each step told, ADR-0383): from
        /// <c>before</c> (none the first time it is seen) to <c>now</c>.</summary>
        public static string News(FriendlySeen before, MatchOut now, string teamId)
        {
            bool home = now.HomeTeamId == teamId;
            string other = home ? now.AwayName : now.HomeName;
            if (before == null) return now.Status == "invited" && !home ? $"Friendly invitation from {other}" : null;
            string kick = KickoffWords(now.Asap == true, now.KickoffAt);
            if (before.Status != now.Status)
                return now.Status switch
                {
                    "accepted" => home ? $"{other} accepted your friendly: confirm it" : null,
                    "declined" => home ? $"{other} declined your friendly; your 60 Tokens returned" : null,
                    "scheduled" => $"The friendly against {other} confirmed by both: kick-off {kick}",
                    "expired" => home ? $"Your invitation to {other} expired unanswered; your 60 Tokens returned" : null,
                    "withdrawn" => now.WithdrawnBy == null ? $"The friendly against {other} called off: not confirmed by both by its kick-off"
                        : now.WithdrawnBy == teamId ? null : $"{other} withdrew from the friendly; your Tokens returned",
                    _ => null,
                };
            if (before.KickoffAt != (now.KickoffAt ?? "") || before.Asap != (now.Asap == true))
                return $"The friendly against {other}: kick-off changed to {kick}; confirm again";
            bool theirs = home ? now.AwayConfirmed == true : now.HomeConfirmed == true;
            bool theirsBefore = home ? before.AwayConfirmed : before.HomeConfirmed;
            return theirs && !theirsBefore ? $"{other} confirmed the friendly" : null;
        }
    }
}
