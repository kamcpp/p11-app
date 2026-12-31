using UnityEngine;

/// <summary>Presentation-only, distance-aware football rig driven by the authoritative match pose.</summary>
public sealed partial class FootballerVisual : MonoBehaviour
{
    internal const float Femur=.442f, Tibia=.427f;
    const float HipSpacing=.101f, Ankle=.092f;
    float femur=Femur, tibia=Tibia;
    static readonly Vector3 HeelStud=new Vector3(0,-.0895f,-.041f);
    static readonly Vector3 ForefootStud=new Vector3(0,-.0895f,.139f);
    static Material kit;
    static readonly int SquadFaceIndex = Shader.PropertyToID("_SquadFaceIndex");
    static readonly int DoruvaLikeness = Shader.PropertyToID("_DoruvaLikeness");
    static readonly int RefinedKit = Shader.PropertyToID("_RefinedKit");
    static readonly int KitNumber = Shader.PropertyToID("_KitNumber");
    static readonly int DarkKitNumber = Shader.PropertyToID("_DarkKitNumber");
    static Texture2D doruvaSkin;
    sealed class Limb { public Transform upper,lower,end; }
    Transform hips,chest,neck,head;
    float upperArmLength=.312f,forearmLength=.260f;
    readonly Limb[] legs = {new Limb(),new Limb()};
    readonly Limb[] arms = {new Limb(),new Limb()};
    Mesh geometry;
    SkinnedMeshRenderer skinRenderer;
    SkinnedMeshRenderer authoredKitRenderer;
    int jerseyTrail, jerseyLeft, jerseyRight, eyeBlink;
    readonly int[] bootFlex = new int[2];
    readonly float[] bootPressure = new float[2];
    float jerseyLag, jerseyBillow;
    float lastBlink;
    static readonly int StudioGaze=Shader.PropertyToID("_StudioGaze");
    MaterialPropertyBlock studioProperties;
    Vector2 gaze;
    int exertion=-1;
    bool keeper, official, posed;

    /// <summary>The shirt's color it wears, and whether it is a keeper (P11: the circle under it in its side's color,
    /// kam: "the color of the circle on the ground is not red, the color of the team").</summary>
    public Color ShirtColor { get; private set; } = Color.white;
    public bool IsKeeper { get; private set; }
    float scale, phase, wind, move, lastContact, lastShot;
    bool wallMember;
    float wallLift, wallBrace;
    float strikeTime=10, strikeStrength;
    float saveTime=10, saveSide;
    internal float StridePhase => phase;
    float releaseReach=float.PositiveInfinity;
    internal bool PassWithLeft(bool preparingPass) => (preparingPass ? plannedFoot : strikingSide) == 0;
    int strikingSide;
    Vector3 localTravel=Vector3.forward;
    float yaw, pivot, braking, cornering, reception, startPhase, startWind;
    Vector3 previousVelocity, arrivalLocal, brakeTransfer, runAcceleration;
    struct FootPlant
    {
        public bool planted, swingTracked, hasFootprint, hasSoleSample;
        public Vector3 worldPosition, liftOffset, swingPosition;
        public Vector3 footprintHeel, footprintForward, lastHeel, lastToe;
        public float groundYaw, yawOffset, cyclePhase, cycleStance;
        public bool wasLoaded, lifting, liftFromToe;
        public Vector3 releaseMark;
        public float releaseAge;
    }
    readonly FootPlant[] plants = new FootPlant[2];
    struct LegGoal
    {
        public Vector3 ankle;
        public Quaternion boot;
        public float supportWeight, floorY, pressure, groundContact, contactLock, mocapWeight;
        public float pivotStep;
    }
    readonly LegGoal[] legGoals = new LegGoal[2];
    float stanceLoad;
    MatchFeed.ContactKind cue, previousCue;
    Vector3 worldBall, previousBall, contactPoint, contactLocal, strikeLocal;
    float cueAge=-1, previousAge=-1;
    bool ballAvailable, previousBallAvailable, cutContext, hasStrikeTarget, receiving, shotStrike;
    float grip, attention, gazeYaw, runningGlance;
    partial void ApplyGoalAttempt(bool reset);

    /// <summary>Heel and forefoot stud positions for the pitch contact shadows.</summary>
    public void GetSolePoints(int foot,out Vector3 heel,out Vector3 toe)
    {
        var ankle=legs[foot].end;
        heel=ankle.TransformPoint(HeelStud);
        toe=ankle.TransformPoint(ForefootStud);
    }

    static float Damp(float speed,float dt) => 1-Mathf.Exp(-speed*dt);

    static float ShoulderGlance(float angle,float range)
    {
        // Sides are equally far away at the back. Let that sight line go before
        // the angle wraps so the head follows one continuous movement.
        return Mathf.Clamp(angle,-range,range)*(1f-Ease(106f,174f,Mathf.Abs(angle)));
    }

    Vector3 driveLeanWorld, duelDirectionWorld;
    float duelDistance;
    /// <summary>It looks away from the ball, and where (P11 ADR-0302, ADR-0368).</summary>
    bool lookingAway;
    Vector3 lookAway;

    void UpdateRunningGlance(float intentYaw,float targetYaw,Vector3 velocity,bool possession,bool reset,float dt)
    {
        float difference=Mathf.DeltaAngle(targetYaw,intentYaw);
        float target=.72f*Mathf.Clamp(difference,-62f,62f);
        bool freeLooking=!keeper && !official && !AtlasFootwork && !possession &&
            !preparing && !SprintTouchActive && contactLocal.sqrMagnitude>16f;
        if(freeLooking && velocity.sqrMagnitude>.16f)
        {
            float travelYaw=Mathf.Atan2(velocity.x,velocity.z)*Mathf.Rad2Deg;
            float shoulderAngle=Mathf.Abs(Mathf.DeltaAngle(travelYaw,intentYaw));
            target*=1f-Ease(106f,174f,shoulderAngle);
        }
        // In the last few strides the ball can cross the runner's line
        // while the feed still points toward a previous passing option.
        if(ballAvailable && !keeper && !official && !AtlasFootwork && !ReactingToFoul)
        {
            Vector3 local=transform.InverseTransformPoint(worldBall);
            float range=new Vector2(local.x,local.z).magnitude;
            float bearing=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
            float track=Ease(3.1f,5.25f,velocity.magnitude/scale)*Ease(.25f,.72f,range)*
                (1f-Ease(freeLooking?11f:3f,freeLooking?18f:5f,range));
            float look=ShoulderGlance(bearing,62f);
            target=Mathf.Lerp(target,Mathf.Clamp(look-gazeYaw,-51f,51f),track);
        }
        // looking away from the ball: its head turned where it looks, as far as a shoulder glance goes
        if(lookingAway && lookAway.sqrMagnitude>.01f && !official)
        {
            Vector3 local=transform.InverseTransformDirection(lookAway);
            target=ShoulderGlance(Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,62f);
        }
        if(reset) runningGlance=target;
        else
        {
            float change=(target-runningGlance)*Damp(14f,dt);
            float range=190f*dt;
            runningGlance+=freeLooking?Mathf.Clamp(change,-range,range):change;
        }
    }

    Vector3 SmoothDriveLean(Vector3 lean,bool possession,bool reset,float dt)
    {
        Vector3 wanted=transform.TransformDirection(new Vector3(-lean.z,0f,lean.x));
        bool reserved=keeper || official || AtlasFootwork || preparing || !ballAvailable ||
            SprintTouchActive || slideWeight>.02f || tackleBrace>.02f || tackleLossWeight>.02f ||
            shotWeight>.02f || passWeight>.02f || cushionWeight>.02f ||
            cue==MatchFeed.ContactKind.ThrowSetup || cue==MatchFeed.ContactKind.ThrowIn || ReactingToFoul;
        if(reset || reserved) driveLeanWorld=wanted;
        else
        {
            // Carry the lean across the last loading step. Keeping this vector in
            // world space also lets the pelvis turn under it during a redirect.
            float speed=wanted.sqrMagnitude>driveLeanWorld.sqrMagnitude?17f:9f;
            if(possession) speed*=.83f;
            driveLeanWorld=Vector3.Lerp(driveLeanWorld,wanted,Damp(speed,dt));
        }
        Vector3 local=transform.InverseTransformDirection(driveLeanWorld);
        return new Vector3(local.z,0f,-local.x);
    }

    float FacingAlongRun(float intentYaw,Vector3 ground,Vector3 velocity,float speed,bool possession)
    {
        if(keeper || official || !ballAvailable || speed<2.8f) return intentYaw;

        // An off-ball runner can watch a pass across the field while their
        // pelvis and feet follow the run. Short jockey steps still face play.
        Vector3 offset=worldBall-ground;
        offset.y=0;
        float room=Ease(3.5f,6.6f,offset.magnitude);
        float stride=Ease(2.8f,5.25f,speed/scale);
        float travelYaw=Mathf.Atan2(velocity.x,velocity.z)*Mathf.Rad2Deg;
        // A runner meeting a ground pass needs the next stride under him
        // even when a shot is queued. Leave slower pivots free.
        if(!AtlasFootwork && !ReactingToFoul && worldBall.y-ground.y<1.3f)
        {
            float ahead=Vector3.Dot(velocity/speed,offset.normalized);
            float chase=Ease(3.8f,5.75f,speed/scale)*(1f-Ease(3.5f,6.6f,offset.magnitude))*
                (1f-Ease(.5f,1.3f,worldBall.y-ground.y));
            float forward=Ease(.18f,.76f,ahead);
            // Open the hips slightly for a confirmed pass arriving from
            // the side. The head can cover the rest of the angle.
            float receive=sprintPreview.AtTime(matchSampleTime)?1f-Ease(.28f,.39f,sprintPreview.remaining):0f;
            if(cue==MatchFeed.ContactKind.Touch && cueAge>=0f)
                receive=Mathf.Max(receive,1f-Ease(.045f,.17f,cueAge));
            float side=receive*Ease(-.58f,-.08f,ahead)*(1f-forward);
            float bearing=Vector3.SignedAngle(velocity,offset,Vector3.up);
            float open=travelYaw+Mathf.Clamp(bearing,-24f,24f)*side;
            intentYaw=Mathf.LerpAngle(intentYaw,open,chase*(forward+side));
        }
        if(possession || preparing || strikeTime<.46f ||
            (plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0 && plannedIn<=.36f))
            return intentYaw;
        float followRun=stride*room;
        if(!AtlasFootwork)
        {
            float ballBehind=Mathf.Abs(Mathf.DeltaAngle(travelYaw,intentYaw));
            float deceleration=-Vector3.Dot(runAcceleration,velocity/speed);
            float freeSprint=Ease(3.35f,4.0f,speed/scale)*Ease(9f,13f,offset.magnitude)*
                (1f-Ease(.9f,2.4f,deceleration));
            // When play is behind a fast runner, either shoulder is a viable
            // sight line. Keep the legs aimed down the run as it changes sides.
            followRun=Mathf.Lerp(followRun,1f,Ease(126f,171f,ballBehind)*freeSprint);
        }
        return Mathf.LerpAngle(intentYaw,travelYaw,followRun);
    }

    /// <summary>Supply the presentation sample before Pose. All reach adjustments are bone-local.</summary>
    public void SetBallContext(Vector3 ball,MatchFeed.ContactKind kind,Vector3 point,float age,bool discontinuity)
    {
        previousBall=worldBall;
        previousBallAvailable=ballAvailable && !discontinuity;
        worldBall=ball; contactPoint=point; cue=kind; cueAge=age;
        ballAvailable=true; cutContext=discontinuity;
    }

    /// <summary>React laterally to an acquired incoming ball.</summary>
    public void TriggerKeeperSave(Vector3 worldDirection)
    {
        if(!keeper||!posed||saveTime<.6f) return;
        float side=Vector3.Dot(transform.right,worldDirection);
        saveSide=Mathf.Abs(side)<.01f?1:Mathf.Sign(side);
        saveTime=0;
    }

    /// <summary>How far it has sat down on the grass, 0 to 1 (P11 ADR-0370).</summary>
    float sitWeight;

    /// <summary>Sits it down on the grass over the pose just made, or stands it up again (P11 ADR-0370): its hips on
    /// the grass, its knees up and its feet flat in front, leaning back on its hands; about a second to sit.</summary>
    public void Sit(bool sitting,float dt)
    {
        sitWeight=Mathf.MoveTowards(sitWeight,sitting?1f:0f,Mathf.Clamp(dt,0f,.1f)/.9f);
        if(!hips || sitWeight<=0f) return;
        float w=Mathf.SmoothStep(0f,1f,sitWeight);
        // The rig origin is on the pitch. Preserve each standing foot as
        // the hips descend, then bring the soles forward under bent knees.
        var left = transform.InverseTransformPoint(legs[0].end.position);
        var right = transform.InverseTransformPoint(legs[1].end.position);
        hips.position = transform.TransformPoint(Vector3.Lerp(
            transform.InverseTransformPoint(hips.position), new Vector3(0f,.16f,-.16f), w));
        chest.localRotation=Quaternion.Slerp(chest.localRotation,Quaternion.Euler(-16f,0f,0f),w);
        for(int i=0;i<2;i++)
        {
            int side=i*2-1;
            var leg=legs[i];
            Vector3 hip=transform.InverseTransformPoint(leg.upper.position);
            var rotation = Quaternion.Slerp(leg.end.rotation,
                transform.rotation*Quaternion.Euler(-9f,side*8f,0f),w);
            float floor = -BootSoleHeight(rotation)/scale;
            var ankle = Vector3.Lerp(i==0 ? left : right, new Vector3(hip.x+side*.05f,floor,hip.z+.58f), w);
            ankle.y = Mathf.Max(floor,ankle.y);
            // Lift one heel at a time as the legs come forward, so
            // lowering into a sitting pose never drags two flat soles.
            float step = Mathf.Clamp01((sitWeight - i * .29f) / .71f);
            ankle.y += .046f * Mathf.Sin(Mathf.PI * step) / scale;
            // After full time the ball can coast through the sitting pose.
            // Raise the boot over its path before it reaches the studs.
            if(livePose && ballAvailable && contactLocal.y<.24f)
            {
                var boot=Quaternion.Inverse(transform.rotation)*rotation;
                var offset=LeatherOffset(i,ankle,boot,contactLocal);
                float rise=Ease(.36f,.13f,offset.magnitude*scale);
                ankle.y=Mathf.Max(ankle.y,floor+rise*(contactLocal.y+PitchBall.Radius/scale));
            }
            AimBentLimb(leg,transform.TransformPoint(ankle),femur,tibia,
                transform.TransformDirection(new Vector3(side*.1f,w,1f-w).normalized));
            leg.end.rotation = rotation;
            // its hands on the grass behind it
            ReachWithArm(i,new Vector3(side*.30f,.05f,hip.z-.30f),new Vector3(side,0f,-.4f),Vector3.down,w);
        }
    }

    public void Pose(Vector3 groundPosition,Vector3 facingWorld,Vector3 velocityWorld,float contact,bool inPossession,float shot,float dt)
    {
        if(!hips) return;
        dt=Mathf.Clamp(dt,0,.1f);
        facingWorld.y=0; velocityWorld.y=0;
        float rawSpeed=velocityWorld.magnitude;
        if(facingWorld.sqrMagnitude<.001f) facingWorld=rawSpeed>.12f?velocityWorld:transform.forward;
        float intentYaw=Mathf.Atan2(facingWorld.x,facingWorld.z)*Mathf.Rad2Deg;
        // The airborne offset belongs only to the rendered pose. Remove
        // it before sampling the prior wrists and the next step's anchors.
        if(slideLift>0f) hips.localPosition-=Vector3.up*(slideLift/scale);
        bool reset=!posed || cutContext || (groundPosition-transform.position).sqrMagnitude>25;
        if(reset)
        {
            move=rawSpeed/scale;
            strikeTime=10; saveTime=10; posed=true;
            plants[0]=plants[1]=default;
            directionalPlants[0]=directionalPlants[1]=default;
            ResetShoulderStep();
            pivot=braking=cornering=reception=attention=gazeYaw=0;
            carry=shield=press=pressureSide=duelClock=0;
            preparing=hasKickPlant=false;
            approachFoot=cushionSupport=-1;
            approachIn=10f;
            cushionPlantLocked=false;
            lastContact=lastShot=0;
            phase=startPhase; wind=startWind;
            ResetDribbleTaps();
            previousAge=-1; previousCue=default;
            previousBallAvailable=false;
            hasStrikeTarget=false;
            previousVelocity=velocityWorld;
            brakeTransfer=Vector3.zero;
            runAcceleration=Vector3.zero;
            stanceLoad=0f;
            ResetLocomotion(velocityWorld);
        }
        float targetYaw=FacingAlongRun(intentYaw,groundPosition,velocityWorld,rawSpeed,inPossession);
        targetYaw=PrepareSlideTackle(groundPosition,targetYaw,reset);
        if(reset) yaw=targetYaw;
        float turn=Mathf.DeltaAngle(yaw,targetYaw);
        float yawStep=SteeringStep(turn,rawSpeed/scale,dt);
        yaw+=yawStep;
        if(dt>.0001f)
        {
            pivot=Mathf.Lerp(pivot,Mathf.Abs(yawStep)/dt/230f,Damp(12,dt));
            float deceleration=(previousVelocity.magnitude-rawSpeed)/dt;
            braking=Mathf.Lerp(braking,Mathf.Clamp01(deceleration/12f),Damp(12,dt));
            Vector3 acceleration=(velocityWorld-previousVelocity)/dt;
            runAcceleration=Vector3.Lerp(runAcceleration,Vector3.ClampMagnitude(acceleration,12f),Damp(16f,dt));
            float inward=Vector3.Dot(Quaternion.Euler(0,yaw,0)*Vector3.right,acceleration);
            cornering=Mathf.Lerp(cornering,Mathf.Clamp(inward/9f,-1,1),Damp(9,dt));
            previousVelocity=velocityWorld;
        }
        transform.SetPositionAndRotation(groundPosition,Quaternion.Euler(0,yaw,0));
        move=Mathf.Lerp(move,rawSpeed/scale,Damp(17,dt));
        UpdateTravel(velocityWorld,rawSpeed,reset,dt);
        Vector3 localOpponent=transform.InverseTransformDirection(opponentOffset);
        float sidePressure=Mathf.Clamp(localOpponent.x/.42f,-1,1);
        pressureSide=Mathf.Lerp(pressureSide,sidePressure,Damp(10,dt));
        float targetDistance=opponentOffset.magnitude;
        Vector3 targetDuelDirection=targetShield>0f || targetPress>0f ? opponentOffset.normalized : Vector3.zero;
        float duelResponse=reset ? 1f : Damp(13f,dt);
        // Let the arm lower between opponents when the nearest player changes.
        // Keeping the blended direction's length avoids a sudden reversal.
        duelDirectionWorld=Vector3.Lerp(duelDirectionWorld,targetDuelDirection,duelResponse);
        duelDistance=Mathf.Lerp(duelDistance,targetDistance,duelResponse);
        shield=Mathf.Lerp(shield,targetShield,Damp(targetShield>shield?11:7,dt));
        press=Mathf.Lerp(press,targetPress,Damp(targetPress>press?11:7,dt));
        carry=Mathf.Lerp(carry,inPossession&&!keeper?1:0,Damp(12,dt));
        duelClock+=dt*(2.8f+move*.38f);
        float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.045f,.96f,move));
        float running=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.6f,6.7f,move));
        ReadCarryStride(inPossession,reset,dt);
        float cadence=Mathf.Lerp(.89f,1.83f,Mathf.Clamp01(move/7.5f));
        cadence+=.10f*Mathf.Max(shield,press)+.07f*carry;
        cadence=RunningCadence(cadence,reset,dt);
        cadence=AccelerationCadence(cadence,reset,dt);
        if(AtlasFootwork) cadence=AtlasCadence(cadence,reset,dt);
        if(keeper) cadence+=.49f*KeeperShuffle;
        // Short adjustment steps keep a stationary turn from swiveling both boots.
        float turnStep=Mathf.Clamp01(pivot)*(1-blend);
        // At walking speed take shorter steps at a steady cadence. Reducing
        // both stride length and cadence leaves planted feet behind the root.
        float stepRate=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.025f,.24f,move));
        float gait=Mathf.Max(Mathf.Max(blend,.24f*stepRate),turnStep*.82f);
        phase=Mathf.Repeat(phase+dt*(cadence*stepRate+turnStep*1.45f)*(1f-slideWeight),1);
        AdvanceMocapSprint(rawSpeed,inPossession,reset,dt);
        wind+=dt*(1.9f+running*.6f);
        SetEyeBlink();
        strikeTime+=dt; saveTime+=dt;
        bool hands=keeper && cue==MatchFeed.ContactKind.HandHold;
        bool handRelease=cue==MatchFeed.ContactKind.HandRelease;
        grip=Mathf.Lerp(grip,hands?1:0,Damp(hands?29:14,dt));
        if(reset)
        {
            grip=hands?1:0;
            strikeTime=saveTime=10;
            hasStrikeTarget=false;
        }
        if(ballAvailable) ReadIncomingBall(velocityWorld,inPossession,dt);
        if(hands && previousCue!=cue && previousBallAvailable && collectWeight<=.02f)
        {
            // A side reach belongs to a genuine hand acquisition with an incoming
            // lateral ball. A central pickup immediately settles into a two-hand catch.
            Vector3 incoming=transform.InverseTransformPoint(previousBall);
            if(Mathf.Abs(incoming.x)>.26f && incoming.sqrMagnitude<10)
                TriggerKeeperSave(previousBall-groundPosition);
        }
        bool wasPreparing=PrepareKick(groundPosition,velocityWorld,cadence);
        ApplyContactCue(wasPreparing,inPossession,shot,contact);
        PrepareSprintTouch(velocityWorld,cadence,dt,reset);
        UpdateShotMotion();
        UpdatePassMotion();
        UpdateReceivingBrace(reset,dt);
        UpdateDribbleRun(inPossession,reset,dt);
        UpdateLocomotion(dt,reset);
        gaitCycleWeight=gaitCycle.Available ? AuthoredGaitWeight() : 0f;
        gaitBody=gaitCycleWeight>.001f ? gaitCycle.Sample(phase) : default;
        PrepareStride(inPossession,reset,dt);
        float passCommit=passWeight*Ease(-.132f,-.044f,passClock);
        float passThrough=passWeight*Ease(-.05f,.09f,passClock);
        // A ground pass settles onto the supporting knee before contact.
        // Let the shoulders unwind as the boot moves through the ball.
        float sideFootLoad=LoftedDelivery ? 0f : passWeight*Ease(-.23f,-.10f,passClock)*(1f-Ease(-.052f,.13f,passClock));
        float deliveryCoil=LoftedDelivery ?
            passWeight*Ease(loftedPass?-.28f:-.34f,-.13f,passClock)*(1f-Ease(-.105f,.035f,passClock)) : 0f;
        float deliveryTurn=LoftedDelivery ? passWeight*Ease(-.105f,.13f,passClock) : 0f;
        float absorbing=cushionWeight*Ease(0,.10f,strikeTime);
        float kickLife=shotStrike?ShotLife:(strikeStrength>.70f?.32f:.25f);
        float k=strikeTime/kickLife;
        float kick=k<1 && strikeStrength>0f ? 1-Mathf.SmoothStep(0,1,k) : 0f;
        float drive=kick*strikeStrength*(1-shotWeight)*(1-passWeight)*(1-cushionWeight);
        float save=saveTime<.72f?Mathf.Sin(Mathf.PI*Mathf.Clamp01(saveTime/.72f)):0;
        float backward=Mathf.Clamp01(-localTravel.z)*blend;
        float lateral=Mathf.Abs(localTravel.x)*blend;
        float crouch=KeeperReadiness(inPossession,running,dt,reset);
        float strideSin=Mathf.Sin(phase*2*Mathf.PI), stepCos=Mathf.Cos(phase*4*Mathf.PI);
        float balance=blend*strideSin;
        float kickSign=strikingSide==0?-1:1;
        float prepSign=plannedFoot*2-1;
        float shootingSide=shotFoot*2-1;
        float support=-kickSign*drive-prepSign*load*.61f*(1-shotWeight)
                      -shootingSide*shotWeight*(1-.37f*shotTurn);
        support-=(passFoot*2-1)*passCommit*Mathf.Lerp(.62f,.84f,loftedPass?deliveryCoil:0f)+kickSign*absorbing*.48f;
        float contest=Mathf.Max(shield,press);
        float bend=.939f-.065f*running-.027f*blend-.103f*crouch-.033f*attention*(1-running);
        bend-=.046f*braking+.043f*reception+.030f*drive+.048f*shield+.058f*press+.045f*backswing+.035f*backward+.028f*lateral;
        bend-=passCommit*.027f+sideFootLoad*.021f+absorbing*.039f;
        float breathe=Mathf.Sin(wind)*.0023f;
        Vector3 reachShift=StoppingHipOffset(inPossession,dt);
        bend+=reachShift.y;
        reachShift.y=0;
        if(k<1 && hasStrikeTarget)
        {
            var horizontal=new Vector3(strikeLocal.x,0,strikeLocal.z);
            float weight=Mathf.InverseLerp(.45f,.85f,horizontal.magnitude)*kick*(1-shotWeight)*(1-passWeight)*(1-cushionWeight);
            reachShift=horizontal.normalized*(.095f*weight);
            bend-=.072f*weight;
        }
        if(shotWeight>0)
        {
            // The plant knee accepts the approach before contact and then rises
            // over the support boot. Keep the pelvis continuous across release.
            float settle=shotWeight*(1-Ease(-.075f,.12f,shotClock));
            bend=Mathf.Lerp(bend,.885f-.066f*settle+.018f*shotTurn,shotWeight);
            reachShift+=swingDirection*shotWeight*Mathf.Lerp(-.035f,.053f,shotTurn);
            balance*=1-.83f*shotWeight;
            stepCos*=1-.80f*shotWeight;
        }
        // Load the supporting leg before contact, then let the receiving hip
        // retreat as the boot gives with the incoming pass.
        float approach=reception*Ease(.44f,.88f,new Vector2(arrivalLocal.x,arrivalLocal.z).magnitude);
        Vector3 towardsArrival=new Vector3(arrivalLocal.x,0,arrivalLocal.z).normalized;
        reachShift+=swingDirection*(passThrough*.045f)+towardsArrival*(approach*.072f)-cushionDirection*(absorbing*.021f);
        bend-=approach*.053f;
        balance*=1-passCommit*.62f-absorbing*.22f;
        stepCos*=1-passCommit*.69f-absorbing*.24f;
        // Shoulder and near elbow occupy the space facing the defender. The
        // hips sit back on the far leg while the carrier rolls over the ball.
        float hipTurn=pressureSide*(shield*15-press*8)+prepSign*backswing*13;
        float shoulderTurn=pressureSide*(-shield*28+press*13)+prepSign*backswing*23;
        float passSide=passFoot*2-1;
        hipTurn-=passSide*(passThrough*13f-deliveryCoil*11f+deliveryTurn*14f);
        // Lead the leg with the hip, then let the chest catch up as the
        // runner steps past the support foot. Keep lofted strikes more open.
        float momentum=passWeight*passDrive*(LoftedDelivery?.52f:1f);
        float unwind=momentum*Ease(-.095f,.061f,passClock);
        hipTurn-=passSide*(11f*unwind-4f*momentum*sideFootLoad);
        // Let the shoulders unwind after the hip drives the striking leg.
        float finish=passWeight*Ease(.005f,LoftedDelivery?.155f:.115f,passClock);
        shoulderTurn+=passSide*(5f*unwind-10f*passDrive*finish);
        shoulderTurn+=passSide*(passThrough*9f-sideFootLoad*13f-deliveryCoil*22f+deliveryTurn*17f
            -finish*(LoftedDelivery?27f:16f));
        if(FreeBalance && !cornerPass)
            shoulderTurn-=passSide*finish*(LoftedDelivery?10f:7f);
        // Keep turning through a running pass as the shin reaches its apex.
        // Let the shoulder return with the foot instead of snapping square.
        if(FreeBalance && !cornerPass && !loftedPass && passClock>0f)
            shoulderTurn-=passSide*passDrive*Ease(.104f,.195f,passClock)*
                (1f-Ease(.195f,.30f,passClock))*11f;
        shoulderTurn-=receivingBrace*12f;
        hipTurn=Mathf.Lerp(hipTurn,shootingSide*(22f*shotCoil-30f*shotTurn),shotWeight);
        // The shoulders follow the pelvis through the strike a beat later.
        float shotFinish=Ease(.008f,.145f,shotClock);
        float shotLean=Ease(-.062f,.043f,shotClock)*(1f-Ease(.083f,.26f,shotClock));
        shoulderTurn=Mathf.Lerp(shoulderTurn,shootingSide*(-13f*shotCoil+16f*shotTurn-20f*shotFinish),shotWeight);
        reachShift+=SprintTouchHipOffset();
        if(livePose) reachShift+=LongStepTransfer();
        reachShift+=KickBodyTransfer();
        PrepareStandingTackle(reset);
        reachShift+=TackleBodyShift(bend+reachShift.y);
        reachShift+=TackleLossShift(reset);
        ReadChallenge(reset,dt);
        float bob=blend*(.011f+.012f*running)*stepCos*(1f-.88f*locomotionWeight);
        hips.localPosition=new Vector3((-balance*(.021f+.009f*running)+cornering*blend*.036f)*(1f-.76f*locomotionWeight)+support*.073f-pressureSide*shield*.040f+saveSide*save*.14f+.009f*(1-blend)*Mathf.Sin(wind*.42f),
            bend+bob+breathe-save*.12f,-braking*.038f-shield*.027f+press*.035f)+reachShift;
        if(reset) releaseReach=float.PositiveInfinity;
        // A running pass off the other foot needs room for the pelvis to
        // travel over the plant. Keep the low stance for a stretched pass.
        if(preparing) releaseReach=(plannedPoint-plannedRoot).magnitude;
        float runningRelease=livePose && !keeper && !loftedPass && passWeight>.01f && releaseReach<1f &&
            cue!=MatchFeed.ContactKind.DribbleTap && dribbleTap.valid && passFoot!=dribbleTap.foot
            ? Ease(5f,6.6f,move)*Ease(-.22f,-.06f,passClock)*(1f-Ease(.04f,.22f,passClock)) : 0f;
        if(runningRelease>0f)
            hips.localPosition+=Vector3.up*(runningRelease*Mathf.Clamp(.80f-hips.localPosition.y,0f,.05f));
        float bank=Mathf.Lerp(Mathf.Clamp(-turn*.12f-cornering*13f,-16f,16f),-18f*turnLoad,locomotionWeight)*blend;
        if(loftedPass) bank-=passSide*6f*passCommit;
        Vector3 startingLean=SmoothDriveLean(RunDriveLean(velocityWorld,inPossession),inPossession,reset,dt);
        bank+=startingLean.z;
        if(FreeBalance && !cornerPass)
        {
            // Balance over the planted leg, then release the upper body
            // into the direction of the pass.
            bank+=passSide*(sideFootLoad*3f+deliveryCoil*3f-finish*3f);
        }
        bank+=4f*receivingBrace;
        float hipSwing=Mathf.Lerp(-strideSin*blend*(3+3*running),gaitBody.hipYaw,gaitCycleWeight);
        float chestSwing=Mathf.Lerp(balance*(6+4*running),gaitBody.chestYaw,gaitCycleWeight);
        float chestLean=Mathf.Lerp(3+running*(13-16*backward-5*lateral)+blend*2,gaitBody.lean,gaitCycleWeight);
        chestLean+=sideFootLoad*9f+Mathf.Abs(receivingBrace)*5f;
        chestLean+=9f*momentum*Ease(-.105f,.03f,passClock)*(1f-.7f*contest);
        float pelvisRoll=Mathf.Lerp(balance*2,gaitBody.hipRoll,gaitCycleWeight);
        float chestRoll=Mathf.Lerp(balance*2,gaitBody.chestRoll,gaitCycleWeight);
        hips.localRotation=Quaternion.Euler(2.8f*Mathf.Abs(plantTurn)*blend,
            hipSwing+hipTurn+plantTurn*7.5f,pelvisRoll+saveSide*save*12+pressureSide*contest*4-3f*plantTurn);
        chest.localRotation=Quaternion.Euler(startingLean.x+chestLean+runningRelease*7f+attention*(1-running)*6+crouch*12-drive*7-braking*8+reception*7+contest*11+backswing*8+passThrough*7f+absorbing*5f+shotWeight*(4.5f+shotTurn*7f+9.5f*shotLean),
            chestSwing-kickSign*drive*19+gazeYaw*.17f+shoulderTurn-plantTurn*4.5f,
            bank+chestRoll-support*9-saveSide*save*47-pressureSide*shield*9+shootingSide*shotWeight*shotLean*4.5f);
        if(tackleBrace>0f)
            chest.localRotation*=Quaternion.Euler((9f+6f*tackleLane.z)*tackleBrace,
                (2*tackleFoot-1)*12f*tackleCounterturn,-16f*tackleLane.x*tackleBrace);
        UpdateRunningGlance(intentYaw,targetYaw,velocityWorld,inPossession,reset,dt);
        neck.localRotation=Quaternion.Euler(-running*7-crouch*5+drive*3-startingLean.x*.66f,
            -balance*3+runningGlance*.24f+plantTurn*4f,-bank*Mathf.Lerp(.45f,.66f,locomotionWeight));
        head.localRotation=Quaternion.Euler(-1+attention*7+Mathf.Sin(wind*.46f)*1.6f,
            Mathf.Sin(wind*.47f)*(inPossession?2:6)-balance*3+gazeYaw-shoulderTurn*.62f+runningGlance*.76f, -balance*2);
        if(tackleBrace>0f)
            head.localRotation*=Quaternion.Euler(7f*tackleBrace,9f*tackleLane.x*tackleBrace,0f);
        if(tackleLossWeight>0f) PoseTackleLossUpperBody();
        PoseMocapSprintBody();
        DribblePosture();
        float carryDrive=DriveAfterTouch(reset,dt);
        if(keeper) SetKeeperStance();
        ReadDirectionalFootwork(inPossession,velocityWorld,dt);
        ReadJockey(reset,dt);
        for(int i=0;i<2;i++)
        {
            float p=Mathf.Repeat(phase+i*.5f,1);
            BuildLegGoal(i,p,gait,running,cadence,crouch,i==strikingSide?kick:0,k,save,inPossession && !hands && !handRelease);
        }
        ApplyTurningSteps(velocityWorld,targetYaw,inPossession,reset,dt);
        PlacePivotFoot(reset,dt);
        LockTurfContacts(dt,inPossession,reset);
        PlantDirectionalSteps(velocityWorld,dt);
        if(shuffleBlend>.001f) CompactShuffle(cadence);
        TransferGaitWeight(blend,running,reset,dt);
        // Choose both feet before resolving the shared pelvis height.
        StrideHeight();
        if(jockey>.001f) SetJockeyStance();
        SettleOnSupport(dt);
        FitFootprintReach();
        ReleaseTurfContacts(dt);
        BalanceCarryStep(reset,dt);
        TurnIntoRun(reset,dt,yawStep,Mathf.DeltaAngle(yaw,targetYaw));
        PoseMatchAction(inPossession);
        BraceForChallenge(dt);
        TransferCarryWeight(reset,dt);
        LeanThroughPush(carryDrive);
        UpdateChaseStep(reset,dt);
        CarryBalance(reset,dt);
        LoadSlideStep();
        if(tackleWeight>0f || tackleRecovery>0f) PoseStandingTackle(dt);
        if(slideWeight>0f) PoseSlideTackle();
        bool locomotionClearance=!keeper && !official && !AtlasFootwork && !inPossession &&
            !preparing && !SprintTouchActive && contactLocal.sqrMagnitude>9f && contest<.18f &&
            !ReactingToFoul && slideWeight<.02f && tackleBrace<.02f && tackleLossWeight<.02f;
        for(int i=0;i<2;i++)
        {
            RecoverTrailingHeel(i,dt);
            SoftenCarrySwing(i,dt);
            RecoverStep(i,reset,dt,inPossession);
            BlendTouchRecovery(i,dt);
            LiftFromPlant(i,reset,dt);
            SettleRunningFoot(i,reset,dt);
            TransferTouchStep(i,reset,dt);
            SettleDribbleStep(i,reset,dt);
            ExchangeSupport(i,dt);
            OpenReceivingStep(i);
            if(!reset) ChaseSecondPush(i,dt);
            FinishCarryStep(i,reset,dt);
            if(!reset && tackleLossWeight>.001f) CheckInterruptedTouch(i,dt);
            if(tackleCheckStep>0f) PoseTackleLossStep(i);
            // Foot locks, toe roll and swing recovery can change the final
            // orientation after the gait chose its heel and toe markers.
            ref var goal = ref legGoals[i];
            goal.ankle.y = Mathf.Max(goal.ankle.y, -BootSoleHeight(goal.boot)/scale - .001f);
        }
        PlantSprintSupport();
        CarryThroughStride(cadence,reset);
        FitActionReach();
        if(livePose) LoadLiveThrow();
        if(livePose && !official && !AtlasFootwork) ResolveLiveBoots(dt,reset);
        for(int i=0;i<2;i++)
        {
            ref var goal=ref legGoals[i];
            // The slide owns the legs until the running solver takes over.
            // Limit the push-up as the lead foot comes back under the hips.
            if(livePose && slideWeight>.01f && (slideRise>0f || slideTackle.contactAge<0f))
            {
                var hip=transform.InverseTransformPoint(legs[i].upper.position);
                float minimumBend=reset ? 16f : Mathf.Max(16f,priorBend[i]-dt*750f);
                goal.ankle=hip+Vector3.ClampMagnitude(goal.ankle-hip,ReachAtBend(minimumBend));
            }
            SolveLegAim(i,goal.ankle,goal.boot,mocap:goal.mocapWeight,stepTime:reset ? 0f : dt);
        }
        // Both boot targets must be settled before the shoulders follow.
        float carryArmWeight=CarryArmWeight(reset,dt);
        for(int i=0;i<2;i++)
        {
            float p=Mathf.Repeat(phase+i*.5f,1);
            ArmPose(i,p,blend,running,crouch,drive,kickSign,save,shotFinish);
            PoseMocapSprintArm(i);
            DribbleArm(i);
            DriveArm(i,carryDrive);
            RelaxCarryArm(i);
            SwingIntoRun(i);
            PoseMatchArm(i);
            SwingWithCarryStep(i,carryArmWeight);
            KickCounterbalance(i);
            GuardNearShoulder(i);
            FollowArm(i,reset,dt);
            if(serranoRig) PoseSerranoHand(i,reset,dt);
            if(collectWeight<=.02f && (hands || grip>.01f || (handRelease && cueAge>=0 && cueAge<.46f)))
                HandsPose(i,hands,handRelease);
            else
            {
                if(contest>.02f) DuelArm(i,contest);
                if(tackleBrace>0f) PoseTackleArm(i);
                if(tackleLossWeight>0f) PoseTackleLossArm(i);
                FollowChallengeArm(i,dt);
                KeepHandClear(i,locomotionClearance);
                if(serranoRig) ClearSerranoShirt(i);
                if(slideWeight>0f) PoseSlideArm(i);
            }
        }
        ApplyGoalAttempt(reset);
        if(keeper && livePose && !reset && (collectWeight>.01f || attemptAge>=0f && attemptAge<DiveDuration || grip>.01f || saveTime<.72f))
            UnloadKeeperStep(dt);
        if(keeper) TrackSave(reset,dt);
        PoseFoulFall();
        TrackCushion();
        SteadyNeck(reset,dt);
        if(livePose && !official && !reset && dt>.0001f && dt<.075f)
        {
            if(keeper && (!preparing && passWeight<.01f || preparing && plannedIn>.085f))
                EaseKeeperKnees(dt);
            if(!AtlasFootwork && !ReactingToFoul && slideGround<=0f)
                StabilizeKneeDirections(dt);
        }
        for(int i=0;i<2;i++)
        {
            ref var plant=ref plants[i];
            var chain=legs[i];
            priorBend[i]=Vector3.Angle(chain.lower.position-chain.upper.position,chain.end.position-chain.lower.position);
            Vector3 ankle=transform.InverseTransformPoint(legs[i].end.position);
            priorSwing[i]=reset || dt<=.0001f ? Vector3.zero : (ankle-priorAnkle[i])/dt;
            priorAnkle[i]=ankle;
            previousSwing[i]=reset ? Vector3.zero : bootVelocity[i];
            bootVelocity[i]=reset || dt<=.0001f ? Vector3.zero : (chain.end.position-previousWorldBoot[i])/dt;
            previousWorldBoot[i]=chain.end.position;
            previousBootRotation[i]=chain.end.rotation;
            bendHistory[i]=Vector3.ProjectOnPlane(chain.lower.position-chain.upper.position,
                chain.end.position-chain.upper.position).normalized;
            priorBoot[i]=Quaternion.Inverse(transform.rotation)*legs[i].end.rotation;
            GetSolePoints(i,out plant.lastHeel,out plant.lastToe);
            plant.hasSoleSample=true;
        }
        // Cache ground-relative strides before lifting the rig. Feeding the jump
        // back into the next ankle target would fold the legs on every frame.
        if(slideLift>0f) hips.localPosition+=Vector3.up*(slideLift/scale);
        PoseFreeKickWall(reset,dt);
        if(studioProperties!=null)
        {
            SetShortsPose(velocityWorld,reset,dt);
            UpdateStudioFace(reset,dt);
            skinRenderer.SetPropertyBlock(studioProperties);
        }
        SetJerseyMotion(running,reset,dt);
        SetBootFlex(blend,reset,dt);
    }

    void UpdateStudioFace(bool reset,float dt)
    {
        // Pursue the ball within the forward field of view. Leave large turns to the neck.
        Vector3 eye=head.TransformPoint(0,.115f,.09f);
        Vector3 local=head.InverseTransformDirection(worldBall-eye).normalized;
        float tracking=ballAvailable ? Ease(-.08f,.48f,local.z) : 0;
        var target=new Vector2(Mathf.Clamp(local.x*.26f,-.104f,.104f),
                               Mathf.Clamp(local.y*.23f,-.066f,.055f))*tracking;
        gaze=Vector2.Lerp(gaze,target,reset ? 1f : Damp(17,dt));
        studioProperties.SetVector(StudioGaze,new Vector4(gaze.x,gaze.y,0,0));
        if(exertion>=0)
        {
            float effort=Ease(.25f,5.3f,move);
            float breath=.5f+.5f*Mathf.Sin(wind*1.17f);
            // Serrano parts his lips on the intake and relaxes his jaw on the out breath.
            float strain=exertionLidFraction>0
                ? effort*(26+68*Ease(.03f,.94f,breath))
                : 12*breath+effort*(52+30*breath);
            skinRenderer.SetBlendShapeWeight(exertion,strain);
            // During a blink the resting squint already covers part of the arc.
            if(exertionLidFraction>0 && eyeBlink>=0)
            {
                float follow=Ease(0,.066f,-gaze.y)*.105f;
                float close=Mathf.Lerp(follow,1,lastBlink);
                skinRenderer.SetBlendShapeWeight(eyeBlink,close*(100-strain*exertionLidFraction));
            }
        }
    }

    void SetBootFlex(float motion,bool reset,float dt)
    {
        for (int i=0; i<bootFlex.Length; i++)
        {
            if (bootFlex[i]<0) continue;
            var foot=legs[i].end;
            float toeHeight=foot.TransformPoint(ForefootStud).y-transform.position.y;
            float load=(1f-Ease(.010f,.055f,toeHeight))*Ease(.09f,.37f,-foot.forward.y)*motion;
            if (load<=0 && bootPressure[i]<=.001f) continue;
            bootPressure[i]=Mathf.Lerp(bootPressure[i],load,reset ? 1f : Damp(23f,dt));
            if (bootPressure[i]<.001f) bootPressure[i]=0;
            skinRenderer.SetBlendShapeWeight(bootFlex[i],100f*bootPressure[i]);
        }
    }

    void SetJerseyMotion(float running,bool reset,float dt)
    {
        if (jerseyTrail<0) return;
        float twist=Mathf.DeltaAngle(0f,chest.localEulerAngles.y);
        float side=Mathf.Clamp(-.50f*plantTurn-.022f*twist,-1f,1f);
        float trailing=Mathf.Clamp01(running*(.80f-.22f*gaitPressure)+.12f*braking);
        jerseyBillow=Mathf.Lerp(jerseyBillow,trailing,reset ? 1f : Damp(12f,dt));
        jerseyLag=Mathf.Lerp(jerseyLag,side,reset ? 1f : Damp(10f,dt));
        skinRenderer.SetBlendShapeWeight(jerseyTrail,100f*jerseyBillow);
        skinRenderer.SetBlendShapeWeight(jerseyLeft,100f*Mathf.Max(0,-jerseyLag));
        skinRenderer.SetBlendShapeWeight(jerseyRight,100f*Mathf.Max(0,jerseyLag));
    }

    void SetEyeBlink()
    {
        if (eyeBlink<0) return;
        float timer=Mathf.Repeat(wind*(.110f+startPhase*.041f)+startPhase*.61f,1f);
        // Eyelids close quickly and reopen over a few more frames.
        float closure=Ease(.006f,.025f,timer)*(1f-Ease(.025f,.058f,timer));
        if (closure>0 || lastBlink>0) skinRenderer.SetBlendShapeWeight(eyeBlink,closure*100f);
        lastBlink=closure;
    }

    Vector3 RunDriveLean(Vector3 velocity,bool possession)
    {
        if(keeper || official || preparing || SprintTouchActive || !ballAvailable)
            return Vector3.zero;
        float space=contactLocal.magnitude;
        float offBall=possession || reception>.075f ? 0f : Ease(4.1f,7.2f,space)*Ease(.50f,.72f,strikeTime)*
            (1f-Ease(.06f,.25f,press));
        // A carrier can drive into the first quick strides as soon as the
        // turn is complete. Retain a little of that lean over the next touch.
        float onBall=carry*(1f-Ease(1.1f,2.8f,space))*(1f-Ease(.20f,.64f,shield))*
            Ease(.24f,.78f,localTravel.z)*(1f-Ease(.12f,.36f,reception))*
            (1f-Mathf.Max(cushionWeight,Mathf.Max(passWeight,shotWeight)))*.71f;
        float room=Mathf.Max(offBall,onBall);
        if(plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0f)
            room*=Ease(.36f,.56f,plannedIn);
        // The first accelerating steps lean into the movement. As the
        // runner settles at speed the regular running posture carries it.
        float pickingUpSpeed=Ease(.85f,5.1f,Vector3.Dot(runAcceleration,velocity.normalized));
        float accelerationWindow=Ease(.25f,.65f,move)*(1f-Ease(3.3f,5.5f,move));
        float lean=pickingUpSpeed*accelerationWindow*room*13f;
        return new Vector3(localTravel.z*lean,0f,-localTravel.x*lean);
    }

    Vector3 StoppingHipOffset(bool possession,float dt)
    {
        float room=keeper || official || possession || preparing || !ballAvailable ? 0 :
            Ease(2f,3.75f,contactLocal.magnitude)*Ease(.46f,.66f,strikeTime);
        float load=Ease(.24f,.62f,braking)*Ease(.08f,.4f,move)*(1f-Ease(.95f,2.9f,move));
        Vector3 target=Vector3.zero;
        if(load>.001f && room>.001f)
        {
            float count=0;
            foreach(var plant in plants)
            {
                if(!plant.planted) continue;
                Vector3 ground=transform.InverseTransformPoint(plant.worldPosition);
                ground.y=0;
                target+=ground;
                count++;
            }
            // Carry the pelvis over the loaded foot while both knees absorb the stop.
            if(count>0)
                target=(Vector3.ClampMagnitude(target/count*.32f,.075f)-Vector3.up*.047f)*load;
        }
        brakeTransfer=Vector3.Lerp(brakeTransfer,target,Damp(15,dt));
        return brakeTransfer*room;
    }

    void PoseFreeKickWall(bool reset,float dt)
    {
        float ready=wallMember ? 1f-Ease(.45f,2.1f,move) : 0f;
        wallBrace=reset ? ready : Mathf.MoveTowards(wallBrace,ready,dt*6f);
        if(wallBrace>0f)
        {
            for(int i=0;i<2;i++)
            {
                int side=i*2-1;
                Vector3 wrist=hips.localPosition+new Vector3(side*.055f,.035f,.19f);
                ReachWithArm(i,wrist,new Vector3(side*.65f,-.5f,-.45f),
                    new Vector3(-side*.65f,-.65f,.14f).normalized,wallBrace);
            }
        }
        // Move the entire solved rig together, including both planted boots.
        if(wallLift>0f) hips.localPosition+=Vector3.up*(wallLift/scale);
    }

    void HandsPose(int i,bool held,bool releasing)
    {
        int side=i*2-1;
        float releaseWeight=releasing?1-Mathf.SmoothStep(0,1,Mathf.Clamp01(cueAge/.46f)):0;
        float weight=held?grip:releaseWeight;
        if(!held&&!releasing) return;
        if(!held && i==0) weight*=.32f;
        if(weight<.001f) return;
        Vector3 ball=held?contactLocal:transform.InverseTransformPoint(contactPoint);
        Vector3 toward=new Vector3(-side*.61f,.40f,.70f).normalized;
        var palm=ball+new Vector3(side*.094f,-.014f,-.027f);
        if(!held)
        {
            float progress=Mathf.Clamp01(cueAge/.30f);
            palm+=new Vector3(side*.018f,.17f*progress,.25f*progress);
        }
        var wrist=palm-toward*.057f;
        ReachWithArm(i,wrist,new Vector3(side*.85f,-.8f,-.50f),toward,weight);
    }

    void KeepHandClear(int i,bool locomotion=false)
    {
        var arm=arms[i];
        int side=i*2-1;
        Vector3 palm=hips.InverseTransformPoint(arm.end.TransformPoint(new Vector3(0,-.055f,.003f)));
        float region=1f;
        if(locomotion || serranoRig)
        {
            region=Ease(-.55f,-.45f,palm.y)*(1f-Ease(.085f,.185f,palm.y))*
                (1f-Ease(.30f,.43f,Mathf.Abs(palm.z)))*(1f-Ease(.29f,.42f,side*palm.x));
            if(region<=.001f) return;
        }
        else if(palm.y>.11f || palm.y<-.47f || Mathf.Abs(palm.z)>.35f || side*palm.x>.35f) return;

        // The closest point on the upper leg follows the knee during a crouch.
        // Include the palm's breadth so fingers rest outside the shorts.
        Vector3 origin=legs[i].upper.localPosition;
        Vector3 thigh=hips.InverseTransformPoint(legs[i].lower.position)-origin;
        if(serranoRig)
        {
            ClearSerranoShorts(i,palm,origin,thigh,region);
            return;
        }
        float along=Mathf.Clamp01(Vector3.Dot(palm-origin,thigh)/thigh.sqrMagnitude);
        Vector3 nearest=origin+thigh*along;
        Vector3 offset=palm-nearest;
        float radius=Mathf.Lerp(.137f,.095f,along)+.044f;
        float span=radius*radius-offset.y*offset.y-offset.z*offset.z;
        float correction=span>0f?Mathf.Sqrt(span)-side*offset.x:0f;
        if(locomotion)
        {
            // Round the edge of the clearance volume so the palm can pass
            // the shorts without jumping sideways when it meets the rim.
            const float softness=.0018f;
            float rounded=Mathf.Sqrt(.5f*(span+Mathf.Sqrt(span*span+softness*softness)));
            float edge=1f-Ease(radius,radius+.060f,new Vector2(offset.y,offset.z).magnitude);
            correction=(rounded-side*offset.x)*edge*region;
        }
        if(correction<=.0002f) return;

        Quaternion wristRotation=arm.end.rotation;
        Vector3 wrist=transform.InverseTransformPoint(arm.end.position+hips.right*(side*Mathf.Min(.17f,correction)*scale));
        Vector3 pole=transform.InverseTransformDirection(arm.lower.position-arm.upper.position);
        Vector3 axis=transform.InverseTransformDirection(wristRotation*Vector3.down);
        ReachWithArm(i,wrist,pole,axis,1);
        arm.end.rotation=wristRotation;
    }

    void DuelArm(int i,float contest)
    {
        int side=i*2-1;
        float nearArm=Mathf.Clamp01(side*pressureSide);
        float weight=contest*(.22f+nearArm*.64f)*(1-shotWeight);
        bool freeDuel=!AtlasFootwork && !preparing && !SprintTouchActive &&
            shotWeight<.02f && passWeight<.02f && cushionWeight<.02f &&
            tackleWeight<.02f && slideWeight<.02f && tackleLossWeight<.02f;
        Vector3 toward=freeDuel ? transform.InverseTransformDirection(duelDirectionWorld) :
            transform.InverseTransformDirection(opponentOffset).normalized;
        Vector3 wrist=hips.localPosition+new Vector3(side*(.29f+nearArm*.075f),
            .13f+shield*nearArm*.16f,.15f+press*.10f);
        float separation=freeDuel ? duelDistance : opponentOffset.magnitude;
        float brace=preparing || shotWeight>.001f ||
            cue==MatchFeed.ContactKind.ThrowSetup || cue==MatchFeed.ContactKind.ThrowIn ? 0 :
            nearArm*Ease(.20f,.31f,strikeTime)*(1f-Ease(.50f,.94f,separation));
        // Fold the near forearm in as shoulders meet, leaving room for the
        // other player's chest instead of reaching through their shirt.
        wrist+=toward*(Mathf.Min(.14f,separation*.18f)*nearArm-.23f*brace);
        wrist.y+=.028f*brace;
        var pole=new Vector3(side*.90f,-.58f,-.70f)-toward*(.60f*brace);
        var palm=new Vector3(-side*.38f,-.37f,.78f).normalized;
        ReachWithArm(i,wrist,pole,palm,weight,keepTwist:true);
    }

    (Vector3 wrist,Vector3 elbow,Vector3 fingers) CurrentArmPose(int i)
    {
        var arm=arms[i];
        return (transform.InverseTransformPoint(arm.end.position),
            transform.InverseTransformDirection(arm.lower.position-arm.upper.position),
            transform.InverseTransformDirection(arm.end.rotation*Vector3.down));
    }

    void ReachWithArm(int i,Vector3 wrist,Vector3 elbowPole,Vector3 palmAxis,float weight,float elbowFloor=0f,bool keepTwist=false)
    {
        var arm=arms[i];
        Vector3 shoulder=transform.InverseTransformPoint(arm.upper.position);
        Vector3 aim=wrist-shoulder;
        float humerus=upperArmLength,radius=forearmLength;
        float d=Mathf.Clamp(aim.magnitude,.09f,humerus+radius-.001f);
        Vector3 axis=aim.normalized;
        var pole=Vector3.ProjectOnPlane(elbowPole,axis).normalized;
        float along=(humerus*humerus-radius*radius+d*d)/(2*d);
        float across=Mathf.Sqrt(Mathf.Max(0,humerus*humerus-along*along));
        Vector3 center=shoulder+axis*along;
        if(elbowFloor>0f) pole=GroundedBend(pole,axis,center,across,elbowFloor);
        Vector3 elbow=center+pole*across;
        Vector3 hand=shoulder+axis*d;
        Quaternion upperTarget=transform.rotation*Quaternion.FromToRotation(Vector3.down,(elbow-shoulder).normalized);
        Quaternion wristTarget=transform.rotation*Quaternion.FromToRotation(Vector3.down,palmAxis);
        arm.upper.rotation=Quaternion.Slerp(arm.upper.rotation,upperTarget,weight);
        // A shielding forearm can point straight up. Blending from a fixed
        // downward axis flips the elbow as the wrist passes the vertical.
        // Swing from the posed forearm, retaining its twist under pressure.
        Quaternion lowerTarget=keepTwist
            ? Quaternion.FromToRotation(arm.lower.TransformDirection(Vector3.down),
                transform.TransformDirection(hand-elbow))*arm.lower.rotation
            : transform.rotation*Quaternion.FromToRotation(Vector3.down,(hand-elbow).normalized);
        arm.lower.rotation=Quaternion.Slerp(arm.lower.rotation,lowerTarget,weight);
        arm.end.rotation=Quaternion.Slerp(arm.end.rotation,wristTarget,weight);
    }

    void ArmPose(int i,float p,float blend,float running,float crouch,float drive,float kickSign,float save,float shotFinish)
    {
        int side=i*2-1;
        float a=Mathf.Cos(p*2*Mathf.PI)*blend;
        float balance=Mathf.Abs(localTravel.x)*blend;
        float spread=7+attention*(1-blend)*5+balance*14+crouch*16+drive*(side==kickSign?11:33);
        float swing=5+Mathf.Sin(wind*.63f+side)*2.2f+a*(18+running*27)*localTravel.z-crouch*14+drive*(side==kickSign?14:-12);
        float nearArm=Mathf.Clamp01(.5f+.5f*side*pressureSide);
        spread+=shield*(12+nearArm*25)+press*(11+nearArm*7);
        swing+=shield*Mathf.Lerp(-14,12,nearArm)-press*(13+nearArm*9);
        float prepBalance=i==plannedFoot?1:-1;
        spread+=backswing*(prepBalance>0?11:32);
        swing+=prepBalance*backswing*20;
        float flex=27+(1-blend)*(attention*17+side*5)+Mathf.Sin(wind*.48f+side)*2.8f+blend*(17+running*25)-a*13+crouch*16+shield*nearArm*12+press*11;
        float gaitArm=locomotionWeight*Ease(.17f,2.15f,move);
        float cycle=Mathf.Cos(2f*Mathf.PI*(p-.068f));
        float driveBack=Mathf.Max(0f,cycle);
        float reach=Mathf.Max(0f,-cycle);
        float naturalSwing=7f+localTravel.z*(driveBack*(17f+21f*running)-reach*(14f+16f*running));
        float outside=Mathf.Max(0f,-side*plantTurn), inside=Mathf.Max(0f,side*plantTurn);
        swing=Mathf.Lerp(swing,naturalSwing+outside*8f-inside*7f,gaitArm*.85f);
        spread+=gaitArm*(18f*outside+6f*inside);
        flex=Mathf.Lerp(flex,42f+22f*running+18f*reach-11f*driveBack+9f*inside,gaitArm*.83f);
        if(gaitCycleWeight>.001f)
        {
            var frame=gaitCycle.Sample(p);
            if(serranoRig)
            {
                // Ease in the jogging counter-swing during brisk approach
                // steps. Keep the elbow softer at the back of a slow walk.
                var jog=FootballerGait.AtSpeed(3.65f).Sample(p);
                float carry=Ease(1.02f,1.8f,move)*(1f-Ease(2.1f,3.65f,move));
                float trail=Ease(3f,27f,jog.arm);
                frame.elbow=Mathf.Lerp(frame.elbow,jog.elbow,carry*(.72f-.39f*trail));
                frame.arm=Mathf.Lerp(frame.arm,jog.arm,.62f*carry)+(4f+4f*trail)*carry;
            }
            swing=Mathf.Lerp(swing,frame.arm,gaitCycleWeight);
            // Preserve a relaxed elbow through the walk and bring the hand
            // higher on the forward swing as the runner picks up speed.
            flex=Mathf.Lerp(flex,frame.elbow,gaitCycleWeight);
            float opening=serranoRig ? 4.4f+running*1.1f : 5f+running*3f;
            spread=Mathf.Lerp(spread,opening,gaitCycleWeight);
        }
        if(shotWeight>0)
        {
            bool kickingArm=i==shotFoot;
            float resume=Ease(.155f,.275f,shotClock);
            // The counter-arm stays open through impact, then folds as the
            // shooting-side shoulder and bent elbow come through.
            float opening=kickingArm ? 19f+7f*shotTurn-15f*shotFinish+9f*resume : 61f+4f*shotTurn-36f*shotFinish;
            float sweep=kickingArm ? 27f-57f*shotTurn+14f*resume : -34f+55f*shotFinish;
            float elbow=kickingArm ? 49f+18f*shotFinish-18f*resume : 29f+22f*shotFinish;
            spread=Mathf.Lerp(spread,opening,shotWeight);
            swing=Mathf.Lerp(swing,sweep,shotWeight);
            flex=Mathf.Lerp(flex,elbow,shotWeight);
        }
        if(LoftedDelivery)
        {
            // The opposite arm counterbalances the final plant while the
            // striking-side shoulder rotates into the delivery.
            float counter=passWeight*Ease(-.26f,-.10f,passClock)*(1f-Ease(.08f,.25f,passClock));
            float across=passWeight*Ease(-.07f,.15f,passClock);
            bool striking=i==passFoot;
            float lift=loftedPass && FreeBalance ? 1f-Ease(-.04f,.13f,passClock) : 0f;
            if(!striking) counter=Mathf.Max(counter,lift*passWeight);
            spread=Mathf.Lerp(spread,striking?27f:68f+18f*lift,counter);
            swing+=striking ? 26f*counter-49f*across : -24f*counter+35f*across;
            flex=Mathf.Lerp(flex,striking?56f:24f,counter)+18f*across;
        }
        float follow=Mathf.Sin(2f*Mathf.PI*(p-.17f))*gaitArm*(1f-.7f*gaitCycleWeight);
        var hand=new Vector3(7+drive*8+Mathf.Sin(wind*.6f)*2+follow*8f,
            side*(16+running*9-4f*follow),side*(5+running*4-3f*follow));
        ShapeContactArm(i,ref spread,ref swing,ref flex,ref hand);
        spread+=jockey*18f+side*jockeySide*6f;
        flex+=jockey*7f;
        swing-=jockey*5f+side*jockeySide*9f;
        var arm=arms[i];
        float dive=save * (saveSide==side ? 1:.68f);
        arm.upper.localRotation=Quaternion.Euler(Mathf.Lerp(swing,-18,dive),side*(-4+balance*6),side*Mathf.Lerp(spread,115,dive));
        float roll=serranoRig ? -7f+gaitCycleWeight*(5f-running*2f) : -7f;
        arm.lower.localRotation=Quaternion.Euler(-Mathf.Lerp(flex,8,dive),side*(-7-drive*9),side*roll);
        arm.end.localRotation=Quaternion.Euler(hand);
    }

    void OnDestroy()
    {
        if(geometry) Destroy(geometry);
        if(authoredKitRenderer && authoredKitRenderer.sharedMesh) Destroy(authoredKitRenderer.sharedMesh);
    }
}
