using UnityEngine;

public sealed partial class FootballerVisual
{
    // Open-play turns use a world-space support foot and one adjustment step.
    // The controller's position and heading still drive the actor.
    struct TurningFoot
    {
        public Vector3 anchor;
        public float direction;
    }

    readonly TurningFoot[] turningFeet = new TurningFoot[2];
    bool hasTurningFeet;
    int turningFoot = -1;
    float turningClock, turningDuration, turningHold, turningWeight;
    TurningFoot turningTakeoff, turningLanding;
    Vector3 turningArc;

    void ApplyTurningSteps(Vector3 velocity, float facing, bool possession, bool reset, float dt)
    {
        // Give ball actions and close defensive footwork their own poses.
        float room = keeper || official || possession || preparing || SprintTouchActive || !ballAvailable
            ? 0f : Ease(3.6f, 6.0f, contactLocal.magnitude);
        // A player can stop immediately after a release. Let the quiet leg
        // catch that stop before the gait foot loses its world-space mark.
        float stopped = !AtlasFootwork && defendingStepRoom<.13f && velocity.sqrMagnitude<.21f*.21f &&
            Mathf.Abs(steeringSpeed)<30f && pivot<.16f && (braking>.06f || hasTurningFeet)
            ? 1f-Ease(.12f,.29f,move) : 0f;
        float afterStrike = Mathf.Lerp(Ease(.56f,.73f,strikeTime),Ease(.46f,.555f,strikeTime),stopped);
        room *= afterStrike * (1f - Ease(.01f, .06f, reception)) * (1f - Ease(.06f, .20f, press));
        if(plannedKick != MatchFeed.ContactKind.None && plannedIn >= 0f)
            room *= Ease(.35f, .52f, plannedIn);

        if(reset || room <= .001f)
        {
            turningFoot = -1;
            hasTurningFeet = false;
            turningClock = turningHold = turningWeight = 0f;
            return;
        }

        float slow = 1f - Ease(.30f, 1.13f, move);
        // Let the same feet carry the last braking step and the pause before a
        // pivot. Waiting for visible rotation loses their marks as gait stops.
        float settling = 1f - Ease(.36f, .84f, move);
        float headingError = Mathf.Abs(Mathf.DeltaAngle(yaw, facing));
        if((pivot > .17f || headingError > 10f) && slow > .02f) turningHold = .44f;
        else turningHold = Mathf.Max(0f, turningHold - dt);
        float keeping = Mathf.Max(settling, Mathf.Max(Ease(.08f, .25f, turningHold), turningFoot >= 0 ? .84f : 0f));
        turningWeight = Mathf.Lerp(turningWeight, keeping, Damp(15f, dt));
        float weight = room * slow * Mathf.Max(settling,Ease(0f, 1f, turningWeight));
        if(weight < .002f)
        {
            turningFoot = -1;
            hasTurningFeet = false;
            return;
        }

        if(!hasTurningFeet)
        {
            hasTurningFeet = true;
            for(int i=0; i<2; i++) turningFeet[i] = ReadTurningFoot(i);
        }

        if(turningFoot >= 0)
        {
            turningClock += dt;
            if(turningClock >= turningDuration)
            {
                turningFeet[turningFoot] = turningLanding;
                turningFoot = -1;
            }
        }

        for(int i=0; i<2; i++)
            if(i != turningFoot) RollTurningFoot(i, dt);

        if(turningFoot < 0 && keeping > .01f && slow > .12f)
        {
            TurningFoot left = TurningDestination(0, velocity, facing);
            TurningFoot right = TurningDestination(1, velocity, facing);
            float urgeLeft = TurningFootError(0, left);
            float urgeRight = TurningFootError(1, right);
            int i = urgeLeft >= urgeRight ? 0 : 1;
            if(Mathf.Max(urgeLeft, urgeRight) > .106f)
            {
                turningFoot = i;
                bool settled = stopped>.40f && !directionalPlants[i].planted &&
                    !directionalPlants[i].swinging && plants[i].hasSoleSample &&
                    Mathf.Min(plants[i].lastHeel.y,plants[i].lastToe.y)<transform.position.y+.045f;
                // The stop blend can still be carrying an earlier footprint.
                // Start lifting from the stud actually shown on the pitch.
                turningTakeoff = settled ? ReadTurningFoot(i) : turningFeet[i];
                turningLanding = i == 0 ? left : right;
                turningArc = SwingClearance(i);
                turningDuration = Mathf.Lerp(.255f, .188f, Ease(.18f, .95f, pivot));
                turningClock = 0f;
            }
        }

        float swing = turningFoot >= 0 ? Mathf.Clamp01(turningClock / turningDuration) : 0f;
        float transfer = 0f;
        if(turningFoot >= 0)
        {
            var destination = TurningDestination(turningFoot, velocity, facing);
            // Track the turn through the first half of the swing, then commit.
            float follow = (1f - Ease(.28f, .68f, swing)) * Damp(16f, dt);
            turningLanding.anchor = Vector3.Lerp(turningLanding.anchor, destination.anchor, follow);
            turningLanding.direction = Mathf.LerpAngle(turningLanding.direction, destination.direction, follow);
            transfer = Ease(0f, .24f, swing) * (1f - Ease(.64f, 1f, swing));
        }
        hips.localPosition -= Vector3.up * (.019f * weight);

        for(int i=0; i<2; i++)
        {
            TurningFoot foot = turningFeet[i];
            float pitch = 0f, lift = 0f;
            if(i == turningFoot)
            {
                float down = Ease(.11f, .93f, swing);
                foot.anchor = Vector3.Lerp(turningTakeoff.anchor, turningLanding.anchor, down);
                foot.anchor += turningArc * Mathf.Sin(Mathf.PI * down);
                foot.direction = Mathf.LerpAngle(turningTakeoff.direction, turningLanding.direction, Ease(.08f, .92f, swing));
                float distance = (turningLanding.anchor - turningTakeoff.anchor).magnitude;
                float liftArc = Mathf.Sin(Mathf.PI * Mathf.Pow(swing,.82f));
                lift = Mathf.Lerp(.048f, .083f, Ease(.07f, .37f, distance)) *
                    liftArc;
                pitch = 11f * Mathf.Sin(Mathf.PI * 2f * swing);
            }
            Vector3 ankle = transform.InverseTransformPoint(foot.anchor);
            ankle.y = -AthleteAppearance.BootBottom(pitch) + lift;
            ref var target = ref legGoals[i];
            target.ankle = Vector3.Lerp(target.ankle, ankle, weight);
            if(i != turningFoot)
            {
                float nearFloor = Ease(.22f, .76f, weight);
                target.ankle.y = Mathf.Lerp(target.ankle.y, Mathf.Min(ankle.y, target.ankle.y), nearFloor);
            }
            Vector3 forward = target.boot * Vector3.forward;
            float gaitPitch = Mathf.Atan2(-forward.y, Mathf.Sqrt(forward.x*forward.x + forward.z*forward.z)) * Mathf.Rad2Deg;
            float gaitYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            float blendedPitch = Mathf.Lerp(gaitPitch, pitch, weight);
            float blendedYaw = Mathf.LerpAngle(gaitYaw, Mathf.DeltaAngle(yaw, foot.direction), weight);
            target.boot = Quaternion.Euler(blendedPitch, blendedYaw, 0f);
            float soleFloor = -AthleteAppearance.BootBottom(blendedPitch) - .0018f / scale;
            target.ankle.y = Mathf.Max(target.ankle.y, soleFloor);
            target.floorY = Mathf.Lerp(target.floorY,soleFloor,weight);
            float grounded = i != turningFoot ? 1f : 1f-transfer;
            target.supportWeight = Mathf.Lerp(target.supportWeight,grounded*.76f,weight);
            target.pressure = Mathf.Lerp(target.pressure,grounded*(.45f+.55f*transfer),weight);
            float contactWindow = i!=turningFoot ? 1f :
                Mathf.Max(1f-Ease(.20f,.34f,swing),Ease(.70f,.86f,swing));
            target.groundContact = Mathf.Lerp(target.groundContact,contactWindow,Ease(.12f,.55f,weight));
            target.pivotStep = weight;
        }
    }

    TurningFoot ReadTurningFoot(int i)
    {
        var plant = plants[i];
        Vector3 direction = plant.hasSoleSample ? plant.lastToe-plant.lastHeel :
            transform.TransformDirection(legGoals[i].boot * Vector3.forward);
        direction.y = 0f;
        direction.Normalize();
        bool forefoot = plant.lastToe.y < plant.lastHeel.y;
        Vector3 ground = plant.hasSoleSample ?
            (forefoot ? plant.lastToe : plant.lastHeel)-direction*((forefoot?ForefootStud.z:HeelStud.z)*scale) :
            transform.TransformPoint(legGoals[i].ankle);
        ground.y = transform.position.y;
        return new TurningFoot {
            anchor = ground,
            direction = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg
        };
    }

    Vector3 SwingClearance(int i)
    {
        Vector3 span = turningLanding.anchor - turningTakeoff.anchor;
        if(span.sqrMagnitude < .0004f) return Vector3.zero;
        Vector3 center = turningFeet[1-i].anchor - turningTakeoff.anchor;
        float nearest = Mathf.Clamp01(Vector3.Dot(center, span) / span.sqrMagnitude);
        float arc = Mathf.Sin(Mathf.PI * nearest);
        if(arc < .12f) return Vector3.zero;
        Vector3 outside = Vector3.Cross(Vector3.up, span).normalized;
        if(Vector3.Dot(outside, center) > 0f) outside = -outside;
        float gap = (span * nearest - center).magnitude;
        return outside * Mathf.Clamp((.15f*scale - gap) / arc, 0f, .19f);
    }

    void RollTurningFoot(int i, float dt)
    {
        ref var foot = ref turningFeet[i];
        float torsion = Mathf.DeltaAngle(foot.direction, yaw + (i*2-1)*5f);
        float excess = Mathf.Max(0f, Mathf.Abs(torsion) - 31f);
        if(excess <= .001f) return;
        float direction = foot.direction + Mathf.Sign(torsion) * excess * Damp(25f, dt);
        var before = Quaternion.Euler(0f, foot.direction, 0f);
        var after = Quaternion.Euler(0f, direction, 0f);
        // Roll around the stud that leaves the two boots room to pass.
        var onToe = foot.anchor + (before * ForefootStud - after * ForefootStud) * scale;
        Vector3 span = foot.anchor - turningFeet[1-i].anchor;
        if(span.sqrMagnitude < .055f && Vector3.Dot(onToe-foot.anchor, span) < 0f)
            foot.anchor += (before * HeelStud - after * HeelStud) * scale;
        else
            foot.anchor = onToe;
        foot.direction = direction;
    }

    TurningFoot TurningDestination(int i, Vector3 velocity, float facing)
    {
        float side = i * 2 - 1;
        float lead = Mathf.Clamp(Mathf.DeltaAngle(yaw, facing), -26f, 26f);
        Quaternion orientation = Quaternion.Euler(0f, yaw + lead, 0f);
        Vector3 root = transform.position + velocity * .15f;
        Vector3 offset = orientation * new Vector3(side * .140f, 0f, side * .033f) * scale;
        Vector3 anchor = root + offset;
        Vector3 other = turningFeet[1-i].anchor;
        Vector3 separation = anchor - other;
        float minimum = .155f * scale;
        if(separation.sqrMagnitude < minimum*minimum)
        {
            Vector3 outward = orientation * (Vector3.right * side);
            anchor = other + (separation + outward * minimum).normalized * minimum;
        }
        return new TurningFoot { anchor = anchor, direction = yaw + lead + side * 6f };
    }

    float TurningFootError(int i, TurningFoot target)
    {
        var foot = turningFeet[i];
        return (foot.anchor - target.anchor).magnitude +
            .0023f * Mathf.Abs(Mathf.DeltaAngle(foot.direction, target.direction));
    }
}
