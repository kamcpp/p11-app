// The protobuf wire format, the little the viewer needs (no Google.Protobuf DLL: the Watch and
// Metrics streams carry a handful of fields; kam, 2026-11-15, the Unity viewer).
using System;
using System.Collections.Generic;
using System.Text;

namespace Vexus.Viewer.Protobuf
{
    /// <summary>Reads one message's fields: (number, wire type) then the value.</summary>
    public sealed class WireReader
    {
        readonly byte[] buf;
        int at;
        readonly int end;

        public WireReader(byte[] b) : this(b, 0, b.Length) { }
        public WireReader(byte[] b, int offset, int length) { buf = b; at = offset; end = offset + length; }

        public bool More => at < end;
        /// <summary>The bytes left to read.</summary>
        public int Remaining => end - at;

        public ulong Varint()
        {
            ulong v = 0; int shift = 0;
            while (true)
            {
                if (at >= end) throw new FormatException("truncated varint");
                byte x = buf[at++];
                v |= (ulong)(x & 0x7f) << shift;
                if ((x & 0x80) == 0) return v;
                shift += 7;
                if (shift > 63) throw new FormatException("varint too long");
            }
        }

        /// <summary>The next field's number and wire type (0 varint, 1 64-bit, 2 bytes, 5 32-bit).</summary>
        public (int field, int wire) Tag()
        {
            ulong t = Varint();
            return ((int)(t >> 3), (int)(t & 7));
        }

        public byte[] Bytes()
        {
            int n = checked((int)Varint());
            if (at + n > end) throw new FormatException("truncated bytes");
            var r = new byte[n];
            Buffer.BlockCopy(buf, at, r, 0, n);
            at += n;
            return r;
        }

        public string String() => Encoding.UTF8.GetString(Bytes());

        public double Double()
        {
            if (at + 8 > end) throw new FormatException("truncated double");
            double d = BitConverter.ToDouble(buf, at);
            if (!BitConverter.IsLittleEndian) throw new NotSupportedException("big-endian host");
            at += 8;
            return d;
        }

        public void Skip(int wire)
        {
            switch (wire)
            {
                case 0: Varint(); break;
                case 1: at += 8; break;
                case 2: { int n = checked((int)Varint()); at += n; break; }
                case 5: at += 4; break;
                default: throw new FormatException($"wire type {wire}");
            }
            if (at > end) throw new FormatException("truncated field");
        }
    }

    /// <summary>Writes fields (the requests: an Instance id).</summary>
    public sealed class WireWriter
    {
        readonly List<byte> b = new List<byte>();
        public void Varint(ulong v) { while (v >= 0x80) { b.Add((byte)(v | 0x80)); v >>= 7; } b.Add((byte)v); }
        public void Tag(int field, int wire) => Varint((ulong)((field << 3) | wire));
        public void String(int field, string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            var x = Encoding.UTF8.GetBytes(s);
            Tag(field, 2); Varint((ulong)x.Length); b.AddRange(x);
        }
        public void Bytes(int field, byte[] x)
        {
            Tag(field, 2); Varint((ulong)x.Length); b.AddRange(x);
        }
        public void Number(int field, ulong v) { Tag(field, 0); Varint(v); }
        /// <summary>A whole message, length-delimited, as a stream of them holds it.</summary>
        public void Delimited(byte[] message) { Varint((ulong)message.Length); b.AddRange(message); }
        public byte[] ToArray() => b.ToArray();
    }
}
