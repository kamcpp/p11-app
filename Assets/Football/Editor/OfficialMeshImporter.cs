using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using UnityEditor.AssetImporters;
using UnityEngine;

// Override only the three exported official meshes. Their editable files stay REF1.
[ScriptedImporter(2, new string[0], new[] { "bytes" })]
public sealed class OfficialMeshImporter : ScriptedImporter
{
    public override void OnImportAsset(AssetImportContext context)
    {
        byte[] source = File.ReadAllBytes(context.assetPath);
        if (context.selectedBuildTarget == UnityEditor.BuildTarget.StandaloneOSX) Pack(source);
        var asset = new TextAsset(source.AsSpan()) { name = Path.GetFileNameWithoutExtension(context.assetPath) };
        context.AddObjectToAsset("official", asset);
        context.SetMainObject(asset);
    }

    static void Pack(Span<byte> data)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(data) != 0x31464552)
            throw new InvalidDataException("Expected REF1 match official.");
        int count = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(4));
        int indices = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(8));
        if (count < 1 || indices < 3 || indices % 3 != 0 || data.Length != 28 + count*36L + indices*4L)
            throw new InvalidDataException("Invalid match official mesh.");

        data[3] = (byte)'2';
        MeshBytePlanes.Pack(data.Slice(28, count * 36), 36);
        var triangles = MemoryMarshal.Cast<byte, int>(data.Slice(28 + count * 36));
        for (int i = triangles.Length - 1; i > 0; i--)
            triangles[i] -= triangles[i - 1];
    }
}
