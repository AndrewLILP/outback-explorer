// CollectiblePickup.cs
// Location: Assets/Scripts/World/CollectiblePickup.cs
//
// A collectible lying in the world: a feather, a gum nut, an Albury fridge magnet.
// Walk up on foot, press E / A ("Pick up Feather"), it's added to the collection
// and disappears. When a new day dawns it comes back (OncePerDay, the default).
//
// Like TalkableNPC and RiverLaunchPoint, it does NOT read input or show prompts.
// OnFootState owns the Interact button and asks "is a pickup in reach?" via
// FindInRange. That's why the pickup can never fight the car or the shopkeeper
// over the same press.
//
// HIDING, NOT DISABLING: when collected, only the "Visual" child is turned off.
// The component itself stays enabled so it can still hear OnNewDay and reappear.
// (A disabled GameObject receives no events - a common trap.)
//
// WHEN IT CHECKS "AM I AVAILABLE?":
//   - once the save file has loaded (so a reload doesn't flash yesterday's items)
//   - when a new day dawns, or the time is restored (resume / load)
//   - when the collection is loaded or reset ("hold 1 = new game")
//   - after being picked up
//
// Setup:
//   1. Empty GameObject "Pickup_Feather_01" with this component.
//   2. Model as a CHILD (e.g. "Visual") - drag it into Visual Root.
//   3. Item = a CollectibleData. Right-click the component header >
//      "Generate Source Id" (gives each placed copy its own id).
//   Duplicating a pickup? Generate a new Source Id on the copy, or the two
//   share one daily limit.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using RelaxingDrive.Core;
using RelaxingDrive.Data;

namespace RelaxingDrive.World
{
    public class CollectiblePickup : MonoBehaviour
    {
        [Header("What it gives")]
        [SerializeField] private CollectibleData item;
        [SerializeField, Min(1)] private int amount = 1;

        [Header("Source")]
        [Tooltip("Unique per placed pickup, saved in the save file. " +
                 "Right-click the component header > 'Generate Source Id'.")]
        [SerializeField] private string sourceId;

        [Tooltip("OncePerDay = comes back each new day (keepsakes, souvenirs). OnceEver = gone for good.")]
        [SerializeField] private CollectibleRefresh refresh = CollectibleRefresh.OncePerDay;

        [Header("Interaction")]
        [Tooltip("Prompt action text. Empty = \"Pick up <item name>\". InteractionPromptUI adds the E / A keycap.")]
        [SerializeField] private string promptText;

        [Tooltip("How close (metres, from this pivot) the player must be. Keep it small so it feels deliberate.")]
        [SerializeField, Min(0.3f)] private float range = 1.8f;

        [Header("Look & sound")]
        [Tooltip("The child holding the model. Hidden when collected. " +
                 "If empty, every Renderer under this object is hidden instead.")]
        [SerializeField] private GameObject visualRoot;

        [Tooltip("Optional: a soft pickup sound, played at this spot.")]
        [SerializeField] private AudioClip pickupSound;
        [SerializeField, Range(0f, 1f)] private float pickupVolume = 0.6f;

        private static readonly List<CollectiblePickup> registered = new List<CollectiblePickup>();

        private Renderer[] fallbackRenderers;
        private bool isAvailable = true;
        private string resolvedSourceId;
        private bool subscribedToClock;

        public CollectibleData Item => item;
        public bool IsAvailable => isAvailable && item != null;
        public string PromptText => string.IsNullOrWhiteSpace(promptText)
            ? $"Pick up {(item != null ? item.DisplayName : "item")}"
            : promptText;

        #region Unity Lifecycle

        private void Awake()
        {
            if (item == null)
                Debug.LogWarning($"[CollectiblePickup] '{name}' has no Item assigned - it will never be offered.", this);

            resolvedSourceId = ResolveSourceId();

            if (visualRoot == null)
            {
                fallbackRenderers = GetComponentsInChildren<Renderer>(true);
                Debug.LogWarning($"[CollectiblePickup] '{name}' Visual Root slot is empty - " +
                                 $"hiding its {fallbackRenderers.Length} Renderer(s) instead. " +
                                 "Drag the model child into the slot to silence this.", this);
            }
        }

        private void OnEnable()
        {
            registered.Add(this);

            if (CollectibleManager.Instance != null)
                CollectibleManager.Instance.OnCollectionChanged += RefreshAvailability;
        }

        private void OnDisable()
        {
            registered.Remove(this);

            if (CollectibleManager.Instance != null)
                CollectibleManager.Instance.OnCollectionChanged -= RefreshAvailability;

            UnsubscribeFromClock();
        }

        private void Start()
        {
            // TimeOfDayManager is a scene singleton set up in its Awake, so it exists by now.
            SubscribeToClock();

            // Wait for the save file so we don't show an item that was already collected today.
            GameSaveManager save = GameSaveManager.Instance;
            if (save != null && !save.HasCompletedInitialLoad)
                save.OnInitialLoadComplete += OnSaveLoaded;
            else
                RefreshAvailability();
        }

        private void OnSaveLoaded()
        {
            if (GameSaveManager.Instance != null)
                GameSaveManager.Instance.OnInitialLoadComplete -= OnSaveLoaded;
            RefreshAvailability();
        }

        #endregion

        #region Clock events

        private void SubscribeToClock()
        {
            TimeOfDayManager clock = TimeOfDayManager.Instance;
            if (clock == null || subscribedToClock) return;

            clock.OnNewDay += HandleNewDay;
            clock.OnTimeSet += HandleTimeSet;
            subscribedToClock = true;
        }

        private void UnsubscribeFromClock()
        {
            if (!subscribedToClock) return;

            TimeOfDayManager clock = TimeOfDayManager.Instance;
            if (clock != null)
            {
                clock.OnNewDay -= HandleNewDay;
                clock.OnTimeSet -= HandleTimeSet;
            }
            subscribedToClock = false;
        }

        private void HandleNewDay(int _) => RefreshAvailability();
        private void HandleTimeSet(TimeOfDayState _) => RefreshAvailability();

        #endregion

        #region Collecting

        /// <summary>
        /// Called by OnFootState when the player presses Interact in range.
        /// Returns true if the item was added.
        /// </summary>
        public bool Collect()
        {
            if (!IsAvailable || CollectibleManager.Instance == null) return false;

            bool added = CollectibleManager.Instance.TryCollectFromSource(resolvedSourceId, refresh, item, amount);
            if (added && pickupSound != null)
                AudioSource.PlayClipAtPoint(pickupSound, transform.position, pickupVolume);

            // Either way, re-check: if it refused, it was already used and should be hidden too.
            RefreshAvailability();
            return added;
        }

        /// <summary>Asks the manager whether this source can give right now, and shows/hides the model.</summary>
        private void RefreshAvailability()
        {
            CollectibleManager manager = CollectibleManager.Instance;
            isAvailable = manager != null && manager.IsSourceAvailable(resolvedSourceId, refresh);
            SetVisible(isAvailable);
        }

        private void SetVisible(bool visible)
        {
            if (visualRoot != null)
            {
                visualRoot.SetActive(visible);
                return;
            }

            if (fallbackRenderers == null) return;
            foreach (Renderer r in fallbackRenderers)
                if (r != null) r.enabled = visible;
        }

        #endregion

        #region Finding (used by OnFootState)

        /// <summary>The closest AVAILABLE pickup within its range of 'playerPosition', or null.</summary>
        public static CollectiblePickup FindInRange(Vector3 playerPosition)
        {
            CollectiblePickup best = null;
            float bestSqr = float.MaxValue;

            foreach (CollectiblePickup pickup in registered)
            {
                if (!pickup.IsAvailable) continue;

                float sqr = (pickup.transform.position - playerPosition).sqrMagnitude;
                if (sqr <= pickup.range * pickup.range && sqr < bestSqr)
                {
                    best = pickup;
                    bestSqr = sqr;
                }
            }

            return best;
        }

        #endregion

        #region Source Id

        private string ResolveSourceId()
        {
            if (!string.IsNullOrWhiteSpace(sourceId)) return sourceId;

            // Fallback: scene + name + rounded position. Works, but moving the
            // pickup later would reset it for players - so warn.
            Vector3 p = transform.position;
            string fallback = $"pickup_{SceneManager.GetActiveScene().name}_{name}_{Mathf.RoundToInt(p.x)}_{Mathf.RoundToInt(p.z)}"
                .ToLowerInvariant().Replace(' ', '_');

            Debug.LogWarning($"[CollectiblePickup] '{name}' has no Source Id - using \"{fallback}\". " +
                             "Right-click the component > 'Generate Source Id' to fix it permanently.", this);
            return fallback;
        }

        // Right-click the component header in the Inspector.
        [ContextMenu("Generate Source Id")]
        private void GenerateSourceId()
        {
            string itemPart = item != null && item.IsValid ? item.Id : "item";
            Vector3 p = transform.position;
            sourceId = $"pickup_{itemPart}_{Mathf.RoundToInt(p.x)}_{Mathf.RoundToInt(p.z)}";
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
            Debug.Log($"[CollectiblePickup] Source Id set to \"{sourceId}\".", this);
        }

        #endregion

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.5f, 0.9f, 0.6f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, range);
        }
    }
}