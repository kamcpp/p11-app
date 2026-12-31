using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public enum MatchLook { Original, RealisticDaylight, BlueHour }

/// <summary>Pitch-space camera operators and the stadium lighting rig.</summary>
public sealed class MatchPresentation : MonoBehaviour
{
    /// <summary>The watcher's zoom on the camera's own framing (kam, 2026-12-09: "also add zoom in
    /// and zoom out with mouse scroll"): below 1 nearer, above farther; a third to one and a half.</summary>
    public float ZoomTarget { get; private set; } = 1f;
    float userZoom = 1f, userZoomVelocity;
    public const float ZoomNearest = .35f, ZoomFarthest = 1.5f;

    /// <summary>One turn of the wheel's notches: up farther, down nearer (kam: "the mouse wheel zoom in and zoom out
    /// must be reversed").</summary>
    public void Zoom(float notches)
    {
        if (Mathf.Abs(notches) < 1e-3f) return;
        ZoomTarget = Mathf.Clamp(ZoomTarget * Mathf.Pow(.88f, -notches), ZoomNearest, ZoomFarthest);
    }

    /// <summary>Nearer (under 1) or farther (over 1) by a factor: two fingers' pinch on a phone.</summary>
    public void ZoomBy(float factor) => ZoomTarget = Mathf.Clamp(ZoomTarget * factor, ZoomNearest, ZoomFarthest);

    /// <summary>Back to the camera's own framing, angle and place.</summary>
    public void ResetZoom() { ZoomTarget = 1f; orbitYaw = orbitPitch = 0f; userPan = Vector3.zero; }

    /// <summary>How far above the seats' treads under it the watcher's camera stays at least, meters.</summary>
    public const float SeatClearance = 1.6f;

    /// <summary>The watcher's own move of the camera (and what it looks at), meters, kept on the camera's framing.</summary>
    Vector3 userPan;

    /// <summary>A drag with the right button (pixels): the camera moves in the screen's plane the way the pointer goes
    /// (kam: "right click drag moves the camera in x-y plane, so if draged upward, camera moves upward"): across the
    /// screen sideways along the ground, up the screen upward; the bowl's limits applied where the camera is placed.</summary>
    public void Pan(Vector2 drag)
    {
        if (MatchCamera == null || drag.sqrMagnitude < 1e-4f) return;
        var t = MatchCamera.transform;
        var right = Vector3.ProjectOnPlane(t.right, Vector3.up).normalized;
        // (a pixel's width where the camera looks, so the view keeps pace with the pointer)
        float distance = Mathf.Max(1f, Vector3.Distance(t.position, sightLine));
        float perPixel = 2f * distance * Mathf.Tan(MatchCamera.fieldOfView * .5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
        userPan += (right * drag.x + Vector3.up * drag.y) * perPixel;
    }

    /// <summary>How far back the main camera stands, as a share of its own distance (1 as built);
    /// the launch's `-vexusCameraBack f`, 1 to 2.</summary>
    public static readonly float CameraBack = ReadCameraBack();
    /// <summary>The main camera's height above what it looks at, as a share of its own (1 as built);
    /// the launch's `-vexusCameraHeight f`, a third to 1.</summary>
    public static readonly float CameraHeight = ReadFlag("-vexusCameraHeight", 1f, .33f, 1f);
    /// <summary>How much more of the pitch the main camera's lens takes in than as built, its place
    /// kept (kam, 2026-12-09: "by default show the camera wider, like TV camera showing
    /// football"): 1.35 by default, about 40 to 55 m across a 16:9 frame where it was 30 to 40;
    /// the launch's `-vexusCameraWide f`, 1 to 2.</summary>
    public static readonly float CameraWide = ReadFlag("-vexusCameraWide", 1.35f, 1f, 2f);
    static float ReadFlag(string name, float fallback, float lo, float hi)
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == name && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var f)) return Mathf.Clamp(f, lo, hi);
        return fallback;
    }
    static float ReadCameraBack()
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "-vexusCameraBack" && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var f)) return Mathf.Clamp(f, 1f, 2f);
        return 1f;
    }

    float orbitYaw, orbitPitch;

    /// <summary>A drag of the mouse (pixels): across turns the camera about what it looks at, up
    /// and down tilts it.</summary>
    public void Orbit(Vector2 drag)
    {
        orbitYaw = Mathf.Repeat(orbitYaw + drag.x * .25f + 180f, 360f) - 180f;
        orbitPitch = Mathf.Clamp(orbitPitch - drag.y * .2f, -25f, 60f);
    }

    public Camera MatchCamera { get; private set; }
    public int CurrentView { get; private set; }

    float pitchLength;
    float pitchWidth;
    bool cutPending = true;
    bool hasSample;
    float railAngle, railAngleVelocity;
    int goalEnd = 1, goalSide = -1;
    int railSide = -1;
    int foregroundSide;
    float railOffset, railOffsetVelocity;
    bool directorEnabled;
    float lastCutAt = -1f, lastDirectedTime = -1f;
    int lastDirectedScore = -1;
    bool waitingForRestart;
    public bool DirectorEnabled => directorEnabled;
    public bool KeyboardControls { get; set; } = true;
    Vector3 filteredTravel;
    Vector3 subject;
    Vector3 subjectVelocity;
    Vector3 carriageVelocity;
    Vector3 aimVelocity;
    Vector3 sightLine;
    float zoomVelocity;
    float deliveryAge;
    bool settlingDelivery;
    bool FollowHighBall => !IsNight || BlueHour;
    bool wasFoulShot, wasCelebrationShot, wasCornerReaction;
    Vector3 foulEyeOffset, celebrationEyeOffset;
    public bool IncidentCloseup => wasFoulShot || wasCelebrationShot || wasCornerReaction;
    PresentationLens lens;
    StadiumLighting lighting;

    public void Initialize(float length, float width)
    {
        if (MatchCamera != null) return;
        pitchLength = length;
        pitchWidth = width;
        MatchCamera = Camera.main;
        if (MatchCamera == null)
        {
            var cameraObject = new GameObject("Match camera");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.tag = "MainCamera";
            MatchCamera = cameraObject.AddComponent<Camera>();
        }

        MatchCamera.nearClipPlane = 0.12f;
        MatchCamera.farClipPlane = 480f;
        MatchCamera.clearFlags = CameraClearFlags.Skybox;
        MatchCamera.backgroundColor = new Color(.24f, .29f, .40f);
        MatchCamera.allowHDR = true;
        MatchCamera.allowMSAA = true;
        MatchCamera.useOcclusionCulling = false;
        if (!MatchCamera.TryGetComponent(out lens))
            lens = MatchCamera.gameObject.AddComponent<PresentationLens>();

        lighting = gameObject.AddComponent<StadiumLighting>();
        lighting.Initialize();
        MatchQuality.Draw(MatchCamera);
        directorEnabled = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-footballDirector");
        SetView(0);
    }

    public bool IsNight => lighting.Night;
    public void SetNight(bool active) => lighting.SetNight(active);
    public MatchLook Look { get; private set; }
    public bool BlueHour => Look == MatchLook.BlueHour;
    internal void SetLook(MatchLook look)
    {
        if (BlueHour != (look == MatchLook.BlueHour)) cutPending = true;
        Look = look;
        lighting.SetLook(look);
        lens.SetDaylightContacts(look == MatchLook.RealisticDaylight);
    }
    public void CaptureGroundReflection() => lighting.CaptureGroundReflection(pitchLength,pitchWidth);

    void Update()
    {
        if (!KeyboardControls) return;
#if ENABLE_INPUT_SYSTEM
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.dKey.wasPressedThisFrame) ToggleDirector();
        if (keyboard.nKey.wasPressedThisFrame && Look == MatchLook.Original) SetNight(!IsNight);
        if (keyboard.digit1Key.wasPressedThisFrame) SelectCamera(0);
        else if (keyboard.digit2Key.wasPressedThisFrame) SelectCamera(1);
        else if (keyboard.digit3Key.wasPressedThisFrame) SelectCamera(2);
        else if (keyboard.digit4Key.wasPressedThisFrame) SelectCamera(3);
        else if (keyboard.digit5Key.wasPressedThisFrame) SelectCamera(4);
        else if (keyboard.cKey.wasPressedThisFrame) SelectCamera((CurrentView + 1) % 5);
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.D)) ToggleDirector();
        if (Input.GetKeyDown(KeyCode.N) && Look == MatchLook.Original) SetNight(!IsNight);
        if (Input.GetKeyDown(KeyCode.Alpha1)) SelectCamera(0);
        else if (Input.GetKeyDown(KeyCode.Alpha2)) SelectCamera(1);
        else if (Input.GetKeyDown(KeyCode.Alpha3)) SelectCamera(2);
        else if (Input.GetKeyDown(KeyCode.Alpha4)) SelectCamera(3);
        else if (Input.GetKeyDown(KeyCode.Alpha5)) SelectCamera(4);
        else if (Input.GetKeyDown(KeyCode.C)) SelectCamera((CurrentView + 1) % 5);
#endif
    }

    void SelectCamera(int view)
    {
        directorEnabled = false;
        SetView(view);
    }

    /// <summary>A camera chosen by the watcher: the Director off, that view (P11 ADR-0341).</summary>
    public void ChooseCamera(int view) => SelectCamera(view);

    /// <summary>The Director on or off (P11 ADR-0341).</summary>
    public void SetDirector(bool on)
    {
        if (on != directorEnabled) ToggleDirector();
    }

    void ToggleDirector()
    {
        directorEnabled = !directorEnabled;
        lastDirectedTime = -1f;
        lastCutAt = -1f;
        if (!directorEnabled) SetView(0);
    }

    // Keep the whole shape visible for transitions and passes. Move close only when
    // the carrier holds the ball, and let a shot finish in its existing angle.
    public void DirectPlay(MatchFeed.Frame play, int nearestPlayer)
    {
        if (!directorEnabled) return;
        float now = play.matchSeconds;
        int score = play.homeScore + play.awayScore;
        bool reset = lastDirectedTime < 0f || now < lastDirectedTime || now - lastDirectedTime > 1f;
        lastDirectedTime = now;
        if (reset)
        {
            waitingForRestart = false;
            lastDirectedScore = score;
            lastCutAt = now;
            SetView(now < 2f ? 2 : 0);
            return;
        }
        if (score != lastDirectedScore)
        {
            lastDirectedScore = score;
            waitingForRestart = true;
        }
        var ball = play.ball;
        if (waitingForRestart)
        {
            if (ball.x*ball.x + ball.z*ball.z > 9f) return;
            waitingForRestart = false;
            lastCutAt = now;
            SetView(0);
            return;
        }
        if (play.restart.Active && play.restart.kind != MatchFeed.RestartKind.Kickoff) return;
        float held = now - lastCutAt;
        if (held < (CurrentView == 2 ? 2.5f : 4.8f)) return;
        var carrier = play.players[nearestPlayer];
        bool carrierControl = carrier.possession && !carrier.keeper;
        bool goalApproach = Mathf.Abs(ball.x) > pitchLength * .32f;
        int view = CurrentView;
        if (CurrentView == 2) view = 0;
        else if (CurrentView == 0)
        {
            if (goalApproach && carrierControl && held > 6f) view = 3;
            else if (!goalApproach && carrierControl && held > 8f && Mathf.Abs(ball.z) > pitchWidth*.18f) view = 1;
        }
        else if (CurrentView == 3)
        {
            if (!goalApproach || (held > 8f && !carrierControl)) view = 0;
        }
        else if (held > 6f || !carrierControl) view = 0;
        if (view == CurrentView || (carrier.upcomingKick == MatchFeed.ContactKind.Shot && carrier.kickIn < .25f) ||
            (carrier.contactKind == MatchFeed.ContactKind.Shot && carrier.contactAge >= 0f && carrier.contactAge < .6f))
            return;
        lastCutAt = now;
        SetView(view);
    }

    public void SetView(int zeroBasedIndex)
    {
        CurrentView = Mathf.Clamp(zeroBasedIndex, 0, 4);
        cutPending = true;
    }

    public void Frame(Vector3 ball, Vector3 focusPlayer, Vector3 velocity, float dt, float matchSeconds,
        Vector3 westKeeper, Vector3 eastKeeper, Vector3? cornerGoal = null, Vector3? referee = null,
        MatchFeed.PlayerPose[] celebrationPlayers = null,
        (Vector3 victim,Vector3 offender)? foulSubjects = null, Vector3 celebrationFacing = default, bool cornerReaction = false)
    {
        if (MatchCamera == null) return;
        dt = Mathf.Clamp(dt, 0, .15f);
        var planarBall = new Vector3(ball.x, 0, ball.z);
        var nearbyPlayer = Vector3.ClampMagnitude(
            new Vector3(focusPlayer.x, 0, focusPlayer.z) - planarBall, 5f);
        var travel = Vector3.ClampMagnitude(new Vector3(velocity.x, 0, velocity.z), 23f);
        // Hold the direction of a pass briefly through touches. Using the raw
        // difference between two samples makes the lens breathe on every dribble.
        if (cutPending || !hasSample) filteredTravel = travel;
        else filteredTravel = Vector3.Lerp(filteredTravel, travel, 1f - Mathf.Exp(-dt * 6f));
        var story = planarBall + nearbyPlayer * (CurrentView == 1 ? .34f : .18f)
            + filteredTravel * (CurrentView == 1 ? .075f : .17f);
        if (CurrentView == 4)
            story = focusPlayer + Vector3.ClampMagnitude(planarBall - focusPlayer, 2f) * .22f;
        bool celebrationShot = CurrentView == 4 && celebrationPlayers != null;
        if (celebrationShot)
            story = focusPlayer + celebrationFacing*.28f;
        bool foulShot=foulSubjects.HasValue;
        if (foulShot)
        {
            var (victim,offender) = foulSubjects.Value;
            story = Vector3.Lerp(victim,offender,.36f);
        }
        // Stay with the defending keeper as the team regroups. The next
        // epoch cuts to the wide angle with the corner taker already set.
        cornerReaction &= CurrentView == 0 && !foulShot && !celebrationShot;
        if (cornerReaction)
        {
            story = ball.x < 0f ? westKeeper : eastKeeper;
            story.y = 0f;
        }
        float cornerSeparation = 0f;
        if (CurrentView == 0 && cornerGoal.HasValue)
        {
            var goal = cornerGoal.Value;
            cornerSeparation = Mathf.Abs(planarBall.z - goal.z);
            story = Vector3.Lerp(story, goal, .46f);
        }
        story.x = Mathf.Clamp(story.x, -.51f * pitchLength, .51f * pitchLength);
        story.z = Mathf.Clamp(story.z, -.51f * pitchWidth, .51f * pitchWidth);

        // A restart, replay wrap or director's cut should not drag the lens across the pitch.
        bool cut = cutPending || !hasSample || cornerReaction != wasCornerReaction || foulShot != wasFoulShot || celebrationShot != wasCelebrationShot ||
            (story - subject).sqrMagnitude > 46f * 46f;
        if (CurrentView == 1 || CurrentView == 4)
        {
            // Travel around the near-side arc as play enters the box, keeping the
            // screen direction continuous when a forward turns back towards midfield.
            float angle = Mathf.Lerp(32f, -34f, Mathf.InverseLerp(-pitchLength * .34f, 4f, story.x));
            if (cut) { railAngle = angle; railAngleVelocity = 0f; }
            else if (dt > 0)
                railAngle = Mathf.SmoothDampAngle(railAngle, angle, ref railAngleVelocity, .85f, 24f, dt);
        }
        if (CurrentView == 3)
        {
            // Keep the operator at the same end through midfield exchanges.
            int end = cut ? (story.x < 0 ? -1 : 1) : goalEnd;
            if (story.x > pitchLength * .22f) end = 1;
            else if (story.x < -pitchLength * .22f) end = -1;
            if (end != goalEnd) cut = true;
            goalEnd = end;
            if (cut) goalSide = Mathf.Abs(story.z) > 2.5f ? (story.z > 0 ? 1 : -1) : -1;
        }
        if (cut)
        {
            subject = story;
            subjectVelocity = carriageVelocity = aimVelocity = Vector3.zero;
            foregroundSide=0;
            zoomVelocity = 0f;
            settlingDelivery = false;
        }
        else if (dt > 0)
        {
            float followTime = foulShot || CurrentView == 1 || CurrentView == 4 ? .11f : .22f;
            subject = Vector3.SmoothDamp(subject, story, ref subjectVelocity, followTime,
                Mathf.Infinity, dt);
        }

        Vector3 eye;
        Vector3 aim;
        float verticalSpan;
        if (cornerReaction)
        {
            aim = subject + Vector3.up * .94f;
            eye = aim + new Vector3(-Mathf.Sign(subject.x) * 9f, 1.65f, -5f);
            verticalSpan = 4.2f;
        }
        else if (foulShot)
        {
            var (fouledPlayer,foulingPlayer) = foulSubjects.Value;
            aim = subject + Vector3.up * .72f;
            if (cut) foulEyeOffset = ChooseFoulEye(aim,fouledPlayer,foulingPlayer,referee)-aim;
            eye = aim + foulEyeOffset;
            verticalSpan = 3.45f;
        }
        else switch (CurrentView)
        {
            case 1:
                PitchSide(subject, ball.y, filteredTravel.magnitude, cut, dt, out eye, out aim, out verticalSpan);
                break;
            case 4:
                PlayerLens(subject, out eye, out aim, out verticalSpan);
                if (celebrationShot)
                {
                    if (cut)
                        celebrationEyeOffset = CelebrationEye(eye,aim,focusPlayer,celebrationFacing,celebrationPlayers,referee)-aim;
                    eye = aim+celebrationEyeOffset;
                    verticalSpan = 3.4f;
                }
                else if (referee.HasValue) eye=ClearForegroundOfficial(eye,aim,referee.Value);
                break;
            case 3:
                GoalLine(subject, ball, goalEnd < 0 ? westKeeper : eastKeeper, out eye, out aim, out verticalSpan);
                break;
            case 2:
                HighCorner(subject, matchSeconds, out eye, out aim, out verticalSpan);
                break;
            default:
                Broadcast(subject, ball.y, filteredTravel.magnitude, out eye, out aim, out verticalSpan);
                verticalSpan = Mathf.Max(verticalSpan, 14f + cornerSeparation * .64f);
                // (the main camera's lens wider by default, from where it stands: kam, 2026-12-09,
                // "by default show the camera wider, like TV camera showing football")
                verticalSpan *= CameraWide;
                // (the main camera set farther back, framing more, by the launch's
                // `-vexusCameraBack f`: kam, 2026-12-09, "i think camera could be placed a bit far so
                // two rows of ads could be seen. consider it as an option for next round of counting")
                eye = aim + (eye - aim) * CameraBack;
                verticalSpan *= CameraBack;
                // (the main camera lower, its zoom kept: kam, 2026-12-09, "lower the camera, keep the
                // same zoom level"): its height above what it looks at scaled by `-vexusCameraHeight
                // f`, its place along the ground kept, the frame's span scaled with its distance so
                // the lens's angle stays the same
                if (Mathf.Abs(CameraHeight - 1f) > .001f)
                {
                    float before = Vector3.Distance(eye, aim);
                    eye.y = aim.y + (eye.y - aim.y) * CameraHeight;
                    verticalSpan *= Vector3.Distance(eye, aim) / Mathf.Max(.01f, before);
                }
                break;
        }

        // (the watcher's own angle on the camera's framing: kam, 2026-12-09, "also enable draging
        // the camera around"): the eye swung about what it looks at, never below 2 m nor past
        // overhead
        if (Mathf.Abs(orbitYaw) > .01f || Mathf.Abs(orbitPitch) > .01f)
        {
            var arm = eye - aim;
            var swung = Quaternion.AngleAxis(orbitYaw, Vector3.up) * arm;
            var side = Vector3.Cross(Vector3.up, swung).normalized;
            if (side.sqrMagnitude > 1e-4f)
            {
                var tilted = Quaternion.AngleAxis(orbitPitch, side) * swung;
                float elevation = Mathf.Asin(Mathf.Clamp(tilted.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
                if (elevation < 80f) swung = tilted;
            }
            eye = aim + swung;
            eye.y = Mathf.Max(eye.y, 2f);
        }
        // (the watcher's own move in the screen's plane, the right button's drag: kam)
        eye += userPan;
        aim += userPan;
        // (moved by the watcher, the camera kept inside the bowl: above the grass and the seats under it, below the
        // roof, never behind the last row; kam, "the limits are the ground and the ceiling of the bowl, never behind or
        // under the support seats"; what the drag asked beyond them dropped, so a drag back answers at once)
        if (userPan.sqrMagnitude > 1e-4f || Mathf.Abs(orbitYaw) > .01f || Mathf.Abs(orbitPitch) > .01f)
        {
            var kept = StadiumBowl.KeepInside(pitchLength, pitchWidth, BlueHour, eye, SeatClearance);
            var shift = kept - eye;
            eye = kept;
            aim += shift;
            if (userPan.sqrMagnitude > 1e-4f) userPan += shift;
        }
        // Compose from the width of the action in meters, keeping a comparable horizontal
        // composition on ultrawide and portrait displays while avoiding very long lenses.
        float aspect = Mathf.Clamp(MatchCamera.aspect, .72f, 1.95f);
        verticalSpan *= Mathf.Max(1f, 1.70f / aspect);
        float fov = Mathf.Clamp(2f * Mathf.Atan2(verticalSpan * .5f,
            Vector3.Distance(eye, aim)) * Mathf.Rad2Deg, 16f, 82f);
        // (the watcher's own zoom on the camera's framing: kam, 2026-12-09, "also add zoom in and
        // zoom out with mouse scroll")
        userZoom = Mathf.SmoothDamp(userZoom, ZoomTarget, ref userZoomVelocity, .12f, Mathf.Infinity, Mathf.Max(dt, 1e-4f));
        fov = Mathf.Clamp(fov * userZoom, 6f, 100f);
        bool pitchSide = CurrentView == 1 && !foulShot && FollowHighBall;
        // An incoming loft shortens the camera-to-ball distance as it rises.
        // Lead the tilt without changing the zoom or the landing composition.
        if (pitchSide && ball.y > .8f)
        {
            float approach = Vector3.Dot(filteredTravel, (eye - subject).normalized);
            float incoming = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6f, 13f, approach));
            float high = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.8f, 5.5f, ball.y));
            aim.y += .56f * incoming * high;
        }
        var rig = MatchCamera.transform;
        if (cut)
        {
            rig.position = eye;
            sightLine = aim;
            MatchCamera.fieldOfView = fov;
        }
        else if (dt > 0)
        {
            float dollyTime = foulShot || CurrentView == 1 || CurrentView == 4 ? .19f : .36f;
            rig.position = Vector3.SmoothDamp(rig.position, eye, ref carriageVelocity,
                dollyTime, Mathf.Infinity, dt);
            sightLine = Vector3.SmoothDamp(sightLine, aim, ref aimVelocity,
                foulShot || CurrentView == 1 || CurrentView == 4 ? .065f : .12f, Mathf.Infinity, dt);
            float current = MatchCamera.fieldOfView;
            if (pitchSide && ball.y > 2f && fov >= current)
            {
                settlingDelivery = true;
                deliveryAge = 0f;
            }
            if (!pitchSide) settlingDelivery = false;
            if (settlingDelivery)
            {
                // Let outward motion coast through the crest. Keep the receiver in shot
                // briefly, then limit closing speed without zeroing lens velocity.
                deliveryAge += dt;
                float error = fov - current;
                const float closingSpeed = 6f;
                // Ease back to normal tracking even if the next pass starts immediately.
                float release = Mathf.SmoothStep(0f, 1f, deliveryAge - 3.36f);
                float closing = Mathf.SmoothStep(0f, 1f, -error);
                float time = Mathf.Lerp(.48f, .98f, closing * (1f - release));
                float omega = 2f / time;
                float recovery = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.18f, .36f, deliveryAge));
                float limit = recovery * closingSpeed * time;
                error = Mathf.Lerp(Mathf.Max(error, -limit), error, release);
                // Exact critically damped step. A target crossing at the crest
                // must not discard the velocity accumulated on the way out.
                float decay = Mathf.Exp(-omega * dt);
                float step = (zoomVelocity - omega * error) * dt;
                MatchCamera.fieldOfView = Mathf.Clamp(current + error + (step - error) * decay, 16f, 82f);
                zoomVelocity = (zoomVelocity - omega * step) * decay;
                if (deliveryAge >= 4.36f)
                    settlingDelivery = false;
            }
            else
                MatchCamera.fieldOfView = Mathf.SmoothDamp(current, fov,
                    ref zoomVelocity, .48f, Mathf.Infinity, dt);
        }
        rig.rotation = Quaternion.LookRotation(sightLine - rig.position, Vector3.up);
        lens.Focus(Vector3.Dot(subject + Vector3.up - rig.position, rig.forward),
            foulShot || CurrentView == 1 || CurrentView == 4 || CurrentView == 3, !foulShot && CurrentView == 3);
        hasSample = true;
        wasFoulShot = foulShot;
        wasCelebrationShot = celebrationShot;
        wasCornerReaction = cornerReaction;
        cutPending = false;
    }

    void Broadcast(Vector3 play, float ballHeight, float speed, out Vector3 eye,
        out Vector3 aim, out float verticalSpan)
    {
        float depth = Mathf.InverseLerp(-pitchWidth * .5f, pitchWidth * .5f, play.z);
        // The match camera pans from the main stand. Only the close cameras
        // travel along the pitch.
        eye = new Vector3(-1.8f,22.4f,-pitchWidth*.5f-8.7f);
        aim = play + new Vector3(0,.53f+Mathf.Clamp(ballHeight-.4f,0f,3f)*.24f,1.12f);
        verticalSpan = Mathf.Lerp(16.9f,22.5f,depth) + Mathf.InverseLerp(8f,24f,speed)*3.1f;
        if (BlueHour)
        {
            eye = new Vector3(-3.8f,11.5f,-pitchWidth*.5f-7.2f);
            aim += new Vector3(Mathf.Clamp(play.x*.14f,-4.5f,4.5f),3.15f,3.5f);
            verticalSpan = Mathf.Lerp(23.6f,26.3f,depth) + Mathf.InverseLerp(8f,24f,speed)*3.1f;
        }
    }

    void PitchSide(Vector3 play, float ballHeight, float speed, bool cut, float dt, out Vector3 eye,
        out Vector3 aim, out float verticalSpan)
    {
        eye = TrackingEye(play, 15.3f, 2.04f, railAngle, cut, dt);
        // Keep the landing area in shot as the camera tilts up for a high delivery.
        float rise = Mathf.Clamp(ballHeight - .4f, 0f, FollowHighBall ? 9f : 3f);
        aim = play + Vector3.up * (.96f + rise * .38f);
        verticalSpan = 4.95f + Mathf.InverseLerp(6f, 22f, speed) * 2.3f;
        if (FollowHighBall) verticalSpan += Mathf.Max(0f, rise - .6f) * .58f;
    }

    void PlayerLens(Vector3 play, out Vector3 eye, out Vector3 aim, out float verticalSpan)
    {
        eye = TrackingEye(play, 9.7f, 1.26f, railAngle + 18f);
        aim = play + Vector3.up * .99f;
        verticalSpan = 3.12f;
    }

    static readonly float[] FoulAngles = { 0f, -30f, 30f, -56f, 56f };

    Vector3 ChooseFoulEye(Vector3 aim,Vector3 victim,Vector3 offender,Vector3? referee)
    {
        var pair = Vector3.ProjectOnPlane(offender-victim,Vector3.up);
        float bestScore=float.NegativeInfinity;
        Vector3 best=aim+new Vector3(0f,2.6f,-8.9f);
        foreach (float angle in FoulAngles)
        {
            var rail=Quaternion.Euler(0f,angle,0f)*Vector3.back;
            Vector3 eye=aim+rail*8.9f+Vector3.up*2.6f;
            eye.x=Mathf.Clamp(eye.x,-pitchLength*.5f-2f,pitchLength*.5f+2f);
            eye.z=Mathf.Max(eye.z,-pitchWidth*.5f-1.6f);
            Vector3 line=aim-eye;
            Vector3 right=Vector3.Cross(Vector3.up,line).normalized;
            float score=Mathf.Abs(Vector3.Dot(pair,right))-.0025f*Mathf.Abs(angle);
            if (referee.HasValue)
            {
                var official=referee.Value+Vector3.up*.95f-eye;
                float t=Vector3.Dot(official,line)/line.sqrMagnitude;
                if (t>.02f && t<.94f)
                {
                    float across=Mathf.Abs(Vector3.Dot(official,right));
                    float margin=Mathf.Lerp(.48f,2.05f,t);
                    score-=3f*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(margin*.35f,margin,across)));
                }
            }
            if (score<=bestScore) continue;
            best=eye;
            bestScore=score;
        }
        return best;
    }

    Vector3 ClearForegroundOfficial(Vector3 eye,Vector3 aim,Vector3 referee)
    {
        var lane=Vector3.ProjectOnPlane(aim-eye,Vector3.up);
        float range=lane.magnitude;
        if (range<1f) return eye;
        var forward=lane/range;
        var right=Vector3.Cross(Vector3.up,forward);
        var offset=referee-eye;
        float depth=Vector3.Dot(offset,forward);
        float across=Vector3.Dot(offset,right);
        float shoulder=.48f+.066f*Mathf.Max(0,depth);
        if (depth<.12f || depth>Mathf.Min(4.65f,range*.49f) || Mathf.Abs(across)>shoulder)
        {
            foregroundSide=0;
            return eye;
        }
        // Keep a consistent direction as the referee crosses the sightline.
        // The existing lens carriage smooths the move along the touchline arc.
        if (foregroundSide==0) foregroundSide=across<=0 ? 1 : -1;
        float overlap=1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(shoulder*.22f,shoulder,Mathf.Abs(across)));
        float nearness=1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(2.05f,4.65f,depth));
        float clearance=Mathf.Min(1.16f,(shoulder+.16f)/(1f-depth/range));
        eye+=right*(foregroundSide*clearance*overlap*nearness);
        eye.x=Mathf.Clamp(eye.x,-pitchLength*.5f-2f,pitchLength*.5f+2f);
        eye.z=Mathf.Max(eye.z,-pitchWidth*.5f-1.6f);
        return eye;
    }

    static readonly float[] CelebrationAngles = { -34f, 34f, -55f, 55f, -73f, 73f };

    Vector3 CelebrationEye(Vector3 eye,Vector3 aim,Vector3 scorer,Vector3 facing,
        MatchFeed.PlayerPose[] players,Vector3? referee)
    {
        float Clearance(Vector3 from)
        {
            Vector3 line = aim - from;
            float lengthSquared = line.sqrMagnitude;
            float clear = 1.4f;
            float Gap(Vector3 actor)
            {
                float t = Vector3.Dot(actor - from, line) / lengthSquared;
                return t <= .08f || t >= .995f ? 1.4f : Vector3.Distance(from + line*t, actor);
            }
            foreach (var p in players)
                if ((p.position - scorer).sqrMagnitude > .12f)
                    clear = Mathf.Min(clear, Gap(p.position + Vector3.up * .86f));
            if (referee.HasValue) clear = Mathf.Min(clear, Gap(referee.Value + Vector3.up * .9f));
            return clear;
        }
        facing.y=0f;
        if (facing.sqrMagnitude<.01f) facing=Vector3.ProjectOnPlane(eye-aim,Vector3.up);
        facing.Normalize();
        Vector3 best = eye;
        float highest = float.NegativeInfinity;
        foreach (float angle in CelebrationAngles)
        {
            Vector3 approach = Quaternion.AngleAxis(angle,Vector3.up)*facing;
            Vector3 option = aim+approach*8.7f+Vector3.up*1.66f;
            if (Mathf.Abs(option.x) > pitchLength * .5f + 2f ||
                Mathf.Abs(option.z) > pitchWidth * .5f + 2f) continue;
            float score = Clearance(option)+.45f*Vector3.Dot(approach,facing);
            if (score>highest) { highest=score; best=option; }
        }
        return best;
    }

    Vector3 TrackingEye(Vector3 play, float radius, float height, float angleDegrees, bool cut = false, float dt = 0f)
    {
        // Keep subject distance when the rail meets the touchline. Clamping z alone
        // could put a 15m lens within touching distance of a winger at the line.
        float radians = angleDegrees * Mathf.Deg2Rad;
        float zLimit = Mathf.Max(.25f, play.z + pitchWidth * .5f + 1.6f);
        float desiredDepth = radius * Mathf.Cos(radians);
        float z = Mathf.Min(zLimit, desiredDepth);
        if (cutPending || cut || desiredDepth < zLimit + .2f)
            railSide = angleDegrees < 0f ? -1 : 1;
        float lateral = Mathf.Sqrt(Mathf.Max(0, radius*radius - z*z));
        if (Mathf.Abs(play.x + railSide*lateral) > pitchLength * .5f + 2f) railSide = -railSide;
        float offset = railSide*lateral;
        if (CurrentView != 1) return play + new Vector3(offset, height, -z);
        // Smooth the operator's travel when the ball crosses the rail's turning point.
        if (cut)
        {
            railOffset = offset;
            railOffsetVelocity = 0f;
        }
        else if (dt > 0f)
        {
            railOffset = Mathf.SmoothDamp(railOffset, offset, ref railOffsetVelocity, .34f, 10f, dt);
        }
        float xLimit = pitchLength * .5f + 2f;
        return new Vector3(Mathf.Clamp(play.x + railOffset,-xLimit,xLimit), play.y + height, play.z - z);
    }

    void GoalLine(Vector3 play, Vector3 ball, Vector3 keeper, out Vector3 eye,
        out Vector3 aim, out float verticalSpan)
    {
        float line = goalEnd * pitchLength * .5f;
        // A low camera behind the byline, clear of the side net and the posts.
        eye = new Vector3(line + goalEnd * 4.3f, 2.13f, goalSide * 9.7f);
        var mouth = new Vector3(line, .95f, 0f);
        float fromLine = Mathf.Abs(line - play.x);
        float box = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 30f, fromLine));
        var ballAim = play + Vector3.up * (.65f + .35f * ball.y);
        // Compose the two sightlines in angle space. The keeper is several meters
        // closer than the far corner of the net, even when they overlap on the pitch map.
        var netAim = Vector3.Lerp(ballAim, mouth, .18f*box);
        Vector3 actionRay = Vector3.Slerp((netAim-eye).normalized, (keeper-eye).normalized, .40f*box);
        float distance = Vector3.Distance(eye, netAim);
        aim = eye + actionRay * distance;
        float framing = Mathf.Lerp(6.2f, 12.8f, Mathf.InverseLerp(3f, 40f, fromLine));
        Vector3 right = Vector3.Cross(Vector3.up, actionRay).normalized;
        Vector3 up = Vector3.Cross(actionRay,right);
        float aspect = Mathf.Max(.72f, MatchCamera.aspect);
        var eyePosition = eye;
        float Extend(Vector3 point)
        {
            Vector3 ray = point - eyePosition;
            float z = Mathf.Max(.5f, Vector3.Dot(ray,actionRay));
            return 2.28f*distance*Mathf.Max(Mathf.Abs(Vector3.Dot(ray,right))/aspect,
                Mathf.Abs(Vector3.Dot(ray,up)))/z;
        }
        verticalSpan = framing;
        if (box > .01f)
        {
            float needed = Mathf.Max(Mathf.Max(Extend(keeper+right*.85f), Extend(keeper-right*.85f)),
                Mathf.Max(Extend(netAim+Vector3.up*1.25f), Extend(netAim-Vector3.up*.85f)));
            verticalSpan = Mathf.Max(framing,Mathf.Lerp(framing,needed,box));
            // The delayed subject and keeper can both sit inside the lens
            // while a rebound runs wide. Give the ball room before it does.
            verticalSpan = Mathf.Max(verticalSpan,Mathf.Max(Extend(ball),
                Extend(ball + filteredTravel * .16f + Vector3.up * .18f)));
        }
    }

    void HighCorner(Vector3 play, float matchSeconds, out Vector3 eye, out Vector3 aim, out float verticalSpan)
    {
        // The high gantry sits forward of the near canopy. Both penalty areas and
        // the opposite gallery stay in the establishing shot during the build-up.
        float glide = Mathf.Sin(matchSeconds * .075f);
        eye = new Vector3(-pitchLength * .175f + glide * 4.2f,
            37.8f + glide * .43f, -pitchWidth * 1.12f);
        aim = new Vector3(play.x * .028f - pitchLength * .042f, 1.25f,
            play.z * .016f - pitchWidth * .11f);
        verticalSpan = pitchLength * .82f;
    }

}
