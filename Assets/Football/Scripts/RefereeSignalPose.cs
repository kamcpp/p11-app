using UnityEngine;

public sealed partial class FootballerVisual
{
    public void SignalRestart(Vector3 direction, float age, bool whistle)
    {
        float point = Ease(.15f, .40f, age) * (1f - Ease(1.10f, 1.48f, age));
        if (point > .001f)
        {
            var local = transform.InverseTransformDirection(direction);
            var toward = new Vector3(local.x, .08f, Mathf.Max(.16f, local.z)).normalized;
            var shoulder = transform.InverseTransformPoint(arms[1].upper.position);
            ReachWithArm(1, shoulder + toward * .559f,
                new Vector3(.50f, -.88f, .18f), toward, point);
        }

        float call = whistle ? Ease(0f, .10f, age) * (1f - Ease(.26f, .46f, age)) : 0f;
        if (call > .001f)
        {
            var wrist = transform.InverseTransformPoint(head.TransformPoint(new Vector3(-.053f, -.002f, .119f)));
            ReachWithArm(0, wrist, new Vector3(-.8f, -.45f, .25f),
                new Vector3(.56f, .81f, -.16f).normalized, call);
        }
    }
}
