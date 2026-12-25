// gRPC-web (kam, 2026-11-15: "gRPC-web both"): a request is one frame (a flag byte, a big-endian
// length, the message); a response is a stream of frames, data (flag 0x00) then the trailers
// (flag 0x80, "grpc-status: 0" and the like as text). lobbysvc speaks it behind nginx, as for the
// Match Viewer.
using System;
using System.Collections.Generic;
using System.Text;

namespace Vexus.Viewer.Net
{
    public static class GrpcWeb
    {
        public const string ContentType = "application/grpc-web+proto";

        public static byte[] Frame(byte[] message)
        {
            var b = new byte[5 + message.Length];
            b[0] = 0;
            b[1] = (byte)(message.Length >> 24);
            b[2] = (byte)(message.Length >> 16);
            b[3] = (byte)(message.Length >> 8);
            b[4] = (byte)message.Length;
            Buffer.BlockCopy(message, 0, b, 5, message.Length);
            return b;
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
            int status = 2; string message = "";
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
}
