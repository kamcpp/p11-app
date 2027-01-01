using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using UnityEditor.AssetImporters;
using UnityEngine;

// Opt in on the large portrait library only. Keep the exported .bytes file
// untouched, and lay out its imported data for Unity's block compressor.
[ScriptedImporter(4, new string[0], new[] { "bytes" })]
public sealed class PortraitImporter : ScriptedImporter
{
    public override void OnImportAsset(AssetImportContext context)
    {
        byte[] source = File.ReadAllBytes(context.assetPath);
        var data = source.AsSpan();
        if (BinaryPrimitives.ReadInt32LittleEndian(data) != 2)
            throw new InvalidDataException("Expected version 2 player portraits.");
        // Preserve the earlier index-only encoding on targets without the parallel decoder.
        bool pack = context.selectedBuildTarget == UnityEditor.BuildTarget.StandaloneOSX;
        BinaryPrimitives.WriteInt32LittleEndian(data, pack ? 4 : 3);
        int heads = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(4));
        data = data.Slice(8);
        for (int i = 0; i < heads; i++)
        {
            int count = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(3));
            int indices = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(7));
            data = data.Slice(11);
            if (pack) MeshBytePlanes.Pack(data.Slice(0, checked(count * 39)), 39);
            // Adjacent triangle indices tend to differ by just a few vertices.
            data = data.Slice(checked(count * 39));
            var triangles = MemoryMarshal.Cast<byte, ushort>(data.Slice(0, checked(indices * 2)));
            for (int j = triangles.Length - 1; j > 0; j--)
                triangles[j] = unchecked((ushort)(triangles[j] - triangles[j - 1]));
            data = data.Slice(indices * 2);
        }
        if (!data.IsEmpty) throw new InvalidDataException("Trailing player portrait data.");
        var asset = new TextAsset(source.AsSpan()) { name = Path.GetFileNameWithoutExtension(context.assetPath) };
        context.AddObjectToAsset("portraits", asset);
        context.SetMainObject(asset);
    }
}
