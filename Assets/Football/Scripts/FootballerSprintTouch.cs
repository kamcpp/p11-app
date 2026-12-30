using UnityEngine;

/// <summary>Approaches confirmed receptions from the boot's current world pose.</summary>
public sealed partial class FootballerVisual
{
    const float SprintReceptionPitch=-8f;
    const float SprintReceptionRelease=.19f;
    const float SprintTapTravel=.105f;
    const float SprintTapThrough=.10f;
    MatchFeed.TouchPreview sprintPreview;
    bool sprintControlPreview, sprintControl;
    float sprintPitch, sprintStretch;
    readonly Vector3[] sprintLastAnkles = new Vector3[2], sprintAnkles = new Vector3[2];
    readonly float[] sprintYaws = new float[2];
    Vector3 sprintStart, sprintTangent, sprintTarget, sprintLane;
    float sprintTime, sprintDuration, sprintStartYaw, sprintTargetYaw, sprintStartPitch, sprintStepSeconds;
    int sprintFoot=-1, sprintEvent=-1;
    Vector3 carryPlant;
    int carryPlantTick;
    float sprintPlantRun, sprintExchange;
    bool repeatedPush;
    float instepLift;
    Vector3 sprintPlantMark, supportStart, supportTangent;
    Quaternion sprintPlantFacing;

    void ReadSprintTouch(MatchFeed.TouchPreview preview,bool control)
    {
        if (keeper || official) return;
        sprintPreview=preview;
        sprintControlPreview=control;
        for(int i=0;i<2;i++)
        {
            sprintLastAnkles[i]=sprintAnkles[i];
            sprintAnkles[i]=legs[i].end.position;
            sprintYaws[i]=Mathf.Atan2(legs[i].end.forward.x,legs[i].end.forward.z)*Mathf.Rad2Deg;
        }
    }

    // The local feed can send several loose-ball Touch samples during one
    // running step. Keep the stance foot planted across those samples
    // and hand the next explicit dribble tap to the swinging leg.
    struct RunningExchange
    {
        public bool active, anchored, final;
        public int tick, foot, next;
        public Vector3 mark, strike, target;
        public Quaternion facing, boot;
    }
    RunningExchange exchangeRun;

    bool PlanRollingStep()
    {
        ref var run = ref exchangeRun;
        if (AtlasFootwork || !ballAvailable || !FreeBalance || preparing ||
            headerIn > 0f || bodyContactIn > 0f || slideIn > 0f || tackleWeight > .01f || ApplyingCushion ||
            shotWeight > .01f || passWeight > .01f || move < 5f || localTravel.z < .92f || contactLocal.y > .22f ||
            contactLocal.z < .52f || contactLocal.z > 1.18f || Mathf.Abs(contactLocal.x) > .27f)
        {
            run = default;
            return false;
        }
        var preview = sprintPreview;
        bool ahead = preview.AtTime(matchSampleTime) && preview.point.y < .20f &&
            Vector3.Dot(preview.playerVelocity.normalized,transform.forward) > .94f;
        if (!run.active)
        {
            if (!ahead || sprintFoot < 0 || !sprintControl || sprintExchange < .7f ||
                sprintEvent != carryPlantTick || preview.tick <= sprintEvent ||
                preview.tick - sprintEvent > 5 || matchSampleTime < sprintEvent/30f-.001f ||
                matchSampleTime > sprintEvent/30f+.054f) return false;
            runningPlants[0] = runningPlants[1] = default;
            run = default;
            run.active = true;
            run.tick = sprintEvent;
            run.foot = sprintFoot;
        }
        // Prefer a confirmed dribble impulse to a nearby loose-ball sample.
        if (!run.final && dribbleTap.valid && dribbleTap.tick > run.tick && !dribbleTap.knockOn &&
            dribbleTap.tick-run.tick <= 10)
        {
            var offset = transform.InverseTransformVector(dribbleTap.point-dribbleTap.root);
            if (dribbleTap.tick-run.tick < 6 || dribbleTap.foot == run.foot ||
                Mathf.Abs(offset.x) > .15f || offset.z < .40f)
            {
                run = default;
                return false;
            }
            run.next = dribbleTap.tick;
            run.target = dribbleTap.point-dribbleTap.root;
            run.final = true;
        }
        else if (!run.final && ahead && preview.tick-run.tick >= 6 && preview.tick-run.tick <= 10)
        {
            run.next = preview.tick;
            run.target = preview.point-preview.playerPosition;
        }
        if (matchSampleTime-run.tick/30f > .34f || (!ahead && run.next == 0))
        {
            run = default;
            return false;
        }
        return true;
    }

    void StartRollingStance(int tick,int foot)
    {
        float side = 2*foot-1;
        float front = Mathf.Min(.735f,.26f+move*.067f);
        exchangeRun = new RunningExchange {
            active = true, anchored = true, tick = tick, foot = foot,
            strike = legGoals[foot].ankle, boot = legGoals[foot].boot,
            facing = transform.rotation*Quaternion.Euler(0f,side*6f,0f),
            mark = transform.TransformPoint(new Vector3(side*.105f,0f,front))
        };
    }

    void PoseRollingStep()
    {
        ref var run = ref exchangeRun;
        float age = matchSampleTime - run.tick/30f;
        int stance = run.foot, swing = 1-stance;
        ref var support = ref legGoals[stance];
        if (!run.anchored) StartRollingStance(run.tick,stance);
        if (age <= .001f) return;
        float interval = run.next > 0 ? (run.next-run.tick)/30f : .26f;
        float t = Mathf.Clamp01(age/interval);
        float reach = Ease(.49f,1f,t)+1f-Ease(0f,.45f,t);
        var ordinary = hips.localPosition;
        var centre = ordinary;
        centre.z = Mathf.Lerp(.025f,.114f,reach);
        centre.y = Mathf.Lerp(.822f,.782f,reach);
        hips.localPosition = run.final ? Vector3.Lerp(centre,ordinary,Ease(.40f,.92f,t)) : centre;

        // Put the touching boot down in its own lane, roll around the
        // forefoot stud in world space, then fold the heel under the hip.
        var flat = Quaternion.Inverse(transform.rotation)*run.facing;
        var ankle = transform.InverseTransformPoint(run.mark);
        float back = -ankle.z;
        float roll = Ease(.10f,.58f,back);
        float lift = Ease(.44f,1.02f,back);
        var boot = flat*Quaternion.Euler(54f*roll,0f,0f);
        ankle.z = Mathf.Max(ankle.z,-.57f);
        ankle += flat*ForefootStud-boot*ForefootStud;
        ankle.y = .002f-BootSoleHeight(boot)/scale+.049f*lift;
        float land = Ease(0f,.060f,age);
        support.boot = Quaternion.Slerp(run.boot,boot,land);
        support.ankle = Vector3.Lerp(run.strike,ankle,land);
        support.ankle.y = Mathf.Max(support.ankle.y,.001f-BootSoleHeight(support.boot)/scale);

        int side = 2*swing-1;
        var offset = run.next > 0 ? transform.InverseTransformVector(run.target) : contactLocal;
        var lane = Vector3.ProjectOnPlane(offset,Vector3.up).normalized;
        float aim = Mathf.Atan2(lane.x,lane.z)*Mathf.Rad2Deg + side*12f;
        const float pitch = -5f;
        var hit = InstepAnkle(offset,lane,aim,pitch,side,.055f)+Vector3.up*BootRock(pitch);
        ref var moving = ref legGoals[swing];
        float open = Ease(.20f,run.final ? .945f : .985f,t);
        Vector3 finalAnkle = moving.ankle;
        Quaternion finalBoot = moving.boot;
        moving.boot = Quaternion.Slerp(Quaternion.Euler(54f,side*6f,0f),Quaternion.Euler(pitch,aim,0f),open);
        moving.ankle = Vector3.Lerp(new Vector3(.105f*side,.303f,-.46f),hit,open);
        moving.ankle.y += .105f*Mathf.Sin(t*Mathf.PI)*(run.final ? 1f-Ease(.5f,.95f,t) : 1f);
        float release = Ease(0f,.39f,t);
        moving.ankle.y = Mathf.Lerp(.208f,moving.ankle.y,release);
        moving.ankle.y = Mathf.Max(moving.ankle.y,.002f-BootSoleHeight(moving.boot)/scale);
        if (run.final)
        {
            float handoff = Ease(.78f,1f,t);
            moving.ankle = Vector3.Lerp(moving.ankle,finalAnkle,handoff);
            moving.boot = Quaternion.Slerp(moving.boot,finalBoot,handoff);
        }

        if (run.next == 0 || matchSampleTime < run.next/30f-.001f) return;
        if (run.final) run = default;
        else StartRollingStance(run.next,swing);
    }

    void PrepareSprintTouch(Vector3 velocity,float cadence,float dt,bool reset)
    {
        sprintStepSeconds=dt;
        if(dt<=0) return;
        if(reset) exchangeRun = default;
        if(reset || official || keeper)
        {
            sprintFoot=sprintEvent=-1;
            return;
        }

        if (PlanRollingStep())
        {
            if (sprintFoot >= 0)
            {
                sprintTime += dt;
                if (sprintTime-sprintDuration > .001f) sprintFoot = -1;
            }
            return;
        }
        bool continuing=false;
        if(sprintFoot>=0)
        {
            sprintTime+=dt;
            float age=sprintTime-sprintDuration;
            if(age>SprintReceptionRelease)
                sprintFoot=-1;
            else if(age<.020f || sprintPreview.tick==sprintEvent ||
                    (!sprintControl && (age<.064f || sprintPreview.tick-sprintEvent<6)))
                return;
            else continuing=true;
        }

        float remaining=sprintPreview.remaining;
        bool control=sprintControlPreview;
        // A knock-on preview can arrive before an already committed tap.
        // Let that contact finish, then start the next swing from its exit.
        if(!AtlasFootwork && !control && dribbleTap.valid && !dribbleTap.knockOn &&
            dribbleTap.strength>.25f && dribbleTap.tick+3<=sprintPreview.tick &&
            dribbleTap.Age(matchSampleTime)<=.001f) return;
        float limit=control?.405f:.23f;
        // Leave the running gait in charge until the final step. The feed can
        // see successive close-control touches before the first step has landed.
        if(!control && (remaining>.21f || (sprintEvent>=0 && sprintPreview.tick-sprintEvent<6)))
            return;
        float lead=control && AtlasFootwork ? .108f : Mathf.Max(.062f,.108f-dt);
        if(!ballAvailable || preparing || (strikeTime<(control?.12f:.19f) && !continuing) ||
            sprintPreview.tick<=sprintEvent || remaining<(continuing?.071f:lead) || sprintPreview.point.y>limit)
            return;
        var travel=sprintPreview.playerVelocity.normalized;
        if(control && sprintPreview.playerVelocity.sqrMagnitude<.49f) travel=transform.forward;
        if(!control && Vector3.Dot(velocity.normalized,travel)<.76f) return;

        var lane=sprintPreview.point-sprintPreview.playerPosition;
        lane.y=0;
        float distance=lane.magnitude;
        if(distance<(control?.11f:.39f) || distance>(control?1.30f:1.23f) ||
            (!control && Vector3.Dot(lane,travel)<.036f)) return;
        // Load the last step of a stretched trap, leaving the previous
        // stride free until the receiving boot needs to swing.
        float stretch=control?Ease(.88f,1.16f,distance/scale):0f;
        // A fast ground pickup belongs to the last swing. A long preview
        // must not tow the receiving boot forward through the entire stride.
        float groundRun=control && !AtlasFootwork ? Ease(4.4f,6.45f,move) : 0f;
        float approach=control && sprintPreview.point.y<.21f ?
            Mathf.Max(closeStride,SprintTouchRun*groundRun) : 0f;
        if(remaining>Mathf.Lerp(.39f,.21f,Mathf.Max(stretch,approach))) return;
        sprintLane=lane/distance;
        sprintStretch=stretch;

        int previousFoot=sprintFoot;
        var right=Vector3.Cross(Vector3.up,control?transform.forward:travel);
        float lateral=Vector3.Dot(right,lane);
        float toward=Mathf.Atan2(sprintLane.x,sprintLane.z)*Mathf.Rad2Deg;
        float expected=control?yaw:Mathf.Atan2(travel.x,travel.z)*Mathf.Rad2Deg;
        float bias=control?.095f:.13f;
        if(!continuing || !control || Mathf.Abs(lateral)>.23f)
        {
            if(Mathf.Abs(lateral)>bias) sprintFoot=lateral<0?0:1;
            else if(!control)
            {
                // For a centered ball, let the foot expected to bear weight at
                // contact keep its step and use the other boot for the touch.
                float atTouch=Mathf.Repeat(phase+cadence*remaining-.14f,1f);
                sprintFoot=atTouch<.25f || atTouch>=.75f ? 1 : 0;
            }
            else if(distance<.84f && sprintPreview.point.y<.18f &&
                Vector3.Dot(sprintLane,travel)>.9f && ChaseFoot(sprintPreview.tick,out int swing))
                sprintFoot=swing;
            else sprintFoot=(sprintAnkles[0]-sprintPreview.point).sqrMagnitude<
                (sprintAnkles[1]-sprintPreview.point).sqrMagnitude?0:1;
        }
        int side=sprintFoot*2-1;
        // Two rapid taps with the same instep share a support step.
        // Keep its mark fixed on the pitch while the runner passes over it.
        if(!continuing || sprintFoot!=previousFoot || sprintPreview.tick-carryPlantTick>=6)
        {
            carryPlantTick=sprintPreview.tick;
            carryPlant=sprintPreview.playerPosition+scale*(travel*.045f-right*(side*.105f));
            // The ball-playing boot is still on the turf. Land the opposite
            // foot sooner, so the two forward swings do not run in parallel.
            repeatedPush = !control && !sprintControl && continuing && previousFoot == sprintFoot &&
                sprintPreview.tick-sprintEvent <= 10 && remaining >= .105f;
            float pace = repeatedPush && !AtlasFootwork ? Ease(5f,6.65f,move)*closeStride : groundRun;
            sprintPlantRun=pace *
                Ease(.74f,.95f,Vector3.Dot(travel,sprintLane)) *
                (1f-Ease(.15f,.24f,sprintPreview.point.y));
            sprintExchange = sprintPlantRun * (repeatedPush || runningPlants[sprintFoot].planted ? 1f : 0f);
            if (sprintPlantRun > 0f)
            {
                int support = 1 - sprintFoot;
                supportStart = sprintAnkles[support];
                supportTangent = Vector3.ClampMagnitude((supportStart-sprintLastAnkles[support])/Mathf.Max(.008f,dt),14f);
                sprintPlantMark=carryPlant-travel*((.027f+(repeatedPush ? .010f : .066f)*sprintExchange)*move*scale);
                sprintPlantFacing=Quaternion.LookRotation(travel)*Quaternion.Euler(0f,-side*6f,0f);
            }
        }
        sprintControl=control;
        sprintPitch=control?Mathf.Lerp(SprintReceptionPitch,-14f,Ease(.16f,.39f,sprintPreview.point.y)):SprintReceptionPitch;
        float opening=control?Mathf.Lerp(31f,14f,Ease(38f,108f,Mathf.Abs(Mathf.DeltaAngle(expected,toward)))):24f;
        sprintTargetYaw=expected+Mathf.Clamp(Mathf.DeltaAngle(expected,toward),-63f,63f)+side*opening;
        Vector3 ball=transform.InverseTransformPoint(sprintPreview.point);
        var localLane=transform.InverseTransformDirection(sprintLane);
        Vector3 futureRoot=transform.InverseTransformPoint(sprintPreview.playerPosition);
        Vector3 hip=transform.InverseTransformPoint(legs[sprintFoot].upper.position)+futureRoot;
        float localYaw=Mathf.DeltaAngle(yaw,sprintTargetYaw);
        // The second push after a quick turn is a moving instep strike.
        // Seat the raised boot on the ball before planning the swing.
        // Shorter intervals share a stance, so the opposite foot may
        // still be airborne. Only lift for a full dribble step.
        int spacing = sprintPreview.tick-dribbleTap.tick;
        bool pushThrough = !control && !AtlasFootwork && dribbleTap.valid && !dribbleTap.knockOn &&
            dribbleTap.foot == sprintFoot && spacing >= 5 && spacing <= 7 && sprintPreview.point.y < .18f;
        instepLift = pushThrough ? .020f : 0f;
        var ankle=InstepAnkle(ball,localLane,localYaw,sprintPitch,side,instepLift);
        if(control)
            ankle=FitKickReach(ankle,ball,localLane,localYaw,sprintPitch,side,hip,Femur+Tibia-.018f);
        else if ((ankle-hip).sqrMagnitude > .79f*.79f)
        {
            float forwardYaw=Mathf.DeltaAngle(yaw,toward+side*7f);
            var toe=InstepAnkle(ball,localLane,forwardYaw,SprintReceptionPitch,side,.029f);
            if(ContactGap(hip,toe,ball,forwardYaw,SprintReceptionPitch,side) <
               ContactGap(hip,ankle,ball,localYaw,SprintReceptionPitch,side))
            {
                instepLift = 0f;
                ankle=toe;
                sprintTargetYaw=yaw+forwardYaw;
            }
        }
        sprintTarget=transform.TransformPoint(ankle+Vector3.up*BootRock(sprintPitch));
        sprintStart=sprintAnkles[sprintFoot];
        sprintStartYaw=sprintYaws[sprintFoot];
        sprintStartPitch=-Mathf.Asin(legs[sprintFoot].end.forward.y)*Mathf.Rad2Deg;
        // sprintStart was sampled before the root advanced. Include that
        // step in the approach rather than freezing the ankle for a frame.
        sprintDuration=remaining+dt;
        sprintTime=dt;
        sprintEvent=sprintPreview.tick;
        sprintTangent=Vector3.ClampMagnitude((sprintStart-sprintLastAnkles[sprintFoot])/Mathf.Max(.008f,dt),11f);
        if(sprintStart.y<.13f) sprintTangent.y=Mathf.Max(0,sprintTangent.y);
        // A planted boot waits at its mark instead of extrapolating a stance slide.
        if(sprintStart.y<.13f && sprintTangent.sqrMagnitude<4f) sprintTangent=Vector3.zero;
    }

    float SprintTouchHandoff()
    {
        if(sprintFoot<0) return 0f;
        if(preparing)
        {
            // Let the current touch finish before the next release takes the
            // leg. Both are timed by the feed even when their windows overlap.
            if(AtlasFootwork) return 0f;
            // A one-touch release can start loading before the receipt.
            // Carry the trap into that load and yield to the kick by launch.
            if(sprintControl)
            {
                float untilTouch=sprintDuration-sprintTime;
                return Ease(.006f,.075f,plannedIn)*(1f-Ease(0f,.075f,-untilTouch));
            }
            return Ease(.006f,.145f,plannedIn);
        }
        return shotWeight<=.001f && passWeight<=.001f ? 1f : 0f;
    }

    bool SprintTouchActive=>SprintTouchHandoff()>.001f;

    float SprintTouchRun => AtlasFootwork?0f:sprintMix*Ease(.68f,.95f,localTravel.z);

    float SprintGroundPickup => sprintControl ? sprintPlantRun*Ease(.14f,.22f,sprintDuration) : 0f;

    Vector3 SprintTouchHipOffset()
    {
        float handoff=SprintTouchHandoff();
        if (handoff<=.001f) return Vector3.zero;
        float age=sprintTime-sprintDuration;
        float load=Ease(-.16f,-.021f,age)*(1-Ease(.024f,.13f,age));
        if(!sprintControl) load*=Ease(0f,.074f,sprintTime);
        // Move over the supporting boot on a fast, straight touch. This
        // leaves room to bend the leading knee without changing the mark.
        float run=SprintTouchRun;
        float forward=(sprintControl ? .045f+.155f*sprintStretch : .083f)+.048f*run;
        float drop=(sprintControl ? .039f+.10f*sprintStretch : .065f)+.021f*run;
        // Let the hips travel over the planted boot, then yield to the
        // contact pose as the leg reaches the ball.
        float support=SprintGroundPickup*(1f-Ease(-.085f,-.020f,age));
        forward+=.020f*support;
        drop-=.016f*support;
        return (transform.InverseTransformDirection(sprintLane)*forward-Vector3.up*drop)*(load*handoff);
    }

    // Make room for a running trap by setting the other boot a little
    // earlier in the stride. The instep keeps its original contact point.
    void OpenReceivingStep(int foot)
    {
        if(!sprintControl || !SprintTouchActive || foot==sprintFoot || !FreeBalance ||
            preparing || headerIn>0f || ApplyingCushion || !ballAvailable ||
            AtDribbleContact(dribbleTap,foot) || AtDribbleContact(recoveringTap,foot)) return;
        float age=sprintTime-sprintDuration;
        float load=Ease(-.19f,-.05f,age)*(1f-Ease(.012f,.106f,age))*
            Ease(1.7f,3.3f,move)*(1f-Ease(.21f,.49f,contactLocal.y));
        if(load<.001f) return;
        ref var goal=ref legGoals[foot];
        if(goal.contactLock>.1f) return;
        var hip=transform.InverseTransformPoint(legs[foot].upper.position);
        float bunched=Ease(-.10f,.20f,goal.ankle.z);
        var shift=new Vector3((foot*2-1)*.012f,0f,-.044f)*(load*bunched);
        var step=goal.ankle+shift*FootRoom(goal.ankle-hip,shift,ReachAtBend(20f));
        if(StepClearance(foot,hip,step,goal.boot)>0f) goal.ankle=step;
    }

    // The receiving boot can leave the stride early to chase a fast ball.
    // Time the opposite foot from the shared support mark, even when two
    // touches with the same instep arrive in quick succession.
    void PlantSprintSupport()
    {
        if ((!sprintControl && !repeatedPush) || !SprintTouchActive || !FreeBalance || preparing ||
            !ballAvailable || ApplyingCushion || headerIn > 0f || slideIn > 0f ||
            tackleWeight > .01f || chaseWeight > .001f || sprintPlantRun <= 0f) return;
        int support = 1 - sprintFoot;
        if (AtDribbleContact(dribbleTap,support) || AtDribbleContact(recoveringTap,support)) return;
        float clock = sprintTime - sprintDuration + (sprintEvent - carryPlantTick) / 30f;
        float approach = clock + (repeatedPush ? .010f : .062f)*sprintExchange;
        float weight = sprintPlantRun * Ease(-.218f,-.060f,approach) * (1f - Ease(.077f,.153f,clock));
        if (repeatedPush)
            weight *= Ease(0f,.071f,sprintTime)*(1f-Ease(-.012f,.056f,clock));
        if (weight <= .001f) return;

        ref var goal = ref legGoals[support];
        Vector3 hip = transform.InverseTransformPoint(legs[support].upper.position);
        Vector3 mark = transform.InverseTransformPoint(sprintPlantMark);
        Quaternion flat = Quaternion.Inverse(transform.rotation) * sprintPlantFacing;
        float roll = Ease(.006f,.080f,approach);
        Quaternion boot = flat * Quaternion.Euler(roll * 56f,0f,0f);
        // Swing forward into the mark, roll over the toes, then release.
        float lead = Mathf.Max(0f,-.060f-approach);
        mark.z -= Mathf.Min(.66f,lead * lead * 102f);
        if (sprintExchange > 0f)
            mark.z = Mathf.Min(mark.z,repeatedPush ? .33f : .36f+.038f*Ease(0f,.05f,lead));
        mark += flat * ForefootStud - boot * ForefootStud;
        // Let the ankle follow the hip once the toes leave the turf.
        mark.z = Mathf.Max(mark.z,-.455f);
        mark.y = .002f - BootSoleHeight(boot)/scale;
        mark.y += .077f * Ease(0f,.125f,lead) + .050f * Ease(.081f,.140f,clock);
        Vector3 ankle = Vector3.Lerp(goal.ankle,mark,weight);
        boot = Quaternion.Slerp(goal.boot,boot,weight);
        // Match the incoming ankle velocity and brake to zero at the
        // support mark. A running trap already sets the horizontal path
        // early to separate the feet, so only soften its descent.
        float landing = sprintDuration - (repeatedPush ? .063f : .122f);
        if (sprintEvent == carryPlantTick && sprintExchange > 0f && landing > .075f && sprintTime < landing)
        {
            float t = sprintTime/landing;
            var target = transform.InverseTransformPoint(sprintPlantMark);
            target.y = .002f-BootSoleHeight(flat)/scale;
            var path = Vector3.Lerp(supportStart,transform.TransformPoint(target),t*t*(3f-2f*t))
                + supportTangent*(sprintTime*(1f-t)*(1f-t));
            var approachStep = transform.InverseTransformPoint(path);
            if (repeatedPush) ankle = Vector3.Lerp(ankle,approachStep,sprintExchange);
            else ankle.y = Mathf.Lerp(ankle.y,approachStep.y,.48f*sprintExchange);
        }
        ankle.y = Mathf.Max(ankle.y,.001f-BootSoleHeight(boot)/scale);
        if (StepClearance(support,hip,ankle,boot) < 1f || StepClearance(support,hip,goal.ankle,goal.boot) < 1f) return;
        goal.ankle = ankle;
        goal.boot = boot;
    }

    // Keep alternating ground contacts when a forward touch leaves the
    // ball ahead of the runner. A pickup can replace the swing target
    // mid-stride, but the outgoing studs still need to finish their roll.
    struct RunningPlant
    {
        public bool active, planted;
        public Vector3 mark;
        public Quaternion facing;
        public float load, delay;
    }
    readonly RunningPlant[] runningPlants = new RunningPlant[2];

    void CarryThroughStride(float cadence, bool reset)
    {
        if (exchangeRun.active)
        {
            PoseRollingStep();
            return;
        }
        if (!reset) ClearTurningStep();
        if (!reset) RollBetweenPushes();
        bool clear = !reset && FreeBalance && ballAvailable && !preparing &&
            !ApplyingCushion && headerIn <= 0f && slideIn <= 0f && tackleWeight < .01f &&
            shotWeight < .01f && passWeight < .01f && chaseWeight < .001f;
        bool pickup = SprintTouchActive;
        float until = sprintDuration - sprintTime;
        bool tap = dribbleTap.valid && dribbleTap.Age(matchSampleTime) < .080f;
        for (int i = 0; i < 2; i++)
        {
            ref var step = ref runningPlants[i];
            // Wrap just before the landing approach so the same step
            // stays active across phase zero.
            float p = Mathf.Repeat(phase + .5f*i + .25f,1f) - .25f;
            bool playing = pickup && sprintFoot == i;
            bool atBall = playing && until <= .03f && until >= -.075f;
            if (!clear || atBall || p < -.24f || p > .36f + step.delay || AtDribbleContact(dribbleTap,i) ||
                AtDribbleContact(recoveringTap,i))
            {
                step = default;
                continue;
            }

            ref var goal = ref legGoals[i];
            if (!step.active)
            {
                // Only enter on the loose-ball chase or after the receiving
                // leg has cleared the ball. Close taps plan their own support.
                bool clearing = playing && sprintControl && until < -.075f;
                bool chasing = !pickup || (!playing && !sprintControl && until < -.11f);
                bool pushing = pickup && !sprintControl && !playing && until < -.012f &&
                    priorAnkle[i].z <= .15f && plants[i].hasSoleSample &&
                    plants[i].lastToe.y-transform.position.y < .018f;
                if (cue != MatchFeed.ContactKind.Touch || p > .095f || tap ||
                    (!clearing && !chasing && !pushing)) continue;
                float run = Ease(3.9f,5.25f,move)*Ease(.78f,.95f,localTravel.z)*
                    Ease(.65f,.92f,closeStride)*(1f-Ease(1.55f,2.1f,contactLocal.magnitude))*
                    (1f-Ease(.15f,.38f,contactLocal.y));
                if (run <= .01f) continue;
                step.load = run;
                step.delay = Mathf.Max(0f,p+.047f) + (clearing ? .064f : 0f);
                step.active = true;
                if (pushing)
                {
                    // Carry the actual supporting toe through the push-off.
                    step.planted = true;
                    step.delay = p-.035f;
                    step.load = Ease(3.6f,4.4f,move);
                    step.facing = transform.rotation*Quaternion.Euler(0f,(2*i-1)*6f,0f);
                    step.mark = plants[i].lastToe-step.facing*ForefootStud*scale;
                }
            }

            // Advance the foot to a fixed pitch mark, then pivot on the toe.
            p -= step.delay;
            float stride = move / Mathf.Max(.5f,cadence);
            float front = Mathf.Min(.20f,stride*.063f);
            float side = 2*i - 1;
            Quaternion flat = Quaternion.Euler(0f,side*6f,0f);
            Vector3 ankle = new Vector3(.112f*side,0f,front-(p+.047f)*stride);
            // Stop horizontal travel before the sole settles. Anchor
            // the approach and the planted pose to the same turf mark.
            float leadToPlant = Mathf.Max(0f,-.047f-p);
            float brake = leadToPlant*Ease(0f,.08f,leadToPlant);
            ankle.z -= Mathf.Min(.88f,brake*brake*29f);
            if (leadToPlant > .045f)
                step.planted = false;
            else if (!step.planted)
            {
                step.planted = true;
                step.mark = transform.TransformPoint(ankle);
                step.facing = transform.rotation*flat;
            }
            else
            {
                ankle = transform.InverseTransformPoint(step.mark);
                flat = Quaternion.Inverse(transform.rotation)*step.facing;
            }
            float drive = Ease(.04f,.214f,p);
            Quaternion boot = flat*Quaternion.Euler(54f*drive,0f,0f);
            ankle += flat*ForefootStud-boot*ForefootStud;
            ankle.z = Mathf.Max(-.42f,ankle.z);
            ankle.y = .002f-BootSoleHeight(boot)/scale+.030f*Ease(.165f,.32f,p)+
                .074f*(1f-Ease(-.185f,-.044f,p));
            float weight = step.load*Ease(-.25f,-.101f,p)*(1f-Ease(.186f,.345f,p));
            if (playing && until >= 0f)
            {
                if (sprintControl && step.planted)
                {
                    // Start the pickup from the planted foot. Taper out
                    // before impact so the contact solver owns the finish.
                    // Let the heel rise while the toe still supports the
                    // runner. Begin the swing before the heel peaks.
                    float release = .030f + .004f*sprintExchange;
                    float t = Mathf.Clamp01((sprintTime-release)/Mathf.Max(.08f,sprintDuration-release));
                    float swing = t*t*(3f-2f*t);
                    Vector3 path = transform.InverseTransformPoint(Vector3.Lerp(step.mark,sprintTarget,swing));
                    ankle.x = path.x;
                    ankle.z = path.z;
                    ankle.y = .002f-BootSoleHeight(flat)/scale + .080f*Ease(0f,.45f,t);
                    float push = Ease(.007f,.072f,sprintTime)*(1f-Ease(.025f,.72f,t))*sprintExchange;
                    boot = flat*Quaternion.Euler(38f*push,0f,0f);
                    ankle += flat*ForefootStud-boot*ForefootStud;
                    ankle.y = Mathf.Max(ankle.y,.001f-BootSoleHeight(boot)/scale);
                    weight = step.load*(1f-Ease(.33f,.84f,t));
                }
                else weight *= Ease(.070f,.15f,until);
            }
            if (tap && dribbleTap.foot == i)
                weight *= Ease(.060f,.175f,-dribbleTap.Age(matchSampleTime));
            if (weight <= .001f) continue;
            var hip = transform.InverseTransformPoint(legs[i].upper.position);
            ankle = Vector3.Lerp(goal.ankle,ankle,weight);
            boot = Quaternion.Slerp(goal.boot,boot,weight);
            float floor = .001f-BootSoleHeight(boot)/scale;
            ankle.y = Mathf.Max(ankle.y,floor);
            // Keep the rise off the studs gradual until the other foot
            // has swung through. The heel still lifts around the toe.
            if (!playing && p > .14f)
            {
                float lift = .006f+.108f*Ease(.224f,.353f,p);
                ankle.y = Mathf.Lerp(ankle.y,Mathf.Min(ankle.y,floor+lift),step.load);
            }
            if (StepClearance(i,hip,ankle,boot) < 1f || StepClearance(i,hip,goal.ankle,goal.boot) < 1f) continue;
            goal.ankle = ankle;
            goal.boot = boot;
        }

        if (clear && pickup && sprintControl && sprintExchange > 0f)
            EaseReceivingInstep(until);
    }

    // Open the instep progressively before a ground pickup. Leave a
    // little knee flex for the final reach and keep the contact exact.
    void EaseReceivingInstep(float until)
    {
        if (until <= .001f || until >= .105f || sprintDuration <= .18f ||
            AtDribbleContact(dribbleTap,sprintFoot) || AtDribbleContact(recoveringTap,sprintFoot)) return;
        ref var goal = ref legGoals[sprintFoot];
        float reach = (1f-Ease(0f,.105f,until))*.85f*sprintExchange;
        var instep = Quaternion.Euler(sprintPitch,Mathf.DeltaAngle(yaw,sprintTargetYaw),0f);
        var boot = Quaternion.Slerp(goal.boot,instep,reach);
        var ankle = goal.ankle;
        ankle.y = Mathf.Lerp(ankle.y,transform.InverseTransformPoint(sprintTarget).y,reach*.65f);
        ankle.z -= .083f*reach*Ease(0f,.038f,until);
        ankle.y = Mathf.Max(ankle.y,.001f-BootSoleHeight(boot)/scale);
        var hip = transform.InverseTransformPoint(legs[sprintFoot].upper.position);
        if (StepClearance(sprintFoot,hip,ankle,boot) > 0f && StepClearance(sprintFoot,hip,goal.ankle,goal.boot) > 0f)
        {
            goal.ankle = ankle;
            goal.boot = boot;
        }
    }

    // On a turn the receiving boot can be left across the body while
    // the opposite instep comes through for a quick tap. Withdraw the
    // unloaded leg on its own side instead of dragging it under the ball.
    void ClearTurningStep()
    {
        if (!SprintTouchActive || !FreeBalance || preparing || !ballAvailable ||
            AtlasFootwork || slideIn > 0f || headerIn > 0f || ApplyingCushion ||
            tackleWeight > .01f || !dribbleTap.valid || dribbleTap.knockOn) return;
        float age = dribbleTap.Age(matchSampleTime);
        if (age < -.09f || age > .35f) return;
        int tap = dribbleTap.foot;
        int other = 1-tap;
        bool receiving = sprintFoot == other && dribbleTap.tick > sprintEvent &&
            dribbleTap.tick-sprintEvent <= 4 && sprintTime > sprintDuration;
        bool leaving = sprintFoot == tap && sprintEvent > dribbleTap.tick &&
            sprintEvent-dribbleTap.tick <= 7 && age > 0f;
        if (!receiving && !leaving) return;
        ref var free = ref legGoals[other];
        var hip = transform.InverseTransformPoint(legs[other].upper.position);
        float side = 2*other-1;
        float weight = Ease(-.105f,-.020f,age)*(1f-Ease(.025f,.126f,age));
        var ankle = free.ankle;
        ankle.x = Mathf.Lerp(ankle.x,side*Mathf.Max(.112f,ankle.x*side),weight);
        float crossed = Ease(-.11f,.05f,-free.ankle.x*side);
        ankle.z -= .062f*weight*crossed;
        ankle.y += .010f*weight*crossed;
        if (StepClearance(other,hip,ankle,free.boot) > 0f)
            free.ankle = ankle;
        if (!leaving) return;
        ref var playing = ref legGoals[tap];
        float exit = sprintTime-sprintDuration;
        float lift = .36f*Ease(0f,.062f,age)*(1f-Ease(-.115f,-.067f,exit)) +
            Ease(0f,.043f,exit)*(1f-Ease(.074f,.124f,exit));
        // The carried instep has already risen into the strike.
        if (exit > .001f || exit < -.07f)
            playing.ankle.y += (.033f-(exit > 0f ? instepLift : 0f))*lift;
    }

    // A second knock-on with the same boot needs its own push-off.
    // Roll from the last visible forefoot, then catch the moving ball.
    void RollBetweenPushes()
    {
        if (!repeatedPush || sprintControl || sprintExchange <= 0f || !SprintTouchActive ||
            !FreeBalance || preparing || !ballAvailable || ApplyingCushion || headerIn > 0f ||
            slideIn > 0f || tackleWeight > .01f || chaseWeight > .001f) return;
        float remaining = sprintDuration - sprintTime;
        ref var goal = ref legGoals[sprintFoot];
        var hip = transform.InverseTransformPoint(legs[sprintFoot].upper.position);
        if (remaining < 0f)
        {
            // Keep the boot travelling between close touches instead of
            // retracting it for a second backswing.
            if (remaining <= -.075f || !dribbleTap.valid || dribbleTap.foot != sprintFoot ||
                dribbleTap.Age(matchSampleTime) >= 0f) return;
            float retract = priorAnkle[sprintFoot].z - goal.ankle.z - 1.4f*sprintStepSeconds;
            Vector3 step = goal.ankle + Vector3.forward*(sprintExchange*Mathf.Clamp(retract,0f,.066f));
            if (StepClearance(sprintFoot,hip,step,goal.boot) >= .9f &&
                StepClearance(sprintFoot,hip,goal.ankle,goal.boot) >= .9f) goal.ankle = step;
            return;
        }
        if (remaining <= .035f || AtDribbleContact(dribbleTap,sprintFoot)) return;
        // Release a little earlier and keep the toe pointed through
        // mid-swing so the boot flows into the next touch.
        const float release = .033f;
        float t = Mathf.Clamp01((sprintTime-release)/Mathf.Max(.08f,sprintDuration-release));
        float weight = sprintExchange * Ease(.035f,.076f,remaining);
        var flat = Quaternion.Euler(0f,Mathf.DeltaAngle(yaw,sprintStartYaw),0f);
        float roll = Ease(.014f,.073f,sprintTime)*(1f-Ease(.31f,.95f,t));
        var boot = flat * Quaternion.Euler(roll*31f,0f,0f);
        var ankle = transform.InverseTransformPoint(Vector3.Lerp(sprintStart,sprintTarget,t*t*(3f-2f*t)));
        ankle += flat*ForefootStud - boot*ForefootStud;
        ankle.y = .002f-BootSoleHeight(boot)/scale+.031f*Mathf.Sin(Mathf.PI*t);
        ankle = Vector3.Lerp(goal.ankle,ankle,weight);
        boot = Quaternion.Slerp(goal.boot,boot,weight);
        if (StepClearance(sprintFoot,hip,ankle,boot) < 1f || StepClearance(sprintFoot,hip,goal.ankle,goal.boot) < 1f) return;
        goal.ankle = ankle;
        goal.boot = boot;
    }

    void RecoverTrailingHeel(int foot,float dt)
    {
        if(foot==sprintFoot || !SprintTouchActive || !FreeBalance || preparing || dt<=0f) return;
        ref var goal=ref legGoals[foot];
        if(goal.contactLock>.01f || goal.ankle.z>=-.14f || SprintTouchRun<=0f) return;
        // Fold the unloaded leg as the other boot reaches for the ball.
        // Use the swing itself as the clock. Consecutive touches may reset
        // the contact time while the same heel is still rising.
        float flight=Ease(.005f,.065f,goal.ankle.y+BootSoleHeight(goal.boot)/scale);
        float fold=SprintTouchRun*flight*Ease(.14f,.46f,-goal.ankle.z);
        goal.ankle.z+=.105f*fold;
        float lift=Mathf.Clamp(.41f-goal.ankle.y,0f,.16f)*fold;
        float rise=Mathf.Max(0f,priorAnkle[foot].y+4.6f*dt-goal.ankle.y);
        goal.ankle.y+=Mathf.Min(lift,rise);
    }

    void PoseSprintTouch(int foot,ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        float handoff=SprintTouchHandoff();
        if(handoff<=.001f) return;
        float age=sprintTime-sprintDuration;
        if(foot!=sprintFoot)
        {
            // Land under the body before the other instep plays the ball.
            // Do not pull back a foot with a separate touch of its own.
            float planting=0f;
            if(closeStride>.001f && !preparing && !AtDribbleContact(dribbleTap,foot) &&
                !AtDribbleContact(recoveringTap,foot) && FreeBalance)
            {
                float clock=age+(sprintEvent-carryPlantTick)/30f;
                planting=closeStride*Ease(-.18f,-.044f,clock)*(1f-Ease(.024f,.107f,clock));
                var mark=transform.InverseTransformPoint(carryPlant);
                // Ease into the fixed mark with zero forward speed at
                // touchdown. A hard reach limit makes the shin snap back.
                float lead=Mathf.Max(0f,-clock);
                float approach=Mathf.Min(.29f,lead*lead*move*14f);
                mark.z=Mathf.Clamp(mark.z-approach,-.26f,.25f);
                mark.y=Ankle+.075f*Ease(0f,.105f,lead)+.10f*Ease(.021f,.088f,clock);
                goal=Vector3.Lerp(goal,mark,planting);
                pitch=Mathf.Lerp(pitch,42f*Ease(.017f,.098f,clock),planting);
            }
            // A sprint trap can move the next support target in front of a
            // boot which is still behind the hip. Limit that correction to
            // the speed of an ordinary running swing, including the exit.
            float limit=Mathf.Lerp(sprintControl?9.6f+4.7f*planting:14.3f,sprintControl?18f:26f,
                Ease(.12f,SprintReceptionRelease,age))*sprintStepSeconds;
            Vector3 posed=transform.TransformPoint(goal+Vector3.up*BootRock(pitch));
            Vector3 step=posed-sprintAnkles[foot];
            Vector3 support=transform.InverseTransformPoint(sprintAnkles[foot]+Vector3.ClampMagnitude(step,limit))
                -Vector3.up*BootRock(pitch);
            support.y=Mathf.Max(support.y,Ankle);
            if(sprintControl && contactLocal.y<.50f)
                support=KeepKickBootClear(foot,support,footYaw,pitch);
            goal=Vector3.Lerp(goal,support,handoff);
            return;
        }
        Vector3 position;
        float hold,angle;
        Vector3 tapThrough=sprintControl?Vector3.zero:sprintLane*SprintTapTravel;
        if(age<=0)
        {
            float t=Mathf.Clamp01(sprintTime/sprintDuration);
            float blend=t*t*(3f-2f*t);
            float lift=Mathf.Sin(Mathf.PI*t);
            // Flatten the mid-swing arc of a ground pickup. Preserve both
            // the departure from the last stride and the final instep angle.
            float swing=SprintGroundPickup*
                Ease(.038f,.091f,sprintTime)*Ease(.032f,.086f,-age);
            float height=sprintControl ? Mathf.Lerp(.081f,.021f,swing) : .028f;
            position=Vector3.Lerp(sprintStart,sprintTarget,blend)+
                sprintTangent*(sprintDuration*t*(1f-t)*(1f-t))+
                Vector3.up*(height*lift*lift);
            // Lift into the strike as the supporting foot lands, without
            // raising the entire swing or shifting the ball contact.
            position.y -= instepLift*scale*blend*Ease(0f,.060f,-age);
            // Roll forward from the last plant instead of dragging the
            // ankle behind the runner before the receiving swing starts.
            float push=SprintGroundPickup*(1f-Ease(.13f,.21f,sprintStart.y/scale));
            position+=transform.forward*(push*.095f*scale*Ease(0f,.125f,t)*(1f-Ease(.125f,.45f,t)));
            // A running knock-on carries forward through contact. Match the
            // follow-through velocity on arrival at the same contact mark.
            position-=tapThrough*(2f*sprintDuration/SprintTapThrough)*t*t*(1f-t);
            // On a long approach keep the knee folded through mid-swing.
            // The offset and its derivative vanish at both contact marks.
            float delay=.64f*closeStride*Ease(.12f,.25f,sprintDuration)*lift*lift;
            float reach=Vector3.Dot(position-transform.position,transform.forward);
            position-=transform.forward*(delay*Mathf.Clamp(reach-.21f,0f,.35f));
            angle=Mathf.LerpAngle(sprintStartYaw,sprintTargetYaw,blend);
            hold=1f;
        }
        else
        {
            float t=Ease(0,.112f,age);
            angle=sprintTargetYaw;
            if(sprintControl)
            {
                // At speed the next support is this same boot. Let the
                // heel descend straight out of the touch instead of
                // asking it to hop a second time as the ball moves away.
                float rebound=Mathf.Lerp(.045f,.006f,sprintPlantRun);
                position=sprintTarget-sprintLane*(.10f*t)+Vector3.up*(rebound*Mathf.Sin(Mathf.PI*t));
                // Release the extended leg sooner at full pace, after impact.
                float recover=SprintTouchRun;
                hold=1f-Ease(.050f-.026f*recover,SprintReceptionRelease-.036f*recover,age);
            }
            else
            {
                float through=Mathf.Clamp01(age/SprintTapThrough);
                position=sprintTarget+tapThrough*(through*(2f-through))+Vector3.up*(.026f*t);
                hold=1f-Ease(.032f,SprintReceptionRelease,age);
            }
        }
        hold*=handoff;
        float aim=Mathf.DeltaAngle(yaw,angle);
        float contactPitch=sprintPitch;
        if(age<0f && (!sprintControl || closeStride>.001f))
        {
            float start=Mathf.Lerp(sprintPitch,sprintStartPitch,sprintControl?closeStride:1f);
            contactPitch=Mathf.Lerp(start,sprintPitch,Ease(0f,.82f,sprintTime/sprintDuration));
        }
        float toePitch=Mathf.Lerp(pitch,contactPitch,hold);
        Vector3 ankle=transform.InverseTransformPoint(position)-Vector3.up*BootRock(toePitch);
        if(!sprintControl && Mathf.Abs(age)>.001f && contactLocal.y<.25f)
            ankle=ClearSprintTouch(foot,ankle,aim,toePitch);
        goal=Vector3.Lerp(goal,ankle,hold);
        goal.y=Mathf.Max(goal.y,Ankle);
        pitch=toePitch;
        footYaw=Mathf.LerpAngle(footYaw,aim,hold);
        if(sprintControl && Mathf.Abs(age)>.001f && contactLocal.y<.50f)
            goal=KeepKickBootClear(foot,goal,footYaw,pitch);
    }

    Vector3 ClearSprintTouch(int foot,Vector3 ankle,float yaw,float pitch)
    {
        var posed=ankle+Vector3.up*BootRock(pitch);
        var fromBall=posed-contactLocal;
        if(fromBall.sqrMagnitude>.37f*.37f) return ankle;
        var direction=Vector3.ProjectOnPlane(fromBall,Vector3.up).normalized;
        if (direction.sqrMagnitude<.01f) direction=-transform.InverseTransformDirection(sprintLane);
        var rotation=Quaternion.Euler(pitch,yaw,0);
        float radius=.11f/scale;
        float retreat=0, lift=0;
        bool overlap=false;
        foreach(var vertex in bootContactSamples[foot])
        {
            Vector3 point=fromBall+rotation*vertex;
            overlap|=point.sqrMagnitude < radius*radius;
            float along=Vector3.Dot(point,direction);
            float cross=radius*radius-(point.sqrMagnitude-along*along);
            if(cross>0) retreat=Mathf.Max(retreat,Mathf.Sqrt(cross)-along);
            float vertical=radius*radius-(point.x*point.x+point.z*point.z);
            if(vertical>0) lift=Mathf.Max(lift,Mathf.Sqrt(vertical)-point.y);
        }
        if(!overlap) return ankle;
        return retreat<lift*.90f?ankle+direction*Mathf.Min(.13f,retreat)
                                  :ankle+Vector3.up*Mathf.Min(.13f,lift);
    }
}
