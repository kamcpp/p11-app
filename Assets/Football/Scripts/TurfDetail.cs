using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Short blades over the meter-scale pitch surface for low cameras.</summary>
public sealed class TurfDetail : MonoBehaviour
{
    const int TileCount = 7;
    const float TileSize = 4;
    const float DrawRadius = 11.7f;
    const float FineRadius = 6.2f;
    const int SparseCrowns = 580;
    readonly MeshFilter[] tiles = new MeshFilter[TileCount*TileCount];
    Transform carpet;
    Mesh sparseBlades, fineBlades;
    Camera matchCamera;
    Material turf;
    Vector2Int cell = new Vector2Int(int.MinValue,int.MinValue);

    public void Initialize(Material grass)
    {
        matchCamera = Camera.main;
        turf = grass;
        carpet = new GameObject("Pitch-level grass").transform;
        carpet.SetParent(transform,false);
        sparseBlades = CreateTile(SparseCrowns);
        fineBlades = CreateTile(2050);
        grass.enableInstancing = true;
        for (int z = 0; z < TileCount; z++)
            for (int x = 0; x < TileCount; x++)
            {
                var tile = new GameObject("Turf tile");
                tile.transform.SetParent(carpet,false);
                tile.transform.localPosition = new Vector3(x-TileCount/2,0,z-TileCount/2)*TileSize;
                var filter=tile.AddComponent<MeshFilter>();
                filter.sharedMesh=sparseBlades;
                tiles[z*TileCount+x]=filter;
                var renderer = tile.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = grass;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
        carpet.gameObject.SetActive(false);
        Camera.onPreCull += Place;
    }

    void Place(Camera cam)
    {
        if (cam != matchCamera) return;
        var eye = cam.transform.position;
        bool low = eye.y < 8;
        if (low != carpet.gameObject.activeSelf) carpet.gameObject.SetActive(low);
        if (!low) return;
        var groundLook = Vector3.ProjectOnPlane(cam.transform.forward,Vector3.up).normalized;
        var centre = eye+groundLook*4f;
        turf.SetVector("_TurfDetailOrigin",new Vector4(centre.x,centre.z,0,0));
        var next = new Vector2Int(Mathf.RoundToInt(centre.x/TileSize),Mathf.RoundToInt(centre.z/TileSize));
        if (next != cell)
        {
            cell = next;
            carpet.localPosition = new Vector3(next.x*TileSize,0,next.y*TileSize);
        }
        // Skip meshes whose bounds cannot contain a visible leaf at this camera
        // position. The vertex fade still handles individual blades near the limit.
        foreach (var tile in tiles)
        {
            var origin=tile.transform.position;
            float dx = Mathf.Max(0,Mathf.Abs(origin.x-centre.x)-TileSize*.5f-.04f);
            float dz = Mathf.Max(0,Mathf.Abs(origin.z-centre.z)-TileSize*.5f-.04f);
            float distance=dx*dx+dz*dz;
            bool visible = distance <= DrawRadius*DrawRadius;
            if (visible != tile.gameObject.activeSelf) tile.gameObject.SetActive(visible);
            if (!visible) continue;
            var mesh=distance<FineRadius*FineRadius ? fineBlades : sparseBlades;
            if (tile.sharedMesh!=mesh) tile.sharedMesh=mesh;
        }
    }

    static Mesh CreateTile(int count)
    {
        var random = new System.Random(32197);
        float Sample() => (float)random.NextDouble();
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var tangents = new List<Vector4>();
        var density = new List<Vector2>();
        var triangles = new List<int>();
        // Multiple upright leaves emerge from each crown, with a faint directional lie.
        for (int tuft = 0; tuft < count; tuft++)
        {
            var root = new Vector3((Sample()-.5f)*TileSize,-.002f,(Sample()-.5f)*TileSize);
            float bend = Sample()*Mathf.PI*2;
            float height=.0145f+.013f*Sample();
            bool close=tuft>=SparseCrowns;
            for (int leaf = 0; leaf < 3; leaf++)
            {
                float angle = bend + leaf*2.09f + Sample()*.72f;
                var axis = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                var width = new Vector3(-axis.z,0,axis.x)*(.00155f+.00135f*Sample());
                float reach=.008f+.014f*Sample();
                var tip = root + axis*reach + Vector3.up*(height*(.66f+.49f*Sample()));
                int first = positions.Count;
                positions.Add(root-width);
                positions.Add(tip);
                positions.Add(root+width);
                // On the closest ryegrass, one leaf bends out from the crown.
                // The same sparse crowns are present in both tile meshes.
                int span=3;
                if (close && leaf==0)
                {
                    var joint=root+axis*(reach*.29f)+Vector3.up*((tip.y-root.y)*.56f);
                    positions.Add(joint-width*.68f);
                    positions.Add(joint+width*.68f);
                    triangles.Add(first); triangles.Add(first+3); triangles.Add(first+2);
                    triangles.Add(first+3); triangles.Add(first+4); triangles.Add(first+2);
                    triangles.Add(first+3); triangles.Add(first+1); triangles.Add(first+4);
                    span=5;
                }
                else
                {
                    triangles.Add(first); triangles.Add(first+1); triangles.Add(first+2);
                }
                var facing = (Vector3.up + axis*.18f).normalized;
                for (int k=0; k<span; k++)
                {
                    normals.Add(facing);
                    tangents.Add(new Vector4(1,0,0,-1));
                    density.Add(new Vector2(close?1f:0f,0f));
                }
            }
        }
        var mesh = new Mesh { name = "Clipped perennial ryegrass" };
        mesh.SetVertices(positions); mesh.SetNormals(normals); mesh.SetTangents(tangents);
        mesh.SetUVs(0,density);
        mesh.SetTriangles(triangles,0);
        mesh.UploadMeshData(true);
        return mesh;
    }

    void OnDestroy()
    {
        Camera.onPreCull -= Place;
        if (sparseBlades != null) Destroy(sparseBlades);
        if (fineBlades != null) Destroy(fineBlades);
    }
}
