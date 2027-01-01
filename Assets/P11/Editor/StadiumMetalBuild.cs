using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

// Export a cache hint for the recorded macOS passes. Unity still compiles,
// strips and renders its own shaders. No generated sources live in Assets.
internal sealed class StadiumMetalBuild : BuildPlayerProcessor
{
    const string Trace = "Assets/StreamingAssets/P11/stadium.graphicsstate";

    public override void PrepareForBuild(BuildPlayerContext context)
    {
        var build = context.BuildPlayerOptions;
        if (build.target != BuildTarget.StandaloneOSX || !File.Exists(Trace) ||
            build.scenes == null || !build.scenes.Contains("Assets/Football/Scenes/Matchday.unity")) return;
        try
        {
            var states = new GraphicsStateCollection();
            if (!states.LoadFromFile(Trace) || states.graphicsDeviceType != GraphicsDeviceType.Metal ||
                states.runtimePlatform != RuntimePlatform.OSXPlayer) return;

            var sources = Sources(states);
            if (sources.Count == 0) return;
            const string path = "Library/P11Stadium.msl.gz";
            using (var stream = new GZipStream(File.Create(path), System.IO.Compression.CompressionLevel.Optimal))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                foreach (string source in sources.OrderByDescending(s => s.Length))
                {
                    writer.Write(source);
                    writer.Write('\0');
                }
            context.AddAdditionalPathToStreamingAssets(path, "P11/stadium.msl.gz");
            Debug.Log($"[p11] Prepared {sources.Count} Metal programs for the stadium.");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[p11] Skipping optional Metal cache preparation: {e.Message}");
        }
    }

    internal static HashSet<string> Sources(GraphicsStateCollection states)
    {
        var variants = new List<GraphicsStateCollection.ShaderVariant>();
        states.GetVariants(variants);
        var sources = new HashSet<string>(StringComparer.Ordinal);
        var stages = new[] { ShaderType.Fragment, ShaderType.Vertex };
        foreach (var variant in variants)
        {
            if (!variant.shader || states.GetGraphicsStateCountForVariant(variant) == 0) continue;
            var data = ShaderUtil.GetShaderData(variant.shader);
            var pass = data.GetSubshader((int)variant.passId.SubshaderIndex).GetPass((int)variant.passId.PassIndex);
            // Matchday's automatic variant stripping removes these trace
            // keywords. Only the optional cache uses this filtered list.
            var keywords = variant.keywords.Select(k => k.name)
                .Where(k => !k.StartsWith("FOG_", StringComparison.Ordinal) && k != "INSTANCING_ON").ToArray();
            foreach (var stage in stages)
            {
                var result = pass.CompileVariant(stage, keywords, ShaderCompilerPlatform.Metal,
                    BuildTarget.StandaloneOSX, GraphicsTier.Tier3, true);
                if (!result.Success || result.ShaderData == null) continue;
                // The Metal backend prefixes MSL with a binary header. Avoid
                // assuming a fixed header size or reading binary libraries.
                string blob = Encoding.UTF8.GetString(result.ShaderData);
                int start = blob.IndexOf("#include <metal_stdlib>", StringComparison.Ordinal);
                if (start < 0) continue;
                int end = blob.IndexOf('\0', start);
                sources.Add(end < 0 ? blob.Substring(start) : blob.Substring(start, end - start));
            }
        }
        return sources;
    }
}
