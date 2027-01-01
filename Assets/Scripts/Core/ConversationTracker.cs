// ConversationTracker.cs
// Location: Assets/Scripts/Core/ConversationTracker.cs  (replaces the current ConversationTracker.cs)
//
// Remembers how often each conversation has been had, and answers one
// question: "Can this conversation be had right now?"
//
// It reads the RULES from each DialogueData asset (cooldown, max uses,
// refresh daily) and keeps the COUNTS itself:
//
//   uses       - conversation id -> times used + the day it was last used (SAVED)
//   cooldowns  - conversation id -> when its cooldown ends            (NOT saved)
//
// Who asks?   TalkableNPC.CanTalk (hides the Talk prompt) and
//             DialogueManager.StartDialogue (refuses as a safety net).
// Who tells?  DialogueManager fires the static event OnAnyDialogueCompleted
//             when the LAST line is passed. Walking off halfway doesn't count.
//             This is the Observer pattern: DialogueManager never calls this
//             class, so dialogue still works if the tracker is removed.
//
// UPDATED (31 Dec 2026): conditions. Changes are marked "NEW (conditions)".
//   - IsAvailable also asks the conversation whether its conditions are met.
//     Everyone already asks IsAvailable, so this one line covers them all.
//   - HasEverCompleted: used by ConversationCompletedCondition.
//   - No save change: conditions read things that are already saved.
//
// ---- Why a "gameplay clock" instead of Time.time? ------------------------
// The pause menu is its own scene, but this object survives it
// (DontDestroyOnLoad, so the save made from the pause menu still has the
// counts). Time.time would keep counting while the player sits in the pause
// menu. So the tracker keeps its own clock, 'gameplaySeconds', that only
// moves while a DialogueManager exists - i.e. while the gameplay scene is
// loaded. It also uses Time.deltaTime, so photo mode (timeScale 0) stops it.
//
// ---- Why is "Refresh Daily" checked lazily? -----------------------------
// Instead of listening for OnNewDay and resetting every count, each record
// keeps the day it was last used. If that day is before today, its count
// is simply treated as 0. Nothing to reset, and it still works after a
// quit and reload (or if the player loads a save from a later day).
//
// Lifetime: lazy self-creating singleton + DontDestroyOnLoad, the same as
// CollectibleManager. GameSaveManager destroys it on "hold 1 = new game".
// TalkableNPC asks it every frame (through FindInRange), so it is created as
// soon as any NPC is in the scene - before the first conversation can finish.

using System.Collections.Generic;
using UnityEngine;
using RelaxingDrive.Data;
using RelaxingDrive.World; // TimeOfDayManager

namespace RelaxingDrive.Core
{
    public class ConversationTracker : MonoBehaviour
    {
        #region Singleton

        private static ConversationTracker instance;
        private static bool isQuitting = false;

        public static ConversationTracker Instance
        {
            get
            {
                if (isQuitting) return null;

                if (instance == null)
                {
                    instance = FindFirstObjectByType<ConversationTracker>();
                    if (instance == null)
                    {
                        GameObject trackerObject = new GameObject("ConversationTracker");
                        instance = trackerObject.AddComponent<ConversationTracker>();
                    }
                }
                return instance;
            }
        }

        #endregion

        [Header("Debug")]
        [SerializeField] private bool showDebugLogs = true;

        // A class (not a struct) so we can change it in place inside the dictionary.
        private class UseRecord
        {
            public int timesUsed;
            public int lastDayUsed;
        }

        private readonly Dictionary<string, UseRecord> uses = new Dictionary<string, UseRecord>();

        // id -> the gameplaySeconds value at which its cooldown is over
        private readonly Dictionary<string, float> cooldownEndsAt = new Dictionary<string, float>();

        // Seconds of actual gameplay since this tracker was created (see header).
        private float gameplaySeconds;

        private bool warnedNoClock;

        #region Unity Lifecycle

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning("[ConversationTracker] Duplicate instance detected. Destroying duplicate.");
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);

            // Static event, so it doesn't matter which scene's DialogueManager fires it.
            DialogueManager.OnAnyDialogueCompleted += RecordCompleted;

            Log("Initialized");
        }

        private void OnDestroy()
        {
            // Always unsubscribe from static events, or a destroyed object
            // keeps being called (and errors) after a new game.
            DialogueManager.OnAnyDialogueCompleted -= RecordCompleted;
            if (instance == this) instance = null;
        }

        private void OnApplicationQuit()
        {
            isQuitting = true;
        }

        private void Update()
        {
            // Only count time while the gameplay scene is loaded (not in the pause menu).
            if (DialogueManager.Instance != null)
                gameplaySeconds += Time.deltaTime;
        }

        #endregion

        #region Day

        /// <summary>
        /// Today's day number. Falls back to Day 1 (with one warning) if there's
        /// no clock in the scene, so conversations never break.
        /// </summary>
        public int CurrentDay
        {
            get
            {
                if (TimeOfDayManager.Instance != null)
                    return TimeOfDayManager.Instance.DayNumber;

                if (!warnedNoClock)
                {
                    Debug.LogWarning("[ConversationTracker] No TimeOfDayManager in the scene - treating it as Day 1.");
                    warnedNoClock = true;
                }
                return 1;
            }
        }

        #endregion

        #region Queries

        /// <summary>
        /// Can this conversation be had right now? False while on cooldown,
        /// once its use limit is reached (until tomorrow, if it refreshes daily),
        /// or while any of its conditions isn't met.
        /// </summary>
        public bool IsAvailable(DialogueData dialogue)
        {
            if (dialogue == null) return false;
            return CooldownRemaining(dialogue) <= 0f
                && !IsUsedUp(dialogue)
                && dialogue.AreConditionsMet(); // NEW (conditions)
        }

        /// <summary>Seconds of play left before it can be had again (0 = ready).</summary>
        public float CooldownRemaining(DialogueData dialogue)
        {
            if (dialogue == null) return 0f;
            if (!cooldownEndsAt.TryGetValue(dialogue.ConversationId, out float endsAt)) return 0f;
            return Mathf.Max(0f, endsAt - gameplaySeconds);
        }

        /// <summary>
        /// Times used so far - today only, if the conversation refreshes daily.
        /// </summary>
        public int TimesUsed(DialogueData dialogue)
        {
            if (dialogue == null) return 0;
            if (!uses.TryGetValue(dialogue.ConversationId, out UseRecord record)) return 0;

            // Lazy daily refresh: used on an earlier day = counts as 0 today.
            if (dialogue.RefreshDaily && record.lastDayUsed < CurrentDay) return 0;

            return record.timesUsed;
        }

        /// <summary>
        /// NEW (conditions): has this conversation been finished at least once, on ANY day?
        /// TimesUsed can't answer that, because it goes back to 0 each day for
        /// conversations that refresh daily. The record itself is never removed.
        /// </summary>
        public bool HasEverCompleted(DialogueData dialogue)
        {
            return dialogue != null
                && uses.TryGetValue(dialogue.ConversationId, out UseRecord record)
                && record.timesUsed > 0;
        }

        /// <summary>True once the use limit is reached. Always false with no limit (Max Uses 0).</summary>
        public bool IsUsedUp(DialogueData dialogue)
        {
            if (dialogue == null || !dialogue.HasUseLimit) return false;
            return TimesUsed(dialogue) >= dialogue.MaxUses;
        }

        #endregion

        #region Recording

        /// <summary>
        /// Called (via DialogueManager.OnAnyDialogueCompleted) when the player
        /// reaches the end of a conversation. Counts one use and starts the cooldown.
        /// </summary>
        private void RecordCompleted(DialogueData dialogue)
        {
            if (dialogue == null) return;

            string id = dialogue.ConversationId;
            int today = CurrentDay;

            if (!uses.TryGetValue(id, out UseRecord record))
            {
                record = new UseRecord();
                uses.Add(id, record);
            }

            // First use on a new day? Start today's count from 0.
            if (dialogue.RefreshDaily && record.lastDayUsed < today)
                record.timesUsed = 0;

            record.timesUsed++;
            record.lastDayUsed = today;

            if (dialogue.CooldownSeconds > 0f)
                cooldownEndsAt[id] = gameplaySeconds + dialogue.CooldownSeconds;

            string limit = dialogue.HasUseLimit ? dialogue.MaxUses.ToString() : "unlimited";
            Log($"'{id}' completed - used {record.timesUsed}/{limit}" +
                $"{(dialogue.RefreshDaily ? " today" : "")} (Day {today}), cooldown {dialogue.CooldownSeconds:0}s");
        }

        #endregion

        #region Save / Load

        /// <summary>Use rows for GameSaveManager. Cooldowns are deliberately not saved.</summary>
        public List<ConversationUseEntry> GetUseEntries()
        {
            var entries = new List<ConversationUseEntry>(uses.Count);
            foreach (var pair in uses)
                entries.Add(new ConversationUseEntry(pair.Key, pair.Value.timesUsed, pair.Value.lastDayUsed));
            return entries;
        }

        /// <summary>Replaces the counts with saved data. Null-safe for pre-v5 saves.</summary>
        public void LoadUseData(List<ConversationUseEntry> entries)
        {
            uses.Clear();
            cooldownEndsAt.Clear(); // a reload clears cooldowns (decided Dec 2026)

            if (entries != null)
            {
                foreach (ConversationUseEntry entry in entries)
                {
                    if (string.IsNullOrWhiteSpace(entry.id) || entry.timesUsed <= 0) continue;
                    uses[entry.id] = new UseRecord { timesUsed = entry.timesUsed, lastDayUsed = entry.lastDayUsed };
                }
            }

            Log($"Loaded use counts for {uses.Count} conversations");
        }

        public void ResetAll()
        {
            uses.Clear();
            cooldownEndsAt.Clear();
            Log("All conversation counts and cooldowns reset.");
        }

        #endregion

        #region Debug

        private void Log(string message)
        {
            if (showDebugLogs) Debug.Log($"[ConversationTracker] {message}");
        }

        // Right-click the component header during Play (the object is under DontDestroyOnLoad).
        [ContextMenu("Print Conversation Uses")]
        public void PrintUses()
        {
            var lines = new System.Text.StringBuilder();
            lines.AppendLine($"[ConversationTracker] Day {CurrentDay}, gameplay clock {gameplaySeconds:0}s");

            foreach (var pair in uses)
            {
                float left = cooldownEndsAt.TryGetValue(pair.Key, out float endsAt)
                    ? Mathf.Max(0f, endsAt - gameplaySeconds) : 0f;
                lines.AppendLine($"  {pair.Key}: used {pair.Value.timesUsed} (last Day {pair.Value.lastDayUsed}), cooldown left {left:0}s");
            }

            Debug.Log(lines.ToString());
        }

        // Handy while testing: skip the 60 s wait without touching the counts.
        [ContextMenu("Clear All Cooldowns")]
        public void ClearAllCooldowns()
        {
            cooldownEndsAt.Clear();
            Log("Cooldowns cleared.");
        }

        #endregion
    }
}