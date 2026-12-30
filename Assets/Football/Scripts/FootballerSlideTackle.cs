using UnityEngine;

public sealed partial class FootballerVisual
{
    MatchFeed.SlideTackleState slideTackle;
    float slideIn;
    int slideTick = -1, slideFoot;
    float slideWeight, slideGround, slideRise, slideTuck, slideRoll, slideSide;
    Quaternion slideTurn;
    Vector3 slideContactRoot, slideLaunchPlant, slideRecoveryPlant, slideBracePlant;
    Vector3 slideLeadStart, slideLeadVelocity, slideHit;
    Quaternion slideLeadBoot;
    bool canTrackSlideBoot, slideHasContactRoot, slideHasLaunch, slideHasLead, slideHasPlant, slideHasBrace;

    float PrepareSlideTackle(Vector3 ground, float runningYaw, bool reset)
    {
        bool startingSlide = slideWeight <= 0f;
        slideWeight = slideGround = slideRise = slideTuck = slideRoll = 0f;
        canTrackSlideBoot = !reset;
        if (reset) slideHasLead = false;
        if (reset && !slideTackle.valid) slideTick = -1;
        if (keeper || official || !slideTackle.valid) return runningYaw;
        float age = slideTackle.age, duration = slideTackle.duration;
        if (age < 0f || age >= duration) return runningYaw;
        Vector3 lane = slideTackle.direction;
        if (slideTick != slideTackle.startTick)
        {
            slideTick = slideTackle.startTick;
            slideHasContactRoot = slideHasPlant = false;
            Vector3 right = Vector3.Cross(Vector3.up, lane);
            Vector3 offset = slideTackle.HasContact && slideTackle.hasContactPosition
                ? slideTackle.contactPoint - slideTackle.contactPosition : worldBall - ground;
            float side = Vector3.Dot(offset, right);
            slideFoot = Mathf.Abs(side) > .09f ? (side > 0f ? 1 : 0) : strikingSide;
            slideSide = slideFoot == 0 ? 1f : -1f;
            int support = 1 - slideFoot;
            slideHasLaunch = !reset && age < .042f && plants[support].planted;
            if (slideHasLaunch) slideLaunchPlant = legs[support].end.position;
            slideHasBrace = false;
            startingSlide = true;
        }
        // The zero-weight onset still plays a full running pose. Sample
        // the last rendered stride when the tackle first drives the boot.
        if (startingSlide)
        {
            slideHasLead = !reset && age < .048f && !AtlasFootwork;
            if (slideHasLead)
            {
                var leading = legs[slideFoot].end;
                slideLeadStart = leading.position;
                slideLeadBoot = leading.rotation;
                slideLeadVelocity = plants[slideFoot].planted ? Vector3.zero : Vector3.ClampMagnitude(
                    (slideLeadStart-sprintLastAnkles[slideFoot])/Mathf.Max(.010f,sprintStepSeconds),8.5f);
            }
        }
        if (slideTackle.HasContact && slideTackle.hasContactPosition)
        {
            // Keep the impact point fixed as the ball leaves the sliding boot.
            if (!livePose || !slideHasContactRoot || reset || slideTackle.contactAge <= 0f)
            {
                slideHit = slideTackle.contactPoint;
                slideContactRoot = slideTackle.contactPosition;
            }
            slideTackle.contactPoint = slideHit;
            slideHasContactRoot = true;
        }

        // The last running step takes the load, the near hip takes the slide,
        // and the trailing boot comes under the body before the push-up.
        float recovery = Mathf.Max(.48f, duration - .56f);
        slideWeight = Ease(.006f, .213f, age) * (1f - Ease(duration - .16f, duration, age));
        slideTuck = Ease(recovery - .084f, recovery + .188f, age);
        slideRoll = Ease(recovery - .053f, recovery + .243f, age);
        slideRise = Ease(recovery + .108f, duration - .074f, age);
        slideGround = slideWeight * (1f - slideRise);
        float laneYaw = Mathf.Atan2(lane.x, lane.z) * Mathf.Rad2Deg;
        float aim = Ease(.015f, .15f, age) * (1f - Ease(duration - .18f, duration, age));
        return Mathf.LerpAngle(runningYaw, laneYaw, aim);
    }

    void LoadSlideStep()
    {
        if (official || keeper || AtlasFootwork || (!slideTackle.valid && slideIn <= 0f)) return;
        float age = slideTackle.valid ? slideTackle.age : -slideIn;
        // Decelerate into the tackle on the last running step. Start sinking
        // before the boot goes out, keeping the support available for push-off.
        float load = Ease(-.153f, .048f, age) * (1f - Ease(.056f, .218f, age));
        if (load <= 0f) return;
        Vector3 lowered = hips.localPosition;
        lowered.y = Mathf.Lerp(lowered.y, .703f, load);
        lowered.z -= .048f * load;
        hips.localPosition = lowered;
        float lean = 9f * load * (1f - Ease(-.036f, .082f, age));
        chest.localRotation *= Quaternion.Euler(lean, 0f, 0f);
        neck.localRotation *= Quaternion.Euler(-.6f * lean, 0f, 0f);
    }

    void PoseSlideTackle()
    {
        Vector3 lane = transform.InverseTransformDirection(slideTackle.direction);
        slideTurn = Quaternion.LookRotation(lane, Vector3.up);
        float age = slideTackle.age;
        float load = Ease(.004f, .056f, age) * (1f - Ease(.061f, .124f, age));
        float land = Ease(.092f, .236f, age);
        float seated = .224f + .063f * (1f - land) + .072f * slideRoll;
        float toPlant = slideRoll * (1f - slideRise);
        float hipsBack = -.092f;
        if (slideHasContactRoot && slideTackle.HasContact)
        {
            // Make room for the lead leg to extend. A closer strike needs the
            // weight farther behind the boot, otherwise the knee folds up.
            Vector3 offset = (slideTackle.contactPoint - slideContactRoot) / scale;
            float strikeRange = Vector3.Dot(offset, slideTackle.direction);
            float across = Mathf.Abs(Vector3.Dot(offset, Vector3.Cross(Vector3.up, slideTackle.direction)));
            float reachAcross = Ease(.97f, 1.19f, strikeRange + .48f * across);
            float strikeHips = Mathf.Lerp(Mathf.Clamp(strikeRange - 1.021f, -.294f, .044f), .121f, reachAcross);
            float extension = Ease(-.194f, -.052f, slideTackle.contactAge) * (1f - Ease(.043f, .164f, slideTackle.contactAge));
            hipsBack = Mathf.Lerp(hipsBack, strikeHips, extension);
        }
        Vector3 hipsDown = new Vector3(
            slideSide * (.091f + .067f * toPlant - .045f * slideRise),
            Mathf.Lerp(seated, .816f, slideRise),
            Mathf.Lerp(hipsBack, .117f, slideRoll) + .055f * toPlant);
        Vector3 loadedHips = hips.localPosition + slideTurn * new Vector3(slideSide * .043f, -.018f, -.012f) * load;
        hips.localPosition = Vector3.Lerp(loadedHips, slideTurn * hipsDown, slideWeight);

        // The last stride pitches forward before the body banks over the
        // sliding hip. Recovery rolls the ribs over the loaded boot first.
        float momentum = 1f - Ease(.209f, .487f, age);
        Quaternion pelvis = slideTurn * Quaternion.Euler(-11f, -slideSide * (16f + 5f * momentum), -slideSide * 34f);
        Quaternion torso = slideTurn * Quaternion.Euler(-38f - 9f * momentum, -slideSide * 13f, -slideSide * (25f + 5f * momentum));
        Quaternion overPlant = slideTurn * Quaternion.Euler(37f, slideSide * 11f, -slideSide * 11f);
        Quaternion upright = slideTurn * Quaternion.Euler(11f, slideSide * 7f, -slideSide * 5f);
        Quaternion torsoFromRoot = hips.localRotation * chest.localRotation;
        torsoFromRoot *= Quaternion.Euler(-6f * load, -slideSide * 8f * load, -slideSide * 9f * load);
        float bank = Ease(0f, .276f, age) * (1f - Ease(slideTackle.duration - .16f, slideTackle.duration, age));
        hips.localRotation = Quaternion.Slerp(hips.localRotation,
            Quaternion.Slerp(pelvis, slideTurn * Quaternion.Euler(9f * toPlant, 0f, -slideSide * 8f * toPlant), slideRoll), slideWeight);
        chest.localRotation = Quaternion.Inverse(hips.localRotation) * Quaternion.Slerp(
            torsoFromRoot, Quaternion.Slerp(Quaternion.Slerp(torso, overPlant, slideRoll), upright, slideRise), bank);
        neck.localRotation = Quaternion.Slerp(neck.localRotation,
            Quaternion.Euler(Mathf.Lerp(29f, -14f, slideRoll) * (1f - slideRise), -slideSide * 5f, slideSide * 12f), bank);
        head.localRotation = Quaternion.Slerp(head.localRotation,
            Quaternion.Euler(13f * (1f - slideRise), slideSide * 9f, slideSide * 8f), slideWeight);

        SlideLeadBoot(lane);
        SlideSupportBoot();
    }

    Vector3 SlideKneeAim(int foot, Vector3 uprightPole)
    {
        float side = foot * 2 - 1;
        if (foot == slideFoot)
        {
            var leading = slideTurn * new Vector3(side * .78f, .44f, .39f);
            return Vector3.Lerp(uprightPole, leading, slideGround);
        }
        // Keep the knee outside the hip as the support boot travels beneath
        // it. Guide it forward for the stand without switching hinge sides.
        Vector3 folded = slideTurn * new Vector3(side * .48f, .19f + .19f * slideTuck, .92f);
        return Vector3.Lerp(uprightPole, folded, slideGround);
    }

    Vector3 ClearSlideKnee(int foot, Vector3 axis, Vector3 hinge, float radius, Vector3 bend)
    {
        // Limit knee rotation around the boot-to-hip axis. Rotating the hinge
        // keeps the boot contact while the tucked leg uncrosses to push up.
        float floor = Mathf.Lerp(.041f, .080f, slideGround);
        if (hinge.y + bend.y * radius >= floor || radius < .001f) return bend;
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, axis);
        float height = up.magnitude;
        if (height < .001f) return bend;
        up /= height;
        float rise = Mathf.Clamp((floor - hinge.y) / (height * radius), -1f, 1f);
        Vector3 sideways = Vector3.ProjectOnPlane(bend, up);
        if (sideways.sqrMagnitude < .001f)
            sideways = Vector3.Cross(axis, up) * (2f * foot - 1f);
        return up * rise + sideways.normalized * Mathf.Sqrt(1f - rise * rise);
    }

    void SlideLeadBoot(Vector3 lane)
    {
        int side = slideFoot * 2 - 1;
        float age = slideTackle.age;
        float extension = Ease(.063f, .215f, age);
        float heel = Mathf.Lerp(3f, -5f, extension);
        // On a miss the free boot keeps a little knee flex through the glide.
        Vector3 gliding = new Vector3(side * .138f, .102f, Mathf.Lerp(.39f, .747f, extension));
        float toeLift = .052f * Mathf.Sin(Mathf.PI * slideTuck);
        Vector3 folding = Vector3.Lerp(gliding, new Vector3(side * .179f, .095f, .394f), slideTuck);
        folding.y += toeLift;
        Vector3 ankle = slideTurn * folding;
        Quaternion boot = slideTurn * Quaternion.Euler(heel, side * 9f, 0f);

        float bootWeight = slideWeight;
        float strike = 0f;
        if (slideTackle.HasContact)
        {
            float contactAge = slideTackle.contactAge;
            strike = Ease(-.137f, -.008f, contactAge) * (1f - Ease(.003f, livePose ? .27f : .105f, contactAge));
            if (strike > 0f)
            {
                // The referee records the real ball position. The imminent
                // strike approaches that position continuously in the slide lane.
                Vector3 point = slideTackle.contactPoint;
                if (contactAge < 0f && slideHasContactRoot)
                    point += (transform.position - slideContactRoot) * (1f - Ease(-.082f, 0f, contactAge));
                if (livePose && contactAge > 0f)
                    point += transform.position - slideContactRoot;
                Vector3 center = transform.InverseTransformPoint(point);
                Vector3 contactLane = center - transform.InverseTransformPoint(legs[slideFoot].upper.position);
                contactLane.y = 0f;
                contactLane = Vector3.Slerp(lane, contactLane.normalized, .58f).normalized;
                const float pitch = -3f;
                float footYaw = Mathf.Atan2(contactLane.x, contactLane.z) * Mathf.Rad2Deg + side * 5f;
                Quaternion shape = Quaternion.Euler(pitch, footYaw, 0f);
                float rock = BootRock(pitch);
                float floor = -BootSoleHeight(shape) / scale + .002f;
                Vector3 baseAnkle = new Vector3(center.x, Mathf.Max(floor, center.y - .039f) - rock, center.z);
                Vector3 atBall = SeatBootOnBall(baseAnkle, center, contactLane, shape, pitch, side, .285f) +
                    Vector3.up * rock;
                ankle = Vector3.Lerp(ankle, atBall, strike);
                boot = Quaternion.Slerp(boot, shape, strike);
                bootWeight = Mathf.Max(slideWeight, strike * Ease(.145f, .198f, age));
            }
        }
        if (slideHasLead && age < .201f && strike < .992f)
        {
            // Let the lead boot depart from the last visible stride as the
            // player drops onto the hip. The ball target takes over at impact.
            ref var prior = ref legGoals[slideFoot];
            float drift = .082f*(1f-Mathf.Exp(-age/.082f));
            Vector3 fromStride = transform.InverseTransformPoint(slideLeadStart+slideLeadVelocity*drift);
            prior.ankle = fromStride;
            prior.boot = Quaternion.Inverse(transform.rotation)*slideLeadBoot;
            // Unfold toward the world contact mark. Interpolating directly
            // to a moving ankle target adds the full slide velocity on top
            // of the leg swing and can overshoot the ball before the hit.
            if (slideHasContactRoot && slideTackle.HasContact && slideTackle.contactAge < 0f)
            {
                float impact = age - slideTackle.contactAge;
                float swing = Ease(0f, Mathf.Min(.201f, impact), age);
                Vector3 seat = transform.InverseTransformPoint(slideTackle.contactPoint) - lane * .29f;
                seat.y = .116f;
                float guide = Ease(.42f, .84f, swing);
                ankle = Vector3.Lerp(seat, ankle, guide);
                bootWeight = swing;
            }
        }
        // Follow through along the contact side while the deflection
        // crosses the slide lane. Returning to the neutral ankle line too
        // early sweeps the instep through the ball a second time.
        if (slideHasContactRoot && slideTackle.HasContact && slideTackle.contactAge > 0f)
        {
            Vector3 outward = slideTurn * Vector3.right * side;
            Vector3 mark = transform.InverseTransformDirection(slideTackle.contactPoint - slideContactRoot) / scale;
            float offset = Vector3.Dot(mark - ankle, outward);
            float sweep = Ease(0f, .061f, slideTackle.contactAge) *
                (1f - Ease(.071f, .212f, slideTackle.contactAge));
            ankle += outward * (Mathf.Clamp(offset, 0f, .26f) * sweep);
        }
        if(livePose && slideTackle.HasContact && slideTackle.contactAge>0)
            ankle.y+=.055f*Ease(0f,.065f,slideTackle.contactAge)*(1f-Ease(.18f,.31f,slideTackle.contactAge));
        BlendSlideBoot(slideFoot, ankle, boot, bootWeight);
        if(livePose && slideTackle.HasContact && slideTackle.contactAge<0 && slideTackle.contactAge>-.12f)
        {
            ref var lead=ref legGoals[slideFoot];
            var delta=LeatherOffset(slideFoot,lead.ankle,lead.boot,contactLocal);
            if(delta.magnitude<PitchBall.Radius/scale)
                lead.ankle-=delta.normalized*(PitchBall.Radius/scale-delta.magnitude+.001f);
        }
        if (strike < 1f)
        {
            // Leave flex in the free leg without lifting the studs. Near an
            // actual hit the ball-constrained boot takes over this limit.
            ref var goal = ref legGoals[slideFoot];
            Vector3 hip = transform.InverseTransformPoint(legs[slideFoot].upper.position);
            Vector3 stretch = goal.ankle - hip;
            float limit = Mathf.Lerp(.813f, Femur + Tibia, strike);
            float room = Mathf.Sqrt(Mathf.Max(0f, limit * limit - stretch.y * stretch.y));
            Vector3 planar = new Vector3(stretch.x, 0f, stretch.z);
            float load = Ease(.064f, .149f, age) * (1f - Ease(.64f, .84f, age));
            goal.ankle += (Vector3.ClampMagnitude(planar, room) - planar) * load;
        }
        // The slide continues through the contact point. Clear the
        // departing ball with the leading sole during the sweep.
        if(livePose && ballAvailable && slideTackle.HasContact &&
            slideTackle.contactAge>0f && slideTackle.contactAge<.22f)
        {
            ref var lead=ref legGoals[slideFoot];
            var shift=BootBallShift(lead.ankle,contactLocal,lead.boot,slideFoot,Vector3.forward,PitchBall.Radius/scale);
            lead.ankle.y+=shift.lift;
        }
    }

    void SlideSupportBoot()
    {
        int support = 1 - slideFoot;
        float age = slideTackle.age;
        // The folded leg trails the sliding hip. Leave enough distance
        // for the calf instead of folding the heel into the shorts.
        Vector3 trailing = slideTurn * new Vector3(slideSide * .445f, .096f, -.156f);
        Vector3 underHip = slideTurn * new Vector3(slideSide * .267f, .094f, .267f);
        if (!slideHasPlant && slideTuck >= .82f)
        {
            slideRecoveryPlant = transform.TransformPoint(underHip);
            slideHasPlant = true;
        }
        if (slideHasPlant) underHip = transform.InverseTransformPoint(slideRecoveryPlant);
        float pushOff = Ease(.016f, .064f, age) * (1f - Ease(.065f, .156f, age));
        Quaternion boot = slideTurn * Quaternion.Euler(
            Mathf.Lerp(9f, 0f, slideTuck) + 20f * pushOff, slideSide * Mathf.Lerp(40f, 14f, slideTuck),
            -slideSide * 25f * (1f - slideTuck));
        Vector3 ankle = Vector3.Lerp(trailing, underHip, slideTuck);
        float tuckArc = Mathf.Sin(Mathf.PI * slideTuck);
        ankle += slideTurn * new Vector3(slideSide * .098f, .047f, 0f) * tuckArc;
        if (slideHasLaunch)
        {
            Vector3 lastPlant = transform.InverseTransformPoint(slideLaunchPlant) + Vector3.up * (.031f * pushOff);
            ankle = Vector3.Lerp(ankle, lastPlant, 1f - Ease(.054f, .155f, age));
        }
        BlendSlideBoot(support, ankle, boot, slideWeight);
        if (livePose && canTrackSlideBoot && age < .30f && plants[support].hasSoleSample)
        {
            ref var brace=ref legGoals[support];
            var from=transform.InverseTransformPoint(previousWorldBoot[support]);
            brace.ankle=Vector3.MoveTowards(from,brace.ankle,bodyStep*8f);
        }
    }

    void BlendSlideBoot(int foot, Vector3 ankle, Quaternion boot, float weight)
    {
        ref var goal = ref legGoals[foot];
        // Step back onto the lead foot first, keeping the support on its
        // world mark until the lead sole has landed. Then release the support.
        float lift = 0f;
        if (slideHasPlant && slideRise > 0f)
        {
            float remaining = slideTackle.duration - slideTackle.age;
            const float step = .16f;
            float progress = 1f - Ease(0f, step, remaining - (foot == slideFoot ? step : 0f));
            weight = 1f - progress;
            lift = .072f * Mathf.Sin(Mathf.PI * progress);
        }
        goal.boot = Quaternion.Slerp(goal.boot, boot, weight);
        goal.ankle = Vector3.Lerp(goal.ankle, ankle, weight);
        goal.ankle.y = Mathf.Max(goal.ankle.y, -BootSoleHeight(goal.boot) / scale + .001f) + lift;
    }

    void PoseSlideArm(int armIndex)
    {
        float side = armIndex * 2 - 1;
        bool grassSide = armIndex != slideFoot;
        float age = slideTackle.age;
        float ready = 1f - Ease(.124f, .275f, age);
        Vector3 brace = slideTurn * new Vector3(side * .419f, .052f + .024f * ready, -.483f - .050f * ready);
        Vector3 rising = slideTurn * new Vector3(side * .275f, .56f, .237f);
        if (grassSide && !slideHasBrace && slideRoll > .11f)
        {
            slideBracePlant = transform.TransformPoint(brace);
            slideHasBrace = true;
        }
        if (grassSide && slideHasBrace) brace = transform.InverseTransformPoint(slideBracePlant);
        float arrest = Ease(.14f, .31f, age) * (1f - Ease(.32f, .54f, age));
        Vector3 counter = slideTurn * new Vector3(side * (.429f + .12f * arrest), .424f + .11f * arrest, -.19f + .14f * arrest);
        Vector3 wrist = grassSide ? Vector3.Lerp(brace, rising, Ease(.32f, .76f, slideRise))
            : Vector3.Lerp(counter, rising, slideRoll);
        Vector3 pole = new Vector3(side * .82f, .42f, -.63f);
        Vector3 palm = grassSide ? new Vector3(side * .77f, .05f, -.62f) : new Vector3(side * .58f, -.53f, .57f);
        var arm = arms[armIndex];
        Vector3 currentWrist = transform.InverseTransformPoint(arm.end.position);
        Vector3 currentElbow = transform.InverseTransformDirection((arm.lower.position - arm.upper.position).normalized);
        Vector3 currentPalm = transform.InverseTransformDirection(-arm.end.up);
        // Sweep the supporting arm behind the hip before landing. The free
        // arm stays up through the slide, then leads the return to running.
        float reach = grassSide ? Ease(-.016f, .212f, age) : Ease(.006f, .244f, age);
        float returnTime = grassSide ? .205f : .245f;
        float armWeight = reach * (1f - Ease(slideTackle.duration - returnTime, slideTackle.duration, age));
        ReachWithArm(armIndex, Vector3.Lerp(currentWrist, wrist, armWeight),
            Vector3.Slerp(currentElbow, slideTurn * pole.normalized, armWeight),
            Vector3.Slerp(currentPalm, slideTurn * palm.normalized, armWeight), 1f, keepTwist:true);
        if (grassSide)
        {
            float planted = armWeight * (1f - Ease(.12f, .91f, slideRoll));
            PlantPalm(armIndex, slideTurn * palm.normalized, planted);
        }
    }
}
