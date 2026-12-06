// CollectibleToastUI.cs
// Location: Assets/Scripts/UI/CollectibleToastUI.cs
//
// A small card under the "Day 1 · Morning" label (top-right) that confirms
// a collectible:
//
//   Sausage roll                 Feather
//   New food!                    3 collected
//
// and says so when a source has already given today:
//
//   Sausage roll
//   Already picked one up today
//
// It only LISTENS to CollectibleManager (OnCollected, OnSourceAlreadyUsed).
// The shop, the pickups and the debug keys don't know a toast exists -
// Observer pattern, same as AwardPopupUI listening to AwardManager.
//
// Behaviour:
//   - Several toasts in a row queue up and show one after the other.
//   - Collecting the SAME item again while its toast is up just updates the
//     count and restarts the timer, so quick repeats don't build a long queue.
//   - Timing uses unscaled time, so it still clears while time is frozen
//     (e.g. the planned photo mode).
//
// SELF-SETUP (same as DialogueUIController): own UIDocument, borrows the
// HUD's Panel Settings if it has none, auto-fills CollectibleToast.uxml /
// .uss in the editor, and warns about every empty slot.
//
// Setup: empty GameObject "CollectibleToastUI" + this component. That's it.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using RelaxingDrive.Core;
using RelaxingDrive.Data;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace RelaxingDrive.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class CollectibleToastUI : MonoBehaviour
    {
        // Must match CollectibleToast.uxml / .uss
        private const string ToastName = "collectible-toast";
        private const string IconName = "toast-icon";
        private const string TitleName = "toast-title";
        private const string DetailName = "toast-detail";
        private const string VisibleClass = "toast--visible";
        private const string RefusedClass = "toast--refused";
        private const float FadeSeconds = 0.35f; // keep in sync with the USS transition-duration

        private const string LayoutAssetName = "CollectibleToast";
        private const string StyleAssetName = "CollectibleToast";

        [Header("UI Files (auto-filled in the editor if empty)")]
        [SerializeField] private VisualTreeAsset layout;
        [SerializeField] private StyleSheet styleSheet;
        [Tooltip("Above the HUD (0), below the dialogue box (50).")]
        [SerializeField] private float sortOrder = 40f;

        [Header("References (auto-found if left empty)")]
        [SerializeField] private UIDocument uiDocument;

        [Header("Timing")]
        [Tooltip("How long each toast stays fully visible.")]
        [SerializeField, Min(0.5f)] private float displaySeconds = 2.5f;
        [Tooltip("If lots arrive at once, only the newest few are kept.")]
        [SerializeField, Min(1)] private int maxQueued = 3;

        [Header("Wording")]
        [SerializeField] private string alreadyTodayText = "Already picked one up today";
        [SerializeField] private string alreadyOwnedText = "Already in your collection";

        [Header("Debug")]
        [SerializeField] private bool showDebugLogs = true;

        private struct Toast
        {
            public string Key;     // same key = same toast, so a repeat updates instead of queueing
            public string Title;
            public string Detail;
            public Sprite Icon;
            public bool Refused;
        }

        private VisualElement toast;
        private VisualElement icon;
        private Label titleLabel;
        private Label detailLabel;

        private CollectibleManager manager; // kept so OnDisable unsubscribes from the same instance
        private readonly Queue<Toast> pending = new Queue<Toast>();
        private Toast current;
        private bool isShowing;   // the queue coroutine is running
        private bool isVisible;   // the current toast is fully shown (not fading out)
        private float remaining;  // seconds left for the current toast

        #region Unity Lifecycle

        private void Awake()
        {
            if (uiDocument == null)
            {
                uiDocument = GetComponent<UIDocument>(); // RequireComponent guarantees one
                Debug.LogWarning("[CollectibleToastUI] 'uiDocument' slot was empty - using the one on this GameObject.", this);
            }

            SetUpDocument();
        }

        private void OnEnable()
        {
            QueryElements();

            // Accessing Instance also creates the manager if nothing else has yet.
            manager = CollectibleManager.Instance;
            if (manager != null)
            {
                manager.OnCollected += HandleCollected;
                manager.OnSourceAlreadyUsed += HandleAlreadyUsed;
            }
        }

        private void OnDisable()
        {
            if (manager != null)
            {
                manager.OnCollected -= HandleCollected;
                manager.OnSourceAlreadyUsed -= HandleAlreadyUsed;
            }

            // Coroutines stop when disabled - reset so the queue can restart later.
            isShowing = false;
            isVisible = false;
            pending.Clear();
            if (toast != null) toast.RemoveFromClassList(VisibleClass);
        }

        #endregion

        #region Event Handlers

        private void HandleCollected(CollectibleData item, int amount, int total)
        {
            // First one ever -> "New keepsake!". After that -> "3 collected".
            bool firstEver = total == amount;
            string detail = firstEver
                ? $"New {CategoryWord(item.Category)}!"
                : $"{total} collected";

            Enqueue(new Toast
            {
                Key = item.Id,
                Title = item.DisplayName,
                Detail = detail,
                Icon = item.Icon,
                Refused = false
            });
        }

        private void HandleAlreadyUsed(string sourceId, CollectibleRefresh refresh, CollectibleData item)
        {
            if (item == null) return;

            Enqueue(new Toast
            {
                Key = item.Id + ":refused",
                Title = item.DisplayName,
                Detail = refresh == CollectibleRefresh.OnceEver ? alreadyOwnedText : alreadyTodayText,
                Icon = item.Icon,
                Refused = true
            });
        }

        private static string CategoryWord(CollectibleCategory category)
        {
            switch (category)
            {
                case CollectibleCategory.Food:     return "food";
                case CollectibleCategory.Keepsake: return "keepsake";
                case CollectibleCategory.Souvenir: return "souvenir";
                case CollectibleCategory.Vehicle:  return "car";
                default:                           return "find";
            }
        }

        #endregion

        #region Queue

        private void Enqueue(Toast next)
        {
            // Same item while its toast is up: update the text and restart the timer.
            if (isVisible && next.Key == current.Key)
            {
                current = next;
                Apply(current);
                remaining = displaySeconds;
                return;
            }

            // Keep the queue short - drop the oldest if it's full.
            while (pending.Count >= maxQueued) pending.Dequeue();
            pending.Enqueue(next);

            if (!isShowing && EnsureElements()) StartCoroutine(ShowQueue());
        }

        private IEnumerator ShowQueue()
        {
            isShowing = true;

            while (pending.Count > 0)
            {
                current = pending.Dequeue();
                Apply(current);

                toast.AddToClassList(VisibleClass); // USS transition fades it in
                isVisible = true;
                Log($"Showing: {current.Title} - {current.Detail}");

                // A countdown (not WaitForSeconds) so a repeat can reset it mid-way.
                remaining = displaySeconds;
                while (remaining > 0f)
                {
                    remaining -= Time.unscaledDeltaTime;
                    yield return null;
                }

                toast.RemoveFromClassList(VisibleClass); // fades out
                isVisible = false;
                yield return new WaitForSecondsRealtime(FadeSeconds);
            }

            isShowing = false;
        }

        private void Apply(Toast t)
        {
            titleLabel.text = t.Title;
            detailLabel.text = t.Detail;
            toast.EnableInClassList(RefusedClass, t.Refused);

            // No icon yet? Hide the square so the text sits flush left.
            if (icon != null)
            {
                bool hasIcon = t.Icon != null;
                icon.style.display = hasIcon ? DisplayStyle.Flex : DisplayStyle.None;
                if (hasIcon) icon.style.backgroundImage = new StyleBackground(t.Icon);
            }
        }

        #endregion

        #region Document Setup (same approach as DialogueUIController)

        private void SetUpDocument()
        {
            if (uiDocument == null) return;

            // 1. Panel Settings - without these a UIDocument draws nothing.
            if (uiDocument.panelSettings == null)
            {
                PanelSettings borrowed = FindOtherPanelSettings();
                if (borrowed != null)
                {
                    uiDocument.panelSettings = borrowed;
                    Debug.LogWarning($"[CollectibleToastUI] UIDocument had no Panel Settings - borrowed '{borrowed.name}'. " +
                                     "Assign it to stop this warning.", this);
                }
                else
                {
                    Debug.LogWarning("[CollectibleToastUI] UIDocument has no Panel Settings and none were found - " +
                                     "the toast can't be drawn!", this);
                }
            }

            // 2. Above the HUD, below the dialogue box.
            uiDocument.sortingOrder = sortOrder;

            // 3. Layout
            if (layout == null)
                Debug.LogWarning("[CollectibleToastUI] 'layout' slot is empty - assign CollectibleToast.uxml.", this);
            else if (uiDocument.visualTreeAsset != layout)
                uiDocument.visualTreeAsset = layout;

            // 4. Styles
            if (styleSheet == null)
            {
                Debug.LogWarning("[CollectibleToastUI] 'styleSheet' slot is empty - assign CollectibleToast.uss.", this);
            }
            else
            {
                VisualElement root = uiDocument.rootVisualElement;
                if (root != null && !root.styleSheets.Contains(styleSheet))
                    root.styleSheets.Add(styleSheet);
            }
        }

        private PanelSettings FindOtherPanelSettings()
        {
            foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                if (doc != uiDocument && doc.panelSettings != null) return doc.panelSettings;
            }
            return null;
        }

        private void QueryElements()
        {
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;

            VisualElement root = uiDocument.rootVisualElement;
            toast = root.Q<VisualElement>(ToastName);
            icon = root.Q<VisualElement>(IconName);
            titleLabel = root.Q<Label>(TitleName);
            detailLabel = root.Q<Label>(DetailName);
        }

        /// <summary>The UIDocument can rebuild its tree, dropping our elements - re-set-up if needed.</summary>
        private bool EnsureElements()
        {
            // Also re-set-up if the style sheet was dropped by a rebuild,
            // otherwise the toast would show unstyled (and never fade).
            VisualElement root = uiDocument != null ? uiDocument.rootVisualElement : null;
            bool styleMissing = styleSheet != null && root != null && !root.styleSheets.Contains(styleSheet);

            if (toast == null || toast.panel == null || titleLabel == null || detailLabel == null || styleMissing)
            {
                SetUpDocument();
                QueryElements();
            }

            bool ok = toast != null && titleLabel != null && detailLabel != null;
            if (!ok)
            {
                Debug.LogWarning("[CollectibleToastUI] Toast elements not found - check the 'layout' slot holds " +
                                 "CollectibleToast.uxml (names: collectible-toast, toast-title, toast-detail).", this);
            }
            return ok;
        }

        private void Log(string message)
        {
            if (showDebugLogs) Debug.Log($"[CollectibleToastUI] {message}", this);
        }

        #endregion

        #region Editor Auto-Fill

#if UNITY_EDITOR
        private void Reset() => AutoFillAssets();
        private void OnValidate() => AutoFillAssets();

        private void AutoFillAssets()
        {
            if (layout == null)
            {
                layout = FindAsset<VisualTreeAsset>(LayoutAssetName);
                if (layout != null)
                    Debug.LogWarning($"[CollectibleToastUI] 'layout' slot was empty - auto-filled with '{AssetDatabase.GetAssetPath(layout)}'.", this);
            }

            if (styleSheet == null)
            {
                styleSheet = FindAsset<StyleSheet>(StyleAssetName);
                if (styleSheet != null)
                    Debug.LogWarning($"[CollectibleToastUI] 'styleSheet' slot was empty - auto-filled with '{AssetDatabase.GetAssetPath(styleSheet)}'.", this);
            }
        }

        private static T FindAsset<T>(string assetName) where T : Object
        {
            foreach (string guid in AssetDatabase.FindAssets($"{assetName} t:{typeof(T).Name}"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == assetName)
                    return AssetDatabase.LoadAssetAtPath<T>(path);
            }
            return null;
        }
#endif

        #endregion
    }
}