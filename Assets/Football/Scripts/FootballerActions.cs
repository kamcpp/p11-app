using UnityEngine;
using Take = MatchActionLibrary.Take;

// The library supplies shoulder rhythm and elbow paths. Apply it before
// the existing follow filters, shirt clearance and opponent contact solves.
public sealed partial class FootballerVisual
{
    MatchActionLibrary actionLibrary;
    MatchActionLibrary.Pose actionPose;
    float actionWeight;
    Take passTake;

    internal void UseMatchActions(MatchActionLibrary library)
    {
        if (!keeper && !official && !AtlasFootwork) actionLibrary = library;
    }

    // Decide once on entry so a decelerating player cannot change take mid-kick.
    void SelectPassTake(MatchFeed.ContactKind kind, bool lofted, Vector3 point)
    {
        if (kind == MatchFeed.ContactKind.CornerKick)
            passTake = cornerLofted ? Take.LoftedCorner : Take.ShortCorner;
        else if (lofted)
            passTake = Mathf.Abs(point.z) > 16f ? Take.Cross : Take.LoftedPass;
        else
            passTake = move > 3.2f ? Take.DrivenPass : Take.ShortPass;
    }

    // Reserve room for contact first, then fill the uncommitted fraction
    // with the current stride. Time always comes from the live animation.
    void MixAction(Take take, float seconds, float amount, bool mirror = false)
    {
        float w = (1f - actionWeight) * Mathf.Clamp01(amount);
        if (w < .001f) return;
        var sample = actionLibrary.Sample(take, seconds, mirror);
        actionPose = actionWeight == 0f ? sample :
            MatchActionLibrary.Pose.Blend(actionPose, sample, w / (actionWeight + w));
        actionWeight += w;
    }

    void PoseMatchAction(bool possession)
    {
        actionWeight = 0f;
        if (!actionLibrary || !ballAvailable || (!FreeBalance && tackleBrace < .01f) ||
            slideWeight > .001f || tackleLossWeight > .001f || ApplyingCushion ||
            headerIn > 0f || cue == MatchFeed.ContactKind.Header || ReactingToFoul) return;

        if (tackleBrace > .001f)
            MixAction(tackleFoot == 0 ? Take.TackleLeft : Take.TackleRight, tackleAge, .57f * tackleBrace);
        if (shotWeight > .001f)
            MixAction(Take.Finish, shotClock, .48f * shotWeight, shotFoot == 0);
        if (passWeight > .001f)
        {
            bool left = passTake == Take.ShortPass || passTake == Take.LoftedPass || passTake == Take.ShortCorner;
            MixAction(passTake, passClock, .47f * passWeight, left != (passFoot == 0));
        }

        float room = 1f - Mathf.Max(tackleBrace, Mathf.Max(passWeight, shotWeight));
        float touch = 0f;
        if (SprintTouchActive && sprintControl)
        {
            float age = sprintTime - sprintDuration;
            touch = Ease(-.21f, -.06f, age) * (1f - Ease(.025f, .18f, age)) * SprintTouchHandoff();
            MixAction(sprintFoot == 0 ? Take.TrapLeft : Take.TrapRight, age, .41f * touch);
        }
        else if (receiving || approachFoot >= 0)
        {
            float age = receiving ? strikeTime : -approachIn;
            int foot = receiving ? strikingSide : approachFoot;
            touch = receiving ? cushionWeight : reception * Ease(-.19f, -.045f, age);
            MixAction(foot == 0 ? Take.TrapLeft : Take.TrapRight, age, .39f * touch * room);
        }

        room *= 1f - touch;
        float guard = shield * Ease(.08f, .45f, Mathf.Abs(pressureSide));
        MixAction(Take.Shield, .13f * (guard - .55f), .46f * guard * room, pressureSide < 0f);
        room *= 1f - guard;
        if (dribbleTap.valid)
        {
            // Hold the outgoing tap through the handoff. A sustained cut
            // has one shoulder arc even when several foot marks arrive.
            float weight = DribbleTapBlend() * room;
            float cut = Ease(.10f, .60f, Mathf.Abs(turnWeight));
            MixAction(turnWeight < 0f ? Take.CutLeft : Take.CutRight, .44f * turnHold - .23f,
                .32f * cut * weight);
            float incoming = dribbleTap.Weight(dribbleTap.Age(matchSampleTime));
            float previous = recoveringTap.Weight(recoveringTap.Age(matchSampleTime));
            float share = previous / Mathf.Max(.001f, incoming + previous);
            MixTap(recoveringTap, share * weight, cut);
            MixTap(dribbleTap, (1f - share) * weight, cut);
        }

        if (!possession)
        {
            MixAction(Take.Jockey, phase, .46f * jockey * room);
            float jog = Ease(1.7f, 3.15f, move) * (1f - Ease(3.55f, 4.65f, move)) *
                Ease(.70f, .95f, localTravel.z) * (1f - MocapPoseWeight) *
                (1f - Mathf.Max(jockey, Mathf.Max(press, closeStride))) * room;
            // Left support in the 22-frame jog occurs near frame 17.
            MixAction(Take.Jog, Mathf.Repeat(phase + 17f / 22f, 1f) * (22f / 30f), .42f * jog);
        }
        if (actionWeight < .001f) return;
        Quaternion gaze = head.rotation;
        var target = transform.rotation * actionPose.torso;
        // Limit the correction relative to the live lean and turn, including
        // when the pass goes sideways or the player brakes into contact.
        chest.rotation = Quaternion.Slerp(chest.rotation,
            Quaternion.RotateTowards(chest.rotation, target, 22f), actionWeight * .76f);
        head.rotation = gaze;
    }

    void MixTap(DribblePlan tap, float weight, float cut)
    {
        if (weight <= .001f) return;
        if (tap.knockOn)
            MixAction(Take.KnockOn, tap.Age(matchSampleTime), .41f * weight, tap.foot == 1);
        else
            MixAction(Take.CloseTouches, tap.Age(matchSampleTime), .32f * (1f - cut) * weight, tap.foot == 1);
    }

    void PoseMatchArm(int i)
    {
        if (actionWeight < .001f) return;
        var arm = arms[i];
        float w = actionWeight;
        if (passWeight > 0f && i != passFoot)
        {
            // Keep the high counterbalance on the plant of a running pass.
            float plant = 1f - Ease(-.035f, .14f, passClock);
            float reach = LoftedDelivery ? .83f : Mathf.Lerp(.64f, .98f, runningPassLift);
            w *= 1f - plant * reach * passWeight;
        }
        var upper = chest.TransformDirection(i == 0 ? actionPose.leftUpper : actionPose.rightUpper);
        var lower = chest.TransformDirection(i == 0 ? actionPose.leftLower : actionPose.rightLower);
        // Keep the live bone lengths and axial twist. Resolve both directions
        // in world space so the elbow doesn't inherit the shoulder swing twice.
        var forearm = arm.end.position - arm.lower.position;
        var target = Vector3.Slerp(forearm.normalized, lower.normalized, w);
        var swing = Quaternion.FromToRotation(arm.lower.position - arm.upper.position, upper);
        arm.upper.rotation = Quaternion.Slerp(Quaternion.identity, swing, w) * arm.upper.rotation;
        arm.lower.rotation = Quaternion.FromToRotation(arm.end.position - arm.lower.position, target) *
            arm.lower.rotation;
    }
}
