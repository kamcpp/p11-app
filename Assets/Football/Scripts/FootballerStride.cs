using UnityEngine;

public sealed partial class FootballerVisual
{
    // One phase for the captured upper body, the stance solver and match cues.
    // The capture covers a single speed. Adapt the footprint spacing and the
    // duration of ground contact to the actual meters traveled per cycle.
    float strideFit, jogMix, sprintMix;

    void PrepareStride(bool possession, bool reset, float dt)
    {
        jogMix=Ease(1.48f,3.04f,move);
        sprintMix=Ease(3.2f,6.65f,move);
        bool busy=keeper || official || AtlasFootwork || possession || !ballAvailable ||
            preparing || SprintTouchActive || ReactingToFoul || slideWeight>.01f ||
            tackleWeight>.01f || tackleLossWeight>.01f || shotWeight>.01f || passWeight>.01f;
        float free=busy?0f:Ease(.30f,.58f,strikeTime)*(1f-Ease(.02f,.21f,reception))*
            (1f-Ease(.08f,.52f,Mathf.Max(press,shield)))*Ease(1.25f,2.7f,contactLocal.magnitude);
        if(plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0)
            free*=Ease(.32f,.54f,plannedIn);
        float target=free*Ease(.36f,.88f,move)*Ease(.55f,.89f,localTravel.z);
        strideFit=reset || busy ? target : Mathf.MoveTowards(strideFit,target,dt*(target<strideFit?9f:6f));
    }

    float Pace(float walk,float jog,float sprint) =>
        Mathf.Lerp(Mathf.Lerp(walk,jog,jogMix),sprint,sprintMix);

    float SupportDuration(float cadence)
    {
        // Allow both feet on grass during a walk and a flight phase at speed.
        float duty=Pace(.58f,.35f,.223f);
        return Mathf.Min(duty,Pace(.79f,.77f,.81f)*cadence/Mathf.Max(move,.1f));
    }

    void RollStride(int side,float p,float stance,float cadence,ref Vector3 ankle,
        ref float lift,ref float pitch,ref float freePitch)
    {
        float travel=move/cadence;
        float length=travel*stance;
        float front=length*Pace(.418f,.394f,.317f);
        float t=Mathf.Clamp01(p/stance);
        float u=Mathf.InverseLerp(stance,1f,p);
        float angle=Pace(-12,-7,1)*(1-Ease(0,.27f,t))+Pace(39,46,57)*Ease(Pace(.56f,.44f,.45f),1.06f,t);
        float offset=front-p*travel;
        float height=0f;
        if(p>stance)
        {
            // Cubic in world space with zero ground velocity at either end.
            // Delay the heel recovery, then reach and sweep back before landing.
            float arc=u*(1-u)*4;
            offset+=travel*(u*u*(3-2*u)-arc*arc*Pace(.004f,.003f,.017f));
            float peak=Pace(.20f,.30f,.29f);
            float roll=Ease(0,peak,u);
            angle=Mathf.Lerp(angle,Pace(45,54,76),roll);
            angle=Mathf.Lerp(angle,Pace(-12,-10,-6),Ease(peak*.73f,.84f,u));
            angle=Mathf.Lerp(angle,Pace(-12,-7,1),Ease(.84f,1,u));
            // Measured heel-fold order of CMU 35_02 and 127_08. The recovery
            // peaks behind the body. The toe stays clear as the shin unfolds.
            height=Pace(.056f,.151f,.344f)*Ease(0,peak,u)*(1-Ease(peak,.82f,u));
            height+=Pace(.034f,.082f,.092f)*Ease(.28f,.68f,u)*(1-Ease(.76f,1,u));
        }
        float width=Pace(.092f,.073f,.054f)+.031f*Mathf.Max(0,-side*plantTurn);
        var target=Vector3.right*(width*side)+localTravel*offset;
        target.x=side*Mathf.Max(.039f,side*target.x);
        target.y=Ankle+height;
        ankle=Vector3.Lerp(ankle,target,strideFit);
        lift=Mathf.Lerp(lift,height,strideFit);
        pitch=Mathf.LerpAngle(pitch,angle,strideFit);
        freePitch=Mathf.LerpAngle(freePitch,angle,strideFit);
    }

    void StrideHeight()
    {
        if(strideFit<=0) return;
        // The center of mass rises over straight support in walking, but
        // bottoms out over the loaded leg during running.
        float low=Pace(.025f,.146f,.108f);
        float displacement=-Mathf.Cos((phase-low)*4*Mathf.PI)*Pace(.020f,.030f,.033f);
        Vector3 p=hips.localPosition;
        // The player seed already sets the entry phase. Give each runner
        // a consistent, subtle difference in vertical travel as well.
        displacement*=1f+.08f*Mathf.Sin(startWind);
        float height=Pace(.919f,.897f,.898f)+displacement-.044f*braking-.022f*Mathf.Abs(plantTurn);
        p.y=Mathf.Lerp(p.y,height,strideFit);
        hips.localPosition=p;
    }

    // Store filter state in actor space so a camera cut or a teleport never
    // drags the next player back to the last world-space footprint.
    Vector3 previousHips;
    Quaternion previousTorso,previousSkull;
    struct ArmHistory { public Quaternion upper,lower,returnUpper,returnLower; }
    readonly ArmHistory[] armHistory=new ArmHistory[2];

    bool FreeBalance => !keeper && !official && !AtlasFootwork && !ReactingToFoul &&
        tackleBrace<.01f && tackleLossWeight<.01f && slideWeight<.01f &&
        cue!=MatchFeed.ContactKind.ThrowSetup && cue!=MatchFeed.ContactKind.ThrowIn;

    bool BalancingDuel => !keeper && !official && !AtlasFootwork && !ReactingToFoul &&
        slideWeight<.01f && (tackleBrace>=.01f || tackleLossWeight>=.01f);

    bool cushioning;
    Vector3 cushionedPose;
    Quaternion cushionedTorso,cushionedHead;
    bool ApplyingCushion => (bodyContactIn>0 || cue==MatchFeed.ContactKind.BodyCushion) &&
        !preparing && shotWeight<=.01f && passWeight<=.01f;
    void TrackCushion()
    {
        cushioning=ApplyingCushion;
        if(!cushioning) return;
        cushionedPose=hips.localPosition;
        Quaternion local=Quaternion.Inverse(transform.rotation);
        cushionedTorso=local*chest.rotation;
        cushionedHead=local*head.rotation;
    }

    Vector3 neckAnchor;
    Quaternion spineBalance=Quaternion.identity;
    Quaternion carryRotationStep=Quaternion.identity;
    float carryStepTime;

    void CarryBalance(bool reset,float dt)
    {
        bool duel=BalancingDuel;
        bool follow=!reset && (FreeBalance || duel);
        if(follow)
        {
            // A stale turning footprint can otherwise pull the whole torso
            // down and backwards for one frame as the stud loses its lock.
            // The chest/thigh correction is additive after IK. Only take its
            // final position when handing the pose back to locomotion.
            if(cushioning && !ApplyingCushion)
            {
                previousHips=cushionedPose;
                previousTorso=cushionedTorso;
                previousSkull=cushionedHead;
            }
            Vector3 goal=hips.localPosition;
            float limit=duel ? 3.8f : Mathf.Lerp(1.13f,2.4f,Mathf.Max(passWeight,shotWeight));
            // Let the pelvis follow the recovering boot into the next
            // stride without springing upright on a quick change of action.
            if(duel && tackleBrace>.001f)
                limit=Mathf.Lerp(3.8f,2.35f,Ease(.0f,.074f,tackleAge));
            float weight=Damp(Mathf.Lerp(28f,55f,Mathf.Max(strideFit,shotWeight)),dt);
            hips.localPosition=previousHips+Vector3.ClampMagnitude((goal-previousHips)*weight,limit*dt);
        }
        previousHips=hips.localPosition;
        Quaternion local=Quaternion.Inverse(transform.rotation);
        Quaternion torso=local*chest.rotation;
        Quaternion skull=local*head.rotation;
        if(follow)
        {
            // Filter in actor space, independently of hip roll. Feet and the
            // ball follow their original event clock even on a short layoff.
            float drive=duel ? 1f : Mathf.Max(passWeight,shotWeight);
            // Let the shoulders unwind as the pass takes over, so
            // the turn does not bunch up after the release.
            float transfer=Mathf.Max(touchLoad,markerLoad);
            float settle=Mathf.Max(carryFollow,transfer)*(1f-passWeight*Ease(-.095f,0f,passClock));
            float torsoRate=Mathf.Lerp(Mathf.Lerp(33f+drive*15f,13f,settle),14f,upperBodyFollow);
            float turnRate=Mathf.Lerp(245f+120*drive,184f,settle);
            torso=Quaternion.RotateTowards(previousTorso,
                Quaternion.Slerp(previousTorso,torso,Damp(torsoRate,dt)),Mathf.Lerp(turnRate,172f,upperBodyFollow)*dt);
            // Continue a portion of the last chest turn through quick
            // changes of support. Cap the extrapolation on late releases.
            float inertia=transfer*(1f-Damp(16f,dt));
            if(inertia>.001f)
            {
                var last=Quaternion.SlerpUnclamped(Quaternion.identity,carryRotationStep,dt/Mathf.Max(.001f,carryStepTime));
                var advance=Quaternion.RotateTowards(Quaternion.identity,last,165f*dt);
                torso=Quaternion.Slerp(torso,advance*previousTorso,inertia);
                // Keep the dribbling twist from accumulating while the
                // kicking shoulder winds up, then unwind through release.
                float finish=passWeight*Ease(-.23f,-.09f,passClock);
                torso=Quaternion.RotateTowards(previousTorso,torso,
                    Mathf.Lerp(turnRate,230f,finish*transfer)*dt);
            }
            skull=Quaternion.RotateTowards(previousSkull,
                Quaternion.Slerp(previousSkull,skull,Damp(25f+drive*9f,dt)),220f*dt);
            // Dampen the neck's travel in player space without changing
            // bone length or gaze. Keep this adjustment out of the torso's
            // angular momentum so it cannot wind up on repeated touches.
            var balanceGoal=Quaternion.identity;
            float steady=Mathf.Max(transfer,reception)*(1f-drive);
            if(steady>.001f && carryStepTime>0f && dt>0f && !ApplyingCushion && headerIn<=0f)
            {
                var spine=torso*neck.localPosition;
                var target=neckAnchor-hips.localPosition;
                var correction=Quaternion.FromToRotation(spine,target);
                float hold=steady*(1f-Damp(17f,dt));
                balanceGoal=Quaternion.RotateTowards(Quaternion.identity,
                    Quaternion.Slerp(Quaternion.identity,correction,hold),3.6f);
            }
            spineBalance=duel || ApplyingCushion || headerIn>0f || dt<=0f ? Quaternion.identity :
                Quaternion.Slerp(spineBalance,balanceGoal,Damp(23f,dt));
            chest.rotation=transform.rotation*spineBalance*torso;
            head.rotation=transform.rotation*skull;
        }
        else spineBalance=Quaternion.identity;
        neckAnchor=transform.InverseTransformPoint(neck.position);
        carryStepTime=dt;
        carryRotationStep=follow ? torso*Quaternion.Inverse(previousTorso) : Quaternion.identity;
        previousTorso=torso;
        previousSkull=skull;
    }

    Vector3 neckPosition;
    Quaternion gazeRotation;
    bool trackingNeck;

    // The final contact pose can change faster than the stance filter,
    // especially as a trap becomes a first-time pass. Absorb the change
    // through the spine while preserving the original bone lengths.
    void SteadyNeck(bool reset,float dt)
    {
        bool track=!reset && dt>.0001f && dt<.085f && FreeBalance &&
            headerIn<=0f && !followingHeader && !wallMember && slideIn<=0f;
        var position=transform.InverseTransformPoint(neck.position);
        if(track && trackingNeck)
        {
            var travel=position-neckPosition;
            // The kicking shoulder must still follow the side of the
            // plant. Keep the vertical and forward damping through release.
            travel.x*=1f-.76f*Mathf.Max(passWeight,shotWeight);
            float strength=1f-Damp(21f,dt);
            // Give the ribs priority over head stability as the ball arrives.
            if(ApplyingCushion)
            {
                float time=bodyContactIn>0f ? -bodyContactIn : cueAge;
                float chestHeight=Ease(.78f,1.02f,(bodyContactIn>0f ? bodyContactPoint : contactPoint).y-transform.position.y);
                float contact=Ease(-.078f,-.012f,time)*(1f-Ease(.01f,.077f,time));
                strength*=1f-chestHeight*contact;
            }
            var spine=position-hips.localPosition;
            var correction=Quaternion.FromToRotation(spine,spine-travel*strength);
            var face=head.rotation;
            var left=arms[0].end.position;
            var right=arms[1].end.position;
            var bend=Quaternion.RotateTowards(Quaternion.identity,correction,7f);
            chest.rotation=transform.rotation*bend*Quaternion.Inverse(transform.rotation)*chest.rotation;
            // The hips can turn underneath a glance. Limit the fastest
            // changes in world space, but keep the eyes close to their aim.
            var glance=Quaternion.RotateTowards(gazeRotation,face,370f*dt);
            head.rotation=Quaternion.RotateTowards(face,glance,9f);
            // Keep the solved arm swing independent of the spine correction.
            for(int i=0;i<2;i++)
            {
                var arm=arms[i];
                var wrist=i==0 ? left : right;
                var swing=Quaternion.FromToRotation(arm.end.position-arm.upper.position,wrist-arm.upper.position);
                arm.upper.rotation=swing*arm.upper.rotation;
            }
            position=transform.InverseTransformPoint(neck.position);
        }
        neckPosition=position;
        gazeRotation=head.rotation;
        trackingNeck=track;
    }

    void FollowArm(int i,bool reset,float dt)
    {
        var arm=arms[i];
        ref var memory=ref armHistory[i];
        if(!reset && (FreeBalance || BalancingDuel))
        {
            float rate=Mathf.Lerp(28f+10f*sprintMix,20f,passWeight);
            rate=Mathf.Lerp(rate,20f,closeStride*(1f-Mathf.Max(passWeight,shotWeight)));
            float loose=carryFollow*(1f-passWeight);
            rate=Mathf.Lerp(rate,15f,loose);
            Quaternion Follow(Quaternion from,Quaternion goal,float speed) =>
                Quaternion.RotateTowards(from,Quaternion.Slerp(from,goal,Damp(rate,dt)),speed*dt);
            float counterArm=i==passFoot?0f:passWeight;
            if(i!=passFoot && !cornerPass && passWeight>0f)
            {
                float plant=Ease(-PassLead,-.18f,passClock)*(1f-Ease(-.04f,.08f,passClock));
                rate=Mathf.Lerp(rate,35f,plant);
                counterArm+=1.45f*plant;
                // Give a high running pass enough shoulder speed to crest
                // before impact. Keep the elbow's existing speed limit.
                if(!LoftedDelivery)
                    counterArm+=.9f*runningPassLift*plant;
            }
            // Allow the longer shoulder arc to complete within the same
            // stride. Leave the forearm on its slower recovery clock.
            float arcSpeed=105f*strideSwing*runEffort+295f*pushArmDrive;
            // Ease into a cut after a touch. The outside elbow leads and
            // the inside hand stays nearer the body until the turn develops.
            if(!preparing && passWeight<.01f && shotWeight<.01f && strikeTime<.42f)
            {
                float cut=carryCut*(1f-Ease(.2f,.42f,strikeTime));
                bool inside=(2*i-1)*turnWeight>0f;
                rate=Mathf.Lerp(rate,inside?8f:13f,cut);
                arcSpeed-=cut*(inside?130f:65f);
            }
            arm.upper.localRotation=Follow(memory.upper,arm.upper.localRotation,275f+185f*sprintMix+120f*shotWeight-70f*passWeight+146f*counterArm+arcSpeed);
            // Let the elbow trail the shoulder on the return swing.
            rate=Mathf.Lerp(rate,10f,loose);
            arm.lower.localRotation=Follow(memory.lower,arm.lower.localRotation,340f+175f*sprintMix+135f*shotWeight-85f*passWeight);
        }
        // Open the returning arm before the hand reaches the shorts.
        // Leave the final finger clearance to the skinned kit check.
        memory.upper=arm.upper.localRotation;
        memory.lower=arm.lower.localRotation;
        if(armPushTick>0)
        {
            // Smooth across the sprint and receiving poses in the runner's
            // frame so a change of torso yaw doesn't whip the hand around.
            var root=transform.rotation;
            var upper=Quaternion.Inverse(root)*arm.upper.rotation;
            if(pivotArmReturn>.001f)
            {
                float t=Damp(23f/pivotArmReturn,dt);
                upper=Quaternion.Slerp(memory.returnUpper,upper,t);
                arm.upper.rotation=root*upper;
                arm.lower.localRotation=Quaternion.Slerp(memory.returnLower,memory.lower,t);
            }
            memory.returnUpper=upper;
            memory.returnLower=arm.lower.localRotation;
        }
        if(serranoRig && strideFit>0f)
        {
            float p=Mathf.Repeat(phase+i*.5f,1);
            float returnSwing=Ease(.39f,.60f,p)*(1-Ease(.62f,.80f,p));
            float arc=returnSwing*strideFit*sprintMix;
            var outside=chest.right*(i*2-1);
            float clearance=Vector3.Dot(arm.end.position-arm.upper.position,outside);
            SweepJoint(arm.lower,arm.end,outside,Mathf.Clamp(.070f*scale-clearance,0,.081f*scale)*arc);
        }
    }

    float FlexedDistance(int i,float distance)
    {
        if(!FreeBalance || preparing || SprintTouchActive || strikeTime<.31f ||
            shotWeight>.01f || passWeight>.01f || cushionWeight>.01f || reception>.10f || carry>.1f)
            return distance;
        float p=Mathf.Repeat(phase+i*.5f,1f);
        float recovery=Ease(.226f,.45f,p)*(1-Ease(.54f,.80f,p));
        // Start folding the knee even when the retargeted ankle remains
        // beyond reach at toe-off. A soft distance limit avoids a dead stop.
        float margin=Mathf.Lerp(.007f,Pace(.003f,.009f,.014f)+sprintMix*.075f*recovery,strideFit);
        float excess=distance-(femur+tibia-margin);
        float soft=Mathf.Max(.005f,margin*.42f);
        return distance-.5f*(excess+Mathf.Sqrt(excess*excess+soft*soft));
    }

    // When the feed replaces a defensive step with an interception attempt,
    // a boot can be asked to cross more than a meter in a single frame.
    // Carry the unloaded ankle through the intervening arc. Never filter a
    // scheduled strike, controlled touch, or the actual ball contact.
    readonly Vector3[] priorAnkle=new Vector3[2];
    readonly Quaternion[] priorBoot=new Quaternion[2];
    readonly float[] priorBend=new float[2];

    float burstStride, strideDelay;

    float AccelerationCadence(float cadence,bool reset,float dt)
    {
        if(reset || dt<=.0001f)
        {
            burstStride=strideDelay=0f;
            return cadence;
        }
        bool free=FreeBalance && ballAvailable && !preparing && !ApplyingCushion &&
            headerIn<=0f && shotWeight<.01f && passWeight<.01f && bodyContactIn<=0f;
        float chase=free ? Ease(.65f,1.15f,contactLocal.z)*(1f-Ease(2.5f,3.8f,contactLocal.magnitude))*
            Ease(2.4f,4.6f,move)*Ease(.76f,.97f,localTravel.z)*Ease(.35f,.86f,runEffort) : 0f;
        burstStride=Mathf.Lerp(burstStride,chase,Damp(chase>burstStride?20f:12f,dt));
        // Lengthen the first strides without slowing the match. Return to
        // the original running phase in small increments as the burst ends.
        float offset=Mathf.MoveTowards(strideDelay,.07f*burstStride,dt*cadence*.095f);
        float change=(offset-strideDelay)/dt;
        strideDelay=offset;
        return cadence-change;
    }

    readonly Vector3[] pivotReach=new Vector3[2];

    void PlacePivotFoot(bool reset,float dt)
    {
        bool free=!reset && dt>.0001f && FreeBalance && ballAvailable && !preparing &&
            !ApplyingCushion && passWeight<.01f && shotWeight<.01f && bodyContactIn<=0f && headerIn<=0f;
        for(int i=0;i<2;i++)
        {
            ref var offset=ref pivotReach[i];
            ref var step=ref legGoals[i];
            if(!free || AtDribbleContact(dribbleTap,i) || AtDribbleContact(recoveringTap,i) ||
                (SprintTouchActive && sprintFoot==i))
            {
                offset=Vector3.zero;
                continue;
            }
            float side=2*i-1;
            float cut=Ease(.25f,.76f,side*turnWeight)*(1f-Ease(2.6f,4.1f,move))*
                Mathf.Max(carry,carryCut);
            if(cut<.001f && offset.sqrMagnitude<.000001f) continue;

            // Reach into the turn on the free step. Keep that extra reach
            // in world space while the body rotates over the planted foot.
            float height=step.ankle.y+BootSoleHeight(step.boot)/scale;
            float flight=Ease(.009f,.044f,height)*(1f-lastTurfLock[i]);
            float room=Ease(.22f,.44f,(step.ankle-contactLocal).magnitude);
            // Reserve the widest step for a committed pivot. Ease back to
            // the normal planting width for lighter changes of direction.
            float extra=.090f*Ease(.45f,.85f,cut);
            float width=Mathf.Clamp(.36f+extra-side*step.ankle.x,0f,.14f+extra);
            Vector3 reach=transform.TransformDirection(new Vector3(side,0f,-.23f))*(width*cut*room);
            offset=Vector3.MoveTowards(offset,reach,dt*3.1f*flight);
            if(cut<.01f && lastTurfLock[i]<.10f)
                offset=Vector3.MoveTowards(offset,Vector3.zero,dt*.72f);
            step.ankle+=transform.InverseTransformDirection(offset);
        }
    }

    void LiftFromPlant(int foot,bool reset,float dt)
    {
        if(reset || dt<=.0001f || !FreeBalance || preparing || !ballAvailable ||
            passWeight>.01f || shotWeight>.01f || ApplyingCushion || headerIn>0f || bodyContactIn>0f)
            return;
        ref var goal=ref legGoals[foot];
        if(goal.contactLock>.1f || AtDribbleContact(dribbleTap,foot) ||
            AtDribbleContact(recoveringTap,foot)) return;
        float active=burstStride;
        if(active<.06f) return;
        if(SprintTouchActive && sprintFoot==foot)
            active*=Ease(.05f,.135f,Mathf.Abs(sprintTime-sprintDuration));

        // A delayed landing can overlap the next pickup. Roll off the mark
        // before accelerating the unloaded boot towards its new target.
        float floor=-BootSoleHeight(goal.boot)/scale;
        Vector3 last=transform.InverseTransformPoint(sprintAnkles[foot]);
        Vector3 sweep=Vector3.ProjectOnPlane(goal.ankle-last,Vector3.up);
        float low=1f-Ease(.01f,.048f,last.y+BootSoleHeight(priorBoot[foot])/scale);
        float takeoff=active*low*Ease(1.7f,5.5f,sweep.magnitude/dt)*
            (1f-Ease(.012f,.083f,goal.ankle.y-floor));
        if(takeoff<.001f) return;
        goal.ankle-=sweep*(.72f*takeoff);
        goal.boot=Quaternion.AngleAxis(12f*takeoff,Vector3.right)*goal.boot;
        goal.ankle.y+=Mathf.Max(0f,.064f-goal.ankle.y-BootSoleHeight(goal.boot)/scale)*takeoff;
    }

    void SoftenCarrySwing(int foot,float dt)
    {
        if(closeStride<.01f || !FreeBalance || preparing || dt<=0f ||
            passWeight>.01f || shotWeight>.01f || ApplyingCushion) return;
        ref var goal=ref legGoals[foot];
        if(goal.contactLock>.01f || (SprintTouchActive && sprintFoot==foot &&
            sprintTime-sprintDuration<.028f)) return;

        // Fade out before either scheduled tap. A planted sole and any
        // leg actually reaching the ball own their exact world positions.
        float freedom=closeStride;
        // Let the planned support arc settle onto its mark. Extrapolating
        // the airborne velocity right up to landing would overshoot it.
        if(SprintTouchActive && sprintFoot!=foot)
        {
            float clock=sprintTime-sprintDuration+(sprintEvent-carryPlantTick)/30f;
            freedom*=Ease(.016f,.103f,Mathf.Abs(clock));
        }
        if(dribbleTap.valid && dribbleTap.foot==foot)
            freedom*=Ease(.025f,.105f,Mathf.Abs(dribbleTap.Age(matchSampleTime)));
        if(recoveringTap.valid && recoveringTap.foot==foot)
            freedom*=Ease(.025f,.105f,Mathf.Abs(recoveringTap.Age(matchSampleTime)));
        freedom*=Ease(.27f,.52f,(contactLocal-goal.ankle).magnitude);
        if(freedom<.001f) return;

        // A quick change of receiving foot can return the support leg to
        // a running cycle that's already in stance. Clear the turf while
        // the boot is still sweeping forward in world space.
        var previous=transform.InverseTransformPoint(sprintAnkles[foot]);
        float speed=Vector3.Dot(goal.ankle-previous,localTravel)/dt;
        float floor=-BootSoleHeight(goal.boot)/scale;
        float swing=Ease(1.7f,7f,speed);
        goal.ankle.y+=Mathf.Max(0f,floor+.09f-goal.ankle.y)*swing*freedom;
        freedom*=Ease(.003f,.072f,goal.ankle.y-floor);
        float longStep=Mathf.Max(0f,Mathf.Abs(goal.ankle.z)-.23f);
        goal.ankle.z-=Mathf.Sign(goal.ankle.z)*longStep*.50f*freedom*(1f-burstStride);

        // Ease the change from an outgoing tap to the next swing using
        // the motion of the visible ankle over the last two samples.
        var velocity=transform.InverseTransformVector(sprintAnkles[foot]-sprintLastAnkles[foot])/dt;
        Vector3 coast=previous+Vector3.ClampMagnitude(velocity,12f)*dt;
        coast.y=Mathf.Max(coast.y,floor+.045f*swing);
        goal.ankle=Vector3.Lerp(goal.ankle,coast,freedom*(1f-Damp(29f,dt)));
    }

    void BlendTouchRecovery(int foot,float dt)
    {
        if(!FreeBalance || dt<=0f || ApplyingCushion || shotWeight>.01f ||
            headerIn>0 || bodyContactIn>0) return;
        ref var goal=ref legGoals[foot];
        if(goal.contactLock>.01f && !preparing) return;
        float floor=-BootSoleHeight(goal.boot)/scale;
        // A double touch may overlap the wind-up of a pass. Unweight
        // only the tapping boot, and only if it finishes before release.
        float lift=BetweenTouchLift(foot);
        if(preparing)
        {
            if(lift>0f && IsFootPass(plannedKick) && plannedIn+dribbleTap.Age(matchSampleTime)>.065f)
                goal.ankle.y=Mathf.Max(goal.ankle.y,floor+lift);
            return;
        }
        if(passWeight>.01f || closeStride<.01f) return;
        goal.ankle.y=Mathf.Max(goal.ankle.y,floor+lift);
        // Ease the boot back into the running cycle in player space. Stop
        // filtering before contact and leave loaded studs at their mark.
        float blend=closeStride*(1f-Damp(23f,dt));
        if(SprintTouchActive && sprintFoot==foot)
            blend*=Ease(.008f,.098f,Mathf.Abs(sprintTime-sprintDuration));
        if(dribbleTap.valid && dribbleTap.foot==foot)
            blend*=Ease(.008f,.092f,Mathf.Abs(dribbleTap.Age(matchSampleTime)));
        if(recoveringTap.valid && recoveringTap.foot==foot)
            blend*=Ease(.008f,.092f,Mathf.Abs(recoveringTap.Age(matchSampleTime)));
        blend*=Ease(.001f,.047f,goal.ankle.y-floor);
        if(blend<.001f) return;
        float height=goal.ankle.y;
        goal.ankle=Vector3.Lerp(goal.ankle,priorAnkle[foot],blend);
        // Let the toes lift promptly even as the backswing eases out.
        goal.ankle.y=Mathf.Lerp(goal.ankle.y,height,height>goal.ankle.y?.90f:.35f);
        goal.boot=Quaternion.Slerp(goal.boot,priorBoot[foot],blend);
        goal.ankle.y=Mathf.Max(goal.ankle.y,lift-BootSoleHeight(goal.boot)/scale);
    }

    void CarryFreeBoot(int i,float dt)
    {
        // During a change of possession the approaching leg can be handed
        // back to a running phase far behind it, then asked to receive again
        // one sample later. Continue from the visible boot in world space.
        // The support leg may still be airborne when the slide interrupts
        // a running stride. Continue its descent until it can push off.
        bool landing=slideTackle.valid && slideHasLead && !slideHasLaunch &&
            i!=slideFoot && slideTackle.age<.14f;
        bool leavingPlant=hasKickPlant && i==supportFoot && !preparing && !receiving && strikeTime<.32f;
        if((!FreeBalance && !BalancingDuel && !landing) || !ballAvailable ||
            (contactLocal.sqrMagnitude>6.25f && !leavingPlant) ||
            headerIn>0f || ApplyingCushion || cue==MatchFeed.ContactKind.Header) return;
        ref var goal=ref legGoals[i];
        // A queued outlet can overlap the poke that wins the ball. Preserve
        // only the impact itself and the final swing into the next release.
        bool poking=tackleBrace>.01f && i==tackleFoot;
        if(poking && Mathf.Abs(tackleAge)<.012f) return;
        // A quick layoff sometimes gets its first preview during the swing.
        // Don't drag an extended foot back to a backswing it already missed.
        bool shortPass=preparing && IsFootPass(plannedKick) && !LoftedDelivery;
        if(!poking && ((preparing && i==plannedFoot && plannedIn<(shortPass?.026f:.115f)) ||
            (i==strikingSide && strikeTime<(receiving?.024f:.115f)) ||
            (hasKickPlant && i==supportFoot && (preparing ? plannedIn<.031f : strikeTime<.074f)) ||
            (i==sprintFoot && SprintTouchActive && sprintTime-sprintDuration<.024f))) return;
        bool AtImpact(DribblePlan tap) =>
            tap.valid && tap.foot==i && Mathf.Abs(tap.Age(matchSampleTime))<.021f;
        if((goal.ankle-contactLocal).sqrMagnitude<.20f &&
            (AtImpact(dribbleTap) || AtImpact(recoveringTap))) return;
        Vector3 last=transform.InverseTransformPoint(sprintAnkles[i]);
        float travel=dt*(7f+1.22f*move);
        if(poking) travel+=dt*4f*(1f-Ease(.0f,.10f,Mathf.Abs(tackleAge)));
        Vector3 delta=goal.ankle-last;
        if(delta.sqrMagnitude<=travel*travel) return;
        goal.ankle=last+Vector3.ClampMagnitude(delta,travel);
        goal.boot=Quaternion.RotateTowards(priorBoot[i],goal.boot,dt*820f);
        plants[i].hasFootprint=false;
    }

    void RecoverStep(int i,bool reset,float dt,bool possession)
    {
        if(!reset && dt>0f) CarryFreeBoot(i,dt);
        ref var target=ref legGoals[i];
        // A fast stride may already be behind the hips when the kicking
        // knee starts to fold. Limit only the return, clear of the ball.
        if(!reset && dt>0f && FreeBalance && i==passFoot && passDrive>0f &&
            passClock>.11f && passWeight>.01f && !SprintTouchActive && !ApplyingCushion &&
            target.ankle.z<priorAnkle[i].z && (worldBall-legs[i].end.position).sqrMagnitude>.36f)
        {
            float blend=Ease(.25f,.75f,passDrive)*(1f-Ease(.21f,loftedPass?.36f:.286f,passClock));
            var recovery=Vector3.MoveTowards(priorAnkle[i],target.ankle,dt*6.8f/scale);
            target.ankle=Vector3.Lerp(target.ankle,recovery,blend);
        }
        // Let the unloaded leg swing into a tackle and out of its plant.
        // The poking foot owns the contact window.
        bool tackleStep=tackleBrace>=.01f && !ReactingToFoul && slideWeight<.01f &&
            (i!=tackleFoot || tackleAge<-.10f || tackleAge>.09f) && target.contactLock<.5f;
        if(reset || (!FreeBalance && !tackleStep) || dt<=0f || preparing || passWeight>.01f || shotWeight>.01f ||
            cushionWeight>.01f || headerIn>0 || bodyContactIn>0 ||
            (cue==MatchFeed.ContactKind.Header && cueAge<.43f)) return;
        // A carrier's free leg still needs a continuous return swing.
        // Leave the striking foot and the final approach to a tap alone.
        bool carrying = possession || SprintTouchActive || strikeTime<.30f;
        if(carrying && (move<3.5f || (worldBall-legs[i].end.position).sqrMagnitude<.36f ||
            (worldBall-transform.TransformPoint(target.ankle)).sqrMagnitude<.20f ||
            (SprintTouchActive && i==sprintFoot && sprintDuration-sprintTime is >-.06f and <.10f))) return;
        if(AtDribbleContact(dribbleTap,i) || AtDribbleContact(recoveringTap,i)) return;
        var origin=priorAnkle[i];
        float rate=4.2f+.88f*move;
        var delta=target.ankle-origin;
        float limit=dt*rate;
        // Keep a bent recovery continuous when the new target is abruptly
        // closer to the hip. Transfer the change to the horizontal arc so
        // neither the heel nor the toe is pushed below the pitch.
        var hip=transform.InverseTransformPoint(legs[i].upper.position);
        float bend=Mathf.Min(155f,priorBend[i]+dt*(650f+77f*move));
        var ray=target.ankle-hip;
        float reach2=femur*femur+tibia*tibia+2*femur*tibia*Mathf.Cos(bend*Mathf.Deg2Rad);
        if(ray.sqrMagnitude<reach2 && target.contactLock<.50f)
        {
            float radius=Mathf.Sqrt(reach2-ray.y*ray.y);
            var from=origin-hip;
            from.y=ray.y=0f;
            // Keep approaching the target along the segment from the previous
            // boot. Stop where the horizontal path meets this frame's radius.
            Vector3 line=(from-ray).normalized;
            float dot=Vector3.Dot(line,ray);
            float back=Mathf.Sqrt(dot*dot+Mathf.Max(0,radius*radius-ray.sqrMagnitude))-dot;
            target.ankle+=line*Mathf.Min(back,(from-ray).magnitude);
            delta=target.ankle-origin;
        }
        // Keep a free leg from straightening in a single sample when a
        // preview changes sides. A planted stud retains its priority.
        if(target.contactLock<.50f && priorBend[i]>45)
        {
            float min=Mathf.Max(0,priorBend[i]-dt*(660f+88f*move));
            float length=Mathf.Sqrt(femur*femur+tibia*tibia+2*femur*tibia*Mathf.Cos(min*Mathf.Deg2Rad));
            target.ankle=hip+Vector3.ClampMagnitude(target.ankle-hip,length);
            delta=target.ankle-origin;
        }
        if(delta.sqrMagnitude<=limit*limit) return;
        var next=origin+Vector3.ClampMagnitude(delta,limit);
        target.boot=Quaternion.RotateTowards(priorBoot[i],target.boot,dt*710f);
        float floor=-Mathf.Min((target.boot*HeelStud).y,(target.boot*ForefootStud).y);
        next.y=Mathf.Max(next.y,floor+.003f+.055f*Ease(.025f,.24f,(target.ankle-next).magnitude));
        target.ankle=next;
        // A projected landing cannot become the next plant until it is reached.
        plants[i].hasFootprint=false;
    }
}
