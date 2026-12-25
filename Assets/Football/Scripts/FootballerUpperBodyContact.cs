using UnityEngine;

public sealed partial class FootballerVisual
{
    const float MaximumThighTransferSpeed = 2.40f;
    float bodyContactIn, bodyPreparationWindow;
    float lastBodySample = -1f, bodyStep;
    Vector3 bodyContactPoint, preparedBodyPoint, bodyTransfer;
    float headerIn;
    Vector3 headerPoint;
    Vector3 headerLane;
    int trailingBoot;
    Quaternion contactBend = Quaternion.identity;
    float headerAt = -1f, headerLift;
    Vector3 armReach, armTarget;
    Vector3[] headContactSamples, chestContactSamples;

    void ReadBodyCushion(float remaining,Vector3 point)
    {
        if (remaining > 0f)
        {
            if (bodyContactIn <= 0f || remaining > bodyContactIn + .012f ||
                (point-preparedBodyPoint).sqrMagnitude > .0004f)
            {
                bodyPreparationWindow = Mathf.Min(.22f,remaining);
                preparedBodyPoint = point;
            }
        }
        else if (bodyContactIn <= 0f && cue != MatchFeed.ContactKind.BodyCushion)
            bodyPreparationWindow = 0f;
        bodyContactIn = remaining;
        bodyContactPoint = point;
    }

    void ReactToBodyDeflection()
    {
        float elapsed = matchSampleTime-lastBodySample;
        bool reset = cutContext || elapsed < 0f || elapsed > .12f;
        lastBodySample = matchSampleTime;
        bodyStep = reset ? 0f : elapsed;
        armTarget = Vector3.zero;
        if (reset)
        {
            bodyTransfer = headerLane = Vector3.zero;
            contactBend = Quaternion.identity;
            armReach = Vector3.zero;
            headerAt = -1f;
        }
        var baseChest = chest.localRotation;
        if (PoseHeader())
        {
            bodyTransfer = Vector3.zero;
            FollowContactBend(baseChest);
            return;
        }
        if (cue == MatchFeed.ContactKind.BodyCushion || bodyContactIn > 0f)
        {
            CushionWithBody();
            FollowContactBend(baseChest);
            return;
        }
        if (contactBend != Quaternion.identity || armReach != Vector3.zero) FollowContactBend(baseChest);
        bodyTransfer = Vector3.zero;
        if (cue != MatchFeed.ContactKind.BodyDeflection || cueAge < 0f || cueAge > .32f) return;
        var local = transform.InverseTransformPoint(contactPoint);
        if (local.sqrMagnitude > 3.7f) return;

        // A thigh deflection barely moves the shoulders. A chest or upper-arm
        // impact turns the rib cage away while the feet carry on through the step.
        float height = Ease(.42f,1.23f,local.y);
        float contact = Ease(0f,.056f,cueAge)*(1f-Ease(.088f,.32f,cueAge));
        float side = Mathf.Clamp(local.x/.32f,-1f,1f);
        float ahead = Mathf.Clamp(local.z/.36f,-1f,1f);
        chest.localRotation *= Quaternion.Euler(-ahead*contact*(3f+8f*height),side*contact*(4f+7f*height),
            side*contact*(2f+4f*height));
        neck.localRotation *= Quaternion.Euler(ahead*contact*3f,-side*contact*5f,-side*contact*2f);
    }

    // The closest part of the curved chest can change sides as a ball
    // drops. Carry its correction into the follow-through without letting
    // the fit flip the rib cage in one frame. Leave the base gait intact.
    void FollowContactBend(Quaternion basis)
    {
        Quaternion desired = Quaternion.Inverse(basis) * chest.localRotation;
        contactBend = Quaternion.RotateTowards(contactBend, desired, 335f * bodyStep);
        chest.localRotation = basis * contactBend;
        // A new pass can truncate a cushion. Bring the elbows back over
        // the next few steps of the swing instead of dropping both arms.
        armReach = Vector3.MoveTowards(armReach,armTarget,340f*bodyStep);
        for (int i=0;i<2;i++)
        {
            float spread = (2*i-1)*armReach.y+armReach.z;
            arms[i].upper.localRotation *= Quaternion.Euler(armReach.x,0f,spread);
            arms[i].lower.localRotation *= Quaternion.Euler(-.62f*armReach.y,0f,0f);
        }
    }

    bool PoseHeader()
    {
        bool contact = cue == MatchFeed.ContactKind.Header && cueAge >= 0f && cueAge < .43f;
        if (!contact && headerIn <= 0f) return false;
        Vector3 point = contact ? contactPoint : headerPoint;
        float time = contact ? cueAge : -headerIn;
        Vector3 relative = transform.InverseTransformPoint(point);
        Vector3 lane = new Vector3(relative.x,0f,relative.z);
        if (preparing || shotWeight > .01f || passWeight > .01f) return false;
        float distance = lane.magnitude;
        if (!contact || time <= bodyStep)
        {
            if (distance > 1.22f || lane.z < -.20f) return false;
            headerLane = distance > .025f ? lane.normalized : Vector3.forward;
        }
        // Keep driving through the original line after the ball has gone.
        // Measuring back to a point behind a running player reverses the nod.
        if (headerLane == Vector3.zero) return false;
        lane = headerLane;

        // Load the neck and hips as the ball drops, then follow the contact
        // forward. Only a high contact lifts the boots off their current marks.
        float load = Ease(-.23f,-.10f,time)*(1f-Ease(-.09f,-.014f,time));
        float meet = Ease(-.12f,-.018f,time)*(1f-Ease(.015f,.128f,time));
        float follow = Ease(.006f,.080f,time)*(1f-Ease(.10f,.28f,time));
        // A high header has a load, a ballistic flight and a bent-knee
        // landing. The contact frame stays at the apex for every height.
        // Forehead height varies with the generated squad member. The ball
        // radius stays in world metres when the player is scaled.
        if (Mathf.Abs(headerAt-(matchSampleTime-time))>.04f)
        {
            // A running stride starts with the hips lower. Choose the arc
            // once on approach so slowing down in flight cannot change it.
            headerAt = matchSampleTime-time;
            float stride = .127f*Ease(.85f,2.4f,move);
            headerLift = Mathf.Clamp(point.y - ((1.535f-stride)*scale + PitchBall.Radius),0f,.22f);
        }
        float jump = Ease(.025f,.115f,headerLift);
        float height = headerLift*jump;
        float halfFlight = Mathf.Sqrt(height/4.905f);
        float rise = Mathf.Max(0f,height-4.905f*time*time)/scale;
        float landing = jump*Ease(halfFlight-.01f,halfFlight+.073f,time)*
            (1f-Ease(halfFlight+.073f,.43f,time));
        float takeoff = time+halfFlight;
        float dip = Ease(-.35f,-halfFlight-.066f,time)*(1f-Ease(-.066f,.008f,takeoff));
        load = Mathf.Lerp(load,dip,jump);
        float drive = Ease(-.24f,-.065f,time)*(1f-Ease(.045f,.28f,time));
        float armSpread = Mathf.Max(drive, Mathf.Max(load*.56f,landing*.48f));
        float close = contact ? 1f : 1f-Ease(.78f,1.18f,distance);
        load*=close; meet*=close; follow*=close;
        chest.localRotation *= Quaternion.Euler(lane.z*(12f*meet-10f*load+5f*follow),lane.x*24f*meet,-lane.x*(16f*meet-8f*load));
        neck.localRotation *= Quaternion.Euler(-14f*load-5f*meet+9f*follow-7f*jump*armSpread,lane.x*13f*meet,-lane.x*5f*meet);
        head.localRotation *= Quaternion.Euler(-5f*load+5f*meet,0f,0f);

        Vector3 left = transform.InverseTransformPoint(legs[0].end.position);
        Vector3 right = transform.InverseTransformPoint(legs[1].end.position);
        Quaternion leftSole = Quaternion.Inverse(transform.rotation)*legs[0].end.rotation;
        Quaternion rightSole = Quaternion.Inverse(transform.rotation)*legs[1].end.rotation;
        Vector3 headCentre = head.TransformPoint(new Vector3(0f,.147f,-.004f));
        Vector3 forehead = head.TransformPoint(new Vector3(0f,.177f,.086f));
        Vector3 outward = (point-headCentre).normalized;
        Vector3 toward = transform.InverseTransformDirection(point-outward*PitchBall.Radius-forehead)/scale;
        Vector3 shift = Vector3.ClampMagnitude(new Vector3(toward.x,0f,toward.z),.15f)*meet +
            Vector3.up*(Mathf.Clamp(toward.y-rise,-.072f,.053f)*meet-(.048f+.043f*jump)*load-.032f*follow-.094f*landing*close);
        Vector3 leftThigh = transform.InverseTransformPoint(legs[0].upper.position)-left;
        Vector3 rightThigh = transform.InverseTransformPoint(legs[1].upper.position)-right;
        float reach = Femur+Tibia-.005f;
        float room = Mathf.Min(FootRoom(leftThigh,shift,reach),FootRoom(rightThigh,shift,reach));
        Vector3 lift = Vector3.up*(rise*close);
        hips.localPosition += shift*room+lift;
        // Draw the trailing boot back with the knee flexed, then point
        // both toes into the landing without altering the support marks.
        if (takeoff <= 0f) trailingBoot = left.z < right.z ? 0 : 1;
        HeaderLeg(0,left,leftSole,lift);
        HeaderLeg(1,right,rightSole,lift);
        FitUpperBodyContact(point,lane,Ease(-.082f,-.011f,time)*(1f-Ease(.012f,.10f,time))*close,
            head,headContactSamples);
        armTarget = new Vector3(16f*load-21f*drive*close+11f*follow,
            (32f+16f*jump)*armSpread*close,lane.x*6f*armSpread*close);
        return true;
    }

    void HeaderLeg(int i, Vector3 ankle, Quaternion boot, Vector3 lift)
    {
        // The running gait keeps advancing below the jump. Fold the legs
        // under the moving hips so a stride change cannot kick out in air.
        bool trailing = i == trailingBoot;
        float fold = Ease(0f,.12f,lift.y);
        Vector3 tucked = new Vector3((i*2-1)*.137f,Ankle+(trailing?.092f:.052f),trailing?-.29f:.095f);
        ankle = Vector3.Lerp(ankle,tucked,fold);
        boot = Quaternion.Slerp(boot,Quaternion.Euler(trailing?28f:12f,(i*2-1)*9f,0f),fold);
        SolveLegAim(i,ankle+lift,boot);
    }

    float UpperBodyBallGap(Vector3 ball,Transform joint,Vector3[] samples)
    {
        Vector3 centre = joint.InverseTransformPoint(ball);
        float distance = float.PositiveInfinity;
        var shape = joint.localScale;
        foreach (var vertex in samples)
            distance = Mathf.Min(distance,Vector3.Scale(vertex-centre,shape).sqrMagnitude);
        return Mathf.Sqrt(distance)*scale-PitchBall.Radius;
    }

    void FitUpperBodyContact(Vector3 point,Vector3 lane,float weight,Transform joint,Vector3[] samples)
    {
        if (weight <= .002f || samples == null || samples.Length == 0) return;
        var original = chest.rotation;
        var axis = Vector3.Cross(Vector3.up,transform.TransformDirection(lane));
        float start = UpperBodyBallGap(point,joint,samples)-.002f;
        float best = 0f;
        float error = Mathf.Abs(start);
        if (error < .001f) return;
        float far = Mathf.Sign(start)*17f, near = 0f;
        chest.rotation = Quaternion.AngleAxis(far,axis)*original;
        float outer = UpperBodyBallGap(point,joint,samples)-.002f;
        if (start*outer > 0f && Mathf.Abs(outer) >= error)
        {
            // On a steep drop the contact surface can already be ahead of
            // the ball. Lean back when leaning forwards opens the gap.
            far=-far;
            chest.rotation = Quaternion.AngleAxis(far,axis)*original;
            outer = UpperBodyBallGap(point,joint,samples)-.002f;
        }
        if (Mathf.Abs(outer) < error) { error = Mathf.Abs(outer); best = far; }
        for (int i=0;i<5;i++)
        {
            float angle = (near+far)*.5f;
            chest.rotation = Quaternion.AngleAxis(angle,axis)*original;
            float gap = UpperBodyBallGap(point,joint,samples)-.002f;
            if (Mathf.Abs(gap) < error) { error = Mathf.Abs(gap); best = angle; }
            if (start*gap <= 0f) far = angle;
            else near = angle;
        }
        chest.rotation = Quaternion.AngleAxis(best*weight,axis)*original;
    }

    // Estimate the surface of each thigh from the solved hip/knee, leaving both
    // boot marks as constraints. A front leg already in the lane yields instead
    // of starting another forward lean into the ball.
    float ThighLoad(Vector3 target,Vector3 forward)
    {
        float closest = float.PositiveInfinity;
        float projected = 1f;
        for(int i=0;i<legs.Length;i++)
        {
            Vector3 hip = transform.InverseTransformPoint(legs[i].upper.position);
            Vector3 knee = transform.InverseTransformPoint(legs[i].lower.position);
            Vector3 shaft = knee-hip;
            float along = Mathf.Clamp(Vector3.Dot(target-hip,shaft)/shaft.sqrMagnitude,.16f,1f);
            Vector3 delta = target-(hip+shaft*along);
            float distance = delta.magnitude;
            float shell = Mathf.Lerp(.102f,.068f,Ease(.44f,.94f,along));
            float gap = distance-shell-PitchBall.Radius/scale;
            if(gap >= closest) continue;
            closest = gap;
            projected = Mathf.Max(.48f,Vector3.Dot(delta.normalized,forward));
        }
        return Mathf.Clamp(1.72f*closest/projected,-.096f,.20f);
    }

    static float FootRoom(Vector3 limb,Vector3 shift,float limit)
    {
        float a = shift.sqrMagnitude;
        if (a < .000001f) return 1f;
        float b = Vector3.Dot(limb,shift);
        float c = Mathf.Min(0f,limb.sqrMagnitude-limit*limit);
        return Mathf.Clamp01((-b+Mathf.Sqrt(b*b-a*c))/a);
    }

    void CushionWithBody()
    {
        bool arriving = bodyContactIn > 0f && cue != MatchFeed.ContactKind.BodyCushion;
        float elapsed = arriving ? -bodyContactIn : cueAge;

        if (elapsed < -.24f || elapsed > .30f || preparing || shotWeight > .01f || passWeight > .01f)
        {
            bodyTransfer = Vector3.zero;
            return;
        }
        var local = transform.InverseTransformPoint(arriving ? bodyContactPoint : contactPoint);
        var facing = new Vector3(local.x,0f,local.z);
        if (facing.sqrMagnitude > 1.2f || facing.sqrMagnitude < .001f)
        {
            bodyTransfer = Vector3.zero;
            return;
        }
        facing.Normalize();
        float chestHeight = Ease(.75f,1.18f,local.y);
        float meet = Ease(-.22f,-.015f,elapsed)*(1f-Ease(.016f,.105f,elapsed));
        float yield = Ease(.012f,.083f,elapsed)*(1f-Ease(.115f,.30f,elapsed));
        float lowThigh = 1f-Ease(.79f,.87f,local.y*scale);
        if (lowThigh > 0f)
        {
            // Live packets may reveal the action partway into the replay
            // anticipation window. Start from the stance already on screen.
            Vector3 point = arriving ? bodyContactPoint : contactPoint;
            float lead = (point-preparedBodyPoint).sqrMagnitude <= .0004f && (!cutContext || arriving)
                ? bodyPreparationWindow : 0f;
            float engage = lead > .001f ?
                Ease(-lead,-.015f*Mathf.Min(1f,lead/.085f),elapsed)*
                (1f-Ease(.016f,.105f,elapsed))*Ease(.020f,.085f,lead) : 0f;
            meet = Mathf.Lerp(meet,engage,lowThigh);
        }
        // The lower chest is already close to the forward edge of the hips.
        // Let it give with the ball without moving the entire torso into it.
        float ribTransfer = local.y*scale >= 1f ? Mathf.Lerp(.058f,.135f,Ease(1.04f,1.24f,local.y*scale)) : .135f;
        float transfer = lowThigh > 0f ? Mathf.Lerp(ribTransfer,ThighLoad(local,facing),lowThigh) : ribTransfer;
        // A knee already too far into the approaching lane needs to unload
        // and extend slightly rather than bending farther into the ball.
        float lengthen = 1f-Ease(-.047f,-.010f,transfer);
        float crouch = Mathf.Lerp(.050f,Mathf.Lerp(.020f,-.032f,lengthen),lowThigh);
        var shift = facing*(transfer*meet-.052f*yield)
            - Vector3.up*(crouch*meet+.035f*yield);
        var left = transform.InverseTransformPoint(legs[0].end.position);
        var right = transform.InverseTransformPoint(legs[1].end.position);
        var leftSole = Quaternion.Inverse(transform.rotation)*legs[0].end.rotation;
        var rightSole = Quaternion.Inverse(transform.rotation)*legs[1].end.rotation;
        var leftHip = transform.InverseTransformPoint(legs[0].upper.position);
        var rightHip = transform.InverseTransformPoint(legs[1].upper.position);
        float limit = Femur+Tibia-.004f;
        Vector3 original = hips.localPosition;
        void Place(Vector3 shiftTo)
        {
            float room = Mathf.Min(FootRoom(leftHip-left,shiftTo,limit),FootRoom(rightHip-right,shiftTo,limit));
            if (room <= .0625f)
            {
                // A rejected refinement must not leave the earlier trial pose applied.
                if ((hips.localPosition-original).sqrMagnitude < .00000001f) return;
                room = 0f;
            }
            hips.localPosition = original+shiftTo*room;
            SolveLegAim(0,left,leftSole);
            SolveLegAim(1,right,rightSole);
        }
        Place(shift);
        if (lowThigh > .01f && meet > .06f)
        {
            float correction = Mathf.Clamp(.75f*ThighLoad(local,facing),-.08f,.08f)*lowThigh*meet;
            float old = Vector3.Dot(shift,facing);
            Place(shift + facing*(Mathf.Clamp(old+correction,-.145f,.205f)-old));
        }
        if (lowThigh > .001f)
        {
            // Constrain transfer speed even when the closest passing thigh
            // changes during the stride. Re-solving keeps both boot marks.
            Vector3 target = hips.localPosition-original;
            bodyTransfer += Vector3.ClampMagnitude(target-bodyTransfer, MaximumThighTransferSpeed*bodyStep);
            Place(bodyTransfer);
            bodyTransfer = hips.localPosition-original;
        }
        else bodyTransfer = Vector3.zero;
        float lean = meet*chestHeight;
        chest.localRotation *= Quaternion.Euler(facing.z*(19f*lean-10f*yield),
            facing.x*meet*12f,-facing.x*(15f*lean-7f*yield));
        neck.localRotation *= Quaternion.Euler(3f*lean+13f*(1f-chestHeight)*meet,
            -facing.x*meet*6f,facing.x*4f*lean);
        if (local.y*scale >= 1f)
            FitUpperBodyContact(arriving ? bodyContactPoint : contactPoint,facing,
                Ease(-.075f,-.009f,elapsed)*(1f-Ease(.010f,.092f,elapsed)),chest,chestContactSamples);
        // Make space to take the ball on the ribs and counterbalance with
        // the opposite elbow as the shoulders give with the incoming ball.
        float open = Ease(-.23f,-.055f,elapsed)*(1f-Ease(.046f,.28f,elapsed));
        armTarget = new Vector3(12f*meet-9f*yield,(22f+12f*chestHeight)*open,-facing.x*7f*open);
    }
}
