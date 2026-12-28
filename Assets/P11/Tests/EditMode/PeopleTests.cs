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
    }
}
