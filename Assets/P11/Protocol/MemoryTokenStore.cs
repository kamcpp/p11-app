// A token store in memory: for the tests, and wherever the OS's secure store is not there yet.
using System.Collections.Generic;

namespace P11.Protocol
{
    public sealed class MemoryTokenStore : ITokenStore
    {
        readonly Dictionary<string, string> kept = new Dictionary<string, string>();

        public string Load(string server) => kept.TryGetValue(server, out var t) ? t : null;
        public void Save(string server, string refreshToken) => kept[server] = refreshToken;
        public void Clear(string server) => kept.Remove(server);
    }
}
