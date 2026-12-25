using UnityEngine;

public sealed partial class FootballerVisual
{
    public Vector3 CameraTarget => chest.TransformPoint(new Vector3(0,.25f,0));
    // The assistant carries the flag below the hand. Its cloth and shaft share
    // a separate world-level pivot so the wrist's roll never inverts the flag.
    /// <summary>The flag raised overhead (v6 Phase 4: an assistant's flag as the World carries
    /// it, its hand sign shown): the arm straight up, the grip above the head.</summary>
    public Vector3 AssistantFlagRaised()
    {
        var arm = arms[1];
        arm.upper.localRotation = Quaternion.Euler(-168f, 0f, 6f);
        arm.lower.localRotation = Quaternion.Euler(-4f, 0f, 0f);
        arm.end.localRotation = Quaternion.identity;
        return arm.end.TransformPoint(new Vector3(0, -.047f, .026f));
    }

    public Vector3 AssistantFlagGrip()
    {
        var arm = arms[1];
        arm.upper.localRotation = Quaternion.Euler(-7f, 0f, 12f);
        arm.lower.localRotation = Quaternion.Euler(-10f, 0f, -4f);
        arm.end.localRotation = Quaternion.identity;
        return arm.end.TransformPoint(new Vector3(0, -.047f, .026f));
    }

    // (the flag raised over the head, as the World carries an assistant's hand sign: its arm straight up, the
    // flag, part of the official's own body since vexus-player's f32a357, on its pivot turned to `rotation`)
    internal void PoseAssistantFlagRaised(Quaternion rotation)
    {
        AssistantFlagRaised();
        officialGrip.rotation = rotation;
    }

    // (vexus-player f32a357: the flag's own pivot turned to `rotation`, the wrist's roll never inverting it)
    internal void PoseAssistantFlag(Quaternion rotation)
    {
        var arm = arms[1];
        arm.upper.localRotation = Quaternion.Euler(-7f, 0f, 12f);
        arm.lower.localRotation = Quaternion.Euler(-10f, 0f, -4f);
        arm.end.localRotation = Quaternion.identity;
        officialGrip.rotation = rotation;
    }
}
