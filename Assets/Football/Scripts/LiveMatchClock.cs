using UnityEngine;

/// <summary>Plays the live feed steadily through small changes in packet arrival time.</summary>
internal sealed class LiveMatchClock
{
    readonly float tickRate;
    const float DelayTicks = 7f;
    double lastSample, arrival;
    float tick;
    int newest;
    bool moving;

    public LiveMatchClock(float tickRate) { this.tickRate = tickRate; }

    public void Reset(int first, double now)
    {
        tick = newest = first;
        lastSample = arrival = now;
        moving = false;
    }

    public void Arrived(int next, double now)
    {
        newest = next;
        arrival = now;
    }

    public float Sample(double now, int earliest)
    {
        float elapsed = Mathf.Clamp((float)(now - lastSample),0f,.15f);
        lastSample = now;
        tick = Mathf.Max(tick,earliest);
        // Keep enough received match time ahead of the live view to choreograph
        // a fast receiver's step towards a confirmed touch. Rate correction
        // absorbs packet timing variation between those samples.
        float sincePacket = Mathf.Max(0f,(float)(now - arrival));
        if (!moving && newest-tick < DelayTicks && sincePacket < .11f) return tick;
        moving = true;
        float ideal = newest - DelayTicks + Mathf.Min(DelayTicks,sincePacket * tickRate);
        float rate = Mathf.Clamp(1f + (ideal-tick) * .11f,.84f,1.18f);
        tick = Mathf.Min(newest,tick + elapsed*tickRate*rate);
        return tick;
    }
}
