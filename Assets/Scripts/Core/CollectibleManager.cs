// CollectibleManager.cs
// Location: Assets/Scripts/Core/CollectibleManager.cs
//
// The player's collection. Two jobs, both small:
//
//   1. COUNTS  - how many of each item the player has. Only ever goes up
//                (nothing is spent in the demo).
//   2. SOURCES - which shop / pickup spot / parked car has already given
//                its item, and on which day. This is what makes
//                "once per day" and "once ever" work.
//
// Sources call TryCollectFromSource(); everything else (toast, Collection
// page, achievements later) listens to OnCollected. That's the Observer
// pattern again: the shop never needs to know a toast exists.
//
// Lifetime: lazy self-creating singleton + DontDestroyOnLoad, the same as
// SightingManager. It must survive the trip to PauseMenuScene, otherwise the
// counts would be gone when GameSaveManager saves from the pause menu.
// GameSaveManager destroys it on "hold 1 = new game".
//
// Day number comes from TimeOfDayManager (scene singleton). Collectibles are
// NOT reset when a new day dawns - only the sources become available again.
//
// UPDATED (step 2): adds OnSourceAlreadyUsed, fired when a source refuses.

using System;
using System.Collections.Generic;
using UnityEngine;
using RelaxingDrive.Data;
using RelaxingDrive.World; // TimeOfDayManager

namespace RelaxingDrive.Core
{
    public class CollectibleManager : MonoBehaviour
    {
        #region Singleton

        private static CollectibleManager instance;
        private static bool isQuitting = false;

        public static CollectibleManager Instance
        {
            get
            {
                if (isQuitting) return null;

                if (instance == null)
                {
                    instance = FindFirstObjectByType<CollectibleManager>();
                    if (instance == null)
                    {
                        GameObject managerObject = new GameObject("CollectibleManager");
                        instance = managerObject.AddComponent<CollectibleManager>();
                    }
                }
                return instance;
            }
        }

        #endregion

        [Header("Debug")]
        [SerializeField] private bool showDebugLogs = true;

        // item id -> how many the player has
        private readonly Dictionary<string, int> counts = new Dictionary<string, int>();

        // source id -> the day number it last gave its item
        private readonly Dictionary<string, int> sourceUses = new Dictionary<string, int>();

        // item id -> asset, built from the catalog, so saved ids can become names/icons again
        private readonly Dictionary<string, CollectibleData> lookup = new Dictionary<string, CollectibleData>();

        private CollectibleCatalog catalog;
        private bool warnedNoClock;

        #region Events

        /// <summary>Fired every time something is added: (item, amount added, new total).</summary>
        public event Action<CollectibleData, int, int> OnCollected;

        /// <summary>Fired after a load or a reset, so UI can redraw everything at once.</summary>
        public event Action OnCollectionChanged;

        /// <summary>
        /// NEW (step 2): fired when a source refuses because it has already given
        /// (sourceId, its rule, the item). The toast uses it for "Already picked one up today".
        /// </summary>
        public event Action<string, CollectibleRefresh, CollectibleData> OnSourceAlreadyUsed;

        #endregion

        public CollectibleCatalog Catalog => catalog;

        #region Unity Lifecycle

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning("[CollectibleManager] Duplicate instance detected. Destroying duplicate.");
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);

            catalog = CollectibleCatalog.Load();
            BuildLookup();

            Log($"Initialized (catalog: {(catalog != null ? catalog.Count : 0)} items)");
        }

        private void OnApplicationQuit()
        {
            isQuitting = true;
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void BuildLookup()
        {
            lookup.Clear();
            if (catalog == null) return;

            foreach (CollectibleData item in catalog.Items)
            {
                if (item != null && item.IsValid && !lookup.ContainsKey(item.Id))
                    lookup.Add(item.Id, item);
            }
        }

        #endregion

        #region Adding

        /// <summary>
        /// Adds 'amount' of an item, with no source rules. Sources should normally
        /// call TryCollectFromSource instead. Returns false if nothing was added.
        /// </summary>
        public bool Add(CollectibleData item, int amount = 1)
        {
            if (item == null)
            {
                Debug.LogError("[CollectibleManager] Add called with no CollectibleData.");
                return false;
            }

            if (!item.IsValid)
            {
                Debug.LogError($"[CollectibleManager] '{item.name}' has no Id, so it can't be saved. Not added.", item);
                return false;
            }

            if (amount <= 0)
            {
                Debug.LogWarning($"[CollectibleManager] Tried to add {amount} x {item.Id} - amount must be 1 or more.", item);
                return false;
            }

            // Not in the catalog? Still collect it (never punish the player for a
            // setup mistake), but warn so it gets added before the build.
            if (!lookup.ContainsKey(item.Id))
            {
                Debug.LogWarning($"[CollectibleManager] '{item.Id}' isn't in the CollectibleCatalog - " +
                                 "the Collection page won't list it. Drag it into the catalog.", item);
                lookup[item.Id] = item;
            }

            counts.TryGetValue(item.Id, out int current); // 0 if not found
            int total = current + amount;
            counts[item.Id] = total;

            Log($"+{amount} {item.DisplayName} (total {total})");
            OnCollected?.Invoke(item, amount, total);
            return true;
        }

        #endregion

        #region Sources (shops, pickups, parked cars)

        /// <summary>
        /// The current day number. Falls back to Day 1 (with one warning) if there's
        /// no clock in the scene, so collecting never breaks.
        /// </summary>
        public int CurrentDay
        {
            get
            {
                if (TimeOfDayManager.Instance != null)
                    return TimeOfDayManager.Instance.DayNumber;

                if (!warnedNoClock)
                {
                    Debug.LogWarning("[CollectibleManager] No TimeOfDayManager in the scene - treating it as Day 1.");
                    warnedNoClock = true;
                }
                return 1;
            }
        }

        /// <summary>Can this source give its item right now?</summary>
        public bool IsSourceAvailable(string sourceId, CollectibleRefresh refresh)
        {
            if (string.IsNullOrWhiteSpace(sourceId))
            {
                // Can't track it, so let it give (and say so) rather than fail silently.
                Debug.LogWarning("[CollectibleManager] A source has no Source Id - it can't remember being used.");
                return true;
            }

            if (!sourceUses.TryGetValue(sourceId, out int dayUsed))
                return true; // never used

            switch (refresh)
            {
                case CollectibleRefresh.OnceEver:
                    return false;
                case CollectibleRefresh.OncePerDay:
                default:
                    return dayUsed < CurrentDay; // used on an earlier day = available again
            }
        }

        /// <summary>
        /// The one call every source makes. Checks the source's rule, adds the item,
        /// and records the source as used today. Returns false if the source has
        /// already given its item (the caller can show "Come back tomorrow").
        /// </summary>
        public bool TryCollectFromSource(string sourceId, CollectibleRefresh refresh, CollectibleData item, int amount = 1)
        {
            if (!IsSourceAvailable(sourceId, refresh))
            {
                Log($"Source '{sourceId}' already used ({refresh}) - nothing added.");
                OnSourceAlreadyUsed?.Invoke(sourceId, refresh, item); // NEW (step 2)
                return false;
            }

            if (!Add(item, amount))
                return false; // Add already logged why

            if (!string.IsNullOrWhiteSpace(sourceId))
                sourceUses[sourceId] = CurrentDay;

            return true;
        }

        #endregion

        #region Queries

        public int Count(string id) => !string.IsNullOrEmpty(id) && counts.TryGetValue(id, out int c) ? c : 0;
        public int Count(CollectibleData item) => item != null ? Count(item.Id) : 0;

        public bool Has(string id) => Count(id) > 0;
        public bool Has(CollectibleData item) => Count(item) > 0;

        /// <summary>How many DIFFERENT items have been collected at least once.</summary>
        public int DistinctCollected => counts.Count;

        /// <summary>Turns a saved id back into its asset (name, icon...).</summary>
        public bool TryGetData(string id, out CollectibleData data)
        {
            data = null;
            return !string.IsNullOrEmpty(id) && lookup.TryGetValue(id, out data);
        }

        #endregion

        #region Save / Load

        /// <summary>Count rows for GameSaveManager.</summary>
        public List<CollectibleCountEntry> GetCountEntries()
        {
            var entries = new List<CollectibleCountEntry>(counts.Count);
            foreach (var pair in counts)
                entries.Add(new CollectibleCountEntry(pair.Key, pair.Value));
            return entries;
        }

        /// <summary>Source-use rows for GameSaveManager.</summary>
        public List<SourceUseEntry> GetSourceUseEntries()
        {
            var entries = new List<SourceUseEntry>(sourceUses.Count);
            foreach (var pair in sourceUses)
                entries.Add(new SourceUseEntry(pair.Key, pair.Value));
            return entries;
        }

        /// <summary>Replaces the collection with saved data. Null-safe for pre-v4 saves.</summary>
        public void LoadCollectionData(List<CollectibleCountEntry> countEntries, List<SourceUseEntry> sourceEntries)
        {
            counts.Clear();
            sourceUses.Clear();

            if (countEntries != null)
            {
                foreach (CollectibleCountEntry entry in countEntries)
                {
                    if (string.IsNullOrWhiteSpace(entry.id) || entry.count <= 0) continue;

                    // Keep unknown ids (an item removed from the catalog) so the
                    // player's data isn't lost if it's added back later.
                    if (!lookup.ContainsKey(entry.id))
                        Debug.LogWarning($"[CollectibleManager] Saved item '{entry.id}' isn't in the catalog - kept, but it can't be shown.");

                    counts[entry.id] = entry.count;
                }
            }

            if (sourceEntries != null)
            {
                foreach (SourceUseEntry entry in sourceEntries)
                {
                    if (!string.IsNullOrWhiteSpace(entry.sourceId))
                        sourceUses[entry.sourceId] = entry.day;
                }
            }

            Log($"Loaded {counts.Count} items, {sourceUses.Count} used sources");
            OnCollectionChanged?.Invoke();
        }

        public void ResetAll()
        {
            counts.Clear();
            sourceUses.Clear();
            Log("Collection reset.");
            OnCollectionChanged?.Invoke();
        }

        #endregion

        #region Debug

        private void Log(string message)
        {
            if (showDebugLogs) Debug.Log($"[CollectibleManager] {message}");
        }

        // Right-click the component header during Play (the object appears under DontDestroyOnLoad).
        [ContextMenu("Print Collection")]
        public void PrintCollection()
        {
            var lines = new System.Text.StringBuilder();
            lines.AppendLine($"[CollectibleManager] Day {CurrentDay} - {counts.Count} different items");

            foreach (var pair in counts)
            {
                string label = TryGetData(pair.Key, out CollectibleData data) ? data.DisplayName : $"{pair.Key} (not in catalog)";
                lines.AppendLine($"  {label}: {pair.Value}");
            }

            lines.AppendLine("Sources used:");
            foreach (var pair in sourceUses)
                lines.AppendLine($"  {pair.Key}: Day {pair.Value}");

            Debug.Log(lines.ToString());
        }

        #endregion
    }
}