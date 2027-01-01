using System;
using System.Runtime.InteropServices;
using UnityEngine;
using P11.Protocol.Rest;
using GameAnalyticsSDK.Setup;
using GA = GameAnalyticsSDK.GameAnalytics;

// Consent belongs to one account on this device. The SDK only receives fixed event names.
internal sealed partial class AppAnalytics
{
    internal interface ISdk
    {
        void Start();
        void Stop();
        void Track(string name, float? value);
        void Resource(bool source, string category, float amount);
        void Purchase(int cents);
    }

    readonly ISdk sdk;
    string preference;
    bool paused, active;

    internal AppAnalytics(ISdk sdk) => this.sdk = sdk;

    internal bool Available => preference != null;
    internal bool Enabled { get; private set; }

    internal static string Preference(string server, string account) =>
        "p11.analytics.v2." + Hash128.Compute(server + "\n" + account);

    static AppAnalytics current;
    P11Rest api;
    internal bool Active => active && api?.Lifetime.IsCancellationRequested != true;

    internal static AppAnalytics For(P11Rest client) =>
        client != null && current?.api == client && current.Active ? current : null;

    internal void SignIn(string server, string account, P11Rest client = null, bool restored = false)
    {
        SignOut();
        if (string.IsNullOrEmpty(account)) return;
        api = client;
        if (api != null) current = this;
        preference = Preference(server, account);
        Enabled = PlayerPrefs.GetInt(preference, 0) == 1;
        UpdateSession();
        if (Active && api != null)
        {
            Track(restored ? "Account:Restored" : "Account:Login");
            if (!restored) Once("Onboarding:FirstLogin");
        }
    }

    internal void SignOut()
    {
        EndObservation();
        if (current == this) current = null;
        api = null;
        preference = null;
        Enabled = false;
        UpdateSession();
    }

    internal void SetEnabled(bool enabled)
    {
        if (!Available) return;
        if (!enabled && Enabled)
        {
            EndObservation(false);
            ClearEconomy();
        }
        Enabled = enabled;
        UpdateSession();
        PlayerPrefs.SetInt(preference, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }

    internal void Pause(bool value)
    {
        if (value) Screen(null, 0);
        else nextLedger = 0;
        paused = value;
        UpdateSession();
    }

    void UpdateSession()
    {
        bool start = Enabled && !paused;
        if (start == active) return;
        active = false;
        try
        {
            if (start) sdk.Start();
            else sdk.Stop();
            active = start;
            if (start && api != null)
            {
                FirstSession();
                BeginEconomy();
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[p11] GameAnalytics session unavailable ({e.GetType().Name}).");
        }
    }

    void Submit(Action send)
    {
        if (!Active) return;
        try { send(); }
        catch (Exception e) { Debug.LogWarning($"[p11] GameAnalytics event skipped ({e.GetType().Name})."); }
    }

    // Only pass literals or values from a closed set. Never include API text, links or IDs.
    internal void Track(string name, float? value = null)
    {
        if (Active && !string.IsNullOrEmpty(name)) Submit(() => sdk.Track(name, value));
    }

    internal void Once(string name, float? value = null)
    {
        if (!Active || PlayerPrefs.HasKey(preference + name)) return;
        Track(name, value);
        PlayerPrefs.SetInt(preference + name, 1);
    }

    internal void MatchSelected(bool live) => Track(live ? "Match:Selected:Live" : "Match:Selected:Replay");

    internal static AppAnalytics Create()
    {
        // Accessing GA.SettingsGA in the Editor would create a settings asset.
        if (Application.isEditor || Application.isBatchMode) return null;
        // The 8.4.0 macOS plug-in only ships an arm64 slice.
        if (Application.platform == RuntimePlatform.OSXPlayer &&
            RuntimeInformation.ProcessArchitecture != Architecture.Arm64) return null;
        try
        {
            var settings = Resources.Load<Settings>("GameAnalytics/Settings");
            return Configured(settings, Application.platform) ? new AppAnalytics(new Sdk()) : null;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[p11] GameAnalytics settings unavailable ({e.GetType().Name}).");
            return null;
        }
    }

    internal static bool Configured(Settings settings, RuntimePlatform platform)
    {
        if (!settings) return false;
        int i = settings.Platforms.IndexOf(platform);
        if (i < 0 || i >= settings.Build.Count) return false;
        static bool Key(string key, int length) => key?.Length == length &&
            System.Text.RegularExpressions.Regex.IsMatch(key, @"^[a-zA-Z0-9]+\z");
        return Key(settings.GetGameKey(i), 32) && Key(settings.GetSecretKey(i), 40);
    }

    sealed class Sdk : ISdk
    {
        public void Start()
        {
            if (GA.Initialized)
            {
                GA.SetEnabledEventSubmission(true);
                GA.StartSession();
                return;
            }

            var settings = GA.SettingsGA;
            settings.Build[settings.Platforms.IndexOf(Application.platform)] = Application.version;
            if (!settings.ResourceCurrencies.Contains("Tokens")) settings.ResourceCurrencies.Add("Tokens");
            if (!settings.ResourceItemTypes.Contains("Economy")) settings.ResourceItemTypes.Add("Economy");
            settings.UseManualSessionHandling = true;
            settings.SubmitErrors = settings.NativeErrorReporting = false;
            settings.SubmitFpsAverage = settings.SubmitFpsCritical = false;
            settings.EnableFPSHistogram = settings.EnableMemoryHistogram = settings.EnableHardwareTracking = false;
            settings.EnableSDKInitEvent = settings.EnableMemoryTracking = false;
            GA.EnableAdvertisingIdTracking(false);
            var tracker = new GameObject("GameAnalytics");
            tracker.AddComponent<GA>();
            try { GA.Initialize(); } // Starts the first session.
            catch
            {
                UnityEngine.Object.Destroy(tracker);
                throw;
            }
        }

        public void Stop()
        {
            try { GA.EndSession(); }
            finally { GA.SetEnabledEventSubmission(false, doCache: false); }
        }

        public void Track(string name, float? value)
        {
            if (value.HasValue) GA.NewDesignEvent(name, value.Value);
            else GA.NewDesignEvent(name);
        }

        public void Resource(bool source, string category, float amount) =>
            GA.NewResourceEvent(source ? GameAnalyticsSDK.GAResourceFlowType.Source :
                GameAnalyticsSDK.GAResourceFlowType.Sink, "Tokens", amount, "Economy", category);

        public void Purchase(int cents) => GA.NewBusinessEvent("EUR", cents, "Tokens", "OneOff", "Wallet");
    }
}
