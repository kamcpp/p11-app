using UnityEngine;

public sealed partial class FootballerVisual
{
    struct ForwardRelease
    {
        public bool ready, loaded, active, forefoot, airborne;
        public float age, duration;
        public Vector3 mark;
        public Quaternion orientation;
    }

    readonly ForwardRelease[] forwardReleases = new ForwardRelease[2];

    bool UseForwardContact(bool possession)
    {
        return !keeper && !official && !AtlasFootwork && !possession && !preparing && !SprintTouchActive &&
            !ReactingToFoul && ballAvailable && contactLocal.sqrMagnitude>1.3f*1.3f &&
            !sprintPreview.AtTime(matchSampleTime) && bodyContactIn<=0f && headerIn<=0f &&
            move>1.82f && localTravel.z>.86f && directionalStepFreedom<.30f && defendingStepRoom<.13f &&
            Mathf.Abs(plantTurn)<.67f && press<.15f &&
            strikeTime>.55f && reception<.085f && tackleWeight<.018f && slideWeight<.018f && tackleLossWeight<.018f &&
            (plannedKick==MatchFeed.ContactKind.None || plannedIn>.45f || plannedIn<0f);
    }

    bool ForwardFootLeavingTurf(int foot,float dt,bool forward,bool reset)
    {
        ref var state=ref forwardReleases[foot];
        ref var plant=ref plants[foot];
        ref var goal=ref legGoals[foot];
        if(reset || !forward || directionalPlants[foot].planted || directionalPlants[foot].swinging)
        {
            state=default;
            return false;
        }
        if(plant.planted && !state.active)
        {
            state.ready|=plant.hasSoleSample && goal.groundContact>.6f &&
                Mathf.Min(plant.lastHeel.y,plant.lastToe.y)<transform.position.y+.072f;
            state.loaded|=goal.pressure>.41f;
            float trailing=Vector3.Dot(goal.ankle-transform.InverseTransformPoint(legs[foot].upper.position),localTravel);
            float load=.235f*Ease(3.0f,5.1f,move);
            bool late=Mathf.Repeat(this.phase+foot*.5f,1f)+.067f>=plant.cycleStance;
            var other=plants[1-foot];
            bool supported=move>5.45f || other.hasSoleSample &&
                Mathf.Min(other.lastHeel.y,other.lastToe.y)<transform.position.y+.035f;
            if(!state.ready || !state.loaded || !late || !supported || goal.pressure>load || trailing>-.19f) return false;
        }
        if(!state.active)
        {
            // The procedural lock can still request support while a fully
            // extended leg has already raised the boot off that mark.
            float minRecoverySpeed=1.65f*scale;
            if(!state.ready && (!plant.hasFootprint || goal.groundContact<=.48f ||
                previousVelocity.sqrMagnitude<minRecoverySpeed*minRecoverySpeed)) return false;
            state.ready=false;
            state.active=true;
            state.airborne=Mathf.Min(plant.lastHeel.y,plant.lastToe.y)>transform.position.y+.075f;
            state.age=0f;
            state.forefoot=plant.lastToe.y<plant.lastHeel.y+.012f;
            state.mark=state.forefoot?plant.lastToe:plant.lastHeel;
            Vector3 axis=(plant.lastToe-plant.lastHeel).normalized;
            state.orientation=Quaternion.Euler(Mathf.Asin(-axis.y)*Mathf.Rad2Deg,
                Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg,0f);
            state.duration=Mathf.Lerp(.139f,.106f,Ease(2.4f,6.6f,move));
        }
        state.age+=dt;
        if(state.age>=state.duration)
        {
            state=default;
            return false;
        }
        // Guide the first part of the swing from the last supporting stud.
        // The match still advances the body's root and the authored cycle
        // supplies the rolling ankle and the rest of the swing.
        Vector3 stud=state.forefoot?ForefootStud:HeelStud;
        Vector3 raw=transform.TransformPoint(goal.ankle+goal.boot*stud);
        float phase=state.age/state.duration;
        float remaining=1f-phase;
        float release=1f-remaining*remaining*remaining;
        var follow=Vector3.Lerp(state.mark,raw,release);
        float lift=.042f*Ease(0f,.30f,phase)*(1f-Ease(.30f,.80f,phase));
        follow.y=Mathf.Lerp(state.mark.y,raw.y,Ease(0f,.65f,phase));
        if(!state.airborne) follow.y=Mathf.Max(follow.y,state.mark.y+lift);
        Quaternion fromWorld=Quaternion.Inverse(transform.rotation);
        var boot=Quaternion.Slerp(fromWorld*state.orientation,goal.boot,Ease(0f,.81f,phase));
        Vector3 ankle=transform.InverseTransformPoint(follow)-boot*stud;
        Vector3 hip=transform.InverseTransformPoint(legs[foot].upper.position);
        var reach=ankle-hip;
        float limit=femur+tibia-.015f;
        float fade=1f-Ease(.52f,1f,phase);
        if(state.airborne) fade*=Ease(0f,.26f,phase);
        float rise=hip.y-Mathf.Sqrt(Mathf.Max(0f,limit*limit-reach.x*reach.x-reach.z*reach.z))-ankle.y;
        ankle.y+=Mathf.Clamp(rise,0f,.026f)*fade;
        float height=Mathf.Max(0f,hip.y-ankle.y);
        reach.y=0f;
        float room=Mathf.Sqrt(Mathf.Max(0f,limit*limit-height*height));
        ankle-=reach.normalized*Mathf.Clamp(reach.magnitude-room,0f,.145f)*fade;
        goal.ankle=ankle;
        goal.boot=boot;
        goal.contactLock=0f;
        plant.hasFootprint=false;
        return true;
    }
}
