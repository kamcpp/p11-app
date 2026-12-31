using UnityEngine;

public sealed partial class FootballerVisual
{
    void BuildLegGoal(int i,float p,float blend,float running,float cadence,float crouch,float strike,float k,float save,bool controlsBall)
    {
        int side=i*2-1;
        float forwardRun=Mathf.Clamp01(localTravel.z);
        float freeGait=keeper || official || preparing || controlsBall ? 0 :
            Ease(.46f,.66f,strikeTime)*(1f-Ease(.02f,.14f,reception))*(1f-Ease(.1f,.52f,press));
        float shuffle=keeper?KeeperShuffle:freeGait*Ease(.35f,.86f,Mathf.Abs(localTravel.x))*
            Ease(.50f,1.75f,move)*(1f-Ease(3.2f,4.4f,move));
        float stance=Mathf.Lerp(.57f,Mathf.Lerp(.43f,.30f,forwardRun),running);
        stance=Mathf.Lerp(stance,.46f,shuffle);
        if(gaitCycleWeight>.001f)
            stance=Mathf.Lerp(stance,gaitCycle.Stance,gaitCycleWeight);
        // Shorten a support step during a cut or brake so the other foot can
        // come down sooner. Keep the existing cadence and contact preparation.
        float openPlay=freeGait*Ease(1.95f,3.6f,contactLocal.magnitude);
        float backpedal=openPlay*Ease(.27f,.87f,-localTravel.z);
        float turning=Mathf.Max(Ease(.22f,.94f,pivot),Mathf.Abs(plantTurn)*.89f);
        float brakingStep=Ease(.28f,.73f,braking);
        float redirect=openPlay*Ease(.65f,3.1f,move)*Mathf.Max(turning,brakingStep);
        redirect=Mathf.Max(redirect,backpedal*.55f*Ease(.5f,1.8f,move));
        stance=Mathf.Lerp(stance,Mathf.Max(.25f,stance*.72f),redirect);
        float natural=locomotionWeight*Ease(.22f,1.70f,move);
        float mocapWeight=MocapPoseWeight;
        var captured=i==0?sprintPose.left:sprintPose.right;
        stance=Mathf.Lerp(stance,SquadSprintMotion.Stance,mocapWeight);
        float outside=Mathf.Max(0f,-side*plantTurn);
        float inside=Mathf.Max(0f,side*plantTurn);
        float duty=Mathf.Clamp(stance+outside*.064f-inside*.019f,.24f,.68f);
        ref var plant=ref plants[i];
        if (plant.cycleStance<=0f || p<plant.cyclePhase) plant.cycleStance=duty;
        plant.cyclePhase=p;
        stance=Mathf.Lerp(stance,plant.cycleStance,natural*.93f);
        stance=Mathf.Lerp(stance,SupportDuration(cadence),strideFit);
        // Reduce stance time together with reach so the studs stay still
        // while the player travels over a shorter supporting step.
        float carryStep=preparing?0f:closeStride*(1f-Mathf.Max(passWeight,shotWeight));
        float supportSpan=Mathf.Lerp(.51f,.72f,running)*cadence/Mathf.Max(.1f,move);
        stance=Mathf.Lerp(stance,Mathf.Min(stance,supportSpan),carryStep);
        // A pivot can move the intended ankle far across its reference arc
        // while the last touchdown still lies within reach.
        float plantedReach=Mathf.Lerp(.21f,.48f,natural);
        plantedReach+=.12f*natural*Mathf.Max(Mathf.Abs(plantTurn),turning);
        // The foot travels backwards at body speed during stance. The airborne phase
        // uses a smooth curve for recovery, plus toe lift before heel strike.
        // Shorter lateral steps avoid bracing across an unnaturally wide base.
        float reach=Mathf.Min(Mathf.Lerp(.55f,.36f,shuffle),move*stance/(2*cadence));
        reach*=1f-natural*(.19f*Mathf.Max(turning,brakingStep)+.08f*Mathf.Abs(localTravel.x));
        float stride,lift,pitch,freePitch;
        float heelStrike=Mathf.Lerp(-Mathf.Lerp(8f,12f,running),7f,backpedal);
        float pushOff=Mathf.Lerp(Mathf.Lerp(21f,42f,running*forwardRun),16f,backpedal);
        if(p<stance)
        {
            float t=p/stance;
            stride=Mathf.Lerp(reach,-reach,t);
            lift=0;
            pitch=Mathf.Lerp(-11,0,Mathf.SmoothStep(0,1,t*3))
                +(19+running*12)*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.57f,1,t));
            freePitch=Mathf.Lerp(heelStrike,0,Mathf.SmoothStep(0,1,t*3.3f))
                +pushOff*Ease(.52f,1,t);
        }
        else
        {
            float t=(p-stance)/(1-stance),arc=Mathf.Sin(Mathf.PI*t);
            stride=Mathf.Lerp(-reach,reach,Mathf.SmoothStep(0,1,t));
            // Near each end of the swing the boot should move less in world
            // space, despite the runner continuing to travel forward.
            float room=Ease(4.7f,7.5f,contactLocal.magnitude)*Ease(3.1f,5.1f,move)*
                (1f-Ease(.12f,.76f,pivot));
            if(plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0f)
                room*=Ease(.35f,.52f,plannedIn);
            if(!SprintTouchActive && reception<.08f)
            {
                float naturalSwing=natural*(1f-.47f*Mathf.Abs(plantTurn));
                float leaving=SwingVelocityCorrection(t,Mathf.Lerp(.23f,.34f,naturalSwing));
                float arriving=SwingVelocityCorrection(1f-t,Mathf.Lerp(.28f,.52f,naturalSwing));
                float duration=(1f-stance)/cadence;
                float lead=Mathf.Lerp(room*freeGait*.86f,Mathf.Lerp(.96f,.63f,running),naturalSwing);
                float release=Mathf.Lerp(room*freeGait*.37f,.57f,naturalSwing);
                stride+=move*duration*(arriving*lead-leaving*release);
            }
            // A runner folds the heel as it leaves the ground, then drives
            // the knee forward. A symmetric arc reads like marching at speed.
            float recovery=Mathf.Sin(Mathf.PI*Mathf.Pow(t,.72f));
            lift=.076f*arc+running*Mathf.Lerp(.07f,.26f,forwardRun)*recovery;
            float foldedHeel=Mathf.Sin(Mathf.PI*Mathf.Pow(t,.59f));
            float rollover=Ease(0f,.12f,t);
            float runningLift=.088f*arc+running*Mathf.Lerp(.062f,.256f,forwardRun)*foldedHeel*rollover;
            runningLift*=1f-.22f*Mathf.Abs(plantTurn);
            lift=Mathf.Lerp(lift,runningLift,natural*.89f);
            // Fold the unloaded leg back under the hip before it reaches into
            // the next step. The quicker pickup also clears the old turn line.
            float pickup=Ease(0f,.24f,t)*(1f-Ease(.31f,.66f,t));
            float recoveryLoad=natural*Mathf.Max(.82f*running,turning);
            stride+=reach*.78f*pickup*recoveryLoad;
            lift+=.076f*pickup*recoveryLoad;
            pitch=(27+running*17)*(1-t)-14*Mathf.Sin(t*Mathf.PI*.74f);
            freePitch=Mathf.Lerp(pushOff,heelStrike,Mathf.SmoothStep(0,1,t))-12f*arc;
        }
        if(gaitCycleWeight>.001f)
        {
            var frame=gaitCycle.Foot(p,stance);
            stride=Mathf.Lerp(stride,frame.stride*reach,gaitCycleWeight);
            lift=Mathf.Lerp(lift,p<stance?0f:frame.lift,gaitCycleWeight);
            pitch=Mathf.Lerp(pitch,frame.pitch,gaitCycleWeight);
            freePitch=Mathf.Lerp(freePitch,frame.pitch,gaitCycleWeight);
        }
        lift*=1f-.28f*carryStep;
        float pitchScale=blend*Mathf.Abs(localTravel.z);
        pitch*=pitchScale;
        freePitch*=pitchScale;
        float stepWidth=HipSpacing+.022f+attention*.024f*(1-blend)+.075f*crouch+.058f*readyLoad;
        stepWidth+=natural*(.052f*outside-.019f*inside)+.098f*jockey;
        var goal=new Vector3(side*stepWidth,Ankle,side*(.048f+attention*.038f)*(1-blend));
        goal+=localTravel*stride;
        // A lateral recovery step closes the stance without crossing the knees.
        float narrow=keeper?Mathf.Lerp(.052f,.112f,shuffle):.052f;
        goal.x=side*Mathf.Max(narrow,side*goal.x);
        goal.y+=lift*blend;
        float footYaw=side*(4+crouch*7+jockey*9);
        float travelYaw=Mathf.Atan2(localTravel.x,Mathf.Max(.28f,localTravel.z))*Mathf.Rad2Deg;
        footYaw+=natural*Mathf.Clamp(travelYaw*.64f+plantTurn*(12f+11f*outside),-34f,34f);
        float capturedGround=0f;
        if(mocapWeight>.001f)
        {
            float mocapLift=captured.lift-.26f*Mathf.Max(0f,captured.lift-.035f)*mocapCarryBlend;
            mocapLift=Mathf.Max(0f,mocapLift-Mathf.Lerp(.041f,.008f,Ease(3.5f,6f,move*scale)));
            capturedGround=1f-Ease(.006f,.047f,mocapLift);
            var target=new Vector3(side*Mathf.Max(.028f,side*captured.ankle.x+.024f),Ankle+mocapLift,captured.ankle.z);
            goal=Vector3.Lerp(goal,target,mocapWeight);
            lift=Mathf.Lerp(lift,mocapLift,mocapWeight);
            footYaw=Mathf.LerpAngle(footYaw,captured.yaw,mocapWeight);
            pitch=Mathf.LerpAngle(pitch,captured.pitch,mocapWeight);
            freePitch=Mathf.LerpAngle(freePitch,captured.pitch,mocapWeight);
        }
        if(strideFit>0f) RollStride(side,p,stance,cadence,ref goal,ref lift,ref pitch,ref freePitch);
        StabilizeFoot(i,p,stance,blend,strike,plantedReach,Mathf.Max(openPlay*turning,Mathf.Abs(plantTurn)),
            natural,ref goal,ref footYaw);
        Vector3 gaitGoal=goal;
        ShapeShoulderStep(i,p,stance,ref goal);
        ApproachBall(i,p,stance,blend,strike,controlsBall,ref goal,ref footYaw,ref pitch);
        // General dribbling guides the swing. A timed touch or a contested
        // reach may still take over the foot when it plays the ball.
        if(controlsBall && Mathf.Max(shield,press)<.08f && i!=shoulderStepFoot)
            gaitGoal=goal;
        PoseContact(i,strike,k,ref goal,ref footYaw,ref pitch);
        PoseDribbleTap(i,controlsBall,ref goal,ref footYaw,ref pitch);
        float action=Ease(.018f,.087f,(goal-gaitGoal).magnitude);
        if(mocapWeight>.001f)
        {
            // A timed tap owns the striking boot even when its target happens
            // to sit near the underlying stride.
            float tap=dribbleTap.foot==i?dribbleTap.Weight(dribbleTap.Age(matchSampleTime)):0f;
            float recovery=recoveringTap.foot==i?recoveringTap.Weight(recoveringTap.Age(matchSampleTime)):0f;
            action=Mathf.Max(action,Mathf.Max(tap,recovery)*DribbleHandoff());
        }
        goal.x+=side*save*.11f;
        float contactLift=Mathf.Max(0,Mathf.Sin(Mathf.Deg2Rad*pitch))*.166f
                        +Mathf.Max(0,-Mathf.Sin(Mathf.Deg2Rad*pitch))*.055f;
        pitch=Mathf.Lerp(pitch,freePitch,freeGait);
        Quaternion bootRotation=Quaternion.Euler(pitch,footYaw,0);
        goal.y+=contactLift*(1f-freeGait);
        if(freeGait>.001f)
        {
            // Counter the rotation around the ankle so the loaded studs keep
            // their mark on the turf as the heel lands or the forefoot pushes off.
            Vector3 stud=pitch<0?HeelStud:ForefootStud;
            goal+=(Quaternion.Euler(0,footYaw,0)*stud-bootRotation*stud)*(freeGait*(1f-mocapWeight*(1f-strideFit)));
        }
        // Start loading the next support leg on its way down.
        bool planted=plants[i].planted;
        float landing=planted?1f:Ease(.88f,.99f,p);
        float supportWeight=SprintTouchActive?0f:openPlay*Ease(.55f,1.7f,move)*landing;
        float stanceProgress=planted?p/stance:0f;
        float pressure=planted ?
            Mathf.Lerp(.18f,1f,Ease(0f,.25f,stanceProgress))*(1f-.89f*Ease(.59f,1f,stanceProgress)) :
            .18f*landing;
        pressure*=natural*Mathf.Lerp(.88f,1f,outside);
        float floorY=goal.y-lift*blend;
        float soleWeight=mocapWeight*(1f-action)*(1f-strideFit);
        if(soleWeight > .001f)
        {
            // Stance is solved against this rig's outsole and boot pitch.
            float mocapFloor=-AthleteAppearance.BootBottom(pitch)-.001f;
            floorY=Mathf.Lerp(floorY,mocapFloor,soleWeight);
            goal.y=Mathf.Lerp(goal.y,mocapFloor+lift*blend,soleWeight);
            supportWeight=Mathf.Lerp(supportWeight,capturedGround,soleWeight);
            pressure=Mathf.Lerp(pressure,capturedGround*.79f,soleWeight);
        }
        if(strideFit>0f)
        {
            float load=planted?1f-Ease(.57f,1f,p/stance):0f;
            supportWeight=Mathf.Lerp(supportWeight,load,strideFit);
            pressure=Mathf.Lerp(pressure,load*Ease(0,.22f,p/stance),strideFit);
        }
        if(supportWeight>.001f)
        {
            // Include the toe and sole beyond the stud used as the pivot.
            float ankleOnTurf=-AthleteAppearance.BootBottom(pitch)-.0028f/scale;
            float clearance=Mathf.Clamp(ankleOnTurf-floorY,0f,supportWeight*.026f);
            floorY+=clearance;
            if(planted) goal.y+=clearance;
        }
        float swingProgress=Mathf.InverseLerp(stance,1f,p);
        float releaseProgress=Mathf.Lerp(.15f,.24f,braking);
        // Give the authored toe roll time to clear the turf. The contact
        // solver already fades the footprint as the studs rise.
        releaseProgress=Mathf.Lerp(releaseProgress,.34f,gaitCycleWeight);
        float releaseStart=Mathf.Lerp(.055f,.22f,gaitCycleWeight);
        float groundWindow=Mathf.Max(1f-Ease(releaseStart,releaseProgress,swingProgress),Ease(.76f,.93f,swingProgress));
        float movement=Mathf.Max(Ease(.17f,.91f,move),Ease(.12f,.55f,braking));
        float groundContact=Ease(.28f,.84f,locomotionWeight)*movement*
            (1f-action)*groundWindow;
        groundContact=Mathf.Lerp(groundContact,capturedGround*(1f-action),mocapWeight);
        groundContact=Mathf.Lerp(groundContact,planted?1f:(p<.78f?1-Ease(.005f,.036f,lift):0f),strideFit*(1-action));
        legGoals[i]=new LegGoal{ ankle=goal, boot=bootRotation, floorY=floorY,
            supportWeight=supportWeight, pressure=pressure, groundContact=groundContact, mocapWeight=soleWeight };
    }

    static float SwingVelocityCorrection(float time,float window)
    {
        float progress=Mathf.Clamp01(time/window);
        float remaining=1f-progress;
        return time*remaining*remaining*remaining*(1f+3f*progress);
    }

    void SettleOnSupport(float dt)
    {
        float load=0f;
        float bentLegReach=femur+tibia-.017f;
        for(int i=0;i<2;i++)
        {
            var target=legGoals[i];
            if(target.supportWeight<=.001f) continue;
            Vector3 toHip=transform.InverseTransformPoint(legs[i].upper.position)-target.ankle;
            toHip.y+=target.ankle.y-target.floorY;
            float horizontalSquared=toHip.x*toHip.x+toHip.z*toHip.z;
            // Fit the hip above the target while keeping a little knee flex.
            float reachableHeight=Mathf.Sqrt(Mathf.Max(0f,bentLegReach*bentLegReach-horizontalSquared));
            load=Mathf.Max(load,Mathf.Clamp(toHip.y-reachableHeight,0f,.094f)*target.supportWeight);
        }
        stanceLoad=Mathf.Lerp(stanceLoad,load,Damp(load>stanceLoad?47f:22f,dt));
        if(keeper || official || preparing || SprintTouchActive || carry>.36f || !ballAvailable) return;
        float room=Ease(2.00f,3.55f,contactLocal.magnitude)*Ease(.48f,.67f,strikeTime)*(1f-Ease(.02f,.14f,reception));
        hips.localPosition-=Vector3.up*(Mathf.Lerp(stanceLoad,load,load>stanceLoad?.72f:0f)*room);
    }

    const float ControlKneeBend=25f;

    // The final touch and challenge layers can move either ankle after
    // gait support has positioned the pelvis. Resolve them together before
    // solving either knee, so both legs share the same pelvis adjustment.
    void FitActionReach()
    {
        if(official || AtlasFootwork || ReactingToFoul || !ballAvailable ||
            slideWeight>.01f || headerIn>0f) return;

        // A keeper can run into position with the same reach limits as
        // an outfielder. Leave dives and collections to the save pose.
        if(keeper && (move<.4f || grip>.01f || collectWeight>.01f || saveTime<.72f ||
            (attemptAge>=0f && attemptAge<DiveDuration))) return;

        bool pickup=SprintTouchActive;
        bool recovery=tackleLossWeight>.001f || slideLift>0f;
        bool challenge=tackleBrace>.001f || tackleWeight>.001f || tackleRecovery>.001f;
        bool followThrough=!preparing && strikeTime>.05f && (passWeight>.001f || shotWeight>.001f);
        bool dribbling=FreeBalance && !preparing && passWeight<=.01f && shotWeight<=.01f &&
            move>=1.6f && (carry>=.1f || reception>=.1f || cue==MatchFeed.ContactKind.DribbleTap);
        if(!keeper && !pickup && !recovery && !challenge && !followThrough &&
            !ApplyingCushion && !dribbling) return;

        float maxReach=femur+tibia-.0005f;
        // Allow the kicking leg to extend through the delivery. Keep
        // more flex during a challenge and when landing over a tackle.
        float bend=recovery ? 32f : ControlKneeBend;
        if(!recovery && !pickup)
        {
            if(followThrough) bend=19f;
            else if(challenge) bend=21f;
        }
        float reach=ReachAtBend(bend);
        // During the lunge, release the hip as soon as the boot lifts.
        // Pulling the pelvis after a swinging foot makes the torso dip.
        const float tackleClearance=.021f;
        float plantHeight=challenge ? tackleClearance : .070f;
        float swingHeight=challenge ? tackleClearance : .032f;

        // Blend into the limit over the last few centimetres so the
        // knee can keep moving as the foot approaches full extension.
        const float blend=.012f;
        float Excess(float distance)
        {
            float x=distance-reach;
            if(x<=-blend) return 0f;
            return x>=blend ? x : (x+blend)*(x+blend)/(4f*blend);
        }
        float timeToTouch=Mathf.Abs(sprintTime-sprintDuration);
        bool needsReach=false;
        Vector3 shift=Vector3.zero;
        for(int i=0;i<2;i++)
        {
            ref var goal=ref legGoals[i];
            Vector3 hip=transform.InverseTransformPoint(legs[i].upper.position);
            Vector3 offset=goal.ankle-hip;
            float length=offset.magnitude;
            if(length<=reach-blend) continue;

            // Start from the boot position the original solve could reach.
            // Move the hips toward a planted foot or an imminent touch.
            needsReach=true;
            Vector3 axis=offset/length;
            length=Mathf.Min(length,maxReach);
            goal.ankle=hip+axis*length;
            float sole=goal.ankle.y*scale+BootSoleHeight(goal.boot);
            float plant=1f-Ease(.012f,plantHeight,sole);
            float ball=1f-StepClearance(i,hip,goal.ankle,goal.boot);
            float load=Mathf.Max(plant,ball);
            if(pickup && i==sprintFoot)
                load=Mathf.Max(load,1f-Ease(.034f,.10f,timeToTouch));
            shift+=axis*(load*Excess(length));
        }
        if(!needsReach) return;
        hips.localPosition+=Vector3.ClampMagnitude(shift,maxReach-reach);

        // Absorb the remaining reach in the swing leg. Keep loaded studs
        // fixed and preserve the receiving mark through impact.
        for(int i=0;i<2;i++)
        {
            ref var goal=ref legGoals[i];
            Vector3 hip=transform.InverseTransformPoint(legs[i].upper.position);
            Vector3 offset=goal.ankle-hip;
            float length=offset.magnitude;
            float correction=Excess(length);
            if(correction<=0f) continue;
            if(pickup && i==sprintFoot && timeToTouch<.034f) continue;
            float sole=goal.ankle.y*scale+BootSoleHeight(goal.boot);
            correction*=Ease(.012f,swingHeight,sole);
            Vector3 step=goal.ankle-offset*(correction/length);
            if(StepClearance(i,hip,step,goal.boot)>0f && StepClearance(i,hip,goal.ankle,goal.boot)>0f)
                goal.ankle=step;
        }
    }

    readonly Vector3[] bendHistory=new Vector3[2];

    // A volley can put the ankle directly in front of the hip. Projecting
    // a forward pole then changes sign as the leg passes through horizontal.
    // Turn the previous pole in the new bend plane without moving the boot.
    public static Vector3 ContinuousKneePole(Vector3 axis,Vector3 previous,Vector3 desired,float maxDegrees)
    {
        Vector3 start=Vector3.ProjectOnPlane(previous,axis);
        if(start.sqrMagnitude<.0001f) return desired;
        start.Normalize();
        if(desired.sqrMagnitude<.0001f) return start;
        float angle=Vector3.SignedAngle(start,desired,axis);
        return Mathf.Abs(angle)<=maxDegrees ? desired :
            Quaternion.AngleAxis(Mathf.Clamp(angle,-maxDegrees,maxDegrees),axis)*start;
    }

    // Collection, dives and post-contact poses can replace the gait's
    // knee plane. Check the finished pose, keeping the planted boot fixed.
    void StabilizeKneeDirections(float dt)
    {
        for(int i=0;i<2;i++)
        {
            var leg=legs[i];
            var hip=leg.upper.position;
            var ankle=leg.end.position;
            var axis=(ankle-hip).normalized;
            var bend=Vector3.ProjectOnPlane(leg.lower.position-hip,axis).normalized;
            var previous=bendHistory[i];
            if(Vector3.Dot(previous,bend)>.97f) continue;
            var direction=ContinuousKneePole(axis,previous,bend,dt*870f);
            if((direction-bend).sqrMagnitude<.00001f) continue;
            var boot=leg.end.rotation;
            AimBentLimb(leg,ankle,femur,tibia,direction);
            leg.end.rotation=boot;
        }
    }

    void SolveLegAim(int i,Vector3 goal,Quaternion bootRotation,Vector3 kneePole=default,float mocap=0f,float stepTime=0f)
    {
        var leg=legs[i];
        int side=i*2-1;
        Vector3 hip=transform.InverseTransformPoint(leg.upper.position);
        if(clearingFoulMark && !preparing && !hasKickPlant && shotWeight<.01f && passWeight<.01f)
            goal=ClearFoulMark(i,goal,bootRotation);
        Vector3 aim=goal-hip;
        float minimum=Mathf.Lerp(.10f,Mathf.Abs(femur-tibia)+.012f,slideGround);
        float d=Mathf.Clamp(aim.magnitude,minimum,femur+tibia-Mathf.Lerp(.0005f,.009f,shotWeight));
        if(kneePole.sqrMagnitude<.001f)
        {
            float flexed=FlexedDistance(i,d);
            // The sprint tuck runs after the boot solve. Ease into its
            // shorter leg length from the bend at the previous sample.
            if(livePose && stepTime>.0001f && stepTime<.075f && priorBend[i]>0f)
                flexed=Mathf.Max(flexed,Mathf.Min(d,ReachAtBend(Mathf.Min(155f,priorBend[i]+stepTime*720f))));
            d=flexed;
        }
        Vector3 axis=aim.normalized;
        Vector3 kneeForward=new Vector3(side*.075f,0,1);
        Vector3 bootForward=bootRotation*Vector3.forward;
        bootForward.y=0f;
        kneeForward=Vector3.Lerp(kneeForward,bootForward.normalized,
            locomotionWeight*Ease(.27f,1.32f,move)*(.37f+.35f*Mathf.Abs(plantTurn)));
        if(shotWeight>0)
        {
            Vector3 plane=swingDirection+new Vector3(side*(i==shotFoot?.19f:.12f),0,0);
            kneeForward=Vector3.Lerp(kneeForward,plane,shotWeight);
        }
        bool foulPose=kneePole.sqrMagnitude>.001f;
        if(foulPose) kneeForward=kneePole;
        else if(slideGround>0f) kneeForward=SlideKneeAim(i,kneeForward);
        else if(mocap>.001f)
        {
            var captured=i==0?sprintPose.left:sprintPose.right;
            kneeForward=Vector3.Slerp(kneeForward,captured.knee,mocap);
        }
        Vector3 forward=Vector3.ProjectOnPlane(kneeForward,axis).normalized;
        if(livePose && !keeper && !official && !AtlasFootwork && !foulPose && slideGround<=0f &&
            stepTime>.0001f && stepTime<.075f && passWeight>.01f && passFoot==i &&
            (passClock<0f ? plannedPoint.y : contactPoint.y)>.45f)
            forward=ContinuousKneePole(axis,transform.InverseTransformDirection(bendHistory[i]),forward,stepTime*870f);
        float hipToBend=(femur*femur-tibia*tibia+d*d)/(2*d);
        float across=Mathf.Sqrt(Mathf.Max(0,femur*femur-hipToBend*hipToBend));
        if(foulPose) forward=GroundedBend(forward,axis,hip+axis*hipToBend,across,.081f);
        else if(slideGround>0f) forward=ClearSlideKnee(i,axis,hip+axis*hipToBend,across,forward);
        Vector3 knee=hip+axis*hipToBend+forward*across;
        Vector3 ankle=hip+axis*d;
        leg.upper.rotation=transform.rotation*Quaternion.FromToRotation(Vector3.down,(knee-hip).normalized);
        leg.lower.rotation=transform.rotation*Quaternion.FromToRotation(Vector3.down,(ankle-knee).normalized);
        leg.end.rotation=transform.rotation*bootRotation;
    }

    void StabilizeFoot(int i,float phaseInStride,float stance,float gait,float strike,
        float plantedReach,float turningPlant,float natural,ref Vector3 goal,ref float footYaw)
    {
        ref var plant=ref plants[i];
        bool support=phaseInStride<stance && gait>.04f && strike<.03f;
        if(support)
        {
            if(!plant.planted)
            {
                plant.worldPosition=transform.TransformPoint(goal);
                if (plant.swingTracked)
                {
                    Vector3 carry=plant.swingPosition-plant.worldPosition;
                    carry.y=0f;
                    // Reuse the landing mark already reached by the swing,
                    // then put the body's weight over it in the support phase.
                    plant.worldPosition+=Vector3.ClampMagnitude(carry,.167f*scale)*natural;
                }
                plant.groundYaw=yaw+footYaw;
            }
            float yawLimit=Mathf.Lerp(48f,61f,natural);
            float fixedYaw=Mathf.Clamp(Mathf.DeltaAngle(yaw+footYaw,plant.groundYaw),-yawLimit,yawLimit);
            float roll=turningPlant*.85f*Ease(.58f,.96f,phaseInStride/stance);
            plant.yawOffset=fixedYaw*(1f-roll);
            Vector3 offset=transform.InverseTransformPoint(plant.worldPosition)-goal;
            offset.y=0;
            // Steer around the loaded forefoot while the rest of the boot turns.
            if(roll>.001f)
            {
                var flat=Quaternion.Euler(0,footYaw+fixedYaw,0);
                var rotated=Quaternion.Euler(0,footYaw+plant.yawOffset,0);
                offset+=flat*ForefootStud-rotated*ForefootStud;
            }
            footYaw+=plant.yawOffset;
            // Bound reach if a simulation correction accelerates the root mid-step.
            plant.liftOffset=Vector3.ClampMagnitude(offset,plantedReach);
            if (directionalStepFreedom > 0f)
                plant.liftOffset*=1f-DirectionalAnchorRelease(i,goal+plant.liftOffset);
            goal+=plant.liftOffset;
        }
        else
        {
            float swing=Mathf.InverseLerp(stance,1,phaseInStride);
            float release=1f-Ease(0f,Mathf.Lerp(.32f,.17f,natural),swing);
            if(strike>.03f || gait<=.04f)
            {
                plant.liftOffset=Vector3.zero;
                plant.yawOffset=0;
            }
            footYaw+=plant.yawOffset*release;
            goal+=plant.liftOffset*release;
            plant.swingPosition=transform.TransformPoint(goal);
            plant.swingTracked=swing>.69f && strike<.03f && natural>.10f;
        }
        plant.planted=support;
    }
}
