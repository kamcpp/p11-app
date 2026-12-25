// The ads' links (v6 Phase 5; kam, 2026-12-09: "open a target blank url with all securiyt
// ocnsideration"): only an absolute https address with a host and no credentials is a link.
using NUnit.Framework;
using Vexus.Viewer.World;

namespace Vexus.Viewer.Tests
{
    public class AdLinksTests
    {
        [Test]
        public void only_a_plain_https_address_is_an_ads_link()
        {
            Assert.AreEqual("https://prompteleven.com/", AdLinks.Safe("https://prompteleven.com"));
            Assert.AreEqual("https://shop.example.com/a?b=1", AdLinks.Safe(" https://shop.example.com/a?b=1 "));
            Assert.IsNull(AdLinks.Safe("http://prompteleven.com"), "not https");
            Assert.IsNull(AdLinks.Safe("javascript:alert(1)"));
            Assert.IsNull(AdLinks.Safe("data:text/html,<b>x</b>"));
            Assert.IsNull(AdLinks.Safe("/stadium/"), "relative");
            Assert.IsNull(AdLinks.Safe("https://user:pass@example.com"), "credentials in the address");
            Assert.IsNull(AdLinks.Safe(""));
            Assert.IsNull(AdLinks.Safe(null));
        }

        // every ad spot opens one address for now (kam, 2026-12-10: "also all ad spots must be
        // clickable, all open https://www.google.com for now.")
        [Test]
        public void every_ad_spot_opens_google_for_now()
        {
            Assert.AreEqual("https://www.google.com/", AdLinks.Safe(AdLinks.ForNow));
        }
    }
}
