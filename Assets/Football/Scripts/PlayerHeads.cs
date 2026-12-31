using System.IO;
using UnityEngine;

internal static class PlayerHeads
{
    internal enum Material { Skin, Hair, Eyes, Brows, SculptedHair }

    internal readonly struct Vertex
    {
        public readonly Vector3 position, normal, blink;
        public readonly Vector2 uv;
        public readonly Material material;

        public Vertex(BinaryReader reader,bool expressions)
        {
            position = ReadVector(reader);
            normal = ReadVector(reader);
            uv = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            material = (Material)reader.ReadByte();
            blink=expressions ? new Vector3(reader.ReadInt16(),reader.ReadInt16(),reader.ReadInt16())/32768f : Vector3.zero;
        }

        static Vector3 ReadVector(BinaryReader reader) =>
            new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }

    internal sealed class Head
    {
        public readonly Color32 skin;
        public readonly Vertex[] vertices;
        public readonly ushort[] triangles;
        public readonly bool hasBlink;
        public readonly float scalpHeight;

        public Head(BinaryReader reader,bool expressions)
        {
            hasBlink=expressions;
            skin = new Color32(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), 255);
            vertices = new Vertex[reader.ReadInt32()];
            triangles = new ushort[reader.ReadInt32()];
            for (int i = 0; i < vertices.Length; i++)
            {
                var vertex = vertices[i] = new Vertex(reader,expressions);
                if (vertex.material == Material.Skin) scalpHeight = Mathf.Max(scalpHeight, vertex.position.y);
            }
            for (int i = 0; i < triangles.Length; i++) triangles[i] = reader.ReadUInt16();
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
        if (!asset) return System.Array.Empty<Head>();
        // The decoded heads are cached. Release the original native blob as
        // soon as we have the managed copy (about 29 MiB for SquadHeads).
        var bytes = asset.bytes;
        if (Application.isPlaying) Resources.UnloadAsset(asset);
        using var reader = new BinaryReader(new MemoryStream(bytes, false));
        int version=reader.ReadInt32();
        if (version!=1 && version!=2) throw new InvalidDataException("Unsupported footballer head format.");
        var heads = new Head[reader.ReadInt32()];
        for (int i = 0; i < heads.Length; i++) heads[i] = new Head(reader,version==2);
        return heads;
    }
}
