using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Ambient occlusion beneath studs that are touching or just leaving the turf.</summary>
public sealed class BootContactShadows : MonoBehaviour
{
    FootballerVisual[] players;
    Vector3[] vertices;
    Color32[] density;
    Mesh contactMesh;
    Material contactMaterial;
    Camera matchCamera;
    Bounds pitchBounds;

    public void Initialize(Transform teamRoot, float length, float width)
    {
        if (!Build(teamRoot,length,width)) return;
        matchCamera = Camera.main;
        Camera.onPreCull += BeforeCamera;
    }

    internal void InitializeSeated(FootballerVisual[] bench)
    {
        // The boots stay planted in bench space, so bake these patches once.
        if (!Build(transform,8,6)) return;
        SetPlayers(bench);
        UpdatePatches();
    }

    bool Build(Transform teamRoot,float length,float width)
    {
        var shader = Resources.Load<Shader>("BootContact");
        if (shader == null || !shader.isSupported) return false;
        contactMesh = new Mesh { name = "Outsole contact patches" };
        contactMesh.MarkDynamic();
        pitchBounds = new Bounds(Vector3.zero,new Vector3(length+16,2,width+16));
        contactMaterial = new Material(shader) { name = "Outsole occlusion" };
        MatchPitch.ApplyMesh(teamRoot,"Contact underneath boots",contactMesh,contactMaterial,false);
        return true;
    }

    public void SetPlayers(FootballerVisual[] current)
    {
        players = current;
        vertices = null;
    }

    void BeforeCamera(Camera camera)
    {
        if (camera == matchCamera) UpdatePatches();
    }

    void UpdatePatches()
    {
        if (vertices == null)
        {
            if (players == null || players.Length == 0) return;
            contactMesh.Clear();
            int count = players.Length*2;
            vertices = new Vector3[count*4];
            density = new Color32[count*4];
            var uv = new Vector2[count*4];
            var triangles = new int[count*6];
            for (int foot=0; foot<count; foot++)
            {
                int v=foot*4, t=foot*6;
                uv[v]=new Vector2(-1,-1); uv[v+1]=new Vector2(-1,1);
                uv[v+2]=Vector2.one; uv[v+3]=new Vector2(1,-1);
                triangles[t]=v; triangles[t+1]=v+1; triangles[t+2]=v+2;
                triangles[t+3]=v; triangles[t+4]=v+2; triangles[t+5]=v+3;
            }
            contactMesh.vertices = vertices;
            contactMesh.uv = uv;
            contactMesh.SetTriangles(triangles,0,false);
            contactMesh.bounds = pitchBounds;
        }
        int index = 0;
        foreach (var player in players)
        {
            for (int foot=0; foot<2; foot++)
            {
                player.GetSolePoints(foot,out var heel,out var toe);
                heel = transform.InverseTransformPoint(heel);
                toe = transform.InverseTransformPoint(toe);
                float heelLift = Mathf.Max(0,heel.y);
                float toeLift = Mathf.Max(0,toe.y);
                var heelTint = Density(heelLift);
                var toeTint = Density(toeLift);
                heel.y = toe.y = .002f;
                var forward = (toe-heel).normalized;
                var wide = Vector3.Cross(Vector3.up,forward)*(.101f+Mathf.Min(.03f,(toeLift+heelLift)*.10f));
                heel -= forward*.055f;
                toe += forward*.052f;
                vertices[index] = heel-wide; density[index++] = heelTint;
                vertices[index] = toe-wide; density[index++] = toeTint;
                vertices[index] = toe+wide; density[index++] = toeTint;
                vertices[index] = heel+wide; density[index++] = heelTint;
            }
        }
        const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds;
        contactMesh.SetVertices(vertices,0,vertices.Length,flags);
        contactMesh.SetColors(density,0,density.Length,flags);
    }

    static Color32 Density(float lift)
    {
        byte opacity = (byte)(139f*Mathf.Exp(-lift*19f));
        return new Color32(0,0,0,opacity);
    }

    void OnDestroy()
    {
        Camera.onPreCull -= BeforeCamera;
        if (contactMesh != null) Destroy(contactMesh);
        if (contactMaterial != null) Destroy(contactMaterial);
    }
}
