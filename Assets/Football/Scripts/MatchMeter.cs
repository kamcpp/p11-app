using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Profiling;

/// <summary>The device's own readings in a Match, for Monitoring (P11 todo 2.34d, ADR-0486): the frames a second and the slowest frame of
/// the last second, and the memory: what iOS or Android still leaves the app, on a computer what the app has taken. Never sent anywhere.
/// A development build writes them to the log too, every five seconds, with <c>-p11Meter 1</c>.</summary>
public sealed class MatchMeter : MonoBehaviour
{
    static float rate, slowest;

    float since, longest;
    int frames;

    void OnEnable() => rate = slowest = since = longest = frames = 0;

    void Update()
    {
        since += Time.unscaledDeltaTime;
        longest = Mathf.Max(longest, Time.unscaledDeltaTime);
        frames++;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        Log();
#endif
        if (since < 1f) return;
        (rate, slowest) = (frames / since, longest);
        since = longest = frames = 0;
    }

    /// <summary>The rows under Monitoring, each a label and its figure.</summary>
    public static List<(string label, string figure)> Rows() => Rows(rate, slowest, Memory(out bool left), left);

    public static List<(string label, string figure)> Rows(float rate, float slowest, long megabytes, bool left)
    {
        string Number(float n) => n.ToString("#,0", CultureInfo.InvariantCulture);
        return new List<(string, string)>
        {
            ("Frames a second", rate > 0 ? Number(rate) : "–"),
            ("Slowest frame", rate > 0 ? Number(slowest * 1000) + " ms" : "–"),
            (left ? "Memory left" : "Memory used", megabytes >= 0 ? Number(megabytes) + " MB" : "–"),
        };
    }

#if UNITY_IOS && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern System.UIntPtr os_proc_available_memory();
#endif

    static long Memory(out bool left)
    {
        left = Application.isMobilePlatform;
#if UNITY_IOS && !UNITY_EDITOR
        return (long)(os_proc_available_memory().ToUInt64() >> 20);
#elif UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var manager = activity.Call<AndroidJavaObject>("getSystemService", "activity");
            using var info = new AndroidJavaObject("android.app.ActivityManager$MemoryInfo");
            manager.Call("getMemoryInfo", info);
            return info.Get<long>("availMem") >> 20;
        }
        catch (AndroidJavaException) { return -1; }
#else
        return Profiler.GetTotalReservedMemoryLong() >> 20;
#endif
    }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
    readonly FrameTiming[] timing = new FrameTiming[1];
    float logSince, logLongest;
    double gpu;
    int logFrames, timed;
    bool? logged;

    void Log()
    {
        if (!(logged ??= DevelopmentArgs.Arg("-p11Meter") != null)) return;
        logSince += Time.unscaledDeltaTime;
        logLongest = Mathf.Max(logLongest, Time.unscaledDeltaTime);
        logFrames++;
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0) { gpu += timing[0].gpuFrameTime; timed++; }
        if (logSince < 5f) return;
        Debug.Log($"[p11] meter {MatchQuality.Now} at {Time.realtimeSinceStartup:0} s: {logFrames / logSince:0.0} frames/s, slowest {logLongest * 1000:0} ms, "
            + $"GPU {(timed > 0 ? gpu / timed : -1):0.0} ms, memory {(Memory(out bool left))} MB {(left ? "left" : "used")}, "
            + $"graphics {Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20} MB, {Screen.width}x{Screen.height}");
        logSince = logLongest = logFrames = timed = 0;
        gpu = 0;
    }
#endif
}
