using System;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

// Sample the actual pose and sole contacts after IK. The match feed still owns root travel.
public static class MotionReview
{
    internal static StreamWriter Open(string path)
    {
        var log=new StreamWriter(Path.Combine(path,"motion.csv"));
        log.WriteLine("trial,frame,side,phase,capture,rx,rz,hx,hy,hz,tx,ty,tz,px,py,pz,nx,ny,nz,knee,wx,wy,wz,pitch,yaw");
        return log;
    }

    internal static void Record(StreamWriter log,FootballerVisual v,string trial,int frame)
    {
        var root=v.transform;
        var pelvis=root.Find("Pelvis");
        var head=pelvis.Find("Spine/Neck/Head");
        var p=root.InverseTransformPoint(pelvis.position);
        var h=root.InverseTransformPoint(head.position);
        var cycle=v.ReviewCycle;
        for(int i=0;i<2;++i)
        {
            string s=i==0?"L ":"R ";
            var hip=pelvis.Find(s+"hip");
            var knee=hip.Find(s+"knee");
            var ankle=knee.Find(s+"ankle");
            var w=root.InverseTransformPoint(pelvis.Find("Spine/"+s+"shoulder/"+s+"elbow/"+s+"wrist").position);
            float flex=Vector3.Angle(hip.position-knee.position,knee.position-ankle.position);
            v.GetSolePoints(i,out var a,out var b);
            string Pos(Vector3 point)=>FormattableString.Invariant($"{point.x:F5},{point.y:F5},{point.z:F5}");
            log.WriteLine(FormattableString.Invariant($"{trial},{frame},{i},{cycle.x:F5},{cycle.y:F4},{root.position.x:F5},{root.position.z:F5},{Pos(a)},{Pos(b)},{Pos(p)},{Pos(h)},{flex:F2},{Pos(w)},{Mathf.DeltaAngle(0,head.eulerAngles.x):F2},{root.eulerAngles.y:F2}"));
        }
    }

    public static void Generate()
    {
        var args=Environment.GetCommandLineArgs();
        bool render=Array.IndexOf(args,"-motionFilm")>=0;
        bool halfRate=Array.IndexOf(args,"-motion30")>=0;
        var output=PlayerStudioReview.Output;
        var camera=PlayerStudioReview.LibraryCamera();
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.14f,.19f,.205f);
        camera.orthographic=true;
        camera.orthographicSize=1.18f;
        var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.localScale=Vector3.one*12;
        floor.transform.position=new Vector3(0,-.005f,16);
        var mat=new Material(Shader.Find("Standard")){color=new Color(.12f,.205f,.215f)};
        mat.SetFloat("_Glossiness",0);
        floor.GetComponent<MeshRenderer>().sharedMaterial=mat;
        for(int j=-4;j<48;j++)
        {
            var stripe=GameObject.CreatePrimitive(PrimitiveType.Cube);
            stripe.transform.localScale=new Vector3(5,.003f,.025f);
            stripe.transform.position=new Vector3(0,-.004f,j);
        }
        var prefab=Object.Instantiate(Resources.Load<GameObject>("Atlas/Number 8"));
        prefab.SetActive(false);
        var source=prefab.GetComponent<AtlasMatchPlayer>();
        var player=ScriptableObject.CreateInstance<PlayerStudio>();
        using var log=Open(output);
        foreach(string trial in new[]{"Walk","Jog","Run","Sprint","Side","Back","Change","Studio"})
        {
            var actor=new GameObject(trial);
            new SquadRecipe(11081).Fill(player,5);
            player.Assemble(actor);
            actor.GetComponent<SkinnedMeshRenderer>().forceMatrixRecalculationPerRender=true;
            var v=actor.GetComponent<FootballerVisual>();
            if(trial!="Studio") v.ReviewSprint(source);
            var pos=Vector3.zero;
            float dt=halfRate ? 1f/30 : 1f/60;
            bool sequence=trial=="Change" || trial=="Studio";
            for(int i=-90;i<(sequence?480:180);i+=halfRate?2:1)
            {
                float t=i/60f;
                float Ramp(float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
                float speed=trial=="Walk"?1.4f:trial=="Jog"?3.2f:trial=="Run"?5.1f:trial=="Sprint"?7f:
                    trial=="Side" || trial=="Back"?2.45f:1.4f+1.85f*Ramp(1,2.1f)+3.6f*Ramp(3,4.6f)-6.85f*Ramp(5.9f,7.5f);
                var dir=trial=="Side"?Vector3.right:trial=="Back"?Vector3.back:Vector3.forward;
                var velocity=speed*dir;
                pos+=velocity*dt;
                v.SetBallContext(pos+Vector3.forward*14,MatchFeed.ContactKind.None,Vector3.zero,10f,i==-90);
                v.Pose(pos,Vector3.forward,velocity,0,false,0,dt);
                if(i<0)continue;
                Record(log,v,trial,halfRate?i/2:i);
                if(render && trial=="Change" && i%2==0)
                {
                    var eye=Quaternion.Euler(-5,77-38*Ramp(2,5),0)*Vector3.forward;
                    camera.transform.SetPositionAndRotation(pos+Vector3.up+.16f*Vector3.forward+eye*4,Quaternion.LookRotation(-eye));
                    FootballerAppearanceReview.Save(camera,800,900,output,(i/2).ToString("D4"));
                }
            }
            PlayerStudioReview.Release(actor);
        }
        Object.DestroyImmediate(prefab);
        Object.DestroyImmediate(player);
        Debug.Log("Motion review completed.");
    }
}
