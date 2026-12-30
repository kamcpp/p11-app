using UnityEngine;

public sealed partial class FootballerVisual
{
    const float ShoulderRecoverySeconds = .45f;
    const float ShoulderArmSeconds = .56f;
    float shoulderRecoveryAge = ShoulderArmSeconds;
    float shoulderRecoveryCooldown;
    float shoulderRecoveryStrength, shoulderRecoveryTwist;
    int shoulderFreeArm;
    Vector3 shoulderRecoveryAway;
    Vector3 shoulderLoadCenter;
    enum RecoveryStep { Waiting, Swing, Stance, Leaving, Done }
    RecoveryStep shoulderStepPhase = RecoveryStep.Done;
    int shoulderStepFoot = -1;
    float shoulderStepAge, shoulderStepStart, shoulderStepWidth, shoulderStepOffset, shoulderStepLandingAge;
    Vector3 shoulderStepDirection;
    float shoulderNextTouchIn, shoulderTouchFadeTime, shoulderTouchFadeStart;
    internal float ShoulderImpactStrength { get; private set; }
    internal Vector3 ShoulderImpactPoint { get; private set; }
    struct RecoveryLeg
    {
        public Vector3 hip, knee, ankle;
        public Quaternion boot;
    }

    static void ObserveShoulderImpact(FootballerVisual a, FootballerVisual b, Vector3 separation, Vector3 relativeVelocity)
    {
        if (a.shoulderRecoveryCooldown > 0f || b.shoulderRecoveryCooldown > 0f ||
            a.shoulderBrace < .10f || b.shoulderBrace < .10f ||
            a.ProtectRecoveryContact() || b.ProtectRecoveryContact())
            return;
        separation.y = 0f;
        Vector3 normal = separation.normalized;
        float closing = Vector3.Dot(relativeVelocity, normal);
        if (closing < .33f) return;
        float sideA = Vector3.Dot(a.chest.right, normal);
        float sideB = Vector3.Dot(b.chest.right, -normal);
        if (Mathf.Min(Mathf.Abs(sideA), Mathf.Abs(sideB)) < .39f) return;

        Vector3 shoulderA = a.arms[sideA < 0f ? 0 : 1].upper.position;
        Vector3 shoulderB = b.arms[sideB < 0f ? 0 : 1].upper.position;
        Vector3 shoulders = shoulderB - shoulderA;
        float along = Vector3.Dot(shoulders, normal);
        float mismatch = (shoulders - normal * along).magnitude;
        float limit = (a.scale + b.scale) * .112f;
        if (along > limit || mismatch > .165f) return;

        // Apply the impulse to the pose while the controller keeps both trajectories.
        float magnitude = Mathf.Lerp(.55f, 1f, Ease(.33f, 1.65f, closing));
        a.ShoulderImpactStrength = magnitude;
        a.ShoulderImpactPoint = (shoulderA + shoulderB) * .5f;
        Vector3 shear = relativeVelocity - normal * closing;
        Vector3 drag = Vector3.ClampMagnitude(shear * .16f, .48f);
        a.StartShoulderRecovery(-normal, -drag, shoulderA, magnitude);
        b.StartShoulderRecovery(normal, drag, shoulderB, magnitude);
    }

    bool ProtectRecoveryContact() => ShoulderReservedForRelease() ||
        (plannedKick != MatchFeed.ContactKind.None && plannedIn >= 0f && plannedIn < .24f);

    void StartShoulderRecovery(Vector3 away, Vector3 drag, Vector3 shoulder, float strength)
    {
        shoulderRecoveryAway = away;
        // Keep the outside arm on the same side of the impact even if the
        // player turns through the contact normal during the next stride.
        shoulderFreeArm = Vector3.Dot(chest.right, away) < 0f ? 0 : 1;
        shoulderRecoveryStrength = strength;
        Vector3 lever = shoulder - hips.position;
        shoulderRecoveryTwist = Mathf.Clamp(Vector3.Cross(lever, away + drag).y / (.20f * scale), -1f, 1f);
        shoulderRecoveryAge = 0f;
        shoulderRecoveryCooldown = .67f;
        shoulderLoadCenter = Vector3.zero;
        // If a second hit arrives before toe-off, let the current step finish.
        if (shoulderStepFoot >= 0 && shoulderStepPhase != RecoveryStep.Waiting) return;
        ResetShoulderStep();
        float side = Vector3.Dot(transform.right, away);
        if (strength < .58f || move < .70f || Mathf.Abs(side) < .41f) return;
        shoulderStepPhase = RecoveryStep.Waiting;
        shoulderStepFoot = side < 0f ? 0 : 1;
        shoulderStepDirection = Vector3.Lerp(transform.right * Mathf.Sign(side), away, .30f).normalized;
    }

    void ResetShoulderStep()
    {
        shoulderStepPhase = RecoveryStep.Done;
        shoulderStepFoot = -1;
        shoulderStepAge = shoulderStepOffset = shoulderStepLandingAge = 0f;
        shoulderTouchFadeTime = shoulderTouchFadeStart = 0f;
    }

    bool ProtectRecoveryStep() => ProtectRecoveryContact() || SprintTouchActive || passWeight > .001f;

    float RecoveryStepRoom(int foot)
    {
        float room = 1f - Ease(.02f, .24f, carry);
        if (sprintPreview.remaining > 0f) room *= Ease(.13f, .32f, sprintPreview.remaining);
        if (plannedKick != MatchFeed.ContactKind.None && plannedIn >= 0f)
            room *= Ease(.24f, .46f, plannedIn);
        if (reception > .03f && (foot == approachFoot || foot == cushionSupport))
        {
            float offBall = Ease(.55f, .95f, contactLocal.magnitude);
            float receivingWeight = Ease(.21f, .64f, reception) * (1f - offBall);
            room *= 1f - receivingWeight;
        }
        return room * (1f - cushionWeight);
    }

    float TouchStepRoom()
    {
        // Once a touch is announced, keep yielding even if a packet skips the cue.
        if (shoulderTouchFadeStart > 0f)
            shoulderTouchFadeTime = Mathf.Max(0f, shoulderTouchFadeTime - sprintStepSeconds);
        if (shoulderNextTouchIn > .001f)
        {
            float remaining = Mathf.Max(0f, shoulderNextTouchIn - sprintStepSeconds);
            if (shoulderTouchFadeStart == 0f)
            {
                shoulderTouchFadeStart = Mathf.Min(.51f, shoulderNextTouchIn);
                shoulderTouchFadeTime = remaining;
            }
            else shoulderTouchFadeTime = Mathf.Min(shoulderTouchFadeTime, remaining);
        }
        if (shoulderTouchFadeStart == 0f) return 1f;
        return Ease(Mathf.Max(.035f, shoulderTouchFadeStart - .27f), shoulderTouchFadeStart, shoulderTouchFadeTime);
    }

    void ShapeShoulderStep(int foot, float stride, float stance, ref Vector3 goal)
    {
        if (foot != shoulderStepFoot) return;
        if (ProtectRecoveryStep())
        {
            ResetShoulderStep();
            return;
        }
        shoulderStepAge += sprintStepSeconds;
        if (shoulderStepAge >= 1.26f)
        {
            ResetShoulderStep();
            return;
        }
        bool planted = plants[foot].planted;
        float room = RecoveryStepRoom(foot);
        float touchRoom = TouchStepRoom();
        if (shoulderStepPhase == RecoveryStep.Waiting)
        {
            if (shoulderRecoveryAge > .19f)
            {
                ResetShoulderStep();
                return;
            }
            // A short approach to a loose ball owns the next step even when
            // there is no confirmed touch within the live feed's lookahead.
            bool readingArrival = reception > .12f || (approachFoot >= 0 && approachIn < .20f);
            bool approachingBall = readingArrival && contactLocal.sqrMagnitude < 1.24f * 1.24f;
            if (shoulderRecoveryAge < .028f || planted || approachingBall || goal.y < Ankle + .025f ||
                touchRoom * room < .72f || stride < Mathf.Max(.59f, stance + .07f) || stride > .85f)
                return;
            shoulderStepStart = stride;
            // With less swing remaining, redirect the boot through a shorter arc.
            shoulderStepWidth = Mathf.Min(Mathf.Lerp(.100f, .155f, shoulderRecoveryStrength), (1f - stride) * .68f);
            shoulderStepPhase = RecoveryStep.Swing;
        }

        float progress = 0f;
        if (shoulderStepPhase == RecoveryStep.Swing)
        {
            // The outside boot follows its existing swing into a wider landing.
            // A fixed pitch direction keeps the correction from turning with the torso.
            progress = planted ? 1f : Ease(shoulderStepStart, .97f, stride);
            if (planted) shoulderStepPhase = RecoveryStep.Stance;
        }
        if (shoulderStepPhase == RecoveryStep.Stance)
        {
            progress = 1f;
            if (!planted) shoulderStepPhase = RecoveryStep.Leaving;
        }
        if (shoulderStepPhase == RecoveryStep.Leaving)
        {
            progress = 1f - Ease(stance, Mathf.Lerp(stance, 1f, .61f), stride);
            if (planted || progress <= .001f)
            {
                ResetShoulderStep();
                return;
            }
        }

        Vector3 local = transform.InverseTransformDirection(shoulderStepDirection);
        float directionWeight = Ease(.69f, .96f, (foot * 2 - 1) * local.x);
        float settle = 1f - Ease(1f, 1.26f, shoulderStepAge);
        // Yield the wider stance as a turn brings the opposite foot forward.
        float turningRoom = shoulderStepPhase == RecoveryStep.Swing ? 1f :
            1f - Ease(.16f, .38f, pivot) * Ease(.30f, .47f, stride);
        shoulderStepOffset = shoulderStepWidth * progress * touchRoom * room * directionWeight * settle * turningRoom;
        goal += local * shoulderStepOffset;
    }

    static float Recoil(float age, float peak)
    {
        // Start the load slowly so an extended knee can soften before it
        // carries the sideways impulse. Release the weight before the next stride.
        float t = age / peak;
        return t * t * t * Mathf.Exp(3f - 3f * t) *
            (1f - Ease(.31f, ShoulderRecoverySeconds, age));
    }

    void ApplyShoulderRecovery(float dt, bool reset)
    {
        if (reset || ReactingToFoul || slideWeight > .001f)
        {
            shoulderRecoveryAge = ShoulderArmSeconds;
            shoulderRecoveryCooldown = 0f;
            ResetShoulderStep();
            return;
        }
        shoulderRecoveryCooldown = Mathf.Max(0f, shoulderRecoveryCooldown - dt);
        if (ProtectRecoveryContact()) shoulderRecoveryAge = ShoulderArmSeconds;
        float age = shoulderRecoveryAge;
        shoulderRecoveryAge = Mathf.Min(ShoulderArmSeconds, age + dt);
        Vector3 stepShift = GroundShoulderStep(dt);
        bool loadingStep = stepShift.sqrMagnitude > .0000001f;
        if ((age <= .0001f || age >= ShoulderArmSeconds) && !loadingStep) return;
        float weight = shoulderRecoveryStrength * (1f - Ease(.17f, .49f, reception));
        if (plannedKick != MatchFeed.ContactKind.None && plannedIn >= 0f)
            weight *= Ease(.24f, .40f, plannedIn);
        if (weight <= .001f && !loadingStep) return;
        if (age < ShoulderRecoverySeconds || loadingStep)
            AbsorbShoulderImpact(dt, age, weight, stepShift);
        if (age < ShoulderArmSeconds) SettleShoulderArms(age, weight);
    }

    void AbsorbShoulderImpact(float dt, float age, float weight, Vector3 stepShift)
    {
        float load = weight * Recoil(age, .102f);
        float catchWeight = weight * Recoil(age, .132f);
        Vector3 localAway = transform.InverseTransformDirection(shoulderRecoveryAway);
        // A tackling player is already low over the plant. Let the planted
        // knee absorb part of the impulse before the upper body rolls away.
        Vector3 shift = localAway * ((.108f - .046f * tackleBrace) * catchWeight) +
            Vector3.down * ((.075f - .031f * tackleBrace) * load) + stepShift;

        // Store the solved ankles and their pitch before moving the pelvis.
        // Limit the translation against both leg lengths before solving the
        // knees back to those inputs. This carries weight over existing steps.
        var left = RecordRecoveryLeg(0);
        var right = RecordRecoveryLeg(1);
        Vector3 settle = RecoverySupport(left, right, dt);
        shift += settle * (weight * Recoil(Mathf.Max(0f, age - .028f), .132f));
        float reach = Mathf.Min(ReachableShift(left, shift), ReachableShift(right, shift));
        hips.localPosition += reach * shift;
        RestoreRecoveryLeg(0, left);
        RestoreRecoveryLeg(1, right);
        if (age >= ShoulderRecoverySeconds) return;

        Vector3 roll = Vector3.Cross(Vector3.up, shoulderRecoveryAway);
        // An off-center impact turns the torso in the direction of its torque.
        float twist = 8f * shoulderRecoveryTwist * weight * Recoil(age, .154f);
        float bank = 7f * weight * Recoil(age, .167f);
        chest.rotation = Quaternion.AngleAxis(twist, Vector3.up) * Quaternion.AngleAxis(bank, roll) * chest.rotation;
        neck.rotation = Quaternion.AngleAxis(-.55f * twist, Vector3.up) * Quaternion.AngleAxis(-.4f * bank, roll) * neck.rotation;
    }

    void SettleShoulderArms(float age, float weight)
    {
        // Catch the body with a bent elbow. The inside hand stays clear of
        // the other player until the sleeves separate, then comes forward.
        for (int i = 0; i < 2; i++)
        {
            bool outside = i == shoulderFreeArm;
            float delay = outside ? .018f : .084f;
            float follow = weight * Ease(delay, delay + .185f, age)
                * (1f - Ease(.20f + delay, ShoulderArmSeconds, age));
            if (!outside) follow *= 1f - shoulderTuck;
            if (follow < .001f) continue;
            var pose = CurrentArmPose(i);
            float sign = i * 2 - 1;
            Vector3 shoulder = transform.InverseTransformPoint(arms[i].upper.position);
            // Let the balance arm trail the turning chest. The dispossessed
            // player catches their weight with the hands a little higher.
            float depth = outside ? Mathf.Lerp(.21f, pose.wrist.z - shoulder.z, .82f * tackleBrace) : .31f;
            float height = outside ? -.105f : -.185f;
            Vector3 catchPoint = shoulder + new Vector3(sign * (outside ? .34f : .115f),
                height + .142f * Ease(0f, .52f, tackleLossWeight), depth);
            float lift = follow * (outside ? .67f : .55f);
            Vector3 wrist = Vector3.Lerp(pose.wrist, catchPoint, lift);
            Vector3 pole = Vector3.Slerp(pose.elbow, new Vector3(sign*.61f,-.68f,-.39f), lift);
            ReachWithArm(i, RelaxedReach(shoulder, wrist, follow), pole, pose.fingers, 1f, keepTwist:true);
            KeepHandClear(i);
            if (serranoRig) ClearSerranoShirt(i);
        }
    }

    Vector3 GroundShoulderStep(float dt)
    {
        if (shoulderStepPhase != RecoveryStep.Stance || shoulderStepLandingAge >= .228f ||
            ProtectRecoveryStep()) return Vector3.zero;
        float age = shoulderStepLandingAge;
        shoulderStepLandingAge += dt;

        GetSolePoints(shoulderStepFoot, out var heel, out var toe);
        float planted = 1f - Ease(.008f, .046f, Mathf.Min(heel.y, toe.y));
        float widening = Ease(.048f, .115f, shoulderStepOffset) * planted;
        float load = Ease(.0f, .064f, age) * (1f - Ease(.083f, .228f, age)) * widening;
        Vector3 local = transform.InverseTransformDirection(shoulderStepDirection);
        return load * (local * .038f + Vector3.down * .032f);
    }

    Vector3 RecoverySupport(RecoveryLeg left, RecoveryLeg right, float dt)
    {
        GetSolePoints(0, out var leftHeel, out var leftToe);
        GetSolePoints(1, out var rightHeel, out var rightToe);
        float leftLoad = 1f - Ease(.013f, .105f, Mathf.Min(leftHeel.y, leftToe.y));
        float rightLoad = 1f - Ease(.013f, .105f, Mathf.Min(rightHeel.y, rightToe.y));
        float total = leftLoad + rightLoad;
        Vector3 target = Vector3.zero;
        if (total > .10f)
        {
            target = (left.ankle * leftLoad + right.ankle * rightLoad) / total - hips.localPosition;
            target.y = 0;
            target = Vector3.ClampMagnitude(target * .38f, .075f) * Mathf.Clamp01(total);
        }
        shoulderLoadCenter = Vector3.Lerp(shoulderLoadCenter, target, Damp(11f, dt));
        return shoulderLoadCenter;
    }

    RecoveryLeg RecordRecoveryLeg(int side)
    {
        var leg = legs[side];
        return new RecoveryLeg {
            hip = transform.InverseTransformPoint(leg.upper.position),
            knee = transform.InverseTransformPoint(leg.lower.position),
            ankle = transform.InverseTransformPoint(leg.end.position),
            boot = leg.end.rotation
        };
    }

    static float ReachableShift(RecoveryLeg leg, Vector3 shift)
    {
        const float reach = Femur + Tibia - .0002f;
        Vector3 toAnkle = leg.ankle - leg.hip;
        if ((toAnkle - shift).sqrMagnitude <= reach * reach) return 1f;
        float square = shift.sqrMagnitude;
        if (square < .0000001f) return 0f;
        float projection = Vector3.Dot(shift, toAnkle);
        float slack = Mathf.Max(0f, reach * reach - toAnkle.sqrMagnitude);
        return Mathf.Clamp01((projection + Mathf.Sqrt(projection * projection + square * slack)) / square);
    }

    void RestoreRecoveryLeg(int side, RecoveryLeg saved)
    {
        var leg = legs[side];
        Vector3 hip = transform.InverseTransformPoint(leg.upper.position);
        Vector3 span = saved.ankle - hip;
        float length = span.magnitude;
        Vector3 axis = span / length;
        Vector3 originalBend = Vector3.ProjectOnPlane(saved.knee - saved.hip, saved.ankle - saved.hip);
        Vector3 bend = Vector3.ProjectOnPlane(originalBend, axis).normalized;
        if (bend.sqrMagnitude < .5f) bend = Vector3.ProjectOnPlane(Vector3.forward, axis).normalized;
        float along = (femur * femur - tibia * tibia + length * length) / (2f * length);
        Vector3 thigh = axis * along + bend * Mathf.Sqrt(Mathf.Max(0f, femur * femur - along * along));
        leg.upper.rotation = transform.rotation * Quaternion.FromToRotation(Vector3.down, thigh.normalized);
        leg.lower.rotation = transform.rotation * Quaternion.FromToRotation(Vector3.down, (span - thigh).normalized);
        leg.end.rotation = saved.boot;
    }
}
