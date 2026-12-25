// The messages of vexus.actor.v1 the viewer reads (proto/vexus/actor/v1/actor.proto): the Watch
// stream's WorldVersion and the Metrics stream's MatchMetrics (the fields the panel shows).
using System.Text;

namespace Vexus.Viewer.Protobuf
{
    public sealed class WatchRequest
    {
        public string InstanceId = "";
        public byte[] Encode() { var w = new WireWriter(); w.String(1, InstanceId); return w.ToArray(); }
    }

    public sealed class WorldVersion
    {
        public string InstanceId = "";
        public ulong Version;
        public byte[] WorldJson = new byte[0];
        public string Json => Encoding.UTF8.GetString(WorldJson);
        /// <summary>The stats document at this version (BB123), with the viewers' layer (BB151); empty without one.</summary>
        public byte[] StatsJson = new byte[0];

        public static WorldVersion Decode(byte[] b)
        {
            var m = new WorldVersion();
            var r = new WireReader(b);
            while (r.More)
            {
                var (f, w) = r.Tag();
                switch (f)
                {
                    case 1 when w == 2: m.InstanceId = r.String(); break;
                    case 2 when w == 0: m.Version = r.Varint(); break;
                    case 3 when w == 2: m.WorldJson = r.Bytes(); break;
                    case 4 when w == 2: m.StatsJson = r.Bytes(); break;
                    default: r.Skip(w); break;
                }
            }
            return m;
        }
    }

    /// <summary>The monitoring panel's message (MatchMetrics; the per-Actor rows are skipped).</summary>
    public sealed class MatchMetrics
    {
        public string InstanceId = "", Status = "", ApplyOrder = "", UsageJson = "";
        public ulong Tick, Version, SimTimeMs, LogBytes, AppliedTotal, RejectedTotal;
        public uint TickMs, Received, Applied, Rejected, Late, ActorsConnected, ActorsExpected, QueueDepth;
        public double TickDurationMs, TickLagMs, PhysicsMs, ScriptsMs, CutMs, LogWriteMs, SnapshotMs, WallPerSim;
        public bool Stored;

        public static MatchMetrics Decode(byte[] b)
        {
            var m = new MatchMetrics();
            var r = new WireReader(b);
            while (r.More)
            {
                var (f, w) = r.Tag();
                switch (f)
                {
                    case 1 when w == 2: m.InstanceId = r.String(); break;
                    case 2 when w == 0: m.Tick = r.Varint(); break;
                    case 3 when w == 0: m.Version = r.Varint(); break;
                    case 4 when w == 2: m.Status = r.String(); break;
                    case 5 when w == 0: m.TickMs = (uint)r.Varint(); break;
                    case 6 when w == 2: m.ApplyOrder = r.String(); break;
                    case 7 when w == 1: m.TickDurationMs = r.Double(); break;
                    case 8 when w == 1: m.TickLagMs = r.Double(); break;
                    case 9 when w == 1: m.PhysicsMs = r.Double(); break;
                    case 10 when w == 1: m.ScriptsMs = r.Double(); break;
                    case 11 when w == 1: m.CutMs = r.Double(); break;
                    case 12 when w == 1: m.LogWriteMs = r.Double(); break;
                    case 13 when w == 1: m.SnapshotMs = r.Double(); break;
                    case 14 when w == 0: m.Received = (uint)r.Varint(); break;
                    case 15 when w == 0: m.Applied = (uint)r.Varint(); break;
                    case 16 when w == 0: m.Rejected = (uint)r.Varint(); break;
                    case 17 when w == 0: m.Late = (uint)r.Varint(); break;
                    case 18 when w == 0: m.ActorsConnected = (uint)r.Varint(); break;
                    case 19 when w == 0: m.ActorsExpected = (uint)r.Varint(); break;
                    case 21 when w == 0: m.QueueDepth = (uint)r.Varint(); break;
                    case 22 when w == 0: m.LogBytes = r.Varint(); break;
                    case 23 when w == 0: m.SimTimeMs = r.Varint(); break;
                    case 24 when w == 1: m.WallPerSim = r.Double(); break;
                    case 26 when w == 0: m.AppliedTotal = r.Varint(); break;
                    case 27 when w == 0: m.RejectedTotal = r.Varint(); break;
                    case 28 when w == 0: m.Stored = r.Varint() != 0; break;
                    case 29 when w == 2: m.UsageJson = r.String(); break;
                    default: r.Skip(w); break;
                }
            }
            return m;
        }
    }
}
