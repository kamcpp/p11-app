using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class FootballerVisual
{
    internal enum OfficialRole { Centre, Near, Far }
    static Material officialsKit;
    Transform officialGrip;

    // The exported models share the match leg solver but have their own
    // shoulder, wrist and neck stations. Keep the original motion seeds.
    internal void InitializeOfficial(OfficialRole role)
    {
        if (hips) return;
        bool centre = role == OfficialRole.Centre;
        SetupRig(centre ? 44 : role == OfficialRole.Near ? 42 : 43,
            role != OfficialRole.Far, false, 0, true, 0);
        string path = "Officials/" + role;
        var asset = Resources.Load<TextAsset>(path);
        if (!asset) throw new FileNotFoundException("Missing match official " + path);
        using var reader = new BinaryReader(new MemoryStream(asset.bytes, false));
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
        officialGrip = Joint(wrist, centre ? "Whistle loop" : "Assistant's flag",
            wrist.InverseTransformPoint(transform.TransformPoint(handle)));
        Transform[] bones = {
            hips, chest, neck, head,
            legs[0].upper, legs[0].lower, legs[0].end, legs[1].upper, legs[1].lower, legs[1].end,
            arms[0].upper, arms[0].lower, arms[0].end, arms[1].upper, arms[1].lower, wrist, officialGrip
        };
        var bind = new Matrix4x4[bones.Length];
        for (int i = 0; i < bones.Length; ++i)
            bind[i] = bones[i].worldToLocalMatrix * transform.localToWorldMatrix;
        geometry = ReadOfficial(reader, count, indices, bind, role);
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

    // Packed vertex layout from unity/Art/export_officials.py. Each part uses
    // at most two joints and two registered texture projections per vertex.
    static Mesh ReadOfficial(BinaryReader data, int count, int indices, Matrix4x4[] bind, OfficialRole role)
    {
        if (count < 1 || indices < 3 || indices%3 != 0 ||
            data.BaseStream.Length - data.BaseStream.Position != count*36L + indices*4L)
            throw new InvalidDataException("Invalid match official mesh " + role);
        var positions = new Vector3[count];
        var normals = new Vector3[count];
        var colors = new Color32[count];
        var uv = new Vector4[count];
        var controls = new Vector3[count];
        var weights = new BoneWeight[count];
        for (int i = 0; i < count; ++i)
        {
            positions[i] = new Vector3(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
            normals[i] = new Vector3(data.ReadSByte(), data.ReadSByte(), data.ReadSByte()).normalized;
            byte region = data.ReadByte();
            colors[i] = new Color32(data.ReadByte(), data.ReadByte(), data.ReadByte(), data.ReadByte());
            uv[i] = new Vector4(data.ReadUInt16(), data.ReadUInt16(), data.ReadUInt16(), data.ReadUInt16())/65535f;
            controls[i] = new Vector3(data.ReadByte()/255f, data.ReadByte()/255f, region);
            data.ReadUInt16(); // Reserved material channels
            int first = data.ReadByte(), second = data.ReadByte();
            float t = data.ReadByte()/255f;
            data.ReadByte();
            if (first >= bind.Length || second >= bind.Length) throw new InvalidDataException("Invalid official joint");
            weights[i] = new BoneWeight {
                boneIndex0 = t > .5f ? second : first, boneIndex1 = t > .5f ? first : second,
                weight0 = Mathf.Max(t, 1-t), weight1 = Mathf.Min(t, 1-t)
            };
        }
        var triangles = new int[indices];
        for (int i = 0; i < indices; ++i) triangles[i] = data.ReadInt32();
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
