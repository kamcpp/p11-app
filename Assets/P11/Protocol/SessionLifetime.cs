using System.Threading;

namespace P11.Protocol.Rest
{
    public sealed partial class P11Rest
    {
        public CancellationToken Lifetime => auth is P11Session session ? session.Lifetime : default;
    }
}
