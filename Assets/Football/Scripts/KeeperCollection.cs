using System;
using UnityEngine;

internal struct KeeperGatherPose
{
    public Vector3 ball, facing, stance, delivery;
    public float weight, bend, transfer, releaseAge, sideReach, deliverySide;
    public float claimHeight, claimAge;
    public bool highCatch;
}

/// <summary>Stages the approach to a rolling ball and the keeper's confirmed hand possession.</summary>
internal sealed class KeeperCollection
{
    readonly MatchFeed.Frame adjusted = new MatchFeed.Frame();
    KeeperGatherPose pose;
    int nextKeeper = -1, gathering = -1, releasing = -1, previousHolder = -1, previousSource, previousEpoch;
    float previousTime = -1f, acquiredAt, releasedAt, firstHeight, releaseHeight, releaseLift;
    float initialSet, releaseBend, deliverySide;
    Vector3 previousBall, groundVelocity, catchOffset, stance, incomingFacing, delivery, releasePoint;
    bool lowReturn;
    int reaching = -1;
    float reachBegan, reachAt, reachUntil, reachSide, heldSide, catchBend;
    Vector3 reachFacing, reachStance;

    public MatchFeed.Frame Present(MatchFeed.Frame frame, int source, int activeDive)
    {
        float now = frame.matchSeconds, dt = now - previousTime;
        bool cut = previousTime < 0f || source != previousSource || frame.epoch != previousEpoch ||
            dt < 0f || dt > .30f;
        int holder = -1;
        bool loose = true;
        for (int i = 0; i < frame.players.Length; i++)
        {
            var p = frame.players[i];
            if (p.possession) loose = false;
            if (p.keeper && p.contactKind == MatchFeed.ContactKind.HandHold) holder = i;
        }
        if (activeDive >= 0 && reaching == activeDive) reaching = -1;
        if (cut)
        {
            gathering = releasing = nextKeeper = reaching = -1;
            reachSide = heldSide = 0f;
            pose = default;
            groundVelocity = Vector3.zero;
        }
        else if (holder != previousHolder)
        {
            releasing = -1;
            bool high = frame.authoritativeBall && holder >= 0 && frame.players[holder].handPoint.y >= .68f;
            if (holder >= 0 && (high || previousBall.y < frame.ball.y - .14f) &&
                (previousBall - frame.players[holder].position).sqrMagnitude < 2.5f * 2.5f)
            {
                var keeper = frame.players[holder];
                gathering = holder;
                acquiredAt = now;
                heldSide = nextKeeper == holder ? pose.sideReach : reaching == holder && now <= reachUntil ? reachSide : 0f;
                catchBend = heldSide == 0f ? 1f : pose.bend;
                initialSet = nextKeeper == holder ? pose.weight : 0f;
                if (initialSet < .02f)
                {
                    stance = keeper.position;
                    incomingFacing = heldSide == 0f ? keeper.facing : reachFacing;
                }
                else
                {
                    stance = pose.stance;
                    incomingFacing = pose.facing;
                }
                bool exact = frame.authoritativeBall && keeper.handPoint.y >= .1f;
                var caught = exact ? keeper.handPoint : previousBall + groundVelocity * dt;
                firstHeight = Mathf.Max(.11f,caught.y);
                catchOffset = Vector3.ClampMagnitude(Planar(caught-frame.ball),exact ? .83f : .20f);
                delivery = keeper.facing;
                deliverySide = 0f;
            }
            else if (gathering >= 0)
            {
                var former = frame.players[gathering];
                if (former.contactKind == MatchFeed.ContactKind.HandRelease)
                {
                    releasing = gathering;
                    releasedAt = now - former.contactAge;
                    float held = Mathf.Max(0f,releasedAt - acquiredAt);
                    float rise = Lift(held);
                    releaseBend = GatherBend(held,rise);
                    lowReturn = held < .43f && firstHeight < .55f;
                    releaseHeight = Mathf.Lerp(firstHeight,former.contactPoint.y,rise);
                    releaseLift = Mathf.Clamp((Lift(held + .005f) - Lift(held - .005f)) *
                        (former.contactPoint.y - firstHeight) / .01f, 0f, 2.1f);
                    releasePoint = former.contactPoint;
                    if (!frame.authoritativeBall) releasePoint.y = releaseHeight;
                    AimDelivery(former.kickDirection,dt);
                }
                gathering = -1;
            }
        }

        var ball = frame.ball;
        bool shape = false;
        if (gathering >= 0 && holder == gathering)
        {
            var p = frame.players[holder];
            float age = now - acquiredAt, rise = Lift(age);
            nextKeeper = gathering;
            bool punt = frame.authoritativeBall && p.upcomingKick == MatchFeed.ContactKind.FootRelease && p.kickIn >= 0f;
            float transfer = 0f;
            if (p.kickDirection.sqrMagnitude > .5f)
            {
                AimDelivery(p.kickDirection,dt);
                if (!punt) transfer = 1f - Range(0f,frame.authoritativeBall && firstHeight >= .68f ? .28f : .18f,p.kickIn);
            }
            Vector3 across = Vector3.Cross(Vector3.up,incomingFacing);
            float hand = deliverySide == 0f ? 1f : deliverySide;
            float draw = Mathf.Sin(transfer * Mathf.PI);
            float cushion = Mathf.Sin(Mathf.PI * Range(0f,.23f,age));
            bool high = frame.authoritativeBall && firstHeight >= .68f;
            ball += catchOffset * (1f - Range(0f,high ? .29f : .15f,age)) - incomingFacing * (.073f*cushion) +
                (across * (hand * .105f) - delivery * .095f) * (draw * draw);
            ball.y = Mathf.Lerp(firstHeight,ball.y,rise);
            Vector3 gloveTarget = ball;
            float gloveWeight = Mathf.Lerp(initialSet,1f,Range(0f,.055f,age));
            if (punt)
            {
                const float freeFall = .245f;
                float timeFalling = Mathf.Max(0f,freeFall - p.kickIn);
                var dropPoint = p.kickPoint + Vector3.up * (4.905f * freeFall * freeFall);
                gloveTarget = Vector3.Lerp(ball,dropPoint,1f-Range(freeFall,.345f,p.kickIn));
                ball = timeFalling > 0f ? dropPoint - Vector3.up * (4.905f*timeFalling*timeFalling) : gloveTarget;
                // After the ball drops away, the gloves stay at the drop point
                // while the planted pass motion takes the weight.
                gloveWeight *= Mathf.Lerp(.03f,1f,Range(.08f,freeFall,p.kickIn));
            }
            else if (frame.authoritativeBall && p.kickIn >= 0f && p.kickPoint.y > .1f)
            {
                ball = Vector3.Lerp(ball,p.kickPoint,1f - Range(0f,.13f,p.kickIn));
                gloveTarget = ball;
            }
            pose = new KeeperGatherPose {
                ball = gloveTarget, facing = incomingFacing, stance = stance, delivery = delivery,
                weight = gloveWeight,
                bend = GatherBend(age,rise), transfer = transfer, releaseAge = -1f, sideReach = heldSide,
                highCatch = high, deliverySide = deliverySide, claimHeight = firstHeight, claimAge = age
            };
            shape = true;
        }
        else if (releasing >= 0 && now - releasedAt < .75f && !InterveningContact(frame,now))
        {
            float age = Mathf.Max(0f,now - releasedAt);
            var p = frame.players[releasing];
            if (p.kickDirection.sqrMagnitude > .5f) AimDelivery(p.kickDirection,dt);
            else if (age > .045f && age < .18f)
            {
                var outflow = Planar(ball - p.position);
                if (outflow.sqrMagnitude > .14f) AimDelivery(outflow.normalized,dt);
            }
            if (lowReturn && !frame.authoritativeBall)
            {
                // An immediate outlet cannot be raised to chest height first.
                // Bowl from the actual height of the gloves, then skip onto the turf.
                float hit = (releaseLift + Mathf.Sqrt(releaseLift * releaseLift +
                    19.62f * Mathf.Max(0f,releaseHeight - .11f))) / 9.81f;
                float after = age - hit;
                float hop = Mathf.Clamp01(after / .16f);
                ball.y = after < 0f ? releaseHeight + releaseLift * age - 4.905f * age * age :
                    .11f + .045f * Mathf.Sin(Mathf.PI * hop);
                // The wire projection moves the last held ball in front of
                // the torso and resumes free integration at the body center.
                // Align those first centimeters with the actual pass lane.
                var flat = Planar(ball-releasePoint);
                var offset = delivery * flat.magnitude - flat;
                ball += offset * (1f - Range(.055f,.25f,age));
            }
            else if (!frame.authoritativeBall)
                ball.y -= (1.04f - releaseHeight) * (1f - Range(0f,.19f,age));
            nextKeeper = releasing;
            pose = new KeeperGatherPose {
                ball = releasePoint, stance = stance, facing = incomingFacing, delivery = delivery,
                weight = 1f - Range(.24f,.54f,age), bend = releaseBend * (1f - Range(.09f,.48f,age)),
                transfer = 1f, releaseAge = age, sideReach = heldSide,
                highCatch = frame.authoritativeBall && firstHeight >= .68f, deliverySide = deliverySide,
                claimAge = now - acquiredAt
            };
            shape = true;
        }
        else if (cut || dt > .0001f)
        {
            var prior = pose;
            int priorKeeper = nextKeeper;
            releasing = nextKeeper = -1;
            pose = default;
            if (!cut)
            {
                groundVelocity = Planar(ball - previousBall) / dt;
                if (!PrepareConfirmed(frame,groundVelocity,prior,priorKeeper) && loose && ball.y < .68f)
                {
                    Prepare(frame,groundVelocity,now,activeDive);
                    if (nextKeeper >= 0)
                    {
                        float blend = 1f-Mathf.Exp(-24f*dt);
                        pose.weight = Mathf.Lerp(priorKeeper == nextKeeper ? prior.weight : 0f,pose.weight,blend);
                        pose.bend = Mathf.Lerp(priorKeeper == nextKeeper ? prior.bend : 0f,pose.bend,blend);
                    }
                }
            }
            if (!cut && nextKeeper < 0 && priorKeeper >= 0 && prior.weight > .015f)
            {
                // An opponent touch can invalidate the ball adjustment without
                // invalidating the keeper's movement in that same frame.
                nextKeeper = priorKeeper;
                pose = prior;
                pose.weight *= Mathf.Exp(-19f*dt);
                if (pose.releaseAge >= 0f) pose.releaseAge += dt;
            }
        }

        previousTime = now;
        previousSource = source;
        previousEpoch = frame.epoch;
        previousHolder = holder;
        previousBall = frame.ball;
        if (!shape) return frame;
        if (adjusted.players == null || adjusted.players.Length != frame.players.Length)
            adjusted.players = new MatchFeed.PlayerPose[frame.players.Length];
        Array.Copy(frame.players,adjusted.players,frame.players.Length);
        adjusted.livePose = frame.livePose;
        adjusted.ball = ball;
        adjusted.matchSeconds = now;
        adjusted.clockSeconds = frame.clockSeconds;
        adjusted.stats = frame.stats;
        adjusted.periodEnd = frame.periodEnd;
        adjusted.epoch = frame.epoch;
        adjusted.goalLeadSeconds = frame.goalLeadSeconds;
        adjusted.authoritativeBall = frame.authoritativeBall;
        adjusted.ballVerticalSpeed = frame.ballVerticalSpeed;
        adjusted.ballImpact = frame.ballImpact;
        adjusted.goalCrossing = frame.goalCrossing;
        adjusted.goalScorer = frame.goalScorer;
        adjusted.restart = frame.restart;
        adjusted.homeName = frame.homeName;
        adjusted.awayName = frame.awayName;
        adjusted.homeScore = frame.homeScore;
        adjusted.awayScore = frame.awayScore;
        if (holder >= 0) adjusted.players[holder].contactPoint = ball;
        if (releasing >= 0) adjusted.players[releasing].contactPoint = releasePoint;
        return adjusted;
    }

    bool InterveningContact(MatchFeed.Frame frame, float now)
    {
        for (int i=0; i<frame.players.Length; i++)
        {
            var p = frame.players[i];
            if (i != releasing && p.contactKind != MatchFeed.ContactKind.None &&
                now - p.contactAge > releasedAt + .03f) return true;
        }
        return false;
    }

    static Vector3 Planar(Vector3 value) { value.y = 0f; return value; }
    static float Range(float lo,float hi,float value) =>
        Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(lo,hi,value));
    static float Lift(float age) => Range(.040f,.64f,age);
    float GatherBend(float age,float rise)
    {
        if(heldSide!=0f)
            return Mathf.Lerp(catchBend,1f,Range(0f,.12f,age)) * (1f - rise);
        // Keep the knees flexed as the gloves lift a low catch. The ball
        // has its own lift curve and the outlet still uses the feed clock.
        float low=1f-Range(.34f,.65f,firstHeight);
        return 1f-Mathf.Lerp(rise,Range(.13f,.79f,age),low);
    }

    void AimDelivery(Vector3 direction,float dt)
    {
        if (direction.sqrMagnitude <= .5f) return;
        direction.Normalize();
        if (deliverySide == 0f)
            deliverySide = Vector3.Dot(direction,Vector3.Cross(Vector3.up,incomingFacing)) < -.035f ? -1f : 1f;
        delivery = Vector3.Slerp(delivery,direction,1f-Mathf.Exp(-19f*dt));
    }

    bool PrepareConfirmed(MatchFeed.Frame frame,Vector3 speed,KeeperGatherPose prior,int priorKeeper)
    {
        if (!frame.authoritativeBall) return false;
        for (int i = 0; i < frame.players.Length; i++)
        {
            var keeper = frame.players[i];
            if (!keeper.keeper || keeper.upcomingHand != MatchFeed.ContactKind.HandHold || keeper.handIn <= 0f)
                continue;
            bool high = keeper.handPoint.y >= .68f;
            bool same = priorKeeper == i && prior.highCatch == high && prior.weight > .04f;
            incomingFacing = same ? prior.facing : speed.sqrMagnitude > 9f ? -speed.normalized : keeper.facing;
            stance = same ? prior.stance : keeper.position + keeper.velocity * Mathf.Min(.23f,keeper.handIn*.76f);
            var across = Vector3.Cross(Vector3.up,incomingFacing);
            float edge = Vector3.Dot(keeper.handPoint-stance,across);
            float side = !high && Mathf.Abs(edge) > .50f ? edge : 0f;
            if (same) side = prior.sideReach;
            float set = 1f-Range(.018f,.28f,keeper.handIn);
            nextKeeper = i;
            pose = new KeeperGatherPose { ball = keeper.handPoint, facing = incomingFacing,
                stance = stance, delivery = incomingFacing, weight = set, bend = high ? 0f : set,
                releaseAge = -1f, sideReach = side, highCatch = high,
                claimHeight = keeper.handPoint.y, claimAge = -keeper.handIn };
            return true;
        }
        return false;
    }

    void Prepare(MatchFeed.Frame frame, Vector3 ballSpeed, float now, int activeDive)
    {
        if (reaching >= 0 && now <= reachUntil)
        {
            StageLateralSave(frame,now);
            return;
        }
        if (ballSpeed.sqrMagnitude < 9f) return;
        for (int i = 0; i < frame.players.Length; i++)
        {
            var p = frame.players[i];
            if (!p.keeper || Mathf.Abs(p.position.x) < 36f || Mathf.Abs(p.position.z) > 20f) continue;
            Vector3 offset = Planar(frame.ball - p.position);
            if (offset.sqrMagnitude > 7f*7f) continue;
            Vector3 relative = ballSpeed - p.velocity;
            float arrival = -Vector3.Dot(offset,relative) / Mathf.Max(.01f,relative.sqrMagnitude);
            if (arrival < -.035f || arrival > .46f) continue;
            Vector3 crossing = offset + relative * Mathf.Max(0f,arrival);
            if (crossing.sqrMagnitude > 1.1f * 1.1f) continue;
            float set = (1f - Range(.035f,.46f,arrival)) * (1f - Range(.56f,1.10f,crossing.magnitude));
            incomingFacing = -ballSpeed.normalized;
            var transverse = Vector3.Cross(Vector3.up,incomingFacing);
            float edge = Vector3.Dot(crossing,transverse);
            // Read a wide low ball before the wire starts interpolating toward
            // possession. The later hand cue confirms the save.
            if (i != activeDive && frame.ball.y < .36f && ballSpeed.sqrMagnitude > 64f &&
                arrival > .078f && arrival < .31f && Mathf.Abs(edge) > .49f)
            {
                reachFacing = incomingFacing;
                reachSide = edge;
                reaching = i;
                reachBegan = now;
                reachAt = now + arrival;
                reachUntil = reachAt + .203f;
                reachStance = p.position + p.velocity * Mathf.Clamp(arrival*.76f,0f,.23f);
                StageLateralSave(frame,now);
                return;
            }
            // A braking step finishes ahead of the root. Both anchors are thereafter
            // fixed in world space by the rig when it commits to the collection.
            stance = p.position + p.velocity * Mathf.Clamp(arrival*.76f,0f,.23f);
            Vector3 reach = Vector3.ClampMagnitude(crossing + incomingFacing * .33f,.49f);
            Vector3 aim = p.position + reach + Vector3.up * Mathf.Max(.12f,frame.ball.y);
            nextKeeper = i;
            pose = new KeeperGatherPose { ball = aim, facing = incomingFacing, stance = stance,
                delivery = incomingFacing, weight = set, bend = set, releaseAge = -1f };
            return;
        }
    }

    void StageLateralSave(MatchFeed.Frame frame,float now)
    {
        var keeper = frame.players[reaching];
        var side = Vector3.Cross(Vector3.up,reachFacing);
        Vector3 contact = reachStance + reachFacing*.29f +
            side*Mathf.Clamp(reachSide,-.73f,.73f);
        float enter = Range(0f,.15f,now - reachBegan);
        float meet = 1f - Range(.032f,.31f,reachAt - now);
        float recover = 1f - Range(reachAt + .098f,reachUntil,now);
        float set = enter * meet * recover;
        var nearBall = keeper.position + Vector3.ClampMagnitude(Planar(frame.ball-keeper.position),.80f);
        contact = Vector3.Lerp(contact,nearBall,meet*.91f);
        contact.y = Mathf.Max(.116f,frame.ball.y);
        nextKeeper = reaching;
        stance = reachStance;
        incomingFacing = reachFacing;
        pose = new KeeperGatherPose { ball = contact, facing = reachFacing, stance = reachStance,
            delivery = reachFacing, weight = set, bend = set, releaseAge = -1f, sideReach = reachSide };
    }

    public void SetPose(int index, FootballerVisual actor) => actor.SetCollection(index == nextKeeper ? pose : default);
}
