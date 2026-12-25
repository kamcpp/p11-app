using UnityEngine;

[RequireComponent(typeof(MatchDirector))]
public sealed class MidfieldReference : MonoBehaviour
{
    [SerializeField, Min(0)] float startSeconds = 67f;
    [SerializeField, Min(.1f)] float durationSeconds = 6f;
    MatchDirector match;
    float elapsed;

    public float Duration => durationSeconds;
    public Camera ShotCamera => match.MatchCamera;

    void Start()
    {
        match = GetComponent<MatchDirector>();
        match.PlayAtlasMidfieldPassage();
        match.ManualPlayback = true;
        Seek(0f, 1f / 24f);
    }

    void Update()
    {
        float step = Mathf.Min(.15f, Time.deltaTime);
        Seek(Mathf.Repeat(elapsed + step, durationSeconds), step);
    }

    public void Seek(float seconds, float step)
    {
        elapsed = seconds;
        match.ShowMoment(startSeconds + seconds, step);
    }
}
