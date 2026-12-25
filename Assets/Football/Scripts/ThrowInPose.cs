using UnityEngine;

public sealed partial class FootballerVisual
{
    Vector3 throwLane, throwStance, lastThrowSpot;
    float throwStartWind, lastThrowWind, previousThrowLoad;
    bool throwingForward;
    float throwPreparationIn, throwPreparationReleaseIn, stagedThrowMoment = -1f;
    float armPreparationMoment = -1f, armPreparationLead;
    Vector3 throwPreparationPoint, throwPreparationFacing, throwPreparationGrip;
    readonly Vector3[] throwStartAnkles = new Vector3[2];
    readonly Quaternion[] throwStartBoots = new Quaternion[2];
    int throwFirstStep;
    bool throwLongApproach;

    void PrepareThrow(bool reset)
    {
        if (reset) stagedThrowMoment=armPreparationMoment=-1f;
        if (throwPreparationIn <= 0f || !ballAvailable || official || ReactingToFoul ||
            cue != MatchFeed.ContactKind.None)
            return;
        Vector3 offset = Vector3.ProjectOnPlane(throwPreparationPoint-transform.position,Vector3.up);
        float approaching = (1f-Ease(2.30f,3.8f,previousVelocity.magnitude)) *
            (1f-Ease(1.40f,2.1f,offset.magnitude));
        if (approaching < .001f) return;

        float moment=matchSampleTime+throwPreparationIn;
        if (Mathf.Abs(armPreparationMoment-moment)>.005f)
        {
            armPreparationMoment=moment;
            // Live playback can learn about the restart inside the normal arm lift.
            armPreparationLead=Mathf.Min(throwPreparationIn,.44f);
        }

        Vector3 inward = throwPreparationPoint.z < 0f ? Vector3.forward : Vector3.back;
        Vector3 arrival = Vector3.Dot(throwPreparationFacing,inward) < -.2f ? inward : throwPreparationFacing;
        Vector3 lane = Vector3.Slerp(inward,arrival,.65f).normalized;
        Vector3 centre = ThrowBase(throwPreparationPoint,inward,lane,
            out var stanceRight,out var leadSide,out var halfStance);
        float load=Mathf.Clamp01(Vector3.ProjectOnPlane(throwPreparationGrip-throwPreparationPoint,Vector3.up).magnitude/.43f);
        float drive=throwPreparationReleaseIn>0f && throwPreparationReleaseIn<.21f ? 1f-load : 0f;
        float turn=leadSide*(4f+6f*load-10f*drive);
        float transfer=-.06f-.26f*load+.08f*drive;
        float height=.918f-.035f*load+.007f*drive;
        Vector3 expectedHip = centre+(transfer*halfStance+Vector3.up*height)*scale;
        Quaternion expectedRotation = Quaternion.LookRotation(lane,Vector3.up)*
            Quaternion.Euler(-1f-2f*load+drive,turn,leadSide*(-2f*load+2f*drive));
        if (StageThrowFeet(centre,lane,stanceRight,leadSide,halfStance,expectedHip,expectedRotation))
        {
            float body=1f-Ease(.014f,.23f,throwPreparationIn);
            chest.localRotation=Quaternion.Slerp(chest.localRotation,
                Quaternion.Euler(2f-6f*load-6f*drive,-turn*.68f,leadSide*2f*load),body);
            neck.localRotation=Quaternion.Slerp(neck.localRotation,Quaternion.Euler(-1f+5f*load-2f*drive,0f,0f),body);
            head.localRotation=Quaternion.Slerp(head.localRotation,Quaternion.Euler(0f,-turn*.30f,0f),body);
        }
        float finish=Mathf.Min(.012f,armPreparationLead*.16f);
        float reach = (1f-Ease(finish,armPreparationLead,throwPreparationIn))*approaching;
        if (reach < .001f) return;
        Quaternion facingOffset = hips.rotation*Quaternion.Inverse(expectedRotation);
        Vector3 approach = Vector3.ProjectOnPlane(facingOffset*lane,Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up,approach);
        float arc = Mathf.Sin(Mathf.PI*reach)*scale;
        for (int i=0;i<2;i++)
        {
            float side = i==0 ? -1f : 1f;
            ThrowGrip(side,lane,throwPreparationGrip,load,0f,out var wrist,out var fingers,out var pole);
            var arm = arms[i];
            Vector3 startPole = (arm.lower.position-arm.upper.position).normalized;
            Vector3 raised = hips.position+facingOffset*(wrist-expectedHip);
            Vector3 path = Vector3.Lerp(arm.end.position,raised,reach) + (approach*.24f+right*(side*.075f))*arc;
            AimBentLimb(arm,path,upperArmLength,forearmLength,Vector3.Slerp(startPole,facingOffset*pole.normalized,reach));
            Quaternion hand = Quaternion.FromToRotation(arm.end.TransformDirection(Vector3.down),facingOffset*fingers)*arm.end.rotation;
            arm.end.rotation = Quaternion.Slerp(arm.end.rotation,hand,reach);
        }
    }

    bool StageThrowFeet(Vector3 centre,Vector3 lane,Vector3 right,float leadSide,Vector3 halfStance,
        Vector3 expectedHip,Quaternion expectedRotation)
    {
        float moment = matchSampleTime + throwPreparationIn;
        if (Mathf.Abs(stagedThrowMoment-moment) > .005f)
        {
            // The first step needs the full approach window length to plant.
            if (throwPreparationIn < MatchFeed.ThrowPreparationLead-.045f) return false;
            stagedThrowMoment = moment;
            GetSolePoints(0,out var leftHeel,out var leftToe);
            GetSolePoints(1,out var rightHeel,out var rightToe);
            float left = Mathf.Min(leftHeel.y,leftToe.y);
            float rightStud = Mathf.Min(rightHeel.y,rightToe.y);
            throwFirstStep = Mathf.Abs(left-rightStud) > .024f ? (left > rightStud ? 0 : 1) : (leadSide > 0f ? 1 : 0);
            for (int i=0;i<2;i++)
            {
                throwStartAnkles[i] = legs[i].end.position;
                throwStartBoots[i] = legs[i].end.rotation;
            }
            Vector3 start = (throwStartAnkles[0]+throwStartAnkles[1])*.5f;
            throwLongApproach=Vector3.ProjectOnPlane(start-centre,Vector3.up).sqrMagnitude>1.10f*1.10f;
        }

        float elapsed = MatchFeed.ThrowPreparationLead - throwPreparationIn;
        float settled = Ease(.035f,.522f,elapsed);
        Vector3 hip = Vector3.Lerp(hips.position,expectedHip,settled);
        hip.y -= .035f*scale*Mathf.Sin(Mathf.PI*settled);
        Quaternion rotation = Quaternion.Slerp(hips.rotation,expectedRotation,settled);
        int firstFoot = throwFirstStep;
        int followingFoot = 1-firstFoot;
        // Longer approaches take one more closing step into the final stance.
        float firstLanding = throwLongApproach ? .197f : .265f;
        float followingLanding = throwLongApproach ? .391f : .535f;
        float handoffFirst = Ease(firstLanding-.06f,firstLanding+.052f,elapsed);
        float handoffSecond = throwLongApproach?Ease(followingLanding-.052f,followingLanding+.049f,elapsed):0f;
        float supportFlex = throwLongApproach ?
            .095f*Mathf.Sin(Mathf.PI*handoffFirst)+.055f*Mathf.Sin(Mathf.PI*handoffSecond) :
            .040f*Mathf.Sin(Mathf.PI*handoffFirst);
        hip.y -= supportFlex*scale;
        float firstSide = firstFoot == 0 ? -1f : 1f;
        float followingSide = -firstSide;
        Quaternion facing = Quaternion.LookRotation(lane,Vector3.up);
        Quaternion firstPlanted = facing*Quaternion.Euler(0,firstSide*10f,0f);
        Quaternion followingPlanted = facing*Quaternion.Euler(0,followingSide*10f,0f);
        Vector3 firstTarget = centre+((firstSide==leadSide?halfStance:-halfStance)+Vector3.up*.0895f)*scale;
        Vector3 followingTarget = centre+((followingSide==leadSide?halfStance:-halfStance)+Vector3.up*.0895f)*scale;
        Vector3 firstMark = throwLongApproach?Vector3.Lerp(throwStartAnkles[firstFoot],firstTarget,.51f):firstTarget;
        firstMark.y = firstTarget.y;
        Vector3 rearMark = throwStartAnkles[followingFoot];
        rearMark.y = Mathf.Lerp(rearMark.y,transform.position.y-BootSoleHeight(throwStartBoots[followingFoot]),Ease(.004f,.067f,elapsed));
        float firstPhase=Ease(.020f,firstLanding,elapsed);
        float secondPhase=Ease(firstLanding,followingLanding,elapsed);
        float closePhase=throwLongApproach?Ease(followingLanding,.535f,elapsed):0f;
        Vector3 firstAnkle=Vector3.Lerp(throwStartAnkles[firstFoot],firstMark,firstPhase);
        firstAnkle=Vector3.Lerp(firstAnkle,firstTarget,closePhase);
        firstAnkle.y+=.076f*scale*(Mathf.Sin(Mathf.PI*firstPhase)+Mathf.Sin(Mathf.PI*closePhase));
        Vector3 followingAnkle=Vector3.Lerp(rearMark,followingTarget,secondPhase);
        followingAnkle.y+=.080f*scale*Mathf.Sin(Mathf.PI*secondPhase);
        Quaternion firstBoot=Quaternion.Slerp(throwStartBoots[firstFoot],firstPlanted,firstPhase);
        Quaternion followingBoot=Quaternion.Slerp(throwStartBoots[followingFoot],followingPlanted,secondPhase);

        // Keep the pelvis within reach of the stance boot as the other foot steps.
        Vector3 followingSupport=ConstrainThrowSupport(hip,rotation,followingFoot,followingAnkle);
        Vector3 firstSupport=ConstrainThrowSupport(hip,rotation,firstFoot,firstAnkle);
        float firstSupportWeight=handoffFirst*(1f-handoffSecond);
        hip=Vector3.Lerp(followingSupport,firstSupport,firstSupportWeight);
        hips.position=hip;
        hips.rotation=rotation;
        AimThrowStep(firstFoot,firstAnkle,firstBoot,lane+right*(firstSide*.18f));
        AimThrowStep(followingFoot,followingAnkle,followingBoot,lane+right*(followingSide*.18f));
        return true;
    }

    Vector3 ConstrainThrowSupport(Vector3 hip,Quaternion rotation,int foot,Vector3 ankle)
    {
        Vector3 span=hip+rotation*(legs[foot].upper.localPosition*scale)-ankle;
        float length=(femur+tibia-.026f)*scale;
        float height=Mathf.Max(0f,span.y);
        span.y=0f;
        float flat=span.magnitude;
        float allowedHeight=Mathf.Sqrt(Mathf.Max(0f,length*length-flat*flat));
        float lowering=Mathf.Clamp(height-allowedHeight,0f,.115f*scale);
        hip.y-=lowering;
        height-=lowering;
        float room=Mathf.Sqrt(Mathf.Max(0f,length*length-height*height));
        return hip-Vector3.ClampMagnitude(span,Mathf.Max(0f,flat-room));
    }

    void AimThrowStep(int foot,Vector3 ankle,Quaternion sole,Vector3 bend)
    {
        ankle.y=Mathf.Max(ankle.y,transform.position.y-BootSoleHeight(sole));
        AimBentLimb(legs[foot],ankle,femur,tibia,bend);
        legs[foot].end.rotation=sole;
    }

    void OverheadThrow()
    {
        bool held = cue == MatchFeed.ContactKind.ThrowSetup;
        float age = held ? 0f : cueAge;
        float weight = 1f - Ease(.17f, .48f, age);
        if (weight < .001f) return;

        Vector3 inward = contactPoint.z < 0f ? Vector3.forward : Vector3.back;
        Vector3 spot = new Vector3(contactPoint.x, transform.position.y, contactPoint.z);
        bool newRestart = !previousBallAvailable || throwStance.sqrMagnitude < .01f ||
            wind < lastThrowWind || wind - lastThrowWind > .55f || (spot - lastThrowSpot).sqrMagnitude > .25f;
        if (newRestart)
        {
            Vector3 arrival = Vector3.Dot(transform.forward,inward) < -.2f ? inward : transform.forward;
            throwStance = Vector3.Slerp(inward,arrival,.65f).normalized;
            throwLane = throwStance;
            lastThrowSpot = spot;
            throwStartWind = lastThrowWind = wind;
            throwingForward = false;
            previousThrowLoad = 0f;
        }
        float dt = Mathf.Clamp((wind - lastThrowWind) / 1.9f, 0f, .12f);
        lastThrowWind = wind;
        Vector3 travel = Vector3.ProjectOnPlane(worldBall - contactPoint, Vector3.up);
        if (held && plannedIn>=0f && plannedDirection.sqrMagnitude>.01f)
            throwLane = Vector3.Slerp(throwLane,plannedDirection.normalized,1f-Mathf.Exp(-24f*dt)).normalized;
        else if (travel.sqrMagnitude > .00004f)
        {
            Vector3 observed = held ? -travel.normalized : travel.normalized;
            throwLane = Vector3.Slerp(throwLane, observed, 1f-Mathf.Exp(-24f*dt)).normalized;
        }

        // The returning ball starts the forward drive before the recorded release.
        // The rear hip and rib cage settle while the player finds the receiver.
        float load = held ? Mathf.Clamp01(travel.magnitude/.43f) : 0f;
        if (held && ((plannedIn>=0f && plannedIn<.21f) || (previousThrowLoad>.25f && load<previousThrowLoad-.0001f)))
            throwingForward = true;
        previousThrowLoad = load;
        float drive = held ? (throwingForward ? 1f-load : 0f) :
            throwingForward ? 1f : Ease(0f,.09f,age);
        float settle = Ease(0f,.36f,(wind-throwStartWind)/1.9f);
        float follow = Ease(0f,.17f,age);

        // Fixed, split stance oriented when the thrower arrived at the line.
        // Position the nearer boot on the paint, with its heel remaining outside.
        Vector3 baseCentre = ThrowBase(spot,inward,throwStance,
            out var stanceRight,out var leadSide,out var halfStance);
        float transfer = -.06f-.20f*settle-.26f*load+.08f*drive+.84f*follow;
        float height = .918f-.013f*settle-.035f*load+.007f*drive-.038f*follow;
        Vector3 hip = baseCentre+(halfStance*transfer+Vector3.up*height)*scale;
        hips.position = Vector3.Lerp(hips.position,hip,weight);

        Quaternion facing = Quaternion.LookRotation(Vector3.Slerp(throwStance,throwLane,.72f),Vector3.up);
        float turn = leadSide*(4f+6f*load-10f*drive-5f*follow);
        hips.rotation = Quaternion.Slerp(hips.rotation,facing*Quaternion.Euler(-1f-2f*load+1f*drive+7f*follow,turn,leadSide*(-2f*load+2f*drive)),weight);
        chest.localRotation = Quaternion.Slerp(chest.localRotation,
            Quaternion.Euler(2f-6f*load-6f*drive+28f*follow,-turn*.68f,leadSide*(2f*load-3f*follow)),weight);
        neck.localRotation = Quaternion.Slerp(neck.localRotation,Quaternion.Euler(-1f+5f*load-2f*drive-12f*follow,0,0),weight);
        head.localRotation = Quaternion.Slerp(head.localRotation,Quaternion.Euler(0,-turn*.30f,0),weight);

        for (int i=0;i<2;i++)
        {
            float side = i==0 ? -1f : 1f;
            bool leads = side==leadSide;
            Vector3 ankle = baseCentre+((leads?halfStance:-halfStance)+Vector3.up*.0895f)*scale;
            Quaternion planted = Quaternion.LookRotation(throwStance,Vector3.up)*Quaternion.Euler(0,side*10f,0);
            float heelLift = leads ? 0f : 23f*Ease(.02f,.16f,age);
            Quaternion boot = planted*Quaternion.Euler(heelLift,0,0);
            Vector3 toe = new Vector3(0,-.0895f,.139f);
            ankle += (planted*toe-boot*toe)*scale;
            var leg = legs[i];
            float step = Ease(leads?.245f:.195f,leads?.479f:.447f,age);
            Quaternion sole = Quaternion.Slerp(leg.end.rotation,boot,1f-step);
            Vector3 target = Vector3.Lerp(leg.end.position,ankle,1f-step);
            if (!leads) target.y += .052f*scale*Mathf.Sin(Mathf.PI*step);
            // As the thrower steps back into play, the blended boot still has to clear the turf.
            target.y = Mathf.Max(target.y,transform.position.y-BootSoleHeight(sole));
            AimBentLimb(leg,target,femur,tibia,throwStance+stanceRight*(side*.18f));
            leg.end.rotation = sole;

            // Cup the sides of the real ball through release. The elbows unfold
            // ahead of the hands, which separate and turn down on the follow-through.
            float armTime = Mathf.Clamp01(age/(leads?.21f:.18f));
            ThrowGrip(side,throwLane,held?worldBall:contactPoint,load,armTime,
                out var wrist,out var fingers,out var pole);
            var arm = arms[i];
            AimBentLimb(arm,Vector3.Lerp(arm.end.position,wrist,weight),upperArmLength,forearmLength,pole);
            Quaternion hand = Quaternion.FromToRotation(arm.end.TransformDirection(Vector3.down),fingers)*arm.end.rotation;
            arm.end.rotation = Quaternion.Slerp(arm.end.rotation,hand,weight);
        }
    }

    Vector3 ThrowBase(Vector3 point,Vector3 inward,Vector3 stance,
        out Vector3 stanceRight,out float leadSide,out Vector3 halfStance)
    {
        stanceRight = Vector3.Cross(Vector3.up,stance);
        float acrossLine = Vector3.Dot(stanceRight,inward);
        leadSide = Mathf.Abs(acrossLine) > .12f ? -Mathf.Sign(acrossLine) : (startPhase < .5f ? -1f : 1f);
        halfStance = stance*.17f+stanceRight*(.155f*leadSide);
        float inset = Mathf.Abs(Vector3.Dot(halfStance,inward))+.015f;
        Vector3 ground = new Vector3(point.x,transform.position.y,point.z);
        return ground-inward*(inset*scale);
    }

    void ThrowGrip(float side,Vector3 lane,Vector3 ball,float load,float armTime,
        out Vector3 wrist,out Vector3 fingers,out Vector3 pole)
    {
        Vector3 right = Vector3.Cross(Vector3.up,lane);
        float reach = 1f-(1f-armTime)*(1f-armTime);
        Vector3 palm = ball+right*(side*(.108f+.059f*reach))
            +lane*(-.018f+.62f*reach)-Vector3.up*(.018f+.52f*armTime*armTime);
        fingers = (-right*side*(.34f-.18f*reach)+lane*(.48f+.49f*reach)
            +Vector3.up*(.80f-1.40f*armTime)).normalized;
        wrist = palm-fingers*(.054f*scale);
        pole = right*side*(1.05f-.45f*reach)+lane*(-.50f-.44f*load+.72f*reach)+
            Vector3.up*(.16f+.22f*load-.30f*reach);
    }
}
