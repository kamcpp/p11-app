using UnityEngine;

/// <summary>Pairs near-ball shoulder challenges against both posed silhouettes.</summary>
public sealed partial class FootballerVisual
{
    const float ShoulderContestRange = .96f;
    int shoulderPartner, braceOpponent, shoulderTuckSide, shoulderTargetSide;
    float shoulderAvailability, shoulderBrace, shoulderTuck;
    Vector3 shoulderLean, shoulderTarget;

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
            shoulderLean = Vector3.zero;
            shoulderTuck = 0f;
        }
        else
        {
            if (shoulderTuck < .015f) shoulderTuckSide = shoulderTargetSide;
            float nextTuck = shoulderTuckSide == shoulderTargetSide ? shoulderBrace : 0f;
            shoulderTuck = Mathf.Lerp(shoulderTuck, nextTuck, Damp(23f, dt));
            shoulderLean = Vector3.Lerp(shoulderLean, shoulderTarget, Damp(25f, dt));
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
