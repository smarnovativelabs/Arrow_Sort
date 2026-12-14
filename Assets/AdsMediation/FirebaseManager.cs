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
                    isInitialized = true;
                    while (pendingJourney.Count != 0)
                    {
                        var item = pendingJourney.Dequeue();
                        FirebaseAnalytics.LogEvent(item.name, item.parameters);
                    }
                    Remoteconfig.instance?.InitializeRemoteConfig();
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
        if(!isInitialized||string.IsNullOrEmpty(eventName))return;
        Firebase.Analytics.FirebaseAnalytics.LogEvent(eventName.Length>40?eventName.Substring(0,40):eventName);
    }
    public void TrackJourney(string name, params Parameter[] parameters)
    {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (unavailable) return;
        if (isInitialized) FirebaseAnalytics.LogEvent(name, parameters);
        else
        {
            if (pendingJourney.Count == 64) pendingJourney.Dequeue();
            pendingJourney.Enqueue((name, parameters));
        }
#endif
    }

    public void CallAdImpressionEvent(string name,Firebase.Analytics.Parameter[] parameters)
    {if(isInitialized)Firebase.Analytics.FirebaseAnalytics.LogEvent(name,parameters);}
    void OnDestroy(){if(instance==this)instance=null;}
}
