using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

// Each stand shares a small color atlas. Fans, seats, and the roof therefore
// cost a handful of draw calls even from the full-pitch camera.
internal sealed class BowlMesh
{
    List<Vector3> positions = new List<Vector3>();
    List<Vector3> normals = new List<Vector3>();
    List<Vector2> uv = new List<Vector2>();
    readonly List<int> triangles = new List<int>();
    List<Vector2> movement;
    float hipHeight, phase, amplitude;
    bool hungFabric;
    Vector3 attachment, stretchAxis;
    Vector3 forearm, elbow;
    Vector2 handTravel;

    public BowlMesh(bool animated = false)
    {
        if (animated) movement = new List<Vector2>();
    }

    public void SetMovement(float floor, float seed, float intensity)
    {
        hipHeight = floor + .39f;
        // Normalized clock phase fits in the same 16-bit stream as the
        // body weight. The supporter shader converts it back to radians.
        phase = seed / 256f;
        amplitude = intensity;
    }

    public void SetFabric(Vector3 fixedEdge, Vector3 along, float span, float seed, float strength)
    {
        hungFabric = true;
        attachment = fixedEdge;
        stretchAxis = along.normalized / span;
        phase = seed;
        amplitude = strength;
    }

    public void SetClap(Vector3 joint, Vector3 wrist, Vector3 displacement)
    {
        elbow = joint;
        Vector3 arm = wrist-joint;
        forearm = arm / Mathf.Max(.001f,arm.sqrMagnitude);
        // Each garment samples the center of one point-filtered atlas texel.
        // Its unused subtexel coordinates carry two signed hand offsets.
        handTravel = new Vector2(displacement.x,displacement.z) / 8f;
    }

    public void ClearClap() { handTravel = Vector2.zero; }

    Vector2 GestureUV(Vector3 point) => handTravel * Mathf.Clamp01(Vector3.Dot(point-elbow,forearm));

    Vector2 Motion(Vector3 point)
    {
        float weight = hungFabric ? Vector3.Dot(point - attachment, stretchAxis) : (point.y - hipHeight) * 1.3f;
        return new Vector2(phase, Mathf.Clamp01(weight) * amplitude);
    }

    static Vector2 Swatch(int color) => new Vector2(((color & 15) + .5f) / 16f, ((color >> 4) + .5f) / 16f);

    // Snapshot Unity data once on the main thread before generating any bays.
    internal sealed class Fixture
    {
        public readonly Vector3[] points, normals;
        public readonly Vector2[] uv;
        public readonly int[] triangles;

        public Fixture(Mesh mesh, bool lens = false)
        {
            points = mesh.vertices;
            normals = mesh.normals;
            uv = lens ? mesh.uv : null;
            triangles = mesh.triangles;
        }
    }

    public void AppendFixture(Mesh mesh,Matrix4x4 matrix,int color,bool preserveLensUV=false) =>
        AppendFixture(new Fixture(mesh, preserveLensUV), matrix, color);

    public void AppendFixture(Fixture mesh,Matrix4x4 matrix,int color)
    {
        var points=mesh.points;
        var surfaceNormals=mesh.normals;
        var coordinates=mesh.uv;
        int start=positions.Count;
        var swatch=Swatch(color);
        for (int i=0; i<points.Length; i++)
        {
            positions.Add(matrix.MultiplyPoint3x4(points[i]));
            normals.Add(matrix.MultiplyVector(surfaceNormals[i]).normalized);
            uv.Add(coordinates==null ? swatch : swatch+(coordinates[i]-Vector2.one*.5f)*(.74f/16f));
        }
        foreach (int index in mesh.triangles) triangles.Add(start+index);
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, int color)
    {
        var p = Swatch(color);
        Face(a, b, c, d, outward, p, p, p, p);
    }

    public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
    {
        Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
        bool reverse = Vector3.Dot(normal, outward) < 0f;
        if (reverse) normal = -normal;
        AddFace(a,b,c,d,normal,normal,ua,ub,uc,ud,reverse);
    }

    // Adjacent faces of a supporter's sleeves, shirt or head often share an edge.
    // Preserve seams: the shader reads animation and gesture data from both UV sets.
    int lastB = -1, lastC = -1;

    bool Matches(int index, Vector3 point, Vector3 normal, Vector2 texcoord, Vector2 motion) =>
        index >= 0 && positions[index].Equals(point) && normals[index].Equals(normal) &&
        uv[index].Equals(texcoord) && (movement == null || movement[index].Equals(motion));

    int AddVertex(Vector3 point, Vector3 normal, Vector2 texcoord, Vector2 motion)
    {
        int index = positions.Count;
        positions.Add(point);
        normals.Add(normal);
        uv.Add(texcoord);
        movement?.Add(motion);
        return index;
    }

    void AddFace(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 left, Vector3 right,
                 Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, bool reverse)
    {
        if (handTravel.sqrMagnitude > 0)
        {
            ua += GestureUV(a); ub += GestureUV(b); uc += GestureUV(c); ud += GestureUV(d);
        }
        Vector2 ma = movement == null ? default : Motion(a);
        Vector2 md = movement == null ? default : Motion(d);
        int ia = Matches(lastB,a,left,ua,ma) ? lastB : AddVertex(a,left,ua,ma);
        int ib = AddVertex(b,right,ub,movement == null ? default : Motion(b));
        int ic = AddVertex(c,right,uc,movement == null ? default : Motion(c));
        int id = Matches(lastC,d,left,ud,md) ? lastC : AddVertex(d,left,ud,md);
        lastB = ib;
        lastC = ic;
        triangles.Add(ia); triangles.Add(reverse ? ic : ib); triangles.Add(reverse ? ib : ic);
        triangles.Add(ia); triangles.Add(reverse ? id : ic); triangles.Add(reverse ? ic : id);
    }

    public void RoundQuad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 left,Vector3 right,int color)
    {
        var p = Swatch(color);
        bool reverse = Vector3.Dot(Vector3.Cross(b-a,c-a).normalized,left+right) < 0f;
        AddFace(a,b,c,d,left.normalized,right.normalized,p,p,p,p,reverse);
    }

    public void RoundFace(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 left,Vector3 right,
                          int portrait,int skin,Vector2 lower,Vector2 upper)
    {
        // The original swatch coordinates also carry the front face's UVs.
        // Keeping the local UVs inside their cell keeps the crowd stream packed.
        int swatch=128+portrait*8+skin-64;
        var origin=new Vector2(swatch&15,swatch>>4);
        Vector2 UV(float x,float y) => (origin+new Vector2(.02f+.96f*x,.02f+.96f*y))/16f;
        bool reverse = Vector3.Dot(Vector3.Cross(b-a,c-a).normalized,left+right) < 0f;
        AddFace(a,b,c,d,left.normalized,right.normalized,UV(lower.x,lower.y),UV(upper.x,lower.y),
                UV(upper.x,upper.y),UV(lower.x,upper.y),reverse);
    }

    public void Beam(Vector3 a, Vector3 b, float radius, int color)
    {
        var axis = (b - a).normalized;
        var refAxis = Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up;
        var x = Vector3.Cross(axis, refAxis).normalized * radius;
        var z = Vector3.Cross(axis, x).normalized * radius;
        Quad(a - x - z, b - x - z, b + x - z, a + x - z, -z, color);
        Quad(a + x - z, b + x - z, b + x + z, a + x + z, x, color);
        Quad(a + x + z, b + x + z, b - x + z, a - x + z, z, color);
        Quad(a - x + z, b - x + z, b - x - z, a - x - z, -x, color);
    }

    public void Tube(Vector3 a, Vector3 b, float radius, int color)
    {
        var axis = (b - a).normalized;
        var along = Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up;
        var x = Vector3.Cross(axis, along).normalized * radius;
        var z = Vector3.Cross(axis, x).normalized * radius;
        Vector3 previous = x;
        for (int i = 1; i <= 8; i++)
        {
            float angle = i * Mathf.PI * .25f;
            Vector3 next = x * Mathf.Cos(angle) + z * Mathf.Sin(angle);
            Quad(a + previous,b + previous,b + next,a + next,previous+next,color);
            previous = next;
        }
    }

    // The crowd has millions of repeated clothing swatches and flat normals.
    // Keep full-precision world positions and upload the remaining attributes
    // in hardware-normalized formats: 24 bytes per vertex instead of 40.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct PackedSupporter
    {
        public Vector3 point;
        public sbyte nx, ny, nz, padding;
        public ushort u, v, phase, weight;
    }

    static readonly VertexAttributeDescriptor[] supporterLayout = {
        new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
        new VertexAttributeDescriptor(VertexAttribute.Normal,VertexAttributeFormat.SNorm8,4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.UNorm16,2),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord1,VertexAttributeFormat.UNorm16,2)
    };

    static ushort UNorm(float value) => (ushort)(Mathf.Clamp01(value)*65535f+.5f);

    public static bool CanPackSupporters =>
        SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.SNorm8,4) &&
        SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.UNorm16,2);

    PackedSupporter[] packed;
    Bounds packedBounds;

    // Called only on complete crowd chunks, after the main thread has
    // checked buffer format support. Release the staging lists as we go.
    public void PackSupporters()
    {
        if (positions.Count == 0) return;
        var vertices = new PackedSupporter[positions.Count];
        Vector3 min = positions[0], max = positions[0];
        for (int i=0; i<vertices.Length; i++)
        {
            Vector3 n = normals[i];
            Vector2 swatch = uv[i], motion = movement[i];
            min = Vector3.Min(min,positions[i]);
            max = Vector3.Max(max,positions[i]);
            vertices[i] = new PackedSupporter {
                point = positions[i],
                nx = (sbyte)Mathf.RoundToInt(n.x*127f), ny = (sbyte)Mathf.RoundToInt(n.y*127f),
                nz = (sbyte)Mathf.RoundToInt(n.z*127f), u = UNorm(swatch.x), v = UNorm(swatch.y),
                phase = UNorm(motion.x), weight = UNorm(motion.y)
            };
        }
        // Low-level vertex uploads require explicit bounds. Include the
        // GPU-driven rise and lateral gestures above the generated mesh.
        var bounds = new Bounds((min+max)*.5f,max-min);
        bounds.Expand(new Vector3(.3f,1.1f,.3f));
        packed = vertices;
        packedBounds = bounds;
        positions = normals = null;
        uv = movement = null;
    }

    Bounds? UploadVertices(Mesh mesh)
    {
        if (movement != null && !hungFabric && CanPackSupporters) PackSupporters();
        if (packed != null)
        {
            mesh.SetVertexBufferParams(packed.Length,supporterLayout);
            mesh.SetVertexBufferData(packed,0,0,packed.Length);
            packed = null;
            return packedBounds;
        }
        mesh.SetVertices(positions);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uv);
        if (movement != null) mesh.SetUVs(1, movement);
        return null;
    }

    public Renderer Finish(Transform parent, string name, Material material, BowlSightline owner)
    {
        int count = packed?.Length ?? positions.Count;
        if (count == 0) return null;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var mesh = new Mesh { name = name };
        if (count > 65535) mesh.indexFormat = IndexFormat.UInt32;
        var customBounds = UploadVertices(mesh);
        mesh.SetTriangles(triangles, 0, !customBounds.HasValue);
        if (customBounds.HasValue)
        {
            var submesh = mesh.GetSubMesh(0);
            submesh.bounds = customBounds.Value;
            mesh.SetSubMesh(0,submesh,MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds = customBounds.Value;
        }
        mesh.UploadMeshData(true);
        owner.Own(mesh);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return renderer;
    }
}
