// The refresh token in the macOS Keychain (ADR-0292): kept, read back, replaced and cleared, per server.
using NUnit.Framework;
using P11.Protocol;

namespace P11.Tests
{
    public class KeychainTests
    {
        [Test]
        public void TheRefreshTokenIsKeptPerServerInTheKeychain()
        {
#if UNITY_EDITOR_OSX
            var store = new KeychainTokenStore("tokens", "P11 app tests, one item");
            var settings = new KeychainTokenStore("settings", "P11 app tests, one item");
            const string server = "https://p11.test";
            store.Delete();
            Assert.IsNull(store.Load(server));
            store.Save(server, "r1");
            Assert.AreEqual("r1", store.Load(server));
            settings.Save(server, "names=1");
            store.Save(server, "r2");
            Assert.AreEqual("r2", store.Load(server), "replaced, not added twice");
            Assert.AreEqual("names=1", settings.Load(server), "the other part of the same item kept, its keys apart");
            Assert.IsNull(store.Load("https://other.test"), "per server");
            store.Clear(server);
            Assert.IsNull(store.Load(server));
            Assert.AreEqual("names=1", settings.Load(server), "only its own cleared");
            store.Delete();
            Assert.IsNull(settings.Load(server), "one item for both");
#else
            Assert.Ignore("the Keychain is macOS's");
#endif
        }
    }
}
