using System;
using System.Collections.Generic;
using UnityEngine;

// The match feed owns travel, tackles, the ball and both foot targets.
// Number 8's full-body sprint takes over during forward strides, including runs with the ball.
public sealed class AtlasMatchPlayer : MonoBehaviour
{
    public static readonly string[] BoneNames = {
        "Pelvis","Waist","Chest","Head",
        "Clavicle.L","Upper arm.L","Forearm.L","Hand.L",
        "Clavicle.R","Upper arm.R","Forearm.R","Hand.R",
        "Thigh.L","Shin.L","Boot.L","Thigh.R","Shin.R","Boot.R"
    };
    static readonly string[] DonorNames = {
        "Pelvis","Spine","Spine","Head","Spine","L shoulder","L elbow","L wrist",
        "Spine","R shoulder","R elbow","R wrist","L hip","L knee","L ankle","R hip","R knee","R ankle"
    };
    static readonly Quaternion Flip = Quaternion.Euler(0,180,0);
    [Serializable] public class Performance
    {
        public float duration;
        public Quaternion[] poses;
        public int jointCount;
        public Quaternion Sample(int joint, float time)
        {
            int stride = jointCount>0?jointCount:12;
            int last = poses.Length / stride - 1;
            float f = Mathf.Clamp01(time / duration) * last;
            int i = Mathf.FloorToInt(f);
            return Quaternion.Slerp(poses[i*stride+joint], poses[Mathf.Min(i+1,last)*stride+joint], f-i);
        }
    }
    public Transform[] joints;
    public SkinnedMeshRenderer body;
    public Vector3[] bootRim;
    public Vector3[] leftSurface, rightSurface;
    public Vector3[] leftSole, rightSole;
    public Performance jog, receive, carry, pass, jockey;
    public AnimationClip mocapSprint;
    AtlasSprintCycle sprintCycle;
    Transform[] sprintBones;
    AtlasSprintCycle.BonePose[] underlyingPose;
    float runWeight, runPhase;
    float runRateScale=1;
    int swingEvent=int.MinValue, previousTap=int.MinValue, previousTapFoot;
    float carryCadence;
    Vector3 swingContact;
    readonly float[] bootClearance=new float[2];
    struct Stance { public bool active; public Vector3 sole,anchor; }
    readonly Stance[] carryStance=new Stance[2];
    readonly Transform[] donor = new Transform[18];
    FootballerVisual actor;
    float carryWeight, defendWeight;
    bool defending, passLeft;
    readonly Vector3[] previousAnkle=new Vector3[2];
    Vector3 previousPelvis,passPelvisVelocity;
    bool trackedFeet;
    public void Bind(FootballerVisual source, int shirt)
    {
        actor = source;
        source.AtlasFootwork = true;
        transform.localRotation = Flip;
        var byName = new Dictionary<string,Transform>();
        foreach (var bone in source.GetComponentsInChildren<Transform>())
            if (!bone.IsChildOf(transform)) byName[bone.name]=bone;
        for (int i=0;i<donor.Length;i++) donor[i]=byName[DonorNames[i]];
        source.GetComponent<SkinnedMeshRenderer>().enabled = false;
        var props = new MaterialPropertyBlock();
        props.SetFloat("_SquadNumber",Mathf.Clamp(shirt,1,99));
        body.SetPropertyBlock(props);
        if(mocapSprint){
            sprintBones=body.bones;
            underlyingPose=new AtlasSprintCycle.BonePose[sprintBones.Length];
            sprintCycle=AtlasSprintCycle.For(this,sprintBones);
        }
    }
    static float Ease(float a,float b,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
    void Aim(int index, Vector3 direction)
    {
        Transform t=joints[index];
        t.rotation=Quaternion.FromToRotation(joints[index+1].position-t.position,direction)*t.rotation;
    }
    int guidedEvent=int.MinValue, guidedJoint;
    // Ease into the actual contact point with the surface of this player's boot.
    // An upcoming point is expressed relative to the player's predicted location
    // so the first part of the reach travels with his stride.
    float Guide(MatchFeed.Frame frame,MatchFeed.PlayerPose p,out Vector3 point,out int joint,out float tapAge)
    {
        tapAge=float.NaN;
        var preview=p.dribblePreview;
        bool tap=preview.AtTime(frame.matchSeconds);
        if(!preview.AtTime(frame.matchSeconds)) preview=p.controlPreview;
        float age=preview.AtTime(frame.matchSeconds)?-preview.remaining:-100;
        int id=preview.tick;
        point=preview.point+p.position-preview.playerPosition;
        var kind=p.contactKind;
        bool recent=kind==MatchFeed.ContactKind.DribbleTap || kind==MatchFeed.ContactKind.Touch ||
                    (kind==MatchFeed.ContactKind.FootRelease && !p.contactPassLofted);
        bool kick=false;
        if(recent && p.contactAge>=0 && p.contactAge<.11f && p.contactAge<Mathf.Abs(age)){
            tap=kind==MatchFeed.ContactKind.DribbleTap;
            age=p.contactAge;id=Mathf.RoundToInt((frame.matchSeconds-age)*30);
            point=p.contactPoint;
            if(kind==MatchFeed.ContactKind.DribbleTap && runWeight>0)
                point+=p.velocity*(p.contactAge*runWeight);
            kick=kind==MatchFeed.ContactKind.FootRelease;
            if(kick)point+=p.velocity*(p.contactAge*.85f);
        }
        if(p.upcomingKick==MatchFeed.ContactKind.FootRelease && !p.upcomingPassLofted &&
           p.kickIn>=0 && p.kickIn<.16f && p.kickIn<=Mathf.Abs(age)+.012f){
            age=-p.kickIn;id=Mathf.RoundToInt((frame.matchSeconds+p.kickIn)*30);
            point=p.kickPoint+p.position-p.kickSamplePosition;kick=true;tap=false;
        }
        joint=-1;
        float lead=tap && p.possession && runWeight>.5f?.22f:.17f;
        if(age < -lead || age>.11f || point.y>.29f ||
           Vector3.ProjectOnPlane(point-p.position,Vector3.up).sqrMagnitude>1.18f) return 0;
        if(Mathf.Abs(age)<.012f)point=frame.ball;
        // Two close impulses share one approach. Switching between their fixed
        // world positions halfway through the step would move the boot in a frame.
        bool nextPass=p.upcomingKick==MatchFeed.ContactKind.FootRelease && !p.upcomingPassLofted && p.kickIn>=0;
        float next=nextPass?p.kickIn:p.dribblePreview.AtTime(frame.matchSeconds)?p.dribblePreview.remaining:-1;
        bool linked=p.contactKind==MatchFeed.ContactKind.DribbleTap && p.contactAge>=0 &&
                    next>=0 && next+p.contactAge<=.13f;
        if(linked){
            age=0;
            point=frame.ball;
            kick=nextPass;
            tap=!kick;
            id=Mathf.RoundToInt((frame.matchSeconds+next)*30);
        }
        if(id!=guidedEvent || kick){
            guidedEvent=id;
            float yaw=actor.transform.eulerAngles.y;
            float heading=Mathf.Atan2(p.facing.x,p.facing.z)*Mathf.Rad2Deg;
            float previewYaw=Mathf.MoveTowardsAngle(yaw,heading,320f*Mathf.Max(0,-age));
            float lateral=Vector3.Dot(point-p.position,Quaternion.Euler(0,previewYaw,0)*Vector3.right)/actor.transform.lossyScale.y;
            if(tap && p.possession && runWeight>.5f && Mathf.Abs(lateral)<.28f){
                float stride=sprintCycle.strideLength*transform.lossyScale.y;
                float contactPhase=runPhase+p.velocity.magnitude*Mathf.Max(0,-age)/stride;
                guidedJoint=AtlasSprintCycle.SwingLeg(contactPhase);
            }else guidedJoint=kick?(passLeft?12:15):
                Mathf.Abs(lateral)>.14f?(lateral<0?12:15):
                ((donor[14].position-point).sqrMagnitude<(donor[17].position-point).sqrMagnitude?12:15);
        }
        joint=guidedJoint;
        if(tap)tapAge=age;
        return Ease(-lead,-.012f,age)*(1-Ease(.008f,.11f,age));
    }
    float TurfHeight(int joint,Quaternion rotation)
    {
        var sole=joint==12?leftSole:rightSole;
        float bottom=0;
        if(sole!=null){
            Vector3 up=Quaternion.Inverse(rotation)*Vector3.up;
            foreach(var stud in sole) bottom=Mathf.Min(bottom,Vector3.Dot(up,stud));
        }
        return actor.transform.position.y-bottom*actor.transform.lossyScale.y+.001f;
    }
    Vector3 ContactAnkle(int joint,Vector3 point,float runningTap)
    {
        return ContactAnkle(joint,point,runningTap,donor[joint+2].rotation*Flip,donor[joint+2].position.y);
    }
    Vector3 ContactAnkle(int joint,Vector3 point,float runningTap,Quaternion facing,float ankleHeight)
    {
        var lane=Vector3.ProjectOnPlane(point-joints[joint].position,Vector3.up).normalized;
        if(lane.sqrMagnitude<.001f) lane=actor.transform.forward;
        if(runningTap>0){
            // Brush the inside of the boot past the ball on a running touch.
            Vector3 across=actor.transform.right*(joint==12?1:-1);
            lane=Vector3.Slerp(lane,across,.46f*runningTap);
        }
        var local=Quaternion.Inverse(facing)*lane;
        float heading=Mathf.Repeat(Mathf.Atan2(local.z,local.x)*16/Mathf.PI,32);
        int k=Mathf.FloorToInt(heading),bank=joint==12?0:32;
        var rim=Vector3.Lerp(bootRim[bank+k],bootRim[bank+(k+1)%32],heading-k);
        float scale=actor.transform.lossyScale.y;
        var leather=facing*(rim*scale);
        float y=Mathf.Max(TurfHeight(joint,facing),Mathf.Clamp(ankleHeight,.086f*scale,.14f*scale));
        float dy=y+leather.y-point.y;
        float clearance=Mathf.Sqrt(Mathf.Max(.001f,.109f*.109f-dy*dy));
        var goal=point-lane*clearance-leather;
        goal.y=y;
        // Translate along the approach until the first point on the scanned leather
        // touches the sphere. This also handles a rolled or pitched instep.
        var inverse=Quaternion.Inverse(facing);
        Vector3 center=inverse*(point-goal)/scale, direction=inverse*lane;
        float radius=.109f/scale, limit=float.PositiveInfinity;
        var samples=joint==12?leftSurface:rightSurface;
        foreach(var vertex in samples){
            var offset=vertex-center;
            float along=Vector3.Dot(offset,direction);
            float square=radius*radius-offset.sqrMagnitude+along*along;
            if(square>=0)limit=Mathf.Min(limit,-along-Mathf.Sqrt(square));
        }
        if(!float.IsPositiveInfinity(limit)) goal+=lane*Mathf.Clamp(limit*scale,-.095f,.095f);
        return goal;
    }
    Vector3 ClearSupportBoot(int i,Vector3 ankle,Vector3 ball,float reach,Quaternion rotation)
    {
        float scale=actor.transform.lossyScale.y;
        var local=Quaternion.Inverse(rotation)*(ball-ankle)/scale;
        if(local.sqrMagnitude>.39f*.39f) return ankle;
        var samples=i==12?leftSurface:rightSurface;
        Vector3 closest=Vector3.zero;
        float best=float.MaxValue;
        foreach(var v in samples){
            float distance=(v-local).sqrMagnitude;
            if(distance<best){best=distance;closest=v;}
        }
        float radius=.108f/scale;
        if(best>=radius*radius) return ankle;
        Vector3 delta=rotation*(closest-local);
        var flat=Vector3.ProjectOnPlane(delta,Vector3.up);
        float correction=Mathf.Sqrt(Mathf.Max(0,radius*radius-delta.y*delta.y))-flat.magnitude;
        return ankle+flat.normalized*(Mathf.Min(.045f,correction*scale)*reach);
    }
    void Leg(int i,int guided,Vector3 contactAnkle,Vector3 ball,float reach,float dt,float speed,bool openPlay,float passTime,float passWeight)
    {
        Transform hip=joints[i], knee=joints[i+1], foot=joints[i+2];
        hip.rotation=donor[i].rotation*Flip;
        knee.rotation=donor[i+1].rotation*Flip;
        Vector3 goal=donor[i+2].position;
        goal.y+=.005f*actor.transform.lossyScale.y;
        Vector3 sourceAxis=(donor[i+2].position-donor[i].position).normalized;
        Vector3 sourceBend=donor[i+1].position-donor[i].position;
        Quaternion ankleRotation=donor[i+2].rotation*Flip;
        if(passWeight>0 && pass.jointCount==joints.Length){
            foot.rotation=ankleRotation;
            for(int j=i;j<=i+2;j++){
                int partner=passLeft?(i==12?j+3:j-3):j;
                Quaternion pose=pass.Sample(partner,passTime);
                if(passLeft)pose=new Quaternion(pose.x,-pose.y,-pose.z,pose.w);
                joints[j].localRotation=Quaternion.Slerp(joints[j].localRotation,pose,passWeight);
            }
            goal=Vector3.Lerp(goal,foot.position,passWeight);
            sourceAxis=(foot.position-hip.position).normalized;
            sourceBend=knee.position-hip.position;
            // Match contact uses the scanned boot in the planned strike orientation.
            ankleRotation=Quaternion.Slerp(foot.rotation,ankleRotation,i==guided?reach:0);
        }
        int side=i==12?-1:1, slot=i==12?0:1;
        var root=actor.transform;
        if(openPlay){
            var lane=root.InverseTransformPoint(goal);
            // A turning torso can rotate a previous footprint across the other leg.
            // Keep the support boot on its own side as the touch foot plays across it.
            float inside=.046f;
            if(guided>=0 && guided!=i && reach>0){
                var touch=root.InverseTransformPoint(contactAnkle);
                float overlap=1-Ease(.10f,.28f,Mathf.Abs(touch.z-lane.z));
                inside=Mathf.Max(inside,Mathf.Lerp(inside,side*touch.x+.096f,reach*overlap));
            }
            lane.x=side*Mathf.Clamp(side*lane.x,inside,Mathf.Max(.41f,inside));
            goal=root.TransformPoint(lane);
        }
        if(i==guided)goal=Vector3.Lerp(goal,contactAnkle,reach);
        else if(reach>0)goal=ClearSupportBoot(i,goal,ball,reach,ankleRotation);
        float floor=openPlay?TurfHeight(i,ankleRotation):0;
        if(openPlay && reach>0 && i!=guided){
            float load=reach*(1-Ease(.08f,.18f,goal.y-floor));
            goal.y=Mathf.Lerp(goal.y,floor,load);
        }
        var desired=root.InverseTransformPoint(goal);
        if(trackedFeet && openPlay){
            float rate=Mathf.Lerp(3.6f,7.5f,Ease(1,7,speed));
            var continuous=Vector3.MoveTowards(previousAnkle[slot],desired,dt*rate);
            desired=Vector3.Lerp(continuous,desired,i==guided?Ease(.78f,.99f,reach):0);
            goal=root.TransformPoint(desired);
        }
        if(openPlay)goal.y=Mathf.Max(goal.y,floor);
        previousAnkle[slot]=root.InverseTransformPoint(goal);
        Vector3 axis=(goal-hip.position).normalized;
        // Retain the source knee bend when contact IK moves the ankle across the stride.
        // Projecting the old knee directly onto the new axis can reverse the bend.
        Vector3 hint=Vector3.ProjectOnPlane(sourceBend,sourceAxis);
        if(hint.sqrMagnitude<.000025f) hint=Vector3.ProjectOnPlane(actor.transform.forward,sourceAxis);
        hint=Quaternion.FromToRotation(sourceAxis,axis)*hint;
        PlaceAnkle(i,goal,hint,ankleRotation);
    }
    void PlaceAnkle(int i,Vector3 goal,Vector3 hint,Quaternion rotation)
    {
        Transform hip=joints[i], knee=joints[i+1], foot=joints[i+2];
        Vector3 axis=(goal-hip.position).normalized;
        float a=Vector3.Distance(hip.position,knee.position), b=Vector3.Distance(knee.position,foot.position);
        float d=Mathf.Clamp(Vector3.Distance(hip.position,goal),Mathf.Abs(a-b)+.0001f,a+b-.0001f);
        float along=(a*a-b*b+d*d)/(2*d);
        Aim(i,axis*along+hint.normalized*Mathf.Sqrt(Mathf.Max(0,a*a-along*along)));
        Aim(i+1,hip.position+axis*d-knee.position);
        foot.rotation=rotation;
    }
    public void Pose(MatchFeed.Frame frame,int index,float dt,bool cut)
    {
        if(runWeight>0){
            for(int j=0;j<sprintBones.Length;j++)underlyingPose[j].Set(sprintBones[j]);
        }
        var p=frame.players[index];
        if (cut) {passPelvisVelocity=Vector3.zero;defending=false;guidedEvent=int.MinValue;swingEvent=int.MinValue;trackedFeet=false;}
        foreach(var other in frame.players)
            if(other.possession) {defending=other.team!=p.team;break;}
        bool special=p.slideTackle.valid || frame.restart.Active ||
            (p.contactAge>=0 && p.contactAge<.8f && p.contactKind!=MatchFeed.ContactKind.Touch &&
             p.contactKind!=MatchFeed.ContactKind.DribbleTap && p.contactKind!=MatchFeed.ContactKind.FootRelease);
        float smooth=cut?1:1-Mathf.Exp(-dt*10);
        carryWeight=Mathf.Lerp(carryWeight,p.possession?1:0,smooth);
        float speed=p.velocity.magnitude;
        defendWeight=Mathf.Lerp(defendWeight,defending && speed<3.2f?1:0,smooth);
        float recvTime=-1,passTime=-1;
        if (p.controlPreview.AtTime(frame.matchSeconds)) recvTime=.20f-p.controlPreview.remaining;
        if (p.contactKind==MatchFeed.ContactKind.Touch && p.contactAge>=0) recvTime=.20f+p.contactAge;
        if (p.upcomingKick==MatchFeed.ContactKind.FootRelease && !p.upcomingPassLofted && p.kickIn>=0) {
            passTime=1.05f-p.kickIn; passLeft=actor.PassWithLeft(true);
        }
        if (p.contactKind==MatchFeed.ContactKind.FootRelease && !p.contactPassLofted && p.contactAge>=0) {
            passTime=1.05f+p.contactAge; passLeft=actor.PassWithLeft(false);
        }
        float rw=Ease(0,.16f,recvTime)*(1-Ease(.27f,.67f,recvTime));
        float pw=Ease(.66f,.99f,passTime)*(1-Ease(1.16f,1.59f,passTime));
        float phase=actor.StridePhase;
        joints[0].position=donor[0].position-actor.transform.up*.022f;
        joints[0].rotation=donor[0].rotation*Flip;
        for (int j=1;j<12;j++)
        {
            Quaternion baseline=donor[j].rotation*Flip;
            if(j==1) baseline=Quaternion.Slerp(joints[0].rotation,baseline,.47f);
            joints[j].rotation=baseline;
            if(j==5||j==6||j==9||j==10) Aim(j,donor[j+1].position-donor[j].position);
            if(special) continue;
            var q=joints[j].localRotation;
            float movement=Ease(.35f,2.8f,speed);
            q=Quaternion.Slerp(q,jog.Sample(j,phase*jog.duration),movement*.28f);
            q=Quaternion.Slerp(q,jockey.Sample(j,phase*jockey.duration),defendWeight*.53f);
            q=Quaternion.Slerp(q,carry.Sample(j,phase*carry.duration),carryWeight*.54f);
            q=Quaternion.Slerp(q,receive.Sample(j,recvTime),rw*.77f);
            int partner=passLeft && j>=4 ? (j<8?j+4:j-4) : j;
            Quaternion kick=pass.Sample(partner,passTime);
            if(passLeft) kick=new Quaternion(kick.x,-kick.y,-kick.z,kick.w);
            joints[j].localRotation=Quaternion.Slerp(q,kick,pw*.91f);
        }
        float reach=Guide(frame,p,out var ballPoint,out int guided,out float tapAge);
        Vector3 contactAnkle=Vector3.zero;
        if(reach>0){
            contactAnkle=ContactAnkle(guided,ballPoint,p.possession && !float.IsNaN(tapAge)?runWeight:0);
            Vector3 offset=Vector3.ProjectOnPlane(contactAnkle-joints[guided].position,Vector3.up);
            Vector3 transfer=Vector3.ClampMagnitude(offset*.25f,.115f);
            float span=Vector3.Distance(joints[guided].position,joints[guided+1].position)+
                       Vector3.Distance(joints[guided+1].position,joints[guided+2].position)-.004f;
            float vertical=Mathf.Sqrt(Mathf.Max(.01f,span*span-(offset-transfer).sqrMagnitude));
            float lower=Mathf.Clamp(joints[guided].position.y-contactAnkle.y-vertical,0,.17f);
            joints[0].position+=(transfer-Vector3.up*lower)*reach;
        }
        var pelvis=actor.transform.InverseTransformPoint(joints[0].position);
        if(!special && trackedFeet){
            // A late change of support may move the donor pelvis in a single sample.
            // Let the hips travel into that position while the striking boot takes aim.
            if(speed>2.8f && passTime>.66f && passTime<1.46f){
                // Carry the weight transfer through a rolling release without
                // copying a one-sample change of stance from the match skeleton.
                pelvis=dt>0?Vector3.SmoothDamp(previousPelvis,pelvis,ref passPelvisVelocity,.055f,3f,dt):previousPelvis;
            }else{
                var continuous=Vector3.MoveTowards(previousPelvis,pelvis,2f*dt);
                pelvis=Vector3.Lerp(continuous,pelvis,Ease(.82f,.99f,reach));
                passPelvisVelocity=Vector3.zero;
            }
            joints[0].position=actor.transform.TransformPoint(pelvis);
        }
        previousPelvis=pelvis;
        Leg(12,guided,contactAnkle,ballPoint,reach,dt,speed,!special,passTime,special?0:pw);
        Leg(15,guided,contactAnkle,ballPoint,reach,dt,speed,!special,passTime,special?0:pw);
        trackedFeet=true;
        if(sprintCycle!=null) Run(frame,p,dt,cut,special,reach,guided,contactAnkle,tapAge,ballPoint);
    }
    void Run(MatchFeed.Frame frame,MatchFeed.PlayerPose player,float dt,bool cut,bool special,float reach,int guided,Vector3 contactAnkle,float tapAge,Vector3 ballPoint)
    {
        float speed=player.velocity.magnitude;
        float forward=Vector3.Dot(actor.transform.forward,player.velocity)/Mathf.Max(.01f,speed);
        bool incoming=player.controlPreview.AtTime(frame.matchSeconds) || player.touchPreview.AtTime(frame.matchSeconds) ||
            player.tacklePreview.AtTime(frame.matchSeconds);
        bool preparingKick=player.kickIn>=0 && player.kickIn<.5f;
        float target=Ease(2.9f,4.65f,speed)*Ease(.64f,.91f,forward);
        bool releasing=(player.contactKind==MatchFeed.ContactKind.FootRelease ||
                        player.contactKind==MatchFeed.ContactKind.Shot) && player.contactAge>=0 && player.contactAge<.4f;
        bool carrying=player.possession && !incoming && !releasing && !special;
        if(preparingKick)target*=Ease(.045f,.30f,player.kickIn);
        if(special || incoming || releasing)target=0;
        else if(!carrying)target*=reach>0?0:Ease(.9f,2.1f,Vector3.Distance(player.position,frame.ball));
        float rate=speed/(sprintCycle.strideLength*transform.lossyScale.y);
        if(cut || !carrying || runWeight<=0){
            bootClearance[0]=bootClearance[1]=0;
            previousTap=int.MinValue;
            carryCadence=0;
            carryStance[0].active=carryStance[1].active=false;
        }
        if(carrying && !float.IsNaN(tapAge) && guided!= -1 && guidedEvent!=previousTap){
            if(previousTap!=int.MinValue){
                float interval=(guidedEvent-previousTap)/30f;
                if(interval>=.22f && interval<=.65f){
                    float measured=(previousTapFoot==guided?1f:.5f)/interval;
                    carryCadence=Mathf.Clamp(measured,rate*.78f,rate*1.18f);
                }else carryCadence=0;
            }
            previousTap=guidedEvent;
            previousTapFoot=guided;
        }
        if(cut || runWeight<=0){
            runRateScale=1;
            if(target<=0){runWeight=0;return;}
            runPhase=sprintCycle.MatchFeet(transform.InverseTransformPoint(joints[14].position),
                                           transform.InverseTransformPoint(joints[17].position));
        }else{
            float desiredScale=carrying && carryCadence>0 && rate>.1f &&
                frame.matchSeconds-previousTap/30f<.68f ? carryCadence/rate : 1;
            if(carrying && guided>=0 && tapAge<0 && rate>.1f){
                float atImpact=runPhase+rate*desiredScale*(dt-tapAge);
                float error=AtlasSprintCycle.PhaseError(atImpact,AtlasSprintCycle.TouchPhase(guided));
                desiredScale=Mathf.Clamp(desiredScale+error/(rate*Mathf.Max(.16f,-tapAge)),.75f,1.22f);
            }
            runRateScale=Mathf.Lerp(runRateScale,desiredScale,1-Mathf.Exp(-dt*18));
            runPhase=Mathf.Repeat(runPhase+dt*rate*runRateScale,1);
        }
        runWeight=cut?target:Mathf.MoveTowards(runWeight,target,dt*(target<runWeight?8f:4.5f));
        if(special || (!player.possession && reach>.7f))runWeight=0;
        if(runWeight<=0)return;
        bool runningTouch=carrying && guided>=0 && reach>0 && (!preparingKick || !float.IsNaN(tapAge));
        sprintCycle.Apply(runPhase,runWeight,sprintBones,underlyingPose,runningTouch?-1:guided,reach,carrying);
        if(carrying){
            float blend=runWeight*carryWeight;
            // Lower the center of mass slightly and keep the recovery heel closer
            // to the grass. The planted ankle stays at its original world height.
            joints[0].position-=Vector3.up*(.026f*blend);
            ShapeCarryLeg(12,blend);
            ShapeCarryLeg(15,blend);
        }
        if(runningTouch){
            var foot=joints[guided+2];
            var rotation=Quaternion.Slerp(foot.rotation,donor[guided+2].rotation*Flip,reach);
            if(!float.IsNaN(tapAge)){
                rotation=foot.rotation;
                float atImpact=runPhase-rate*runRateScale*tapAge;
                if(tapAge<=0 || swingEvent!=guidedEvent){
                    contactAnkle=ContactAnkle(guided,ballPoint,runWeight,rotation,TurfHeight(guided,rotation)+.014f);
                    swingContact=transform.InverseTransformPoint(contactAnkle);
                    swingEvent=guidedEvent;
                }else contactAnkle=transform.TransformPoint(swingContact);
                Vector3 swing=sprintCycle.BootAt(guided,runPhase)-sprintCycle.BootAt(guided,atImpact);
                contactAnkle+=transform.TransformVector(swing)*runWeight;
            }
            FitRunningTouch(guided,contactAnkle,reach,rotation);
        }
        if(carrying){
            float separation=tapAge>0?.027f*Ease(0,.08f,tapAge):0;
            ClearRunningBoot(12,frame.ball,dt,guided==12?separation:0,guided==12 && tapAge<=0?reach:0);
            ClearRunningBoot(15,frame.ball,dt,guided==15?separation:0,guided==15 && tapAge<=0?reach:0);
        }
        if(carrying){
            PlantCarryFoot(12,runWeight);
            PlantCarryFoot(15,runWeight);
        }
        if(carrying || reach>0 || runWeight<1){
            // Blending the sprint or reaching for a touch moves the pelvis. Keep the resulting blended
            // feet above the pitch, preserving their captured pitch and knee bend.
            GroundRunFoot(12);
            GroundRunFoot(15);
        }
    }
    void ClearRunningBoot(int leg,Vector3 ball,float dt,float separation,float approach)
    {
        Transform foot=joints[leg+2];
        var center=foot.InverseTransformPoint(ball);
        int slot=leg==12?0:1;
        float recovery=Mathf.MoveTowards(bootClearance[slot],0,dt*.95f)*(1-approach);
        bool near=center.sqrMagnitude<.50f*.50f;
        if(!near && recovery<=0){bootClearance[slot]=0;return;}
        // Let the boot continue forward past the sphere. Choose the outward
        // tangent on this leg's side so the correction never reverses the swing.
        var outward=actor.transform.right*(leg==12?-1:1);
        var direction=foot.InverseTransformDirection(outward);
        float radius=(.109f+separation)/foot.lossyScale.y;
        float radiusSq=radius*radius, clearance=0;
        bool overlapping=false;
        if(near)foreach(var vertex in leg==12?leftSurface:rightSurface){
            var delta=vertex-center;
            float distanceSq=delta.sqrMagnitude;
            float along=Vector3.Dot(delta,direction);
            float square=radiusSq-distanceSq+along*along;
            if(square<=0)continue;
            overlapping|=distanceSq<radiusSq;
            clearance=Mathf.Max(clearance,Mathf.Sqrt(square)-along);
        }
        bootClearance[slot]=Mathf.Max(recovery,overlapping?clearance*foot.lossyScale.y:0);
        if(bootClearance[slot]>0)
            PlaceFromStride(leg,foot.position+outward*bootClearance[slot],foot.rotation);
    }
    void PlantCarryFoot(int leg,float weight)
    {
        int slot=leg==12?0:1;
        float step=Mathf.Repeat(runPhase-AtlasSprintCycle.TouchPhase(leg),1);
        ref Stance stance=ref carryStance[slot];
        if(step<.135f || step>=.49f){stance.active=false;return;}
        var foot=joints[leg+2];
        if(!stance.active){
            var sole=leg==12?leftSole:rightSole;
            if(sole==null || sole.Length==0)return;
            // Keep a stud under the forefoot fixed while the ankle rolls over it.
            var direction=Quaternion.Inverse(foot.rotation)*(actor.transform.forward*.55f-Vector3.up);
            float best=float.NegativeInfinity;
            foreach(var vertex in sole){
                float score=Vector3.Dot(vertex,direction);
                if(score>best){best=score;stance.sole=vertex;}
            }
            stance.anchor=foot.TransformPoint(stance.sole);
            stance.active=true;
        }
        Vector3 drift=Vector3.ProjectOnPlane(stance.anchor-foot.TransformPoint(stance.sole),Vector3.up);
        float plant=Ease(.135f,.18f,step)*(1-Ease(.32f,.49f,step))*weight;
        PlaceFromStride(leg,foot.position+drift*plant,foot.rotation);
    }
    void ShapeCarryLeg(int leg,float weight)
    {
        Transform foot=joints[leg+2];
        float floor=TurfHeight(leg,foot.rotation);
        Vector3 goal=foot.position;
        float height=goal.y+.026f*weight-floor;
        goal.y+=weight*(.026f-.26f*Mathf.Max(0,height-.035f));
        PlaceFromStride(leg,goal,foot.rotation);
    }
    void FitRunningTouch(int leg,Vector3 target,float reach,Quaternion rotation)
    {
        Transform hip=joints[leg],knee=joints[leg+1],foot=joints[leg+2];
        int support=leg==12?15:12;
        var supportPoint=joints[support+2].position;
        var supportRotation=joints[support+2].rotation;
        var goal=Vector3.Lerp(foot.position,target,reach);
        float span=Vector3.Distance(hip.position,knee.position)+Vector3.Distance(knee.position,foot.position)-.012f;
        Vector3 offset=goal-hip.position;
        if(offset.magnitude>span){
            // Move the hips only by the distance the swinging leg cannot cover.
            joints[0].position+=offset-offset.normalized*span;
            PlaceFromStride(support,supportPoint,supportRotation);
        }
        PlaceFromStride(leg,goal,rotation);
    }
    void PlaceFromStride(int i,Vector3 goal,Quaternion rotation)
    {
        Transform hip=joints[i], knee=joints[i+1], foot=joints[i+2];
        var oldAxis=(foot.position-hip.position).normalized;
        var axis=(goal-hip.position).normalized;
        var hint=Vector3.ProjectOnPlane(knee.position-hip.position,oldAxis);
        if(hint.sqrMagnitude<.000025f)hint=Vector3.ProjectOnPlane(actor.transform.forward,oldAxis);
        PlaceAnkle(i,goal,Quaternion.FromToRotation(oldAxis,axis)*hint,rotation);
    }
    void GroundRunFoot(int i)
    {
        Transform foot=joints[i+2];
        Vector3 goal=foot.position;
        float floor=TurfHeight(i,foot.rotation);
        if(goal.y>=floor)return;
        goal.y=floor;
        PlaceFromStride(i,goal,foot.rotation);
    }
}
