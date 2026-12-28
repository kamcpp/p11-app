// A Team's Players' names and Abilities read from its players' list (P11 todo 1.5.60): the Abilities carried as
// strings of billionths, the names never lost to them.
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using P11.Protocol;

namespace P11.Tests
{
    public class PeopleTests
    {
        [Test]
        public void BillionthsAbilitiesAreReadWholeAndANameIsNeverLostToThem()
        {
            var players = JArray.Parse(@"[
                {""id"": ""a"", ""first_name"": ""Ann"", ""last_name"": ""Lee"",
                 ""abilities"": {""pace"": {""value"": ""67900000000"", ""points"": 3}, ""passing"": ""55000000000"", ""odd"": {""value"": true}}},
                {""id"": ""b"", ""first_name"": ""Bo"", ""last_name"": ""Kim""}
            ]");
            var people = P11MatchInfo.PeopleOf(players);
            Assert.AreEqual(("Ann Lee", "Bo Kim"), (people.Names["a"], people.Names["b"]));
            Assert.AreEqual(67, people.Abilities["a"]["pace"], "rounded down from 67.9");
            Assert.AreEqual(55, people.Abilities["a"]["passing"]);
            Assert.IsFalse(people.Abilities["a"].ContainsKey("odd"), "one not read is left out");
            Assert.AreEqual(0, people.Abilities["b"].Count);
        }

        [Test]
        public void EachSidesPlayersAbilitiesAreReadWhole()
        {
            // P11 todo 1.5.58: every Player's Ability Diagram, a Club's or a Bot's, from the live Match
            var by = P11MatchInfo.AbilitiesOf(JObject.Parse(@"{""u1"": {""pace"": ""71500000000""}, ""b1"": {""pace"": ""63000000000"", ""odd"": true}}"));
            Assert.AreEqual((71, 63), (by["u1"]["pace"], by["b1"]["pace"]));
            Assert.IsFalse(by["b1"].ContainsKey("odd"), "one not read is left out");
            Assert.IsEmpty(P11MatchInfo.AbilitiesOf(null));
        }
    }
}
