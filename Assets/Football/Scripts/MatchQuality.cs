using System;
using UnityEngine;

/// <summary>The graphics quality settings by device (P11 todo 2.34): lighter on an older phone only, a newer
/// phone's and a computer's as they were (kam: "only older phones"). Settings only: the pages, the lights, the effects and the frame rate are the same everywhere.</summary>
public static class MatchQuality
{
    public enum Level { Full, Light }

    /// <summary>A phone with less memory than this is an older one: an iPhone 12 has 4 GB, an iPhone 17 Pro Max 12.</summary>
    const int OlderPhoneMegabytes = 5000;

    static Level? level;

    public static Level Now => level ??= Asked() ?? For(Application.isMobilePlatform, SystemInfo.systemMemorySize);

    public static Level For(bool phone, int megabytes) =>
        phone && megabytes < OlderPhoneMegabytes ? Level.Light : Level.Full;

    /// <summary>The development argument <c>-p11Quality light</c> or <c>full</c>: an older phone's picture on a computer, or today's on an older phone.</summary>
    static Level? Asked()
    {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        if (Enum.TryParse(DevelopmentArgs.Arg("-p11Quality"), true, out Level asked)) return asked;
#endif
        return null;
    }

    /// <summary>A whole number a development run asks for, or `otherwise`.</summary>
    static int Asked(string name, int otherwise)
    {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        if (int.TryParse(DevelopmentArgs.Arg(name), out int asked)) return asked;
#endif
        return otherwise;
    }

    /// <summary>The 3D Match's share of the screen's resolution each way; the controls and texts over it stay at the screen's own.</summary>
    static float Scale => Asked("-p11Scale", Now == Level.Light ? 65 : 100) / 100f;

    /// <summary>The Match's camera drawn at that share (Metal and Vulkan; elsewhere nothing changes).</summary>
    public static void Draw(Camera camera)
    {
        if (Scale >= 1f) return;
        camera.allowDynamicResolution = true;
        ScalableBufferManager.ResizeBuffers(Scale, Scale);
        Debug.Log($"[p11] the 3D drawn at {ScalableBufferManager.widthScaleFactor:0.00} of {camera.pixelWidth}x{camera.pixelHeight}");
    }

    /// <summary>The settings before the stadium's lights are made.</summary>
    public static void Apply()
    {
        bool light = Now == Level.Light;
        QualitySettings.antiAliasing = light ? 2 : 4;
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowDistance = light ? 70f : 135f;
        QualitySettings.shadowResolution = light ? ShadowResolution.Medium : ShadowResolution.VeryHigh;
        QualitySettings.shadowProjection = ShadowProjection.StableFit;
        QualitySettings.shadowCascades = light ? 2 : 4;
        QualitySettings.pixelLightCount = light ? 1 : Mathf.Max(5, QualitySettings.pixelLightCount);
        QualitySettings.anisotropicFiltering = light ? AnisotropicFiltering.Enable : AnisotropicFiltering.ForceEnable;
        // the stadium's and the Players' textures at half their size: a quarter of their memory (the pages' art keeps its own)
        QualitySettings.globalTextureMipmapLimit = Asked("-p11Mips", light ? 1 : 0);
        Debug.Log($"[p11] the picture: {Now}, 3D at {Scale:0.00}, textures {QualitySettings.globalTextureMipmapLimit}, {SystemInfo.systemMemorySize} MB, {SystemInfo.deviceModel}");
    }
}
