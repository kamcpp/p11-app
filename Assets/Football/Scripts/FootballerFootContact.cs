using UnityEngine;

public sealed partial class FootballerVisual
{
    internal bool BlueHourFootwork { get; set; }
    readonly float[] lastTurfLock=new float[2];

    void LockTurfContacts(float dt,bool possession,bool reset)
    {
        bool releaseStride=strideFit<.5f && UseForwardContact(possession);
        bool carryingStride=possession && !keeper && !official && !AtlasFootwork && !preparing &&
            !SprintTouchActive && !ReactingToFoul && move>2.65f &&
            strikeTime>.28f && passWeight<.02f && shotWeight<.02f && cushionWeight<.02f &&
            tackleWeight<.018f && slideWeight<.018f && tackleLossWeight<.018f &&
            (plannedKick==MatchFeed.ContactKind.None || plannedIn<0f || plannedIn>.42f);
        bool walkingOut=!reset && !keeper && !official && !AtlasFootwork && !possession && !preparing &&
            !SprintTouchActive && ballAvailable && contactLocal.sqrMagnitude>4f*4f &&
            move>.41f && move<1.83f && localTravel.z>.70f && directionalStepFreedom<.13f && defendingStepRoom<.13f &&
            Vector3.Dot(runAcceleration,travelWorld)>1.08f && locomotionWeight>.28f &&
            (plannedKick==MatchFeed.ContactKind.None || plannedIn<0f || plannedIn>.50f);
        bool fastRedirect=!reset && !keeper && !official && !AtlasFootwork && !possession && !preparing &&
            !SprintTouchActive && ballAvailable && contactLocal.sqrMagnitude>9f*9f &&
            move>4.1f && localTravel.z>.58f && Mathf.Abs(steeringSpeed)>185f &&
            defendingStepRoom<.13f && press<.15f && strikeTime>.55f && reception<.085f &&
            tackleWeight<.018f && slideWeight<.018f && tackleLossWeight<.018f &&
            (plannedKick==MatchFeed.ContactKind.None || plannedIn<0f || plannedIn>.50f);
        for(int i=0;i<2;i++)
        {
            float lastLock=lastTurfLock[i];
            lastTurfLock[i]=0f;
            if(ForwardFootLeavingTurf(i,dt,releaseStride,reset)) continue;
            ref var plant=ref plants[i];
            ref var target=ref legGoals[i];
            Vector3 heel=target.boot*HeelStud;
            Vector3 toe=target.boot*ForefootStud;
            bool onToe=toe.y<heel.y-.001f || (target.pivotStep>.55f && toe.y<heel.y+.003f);
            float height=(target.ankle.y+Mathf.Min(heel.y,toe.y))*scale;
            if(target.groundContact<=.001f || height>.066f)
            {
                plant.hasFootprint=false;
                continue;
            }
            var other=plants[1-i];
            bool otherBootAirborne=Mathf.Min(other.lastHeel.y,other.lastToe.y)>transform.position.y+.055f;
            if(carryingStride && (localTravel.z>.65f || otherBootAirborne) && plant.hasSoleSample &&
                lastLock<.44f && target.pressure<.43f &&
                Mathf.Min(plant.lastHeel.y,plant.lastToe.y)>transform.position.y+.069f &&
                !AtDribbleContact(dribbleTap,i) && !AtDribbleContact(recoveringTap,i))
            {
                // A dribble can leave the boot higher than the underlying
                // running cycle expects. Let it land before locking the turf.
                plant.hasFootprint=false;
                continue;
            }

            Vector3 forward=target.boot*Vector3.forward;
            float pitch=Mathf.Asin(-forward.y)*Mathf.Rad2Deg;
            float bootYaw=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
            // Let a new loading step keep the mark it actually reached,
            // even when a weakened footprint from the last stride is present.
            bool takingStep=walkingOut && plant.hasSoleSample && plant.hasFootprint && lastLock<.63f &&
                target.groundContact>.84f && target.pivotStep<.13f && height<.028f &&
                Mathf.Min(plant.lastHeel.y,plant.lastToe.y)-transform.position.y<.040f;
            bool existingFootprint=plant.hasFootprint && !takingStep;
            if(!existingFootprint)
            {
                if(height>.039f || target.groundContact<.50f) continue;
                Vector3 contact=transform.TransformPoint(target.ankle+(onToe?toe:heel));
                Vector3 lastContact=onToe?plant.lastToe:plant.lastHeel;
                Vector3 delta=Vector3.ProjectOnPlane(lastContact-contact,Vector3.up);
                // A stud can touch just before the stride enters stance. Keep
                // the mark reached on that frame if it is already at the turf.
                if(takingStep) contact+=delta;
                else if(plant.hasSoleSample && lastContact.y-transform.position.y<.035f)
                    contact+=Vector3.ClampMagnitude(delta,.155f);
                plant.footprintForward=transform.TransformDirection(Quaternion.Euler(0f,bootYaw,0f)*Vector3.forward);
                Vector3 span=plant.footprintForward*((ForefootStud.z-HeelStud.z)*scale);
                plant.footprintHeel=onToe?contact-span:contact;
                plant.hasFootprint=true;
            }

            float lockWeight=target.groundContact*(1f-Ease(.024f,.064f,height));
            if (BlueHourFootwork && !keeper && !official)
            {
                float loaded = Ease(.34f,.81f,target.pressure) * (1f-Ease(.020f,.057f,height));
                lockWeight = Mathf.Lerp(lockWeight,1f,.72f*loaded);
            }
            var direction=transform.InverseTransformDirection(plant.footprintForward);
            float footprintYaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
            // Keep the heel and toe along the original heading until the heel
            // comes up. The boot can then swivel around the loaded forefoot.
            float swivel=onToe ? Ease(2f,13f,pitch) : 0f;
            if(onToe && target.pivotStep>.001f)
            {
                float twist=Mathf.Abs(Mathf.DeltaAngle(bootYaw,footprintYaw));
                // A stationary pivot also needs heel clearance when the boot
                // swivels, even though the underlying adjustment step is flat.
                pitch=Mathf.Max(pitch,9f*target.pivotStep*lockWeight*Ease(3f,20f,twist));
                swivel=Mathf.Max(swivel,target.pivotStep*Ease(1.5f,7.5f,pitch));
            }
            Vector3 stud=onToe?ForefootStud:HeelStud;
            Vector3 marker=plant.footprintHeel+
                plant.footprintForward*((stud.z-HeelStud.z)*scale);
            Vector3 localMarker=transform.InverseTransformPoint(marker);
            if (directionalStepFreedom > 0f)
                lockWeight*=1f-DirectionalAnchorRelease(i,localMarker-target.boot*stud);
            // Do not pull a free boot back to a turn mark it has already left.
            Vector3 lastStud=onToe?plant.lastToe:plant.lastHeel;
            if(fastRedirect && existingFootprint && plant.hasSoleSample && lastLock<.40f &&
                target.pressure<.24f && Vector3.ProjectOnPlane(lastStud-marker,Vector3.up).sqrMagnitude>.16f*.16f)
                lockWeight=0f;
            target.boot=Quaternion.Euler(pitch,Mathf.LerpAngle(bootYaw,footprintYaw,lockWeight*(1f-swivel)),0f);
            Vector3 anchor=localMarker-target.boot*stud;
            anchor.y=target.ankle.y+(onToe?toe.y:heel.y)-(target.boot*stud).y;
            target.ankle=Vector3.Lerp(target.ankle,anchor,lockWeight);
            target.ankle.y=anchor.y;
            target.contactLock=lockWeight;
            lastTurfLock[i]=lockWeight;
        }
    }

    bool AtDribbleContact(DribblePlan tap,int foot) =>
        tap.valid && tap.foot==foot && Mathf.Abs(tap.Age(matchSampleTime))<.052f;

    void ReleaseTurfContacts(float dt)
    {
        float freedom=(1f-strideFit)*locomotionWeight*Ease(2.6f,4.2f,contactLocal.magnitude)*(1f-Ease(1.36f,2.10f,move));
        bool openPlay=freedom>.025f && !preparing && !SprintTouchActive &&
            tackleWeight<.02f && slideWeight<.02f && tackleLossWeight<.02f;
        for(int i=0;i<2;i++)
        {
            ref var plant=ref plants[i];
            ref var target=ref legGoals[i];
            if(directionalPlants[i].planted || directionalPlants[i].swinging) continue;
            Vector3 heel=target.ankle+target.boot*HeelStud;
            Vector3 toe=target.ankle+target.boot*ForefootStud;
            bool planted=target.contactLock>.84f && target.pressure>.32f;
            float previousTurf=Mathf.Min(plant.lastHeel.y,plant.lastToe.y)-transform.position.y;
            if(!openPlay || planted)
            {
                plant.lifting=false;
            }
            else if(plant.wasLoaded && previousTurf<.028f && target.contactLock<.79f)
            {
                plant.lifting=true;
                plant.releaseAge=0f;
                plant.liftFromToe=plant.lastToe.y<=plant.lastHeel.y+.002f;
                plant.releaseMark=plant.liftFromToe ? plant.lastToe : plant.lastHeel;
            }
            plant.wasLoaded=openPlay && (planted || plant.wasLoaded &&
                target.contactLock>=.79f && previousTurf<.028f);
            if(!plant.lifting) continue;

            plant.releaseAge+=dt;
            float release=Ease(.015f,.126f,plant.releaseAge);
            if(release>=1f)
            {
                plant.lifting=false;
                continue;
            }
            // Carry the last supporting stud into the first part of the swing.
            // Once the boot has lifted, the existing cycle takes over completely.
            Vector3 current=plant.liftFromToe ? toe : heel;
            Vector3 match=transform.InverseTransformPoint(plant.releaseMark)-current;
            match.y=0f;
            float reach=Mathf.Lerp(.13f,.18f,Ease(.50f,1.65f,move));
            target.ankle+=Vector3.ClampMagnitude(match,reach)*freedom*(1f-release);
            float clearance=.052f/scale*Mathf.Sin(Mathf.PI*Ease(0f,.139f,plant.releaseAge));
            target.ankle.y+=Mathf.Clamp(clearance-Mathf.Min(heel.y,toe.y),0f,.057f/scale)*freedom;
        }
    }

    void FitFootprintReach()
    {
        if(legGoals[0].contactLock+legGoals[1].contactLock<=.001f) return;
        const float flexedReach=Femur+Tibia-.012f;
        Vector3 original=hips.localPosition;
        int first=legGoals[0].pressure>legGoals[1].pressure?1:0;
        // Position the pelvis over the weaker contact first, then give the
        // weight-bearing leg priority. The player's pitch position stays set
        // by the match, while the rig makes room for the loaded knee.
        for(int pass=0;pass<2;pass++)
        {
            int i=(first+pass)%2;
            var target=legGoals[i];
            if(target.contactLock<=.001f) continue;
            Vector3 offset=target.ankle-transform.InverseTransformPoint(legs[i].upper.position);
            float distance=offset.magnitude;
            if(distance<=flexedReach) continue;
            // As a walker rolls off an unloaded toe, let the boot finish
            // rising rather than pulling the pelvis back toward that foot.
            float walkRelease=gaitCycleWeight*(1f-Ease(1.55f,2.65f,move))*
                (1f-Ease(.03f,.22f,target.pressure))*Ease(.08f,.28f,-(target.boot*Vector3.forward).y);
            float support=target.contactLock*(1f-.62f*walkRelease);
            // The late swing can still be pivoting around its final stud.
            // That pivot guides the shoe but can no longer carry the hips.
            support*=1f-strideFit*(1f-Ease(0f,.26f,target.pressure));
            Vector3 correction=offset*((1f-flexedReach/distance)*support);
            hips.localPosition+=Vector3.ClampMagnitude(correction,.125f);
        }
        hips.localPosition=original+Vector3.ClampMagnitude(hips.localPosition-original,.125f);

        for(int i=0;i<2;i++)
        {
            ref var target=ref legGoals[i];
            if(target.contactLock<.80f) continue;
            float pitch=Mathf.Asin(-(target.boot*Vector3.forward).y)*Mathf.Rad2Deg;
            Vector3 hip=transform.InverseTransformPoint(legs[i].upper.position);
            Vector3 reach=target.ankle-hip;
            bool trailing=Vector3.Dot(reach,localTravel)<-.20f;
            if(pitch<2f && (pitch<-.2f || !trailing)) continue;
            float excess=reach.magnitude-flexedReach;
            if(excess<=0f) continue;
            // Finish the push by lifting the heel around the same forefoot
            // stud when a sharp redirect uses the rest of the leg's reach.
            float rise=Mathf.Clamp(excess*480f,0f,Mathf.Clamp(48f-pitch,0f,29f));
            Vector3 toe=target.ankle+target.boot*ForefootStud;
            target.boot*=Quaternion.Euler(rise,0f,0f);
            target.ankle=toe-target.boot*ForefootStud;
            if(trailing)
            {
                // Once the heel has rolled as far as it can, let the stud
                // leave vertically instead of dragging it forward at toe-off.
                Vector3 span=target.ankle-hip;
                const float reachLimit=Femur+Tibia-.001f;
                float verticalReach=Mathf.Sqrt(Mathf.Max(0f,reachLimit*reachLimit-span.x*span.x-span.z*span.z));
                target.ankle.y+=Mathf.Clamp(-span.y-verticalReach,0f,.042f);
            }
        }
    }
}
