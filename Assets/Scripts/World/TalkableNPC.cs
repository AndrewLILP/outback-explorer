// TalkableNPC.cs
// Location: Assets/Scripts/World/TalkableNPC.cs  (replaces the current TalkableNPC.cs)
//
// Marks a character as someone the player can walk up to and talk to.
// Put it on the NPC (e.g. the General Store shopkeeper) and assign a Conversation.
//
// Like RiverLaunchPoint and BalloonLaunchPoint, it does NOT read input or show
// prompts. OnFootState owns the on-foot Interact button and prompt, and asks
// "is an NPC in reach?" via FindInRange. One owner for the button means the car,
// the board, the balloon and the shopkeeper can never fight over the same press.
//
// Every NPC registers itself in a static list, so OnFootState can find the
// nearest one without scene searches or hard references (works for any number of NPCs).
//
// UPDATED (23 Dec 2026): repeat rules. Changes are marked "NEW (repeat rules)".
//   CanTalk is now also false while the conversation is on cooldown or used
//   up, so FindInRange skips this NPC and the Talk prompt simply isn't shown.
//   The rules live on the DialogueData asset; ConversationTracker keeps the counts.

using System.Collections.Generic;
using UnityEngine;
using RelaxingDrive.Data;
using RelaxingDrive.Core; // NEW (repeat rules): ConversationTracker

namespace RelaxingDrive.World
{
    public class TalkableNPC : MonoBehaviour
    {
        [Tooltip("The conversation that plays when the player talks to this NPC. " +
                 "Its cooldown / max uses / daily refresh are set on the conversation asset.")]
        [SerializeField] private DialogueData conversation;

        [Tooltip("Action text for the prompt. InteractionPromptUI adds the E / A keycap itself.")]
        [SerializeField] private string promptText = "Talk";

        [Tooltip("How close (metres, from this NPC's pivot) the player must be. " +
                 "Make it reach across the shop counter.")]
        [SerializeField, Min(0.5f)] private float range = 3f;

        [Tooltip("Turn to face the player when a conversation starts.")]
        [SerializeField] private bool turnToFacePlayer = true;

        private static readonly List<TalkableNPC> registered = new List<TalkableNPC>();

        public DialogueData Conversation => conversation;
        public string PromptText => promptText;

        /// <summary>Has lines to say (ignores cooldowns and limits).</summary>
        public bool HasConversation => conversation != null && conversation.LineCount > 0;

        /// <summary>
        /// Only offered when there is something to say AND it's allowed right now.
        /// NEW (repeat rules): asks ConversationTracker about cooldown / use limit.
        /// A null tracker only happens while the app is quitting - allow it then.
        /// </summary>
        public bool CanTalk
        {
            get
            {
                if (!HasConversation) return false;
                ConversationTracker tracker = ConversationTracker.Instance;
                return tracker == null || tracker.IsAvailable(conversation);
            }
        }

        private void Awake()
        {
            if (conversation == null)
            {
                Debug.LogWarning($"[TalkableNPC] '{name}' has no Conversation assigned - " +
                                 "the Talk prompt won't appear until one is set.", this);
            }
        }

        private void OnEnable() => registered.Add(this);
        private void OnDisable() => registered.Remove(this);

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