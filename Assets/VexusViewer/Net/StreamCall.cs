// A server-streaming gRPC-web call (Watch, Metrics): POST one frame, read the frames as they
// come. On WebGL the browser's fetch streams the body (Plugins/WebGL/GrpcWebFetch.jslib; Unity's
// own requests deliver it only at the end); elsewhere HttpClient over HTTP/1.1 reads it as it comes.
using System;
using System.Collections.Concurrent;
using System.Threading;
#if !UNITY_WEBGL || UNITY_EDITOR
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
#endif
using UnityEngine;

namespace Vexus.Viewer.Net
{
    /// <summary>
    /// One call. Messages and the end are queued from the transport's thread and handed out on
    /// Unity's main thread by <see cref="Pump"/> (called each frame).
    /// </summary>
    public sealed class StreamCall : IDisposable
    {
        readonly ConcurrentQueue<Action> inbox = new ConcurrentQueue<Action>();
        readonly CancellationTokenSource cancel = new CancellationTokenSource();
        public event Action<byte[]> OnMessage;
        public event Action<int, string> OnEnd;
        public bool Ended { get; private set; }
#pragma warning disable CS0414 // used on WebGL only
        int webglId = -1;
#pragma warning restore CS0414

        public static StreamCall Start(string baseUrl, string method, string token, byte[] request)
        {
            var c = new StreamCall();
            var dec = new GrpcWebDecoder();
            dec.OnMessage += m => c.inbox.Enqueue(() => c.OnMessage?.Invoke(m));
            dec.OnTrailers += (s, msg) => c.inbox.Enqueue(() => c.Finish(s, msg));
            var url = baseUrl.TrimEnd('/') + method;
#if UNITY_WEBGL && !UNITY_EDITOR
            c.webglId = WebGlFetch.Start(url, token, GrpcWeb.Frame(request), dec, (s, msg) => c.inbox.Enqueue(() => c.Finish(s, msg)));
#else
            _ = c.RunNative(url, token, GrpcWeb.Frame(request), dec);
#endif
            return c;
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        static readonly HttpClient http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        async Task RunNative(string url, string token, byte[] body, GrpcWebDecoder dec)
        {
            try
            {
                var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(body) };
                req.Content.Headers.ContentType = new MediaTypeHeaderValue(GrpcWeb.ContentType);
                req.Headers.Add("x-grpc-web", "1");
                if (!string.IsNullOrEmpty(token)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancel.Token);
                // a trailers-only answer (an error at once) comes in the headers
                if (resp.Headers.TryGetValues("grpc-status", out var st))
                {
                    foreach (var v in st)
                    {
                        if (int.TryParse(v, out var s) && s != 0)
                        {
                            var m = resp.Headers.TryGetValues("grpc-message", out var mm) ? string.Join(",", mm) : "";
                            inbox.Enqueue(() => Finish(s, Uri.UnescapeDataString(m)));
                            return;
                        }
                    }
                }
                if (!resp.IsSuccessStatusCode)
                {
                    inbox.Enqueue(() => Finish(14, $"HTTP {(int)resp.StatusCode}"));
                    return;
                }
                using var s2 = await resp.Content.ReadAsStreamAsync();
                var buf = new byte[16384];
                int n;
                while ((n = await s2.ReadAsync(buf, 0, buf.Length, cancel.Token)) > 0) dec.Feed(buf, n);
                inbox.Enqueue(() => Finish(0, "")); // the stream closed without trailers
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { inbox.Enqueue(() => Finish(14, e.Message)); }
        }
#endif

        void Finish(int status, string message)
        {
            if (Ended) return;
            Ended = true;
            OnEnd?.Invoke(status, message);
        }

        /// <summary>Deliver what arrived; call on the main thread.</summary>
        public void Pump()
        {
            while (inbox.TryDequeue(out var a)) a();
        }

        public void Dispose()
        {
            cancel.Cancel();
#if UNITY_WEBGL && !UNITY_EDITOR
            if (webglId >= 0) WebGlFetch.Abort(webglId);
#endif
        }
    }
}
