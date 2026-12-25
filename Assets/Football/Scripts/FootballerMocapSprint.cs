using UnityEngine;

public sealed partial class FootballerVisual
{
    SquadSprintMotion mocapSprint;
    SquadSprintMotion.Pose sprintPose;
    float mocapSprintWeight, mocapCarryBlend, mocapSpace;
    bool mocapInterrupted;

#if UNITY_EDITOR
    public void ReviewSprint(AtlasMatchPlayer source)
    {
        mocapSpace=1;
        UseMocapSprint(SquadSprintMotion.For(source,source));
    }
    public Vector2 ReviewCycle => new Vector2(phase,MocapPoseWeight);
#endif

    internal void UseMocapSprint(SquadSprintMotion motion)
    {
        if (!keeper && !official && !AtlasFootwork) mocapSprint = motion;
    }

    void ReadMocapSprint(MatchFeed.Frame frame, MatchFeed.PlayerPose player)
    {
        if (mocapSprint == null) return;
        mocapInterrupted = frame.restart.Active || player.slideTackle.valid || player.tackleLoss.valid || ReactingToFoul;
        mocapSpace = 1f;
        if (player.controlPreview.AtTime(frame.matchSeconds))
            mocapSpace *= Ease(.16f,.37f,player.controlPreview.remaining);
        bool knockOn=player.knockOnPreview.AtTime(frame.matchSeconds) &&
            player.knockOnPreview.tick+1==player.touchPreview.tick;
        if (player.touchPreview.AtTime(frame.matchSeconds) && !knockOn)
            mocapSpace *= Ease(.16f,.37f,player.touchPreview.remaining);
        if (player.tacklePreview.AtTime(frame.matchSeconds))
            mocapSpace *= Ease(.16f,.38f,player.tacklePreview.remaining);
    }

    void AdvanceMocapSprint(float speed, bool possession, bool reset, float dt)
    {
        if (mocapSprint == null) return;
        mocapCarryBlend = Mathf.Lerp(mocapCarryBlend,possession?1f:0f,reset?1f:Damp(13f,dt));
        if (mocapInterrupted)
        {
            mocapSprintWeight=0f;
            return;
        }
        float value = Ease(3.5f,4.75f,speed) * Ease(.69f,.93f,localTravel.z) * mocapSpace;
        value *= (1f-Ease(76f,155f,Mathf.Abs(steeringSpeed))) * (1f-Ease(.24f,.61f,braking));
        value *= 1f-Ease(.12f,.46f,Mathf.Max(shield,press));
        // Give the receiving step and its first touch time to complete before
        // the carrying cycle takes over on a newly claimed ball.
        value *= possession ? Ease(.955f,.983f,mocapCarryBlend) :
            Ease(.94f,2.1f,Vector3.Distance(transform.position,worldBall));
        if (plannedKick != MatchFeed.ContactKind.None && plannedIn >= 0f)
            value *= Ease(.19f,.44f,plannedIn);
        bool recentAction=cue != MatchFeed.ContactKind.None && cue != MatchFeed.ContactKind.DribbleTap && cueAge>=0f;
        if (recentAction) value*=Ease(.12f,.34f,cueAge);
        if (recentAction && cueAge<.12f)
        {
            mocapSprintWeight=0f;
            return;
        }
        mocapSprintWeight = reset ? value : Mathf.MoveTowards(mocapSprintWeight,value,dt*(value<mocapSprintWeight?8f:4.7f));
    }

    float MocapPoseWeight => mocapSprintWeight * (1f-Mathf.Clamp01(Mathf.Max(Mathf.Max(passWeight,shotWeight),
        Mathf.Max(cushionWeight,Mathf.Max(slideWeight,Mathf.Max(tackleWeight,tackleRecovery))))));

    void PoseMocapSprintBody()
    {
        if (mocapSprintWeight <= .001f) return;
        // Share phase with match contact planning so an entry into the capture
        // preserves which boot is supporting the runner.
        sprintPose = mocapSprint.Sample(phase,mocapCarryBlend);
        float weight = MocapPoseWeight;
        if (weight <= .001f) return;
        var baselineHead = Quaternion.Inverse(transform.rotation)*head.rotation;
        Vector3 pelvis=sprintPose.pelvis;
        pelvis.y=Mathf.Lerp(mocapSprint.PelvisHeight,pelvis.y,.83f)-.035f*mocapCarryBlend;
        hips.localPosition = Vector3.Lerp(hips.localPosition,pelvis,weight);
        // The source is an accelerating sprint. Keep some of the upright
        // jogging posture until the runner actually drives up to that speed.
        float effort=Ease(3.9f,6.9f,move);
        var rise=Quaternion.Euler(-Mathf.Lerp(11f,5.5f,effort)+1.55f*Mathf.Cos(startWind),0,0);
        hips.localRotation = Quaternion.Slerp(hips.localRotation,sprintPose.hips,weight);
        chest.localRotation = Quaternion.Slerp(chest.localRotation,Quaternion.Inverse(hips.localRotation)*rise*sprintPose.chest,weight);
        neck.localRotation = Quaternion.Slerp(neck.localRotation,Quaternion.identity,weight*.8f);
        // Retain a glance toward play without borrowing the procedural stride's head bob.
        var glance = Quaternion.Euler(0,Mathf.Clamp(gazeYaw+runningGlance,-55f,55f)*.85f,0);
        head.rotation = transform.rotation*Quaternion.Slerp(baselineHead,glance*sprintPose.head,weight);
    }

    void PoseMocapSprintArm(int side)
    {
        float weight = MocapPoseWeight;
        if (weight <= .001f) return;
        var arm = arms[side];
        var sample = side==0?sprintPose.left:sprintPose.right;
        // Introduce the arm drive progressively through the speed transition.
        weight*=Mathf.Lerp(.43f,.82f,Ease(3.85f,6.5f,move))+.055f*Mathf.Sin(startWind);
        var upper = Quaternion.Slerp(arm.upper.rotation,transform.rotation*sample.upperArm,weight);
        var lower = Quaternion.Slerp(arm.lower.rotation,transform.rotation*sample.forearm,weight);
        arm.upper.rotation = upper;
        arm.lower.rotation = lower;
        if(serranoRig) FitSprintArm(side,weight);
        arm.end.localRotation = Quaternion.Slerp(arm.end.localRotation,Quaternion.Euler(5f,side==0?-12f:12f,0f),weight);
    }
}

// A single cache of the CMU take. The shared player rigs use the captured joint
// directions and boot paths, with their own segment lengths and match foot IK.
internal sealed class SquadSprintMotion
{
    static SquadSprintMotion cached;
    static readonly Quaternion RigToPitch = Quaternion.Euler(0,180,0);
    const float LeftPlantPhase = .30f;
    readonly AnimationClip clip;
    readonly Pose[] running = new Pose[AtlasSprintCycle.SampleCount];
    readonly Pose[] carrying = new Pose[AtlasSprintCycle.SampleCount];
    internal const float Stance = .30f;
    internal readonly float PelvisHeight;

    internal struct Limb
    {
        internal Vector3 ankle,knee;
        internal float lift,yaw,pitch;
        internal Quaternion upperArm,forearm;

        internal static Limb Blend(Limb a,Limb b,float t) => new Limb {
            ankle=Vector3.Lerp(a.ankle,b.ankle,t),knee=Vector3.Slerp(a.knee,b.knee,t),
            lift=Mathf.Lerp(a.lift,b.lift,t),yaw=Mathf.LerpAngle(a.yaw,b.yaw,t),pitch=Mathf.LerpAngle(a.pitch,b.pitch,t),
            upperArm=Quaternion.Slerp(a.upperArm,b.upperArm,t),forearm=Quaternion.Slerp(a.forearm,b.forearm,t)
        };
    }

    internal struct Pose
    {
        internal Vector3 pelvis;
        internal Quaternion hips,chest,head;
        internal Limb left,right;

        internal static Pose Blend(Pose a,Pose b,float t) => new Pose {
            pelvis=Vector3.Lerp(a.pelvis,b.pelvis,t),hips=Quaternion.Slerp(a.hips,b.hips,t),
            chest=Quaternion.Slerp(a.chest,b.chest,t),head=Quaternion.Slerp(a.head,b.head,t),
            left=Limb.Blend(a.left,b.left,t),right=Limb.Blend(a.right,b.right,t)
        };
    }

    internal static SquadSprintMotion For(AtlasMatchPlayer prefab,AtlasMatchPlayer player)
    {
        if (!prefab || !prefab.mocapSprint) return null;
        if (cached != null && cached.clip == prefab.mocapSprint) return cached;
        bool temporary = !player;
        if (temporary)
        {
            player=Object.Instantiate(prefab);
            player.body.enabled=false;
        }
        try { return cached=new SquadSprintMotion(player); }
        finally { if (temporary) Object.Destroy(player.gameObject); }
    }

    SquadSprintMotion(AtlasMatchPlayer player)
    {
        clip=player.mocapSprint;
        var bones=player.body.bones;
        var joints=player.joints;
        var rig=player.transform;
        var cycle=AtlasSprintCycle.For(player,bones);
        Vector3 Pos(int i) => RigToPitch*rig.InverseTransformPoint(joints[i].position);
        Quaternion Rot(int i) => RigToPitch*Quaternion.Inverse(rig.rotation)*joints[i].rotation;
        var restHip=Quaternion.Inverse(Rot(0));
        var restChest=Quaternion.Inverse(Rot(2));
        var restHead=Quaternion.Inverse(Rot(3));
        var restLeftBoot=Quaternion.Inverse(Rot(14));
        var restRightBoot=Quaternion.Inverse(Rot(17));
        float leg=Vector3.Distance(Pos(12),Pos(13))+Vector3.Distance(Pos(13),Pos(14));
        float fit=(FootballerVisual.Femur+FootballerVisual.Tibia)/leg;
        float FootClearance(int side, int foot)
        {
            float bottom=float.PositiveInfinity;
            foreach(var stud in side==0?player.leftSole:player.rightSole)
                bottom=Mathf.Min(bottom,rig.InverseTransformPoint(joints[foot].TransformPoint(stud)).y);
            return bottom;
        }
        Limb SampleLimb(int side)
        {
            int hip=12+side*3, arm=5+side*4, foot=hip+2;
            Vector3 axis=Pos(foot)-Pos(hip);
            Vector3 pole=Vector3.ProjectOnPlane(Pos(hip+1)-Pos(hip),axis).normalized;
            Quaternion boot=Rot(foot)*(side==0?restLeftBoot:restRightBoot);
            Vector3 forward=boot*Vector3.forward;
            return new Limb {
                ankle=Pos(foot)*fit,knee=pole,
                lift=Mathf.Max(0f,FootClearance(side,foot)*fit),
                // Near vertical the yaw of a forward vector becomes ill-defined.
                // Retain the sagittal boot roll without letting the toe flip sideways.
                pitch=Mathf.Clamp(Mathf.Atan2(-forward.y,forward.z)*Mathf.Rad2Deg,-38f,112f),
                yaw=Mathf.Clamp(Mathf.Atan2(forward.x,Mathf.Max(.42f,forward.z))*Mathf.Rad2Deg,-29f,29f),
                upperArm=Quaternion.FromToRotation(Vector3.down,(Pos(arm+1)-Pos(arm)).normalized),
                forearm=Quaternion.FromToRotation(Vector3.down,(Pos(arm+2)-Pos(arm+1)).normalized)
            };
        }
        Pose SamplePose()
        {
            Vector3 up=(Pos(3)-Pos(0)).normalized;
            Vector3 right=(Rot(2)*restChest)*Vector3.right;
            return new Pose {
                pelvis=Pos(0)*fit,hips=Rot(0)*restHip,
                chest=Quaternion.LookRotation(Vector3.Cross(right,up),up),head=Rot(3)*restHead,
                left=SampleLimb(0),right=SampleLimb(1)
            };
        }
        for (int i=0;i<running.Length;i++)
        {
            int frame=i;
            cycle.WithSampledPose(bones,false,frame,()=>running[frame]=SamplePose());
            cycle.WithSampledPose(bones,true,frame,()=>carrying[frame]=SamplePose());
            PelvisHeight+=running[frame].pelvis.y/running.Length;
        }
    }

    internal Pose Sample(float phase,float withBall)
    {
        float sample=Mathf.Repeat(phase+LeftPlantPhase,1f)*running.Length;
        int a=Mathf.Min(Mathf.FloorToInt(sample),running.Length-1);
        int b=(a+1)%running.Length;
        float t=sample-a;
        if (withBall <= .001f) return Pose.Blend(running[a],running[b],t);
        if (withBall >= .999f) return Pose.Blend(carrying[a],carrying[b],t);
        return Pose.Blend(Pose.Blend(running[a],running[b],t),Pose.Blend(carrying[a],carrying[b],t),withBall);
    }
}
