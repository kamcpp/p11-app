// A Team's invitations (P11 todo 1.5.71, ADR-0397), as the web's invitations_test.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using P11.Protocol;
using P11.Protocol.Rest;

namespace P11.Tests
{
    public class InvitationsTests
    {
        static MatchOut Friendly(string id, string home, string away, string status, string at) => new MatchOut
            { Id = id, Kind = "friendly", HomeTeamId = home, AwayTeamId = away, HomeName = home, AwayName = away, Status = status, KickoffAt = at };

        [Test]
        public void ATeamsOpenInvitationsReceivedFirstThenSent()
        {
            var fixtures = new List<MatchOut>
            {
                Friendly("sent", "mine", "other", "invited", "2027-01-02T10:00:00Z"),
                Friendly("received-late", "other", "mine", "accepted", "2027-01-03T10:00:00Z"),
                Friendly("received", "other", "mine", "invited", "2027-01-01T10:00:00Z"),
                Friendly("played", "other", "mine", "finished", "2026-12-01T10:00:00Z"),
            };
            CollectionAssert.AreEqual(new[] { "received", "received-late", "sent" }, Invitations.Open(fixtures, "mine").Select(m => m.Id).ToArray());
            Assert.AreEqual(2, Invitations.Waiting(fixtures), "the invited ones, sent or received");
        }
    }
}
