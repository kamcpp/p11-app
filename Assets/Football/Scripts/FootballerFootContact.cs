using UnityEngine;

public sealed partial class FootballerVisual
{
    internal bool BlueHourFootwork { get; set; }
    readonly float[] lastTurfLock=new float[2];
    readonly Vector3[] priorSwing=new Vector3[2];

    // The stride, the next touch and the plant can all request a different
    // ankle on the same step. Keep the final transition continuous without
    // moving a scheduled ball contact or delaying an actual strike.
    float RunningFootFreedom(int i)
    {
        bool keeperStep=keeper && !ReactingToFoul && !AtlasFootwork && contactLocal.sqrMagnitude>25f &&
            grip<.01f && collectWeight<.01f && (attemptAge<0f || attemptAge>=DiveDuration) && saveTime>.72f &&
            !preparing && cue==MatchFeed.ContactKind.None;
        if((!FreeBalance && !keeperStep) || !ballAvailable || ApplyingCushion || headerIn>0f ||
            (cue==MatchFeed.ContactKind.Header && cueAge<.51f) ||
            slideIn>0f || tackleWeight>.01f || shotWeight>.01f || wallMember) return 0f;
        if(AtDribbleContact(recoveringTap,i) ||
            (dribbleTap.valid && dribbleTap.foot==i && dribbleTap.Age(matchSampleTime)<.052f)) return 0f;
        float freedom=1f;
        if(preparing)
        {
            if(!IsFootPass(plannedKick)) return 0f;
            // A corner has a timed landing and backswing. Let them take
            // over before the running filter can drag either foot back.
            if(cornerPass && hasKickPlant) return 1f-passWeight;
            freedom=Ease(.020f,i==plannedFoot?.115f:.073f,plannedIn);
        }
        else if(passWeight>.001f || receiving)
            freedom=Ease(receiving?.038f:.15f,receiving?.132f:.25f,strikeTime);
        if(SprintTouchActive && i==sprintFoot)
            freedom*=Ease(.012f,.080f,sprintTime-sprintDuration);
        return freedom;
    }

    // Measure against the oriented boot. A nearby ball can be behind the
    // heel while the free foot is still travelling into its support step.
    float StepClearance(int i,Vector3 hip,Vector3 ankle,Quaternion boot)
    {
        var capped=hip+Vector3.ClampMagnitude(ankle-hip,femur+tibia-.0005f);
        var delta=contactLocal-capped;
        if(delta.sqrMagnitude>.45f*.45f) return 1f;
        var local=Quaternion.Inverse(boot)*delta;
        float distance=float.PositiveInfinity;
        foreach(var point in BootContactSamples[i])
            distance=Mathf.Min(distance,(local-point).sqrMagnitude);
        return Ease(.010f,.060f,Mathf.Sqrt(distance)*scale-PitchBall.Radius);
    }

    void SettleRunningFoot(int i,bool reset,float dt)
    {
        ref var plant=ref plants[i];
        if(reset || dt<=.0001f || !plant.hasSoleSample) return;
        float freedom=RunningFootFreedom(i);
        if(freedom<=.001f) return;
        ref var goal=ref legGoals[i];
        var ankle=goal.ankle;
        var hip=transform.InverseTransformPoint(legs[i].upper.position);
        freedom*=StepClearance(i,hip,ankle,goal.boot);
        if(freedom<=0f) return;
        float floor=-BootSoleHeight(goal.boot)/scale;
        float air=Ease(.009f,.065f,ankle.y-floor);
        float loaded=Mathf.Max(goal.contactLock,goal.pressure)*(1f-air);
        // Ease the pickup and return in the runner's frame. The support
        // foot instead stays anchored to the ground as the pelvis passes.
        var velocity=(ankle-priorAnkle[i])/dt;
        float redirect=Ease(2f,6f,(velocity-priorSwing[i]).magnitude);
        float swing=(1f-loaded)*Ease(1.5f,4.4f,velocity.magnitude);
        if(keeper) swing=Mathf.Max(swing,Ease(.9f,3.8f,velocity.magnitude));
        // A late change of support may briefly send the foot back to a
        // mark behind it. Carry the swing across that change of direction.
        if(Vector3.Dot(velocity,priorSwing[i])<0f)
            swing=Mathf.Max(swing,Ease(2f,6f,velocity.magnitude)*(1f-.45f*loaded));
        ankle=Vector3.Lerp(ankle,priorAnkle[i],swing*redirect*(1f-Damp(20f,dt)));

        // Keep a slow loaded stud in place. If the stride has to change
        // marks, roll the boot up and clear the turf on the way across.
        bool toe=(goal.boot*ForefootStud).y<(goal.boot*HeelStud).y;
        Vector3 last=toe?plant.lastToe:plant.lastHeel;
        Vector3 mark=transform.InverseTransformPoint(last)-goal.boot*(toe?ForefootStud:HeelStud);
        Vector3 drift=Vector3.ProjectOnPlane(ankle-mark,Vector3.up);
        float speed=drift.magnitude*scale/dt;
        float near=1f-Ease(.014f,.056f,ankle.y-floor);
        float grounded=1f-Ease(.012f,.044f,last.y-transform.position.y);
        float hold=grounded*near*(1f-Ease(1.2f,3.8f,speed));
        ankle-=Vector3.ClampMagnitude(drift,.065f)*hold;
        float pickup=near*Ease(1.8f,5.8f,speed)*(1f-hold);
        float flat=1f-Ease(.025f,.075f,Mathf.Abs((goal.boot*(ForefootStud-HeelStud)).y));
        ankle.y=Mathf.Max(ankle.y,floor+.045f*pickup*flat*grounded);

        // Bound sudden extension by the previous knee angle rather than
        // ankle speed alone. Let a loaded heel roll up around the toe.
        float bend=Mathf.Max(12f,priorBend[i]-dt*(330f+36f*move));
        float reach=ReachAtBend(bend);
        float excess=(ankle-hip).magnitude-reach;
        var boot=goal.boot;
        if(excess>0f)
        {
            if(toe && loaded>.01f && ankle.z<hip.z)
            {
                var rolled=goal.boot*Quaternion.Euler(Mathf.Min(20f,excess*490f)*loaded,0f,0f);
                ankle+=goal.boot*ForefootStud-rolled*ForefootStud;
                boot=rolled;
            }
            var flexed=hip+Vector3.ClampMagnitude(ankle-hip,reach);
            ankle=Vector3.Lerp(flexed,ankle,.5f*loaded);
        }
        freedom*=StepClearance(i,hip,ankle,boot);
        if(boot!=goal.boot) goal.boot=Quaternion.Slerp(goal.boot,boot,freedom);
        goal.ankle=Vector3.Lerp(goal.ankle,ankle,freedom);
    }

    float ReachAtBend(float degrees) =>
        Mathf.Sqrt(femur*femur+tibia*tibia+2f*femur*tibia*Mathf.Cos(degrees*Mathf.Deg2Rad));

    // Slow the supporting sole relative to the pitch. Once a stud is
    // loaded it can roll, but it should not chase a new local target.
    Vector3 SettleSupport(int i,Vector3 ankle,float floor,float age,float dt,bool pass)
    {
        var boot=legGoals[i].boot;
        bool toe=(boot*ForefootStud).y<(boot*HeelStud).y;
        var last=toe?plants[i].lastToe:plants[i].lastHeel;
        var mark=transform.InverseTransformPoint(last)-boot*(toe?ForefootStud:HeelStud);
        var drift=Vector3.ProjectOnPlane(ankle-mark,Vector3.up);
        var step=ankle-priorAnkle[i];
        float low=1f-Ease(.016f,.075f,ankle.y-floor);
        float planted=low*(1f-Ease(.012f,.056f,last.y-transform.position.y));
        float speed=drift.magnitude*scale/dt;
        float hold=planted*(1f-Ease(3.2f,6f,speed));
        float redirect=(step/dt-priorSwing[i]).magnitude;
        float brake=Ease(2f,7f,redirect)*(1f-Damp(14f,dt));
        if(pass && hasKickPlant)
        {
            // Yield to the planned footprint before the kicking leg swings.
            float remaining=plannedIn+kickPlantLanding;
            hold*=Ease(0f,.084f,remaining);
            brake*=Ease(3.5f,7f,redirect)*Ease(0f,.063f,remaining);
        }
        else
        {
            float swing=Ease(2f,6f,speed)*Ease(1f,4f,step.magnitude/dt);
            brake=Mathf.Max(brake,swing*(1f-Damp(16f,dt)));
            // Lower the foot on approach and give it room to leave the mark.
            float pace=Ease(3.2f,6f,move);
            float land=Ease(-.096f,-.036f,age)*(1f-Ease(-.035f,.002f,age));
            float descending=Ease(.6f,3.3f,-step.y/dt)*pace;
            ankle.y=Mathf.Lerp(ankle.y,floor,.24f*land*descending);
            // Start the backward sweep just before the sole meets the turf,
            // so the leg is already moving under the runner at touchdown.
            float sweep=Ease(-.057f,0f,age)*(1f-Ease(0f,.066f,age));
            float forward=Ease(-.18f,.08f,Vector3.Dot(ankle,localTravel));
            ankle-=localTravel*(.092f*sweep*pace*forward*(1f-hold));
            hold*=1f-.76f*pace*Ease(.0f,.038f,age);
            ankle.y=Mathf.Max(ankle.y,floor+.043f*planted*Ease(3.2f,6.4f,speed));
        }
        return ankle-Vector3.ClampMagnitude(drift,.135f)*hold-
            Vector3.ProjectOnPlane(step,Vector3.up)*(brake*(1f-hold));
    }

    // Route the short swing from the last touch toward the actual release
    // relative to the predicted hips. A full backswing may no longer fit.
    Vector3 ApproachPass(int i,Vector3 hip,Vector3 ankle,float turn,float dt)
    {
        var line=swingDirection.normalized;
        int side=2*i-1;
        var ball=transform.InverseTransformVector(plannedPoint-plannedRoot);
        var target=loftedPass ? ReleaseAnkle(ball,line,ReleaseYaw(line,side,true),side,true) :
            PassAnkle(ball,line,PassBootYaw(line,side),side,hip);
        var next=Vector3.Lerp(priorAnkle[i],target,dt/(plannedIn+dt));
        float late=1f-Ease(.033f,.115f,plannedIn);
        float extend=1f-Ease(0f,.067f,plannedIn);
        next=Vector3.Lerp(next,target,.32f*extend);
        return Vector3.Lerp(ankle,next,late*(.45f+.35f*turn));
    }

    // A defender can knock the ball away before the receiving step is
    // finished. Hold the loaded stud in pitch space, then roll off it as
    // the runner passes the footprint. Let a high trailing leg descend
    // on its existing arc instead of snatching it back under the hip.
    void CheckInterruptedTouch(int i,float dt)
    {
        if(!tackleLoss.valid || tackleLossAge<0f || tackleLossAge>.30f ||
            !plants[i].hasSoleSample || preparing || !ballAvailable || dt<=.0001f ||
            (cue!=MatchFeed.ContactKind.Touch && cue!=MatchFeed.ContactKind.DribbleTap)) return;
        ref var goal=ref legGoals[i];
        var hip=transform.InverseTransformPoint(legs[i].upper.position);
        if(StepClearance(i,hip,goal.ankle,goal.boot)<=0f) return;
        var ankle=goal.ankle;
        float floor=-BootSoleHeight(goal.boot)/scale;
        float lost=1f-Ease(.16f,.30f,tackleLossAge);
        float high=Ease(.14f,.26f,priorAnkle[i].y-floor);
        float drop=Ease(2.8f,5.5f,(priorAnkle[i].y-ankle.y)/dt);
        ankle=Vector3.Lerp(ankle,priorAnkle[i],lost*high*drop*(1f-Damp(16f,dt)));
        if(cue==MatchFeed.ContactKind.Touch && receiving && i!=strikingSide)
        {
            // Rock over the forefoot when keeping the full sole down
            // would drag the boot across the body.
            int side=2*i-1;
            var mark=plants[i].lastToe;
            var anchor=transform.InverseTransformPoint(mark)-goal.boot*ForefootStud;
            var drift=Vector3.ProjectOnPlane(anchor-ankle,Vector3.up);
            float hold=(1f-Ease(.007f,.035f,mark.y-transform.position.y))*
                (1f-Ease(.01f,.041f,ankle.y-floor))*lost;
            hold*=1f-Ease(femur+tibia-.11f,femur+tibia,(anchor-hip).magnitude);
            float roll=Ease(.032f,.13f,tackleLossAge)*(1f-Ease(.17f,.29f,tackleLossAge));
            var boot=goal.boot*Quaternion.Euler(25f*roll*hold,0,0);
            ankle+=Vector3.ClampMagnitude(drift,4.2f*dt)*hold;
            ankle+=(goal.boot*ForefootStud-boot*ForefootStud);
            ankle.x=Mathf.Lerp(ankle.x,side*Mathf.Max(.035f,side*ankle.x),lost);
            ankle.y=Mathf.Max(ankle.y,-BootSoleHeight(boot)/scale);
            if(StepClearance(i,hip,ankle,boot)>0f)
            {
                goal.boot=boot;
                goal.ankle=ankle;
            }
            return;
        }
        ankle.y=Mathf.Max(floor,ankle.y);
        if(StepClearance(i,hip,ankle,goal.boot)>0f) goal.ankle=ankle;
    }

    void TransferTouchStep(int i,bool reset,float dt)
    {
        if(reset || dt<=.0001f || !plants[i].hasSoleSample || !FreeBalance ||
            !ballAvailable || ApplyingCushion || headerIn>0f || bodyContactIn>0f ||
            tackleWeight>.01f || shotWeight>.01f || wallMember || cornerPass || slideIn>0f) return;
        bool pass=preparing && plannedKick==MatchFeed.ContactKind.FootRelease;
        bool through=!preparing && passWeight>.01f && passFoot==i && passClock>0f && passClock<.10f;
        bool pickup=SprintTouchActive;
        bool trap=receiving && cue==MatchFeed.ContactKind.Touch && cushionWeight>.01f;
        bool exchange=cue==MatchFeed.ContactKind.DribbleTap && dribbleTap.valid && carry>.01f &&
            i!=dribbleTap.foot && Mathf.Abs(dribbleTap.Age(matchSampleTime))<.24f;
        if(!pass && !through && !pickup && !trap && !exchange) return;
        float age=pickup?sprintTime-sprintDuration:0f;
        bool catching=pickup && i==sprintFoot;
        bool striking=pass && i==plannedFoot;
        bool support=!catching && !striking && !through && (!receiving || i!=strikingSide);
        float blend=pass ? 1f-Ease(.12f,.22f,plannedIn) : 0f;
        if(pickup) blend=Mathf.Max(blend,Ease(-.123f,-.048f,age)*(1f-Ease(.049f,.16f,age)));
        else if(trap) blend=Mathf.Max(blend,cushionWeight);
        // When another touch is queued, keep its approach clear. A slow
        // close-control step only needs help if the flat sole is sliding.
        if(!pass && !through && support)
        {
            if(pickup && dribbleTap.valid && dribbleTap.Age(matchSampleTime)<0f)
                blend*=Ease(2.6f,3.8f,move);
            if(exchange || trap)
            {
                ref var foot=ref legGoals[i];
                float height=foot.ankle.y+BootSoleHeight(foot.boot)/scale;
                var center=(HeelStud+ForefootStud)*.5f;
                var last=(plants[i].lastHeel+plants[i].lastToe)*.5f;
                var travel=transform.TransformPoint(foot.ankle+foot.boot*center)-last;
                float speed=Vector3.ProjectOnPlane(travel,Vector3.up).magnitude/dt;
                blend=Mathf.Max(blend,(1f-Ease(.012f,.04f,height))*Ease(2.7f,4.5f,speed));
            }
        }
        if(through) blend=Ease(.005f,.031f,passClock)*(1f-Ease(.034f,.096f,passClock));

        // Leave contact frames to the timed trap, tap and strike solvers.
        if(pass) blend*=Ease(.006f,.034f,plannedIn);
        if(catching) blend*=Ease(.005f,.032f,Mathf.Abs(age));
        if(receiving && strikingSide==i) blend*=Ease(.005f,.038f,strikeTime);
        if(dribbleTap.valid && dribbleTap.foot==i)
        {
            float tapAge=dribbleTap.Age(matchSampleTime);
            if(!striking && tapAge<.001f) return;
            blend*=Ease(.006f,.040f,Mathf.Abs(tapAge));
        }
        if(blend<=.001f || AtDribbleContact(recoveringTap,i)) return;

        ref var goal=ref legGoals[i];
        var hip=transform.InverseTransformPoint(legs[i].upper.position);
        var ankle=goal.ankle;
        float floor=-BootSoleHeight(goal.boot)/scale;
        if(StepClearance(i,hip,ankle,goal.boot)<=0f) return;
        float bend=Mathf.Max(24f,priorBend[i]-(410f+move*37f)*dt);
        if(support)
        {
            ankle=SettleSupport(i,ankle,floor,age,dt,pass);
            if(pass) bend*=Ease(.045f,.084f,plannedIn)*(1f-.55f*Ease(.46f,.64f,ankle.z));
        }
        else if(through)
        {
            // Preserve a little extension as the knee starts to fold.
            var leg=ankle-hip;
            float follow=ReachAtBend(priorBend[i])-leg.magnitude-.52f*dt;
            ankle+=leg.normalized*Mathf.Clamp(follow,0f,.043f);
        }
        else if(catching && age<0f && !striking)
        {
            bend=Mathf.Lerp(0f,Mathf.Max(30f,bend),Ease(2.2f,4.7f,move));
            if(!sprintControl && (ankle-hip).magnitude<ReachAtBend(15f)) return;
        }
        else
        {
            float turn=Ease(2f,7f,((ankle-priorAnkle[i])/dt-priorSwing[i]).magnitude);
            if(striking && plannedIn<.115f && plannedFacing.sqrMagnitude>.01f)
            {
                ankle=ApproachPass(i,hip,ankle,turn,dt);
                if(trap && strikingSide!=i)
                    ankle=Vector3.Lerp(ankle,priorAnkle[i],turn*Ease(.025f,.075f,plannedIn)*(1f-Damp(20f,dt)));
            }
            else
            {
                float recover=catching ? Ease(0f,.035f,age)*(1f-Ease(.035f,.09f,age)) : 0f;
                float slow=Mathf.Max(turn*(1f-Damp(20f,dt)),recover*(1f-Damp(10f,dt)));
                ankle=Vector3.Lerp(ankle,priorAnkle[i],slow);
            }
            if(striking) bend*=Ease(0f,.078f,plannedIn);
        }
        ankle=hip+Vector3.ClampMagnitude(ankle-hip,ReachAtBend(bend));
        ankle.y=Mathf.Max(floor,ankle.y);
        var result=Vector3.Lerp(goal.ankle,ankle,blend);
        if(StepClearance(i,hip,result,goal.boot)>0f) goal.ankle=result;
    }

    void LockTurfContacts(float dt,bool possession,bool reset)
    {
        bool releaseStride=strideFit<.5f && UseForwardContact(possession);
        bool carryingStride=possession && !keeper && !official && !AtlasFootwork && !preparing &&
            !SprintTouchActive && !ReactingToFoul && move>2.65f &&
            strikeTime>.28f && passWeight<.02f && shotWeight<.02f && cushionWeight<.02f &&
            tackleWeight<.018f && slideWeight<.018f && tackleLossWeight<.018f &&
            (plannedKick==MatchFeed.ContactKind.None || plannedIn<0f || plannedIn>.42f);
        bool walkingOut=!reset && !keeper && !official && !AtlasFootwork && !possession && !preparing &&
            !SprintTouchActive && ballAvailable && contactLocal.sqrMagnitude>4f*4f &&
            move>.41f && move<1.83f && localTravel.z>.70f && directionalStepFreedom<.13f && defendingStepRoom<.13f &&
            Vector3.Dot(runAcceleration,travelWorld)>1.08f && locomotionWeight>.28f &&
            (plannedKick==MatchFeed.ContactKind.None || plannedIn<0f || plannedIn>.50f);
        bool fastRedirect=!reset && !keeper && !official && !AtlasFootwork && !possession && !preparing &&
            !SprintTouchActive && ballAvailable && contactLocal.sqrMagnitude>9f*9f &&
            move>4.1f && localTravel.z>.58f && Mathf.Abs(steeringSpeed)>185f &&
            defendingStepRoom<.13f && press<.15f && strikeTime>.55f && reception<.085f &&
            tackleWeight<.018f && slideWeight<.018f && tackleLossWeight<.018f &&
            (plannedKick==MatchFeed.ContactKind.None || plannedIn<0f || plannedIn>.50f);
        for(int i=0;i<2;i++)
        {
            float lastLock=lastTurfLock[i];
            lastTurfLock[i]=0f;
            if(ForwardFootLeavingTurf(i,dt,releaseStride,reset)) continue;
            ref var plant=ref plants[i];
            ref var target=ref legGoals[i];
            Vector3 heel=target.boot*HeelStud;
            Vector3 toe=target.boot*ForefootStud;
            bool onToe=toe.y<heel.y-.001f || (target.pivotStep>.55f && toe.y<heel.y+.003f);
            float height=(target.ankle.y+Mathf.Min(heel.y,toe.y))*scale;
            if(target.groundContact<=.001f || height>.066f)
            {
                plant.hasFootprint=false;
                continue;
            }
            var other=plants[1-i];
            bool otherBootAirborne=Mathf.Min(other.lastHeel.y,other.lastToe.y)>transform.position.y+.055f;
            if(carryingStride && (localTravel.z>.65f || otherBootAirborne) && plant.hasSoleSample &&
                lastLock<.44f && target.pressure<.43f &&
                Mathf.Min(plant.lastHeel.y,plant.lastToe.y)>transform.position.y+.069f &&
                !AtDribbleContact(dribbleTap,i) && !AtDribbleContact(recoveringTap,i))
            {
                // A dribble can leave the boot higher than the underlying
                // running cycle expects. Let it land before locking the turf.
                plant.hasFootprint=false;
                continue;
            }

            Vector3 forward=target.boot*Vector3.forward;
            float pitch=Mathf.Asin(-forward.y)*Mathf.Rad2Deg;
            float bootYaw=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
            // Let a new loading step keep the mark it actually reached,
            // even when a weakened footprint from the last stride is present.
            bool takingStep=walkingOut && plant.hasSoleSample && plant.hasFootprint && lastLock<.63f &&
                target.groundContact>.84f && target.pivotStep<.13f && height<.028f &&
                Mathf.Min(plant.lastHeel.y,plant.lastToe.y)-transform.position.y<.040f;
            bool existingFootprint=plant.hasFootprint && !takingStep;
            if(!existingFootprint)
            {
                if(height>.039f || target.groundContact<.50f) continue;
                Vector3 contact=transform.TransformPoint(target.ankle+(onToe?toe:heel));
                Vector3 lastContact=onToe?plant.lastToe:plant.lastHeel;
                Vector3 delta=Vector3.ProjectOnPlane(lastContact-contact,Vector3.up);
                // A stud can touch just before the stride enters stance. Keep
                // the mark reached on that frame if it is already at the turf.
                if(takingStep) contact+=delta;
                else if(plant.hasSoleSample && lastContact.y-transform.position.y<.035f)
                    contact+=Vector3.ClampMagnitude(delta,.155f);
                plant.footprintForward=transform.TransformDirection(Quaternion.Euler(0f,bootYaw,0f)*Vector3.forward);
                Vector3 span=plant.footprintForward*((ForefootStud.z-HeelStud.z)*scale);
                plant.footprintHeel=onToe?contact-span:contact;
                plant.hasFootprint=true;
            }

            float lockWeight=target.groundContact*(1f-Ease(.024f,.064f,height));
            if (BlueHourFootwork && !keeper && !official)
            {
                float loaded = Ease(.34f,.81f,target.pressure) * (1f-Ease(.020f,.057f,height));
                lockWeight = Mathf.Lerp(lockWeight,1f,.72f*loaded);
            }
            var direction=transform.InverseTransformDirection(plant.footprintForward);
            float footprintYaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
            // Keep the heel and toe along the original heading until the heel
            // comes up. The boot can then swivel around the loaded forefoot.
            float swivel=onToe ? Ease(2f,13f,pitch) : 0f;
            if(onToe && target.pivotStep>.001f)
            {
                float twist=Mathf.Abs(Mathf.DeltaAngle(bootYaw,footprintYaw));
                // A stationary pivot also needs heel clearance when the boot
                // swivels, even though the underlying adjustment step is flat.
                pitch=Mathf.Max(pitch,9f*target.pivotStep*lockWeight*Ease(3f,20f,twist));
                swivel=Mathf.Max(swivel,target.pivotStep*Ease(1.5f,7.5f,pitch));
            }
            Vector3 stud=onToe?ForefootStud:HeelStud;
            Vector3 marker=plant.footprintHeel+
                plant.footprintForward*((stud.z-HeelStud.z)*scale);
            Vector3 localMarker=transform.InverseTransformPoint(marker);
            if (directionalStepFreedom > 0f)
                lockWeight*=1f-DirectionalAnchorRelease(i,localMarker-target.boot*stud);
            // Do not pull a free boot back to a turn mark it has already left.
            Vector3 lastStud=onToe?plant.lastToe:plant.lastHeel;
            if(fastRedirect && existingFootprint && plant.hasSoleSample && lastLock<.40f &&
                target.pressure<.24f && Vector3.ProjectOnPlane(lastStud-marker,Vector3.up).sqrMagnitude>.16f*.16f)
                lockWeight=0f;
            target.boot=Quaternion.Euler(pitch,Mathf.LerpAngle(bootYaw,footprintYaw,lockWeight*(1f-swivel)),0f);
            Vector3 anchor=localMarker-target.boot*stud;
            anchor.y=target.ankle.y+(onToe?toe.y:heel.y)-(target.boot*stud).y;
            target.ankle=Vector3.Lerp(target.ankle,anchor,lockWeight);
            target.ankle.y=anchor.y;
            target.contactLock=lockWeight;
            lastTurfLock[i]=lockWeight;
        }
    }

    bool AtDribbleContact(DribblePlan tap,int foot) =>
        tap.valid && tap.foot==foot && Mathf.Abs(tap.Age(matchSampleTime))<.052f;

    void ReleaseTurfContacts(float dt)
    {
        float freedom=(1f-strideFit)*locomotionWeight*Ease(2.6f,4.2f,contactLocal.magnitude)*(1f-Ease(1.36f,2.10f,move));
        bool openPlay=freedom>.025f && !preparing && !SprintTouchActive &&
            tackleWeight<.02f && slideWeight<.02f && tackleLossWeight<.02f;
        for(int i=0;i<2;i++)
        {
            ref var plant=ref plants[i];
            ref var target=ref legGoals[i];
            if(directionalPlants[i].planted || directionalPlants[i].swinging) continue;
            Vector3 heel=target.ankle+target.boot*HeelStud;
            Vector3 toe=target.ankle+target.boot*ForefootStud;
            bool planted=target.contactLock>.84f && target.pressure>.32f;
            float previousTurf=Mathf.Min(plant.lastHeel.y,plant.lastToe.y)-transform.position.y;
            if(!openPlay || planted)
            {
                plant.lifting=false;
            }
            else if(plant.wasLoaded && previousTurf<.028f && target.contactLock<.79f)
            {
                plant.lifting=true;
                plant.releaseAge=0f;
                plant.liftFromToe=plant.lastToe.y<=plant.lastHeel.y+.002f;
                plant.releaseMark=plant.liftFromToe ? plant.lastToe : plant.lastHeel;
            }
            plant.wasLoaded=openPlay && (planted || plant.wasLoaded &&
                target.contactLock>=.79f && previousTurf<.028f);
            if(!plant.lifting) continue;

            plant.releaseAge+=dt;
            float release=Ease(.015f,.126f,plant.releaseAge);
            if(release>=1f)
            {
                plant.lifting=false;
                continue;
            }
            // Carry the last supporting stud into the first part of the swing.
            // Once the boot has lifted, the existing cycle takes over completely.
            Vector3 current=plant.liftFromToe ? toe : heel;
            Vector3 match=transform.InverseTransformPoint(plant.releaseMark)-current;
            match.y=0f;
            float reach=Mathf.Lerp(.13f,.18f,Ease(.50f,1.65f,move));
            target.ankle+=Vector3.ClampMagnitude(match,reach)*freedom*(1f-release);
            float clearance=.052f/scale*Mathf.Sin(Mathf.PI*Ease(0f,.139f,plant.releaseAge));
            target.ankle.y+=Mathf.Clamp(clearance-Mathf.Min(heel.y,toe.y),0f,.057f/scale)*freedom;
        }
    }

    void FitFootprintReach()
    {
        if(legGoals[0].contactLock+legGoals[1].contactLock<=.001f) return;
        const float flexedReach=Femur+Tibia-.012f;
        Vector3 original=hips.localPosition;
        int first=legGoals[0].pressure>legGoals[1].pressure?1:0;
        // Position the pelvis over the weaker contact first, then give the
        // weight-bearing leg priority. The player's pitch position stays set
        // by the match, while the rig makes room for the loaded knee.
        for(int pass=0;pass<2;pass++)
        {
            int i=(first+pass)%2;
            var target=legGoals[i];
            if(target.contactLock<=.001f) continue;
            Vector3 offset=target.ankle-transform.InverseTransformPoint(legs[i].upper.position);
            float distance=offset.magnitude;
            if(distance<=flexedReach) continue;
            // As a walker rolls off an unloaded toe, let the boot finish
            // rising rather than pulling the pelvis back toward that foot.
            float walkRelease=gaitCycleWeight*(1f-Ease(1.55f,2.65f,move))*
                (1f-Ease(.03f,.22f,target.pressure))*Ease(.08f,.28f,-(target.boot*Vector3.forward).y);
            float support=target.contactLock*(1f-.62f*walkRelease);
            // The late swing can still be pivoting around its final stud.
            // That pivot guides the shoe but can no longer carry the hips.
            support*=1f-strideFit*(1f-Ease(0f,.26f,target.pressure));
            Vector3 correction=offset*((1f-flexedReach/distance)*support);
            hips.localPosition+=Vector3.ClampMagnitude(correction,.125f);
        }
        hips.localPosition=original+Vector3.ClampMagnitude(hips.localPosition-original,.125f);

        for(int i=0;i<2;i++)
        {
            ref var target=ref legGoals[i];
            if(target.contactLock<.80f) continue;
            float pitch=Mathf.Asin(-(target.boot*Vector3.forward).y)*Mathf.Rad2Deg;
            Vector3 hip=transform.InverseTransformPoint(legs[i].upper.position);
            Vector3 reach=target.ankle-hip;
            bool trailing=Vector3.Dot(reach,localTravel)<-.20f;
            if(pitch<2f && (pitch<-.2f || !trailing)) continue;
            float excess=reach.magnitude-flexedReach;
            if(excess<=0f) continue;
            // Finish the push by lifting the heel around the same forefoot
            // stud when a sharp redirect uses the rest of the leg's reach.
            float rise=Mathf.Clamp(excess*480f,0f,Mathf.Clamp(48f-pitch,0f,29f));
            Vector3 toe=target.ankle+target.boot*ForefootStud;
            target.boot*=Quaternion.Euler(rise,0f,0f);
            target.ankle=toe-target.boot*ForefootStud;
            if(trailing)
            {
                // Once the heel has rolled as far as it can, let the stud
                // leave vertically instead of dragging it forward at toe-off.
                Vector3 span=target.ankle-hip;
                const float reachLimit=Femur+Tibia-.001f;
                float verticalReach=Mathf.Sqrt(Mathf.Max(0f,reachLimit*reachLimit-span.x*span.x-span.z*span.z));
                target.ankle.y+=Mathf.Clamp(-span.y-verticalReach,0f,.042f);
            }
        }
    }
}
