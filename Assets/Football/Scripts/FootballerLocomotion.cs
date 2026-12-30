using UnityEngine;

public sealed partial class FootballerVisual
{
    Vector3 travelWorld;
    float steeringSpeed, filteredCadence;
    float locomotionWeight, turnLoad, plantTurn;
    Vector3 gaitShiftWorld;
    float gaitPressure;
    FootballerGait.Blend gaitCycle;
    FootballerGait.Pose gaitBody;
    float gaitCycleWeight;

    internal bool AtlasFootwork { get; set; }
    float shuffleBlend, directionalStepFreedom, defendingStepRoom;
    bool markingCarrier;
    float jockey, jockeySide;

    void ReadJockey(bool reset,float dt)
    {
        // A defender facing a dribbler sits lower before the duel. Ease
        // out when the ball is pushed past him or he turns to chase.
        float target=0f;
        if(markingCarrier && ballAvailable && FreeBalance && !preparing && !SprintTouchActive &&
            strikeTime>.32f && slideIn<=0f && headerIn<=0f && bodyContactIn<=0f)
        {
            float distance=contactLocal.magnitude;
            float square=Ease(.14f,.78f,contactLocal.z/Mathf.Max(distance,.1f));
            float room=Ease(.65f,1.66f,distance)*(1f-Ease(3.2f,5.75f,distance));
            target=square*room*(1f-Ease(2.35f,4.55f,move))*(1f-Ease(.06f,.33f,reception));
        }
        float shift=Mathf.Clamp(contactLocal.x*.75f,-1f,1f)*target;
        jockey=reset ? target : Mathf.Lerp(jockey,target,Damp(target>jockey?12f:18f,dt));
        jockeySide=reset ? shift : Mathf.Lerp(jockeySide,shift,Damp(12f,dt));
    }

    void SetJockeyStance()
    {
        hips.localPosition+=new Vector3(.048f*jockeySide,-.093f*jockey,-.033f*jockey);
        chest.localRotation*=Quaternion.Euler(12f*jockey,9f*jockeySide,-5f*jockeySide);
        neck.localRotation*=Quaternion.Euler(-8f*jockey,-5f*jockeySide,3f*jockeySide);
    }

    void ReadDirectionalFootwork(bool possession,Vector3 velocity,float dt)
    {
        bool contact = keeper || official || AtlasFootwork || possession || !ballAvailable ||
            preparing || SprintTouchActive || ReactingToFoul || strikeTime < .40f ||
            tackleWeight > .02f || tackleLossWeight > .02f || slideWeight > .02f;
        allowDirectionalPlant = !contact;
        if (contact)
        {
            directionalStepFreedom = defendingStepRoom = 0f;
            return;
        }
        float sideways = Ease(.36f,.79f,Mathf.Abs(localTravel.x));
        float backward = Ease(.31f,.79f,-localTravel.z);
        float directionalMotion = Mathf.Max(sideways,backward) * Ease(.37f,.93f,move);
        float openPitch = Ease(2.7f,3.65f,contactLocal.magnitude) * (1f-Ease(.09f,.29f,press));
        directionalStepFreedom = directionalMotion * openPitch;
        defendingStepRoom = directionalMotion * DefendingStepRoom(velocity,dt);
    }

    float DefendingStepRoom(Vector3 velocity,float dt)
    {
        if(!previousBallAvailable || dt<.001f || tacklePreview.remaining>0f ||
            (plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0f && plannedIn<.43f)) return 0f;
        Vector3 lane = Vector3.ProjectOnPlane(worldBall-transform.position,Vector3.up);
        float distance = lane.magnitude/scale;
        if(distance<1.2f || distance>4.7f) return 0f;

        Vector3 ballVelocity = (worldBall-previousBall)/dt;
        float closingSpeed = Mathf.Max(0f,Vector3.Dot(velocity-ballVelocity,lane.normalized)/scale);
        // Take an adjustment step only when there is time to land before a challenge.
        float runway = distance-.72f-closingSpeed*.38f;
        return Ease(1.20f,1.76f,distance) * (1f-Ease(4.35f,4.7f,distance)) *
            Ease(.18f,.76f,runway) * (1f-Ease(2.30f,3.7f,move)) * (1f-Ease(.03f,.17f,reception));
    }

    float DirectionalAnchorRelease(int foot,Vector3 ankle)
    {
        // Ease off a footprint before it pulls the unloaded boot across the
        // other leg or the turning pelvis outruns the available leg reach.
        int side = foot*2-1;
        float crossover = Ease(.015f,.18f,-side*ankle.x);
        Vector3 fromHip = ankle-transform.InverseTransformPoint(legs[foot].upper.position);
        fromHip.y = 0f;
        float overreach = Ease(.30f,.59f,fromHip.magnitude);
        return Mathf.Max(crossover,overreach)*directionalStepFreedom;
    }

    float AtlasCadence(float cadence,bool reset,float dt)
    {
        bool action=slideWeight>.02f || tackleWeight>.02f || tackleLossWeight>.02f ||
            preparing || shotWeight>.05f || passWeight>.08f || grip>.05f || SprintTouchActive;
        float sideways=Ease(.28f,.80f,Mathf.Abs(localTravel.x))*Ease(.22f,.85f,move);
        float target=action ? 0f : sideways;
        shuffleBlend=Mathf.Lerp(shuffleBlend,target,reset?1:Damp(action?28f:16f,dt));
        // Shorter support intervals let the trailing foot close before the hips pass it.
        float quickSteps=Mathf.Clamp(1.1f+move*.91f,1.18f,3.15f);
        return Mathf.Lerp(cadence,Mathf.Max(cadence,quickSteps),shuffleBlend);
    }

    void CompactShuffle(float cadence)
    {
        const float duty=.47f;
        Vector3 cycle=Vector3.ClampMagnitude(localTravel*(move/cadence),.84f);
        for(int i=0;i<2;i++){
            float p=Mathf.Repeat(phase+i*.5f,1);
            float swing=Mathf.InverseLerp(duty,1,p);
            // The boot is stationary on the turf in stance. In swing, ease its
            // world position between consecutive landings, with zero landing speed.
            float offset=duty*.5f-p+Mathf.SmoothStep(0,1,swing);
            float arc=Mathf.Sin(Mathf.PI*swing);
            float side=i*2-1;
            Vector3 ankle=cycle*offset;
            float baseWidth=.067f+.47f*duty*Mathf.Abs(cycle.x);
            ankle.x+=side*baseWidth;
            float pitch=4f*arc;
            var boot=Quaternion.Euler(pitch,side*5f,0);
            ankle.y=-Mathf.Min((boot*HeelStud).y,(boot*ForefootStud).y)+.043f*arc*arc;
            ref var target=ref legGoals[i];
            target.ankle=Vector3.Lerp(target.ankle,ankle,shuffleBlend);
            target.boot=Quaternion.Slerp(target.boot,boot,shuffleBlend);
            float load=p<duty?Mathf.Sin(Mathf.PI*p/duty):0f;
            target.supportWeight=Mathf.Lerp(target.supportWeight,load,shuffleBlend);
            target.pressure=Mathf.Lerp(target.pressure,load,shuffleBlend);
            target.contactLock*=1f-shuffleBlend;
        }
    }

    void ResetLocomotion(Vector3 velocity)
    {
        travelWorld=velocity.normalized;
        steeringSpeed=filteredCadence=locomotionWeight=turnLoad=plantTurn=0f;
    }

    float SteeringStep(float angle,float speed,float dt)
    {
        float limit=320f*dt;
        float original=Mathf.Clamp(angle,-limit,limit);
        if (dt<=0f) return original;
        bool contact=keeper || official || !ballAvailable || preparing || SprintTouchActive ||
            slideWeight>.02f || shotWeight>.02f || passWeight>.02f || strikeTime<.26f ||
            cue==MatchFeed.ContactKind.ThrowIn || cue==MatchFeed.ContactKind.ThrowSetup;
        float weight=contact ? 0f : Mathf.Lerp(.46f,.90f,Ease(.18f,4.3f,speed));
        if (plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0)
            weight*=Ease(.32f,.50f,plannedIn);

        float response=Mathf.Lerp(.071f,.116f,Ease(.5f,5.7f,speed));
        float desired=Mathf.Clamp(angle/response,-320f,320f);
        steeringSpeed=Mathf.Lerp(steeringSpeed,desired,Damp(18f,dt));
        // Retain a little angular momentum on a reversal, but never step
        // through the requested heading once the body catches up.
        float step=steeringSpeed*dt;
        if (step*angle>=0f) step=Mathf.Clamp(step,-Mathf.Abs(angle),Mathf.Abs(angle));
        else step=Mathf.Clamp(step,-limit*.30f,limit*.30f);
        if (Mathf.Abs(angle)<1.2f) step=original;
        return Mathf.Lerp(original,step,weight);
    }

    void UpdateTravel(Vector3 velocity,float speed,bool reset,float dt)
    {
        if (speed<=.07f) return;
        Vector3 direction=velocity/speed;
        if (keeper || official)
        {
            var local=transform.InverseTransformDirection(direction);
            localTravel=reset ? local : Vector3.Slerp(localTravel,local,Damp(20f,dt)).normalized;
            return;
        }

        // Keep the previous heading in world space. Otherwise a body turn
        // rotates the cached stride a second time before the next foot lands.
        float response=Mathf.Lerp(19f,27f,Ease(.1f,.7f,Mathf.Abs(cornering)));
        if (reset || travelWorld.sqrMagnitude<.1f) travelWorld=direction;
        else
        {
            float from=Mathf.Atan2(travelWorld.x,travelWorld.z)*Mathf.Rad2Deg;
            float to=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
            float course=Mathf.LerpAngle(from,to,Damp(response,dt))*Mathf.Deg2Rad;
            travelWorld=new Vector3(Mathf.Sin(course),0f,Mathf.Cos(course));
        }
        localTravel=transform.InverseTransformDirection(travelWorld);
    }

    float RunningCadence(float cadence,bool reset,float dt)
    {
        gaitCycle=FootballerGait.AtSpeed(move);
        if(gaitCycle.Available && !reset)
        {
            float walkPace=Mathf.Lerp(.72f,1f,Ease(.30f,1.39f,move));
            cadence=Mathf.Lerp(cadence,gaitCycle.Cadence*walkPace,AuthoredGaitWeight());
        }
        float onBall=Mathf.Lerp(1.52f,2.02f,Ease(2f,7.2f,move));
        cadence=Mathf.Lerp(cadence,Mathf.Max(cadence,onBall),closeStride);
        if (reset || filteredCadence<=.01f) filteredCadence=cadence;
        else filteredCadence=Mathf.Lerp(filteredCadence,cadence,Damp(12f,dt));
        return Mathf.Lerp(cadence,filteredCadence,locomotionWeight*.80f);
    }

    float AuthoredGaitWeight()
    {
        // The authored cycles are forward movement. Shuffles and ball actions
        // use the existing contact-specific poses and the same world anchors.
        float turn=Mathf.Max(pivot,Mathf.Abs(plantTurn));
        return locomotionWeight*Ease(.54f,1.06f,move)*Ease(.52f,.90f,localTravel.z)*
            (1f-Ease(.18f,.66f,turn));
    }

    void UpdateLocomotion(float dt,bool reset)
    {
        bool contact=keeper || official || !ballAvailable || preparing || SprintTouchActive ||
            slideWeight>.02f || tackleBrace>.05f || tackleLossWeight>.05f ||
            cue==MatchFeed.ContactKind.ThrowIn || cue==MatchFeed.ContactKind.ThrowSetup;
        float target=contact ? 0f :
            Ease(.26f,.60f,strikeTime)*(1f-Ease(.025f,.26f,reception))*
            (1f-Mathf.Max(shotWeight,Mathf.Max(passWeight,cushionWeight)))*
            (1f-.80f*Mathf.Max(shield,press));
        if (plannedKick!=MatchFeed.ContactKind.None && plannedIn>=0f)
            target*=Ease(.30f,.53f,plannedIn);
        if (sprintPreview.remaining>0f)
            target*=Ease(.14f,.28f,sprintPreview.remaining);
        locomotionWeight=reset || contact ? target :
            Mathf.Lerp(locomotionWeight,target,Damp(target<locomotionWeight?26f:10f,dt));

        float turning=0f;
        if (travelWorld.sqrMagnitude>.1f)
        {
            var right=Vector3.Cross(Vector3.up,travelWorld.normalized);
            float acceleration=Vector3.Dot(runAcceleration,right);
            turning=Mathf.Clamp(acceleration/7.4f+steeringSpeed/420f,-1f,1f);
        }
        turnLoad=reset ? 0f : Mathf.Lerp(turnLoad,turning*Ease(.48f,3f,move),Damp(13f,dt));
        plantTurn=turnLoad*locomotionWeight;
    }

    void TransferGaitWeight(float blend,float running,bool reset,float dt)
    {
        var left=legGoals[0];
        var right=legGoals[1];
        float pressure=Mathf.Max(left.pressure,right.pressure);
        float redirect=Mathf.Max(Mathf.Abs(plantTurn),.72f*braking);
        // Follow the actual support boot. On a cut the load goes through that
        // leg before the pelvis rises into the next stride.
        Vector3 center=(left.ankle*left.pressure+right.ankle*right.pressure)/
            Mathf.Max(left.pressure+right.pressure,.001f);
        center.y=0f;
        var shift=Vector3.ClampMagnitude(new Vector3(center.x*.26f,0f,center.z*.15f),.074f);
        shift*=pressure*(.66f+.34f*redirect);
        shift.y=locomotionWeight*blend*(1f-pressure)*Mathf.Lerp(.006f,.023f,running)
            -pressure*(.017f+.032f*redirect);
        shift.x=Mathf.Lerp(shift.x,gaitBody.sway,gaitCycleWeight*(1f-.46f*redirect));
        shift.y=Mathf.Lerp(shift.y,gaitBody.rise,gaitCycleWeight);
        if (BlueHourFootwork)
        {
            float loadedTurn = redirect * Mathf.Max(left.contactLock,right.contactLock) * pressure;
            shift += Vector3.ClampMagnitude(center*.19f,.05f)*loadedTurn;
            shift.y -= .028f*loadedTurn;
        }
        gaitPressure=Mathf.Lerp(gaitPressure,pressure,reset?1f:Damp(24f,dt));
        gaitShiftWorld=Vector3.Lerp(gaitShiftWorld,transform.TransformDirection(shift),reset?1f:Damp(25f,dt));
        hips.localPosition+=transform.InverseTransformDirection(gaitShiftWorld)*(locomotionWeight*(1f-.76f*MocapPoseWeight));
    }
}
