// The viewer's HTTP side, through the same nginx as the Match Viewer (the base URL, default
// http://127.0.0.1:8080): sign-in at authsvc, the Matches, Instances, Actors and Teams at
// competsvc, the replay at a version; and the gRPC-web streams Watch and Metrics at lobbysvc.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using Vexus.Viewer.Protobuf;

namespace Vexus.Viewer.Net
{
    public sealed class VexusClient
    {
        public string BaseUrl;
        public string Token;

        public VexusClient(string baseUrl) { BaseUrl = baseUrl.TrimEnd('/'); }

        string Url(string service, string path) => $"{BaseUrl}/api/{service}{path}";

        /// <summary>Requests in flight for over 200 ms (the corner spinner shows while any is).</summary>
        public static int SlowRequests;

        IEnumerator Send(UnityWebRequest req, Action<JToken> ok, Action<string> fail)
        {
            req.SetRequestHeader("content-type", "application/json");
            if (!string.IsNullOrEmpty(Token)) req.SetRequestHeader("authorization", "Bearer " + Token);
            var t0 = Time.realtimeSinceStartup;
            var op = req.SendWebRequest();
            bool slow = false;
            while (!op.isDone)
            {
                if (!slow && Time.realtimeSinceStartup - t0 > 0.2f) { slow = true; SlowRequests++; }
                yield return null;
            }
            if (slow) SlowRequests--;
            // each request's time in the player's log (kam: "clicking sign in takes forever")
            Debug.Log($"[vexus] {req.method} {new Uri(req.url).PathAndQuery} {req.responseCode} {(Time.realtimeSinceStartup - t0) * 1000:F0} ms");
            if (req.result != UnityWebRequest.Result.Success)
            {
                var body = req.downloadHandler?.text;
                fail?.Invoke($"{req.method} {req.url}: {req.responseCode} {(string.IsNullOrEmpty(body) ? req.error : body)}");
            }
            else
            {
                var text = req.downloadHandler.text;
                ok?.Invoke(string.IsNullOrEmpty(text) ? JValue.CreateNull() : JToken.Parse(text));
            }
            req.Dispose();
        }

        /// <summary>A file's bytes (a recording), not JSON.</summary>
        public IEnumerator GetBytes(string service, string path, Action<byte[]> ok, Action<string> fail)
        {
            var req = UnityWebRequest.Get(Url(service, path));
            if (!string.IsNullOrEmpty(Token)) req.SetRequestHeader("authorization", "Bearer " + Token);
            var t0 = Time.realtimeSinceStartup;
            var op = req.SendWebRequest();
            while (!op.isDone) yield return null;
            Debug.Log($"[vexus] GET {new Uri(req.url).PathAndQuery} {req.responseCode} {(Time.realtimeSinceStartup - t0) * 1000:F0} ms, {req.downloadHandler?.data?.Length ?? 0} bytes");
            if (req.result != UnityWebRequest.Result.Success) fail?.Invoke($"GET {req.url}: {req.responseCode} {req.error}");
            else ok?.Invoke(req.downloadHandler.data);
            req.Dispose();
        }

        public IEnumerator Get(string service, string path, Action<JToken> ok, Action<string> fail) =>
            Send(UnityWebRequest.Get(Url(service, path)), ok, fail);

        public IEnumerator Post(string service, string path, object body, Action<JToken> ok, Action<string> fail)
        {
            var req = new UnityWebRequest(Url(service, path), "POST")
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JToken.FromObject(body ?? new object()).ToString())),
                downloadHandler = new DownloadHandlerBuffer(),
            };
            return Send(req, ok, fail);
        }

        /// <summary>authsvc's sign-in; the token kept for the rest.</summary>
        public IEnumerator Login(string who, string password, Action ok, Action<string> fail) =>
            Post("auth", "/login", new { who, password }, j => { Token = (string)j["token"]; ok?.Invoke(); }, fail);

        /// <summary>{id: name} from a competsvc list (`/actors`, `/teams`).</summary>
        public IEnumerator Names(string path, Action<Dictionary<string, string>> ok, Action<string> fail) =>
            Get("compet", path, j =>
            {
                var d = new Dictionary<string, string>();
                // the metadata's display name first (kam, 2026-11-16: the clubs' and the players' real names)
                foreach (var r in j as JArray ?? new JArray()) d[(string)r["id"]] = (string)r["metadata"]?["display_name"] ?? (string)r["name"];
                ok(d);
            }, fail);

        /// <summary>The World at `version` (null: the last), or a player's viewpoint.</summary>
        public IEnumerator Replay(string instanceId, long? version, string viewpoint, Action<long, JObject> ok, Action<string> fail)
        {
            var q = version.HasValue ? $"?at={version.Value}&viewpoint={viewpoint ?? "world"}" : "";
            return Get("compet", $"/instances/{instanceId}/replay{q}", j =>
            {
                var view = j["view"] as JObject;
                // the stats document beside the World, its viewers' layer read from it (BB151)
                if (view != null && j["stats"] is JObject st) view["stats"] = st;
                ok((long?)j["version"] ?? 0, view);
            }, fail);
        }

        public StreamCall Watch(string instanceId) =>
            StreamCall.Start(BaseUrl, "/vexus.actor.v1.ActorService/Watch", Token, new WatchRequest { InstanceId = instanceId }.Encode());

        public StreamCall Metrics(string instanceId) =>
            StreamCall.Start(BaseUrl, "/vexus.actor.v1.ActorService/Metrics", Token, new WatchRequest { InstanceId = instanceId }.Encode());
    }
}
