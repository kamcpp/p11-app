using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Vexus.Viewer.World;

public sealed partial class MatchFeed
{
    /// <summary>A snapshot of this engine's World as the player's frame (v6 Phase 3): the engine's
    /// pitch x along the length, its y as Unity's z; the ball on the ground (2D football), its center
    /// one radius up; side A the home side.</summary>
    internal Frame FromVexus(StadiumSnapshot s)
    {
        const float BallRadius = .11f;
        sampled.epoch = 0;
        sampled.livePose = true;
        sampled.authoritativeBall = false;
        sampled.ballVerticalSpeed = 0f;
        sampled.ballCurvature = 0f;
        sampled.ballImpact = default;
        sampled.goalCrossing = default;
        sampled.goalScorer = -1;
        sampled.goalLeadSeconds = 0f;
        // (a World with the ball's height gives it, its center's; else the made-up arc over the ground: 3DF37)
        sampled.ball = s.BallHeightKnown
            ? new Vector3(s.BallX, Mathf.Max(BallRadius, s.BallZ), s.BallY)
            : new Vector3(s.BallX, BallRadius + BallLift(s), s.BallY);
        sampled.matchSeconds = s.SimMs / 1000f;
        sampled.lastCall = s.LastCall;
        sampled.lastCallAtMs = s.LastCallAtMs ?? -1;
        sampled.lastCallAge = s.LastCallAtMs is long called ? (s.SimMs - called) / 1000f : -1f;
        sampled.clockSeconds = s.PlayingMs / 1000f;
        sampled.stats = StatsOf(s);
        sampled.periodEnd = default;
        // (each period's end its own tick, the clock's where it stopped: half-time and full time each whistled once,
        // P11 todo 1.5.33)
        int stoppedAt = (int)(s.PlayingMs / 100);
        if (s.PlayMode == "half_time" || s.PlayMode == "period_end")
            sampled.periodEnd = new PeriodEnd { kind = PeriodEndKind.HalfTime, tick = stoppedAt };
        else if (s.PlayMode == "time_up" || s.PlayMode == "full_time")
            sampled.periodEnd = new PeriodEnd { kind = PeriodEndKind.FullTime, tick = stoppedAt };
        sampled.restart = default;
        var kind = RestartOf(s.RestartMode);
        if (kind != RestartKind.None)
            sampled.restart = new RestartState {
                kind = kind, team = s.RestartTeam == "B" ? 1 : 0, setup = true,
                point = new Vector3(s.BallX, 0f, s.BallY), offender = -1, victim = -1,
                // what stopped play and how long ago, as P11's frames carry them (P11 ADR-0368)
                cause = CauseOf(s.RestartCause),
                age = s.RestartStoppedMs is long stopped ? Mathf.Max(0f, (s.SimMs - stopped) / 1000f) : 0f,
                // the tick play stopped at, each restart's own: each whistled once (P11 todo 1.5.33)
                tick = s.RestartStoppedMs is long at ? (int)(at / 100) : 0,
            };
        sampled.homeScore = s.ScoreA;
        sampled.awayScore = s.ScoreB;
        sampled.homeName = s.NameA;
        sampled.awayName = s.NameB;
        sampled.homeTeamId = s.TeamIdA; sampled.awayTeamId = s.TeamIdB; sampled.fieldId = s.FieldId;
        sampled.homePrimary = s.PrimaryA; sampled.homeSecondary = s.SecondaryA;
        sampled.awayPrimary = s.PrimaryB; sampled.awaySecondary = s.SecondaryB;
        if (sampled.figures == null || sampled.figures.Length != s.Figures.Count)
            sampled.figures = new FigurePose[s.Figures.Count];
        for (int i = 0; i < s.Figures.Count; i++)
        {
            var f = s.Figures[i];
            sampled.figures[i] = new FigurePose
            {
                id = f.Id, name = f.Name, displayName = f.DisplayName, kind = f.Kind, team = f.Side == "A" ? 0 : f.Side == "B" ? 1 : -1,
                position = new Vector3(f.X, 0f, f.Y),
                velocity = new Vector3(f.Vx, 0f, f.Vy),
                facing = new Vector3(Mathf.Cos(f.Facing), 0f, Mathf.Sin(f.Facing)),
                stamina = f.Stamina,
                sign = f.Sign,
                saying = f.Id != null && s.Sayings.TryGetValue(f.Id, out var said) ? said : null,
            };
        }
        if (sampled.players == null || sampled.players.Length != s.Players.Count)
            sampled.players = new PlayerPose[s.Players.Count];
        for (int i = 0; i < s.Players.Count; i++)
        {
            var p = s.Players[i];
            sampled.players[i] = new PlayerPose {
                id = p.Id, name = p.Name ?? p.Number.ToString(), side = p.Side, displayName = p.DisplayName, team = p.Side == "B" ? 1 : 0, number = p.Number, keeper = p.Keeper,
                captain = p.Captain, cautioned = p.Cautioned, bot = p.Bot,
                position = new Vector3(p.X, 0f, p.Y),
                velocity = new Vector3(p.Vx, 0f, p.Vy),
                facing = new Vector3(Mathf.Cos(p.Facing), 0f, Mathf.Sin(p.Facing)),
                kickIn = -1f,
                contactAge = -1f,
                stamina = p.Stamina,
                condition = p.Condition,
                saying = p.Id != null && s.Sayings.TryGetValue(p.Id, out var words) ? words : null,
                tag = string.IsNullOrEmpty(p.Tag) ? null : p.Tag,
                looking = p.Look.HasValue,
                sitting = p.Sitting,
                lookDirection = p.Look is float look ? new Vector3(Mathf.Cos(look), 0f, Mathf.Sin(look)) : Vector3.zero,
            };
            ref var pose = ref sampled.players[i];
            // its contact as the viewers' layer stamps it (UP8): a tackle, a kick or a dribble's
            // tap, a cushion; the contact's place a foot's reach along its line
            var (contact, age, dir) = StadiumWorld.ContactOf(p, s.SimMs);
            if (contact != null)
            {
                var line = new Vector3(Mathf.Cos(dir), 0f, Mathf.Sin(dir));
                pose.contactKind = contact switch
                {
                    "tackle" => ContactKind.StandingTackle,
                    "slide" => ContactKind.SlideTackle,
                    "parry" => ContactKind.HandParry,
                    "header" => ContactKind.Header,
                    "kick" when p.KickCorner => ContactKind.CornerKick,
                    "tap" => ContactKind.DribbleTap,
                    "shot" => ContactKind.Shot,
                    "cushion" => ContactKind.Touch,
                    "deflection" => ContactKind.BodyDeflection,
                    "hold" => ContactKind.HandHold,
                    "throw_setup" => ContactKind.ThrowSetup,
                    "hand_release" => ContactKind.HandRelease,
                    "throw_in" => ContactKind.ThrowIn,
                    _ => ContactKind.FootRelease,
                };
                bool hands = contact == "hold" || contact == "throw_setup";
                pose.contactPassLofted = pose.contactKind == ContactKind.FootRelease && p.KickLofted;
                pose.cornerLofted = pose.contactKind == ContactKind.CornerKick && p.KickLofted;
                pose.contactAge = age;
                pose.contactPoint = hands ? sampled.ball : pose.position + line * .35f;
                if (p.KickOrigin is { } origin &&
                    (contact == "kick" || contact == "tap" || contact == "shot" || contact == "header"))
                    pose.contactPoint = LaunchPoint(origin);
                if (hands) pose.handPoint = sampled.ball;
                pose.kickDirection = line;
                pose.possession = contact != "tackle" && contact != "slide" && contact != "deflection" && contact != "parry";
            }
            if (p.Slid && p.TackledAtMs is long slide && slide <= s.SimMs && s.SimMs - slide < 1000)
                StageWorldSlide(ref pose, slide, s.SimMs, new Vector3(Mathf.Cos(p.TackleDir), 0f, Mathf.Sin(p.TackleDir)), sampled.ball, pose.position);
            // the ball it lost to a tackle (UP27's `lost_at_ms`)
            float lost = StadiumWorld.LostAgo(p, s.SimMs);
            if (lost >= 0f)
                pose.tackleLoss = new TackleLoss { valid = true, tick = Mathf.RoundToInt((sampled.matchSeconds - lost) * TickRate), age = lost, point = new Vector3(s.BallX, 0f, s.BallY) };
            // the kick still to come (its wind-up), from the versions buffered ahead; a corner's
            // while a corner waits
            float kickIn = StadiumWorld.KickIn(p, s.SimMs);
            if (kickIn >= 0f)
            {
                var line = new Vector3(Mathf.Cos(p.NextKickDir), 0f, Mathf.Sin(p.NextKickDir));
                bool corner = p.NextKickCorner ||
                    (string.IsNullOrEmpty(p.NextKickKind) && s.RestartMode == "corner_kick" && s.PlayMode != "play_on");
                if (corner) pose.cornerLofted = p.NextKickLofted;
                pose.upcomingPassLofted = !corner && p.NextKickLofted;
                pose.upcomingKick = corner ? ContactKind.CornerKick : StadiumWorld.KickKindOf(p.NextKickKind, p.NextKickPower) switch
                {
                    "shot" => ContactKind.Shot,
                    // A planned dribble already has a swing and support foot.
                    "tap" when p.NextKickKind == "dribble" => ContactKind.None,
                    "tap" => ContactKind.DribbleTap,
                    "header" => ContactKind.Header,
                    _ => ContactKind.FootRelease,
                };
                pose.kickIn = kickIn;
                pose.kickPoint = p.NextKickOrigin is { } mark ? LaunchPoint(mark) : new Vector3(s.BallX, 0f, s.BallY);
                pose.kickDirection = line;
                pose.kickSamplePosition = pose.position;
                pose.kickSampleFacing = pose.facing;
                if (p.NextKickStance is { } stance)
                {
                    pose.kickSamplePosition = new Vector3(stance.x, 0f, stance.y);
                    pose.kickSampleFacing = new Vector3(Mathf.Cos(stance.facing), 0f, Mathf.Sin(stance.facing));
                }
            }
        }
        if (vexus != null)
        {
            EaseFormationStop(s, vexus.BufferedFrames);
            PreviewWorldHands(s, vexus.BufferedFrames);
            PreviewWorldContacts(s, vexus.BufferedFrames);
        }
        return sampled;
    }

    // Ease the final return to formation when the assigned mark starts
    // moving back towards a sprinting player. Use buffered positions only.
    void EaseFormationStop(StadiumSnapshot now, IReadOnlyList<StadiumSnapshot> buffer)
    {
        if (buffer.Count < 2) return;
        for (int n = 0; n < 2 && n+1 < buffer.Count; n++)
        {
            var a = buffer[n];
            var b = buffer[n+1];
            float offset = (now.SimMs-a.SimMs)*.001f;
            float dt = (b.SimMs-a.SimMs)*.001f;
            if (Mathf.Abs(offset) >= .10f || dt <= 0f) continue;
            bool formation = a.RestartCause == "goal" && a.RestartMode == "kick_off" && b.RestartMode == "kick_off";
            for (int i = 0; i < now.Players.Count; i++)
            {
                ref var pose = ref sampled.players[i];
                int first = WorldIndex(a,i,pose.id);
                int next = WorldIndex(b,i,pose.id);
                if (first < 0 || next < 0) continue;
                var p = a.Players[first];
                var q = b.Players[next];
                var leading = new Vector3(p.Vx,0,p.Vy);
                var following = new Vector3(q.X-p.X,0,q.Y-p.Y)/dt;
                // Also brake a fast off-ball reversal. Leave the playing
                // area around a touch and any referee placement alone.
                if (!formation && (pose.placed || p.Keeper || leading.sqrMagnitude > 144f ||
                    following.sqrMagnitude > 144f || (leading-following).sqrMagnitude < 64f ||
                    (p.X-a.BallX)*(p.X-a.BallX)+(p.Y-a.BallY)*(p.Y-a.BallY) < 16f)) continue;
                pose.position += FormationBrake(leading, following, offset);
            }
        }
    }

    public static Vector3 FormationBrake(Vector3 incoming, Vector3 outgoing, float offset)
    {
        if ((incoming - outgoing).sqrMagnitude < 42.25f ||
            Vector3.Dot(incoming, outgoing) > 0f) return Vector3.zero;
        // Correct a linear join over one tick on either side. The offset
        // and its slope both vanish where it meets the original track.
        const float window = .10f;
        float weight = Mathf.Clamp01(1f - Mathf.Abs(offset) / window);
        return (outgoing - incoming) * (.25f * window * weight * weight);
    }

    // Keep launch marks in world space. The feed already advances the
    // ball on the release tick, so it is too late to start a wind-up there.
    void PreviewWorldHands(StadiumSnapshot now, IReadOnlyList<StadiumSnapshot> buffer)
    {
        bool restart = now.RestartMode == "throw_in";
        for (int i = 0; i < now.Players.Count; i++)
        {
            var body = now.Players[i];
            ref var pose = ref sampled.players[i];
            if (body.HandMark is { } mark &&
                (pose.contactKind == ContactKind.HandParry || pose.contactKind == ContactKind.ThrowIn ||
                 pose.contactKind == ContactKind.HandRelease))
            {
                pose.contactPoint = LaunchPoint((mark.x,mark.y,mark.height));
                pose.kickDirection = new Vector3(mark.vx,0,mark.vy).normalized;
            }
            if (!body.Keeper && !restart) continue;
            for (int j = 0; j < buffer.Count; j++)
            {
                var next = buffer[j];
                long ms = next.SimMs - now.SimMs;
                if (ms <= 0) continue;
                if (ms > (body.Keeper ? 360 : 1350)) break;
                int index = WorldIndex(next,i,body.Id);
                if (index < 0) break;
                var future = next.Players[index];
                var kind = future.ParriedAtMs == next.SimMs ? ContactKind.HandParry :
                    future.ReleasedAtMs == next.SimMs && future.ReleasedThrowIn ? ContactKind.ThrowIn :
                    future.Holds && !body.Holds ? ContactKind.HandHold :
                    body.Holds && !future.Holds && future.HandMark.HasValue ? ContactKind.HandRelease :
                    ContactKind.None;
                if (kind == ContactKind.None) continue;
                pose.handIn = ms * .001f;
                pose.upcomingHand = kind;
                pose.handPoint = new Vector3(next.BallX,Mathf.Max(.11f,next.BallZ),next.BallY);
                if (kind == ContactKind.ThrowIn)
                {
                    Vector3 lane = new Vector3(next.BallVx,0,next.BallVy).normalized;
                    if (lane.sqrMagnitude < .5f) lane = next.BallY < 0 ? Vector3.forward : Vector3.back;
                    pose.kickDirection = lane;
                    var stance = new Vector3(future.X,0,future.Y);
                    pose.handPoint = stance;
                    // Coast into the mark and brake over the final step.
                    // A fixed-time blend compounds the runner's incoming speed.
                    float remaining = Mathf.Max(0f,pose.handIn-.535f);
                    // Leave room for sideways motion as the approach turns
                    // towards the touchline, then take the final step straight.
                    float travel = 11.6f*(remaining < .18f ? remaining*remaining/.36f : remaining-.09f)
                        - .65f*Mathf.Max(0f,remaining-.32f);
                    var toStart = pose.position-stance;
                    // Bound the extra ground covered if a late packet only
                    // gives us part of the approach.
                    float lead = Mathf.Min(toStart.magnitude, 4.10f*(1.35f-pose.handIn));
                    pose.position = stance+Vector3.ClampMagnitude(toStart,
                        ThrowApproachDistance(toStart.magnitude, travel, lead));
                    float blend = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.04f,.535f,pose.handIn));
                    pose.facing = Vector3.Slerp(pose.facing,lane,blend);
                    pose.velocity *= Mathf.Clamp01(remaining/.18f);
                    if (pose.handIn <= .45f)
                    {
                        pose.contactKind = ContactKind.ThrowSetup;
                        pose.contactAge = .45f-pose.handIn;
                        pose.contactPoint = stance;
                        pose.possession = true;
                    }
                }
                break;
            }
        }
    }

    // Round off the handover from the incoming run to the throw-in
    // approach. A hard minimum switches the runner's speed in one frame.
    public static float ThrowApproachDistance(float distance, float travel, float lead)
    {
        float approach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.6f, 2.4f, travel));
        float remaining = travel * (1f - .09f * approach);
        float width = Mathf.Min(1.05f, Mathf.Min(lead, remaining));
        float overlap = Mathf.Max(0f, width - Mathf.Abs(distance - remaining));
        float blend = width > .0001f ? overlap * overlap / (4f * width) : 0f;
        return Mathf.Max(distance - lead, Mathf.Min(distance, remaining) - blend);
    }

    static Vector3 LaunchPoint((float x, float y, float height) mark) =>
        new Vector3(mark.x, Mathf.Max(.11f, mark.height), mark.y);

    // P11 stamps contacts in milliseconds. Use only confirmed actions from
    // the existing playback buffer, with no change to the stream playhead.
    void PreviewWorldContacts(StadiumSnapshot now, IReadOnlyList<StadiumSnapshot> buffer)
    {
        if (now.PlayMode != "play_on") return;
        for (int j = 0; j < buffer.Count; j++)
        {
            var next = buffer[j];
            if (next.SimMs <= now.SimMs) continue;
            // On the first stopped frame preview the challenge and any
            // confirmed touch of the last live ball, never a restart kick.
            bool whistle = next.PlayMode != now.PlayMode;
            if (next.SimMs > now.SimMs + 500 || (whistle &&
                (next.RestartCause != "foul" || next.RestartStoppedMs != next.SimMs))) break;
            for (int i = 0; i < next.Players.Count; i++)
            {
                var body = next.Players[i];
                if (body.Keeper || body.Id == null) continue;
                long at = Math.Max(body.TackledAtMs ?? -1, Math.Max(body.KickedAtMs ?? -1, body.CushionedAtMs ?? -1));
                bool lastTap = body.KickedAtMs == at && at < next.SimMs &&
                    body.KickKind == "dribble" && body.KickOrigin.HasValue;
                if (at <= now.SimMs || at > next.SimMs || (whistle && body.TackledAtMs != at && !lastTap)) continue;
                int index = WorldIndex(now, i, body.Id);
                if (index < 0 || sampled.players[index].placed) continue;
                ref var pose = ref sampled.players[index];
                int tick = Mathf.RoundToInt(at * .001f * TickRate);
                float lead = tick / TickRate - sampled.matchSeconds;
                if (lead <= 0f || lead > .39f) continue;
                var velocity = new Vector3(body.Vx, 0f, body.Vy);
                var root = new Vector3(body.X, 0f, body.Y) - velocity * ((next.SimMs - at) * .001f);
                if ((root - pose.position).sqrMagnitude > 25f) continue;
                bool tackle = body.TackledAtMs == at;
                float angle = tackle ? body.TackleDir : body.KickDir;
                var line = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var cue = new TouchPreview {
                    tick = tick, remaining = lead, playerPosition = root, playerVelocity = velocity,
                    point = root + line * .35f + Vector3.up * .11f
                };
                if (tackle)
                {
                    if (body.Slid) StageWorldSlide(ref pose, at, now.SimMs, line,
                        new Vector3(next.BallX, Mathf.Max(.11f, next.BallZ), next.BallY), root);
                    else if (lead <= StandingTackleLead && pose.tacklePreview.remaining == 0f)
                    {
                        if (next.SimMs == at)
                            AimStandingTackle(ref cue, buffer, j, i, line, now.SimMs);
                        pose.tacklePreview = cue;
                    }
                }
                else if (body.KickedAtMs == at)
                {
                    string kind = StadiumWorld.KickKindOf(body.KickKind, body.KickPower);
                    if (kind == "tap" && lead <= .22f && pose.dribblePreview.remaining == 0f &&
                        pose.knockOnPreview.remaining == 0f)
                    {
                        var actor = now.Players[index];
                        if (body.KickOrigin is { } mark) cue.point = LaunchPoint(mark);
                        if (actor.NextKnockOn && actor.NextKickAtMs == at) pose.knockOnPreview = cue;
                        else pose.dribblePreview = cue;
                    }
                    if (kind == "header" && lead <= .35f && pose.headerIn == 0f)
                    {
                        pose.headerIn = lead;
                        pose.headerPoint = body.KickOrigin is { } header ? LaunchPoint(header) :
                            root + line * .15f + Vector3.up *
                            (next.BallHeightKnown ? Mathf.Clamp(next.BallZ, 1.45f, 2.45f) : 1.85f);
                        PreviewAerialContest(null, null, index, 0, lead, pose.headerPoint, next);
                    }
                }
                else if (pose.controlPreview.remaining == 0f)
                {
                    // A cushion has no kick direction. Use the actual ball
                    // at reception only if it is within the runner's reach.
                    var ball = new Vector3(next.BallX, next.BallHeightKnown ? Mathf.Max(.11f, next.BallZ) : .11f, next.BallY);
                    if ((ball - root).sqrMagnitude > 1.21f) continue;
                    if (ball.y > .405f)
                    {
                        if (lead <= .24f && pose.bodyIn == 0f) { pose.bodyPoint = ball; pose.bodyIn = lead; }
                        continue;
                    }
                    cue.point = ball;
                    pose.nextTouchIn = lead;
                    pose.controlPreview = cue;
                    if (velocity.sqrMagnitude >= 20.25f) pose.touchPreview = cue;
                }
            }
        }
    }

    static void AimStandingTackle(ref TouchPreview cue, IReadOnlyList<StadiumSnapshot> buffer,
        int frame, int index, Vector3 line, long nowMs)
    {
        var hit = buffer[frame];
        // For a live clearance the defender can lunge past the
        // standing reach. On a whistle preserve the shorter foul pose.
        float reach = hit.RestartCause == "foul" ? 1.1f : 1.24f;
        var ball = new Vector3(hit.BallX, Mathf.Max(.11f, hit.BallZ), hit.BallY);
        if ((ball - cue.playerPosition).sqrMagnitude <= reach * reach)
        {
            cue.point = ball;
            return;
        }

        // A clearance can already be leaving the defender on the stamped frame.
        // Recover the last reachable point without retiming the match event.
        if (frame == 0) return;
        var prior = buffer[frame - 1];
        // The ball can be placed for a free kick on the whistle. Aim
        // the challenge at the last live ball, never the restart spot.
        bool whistle = hit.RestartCause == "foul" && hit.RestartStoppedMs == hit.SimMs;
        if (prior.SimMs != hit.SimMs - 100 || prior.SimMs <= nowMs || (!whistle && prior.PlayMode != hit.PlayMode) ||
            !prior.HasBall || prior.BallZ > .44f) return;
        int defender = WorldIndex(prior, index, hit.Players[index].Id);
        if (defender < 0) return;
        var player = prior.Players[defender];
        var root = new Vector3(player.X, 0f, player.Y);
        var mark = new Vector3(prior.BallX, Mathf.Max(.11f, prior.BallZ), prior.BallY);
        if ((mark - root).sqrMagnitude > reach * reach || Vector3.Dot(mark - root, line) <= 0f) return;
        cue.point = mark;
        cue.playerPosition = root;
        cue.playerVelocity = new Vector3(player.Vx, 0f, player.Vy);
        cue.tackleAdvance = (hit.SimMs - prior.SimMs) * .001f;
    }

    static int WorldIndex(StadiumSnapshot world, int hint, string id)
    {
        if (hint < world.Players.Count && world.Players[hint].Id == id) return hint;
        for (int i = 0; i < world.Players.Count; i++)
            if (world.Players[i].Id == id) return i;
        return -1;
    }

    // Only the contact instant is stamped. Start the descent seven pose
    // ticks earlier and allow the same player time to rise after the slide.
    static void StageWorldSlide(ref PlayerPose pose, long at, long now, Vector3 line, Vector3 ball, Vector3 root)
    {
        if (pose.slideTackle.valid || pose.slideIn > 0f || pose.placed) return;
        const int load = 7, duration = 34;
        float age = (now - at) * .001f;
        float sinceStart = age + load / TickRate;
        if (sinceStart < 0f) { pose.slideIn = -sinceStart; return; }
        if (sinceStart >= duration / TickRate) return;
        int contact = Mathf.RoundToInt(at * .001f * TickRate);
        pose.slideTackle = new SlideTackleState {
            valid = true, startTick = contact - load, contactTick = contact, endTick = contact - load + duration,
            direction = line, age = sinceStart, duration = duration / TickRate, contactAge = age,
            contactPosition = root, hasContactPosition = true,
            contactPoint = (ball - root).sqrMagnitude <= 1.2f * 1.2f ? ball : root + line * .8f + Vector3.up * .11f
        };
    }

    /// <summary>What stopped play, as P11's frames name it (P11 ADR-0368), as the player's cause.</summary>
    internal static RestartCause CauseOf(string cause) => cause switch
    {
        "foul" => RestartCause.ContactFoul,
        "offside" => RestartCause.Offside,
        "second_touch" => RestartCause.DoubleTouch,
        "keeper_handling" => RestartCause.KeeperHandling,
        "keeper_holding" => RestartCause.KeeperHolding,
        "goal" => RestartCause.Goal,
        "ball_out" => RestartCause.BallOut,
        _ => RestartCause.None,
    };

    /// <summary>The engine's restart (its `records.restart.mode`) as the player's kind.</summary>
    internal static RestartKind RestartOf(string mode) => mode switch
    {
        "kick_off" => RestartKind.Kickoff,
        "throw_in" => RestartKind.ThrowIn,
        "goal_kick" => RestartKind.GoalKick,
        "corner_kick" => RestartKind.Corner,
        "free_kick" or "direct_free_kick" => RestartKind.Direct,
        "indirect_free_kick" => RestartKind.Indirect,
        "penalty_kick" => RestartKind.Penalty,
        _ => RestartKind.None,
    };
}
