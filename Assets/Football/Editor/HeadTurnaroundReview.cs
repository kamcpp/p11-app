using System;
using UnityEngine;
using System.IO;
using Object=UnityEngine.Object;
using static FootballerAppearanceReview;
public static class HeadTurnaroundReview
{
    static readonly int[] views={0,35,90};
    public static void Generate()
    {
        var args=Environment.GetCommandLineArgs();
        int Read(string flag,int fallback) {
            int k=Array.IndexOf(args,flag);
            return k<0?fallback:int.Parse(args[k+1]);
        }
        int first=Read("-firstId",1),last=Read("-lastId",PlayerLibrary.Count);
        var dir=Directory.CreateDirectory(PlayerStudioReview.Output).FullName;
        var cam=PlayerStudioReview.LibraryCamera();
        var key=GameObject.Find("Key").GetComponent<Light>();
        key.color=Color.white;
        key.intensity=1.05f;
        var fill=GameObject.Find("Softbox").GetComponent<Light>();
        var edge=GameObject.Find("Edge").GetComponent<Light>();
        fill.intensity=.55f;
        edge.intensity=.38f;
        var clay=new Material(Shader.Find("Standard")){color=new Color(.55f,.55f,.55f)};
        clay.SetFloat("_Glossiness",.16f);
        var p=ScriptableObject.CreateInstance<PlayerStudio>();
        for(int id=first;id<=last;id++)
        foreach(var mode in new[]{"Clay","Skin","Styled"})
        {
            PlayerLibrary.Original(p,id);
            if(mode!="Styled") PlayerLibraryReview.ClearGroom(p);
            var actor=new GameObject(PlayerLibrary.Name(id)+" "+mode);
            p.Assemble(actor);
            var skin=actor.GetComponent<SkinnedMeshRenderer>();
            VerifyMesh(new[]{skin},actor.name);
            if(mode=="Clay")skin.sharedMaterial=clay;
            RelaxStance(actor.transform);
            var head=actor.transform.Find("Pelvis/Spine/Neck/Head");
            foreach(int yaw in views)
            {
                var look=Quaternion.Euler(0,yaw,0);
                var direction=look*Vector3.forward;
                key.transform.rotation=look*Quaternion.LookRotation(new Vector3(-.57f,-.77f,-.76f));
                fill.transform.rotation=look*Quaternion.LookRotation(new Vector3(.84f,-.17f,-.75f));
                edge.transform.rotation=look*Quaternion.LookRotation(new Vector3(-.67f,-.24f,.72f));
                cam.clearFlags=CameraClearFlags.SolidColor;
                var right=look*Vector3.left;
                float px=mode=="Styled"?.855f:1.04f;
                float cx=yaw==90?284:yaw==35?310:314;
                float cy=mode=="Styled"?100:18;
                float unit=.000425f*head.lossyScale.x;
                var center=head.position+unit*((526-(313.5f-cy)/px)*Vector3.up+(313.5f-cx)/px*right);
                cam.transform.SetPositionAndRotation(center+direction*2,Quaternion.LookRotation(-direction));
                cam.orthographic=true;
                cam.orthographicSize=313.5f/px*unit;
                cam.backgroundColor=new Color(.125f,.125f,.125f);
                Save(cam,627,627,dir,$"{mode}{id:D2}-{yaw}");
            }
            PlayerStudioReview.Release(actor);
        }
        Object.DestroyImmediate(clay);Object.DestroyImmediate(p);
    }
}
