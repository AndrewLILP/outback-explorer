// HasCollectibleCondition.cs
// Location: Assets/Scripts/Data/Dialogue/HasCollectibleCondition.cs
//
// Met once the player has EVER collected an item, e.g. a sausage roll.
// Collectibles are never spent, so once this is true it stays true for the
// whole save file (decided Dec 2026).
//
// Create via: Right-click > Create > Relaxing Drive > Dialogue > Conditions > Has Collectible

using UnityEngine;
using RelaxingDrive.Core; // CollectibleManager

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "Condition_HasCollectible", menuName = "Relaxing Drive/Dialogue/Conditions/Has Collectible")]
    public class HasCollectibleCondition : DialogueCondition
    {
        [Tooltip("The item the player must have collected at least once.")]
        [SerializeField] private CollectibleData item;

        public override bool IsMet()
        {
            CollectibleManager manager = CollectibleManager.Instance; // only null while the game is quitting
            return manager != null && manager.Has(item);
        }

        public override string SetupProblem
        {
            get
            {
                if (item == null) return "has no Item assigned";
                return item.IsValid ? null : $"uses '{item.name}', which has no Id, so it can never be collected";
            }
        }
    }
}
