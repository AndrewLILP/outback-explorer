// DialogueData.cs
// Location: Assets/Scripts/Data/Dialogue/DialogueData.cs  (replaces the old DialogueData.cs)
//
// One conversation: an ordered list of DialogueLines, each with its own speaker.
// Set the order in the Inspector by dragging lines up and down.
//
// REPLACED (Dec 2026): the old version had ONE speakerName and a string[] of
// lines, so only one character could talk. The class name is kept so
// InteractableObject and other existing references still compile.
// Any old DialogueData assets will lose their lines - recreate them.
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

        public int LineCount => lines != null ? lines.Count : 0;

        /// <summary>The line at 'index', or null if out of range.</summary>
        public DialogueLine GetLine(int index)
        {
            return index >= 0 && index < LineCount ? lines[index] : null;
        }
    }
}