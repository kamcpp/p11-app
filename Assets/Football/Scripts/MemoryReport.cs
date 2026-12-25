// (macOS only: in a web build its LINQ over tuples sent IL2CPP into an endless recursion,
// UnresolvedInstanceCall -> GetInterfaceInvokeDataFromVTableSlowPath; the web page measures its own
// memory, `#memory`)
#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;

/// <summary>Where the viewer's memory goes (v6 Phase 5, "the art and the memory brought down"; the
/// plane's first web build stopped with "OOM" at 2 GB): `-vexusMemoryReport <file>` writes, 25 s
/// after the start and again at 90 s, the allocator's totals and every loaded texture, mesh,
/// material, audio clip and other object by its size in memory, the largest first, with whether
/// it keeps a readable copy on the CPU. A measurement only.</summary>
public sealed class MemoryReport : MonoBehaviour
{
    string path;
    readonly float[] at = { 25f, 90f };
    int next;

    public static void StartIfAsked(GameObject host)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-vexusMemoryReport");
        if (i < 0 || i + 1 >= args.Length) return;
        host.AddComponent<MemoryReport>().path = args[i + 1];
    }

    void Update()
    {
        if (next >= at.Length || Time.realtimeSinceStartup < at[next]) return;
        next++;
        Write();
    }

    void Write()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"at {Time.realtimeSinceStartup:F0} s");
        sb.AppendLine($"allocated {Mb(Profiler.GetTotalAllocatedMemoryLong())}, reserved {Mb(Profiler.GetTotalReservedMemoryLong())}, managed used {Mb(Profiler.GetMonoUsedSizeLong())} of heap {Mb(Profiler.GetMonoHeapSizeLong())}, graphics driver {Mb(Profiler.GetAllocatedMemoryForGraphicsDriver())}");
        var rows = new List<(string type, string name, long size, string note)>();
        foreach (var t in Resources.FindObjectsOfTypeAll<Texture>())
            rows.Add(("Texture", t.name, Profiler.GetRuntimeMemorySizeLong(t),
                $"{t.width}x{t.height} {(t is Texture2D t2 ? t2.format + (t2.isReadable ? " readable" : "") : t.GetType().Name)}"));
        foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>())
            rows.Add(("Mesh", m.name, Profiler.GetRuntimeMemorySizeLong(m), $"{m.vertexCount} vertices{(m.isReadable ? " readable" : "")}"));
        foreach (var a in Resources.FindObjectsOfTypeAll<AudioClip>())
            rows.Add(("AudioClip", a.name, Profiler.GetRuntimeMemorySizeLong(a), ""));
        foreach (var a in Resources.FindObjectsOfTypeAll<AnimationClip>())
            rows.Add(("AnimationClip", a.name, Profiler.GetRuntimeMemorySizeLong(a), ""));
        foreach (var a in Resources.FindObjectsOfTypeAll<TextAsset>())
            rows.Add(("TextAsset", a.name, Profiler.GetRuntimeMemorySizeLong(a), ""));
        foreach (var a in Resources.FindObjectsOfTypeAll<Shader>())
            rows.Add(("Shader", a.name, Profiler.GetRuntimeMemorySizeLong(a), ""));
        foreach (var g in rows.GroupBy(r => r.type).OrderByDescending(g => g.Sum(r => r.size)))
            sb.AppendLine($"{g.Key}: {g.Count()} objects, {Mb(g.Sum(r => r.size))}");
        sb.AppendLine("largest:");
        foreach (var r in rows.OrderByDescending(r => r.size).Take(60))
            sb.AppendLine($"  {Mb(r.size),10}  {r.type,-13} {r.name}  {r.note}");
        File.WriteAllText(path, sb.ToString());
        Debug.Log("[vexus] the memory report written: " + path);
    }

    static string Mb(long bytes) => $"{bytes / 1048576.0:F1} MB";
}
#endif
