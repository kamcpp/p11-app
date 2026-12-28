// The Club Finder's tags and cells (P11 todo 1.5.67, ADR-0388).
using NUnit.Framework;
using P11.Protocol;
using P11.Protocol.Rest;

namespace P11.Tests
{
    public class ClubFinderTests
    {
        [Test]
        public void ItsTagsAndARowsCells()
        {
            CollectionAssert.AreEqual(new[] { "all", "mine", "recent", "country", "level" }, System.Linq.Enumerable.Select(ClubFinder.Tags, t => t.Tag));
            Assert.AreEqual(("Second FC (mine)", "Utrecht", "NL", "3"),
                ClubFinder.Cells(new FinderRow { Name = "Second FC", City = "Utrecht", Country = "NL", Level = 3, Mine = true }));
            Assert.AreEqual(("Rapida FC", "Vienna", "AT", "–"),
                ClubFinder.Cells(new FinderRow { Name = "Rapida FC", City = "Vienna", Country = "AT", Mine = false }));
        }
    }
}
