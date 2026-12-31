// Android's side of KeychainTokenStore (P11 todo 2.1.5): the Protocol code knows no engine, so the calls to Java are here.
#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using P11.Protocol;
using UnityEngine;

sealed class AndroidSecure : ISecureItems
{
    const string Java = "com.prompteleven.p11.P11Keystore";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Begin() => KeychainTokenStore.Android = new AndroidSecure();

    /// <summary>A call to Java from whichever thread: the store is read off the app's own, which Java must be told of.</summary>
    static T Call<T>(Func<AndroidJavaClass, AndroidJavaObject, T> call)
    {
        AndroidJNI.AttachCurrentThread();
        using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
        using var java = new AndroidJavaClass(Java);
        return call(java, activity);
    }

    public string Read(string item) => Call((java, on) => java.CallStatic<string>("read", on, item));
    public void Write(string item, string text) => Call((java, on) => java.CallStatic<bool>("write", on, item, text));
    public void Delete(string item) => Call((java, on) => { java.CallStatic("delete", on, item); return true; });
}
#endif
