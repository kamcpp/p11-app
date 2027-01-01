using System;

// Group matching bytes of consecutive vertices so the build's LZ4 compressor
// sees repeated runs. No quantization. One tile fits in the CPU data cache.
internal static class MeshBytePlanes
{
    const int Tile = 512;

#if UNITY_EDITOR
    internal static void Pack(Span<byte> bytes, int stride)
    {
        var tile = new byte[Tile * stride];
        while (!bytes.IsEmpty)
        {
            int length = Math.Min(tile.Length, bytes.Length);
            bytes.Slice(0, length).CopyTo(tile);
            int next = 0;
            for (int b = 0; b < stride; b++)
                for (int i = b; i < length; i += stride)
                    bytes[next++] = tile[i];
            bytes = bytes.Slice(length);
        }
    }
#endif

    internal static void Unpack(ReadOnlySpan<byte> source, Span<byte> output, int stride)
    {
        int next = 0;
        while (!output.IsEmpty)
        {
            int length = Math.Min(Tile * stride, output.Length);
            for (int b = 0; b < stride; b++)
                for (int i = b; i < length; i += stride)
                    output[i] = source[next++];
            output = output.Slice(length);
        }
    }
}
