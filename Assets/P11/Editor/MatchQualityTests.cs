using NUnit.Framework;
using UnityEngine;

/// <summary>Which device draws the lighter picture (P11 todo 2.34): an older phone only.</summary>
public class MatchQualityTests
{
    [Test]
    public void OnlyAnOlderPhoneDrawsTheLighterPicture()
    {
        Assert.AreEqual(MatchQuality.Level.Light, MatchQuality.For(true, 3700), "an iPhone 12");
        Assert.AreEqual(MatchQuality.Level.Full, MatchQuality.For(true, 5500), "a phone of 6 GB");
        Assert.AreEqual(MatchQuality.Level.Full, MatchQuality.For(true, 11500), "an iPhone 17 Pro Max");
        Assert.AreEqual(MatchQuality.Level.Full, MatchQuality.For(false, 4000), "a computer, whatever its memory");
    }

    [Test]
    public void TheDevicesReadingsUnderMonitoring()
    {
        CollectionAssert.AreEqual(new[] { ("Frames a second", "58"), ("Slowest frame", "34 ms"), ("Memory left", "1,204 MB") },
            MatchMeter.Rows(58.2f, .034f, 1204, true));
        CollectionAssert.AreEqual(new[] { ("Frames a second", "–"), ("Slowest frame", "–"), ("Memory used", "–") },
            MatchMeter.Rows(0, 0, -1, false), "nothing read yet");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void SkinWarmupRestoresEveryWeightEvenWhenCancelled(bool cancel)
    {
        var root = new GameObject("Hidden player");
        var mesh = new Mesh { vertices = new[] { Vector3.zero } };
        try
        {
            var actor = root.AddComponent<FootballerVisual>();
            var skin = root.AddComponent<SkinnedMeshRenderer>();
            float[] original = { 0, 17, 100, 25 };
            for (int i = 0; i < original.Length; i++)
                mesh.AddBlendShapeFrame("Shape " + i, 100, new[] { Vector3.up }, null, null);
            skin.sharedMesh = mesh;
            for (int i = 0; i < original.Length; i++) skin.SetBlendShapeWeight(i, original[i]);

            var warmup = MatchDirector.WarmSkin(actor);
            Assert.IsTrue(warmup.MoveNext());
            Assert.IsInstanceOf<WaitForEndOfFrame>(warmup.Current);
            Assert.AreEqual(original[3], skin.GetBlendShapeWeight(3));
            if (cancel) ((System.IDisposable)warmup).Dispose();
            else Assert.IsFalse(warmup.MoveNext());
            for (int i = 0; i < original.Length; i++)
                Assert.AreEqual(original[i], skin.GetBlendShapeWeight(i));
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(mesh);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CrowdSharesOnlyEdgesWithIdenticalShadingAndMotion(bool background)
    {
        if (background && !BowlMesh.CanPackSupporters) Assert.Ignore("Packed vertices unavailable.");
        var root = new GameObject("Crowd test");
        try
        {
            var owner = root.AddComponent<BowlSightline>();
            var mesh = new BowlMesh(true);
            void Panel(int x, int color, Vector3 normal)
            {
                var a = Vector3.right * x;
                mesh.RoundQuad(a, a + Vector3.right, a + Vector3.right + Vector3.up,
                    a + Vector3.up, normal, normal, color);
            }
            mesh.SetMovement(0, 1, .5f);
            Panel(0, 32, Vector3.forward);
            Panel(1, 32, Vector3.forward);
            Panel(2, 33, Vector3.forward);
            Panel(3, 33, Vector3.back);
            mesh.SetMovement(0, 2, .5f);
            Panel(4, 33, Vector3.back);
            if (background) System.Threading.Tasks.Task.Run(mesh.PackSupporters).GetAwaiter().GetResult();
            var renderer = mesh.Finish(root.transform, "Panels", null, owner);
            var result = renderer.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(18, result.vertexCount, "Only the first pair shares vertices.");
            Assert.AreEqual(30, result.GetIndexCount(0), "All ten triangles remain.");
            if (BowlMesh.CanPackSupporters)
            {
                Assert.AreEqual(24, result.GetVertexBufferStride(0));
                Assert.AreEqual(new Vector3(5.3f, 2.1f, .3f), result.bounds.size);
            }
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void SprintRigKeepsTheAtlasSkeletonAndClipWithoutLoadingItsSkin()
    {
        var full = Resources.Load<GameObject>("Atlas/Number 8").GetComponent<AtlasMatchPlayer>();
        var rig = Resources.Load<GameObject>("Atlas/Sprint").GetComponent<AtlasMatchPlayer>();
        Assert.IsNotNull(full.body.sharedMesh);
        Assert.IsNull(rig.body.sharedMesh);
        Assert.IsEmpty(rig.body.sharedMaterials);
        Assert.IsNotNull(rig.mocapSprint);
        Assert.AreSame(full.mocapSprint, rig.mocapSprint);
        CollectionAssert.AreEqual(full.leftSole, rig.leftSole);
        CollectionAssert.AreEqual(full.rightSole, rig.rightSole);
        void Compare(Transform[] source, Transform[] copy)
        {
            Assert.AreEqual(source.Length, copy.Length);
            for (int i = 0; i < source.Length; i++)
            {
                var joint = source[i];
                var path = UnityEditor.AnimationUtility.CalculateTransformPath(joint, full.transform);
                Assert.AreEqual(path, UnityEditor.AnimationUtility.CalculateTransformPath(copy[i], rig.transform));
                Assert.AreEqual(joint.localPosition, copy[i].localPosition);
                Assert.AreEqual(joint.localRotation, copy[i].localRotation);
                Assert.AreEqual(joint.localScale, copy[i].localScale);
            }
        }
        Compare(full.body.bones, rig.body.bones);
        Compare(full.joints, rig.joints);
    }

    [Test]
    public void MatchKitUsesTheRegisteredPortraitAtlas()
    {
        var atlas = Resources.Load<Texture2D>("SquadPortraitUV");
        Assert.IsNotNull(atlas);
        Assert.IsNull(Resources.Load<Texture2D>("SquadFaceDetails"), "Legacy portraits belong outside Resources.");
        var kit = FootballerVisual.SharedKit();
        Assert.AreSame(atlas, kit.GetTexture("_SquadFaceDetails"));
        Assert.AreEqual(1f, kit.GetFloat("_SquadUvAtlas"));
    }

    [TestCase("Center")]
    [TestCase("Near")]
    [TestCase("Far")]
    public void RefereeMeshesRoundTripExactly(string role)
    {
        var asset = Resources.Load<TextAsset>("Officials/" + role);
        bool mac = UnityEditor.EditorUserBuildSettings.activeBuildTarget == UnityEditor.BuildTarget.StandaloneOSX;
        Assert.AreEqual((byte)(mac ? '2' : '1'), asset.GetData<byte>()[3]);
        byte[] source = System.IO.File.ReadAllBytes($"Assets/Football/Resources/Officials/{role}.bytes");
        Assert.IsTrue(System.MemoryExtensions.SequenceEqual<byte>(source, FootballerVisual.OfficialData(asset)));
    }

    [TestCase("SquadHeads")]
    [TestCase("PlayerHeads")]
    [TestCase("SidelineHeads")]
    public void PackedPortraitsMatchEveryAuthoredVertexAndIndex(string resource)
    {
        // Compare with the unmodified export, independently of the importer.
        using var reader = new System.IO.BinaryReader(System.IO.File.OpenRead($"Assets/Football/Resources/{resource}.bytes"));
        if (resource == "SquadHeads")
        {
            bool mac = UnityEditor.EditorUserBuildSettings.activeBuildTarget == UnityEditor.BuildTarget.StandaloneOSX;
            Assert.AreEqual(mac ? 4 : 3, Resources.Load<TextAsset>(resource).GetData<byte>()[0]);
        }
        bool expressions = reader.ReadInt32() == 2;
        int count = reader.ReadInt32();
        Vector3 ReadVector() => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        for (int i = 0; i < count; i++)
        {
            // Select offsets away players by two when choosing a fallback face.
            var head = resource == "SquadHeads" ? PlayerHeads.SelectSquad(i)
                : resource == "SidelineHeads" ? PlayerHeads.SelectSideline(i) : PlayerHeads.Select(i - 2, false);
            Assert.AreEqual(expressions, head.hasBlink);
            Assert.AreEqual(new Color32(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), 255), head.skin);
            Assert.AreEqual(reader.ReadInt32(), head.vertices.Length);
            Assert.AreEqual(reader.ReadInt32(), head.triangles.Length);
            float scalp = 0;
            for (int j = 0; j < head.vertices.Length; j++)
            {
                var v = head.vertices[j];
                var position = ReadVector();
                var normal = ReadVector();
                var uv = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                var material = (PlayerHeads.Material)reader.ReadByte();
                var blink = expressions ? new Vector3(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()) / 32768f : Vector3.zero;
                if (material == PlayerHeads.Material.Skin) scalp = Mathf.Max(scalp, position.y);
                if (!v.position.Equals(position) || !v.normal.Equals(normal) || !v.uv.Equals(uv) ||
                    v.material != material || !v.blink.Equals(blink)) Assert.Fail($"Portrait {i} vertex {j} changed");
            }
            Assert.AreEqual(scalp, head.scalpHeight);
            for (int j = 0; j < head.triangles.Length; j++)
                if (reader.ReadUInt16() != head.triangles[j]) Assert.Fail($"Portrait {i} index {j} changed");
        }
        Assert.AreEqual(reader.BaseStream.Length, reader.BaseStream.Position);
    }
}
