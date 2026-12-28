// The payment dialog's sums (P11 todo 1.5.65): the total, the Club's part and the Wallet's, whether they hold it.
using NUnit.Framework;
using P11.Protocol;

namespace P11.Tests
{
    public class InvoiceTests
    {
        [Test]
        public void TheTotalTheClubPaysAllItCanTheWalletTheRest()
        {
            Assert.AreEqual(10500, Invoice.Total(new[] { ("A Club", 7000L), ("Its first Team of 22 Players", 3500L) }));
            Assert.AreEqual((500L, 3000L), Invoice.Split(3500, true, 500), "the Club's 500, the Wallet the 3,000 it lacks");
            Assert.AreEqual((60L, 0L), Invoice.Split(60, true, 1027), "the Club holds it all");
            Assert.AreEqual((0L, 10500L), Invoice.Split(10500, false, 0), "no Club: the Wallet all");
            Assert.IsTrue(Invoice.Affordable(3000, 6000));
            Assert.IsFalse(Invoice.Affordable(3000, 2000));
        }
    }
}
