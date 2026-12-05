// DialogueLine.cs
// Location: Assets/Scripts/Data/Dialogue/DialogueLine.cs
//
// One line of a conversation: what is said, who says it, and (optionally)
// something that happens when it appears.
//
// [System.Serializable] lets Unity show and save this plain C# class inside
// a ScriptableObject list, so lines can be edited and dragged into a new order
// in the Inspector.
//
// 'text' is deliberately the FIRST field: Unity labels each list element with
// the first string field, so the Inspector list reads like the script
// ("G'day mate, do you have any lamingtons?") instead of "Element 0".
//
// Room to grow (Option B, branching): add a 'choices' list here later. Lines
// without choices would keep playing straight through, so existing
// conversations wouldn't need changing.

using UnityEngine;

namespace RelaxingDrive.Data
{
    [System.Serializable]
    public class DialogueLine
    {
        [Tooltip("What is said.")]
        [SerializeField, TextArea(2, 4)] private string text;

        [Tooltip("Who says it (a SpeakerData asset).")]
        [SerializeField] private SpeakerData speaker;

        [Tooltip("Optional. Runs when this line appears, e.g. give the player an item.")]
        [SerializeField] private DialogueAction action;

        public string Text => text;
        public SpeakerData Speaker => speaker;
        public DialogueAction Action => action;

        /// <summary>Speaker's name, or "???" if no speaker has been assigned yet.</summary>
        public string SpeakerName => speaker != null ? speaker.DisplayName : "???";

        public bool IsPlayerLine => speaker != null && speaker.IsPlayer;
    }
}