using UnityEngine;

public sealed partial class FootballerVisual
{
    MatchFeed.TouchPreview tacklePreview;
    int tackleTick = -1, tackleFoot;
    Vector3 tacklePoint, tackleRoot, tackleRun, tacklePlant, tackleLane, tackleOutside;
    float tackleAge, tackleWeight, tackleReach, tackleSeenAt, tacklePlantYaw;
    float tackleBrace, tackleCounterturn, tackleOpponentSide;
    float tackleRecovery, tackleAdvance;
    LegGoal tackleRecoveringFoot;
    bool tackleRecoveryReady;

    void PrepareStandingTackle(bool reset)
    {
        tackleWeight = tackleBrace = tackleCounterturn = tackleRecovery = 0f;
        if (reset) tackleTick = -1;
        if (keeper || official || !ballAvailable) return;

        bool preview = tacklePreview.AtTime(matchSampleTime);
        bool hit = cue == MatchFeed.ContactKind.StandingTackle && cueAge >= 0 && cueAge < .12f;
        if (preview || hit)
        {
            int tick = preview ? tacklePreview.tick : Mathf.RoundToInt((matchSampleTime-cueAge)*30f);
            if (tick != tackleTick)
            {
                tackleTick = tick;
                tackleRecoveryReady = false;
                // Keep the event tick as the identity of the challenge so
                // the later confirmed hit cannot restart the same poke.
                tackleAdvance = preview ? tacklePreview.tackleAdvance : 0f;
                tackleSeenAt = matchSampleTime-tick/30f+tackleAdvance;
                tacklePoint = preview ? tacklePreview.point : contactPoint;
                tackleRoot = preview ? tacklePreview.playerPosition : transform.position;
                tackleRun = preview ? tacklePreview.playerVelocity : Vector3.zero;
                Vector3 direction = tacklePoint-tackleRoot;
                direction.y = 0;
                tackleReach = direction.magnitude/scale;
                Vector3 local = transform.InverseTransformDirection(direction);
                // Near the center, continue the foot already making the short
                // step. To either side, crossing the standing leg is avoided.
                if (Mathf.Abs(local.x) > .12f)
                    tackleFoot = local.x < 0 ? 0 : 1;
                else
                {
                    Vector3 ballHere = transform.position+direction;
                    float leftGap = (legs[0].end.position-ballHere).sqrMagnitude;
                    float rightGap = (legs[1].end.position-ballHere).sqrMagnitude;
                    tackleFoot = leftGap < rightGap ? 0 : 1;
                }
                // Plant across the approach, even when reaching sideways
                // for the ball. Avoid turning the standing foot with the poke.
                Vector3 run = Vector3.ProjectOnPlane(tackleRun, Vector3.up);
                Vector3 approach = Vector3.RotateTowards(direction.normalized, run.normalized,
                    Ease(1f,4f,run.magnitude)*Mathf.Deg2Rad*65f,0f);
                tackleOutside = new Vector3(approach.z,0,-approach.x)*(1-2*tackleFoot);
                float lunge = Ease(1.09f,1.31f,tackleReach);
                float width = Mathf.Lerp(.25f,.264f,lunge);
                tacklePlant = tackleRoot+(tackleOutside*width+approach*Mathf.Lerp(-.035f,.09f,lunge))*scale;
                tacklePlantYaw = Mathf.Atan2(approach.x,approach.z)*Mathf.Rad2Deg+(1-2*tackleFoot)*15f;
                tackleOpponentSide = Mathf.Clamp(transform.InverseTransformDirection(opponentOffset).x/.50f,-1f,1f);
            }
        }
        if (tackleTick < 0) return;
        tackleAge = matchSampleTime-tackleTick/30f+tackleAdvance;
        if (tackleAge < -MatchFeed.StandingTackleLead || tackleAge > .28f || tacklePoint.y > .44f || tackleReach > 1.32f) return;
        // A quick outlet may already be loading. Clear its last supporting
        // step while allowing the earlier tackle to make its proper touch.
        float room = preparing ? Ease(.056f,.12f,plannedIn) : 1f-Mathf.Max(shotWeight,passWeight);
        tackleLane = transform.InverseTransformDirection(tacklePoint-tackleRoot);
        tackleLane.y = 0;
        tackleLane.Normalize();
        float facing = Ease(-.20f,.08f,tackleLane.z);
        float blendIn = Ease(tackleSeenAt,tackleSeenAt+.056f,tackleAge);
        float active = room*blendIn*facing;
        tackleWeight = active*Ease(-.22f,-.020f,tackleAge)*(1f-Ease(.062f,.21f,tackleAge));
        // The upper body breaks out of running before the boot reaches, then
        // stays balanced until the next step is ready to take the weight.
        tackleBrace = active*Ease(-MatchFeed.StandingTackleLead,-.10f,tackleAge)*(1f-Ease(.076f,.28f,tackleAge));
        tackleCounterturn = tackleBrace*Mathf.Lerp(-1f,.45f,Ease(-.098f,.094f,tackleAge));
        tackleRecovery = active*Ease(.044f,.093f,tackleAge)*(1f-Ease(.185f,.27f,tackleAge));
    }

    Vector3 TackleBodyShift(float baseHeight)
    {
        if(tackleBrace<=0f) return Vector3.zero;
        float stretch=Ease(.44f,1.08f,tackleReach);
        float lunge=Ease(1.09f,1.31f,tackleReach);
        // Sit over the support knee first, then drive through the hip.
        Vector3 outside=transform.InverseTransformDirection(tackleOutside);
        float load=tackleBrace*(1f-Ease(-.092f,.052f,tackleAge));
        float drop=Mathf.Min(.052f+.091f*stretch+.077f*lunge,Mathf.Max(0f,baseHeight-.595f));
        float drive=tackleWeight*(1f-passWeight*Ease(.012f,.167f,tackleAge));
        return outside*(.06f*load+.016f*drive) - Vector3.up*(.028f*load+drop*drive)
            +tackleLane*((.043f+.18f*stretch+.159f*lunge)*drive);
    }

    void PoseTackleArm(int index)
    {
        int side=2*index-1;
        float opponent=Mathf.Lerp(tackleOpponentSide,Mathf.Clamp(Vector3.Dot(transform.right,challengeDirection)*1.6f,-1f,1f),
            Ease(.13f,.61f,challengeDirection.magnitude));
        float near=Mathf.Clamp01(side*opponent);
        float counter=index==tackleFoot ? 0f : 1f;
        float weight=tackleBrace*(.79f+.12f*counter);
        float sweep=Ease(-.07f,.145f,tackleAge);
        // The arm away from the carrier spreads for balance. The near arm
        // stays bent and close to the ribs rather than pushing the carrier.
        Vector3 wrist=hips.localPosition+new Vector3(
            side*(.32f+.11f*counter-.09f*near),
            .115f+.055f*counter+.035f*near,
            Mathf.Lerp(.06f,.20f,counter)+(counter*2f-1f)*Mathf.Lerp(-.13f,.11f,sweep)-.088f*near);
        // Lift the outside hand as the support foot loads, then bring it
        // through a fraction later than the poke.
        float balance=Mathf.Clamp01(-side*opponent)*Ease(-.205f,-.044f,tackleAge)
            *(1f-Ease(.02f,.21f,tackleAge));
        wrist+=new Vector3(side*.125f,.19f,-.05f)*balance;
        Vector3 pole=new Vector3(side*.88f,-.58f,-.70f);
        Vector3 palm=new Vector3(-side*.32f,-.54f,.74f).normalized;
        var arm=arms[index];
        Vector3 currentWrist=transform.InverseTransformPoint(arm.end.position);
        Vector3 currentPole=transform.InverseTransformDirection(arm.lower.position-arm.upper.position).normalized;
        Vector3 currentPalm=transform.InverseTransformDirection(-arm.end.up);
        // Interpolate the hand target before solving. Blending two separately
        // posed shoulder and elbow rotations can flip their swing directions.
        ReachWithArm(index,Vector3.Lerp(currentWrist,wrist,weight),
            Vector3.Slerp(currentPole,pole.normalized,weight),Vector3.Slerp(currentPalm,palm,weight),1f);
    }

    void PoseStandingTackle(float dt)
    {
        // Bring the knee under the reaching hip, then poke from the planted
        // leg. The foot returns to its stride after the loose ball moves away.
        ref var foot=ref legGoals[tackleFoot];
        if (!tackleRecoveryReady)
        {
            tackleRecoveringFoot=foot;
            tackleRecoveryReady=true;
        }
        else
        {
            // The free stride can cross a heel-lift boundary while the foot
            // is still extending. Take the next step from a continuous goal.
            tackleRecoveringFoot.ankle=Vector3.MoveTowards(tackleRecoveringFoot.ankle,foot.ankle,9.5f*dt);
            tackleRecoveringFoot.boot=Quaternion.RotateTowards(tackleRecoveringFoot.boot,foot.boot,720f*dt);
        }
        foot.ankle=Vector3.Lerp(foot.ankle,tackleRecoveringFoot.ankle,tackleRecovery);
        foot.boot=Quaternion.Slerp(foot.boot,tackleRecoveringFoot.boot,tackleRecovery);
        if (tackleWeight <= 0f) return;
        int support=1-tackleFoot;
        float plant=Ease(-.18f,-.05f,tackleAge)*(1f-Ease(.032f,.145f,tackleAge));
        Vector3 standing=transform.InverseTransformPoint(tacklePlant);
        standing.y=Ankle;
        float reach=1f-Ease(.48f,.75f,new Vector2(standing.x,standing.z).magnitude);
        float supportWeight=Mathf.Min(tackleWeight,plant)*reach;
        // Clear the grass while redirecting the last step. Keep the studs
        // on the same pitch mark during the poke and lift them on release.
        ref var supportGoal=ref legGoals[support];
        float redirect=Ease(.08f,.32f,Vector3.Distance(supportGoal.ankle,standing));
        supportGoal.ankle=Vector3.Lerp(supportGoal.ankle,standing,supportWeight);
        float swing=tackleAge<0f ? plant : supportWeight;
        float arc=4f*swing*(1f-swing);
        supportGoal.ankle.y+=.078f*arc*redirect;
        supportGoal.boot=Quaternion.Slerp(supportGoal.boot,
            Quaternion.Inverse(transform.rotation)*Quaternion.Euler(0,tacklePlantYaw,0),supportWeight);

        float lead=Mathf.Max(0,-tackleAge);
        Vector3 target=transform.InverseTransformPoint(tacklePoint-tackleRun*lead);
        int side=2*tackleFoot-1;
        const float toePitch=1f;
        Vector3 ankle=ReachLeather(target,tackleLane,5f,toePitch,side,out float yaw);
        float wind=1f-Ease(-.105f,0,tackleAge);
        float check=Ease(.004f,.091f,tackleAge);
        ankle+=tackleLane*(-.105f*wind+.045f*check)+Vector3.up*(.040f*wind+.020f*check);
        ankle.y=Mathf.Max(ankle.y,-AthleteAppearance.BootBottom(toePitch)+.001f/scale-BootRock(toePitch));
        // Yield to the incoming pass pose as the tackling foot recoils.
        float poke=tackleWeight*(1f-Ease(.04f,.78f,passWeight)*Ease(.018f,.114f,tackleAge));
        foot.ankle=Vector3.Lerp(foot.ankle,ankle+Vector3.up*BootRock(toePitch),poke);
        foot.boot=Quaternion.Slerp(foot.boot,Quaternion.Euler(toePitch,yaw,0),poke);
        // Clear the actual blended boot as it enters or exits the challenge.
        Vector3 forward=foot.boot*Vector3.forward;
        float angle=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
        float pitch=-Mathf.Atan2(forward.y,new Vector2(forward.x,forward.z).magnitude)*Mathf.Rad2Deg;
        if(!AtlasFootwork && preparing && hasKickPlant && tackleFoot==supportFoot && tackleAge>0f)
        {
            // Use the time from the tackle to the plant to carry the same boot above the turf.
            float step=plannedIn+tackleAge+Mathf.Max(-.029f,kickPlantLanding);
            if(step>=.066f)
            {
                float progress=Mathf.Clamp01(tackleAge/step);
                float travel=4f*progress*(1f-progress);
                float floor=-AthleteAppearance.BootBottom(pitch)+.001f/scale;
                foot.ankle.y=Mathf.Max(foot.ankle.y,floor+.084f*travel*travel);
            }
        }
        Vector3 rock=Vector3.up*BootRock(pitch);
        foot.ankle=KeepKickBootClear(tackleFoot,foot.ankle-rock,angle,pitch)+rock;
    }
}
