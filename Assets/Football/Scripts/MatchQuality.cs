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
        if (Enum.TryParse(P11App.Arg("-p11Quality"), true, out Level asked)) return asked;
#endif
        return null;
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
        Debug.Log($"[p11] the picture: {Now}, {SystemInfo.systemMemorySize} MB, {SystemInfo.deviceModel}");
    }
}
