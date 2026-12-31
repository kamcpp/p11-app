// The payment dialog's sums (P11 todo 1.5.65): the total, the Club's part and the Wallet's, whether they hold it.
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using P11.Protocol.Rest;
using P11.Protocol;

namespace P11.Tests
{
    public class InvoiceTests
    {
        [TestCase("null")]
        [TestCase("0.4")]
        [TestCase("1.0")]
        [TestCase("false")]
        [TestCase("true")]
        [TestCase("\"0\"")]
        [TestCase("-1")]
        [TestCase("9223372036854775808")]
        [TestCase("{}")]
        [TestCase("[]")]
        public void MarketPricesNeverCoerceInvalidInputToTokens(string raw)
        {
            var json = JObject.Parse("{\"price\":" + raw + "}");
            Assert.IsNull(ListingOut.FromJson(json).Price);
            Assert.IsNull(OfferOut.FromJson(json).Price);
        }

        [TestCase(0L)]
        [TestCase(1250L)]
        [TestCase(long.MaxValue)]
        public void MarketPricesPreserveValidIntegers(long price)
        {
            var json = new JObject { ["price"] = price };
            Assert.AreEqual(price, ListingOut.FromJson(json).Price);
            Assert.AreEqual(price, OfferOut.FromJson(json).Price);
        }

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
