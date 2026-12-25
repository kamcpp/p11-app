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
            var store = new KeychainTokenStore("P11 app tests");
            const string server = "https://p11.test";
            store.Clear(server);
            Assert.IsNull(store.Load(server));
            store.Save(server, "r1");
            Assert.AreEqual("r1", store.Load(server));
            store.Save(server, "r2");
            Assert.AreEqual("r2", store.Load(server), "replaced, not added twice");
            Assert.IsNull(store.Load("https://other.test"), "per server");
            store.Clear(server);
            Assert.IsNull(store.Load(server));
#else
            Assert.Ignore("the Keychain is macOS's");
#endif
        }
    }
}
