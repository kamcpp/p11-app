using System;
using System.IO;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

// 9 seconds from the bundled 11v11 replay at its recorded playback rate.
public static class PlayerStudioReplay
{
    const string Key="PlayerStudio.Replay";
    const int Rate=30, Count=9*Rate;
    static IEnumerator work;

    public static void Capture()
    {
        EditorSceneManager.OpenScene("Assets/Football/Scenes/Matchday.unity");
        SessionState.SetBool(Key,true);
        EditorApplication.isPlaying=true;
    }

    [InitializeOnLoadMethod]
    static void Register()
    {
        EditorApplication.playModeStateChanged+=state=>{
            if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
            SessionState.EraseBool(Key);
            work=Frames();
            EditorApplication.update+=Advance;
        };
    }

    static void Advance()
    {
        try
        {
            if(work.MoveNext()) return;
            EditorApplication.update-=Advance;
            EditorApplication.Exit(0);
        }
        catch(Exception ex)
        {
            Debug.LogException(ex);
            EditorApplication.update-=Advance;
            EditorApplication.Exit(1);
        }
    }

    // Reproduce the long stride and inspect the same skinned pose in clay.
    static void CheckStride(Camera camera,SkinnedMeshRenderer player,string output)
    {
        var original=player.sharedMaterial;
        var clay=new Material(Shader.Find("Standard")){color=new Color(.65f,.59f,.52f)};
        clay.SetFloat("_Glossiness",.16f);
        try
        {
            var focus=player.transform.position+Vector3.up*1.04f;
            void Shot(Vector3 offset,string name)
            {
                camera.transform.SetPositionAndRotation(focus+offset,Quaternion.LookRotation(-offset));
                camera.fieldOfView=13;
                camera.GetComponent<PresentationLens>().Focus(offset.magnitude,true,false);
                player.sharedMaterial=original;
                FootballerAppearanceReview.Save(camera,1440,1080,output,name);
                player.sharedMaterial=clay;
                FootballerAppearanceReview.Save(camera,1440,1080,output,name+"Clay");
            }
            Shot(new Vector3(-3.52f,.84f,1.68f),"StrideDetail");
            Shot(new Vector3(.82f,.47f,3.8f),"StrideReverse");
            focus=player.transform.position+Vector3.up*.702f;
            Shot(new Vector3(-3.52f,.84f,1.68f),"StrideLegs");
            Shot(new Vector3(3.41f,.53f,-1.62f),"StrideLegsRear");
        }
        finally
        {
            player.sharedMaterial=original;
            Object.Destroy(clay);
        }
    }

    // Measure the extra cloth travel at the material rim, independently
    // of whole-player movement and hip rotation. All rim vertices have
    // full thigh weight, so their displacement lengths survive skinning.
    sealed class FabricCheck
    {
        readonly int[] modes;
        readonly Vector3[][] offsets;
        readonly Vector3[] displacement;
        readonly float[] weights;
        readonly int[] side;
        readonly float mm;

        public FabricCheck(SkinnedMeshRenderer player,StreamWriter output)
        {
            var mesh=player.sharedMesh;
            mm=player.transform.lossyScale.x*1000;
            modes=Enumerable.Range(0,mesh.blendShapeCount)
                .Where(i=>mesh.GetBlendShapeName(i).Contains(" fabric ")).ToArray();
            if(modes.Length!=12) throw new InvalidDataException("Incomplete shorts dynamics.");
            var uv=new System.Collections.Generic.List<Vector4>();
            mesh.GetUVs(0,uv);
            var rim=Enumerable.Range(0,uv.Count).Where(i=>uv[i].w==6 && uv[i].y==0).ToArray();
            if(rim.Length==0) throw new InvalidDataException("Missing shorts hem.");
            side=rim.Select(i=>uv[i].z<0?0:1).ToArray();
            displacement=new Vector3[rim.Length];
            weights=new float[modes.Length];
            offsets=new Vector3[modes.Length][];
            var delta=new Vector3[mesh.vertexCount];
            for(int j=0;j<modes.Length;j++)
            {
                mesh.GetBlendShapeFrameVertices(modes[j],0,delta,null,null);
                for(int i=0;i<delta.Length;i++)
                {
                    if(delta[i].sqrMagnitude>0 && (uv[i].w!=6 || uv[i].y>=222 || Mathf.Abs(uv[i].x)>=.985f))
                        throw new InvalidDataException("Fabric motion outside free panel.");
                }
                offsets[j]=rim.Select(i=>delta[i]).ToArray();
            }
            output.WriteLine("frame,leftPeakMm,rightPeakMm,"+string.Join(",",modes.Select(mesh.GetBlendShapeName)));
        }

        public void Sample(SkinnedMeshRenderer player,StreamWriter output,int frame)
        {
            Array.Clear(displacement,0,displacement.Length);
            for(int j=0;j<modes.Length;j++)
            {
                float w=weights[j]=player.GetBlendShapeWeight(modes[j]);
                if(!float.IsFinite(w) || Mathf.Abs(w)>100) throw new InvalidDataException("Invalid cloth weight.");
                for(int i=0;i<displacement.Length;i++) displacement[i]+=offsets[j][i]*(.01f*w);
            }
            Vector2 peak=Vector2.zero;
            for(int i=0;i<displacement.Length;i++)
                peak[side[i]]=Mathf.Max(peak[side[i]],mm*displacement[i].magnitude);
            output.Write(FormattableString.Invariant($"{frame},{peak.x:F3},{peak.y:F3}"));
            foreach(float w in weights) output.Write(FormattableString.Invariant($",{w:F3}"));
            output.WriteLine();
        }
    }

    static IEnumerator Frames()
    {
        string output=PlayerStudioReview.Output;
        bool samples=Array.IndexOf(Environment.GetCommandLineArgs(),"-studioSamples")>=0;
        bool legs=Array.IndexOf(Environment.GetCommandLineArgs(),"-studioLegs")>=0;
        bool fit=Array.IndexOf(Environment.GetCommandLineArgs(),"-studioFit")>=0;
        var game=Object.FindAnyObjectByType<MatchDirector>();
        game.ManualPlayback=true;
        var feed=game.GetComponent<MatchFeed>();
        var flags=Environment.GetCommandLineArgs();
        int fixture=Array.IndexOf(flags,"-studioSquadRecording");
        bool both=fixture>=0;
        var recording=both?new TextAsset(File.ReadAllText(flags[fixture+1])):Resources.Load<TextAsset>("BaselineMatch");
        feed.SelectRecordingForCapture(recording);
        if(both) Object.Destroy(recording);
        var camera=game.MatchCamera;
        const float dt=1f/Rate;
        const float start=175.8f;
        game.ShowMoment(start-1,dt);
        var actor=game.transform.Find("Home 3");
        var ball=game.transform.Find("Match ball · 32 bonded panels");
        var hip=actor.Find("Pelvis");
        var head=actor.Find("Pelvis/Spine/Neck/Head");
        var block=new MaterialPropertyBlock();
        var player=actor.GetComponent<SkinnedMeshRenderer>();
        player.GetPropertyBlock(block);
        bool serrano=Array.IndexOf(Environment.GetCommandLineArgs(),"-footballSerrano")>=0;
        bool squad=both || Array.IndexOf(Environment.GetCommandLineArgs(),"-footballSquadSeed")>=0;
        if(squad)
        {
            var args=Environment.GetCommandLineArgs();
            for(int side=0;side<(both?2:1);side++)
            {
                var recipe=new SquadRecipe(int.Parse(args[both?fixture+2+side:Array.IndexOf(args,"-footballSquadSeed")+1]));
                var expected=ScriptableObject.CreateInstance<PlayerStudio>();
                var kit=new MaterialPropertyBlock();
                for(int n=1;n<=11;n++)
                {
                    var member=game.transform.Find((side==0?"Home ":"Away ")+n)?.GetComponent<SkinnedMeshRenderer>();
                    if(!member || member.sharedMesh.name!="Atlas generated "+n)
                        throw new InvalidDataException($"Missing generated starter {n} on team {recipe.Seed}. Found {member?.sharedMesh?.name}");
                    member.GetPropertyBlock(kit);
                    recipe.Fill(expected,n,true);
                    var mix=expected.identity.blend;
                    var ids=mix.sources;
                    if(!mix.IsValid || kit.GetVector("_SourceIds")!=new Vector4(ids.x,ids.y,ids.z,0) ||
                        !kit.GetTexture("_Portrait0") || !kit.GetTexture("_Portrait1") || !kit.GetTexture("_Portrait2") ||
                        kit.GetVector("_SkullMix")!=mix.skull || kit.GetVector("_OrbitMix")!=mix.eyes ||
                        kit.GetVector("_NoseMix")!=mix.nose || kit.GetVector("_LipMix")!=mix.mouth)
                        throw new InvalidDataException("Incorrect face blend for team "+recipe.Seed+" shirt "+n);
                    var print=kit.GetVector("_SquadKit");
                    if(print.x!=n || print.y!=(n==1?1:0) || print.z!=side)
                        throw new InvalidDataException("Incorrect kit for team "+recipe.Seed+" shirt "+n);
                }
                Object.Destroy(expected);
                Debug.Log($"Verified face weights and kits for 11 starters on team {recipe.Seed}.");
            }
        }
        if(serrano &&
           (!player.sharedMesh.name.StartsWith("Ivo Serrano") ||
            player.sharedMaterial.shader.name!="FootballPrompt/Serrano" ||
            !player.sharedMaterial.GetTexture("_Sheet") || !player.sharedMaterial.GetTexture("_Kit") ||
            !player.sharedMaterial.GetTexture("_Jersey") || !player.sharedMaterial.GetTexture("_Dermis") ||
            !player.sharedMaterial.GetTexture("_Arm") ||
            !player.sharedMaterial.GetTexture("_LowerKit")))
            throw new InvalidDataException("Serrano's mesh or surfaces are missing from the match.");
        if(block.GetVector("_StudioSkin").x<=0 || game.GetComponentsInChildren<FootballerVisual>()
            .Count(f=>f.transform.parent==game.transform && (f.name.StartsWith("Home ") || f.name.StartsWith("Away ")))!=22)
            throw new InvalidDataException("Expected 22 players with the custom Atlas 3.");
        foreach(var skin in game.GetComponentsInChildren<SkinnedMeshRenderer>())
            skin.forceMatrixRecalculationPerRender=true;
        if(Array.IndexOf(flags,"-actionReview")>=0)
        {
            foreach(var pause in ActionReview.Replay(game,feed,camera,output)) yield return pause;
            yield break;
        }
        for(int i=-Rate;i<0;i++) game.ShowMoment(start+i*dt,dt);
        if(!samples) game.BeginAudioCapture(Count,Rate);
        // Optional capture-only spatial sampling. Gameplay resolution stays unchanged.
        bool supersample=Array.IndexOf(Environment.GetCommandLineArgs(),"-studioSupersample")>=0;
        int scale=supersample?2:1;
        var target=new RenderTexture(1600*scale,900*scale,24,RenderTextureFormat.ARGB32)
            {antiAliasing=4,filterMode=FilterMode.Bilinear};
        target.Create();
        var resolved=supersample ? new RenderTexture(1600,900,0,RenderTextureFormat.ARGB32) : target;
        if(supersample) resolved.Create();
        var pixels=new Texture2D(resolved.width,resolved.height,TextureFormat.RGB24,false);
        camera.targetTexture=target;
        camera.aspect=16f/9f;
        bool trace=Array.IndexOf(flags,"-motionTrace")>=0;
        using var motion=trace?MotionReview.Open(output):null;
        var lineup=trace?game.GetComponentsInChildren<FootballerVisual>().Where(v=>v.transform.parent==game.transform &&
            (v.name.StartsWith("Home ") || v.name.StartsWith("Away "))).ToArray():null;
        using var log=new StreamWriter(Path.Combine(output,"replay.csv"));
        log.WriteLine("frame,seconds,playerX,playerZ,ballX,ballZ");
        var corrections=serrano && fit ? Enumerable.Range(0,player.sharedMesh.blendShapeCount)
            .Where(i=>player.sharedMesh.GetBlendShapeName(i).Contains(" shorts ")).ToArray() : Array.Empty<int>();
        if(serrano && fit && corrections.Length!=4)
            throw new InvalidDataException("Expected lift and extension for both legs.");
        var peaks=new float[corrections.Length];
        using var fabricLog=serrano && fit ? new StreamWriter(Path.Combine(output,"fabric.csv")) : null;
        var fabric=fabricLog!=null ? new FabricCheck(player,fabricLog) : null;
        using var arms=serrano && fit ? new StreamWriter(Path.Combine(output,"arms.csv")) : null;
        arms?.WriteLine("frame,side,flexDegrees,shoulderToWristM,wristAboveHipM,wristForwardM,elbowWidthM,wristWidthM");
        var wrists=arms==null ? null : new[]{
            hip.Find("Spine/L shoulder/L elbow/L wrist"),hip.Find("Spine/R shoulder/R elbow/R wrist")};
        if(wrists!=null && wrists.Any(w=>!w))
            throw new InvalidDataException("Serrano's arm joints are missing.");
        for(int i=0;i<Count;i++)
        {
            float t=start+i*dt;
            game.ShowMoment(t,dt);
            if(trace) foreach(var v in lineup) MotionReview.Record(motion,v,v.name,i);
            fabric?.Sample(player,fabricLog,i);
            if(arms!=null)
            {
                foreach(var wrist in wrists)
                {
                    var elbow=wrist.parent;
                    var shoulder=elbow.parent;
                    var upper=elbow.position-shoulder.position;
                    var lower=wrist.position-elbow.position;
                    float flex=Vector3.Angle(upper,lower);
                    if(!float.IsFinite(flex) || Mathf.Abs(upper.magnitude/actor.lossyScale.y-.281f)>.0001f ||
                        Mathf.Abs(lower.magnitude/actor.lossyScale.y-.233f)>.0001f)
                        throw new InvalidDataException($"Invalid arm lengths at frame {i} on {wrist.name}");
                    var reach=wrist.position-shoulder.position;
                    var height=wrist.position.y-hip.position.y;
                    float forward=Vector3.Dot(reach,actor.forward);
                    var spine=shoulder.parent;
                    float Width(Transform joint)=>Mathf.Abs(Vector3.Dot(joint.position-spine.position,spine.right));
                    arms.WriteLine(FormattableString.Invariant($"{i},{wrist.name[0]},{flex:F2},{reach.magnitude:F4},{height:F4},{forward:F4},{Width(elbow):F4},{Width(wrist):F4}"));
                }
            }
            for(int j=0;j<corrections.Length;j++)
            {
                float weight=player.GetBlendShapeWeight(corrections[j]);
                if(!float.IsFinite(weight) || weight<0 || weight>100)
                    throw new InvalidDataException("Invalid shorts pose weight at frame "+i);
                peaks[j]=Mathf.Max(peaks[j],weight);
            }
            if(samples && i%10!=0 && i!=164 && !(fit && ((i>=141 && i<=154) || (i>=223 && i<=233)))) continue;
            var at=actor.position;
            var focus=at+Vector3.up*.99f;
            Vector3 offset;
            float fov;
            if(squad && i<141)
            {
                focus+=.45f*(ball.position-at);
                offset=new Vector3(7f,13f,-23f);
                fov=39f;
            }
            else if(i<78)
            {
                focus+=.21f*(ball.position-at);
                offset=new Vector3(5.1f,4.0f,10.3f);
                fov=32f;
            }
            else if(i<141)
            {
                focus+=Vector3.up*.54f;
                offset=new Vector3(1.47f,.056f,-.96f);
                fov=29f;
            }
            else if(i<195)
            {
                offset=new Vector3(4.95f,1.35f,-4.5f);
                fov=25f;
            }
            else
            {
                offset=new Vector3(-4.4f,1.05f,2.1f);
                fov=32f;
            }
            camera.transform.SetPositionAndRotation(focus+offset,Quaternion.LookRotation(-offset));
            camera.fieldOfView=fov;
            camera.GetComponent<PresentationLens>().Focus(offset.magnitude,true,false);
            if(!samples) game.CaptureAudioFrame(i,Rate);
            EditorApplication.QueuePlayerLoopUpdate();
            yield return null;
            camera.Render();
            var active=RenderTexture.active;
            if(supersample) Graphics.Blit(target,resolved);
            RenderTexture.active=resolved;
            pixels.ReadPixels(new Rect(0,0,resolved.width,resolved.height),0,0,false);
            pixels.Apply(false,false);
            RenderTexture.active=active;
            File.WriteAllBytes(Path.Combine(output,$"{i:D4}.jpg"),pixels.EncodeToJPG(96));
            // Optional low tracking shot of the same play, after the match
            // camera has rendered. Do not advance the simulation or audio.
            if(legs && i>=195 && i<255)
            {
                var center=hip.position+Vector3.down*.24f;
                var view=new Vector3(-3.52f,.84f,1.68f);
                camera.transform.SetPositionAndRotation(center+view,Quaternion.LookRotation(-view));
                camera.fieldOfView=14.75f;
                camera.GetComponent<PresentationLens>().Focus(view.magnitude,true,false);
                FootballerAppearanceReview.Save(camera,1440,1080,output,"Legs"+(i-195).ToString("D3"));
                camera.targetTexture=target;
            }
            if(fit && i==228)
            {
                CheckStride(camera,player,output);
                camera.targetTexture=target;
            }
            if(i==220 || i==235)
            {
                var aim=head.position+Vector3.up*.034f;
                var side=new Vector3(-1.46f,.11f,.86f);
                camera.transform.SetPositionAndRotation(aim+side,Quaternion.LookRotation(-side));
                camera.fieldOfView=21;
                camera.GetComponent<PresentationLens>().Focus(side.magnitude,true,false);
                FootballerAppearanceReview.Save(camera,1920,1080,output,"Run"+i);
                camera.targetTexture=target;
            }
            log.WriteLine(FormattableString.Invariant($"{i},{t:F3},{at.x:F3},{at.z:F3},{ball.position.x:F3},{ball.position.z:F3}"));
        }
        for(int j=0;j<corrections.Length;j++)
            Debug.Log($"Peak {player.sharedMesh.GetBlendShapeName(corrections[j])} weight {peaks[j]:F1}");
        if(!samples) game.SaveAudioCapture(Path.Combine(output,"Pitch.wav"));
        camera.targetTexture=null;
        if(supersample)
        {
            resolved.Release();
            Object.Destroy(resolved);
        }
        target.Release();
        Object.Destroy(target);
        Object.Destroy(pixels);
        Debug.Log("Studio replay verified and captured");
    }
}
