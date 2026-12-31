// The p11-app's builds (ADR-0297): run by p11's `make app-macos` and `make app-ios` in Unity's batch mode.
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class AppBuild
{
    const string Scene = "Assets/Football/Scenes/Matchday.unity";

    /// <summary>The macOS app, Builds/Release/P11.app; a development build with <c>-p11Development</c>, Builds/Debug/P11.app
    /// (kam: "create Debug and Release dirs and in each have only P11.app")
    /// (its development arguments, signing in and screenshots, only in it, kam).</summary>
    public static void MacOS()
    {
        bool development = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-p11Development") >= 0;
        PlayerSettings.productName = "P11";
        PlayerSettings.companyName = "DeKrypt BV";
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.prompteleven.p11");
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1600;
        PlayerSettings.defaultScreenHeight = 900;
        PlayerSettings.resizableWindow = true;
        Splash();
        Icon();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { Scene },
            target = BuildTarget.StandaloneOSX,
            locationPathName = development ? "Builds/Debug/P11.app" : "Builds/Release/P11.app",
            options = development ? BuildOptions.Development : BuildOptions.None,
        });
        Debug.Log($"[p11] the macOS build: {report.summary.result}, {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors");
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    /// <summary>The iOS app as an Xcode project, Builds/iOS (phase 1.7); a development build with <c>-p11Development</c>; for the
    /// simulator, Builds/iOS-simulator, with <c>-p11Simulator</c>. Xcode builds and signs it (`make app-ios`), so no signing team is kept here.</summary>
    public static void IOS()
    {
        bool development = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-p11Development") >= 0;
        bool simulator = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-p11Simulator") >= 0;
        var ios = UnityEditor.Build.NamedBuildTarget.iOS;
        PlayerSettings.productName = "P11";
        PlayerSettings.companyName = "DeKrypt BV";
        PlayerSettings.SetApplicationIdentifier(ios, "com.prompteleven.p11");
        PlayerSettings.SetScriptingBackend(ios, ScriptingImplementation.IL2CPP);
        // protobuf and the JSON models are reached by reflection: only Unity's and .NET's own unused code is stripped
        PlayerSettings.SetManagedStrippingLevel(ios, ManagedStrippingLevel.Minimal);
        PlayerSettings.iOS.sdkVersion = simulator ? iOSSdkVersion.SimulatorSDK : iOSSdkVersion.DeviceSDK;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;
        PlayerSettings.iOS.appleEnableAutomaticSigning = true;
        Splash();
        Icon();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { Scene },
            target = BuildTarget.iOS,
            targetGroup = BuildTargetGroup.iOS,
            locationPathName = simulator ? "Builds/iOS-simulator" : "Builds/iOS",
            options = development ? BuildOptions.Development : BuildOptions.None,
        });
        Debug.Log($"[p11] the iOS build: {report.summary.result}, {report.summary.totalErrors} errors");
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    /// <summary>The app's icon on every platform: P11's logo alone on the site's ink, square (kam: "the icon must have only the
    /// logo, no text"; before: "use the p11 logo
    /// for the icon", "i meant the app icon in macos and other platrfomrs. use the p11 logo. must show the name and the logo").</summary>
    static void Icon()
    {
        const string Path = "Assets/P11/App/Splash/icon.png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(Path);
        if (importer != null && importer.textureType != TextureImporterType.Default)
        {
            importer.textureType = TextureImporterType.Default;
            importer.SaveAndReimport();
        }
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(Path);
        PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Application);
    }

    /// <summary>The splash while the app starts (kam: "the initialization of the app must also show a slpash and
    /// loading of P11"): P11's logo over its wordmark on the site's ink (kam: "the splash was ok, why di you change
    /// it,i just said add the logo too"), no Unity logo; the app's own "Loading P11…" page follows. The image is the
    /// two composed (Assets/P11/App/Splash/splash.png): Unity's splash shows one at a time.</summary>
    static void Splash()
    {
        const string Logo = "Assets/P11/App/Splash/splash.png";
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
