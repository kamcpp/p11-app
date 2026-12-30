using UnityEngine;

public sealed partial class FootballerVisual
{
#if UNITY_EDITOR
    public static Transform ReviewBall(Transform parent) => PitchBall.Build(parent);
#endif
    Vector3 attemptDirection, attemptOrigin, attemptVelocity;
    float attemptArrival, attemptRange, attemptAimHeight;
    int goalEnd;
    float collectWeight;
    KeeperGatherPose gatheringPose;
    bool catchPlanted;
    Vector3 catchBase, catchForward;
    float leadSide;
    float attemptHeight, attemptAge = -1f, setAge = -1f, ready;
    float readyShift, readyLoad;
    float attemptWeight;
    internal const float DiveDuration = 1.73f;
    float previousDiveAge = -1f;
    Vector3 diveHandShift;
    Vector3 nearDiveStud, farDiveStud;
    Quaternion nearDiveSole, farDiveSole;
    MatchFeed.ContactKind handPreview;
    Vector3 handTarget;
    float handRemaining;

    internal void SetHandPreview(MatchFeed.ContactKind kind,Vector3 target,float remaining)
    {
        handPreview = kind;
        handTarget = target;
        handRemaining = remaining;
    }

    public void SetGoalAttempt(Vector3 direction, int end, float height, float aimHeight, Vector3 origin,
        Vector3 velocity, float arrival, float range,
        float age, float shotAge, float weight)
    {
        if (!keeper) return;
        // A rebound can launch the next dive during the push up from the turf.
        // Capture the rendered pose before locomotion rebuilds the rig.
        if (livePose && posed && age >= 0f && age < previousDiveAge)
            BeginRebound(origin);
        setAge = shotAge;
        attemptDirection = direction;
        goalEnd = end;
        attemptHeight = height;
        attemptAimHeight = aimHeight;
        attemptAge = age;
        attemptWeight = weight;
        attemptOrigin = origin;
        attemptVelocity = velocity;
        attemptArrival = arrival;
        attemptRange = range;
    }

    // The local right axis of a keeper facing into the field points along
    // +Z at the east goal and -Z at the west goal.
    int DiveHand => attemptDirection.z * goalEnd < 0f ? 0 : 1;

    bool MatchesDive(float age) => attemptAge >= 0f && attemptWeight > .001f &&
        Mathf.Abs((attemptAge - age) - attemptArrival) < .06f;

    float forwardPush;
    bool rebound;
    Vector3 reboundHips, reboundOffset;
    Quaternion reboundRotation;
    (Transform joint, Quaternion rotation)[] reboundJoints;

    void BeginRebound(Vector3 origin)
    {
        reboundHips = hips.position;
        reboundRotation = hips.rotation;
        reboundJoints ??= new (Transform, Quaternion)[] {
            (chest,default), (neck,default), (head,default),
            (arms[0].upper,default), (arms[0].lower,default), (arms[0].end,default),
            (arms[1].upper,default), (arms[1].lower,default), (arms[1].end,default),
            (legs[0].upper,default), (legs[0].lower,default), (legs[0].end,default),
            (legs[1].upper,default), (legs[1].lower,default), (legs[1].end,default)
        };
        for (int i = 0; i < reboundJoints.Length; ++i)
            reboundJoints[i].rotation = reboundJoints[i].joint.localRotation;
        rebound = true;
        reboundOffset = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(reboundHips-origin,Vector3.up),scale);
    }

    void RestoreRebound()
    {
        hips.SetPositionAndRotation(reboundHips,reboundRotation);
        foreach (var (joint, rotation) in reboundJoints)
            joint.localRotation = rotation;
    }

    // Called after locomotion. There is no persistent celebration state to bleed
    // over to the kickoff or a scrub into the same match from a different angle.
    public void ReactToGoal(bool scored, bool shooter, Vector3 gazePoint, float age)
    {
        float weight = Ease(shooter ? .035f : .095f, shooter ? .37f : .48f, age)*
            (1f-Ease(1.56f,2.95f,age));
        if (weight < .001f) return;
        Vector3 gaze = transform.InverseTransformDirection(gazePoint - head.position);
        float gazeAngle = Mathf.Atan2(gaze.x,gaze.z)*Mathf.Rad2Deg;
        float look = AtlasFootwork ? Mathf.Clamp(gazeAngle,-42f,42f) : ShoulderGlance(gazeAngle,42f);
        if (scored && shooter) look *= 1f - Ease(.32f,.87f,age);
        float drop = Ease(.29f,.92f,age)*(1f-Ease(1.64f,2.95f,age));
        float headPitch = scored ? -8f : 4f + 13f*drop;
        if (!scored) look *= 1f-Ease(.58f,1.42f,age);
        head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(headPitch, look, 0),
            weight * .76f);

        float side = strikingSide == 0 ? -1f : 1f;
        if (scored && shooter)
        {
            float windup = Ease(.025f,.17f,age);
            float punch = Ease(.15f,.48f,age);
            float lower = Ease(.56f,1.19f,age);
            float gesture = windup*(1f-lower);
            chest.localRotation *= Quaternion.Euler((5f-12f*punch)*gesture,
                side*(10f-19f*punch)*gesture,side*5f*gesture);
            var wrist = hips.localPosition+new Vector3(side*Mathf.Lerp(.23f,.38f,punch),
                Mathf.Lerp(.36f,.86f,punch),Mathf.Lerp(.31f,.21f,punch));
            PoseGoalGesture(strikingSide,wrist,new Vector3(side*.86f,-.47f,-.3f),
                new Vector3(-side*.28f,.90f,.35f),gesture);
            wrist=hips.localPosition+new Vector3(-side*.32f,.075f,-.13f);
            PoseGoalGesture(1-strikingSide,wrist,new Vector3(-side*.93f,-.35f,-.2f),
                new Vector3(side*.27f,-.81f,.52f),gesture*.54f);
        }
        else if (scored)
        {
            float acknowledge = weight*(1f-Ease(.86f,1.59f,age));
            chest.localRotation *= Quaternion.Euler(-4f*acknowledge,.32f*look*acknowledge,0f);
            float toward=Mathf.Clamp((look+side*5f)/20f,-1f,1f);
            for(int i=0;i<2;i++)
            {
                float armSide=i*2-1;
                var wrist=hips.localPosition+new Vector3(armSide*.31f,.445f,.31f);
                PoseGoalGesture(i,wrist,new Vector3(armSide*.79f,-.51f,-.35f),
                    new Vector3(armSide*.23f,.58f,.80f),acknowledge*(.48f+.37f*armSide*toward));
            }
        }
        else
        {
            float grounded=keeper?0f:drop*(1f-Ease(.16f,1.7f,move));
            if(grounded>.001f)
            {
                Vector3 left=transform.InverseTransformPoint(legs[0].end.position);
                Vector3 right=transform.InverseTransformPoint(legs[1].end.position);
                Quaternion local=Quaternion.Inverse(transform.rotation);
                hips.localPosition+=new Vector3(side*.041f,-.036f,-.013f)*grounded;
                SolveLegAim(0,left,local*legs[0].end.rotation);
                SolveLegAim(1,right,local*legs[1].end.rotation);
            }
            chest.localRotation *= Quaternion.Euler(10f*drop,-side*4f*drop,-side*3.5f*drop);
        }
    }

    void PoseGoalGesture(int index,Vector3 wrist,Vector3 elbow,Vector3 fingers,float weight)
    {
        if(weight<=.001f) return;
        var start=CurrentArmPose(index);
        ReachWithArm(index,Vector3.Lerp(start.wrist,wrist,weight),
            Vector3.Slerp(start.elbow.normalized,elbow.normalized,weight),
            Vector3.Slerp(start.fingers,fingers.normalized,weight),1f);
    }

    float KeeperReadiness(bool possession, float running, float dt, bool reset)
    {
        if (!keeper) return 0f;
        float target = 0f;
        if (!possession && ballAvailable && cue != MatchFeed.ContactKind.HandHold)
        {
            Vector3 toBall = worldBall - transform.position;
            toBall.y = 0f;
            // Keep the knees loaded through a hand acquisition instead of
            // straightening them as soon as possession changes in the feed.
            float threat = 1f - Ease(8f, 34f, toBall.magnitude);
            float set = Ease(-.32f, -.065f, setAge) * (1f - Ease(.21f, .43f, setAge));
            target = Mathf.Clamp01((.08f + .75f * threat + .20f * set) * (1f - running * .62f));
            if (cue == MatchFeed.ContactKind.HandRelease) target *= Ease(.17f, .51f, cueAge);
        }
        ready = reset ? target : Mathf.Lerp(ready,target,Damp(15f,dt));
        float tracking = ready * (1f - Ease(.85f,3.8f,move)) * (1f - collectWeight);
        float across = Mathf.Clamp(contactLocal.x/Mathf.Max(1f,contactLocal.magnitude)*2.8f,-1f,1f);
        float split = Ease(-.21f,-.08f,setAge)*(1f-Ease(.025f,.17f,setAge));
        float load = tracking * (.68f + .32f*split);
        readyLoad = reset ? load : Mathf.Lerp(readyLoad,load,Damp(22f,dt));
        readyShift = reset ? 0f : Mathf.Lerp(readyShift,across*tracking,Damp(11f,dt));
        return ready;
    }

    void SetKeeperStance()
    {
        // Keep both studs on their marks as the weight follows the ball.
        // The small lateral transfer precedes the first shuffle step.
        hips.localPosition += new Vector3(.087f*readyShift,-.099f*readyLoad,.036f*readyLoad);
        chest.localRotation *= Quaternion.Euler(12f*readyLoad,6f*readyShift,-6f*readyShift);
        neck.localRotation *= Quaternion.Euler(-10f*readyLoad,0f,4f*readyShift);
    }

    float KeeperShuffle => ready*Ease(.35f,.86f,Mathf.Abs(localTravel.x))*
        Ease(.28f,1.3f,move)*(1f-Ease(3.1f,4.6f,move));

    void ReadyHands(float weight)
    {
        Vector3 field = Vector3.ProjectOnPlane(worldBall - transform.position, Vector3.up).normalized;
        if (field.sqrMagnitude < .1f) field = transform.forward;
        Vector3 gaze = Vector3.Slerp(transform.forward, field, .35f);
        Vector3 across = Vector3.Cross(Vector3.up, gaze).normalized;
        float shuffle = localTravel.x * (1f - Mathf.Abs(localTravel.z)) * Ease(.12f,.90f,move);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            var arm = arms[i];
            // Let the elbows hang under the shoulders. The leading glove
            // opens with the step and the other protects the central lane.
            float beat = Mathf.Sin(phase * 2f * Mathf.PI) * Ease(.20f,1.35f,move);
            float opens = (shuffle + readyShift*.72f) * side;
            float counter = side * beat * localTravel.z;
            Vector3 gloves = transform.position + scale * (across * (side * (.297f + .060f*readyLoad + .068f * opens + .012f * beat * side)) +
                gaze * (.335f + .121f*readyLoad - .026f * opens + .050f * counter));
            gloves.y = hips.position.y + scale * (.025f - .032f * opens + .031f * counter + .012f * Mathf.Sin(wind*2f + side));
            Quaternion upper = arm.upper.rotation, lower = arm.lower.rotation, wrist = arm.end.rotation;
            AimBentLimb(arm, gloves, upperArmLength, forearmLength, across * (side*.43f) - gaze * .88f - Vector3.up*.62f);
            Quaternion upperGoal = arm.upper.rotation, lowerGoal = arm.lower.rotation;
            Vector3 handUp = (Vector3.up - gaze * .90f + across * side * .08f).normalized;
            Vector3 padOut = Vector3.ProjectOnPlane(-gaze + across * side * .40f, handUp).normalized * side;
            Quaternion palm = Quaternion.LookRotation(Vector3.Cross(padOut, handUp), handUp);
            arm.upper.rotation = Quaternion.Slerp(upper, upperGoal, weight);
            arm.lower.rotation = Quaternion.Slerp(lower, lowerGoal, weight);
            arm.end.rotation = Quaternion.Slerp(wrist, palm, weight * .82f);
        }

        Vector3 localBall = neck.InverseTransformDirection(worldBall - head.position);
        float yaw = Mathf.Clamp(Mathf.Atan2(localBall.x, localBall.z) * Mathf.Rad2Deg, -36f, 36f);
        float pitch = Mathf.Clamp(-Mathf.Atan2(localBall.y, new Vector2(localBall.x, localBall.z).magnitude) *
            Mathf.Rad2Deg, -12f, 21f);
        head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(pitch, yaw, 0f), weight * .66f);
    }

    internal void SetCollection(KeeperGatherPose pose)
    {
        if (!keeper) return;
        gatheringPose = pose;
        collectWeight = pose.weight;
        if (collectWeight < .02f) catchPlanted = false;
    }

    // Orient the glove's inner leather pad tangentially to the 11 cm ball.
    // The hand mesh is broad through Z and thin through X. Its dorsal pads
    // sit on +X on the right glove and -X on the left.
    Vector3 GloveTarget(float side,Vector3 ball,Vector3 radial,Vector3 fingers,
        float opening,bool straightReach,out Quaternion palm)
    {
        radial.Normalize();
        Vector3 x = radial * side;
        Vector3 y = -Vector3.ProjectOnPlane(fingers, radial).normalized;
        if (y.sqrMagnitude < .1f) y = Vector3.ProjectOnPlane(Vector3.up,radial).normalized;
        palm = Quaternion.LookRotation(Vector3.Cross(x,y),y);
        Vector3 pad = ball + radial * (PitchBall.Radius + (straightReach ? .044f : .031f) * scale + opening);
        return pad - palm * (new Vector3(0,-.066f,.004f) * scale);
    }

    void CupBall(int i, Vector3 ball, Vector3 radial, Vector3 fingers, float opening, float blend,
        bool straightReach = false, bool fingertipParry = false)
    {
        var arm = arms[i];
        float side = i == 0 ? -1f : 1f;
        Vector3 wrist = GloveTarget(side,ball,radial,fingers,opening,straightReach,out var palm);
        if (fingertipParry)
        {
            radial.Normalize();
            // When an open palm cannot reach, turn the fingers along the shot
            // and contact the ball with the middle fingertip.
            Vector3 shoulder = arm.upper.position;
            float surplus = (wrist-shoulder).magnitude - (upperArmLength+forearmLength)*scale;
            float tip = Ease(.002f*scale,.038f*scale,surplus);
            if (tip > 0f)
            {
                Vector3 toShoulder = shoulder-ball;
                float distance = toShoulder.magnitude;
                Vector3 near = toShoulder/distance;
                float wristRadius = PitchBall.Radius+.1217f*scale;
                float armLength = (upperArmLength+forearmLength-.007f)*scale;
                // Keep the fingers on the intended deflection side. The arm
                // and the wrist-to-ball radius limit how far around it we reach.
                float minCos = Mathf.Clamp((distance*distance+wristRadius*wristRadius-armLength*armLength) /
                    (2f*distance*wristRadius),-1f,1f);
                Vector3 normal = radial;
                if (Vector3.Dot(radial,near) < minCos)
                {
                    Vector3 around = Vector3.ProjectOnPlane(radial,near);
                    normal = around.sqrMagnitude > .00001f
                        ? near*minCos + around.normalized*Mathf.Sqrt(1f-minCos*minCos) : near;
                }
                Quaternion pointed = Quaternion.FromToRotation(palm*Vector3.down,-normal)*palm;
                Vector3 finger = new Vector3(side*.004f,-.1217f,-.003f)*scale;
                Vector3 tipWrist = ball+normal*PitchBall.Radius-pointed*finger;
                wrist = Vector3.Lerp(wrist,tipWrist,tip);
                palm = Quaternion.Slerp(palm,pointed,tip);
            }
        }
        var pole = transform.right * side - catchForward * .37f;
        if (straightReach)
        {
            // Blend glove positions before solving the elbow. A held glove
            // should travel toward the catch, not swing through the knee.
            var prior = Vector3.ProjectOnPlane(arm.lower.position-arm.upper.position,
                (arm.end.position-arm.upper.position).normalized).normalized;
            if (prior.sqrMagnitude < .01f) prior = pole.normalized;
            Quaternion rotation = Quaternion.Slerp(arm.end.rotation,palm,blend);
            Vector3 target = Vector3.Lerp(arm.end.position,wrist,blend);
            target.y = Mathf.Max(target.y,transform.position.y+.011f-GloveBottom(rotation,side));
            AimBentLimb(arm,target,upperArmLength,forearmLength,Vector3.Slerp(prior,pole.normalized,blend));
            arm.end.rotation = rotation;
        }
        else ReachGlove(arm,wrist,palm,pole,blend);
    }

    float GloveBottom(Quaternion rotation,float side)
    {
        // Support point of the rounded finger pads in the direction of turf.
        Vector3 up = Quaternion.Inverse(rotation)*Vector3.up;
        var radii = Vector3.Scale(up,new Vector3(.014f,.027f,.010f)*1.34f);
        Vector3 palm = new Vector3(0,-.040f,.004f);
        float bottom = Vector3.Dot(up,palm)-Vector3.Scale(up,new Vector3(.040f,.053f,.050f)).magnitude;
        for (int i = 0; i < 4; i++)
        {
            var center = new Vector3(side*(.010f-i*.003f),-.081f-.005f*Mathf.Sin(i),.031f-i*.017f);
            bottom = Mathf.Min(bottom,Vector3.Dot(up,center)-radii.magnitude);
        }
        return bottom*scale;
    }

    void ReachGlove(Limb arm, Vector3 wrist, Quaternion hand, Vector3 pole, float blend)
    {
        if(blend<=.001f) return;
        Vector3 shoulder=arm.upper.position;
        Vector3 wristFrom=arm.end.position;
        Quaternion handFrom=arm.end.rotation;
        if(blend<.999f)
        {
            // Solve the blended hand path once. Blending the two bone rotations
            // separately can swing the forearm across the body during takeoff.
            Vector3 outward=Vector3.ProjectOnPlane(arm.lower.position-shoulder,
                (wristFrom-shoulder).normalized).normalized;
            if(outward.sqrMagnitude>.01f) pole=Vector3.Slerp(outward,pole.normalized,blend);
        }
        AimBentLimb(arm,Vector3.Lerp(wristFrom,wrist,blend),upperArmLength,forearmLength,pole);
        arm.end.rotation=Quaternion.Slerp(handFrom,hand,blend);
    }

    Vector3 GatherBase(KeeperGatherPose pose)
    {
        // A moving keeper takes a recovery step after securing the ball.
        // Let the gather travel with the carrier as the run slows. Dropping
        // the entire pose when the old plant goes out of reach snaps the
        // torso upright and leaves the far glove behind.
        float travel = Vector3.Distance(catchBase,transform.position);
        float carry = Ease(.10f,.55f,travel)*Ease(.0f,.245f,pose.claimAge);
        return Vector3.Lerp(catchBase,transform.position,carry);
    }

    void Scoop(bool reset)
    {
        var pose = gatheringPose;
        float w = pose.weight;
        if (reset) catchPlanted = false;
        if (!catchPlanted)
        {
            catchForward = pose.facing.sqrMagnitude > .1f ? pose.facing.normalized : transform.forward;
            catchBase = pose.stance;
            float side = Vector3.Dot(pose.ball - transform.position,Vector3.Cross(Vector3.up,catchForward));
            leadSide = side < 0f ? -1f : 1f;
            if (w > .42f) catchPlanted = true;
        }
        if (pose.highCatch)
        {
            HighClaim(pose);
            return;
        }
        if (Mathf.Abs(pose.sideReach) > .01f)
        {
            Smother(pose);
            return;
        }
        var face = catchForward;
        var across = Vector3.Cross(Vector3.up, face);
        bool released = pose.releaseAge >= 0f;
        Vector3 lane = pose.delivery.sqrMagnitude > .3f ? pose.delivery.normalized : face;
        float throwSide = pose.deliverySide == 0f ? (Vector3.Dot(lane,across) < 0f ? -1f : 1f) : pose.deliverySide;
        float follow = released ? 1f - Mathf.Pow(1f - Mathf.Clamp01(pose.releaseAge/.19f),2f) : 0f;
        float bend = pose.bend;
        float deliveryLoad = pose.transfer * (released ? 1f - Ease(.05f,.36f,pose.releaseAge) : 1f);
        Vector3 stance = GatherBase(pose);
        float stanceWeight = w * Mathf.Clamp01(bend*2.4f) *
            (1f-Ease(.72f,1.18f,Vector3.Distance(stance,transform.position)));

        Vector3 l0 = legs[0].end.position, l1 = legs[1].end.position;
        var leftRot = legs[0].end.rotation;
        var rightRot = legs[1].end.rotation;
        // The near boot brakes in front of the ball. The other boot remains
        // behind and out, with the dropped knee closing the gap between them.
        Vector3 hipsTarget = stance - face * (.056f * scale) + across * (leadSide * .042f * scale)
            + lane * ((.055f * deliveryLoad + follow * .18f) * scale) + across * (throwSide * .055f * deliveryLoad * scale);
        hipsTarget.y = transform.position.y + scale * (Mathf.Lerp(.91f,.45f,bend) - .048f * deliveryLoad);
        hips.position = Vector3.Lerp(hips.position,hipsTarget,stanceWeight);
        Quaternion square = Quaternion.LookRotation(Vector3.Slerp(face,lane,.42f * (pose.transfer + follow)*.5f),Vector3.up);
        hips.rotation = Quaternion.Slerp(hips.rotation,square,stanceWeight);
        chest.localRotation = Quaternion.Slerp(chest.localRotation,Quaternion.Euler(
            6f + 51f*bend + 8f*deliveryLoad - 9f*follow, -throwSide*12f*pose.transfer + throwSide*19f*follow,
            -leadSide*4f*bend - throwSide*16f*deliveryLoad),stanceWeight);
        neck.localRotation = Quaternion.Slerp(neck.localRotation,Quaternion.Euler(-28f*bend,0,leadSide*3f*bend),stanceWeight);
        head.localRotation = Quaternion.Slerp(head.localRotation,Quaternion.Euler(3f*bend,0,0),stanceWeight);

        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            bool leads = side == leadSide;
            float plant = stanceWeight * Ease(leads ? .12f : .32f,leads ? .62f : .86f,w);
            Vector3 foot = stance + scale * (across * (side * (leads ? .217f : .205f)) +
                face * (leads ? .115f : -.235f) + Vector3.up * .090f);
            Quaternion sole = Quaternion.LookRotation(face,Vector3.up) * Quaternion.Euler(0,side*(leads?9f:18f),0);
            if (released && !leads)
            {
                // Push from a stationary forefoot before moving the trailing boot.
                float step = Ease(.16f,.39f,pose.releaseAge);
                float upOnToe = Ease(.025f,.15f,pose.releaseAge) * (1f-step);
                Vector3 toeStud = new Vector3(0,-.0895f,.139f) * scale;
                Vector3 tip = foot + sole * toeStud;
                sole *= Quaternion.Euler(16f * upOnToe,0,0);
                foot = tip - sole * toeStud + scale * (lane * (.15f * step) +
                    Vector3.up * (.074f * Mathf.Sin(step * Mathf.PI)));
            }
            var baseFoot = i == 0 ? l0 : l1;
            AimBentLimb(legs[i],Vector3.Lerp(baseFoot,foot,plant),femur,tibia,
                face + across * (side * (leads ? .16f : .36f)));
            legs[i].end.rotation = Quaternion.Slerp(i==0 ? leftRot : rightRot,sole,plant);

            // Reach down in front before acquisition. On a quick return only one
            // hand moves beneath the ball; the other clears the delivery lane.
            Vector3 radial = (across * (side * .85f) - face * .48f + Vector3.up * .055f).normalized;
            Vector3 finger = face * .38f - Vector3.up;
            bool bowls = side == throwSide;
            float transfer = pose.transfer;
            if (bowls)
                radial = Vector3.Slerp(radial,(-lane*.52f - Vector3.up*.33f + across*side*.65f).normalized,transfer);
            if (!released)
            {
                float spread = .12f * (1f-Ease(.32f,.96f,w)) +
                    (!bowls ? .075f * Ease(.65f,1f,transfer) : 0f);
                CupBall(i,pose.ball,radial,finger,spread,w);
                continue;
            }

            float settleHand = Ease(.055f,.24f,pose.releaseAge);
            Vector3 outward = bowls ? lane * (.49f * follow) + Vector3.up * (.13f * follow - .24f * settleHand * scale) :
                across * (side * (.075f+.15f*follow)) - face * (.13f*follow) +
                Vector3.up*(.20f*follow - .25f*settleHand*scale);
            if (bowls)
                radial = Vector3.Slerp(radial,(across*side*.68f - Vector3.up*.52f - lane*.23f).normalized,follow);
            finger = Vector3.Slerp(finger.normalized,(lane*.90f - Vector3.up*.12f).normalized,
                bowls ? follow : follow*.35f);
            CupBall(i,pose.ball + outward,radial,finger,0f,w);
        }
    }

    void Smother(KeeperGatherPose pose)
    {
        var face = catchForward;
        var across = Vector3.Cross(Vector3.up,face);
        float side = Mathf.Sign(pose.sideReach);
        Vector3 outboard = across * side;
        float w = pose.weight;
        float feetFloor = transform.position.y;
        float bend = pose.bend;
        Vector3 stance = GatherBase(pose);
        float load = w * Mathf.Clamp01(2.15f * bend) *
            (1f-Ease(.72f,1.18f,Vector3.Distance(stance,transform.position)));
        float span = Ease(.48f,1.08f,Mathf.Abs(pose.sideReach));
        bool released = pose.releaseAge >= 0f;
        var lane = pose.delivery.sqrMagnitude > .3f ? pose.delivery.normalized : face;
        float deliverySide = pose.deliverySide == 0f ? (Vector3.Dot(lane,across) < 0f ? -1f : 1f) : pose.deliverySide;
        float follow = released ? 1f - Mathf.Pow(1f-Mathf.Clamp01(pose.releaseAge/.19f),2f) : 0f;
        float outlet = pose.transfer * (released ? 1f-Ease(.045f,.36f,pose.releaseAge) : 1f);

        var ankleLeft = legs[0].end.position;
        var ankleRight = legs[1].end.position;
        var soleLeft = legs[0].end.rotation;
        var soleRight = legs[1].end.rotation;
        // The wide boot catches the outward shift of the pelvis. The far
        // knee drops behind it so the shoulders can reach beside the body.
        var center = stance + scale * (outboard * (Mathf.Lerp(.22f,.33f,span)*bend) +
            face * (.016f+.035f*bend) + lane * (.12f*follow+.045f*outlet));
        center.y = feetFloor + scale * (.90f-.490f*bend-.03f*outlet);
        hips.position = Vector3.Lerp(hips.position,center,load);
        var square = Quaternion.LookRotation(Vector3.Slerp(face,lane,.36f*outlet),Vector3.up);
        hips.rotation = Quaternion.Slerp(hips.rotation,square * Quaternion.Euler(0,0,-side*11f*bend),load);
        chest.localRotation = Quaternion.Slerp(chest.localRotation,Quaternion.Euler(
            6f+52f*bend-5f*follow, side*7f*bend-deliverySide*13f*outlet, -side*24f*bend),load);
        neck.localRotation = Quaternion.Slerp(neck.localRotation,Quaternion.Euler(-18f*bend,0,side*15f*bend),load);
        head.localRotation = Quaternion.Slerp(head.localRotation,Quaternion.Euler(9f*bend,side*12f,0),load);

        // Bring the far shoulder over the ball as the trailing knee drops.
        // Solve this before the legs so both boots keep their ground marks.
        Vector3 farPad = -outboard*.31f - face*.36f + Vector3.up*.86f;
        Vector3 farFingers = face*.75f-outboard*.26f-Vector3.up*.40f;
        if (!released && pose.claimHeight>0f)
        {
            Vector3 wrist = GloveTarget(-side,pose.ball,farPad,farFingers,0f,true,out _);
            Vector3 arm = wrist-arms[side>0f ? 0 : 1].upper.position;
            Vector3 extra = arm-Vector3.ClampMagnitude(arm,(upperArmLength+forearmLength-.007f)*scale);
            extra.y = Mathf.Clamp(extra.y,-.034f,.028f);
            hips.position += Vector3.ClampMagnitude(extra,.105f)*load*w;
        }

        for (int i = 0; i < 2; i++)
        {
            float legSide = i == 0 ? -1f : 1f;
            bool wide = legSide == side;
            float plant = load * Ease(wide ? .12f : .25f,wide ? .66f : .83f,w);
            float stride = wide ? Mathf.Lerp(.405f,.55f,span) : .205f;
            Vector3 foot = stance + scale * (across * (legSide*stride) +
                face * (wide ? .185f : -.289f));
            Quaternion shoe = square * Quaternion.Euler(wide ? 0f : 23f*bend, legSide*(wide ? 17f : 23f),0);
            foot.y = feetFloor + .003f - BootSoleHeight(shoe);
            if (released && !wide)
            {
                float step = Ease(.094f,.39f,pose.releaseAge);
                foot += scale * (lane*(.27f*step) + Vector3.up*(.074f*Mathf.Sin(step*Mathf.PI)));
            }
            var sole = Quaternion.Slerp(i == 0 ? soleLeft : soleRight,shoe,plant);
            var target = Vector3.Lerp(i == 0 ? ankleLeft : ankleRight,foot,plant);
            target.y = Mathf.Max(target.y,feetFloor-BootSoleHeight(sole));
            AimBentLimb(legs[i],target,femur,tibia,face + across * (legSide*(wide ? .36f : .21f)));
            legs[i].end.rotation = sole;

            var radial = wide ? (outboard*.77f - face*.56f+Vector3.up*.12f).normalized :
                farPad.normalized;
            var fingers = wide ? face*.85f+outboard*.18f-Vector3.up*.15f :
                farFingers;
            bool bowls = legSide == deliverySide;
            if (bowls)
                radial = Vector3.Slerp(radial,(across*legSide*.63f-lane*.55f-Vector3.up*.47f).normalized,pose.transfer);
            if (!released)
            {
                float opening = .115f * (1f - Ease(.34f,.91f,w));
                CupBall(i,pose.ball,radial,fingers,opening,w,true);
                continue;
            }
            float settleHand = Ease(.055f,.24f,pose.releaseAge) * scale;
            var motion = bowls ? lane*(.44f*follow)+Vector3.up*(.16f*follow-.24f*settleHand) :
                across*(legSide*(.075f+.10f*follow))-face*(.10f*follow)+Vector3.up*(.18f*follow-.25f*settleHand);
            fingers = Vector3.Slerp(fingers.normalized,lane*.91f-Vector3.up*.18f,follow*(bowls ? 1f : .38f));
            CupBall(i,pose.ball+motion,radial,fingers,0f,w,true);
        }
    }

    void FollowHandRelease()
    {
        if (cueAge < 0f || cueAge > .39f) return;
        var lane = Vector3.ProjectOnPlane(worldBall - contactPoint,Vector3.up);
        if (lane.sqrMagnitude < .002f) lane = transform.forward;
        lane.Normalize();
        int i = Vector3.Dot(lane,transform.right) < -.15f ? 0 : 1;
        float side = i == 0 ? -1f : 1f;
        float follow = 1f - Mathf.Pow(1f-Mathf.Clamp01(cueAge/.19f),2f);
        float settle = Ease(.055f,.24f,cueAge);
        var aim = contactPoint + lane * (.44f * follow) + Vector3.up * (.15f * follow - .22f * scale * settle);
        catchForward = transform.forward;
        CupBall(i,aim,(transform.right * side*.62f - lane*.74f - Vector3.up*.26f).normalized,
            lane*.48f - Vector3.up*.52f,0f,1f-Ease(.17f,.39f,cueAge));
    }

    Vector3 ClaimTransfer(KeeperGatherPose pose,Vector3 face,Vector3 across,float reach)
    {
        // A backpedalling keeper can still be a step short of a descending
        // cross. Predict where the shoulders will be at contact and move the
        // body only as far as required to cup the ball with both gloves.
        if (pose.claimHeight <= 0f || pose.claimAge > .32f) return Vector3.zero;
        Vector3 predicted = previousVelocity*Mathf.Clamp(-pose.claimAge,0f,.26f);
        float armLength = (upperArmLength+forearmLength-.012f)*scale;
        Vector3 fingers = face*(.64f-.25f*reach)+Vector3.up*(.29f+.54f*reach);
        Vector3 shift = Vector3.zero;
        for (int i=0;i<2;i++)
        {
            float side = i==0 ? -1f : 1f;
            Vector3 radial = (across*(side*.91f)-face*.33f-Vector3.up*(.30f+.13f*reach)).normalized;
            Vector3 wrist = GloveTarget(side,pose.ball,radial,fingers,0f,true,out _);
            Vector3 toWrist = wrist - (arms[i].upper.position + predicted + shift);
            shift += toWrist - Vector3.ClampMagnitude(toWrist,armLength);
        }
        float jump = Ease(1.53f,1.84f,pose.claimHeight/scale);
        shift.y = Mathf.Clamp(shift.y,-.064f,.055f*jump);
        return Vector3.ClampMagnitude(shift,.15f+.49f*jump)*
            (pose.weight*(1f-Ease(.13f,.32f,pose.claimAge)));
    }

    void HighClaim(KeeperGatherPose pose)
    {
        var face = catchForward;
        var across = Vector3.Cross(Vector3.up,face);
        Vector3 offset = pose.ball-transform.position;
        float height = offset.y/scale;
        float reach = Ease(1.04f,1.88f,offset.y);
        float extend = Ease(1.53f,1.93f,offset.y)*pose.weight;
        // Keep the launch tied to the original interception height even
        // while the captured ball is being drawn down to the chest.
        float claim = Ease(1.53f,1.84f,pose.claimHeight/scale);
        float age = pose.claimAge;
        float apex = .158f*claim;
        float halfFlight = Mathf.Sqrt(apex/4.905f);
        float lift = Mathf.Max(0f,apex-4.905f*age*age);
        float load = Ease(-.256f,-halfFlight-.032f,age) * (1f-Ease(-halfFlight-.032f,-halfFlight+.018f,age));
        float land = Ease(halfFlight-.006f,halfFlight+.064f,age) * (1f-Ease(halfFlight+.064f,.414f,age));
        float compression = claim*(.088f*load+.12f*land);
        // Meet a waist-high ball with bent knees and the chest over the
        // gloves. Unload as the hands draw it in, keeping both boots planted.
        offset.y = 0f;
        float gather = pose.weight*(1f-pose.transfer)*Ease(.35f,Mathf.Lerp(.82f,1.01f,Ease(1.02f,1.38f,height)),offset.magnitude/scale)*
            (1f-Ease(1.44f,1.77f,height));
        float low = gather*(1f-Ease(1.02f,1.43f,height));
        chest.localRotation = Quaternion.Slerp(chest.localRotation,Quaternion.Euler(-6f*reach,0f,0f),pose.weight*.72f);
        chest.localRotation *= Quaternion.Euler(85f*compression,0f,0f);
        if (extend > .001f || gather > .001f || compression > 0f || lift > 0f)
        {
            var left = legs[0].end.position;
            var right = legs[1].end.position;
            var leftSole = legs[0].end.rotation;
            var rightSole = legs[1].end.rotation;
            hips.position += extend * scale * (Vector3.up*(.053f*(1f-claim))+face*.05f)
                + scale * (offset.normalized*(.13f*gather-.02f*low)-Vector3.up*(.14f*low+compression))
                + Vector3.up*lift;
            var transfer = ClaimTransfer(pose,face,across,reach);
            hips.position += transfer;
            for (int i=0;i<2;i++)
            {
                float side = i==0 ? -1f : 1f;
                bool kneeUp = side==leadSide;
                Vector3 boot = i==0 ? left : right;
                Quaternion rotation = i==0 ? leftSole : rightSole;
                if (lift > 0f)
                {
                    // Drive one knee up as a shield. Leave the push-off toe
                    // trailing, with the studs clear until the descent.
                    float airborne = lift/.158f;
                    Vector3 raised = transform.position + scale * (across*(.16f*side)
                        + face*(kneeUp ? .18f : -.22f) + Vector3.up*(kneeUp ? .29f : .133f));
                    boot = Vector3.Lerp(boot,raised,airborne) + Vector3.up*lift;
                    boot += Vector3.ProjectOnPlane(transfer,Vector3.up)*Ease(0f,.072f,lift);
                    rotation = Quaternion.Slerp(rotation,Quaternion.LookRotation(face)*
                        Quaternion.Euler(kneeUp ? 16f : 31f,side*9f,0f),airborne);
                }
                AimBentLimb(legs[i],boot,femur,tibia,face+across*(side*.12f));
                legs[i].end.rotation = rotation;
            }
        }
        if (gather > .001f)
        {
            Vector3 axis = Vector3.Cross(Vector3.up,offset.normalized);
            float lean = 16f*gather+6f*low;
            chest.rotation = Quaternion.AngleAxis(lean,axis)*chest.rotation;
            neck.rotation = Quaternion.AngleAxis(-.6f*lean,axis)*neck.rotation;
        }
        head.localRotation = Quaternion.Slerp(head.localRotation,Quaternion.Euler(-23f,0,0),extend);
        Vector3 delivery = pose.delivery.sqrMagnitude > .25f ? pose.delivery.normalized : face;
        bool released = pose.releaseAge >= 0f;
        float follow = released ? Ease(0f,.17f,pose.releaseAge) : 0f;
        int throwing = (pose.deliverySide == 0f ? Vector3.Dot(delivery,across) : pose.deliverySide) < 0f ? 0 : 1;
        // Transfer from two hands into the delivery hand. Turn the rib
        // cage back on the draw and through the release over a quiet base.
        float handSide = throwing == 0 ? -1f : 1f;
        float draw = Mathf.Sin(Mathf.PI*pose.transfer);
        float drive = Ease(.59f,1f,pose.transfer);
        float settle = released ? 1f-Ease(.12f,.46f,pose.releaseAge) : 1f;
        float coil = (17f*draw - 8f*drive - 14f*follow)*handSide*settle*pose.weight;
        chest.localRotation *= Quaternion.Euler((4f*draw+8f*drive+5f*follow)*settle*pose.weight,coil,0);
        neck.localRotation *= Quaternion.Euler(0,-coil*.74f,0);
        for (int i=0;i<2;i++)
        {
            float side = i==0 ? -1f : 1f;
            var radial = (across*(side*.91f)-face*.33f-Vector3.up*(.30f+.13f*reach)).normalized;
            var fingers = face*(.64f-.25f*reach)+Vector3.up*(.29f+.54f*reach);
            var point = pose.ball;
            if (i == throwing)
            {
                float roll = pose.transfer;
                radial = Vector3.Slerp(radial,across*(side*.42f)-delivery*.72f-Vector3.up*.62f,roll);
                fingers = Vector3.Slerp(fingers,delivery+Vector3.up*(.17f-.6f*follow),roll);
                point += delivery*(.42f*follow)+Vector3.up*(.15f*follow);
            }
            else
            {
                float open = Ease(.24f,.94f,pose.transfer);
                point += (across*(side*.21f)-delivery*.13f-Vector3.up*.045f)*open;
                point += (across*(side*.12f)-Vector3.up*.12f)*follow;
                fingers = Vector3.Slerp(fingers,face-Vector3.up*.68f,open);
            }
            CupBall(i,point,radial,fingers,0f,pose.weight,true);
        }
    }

    float liveThrowIn, livePuntAt = -1f;
    Vector3 lastGrip;
    float lastGripTime = -1f;

    // Use the same on-screen pickup point for foot clearance and hand placement.
    static Vector3 ThrowPickupMark(Vector3 stance, Vector3 direction)
    {
        var pickup = stance+direction*.48f;
        pickup.y = PitchBall.Radius;
        return pickup;
    }

    static Vector3 ThrowApproachBall(Vector3 ball,Vector3 stance,Vector3 direction,float remaining) =>
        Vector3.Lerp(ball,ThrowPickupMark(stance,direction),Ease(-1.25f,-.72f,-remaining));

    // Crouch before the leg solve, keeping the locomotion foot locks.
    void LoadLiveThrow()
    {
        if (liveThrowIn <= 0f || liveThrowIn > .82f) return;
        float pickup = Ease(.18f,.45f,liveThrowIn)*(1f-Ease(.45f,.72f,liveThrowIn));
        hips.localPosition += new Vector3(0,-.25f,-.09f)*pickup;
        chest.localRotation *= Quaternion.Euler(53f*pickup,0,0);
        hips.localRotation *= Quaternion.Euler(18f*pickup,0,0);
    }

    // Final contact must use the animated shoulders, including dive and
    // torso rotation. Only the displayed ball changes, never the source.
    internal Vector3 PresentHandBall(in MatchFeed.PlayerPose p, Vector3 ball)
    {
        bool setup = p.upcomingHand == MatchFeed.ContactKind.ThrowIn;
        bool throwing = p.contactKind == MatchFeed.ContactKind.ThrowIn;
        bool held = p.contactKind == MatchFeed.ContactKind.HandHold;
        bool catching = p.upcomingHand == MatchFeed.ContactKind.HandHold;
        bool release = p.contactKind == MatchFeed.ContactKind.HandRelease;
        bool parry = p.contactKind == MatchFeed.ContactKind.HandParry;
        bool saving = p.upcomingHand == MatchFeed.ContactKind.HandParry;
        if (!(setup || throwing || held || catching || release || parry || saving)) return ball;

        // A feed holder flag can outlast the kick preview by one tick.
        // Do not reclaim a dropped ball on the impact sample.
        bool punt = held && p.upcomingKick == MatchFeed.ContactKind.FootRelease && p.kickIn >= 0f;
        if (punt) livePuntAt = matchSampleTime+p.kickIn;
        else if (held && Mathf.Abs(matchSampleTime-livePuntAt) < .15f) return ball;
        if (parry || saving)
        {
            float age = parry ? p.contactAge : -p.handIn;
            float weight = 1f-Ease(0f,.115f,Mathf.Abs(age));
            if (weight <= 0f) return ball;
            Vector3 mark = parry ? p.contactPoint : p.handPoint;
            // As the chest rolls after impact the free shoulder can become
            // closer to the mark. Keep the glove chosen by the dive solver.
            bool onDive = MatchesDive(age);
            int hand = onDive ? DiveHand :
                (arms[0].upper.position-mark).sqrMagnitude < (arms[1].upper.position-mark).sqrMagnitude ? 0 : 1;
            var shoulder = arms[hand].upper.position;
            var toward = (mark-shoulder).normalized;
            var center = shoulder+Vector3.ClampMagnitude(mark-shoulder,(upperArmLength+forearmLength+.11f)*scale+PitchBall.Radius);
            center.y = Mathf.Max(.14f,center.y);
            var wrist = center-toward*(PitchBall.Radius+.114f*scale);
            var rotation = Quaternion.FromToRotation(-arms[hand].end.up,toward)*arms[hand].end.rotation;
            ReachGlove(arms[hand],wrist,rotation,transform.right*(hand*2-1)-transform.forward,
                1f-Ease(.012f,.115f,Mathf.Abs(age)));
            // A confirmed forward push is still extending on approach.
            // Leave the flight alone until the glove reaches the strike.
            if (onDive && forwardPush > 0f)
                weight *= 1f-Ease(0f,.045f,Mathf.Abs(age));
            var presented = ball + (center-mark)*weight;
            return saving ? ClearIncomingGloves(presented, p.handIn) : presented;
        }

        bool overhead = setup || throwing;
        float time = setup || catching ? -p.handIn : p.contactAge;
        if ((throwing || release) && time > .34f) return ball;
        Vector3 across = (arms[1].upper.position-arms[0].upper.position).normalized;
        Vector3 shoulders = (arms[0].upper.position+arms[1].upper.position)*.5f;
        Vector3 forward = Vector3.Cross(across,Vector3.up).normalized;
        Vector3 up = Vector3.Cross(forward,across);
        Vector3 target = shoulders+(forward*.385f-up*.31f)*scale;
        float blend = 1f, carry = 1f;
        if (overhead)
        {
            // Roll the dead ball to the pickup spot before lifting it.
            // The server can otherwise relocate it during the approach.
            if (setup)
            {
                ball = ThrowApproachBall(ball,p.handPoint,p.kickDirection,p.handIn);
            }
            if (time < -.78f) return ball;
            float lift = Ease(-.45f,-.135f,time);
            float drive = Ease(-.135f,.0f,time);
            var low = shoulders + (forward*.21f-up*.50f)*scale;
            var high = shoulders + (up*.54f+forward*Mathf.Lerp(-.13f,.19f,drive))*scale;
            target = Vector3.Lerp(low,high,lift)+forward*(.37f*scale*Mathf.Sin(Mathf.PI*lift));
            blend = Ease(-.78f,-.45f,time);
            // Keep the sphere on the ground until the fingers close.
            // Start the lift from one stationary mark, even as the player
            // finishes turning onto the line.
            if (setup)
            {
                target = Vector3.Lerp(ball,target,Ease(-.45f,-.35f,time));
                target.y = Mathf.Max(PitchBall.Radius,target.y);
            }
            carry = Ease(-.52f,-.45f,time);
        }
        else if (catching)
        {
            blend = Ease(-.26f,-.012f,time);
            carry = Ease(-.095f,0f,time);
        }
        else if (held && p.upcomingHand == MatchFeed.ContactKind.HandRelease)
        {
            float load = 1f-Ease(0f,.32f,p.handIn);
            target += scale*(forward*(load*.087f)-up*(.125f*Mathf.Sin(Mathf.PI*load)));
        }
        else if (punt)
        {
            // Let go before the boot arrives. Keep the actual kick mark.
            carry = Ease(.03f,.245f,p.kickIn);
            blend = Ease(.02f,.14f,p.kickIn);
        }

        bool outgoing = throwing || release;
        float follow = outgoing ? Ease(0f,.22f,time) : 0f;
        if (outgoing)
        {
            float sinceGrip = matchSampleTime-lastGripTime;
            if (sinceGrip < 0f || sinceGrip > .48f || Mathf.Abs(sinceGrip-time) > .12f) return ball;
            target = lastGrip + forward*(follow*.45f) + up*(follow*(overhead?-.47f:.15f));
            blend = 1f-Ease(.10f,.34f,time);
        }
        else if (held || setup)
        {
            lastGrip = target;
            lastGripTime = matchSampleTime;
        }
        for (int i=0;i<2;i++)
        {
            float side = i==0 ? -1f : 1f;
            Vector3 radial = across*side;
            var fingers = overhead ? Vector3.Slerp(forward-up*.6f,up+forward*.42f,Ease(-.45f,-.12f,time)-follow) :
                forward-up*.42f;
            // Include the thickness of the curled fingers on each rig.
            float pad = overhead ? .018f : .011f;
            // Keep space between the incoming sphere and the curling
            // fingers until the grip closes on the contact sample.
            if (catching) pad += .022f * Ease(0f,.033f,p.handIn);
            if (setup) pad += .13f*(1f-Ease(-.55f,-.45f,time)) +
                .004f*Ease(-.52f,-.45f,time)*(1f-Ease(-.43f,-.38f,time));
            var wrist = GloveTarget(side,target,radial,fingers,pad+.115f*follow,false,out var rotation);
            var pole = radial-forward*.62f-up*(overhead?0f:.55f);
            ReachGlove(arms[i],wrist,rotation,pole,blend);
        }
        if (outgoing) return ball+(lastGrip-p.contactPoint)*(1f-Ease(0f,.16f,time));
        var displayed = Vector3.Lerp(ball,target,carry);
        return catching ? ClearIncomingGloves(displayed, p.handIn) : displayed;
    }

    // Before the strike, keep the incoming ball on the outside of the
    // fingers. Use the same rounded pads as the glove-to-turf test. Carry
    // the ball on the original approach side even during a diving sweep.
    Vector3 ClearIncomingGloves(Vector3 ball, float lead)
    {
        if(lead<=0f || lead>.16f) return ball;
        for(int i=0;i<2;i++)
        {
            var wrist=arms[i].end;
            var local=wrist.InverseTransformPoint(ball);
            if(local.sqrMagnitude>.31f*.31f) continue;
            var palm=new Vector3(0f,-.055f,.004f);
            var outward=(local-palm).normalized;
            if(outward.sqrMagnitude<.1f) outward=Vector3.up;
            // Project the pad support along the separating normal.
            var rotation=Quaternion.FromToRotation(outward,Vector3.down);
            float clearance=PitchBall.Radius-GloveBottom(rotation,2*i-1)
                +.016f*Ease(0f,.045f,lead);
            float depth=clearance-Vector3.Dot(outward,local)*scale;
            if(depth>0f) ball+=wrist.TransformDirection(outward)*depth;
        }
        return ball;
    }

    float ParryReach(out Vector3 point)
    {
        if (cue == MatchFeed.ContactKind.HandParry && cueAge >= 0f && cueAge < .23f)
        {
            point = contactPoint;
            return 1f-Ease(.035f,.23f,cueAge);
        }
        point = handTarget;
        return handPreview == MatchFeed.ContactKind.HandParry && handRemaining > 0f
            ? 1f-Ease(.018f,.19f,handRemaining) : 0f;
    }

    void MeetParry(int hand,Vector3 point,Vector3 field,float blend)
    {
        catchForward = field;
        Vector3 across = Vector3.Cross(Vector3.up,field);
        float side = hand == 0 ? -1f : 1f;
        Vector3 radial = (hips.position - point).normalized;
        radial = Vector3.Slerp(radial,(-field + across*side*.31f - Vector3.up*.16f).normalized,.45f);
        CupBall(hand,point,radial,Vector3.up*.78f+field*.45f+across*side*.21f,-.007f,blend,
            straightReach: true, fingertipParry: true);
    }

    Quaternion previousSaveLook = Quaternion.identity;

    // The collection and dive rotate the chest after the ready pose. Aim
    // relative to the final neck, following the shot through a deflection.
    void TrackSave(bool reset, float dt)
    {
        float gather = collectWeight*(1f-gatheringPose.transfer);
        Vector3 sight = worldBall-head.position;
        float distance = Vector3.ProjectOnPlane(sight,Vector3.up).magnitude;
        float weight = Mathf.Max(gather*Ease(.17f,.56f,distance),ParryReach(out _));
        if (ballAvailable && weight > .001f)
        {
            Vector3 local = neck.InverseTransformDirection(sight);
            float bearing = Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(local.y,new Vector2(local.x,local.z).magnitude)*Mathf.Rad2Deg;
            var target = Quaternion.Euler(Mathf.Clamp(pitch,-22f,32f),ShoulderGlance(bearing,52f),0f);
            var look = Quaternion.Slerp(head.localRotation,target,.90f*weight);
            head.localRotation = reset ? look : Quaternion.RotateTowards(previousSaveLook,look,320f*dt);
        }
        previousSaveLook = head.localRotation;
    }

    partial void ApplyGoalAttempt(bool reset)
    {
        if (attemptAge < 0f || attemptAge >= DiveDuration || reset)
        {
            previousDiveAge = -1f;
            rebound = false;
            forwardPush = 0f;
        }
        if (cue == MatchFeed.ContactKind.ThrowSetup || cue == MatchFeed.ContactKind.ThrowIn)
        {
            if (!livePose) OverheadThrow();
            return;
        }
        if (!keeper)
        {
            ReactToBodyDeflection();
            PrepareThrow(reset);
            return;
        }
        bool diving = attemptAge >= 0f && attemptAge < DiveDuration && attemptWeight > .001f;
        float setWeight = Ease(.19f,.84f,ready) * (1f-Ease(0f,.27f,grip));
        if (diving)
            setWeight *= 1f - Ease(0f,.115f,attemptAge) + Ease(DiveDuration-.38f,DiveDuration,attemptAge);
        if (setWeight > .002f) ReadyHands(setWeight);
        if (diving) Dive();
        if (collectWeight > .015f && (!diving || attemptWeight < .999f))
        {
            Scoop(reset);
            return;
        }
        if (diving) return;
        if (cue == MatchFeed.ContactKind.HandRelease && cueAge < .39f)
        {
            FollowHandRelease();
            return;
        }
        if (grip > .05f) return;
        float reach = ParryReach(out var ball);
        if (reach > .001f)
        {
            int lead = Vector3.Dot(ball-transform.position,transform.right) < 0f ? 0 : 1;
            MeetParry(lead,ball,transform.forward,reach);
        }
    }

    void Dive()
    {
        float t = attemptAge;
        float speedIn = Mathf.Clamp(Vector3.Dot(attemptVelocity,attemptDirection),0f,2.55f);
        float high = Ease(.33f,1.65f,attemptHeight);
        float riseToBall = Ease(1.03f,1.77f,attemptHeight);
        float extension = Ease(.72f,2.04f,attemptRange);
        float takeoff = Mathf.Clamp(attemptArrival*.53f,.087f,.143f);
        // Start on the previous support foot. The normal takeoff weight
        // blends this pose into flight and releases each boot in turn.
        if (rebound && t < takeoff) RestoreRebound();
        float land = Mathf.Max(takeoff+.255f+.04f*high+.19f*riseToBall,attemptArrival+.075f);
        const float brake = .158f;
        float restTime = land+brake;
        float hitRange = Mathf.Clamp(attemptRange - Mathf.Lerp(.61f,.93f,extension)*scale,.19f,1.40f);
        float drive = Mathf.Clamp((hitRange - speedIn*attemptArrival) /
            Mathf.Max(.075f,PushTravel(attemptArrival,takeoff)),0f,Mathf.Max(0f,Mathf.Lerp(4.55f,3.91f,riseToBall)-speedIn));
        float speedOut = speedIn + drive;
        float flightTime = land-takeoff;
        float atLanding = speedIn*land + drive*PushTravel(land,takeoff);
        float restDistance = atLanding + .5f*speedOut*brake;
        float after = Mathf.Clamp(t-land,0f,brake);
        float compression = Ease(0f,takeoff*.50f,t);
        float stretch = Ease(takeoff*.33f,takeoff+.125f,t);
        float absorb = Ease(land,restTime,t);
        Vector3 field = Vector3.left*goalEnd;
        var launch = attemptOrigin + (rebound ? reboundOffset : Vector3.zero);
        bool starting = previousDiveAge < 0f || t < previousDiveAge;
        if (starting)
        {
            // Reserve enough forward travel for a diagonal save. Keep the
            // landing at that depth after the contact preview expires.
            forwardPush = 0f;
            if (livePose && handPreview == MatchFeed.ContactKind.HandParry &&
                handRemaining > 0f && MatchesDive(-handRemaining))
            {
                float depth = Vector3.Dot(handTarget-launch,field);
                // Allow for the forward lean, shoulder and glove beyond the arm.
                float reach = (upperArmLength+forearmLength+.43f)*scale+PitchBall.Radius;
                forwardPush = Mathf.Clamp(depth-reach,0f,.65f*scale);
            }
        }
        var rest = launch + attemptDirection*restDistance + field * (.16f*scale+forwardPush);
        var original = hips.position;
        float travelFromLanding = Vector3.ProjectOnPlane(original-rest,Vector3.up).magnitude;
        float movingRecovery = Ease(.43f*scale,1.42f*scale,travelFromLanding);
        // Fold the knees under the body, push up on the hands and step
        // back towards play. Apply the return to the match pose only once.
        float braceStart = restTime + .061f;
        float under = Ease(braceStart,restTime+.55f,t);
        float rise = Ease(restTime+Mathf.Lerp(.32f,.145f,movingRecovery),DiveDuration-.02f,t);
        float weight = attemptWeight*Ease(0f,takeoff*.87f,t)*(1f-rise);
        Quaternion square = Quaternion.LookRotation(field,Vector3.up);
        float sign = DiveHand == 0 ? -1f : 1f;
        float sampleStep = Mathf.Clamp(t-previousDiveAge,0f,.04f);
        if (starting)
        {
            diveHandShift = Vector3.zero;
            int near = DiveHand;
            var lead = legs[near].end;
            var support = legs[1-near].end;
            nearDiveSole = lead.rotation;
            farDiveSole = support.rotation;
            nearDiveStud = lead.TransformPoint(ForefootStud);
            farDiveStud = support.TransformPoint(ForefootStud);
        }
        previousDiveAge = t;
        if (weight <= .001f) return;

        // The far leg supplies the first, stronger impulse. The near boot
        // finishes the push before the pelvis and both feet are airborne.
        float progress = t<land ? speedIn*t + drive*PushTravel(t,takeoff) :
            atLanding+speedOut*after*(1f-.5f*after/brake);
        float launchHeight = .68f+.11f*high+.095f*riseToBall;
        float contactHeight = .308f+.028f*high;
        float feetFloor = attemptOrigin.y;
        float inAir = Mathf.Clamp(t-takeoff,0f,flightTime);
        float y = t<takeoff ? .80f-.105f*compression+
                (launchHeight-.695f)*Ease(takeoff*.23f,takeoff,t) :
            t<land ? Mathf.Lerp(launchHeight,contactHeight,inAir/flightTime)+4.905f*inAir*(flightTime-inAir) :
            Mathf.Lerp(contactHeight,.204f,absorb);
        // The elbow arrests the roll first. Bring the hips over a folded
        // knee before straightening, so the shoulders lead the push-up.
        y += .215f*Ease(restTime+.123f,restTime+.58f,t);
        float advance = forwardPush*Ease(.15f*takeoff,attemptArrival,t);
        var body = launch + attemptDirection*progress + field * (advance+scale*(.035f+.125f*stretch));
        body.y = feetFloor + scale*y;
        float stayTall = 1f-Ease(attemptArrival+.025f,land,t);
        float tilt = (Mathf.Lerp(8f,Mathf.Lerp(57f,73f,extension)-19f*riseToBall*stayTall,stretch)+absorb)*
            (1f-.64f*under);
        var spine = Quaternion.AngleAxis(-sign*tilt,field)*Vector3.up;
        var front = Vector3.ProjectOnPlane(field - Vector3.up * (.10f + .49f*absorb*(1-under)),spine).normalized;

        var leftFoot = legs[0].end.position;
        var rightFoot = legs[1].end.position;
        var leftSole = legs[0].end.rotation;
        var rightSole = legs[1].end.rotation;
        hips.position = Vector3.Lerp(original,body,weight);
        hips.rotation = Quaternion.Slerp(hips.rotation,Quaternion.LookRotation(front,spine),weight);
        chest.localRotation = Quaternion.Slerp(chest.localRotation,
            Quaternion.Euler(8f+7f*absorb*(1f-under)+26f*under*(1f-rise),sign*(5f*absorb-6f*stretch),
                -sign*(1f+2f*absorb)*(1f-under)),weight);
        neck.localRotation = Quaternion.Slerp(neck.localRotation,
            Quaternion.Euler(-19f+18f*under,sign*12f,-sign*(13f*stretch)*(1f-under)),weight);
        head.localRotation = Quaternion.Slerp(head.localRotation,
            Quaternion.Euler(3f+5f*absorb,sign*17f*(1f-under),0),weight);
        float meetParry = ParryReach(out var ballContact);
        int parryArm = DiveHand;
        var correction = Vector3.zero;
        if (meetParry > .001f)
        {
            var offset = ballContact - arms[parryArm].upper.position;
            float needed = Mathf.Max(0f,offset.magnitude-((upperArmLength+forearmLength)*scale+.109f));
            float flight = Ease(takeoff*.55f,takeoff+.05f,t)*(1f-Ease(land-.01f,restTime,t));
            correction = Vector3.ClampMagnitude(offset.normalized*needed,.40f) * meetParry * flight;
            correction.y = Mathf.Clamp(correction.y,-.082f,.26f);
        }
        diveHandShift = Vector3.Lerp(diveHandShift,correction,Damp(31f,sampleStep));
        hips.position += diveHandShift;
        body += diveHandShift;
        rest += diveHandShift;

        for (int i=0;i<2;i++)
        {
            float side = i==0 ? -1f : 1f;
            bool drives = side==sign;
            float pushEnd = takeoff*(drives ? 1f : .77f);
            float pivot = Ease(pushEnd*.43f,pushEnd,t);
            float squareBoot = Ease(0f,pushEnd*.64f,t);
            var flat = Quaternion.Slerp(drives ? nearDiveSole : farDiveSole, square*Quaternion.Euler(0,side*17f,0),squareBoot);
            Quaternion planted = flat*Quaternion.Euler(34f*pivot,0,0);
            Vector3 stud = drives ? nearDiveStud : farDiveStud;
            float setStep = drives ? Ease(0f,takeoff*.51f,t) : 0f;
            stud += attemptDirection*(setStep*(.07f+.055f*extension)*scale);
            float clear = (drives ? Mathf.Sin(Mathf.PI*setStep)*.035f*scale : 0f);
            var boot = stud - planted * (ForefootStud*scale);
            float startY = Mathf.Max(attemptOrigin.y-BootSoleHeight(planted),boot.y);
            boot.y = Mathf.Lerp(startY,attemptOrigin.y-BootSoleHeight(planted),squareBoot) + clear;
            float swing = Ease(pushEnd,takeoff+(drives?.174f:.161f),t);
            float footSettle = Ease(land+.032f,restTime+.043f,t);
            Vector3 flying = body - attemptDirection*((drives?.65f:.49f)*scale) +
                field*((drives?.115f:-.24f)*scale);
            flying.y = body.y - scale*(drives?.21f:.060f)*stretch;
            var support = rest-attemptDirection*((drives?.67f:.51f)*scale) +
                field*((drives?.05f:-.24f)*scale);
            // Replant the near foot first so the pelvis rises over a real base.
            // The trailing foot follows while that first foot carries the load.
            float step = Ease(restTime+(drives?.063f:.301f),restTime+(drives?.30f:.582f),t);
            support = Vector3.Lerp(support,rest-attemptDirection*((drives?.24f:.42f)*scale) +
                field*((drives?.15f:-.08f)*scale),step);
            support.y = feetFloor + .004f + (drives?.075f:.103f)*scale*Mathf.Sin(Mathf.PI*step);
            Quaternion grounded = square*Quaternion.Euler(7f+(drives?1f:17f)*(1f-under),side*15f,-sign*17f*(1f-under));
            Quaternion flightSole = square*Quaternion.Euler(23f+11f*stretch,side*12f,-sign*28f*stretch);
            Quaternion destination = Quaternion.Slerp(flightSole,grounded,footSettle);
            support.y -= BootSoleHeight(grounded);
            boot = Vector3.Lerp(boot,Vector3.Lerp(flying,support,footSettle),swing);
            var sole = Quaternion.Slerp(planted,destination,swing);
            // Recover the inside foot first. Start the second step as
            // weight comes onto it, avoiding a simultaneous two-foot slide.
            float recoveryStep = Ease(restTime+(drives?.31f:.15f),
                DiveDuration-(drives?.04f:.21f),t);
            float feetBlend = attemptWeight*Ease(0f,takeoff*.51f,t) *
                (1f-recoveryStep);
            Vector3 target = Vector3.Lerp(i==0?leftFoot:rightFoot,boot,feetBlend);
            // Leave one support stud down through the weight transfer.
            float swingStep = drives ? Ease(.30f,.98f,recoveryStep) : Ease(.02f,.75f,recoveryStep);
            target.y += scale*.064f*Mathf.Sin(Mathf.PI*swingStep)*movingRecovery*attemptWeight;
            sole = Quaternion.Slerp(i==0?leftSole:rightSole,sole,feetBlend);
            target.y = Mathf.Max(target.y,feetFloor-BootSoleHeight(sole));
            // As the hips return to the travel pose, place each recovery boot
            // within horizontal leg reach so the solver can still reach the turf.
            var thigh = legs[i].upper.position;
            float length = (femur+tibia-.019f)*scale;
            float vertical = target.y-thigh.y;
            float span = Mathf.Sqrt(Mathf.Max(.0025f,length*length-vertical*vertical));
            Vector3 flatReach = Vector3.ProjectOnPlane(target-thigh,Vector3.up);
            target += (Vector3.ClampMagnitude(flatReach,span)-flatReach)*Ease(.01f,.20f,recoveryStep);
            // When the reaching shoulder pulls the pelvis into the dive,
            // keep the trailing boot inside its changing reach envelope.
            if (livePose && sampleStep > 0f && recoveryStep <= 0f)
            {
                var ray = target-thigh;
                float min = ReachAtBend(Mathf.Min(155f,priorBend[i]+sampleStep*825f))*scale;
                float max = ReachAtBend(Mathf.Max(16f,priorBend[i]-sampleStep*825f))*scale;
                target = thigh + ray.normalized*Mathf.Clamp(ray.magnitude,min,max);
            }
            // The horizontal recovery clamp can still open an airborne
            // knee very quickly near full reach. Ease that last extension.
            if (livePose && sampleStep > 0f && recoveryStep > 0f &&
                target.y > feetFloor-BootSoleHeight(sole)+.05f)
            {
                float bend = Mathf.Max(24f, priorBend[i]-sampleStep*815f);
                target = thigh + Vector3.ClampMagnitude(target-thigh, ReachAtBend(bend)*scale);
            }
            AimBentLimb(legs[i],target,femur,tibia,field+Vector3.up*(drives?.34f:.81f));
            legs[i].end.rotation = sole;

            // Lead with the glove closest to the ball. Fold the second arm
            // on landing, then bring both hands under the chest to get up.
            float reach = Ease(takeoff*.47f,takeoff+.14f,t);
            float extensionLength = drives ? Mathf.Lerp(.73f,1.19f,extension) : Mathf.Lerp(.47f,.72f,extension);
            var palm = hips.position + attemptDirection*(scale*Mathf.Lerp(drives?.35f:.04f,extensionLength,reach)) +
                field*(scale*Mathf.Lerp(.17f,drives?.21f:.39f,reach));
            float reachHeight = Mathf.Max(.162f,(attemptAimHeight+.018f)*scale)+(drives?0f:.105f*scale);
            palm.y = Mathf.Lerp(hips.position.y+.075f*scale,feetFloor+reachHeight,reach);
            var brace = rest + (attemptDirection*(drives?.66f:.27f) + field*(drives?.24f:.28f))*scale;
            brace.y = feetFloor+(drives?.051f:.122f-.058f*under)*scale;
            // Bring the far glove down first, keeping the parrying hand
            // extended through contact. Release the brace below the shoulder.
            float fold = Ease(Mathf.Max(attemptArrival+.015f,land-(drives?.105f:.175f)),restTime-.012f,t);
            palm = Vector3.Lerp(palm,brace,fold);
            var recover = hips.position + (attemptDirection*(drives?.31f:-.31f)+field*.35f)*scale;
            // Keep a glove against the turf until the inside foot is down.
            float unload = Ease(restTime+(drives?.23f:.115f),restTime+(drives?.61f:.51f),t);
            palm = Vector3.Lerp(palm,recover,unload);
            Vector3 fingers = (attemptDirection*(drives?1f:.70f)+field*(drives?.12f:.45f)-Vector3.up*.12f).normalized;
            fingers = Vector3.Slerp(fingers,field,absorb*(1f-rise)*.85f);
            var arm = arms[i];
            Quaternion hand = Quaternion.FromToRotation(arm.end.rotation*Vector3.down,fingers)*arm.end.rotation;
            Vector3 wrist = palm-hand*(new Vector3(0,-.087f,.004f)*scale);
            wrist.y = Mathf.Max(wrist.y,feetFloor+.006f-GloveBottom(hand,side));
            var pole = Vector3.Lerp(Vector3.up + field*(drives?-.45f:.53f),
                attemptDirection*(drives?.65f:-.65f)-field,under);
            ReachGlove(arm,wrist,hand,pole,weight);
            if (drives)
            {
                // The reaching hand comes back to the landing brace. End the
                // reach progressively after impact, not when a landing timer flips.
                float braceWeight = cue == MatchFeed.ContactKind.HandParry ? 1f-Ease(.04f,.17f,cueAge) :
                    1f-Ease(land-.032f,land+.088f,t);
                float meet = attemptWeight*braceWeight*ParryReach(out var ball);
                if (meet > .001f) MeetParry(i,ball,field,meet);
            }
        }
    }

    static float PushTravel(float age,float takeoff)
    {
        return .70f * IntegratedEase(.08f*takeoff,.77f*takeoff,age) +
            .30f * IntegratedEase(.47f*takeoff,takeoff,age);
    }

    static float IntegratedEase(float start,float end,float age)
    {
        float u = Mathf.InverseLerp(start,end,age);
        return (end-start)*u*u*u*(1f-.5f*u) + Mathf.Max(0f,age-end);
    }

    float BootSoleHeight(Quaternion shoe)
    {
        // A rolled boot rests on the outside stud or the edge of the toe plate.
        // The two center markers alone would leave the outer studs below turf.
        Vector3 up = Quaternion.Inverse(shoe)*Vector3.up;
        float lateral = Mathf.Abs(up.x);
        float depth = up.z > 0f ? HeelStud.z : ForefootStud.z;
        float studSize = Mathf.Sqrt(up.x*up.x*.000064f + up.y*up.y*.00007225f + up.z*up.z*.000144f);
        float studs = -.081f*up.y-.030f*lateral+depth*up.z-studSize;
        float front = -.068f*up.y-.021f*lateral+.190f*up.z;
        float plate = -.078f*up.y-.045f*lateral+.162f*up.z;
        return scale*Mathf.Min(studs,Mathf.Min(front,plate));
    }

    static float Ease(float start, float end, float age)
    {
        return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, age));
    }

    void AimBentLimb(Limb limb, Vector3 target, float upper, float lower, Vector3 pole)
    {
        Vector3 root = limb.upper.position;
        Vector3 ray = target - root;
        float upperLength = upper * scale, lowerLength = lower * scale;
        float distance = Mathf.Clamp(ray.magnitude, Mathf.Abs(upperLength - lowerLength) + .005f,
            upperLength + lowerLength - .0005f);
        Vector3 axis = ray.normalized;
        Vector3 bend = Vector3.ProjectOnPlane(pole, axis).normalized;
        float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2 * distance);
        Vector3 joint = root + axis * along + bend * Mathf.Sqrt(Mathf.Max(0, upperLength * upperLength - along * along));
        Vector3 end = root + axis * distance;
        // Retain the bone's twist around its long axis so the thumb and the shin do
        // not exchange sides as the reach changes direction.
        limb.upper.rotation = Quaternion.FromToRotation(limb.upper.TransformDirection(Vector3.down), joint - root) * limb.upper.rotation;
        limb.lower.rotation = Quaternion.FromToRotation(limb.lower.TransformDirection(Vector3.down), end - joint) * limb.lower.rotation;
    }
}
