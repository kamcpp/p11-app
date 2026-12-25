using UnityEngine;

public sealed partial class FootballerVisual
{
    struct DirectionalPlant
    {
        public bool planted, swinging, toe, exiting;
        public float age, duration, heading, pitch, landingHeading, handoffStart;
        public Vector3 mark, landing;
    }

    readonly DirectionalPlant[] directionalPlants = new DirectionalPlant[2];
    bool allowDirectionalPlant;

    void PlantDirectionalSteps(Vector3 velocity,float dt)
    {
        if(!allowDirectionalPlant)
        {
            directionalPlants[0]=directionalPlants[1]=default;
            return;
        }
        // Make room for the incoming ball or the longer forward stride before
        // those poses take precedence. Finish any turn step already in flight.
        bool roomForTurn=velocity.sqrMagnitude<4.4f*4.4f &&
            (contactLocal.sqrMagnitude>4.7f*4.7f || defendingStepRoom>.32f);
        float turnStrength=Mathf.Max(directionalStepFreedom,defendingStepRoom);
        bool continueStep=roomForTurn && turnStrength>.30f;
        for(int i=0;i<2;i++)
        {
            ref var step=ref directionalPlants[i];
            ref var target=ref legGoals[i];
            if(!step.planted && !step.swinging)
            {
                var sample=plants[i];
                bool entering=target.groundContact>=.44f || (defendingStepRoom>.55f && sample.planted);
                if(!continueStep || turnStrength<.40f || !entering || !sample.hasSoleSample ||
                    Mathf.Min(sample.lastHeel.y,sample.lastToe.y)>transform.position.y+.024f) continue;
                Vector3 forward=(sample.lastToe-sample.lastHeel).normalized;
                step=new DirectionalPlant {
                    planted=true,
                    toe=sample.lastToe.y<sample.lastHeel.y,
                    heading=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,
                    pitch=Mathf.Asin(-forward.y)*Mathf.Rad2Deg,
                    mark=sample.lastToe.y<sample.lastHeel.y?sample.lastToe:sample.lastHeel
                };
            }
            step.age+=dt;
            if(step.swinging)
            {
                bool regularSwing=target.groundContact<.64f || target.ankle.y-target.floorY>.028f;
                if(!step.exiting && !continueStep && (!roomForTurn || localTravel.z>.52f) && regularSwing)
                {
                    // Rejoin a regular swing already in progress before taking another step.
                    step.exiting=true;
                    step.handoffStart=step.age;
                }
                PoseDirectionalSwing(i,velocity,dt);
                continue;
            }

            var stud=step.toe?ForefootStud:HeelStud;
            float pitch=step.pitch*(1f-Ease(0f,.075f,step.age));
            var boot=Quaternion.Euler(pitch,Mathf.DeltaAngle(yaw,step.heading),0f);
            Vector3 ankle=transform.InverseTransformPoint(step.mark)-boot*stud;
            Vector3 hip=transform.InverseTransformPoint(legs[i].upper.position);
            Vector3 travel=transform.InverseTransformVector(velocity);
            Vector3 ahead=ankle-hip-travel*.083f;
            Vector3 rotated=Quaternion.Euler(0f,-steeringSpeed*.05f,0f)*(ankle-travel*.05f);
            bool crossing=(2*i-1)*rotated.x<-.065f;
            float legReach=femur+tibia-.026f;
            float height=Mathf.Max(0f,hip.y-ankle.y-.052f);
            float room=Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0f,legReach*legReach-height*height)),.285f,.43f);
            float horizontal=ahead.x*ahead.x+ahead.z*ahead.z;
            bool overreach=horizontal>room*room;
            bool endOfStep=target.groundContact<.46f && step.age>.105f;
            var other=directionalPlants[1-i];
            var otherSample=plants[1-i];
            bool otherOnTurf=Mathf.Min(otherSample.lastHeel.y,otherSample.lastToe.y)<transform.position.y+.033f;
            bool otherTakingWeight=other.planted || otherOnTurf && (!other.swinging || other.age>other.duration*.76f);
            // While the other boot is airborne, keep supporting the turn as long as
            // the pelvis can still make room for this plant.
            float supportedReach=femur+tibia+.048f;
            bool mustRelease=(ankle-hip).sqrMagnitude>supportedReach*supportedReach;
            if(step.age>.061f && ((otherTakingWeight && (overreach || crossing || endOfStep)) || mustRelease))
            {
                step.exiting=!continueStep;
                step.swinging=true;
                step.planted=false;
                step.age=0f;
                step.pitch=pitch;
                step.duration=Mathf.Lerp(0.250f,0.195f,Ease(.9f,4.3f,move));
                step.handoffStart=.18f*step.duration;
                step.landing=DirectionalLanding(i,velocity,step.duration);
                step.landingHeading=DirectionalLandingHeading(i,step.duration);
                PoseDirectionalSwing(i,velocity,dt);
                continue;
            }
            ref var gait=ref plants[i];
            bool handoff=(!roomForTurn || turnStrength<.24f) && gait.planted &&
                !overreach && target.groundContact>.82f;
            target.ankle=ankle;
            target.boot=boot;
            target.floorY=ankle.y;
            target.contactLock=1f;
            target.pressure=Mathf.Max(target.pressure,.62f);
            target.supportWeight=1f;
            if(handoff)
            {
                // Resume ordinary gait on the same mark when both poses are in stance.
                gait.footprintForward=Quaternion.Euler(0f,step.heading,0f)*Vector3.forward;
                gait.footprintHeel=step.mark-gait.footprintForward*((stud.z-HeelStud.z)*scale);
                gait.hasFootprint=true;
                gait.worldPosition=transform.TransformPoint(ankle);
                gait.groundYaw=step.heading;
                gait.liftOffset=Vector3.zero;
                step=default;
            }
        }
    }

    float DirectionalLandingHeading(int i,float untilLanding) =>
        yaw+Mathf.Clamp(steeringSpeed*untilLanding,-32f,32f)+(2*i-1)*7f;

    Vector3 DirectionalLanding(int i,Vector3 velocity,float untilLanding)
    {
        var right=Quaternion.Euler(0f,DirectionalLandingHeading(i,untilLanding),0f)*Vector3.right;
        float width=Mathf.Lerp(.148f,.126f,defendingStepRoom)+.061f*jockey;
        Vector3 point=transform.position+velocity*(untilLanding+.038f-.022f*defendingStepRoom)+
            right*((2*i-1)*width*scale);
        point.y=transform.position.y+.0028f;
        return point;
    }

    static float DirectionalSwingProgress(float t)
    {
        float time=Mathf.InverseLerp(0.028f,0.963f,t);
        const float ramp=.30f;
        // Integrate eased velocity ramps for a soft departure and a quiet touchdown.
        float edge=Mathf.Min(time,1f-time);
        if(edge>=ramp) return (time-.5f*ramp)/(1f-ramp);
        float u=edge/ramp;
        float settle=ramp*u*u*u*(1f-.5f*u)/(1f-ramp);
        return time<.5f ? settle : 1f-settle;
    }

    void PoseDirectionalSwing(int i,Vector3 velocity,float dt)
    {
        ref var step=ref directionalPlants[i];
        ref var target=ref legGoals[i];
        float t=Mathf.Clamp01(step.age/step.duration);
        float handoff=0f;
        if(step.exiting)
        {
            float end=Mathf.Max(step.duration,step.handoffStart+.125f);
            handoff=Ease(step.handoffStart,end,step.age);
            if(handoff>=1f)
            {
                step=default;
                return;
            }
        }
        float follow=Damp(24f,dt)*(1f-Ease(.10f,.52f,t));
        step.landing=Vector3.Lerp(step.landing,DirectionalLanding(i,velocity,step.duration-step.age),follow);
        step.landingHeading=Mathf.LerpAngle(step.landingHeading,DirectionalLandingHeading(i,step.duration-step.age),follow);
        var stud=step.toe?ForefootStud:HeelStud;
        var takeoffOffset=Quaternion.Euler(step.pitch,step.heading,0f)*stud;
        Vector3 takeoff=step.mark-takeoffOffset*scale;
        float sweep=DirectionalSwingProgress(t);
        float lift=Ease(0f,.185f,t)*(1f-Ease(0.690f,1f,t));
        float pitch=Mathf.Lerp(step.pitch,0f,sweep)+9f*lift*(1f-1.5f*sweep);
        float heading=Mathf.LerpAngle(step.heading,step.landingHeading,sweep);
        var boot=Quaternion.Euler(pitch,Mathf.DeltaAngle(yaw,heading),0f);
        Vector3 ankle=transform.InverseTransformPoint(Vector3.Lerp(takeoff,step.landing,sweep));
        ankle.y=Mathf.Lerp(transform.InverseTransformPoint(step.mark).y,.0028f/scale,sweep)-
            Mathf.Min((boot*HeelStud).y,(boot*ForefootStud).y)+0.070f*lift;
        // Lift around the last supporting stud before carrying the sole forward.
        Vector3 roll=transform.InverseTransformVector(takeoffOffset*scale)-boot*stud;
        ankle.x+=roll.x*(1f-sweep);
        ankle.z+=roll.z*(1f-sweep);
        if(step.exiting)
        {
            ankle=Vector3.Lerp(ankle,target.ankle,handoff);
            boot=Quaternion.Slerp(boot,target.boot,handoff);
        }
        target.ankle=ankle;
        target.floorY=ankle.y-0.070f*lift;
        target.boot=boot;
        // Let the pelvis carry the last bit of reach until the sole clears the turf.
        float unloading=1f-Ease(0f,.22f,t);
        target.contactLock=.72f*unloading;
        target.supportWeight=.48f*unloading;
        target.pressure=0f;
        if(step.exiting || t<1f) return;
        step.planted=true;
        step.swinging=false;
        step.age=step.pitch=0f;
        step.heading=step.landingHeading;
        step.mark=transform.TransformPoint(ankle+boot*stud);
    }
}
