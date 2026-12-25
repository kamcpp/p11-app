// The p11-app's builds (ADR-0297): run by p11's `make app-macos` in Unity's batch mode.
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class AppBuild
{
    const string Scene = "Assets/Football/Scenes/Matchday.unity";

    /// <summary>The macOS app, Builds/P11.app: a release build; a development build with <c>-p11Development</c>
    /// (its development arguments, signing in and screenshots, only in it, kam).</summary>
    public static void MacOS()
    {
        bool development = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-p11Development") >= 0;
        PlayerSettings.productName = "P11";
        PlayerSettings.companyName = "DeKrypt BV";
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "nl.dekrypt.p11");
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1600;
        PlayerSettings.defaultScreenHeight = 900;
        PlayerSettings.resizableWindow = true;
        Splash();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { Scene },
            target = BuildTarget.StandaloneOSX,
            locationPathName = development ? "Builds/P11 Development.app" : "Builds/P11.app",
            options = development ? BuildOptions.Development : BuildOptions.None,
        });
        Debug.Log($"[p11] the macOS build: {report.summary.result}, {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors");
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    /// <summary>The splash while the app starts (kam: "the initialization of the app must also show a slpash and
    /// loading of P11"): P11's logo on the site's ink (kam: "in the splash show the the logo"), no Unity logo; the
    /// app's own "Loading P11…" page follows.</summary>
    static void Splash()
    {
        const string Logo = "Assets/P11/App/Resources/P11/mark.png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(Logo);
        if (importer.textureType != TextureImporterType.Sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.SaveAndReimport();
        }
        PlayerSettings.SplashScreen.show = true;
        PlayerSettings.SplashScreen.showUnityLogo = false;
        PlayerSettings.SplashScreen.drawMode = PlayerSettings.SplashScreen.DrawMode.AllSequential;
        PlayerSettings.SplashScreen.animationMode = PlayerSettings.SplashScreen.AnimationMode.Static;
        PlayerSettings.SplashScreen.unityLogoStyle = PlayerSettings.SplashScreen.UnityLogoStyle.LightOnDark;
        PlayerSettings.SplashScreen.backgroundColor = new Color32(0x11, 0x12, 0x1D, 0xFF);
        PlayerSettings.SplashScreen.overlayOpacity = 0f;
        PlayerSettings.SplashScreen.logos = new[]
        {
            PlayerSettings.SplashScreenLogo.Create(2f, AssetDatabase.LoadAssetAtPath<Sprite>(Logo)),
        };
    }
}
