using UnityEngine;

public sealed partial class FootballerVisual
{
    // One phase for the captured upper body, the stance solver and match cues.
    // The capture covers a single speed. Adapt the footprint spacing and the
    // duration of ground contact to the actual metres travelled per cycle.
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
        // The centre of mass rises over straight support in walking, but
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
    struct ArmHistory { public Quaternion upper,lower; }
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
            torso=Quaternion.RotateTowards(previousTorso,
                Quaternion.Slerp(previousTorso,torso,Damp(33f+drive*15f,dt)),(245f+120*drive)*dt);
            skull=Quaternion.RotateTowards(previousSkull,
                Quaternion.Slerp(previousSkull,skull,Damp(25f+drive*9f,dt)),220f*dt);
            chest.rotation=transform.rotation*torso;
            head.rotation=transform.rotation*skull;
        }
        previousTorso=torso;
        previousSkull=skull;
    }

    void FollowArm(int i,bool reset,float dt)
    {
        var arm=arms[i];
        ref var memory=ref armHistory[i];
        if(!reset && FreeBalance)
        {
            float rate=Mathf.Lerp(28f+10f*sprintMix,20f,passWeight);
            Quaternion Follow(Quaternion from,Quaternion goal,float speed) =>
                Quaternion.RotateTowards(from,Quaternion.Slerp(from,goal,Damp(rate,dt)),speed*dt);
            arm.upper.localRotation=Follow(memory.upper,arm.upper.localRotation,275f+185f*sprintMix+120f*shotWeight-70f*passWeight);
            arm.lower.localRotation=Follow(memory.lower,arm.lower.localRotation,340f+175f*sprintMix+135f*shotWeight-85f*passWeight);
        }
        // Open the returning arm before the hand reaches the shorts.
        // Leave the final finger clearance to the skinned kit check.
        memory.upper=arm.upper.localRotation;
        memory.lower=arm.lower.localRotation;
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
    // a boot can be asked to cross more than a metre in a single frame.
    // Carry the unloaded ankle through the intervening arc. Never filter a
    // scheduled strike, controlled touch, or the actual ball contact.
    readonly Vector3[] priorAnkle=new Vector3[2];
    readonly Quaternion[] priorBoot=new Quaternion[2];
    readonly float[] priorBend=new float[2];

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
