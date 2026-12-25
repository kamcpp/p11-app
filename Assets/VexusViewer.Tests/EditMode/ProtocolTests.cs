// (2026-12-08, v6 Phase 2: the hand-made Worlds brought to the shape the engine writes since
// 2026-11-27, ADR-0050: the play mode, the period and the score the engine's records, the playing
// time the clock Object's state.)
// The viewer's protocol code against hand-made bytes: the protobuf wire reader and writer, the
// messages it reads, the gRPC-web framing split across chunks and the World reader. (Moved from the
// old Unity viewer into the Stadium Viewer, v6 Phase 2; its tests of the old app and renderer went
// with them.)
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Vexus.Viewer.Net;
using Vexus.Viewer.Protobuf;
using Vexus.Viewer.World;

namespace Vexus.Viewer.Tests
{
    public class ProtocolTests
    {
        static byte[] WorldVersionBytes(string id, ulong version, string json)
        {
            var w = new List<byte>();
            void Varint(ulong v) { while (v >= 0x80) { w.Add((byte)(v | 0x80)); v >>= 7; } w.Add((byte)v); }
            void Bytes(int f, byte[] b) { Varint((ulong)(f << 3 | 2)); Varint((ulong)b.Length); w.AddRange(b); }
            Bytes(1, Encoding.UTF8.GetBytes(id));
            Varint(2 << 3); Varint(version);
            Bytes(3, Encoding.UTF8.GetBytes(json));
            Varint(99 << 3); Varint(7); // an unknown field is skipped
            return w.ToArray();
        }

        [Test]
        public void AWorldVersionDecodes()
        {
            var m = WorldVersion.Decode(WorldVersionBytes("inst", 300, "{\"version\":300}"));
            Assert.AreEqual("inst", m.InstanceId);
            Assert.AreEqual(300UL, m.Version);
            Assert.AreEqual("{\"version\":300}", m.Json);
        }

        [Test]
        public void TheWatchRequestEncodesItsInstance()
        {
            var b = new WatchRequest { InstanceId = "abc" }.Encode();
            CollectionAssert.AreEqual(new byte[] { 0x0a, 3, (byte)'a', (byte)'b', (byte)'c' }, b);
        }

        [Test]
        public void FramesSplitAcrossChunksAndTheTrailersEndTheCall()
        {
            var msg = WorldVersionBytes("i", 1, "{}");
            var stream = new List<byte>();
            stream.AddRange(GrpcWeb.Frame(msg));
            stream.AddRange(GrpcWeb.Frame(msg));
            var trailer = Encoding.ASCII.GetBytes("grpc-status: 0\r\ngrpc-message: \r\n");
            stream.Add(0x80); stream.Add(0); stream.Add(0); stream.Add(0); stream.Add((byte)trailer.Length); stream.AddRange(trailer);
            var dec = new GrpcWebDecoder();
            int messages = 0; int? status = null;
            dec.OnMessage += m => { messages++; Assert.AreEqual(1UL, WorldVersion.Decode(m).Version); };
            dec.OnTrailers += (s, _) => status = s;
            var all = stream.ToArray();
            for (int i = 0; i < all.Length; i += 3)   // three bytes at a time
            {
                var n = System.Math.Min(3, all.Length - i);
                var c = new byte[n]; System.Array.Copy(all, i, c, 0, n);
                dec.Feed(c, n);
            }
            Assert.AreEqual(2, messages);
            Assert.AreEqual(0, status);
        }

        [Test]
        public void TheWorldReaderReadsAPitch()
        {
            var w = new WorldDoc("{\"version\":9,\"clock\":{\"sim_time_ms\":3000},\"field\":{\"state\":{\"length\":40,\"width\":20}}," +
                "\"groups\":[{\"group_id\":\"g\",\"state\":{\"side\":\"A\",\"attack\":1}}]," +
                "\"actors\":[{\"actor_id\":\"a1\",\"group_id\":\"g\",\"kinds\":[\"goalkeeper\"],\"body\":{\"t\":[-19,0],\"r\":0},\"state\":{\"number\":1},\"fatigue\":{\"stamina\":4000}}]," +
                "\"objects\":[{\"object_instance_id\":\"b\",\"body\":{\"t\":[3,1]},\"state\":{\"kind\":\"ball\"}}," +
                "{\"object_template\":\"clock\",\"state\":{\"clock_ms\":0}}]," +
                "\"carriers\":[{\"payload\":{\"call\":\"kick_in\"},\"emitted_version\":8}]," +
                "\"records\":{\"play_mode\":\"before_kick_off\",\"period\":1,\"score\":{\"A\":1,\"B\":0}}," +
                "\"rules\":{\"ball\":\"b\",\"kick_off_at_ms\":5000}}");
            Assert.IsTrue(w.IsPitch);
            var a = w.Actors()[0];
            Assert.AreEqual("A", a.Side); Assert.IsTrue(a.Keeper); Assert.AreEqual(4000, a.Stamina);
            Assert.AreEqual(3f, w.Ball().Value.x);
            Assert.AreEqual("kick_in", w.Calls()[0].Name);
            Assert.AreEqual(("Kick-off", 2), w.Countdown().Value);
            Assert.AreEqual(1, w.Score("A"));
            Assert.AreEqual("Kick in", WorldDoc.Readable("kick_in"));
        }

        [Test]
        public void TheCallBubbleTheCelebrationAndTheReason()
        {
            var w = new WorldDoc("{\"clock\":{\"sim_time_ms\":11000},\"records\":{\"play_mode\":\"timeout\"},\"rules\":{\"timeout_by\":\"B\"," +
                "\"last_call\":{\"call\":\"yellow_card\",\"team\":\"A\",\"number\":4,\"at_ms\":10000}," +
                "\"last_goal\":{\"team\":\"A\",\"at_ms\":7000},\"timeout_requests\":{\"A\":{\"coach\":\"c-a\"}}}}");
            Assert.AreEqual("Yellow card A #4", w.FreshCall());
            Assert.IsNull(w.Celebration(), "four seconds on: over");
            Assert.AreEqual("Timeout requested by B's coach", w.CountdownReason());
            Assert.IsTrue(w.PendingCoaches().Contains("c-a"));
        }
    

        // kam, 2026-11-16: the teardrop's tip, a click's pick, a seen body's facing
        [Test]
        public void VideoSupportCountdownReasonAndVerdict()
        {
            var w = new WorldDoc("{\"clock\":{\"sim_time_ms\":3000},\"records\":{\"play_mode\":\"video_support\"},\"rules\":{" +
                "\"video_support\":{\"by\":\"B\",\"loaded_pct\":63}}}");
            Assert.AreEqual(63, w.VideoSupportPct());
            Assert.AreEqual("Challenged by B's coach", w.CountdownReason());
            Assert.AreEqual("Video Support: goal A", WorldDoc.CallText("vs_goal", "A", null));
            // the frame: equal margins above the top boards and below the coach areas
            var f = new WorldDoc("{\"field\":{\"state\":{\"length\":40,\"width\":20,\"ads\":{\"boards\":[{\"t\":[0,11.7],\"h\":0.8}]}," +
                "\"technical_areas\":[{\"coach_area\":{\"y\":[-14.6,-12.25]}}]}}}").Frame();
            Assert.AreEqual(12.7f, f.top, 1e-4f);
            Assert.AreEqual(-15.2f, f.bottom, 1e-4f);
        }
    

        // kam, 2026-11-16: the side of the goal the ball hit, for a second
        [Test]
        public void TheFrameHitShowsForASecond()
        {
            var w = new WorldDoc("{\"clock\":{\"sim_time_ms\":5500},\"rules\":{\"frame_hit\":{\"x\":1,\"y\":-1,\"at_ms\":5000}}}");
            Assert.AreEqual((1, -1), w.FrameHit().Value);
            var later = new WorldDoc("{\"clock\":{\"sim_time_ms\":6000},\"rules\":{\"frame_hit\":{\"x\":1,\"y\":-1,\"at_ms\":5000}}}");
            Assert.IsNull(later.FrameHit());
        }
    

        // kam, 2026-11-16: the selected actor's sight, fading to nothing at its range
        [Test]
        public void TheScoreBarsGoalsAndClock()
        {
            var w = new WorldDoc("{\"records\":{\"period\":2},\"objects\":[{\"object_template\":\"clock\",\"state\":{\"clock_ms\":125000}}],\"rules\":{\"goals\":[{\"team\":\"A\",\"number\":7,\"minute\":3}," +
                "{\"team\":\"B\",\"number\":4,\"minute\":5,\"own_goal\":true},{\"team\":\"A\",\"number\":2,\"minute\":8}]}}");
            Assert.AreEqual("#7 3'  #2 8'", w.GoalLines("A"));
            Assert.AreEqual("#4 (OG) 5'", w.GoalLines("B"));
            Assert.AreEqual("2nd Half  02:05", w.MatchClock());
        }
    

        // kam, 2026-11-16: Video Support challenges left
        [Test]
        public void TheChallengesLeft()
        {
            var w = new WorldDoc("{\"rules\":{\"video_support\":{\"left\":{\"A\":1,\"B\":0},\"used\":{\"A\":3,\"B\":1},\"max\":3}}}");
            Assert.AreEqual(0, w.ChallengesLeft("A"), "the match's most reached");
            Assert.AreEqual(0, w.ChallengesLeft("B"), "this period's spent");
            Assert.AreEqual(1, new WorldDoc("{\"rules\":{}}").ChallengesLeft("A"));
        }
    

        // kam, 2026-11-16: the new-match wizard's capacity check and its body
        [Test]
        public void ACallCarriesItsMatchAndTickTime()
        {
            var w = new WorldDoc("{\"clock\":{\"sim_time_ms\":581300},\"records\":{\"period\":2},\"objects\":[{\"object_template\":\"clock\",\"state\":{\"clock_ms\":277000}}],\"carriers\":[{\"family\":\"sound\",\"emitted_version\":5813,\"payload\":{\"call\":\"corner_kick\"}}]}");
            Assert.AreEqual("2nd Half 04:37 · 581.3 s · v5813", w.Calls()[0].Stamp);
            Assert.AreEqual("v7", new Call { Version = 7 }.Stamped(null).Stamp, "an old call: the version only");
        }
    }
}
