// DialogueData.cs
// Location: Assets/Scripts/Data/Dialogue/DialogueData.cs  (replaces the current DialogueData.cs)
//
// One conversation: an ordered list of DialogueLines, each with its own speaker.
// Set the order in the Inspector by dragging lines up and down.
//
// REPLACED (Dec 2026): the old version had ONE speakerName and a string[] of
// lines, so only one character could talk. The class name is kept so
// InteractableObject and other existing references still compile.
//
// UPDATED (23 Dec 2026): repeat rules. Changes are marked "NEW (repeat rules)".
//   - Cooldown:      seconds before the SAME conversation can be had again.
//   - Max uses:      how many times it can be had (0 = unlimited).
//   - Refresh daily: the use count goes back to 0 when a new day dawns.
//
// UPDATED (31 Dec 2026): conditions. Changes are marked "NEW (conditions)".
//   - An optional list of DialogueCondition assets (golden hour, award earned...).
//     ALL must be met. An empty list = no conditions, so existing conversations
//     behave exactly as before.
//
// These are just DATA here. ConversationTracker does the counting and
// remembering, so this asset stays a plain description of "what is said and
// how often" (Single Responsibility).
//
// Recipes:
//   One-time story chat  -> Max Uses 1, Refresh Daily off
//   Sausage roll per day -> Max Uses 1, Refresh Daily on
//   Chatty local         -> Max Uses 0, Cooldown 60
//   Golden hour special  -> Max Uses 1, Refresh Daily on, plus a Time Of Day condition
//
// The counter belongs to THIS ASSET. Two NPCs using the same asset share one
// count, so give each shop its own conversation asset.
//
// Create via: Right-click → Create → Relaxing Drive → Dialogue → Conversation

using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "NewConversation", menuName = "Relaxing Drive/Dialogue/Conversation")]
    public class DialogueData : ScriptableObject
    {
        [Tooltip("Played top to bottom. Drag to reorder.")]
        [SerializeField] private List<DialogueLine> lines = new List<DialogueLine>();

        // ===== NEW (repeat rules) =============================================
        [Header("Repeat Rules")]
        [Tooltip("The id written to the save file. Leave blank to use the asset name. " +
                 "If you rename the asset or change this id, old saves forget how often it was used.")]
        [SerializeField] private string conversationId = "";

        [Tooltip("Seconds of play (not counted while paused) before this conversation can be had again. 0 = no wait.")]
        [SerializeField, Min(0f)] private float cooldownSeconds = 60f;

        [Tooltip("How many times the player can have this conversation. 0 = unlimited. " +
                 "With Refresh Daily on, this is the limit per day.")]
        [SerializeField, Min(0)] private int maxUses = 0;

        [Tooltip("Reset the use count when a new day dawns (e.g. one sausage roll per day).")]
        [SerializeField] private bool refreshDaily = false;
        // ===== END NEW ========================================================

        // ===== NEW (conditions) ===============================================
        [Header("Conditions")]
        [Tooltip("Optional. ALL of these must be true before this conversation is offered. Empty = always.")]
        [SerializeField] private List<DialogueCondition> conditions = new List<DialogueCondition>();
        // ===== END NEW ========================================================

        public int LineCount => lines != null ? lines.Count : 0;

        // NEW (repeat rules)
        /// <summary>The id used in the save file: the custom id if set, otherwise the asset name.</summary>
        public string ConversationId => string.IsNullOrWhiteSpace(conversationId) ? name : conversationId.Trim();
        public float CooldownSeconds => cooldownSeconds;
        public int MaxUses => maxUses;
        public bool HasUseLimit => maxUses > 0;
        public bool RefreshDaily => refreshDaily;

        // NEW (conditions)
        public IReadOnlyList<DialogueCondition> Conditions => conditions;
        public bool HasConditions => conditions.Count > 0;

        /// <summary>
        /// NEW (conditions): true if every condition is met (or there are none).
        /// An empty or missing slot counts as NOT met: if a condition asset is
        /// deleted by accident, a story line stays hidden rather than playing early.
        /// </summary>
        public bool AreConditionsMet()
        {
            foreach (DialogueCondition condition in conditions)
                if (condition == null || !condition.IsMet()) return false;
            return true;
        }

        /// <summary>The line at 'index', or null if out of range.</summary>
        public DialogueLine GetLine(int index)
        {
            return index >= 0 && index < LineCount ? lines[index] : null;
        }
    }
}