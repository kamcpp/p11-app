// A finished match replayed from its recording (v6 Phase 3; kam, 2026-12-09: "Fix it: read the
// recording (Recommended)").
using System.IO;
using System.IO.Compression;
using System.Text;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using Vexus.Viewer.Protobuf;
using Vexus.Viewer.World;

namespace Vexus.Viewer.Tests
{
    public class RecordingReaderTests
    {
        static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

        // a recording as the engine writes one: a header, a whole World and stats, then the changes
        static byte[] Recording()
        {
            var header = new WireWriter();
            header.String(2, "i-1");
            header.Number(6, 200);
            var keyframe = new WireWriter();
            keyframe.Number(3, 0);
            keyframe.Bytes(4, Utf8(@"{""clock"": {""sim_time_ms"": 0}, ""records"": {""score"": {""A"": 0, ""B"": 0}, ""note"": ""x""}, ""objects"": [{""t"": [1, 2]}]}"));
            keyframe.Bytes(7, Utf8(@"{""A"": {""pass"": 1}}"));
            var delta = new WireWriter();
            delta.Number(3, 200);
            delta.Bytes(5, Utf8(@"[{""p"": [""clock"", ""sim_time_ms""], ""v"": 200}, {""p"": [""records"", ""score"", ""A""], ""v"": 1},
                                 {""p"": [""records"", ""note""], ""d"": true}, {""p"": [""objects"", 0, ""t"", 0], ""v"": 5}]"));
            delta.Bytes(8, Utf8(@"[{""p"": [""A"", ""pass""], ""v"": 2}]"));
            var stream = new WireWriter();
            stream.Delimited(header.ToArray());
            stream.Delimited(keyframe.ToArray());
            stream.Delimited(delta.ToArray());
            using (var output = new MemoryStream())
            {
                using (var gz = new GZipStream(output, CompressionMode.Compress, true))
                {
                    var raw = stream.ToArray();
                    gz.Write(raw, 0, raw.Length);
                }
                return output.ToArray();
            }
        }

        // the recording read once: its header, then each tick's World and stats whole, a frame of
        // changes applied to the one before; nothing after the last
        [Test]
        public void a_recording_gives_each_ticks_world_and_stats_whole()
        {
            var r = new RecordingReader(Recording());
            Assert.AreEqual("i-1", r.InstanceId);
            Assert.AreEqual(200u, r.TickMs);
            Assert.IsTrue(r.Next(out var t0, out var w0, out var s0));
            Assert.AreEqual(0, t0);
            Assert.AreEqual("x", (string)w0["records"]["note"]);
            Assert.AreEqual(1, (int)s0["A"]["pass"]);
            Assert.IsTrue(r.Next(out var t1, out var w1, out var s1));
            Assert.AreEqual(200, t1);
            Assert.AreEqual(1, (int)w1["records"]["score"]["A"]);
            Assert.IsNull(w1["records"]["note"], "a key removed");
            Assert.AreEqual(5, (int)w1["objects"][0]["t"][0], "an index in the path");
            Assert.AreEqual(2, (int)s1["A"]["pass"]);
            Assert.IsFalse(r.Next(out _, out _, out _));
        }

        // a file that is no recording is refused at once
        [Test]
        public void a_file_that_is_no_recording_is_refused()
        {
            Assert.Throws<InvalidDataException>(() => new RecordingReader(Utf8("error code: 524")));
        }
    }
}
