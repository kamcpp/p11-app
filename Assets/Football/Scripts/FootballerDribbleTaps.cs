using UnityEngine;

public sealed partial class FootballerVisual
{
    struct DribblePlan
    {
        public bool valid, knockOn, exchange, gather;
        public int tick, cueTick, foot, repeats;
        public Vector3 point, root, start, velocity, lane;
        public float lead, yaw, pitch, strength;

        public float Age(float time) => time-tick/30f;
        public float Weight(float age) => valid ?
            strength*Ease(-lead,-lead*.60f,age)*(1f-Ease(.028f,.151f,age)) : 0f;
    }

    DribblePlan dribbleTap, recoveringTap;
    const float DribbleThrough=.115f;
    const float DribblePitch=-4f;

    void ResetDribbleTaps()
    {
        dribbleTap=recoveringTap=default;
        chase=default;
    }

    void ReadDribbleTap(MatchFeed.TouchPreview preview,float time,bool knockOn,Vector3 dribbleOffset,int cueTick)
    {
        if(keeper || official || !preview.AtTime(time)) return;
        float previousAge=dribbleTap.Age(time);
        float readiness=AtlasFootwork ? .067f : -.008f;
        bool retry=dribbleTap.valid && preview.tick==dribbleTap.tick;
        // A runner can collect a loose ball then play it on within one
        // step. Re-evaluate an unreachable plan from the actual pickup.
        float sincePickup=time-sprintEvent/30f;
        bool pickup=!AtlasFootwork && !knockOn && sprintFoot>=0 && preview.tick>sprintEvent &&
            preview.tick-sprintEvent<=5 && sincePickup>=-.001f && sincePickup<.043f;
        if(retry && (AtlasFootwork || dribbleTap.strength>(pickup?.64f:.001f) || preview.remaining<.058f)) return;
        if(!retry && dribbleTap.valid && (preview.tick<dribbleTap.tick || previousAge<readiness)) return;
        var lane=Vector3.ProjectOnPlane(preview.point-preview.playerPosition,Vector3.up);
        if(lane.sqrMagnitude<.012f || lane.sqrMagnitude>.98f || preview.point.y>.20f) return;
        Vector3 offset=lane;
        lane.Normalize();
        Vector3 relative=preview.point-(preview.playerPosition-transform.position);
        float lead=Mathf.Max(.005f,preview.remaining);
        float speed=preview.playerVelocity.magnitude;
        float running=Ease(3.2f,6.1f,speed)*Ease(.07f,.17f,lead);
        float lateral=transform.InverseTransformPoint(relative).x;
        if(!AtlasFootwork)
        {
            Vector3 atTouch=Vector3.Slerp(transform.forward,preview.playerVelocity.normalized, Ease(2.7f,4.7f,speed));
            lateral=Vector3.Dot(offset,Vector3.Cross(Vector3.up,atTouch))/scale;
        }
        float bias=AtlasFootwork ? Mathf.Clamp(lateral*.36f,-.10f,.10f) : Mathf.Clamp(lateral*.64f,-.31f,.31f);
        float limit=Mathf.Max(.08f,lead*Mathf.Lerp(5.2f,8.0f,running));
        Vector3 contactEstimate=preview.point-lane*.21f;
        float leftTravel=Vector3.Distance(legs[0].end.position,contactEstimate);
        float rightTravel=Vector3.Distance(legs[1].end.position,contactEstimate);
        if(!AtlasFootwork && !knockOn && (pickup || speed>3.2f))
        {
            // Travel is measured in world space. Include the forward speed
            // of the runner as well as the swing relative to the hips.
            float advance=Mathf.Clamp(Vector3.Dot(preview.playerVelocity,lane),0f,8f);
            float span=lead+Mathf.Min(.034f,sprintStepSeconds);
            float reach=span*Mathf.Min(11.2f,4.8f+advance);
            limit=Mathf.Lerp(limit,Mathf.Max(limit,reach),pickup?1f:Ease(3.2f,5.2f,speed));
        }
        float left=(legs[0].end.position-relative).magnitude+bias;
        float right=(legs[1].end.position-relative).magnitude-bias;
        if(!AtlasFootwork)
        {
            // At speed a boot already advancing toward the world contact mark
            // can play the ball without dragging the trailing support step.
            left+=running*.65f*Ease(limit-.23f,limit+.20f,leftTravel);
            right+=running*.65f*Ease(limit-.23f,limit+.20f,rightTravel);
            float interval=(preview.tick-dribbleTap.tick)/30f;
            if(dribbleTap.valid && interval>=.149f && interval<.28f)
            {
                // A centered ball can be taken with the recovering side only
                // if that boot has already finished the last touch.
                float swap=running*.23f*(1f-Ease(.064f,.23f,Mathf.Abs(lateral)))*dribbleTap.strength;
                if(dribbleTap.foot==0) left+=swap;
                else right+=swap;
            }
        }
        int foot=left<right?0:1;
        // Avoid replaying every center-line tap with the same extended
        // foot. Keep the near instep for wide balls and late pickups.
        var last=retry?recoveringTap:dribbleTap;
        int spacing=preview.tick-last.tick;
        // Keep the established plant choice for an immediate pass or shot.
        bool outlet=plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0f && plannedIn-lead<.13f;
        bool repeat=!AtlasFootwork && !knockOn && !outlet && last.valid && !last.knockOn &&
            spacing>=5 && spacing<=7 && last.strength>.72f && lead>.12f;
        // A steady run can reach a slightly off-centre ball with either
        // instep. Avoid hopping on one leg through successive taps.
        bool aligned=repeat && !retry && recoveringTap.valid && !recoveringTap.knockOn &&
            last.tick-recoveringTap.tick==spacing && Vector3.Dot(last.lane,lane)>.995f &&
            Vector3.Dot(last.lane,recoveringTap.lane)>.995f && localTravel.z>.96f;
        bool closeSteps=aligned && speed>1.85f && Mathf.Abs(lateral)<.12f;
        bool exchange=repeat && (speed>2.65f || closeSteps) &&
            Vector3.Dot(lane,preview.playerVelocity)>.80f*speed &&
            Mathf.Abs(lateral)<(aligned?.19f:.15f) && Vector3.Dot(last.lane,lane)>.74f;
        // A centred touch can stay on the running rhythm through the
        // collection and the next release, including consecutive pushes.
        // A straight knock-on already has a planted leg. Choose the
        // recovering ankle before sampling its start and release velocity.
        bool rolling = exchangeRun.active && !exchangeRun.final && !knockOn && !outlet &&
            preview.tick-exchangeRun.tick >= 6 && preview.tick-exchangeRun.tick <= 10 &&
            Mathf.Abs(lateral) < .15f && Vector3.Dot(lane,preview.playerVelocity) > .94f*speed;
        bool chaseSwing=false;
        if(rolling) foot=1-exchangeRun.foot;
        else if(!outlet && !retry && !AtlasFootwork && lead>.12f && Mathf.Abs(lateral)<.12f &&
            Vector3.Dot(lane,preview.playerVelocity)>.88f*speed && ChaseFoot(preview.tick,out int swing) &&
            (swing==0?leftTravel:rightTravel)<(lead+sprintStepSeconds)*(speed+5.4f))
        {
            chaseSwing=true;
            foot=swing;
        }
        else if(exchange) foot=1-last.foot;
        else if(repeat)
        {
            float local=transform.InverseTransformPoint(relative).x;
            int near=local<0f?0:1;
            float reach=(lead+sprintStepSeconds)*Mathf.Min(10f,5.2f+speed);
            if(Mathf.Abs(local)>.18f && (near==0?leftTravel:rightTravel)<reach)
            {
                foot=near;
                limit=Mathf.Max(limit,reach);
            }
        }
        // Choose the reaching foot from the original approach. Moving the
        // ball across the centre line must not steal the supporting boot.
        if(dribbleOffset.sqrMagnitude>.000001f)
        {
            preview.point+=dribbleOffset;
            // Present the inside of the boot along the sweep, keeping
            // the knee outside the ball as it passes the centre line.
            lane=Vector3.Slerp((offset+dribbleOffset).normalized,dribbleOffset.normalized,.40f).normalized;
        }
        var boot=legs[foot].end;
        Vector3 start=boot.position;
        Vector3 velocity=Vector3.ClampMagnitude((start-sprintLastAnkles[foot])/Mathf.Max(.009f,sprintStepSeconds),8f);
        if(start.y<.13f) velocity.y=Mathf.Max(0,velocity.y);
        // Give a late sample less influence when the boot cannot reach the
        // new mark within a normal step.
        float travel=foot==0?leftTravel:rightTravel;
        // The next knock-on can be queued on the very frame of the
        // previous touch. Measure the short second push from that mark,
        // since the sampled ankle is still a frame behind it.
        if(!AtlasFootwork && knockOn && last.valid && !last.knockOn &&
            last.foot==foot && last.strength>.8f && spacing>0 && spacing<=5)
        {
            float advance=Mathf.Max(0f,Vector3.Dot(lane,preview.playerVelocity));
            float step=(last.point-preview.point).magnitude;
            float range=spacing/30f*(advance+3.6f);
            if(step<range) limit=Mathf.Max(limit,(lead+sprintStepSeconds)*(advance+4.4f));
        }
        if(AtlasFootwork) limit=Mathf.Max(.08f,lead*5.2f);
        float strength=rolling || exchange || chaseSwing ? 1f : 1f-Ease(limit,limit+.20f,travel);
        // A preview can arrive while the receiving boot is still extended.
        // Give that cue another chance from the next usable stance while
        // its original plan has no visible influence to interrupt.
        if(retry && strength<=dribbleTap.strength) return;
        if(!retry && !AtlasFootwork && previousAge<.151f) recoveringTap=dribbleTap;
        dribbleTap=new DribblePlan {
            exchange=exchange, gather=repeat && foot==last.foot,
            repeats=repeat && foot==last.foot ? last.repeats+1 : 0,
            valid=true, knockOn=knockOn, tick=preview.tick, cueTick=cueTick, foot=foot, point=preview.point, root=preview.playerPosition,
            start=start, velocity=velocity, lane=lane, lead=lead, strength=strength,
            yaw=Mathf.Atan2(boot.forward.x,boot.forward.z)*Mathf.Rad2Deg,
            pitch=-Mathf.Asin(boot.forward.y)*Mathf.Rad2Deg
        };
    }

    // Repeated taps down the center form one continuous running cycle.
    // Time the leg exchange from the two actual ball marks, so the support
    // phase, heel recovery and arm swing all agree at different frame rates.
    float dribbleRun, dribblePhase, dribbleTurn, carryCut, carryBank, dribbleBalance;

    float TapInterval => (dribbleTap.tick-recoveringTap.tick)/30f;

    float closeStride;

    void ReadCarryStride(bool possession,bool reset,float dt)
    {
        // A knock-on can take the ball beyond the ownership radius. Keep
        // the faster step rhythm while the runner catches up with it.
        if(reset || !ballAvailable || !FreeBalance || headerIn>0 || bodyContactIn>0)
        {
            closeStride=0f;
            return;
        }
        bool following=possession || cue==MatchFeed.ContactKind.DribbleTap ||
            cue==MatchFeed.ContactKind.Touch || SprintTouchActive;
        Vector3 ball=transform.InverseTransformPoint(worldBall);
        float target=following ? Ease(1.45f,3.55f,move)*Ease(.36f,.88f,localTravel.z)*
            Ease(-.25f,.28f,ball.z)*(1f-Ease(1.6f,2.85f,ball.magnitude))*
            (1f-Ease(.35f,.7f,ball.y)) : 0f;
        if(plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0f)
            target*=Ease(.24f,.53f,plannedIn);
        closeStride=Mathf.Lerp(closeStride,target,Damp(target>closeStride?16f:9f,dt));
    }

    // A preview can switch to the next instep on the impact frame.
    // Keep each foot's own ground reference until its return swing.
    struct CarryStep
    {
        public bool active, rolling;
        public int tick;
        public Vector3 mark, strike;
        public Quaternion facing;
        public float effort, interval;
    }
    readonly CarryStep[] carrySteps=new CarryStep[2];

    void FinishCarryStep(int i,bool reset,float dt)
    {
        ref var step=ref carrySteps[i];
        if(chaseWeight>.001f && ChaseStride(i))
        {
            step=default;
            return;
        }
        if(!reset && dt>0f && FreeBalance && ballAvailable && dribbleTap.valid)
        {
            if(dribbleTap.knockOn) FollowKnockOn(i);
            if(dribbleTap.foot==i && !preparing && !ApplyingCushion &&
                (dribbleTap.knockOn || (dribbleTap.exchange && recoveringTap.exchange) ||
                (cue==MatchFeed.ContactKind.Touch && sprintControl && sprintFoot==i)))
                ClearPushApproach(i);
        }
        if(reset || dt<=0f || !FreeBalance || !ballAvailable || ApplyingCushion ||
            headerIn>0f || bodyContactIn>0f || shotWeight>.01f || slideIn>0f ||
            tackleWeight>.01f || cue!=MatchFeed.ContactKind.DribbleTap)
        {
            step=default;
            return;
        }

        if(RepeatInstep(i)) return;
        ref var goal=ref legGoals[i];
        var tap=recoveringTap;
        if(tap.valid && !tap.knockOn && dribbleTap.valid && !dribbleTap.knockOn &&
            dribbleTap.foot!=i && TapInterval>.14f && TapInterval<.3f &&
            tap.foot==i && tap.Age(matchSampleTime)>=-.001f &&
            tap.Age(matchSampleTime)<.055f && (!step.active || step.tick!=tap.tick))
        {
            step.active=true;
            // Enter on the plant itself. A new preview must never pull
            // a boot already in flight back to a prior receiving mark.
            step.rolling=tap.exchange && dribbleTap.exchange;
            step.tick=tap.tick;
            step.mark=transform.TransformPoint(goal.ankle);
            step.strike=goal.ankle;
            step.facing=transform.rotation*goal.boot;
            step.interval=TapInterval;
            step.effort=Ease(2.7f,4.9f,move)*Ease(.58f,.92f,localTravel.z)*
                Ease(.04f,.36f,goal.ankle.z)*tap.strength;
            return;
        }
        if(!step.active) return;
        float age=matchSampleTime-step.tick/30f;
        if(step.rolling && age>=0f && age<2f*step.interval && dribbleTap.exchange && dribbleRun>.001f &&
            !preparing && !SprintTouchActive && passWeight<.01f && closeStride>.01f &&
            Vector3.Dot(dribbleTap.lane,recoveringTap.lane)>.60f)
        {
            float forward=Ease(.68f,.9f,localTravel.z)*(1f-Ease(195f,280f,Mathf.Abs(steeringSpeed)));
            float mix=forward*dribbleRun*(1f-Ease(.05f,.28f,shield));
            if(plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0f)
                mix*=Ease(.24f,.53f,plannedIn);
            if(mix>.001f && RollCarryStride(i,step,age,mix)) return;
        }
        if(age<0f || age>=.33f)
        {
            step=default;
            return;
        }
        float weight=step.effort*Ease(.003f,.048f,age)*(1f-Ease(.171f,.33f,age))*
            Ease(.50f,.88f,localTravel.z);
        if(preparing) weight*=Ease(.073f,.18f,plannedIn);
        if(dribbleTap.valid && dribbleTap.foot==i && dribbleTap.tick>step.tick)
            weight*=Ease(.036f,.16f,-dribbleTap.Age(matchSampleTime));
        if(weight<.001f || (SprintTouchActive && sprintFoot==i && sprintTime<sprintDuration)) return;

        // Roll over the mark at ground speed, then lift the heel and
        // fold the knee behind the hip before returning to the gait.
        float travel=transform.InverseTransformPoint(step.mark).z;
        float back=Mathf.Lerp(.23f,.33f,Ease(3f,6f,move));
        float roll=Ease(-.04f,back+.06f,-travel);
        float lift=Ease(back-.04f,back+.31f,-travel);
        var boot=Quaternion.Slerp(goal.boot,Quaternion.Euler(roll*52f,(2*i-1)*6f,0f),weight);
        Vector3 ankle=goal.ankle;
        // Decelerate into the back of the stride without a sudden stop.
        const float span=.13f;
        float remaining=Mathf.Max(0f,travel+back+span);
        float z=remaining>=2f*span ? travel : -back+remaining*remaining/(4f*span);
        ankle.z=Mathf.Lerp(ankle.z,z,weight);
        ankle.y=Mathf.Lerp(ankle.y,-BootSoleHeight(boot)/scale+.105f*lift,weight);
        Vector3 hip=transform.InverseTransformPoint(legs[i].upper.position);
        ankle=hip+Vector3.ClampMagnitude(ankle-hip,ReachAtBend(19f));
        if(StepClearance(i,hip,ankle,boot)<=0f) return;
        goal.ankle=ankle;
        goal.boot=boot;
    }

    // One whole step between alternating instep contacts. Keep the
    // supporting boot fixed in world space, including its sideways
    // position. The heel rises around the same stud until toe-off.
    bool RollCarryStride(int i,CarryStep step,float age,float mix)
    {
        ref var goal=ref legGoals[i];
        float cycle=2f*step.interval;
        float p=age/cycle;
        if(dribbleTap.foot==i)
        {
            // The interval can change by a tick at the handoff. Both
            // halves meet at mid-swing even when the new mark is early.
            p=1f+dribbleTap.Age(matchSampleTime)/(2f*TapInterval);
        }
        if(p<=0f || p>=1f) return false;
        float speed=Ease(3.2f,6.6f,move);
        float back=Mathf.Lerp(.29f,.42f,speed);
        float off=Mathf.Clamp((step.strike.z+back)/(Mathf.Max(2f,move)*cycle),.29f,.43f);
        float roll=Ease(off-.16f,off+.11f,p)*(1f-Ease(.46f,.90f,p));
        float compact=1f-Ease(2.2f,3.8f,move);
        float returning=Ease(off,.976f-.05f*Ease(.68f,1f,speed),p);
        float level=Ease(0f,.075f,p)*(1f-Ease(.78f,1f,p));
        Quaternion contact=Quaternion.Inverse(transform.rotation)*step.facing;
        Quaternion flat=Quaternion.Euler(0,contact.eulerAngles.y,0);
        Quaternion boot=Quaternion.Slerp(contact,flat,level)*Quaternion.Euler((54f-19f*compact)*roll,0,0);
        Vector3 ankle=transform.InverseTransformPoint(step.mark);
        // Flatten around the heel before transferring the anchor to
        // the toe. Holding the toe during heel strike drags the stud.
        Vector3 pivot=flat*ForefootStud-boot*ForefootStud;
        if(p<off) pivot=Vector3.Lerp(contact*HeelStud-boot*HeelStud,
            contact*HeelStud-flat*HeelStud+pivot,Ease(.08f,.16f,p));
        ankle+=pivot;
        float end=step.strike.z;
        if(dribbleTap.foot==i)
        {
            var next=transform.InverseTransformVector(dribbleTap.point-dribbleTap.root);
            end+=next.z-transform.InverseTransformVector(recoveringTap.point-recoveringTap.root).z;
        }
        if(p>off)
        {
            float t=(p-off)/(1f-off);
            // Match turf velocity at release, then round the recovery
            // under the thigh before extending to the next ball mark.
            float rear=step.strike.z-move*cycle*off;
            float drift=move*cycle*(1f-off)*t*(1f-t)*(1f-t);
            ankle.z=Mathf.Lerp(rear,end,returning)-drift*.68f+pivot.z;
            // Release the old world anchor as the runner cuts across it.
            float targetX=dribbleTap.foot==i ? NextInstep(i).x : step.strike.x;
            ankle.x=Mathf.Lerp(ankle.x,targetX,returning);
            float width=.104f+.044f*Ease(.08f,.18f,Mathf.Abs(contactLocal.x));
            ankle.x=Mathf.Lerp(ankle.x,(2*i-1)*width,Ease(off,off+.16f,p)*(1f-Ease(.72f,.96f,p)));
        }
        float lift=Mathf.Lerp(.078f-.042f*compact,.092f,speed)*Ease(off-.045f,off+.23f,p)*(1f-Ease(.48f,.94f,p));
        // Keep the advancing studs clear until the touch. Ease the
        // final knee extension over the whole downswing.
        lift+=.023f*Ease(.63f,.83f,p)*(1f-Ease(.935f,1f,p));
        float sole=-BootSoleHeight(boot)/scale;
        ankle.y=sole+lift+Mathf.Max(0f,step.strike.y-sole)*(1f-level);
        // Long touches require more height before full extension.
        float reach=Ease(.65f,1f,speed)*Ease(.65f,.91f,p);
        ankle.y=Mathf.Lerp(ankle.y,Mathf.Max(sole,step.strike.y+.018f),reach);
        return BlendCarryFoot(i,ankle,boot,mix*(1f-Ease(.955f,1f,p)));
    }

    // On repeated outside touches the ball-side leg plays twice per
    // running cycle. The other foot needs a full plant and recovery,
    // independent of which phase the original run clip was sampling.
    bool CarrySupport(int i,float phaseTime,float interval,float weight,bool push=false,CarryStep plant=default,float stanceOffset=0f)
    {
        if(weight<.001f || phaseTime<0f || phaseTime>=2f*interval) return false;
        float p=phaseTime/(2f*interval);
        float length=2f*interval*move;
        if(length<.1f) return false;
        float front=Mathf.Min(.19f,.15f*length);
        Vector3 strike=plant.active?plant.strike:push?NextInstep(i):Vector3.zero;
        float offset=push?strike.z-front:0f;
        float off=Mathf.Clamp((front+.33f)/length,.28f,.42f);
        float z=front-length*p;
        float lift=0f;
        if(p>off)
        {
            // Hermite return with ground speed at both ends.
            float t=(p-off)/(1f-off);
            z=front-length*off*(1f-t*t*(3f-2f*t))-length*(1f-off)*t*(1f-t)*(1f-2f*t);
            lift=.103f*Ease(0f,.34f,t)*(1f-Ease(.34f,1f,t))+.022f*Ease(.55f,.80f,t)*(1f-Ease(.93f,1f,t));
        }
        if(chaseWeight>.001f)
        {
            lift*=1f-.34f*chaseWeight;
            // Match turf speed before the boot settles. The Hermite swing
            // alone reaches that velocity only at the very end of the step.
            if(p>.90f)
            {
                float settle=1f-Ease(.014f,.019f,lift*scale);
                z=Mathf.Lerp(z,front+length*(1f-p),chaseWeight*settle);
            }
        }
        float side=i*2-1;
        float toeOff=off-.032f*chaseWeight;
        float roll=Ease(toeOff-.145f,toeOff+.145f,p)*(1f-Ease(.48f,.89f,p));
        roll*=1f-.14f*chaseWeight;
        float contact=push?1f-Ease(off,.63f,p):0f;
        Vector3 lane=transform.InverseTransformDirection(dribbleTap.lane);
        float angle=Mathf.Atan2(lane.x,lane.z)*Mathf.Rad2Deg+side*12f;
        if(plant.active) angle=Mathf.DeltaAngle(0f,(Quaternion.Inverse(transform.rotation)*plant.facing).eulerAngles.y);
        Quaternion flat=Quaternion.Euler(0,Mathf.Lerp(side*6f,angle,contact),0);
        Quaternion boot=flat*Quaternion.Euler(roll*51f,0,0);
        Vector3 ankle=new Vector3(side*.102f,0,z)+flat*ForefootStud-boot*ForefootStud;
        if(push)
        {
            // The first stance starts at the instep that released the
            // ball. Switching directly to the running width slides it.
            Vector3 atMark=plant.active?transform.InverseTransformPoint(plant.mark):transform.InverseTransformPoint(dribbleTap.root)+strike;
            ankle.z+=Mathf.Lerp(offset,atMark.z-front+length*p,1f-Ease(.24f,off,p))*contact;
            ankle.x+=contact*(atMark.x-side*.102f);
        }
        if(plant.active)
        {
            var landing=Quaternion.Inverse(transform.rotation)*plant.facing;
            Vector3 heel=landing*HeelStud-flat*HeelStud;
            ankle+=heel*(1f-Ease(off,.63f,p));
        }
        ankle.z+=stanceOffset;
        ankle.y=lift-BootSoleHeight(boot)/scale;
        return BlendCarryFoot(i,ankle,boot,weight);
    }

    bool RepeatInstep(int i)
    {
        if(dribbleTap.repeats<2 || !recoveringTap.valid || !dribbleTap.valid ||
            dribbleTap.foot!=recoveringTap.foot || preparing || SprintTouchActive ||
            passWeight>.01f || TapInterval<.15f || TapInterval>.24f) return false;
        float since=recoveringTap.Age(matchSampleTime);
        if(since<-.001f || since>=TapInterval) return false;
        since=Mathf.Max(0f,since);
        float weight=Ease(.74f,.95f,localTravel.z)*Ease(2.2f,3.8f,move)*
            (1f-Ease(35f,100f,Mathf.Abs(steeringSpeed)))*closeStride;
        if(weight<.001f) return false;
        bool support=(dribbleTap.repeats&1)==0;
        if(i!=dribbleTap.foot)
        {
            float age=since+(support?0f:TapInterval);
            if(dribbleTap.repeats==2) weight*=Ease(0f,.14f,since);
            return CarrySupport(i,age,TapInterval,weight);
        }
        // The playing boot settles under the runner on the weight-bearing
        // step. On the other step it brushes the ball in a shorter arc.
        if(since<.001f) return false;
        float t=since/TapInterval;
        float roll=Ease(.24f,.56f,t)*(1f-Ease(.56f,.92f,t));
        float side=2*i-1;
        float yawAngle=Mathf.Atan2(contactLocal.x,contactLocal.z)*Mathf.Rad2Deg+side*12f;
        Quaternion flat=Quaternion.Euler(0,yawAngle,0);
        Quaternion boot=flat*Quaternion.Euler((support?6f:12f)*roll,0,0);
        Vector3 ankle=transform.InverseTransformPoint(recoveringTap.point);
        Vector3 target=NextInstep(i);
        ankle+=target-transform.InverseTransformVector(recoveringTap.point-recoveringTap.root);
        float back=support?.105f:Mathf.Min(.285f,.39f*move*TapInterval);
        float draw=target.z-ankle.z;
        ankle.z=target.z-Mathf.Min(back,Mathf.Max(0f,draw))*(1f-Ease(.36f,.98f,t));
        ankle+=flat*ForefootStud-boot*ForefootStud;
        float air=support?Mathf.Sin(Mathf.PI*t):Ease(.265f,.57f,t)*(1f-Ease(.67f,1f,t));
        // Lift before the instep starts its forward sweep. The studs
        // otherwise skim the ground between sampled contact frames.
        float lift=Mathf.Max(air*(support?.04f:.033f),.023f*Ease(.64f,.83f,t)*(1f-Ease(.87f,1f,t)));
        ankle.y=-BootSoleHeight(boot)/scale+lift;
        return BlendCarryFoot(i,ankle,boot,weight*Ease(0f,.115f,t)*(1f-Ease(.92f,1f,t)));
    }

    // Lower the heel into contact only as the forward swing ends. At
    // high frame rates the studs can skim the turf just before impact.
    void ClearPushApproach(int i)
    {
        float age=dribbleTap.Age(matchSampleTime);
        if(age<=-.065f || age>=-.001f || move<1.8f || localTravel.z<.8f ||
            shotWeight>.01f || passWeight>.01f || headerIn>0f || bodyContactIn>0f) return;
        ref var goal=ref legGoals[i];
        float lift=.023f*Ease(-.065f,-.036f,age)*(1f-Ease(-.023f,0f,age));
        float height=lift-BootSoleHeight(goal.boot)/scale;
        if(goal.ankle.y>=height) return;
        Vector3 ankle=goal.ankle;
        ankle.y=height;
        var away=Vector3.ProjectOnPlane(ankle-contactLocal,Vector3.up).normalized;
        var (retreat,_)=BootBallShift(ankle,contactLocal,goal.boot,i,away,PitchBall.Radius/scale);
        if(retreat<.025f) goal.ankle=ankle+away*retreat;
    }

    // Keep the cadence of a forward knock-on while the ball is loose.
    // The lead foot at pickup is usually the next swing, even when the
    // other boot is closer to the future ball mark at preview time.
    struct ChaseStep
    {
        public CarryStep plant;
        public int foot, release;
        public bool anchored;
    }
    ChaseStep chase;
    float chaseWeight;

    bool ChaseFoot(int tick,out int foot)
    {
        foot=-1;
        if(!chase.plant.active || chaseWeight<.45f || tick<=chase.plant.tick ||
            tick-chase.release>37 || move<2.6f || localTravel.z<.9f || preparing ||
            !FreeBalance || Mathf.Abs(steeringSpeed)>55f) return false;
        float steps=(tick-chase.plant.tick)/(30f*chase.plant.interval);
        int count=Mathf.RoundToInt(steps);
        if(count<1 || Mathf.Abs(steps-count)>.46f) return false;
        foot=chase.foot^(count&1);
        return true;
    }

    void UpdateChaseStep(bool reset,float dt)
    {
        chaseWeight=0f;
        if(reset || dt<=0f || !ballAvailable || !FreeBalance || preparing ||
            shotWeight>.01f || passWeight>.01f || tackleWeight>.01f || slideIn>0f ||
            ApplyingCushion || headerIn>0f || bodyContactIn>0f ||
            (cue!=MatchFeed.ContactKind.Touch && cue!=MatchFeed.ContactKind.DribbleTap))
        {
            chase=default;
            return;
        }

        bool AtImpact(float elapsed) => elapsed>=-.001f && elapsed<dt+.001f;
        bool release=dribbleTap.valid && dribbleTap.knockOn && AtImpact(dribbleTap.Age(matchSampleTime)) &&
            (!chase.plant.active || dribbleTap.tick!=chase.release);
        int tick=-1,foot=-1;
        if(release && dribbleTap.strength>.8f && localTravel.z>.91f && move>2.65f)
        {
            tick=dribbleTap.tick;
            foot=dribbleTap.foot;
            chase.release=tick;
        }
        else if(chase.plant.active)
        {
            if(SprintTouchActive && sprintEvent>chase.plant.tick &&
                AtImpact(sprintTime-sprintDuration))
            {
                tick=sprintEvent;
                foot=sprintFoot;
            }
            else
            {
                // A short preview can replace the tap at impact. Longer
                // intervals leave it current until the following sample.
                var tap=dribbleTap.valid && dribbleTap.Age(matchSampleTime)>=-.001f ?
                    dribbleTap : recoveringTap;
                if(tap.valid && tap.tick>chase.plant.tick && AtImpact(tap.Age(matchSampleTime)))
                {
                    tick=tap.tick;
                    foot=tap.foot;
                }
            }
        }
        if(tick>=0 && (!chase.plant.active || tick!=chase.plant.tick))
        {
            chase.anchored=false;
            chase.foot=foot;
            chase.plant=new CarryStep { active=true,tick=tick,
                interval=Mathf.Clamp(Mathf.Round(.79f*30f/Mathf.Max(1f,move)),5f,7f)/30f };
        }
        if(!chase.plant.active) return;
        float age=matchSampleTime-chase.plant.tick/30f;
        float sincePush=matchSampleTime-chase.release/30f;
        if(age<-.001f || age>.88f || sincePush>1.31f)
        {
            chase=default;
            return;
        }
        float weight=Ease(2.4f,3.12f,move)*Ease(.76f,.97f,localTravel.z)*
            (1f-Ease(35f,100f,Mathf.Abs(steeringSpeed)))*(1f-Ease(.05f,.32f,Mathf.Max(press,shield)));
        // Long releases turn into a free sprint. Hand back to the
        // running gait before the original step would overreach.
        weight*=1f-Ease(1.28f,2.1f,contactLocal.magnitude);
        weight*=1f-Ease(.94f,1.16f,move*chase.plant.interval);
        chaseWeight=weight*(1f-Ease(.68f,.88f,age))*(1f-Ease(1.18f,1.31f,sincePush));
        if(chaseWeight<.001f) return;
        float phaseTime=age/chase.plant.interval;
        Vector3 centre=hips.localPosition;
        centre.y=Mathf.Lerp(centre.y,.844f+.011f*Mathf.Cos(2f*Mathf.PI*phaseTime+.35f),chaseWeight);
        hips.localPosition=centre;
    }

    bool ChaseStride(int i)
    {
        ref var plant=ref chase.plant;
        ref var goal=ref legGoals[i];
        float age=Mathf.Max(0f,matchSampleTime-plant.tick/30f);
        bool played=i==chase.foot;
        if(played && !chase.anchored)
        {
            chase.anchored=true;
            plant.mark=transform.TransformPoint(goal.ankle);
            plant.strike=goal.ankle;
            plant.facing=transform.rotation*goal.boot;
            return true;
        }

        float interval=plant.interval;
        // Spread the difference between the free running cadence and
        // the confirmed pickup time across the approach to the ball.
        float clock=age, stanceOffset=0f;
        if(SprintTouchActive && sprintEvent>plant.tick)
        {
            float span=(sprintEvent-plant.tick)/30f;
            float correction=Mathf.Round(span/interval)*interval-span;
            float travel=Ease(0f,1f,sprintTime/sprintDuration);
            // A late pickup must not hold the trailing leg behind
            // the hips. Delay that foot only once its toe has lifted.
            if(i!=sprintFoot && correction<0f)
                travel*=Ease(.32f,.58f,(age-span-correction+interval)/(2f*interval));
            clock+=correction*travel;
            // Adjust swing timing without speeding up a planted foot.
            // Only shift the landing point if the boot is still in
            // flight when the preview arrives.
            if(i!=sprintFoot && correction>0f)
            {
                float early=Ease(0f,.075f,sprintDuration-sprintStepSeconds-interval);
                stanceOffset=move*correction*(travel-.5f*early);
            }
        }
        float p=Mathf.Repeat(clock+(played?0f:interval),2f*interval);
        float weight=chaseWeight;
        float lead=1f;
        if(SprintTouchActive && sprintFoot==i) lead=sprintDuration-sprintTime;
        if(dribbleTap.valid && dribbleTap.foot==i && dribbleTap.tick>plant.tick)
            lead=-dribbleTap.Age(matchSampleTime);
        if(lead>=-.001f) weight*=Ease(.002f,.075f,lead);
        if(weight<.001f) return true;
        bool first=played && clock<2f*interval;
        float phase=p/(2f*interval);
        float loaded=phase>.66f ? Ease(.79f,.99f,phase) : 1f-Ease(.34f,.52f,phase);
        bool moved=CarrySupport(i,p,interval,weight,first,first?plant:default,stanceOffset*loaded);
        if(moved && (lead<0f || lead>=.14f))
            HoldChaseStud(i,weight);
        if(lead>.001f && lead<.14f)
        {
            // Let the knee open over the downswing, with the studs
            // still off the grass until the scheduled touch.
            float swing=Ease(0f,.035f,lead)*(1f-Ease(.052f,.13f,lead));
            float height=-BootSoleHeight(goal.boot)/scale+Mathf.Lerp(.027f,.045f,Ease(.028f,.07f,lead));
            goal.ankle.y=Mathf.Lerp(goal.ankle.y,height,.84f*swing);
            if(dribbleTap.valid && dribbleTap.foot==i && dribbleTap.tick>plant.tick)
                ClearPushApproach(i);
            return true;
        }
        return moved;
    }

    // A pickup can advance or delay the next swing. Keep the loaded
    // stud on its pitch mark through the roll, then let the swing
    // absorb the timing change once the studs have come clear.
    void HoldChaseStud(int i,float weight)
    {
        ref var sample=ref plants[i];
        if(!sample.hasSoleSample) return;
        ref var goal=ref legGoals[i];
        // Roll from the heel onto the forefoot without moving the
        // old contact point while the sole is still flattening.
        Vector3 toe=goal.boot*ForefootStud;
        Vector3 heel=goal.boot*HeelStud;
        bool onHeel=heel.y<toe.y-.001f ||
            (heel.y<=toe.y+.001f && sample.lastHeel.y<sample.lastToe.y);
        Vector3 stud=onHeel?heel:toe;
        Vector3 last=onHeel?sample.lastHeel:sample.lastToe;
        float height=(goal.ankle.y+stud.y)*scale;
        float previous=last.y-transform.position.y;
        float lockWeight=weight*(1f-Ease(.016f,.036f,height))*(1f-Ease(.015f,.019f,previous));
        if(lockWeight<=.001f) return;
        Vector3 delta=transform.InverseTransformPoint(last)-stud-goal.ankle;
        delta.y=0f;
        lockWeight*=1f-Ease(.035f,.075f,delta.magnitude*scale);
        if(lockWeight<=.001f) return;
        Vector3 ankle=goal.ankle+delta*lockWeight;
        Vector3 hip=transform.InverseTransformPoint(legs[i].upper.position);
        if((ankle-hip).magnitude<=ReachAtBend(24f) && StepClearance(i,hip,ankle,goal.boot)>0f)
            goal.ankle=ankle;
    }

    // After an open-field knock-on the ball is briefly unowned. Finish
    // the push and take the next support step before the pickup takes over.
    void FollowKnockOn(int i)
    {
        if(!dribbleTap.valid || !dribbleTap.knockOn || preparing ||
            shotWeight>.01f || passWeight>.01f || tackleWeight>.01f || slideIn>0f ||
            ApplyingCushion || headerIn>0f || bodyContactIn>0f ||
            (cue!=MatchFeed.ContactKind.Touch && cue!=MatchFeed.ContactKind.DribbleTap)) return;
        float age=dribbleTap.Age(matchSampleTime);
        if(age<.001f || age>.55f) return;
        float weight=Ease(2.4f,3.7f,move)*Ease(.76f,.97f,localTravel.z)*
            (1f-Ease(35f,100f,Mathf.Abs(steeringSpeed)))*dribbleTap.strength*
            (1f-Ease(.34f,.54f,age));
        if(SprintTouchActive)
            weight*=Ease(.045f,.18f,sprintDuration-sprintTime);
        if(weight<.001f) return;
        float interval=Mathf.Clamp(.84f/move,.18f,.24f);
        bool pushed=i==dribbleTap.foot;
        float p=Mathf.Repeat(age+(pushed?0f:interval),2f*interval);
        float blend=Ease(pushed?0f:.035f,pushed?.032f:.205f,age);
        CarrySupport(i,p,interval,weight*blend,pushed && age<2f*interval);
    }

    bool BlendCarryFoot(int i,Vector3 ankle,Quaternion boot,float weight)
    {
        ref var goal=ref legGoals[i];
        Vector3 hip=transform.InverseTransformPoint(legs[i].upper.position);
        ankle=hip+Vector3.ClampMagnitude(ankle-hip,ReachAtBend(24f));
        ankle=Vector3.Lerp(goal.ankle,ankle,weight);
        boot=Quaternion.Slerp(goal.boot,boot,weight);
        if(StepClearance(i,hip,ankle,boot)<=0f) return false;
        goal.ankle=ankle;
        goal.boot=boot;
        return true;
    }

    float carryArmSwing;

    float CarryArmWeight(bool reset,float dt)
    {
        bool running=(cue==MatchFeed.ContactKind.Touch || cue==MatchFeed.ContactKind.DribbleTap) &&
            dribbleTap.valid && !dribbleTap.knockOn && dribbleTap.Age(matchSampleTime)<.01f;
        float target=running ? closeStride*Ease(2.8f,4.9f,move)*(1f-.62f*carryCut) : 0f;
        carryArmSwing=reset || !FreeBalance || !ballAvailable || ApplyingCushion ||
            headerIn>0f || bodyContactIn>0f ? 0f : Mathf.Lerp(carryArmSwing,target,Damp(19f,dt));
        return carryArmSwing*(1f-Mathf.Max(passWeight,shotWeight))*(1f-.65f*cushionWeight)*
            (1f-Ease(.06f,.48f,Mathf.Max(press,shield)));
    }

    void SwingWithCarryStep(int i,float weight)
    {
        if(weight<.001f) return;
        // The touch can put the legs half a cycle away from the sprint
        // clip. Follow the actual stride with the opposite shoulder.
        float reach=legGoals[1].ankle.z-legGoals[0].ankle.z;
        float side=i*2-1;
        float swing=side*Mathf.Clamp(reach/.52f,-1f,1f);
        var arm=arms[i];
        arm.upper.localRotation=Quaternion.Slerp(arm.upper.localRotation,
            Quaternion.Euler(7f+38f*swing,-side*6f,side*(13f+3f*swing)),weight);
        arm.lower.localRotation=Quaternion.Slerp(arm.lower.localRotation,
            Quaternion.Euler(-83f+13f*swing,-side*7f,-side*4f),weight);
    }

    void UpdateDribbleRun(bool possession,bool reset,float dt)
    {
        if(reset) dribbleRun=dribbleTurn=carryCut=carryBank=dribbleBalance=0f;
        if(!dribbleTap.valid || keeper || official || AtlasFootwork) return;
        float age=dribbleTap.Age(matchSampleTime);
        bool free=possession && FreeBalance && !preparing && !SprintTouchActive &&
            passWeight<.01f && shotWeight<.01f && headerIn<=0f && bodyContactIn<=0f;
        float target=free && dribbleTap.exchange && age<.015f ?
            Ease(1.45f,recoveringTap.exchange?2.16f:3.8f,move)*Ease(.56f,.90f,localTravel.z) : 0f;
        dribbleRun=Mathf.MoveTowards(dribbleRun,target,dt*(target>dribbleRun?7f:9f));
        // The feet have to switch on the feed's clock. Let the shoulders
        // and arms follow the new rhythm over the next few samples.
        dribbleBalance=Mathf.Lerp(dribbleBalance,dribbleRun,Damp(17f,dt));
        if(dribbleBalance<.005f) dribbleBalance=0f;
        dribbleTurn=Mathf.MoveTowards(dribbleTurn,free && dribbleTap.gather && age<.015f?1f:0f,dt*8f);
        // Open the arms and lower the shoulder into a change of direction.
        // Follow the turn across touches, independent of which boot is next.
        bool close=free && dribbleTap.valid && !dribbleTap.knockOn && age<.06f;
        float wide=Ease(.11f,.43f,Mathf.Abs(contactLocal.x));
        float bend=Mathf.Max(wide,Ease(55f,190f,Mathf.Abs(steeringSpeed)));
        float cut=close ? bend*(1f-Ease(.12f,.58f,shield)) : 0f;
        carryCut=Mathf.Lerp(carryCut,cut,Damp(cut>carryCut?16f:10f,dt));
        carryBank=Mathf.Lerp(carryBank,Mathf.Clamp(contactLocal.x*1.6f+.52f*cornering,-1f,1f)*cut,Damp(14f,dt));
        if(dribbleRun<=0f && dribbleBalance<=0f) return;
        if(dribbleTap.exchange && dribbleRun>0f)
        {
            dribblePhase=Mathf.Repeat(.5f*dribbleTap.foot+.5f*age/TapInterval,1f);
        }
        else dribblePhase=Mathf.Repeat(dribblePhase+dt*filteredCadence,1f);
    }

    void DribbleStride(int foot,ref Vector3 goal,ref float yawAngle,ref float pitch)
    {
        if(dribbleRun<=0f || !dribbleTap.exchange || preparing || !FreeBalance) return;
        float side=foot*2-1;
        float p=Mathf.Repeat(dribblePhase+.5f*foot,1f);
        // The striking instep owns the instant of contact. The foot lands
        // just afterwards and the body runs over the planted forefoot.
        float weight=dribbleRun*Ease(.04f,.21f,p)*(1f-Ease(.76f,.976f,p));
        weight*=1f-Ease(0f,.05f,dribbleTap.Age(matchSampleTime));
        if(weight<.001f) return;
        float effort=Ease(2.5f,6.65f,move);
        float cycleLength=Mathf.Clamp(move,2.4f,6.4f)*2f*TapInterval;
        float front=Mathf.Lerp(.23f,.33f,effort);
        float back=Mathf.Lerp(.25f,.39f,effort);
        // The support boot moves backwards at ground speed until toe-off.
        // Start its return when it runs out of reach, without a pause behind the hip.
        float off=Mathf.Min(.50f,(front+back)/cycleLength);
        // Blend into toe-off before the rear limit. Both position and
        // velocity then meet the return arc at the same point.
        float rollOut=Mathf.Min(.095f,.35f*off);
        float untilOff=Mathf.Max(0f,off-p);
        float travel=untilOff>=rollOut ? untilOff-.5f*rollOut : untilOff*untilOff/(2f*rollOut);
        float rear=front-cycleLength*(off-.5f*rollOut);
        float z=p<=off ? rear+cycleLength*travel : Mathf.Lerp(rear,front,Ease(off,.98f,p));
        float roll=Ease(off*.68f,off+.09f,p);
        float fold=Ease(off-.035f,off+.23f,p)*(1f-Ease(off+.23f,.94f,p));
        float angle=Mathf.Lerp(0f,60f+13f*effort,roll);
        angle=Mathf.Lerp(angle,-7f,Ease(.61f,.93f,p));
        float lift=fold*Mathf.Lerp(.10f,.21f,effort)+.036f*Ease(.76f,.88f,p);
        // Pivot on the toe as the heel leaves the turf.
        z+=(ForefootStud-Quaternion.Euler(angle,0,0)*ForefootStud).z*(1f-Ease(.34f,.57f,p));
        float y=-AthleteAppearance.BootBottom(angle)-BootRock(angle)+lift;
        Vector3 step=new Vector3(side*(.091f+.024f*fold),y,z);
        goal=Vector3.Lerp(goal,step,weight);
        pitch=Mathf.LerpAngle(pitch,angle,weight);
        yawAngle=Mathf.LerpAngle(yawAngle,side*6f,weight);
    }

    void DribblePosture()
    {
        if(!FreeBalance || (dribbleBalance<=0 && dribbleTurn<=0 && carryCut<.001f)) return;
        float cycle=dribblePhase*2f*Mathf.PI;
        float side=Mathf.Cos(cycle-.26f);
        float weight=dribbleBalance*(1f-Mathf.Max(passWeight,shotWeight));
        Quaternion face=head.rotation;
        if(dribbleTurn>0)
        {
            float turn=dribbleTurn*(1f-dribbleBalance)*(1f-Mathf.Max(passWeight,shotWeight));
            float pacing=Ease(.2f,3.8f,move);
            float off=Mathf.Clamp(contactLocal.x,-.60f,.60f);
            hips.localPosition+=new Vector3(Mathf.Clamp(off*.07f,-.04f,.04f),-.022f,.016f)*turn;
            chest.localRotation*=Quaternion.Euler((7f-pacing*3f)*turn,off*11f*turn,-off*10f*turn);
            head.rotation=Quaternion.Slerp(face,transform.rotation*Quaternion.Euler(15f,gazeYaw+off*20f,0f),.5f*turn);
        }
        if(weight>0f)
        {
            Vector3 center=hips.localPosition;
            center.y=Mathf.Lerp(center.y,.853f+.028f*Mathf.Cos(2f*cycle+.27f),weight);
            center.x=Mathf.Lerp(center.x,-.026f*Mathf.Sin(cycle),weight);
            center.z=Mathf.Lerp(center.z,.027f,weight);
            hips.localPosition=center;
            hips.localRotation=Quaternion.Slerp(hips.localRotation,Quaternion.Euler(2f,9f*side,-3f*Mathf.Sin(cycle)),weight);
            var lean=Quaternion.Euler(15f+6f*Ease(3.4f,6.6f,move),-10f*side+gazeYaw*.13f,-cornering*10f+2.5f*side);
            chest.rotation=Quaternion.Slerp(chest.rotation,transform.rotation*lean,weight);
            head.rotation=Quaternion.Slerp(face,transform.rotation*Quaternion.Euler(10f,gazeYaw+runningGlance,0f),weight*.67f);
        }
        LeanIntoCut();
    }

    float filteredDrive;
    float supportSide, shoulderSwing, carryFreedom, carryFollow;

    float touchLoad, touchSway, touchFollow, markerLoad, markerSide, exchangeLoad;

    // Transfer weight across a pair of touches on the contact clock. The
    // receiving boot takes load after impact while its partner comes free.
    void TransferCarryWeight(bool reset,float dt)
    {
        if(reset || dt<=0f || !FreeBalance || !ballAvailable || ApplyingCushion ||
            headerIn>0f || bodyContactIn>0f || shotWeight>.01f || slideIn>0f)
        {
            touchLoad=touchSway=touchFollow=markerLoad=markerSide=exchangeLoad=0f;
            return;
        }

        float pickup=sprintTime-sprintDuration;
        float trap=SprintTouchActive ? Ease(-.21f,-.049f,pickup)*(1f-Ease(.024f,.174f,pickup)) : 0f;
        float receive=Mathf.Max(trap,Mathf.Max(cushionWeight,reception));
        var marker=transform.InverseTransformDirection(receivingMarker);
        float near=marker.sqrMagnitude>.001f ? 1f-Ease(1.05f,3.2f,marker.magnitude) : 0f;
        float room=1f-Ease(.08f,.75f,Mathf.Max(press,shield));
        float brace=receive*near*room;
        markerLoad=Mathf.Lerp(markerLoad,brace,Damp(brace>markerLoad?21f:9f,dt));
        markerSide=Mathf.Lerp(markerSide,brace*Mathf.Clamp(marker.x/.85f,-1f,1f),Damp(13f,dt));

        float age=dribbleTap.Age(matchSampleTime);
        bool fromTrap=sprintFoot>=0 && sprintEvent<dribbleTap.tick &&
            (!recoveringTap.valid || sprintEvent>recoveringTap.tick);
        float span=fromTrap ? (dribbleTap.tick-sprintEvent)/30f : TapInterval;
        float load=0f, side=0f, swap=0f;
        if(dribbleTap.valid && !dribbleTap.knockOn && (fromTrap || recoveringTap.valid) &&
            span>.05f && span<.30f && age>=-span-.001f && age<.10f)
        {
            float oldSide=1-2*(fromTrap?sprintFoot:recoveringTap.foot);
            float nextSide=1-2*dribbleTap.foot;
            // Start moving across as the first foot unloads. The pelvis
            // filter and the shoulder lag both add time after this curve.
            float transfer=Ease(0f,.69f,1f+age/span);
            side=Mathf.Lerp(oldSide,nextSide,transfer);
            swap=oldSide!=nextSide ? 1f : 0f;
            load=dribbleTap.strength*(1f-Ease(.015f,.10f,age))*
                (1f-Ease(1.1f,2f,contactLocal.magnitude))*room;
        }
        touchLoad=Mathf.Lerp(touchLoad,load,Damp(load>touchLoad?23f:10f,dt));
        exchangeLoad=Mathf.Lerp(exchangeLoad,swap*load,Damp(23f,dt));
        touchSway=Mathf.Lerp(touchSway,side*load,Damp(23f,dt));
        // Let the shoulders arrive later than the hips. Stop carrying
        // the lean into a shot, a challenge or the next pass.
        touchFollow=Mathf.Lerp(touchFollow,touchSway,Damp(14f,dt));
        float free=1f-Ease(.04f,.84f,passWeight);
        float gather=receive*(1f-Ease(1.5f,3.2f,contactLocal.magnitude))*(1f-Ease(.15f,.7f,touchLoad));
        float settle=free*Mathf.Max(gather,Mathf.Max(touchLoad,markerLoad));
        if(settle<.002f) return;
        var centre=hips.localPosition;
        // Keep the planted hip quiet when the same boot plays twice.
        float shift=exchangeLoad*(1f-Ease(0f,.07f,age));
        centre.x+=free*(.046f*touchSway*shift-.023f*markerSide);
        centre.y-=free*(.014f*markerLoad+.008f*shift)*Ease(.69f,.80f,centre.y);
        // Rise over the new support instead of sinking between the boots.
        // Leave enough bend in each leg to reach its existing stud marks.
        float lift=Ease(3.4f,5.7f,move)*Ease(.005f,.085f,-age);
        float rise=free*exchangeLoad*lift*Mathf.Clamp(.871f-centre.y,0f,.051f);
        if(rise>0f)
        {
            for(int i=0;i<2;i++)
            {
                var hip=transform.InverseTransformPoint(legs[i].upper.position)+centre-hips.localPosition;
                rise*=FootRoom(hip-legGoals[i].ankle,Vector3.up*rise,ReachAtBend(19f));
            }
            centre.y+=rise;
        }
        hips.localPosition=centre;
        var face=head.rotation;
        var roll=free*(4.5f*markerSide-5.8f*touchFollow);
        var twist=free*(4f*touchSway-6f*markerSide);
        var up=transform.InverseTransformDirection(chest.up);
        float pitch=Mathf.Atan2(up.z,up.y)*Mathf.Rad2Deg;
        // Hinge toward the incoming ball, then release the bend as the
        // next leg takes over. Preserve the stronger lean of a sprint.
        float hinge=gather*Mathf.Clamp(27f-pitch,0f,5f);
        float riseOut=exchangeLoad*(1f-gather)*Mathf.Clamp(pitch-15f,0f,3.5f);
        var lean=free*(4f*markerLoad+1.6f*touchLoad+hinge-riseOut);
        chest.rotation=Quaternion.AngleAxis(lean,transform.right)*Quaternion.AngleAxis(roll,transform.forward)*
            Quaternion.AngleAxis(twist,transform.up)*chest.rotation;
        head.rotation=Quaternion.Slerp(head.rotation,face,.83f);
    }

    void BalanceCarryStep(bool reset,float dt)
    {
        carryFreedom=0f;
        if(reset || !FreeBalance || !ballAvailable || ApplyingCushion || headerIn>0f ||
            bodyContactIn>0f || shotWeight>.01f)
        {
            supportSide=shoulderSwing=carryFollow=0f;
            return;
        }

        // The last touch can overlap a pass wind-up. Keep the chest and
        // forearms moving through that handover, yielding by release.
        float follow=Mathf.Max(closeStride,carryCut*.75f);
        carryFollow=Mathf.Lerp(carryFollow,follow,Damp(follow>carryFollow?18f:4f,dt));
        if(preparing || closeStride<.005f)
        {
            supportSide=shoulderSwing=0f;
            return;
        }

        // A timed touch takes over from the gait, so read the two finished
        // boot targets instead of assuming the run phase still matches them.
        float Load(int foot)
        {
            ref var step=ref legGoals[foot];
            float clearance=step.ankle.y+BootSoleHeight(step.boot)/scale;
            float underHip=1f-Ease(.23f,.51f,Mathf.Abs(step.ankle.z));
            return underHip*(1f-Ease(.012f,.155f,clearance));
        }
        float left=Load(0),right=Load(1);
        float pressure=Mathf.Max(left,right);
        float side=(right-left)/Mathf.Max(.55f,left+right);
        // Retain a little momentum through flight. Reverse the transfer
        // promptly once the other boot takes the runner's weight.
        supportSide=Mathf.Lerp(supportSide,side,Damp(8f+21f*pressure,dt));
        float reach=legGoals[1].ankle.z-legGoals[0].ankle.z;
        shoulderSwing=Mathf.Lerp(shoulderSwing,Mathf.Clamp(reach/.56f,-1f,1f),Damp(16f,dt));
        carryFreedom=closeStride*(1f-Mathf.Max(passWeight,shotWeight))*
            (1f-Ease(.06f,.48f,Mathf.Max(press,shield)))*(1f-.65f*cushionWeight);

        // The pelvis travels over the support leg, then rises as the
        // knee extends. Keep the existing forward reach for ball contact.
        Vector3 centre=hips.localPosition;
        float weight=carryFreedom*(1f-.42f*carryCut);
        centre.x=Mathf.Lerp(centre.x,.045f*supportSide,weight*.76f);
        float running=cue==MatchFeed.ContactKind.DribbleTap ? Ease(2.8f,5.2f,move) : 0f;
        centre.y-=.023f*pressure*weight*Ease(.73f,.84f,centre.y)*(1f-.76f*running);
        if(dribbleTap.exchange && recoveringTap.exchange && dribbleRun>.01f)
        {
            float stepWeight=dribbleRun*Ease(1.6f,2.2f,move)*(1f-Ease(.05f,.28f,shield));
            if(plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0f)
                stepWeight*=Ease(.24f,.53f,plannedIn);
            float height=.848f+.012f*running+.011f*Mathf.Cos(4f*Mathf.PI*dribblePhase+.42f);
            centre.y=Mathf.Lerp(centre.y,height,stepWeight);
        }
        if(dribbleTap.repeats>=2 && TapInterval>.14f && dribbleTap.Age(matchSampleTime)<0f)
        {
            float t=recoveringTap.Age(matchSampleTime)/TapInterval;
            float steady=weight*Ease(2.2f,3.8f,move)*(1f-Ease(35f,100f,Mathf.Abs(steeringSpeed)));
            centre.y=Mathf.Lerp(centre.y,.84f+.006f*Mathf.Cos(2f*Mathf.PI*t+.35f),steady);
            // Keep the pelvis facing the repeated contact instead of
            // twisting the reaching hip away on every other stride.
            var torso=chest.rotation;
            hips.localRotation=Quaternion.Slerp(hips.localRotation,Quaternion.identity,.68f*steady);
            chest.rotation=torso;
        }
        hips.localPosition=centre;

        // Counter the advancing thigh with the opposite shoulder. The
        // neck absorbs the rotation so the eyes keep tracking play.
        var face=head.rotation;
        Vector3 axis=transform.InverseTransformDirection(chest.right);
        float yaw=Mathf.Atan2(-axis.z,axis.x)*Mathf.Rad2Deg;
        float roll=Mathf.Asin(Mathf.Clamp(axis.y,-1f,1f))*Mathf.Rad2Deg;
        float twist=weight*(8f*shoulderSwing-.28f*Mathf.Clamp(yaw,-14f,14f));
        float bank=weight*(-4.5f*supportSide-.36f*Mathf.Clamp(roll,-9f,9f));
        float absorb=weight*(pressure-.48f)*3.5f;
        chest.rotation=Quaternion.AngleAxis(absorb,transform.right)*Quaternion.AngleAxis(bank,transform.forward)*
            Quaternion.AngleAxis(twist,transform.up)*chest.rotation;
        head.rotation=Quaternion.Slerp(head.rotation,face,.86f);
    }

    void RelaxCarryArm(int foot)
    {
        if(carryFreedom<=.001f) return;
        var arm=arms[foot];
        int side=foot*2-1;
        // Let the elbow open on the backswing. The outside arm floats
        // out for balance while the loaded side stays closer to the shirt.
        float trail=side*shoulderSwing;
        float outside=Mathf.Max(0f,-side*supportSide);
        float open=carryFreedom*(5f+8f*outside);
        float release=carryFreedom*(10f+8f*trail);
        arm.upper.localRotation*=Quaternion.Euler(-4f*carryFreedom,0f,side*open);
        arm.lower.localRotation*=Quaternion.Euler(release,0f,0f);
    }

    float runEffort, turnLead, strideSwing, turnWeight, armTurn, pivotLift, pushArmDrive;
    float pivotArmReturn, turnHold;
    int armPushTick;

    void TurnIntoRun(bool reset,float dt,float yawStep,float remaining)
    {
        pushArmDrive=pivotArmReturn=0f;
        if(reset || dt<=.0001f || !FreeBalance || !ballAvailable || ApplyingCushion ||
            headerIn>0f || bodyContactIn>0f || shotWeight>.01f)
        {
            armPushTick=0;
            runEffort=turnLead=strideSwing=turnWeight=armTurn=pivotLift=turnHold=0f;
            return;
        }

        float room=(1f-Ease(.04f,.64f,Mathf.Max(press,shield)))*(1f-Ease(.01f,.52f,passWeight));
        float free=room*(1f-cushionWeight);
        // The ball preview can end before the arms have settled into the
        // sprint. Keep the release clock through the next receiving step.
        if(armPushTick>0)
        {
            float sincePush=matchSampleTime-armPushTick/30f;
            if(sincePush>=1.43f || preparing) armPushTick=0;
            else pivotArmReturn=Ease(.51f,.79f,sincePush)*(1f-Ease(1.18f,1.43f,sincePush))*free;
        }
        float near=1f-Ease(1.5f,3.8f,contactLocal.magnitude);
        float relevance=Mathf.Max(near,Mathf.Max(closeStride,filteredDrive));
        // A tight pivot can produce a large forward acceleration while
        // travelling backwards. Wait for the new push-off before pitching.
        float thrust=Vector3.Dot(runAcceleration,transform.forward);
        float effort=Ease(.9f,5.1f,thrust)*Ease(.40f,.95f,localTravel.z)*
            Ease(.6f,2.1f,move)*(1f-Ease(.09f,.48f,braking))*Mathf.Lerp(.48f,1f,relevance);
        runEffort=Mathf.Lerp(runEffort,effort*free,Damp(effort*free>runEffort?16f:8f,dt));

        // Read actual heading changes even when the stride crosses sideways.
        // Lead the hips into a cut, then unwind as the feet catch up.
        float rate=yawStep/dt;
        // A receiving touch softens the torso turn. Let the inside arm
        // anticipate the cut from the requested heading while the foot is
        // still cushioning the ball. Keep the chest and foot clocks intact.
        float heading=rate+Mathf.Clamp(remaining*4f,-90f,90f);
        float lift=Mathf.Sign(heading)*Ease(72f,205f,Mathf.Abs(heading))*
            Ease(.6f,1.8f,move)*near*room;
        pivotLift=Mathf.Lerp(pivotLift,lift,Damp(Mathf.Abs(lift)>Mathf.Abs(pivotLift)?22f:12f,dt));
        pivotLift=Mathf.Clamp(pivotLift,-room,room);
        float turn=Mathf.Sign(rate)*Ease(43f,154f,Mathf.Abs(rate))*
            Mathf.Lerp(.85f,1f,Ease(3f,25f,Mathf.Abs(remaining)))*
            Ease(.24f,.94f,move)*relevance*free;
        turnLead=Mathf.Lerp(turnLead,turn,Damp(Mathf.Abs(turn)>Mathf.Abs(turnLead)?19f:10f,dt));
        turnWeight=turnLead*free;
        // The counterbalancing arm stays open into the first push-off.
        // Respond faster to a reversal and yield to an incoming ball action.
        bool opening=turnWeight*armTurn<0f || Mathf.Abs(turnWeight)>Mathf.Abs(armTurn);
        armTurn=Mathf.Lerp(armTurn,turnWeight,Damp(opening?24f:10f,dt));
        armTurn=Mathf.Clamp(armTurn,-free,free);
        // Keep the initial reach, then let the elbows fold once the body
        // has settled over the plant, even if the heading is still changing.
        float load=Mathf.Max(Mathf.Abs(turnWeight),carryCut);
        turnHold=Mathf.Lerp(turnHold,load,Damp(load>turnHold?5f:11f,dt));
        float swing=Mathf.Max(runEffort,.74f*closeStride)*Ease(1.5f,4.7f,move);
        strideSwing=swing*free*(1f-Mathf.Abs(turnLead));
        if(runEffort<.001f && Mathf.Abs(turnLead)<.001f) return;

        var face=head.rotation;
        var up=transform.InverseTransformDirection(chest.up);
        var right=transform.InverseTransformDirection(chest.right);
        float pitch=Mathf.Atan2(up.z,up.y)*Mathf.Rad2Deg;
        float yawNow=Mathf.Atan2(-right.z,right.x)*Mathf.Rad2Deg;
        float lean=runEffort*free*Mathf.Clamp(36f-pitch,0f,10f);
        if(pivotPushTick>0)
        {
            // Load the chest over the plant and rise into the sprint. Avoid
            // stacking a full lean on top of a bent or braking posture.
            float age=matchSampleTime-pivotPushTick/30f;
            float effortAtPush=Ease(-.10f,.14f,age)*Ease(1f,4.8f,thrust)*
                Ease(.35f,.86f,localTravel.z)*free;
            float drive=effortAtPush*(1f-Ease(.34f,.83f,age));
            lean+=drive*Mathf.Clamp(42f-pitch-lean,0f,7f);
            // Carry the arm exchange through the second step as the chest rises.
            pushArmDrive=effortAtPush*(1f-Ease(.47f,1.08f,age))*(1f-Ease(.1f,.5f,braking));
            if(pushArmDrive>.1f && !preparing) armPushTick=pivotPushTick;
        }
        float twist=turnWeight*23f-Mathf.Abs(turnWeight)*Mathf.Clamp(yawNow,-26f,26f);
        chest.rotation=Quaternion.AngleAxis(twist,transform.up)*
            Quaternion.AngleAxis(-5f*turnWeight,transform.forward)*
            Quaternion.AngleAxis(lean,transform.right)*chest.rotation;
        head.rotation=Quaternion.Slerp(head.rotation,face,.73f);
    }

    void SwingIntoRun(int i)
    {
        if(strideSwing<.001f && Mathf.Abs(turnWeight)<.001f && Mathf.Abs(armTurn)<.001f &&
            Mathf.Abs(pivotLift)<.001f && pushArmDrive<.001f) return;
        var arm=arms[i];
        float side=i*2-1;
        // Follow the leg targets on a short touch and the running cycle
        // on the chase. Fold the leading elbow, release it on the return.
        float cycle=-Mathf.Cos(2f*Mathf.PI*(phase-.035f));
        float back=side*Mathf.Lerp(cycle,shoulderSwing,.65f*carryFreedom);
        float pump=back*strideSwing;
        float outside=Mathf.Max(0f,-side*turnWeight);
        float inside=Mathf.Max(0f,side*turnWeight);
        // Reach from the shoulder first. Open the elbow as the hand nears
        // the end of its arc, leaving a soft bend at full extension.
        float reach=strideSwing*Ease(.0f,.88f,-back);
        float counter=Mathf.Max(0f,-side*armTurn);
        float follow=Mathf.Max(0f,counter-outside);
        // Replace the early lift with the existing balance pose as the
        // plant takes the load, without stacking two full arm extensions.
        float early=Mathf.Max(0f,side*pivotLift-inside);
        float reachWeight=1f-.72f*Ease(.35f,.85f,turnHold);
        float spread=side*(5f*strideSwing+(37f*outside+42f*inside+15f*counter+25f*follow)*reachWeight+61f*early);
        // Carry the leading hand forward and up while accelerating. The
        // trailing side opens laterally as the runner exits the pivot.
        float drive=reach*runEffort;
        float sweep=25f*pump-26f*reach-12f*drive-10f*strideSwing*runEffort-28f*outside+5f*inside-8f*early;
        arm.upper.localRotation*=Quaternion.Euler(sweep,0f,spread);
        float bend=Vector3.Angle(arm.lower.position-arm.upper.position,arm.end.position-arm.lower.position);
        float release=10f*pump-2f*strideSwing+25f*reach+7f*drive+(31f*outside+22f*inside+10f*follow)*reachWeight+16f*early;
        arm.lower.localRotation*=Quaternion.Euler(Mathf.Min(release,Mathf.Max(0f,bend-19f)),0f,0f);
        if(pushArmDrive>.001f)
        {
            // Drive through mid-swing quickly and soften the reversal as
            // the shoulder reaches the top of its arc with the opposite knee.
            float angle=2f*Mathf.PI*(phase+.033f);
            float swing=side*Mathf.Cos(angle);
            float front=.5f+.5f*swing*(1f+.18f*(1f-swing*swing));
            float arc=Mathf.Lerp(61f,-83f,front);
            // Let the forearm trail the shoulder. Sweep out past the hip
            // on the way back and tuck in again on the forward swing.
            float fold=.5f+.5f*side*Mathf.Cos(2f*Mathf.PI*phase);
            float flex=Mathf.Lerp(50f,113f,fold);
            float open=Mathf.Lerp(36f,14f,front)+12f*Mathf.Max(0f,side*Mathf.Sin(angle));
            // Let the elbow extend slightly as the shoulder opens so
            // the extra width doesn't shorten the backswing.
            float trailing=1f-Ease(.05f,.5f,front);
            open+=13f*trailing;
            flex-=7f*trailing;
            arm.upper.localRotation=Quaternion.Slerp(arm.upper.localRotation,
                Quaternion.Euler(arc,-6f*side,open*side),.82f*pushArmDrive);
            arm.lower.localRotation=Quaternion.Slerp(arm.lower.localRotation,
                Quaternion.Euler(-flex,-7f*side,-5f*side),.90f*pushArmDrive);
        }
    }

    bool SecondPush => dribbleTap.valid && dribbleTap.knockOn && recoveringTap.valid &&
        !recoveringTap.knockOn && recoveringTap.foot==dribbleTap.foot &&
        TapInterval>.05f && TapInterval<.18f;

    void LeanThroughPush(float drive)
    {
        if(!SecondPush || drive<=0f) return;
        float age=dribbleTap.Age(matchSampleTime);
        float push=Ease(-TapInterval,.03f,age)*(1f-Ease(.16f,.34f,age));
        var up=transform.InverseTransformDirection(chest.up);
        float pitch=Mathf.Atan2(up.z,up.y)*Mathf.Rad2Deg;
        float lean=drive*push*Mathf.Clamp(40f-pitch,0f,7f);
        chest.rotation=Quaternion.AngleAxis(lean,transform.right)*chest.rotation;
        neck.rotation=Quaternion.AngleAxis(-.74f*lean,transform.right)*neck.rotation;
    }

    // Join the two marks with one instep swing, then lengthen the other
    // leg's first airborne stride. Neither contact frame is adjustable.
    void ChaseSecondPush(int i,float dt)
    {
        if(!SecondPush || !FreeBalance || !ballAvailable || preparing || dt<=0f ||
            passWeight>.01f || shotWeight>.01f || !plants[i].hasSoleSample) return;
        float age=dribbleTap.Age(matchSampleTime);
        if(age<=-TapInterval+.002f || age>=.36f) return;
        ref var goal=ref legGoals[i];
        if(goal.contactLock>.1f) return;
        var hip=transform.InverseTransformPoint(legs[i].upper.position);
        float floor=-BootSoleHeight(goal.boot)/scale;
        var step=goal.ankle;
        if(i==dribbleTap.foot && age<-.006f)
        {
            var path=Vector3.Lerp(priorAnkle[i],NextInstep(i),dt/(dt-age));
            path.y=Mathf.Max(floor+.021f,path.y+.028f);
            step=Vector3.Lerp(step,path,.88f*dribbleTap.strength);
            var outside=Vector3.right*(2*i-1);
            var (offset,_)=BootBallShift(step,contactLocal,goal.boot,i,outside,(PitchBall.Radius+.012f)/scale);
            if(offset>.10f) return;
            step+=outside*offset;
        }
        else if(i!=dribbleTap.foot && age>.015f)
        {
            float stride=Ease(.015f,.16f,age)*(1f-Ease(.212f,.36f,age));
            float reach=FootRoom(step-hip,localTravel*.05f,ReachAtBend(34f));
            step+=localTravel*(.05f*reach*stride*filteredDrive*Ease(.006f,.065f,step.y-floor));
        }
        else return;
        if(StepClearance(i,hip,step,goal.boot)>0f) goal.ankle=step;
    }

    float DriveAfterTouch(bool reset,float dt)
    {
        // A knock-on leaves the runner without possession for several steps.
        // Keep the drive through the chase, even as the sprint capture blends in.
        if(reset || !FreeBalance || !ballAvailable || ApplyingCushion || headerIn>0f)
        {
            filteredDrive=0f;
            return 0f;
        }
        bool chasing=cue==MatchFeed.ContactKind.Touch || SprintTouchActive;
        float close=(chasing?1f:carry)*(1f-Ease(2.45f,3.8f,contactLocal.magnitude));
        float forward=Ease(.25f,.9f,localTravel.z)*Ease(.65f,1.55f,move);
        float effort=Ease(.6f,5.2f,Vector3.Dot(runAcceleration,transform.forward));
        float target=close*forward*Mathf.Lerp(.46f*sprintMix,1f,effort)*(1f-Ease(.1f,.5f,braking));
        float release=Mathf.Lerp(9f,1.8f,effort*forward*Ease(.2f,1f,contactLocal.z));
        filteredDrive=Mathf.Lerp(filteredDrive,target,Damp(target>filteredDrive?15f:release,dt));
        float drive=filteredDrive*(1f-Mathf.Max(passWeight,shotWeight));
        if(drive<.001f) return 0f;

        // Top up only the missing pitch. The gait and the cut already
        // contribute some lean. Counter-rotate the neck to keep sight of play.
        var up=transform.InverseTransformDirection(chest.up);
        float pitch=Mathf.Atan2(up.z,up.y)*Mathf.Rad2Deg;
        float lean=drive*Mathf.Clamp(32f-4f*sprintMix-pitch,0f,17f);
        var axis=transform.right;
        chest.rotation=Quaternion.AngleAxis(lean,axis)*chest.rotation;
        neck.rotation=Quaternion.AngleAxis(-.74f*lean,axis)*neck.rotation;
        return drive;
    }

    void DriveArm(int foot,float carryDrive)
    {
        if(carryDrive<.001f) return;
        float side=foot*2-1;
        float swing=-side*Mathf.Cos(2f*Mathf.PI*(phase-.068f));
        float tap=-side*Mathf.Cos(2f*Mathf.PI*(dribblePhase-.032f));
        swing=Mathf.Lerp(swing,tap,dribbleBalance);
        arms[foot].upper.localRotation*=Quaternion.Euler(13f*swing*carryDrive,0f,side*7f*carryDrive);
        arms[foot].lower.localRotation*=Quaternion.Euler((-9f+6f*swing)*carryDrive,0f,0f);
    }

    void LeanIntoCut()
    {
        if(carryCut<.001f) return;
        var face=head.rotation;
        var center=hips.localPosition;
        center.x+=.041f*carryBank;
        center.y-=.054f*carryCut*Ease(.76f,.87f,center.y);
        hips.localPosition=center;
        chest.localRotation*=Quaternion.Euler(7f*carryCut,9f*carryBank,-12f*carryBank);
        head.rotation=Quaternion.Slerp(face,transform.rotation*Quaternion.Euler(16f,gazeYaw+12f*carryBank,-6f*carryBank),.58f*carryCut);
    }

    void DribbleArm(int foot)
    {
        if(!FreeBalance || (dribbleBalance<=0 && dribbleTurn<=0 && carryCut<.001f)) return;
        float side=foot*2-1;
        float swing=-side*Mathf.Cos(2f*Mathf.PI*(dribblePhase-.032f));
        float weight=dribbleBalance*(1f-Mathf.Max(passWeight,shotWeight));
        var arm=arms[foot];
        var drive=Quaternion.Euler(6f+swing*37f,-side*7f,side*(12f+4f*swing));
        var bend=Quaternion.Euler(-78f+swing*15f,-side*9f,-side*5f);
        arm.upper.localRotation=Quaternion.Slerp(arm.upper.localRotation,drive,weight);
        arm.lower.localRotation=Quaternion.Slerp(arm.lower.localRotation,bend,weight);
        // The outside arm checks the turn. Soften it as the carrier slows
        // down and leave the near elbow free for the next running step.
        float outside=Mathf.Max(0f,-side*carryBank);
        float counter=outside*(.48f+.52f*Ease(.5f,3.2f,move));
        float opening=5f*dribbleTurn+6f*carryCut+28f*counter;
        arm.upper.localRotation*=Quaternion.Euler(-11f*counter,0f,side*opening);
        arm.lower.localRotation*=Quaternion.Euler(15f*counter,0f,0f);
    }

    // Consecutive marks on the same instep can hold the boot near the
    // ground between them. Give it a short arc with flat ends so neither
    // the height nor the velocity changes at the two scheduled touches.
    float BetweenTouchLift(int foot)
    {
        if(!dribbleTap.valid || dribbleTap.foot!=foot || dribbleTap.knockOn) return 0f;
        int previous=recoveringTap.valid && recoveringTap.foot==foot ? recoveringTap.tick : -1;
        if(SprintTouchActive && sprintFoot==foot && sprintEvent<dribbleTap.tick)
            previous=Mathf.Max(previous,sprintEvent);
        float span=(dribbleTap.tick-previous)/30f;
        float age=dribbleTap.Age(matchSampleTime);
        if(previous<0 || span<.06f || span>.25f || age<=-span || age>=0f) return 0f;
        float arc=Mathf.Sin(Mathf.PI*age/span);
        return arc*arc*Mathf.Min(.067f,.44f*span)*dribbleTap.strength;
    }

    // A pickup and the following taps can all fit inside one running
    // cycle. Recover from the actual impact, including the instant the
    // next preview replaces the old one.
    void SettleDribbleStep(int i,bool reset,float dt)
    {
        if(reset || dt<=.0001f || !plants[i].hasSoleSample || !FreeBalance ||
            !ballAvailable || shotWeight>.01f || (passWeight>.01f && !preparing) ||
            ApplyingCushion || headerIn>0f || bodyContactIn>0f || slideIn>0f ||
            tackleWeight>.01f || wallMember || contactLocal.sqrMagnitude>2.56f) return;
        float age=dribbleTap.Age(matchSampleTime);
        float previous=recoveringTap.valid ? recoveringTap.Age(matchSampleTime) : 1f;
        float pickup=sprintEvent>=0 ? matchSampleTime-sprintEvent/30f : 1f;
        bool carrying=cue==MatchFeed.ContactKind.DribbleTap || cue==MatchFeed.ContactKind.Touch;
        if(!carrying) return;
        // A trap can expire before the next tap is available. Keep the
        // receiving foot moving through that short change of ownership.
        bool exit=cue==MatchFeed.ContactKind.Touch && receiving && i==strikingSide &&
            !preparing && pickup>.10f && pickup<.28f && carry>.01f;
        bool tap=dribbleTap.valid && !dribbleTap.knockOn && age>=-.23f && age<=.145f;
        if(!tap && !exit) return;
        bool playing=tap && dribbleTap.foot==i;
        bool leaving=recoveringTap.valid && recoveringTap.foot==i && previous>=0f && previous<.14f;
        float since=age>=0f ? age : Mathf.Min(previous,pickup);
        float mix=1f-Ease(.19f,.32f,since);
        if(!tap) mix=Ease(.11f,.195f,pickup)*(1f-Ease(.202f,.28f,pickup));
        if(playing) mix*=Ease(.006f,.042f,Mathf.Abs(age));
        if(leaving) mix*=Ease(.005f,.031f,previous);
        if(SprintTouchActive && i==sprintFoot) mix*=Ease(.01f,.072f,Mathf.Abs(pickup));
        float release=leaving ? previous : playing && age>=0f ? age : 1f;
        ref var goal=ref legGoals[i];
        // When the next touch comes early, the moving instep can brush
        // the rolling ball before the timed mark. Slide it back to the
        // surface without changing the tap or the release itself.
        bool approaching=playing && age<-.008f && (!preparing || (IsFootPass(plannedKick) && plannedIn>.065f));
        if(((!tap && exit) || approaching) && !leaving &&
            (!SprintTouchActive || sprintFoot!=i || Mathf.Abs(pickup)>.012f) &&
            (goal.ankle-contactLocal).sqrMagnitude<.40f*.40f)
        {
            var away=Vector3.ProjectOnPlane(goal.ankle-contactLocal,Vector3.up).normalized;
            var (retreat,_)=BootBallShift(goal.ankle,contactLocal,goal.boot,i,away,PitchBall.Radius/scale);
            if(retreat>0f && retreat<.05f) goal.ankle+=away*retreat;
        }
        bool late=plannedIn>0f && plannedIn<.32f;
        bool planting=preparing && hasKickPlant && i==supportFoot && !playing && !leaving;
        if(late || preparing)
        {
            if(!IsFootPass(plannedKick)) return;
            if(planting) mix*=Ease(.060f,.12f,plannedIn);
            else
            {
                if(plannedIn<.036f || release>.08f) return;
                mix*=Ease(.036f,.085f,plannedIn);
            }
        }
        if(mix<=.001f) return;
        var hip=transform.InverseTransformPoint(legs[i].upper.position);
        var ankle=goal.ankle;
        var boot=goal.boot;
        // The support boot may be grazing the ball while the opposite
        // instep plays it. Only accept a correction that clears the ball.
        if(!planting && StepClearance(i,hip,ankle,boot)<=0f) return;
        float floor=-BootSoleHeight(boot)/scale;
        float flight=Ease(.005f,.055f,ankle.y-floor);
        var step=ankle-priorAnkle[i];

        if(planting)
        {
            // Complete the support step in stages when the final tap
            // overlaps the wind-up. The plant still lands before release.
            float bend=Mathf.Max(0f,priorBend[i]-dt*(490f+35f*move));
            ankle=hip+Vector3.ClampMagnitude(ankle-hip,ReachAtBend(bend));
        }
        else if(!tap)
        {
            // The ball is rolling across the body. Align the next step
            // with its lane before the ordinary carry pose takes over.
            float across=Ease(.09f,.27f,(i*2-1)*contactLocal.x);
            float close=1f-Ease(.56f,.82f,contactLocal.magnitude);
            var toward=contactLocal-ankle;
            toward.y=0f;
            ankle+=Vector3.ClampMagnitude(toward,.084f)*(across*close*flight);
            ankle.x=Mathf.Lerp(ankle.x,priorAnkle[i].x,.35f*across*close*flight);
        }
        else if(playing && age<0f && (leaving || (sprintFoot==i && pickup>=0f)) && !preparing)
        {
            ankle=GatherNextTouch(i,ankle,age,since,floor,dt,flight,leaving);
        }
        else if(!playing && !leaving && age<0f)
        {
            // Brake the other foot ahead of a sudden change in support.
            float land=Ease(.9f,3.6f,-step.y/dt)*Ease(3f,6f,step.magnitude/dt);
            ankle-=Vector3.ProjectOnPlane(step,Vector3.up)*(land*(1f-Damp(13f,dt)));
        }
        if(release<.111f) ankle=RecoverInstep(i,hip,ankle,floor,release,dt);
        ankle.y=Mathf.Max(ankle.y,floor);
        var result=Vector3.Lerp(goal.ankle,ankle,mix);
        if(StepClearance(i,hip,result,boot)>0f) goal.ankle=result;
    }

    // A boot leaving support has only part of a stride in which to reach
    // the ball. Ease the direction change before the final instep approach.
    void ExchangeSupport(int i,float dt)
    {
        // A slow same-foot cut needs the full inside-out swing.
        float load=Mathf.Max(markerLoad,Mathf.Max(exchangeLoad,touchLoad*Ease(2.15f,3.8f,move)));
        if((dribbleTap.valid && dribbleTap.knockOn && dribbleTap.foot==i) || load<.04f || dt<=.0001f || !plants[i].hasSoleSample || preparing ||
            passWeight>.01f || tackleWeight>.01f || contactLocal.sqrMagnitude>4f) return;
        ref var goal=ref legGoals[i];
        if(goal.contactLock>.1f) return;
        var hip=transform.InverseTransformPoint(legs[i].upper.position);
        var ankle=goal.ankle;
        float floor=-BootSoleHeight(goal.boot)/scale;
        float air=Ease(.002f,.044f,ankle.y-floor);
        float weight=load*air*StepClearance(i,hip,ankle,goal.boot);
        if(SprintTouchActive && sprintFoot==i)
        {
            float pickup=sprintTime-sprintDuration;
            // Keep the incoming instep outside the ball until its trap.
            if(pickup<-.02f && (ankle-contactLocal).sqrMagnitude<.16f)
            {
                var away=Vector3.ProjectOnPlane(ankle-contactLocal,Vector3.up).normalized;
                var (retreat,_)=BootBallShift(ankle,contactLocal,goal.boot,i,away,PitchBall.Radius/scale);
                if(retreat>0f && retreat<.04f)
                {
                    goal.ankle+=away*retreat;
                    return;
                }
            }
            weight*=Ease(.009f,.078f,Mathf.Abs(pickup));
        }
        if(recoveringTap.valid && recoveringTap.foot==i)
            weight*=Ease(.008f,.063f,Mathf.Abs(recoveringTap.Age(matchSampleTime)));
        float age=dribbleTap.Age(matchSampleTime);
        if(dribbleTap.valid && dribbleTap.foot==i)
        {
            weight*=Ease(.008f,.058f,Mathf.Abs(age));
            if(SprintTouchActive && sprintFoot==i)
                weight*=1f-Ease(.06f,.135f,sprintTime-sprintDuration);
        }
        if(weight<.001f) return;
        var step=ankle-priorAnkle[i];
        float turn=Ease(1.6f,5.4f,(step/dt-priorSwing[i]).magnitude);
        var continuation=priorAnkle[i]+Vector3.ClampMagnitude(priorSwing[i],3.8f)*(.45f*dt);
        var goalStep=Vector3.Lerp(ankle,continuation,turn*(1f-Damp(21f,dt)));
        if(dribbleTap.valid && !dribbleTap.knockOn && dribbleTap.foot==i && age<0f && age>-.16f)
        {
            var next=NextInstep(i);
            float advance=Ease(-.16f,-.066f,age)*dribbleTap.strength;
            // Start the newly unloaded boot forward before the last
            // approach frame, without lengthening a same-foot gather.
            float lead=exchangeLoad*.036f*Ease(-.16f,-.076f,age);
            var path=Vector3.Lerp(priorAnkle[i],next,(dt+lead)/(dt-age+lead));
            path.y=Mathf.Max(path.y,floor+BetweenTouchLift(i));
            goalStep=Vector3.Lerp(goalStep,path,.78f*advance);
        }
        goalStep.y=Mathf.Max(goalStep.y,floor+BetweenTouchLift(i));
        var result=Vector3.Lerp(ankle,goalStep,weight);
        if(StepClearance(i,hip,result,goal.boot)>0f) goal.ankle=result;
    }

    Vector3 NextInstep(int i)
    {
        int side=2*i-1;
        var lane=transform.InverseTransformDirection(dribbleTap.lane);
        float aim=Mathf.Clamp(Mathf.Atan2(lane.x,Mathf.Max(.16f,lane.z))*Mathf.Rad2Deg+side*12f,-64f,64f);
        var ball=transform.InverseTransformVector(dribbleTap.point-dribbleTap.root);
        return InstepAnkle(ball,lane,aim,DribblePitch,side);
    }

    Vector3 GatherNextTouch(int i,Vector3 ankle,float age,float since,float floor,float dt,float flight,bool leaving)
    {
        // Carry the foot across a cut instead of pulling it back to
        // the running pose in the middle of a same-foot exchange.
        var path=Vector3.Lerp(priorAnkle[i],NextInstep(i),dt/(dt-age));
        path.y=Mathf.Max(floor+BetweenTouchLift(i),ankle.y);
        float gather=Ease(.027f,.078f,-age)*Ease(.018f,.068f,since)*Ease(1.75f,2.4f,move);
        if(!leaving) gather*=Ease(.12f,.25f,(ankle-path).magnitude)*.65f;
        return Vector3.Lerp(ankle,path,flight*gather*dribbleTap.strength*.76f);
    }

    Vector3 RecoverInstep(int i,Vector3 hip,Vector3 ankle,float floor,float release,float dt)
    {
        float follow=1f-Ease(.024f,.111f,release);
        var ray=ankle-hip;
        float reach=ReachAtBend(Mathf.Min(150f,priorBend[i]+dt*(261f+move*16f)));
        float extend=Mathf.Clamp(reach-ray.magnitude,0f,.075f);
        ankle+=ray.normalized*(extend*follow);
        // Once the sole approaches the turf, let the shin reach
        // forward to stay above the grass.
        if(ankle.y<floor && ray.z>.12f)
        {
            float depth=Mathf.Sqrt(Mathf.Max(0f,reach*reach-ray.x*ray.x-(floor-hip.y)*(floor-hip.y)));
            ankle.z+=Mathf.Clamp(depth-ray.z,0f,.043f)*follow;
        }
        return ankle;
    }

    // On the outside of a cut the same instep can play two consecutive
    // touches. Unweight the ankle between them instead of towing the ball.
    void GatherDribble(int foot,ref Vector3 goal,ref float pitch)
    {
        if(!dribbleTap.gather || preparing || !FreeBalance || SprintTouchActive ||
            passWeight>.01f || shotWeight>.01f || !ballAvailable) return;
        float age=recoveringTap.Age(matchSampleTime);
        float span=TapInterval;
        if(age<=0f || age>=span) return;
        float t=age/span;
        float release=Mathf.Sin(t*Mathf.PI);
        release*=release;
        float pace=Ease(.25f,4.2f,move);
        float side=foot*2-1;
        if(foot==dribbleTap.foot)
        {
            Vector3 lane=transform.InverseTransformDirection(dribbleTap.lane);
            float draw=Mathf.Min(.19f,Mathf.Max(0f,Vector3.Dot(goal,lane)-.065f));
            var step=goal-lane*draw;
            step.x=side*Mathf.Max(.082f,side*step.x);
            step.y=Ankle+.034f+.062f*pace;
            goal=Vector3.Lerp(goal,step,release);
            pitch=Mathf.LerpAngle(pitch,9f+10f*pace,release);
        }
        else
        {
            // Keep the pivot outside the moving ankle during a change of side.
            goal.x=Mathf.Lerp(goal.x,side*Mathf.Max(.112f,side*goal.x),release);
        }
    }

    float DribbleHandoff()
    {
        bool kickAhead=plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0f;
        if(AtlasFootwork) return preparing || (kickAhead && plannedIn<.24f) ? 0f : 1f;
        if(kickAhead) return Ease(.010f,.083f,plannedIn);
        bool released=(IsFootPass(cue) || cue==MatchFeed.ContactKind.Shot) && cueAge>=0f && cueAge<.16f;
        return released ? 0f : 1f;
    }

    float DribbleTapBlend()
    {
        return Mathf.Max(dribbleTap.Weight(dribbleTap.Age(matchSampleTime)),
            recoveringTap.Weight(recoveringTap.Age(matchSampleTime)))*DribbleHandoff();
    }

    bool PlayingKnockOn()
    {
        return AtCue(dribbleTap) || AtCue(recoveringTap);

        bool AtCue(DribblePlan tap) => tap.valid && tap.knockOn &&
            Mathf.Abs(matchSampleTime-tap.cueTick/30f-cueAge-1f/30f)<.015f;
    }

    void PoseDribbleTap(int foot,bool possession,ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        float release=DribbleHandoff();
        if(release<.001f || (AtlasFootwork && SprintTouchActive)) return;
        // The last tap exits on its own foot while the next tap is preparing.
        // On the same foot, the new swing naturally takes over the old follow-through.
        PoseDribblePlan(recoveringTap,foot,possession,release,ref goal,ref footYaw,ref pitch);
        PoseDribblePlan(dribbleTap,foot,possession,release,ref goal,ref footYaw,ref pitch);
        if(dribbleTap.valid && ballAvailable && !AtlasFootwork && !keeper && !official && move>2.9f && localTravel.z>.30f &&
            !preparing && shotWeight<.01f && passWeight<.01f && tackleBrace<.01f && slideWeight<.01f &&
            tackleLossWeight<.01f && !ReactingToFoul && contactLocal.sqrMagnitude<2.25f)
            SupportDribble(foot,ref goal,ref pitch);
        DribbleStride(foot,ref goal,ref footYaw,ref pitch);
        GatherDribble(foot,ref goal,ref pitch);
    }

    void SupportDribble(int foot,ref Vector3 goal,ref float pitch)
    {
        // A timed tap can coincide with the other leg's forward swing.
        // Roll the support boot underneath the runner to keep the feet
        // apart. Protect either boot's own contact.
        float tapTime=0f, plant=0f, reserved=0f;
        void ReadStep(DribblePlan plan)
        {
            if(!plan.valid || plan.strength<=.01f) return;
            float t=plan.Age(matchSampleTime);
            if(t<-.145f || t>.115f) return;
            if(plan.foot==foot)
            {
                reserved=Mathf.Max(reserved,1f-Ease(.02f,.099f,Mathf.Abs(t)));
                return;
            }
            float load=plan.strength*Ease(-.145f,-.015f,t)*(1f-Ease(.021f,.115f,t));
            if(load<=plant) return;
            plant=load;
            tapTime=t;
        }
        ReadStep(dribbleTap);
        ReadStep(recoveringTap);
        if(SprintTouchActive && foot==sprintFoot)
            reserved=Mathf.Max(reserved,1f-Ease(.07f,.13f,Mathf.Abs(sprintTime-sprintDuration)));
        float weight=plant*(1f-reserved)*Ease(2.9f,4.85f,move)*Ease(.30f,.78f,localTravel.z);
        if(weight<=.001f) return;

        float behind=Mathf.Clamp(.12f+move*tapTime,-.28f,.47f);
        float sweep=Vector3.Dot(goal,localTravel)+behind;
        if(sweep<=0f) return;
        float roll=Ease(.09f,.47f,behind);
        var support=goal-localTravel*sweep;
        float side=foot*2-1;
        support.x=side*Mathf.Max(.095f,support.x*side);
        support.y=Ankle+.075f*roll;
        weight*=Ease(0f,.26f,sweep);
        goal=Vector3.Lerp(goal,support,weight);
        pitch=Mathf.Lerp(pitch,4f+32f*roll,weight);
    }

    void PoseDribblePlan(DribblePlan tap,int foot,bool possession,float release,
        ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        if(!tap.valid || tap.foot!=foot) return;
        float elapsed=tap.Age(matchSampleTime);
        // A confirmed tap can fall between ownership snapshots. Finish the
        // receiving step through that interval, even when its time rounds
        // just past zero, then yield if the opponent has won possession.
        if(!possession && (tap.knockOn ? elapsed<-.006f : AtlasFootwork || elapsed>.072f)) return;
        float weight=tap.Weight(elapsed)*release;
        if(!possession && !tap.knockOn) weight*=1f-Ease(.034f,.072f,elapsed);
        float plantStep=0f;
        if(!AtlasFootwork && preparing && plannedKick==MatchFeed.ContactKind.Shot &&
            hasKickPlant && foot==supportFoot && elapsed>0f)
        {
            // After playing the ball, lift this boot into its shot plant if
            // there is enough time for a separate step.
            float step=plannedIn+elapsed+Mathf.Max(-.031f,kickPlantLanding);
            if(step>=.055f)
            {
                float handoff=Ease(.005f,Mathf.Min(.123f,step),elapsed);
                weight=tap.Weight(elapsed)*(1f-handoff);
                plantStep=4f*handoff*(1f-handoff);
            }
        }
        if(SprintTouchActive)
        {
            // Complete the pickup first, then let a distinct dribble tap take
            // over as the foot leaves the initial touch.
            float fromReceive=matchSampleTime-sprintEvent/30f;
            float interval=(tap.tick-sprintEvent)/30f;
            float handover=foot==sprintFoot ? Ease(.008f,Mathf.Clamp(.71f*interval,.034f,.098f),fromReceive)
                : Ease(-.069f,.065f,fromReceive);
            // A second receive can already be queued while the runner
            // still owns a tap. Finish that contact, then transfer the
            // leg to the upcoming trap in time for the ball to arrive.
            if(tap.tick<sprintEvent && !tap.knockOn && !AtlasFootwork)
                weight*=1f-Ease(-.13f,-.025f,fromReceive);
            else
                weight*=tap.tick>sprintEvent ? handover : 0f;
        }
        Vector3 point=transform.InverseTransformPoint(tap.point);
        float range=elapsed<0f ? (tap.point-tap.root).magnitude/scale : point.magnitude;
        weight*=AtlasFootwork ? (point.sqrMagnitude<=1.21f?1f:0f) : 1f-Ease(.89f,1.44f,range);
        if(weight<.001f) return;
        var lane=transform.InverseTransformDirection(tap.lane);
        int side=foot*2-1;
        float opening=Mathf.Atan2(lane.x,Mathf.Max(.16f,lane.z))*Mathf.Rad2Deg+side*12f;
        float aim=Mathf.Clamp(opening,-64f,64f);
        Vector3 ankle=InstepAnkle(point,lane,aim,DribblePitch,side);
        var hip=transform.InverseTransformPoint(legs[foot].upper.position+tap.root-transform.position);
        ankle=FitKickReach(ankle,point,lane,aim,DribblePitch,side,hip,femur+tibia-.012f);
        Vector3 impact=transform.TransformPoint(ankle+Vector3.up*BootRock(DribblePitch));
        Vector3 follow=tap.lane*Mathf.Lerp(.068f,.104f,Ease(.8f,3.8f,move));
        float progress=Mathf.Clamp01(1f+elapsed/tap.lead);
        float turn=Ease(0f,.85f,progress);
        Vector3 posed;
        if(elapsed<0f)
        {
            // Pick up from the existing position and velocity even when this
            // boot has only just unloaded from its previous step.
            float left=1f-progress;
            float lift=Mathf.Sin(Mathf.PI*progress);
            posed=Vector3.Lerp(tap.start,impact,Ease(0f,1f,progress))+
                tap.velocity*(tap.lead*progress*left*left)-
                follow*(2f*tap.lead/DribbleThrough*progress*progress*left)+
                Vector3.up*(.044f*lift*lift);
        }
        else
        {
            float through=Mathf.Clamp01(elapsed/DribbleThrough);
            posed=impact+follow*(through*(2f-through))+Vector3.up*(.032f*Ease(0f,1f,through));
        }
        float angle=Mathf.LerpAngle(Mathf.DeltaAngle(yaw,tap.yaw),aim,turn);
        float bootPitch=Mathf.Lerp(tap.pitch,DribblePitch,turn);
        footYaw=Mathf.LerpAngle(footYaw,angle,weight);
        pitch=Mathf.Lerp(pitch,bootPitch,weight);
        var target=transform.InverseTransformPoint(posed)-Vector3.up*BootRock(pitch);
        goal=Vector3.Lerp(goal,target,weight);
        // A final touch can mask the entire backswing of a running pass.
        // Fold the heel only in the time left between the two contacts.
        if(preparing && passFoot==foot && !loftedPass && passDrive>0f && elapsed>0f)
        {
            float interval=elapsed+plannedIn;
            float fold=Ease(0f,.052f,elapsed)*Ease(0f,.066f,plannedIn)*
                (1f-Ease(.14f,.22f,interval))*passDrive*tap.strength;
            goal+=(Vector3.up*.067f-localTravel*.075f)*fold;
        }
        if(plantStep>0f)
        {
            goal.x+=side*.062f*plantStep;
            float floor=-AthleteAppearance.BootBottom(pitch)+.001f/scale-BootRock(pitch);
            goal.y=Mathf.Max(goal.y,floor+.072f*plantStep);
        }
        if(Mathf.Abs(elapsed)>.001f)
            goal=KeepKickBootClear(foot,goal,footYaw,pitch);
    }
}
