using System.IO;
using UnityEngine;

internal sealed class MatchBoot
{
    internal const int ChannelCount = 8;
    internal readonly Vector3[] positions;
    internal readonly byte[] channels;
    internal readonly ushort[] indices;
    internal readonly Vector3[] flexUpper, flexFittings;
    static MatchBoot shared;
    static bool loaded;

    MatchBoot(int vertexCount,int indexCount,int cageCount)
    {
        positions=new Vector3[vertexCount];
        channels=new byte[vertexCount];
        indices=new ushort[indexCount];
        if (cageCount>0)
        {
            flexUpper=new Vector3[cageCount];
            flexFittings=new Vector3[vertexCount];
        }
    }

    public static MatchBoot Shared
    {
        get
        {
            if (!loaded)
            {
                loaded=true;
                shared=Load();
            }
            return shared;
        }
    }

    static MatchBoot Load()
    {
        var asset=Resources.Load<TextAsset>("MatchMaterials/MatchBoot");
        if (!asset) return null;
        using var reader=new BinaryReader(new MemoryStream(asset.bytes,false));
        int version=reader.ReadInt32();
        if (version!=1 && version!=2) return null;
        int vertices=reader.ReadInt32(), indices=reader.ReadInt32();
        bool shaped=version==2;
        int cage=shaped ? reader.ReadInt32() : 0;
        if (shaped && cage!=AthleteAppearance.BootRows*AthleteAppearance.BootColumns) return null;
        if (vertices<3 || vertices>65535 || indices<3 || indices%3!=0 ||
            reader.BaseStream.Length!=(shaped?16L:12L)+vertices*(shaped?19L:13L)+indices*2L+cage*6L) return null;

        var model=new MatchBoot(vertices,indices,cage);
        for (int i=0; i<vertices; i++)
        {
            model.positions[i]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            model.channels[i]=reader.ReadByte();
            if (model.channels[i]>=ChannelCount) return null;
            if (shaped) model.flexFittings[i]=ReadFlex(reader);
        }
        for (int i=0; i<indices; i++)
        {
            model.indices[i]=reader.ReadUInt16();
            if (model.indices[i]>=vertices) return null;
        }
        for (int i=0; i<cage; i++) model.flexUpper[i]=ReadFlex(reader);
        return model;
    }

    static Vector3 ReadFlex(BinaryReader reader) => new Vector3(reader.ReadInt16(),reader.ReadInt16(),reader.ReadInt16())/32768f;
}
