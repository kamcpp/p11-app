using UnityEngine;

/// <summary>Times football contacts from the spectator feed and places the boot surfaces.</summary>
public sealed partial class FootballerVisual
{
    float targetShield, targetPress, shield, press, pressureSide;
    Vector3 closingOpponent, receivingMarker;
    float receivingBrace;
    Vector3 scanOption;
    Vector3 opponentOffset, plannedPoint, plannedDirection, swingDirection=Vector3.forward;
    MatchFeed.ContactKind plannedKick;
    float plannedIn, load, backswing, carry, duelClock;
    Vector3 plannedRoot, plannedFacing;
    int plannedFoot, supportFoot;
    bool hasKickPlant;
    Vector3 kickPlant, kickPlantStart, kickPlantVelocity, deliveryTransfer;
    float kickPlantYaw, kickPlantStartYaw, kickPlantStartPitch, kickPlantLead, kickPlantLanding, plantWeight;
    MatchFeed.ContactKind kickPlantKind;
    Vector3 preparedKickDirection, preparedKickPoint, kickReleaseAnkle, kickReleaseDirection, kickReleaseVelocity;
    float matchSampleTime, preparedKickAt;
    float kickReleaseYaw;
    bool kickReleasePlaced;
    bool preparing;
    // Negative time winds the leg up. Zero is the engine's ball release.
    const float ShotLead=.30f, ShotLife=.46f, ShotPitch=28f;
    float shotClock, shotWeight, shotCoil, shotTurn;
    int shotFoot;
    const float PassLead=.275f, PassLife=.29f, PassPitch=6f;
    const float CornerLead=.46f, CornerLife=.43f;
    const float CushionLife=.24f, CushionPitch=-7f;
    float passClock, passWeight, cushionWeight, runningPassLift, passDrive;
    int passFoot;
    bool sampleCornerLofted, cornerLofted, cornerPass;
    const float LoftedPassLead=.33f, LoftedPassLife=.42f;
    bool sampleUpcomingPassLofted, sampleContactPassLofted, preparedPassLofted, releasedPassLofted, loftedPass;
    bool LoftedDelivery => loftedPass || (cornerPass && cornerLofted);
    bool LoftedPlant => kickPlantKind==MatchFeed.ContactKind.FootRelease && preparedPassLofted;
    int approachFoot=-1, cushionSupport=-1;
    float cushionPlantWeight, cushionPlantYaw, approachIn, recoveryTouchIn;
    bool cushionPlantLocked;
    Vector3 cushionDirection, cushionPlant;
    static Vector3[][] bootContactSamples;
    static Vector3[][] BootContactSamples =>
        bootContactSamples ??= new[]{BuildBootContactSamples(-1),BuildBootContactSamples(1)};

    int pivotPushTick;

    public void SetMatchContext(MatchFeed.Frame frame,int index,Vector3 dribbleOffset=default,
        MatchFeed.TouchPreview pivotPush=default)
    {
        var player=frame.players[index];
        // where it looks away from the ball, its head turned that way (P11 ADR-0368)
        lookingAway=player.looking;
        lookAway=player.lookDirection;
        recoveryTouchIn=player.possession ? player.nextTouchIn : 0f;
        wallMember=player.wallMember;
        wallLift=player.wallLift;
        ReadFoul(frame,index);
        ReadMocapSprint(frame,player);
        livePose=frame.livePose;
        ballOutForThrow=frame.restart.kind==MatchFeed.RestartKind.ThrowIn;
        liveThrowIn=player.upcomingHand==MatchFeed.ContactKind.ThrowIn ? player.handIn : -1f;
        if(liveThrowIn>0f)
        {
            liveThrowStance=player.handPoint;
            liveThrowLane=player.kickDirection;
        }
        else if(!livePose || frame.matchSeconds<matchSampleTime || frame.matchSeconds>matchSampleTime+.3f ||
            player.contactKind!=MatchFeed.ContactKind.ThrowIn)
            liveThrowLane=Vector3.zero;
        if(livePose)
        {
            ReadHighControl(player,frame.matchSeconds);
            ReadLongStep(player,frame.matchSeconds);
        }
        matchSampleTime=frame.matchSeconds;
        throwPreparationIn=player.throwPreparationIn;
        throwPreparationPoint=player.throwPreparationPoint;
        throwPreparationFacing=player.throwPreparationFacing;
        throwPreparationGrip=player.throwPreparationGrip;
        throwPreparationReleaseIn=player.throwPreparationReleaseIn;
        bool knockOn=!AtlasFootwork && player.knockOnPreview.AtTime(frame.matchSeconds);
        bool sprint=player.touchPreview.AtTime(frame.matchSeconds) &&
            (!knockOn || player.knockOnPreview.tick+1!=player.touchPreview.tick);
        // A bouncing pass needs an open instep above the ground even when
        // the receiving player is already at sprint speed.
        bool highBall=!AtlasFootwork && player.controlPreview.point.y>.23f;
        bool receive=player.controlPreview.AtTime(frame.matchSeconds) &&
            ((highBall && (!sprint || player.controlPreview.tick<=player.touchPreview.tick)) ||
             (!sprint && Mathf.Min(player.velocity.sqrMagnitude,player.controlPreview.playerVelocity.sqrMagnitude)<20.25f));
        if(receive) sprint=false;
        var touch=sprint?player.touchPreview:receive?player.controlPreview:default;
        bool reach=!AtlasFootwork && !knockOn && !player.possession && player.reachPreview.AtTime(frame.matchSeconds) &&
            (touch.remaining<=0f || player.reachPreview.tick<=touch.tick) &&
            (!player.tacklePreview.AtTime(frame.matchSeconds) || player.tacklePreview.remaining>player.reachPreview.remaining+.13f);
        // A pass across a sprint needs a side-foot trap. Waiting for the
        // possession flag can leave only one frame to move the ankle.
        bool across=false;
        if(sprint && !AtlasFootwork && !knockOn && touch.remaining<=.22f)
        {
            Vector3 lane=Vector3.ProjectOnPlane(touch.point-touch.playerPosition,Vector3.up);
            float along=Vector3.Dot(lane.normalized,touch.playerVelocity.normalized);
            // A ball that has run underneath the carrier also needs a short
            // trapping step. A full forward swing would leave it behind.
            across=player.possession ? lane.sqrMagnitude<.39f*.39f && along<.27f :
                along<.27f && (along>-.32f || Vector3.Dot(player.facing,lane)>.18f);
        }
        ReadSprintTouch(reach?player.reachPreview:touch,receive || reach || across);
        ReadBodyCushion(player.bodyIn,player.bodyPoint);
        headerIn=player.headerIn; headerPoint=player.headerPoint;
        ReadAerialContest(player.aerial);
        bool nextKnockOn=knockOn && (!player.dribblePreview.AtTime(frame.matchSeconds) ||
            player.knockOnPreview.tick<=player.dribblePreview.tick);
        tacklePreview=player.tacklePreview;
        tackleLoss=player.tackleLoss;
        if(tackleLoss.valid && tackleLossTick!=tackleLoss.tick)
        {
            lostToSlide=false;
            foreach(var opponent in frame.players)
            {
                var slide=opponent.slideTackle;
                if(opponent.team==player.team || !slide.HasContact ||
                    Mathf.Abs(slide.contactTick-tackleLoss.tick)>1 ||
                    (slide.contactPoint-tackleLoss.point).sqrMagnitude>.36f) continue;
                lostToSlide=true;
                break;
            }
        }
        slideTackle=player.slideTackle;
        slideIn=player.slideIn;
        plannedKick=player.upcomingKick;
        plannedIn=player.kickIn;
        pivotPushTick=pivotPush.tick;
        var tap=nextKnockOn ? player.knockOnPreview : player.dribblePreview;
        int cueTick=tap.tick;
        if(nextKnockOn && pivotPushTick>0 && pivotPushTick+MatchFeed.PivotAdvanceTicks==cueTick)
        {
            tap=pivotPush;
            tap.remaining=tap.tick/30f-matchSampleTime;
        }
        ReadDribbleTap(tap,frame.matchSeconds,nextKnockOn,nextKnockOn ? Vector3.zero : dribbleOffset,cueTick);
        plannedPoint=player.kickPoint;
        plannedDirection=player.kickDirection;
        plannedRoot=player.kickSamplePosition;
        plannedFacing=player.kickSampleFacing;
        sampleCornerLofted=player.cornerLofted;
        sampleUpcomingPassLofted=player.upcomingPassLofted;
        sampleContactPassLofted=player.contactPassLofted;
        scanOption=Vector3.zero;
        markingCarrier=false;
        float ballDistance=(frame.ball-player.position).sqrMagnitude;
        if(!player.possession && !player.keeper && ballDistance<100f)
        {
            // A receiver checks the closest marker, or a passing option to one
            // side. ReadIncomingBall opens the glance only for an approaching pass.
            float nearestMarker=4.25f*4.25f, optionDistance=14f*14f;
            Vector3 marker=Vector3.zero;
            for(int j=0;j<frame.players.Length;j++)
            {
                var candidate=frame.players[j];
                Vector3 offset=candidate.position-player.position;
                float squared=offset.sqrMagnitude;
                if(candidate.team!=player.team)
                {
                    if (candidate.possession && !candidate.keeper && !frame.restart.Active && frame.ball.y<.56f)
                        markingCarrier=true;
                    if(squared<nearestMarker){nearestMarker=squared;marker=offset;}
                }
                else if(squared>2.25f && squared<optionDistance &&
                        Vector3.Dot(offset,player.facing)>-.22f*Mathf.Sqrt(squared))
                {
                    optionDistance=squared;
                    scanOption=offset;
                }
            }
            if(marker.sqrMagnitude>.001f) scanOption=marker;
        }
        targetShield=targetPress=0;
        closingOpponent=receivingMarker=Vector3.zero;
        closingPressure=Vector3.zero;
        if(player.keeper || ballDistance>5f || frame.ball.y>.7f) return;

        // Pair only players contesting this ball. A teammate crossing behind the
        // carrier or a marker tracking a distant runner should keep their normal gait.
        float nearest=2.2f*2.2f;
        float closestApproach=1.65f*1.65f;
        bool receivingSoon=player.possession || sprintPreview.AtTime(matchSampleTime);
        for(int i=0;i<frame.players.Length;i++)
        {
            var other=frame.players[i];
            if(other.team==player.team) continue;
            Vector3 separation=other.position-player.position;
            float distance=separation.sqrMagnitude;
            // A marker running alongside the receiver can be close even
            // when the two paths never converge.
            if(receivingSoon && distance<3.2f*3.2f &&
                (receivingMarker.sqrMagnitude==0f || distance<receivingMarker.sqrMagnitude))
                receivingMarker=separation;
            bool contest=distance<3.2f*3.2f && !other.keeper &&
                (receivingSoon || other.possession || tacklePreview.AtTime(matchSampleTime) ||
                 (frame.ball-other.position).sqrMagnitude<1.6f*1.6f);
            if(contest || (receivingSoon && distance<3.4f*3.4f))
            {
                var relative=other.velocity-player.velocity;
                float until=Mathf.Clamp(-Vector3.Dot(separation,relative)/
                    Mathf.Max(.01f,relative.sqrMagnitude),0f,.30f);
                // Both players brace as their paths converge. A receiver
                // also looks slightly farther ahead for the first touch.
                if(contest)
                {
                    float gap=(separation+relative*Mathf.Min(.24f,until)).magnitude;
                    float strength=(1f-Ease(.62f,1.30f,gap))*(1f-Ease(1.35f,3.2f,Mathf.Sqrt(distance)));
                    if(strength*strength>closingPressure.sqrMagnitude)
                        closingPressure=separation.normalized*strength;
                }
                float approach=(separation+relative*until).sqrMagnitude;
                if(receivingSoon && approach<closestApproach && until>.015f)
                {
                    closestApproach=approach;
                    closingOpponent=separation;
                }
            }
            if(distance>=nearest) continue;
            if(!player.possession && !other.possession &&
               (frame.ball-other.position).sqrMagnitude>1.25f*1.25f) continue;
            nearest=distance;
            opponentOffset=separation;
        }
        float proximity=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.68f,1.95f,Mathf.Sqrt(nearest)));
        if(player.possession) targetShield=proximity;
        else targetPress=proximity;
    }

    void UpdateReceivingBrace(bool reset,float dt)
    {
        if(reset || !FreeBalance || !ballAvailable || preparing || ApplyingCushion ||
            shotWeight>.01f || passWeight>.01f || headerIn>0f)
        {
            receivingBrace=0f;
            return;
        }
        // Prepare the near shoulder while closing. The ordinary shielding
        // pose takes over once the two players are in contact.
        float brace=0f;
        if(closingOpponent.sqrMagnitude>.01f)
        {
            Vector3 rival=transform.InverseTransformDirection(closingOpponent);
            brace=Mathf.Clamp(rival.x/.85f,-1f,1f)*(1f-Ease(1.6f,3.3f,rival.magnitude))*
                (1f-Ease(1.3f,3.2f,contactLocal.magnitude))*(1f-Ease(.12f,.62f,Mathf.Max(press,shield)));
        }
        receivingBrace=Mathf.Lerp(receivingBrace,brace,Damp(Mathf.Abs(brace)>Mathf.Abs(receivingBrace)?16f:7f,dt));
    }

    void GuardNearShoulder(int arm)
    {
        int side=2*arm-1;
        float guard=side*receivingBrace;
        if(guard<=.001f) return;
        // Keep the forearm bent across the near side of the shirt.
        arms[arm].upper.localRotation*=Quaternion.Euler(-9f*guard,0f,side*27f*guard);
        arms[arm].lower.localRotation*=Quaternion.Euler(-24f*guard,0f,0f);
    }

    void ReadIncomingBall(Vector3 velocityWorld,bool inPossession,float dt)
    {
        contactLocal=transform.InverseTransformPoint(worldBall);
        float distance=new Vector2(contactLocal.x,contactLocal.z).magnitude;
        attention=Mathf.Lerp(attention,1-Mathf.InverseLerp(1f,8f,distance),Damp(6,dt));
        float glanceWeight=0;
        if(dt>.0001f && previousBallAvailable)
        {
            // Read the incoming trajectory early enough to set the receiving hip.
            Vector3 relative=transform.InverseTransformDirection((worldBall-previousBall)/dt-velocityWorld)/scale;
            relative.y=0;
            Vector3 horizontal=new Vector3(contactLocal.x,0,contactLocal.z);
            float arrival=-Vector3.Dot(horizontal,relative)/Mathf.Max(.01f,relative.sqrMagnitude);
            float prepare=0;
            approachIn-=dt;
            if(!inPossession && relative.sqrMagnitude>9f && arrival>.20f && arrival<.82f &&
               contactLocal.y<.65f && scanOption.sqrMagnitude>.01f)
            {
                Vector3 crossing=horizontal+relative*arrival;
                float onCourse=1-Mathf.InverseLerp(.60f,1.30f,crossing.magnitude);
                float start=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.82f,.56f,arrival));
                float finish=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.20f,.36f,arrival));
                glanceWeight=start*finish*onCourse;
            }
            if(!inPossession && contactLocal.y<.6f && relative.sqrMagnitude>2f && arrival>0 && arrival<.38f)
            {
                // Step toward the point where the ball first becomes playable.
                // Waiting for it to reach the body's center makes the foot snap
                // down out of an unrelated running step at the pickup tick.
                const float reach=.89f;
                float speedSquared=relative.sqrMagnitude;
                float acrossSquared=Mathf.Max(0,horizontal.sqrMagnitude-arrival*arrival*speedSquared);
                float entering=arrival-Mathf.Sqrt(Mathf.Max(0,reach*reach-acrossSquared)/speedSquared);
                float near=1-Ease(.58f,reach,Mathf.Sqrt(acrossSquared));
                float urgency=1-Ease(.022f,.23f,entering);
                prepare=near*urgency;
                if(prepare>.028f)
                {
                    Vector3 estimate=horizontal+relative*Mathf.Clamp(entering,0,.26f);
                    estimate=Vector3.ClampMagnitude(estimate,.94f);
                    estimate.y=contactLocal.y;
                    arrivalLocal=estimate;
                    approachIn=entering;
                    if(approachFoot<0)
                        approachFoot=Mathf.Abs(estimate.x)>.060f?(estimate.x<0?0:1):(phase>.53f?0:1);
                }
            }
            reception=Mathf.Lerp(reception,prepare,Damp(prepare>reception?18:12,dt));
            if(prepare<=.028f && reception<.035f) approachFoot=-1;
        }
        float ballAngle=Mathf.Atan2(contactLocal.x,contactLocal.z)*Mathf.Rad2Deg;
        float glance=Mathf.Clamp(ballAngle,-42f,42f);
        if(!AtlasFootwork && !keeper && !official)
        {
            // A carrier can turn away from the ball for part of a stride.
            // Ease the glance through center as the ball moves behind them.
            float room=Ease(2.8f,5.1f,distance);
            if(inPossession) room=!preparing && passWeight<.02f && shotWeight<.02f ? 1f : 0f;
            glance=Mathf.Lerp(glance,ShoulderGlance(ballAngle,42f),room);
        }
        float toward=glance*Mathf.Lerp(.34f,.69f,attention);
        if(glanceWeight>.001f)
        {
            Vector3 option=transform.InverseTransformDirection(scanOption);
            float check=Mathf.Clamp(Mathf.Atan2(option.x,option.z)*Mathf.Rad2Deg,-53,53);
            toward=Mathf.Lerp(toward,check,glanceWeight);
        }
        gazeYaw=Mathf.Lerp(gazeYaw,toward,Damp(glanceWeight>.01f?12:8,dt));
    }

    bool PrepareKick(Vector3 groundPosition,Vector3 velocityWorld,float cadence)
    {
        bool priorPreparation=preparing;
        bool preparingLoft=plannedKick==MatchFeed.ContactKind.FootRelease && sampleUpcomingPassLofted;
        float lead=KickLead(plannedKick,preparingLoft);
        float untilReception=sprintDuration-sprintTime;
        bool receivingFirst=!priorPreparation &&
            (plannedKick==MatchFeed.ContactKind.FootRelease || (sprintControl && plannedKick==MatchFeed.ContactKind.Shot)) &&
            sprintFoot>=0 && untilReception>-.019f && plannedIn-Mathf.Max(0f,untilReception)>.094f;
        // The next pass can be announced while a tap is still
        // approaching. Finish that reception before starting a backswing.
        if(livePose && !priorPreparation && plannedKick==MatchFeed.ContactKind.FootRelease &&
            plannedIn>.16f)
        {
            float untilTap=-dribbleTap.Age(matchSampleTime);
            float untilHigh=highTouchTime-matchSampleTime;
            if((dribbleTap.valid && untilTap>=-.018f && plannedIn-untilTap>.15f) ||
                (highTouchTime>0f && untilHigh>=-.018f && plannedIn-untilHigh>.15f)) receivingFirst=true;
        }
        // A boundary sample can briefly contain neither preview nor release.
        // Keep the plant at that instant until the authoritative cue arrives.
        float atImpact=matchSampleTime+plannedIn;
        bool hit=priorPreparation && cue==kickPlantKind && NewBallCue && cueAge>=0f && cueAge<.18f;
        // A live header has its own takeoff and landing. A foot backswing
        // would cancel PoseHeader and send a boot towards the aerial mark.
        preparing=plannedKick!=MatchFeed.ContactKind.None && plannedKick!=MatchFeed.ContactKind.Header &&
            plannedIn>.0001f && plannedIn<lead &&
            !receivingFirst && !hit;
        if(!preparing && priorPreparation && !hit && Mathf.Abs(matchSampleTime-preparedKickAt)<.034f)
        {
            plannedKick=kickPlantKind;
            plannedIn=Mathf.Max(.0005f,preparedKickAt-matchSampleTime);
            plannedPoint=preparedKickPoint;
            plannedDirection=preparedKickDirection;
            atImpact=preparedKickAt;
            preparingLoft=preparedPassLofted;
            lead=KickLead(plannedKick,preparingLoft);
            preparing=true;
        }
        load=backswing=plantWeight=0;
        if(preparing)
        {
            preparedPassLofted=preparingLoft;
            if(!priorPreparation || Mathf.Abs(atImpact-preparedKickAt)>.012f)
            {
                hasKickPlant=false;
                if(plannedKick==MatchFeed.ContactKind.CornerKick) cornerLofted=sampleCornerLofted;
                plannedFoot=PlannedStrikeFoot(velocityWorld,cadence);
                supportFoot=1-plannedFoot;
                PlanKickPlant(groundPosition,velocityWorld);
                if(IsFootPass(plannedKick)) SelectPassTake(plannedKick, preparingLoft, plannedPoint);
                // Read the approach once, before the hips rotate into the kick.
                // Redirecting momentum across the body needs a higher counter-arm.
                float redirect=1f-Vector3.Dot(velocityWorld.normalized,plannedDirection);
                float stop=Ease(.05f,.36f,braking);
                runningPassLift=Ease(2.8f,5.6f,move)*
                    (.18f+.57f*Ease(.025f,.62f,redirect)+.25f*stop);
                // Keep the approach momentum through release. A late cue or a
                // quick return leaves less time to draw the heel back.
                passDrive=plannedKick==MatchFeed.ContactKind.FootRelease && !AtlasFootwork
                    ? Ease(2.2f,5.1f,move)*Ease(.085f,.21f,plannedIn) : 0f;
            }
            preparedKickAt=atImpact;
            preparedKickPoint=plannedPoint;
            float progress=Mathf.Clamp01(1-plannedIn/lead);
            load=Ease(0,.35f,progress);
            if(plannedKick==MatchFeed.ContactKind.CornerKick)
                load*=CornerEntry(-plannedIn)*(1-Ease(-.10f,0f,-plannedIn));
            backswing=Mathf.Sin(Mathf.PI*progress)*load;
            preparedKickDirection=plannedDirection;
            swingDirection=transform.InverseTransformDirection(plannedDirection);
            swingDirection.y=0;
        }
        return priorPreparation;
    }

    static float KickLead(MatchFeed.ContactKind kind,bool lofted) => kind switch
    {
        MatchFeed.ContactKind.Shot => ShotLead,
        MatchFeed.ContactKind.CornerKick => CornerLead,
        _ => lofted ? LoftedPassLead : PassLead,
    };

    static bool IsFootPass(MatchFeed.ContactKind kind) =>
        kind==MatchFeed.ContactKind.FootRelease || kind==MatchFeed.ContactKind.CornerKick;

    float CornerEntry(float clock) => Ease(-kickPlantLead,Mathf.Min(-.012f,-kickPlantLead+.09f),clock);

    bool NewBallCue=>cue!=previousCue || (cueAge>=0 && cueAge+.021f<previousAge);

    void ApplyContactCue(bool priorPreparation,bool inPossession,float shot,float contact)
    {
        bool newCue=NewBallCue;
        bool actionable=cueAge>=0 && cueAge<.18f;
        bool hitShot=ballAvailable ? newCue && actionable && cue==MatchFeed.ContactKind.Shot
            : shot>.40f && lastShot<=.40f;
        bool release=ballAvailable && newCue && actionable && IsFootPass(cue);
        // A dribble reports control on consecutive physics ticks. Articulate
        // those contacts with the alternating stride and reserve traps for a pickup.
        bool previousControl=previousCue==MatchFeed.ContactKind.Touch || previousCue==MatchFeed.ContactKind.StandingTackle;
        bool newPossession=!previousControl || previousAge>.21f;
        // The ball can report another touch as the runner settles it. Keep
        // those touches in the same stride, including just after the reach ends.
        float afterSprint=matchSampleTime-sprintEvent/30f;
        bool settlingSprint=!sprintControl && sprintEvent>=0 && afterSprint>.025f && afterSprint<.34f;
        bool touch=ballAvailable && newCue && actionable && cue==MatchFeed.ContactKind.Touch;
        bool knockOn=touch && PlayingKnockOn();
        // An incidental brush immediately before the registered tackle
        // should not send the support foot into a second trapping motion.
        bool tackling=tacklePreview.AtTime(matchSampleTime) && tacklePreview.remaining<.14f;
        // The ball is free between running knock-ons. A change of owner to
        // "none" every few ticks is not another reception. At sprint speed
        // only the planned swing can reach these successive marks in time.
        bool repeated=previousCue==MatchFeed.ContactKind.Touch && previousAge<=.24f;
        bool runningTouch=!AtlasFootwork &&
            ((repeated && (move>=4.5f || previousVelocity.sqrMagnitude>=16f || (sprintEvent>=0 && afterSprint<.25f))) ||
             (previousCue==MatchFeed.ContactKind.DribbleTap && previousAge<=.15f));
        bool trap=touch && !knockOn && !tackling && !runningTouch &&
                  !settlingSprint && (newPossession || !inPossession) && strikeTime>.16f &&
                  !(preparing && (plannedKick==MatchFeed.ContactKind.Shot?plannedIn<.21f:plannedIn<.095f));
        bool hitTouch=!ballAvailable && contact>.58f && lastContact<=.58f && strikeTime>.19f;
        if(knockOn)
        {
            // Return to the run on the usual contact recovery clock. The
            // timed boot plans the kick itself without the reception pose.
            strikeTime=cueAge+1f/30f;
            receiving=shotStrike=hasStrikeTarget=false;
            strikeStrength=0f;
        }
        if(hitShot||release||trap||hitTouch)
        {
            strikeTime=ballAvailable?Mathf.Max(0,cueAge):0;
            receiving=trap;
            shotStrike=hitShot;
            strikeStrength=hitShot?1:(release?.78f:(inPossession?.43f:.58f));
            strikeLocal=ballAvailable?transform.InverseTransformPoint(trap?worldBall:contactPoint):Vector3.zero;
            hasStrikeTarget=ballAvailable && strikeLocal.sqrMagnitude<2.25f;
            if(trap)
            {
                Vector3 outward=new Vector3(strikeLocal.x,0,Mathf.Max(.05f,strikeLocal.z)).normalized;
                Vector3 velocity=previousBallAvailable?transform.InverseTransformDirection(previousBall-worldBall):Vector3.zero;
                velocity.y=0;
                Vector3 incoming=velocity.normalized;
                float alignment=Mathf.Max(0,Vector3.Dot(incoming,outward));
                cushionDirection=Vector3.Lerp(outward,incoming,.32f*alignment).normalized;
            }
            if(trap && sprintControl && sprintFoot>=0 && Mathf.Abs(sprintTime-sprintDuration)<.055f)
                strikingSide=sprintFoot;
            else if(trap && preparing)
                strikingSide=PreparedTrapFoot();
            else if(trap && approachFoot>=0 && reception>.13f) strikingSide=approachFoot;
            else if(priorPreparation && (hitShot||release)) strikingSide=plannedFoot;
            else strikingSide=hasStrikeTarget && Mathf.Abs(strikeLocal.x)>.045f ? (strikeLocal.x<0?0:1) : (phase>.5f?0:1);
            // A trapped return has to recycle the receiving leg within the
            // same step. Keep that swing compact even at sprint speed.
            if(trap && preparing && strikingSide==plannedFoot)
                passDrive*=Ease(.095f,.19f,plannedIn);
        }
        // With an unbuffered release the direction comes from the samples on
        // either side of the launch. Ignore incoming touch/trap trajectories.
        if((hitShot||release) && !priorPreparation)
        {
            runningPassLift=0f;
            passDrive=0f;
            Vector3 outgoing=transform.InverseTransformDirection(cue==MatchFeed.ContactKind.CornerKick &&
                plannedDirection.sqrMagnitude>.01f ? plannedDirection : worldBall-contactPoint);
            outgoing.y=0;
            swingDirection=outgoing.sqrMagnitude>.0025f?outgoing.normalized:Vector3.forward;
            if(cue==MatchFeed.ContactKind.CornerKick) cornerLofted=sampleCornerLofted;
        }
        if(hitShot || release)
        {
            releasedPassLofted=cue==MatchFeed.ContactKind.FootRelease &&
                (sampleContactPassLofted || (priorPreparation && LoftedPlant));
            if(release && !priorPreparation) SelectPassTake(cue, releasedPassLofted, contactPoint);
            kickReleaseDirection=priorPreparation?preparedKickDirection:transform.TransformDirection(swingDirection);
            kickReleasePlaced=false;
            kickReleaseVelocity=previousVelocity/scale;
        }
        if(!preparing && (receiving || strikeTime>(LoftedPlant?.41f:.36f) || (priorPreparation && !hitShot && !release)))
            hasKickPlant=false;
        lastContact=contact; lastShot=shot;
        previousCue=cue; previousAge=cueAge; cutContext=false;
    }

    int PreparedTrapFoot()
    {
        if(approachFoot>=0 && reception>.14f) return approachFoot;
        float left=(legs[0].end.position-worldBall).sqrMagnitude;
        float right=(legs[1].end.position-worldBall).sqrMagnitude;
        return left<right?0:1;
    }

    void ApproachBall(int i,float phaseInStride,float stance,float blend,float strike,bool controlsBall,
        ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        int side=i*2-1;
        float contest=Mathf.Max(shield,press);
        goal.x+=side*contest*.051f;
        goal.z+=side*pressureSide*contest*.059f;
        footYaw+=side*contest*9;
        if(press>.01f && ballAvailable && !controlsBall && contactLocal.y<.30f)
        {
            // A short reaching step as the ball moves inside the defender's
            // radius. Withdraw between attempts; don't pin the toe to a dribble.
            float reachBall=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.54f,.91f,contactLocal.magnitude));
            float jab=Mathf.Pow(Mathf.Max(0,Mathf.Sin(duelClock*3.3f+startPhase*5)),2)*press*reachBall;
            if(i==(contactLocal.x<0?0:1))
                goal=Vector3.Lerp(goal,AnkleAtBall(contactLocal,footYaw),jab*.86f);
        }
        if(reception>.005f && i==approachFoot && strike<.02f && !controlsBall)
        {
            Vector3 lane=new Vector3(arrivalLocal.x,0,Mathf.Max(.045f,arrivalLocal.z)).normalized;
            Vector3 ready=ReachLeather(arrivalLocal,lane,54f,CushionPitch,side,out float openYaw);
            float weight=Ease(.07f,.68f,reception);
            ready-=lane*Mathf.Lerp(.021f,.062f,Mathf.Clamp01(approachIn/.11f));
            footYaw=Mathf.LerpAngle(footYaw,openYaw,weight);
            goal=Vector3.Lerp(goal,ready,weight);
            pitch=Mathf.Lerp(pitch,CushionPitch,weight);
        }
        bool nearBall=controlsBall && ballAvailable && contactLocal.y<.32f && contactLocal.sqrMagnitude<.89f*.89f;
        if(nearBall)
        {
            // Guide the approaching instep toward the rolling ball during normal
            // possession. The opposite foot remains the support leg.
            float sideInfluence=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.19f,.04f,side*contactLocal.x));
            float airborne=Mathf.InverseLerp(stance,1f,phaseInStride);
            float sweep=Ease(.10f,.46f,airborne)*(1f-Ease(.70f,.96f,airborne));
            float still=i==(contactLocal.x<0?0:1)?1:0;
            float proximity=1-Mathf.InverseLerp(.79f,.89f,contactLocal.magnitude);
            float space=AtlasFootwork ? (strike<.01f && !SprintTouchActive ? 1f : 0f) :
                (1f-Ease(.005f,.068f,strike))*(1f-Ease(.20f,.32f,contactLocal.y))*
                (1f-SprintTouchHandoff()*(1f-Ease(.035f,SprintReceptionRelease,sprintTime-sprintDuration)));
            if(!AtlasFootwork && preparing) space*=Ease(.107f,.254f,plannedIn);
            float tap=carry*sideInfluence*Mathf.Lerp(still*.94f,sweep,blend)*proximity*space*(1f-DribbleTapBlend());
            float direction=Mathf.Atan2(contactLocal.x,Mathf.Max(.15f,contactLocal.z))*Mathf.Rad2Deg;
            float toward=Mathf.Clamp(direction+side*9,-65,65);
            footYaw=Mathf.LerpAngle(footYaw,toward,tap);
            Vector3 correction=AnkleAtBall(contactLocal,toward)-goal;
            if(!AtlasFootwork) correction=Vector3.ClampMagnitude(correction,.36f);
            goal+=correction*tap;
            pitch=Mathf.Lerp(pitch,-4f,tap);
        }
    }

    void UpdateShotMotion()
    {
        bool winding=preparing && plannedKick==MatchFeed.ContactKind.Shot;
        shotClock=winding?-plannedIn:(shotStrike && !receiving?strikeTime:ShotLife);
        shotFoot=winding?plannedFoot:strikingSide;
        shotWeight=Ease(-ShotLead,-.14f,shotClock)*(1-Ease(.22f,ShotLife,shotClock));
        shotCoil=shotWeight*(1-Ease(-.14f,-.005f,shotClock));
        shotTurn=shotWeight*Ease(-.105f,.095f,shotClock);
    }

    Vector3 ApproachStrike(Vector3 backswing,Vector3 impact,Vector3 follow,float span,float throughTime,
        float inheritedSpeed,float arc,float clock)
    {
        float t=Mathf.Clamp01(1f+clock/span);
        float ease=t*t*(3f-2f*t);
        // Match the forward tangent on the way into the same impact point.
        // During follow-through the fixed contact mark stops following the root.
        Vector3 runner=transform.InverseTransformVector(previousVelocity);
        Vector3 tangent=follow*(2f/throughTime)-runner*(1f-inheritedSpeed);
        tangent.y=0f;
        Vector3 ankle=Vector3.LerpUnclamped(backswing,impact,ease)-t*t*(1f-t)*span*tangent;
        float rise=Mathf.Sin(Mathf.PI*t);
        ankle.y+=arc*rise*rise;
        return ankle;
    }

    void ShotLeg(int i,float weight,ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        int side=i*2-1;
        Vector3 line=swingDirection.sqrMagnitude>.01f?swingDirection.normalized:Vector3.forward;
        Vector3 across=new Vector3(line.z,0,-line.x);
        float impactYaw=ReleaseYaw(line,side,true);
        Vector3 ball=preparing
            ? transform.InverseTransformPoint(plannedPoint)-localTravel*(move*plannedIn) : strikeLocal;
        Vector3 impact=ReleaseAnkle(ball,line,impactYaw,side,true);
        if(!preparing && !hasStrikeTarget) impact=new Vector3(side*.13f,Ankle,.40f);
        if(shotClock>=0)
        {
            PlaceRelease(ref impact,ref impactYaw);
            line=ReleaseDirection();
            across=new Vector3(line.z,0,-line.x);
        }

        Vector3 goalAnkle;
        float bootPitch,bootYaw;
        const float swingSpan=.15f, throughTime=.125f, carriedSpeed=.68f;
        Vector3 follow=line*.19f-across*(side*.145f);
        if(shotClock<0)
        {
            // The thigh starts forward with the knee still folded. The shank
            // overtakes it late. A single symmetric ankle arc misses that whip.
            Vector3 heel=across*(side*.16f)-line*.47f+Vector3.up*(Ankle+.245f);
            float t=Mathf.InverseLerp(-swingSpan,0,shotClock);
            goalAnkle=ApproachStrike(heel,impact,follow,swingSpan,throughTime,carriedSpeed,.09f,shotClock);
            bootPitch=Mathf.Lerp(48,ShotPitch,Ease(-.103f,0,shotClock));
            bootYaw=Mathf.LerpAngle(impactYaw-side*17,impactYaw,Mathf.SmoothStep(0f,1f,t));
        }
        else
        {
            // Continue through the ball before the knee folds and the runner
            // takes the next step. In particular the heel cannot jump upwards
            // on the first frame after impact.
            float t=Mathf.Clamp01(shotClock/throughTime);
            float through=t*(2f-t);
            float turn=Ease(0f,.82f,t);
            float recover=Ease(.076f,.322f,shotClock);
            Vector3 sweep=impact+follow*through+
                transform.InverseTransformDirection(kickReleaseVelocity)*(carriedSpeed*Mathf.Min(.137f,shotClock));
            sweep.y+=.255f*Mathf.SmoothStep(0,1,t);
            Vector3 recovery=across*(side*.12f)+line*.12f+Vector3.up*(Ankle+.135f);
            goalAnkle=Vector3.Lerp(sweep,recovery,recover);
            bootPitch=Mathf.Lerp(Mathf.Lerp(ShotPitch,3f,turn),-9,recover);
            bootYaw=Mathf.LerpAngle(impactYaw,impactYaw-side*33,turn);
        }
        goal=Vector3.Lerp(goal,goalAnkle,weight);
        footYaw=Mathf.Lerp(footYaw,bootYaw,weight);
        pitch=Mathf.Lerp(pitch,bootPitch,weight);
    }

    void UpdatePassMotion()
    {
        bool winding=preparing && IsFootPass(plannedKick);
        bool releasing=!receiving && !shotStrike && IsFootPass(cue);
        cornerPass=winding ? plannedKick==MatchFeed.ContactKind.CornerKick :
            releasing && cue==MatchFeed.ContactKind.CornerKick;
        loftedPass=!cornerPass && (winding ? preparedPassLofted : releasing && releasedPassLofted);
        passClock=winding?-plannedIn:(releasing?strikeTime:PassLife);
        passFoot=winding?plannedFoot:strikingSide;
        passWeight=cornerPass
            ? Ease(-CornerLead,-.17f,passClock)*(1-Ease(.09f,CornerLife,passClock))
            : loftedPass
                ? Ease(-LoftedPassLead,-.14f,passClock)*(1-Ease(.095f,LoftedPassLife,passClock))
                : Ease(-PassLead,-.132f,passClock)*(1-Ease(.063f+.032f*passDrive,PassLife,passClock));
        if(cornerPass && winding) passWeight*=CornerEntry(passClock);
        cushionWeight=receiving?1-Ease(.027f,CushionLife,strikeTime):0;

        int support=receiving && cushionWeight>.02f?1-strikingSide:
            approachFoot>=0?1-approachFoot:-1;
        float anticipate=Ease(.075f,.58f,reception)*
            Mathf.Lerp(.46f,1f,1-Ease(.054f,.151f,approachIn));
        float settle=cushionWeight*Ease(0,.042f,strikeTime);
        cushionPlantWeight=Mathf.Max(anticipate,settle);
        if(support<0 || cushionPlantWeight<.035f)
        {
            cushionSupport=-1;
            cushionPlantLocked=false;
            return;
        }
        if(cushionSupport!=support) cushionPlantLocked=false;
        cushionSupport=support;
        if(cushionPlantLocked) return;
        int side=support*2-1;
        // Set the support down a little ahead of the moving hip, leaving
        // room for the body to travel over the foot through the touch.
        float lead=Mathf.Clamp(approachIn+.033f,.039f,.138f);
        Vector3 advance=localTravel*Mathf.Min(.77f,move*lead);
        Vector3 mark=transform.InverseTransformPoint(legs[support].end.position);
        Vector3 landing=new Vector3(side*.164f,Ankle,.016f)+advance;
        mark=Vector3.Lerp(mark,landing,.87f);
        mark.x=side*Mathf.Max(.103f,side*mark.x);
        mark.y=Ankle;
        cushionPlant=transform.TransformPoint(mark);
        cushionPlantYaw=yaw+side*8f;
        cushionPlantLocked=approachIn<.076f || receiving;
    }

    void CushionSupportStep(ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        Vector3 anchor=transform.InverseTransformPoint(cushionPlant);
        float distance=new Vector2(anchor.x,anchor.z).magnitude;
        float weight=cushionPlantWeight*(1-Ease(.47f,.69f,distance));
        anchor.y=Ankle;
        goal=Vector3.Lerp(goal,anchor,weight);
        pitch=Mathf.Lerp(pitch,0,weight);
        footYaw=Mathf.LerpAngle(footYaw,Mathf.DeltaAngle(yaw,cushionPlantYaw),weight);
    }

    void PassLeg(int side,float weight,bool handoff,ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        Vector3 direction=swingDirection.sqrMagnitude>.01f?swingDirection.normalized:Vector3.forward;
        Vector3 ball=passClock<0
            ? transform.InverseTransformPoint(plannedPoint)-localTravel*(move*plannedIn)
            : strikeLocal;
        float contactYaw=PassBootYaw(direction,side);
        Vector3 impact=hasStrikeTarget || passClock<0
            ? PassAnkle(ball,direction,contactYaw,side,transform.InverseTransformPoint(legs[(side+1)/2].upper.position))
            : new Vector3(side*.14f,Ankle+.028f,.23f);
        if(passClock>=0)
        {
            PlaceRelease(ref impact,ref contactYaw);
            direction=ReleaseDirection();
        }
        float aim, tilt;
        Vector3 ankle;
        const float carriedSpeed=.62f;
        float travelYaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
        float heel=Ease(105f,160f,Mathf.Abs(Mathf.DeltaAngle(contactYaw,travelYaw)));
        float drive=passDrive*(1f-heel);
        float swingSpan=.113f+.027f*drive, throughTime=.12f+.028f*drive;
        Vector3 follow=direction*(Mathf.Lerp(.18f,.105f,heel)+.105f*drive);
        if(passClock<0)
        {
            float swing=Ease(-swingSpan,0,passClock);
            Vector3 backswing=new Vector3(side*.165f,Ankle+.125f,-.025f)-direction*.19f;
            backswing+=(Vector3.up*.103f-direction*.119f)*drive;
            ankle=ApproachStrike(backswing,impact,follow,swingSpan,throughTime,carriedSpeed,0f,passClock);
            aim=Mathf.LerpAngle(contactYaw-side*28f,contactYaw,swing);
            tilt=Mathf.Lerp(26f+13f*drive,PassPitch,swing);
        }
        else
        {
            // The short instep push travels through the ball, then comes down
            // into the next step. It does not borrow the full shot's high arc.
            float t=Mathf.Clamp01(passClock/throughTime);
            float through=t*(2-t);
            float turn=Ease(0f,.84f,t);
            var push=follow*through+Vector3.up*((Mathf.Lerp(.066f,.047f,heel)+.118f*drive)*turn)+
                transform.InverseTransformDirection(kickReleaseVelocity)*(carriedSpeed*Mathf.Min(.125f+.025f*drive,passClock));
            Vector3 next=new Vector3(side*.15f,Ankle+.054f,.19f)+localTravel*.12f;
            ankle=Vector3.Lerp(impact+push,next,Ease(.105f+.048f*drive,.228f+.072f*drive,passClock));
            aim=Mathf.Clamp(contactYaw-side*23f*turn,-108f,108f);
            tilt=Mathf.Lerp(PassPitch,-8f,turn);
        }
        goal=Vector3.Lerp(goal,ankle,weight);
        pitch=Mathf.Lerp(pitch,tilt,weight);
        // Receive and play with the same foot without turning through the
        // back of the ankle when the two contact surfaces face opposite ways.
        footYaw=handoff?Mathf.Lerp(Mathf.DeltaAngle(0f,footYaw),Mathf.DeltaAngle(0f,aim),weight):
            Mathf.LerpAngle(footYaw,aim,weight);
    }

    void DeliveryLeg(int side,float weight,ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        // Use the last step of the real approach, then keep the release
        // point fixed while the pelvis travels over the planted boot.
        bool lofted=LoftedDelivery;
        Vector3 direction=swingDirection.sqrMagnitude>.01f?swingDirection.normalized:Vector3.forward;
        Vector3 across=new Vector3(direction.z,0f,-direction.x);
        Vector3 impact=transform.InverseTransformPoint(plannedPoint)-localTravel*(move*plannedIn);
        if(passClock<0 && plannedFacing.sqrMagnitude>.01f)
            impact=transform.InverseTransformVector(plannedPoint-plannedRoot);
        else if(passClock>=0) impact=strikeLocal;
        float aim=lofted ? ReleaseYaw(direction,side,true) : PassBootYaw(direction,side);
        float contactPitch=lofted ? ShotPitch : PassPitch;
        if(lofted) impact=ReleaseAnkle(impact,direction,aim,side,true);
        else impact=PassAnkle(impact,direction,aim,side,transform.InverseTransformPoint(legs[passFoot].upper.position));
        float swingSpan=lofted?.17f:.135f;
        if(cornerPass) swingSpan+=.32f*deliveryTransfer.magnitude;
        float throughTime=lofted?.16f:.125f;
        const float carriedSpeed=.54f;
        if(passClock<0)
        {
            // The knee leads the swing; the heel uncurls late toward the ball.
            float t=Mathf.InverseLerp(-swingSpan,0f,passClock);
            float turn=Mathf.SmoothStep(0f,1f,t);
            float backswingLength=lofted?.41f:.23f;
            Vector3 heel=across*(side*.13f)-direction*backswingLength
                +Vector3.up*(Ankle+(lofted?.32f:.13f));
            // An immediate lofted return from the receiving foot starts
            // where the trap ended. There is no time for a full backswing.
            float interval=plannedIn+sprintTime-sprintDuration;
            if(!AtlasFootwork && sprintControl && passFoot==sprintFoot && interval>.02f && interval<swingSpan)
            {
                heel=Vector3.Lerp(heel,transform.InverseTransformPoint(sprintTarget),
                    1f-Ease(.105f,swingSpan,interval));
            }
            Vector3 follow=DeliveryFollow(direction,across,side,lofted);
            impact=ApproachStrike(heel,impact,follow,swingSpan,throughTime,carriedSpeed,
                lofted?.087f:.044f,passClock);
            aim=Mathf.LerpAngle(aim-side*(lofted?24f:18f),aim,turn);
            contactPitch=Mathf.Lerp(lofted?49f:24f,contactPitch,turn);
        }
        else
        {
            PlaceRelease(ref impact,ref aim);
            direction=ReleaseDirection();
            across=new Vector3(direction.z,0f,-direction.x);
            float t=Mathf.Clamp01(passClock/throughTime);
            float through=t*(2f-t);
            float turn=Ease(0f,.86f,t);
            float recover=Ease(.10f+.038f*passDrive,lofted?.36f:.29f,passClock);
            Vector3 sweep=impact+DeliveryFollow(direction,across,side,lofted)*through;
            if(loftedPass && FreeBalance)
                sweep+=(direction*(.055f+.055f*passDrive)+Vector3.up*(.045f+.038f*passDrive))*Ease(.01f,.16f,passClock);
            sweep+=Vector3.up*(lofted?.30f:.074f)*Ease(0f,1f,t)
                +transform.InverseTransformDirection(kickReleaseVelocity)*(carriedSpeed*Mathf.Min(.15f,passClock));
            Vector3 step=across*(side*.15f)+direction*.16f+Vector3.up*(Ankle+.055f);
            impact=Vector3.Lerp(sweep,step,recover);
            aim-=side*(lofted?34f:19f)*turn;
            contactPitch=Mathf.Lerp(Mathf.Lerp(contactPitch,lofted?1f:-9f,turn),-8f,recover);
        }
        goal=Vector3.Lerp(goal,impact,weight);
        footYaw=Mathf.LerpAngle(footYaw,aim,weight);
        pitch=Mathf.Lerp(pitch,contactPitch,weight);
    }

    static Vector3 DeliveryFollow(Vector3 line,Vector3 across,int side,bool lofted) =>
        line*(lofted?.29f:.17f)-across*(side*(lofted?.115f:.055f));

    // Carry the opposite hand through the swing in the runner's frame.
    // The torso is rotating too quickly to hold a fixed shoulder angle.
    void KickCounterbalance(int arm)
    {
        if(!FreeBalance || cornerPass || LoftedDelivery || headerIn>0f) return;
        bool shot=shotWeight>.01f;
        if(arm==(shot ? shotFoot : passFoot)) return;
        float clock=shot ? shotClock : passClock;
        float effort=shot ? shotWeight : passWeight*passDrive;
        float room=1f-Ease(.15f,.78f,Mathf.Max(press,shield));
        float reach=room*effort*Ease(-.19f,-.044f,clock)*(1f-Ease(.084f,.235f,clock));
        if(reach<.001f) return;
        float side=arm*2-1;
        float sweep=Ease(-.11f,.16f,clock);
        var pose=CurrentArmPose(arm);
        var target=hips.localPosition+new Vector3(side*.87f,.543f-.158f*sweep,.20f-.38f*sweep);
        // Preserve a soft elbow when the shoulder has already turned away.
        var shoulder=transform.InverseTransformPoint(arms[arm].upper.position);
        target=shoulder+Vector3.ClampMagnitude(target-shoulder,.990f*(upperArmLength+forearmLength));
        var pole=new Vector3(side*.90f,-.42f,-.43f);
        ReachWithArm(arm,target,pole,pose.fingers,.95f*reach,keepTwist:true);
    }

    void ShapeContactArm(int arm,ref float spread,ref float swing,ref float flex,ref Vector3 hand)
    {
        if(keeper || official) return;
        int side=arm*2-1;
        if(shotWeight>.001f)
        {
            // Keep the fingers and heel of the hand in line with the forearm as
            // the opposite arm opens. Let the wrist pick up the next run cycle late.
            float settle=shotWeight*(1f-Ease(.17f,.34f,shotClock));
            hand=Vector3.Lerp(hand,new Vector3(5f,side*9f,side*2f),settle);
        }
        if(passWeight>.001f && !LoftedDelivery)
        {
            bool strikeSide=arm==passFoot;
            // Short side-foot delivery. In SkillCorner event 8_460 the
            // counter-arm comes back as the striking arm opens into the
            // plant. Blend toward a contact pose independent of the run
            // phase so a quick reception cannot reverse both arms at once.
            float open=Ease(-.23f,-.085f,passClock);
            float across=Ease(-.13f,.073f,passClock);
            float relax=Ease(.056f,.22f,passClock);
            // Hold the balance arm out until the ball leaves the instep.
            // A running pass needs more room than a standing layoff.
            float stride=Ease(1f,5.5f,move);
            float weight=passWeight*.93f;
            float flare=strikeSide ? 17f+17f*open-18f*relax : 24f+(32f+8f*stride)*open-38f*relax;
            float arc=strikeSide ? 41f-51f*across+6f*relax : -19f+44f*across+4f*relax;
            float bend=strikeSide ? 46f+14f*open-15f*relax : 32f-10f*across+16f*relax;
            if(FreeBalance && !cornerPass)
            {
                // Keep the near elbow tucked as the kicking hip comes through.
                // A faster approach still needs a longer counterbalance.
                float delivery=open*(1f-relax);
                flare-=(strikeSide ? 14f-4f*stride : 13f-5f*stride)*delivery;
                bend+=(strikeSide ? 6f : 13f-4f*stride)*delivery;
                if(!strikeSide)
                {
                    float plant=Ease(-PassLead,-.175f,passClock)*(1f-Ease(-.065f,.115f,passClock));
                    plant*=1f-Ease(.18f,.76f,Mathf.Max(press,shield));
                    weight=Mathf.Max(weight,plant);
                    flare=Mathf.Lerp(flare,55f+36f*stride,plant);
                    arc=Mathf.Lerp(arc,-9f+23f*across,plant);
                    bend=Mathf.Lerp(bend,42f-6f*stride,plant);
                    // Lead the plant with the elbow. Let the hand crest before
                    // contact and sweep forward as the striking leg comes through.
                    float peak=Mathf.Lerp(-.13f,-.18f,runningPassLift);
                    float lift=runningPassLift*Ease(-PassLead,peak,passClock)*
                        (1f-Ease(peak+.05f,.012f,passClock))*
                        (1f-Ease(.12f,.62f,Mathf.Max(press,shield)));
                    flare+=54f*lift;
                    arc-=18f*lift;
                    bend-=3f*lift;
                }
            }
            spread=Mathf.Lerp(spread,flare,weight);
            swing=Mathf.Lerp(swing,arc,weight);
            flex=Mathf.Lerp(flex,bend,weight);
            hand=Vector3.Lerp(hand,new Vector3(5f,side*11f,side*4f),weight);
        }
        else if(shotWeight<=.001f)
        {
            float absorb=Mathf.Max(reception*.41f,cushionWeight*.64f);
            bool support=arm==(receiving?1-strikingSide:cushionSupport);
            spread+=absorb*(support?15f:8f);
            swing-=absorb*(support?10f:4f);
            flex+=absorb*5f;

            // The shoulders can prepare before the receiving boot leaves
            // the turf. Hand off to the committed step, then the trap.
            if(FreeBalance && ballAvailable && !preparing && !ApplyingCushion)
            {
                float lead=0f, lift=0f;
                bool planted=support;
                if(SprintTouchActive && (sprintControl || cue==MatchFeed.ContactKind.None))
                {
                    float age=sprintTime-sprintDuration;
                    lead=Ease(-.32f,-.105f,age)*(1f-Ease(0f,.12f,age));
                    // Peak just before the touch, then give the elbow
                    // room to drop as the foot takes the pace off the ball.
                    lift=4f*(1f-Ease(-.105f,0f,age));
                    if(lead>cushionWeight) planted=arm!=sprintFoot;
                }
                else if(sprintFoot<0 && cue==MatchFeed.ContactKind.None &&
                    sprintPreview.AtTime(matchSampleTime) && sprintPreview.tick>sprintEvent &&
                    sprintPreview.point.y<=(sprintControlPreview?.405f:.23f))
                {
                    lead=1f-Ease(.105f,.32f,sprintPreview.remaining);
                    lift=4f;
                }
                float room=1f-Ease(.10f,.60f,Mathf.Max(press,shield));
                float open=room*Mathf.Max(lead,cushionWeight);
                float reach=Mathf.Clamp(47f+lift-spread,0f,(planted?17f:15f)+lift);
                spread+=open*reach;
                // Keep a soft bend as the elbows lift so the hands come
                // up with them, especially on the support side.
                flex+=open*Mathf.Min(reach*.34f,Mathf.Max(0f,72f-flex));
            }
        }
    }

    Vector3 ReleaseDirection()
    {
        var local=transform.InverseTransformDirection(kickReleaseDirection);
        return local.sqrMagnitude>.01f?local.normalized:Vector3.forward;
    }

    void PlaceRelease(ref Vector3 ankle,ref float bootYaw)
    {
        // The ball's launch leaves a mark on the pitch. Carry the boot
        // forward from that mark and into the next stride along its momentum.
        if(!kickReleasePlaced)
        {
            kickReleaseAnkle=transform.TransformPoint(ankle);
            kickReleaseYaw=yaw+bootYaw;
            kickReleasePlaced=true;
        }
        ankle=transform.InverseTransformPoint(kickReleaseAnkle);
        bootYaw=Mathf.DeltaAngle(yaw,kickReleaseYaw);
    }

    static float PassBootYaw(Vector3 direction,int side)
    {
        float aim=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
        float instep=Mathf.DeltaAngle(0,aim+side*74f);
        float around=Ease(96f,165f,Mathf.Abs(instep));
        // An across-body layoff rolls onto the heel or outside of the boot
        // where a full medial strike would require the ankle to turn backwards.
        float outside=Mathf.Clamp(Mathf.DeltaAngle(0,aim+180f),-63f,63f);
        return Mathf.Lerp(Mathf.Clamp(instep,-102f,102f),outside,around);
    }

    Vector3 PassAnkle(Vector3 ball,Vector3 direction,float contactYaw,int side,Vector3 hip)
    {
        Vector3 ankle=InstepAnkle(ball,direction,contactYaw,PassPitch,side);
        return FitKickReach(ankle,ball,direction,contactYaw,PassPitch,side,hip,Femur+Tibia-.006f);
    }

    Vector3 FitKickReach(Vector3 ankle,Vector3 ball,Vector3 direction,float contactYaw,float pitch,int side,Vector3 hip,float reach)
    {
        Vector3 rock=Vector3.up*BootRock(pitch);
        if((ankle+rock-hip).sqrMagnitude<reach*reach) return ankle;

        // Find a reachable point on the shell without changing boot angle.
        // The leg tips toward the nearest surface on an extended pass.
        Vector3 nearest=Vector3.ProjectOnPlane(ball-hip,Vector3.up).normalized;
        float aim=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
        float near=Mathf.Atan2(nearest.x,nearest.z)*Mathf.Rad2Deg;
        float distance=(ankle+rock-hip).sqrMagnitude;
        for(int i=1;i<=6;i++)
        {
            float t=i/6f;
            float angle=Mathf.LerpAngle(aim,near,t)*Mathf.Deg2Rad;
            Vector3 lane=new Vector3(Mathf.Sin(angle),0f,Mathf.Cos(angle));
            Vector3 test=InstepAnkle(ball,lane,contactYaw,pitch,side,.081f*t);
            float length=(test+rock-hip).sqrMagnitude;
            if(length>=distance) continue;
            ankle=test;
            distance=length;
            if(distance<reach*reach) break;
        }
        return ankle;
    }

    void CushionLeg(int side,ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        Vector3 lane=cushionDirection.sqrMagnitude>.01f?cushionDirection:Vector3.forward;
        float contactPitch=CushionPitch;
        Vector3 impact=ReachLeather(strikeLocal,lane,54f,contactPitch,side,out float contactYaw);
        Vector3 hip=transform.InverseTransformPoint(legs[(side+1)/2].upper.position);
        Vector3 rendered=impact+Vector3.up*BootRock(contactPitch);
        if((rendered-hip).sqrMagnitude>(Femur+Tibia-.0005f)*(Femur+Tibia-.0005f))
        {
            // An emergency stretch can still touch on the toe when the full
            // instep is beyond range of the planted leg.
            float toeYaw=Mathf.Clamp(Mathf.Atan2(strikeLocal.x,Mathf.Max(.11f,strikeLocal.z))*Mathf.Rad2Deg,-62,62)+side*17;
            const float toePitch=-11f;
            Vector3 toePose=AnkleAtBall(strikeLocal,toeYaw,toePitch);
            float res=ContactGap(hip,impact,strikeLocal,contactYaw,contactPitch,side);
            float toeGap=ContactGap(hip,toePose,strikeLocal,toeYaw,toePitch,side);
            if(toeGap<res) { impact=toePose; contactYaw=toeYaw; contactPitch=toePitch; }
        }
        // Give with the incoming ball after contact rather than extending the
        // knee through it as on a kick. The landing blends back into the run.
        float absorb=Ease(0,.106f,strikeTime);
        Vector3 ankle=impact-lane*(.124f*absorb)+Vector3.up*(.028f*Mathf.Sin(Mathf.PI*absorb));
        goal=Vector3.Lerp(goal,ankle,cushionWeight);
        pitch=Mathf.Lerp(pitch,Mathf.Lerp(contactPitch,-15f,absorb),cushionWeight);
        footYaw=Mathf.LerpAngle(footYaw,contactYaw,cushionWeight);
    }

    int PlannedStrikeFoot(Vector3 velocity,float cadence)
    {
        float landing=Mathf.Repeat(phase+cadence*plannedIn,1);
        int gaitFoot=landing>.5f?0:1;
        Vector3 predicted=transform.InverseTransformPoint(plannedPoint-velocity*plannedIn);
        if(plannedKick==MatchFeed.ContactKind.Shot || plannedFacing.sqrMagnitude<.01f)
            return Mathf.Abs(predicted.x)>.14f?(predicted.x<0?0:1):gaitFoot;

        float intended=Mathf.Atan2(plannedFacing.x,plannedFacing.z)*Mathf.Rad2Deg;
        float atImpact=Mathf.MoveTowardsAngle(yaw,intended,320f*plannedIn);
        var frame=Quaternion.Inverse(Quaternion.Euler(0f,atImpact,0f));
        predicted=frame*(plannedPoint-plannedRoot)/scale;
        Vector3 direction=frame*plannedDirection;
        if((plannedKick==MatchFeed.ContactKind.CornerKick && cornerLofted) || preparedPassLofted)
            return Mathf.Abs(predicted.x)>.095f ? (predicted.x<0?0:1) : gaitFoot;
        bool receivingSoon=approachFoot>=0 && reception>.23f && approachIn>.021f &&
            approachIn<plannedIn-.042f && contactLocal.sqrMagnitude>1.18f;
        if(!receivingSoon && Mathf.Abs(predicted.x)>.13f) return predicted.x<0?0:1;

        // On a centered ball, prefer the foot already in swing. A long reach
        // can favor the other instep even when both feet have time to arrive.
        Vector3 leftHip=new Vector3(-.054f,.873f,.018f);
        Vector3 rightHip=new Vector3(.054f,.873f,.018f);
        float left=(PassAnkle(predicted,direction,PassBootYaw(direction,-1),-1,leftHip)+
            Vector3.up*BootRock(PassPitch)-leftHip).magnitude;
        float right=(PassAnkle(predicted,direction,PassBootYaw(direction,1),1,rightHip)+
            Vector3.up*BootRock(PassPitch)-rightHip).magnitude;
        if(receivingSoon && (approachFoot==0?left:right)<Femur+Tibia-.002f)
            return approachFoot;
        if(Mathf.Abs(predicted.x)>.13f) return predicted.x<0?0:1;
        if(Mathf.Max(left,right)>Femur+Tibia-.024f && Mathf.Abs(left-right)>.023f)
            return left<right?0:1;
        return gaitFoot;
    }

    void PlanKickPlant(Vector3 ground,Vector3 velocity)
    {
        bool shooting=plannedKick==MatchFeed.ContactKind.Shot;
        bool corner=plannedKick==MatchFeed.ContactKind.CornerKick;
        bool delivery=corner || preparedPassLofted;
        int side=supportFoot*2-1;
        var boot=legs[supportFoot].end;
        kickPlantStart=boot.position;
        kickPlantStartYaw=Mathf.Atan2(boot.forward.x,boot.forward.z)*Mathf.Rad2Deg;
        var local=transform.InverseTransformDirection(boot.forward);
        kickPlantStartPitch=Mathf.Atan2(-local.y,new Vector2(local.x,local.z).magnitude)*Mathf.Rad2Deg;
        kickPlantVelocity=Vector3.zero;
        if(!keeper && kickPlantStart.y>scale*(Ankle+.032f) && sprintStepSeconds>.001f)
            kickPlantVelocity=Vector3.ClampMagnitude((sprintAnkles[supportFoot]-sprintLastAnkles[supportFoot])/sprintStepSeconds,7f);
        kickPlantLead=plannedIn;
        kickPlantLanding=-Mathf.Min(delivery?.075f:shooting?.060f:.056f,plannedIn*.30f);
        kickPlantKind=plannedKick;

        Vector3 atImpact=plannedFacing.sqrMagnitude>.01f?plannedRoot:ground+velocity*plannedIn;
        Vector3 facing=plannedFacing.sqrMagnitude>.01f?plannedFacing:transform.forward;
        // A striker can still be looking across the box at impact. Place the
        // support foot to the side of the run, clear of the rolling ball.
        if(shooting && !AtlasFootwork && !keeper && !official)
        {
            Vector3 lane=Vector3.ProjectOnPlane(atImpact-ground,Vector3.up).normalized;
            float forward=Vector3.Dot(lane,Vector3.ProjectOnPlane(plannedPoint-atImpact,Vector3.up).normalized);
            float follow=Ease(3.8f,5.75f,velocity.magnitude/scale)*Ease(.35f,.83f,forward);
            facing=Quaternion.AngleAxis(Vector3.SignedAngle(facing,lane,Vector3.up)*follow,Vector3.up)*facing;
        }
        Vector3 line=plannedDirection.sqrMagnitude>.01f?plannedDirection:facing;
        Vector3 across=new Vector3(facing.z,0,-facing.x);
        Vector3 offset=plannedPoint-atImpact;
        offset.y=0;
        // Load the stance leg before the strike. Move the pelvis within
        // the stride, keeping the simulation root and ball untouched.
        deliveryTransfer=Vector3.zero;
        if((corner || livePose) && !AtlasFootwork && !official)
        {
            float distance=offset.magnitude/scale;
            float travel=corner ? Mathf.Clamp(distance-.71f,0f,.215f) :
                Mathf.Clamp(distance-.67f,0f,.365f+.052f*Ease(1.30f,1.43f,distance));
            deliveryTransfer=(offset.normalized-Vector3.up*.14f)*travel;
        }
        float depth=delivery?.21f:shooting?.30f:.23f;
        float reach=delivery?.31f:shooting?Mathf.Lerp(.24f,.13f,Ease(3f,6.6f,move)):.22f;
        kickPlant=atImpact+Vector3.ClampMagnitude(offset-line*(depth*scale),reach*scale)
            +across*(side*(delivery?.188f:shooting?.183f:.165f)*scale);
        kickPlant.y=ground.y+Ankle*scale;
        float heading=Mathf.Atan2(facing.x,facing.z)*Mathf.Rad2Deg;
        float aimed=Mathf.Atan2(line.x,line.z)*Mathf.Rad2Deg;
        kickPlantYaw=heading+Mathf.Clamp(Mathf.DeltaAngle(heading,aimed),-62f,62f)*.70f+side*8f;
        Vector3 mark=transform.InverseTransformPoint(kickPlant);
        float plantAim=Mathf.DeltaAngle(yaw,kickPlantYaw);
        Vector3 predictedBall=transform.InverseTransformPoint(plannedPoint);
        Vector3 outside=transform.InverseTransformDirection(across*side);
        var (retreat,_)=BootBallShift(mark,predictedBall,plantAim,0f,supportFoot,outside);
        if(!keeper && !official && !AtlasFootwork && ballAvailable && worldBall.y<.27f && plannedPoint.y<.27f)
        {
            // The stance boot lands before release. Leave room for the
            // rolling ball on its way to the final mark as well as at impact.
            Vector3 rollingFrom=transform.InverseTransformPoint(worldBall);
            float window=Mathf.Min(plannedIn,-kickPlantLanding+.044f);
            for(int i=1;i<=3;i++)
            {
                Vector3 onApproach=Vector3.Lerp(predictedBall,rollingFrom,window*i/(3f*plannedIn));
                var (room,_)=BootBallShift(mark,onApproach,plantAim,0f,supportFoot,outside);
                retreat=Mathf.Max(retreat,room);
            }
        }
        kickPlant=transform.TransformPoint(mark+outside*Mathf.Min(retreat,.21f));
        hasKickPlant=true;
    }

    Vector3 KickBodyTransfer()
    {
        if(!hasKickPlant) return Vector3.zero;
        float clock=preparing?-plannedIn:strikeTime;
        bool shooting=kickPlantKind==MatchFeed.ContactKind.Shot;
        bool crossing=LoftedPlant || (kickPlantKind==MatchFeed.ContactKind.CornerKick && cornerLofted);
        float approach=crossing && FreeBalance ? .13f : .085f;
        float weight=Ease(kickPlantLanding-approach,-.019f,clock)*
            (1-Ease(crossing?.065f:shooting?.048f:.027f,crossing?.22f:shooting?.19f:.125f,clock));
        // Absorb the plant underneath the pelvis. A quick side-foot pass has
        // less loading and forward transfer than a full instep strike.
        var step=transform.InverseTransformPoint(kickPlant);
        var plane=new Vector3(step.x,0f,step.z);
        float amplitude=crossing?.072f:shooting?.076f:FreeBalance?.052f:.038f;
        var transfer=(Vector3.ClampMagnitude(plane*.24f,amplitude)-Vector3.up*(crossing?.031f:shooting?.029f:.016f))*weight;
        if(cornerPass || livePose)
        {
            float stepIn=Ease(-Mathf.Min(kickPlantLead,.34f),-.025f,clock)*(1f-Ease(.044f,.325f,clock));
            transfer+=transform.InverseTransformDirection(deliveryTransfer)*stepIn;
        }
        return transfer;
    }

    void PoseKickPlant(bool cushion,ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        bool shooting=kickPlantKind==MatchFeed.ContactKind.Shot;
        bool crossing=LoftedPlant || (kickPlantKind==MatchFeed.ContactKind.CornerKick && cornerLofted);
        float clock=preparing?-plannedIn:strikeTime;
        float aim=Mathf.DeltaAngle(yaw,kickPlantYaw);
        if(clock<kickPlantLanding)
        {
            float span=kickPlantLead+kickPlantLanding;
            float t=Mathf.InverseLerp(-kickPlantLead,kickPlantLanding,clock);
            float lift=16*t*t*(1-t)*(1-t);
            // Bring the sole down progressively without handing a distant
            // plant back to the running gait before it is in reach.
            if(LoftedPlant && FreeBalance)
                lift*=1f-.76f*Ease(.35f,.86f,t);
            Vector3 ankle=Vector3.Lerp(kickPlantStart,kickPlant,Ease(0,1,t))
                +kickPlantVelocity*(span*t*(1-t)*(1-t));
            ankle.y+=(crossing?.094f:shooting?.103f:.072f)*scale*lift;
            aim=Mathf.DeltaAngle(yaw,Mathf.LerpAngle(kickPlantStartYaw,kickPlantYaw,Ease(0,1,t)));
            float tilt=Mathf.Lerp(kickPlantStartPitch,0f,Ease(0,1,t))-10f*lift*t;
            Vector3 local=transform.InverseTransformPoint(ankle);
            local.y=Mathf.Max(local.y,-AthleteAppearance.BootBottom(tilt)+.001f/scale);
            float motion=cushion?Ease(.012f,.105f,strikeTime):1f;
            goal=Vector3.Lerp(goal,local-Vector3.up*BootRock(tilt),motion);
            pitch=Mathf.Lerp(pitch,tilt,motion);
            footYaw=Mathf.LerpAngle(footYaw,aim,motion);
            return;
        }

        Vector3 anchor=transform.InverseTransformPoint(kickPlant);
        float toe=Ease(.035f,crossing?.21f:shooting?.18f:.145f,clock);
        float tiltOff=(crossing?24f:shooting?25f:18f)*toe;
        anchor+=Quaternion.Euler(0,aim,0)*ForefootStud-Quaternion.Euler(tiltOff,aim,0)*ForefootStud;
        anchor.y=Mathf.Max(anchor.y,-AthleteAppearance.BootBottom(tiltOff)+.001f/scale)-BootRock(tiltOff);
        float leave=Mathf.Lerp(.097f,.051f,Ease(2.4f,6.4f,move));
        if(crossing) leave+=.025f;
        float release=1f-Ease(leave,leave+(crossing?.16f:shooting?.16f:.135f),clock);
        float horizontal=new Vector2(anchor.x,anchor.z).magnitude;
        // A mark ahead of a running passer or shooter is still being approached.
        // Fading back to the gait here pulls the foot off its landing arc.
        float leaving=Ease(.46f,.73f,horizontal);
        if(clock<0f && !AtlasFootwork && !keeper && !official)
            leaving*=1f-Ease(3.8f,5.75f,move)*Ease(.12f,.46f,Vector3.Dot(anchor,localTravel));
        plantWeight=release*(1f-leaving);
        if(!keeper && !official && !AtlasFootwork)
        {
            // Carry an unloaded boot forward before the first full recovery
            // step, keeping the ball-contact plant and toe roll fixed.
            float pickup=Ease(.052f,.183f,clock)*Ease(3.1f,5.75f,move);
            anchor+=(localTravel*Mathf.Min(.24f,move*.046f)+Vector3.up*.053f)*pickup;
        }
        if(cushion) plantWeight*=Ease(.012f,.108f,strikeTime);
        goal=Vector3.Lerp(goal,anchor,plantWeight);
        pitch=Mathf.Lerp(pitch,tiltOff,plantWeight);
        footYaw=Mathf.LerpAngle(footYaw,aim,plantWeight);
    }

    void PoseContact(int i,float strike,float k,ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        int side=i*2-1;
        bool shotLeg=shotWeight>.0001f && i==shotFoot;
        bool passLeg=passWeight>.0001f && i==passFoot;
        bool sprintReception=SprintTouchActive && receiving;
        bool cushionLeg=cushionWeight>.0001f && i==strikingSide && hasStrikeTarget && (!shotLeg || shotClock<-.07f) && !sprintReception;
        bool kickStep=i==supportFoot && hasKickPlant && (preparing || !receiving);

        // Start the next pass from the receiving stance. The boot may be
        // coming off the ball or leaving its current plant to make the pass.
        if(cushionLeg) CushionLeg(side,ref goal,ref footYaw,ref pitch);
        if(shotLeg)
        {
            float handoff=cushionLeg?Ease(.010f,.127f,strikeTime):1f;
            ShotLeg(i,shotWeight*handoff,ref goal,ref footYaw,ref pitch);
        }
        if(!shotLeg && !kickStep && !cushionLeg && i==cushionSupport)
            CushionSupportStep(ref goal,ref footYaw,ref pitch);
        if(passLeg)
        {
            if(cornerPass) DeliveryLeg(side,passWeight,ref goal,ref footYaw,ref pitch);
            else
            {
                float receive=passClock<0 && approachFoot==i ?
                    Ease(.21f,.58f,reception)*(1-Ease(plannedIn-.018f,plannedIn+.045f,approachIn)) : 0f;
                // Once the player takes possession, ApproachBall gives the
                // leg back to the running cycle. For a first-time pass from
                // that same boot, keep the visible reception instead of
                // blending from a stride that may now be behind the hips.
                if(!AtlasFootwork && receive>.001f && !cushionLeg &&
                    plannedIn<.13f && approachIn<.012f && sprintStepSeconds>0f)
                {
                    float hold=receive*Ease(.13f,.069f,plannedIn);
                    var last=transform.InverseTransformPoint(sprintAnkles[i]);
                    goal=Vector3.Lerp(goal,last,hold);
                    receive*=Ease(.001f,.09f,plannedIn);
                }
                if(cue==MatchFeed.ContactKind.StandingTackle && !AtlasFootwork)
                {
                    // A recovered ball can already have an outlet scheduled.
                    // Hand off the reaching step as the passing boot swings.
                    receive*=Ease(.016f,.132f,plannedIn);
                }
                float handoff=passClock<0 && cushionLeg ? 1-Ease(.006f,.086f,strikeTime) : receive;
                float weight=passWeight*(1-handoff);
                if(loftedPass) DeliveryLeg(side,weight,ref goal,ref footYaw,ref pitch);
                else PassLeg(side,weight,handoff>.001f,ref goal,ref footYaw,ref pitch);
                if(passClock>0f && passDrive>0f && FreeBalance)
                    ExtendPassingLeg(ref goal,ref pitch);
            }
        }
        if(kickStep)
        {
            PoseKickPlant(cushionLeg,ref goal,ref footYaw,ref pitch);
            // After a challenge the carrier can win the ball back with
            // the support foot just before passing. Bring the instep to
            // that confirmed touch before transferring weight to the plant.
            if(!AtlasFootwork && preparing && cushionWeight<.01f && IsFootPass(plannedKick) &&
                recoveryTouchIn>0f && recoveryTouchIn<.115f && plannedIn-recoveryTouchIn>.095f &&
                tackleLoss.valid && contactLocal.y<.23f && contactLocal.sqrMagnitude<.82f)
            {
                var lane=new Vector3(contactLocal.x,0f,Mathf.Max(.05f,contactLocal.z)).normalized;
                var reach=ReachLeather(contactLocal,lane,54f,CushionPitch,side,out float open);
                float step=Ease(.115f,0f,recoveryTouchIn)*Ease(-.29f,-.095f,contactLocal.x*side);
                goal=Vector3.Lerp(goal,reach,step);
                footYaw=Mathf.LerpAngle(footYaw,open,step);
                pitch=Mathf.Lerp(pitch,CushionPitch,step);
            }
        }
        if(preparing && !shotLeg && !kickStep && !passLeg && !cushionLeg)
        {
            // At sprint speed the release point may still be several strides
            // ahead. Stage the backswing relative to the advancing pelvis.
            bool shooting=plannedKick==MatchFeed.ContactKind.Shot;
            Vector3 direction=swingDirection.sqrMagnitude>.01f?swingDirection.normalized:Vector3.forward;
            Vector3 projected=transform.InverseTransformPoint(plannedPoint)-localTravel*(move*plannedIn);
            float kickYaw=ReleaseYaw(direction,side,shooting);
            Vector3 impact=ReleaseAnkle(projected,direction,kickYaw,side,shooting);
            if(i==plannedFoot)
            {
                Vector3 cocked=new Vector3(side*.17f,Ankle+(shooting?.38f:.21f),0)-direction*(shooting?.37f:.23f);
                Vector3 target=Vector3.Lerp(impact,cocked,backswing);
                footYaw=Mathf.LerpAngle(footYaw,kickYaw,load*(1-backswing*.72f));
                goal=Vector3.Lerp(goal,target,load);
                pitch=Mathf.Lerp(pitch,backswing*(shooting?45:28),load);
            }
            else
            {
                Vector3 step=impact+new Vector3(side*.20f,0,0)-direction*.10f;
                step.x=side*Mathf.Clamp(side*step.x,.10f,.33f);
                step.z=Mathf.Clamp(step.z,-.40f,.46f);
                step.y=Ankle;
                goal=Vector3.Lerp(goal,step,load*(1-Mathf.InverseLerp(.28f,.88f,projected.magnitude))*.74f);
            }
        }
        if(!shotLeg && !kickStep && !passLeg && !cushionLeg && !sprintReception && strike>0 && (!preparing || (receiving && i!=plannedFoot)))
        {
            float follow=Mathf.Sin(Mathf.PI*Mathf.Pow(Mathf.Clamp01(k),receiving?1f:.61f));
            Vector3 target;
            if(hasStrikeTarget)
            {
                float direction=Mathf.Atan2(strikeLocal.x,Mathf.Max(.11f,strikeLocal.z))*Mathf.Rad2Deg;
                float contactYaw=receiving?Mathf.Clamp(direction,-62,62)+side*17:ReleaseYaw(swingDirection,side,shotStrike);
                footYaw=Mathf.Lerp(footYaw,contactYaw,strike);
                target=receiving?AnkleAtBall(strikeLocal,footYaw,-11f):ReleaseAnkle(strikeLocal,swingDirection,footYaw,side,shotStrike);
                if(receiving) target.z-=follow*.085f;
                else target+=(swingDirection*(.18f+.18f*strikeStrength)+new Vector3(-side*.045f,.12f+.29f*strikeStrength,0))*follow;
            }
            else target=new Vector3(side*.11f,Ankle+.05f+follow*.23f,.25f+.13f*follow);
            goal=Vector3.Lerp(goal,target,strike);
            pitch=Mathf.Lerp(pitch,(receiving?-11:6)-follow*24,strike);
        }
        float kickClock=shotLeg || (kickStep && kickPlantKind==MatchFeed.ContactKind.Shot) ? shotClock : passClock;
        bool settlingTouch=cushionLeg && strikeTime<.0085f;
        bool onRelease=(shotLeg || passLeg) && Mathf.Abs(kickClock)<=.001f;
        if((shotLeg || passLeg || kickStep) && !settlingTouch && !onRelease && ballAvailable && contactLocal.y<.52f)
            goal=KeepKickBootClear(i,goal,footYaw,pitch);
        PoseSprintTouch(i,ref goal,ref footYaw,ref pitch);
    }

    void ExtendPassingLeg(ref Vector3 ankle,ref float pitch)
    {
        // Let the shin travel on after the knee slows. Follow the outgoing
        // ball across the support side, with a shorter arc for cutbacks.
        var line=ReleaseDirection();
        float reach=passDrive*Ease(-.28f,.42f,line.z)*
            Ease(.012f,loftedPass?.134f:.112f,passClock)*
            (1f-Ease(loftedPass?.110f:.158f,loftedPass?.34f:.30f,passClock));
        if(reach<=0f) return;
        var hip=transform.InverseTransformPoint(legs[passFoot].upper.position);
        var sweep=Vector3.Lerp(line,Vector3.forward,.56f)*(loftedPass?.135f:.156f);
        sweep.x-=(2*passFoot-1)*.038f;
        sweep.y=loftedPass?.022f:.041f;
        // Keep a little flex at maximum extension, even on a long step.
        float room=FootRoom(ankle-hip,sweep,femur+tibia-.018f);
        ankle+=sweep*(reach*room);
        pitch+=9f*reach;
    }

    Vector3 KeepKickBootClear(int foot,Vector3 goal,float angle,float pitch)
    {
        float rock=BootRock(pitch);
        float floor=-AthleteAppearance.BootBottom(pitch)+.001f/scale;
        goal.y=Mathf.Max(goal.y,floor-rock);
        Vector3 drawn=goal+Vector3.up*rock;
        if((drawn-contactLocal).sqrMagnitude>.42f*.42f) return goal;

        Vector3 hip=transform.InverseTransformPoint(legs[foot].upper.position);
        float reach=Femur+Tibia-Mathf.Lerp(.0005f,.009f,shotWeight);
        drawn=hip+Vector3.ClampMagnitude(drawn-hip,reach);
        Vector3 away=Vector3.ProjectOnPlane(drawn-contactLocal,Vector3.up).normalized;
        if(away.sqrMagnitude<.01f) away=Vector3.right*(foot*2-1);
        var (retreat,lift)=BootBallShift(drawn,contactLocal,angle,pitch,foot,away);
        if(retreat==0f) return goal;

        Vector3 lateral=drawn+away*retreat;
        drawn=retreat<lift*.82f && (lateral-hip).sqrMagnitude<reach*reach ? lateral:drawn+Vector3.up*lift;
        return drawn-Vector3.up*rock;
    }

    (float retreat,float lift) BootBallShift(Vector3 ankle,Vector3 ball,float angle,float pitch,int foot,Vector3 away)
        => BootBallShift(ankle,ball,Quaternion.Euler(pitch,angle,0f),foot,away,.11f/scale);

    (float retreat,float lift) BootBallShift(Vector3 ankle,Vector3 ball,Quaternion rotation,int foot,Vector3 away,float radius)
    {
        Vector3 delta=ankle-ball;
        if(delta.sqrMagnitude>.42f*.42f) return (0f,0f);
        float horizontal=0f, vertical=0f;
        bool overlaps=false;
        foreach(var point in BootContactSamples[foot])
        {
            Vector3 p=delta+rotation*point;
            overlaps|=p.sqrMagnitude<radius*radius;
            float side=Vector3.Dot(p,away);
            float along=radius*radius-(p.sqrMagnitude-side*side);
            if(along>0f) horizontal=Mathf.Max(horizontal,Mathf.Sqrt(along)-side);
            float up=radius*radius-(p.x*p.x+p.z*p.z);
            if(up>0f) vertical=Mathf.Max(vertical,Mathf.Sqrt(up)-p.y);
        }
        return overlaps?(horizontal+.0005f,vertical+.0005f):(0f,0f);
    }

    static float ReleaseYaw(Vector3 direction,int side,bool shooting)
    {
        float aim=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
        float open=shooting?side*29:side*74;
        return Mathf.Clamp(Mathf.DeltaAngle(0,aim+open),-112,112);
    }

    Vector3 ReleaseAnkle(Vector3 ball,Vector3 direction,float footYaw,int side,bool shooting)
    {
        if(shooting)
        {
            // The pitched, slightly opened boot hits on the inside of the
            // laces. Solve sphere contact at that patch above the toe studs.
            Vector3 line=direction.sqrMagnitude>.01f?direction.normalized:Vector3.forward;
            Vector3 right=new Vector3(line.z,0,-line.x);
            Vector3 leather=Quaternion.Euler(ShotPitch,footYaw,0)*new Vector3(-side*.058f,-.047f,.135f);
            float height=Mathf.Max(Ankle,ball.y-.014f);
            float ankleHeight=height+Mathf.Sin(ShotPitch*Mathf.Deg2Rad)*.166f;
            float vertical=ball.y-ankleHeight-leather.y;
            float sideways=side*.055f+Vector3.Dot(right,leather);
            float radius=.11f/scale;
            float along=Mathf.Sqrt(Mathf.Max(0,radius*radius-vertical*vertical-sideways*sideways));
            Vector3 shotAnkle=ball+right*(side*.055f)-line*(along+Vector3.Dot(line,leather));
            shotAnkle.y=height;
            shotAnkle=SeatBootOnBall(shotAnkle,ball,line,Quaternion.Euler(ShotPitch,footYaw,0),ShotPitch,side,0f);
            Vector3 hip=transform.InverseTransformPoint(legs[(side+1)/2].upper.position);
            return FitKickReach(shotAnkle,ball,line,footYaw,ShotPitch,side,hip,Femur+Tibia-.009f);
        }
        // A pass contacts the medial forefoot. Rotate the boot outwards and
        // place its inner leather panel on the near surface of the ball.
        var instep=Quaternion.Euler(0,footYaw,0)*new Vector3(-side*.053f,-.045f,.133f);
        Vector3 ankle=ball-direction*(.11f/scale)-instep;
        ankle.y=Mathf.Max(Ankle,ankle.y);
        return ankle;
    }

    static Vector3[] BuildBootContactSamples(int side)
    {
        var points=new Vector3[AthleteAppearance.BootColumns*AthleteAppearance.BootRows];
        for(int row=0;row<AthleteAppearance.BootRows;row++)
        for(int column=0;column<AthleteAppearance.BootColumns;column++)
            points[row*AthleteAppearance.BootColumns+column]=AthleteAppearance.BootUpper(side,column,row);
        return points;
    }

    static float BootRock(float pitch)
    {
        float sin=Mathf.Sin(pitch*Mathf.Deg2Rad);
        return sin>0?sin*.166f:-sin*.055f;
    }

    float ContactGap(Vector3 hip,Vector3 ankle,Vector3 ball,float footYaw,float pitch,int side)
    {
        Vector3 capped=hip+Vector3.ClampMagnitude(ankle+Vector3.up*BootRock(pitch)-hip,Femur+Tibia-.0005f);
        Vector3 center=Quaternion.Inverse(Quaternion.Euler(pitch,footYaw,0))*(ball-capped);
        float best=float.PositiveInfinity;
        foreach(var vertex in BootContactSamples[(side+1)/2]) best=Mathf.Min(best,(vertex-center).sqrMagnitude);
        return Mathf.Abs(Mathf.Sqrt(best)-.11f/scale);
    }

    Vector3 ReachLeather(Vector3 ball,Vector3 direction,float opening,float pitch,int side,out float footYaw)
    {
        const float limit=Femur+Tibia-.007f;
        Vector3 hip=transform.InverseTransformPoint(legs[(side+1)/2].upper.position);
        float aim=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
        footYaw=Mathf.Clamp(Mathf.DeltaAngle(0,aim+side*opening),-112f,112f);
        Vector3 ankle=InstepAnkle(ball,direction,footYaw,pitch,side);
        Vector3 rock=Vector3.up*BootRock(pitch);
        float reach=(ankle+rock-hip).magnitude;
        if(reach<=limit) return ankle;

        // Longer reaches play with the front edge of the boot. At sharp
        // lay-offs the foot sweeps around the ball while the ball keeps its
        // commanded lane. Avoid letting the knee's reach clamp pull the
        // boot through the sphere.
        Vector3 away=ball-hip;
        float towardBall=Mathf.Atan2(away.x,away.z)*Mathf.Rad2Deg;
        float tension=Ease(limit-.008f,limit+.074f,reach);
        float lift=opening<60f?.106f:.043f;
        for(int step=1;step<=3;step++)
        {
            float t=Mathf.Clamp01(step*tension);
            float nearAim=Mathf.LerpAngle(aim,towardBall,t);
            float radians=nearAim*Mathf.Deg2Rad;
            Vector3 normal=new Vector3(Mathf.Sin(radians),0,Mathf.Cos(radians));
            float yaw=Mathf.Clamp(Mathf.DeltaAngle(0,nearAim+side*Mathf.Lerp(opening,12f,t)),-112f,112f);
            Vector3 attempt=InstepAnkle(ball,normal,yaw,pitch,side,lift*t);
            float distance=(attempt+rock-hip).magnitude;
            if(distance<reach) { ankle=attempt; reach=distance; footYaw=yaw; }
            if(reach<=limit) break;
        }
        if(reach>limit && opening<60f)
        {
            // In a full extension, the toe gets the last touch from above
            // the near hemisphere rather than making a second phantom step.
            Vector3 normal=(ball-hip).normalized;
            float yaw=Mathf.Clamp(Mathf.DeltaAngle(0,towardBall+side*6f),-112f,112f);
            Vector3 attempt=InstepAnkle(ball,normal,yaw,pitch,side,0,true);
            if((attempt+rock-hip).magnitude<reach && attempt.y>=Ankle)
            {
                ankle=attempt;
                footYaw=yaw;
            }
        }
        return ankle;
    }

    Vector3 InstepAnkle(Vector3 ball,Vector3 direction,float footYaw,float pitch,int side,float lift=0,bool toe=false)
    {
        Quaternion rotation=Quaternion.Euler(pitch,footYaw,0);
        var instep=rotation*(toe?new Vector3(-side*.015f,-.055f,.169f):new Vector3(-side*.052f,-.047f,.111f));
        Vector3 ankle=ball-Vector3.ProjectOnPlane(instep,direction);
        if(!toe) ankle.y=Mathf.Max(Ankle,ball.y-.030f)+lift;
        return SeatBootOnBall(ankle,ball,direction,rotation,pitch,side,.11f/scale+Vector3.Dot(direction,instep));
    }

    Vector3 SeatBootOnBall(Vector3 ankle,Vector3 ball,Vector3 direction,Quaternion rotation,float pitch,int side,float fallback)
    {
        Vector3 offset=ankle-ball+Vector3.up*BootRock(pitch);
        float radius=.11f/scale;
        float setback=float.NegativeInfinity;
        // Solve sphere contact against the same leather shell that is drawn.
        foreach(var vertex in BootContactSamples[(side+1)/2])
        {
            Vector3 point=offset+rotation*vertex;
            float depth=Vector3.Dot(point,direction);
            float crossSection=radius*radius-Mathf.Max(0,point.sqrMagnitude-depth*depth);
            if(crossSection>=0) setback=Mathf.Max(setback,depth+Mathf.Sqrt(crossSection));
        }
        if(float.IsNegativeInfinity(setback)) setback=fallback;
        return ankle-direction*(setback+.0006f);
    }

    Vector3 AnkleAtBall(Vector3 ball,float footYaw,float toePitch=0)
    {
        // The toe pad contacts below the ball's equator. Use the sphere
        // cross-section at its actual height, including the rocking sole.
        float ankleY=Mathf.Max(Ankle,ball.y-.014f);
        float pitch=toePitch*Mathf.Deg2Rad;
        float roll=Mathf.Max(0,Mathf.Sin(pitch))*.166f+Mathf.Max(0,-Mathf.Sin(pitch))*.055f;
        var toe=Quaternion.Euler(toePitch,footYaw,0)*new Vector3(0,-.050f,.182f);
        float vertical=ball.y-ankleY-roll-toe.y;
        float radius=.11f/scale;
        float horizontal=Mathf.Sqrt(Mathf.Max(0,radius*radius-vertical*vertical));
        var forward=Quaternion.Euler(0,footYaw,0)*Vector3.forward;
        return new Vector3(ball.x-toe.x,ankleY,ball.z-toe.z)-forward*horizontal;
    }

}
