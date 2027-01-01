using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

internal static class PlayerHeads
{
    internal enum Material : byte { Skin, Hair, Eyes, Brows, SculptedHair }

    // Versions 2 through 4 store 8 floats, a material byte and three signed blink offsets.
    // Version 3 adds index deltas. Version 4 also groups vertex bytes in tiles.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal readonly struct Vertex
    {
        public readonly Vector3 position, normal;
        public readonly Vector2 uv;
        public readonly Material material;
        readonly short dx, dy, dz;
        public Vector3 blink => new Vector3(dx, dy, dz) / 32768f;
    }

    internal sealed class Head
    {
        public readonly Color32 skin;
        public readonly Vertex[] vertices;
        public readonly ushort[] triangles;
        public readonly bool hasBlink;
        public float scalpHeight { get; private set; }

        public Head(ReadOnlySpan<byte> data, int version)
        {
            hasBlink = version >= 2;
            skin = new Color32(data[0], data[1], data[2], 255);
            int count = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(3));
            int indices = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(7));
            if (count < 0 || indices < 0 || 11L + count * (hasBlink ? 39L : 33L) + indices * 2L > data.Length)
                throw new InvalidDataException("Invalid portrait mesh size.");
            vertices = new Vertex[count];
            triangles = new ushort[indices];
        }

        public int PayloadSize => checked(vertices.Length * (hasBlink ? 39 : 33) + triangles.Length * 2);

        public void Decode(ReadOnlySpan<byte> data, int version)
        {
            int stride = hasBlink ? 39 : 33;
            var packed = data.Slice(0, checked(vertices.Length * stride));
            var output = MemoryMarshal.AsBytes(vertices.AsSpan());
            if (version == 4) MeshBytePlanes.Unpack(packed, output, stride);
            else if (hasBlink) packed.CopyTo(output);
            else
            {
                // Older sideline faces omit the blink offsets. Leave those bytes zero.
                for (int i = 0; i < vertices.Length; i++)
                    packed.Slice(i * stride, stride).CopyTo(output.Slice(i * 39, stride));
            }
            data.Slice(packed.Length, triangles.Length * 2).CopyTo(MemoryMarshal.AsBytes(triangles.AsSpan()));
            if (version >= 3)
                for (int j = 1; j < triangles.Length; j++)
                    triangles[j] = unchecked((ushort)(triangles[j] + triangles[j - 1]));
            float highest = 0;
            for (int i = 0; i < vertices.Length; i++)
                if (vertices[i].material == Material.Skin && vertices[i].position.y > highest)
                    highest = vertices[i].position.y;
            scalpHeight = highest;
        }
    }

    static Head[] roster, sideline, squad;

    internal static void ClearCache() => roster = sideline = squad = null;

    public static Head SelectSquad(int index)
    {
        squad ??= Load("SquadHeads");
        return index >= 0 && index < squad.Length ? squad[index] : null;
    }

    public static Head Select(int index, bool home)
    {
        roster ??= Load("PlayerHeads");
        return roster.Length == 0 ? null : roster[Mathf.Abs(index + (home ? 3 : 2)) % roster.Length];
    }

    public static Head SelectSideline(int index)
    {
        sideline ??= Load("SidelineHeads");
        return sideline.Length == 0 ? null : sideline[index % sideline.Length];
    }

    static Head[] Load(string resource)
    {
        var asset = Resources.Load<TextAsset>(resource);
        if (!asset) return Array.Empty<Head>();
        try
        {
            // Borrow the native bytes only during decoding, avoiding a second 29 MiB buffer.
            var bytes = asset.GetData<byte>();
            var data = bytes.AsReadOnlySpan();
            int version = BinaryPrimitives.ReadInt32LittleEndian(data);
            if (version < 1 || version > 4) throw new InvalidDataException("Unsupported footballer head format.");
            int count = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(4));
            if (count < 0 || count > (data.Length - 8) / 11)
                throw new InvalidDataException("Invalid portrait count.");
            var heads = new Head[count];
            // Allocate once on the main thread. Each worker fills a different
            // head, and all finish before we return the native data to Unity.
            var offsets = new int[heads.Length];
            int offset = 8;
            for (int i = 0; i < heads.Length; i++)
            {
                heads[i] = new Head(data.Slice(offset), version);
                offsets[i] = offset + 11;
                offset = checked(offsets[i] + heads[i].PayloadSize);
            }
            if (offset != data.Length) throw new InvalidDataException("Incorrect portrait data length.");
#if UNITY_STANDALONE || UNITY_EDITOR
            if (version == 4)
            {
                System.Threading.Tasks.Parallel.For(0, heads.Length, i =>
                    heads[i].Decode(bytes.AsReadOnlySpan().Slice(offsets[i]), version));
                return heads;
            }
#endif
            for (int i = 0; i < heads.Length; i++) heads[i].Decode(data.Slice(offsets[i]), version);
            return heads;
        }
        finally
        {
            if (Application.isPlaying) Resources.UnloadAsset(asset);
        }
    }
}
