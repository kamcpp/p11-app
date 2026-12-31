// The p11-app's protocol layer (ADR-0289), tested against a fake P11: a handler answering HTTP as P11 would.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using NUnit.Framework;
using P11.Protocol;
using P11.Protocol.Transport;
using Pb = global::P11.Live.V1;

namespace P11.Tests
{
    /// <summary>A P11 in a test: each request answered by the function given, every request kept.</summary>
    sealed class FakeP11 : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage, string, HttpResponseMessage> answer;
        public readonly List<(HttpMethod method, string path, string body, string auth)> Asked = new List<(HttpMethod, string, string, string)>();

        public FakeP11(Func<HttpRequestMessage, string, HttpResponseMessage> answer) { this.answer = answer; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
        {
            var body = r.Content == null ? "" : await r.Content.ReadAsStringAsync();
            Asked.Add((r.Method, r.RequestUri.PathAndQuery, body, r.Headers.Authorization?.Parameter));
            return answer(r, body);
        }

        public static HttpResponseMessage Json(HttpStatusCode code, string json) =>
            new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public static HttpResponseMessage GrpcWeb(params IMessage[] messages)
        {
            var bytes = new MemoryStream();
            foreach (var m in messages) bytes.Write(P11.Protocol.Transport.GrpcWeb.Frame(m.ToByteArray()));
            var trailer = Encoding.ASCII.GetBytes("grpc-status: 0\r\n");
            bytes.WriteByte(0x80);
            bytes.Write(new[] { (byte)(trailer.Length >> 24), (byte)(trailer.Length >> 16), (byte)(trailer.Length >> 8), (byte)trailer.Length });
            bytes.Write(trailer);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes.ToArray()) };
        }
    }

    public class ProtocolTests
    {
        const string Server = "https://p11.test";

        static Pb.WorldFrame Frame(uint tick) => new Pb.WorldFrame
        {
            MatchId = "m1",
            Tick = tick,
            ClockMs = tick * 100,
            Phase = Pb.MatchPhase.FirstHalf,
            Score = new Pb.Score { Home = 1, Away = 0 },
            Ball = new Pb.Ball { Position = new Pb.Vec3 { X = 52.5f, Y = 34f, Z = 0.11f }, Velocity = new Pb.Vec3 { X = 3f } },
            Players =
            {
                new Pb.PlayerState { PlayerId = "p9", Side = Pb.Side.Home, ShirtNumber = 9, Position = new Pb.Vec3 { X = 50, Y = 30 }, Heading = 1.5f, Stamina = 0.8f, Cautioned = true, Condition = 0.6f, Call = "I've got 7!" },
                new Pb.PlayerState { PlayerId = "bot-x-a-1", Side = Pb.Side.Away, ShirtNumber = 1, Goalkeeper = true },
            },
            Events = { new Pb.MatchEvent { Tick = tick, Side = Pb.Side.Home, Goal = new Pb.Goal { ScorerPlayerId = "p9" } } },
        };

        [Test]
        public void GrpcWebFramesComeOutWholeFromAnyChunks()
        {
            var a = new Pb.WatchResponse { Frame = Frame(1) };
            var bytes = GrpcWeb.Frame(a.ToByteArray()).Concat(GrpcWeb.Frame(new Pb.WatchResponse { Frame = Frame(2) }.ToByteArray())).ToArray();
            var got = new List<byte[]>();
            var dec = new GrpcWebDecoder();
            dec.OnMessage += got.Add;
            // fed a byte at a time: the frames still come out whole
            foreach (var b in bytes) dec.Feed(new[] { b }, 1);
            Assert.AreEqual(2, got.Count);
            Assert.AreEqual(2u, Pb.WatchResponse.Parser.ParseFrom(got[1]).Frame.Tick);
            Assert.AreEqual((5, "no such Match"), GrpcWebDecoder.ParseTrailers("grpc-status: 5\r\ngrpc-message: no%20such%20Match"));
        }

        [Test]
        public void AFrameIsTheAppsOwn()
        {
            var m = Frames.From(Frame(7));
            Assert.AreEqual(("m1", 7u, 700u, Phase.FirstHalf, 1, 0), (m.MatchId, m.Tick, m.ClockMs, m.Phase, m.HomeGoals, m.AwayGoals));
            Assert.AreEqual(2, m.Players.Count);
            var p9 = m.Players[0];
            // its Condition and its call (P11 ADR-0316, ADR-0312)
            Assert.AreEqual((0.6f, "I've got 7!"), (p9.Condition, p9.Call));
            Assert.AreEqual(("p9", Side.Home, 9, 50f, 30f, 1.5f, true), (p9.PlayerId, p9.Side, p9.ShirtNumber, p9.X, p9.Y, p9.Heading, p9.Cautioned));
            Assert.IsTrue(m.Players[1].Goalkeeper);
            Assert.AreEqual((52.5f, 34f, 3f), (m.Ball.X, m.Ball.Y, m.Ball.Vx));
            Assert.AreEqual((EventKind.Goal, "p9"), (m.Events.Single().Kind, m.Events.Single().PlayerId));
        }

        [Test]
        public async Task SigningInKeepsTheRefreshTokenAndARefusedCallIsRenewedOnce()
        {
            int watched = 0;
            var p11 = new FakeP11((r, body) => r.RequestUri.AbsolutePath switch
            {
                "/api/v1/sessions" => FakeP11.Json(HttpStatusCode.OK, "{\"access_token\":\"a1\",\"refresh_token\":\"r1\"}"),
                "/api/v1/sessions/refresh" => FakeP11.Json(HttpStatusCode.OK, "{\"access_token\":\"a2\",\"refresh_token\":\"r2\"}"),
                "/api/v1/me" => FakeP11.Json(HttpStatusCode.OK, "{\"id\":\"u1\",\"username\":\"kam\"}"),
                // the first Watch call's token refused, the renewed one taken
                "/api/v1/watch" => ++watched == 1
                    ? FakeP11.Json(HttpStatusCode.Unauthorized, "{\"error\":{\"code\":\"unauthenticated\",\"message\":\"expired\"}}")
                    : FakeP11.Json(HttpStatusCode.OK, "{\"live\":[],\"past\":[]}"),
                _ => FakeP11.Json(HttpStatusCode.NotFound, "{\"error\":{\"code\":\"not_found\",\"message\":\"no\"}}"),
            });
            var http = new HttpClient(p11);
            var store = new MemoryTokenStore();
            var session = new P11Session(Server, store, http);
            var me = await session.SignIn("kam", "secret");
            Assert.AreEqual("kam", me.Username);
            Assert.AreEqual("r1", store.Load(Server), "the refresh token kept for the server");
            await new P11Watch(session, http).List(null, null, true);
            Assert.AreEqual("a2", session.AccessToken, "renewed once");
            Assert.AreEqual("r2", store.Load(Server));
            Assert.AreEqual("a2", p11.Asked.Last().auth);
            // a new run: signed in again from the kept token
            var again = new P11Session(Server, store, http);
            Assert.IsTrue(await again.Restore());
            Assert.AreEqual("u1", again.Me.Id);
        }

        [Test]
        public async Task CallsRefusedTogetherShareOneRenewalAndARefusedOneSignsOut()
        {
            // P11 todo 1.5.85: a refresh token is single-use; two renewals with it, the second refused, signed the User out
            int renewals = 0;
            var refused = false;
            // the server answers only once all five have asked: however busy the machine, they are together
            using var asked = new ManualResetEventSlim();
            var p11 = new FakeP11((r, body) => r.RequestUri.AbsolutePath switch
            {
                "/api/v1/sessions" => FakeP11.Json(HttpStatusCode.OK, "{\"access_token\":\"a1\",\"refresh_token\":\"r1\"}"),
                "/api/v1/sessions/refresh" => asked.Wait(10000) && ++renewals == 1 && !refused
                    ? FakeP11.Json(HttpStatusCode.OK, "{\"access_token\":\"a2\",\"refresh_token\":\"r2\"}")
                    : FakeP11.Json(HttpStatusCode.Unauthorized, "{\"error\":{\"code\":\"invalid_refresh\",\"message\":\"sign in again\"}}"),
                "/api/v1/me" => FakeP11.Json(HttpStatusCode.OK, "{\"id\":\"u1\",\"username\":\"kam\"}"),
                _ => FakeP11.Json(HttpStatusCode.NotFound, "{\"error\":{\"code\":\"not_found\",\"message\":\"no\"}}"),
            });
            var store = new MemoryTokenStore();
            var session = new P11Session(Server, store, new HttpClient(p11));
            await session.SignIn("kam", "secret");
            int signedOut = 0;
            session.SignedOut += () => signedOut++;
            var five = Enumerable.Range(0, 5).Select(_ => session.Refresh()).ToArray();
            asked.Set();
            var together = await Task.WhenAll(five);
            Assert.IsTrue(together.All(ok => ok), "all renewed");
            Assert.AreEqual(1, renewals, "one renewal for the five");
            Assert.AreEqual(("a2", "r2", 0), (session.AccessToken, store.Load(Server), signedOut));
            // a renewal refused: signed out, and said so
            refused = true;
            var interaction = session.Api.Lifetime;
            Assert.IsFalse(await session.Refresh());
            Assert.IsTrue(interaction.IsCancellationRequested);
            Assert.AreEqual(((string)null, (string)null, 1), (session.AccessToken, store.Load(Server), signedOut));
        }

        [Test]
        public async Task ASignInStaysKeptThroughTheServersErrorsAndASecondP11sRenewal()
        {
            // P11 todo 2.29
            HttpStatusCode? down = null;
            var good = "r1";
            var store = new MemoryTokenStore();
            Action raced = null;
            var p11 = new FakeP11((r, body) =>
            {
                if (r.RequestUri.AbsolutePath == "/api/v1/me") return FakeP11.Json(HttpStatusCode.OK, "{\"id\":\"u1\",\"username\":\"kam\"}");
                if (down is HttpStatusCode code) return FakeP11.Json(code, "{}");
                raced?.Invoke();
                raced = null;
                if (!body.Contains(good)) return FakeP11.Json(HttpStatusCode.Unauthorized, "{\"error\":{\"code\":\"invalid_refresh\",\"message\":\"no\"}}");
                good += "+";
                return FakeP11.Json(HttpStatusCode.OK, "{\"access_token\":\"a\",\"refresh_token\":\"" + good + "\"}");
            });
            store.Save(Server, "r1");
            P11Session Started() => new P11Session(Server, store, new HttpClient(p11));
            foreach (var code in new[] { HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable, (HttpStatusCode)429 })
            {
                down = code;
                var threw = false;
                try { await Started().Restore(); } catch (ApiException) { threw = true; }
                Assert.IsTrue(threw, "the server could not say");
                Assert.AreEqual("r1", store.Load(Server), $"still kept after {code}");
            }
            down = null;
            Assert.IsTrue(await Started().Restore());
            Assert.AreEqual("r1+", store.Load(Server));
            // another P11 on this device renews it while this one asks
            raced = () => { good = "other"; store.Save(Server, "other"); };
            Assert.IsTrue(await Started().Restore());
            Assert.AreEqual("other+", store.Load(Server));
            // truly refused: signed out
            good = "gone";
            Assert.IsFalse(await Started().Restore());
            Assert.IsNull(store.Load(Server));
        }

        [Test]
        public async Task TheGeneratedRestClientReadsSendsAndRenewsAsTheWebs()
        {
            int wallets = 0;
            var p11 = new FakeP11((r, body) => r.RequestUri.AbsolutePath switch
            {
                "/api/v1/sessions" => FakeP11.Json(HttpStatusCode.OK, "{\"access_token\":\"a1\",\"refresh_token\":\"r1\"}"),
                "/api/v1/sessions/refresh" => FakeP11.Json(HttpStatusCode.OK, "{\"access_token\":\"a2\",\"refresh_token\":\"r2\"}"),
                "/api/v1/me" => FakeP11.Json(HttpStatusCode.OK, "{\"id\":\"u1\",\"username\":\"kam\"}"),
                // the first call's token refused, the renewed one taken
                "/api/v1/wallet" => ++wallets == 1
                    ? FakeP11.Json(HttpStatusCode.Unauthorized, "{\"error\":{\"code\":\"unauthenticated\",\"message\":\"expired\"}}")
                    : FakeP11.Json(HttpStatusCode.OK, "{\"wallet\":{\"total\":120,\"earned\":20,\"bought\":100},\"clubs\":[{\"club_id\":\"c1\",\"total\":5,\"earned\":5,\"bought\":0}]}"),
                "/api/v1/transfers" => FakeP11.Json(HttpStatusCode.BadRequest, "{\"error\":{\"code\":\"short\",\"message\":\"the Wallet is short\"}}"),
                _ => FakeP11.Json(HttpStatusCode.NotFound, "{\"error\":{\"code\":\"not_found\",\"message\":\"no\"}}"),
            });
            var http = new HttpClient(p11);
            var session = new P11Session(Server, new MemoryTokenStore(), http);
            await session.SignIn("kam", "secret");
            var w = await session.Api.Wallet();
            Assert.AreEqual(120L, w.Wallet.Total);
            Assert.AreEqual(20L, w.Wallet.Earned);
            Assert.AreEqual(100L, w.Wallet.Bought);
            Assert.AreEqual("c1", w.Clubs.Single().ClubId);
            Assert.AreEqual("a2", p11.Asked.Last().auth, "renewed once");
            // a body sent as its schema; the error contract thrown
            var e = Assert.ThrowsAsync<ApiException>(() => session.Api.Transfer(new P11.Protocol.Rest.TransferIn { ClubId = "c1", To = "club", Earned = 5 }));
            Assert.AreEqual(("short", "the Wallet is short"), (e.Code, e.Message));
            var sent = Newtonsoft.Json.Linq.JObject.Parse(p11.Asked.Last().body);
            Assert.AreEqual(("c1", "club", 5L), ((string)sent["club_id"], (string)sent["to"], (long)sent["earned"]));
            Assert.IsNull(sent["bought"], "an unset field not sent");
        }

        [Test]
        public void TheWatchListIsReadAsTheWebAppReadsIt()
        {
            var list = P11Watch.Read(Newtonsoft.Json.Linq.JToken.Parse(
                "{\"live\":[{\"match_id\":\"m1\",\"kind\":\"friendly\",\"state\":\"live\",\"home_name\":\"Kam FC\",\"away_name\":\"Wolfden Town\"," +
                "\"home_country\":\"NL\",\"home_flag\":{\"background\":\"#d00000\",\"emblem\":\"star\"},\"away_flag\":{\"background\":\"#0B3D91\",\"pattern\":\"vertical\",\"band\":\"#F2B705\",\"emblem\":\"bolt\",\"emblem_color\":\"#1B1F3B\"},\"kickoff_at\":\"2026-12-25T12:00:00Z\",\"tick\":2710,\"mine\":true,\"team_id\":\"t1\"}]," +
                "\"past\":[{\"match_id\":\"m2\",\"kind\":\"league\",\"state\":\"finished\",\"home_name\":\"A\",\"away_name\":\"B\",\"home_goals\":2,\"away_goals\":1,\"kickoff_at\":\"2026-12-24T12:00:00Z\",\"finished_at\":\"2026-12-24T12:19:00Z\"}]}"));
            var m1 = list.Live.Single();
            Assert.AreEqual(("m1", true, "NL", 2710u, "t1"), (m1.MatchId, m1.Live, m1.HomeCountry, m1.Tick.Value, m1.TeamId));
            StringAssert.Contains("#d00000", m1.HomeFlag);
            StringAssert.Contains("vertical", m1.AwayFlag);
            var m2 = list.Past.Single();
            Assert.AreEqual((2, 1, false), (m2.HomeGoals.Value, m2.AwayGoals.Value, m2.Live));
        }

        [Test]
        public void ALiveStreamHandsOutItsFramesOnPumpThenItsEnd()
        {
            var p11 = new FakeP11((r, body) => FakeP11.GrpcWeb(new Pb.WatchResponse { Frame = Frame(1) }, new Pb.WatchResponse { Frame = Frame(2) }));
            var http = new HttpClient(p11);
            var live = new P11Live(new P11Session(Server, new MemoryTokenStore(), http), http);
            var frames = new List<MatchFrame>();
            string end = "not yet";
            using var stream = live.Watch("m1");
            stream.Frame += frames.Add;
            stream.Ended += e => end = e;
            // nothing is handed out until pumped, on the caller's thread
            var until = DateTime.UtcNow.AddSeconds(5);
            while (!stream.HasEnded && DateTime.UtcNow < until)
            {
                stream.Pump();
                Thread.Sleep(10);
            }
            stream.Pump();
            Assert.AreEqual(new uint[] { 1, 2 }, frames.Select(f => f.Tick).ToArray());
            Assert.IsNull(end, "the stream ended as the Match did");
            Assert.AreEqual("/p11.live.v1.LiveMatchService/Watch", p11.Asked.Single().path);
        }

        [Test]
        public void ReplayBurstDrainsInOrderAcrossBoundedPumps()
        {
            var ticks = Enumerable.Range(1, 192).Select(t => (uint)t).ToArray();
            var messages = ticks.Select(t => new Pb.WatchResponse { Frame = Frame(t) }).ToArray();
            using var http = new HttpClient(new FakeP11((r, body) => FakeP11.GrpcWeb(messages)));
            var live = new P11Live(new P11Session(Server, new MemoryTokenStore(), http), http);
            using var stream = live.Replay("m1", 0, 1);
            var received = new List<uint>();
            stream.Frame += f => received.Add(f.Tick);
            var until = DateTime.UtcNow.AddSeconds(5);
            while (!stream.HasEnded && DateTime.UtcNow < until)
            {
                int before = received.Count;
                stream.Pump();
                Assert.LessOrEqual(received.Count - before, 16);
                if (before == received.Count) Thread.Sleep(1);
            }
            Assert.IsTrue(stream.HasEnded);
            CollectionAssert.AreEqual(ticks, received);
        }

        [Test]
        public async Task ACommandIsAnsweredAcceptedOrRefused()
        {
            var p11 = new FakeP11((r, body) => FakeP11.GrpcWeb(new Pb.SendCommandResponse { Status = Pb.CommandStatus.Accepted, AppliesAtTick = 4500 }));
            var http = new HttpClient(p11);
            var live = new P11Live(new P11Session(Server, new MemoryTokenStore(), http), http);
            var a = await live.SetMentality("m1", "t1", "c1", "{\"formation_id\":\"4-4-2\",\"players\":[{\"player_id\":\"p9\",\"slot\":9,\"role_id\":\"striker\"}]}", "attacking");
            Assert.AreEqual((true, 4500u), (a.Accepted, a.AppliesAtTick));
            Assert.AreEqual("/p11.live.v1.LiveMatchService/SendCommand", p11.Asked.Single().path);
        }
    
        [Test]
        public async Task AMatchsSidesAndTheirPeopleAreRead()
        {
            var p11 = new FakeP11((r, body) => r.RequestUri.AbsolutePath switch
            {
                "/api/v1/live/matches/m1" => FakeP11.Json(HttpStatusCode.OK,
                    "{\"match_id\":\"m1\",\"home_name\":\"Kam FC\",\"away_name\":\"Wolfden Town\",\"home_team_id\":\"t1\",\"home_country\":\"NL\",\"started_at\":\"2026-12-25T12:00:00Z\",\"state\":\"live\",\"tick\":10,\"grpc_web_service\":\"x\"}"),
                "/api/v1/teams/t1/players" => FakeP11.Json(HttpStatusCode.OK, "[{\"id\":\"p9\",\"first_name\":\"James\",\"last_name\":\"De Jong\"}]"),
                "/api/v1/teams/t1" => FakeP11.Json(HttpStatusCode.OK, "{\"id\":\"t1\",\"tactics\":{\"formation_id\":\"4-4-2\",\"set_pieces\":{\"captain_id\":\"p9\"}}}"),
                _ => FakeP11.Json(HttpStatusCode.NotFound, "{\"error\":{\"code\":\"not_found\",\"message\":\"no\"}}"),
            });
            var http = new HttpClient(p11);
            var info = new P11MatchInfo(new P11Session(Server, new MemoryTokenStore(), http), http);
            var m = await info.Info("m1");
            Assert.AreEqual(("Kam FC", "t1", "NL", "live"), (m.HomeName, m.HomeTeamId, m.HomeCountry, m.State));
            Assert.IsNull(m.AwayTeamId, "a Bot has no Team");
            Assert.AreEqual(new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc), m.StartedAt);
            var people = await info.People("t1");
            Assert.AreEqual(("James De Jong", "p9"), (people.Names["p9"], people.CaptainId));
            StringAssert.Contains("4-4-2", people.TacticsJson);
        }
    
        [Test]
        public void StaminaAndConditionAreReadFromStringsOfBillionths()
        {
            // (P11 ADR-0367): a frame carries them as strings of billionths; one stored before, as floats
            Assert.AreEqual(0.823f, Frames.Share("823000000", 0f), 1e-6f);
            Assert.AreEqual(1f, Frames.Share("1000000000", 0f), 1e-6f);
            Assert.AreEqual(0.6f, Frames.Share("", 0.6f), 1e-6f, "none carried: the old float");
        }
    }
}
