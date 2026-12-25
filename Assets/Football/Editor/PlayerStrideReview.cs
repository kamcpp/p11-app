using System;
using System.IO;
using UnityEngine;
using static FootballerAppearanceReview;
using Object=UnityEngine.Object;

// Staged check of the game pose controller. The actors translate in world
// space and the camera follows the root. No image-space motion is added.
public static class PlayerStrideReview
{
    static int Option(string key,int fallback)
    {
        var args=Environment.GetCommandLineArgs();
        int i=Array.IndexOf(args,key);
        return i<0?fallback:int.Parse(args[i+1]);
    }

    public static void Generate()
    {
        int from=Option("-firstId",1), to=Option("-lastId",PlayerLibrary.Count);
        int frames=Option("-strideFrames",90);
        if(from<1 || to>PlayerLibrary.Count || from>to || frames<2)
            throw new ArgumentOutOfRangeException();
        var camera=PlayerStudioReview.LibraryCamera();
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.14f,.19f,.205f);
        camera.orthographic=true;
        var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.localScale=Vector3.one*8;
        floor.transform.position=new Vector3(0,-.01f,7);
        var matte=new Material(Shader.Find("Standard")) { color=new Color(.158f,.227f,.236f) };
        matte.SetFloat("_Glossiness",0);
        floor.GetComponent<MeshRenderer>().sharedMaterial=matte;
        var p=ScriptableObject.CreateInstance<PlayerStudio>();
        var output=PlayerStudioReview.Output;
        try
        {
            for(int id=from;id<=to;id++)
            {
                string dir=Directory.CreateDirectory(Path.Combine(output,$"Run{id:D2}")).FullName;
                PlayerLibrary.Original(p,id);
                var actor=new GameObject(PlayerLibrary.Name(id));
                p.Assemble(actor);
                try
                {
                    var skin=actor.GetComponent<SkinnedMeshRenderer>();
                    VerifyMesh(new[]{skin},actor.name);
                    skin.forceMatrixRecalculationPerRender=true;
                    var visual=actor.GetComponent<FootballerVisual>();
                    var root=Vector3.zero;
                    const float dt=1f/30;
                    camera.orthographicSize=1.145f;
                    for(int i=-42;i<frames;i++)
                    {
                        float t=(float)i/(frames-1);
                        var velocity=Vector3.forward*Mathf.Lerp(4.2f,6.1f,Mathf.SmoothStep(0,1,t));
                        root+=velocity*dt;
                        visual.SetBallContext(root+Vector3.forward*14,MatchFeed.ContactKind.None,Vector3.zero,10f,i==-42);
                        visual.Pose(root,Vector3.forward,velocity,0,false,0,dt);
                        if(i<0) continue;
                        var center=root+Vector3.up*.99f;
                        float yaw=Mathf.Lerp(7,88,Mathf.SmoothStep(0,1,t));
                        var axis=Quaternion.Euler(-6,yaw,0)*Vector3.forward;
                        camera.transform.SetPositionAndRotation(center+axis*4,Quaternion.LookRotation(-axis));
                        Save(camera,640,864,dir,i.ToString("D4"));
                    }
                }
                finally { PlayerStudioReview.Release(actor); }
                Debug.Log($"Stride review {id:D2} / {frames} frames.");
            }
        }
        finally
        {
            Object.DestroyImmediate(p);
            Object.DestroyImmediate(matte);
            Object.DestroyImmediate(floor);
            Object.DestroyImmediate(camera.gameObject);
        }
    }
}