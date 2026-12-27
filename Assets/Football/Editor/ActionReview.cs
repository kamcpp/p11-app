using System;
using System.IO;
using System.Collections;
using System.Linq;
using UnityEngine;
using Kind=MatchFeed.ContactKind;
using Object=UnityEngine.Object;

// Evaluate the same generated lineup and presentation layers as Matchday.
public static class ActionReview
{
    const int Rate=30;
    sealed class CameraRig : IDisposable
    {
        readonly Camera camera;
        readonly PresentationLens lens;
        readonly RenderTexture surface=new RenderTexture(864,486,24){antiAliasing=4};
        readonly Texture2D pixels=new Texture2D(864,486,TextureFormat.RGB24,false);
        readonly string output;
        public CameraRig(Camera camera,string output)
        {
            this.output=output;
            this.camera=camera;
            lens=camera.GetComponent<PresentationLens>();
            surface.Create();
            camera.targetTexture=surface;
            camera.aspect=16f/9f;
        }
        public void Frame(string label,int index,Vector3 focus,Vector3 offset)
        {
            camera.transform.SetPositionAndRotation(focus+offset,Quaternion.LookRotation(-offset));
            camera.fieldOfView=24;
            if(lens) lens.Focus(offset.magnitude,true,false);
            var active=RenderTexture.active;
            camera.Render();
            RenderTexture.active=surface;
            pixels.ReadPixels(new Rect(0,0,864,486),0,0,false);
            RenderTexture.active=active;
            File.WriteAllBytes(Path.Combine(output,$"{label}-{index:0000}.jpg"),pixels.EncodeToJPG(94));
        }
        public void Dispose()
        {
            camera.targetTexture=null;
            surface.Release();
            Object.DestroyImmediate(pixels);
            Object.DestroyImmediate(surface);
        }
    }

    internal static IEnumerable Replay(MatchDirector game,MatchFeed feed,Camera camera,string output)
    {
        var lineup=Enumerable.Range(0,22).Select(i=>game.transform.Find((i<11?"Home ":"Away ")+(i%11+1))
            .GetComponent<FootballerVisual>()).ToArray();
        // Name, first frame, count, zero-based player, camera bearing relative to the team.
        var shots=new (string label,int first,int count,int slot,float angle)[]{
            ("Slide",151,72,12,76),("Tackle",420,60,6,56),
            ("Scoop",1376,84,11,45),("Throw",1720,60,4,0),
            ("Strike",2595,54,20,65),("Dive",2623,66,0,-12),
            ("Goal",2654,72,20,45),("Parry",4153,33,0,22),
            ("Corner",4230,60,19,-34),("Clear",4291,60,3,44),
            ("Control",5256,54,17,-56),("Catch",5329,78,0,38),
            ("Block",6897,72,0,-20),("Second",6969,27,0,14),
            ("Save",8256,81,0,-32)
        };
        bool samples=Array.IndexOf(Environment.GetCommandLineArgs(),"-studioSamples")>=0;
        using var rig=new CameraRig(camera,output);
        using var motion=MotionReview.Open(output);
        int count=Mathf.RoundToInt(feed.Duration*Rate);
        for(int tick=0;tick<count;tick++)
        {
            game.ShowMoment(tick/(float)Rate,1f/Rate);
            foreach(var v in lineup) MotionReview.Record(motion,v,v.name,tick);
            foreach(var shot in shots)
            {
                int frame=tick-shot.first;
                if(frame<0 || frame>=shot.count || (samples && frame%5!=0)) continue;
                var subject=lineup[shot.slot].transform;
                var focus=Vector3.Lerp(subject.position,subject.Find("Pelvis").position,.56f);
                focus.y=.98f;
                var view=Quaternion.Euler(0,shot.angle,0)*Vector3.right*((shot.slot<11)==(tick<4502)?1:-1);
                rig.Frame(shot.label,frame,focus,view*6.6f+Vector3.up*1.35f);
            }
            if(tick%100==0) yield return null;
        }
        Debug.Log($"Reviewed {count} match frames with {lineup.Length} players.");
    }

    // Isolate both sides and different catching heights independently of the
    // events that happened to be present in a particular match.
    public static void Drills()
    {
        var camera=PlayerStudioReview.LibraryCamera();
        camera.orthographic=false;
        camera.tag="MainCamera";
        camera.farClipPlane=65;
        QualitySettings.shadowDistance=16;
        var shadows=new GameObject("Contact").AddComponent<BootContactShadows>();
        shadows.Initialize(shadows.transform,20,20);
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.14f,.19f,.205f);
        var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.localScale=Vector3.one*8;
        floor.transform.position=Vector3.down*.005f;
        var surface=new Material(Shader.Find("Standard")){color=new Color(.116f,.23f,.23f)};
        surface.SetFloat("_Glossiness",0);
        floor.GetComponent<MeshRenderer>().sharedMaterial=surface;
        for(int j=-4;j<=4;j++)
        {
            var stripe=GameObject.CreatePrimitive(PrimitiveType.Cube);
            stripe.transform.localScale=new Vector3(j==0?.035f:.18f,.002f,j==0?7.32f:.03f);
            stripe.transform.position=new Vector3(-.72f,-.004f,j);
        }
        var ball=FootballerVisual.ReviewBall(null);
        var recipe=ScriptableObject.CreateInstance<PlayerStudio>();
        var output=PlayerStudioReview.Output;
        bool samples=Array.IndexOf(Environment.GetCommandLineArgs(),"-studioSamples")>=0;
        using var rig=new CameraRig(camera,output);
        using var motion=MotionReview.Open(output);
        foreach(var trial in new[]{"Ready","Shuffle","Close","Ground","Left","Right","Chest","Claim","Carry",
            "Standing","LowL","LowR","HighL","HighR","Short","Long","Punt","Header","Jump"})
        {
            bool header=trial=="Header" || trial=="Jump";
            bool dive=trial.StartsWith("Low") || trial.StartsWith("High");
            bool parry=dive || trial=="Standing";
            bool set=trial=="Ready" || trial=="Shuffle" || trial=="Close";
            bool release=trial=="Short" || trial=="Long" || trial=="Punt";
            float sign=trial.EndsWith("L") || trial=="Left" ? -1 : 1;
            float lateral=dive ? 1.68f : trial=="Standing" ? .48f : trial=="Left" || trial=="Right" ? .63f : 0;
            float height=trial=="Header"?1.72f:trial=="Jump"?1.99f:trial=="Claim"?1.95f:
                trial.StartsWith("High")?1.57f:trial.StartsWith("Low")?.33f:
                trial=="Ground" || trial=="Left" || trial=="Right"?.11f:1.28f;
            var target=new Vector3(header?.34f:dive?.28f:.48f,height,-lateral*sign);
            var actor=new GameObject(trial);
            new SquadRecipe(11081).Fill(recipe,header?5:1,true);
            recipe.Assemble(actor);
            actor.GetComponent<SkinnedMeshRenderer>().forceMatrixRecalculationPerRender=true;
            var v=actor.GetComponent<FootballerVisual>();
            shadows.SetPlayers(new[]{v});
            var finish=new GoalFinish(floor.transform,105f);
            var frame=new MatchFeed.Frame{authoritativeBall=true,players=new MatchFeed.PlayerPose[1]};
            var pos=Vector3.zero;
            ball.gameObject.SetActive(!set);
            for(int i=-18;i<75;i++)
            {
                float t=(i-25)/(float)Rate;
                float time=Mathf.Max(0,i/(float)Rate);
                float speed=Mathf.Sin(time*2.52f)*2.65f;
                var velocity=trial=="Shuffle"?Vector3.back*speed:trial=="Close"?Vector3.right*speed:
                    trial=="Carry"?Vector3.right*Mathf.SmoothStep(0,1.8f,Mathf.Clamp01(2*t)):Vector3.zero;
                pos+=velocity/Rate;
                var p=new MatchFeed.PlayerPose{position=pos,velocity=velocity,facing=Vector3.right,keeper=!header,
                    handPoint=target,headerPoint=target,contactPoint=target,contactAge=t};
                float age=t-.9f;
                var delivery=new Vector3(.50f,trial=="Punt"?.4f:trial=="Long"?1.47f:.91f,-.17f);
                if(set) frame.ball=new Vector3(6, .11f, Mathf.Sin(time*3)*2.2f);
                else if(t<0)
                {
                    frame.ball=target+Vector3.right*(-t*8);
                    if(header) p.headerIn=t>=-.24f?-t:0;
                    else if(t>=-.30f) {p.handIn=-t;p.upcomingHand=parry?Kind.HandParry:Kind.HandHold;}
                }
                else if(parry || header)
                {
                    p.contactKind=header?Kind.Header:Kind.HandParry;
                    frame.ball=target+new Vector3(header?7:2,2f,header?2:-sign*7)*t;
                    frame.ball.y=Mathf.Max(.11f,frame.ball.y-4.905f*t*t);
                }
                else if(!release || age<0)
                {
                    p.possession=true;
                    p.contactKind=Kind.HandHold;
                    frame.ball=pos+new Vector3(.37f,1.22f,0);
                    p.contactPoint=frame.ball;p.contactAge=0;
                    if(release && age>=-.30f)
                    {
                        p.kickPoint=delivery;p.kickIn=-age;p.kickDirection=Vector3.right;
                        p.upcomingKick=trial=="Punt"?Kind.FootRelease:Kind.None;
                        p.kickSampleFacing=Vector3.right;
                    }
                }
                else
                {
                    p.contactKind=trial=="Punt"?Kind.FootRelease:Kind.HandRelease;
                    p.contactAge=age;p.contactPoint=delivery;p.kickDirection=Vector3.right;
                    frame.ball=delivery+new Vector3(trial=="Short"?5:12,trial=="Short"?0:5,0)*age;
                    frame.ball.y=Mathf.Max(.11f,frame.ball.y-4.905f*age*age);
                }
                frame.players[0]=p;
                frame.matchSeconds=(i+18)/(float)Rate;
                var shown=finish.Present(frame,0);
                v.SetMatchContext(shown,0);
                p=shown.players[0];
                v.SetBallContext(shown.ball,p.contactKind,p.contactPoint,p.contactAge,i==-18);
                finish.SetKeeperReaction(0,v);
                if(dive) v.SetGoalAttempt(Vector3.back*sign,-1,height,height,Vector3.zero,Vector3.zero,
                    .267f,lateral,t+.267f,t+.45f,1);
                v.Pose(pos,p.facing,velocity,0,p.possession,0,1f/Rate);
                if(i<0)continue;
                MotionReview.Record(motion,v,trial,i);
                if((i==25 && !set && !header) || (i==52 && release && trial!="Punt"))
                {
                    float Pad(string side)
                    {
                        var wrist=actor.transform.Find($"Pelvis/Spine/{side} shoulder/{side} elbow/{side} wrist");
                        return Vector3.Distance(wrist.TransformPoint(0,-.074f,.004f),shown.ball);
                    }
                    Debug.Log(FormattableString.Invariant($"Palm centers {trial} {i} {Pad("L"):F4} {Pad("R"):F4}"));
                }
                if(samples && i%5!=0) continue;
                ball.position=shown.ball;
                var focus=Vector3.up*1.03f+(dive?Vector3.back*sign*.95f:pos);
                rig.Frame(trial,i,focus,dive?new Vector3(6.6f,1.04f,.25f):new Vector3(5,1.04f,header?4.6f:2.96f));
            }
            Object.DestroyImmediate(actor);
        }
        foreach(string name in new[]{"Shoulder","Foul","Marked"})
            Pair(name,rig,ball,shadows,motion,samples);
        Object.DestroyImmediate(recipe);
    }

    // One ball owner or header cue. The marker reacts to the same frame
    // without receiving a second, fictitious touch.
    static void Pair(string name,CameraRig rig,Transform ball,BootContactShadows shadows,
        StreamWriter motion,bool samples)
    {
        bool aerial=name=="Marked",foul=name=="Foul";
        var team=new FootballerVisual[2];
        var frame=new MatchFeed.Frame{players=new MatchFeed.PlayerPose[2],authoritativeBall=true};
        for(int j=0;j<2;j++)
        {
            var actor=new GameObject(name+j);
            var player=ScriptableObject.CreateInstance<PlayerStudio>();
            new SquadRecipe(j==0?11081:22073).Fill(player,j==0?9:4,true);
            player.AssembleStarter(actor,j==1);
            team[j]=actor.GetComponent<FootballerVisual>();
            actor.GetComponent<SkinnedMeshRenderer>().forceMatrixRecalculationPerRender=true;
            Object.DestroyImmediate(player);
        }
        shadows.SetPlayers(team);
        var previous=new Vector3[2];
        for(int i=-15;i<75;i++)
        {
            float t=(i-30)/(float)Rate;
            float Step(float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
            float close=Step(-.71f,0)*(1-Step(.04f,.68f));
            var lane=Vector3.right;
            var center=lane*(aerial?-.42f*(1-Step(-.9f,-.2f)):foul?Mathf.Min(0,t)*2.1f:t*2.7f);
            var point=new Vector3(.32f,1.96f,.065f);
            frame.matchSeconds=(i+15)/(float)Rate;
            frame.ball=aerial?point+new Vector3(Mathf.Abs(t)*6, t<0?-1.4f*t:-.80f*t, .8f*t):
                center+new Vector3(.49f,.11f,.16f);
            if(foul && i>=30) frame.restart=new MatchFeed.RestartState{kind=MatchFeed.RestartKind.Direct,
                cause=MatchFeed.RestartCause.ContactFoul,victim=0,offender=1,age=t,tick=45,point=center};
            for(int j=0;j<2;j++)
            {
                var pos=center;
                if(j==1)pos+=new Vector3(-.25f+.18f*close+(foul?.82f*Step(0,.55f):0),0,-1.16f+.64f*close);
                var p=new MatchFeed.PlayerPose{team=j,position=pos,facing=lane,velocity=i==-15?Vector3.zero:(pos-previous[j])*Rate,
                    possession=j==0 && !aerial && !(foul && i>=30),contactAge=-1,kickIn=-1};
                if(aerial && j==0)
                {
                    p.headerPoint=point;p.contactPoint=point;
                    if(t<0 && t>=-.24f)p.headerIn=-t;
                    if(t>=0){p.contactKind=Kind.Header;p.contactAge=t;}
                }
                frame.players[j]=p;
                previous[j]=pos;
            }
            for(int j=0;j<2;j++)
            {
                var p=frame.players[j];
                team[j].SetMatchContext(frame,j);
                team[j].SetBallContext(frame.ball,p.contactKind,p.contactPoint,p.contactAge,i==-15);
                team[j].Pose(p.position,p.facing,p.velocity,0,p.possession,0,1f/Rate);
            }
            FootballerVisual.ResolveShoulderContests(frame,team,1f/Rate,i==-15);
            if(i<0)continue;
            for(int j=0;j<2;j++) MotionReview.Record(motion,team[j],name+j,i);
            if(samples && i%5!=0)continue;
            ball.position=frame.ball;
            rig.Frame(name,i,center+new Vector3(.10f,1f,-.30f),new Vector3(6f,1.56f,2.38f));
        }
        foreach(var v in team) Object.DestroyImmediate(v.gameObject);
    }
}
