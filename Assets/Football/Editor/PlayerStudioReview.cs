using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static FootballerAppearanceReview;
using Object = UnityEngine.Object;

public static class PlayerStudioReview
{
    internal static string Output
    {
        get
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-footballAppearanceOutput");
            if(i<0) throw new ArgumentException("Expected -footballAppearanceOutput");
            return Directory.CreateDirectory(args[i+1]).FullName;
        }
    }

    internal static PlayerStudio Settings(bool legacy=false)
    {
        string resource=legacy ? PlayerStudio.Resource : PlayerStudio.SerranoResource;
        var settings=Resources.Load<PlayerStudio>(resource);
        if (!settings)
        {
            settings=ScriptableObject.CreateInstance<PlayerStudio>();
            if(!legacy) SetSerranoDefaults(settings);
            AssetDatabase.CreateAsset(settings,"Assets/Football/Resources/"+resource+".asset");
            AssetDatabase.SaveAssets();
        }
        return settings;
    }

    internal static void SetSerranoDefaults(PlayerStudio s)
    {
        s.serrano=true;
        s.faceWidth=s.jawWidth=s.chinDepth=s.chinLength=s.cheekbones=s.brow=0;
        s.eyeSize=s.eyeSpacing=s.ears=s.restingLids=s.noseWidth=s.noseDepth=s.mouthWidth=s.lipVolume=0;
        s.haircut=PlayerStudio.Cut.Crop;
        s.hair=new Color(.14f,.099f,.075f);
        s.iris=new Color(.42f,.355f,.203f);
        s.stubble=1; s.heightCm=186; s.shinOffset=.018f;
        s.torso=1; s.shoulders=.184f; s.arms=s.chest=s.waist=s.thighs=s.calves=1;
        s.shorts=.29f; s.sleeves=.158f; s.hem=.043f;
        s.boots=new Color(.91f,.92f,.93f); s.accent=new Color(.95f,.38f,.085f);
    }

    internal static void Frame(Camera camera, float height, float yaw, bool full)
    {
        var center=new Vector3(0,full?height*.493f:height-.151f,full?0:.023f);
        var outward=Quaternion.Euler(full?0:-4f,yaw,0)*Vector3.forward;
        camera.orthographic=false;
        camera.fieldOfView=full?25f:15.75f;
        camera.nearClipPlane=.04f;
        camera.farClipPlane=15f;
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.14f,.19f,.205f);
        camera.transform.SetPositionAndRotation(center+outward*(full?height*2.52f:1.55f),
            Quaternion.LookRotation(-outward));
    }

    internal static void Release(GameObject actor)
    {
        if(!actor) return;
        var meshes=actor.GetComponentsInChildren<SkinnedMeshRenderer>().Select(r=>r.sharedMesh).ToArray();
        Object.DestroyImmediate(actor);
        foreach(var mesh in meshes) if(mesh && !AssetDatabase.Contains(mesh)) Object.DestroyImmediate(mesh);
    }

    // Secondary lighting check. The original framing and three-light rig
    // are still used for all of the regression shots above and below.
    static void CheckSideLight(Camera camera, float height, string output, SkinnedMeshRenderer skin)
    {
        var key=GameObject.Find("Key").GetComponent<Light>();
        var soft=GameObject.Find("Softbox").GetComponent<Light>();
        var edge=GameObject.Find("Edge").GetComponent<Light>();
        var original=key.transform.rotation;
        var oldEdge=edge.transform.rotation;
        float oldDistance=QualitySettings.shadowDistance;
        var oldShadows=QualitySettings.shadows;
        int oldCascades=QualitySettings.shadowCascades;
        try
        {
            QualitySettings.shadowDistance=3.6f;
            QualitySettings.shadows=ShadowQuality.All;
            QualitySettings.shadowCascades=0;
            key.transform.rotation=Quaternion.LookRotation(new Vector3(-.84f,-.41f,-.51f));
            key.color=new Color(1f,.97f,.935f);
            key.intensity=1.21f;
            key.shadows=LightShadows.Soft;
            key.shadowCustomResolution=4096;
            key.shadowNormalBias=.21f;
            key.shadowBias=.08f;
            key.shadowStrength=.61f;
            soft.color=new Color(.89f,.94f,1);
            soft.intensity=.33f;
            edge.transform.rotation=Quaternion.LookRotation(new Vector3(.69f,-.26f,.52f));
            edge.color=new Color(.864f,.93f,1);
            edge.intensity=.74f;
            void Shot(float yaw,string name)
            {
                Frame(camera,height,yaw,false);
                var center=new Vector3(0,height-.194f,.04f);
                var offset=Quaternion.Euler(-1f,yaw,0)*Vector3.forward*1.76f;
                camera.transform.SetPositionAndRotation(center+offset,Quaternion.LookRotation(-offset));
                camera.fieldOfView=16.95f;
                camera.backgroundColor=new Color(.21f,.226f,.245f);
                Save(camera,1620,1890,output,name);
            }
            Shot(20,"SideLight");
            Shot(-24,"RimLight");
            var args=Environment.GetCommandLineArgs();
            int motion=Array.IndexOf(args,"-studioMotionOutput");
            if(motion>=0) Motion(camera,height,skin,Directory.CreateDirectory(args[motion+1]).FullName);
        }
        finally
        {
            key.shadows=LightShadows.None;
            key.transform.rotation=original;
            edge.transform.rotation=oldEdge;
            soft.color=edge.color=key.color=Color.white;
            key.intensity=1.12f; soft.intensity=.37f; edge.intensity=.43f;
            QualitySettings.shadowDistance=oldDistance;
            QualitySettings.shadows=oldShadows;
            QualitySettings.shadowCascades=oldCascades;
        }
    }

    // Staged studio take. Animate the same rig and material channels used by
    // the replay. The camera, gaze and head move independently of one another.
    static void Motion(Camera camera,float height,SkinnedMeshRenderer skin,string output)
    {
        var spine=skin.transform.Find("Pelvis/Spine");
        var neck=spine.Find("Neck");
        var head=neck.Find("Head");
        int blink=skin.sharedMesh.GetBlendShapeIndex("Eyelid closure");
        int strain=skin.sharedMesh.GetBlendShapeIndex("Running expression");
        var properties=new MaterialPropertyBlock();
        skin.GetPropertyBlock(properties);
        skin.forceMatrixRecalculationPerRender=true;
        for(int frame=0;frame<180;frame++)
        {
            float t=frame/30f;
            float Ramp(float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
            float Pulse(float a,float b,float c)=>Ramp(a,b)*(1-Ramp(b,c));
            float breathing=.5f-.5f*Mathf.Cos(2.62f*t);
            float turn=9*Ramp(.86f,1.51f)-15*Ramp(2.75f,3.54f)+10*Ramp(4.79f,5.46f);
            float nod=3.9f*Pulse(2.67f,3.39f,4.94f)+.67f*breathing;
            spine.localScale=new Vector3(1,1+.006f*breathing,1+.016f*breathing);
            spine.localRotation=Quaternion.Euler(-.61f*breathing,.15f*turn,.58f*Mathf.Sin(1.47f*t));
            neck.localRotation=Quaternion.Euler(.34f*nod,.36f*turn,0);
            head.localRotation=Quaternion.Euler(.66f*nod,.49f*turn,-.091f*turn);
            // The eyes lead changes of focus, then settle as the head catches up.
            float x=.092f*Ramp(.74f,.85f)-.184f*Ramp(2.64f,2.77f)+.168f*Ramp(4.68f,4.79f)-turn*.0073f;
            float y=.015f*Ramp(.72f,.81f)-.065f*Ramp(2.66f,2.76f)+.054f*Ramp(4.65f,4.76f);
            properties.SetVector("_StudioGaze",new Vector4(x,y,0,0));
            skin.SetPropertyBlock(properties);
            float effort=63*Pulse(.35f,1.24f,2.54f)+47*Pulse(2.95f,3.61f,5.19f);
            float shut=Pulse(.68f,.767f,.917f)+Pulse(4.58f,4.667f,4.826f);
            float follow=.08f*Ramp(2.69f,2.94f)*(1-Ramp(4.60f,4.86f));
            skin.SetBlendShapeWeight(strain,effort);
            skin.SetBlendShapeWeight(blink,Mathf.Lerp(follow,1,shut)*(100-effort*PlayerStudio.SerranoSquint));
            float sweep=Ramp(-.53f,6.57f);
            float yaw=Mathf.Lerp(-34,42,sweep);
            var focus=new Vector3(0,height-.163f+.022f*Mathf.Sin(t*.53f),.048f);
            var offset=Quaternion.Euler(-1.6f,yaw,0)*Vector3.forward*(1.71f-.31f*Mathf.Sin(t*.53f));
            camera.transform.SetPositionAndRotation(focus+offset,Quaternion.LookRotation(-offset));
            camera.fieldOfView=15.4f;
            Save(camera,1440,1440,output,frame.ToString("D4"));
        }
    }

    // Contact shadows from the hair, nose and collar need a small local
    // shadow frustum. Keep the existing angles, lens and neutral backdrop.
    internal static Camera LibraryCamera()
    {
        var camera=StudioCamera();
        var key=GameObject.Find("Key").GetComponent<Light>();
        var soft=GameObject.Find("Softbox").GetComponent<Light>();
        var edge=GameObject.Find("Edge").GetComponent<Light>();
        QualitySettings.shadowDistance=7;
        QualitySettings.shadows=ShadowQuality.All;
        QualitySettings.shadowCascades=0;
        key.transform.rotation=Quaternion.LookRotation(new Vector3(-.44f,-.51f,-.82f));
        key.color=new Color(1f,.986f,.962f);
        key.shadows=LightShadows.Soft;
        key.shadowCustomResolution=4096;
        key.shadowNormalBias=.21f;
        key.shadowBias=.08f;
        key.shadowStrength=.51f;
        key.intensity=1.07f;
        soft.color=new Color(.89f,.94f,1);
        soft.intensity=.42f;
        edge.color=new Color(.84f,.92f,1);
        edge.intensity=.68f;
        return camera;
    }

    internal static Camera StudioCamera()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var camera=new GameObject("Portrait").AddComponent<Camera>();
        camera.enabled=false;
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.37f,.41f,.47f);
        RenderSettings.ambientEquatorColor=new Color(.26f,.26f,.25f);
        RenderSettings.ambientGroundColor=new Color(.22f,.19f,.15f);
        QualitySettings.pixelLightCount=4;
        Light("Key",new Vector3(-.52f,-.52f,-.76f),1.12f);
        Light("Softbox",new Vector3(.69f,-.17f,-.58f),.37f);
        Light("Edge",new Vector3(.49f,-.84f,.47f),.43f);
        return camera;
    }

    // Staged forward travel with the match pose controller, separate from the
    // recorded game. Warm up before filming so the feet have time to plant.
    public static void Stride()
    {
        var camera=StudioCamera();
        var settings=Settings();
        var actor=new GameObject("Studio stride");
        settings.Assemble(actor);
        var visual=actor.GetComponent<FootballerVisual>();
        actor.GetComponent<SkinnedMeshRenderer>().forceMatrixRecalculationPerRender=true;
        var spine=actor.transform.Find("Pelvis/Spine");
        var wrists=new[]{spine.Find("L shoulder/L elbow/L wrist"),spine.Find("R shoulder/R elbow/R wrist")};
        var output=Output;
        using var log=new StreamWriter(Path.Combine(output,"stride.csv"));
        log.WriteLine("frame,speed,side,elbowWidthM,wristWidthM,forwardM,flexDegrees");
        const float dt=1f/30;
        var root=Vector3.zero;
        camera.orthographic=true;
        camera.orthographicSize=settings.heightCm*.0059f;
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.14f,.19f,.205f);
        bool samples=Array.IndexOf(Environment.GetCommandLineArgs(),"-studioSamples")>=0;
        bool hands=Array.IndexOf(Environment.GetCommandLineArgs(),"-studioHands")>=0;
        var digits=hands ? wrists.SelectMany(w=>w.Cast<Transform>())
            .SelectMany(d=>new[]{d,d.Find("Middle"),d.Find("Middle/Tip")}).ToArray() : null;
        var bones=hands ? actor.GetComponent<SkinnedMeshRenderer>().bones : null;
        if(hands && (digits.Length!=30 || digits.Any(d=>!d || !bones.Contains(d))))
            throw new InvalidDataException("Expected 15 skinned finger joints on each wrist.");
        using var angles=hands ? new StreamWriter(Path.Combine(output,"fingers.csv")) : null;
        angles?.WriteLine("frame,side,digit,baseDegrees,middleDegrees,tipDegrees");
        var peaks=hands ? new float[digits.Length] : null;
        for(int i=-42;i<180;i++)
        {
            float speed=Mathf.SmoothStep(1.42f,5.6f,Mathf.InverseLerp(64,112,i));
            var velocity=Vector3.forward*speed;
            root+=velocity*dt;
            visual.SetBallContext(root+Vector3.forward*14,MatchFeed.ContactKind.None,Vector3.zero,10f,i==-42);
            visual.Pose(root,Vector3.forward,velocity,0,false,0,dt);
            if(i<0) continue;
            foreach(var wrist in wrists)
            {
                var elbow=wrist.parent;
                var shoulder=elbow.parent;
                float Width(Transform joint)=>Mathf.Abs(Vector3.Dot(joint.position-spine.position,spine.right));
                float forward=Vector3.Dot(wrist.position-shoulder.position,actor.transform.forward);
                float flex=Vector3.Angle(elbow.position-shoulder.position,wrist.position-elbow.position);
                log.WriteLine(FormattableString.Invariant($"{i},{speed:F3},{wrist.name[0]},{Width(elbow):F4},{Width(wrist):F4},{forward:F4},{flex:F2}"));
            }
            if(hands)
            {
                float Angle(int j)
                {
                    float value=Quaternion.Angle(Quaternion.identity,digits[j].localRotation);
                    if(!float.IsFinite(value)) throw new InvalidDataException("Invalid finger rotation at "+i);
                    peaks[j]=Mathf.Max(peaks[j],value);
                    return value;
                }
                for(int j=0;j<digits.Length;j+=3)
                    angles.WriteLine(FormattableString.Invariant($"{i},{digits[j].parent.name[0]},{digits[j].name},{Angle(j):F2},{Angle(j+1):F2},{Angle(j+2):F2}"));
            }
            if(samples && i%4!=0) continue;
            var center=root+Vector3.up*(settings.heightCm*.005f);
            void View(float yaw,string name)
            {
                var axis=Quaternion.Euler(0,yaw,0)*Vector3.forward;
                camera.transform.SetPositionAndRotation(center+axis*4,Quaternion.LookRotation(-axis));
                Save(camera,640,864,output,name+i.ToString("D4"));
            }
            View(0,"Front");
            View(76,"Side");
            if(hands)
            {
                // Follow the wrist with a fixed viewing direction. Keep
                // the palm rotation and the movement of the fingers visible.
                var axis=new Vector3(1,.19f,.32f).normalized;
                var focus=wrists[1].TransformPoint(0,-.038f,0);
                camera.orthographicSize=.211f*settings.heightCm/186f;
                camera.transform.SetPositionAndRotation(focus+axis*2,Quaternion.LookRotation(-axis));
                Save(camera,640,640,output,"Hand"+i.ToString("D4"));
                camera.orthographicSize=settings.heightCm*.0059f;
            }
        }
        Release(actor);
        if(hands && peaks.Any(a=>a<1f)) throw new InvalidDataException("Inactive finger joint during stride.");
        Debug.Log("Studio stride complete");
    }

    public static void Portrait()
    {
        var output=Output;
        var camera=StudioCamera();
        var settings=Settings(Array.IndexOf(Environment.GetCommandLineArgs(),"-legacyStudio")>=0);
        var alt=Object.Instantiate(settings);
        var actor=new GameObject("Player studio");
        settings.Assemble(actor);
        RelaxStance(actor.transform);
        var renderers=actor.GetComponentsInChildren<SkinnedMeshRenderer>();
        VerifyMesh(renderers,"Studio");
        var skin=actor.GetComponent<SkinnedMeshRenderer>();
        var blink=skin.sharedMesh.GetBlendShapeIndex("Eyelid closure");
        if(blink<0 || renderers.Length!=(settings.serrano?1:2) || ShaderUtil.ShaderHasError(skin.sharedMaterial.shader))
            throw new InvalidDataException("Check the studio rig, shader and shirt.");
        if(settings.serrano)
        {
            foreach(var key in new[]{"_Sheet","_Skull","_Kit","_Jersey","_Dermis","_Arm","_LowerKit"})
                if(!skin.sharedMaterial.GetTexture(key)) throw new InvalidDataException("Missing surface "+key);
            Debug.Log($"Serrano geometry: {skin.sharedMesh.vertexCount} vertices, {skin.sharedMesh.triangles.Length/3} triangles, {skin.bones.Length} joints");
        }
        float height=settings.heightCm*.01f;
        void Shot(string name,float yaw,bool full=false)
        {
            Frame(camera,height,yaw,full);
            Save(camera,full?850:1100,full?1700:1230,output,name);
        }
        Shot("Portrait",settings.serrano?28:16);
        Shot("Front",0);
        if(settings.serrano)
        {
            Shot("Reverse",-35);
            Shot("OppositeProfile",-90);
            int strain=skin.sharedMesh.GetBlendShapeIndex("Running expression");
            if(strain<0) throw new InvalidDataException("Missing exertion pose.");
            skin.forceMatrixRecalculationPerRender=true;
            skin.SetBlendShapeWeight(strain,92);
            Shot("Breath",22);
            Shot("BreathProfile",-69);
            skin.SetBlendShapeWeight(strain,0);
            Frame(camera,height,0,false);
            camera.transform.position+=Vector3.down*.166f;
            camera.fieldOfView=29;
            Save(camera,1320,1600,output,"Jersey");
        }
        Shot("Profile",90);
        if(settings.serrano)
        {
            // Reference panels use the same head-space eye line and lens scale.
            var head=actor.transform.Find("Pelvis/Spine/Neck/Head");
            float unit=.000425f*actor.transform.localScale.x;
            camera.orthographic=true;
            camera.backgroundColor=new Color(.536f,.528f,.532f);
            camera.orthographicSize=512*unit;
            void Panel(string name,float yaw)
            {
                var outwards=Quaternion.Euler(0,yaw,0)*Vector3.forward;
                var center=head.position+new Vector3(0,164,103)*unit;
                camera.transform.SetPositionAndRotation(center+outwards*2,Quaternion.LookRotation(-outwards));
                Save(camera,500,1024,output,name);
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"-studioSupersample")>=0)
                    Save(camera,1500,3072,output,name+"Large");
            }
            Panel("SheetFront",0);
            Panel("SheetQuarter",34);
            Panel("SheetProfile",90);
            camera.orthographic=false;
        }
        Shot("Full",13,true);
        Shot("Back",180,true);
        skin.forceMatrixRecalculationPerRender=true;
        skin.SetBlendShapeWeight(blink,100);
        Shot("Blink",0);
        if(settings.serrano)
        {
            Shot("BlinkOblique",48);
            skin.SetBlendShapeWeight(blink,54);
            Shot("HalfBlink",-38);
            skin.SetBlendShapeWeight(blink,0);
            var saved=new MaterialPropertyBlock();
            skin.GetPropertyBlock(saved);
            foreach(int sign in new[]{-1,1})
            {
                saved.SetVector("_StudioGaze",new Vector4(sign*.104f,-.066f,0,0));
                skin.SetPropertyBlock(saved);
                Shot(sign>0?"LookRight":"LookLeft",sign*32);
            }
            saved.SetVector("_StudioGaze",Vector4.zero);
            skin.SetPropertyBlock(saved);
        }
        skin.SetBlendShapeWeight(blink,0);
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-studioReview")>=0)
        {
            camera.orthographic=true;
            var clay=new Material(Shader.Find("Standard")){color=new Color(.65f,.59f,.52f)};
            clay.SetFloat("_Glossiness",.21f);
            CapturePlayer(camera,Path.Combine(output,"Checks"),height,renderers,clay,skin,blink,35);
            Object.DestroyImmediate(clay);
        }
        if(settings.serrano) CheckSideLight(camera,height,output,skin);
        Release(actor);
        alt.haircut=settings.serrano?PlayerStudio.Cut.Coils:PlayerStudio.Cut.Crop;
        alt.complexion=1.23f;
        alt.jawWidth=-.85f;
        alt.eyeSpacing=.63f;
        alt.noseWidth=-.57f;
        alt.faceWidth=-.57f;
        alt.mouthWidth=-.55f;
        alt.stubble=settings.serrano?.05f:.95f;
        alt.chinLength=.71f;
        alt.heightCm=174;
        alt.shoulders=.168f;
        alt.chest=.94f;
        alt.boots=new Color(.88f,.24f,.06f);
        alt.iris=new Color(.38f,.34f,.17f);
        actor=new GameObject("Alternate");
        alt.Assemble(actor);
        RelaxStance(actor.transform);
        height=alt.heightCm*.01f;
        VerifyMesh(actor.GetComponentsInChildren<SkinnedMeshRenderer>(),"Alternate");
        Shot("Alternate",16);
        Shot("AlternateFull",13,true);
        Release(actor);
        Object.DestroyImmediate(alt);
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-studioReview")>=0)
            PlayerStudioWindow.VerifyPreview(settings,Path.Combine(output,"Checks"));
        Debug.Log("Studio captures complete");
    }
}
