using System.Collections.Generic;
using System.IO;
using UnityEngine;

internal sealed class PlayerBody
{
    internal sealed class Part
    {
        public readonly Vector3[] points;
        public readonly Vector3[] channels;
        public readonly ushort[] triangles;
        List<(int from,int to)> boundaryEdges;

        public List<(int from,int to)> BoundaryEdges()
        {
            if (boundaryEdges != null) return boundaryEdges;
            var counts=new Dictionary<int,(int from,int to,int count)>();
            for (int i=0; i<triangles.Length; i+=3)
            for (int j=0; j<3; j++)
            {
                int from=triangles[i+j],to=triangles[i+(j+1)%3];
                int edge=(System.Math.Min(from,to)<<16) | System.Math.Max(from,to);
                if (counts.TryGetValue(edge,out var previous))
                    counts[edge]=(previous.from,previous.to,previous.count+1);
                else
                    counts.Add(edge,(from,to,1));
            }
            boundaryEdges=new List<(int from,int to)>();
            foreach (var edge in counts.Values)
                if (edge.count==1) boundaryEdges.Add((edge.from,edge.to));
            return boundaryEdges;
        }

        public Part(BinaryReader reader, bool shaped)
        {
            points = new Vector3[reader.ReadInt32()];
            triangles = new ushort[reader.ReadInt32()];
            channels = shaped ? new Vector3[points.Length] : null;
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = ReadVector(reader);
                if (shaped) channels[i] = ReadVector(reader);
            }
            for (int i = 0; i < triangles.Length; i++) triangles[i] = reader.ReadUInt16();
        }
    }

    public readonly Part arm, shorts;
    static PlayerBody shared;
    static Part nails;
    public static Part Nails
    {
        get
        {
            if (nails != null) return nails;
            var asset=Resources.Load<TextAsset>("PlayerNails");
            if (!asset) return null;
            using var reader=new BinaryReader(new MemoryStream(asset.bytes,false));
            nails=new Part(reader,false);
            return nails;
        }
    }

    PlayerBody(BinaryReader reader)
    {
        if (reader.ReadInt32() != 1) throw new InvalidDataException("Unsupported footballer body format.");
        arm = new Part(reader, false);
        shorts = new Part(reader, true);
    }

    public static PlayerBody Shared
    {
        get
        {
            if (shared != null) return shared;
            var asset = Resources.Load<TextAsset>("PlayerBody");
            if (!asset) return null;
            using var reader = new BinaryReader(new MemoryStream(asset.bytes, false));
            return shared = new PlayerBody(reader);
        }
    }

    static Vector3 ReadVector(BinaryReader reader) =>
        new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
}
