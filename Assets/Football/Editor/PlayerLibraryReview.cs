using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static FootballerAppearanceReview;
using Object=UnityEngine.Object;

public static class PlayerLibraryReview
{
    internal static void ClearGroom(PlayerStudio player)
    {
        player.identity.style=SquadIdentity.Style.Shaved;
        player.haircut=PlayerStudio.Cut.Shaved;
        player.identity.beard=SquadIdentity.Beard.Clean;
        player.stubble=0;
    }

    static int Option(string name,int fallback)
    {
        string[] args=Environment.GetCommandLineArgs();
        int at=Array.IndexOf(args,name);
        return at<0?fallback:int.Parse(args[at+1]);
    }

    public static void Generate()
    {
        var camera=PlayerStudioReview.LibraryCamera();
        var player=ScriptableObject.CreateInstance<PlayerStudio>();
        var clay=new Material(Shader.Find("Standard")) { color=new Color(.65f,.59f,.52f) };
        string dir=Directory.CreateDirectory(Path.Combine(PlayerStudioReview.Output,"Checks")).FullName;
        bool fitOnly=Option("-fitOnly",0)!=0;
        int from=Option("-firstId",1),to=Option("-lastId",PlayerLibrary.Count);
        var points=new List<Vector3[]>();
        var names=new HashSet<string>();
        var props=new MaterialPropertyBlock();
        float minimum=float.PositiveInfinity;
        using var report=fitOnly?TextWriter.Null:(TextWriter)new StreamWriter(Path.Combine(PlayerStudioReview.Output,$"Players{from:D2}-{to:D2}.csv"));
        report.WriteLine("id,name,number,height,style,facialHair,studioVertices,matchVertices");
        for(int id=from;id<=to;id++)
        {
            string label=PlayerLibrary.Name(id);
            if(!names.Add(label)) throw new InvalidDataException(label);
            int studio=0;
            foreach(bool spectator in new[]{false,true})
            {
                PlayerLibrary.Original(player,id,spectator);
                var actor=new GameObject(label);
                player.Assemble(actor);
                var skin=actor.GetComponent<SkinnedMeshRenderer>();
                VerifyMesh(new[]{skin},label);
                skin.GetPropertyBlock(props);
                var mat=skin.sharedMaterial;
                if(ShaderUtil.ShaderHasError(mat.shader))
                    throw new InvalidDataException(string.Join(" / ",ShaderUtil.GetShaderMessages(mat.shader).Select(m=>m.message)));
                if(props.GetVector("_SourceIds").x!=id || !props.GetTexture("_Portrait0") ||
                   props.GetVector("_SquadKit").x!=(id-1)%22+1) throw new InvalidDataException("Incorrect source or shirt "+id);
                RelaxStance(actor.transform);
                var mesh=skin.sharedMesh;
                float height=player.heightCm*.01f;
                if(spectator)
                {
                    if(mesh.vertexCount>=studio) throw new InvalidDataException("Missing match detail level.");
                    report.WriteLine($"{id},{label},{(id-1)%22+1},{player.heightCm},{player.HairStyle},{player.identity.beard},{studio},{mesh.vertexCount}");
                    PlayerStudioReview.Frame(camera,height,35,true);
                    Save(camera,360,720,dir,$"Match{id:D2}");
                    PlayerStudioReview.Release(actor);
                    continue;
                }
                studio=mesh.vertexCount;
                if(fitOnly)
                {
                    PlayerStudioReview.Frame(camera,height,0,false);
                    Save(camera,824,920,dir,$"Head{id:D2}-0");
                    PlayerStudioReview.Frame(camera,height,35,false);
                    Save(camera,620,692,dir,$"Head{id:D2}-35");
                    PlayerStudioReview.Release(actor);
                    break;
                }
                foreach(int angle in new[]{0,35,90,180})
                {
                    PlayerStudioReview.Frame(camera,height,angle,true);
                    Save(camera,400,800,dir,$"Body{id:D2}-{angle}");
                    PlayerStudioReview.Frame(camera,height,angle,false);
                    Save(camera,824,920,dir,$"Head{id:D2}-{angle}");
                }
                var blink=mesh.GetBlendShapeIndex("Eyelid closure");
                if(blink<0) throw new InvalidDataException("Missing eyelid closure.");
                PlayerStudioReview.Frame(camera,height,35,false);
                skin.forceMatrixRecalculationPerRender=true;
                var baked=new Mesh();
                skin.BakeMesh(baked);
                var open=baked.vertices;
                skin.SetBlendShapeWeight(blink,100);
                skin.BakeMesh(baked);
                if(open.Zip(baked.vertices,(a,b)=>(a-b).sqrMagnitude).Max()<.000001f)
                    throw new InvalidDataException("Eyelid did not move on "+id);
                Object.DestroyImmediate(baked);
                Save(camera,412,460,dir,$"Blink{id:D2}");
                PlayerStudioReview.Release(actor);
                // Rebuild bare so that hairstyle and beard cannot contribute
                // to the geometry comparison. Remove root height differences.
                ClearGroom(player);
                actor=new GameObject(label+" neutral");
                player.Assemble(actor);
                skin=actor.GetComponent<SkinnedMeshRenderer>();
                skin.sharedMaterial=clay;
                mesh=skin.sharedMesh;
                var uv=new List<Vector4>();
                mesh.GetUVs(0,uv);
                var head=actor.transform.Find("Pelvis/Spine/Neck/Head");
                var v=mesh.vertices.Where((p,i)=>uv[i].w==9 && uv[i].z>100)
                    .Select(p=>head.InverseTransformPoint(actor.transform.TransformPoint(p))).ToArray();
                if(v.Length<1000) throw new InvalidDataException("Missing facial landmarks");
                foreach(var other in points)
                {
                    if(v.Length!=other.Length) throw new InvalidDataException("Head correspondence lost.");
                    float sq=0;
                    for(int i=0;i<v.Length;i++) sq+=(v[i]-other[i]).sqrMagnitude;
                    minimum=Mathf.Min(minimum,Mathf.Sqrt(sq/v.Length));
                }
                points.Add(v);
                foreach(int angle in new[]{0,35,90,180})
                {
                    PlayerStudioReview.Frame(camera,height,angle,false);
                    Save(camera,412,460,dir,$"Clay{id:D2}-{angle}");
                }
                PlayerStudioReview.Release(actor);
            }
        }
        Object.DestroyImmediate(clay);
        Object.DestroyImmediate(player);
        if(minimum<.0005f) throw new InvalidDataException("Near identical head surfaces.");
        Debug.Log(fitOnly?$"Fitted {names.Count} studio heads.":$"Reviewed {names.Count} originals, nearest bare head RMS {minimum*1000:F2} mm.");
    }
}
