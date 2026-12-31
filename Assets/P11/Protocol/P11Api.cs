// The interfaces as P11 answers them (ADR-0289): REST for signing in, the Watch list and the ads; gRPC-web for
// the live API. One P11 at a time, its address chosen on the sign-in page (ADR-0293).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Newtonsoft.Json.Linq;
using P11.Protocol.Transport;
using Pb = global::P11.Live.V1;

namespace P11.Protocol
{
    /// <summary>A P11's session: the tokens, signing in and out, a refused call's one renewal.</summary>
    public sealed class P11Session : ISessionApi, Rest.IRestAuth
    {
        readonly HttpClient http;
        readonly HttpClient rest;
        readonly ITokenStore store;
        readonly object storage = new object();
        int generation;
        volatile bool ended;
        CancellationTokenSource lifetime = new();
        internal CancellationToken Lifetime => lifetime.Token;

        // Stop local UI continuations. Already submitted server operations can still settle.
        public void EndInteraction() => lifetime.Cancel();
        Rest.P11Rest api;

        /// <summary>P11's REST API, generated from openapi/ (ADR-0300), its calls signed by this session.</summary>
        public Rest.P11Rest Api => api ??= new Rest.P11Rest(rest, Server, this);

        public string Server { get; }
        public string AccessToken { get; private set; }
        public Me Me { get; private set; }

        public P11Session(string server, ITokenStore store, HttpClient http = null)
        {
            Server = server.TrimEnd('/');
            this.store = store;
            this.http = http ?? Shared.Request;
            rest = http ?? Shared.Http;
        }

        string Url(string path) => Server + path;

        public async Task<Me> SignIn(string login, string password)
        {
            int current = Interlocked.Increment(ref generation);
            EndInteraction();
            lifetime = new CancellationTokenSource();
            ended = false;
            var t = await HttpJson.Send(http, HttpMethod.Post, Url("/api/v1/sessions"), null, new JObject { ["login"] = login, ["password"] = password });
            if (!await Keep(t, current)) throw new OperationCanceledException();
            return await LoadMe();
        }

        /// <summary>Whether the sign-in kept on the device is still good. Throws when the server could not say (not reached,
        /// or an error of its own): the sign-in stays kept, to be tried again (P11 todo 2.29).</summary>
        public async Task<bool> Restore()
        {
            if (await Stored() == null) return false;
            if (!await Refresh()) return false;
            try
            {
                await LoadMe();
                return true;
            }
            catch (ApiException e) when (Refused(e))
            {
                await Forget();
                return false;
            }
        }

        /// <summary>The refresh token kept on the device, read off the app's thread: the OS's secure store may ask
        /// the User for leave first, and the app must not hang meanwhile.</summary>
        Task<string> Stored() => Task.Run(() => { lock (storage) return ended ? null : store.Load(Server); });

        readonly object renewing = new object();
        Task<bool> renewal;

        /// <summary>Raised, on any thread, when a refused renewal has signed the User out (P11 todo 1.5.85): the app opens
        /// its sign-in page.</summary>
        public event Action SignedOut;

        /// <summary>The access token renewed: one renewal at a time, every call refused meanwhile waiting for it (P11 todo
        /// 1.5.85: a refresh token is single-use, and calls refused together each renewed with it, the second refused
        /// and the User signed out).</summary>
        public Task<bool> Refresh()
        {
            lock (renewing)
            {
                if (ended) return Task.FromResult(false);
                if (renewal == null || renewal.IsCompleted) renewal = Renew();
                return renewal;
            }
        }

        async Task<bool> Renew()
        {
            int current = Volatile.Read(ref generation);
            // Let callers in the same UI dispatch join the published task, even with a fast store.
            await Task.Yield();
            if (ended || current != Volatile.Read(ref generation)) return false;
            var refresh = await Stored().ConfigureAwait(false);
            if (refresh == null || ended || current != Volatile.Read(ref generation)) return false;
            try
            {
                try { return await Renew(refresh, current).ConfigureAwait(false); }
                catch (ApiException e) when (Refused(e))
                {
                    // a second P11 open on this device may just have renewed the same one: its new one then, once
                    await Task.Delay(400).ConfigureAwait(false);
                    var newer = await Stored().ConfigureAwait(false);
                    if (newer == null || newer == refresh) throw;
                    return await Renew(newer, current).ConfigureAwait(false);
                }
            }
            catch (ApiException e) when (Refused(e))
            {
                // a refused renewal signs out (as on the web), and says so
                if (ended || current != Volatile.Read(ref generation)) return false;
                ended = true;
                EndInteraction();
                await Forget().ConfigureAwait(false);
                SignedOut?.Invoke();
                return false;
            }
        }

        async Task<bool> Renew(string refresh, int current) => await Keep(await HttpJson.Send(http, HttpMethod.Post, Url("/api/v1/sessions/refresh"), null,
            new JObject { ["refresh_token"] = refresh }).ConfigureAwait(false), current).ConfigureAwait(false);

        public async Task SignOut()
        {
            EndInteraction();
            var token = AccessToken;
            ended = true;
            Interlocked.Increment(ref generation);
            var clear = Forget();
            try { await HttpJson.Send(http, HttpMethod.Delete, Url("/api/v1/sessions/current"), token); }
            catch (ApiException e) when (e.Status == 401 || e.Status == 404) { }
            // An unreachable server cannot be allowed to silently keep this device signed in.
            finally { await clear; }
        }

        /// <summary>A call, renewed once when its access token was refused (401).</summary>
        public async Task<T> Call<T>(Func<string, Task<T>> call)
        {
            int current = Volatile.Read(ref generation);
            var attempted = AccessToken;
            try { return await call(attempted); }
            catch (ApiException e) when (e.Status == (int)HttpStatusCode.Unauthorized)
            {
                if (ended || current != Volatile.Read(ref generation)) throw;
                // Another call may have completed renewal while this response was in flight.
                if (attempted == AccessToken && !await Refresh()) throw;
                var fresh = AccessToken;
                if (ended || current != Volatile.Read(ref generation) || string.IsNullOrEmpty(fresh)) throw;
                return await call(fresh);
            }
        }

        /// <summary>The server said no to who we are; its own errors (5xx, a deploy) and "too many" say nothing of that.</summary>
        static bool Refused(ApiException e) => e.Status >= 400 && e.Status < 500 && e.Status != 408 && e.Status != 429;

        async Task<Me> LoadMe()
        {
            int current = Volatile.Read(ref generation);
            var me = await HttpJson.Send(http, HttpMethod.Get, Url("/api/v1/me"), AccessToken);
            if (ended || current != Volatile.Read(ref generation)) throw new OperationCanceledException();
            Me = new Me { Id = (string)me["id"] ?? "", Username = (string)me["username"] ?? "" };
            return Me;
        }

        // Serialize store writes off the UI thread. A response from an earlier login cannot restore it.
        Task<bool> Keep(JToken tokens, int current)
        {
            var refresh = (string)tokens["refresh_token"];
            return Task.Run(() =>
            {
                lock (storage)
                {
                    if (ended || current != Volatile.Read(ref generation)) return false;
                    store.Save(Server, refresh);
                    if (ended || current != Volatile.Read(ref generation)) return false;
                    AccessToken = (string)tokens["access_token"];
                    return true;
                }
            });
        }

        Task Forget()
        {
            AccessToken = null;
            Me = null;
            return Task.Run(() =>
            {
                lock (storage)
                {
                    AccessToken = null;
                    Me = null;
                    store.Clear(Server);
                }
            });
        }
    }

    /// <summary>The Watch list from match-control (<c>GET /api/v1/watch</c>).</summary>
    public sealed class P11Watch : IWatchApi
    {
        readonly P11Session session;
        readonly HttpClient http;

        public P11Watch(P11Session session, HttpClient http = null)
        {
            this.session = session;
            this.http = http ?? Shared.Request;
        }

        public async Task<WatchList> List(string query, string kind, bool mine)
        {
            var q = "?mine=" + (mine ? "true" : "false");
            if (!string.IsNullOrEmpty(query)) q += "&q=" + Uri.EscapeDataString(query);
            if (!string.IsNullOrEmpty(kind)) q += "&kind=" + Uri.EscapeDataString(kind);
            var j = await session.Call(t => HttpJson.Send(http, HttpMethod.Get, session.Server + "/api/v1/watch" + q, t));
            return Read(j);
        }

        public static WatchList Read(JToken j)
        {
            var list = new WatchList();
            foreach (var i in j["live"] ?? new JArray()) list.Live.Add(Item(i));
            foreach (var i in j["past"] ?? new JArray()) list.Past.Add(Item(i));
            return list;
        }

        static WatchItem Item(JToken i) => new WatchItem
        {
            MatchId = (string)i["match_id"] ?? "",
            Kind = (string)i["kind"] ?? "",
            State = (string)i["state"] ?? "",
            HomeName = (string)i["home_name"] ?? "",
            AwayName = (string)i["away_name"] ?? "",
            HomeCountry = (string)i["home_country"],
            AwayCountry = (string)i["away_country"],
            HomeFlag = i["home_flag"] is JObject hf ? hf.ToString(Newtonsoft.Json.Formatting.None) : null,
            AwayFlag = i["away_flag"] is JObject af ? af.ToString(Newtonsoft.Json.Formatting.None) : null,
            HomeShirt = (string)i["home_kit"]?["shirt"],
            HomeTrim = (string)i["home_kit"]?["trim"],
            AwayShirt = (string)i["away_kit"]?["shirt"],
            AwayTrim = (string)i["away_kit"]?["trim"],
            HomeGoals = (int?)i["home_goals"],
            AwayGoals = (int?)i["away_goals"],
            KickoffAt = Time((string)i["kickoff_at"]) ?? DateTime.MinValue,
            FinishedAt = Time((string)i["finished_at"]),
            Tick = (uint?)i["tick"],
            Mine = (bool?)i["mine"] ?? false,
            TeamId = (string)i["team_id"],
        };

        static DateTime? Time(string s) =>
            s != null && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : (DateTime?)null;
    }

    /// <summary>A Match's sides (match-control) and their Teams' people (club-service).</summary>
    public sealed class P11MatchInfo : IMatchInfoApi
    {
        readonly P11Session session;
        readonly HttpClient http;

        public P11MatchInfo(P11Session session, HttpClient http = null)
        {
            this.session = session;
            this.http = http ?? Shared.Request;
        }

        public async Task<MatchInfo> Info(string matchId)
        {
            var j = await session.Call(t => HttpJson.Send(http, HttpMethod.Get, session.Server + "/api/v1/live/matches/" + Uri.EscapeDataString(matchId), t));
            return new MatchInfo
            {
                MatchId = (string)j["match_id"] ?? matchId,
                HomeName = (string)j["home_name"] ?? "",
                AwayName = (string)j["away_name"] ?? "",
                HomeTeamId = (string)j["home_team_id"],
                AwayTeamId = (string)j["away_team_id"],
                HomeCountry = (string)j["home_country"],
                AwayCountry = (string)j["away_country"],
                HomeFlag = j["home_flag"] is JObject hf ? hf.ToString(Newtonsoft.Json.Formatting.None) : null,
                AwayFlag = j["away_flag"] is JObject af ? af.ToString(Newtonsoft.Json.Formatting.None) : null,
                HomeShirt = (string)j["home_kit"]?["shirt"],
                HomeTrim = (string)j["home_kit"]?["trim"],
                AwayShirt = (string)j["away_kit"]?["shirt"],
                AwayTrim = (string)j["away_kit"]?["trim"],
                StartedAt = DateTime.TryParse((string)j["started_at"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at) ? at : DateTime.UtcNow,
                State = (string)j["state"] ?? "",
                HomeAbilities = AbilitiesOf(j["home_abilities"]),
                AwayAbilities = AbilitiesOf(j["away_abilities"]),
            };
        }

        /// <summary>A side's Players' Abilities by Player and Ability, each billionths read whole (P11 todo 1.5.58); one
        /// not read left out; empty for none.</summary>
        public static Dictionary<string, Dictionary<string, int>> AbilitiesOf(JToken side)
        {
            var by = new Dictionary<string, Dictionary<string, int>>();
            if (side is JObject players)
                foreach (var p in players)
                {
                    var held = new Dictionary<string, int>();
                    if (p.Value is JObject abilities)
                        foreach (var a in abilities)
                            if (Whole(a.Value) is int v)
                                held[a.Key] = v;
                    by[p.Key] = held;
                }
            return by;
        }

        public async Task<TeamPeople> People(string teamId)
        {
            var players = await session.Call(t => HttpJson.Send(http, HttpMethod.Get, session.Server + "/api/v1/teams/" + Uri.EscapeDataString(teamId) + "/players", t));
            var people = PeopleOf(players);
            var team = await session.Call(t => HttpJson.Send(http, HttpMethod.Get, session.Server + "/api/v1/teams/" + Uri.EscapeDataString(teamId), t));
            if (team["tactics"] is JObject tactics)
            {
                people.TacticsJson = tactics.ToString(Newtonsoft.Json.Formatting.None);
                var captain = (string)tactics["set_pieces"]?["captain_id"];
                people.CaptainId = string.IsNullOrEmpty(captain) ? null : captain;
            }
            return people;
        }

        /// <summary>A Team's Players' names and Abilities from its players' list (P11 todo 1.5.60): each Ability a
        /// string of billionths (ADR-0367: "67000000000" is 67), whole, rounded down; one not read is left out, never
        /// costing the names.</summary>
        public static TeamPeople PeopleOf(JToken players)
        {
            var people = new TeamPeople();
            foreach (var p in players as JArray ?? new JArray())
            {
                string id = (string)p["id"] ?? "";
                people.Names[id] = $"{(string)p["first_name"]} {(string)p["last_name"]}".Trim();
                // its Abilities, each `{value, points}` or a value (P11 ADR-0343's Ability Diagram)
                var abilities = new System.Collections.Generic.Dictionary<string, int>();
                if (p["abilities"] is JObject held)
                    foreach (var kv in held)
                        if (Whole(kv.Value is JObject o ? o["value"] : kv.Value) is int v)
                            abilities[kv.Key] = v;
                people.Abilities[id] = abilities;
            }
            return people;
        }

        /// <summary>A measure carried as a string of billionths, or a plain number, as a whole number (rounded down);
        /// null if it is neither.</summary>
        static int? Whole(JToken v)
        {
            if (v is JValue { Type: JTokenType.String } s &&
                long.TryParse(((string)s).Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n))
                return (int)Math.Floor(n / 1e9);
            if (v is JValue { Type: JTokenType.Integer or JTokenType.Float } d)
                return (int)Math.Floor((double)d);
            return null;
        }
    }

    /// <summary>The live API over gRPC-web (streaming-service), its frames mapped to the app's own.</summary>
    public sealed class P11Live : ILiveApi, ICommandApi
    {
        const string Service = "/p11.live.v1.LiveMatchService/";
        readonly P11Session session;
        readonly HttpClient http;

        public P11Live(P11Session session, HttpClient http = null)
        {
            this.session = session;
            this.http = http ?? Shared.Http;
        }

        public IMatchStream Watch(string matchId) =>
            Open("Watch", new Pb.WatchRequest { MatchId = matchId }, b => Pb.WatchResponse.Parser.ParseFrom(b).Frame);

        public IMatchStream WatchDelayed(string matchId) =>
            Open("WatchDelayed", new Pb.WatchDelayedRequest { MatchId = matchId }, b => Pb.WatchDelayedResponse.Parser.ParseFrom(b).Frame);

        public IMatchStream Replay(string matchId, uint fromTick, uint speed) =>
            Open("Replay", new Pb.ReplayRequest { MatchId = matchId, FromTick = fromTick, Speed = Math.Clamp(speed, 1u, 16u) }, b => Pb.ReplayResponse.Parser.ParseFrom(b).Frame);

        IMatchStream Open(string method, IMessage request, Func<byte[], Pb.WorldFrame> frameOf) =>
            new GrpcWebMatchStream(GrpcWebCall.Start(http, session.Server + Service + method, session.AccessToken, request.ToByteArray(),
                b => frameOf(b) is Pb.WorldFrame f ? Frames.From(f) : null));

        public Task<CommandAnswer> SetMentality(string matchId, string teamId, string commandId, string tacticsJson, string mentality)
        {
            var t = Tactics.FromJson(tacticsJson);
            t.MentalityId = mentality;
            return Send(new Pb.SendCommandRequest { MatchId = matchId, TeamId = teamId, CommandId = commandId, SetTactics = t });
        }

        public Task<CommandAnswer> Substitute(string matchId, string teamId, string commandId, string playerOff, string playerOn) =>
            Send(new Pb.SendCommandRequest
            {
                MatchId = matchId,
                TeamId = teamId,
                CommandId = commandId,
                Substitute = new Pb.Substitution { PlayerOffId = playerOff, PlayerOnId = playerOn },
            });

        public Task<CommandAnswer> SetPlayerText(string matchId, string teamId, string commandId, string playerId, string text, TextLasts lasts) =>
            Send(new Pb.SendCommandRequest
            {
                MatchId = matchId,
                TeamId = teamId,
                CommandId = commandId,
                SetPlayerText = new Pb.PlayerText { PlayerId = playerId, Text = text ?? "", Lasts = (Pb.TextLasts)(int)lasts },
            });

        async Task<CommandAnswer> Send(Pb.SendCommandRequest r)
        {
            var bytes = await session.Call(t => GrpcWeb.Unary(http, session.Server + Service + "SendCommand", t, r.ToByteArray()));
            var a = Pb.SendCommandResponse.Parser.ParseFrom(bytes);
            return new CommandAnswer { Accepted = a.Status == Pb.CommandStatus.Accepted, AppliesAtTick = a.AppliesAtTick, Reason = a.Reason };
        }
    }

    /// <summary>The stadium's ads from ad-service (<c>/stadium/ads/</c>).</summary>
    public sealed class P11Ads : IAdsApi
    {
        readonly string server;
        readonly HttpClient http;

        public P11Ads(string server, HttpClient http = null)
        {
            this.server = server.TrimEnd('/');
            this.http = http ?? Shared.Http;
        }

        public async Task<string> Catalog() => System.Text.Encoding.UTF8.GetString(await HttpJson.Bytes(http, server + "/stadium/ads/catalog.json", null));
        public async Task<string> Spots() => System.Text.Encoding.UTF8.GetString(await HttpJson.Bytes(http, server + "/stadium/ads/spots.json", null));
        public Task<byte[]> Creative(string name) => HttpJson.Bytes(http, server + "/stadium/ads/" + Uri.EscapeDataString(name), null);
    }

    /// <summary>A gRPC-web stream of frames, mapped to the app's own as they are handed out.</summary>
    sealed class GrpcWebMatchStream : IMatchStream
    {
        readonly GrpcWebCall call;

        public event Action<MatchFrame> Frame;
        public event Action<string> Ended;
        public bool HasEnded => call.Ended && !call.Waiting;

        /// <summary>The frames come decoded from the call's worker thread (none decoded on the app's).</summary>
        public GrpcWebMatchStream(GrpcWebCall call)
        {
            this.call = call;
            call.OnDecoded += f => Frame?.Invoke((MatchFrame)f);
            call.OnEnd += (status, message) => Ended?.Invoke(status == 0 ? null : (string.IsNullOrEmpty(message) ? $"gRPC status {status}" : message));
        }

        // Bound each burst even when messages are inexpensive to decode.
        public void Pump() => call.Pump(maxMessages: 16);
        public void Dispose() => call.Dispose();
    }

    /// <summary>The wire's tactics from a Team's tactics as the REST API gives them (JSON).</summary>
    static class Tactics
    {
        public static Pb.Tactics FromJson(string json)
        {
            var t = string.IsNullOrEmpty(json) ? new JObject() : JObject.Parse(json);
            var r = new Pb.Tactics
            {
                FormationId = (string)t["formation_id"] ?? "",
                MentalityId = (string)t["mentality_id"] ?? "",
                PressingId = (string)t["pressing_id"] ?? "",
                DefensiveLineId = (string)t["defensive_line_id"] ?? "",
                WidthId = (string)t["width_id"] ?? "",
                TempoId = (string)t["tempo_id"] ?? "",
                PassingId = (string)t["passing_id"] ?? "",
            };
            foreach (var p in t["players"] ?? new JArray())
            {
                r.Players.Add(new Pb.PlayerAssignment
                {
                    PlayerId = (string)p["player_id"] ?? "",
                    Slot = (uint?)p["slot"] ?? 0,
                    RoleId = (string)p["role_id"] ?? "",
                    InstructionId = (string)p["instruction_id"] ?? "",
                });
            }
            return r;
        }
    }

    /// <summary>Limit identity and watch lookups without imposing that limit on live streams or paid requests.</summary>
    static class Shared
    {
        public static readonly HttpClient Http = new HttpClient { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        public static readonly HttpClient Request = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
    }
}
