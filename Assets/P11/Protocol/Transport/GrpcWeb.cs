// gRPC-web, as P11's edge passes it to streaming-service (ADR-0186): a request is one frame (a flag byte, a
// big-endian length, the message); a response is a stream of frames, data (flag 0x00) then the trailers
// (flag 0x80, "grpc-status: 0" and the like as text). The framing and the decoder are the earlier lab's.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace P11.Protocol.Transport
{
    public static class GrpcWeb
    {
        public const string ContentType = "application/grpc-web+proto";

        public static byte[] Frame(byte[] message)
        {
            var b = new byte[5 + message.Length];
            b[1] = (byte)(message.Length >> 24);
            b[2] = (byte)(message.Length >> 16);
            b[3] = (byte)(message.Length >> 8);
            b[4] = (byte)message.Length;
            Buffer.BlockCopy(message, 0, b, 5, message.Length);
            return b;
        }

        /// <summary>A unary call: the request sent, the answer's one message returned; a gRPC error thrown.</summary>
        public static async Task<byte[]> Unary(HttpClient http, string url, string token, byte[] request)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(Frame(request)) };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue(ContentType);
            req.Headers.Add("x-grpc-web", "1");
            if (!string.IsNullOrEmpty(token)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await http.SendAsync(req);
            if (resp.Headers.TryGetValues("grpc-status", out var st))
            {
                foreach (var v in st)
                {
                    if (int.TryParse(v, out var code) && code != 0)
                    {
                        var m = resp.Headers.TryGetValues("grpc-message", out var mm) ? string.Join(",", mm) : "";
                        throw new ApiException(code, "grpc", Uri.UnescapeDataString(m));
                    }
                }
            }
            if (!resp.IsSuccessStatusCode) throw new ApiException((int)resp.StatusCode, "http", $"HTTP {(int)resp.StatusCode}");
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            byte[] message = null;
            (int status, string text) end = (0, "");
            var dec = new GrpcWebDecoder();
            dec.OnMessage += m => message ??= m;
            dec.OnTrailers += (s, t) => end = (s, t);
            dec.Feed(bytes, bytes.Length);
            if (end.status != 0) throw new ApiException(end.status, "grpc", end.text);
            return message ?? throw new ApiException(13, "grpc", "no answer");
        }
    }

    /// <summary>Splits a response's bytes, as they arrive in any chunks, into messages and the trailers.</summary>
    public sealed class GrpcWebDecoder
    {
        readonly List<byte> pending = new List<byte>();

        /// <summary>A data frame's message.</summary>
        public event Action<byte[]> OnMessage;

        /// <summary>The trailers: the gRPC status and message.</summary>
        public event Action<int, string> OnTrailers;

        public void Feed(byte[] chunk, int count)
        {
            for (int i = 0; i < count; i++) pending.Add(chunk[i]);
            while (pending.Count >= 5)
            {
                int len = (pending[1] << 24) | (pending[2] << 16) | (pending[3] << 8) | pending[4];
                if (pending.Count < 5 + len) return;
                byte flag = pending[0];
                var body = pending.GetRange(5, len).ToArray();
                pending.RemoveRange(0, 5 + len);
                if ((flag & 0x80) == 0) OnMessage?.Invoke(body);
                else
                {
                    var (status, message) = ParseTrailers(Encoding.ASCII.GetString(body));
                    OnTrailers?.Invoke(status, message);
                }
            }
        }

        public static (int status, string message) ParseTrailers(string text)
        {
            int status = 2;
            string message = "";
            foreach (var line in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int c = line.IndexOf(':');
                if (c < 0) continue;
                var k = line.Substring(0, c).Trim().ToLowerInvariant();
                var v = line.Substring(c + 1).Trim();
                if (k == "grpc-status" && int.TryParse(v, out var s)) status = s;
                if (k == "grpc-message") message = Uri.UnescapeDataString(v);
            }
            return (status, message);
        }
    }

    /// <summary>
    /// One gRPC-web call over HTTP/1.1: a server stream, or a unary call (its one message). The messages and the
    /// end arrive on the transport's thread and are queued; <see cref="Pump"/> hands them out on the caller's.
    /// </summary>
    public sealed class GrpcWebCall : IDisposable
    {
        readonly ConcurrentQueue<Action> inbox = new ConcurrentQueue<Action>();
        readonly CancellationTokenSource cancel = new CancellationTokenSource();

        public event Action<byte[]> OnMessage;

        /// <summary>The call's end: its gRPC status (0 when fine) and message.</summary>
        public event Action<int, string> OnEnd;

        public bool Ended { get; private set; }

        public static GrpcWebCall Start(HttpClient http, string url, string token, byte[] request)
        {
            var c = new GrpcWebCall();
            var dec = new GrpcWebDecoder();
            dec.OnMessage += m => c.inbox.Enqueue(() => c.OnMessage?.Invoke(m));
            dec.OnTrailers += (s, msg) => c.inbox.Enqueue(() => c.Finish(s, msg));
            _ = c.Run(http, url, token, GrpcWeb.Frame(request), dec);
            return c;
        }

        async Task Run(HttpClient http, string url, string token, byte[] body, GrpcWebDecoder dec)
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
                using var stream = await resp.Content.ReadAsStreamAsync();
                var buf = new byte[16384];
                int n;
                while ((n = await stream.ReadAsync(buf, 0, buf.Length, cancel.Token)) > 0) dec.Feed(buf, n);
                inbox.Enqueue(() => Finish(0, "")); // the stream closed without trailers
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { inbox.Enqueue(() => Finish(14, e.Message)); }
        }

        void Finish(int status, string message)
        {
            if (Ended) return;
            Ended = true;
            OnEnd?.Invoke(status, message);
        }

        /// <summary>Hands out what arrived, on the caller's thread.</summary>
        public void Pump()
        {
            while (inbox.TryDequeue(out var a)) a();
        }

        public void Dispose() => cancel.Cancel();
    }
}
