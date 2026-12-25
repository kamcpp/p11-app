using UnityEngine;

/// <summary>Turns the ball panels from flight curvature and travel in the match feed.</summary>
internal sealed class MatchBallSpin
{
    const float Radius = PitchBall.Radius;
    const float GripRate = 26f;
    const float MaxFlightCurvature = .016f;
    const float MaxSideSpin = 30f; // Radians per second, just under five revolutions.
    Vector3 spin, heldFacing;
    int holder = -1;
    bool airborne, settling;

    public Vector3 Advance(Vector3 travel, float height, float curvature, float dt, bool cut,
        int heldBy, Vector3 facing, MatchFeed.ContactKind launch, Vector3 strikerFacing)
    {
        if (cut)
        {
            spin = Vector3.zero;
            airborne = settling = false;
            holder = heldBy;
            heldFacing = facing;
            return Vector3.zero;
        }
        if (dt <= .00001f) return Vector3.zero;

        if (heldBy >= 0)
        {
            // The panels turn with the player while the ball is secured in the gloves.
            float yaw = heldBy == holder ? Mathf.Atan2(Vector3.Cross(heldFacing,facing).y,
                Vector3.Dot(heldFacing,facing)) : 0f;
            holder = heldBy;
            heldFacing = facing;
            spin = Vector3.zero;
            airborne = settling = false;
            return Vector3.up * yaw;
        }

        bool fromHands = holder >= 0;
        holder = -1;
        Vector3 lane = travel;
        lane.y = 0f;
        Vector3 rolling = Vector3.Cross(Vector3.up,lane) / (Radius*dt);
        // Packet heights are rounded to centimetres. Enter a flight only when the
        // ball has visibly lifted, but keep its spin until the shell reaches turf.
        bool offTurf = height > Radius + (airborne ? .009f : .023f);
        if (offTurf)
        {
            if (curvature != 0f)
            {
                // Positive curvature bends toward +Z from +X, around Unity's down axis.
                float sideSpin = Mathf.Clamp(curvature / MaxFlightCurvature, -1f, 1f) * MaxSideSpin;
                spin = Vector3.ClampMagnitude(rolling * .14f, 18f) + Vector3.down * sideSpin;
            }
            else if (!airborne)
            {
                if (settling && launch == MatchFeed.ContactKind.None)
                    spin *= .79f; // A short second hop carries the residual rotation.
                else if (launch == MatchFeed.ContactKind.ThrowIn)
                    spin = Vector3.ClampMagnitude(rolling * -.17f,24f);
                else if (fromHands || launch == MatchFeed.ContactKind.HandRelease)
                    spin = Vector3.ClampMagnitude(rolling * .25f,34f);
                else
                {
                    // The rollout sets the dominant axis. A strike across the body
                    // adds a little side spin without inferring a change to the lane.
                    float across = Vector3.Cross(strikerFacing,lane.normalized).y;
                    spin = Vector3.ClampMagnitude(rolling * .25f,52f) +
                        Vector3.up * (across * Mathf.Min(8f,lane.magnitude / dt * .32f));
                }
            }
            airborne = true;
            settling = false;
            return spin*dt;
        }

        settling |= airborne;
        airborne = false;
        if (!settling)
        {
            spin = rolling;
            return rolling*dt;
        }
        // The first turf contact does not instantly replace aerial angular velocity
        // with no-slip rolling. Integrate the short exponential grip transition.
        float decay = Mathf.Exp(-GripRate*dt);
        Vector3 excess = spin - rolling;
        spin = rolling + excess*decay;
        settling = (spin - rolling).sqrMagnitude > .0001f;
        return rolling*dt + excess*((1f-decay)/GripRate);
    }
}
