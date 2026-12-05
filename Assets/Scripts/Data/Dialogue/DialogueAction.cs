// DialogueAction.cs
// Location: Assets/Scripts/Data/Dialogue/DialogueAction.cs
//
// The "something happens" hook. A DialogueLine can optionally point at an action,
// and DialogueManager runs it when that line appears on screen.
//
// Why a ScriptableObject base class (Strategy pattern)?
//   - DialogueManager only knows "this line has an action - run it". It never
//     needs to know WHAT the action does, so new kinds of action never change
//     dialogue code (Open/Closed principle).
//   - Each action is an asset, so the same "Give Sausage Roll" asset can be
//     reused by any conversation, set up entirely in the Inspector.
//
// Later examples: GiveCollectibleAction (sausage roll), SetFlagAction (story
// progress), PlaySoundAction (till "ka-ching").

using UnityEngine;

namespace RelaxingDrive.Data
{
    public abstract class DialogueAction : ScriptableObject
    {
        /// <summary>Called by DialogueManager when the line that owns this action is shown.</summary>
        public abstract void Execute();
    }
}