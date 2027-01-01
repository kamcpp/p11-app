using System;
using System.IO;
using UnityEngine;
using Sound = PitchSoundBank.Sound;

/// <summary>Listens to the rendered studs and the controller's ball events.</summary>
internal sealed class PitchAudio : MonoBehaviour
{
    const int Voices = 20;
    const float NearTurf = .023f;
    const float LiftedStud = .050f;
    const float BallGround = PitchBall.Radius + .014f;
    const float CrowdBaseGain = .10f;
    const float CrowdEndBoost = .02f;

    struct Stud
    {
        public float height, lastStep;
        public bool airborne;
    }

    struct Impact
    {
        public Vector3 point;
        public int clip;
        public float volume, age;
    }

    readonly Impact[] events = new Impact[56];
    readonly AudioSource[] voices = new AudioSource[Voices];
    PitchSoundBank bank;
    AudioClip[] clips;
    AudioSource crowd;
    AudioClip crowdClip;
    Camera pitchCamera;
    Stud[] studs;
    int[] playedTick, audibleTouch;
    MatchFeed.ContactKind[] playedKind;
    float[] keeperHeight;
    float lastBallHeight, bed = CrowdBaseGain, cheer;
    int count, lastScore = -1, nextVoice;
    int lastBounce, lastWhistle = int.MinValue, lastKickoffWhistle = int.MinValue;
    int lastPeriodWhistle = int.MinValue;
    long lastCallWhistled = long.MinValue;
    bool muted;

    /// <summary>Where the watcher's sound choice is kept between visits (kam, 2026-12-20: "store the mute audio in
    /// the local storage, so once turned on, it remains tunred on until userturns it off. default is sound on"):
    /// Unity's PlayerPrefs, the browser's own storage for the page's origin in a web build.</summary>
    public const string MutedKey = "vexus.stadium.sound.muted";

    public void Begin(Camera camera, bool startMuted)
    {
        pitchCamera = camera;
        // (silent when asked to be, else as the watcher last left it; sound on when nothing is kept)
        muted = startMuted || PlayerPrefs.GetInt(MutedKey, 0) == 1;
    }

    public void Toggle()
    {
        muted = !muted;
        if (muted) StopSound();
        // (kept until the watcher turns it again)
        PlayerPrefs.SetInt(MutedKey, muted ? 1 : 0);
        PlayerPrefs.Save();
    }

    /// <summary>Whether the stadium is silent (v6 Phase 4; kam, 2026-12-09: "add an audio button so
    /// usercan mute the stream").</summary>
    public bool Muted => muted;
    public void SetMuted(bool silent) { if (silent != muted) Toggle(); }

    internal void PrepareVoices()
    {
        if (!muted && clips == null) MakeVoiceBank();
    }

    void MakeVoiceBank()
    {
        LoadVoiceBank();
        if (clips != null) return;
        if (FindAnyObjectByType<AudioListener>() == null)
            pitchCamera.gameObject.AddComponent<AudioListener>();
        clips = new AudioClip[bank.impacts.Length];
        for (int i = 0; i < clips.Length; i++)
            clips[i] = Clip("Pitch impact " + i,bank.impacts[i],1);
        // (the recorded whistles played as they are where their samples cannot be read, as in a
        // web build, whose browser decodes them: kam, 2026-12-09, "use a real whistle sound in web
        // 3d just like macos app"; else the bank's own, made up, would play)
        RecordedWhistle(PitchSoundBank.Sound.Whistle,"RefereeWhistle");
        RecordedWhistle(PitchSoundBank.Sound.HalfTime,"RefereeHalfTime");
        RecordedWhistle(PitchSoundBank.Sound.FullTime,"RefereeFullTime");
        for (int i = 0; i < voices.Length; i++)
            voices[i] = gameObject.AddComponent<AudioSource>();
        crowd = gameObject.AddComponent<AudioSource>();
        crowd.clip = LoadCrowdClip();
        crowd.loop = true;
        crowd.priority = 185;
    }

    void RecordedWhistle(PitchSoundBank.Sound type, string name)
    {
        if (LoadWhistle(name) != null) return;
        var recorded = Resources.Load<AudioClip>(name);
        if (recorded == null) return;
        for (int i = 0; i < PitchSoundBank.Variants; i++)
            clips[(int)type * PitchSoundBank.Variants + i] = recorded;
    }

    AudioClip LoadCrowdClip() => crowdClip ??= Resources.Load<AudioClip>("StadiumCrowd");

    void LoadVoiceBank() => bank ??= new PitchSoundBank(
        LoadWhistle("RefereeWhistle"), LoadWhistle("RefereeHalfTime"), LoadWhistle("RefereeFullTime"));

    static float[] LoadWhistle(string name)
    {
        var clip = Resources.Load<AudioClip>(name);
        if (clip == null || clip.channels != 1 || clip.frequency != PitchSoundBank.Rate) return null;
        var samples = new float[clip.samples];
        return clip.GetData(samples,0) ? samples : null;
    }

    static AudioClip Clip(string title, float[] samples, int channels)
    {
        var clip = AudioClip.Create(title,samples.Length / channels,channels,PitchSoundBank.Rate,false);
        clip.SetData(samples,0);
        return clip;
    }

    public void Show(MatchFeed.Frame frame, FootballerVisual[] actors, float dt, bool cut, bool manual,
        Vector3? referee = null, MatchFeed.PeriodEnd periodEnd = default)
    {
        count = 0;
        int total = frame.players.Length;
        if (studs == null || studs.Length != total * 2)
        {
            studs = new Stud[total * 2];
            playedTick = new int[total];
            audibleTouch = new int[total];
            playedKind = new MatchFeed.ContactKind[total];
            keeperHeight = new float[total];
            cut = true;
        }
        int score = frame.homeScore + frame.awayScore;
        if (dt > 0f && dt < .2f && score == lastScore + 1 && lastScore >= 0) cheer = 1f;
        else if (cut) cheer = 0f;
        lastScore = score;
        if (dt > 0f && dt < .25f)
        {
            float atEnd = Mathf.InverseLerp(28f,52f,Mathf.Abs(frame.ball.x));
            float target = CrowdBaseGain + CrowdEndBoost * atEnd + .42f * cheer;
            cheer *= Mathf.Exp(-.77f * dt);
            bed = Mathf.Lerp(bed,target,1f - Mathf.Exp(-3.3f * dt));
        }

        if (cut)
        {
            lastBounce = frame.ballImpact.timeCode;
            for (int i = 0; i < total; i++)
            {
                var pose = frame.players[i];
                playedTick[i] = CueTick(frame.matchSeconds,pose);
                audibleTouch[i] = playedTick[i] - 4;
                playedKind[i] = pose.contactKind;
                keeperHeight[i] = actors[i].CameraTarget.y;
                for (int foot = 0; foot < 2; foot++)
                {
                    actors[i].GetSolePoints(foot,out var heel,out var toe);
                    studs[i * 2 + foot] = new Stud { height = Mathf.Min(heel.y,toe.y), lastStep = -10f };
                }
            }
        }
        else if (dt > .00001f)
        {
            bool touched = false;
            Vector3 eye = pitchCamera.transform.position;
            for (int i = 0; i < total; i++)
            {
                var pose = frame.players[i];
                touched |= Contact(frame, i);
                float shove = actors[i].ShoulderImpactStrength;
                if (shove > 0f) Add(Sound.Shoulder,actors[i].ShoulderImpactPoint,shove * .30f,0f,frame.matchSeconds);
                float speed = pose.velocity.magnitude;
                var range = pose.position - eye;
                if (range.sqrMagnitude > 42f * 42f)
                {
                    studs[i * 2].airborne = studs[i * 2 + 1].airborne = false;
                    keeperHeight[i] = actors[i].CameraTarget.y;
                    continue;
                }
                for (int foot = 0; foot < 2; foot++)
                {
                    actors[i].GetSolePoints(foot,out var heel,out var toe);
                    Step(ref studs[i * 2 + foot],heel,toe,speed,frame.matchSeconds,dt);
                }
                if (pose.keeper)
                {
                    float height = actors[i].CameraTarget.y;
                    if (height < .45f && keeperHeight[i] >= .45f && (keeperHeight[i] - height) / dt > .55f)
                        Add(Sound.Landing,pose.position,.24f,0f,frame.matchSeconds);
                    keeperHeight[i] = height;
                }
            }
            var impact = frame.ballImpact;
            if (frame.authoritativeBall)
            {
                if (impact.speed > .5f && impact.timeCode != lastBounce)
                {
                    lastBounce = impact.timeCode;
                    float age = frame.matchSeconds - impact.Time;
                    if (age >= -.001f && age <= .12f)
                        Add(Sound.Bounce,impact.point,Mathf.Lerp(.13f,.38f,impact.speed / 8f),Mathf.Max(0f,age),frame.matchSeconds);
                }
            }
            else
            {
                float vertical = (lastBallHeight - frame.ball.y) / dt;
                if (!touched && frame.ball.y <= BallGround && lastBallHeight > BallGround && vertical > .62f && vertical < 7f)
                {
                    float impactAge = dt * Mathf.InverseLerp(lastBallHeight,frame.ball.y,BallGround);
                    Add(Sound.Bounce,frame.ball,Mathf.Lerp(.13f,.29f,vertical / 5f),dt - impactAge,frame.matchSeconds);
                }
            }
        }
        lastBallHeight = frame.ball.y;

        Whistle(frame,dt,referee,periodEnd);

        if (manual || muted)
        {
            if (crowd != null && crowd.isPlaying) StopSound();
            return;
        }
        Play();
    }

    void Whistle(MatchFeed.Frame frame, float dt, Vector3? referee, MatchFeed.PeriodEnd periodEnd)
    {
        // A referee's call of this platform's match sounds once even across a jump of the
        // match's clock (kam, 2026-12-13: "i didnt hear the drill_start whistle": a held drill
        // run on jumps its clock, and the frame that carried the call was skipped below)
        if (frame.lastCallAtMs >= 0 && frame.lastCallAtMs != lastCallWhistled &&
            Vexus.Viewer.World.StadiumWorld.WhistledCall(frame.lastCall) &&
            frame.lastCallAge >= 0f && frame.lastCallAge <= 1f)
        {
            lastCallWhistled = frame.lastCallAtMs;
            Add(Sound.Whistle,referee ?? frame.ball,.66f,Mathf.Min(frame.lastCallAge,.13f),frame.matchSeconds);
        }
        if (dt < 0f || dt >= .25f)
        {
            lastWhistle = lastKickoffWhistle = int.MinValue;
            lastPeriodWhistle = periodEnd.kind == MatchFeed.PeriodEndKind.None ? int.MinValue : periodEnd.tick;
            return;
        }
        // Full time holds the final simulation sample, so its cue cannot depend
        // on the match clock continuing to move.
        if (periodEnd.kind != MatchFeed.PeriodEndKind.None &&
            periodEnd.tick != lastPeriodWhistle && periodEnd.age <= .2f)
        {
            lastPeriodWhistle = periodEnd.tick;
            var sound = periodEnd.kind == MatchFeed.PeriodEndKind.HalfTime ? Sound.HalfTime : Sound.FullTime;
            Add(sound,referee ?? frame.ball,.66f,periodEnd.age,frame.matchSeconds);
        }

        // A match of this platform: every call of the referee's is its whistle, once, as the
        // World records it (kam, 2026-12-12: "i didnt hear any whitles"; "Every referee whistle
        // (Recommended)"): a drill's start, `play`, each restart, a goal; a card is shown, not
        // whistled. Its restarts are not whistled again by their cause below.
        if (frame.lastCall != null || frame.lastCallAtMs >= 0)
        {
            return;
        }

        var restart = frame.restart;
        if (dt <= 0f || !restart.Active) return;
        var point = referee ?? restart.point;
        // Score once as the ball crosses, and signal separately when play can resume.
        float decisionAge = restart.age - .085f;
        // (every decision of the referee's whistled, the ball out too: kam, "in all events when the referee decides, it
        // must whistles", P11 todo 1.5.33)
        if (decisionAge >= 0f && decisionAge <= .13f && restart.tick != lastWhistle &&
            (restart.cause == MatchFeed.RestartCause.Goal || restart.cause == MatchFeed.RestartCause.BallOut ||
             MatchStoppage.RequiresWhistle(restart.cause)))
        {
            lastWhistle = restart.tick;
            Add(Sound.Whistle,point,.66f,decisionAge,frame.matchSeconds);
        }

        const float kickoffLead = .40f;
        float kickoffAge = kickoffLead - restart.wait;
        if (restart.kind != MatchFeed.RestartKind.Kickoff || !restart.setup || restart.endsHalf || restart.wait <= 0f ||
            kickoffAge < 0f || kickoffAge > .13f || restart.tick == lastKickoffWhistle)
            return;
        lastKickoffWhistle = restart.tick;
        Add(Sound.Whistle,point,.66f,kickoffAge,frame.matchSeconds);
    }

    static int CueTick(float now, MatchFeed.PlayerPose pose) =>
        Mathf.RoundToInt((now - Mathf.Max(0f,pose.contactAge)) * 30f);

    bool Contact(MatchFeed.Frame frame, int actor)
    {
        var p = frame.players[actor];
        var kind = p.contactKind;
        if (kind == MatchFeed.ContactKind.None || kind == MatchFeed.ContactKind.ThrowSetup ||
            kind == MatchFeed.ContactKind.Tackled)
        {
            playedKind[actor] = kind;
            return false;
        }
        int tick = CueTick(frame.matchSeconds,p);
        if (kind == playedKind[actor] && (tick == playedTick[actor] || kind == MatchFeed.ContactKind.HandHold))
            return false;
        bool closeInTime = p.contactAge >= 0 && p.contactAge <= .075f;
        playedTick[actor] = tick;
        playedKind[actor] = kind;
        if (!closeInTime) return false;
        var (sample, volume) = kind switch
        {
            MatchFeed.ContactKind.Shot => (Sound.Shot,.88f),
            MatchFeed.ContactKind.FootRelease => (Sound.Pass,.48f),
            MatchFeed.ContactKind.CornerKick => p.cornerLofted ? (Sound.Shot,.72f) : (Sound.Pass,.48f),
            MatchFeed.ContactKind.HandHold => (Sound.Glove,.30f),
            MatchFeed.ContactKind.HandParry => (Sound.Glove,.55f),
            MatchFeed.ContactKind.HandRelease => (Sound.Glove,.19f),
            MatchFeed.ContactKind.ThrowIn => (Sound.Glove,.18f),
            MatchFeed.ContactKind.BodyDeflection => (Sound.Shoulder,.41f),
            MatchFeed.ContactKind.BodyCushion => (Sound.Shoulder,.24f),
            MatchFeed.ContactKind.Header => (Sound.Shoulder,.47f),
            MatchFeed.ContactKind.DribbleTap => (Sound.Touch,.13f),
            MatchFeed.ContactKind.StandingTackle => (Sound.Tackle,.27f),
            MatchFeed.ContactKind.SlideTackle => (Sound.Slide,.30f),
            _ => (Sound.Touch,.16f)
        };
        if (sample == Sound.Touch && tick - audibleTouch[actor] < 4) return true;
        if (sample == Sound.Touch || sample == Sound.Tackle || sample == Sound.Slide) audibleTouch[actor] = tick;
        Add(sample,p.contactPoint,volume,p.contactAge,frame.matchSeconds);
        return true;
    }

    void Step(ref Stud stud, Vector3 heel, Vector3 toe, float speed, float now, float dt)
    {
        Vector3 low = heel.y < toe.y ? heel : toe;
        if (low.y > LiftedStud) stud.airborne = true;
        if (stud.airborne && low.y < NearTurf)
        {
            float drop = (stud.height - low.y) / dt;
            if (drop > .43f && speed > .62f && now - stud.lastStep > .165f)
            {
                float age = dt * Mathf.InverseLerp(low.y,stud.height,NearTurf);
                float volume = .11f + .17f * Mathf.Clamp01(speed / 7f) + .075f * Mathf.Clamp01(drop / 3f);
                Add(Sound.Step,low,volume,age,now);
                stud.lastStep = now;
            }
            stud.airborne = false;
        }
        stud.height = low.y;
    }

    void Add(Sound type, Vector3 point, float volume, float age, float now)
    {
        if (count >= events.Length) return;
        int key = Mathf.RoundToInt(now * 60f) * 101 + Mathf.RoundToInt(point.x * 19f) -
            Mathf.RoundToInt(point.z * 41f);
        int clip = (int)type * PitchSoundBank.Variants + (key & int.MaxValue) % PitchSoundBank.Variants;
        events[count++] = new Impact { point = point, volume = volume, age = age, clip = clip };
    }

    void Perspective(Impact impact, out float gain, out float pan)
    {
        Vector3 direction = impact.point - pitchCamera.transform.position;
        float distance = direction.magnitude;
        var kind = (Sound)(impact.clip / PitchSoundBank.Variants);
        float near = kind switch
        {
            Sound.Step => 5.5f,
            Sound.Touch => 8f,
            Sound.Tackle => 11f,
            Sound.Slide => 13f,
            Sound.Shoulder => 8.5f,
            Sound.Whistle or Sound.HalfTime or Sound.FullTime => 49f,
            _ => 15f
        };
        float normalized = distance / near;
        gain = impact.volume / (1f + normalized * normalized);
        pan = Mathf.Clamp(Vector3.Dot(pitchCamera.transform.right,direction) / Mathf.Max(2.4f,distance),-.88f,.88f);
    }

    void Play()
    {
        MakeVoiceBank();
        crowd.volume = bed;
        if (crowd.clip != null && !crowd.isPlaying) crowd.Play();
        for (int i = 0; i < count; i++)
        {
            var impact = events[i];
            Perspective(impact,out float gain,out float pan);
            if (gain < .012f) continue;
            var voice = voices[nextVoice];
            nextVoice = (nextVoice + 1) % Voices;
            voice.Stop();
            voice.clip = clips[impact.clip];
            voice.volume = gain;
            voice.panStereo = pan;
            voice.timeSamples = Mathf.Clamp(Mathf.RoundToInt(impact.age * voice.clip.frequency),0,voice.clip.samples - 1);
            voice.Play();
        }
    }

    void StopSound()
    {
        if (crowd == null) return;
        crowd.Stop();
        foreach (var voice in voices) voice.Stop();
    }

#if UNITY_EDITOR
    float[] capture;
    float[] captureCrowd;

    public void BeginCapture(int frameCount, int fps)
    {
        LoadVoiceBank();
        capture = new float[frameCount * (PitchSoundBank.Rate / fps) * 2];
        var loop = LoadCrowdClip();
        captureCrowd = Array.Empty<float>();
        if (loop != null && loop.frequency == PitchSoundBank.Rate && loop.channels == 2)
        {
            var samples = new float[loop.samples * loop.channels];
            if (loop.GetData(samples,0)) captureCrowd = samples;
        }
    }

    public void CaptureFrame(int frame, int fps)
    {
        if (capture == null) return;
        int samples = PitchSoundBank.Rate / fps;
        int start = frame * samples;
        if (captureCrowd.Length != 0)
            for (int i = start * 2; i < (start + samples) * 2; i++)
                capture[i] += captureCrowd[i % captureCrowd.Length] * bed;
        for (int j = 0; j < count; j++)
        {
            var impact = events[j];
            Perspective(impact,out float gain,out float pan);
            if (gain < .012f) continue;
            float left = gain * Mathf.Sqrt(1f - pan);
            float right = gain * Mathf.Sqrt(1f + pan);
            var clip = bank.impacts[impact.clip];
            int at = start - Mathf.RoundToInt(impact.age * PitchSoundBank.Rate);
            for (int n = Mathf.Max(0,-at); n < clip.Length && (at + n) * 2 < capture.Length; n++)
            {
                capture[(at + n) * 2] += clip[n] * left;
                capture[(at + n) * 2 + 1] += clip[n] * right;
            }
        }
    }

    public void SaveCapture(string path)
    {
        if (capture == null) return;
        const int rate = PitchSoundBank.Rate;
        using var writer = new BinaryWriter(File.Create(path));
        int bytes = capture.Length * sizeof(short);
        writer.Write(0x46464952);  // RIFF
        writer.Write(bytes + 36);
        writer.Write(0x45564157);  // WAVE
        writer.Write(0x20746d66);  // fmt
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(rate);
        writer.Write(rate * 4);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write(0x61746164);  // data
        writer.Write(bytes);
        for (int i = 0; i < capture.Length; i++)
        {
            float taper = Mathf.Min(1f,Mathf.Min((i + 1f) / 720f,(capture.Length - i) / 1440f));
            writer.Write((short)Mathf.RoundToInt(taper * Mathf.Clamp(capture[i],-1,1) * short.MaxValue));
        }
        capture = null;
        captureCrowd = null;
    }
#endif

    void OnDestroy()
    {
        if (clips == null) return;
        foreach (var clip in clips) Destroy(clip);
    }
}
