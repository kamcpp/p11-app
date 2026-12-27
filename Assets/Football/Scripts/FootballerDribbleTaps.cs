using UnityEngine;

public sealed partial class FootballerVisual
{
    struct DribblePlan
    {
        public bool valid, knockOn, exchange, gather;
        public int tick, foot;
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
    }

    void ReadDribbleTap(MatchFeed.TouchPreview preview,float time,bool knockOn)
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
        bool exchange=repeat && speed>2.65f && Vector3.Dot(lane,preview.playerVelocity)>.80f*speed &&
            Mathf.Abs(lateral)<.15f && Vector3.Dot(last.lane,lane)>.74f;
        if(exchange) foot=1-last.foot;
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
        var boot=legs[foot].end;
        Vector3 start=boot.position;
        Vector3 velocity=Vector3.ClampMagnitude((start-sprintLastAnkles[foot])/Mathf.Max(.009f,sprintStepSeconds),8f);
        if(start.y<.13f) velocity.y=Mathf.Max(0,velocity.y);
        // Give a late sample less influence when the boot cannot reach the
        // new mark within a normal step.
        float travel=foot==0?leftTravel:rightTravel;
        if(AtlasFootwork) limit=Mathf.Max(.08f,lead*5.2f);
        float strength=exchange ? 1f : 1f-Ease(limit,limit+.20f,travel);
        // A preview can arrive while the receiving boot is still extended.
        // Give that cue another chance from the next usable stance while
        // its original plan has no visible influence to interrupt.
        if(retry && strength<=dribbleTap.strength) return;
        if(!retry && !AtlasFootwork && previousAge<.151f) recoveringTap=dribbleTap;
        dribbleTap=new DribblePlan {
            exchange=exchange, gather=repeat && foot==last.foot,
            valid=true, knockOn=knockOn, tick=preview.tick, foot=foot, point=preview.point, root=preview.playerPosition,
            start=start, velocity=velocity, lane=lane, lead=lead, strength=strength,
            yaw=Mathf.Atan2(boot.forward.x,boot.forward.z)*Mathf.Rad2Deg,
            pitch=-Mathf.Asin(boot.forward.y)*Mathf.Rad2Deg
        };
    }

    // Repeated taps down the center form one continuous running cycle.
    // Time the leg exchange from the two actual ball marks, so the support
    // phase, heel recovery and arm swing all agree at different frame rates.
    float dribbleRun, dribblePhase, dribbleTurn, carryCut, carryBank;

    float TapInterval => (dribbleTap.tick-recoveringTap.tick)/30f;

    void UpdateDribbleRun(bool possession,bool reset,float dt)
    {
        if(reset) dribbleRun=dribbleTurn=carryCut=carryBank=0f;
        if(!dribbleTap.valid || keeper || official || AtlasFootwork) return;
        float age=dribbleTap.Age(matchSampleTime);
        bool free=possession && FreeBalance && !preparing && !SprintTouchActive &&
            passWeight<.01f && shotWeight<.01f && headerIn<=0f && bodyContactIn<=0f;
        float target=free && dribbleTap.exchange && age<.015f ?
            Ease(2.1f,3.8f,move)*Ease(.56f,.90f,localTravel.z) : 0f;
        dribbleRun=Mathf.MoveTowards(dribbleRun,target,dt*(target>dribbleRun?7f:9f));
        dribbleTurn=Mathf.MoveTowards(dribbleTurn,free && dribbleTap.gather && age<.015f?1f:0f,dt*8f);
        // Open the arms and lower the shoulder into a change of direction.
        // Follow the turn across touches, independent of which boot is next.
        bool close=free && dribbleTap.valid && !dribbleTap.knockOn && age<.06f;
        float wide=Ease(.11f,.43f,Mathf.Abs(contactLocal.x));
        float bend=Mathf.Max(wide,Ease(55f,190f,Mathf.Abs(steeringSpeed)));
        float cut=close ? bend*(1f-Ease(.12f,.58f,shield)) : 0f;
        carryCut=Mathf.Lerp(carryCut,cut,Damp(cut>carryCut?16f:10f,dt));
        carryBank=Mathf.Lerp(carryBank,Mathf.Clamp(contactLocal.x*1.6f+.52f*cornering,-1f,1f)*cut,Damp(14f,dt));
        if(dribbleRun<=0f) return;
        if(dribbleTap.exchange)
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
        float weight=dribbleRun*Ease(0f,.115f,p)*(1f-Ease(.81f,1f,p));
        weight*=1f-Ease(0f,.05f,dribbleTap.Age(matchSampleTime));
        if(weight<.001f) return;
        float effort=Ease(2.5f,6.65f,move);
        float cycleLength=Mathf.Clamp(move,2.4f,6.4f)*2f*TapInterval;
        float front=Mathf.Lerp(.29f,.42f,effort);
        float back=Mathf.Lerp(.31f,.57f,effort);
        float rear=Mathf.Max(-back,front-cycleLength*.5f);
        float z=p<=.5f ? Mathf.Max(rear,front-cycleLength*p) : Mathf.Lerp(rear,front,Ease(.52f,.99f,p));
        float roll=Ease(.25f,.54f,p);
        float fold=Ease(.39f,.66f,p)*(1f-Ease(.66f,.95f,p));
        float angle=Mathf.Lerp(0f,60f+13f*effort,roll);
        angle=Mathf.Lerp(angle,-7f,Ease(.61f,.93f,p));
        float lift=fold*Mathf.Lerp(.125f,.285f,effort)+.046f*Ease(.76f,.88f,p);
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
        if(!FreeBalance || (dribbleRun<=0 && dribbleTurn<=0 && carryCut<.001f)) return;
        float cycle=dribblePhase*2f*Mathf.PI;
        float side=Mathf.Cos(cycle-.26f);
        float weight=dribbleRun*(1f-Mathf.Max(passWeight,shotWeight));
        Quaternion face=head.rotation;
        if(dribbleTurn>0)
        {
            float turn=dribbleTurn*(1f-dribbleRun)*(1f-Mathf.Max(passWeight,shotWeight));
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

    void LeanIntoCut()
    {
        if(carryCut<.001f) return;
        var face=head.rotation;
        var center=hips.localPosition;
        center.x+=.028f*carryBank;
        center.y-=.036f*carryCut*Ease(.76f,.87f,center.y);
        hips.localPosition=center;
        chest.localRotation*=Quaternion.Euler(7f*carryCut,9f*carryBank,-12f*carryBank);
        head.rotation=Quaternion.Slerp(face,transform.rotation*Quaternion.Euler(16f,gazeYaw+12f*carryBank,-6f*carryBank),.58f*carryCut);
    }

    void DribbleArm(int foot)
    {
        if(!FreeBalance || (dribbleRun<=0 && dribbleTurn<=0 && carryCut<.001f)) return;
        float side=foot*2-1;
        float swing=-side*Mathf.Cos(2f*Mathf.PI*(dribblePhase-.032f));
        float weight=dribbleRun*(1f-Mathf.Max(passWeight,shotWeight));
        var arm=arms[foot];
        var drive=Quaternion.Euler(6f+swing*37f,-side*7f,side*(15f+5f*swing));
        var bend=Quaternion.Euler(-78f+swing*15f,-side*9f,-side*5f);
        arm.upper.localRotation=Quaternion.Slerp(arm.upper.localRotation,drive,weight);
        arm.lower.localRotation=Quaternion.Slerp(arm.lower.localRotation,bend,weight);
        // The outside arm checks the turn. Soften it as the carrier slows
        // down and leave the near elbow free for the next running step.
        float outside=Mathf.Max(0f,-side*carryBank);
        float counter=outside*(.48f+.52f*Ease(.5f,3.2f,move));
        float opening=7f*dribbleTurn+8f*carryCut+26f*counter;
        arm.upper.localRotation*=Quaternion.Euler(-11f*counter,0f,side*opening);
        arm.lower.localRotation*=Quaternion.Euler(15f*counter,0f,0f);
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
            Mathf.Abs(tap.Age(matchSampleTime)-cueAge-1f/30f)<.015f;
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
            float handover=foot==sprintFoot ? Ease(.024f,.098f,fromReceive)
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
