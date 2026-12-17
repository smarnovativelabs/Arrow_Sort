using System;
using System.Collections;
using System.Collections.Generic;
using Firebase;
using Firebase.Analytics;
using Firebase.Extensions;
using UnityEngine;
public sealed class FirebaseManager : MonoBehaviour
{
    public static FirebaseManager instance;
    public bool isInitialized=false;
    bool pending, unavailable;
    readonly Queue<(string name, Parameter[] parameters)> pendingJourney = new();

    public static FirebaseManager Ensure()
    {
        if (instance) return instance;
        var root = new GameObject("Firebase");
        DontDestroyOnLoad(root);
        return root.AddComponent<FirebaseManager>();
    }
    void Awake(){if(instance&&instance!=this){Destroy(this);return;}instance=this;}
    public void InitializeAfterStartup()
    {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        StartCoroutine(InitializeNextFrame());
#endif
    }

    private IEnumerator InitializeNextFrame()
    {
        yield return null;
        InitializeFirebase();
    }

    public void InitializeFirebase()
    {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (pending || isInitialized || unavailable) return;
        pending = true;
        try
        {
            FirebaseApp.CheckAndFixDependenciesAsync().ContinueWithOnMainThread(task =>
            {
                if (!this) return;
                pending = false;
                if (!task.IsCompletedSuccessfully || task.Result != DependencyStatus.Available)
                {
                    MarkUnavailable("Firebase dependencies unavailable.");
                    return;
                }

                try
                {
                    var app = FirebaseApp.DefaultInstance;
                    if (string.IsNullOrEmpty(app.Options.AppId))
                    {
                        MarkUnavailable("Missing Firebase App ID.");
                        return;
                    }
                    isInitialized = true;
                    Debug.Log("Arrow Sort Firebase Analytics initialized.");
                    while (pendingJourney.Count != 0)
                    {
                        var item = pendingJourney.Dequeue();
                        SendEvent(item.name, item.parameters);
                    }
                    // Optional Remote Config must not disable Analytics if its SDK is unavailable.
                    if (Remoteconfig.instance)
                    {
                        try { Remoteconfig.instance.InitializeRemoteConfig(); }
                        catch (Exception error) { Debug.LogWarning("Remote Config unavailable: " + error.Message); }
                    }
                }
                catch (Exception error)
                {
                    MarkUnavailable(error.Message);
                }
            });
        }
        catch (Exception error)
        {
            MarkUnavailable(error.Message);
        }
#endif
    }
    private void MarkUnavailable(string reason)
    {
        pending = isInitialized = false;
        unavailable = true;
        pendingJourney.Clear();
        Debug.LogWarning("Firebase unavailable; continuing with local settings. " + reason);
    }

    public bool GetFirebaseResponse()=>!pending;
    public void CallFirebasEvent(string eventName)
    {
        if (!string.IsNullOrEmpty(eventName)) TrackJourney(eventName);
    }

    private static void SendEvent(string name, Parameter[] parameters)
    {
        try { FirebaseAnalytics.LogEvent(name, parameters); }
        catch (Exception error) { Debug.LogWarning("Firebase event failed: " + name + " (" + error.GetType().Name + ")"); }
    }
    public void TrackJourney(string name, params Parameter[] parameters)
    {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (unavailable || string.IsNullOrEmpty(name)) return;
        if (name.Length > 40) name = name.Substring(0, 40);
        if (isInitialized) SendEvent(name, parameters);
        else
        {
            if (pendingJourney.Count == 64) pendingJourney.Dequeue();
            pendingJourney.Enqueue((name, parameters));
        }
#endif
    }

    public void CallAdImpressionEvent(string name,Firebase.Analytics.Parameter[] parameters)
    => TrackJourney(name, parameters);
    void OnDestroy(){if(instance==this)instance=null;}
}
