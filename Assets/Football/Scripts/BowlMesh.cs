using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

// Each stand shares a small colour atlas. Fans, seats, and the roof therefore
// cost a handful of draw calls even from the full-pitch camera.
internal sealed class BowlMesh
{
    readonly List<Vector3> positions = new List<Vector3>();
    readonly List<Vector3> normals = new List<Vector3>();
    readonly List<Vector2> uv = new List<Vector2>();
    readonly List<int> triangles = new List<int>();
    readonly List<Vector2> movement;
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
        // Each garment samples the centre of one point-filtered atlas texel.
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

    static Vector2 Swatch(int colour) => new Vector2(((colour & 15) + .5f) / 16f, ((colour >> 4) + .5f) / 16f);

    public void AppendFixture(Mesh mesh,Matrix4x4 matrix,int colour,bool preserveLensUV=false)
    {
        var points=mesh.vertices;
        var surfaceNormals=mesh.normals;
        var coordinates=preserveLensUV ? mesh.uv : null;
        int start=positions.Count;
        var swatch=Swatch(colour);
        for (int i=0; i<points.Length; i++)
        {
            positions.Add(matrix.MultiplyPoint3x4(points[i]));
            normals.Add(matrix.MultiplyVector(surfaceNormals[i]).normalized);
            uv.Add(coordinates==null ? swatch : swatch+(coordinates[i]-Vector2.one*.5f)*(.74f/16f));
        }
        foreach (int index in mesh.triangles) triangles.Add(start+index);
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, int colour)
    {
        var p = Swatch(colour);
        Face(a, b, c, d, outward, p, p, p, p);
    }

    public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
    {
        Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
        bool reverse = Vector3.Dot(normal, outward) < 0f;
        if (reverse) normal = -normal;
        int i = positions.Count;
        positions.Add(a); positions.Add(b); positions.Add(c); positions.Add(d);
        for (int k = 0; k < 4; k++) normals.Add(normal);
        if (handTravel.sqrMagnitude > 0)
        {
            ua += GestureUV(a); ub += GestureUV(b); uc += GestureUV(c); ud += GestureUV(d);
        }
        uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
        if (movement != null)
        {
            movement.Add(Motion(a)); movement.Add(Motion(b)); movement.Add(Motion(c)); movement.Add(Motion(d));
        }
        triangles.Add(i); triangles.Add(i + (reverse ? 2 : 1)); triangles.Add(i + (reverse ? 1 : 2));
        triangles.Add(i); triangles.Add(i + (reverse ? 3 : 2)); triangles.Add(i + (reverse ? 2 : 3));
    }

    // Contiguous sections of clothing and skin use the same endpoint normals
    // on neighbouring faces. Reuse the existing vertices and packed layout.
    public void RoundQuad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 left,Vector3 right,int colour)
    {
        int start=positions.Count;
        Quad(a,b,c,d,left+right,colour);
        normals[start]=normals[start+3]=left.normalized;
        normals[start+1]=normals[start+2]=right.normalized;
    }

    public void RoundFace(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 left,Vector3 right,
                          int portrait,int skin,Vector2 lower,Vector2 upper)
    {
        // The original swatch coordinates also carry the front face's UVs.
        // Keeping the local UVs inside their cell keeps the crowd stream packed.
        int swatch=128+portrait*8+skin-64;
        var origin=new Vector2(swatch&15,swatch>>4);
        Vector2 UV(float x,float y) => (origin+new Vector2(.02f+.96f*x,.02f+.96f*y))/16f;
        int start=positions.Count;
        Face(a,b,c,d,left+right,UV(lower.x,lower.y),UV(upper.x,lower.y),UV(upper.x,upper.y),UV(lower.x,upper.y));
        normals[start]=normals[start+3]=left.normalized;
        normals[start+1]=normals[start+2]=right.normalized;
    }

    public void Beam(Vector3 a, Vector3 b, float radius, int colour)
    {
        var axis = (b - a).normalized;
        var refAxis = Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up;
        var x = Vector3.Cross(axis, refAxis).normalized * radius;
        var z = Vector3.Cross(axis, x).normalized * radius;
        Quad(a - x - z, b - x - z, b + x - z, a + x - z, -z, colour);
        Quad(a + x - z, b + x - z, b + x + z, a + x + z, x, colour);
        Quad(a + x + z, b + x + z, b - x + z, a - x + z, z, colour);
        Quad(a - x + z, b - x + z, b - x - z, a - x - z, -x, colour);
    }

    public void Tube(Vector3 a, Vector3 b, float radius, int colour)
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
            Quad(a + previous,b + previous,b + next,a + next,previous+next,colour);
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

    Bounds? UploadVertices(Mesh mesh)
    {
        if (movement != null && !hungFabric &&
            SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.SNorm8,4) &&
            SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.UNorm16,2))
        {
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
            mesh.SetVertexBufferParams(vertices.Length,supporterLayout);
            mesh.SetVertexBufferData(vertices,0,0,vertices.Length);
            // Low-level vertex uploads require explicit bounds. Include the
            // GPU-driven rise and lateral gestures above the generated mesh.
            var bounds = new Bounds((min+max)*.5f,max-min);
            bounds.Expand(new Vector3(.3f,1.1f,.3f));
            return bounds;
        }
        mesh.SetVertices(positions);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uv);
        if (movement != null) mesh.SetUVs(1, movement);
        return null;
    }

    public Renderer Finish(Transform parent, string name, Material material, BowlSightline owner)
    {
        if (positions.Count == 0) return null;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var mesh = new Mesh { name = name };
        if (positions.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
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
