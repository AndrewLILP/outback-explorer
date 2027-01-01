// TalkableNPC.cs
// Location: Assets/Scripts/World/TalkableNPC.cs  (replaces the current TalkableNPC.cs)
//
// Marks a character as someone the player can walk up to and talk to.
// Put it on the NPC (e.g. Rilla in her General Store) and fill the Conversations list.
//
// Like RiverLaunchPoint and BalloonLaunchPoint, it does NOT read input or show
// prompts. OnFootState owns the on-foot Interact button and prompt, and asks
// "is an NPC in reach?" via FindInRange. One owner for the button means the car,
// the board, the balloon and the shopkeeper can never fight over the same press.
//
// Every NPC registers itself in a static list, so OnFootState can find the
// nearest one without scene searches or hard references (works for any number of NPCs).
//
// UPDATED (23 Dec 2026): repeat rules (cooldown / max uses / refresh daily).
//   The rules live on the DialogueData asset; ConversationTracker keeps the counts.
//
// UPDATED (31 Dec 2026): several conversations. Changes are marked "NEW (list)".
//   - One Conversation slot became a list. The FIRST available one plays, so
//     list order = priority. Example:
//         1. Intro         (Max Uses 1)                    plays once, ever
//         2. Sausage roll  (Max Uses 1, Refresh Daily)     plays once a day
//         3. Chatty line   (Max Uses 0, Cooldown 60)       fills the gaps
//   - 'Conversation' now means "the one that would play right now". OnFootState
//     already asks for npc.Conversation when Interact is pressed, so it doesn't
//     need to change.
//   - After a conversation finishes, this NPC waits a few seconds before offering
//     the next, so tapping E / A through the last line can't start another chat.
//   - A conversation in the old single slot is moved into the list automatically.
//
// UPDATED (31 Dec 2026): conditions. Changes are marked "NEW (conditions)".
//   - Which conversation plays now also depends on its conditions. That check is
//     inside ConversationTracker.IsAvailable, so the choosing code here is unchanged.
//   - CheckSetup reports badly set-up conditions, and now runs in Start: conditions
//     need other objects (e.g. TimeOfDayManager) to have finished their Awake first.
//   - Print Conversations shows which conditions are met.

using System.Collections.Generic;
using UnityEngine;
using RelaxingDrive.Data;
using RelaxingDrive.Core; // ConversationTracker, DialogueManager

namespace RelaxingDrive.World
{
    public class TalkableNPC : MonoBehaviour
    {
        // ===== NEW (list) =====================================================
        [Tooltip("Checked top to bottom - the first one available right now is played. " +
                 "Put one-time and special conversations at the top, everyday chat at the bottom. " +
                 "Cooldown / max uses / daily refresh are set on each conversation asset.")]
        [SerializeField] private List<DialogueData> conversations = new List<DialogueData>();

        [Tooltip("Seconds after a conversation finishes before this NPC offers the next one.")]
        [SerializeField, Min(0f)] private float pauseBetweenConversations = 4f;

        // The OLD single slot. The name must stay 'conversation' so Unity still loads
        // what was saved in it. MoveOldSlotIntoList() empties it.
        [SerializeField, HideInInspector] private DialogueData conversation;
        // ===== END NEW ========================================================

        [Tooltip("Action text for the prompt. InteractionPromptUI adds the E / A keycap itself.")]
        [SerializeField] private string promptText = "Talk";

        [Tooltip("How close (metres, from this NPC's pivot) the player must be. " +
                 "Make it reach across the shop counter.")]
        [SerializeField, Min(0.5f)] private float range = 3f;

        [Tooltip("Turn to face the player when a conversation starts.")]
        [SerializeField] private bool turnToFacePlayer = true;

        private static readonly List<TalkableNPC> registered = new List<TalkableNPC>();

        // NEW (list): Time.time at which the next conversation may be offered.
        private float nextOfferTime;

        public string PromptText => promptText;

        /// <summary>
        /// NEW (list): the conversation that would play right now, or null if none
        /// is available (all used up, on cooldown, or waiting on a condition).
        /// </summary>
        public DialogueData Conversation
        {
            get
            {
                // A null tracker only happens while the app is quitting - allow it then.
                ConversationTracker tracker = ConversationTracker.Instance;

                foreach (DialogueData candidate in conversations)
                {
                    if (!HasLines(candidate)) continue;
                    if (tracker == null || tracker.IsAvailable(candidate)) return candidate;
                }
                return null;
            }
        }

        /// <summary>Has at least one conversation with lines (ignores cooldowns and limits).</summary>
        public bool HasConversation
        {
            get
            {
                foreach (DialogueData candidate in conversations)
                    if (HasLines(candidate)) return true;
                return false;
            }
        }

        /// <summary>
        /// Offered only when the short pause is over AND something is available.
        /// False means FindInRange skips this NPC, so no Talk prompt is shown.
        /// </summary>
        public bool CanTalk => Time.time >= nextOfferTime && Conversation != null;

        private static bool HasLines(DialogueData dialogue) => dialogue != null && dialogue.LineCount > 0;

        #region Unity Lifecycle

        private void Awake()
        {
            MoveOldSlotIntoList(); // safety net if the scene wasn't re-saved
        }

        // NEW (conditions): Start, not Awake - every other object's Awake has run by now.
        private void Start() => CheckSetup();

        private void OnEnable()
        {
            registered.Add(this);
            DialogueManager.OnAnyDialogueCompleted += HandleDialogueCompleted; // NEW (list)
        }

        private void OnDisable()
        {
            registered.Remove(this);

            // Always unsubscribe from static events, or a destroyed NPC keeps being called.
            DialogueManager.OnAnyDialogueCompleted -= HandleDialogueCompleted; // NEW (list)
        }

        // Editor only: runs when the scene loads or a value changes in the Inspector.
        private void OnValidate() => MoveOldSlotIntoList();

        #endregion

        #region Conversation list (NEW)

        /// <summary>Starts the short pause when one of THIS NPC's conversations finishes.</summary>
        private void HandleDialogueCompleted(DialogueData finished)
        {
            if (conversations.Contains(finished))
                nextOfferTime = Time.time + pauseBetweenConversations;
        }

        /// <summary>Moves a conversation from the old single slot to the top of the list, once.</summary>
        private void MoveOldSlotIntoList()
        {
            if (conversation == null) return;

            if (!conversations.Contains(conversation))
                conversations.Insert(0, conversation);
            conversation = null;
        }

        /// <summary>Warns about set-up mistakes that would otherwise fail silently.</summary>
        private void CheckSetup()
        {
            if (!HasConversation)
            {
                Debug.LogWarning($"[TalkableNPC] '{name}' has no conversation with lines - " +
                                 "the Talk prompt won't appear until one is added.", this);
            }

            for (int i = 0; i < conversations.Count; i++)
            {
                DialogueData current = conversations[i];

                if (!HasLines(current))
                {
                    Debug.LogWarning($"[TalkableNPC] '{name}': conversation {i} is " +
                                     $"{(current == null ? "an empty slot" : $"'{current.name}', which has no lines")} - skipped.", this);
                    continue;
                }

                CheckConditions(current); // NEW (conditions)

                // No limit, cooldown or conditions = always available, so nothing below it can ever play.
                if (!current.HasUseLimit && !current.HasConditions && current.CooldownSeconds <= 0f && i < conversations.Count - 1)
                {
                    Debug.LogWarning($"[TalkableNPC] '{name}': '{current.name}' has no use limit, cooldown or conditions, " +
                                     "so the conversations below it will never play. Move it to the bottom, " +
                                     "or give it a cooldown.", this);
                }

                // Ctrl+D copies the Conversation Id too, so both assets would share one use count.
                for (int j = i + 1; j < conversations.Count; j++)
                {
                    DialogueData other = conversations[j];
                    if (other != null && other != current && other.ConversationId == current.ConversationId)
                    {
                        Debug.LogWarning($"[TalkableNPC] '{name}': '{current.name}' and '{other.name}' share the " +
                                         $"Conversation Id '{current.ConversationId}', so they share one use count. " +
                                         "Give each its own id.", this);
                    }
                }
            }
        }

        /// <summary>NEW (conditions): a badly set-up condition is never met, so say so by name.</summary>
        private void CheckConditions(DialogueData dialogue)
        {
            foreach (DialogueCondition condition in dialogue.Conditions)
            {
                string problem = condition == null ? "an empty condition slot" : condition.SetupProblem;
                if (problem == null) continue;

                string label = condition == null ? problem : $"condition '{condition.name}', which {problem}";
                Debug.LogWarning($"[TalkableNPC] '{name}': '{dialogue.name}' has {label}. " +
                                 "This conversation can't be offered properly until that's fixed.", dialogue);
            }
        }

        // Right-click the component header during Play to see why each one will or won't play.
        [ContextMenu("Print Conversations")]
        private void PrintConversations()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("[TalkableNPC] Print Conversations only works in Play mode.", this);
                return;
            }

            ConversationTracker tracker = ConversationTracker.Instance;
            if (tracker == null) return;

            DialogueData next = Conversation;
            var text = new System.Text.StringBuilder();
            text.AppendLine($"[TalkableNPC] '{name}' - next: {(next != null ? next.name : "nothing available")}, " +
                            $"pause left {Mathf.Max(0f, nextOfferTime - Time.time):0.0}s");

            foreach (DialogueData item in conversations)
            {
                if (!HasLines(item))
                {
                    text.AppendLine("  (empty slot or no lines)");
                    continue;
                }

                string limit = item.HasUseLimit ? item.MaxUses.ToString() : "unlimited";
                text.AppendLine($"  {item.name}: {(tracker.IsAvailable(item) ? "available" : "not available")} - " +
                                $"used {tracker.TimesUsed(item)}/{limit}{(item.RefreshDaily ? " today" : "")}, " +
                                $"cooldown left {tracker.CooldownRemaining(item):0}s");

                // NEW (conditions)
                foreach (DialogueCondition condition in item.Conditions)
                    text.AppendLine(condition == null
                        ? "      [NOT MET] (empty condition slot)"
                        : $"      [{(condition.IsMet() ? "met" : "NOT MET")}] {condition.name}");
            }

            Debug.Log(text.ToString(), this);
        }

        #endregion

        /// <summary>The closest NPC that can talk right now within its range of 'playerPosition', or null.</summary>
        public static TalkableNPC FindInRange(Vector3 playerPosition)
        {
            TalkableNPC best = null;
            float bestSqr = float.MaxValue;

            foreach (TalkableNPC npc in registered)
            {
                // Squared distances: same answer as Distance(), no square root.
                // Distance first (cheap), then CanTalk, so the tracker is only
                // asked about NPCs that are actually nearby.
                float sqr = (npc.transform.position - playerPosition).sqrMagnitude;
                if (sqr > npc.range * npc.range || sqr >= bestSqr) continue;
                if (!npc.CanTalk) continue;

                best = npc;
                bestSqr = sqr;
            }

            return best;
        }

        /// <summary>Turns (around Y only) to look at 'position', if turnToFacePlayer is on.</summary>
        public void FaceTowards(Vector3 position)
        {
            if (!turnToFacePlayer) return;

            Vector3 direction = position - transform.position;
            direction.y = 0f; // stay upright - no leaning towards the player
            if (direction.sqrMagnitude < 0.0001f) return;

            transform.rotation = Quaternion.LookRotation(direction);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.3f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, range);
        }
    }
}