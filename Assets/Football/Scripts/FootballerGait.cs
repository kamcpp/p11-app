using System;
using UnityEngine;

// The foot control is sampled relative to the actor. Live IK still places the
// boot on the turf and allows match actions to take over the limb.
internal static class FootballerGait
{
    [Serializable]
    internal struct Pose
    {
        public float stride, lift, pitch, rise, hipYaw, chestYaw, lean, arm, elbow, sway, hipRoll, chestRoll;

        public static Pose Blend(Pose a, Pose b, float mix) => new Pose
        {
            stride=Mathf.Lerp(a.stride,b.stride,mix),
            lift=Mathf.Lerp(a.lift,b.lift,mix),
            pitch=Mathf.Lerp(a.pitch,b.pitch,mix),
            rise=Mathf.Lerp(a.rise,b.rise,mix),
            hipYaw=Mathf.Lerp(a.hipYaw,b.hipYaw,mix),
            chestYaw=Mathf.Lerp(a.chestYaw,b.chestYaw,mix),
            lean=Mathf.Lerp(a.lean,b.lean,mix),
            arm=Mathf.Lerp(a.arm,b.arm,mix),
            elbow=Mathf.Lerp(a.elbow,b.elbow,mix),
            sway=Mathf.Lerp(a.sway,b.sway,mix),
            hipRoll=Mathf.Lerp(a.hipRoll,b.hipRoll,mix),
            chestRoll=Mathf.Lerp(a.chestRoll,b.chestRoll,mix)
        };
    }

    [Serializable]
    internal sealed class Profile
    {
        public float stance, cadence;
        public Pose[] samples;

        public Pose Sample(float phase)
        {
            float time=Mathf.Clamp01(phase)*(samples.Length-1);
            int first=Mathf.Min(samples.Length-2,Mathf.FloorToInt(time));
            return Pose.Blend(samples[first],samples[first+1],time-first);
        }

        public Pose Foot(float phase,float liveStance)
        {
            // Fit each authored contact and recovery to the current support
            // window so a blended gait does not drag its swing foot.
            float mapped=phase<=liveStance ? phase*stance/liveStance :
                Mathf.Lerp(stance,1f,Mathf.InverseLerp(liveStance,1f,phase));
            return Sample(mapped);
        }
    }

    [Serializable]
    sealed class Profiles
    {
        public Profile walk, jog, sprint;
    }

    internal readonly struct Blend
    {
        readonly Profile from, to;
        readonly float weight;

        public Blend(Profile from,Profile to,float weight)
        {
            this.from=from;
            this.to=to;
            this.weight=weight;
        }

        public bool Available => from!=null;
        public float Stance => Mathf.Lerp(from.stance,to.stance,weight);
        public float Cadence => Mathf.Lerp(from.cadence,to.cadence,weight);
        public Pose Sample(float phase) => Pose.Blend(from.Sample(phase),to.Sample(phase),weight);
        public Pose Foot(float phase,float stance) => Pose.Blend(from.Foot(phase,stance),to.Foot(phase,stance),weight);
    }

    static readonly Profiles profiles=Load();

    static Profiles Load()
    {
        var asset=Resources.Load<TextAsset>("FootballerGait");
        if(!asset) return null;
        var set=JsonUtility.FromJson<Profiles>(asset.text);
        return Valid(set?.walk) && Valid(set.jog) && Valid(set.sprint) ? set : null;
    }

    static bool Valid(Profile profile) => profile?.samples!=null && profile.samples.Length>=2 &&
        profile.stance>0f && profile.stance<1f && profile.cadence>0f;

    public static Blend AtSpeed(float speed)
    {
        if(profiles==null) return default;
        return speed<4.05f
            ? new Blend(profiles.walk,profiles.jog,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.60f,3.65f,speed)))
            : new Blend(profiles.jog,profiles.sprint,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(4.05f,7.10f,speed)));
    }
}
