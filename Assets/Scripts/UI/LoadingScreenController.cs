// LoadingScreenController.cs
// Location: Assets/Scripts/UI/LoadingScreenController.cs
//
// Shown once, at game launch. Lives in LoadingScene, a tiny scene that sits at
// the TOP of the build's scene list. It:
//
//   1. shows screenshots that slowly crossfade, with the logo fading in and out
//   2. loads the gameplay scene in the background while that plays
//   3. fades away once the game is loaded AND the minimum time has passed
//
// ADDING IMAGES: drop them in Assets/Resources/LoadingScreens/. That's all.
//   - The file called Logo.png is the logo (transparent PNG).
//   - Every other image in the folder is a screenshot.
//   LoadingScreenImageImporter.cs sets their import settings for you.
//
// Like ScreenFadeUI, the UI is a few plain elements, so it is built in code
// (no UXML/USS to assign). Sizes are percentages, so 16:9 and the Steam
// Deck's 16:10 both work.
//
// Setup: in LoadingScene, an empty GameObject "LoadingScreen" + this component.

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace RelaxingDrive.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class LoadingScreenController : MonoBehaviour
    {
        // Path INSIDE any Resources folder, so no "Assets/Resources/" and no extension.
        private const string ImageFolder = "LoadingScreens";
        private const string LogoFileName = "Logo";

        // Unity stops at 0.9 while it waits for permission to switch scenes.
        private const float LoadedProgress = 0.9f;

        // Longest time step one frame may count for. The scene switch freezes the
        // game briefly; without this cap the next fade would jump straight to its end.
        private const float MaxStepSeconds = 0.05f;

        [Header("Scene To Load")]
        [Tooltip("Must match the scene's name in the Build Profiles scene list.")]
        [SerializeField] private string gameplaySceneName = "RCC_City_CarSelectionWithLoadedScene";

        [Header("Timing (seconds)")]
        [Tooltip("The loading screen always stays at least this long. Try 12 while judging screenshots.")]
        [SerializeField, Min(0f)] private float minimumSeconds = 4f;
        [Tooltip("How long each screenshot rests between crossfades.")]
        [SerializeField, Min(0f)] private float holdSeconds = 2f;
        [Tooltip("Length of each crossfade.")]
        [SerializeField, Min(0.05f)] private float crossfadeSeconds = 1f;
        [Tooltip("Pause after the game scene opens, so the car and camera settle out of sight.")]
        [SerializeField, Min(0f)] private float settleSeconds = 0.5f;
        [Tooltip("Final fade from the loading screen into the game.")]
        [SerializeField, Min(0.05f)] private float fadeOutSeconds = 1.5f;

        [Header("Screenshots")]
        [Tooltip("On = different order every launch. Off = file name order.")]
        [SerializeField] private bool shuffle = true;
        [Tooltip("Seen for a moment before the first screenshot appears.")]
        [SerializeField] private Color backgroundColour = new Color(20f / 255f, 17f / 255f, 12f / 255f);

        [Header("Logo")]
        [Tooltip("Off = logo fades in and out with alternate screenshots. On = it stays once shown.")]
        [SerializeField] private bool keepLogoOnScreen = false;
        [Tooltip("Logo area, as a % of the screen. The logo keeps its own shape inside it.")]
        [SerializeField, Range(10f, 100f)] private float logoWidthPercent = 45f;
        [SerializeField, Range(5f, 100f)] private float logoHeightPercent = 35f;
        [Tooltip("Distance from the top of the screen, in %.")]
        [SerializeField, Range(0f, 90f)] private float logoTopPercent = 8f;

        [Header("References (auto-filled if left empty)")]
        [SerializeField] private UIDocument uiDocument;
        [Tooltip("Use the same Panel Settings asset as the HUD.")]
        [SerializeField] private PanelSettings panelSettings;
        [Tooltip("Above everything else: HUD 0, toast 40, dialogue 50, screen fade 90.")]
        [SerializeField] private float sortOrder = 1000f;

        [Header("Debug")]
        [SerializeField] private bool showDebugLogs = true;

        private readonly List<Texture2D> shots = new List<Texture2D>();
        private Texture2D logoTexture;

        private VisualElement overlay;    // whole loading screen
        private VisualElement frontShot;  // fades in, on top
        private VisualElement backShot;   // the previous screenshot, underneath
        private VisualElement logo;

        private float shownSeconds;

        #region Unity Lifecycle

        private void Awake()
        {
            if (uiDocument == null)
            {
                uiDocument = GetComponent<UIDocument>(); // RequireComponent guarantees one
                Debug.LogWarning("[LoadingScreen] 'uiDocument' slot was empty - using the one on this GameObject.", this);
            }

            // Survive the scene switch, so we can fade out OVER the running game.
            // DontDestroyOnLoad only works on objects with no parent.
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);

            SetUpDocument();
            LoadImages();
        }

        // Unity runs Start as a coroutine when it returns IEnumerator.
        private IEnumerator Start()
        {
            BuildUI();
            yield return null; // let the dark background draw before the heavy work starts

            AsyncOperation load = BeginLoading();
            if (load == null) yield break; // BeginLoading has logged why

            yield return PlaySlideshowUntilLoaded(load);

            Log($"Loaded - opening the game after {shownSeconds:0.0}s");
            load.allowSceneActivation = true;
            while (!load.isDone) yield return null;

            yield return Animate(settleSeconds, null);
            yield return Animate(fadeOutSeconds, t =>
            {
                if (overlay != null) overlay.style.opacity = 1f - t;
            });

            yield return CleanUp();
        }

        #endregion

        #region Loading

        /// <summary>Starts loading in the background, but holds the switch until we allow it.</summary>
        private AsyncOperation BeginLoading()
        {
            AsyncOperation load = null;

            if (Application.CanStreamedLevelBeLoaded(gameplaySceneName))
            {
                load = SceneManager.LoadSceneAsync(gameplaySceneName, LoadSceneMode.Single);
            }
            else if (SceneManager.sceneCountInBuildSettings > 1)
            {
                // A renamed scene shouldn't leave players stuck here: try the next one in the list.
                Debug.LogError($"[LoadingScreen] Scene '{gameplaySceneName}' isn't in the build's scene list. " +
                               "Loading the second scene in the list instead - fix 'Gameplay Scene Name'.", this);
                load = SceneManager.LoadSceneAsync(1, LoadSceneMode.Single);
            }

            if (load == null)
            {
                Debug.LogError($"[LoadingScreen] Couldn't load '{gameplaySceneName}'. Add LoadingScene (first) and " +
                               "the gameplay scene to File > Build Profiles > Scene List.", this);
                return null;
            }

            load.allowSceneActivation = false;
            return load;
        }

        #endregion

        #region Slideshow

        private IEnumerator PlaySlideshowUntilLoaded(AsyncOperation load)
        {
            int slide = 0;

            while (true)
            {
                yield return CrossfadeTo(slide);

                // Only leave while a picture is RESTING. The scene switch freezes the
                // screen briefly: unnoticeable on a still image, ugly halfway through a fade.
                float held = 0f;
                while (held < holdSeconds || !HasNextSlide())
                {
                    if (IsReady(load)) yield break;
                    held += Tick();
                    yield return null;
                }

                if (IsReady(load)) yield break;
                slide++;
            }
        }

        private bool IsReady(AsyncOperation load) =>
            load.progress >= LoadedProgress && shownSeconds >= minimumSeconds;

        // With one screenshot there is nothing to fade to, unless the logo comes and goes.
        private bool HasNextSlide() =>
            shots.Count > 1 || (logoTexture != null && !keepLogoOnScreen);

        /// <summary>Fades to a slide. The logo joins slides 0, 2, 4... or stays on throughout.</summary>
        private IEnumerator CrossfadeTo(int slide)
        {
            if (overlay == null) yield break; // no UI - the game still loads

            bool changeShot = shots.Count > 0 && (slide == 0 || shots.Count > 1);
            if (changeShot)
            {
                // The old front picture becomes the back one and stays fully visible while
                // the new one fades in over it. Fading both would dip to dark in the middle.
                VisualElement previous = frontShot;
                frontShot = backShot;
                backShot = previous;

                frontShot.style.opacity = 0f;
                frontShot.style.backgroundImage = new StyleBackground(shots[slide % shots.Count]);
                frontShot.BringToFront(); // in front of the other shot (the logo has its own layer)
            }

            float logoFrom = logo.resolvedStyle.opacity;
            if (slide == 0) logoFrom = 0f;
            float logoTo = logoTexture != null && (keepLogoOnScreen || slide % 2 == 0) ? 1f : 0f;

            yield return Animate(crossfadeSeconds, t =>
            {
                if (changeShot) frontShot.style.opacity = t;
                logo.style.opacity = Mathf.Lerp(logoFrom, logoTo, t);
            });
        }

        /// <summary>Calls 'apply' every frame with an eased 0-1 value. Null = just wait.</summary>
        private IEnumerator Animate(float seconds, Action<float> apply)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                elapsed += Tick();
                // SmoothStep eases in and out - softer than a straight line.
                apply?.Invoke(Mathf.SmoothStep(0f, 1f, elapsed / seconds));
                yield return null;
            }
            apply?.Invoke(1f);
        }

        /// <summary>This frame's time step: unscaled (ignores Time.timeScale) and capped.</summary>
        private float Tick()
        {
            float step = Mathf.Min(Time.unscaledDeltaTime, MaxStepSeconds);
            shownSeconds += step;
            return step;
        }

        #endregion

        #region Images

        private void LoadImages()
        {
            foreach (Texture2D texture in Resources.LoadAll<Texture2D>(ImageFolder))
            {
                if (string.Equals(texture.name, LogoFileName, StringComparison.OrdinalIgnoreCase))
                    logoTexture = texture;
                else
                    shots.Add(texture);
            }

            shots.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            if (shuffle) Shuffle(shots);

            if (shots.Count == 0)
                Debug.LogWarning($"[LoadingScreen] No screenshots found in Assets/Resources/{ImageFolder}/ - showing a plain background.", this);
            if (logoTexture == null)
                Debug.LogWarning($"[LoadingScreen] No logo found - add {LogoFileName}.png to Assets/Resources/{ImageFolder}/.", this);

            Log($"Found {shots.Count} screenshot(s), logo: {(logoTexture != null ? "yes" : "no")}");
        }

        /// <summary>Fisher-Yates shuffle: every order is equally likely.</summary>
        private static void Shuffle(List<Texture2D> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        /// <summary>Removes the UI, then frees the pictures' memory for the game.</summary>
        private IEnumerator CleanUp()
        {
            overlay?.RemoveFromHierarchy();
            yield return null; // one frame, so nothing is still drawing the textures

            foreach (Texture2D shot in shots) Resources.UnloadAsset(shot);
            if (logoTexture != null) Resources.UnloadAsset(logoTexture);

            Log("Finished");
            Destroy(gameObject);
        }

        #endregion

        #region UI Setup

        private void SetUpDocument()
        {
            if (panelSettings != null)
                uiDocument.panelSettings = panelSettings;

            if (uiDocument.panelSettings == null)
                Debug.LogError("[LoadingScreen] 'panelSettings' slot is empty - nothing can be drawn (the game will still load).", this);

            uiDocument.sortingOrder = sortOrder;
        }

        private void BuildUI()
        {
            VisualElement root = uiDocument.rootVisualElement;
            if (root == null) return; // SetUpDocument has logged why

            overlay = CreateFullScreenLayer("loading-screen");
            overlay.style.backgroundColor = backgroundColour;

            // Screenshots get their own layer, so swapping them never covers the logo.
            VisualElement shotLayer = CreateFullScreenLayer("loading-shots");
            backShot = CreateShot("loading-shot-a");
            frontShot = CreateShot("loading-shot-b");
            shotLayer.Add(backShot);
            shotLayer.Add(frontShot);

            logo = new VisualElement { name = "loading-logo", pickingMode = PickingMode.Ignore };
            logo.style.position = Position.Absolute;
            logo.style.top = Length.Percent(logoTopPercent);
            logo.style.left = Length.Percent((100f - logoWidthPercent) * 0.5f); // centred
            logo.style.width = Length.Percent(logoWidthPercent);
            logo.style.height = Length.Percent(logoHeightPercent);
            logo.style.opacity = 0f;
            SetBackgroundFit(logo, BackgroundSizeType.Contain); // show all of it
            if (logoTexture != null) logo.style.backgroundImage = new StyleBackground(logoTexture);

            overlay.Add(shotLayer);
            overlay.Add(logo);
            root.Add(overlay);
        }

        private static VisualElement CreateShot(string elementName)
        {
            VisualElement shot = CreateFullScreenLayer(elementName);
            shot.style.opacity = 0f;
            SetBackgroundFit(shot, BackgroundSizeType.Cover); // fill the screen, crop the edges
            return shot;
        }

        private static VisualElement CreateFullScreenLayer(string elementName)
        {
            var layer = new VisualElement { name = elementName, pickingMode = PickingMode.Ignore };
            layer.style.position = Position.Absolute;
            layer.style.left = 0;
            layer.style.top = 0;
            layer.style.right = 0;
            layer.style.bottom = 0;
            return layer;
        }

        private static void SetBackgroundFit(VisualElement element, BackgroundSizeType fit)
        {
            element.style.backgroundSize = new BackgroundSize(fit);
            element.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
            element.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Center);
            element.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
        }

        private void Log(string message)
        {
            if (showDebugLogs) Debug.Log($"[LoadingScreen] {message}", this);
        }

        #endregion

        #region Editor Auto-Fill

#if UNITY_EDITOR
        // LoadingScene has no HUD to borrow Panel Settings from while the game runs,
        // so the slot is filled in the editor, when the component is added.
        private void Reset() => AutoFill();
        private void OnValidate() => AutoFill();

        private void AutoFill()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (panelSettings != null) return;

            string[] guids = AssetDatabase.FindAssets("t:PanelSettings", new[] { "Assets" });
            if (guids.Length == 0) return;

            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
            Debug.LogWarning($"[LoadingScreen] 'panelSettings' slot was empty - auto-filled with '{path}'" +
                             (guids.Length > 1 ? $" (1 of {guids.Length} found - check it's the one the HUD uses)." : "."), this);
        }
#endif

        #endregion
    }
}