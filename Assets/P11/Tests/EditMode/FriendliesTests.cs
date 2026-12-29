// A friendly between Clubs in the p11-app (P11 todo 1.5.63): its kick-off typed, where it stands, each step told.
using System;
using NUnit.Framework;
using P11.Protocol;
using P11.Protocol.Rest;

namespace P11.Tests
{
    public class FriendliesTests
    {
        static MatchOut Friendly(string status = "invited", bool home = false, bool away = false, bool asap = false, string withdrawnBy = null) =>
            new MatchOut
            {
                Id = "f1", Kind = "friendly", HomeTeamId = "h", AwayTeamId = "a", HomeName = "Home FC", AwayName = "Away FC",
                KickoffAt = "2030-01-01T12:00:00Z", Status = status, HomeConfirmed = home, AwayConfirmed = away, Asap = asap,
                WithdrawnBy = withdrawnBy,
            };

        [Test]
        public void ATeamsLineOnItsClubsCardSaysNoNameTwice()
        {
            Assert.AreEqual("Team, 22 Players", TeamLine.Of("Kami FC", "Kami FC", "main", "22 Players"));
            Assert.AreEqual("Youth team, 13 Players", TeamLine.Of("Kami FC", "Kami FC", "youth", "13 Players"));
            Assert.AreEqual("Kami FC U19: youth team, 13 Players", TeamLine.Of("Kami FC", "Kami FC U19", "youth", "13 Players"));
        }

        [Test]
        public void AKickOffIsAFutureLocalTimeInUtc()
        {
            var now = new DateTime(2030, 1, 1, 10, 0, 0, DateTimeKind.Local);
            Assert.AreEqual(new DateTime(2030, 1, 1, 12, 30, 0, DateTimeKind.Local).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                Friendlies.KickoffOf("2030-01-01 12:30", now));
            Assert.IsNull(Friendlies.KickoffOf("2030-01-01 09:00", now), "in the past");
            Assert.IsNull(Friendlies.KickoffOf("2030-02-30 12:00", now), "no such day");
            Assert.IsNull(Friendlies.KickoffOf("tomorrow", now));
        }

        [Test]
        public void WhereItStandsAndEachStepFromEachSide()
        {
            Assert.AreEqual("Home FC invites you", Friendlies.State(Friendly(), "a"));
            Assert.AreEqual("Kick-off as soon as both confirm; confirm it, Home FC confirmed",
                Friendlies.State(Friendly("accepted", home: true, asap: true), "a"));
            Assert.AreEqual("Friendly invitation from Home FC", Friendlies.News(null, Friendly(), "a"));
            Assert.IsNull(Friendlies.News(null, Friendly(), "h"), "the inviter made it");
            Assert.AreEqual("Away FC accepted your friendly: confirm it", Friendlies.News(FriendlySeen.Of(Friendly()), Friendly("accepted"), "h"));
            Assert.AreEqual("Away FC confirmed the friendly",
                Friendlies.News(FriendlySeen.Of(Friendly("accepted")), Friendly("accepted", away: true), "h"));
            Assert.AreEqual("Away FC withdrew from the friendly; your Tokens returned",
                Friendlies.News(FriendlySeen.Of(Friendly("accepted")), Friendly("withdrawn", withdrawnBy: "a"), "h"));
            Assert.IsNull(Friendlies.News(FriendlySeen.Of(Friendly("accepted")), Friendly("withdrawn", withdrawnBy: "a"), "a"), "its own");
        }
    }
}
