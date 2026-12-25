using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Build a single shared skinned surface directly from the assembled player.
// Keep the original openings, trim edges and vertex attributes when selecting match detail.
public static class AtlasMatchRigBuilder
{
    const string Motion="Assets/Football/Showcase/PlayerMotion/";
    const string Output="Assets/Football/Resources/Atlas/";
    sealed class Surface
    {
        public List<Vector3> position=new(), normal=new();
        public List<Color32> colors=new();
        public List<BoneWeight> weights=new();
        public List<Vector2>[] uv={new(),new(),new(),new()};
        public List<Material> materials=new();
        public List<List<int>> triangles=new();
        public int Slot(Material mat)
        {
            int slot=materials.IndexOf(mat);
            if(slot>=0) return slot;
            materials.Add(mat); triangles.Add(new()); return materials.Count-1;
        }
    }
    static T Store<T>(T item,string name) where T:UnityEngine.Object
    {
        string path=Output+name;
        var saved=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!saved){ AssetDatabase.CreateAsset(item,path); return item; }
        EditorUtility.CopySerialized(item,saved);
        EditorUtility.SetDirty(saved);
        UnityEngine.Object.DestroyImmediate(item);
        return saved;
    }
    static AtlasMatchPlayer.Performance Sample(GameObject source,Transform[] bones,string name,int jointCount=12)
    {
        var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>(Motion+name+".anim");
        int count=Mathf.CeilToInt(clip.length*30)+1;
        var track=new AtlasMatchPlayer.Performance{duration=clip.length,jointCount=jointCount,poses=new Quaternion[count*jointCount]};
        for(int f=0;f<count;f++) {
            clip.SampleAnimation(source,clip.length*f/(count-1));
            for(int j=0;j<jointCount;j++) track.poses[f*jointCount+j]=bones[j].localRotation;
        }
        return track;
    }
    static int MatchDetail(Renderer renderer)
    {
        // The orbit and lip meshes meet the skull at exact boundary vertices.
        // Preserve both faces of the folded collar and the narrow cuff bands.
        string name=renderer.name;
        if(name.StartsWith("Head") || name.StartsWith("Eye") || name.StartsWith("Orbit") ||
           name.StartsWith("Mouth") || name.StartsWith("Collar") || name.Contains("folded ecru binding") ||
           name.Contains("shoulder lining") || name.Contains("knitted ecru stripe")) return 0;
        if(name.StartsWith("Curls") || name.StartsWith("Hair") || name.StartsWith("Brows")) return 3;
        return 2;
    }
    static void Append(Renderer renderer,Surface surface,Dictionary<Transform,int> boneIndex,Material plain,Material jersey)
    {
        var skin=renderer as SkinnedMeshRenderer;
        var original=skin?skin.sharedMesh:renderer.GetComponent<MeshFilter>().sharedMesh;
        int level=MatchDetail(renderer);
        if(level==0 || original.vertexCount<=120){
            AppendMesh(renderer,original,surface,boneIndex,plain,jersey);
            return;
        }
        var reduced=UnityEngine.Object.Instantiate(original);
        try {
            MeshLodUtility.GenerateMeshLods(reduced,level);
            AppendMesh(renderer,reduced,surface,boneIndex,plain,jersey);
        } finally { UnityEngine.Object.DestroyImmediate(reduced); }
    }
    static void AppendMesh(Renderer renderer,Mesh mesh,Surface surface,Dictionary<Transform,int> boneIndex,Material plain,Material jersey)
    {
        var skin=renderer as SkinnedMeshRenderer;
        var points=mesh.vertices;var normals=mesh.normals;var colors=mesh.colors32;
        var uv=new[]{mesh.uv,mesh.uv2,mesh.uv3,mesh.uv4};
        int[] remap=null;
        BoneWeight[] skinWeights=null;
        var rigid=new BoneWeight{weight0=1};
        if(skin){remap=skin.bones.Select(b=>boneIndex.TryGetValue(b,out var n)?n:0).ToArray();skinWeights=mesh.boneWeights;}
        else {
            Transform parent=renderer.transform;
            while(parent && !boneIndex.ContainsKey(parent)) parent=parent.parent;
            if(!parent) throw new InvalidOperationException(renderer.name+" has no matching joint");
            rigid.boneIndex0=boneIndex[parent];
        }
        var matrix=renderer.localToWorldMatrix;
        var normalMatrix=matrix.inverse.transpose;
        var mats=renderer.sharedMaterials;
        // Copy vertices by their original index. Nearby points can belong to opposite
        // sides of an eyelid, a curl or a folded trim, and have distinct skin weights.
        var indices=new int[points.Length];
        Array.Fill(indices,-1);
        int Vertex(int i){
            if(indices[i]>=0) return indices[i];
            int index=surface.position.Count;
            indices[i]=index;
            surface.position.Add(matrix.MultiplyPoint3x4(points[i]));
            surface.normal.Add(normalMatrix.MultiplyVector(normals[i]).normalized);
            surface.colors.Add(colors.Length==0?(Color32)Color.white:colors[i]);
            for(int n=0;n<4;n++)surface.uv[n].Add(uv[n].Length>0?uv[n][i]:Vector2.zero);
            var weight=rigid;
            if(skin){
                weight=skinWeights[i];
                weight.boneIndex0=remap[weight.boneIndex0];weight.boneIndex1=remap[weight.boneIndex1];
                weight.boneIndex2=remap[weight.boneIndex2];weight.boneIndex3=remap[weight.boneIndex3];
            }
            surface.weights.Add(weight);
            return index;
        }
        for(int sub=0;sub<mesh.subMeshCount;sub++){
            Material mat=mats[sub];
            bool cloth=mat.HasProperty("_Fabric") && mat.GetFloat("_Fabric")>.5f;
            int slot=surface.Slot(cloth?(mat.GetFloat("_Number")>.5f?jersey:mat):plain);
            var triangles=surface.triangles[slot];
            var sourceIndices=mesh.GetTriangles(sub,Mathf.Max(0,mesh.lodCount-1),true);
            foreach(int i in sourceIndices) triangles.Add(Vertex(i));
        }
    }
    static Vector3[] SoleContacts(List<Vector3> vertices)
    {
        // Keep the lowest actual stud at a range of heel, toe and edge orientations.
        var contacts=new HashSet<Vector3>();
        for(int pitch=-80;pitch<=80;pitch+=10)
            for(int roll=-45;roll<=45;roll+=15){
                var up=Quaternion.Euler(pitch,0,roll)*Vector3.up;
                contacts.Add(vertices.Aggregate((a,b)=>Vector3.Dot(a,up)<Vector3.Dot(b,up)?a:b));
            }
        return contacts.ToArray();
    }
    [MenuItem("Football/Rebuild Atlas match player")]
    public static void Build()
    {
        var source=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Motion+"Rigged footballer.prefab"));
        var result=new GameObject("Number 8");
        try {
            var joints=new List<Transform>();
            var boneIndex=new Dictionary<Transform,int>();
            var rig=source.GetComponentsInChildren<SkinnedMeshRenderer>()[0].bones;
            var required=new HashSet<Transform>(rig);
            void CopyJoint(Transform joint, Transform parent){
                if(joint.name=="Football" || !required.Contains(joint)) return;
                var copy=new GameObject(joint.name).transform;
                copy.SetParent(parent,false);copy.localPosition=joint.localPosition;copy.localRotation=joint.localRotation;
                boneIndex[joint]=joints.Count;joints.Add(copy);
                foreach(Transform child in joint) CopyJoint(child,copy);
            }
            CopyJoint(source.transform.Find("Root"),result.transform);
            const string art="Assets/Football/Showcase/FullPlayerStudy/";
            var plain=AssetDatabase.LoadAssetAtPath<Material>(art+"Reference surface • limbs.mat");
            var shirt=new Material(AssetDatabase.LoadAssetAtPath<Material>(art+"Reference surface • jersey.mat"));
            shirt.name="Atlas match jersey";
            shirt.SetTexture("_SquadPanels",AssetDatabase.LoadAssetAtPath<Texture2D>(Output+"Squad shirt panels.png"));
            shirt=Store(shirt,"Atlas match jersey.mat");
            var surface=new Surface();
            foreach(var r in source.GetComponentsInChildren<Renderer>())
                if(!r.transform.IsChildOf(source.transform.Find("Root/Football"))) Append(r,surface,boneIndex,plain,shirt);
            var mesh=new Mesh{name="Atlas match skin",indexFormat=IndexFormat.UInt32};
            mesh.SetVertices(surface.position);mesh.SetNormals(surface.normal);mesh.SetColors(surface.colors);
            for(int n=0;n<4;n++)mesh.SetUVs(n,surface.uv[n]);
            mesh.bindposes=joints.Select(b=>b.worldToLocalMatrix).ToArray();mesh.boneWeights=surface.weights.ToArray();
            mesh.subMeshCount=surface.materials.Count;
            for(int i=0;i<mesh.subMeshCount;i++)mesh.SetTriangles(surface.triangles[i],i);
            mesh.RecalculateBounds();
            MeshLodUtility.GenerateMeshLods(mesh,4);
            mesh=Store(mesh,"Atlas match skin.asset");
            var actor=result.AddComponent<AtlasMatchPlayer>();
            var byName=joints.ToDictionary(t=>t.name);
            actor.joints=AtlasMatchPlayer.BoneNames.Select(n=>byName[n]).ToArray();
            var leather=new List<Vector3>[2]{new(),new()};
            var soles=new List<Vector3>[2]{new(),new()};
            for(int side=0;side<2;side++){
                var boot=actor.joints[14+3*side];
                int bootIndex=joints.IndexOf(boot);
                for(int v=0;v<surface.position.Count;v++){
                    if(surface.weights[v].boneIndex0!=bootIndex) continue;
                    var point=boot.InverseTransformPoint(surface.position[v]);
                    if(point.y<-.045f) soles[side].Add(point);
                    if(point.y<.023f && point.y>-.073f) leather[side].Add(point);
                }
            }
            actor.leftSole=SoleContacts(soles[0]);
            actor.rightSole=SoleContacts(soles[1]);
            Vector3[] ContactSurface(List<Vector3> points) => points
                .GroupBy(v=>Vector3Int.RoundToInt(v/.010f)).Select(cell=>cell.First()).ToArray();
            actor.leftSurface=ContactSurface(leather[0]);actor.rightSurface=ContactSurface(leather[1]);
            actor.bootRim=new Vector3[64];
            for(int k=0;k<64;k++){
                float angle=(k%32)*Mathf.PI/16;
                var ray=new Vector3(Mathf.Cos(angle),.24f,Mathf.Sin(angle));
                actor.bootRim[k]=leather[k/32].Aggregate((a,b)=>Vector3.Dot(a,ray)>Vector3.Dot(b,ray)?a:b);
            }
            actor.body=result.AddComponent<SkinnedMeshRenderer>();actor.body.sharedMesh=mesh;
            actor.body.bones=joints.ToArray();actor.body.rootBone=joints[0];
            actor.body.localBounds=new Bounds(new Vector3(0,.9f,0),new Vector3(3.2f,2.6f,3.2f));
            actor.body.sharedMaterials=surface.materials.ToArray();
            var sourceJoints=AtlasMatchPlayer.BoneNames.Select(n=>rig.First(t=>t.name==n)).ToArray();
            actor.mocapSprint=AssetDatabase.LoadAssetAtPath<AnimationClip>(Motion+"Sprint.anim");
            actor.jog=Sample(source,sourceJoints,"Jog into space");
            actor.receive=Sample(source,sourceJoints,"Receive on the turn");
            actor.carry=Sample(source,sourceJoints,"Match library/Close alternating touches");
            actor.pass=Sample(source,sourceJoints,"VU short pass - shoulders and arms",sourceJoints.Length);
            actor.jockey=Sample(source,sourceJoints,"Match library/Defensive jockey");
            PrefabUtility.SaveAsPrefabAsset(result,Output+"Number 8.prefab");
            AssetDatabase.SaveAssets();
            Debug.Log($"Atlas match player: {mesh.vertexCount} verts, {surface.triangles.Sum(t=>t.Count/3)} triangles, {mesh.subMeshCount} materials.");
        } finally {UnityEngine.Object.DestroyImmediate(source);UnityEngine.Object.DestroyImmediate(result);}
    }
}
