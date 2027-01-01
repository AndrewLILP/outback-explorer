// ConversationCompletedCondition.cs
// Location: Assets/Scripts/Data/Dialogue/ConversationCompletedCondition.cs
//
// Met once the player has finished another conversation (with any NPC) at least
// once, e.g. Deels only mentions the ute after Rilla has given her clue.
//
// "Finished" means the last line was passed. It stays true on later days, even
// if the other conversation refreshes daily.
//
// Don't point it at the conversation it's attached to: that conversation would be
// waiting for itself and could never start.
//
// Create via: Right-click > Create > Relaxing Drive > Dialogue > Conditions > Conversation Completed

using UnityEngine;
using RelaxingDrive.Core; // ConversationTracker

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "Condition_ConversationCompleted", menuName = "Relaxing Drive/Dialogue/Conditions/Conversation Completed")]
    public class ConversationCompletedCondition : DialogueCondition
    {
        [Tooltip("The conversation that must have been finished first.")]
        [SerializeField] private DialogueData conversation;

        public override bool IsMet()
        {
            ConversationTracker tracker = ConversationTracker.Instance; // only null while the game is quitting
            return tracker != null && tracker.HasEverCompleted(conversation);
        }

        public override string SetupProblem => conversation == null ? "has no Conversation assigned" : null;
    }
}
