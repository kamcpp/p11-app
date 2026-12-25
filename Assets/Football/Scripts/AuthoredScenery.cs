using System.IO;
using UnityEngine;

internal static class AuthoredScenery
{
    public static Mesh[] Load(string assetName, params string[] partNames)
    {
        var asset=Resources.Load<TextAsset>("MatchMaterials/"+assetName);
        if (!asset) return null;
        using var reader=new BinaryReader(new MemoryStream(asset.bytes,false));
        if (reader.ReadInt32()!=1 || reader.ReadInt32()!=partNames.Length) return null;
        var parts=new Mesh[partNames.Length];
        for (int i=0; i<parts.Length; i++) parts[i]=Read(reader,partNames[i]);
        return parts;
    }

    static Mesh Read(BinaryReader reader,string name)
    {
        int count=reader.ReadInt32(), indexCount=reader.ReadInt32();
        var vertices=new Vector3[count];
        var normals=new Vector3[count];
        var uv=new Vector2[count];
        var indices=new int[indexCount];
        Vector3 Vector() => new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
        for (int i=0; i<count; i++)
        {
            vertices[i]=Vector();
            normals[i]=Vector();
            uv[i]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
        }
        for (int i=0; i<indexCount; i++) indices[i]=reader.ReadUInt16();
        var mesh=new Mesh {name=name};
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0,uv);
        mesh.SetTriangles(indices,0);
        return mesh;
    }
}
