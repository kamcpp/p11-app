using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Fits the authored Atlas garments to an existing footballer rig.</summary>
internal sealed class AuthoredAtlasKit
{
    enum Garment { Jersey, Shorts, Socks }

    struct Point
    {
        public Vector3 position, normal;
        public Color32 color;
        public BoneWeight weight;
        public Vector2 uv0, uv1, uv2, uv3;
        public Garment garment;
        public bool sockBinding;
    }

    struct Patch
    {
        public Material material;
        public int[] triangles;
        public Garment garment;
    }

    readonly List<Point> points = new();
    readonly List<Patch> patches = new();
    readonly string[] sourceBones;
    readonly Dictionary<string, Vector3> sourceJoints = new();
    readonly Bounds[] extent = new Bounds[3];

    static readonly Vector3 facingFlip = new Vector3(-1, 1, -1);
    static readonly int SquadNumber = Shader.PropertyToID("_SquadNumber");
    static readonly int FrontSquadNumber = Shader.PropertyToID("_FrontSquadNumber");
    static readonly int Tint = Shader.PropertyToID("_Tint");
    static AuthoredAtlasKit kit;
    static bool searched;

    internal static AuthoredAtlasKit Shared
    {
        get
        {
            if (searched) return kit;
            searched = true;
            var prefab = Resources.Load<GameObject>("Atlas/Number 8");
            var actor = prefab ? prefab.GetComponent<AtlasMatchPlayer>() : null;
            if (!actor || !actor.body || !actor.body.sharedMesh) return null;
            try
            {
                var garments = new AuthoredAtlasKit(actor.body);
                if (garments.patches.Count == 5) kit = garments;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException)
            {
                Debug.LogWarning($"Cannot fit the authored Atlas kit: {error.Message}");
            }
            return kit;
        }
    }

    AuthoredAtlasKit(SkinnedMeshRenderer source)
    {
        Mesh surface = source.sharedMesh;
        Vector3[] positions = surface.vertices, normals = surface.normals;
        Color32[] colors = surface.colors32;
        BoneWeight[] weights = surface.boneWeights;
        var uv = new[] { surface.uv, surface.uv2, surface.uv3, surface.uv4 };
        var sourceMaterials = source.sharedMaterials;
        sourceBones = new string[source.bones.Length];
        Matrix4x4[] bind = surface.bindposes;
        for (int i = 0; i < sourceBones.Length; i++)
        {
            string name = source.bones[i].name;
            sourceBones[i] = name;
            sourceJoints[name] = Vector3.Scale(bind[i].inverse.MultiplyPoint3x4(Vector3.zero), facingFlip);
        }
        var remaps = new Dictionary<int,int>[] { new(), new(), new() };
        var begun = new bool[3];

        void Append(int[] triangleIndices, Garment garment, Material material, bool sockBinding = false)
        {
            if (triangleIndices.Length == 0) return;
            int group = (int)garment;
            var remap = remaps[group];
            var triangles = new int[triangleIndices.Length];
            for (int i = 0; i < triangles.Length; i++)
            {
                int index = triangleIndices[i];
                if (!remap.TryGetValue(index, out int vertex))
                {
                    vertex = points.Count;
                    remap.Add(index, vertex);
                    Vector3 p = Vector3.Scale(positions[index], facingFlip);
                    points.Add(new Point {
                        position = p, normal = Vector3.Scale(normals[index], facingFlip),
                        color = colors[index], weight = weights[index], garment = garment, sockBinding = sockBinding,
                        uv0 = uv[0][index], uv1 = uv[1][index], uv2 = uv[2][index], uv3 = uv[3][index]
                    });
                    if (begun[group]) extent[group].Encapsulate(p);
                    else { extent[group] = new Bounds(p, Vector3.zero); begun[group] = true; }
                }
                triangles[i] = vertex;
            }
            patches.Add(new Patch { material = material, triangles = triangles, garment = garment });
        }

        int plain = -1;
        for (int slot = 0; slot < sourceMaterials.Length; slot++)
        {
            var material = sourceMaterials[slot];
            if (!material.HasProperty("_Fabric") || material.GetFloat("_Fabric") < .5f)
            {
                plain = slot;
                continue;
            }
            Garment garment = material.name.Contains("shorts") ? Garment.Shorts :
                material.name.Contains("socks") ? Garment.Socks : Garment.Jersey;
            Append(surface.GetTriangles(slot, 0, true), garment, material);
        }

        if (plain >= 0)
        {
            var trim = Resources.Load<TextAsset>("Atlas/Atlas match kit trim");
            if (trim)
            {
                using var reader = new BinaryReader(new MemoryStream(trim.bytes));
                int version = reader.ReadInt32();
                int vertexCount = reader.ReadInt32();
                int jerseyCount = reader.ReadInt32(), sockCount = reader.ReadInt32();
                if (version != 1 || vertexCount != surface.vertexCount ||
                    jerseyCount < 0 || sockCount < 0 ||
                    ((long)jerseyCount+sockCount)*sizeof(int) != reader.BaseStream.Length-reader.BaseStream.Position)
                    throw new InvalidDataException("Atlas kit binding does not match the authored kit mesh.");
                int[] ReadTrim(int count)
                {
                    var indices = new int[count];
                    for (int i = 0; i < count; i++)
                    {
                        int index = reader.ReadInt32();
                        if ((uint)index >= (uint)vertexCount)
                            throw new InvalidDataException("Atlas kit binding contains an invalid triangle.");
                        indices[i] = index;
                    }
                    return indices;
                }
                Append(ReadTrim(jerseyCount), Garment.Jersey, sourceMaterials[plain]);
                Append(ReadTrim(sockCount), Garment.Socks, sourceMaterials[plain], sockBinding: true);
            }
        }
    }

    internal SkinnedMeshRenderer Fit(Transform root, Transform hips, Transform chest, Transform neck,
        SquadProfiles.Player profile, int shirt, out Vector3[] chestContact, bool shortsOnly = false)
    {
        var rig = new Dictionary<string,Transform>();
        foreach (var transform in root.GetComponentsInChildren<Transform>()) rig[transform.name] = transform;
        string Chain(string side, string name) => side + " " + name;
        Vector3[] TargetPoints(string joint) => new[] {
            root.InverseTransformPoint(rig[Chain("L",joint)].position),
            root.InverseTransformPoint(rig[Chain("R",joint)].position) };
        Vector3[] SourcePoints(string joint) => new[] { sourceJoints[joint+".L"], sourceJoints[joint+".R"] };
        var shoulders = TargetPoints("shoulder");
        var previousShoulders = SourcePoints("Upper arm");
        var elbows = TargetPoints("elbow");
        var previousElbows = SourcePoints("Forearm");
        var thighs = TargetPoints("hip");
        var previousThighs = SourcePoints("Thigh");
        var knees = TargetPoints("knee");
        var previousKnees = SourcePoints("Shin");
        var ankles = TargetPoints("ankle");
        var previousAnkles = SourcePoints("Boot");
        var armAxes = new[] { previousElbows[0]-previousShoulders[0], previousElbows[1]-previousShoulders[1] };
        var armTurns = new[] { Quaternion.FromToRotation(armAxes[0],elbows[0]-shoulders[0]),
            Quaternion.FromToRotation(armAxes[1],elbows[1]-shoulders[1]) };

        Vector3 oldPelvis = sourceJoints["Pelvis"];
        Vector3 pelvis = root.InverseTransformPoint(hips.position);
        float ease = .25f * profile.build;
        const float sockAnkleClearance = .006f;
        float oldJerseyHem = extent[(int)Garment.Jersey].min.y;
        float oldShortsHem = extent[(int)Garment.Shorts].min.y;
        var fit = profile.Fit;
        float hem = pelvis.y - (fit?.shirtHemDrop ?? .064f) * profile.torsoLength;
        Vector3 oldCollar = sourceJoints["Head"];

        float Blend(float low, float high, float position) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(low, high, position));

        float Depth(float position, float front, float back, float centre)
        {
            float offset = position - centre;
            return offset * Mathf.Lerp(back, front, Blend(-.018f, .018f, offset));
        }

        Vector3 Map(Vector3 point,Garment garment,bool sockBinding)
        {
            int side = point.x < 0 ? 0 : 1;
            if (garment == Garment.Jersey)
            {
                var shoulder = shoulders[side];
                var previousShoulder = previousShoulders[side];
                float height = Mathf.InverseLerp(oldJerseyHem, previousShoulder.y, point.y);
                float shoulderRise = Blend(.52f, .93f, height);
                float lowerPanel = 1f - Blend(.37f, .63f, height);
                float neckline = Blend(oldCollar.y - .065f, oldCollar.y + .025f, point.y) *
                    (1f - Blend(.081f, .141f, Mathf.Abs(point.x)));
                // Grade the trunk through the waist and chest. At the collar the
                // grade returns to the source opening, including its separate trim.
                float width = Mathf.Lerp(.87f + ease, .955f + ease, shoulderRise);
                width += .139f * lowerPanel * Mathf.Lerp(.54f, 1f, Blend(0f, .19f, height));
                if (fit != null)
                    width *= Mathf.Lerp(fit.waistScale,fit.chestScale,shoulderRise);
                width = Mathf.Lerp(width, fit==null ? 1f : profile.studio ? .975f : .86f, neckline);
                float front = Mathf.Lerp(.72f + ease, .87f + ease, shoulderRise) + .035f * lowerPanel;
                front = Mathf.Lerp(front, fit==null ? 1.025f : profile.studio ? 1f : .862f, neckline);
                float back = Mathf.Lerp(.87f + ease + .020f * lowerPanel, fit==null?1.025f:.93f, neckline);
                float vertical = hem + (point.y-oldJerseyHem)*(shoulder.y+.019f-hem)/(previousShoulder.y-oldJerseyHem);
                if (fit != null) vertical -= .009f*neckline;
                Vector3 trunk = new Vector3(point.x*width, vertical,
                    pelvis.z + Depth(point.z, front, back, oldPelvis.z));

                Vector3 oldArm = armAxes[side];
                float reach = Vector3.Dot(point-previousShoulder,oldArm)/oldArm.sqrMagnitude;
                Vector3 radial = armTurns[side] * (point - previousShoulder - oldArm * reach);
                float towardCuff = Blend(.15f, .60f, reach);
                // Take volume out of the sleeve cap, leaving room over the
                // upper arm at the shorter cuff. The binding follows this fit.
                radial.x = radial.x * Mathf.Lerp(.83f + ease, 1.095f + ease, towardCuff)
                    - Mathf.Sign(shoulder.x) * .004f * towardCuff;
                radial.z *= Mathf.Lerp(.78f + ease, .94f + ease, towardCuff);
                float sleeveLength=.84f;
                if (fit != null)
                {
                    sleeveLength*=fit.sleeveLength/.167f;
                    float easeAtCuff=Mathf.Lerp(fit.chestScale,Mathf.Sqrt(fit.armScale),towardCuff);
                    radial.x*=easeAtCuff;
                    radial.z*=easeAtCuff;
                }
                Vector3 sleeve = shoulder + (elbows[side] - shoulder) * (sleeveLength * reach) + radial;
                float outer = Blend(.143f, .204f, Mathf.Abs(point.x));
                float sleeveWeight = outer * Blend(-.24f, .16f, reach);
                return Vector3.Lerp(trunk,sleeve,sleeveWeight);
            }

            var oldKnee = previousKnees[side];
            var knee = knees[side];
            var ankle = ankles[side];
            if (garment == Garment.Socks)
            {
                var oldAnkle = previousAnkles[side];
                float progress = (point.y-oldAnkle.y)/(oldKnee.y-oldAnkle.y);
                var centre = Vector3.LerpUnclamped(ankle,knee,progress);
                var oldCentre = Vector3.LerpUnclamped(oldAnkle,oldKnee,progress);
                float calf = Blend(.52f, .85f, progress);
                float towardCuff = Blend(.63f, .90f, progress);
                Vector3 radial = point-oldCentre;
                radial.x *= .97f + ease + .04f * calf;
                radial.z = Depth(radial.z, 1.025f + ease, .87f + ease + .06f * calf, 0f);
                // Follow the upper calf, with the cuff riding higher at the
                // back and clearing the kneecap at the front. Grade the binding
                // with the knit so the club stripe follows the same slope.
                radial.x = radial.x * (1f - .035f * towardCuff) -
                    Mathf.Sign(knee.x) * .006f * towardCuff;
                radial.z += .011f * towardCuff;
                if (fit != null)
                {
                    radial.x*=Mathf.Lerp(1f,fit.calfScale,calf);
                    radial.z*=Mathf.Lerp(1f,Mathf.Sqrt(fit.calfScale),calf);
                    radial.y-= (fit.sockBelowKnee-.055f)*towardCuff;
                }
                if (sockBinding)
                {
                    // Leave clearance over the knit after compressing the stripe.
                    var outward = new Vector3(radial.x + Mathf.Sign(knee.x)*.005f, 0f, radial.z + .013f).normalized;
                    radial += outward * .002f;
                }
                radial.y += sockAnkleClearance + .015f * Blend(.51f, .72f, progress)
                    - .034f * Blend(.73f, .91f, progress)
                    - .234f * radial.z * Blend(.68f, .90f, progress);
                return centre+radial;
            }

            var oldThigh = previousThighs[side];
            var thigh = thighs[side];
            float lengthScale = profile.shortLength/(oldThigh.y-oldShortsHem);
            float level = (point.y-oldThigh.y)/(oldKnee.y-oldThigh.y);
            Vector3 oldLine = Vector3.LerpUnclamped(oldThigh,oldKnee,level);
            Vector3 line = Vector3.LerpUnclamped(thigh,knee,level*lengthScale);
            var around = point-oldLine;
            // The source legs are set wider apart at rest. Grade from the
            // midpoint to each thigh axis so the two inner hems stay separate.
            float distance = Mathf.Abs(point.x), sourceThighAxis = Mathf.Abs(oldLine.x);
            float innerHem = Mathf.Min(distance,sourceThighAxis)*Mathf.Abs(line.x)/sourceThighAxis;
            float outerHem = Mathf.Max(0f,distance-sourceThighAxis)*(.79f+ease);
            float taper = 1f - Blend(oldShortsHem + .010f, oldShortsHem + .070f, point.y);
            float legWidth = Mathf.Sign(point.x) * (innerHem + outerHem) - line.x;
            float hemCurve = .009f * taper * Blend(.024f, .071f, Mathf.Abs(legWidth));
            if (fit != null)
                legWidth *= Mathf.Lerp(1f,fit.thighScale,Blend(.018f,.090f,distance));
            Vector3 lower = new Vector3(line.x + legWidth * (1f - .081f * taper),
                thigh.y+(point.y-oldThigh.y)*lengthScale + hemCurve,
                line.z + Depth(around.z, .73f + ease - .029f * taper, .92f + ease - .059f * taper, 0f));
            float waistband = Blend(oldThigh.y - .077f, oldThigh.y + .035f, point.y);
            Vector3 upper = new Vector3(point.x*(Mathf.Lerp(.87f,.81f,waistband)+ease),
                pelvis.y+point.y-oldPelvis.y,
                pelvis.z + Depth(point.z, .70f + ease, Mathf.Lerp(.91f,.82f,waistband)+ease, oldPelvis.z));
            if (fit != null) upper.x*=fit.waistScale;
            float legBlend = 1f - Blend(oldThigh.y-.199f, oldThigh.y-.090f, point.y);
            Vector3 shorts = Vector3.Lerp(upper, lower, legBlend);
            // Shape the waistband inside the free shirt hem. Start the
            // taper below the overlap so there is no step on the outer hip.
            float covered = Blend(hem - .060f, hem + .010f, shorts.y);
            shorts.x *= 1f - (shortsOnly?.235f:.126f) * covered;
            float depth = shorts.z - pelvis.z;
            float frontOfWaist=Blend(-.013f, .013f, depth);
            float clearance=shortsOnly ? Mathf.Lerp(.24f,.42f,frontOfWaist) :
                Mathf.Lerp(.16f,.26f,frontOfWaist);
            shorts.z -= depth * clearance * covered;
            if (shortsOnly)
                shorts.y-=.012f*Blend(hem-.008f,hem+.047f,shorts.y);
            return shorts;
        }

        var targets = new List<Transform>();
        int Bone(Transform b)
        {
            int existing = targets.IndexOf(b);
            if (existing >= 0) return existing;
            targets.Add(b);
            return targets.Count-1;
        }

        Transform TargetBone(string name)
        {
            string side = name.Contains(".L") ? "L" : "R";
            if (name.StartsWith("Upper arm") || name.StartsWith("Jersey sleeve")) return rig[Chain(side,"shoulder")];
            if (name.StartsWith("Forearm")) return rig[Chain(side,"elbow")];
            if (name.StartsWith("Hand")) return rig[Chain(side,"wrist")];
            if (name.StartsWith("Thigh") || name.StartsWith("Shorts cuff")) return rig[Chain(side,"hip")];
            if (name.StartsWith("Shin")) return rig[Chain(side,"knee")];
            if (name.StartsWith("Boot")) return rig[Chain(side,"ankle")];
            if (name == "Head" || name == "Neck") return neck;
            if (name == "Chest" || name == "Waist" || name.StartsWith("Clavicle") || name.StartsWith("Jersey body")) return chest;
            return hips;
        }

        var remap = new int[sourceBones.Length];
        for (int i = 0; i < remap.Length; i++) remap[i] = Bone(TargetBone(sourceBones[i]));
        int hipBone = Bone(hips), chestBone = Bone(chest);
        int[] shoulderBones=profile.studio ? new[]{Bone(rig["L shoulder"]),Bone(rig["R shoulder"])} : null;
        var sourceIndices=new List<int>(points.Count);
        for (int i=0;i<points.Count;i++)
            if (!shortsOnly || points[i].garment==Garment.Shorts) sourceIndices.Add(i);
        var v = new Vector3[sourceIndices.Count];
        var n = new Vector3[sourceIndices.Count];
        var colors = new Color32[sourceIndices.Count];
        var skin = new BoneWeight[sourceIndices.Count];
        var uv = new Vector2[4][];
        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2[sourceIndices.Count];
        var contact = new List<Vector3>();
        var fittedIndex=new int[points.Count];

        for (int i = 0; i < sourceIndices.Count; i++)
        {
            int sourceIndex=sourceIndices[i];
            fittedIndex[sourceIndex]=i;
            var point = points[sourceIndex];
            v[i] = Map(point.position,point.garment,point.sockBinding);
            // Transport the authored normal with the local fit, retaining the
            // source folds, UV edges and independently modelled trim.
            Vector3 tangent = Vector3.Cross(Mathf.Abs(point.normal.y)>.8f ? Vector3.right : Vector3.up,point.normal).normalized*.0004f;
            Vector3 binormal = Vector3.Cross(point.normal,tangent).normalized*.0004f;
            Vector3 a = Map(point.position+tangent,point.garment,point.sockBinding)-Map(point.position-tangent,point.garment,point.sockBinding);
            Vector3 b = Map(point.position+binormal,point.garment,point.sockBinding)-Map(point.position-binormal,point.garment,point.sockBinding);
            Vector3 normal = Vector3.Cross(a,b);
            float magnitude = normal.magnitude;
            n[i] = magnitude>1e-10f ? normal/magnitude : point.normal;
            colors[i] = point.color;
            uv[0][i]=point.uv0; uv[1][i]=point.uv1; uv[2][i]=point.uv2; uv[3][i]=point.uv3;
            BoneWeight w = point.weight;
            w.boneIndex0=remap[w.boneIndex0]; w.boneIndex1=remap[w.boneIndex1];
            w.boneIndex2=remap[w.boneIndex2]; w.boneIndex3=remap[w.boneIndex3];
            // Follow the waistband with the lower panel at the overlap, then
            // distribute waist flex through the band above it.
            if (point.garment == Garment.Jersey && v[i].y < pelvis.y + .156f)
            {
                float waistFlex = Blend(pelvis.y + .054f, pelvis.y + .156f, v[i].y);
                w = waistFlex < .5f
                    ? new BoneWeight { boneIndex0 = hipBone, weight0 = 1f - waistFlex, boneIndex1 = chestBone, weight1 = waistFlex }
                    : new BoneWeight { boneIndex0 = chestBone, weight0 = waistFlex, boneIndex1 = hipBone, weight1 = 1f - waistFlex };
            }
            if (profile.studio && point.garment==Garment.Jersey)
            {
                // Ease sleeve rotation into the clavicle across the shoulder cap.
                int side=v[i].x<0 ? 0 : 1;
                Vector3 shoulder=shoulders[side];
                float across=Mathf.Abs(v[i].x)-Mathf.Abs(shoulder.x);
                float down=shoulder.y-v[i].y;
                if(across>-.055f && down<.128f)
                {
                    float arm=Blend(-.055f,.077f,across+.42f*down);
                    float influence=Blend(-.055f,-.02f,across)*(1-Blend(.038f,.128f,down));
                    int armBone=shoulderBones[side];
                    float prior=(w.boneIndex0==armBone?w.weight0:0)+(w.boneIndex1==armBone?w.weight1:0)+
                        (w.boneIndex2==armBone?w.weight2:0)+(w.boneIndex3==armBone?w.weight3:0);
                    arm=Mathf.Lerp(prior,arm,influence*.78f);
                    w=arm<.5f
                        ? new BoneWeight { boneIndex0=chestBone,weight0=1-arm,boneIndex1=armBone,weight1=arm }
                        : new BoneWeight { boneIndex0=armBone,weight0=arm,boneIndex1=chestBone,weight1=1-arm };
                }
            }
            skin[i] = w;

            if (point.garment == Garment.Jersey && w.weight0 > .995f && targets[w.boneIndex0] == chest &&
                v[i].y > pelvis.y+.12f && v[i].y < pelvis.y+.49f && v[i].z > .035f && (i&3)==0)
                contact.Add(chest.InverseTransformPoint(root.TransformPoint(v[i])));
        }

        var kitObject = new GameObject(shortsOnly?"Fitted match shorts":"Number 8 kit fitted to player");
        kitObject.transform.SetParent(root,false);
        var renderer = kitObject.AddComponent<SkinnedMeshRenderer>();
        var geometry = new Mesh { name = shortsOnly?"Fitted authored match shorts":"Fitted authored Atlas kit", indexFormat = IndexFormat.UInt32 };
        geometry.vertices=v; geometry.normals=n; geometry.colors32=colors;
        for (int i = 0; i < uv.Length; i++) geometry.SetUVs(i,uv[i]);
        geometry.boneWeights=skin;
        geometry.bindposes=targets.ConvertAll(b => b.worldToLocalMatrix*root.localToWorldMatrix).ToArray();
        var wardrobe=shortsOnly?patches.FindAll(p=>p.garment==Garment.Shorts):patches;
        geometry.subMeshCount=wardrobe.Count;
        for (int i = 0; i < wardrobe.Count; i++)
        {
            var triangles=wardrobe[i].triangles;
            if (shortsOnly) triangles=Array.ConvertAll(triangles,source=>fittedIndex[source]);
            geometry.SetTriangles(triangles,i,false);
        }
        geometry.RecalculateBounds();
        renderer.sharedMesh=geometry;
        renderer.sharedMaterials=wardrobe.ConvertAll(p => p.material).ToArray();
        renderer.bones=targets.ToArray();
        renderer.rootBone=hips;
        renderer.quality=SkinQuality.Bone4;
        // Unity culls a skin in its root-bone space. The fitted kit reaches
        // below the pelvis; a boot close-up still needs to see its socks.
        renderer.localBounds=new Bounds(fit==null?Vector3.up*.9f:Vector3.zero,
            new Vector3(2.4f,2.55f,2.1f));
        var properties = new MaterialPropertyBlock();
        if (shortsOnly)
        {
            // The club carries its own dye on a fitted use of the authored
            // woven shorts. Keep the fabric atlas and all stitched details.
            Vector4 dye=profile.club=="Atlas FC" ? new Vector4(.47f,.45f,.46f,1f) :
                new Vector4(.34f,.44f,.67f,1f);
            properties.SetVector(Tint,dye);
        }
        else
        {
            properties.SetFloat(SquadNumber,Mathf.Clamp(shirt,1,99));
            if (fit != null) properties.SetFloat(FrontSquadNumber,1f);
        }
        renderer.SetPropertyBlock(properties);
        chestContact=contact.ToArray();
        return renderer;
    }
}
