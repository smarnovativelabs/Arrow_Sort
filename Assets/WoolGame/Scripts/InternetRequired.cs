using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace GameConnectivity
{
    [DefaultExecutionOrder(-10000)]
    internal sealed class InternetRequired : MonoBehaviour
    {
        internal bool CanPlay { get; private set; }

        private const float PollSeconds = 1f;
        private const float OfflineProbeSeconds = 2f;
        private const float OnlineProbeSeconds = 15f;
        private static readonly string[] ProbeUrls =
        {
            "https://connectivitycheck.gstatic.com/generate_204",
            "https://cp.cloudflare.com/generate_204"
        };

        private GameObject overlay;
        private RectTransform safeContent;
        private Text heading;
        private EventSystem blockedEventSystem;
        private bool previousNavigation;
        private bool holdingPause;
        private bool suspended;
        private float previousTimeScale;
        private bool previousAudioPaused;
        private float nextCheck;
        private float nextProbe;
        private Coroutine probe;
        private UnityWebRequest activeRequest;
        private Rect lastSafe;
        private Vector2Int lastSize;

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject connectivity;
        private bool useNativeAndroidCheck = true;
        private bool wasAndroidValidated;
#endif

        private void Awake()
        {
            CheckConnection();
            if (!CanPlay && !holdingPause) SetConnection(null);
        }

        private void Update()
        {
            if (!suspended && Time.realtimeSinceStartup >= nextCheck)
                CheckConnection();

            if (!CanPlay)
            {
                BlockNavigation();
                UpdateLayout();
            }
        }

        private void LateUpdate()
        {
            // A scene can clear its own pause during initialization. Keep time frozen until the connection returns.
            if (!holdingPause || Time.timeScale == 0f)
                return;

            previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;
        }

        private void CheckConnection()
        {
            float now = Time.realtimeSinceStartup;
            nextCheck = now + PollSeconds;
#if UNITY_ANDROID && !UNITY_EDITOR
            bool? androidStatus = null;
            if (useNativeAndroidCheck)
            {
                try
                {
                    androidStatus = ReadAndroidConnection();
                }
                catch (AndroidJavaException error)
                {
                    Debug.LogWarning("Android network status unavailable. Using HTTPS connection checks. " + error.Message);
                    useNativeAndroidCheck = false;
                }
            }

            if (androidStatus.HasValue)
            {
                CancelProbe();
                nextProbe = 0f;
                wasAndroidValidated = androidStatus.Value;
                SetConnection(androidStatus.Value);
                return;
            }

            // An unvalidated Android network may still reach the internet. Require a successful HTTPS check.
            if (wasAndroidValidated)
            {
                wasAndroidValidated = false;
                SetConnection(null);
            }
#else
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                CancelProbe();
                nextProbe = 0f;
                SetConnection(false);
                return;
            }
#endif

            if (probe == null && now >= nextProbe)
                probe = StartCoroutine(ProbeInternet());
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private bool? ReadAndroidConnection()
        {
            if (connectivity == null)
            {
                var context = UnityEngine.Android.AndroidApplication.currentContext;
                if (context == null) return null;
                connectivity = context.Call<AndroidJavaObject>("getSystemService", "connectivity");
                if (connectivity == null) return null;
            }

            using var network = connectivity.Call<AndroidJavaObject>("getActiveNetwork");
            if (network == null) return false;
            using var capabilities = connectivity.Call<AndroidJavaObject>("getNetworkCapabilities", network);
            const int Internet = 12;
            const int Validated = 16;
            return capabilities != null && capabilities.Call<bool>("hasCapability", Internet)
                && capabilities.Call<bool>("hasCapability", Validated) ? true : null;
        }
#endif

        private IEnumerator ProbeInternet()
        {
            foreach (string url in ProbeUrls)
            {
                activeRequest = UnityWebRequest.Get(url);
                activeRequest.timeout = 4;
                activeRequest.redirectLimit = 0;
                yield return activeRequest.SendWebRequest();
                bool reached = activeRequest.result == UnityWebRequest.Result.Success && activeRequest.responseCode == 204;
                ReleaseRequest();
                if (reached)
                {
                    CompleteProbe(true);
                    yield break;
                }
            }
            CompleteProbe(false);
        }

        private void CompleteProbe(bool available)
        {
            probe = null;
            nextProbe = Time.realtimeSinceStartup + (available ? OnlineProbeSeconds : OfflineProbeSeconds);
            SetConnection(available);
        }

        private void CancelProbe()
        {
            if (probe == null) return;
            StopCoroutine(probe);
            probe = null;
            ReleaseRequest();
        }

        private void ReleaseRequest()
        {
            activeRequest?.Dispose();
            activeRequest = null;
        }

        private void OnApplicationPause(bool isPaused)
        {
            suspended = isPaused;
            CancelProbe();
            nextProbe = 0f;
            if (isPaused)
                SetConnection(null);
            else
                CheckConnection();
        }

        private void SetConnection(bool? available)
        {
            CanPlay = available == true;
            if (CanPlay)
            {
                if (overlay) overlay.SetActive(false);
                ReleasePause();
                return;
            }

            if (!holdingPause)
            {
                previousTimeScale = Time.timeScale;
                previousAudioPaused = AudioListener.pause;
                holdingPause = true;
                Time.timeScale = 0f;
                AudioListener.pause = true;
            }

            BlockNavigation();
            if (!overlay) CreateOverlay();
            overlay.SetActive(true);
            string message = available.HasValue ? "No internet connection" : "Checking internet connection";
            if (heading.text != message) heading.text = message;
            UpdateLayout();
        }

        private void BlockNavigation()
        {
            var active = EventSystem.current;
            if (blockedEventSystem == active) return;
            RestoreNavigation();
            if (!active) return;

            blockedEventSystem = active;
            previousNavigation = active.sendNavigationEvents;
            active.sendNavigationEvents = false;
            active.SetSelectedGameObject(null);
        }

        private void RestoreNavigation()
        {
            if (blockedEventSystem)
                blockedEventSystem.sendNavigationEvents = previousNavigation;
            blockedEventSystem = null;
        }

        private void ReleasePause()
        {
            RestoreNavigation();
            if (!holdingPause) return;
            holdingPause = false;
            if (Time.timeScale == 0f) Time.timeScale = previousTimeScale;
            AudioListener.pause = previousAudioPaused;
        }

        private void CreateOverlay()
        {
            overlay = new GameObject("Offline Overlay", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            overlay.transform.SetParent(transform, false);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var shade = CreateImage("Input blocker", overlay.transform, new Color(.015f, .026f, .067f, .92f));
            Stretch(shade.rectTransform, Vector2.zero, Vector2.one, Vector2.zero);
            safeContent = new GameObject("Safe Area", typeof(RectTransform)).GetComponent<RectTransform>();
            safeContent.SetParent(shade.transform, false);

            var edge = CreateImage("Connection card", safeContent, new Color(.20f, .45f, .71f));
            Stretch(edge.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero);
            var card = CreateImage("Card background", edge.transform, new Color(.035f, .088f, .18f));
            Stretch(card.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f));

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            heading = CreateLabel("Connection status", card.transform, font, FontStyle.Bold, Color.white,
                new Vector2(.06f, .52f), new Vector2(.94f, .89f), 42);
            CreateLabel("Connection instructions", card.transform, font, FontStyle.Normal, new Color(.81f, .90f, 1f),
                new Vector2(.06f, .12f), new Vector2(.94f, .48f), 32).text = "Please connect to the internet.";
        }

        private void UpdateLayout()
        {
            if (!safeContent) return;
            var size = new Vector2Int(Screen.width, Screen.height);
            Rect safe = Screen.safeArea;
            if (size.x <= 0 || size.y <= 0 || (size == lastSize && safe == lastSafe))
                return;

            lastSize = size;
            lastSafe = safe;
            if (safe.width <= 0 || safe.height <= 0 || safe.xMax > size.x || safe.yMax > size.y)
                safe = new Rect(0f, 0f, size.x, size.y);

            Stretch(safeContent, new Vector2(safe.xMin / size.x, safe.yMin / size.y),
                new Vector2(safe.xMax / size.x, safe.yMax / size.y), Vector2.zero);

            float width = Mathf.Min(safe.width * .86f, safe.height * .92f, 760f);
            var card = (RectTransform)safeContent.GetChild(0);
            card.sizeDelta = new Vector2(width, width * .34f);
        }

        private static Image CreateImage(string name, Transform parent, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            return image;
        }

        private static Text CreateLabel(string name, Transform parent, Font font, FontStyle style, Color color,
            Vector2 min, Vector2 max, int maxSize)
        {
            var label = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(parent, false);
            label.font = font;
            label.fontStyle = style;
            label.color = color;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 12;
            label.resizeTextMaxSize = maxSize;
            Stretch(label.rectTransform, min, max, Vector2.zero);
            return label;
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max, Vector2 inset)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = inset;
            rect.offsetMax = -inset;
        }

        private void OnDestroy()
        {
            CancelProbe();
            ReleasePause();
#if UNITY_ANDROID && !UNITY_EDITOR
            connectivity?.Dispose();
#endif
        }
    }
}
