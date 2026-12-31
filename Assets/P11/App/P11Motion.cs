using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Read the system preference when the app opens or returns from settings.</summary>
internal static class P11Motion
{
    static readonly CustomStyleProperty<int> EntryMs = new CustomStyleProperty<int>("--p11-entry-ms");

    // Start after the panel has inherited its theme. Translate never changes the layout or scroll range.
    internal static void Enter(VisualElement surface)
    {
        if (!surface.ClassListContains("entering"))
            surface.RegisterCallback<GeometryChangedEvent>(BeginEntry);
    }

    static void BeginEntry(GeometryChangedEvent evt)
    {
        var surface = (VisualElement)evt.currentTarget;
        surface.UnregisterCallback<GeometryChangedEvent>(BeginEntry);
        if (!surface.customStyle.TryGetValue(EntryMs, out int duration) || duration <= 0) return;

        surface.AddToClassList("entering");
        double start = Time.realtimeSinceStartupAsDouble;
        IVisualElementScheduledItem timer = null;
        void Step()
        {
            double elapsed = (Time.realtimeSinceStartupAsDouble - start) * 1000;
            if (elapsed >= duration || !surface.customStyle.TryGetValue(EntryMs, out int ms) || ms <= 0)
            {
                timer.Pause();
                surface.style.opacity = StyleKeyword.Null;
                surface.style.translate = StyleKeyword.Null;
                surface.RemoveFromClassList("entering");
                return;
            }
            float remaining = 1 - (float)(elapsed / duration);
            remaining *= remaining;
            surface.style.opacity = 1 - .25f * remaining;
            surface.style.translate = new Translate(0, 4 * remaining);
        }
        timer = surface.schedule.Execute(Step).Every(1);
        Step();
    }

    internal static void Refresh(VisualElement root)
    {
        root.EnableInClassList("reduced-motion", Reduced());
    }

#if UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
    const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC)] static extern IntPtr objc_getClass(string name);
    [DllImport(ObjC)] static extern IntPtr sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr GetObject(IntPtr target, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern byte GetBool(IntPtr target, IntPtr selector);
#elif UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
    [DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint action, uint param, out int value, uint flags);
#elif UNITY_IOS && !UNITY_EDITOR
    [DllImport("__Internal")] static extern byte UIAccessibilityIsReduceMotionEnabled();
#endif

    static bool Reduced()
    {
#if UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
        var workspace = GetObject(objc_getClass("NSWorkspace"), sel_registerName("sharedWorkspace"));
        return GetBool(workspace, sel_registerName("accessibilityDisplayShouldReduceMotion")) != 0;
#elif UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        const uint getClientAreaAnimation = 0x1042;
        return SystemParametersInfoW(getClientAreaAnimation, 0, out int enabled, 0) && enabled == 0;
#elif UNITY_IOS && !UNITY_EDITOR
        return UIAccessibilityIsReduceMotionEnabled() != 0;
#elif UNITY_ANDROID && !UNITY_EDITOR
        // The app targets API 26 and later.
        using var animator = new AndroidJavaClass("android.animation.ValueAnimator");
        return !animator.CallStatic<bool>("areAnimatorsEnabled");
#else
        return false;
#endif
    }
}
