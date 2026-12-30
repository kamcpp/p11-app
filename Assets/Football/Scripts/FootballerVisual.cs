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

    static Transform Joint(Transform parent,string name,Vector3 offset)
    {
        var t=new GameObject(name).transform;
        t.SetParent(parent,false); t.localPosition=offset; return t;
    }

    /// <summary>The shirts' crests as the sides now have them (UP12): a match of this platform's
    /// Teams', else the clip's own.</summary>
    internal static void RefreshCrests()
    {
        if (!kit) return;
        kit.SetTexture("_AtlasCrest",AthleteAppearance.CrestTexture(true));
        kit.SetTexture("_NovaCrest",AthleteAppearance.CrestTexture(false));
    }

    internal static Material SharedKit()
    {
        if(kit) return kit;
        var shader=Resources.Load<Shader>("AthleteKit");
        if(!shader) shader=Shader.Find("FootballPrompt/Athlete Kit");
        kit=new Material(shader){name="Footballers • dyed cloth, skin and leather"};
        kit.SetTexture("_PortraitAtlas",Resources.Load<Texture2D>("PlayerPortraits"));
        var squadUv=Resources.Load<Texture2D>("SquadPortraitUV");
        var squadFaces=squadUv ? squadUv : Resources.Load<Texture2D>("SquadFaceDetails");
        if (squadFaces) kit.SetTexture("_SquadFaceDetails",squadFaces);
        kit.SetFloat("_SquadUvAtlas",squadUv ? 1f : 0f);
        doruvaSkin=Resources.Load<Texture2D>("DoruvaSkin");
        if (doruvaSkin) kit.SetTexture("_DoruvaSkin",doruvaSkin);
        var doruvaNeck=Resources.Load<Texture2D>("DoruvaNeck");
        if (doruvaNeck) kit.SetTexture("_DoruvaNeck",doruvaNeck);
        var doruvaIris=Resources.Load<Texture2D>("DoruvaIris");
        if (doruvaIris) kit.SetTexture("_DoruvaIris",doruvaIris);
        var doruvaLimbDetail=Resources.Load<Texture2D>("DoruvaLimbDetail");
        if (doruvaLimbDetail) kit.SetTexture("_DoruvaLimbDetail",doruvaLimbDetail);
        var squadLimbDetails=Resources.Load<Texture2D>("SquadLimbDetails");
        if (squadLimbDetails) kit.SetTexture("_SquadLimbDetails",squadLimbDetails);
        var shirtNumbers=Resources.Load<Texture2D>("Atlas/Squad shirt panels");
        if (shirtNumbers) kit.SetTexture("_SquadNumerals",shirtNumbers);
        kit.SetTexture("_AtlasCrest",AthleteAppearance.CrestTexture(true));
        kit.SetTexture("_NovaCrest",AthleteAppearance.CrestTexture(false));
        var knit=Resources.Load<Texture2D>("MatchMaterials/JerseyKnit");
        var leather=Resources.Load<Texture2D>("MatchMaterials/SyntheticLeather");
        var skin=Resources.Load<Texture2D>("MatchMaterials/SkinPores");
        var curls=Resources.Load<Texture2D>("MatchMaterials/CurlFibers");
        var prints=Resources.Load<Texture2D>("MatchMaterials/ClubPrints");
        if (knit)
        {
            kit.SetTexture("_KnitSurface",knit);
            kit.SetFloat("_KnitBlend",1f);
        }
        if (leather)
        {
            kit.SetTexture("_LeatherSurface",leather);
            kit.SetFloat("_LeatherBlend",1f);
        }
        if (skin)
        {
            kit.SetTexture("_SkinSurface",skin);
            kit.SetFloat("_SkinBlend",1f);
        }
        if (curls)
        {
            kit.SetTexture("_CurlSurface",curls);
            kit.SetFloat("_CurlBlend",1f);
        }
        if (prints)
        {
            kit.SetTexture("_ClubPrints",prints);
            kit.SetFloat("_PrintBlend",1f);
        }
        return kit;
    }

    public void Initialize(int index,bool home,bool keeper,int shirtNumber,bool official=false)
        => Initialize(index, home, keeper, shirtNumber, official, null);

    internal void InitializeGenerated(int index, PlayerStudio player, bool seated=false)
    {
        if(hips) return;
        if(!player.serrano || player.generatedNumber<1)
            throw new System.ArgumentException("Expected a generated squad player.");
        SetupRig(index,!player.awayKit,player.GeneratedKeeper,player.generatedNumber,false,player.shinOffset);
        BuildSerrano(player,seated);
    }

    int SetupRig(int index,bool home,bool keeper,int shirtNumber,bool official,float lowerLegOffset)
    {
        this.keeper=keeper;
        this.official=official;
        femur=Femur-lowerLegOffset;
        tibia=Tibia+lowerLegOffset;
        int seed=Mathf.Abs(index*17+shirtNumber*3+(home?1:28));
        scale=(keeper?1.075f:1.02f)+(seed%11)*.006f;
        transform.localScale=Vector3.one*scale;
        phase=startPhase=(seed*.618034f)%1;
        wind=startWind=(seed*.7548777f)%1*Mathf.PI*2;
        strikingSide=(seed&1);
        hips=Joint(transform,"Pelvis",Vector3.up*.948f);
        chest=Joint(hips,"Spine",Vector3.zero);
        return seed;
    }

    internal void Initialize(int index,bool home,bool keeper,int shirtNumber,bool official,SquadProfiles.Player profile)
    {
        if(hips) return;
        int seed=SetupRig(index,home,keeper,shirtNumber,official,profile?.lowerLegLengthOffset ?? 0f);
        if(profile?.studio != null && profile.studio.serrano)
        {
            BuildSerrano(profile.studio);
            return;
        }
        var mesh=new AthleteMesh(transform);
        var authoredKit = !keeper && !official && profile != null && profile.fitAtlasKit && profile.club == "Atlas FC"
            ? AuthoredAtlasKit.Shared : null;
        var authoredShorts = authoredKit == null && !official && profile?.Fit != null
            ? AuthoredAtlasKit.Shared : null;
        var appearance=new AthleteAppearance(mesh,index,home,keeper,shirtNumber,official,profile,authoredKit != null);
        ShirtColor=appearance.Shirt; IsKeeper=keeper;
        float neckHeight=.529f*appearance.TorsoLength+(profile?.neckLengthOffset ?? 0f);
        neck=Joint(chest,"Neck",new Vector3(0,neckHeight,-.001f));
        head=Joint(neck,"Head",new Vector3(0,.004f,.002f));
        head.localScale=new Vector3(.965f+.009f*(seed%8),.976f+.007f*(seed%7),.980f+.006f*(seed%8));
        if (profile != null)
        {
            float restHeight = hips.localPosition.y + neck.localPosition.y +
                head.localPosition.y + appearance.ScalpHeight * head.localScale.y;
            scale = profile.heightCm / (100f * restHeight);
            transform.localScale = Vector3.one * scale;
        }
        appearance.Body(hips,chest,neck);
        appearance.Head(head);
        if (!keeper && !official)
        {
            headContactSamples = mesh.HeadContactSamples(head,profile?.studio != null);
            if (authoredKit == null) chestContactSamples = mesh.ChestContactSamples(chest);
        }
        for(int i=0;i<2;i++)
        {
            int side=i*2-1;
            string prefix=side<0?"L ":"R ";
            var leg=legs[i]; var arm=arms[i];
            leg.upper=Joint(hips,prefix+"hip",new Vector3(side*HipSpacing,0,0));
            leg.lower=Joint(leg.upper,prefix+"knee",Vector3.down*femur);
            leg.end=Joint(leg.lower,prefix+"ankle",Vector3.down*tibia);
            arm.upper=Joint(chest,prefix+"shoulder",new Vector3(side*appearance.ShoulderWidth,.418f*appearance.TorsoLength,-.001f));
            arm.lower=Joint(arm.upper,prefix+"elbow",Vector3.down*upperArmLength);
            arm.end=Joint(arm.lower,prefix+"wrist",Vector3.down*forearmLength);
            appearance.Leg(leg.upper,leg.lower,leg.end,side);
            appearance.Arm(arm.upper,arm.lower,arm.end,side);
        }
        if (authoredShorts == null)
            appearance.ConnectShorts(hips,legs[0].upper,legs[1].upper);
        skinRenderer=gameObject.AddComponent<SkinnedMeshRenderer>();
        geometry=mesh.Install(skinRenderer,SharedKit(),hips);
        if (authoredKit != null)
            authoredKitRenderer=authoredKit.Fit(transform,hips,chest,neck,profile,shirtNumber,out chestContactSamples);
        else if (authoredShorts != null)
            authoredKitRenderer=authoredShorts.Fit(transform,hips,chest,neck,profile,shirtNumber,out _,shortsOnly:true);
        if (profile != null)
        {
            var properties = new MaterialPropertyBlock();
            properties.SetFloat(SquadFaceIndex, profile.portraitIndex + 1);
            if (profile.Fit != null)
            {
                properties.SetFloat(RefinedKit, 1f);
                if (authoredKit == null)
                {
                    properties.SetFloat(KitNumber, Mathf.Clamp(shirtNumber,1,99));
                    properties.SetFloat(DarkKitNumber, keeper && home ? 1f : 0f);
                }
            }
            if (doruvaSkin && profile.club == "Atlas FC" && profile.number == 3)
                properties.SetFloat(DoruvaLikeness, 1f);
            if (profile.studio)
            {
                profile.studio.Apply(properties);
                studioProperties=properties;
                exertion=geometry.GetBlendShapeIndex(AthleteMesh.ExertionShape);
            }
            skinRenderer.SetPropertyBlock(properties);
        }
        jerseyTrail=geometry.GetBlendShapeIndex(AthleteMesh.JerseyTrailShape);
        if (jerseyTrail>=0)
        {
            jerseyLeft=geometry.GetBlendShapeIndex(AthleteMesh.JerseyLeftShape);
            jerseyRight=geometry.GetBlendShapeIndex(AthleteMesh.JerseyRightShape);
        }
        eyeBlink=geometry.GetBlendShapeIndex(AthleteMesh.BlinkShape);
        bootFlex[0]=geometry.GetBlendShapeIndex(AthleteMesh.LeftBootShape);
        bootFlex[1]=geometry.GetBlendShapeIndex(AthleteMesh.RightBootShape);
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

    void BuildLegGoal(int i,float p,float blend,float running,float cadence,float crouch,float strike,float k,float save,bool controlsBall)
    {
        int side=i*2-1;
        float forwardRun=Mathf.Clamp01(localTravel.z);
        float freeGait=keeper || official || preparing || controlsBall ? 0 :
            Ease(.46f,.66f,strikeTime)*(1f-Ease(.02f,.14f,reception))*(1f-Ease(.1f,.52f,press));
        float shuffle=keeper?KeeperShuffle:freeGait*Ease(.35f,.86f,Mathf.Abs(localTravel.x))*
            Ease(.50f,1.75f,move)*(1f-Ease(3.2f,4.4f,move));
        float stance=Mathf.Lerp(.57f,Mathf.Lerp(.43f,.30f,forwardRun),running);
        stance=Mathf.Lerp(stance,.46f,shuffle);
        if(gaitCycleWeight>.001f)
            stance=Mathf.Lerp(stance,gaitCycle.Stance,gaitCycleWeight);
        // Shorten a support step during a cut or brake so the other foot can
        // come down sooner. Keep the existing cadence and contact preparation.
        float openPlay=freeGait*Ease(1.95f,3.6f,contactLocal.magnitude);
        float backpedal=openPlay*Ease(.27f,.87f,-localTravel.z);
        float turning=Mathf.Max(Ease(.22f,.94f,pivot),Mathf.Abs(plantTurn)*.89f);
        float brakingStep=Ease(.28f,.73f,braking);
        float redirect=openPlay*Ease(.65f,3.1f,move)*Mathf.Max(turning,brakingStep);
        redirect=Mathf.Max(redirect,backpedal*.55f*Ease(.5f,1.8f,move));
        stance=Mathf.Lerp(stance,Mathf.Max(.25f,stance*.72f),redirect);
        float natural=locomotionWeight*Ease(.22f,1.70f,move);
        float mocapWeight=MocapPoseWeight;
        var captured=i==0?sprintPose.left:sprintPose.right;
        stance=Mathf.Lerp(stance,SquadSprintMotion.Stance,mocapWeight);
        float outside=Mathf.Max(0f,-side*plantTurn);
        float inside=Mathf.Max(0f,side*plantTurn);
        float duty=Mathf.Clamp(stance+outside*.064f-inside*.019f,.24f,.68f);
        ref var plant=ref plants[i];
        if (plant.cycleStance<=0f || p<plant.cyclePhase) plant.cycleStance=duty;
        plant.cyclePhase=p;
        stance=Mathf.Lerp(stance,plant.cycleStance,natural*.93f);
        stance=Mathf.Lerp(stance,SupportDuration(cadence),strideFit);
        // Reduce stance time together with reach so the studs stay still
        // while the player travels over a shorter supporting step.
        float carryStep=preparing?0f:closeStride*(1f-Mathf.Max(passWeight,shotWeight));
        float supportSpan=Mathf.Lerp(.51f,.72f,running)*cadence/Mathf.Max(.1f,move);
        stance=Mathf.Lerp(stance,Mathf.Min(stance,supportSpan),carryStep);
        // A pivot can move the intended ankle far across its reference arc
        // while the last touchdown still lies within reach.
        float plantedReach=Mathf.Lerp(.21f,.48f,natural);
        plantedReach+=.12f*natural*Mathf.Max(Mathf.Abs(plantTurn),turning);
        // The foot travels backwards at body speed during stance. The airborne phase
        // uses a smooth curve for recovery, plus toe lift before heel strike.
        // Shorter lateral steps avoid bracing across an unnaturally wide base.
        float reach=Mathf.Min(Mathf.Lerp(.55f,.36f,shuffle),move*stance/(2*cadence));
        reach*=1f-natural*(.19f*Mathf.Max(turning,brakingStep)+.08f*Mathf.Abs(localTravel.x));
        float stride,lift,pitch,freePitch;
        float heelStrike=Mathf.Lerp(-Mathf.Lerp(8f,12f,running),7f,backpedal);
        float pushOff=Mathf.Lerp(Mathf.Lerp(21f,42f,running*forwardRun),16f,backpedal);
        if(p<stance)
        {
            float t=p/stance;
            stride=Mathf.Lerp(reach,-reach,t);
            lift=0;
            pitch=Mathf.Lerp(-11,0,Mathf.SmoothStep(0,1,t*3))
                +(19+running*12)*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.57f,1,t));
            freePitch=Mathf.Lerp(heelStrike,0,Mathf.SmoothStep(0,1,t*3.3f))
                +pushOff*Ease(.52f,1,t);
        }
        else
        {
            float t=(p-stance)/(1-stance),arc=Mathf.Sin(Mathf.PI*t);
            stride=Mathf.Lerp(-reach,reach,Mathf.SmoothStep(0,1,t));
            // Near each end of the swing the boot should move less in world
            // space, despite the runner continuing to travel forward.
            float room=Ease(4.7f,7.5f,contactLocal.magnitude)*Ease(3.1f,5.1f,move)*
                (1f-Ease(.12f,.76f,pivot));
            if(plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0f)
                room*=Ease(.35f,.52f,plannedIn);
            if(!SprintTouchActive && reception<.08f)
            {
                float naturalSwing=natural*(1f-.47f*Mathf.Abs(plantTurn));
                float leaving=SwingVelocityCorrection(t,Mathf.Lerp(.23f,.34f,naturalSwing));
                float arriving=SwingVelocityCorrection(1f-t,Mathf.Lerp(.28f,.52f,naturalSwing));
                float duration=(1f-stance)/cadence;
                float lead=Mathf.Lerp(room*freeGait*.86f,Mathf.Lerp(.96f,.63f,running),naturalSwing);
                float release=Mathf.Lerp(room*freeGait*.37f,.57f,naturalSwing);
                stride+=move*duration*(arriving*lead-leaving*release);
            }
            // A runner folds the heel as it leaves the ground, then drives
            // the knee forward. A symmetric arc reads like marching at speed.
            float recovery=Mathf.Sin(Mathf.PI*Mathf.Pow(t,.72f));
            lift=.076f*arc+running*Mathf.Lerp(.07f,.26f,forwardRun)*recovery;
            float foldedHeel=Mathf.Sin(Mathf.PI*Mathf.Pow(t,.59f));
            float rollover=Ease(0f,.12f,t);
            float runningLift=.088f*arc+running*Mathf.Lerp(.062f,.256f,forwardRun)*foldedHeel*rollover;
            runningLift*=1f-.22f*Mathf.Abs(plantTurn);
            lift=Mathf.Lerp(lift,runningLift,natural*.89f);
            // Fold the unloaded leg back under the hip before it reaches into
            // the next step. The quicker pickup also clears the old turn line.
            float pickup=Ease(0f,.24f,t)*(1f-Ease(.31f,.66f,t));
            float recoveryLoad=natural*Mathf.Max(.82f*running,turning);
            stride+=reach*.78f*pickup*recoveryLoad;
            lift+=.076f*pickup*recoveryLoad;
            pitch=(27+running*17)*(1-t)-14*Mathf.Sin(t*Mathf.PI*.74f);
            freePitch=Mathf.Lerp(pushOff,heelStrike,Mathf.SmoothStep(0,1,t))-12f*arc;
        }
        if(gaitCycleWeight>.001f)
        {
            var frame=gaitCycle.Foot(p,stance);
            stride=Mathf.Lerp(stride,frame.stride*reach,gaitCycleWeight);
            lift=Mathf.Lerp(lift,p<stance?0f:frame.lift,gaitCycleWeight);
            pitch=Mathf.Lerp(pitch,frame.pitch,gaitCycleWeight);
            freePitch=Mathf.Lerp(freePitch,frame.pitch,gaitCycleWeight);
        }
        lift*=1f-.28f*carryStep;
        float pitchScale=blend*Mathf.Abs(localTravel.z);
        pitch*=pitchScale;
        freePitch*=pitchScale;
        float stepWidth=HipSpacing+.022f+attention*.024f*(1-blend)+.075f*crouch+.058f*readyLoad;
        stepWidth+=natural*(.052f*outside-.019f*inside)+.098f*jockey;
        var goal=new Vector3(side*stepWidth,Ankle,side*(.048f+attention*.038f)*(1-blend));
        goal+=localTravel*stride;
        // A lateral recovery step closes the stance without crossing the knees.
        float narrow=keeper?Mathf.Lerp(.052f,.112f,shuffle):.052f;
        goal.x=side*Mathf.Max(narrow,side*goal.x);
        goal.y+=lift*blend;
        float footYaw=side*(4+crouch*7+jockey*9);
        float travelYaw=Mathf.Atan2(localTravel.x,Mathf.Max(.28f,localTravel.z))*Mathf.Rad2Deg;
        footYaw+=natural*Mathf.Clamp(travelYaw*.64f+plantTurn*(12f+11f*outside),-34f,34f);
        float capturedGround=0f;
        if(mocapWeight>.001f)
        {
            float mocapLift=captured.lift-.26f*Mathf.Max(0f,captured.lift-.035f)*mocapCarryBlend;
            mocapLift=Mathf.Max(0f,mocapLift-Mathf.Lerp(.041f,.008f,Ease(3.5f,6f,move*scale)));
            capturedGround=1f-Ease(.006f,.047f,mocapLift);
            var target=new Vector3(side*Mathf.Max(.028f,side*captured.ankle.x+.024f),Ankle+mocapLift,captured.ankle.z);
            goal=Vector3.Lerp(goal,target,mocapWeight);
            lift=Mathf.Lerp(lift,mocapLift,mocapWeight);
            footYaw=Mathf.LerpAngle(footYaw,captured.yaw,mocapWeight);
            pitch=Mathf.LerpAngle(pitch,captured.pitch,mocapWeight);
            freePitch=Mathf.LerpAngle(freePitch,captured.pitch,mocapWeight);
        }
        if(strideFit>0f) RollStride(side,p,stance,cadence,ref goal,ref lift,ref pitch,ref freePitch);
        StabilizeFoot(i,p,stance,blend,strike,plantedReach,Mathf.Max(openPlay*turning,Mathf.Abs(plantTurn)),
            natural,ref goal,ref footYaw);
        Vector3 gaitGoal=goal;
        ShapeShoulderStep(i,p,stance,ref goal);
        ApproachBall(i,p,stance,blend,strike,controlsBall,ref goal,ref footYaw,ref pitch);
        // General dribbling guides the swing. A timed touch or a contested
        // reach may still take over the foot when it plays the ball.
        if(controlsBall && Mathf.Max(shield,press)<.08f && i!=shoulderStepFoot)
            gaitGoal=goal;
        PoseContact(i,strike,k,ref goal,ref footYaw,ref pitch);
        PoseDribbleTap(i,controlsBall,ref goal,ref footYaw,ref pitch);
        float action=Ease(.018f,.087f,(goal-gaitGoal).magnitude);
        if(mocapWeight>.001f)
        {
            // A timed tap owns the striking boot even when its target happens
            // to sit near the underlying stride.
            float tap=dribbleTap.foot==i?dribbleTap.Weight(dribbleTap.Age(matchSampleTime)):0f;
            float recovery=recoveringTap.foot==i?recoveringTap.Weight(recoveringTap.Age(matchSampleTime)):0f;
            action=Mathf.Max(action,Mathf.Max(tap,recovery)*DribbleHandoff());
        }
        goal.x+=side*save*.11f;
        float contactLift=Mathf.Max(0,Mathf.Sin(Mathf.Deg2Rad*pitch))*.166f
                        +Mathf.Max(0,-Mathf.Sin(Mathf.Deg2Rad*pitch))*.055f;
        pitch=Mathf.Lerp(pitch,freePitch,freeGait);
        Quaternion bootRotation=Quaternion.Euler(pitch,footYaw,0);
        goal.y+=contactLift*(1f-freeGait);
        if(freeGait>.001f)
        {
            // Counter the rotation around the ankle so the loaded studs keep
            // their mark on the turf as the heel lands or the forefoot pushes off.
            Vector3 stud=pitch<0?HeelStud:ForefootStud;
            goal+=(Quaternion.Euler(0,footYaw,0)*stud-bootRotation*stud)*(freeGait*(1f-mocapWeight*(1f-strideFit)));
        }
        // Start loading the next support leg on its way down.
        bool planted=plants[i].planted;
        float landing=planted?1f:Ease(.88f,.99f,p);
        float supportWeight=SprintTouchActive?0f:openPlay*Ease(.55f,1.7f,move)*landing;
        float stanceProgress=planted?p/stance:0f;
        float pressure=planted ?
            Mathf.Lerp(.18f,1f,Ease(0f,.25f,stanceProgress))*(1f-.89f*Ease(.59f,1f,stanceProgress)) :
            .18f*landing;
        pressure*=natural*Mathf.Lerp(.88f,1f,outside);
        float floorY=goal.y-lift*blend;
        float soleWeight=mocapWeight*(1f-action)*(1f-strideFit);
        if(soleWeight > .001f)
        {
            // Stance is solved against this rig's outsole and boot pitch.
            float mocapFloor=-AthleteAppearance.BootBottom(pitch)-.001f;
            floorY=Mathf.Lerp(floorY,mocapFloor,soleWeight);
            goal.y=Mathf.Lerp(goal.y,mocapFloor+lift*blend,soleWeight);
            supportWeight=Mathf.Lerp(supportWeight,capturedGround,soleWeight);
            pressure=Mathf.Lerp(pressure,capturedGround*.79f,soleWeight);
        }
        if(strideFit>0f)
        {
            float load=planted?1f-Ease(.57f,1f,p/stance):0f;
            supportWeight=Mathf.Lerp(supportWeight,load,strideFit);
            pressure=Mathf.Lerp(pressure,load*Ease(0,.22f,p/stance),strideFit);
        }
        if(supportWeight>.001f)
        {
            // Include the toe and sole beyond the stud used as the pivot.
            float ankleOnTurf=-AthleteAppearance.BootBottom(pitch)-.0028f/scale;
            float clearance=Mathf.Clamp(ankleOnTurf-floorY,0f,supportWeight*.026f);
            floorY+=clearance;
            if(planted) goal.y+=clearance;
        }
        float swingProgress=Mathf.InverseLerp(stance,1f,p);
        float releaseProgress=Mathf.Lerp(.15f,.24f,braking);
        // Give the authored toe roll time to clear the turf. The contact
        // solver already fades the footprint as the studs rise.
        releaseProgress=Mathf.Lerp(releaseProgress,.34f,gaitCycleWeight);
        float releaseStart=Mathf.Lerp(.055f,.22f,gaitCycleWeight);
        float groundWindow=Mathf.Max(1f-Ease(releaseStart,releaseProgress,swingProgress),Ease(.76f,.93f,swingProgress));
        float movement=Mathf.Max(Ease(.17f,.91f,move),Ease(.12f,.55f,braking));
        float groundContact=Ease(.28f,.84f,locomotionWeight)*movement*
            (1f-action)*groundWindow;
        groundContact=Mathf.Lerp(groundContact,capturedGround*(1f-action),mocapWeight);
        groundContact=Mathf.Lerp(groundContact,planted?1f:(p<.78f?1-Ease(.005f,.036f,lift):0f),strideFit*(1-action));
        legGoals[i]=new LegGoal{ ankle=goal, boot=bootRotation, floorY=floorY,
            supportWeight=supportWeight, pressure=pressure, groundContact=groundContact, mocapWeight=soleWeight };
    }

    static float SwingVelocityCorrection(float time,float window)
    {
        float progress=Mathf.Clamp01(time/window);
        float remaining=1f-progress;
        return time*remaining*remaining*remaining*(1f+3f*progress);
    }

    void SettleOnSupport(float dt)
    {
        float load=0f;
        float bentLegReach=femur+tibia-.017f;
        for(int i=0;i<2;i++)
        {
            var target=legGoals[i];
            if(target.supportWeight<=.001f) continue;
            Vector3 toHip=transform.InverseTransformPoint(legs[i].upper.position)-target.ankle;
            toHip.y+=target.ankle.y-target.floorY;
            float horizontalSquared=toHip.x*toHip.x+toHip.z*toHip.z;
            // Fit the hip above the target while keeping a little knee flex.
            float reachableHeight=Mathf.Sqrt(Mathf.Max(0f,bentLegReach*bentLegReach-horizontalSquared));
            load=Mathf.Max(load,Mathf.Clamp(toHip.y-reachableHeight,0f,.094f)*target.supportWeight);
        }
        stanceLoad=Mathf.Lerp(stanceLoad,load,Damp(load>stanceLoad?47f:22f,dt));
        if(keeper || official || preparing || SprintTouchActive || carry>.36f || !ballAvailable) return;
        float room=Ease(2.00f,3.55f,contactLocal.magnitude)*Ease(.48f,.67f,strikeTime)*(1f-Ease(.02f,.14f,reception));
        hips.localPosition-=Vector3.up*(Mathf.Lerp(stanceLoad,load,load>stanceLoad?.72f:0f)*room);
    }

    const float ControlKneeBend=25f;

    // The final touch and challenge layers can move either ankle after
    // gait support has positioned the pelvis. Resolve them together before
    // solving either knee, so both legs share the same pelvis adjustment.
    void FitActionReach()
    {
        if(official || AtlasFootwork || ReactingToFoul || !ballAvailable ||
            slideWeight>.01f || headerIn>0f) return;

        // A keeper can run into position with the same reach limits as
        // an outfielder. Leave dives and collections to the save pose.
        if(keeper && (move<.4f || grip>.01f || collectWeight>.01f || saveTime<.72f ||
            (attemptAge>=0f && attemptAge<DiveDuration))) return;

        bool pickup=SprintTouchActive;
        bool recovery=tackleLossWeight>.001f || slideLift>0f;
        bool challenge=tackleBrace>.001f || tackleWeight>.001f || tackleRecovery>.001f;
        bool followThrough=!preparing && strikeTime>.05f && (passWeight>.001f || shotWeight>.001f);
        bool dribbling=FreeBalance && !preparing && passWeight<=.01f && shotWeight<=.01f &&
            move>=1.6f && (carry>=.1f || reception>=.1f || cue==MatchFeed.ContactKind.DribbleTap);
        if(!keeper && !pickup && !recovery && !challenge && !followThrough &&
            !ApplyingCushion && !dribbling) return;

        float maxReach=femur+tibia-.0005f;
        // Allow the kicking leg to extend through the delivery. Keep
        // more flex during a challenge and when landing over a tackle.
        float bend=recovery ? 32f : ControlKneeBend;
        if(!recovery && !pickup)
        {
            if(followThrough) bend=19f;
            else if(challenge) bend=21f;
        }
        float reach=ReachAtBend(bend);
        // During the lunge, release the hip as soon as the boot lifts.
        // Pulling the pelvis after a swinging foot makes the torso dip.
        const float tackleClearance=.021f;
        float plantHeight=challenge ? tackleClearance : .070f;
        float swingHeight=challenge ? tackleClearance : .032f;

        // Blend into the limit over the last few centimetres so the
        // knee can keep moving as the foot approaches full extension.
        const float blend=.012f;
        float Excess(float distance)
        {
            float x=distance-reach;
            if(x<=-blend) return 0f;
            return x>=blend ? x : (x+blend)*(x+blend)/(4f*blend);
        }
        float timeToTouch=Mathf.Abs(sprintTime-sprintDuration);
        bool needsReach=false;
        Vector3 shift=Vector3.zero;
        for(int i=0;i<2;i++)
        {
            ref var goal=ref legGoals[i];
            Vector3 hip=transform.InverseTransformPoint(legs[i].upper.position);
            Vector3 offset=goal.ankle-hip;
            float length=offset.magnitude;
            if(length<=reach-blend) continue;

            // Start from the boot position the original solve could reach.
            // Move the hips toward a planted foot or an imminent touch.
            needsReach=true;
            Vector3 axis=offset/length;
            length=Mathf.Min(length,maxReach);
            goal.ankle=hip+axis*length;
            float sole=goal.ankle.y*scale+BootSoleHeight(goal.boot);
            float plant=1f-Ease(.012f,plantHeight,sole);
            float ball=1f-StepClearance(i,hip,goal.ankle,goal.boot);
            float load=Mathf.Max(plant,ball);
            if(pickup && i==sprintFoot)
                load=Mathf.Max(load,1f-Ease(.034f,.10f,timeToTouch));
            shift+=axis*(load*Excess(length));
        }
        if(!needsReach) return;
        hips.localPosition+=Vector3.ClampMagnitude(shift,maxReach-reach);

        // Absorb the remaining reach in the swing leg. Keep loaded studs
        // fixed and preserve the receiving mark through impact.
        for(int i=0;i<2;i++)
        {
            ref var goal=ref legGoals[i];
            Vector3 hip=transform.InverseTransformPoint(legs[i].upper.position);
            Vector3 offset=goal.ankle-hip;
            float length=offset.magnitude;
            float correction=Excess(length);
            if(correction<=0f) continue;
            if(pickup && i==sprintFoot && timeToTouch<.034f) continue;
            float sole=goal.ankle.y*scale+BootSoleHeight(goal.boot);
            correction*=Ease(.012f,swingHeight,sole);
            Vector3 step=goal.ankle-offset*(correction/length);
            if(StepClearance(i,hip,step,goal.boot)>0f && StepClearance(i,hip,goal.ankle,goal.boot)>0f)
                goal.ankle=step;
        }
    }

    readonly Vector3[] bendHistory=new Vector3[2];

    // A volley can put the ankle directly in front of the hip. Projecting
    // a forward pole then changes sign as the leg passes through horizontal.
    // Turn the previous pole in the new bend plane without moving the boot.
    public static Vector3 ContinuousKneePole(Vector3 axis,Vector3 previous,Vector3 desired,float maxDegrees)
    {
        Vector3 start=Vector3.ProjectOnPlane(previous,axis);
        if(start.sqrMagnitude<.0001f) return desired;
        start.Normalize();
        if(desired.sqrMagnitude<.0001f) return start;
        float angle=Vector3.SignedAngle(start,desired,axis);
        return Mathf.Abs(angle)<=maxDegrees ? desired :
            Quaternion.AngleAxis(Mathf.Clamp(angle,-maxDegrees,maxDegrees),axis)*start;
    }

    // Collection, dives and post-contact poses can replace the gait's
    // knee plane. Check the finished pose, keeping the planted boot fixed.
    void StabilizeKneeDirections(float dt)
    {
        for(int i=0;i<2;i++)
        {
            var leg=legs[i];
            var hip=leg.upper.position;
            var ankle=leg.end.position;
            var axis=(ankle-hip).normalized;
            var bend=Vector3.ProjectOnPlane(leg.lower.position-hip,axis).normalized;
            var previous=bendHistory[i];
            if(Vector3.Dot(previous,bend)>.97f) continue;
            var direction=ContinuousKneePole(axis,previous,bend,dt*870f);
            if((direction-bend).sqrMagnitude<.00001f) continue;
            var boot=leg.end.rotation;
            AimBentLimb(leg,ankle,femur,tibia,direction);
            leg.end.rotation=boot;
        }
    }

    void SolveLegAim(int i,Vector3 goal,Quaternion bootRotation,Vector3 kneePole=default,float mocap=0f,float stepTime=0f)
    {
        var leg=legs[i];
        int side=i*2-1;
        Vector3 hip=transform.InverseTransformPoint(leg.upper.position);
        if(clearingFoulMark && !preparing && !hasKickPlant && shotWeight<.01f && passWeight<.01f)
            goal=ClearFoulMark(i,goal,bootRotation);
        Vector3 aim=goal-hip;
        float minimum=Mathf.Lerp(.10f,Mathf.Abs(femur-tibia)+.012f,slideGround);
        float d=Mathf.Clamp(aim.magnitude,minimum,femur+tibia-Mathf.Lerp(.0005f,.009f,shotWeight));
        if(kneePole.sqrMagnitude<.001f)
        {
            float flexed=FlexedDistance(i,d);
            // The sprint tuck runs after the boot solve. Ease into its
            // shorter leg length from the bend at the previous sample.
            if(livePose && stepTime>.0001f && stepTime<.075f && priorBend[i]>0f)
                flexed=Mathf.Max(flexed,Mathf.Min(d,ReachAtBend(Mathf.Min(155f,priorBend[i]+stepTime*720f))));
            d=flexed;
        }
        Vector3 axis=aim.normalized;
        Vector3 kneeForward=new Vector3(side*.075f,0,1);
        Vector3 bootForward=bootRotation*Vector3.forward;
        bootForward.y=0f;
        kneeForward=Vector3.Lerp(kneeForward,bootForward.normalized,
            locomotionWeight*Ease(.27f,1.32f,move)*(.37f+.35f*Mathf.Abs(plantTurn)));
        if(shotWeight>0)
        {
            Vector3 plane=swingDirection+new Vector3(side*(i==shotFoot?.19f:.12f),0,0);
            kneeForward=Vector3.Lerp(kneeForward,plane,shotWeight);
        }
        bool foulPose=kneePole.sqrMagnitude>.001f;
        if(foulPose) kneeForward=kneePole;
        else if(slideGround>0f) kneeForward=SlideKneeAim(i,kneeForward);
        else if(mocap>.001f)
        {
            var captured=i==0?sprintPose.left:sprintPose.right;
            kneeForward=Vector3.Slerp(kneeForward,captured.knee,mocap);
        }
        Vector3 forward=Vector3.ProjectOnPlane(kneeForward,axis).normalized;
        if(livePose && !keeper && !official && !AtlasFootwork && !foulPose && slideGround<=0f &&
            stepTime>.0001f && stepTime<.075f && passWeight>.01f && passFoot==i &&
            (passClock<0f ? plannedPoint.y : contactPoint.y)>.45f)
            forward=ContinuousKneePole(axis,transform.InverseTransformDirection(bendHistory[i]),forward,stepTime*870f);
        float hipToBend=(femur*femur-tibia*tibia+d*d)/(2*d);
        float across=Mathf.Sqrt(Mathf.Max(0,femur*femur-hipToBend*hipToBend));
        if(foulPose) forward=GroundedBend(forward,axis,hip+axis*hipToBend,across,.081f);
        else if(slideGround>0f) forward=ClearSlideKnee(i,axis,hip+axis*hipToBend,across,forward);
        Vector3 knee=hip+axis*hipToBend+forward*across;
        Vector3 ankle=hip+axis*d;
        leg.upper.rotation=transform.rotation*Quaternion.FromToRotation(Vector3.down,(knee-hip).normalized);
        leg.lower.rotation=transform.rotation*Quaternion.FromToRotation(Vector3.down,(ankle-knee).normalized);
        leg.end.rotation=transform.rotation*bootRotation;
    }

    void StabilizeFoot(int i,float phaseInStride,float stance,float gait,float strike,
        float plantedReach,float turningPlant,float natural,ref Vector3 goal,ref float footYaw)
    {
        ref var plant=ref plants[i];
        bool support=phaseInStride<stance && gait>.04f && strike<.03f;
        if(support)
        {
            if(!plant.planted)
            {
                plant.worldPosition=transform.TransformPoint(goal);
                if (plant.swingTracked)
                {
                    Vector3 carry=plant.swingPosition-plant.worldPosition;
                    carry.y=0f;
                    // Reuse the landing mark already reached by the swing,
                    // then put the body's weight over it in the support phase.
                    plant.worldPosition+=Vector3.ClampMagnitude(carry,.167f*scale)*natural;
                }
                plant.groundYaw=yaw+footYaw;
            }
            float yawLimit=Mathf.Lerp(48f,61f,natural);
            float fixedYaw=Mathf.Clamp(Mathf.DeltaAngle(yaw+footYaw,plant.groundYaw),-yawLimit,yawLimit);
            float roll=turningPlant*.85f*Ease(.58f,.96f,phaseInStride/stance);
            plant.yawOffset=fixedYaw*(1f-roll);
            Vector3 offset=transform.InverseTransformPoint(plant.worldPosition)-goal;
            offset.y=0;
            // Steer around the loaded forefoot while the rest of the boot turns.
            if(roll>.001f)
            {
                var flat=Quaternion.Euler(0,footYaw+fixedYaw,0);
                var rotated=Quaternion.Euler(0,footYaw+plant.yawOffset,0);
                offset+=flat*ForefootStud-rotated*ForefootStud;
            }
            footYaw+=plant.yawOffset;
            // Bound reach if a simulation correction accelerates the root mid-step.
            plant.liftOffset=Vector3.ClampMagnitude(offset,plantedReach);
            if (directionalStepFreedom > 0f)
                plant.liftOffset*=1f-DirectionalAnchorRelease(i,goal+plant.liftOffset);
            goal+=plant.liftOffset;
        }
        else
        {
            float swing=Mathf.InverseLerp(stance,1,phaseInStride);
            float release=1f-Ease(0f,Mathf.Lerp(.32f,.17f,natural),swing);
            if(strike>.03f || gait<=.04f)
            {
                plant.liftOffset=Vector3.zero;
                plant.yawOffset=0;
            }
            footYaw+=plant.yawOffset*release;
            goal+=plant.liftOffset*release;
            plant.swingPosition=transform.TransformPoint(goal);
            plant.swingTracked=swing>.69f && strike<.03f && natural>.10f;
        }
        plant.planted=support;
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
