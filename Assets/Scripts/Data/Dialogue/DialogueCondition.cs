// DialogueCondition.cs
// Location: Assets/Scripts/Data/Dialogue/DialogueCondition.cs
//
// A yes/no rule that must be true before a conversation can be had, e.g.
// "only at golden hour". Add any number to a conversation's Conditions list;
// ALL of them must be met.
//
// Strategy pattern, the same idea as DialogueAction:
//   DialogueAction    - DialogueManager says "run", without knowing WHAT happens.
//   DialogueCondition - DialogueData asks "are you met?", without knowing WHAT is checked.
// A new kind of rule is a new subclass; no dialogue code changes (Open/Closed principle).
//
// Conditions only READ the game (clock, awards, collection). They store nothing,
// so there is nothing extra to save, and one asset (e.g. "Golden hour") can be
// shared by any number of conversations.
//
// IsMet() runs every frame while the player stands near an NPC, so keep it cheap
// and never log from it. Set-up mistakes are reported through SetupProblem instead,
// which TalkableNPC checks once when the scene starts.

using UnityEngine;

namespace RelaxingDrive.Data
{
    public abstract class DialogueCondition : ScriptableObject
    {
        /// <summary>Is this rule true right now?</summary>
        public abstract bool IsMet();

        /// <summary>What's wrong with this asset's set-up, or null if it's fine.</summary>
        public virtual string SetupProblem => null;
    }
}
