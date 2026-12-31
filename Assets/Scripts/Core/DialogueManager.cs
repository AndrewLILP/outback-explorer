// DialogueManager.cs
// Location: Assets/Scripts/Core/DialogueManager.cs  (replaces the current DialogueManager.cs)
//
// The "brain" of a conversation: which conversation is playing and which line
// we're on. It does NOT read input and does NOT draw UI.
//
//   Who presses the button?  OnFootState (it already owns the Interact button
//                            on foot) calls AdvanceDialogue().
//   Who draws the box?       DialogueUIController listens to the events below
//                            (Observer pattern), so this class never knows the UI exists.
//
// REPLACED (Dec 2026):
//   - Lines now carry their own speaker (Player / NPC take turns).
//   - Runs each line's optional DialogueAction when the line is shown.
//   - No legacy Input.GetKey - advancing is driven by the Input System via OnFootState.
//   - Scene singleton (no DontDestroyOnLoad), matching PlayerStateManager, and a
//     missing instance returns null quietly instead of logging an error.
//   - Method names kept (StartDialogue / AdvanceDialogue / EndDialogue /
//     IsDialogueActive) so InteractableObject still compiles.
//
// UPDATED (23 Dec 2026): repeat rules. Changes are marked "NEW (repeat rules)".
//   - OnAnyDialogueCompleted: a STATIC event fired only when the player passes
//     the last line (not when a conversation is cut short). ConversationTracker
//     listens to it to count uses and start cooldowns.
//     Why static? The tracker survives scene changes but this manager doesn't,
//     so a static event lets the tracker subscribe once, without needing to
//     find "this scene's" manager every time.
//   - StartDialogue refuses a conversation that's on cooldown or used up.
//     TalkableNPC already hides the prompt; this is the safety net for any
//     other caller (e.g. InteractableObject).

using System;
using UnityEngine;
using RelaxingDrive.Data;

namespace RelaxingDrive.Core
{
    public class DialogueManager : MonoBehaviour
    {
        /// <summary>The manager in the current scene, or null if none has been placed.</summary>
        public static DialogueManager Instance { get; private set; }

        #region Events

        /// <summary>A conversation has begun (fired before its first line).</summary>
        public event Action<DialogueData> OnDialogueStarted;

        /// <summary>A line is now showing. Passes (line, index, total line count).</summary>
        public event Action<DialogueLine, int, int> OnDialogueLineChanged;

        /// <summary>The conversation finished (or was cut short).</summary>
        public event Action<DialogueData> OnDialogueEnded;

        /// <summary>
        /// NEW (repeat rules): the player reached the END of a conversation
        /// (fired after OnDialogueEnded). Not fired when one is cut short.
        /// </summary>
        public static event Action<DialogueData> OnAnyDialogueCompleted;

        #endregion

        [Header("Debug")]
        [SerializeField] private bool showDebugLogs = false;

        private DialogueData currentDialogue;
        private int currentLineIndex;

        public bool IsDialogueActive => currentDialogue != null;
        public DialogueData CurrentDialogue => currentDialogue;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[DialogueManager] A second DialogueManager was found - removing it.", this);
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Starts a conversation from its first line.
        /// Returns false (and does nothing) if one is already playing, the data is
        /// empty, or the conversation is on cooldown / used up.
        /// </summary>
        public bool StartDialogue(DialogueData dialogue)
        {
            if (IsDialogueActive)
            {
                Debug.LogWarning($"[DialogueManager] Can't start '{(dialogue != null ? dialogue.name : "null")}' - " +
                                 $"'{currentDialogue.name}' is still playing.", this);
                return false;
            }

            if (dialogue == null || dialogue.LineCount == 0)
            {
                Debug.LogWarning("[DialogueManager] Can't start dialogue - no DialogueData, or it has no lines.", this);
                return false;
            }

            // NEW (repeat rules): safety net. Null tracker (app quitting) = allow.
            ConversationTracker tracker = ConversationTracker.Instance;
            if (tracker != null && !tracker.IsAvailable(dialogue))
            {
                Log($"'{dialogue.name}' isn't available yet (cooldown {tracker.CooldownRemaining(dialogue):0}s, " +
                    $"used {tracker.TimesUsed(dialogue)}/{(dialogue.HasUseLimit ? dialogue.MaxUses.ToString() : "unlimited")}).");
                return false;
            }

            currentDialogue = dialogue;
            currentLineIndex = 0;
            Log($"Started '{dialogue.name}' ({dialogue.LineCount} lines)");

            OnDialogueStarted?.Invoke(currentDialogue);
            ShowCurrentLine();
            return true;
        }

        /// <summary>Moves to the next line, or ends the conversation after the last one.</summary>
        public void AdvanceDialogue()
        {
            if (!IsDialogueActive) return;

            currentLineIndex++;

            if (currentLineIndex >= currentDialogue.LineCount)
            {
                // NEW (repeat rules): reaching the end is a COMPLETED conversation.
                DialogueData finished = currentDialogue;
                EndDialogue();
                Log($"Completed '{finished.name}'");
                OnAnyDialogueCompleted?.Invoke(finished);
                return;
            }

            ShowCurrentLine();
        }

        /// <summary>Ends the conversation now. Safe to call when nothing is playing.</summary>
        public void EndDialogue()
        {
            if (!IsDialogueActive) return;

            // Clear state BEFORE notifying, so listeners see IsDialogueActive == false.
            DialogueData ended = currentDialogue;
            currentDialogue = null;
            currentLineIndex = 0;

            Log($"Ended '{ended.name}'");
            OnDialogueEnded?.Invoke(ended);
        }

        private void ShowCurrentLine()
        {
            DialogueLine line = currentDialogue.GetLine(currentLineIndex);
            if (line == null) return;

            Log($"Line {currentLineIndex + 1}/{currentDialogue.LineCount} - {line.SpeakerName}: {line.Text}");

            // UI first, THEN the action - so "here you go" is on screen
            // at the moment the sausage roll is handed over.
            OnDialogueLineChanged?.Invoke(line, currentLineIndex, currentDialogue.LineCount);

            if (line.Action != null)
            {
                Log($"Running action '{line.Action.name}'");
                line.Action.Execute();
            }
        }

        private void Log(string message)
        {
            if (showDebugLogs) Debug.Log($"[DialogueManager] {message}", this);
        }
    }
}