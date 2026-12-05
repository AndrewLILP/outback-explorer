// LogMessageAction.cs
// Location: Assets/Scripts/Data/Dialogue/LogMessageAction.cs
//
// The simplest possible DialogueAction: writes a message to the Console.
// Use it now as a stand-in for "give the player a sausage roll" to prove the
// hook fires on the right line. When the Collectables system exists, swap the
// line's action for a GiveCollectibleAction - no dialogue code changes.
//
// Create via: Right-click → Create → Relaxing Drive → Dialogue → Actions → Log Message

using UnityEngine;

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "NewLogMessageAction", menuName = "Relaxing Drive/Dialogue/Actions/Log Message")]
    public class LogMessageAction : DialogueAction
    {
        [SerializeField] private string message = "Player received: Sausage Roll";

        public override void Execute()
        {
            // Passing 'this' means clicking the Console entry highlights the asset.
            Debug.Log($"[DialogueAction] {message}", this);
        }
    }
}