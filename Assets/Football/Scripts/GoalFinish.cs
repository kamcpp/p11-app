using System;
using UnityEngine;

/// <summary>Completes a scored shot during the stationary kickoff in the match feed.</summary>
public sealed class GoalFinish
{
    const float Radius = .11f;
    readonly float goalLine;
    readonly KeeperCollection handling = new KeeperCollection();
    readonly GoalNetResponse[] nets;
    readonly MatchFeed.Frame shotFrame = new MatchFeed.Frame();
    MatchFeed.Frame observedFrame;
    MatchFeed.PlayerPose[] approach;

    bool observed, following;
    int lastSource, lastEpoch, lastHome, lastAway;
    float lastTime;
    Vector3 lastBall, incoming;

    float startTime, contactTime, reactionTime, strength, impactFreedom, clock, approachTime = -1f;
    Vector3 origin, launch, impact, normal;
    GoalNetResponse hitNet;
    bool wave, rollingFinish;

    // A save is cued by an actual shot and an approaching goal-mouth crossing.
    // The animation can therefore also play for saved and narrowly missed shots.
    float recentShotTime = -100f, attemptedShot = -100f, diveStart = -100f;
    float diveCancelledAt = -1f;
    int attackerTeam, keeperIndex = -1, setKeeperIndex = -1, preparingKeeper = -1;
    int lastShooter = -1, scorer = -1, scoringTeam;
    int celebrationScorer = -1;
    int supportingRunner = -1;
    Vector3 celebrationLane;
    Vector3 diveToward, diveOrigin, diveVelocity;
    float handHeight, diveAimHeight, diveArrival, diveRange, preparationTime;
    int defendingEnd;

    public GoalFinish(Transform stadium, float length)
    {
        goalLine = length * .5f;
        nets = stadium.GetComponentsInChildren<GoalNetResponse>();
    }

    public int FeaturedScorer => following && clock - startTime >= .48f &&
        scorer >= 0 && scorer < shotFrame.players.Length && shotFrame.players[scorer].team == scoringTeam ? scorer : -1;
    public Vector3 CelebrationFacing => celebrationLane;

    public MatchFeed.Frame Present(MatchFeed.Frame raw, int source)
    {
        observedFrame = raw;
        float now = raw.matchSeconds;
        clock = now + raw.goalLeadSeconds;
        float dt = now - lastTime;
        bool jump = !observed || source != lastSource || dt < 0 || dt > .30f ||
            raw.homeScore < lastHome || raw.awayScore < lastAway ||
            raw.homeScore + raw.awayScore > lastHome + lastAway + 1;
        if (jump)
        {
            Clear();
        }
        else if (raw.epoch != lastEpoch)
        {
            following = raw.homeScore + raw.awayScore == lastHome + lastAway + 1 &&
                (following || StartFinish(raw,raw.homeScore > lastHome ? 0 : 1));
            if (!following)
            {
                // A corner award and its setup both advance the feed epoch.
                // Neither cancels a keeper's dive at the same end of the pitch.
                bool recovering = raw.restart.kind == MatchFeed.RestartKind.Corner &&
                    keeperIndex >= 0 && clock - diveStart < FootballerVisual.DiveDuration;
                if (!recovering) Clear();
            }
        }
        else if (!following && dt > .0001f)
        {
            incoming = (raw.ball - lastBall) / dt;
            if (raw.authoritativeBall) incoming.y = raw.ballVerticalSpeed;
            ObserveShot(raw);
            RefineDiveAim(raw,dt);
        }
        ReadShotPreparation(raw);

        var entry = raw.goalCrossing;
        if (!following && !jump && raw.goalLeadSeconds > 0f && entry.Valid && entry.team >= 0 && clock >= entry.time)
            following = StartFinish(raw,entry.team);

        if (following)
        {
            if (raw.goalScorer > 0 && raw.goalScorer <= raw.players.Length)
                scorer = raw.goalScorer - 1;
            // Yield on the first moving sample so the kickoff stays visible.
            // Physical-goal recordings allow the ball and the players more time to settle.
            float moved = raw.ball.x * raw.ball.x + raw.ball.z * raw.ball.z;
            float finishTime = raw.restart.cause == MatchFeed.RestartCause.Goal ? 3.58f :
                raw.authoritativeBall ? 1.10f : .93f;
            if ((raw.epoch != shotFrame.epoch && moved > .04f) || clock - startTime > finishTime)
            {
                following = false;
                keeperIndex = -1;
            }
        }

        UpdateNet(clock);
        MatchFeed.Frame result;
        if (following)
        {
            result = Follow(raw);
        }
        else
        {
            if (approach == null || approach.Length != raw.players.Length)
                approach = new MatchFeed.PlayerPose[raw.players.Length];
            // Only the final few meters can seed a finish. No copying on midfield play.
            if (Mathf.Abs(raw.ball.x) > goalLine - 7f)
            {
                Array.Copy(raw.players, approach, approach.Length);
                approachTime = now;
            }
            if (raw.goalLeadSeconds > 0 && (entry.Valid || incoming.sqrMagnitude > 4f) &&
                Mathf.Abs(raw.ball.x) > goalLine - 6f)
            {
                // The next feed packet already confirms the goal. Continue through
                // the sub-ticks before it instead of freezing short of the line.
                if (shotFrame.players == null || shotFrame.players.Length != raw.players.Length)
                    shotFrame.players = new MatchFeed.PlayerPose[raw.players.Length];
                float lead = raw.goalLeadSeconds;
                shotFrame.epoch = raw.epoch;
                if (entry.Valid)
                {
                    float span = Mathf.Max(0f,entry.time-now);
                    float share = Mathf.InverseLerp(0f,span,lead);
                    shotFrame.ball = Vector3.Lerp(raw.ball,entry.point,share);
                    if (raw.ball.y > Radius+.004f || entry.point.y > Radius+.004f)
                        shotFrame.ball.y += 4.905f * lead * Mathf.Max(0f,span-lead);
                }
                else
                {
                    shotFrame.ball = raw.ball + incoming * (lead * (1f - .13f * lead));
                    shotFrame.ball.y = Mathf.Max(Radius, raw.ball.y + incoming.y * lead - 4.905f * lead * lead);
                }
                ContinueApproach(raw, lead, now + lead);
                result = shotFrame;
            }
            else result = raw;
        }

        lastTime = now;
        lastBall = raw.ball;
        lastSource = source;
        lastEpoch = raw.epoch;
        lastHome = raw.homeScore;
        lastAway = raw.awayScore;
        observed = true;
        int activeDive = clock-diveStart < FootballerVisual.DiveDuration ? keeperIndex : -1;
        if (raw.authoritativeBall && activeDive >= 0)
        {
            var keeper = raw.players[activeDive];
            if (diveCancelledAt < 0f && (keeper.upcomingHand == MatchFeed.ContactKind.HandHold ||
                keeper.contactKind == MatchFeed.ContactKind.HandHold)) diveCancelledAt = clock;
            if (diveCancelledAt >= 0f && clock-diveCancelledAt >= .14f)
                activeDive = keeperIndex = -1;
        }
        return handling.Present(result,source,activeDive);
    }

    void Clear()
    {
        following = wave = false;
        if (hitNet) hitNet.Rest();
        hitNet = null;
        incoming = Vector3.zero;
        approachTime = -1f;
        recentShotTime = attemptedShot = diveStart = -100f;
        diveCancelledAt = -1f;
        keeperIndex = setKeeperIndex = lastShooter = scorer = preparingKeeper = -1;
        celebrationScorer = -1;
        supportingRunner = -1;
        celebrationLane = Vector3.zero;
    }

    void ReadShotPreparation(MatchFeed.Frame frame)
    {
        preparingKeeper = -1;
        if (following) return;
        float soonest = .34f;
        for (int i = 0; i < frame.players.Length; i++)
        {
            var striker = frame.players[i];
            if (striker.upcomingKick != MatchFeed.ContactKind.Shot || striker.kickIn < 0f || striker.kickIn >= soonest ||
                Mathf.Abs(striker.kickPoint.x) < goalLine - 34f) continue;
            int end = striker.kickPoint.x >= 0f ? 1 : -1;
            if (striker.kickDirection.x * end < .25f) continue;
            for (int k = 0; k < frame.players.Length; k++)
            {
                var keeper = frame.players[k];
                if (!keeper.keeper || keeper.team == striker.team || keeper.possession ||
                    keeper.position.x * end < goalLine - 16f) continue;
                preparingKeeper = k;
                soonest = striker.kickIn;
            }
        }
        preparationTime = -soonest;
    }

    void ObserveShot(MatchFeed.Frame raw)
    {
        for (int i = 0; i < raw.players.Length; i++)
        {
            var player = raw.players[i];
            if (player.contactKind != MatchFeed.ContactKind.Shot || player.contactAge < 0) continue;
            float time = raw.matchSeconds - player.contactAge;
            if (time > recentShotTime + .02f)
            {
                recentShotTime = time;
                attackerTeam = player.team;
                lastShooter = i;
                setKeeperIndex = -1;
                for (int k = 0; k < raw.players.Length; k++)
                    if (raw.players[k].keeper && raw.players[k].team != attackerTeam)
                        setKeeperIndex = k;
            }
        }
        if (lastShooter >= 0 && raw.matchSeconds - recentShotTime < 2f)
        {
            for (int i = 0; i < raw.players.Length; i++)
            {
                var p = raw.players[i];
                if (p.contactAge >= 0 && p.contactKind != MatchFeed.ContactKind.None &&
                    p.contactKind != MatchFeed.ContactKind.Shot &&
                    raw.matchSeconds - p.contactAge > recentShotTime + .035f)
                {
                    // The last kick alone cannot establish a scorer after a deflection.
                    lastShooter = -1;
                    break;
                }
            }
        }
        if (raw.matchSeconds - recentShotTime > 1.25f || recentShotTime <= attemptedShot + .015f ||
            raw.matchSeconds - diveStart < .36f ||
            Mathf.Abs(incoming.x) < 6 || Mathf.Abs(raw.ball.x) < goalLine - 18f)
            return;
        int side = raw.ball.x > 0 ? 1 : -1;
        if (incoming.x * side < 0) return;
        float toLine = (side * goalLine - raw.ball.x) / incoming.x;
        float atLine = raw.ball.z + toLine * incoming.z;
        if (toLine < 0 || Mathf.Abs(atLine) > 4.3f) return;
        for (int i = 0; i < raw.players.Length; i++)
        {
            var gk = raw.players[i];
            if (!gk.keeper || gk.team == attackerTeam || gk.possession || gk.position.x * side < goalLine - 12f) continue;
            bool confirmed = gk.upcomingHand != MatchFeed.ContactKind.None && gk.handIn > 0f;
            float arrival = confirmed ? gk.handIn : (gk.position.x - raw.ball.x) / incoming.x;
            if (arrival < -.045f || arrival > .30f) continue;
            // A confirmed catch uses the collection's footwork. Leave a little
            // room for the next packet to confirm it before committing to a dive.
            if (gk.contactKind == MatchFeed.ContactKind.HandHold ||
                gk.upcomingHand == MatchFeed.ContactKind.HandHold ||
                (raw.authoritativeBall && !confirmed && arrival > .22f)) continue;
            var crossing = raw.ball + incoming * arrival;
            crossing.y = Mathf.Max(Radius, crossing.y - 4.905f * arrival * arrival);
            if (confirmed) crossing = gk.handPoint;
            float offset = crossing.z - (gk.position.z + gk.velocity.z * Mathf.Max(arrival, 0) * .45f);
            if (Mathf.Abs(offset) < .41f || Mathf.Abs(offset) > 3.4f || crossing.y > 2.6f) continue;
            keeperIndex = i;
            attemptedShot = recentShotTime;
            diveStart = raw.matchSeconds;
            diveCancelledAt = -1f;
            defendingEnd = side;
            diveToward = Vector3.forward * Mathf.Sign(offset);
            handHeight = diveAimHeight = Mathf.Clamp(crossing.y + .10f, .20f, 1.80f);
            diveOrigin = gk.position;
            diveVelocity = gk.velocity;
            diveArrival = Mathf.Clamp(arrival,.145f,.30f);
            diveRange = Mathf.Abs(crossing.z-gk.position.z);
            return;
        }
    }

    void RefineDiveAim(MatchFeed.Frame raw, float dt)
    {
        if (keeperIndex < 0 || recentShotTime != attemptedShot || raw.players[keeperIndex].possession ||
            incoming.x * defendingEnd < 6f || raw.matchSeconds - diveStart > .26f)
            return;

        // The first recognized packet sometimes still lies on the pitch before
        // a rising shot is visible. Read later heights with the same goal-plane
        // projection. Only the gloves track this correction, never the push.
        float arrival = (diveOrigin.x - raw.ball.x) / incoming.x;
        if (arrival <= 0f || arrival > .30f) return;
        float estimate = raw.ball.y + incoming.y * arrival - 4.905f * arrival * arrival;
        float target = Mathf.Clamp(estimate+.075f,handHeight,Mathf.Min(1.8f,handHeight+.285f));
        diveAimHeight = Mathf.Lerp(diveAimHeight,target,1f-Mathf.Exp(-18f*dt));
    }

    /// <summary>Apply immediately before FootballerVisual.Pose.</summary>
    public void SetKeeperReaction(int index, FootballerVisual actor)
    {
        handling.SetPose(index,actor);
        var sample = observedFrame.players[index];
        if (sample.keeper) actor.SetHandPreview(sample.upcomingHand,sample.handPoint,sample.handIn);
        float shotAge = index == preparingKeeper ? preparationTime : index == setKeeperIndex ? clock - recentShotTime : -1f;
        float diveWeight = diveCancelledAt < 0f ? 1f :
            1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01((clock-diveCancelledAt)/.14f));
        actor.SetGoalAttempt(diveToward, defendingEnd, handHeight, diveAimHeight, diveOrigin, diveVelocity, diveArrival, diveRange,
            index == keeperIndex ? clock - diveStart : -1f, shotAge, diveWeight);
    }

    /// <summary>Layer the first reaction to a confirmed goal over the final drifting stride.</summary>
    public void PoseReaction(int index, FootballerVisual actor)
    {
        if (!following) return;
        float age = clock - reactionTime;
        if (age <= 0f) return;
        var player = shotFrame.players[index];
        if (player.keeper || (player.position - impact).sqrMagnitude > 30f * 30f) return;
        bool won = player.team == scoringTeam;
        if (index != scorer) age -= .10f + .043f*(index%5);
        Vector3 gazePoint = won && scorer >= 0 && index != scorer ? shotFrame.players[scorer].position : impact;
        actor.ReactToGoal(won, index == scorer, gazePoint, age);
    }

    bool StartFinish(MatchFeed.Frame raw,int team)
    {
        var evidence = raw.goalCrossing;
        bool exact = evidence.Valid && Mathf.Abs(clock-evidence.time) < .15f;
        Vector3 ball = exact ? evidence.point : lastBall;
        Vector3 velocity = exact ? evidence.velocity : incoming;
        int side = ball.x < 0 ? -1 : 1;
        if (approach == null || approachTime < 0f || lastTime-approachTime > .15f || Mathf.Abs(ball.x) < goalLine - 6f ||
            Mathf.Abs(ball.z) > 5f || velocity.x * side < (exact ? .03f : 4f)) return false;
        GoalNetResponse net = null;
        foreach (var candidate in nets)
            if (candidate && candidate.Side == side) { net = candidate; break; }
        if (!net) return false;

        if (hitNet) hitNet.Rest();
        hitNet = net;
        origin = ball;
        launch = velocity;
        startTime = exact ? evidence.time : lastTime;
        rollingFinish = exact && origin.y < Radius+.012f && Mathf.Abs(launch.y) < .13f;
        float toLine = Mathf.Max(0, (side * goalLine - origin.x) / launch.x);
        var entry = Flight(toLine);
        if (Mathf.Abs(entry.z) > net.HalfWidth + .08f || entry.y > net.Height + Radius) return false;

        // Find the first contact with the sloping back panel, side panel or roof.
        // This also handles low shots that enter the mouth and brush the side netting.
        float lo = toLine, hi = lo + (exact ? .93f : .75f);
        wave = FabricClearance(Flight(hi),out _) <= 0f;
        if (!wave && !exact) return false;
        if (wave)
        {
            for (int step = 0; step < 13; step++)
            {
                float mid = (lo + hi) * .5f;
                if (FabricClearance(Flight(mid), out _) > 0) lo = mid;
                else hi = mid;
            }
            contactTime = (lo + hi) * .5f;
            impact = Flight(contactTime);
            if (FabricClearance(impact, out normal) > .015f) return false;
            // The front, base and corner ties constrain the same points in the vertex
            // shader. Scale the ball's compression to the cloth available at this hit.
            Vector3 knot = impact + normal * Radius;
            float along = knot.x * side - goalLine;
            float baseTie = SmoothRange(.025f, .14f, knot.y);
            float mouthTie = SmoothRange(.015f, .50f, along);
            float top = SmoothRange(net.Height - .55f, net.Height, knot.y);
            float corner = SmoothRange(net.HalfWidth - .40f, net.HalfWidth, Mathf.Abs(knot.z));
            impactFreedom = baseTie * mouthTie * (1f - top * corner);
            float push = Vector3.Dot(launch,normal);
            strength = exact ? Mathf.Lerp(.12f,.60f,Mathf.InverseLerp(1.7f,22f,push)) :
                Mathf.Lerp(.30f,.60f,Mathf.InverseLerp(5f,22f,push));
        }
        else
        {
            contactTime = float.PositiveInfinity;
            impact = origin;
        }
        reactionTime = startTime + (exact ? .07f : contactTime);
        scoringTeam = team;
        scorer = raw.goalScorer > 0 ? raw.goalScorer - 1 :
            attackerTeam == scoringTeam && raw.matchSeconds - recentShotTime < 2f ? lastShooter : -1;
        celebrationScorer = -1;
        supportingRunner = -1;
        celebrationLane = Vector3.zero;
        if (shotFrame.players == null || shotFrame.players.Length != approach.Length)
            shotFrame.players = new MatchFeed.PlayerPose[approach.Length];
        // Keep the approach epoch until the return to center. The director will
        // reset interpolation and planted feet once, on the actual camera cut.
        shotFrame.epoch = lastEpoch;
        return true;
    }

    static float SmoothRange(float from, float to, float value)
    {
        return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, value));
    }

    Vector3 Flight(float t)
    {
        if (rollingFinish)
        {
            var rolling = origin + launch * ((1f - Mathf.Exp(-.65f*t)) / .65f);
            rolling.y = Radius;
            return rolling;
        }
        var point = origin + launch * (t * (1f - .13f * t));
        point.y = Mathf.Max(Radius, origin.y + launch.y * t - 4.905f * t * t);
        return point;
    }

    float FabricClearance(Vector3 center, out Vector3 surfaceNormal)
    {
        float h = Mathf.Clamp01(center.y / hitNet.Height);
        float cross = Mathf.Clamp(center.z / hitNet.HalfWidth, -1, 1);
        float depth = Mathf.Lerp(hitNet.Back, hitNet.Back * .78f, h) +
            .10f * (1f - cross * cross) * Mathf.Sin(h * Mathf.PI);
        float along = center.x * hitNet.Side - goalLine;
        float gap = depth - along - Radius;
        surfaceNormal = Vector3.right * hitNet.Side;
        float sideGap = hitNet.HalfWidth - Mathf.Abs(center.z) - Radius -
            .035f * Mathf.Sin(h * Mathf.PI) * Mathf.Clamp01(along / hitNet.Back);
        if (sideGap < gap)
        {
            gap = sideGap;
            surfaceNormal = Vector3.forward * Mathf.Sign(center.z);
        }
        float roofGap = hitNet.Height - center.y - Radius -
            .075f * (1f - cross * cross) * Mathf.Clamp01(along / hitNet.Back);
        if (roofGap < gap)
        {
            gap = roofGap;
            surfaceNormal = Vector3.up;
        }
        return gap;
    }

    MatchFeed.Frame Follow(MatchFeed.Frame raw)
    {
        float t = clock - startTime;
        shotFrame.ball = Flight(Mathf.Min(t, contactTime));
        if (t >= contactTime)
        {
            float age = t - contactTime;
            float recoil = Mathf.Sin(18.5f * age) * Mathf.Exp(-6.2f * age) * strength * impactFreedom;
            // Once the ball loses contact the net continues to ring independently.
            const float release = Mathf.PI / 18.5f;
            if (age > release) recoil = -.17f * (1f - Mathf.Exp(-5.2f * (age - release)));
            var slide = Vector3.ProjectOnPlane(launch, normal) * .018f * (1f - Mathf.Exp(-12f * age));
            shotFrame.ball = impact + normal * recoil + slide;
            shotFrame.ball.y = Mathf.Max(Radius, shotFrame.ball.y - 4.905f * age * age);
        }
        ContinueApproach(raw, Mathf.Max(0f,clock-approachTime), clock);
        return shotFrame;
    }

    void ContinueApproach(MatchFeed.Frame raw, float t, float displayTime)
    {
        float damping = Mathf.Exp(-5.5f * t);
        float inertia = (1f - damping) / 5.5f;
        for (int i = 0; i < approach.Length; i++)
        {
            var p = approach[i];
            p.position += p.velocity * inertia;
            p.velocity *= damping;
            p.possession = false;
            p.contactKind = MatchFeed.ContactKind.None;
            p.contactAge = -1;
            p.contact = p.shot = 0;
            p.upcomingKick = MatchFeed.ContactKind.None;
            p.upcomingHand = MatchFeed.ContactKind.None;
            p.bodyIn = 0f;
            if (p.slideTackle.valid)
            {
                p.slideTackle.age += t;
                if (p.slideTackle.HasContact) p.slideTackle.contactAge += t;
                if (p.slideTackle.age >= p.slideTackle.duration) p.slideTackle = default;
            }
            shotFrame.players[i] = p;
        }
        if (following && scorer >= 0 && scorer < approach.Length &&
            approach[scorer].team == scoringTeam && !approach[scorer].keeper &&
            raw.restart.cause == MatchFeed.RestartCause.Goal)
            ShowGoalAftermath(scorer);
        shotFrame.homeScore = raw.homeScore;
        shotFrame.awayScore = raw.awayScore;
        shotFrame.homeName = raw.homeName;
        shotFrame.awayName = raw.awayName;
        shotFrame.matchSeconds = displayTime;
        shotFrame.clockSeconds = raw.clockSeconds;
        shotFrame.stats = raw.stats;
        shotFrame.periodEnd = raw.periodEnd;
        shotFrame.authoritativeBall = raw.authoritativeBall;
        shotFrame.ballVerticalSpeed = incoming.y;
        shotFrame.ballImpact = default;
        shotFrame.restart = raw.restart;
        shotFrame.goalScorer = raw.goalScorer;
    }

    void ShowGoalAftermath(int index)
    {
        if (celebrationScorer != index)
        {
            celebrationScorer = index;
            supportingRunner = -1;
            float away = -Mathf.Sign(impact.x);
            var left = new Vector3(away,0f,-.48f).normalized;
            var right = new Vector3(away,0f,.48f).normalized;
            Vector3 start = approach[index].position;
            celebrationLane = Clearance(start,left,index) >= Clearance(start,right,index) ? left : right;
            float nearest = 7f * 7f;
            for (int i = 0; i < approach.Length; i++)
            {
                var teammate = approach[i];
                if (i == index || teammate.team != scoringTeam || teammate.keeper) continue;
                float distance = (teammate.position-start).sqrMagnitude;
                if (distance <= 1.3f || distance >= nearest) continue;
                supportingRunner = i;
                nearest = distance;
            }
        }

        float age = clock - reactionTime;
        const float runDistance = 2.65f;
        ref var player = ref shotFrame.players[index];
        // Bring the chest round first, then let the existing locomotion rig
        // carry the scorer through a few grounded steps in the dead-ball shot.
        AddReactionSteps(ref player,celebrationLane,runDistance,age,.56f,2.94f);
        Vector3 destination = approach[index].position + celebrationLane*runDistance;

        for (int i = 0; i < approach.Length; i++)
        {
            if (i == index || approach[i].keeper) continue;
            Vector3 start = approach[i].position;
            Vector3 direction;
            float travel;
            if (i == supportingRunner)
            {
                var towardScorer = Vector3.ProjectOnPlane(destination-start,Vector3.up);
                direction = towardScorer.normalized;
                travel = Mathf.Min(1.65f,Mathf.Max(0f,towardScorer.magnitude-1.20f));
            }
            else
            {
                if (approach[i].team == scoringTeam || (start-impact).sqrMagnitude > 13f*13f) continue;
                float away = -Mathf.Sign(impact.x);
                float side = start.z >= destination.z ? 1f : -1f;
                direction = new Vector3(away,0f,.76f*side).normalized;
                travel = .91f+.11f*(i%3);
            }
            travel = ClearReactionSteps(i,start,direction,travel,destination);
            if (travel < .38f) continue;
            float delay = .90f + .085f*(i%4);
            AddReactionSteps(ref shotFrame.players[i],direction,travel,age,delay,3.31f);
        }
    }

    static void AddReactionSteps(ref MatchFeed.PlayerPose player,Vector3 direction,float metres,
        float age,float start,float end)
    {
        float t = Mathf.InverseLerp(start,end,age);
        player.facing = Vector3.Slerp(player.facing,direction,SmoothRange(start-.34f,start+.23f,age));
        player.position += direction*(metres*t*t*(3f-2f*t));
        player.velocity += direction*(metres*6f*t*(1f-t)/(end-start));
    }

    float ClearReactionSteps(int subject,Vector3 start,Vector3 direction,float metres,Vector3 scorerDestination)
    {
        float FirstApproach(Vector3 other,float distance)
        {
            Vector3 offset = Vector3.ProjectOnPlane(other-start,Vector3.up);
            float along = Vector3.Dot(offset,direction);
            if (along <= 0f || along >= distance+.88f) return distance;
            float sideSquared = (offset-direction*along).sqrMagnitude;
            return sideSquared >= .88f*.88f ? distance :
                Mathf.Clamp(along-Mathf.Sqrt(.88f*.88f-sideSquared),0f,distance);
        }

        for (int i = 0; i < approach.Length; i++)
            if (i != subject)
                metres = FirstApproach(approach[i].position+approach[i].velocity/5.5f,metres);
        return FirstApproach(scorerDestination,metres);
    }

    float Clearance(Vector3 start,Vector3 direction,int subject)
    {
        float score = 1.8f;
        for (int i = 0; i < approach.Length; i++)
        {
            if (i == subject) continue;
            var offset = approach[i].position-start;
            float along = Vector3.Dot(offset,direction);
            if (along <= .14f || along > 3.2f) continue;
            var separation = offset-direction*along;
            score = Mathf.Min(score,separation.magnitude+.13f*along);
        }
        return score;
    }

    void UpdateNet(float now)
    {
        if (!wave || !hitNet) return;
        float age = now - (startTime + contactTime);
        if (age < 0) return;
        if (age > 1.1f)
        {
            hitNet.Rest();
            wave = false;
        }
        else
        {
            hitNet.Displace(impact + normal * Radius, normal, age, strength);
        }
    }
}
