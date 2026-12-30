using System;
using UnityEngine;

// Compact, shared samples in the player's frame. The match supplies the root,
// foot targets and gaze. Arm directions work across different limb lengths.
public sealed class MatchActionLibrary : ScriptableObject
{
    public enum Take
    {
        Jog, Jockey, CloseTouches, CutLeft, CutRight, KnockOn, Shield,
        TrapLeft, TrapRight, ShortPass, DrivenPass, LoftedPass, Cross,
        ShortCorner, LoftedCorner, Finish, TackleLeft, TackleRight
    }

    [Serializable]
    public struct Pose
    {
        public Quaternion torso;
        public Vector3 leftUpper, leftLower, rightUpper, rightLower;

        public static Pose Blend(Pose a, Pose b, float t) => new Pose {
            torso = Quaternion.Slerp(a.torso, b.torso, t),
            leftUpper = Vector3.Lerp(a.leftUpper, b.leftUpper, t),
            leftLower = Vector3.Lerp(a.leftLower, b.leftLower, t),
            rightUpper = Vector3.Lerp(a.rightUpper, b.rightUpper, t),
            rightLower = Vector3.Lerp(a.rightLower, b.rightLower, t)
        };

        static Vector3 Reflect(Vector3 v) => new Vector3(-v.x, v.y, v.z);
        public Pose Mirror() => new Pose {
            torso = new Quaternion(torso.x, -torso.y, -torso.z, torso.w),
            leftUpper = Reflect(rightUpper), leftLower = Reflect(rightLower),
            rightUpper = Reflect(leftUpper), rightLower = Reflect(leftLower)
        };
    }

    [Serializable]
    public struct Track
    {
        public Take take;
        public string source;
        public int anchor;
        public Pose[] frames;

        // Zero seconds is contact. Positive time follows the ball away.
        public Pose Sample(float seconds)
        {
            float frame = Mathf.Clamp(anchor + seconds * 30f, 0, frames.Length - 1);
            int i = Mathf.Min(Mathf.FloorToInt(frame), frames.Length - 2);
            return Pose.Blend(frames[i], frames[i + 1], frame - i);
        }
    }

    public Track[] tracks;
    public Pose Sample(Take take, float seconds, bool mirror = false)
    {
        var pose = tracks[(int)take].Sample(seconds);
        return mirror ? pose.Mirror() : pose;
    }
}
