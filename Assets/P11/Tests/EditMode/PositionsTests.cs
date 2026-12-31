using System.Linq;
using NUnit.Framework;
using P11.Protocol;

namespace P11.Tests
{
    public class PositionsTests
    {
        [Test]
        public void EveryRoleHasItsOwnCodeAndColorAnUnknownOneItsWords()
        {
            // P11 todo 2.14: the roles of a new Team (club-service's TEAM_ROLES), from the back to the front
            var all = new[] { "goalkeeper", "center_back", "full_back", "defensive_midfielder", "central_midfielder",
                "attacking_midfielder", "winger", "striker" }.Select(Positions.Of).ToArray();
            CollectionAssert.AreEqual(new[] { "GK", "CB", "FB", "DMF", "CMF", "AMF", "WF", "CF" }, all.Select(p => p.code));
            Assert.AreEqual(8, all.Select(p => p.color).Distinct().Count());
            Assert.AreEqual("wing back", Positions.Of("wing_back").code);
            Assert.AreEqual("", Positions.Of(null).code);
        }
    }
}
