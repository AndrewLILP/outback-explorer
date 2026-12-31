// GameSaveManager.cs
// Location: Assets/Scripts/Core/GameSaveManager.cs
// Singleton manager for saving and loading game state
// Uses JsonUtility for serialization and works with GameSaveData.cs
//
// BUG FIX: StartNewGame() destroys DontDestroyOnLoad singletons before scene reload
// BUG FIX: StartNewGame(sceneToLoad) lets the pause menu reload the GAMEPLAY scene
//          (from PauseMenuScene, the active scene is the pause scene, not gameplay)
//
// UPDATED (Nov 2026): saves/loads/resets SightingManager's Local and Remote
// sighting lists (save version 2). Changes are marked "NEW (sightings)".
//
// UPDATED (28 Nov 2026): saves/loads the time of day (save version 3).
// Changes are marked "NEW (time save)".
//   - Save: from TimeOfDayManager if it exists; while the pause menu is open
//     (no clock in that scene) from ResumeSpawnHandoff instead.
//   - Load: straight into TimeOfDayManager if it exists; otherwise parked in
//     ResumeSpawnHandoff, and the clock picks it up in its Awake.
//   - New Game: ResumeSpawnHandoff.ClearAll() so no old time leaks in.
//
// UPDATED (5 Dec 2026): saves/loads/resets/destroys CollectibleManager
// (save version 4). Changes are marked "NEW (collectibles)".
//
// UPDATED (23 Dec 2026): saves/loads/resets/destroys ConversationTracker
// (save version 5). Changes are marked "NEW (conversations)".

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using RelaxingDrive.Core;
using RelaxingDrive.World;
using RelaxingDrive.Animals;

namespace RelaxingDrive.Core
{
    /// <summary>
    /// Central manager for saving and loading game state.
    /// Singleton pattern ensures only one instance exists.
    /// Handles auto-save, save on quit, load on start, and new game.
    /// </summary>
    public class GameSaveManager : MonoBehaviour
    {
        #region Singleton Pattern

        /// <summary>
        /// True once the startup load attempt has finished, whatever the outcome
        /// (save loaded, no save file, or an error). Other systems wait on this so they
        /// don't change game state before the save is applied.
        /// </summary>
        public bool HasCompletedInitialLoad { get; private set; }

        /// <summary>Fired once when the startup load finishes. For systems that prefer events over polling.</summary>
        public event System.Action OnInitialLoadComplete;

        private static GameSaveManager instance;
        private static bool isQuitting = false;

        public static GameSaveManager Instance
        {
            get
            {
                if (isQuitting)
                {
                    return null;
                }

                if (instance == null)
                {
                    instance = FindFirstObjectByType<GameSaveManager>();

                    if (instance == null)
                    {
                        GameObject managerObject = new GameObject("GameSaveManager");
                        instance = managerObject.AddComponent<GameSaveManager>();
                    }
                }

                return instance;
            }
        }

        #endregion

        #region Inspector Settings

        [Header("Save Settings")]
        [SerializeField] private bool enableAutoSave = true;
        [SerializeField] private float autoSaveInterval = 120f; // 2 minutes

        [Header("Debug Settings")]
        [SerializeField] private bool showDebugLogs = true;

        #endregion

        #region Private Fields

        private string saveFilePath;
        private float autoSaveTimer = 0f;
        private bool hasSavedOnQuit = false;

        // Track activated buildings at runtime
        private HashSet<string> activatedBuildingsRuntime = new HashSet<string>();

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            // Enforce singleton pattern
            if (instance != null && instance != this)
            {
                Debug.LogWarning("Multiple GameSaveManager instances detected! Destroying duplicate.");
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);

            Initialize();
        }

        private void Start()
        {
            if (enableAutoSave)
            {
                StartAutoSave();
            }

            // Auto-load save file on game start
            Load();

            // Load() catches its own errors and returns on every path, so reaching
            // this line means the game state is final - safe to start recording visits.
            HasCompletedInitialLoad = true;
            OnInitialLoadComplete?.Invoke();
        }

        private void Update()
        {
            // Auto-save timer
            if (enableAutoSave)
            {
                autoSaveTimer += Time.deltaTime;

                if (autoSaveTimer >= autoSaveInterval)
                {
                    Save();
                    autoSaveTimer = 0f;
                }
            }
        }

        private void OnApplicationQuit()
        {
            isQuitting = true;

            if (!hasSavedOnQuit)
            {
                Debug.Log("[GameSaveManager] Application quitting - saving game...");
                Save();
                hasSavedOnQuit = true;
            }
        }

        private void OnDestroy()
        {
            if (!hasSavedOnQuit && !isQuitting)
            {
                Debug.Log("[GameSaveManager] OnDestroy - saving game...");
                Save();
            }
            else
            {
                Debug.Log("[GameSaveManager] OnDestroy - skipping save (already saved on quit)");
            }
        }

        #endregion

        #region Initialization

        private void Initialize()
        {
            saveFilePath = Path.Combine(Application.persistentDataPath, "outback_save.json");

            Debug.Log("[GameSaveManager] Initialized");
            Debug.Log("[GameSaveManager] Save file path: " + saveFilePath);
            Debug.Log($"[GameSaveManager] Auto-save: {(enableAutoSave ? "Enabled" : "Disabled")} ({autoSaveInterval}s interval)");
        }

        #endregion

        #region Save/Load Core

        /// <summary>
        /// Saves current game state to JSON file
        /// </summary>
        public void Save()
        {
            // Safety checks - prevent crashes if managers are destroyed
            if (VisitManager.Instance == null)
            {
                Debug.LogWarning("[GameSaveManager] ⚠️ VisitManager destroyed - aborting save to prevent crash");
                return;
            }

            if (AnimalDiscoveryManager.Instance == null)
            {
                Debug.LogWarning("[GameSaveManager] ⚠️ AnimalDiscoveryManager destroyed - aborting save");
                return;
            }

            try
            {
                GameSaveData saveData = new GameSaveData();

                // Collect data from all managers
                CollectSaveData(saveData);

                // Serialize to JSON
                string json = JsonUtility.ToJson(saveData, true);
                File.WriteAllText(saveFilePath, json);

                if (showDebugLogs)
                {
                    Debug.Log($"[GameSaveManager] GameSaveData [Version {saveData.saveVersion}]");
                    Debug.Log($"- Saved: {saveData.saveTimestamp}");
                    Debug.Log($"- Zones Visited: {saveData.zoneIDs.Count}");
                    Debug.Log($"- Animals Discovered: {saveData.discoveredAnimals.Count}");
                    Debug.Log($"- Local/Remote Sightings: {saveData.localSightings.Count}/{saveData.remoteSightings.Count}"); // NEW (sightings)
                    Debug.Log($"- Time of Day: {(saveData.hasTimeOfDay ? saveData.timeOfDay.ToString() : "none")}"); // NEW (time save)
                    Debug.Log($"- Collectibles: {saveData.collectibles.Count} items / {saveData.collectibleSources.Count} used sources"); // NEW (collectibles)
                    Debug.Log($"- Conversations Used: {saveData.conversationUses.Count}"); // NEW (conversations)
                    Debug.Log($"- Buildings Activated: {saveData.activatedBuildingIDs.Count}");
                    Debug.Log("[GameSaveManager] ✅ Save successful!");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[GameSaveManager] ❌ Save failed: {e.Message}");
            }
        }

        /// <summary>
        /// Loads game state from JSON file
        /// </summary>
        public void Load()
        {
            if (!File.Exists(saveFilePath))
            {
                Debug.Log("[GameSaveManager] No save file found - starting fresh");
                return;
            }

            try
            {
                Debug.Log("[GameSaveManager] Loading save file...");

                string json = File.ReadAllText(saveFilePath);
                GameSaveData saveData = JsonUtility.FromJson<GameSaveData>(json);

                if (saveData == null)
                {
                    Debug.LogWarning("[GameSaveManager] ⚠️ Save file corrupted");
                    return;
                }

                // Apply loaded data to managers
                ApplySaveData(saveData);

                if (showDebugLogs)
                {
                    Debug.Log("[GameSaveManager] ✅ Load successful!");
                    Debug.Log($"[GameSaveManager] GameSaveData [Version {saveData.saveVersion}]");
                    Debug.Log($"- Saved: {saveData.saveTimestamp}");
                    Debug.Log($"- Zones Visited: {saveData.zoneIDs.Count}");
                    Debug.Log($"- Animals Discovered: {saveData.discoveredAnimals.Count}");
                    Debug.Log($"- Local/Remote Sightings: {saveData.localSightings.Count}/{saveData.remoteSightings.Count}"); // NEW (sightings)
                    Debug.Log($"- Collectibles: {saveData.collectibles.Count} items / {saveData.collectibleSources.Count} used sources"); // NEW (collectibles)
                    Debug.Log($"- Conversations Used: {saveData.conversationUses?.Count ?? 0}"); // NEW (conversations)
                    Debug.Log($"- Buildings Activated: {saveData.activatedBuildingIDs.Count}");
                    Debug.Log("[GameSaveManager] Auto-loaded save file on start");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[GameSaveManager] ❌ Load failed: {e.Message}");
            }
        }

        /// <summary>
        /// Deletes the save file
        /// </summary>
        public void DeleteSave()
        {
            if (File.Exists(saveFilePath))
            {
                File.Delete(saveFilePath);
                Debug.Log("[GameSaveManager] ✅ Save file deleted!");
            }
            else
            {
                Debug.Log("[GameSaveManager] No save file to delete");
            }
        }

        #endregion

        #region Data Collection

        /// <summary>
        /// Collects data from all managers and populates GameSaveData
        /// </summary>
        private void CollectSaveData(GameSaveData saveData)
        {
            // Collect visit counts from VisitManager
            if (VisitManager.Instance != null)
            {
                Dictionary<string, int> visitDict = VisitManager.Instance.GetAllVisitData();
                saveData.SetVisitDictionary(visitDict);
                Debug.Log($"[GameSaveManager] Collected {saveData.zoneIDs.Count} zone visit counts");
            }

            // Collect discovered animals from AnimalDiscoveryManager (= First tier)
            if (AnimalDiscoveryManager.Instance != null)
            {
                HashSet<string> discoveredAnimals = AnimalDiscoveryManager.Instance.GetDiscoveredAnimals();
                saveData.discoveredAnimals = new List<string>(discoveredAnimals);
                Debug.Log($"[GameSaveManager] Saved {saveData.discoveredAnimals.Count} discovered animals");
            }

            // NEW (sightings): collect Local and Remote sightings from SightingManager
            if (SightingManager.Instance != null)
            {
                saveData.localSightings = SightingManager.Instance.GetSightings(SightingRegion.Local);
                saveData.remoteSightings = SightingManager.Instance.GetSightings(SightingRegion.Remote);
                Debug.Log($"[GameSaveManager] Saved {saveData.localSightings.Count} local / {saveData.remoteSightings.Count} remote sightings");
            }

            // NEW (time save): the live clock if there is one, else the paused snapshot.
            if (TimeOfDayManager.Instance != null)
            {
                saveData.timeOfDay = TimeOfDayManager.Instance.GetState();
                saveData.hasTimeOfDay = true;
            }
            else if (ResumeSpawnHandoff.PeekTime(out TimeOfDayState pausedTime))
            {
                saveData.timeOfDay = pausedTime;
                saveData.hasTimeOfDay = true;
            }
            Debug.Log($"[GameSaveManager] Time of day: {(saveData.hasTimeOfDay ? saveData.timeOfDay.ToString() : "none to save")}");

            // NEW (collectibles): item counts + which sources were used on which day.
            // CollectibleManager is DontDestroyOnLoad, so this also works from the pause menu.
            if (CollectibleManager.Instance != null)
            {
                saveData.collectibles = CollectibleManager.Instance.GetCountEntries();
                saveData.collectibleSources = CollectibleManager.Instance.GetSourceUseEntries();
                Debug.Log($"[GameSaveManager] Saved {saveData.collectibles.Count} collectibles / {saveData.collectibleSources.Count} used sources");
            }

            // NEW (conversations): times used + day last used. ConversationTracker is
            // DontDestroyOnLoad too, so this also works from the pause menu.
            if (ConversationTracker.Instance != null)
            {
                saveData.conversationUses = ConversationTracker.Instance.GetUseEntries();
                Debug.Log($"[GameSaveManager] Saved use counts for {saveData.conversationUses.Count} conversations");
            }

            // Collect activated building IDs
            saveData.activatedBuildingIDs = activatedBuildingsRuntime.ToList();
            Debug.Log($"[GameSaveManager] Collected {saveData.activatedBuildingIDs.Count} activated buildings");
        }

        /// <summary>
        /// Applies loaded save data to all managers
        /// </summary>
        private void ApplySaveData(GameSaveData saveData)
        {
            // Restore visit counts to VisitManager
            if (VisitManager.Instance != null)
            {
                Dictionary<string, int> visitDict = saveData.GetVisitDictionary();
                VisitManager.Instance.LoadVisitData(visitDict);
                Debug.Log($"[GameSaveManager] Loaded visit data for {visitDict.Count} zones");
            }

            // Restore discovered animals to AnimalDiscoveryManager (= First tier)
            if (AnimalDiscoveryManager.Instance != null)
            {
                HashSet<string> discoveredAnimals = new HashSet<string>(saveData.discoveredAnimals);
                AnimalDiscoveryManager.Instance.LoadDiscoveryData(discoveredAnimals);
                Debug.Log($"[GameSaveManager] Loaded {saveData.discoveredAnimals.Count} discovered animals");
            }

            // NEW (sightings): restore Local and Remote sightings.
            // Version 1 saves have no lists - JsonUtility leaves them empty, which is correct.
            if (SightingManager.Instance != null)
            {
                SightingManager.Instance.LoadSightingData(saveData.localSightings, saveData.remoteSightings);
                Debug.Log($"[GameSaveManager] Loaded {saveData.localSightings.Count} local / {saveData.remoteSightings.Count} remote sightings");
            }

            // NEW (time save): v1/v2 saves have no time - those start at Day 1 Morning.
            if (saveData.hasTimeOfDay)
            {
                if (TimeOfDayManager.Instance != null)
                    TimeOfDayManager.Instance.SetTime(saveData.timeOfDay);
                else
                    ResumeSpawnHandoff.CaptureTime(saveData.timeOfDay); // the clock takes it in its Awake

                Debug.Log($"[GameSaveManager] Loaded time of day: {saveData.timeOfDay}");
            }

            // NEW (collectibles): v1-v3 saves have no lists - the manager treats null/empty as "nothing yet".
            if (CollectibleManager.Instance != null)
            {
                CollectibleManager.Instance.LoadCollectionData(saveData.collectibles, saveData.collectibleSources);
                Debug.Log($"[GameSaveManager] Loaded {saveData.collectibles?.Count ?? 0} collectibles / {saveData.collectibleSources?.Count ?? 0} used sources");
            }

            // NEW (conversations): v1-v4 saves have no list - every conversation starts available.
            if (ConversationTracker.Instance != null)
            {
                ConversationTracker.Instance.LoadUseData(saveData.conversationUses);
                Debug.Log($"[GameSaveManager] Loaded use counts for {saveData.conversationUses?.Count ?? 0} conversations");
            }

            // Restore activated buildings
            if (saveData.activatedBuildingIDs != null && saveData.activatedBuildingIDs.Count > 0)
            {
                ActivateSavedBuildings(saveData.activatedBuildingIDs);
                Debug.Log($"[GameSaveManager] Loaded {saveData.activatedBuildingIDs.Count} activated buildings");
            }
            else
            {
                Debug.Log("[GameSaveManager] No saved buildings to activate");
            }
        }

        #endregion

        #region Building Activation

        /// <summary>
        /// Registers a building as activated (called by ActivatableObject)
        /// </summary>
        public void RegisterBuildingActivation(string buildingID)
        {
            if (!activatedBuildingsRuntime.Contains(buildingID))
            {
                activatedBuildingsRuntime.Add(buildingID);
                Debug.Log($"[GameSaveManager] Registered building activation: {buildingID}");
            }
        }

        /// <summary>
        /// Alias for RegisterBuildingActivation (for backwards compatibility)
        /// </summary>
        public void RegisterActivatedBuilding(string buildingID)
        {
            RegisterBuildingActivation(buildingID);
        }

        /// <summary>
        /// Checks if a building has been activated
        /// </summary>
        public bool IsBuildingActivated(string buildingID)
        {
            return activatedBuildingsRuntime.Contains(buildingID);
        }

        /// <summary>
        /// Activates buildings from save data
        /// </summary>
        private void ActivateSavedBuildings(List<string> buildingIDs)
        {
            if (buildingIDs == null || buildingIDs.Count == 0)
            {
                Debug.Log("[GameSaveManager] No saved buildings to activate");
                return;
            }

            // Find all ActivatableObjects in the scene
            ActivatableObject[] allBuildings = FindObjectsByType<ActivatableObject>(FindObjectsSortMode.None);

            int activatedCount = 0;

            foreach (string buildingID in buildingIDs)
            {
                // Find matching building by ID
                ActivatableObject building = System.Array.Find(allBuildings, b => b.BuildingID == buildingID);

                if (building != null && !building.IsActive)
                {
                    building.Activate();
                    activatedBuildingsRuntime.Add(buildingID);
                    activatedCount++;
                    Debug.Log($"[GameSaveManager] Activated saved building: {buildingID}");
                }
            }

            Debug.Log($"[GameSaveManager] Activated {activatedCount} buildings from save data");
        }

        #endregion

        #region Auto-Save

        private void StartAutoSave()
        {
            autoSaveTimer = 0f;
            Debug.Log("[GameSaveManager] Auto-save started (every " + autoSaveInterval + " seconds)");
        }

        #endregion

        #region New Game / Reset

        /// <summary>
        /// Starts a completely new game: deletes the save file, resets managers,
        /// destroys DontDestroyOnLoad singletons and reloads a scene.
        /// </summary>
        /// <param name="sceneToLoad">
        /// Scene to load afterwards. Leave empty to reload the active scene
        /// (NewGameHotkey, used during gameplay). The pause menu passes the
        /// gameplay scene name, because there the active scene is PauseMenuScene.
        /// </param>
        public void StartNewGame(string sceneToLoad = null)
        {
            Debug.Log("========================================");
            Debug.Log("[GameSaveManager] STARTING NEW GAME");
            Debug.Log("========================================");

            // Stop OnDestroy() from saving while we tear down for a new game.
            // (It reuses the quit flag: "a save is not wanted on destroy".)
            hasSavedOnQuit = true;

            // Decide the scene BEFORE tearing anything down.
            string sceneName = string.IsNullOrEmpty(sceneToLoad)
                ? SceneManager.GetActiveScene().name
                : sceneToLoad;

            // Step 1: Delete save file
            DeleteSave();

            // Step 2: Reset all manager states
            ResetAllManagers();

            // Step 3: Clear runtime tracking
            activatedBuildingsRuntime.Clear();

            // NEW (time save): forget any paused car position AND time of day,
            // so the new game starts at the spawn on Day 1 Morning.
            ResumeSpawnHandoff.ClearAll();

            // Step 4: Destroy DontDestroyOnLoad singletons to prevent duplicates
            Debug.Log("[GameSaveManager] Destroying persistent singletons before reload...");

            // Destroy VisitManager
            if (VisitManager.Instance != null)
            {
                Destroy(VisitManager.Instance.gameObject);
                Debug.Log("[GameSaveManager] - Destroyed VisitManager");
            }

            // Destroy AnimalDiscoveryManager
            if (AnimalDiscoveryManager.Instance != null)
            {
                Destroy(AnimalDiscoveryManager.Instance.gameObject);
                Debug.Log("[GameSaveManager] - Destroyed AnimalDiscoveryManager");
            }

            // NEW (sightings): Destroy SightingManager
            if (SightingManager.Instance != null)
            {
                Destroy(SightingManager.Instance.gameObject);
                Debug.Log("[GameSaveManager] - Destroyed SightingManager");
            }

            // NEW (collectibles): Destroy CollectibleManager
            if (CollectibleManager.Instance != null)
            {
                Destroy(CollectibleManager.Instance.gameObject);
                Debug.Log("[GameSaveManager] - Destroyed CollectibleManager");
            }

            // NEW (conversations): Destroy ConversationTracker
            if (ConversationTracker.Instance != null)
            {
                Destroy(ConversationTracker.Instance.gameObject);
                Debug.Log("[GameSaveManager] - Destroyed ConversationTracker");
            }

            // Destroy GameSaveManager (this instance)
            Debug.Log("[GameSaveManager] - Destroying GameSaveManager");
            Destroy(gameObject);

            // Step 5: Load the chosen scene fresh
            Debug.Log($"[GameSaveManager] Loading '{sceneName}' for fresh start...");
            SceneManager.LoadScene(sceneName);

            Debug.Log("[GameSaveManager] ✅ New game started successfully!");
        }

        /// <summary>
        /// Resets all manager states without reloading scene
        /// </summary>
        private void ResetAllManagers()
        {
            Debug.Log("[GameSaveManager] Resetting all managers...");

            // Reset VisitManager
            if (VisitManager.Instance != null)
            {
                VisitManager.Instance.ResetAllVisits();
                Debug.Log("[GameSaveManager] - VisitManager reset");
            }

            // Reset AnimalDiscoveryManager
            if (AnimalDiscoveryManager.Instance != null)
            {
                AnimalDiscoveryManager.Instance.ResetAllDiscoveries();
                Debug.Log("[GameSaveManager] - AnimalDiscoveryManager reset");
            }

            // NEW (sightings): Reset SightingManager
            if (SightingManager.Instance != null)
            {
                SightingManager.Instance.ResetAllSightings();
                Debug.Log("[GameSaveManager] - SightingManager reset");
            }

            // NEW (collectibles): Reset CollectibleManager
            if (CollectibleManager.Instance != null)
            {
                CollectibleManager.Instance.ResetAll();
                Debug.Log("[GameSaveManager] - CollectibleManager reset");
            }

            // NEW (conversations): Reset ConversationTracker
            if (ConversationTracker.Instance != null)
            {
                ConversationTracker.Instance.ResetAll();
                Debug.Log("[GameSaveManager] - ConversationTracker reset");
            }

            Debug.Log("[GameSaveManager] - All managers reset complete");
        }

        #endregion
    }
}