using UnityEngine;

public sealed partial class FootballerVisual
{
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
}
