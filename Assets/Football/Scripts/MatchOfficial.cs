using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class FootballerVisual
{
    internal enum OfficialRole { Center, Near, Far }
    static Material officialsKit;
    Transform officialGrip;

    // The exported models share the match leg solver but have their own
    // shoulder, wrist and neck stations. Keep the original motion seeds.
    internal void InitializeOfficial(OfficialRole role)
    {
        if (hips) return;
        bool center = role == OfficialRole.Center;
        SetupRig(center ? 44 : role == OfficialRole.Near ? 42 : 43,
            role != OfficialRole.Far, false, 0, true, 0);
        string path = "Officials/" + role;
        var asset = Resources.Load<TextAsset>(path);
        if (!asset) throw new FileNotFoundException("Missing match official " + path);
        byte[] meshData = OfficialData(asset);
        using var reader = new BinaryReader(new MemoryStream(meshData, false));
        if (reader.ReadUInt32() != 0x31464552) throw new InvalidDataException(path + " expected REF1");
        int count = reader.ReadInt32(), indices = reader.ReadInt32();
        scale = reader.ReadSingle();
        transform.localScale = Vector3.one * scale;
        var handle = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        neck = Joint(chest, "Neck", Vector3.up * .554f);
        head = Joint(neck, "Head", Vector3.up * .064f);
        upperArmLength = .229f;
        forearmLength = .285f;
        for (int i = 0; i < 2; i++)
        {
            int side = 2*i - 1;
            string label = i == 0 ? "L " : "R ";
            var leg = legs[i];
            leg.upper = Joint(hips, label+"hip", Vector3.right * (side*HipSpacing));
            leg.lower = Joint(leg.upper, label+"knee", Vector3.down*femur);
            leg.end = Joint(leg.lower, label+"ankle", Vector3.down*tibia);
            var arm = arms[i];
            arm.upper = Joint(chest, label+"shoulder", new Vector3(side*.181f, .473f, 0));
            arm.lower = Joint(arm.upper, label+"elbow", Vector3.down*upperArmLength);
            arm.end = Joint(arm.lower, label+"wrist", Vector3.down*forearmLength);
        }
        var wrist = arms[1].end;
        officialGrip = Joint(wrist, center ? "Whistle loop" : "Assistant's flag",
            wrist.InverseTransformPoint(transform.TransformPoint(handle)));
        Transform[] bones = {
            hips, chest, neck, head,
            legs[0].upper, legs[0].lower, legs[0].end, legs[1].upper, legs[1].lower, legs[1].end,
            arms[0].upper, arms[0].lower, arms[0].end, arms[1].upper, arms[1].lower, wrist, officialGrip
        };
        var bind = new Matrix4x4[bones.Length];
        for (int i = 0; i < bones.Length; ++i)
            bind[i] = bones[i].worldToLocalMatrix * transform.localToWorldMatrix;
        geometry = ReadOfficial(meshData.AsSpan(28), count, indices, bind, role);
        skinRenderer = gameObject.AddComponent<SkinnedMeshRenderer>();
        skinRenderer.sharedMesh = geometry;
        skinRenderer.bones = bones;
        skinRenderer.rootBone = hips;
        skinRenderer.quality = SkinQuality.Bone2;
        skinRenderer.localBounds = new Bounds(Vector3.zero, new Vector3(2.5f, 2.7f, 2.7f));
        if (!officialsKit)
        {
            officialsKit = new Material(Resources.Load<Shader>("OfficialKit")) { name = "Officials • match kit" };
            officialsKit.SetTexture("_LowerKit", Resources.Load<Texture2D>("SerranoLowerKit"));
        }
        var props = new MaterialPropertyBlock();
        props.SetTexture("_Head", Resources.Load<Texture2D>(path+"Head"));
        props.SetTexture("_Body", Resources.Load<Texture2D>(path+"Body"));
        skinRenderer.sharedMaterial = officialsKit;
        skinRenderer.SetPropertyBlock(props);
        // No player-specific blend channels in the Blender export.
        jerseyTrail = eyeBlink = bootFlex[0] = bootFlex[1] = -1;
    }

    // REF2 stores the same REF1 vertices in byte planes and consecutive index
    // deltas. Restore directly into the single buffer used by the mesh reader.
    internal static byte[] OfficialData(TextAsset asset)
    {
        var source = asset.GetData<byte>().AsReadOnlySpan();
        if (BinaryPrimitives.ReadUInt32LittleEndian(source) != 0x32464552) return asset.bytes;
        int count = BinaryPrimitives.ReadInt32LittleEndian(source.Slice(4));
        int indices = BinaryPrimitives.ReadInt32LittleEndian(source.Slice(8));
        if (count < 1 || indices < 3 || indices % 3 != 0 || source.Length != 28 + count*36L + indices*4L)
            throw new InvalidDataException("Invalid packed match official.");

        var data = new byte[source.Length];
        source.Slice(0, 28).CopyTo(data);
        data[3] = (byte)'1';
        MeshBytePlanes.Unpack(source.Slice(28, count * 36), data.AsSpan(28, count * 36), 36);
        int start = 28 + count * 36;
        var deltas = MemoryMarshal.Cast<byte, int>(source.Slice(start));
        var triangles = MemoryMarshal.Cast<byte, int>(data.AsSpan(start));
        int index = 0;
        for (int i = 0; i < indices; i++) triangles[i] = index += deltas[i];
        return data;
    }

    // Packed vertex layout from unity/Art/export_officials.py.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    readonly struct OfficialVertex
    {
        public readonly Vector3 position;
        public readonly sbyte nx, ny, nz;
        public readonly byte region;
        public readonly Color32 color;
        public readonly ushort u, v, s, t;
        public readonly byte controlX, controlY;
        readonly ushort reserved;
        public readonly byte first, second, weight;
        readonly byte padding;
    }

    static Mesh ReadOfficial(ReadOnlySpan<byte> data, int count, int indices, Matrix4x4[] bind, OfficialRole role)
    {
        if (count < 1 || indices < 3 || indices%3 != 0 || data.Length != count*36L + indices*4L)
            throw new InvalidDataException("Invalid match official mesh " + role);
        var vertices = MemoryMarshal.Cast<byte, OfficialVertex>(data.Slice(0, count * 36));
        var positions = new Vector3[count];
        var normals = new Vector3[count];
        var colors = new Color32[count];
        var uv = new Vector4[count];
        var controls = new Vector3[count];
        var weights = new BoneWeight[count];
        for (int i = 0; i < count; ++i)
        {
            ref readonly var vertex = ref vertices[i];
            positions[i] = vertex.position;
            normals[i] = new Vector3(vertex.nx, vertex.ny, vertex.nz).normalized;
            colors[i] = vertex.color;
            uv[i] = new Vector4(vertex.u, vertex.v, vertex.s, vertex.t)/65535f;
            controls[i] = new Vector3(vertex.controlX/255f, vertex.controlY/255f, vertex.region);
            int first = vertex.first, second = vertex.second;
            float t = vertex.weight/255f;
            if (first >= bind.Length || second >= bind.Length) throw new InvalidDataException("Invalid official joint");
            weights[i] = new BoneWeight {
                boneIndex0 = t > .5f ? second : first, boneIndex1 = t > .5f ? first : second,
                weight0 = Mathf.Max(t, 1-t), weight1 = Mathf.Min(t, 1-t)
            };
        }
        var triangles = MemoryMarshal.Cast<byte, int>(data.Slice(count * 36)).ToArray();
        var mesh = new Mesh {
            name = role + " referee • revised", indexFormat = IndexFormat.UInt32,
            vertices = positions, normals = normals, colors32 = colors,
            bindposes = bind, boneWeights = weights, triangles = triangles
        };
        mesh.SetUVs(0, uv);
        mesh.SetUVs(1, controls);
        return mesh;
    }

    internal void HangWhistle()
    {
        officialGrip.rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
    }
}
