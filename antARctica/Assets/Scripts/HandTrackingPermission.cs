using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

// Android XR delivers no hand-joint data until the user grants HAND_TRACKING at runtime.
public static class HandTrackingPermission
{
    const string k_Permission = "android.permission.HAND_TRACKING";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Request()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!Permission.HasUserAuthorizedPermission(k_Permission))
            Permission.RequestUserPermission(k_Permission);
#endif
    }
}
