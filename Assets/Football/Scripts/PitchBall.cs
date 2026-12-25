using System.Collections.Generic;
using System.IO;
using UnityEngine;

// A truncated icosahedron has 12 pentagons and 20 hexagons. Projecting panel
// subdivisions to the sphere keeps the silhouette round even at ground level.
internal static class PitchBall
{
    internal const float Radius = .11f;
    static readonly Color32[] PanelColors =
    {
        new Color32(248,248,242,255), new Color32(28,45,59,255),
        new Color32(104,112,113,255), new Color32(32,135,132,255),
        new Color32(225,159,64,255)
    };
    static readonly int[] Faces =
    {
        0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
        3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
    };

    public static Transform Build(Transform parent)
    {
        var obj = new GameObject("Match ball · 32 bonded panels");
        obj.transform.SetParent(parent,false);
        var shader = Resources.Load<Shader>("MatchBallLeather");
        var filter = obj.AddComponent<MeshFilter>();
        var renderer = obj.AddComponent<MeshRenderer>();
        if (shader && shader.isSupported)
        {
            var print = Resources.Load<Texture2D>("MatchMaterials/BallPrint");
            var leather = new Material(shader) { name = "Match ball · printed microfibre" };
            filter.sharedMesh = (print ? LoadBlenderMesh() : null) ?? MakeShell().FinishLeather();
            if (print) leather.SetTexture("_PanelPrint",print);
            var grain = Resources.Load<Texture2D>("MatchMaterials/SyntheticLeather");
            if (grain)
            {
                leather.SetTexture("_LeatherSurface",grain);
                leather.SetFloat("_LeatherBlend",1f);
            }
            renderer.sharedMaterial = leather;
        }
        else
        {
            filter.sharedMesh = MakeShell().Finish();
            var materials = new Material[PanelColors.Length];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = MatchPitch.Finish("Match ball panel " + i,PanelColors[i],i == 2 ? .23f : .40f,0);
            renderer.sharedMaterials = materials;
        }
        return obj.transform;
    }

    static Mesh LoadBlenderMesh()
    {
        var asset = Resources.Load<TextAsset>("MatchMaterials/MatchBall");
        if (!asset) return null;
        using var reader = new BinaryReader(new MemoryStream(asset.bytes,false));
        if (reader.ReadInt32() != 1) return null;
        int count = reader.ReadInt32(), indexCount = reader.ReadInt32();
        if (count < 3 || count > 65535 || indexCount < 3 || indexCount % 3 != 0 ||
            reader.BaseStream.Length != 12L + count * 44L + indexCount * 2L) return null;
        var positions = new Vector3[count];
        var normals = new Vector3[count];
        var coordinates = new Vector4[count];
        var colors = new Color32[count];
        Vector3 Vector() => new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
        for (int i=0; i<count; i++)
        {
            positions[i] = Vector();
            normals[i] = Vector();
            coordinates[i] = new Vector4(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            colors[i] = new Color32(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),reader.ReadByte());
        }
        var triangles = new int[indexCount];
        for (int i=0; i<indexCount; i++)
        {
            triangles[i] = reader.ReadUInt16();
            if (triangles[i] >= count) return null;
        }
        var mesh = new Mesh { name = "Blender bonded match ball" };
        mesh.SetVertices(positions);
        mesh.SetNormals(normals);
        mesh.SetColors(colors);
        mesh.SetUVs(0,coordinates);
        mesh.SetTriangles(triangles,0);
        return mesh;
    }

    static Shell MakeShell()
    {
        float g = (1+Mathf.Sqrt(5))*.5f;
        var axes = new[] { new Vector3(-1,g,0), new Vector3(1,g,0), new Vector3(-1,-g,0), new Vector3(1,-g,0),
            new Vector3(0,-1,g), new Vector3(0,1,g), new Vector3(0,-1,-g), new Vector3(0,1,-g),
            new Vector3(g,0,-1), new Vector3(g,0,1), new Vector3(-g,0,-1), new Vector3(-g,0,1) };
        var neighbours = new HashSet<int>[12];
        for (int i = 0; i < axes.Length; i++) neighbours[i] = new HashSet<int>();
        var shell = new Shell();
        Vector3 Cut(int a, int b) => (axes[a]*2+axes[b]).normalized;
        for (int i = 0; i < Faces.Length; i += 3)
        {
            int a = Faces[i], b = Faces[i+1], c = Faces[i+2];
            neighbours[a].Add(b); neighbours[a].Add(c);
            neighbours[b].Add(a); neighbours[b].Add(c);
            neighbours[c].Add(a); neighbours[c].Add(b);
            var corners = new[] {Cut(a,b),Cut(b,a),Cut(b,c),Cut(c,b),Cut(c,a),Cut(a,c)};
            shell.Panel(corners, false, i%12 == 0);
        }
        for (int i = 0; i < axes.Length; i++)
        {
            Vector3 pole = axes[i].normalized;
            Vector3 tangent = Vector3.Cross(pole,Vector3.up).normalized;
            Vector3 bitangent = Vector3.Cross(pole,tangent);
            var corners = new List<Vector3>();
            foreach (int neighbour in neighbours[i]) corners.Add(Cut(i,neighbour));
            corners.Sort((a,b) => Mathf.Atan2(Vector3.Dot(a,bitangent),Vector3.Dot(a,tangent))
                .CompareTo(Mathf.Atan2(Vector3.Dot(b,bitangent),Vector3.Dot(b,tangent))));
            shell.Panel(corners.ToArray(),true,true);
        }
        return shell;
    }

    sealed class Shell
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<int>[] tris = {new List<int>(),new List<int>(),new List<int>(),new List<int>(),new List<int>()};
        int Vertex(Vector3 direction, float radius, Vector3 bevel)
        {
            Vector3 n = direction.normalized;
            verts.Add(n*radius); normals.Add((n+bevel).normalized);
            return verts.Count-1;
        }
        void Tri(int mat, int a, int b, int c)
        {
            // Both polygon windings occur when truncating an icosahedron.
            if (Vector3.Dot(Vector3.Cross(verts[b]-verts[a],verts[c]-verts[a]),verts[a]) < 0)
                (b,c)=(c,b);
            tris[mat].Add(a); tris[mat].Add(b); tris[mat].Add(c);
        }
        public void Panel(Vector3[] polygon, bool pentagon, bool hasInk)
        {
            Vector3 center = Vector3.zero;
            foreach (Vector3 corner in polygon) center += corner;
            center.Normalize();
            var edge = new List<Vector3>();
            for (int side = 0; side < polygon.Length; side++)
                for (int j = 0; j < 6; j++)
                    edge.Add(Vector3.Lerp(polygon[side],polygon[(side+1)%polygon.Length],j/6f).normalized);
            int centerIndex = Vertex(center,Radius,Vector3.zero);
            int[] prev = null;
            float[] distances = { .28f,.49f,.62f,.79f,.958f,1f };
            for (int ring = 0; ring < distances.Length; ring++)
            {
                var curr = new int[edge.Count];
                for (int n = 0; n < edge.Count; n++)
                {
                    var d = Vector3.Lerp(center,edge[n],distances[ring]);
                    // The embossed perimeter rolls into its seam, creating a moving edge highlight.
                    var bevel = ring >= 4 ? Vector3.ProjectOnPlane(edge[n]-center,d.normalized).normalized : Vector3.zero;
                    curr[n] = Vertex(d,ring == 5 ? Radius-.00080f : Radius, bevel*(ring == 5 ? .28f : .065f));
                }
                for (int n = 0; n < edge.Count; n++)
                {
                    int next = (n+1)%edge.Count, panelMat = pentagon ? 1 : 0;
                    int side = n/6;
                    if (ring == 5) panelMat=2;
                    else if (hasInk)
                    {
                        // Offset, tapering arcs create an asymmetric cue as the ball rolls.
                        int step = n%6;
                        if (ring == 3 && (side == 0 || (side == 1 && step < 4))) panelMat=3;
                        if (ring == 2 && (side == 1 || (side == 2 && step < 3))) panelMat=pentagon ? 4 : 1;
                        if (!pentagon && ring == 1 && side == 2) panelMat=4;
                    }
                    if (ring == 0) Tri(panelMat,centerIndex,curr[n],curr[next]);
                    else
                    {
                        Tri(panelMat,prev[n],curr[n],curr[next]);
                        Tri(panelMat,prev[n],curr[next],prev[next]);
                    }
                }
                prev=curr;
            }
        }
        public Mesh Finish()
        {
            var mesh = new Mesh { name = "Spherical panelled ball", subMeshCount = tris.Length };
            mesh.SetVertices(verts); mesh.SetNormals(normals);
            for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i],i);
            return mesh;
        }

        public Mesh FinishLeather()
        {
            var positions = new List<Vector3>();
            var surfaceNormals = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            var remap = new int[verts.Count];
            for (int material = 0; material < tris.Length; material++)
            {
                System.Array.Fill(remap,-1);
                var tint = PanelColors[material];
                tint.a = (byte)(material == 2 ? 55 : material == 0 ? 105 : 90);
                foreach (int source in tris[material])
                {
                    if (remap[source] < 0)
                    {
                        remap[source] = positions.Count;
                        positions.Add(verts[source]);
                        surfaceNormals.Add(normals[source]);
                        colors.Add(tint);
                    }
                    triangles.Add(remap[source]);
                }
            }
            var mesh = new Mesh { name = "Spherical panelled leather" };
            mesh.SetVertices(positions);
            mesh.SetNormals(surfaceNormals);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles,0);
            return mesh;
        }
    }
}
