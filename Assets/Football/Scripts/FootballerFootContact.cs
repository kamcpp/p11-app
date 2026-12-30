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
        if((!FreeBalance && !keeperStep) || !ballAvailable || ApplyingCushion || headerIn>0f || RecoveringHeader ||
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

    bool livePose;
    readonly float[] earlierBend=new float[2];
    readonly float[] stepClearance=new float[2];
    float longStepTime, longStepRun;
    int longStepFoot;
    Vector3 longStepOffset, longStepLane, longStepMark;

    // A long push needs the body over the support leg before the toe
    // opens. Choose the advancing boot once, while there is time to swing.
    void ReadLongStep(MatchFeed.PlayerPose player,float time)
    {
        if(time<matchSampleTime || time>matchSampleTime+.3f) longStepTime=0;
        var tap=player.knockOnPreview.remaining>0f ? player.knockOnPreview : player.dribblePreview;
        if(!tap.AtTime(time) || tap.point.y>.20f || keeper || official || !posed) return;
        float contact=tap.tick/30f;
        if(longStepTime>0 && (Mathf.Abs(contact-longStepTime)<.01f || time-longStepTime<.045f)) return;
        var offset=tap.point-tap.playerPosition;
        var lane=Vector3.ProjectOnPlane(offset,Vector3.up);
        // A second push can arrive before there is time to exchange feet.
        // Reuse the advancing toe if the ball stays in the same lane.
        bool repeat=longStepTime>0f && contact>longStepTime && contact-longStepTime<.15f &&
            Vector3.Dot(longStepLane,lane.normalized)>.85f;
        float minimum=repeat ? .60f : .735f;
        if(lane.sqrMagnitude<minimum*minimum || lane.sqrMagnitude>1.1f*1.1f) return;
        // On a slow trap the existing heel lock already owns the
        // support mark. Only redirect a foot that is running onto the ball.
        longStepRun=Ease(1.1f,2.2f,tap.playerVelocity.magnitude);
        longStepOffset=offset;
        longStepTime=contact;
        longStepLane=lane.normalized;
        longStepMark=tap.point;
        if(repeat) return;
        var target=longStepMark-longStepLane*.27f;
        longStepFoot=(legs[0].end.position-target).sqrMagnitude<(legs[1].end.position-target).sqrMagnitude ? 0 : 1;
    }

    Vector3 LongStepTransfer()
    {
        float age=matchSampleTime-longStepTime;
        if(longStepTime<=0 || age<-.2f || age>.19f || preparing) return Vector3.zero;
        float reach=Mathf.Clamp(longStepOffset.magnitude-.63f,0f,.29f);
        float weight=Ease(-.19f,-.02f,age)*(1f-Ease(.025f,.19f,age));
        return (transform.InverseTransformDirection(longStepLane)-Vector3.up*.29f)*(reach*weight/scale);
    }

    float highTouchTime;
    int highFoot;
    Vector3 highPoint;

    // A descending ball above the ground-tap range needs a raised instep.
    // Keep the same receiving side while consecutive controls settle it.
    void ReadHighControl(MatchFeed.PlayerPose player,float time)
    {
        if(time<matchSampleTime || time>matchSampleTime+.3f) highTouchTime=0;
        var tap=player.dribblePreview;
        if(tap.remaining<=0f || tap.remaining>.22f || tap.point.y<.24f || tap.point.y>.84f) return;
        float contact=time+tap.remaining;
        if(Mathf.Abs(contact-highTouchTime)<.01f ||
            (highTouchTime>0 && time-highTouchTime<.018f && contact>highTouchTime)) return;
        if(highTouchTime<=0 || time-highTouchTime>.24f || time-highTouchTime<-.25f)
            highFoot=Vector3.Dot(tap.point-tap.playerPosition,transform.right)<0f ? 0 : 1;
        highTouchTime=contact;
        highPoint=tap.point;
    }

    // Final constraints are shared by all live actions. Use the same boot
    // surface that was used to plan the strike, after the gait has blended in.
    Vector3 LeatherOffset(int i, Vector3 ankle, Quaternion boot, Vector3 ball)
    {
        Vector3 local=Quaternion.Inverse(boot)*(ball-ankle);
        Vector3 closest=Vector3.zero;
        float best=float.PositiveInfinity;
        foreach(var sample in BootContactSamples[i])
        {
            Vector3 delta=local-sample;
            float square=delta.sqrMagnitude;
            if(square>=best) continue;
            best=square;
            closest=delta;
        }
        return boot*closest;
    }

    float LiveStrike(int i,out Vector3 ball)
    {
        ball=contactLocal;
        float clock;
        if(passWeight>.01f && passFoot==i) clock=passClock;
        else if(shotWeight>.01f && shotFoot==i) clock=shotClock;
        else if(!preparing && longStepTime>0 && Mathf.Abs(matchSampleTime-longStepTime)<.1f && i!=longStepFoot)
            return 0f;
        else if(dribbleTap.valid && dribbleTap.foot==i)
        {
            clock=dribbleTap.Age(matchSampleTime);
            if(Mathf.Abs(clock)>.095f) return 0f;
            return Ease(-.090f,-.005f,clock)*(1f-Ease(0f,.038f,clock));
        }
        else return 0f;
        if(clock<0f && preparing)
            ball=transform.InverseTransformPoint(plannedPoint);
        else if(clock>0f && cue==MatchFeed.ContactKind.FootRelease && passFoot==i &&
            contactPoint.y<.31f && (worldBall-contactPoint).sqrMagnitude>.04f)
            // A fast ground pass has already left the instep. Finish
            // against the launch point, not the next ball sample.
            ball=transform.InverseTransformPoint(contactPoint);
        return Ease(-.145f,-.02f,clock)*(1f-Ease(0f,.025f,clock));
    }

    // If the turf prevents the ankle descending, keep enough horizontal
    // distance from the hip for the two-link chain to retain its bend.
    static Vector3 RespectTurf(Vector3 hip, Vector3 ankle, float floor, float minLength)
    {
        if(ankle.y>=floor || hip.y<=floor) return ankle;
        float reach=minLength*minLength-(hip.y-floor)*(hip.y-floor);
        var across=Vector3.ProjectOnPlane(ankle-hip,Vector3.up);
        if(across.sqrMagnitude<reach) ankle=hip+across.normalized*Mathf.Sqrt(reach);
        ankle.y=floor;
        return ankle;
    }

    // A knee limit and a flat floor leave a circle of possible ankle
    // positions. Projecting straight out from under the hip can flip the
    // foot across that circle in one frame. Follow it from the last sole.
    public static Vector3 FollowSupportArc(Vector3 hip, Vector3 from, Vector3 target,
        float floor, float lower, float upper, float step)
    {
        var next=Vector3.MoveTowards(from,target,step);
        next.y=Mathf.Max(floor,next.y);
        float height=hip.y-next.y;
        var across=Vector3.ProjectOnPlane(next-hip,Vector3.up);
        float minSq=lower*lower-height*height;
        if(across.sqrMagnitude<minSq)
        {
            var start=Vector3.ProjectOnPlane(from-hip,Vector3.up);
            var end=Vector3.ProjectOnPlane(target-hip,Vector3.up);
            float reach=Mathf.Sqrt(minSq);
            if(start.sqrMagnitude<.0001f)
                start=end.sqrMagnitude>.0001f ? end : Vector3.forward;
            float angle=Vector3.SignedAngle(start,end,Vector3.up);
            float turn=step/Mathf.Max(reach,.01f)*Mathf.Rad2Deg;
            var direction=Quaternion.AngleAxis(Mathf.Clamp(angle,-turn,turn),Vector3.up)*start.normalized;
            next=hip+direction*reach-Vector3.up*height;
        }
        return hip+Vector3.ClampMagnitude(next-hip,upper);
    }

    // When the high boot sweeps back under the hip, a straight step
    // can cut through the knee's minimum reach and pop out sideways.
    // Turn the airborne leg on its arc while allowing the knee to fold.
    public static Vector3 RecoverVolleyBoot(Vector3 hip,Vector3 from,Vector3 target,
        float floor,float lower,float upper,float dt)
    {
        Vector3 axis=Vector3.RotateTowards(from-hip,target-hip,dt*13f,dt*4f);
        axis=axis.normalized*Mathf.Clamp(axis.magnitude,lower,upper);
        return RespectTurf(hip,hip+axis,floor,lower);
    }

    readonly bool[] rollingSole=new bool[2];
    readonly Vector3[] previousWorldBoot=new Vector3[2];
    Vector3 liveThrowStance,liveThrowLane;
    float redirectUntil;
    bool braceHighPass;
    Vector3 braceToe;
    int braceSide=-1;

    // Give an airborne support foot time to brake at its world-space
    // mark. A trailing foot needs to start crossing under the hips
    // before the final two samples of a running pass.
    public static Vector3 ApproachRunningPlant(Vector3 ankle,Vector3 previous,Vector3 mark,
        Vector3 travel,float floor,float clock,float speed,float dt)
    {
        // Follow a cubic approach from the last rendered position. The
        // remaining fraction telescopes across samples, reaching the same
        // footprint at either frame rate with zero terminal velocity.
        float Remaining(float seconds)
        {
            float t=Mathf.Clamp01(seconds/.133f);
            return t*t*(2f-t);
        }
        float start=Remaining(dt-clock);
        if(start<=.0001f) return ankle;
        float lead=Vector3.Dot(mark-previous,travel);
        float weight=Ease(3.2f,5f,speed)*Ease(.55f,.89f,lead/start)*
            Ease(.014f,.056f,previous.y-floor);
        mark.y=floor+.003f;
        var target=Vector3.Lerp(mark,previous,Remaining(-clock)/start);
        return Vector3.Lerp(ankle,target,weight);
    }

    // A longer approach to a stationary goal kick needs more lead
    // time than a first-time pass. Leave in-stride releases alone.
    public static float LowKickReach(float distance,float remaining,bool keeper)
    {
        // Opening early on a shorter stride would straighten the knee
        // too soon and make it fold again just before the strike.
        float lead=keeper ? .22f : Mathf.Lerp(.18f,.215f,Ease(1.32f,1.40f,distance));
        return Ease(1.24f,1.36f,distance)*(1f-Ease(keeper ? .08f : .065f,lead,remaining));
    }

    readonly Quaternion[] previousBootRotation=new Quaternion[2];
    bool ballOutForThrow;
    float tapTransferUntil;
    int tapSupport;

    void ResolveLiveBoots(float dt,bool reset)
    {
        // PoseHeader owns the boots through landing. Feeding the airborne
        // samples back into the ground solver would lift both feet again.
        if(!ballAvailable || ReactingToFoul || slideWeight>.01f || headerIn>0f || RecoveringHeader ||
            (keeper && ((attemptAge>=0 && attemptAge<DiveDuration) || saveTime<.52f)))
        {
            unsupportedTime=airTime=0f;
            rollUntil=closeUntil=-1f;
            return;
        }
        if(liveThrowIn>.45f)
            contactLocal=transform.InverseTransformPoint(ThrowApproachBall(worldBall,liveThrowStance,liveThrowLane,liveThrowIn));
        bool continuous=!reset && dt>.0001f && dt<.075f;
        // A second pass can follow the first by just one feed tick.
        // Carry both feet through the redirect and the support landing.
        if(!continuous)
        {
            redirectUntil=tapTransferUntil=-1f;
            unsupportedTime=airTime=0f;
            rollUntil=closeUntil=-1f;
        }
        if(preparing && plannedKick==MatchFeed.ContactKind.FootRelease &&
            cue==plannedKick && cueAge>=0f && cueAge+plannedIn<.15f)
            redirectUntil=matchSampleTime+plannedIn+.11f;
        bool redirect=cue==MatchFeed.ContactKind.FootRelease && matchSampleTime<redirectUntil;
        float radius=PitchBall.Radius/scale;
        float maxLength=ReachAtBend(16f);
        if(highPoint.y>.45f && dribbleTap.valid && Mathf.Abs(dribbleTap.Age(highTouchTime))<.025f &&
            matchSampleTime<highTouchTime && highTouchTime-matchSampleTime<.23f)
            highFoot=dribbleTap.foot;
        // Beyond the usual weight transfer, move the pelvis only by the
        // distance the toe cannot cover with the knee still flexed.
        float lead=matchSampleTime-longStepTime;
        if(!preparing && longStepTime>0 && lead>-.18f && lead<.19f && longStepOffset.sqrMagnitude>.89f*.89f)
        {
            float load=Ease(-.18f,-.016f,lead)*(1f-Ease(.025f,.19f,lead))*
                Ease(.89f,.925f,longStepOffset.magnitude);
            var lane=transform.InverseTransformDirection(longStepLane);
            var ball=transform.InverseTransformVector(longStepOffset);
            var hip=transform.InverseTransformPoint(legs[longStepFoot].upper.position);
            var reach=ball-lane*.27f-hip;
            float deficit=Mathf.Clamp(reach.magnitude-maxLength,0f,.19f);
            hips.localPosition+=reach.normalized*(load*deficit);
        }
        // A stationary volley needs a brace. A moving receiver or a foot
        // still controlling a previous touch must be free to step through.
        bool highPass=!keeper && passWeight>.01f && (passClock<0f?plannedPoint.y:contactPoint.y)>.31f;
        // Decide on approach. Braking after the release must not pin
        // a running support foot halfway through its recovery.
        if(!continuous || !highPass || cue==MatchFeed.ContactKind.DribbleTap)
            braceHighPass=false;
        else if(passClock<-.15f)
            braceHighPass=move<.8f;
        if(!braceHighPass || passFoot==braceSide) braceSide=-1;
        float braceWeight=highPass && braceHighPass
            ? Ease(-.22f,-.104f,passClock)*(1f-Ease(.05f,.24f,passClock))
            : 0f;
        for(int i=0;i<2;i++)
        {
            ref var goal=ref legGoals[i];
            var hip=transform.InverseTransformPoint(legs[i].upper.position);
            var ankle=goal.ankle;
            var boot=goal.boot;
            float floor=-BootSoleHeight(boot)/scale;
            float strike=LiveStrike(i,out var mark);
            float age=matchSampleTime-longStepTime;
            if(i==longStepFoot && longStepTime>0 && age>-.2f && age<.06f && !preparing)
            {
                float load=Ease(-.18f,-.016f,age)*(1f-Ease(0f,.06f,age));
                var line=transform.InverseTransformDirection(longStepLane);
                var roll=Quaternion.LookRotation(line)*Quaternion.Euler(3f,(2*i-1)*8f,0f);
                boot=goal.boot=Quaternion.Slerp(boot,roll,load);
                floor=-BootSoleHeight(boot)/scale;
                var target=transform.InverseTransformVector(longStepOffset);
                if(age>=0f) target=transform.InverseTransformPoint(longStepMark);
                var toe=target-line*radius-boot*new Vector3(0,-.044f,.19f);
                ankle=Vector3.Lerp(ankle,toe,load);
                mark=target;
                strike=Mathf.Max(strike,load);
            }
            else if(i!=longStepFoot && longStepRun>0f && longStepTime>0 && age>-.19f && age<.14f && !preparing)
            {
                // Land the support foot under the incoming hip. Keep its
                // mark in world space while the other toe plays the ball.
                var across=Vector3.Cross(Vector3.up,longStepLane)*(2*i-1);
                var plantPoint=longStepMark-longStepOffset+across*.16f+longStepLane*.07f;
                float weight=longStepRun*Ease(-.18f,-.046f,age)*(1f-Ease(.028f,.14f,age));
                var flat=Quaternion.LookRotation(transform.InverseTransformDirection(longStepLane));
                boot=goal.boot=Quaternion.Slerp(boot,flat,weight);
                floor=-BootSoleHeight(boot)/scale;
                var support=transform.InverseTransformPoint(plantPoint);
                support.y=floor+.003f;
                ankle=Vector3.Lerp(ankle,support,weight);
            }
            float controlAge=matchSampleTime-highTouchTime;
            if(i==highFoot && highTouchTime>0 && controlAge>-.23f && controlAge<.17f && !preparing &&
                !keeper && passWeight<.1f && shotWeight<.1f)
            {
                float lift=Ease(-.22f,-.015f,controlAge)*(1f-Ease(.025f,.17f,controlAge));
                mark=transform.InverseTransformPoint(highPoint);
                // The next strike can start while this instep is still
                // lowering. Transfer its aim off the previous contact,
                // otherwise the toe recoils to a point behind the runner.
                if(controlAge>=0f)
                {
                    if((mark-contactLocal).sqrMagnitude<.09f) mark=contactLocal;
                    else if(dribbleTap.valid && dribbleTap.foot==i && dribbleTap.Age(matchSampleTime)<0f)
                        mark=Vector3.Lerp(mark,contactLocal,Ease(.03f,.105f,controlAge));
                }
                var line=Vector3.ProjectOnPlane(mark-hip,Vector3.up).normalized;
                if(line.sqrMagnitude<.1f) line=Vector3.forward;
                var open=Quaternion.LookRotation(line)*Quaternion.Euler(-14f,(i*2-1)*23f,0);
                boot=goal.boot=Quaternion.Slerp(boot,open,lift);
                floor=-BootSoleHeight(boot)/scale;
                var cushion=mark-line*radius-boot*new Vector3(0,-.035f,.17f);
                ankle=Vector3.Lerp(ankle,cushion,lift);
                strike=Mathf.Max(strike,lift);
            }
            // A high control needs one raised boot. The other leg
            // should take the load even if the next tap is already queued.
            bool highSupport=highTouchTime>0 && highPoint.y>.45f && controlAge>-.17f &&
                controlAge<.17f && !preparing && i!=highFoot && !keeper;
            if(highSupport)
            {
                float load=Ease(-.17f,-.04f,controlAge)*(1f-Ease(.025f,.17f,controlAge));
                ankle=Vector3.Lerp(ankle,new Vector3(hip.x,floor+.003f,hip.z-.08f),load);
                strike*=1f-load;
            }
            if(tackleWeight>.01f && tackleFoot==i && tackleReach<1.32f && tackleAge<.07f)
            {
                mark=transform.InverseTransformPoint(tacklePoint);
                strike=Mathf.Max(strike,Ease(-.11f,-.01f,tackleAge)*(1f-Ease(0f,.07f,tackleAge)));
            }
            // Lift the instep before a first-time volley. The incoming
            // mark can be higher than a ground kick or on the other side
            // of the running player's current stance.
            bool volleyShot=shotWeight>.01f && shotFoot==i && (shotClock<0f?plannedPoint.y:contactPoint.y)>.82f;
            float volleyClock=volleyShot ? shotClock : passClock;
            if((volleyShot || highPass && i==passFoot) && volleyClock>-.235f && volleyClock<.16f && mark.y>.45f)
            {
                var line=Vector3.ProjectOnPlane(mark-hip,Vector3.up).normalized;
                if(line.sqrMagnitude<.1f) line=Vector3.forward;
                // Open the boot to use the inside of the instep on a
                // close volley. The heel can then follow the incoming
                // ball round the hip instead of recoiling under the knee.
                var impact=volleyClock<0f ? mark : transform.InverseTransformPoint(contactPoint);
                float close=Ease(-.18f,-.044f,volleyClock)*(1f-Ease(0f,.09f,volleyClock))*
                    (1f-Ease(.7f,.94f,(impact-hip).magnitude));
                // On a very close shot lift the toe under the ball and
                // open the instep. A straight jab would fold the shin
                // tightly against the thigh at waist height.
                float scoop=volleyShot ? close : 0f;
                var angle=Quaternion.LookRotation(line)*Quaternion.Euler(-22f-19f*scoop,
                    (12f+44f*close+22f*scoop)*(i*2-1),0f);
                float volley=Ease(-.235f,-.012f,volleyClock)*(1f-Ease(0f,.125f,volleyClock));
                boot=goal.boot=Quaternion.Slerp(boot,angle,volley);
                floor=-BootSoleHeight(boot)/scale;
                var normal=Vector3.Slerp(line,Vector3.up,.8f*scoop);
                var instep=mark-normal*radius-boot*new Vector3(0,-.04f,.17f);
                ankle=Vector3.Lerp(ankle,instep,volley);
                strike=Mathf.Max(strike,volley);
            }
            float swingLimit=0f;
            // For a low pass at the edge of the stride, start opening
            // the striking knee on approach, before the launch sample.
            if(preparing && plannedKick==MatchFeed.ContactKind.FootRelease && passFoot==i &&
                plannedPoint.y<.2f && plannedIn<.22f && plannedFacing.sqrMagnitude>.01f)
            {
                float distance=Vector3.ProjectOnPlane(plannedPoint-plannedRoot,Vector3.up).magnitude;
                float kickReach=LowKickReach(distance,plannedIn,keeper);
                if(kickReach>0f)
                {
                    swingLimit=Mathf.Lerp(16f,19f,Ease(1.32f,1.40f,distance));
                    var impact=transform.InverseTransformPoint(plannedPoint);
                    var toe=impact-boot*new Vector3(0f,-.045f,.18f);
                    var extended=hip+Vector3.ClampMagnitude(toe-hip,maxLength);
                    ankle=Vector3.Lerp(ankle,extended,kickReach);
                }
            }
            // Open the knee on the way into a distant bouncing ball.
            // Keeping the heel in the backswing until impact would leave
            // only a frame to cover the last part of the stride.
            if(preparing && i==plannedFoot && plannedIn<.17f && plannedPoint.y>.25f &&
                plannedPoint.y<.8f && (plannedPoint-plannedRoot).sqrMagnitude>1.3f*1.3f)
            {
                var target=transform.InverseTransformPoint(plannedPoint);
                var lane=Vector3.ProjectOnPlane(target-hip,Vector3.up).normalized;
                var angle=Quaternion.LookRotation(lane)*Quaternion.Euler(-8f,0f,0f);
                float load=Ease(.17f,.035f,plannedIn);
                boot=goal.boot=Quaternion.Slerp(boot,angle,load);
                floor=-BootSoleHeight(boot)/scale;
                var toe=target-lane*radius-boot*new Vector3(0f,-.044f,.19f);
                ankle=Vector3.Lerp(ankle,toe,load);
            }
            if(strike>0f && (mark.y<.85f || (highPass || volleyShot) && mark.y<1.22f))
            {
                var delta=LeatherOffset(i,ankle,boot,mark);
                float gap=delta.magnitude-radius;
                if(gap>.001f)
                    ankle+=delta.normalized*(strike*Mathf.Min(.52f,gap));
            }

            // Bring the instep through sooner on a sprinting shot. A
            // deeply folded heel cannot cover a long reach in one step.
            if(preparing && plannedKick==MatchFeed.ContactKind.Shot && plannedFoot==i &&
                plannedPoint.y<.2f && plannedIn<.18f && move>4f)
            {
                var lane=Vector3.ProjectOnPlane(plannedPoint-plannedRoot,Vector3.up);
                float load=Ease(.21f,.12f,plannedIn)*Ease(4f,6f,move)*Ease(.9f,1.14f,lane.magnitude);
                var contact=transform.InverseTransformPoint(plannedPoint);
                var toe=contact-boot*new Vector3(0f,-.044f,.19f);
                ankle=Vector3.Lerp(ankle,hip+Vector3.ClampMagnitude(toe-hip,maxLength),load);
            }
            // Below sprint speed, start bringing the free boot forward
            // early when changing feet after a long touch.
            if(!preparing && dribbleTap.valid && i==dribbleTap.foot && i!=longStepFoot &&
                age>.08f && age<.24f && longStepRun>.5f && move<6.45f && cue==MatchFeed.ContactKind.DribbleTap)
            {
                float next=dribbleTap.Age(matchSampleTime);
                if(next>-.11f && next<0f)
                {
                    var offset=LeatherOffset(i,ankle,boot,contactLocal);
                    float gap=offset.magnitude-radius;
                    if(gap>0f) ankle+=offset.normalized*Mathf.Min(.24f,gap)*Ease(-.11f,-.02f,next);
                }
            }
            // Establish a split stance before bending over the throw-in.
            // Keep the boots on the turf as the hands take the ball.
            float pickup=liveThrowIn>0f ? 1f-Ease(.52f,.67f,liveThrowIn) :
                cue==MatchFeed.ContactKind.ThrowIn && liveThrowLane.sqrMagnitude>.1f &&
                (liveThrowStance-transform.position).sqrMagnitude<2f ? 1f-Ease(0f,.16f,cueAge) : 0f;
            float brace=passFoot!=i ? braceWeight : 0f;
            float stance=Mathf.Max(pickup,brace);
            Vector3 supportMark=new Vector3((2*i-1)*.17f,0f,(1-2*i)*.09f);
            if(stance>0f)
            {
                int side=2*i-1;
                var plantRotation=Quaternion.Euler(0,side*14f,0);
                if(pickup>0f)
                {
                    var lane=Quaternion.LookRotation(liveThrowLane);
                    var foot=liveThrowStance+lane*(supportMark*scale);
                    supportMark=transform.InverseTransformPoint(foot);
                    plantRotation=Quaternion.Inverse(transform.rotation)*lane*plantRotation;
                }
                boot=goal.boot=Quaternion.Slerp(boot,plantRotation,stance);
                floor=-BootSoleHeight(boot)/scale;
                supportMark.y=floor+.003f;
                ankle=Vector3.Lerp(ankle,supportMark,stance);
            }
            var from=transform.InverseTransformPoint(previousWorldBoot[i]);
            if(continuous && preparing && hasKickPlant && !keeper && passFoot!=i &&
                passWeight>.2f && passClock>-.133f && passClock<0f && !highPass && !cornerPass &&
                kickPlantKind==MatchFeed.ContactKind.FootRelease && strike<.01f)
                ankle=ApproachRunningPlant(ankle,from,transform.InverseTransformPoint(kickPlant),
                    localTravel,floor,passClock,move,dt);
            float extensionLimit=maxLength, flexLimit=0;
            float minReach=0;
            float previousBend=earlierBend[i];
            if(!continuous)
            {
                rollingSole[i]=false;
                stepClearance[i]=recoveryLift[i]=0;
            }
            if(continuous && plants[i].hasSoleSample)
            {
                // A loaded heel and toe stay on the same patch of turf. A
                // long change of mark needs an unloaded swing between them.
                var plant=plants[i];
                float previousHeight=Mathf.Max(plant.lastHeel.y,plant.lastToe.y)-transform.position.y;
                // During a stationary pivot the hip can turn faster than
                // the planted boot. Roll around the loaded forefoot instead
                // of rotating both studs about the middle of the sole.
                bool pivoting=false;
                bool beforeTrap=dribbleTap.valid && dribbleTap.foot!=i && goal.contactLock<.9f &&
                    (longStepTime<=0f || Mathf.Abs(age)>.22f) &&
                    dribbleTap.Age(matchSampleTime)>-.23f && dribbleTap.Age(matchSampleTime)<0f;
                if(((move<1.6f && goal.contactLock>.9f && contactLocal.sqrMagnitude>4f) || (beforeTrap && move<3f)) &&
                    plant.lastToe.y-transform.position.y<.016f && strike<.01f && ankle.y-floor<.085f)
                {
                    var forward=transform.InverseTransformDirection(plant.lastToe-plant.lastHeel);
                    var turn=Vector3.SignedAngle(forward,boot*Vector3.forward,Vector3.up);
                    if(Mathf.Abs(turn)>dt*320f)
                    {
                        var pivot=Quaternion.AngleAxis(Mathf.Clamp(turn,-dt*320f,dt*320f)-turn,Vector3.up)*boot;
                        var anchor=transform.InverseTransformPoint(plant.lastToe)-pivot*ForefootStud;
                        if((anchor-hip).magnitude<=maxLength && (anchor-ankle).sqrMagnitude<.16f*.16f)
                        {
                            boot=goal.boot=pivot;
                            floor=-BootSoleHeight(boot)/scale;
                            ankle=anchor;
                            pivoting=true;
                        }
                    }
                }
                // Limit the angular speed of the two-link chain. At a full
                // extension a millimetre of ankle travel can flip the knee.
                bool kick=passWeight>.01f && passFoot==i || shotWeight>.01f && shotFoot==i;
                // Full-speed recovery needs a faster knee than a control
                // step, or both boots can stay high while the body advances.
                float running=Ease(3.2f,5.7f,move)*(1f-Ease(0f,.45f,strike));
                float rate=Mathf.Lerp(500f,730f,running);
                float extend=Mathf.Lerp(rate,kick?905f:566f,strike);
                float flex=Mathf.Lerp(rate,565f,strike);
                // Open the knee early enough for the final striking arc.
                if(kick && preparing && plannedIn<.13f)
                    extend=Mathf.Max(extend,870f*(1f-Ease(.065f,.13f,plannedIn)));
                bool trapping=i==highFoot && highTouchTime>0 && controlAge>-.20f && controlAge<0 && move<4.5f;
                // Start folding the incoming leg while the previous foot is
                // still finishing a long push, before the next tap is due.
                bool nextTap=!preparing && dribbleTap.valid && dribbleTap.foot==i && i!=longStepFoot &&
                    longStepTime>0 && age>0 && age<.19f;
                float tapAge=nextTap ? dribbleTap.Age(matchSampleTime) : -1f;
                if(trapping) flex=Mathf.Max(flex,830f);
                // Only sprinting needs an earlier, faster pickup. Slower
                // touches need room to reverse into extension at contact.
                float sprintTap=nextTap ? Ease(6.25f,6.65f,previousVelocity.magnitude) : 0f;
                if(tapAge>-.085f && tapAge<0f)
                    flex=Mathf.Lerp(flex,Mathf.Max(flex,710f),sprintTap);
                // Brake the upswing before the knee folds for contact,
                // then open it gradually as the leg follows through.
                if(highPass && passFoot==i && passClock<-.08f && passClock>-.18f && priorBend[i]<78f && plannedPoint.y>.45f)
                    extend=Mathf.Min(extend,300f);
                if(highPass && passFoot==i && passClock>=0f && passClock<.11f && priorBend[i]>92f)
                    extend=Mathf.Min(extend,Mathf.Lerp(210f,rate,Ease(.033f,.11f,passClock)));
                float lower=ReachAtBend(Mathf.Min(155f,priorBend[i]+dt*flex));
                float upper=ReachAtBend(Mathf.Max(16f,priorBend[i]-dt*extend));
                // Ease through the turning point instead of switching
                // directly from full flexion speed to full extension.
                if(previousBend>0f)
                {
                    float change=priorBend[i]-previousBend;
                    // Ease through the apex even while winding up. Leave
                    // the last approach to a stamped contact unconstrained.
                    float turnRate=strike<.1f ? 235f : 160f;
                    if(strike<.1f || preparing && plannedIn>.025f && plannedIn<.07f && priorBend[i]<90f)
                    {
                        if(change>3f) upper=Mathf.Min(upper,ReachAtBend(Mathf.Max(16f,priorBend[i]-dt*turnRate)));
                        if(change< -3f) lower=Mathf.Max(lower,ReachAtBend(Mathf.Min(155f,priorBend[i]+dt*turnRate)));
                    }
                }
                // Allow some extra bend for the last millimetres of ball
                // clearance when a loaded foot cannot move downwards.
                if(cue==MatchFeed.ContactKind.DribbleTap)
                    flexLimit=cueAge<.12f ? lower : ReachAtBend(Mathf.Min(155f,priorBend[i]+dt*690f));
                // On an interception the free boot may meet the ball
                // without a kick cue. Keep the same knee speed limit while
                // rolling around it as on the approach.
                else if(cue==MatchFeed.ContactKind.None && strike<.01f)
                    flexLimit=lower;
                extensionLimit=upper;
                // Keep the recovering leg on its swing arc through the
                // pickup, including the first frame after the ball leaves.
                bool delivery=keeper && (preparing || passWeight>.01f) ||
                    brace>0f ||
                    cue==MatchFeed.ContactKind.ThrowIn;
                if(delivery || redirect || (longStepTime>0 && age>-.21f && age<.19f && !preparing) ||
                    (cue==MatchFeed.ContactKind.DribbleTap && cueAge>.13f &&
                    (priorAnkle[i]-contactLocal).sqrMagnitude<.36f*.36f))
                {
                    var previous=transform.InverseTransformPoint((plant.lastHeel+plant.lastToe)*.5f)
                        -priorBoot[i]*((HeelStud+ForefootStud)*.5f);
                    float speed=redirect ? (kick ? 11f : 4f) : preparing ? 7f : Mathf.Lerp(10f,14f,strike);
                    if(redirect) flexLimit=lower;
                    // The swing limit is in world space. A sprint already
                    // uses much of that speed just keeping pace with the hips.
                    if(i==longStepFoot && !preparing && age<.01f)
                        speed+=Mathf.Clamp(move-5f,0f,3f)*strike*(1f+.4f*Ease(6f,7.5f,move));
                    if(nextTap && tapAge<0f)
                        speed+=6.7f*Ease(-.125f,-.072f,tapAge)*Mathf.Lerp(strike,1f,.25f*sprintTap);
                    if(delivery)
                    {
                        previous=from;
                        // A low goal kick needs a faster forward arc than a punt.
                        bool groundKick=preparing && plannedPoint.y<.2f;
                        speed=kick ? (groundKick ? 16f : 12f) : 7f;
                    }
                    ankle=Vector3.MoveTowards(previous,ankle,dt*speed);
                }
                // Give an outgoing kick time to take over from a control
                // or challenge. A full, uninterrupted swing keeps its arc.
                bool exchange=preparing && kick &&
                    (cue==MatchFeed.ContactKind.DribbleTap && cueAge<.12f ||
                     cue==MatchFeed.ContactKind.StandingTackle && cueAge<.13f);
                bool release=passWeight>.01f && passFoot==i && passClock>=0 && passClock<.032f;
                bool carrying=dribbleTap.valid && !kick && !keeper &&
                    (cue==MatchFeed.ContactKind.DribbleTap || Mathf.Abs(dribbleTap.Age(matchSampleTime))<.08f);
                if(carrying && !preparing && strike>.1f && dribbleTap.Age(matchSampleTime)<0)
                    ankle=Vector3.MoveTowards(from,ankle,dt*17f/scale);
                if(exchange || (keeper && !kick) || release)
                {
                    float speed=exchange ? 15.5f : keeper ? 11f : 16f;
                    ankle=Vector3.MoveTowards(from,ankle,dt*speed/scale);
                }
                var axis=ankle-hip;
                minReach=lower;
                float length=Mathf.Clamp(axis.magnitude,lower,upper);
                ankle=hip+axis.normalized*length;
                // Solving the knee can bring a swinging boot back to the
                // turf. Settle a reachable plant, otherwise unload it.
                var beforeTurf=ankle;
                ankle=RespectTurf(hip,ankle,floor,lower);
                if(!pivoting && previousHeight<.055f && ankle.y<floor+.05f && strike<.25f)
                {
                    var held=transform.InverseTransformPoint((plant.lastHeel+plant.lastToe)*.5f)
                        -boot*((HeelStud+ForefootStud)*.5f);
                    held.y=ankle.y;
                    float distance=(held-hip).magnitude;
                    float load=(1f-Ease(.014f,.046f,previousHeight))*(1f-Ease(.012f,.04f,ankle.y-floor));
                    // A loaded sole just short of its minimum reach needs
                    // a little more knee flexion. Lifting here would amplify
                    // a millimetre-scale deficit into a large horizontal step.
                    if(goal.contactLock>.9f && previousHeight<.015f && ankle.y-floor<.01f &&
                        contactLocal.sqrMagnitude>4f && (ankle-held).sqrMagnitude<.035f*.035f &&
                        distance<lower && distance>=lower-.006f)
                        lower=distance;
                    if(distance>=lower && distance<=upper)
                        ankle=Vector3.Lerp(ankle,held,load*(1f-Ease(.045f,.115f,(ankle-held).magnitude)));
                    // A small vertical change near extension can move the toe far.
                    float unload=Ease(.009f,.034f,(ankle-held).magnitude);
                    var lifted=RespectTurf(hip,ankle,floor+.046f*unload,lower);
                    held.y=lifted.y;
                    unload=Mathf.Max(unload,Ease(.023f,.067f,(lifted-held).magnitude));
                    if(previousHeight<.024f) stepClearance[i]=Mathf.Max(stepClearance[i],.046f*unload);
                }
                // Keep clearance through the whole transfer, including
                // intermediate poses that a slower display will skip.
                ankle=RespectTurf(hip,ankle,floor+stepClearance[i]*(1f-strike),lower);
                // Do not turn a whole toe roll into one frame of sideways
                // extension when the hip crosses above a loaded ankle.
                bool roll=rollingSole[i];
                rollingSole[i]=false;
                bool contact=cue==MatchFeed.ContactKind.DribbleTap && cueAge<.045f;
                bool projected=(ankle-beforeTurf).sqrMagnitude>.06f*.06f;
                float stride=dt*10f/scale;
                float threshold=roll || trapping ? stride : dt*17f/scale;
                if(liveThrowIn<0f && !contact && !kick && (strike<.1f || trapping && controlAge<-.10f) &&
                   (projected || roll || trapping) && (ankle-from).sqrMagnitude>threshold*threshold)
                {
                    bool loaded=goal.contactLock>.85f && previousHeight<.035f;
                    if(loaded || roll)
                    {
                        boot=goal.boot=Quaternion.RotateTowards(priorBoot[i],boot,dt*250f);
                        floor=-BootSoleHeight(boot)/scale;
                    }
                    // Unload the studs before transferring the support point.
                    float air=loaded ? .018f : .026f;
                    var aim=ankle;
                    if(loaded)
                    {
                        aim=from;
                        aim.y=floor+air;
                        stepClearance[i]=0;
                    }
                    var step=FollowSupportArc(hip,from,aim,floor+air,lower,upper,stride);
                    rollingSole[i]=(step-ankle).sqrMagnitude>.04f*.04f;
                    ankle=step;
                }
                stepClearance[i]=Mathf.Max(0,stepClearance[i]-dt*.48f);
            }
            ankle.y=Mathf.Max(floor,ankle.y);
            ankle=hip+Vector3.ClampMagnitude(ankle-hip,maxLength);
            // As the ball rolls between the boots, let the unloaded
            // receiving foot skim above the turf during the withdrawal.
            if(continuous && cue==MatchFeed.ContactKind.DribbleTap && cueAge>=0f && cueAge<.12f &&
                dribbleTap.valid && goal.contactLock<.1f && dribbleTap.foot!=i && (ankle-contactLocal).sqrMagnitude<.36f*.36f)
            {
                float release=Ease(0f,.038f,cueAge)*(1f-Ease(.085f,.12f,cueAge));
                ankle=RespectTurf(hip,ankle,floor+.038f*release,flexLimit);
            }
            // Clear the grass after a standing poke. Only lift the free
            // boot if its recovery would otherwise scrape along the turf.
            if(tackleWeight>.5f && tackleFoot==i && tackleAge>0f && tackleAge<.09f)
            {
                float lift=Ease(0f,.033f,tackleAge)*(1f-Ease(.04f,.09f,tackleAge));
                ankle=RespectTurf(hip,ankle,floor+.022f*lift,minReach);
            }
            if((ankle-contactLocal).sqrMagnitude<.43f*.43f)
            {
                for(int n=0;n<12;n++)
                {
                    var delta=LeatherOffset(i,ankle,boot,contactLocal);
                    float depth=radius-delta.magnitude;
                    if(depth<=0f) break;
                    var away=-delta.normalized;
                    if(ankle.y+away.y*depth<floor+.0001f)
                    {
                        // When the boot is trapped below the equator, slide
                        // around the near side instead of through the pitch.
                        away=Vector3.ProjectOnPlane(away,Vector3.up).normalized;
                        var shift=BootBallShift(ankle,contactLocal,boot,i,away,radius);
                        ankle+=shift.retreat<shift.lift ? away*shift.retreat : Vector3.up*shift.lift;
                    }
                    else ankle+=away*(depth+.0005f);
                    ankle.y=Mathf.Max(floor,ankle.y);
                    // Roll along the contact surface when the direct
                    // clearance would straighten a still-flexed leg.
                    // If the boot is pinned against the pitch, prioritize
                    // clearance over the bend rate on the last iterations.
                    if(n>=9) flexLimit=0;
                    var radial=ankle-hip;
                    ankle=hip+radial.normalized*Mathf.Clamp(radial.magnitude,flexLimit,extensionLimit);
                    ankle=RespectTurf(hip,ankle,floor,flexLimit);
                }
            }
            // The ball correction can move the sole outside the swing arc.
            // Keep deliberate strikes and close control on their contact marks.
            bool walkingPastBall=keeper && cue==MatchFeed.ContactKind.None;
            float withdrawal=walkingPastBall ? 9f : 14f;
            if(continuous && minReach>0f && strike<.1f && !preparing &&
                !(cue==MatchFeed.ContactKind.DribbleTap && cueAge<.13f) &&
                (ankle-from).sqrMagnitude>dt*dt*withdrawal*withdrawal &&
                (ankle-contactLocal).sqrMagnitude<.54f*.54f)
                ankle=WithdrawBoot(i,hip,from,ankle,boot,floor,minReach,extensionLimit,radius,dt,walkingPastBall);
            // A contested control can switch to a new target after the
            // reach projection. Roll along the reachable arc instead of
            // crossing the ball or dragging a loaded foot to the new mark.
            if(continuous && minReach>0f && !keeper && stance<=0f &&
                (cue==MatchFeed.ContactKind.DribbleTap || highSupport ||
                 cue==MatchFeed.ContactKind.FootRelease && cueAge<.09f && contactPoint.y>.55f))
            {
                float travel=(ankle-from).magnitude;
                float limit=dt*17f/scale;
                bool dragging=travel>.07f && ankle.y-floor<.014f && from.y-floor<.025f;
                if(travel>limit || dragging)
                {
                    float lift=dragging ? .026f : 0f;
                    var step=FollowSupportArc(hip,from,ankle,floor+lift,minReach,extensionLimit,limit);
                    if(LeatherOffset(i,step,boot,contactLocal).magnitude>=radius-.001f)
                        ankle=step;
                    else if(travel>limit)
                        ankle=WithdrawBoot(i,hip,from,ankle,boot,floor,minReach,extensionLimit,radius,dt,false);
                }
            }
            if(continuous && !keeper && minReach>0f)
            {
                // Distribute the lift and return over the free part of
                // the swing. Reserve the middle of the arc for ball contact.
                bool volley=highPass && passFoot==i && (passClock<0f ? plannedPoint.y : contactPoint.y)>.45f &&
                    (passClock<-.042f || passClock>.043f);
                bool reception=highFoot==i && highTouchTime>0 && controlAge>-.23f && controlAge<-.058f;
                bool sprint=move>9f && !preparing && passWeight<.01f && cue==MatchFeed.ContactKind.None;
                bool landing=preparing && passFoot!=i && passWeight>.2f && passClock<0f && passClock>-.12f;
                // Keep the longer forward swing on the same bounded arc
                // as the support landing as it crosses under the hip.
                float limit=volley ? 13f : reception ? 15f : sprint ? 15f : landing ? 16f : swingLimit;
                // Above-hip volleys still need their upward follow-through.
                bool recovering=volley && !preparing && passClock>.065f && passClock<.27f &&
                    from.y>floor+.08f && contactPoint.y<legs[i].upper.position.y &&
                    (transform.InverseTransformPoint(contactPoint)-hip).sqrMagnitude<.75f*.75f;
                if(recovering)
                {
                    var path=RecoverVolleyBoot(hip,from,ankle,floor,minReach,extensionLimit,dt);
                    if(LeatherOffset(i,path,boot,contactLocal).magnitude>=radius-.001f)
                        ankle=path;
                }
                else if(limit>0f && (ankle-from).sqrMagnitude>dt*dt*limit*limit/(scale*scale))
                {
                    var path=FollowSupportArc(hip,from,ankle,floor,minReach,extensionLimit,dt*limit/scale);
                    if(reception && path.y>floor+.10f)
                    {
                        // The shortest chord can double back over the knee
                        // when the approaching boot passes under the hip.
                        var axis=Vector3.RotateTowards(from-hip,ankle-hip,dt*18f,dt*5f);
                        axis=axis.normalized*Mathf.Clamp(axis.magnitude,minReach,extensionLimit);
                        path=RespectTurf(hip,hip+axis,floor,minReach);
                    }
                    if(LeatherOffset(i,path,boot,contactLocal).magnitude>=radius-.001f)
                        ankle=path;
                }
            }
            if(stance>0f)
            {
                if(cue==MatchFeed.ContactKind.ThrowIn && liveThrowIn<0f)
                    supportMark.y+=.078f*Mathf.Sin(Mathf.PI*stance);
                // Keep the planted forefoot on the pitch while the torso
                // turns into a stationary kick. A local mark rotates with it.
                if(brace>.01f && pickup<=0f)
                {
                    if(braceSide<0 && brace>.65f)
                    {
                        braceToe=transform.TransformPoint(supportMark+boot*ForefootStud);
                        if(plants[i].hasSoleSample && plants[i].lastToe.y-transform.position.y<.015f &&
                            (plants[i].lastToe-braceToe).sqrMagnitude<.13f*.13f)
                            braceToe=plants[i].lastToe;
                        braceSide=i;
                    }
                    if(braceSide==i)
                    {
                        var held=transform.InverseTransformPoint(braceToe)-boot*ForefootStud;
                        held.y=supportMark.y;
                        float length=(held-hip).magnitude;
                        if(length>=minReach && length<=extensionLimit)
                            supportMark=held;
                    }
                }
                ankle=Vector3.Lerp(ankle,supportMark,stance);
                ankle=hip+Vector3.ClampMagnitude(ankle-hip,maxLength);
            }
            // When the planted toe falls outside the reachable arc, step
            // off the old mark rather than snapping back under the hip.
            if(continuous && minReach>0f && brace>0f && (ankle-from).sqrMagnitude>dt*dt*25f)
            {
                var step=FollowSupportArc(hip,from,ankle,floor+.035f,minReach,extensionLimit,dt*5f);
                if(LeatherOffset(i,step,boot,contactLocal).magnitude>=radius-.001f)
                    ankle=step;
            }
            // During a change of support a flat boot cannot travel with
            // the hip. Settle short shifts, or roll off the forefoot when
            // a new mark lies beyond reach. Preserve the contact surface.
            if(continuous && stance<=0f && !keeper && ankle.y-floor<.016f &&
                cue==MatchFeed.ContactKind.DribbleTap)
            {
                var plant=plants[i];
                var heel=transform.InverseTransformPoint(plant.lastHeel);
                var toe=transform.InverseTransformPoint(plant.lastToe);
                var sole=boot*ForefootStud;
                float shift=(ankle+sole-toe).magnitude;
                if(plant.hasSoleSample && Mathf.Max(heel.y,toe.y)<.018f && shift>dt*1.25f)
                {
                    float lift=Ease(dt*1.25f,dt*2.35f,shift);
                    var roll=boot*Quaternion.Euler(8f*lift,0f,0f);
                    var pivot=ankle+sole-roll*ForefootStud;
                    pivot.y=Mathf.Max(pivot.y,-BootSoleHeight(roll)/scale);
                    float length=(pivot-hip).magnitude;
                    if(length>=minReach && length<=extensionLimit &&
                        LeatherOffset(i,pivot,roll,contactLocal).magnitude>=radius-.001f)
                    {
                        ankle=pivot;
                        goal.boot=boot=roll;
                    }
                }
            }
            // The free boot must not dart across the ball when the other
            // boot takes over a rapid tap.
            if(continuous && minReach>0f && cue==MatchFeed.ContactKind.DribbleTap &&
                cueAge>=0f && cueAge<.08f && dribbleTap.valid && i!=dribbleTap.foot && !preparing &&
                goal.contactLock>.8f && (ankle-from).sqrMagnitude>dt*dt*7f*7f)
            {
                // Roll the shoe gradually. Pitching the toe down all at
                // once raises the ankle floor and forces the knee sideways.
                var roll=Quaternion.RotateTowards(priorBoot[i],boot,dt*360f);
                var axis=Vector3.RotateTowards(from-hip,ankle-hip,dt*6f,dt*3f);
                var step=hip+axis.normalized*Mathf.Clamp(axis.magnitude,minReach,extensionLimit);
                step=RespectTurf(hip,step,-BootSoleHeight(roll)/scale,minReach);
                if(LeatherOffset(i,step,roll,contactLocal).magnitude>=radius-.001f)
                {
                    ankle=step;
                    goal.boot=boot=roll;
                }
            }
            // The stance can move a boot back through a stationary
            // ball after the sole has already been cleared. Stop on the
            // near side of the ball while bending down for a throw-in.
            if(pickup>0f && liveThrowIn>.45f)
            {
                var pickupBall=transform.InverseTransformPoint(ThrowPickupMark(liveThrowStance,liveThrowLane));
                for(int n=0;n<5;n++)
                {
                    var offset=LeatherOffset(i,ankle,boot,pickupBall);
                    if(offset.magnitude>=radius) break;
                    ankle-=offset.normalized*(radius-offset.magnitude+.001f);
                    ankle=RespectTurf(hip,ankle,floor,minReach);
                    ankle=hip+Vector3.ClampMagnitude(ankle-hip,extensionLimit);
                }
            }
            if(continuous && pickup>0f && liveThrowIn>.51f && minReach>0f)
            {
                var path=FollowSupportArc(hip,from,ankle,floor,minReach,extensionLimit,dt*17f/scale);
                var pickupBall=transform.InverseTransformPoint(ThrowPickupMark(liveThrowStance,liveThrowLane));
                if(LeatherOffset(i,path,boot,pickupBall).magnitude>=radius-.001f) ankle=path;
            }
            if(continuous && pickup>0f && liveThrowIn>0f)
            {
                // Lift the closing foot until the split stance is settled.
                float travel=Vector3.ProjectOnPlane(ankle-from,Vector3.up).magnitude;
                float air=.046f*Ease(dt*.65f,dt*3f,travel);
                ankle.y=Mathf.Max(ankle.y,floor+air);
            }
            goal.ankle=ankle;
        }
        if(continuous && !keeper) FinishLiveTap(dt,radius);
        // Correct at impact only. Chasing an outgoing pass on the next
        // sample makes the ankle double back during follow-through.
        bool released=cue==MatchFeed.ContactKind.FootRelease && cueAge>=dt-.0001f;
        if(continuous && (cue==MatchFeed.ContactKind.DribbleTap || cue==MatchFeed.ContactKind.FootRelease) &&
            cueAge>=0 && cueAge<.018f && (!preparing || plannedIn>.15f) && !released)
            SettleLiveTouch(radius);
        if(continuous && !keeper)
        {
            EaseCloseControl(dt,radius);
            RestoreRunningSupport(dt,radius);
        }
        for(int i=0;i<2;i++)
        {
            if(continuous) EaseBootHandoff(i,dt,radius);
            if(continuous && keeper && cue==MatchFeed.ContactKind.None && !preparing &&
                move>1f && contactLocal.sqrMagnitude<1f)
            {
                ref var goal=ref legGoals[i];
                var from=transform.InverseTransformPoint(previousWorldBoot[i]);
                float floor=-BootSoleHeight(goal.boot)/scale;
                var step=goal.ankle;
                if((step-from).sqrMagnitude>dt*dt*4f && step.y<floor+.02f)
                {
                    step.y=floor+.03f;
                    if(LeatherOffset(i,step,goal.boot,contactLocal).magnitude>=radius)
                        goal.ankle=step;
                }
            }
            earlierBend[i]=continuous ? priorBend[i] : 0f;
        }
        // At a sharp stop the travelling hip can leave both boots
        // above the turf even after the runner has slowed to a walk.
        if(continuous && !keeper && airTime>.115f && !preparing && plannedIn<0f &&
            contactLocal.sqrMagnitude>9f && cue==MatchFeed.ContactKind.None &&
            tackleWeight<.01f && passWeight<.01f && shotWeight<.01f && liveThrowIn<=0f &&
            Vector3.Dot(previousVelocity, transform.forward)<3f)
            LandBeforeReception(dt,radius);
        // Preserve the last part of the approach. The support leg may
        // already be loading for an immediate touch on the opposite side.
        if(continuous && !keeper && airTime>.052f && !preparing && plannedIn>.045f && plannedIn<.32f &&
            cue!=MatchFeed.ContactKind.DribbleTap && tackleWeight<.01f && liveThrowIn<=0f &&
            passWeight<.01f && shotWeight<.01f)
            LandBeforeReception(dt,radius);
    }

    // Before receiving, a horizontal plant can steal the foot that is
    // reaching for the pass. Only lower the nearer sole along its current
    // path, while it is still clear of the incoming ball.
    void LandBeforeReception(float dt,float radius)
    {
        float Height(int side) => legGoals[side].ankle.y*scale+BootSoleHeight(legGoals[side].boot);
        int i=Height(0)<Height(1)?0:1;
        float height=Height(i);
        if(height<.035f || height>.145f || priorBend[i]<25f) return;
        ref var g=ref legGoals[i];
        var hip=transform.InverseTransformPoint(legs[i].upper.position);
        float reach=ReachAtBend(Mathf.Max(18f,priorBend[i]-dt*760f));
        float horizontal=Vector3.ProjectOnPlane(g.ankle-hip,Vector3.up).sqrMagnitude;
        float lowest=hip.y-Mathf.Sqrt(Mathf.Max(0f,reach*reach-horizontal));
        float drop=Mathf.Min(height-.018f,dt*3.1f)*Ease(.052f,.10f,airTime);
        var next=g.ankle;
        next.y=Mathf.Max(lowest,next.y-drop/scale);
        if(next.y<g.ankle.y && (transform.TransformPoint(next)-previousWorldBoot[i]).sqrMagnitude<dt*dt*19f*19f &&
            LeatherOffset(i,next,g.boot,contactLocal).magnitude>radius+.10f/scale)
            g.ankle=next;
    }

    readonly Vector3[] bootVelocity=new Vector3[2], previousSwing=new Vector3[2];

    // A plant can replace the swing target twice in neighboring frames.
    // Brake before changing direction in world space, where a loaded
    // boot is stationary even as the player turns over it.
    public static float BootStepSpeed(Vector3 previous,Vector3 velocity,float clearance=1f)
    {
        float speed=velocity.magnitude;
        float back=-Vector3.Dot(previous,velocity)/Mathf.Max(.01f,speed);
        float brake=Ease(3.5f,7.5f,back);
        float limit=Mathf.Lerp(1.2f,19.5f,Ease(.025f,.052f,clearance));
        return Mathf.Min(speed,Mathf.Min(limit,Mathf.Lerp(19.5f,3.8f,brake)));
    }

    void EaseBootHandoff(int i,float dt,float radius)
    {
        ref var g=ref legGoals[i];
        var from=transform.InverseTransformPoint(previousWorldBoot[i]);
        var hip=transform.InverseTransformPoint(legs[i].upper.position);
        // A very quick shot off a tap can switch the nearest leather
        // sample from one side of the ball to the other. Carry the last
        // touch along the near surface while the striking foot loads.
        if(preparing && plannedFoot==i && plannedIn<.1f && plannedIn>.02f &&
            cue==MatchFeed.ContactKind.DribbleTap && cueAge<.1f && previousBallAvailable &&
            (g.ankle-from).sqrMagnitude>dt*dt*64f/(scale*scale))
        {
            var bootFrom=Quaternion.Inverse(transform.rotation)*previousBootRotation[i];
            var moving=from+transform.InverseTransformVector(worldBall-previousBall);
            if(LeatherOffset(i,moving,bootFrom,contactLocal).magnitude<radius+.035f/scale)
            {
                var low=ReachAtBend(Mathf.Min(155f,priorBend[i]+dt*700f));
                var high=ReachAtBend(Mathf.Max(16f,priorBend[i]-dt*750f));
                var roll=Quaternion.RotateTowards(bootFrom,g.boot,dt*480f);
                var held=TouchTarget(i,hip,moving,roll,radius,low,high,5);
                if((held-from).sqrMagnitude<dt*dt*64f/(scale*scale) &&
                    LeatherOffset(i,held,roll,contactLocal).magnitude>=radius-.001f)
                {
                    g.ankle=held;
                    g.boot=roll;
                }
            }
        }
        var velocity=transform.TransformVector(g.ankle-from)/dt;
        float floor=-BootSoleHeight(g.boot)/scale;
        bool takingTouch=dribbleTap.valid && dribbleTap.foot==i && Mathf.Abs(dribbleTap.Age(matchSampleTime))<.12f;
        float clearance=1f;
        // In a free sprint a changing target can pull the loaded foot
        // forward with the hip, then snap it back under the body. Brake
        // on touchdown and let the toe roll free as the heel rises.
        if(!keeper && !preparing && !takingTouch && liveThrowIn<=0f && move>5.5f &&
            Vector3.Dot(previousVelocity,velocity)>0f && (plannedIn<=0f || plannedIn>.25f) &&
            contactLocal.sqrMagnitude>4f && passWeight<.01f && shotWeight<.01f && tackleWeight<.01f)
        {
            float height=previousWorldBoot[i].y-transform.position.y+BootSoleHeight(previousBootRotation[i]);
            if(height<.03f && Vector3.Dot(previousWorldBoot[i]-legs[i].upper.position,previousVelocity)>-.18f*move)
                clearance=Mathf.Max(height,(g.ankle.y-floor)*scale);
        }
        // Include the preceding swing when the foot pauses for a
        // single sample. Otherwise it can reverse just as hard after it.
        float speed=BootStepSpeed(bootVelocity[i],velocity,clearance);
        if((!preparing || plannedIn>.15f && contactLocal.sqrMagnitude>2.25f) &&
            !takingTouch && liveThrowIn<=0f)
            speed=Mathf.Min(speed,BootStepSpeed((bootVelocity[i]+previousSwing[i])*.5f,velocity));
        // The last ball and turf corrections can bypass the swing's
        // earlier bend limits. Decelerate a fast reversal here as well,
        // keeping a scheduled impact and the following push-off intact.
        float change=priorBend[i]-earlierBend[i];
        bool turning=earlierBend[i]>0f && liveThrowIn<=0f && Mathf.Abs(change)>dt*320f &&
            !(preparing && plannedIn<.09f) && !(cueAge>=0f && cueAge<.035f);
        float flex=turning && change<0f ? 240f : 800f;
        // Let the knee take the load progressively after a fast tap.
        // Leave the actual impact and the following wind-up alone.
        if(!preparing && cue==MatchFeed.ContactKind.DribbleTap && cueAge>.02f && cueAge<.05f &&
            change < -dt*500f && priorBend[i]<35f && move>4f)
            flex=320f;
        float extend=turning && change>0f ? 240f : 880f;
        float lower=ReachAtBend(Mathf.Min(155f,priorBend[i]+dt*flex));
        float upper=ReachAtBend(Mathf.Max(16f,priorBend[i]-dt*extend));
        var boot=g.boot;
        if(g.ankle.y-floor<.025f && plants[i].hasSoleSample &&
            Mathf.Max(plants[i].lastToe.y,plants[i].lastHeel.y)-transform.position.y<.025f)
        {
            var prior=Quaternion.Inverse(transform.rotation)*previousBootRotation[i];
            if(Quaternion.Angle(prior,boot)>dt*720f)
                boot=Quaternion.RotateTowards(prior,boot,dt*480f);
        }
        float length=(g.ankle-hip).magnitude;
        bool shifting=cue==MatchFeed.ContactKind.DribbleTap && cueAge<.05f &&
            Vector3.ProjectOnPlane(velocity,Vector3.up).sqrMagnitude>36f;
        bool flatStride=g.ankle.y-floor<.016f && velocity.sqrMagnitude>4f &&
            plants[i].hasSoleSample && (shifting || Mathf.Max(plants[i].lastToe.y,plants[i].lastHeel.y)-transform.position.y<.016f);
        if(!flatStride && speed>=velocity.magnitude && boot==g.boot && length>=lower && length<=upper) return;
        float step=dt*speed/scale;
        floor=-BootSoleHeight(boot)/scale;
        var path=FollowSupportArc(hip,from,g.ankle,floor,lower,upper,step);
        if((path-from).sqrMagnitude>step*step+.0001f)
        {
            var axis=Vector3.MoveTowards(from,path,step)-hip;
            path=RespectTurf(hip,hip+axis.normalized*Mathf.Clamp(axis.magnitude,lower,upper),floor,lower);
        }
        float gap=LeatherOffset(i,path,boot,contactLocal).magnitude-radius;
        bool contact=cueAge>=0f && cueAge<dt-.0001f &&
            (cue==MatchFeed.ContactKind.FootRelease || cue==MatchFeed.ContactKind.DribbleTap ||
             cue==MatchFeed.ContactKind.Shot || cue==MatchFeed.ContactKind.CornerKick);
        if(contact && gap>.035f/scale && LeatherOffset(i,g.ankle,g.boot,contactLocal).magnitude<radius+.035f/scale)
            return;
        if(gap<0f)
        {
            var clear=TouchTarget(i,hip,path,boot,radius,lower,upper,6);
            if(LeatherOffset(i,clear,boot,contactLocal).magnitude<radius-.0005f)
            {
                // A stud can be caught between the ball and turf. Step
                // round on the approach side instead of crossing the ball.
                var away=Vector3.ProjectOnPlane(from-contactLocal,Vector3.up).normalized;
                var shift=BootBallShift(path,contactLocal,boot,i,away,radius);
                var axis=path+away*shift.retreat-hip;
                clear=RespectTurf(hip,hip+axis.normalized*Mathf.Clamp(axis.magnitude,lower,upper),floor,lower);
                if(LeatherOffset(i,clear,boot,contactLocal).magnitude<radius-.0005f) return;
            }
            path=clear;
        }
        if((path-from).sqrMagnitude>dt*dt*4f && path.y<floor+.016f &&
            (!contact || gap>.08f/scale) && plants[i].hasSoleSample &&
            (shifting || plants[i].lastHeel.y-transform.position.y<.016f))
        {
            var raised=FollowSupportArc(hip,from,path,floor+.022f,lower,upper,step);
            if(LeatherOffset(i,raised,boot,contactLocal).magnitude>=radius) path=raised;
        }
        g.ankle=path;
        g.boot=boot;
    }

    float unsupportedTime, airTime, closeUntil, rollUntil;
    int closeFoot, landingFoot;
    Vector3 landingMark;

    // A turn or an early windup can interrupt a running plant. Bring the
    // free foot down ahead of the travelling hip, hold the mark in world
    // space, then unload it before blending back into the next stride.
    void RestoreRunningSupport(float dt,float radius)
    {
        float left=legGoals[0].ankle.y+BootSoleHeight(legGoals[0].boot)/scale;
        float right=legGoals[1].ankle.y+BootSoleHeight(legGoals[1].boot)/scale;
        // The target may be grounded while the completed IK pose still
        // hovers. Count actual sole clearance through successive touches,
        // even at walking pace. Let a normal stride land on its own first.
        float LastHeight(int i) => previousWorldBoot[i].y-transform.position.y+
            BootSoleHeight(previousBootRotation[i]);
        airTime=Mathf.Min(LastHeight(0),LastHeight(1))>.043f ? airTime+dt : 0f;
        const float flight=.135f;
        bool landing=unsupportedTime>=flight && unsupportedTime<flight+.11f;
        // Keep the first reception on its own trajectory. Once the tap
        // starts, a slow carry may still need a separate support landing.
        bool receiving=!preparing && plannedIn>0f && plannedIn<.25f && move>5.5f;
        bool close=!preparing && (plannedIn>0f || cue==MatchFeed.ContactKind.DribbleTap || carry>.05f) && worldBall.y<.30f &&
            contactLocal.sqrMagnitude<(plannedKick==MatchFeed.ContactKind.None ? 2.56f : 1.44f);
        bool carrying=cue==MatchFeed.ContactKind.DribbleTap && !preparing &&
            passWeight<.01f && shotWeight<.01f && cueAge<.35f;
        bool overdue=carrying && airTime>.135f;
        if(overdue && unsupportedTime<flight) unsupportedTime=flight-dt*.5f;
        if((!landing && !overdue && Mathf.Min(left,right)*scale<.035f) ||
            (preparing && (plannedPoint-plannedRoot).magnitude>1.1f) ||
            ((move<2.5f || close || receiving) && !overdue && !(landing && carrying)) ||
            (liveThrowIn>0f && liveThrowIn<.78f) || tackleWeight>.05f || cue==MatchFeed.ContactKind.ThrowSetup ||
            passWeight>.01f && passClock>=-.06f || shotWeight>.01f && shotClock<.035f)
        {
            unsupportedTime=0f;
            return;
        }
        unsupportedTime+=dt;
        if(unsupportedTime<flight) return;
        float age=unsupportedTime-flight;
        if(age<dt)
        {
            landingFoot=left<right?0:1;
            if(shotWeight>.01f) landingFoot=1-shotFoot;
            else if(preparing) landingFoot=1-passFoot;
            else if(cue==MatchFeed.ContactKind.DribbleTap && dribbleTap.valid && (cueAge<.14f || overdue && close))
                landingFoot=1-dribbleTap.foot;
            if(overdue)
            {
                float a=LeatherOffset(0,legGoals[0].ankle,legGoals[0].boot,contactLocal).magnitude;
                float b=LeatherOffset(1,legGoals[1].ankle,legGoals[1].boot,contactLocal).magnitude;
                if(Mathf.Min(a,b)<radius+.15f/scale) landingFoot=a<b ? 1 : 0;
            }
            var hipWorld=legs[landingFoot].upper.position;
            landingMark=hipWorld+previousVelocity*(.083f-age);
            // A trailing leg during a slowing pass needs time to flex.
            // Set the heel down nearer the hips before the pass takes over.
            if(preparing && Vector3.Dot(previousWorldBoot[landingFoot]-hipWorld,previousVelocity)<0f)
                landingMark-=previousVelocity*(.06f*(1f-Ease(4f,5.5f,move)));
        }
        int i=landingFoot;
        if((preparing && i==passFoot) || age>.20f) return;
        ref var g=ref legGoals[i];
        if(LeatherOffset(i,g.ankle,g.boot,contactLocal).magnitude<radius+(overdue ? .045f : .12f)/scale) return;
        var hip=transform.InverseTransformPoint(legs[i].upper.position);
        var from=transform.InverseTransformPoint(previousWorldBoot[i]);
        var mark=transform.InverseTransformPoint(landingMark);
        float floor=-BootSoleHeight(g.boot)/scale;
        mark.y=floor+.003f/scale;
        float load=Ease(0f,.065f,age+dt)*(1f-Ease(.11f,.20f,age));
        var target=Vector3.Lerp(g.ankle,mark,load);
        // When shielding at walking pace, the ball can block the new
        // horizontal mark. Set the free boot down where it already is.
        if(overdue && move<2.5f && from.y-floor<.15f/scale)
        {
            target=Vector3.Lerp(g.ankle,from,load);
            target.y=Mathf.Lerp(g.ankle.y,mark.y,load);
        }
        float upper=ReachAtBend(Mathf.Max(16f,priorBend[i]-dt*740f));
        float fold=preparing ? Mathf.Lerp(760f,535f,Ease(4f,5.5f,move)) : 535f;
        float lower=ReachAtBend(Mathf.Min(155f,priorBend[i]+dt*fold));
        float speed=Vector3.ProjectOnPlane(target-from,Vector3.up).magnitude*scale/dt;
        float lift=.026f*Ease(.6f,1.4f,speed);
        var next=FollowSupportArc(hip,from,target,floor+lift/scale,lower,upper,dt*13f/scale);
        if(LeatherOffset(i,next,g.boot,contactLocal).magnitude>=radius &&
            (next-from).sqrMagnitude<dt*dt*17f*17f/(scale*scale))
            g.ankle=next;
    }

    void EaseCloseControl(float dt,float radius)
    {
        if(!previousBallAvailable || worldBall.y>.2f || contactLocal.sqrMagnitude>2.56f) return;
        bool windup=preparing && plannedKick==MatchFeed.ContactKind.FootRelease && plannedIn<.115f;
        if(!windup && cue!=MatchFeed.ContactKind.FootRelease && (!dribbleTap.valid || plannedIn<=0f)) return;
        float speed=(worldBall-previousBall).magnitude/dt;
        for(int i=0;i<2;i++)
        {
            ref var g=ref legGoals[i];
            var from=transform.InverseTransformPoint(previousWorldBoot[i]);
            var hip=transform.InverseTransformPoint(legs[i].upper.position);
            var prior=Quaternion.Inverse(transform.rotation)*previousBootRotation[i];
            float gap=LeatherOffset(i,from,prior,transform.InverseTransformPoint(previousBall)).magnitude-radius;
            float floor=-BootSoleHeight(g.boot)/scale;
            bool receivingTap=!preparing && cue==MatchFeed.ContactKind.None && dribbleTap.valid &&
                dribbleTap.foot==i && plannedIn>0f && plannedIn<.115f;
            float lower=ReachAtBend(Mathf.Min(155f,priorBend[i]+dt*680f));
            float upper=ReachAtBend(Mathf.Max(16f,priorBend[i]-dt*780f));
            // Start the last reach early on a long running touch. Keep travelling
            // with the ball if the next tap is only one feed tick away.
            bool chasing=!preparing && move>6.5f && contactLocal.magnitude>.82f &&
                dribbleTap.valid && i==dribbleTap.foot && plannedIn>0f && speed>3f && speed<8f;
            if(chasing && plannedIn<.115f && cue==MatchFeed.ContactKind.None)
            {
                var toward=LeatherOffset(i,g.ankle,g.boot,contactLocal);
                float excess=toward.magnitude-radius-6f*plannedIn/scale;
                if(excess>0f)
                {
                    float lead=.13f*(1f-Ease(.025f,.105f,plannedIn))/scale;
                    var aim=g.ankle+toward.normalized*Mathf.Min(lead,excess);
                    var path=Vector3.MoveTowards(from,aim,dt*18f/scale);
                    path.y=Mathf.Max(path.y,floor);
                    if((path-hip).magnitude<=upper && LeatherOffset(i,path,g.boot,contactLocal).magnitude>=radius)
                        g.ankle=path;
                }
            }
            // Leave no more than one normal swing step to the next
            // tap when sprinting out of a long push onto the other foot.
            if(!preparing && i!=longStepFoot && dribbleTap.valid && dribbleTap.foot==i &&
                move>5.25f && longStepTime>0f && matchSampleTime-longStepTime<.24f &&
                plannedIn>0f && plannedIn<.105f && cue==MatchFeed.ContactKind.DribbleTap)
            {
                var aim=contactLocal+transform.InverseTransformVector(worldBall-previousBall)*Mathf.Min(1f,plannedIn/dt);
                var toward=LeatherOffset(i,g.ankle,g.boot,aim);
                float spare=(toward.magnitude-radius-6f*plannedIn/scale)*Ease(.11f,.065f,plannedIn);
                if(spare>0f)
                {
                    var path=FollowSupportArc(hip,from,g.ankle+toward.normalized*spare,
                        floor+.02f,lower,upper,dt*19.5f/scale);
                    if(LeatherOffset(i,path,g.boot,contactLocal).magnitude>=radius) g.ankle=path;
                }
            }
            bool consecutive=chasing && cue==MatchFeed.ContactKind.DribbleTap &&
                cueAge<.05f && plannedIn+cueAge<.14f;
            // Let the striking foot follow through without doubling back
            // to chase the ball. The opposite foot has a separate plant.
            if(i==closeFoot && matchSampleTime<closeUntil && !windup &&
                cue==MatchFeed.ContactKind.FootRelease && cueAge>dt-.0001f)
            {
                var path=FollowSupportArc(hip,from,g.ankle,floor+.015f,lower,upper,dt*8f/scale);
                if(LeatherOffset(i,path,g.boot,contactLocal).magnitude>=radius)
                    g.ankle=path;
            }
            if(windup && passFoot!=i && move<2f && plannedIn<.085f && speed<2f)
            {
                var step=FollowSupportArc(hip,from,g.ankle,floor+.02f,lower,upper,dt*9f/scale);
                if((step-from).sqrMagnitude<(g.ankle-from).sqrMagnitude &&
                    LeatherOffset(i,step,g.boot,contactLocal).magnitude>=radius)
                    g.ankle=step;
            }
            bool release=cue==MatchFeed.ContactKind.FootRelease && cueAge<dt-.0001f &&
                i==closeFoot && matchSampleTime<closeUntil;
            bool rolling=(windup && passFoot==i || receivingTap && move<2.6f || release) &&
                gap*scale<.04f && speed<5.2f && move<4.8f &&
                LeatherOffset(i,g.ankle,g.boot,contactLocal).magnitude<radius+.055f/scale;
            if(rolling || consecutive)
            {
                var boot=Quaternion.RotateTowards(prior,g.boot,dt*(consecutive?550f:400f));
                var step=from+transform.InverseTransformVector(worldBall-previousBall);
                // When the boot is ahead of the incoming ball, start rolling
                // over it before release so it can clear the outgoing lane.
                if(windup && Vector3.Dot(previousWorldBoot[i]-previousBall,plannedDirection)>.19f)
                    rollUntil=matchSampleTime+plannedIn+.01f;
                if(consecutive)
                    step.y=Mathf.Lerp(step.y,g.ankle.y,.45f);
                if(rolling && matchSampleTime<rollUntil)
                {
                    var over=contactLocal+Vector3.up*(radius+.08f/scale)-boot*(Vector3.forward*.10f/scale);
                    step=Vector3.MoveTowards(step,over,dt*4.5f/scale);
                }
                step=TouchTarget(i,hip,step,boot,radius,lower,upper,5);
                float clear=LeatherOffset(i,step,boot,contactLocal).magnitude-radius;
                if(clear>=-.001f && clear<.03f/scale)
                {
                    g.ankle=step;
                    g.boot=boot;
                    if(!rolling) continue;
                    closeUntil=matchSampleTime+.10f;
                    closeFoot=i;
                }
            }
        }
    }

    // Finish the touch with the boot already beside the ball. A
    // following pass may have taken ownership of the swing this frame.
    void FinishLiveTap(float dt,float radius)
    {
        bool impact=cue==MatchFeed.ContactKind.DribbleTap && cueAge>=0f && cueAge<dt-.0001f;
        // A falling ball behind the hip can lose its boot even before
        // the next feed tick. Only follow an existing close contact.
        bool dropping=plannedKick==MatchFeed.ContactKind.None && plannedIn>0 && plannedIn<.07f &&
            cue==MatchFeed.ContactKind.DribbleTap && contactLocal.z<0f && worldBall.y>.17f &&
            previousBall.y>worldBall.y;
        if(!previousBallAvailable || (!impact && !dropping && matchSampleTime>tapTransferUntil)) return;
        if(impact || dropping)
        {
            tapTransferUntil=-1f;
            if((worldBall-previousBall).sqrMagnitude>dt*dt*100f) return;
            float best=.06f/scale;
            int foot=-1;
            for(int i=0;i<2;i++)
            {
                ref var goal=ref legGoals[i];
                if(LeatherOffset(i,goal.ankle,goal.boot,contactLocal).magnitude<=radius+.04f/scale) return;
                var from=transform.InverseTransformPoint(previousWorldBoot[i]);
                var boot=Quaternion.Inverse(transform.rotation)*previousBootRotation[i];
                float gap=LeatherOffset(i,from,boot,transform.InverseTransformPoint(previousBall)).magnitude-radius;
                if(gap<best){best=gap;foot=i;}
            }
            if(foot<0) return;
            tapSupport=foot;
            // Give the other foot time to clear a ball going out of play.
            tapTransferUntil=matchSampleTime+(ballOutForThrow?.16f:.10f);
        }
        for(int i=0;i<2;i++)
        {
            ref var goal=ref legGoals[i];
            var from=transform.InverseTransformPoint(previousWorldBoot[i]);
            var hip=transform.InverseTransformPoint(legs[i].upper.position);
            float lower=ReachAtBend(Mathf.Min(155f,priorBend[i]+dt*800f));
            float upper=ReachAtBend(Mathf.Max(16f,priorBend[i]-dt*800f));
            var boot=goal.boot;
            Vector3 step;
            if(i==tapSupport && (impact || dropping))
            {
                boot=Quaternion.RotateTowards(Quaternion.Inverse(transform.rotation)*previousBootRotation[i],boot,dt*240f);
                step=from+transform.InverseTransformVector(worldBall-previousBall);
                step=TouchTarget(i,hip,step,boot,radius,lower,upper,4);
                if((step-from).sqrMagnitude>dt*dt*144f/(scale*scale)) continue;
            }
            else
            {
                if(preparing && plannedIn<.035f) continue;
                float speed=i==tapSupport && preparing ? Mathf.Lerp(9f,5f,Ease(.10f,.18f,plannedIn)) : 9f;
                float limit=dt*speed/scale;
                if((goal.ankle-from).sqrMagnitude<limit*limit) continue;
                step=FollowSupportArc(hip,from,goal.ankle,-BootSoleHeight(boot)/scale+.021f,lower,upper,limit);
            }
            if(LeatherOffset(i,step,boot,contactLocal).magnitude>=radius-.001f)
            {
                goal.ankle=step;
                goal.boot=boot;
            }
        }
    }

    Vector3 TouchTarget(int i,Vector3 hip,Vector3 ankle,Quaternion boot,float radius,float lower,float upper,int iterations)
    {
        float floor=-BootSoleHeight(boot)/scale;
        for(int n=0;n<iterations;n++)
        {
            var delta=LeatherOffset(i,ankle,boot,contactLocal);
            var axis=ankle+delta.normalized*(delta.magnitude-radius-.001f)-hip;
            ankle=RespectTurf(hip,hip+axis.normalized*Mathf.Clamp(axis.magnitude,lower,upper),floor,lower);
        }
        return ankle;
    }

    Vector3 WithdrawBoot(int i, Vector3 hip, Vector3 from, Vector3 ankle, Quaternion boot,
        float floor, float minReach, float extensionLimit, float radius, float dt, bool walkingPastBall)
    {
        // Search along the withdrawal for a point that clears
        // the ball without launching the foot over its far side.
        for(int trial=0;trial<5;trial++)
        {
            float step=dt*((walkingPastBall ? 5f : 8f)+trial*2f)/scale;
            var candidate=FollowSupportArc(hip,from,ankle,floor+.022f,minReach,extensionLimit,step);
            for(int n=0;n<5;n++)
            {
                var toward=LeatherOffset(i,candidate,boot,contactLocal);
                if(toward.magnitude>=radius) break;
                candidate-=toward.normalized*(radius-toward.magnitude+.002f);
                candidate.y=Mathf.Max(candidate.y,floor+.018f);
                var axis=candidate-hip;
                candidate=hip+axis.normalized*Mathf.Clamp(axis.magnitude,minReach,extensionLimit);
            }
            if(candidate.y>=floor && (candidate-from).sqrMagnitude<(ankle-from).sqrMagnitude &&
                LeatherOffset(i,candidate,boot,contactLocal).magnitude>=radius-.001f)
                ankle=candidate;
        }
        return ankle;
    }

    // The following touch may already own the swing plan. Finish the current
    // one with the boot nearest the ball, without extending either leg.
    void SettleLiveTouch(float radius)
    {
        float gap=float.MaxValue;
        int foot=0;
        for(int i=0;i<2;i++)
        {
            ref var g=ref legGoals[i];
            float d=LeatherOffset(i,g.ankle,g.boot,contactLocal).magnitude-radius;
            if(d<gap){foot=i;gap=d;}
        }
        // Leave close contacts and balls outside the reach of a final
        // toe adjustment alone. The knee limits also apply to this correction.
        if(gap<.04f || gap>.22f) return;
        ref var goal=ref legGoals[foot];
        var hip=transform.InverseTransformPoint(legs[foot].upper.position);
        float reach=ReachAtBend(Mathf.Max(16f,priorBend[foot]-12f));
        float near=ReachAtBend(Mathf.Min(155f,priorBend[foot]+12f));
        goal.ankle=TouchTarget(foot,hip,goal.ankle,goal.boot,radius,near,reach,3);
    }

    // A gather or a dive poses the skeleton after the normal gait. Keep
    // the final bend continuous while preserving the wrist and torso pose.
    readonly float[] earlierKeeperBend=new float[2];
    void EaseKeeperKnees(float dt)
    {
        for(int i=0;i<2;i++)
        {
            var leg=legs[i];
            var hip=leg.upper.position;
            var ankle=leg.end.position;
            var boot=leg.end.rotation;
            float change=priorBend[i]-earlierKeeperBend[i];
            bool turning=earlierKeeperBend[i]>0 && Mathf.Abs(change)>dt*320f;
            earlierKeeperBend[i]=priorBend[i];
            float flex=turning && change<0f ? 140f : 800f;
            float extend=turning && change>0f ? 140f : 800f;
            float lower=ReachAtBend(Mathf.Min(155f,priorBend[i]+dt*flex))*scale;
            float upper=ReachAtBend(Mathf.Max(16f,priorBend[i]-dt*extend))*scale;
            float floor=transform.position.y-BootSoleHeight(boot);
            var axis=ankle-hip;
            if(axis.magnitude>=lower && axis.magnitude<=upper &&
                (ankle-previousWorldBoot[i]).sqrMagnitude<dt*dt*16f*16f) continue;
            var goal=FollowSupportArc(hip,previousWorldBoot[i],ankle,floor,lower,upper,dt*15f);
            var pole=leg.lower.position-(hip+ankle)*.5f;
            AimBentLimb(leg,goal,femur,tibia,pole.normalized);
            leg.end.rotation=boot;
        }
    }

    // Keeper collection and dive poses are applied after the gait. When a
    // save changes the support mark, roll the shoe out of its prior plant.
    readonly float[] recoveryLift=new float[2];
    void UnloadKeeperStep(float dt)
    {
        if(dt<=0f || dt>.075f) return;
        for(int i=0;i<2;i++)
        {
            recoveryLift[i]=Mathf.Max(0,recoveryLift[i]-dt*.65f);
            var plant=plants[i];
            if(!plant.hasSoleSample) continue;
            var leg=legs[i];
            var boot=leg.end.rotation;
            float floor=transform.position.y-BootSoleHeight(boot);
            if(leg.end.position.y>floor+.05f) continue;
            var held=(plant.lastHeel+plant.lastToe)*.5f-boot*((HeelStud+ForefootStud)*(.5f*scale));
            var step=Vector3.ProjectOnPlane(leg.end.position-held,Vector3.up);
            float load=1f-Ease(.018f,.062f,Mathf.Max(plant.lastHeel.y,plant.lastToe.y)-transform.position.y);
            float travel=step.magnitude;
            if((travel<.01f || load<=0) && recoveryLift[i]<=0f) continue;
            float release=Ease(.035f,.09f,travel);
            var target=leg.end.position-step*(load*(1f-release));
            recoveryLift[i]=Mathf.Max(recoveryLift[i],.048f*load*release);
            target.y=Mathf.Max(target.y,floor+recoveryLift[i]);
            var direction=leg.lower.position-(leg.upper.position+leg.end.position)*.5f;
            AimBentLimb(leg,target,femur,tibia,direction.normalized);
            leg.end.rotation=boot;
        }
    }
}
