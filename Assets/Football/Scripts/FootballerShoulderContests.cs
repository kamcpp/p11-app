using UnityEngine;

/// <summary>Pairs near-ball shoulder challenges against both posed silhouettes.</summary>
public sealed partial class FootballerVisual
{
    const float ShoulderContestRange = .96f;
    int shoulderPartner, braceOpponent, shoulderTuckSide, shoulderTargetSide;
    float shoulderAvailability, shoulderBrace, shoulderTuck;
    Vector3 shoulderLean, shoulderTarget, shoulderLeanVelocity;
    Vector3 closingPressure, challengeDirection, challengeLoad;
    float challengeBlend, upperBodyFollow;
    readonly (Vector3 wrist, Vector3 elbow, Vector3 fingers)[] challengeArms =
        new (Vector3, Vector3, Vector3)[2];

    void ReadChallenge(bool reset, float dt)
    {
        if (reset || !ballAvailable || keeper || official || AtlasFootwork || ReactingToFoul ||
            slideWeight > .001f || ApplyingCushion || headerIn > 0f || cue == MatchFeed.ContactKind.Header ||
            cue == MatchFeed.ContactKind.ThrowSetup || cue == MatchFeed.ContactKind.ThrowIn)
        {
            challengeDirection = challengeLoad = Vector3.zero;
            challengeBlend = upperBodyFollow = 0f;
            return;
        }

        float rate = closingPressure.sqrMagnitude > challengeDirection.sqrMagnitude ? 16f : 8f;
        challengeDirection = Vector3.Lerp(challengeDirection, closingPressure, Damp(rate, dt));
        float pressure = Mathf.Max(challengeDirection.magnitude, Mathf.Max(press, shield));
        float contact = Ease(0f, .075f, Mathf.Max(tackleBrace, tackleLossWeight));
        float target = Mathf.Max(contact, Ease(.04f, .61f, pressure));
        // Keep the arm moving through a change of possession. Release the
        // follow gradually when the tackler plays a first-time pass.
        float release = Ease(.05f, .96f, Mathf.Max(passWeight, shotWeight));
        target *= 1f - release * (1f - contact);
        challengeBlend = Mathf.Max(target, challengeBlend * (1f - Damp(12f, dt)));
        if (challengeBlend < .001f) { challengeBlend = 0f; challengeLoad = Vector3.zero; }
        // Give the upper body a longer release than the hips. A pass or
        // shot can still take over the arms on the original contact clock.
        upperBodyFollow = Mathf.Max(challengeBlend, upperBodyFollow * (1f - Damp(5f + release * 10f, dt)));
        if (upperBodyFollow < .001f) { upperBodyFollow = 0f; return; }
        for (int i = 0; i < 2; i++) challengeArms[i] = CurrentArmPose(i);
    }

    void BraceForChallenge(float dt)
    {
        if (challengeBlend <= 0f) return;
        Vector3 rival = transform.InverseTransformDirection(challengeDirection);
        float load = challengeBlend * (1f - Mathf.Max(tackleLossWeight, tackleBrace));
        // Sink into the leg carrying the load. The tackle, loss and pass
        // poses take over the weight shift as they engage.
        float weight = load * Mathf.Min(1f, 1.5f * rival.magnitude)
            * (1f - Mathf.Max(passWeight, shotWeight)) * (1f - cushionWeight);
        float support = Mathf.Clamp(legGoals[1].supportWeight - legGoals[0].supportWeight, -1f, 1f);
        float side = .043f * support - .037f * rival.x;
        Vector3 shift = new Vector3(side, -.049f, .022f * rival.z) * weight;
        challengeLoad = Vector3.Lerp(challengeLoad, shift, Damp(14f, dt));
        hips.localPosition += challengeLoad;
        float roll = Mathf.Clamp(challengeLoad.x * 56f, -4f, 4f);
        hips.localRotation *= Quaternion.Euler(0f, rival.x * 6f * weight, -roll);
        // Present the near shoulder while keeping the head on the ball.
        // Let the tackle or loss pose take over as soon as the boot engages.
        Quaternion gaze = head.rotation;
        chest.localRotation *= Quaternion.Euler(6f * Mathf.Max(0f, rival.z) * load,
            -15f * rival.x * load, -8f * rival.x * load + roll * .5f);
        head.rotation = gaze;
    }

    Vector3 RelaxedReach(Vector3 shoulder, Vector3 wrist, float weight)
    {
        // Leave a little slack before the two-bone solve straightens the
        // elbow. A 94% reach retains about 40 degrees of flexion.
        float length = (upperArmLength + forearmLength) * Mathf.Lerp(1f, .94f, weight);
        return shoulder + Vector3.ClampMagnitude(wrist - shoulder, length);
    }

    void FollowChallengeArm(int i, float dt)
    {
        if (upperBodyFollow <= 0f || dt <= 0f) return;
        var old = challengeArms[i];
        var pose = CurrentArmPose(i);
        float side = i * 2 - 1;
        float near = Mathf.Max(0f, side * Vector3.Dot(transform.right, challengeDirection));
        // Bend the arm facing the opponent before the sleeves meet. The
        // opposite hand stays free to catch the player's weight.
        float guard = near * (1f - Mathf.Max(tackleBrace, tackleLossWeight)) * challengeBlend;
        var ribs = transform.InverseTransformPoint(chest.TransformPoint(new Vector3(side * .255f, .16f, .20f)));
        var wrist = Vector3.Lerp(pose.wrist, ribs, .50f * guard);
        var follow = Vector3.MoveTowards(old.wrist, Vector3.Lerp(old.wrist, wrist, Damp(17f, dt)), 3.2f * dt);
        wrist = Vector3.Lerp(wrist, follow, upperBodyFollow);
        var shoulder = transform.InverseTransformPoint(arms[i].upper.position);
        var elbow = Vector3.Slerp(pose.elbow, old.elbow, upperBodyFollow * (1f - Damp(20f, dt)));
        var hand = Vector3.Slerp(pose.fingers, old.fingers, upperBodyFollow * (1f - Damp(14f, dt)));
        ReachWithArm(i, RelaxedReach(shoulder, wrist, upperBodyFollow), elbow, hand,
            Ease(0f, .3f, upperBodyFollow), keepTwist:true);
    }

    public static void ResolveShoulderContests(MatchFeed.Frame match, FootballerVisual[] players, float dt, bool reset)
    {
        for (int i = 0; i < players.Length; i++)
        {
            var body = players[i];
            body.shoulderNextTouchIn = match.players[i].nextTouchIn;
            body.shoulderPartner = body.braceOpponent = -1;
            body.ShoulderImpactStrength = 0f;
            body.shoulderBrace = 0f;
            body.shoulderTarget = Vector3.zero;
            body.shoulderAvailability = (match.ball - match.players[i].position).sqrMagnitude < 2.15f * 2.15f &&
                match.ball.y < .75f ? body.CanBraceShoulder() : 0f;
        }
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i].shoulderAvailability <= 0f) continue;
            float nearest = ShoulderContestRange * ShoulderContestRange;
            float nearestArm = 1.10f * 1.10f;
            for (int j = 0; j < players.Length; j++)
            {
                if (match.players[i].team == match.players[j].team || players[j].keeper) continue;
                float distance = (match.players[i].position - match.players[j].position).sqrMagnitude;
                if (distance < nearestArm)
                {
                    nearestArm = distance;
                    players[i].braceOpponent = j;
                }
                if (distance >= nearest || players[j].shoulderAvailability <= 0f) continue;
                nearest = distance;
                players[i].shoulderPartner = j;
            }
        }
        for (int i = 0; i < players.Length; i++)
        {
            int j = players[i].shoulderPartner;
            if (j > i && players[j].shoulderPartner == i)
                PairShoulders(players[i], players[j], match.players[i], match.players[j]);
        }
        foreach (var body in players)
        {
            if (body.braceOpponent >= 0) body.PreventArmCrossing(players[body.braceOpponent]);
            body.ApplyShoulderLean(dt, reset);
        }
        foreach (var body in players)
            if (body.shoulderTuck > .01f) body.BraceNearArm();

        if (!reset && dt > 0f)
        {
            for (int i = 0; i < players.Length; i++)
            {
                var a = players[i];
                int j = a.shoulderPartner;
                if (j <= i || players[j].shoulderPartner != i) continue;
                var p = match.players[i];
                var q = match.players[j];
                ObserveShoulderImpact(a, players[j], q.position - p.position, p.velocity - q.velocity);
            }
        }
        foreach (var body in players) body.ApplyShoulderRecovery(dt, reset);
    }

    float CanBraceShoulder()
    {
        if (ShoulderReservedForRelease()) return 0f;
        float clearOfStroke = Ease(.20f, .37f, strikeTime);
        if (plannedKick != MatchFeed.ContactKind.None && plannedIn >= 0)
            clearOfStroke *= Ease(.20f, .46f, plannedIn);
        return clearOfStroke * (1f - Ease(.13f, .33f, reception));
    }

    static void PairShoulders(FootballerVisual a, FootballerVisual b, MatchFeed.PlayerPose p, MatchFeed.PlayerPose q)
    {
        Vector3 separation = q.position - p.position;
        separation.y = 0f;
        float span = separation.magnitude;
        if (span < .02f) return;
        Vector3 normal = separation / span;
        float sideA = Vector3.Dot(a.chest.right, normal);
        float sideB = Vector3.Dot(b.chest.right, -normal);
        float facingSide = Mathf.Min(Mathf.Abs(sideA), Mathf.Abs(sideB));
        float alignment = Ease(.36f, .69f, facingSide);
        Vector3 nearA = a.arms[sideA < 0f ? 0 : 1].upper.position;
        Vector3 nearB = b.arms[sideB < 0f ? 0 : 1].upper.position;
        Vector3 delta = nearB - nearA;
        float shoulderSpan = Vector3.Dot(delta, normal);
        float mismatch = (delta - normal * shoulderSpan).magnitude;
        float readiness = alignment * (1f - Ease(.10f, .29f, mismatch)) *
            Mathf.Min(a.shoulderAvailability, b.shoulderAvailability);
        float closingSpeed = Vector3.Dot(p.velocity - q.velocity, normal);
        float projectedSpan = span - Mathf.Clamp(closingSpeed, 0f, 2f) * .07f;
        float closeness = 1f - Ease(.65f, .92f, projectedSpan);
        if (readiness * closeness < .001f) return;

        // Each player covers half the remaining shoulder clearance. Rotation is
        // applied around the planted pelvis, so the silhouette accepts contact
        // while both simulation centers and boot marks stay where they were.
        float sleeves = .067f * (a.scale + b.scale);
        float reach = Mathf.Atan2(shoulderSpan - sleeves, .42f * (a.scale + b.scale)) * Mathf.Rad2Deg;
        float unweight = Ease(.30f, 1.75f, -closingSpeed);
        float release = Mathf.Lerp(1f, .30f, unweight);
        float lean = Mathf.Clamp(reach, -7f, 14f) * readiness * closeness * release;
        float brace = readiness * closeness;
        a.shoulderTarget = a.TargetShoulderTurn(normal, sideA, lean, brace);
        b.shoulderTarget = b.TargetShoulderTurn(-normal, sideB, lean, brace);
        a.shoulderBrace = b.shoulderBrace = brace;
        a.shoulderTargetSide = sideA < 0f ? 0 : 1;
        b.shoulderTargetSide = sideB < 0f ? 0 : 1;
    }

    Vector3 TargetShoulderTurn(Vector3 normal, float side, float lean, float brace)
    {
        Vector3 shoulder = chest.right * Mathf.Sign(side);
        float swivel = Mathf.Atan2(shoulder.z * normal.x - shoulder.x * normal.z,
            Vector3.Dot(shoulder, normal)) * Mathf.Rad2Deg;
        float turn = Mathf.Clamp(swivel * .46f, -8f, 8f) * brace;
        return new Vector3(normal.z * lean, turn, -normal.x * lean);
    }

    bool ShoulderReservedForRelease() => keeper || official || ReactingToFoul || preparing || shotWeight > .001f || slideWeight > .001f ||
        cue == MatchFeed.ContactKind.ThrowSetup || cue == MatchFeed.ContactKind.ThrowIn ||
        cue == MatchFeed.ContactKind.HandHold || cue == MatchFeed.ContactKind.HandRelease ||
        (IsFootPass(cue) && strikeTime < .28f);

    void PreventArmCrossing(FootballerVisual opponent)
    {
        Vector3 separation = opponent.transform.position - transform.position;
        int side = Vector3.Dot(chest.right, separation) < 0f ? 0 : 1;
        var arm = arms[side];
        Vector3 palm = arm.end.TransformPoint(new Vector3(0f, -.075f, 0f));
        float clearance = 1.4f;
        for (int k = 1; k <= 4; k++)
        {
            Vector3 near = opponent.chest.InverseTransformPoint(Vector3.Lerp(arm.lower.position, palm, k * .25f));
            near.y -= .28f;
            near = Vector3.Scale(near, new Vector3(1f / .228f, 1f / .227f, 1f / .162f));
            clearance = Mathf.Min(clearance, near.magnitude);
        }
        float tuck = (1f - Ease(.74f, 1.36f, clearance)) * shoulderAvailability;
        if (tuck <= shoulderBrace) return;
        shoulderBrace = tuck;
        shoulderTargetSide = side;
    }

    void ApplyShoulderLean(float dt, bool reset)
    {
        if (reset || ShoulderReservedForRelease())
        {
            shoulderLean = shoulderLeanVelocity = Vector3.zero;
            shoulderTuck = 0f;
        }
        else
        {
            if (shoulderTuck < .015f) shoulderTuckSide = shoulderTargetSide;
            float nextTuck = shoulderTuckSide == shoulderTargetSide ? shoulderBrace : 0f;
            shoulderTuck = Mathf.Lerp(shoulderTuck, nextTuck, Damp(nextTuck > shoulderTuck ? 22f : 14f, dt));
            // Contact may last only one sample. Carry angular velocity
            // through separation so the shoulders release over the next step.
            shoulderLean = Vector3.SmoothDamp(shoulderLean, shoulderTarget, ref shoulderLeanVelocity,
                .077f, 180f, dt);
        }
        float angle = shoulderLean.magnitude;
        if (angle > .02f) chest.rotation = Quaternion.AngleAxis(angle, shoulderLean / angle) * chest.rotation;
    }

    void BraceNearArm()
    {
        int nearArm = shoulderTuckSide;
        float side = nearArm * 2 - 1;
        var arm = arms[nearArm];
        Vector3 ribs = chest.TransformPoint(new Vector3(side * .242f, .178f, .182f));
        Vector3 wrist = transform.InverseTransformPoint(ribs);
        Vector3 elbow = transform.InverseTransformDirection(chest.rotation * new Vector3(side * .15f, -.75f, -.64f));
        Vector3 palm = transform.InverseTransformDirection(arm.end.rotation * Vector3.down);
        ReachWithArm(nearArm, wrist, elbow, palm, .62f * shoulderTuck);
        KeepHandClear(nearArm);
    }
}
